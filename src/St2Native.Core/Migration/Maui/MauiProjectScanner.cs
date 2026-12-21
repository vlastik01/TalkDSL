using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

public static class MauiProjectScanner
{
    private static readonly Regex BindingContextNewRegex = new(
        @"BindingContext\s*=\s*new\s+(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<vm>[A-Za-z_][A-Za-z0-9_]*)\s*\(",
        RegexOptions.Compiled);

    private static readonly Regex CtorVmParamRegex = new(
        @"public\s+(?<page>[A-Za-z_][A-Za-z0-9_]*)\s*\([^)]*\b(?<vm>[A-Za-z_][A-Za-z0-9_]*ViewModel)\s+[A-Za-z_][A-Za-z0-9_]*",
        RegexOptions.Compiled);

    private static readonly Regex AppMainPageRegex = new(
        @"MainPage\s*=\s*new\s+(?:NavigationPage\s*\(\s*new\s+)?(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<page>[A-Za-z_][A-Za-z0-9_]*)\s*\(",
        RegexOptions.Compiled);

    private static readonly Regex CreateWindowPageRegex = new(
        @"new\s+Window\s*\(\s*new\s+(?:NavigationPage\s*\(\s*new\s+)?(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<page>[A-Za-z_][A-Za-z0-9_]*)\s*\(",
        RegexOptions.Compiled);

    /// <summary>
    /// Animations MainPage-style <c>new("Title", "Desc", glyph, typeof(FadePage))</c> DemoInfo rows.
    /// </summary>
    private static readonly Regex DemoInfoCtorRegex = new(
        @"new\s*\(\s*""(?<title>[^""]+)""\s*,\s*""(?<desc>[^""]*)""\s*,\s*(?:MaterialIcons\.)?(?:""(?<glyphLit>[^""]*)""|(?<glyph>[A-Za-z_][A-Za-z0-9_]*))\s*,\s*typeof\s*\(\s*(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<page>[A-Za-z_][A-Za-z0-9_]*)\s*\)(?:\s*,\s*(?<accent>[A-Za-z_][A-Za-z0-9_.]*))?",
        RegexOptions.Compiled);

    private static readonly Regex DemoListRegex = new(
        @"IReadOnlyList\s*<\s*DemoInfo\s*>\s+(?<list>[A-Za-z_][A-Za-z0-9_]*)\s*\{[^}]*\}\s*=\s*\[(?<body>[\s\S]*?)\]\s*;",
        RegexOptions.Compiled);

