using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using St2Native.Core.Workspace;

namespace St2Native.Core.Migration.Maui;

public static class MauiMigrator
{
    public static MauiMigrationResult Migrate(string mauiProjectDir, string outputDir, bool buildNativeTargets = false)
    {
        var project = MauiProjectScanner.Scan(mauiProjectDir);
        MauiMockData.Apply(project, Path.GetFullPath(outputDir));
        var route = FlyoutMigrationRouter.Classify(project);
        var emitted = TalkDSLMvuEmitter.Emit(project);

        var fullOut = Path.GetFullPath(outputDir);
        var sharedDir = Path.Combine(fullOut, "Shared");
        var projectsDir = Path.Combine(fullOut, "Projects");
        Directory.CreateDirectory(sharedDir);
        Directory.CreateDirectory(projectsDir);

        var appStPath = Path.Combine(sharedDir, $"{project.ProjectName}.st");
        var projectsStPath = Path.Combine(projectsDir, "Projects.st");
        var reportPath = Path.Combine(fullOut, "MIGRATION_REPORT.md");

        // Remigration memory + cross-project catalog (bundled BundledResolvedGaps + ~/.talkdsl).
        var localResolved = MauiResolvedGapStore.LoadResolved(fullOut);
        var catalogResolved = MauiResolvedGapStore.LoadCatalog();
        var preservedResolved = MauiResolvedGapStore.MergeLocalAndCatalog(localResolved, catalogResolved);
        var previousShared = File.Exists(appStPath) ? File.ReadAllText(appStPath) : null;
        var appSource = MauiResolvedGapStore.MergePreservedUpdateBranches(
            previousShared ?? "",
            emitted.AppStSource,
            localResolved);
        // New projects: apply Implemented Smalltalk from bundled/user catalog onto hollow stubs.
        appSource = MauiResolvedGapStore.ApplyCatalogImplementations(appSource, catalogResolved);

        var copiedAssets = CopyMauiImageAssets(project.RootDirectory, fullOut);
        appSource = AddImageSourceExtensions(appSource, copiedAssets);
        appSource += LocalizedStringsSource(project);
        File.WriteAllText(appStPath, appSource);

        copiedAssets = MergeAssetLists(copiedAssets, CopyMauiFontAssets(project.RootDirectory, fullOut));
        var blazorDiagnostics = new List<MauiMigrationDiagnostic>();
        var publishedBlazorWasm = MauiBlazorWasmPublisher.HasBlazorWebView(project)
            && MauiBlazorWasmPublisher.TryPublishToAssets(project.RootDirectory, fullOut, project, blazorDiagnostics);
        var projectsSource = emitted.ProjectsStSource;
        if (copiedAssets.Count > 0)
            projectsSource = PatchProjectAssetsList(projectsSource, copiedAssets);
        if (File.Exists(projectsStPath))
            projectsSource = PreserveProjectTargets(File.ReadAllText(projectsStPath), projectsSource);
        File.WriteAllText(projectsStPath, projectsSource);

        var result = new MauiMigrationResult
        {
            ProjectName = project.ProjectName,
            InputDirectory = project.RootDirectory,
            OutputDirectory = fullOut,
            EntryClassName = emitted.EntryClassName,
            ProjectManifestClassName = emitted.ProjectManifestClassName,
            ReportPath = reportPath,
            PagesMigrated = project.Pages.Count,
            PropertiesMigrated = emitted.PropertiesEmitted,
            CommandsMigrated = emitted.CommandsEmitted,
            WidgetsMapped = emitted.WidgetsMapped
        };
        CopyNavigationStackHelpers(project, fullOut, result);
        CopyModalPageHelpers(project, fullOut, result);
        result.GeneratedFiles.Add(appStPath);
        result.GeneratedFiles.Add(projectsStPath);
        foreach (var assetPath in copiedAssets.Select(a => Path.Combine(fullOut, "Assets", a)))
            result.GeneratedFiles.Add(assetPath);
        if (publishedBlazorWasm)
        {
            var blazorDir = Path.Combine(fullOut, "Assets", "blazor");
            if (Directory.Exists(blazorDir))
            {
                foreach (var file in Directory.EnumerateFiles(blazorDir, "*", SearchOption.AllDirectories))
                    result.GeneratedFiles.Add(file);
            }
        }
        result.Diagnostics.AddRange(project.Diagnostics);
        result.Diagnostics.AddRange(blazorDiagnostics);
        result.RouteApplies = route.AppliesToFlyout;
        result.ClassifiedMode = route.Mode;
        result.RouteMode = route.Mode;
        foreach (var reason in route.Reasons)
            result.RouteReasons.Add($"{reason.Code}: {reason.Message} ({reason.Source})");

        if (project.UsesFlyoutChrome)
            WriteFlyoutPlatformExtensions(fullOut, result);

        AgeSignalsPlatformScaffold.Apply(project, fullOut, result);

        // Parser + interpreter first. Flyout pages then go through emission and dotnet build.
        ValidateGeneratedWorkspace(fullOut, emitted.EntryClassName, buildNativeTargets && !route.AppliesToFlyout, result);
        if (route.AppliesToFlyout)
            RunFlyoutVerificationGate(fullOut, project.ProjectName, result);

        if (route.AppliesToFlyout && route.Mode == FlyoutMigrationMode.Deterministic && result.GateErrors.Count > 0)
        {
            result.RouteMode = FlyoutMigrationMode.FlyoutAgent;
            result.RouteReasons.Add(
                "verification-fallback: Deterministic emission failed SmalltalkParser, St2Native.Cli emission, or dotnet build. Escalating to the Flyout Migration Agent with the .st draft and the errors below. (" + fullOut + ")");
        }

        result.EscalatedToAgent = route.AppliesToFlyout && result.RouteMode == FlyoutMigrationMode.FlyoutAgent;
        // Use final RouteMode (post verification-fallback), not the pre-gate ClassifiedMode.
        result.Promoted = route.AppliesToFlyout
            ? result.RouteMode == FlyoutMigrationMode.Deterministic && result.ValidationSucceeded && result.GateErrors.Count == 0
            : result.ValidationSucceeded;

        if (route.AppliesToFlyout)
        {
            var routePath = Path.Combine(fullOut, "FLYOUT_ROUTE.md");
            File.WriteAllText(routePath, BuildRouteReport(project, result));
            result.RouteReportPath = routePath;
            result.GeneratedFiles.Add(routePath);
        }

        MauiGapSuggestionBuilder.EnrichResultGaps(result, project);
        MauiGapSuggestionBuilder.WriteGapFiles(fullOut, result, preservedResolved);
        // Publish any Status: Resolved gaps from this output into the user catalog for other projects.
        MauiResolvedGapStore.PublishOutputToCatalog(fullOut);

        result.ReportMarkdown = BuildMarkdownReport(project, result);
        File.WriteAllText(reportPath, result.ReportMarkdown);
        result.GeneratedFiles.Add(reportPath);

        return result;
    }

