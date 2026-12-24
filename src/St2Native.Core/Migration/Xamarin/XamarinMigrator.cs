using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace St2Native.Core.Migration.Xamarin;

/// <summary>
/// Xamarin.Forms MVVM → .NET MAUI MVVM with the fewest possible edits. Output is an ordinary MAUI app
/// (reflection allowed, no Native AOT); it never goes through TalkDSL <c>.st</c>.
/// </summary>
public static class XamarinMigrator
{
    public const string ReportFileName = "MIGRATION_REPORT.md";
    public const string TargetFrameworkVersion = "net11.0";
    private const string AndroidMinVersion = "24.0";
    private const string IosMinVersion = "15.0";

    private static readonly string[] RemovedPackagePrefixes =
        ["Xamarin.Forms", "Xamarin.Essentials", "Xamarin.AndroidX.", "Xamarin.Android.Support.", "Xamarin.Google.", "NETStandard.Library"];

    private static readonly Dictionary<string, string> PackagesNeedingReplacement = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Xamarin.CommunityToolkit"] = "CommunityToolkit.Maui",
        ["Prism.Forms"] = "Prism.Maui",
        ["Prism.DryIoc.Forms"] = "Prism.DryIoc.Maui",
        ["Prism.Unity.Forms"] = "Prism.Maui (Unity container)",
        ["MvvmCross.Forms"] = "MvvmCross with MAUI support",
        ["Rg.Plugins.Popup"] = "Mopups or CommunityToolkit.Maui Popup",
        ["FFImageLoading.Forms"] = "FFImageLoading.Maui",
        ["Xamarin.FFImageLoading.Forms"] = "FFImageLoading.Maui",
        ["Acr.UserDialogs"] = "Acr.UserDialogs (MAUI version) or CommunityToolkit.Maui",
        ["Xamarin.FFImageLoading"] = "FFImageLoading.Maui",
        ["SlideOverKit"] = "a `FlyoutPage` or CommunityToolkit.Maui `Popup` (SlideOverKit is built on Xamarin.Forms)",
    };

    /// <summary>Packages with a MAUI successor that keeps the API; the C# rewriter renames their namespaces.</summary>
    private static readonly Dictionary<string, (string Id, string Version, string Using, string BuilderCall)> DirectSuccessors =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Xamarin.CommunityToolkit.Markup"] = ("CommunityToolkit.Maui.Markup", "9.0.0", "CommunityToolkit.Maui.Markup", "UseMauiCommunityToolkitMarkup()"),
        };

    /// <summary>Xamarin.UITest / Test Cloud agents: the service is retired and MAUI apps cannot reference them.</summary>
    private static readonly HashSet<string> RetiredTestPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Xamarin.TestCloud.Agent", "Xamarin.UITest",
    };

    /// <summary><c>packages.config</c> lists dependencies flat; these go away with the package that pulled them in.</summary>
    private static readonly Dictionary<string, string[]> DependenciesOfReplacedPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Acr.UserDialogs"] = ["Acr.Support", "AndHUD", "Splat"],
        ["Xamarin.FFImageLoading.Forms"] = ["Xamarin.FFImageLoading"],
    };

    /// <summary>Build-time or polyfill packages with no purpose on .NET 11.</summary>
    private static readonly HashSet<string> ObsoleteInfrastructurePackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.NETCore.Platforms", "Microsoft.NETCore.Targets", "Microsoft.Bcl", "Microsoft.Bcl.Build", "Microsoft.Bcl.Async",
        "Microsoft.Net.Http", "Xamarin.Build.Download",
    };

    private static readonly Lazy<HashSet<string>> FrameworkAssemblyNames = new(() =>
        new HashSet<string>(
            Directory.EnumerateFiles(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
                .Select(Path.GetFileNameWithoutExtension)
                .OfType<string>(),
            StringComparer.OrdinalIgnoreCase));

    /// <summary>The package only ships an assembly that is now part of the .NET shared framework.</summary>
    private static bool IsInBoxPackage(string id) =>
        ObsoleteInfrastructurePackages.Contains(id) || FrameworkAssemblyNames.Value.Contains(id);

    private static readonly HashSet<string> KnownCompatiblePackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Newtonsoft.Json", "CommunityToolkit.Mvvm", "Microsoft.Toolkit.Mvvm", "sqlite-net-pcl", "Refit", "Polly",
        "MvvmLightLibsStd10", "System.Text.Json", "Microsoft.Extensions.DependencyInjection", "Microsoft.Extensions.Http",
    };

    private static readonly string[] AssemblyInfoGeneratedAttributes =
    [
        "AssemblyTitle", "AssemblyDescription", "AssemblyConfiguration", "AssemblyCompany", "AssemblyProduct",
        "AssemblyCopyright", "AssemblyTrademark", "AssemblyCulture", "AssemblyVersion", "AssemblyFileVersion",
        "AssemblyInformationalVersion"
    ];

    /// <summary>
    /// Reopens an earlier migration from its <see cref="ReportFileName"/> without touching any files, so work done
    /// in the output after migrating is kept. <paramref name="outputDir"/> is the output folder or the
    /// <c>&lt;App&gt;.Maui</c> folder itself. Returns <c>null</c> when no report is found.
    /// </summary>
    public static XamarinMigrationResult? LoadExisting(string xamarinSolutionDir, string outputDir)
    {
        var output = Path.GetFullPath(outputDir);
        if (!Directory.Exists(output))
            return null;
        var appRoot = File.Exists(Path.Combine(output, ReportFileName))
            ? output
            : Directory.GetDirectories(output, "*.Maui")
                .Where(d => File.Exists(Path.Combine(d, ReportFileName)))
                .OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d, ReportFileName)))
                .FirstOrDefault();
        if (appRoot is null)
            return null;

        var lines = File.ReadAllLines(Path.Combine(appRoot, ReportFileName));
        var title = lines.FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal)) ?? "";
        var dash = title.LastIndexOf(" — ", StringComparison.Ordinal);
        var appName = dash >= 0 ? title[(dash + 3)..].Trim() : Path.GetFileName(appRoot).Replace(".Maui", "");
        var layout = lines.Any(l => l.StartsWith("- **Layout:** multi-project", StringComparison.Ordinal))
            ? XamarinProjectLayout.MultiProject
            : XamarinProjectLayout.SingleProject;
        var solutionLine = lines.FirstOrDefault(l => l.StartsWith("- **Solution:** `", StringComparison.Ordinal));
        var solution = solutionLine is null ? appName + ".slnx" : solutionLine["- **Solution:** `".Length..].TrimEnd('`');

        var result = new XamarinMigrationResult
        {
            AppName = appName,
            SourceDirectory = Path.GetFullPath(xamarinSolutionDir),
            OutputDirectory = appRoot,
            Layout = layout,
            SolutionPath = Path.Combine(appRoot, solution),
            ReportPath = Path.Combine(appRoot, ReportFileName),
        };
        foreach (var line in lines.SkipWhile(l => l != "## Files"))
        {
            if (!line.StartsWith("| ", StringComparison.Ordinal))
                continue;
            var cells = line.Trim('|').Split(" | ");
            if (cells.Length < 4 || !Enum.TryParse<MigrationFileAction>(cells[0].Trim(), out var action))
                continue;
            var source = cells[1].Trim();
            var note = string.Join(" | ", cells.Skip(3)).Trim();
            result.Files.Add(new MigrationFileEntry(action, source.Length == 0 ? null : source, cells[2].Trim(), note.Length == 0 ? null : note));
        }
        if (Directory.Exists(result.GapsDirectory))
            result.GapFiles.AddRange(Directory.GetFiles(result.GapsDirectory, "*.md").OrderBy(f => f, StringComparer.Ordinal));
        return result;
    }

    public static XamarinMigrationResult Migrate(string xamarinSolutionDir, string outputDir, XamarinMigrationOptions? options = null)
    {
        options ??= new XamarinMigrationOptions();
        var source = Path.GetFullPath(xamarinSolutionDir);
        var output = Path.GetFullPath(outputDir);
        if (!Directory.Exists(source))
            throw new DirectoryNotFoundException($"Xamarin solution folder not found: {source}");
        if (IsSameOrInside(output, source))
            throw new InvalidOperationException("The output folder must be outside the Xamarin source folder; the source is never modified.");

        var projects = XamarinProjectScanner.Scan(source);
        var android = SelectHead(projects, XamarinProjectKind.Android);
        var ios = SelectHead(projects, XamarinProjectKind.iOS);
        var shared = SelectShared(projects, android, ios)
            ?? throw new InvalidOperationException($"No Xamarin.Forms shared project (a .csproj referencing Xamarin.Forms) found under {source}.");

        var appName = shared.Name;
        var appRoot = Path.Combine(output, appName + ".Maui");
        PrepareOutputFolder(appRoot);

        var rootNamespace = ReadProperty(shared.ProjectFile, "RootNamespace") ?? appName;
        var sharedOut = Path.Combine(appRoot, appName);
        var single = options.Layout == XamarinProjectLayout.SingleProject;
        var androidOut = android is null ? null : single ? Path.Combine(sharedOut, "Platforms", "Android") : Path.Combine(appRoot, android.Name);
        var iosOut = ios is null ? null : single ? Path.Combine(sharedOut, "Platforms", "iOS") : Path.Combine(appRoot, ios.Name);

        var result = new XamarinMigrationResult
        {
            AppName = appName,
            SourceDirectory = source,
            OutputDirectory = appRoot,
            Layout = options.Layout,
            SolutionPath = Path.Combine(appRoot, appName + ".slnx"),
        };
        result.Projects.AddRange(projects);

        var migrated = new[] { shared, android, ios }.OfType<XamarinProjectInfo>().ToList();
        var libraries = CollectLibraries(projects, migrated);
        var allSources = migrated
            .SelectMany(p => ProjectAndSharedFiles(p, ".cs"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(File.ReadAllText)
            .ToList();
        var declaredTypes = XamarinCSharpRewriter.CollectDeclaredTypes(allSources);
        var interfaces = CollectFirstInterfaces(allSources, declaredTypes);

        var registrations = new Dictionary<XamarinProjectKind, List<string>>();
        var rendererHosts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in migrated)
            registrations[project.Kind] = CollectRegistrations(project, rootNamespace, declaredTypes, interfaces, rendererHosts);

        var state = new MigrationState(result, source, appRoot);
        state.RendererHosts.UnionWith(rendererHosts);

        string CreateMauiAppCall(XamarinProjectKind kind, string? headNamespace)
        {
            var target = headNamespace is not null && headNamespace.StartsWith(rootNamespace + ".", StringComparison.Ordinal)
                ? "MauiProgram"
                : $"global::{rootNamespace}.MauiProgram";
            if (single || registrations.GetValueOrDefault(kind) is not { Count: > 0 } regs)
                return $"{target}.CreateMauiApp()";
            return $"{target}.CreateMauiApp(builder => {{ {string.Join(" ", regs.Select(r => $"builder.{r};"))} }})";
        }

        state.PageTypes.UnionWith(migrated.SelectMany(p => ProjectAndSharedFiles(p, ".xaml")).Select(XamlPageClassName).OfType<string>());
        MigrateProjectFiles(state, shared, sharedOut, rootNamespace, declaredTypes, _ => null, isHead: false, single);
        string? androidNamespace = null;
        if (android is not null && androidOut is not null)
        {
            androidNamespace = MigrateProjectFiles(state, android, androidOut, rootNamespace, declaredTypes,
                ns => CreateMauiAppCall(XamarinProjectKind.Android, ns), isHead: true, single);
        }
        if (ios is not null && iosOut is not null)
        {
            var iosNamespace = MigrateProjectFiles(state, ios, iosOut, rootNamespace, declaredTypes,
                ns => CreateMauiAppCall(XamarinProjectKind.iOS, ns), isHead: true, single);
            if (state.NeedsSceneDelegate && !declaredTypes.ContainsKey("SceneDelegate"))
                WriteIosSceneDelegate(state, iosOut, iosNamespace ?? rootNamespace + ".iOS");
        }

        var successors = migrated.SelectMany(p => p.Packages)
            .Select(p => DirectSuccessors.GetValueOrDefault(p.Id))
            .Where(s => s.Id is not null)
            .Distinct()
            .ToList();
        WriteMauiProgram(state, sharedOut, rootNamespace, declaredTypes, single ? registrations : new(), successors);
        if (android is not null && androidOut is not null && !state.HasAndroidApplicationClass)
        {
            var ns = androidNamespace ?? rootNamespace + ".Droid";
            WriteAndroidMainApplication(state, androidOut, ns, CreateMauiAppCall(XamarinProjectKind.Android, ns));
        }

        foreach (var library in libraries)
            CopyLibrary(state, library, Path.Combine(appRoot, library.Name));

        AddFileReferencesGap(state, migrated);
        var packages = PlanPackages(state, migrated);
        WriteProjects(state, shared, android, ios, sharedOut, androidOut, iosOut, rootNamespace, packages, single, libraries);
        WriteSolution(state, sharedOut, androidOut, iosOut, appName, android, ios, single, libraries);

        foreach (var skipped in projects.Except(migrated).Except(libraries))
            state.AddGap(SkippedProjectGap(source, skipped, shared, android, ios, migrated));

        WriteGaps(state);
        WriteReport(state);
        return result;
    }

    private sealed class MigrationState(XamarinMigrationResult result, string sourceRoot, string outputRoot)
    {
        public XamarinMigrationResult Result { get; } = result;
        public string SourceRoot { get; } = sourceRoot;
        public string OutputRoot { get; } = outputRoot;
        public bool HasAndroidApplicationClass { get; set; }
        public bool NeedsSceneDelegate { get; set; }
        public Dictionary<string, List<string>> ExcludedByProjectDir { get; } = new(StringComparer.Ordinal);
        public List<(string File, int Line, string Message)> ObsoleteApis { get; } = new();
        public List<string> DependencyServiceFiles { get; } = new();
        public List<string> EmbeddedResources { get; } = new();
        public HashSet<string> PageTypes { get; } = new(StringComparer.Ordinal);
        public List<string> CompatibilityRenderers { get; } = new();
        public HashSet<string> RendererHosts { get; } = new(StringComparer.Ordinal);
        public List<string> FramesReplaced { get; } = new();
        /// <summary>Paths relative to the project that builds the head (the shared project in the single layout).</summary>
        public List<string> AndroidNativeLibraries { get; } = new();
        public List<XamarinIosNativeLibrary> IosNativeLibraries { get; } = new();
        /// <summary>Linked files whose link path is outside the folder the SDK globs for their item type.</summary>
        public Dictionary<XamarinProjectKind, List<(string ItemType, string Path, string? LogicalName)>> ExplicitItems { get; } = new();
        public HashSet<string> ImportedSharedProjects { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void AddGap(XamarinMigrationGap gap) => Result.Gaps.Add(gap);
    }

    private static XamarinProjectInfo? SelectHead(IReadOnlyList<XamarinProjectInfo> projects, XamarinProjectKind kind) =>
        projects
            .Where(p => p.Kind == kind && !p.IsTest && !p.IsAppExtension)
            .OrderByDescending(p => p.StartsFormsApp)
            .ThenByDescending(p => p.ProjectReferences.Any(r => projects.Any(s => s.Kind == XamarinProjectKind.Shared && !s.IsTest && SamePath(s.ProjectFile, r))))
            .FirstOrDefault();

    private static XamarinProjectInfo? SelectShared(IReadOnlyList<XamarinProjectInfo> projects, XamarinProjectInfo? android, XamarinProjectInfo? ios)
    {
        var heads = new[] { android, ios }.OfType<XamarinProjectInfo>().ToList();
        return projects
            .Where(p => p.Kind == XamarinProjectKind.Shared)
            .OrderBy(p => p.IsTest)
            .ThenByDescending(p => heads.Count(h => h.ProjectReferences.Any(r => SamePath(r, p.ProjectFile))))
            .FirstOrDefault();
    }

    /// <summary>SDK-style class libraries (not Xamarin, not tests) the migrated projects reference, directly or transitively.</summary>
    private static List<XamarinProjectInfo> CollectLibraries(IReadOnlyList<XamarinProjectInfo> projects, List<XamarinProjectInfo> migrated)
    {
        var libraries = new List<XamarinProjectInfo>();
        var pending = new Queue<string>(migrated.SelectMany(p => p.ProjectReferences));
        while (pending.Count > 0)
        {
            var reference = pending.Dequeue();
            var project = projects.FirstOrDefault(p => SamePath(p.ProjectFile, reference));
            if (project is null || project.Kind != XamarinProjectKind.Other || project.IsTest || !project.IsSdkStyle
                || libraries.Contains(project) || migrated.Any(m => m.Name == project.Name))
                continue;
            libraries.Add(project);
            foreach (var r in project.ProjectReferences)
                pending.Enqueue(r);
        }
        return libraries.OrderBy(l => l.ProjectFile, StringComparer.Ordinal).ToList();
    }

    private static void CopyLibrary(MigrationState state, XamarinProjectInfo library, string outDir)
    {
        foreach (var file in XamarinProjectScanner.EnumerateFiles(library.Directory, "*"))
        {
            var target = Path.Combine(outDir, Path.GetRelativePath(library.Directory, file));
            WriteBytes(target, File.ReadAllBytes(file));
            state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Copied, Rel(state.SourceRoot, file), Rel(state.OutputRoot, target),
                "Referenced class library, copied unchanged."));
        }
    }

    private static IEnumerable<string> LibraryReferences(XamarinProjectInfo project, List<XamarinProjectInfo> libraries) =>
        libraries.Where(l => project.ProjectReferences.Any(r => SamePath(r, l.ProjectFile))).Select(l => l.Name);

    private static XamarinMigrationGap SkippedProjectGap(
        string source, XamarinProjectInfo project, XamarinProjectInfo shared, XamarinProjectInfo? android, XamarinProjectInfo? ios,
        List<XamarinProjectInfo> migrated)
    {
        var referencedBy = migrated.Where(m => m.ProjectReferences.Any(r => SamePath(r, project.ProjectFile))).Select(m => m.Name).ToList();
        var referencers = string.Join(", ", referencedBy.Select(n => $"`{n}`"));
        var blocking = referencedBy.Count == 0 ? ""
            : project.IsAppExtension ? $" It was bundled into {referencers}; the migrated app ships without it until it is ported."
            : $" It is referenced by {referencers}, which will not build until this is resolved.";
        var selected = project.Kind switch
        {
            XamarinProjectKind.Android => android,
            XamarinProjectKind.iOS => ios,
            XamarinProjectKind.Shared => shared,
            _ => null
        };
        var (message, whatToDo) = project switch
        {
            { IsTest: true } => (
                "Test project or device test runner; it was not migrated.",
                "Retarget the tests to the MAUI app if they are still needed (view-model tests usually only need a new `net11.0` test project)."),
            { IsAppExtension: true } => (
                "iOS app extension; the migrator only migrates the app head.",
                "Port it as a separate `net11.0-ios` project with `<IsAppExtension>true</IsAppExtension>`, referenced from the iOS head, or drop it."),
            { Kind: XamarinProjectKind.Android or XamarinProjectKind.iOS } => (
                project.StartsFormsApp
                    ? $"Another {project.Kind} app; `{selected?.Name}` was migrated as the {project.Kind} head."
                    : $"{project.Kind} class library; only the {project.Kind} head (`{selected?.Name}`) was migrated.",
                $"If the head needs it, port it as a `{TargetFrameworkVersion}-{project.Kind.ToString().ToLowerInvariant()}` class library (or move its code into the head); otherwise drop it."),
            { Kind: XamarinProjectKind.Shared } => (
                $"Another Xamarin.Forms project; `{shared.Name}` was migrated as the shared app.",
                "Port it as a MAUI class library if it is still needed, or move its code into the shared app."),
            { IsSdkStyle: false } when referencedBy.Count > 0 => (
                "Referenced class library in the old (non-SDK) project format; it was not copied.",
                "Convert it to an SDK-style project (`<Project Sdk=\"Microsoft.NET.Sdk\">`, `netstandard2.0`+ or `net11.0`), add it to the solution, and reference it."),
            _ => (
                "This project is not a Xamarin.Forms shared project or an Android / iOS head, so it was not migrated.",
                "Decide whether it is still needed (UWP heads, UI tests, and tools usually are not). Port it by hand if so.")
        };
        return new XamarinMigrationGap("Project", project.Name, Rel(source, project.ProjectFile), message + blocking, whatToDo);
    }

    /// <summary>Simple class name of a XAML file whose root is a page (<c>x:Class="App.Views.CatalogView"</c> → <c>CatalogView</c>).</summary>
    private static string? XamlPageClassName(string xamlFile)
    {
        var root = LoadXml(xamlFile);
        if (root is null || !XamarinXamlRewriter.PageRootElements.Contains(root.Name.LocalName))
            return null;
        var cls = root.Attributes().FirstOrDefault(a => a.Name.LocalName == "Class")?.Value;
        return cls?.Split('.')[^1];
    }

    private static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static string? MigrateProjectFiles(
        MigrationState state,
        XamarinProjectInfo project,
        string outDir,
        string rootNamespace,
        IReadOnlyDictionary<string, string> declaredTypes,
        Func<string?, string?> createMauiAppCall,
        bool isHead,
        bool single)
    {
        string? activityNamespace = null;
        var compileRoot = single ? Path.Combine(state.OutputRoot, state.Result.AppName) : outDir;

        var sharedProjectFiles = new List<(string File, string Rel)>();
        foreach (var projitems in XamarinProjectItems.ReadSharedProjectImports(project.ProjectFile))
        {
            if (!state.ImportedSharedProjects.Add(projitems))
                continue;
            var folder = Path.GetFileNameWithoutExtension(projitems);
            foreach (var (itemType, source, relative) in XamarinProjectItems.ReadSharedProjectItems(projitems))
            {
                var outRelative = folder + "/" + relative;
                sharedProjectFiles.Add((source, outRelative));
                if (itemType == "EmbeddedResource" && !relative.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                    state.EmbeddedResources.Add(Path.GetRelativePath(compileRoot, Path.Combine(outDir, outRelative)).Replace('\\', '/'));
            }
        }

        var projectFiles = XamarinProjectScanner.EnumerateFiles(project.Directory, "*")
            .Select(f => (File: f, Rel: Path.GetRelativePath(project.Directory, f)))
            .Concat(sharedProjectFiles);
        foreach (var (file, rel) in projectFiles)
        {
            var fileName = Path.GetFileName(file);
            var sourceRel = Rel(state.SourceRoot, file);

            if (file == project.ProjectFile || fileName.Equals("packages.config", StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".csproj.user", StringComparison.OrdinalIgnoreCase))
            {
                state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Skipped, sourceRel, "", "Replaced by the generated MAUI project file."));
                continue;
            }
            if (fileName.Equals("Resource.designer.cs", StringComparison.OrdinalIgnoreCase))
            {
                state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Skipped, sourceRel, "", ".NET for Android generates resource ids at build time."));
                continue;
            }
            if (project.Kind == XamarinProjectKind.Android && fileName is "Tabbar.axml" or "Tabbar.xml" or "Toolbar.axml" or "Toolbar.xml"
                && rel.Replace('\\', '/').Contains("Resources/layout/", StringComparison.OrdinalIgnoreCase))
            {
                state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Skipped, sourceRel, "", "Xamarin.Forms FormsAppCompatActivity layout; MAUI does not use it."));
                continue;
            }

            var outRel = rel;
            if (single && project.Kind == XamarinProjectKind.Android
                && rel.Replace('\\', '/').Equals("Properties/AndroidManifest.xml", StringComparison.OrdinalIgnoreCase))
                outRel = "AndroidManifest.xml";
            var target = Path.Combine(outDir, outRel);

            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext == ".cs")
            {
                var (bytes, text, bom) = ReadText(file);
                var context = new XamarinCSharpContext(project.Kind, rootNamespace, declaredTypes);
                var report = XamarinCSharpRewriter.Rewrite(text, context);
                if (report.IsIosAppDelegate || report.IsAndroidMauiApplication)
                    report = XamarinCSharpRewriter.Rewrite(text, context with { CreateMauiAppCall = createMauiAppCall(report.Namespace) });
                if (report.IsAndroidActivity || report.IsIosAppDelegate)
                    activityNamespace ??= report.Namespace;
                if (report.DeclaresAndroidApplication)
                    state.HasAndroidApplicationClass = true;

                if (report.HandlerRegistrations.Count > 0)
                    state.CompatibilityRenderers.Add(sourceRel);
                if (report.IsRendererOrEffect)
                {
                    WriteBytes(target, bytes);
                    var excludeRel = Path.GetRelativePath(compileRoot, target).Replace('\\', '/');
                    var key = compileRoot;
                    if (!state.ExcludedByProjectDir.TryGetValue(key, out var list))
                        state.ExcludedByProjectDir[key] = list = new List<string>();
                    list.Add(excludeRel);
                    state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.ExcludedFromBuild, sourceRel, Rel(state.OutputRoot, target),
                        "Custom renderer / effect: copied, excluded from the build until ported to a MAUI handler."));
                    state.AddGap(new XamarinMigrationGap("Renderer", Path.GetFileNameWithoutExtension(file), sourceRel,
                        "Custom effect, or a renderer whose base class (for example `EntryRenderer` or `PageRenderer` on Android) is not in MAUI 11 (there is no stable Microsoft.Maui.Controls.Compatibility 11 package), so the file is copied and excluded from the build.",
                        $"Port it to a MAUI handler (or a `Mapper.AppendToMapping` customization), register it in `MauiProgram.ConfigureMauiHandlers`, then remove its `<Compile Remove>` line from the project file. Until then the control uses the default MAUI look."));
                    continue;
                }

                var newText = report.NewText;
                if (isHead && fileName.Equals("AssemblyInfo.cs", StringComparison.OrdinalIgnoreCase))
                {
                    var stripped = StripGeneratedAssemblyAttributes(newText ?? text);
                    newText = stripped == text ? null : stripped;
                }

                foreach (var (message, line) in report.Gaps)
                    state.AddGap(new XamarinMigrationGap("Api", $"{Path.GetFileNameWithoutExtension(file)}_L{line}", $"{sourceRel} (line {line})", message, message));
                foreach (var (message, line) in report.ObsoleteApis)
                    state.ObsoleteApis.Add((sourceRel, line, message));
                if (report.UsesDependencyServiceGet)
                    state.DependencyServiceFiles.Add(sourceRel);

                WriteResult(state, file, target, bytes, newText, bom);
                continue;
            }

            if (ext == ".xaml")
            {
                var (bytes, text, bom) = ReadText(file);
                var (newText, gaps) = XamarinXamlRewriter.Rewrite(text, state.PageTypes);
                var (withBorders, framesReplaced) = XamarinXamlRewriter.ReplaceFramesInside(newText ?? text, state.RendererHosts);
                if (framesReplaced > 0)
                {
                    newText = withBorders;
                    state.FramesReplaced.Add(sourceRel);
                }
                foreach (var (message, line) in gaps)
                    state.AddGap(new XamarinMigrationGap("Xaml", $"{Path.GetFileNameWithoutExtension(file)}_L{line}", $"{sourceRel} (line {line})", message, message));
                foreach (var (message, line) in XamarinXamlRewriter.FindObsoleteApis(newText ?? text))
                    state.ObsoleteApis.Add((sourceRel, line, message));
                WriteResult(state, file, target, bytes, newText, bom);
                continue;
            }

            if (project.Kind == XamarinProjectKind.iOS && fileName.Equals("Info.plist", StringComparison.OrdinalIgnoreCase))
            {
                var (bytes, text, bom) = ReadText(file);
                var plist = RaiseIosMinimumVersion(text);
                var note = "MinimumOSVersion raised to the .NET for iOS minimum.";
                if (!plist.Contains("<key>UIApplicationSceneManifest</key>", StringComparison.Ordinal))
                {
                    plist = AddSceneManifest(plist);
                    state.NeedsSceneDelegate = true;
                    note += " UIKit scene manifest added (required by the iOS 27 SDK).";
                }
                WriteResult(state, file, target, bytes, plist == text ? null : plist, bom, note);
                continue;
            }

            if (project.Kind == XamarinProjectKind.iOS && fileName.Equals("Entitlements.plist", StringComparison.OrdinalIgnoreCase)
                && ReadProperty(project.ProjectFile, "CodesignEntitlements") is null)
            {
                state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Skipped, sourceRel, "",
                    "The Xamarin project never applied it (no CodesignEntitlements); MAUI would apply it to every build and require signing."));
                continue;
            }

            if (project.Kind == XamarinProjectKind.Android && fileName.Equals("AndroidManifest.xml", StringComparison.OrdinalIgnoreCase))
            {
                var (bytes, text, bom) = ReadText(file);
                var raised = RaiseAndroidMinSdk(text).Replace(SupportFileProvider, AndroidXFileProvider, StringComparison.Ordinal);
                WriteResult(state, file, target, bytes, raised == text ? null : raised, bom,
                    "minSdkVersion raised to the .NET for Android minimum; package moved to ApplicationId; support-library classes moved to AndroidX.");
                continue;
            }

            if (project.Kind == XamarinProjectKind.Android && ext == ".xml"
                && Regex.IsMatch(rel.Replace('\\', '/'), @"^Resources/values[^/]*/[^/]+$", RegexOptions.IgnoreCase))
            {
                var (bytes, text, bom) = ReadText(file);
                var themed = UseMaterialComponentsThemes(text);
                WriteResult(state, file, target, bytes, themed == text ? null : themed, bom,
                    "Theme.AppCompat app themes now derive from Theme.MaterialComponents, which MauiAppCompatActivity requires.");
                continue;
            }

            if (!isHead && ext is ".ttf" or ".otf")
                state.EmbeddedResources.Add(Path.GetRelativePath(project.Directory, file).Replace('\\', '/'));

            WriteBytes(target, File.ReadAllBytes(file));
            state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Copied, sourceRel, Rel(state.OutputRoot, target)));
        }

        string BuildPath(string outRelative) => Path.GetRelativePath(compileRoot, Path.Combine(outDir, outRelative)).Replace('\\', '/');

        foreach (var item in XamarinProjectItems.ReadLinkedItems(project.ProjectFile))
        {
            var target = Path.Combine(outDir, item.LinkPath);
            WriteBytes(target, File.ReadAllBytes(item.SourcePath));
            state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Copied, Rel(state.SourceRoot, item.SourcePath), Rel(state.OutputRoot, target),
                $"Linked into {project.Name} from outside its folder; copied to its link path."));
            var ext = Path.GetExtension(item.LinkPath).ToLowerInvariant();
            if (item.ItemType == "AndroidNativeLibrary")
                state.AndroidNativeLibraries.Add(BuildPath(item.LinkPath));
            else if (item.ItemType == "EmbeddedResource" || (!isHead && ext is ".ttf" or ".otf"))
                state.EmbeddedResources.Add(BuildPath(item.LinkPath));
            else if (GlobFolder(item.ItemType) is { } folder && !item.LinkPath.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
            {
                if (!state.ExplicitItems.TryGetValue(project.Kind, out var explicitItems))
                    state.ExplicitItems[project.Kind] = explicitItems = new();
                explicitItems.Add((item.ItemType, BuildPath(item.LinkPath), item.ItemType == "BundleResource" ? item.LinkPath : null));
            }
        }

        if (project.Kind == XamarinProjectKind.Android)
            state.AndroidNativeLibraries.AddRange(XamarinProjectItems.ReadAndroidNativeLibraries(project.ProjectFile).Select(BuildPath));
        if (project.Kind == XamarinProjectKind.iOS)
            state.IosNativeLibraries.AddRange(XamarinProjectItems.ReadIosNativeLibraries(project.ProjectFile)
                .Select(l => l with { Path = BuildPath(l.Path) }));

        if (!isHead)
        {
            foreach (var include in ReadEmbeddedResourceIncludes(project.ProjectFile))
            {
                if (!state.EmbeddedResources.Contains(include, StringComparer.OrdinalIgnoreCase))
                    state.EmbeddedResources.Add(include);
            }
        }

        return activityNamespace;
    }

    /// <summary>Head folder the .NET for Android / iOS SDKs glob for this item type; null when the type is globbed everywhere or not at all.</summary>
    private static string? GlobFolder(string itemType) => itemType switch
    {
        "AndroidAsset" => "Assets",
        "AndroidResource" or "BundleResource" => "Resources",
        "ImageAsset" => "Assets.xcassets",
        _ => null
    };

    private static void AddFileReferencesGap(MigrationState state, List<XamarinProjectInfo> migrated)
    {
        var references = migrated
            .SelectMany(p => XamarinProjectItems.ReadFileReferences(p.ProjectFile).Select(r => (Project: p, Reference: r)))
            .GroupBy(x => x.Reference.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        if (references.Count == 0)
            return;
        var lines = string.Join("\n", references.Select(g =>
            $"- `{g.Key}` (`{g.First().Reference.HintPath}`), referenced by {string.Join(", ", g.Select(x => $"`{x.Project.Name}`").Distinct())}"));
        state.AddGap(new XamarinMigrationGap("Reference", "FileReferences", string.Join(", ", references.SelectMany(g => g).Select(x => Rel(state.SourceRoot, x.Project.ProjectFile)).Distinct()),
            $"{references.Count} assembly reference(s) by file path (`<HintPath>`) were not carried over; code that uses them will not build.",
            "DLLs built for Xamarin do not load in MAUI. Add the library's MAUI NuGet package or source if one exists, or replace the code and XAML that use it.\n\n" + lines));
    }

    private static void AppendPlatformItems(StringBuilder sb, MigrationState state, XamarinProjectKind kind, string? platform)
    {
        var lines = new List<string>();
        if (kind == XamarinProjectKind.Android)
            lines.AddRange(state.AndroidNativeLibraries.Distinct(StringComparer.Ordinal).Select(l => $"    <AndroidNativeLibrary Include=\"{Escape(l.Replace('/', '\\'))}\" />"));
        if (kind == XamarinProjectKind.iOS)
        {
            foreach (var lib in state.IosNativeLibraries)
            {
                lines.Add($"    <NativeReference Include=\"{Escape(lib.Path.Replace('/', '\\'))}\">");
                lines.Add("      <Kind>Static</Kind>");
                if (lib.IsCxx)
                    lines.Add("      <IsCxx>True</IsCxx>");
                if (lib.ForceLoad)
                    lines.Add("      <ForceLoad>True</ForceLoad>");
                if (lib.Frameworks.Count > 0)
                    lines.Add($"      <Frameworks>{Escape(string.Join(' ', lib.Frameworks))}</Frameworks>");
                lines.Add("    </NativeReference>");
            }
        }
        foreach (var (itemType, path, logicalName) in state.ExplicitItems.GetValueOrDefault(kind) ?? [])
        {
            var logical = logicalName is null ? "" : $" LogicalName=\"{Escape(logicalName)}\"";
            lines.Add($"    <{itemType} Include=\"{Escape(path.Replace('/', '\\'))}\"{logical} />");
        }
        if (lines.Count == 0)
            return;
        sb.AppendLine();
        sb.AppendLine(platform is null
            ? "  <ItemGroup>"
            : $"  <ItemGroup Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == '{platform}'\">");
        foreach (var line in lines)
            sb.AppendLine(line);
        sb.AppendLine("  </ItemGroup>");
    }

    private static void WriteResult(MigrationState state, string file, string target, byte[] original, string? newText, bool bom, string? note = null)
    {
        var sourceRel = Rel(state.SourceRoot, file);
        if (newText is null)
        {
            WriteBytes(target, original);
            state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Copied, sourceRel, Rel(state.OutputRoot, target)));
            return;
        }

        WriteText(target, newText, bom);
        state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Converted, sourceRel, Rel(state.OutputRoot, target), note));
    }

    /// <summary>The project's own files with this extension, plus those of the shared projects (<c>.shproj</c>) it imports.</summary>
    private static IEnumerable<string> ProjectAndSharedFiles(XamarinProjectInfo project, string extension) =>
        XamarinProjectScanner.EnumerateFiles(project.Directory, "*" + extension)
            .Concat(XamarinProjectItems.ReadSharedProjectImports(project.ProjectFile)
                .SelectMany(XamarinProjectItems.ReadSharedProjectItems)
                .Select(i => i.SourcePath)
                .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static List<string> CollectRegistrations(
        XamarinProjectInfo project,
        string rootNamespace,
        IReadOnlyDictionary<string, string> declaredTypes,
        IReadOnlyDictionary<string, string> interfaces,
        HashSet<string> rendererHosts)
    {
        var registrations = new List<string>();
        foreach (var file in ProjectAndSharedFiles(project, ".cs"))
        {
            var report = XamarinCSharpRewriter.Rewrite(File.ReadAllText(file), new XamarinCSharpContext(project.Kind, rootNamespace, declaredTypes));
            foreach (var impl in report.DependencyImplementations)
            {
                registrations.Add(interfaces.TryGetValue(impl, out var iface)
                    ? $"Services.AddSingleton<global::{iface}, global::{impl}>()"
                    : $"Services.AddSingleton<global::{impl}>()");
            }
            foreach (var (view, renderer) in report.HandlerRegistrations)
                rendererHosts.Add(view.Split('.')[^1]);
            foreach (var (view, renderer) in report.HandlerRegistrations)
                registrations.Add($"ConfigureMauiHandlers(handlers => handlers.AddHandler(typeof({view}), typeof({renderer})))");
        }

        return registrations;
    }

    private static Dictionary<string, string> CollectFirstInterfaces(IEnumerable<string> sources, IReadOnlyDictionary<string, string> declaredTypes)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var text in sources)
        {
            var root = CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();
            foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var ns = cls.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
                var full = ns is null ? cls.Identifier.ValueText : $"{ns}.{cls.Identifier.ValueText}";
                foreach (var baseType in cls.BaseList?.Types ?? default)
                {
                    var name = baseType.Type is QualifiedNameSyntax q ? q.Right.Identifier.ValueText : baseType.Type.ToString();
                    if (name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]) && declaredTypes.TryGetValue(name, out var iface))
                    {
                        map[full] = iface;
                        break;
                    }
                }
            }
        }

        return map;
    }

    private static void WriteMauiProgram(
        MigrationState state,
        string sharedOut,
        string rootNamespace,
        IReadOnlyDictionary<string, string> declaredTypes,
        Dictionary<XamarinProjectKind, List<string>> registrations,
        List<(string Id, string Version, string Using, string BuilderCall)> successors)
    {
        var app = declaredTypes.TryGetValue("App", out var appFull) ? "global::" + appFull : "App";
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using Microsoft.Extensions.DependencyInjection;");
        sb.AppendLine("using Microsoft.Maui;");
        sb.AppendLine("using Microsoft.Maui.Controls.Hosting;");
        sb.AppendLine("using Microsoft.Maui.Hosting;");
        foreach (var successor in successors)
            sb.AppendLine($"using {successor.Using};");
        sb.AppendLine();
        sb.AppendLine($"namespace {rootNamespace}");
        sb.AppendLine("{");
        sb.AppendLine("    public static class MauiProgram");
        sb.AppendLine("    {");
        sb.AppendLine("        public static MauiApp CreateMauiApp(Action<MauiAppBuilder> configurePlatform = null)");
        sb.AppendLine("        {");
        sb.AppendLine("            var builder = MauiApp.CreateBuilder();");
        sb.AppendLine($"            builder.UseMauiApp<{app}>(){string.Concat(successors.Select(s => "." + s.BuilderCall))};");
        AppendRegistrations(sb, registrations.GetValueOrDefault(XamarinProjectKind.Shared), null);
        AppendRegistrations(sb, registrations.GetValueOrDefault(XamarinProjectKind.Android), "ANDROID");
        AppendRegistrations(sb, registrations.GetValueOrDefault(XamarinProjectKind.iOS), "IOS");
        sb.AppendLine("            configurePlatform?.Invoke(builder);");
        sb.AppendLine("            return builder.Build();");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        WriteAdded(state, Path.Combine(sharedOut, "MauiProgram.cs"), sb.ToString(), "MAUI startup; DependencyService registrations are also added to DI.");
    }

    private static void AppendRegistrations(StringBuilder sb, List<string>? registrations, string? symbol)
    {
        if (registrations is not { Count: > 0 })
            return;
        if (symbol is not null)
            sb.AppendLine($"#if {symbol}");
        foreach (var r in registrations)
            sb.AppendLine($"            builder.{r};");
        if (symbol is not null)
            sb.AppendLine("#endif");
    }

    private static void WriteAndroidMainApplication(MigrationState state, string androidOut, string ns, string createCall)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using Android.App;");
        sb.AppendLine("using Android.Runtime;");
        if (createCall.Contains(".Services.", StringComparison.Ordinal))
            sb.AppendLine("using Microsoft.Extensions.DependencyInjection;");
        sb.AppendLine("using Microsoft.Maui;");
        sb.AppendLine("using Microsoft.Maui.Hosting;");
        sb.AppendLine();
        sb.AppendLine($"namespace {ns}");
        sb.AppendLine("{");
        sb.AppendLine("    [Application]");
        sb.AppendLine("    public class MainApplication : MauiApplication");
        sb.AppendLine("    {");
        sb.AppendLine("        public MainApplication(IntPtr handle, JniHandleOwnership ownership)");
        sb.AppendLine("            : base(handle, ownership)");
        sb.AppendLine("        {");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine($"        protected override MauiApp CreateMauiApp() => {createCall};");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        WriteAdded(state, Path.Combine(androidOut, "MainApplication.cs"), sb.ToString(), "MAUI Android application entry point.");
    }

    private static void WriteIosSceneDelegate(MigrationState state, string iosOut, string ns)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using Foundation;");
        sb.AppendLine("using Microsoft.Maui;");
        sb.AppendLine();
        sb.AppendLine($"namespace {ns}");
        sb.AppendLine("{");
        sb.AppendLine("    [Register(\"SceneDelegate\")]");
        sb.AppendLine("    public class SceneDelegate : MauiUISceneDelegate");
        sb.AppendLine("    {");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        WriteAdded(state, Path.Combine(iosOut, "SceneDelegate.cs"), sb.ToString(), "UIKit scene delegate named by the Info.plist scene manifest.");
    }

    private static string AddSceneManifest(string plist)
    {
        const string manifest = """
	<key>UIApplicationSceneManifest</key>
	<dict>
		<key>UIApplicationSupportsMultipleScenes</key>
		<false/>
		<key>UISceneConfigurations</key>
		<dict>
			<key>UIWindowSceneSessionRoleApplication</key>
			<array>
				<dict>
					<key>UISceneConfigurationName</key>
					<string>__MAUI_DEFAULT_SCENE_CONFIGURATION__</string>
					<key>UISceneDelegateClassName</key>
					<string>SceneDelegate</string>
				</dict>
			</array>
		</dict>
	</dict>

""";
        var end = plist.LastIndexOf("</dict>", StringComparison.Ordinal);
        if (end < 0)
            return plist;
        var lineStart = plist.LastIndexOf('\n', end) + 1;
        return plist[..lineStart] + manifest.Replace("\r\n", "\n") + plist[lineStart..];
    }

    private sealed record PackagePlan(List<XamarinPackageReference> Shared, List<XamarinPackageReference> Android, List<XamarinPackageReference> Ios);

    private static PackagePlan PlanPackages(MigrationState state, List<XamarinProjectInfo> migrated)
    {
        var plan = new PackagePlan(new(), new(), new());
        var unknown = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var replaced = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var orphanedDependencies = migrated
            .SelectMany(p => p.Packages)
            .SelectMany(p => DependenciesOfReplacedPackages.GetValueOrDefault(p.Id) ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sharedIds = migrated.Where(p => p.Kind == XamarinProjectKind.Shared)
            .SelectMany(p => p.Packages).Select(p => p.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var project in migrated)
        {
            var bucket = project.Kind switch
            {
                XamarinProjectKind.Android => plan.Android,
                XamarinProjectKind.iOS => plan.Ios,
                _ => plan.Shared
            };
            foreach (var package in project.Packages)
            {
                if (RemovedPackagePrefixes.Any(p => package.Id.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    || orphanedDependencies.Contains(package.Id) || IsInBoxPackage(package.Id) || RetiredTestPackages.Contains(package.Id)
                    || (project.Kind != XamarinProjectKind.Shared && sharedIds.Contains(package.Id)))
                    continue;
                if (DirectSuccessors.TryGetValue(package.Id, out var successor))
                {
                    if (!plan.Shared.Any(b => b.Id.Equals(successor.Id, StringComparison.OrdinalIgnoreCase)))
                        plan.Shared.Add(new XamarinPackageReference(successor.Id, successor.Version));
                    continue;
                }
                if (PackagesNeedingReplacement.ContainsKey(package.Id))
                {
                    if (!replaced.TryGetValue(package.Id, out var sources))
                        replaced[package.Id] = sources = new();
                    sources.Add(Rel(state.SourceRoot, project.ProjectFile));
                    continue;
                }
                if (bucket.Any(b => b.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase)))
                    continue;
                bucket.Add(package);
                if (!KnownCompatiblePackages.Contains(package.Id) && !package.Id.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                    && !package.Id.StartsWith("Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase))
                    unknown.Add(package.Id);
            }
        }

        foreach (var (id, sources) in replaced)
        {
            state.AddGap(new XamarinMigrationGap("Package", id, string.Join(", ", sources),
                $"`{id}` has no MAUI build; it was not carried over.",
                $"Add `{PackagesNeedingReplacement[id]}` and update the code that used `{id}`."));
        }

        if (unknown.Count > 0)
        {
            state.AddGap(new XamarinMigrationGap("Package", "VerifyPackages", "project files",
                "These packages were kept as-is: " + string.Join(", ", unknown.Select(u => $"`{u}`")) + ".",
                "Check that each one supports .NET 11 / MAUI (update the version if needed), or replace it."));
        }

        return plan;
    }

    private static void WriteProjects(
        MigrationState state,
        XamarinProjectInfo shared,
        XamarinProjectInfo? android,
        XamarinProjectInfo? ios,
        string sharedOut,
        string? androidOut,
        string? iosOut,
        string rootNamespace,
        PackagePlan packages,
        bool single,
        List<XamarinProjectInfo> libraries)
    {
        var manifest = android is null ? null : FindFile(android.Directory, "AndroidManifest.xml");
        var plist = ios is null ? null : FindFile(ios.Directory, "Info.plist");
        var appId = ReadAndroidPackage(manifest) ?? ReadPlistValue(plist, "CFBundleIdentifier") ?? $"com.companyname.{shared.Name.ToLowerInvariant()}";
        var displayVersion = ReadManifestAttribute(manifest, "versionName") ?? ReadPlistValue(plist, "CFBundleShortVersionString") ?? "1.0";
        var versionCode = ReadManifestAttribute(manifest, "versionCode") ?? ReadPlistValue(plist, "CFBundleVersion") ?? "1";
        var title = ReadManifestApplicationLabel(manifest) ?? ReadPlistValue(plist, "CFBundleDisplayName") ?? shared.Name;
        var androidMin = MaxVersion(ReadUsesSdkMin(manifest), AndroidMinVersion);

        var tfms = new List<string>();
        if (android is not null)
            tfms.Add($"{TargetFrameworkVersion}-android");
        if (ios is not null)
            tfms.Add($"{TargetFrameworkVersion}-ios");
        if (tfms.Count == 0)
            tfms.Add($"{TargetFrameworkVersion}-android");

        if (single)
        {
            var sb = ProjectHeader();
            sb.AppendLine($"    <TargetFrameworks>{string.Join(';', tfms)}</TargetFrameworks>");
            sb.AppendLine("    <OutputType>Exe</OutputType>");
            sb.AppendLine($"    <RootNamespace>{rootNamespace}</RootNamespace>");
            sb.AppendLine($"    <AssemblyName>{shared.Name}</AssemblyName>");
            sb.AppendLine("    <UseMaui>true</UseMaui>");
            sb.AppendLine("    <SingleProject>true</SingleProject>");
            sb.AppendLine("    <ImplicitUsings>disable</ImplicitUsings>");
            AppendAppIdentity(sb, title, appId, displayVersion, versionCode);
            sb.AppendLine($"    <SupportedOSPlatformVersion Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'android'\">{androidMin}</SupportedOSPlatformVersion>");
            sb.AppendLine($"    <SupportedOSPlatformVersion Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'ios'\">{IosMinVersion}</SupportedOSPlatformVersion>");
            sb.AppendLine("  </PropertyGroup>");
            AppendPackages(sb, packages.Shared, null);
            AppendPackages(sb, packages.Android, "android");
            AppendPackages(sb, packages.Ios, "ios");
            AppendPlatformItems(sb, state, XamarinProjectKind.Shared, null);
            AppendPlatformItems(sb, state, XamarinProjectKind.Android, "android");
            AppendPlatformItems(sb, state, XamarinProjectKind.iOS, "ios");
            AppendEmbeddedResources(sb, state.EmbeddedResources);
            AppendProjectReferences(sb, new[] { shared, android, ios }.OfType<XamarinProjectInfo>()
                .SelectMany(p => LibraryReferences(p, libraries)).Distinct());
            AppendExcluded(sb, state.ExcludedByProjectDir.GetValueOrDefault(sharedOut));
            sb.AppendLine("</Project>");
            WriteAdded(state, Path.Combine(sharedOut, shared.Name + ".csproj"), sb.ToString(), "MAUI single project.");
            return;
        }

        var lib = ProjectHeader();
        lib.AppendLine($"    <TargetFrameworks>{string.Join(';', tfms)}</TargetFrameworks>");
        lib.AppendLine($"    <RootNamespace>{rootNamespace}</RootNamespace>");
        lib.AppendLine($"    <AssemblyName>{shared.Name}</AssemblyName>");
        lib.AppendLine("    <UseMaui>true</UseMaui>");
        lib.AppendLine("    <ImplicitUsings>disable</ImplicitUsings>");
        lib.AppendLine($"    <SupportedOSPlatformVersion Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'android'\">{androidMin}</SupportedOSPlatformVersion>");
        lib.AppendLine($"    <SupportedOSPlatformVersion Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'ios'\">{IosMinVersion}</SupportedOSPlatformVersion>");
        lib.AppendLine("  </PropertyGroup>");
        AppendPackages(lib, packages.Shared, null);
        AppendPlatformItems(lib, state, XamarinProjectKind.Shared, null);
        AppendEmbeddedResources(lib, state.EmbeddedResources);
        AppendProjectReferences(lib, LibraryReferences(shared, libraries));
        AppendExcluded(lib, state.ExcludedByProjectDir.GetValueOrDefault(sharedOut));
        lib.AppendLine("</Project>");
        WriteAdded(state, Path.Combine(sharedOut, shared.Name + ".csproj"), lib.ToString(), "Shared MAUI class library.");

        if (android is not null && androidOut is not null)
        {
            var sb = ProjectHeader();
            sb.AppendLine($"    <TargetFramework>{TargetFrameworkVersion}-android</TargetFramework>");
            sb.AppendLine("    <OutputType>Exe</OutputType>");
            sb.AppendLine($"    <RootNamespace>{ReadProperty(android.ProjectFile, "RootNamespace") ?? android.Name}</RootNamespace>");
            sb.AppendLine($"    <AssemblyName>{ReadProperty(android.ProjectFile, "AssemblyName") ?? android.Name}</AssemblyName>");
            sb.AppendLine("    <UseMaui>true</UseMaui>");
            sb.AppendLine("    <ImplicitUsings>disable</ImplicitUsings>");
            AppendAppIdentity(sb, title, appId, displayVersion, versionCode);
            if (manifest is not null)
                sb.AppendLine($"    <AndroidManifest>{Path.GetRelativePath(android.Directory, manifest).Replace('/', '\\')}</AndroidManifest>");
            sb.AppendLine($"    <SupportedOSPlatformVersion>{androidMin}</SupportedOSPlatformVersion>");
            sb.AppendLine("  </PropertyGroup>");
            AppendPackages(sb, packages.Android, null);
            AppendPlatformItems(sb, state, XamarinProjectKind.Android, null);
            AppendProjectReferences(sb, LibraryReferences(android, libraries).Prepend(shared.Name));
            AppendExcluded(sb, state.ExcludedByProjectDir.GetValueOrDefault(androidOut));
            sb.AppendLine("</Project>");
            WriteAdded(state, Path.Combine(androidOut, android.Name + ".csproj"), sb.ToString(), "MAUI Android head.");
        }

        if (ios is not null && iosOut is not null)
        {
            var sb = ProjectHeader();
            sb.AppendLine($"    <TargetFramework>{TargetFrameworkVersion}-ios</TargetFramework>");
            sb.AppendLine("    <OutputType>Exe</OutputType>");
            sb.AppendLine($"    <RootNamespace>{ReadProperty(ios.ProjectFile, "RootNamespace") ?? ios.Name}</RootNamespace>");
            sb.AppendLine($"    <AssemblyName>{ReadProperty(ios.ProjectFile, "AssemblyName") ?? ios.Name}</AssemblyName>");
            sb.AppendLine("    <UseMaui>true</UseMaui>");
            sb.AppendLine("    <ImplicitUsings>disable</ImplicitUsings>");
            AppendAppIdentity(sb, title, appId, displayVersion, versionCode);
            sb.AppendLine($"    <SupportedOSPlatformVersion>{IosMinVersion}</SupportedOSPlatformVersion>");
            sb.AppendLine("  </PropertyGroup>");
            AppendPackages(sb, packages.Ios, null);
            AppendPlatformItems(sb, state, XamarinProjectKind.iOS, null);
            AppendProjectReferences(sb, LibraryReferences(ios, libraries).Prepend(shared.Name));
            AppendExcluded(sb, state.ExcludedByProjectDir.GetValueOrDefault(iosOut));
            sb.AppendLine("</Project>");
            WriteAdded(state, Path.Combine(iosOut, ios.Name + ".csproj"), sb.ToString(), "MAUI iOS head.");
        }
    }

    private static void AppendProjectReferences(StringBuilder sb, IEnumerable<string> names)
    {
        var list = names.ToList();
        if (list.Count == 0)
            return;
        sb.AppendLine();
        sb.AppendLine("  <ItemGroup>");
        foreach (var name in list)
            sb.AppendLine($"    <ProjectReference Include=\"..\\{Escape(name)}\\{Escape(name)}.csproj\" />");
        sb.AppendLine("  </ItemGroup>");
    }

    private static StringBuilder ProjectHeader()
    {
        var sb = new StringBuilder();
        sb.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
        sb.AppendLine();
        sb.AppendLine("  <PropertyGroup>");
        return sb;
    }

    private static void AppendAppIdentity(StringBuilder sb, string title, string appId, string displayVersion, string versionCode)
    {
        sb.AppendLine($"    <ApplicationTitle>{Escape(title)}</ApplicationTitle>");
        sb.AppendLine($"    <ApplicationId>{Escape(appId)}</ApplicationId>");
        sb.AppendLine($"    <ApplicationDisplayVersion>{Escape(displayVersion)}</ApplicationDisplayVersion>");
        sb.AppendLine($"    <ApplicationVersion>{Escape(versionCode)}</ApplicationVersion>");
    }

    private static void AppendPackages(StringBuilder sb, List<XamarinPackageReference> packages, string? platform)
    {
        var includeMaui = platform is null;
        if (!includeMaui && packages.Count == 0)
            return;
        sb.AppendLine();
        sb.AppendLine(platform is null
            ? "  <ItemGroup>"
            : $"  <ItemGroup Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == '{platform}'\">");
        if (includeMaui)
            sb.AppendLine("    <PackageReference Include=\"Microsoft.Maui.Controls\" Version=\"$(MauiVersion)\" />");
        foreach (var p in packages)
        {
            sb.AppendLine(p.Version is null
                ? $"    <PackageReference Include=\"{Escape(p.Id)}\" />"
                : $"    <PackageReference Include=\"{Escape(p.Id)}\" Version=\"{Escape(p.Version)}\" />");
        }
        sb.AppendLine("  </ItemGroup>");
    }

    private static void AppendEmbeddedResources(StringBuilder sb, List<string> resources)
    {
        if (resources.Count == 0)
            return;
        sb.AppendLine();
        sb.AppendLine("  <ItemGroup>");
        foreach (var r in resources.OrderBy(r => r, StringComparer.Ordinal))
            sb.AppendLine($"    <EmbeddedResource Include=\"{Escape(r.Replace('/', '\\'))}\" />");
        sb.AppendLine("  </ItemGroup>");
    }

    private static void AppendExcluded(StringBuilder sb, List<string>? excluded)
    {
        if (excluded is not { Count: > 0 })
            return;
        sb.AppendLine();
        sb.AppendLine("  <!-- Xamarin custom renderers / effects: port to MAUI handlers (see MigrationGaps/), then remove these lines. -->");
        sb.AppendLine("  <ItemGroup>");
        foreach (var e in excluded.OrderBy(e => e, StringComparer.Ordinal))
        {
            var path = Escape(e.Replace('/', '\\'));
            sb.AppendLine($"    <Compile Remove=\"{path}\" />");
            sb.AppendLine($"    <None Include=\"{path}\" />");
        }
        sb.AppendLine("  </ItemGroup>");
    }

    private static void WriteSolution(
        MigrationState state, string sharedOut, string? androidOut, string? iosOut, string appName,
        XamarinProjectInfo? android, XamarinProjectInfo? ios, bool single, List<XamarinProjectInfo> libraries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<Solution>");
        sb.AppendLine($"  <Project Path=\"{appName}/{appName}.csproj\" />");
        foreach (var library in libraries)
            sb.AppendLine($"  <Project Path=\"{library.Name}/{library.Name}.csproj\" />");
        if (!single)
        {
            if (android is not null && androidOut is not null)
                sb.AppendLine($"  <Project Path=\"{android.Name}/{android.Name}.csproj\" />");
            if (ios is not null && iosOut is not null)
                sb.AppendLine($"  <Project Path=\"{ios.Name}/{ios.Name}.csproj\" />");
        }
        sb.AppendLine("</Solution>");
        WriteAdded(state, state.Result.SolutionPath, sb.ToString(), "Solution (.slnx).");
    }

    private static void WriteGaps(MigrationState state)
    {
        if (state.ObsoleteApis.Count > 0)
        {
            var lines = string.Join("\n", state.ObsoleteApis
                .OrderBy(o => o.File, StringComparer.Ordinal).ThenBy(o => o.Line)
                .Select(o => $"- `{o.File}` line {o.Line}: {o.Message}"));
            state.AddGap(new XamarinMigrationGap("Modernize", "ObsoleteApis", "C# files",
                $"{state.ObsoleteApis.Count} use(s) of Xamarin APIs that still compile in MAUI but are obsolete. They were left unchanged on purpose.",
                "Optional, after the app runs: move to the MAUI replacements.\n\n" + lines));
        }

        if (state.CompatibilityRenderers.Count > 0)
        {
            var lines = string.Join("\n", state.CompatibilityRenderers.Select(f => $"- `{f}`"));
            state.AddGap(new XamarinMigrationGap("Modernize", "CompatibilityRenderers", "C# files",
                "These custom renderers derive from a renderer base class MAUI still ships, so they were kept as compatibility renderers (`[assembly: ExportRenderer]` became a `ConfigureMauiHandlers` registration). They build and run, but renderers are legacy.",
                "On Android, MAUI's `Frame` consumes touches, so a renderer that listens to `Touch` gets no events when its view contains a `<Frame>`. "
                + (state.FramesReplaced.Count > 0
                    ? "Frames inside these views were replaced with `Border` (Xamarin padding / corner defaults kept; shadows dropped) in: " + string.Join(", ", state.FramesReplaced.Select(f => $"`{f}`")) + ". Check they still look right.\n\n"
                    : "Replace such a `Frame` with a `Border` (`StrokeShape=\"RoundRectangle <CornerRadius>\"`, `StrokeThickness=\"0\"`).\n\n")
                + "Optional: port each one to a MAUI handler (or a `Mapper.AppendToMapping` customization).\n\n" + lines));
        }

        if (state.DependencyServiceFiles.Count > 0)
        {
            var lines = string.Join("\n", state.DependencyServiceFiles.Distinct().Select(f => $"- `{f}`"));
            state.AddGap(new XamarinMigrationGap("Modernize", "DependencyService", "C# files",
                "`DependencyService.Get<T>()` still works in MAUI (the `[assembly: Dependency]` attributes were kept). The same types are also registered in MAUI dependency injection.",
                "Optional: switch these call sites to constructor injection.\n\n" + lines));
        }

        Directory.CreateDirectory(state.Result.GapsDirectory);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var gap in state.Result.Gaps)
        {
            var baseName = Sanitize($"{gap.Category}_{gap.Subject}");
            var name = baseName;
            for (var i = 2; !used.Add(name); i++)
                name = $"{baseName}_{i}";
            var path = Path.Combine(state.Result.GapsDirectory, name + ".md");
            var md = new StringBuilder();
            md.AppendLine($"# Migration gap — {gap.Subject}");
            md.AppendLine();
            md.AppendLine($"- **Category:** `{gap.Category}`");
            md.AppendLine($"- **Source:** `{gap.Source}`");
            md.AppendLine($"- **Message:** {gap.Message}");
            md.AppendLine("- **Status:** Open");
            md.AppendLine();
            md.AppendLine("## What to do");
            md.AppendLine();
            md.AppendLine(gap.WhatToDo);
            md.AppendLine();
            md.AppendLine("## Agent prompt");
            md.AppendLine();
            md.AppendLine("```text");
            md.AppendLine($"In the migrated .NET MAUI app ({state.Result.AppName}.Maui), fix this migration gap with the smallest change, keeping the existing MVVM structure and names.");
            md.AppendLine($"Source: {gap.Source}");
            md.AppendLine($"Problem: {gap.Message}");
            md.AppendLine("Then set this gap file's Status to Resolved.");
            md.AppendLine("```");
            File.WriteAllText(path, md.ToString());
            state.Result.GapFiles.Add(path);
            state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Added, null, Rel(state.OutputRoot, path), "Migration gap."));
        }
    }

    private static void WriteReport(MigrationState state)
    {
        var r = state.Result;
        var sb = new StringBuilder();
        sb.AppendLine($"# Xamarin.Forms → .NET MAUI migration — {r.AppName}");
        sb.AppendLine();
        sb.AppendLine($"- **Layout:** {(r.Layout == XamarinProjectLayout.SingleProject ? "single project" : "multi-project (shared library + platform heads)")}");
        sb.AppendLine($"- **Solution:** `{Rel(r.OutputDirectory, r.SolutionPath)}`");
        foreach (var action in Enum.GetValues<MigrationFileAction>())
            sb.AppendLine($"- **{action}:** {r.Files.Count(f => f.Action == action)} file(s)");
        sb.AppendLine($"- **Gaps:** {r.Gaps.Count} (see `MigrationGaps/`)");
        sb.AppendLine();
        sb.AppendLine("The output is an ordinary MAUI app: reflection-based code (XAML bindings, `DependencyService`, MVVM libraries) is kept as in Xamarin.");
        sb.AppendLine();
        sb.AppendLine("## Files");
        sb.AppendLine();
        sb.AppendLine("| Action | Xamarin source | MAUI output | Note |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var f in r.Files)
            sb.AppendLine($"| {f.Action} | {f.SourcePath ?? ""} | {f.OutputPath} | {f.Note ?? ""} |");
        var path = Path.Combine(r.OutputDirectory, ReportFileName);
        File.WriteAllText(path, sb.ToString());
        r.ReportPath = path;
    }

    private static void WriteAdded(MigrationState state, string path, string content, string note)
    {
        WriteText(path, content, bom: false);
        state.Result.Files.Add(new MigrationFileEntry(MigrationFileAction.Added, null, Rel(state.OutputRoot, path), note));
    }

    private static void PrepareOutputFolder(string appRoot)
    {
        if (!Directory.Exists(appRoot))
        {
            Directory.CreateDirectory(appRoot);
            return;
        }
        if (!File.Exists(Path.Combine(appRoot, ReportFileName)))
            throw new InvalidOperationException($"{appRoot} already exists and was not created by the Xamarin migrator. Choose another output folder.");
        Directory.Delete(appRoot, recursive: true);
        Directory.CreateDirectory(appRoot);
    }

    private static string StripGeneratedAssemblyAttributes(string text)
    {
        var lines = text.Split('\n');
        var kept = lines.Where(line =>
        {
            var t = line.Trim();
            return !(t.StartsWith("[assembly:", StringComparison.Ordinal)
                     && AssemblyInfoGeneratedAttributes.Any(a => Regex.IsMatch(t, $@"^\[assembly:\s*{a}(Attribute)?\s*\(")));
        });
        return string.Join('\n', kept);
    }

    private static string RaiseIosMinimumVersion(string plist) =>
        Regex.Replace(plist, @"(<key>MinimumOSVersion</key>\s*<string>)([0-9.]+)(</string>)", m =>
            CompareVersions(m.Groups[2].Value, IosMinVersion) < 0 ? m.Groups[1].Value + IosMinVersion + m.Groups[3].Value : m.Value);

    private const string SupportFileProvider = "android.support.v4.content.FileProvider";
    private const string AndroidXFileProvider = "androidx.core.content.FileProvider";

    /// <summary>
    /// <c>Theme.AppCompat[.Light|.DayNight][.NoActionBar|.DarkActionBar]</c> parents become the same Theme.MaterialComponents
    /// variant; MAUI's activity inflates Material widgets and crashes under a plain AppCompat theme. Dialog themes are left alone.
    /// </summary>
    internal static string UseMaterialComponentsThemes(string xml) =>
        Regex.Replace(xml, @"(?<=\bparent=""(?:@style/)?)Theme\.AppCompat(?=(?:\.Light|\.DayNight)?(?:\.NoActionBar|\.DarkActionBar)?"")",
            "Theme.MaterialComponents");

    private static string RaiseAndroidMinSdk(string manifest)
    {
        var raised = Regex.Replace(manifest, @"(android:minSdkVersion="")([0-9]+)("")", m =>
            CompareVersions(m.Groups[2].Value, AndroidMinVersion) < 0 ? m.Groups[1].Value + AndroidMinVersion.Split('.')[0] + m.Groups[3].Value : m.Value);
        // Without targetSdkVersion, .NET for Android targets the TFM's API level (as MAUI templates do).
        var untargeted = Regex.Replace(raised, @"\s+android:targetSdkVersion=""[0-9]+""", "");
        // The project's ApplicationId (taken from this attribute) is the only package name; a manifest value would override it.
        return Regex.Replace(untargeted, @"(<manifest\b[^>]*?)\s+package=""[^""]*""", "$1");
    }

    private static (byte[] Bytes, string Text, bool Bom) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        return (bytes, text, bom);
    }

    private static void WriteText(string path, string text, bool bom)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(bom));
    }

    private static void WriteBytes(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static string? ReadProperty(string csproj, string name)
    {
        try
        {
            return XDocument.Load(csproj).Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() is { Length: > 0 } v ? v : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    private static IEnumerable<string> ReadEmbeddedResourceIncludes(string csproj)
    {
        try
        {
            return XDocument.Load(csproj).Descendants()
                .Where(e => e.Name.LocalName == "EmbeddedResource")
                .Select(e => (string?)e.Attribute("Include"))
                .Where(i => !string.IsNullOrWhiteSpace(i) && !i!.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) && !i.Contains('*'))
                .Select(i => i!.Replace('\\', '/'))
                .Where(i => File.Exists(Path.Combine(Path.GetDirectoryName(csproj)!, i)))
                .ToList();
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    private static string? FindFile(string dir, string name) =>
        XamarinProjectScanner.EnumerateFiles(dir, name).FirstOrDefault();

    private static XElement? LoadXml(string? path)
    {
        if (path is null)
            return null;
        try
        {
            return XDocument.Load(path).Root;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    private static readonly XNamespace AndroidNs = "http://schemas.android.com/apk/res/android";

    private static string? ReadAndroidPackage(string? manifest) => (string?)LoadXml(manifest)?.Attribute("package");

    private static string? ReadManifestAttribute(string? manifest, string name) => (string?)LoadXml(manifest)?.Attribute(AndroidNs + name);

    private static string? ReadManifestApplicationLabel(string? manifest)
    {
        var label = (string?)LoadXml(manifest)?.Element("application")?.Attribute(AndroidNs + "label");
        return label is null || label.StartsWith('@') ? null : label;
    }

    private static string? ReadUsesSdkMin(string? manifest) =>
        (string?)LoadXml(manifest)?.Element("uses-sdk")?.Attribute(AndroidNs + "minSdkVersion");

    private static string? ReadPlistValue(string? plist, string key)
    {
        var dict = LoadXml(plist)?.Element("dict");
        if (dict is null)
            return null;
        var elements = dict.Elements().ToList();
        for (var i = 0; i < elements.Count - 1; i++)
        {
            if (elements[i].Name == "key" && elements[i].Value == key && elements[i + 1].Name == "string")
                return elements[i + 1].Value is { Length: > 0 } v && !v.StartsWith('$') ? v : null;
        }
        return null;
    }

    private static string MaxVersion(string? a, string b)
    {
        if (a is null)
            return b;
        var normalized = a.Contains('.') ? a : a + ".0";
        return CompareVersions(normalized, b) > 0 ? normalized : b;
    }

    private static int CompareVersions(string a, string b) =>
        Version.TryParse(a.Contains('.') ? a : a + ".0", out var va) && Version.TryParse(b, out var vb) ? va.CompareTo(vb) : 0;

    private static string Sanitize(string name)
    {
        var chars = name.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_').ToArray();
        return new string(chars);
    }

    private static string Escape(string value) => System.Security.SecurityElement.Escape(value) ?? value;

    private static bool IsSameOrInside(string path, string root)
    {
        var p = path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var r = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return p.StartsWith(r, StringComparison.OrdinalIgnoreCase);
    }

    private static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
