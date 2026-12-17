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
        @"new\s*\(\s*""(?<title>[^""]+)""\s*,\s*""(?<desc>[^""]*)""\s*,\s*[^,]+,\s*typeof\s*\(\s*(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<page>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*\)",
        RegexOptions.Compiled);

    public static MauiProjectInfo Scan(string mauiProjectDir)
    {
        var fullRoot = Path.GetFullPath(mauiProjectDir);
        if (!Directory.Exists(fullRoot))
            throw new DirectoryNotFoundException($"MAUI project directory not found: {fullRoot}");

        var project = new MauiProjectInfo
        {
            RootDirectory = fullRoot
        };

        var csproj = Directory.GetFiles(fullRoot, "*.csproj", SearchOption.TopDirectoryOnly).FirstOrDefault()
            ?? Directory.GetFiles(fullRoot, "*.csproj", SearchOption.AllDirectories)
                .FirstOrDefault(f => !IsIgnoredPath(fullRoot, f));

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

            if (fileName.Equals("AppShell.xaml", StringComparison.OrdinalIgnoreCase))
            {
                DetectEntryPageFromAppShell(xamlFile, rel, project);
                continue;
            }

            var parsed = MauiXamlParser.ParsePage(xamlFile, rel, project.Diagnostics);
            if (parsed is null)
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

                if (vmByName.TryGetValue(stem + "ViewModel", out var convVm) ||
                    vmByName.TryGetValue(page.PageName + "ViewModel", out convVm) ||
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
            }
        }

        // Resolve entry: prefer AppShell routes that have migrated XAML (code-only WelcomePage is skipped).
        ResolveEntryPage(project);

        // Visual style catalog + apply Style/StaticResource, then hoist Behaviors/Effects/VSM/Triggers to VM.
        var catalog = MauiStyleCatalog.Load(project);
        project.StyleCatalog = catalog;
        foreach (var page in project.Pages)
        {
            catalog.LoadXamlResources(
                page.XamlFilePath,
                Path.GetRelativePath(fullRoot, page.XamlFilePath),
                project.Diagnostics);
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

        MauiInteractionHoister.Hoist(project);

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

        foreach (Match m in DemoInfoCtorRegex.Matches(text))
        {
            var title = m.Groups["title"].Value.Trim();
            var desc = m.Groups["desc"].Value.Trim();
            var pageType = m.Groups["page"].Value.Trim();
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(pageType))
                continue;
            page.DemoEntries.Add(new MauiDemoEntry(title, desc, pageType));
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
            s.Equals("Generated", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsInPlatformsDir(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
        return rel.StartsWith("Platforms/", StringComparison.OrdinalIgnoreCase);
    }
}