    private static readonly System.Text.RegularExpressions.Regex ProjectTargetsLineRegex = new(
        @"^\s*#targets -> #\([^)]*\)\.\s*$", System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>Keeps a hand-edited <c>#targets</c> (e.g. AOT-only: no <c>#csharpDesktop</c>) across re-migration.</summary>
    internal static string PreserveProjectTargets(string previous, string emitted)
    {
        var kept = ProjectTargetsLineRegex.Match(previous);
        if (!kept.Success) return emitted;
        return ProjectTargetsLineRegex.Replace(emitted, kept.Value.TrimEnd('\r', '\n'), 1);
    }

    private static List<string> MergeAssetLists(List<string> primary, List<string> extra)
    {
        foreach (var leaf in extra)
        {
            if (!primary.Contains(leaf, StringComparer.OrdinalIgnoreCase))
                primary.Add(leaf);
        }
        return primary.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static void CopyNavigationStackHelpers(
        MauiProjectInfo project,
        string outputDir,
        MauiMigrationResult? result)
    {
        if (!project.UsesInsertPageNavigation && !project.UsesPushPopNavigation && !project.UsesShellChromeHub)
            return;
        CopySharedHelpers(outputDir, result,
            "NavStackChrome.st",
            "Anim.st");
    }

    internal static void CopyModalPageHelpers(
        MauiProjectInfo project,
        string outputDir,
        MauiMigrationResult? result)
    {
        if (!project.UsesModalNavigation)
            return;
        CopySharedHelpers(outputDir, result,
            "ModalPageChrome.st",
            "Anim.st");
    }

    private static void CopySharedHelpers(
        string outputDir,
        MauiMigrationResult? result,
        params string[] fileNames)
    {
        var talkdsl = FindTalkDslRoot();
        if (talkdsl is null)
            return;
        var sharedOut = Path.Combine(outputDir, "Shared");
        Directory.CreateDirectory(sharedOut);
        foreach (var name in fileNames)
        {
            var src = Path.Combine(talkdsl, "MauiSamples", "SampleMAUI", "SampleMAUI-TalkDSL", "Shared", name);
            if (!File.Exists(src))
                continue;
            var dest = Path.Combine(sharedOut, name);
            File.Copy(src, dest, overwrite: true);
            result?.GeneratedFiles.Add(dest);
        }
    }

    private static string? FindTalkDslRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TalkDSL.sln")))
                return dir.FullName;
        }
        return null;
    }

    /// <summary>
    /// Copy MAUI <c>Resources/Fonts/**</c> (.ttf/.otf) into TalkDSL <c>Assets/</c> so Live
    /// <c>fontFamily: 'Lobster'</c> resolves (TipCalc AppTitle).
    /// </summary>
    internal static List<string> CopyMauiFontAssets(string mauiRoot, string outputDir)
    {
        var copied = new List<string>();
        var assetsDir = Path.Combine(outputDir, "Assets");
        Directory.CreateDirectory(assetsDir);
        var searchRoots = new List<string>
        {
            Path.Combine(mauiRoot, "Resources", "Fonts")
        };
        var parent = Path.GetDirectoryName(Path.GetFullPath(mauiRoot).TrimEnd(Path.DirectorySeparatorChar));
        if (parent is not null)
            searchRoots.Add(Path.Combine(parent, "Resources", "Fonts"));
        try
        {
            foreach (var fontsDir in Directory.EnumerateDirectories(
                         mauiRoot, "Fonts", SearchOption.AllDirectories))
            {
                if (fontsDir.Contains($"{Path.DirectorySeparatorChar}Resources{Path.DirectorySeparatorChar}Fonts",
                        StringComparison.OrdinalIgnoreCase) &&
                    !searchRoots.Contains(fontsDir, StringComparer.OrdinalIgnoreCase))
                    searchRoots.Add(fontsDir);
            }
        }
        catch
        {
            // best-effort
        }

        foreach (var searchRoot in searchRoots)
        {
            if (!Directory.Exists(searchRoot)) continue;
            foreach (var file in Directory.EnumerateFiles(searchRoot, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".otf", StringComparison.OrdinalIgnoreCase))
                    continue;
                var leaf = Path.GetFileName(file);
                if (string.IsNullOrWhiteSpace(leaf)) continue;
                var dest = Path.Combine(assetsDir, leaf);
                try
                {
                    File.Copy(file, dest, overwrite: true);
                    if (!copied.Contains(leaf, StringComparer.OrdinalIgnoreCase))
                        copied.Add(leaf);
                }
                catch
                {
                    // best-effort
                }
            }
        }