    public static MauiProjectInfo Scan(string mauiProjectDir)
    {
        var requestedRoot = Path.GetFullPath(mauiProjectDir);
        if (!Directory.Exists(requestedRoot))
            throw new DirectoryNotFoundException($"MAUI project directory not found: {requestedRoot}");

        // Xamarin.Forms platform heads (Foo.Android / Foo.iOS) hold no pages; the XAML lives in the
        // shared project they reference, so migrate that instead.
        var fullRoot = ResolveSharedPagesProject(requestedRoot) ?? requestedRoot;

        var project = new MauiProjectInfo
        {
            RootDirectory = fullRoot
        };

        if (!string.Equals(fullRoot, requestedRoot, StringComparison.Ordinal))
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                Path.GetFileName(requestedRoot),
                null,
                "SharedProject",
                $"'{Path.GetFileName(requestedRoot)}' has no XAML pages; migrating the referenced shared project '{Path.GetFileName(fullRoot)}' instead."));
        }

        var csproj = Directory.GetFiles(fullRoot, "*.csproj", SearchOption.TopDirectoryOnly).FirstOrDefault()
            ?? PickNestedCsproj(fullRoot);

        project.CsprojPath = csproj;
        project.ProjectName = csproj is not null
            ? MauiNaming.ToPascalCase(Path.GetFileNameWithoutExtension(csproj))
            : MauiNaming.ToPascalCase(new DirectoryInfo(fullRoot).Name);

        if (csproj is not null)
        {
            InspectCsproj(csproj, project);
        }
        else
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                fullRoot,
                null,
                "ProjectFile",
                "No .csproj file found; inferring project name from directory."));
        }

        // Collect platform-specific files as migration notes.
        var platformsDir = Path.Combine(fullRoot, "Platforms");
        if (Directory.Exists(platformsDir))
        {
            foreach (var pf in Directory.GetFiles(platformsDir, "*.*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(fullRoot, pf);
                project.PlatformFiles.Add(rel);
            }

            if (project.PlatformFiles.Count > 0)
            {
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    "Platforms/",
                    null,
                    "PlatformFiles",
                    $"Found {project.PlatformFiles.Count} platform-specific file(s) under Platforms/. TalkDSL generates native Swift/Kotlin/C# targets directly; port any custom native code into .ios.st/.android.st or talkdsl.interop.json."));
            }
        }

        // Discover ViewModels in all non-generated C# files.
        var csFiles = Directory.GetFiles(fullRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnoredPath(fullRoot, f) && !IsInPlatformsDir(fullRoot, f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var csFile in csFiles)
        {
            var rel = Path.GetRelativePath(fullRoot, csFile);
            if (Path.GetFileName(csFile).Equals("App.xaml.cs", StringComparison.OrdinalIgnoreCase))
            {
                DetectEntryPageFromAppCs(csFile, project);
            }

            var csText = File.ReadAllText(csFile);
            if (Regex.IsMatch(csText, @"\b(InsertPageBefore|PopToRootAsync)\b"))
                project.UsesInsertPageNavigation = true;
            if (Regex.IsMatch(csText, @"\bPushAsync\b") || Regex.IsMatch(csText, @"\bPopAsync\b"))
                project.UsesPushPopNavigation = true;
            if (Regex.IsMatch(csText, @"\bPushModalAsync\b"))
                project.UsesModalNavigation = true;
            NoteRemovedMauiArtifacts(csText, rel, project);

            if (csFile.EndsWith(".xaml.cs", StringComparison.OrdinalIgnoreCase))
                continue;

            var vms = MauiViewModelAnalyzer.AnalyzeFile(csFile, rel, project.Diagnostics);
            project.ViewModels.AddRange(vms);
        }

        // Discover XAML files (ContentPages and AppShell).
        var xamlFiles = Directory.GetFiles(fullRoot, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !IsIgnoredPath(fullRoot, f) && !IsInPlatformsDir(fullRoot, f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var xamlFile in xamlFiles)
        {
            var rel = Path.GetRelativePath(fullRoot, xamlFile);
            var fileName = Path.GetFileName(xamlFile);
            if (fileName.Equals("App.xaml", StringComparison.OrdinalIgnoreCase))
                continue;

            if (fileName.Equals("AppShell.xaml", StringComparison.OrdinalIgnoreCase) ||
                IsShellRootXaml(xamlFile))
            {
                DetectEntryPageFromAppShell(xamlFile, rel, project);
                continue;
            }

            var parsed = MauiXamlParser.ParsePage(xamlFile, rel, project.Diagnostics);
            if (parsed is null)
                continue;
            // Template-only page bases (HeaderFooterPage) are chrome, not a navigation destination.
            var relNorm = rel.Replace('\\', '/');
            if (parsed.RootContent is null &&
                (relNorm.StartsWith("Controls/", StringComparison.OrdinalIgnoreCase) ||
                 relNorm.Contains("/Controls/", StringComparison.OrdinalIgnoreCase)))
                continue;

            var codeBehind = xamlFile + ".cs";
            if (File.Exists(codeBehind))
            {
                parsed.CodeBehindFilePath = codeBehind;
                InspectCodeBehind(codeBehind, Path.GetRelativePath(fullRoot, codeBehind), parsed, project.Diagnostics);
            }

            parsed.AppClassName = parsed.IsFlyoutPage
                ? "MigratedFlyoutApp"
                : BuildAppClassName(
                    parsed.PageName,
                    project.ProjectName,
                    project.UsesInsertPageNavigation ||
                    project.UsesPushPopNavigation ||
                    project.UsesModalNavigation);
            project.Pages.Add(parsed);
        }

        AddCSharpBuiltPages(project, fullRoot, csFiles, xamlFiles);

        NormalizeCustomControls(project, csFiles, xamlFiles);

        // Pair each page with its ViewModel.
        var vmByName = project.ViewModels
            .GroupBy(v => v.ClassName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var page in project.Pages)
        {
            MauiViewModelInfo? matched = null;

            if (!string.IsNullOrWhiteSpace(page.ExplicitDataType) &&
                vmByName.TryGetValue(StripQualifier(page.ExplicitDataType), out var dtVm))
            {
                matched = dtVm;
            }
            else if (!string.IsNullOrWhiteSpace(page.ExplicitBindingContextType) &&
                     vmByName.TryGetValue(StripQualifier(page.ExplicitBindingContextType), out var bcVm))
            {
                matched = bcVm;
            }
            else
            {
                var stem = page.PageName.EndsWith("Page", StringComparison.Ordinal)
                    ? page.PageName[..^4]
                    : page.PageName;

                var viewStem = page.PageName.EndsWith("View", StringComparison.Ordinal) && page.PageName.Length > 4
                    ? page.PageName[..^4]
                    : null;

                if (vmByName.TryGetValue(stem + "ViewModel", out var convVm) ||
                    vmByName.TryGetValue(page.PageName + "ViewModel", out convVm) ||
                    (viewStem is not null && vmByName.TryGetValue(viewStem + "ViewModel", out convVm)) ||
                    (project.Pages.Count == 1 && project.ViewModels.Count == 1 && (convVm = project.ViewModels[0]) is not null))
                {
                    matched = convVm;
                }
            }

            page.ViewModel = matched;
            if (matched is not null)
            {
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    Path.GetRelativePath(fullRoot, page.XamlFilePath),
                    null,
                    page.PageName,
                    $"Paired ContentPage '{page.PageName}' with ViewModel '{matched.ClassName}' ({matched.Properties.Count} state properties, {matched.Commands.Count} commands)."));
            }
            else
            {
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    Path.GetRelativePath(fullRoot, page.XamlFilePath),
                    null,
                    page.PageName,
                    $"No matching ViewModel found for '{page.PageName}'. Synthesizing MVU model keys from XAML bindings."));
                page.ViewModel = new MauiViewModelInfo
                {
                    ClassName = page.PageName + "ViewModel",
                    FilePath = page.CodeBehindFilePath ?? page.XamlFilePath
                };
            }
        }

        HarvestSharedDemoCatalog(project);

        // Resolve entry: prefer AppShell routes that have migrated XAML (code-only WelcomePage is skipped).
        DetectEntryFromNavigationService(project, csFiles);
        DetectMasterMenuPage(project, xamlFiles);
        ResolveFlyoutHostedPages(project);
        ResolveEntryPage(project);

        // Visual style catalog + apply Style/StaticResource, then hoist Behaviors/Effects/VSM/Triggers to VM.
        var catalog = MauiStyleCatalog.Load(project);
        project.StyleCatalog = catalog;
        foreach (var xamlFile in Directory.GetFiles(fullRoot, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !IsIgnoredPath(fullRoot, f)))
            catalog.RegisterDeclaredKeys(xamlFile);
        foreach (var controlXaml in project.InlinedControlXamlFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            catalog.LoadXamlResources(controlXaml, Path.GetRelativePath(fullRoot, controlXaml), project.Diagnostics);
        foreach (var page in project.Pages)
        {
            catalog.LoadXamlResources(
                page.XamlFilePath,
                Path.GetRelativePath(fullRoot, page.XamlFilePath),
                project.Diagnostics);
            catalog.UsePageResources(page.XamlFilePath);
            catalog.ApplyToTree(page.RootContent, project.Diagnostics);
            catalog.ApplyToTree(page.FlyoutContent, project.Diagnostics);
            catalog.ApplyToTree(page.DetailContent, project.Diagnostics);
        }

        catalog.ReportSummary(project);

        foreach (var key in catalog.UnresolvedKeys)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                fullRoot,
                null,
                $"StaticResource:{key}",
                $"Resource '{key}' was referenced but not found in App/Resources dictionaries."));
        }

        MauiCssStyleSheetHoister.Apply(project);
        MauiControlTemplateHoister.Apply(project);
        MauiDataBindingHoister.Apply(project);
        foreach (var page in project.Pages)
        {
            catalog.UsePageResources(page.XamlFilePath);
            catalog.ApplyToTree(page.RootContent, project.Diagnostics);
            catalog.ApplyToTree(page.FlyoutContent, project.Diagnostics);
            catalog.ApplyToTree(page.DetailContent, project.Diagnostics);
            ApplyCatalogToItemTemplates(catalog, page.RootContent, project.Diagnostics);
            StripAppliedStyleAttributes(page.RootContent);
            StripAppliedStyleAttributes(page.FlyoutContent);
            StripAppliedStyleAttributes(page.DetailContent);
        }
        catalog.UsePageResources(null);

        MauiDataBindingHoister.ApplyAfterStyles(project);
        MauiLocalizationHoister.Apply(project);
        ResolvePageNavigationOps(project);
        MauiInteractionHoister.Hoist(project);
        MauiTriggerParityHoister.Apply(project);
        MauiVideoHoister.Apply(project);
        MauiDataBindingHoister.WireExpanderTaps(project);
        SeedNamedObjectCollections(project);
        foreach (var seededPage in project.Pages)
            MauiVideoHoister.ResolveSeededResources(seededPage.ViewModel, project.StyleCatalog);
        MauiServiceLowering.Apply(project, csFiles);

        if (project.Pages.Count == 0)
        {
            var codeOnlyHierarchy = MauiClassHierarchyExtractor.TryDetect(fullRoot);
            if (codeOnlyHierarchy is not null)
            {
                project.CodeOnlyClassHierarchy = codeOnlyHierarchy;
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    codeOnlyHierarchy.SourceFile,
                    null,
                    "ClassHierarchy",
                    $"Detected code-only C# reflection page '{codeOnlyHierarchy.PageClassName}'; pre-extracted {codeOnlyHierarchy.Entries.Count} indented Microsoft.Maui.Controls types into pure TalkDSL data."));
            }
        }

        return project;
    }

    private static void InspectCsproj(string csprojPath, MauiProjectInfo project)
    {
        try
        {
            var doc = XDocument.Load(csprojPath);
            var rel = Path.GetRelativePath(project.RootDirectory, csprojPath);
            var useMaui = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "UseMaui")?.Value;
            if (!string.Equals(useMaui, "true", StringComparison.OrdinalIgnoreCase))
            {
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    rel,
                    null,
                    "UseMaui",
                    "Project file does not declare <UseMaui>true</UseMaui>; proceeding with best-effort XAML + MVVM migration."));
            }

            var packages = doc.Descendants()
                .Where(e => e.Name.LocalName == "PackageReference")
                .Select(e => e.Attribute("Include")?.Value)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Cast<string>()
                .ToList();

            foreach (var pkg in packages)
            {
                if (pkg.StartsWith("Microsoft.Maui", StringComparison.OrdinalIgnoreCase) ||
                    pkg.StartsWith("CommunityToolkit.Mvvm", StringComparison.OrdinalIgnoreCase) ||
                    pkg.StartsWith("Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Gap,
                    rel,
                    null,
                    $"NuGet:{pkg}",
                    $"External NuGet package '{pkg}' is not automatically migrated.",
                    "Expose needed APIs via talkdsl.interop.json / CSharpNativeAotLib or port to TalkDSL."));
            }
        }
        catch (Exception ex)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                Path.GetRelativePath(project.RootDirectory, csprojPath),
                null,
                "CsprojParse",
                $"Could not parse .csproj XML: {ex.Message}"));
        }
    }

    private static void NoteRemovedMauiArtifacts(string source, string relativePath, MauiProjectInfo project)
    {
        if (source.Contains("ConfigureMauiHandlers", StringComparison.Ordinal))
        {
            var handlerPattern = new Regex(
                @"AddHandler\s*\(\s*typeof\s*\(\s*[A-Za-z_][A-Za-z0-9_]*\s*\)\s*,\s*typeof\s*\(\s*(?<handler>[A-Za-z_][A-Za-z0-9_]*)\s*\)|AddHandler<\s*[^,>]+,\s*(?<handler>[A-Za-z_][A-Za-z0-9_]*)\s*>",
                RegexOptions.Compiled);
            foreach (Match m in handlerPattern.Matches(source))
            {
                var handler = m.Groups["handler"].Value;
                if (project.RemovedMauiHandlers.Contains(handler)) continue;
                project.RemovedMauiHandlers.Add(handler);
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    relativePath,
                    null,
                    "ConfigureMauiHandlers",
                    $"Dropped MAUI handler registration '{handler}'. The migrated module does not reference Microsoft.Maui or ConfigureMauiHandlers.",
                    "Flyout chrome is a static TalkDSL binding (SplitView / NavigationSplitView / ModalNavigationDrawer), not a MAUI handler."));
            }

            if (project.RemovedMauiHandlers.Count == 0)
            {
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    relativePath,
                    null,
                    "ConfigureMauiHandlers",
                    "Dropped ConfigureMauiHandlers. The migrated module has no Microsoft.Maui handler registrations."));
            }
        }

        if (source.Contains("DependencyService", StringComparison.Ordinal) ||
            source.Contains("ApplyStatusBar", StringComparison.Ordinal) ||
            source.Contains("IFlyoutChrome", StringComparison.Ordinal))
        {
            project.UsesFlyoutChrome = true;
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                relativePath,
                null,
                "FlyoutChrome",
                "Moved platform status-bar calls out of DependencyService / MAUI handlers into FlyoutChrome platform extensions (.ios.st, .android.st, .macos.st, .win.st) and talkdsl.interop.json static templates."));
        }
    }

    private static void AddCSharpBuiltPages(MauiProjectInfo project, string fullRoot, List<string> csFiles, List<string> xamlFiles)
    {
        var xamlNames = new HashSet<string>(
            xamlFiles.Select(f => Path.GetFileNameWithoutExtension(f)), StringComparer.Ordinal);
        var lowering = new MauiCSharpUiLowering(fullRoot, csFiles, project.Diagnostics);
        foreach (var lowered in lowering.LowerPages(xamlNames))
        {
            var rel = Path.GetRelativePath(fullRoot, lowered.CsFile);
            var parsed = MauiXamlParser.ParsePage(lowered.XamlPath, rel, project.Diagnostics);
            if (parsed is null)
                continue;
            parsed.CodeBehindFilePath = lowered.CsFile;
            InspectCodeBehind(lowered.CsFile, rel, parsed, project.Diagnostics);
            parsed.NavBarBackground ??= lowered.NavBarBackground;
            parsed.NavBarTextColor ??= lowered.NavBarTextColor;
            parsed.RefreshOnAppearing = lowered.RefreshOnAppearing;
            parsed.AppClassName = BuildAppClassName(
                parsed.PageName,
                project.ProjectName,
                project.UsesInsertPageNavigation || project.UsesPushPopNavigation || project.UsesModalNavigation);
            project.Pages.Add(parsed);
            MauiServiceLowering.MarkPackageHandled(project, "CommunityToolkit.Maui.Markup", "C# Markup pages were lowered to TalkDSL views.");
        }

        if (string.IsNullOrEmpty(project.EntryPageName) && lowering.EntryNavigationPage is { } entry)
            project.EntryPageName = entry.Page;
    }

    private static void DetectEntryPageFromAppCs(string appCsPath, MauiProjectInfo project)
    {
        var text = File.ReadAllText(appCsPath);
        var m = AppMainPageRegex.Match(text);
        if (!m.Success) m = CreateWindowPageRegex.Match(text);
        if (m.Success)
        {
            var candidate = m.Groups["page"].Value;
            if (!candidate.Equals("AppShell", StringComparison.OrdinalIgnoreCase))
                project.EntryPageName = candidate;
        }
    }

    private static void DetectEntryPageFromAppShell(string appShellPath, string relPath, MauiProjectInfo project)
    {
        try
        {
            var doc = XDocument.Load(appShellPath);
            var shellContents = doc.Descendants()
                .Where(e => e.Name.LocalName == "ShellContent")
                .ToList();

            if (shellContents.Count > 1)
            {
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Gap,
                    relPath,
                    null,
                    "AppShell",
                    $"AppShell defines {shellContents.Count} ShellContent routes; multi-page Shell navigation is not automatically wired in MVP.",
                    "Each ContentPage is emitted as its own SmalltalkMVUApp class; compose tabs/routes in a root MVU model. Pick a Gallery page in Projects.st #entryClass."));
            }

            project.ShellChrome = ParseShellChrome(doc);

            foreach (var shellContent in shellContents)
            {
                var contentTemplate = shellContent.Attribute("ContentTemplate")?.Value;
                if (string.IsNullOrWhiteSpace(contentTemplate))
                    continue;
                var m = Regex.Match(contentTemplate, @"DataTemplate\s+(?:[A-Za-z0-9_]+:)?(?<page>[A-Za-z_][A-Za-z0-9_]*)");
                if (!m.Success)
                    continue;
                var page = m.Groups["page"].Value;
                if (!project.ShellRoutePageNames.Contains(page, StringComparer.OrdinalIgnoreCase))
                    project.ShellRoutePageNames.Add(page);
            }

            if (project.ShellRoutePageNames.Count > 0)
                project.EntryPageName = project.ShellRoutePageNames[0];
        }
        catch
        {
        }
    }

    private static MauiShellChrome ParseShellChrome(XDocument doc)
    {
        var chrome = new MauiShellChrome();
        var root = doc.Root;
        if (root is null)
            return chrome;
        chrome.FlyoutBackgroundImage = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "FlyoutBackgroundImage")?.Value;
        var behavior = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName is "FlyoutBehavior" or "Shell.FlyoutBehavior")?.Value;
        chrome.FlyoutEnabled = string.IsNullOrWhiteSpace(behavior) ||
                               !behavior.Equals("Disabled", StringComparison.OrdinalIgnoreCase);

        var header = root.Elements().FirstOrDefault(e => e.Name.LocalName is "FlyoutHeader" or "Shell.FlyoutHeader");
        var headerView = header?.Elements().FirstOrDefault();
        if (headerView is not null)
            chrome.FlyoutHeaderClass = headerView.Name.LocalName;
        var footer = root.Elements().FirstOrDefault(e => e.Name.LocalName is "FlyoutFooter" or "Shell.FlyoutFooter");
        var footerView = footer?.Elements().FirstOrDefault();
        if (footerView is not null)
            chrome.FlyoutFooterClass = footerView.Name.LocalName;

        void AddContent(XElement content, string? tabGroup, string? tabTitle, string? flyoutTitle, string? flyoutIcon)
        {
            var template = content.Attribute("ContentTemplate")?.Value ?? "";
            var m = Regex.Match(template, @"DataTemplate\s+(?:[A-Za-z0-9_]+:)?(?<page>[A-Za-z_][A-Za-z0-9_]*)");
            if (!m.Success)
                return;
            chrome.Routes.Add(new MauiShellRoute
            {
                PageName = m.Groups["page"].Value,
                Title = content.Attribute("Title")?.Value ?? flyoutTitle ?? m.Groups["page"].Value,
                Route = content.Attribute("Route")?.Value ?? m.Groups["page"].Value,
                Icon = content.Attribute("Icon")?.Value,
                FlyoutIcon = flyoutIcon ?? content.Attribute("FlyoutIcon")?.Value ?? content.Attribute("Icon")?.Value,
                FlyoutTitle = flyoutTitle ?? content.Attribute("Title")?.Value,
                TabGroup = tabGroup,
                TabTitle = tabTitle
            });
        }

        foreach (var child in root.Elements())
        {
            var name = child.Name.LocalName;
            if (name.Equals("FlyoutItem", StringComparison.OrdinalIgnoreCase))
            {
                var asMultiple = string.Equals(
                    child.Attribute("FlyoutDisplayOptions")?.Value,
                    "AsMultipleItems",
                    StringComparison.OrdinalIgnoreCase);
                if (asMultiple)
                {
                    foreach (var nested in child.Elements())
                    {
                        if (nested.Name.LocalName.Equals("Tab", StringComparison.OrdinalIgnoreCase))
                        {
                            var tabTitle = nested.Attribute("Title")?.Value ?? "Tab";
                            var tabIcon = nested.Attribute("FlyoutIcon")?.Value ?? nested.Attribute("Icon")?.Value;
                            foreach (var content in nested.Elements().Where(e => e.Name.LocalName == "ShellContent"))
                                AddContent(content, tabTitle, content.Attribute("Title")?.Value, tabTitle, tabIcon);
                        }
                        else if (nested.Name.LocalName.Equals("ShellContent", StringComparison.OrdinalIgnoreCase))
                        {
                            AddContent(nested, null, null, nested.Attribute("Title")?.Value, nested.Attribute("FlyoutIcon")?.Value);
                        }
                    }
                }
                else
                {
                    var first = child.Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellContent");
                    if (first is not null)
                        AddContent(first, null, null, child.Attribute("Title")?.Value, child.Attribute("FlyoutIcon")?.Value);
                }
            }
            else if (name.Equals("TabBar", StringComparison.OrdinalIgnoreCase) ||
                     name.Equals("Tab", StringComparison.OrdinalIgnoreCase))
            {
                chrome.FlyoutEnabled = chrome.FlyoutEnabled && !name.Equals("TabBar", StringComparison.OrdinalIgnoreCase);
                foreach (var content in child.Descendants().Where(e => e.Name.LocalName == "ShellContent"))
                    AddContent(content, child.Attribute("Title")?.Value, content.Attribute("Title")?.Value, child.Attribute("Title")?.Value, child.Attribute("Icon")?.Value);
            }
            else if (name.Equals("ShellContent", StringComparison.OrdinalIgnoreCase))
            {
                AddContent(child, null, null, child.Attribute("Title")?.Value, child.Attribute("Icon")?.Value);
            }
            else if (name.Equals("MenuItem", StringComparison.OrdinalIgnoreCase))
            {
                chrome.MenuItems.Add(new MauiShellMenuItem
                {
                    Text = child.Attribute("Text")?.Value ?? "Menu",
                    Icon = child.Attribute("IconImageSource")?.Value ?? child.Attribute("Icon")?.Value,
                    Url = child.Attribute("CommandParameter")?.Value
                });
            }
        }

        return chrome;
    }

    private static void ResolveEntryPage(MauiProjectInfo project)
    {
        bool Exists(string? name) =>
            !string.IsNullOrWhiteSpace(name) &&
            project.Pages.Any(p => p.PageName.Equals(name, StringComparison.OrdinalIgnoreCase));

        // Prefer first AppShell route that has a migrated XAML page (skip code-only WelcomePage, etc.).
        foreach (var route in project.ShellRoutePageNames)
        {
            if (Exists(route))
            {
                project.EntryPageName = route;
                return;
            }
        }

        if (Exists(project.EntryPageName))
            return;

        // Shell galleries are often code-only (no XAML). Prefer a real sample page over alphabetical first.
        project.EntryPageName = project.Pages
            .FirstOrDefault(p => p.PageName.Equals("WelcomePage", StringComparison.OrdinalIgnoreCase))?.PageName
            ?? project.Pages.FirstOrDefault(p => p.PageName.Equals("MainPage", StringComparison.OrdinalIgnoreCase))?.PageName
            ?? project.Pages.FirstOrDefault(p => p.PageName.Contains("Gallery", StringComparison.OrdinalIgnoreCase))?.PageName
            ?? project.Pages.FirstOrDefault(p =>
                p.PageName.EndsWith("BehaviorPage", StringComparison.OrdinalIgnoreCase) &&
                p.ViewModel is not null)?.PageName
            ?? project.Pages.FirstOrDefault(p => p.ViewModel is not null)?.PageName
            ?? project.Pages.FirstOrDefault()?.PageName;

        if (project.ShellRoutePageNames.Count > 0 &&
            !Exists(project.ShellRoutePageNames[0]) &&
            !string.IsNullOrWhiteSpace(project.EntryPageName))
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                "AppShell.xaml",
                null,
                "EntryPage",
                $"AppShell starts at '{project.ShellRoutePageNames[0]}' (no XAML). Entry MVU set to '{project.EntryPageName}'. Change Projects.st #entryClass to another *PageApp."));
        }
    }

    private static void InspectCodeBehind(
        string codeBehindPath,
        string relPath,
        MauiPageInfo page,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var text = File.ReadAllText(codeBehindPath);
        var bcMatch = BindingContextNewRegex.Match(text);
        if (bcMatch.Success)
        {
            page.ExplicitBindingContextType = bcMatch.Groups["vm"].Value;
        }
        else
        {
            var ctorMatch = CtorVmParamRegex.Match(text);
            if (ctorMatch.Success)
                page.ExplicitBindingContextType = ctorMatch.Groups["vm"].Value;
        }

        if (text.Contains("UserAppTheme", StringComparison.Ordinal))
            page.UsesUserAppTheme = true;

        if (Regex.IsMatch(text, @"NavigationPage\.SetHasNavigationBar\s*\(\s*this\s*,\s*false\s*\)"))
            page.HideNavigationBar = true;

        // ControlGallery ButtonDemoPage: static clickTotal + "N button click(s)" label.
        if ((text.Contains("OnButtonClicked", StringComparison.Ordinal) ||
             text.Contains("clickTotal", StringComparison.Ordinal)) &&
            text.Contains("button click", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("ImageButton click", StringComparison.OrdinalIgnoreCase))
            page.HasButtonClickCounter = true;

        // ControlGallery ImageButtonDemoPage: clickTotal + "N ImageButton click(s)".
        if ((text.Contains("OnImageButtonClicked", StringComparison.Ordinal) ||
             (text.Contains("clickTotal", StringComparison.Ordinal) &&
              text.Contains("ImageButton", StringComparison.Ordinal))) &&
            text.Contains("ImageButton click", StringComparison.OrdinalIgnoreCase))
            page.HasImageButtonClickCounter = true;

        // ControlGallery RadioButtonDemoPage: CheckedChanged → "You have chosen: {Content}".
        if ((text.Contains("OnColorsRadioButtonCheckedChanged", StringComparison.Ordinal) ||
             text.Contains("OnFruitsRadioButtonCheckedChanged", StringComparison.Ordinal)) &&
            text.Contains("You have chosen:", StringComparison.Ordinal))
            page.HasRadioButtonChoiceLabels = true;

        // ControlGallery SearchBarDemoPage: SearchButtonPressed → resultsLabel property reflection.
        if ((text.Contains("OnSearchBarButtonPressed", StringComparison.Ordinal) ||
             text.Contains("SearchButtonPressed", StringComparison.Ordinal)) &&
            (text.Contains("resultsLabel", StringComparison.Ordinal) ||
             text.Contains("No .NET MAUI properties", StringComparison.Ordinal)))
            page.HasSearchBarPropertySearch = true;

        // ControlGallery SliderDemoPage: Label binds Source={x:Reference slider}, Path=Value.
        if (text.Contains("x:Reference", StringComparison.Ordinal) &&
            text.Contains("Path=Value", StringComparison.Ordinal) &&
            text.Contains("Slider value is", StringComparison.OrdinalIgnoreCase))
            page.HasSliderValueLabel = true;

        // ControlGallery StepperDemoPage: Label binds Source={x:Reference stepper}, Path=Value.
        if (text.Contains("x:Reference", StringComparison.Ordinal) &&
            text.Contains("Path=Value", StringComparison.Ordinal) &&
            text.Contains("Stepper value is", StringComparison.OrdinalIgnoreCase))
            page.HasStepperValueLabel = true;

        // ControlGallery SwitchDemoPage: DataTrigger on Switch IsToggled → True/False label.
        if (text.Contains("Switch is now True", StringComparison.Ordinal) &&
            text.Contains("Switch is now False", StringComparison.Ordinal) &&
            (text.Contains("Path=IsToggled", StringComparison.Ordinal) ||
             text.Contains("IsToggled", StringComparison.Ordinal)))
            page.HasSwitchIsToggledLabel = true;

        // ControlGallery ActivityIndicatorDemoPage: IsRunning ← runningSwitch.IsToggled.
        if (text.Contains("ActivityIndicator", StringComparison.Ordinal) &&
            text.Contains("runningSwitch", StringComparison.Ordinal) &&
            (text.Contains("IsRunning", StringComparison.Ordinal) ||
             text.Contains("Path=IsToggled", StringComparison.Ordinal)))
            page.HasActivityIndicatorRunningSwitch = true;

        // ControlGallery ProgressBarDemoPage: timer Progress += 0.01; Label {0:P0} complete.
        if (text.Contains("ProgressBar", StringComparison.Ordinal) &&
            ((text.Contains("Progress +=", StringComparison.Ordinal) ||
              text.Contains("CreateTimer", StringComparison.Ordinal)) ||
             (text.Contains("Path=Progress", StringComparison.Ordinal) &&
              text.Contains("{0:P0}", StringComparison.Ordinal))))
            page.HasProgressBarTimerDemo = true;

        // ControlGallery IndicatorViewDemoPage: CarouselView IndicatorView= + IndicatorView.
        if (text.Contains("IndicatorView", StringComparison.Ordinal) &&
            text.Contains("CarouselView", StringComparison.Ordinal))
            page.HasIndicatorCarouselDemo = true;

        // Animations BotImg demos only — ignore ribbon/celebration RotateToAsync (BugSweeper MainPage).
        var hasBotImgAnim =
            Regex.IsMatch(text, @"BotImg\.(Fade|Rotate|Scale|Translate)ToAsync\s*\(") ||
            (text.Contains("x:Name=\"BotImg\"", StringComparison.Ordinal) &&
             (text.Contains("FadeToAsync", StringComparison.Ordinal) ||
              text.Contains("RotateToAsync", StringComparison.Ordinal) ||
              text.Contains("ScaleToAsync", StringComparison.Ordinal) ||
              text.Contains("TranslateToAsync", StringComparison.Ordinal)));
        if (hasBotImgAnim && text.Contains("FadeToAsync", StringComparison.Ordinal))
        {
            page.HasFadeToAsyncDemo = true;
            page.BotAnimDemo = "fade";
        }
        else if (hasBotImgAnim && text.Contains("RotateToAsync", StringComparison.Ordinal))
            page.BotAnimDemo = "rotate";
        else if (hasBotImgAnim && text.Contains("TranslateToAsync", StringComparison.Ordinal))
            page.BotAnimDemo = "translate";
        else if (hasBotImgAnim && text.Contains("ScaleToAsync", StringComparison.Ordinal))
            page.BotAnimDemo = "scale";
        // Animations CustomAnimationPage: this.ColorTo(…, GetRandomColour(), c => BackgroundColor = c)
        // Prefer ".ColorTo(" so BackgroundColorTo / TextColorTo toolkit demos stay separate.
        else if (Regex.IsMatch(text, @"\.ColorTo\s*\("))
            page.BotAnimDemo = "colorPage";

        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match list in DemoListRegex.Matches(text))
        {
            var listName = list.Groups["list"].Value.Trim();
            foreach (Match m in DemoInfoCtorRegex.Matches(list.Groups["body"].Value))
            {
                if (TryAddDemo(page, m, listName))
                    listed.Add(m.Groups["title"].Value.Trim());
            }
        }

        foreach (Match m in DemoInfoCtorRegex.Matches(text))
        {
            var title = m.Groups["title"].Value.Trim();
            if (listed.Contains(title))
                continue;
            TryAddDemo(page, m, listName: null);
        }

        // Note non-trivial event handlers in code-behind if present.
        var eventHandlerMatches = Regex.Matches(text, @"private\s+(?:async\s+)?void\s+(?<name>On[A-Za-z0-9_]+)\s*\(");
        foreach (Match m in eventHandlerMatches)
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                relPath,
                null,
                m.Groups["name"].Value,
                $"Code-behind event handler '{m.Groups["name"].Value}' detected. MVP prioritizes MVVM Commands; migrate custom code-behind logic into update:model:."));
        }
    }

    private static void ApplyCatalogToItemTemplates(
        MauiStyleCatalog catalog,
        MauiXamlNode? node,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        if (node is null)
            return;
        if (node.ItemTemplate is not null)
        {
            catalog.ApplyToTree(node.ItemTemplate, diagnostics);
            ApplyCatalogToItemTemplates(catalog, node.ItemTemplate, diagnostics);
        }
        if (node.InvalidItemTemplate is not null)
        {
            catalog.ApplyToTree(node.InvalidItemTemplate, diagnostics);
            ApplyCatalogToItemTemplates(catalog, node.InvalidItemTemplate, diagnostics);
        }
        foreach (var child in node.Children)
            ApplyCatalogToItemTemplates(catalog, child, diagnostics);
        StripAppliedStyleAttributes(node.ItemTemplate);
        StripAppliedStyleAttributes(node.InvalidItemTemplate);
    }

    /// <summary>
    /// Style stays on the node through the second catalog pass so keyed styles such as
    /// TonalButton still override the implicit Button style. Emit does not use Style.
    /// </summary>
    private static void StripAppliedStyleAttributes(MauiXamlNode? node)
    {
        if (node is null)
            return;
        node.Attributes.Remove("Style");
        StripAppliedStyleAttributes(node.ItemTemplate);
        StripAppliedStyleAttributes(node.InvalidItemTemplate);
        StripAppliedStyleAttributes(node.Header);
        StripAppliedStyleAttributes(node.Footer);
        foreach (var child in node.Children)
            StripAppliedStyleAttributes(child);
    }

    /// <summary>
    /// DataBindingDemos keeps DemoInfo rows in DemoCatalog.cs, not on MainPage.xaml.cs.
    /// Pages that read DemoCatalog inherit those rows so the home gallery remigrates.
    /// </summary>
    private static void HarvestSharedDemoCatalog(MauiProjectInfo project)
    {
        var catalogFiles = Directory.GetFiles(project.RootDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnoredPath(project.RootDirectory, f) && !f.EndsWith(".xaml.cs", StringComparison.OrdinalIgnoreCase))
            .Select(f => File.ReadAllText(f))
            .Where(t => t.Contains("DemoInfo", StringComparison.Ordinal) && t.Contains("typeof(", StringComparison.Ordinal))
            .ToList();
        if (catalogFiles.Count == 0)
            return;

        var categories = new Dictionary<string, (string Name, string Accent)>(StringComparer.Ordinal);
        var demos = new List<MauiDemoEntry>();
        foreach (var text in catalogFiles)
        {
            foreach (Match cat in Regex.Matches(
                         text,
                         @"(?:var|DemoCategory)\s+(?<var>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*new\s+DemoCategory\s*\(\s*""(?<name>[^""]+)""\s*,\s*AccentColor\s*\(\s*""(?<accent>[^""]+)"""))
            {
                categories[cat.Groups["var"].Value] = (cat.Groups["name"].Value, cat.Groups["accent"].Value);
            }
            foreach (Match m in DemoInfoCtorRegex.Matches(text))
            {
                var title = m.Groups["title"].Value.Trim();
                var pageType = m.Groups["page"].Value.Trim();
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(pageType))
                    continue;
                var glyph = m.Groups["glyph"].Success && m.Groups["glyph"].Length > 0
                    ? m.Groups["glyph"].Value.Trim()
                    : m.Groups["glyphLit"].Value.Trim();
                var accentVar = m.Groups["accent"].Success ? m.Groups["accent"].Value.Trim() : null;
                var accent = accentVar is not null && categories.TryGetValue(accentVar, out var catInfo)
                    ? catInfo.Accent
                    : accentVar;
                var listName = accentVar is not null && categories.TryGetValue(accentVar, out var named)
                    ? named.Name
                    : "Demos";
                if (demos.Any(d => d.Title.Equals(title, StringComparison.Ordinal) && d.PageType.Equals(pageType, StringComparison.OrdinalIgnoreCase)))
                    continue;
                demos.Add(new MauiDemoEntry(title, m.Groups["desc"].Value.Trim(), pageType, glyph, accent, listName));
            }
        }
        if (demos.Count == 0)
            return;

        foreach (var page in project.Pages)
        {
            if (page.DemoEntries.Count > 0)
                continue;
            if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
                continue;
            var code = File.ReadAllText(page.CodeBehindFilePath);
            if (!code.Contains("DemoCatalog", StringComparison.Ordinal))
                continue;
            page.DemoEntries.AddRange(demos);
        }
    }

    private static bool TryAddDemo(MauiPageInfo page, Match m, string? listName)
    {
        var title = m.Groups["title"].Value.Trim();
        var desc = m.Groups["desc"].Value.Trim();
        var pageType = m.Groups["page"].Value.Trim();
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(pageType))
            return false;
        var glyph = m.Groups["glyph"].Success && m.Groups["glyph"].Length > 0
            ? m.Groups["glyph"].Value.Trim()
            : m.Groups["glyphLit"].Value.Trim();
        var accent = m.Groups["accent"].Success ? m.Groups["accent"].Value.Trim() : null;
        page.DemoEntries.Add(new MauiDemoEntry(title, desc, pageType, glyph, accent, listName));
        return true;
    }

    private static void SeedNamedObjectCollections(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            var vm = page.ViewModel;
            if (vm is not null && !string.IsNullOrWhiteSpace(vm.FilePath) && File.Exists(vm.FilePath))
            {
                var text = File.ReadAllText(vm.FilePath);
                foreach (var prop in vm.Properties.Where(p => p.IsCollection))
                {
                    if (!string.IsNullOrWhiteSpace(prop.TalkDSLDefault) &&
                        prop.TalkDSLDefault != "#( )" &&
                        prop.TalkDSLDefault != "''")
                        continue;
                    var seed = SeedObjectInitializerList(text, prop.ClrName);
                    if (seed is not null)
                        prop.TalkDSLDefault = seed;
                }
            }

            SeedCollectionViews(page, project.RootDirectory);
        }

        // After every page is seeded: navigationData pages read rows seeded by the page that pushes them.
        var seedsByKey = project.Pages
            .Where(p => p.ViewModel is not null)
            .SelectMany(p => p.ViewModel!.Properties)
            .GroupBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join(" ", g.Select(p => p.TalkDSLDefault)), StringComparer.Ordinal);
        foreach (var page in project.Pages)
            ApplyEnumConverterKeys(page.RootContent, seedsByKey, EnumConverterCatalog.For(project.RootDirectory));
    }

    private static void SeedCollectionViews(MauiPageInfo page, string rootDirectory)
    {
        StampSearchHandler(page);
        if (page.ViewModel is null)
            return;
        var code = !string.IsNullOrWhiteSpace(page.CodeBehindFilePath) && File.Exists(page.CodeBehindFilePath)
            ? File.ReadAllText(page.CodeBehindFilePath)
            : "";
        if (page.ViewModel is not null &&
            !string.IsNullOrWhiteSpace(page.ViewModel.FilePath) &&
            File.Exists(page.ViewModel.FilePath))
            code += "\n" + File.ReadAllText(page.ViewModel.FilePath);
        SeedFromFakeServices(page, code, rootDirectory);
        WalkCollection(page.RootContent, page, code, rootDirectory);
        ApplyEnumConverterColors(page.RootContent, EnumConverterCatalog.For(rootDirectory));
        StampSearchHandler(page);
    }

    /// <summary>
    /// <c>BackgroundColor="{Binding SuggestionType, Converter={StaticResource SuggestionTypeToColorConverter}}"</c>
    /// whose converter switches over an enum → live <c>ssBackgroundExpr</c> on the enum member name.
    /// </summary>
    private static void ApplyEnumConverterColors(MauiXamlNode? node, EnumConverterCatalog catalog)
    {
        if (node is null)
            return;
        if (!node.Attributes.ContainsKey("ssBackgroundExpr") &&
            node.Bindings.TryGetValue("BackgroundColor", out var bind) &&
            !string.IsNullOrWhiteSpace(bind.Path) && bind.Path != "." &&
            Regex.Match(bind.RawExpression ?? "", @"Converter\s*=\s*\{\s*StaticResource\s+(?<k>[A-Za-z_][A-Za-z0-9_]*)\s*\}") is { Success: true } conv &&
            catalog.Converters.TryGetValue(conv.Groups["k"].Value, out var map) &&
            map.Cases.Values.All(v => v.StartsWith('#')))
        {
            var key = MauiNaming.ToCamelCase(bind.Path);
            var expr = MauiNaming.EscapeSmalltalkString(map.Default is { } d && d.StartsWith('#') ? d : "#00000000");
            foreach (var (member, color) in map.Cases.Reverse())
                expr = $"(((model at: #{key}) asString = '{member}') ifTrue: [ '{color}' ] ifFalse: [ {expr} ])";
            node.Attributes["ssBackgroundExpr"] = expr;
        }
        foreach (var child in node.Children)
            ApplyEnumConverterColors(child, catalog);
        ApplyEnumConverterColors(node.ItemTemplate, catalog);
        ApplyEnumConverterColors(node.InvalidItemTemplate, catalog);
        ApplyEnumConverterColors(node.Header, catalog);
        ApplyEnumConverterColors(node.Footer, catalog);
    }

    /// <summary>
    /// Inside item templates, <c>Source="{Binding Type, Converter={StaticResource NotificationTypeToIconConverter}}"</c>
    /// reads the row key seeded with that converter's output (<see cref="EnumConverterCatalog.ConvertedKey"/>), so two
    /// converters over the same enum field show different values.
    /// </summary>
    private static void ApplyEnumConverterKeys(
        MauiXamlNode? node,
        IReadOnlyDictionary<string, string> seedsByKey,
        EnumConverterCatalog catalog)
    {
        if (node is null)
            return;
        if (node.ItemTemplate is not null || node.InvalidItemTemplate is not null)
        {
            var seeds = node.Bindings.TryGetValue("ItemsSource", out var items) &&
                        seedsByKey.TryGetValue(MauiNaming.ToCamelCase(items.Path), out var s)
                ? s
                : "";
            RewriteConvertedBindings(node.ItemTemplate, seeds, catalog);
            RewriteConvertedBindings(node.InvalidItemTemplate, seeds, catalog);
        }
        foreach (var child in node.Children)
            ApplyEnumConverterKeys(child, seedsByKey, catalog);
        ApplyEnumConverterKeys(node.Header, seedsByKey, catalog);
        ApplyEnumConverterKeys(node.Footer, seedsByKey, catalog);
    }

    private static void RewriteConvertedBindings(MauiXamlNode? node, string seeds, EnumConverterCatalog catalog)
    {
        if (node is null || seeds.Length == 0)
            return;
        foreach (var (attr, bind) in node.Bindings.ToList())
        {
            if (string.IsNullOrWhiteSpace(bind.Path) || bind.Path == "." || bind.Path.Contains('.') ||
                (attr == "BackgroundColor" && node.Attributes.ContainsKey("ssBackgroundExpr")))
                continue;
            var conv = Regex.Match(bind.RawExpression ?? "",
                @"Converter\s*=\s*\{\s*StaticResource\s+(?<k>[A-Za-z_][A-Za-z0-9_]*)\s*\}");
            if (conv.Success && catalog.ConverterEnumTypes.ContainsKey(conv.Groups["k"].Value) &&
                seeds.Contains("#" + EnumConverterCatalog.ConvertedKey(bind.Path, conv.Groups["k"].Value) + " ->", StringComparison.Ordinal))
                node.Bindings[attr] = bind with { Path = bind.Path + conv.Groups["k"].Value };
        }
        foreach (var child in node.Children)
            RewriteConvertedBindings(child, seeds, catalog);
    }

    /// <summary>
    /// <c>Suggestions = await suggestionService.GetSuggestionsAsync(…)</c> with a <c>Fake*</c> class that
    /// returns literal rows (the app's <c>UseFakes</c> path) → seed <c>#suggestions</c> from those rows.
    /// Also follows <c>var hotels = await svc.SearchAsync(…); Hotels = hotels.ToObservableRangeCollection();</c>
    /// and <c>new List&lt;string&gt;(cities.Select(c =&gt; c.ToString()))</c> (rows become <c>#value</c> strings
    /// formatted by the model's interpolated <c>ToString</c>).
    /// A collection filled by <c>foreach (var s in Suggestions) CustomPins.Add(new CustomPin { Label = s.Name, … })</c>
    /// is seeded by projecting the seeded rows.
    /// </summary>
    private static void SeedFromFakeServices(MauiPageInfo page, string code, string rootDirectory)
    {
        var vm = page.ViewModel;
        if (vm is null || string.IsNullOrWhiteSpace(code))
            return;
        foreach (Match nav in Regex.Matches(code,
                     @"\b(?<p>[A-Z][A-Za-z0-9_]*)\s*=\s*(?:\([^()]*\)\s*)?navigationData\b"))
        {
            if (vm.Properties.FirstOrDefault(p => p.ClrName == nav.Groups["p"].Value) is { } navProp)
                page.NavigationDataKeys.Add(navProp.Key);
        }
        var seeded = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
        foreach (var prop in vm.Properties.Where(p => p.IsCollection && p.TalkDSLDefault is "#( )" or "" or "''"))
        {
            var rows = FakeRowsForProperty(prop.ClrName, code, rootDirectory);
            if (rows.Count == 0)
                continue;
            prop.TalkDSLDefault = SeedRows(rows);
            seeded[prop.ClrName] = rows;
        }
        if (seeded.Count == 0)
            return;

        foreach (Match loop in Regex.Matches(
                     code,
                     @"foreach\s*\(\s*var\s+(?<v>[A-Za-z_][A-Za-z0-9_]*)\s+in\s+(?<src>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*\{\s*(?<dst>[A-Za-z_][A-Za-z0-9_]*)\.Add\s*\(\s*new\s+[A-Za-z_][A-Za-z0-9_\.]*\s*\{(?<fields>[^{}]*)\}"))
        {
            if (!seeded.TryGetValue(loop.Groups["src"].Value, out var sourceRows))
                continue;
            var target = vm.Properties.FirstOrDefault(p =>
                p.IsCollection && p.ClrName == loop.Groups["dst"].Value && p.TalkDSLDefault is "#( )" or "" or "''");
            if (target is null)
                continue;
            var v = Regex.Escape(loop.Groups["v"].Value);
            var fields = loop.Groups["fields"].Value;
            var projected = new List<Dictionary<string, string>>();
            foreach (var src in sourceRows)
            {
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match f in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*" + v + @"\.(?<m>[A-Za-z_][A-Za-z0-9_]*)\s*(?:,|$)"))
                {
                    if (src.TryGetValue(MauiNaming.ToCamelCase(f.Groups["m"].Value), out var value))
                        row[MauiNaming.ToCamelCase(f.Groups["name"].Value)] = value;
                }
                // Position = new Position(s.Latitude, s.Longitude) → flat #latitude / #longitude.
                var position = Regex.Match(fields,
                    @"=\s*new\s+[A-Za-z_][A-Za-z0-9_\.]*(?:Position|Location)\s*\(\s*" + v + @"\.(?<a>[A-Za-z_][A-Za-z0-9_]*)\s*,\s*" + v + @"\.(?<b>[A-Za-z_][A-Za-z0-9_]*)\s*\)");
                if (position.Success &&
                    src.TryGetValue(MauiNaming.ToCamelCase(position.Groups["a"].Value), out var lat) &&
                    src.TryGetValue(MauiNaming.ToCamelCase(position.Groups["b"].Value), out var lon))
                {
                    row["latitude"] = lat;
                    row["longitude"] = lon;
                }
                if (row.Count > 0)
                    projected.Add(row);
            }
            if (projected.Count > 0)
                target.TalkDSLDefault = SeedRows(projected);
        }
    }

    private static List<Dictionary<string, string>> FakeRowsForProperty(string clrName, string code, string rootDirectory)
    {
        var prop = Regex.Escape(clrName);
        var direct = Regex.Match(code,
            @"\b" + prop + @"\s*=\s*await\s+[A-Za-z_][A-Za-z0-9_]*\.(?<m>[A-Za-z_][A-Za-z0-9_]*)\s*\(");
        if (direct.Success)
            return HarvestFakeServiceRows(rootDirectory, direct.Groups["m"].Value).Select(r => r.Row).ToList();

        foreach (Match assign in Regex.Matches(code, @"\b" + prop + @"\s*=\s*(?<rhs>[^;]+);"))
        {
            var rhs = assign.Groups["rhs"].Value;
            var asText = Regex.Match(rhs,
                @"(?<v>[A-Za-z_][A-Za-z0-9_]*)\s*\.\s*Select\s*\(\s*(?<a>[A-Za-z_][A-Za-z0-9_]*)\s*=>\s*\k<a>\s*\.\s*ToString\s*\(\s*\)\s*\)");
            var source = asText.Success
                ? asText
                : Regex.Match(rhs,
                    @"^\s*(?:new\s+[A-Za-z_][A-Za-z0-9_\.]*(?:\s*<[^()]*>)?\s*\(\s*(?<v>[A-Za-z_][A-Za-z0-9_]*)\s*\)" +
                    @"|(?<v>[A-Za-z_][A-Za-z0-9_]*)\s*\.\s*(?:ToObservableRangeCollection|ToObservableCollection|ToList|ToArray|AsEnumerable)\s*\(\s*\))\s*$");
            if (!source.Success)
                continue;
            var call = Regex.Match(code,
                @"\b" + Regex.Escape(source.Groups["v"].Value) +
                @"\s*=\s*await\s+[A-Za-z_][A-Za-z0-9_]*\.(?<m>[A-Za-z_][A-Za-z0-9_]*)\s*\(");
            if (!call.Success)
                continue;
            var rows = HarvestFakeServiceRows(rootDirectory, call.Groups["m"].Value);
            if (rows.Count == 0)
                continue;
            if (!asText.Success)
                return rows.Select(r => r.Row).ToList();
            var texts = new List<Dictionary<string, string>>();
            foreach (var (type, row) in rows)
            {
                var text = FormatWithModelToString(rootDirectory, type, row);
                if (text is null)
                    return new List<Dictionary<string, string>>();
                texts.Add(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["value"] = text });
            }
            return texts;
        }
        return new List<Dictionary<string, string>>();
    }

    /// <summary>
    /// Rows a <c>Fake*</c> service method returns: object initializers in its body, or the static
    /// list it returns by name (<c>return hotels;</c>, <c>return hotels.Where(…)</c>).
    /// </summary>
    private static List<(string Type, Dictionary<string, string> Row)> HarvestFakeServiceRows(string rootDirectory, string method)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(rootDirectory, "Fake*.cs", SearchOption.AllDirectories))
            {
                if (IsIgnoredPath(rootDirectory, file))
                    continue;
                var text = File.ReadAllText(file);
                var decl = Regex.Match(text,
                    @"^[ \t]*(?:public|internal|private|protected)\b[^\n;=]*?\b" + Regex.Escape(method) + @"\s*\(",
                    RegexOptions.Multiline);
                if (!decl.Success)
                    continue;
                var body = MethodBody(text, decl.Index + decl.Length - 1);
                if (body is null)
                    continue;
                var objects = TopLevelObjects(body);
                if (objects.Count == 0 &&
                    Regex.Match(body, @"\breturn\s+(?:Task\.FromResult\s*\(\s*)?(?<id>[A-Za-z_][A-Za-z0-9_]*)\b") is { Success: true } ret)
                {
                    var field = Regex.Match(text,
                        @"\b" + Regex.Escape(ret.Groups["id"].Value) + @"\s*=\s*new\b[^;{]*\{");
                    if (field.Success && BalancedInner(text, field.Index + field.Length - 1, out _) is { } list)
                        objects = TopLevelObjects(list);
                }
                var rows = new List<(string, Dictionary<string, string>)>();
                foreach (var (type, fields) in objects)
                {
                    var row = ParseRowFields(fields, rootDirectory);
                    if (row.Count > 0)
                        rows.Add((type, row));
                }
                if (rows.Count > 0)
                    return rows;
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return new List<(string, Dictionary<string, string>)>();
    }

    /// <summary>Body after a declaration's <c>(</c>: a <c>{ … }</c> block or an <c>=&gt; …;</c> expression.</summary>
    private static string? MethodBody(string text, int openParen)
    {
        var depth = 0;
        var i = openParen;
        for (; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) break;
        }
        for (i++; i < text.Length && char.IsWhiteSpace(text[i]); i++)
        {
        }
        if (i >= text.Length)
            return null;
        if (text[i] == '{')
            return BalancedInner(text, i, out _);
        if (text[i] == '=' && i + 1 < text.Length && text[i + 1] == '>')
        {
            var end = text.IndexOf(';', i);
            return end < 0 ? null : text[(i + 2)..end];
        }
        return null;
    }

    /// <summary>Text between the brace at <paramref name="open"/> and its match, skipping string literals.</summary>
    private static string? BalancedInner(string text, int open, out int close)
    {
        close = -1;
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                for (i++; i < text.Length && text[i] != '"'; i++)
                {
                    if (text[i] == '\\')
                        i++;
                }
                continue;
            }
            if (c == '\'' && i + 2 < text.Length)
            {
                i += text[i + 1] == '\\' ? 3 : 2;
                continue;
            }
            if (c == '{')
                depth++;
            else if (c == '}' && --depth == 0)
            {
                close = i;
                return text[(open + 1)..i];
            }
        }
        return null;
    }

    private static readonly Regex ObjectInitializerStart = new(
        @"new\s+(?<type>[A-Za-z_][A-Za-z0-9_\.]*)\s*(?:\(\s*\))?\s*\{", RegexOptions.Compiled);

    /// <summary>
    /// <c>new T { … }</c> initializers at the outer level of <paramref name="code"/> with nested blocks
    /// (<c>Services = new List&lt;Service&gt; { … }</c>) removed from their field text.
    /// </summary>
    private static List<(string Type, string Fields)> TopLevelObjects(string code)
    {
        var objects = new List<(string, string)>();
        var at = 0;
        while (at < code.Length && ObjectInitializerStart.Match(code, at) is { Success: true } m)
        {
            var inner = BalancedInner(code, m.Index + m.Length - 1, out var close);
            if (inner is null)
                break;
            var type = m.Groups["type"].Value;
            objects.Add((type[(type.LastIndexOf('.') + 1)..], StripNestedBlocks(inner)));
            at = close + 1;
        }
        return objects;
    }

    private static string StripNestedBlocks(string fields)
    {
        var sb = new System.Text.StringBuilder(fields.Length);
        var at = 0;
        while (at < fields.Length)
        {
            var open = fields.IndexOf('{', at);
            if (open < 0)
            {
                sb.Append(fields, at, fields.Length - at);
                break;
            }
            sb.Append(fields, at, open - at);
            if (BalancedInner(fields, open, out var close) is null)
                break;
            at = close + 1;
        }
        return sb.ToString();
    }

    /// <summary><c>public override string ToString() =&gt; $"{Name}, {Country}";</c> applied to a seeded row.</summary>
    private static string? FormatWithModelToString(string rootDirectory, string type, Dictionary<string, string> row)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(rootDirectory, type + ".cs", SearchOption.AllDirectories))
            {
                if (IsIgnoredPath(rootDirectory, file))
                    continue;
                var fmt = Regex.Match(File.ReadAllText(file),
                    @"string\s+ToString\s*\(\s*\)\s*(?:=>|\{\s*return)\s*\$""(?<f>[^""]*)""");
                if (!fmt.Success)
                    continue;
                var missing = false;
                var text = Regex.Replace(fmt.Groups["f"].Value, @"\{(?<p>[A-Za-z_][A-Za-z0-9_]*)\}", m =>
                {
                    if (row.TryGetValue(MauiNaming.ToCamelCase(m.Groups["p"].Value), out var v))
                        return v;
                    missing = true;
                    return "";
                });
                return missing ? null : text;
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return null;
    }

    private static void StampSearchHandler(MauiPageInfo page)
    {
        if (string.IsNullOrWhiteSpace(page.XamlFilePath) || !File.Exists(page.XamlFilePath))
            return;
        var text = File.ReadAllText(page.XamlFilePath);
        if (!text.Contains("SearchHandler", StringComparison.OrdinalIgnoreCase))
            return;
        var placeholder = Regex.Match(
            text,
            @"SearchHandler\b[^>]*\bPlaceholder\s*=\s*""(?<p>[^""]+)""",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        page.SearchPlaceholder = placeholder.Success ? placeholder.Groups["p"].Value : "Search";
        var shows = Regex.Match(
            text,
            @"SearchHandler\b[^>]*\bShowsResults\s*=\s*""(?<s>[^""]+)""",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        page.SearchShowsResults = !shows.Success ||
                                  shows.Groups["s"].Value.Equals("True", StringComparison.OrdinalIgnoreCase);
    }

    private static void WalkCollection(MauiXamlNode? node, MauiPageInfo page, string code, string rootDirectory)
    {
        if (node is null)
            return;
        if (node.ElementName is "CollectionView" or "ListView" or "CarouselView")
        {
            var path = "Items";
            if (node.Bindings.TryGetValue("ItemsSource", out var bind) &&
                !string.IsNullOrWhiteSpace(bind.Path) &&
                bind.Path != ".")
                path = bind.Path;
            var prop = page.ViewModel!.Properties.FirstOrDefault(p =>
                p.ClrName.Equals(path, StringComparison.OrdinalIgnoreCase) ||
                p.Key.Equals(MauiNaming.ToCamelCase(path), StringComparison.OrdinalIgnoreCase));
            if (prop is null)
            {
                prop = new MauiStateProperty
                {
                    ClrName = path,
                    Key = MauiNaming.ToCamelCase(path),
                    TypeName = "ObservableCollection<object>",
                    IsCollection = true,
                    TalkDSLDefault = "#( )",
                    SourceFile = page.XamlFilePath
                };
                page.ViewModel.Properties.Add(prop);
            }

            if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) ||
                prop.TalkDSLDefault is "#( )" or "''")
            {
                node.Attributes.TryGetValue("ItemsSource", out var itemsSource);
                if (!string.IsNullOrWhiteSpace(itemsSource) &&
                    itemsSource.Contains("NamedColor.All", StringComparison.OrdinalIgnoreCase))
                {
                    prop.IsCollection = true;
                    prop.TalkDSLDefault = "'' mauiNamedColorCatalog";
                    foreach (var child in node.Children)
                        WalkCollection(child, page, code, rootDirectory);
                    if (node.ItemTemplate is not null)
                        WalkCollection(node.ItemTemplate, page, code, rootDirectory);
                    return;
                }
                var rows = node.StaticItems.Count > 0
                    ? node.StaticItems
                    : HarvestXStaticRows(itemsSource ?? "", rootDirectory);
                if (rows.Count == 0)
                    rows = HarvestCodeBehindRows(code, rootDirectory);
                if (rows.Count > 0)
                {
                    var namesOnly = node.ItemTemplate is null && node.InvalidItemTemplate is null;
                    prop.IsCollection = true;
                    prop.TalkDSLDefault = namesOnly
                        ? "#( " + string.Join(" ", rows.Select(r => MauiNaming.EscapeSmalltalkString(DisplayName(r)))) + " )"
                        : SeedRows(rows);
                }
            }
        }

        foreach (var child in node.Children)
            WalkCollection(child, page, code, rootDirectory);
    }

    /// <summary>
    /// <c>ItemsSource="{x:Static data:CatData.Cats}"</c> → rows from <c>Cats.Add(new Animal { ... })</c>.
    /// </summary>
    private static List<Dictionary<string, string>> HarvestXStaticRows(string itemsSource, string rootDirectory)
    {
        var rows = new List<Dictionary<string, string>>();
        if (string.IsNullOrWhiteSpace(itemsSource) ||
            !itemsSource.Contains("x:Static", StringComparison.OrdinalIgnoreCase))
            return rows;
        var match = Regex.Match(
            itemsSource,
            @"x:Static\s+(?:[A-Za-z_][A-Za-z0-9_]*:)?(?<type>[A-Za-z_][A-Za-z0-9_]*)\.(?<prop>[A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.IgnoreCase);
        if (!match.Success)
            return rows;
        var typeName = match.Groups["type"].Value;
        string? file = null;
        try
        {
            file = Directory.GetFiles(rootDirectory, typeName + ".cs", SearchOption.AllDirectories)
                .FirstOrDefault(f => !IsIgnoredPath(rootDirectory, f));
        }
        catch
        {
            return rows;
        }
        if (file is null || !File.Exists(file))
            return rows;
        return HarvestCodeBehindRows(File.ReadAllText(file), rootDirectory);
    }

    private static List<Dictionary<string, string>> HarvestCodeBehindRows(string code, string? rootDirectory = null)
    {
        var rows = new List<Dictionary<string, string>>();
        if (string.IsNullOrWhiteSpace(code))
            return rows;
        foreach (Match block in Regex.Matches(code, @"new\s+[A-Za-z_][A-Za-z0-9_\.]*\s*\{(?<fields>[^{}]*)\}", RegexOptions.Singleline))
        {
            var row = ParseRowFields(block.Groups["fields"].Value, rootDirectory);
            if (row.Count > 0)
                rows.Add(row);
        }
        return rows;
    }

    /// <summary>Marks a seeded row value as a TalkDSL expression rather than a string literal.</summary>
    private const string SeedExpressionPrefix = "\u0001";

    private static Dictionary<string, string> ParseRowFields(string fields, string? rootDirectory)
    {
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        {
            foreach (Match field in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*""(?<value>[^""]*)"""))
                row[MauiNaming.ToCamelCase(field.Groups["name"].Value)] = field.Groups["value"].Value;
            foreach (Match field in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<value>-?\d+(?:\.\d+)?)[fFdDmM]?\s*(?:,|$)"))
                row[MauiNaming.ToCamelCase(field.Groups["name"].Value)] = field.Groups["value"].Value;
            // Picture = Device.RuntimePlatform == Device.UWP ? "Assets/img_1.png" : "img_1" → mobile branch.
            foreach (Match field in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*[^,""?]+\?\s*""[^""]*""\s*:\s*""(?<value>[^""]*)"""))
                row[MauiNaming.ToCamelCase(field.Groups["name"].Value)] = field.Groups["value"].Value;
            foreach (Match field in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<value>true|false)\b", RegexOptions.IgnoreCase))
                row[MauiNaming.ToCamelCase(field.Groups["name"].Value)] = field.Groups["value"].Value.ToLowerInvariant();
            if (rootDirectory is not null)
            {
                foreach (Match field in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<type>[A-Z][A-Za-z0-9_]*)\.(?<member>[A-Z][A-Za-z0-9_]*)\s*(?:,|$)"))
                {
                    var enums = EnumConverterCatalog.For(rootDirectory);
                    var type = field.Groups["type"].Value;
                    if (!enums.IsEnum(type))
                        continue;
                    var member = field.Groups["member"].Value;
                    row[MauiNaming.ToCamelCase(field.Groups["name"].Value)] = enums.Convert(type, member) ?? member;
                    foreach (var (converter, converterEnum) in enums.ConverterEnumTypes)
                    {
                        if (converterEnum == type && enums.Converters[converter].Cases.TryGetValue(member, out var converted))
                            row[EnumConverterCatalog.ConvertedKey(field.Groups["name"].Value, converter)] = converted;
                    }
                }
            }
            var born = Regex.Match(fields, @"DateOfBirth\s*=\s*new\s+DateTime\s*\(\s*(?<y>\d+)\s*,\s*(?<m>\d+)\s*,\s*(?<d>\d+)\s*\)");
            if (born.Success)
            {
                var date = new DateTime(
                    int.Parse(born.Groups["y"].Value),
                    int.Parse(born.Groups["m"].Value),
                    int.Parse(born.Groups["d"].Value));
                row["dateOfBirth"] = date.ToString("d", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
                row["dateOfBirthYear"] = born.Groups["y"].Value;
            }
            foreach (Match field in Regex.Matches(fields, @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*DateTime\s*\.\s*(?:Today|Now)\b"))
                row[MauiNaming.ToCamelCase(field.Groups["name"].Value)] = SeedExpressionPrefix + "'' todayDateString";
        }
        return row;
    }

    private static string SeedRows(List<Dictionary<string, string>> rows)
    {
        var items = new List<string>();
        foreach (var row in rows)
        {
            var fields = row
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => "#" + kv.Key + " -> " + SeedLiteral(kv.Key, kv.Value));
            items.Add("#{ " + string.Join(". ", fields) + " }");
        }
        return "#( " + string.Join(" ", items) + " )";
    }

    private static string SeedLiteral(string key, string value)
    {
        if (value.StartsWith(SeedExpressionPrefix, StringComparison.Ordinal))
            return value[SeedExpressionPrefix.Length..];
        if (key.EndsWith("Year", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(value, out _))
            return value;
        if (int.TryParse(value, out _) && !key.Equals("name", StringComparison.OrdinalIgnoreCase))
            return value;
        if (Regex.IsMatch(value, @"^-?\d+\.\d+$") && !key.Equals("name", StringComparison.OrdinalIgnoreCase))
            return value;
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("false", StringComparison.OrdinalIgnoreCase))
            return value.ToLowerInvariant();
        return MauiNaming.EscapeSmalltalkString(value);
    }

    private static string DisplayName(Dictionary<string, string> row)
    {
        if (row.TryGetValue("name", out var name) && !string.IsNullOrWhiteSpace(name))
            return name;
        return row.Values.FirstOrDefault() ?? "";
    }

    private static string? SeedObjectInitializerList(string text, string propertyName)
    {
        var assign = Regex.Match(
            text,
            propertyName + @"\s*=\s*new\s+ObservableCollection\s*<[^>]+>\s*\{(?<body>[\s\S]*?)\}\s*;",
            RegexOptions.IgnoreCase);
        if (!assign.Success)
            return null;
        var items = new List<string>();
        foreach (Match obj in Regex.Matches(
                     assign.Groups["body"].Value,
                     @"new\s+[A-Za-z_][A-Za-z0-9_]*\s*\{(?<fields>[^{}]*)\}"))
        {
            var fields = new List<string>();
            foreach (Match field in Regex.Matches(
                         obj.Groups["fields"].Value,
                         @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*""(?<value>[^""]*)"""))
            {
                fields.Add(
                    $"#{MauiNaming.ToCamelCase(field.Groups["name"].Value)} -> {MauiNaming.EscapeSmalltalkString(field.Groups["value"].Value)}");
            }
            if (fields.Count > 0)
            {
                var fore = fields.FirstOrDefault(f => f.StartsWith("#forename -> ", StringComparison.Ordinal));
                var sur = fields.FirstOrDefault(f => f.StartsWith("#surname -> ", StringComparison.Ordinal));
                if (fore is not null && sur is not null &&
                    fields.All(f => !f.StartsWith("#fullname -> ", StringComparison.Ordinal)))
                {
                    var full = (UnquoteSeed(fore["#forename -> ".Length..]) + " " + UnquoteSeed(sur["#surname -> ".Length..])).Trim();
                    fields.Add("#fullname -> " + MauiNaming.EscapeSmalltalkString(full));
                }
                items.Add("#{ " + string.Join(". ", fields) + " }");
            }
        }
        return items.Count == 0 ? null : "#( " + string.Join(" ", items) + " )";
    }

    private static string UnquoteSeed(string lit)
    {
        var t = lit.Trim();
        if (t.Length >= 2 && t[0] == '\'' && t[^1] == '\'')
            return t[1..^1].Replace("''", "'");
        return t;
    }

    private static string BuildAppClassName(string pageName, string projectName, bool insertPageNavigation)
    {
        var pascal = MauiNaming.ToPascalCase(pageName);
        // InsertPageBefore stacks keep MainPageApp so the shell can be {Project}App.
        if (pascal.Equals("MainPage", StringComparison.OrdinalIgnoreCase) && !insertPageNavigation)
        {
            return projectName.EndsWith("App", StringComparison.Ordinal)
                ? projectName
                : projectName + "App";
        }
        return pascal.EndsWith("App", StringComparison.Ordinal) ? pascal : pascal + "App";
    }

    private static string StripQualifier(string typeName)
    {
        var trimmed = typeName.Trim();
        var colonIdx = trimmed.LastIndexOf(':');
        if (colonIdx >= 0 && colonIdx + 1 < trimmed.Length)
            trimmed = trimmed[(colonIdx + 1)..];
        var dotIdx = trimmed.LastIndexOf('.');
        if (dotIdx >= 0 && dotIdx + 1 < trimmed.Length)
            trimmed = trimmed[(dotIdx + 1)..];
        return trimmed;
    }

    private static bool IsIgnoredPath(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
        var segments = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s =>
            s.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
            s.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
            s.Equals(".vs", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Generated", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith("-TalkDSL", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Third-party Xamarin.Forms controls whose XAML surface matches a built-in control.
    /// </summary>
    private static readonly Dictionary<string, string> KnownControlAliases = new(StringComparer.Ordinal)
    {
        ["CachedImage"] = "Image",                // Xamarin.FFImageLoading.Forms
        ["CarouselViewControl"] = "CarouselView", // CarouselView.FormsPlugin
        ["FixedRatioCarouselViewControl"] = "CarouselView",
        ["ViewCell"] = "ContentView",             // Xamarin.Forms ListView cell wrapper
        ["HorizontalListView"] = "CollectionView", // Sharpnado horizontal gallery strip
        ["BindableStackLayout"] = "CollectionView",
        ["MaterialFrame"] = "Frame",
    };

    /// <summary>
    /// Leaf controls an app subclass can be migrated as. Composite bases (ContentView, Grid,
    /// StackLayout) are excluded: those subclasses build their UI in C#, so the base would render empty.
    /// </summary>
    private static readonly HashSet<string> LeafControlBases = new(StringComparer.Ordinal)
    {
        "Entry", "Editor", "SearchBar", "Label", "Button", "ImageButton", "Image", "Frame", "Border",
        "ScrollView", "Slider", "Stepper", "Switch", "CheckBox", "DatePicker", "TimePicker", "Picker",
        "ProgressBar", "ActivityIndicator", "WebView", "CollectionView", "ListView", "CarouselView", "BoxView",
        "Map",
    };

    private static readonly Regex ClassBaseRegex = new(
        @"\bclass\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*(?:<[^>{]*>)?\s*:\s*(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<base>[A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    /// <summary>
    /// Renames XAML nodes for third-party controls and app subclasses of leaf controls
    /// (<c>ExtendedEntry : Entry</c>) to the control they wrap, so the emitter maps them to a widget
    /// instead of a placeholder Label. Custom-only properties are kept and ignored like any unknown attribute.
    /// </summary>
    /// <summary>
    /// Lower <see cref="PushPageOp"/> / <see cref="PopPageOp"/> to <c>#stack</c> writes when a
    /// NavigationPage stack shell (<see cref="TalkDSLNavStackEmitter"/> /
    /// <see cref="TalkDSLPushPopNavEmitter"/>) will be emitted; otherwise keep them as gaps.
    /// </summary>
    private static void ResolvePageNavigationOps(MauiProjectInfo project)
    {
        var hasStackShell = (project.UsesInsertPageNavigation || project.UsesPushPopNavigation) &&
                            project.Pages.Count >= 2;
        var lowered = 0;
        foreach (var vm in project.ViewModels)
        {
            foreach (var cmd in vm.Commands)
                lowered += ResolvePageNavigationOps(cmd.Operations, cmd, project, hasStackShell);
        }

        if (lowered > 0)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                project.RootDirectory,
                null,
                "PageNavigation",
                $"Lowered {lowered} NavigationService NavigateToAsync<TViewModel>/NavigateBackAsync call(s) to #stack push/pop.",
                "Navigation parameters (NavigateToAsync<T>(arg)) are not passed; seed the target page's model keys in update:model: if it needs them."));
        }
    }

    private static int ResolvePageNavigationOps(
        List<MauiActionOp> ops,
        MauiCommandInfo cmd,
        MauiProjectInfo project,
        bool hasStackShell)
    {
        var lowered = 0;
        for (var i = 0; i < ops.Count; i++)
        {
            switch (ops[i])
            {
                case ConditionalMutationOp cond:
                    lowered += ResolvePageNavigationOps(cond.ThenOps, cmd, project, hasStackShell);
                    break;
                case DelayCmdOp delay:
                    lowered += ResolvePageNavigationOps(delay.FollowUpOps, cmd, project, hasStackShell);
                    break;
                case PushPageOp push:
                {
                    var page = hasStackShell ? FindPageForNavigationTarget(project, push.TargetType) : null;
                    if (page is null)
                    {
                        ops[i] = UnsupportedNavigation(cmd, project, push.RawCSharp, push.Line,
                            hasStackShell
                                ? $"No migrated page for navigation target {push.TargetType}"
                                : "Unsupported await expression");
                        break;
                    }
                    var key = TalkDSLNavStackEmitter.PageKey(page.PageName);
                    // SmartHotel/eShop NavigationService replaces the window root for Login/Main.
                    var replaceRoot = page.PageName.Equals("MainView", StringComparison.OrdinalIgnoreCase) ||
                                      page.PageName.Equals("LoginView", StringComparison.OrdinalIgnoreCase) ||
                                      page.IsFlyoutPage;
                    ops[i] = new SetPropertyOp(
                        "stack",
                        replaceRoot
                            ? $"(#( ) addImmutable: #{key})"
                            : $"((model at: #stack) addImmutable: #{key})");
                    lowered++;
                    break;
                }
                case PopPageOp pop:
                {
                    if (!hasStackShell)
                    {
                        ops[i] = UnsupportedNavigation(cmd, project, pop.RawCSharp, pop.Line, "Unsupported await expression");
                        break;
                    }
                    ops[i] = new SetPropertyOp(
                        "stack",
                        "(((model at: #stack) size > 1) ifTrue: [ (model at: #stack) removeAtImmutable: ((model at: #stack) size) ] ifFalse: [ model at: #stack ])");
                    lowered++;
                    break;
                }
            }
        }
        return lowered;
    }

    private static UnsupportedStatementOp UnsupportedNavigation(
        MauiCommandInfo cmd,
        MauiProjectInfo project,
        string raw,
        int line,
        string reason)
    {
        project.Diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Gap,
            cmd.SourceFile,
            line,
            cmd.MethodName,
            $"{reason}: `{raw}`",
            "Implement this transition manually in update:model: or wire a native service via talkdsl.interop.json."));
        return new UnsupportedStatementOp(raw, reason, line);
    }

    /// <summary>
    /// <c>BookingViewModel</c> → page whose BindingContext is that VM, else <c>BookingView</c> /
    /// <c>BookingPage</c> / <c>Booking</c> (ViewModelLocator naming convention).
    /// </summary>
    private static MauiPageInfo? FindPageForNavigationTarget(MauiProjectInfo project, string targetType)
    {
        var byVm = project.Pages.FirstOrDefault(p =>
            p.ViewModel is not null &&
            p.ViewModel.ClassName.Equals(targetType, StringComparison.Ordinal));
        if (byVm is not null) return byVm;

        var stem = targetType.EndsWith("ViewModel", StringComparison.Ordinal)
            ? targetType[..^"ViewModel".Length]
            : targetType;
        foreach (var candidate in new[] { stem + "View", stem + "Page", stem })
        {
            var page = project.Pages.FirstOrDefault(p =>
                p.PageName.Equals(candidate, StringComparison.Ordinal));
            if (page is not null) return page;
        }
        return null;
    }

    private static readonly Regex NavigationInitializeRegex = new(
        @"Task\s+InitializeAsync\s*\(\s*\)\s*\{(?<body>(?:[^{}]|\{(?:[^{}]|\{[^{}]*\})*\})*)\}",
        RegexOptions.Compiled);

    /// <summary>
    /// MVVM apps without App.MainPage pick their first page in
    /// <c>NavigationService.InitializeAsync()</c> (eShop/SmartHotel); prefer the Login target,
    /// which is what a fresh install shows.
    /// </summary>
    private static void DetectEntryFromNavigationService(MauiProjectInfo project, IReadOnlyList<string> csFiles)
    {
        if (project.ShellRoutePageNames.Count > 0 ||
            (!string.IsNullOrWhiteSpace(project.EntryPageName) &&
             project.Pages.Any(p => p.PageName.Equals(project.EntryPageName, StringComparison.OrdinalIgnoreCase))))
            return;

        foreach (var file in csFiles.Where(f => Path.GetFileNameWithoutExtension(f)
                     .EndsWith("NavigationService", StringComparison.Ordinal)))
        {
            string text;
            try { text = File.ReadAllText(file); }
            catch { continue; }
            var init = NavigationInitializeRegex.Match(text);
            if (!init.Success) continue;
            var pages = Regex.Matches(init.Groups["body"].Value, @"NavigateToAsync<(?<vm>\w+)>")
                .Select(m => FindPageForNavigationTarget(project, m.Groups["vm"].Value))
                .Where(p => p is not null)
                .ToList();
            var entry = pages.FirstOrDefault(p => p!.PageName.Contains("Login", StringComparison.Ordinal)) ??
                        pages.FirstOrDefault();
            if (entry is null) continue;
            project.EntryPageName = entry.PageName;
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                Path.GetRelativePath(project.RootDirectory, file),
                null,
                "EntryPage",
                $"Entry page {entry.PageName} taken from {Path.GetFileNameWithoutExtension(file)}.InitializeAsync()."));
            return;
        }
    }

    /// <summary>
    /// Xamarin <c>MasterDetailPage.Master</c> / MAUI <c>FlyoutPage.Flyout</c> that is another
    /// migrated page (e.g. <c>&lt;views:MenuView/&gt;</c>) → the stack shell's ☰ menu page.
    /// </summary>
    private static void DetectMasterMenuPage(MauiProjectInfo project, IReadOnlyList<string> xamlFiles)
    {
        foreach (var file in xamlFiles)
        {
            XDocument doc;
            try { doc = XDocument.Load(file); }
            catch { continue; }
            var root = doc.Root;
            if (root is null || root.Name.LocalName is not ("MasterDetailPage" or "FlyoutPage")) continue;
            var slot = root.Elements().FirstOrDefault(e =>
                e.Name.LocalName is "MasterDetailPage.Master" or "FlyoutPage.Flyout");
            var menu = slot?.Elements().FirstOrDefault()?.Name.LocalName;
            if (menu is null) continue;
            var page = project.Pages.FirstOrDefault(p => p.PageName.Equals(menu, StringComparison.Ordinal));
            if (page is null) continue;
            project.MenuPageName = page.PageName;
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                Path.GetRelativePath(project.RootDirectory, file),
                null,
                "MasterDetailPage",
                $"{root.Name.LocalName} menu {page.PageName} is reachable from a ☰ button on root stack pages."));
            return;
        }
    }

    /// <summary>
    /// Flyout slots that name another migrated page (<c>&lt;views:MenuView/&gt;</c>) host that
    /// page. An empty Detail placeholder is filled from <c>InitializeAsync</c>
    /// <c>NavigateToAsync&lt;HomeViewModel&gt;</c> (SmartHotel MainView).
    /// </summary>
    private static void ResolveFlyoutHostedPages(MauiProjectInfo project)
    {
        foreach (var flyout in project.Pages.Where(p => p.IsFlyoutPage))
        {
            flyout.FlyoutHostPageName = HostedPageName(project, flyout.FlyoutContent);
            flyout.DetailHostPageName = HostedPageName(project, flyout.DetailContent)
                ?? DetectFlyoutDetailFromInitialize(project, flyout);
        }
    }

    private static string? HostedPageName(MauiProjectInfo project, MauiXamlNode? node)
    {
        if (node is null || string.IsNullOrWhiteSpace(node.ElementName))
            return null;
        var page = project.Pages.FirstOrDefault(p =>
            p.PageName.Equals(node.ElementName, StringComparison.Ordinal));
        return page?.PageName;
    }

    private static string? DetectFlyoutDetailFromInitialize(MauiProjectInfo project, MauiPageInfo flyout)
    {
        if (!IsEmptyFlyoutSlot(flyout.DetailContent))
            return null;
        var vmPath = flyout.ViewModel?.FilePath;
        if (string.IsNullOrWhiteSpace(vmPath) || !File.Exists(vmPath))
            return null;
        string text;
        try { text = File.ReadAllText(vmPath); }
        catch { return null; }
        var initAt = text.IndexOf("InitializeAsync", StringComparison.Ordinal);
        if (initAt < 0)
            return null;
        foreach (Match nav in Regex.Matches(text[initAt..], @"NavigateToAsync<(?<vm>\w+)>"))
        {
            var page = FindPageForNavigationTarget(project, nav.Groups["vm"].Value);
            if (page is not null && !page.IsFlyoutPage)
                return page.PageName;
        }
        return null;
    }

    private static bool IsEmptyFlyoutSlot(MauiXamlNode? node)
    {
        if (node is null) return true;
        if (node.Children.Count > 0) return false;
        return node.ElementName is "ContentPage" or "VerticalStackLayout" or "NavigationPage";
    }

    private static void NormalizeCustomControls(
        MauiProjectInfo project, IReadOnlyList<string> csFiles, IReadOnlyList<string> xamlFiles)
    {
        var xamlControls = new Dictionary<string, (string Path, string Rel)>(StringComparer.Ordinal);
        foreach (var xamlFile in xamlFiles)
        {
            var rel = Path.GetRelativePath(project.RootDirectory, xamlFile);
            var control = MauiXamlParser.ParseControl(xamlFile, rel, new List<MauiMigrationDiagnostic>());
            if (control is not null)
                xamlControls.TryAdd(control.Value.ClassName, (xamlFile, rel));
        }

        var bases = new Dictionary<string, string>(StringComparer.Ordinal);
        var classFiles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var bindables = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var file in csFiles)
        {
            string text;
            try { text = File.ReadAllText(file); }
            catch { continue; }
            var fileProps = BindablePropertyRegex.Matches(text)
                .Select(m => m.Groups["p"].Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (Match m in ClassBaseRegex.Matches(text))
            {
                bases.TryAdd(m.Groups["name"].Value, m.Groups["base"].Value);
                if (!classFiles.TryGetValue(m.Groups["name"].Value, out var files))
                    classFiles[m.Groups["name"].Value] = files = new List<string>();
                files.Add(file);
                // Partial classes (Calendar.Selected.cs, Calendar.Weekdays.cs, …) spread bindables over files.
                if (fileProps.Count == 0) continue;
                if (bindables.TryGetValue(m.Groups["name"].Value, out var known))
                    known.UnionWith(fileProps);
                else
                    bindables[m.Groups["name"].Value] = new HashSet<string>(fileProps, StringComparer.Ordinal);
            }
        }

        string? Resolve(string element)
        {
            if (KnownControlAliases.TryGetValue(element, out var alias)) return alias;
            var current = element;
            for (var depth = 0; depth < 8 && bases.TryGetValue(current, out var baseName); depth++)
            {
                if (LeafControlBases.Contains(baseName)) return baseName;
                if (KnownControlAliases.TryGetValue(baseName, out var baseAlias)) return baseAlias;
                current = baseName;
            }
            return null;
        }

        var renamed = new Dictionary<string, (string Target, string File)>(StringComparer.Ordinal);
        var byShape = new Dictionary<string, (string Target, string File)>(StringComparer.Ordinal);
        var inlined = new Dictionary<string, string>(StringComparer.Ordinal);
        var inlining = new Stack<string>();
        void Visit(MauiXamlNode? node)
        {
            if (node is null) return;
            var target = Resolve(node.ElementName);
            if (target is not null)
            {
                renamed.TryAdd(node.ElementName, (target, node.SourceFile));
                node.Attributes.TryAdd(MauiStyleCatalog.CustomTypeAttribute, node.ElementName);
                if (node.ElementName.Equals("HorizontalListView", StringComparison.OrdinalIgnoreCase))
                    node.Attributes["ItemsLayoutOrientation"] = "Horizontal";
                node.ElementName = target;
            }
            else if (!xamlControls.ContainsKey(node.ElementName) &&
                     bindables.TryGetValue(node.ElementName, out var props) &&
                     ApplyControlShape(node, props) is { } shaped)
            {
                byShape.TryAdd(shaped.From, (shaped.To, node.SourceFile));
            }
            else if (classFiles.TryGetValue(node.ElementName, out var reflectedFiles) &&
                     bindables.TryGetValue(node.ElementName, out var reflectedProps) &&
                     TryReflectionInspectorBinding(reflectedFiles, node, reflectedProps) is { } inspected)
            {
                // Code-behind builds its UI from GetType().GetProperties() (not AOT-safe) → show the value.
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    node.ElementName,
                    $"<{node.ElementName}> renders {inspected} through reflection (GetType().GetProperties()); migrated as a Label showing the bound value (Native AOT, no reflection)."));
                var binding = node.Bindings[inspected];
                node.ElementName = "Label";
                node.Children.Clear();
                node.Bindings.Clear();
                node.Bindings["Text"] = binding;
            }
            else if (xamlControls.TryGetValue(node.ElementName, out var control) &&
                     !inlining.Contains(node.ElementName))
            {
                // Re-parse per use so every instance owns its tree.
                var parsed = MauiXamlParser.ParseControl(control.Path, control.Rel, project.Diagnostics);
                if (parsed is not null)
                {
                    var name = node.ElementName;
                    inlined.TryAdd(name, control.Rel);
                    project.InlinedControlXamlFiles.Add(control.Path);
                    WireCodeBehindTapCommands(node, parsed.Value.Content, control.Path + ".cs");
                    node.ElementName = "ContentView";
                    node.Children.Clear();
                    node.Children.Add(parsed.Value.Content);
                    inlining.Push(name);
                    Visit(parsed.Value.Content);
                    inlining.Pop();
                    return;
                }
            }
            foreach (var child in node.Children) Visit(child);
            Visit(node.ItemTemplate);
            Visit(node.InvalidItemTemplate);
            Visit(node.Header);
            Visit(node.Footer);
        }

        foreach (var page in project.Pages)
        {
            Visit(page.RootContent);
            Visit(page.FlyoutContent);
            Visit(page.DetailContent);
        }

        foreach (var (name, (target, file)) in renamed)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                file,
                null,
                "CustomControl",
                $"Migrated <{name}> as <{target}> (its base control); properties specific to {name} are not carried over."));
        }

        foreach (var (name, (target, file)) in byShape)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                file,
                null,
                "CustomControl",
                $"Migrated <{name}> as <{target}> from its bindable properties; custom drawing and images of {name} are not carried over."));
        }

        foreach (var (name, rel) in inlined)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                rel,
                null,
                "XamlControl",
                $"Inlined the XAML of custom control <{name}> at each use; its code-behind logic is not carried over."));
        }
    }

    private static readonly Regex BindablePropertyRegex = new(
        @"BindableProperty\.Create\(\s*(?:propertyName:\s*)?(?:""(?<p>\w+)""|nameof\((?<p>\w+)\))",
        RegexOptions.Compiled);

    /// <summary>
    /// C# custom control with no leaf base: map by its BindableProperty surface
    /// (ItemsSource → CollectionView, Minimum/Maximum/Value → Slider, bool Checked → Switch).
    /// </summary>
    private static string? TryReflectionInspectorBinding(
        IEnumerable<string> classFiles, MauiXamlNode useSite, HashSet<string> bindableProps)
    {
        var usesReflection = classFiles.Any(f =>
        {
            try { return File.ReadAllText(f).Contains(".GetProperties(", StringComparison.Ordinal); }
            catch { return false; }
        });
        if (!usesReflection) return null;
        var bound = useSite.Bindings.Keys.Where(bindableProps.Contains).ToList();
        return bound.Count == 1 ? bound[0] : null;
    }

    private static readonly Regex CodeBehindGestureTargetRegex = new(
        @"(?<el>\w+)\.GestureRecognizers\.Add\(", RegexOptions.Compiled);

    private static readonly Regex CodeBehindCommandExecuteRegex = new(
        @"(?<cmd>\w+)\??\.Execute\(\s*BindingContext\s*\)", RegexOptions.Compiled);

    /// <summary>
    /// Inlined XAML control whose code-behind adds a tap gesture to an <c>x:Name</c> element and
    /// runs a bindable command with <c>BindingContext</c> (SmartHotel
    /// <c>DeleteImage</c> → <c>DeleteCommand?.Execute(BindingContext)</c>): synthesize a
    /// <c>TapGestureRecognizer</c> on that element bound to the use-site command, with the row
    /// item as parameter.
    /// </summary>
    private static void WireCodeBehindTapCommands(MauiXamlNode useSite, MauiXamlNode content, string codeBehindPath)
    {
        if (useSite.Bindings.Count == 0 || !File.Exists(codeBehindPath)) return;
        string text;
        try { text = File.ReadAllText(codeBehindPath); }
        catch { return; }
        var targets = CodeBehindGestureTargetRegex.Matches(text).Select(m => m.Groups["el"].Value).Distinct().ToList();
        var commands = CodeBehindCommandExecuteRegex.Matches(text).Select(m => m.Groups["cmd"].Value).Distinct().ToList();
        if (targets.Count != 1 || commands.Count != 1 ||
            !useSite.Bindings.TryGetValue(commands[0], out var commandBinding) ||
            string.IsNullOrWhiteSpace(commandBinding.Path))
            return;

        static MauiXamlNode? FindNamed(MauiXamlNode node, string name)
        {
            if (node.Attributes.TryGetValue("Name", out var n) && n == name) return node;
            foreach (var child in node.Children)
                if (FindNamed(child, name) is { } hit) return hit;
            return null;
        }

        var target = FindNamed(content, targets[0]);
        if (target is null) return;
        var commandPath = commandBinding.Path.StartsWith("BindingContext.", StringComparison.Ordinal)
            ? commandBinding.Path["BindingContext.".Length..]
            : commandBinding.Path;
        var tap = new MauiXamlNode
        {
            ElementName = "TapGestureRecognizer",
            SourceFile = target.SourceFile,
            Line = target.Line
        };
        tap.Bindings["Command"] = new MauiBinding(commandPath, null, null, $"{{Binding {commandPath}}}");
        tap.Bindings["CommandParameter"] = new MauiBinding(".", null, null, "{Binding .}");
        var recognizers = new MauiXamlNode
        {
            ElementName = target.ElementName + ".GestureRecognizers",
            SourceFile = target.SourceFile,
            Line = target.Line
        };
        recognizers.Children.Add(tap);
        target.Children.Add(recognizers);
    }

    private static (string From, string To)? ApplyControlShape(MauiXamlNode node, HashSet<string> props)
    {
        var from = node.ElementName;
        if (props.Contains("SelectedDates") &&
            (props.Contains("SelectRange") || props.Contains("MultiSelectDates")))
        {
            // Range calendar → check-in / check-out DatePicker pair; drop image/property-element children.
            node.ElementName = "DateRangePicker";
            node.Children.Clear();
            return (from, "DateRangePicker");
        }
        if (props.Contains("Rating") &&
            (props.Contains("ImageFullStar") || props.Contains("ImageEmptyStar") || props.Contains("MaxRating")))
        {
            node.ElementName = "StarRating";
            return (from, "StarRating");
        }
        if (props.Contains("ItemsSource"))
        {
            node.ElementName = "CollectionView";
            var orientation = node.Attributes.GetValueOrDefault("ListOrientation")
                              ?? node.Attributes.GetValueOrDefault("Orientation");
            if (string.Equals(orientation, "Horizontal", StringComparison.OrdinalIgnoreCase))
                node.Attributes["ItemsLayoutOrientation"] = "Horizontal";
            return (from, "CollectionView");
        }
        if (props.Contains("Minimum") && props.Contains("Maximum") && props.Contains("Value"))
        {
            node.ElementName = "Slider";
            return (from, "Slider");
        }
        if (props.Contains("Checked") && !props.Contains("IsToggled"))
        {
            node.ElementName = "Switch";
            if (node.Bindings.Remove("Checked", out var checkedBinding))
                node.Bindings["IsToggled"] = checkedBinding;
            if (node.Attributes.Remove("Checked", out var checkedValue))
                node.Attributes["IsToggled"] = checkedValue;
            return (from, "Switch");
        }
        return null;
    }

    private static int CountPageXaml(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        return Directory.GetFiles(dir, "*.xaml", SearchOption.AllDirectories)
            .Count(f => !IsIgnoredPath(dir, f) &&
                        !Path.GetFileName(f).Equals("App.xaml", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// When <paramref name="root"/> has no XAML pages, returns the directory of a referenced
    /// project (ProjectReference) that does, preferring the one with the most pages.
    /// </summary>
    internal static string? ResolveSharedPagesProject(string root)
    {
        var topLevelPages = CountTopLevelPageXaml(root);
        // A solution folder's AllDirectories scan finds nested pages; migrate the shared project
        // so Xamarin platform-head images (*.Android/Resources/drawable-*) sit beside RootDirectory.
        if (CountPageXaml(root) > 0 && topLevelPages > 0) return null;

        var best = (Dir: (string?)null, Count: 0);
        foreach (var csproj in Directory.GetFiles(root, "*.csproj", SearchOption.TopDirectoryOnly))
        {
            XDocument doc;
            try { doc = XDocument.Load(csproj); }
            catch { continue; }

            foreach (var reference in doc.Descendants().Where(e => e.Name.LocalName == "ProjectReference"))
            {
                var include = reference.Attribute("Include")?.Value;
                if (string.IsNullOrWhiteSpace(include)) continue;
                var refPath = Path.GetFullPath(Path.Combine(root, include.Replace('\\', Path.DirectorySeparatorChar)));
                var refDir = Path.GetDirectoryName(refPath);
                if (refDir is null) continue;
                var count = CountPageXaml(refDir);
                if (count > best.Count)
                    best = (refDir, count);
            }
        }

        if (best.Dir is null && topLevelPages == 0)
        {
            var nested = PickNestedCsproj(root);
            var nestedDir = nested is null ? null : Path.GetDirectoryName(nested);
            if (nestedDir is not null &&
                !nestedDir.Equals(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) &&
                CountPageXaml(nestedDir) > 0)
                best = (nestedDir, CountPageXaml(nestedDir));
        }

        return best.Dir;
    }

    private static int CountTopLevelPageXaml(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        return Directory.GetFiles(dir, "*.xaml", SearchOption.TopDirectoryOnly)
            .Count(f => !Path.GetFileName(f).Equals("App.xaml", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsShellRootXaml(string path)
    {
        try
        {
            var doc = XDocument.Load(path);
            return doc.Root is not null &&
                   doc.Root.Name.LocalName.Equals("Shell", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Among nested projects, prefer the one holding the XAML pages (the shared Forms project).</summary>
    private static string? PickNestedCsproj(string root)
    {
        var candidates = Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(f => !IsIgnoredPath(root, f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return candidates
            .OrderByDescending(f => CountPageXaml(Path.GetDirectoryName(f)!))
            .FirstOrDefault();
    }

    private static bool IsInPlatformsDir(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
        return rel.StartsWith("Platforms/", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Project enums plus <c>IValueConverter</c> switches that map each member to a string
/// (<c>case MenuItemType.Home: return "ic_home.png";</c>). Seeded list rows hold the
/// converted value because the item template binds the enum through that converter.
/// </summary>
internal sealed class EnumConverterCatalog
{
    private static readonly Dictionary<string, EnumConverterCatalog> Cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _enums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _converted = new(StringComparer.Ordinal);

    public static EnumConverterCatalog For(string rootDirectory)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(rootDirectory, out var catalog))
            {
                catalog = new EnumConverterCatalog(rootDirectory);
                Cache[rootDirectory] = catalog;
            }
            return catalog;
        }
    }

    public bool IsEnum(string type) => _enums.Contains(type);

    /// <summary>Converter class → enum member → returned value (string or <c>#hex</c>), plus the fallback return.</summary>
    public Dictionary<string, (Dictionary<string, string> Cases, string? Default)> Converters { get; } = new(StringComparer.Ordinal);

    public string? Convert(string type, string member)
        => _converted.TryGetValue(type + "." + member, out var v) ? v : null;

    private void IngestConverterClass(string text)
    {
        var cls = Regex.Match(text, @"class\s+(?<c>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*IValueConverter");
        if (!cls.Success)
            return;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match f in Regex.Matches(text, @"(?<f>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*Color\.FromHex\(\s*""(?<v>#[0-9A-Fa-f]+)""\s*\)"))
            fields[f.Groups["f"].Value] = f.Groups["v"].Value;
        string? Resolve(string ret)
        {
            ret = MobileReturnBranch(ret);
            var hex = Regex.Match(ret, @"^Color\.FromHex\(\s*""(?<v>#[0-9A-Fa-f]+)""\s*\)$");
            if (hex.Success) return hex.Groups["v"].Value;
            var lit = Regex.Matches(ret, "\"(?<s>[^\"]*)\"");
            if (lit.Count > 0 && !ret.Contains('(')) return lit[^1].Groups["s"].Value;
            return fields.TryGetValue(ret, out var v) ? v : null;
        }
        var convertEnd = text.IndexOf("ConvertBack", StringComparison.Ordinal);
        var body = convertEnd > 0 ? text[..convertEnd] : text;
        var cases = new Dictionary<string, string>(StringComparer.Ordinal);
        string? enumType = null;
        foreach (Match c in Regex.Matches(body,
                     @"case\s+(?<type>[A-Za-z_][A-Za-z0-9_]*)\.(?<member>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*return\s+(?<ret>[^;]+);"))
        {
            if (_enums.Contains(c.Groups["type"].Value) && Resolve(c.Groups["ret"].Value) is { } v)
            {
                cases[c.Groups["member"].Value] = v;
                enumType ??= c.Groups["type"].Value;
            }
        }
        if (cases.Count == 0)
            return;
        var returns = Regex.Matches(body, @"return\s+(?<ret>[^;]+);");
        var fallback = returns.Count > 0 ? Resolve(returns[^1].Groups["ret"].Value) : null;
        Converters[cls.Groups["c"].Value] = (cases, fallback);
        if (enumType is not null)
            ConverterEnumTypes[cls.Groups["c"].Value] = enumType;
    }

    /// <summary>Row key holding <paramref name="property"/> already passed through <paramref name="converter"/>.</summary>
    public static string ConvertedKey(string property, string converter)
        => MauiNaming.ToCamelCase(property + converter);

    /// <summary>Converter class → the enum its <c>case</c> labels switch over.</summary>
    public Dictionary<string, string> ConverterEnumTypes { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// <c>Device.RuntimePlatform == Device.UWP ? uwp : mobile</c> → mobile branch;
    /// <c>string.Format("ic_room{0}", parameter ?? string.Empty)</c> → <c>"ic_room"</c> (no parameter).
    /// </summary>
    private static string MobileReturnBranch(string ret)
    {
        ret = ret.Trim();
        var platform = Regex.Match(ret,
            @"^Device\.RuntimePlatform\s*==\s*Device\.UWP\s*\?\s*(?:string\.Format\([^()]*\)|""[^""]*"")\s*:\s*(?<m>.+)$");
        if (platform.Success)
            ret = platform.Groups["m"].Value.Trim();
        var format = Regex.Match(ret,
            @"^string\.Format\(\s*""(?<f>[^""]*)""\s*,\s*parameter\s*\?\?\s*string\.Empty\s*\)$");
        return format.Success ? "\"" + format.Groups["f"].Value.Replace("{0}", "") + "\"" : ret;
    }

    private EnumConverterCatalog(string rootDirectory)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(rootDirectory, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Replace('\\', '/').Split('/').Any(seg =>
                    seg is "bin" or "obj" or "Generated" || seg.EndsWith("-TalkDSL", StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
        catch
        {
            return;
        }
        var converterTexts = new List<string>();
        foreach (var file in files)
        {
            string text;
            try { text = File.ReadAllText(file); }
            catch { continue; }
            foreach (Match m in Regex.Matches(text, @"\benum\s+(?<n>[A-Za-z_][A-Za-z0-9_]*)"))
                _enums.Add(m.Groups["n"].Value);
            if (text.Contains("IValueConverter", StringComparison.Ordinal))
                converterTexts.Add(text);
        }
        foreach (var text in converterTexts)
        {
            foreach (Match c in Regex.Matches(
                         text,
                         @"case\s+(?<type>[A-Za-z_][A-Za-z0-9_]*)\.(?<member>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*return\s+(?<ret>[^;]+);"))
            {
                var type = c.Groups["type"].Value;
                if (!_enums.Contains(type) || c.Groups["ret"].Value.Contains("Color", StringComparison.Ordinal))
                    continue;
                var literals = Regex.Matches(MobileReturnBranch(c.Groups["ret"].Value), "\"(?<s>[^\"]*)\"");
                if (literals.Count == 0)
                    continue;
                _converted.TryAdd(type + "." + c.Groups["member"].Value, literals[^1].Groups["s"].Value);
            }
            IngestConverterClass(text);
        }
    }
}
