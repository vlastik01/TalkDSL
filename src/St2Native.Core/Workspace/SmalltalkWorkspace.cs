using System.Security.Cryptography;
using System.Text;
using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using St2Native.Core.Primitives;
using St2Native.Core.Project;
// NativeEmissionMode lives in Emitters.

namespace St2Native.Core.Workspace;

public class SmalltalkWorkspace
{
    public string ProjectRoot { get; }
    public List<ClassNode> Classes { get; } = new();
    public List<MethodNode> AllMethods { get; } = new();
    public List<TalkDSLProjectDefinition> DiscoveredProjects { get; } = new();
    public TalkDSLProjectDefinition? ActiveProject { get; set; }
    public ResolvedProjectSpec? LastResolvedSpec { get; private set; }
    public SelectorMapper Mapper { get; }
    public SmalltalkInterpreter Interpreter { get; }
    public CanonicalPrimitiveCatalog PrimitiveCatalog => CanonicalPrimitiveCatalog.FromInteropConfig(Mapper.Config);
    public NativeEmissionMode EmissionMode { get; set; } = NativeEmissionMode.Existing;

    /// <summary>
    /// When <see cref="EmissionMode"/> is <see cref="NativeEmissionMode.Standalone"/>
    /// or <see cref="NativeEmissionMode.NativeUi"/>,
    /// which handoff shape to emit (MVU, ViewModel, or UDF reducer).
    /// </summary>
    public StandaloneArchitecture StandaloneArchitecture { get; set; } = StandaloneArchitecture.Mvu;

    public IReadOnlyList<PrimitiveValidationDiagnostic> ValidatePrimitives()
        => PrimitiveContractValidator.ValidateMethods(AllMethods, PrimitiveCatalog);
    private string _loadedSourceStamp = "";

    /// <summary>A method was written and the interpreter reloaded. Live windows redraw from this.</summary>
    public event Action? MethodsSaved;

    public SmalltalkWorkspace(string projectRoot)
    {
        ProjectRoot = projectRoot;
        Mapper = SelectorMapper.LoadFromDirectory(projectRoot);
        Interpreter = new SmalltalkInterpreter(projectRoot, Classes, AllMethods);
        Reload();
    }

    public void Reload()
    {
        Classes.Clear();
        AllMethods.Clear();
        var parser = new SmalltalkParser();

        var stFiles = EnumerateSourceFiles(ProjectRoot);

        foreach (var file in stFiles)
        {
            var (cls, methods) = parser.ParseFile(file);
            Classes.AddRange(cls);
            AllMethods.AddRange(methods);
        }

        foreach (var cls in Classes)
        {
            cls.Methods = AllMethods.Where(m => m.ClassName == cls.Name).ToList();
        }

        Interpreter.ReloadDefinitions(Classes, AllMethods);
        WidgetPropertyMethods.Register(AllMethods);

        var prevActiveName = ActiveProject?.ProjectClassName;
        DiscoveredProjects.Clear();
        using (Interpreter.Debugger.Suspend())
        {
            DiscoveredProjects.AddRange(ProjectExtractor.DiscoverProjects(Classes, AllMethods, Interpreter));
        }

        if (!string.IsNullOrEmpty(prevActiveName))
            ActiveProject = DiscoveredProjects.FirstOrDefault(p => p.ProjectClassName == prevActiveName);
        ActiveProject ??= DiscoveredProjects.FirstOrDefault();

        RefreshResolvedProject();
        _loadedSourceStamp = ComputeSourceStamp(ProjectRoot);
    }

    /// <summary>
    /// Reload when a <c>.st</c> file changed outside <see cref="SaveMethodSource"/>.
    /// Returns false when the sources already match the in-memory image, so a browser save
    /// that just called <see cref="Reload"/> does not reload again.
    /// </summary>
    public bool TryReloadIfSourcesChanged()
    {
        var stamp = ComputeSourceStamp(ProjectRoot);
        if (stamp == _loadedSourceStamp)
            return false;
        Reload();
        return true;
    }