        foreach (var file in XamarinHeadFonts(mauiRoot))
        {
            var leaf = Path.GetFileName(file);
            if (copied.Contains(leaf, StringComparer.OrdinalIgnoreCase)) continue;
            try
            {
                File.Copy(file, Path.Combine(assetsDir, leaf), overwrite: true);
                copied.Add(leaf);
            }
            catch
            {
                // best-effort
            }
        }

        WriteMauiFontAliases(mauiRoot, assetsDir);
        return copied;
    }

    /// <summary>
    /// Xamarin.Forms heads link shared fonts into the app (<c>AndroidAsset</c> / <c>BundleResource</c>
    /// / <c>Content Include="..\CommonResources\Fonts\poppins\Poppins-Regular.ttf"</c>) or keep them in Assets.
    /// </summary>
    private static List<string> XamarinHeadFonts(string sharedRoot)
    {
        var fonts = new List<string>();
        var parent = Path.GetDirectoryName(Path.GetFullPath(sharedRoot).TrimEnd(Path.DirectorySeparatorChar));
        if (parent is null || !Directory.Exists(parent)) return fonts;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] heads;
        try { heads = Directory.GetDirectories(parent); }
        catch { return fonts; }
        foreach (var head in heads)
        {
            try
            {
                var csprojs = Directory.GetFiles(head, "*.csproj");
                if (csprojs.Length == 0) continue;
                foreach (var csproj in csprojs)
                {
                    foreach (Match m in Regex.Matches(
                                 File.ReadAllText(csproj), @"Include=""(?<path>[^""]+\.(?:ttf|otf))""", RegexOptions.IgnoreCase))
                    {
                        var full = Path.GetFullPath(Path.Combine(head, m.Groups["path"].Value.Replace('\\', Path.DirectorySeparatorChar)));
                        if (File.Exists(full) && seen.Add(Path.GetFileName(full)))
                            fonts.Add(full);
                    }
                }
                var assets = Path.Combine(head, "Assets");
                if (!Directory.Exists(assets)) continue;
                foreach (var f in Directory.GetFiles(assets, "*.*", SearchOption.AllDirectories))
                {
                    var ext = Path.GetExtension(f);
                    if ((ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase) || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase)) &&
                        seen.Add(Path.GetFileName(f)))
                        fonts.Add(f);
                }
            }
            catch
            {
                // best-effort: unreadable or vanishing sibling folders
            }
        }
        return fonts;
    }

    public const string FontAliasesFileName = "font-aliases.txt";

    /// <summary>
    /// MAUI <c>fonts.AddFont("MaterialIconsRound-Regular.otf", "MaterialIcons")</c> — Live
    /// <c>fontFamily: 'MaterialIcons'</c> must resolve to that file, not a missing glyph.
    /// </summary>
    public static void WriteMauiFontAliases(string mauiRoot, string assetsDir)
    {
        var lines = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(mauiRoot, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                    continue;
                var text = File.ReadAllText(file);
                foreach (Match m in Regex.Matches(
                             text,
                             @"AddFont\(\s*""(?<file>[^""]+)""\s*,\s*""(?<alias>[^""]+)""\s*\)"))
                {
                    var leaf = Path.GetFileNameWithoutExtension(m.Groups["file"].Value);
                    var alias = m.Groups["alias"].Value.Trim();
                    if (string.IsNullOrWhiteSpace(leaf) || string.IsNullOrWhiteSpace(alias))
                        continue;
                    var line = alias + "=" + leaf;
                    if (!lines.Contains(line, StringComparer.OrdinalIgnoreCase))
                        lines.Add(line);
                }
            }
        }
        catch
        {
            // best-effort
        }

        if (lines.Count == 0)
            return;
        Directory.CreateDirectory(assetsDir);
        File.WriteAllLines(Path.Combine(assetsDir, FontAliasesFileName), lines);
    }

    /// <summary>
    /// Copy MAUI <c>Resources/Images/**</c> (and Embedded) into TalkDSL <c>Assets/</c> by leaf name
    /// so Live <c>Image source: 'ghost.png'</c> resolves.
    /// </summary>
    /// <summary>MAUI <c>Resources/Raw</c> clips played by <c>ResourceVideoSource</c> (Video source: 'AppleVideo.mp4').</summary>
    private static bool IsRawVideoAsset(string file, string ext) =>
        (ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
         ext.Equals(".m4v", StringComparison.OrdinalIgnoreCase) ||
         ext.Equals(".mov", StringComparison.OrdinalIgnoreCase)) &&
        file.Contains($"{Path.DirectorySeparatorChar}Raw{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The resx strings the views reference, as data: one table per culture plus
    /// <c>localized:</c>, which picks the table for the device language and falls back to neutral.
    /// </summary>
    internal static string LocalizedStringsSource(MauiProjectInfo project)
    {
        if (project.LocalizedStrings.Count == 0) return "";
        var cls = MauiNaming.LocalizedStringsClass;
        string TableSelector(string culture) => culture.Length == 0
            ? "neutral"
            : "culture" + string.Concat(culture.Split('-', '_').Select(p => p.Length == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));

        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine($"SmalltalkObject subclass: #{cls}");
        sb.AppendLine("    instanceVariableNames: ''");
        sb.AppendLine("    classVariableNames: ''.");
        sb.AppendLine();
        sb.AppendLine($"{cls} class >> localized: key [");
        sb.AppendLine("    <protocol: 'localization'>");
        sb.AppendLine("    | lang found |");
        sb.AppendLine("    lang := '' currentUiLanguage.");
        var seenLanguages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in project.LocalizedStrings.Keys.Where(c => c.Length > 0))
        {
            var language = culture.Split('-', '_')[0].ToLowerInvariant();
            if (!seenLanguages.Add(language)) continue;
            sb.AppendLine($"    (found isNil and: [ lang = '{language}' ]) ifTrue: [ found := self {TableSelector(culture)} at: key ].");
        }
        sb.AppendLine("    found isNil ifTrue: [ found := self neutral at: key ].");
        sb.AppendLine("    ^ found isNil ifTrue: [ key asString ] ifFalse: [ found ]");
        sb.AppendLine("]");
        if (!project.LocalizedStrings.ContainsKey(""))
            project.LocalizedStrings[""] = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (culture, table) in project.LocalizedStrings)
        {
            sb.AppendLine();
            sb.AppendLine($"{cls} class >> {TableSelector(culture)} [");
            sb.AppendLine("    <protocol: 'localization'>");
            sb.AppendLine("    ^ #{");
            var rows = table.Select(kv => $"        #{kv.Key} -> {MauiNaming.EscapeSmalltalkString(kv.Value)}").ToList();
            sb.AppendLine(string.Join(".\n", rows));
            sb.AppendLine("    }");
            sb.AppendLine("]");
        }
        return sb.ToString();
    }

    /// <summary>
    /// Xamarin.Forms platform images are referenced by bare name (<c>Source="logo_splash"</c>);
    /// point <c>source: 'logo_splash'</c> at the copied asset file so every host finds it.
    /// </summary>
    internal static string AddImageSourceExtensions(string appSource, IReadOnlyList<string> assets)
    {
        var byStem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var leaf in assets)
            byStem.TryAdd(Path.GetFileNameWithoutExtension(leaf), leaf);
        if (byStem.Count == 0) return appSource;
        // Seeded row fields shown through source: (item at: #picture) → #picture -> 'img_1' in init.
        var sourceKeys = Regex.Matches(appSource, @"source:\s*\(+(?:item|model) at: #(?<k>[A-Za-z_][A-Za-z0-9_]*)\)")
            .Select(m => Regex.Escape(m.Groups["k"].Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var seededField = sourceKeys.Count == 0
            ? null
            : new Regex(@"#(?:" + string.Join("|", sourceKeys) + @") -> '(?<name>[A-Za-z0-9_\-]+)'");
        var lines = appSource.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (seededField is not null)
                lines[i] = seededField.Replace(lines[i], m =>
                    byStem.TryGetValue(m.Groups["name"].Value, out var leaf)
                        ? m.Value[..(m.Groups["name"].Index - m.Index)] + leaf + "'"
                        : m.Value);
            if (!lines[i].Contains("source: ", StringComparison.Ordinal)) continue;
            lines[i] = Regex.Replace(lines[i], @"'(?<name>[A-Za-z0-9_\-]+)'", m =>
                byStem.TryGetValue(m.Groups["name"].Value, out var leaf) ? $"'{leaf}'" : m.Value);
        }
        return string.Join('\n', lines);
    }

    /// <summary>
    /// Xamarin.Forms keeps images in the platform heads next to the shared project:
    /// <c>*.Android/Resources/drawable-*</c>, <c>*.iOS/Resources</c>, <c>*.UWP/Assets</c>.
    /// Yields Android first (densest common bucket first), then iOS, then UWP.
    /// </summary>
    private static IEnumerable<string> XamarinHeadImages(string sharedRoot)
    {
        string[] imageExts = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp"];
        string[] densities = ["drawable-xxhdpi", "drawable-xhdpi", "drawable", "drawable-hdpi", "drawable-xxxhdpi", "drawable-mdpi"];
        var heads = new List<string> { sharedRoot };
        var parent = Path.GetDirectoryName(Path.GetFullPath(sharedRoot).TrimEnd(Path.DirectorySeparatorChar));
        if (parent is not null && Directory.Exists(parent))
            heads.AddRange(Directory.EnumerateDirectories(parent).Where(d => !d.Equals(sharedRoot, StringComparison.OrdinalIgnoreCase)));
        // migrate-maui is often pointed at the solution folder; platform heads sit one level down.
        try
        {
            heads.AddRange(Directory.EnumerateDirectories(sharedRoot)
                .Where(d => d.EndsWith(".Android", StringComparison.OrdinalIgnoreCase) ||
                            d.EndsWith(".iOS", StringComparison.OrdinalIgnoreCase) ||
                            d.EndsWith(".UWP", StringComparison.OrdinalIgnoreCase)));
        }
        catch
        {
            // best-effort
        }

        IEnumerable<string> Images(string dir) => Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir).Where(f => imageExts.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            : [];

        foreach (var head in heads)
            foreach (var density in densities)
                foreach (var f in Images(Path.Combine(head, "Resources", density)))
                    yield return f;
        foreach (var head in heads.Where(h => h.EndsWith(".iOS", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var f in Images(Path.Combine(head, "Resources")))
                if (!Path.GetFileNameWithoutExtension(f).Contains('@'))
                    yield return f;
            var xcassets = Path.Combine(head, "Assets.xcassets");
            if (!Directory.Exists(xcassets)) continue;
            foreach (var set in Directory.EnumerateDirectories(xcassets, "*.imageset"))
            {
                foreach (var f in Images(set))
                {
                    if (Path.GetFileNameWithoutExtension(f).Contains('@')) continue;
                    yield return f;
                }
            }
        }
        foreach (var head in heads.Where(h => h.EndsWith(".UWP", StringComparison.OrdinalIgnoreCase)))
            foreach (var f in Images(Path.Combine(head, "Assets")))
                if (!IsUwpTileAsset(Path.GetFileName(f)))
                    yield return f;
    }

    private static bool IsUwpTileAsset(string leaf) =>
        leaf.Contains(".scale-", StringComparison.OrdinalIgnoreCase) ||
        leaf.Contains(".targetsize-", StringComparison.OrdinalIgnoreCase) ||
        leaf.StartsWith("StoreLogo", StringComparison.OrdinalIgnoreCase);

    internal static List<string> CopyMauiImageAssets(string mauiRoot, string outputDir)
    {
        var copied = new List<string>();
        var assetsDir = Path.Combine(outputDir, "Assets");
        Directory.CreateDirectory(assetsDir);

        // Project root, or parent of a nested csproj folder (Apps/BugSweeper vs BugSweeper/BugSweeper).
        var searchRoots = new List<string>
        {
            Path.Combine(mauiRoot, "Resources", "Images"),
            Path.Combine(mauiRoot, "Resources", "Embedded"),
            Path.Combine(mauiRoot, "Resources", "Raw")
        };
        // Xamarin.Forms solutions often keep Images next to the shared project, not inside it.
        var parent = Path.GetDirectoryName(Path.GetFullPath(mauiRoot).TrimEnd(Path.DirectorySeparatorChar));
        if (parent is not null)
            searchRoots.Add(Path.Combine(parent, "Resources", "Images"));
        try
        {
            foreach (var imagesDir in Directory.EnumerateDirectories(
                         mauiRoot, "Images", SearchOption.AllDirectories))
            {
                if (imagesDir.Contains($"{Path.DirectorySeparatorChar}Resources{Path.DirectorySeparatorChar}Images",
                        StringComparison.OrdinalIgnoreCase) &&
                    !searchRoots.Contains(imagesDir, StringComparer.OrdinalIgnoreCase))
                    searchRoots.Add(imagesDir);
            }
        }
        catch
        {
            // best-effort discovery
        }

        foreach (var searchRoot in searchRoots)
        {
            if (!Directory.Exists(searchRoot)) continue;
            foreach (var file in Directory.EnumerateFiles(searchRoot, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".gif", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".webp", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) &&
                    !IsRawVideoAsset(file, ext))
                    continue;

                var leaf = Path.GetFileName(file);
                if (string.IsNullOrWhiteSpace(leaf)) continue;
                var dest = Path.Combine(assetsDir, leaf);
                try
                {
                    File.Copy(file, dest, overwrite: true);
                    if (!copied.Contains(leaf, StringComparer.OrdinalIgnoreCase))
                        copied.Add(leaf);
                }
                catch
                {
                    // best-effort — missing assets still leave a Live placeholder
                }
            }
        }

        foreach (var file in XamarinHeadImages(mauiRoot))
        {
            var leaf = Path.GetFileName(file);
            if (copied.Contains(leaf, StringComparer.OrdinalIgnoreCase)) continue;
            try
            {
                File.Copy(file, Path.Combine(assetsDir, leaf), overwrite: true);
                copied.Add(leaf);
            }
            catch
            {
                // best-effort — missing assets still leave a Live placeholder
            }
        }

        foreach (var png in MauiSvgRaster.WritePngSiblings(assetsDir))
        {
            if (!copied.Contains(png, StringComparer.OrdinalIgnoreCase))
                copied.Add(png);
        }

        foreach (var leaf in MauiLocalizationHoister.LocalizedImageLeaves(mauiRoot))
        {
            var picked = MauiLocalizationHoister.PickLocalizedImage(mauiRoot, leaf);
            if (string.IsNullOrWhiteSpace(picked) || !File.Exists(picked))
                continue;
            var dest = Path.Combine(assetsDir, leaf);
            try
            {
                File.Copy(picked, dest, overwrite: true);
                if (!copied.Contains(leaf, StringComparer.OrdinalIgnoreCase))
                    copied.Add(leaf);
            }
            catch
            {
                // best-effort — a missing flag still leaves the Image placeholder
            }
        }

        return copied.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string PatchProjectAssetsList(string projectsSt, IReadOnlyList<string> assets)
    {
        if (assets.Count == 0) return projectsSt;
        var quoted = string.Join(" ", assets.Select(a => $"'{a.Replace("'", "''")}'"));
        return System.Text.RegularExpressions.Regex.Replace(
            projectsSt,
            @"#assets\s*->\s*#\([^)]*\)",
            $"#assets -> #( {quoted} )",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private static void WriteFlyoutPlatformExtensions(string outputDir, MauiMigrationResult result)
    {
        var platforms = new (string Folder, string FileName, string Protocol, string Prefix)[]
        {
            ("iOS", "FlyoutChrome.ios.st", "native-ios", "ios-status:"),
            ("Android", "FlyoutChrome.android.st", "native-android", "android-status:"),
            ("macOS", "FlyoutChrome.macos.st", "native-macos", "macos-status:"),
            ("Windows", "FlyoutChrome.win.st", "native-windows", "windows-status:")
        };

        foreach (var (folder, fileName, protocol, prefix) in platforms)
        {
            var dir = Path.Combine(outputDir, "Platforms", folder);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, fileName);
            var source =
                $"\"Platform extension for the migrated Flyout status bar. No MAUI handler.\"\n" +
                $"FlyoutChrome class >> applyStatusBarForRoute: route [\n" +
                $"    <protocol: '{protocol}'>\n" +
                $"    ^ '{prefix}' , route asString\n" +
                $"]\n";
            File.WriteAllText(path, source);
            result.GeneratedFiles.Add(path);
        }

        var interopPath = Path.Combine(outputDir, "talkdsl.interop.json");
        var interop = """
{
  "libraries": [],
  "mappings": [
    {
      "receiverType": "FlyoutChrome",
      "selector": "applyStatusBarForRoute:",
      "swiftTemplate": "ssConcat(\"ios-status:\", {0})",
      "kotlinTemplate": "ssConcat(\"android-status:\", {0})",
      "csharpTemplate": "TalkDSLRuntime.Concat(\"aot-status:\", {0})",
      "csharpDesktopTemplate": "TalkDSLRuntime.Concat(\"desktop-status:\", {0})"
    }
  ]
}
""";
        File.WriteAllText(interopPath, interop);
        result.GeneratedFiles.Add(interopPath);
    }

    private static void ValidateGeneratedWorkspace(
        string outputDir,
        string entryClassName,
        bool buildNativeTargets,
        MauiMigrationResult result)
    {
        try
        {
            var parser = new SmalltalkParser();
            foreach (var file in result.GeneratedFiles.Where(f => f.EndsWith(".st", StringComparison.OrdinalIgnoreCase)))
            {
                var (classes, methods) = parser.ParseFile(file);
                if (classes.Count == 0 && methods.Count == 0)
                    throw new InvalidOperationException($"Generated file '{Path.GetFileName(file)}' produced no classes or methods.");
            }

            var ws = new SmalltalkWorkspace(outputDir);
            var appInst = ws.Interpreter.Instantiate(entryClassName);
            var initVal = ws.Interpreter.SendMessage(appInst, "init");
            var (model, _) = StTransition.Unwrap(initVal);

            // Smoke-test view:dispatch: with a no-op Smalltalk block.
            var noopDispatch = ws.Interpreter.Evaluate("[ :m | m ]");
            var rootView = ws.Interpreter.SendMessage(appInst, "view:dispatch:", model, noopDispatch);
            if (rootView is not StWidgetNode)
                throw new InvalidOperationException($"{entryClassName}>>view:dispatch: did not return a widget tree.");

            if (buildNativeTargets)
            {
                ws.RebuildAllTargets();
                result.EmissionGatePassed = true;
            }

            result.ValidationSucceeded = true;
            result.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                outputDir,
                null,
                "Validation",
                $"Verified {entryClassName} parses cleanly and evaluates init + view:dispatch: ({SmalltalkInterpreter.FormatValue(rootView)})."));
        }
        catch (Exception ex)
        {
            result.ValidationSucceeded = false;
            result.ValidationError = ex.Message;
            result.GateErrors.Add("SmalltalkParser / interpreter: " + ex.Message);
            result.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                outputDir,
                null,
                "Validation",
                $"Post-migration validation failed: {ex.Message}"));
        }
    }

    private static void RunFlyoutVerificationGate(string outputDir, string projectName, MauiMigrationResult result)
    {
        if (!result.ValidationSucceeded)
        {
            result.EmissionGatePassed = false;
            result.BuildGatePassed = false;
            return;
        }

        try
        {
            var workspace = new SmalltalkWorkspace(outputDir);
            workspace.RebuildAllTargets();
            result.EmissionGatePassed = true;
            result.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                outputDir,
                null,
                "St2Native",
                $"St2Native.Cli emission wrote Swift, Kotlin, C#, and C# desktop under Generated/{projectName}."));
        }
        catch (Exception ex)
        {
            result.EmissionGatePassed = false;
            result.GateErrors.Add("St2Native.Cli emission: " + ex.Message);
            result.BuildGatePassed = false;
            return;
        }

        var generated = Path.Combine(outputDir, "Generated", projectName);
        var errorsBeforeMarkers = result.GateErrors.Count;
        RequireGeneratedMarker(generated, Path.Combine("Swift", projectName + ".swift"), "NavigationSplitView", result);
        RequireGeneratedMarker(generated, Path.Combine("Kotlin", "Main.kt"), "ModalNavigationDrawer", result);
        RequireGeneratedMarker(generated, Path.Combine("CSharp", projectName + ".g.cs"), "TalkDSLFlyoutBindings", result);
        RequireGeneratedMarker(generated, Path.Combine("CSharpDesktop", "TalkDSLDesktopRuntime.cs"), "new SplitView", result);
        if (result.GateErrors.Count > errorsBeforeMarkers)
            result.EmissionGatePassed = false;

        var csharpProj = Path.Combine(generated, "CSharp", projectName + ".csproj");
        var desktopProj = Path.Combine(generated, "CSharpDesktop", projectName + ".csproj");
        var csharpOk = DotNetBuild(csharpProj, result);
        var desktopOk = DotNetBuild(desktopProj, result);
        result.BuildGatePassed = csharpOk && desktopOk;
    }

    private static void RequireGeneratedMarker(string generatedRoot, string relativePath, string needle, MauiMigrationResult result)
    {
        var path = Path.Combine(generatedRoot, relativePath);
        if (!File.Exists(path))
        {
            result.GateErrors.Add($"Missing emitted file '{relativePath}'.");
            return;
        }

        var text = File.ReadAllText(path);
        if (!text.Contains(needle, StringComparison.Ordinal))
            result.GateErrors.Add($"Emitted '{relativePath}' does not contain '{needle}'.");
    }

    private static bool DotNetBuild(string csprojPath, MauiMigrationResult result)
    {
        if (!File.Exists(csprojPath))
        {
            result.GateErrors.Add("Missing generated project: " + csprojPath);
            return false;
        }

        var psi = new ProcessStartInfo("dotnet", $"build \"{csprojPath}\" --nologo -v q")
        {
            WorkingDirectory = Path.GetDirectoryName(csprojPath) ?? Directory.GetCurrentDirectory(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        using var process = Process.Start(psi);
        if (process is null)
        {
            result.GateErrors.Add("Could not start dotnet build for " + csprojPath);
            return false;
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(180000))
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already exiting */ }
            result.GateErrors.Add("dotnet build timed out: " + csprojPath);
            return false;
        }

        if (process.ExitCode == 0)
            return true;

        var tail = (stdout.ToString() + stderr.ToString()).Trim();
        if (tail.Length > 1200)
            tail = tail[^1200..];
        result.GateErrors.Add($"dotnet build failed ({process.ExitCode}) for {Path.GetFileName(csprojPath)}: {tail}");
        return false;
    }

    private static string BuildRouteReport(MauiProjectInfo project, MauiMigrationResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Flyout migration route — {result.ProjectName}");
        sb.AppendLine();
        sb.AppendLine($"- **Classified mode:** `{result.ClassifiedMode}`");
        sb.AppendLine($"- **Final mode:** `{result.RouteMode}`");
        sb.AppendLine($"- **Promoted:** {(result.Promoted ? "yes" : "no")}");
        sb.AppendLine($"- **SmalltalkParser + init/view:** {(result.ValidationSucceeded ? "passed" : "failed")}");
        sb.AppendLine($"- **St2Native.Cli emission:** {(result.EmissionGatePassed ? "passed" : "failed")}");
        sb.AppendLine($"- **dotnet build:** {(result.BuildGatePassed ? "passed" : "failed")}");
        sb.AppendLine();
        sb.AppendLine("## Why this mode");
        sb.AppendLine();
        if (result.RouteReasons.Count == 0)
            sb.AppendLine("_No reasons recorded._");
        else
        {
            foreach (var reason in result.RouteReasons)
                sb.AppendLine($"- {reason}");
        }
        sb.AppendLine();
        sb.AppendLine("## Original MAUI source");
        sb.AppendLine();
        foreach (var page in project.Pages.Where(p => p.IsFlyoutPage))
        {
            sb.AppendLine($"- XAML: `{page.XamlFilePath}`");
            if (!string.IsNullOrWhiteSpace(page.CodeBehindFilePath))
                sb.AppendLine($"- Code-behind: `{page.CodeBehindFilePath}`");
            if (page.ViewModel is not null)
                sb.AppendLine($"- ViewModel: `{page.ViewModel.FilePath}`");
        }
        if (!string.IsNullOrWhiteSpace(project.CsprojPath))
            sb.AppendLine($"- Project: `{project.CsprojPath}`");
        sb.AppendLine();
        sb.AppendLine("## Draft Smalltalk");
        sb.AppendLine();
        foreach (var file in result.GeneratedFiles.Where(f => f.EndsWith(".st", StringComparison.OrdinalIgnoreCase)))
            sb.AppendLine($"- `{file}`");
        sb.AppendLine();
        sb.AppendLine("## Verification errors");
        sb.AppendLine();
        if (result.GateErrors.Count == 0)
            sb.AppendLine("_None._");
        else
        {
            foreach (var error in result.GateErrors)
                sb.AppendLine($"- {error}");
        }
        sb.AppendLine();
        if (result.Promoted)
        {
            sb.AppendLine("Promoted=yes (final mode Deterministic): parsing, native emission, and `dotnet build` gates passed.");
        }
        else
        {
            sb.AppendLine("Promoted=no. The Flyout Migration Agent should edit `Shared/*.st` so `update:model:` stays immutable, `view:dispatch:` stays a `Flyout` cascade (`flyout:` = Children[0], `detail:` = Children[1], `; yourself`), and platform calls live in `Platforms/*` plus `talkdsl.interop.json`.");
        }
        sb.AppendLine();
        return sb.ToString();
    }

    private static string BuildMarkdownReport(MauiProjectInfo project, MauiMigrationResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# TalkDSL MAUI Migration Report — {result.ProjectName}");
        sb.AppendLine();
        sb.AppendLine($"- **Source MAUI directory:** `{result.InputDirectory}`");
        sb.AppendLine($"- **Generated TalkDSL workspace:** `{result.OutputDirectory}`");
        sb.AppendLine($"- **Entry MVU class:** `{result.EntryClassName}`");
        sb.AppendLine($"- **Project manifest:** `{result.ProjectManifestClassName}`");
        sb.AppendLine($"- **Validation:** {(result.ValidationSucceeded ? "Passed (SmalltalkParser + init + view:dispatch:)" : $"Failed — {result.ValidationError}")}");
        if (result.RouteApplies)
        {
            sb.AppendLine($"- **Flyout route:** `{result.ClassifiedMode}` classified, `{result.RouteMode}` final, promoted: {(result.Promoted ? "yes" : "no")}");
            sb.AppendLine($"- **Emission gate:** {(result.EmissionGatePassed ? "passed" : "failed")}");
            sb.AppendLine($"- **dotnet build gate:** {(result.BuildGatePassed ? "passed" : "failed")}");
            if (!string.IsNullOrWhiteSpace(result.RouteReportPath))
                sb.AppendLine($"- **Route audit:** `{result.RouteReportPath}`");
        }
        sb.AppendLine();
        if (result.RouteApplies)
        {
            sb.AppendLine("## Flyout route");
            sb.AppendLine();
            foreach (var reason in result.RouteReasons)
                sb.AppendLine($"- {reason}");
            if (result.GateErrors.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Verification errors:");
                sb.AppendLine();
                foreach (var error in result.GateErrors)
                    sb.AppendLine($"- {error}");
            }
            sb.AppendLine();
        }
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"- Pages migrated: **{result.PagesMigrated}**");
        sb.AppendLine($"- State properties migrated: **{result.PropertiesMigrated}**");
        sb.AppendLine($"- Commands migrated: **{result.CommandsMigrated}**");
        sb.AppendLine($"- Widgets mapped: **{result.WidgetsMapped}**");
        sb.AppendLine($"- Diagnostics: **{result.GapCount}** gap(s), **{result.WarningCount}** warning(s), **{result.InfoCount}** info");
        if (project.StyleCatalog is not null)
        {
            sb.AppendLine($"- Style catalog: **{project.StyleCatalog.ColorCount}** resource value(s), **{project.StyleCatalog.StyleCount}** style(s)");
            sb.AppendLine($"- Resources resolved: **{project.StyleCatalog.ResolvedKeys.Count}**, unresolved: **{project.StyleCatalog.UnresolvedKeys.Count}**");
        }
        sb.AppendLine($"- Interactions hoisted: **{project.HoistedInteractions.Count}**");
        sb.AppendLine();

        if (project.StyleCatalog is not null)
        {
            sb.AppendLine("## Styles & resources");
            sb.AppendLine();
            if (project.StyleCatalog.ResolvedKeys.Count == 0 && project.StyleCatalog.UnresolvedKeys.Count == 0)
                sb.AppendLine("_No StaticResource/DynamicResource lookups during this migrate._");
            else
            {
                foreach (var key in project.StyleCatalog.ResolvedKeys)
                    sb.AppendLine($"- Resolved `{key}`");
                foreach (var key in project.StyleCatalog.UnresolvedKeys)
                    sb.AppendLine($"- **Unresolved** `{key}`");
            }
            sb.AppendLine();
        }

        if (project.HoistedInteractions.Count > 0)
        {
            sb.AppendLine("## Behaviors / Effects / VSM / Triggers (hoisted to ViewModel)");
            sb.AppendLine();
            foreach (var h in project.HoistedInteractions)
            {
                var loc = h.Line > 0 ? $"{h.SourceFile}:{h.Line}" : h.SourceFile;
                var target = !string.IsNullOrWhiteSpace(h.MessageSymbol)
                    ? $"#{h.MessageSymbol}"
                    : (!string.IsNullOrWhiteSpace(h.ModelKey) ? $"#{h.ModelKey}" : "(inline)");
                sb.AppendLine($"- **[{h.Kind}]** `{h.SourceType}` on `<{h.ControlElement}>` → {target} (`{loc}`): {h.Summary}");
            }
            sb.AppendLine();
        }

        AppendGapSection(sb, result.Diagnostics.Where(d => d.Severity == MauiDiagnosticSeverity.Gap).ToList(), result);
        AppendDiagnosticSection(sb, "Warnings (Simplified / Best-Effort Mappings)", result.Diagnostics.Where(d => d.Severity == MauiDiagnosticSeverity.Warning).ToList());
        AppendDiagnosticSection(sb, "Info", result.Diagnostics.Where(d => d.Severity == MauiDiagnosticSeverity.Info).ToList());

        sb.AppendLine("## Next Steps");
        sb.AppendLine();
        sb.AppendLine($"1. Open `{result.OutputDirectory}` in `TalkDSL.Studio` or run `dotnet run --project src/St2Native.Cli -- \"{result.OutputDirectory}\"` to emit Swift, Kotlin, C#, and C# Desktop targets.");
        sb.AppendLine("2. Review **Migration Gaps** (and `MigrationGaps/*.md`) — implement Suggested Smalltalk in `Shared/*.st`, then set `- **Status:** Resolved …` in the gap file. Remigrate keeps those fixes. Resolutions ship in `src/St2Native.Core/Migration/Maui/BundledResolvedGaps/` (repo) and are also published to `~/.talkdsl/maui-resolved-gaps/` (machine). Override the user catalog with `TALKDSL_MAUI_RESOLVED_GAPS`.");
        sb.AppendLine("3. Wire native NuGet or platform services through `talkdsl.interop.json` if needed.");

        return sb.ToString();
    }

    private static void AppendGapSection(
        StringBuilder sb,
        List<MauiMigrationDiagnostic> items,
        MauiMigrationResult result)
    {
        sb.AppendLine("## Migration Gaps (Manual Follow-up Required)");
        sb.AppendLine();
        if (items.Count == 0)
        {
            sb.AppendLine("_None._");
            sb.AppendLine();
            return;
        }

        if (!string.IsNullOrWhiteSpace(result.MigrationGapsDirectory))
            sb.AppendLine($"Per-gap files: `{result.MigrationGapsDirectory}`");
        sb.AppendLine();

        foreach (var d in items)
        {
            var loc = d.Line is > 0 ? $"{d.SourceFile}:{d.Line}" : d.SourceFile;
            sb.AppendLine($"### [{d.Subject}] (`{loc}`)");
            sb.AppendLine();
            sb.AppendLine(d.Message);
            if (!string.IsNullOrWhiteSpace(d.Suggestion))
                sb.AppendLine($"_{d.Suggestion}_");
            sb.AppendLine();

            var suggestion = d.GapSuggestion ?? MauiGapSuggestionBuilder.FromDiagnostic(d);
            sb.AppendLine($"**Category:** `{suggestion.Category}`");
            sb.AppendLine();
            sb.AppendLine("**Suggested Smalltalk**");
            sb.AppendLine();
            sb.AppendLine("```smalltalk");
            sb.AppendLine(suggestion.SuggestedSmalltalk.TrimEnd());
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("**Host / emitter notes**");
            sb.AppendLine();
            sb.AppendLine(suggestion.SuggestedHostNotes.TrimEnd());
            sb.AppendLine();
            if (!string.IsNullOrWhiteSpace(suggestion.SuggestedInterop))
            {
                sb.AppendLine("**Interop / Platforms sketch**");
                sb.AppendLine();
                sb.AppendLine("```");
                sb.AppendLine(suggestion.SuggestedInterop.TrimEnd());
                sb.AppendLine("```");
                sb.AppendLine();
            }
            if (!string.IsNullOrWhiteSpace(suggestion.AgentPrompt))
            {
                sb.AppendLine("**Agent prompt**");
                sb.AppendLine();
                sb.AppendLine("```");
                sb.AppendLine(suggestion.AgentPrompt.TrimEnd());
                sb.AppendLine("```");
                sb.AppendLine();
            }
        }
    }

    private static void AppendDiagnosticSection(
        StringBuilder sb,
        string heading,
        List<MauiMigrationDiagnostic> items)
    {
        sb.AppendLine($"## {heading}");
        sb.AppendLine();
        if (items.Count == 0)
        {
            sb.AppendLine("_None._");
            sb.AppendLine();
            return;
        }

        foreach (var d in items)
        {
            var loc = d.Line is > 0 ? $"{d.SourceFile}:{d.Line}" : d.SourceFile;
            sb.Append($"- **[{d.Subject}]** (`{loc}`): {d.Message}");
            if (!string.IsNullOrWhiteSpace(d.Suggestion))
                sb.Append($" _Suggestion: {d.Suggestion}_");
            sb.AppendLine();
        }
        sb.AppendLine();
    }
}