    internal static IEnumerable<string> EnumerateSourceFiles(string projectRoot)
    {
        if (!Directory.Exists(projectRoot))
            yield break;

        foreach (var file in Directory.GetFiles(projectRoot, "*.st", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            if (!IsEditedSource(file))
                continue;
            yield return file;
        }
    }

    internal static bool IsEditedSource(string path)
    {
        if (!path.EndsWith(".st", StringComparison.OrdinalIgnoreCase))
            return false;
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var part in parts)
        {
            if (part.Equals("Generated", StringComparison.OrdinalIgnoreCase)
                || part.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || part.Equals("obj", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static string ComputeSourceStamp(string projectRoot)
    {
        var sb = new StringBuilder();
        foreach (var file in EnumerateSourceFiles(projectRoot))
        {
            sb.Append(file);
            sb.Append('|');
            try
            {
                sb.Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
            }
            catch (IOException)
            {
                sb.Append("unreadable");
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public ResolvedProjectSpec? RefreshResolvedProject()
    {
        if (ActiveProject is null)
        {
            LastResolvedSpec = null;
            return null;
        }

        LastResolvedSpec = ProjectExtractor.Extract(
            ActiveProject,
            Classes,
            AllMethods,
            Mapper,
            ProjectRoot);
        return LastResolvedSpec;
    }

    public void SaveMethodSource(MethodNode method, string newMethodSource)
        => SaveMethodSource(method, newMethodSource, rebuildTargets: true);

    public void SaveMethodSource(MethodNode method, string newMethodSource, bool rebuildTargets)
    {
        if (string.IsNullOrEmpty(method.FilePath) || !File.Exists(method.FilePath))
            return;
        if (!LooksLikeCompleteMethod(newMethodSource))
            throw new InvalidOperationException(
                $"Refusing to save {method.ClassName}>>{method.Selector}: " +
                "edited text is not a complete method (would corrupt the .st file).");

        method = CurrentNodeFor(method);
        var fullFileText = File.ReadAllText(method.FilePath);
        var updatedFileText = fullFileText[..method.StartOffset]
                            + newMethodSource
                            + fullFileText[method.EndOffset..];

        File.WriteAllText(method.FilePath, updatedFileText);
        Reload();
        if (rebuildTargets)
            RebuildAllTargets();
        MethodsSaved?.Invoke();
    }

    /// <summary>
    /// Write several methods, then reload once. Later offsets in a file are applied first
    /// so earlier spans stay valid.
    /// </summary>
    public void SaveMethodSources(IReadOnlyList<(MethodNode Method, string Source)> updates, bool rebuildTargets = true)
    {
        updates = updates.Select(u => (CurrentNodeFor(u.Method), u.Source)).ToList();
        foreach (var group in updates.GroupBy(u => u.Method.FilePath))
        {
            if (string.IsNullOrEmpty(group.Key) || !File.Exists(group.Key))
                continue;
            var text = File.ReadAllText(group.Key);
            foreach (var update in group.OrderByDescending(u => u.Method.StartOffset))
            {
                if (!LooksLikeCompleteMethod(update.Source))
                    throw new InvalidOperationException(
                        $"Refusing to save {update.Method.ClassName}>>{update.Method.Selector}: " +
                        "edited text is not a complete method (would corrupt the .st file).");
                text = text[..update.Method.StartOffset] + update.Source + text[update.Method.EndOffset..];
            }
            File.WriteAllText(group.Key, text);
        }

        Reload();
        if (rebuildTargets)
            RebuildAllTargets();
        MethodsSaved?.Invoke();
    }

    /// <summary>
    /// Callers may hold a <see cref="MethodNode"/> from before the last reload, whose offsets
    /// no longer point at it. Map it to the node of the current parse; refuse when the
    /// method's text itself changed, since the edit was made against the old text.
    /// </summary>
    private MethodNode CurrentNodeFor(MethodNode method)
    {
        if (SpanStillMatches(File.ReadAllText(method.FilePath), method))
            return method;
        TryReloadIfSourcesChanged();
        var current = AllMethods.FirstOrDefault(m =>
            m.ClassName == method.ClassName
            && m.IsClassSide == method.IsClassSide
            && m.Selector == method.Selector
            && m.FilePath == method.FilePath);
        if (current is not null
            && string.Equals(current.RawSource, method.RawSource, StringComparison.Ordinal)
            && SpanStillMatches(File.ReadAllText(current.FilePath), current))
            return current;
        throw new InvalidOperationException(
            $"Refusing to save {method.ClassName}>>{method.Selector}: " +
            "it changed since it was opened. Reload it and try again.");
    }

    /// <summary>The parsed span must still hold the method text it was parsed from.</summary>
    private static bool SpanStillMatches(string fileText, MethodNode method)
        => method.StartOffset >= 0
           && method.EndOffset <= fileText.Length
           && method.EndOffset > method.StartOffset
           && string.Equals(fileText[method.StartOffset..method.EndOffset], method.RawSource, StringComparison.Ordinal);

    private static bool LooksLikeCompleteMethod(string source)
    {
        var t = source.TrimEnd();
        if (t.Length < 4 || t[^1] != ']')
            return false;
        return t.Contains(">>", StringComparison.Ordinal);
    }

    public (bool Success, string? SavedClassName, string? Error) SaveClassDefinition(ClassNode cls, string newClassSource)
    {
        if (string.IsNullOrEmpty(cls.FilePath) || !File.Exists(cls.FilePath))
            return (false, null, $"Source file not found for class '{cls.Name}'.");

        var trimmed = newClassSource.Trim();
        var parser = new SmalltalkParser();
        var (parsedClasses, _) = parser.ParseSource(trimmed, cls.FilePath, cls.Platform, cls.PackageName);
        if (parsedClasses.Count != 1)
        {
            return (false, null,
                "Invalid class definition. Expected: Superclass subclass: #Name instanceVariableNames: '...' classVariableNames: '...'.");
        }

        var fullFileText = File.ReadAllText(cls.FilePath);
        if (cls.StartOffset < 0 || cls.EndOffset <= cls.StartOffset || cls.EndOffset > fullFileText.Length)
            return (false, null, $"Class definition offset out of range for '{cls.Name}'.");

        var updatedFileText = fullFileText[..cls.StartOffset]
                            + trimmed
                            + fullFileText[cls.EndOffset..];

        File.WriteAllText(cls.FilePath, updatedFileText);
        Reload();
        RebuildAllTargets();
        return (true, parsedClasses[0].Name, null);
    }

    public (bool Success, string? CreatedClassName, string? Error) CreateClass(string packageName, string newClassSource)
    {
        var trimmed = newClassSource.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return (false, null, "Class definition cannot be empty.");

        var existingInPkg = Classes.FirstOrDefault(c =>
            string.Equals(c.PackageName, packageName, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(c.FilePath) &&
            File.Exists(c.FilePath));

        var targetFile = existingInPkg?.FilePath
            ?? Path.Combine(ProjectRoot, "Shared", $"{(string.IsNullOrWhiteSpace(packageName) ? "App" : packageName)}.st");

        var platform = existingInPkg?.Platform ?? SmalltalkParser.DetectPlatform(targetFile);
        var effectivePkg = existingInPkg?.PackageName ?? SmalltalkParser.DetectPackageName(targetFile, platform);

        var parser = new SmalltalkParser();
        var (parsedClasses, _) = parser.ParseSource(trimmed, targetFile, platform, effectivePkg);
        if (parsedClasses.Count != 1)
        {
            return (false, null,
                "Invalid class definition. Expected: Superclass subclass: #Name instanceVariableNames: '...' classVariableNames: '...'.");
        }

        var createdName = parsedClasses[0].Name;
        if (Classes.Any(c => string.Equals(c.Name, createdName, StringComparison.Ordinal)))
            return (false, null, $"Class '{createdName}' already exists in workspace.");

        var dir = Path.GetDirectoryName(targetFile);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var existingText = File.Exists(targetFile) ? File.ReadAllText(targetFile).TrimEnd() : string.Empty;
        var updatedText = string.IsNullOrEmpty(existingText)
            ? trimmed + "\n"
            : existingText + "\n\n" + trimmed + "\n";

        File.WriteAllText(targetFile, updatedText);
        Reload();
        RebuildAllTargets();
        return (true, createdName, null);
    }

    public (bool Success, MethodNode? CreatedMethod, string? Error) CreateMethod(ClassNode targetClass, string newMethodSource)
    {
        var trimmed = newMethodSource.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return (false, null, "Method source cannot be empty.");

        var parser = new SmalltalkParser();
        var (_, parsedMethods) = parser.ParseSource(trimmed, targetClass.FilePath, targetClass.Platform, targetClass.PackageName);
        if (parsedMethods.Count != 1)
        {
            return (false, null,
                "Invalid method syntax. Expected: ClassName >> selector [ <protocol: '...'> ... ]");
        }

        var parsed = parsedMethods[0];
        var ownerClass = Classes.FirstOrDefault(c => string.Equals(c.Name, parsed.ClassName, StringComparison.Ordinal))
            ?? targetClass;

        if (string.IsNullOrEmpty(ownerClass.FilePath) || !File.Exists(ownerClass.FilePath))
            return (false, null, $"Source file not found for class '{ownerClass.Name}'.");

        if (AllMethods.Any(m =>
                string.Equals(m.ClassName, parsed.ClassName, StringComparison.Ordinal) &&
                m.IsClassSide == parsed.IsClassSide &&
                string.Equals(m.Selector, parsed.Selector, StringComparison.Ordinal) &&
                m.Platform == ownerClass.Platform))
        {
            var key = SmalltalkDebugger.MakeBreakpointKey(parsed.ClassName, parsed.Selector, parsed.IsClassSide);
            return (false, null, $"Method '{key}' already exists. Select it in the Methods pane to edit.");
        }

        var fullFileText = File.ReadAllText(ownerClass.FilePath);
        var lastMethodInFile = AllMethods
            .Where(m => string.Equals(m.ClassName, ownerClass.Name, StringComparison.Ordinal) &&
                        string.Equals(m.FilePath, ownerClass.FilePath, StringComparison.Ordinal))
            .OrderByDescending(m => m.EndOffset)
            .FirstOrDefault();

        int insertOffset;
        if (lastMethodInFile is not null && lastMethodInFile.EndOffset > 0 && lastMethodInFile.EndOffset <= fullFileText.Length)
            insertOffset = lastMethodInFile.EndOffset;
        else if (ownerClass.EndOffset > 0 && ownerClass.EndOffset <= fullFileText.Length)
            insertOffset = ownerClass.EndOffset;
        else
            insertOffset = fullFileText.Length;

        var prefix = fullFileText[..insertOffset];
        var suffix = fullFileText[insertOffset..];
        var updatedText = prefix + "\n\n" + trimmed + (string.IsNullOrEmpty(suffix) ? "\n" : suffix);

        File.WriteAllText(ownerClass.FilePath, updatedText);
        Reload();
        RebuildAllTargets();

        var created = AllMethods.FirstOrDefault(m =>
            string.Equals(m.ClassName, parsed.ClassName, StringComparison.Ordinal) &&
            m.IsClassSide == parsed.IsClassSide &&
            string.Equals(m.Selector, parsed.Selector, StringComparison.Ordinal));
        return (true, created, null);
    }

    /// <summary>
    /// Define <c>selector</c> as a widget property on <paramref name="className"/>. A class of this
    /// project receives the method in its own file; a built-in class gets an extension method appended
    /// to <paramref name="fallbackFile"/> (the file of the method that sends it).
    /// </summary>
    public (bool Success, string? Error) DefineWidgetProperty(string className, string selector, string fallbackFile)
    {
        var source = WidgetPropertyMethods.PropMethodSource(className, selector);
        var own = Classes.FirstOrDefault(c => string.Equals(c.Name, className, StringComparison.Ordinal));
        if (own is not null && !string.IsNullOrEmpty(own.FilePath) && File.Exists(own.FilePath))
        {
            var (ok, _, error) = CreateMethod(own, source);
            return (ok, error);
        }

        if (!BuiltInClassCatalog.All.Any(c => c.Name == className))
            return (false, $"Class '{className}' is not part of this project.");
        if (AllMethods.Any(m => m.ClassName == className && !m.IsClassSide && m.Selector == selector))
            return (false, $"{className}>>{selector} already exists.");
        if (string.IsNullOrEmpty(fallbackFile) || !File.Exists(fallbackFile))
            return (false, "No source file to hold the new method.");

        var text = File.ReadAllText(fallbackFile);
        File.WriteAllText(fallbackFile, text.TrimEnd() + "\n\n" + source + "\n");
        Reload();
        RebuildAllTargets();
        return (true, null);
    }

    public void RebuildAllTargets()
    {
        var resolved = RefreshResolvedProject();
        var targetClasses = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "TalkDSLProject").ToList();
        var targetMethods = resolved?.Methods ?? AllMethods;
        var outFolderName = resolved?.Definition.Name ?? "Default";

        var baseOut = Path.Combine(ProjectRoot, "Generated", outFolderName);
        var swiftDir = Path.Combine(baseOut, "Swift");
        var kotlinDir = Path.Combine(baseOut, "Kotlin");
        var csharpDir = Path.Combine(baseOut, "CSharp");
        var desktopDir = Path.Combine(baseOut, "CSharpDesktop");
        // Projects.st #targets without #csharpDesktop = Native AOT / native only (no JIT .NET runtime host).
        var emitDesktop = resolved?.Definition.Targets.Contains("csharpDesktop", StringComparer.Ordinal) ?? true;

        Directory.CreateDirectory(swiftDir);
        Directory.CreateDirectory(kotlinDir);
        Directory.CreateDirectory(csharpDir);
        if (emitDesktop)
            Directory.CreateDirectory(desktopDir);
        else if (Directory.Exists(desktopDir))
            Directory.Delete(desktopDir, recursive: true);

        // NativeUI owns Android Compose and iOS SwiftUI. Mac, Windows, C#, and Live
        // keep the Existing emit so desktop preview stays available.
        var hostMode = EmissionModeHelpers.IsNativeUi(EmissionMode)
            ? NativeEmissionMode.Existing
            : EmissionMode;
        var swiftEmitter = new SwiftEmitter(Mapper, hostMode, StandaloneArchitecture);
        var kotlinEmitter = new KotlinEmitter(Mapper, hostMode, StandaloneArchitecture);
        var csharpEmitter = new CSharpEmitter(Mapper, hostMode);
        var desktopEmitter = new CSharpDesktopEmitter(Mapper, hostMode);
        var iosSwiftBridges = CopyPlatformSources(Path.Combine(ProjectRoot, "Platforms", "iOS"), "*.swift", swiftDir);
        CopyPlatformSources(Path.Combine(ProjectRoot, "Platforms", "Windows"), "*.cs", csharpDir);
        if (emitDesktop)
            CopyPlatformSources(Path.Combine(ProjectRoot, "Platforms", "Windows"), "*.cs", desktopDir);

        var swiftFiles = EmissionModeHelpers.IsStandalone(hostMode)
            ? swiftEmitter.EmitFiles(targetClasses, targetMethods, resolved)
            : Array.Empty<SwiftEmitFile>();
        if (swiftFiles.Count > 0)
        {
            foreach (var stale in Directory.EnumerateFiles(swiftDir, "*.swift", SearchOption.AllDirectories))
            {
                try { File.Delete(stale); } catch { /* best-effort */ }
            }
            foreach (var file in swiftFiles)
            {
                var path = Path.Combine(swiftDir, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file.Contents);
            }
        }
        else
        {
            File.WriteAllText(Path.Combine(swiftDir, $"{outFolderName}.swift"),
                swiftEmitter.Emit(targetClasses, targetMethods, resolved));
        }

        var mainSwift = swiftEmitter.EmitMainSwift(targetClasses, resolved);
        if (EmissionModeHelpers.IsStandalone(hostMode))
            mainSwift = StandaloneSwiftBrand.Scrub(mainSwift, resolved?.Definition.Name);
        File.WriteAllText(Path.Combine(swiftDir, "main.swift"), mainSwift);
        if (resolved is not null)
        {
            File.WriteAllText(
                Path.Combine(swiftDir, "Package.swift"),
                swiftEmitter.EmitPackageSwift(
                    resolved, ProjectRoot, swiftDir, iosSwiftBridges,
                    standaloneMultiFile: swiftFiles.Count > 0));
        }

        var kotlinFiles = EmissionModeHelpers.IsStandalone(hostMode)
            ? kotlinEmitter.EmitFiles(targetClasses, targetMethods, resolved)
            : Array.Empty<KotlinEmitFile>();
        var kotlinAppSource = kotlinFiles.Count > 0
            ? StandaloneKotlinFileBundle.JoinForPreview(kotlinFiles)
            : kotlinEmitter.Emit(targetClasses, targetMethods, resolved);

        if (kotlinFiles.Count > 0)
        {
            // Clear prior monolith / stale splits so the package matches this emit.
            foreach (var stale in Directory.EnumerateFiles(kotlinDir, "*.kt", SearchOption.AllDirectories))
            {
                try { File.Delete(stale); } catch { /* best-effort */ }
            }
            foreach (var file in kotlinFiles)
            {
                var path = Path.Combine(kotlinDir, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file.Contents);
            }
        }
        else
        {
            File.WriteAllText(Path.Combine(kotlinDir, $"{outFolderName}.kt"), kotlinAppSource);
        }

        var mainKt = kotlinEmitter.EmitMainKt(targetClasses, resolved);
        string[] kotlinAppSources = kotlinFiles.Count > 0 ? kotlinFiles.Select(f => f.Contents).ToArray() : [kotlinAppSource];
        mainKt = WidgetRuntimePruner.PruneKotlin(mainKt, WidgetRuntimePruner.KindsUsed(kotlinAppSources), kotlinAppSources);
        if (EmissionModeHelpers.IsStandalone(hostMode))
            mainKt = StandaloneKotlinBrand.Scrub(mainKt, resolved?.Definition.Name);
        File.WriteAllText(Path.Combine(kotlinDir, "Main.kt"), mainKt);
        if (resolved is not null)
        {
            File.WriteAllText(Path.Combine(kotlinDir, "build.gradle.kts"), kotlinEmitter.EmitBuildGradleKts(resolved, ProjectRoot, kotlinDir));
            File.WriteAllText(Path.Combine(kotlinDir, "settings.gradle.kts"), kotlinEmitter.EmitSettingsGradleKts(resolved));
        }

        var kotlinAndroidDir = Path.Combine(baseOut, "KotlinAndroid");
        Directory.CreateDirectory(kotlinAndroidDir);
        var androidKotlinFiles = EmissionModeHelpers.IsNativeUi(EmissionMode)
            ? NativeComposeEmitter.EmitFiles(targetClasses, targetMethods, resolved, StandaloneArchitecture)
            : kotlinFiles;
        KotlinAndroidEmitter.WriteProject(
            kotlinAndroidDir,
            kotlinAppSource,
            targetClasses,
            resolved,
            EmissionMode,
            StandaloneArchitecture,
            androidKotlinFiles);
        CopyAndroidPlatformArtifacts(kotlinAndroidDir);

        // iOS device host scaffold (Xcode project generated next to shared Swift sources).
        var swiftIosDir = Path.Combine(baseOut, "SwiftIOS");
        Directory.CreateDirectory(swiftIosDir);
        var assetsRootDir = Path.Combine(ProjectRoot, "Assets");
        var webAssetSubdirs = Directory.Exists(assetsRootDir)
            ? Directory.GetDirectories(assetsRootDir)
                .Where(d => !Path.GetFileName(d).StartsWith(".", StringComparison.Ordinal))
                .ToList()
            : new List<string>();
        var iosFonts = resolved?.ResolvedAssets
            .Where(asset => asset.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                            || asset.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
            .Select(asset => Path.Combine(ProjectRoot, "Assets", asset))
            .Where(File.Exists)
            .ToList();
        if (EmissionModeHelpers.IsNativeUi(EmissionMode))
        {
            var nativeUiFiles = NativeSwiftUiEmitter.EmitFiles(targetClasses, targetMethods, resolved, StandaloneArchitecture);
            var iosImages = resolved?.ResolvedAssets
                .Where(asset => asset.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                                || asset.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                                || asset.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                                || asset.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
                                || asset.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                .Select(asset => Path.Combine(ProjectRoot, "Assets", asset))
                .Where(File.Exists)
                .ToList();
            SwiftIosEmitter.WriteNativeUiProject(
                swiftIosDir,
                outFolderName,
                resolved,
                nativeUiFiles,
                iosFonts,
                webAssetSubdirs,
                Directory.Exists(assetsRootDir)
                    ? Directory.GetFiles(assetsRootDir).Where(IsVideoAsset).ToList()
                    : null,
                iosImages);
        }
        else
        {
            SwiftIosEmitter.WriteProject(
                swiftIosDir,
                Path.Combine(swiftDir, $"{outFolderName}.swift"),
                Path.Combine(swiftDir, "main.swift"),
                outFolderName,
                resolved,
                iosSwiftBridges.Select(name => Path.Combine(swiftDir, name)).ToList(),
                iosFonts,
                webAssetSubdirs,
                Directory.Exists(assetsRootDir)
                    ? Directory.GetFiles(assetsRootDir).Where(IsVideoAsset).ToList()
                    : null);
        }

        File.WriteAllText(Path.Combine(csharpDir, $"{outFolderName}.g.cs"), csharpEmitter.Emit(targetClasses, targetMethods, resolved));
        File.WriteAllText(Path.Combine(csharpDir, $"{outFolderName}.csproj"), csharpEmitter.EmitCsproj(resolved));
        File.WriteAllText(Path.Combine(csharpDir, "Program.cs"), csharpEmitter.EmitProgramCs(targetClasses, resolved));

        if (emitDesktop)
        {
            var desktopApp = desktopEmitter.Emit(targetClasses, targetMethods, resolved);
            File.WriteAllText(Path.Combine(desktopDir, $"{outFolderName}.g.cs"), desktopApp);
            File.WriteAllText(Path.Combine(desktopDir, $"{outFolderName}.csproj"), desktopEmitter.EmitCsproj(resolved));
            var desktopRuntime = WidgetRuntimePruner.PruneCSharp(
                desktopEmitter.EmitDesktopRuntime(targetClasses, resolved),
                WidgetRuntimePruner.KindsUsed([desktopApp]),
                [desktopApp]);
            File.WriteAllText(Path.Combine(desktopDir, "TalkDSLDesktopRuntime.cs"), desktopRuntime);
        }

        if (resolved is not null && resolved.ResolvedAssets.Count > 0)
        {
            var assetsSrcDir = Path.Combine(ProjectRoot, "Assets");
            var assetsDestDir = Path.Combine(baseOut, "Resources");
            Directory.CreateDirectory(assetsDestDir);
            var drawableDir = Path.Combine(kotlinAndroidDir, "app", "src", "main", "res", "drawable");
            var fontDir = Path.Combine(kotlinAndroidDir, "app", "src", "main", "res", "font");
            Directory.CreateDirectory(drawableDir);
            Directory.CreateDirectory(fontDir);
            foreach (var stale in Directory.GetFiles(drawableDir))
            {
                if (!IsAndroidDrawableExtension(Path.GetExtension(stale)) ||
                    !IsValidAndroidResourceName(Path.GetFileNameWithoutExtension(stale)))
                    File.Delete(stale);
            }
            foreach (var asset in resolved.ResolvedAssets)
            {
                var srcFile = Path.Combine(assetsSrcDir, asset);
                if (!File.Exists(srcFile))
                    continue;
                File.Copy(srcFile, Path.Combine(assetsDestDir, asset), overwrite: true);
                var leaf = Path.GetFileNameWithoutExtension(asset) ?? "asset";
                var ext = Path.GetExtension(asset);
                if (IsAndroidDrawableExtension(ext))
                {
                    // Android drawable names: lowercase [a-z0-9_].
                    var drawableName = string.Concat(
                        leaf.ToLowerInvariant()
                            .Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_'))
                        + ext.ToLowerInvariant();
                    if (IsValidAndroidResourceName(Path.GetFileNameWithoutExtension(drawableName)))
                        File.Copy(srcFile, Path.Combine(drawableDir, drawableName), overwrite: true);
                }
                else if (ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
                         || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase))
                {
                    // res/font names are lowercase letters and digits. Hyphens are stripped so
                    // Nunito-SemiBold and NunitoSemiBold resolve to the same file.
                    var fontName = new string(leaf.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
                    if (fontName.Length == 0 || !char.IsLetter(fontName[0]))
                        fontName = "font" + fontName;
                    File.Copy(srcFile, Path.Combine(fontDir, fontName + ext.ToLowerInvariant()), overwrite: true);
                    // CourierPrime-Regular is requested as CourierPrime, not courierprimeregular.
                    if (fontName.EndsWith("regular", StringComparison.Ordinal) && fontName.Length > "regular".Length)
                    {
                        var alias = fontName[..^"regular".Length];
                        if (alias.Length > 0 && char.IsLetter(alias[0]))
                            File.Copy(srcFile, Path.Combine(fontDir, alias + ext.ToLowerInvariant()), overwrite: true);
                    }
                }
            }

            // MAUI AddFont("MaterialIconsRound-Regular.otf", "MaterialIcons") → res/font/materialicons.otf
            // so Compose talkdslFontFamily("MaterialIcons") does not fall back to Default (blank PUA glyphs).
            ApplyAndroidFontAliases(assetsSrcDir, fontDir);
        }

        // Copy subdirectory web/WASM asset bundles (e.g. Assets/blazor/**) to Android assets/,
        // Desktop Assets/, and Resources/ so `WebView source: 'asset://blazor/index.html'` runs offline.
        if (webAssetSubdirs.Count > 0)
        {
            var androidAssetsRoot = Path.Combine(kotlinAndroidDir, "app", "src", "main", "assets");
            var desktopAssetsRoot = Path.Combine(desktopDir, "Assets");
            var resourcesRoot = Path.Combine(baseOut, "Resources");
            foreach (var subDir in webAssetSubdirs)
            {
                var bucket = Path.GetFileName(subDir);
                CopyAssetDirectoryClean(subDir, Path.Combine(androidAssetsRoot, bucket));
                if (emitDesktop)
                    CopyAssetDirectoryClean(subDir, Path.Combine(desktopAssetsRoot, bucket));
                CopyAssetDirectoryClean(subDir, Path.Combine(resourcesRoot, bucket));
            }
        }

        // HOST_PARITY: VideoPlayback — Video source: 'AppleVideo.mp4' plays from Android assets/.
        if (Directory.Exists(assetsRootDir))
        {
            var androidAssetsRoot = Path.Combine(kotlinAndroidDir, "app", "src", "main", "assets");
            foreach (var clip in Directory.GetFiles(assetsRootDir).Where(IsVideoAsset))
            {
                Directory.CreateDirectory(androidAssetsRoot);
                File.Copy(clip, Path.Combine(androidAssetsRoot, Path.GetFileName(clip)), overwrite: true);
            }
        }
    }

    private static bool IsVideoAsset(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".m4v" or ".mov";

    private static void CopyAssetDirectoryClean(string sourceDir, string destDir)
    {
        if (Directory.Exists(destDir))
            Directory.Delete(destDir, recursive: true);
        CopyAssetDirectoryRecursive(sourceDir, destDir);
    }

    private static void CopyAssetDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
        foreach (var sub in Directory.GetDirectories(sourceDir))
            CopyAssetDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
    }

    private static void ApplyAndroidFontAliases(string assetsSrcDir, string fontDir)
    {
        var aliasPath = Path.Combine(assetsSrcDir, "font-aliases.txt");
        if (!File.Exists(aliasPath) || !Directory.Exists(fontDir))
            return;
        foreach (var raw in File.ReadAllLines(aliasPath))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var alias = line[..eq].Trim();
            var leaf = Path.GetFileNameWithoutExtension(line[(eq + 1)..].Trim());
            if (string.IsNullOrWhiteSpace(alias) || string.IsNullOrWhiteSpace(leaf))
                continue;
            var destName = new string(alias.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (destName.Length == 0 || !char.IsLetter(destName[0]))
                continue;
            string? src = Directory.EnumerateFiles(assetsSrcDir)
                .FirstOrDefault(f =>
                    Path.GetFileNameWithoutExtension(f).Equals(leaf, StringComparison.OrdinalIgnoreCase));
            if (src is null)
            {
                src = Directory.EnumerateFiles(fontDir)
                    .FirstOrDefault(f =>
                    {
                        var n = Path.GetFileNameWithoutExtension(f);
                        var compactLeaf = new string(leaf.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
                        return n.Equals(compactLeaf, StringComparison.OrdinalIgnoreCase);
                    });
            }
            if (src is null) continue;
            var ext = Path.GetExtension(src);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".ttf";
            File.Copy(src, Path.Combine(fontDir, destName + ext.ToLowerInvariant()), overwrite: true);
        }
    }

    private static readonly HashSet<string> JavaKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "assert", "boolean", "break", "byte", "case", "catch", "char", "class", "const",
        "continue", "default", "do", "double", "else", "enum", "extends", "final", "finally", "float",
        "for", "goto", "if", "implements", "import", "instanceof", "int", "interface", "long", "native",
        "new", "package", "private", "protected", "public", "return", "short", "static", "strictfp",
        "super", "switch", "synchronized", "this", "throw", "throws", "transient", "try", "void",
        "volatile", "while", "true", "false", "null"
    };

    /// <summary>aapt rejects resource names that are Java keywords or don't start with a letter.</summary>
    private static bool IsValidAndroidResourceName(string name) =>
        name.Length > 0 && char.IsAsciiLetterLower(name[0]) && !JavaKeywords.Contains(name);

    private static bool IsAndroidDrawableExtension(string ext) =>
        ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
        || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
        || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
        || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase)
        || ext.Equals(".gif", StringComparison.OrdinalIgnoreCase)
        || ext.Equals(".xml", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Copies platform bridge sources (Swift / C#) into a generated target directory.
    /// Returns the copied file names.
    /// </summary>
    private static List<string> CopyPlatformSources(string platformDir, string pattern, string destDir)
    {
        var names = new List<string>();
        if (!Directory.Exists(platformDir))
            return names;
        Directory.CreateDirectory(destDir);
        foreach (var src in Directory.EnumerateFiles(platformDir, pattern, SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(src);
            File.Copy(src, Path.Combine(destDir, name), overwrite: true);
            names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// Copies Platforms/Android libs (*.aar/*.jar) and extra *.kt bridges into KotlinAndroid.
    /// </summary>
    private void CopyAndroidPlatformArtifacts(string kotlinAndroidDir)
    {
        var androidPlatformDir = Path.Combine(ProjectRoot, "Platforms", "Android");
        if (!Directory.Exists(androidPlatformDir))
            return;

        var libsDest = Path.Combine(kotlinAndroidDir, "app", "libs");
        Directory.CreateDirectory(libsDest);
        foreach (var lib in Directory.EnumerateFiles(androidPlatformDir, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".aar", StringComparison.OrdinalIgnoreCase)
                                 || f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)))
        {
            File.Copy(lib, Path.Combine(libsDest, Path.GetFileName(lib)), overwrite: true);
        }

        var srcDest = Path.Combine(kotlinAndroidDir, "app", "src", "main", "java", "com", "talkdsl", "generated");
        Directory.CreateDirectory(srcDest);
        foreach (var kt in Directory.EnumerateFiles(androidPlatformDir, "*.kt", SearchOption.TopDirectoryOnly))
        {
            File.Copy(kt, Path.Combine(srcDest, Path.GetFileName(kt)), overwrite: true);
        }
    }

    public string EmitSwift()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "TalkDSLProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        if (EmissionModeHelpers.IsNativeUi(EmissionMode))
        {
            var files = NativeSwiftUiEmitter.EmitFiles(cls, mth, resolved, StandaloneArchitecture);
            return NativeSwiftUiEmitter.JoinForPreview(files);
        }
        return new SwiftEmitter(Mapper, EmissionMode, StandaloneArchitecture).Emit(cls, mth, resolved);
    }

    public string EmitKotlin()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "TalkDSLProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        if (EmissionModeHelpers.IsNativeUi(EmissionMode))
        {
            var files = NativeComposeEmitter.EmitFiles(cls, mth, resolved, StandaloneArchitecture);
            return NativeComposeEmitter.JoinForPreview(files);
        }
        return new KotlinEmitter(Mapper, EmissionMode, StandaloneArchitecture).Emit(cls, mth, resolved);
    }

    public string EmitCSharp()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "TalkDSLProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        var hostMode = EmissionModeHelpers.IsNativeUi(EmissionMode)
            ? NativeEmissionMode.Existing
            : EmissionMode;
        return new CSharpEmitter(Mapper, hostMode).Emit(cls, mth, resolved);
    }

    public string EmitCSharpDesktop()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "TalkDSLProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        var hostMode = EmissionModeHelpers.IsNativeUi(EmissionMode)
            ? NativeEmissionMode.Existing
            : EmissionMode;
        return new CSharpDesktopEmitter(Mapper, hostMode).Emit(cls, mth, resolved);
    }

    public string EmitCSharpDesktopRuntime()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "TalkDSLProject").ToList();
        var hostMode = EmissionModeHelpers.IsNativeUi(EmissionMode)
            ? NativeEmissionMode.Existing
            : EmissionMode;
        return new CSharpDesktopEmitter(Mapper, hostMode).EmitDesktopRuntime(cls, resolved);
    }
}
