using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Parsing;
using St2Native.Core.Primitives;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace St2Native.Core.Emitters;

public class SwiftEmitter
{
    private readonly SelectorMapper _mapper;
    private readonly NativeEmissionMode _mode;
    private readonly StandaloneArchitecture _standaloneArch;
    private IReadOnlyList<string>? _releaseMessages;
    private Dictionary<string, StandaloneMvuAnalyzer.AppShape>? _standaloneShapes;

    private static readonly HashSet<string> WidgetPropSelectors = new(StringComparer.Ordinal)
    {
        "spacing:", "padding:", "margin:", "backgroundColor:", "foregroundColor:", "color:",
        "cornerRadius:", "width:", "height:", "opacity:", "alignment:", "visible:",
        "text:", "fontSize:", "onTap:", "onSelect:", "items:", "selectedItem:", "placeholder:", "isOn:", "onChange:", "onSubmit:", "selectAllOnFocus:", "borderColor:", "borderThickness:", "focusBorderColor:", "focusBackgroundColor:", "focusForegroundColor:", "focusPlaceholderColor:",
        "stroke:", "strokeThickness:",
        "source:", "minLength:", "elevation:", "orientation:", "breakpoint:",
        "isOpen:", "paneWidth:", "onDismiss:",
        "dock:", "lastChildFill:", "horizontalSpacing:", "verticalSpacing:",
        "equalChildren:", "userAppTheme:",
        "fontFamily:", "verticalAlignment:", "placeholderColor:", "rowWeight:", "tintColor:",
        "column:", "columns:", "columnWidths:", "aspect:", "characterSpacing:", "progress:",
        "animateOnTap:", "animateOnFocus:", "animateOnBlur:", "animate:", "animationKey:",
        "wrap:", "maxWidth:", "onFocus:", "onBlur:", "shadowColor:", "shadowOpacity:", "shadowRadius:", "shadowOffset:",
        "fillHeight:", "fillWidth:",
        // BugBoard (BugSweeper) — remigrate: BuiltInClassCatalog + BundledResolvedGaps/BugBoard.md
        "rows:", "cols:", "bugs:", "boardKey:", "boardGeneration:",
        "onFlagged:", "onStarted:", "onEnded:"
    };

    private static readonly HashSet<string> WidgetFlagSelectors = new(StringComparer.Ordinal)
    {
        "bold", "italic", "aspectFit", "searchBar", "fillHeight", "fillWidth"
    };

    private static readonly HashSet<string> SwiftKeywords = new(StringComparer.Ordinal)
    {
        "associatedtype", "class", "deinit", "enum", "extension", "fileprivate", "func",
        "import", "init", "inout", "internal", "let", "open", "operator", "private",
        "protocol", "public", "static", "struct", "subscript", "typealias", "var",
        "break", "case", "continue", "default", "defer", "do", "else", "fallthrough",
        "for", "guard", "if", "in", "repeat", "return", "switch", "where", "while",
        "as", "false", "is", "nil", "super", "self", "Self", "throw", "throws",
        "true", "try"
    };

    public SwiftEmitter(
        SelectorMapper mapper,
        NativeEmissionMode mode = NativeEmissionMode.Existing,
        StandaloneArchitecture standaloneArch = StandaloneArchitecture.Mvu)
    {
        _mapper = mapper;
        _mode = mode;
        _standaloneArch = standaloneArch;
    }

    public string Emit(IReadOnlyList<ClassNode> classes, IReadOnlyList<MethodNode> methods, ResolvedProjectSpec? spec = null)
    {
        WidgetPropertyMethods.Register(methods);
        if (EmissionModeHelpers.IsStandalone(_mode))
            return StandaloneSwiftFileBundle.JoinForPreview(EmitFiles(classes, methods, spec));
        return EmitMonolith(classes, methods, spec);
    }

    /// <summary>
    /// Standalone multi-file Swift package. Empty when not in <see cref="NativeEmissionMode.Standalone"/>.
    /// </summary>
    public IReadOnlyList<SwiftEmitFile> EmitFiles(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ResolvedProjectSpec? spec = null)
    {
        if (!EmissionModeHelpers.IsStandalone(_mode))
            return Array.Empty<SwiftEmitFile>();

        WidgetPropertyMethods.Register(methods);
        var primitiveCatalog = CanonicalPrimitiveCatalog.FromInteropConfig(_mapper.Config);
        PrimitiveContractValidator.ValidateOrThrow(methods, primitiveCatalog);
        _standaloneShapes = StandaloneMvuAnalyzer.AnalyzeAll(classes, methods);
        _releaseMessages = ReleaseMessageCatalog.Collect(methods);

        var projectName = spec?.Definition.Name;
        var files = new List<SwiftEmitFile>();

        {
            var sb = new StringBuilder();
            AppendSwiftImports(sb, spec);
            EmitSwiftRuntime(sb);
            AppIrPrimitiveLoweringEmitter.EmitSwift(sb, primitiveCatalog);
            var runtime = StandaloneSwiftEmit.ApplyModelCollectionAccess(
                sb.ToString(),
                _standaloneShapes ?? new Dictionary<string, StandaloneMvuAnalyzer.AppShape>(StringComparer.Ordinal));
            files.Add(ScrubFile("Runtime.swift", new StringBuilder(runtime), projectName));
        }

        if (_standaloneShapes.Count > 0)
        {
            var merged = StandaloneKotlinEmit.MergedMessages(_standaloneShapes.Values);
            if (merged.Count > 0)
            {
                var viewModelHidesMsg = _standaloneArch == StandaloneArchitecture.ViewModel;
                var sb = new StringBuilder();
                AppendSwiftImports(sb, spec, swiftUi: false);
                StandaloneSwiftEmit.EmitMsg(sb, merged, internalApi: viewModelHidesMsg);
                var msgPath = viewModelHidesMsg ? "internal/Msg.swift" : "Msg.swift";
                files.Add(ScrubFile(msgPath, sb, projectName));
            }
        }

        foreach (var shape in _standaloneShapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
        {
            var sb = new StringBuilder();
            AppendSwiftImports(sb, spec, swiftUi: false);
            StandaloneSwiftEmit.EmitModel(sb, shape);
            files.Add(ScrubFile(
                $"model/{StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName)}.swift", sb, projectName));
        }

        var workspaceClassNames = classes.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var filteredClasses = classes
            .Where(c => c.Platform is not (TargetPlatform.Android or TargetPlatform.Windows))
            .ToList();

        foreach (var cls in filteredClasses)
        {
            var sb = new StringBuilder();
            AppendSwiftImports(sb, spec);
            EmitOneClass(sb, classes, methods, cls, workspaceClassNames);
            files.Add(ScrubFile($"{cls.Name}.swift", sb, projectName));
        }

        if (StandaloneArchitectureHelpers.UsesViewModelHost(_standaloneArch))
        {
            foreach (var shape in _standaloneShapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
            {
                var sb = new StringBuilder();
                AppendSwiftImports(sb, spec);
                sb.AppendLine(_standaloneArch == StandaloneArchitecture.ViewModel
                    ? "// Architecture: ViewModel + ObservableObject (team choice)"
                    : "// Architecture: UDF reducer + ViewModel.dispatch (team choice)");
                sb.AppendLine();
                StandaloneSwiftArchEmit.EmitOneApp(sb, shape, methods, _standaloneArch);
                files.Add(ScrubFile($"{shape.ClassName}ViewModel.swift", sb, projectName));
            }
        }

        var used = WidgetRuntimePruner.KindsUsed(files.Select(f => f.Contents));
        var runtimeIndex = files.FindIndex(f => f.RelativePath == "Runtime.swift");
        if (runtimeIndex >= 0)
            files[runtimeIndex] = files[runtimeIndex] with { Contents = WidgetRuntimePruner.PruneSwift(files[runtimeIndex].Contents, used, files.Where((_, i) => i != runtimeIndex).Select(f => f.Contents)) };
        return files;
    }

    private static SwiftEmitFile ScrubFile(string relativePath, StringBuilder sb, string? projectName)
        => new(relativePath.Replace('\\', '/'), StandaloneSwiftBrand.Scrub(sb.ToString(), projectName));

    private void AppendSwiftImports(StringBuilder sb, ResolvedProjectSpec? spec, bool swiftUi = true)
    {
        sb.AppendLine("import Foundation");
        if (swiftUi)
        {
            sb.AppendLine("#if canImport(SwiftUI)");
            sb.AppendLine("import SwiftUI");
            sb.AppendLine("#endif");
            sb.AppendLine("#if canImport(UIKit)");
            sb.AppendLine("import UIKit");
            sb.AppendLine("#endif");
            sb.AppendLine("#if canImport(WebKit)");
            sb.AppendLine("import WebKit");
            sb.AppendLine("#endif");
            sb.AppendLine("#if canImport(AVKit)");
            sb.AppendLine("import AVKit");
            sb.AppendLine("#endif");
        }

        var libs = spec?.RequiredLibraries ?? _mapper.Config.Libraries;
        foreach (var lib in libs.Where(l => l.Kind == "swift-spm"))
        {
            foreach (var imp in lib.Imports)
            {
                sb.AppendLine($"#if canImport({imp})");
                sb.AppendLine($"import {imp}");
                sb.AppendLine("#endif");
            }
        }
        sb.AppendLine();
    }

    private string EmitMonolith(IReadOnlyList<ClassNode> classes, IReadOnlyList<MethodNode> methods, ResolvedProjectSpec? spec)
    {
        var primitiveCatalog = CanonicalPrimitiveCatalog.FromInteropConfig(_mapper.Config);
        PrimitiveContractValidator.ValidateOrThrow(methods, primitiveCatalog);

        var sb = new StringBuilder();
        if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
        {
            sb.AppendLine("// Auto-generated by TalkDSL (st2native) — Swift / SwiftUI Target");
            if (spec is not null)
                sb.AppendLine($"// Extracted Project: {spec.Definition.Name} (Entry: {spec.Definition.EntryClass})");
        }
        AppendSwiftImports(sb, spec);

        EmitSwiftRuntime(sb);
        AppIrPrimitiveLoweringEmitter.EmitSwift(sb, primitiveCatalog);
        _releaseMessages = EmissionModeHelpers.ShouldEmitReleaseMessages(_mode)
            ? ReleaseMessageCatalog.Collect(methods)
            : null;
        if (_releaseMessages is not null)
            ReleaseMessageCatalog.EmitSwift(sb, _releaseMessages);

        var workspaceClassNames = classes.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var filteredClasses = classes
            .Where(c => c.Platform is not (TargetPlatform.Android or TargetPlatform.Windows))
            .ToList();

        foreach (var cls in filteredClasses)
            EmitOneClass(sb, classes, methods, cls, workspaceClassNames);

        var swift = sb.ToString();
        return WidgetRuntimePruner.PruneSwift(swift, WidgetRuntimePruner.KindsUsed([swift]));
    }

    private void EmitOneClass(
        StringBuilder sb,
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ClassNode cls,
        HashSet<string> workspaceClassNames)
    {
        var baseType = cls.SuperclassName switch
        {
            "SmalltalkMVUApp" => "TalkDSLMVUApp",
            "SmalltalkObject" or "" => "TalkDSLObject",
            _ => cls.SuperclassName
        };

        if (EmissionModeHelpers.ShouldEmitSourceMaps(_mode))
            sb.AppendLine($"#sourceLocation(file: \"{Path.GetFileName(cls.FilePath)}\", line: {Math.Max(1, cls.StartLine)})");
        sb.AppendLine($"open class {cls.Name}: {baseType} {{");

        var ivars = CollectAllInstanceVariables(classes, cls);
        foreach (var ivar in cls.InstanceVariables)
            sb.AppendLine($"    public var {EscapeSwiftIdent(ivar)}: Any? = nil");

        var clsMethods = methods
            .Where(m => m.ClassName == cls.Name &&
                        m.Platform is TargetPlatform.Shared or TargetPlatform.iOS or TargetPlatform.macOS)
            .GroupBy(m => (m.Selector, m.IsClassSide))
            .Select(g => g.FirstOrDefault(m => m.Platform == TargetPlatform.iOS)
                      ?? g.FirstOrDefault(m => m.Platform == TargetPlatform.macOS)
                      ?? g.First())
            .ToList();

        StandaloneMvuAnalyzer.AppShape? shape = null;
        _standaloneShapes?.TryGetValue(cls.Name, out shape);

        foreach (var m in clsMethods)
        {
            sb.AppendLine();
            if (EmissionModeHelpers.ShouldEmitSourceMaps(_mode))
                sb.AppendLine($"    #sourceLocation(file: \"{Path.GetFileName(m.FilePath)}\", line: {Math.Max(1, m.StartLine)})");
            var staticMod = m.IsClassSide ? "class " : "";
            var overrideMod = NeedsOverride(classes, methods, cls, m) ? "override " : "";
            var swiftSig = BuildSwiftSignature(m);
            var emptyPure = EmissionModeHelpers.IsPureNative(_mode)
                && EmissionModeHelpers.BodyIsEffectivelyEmpty(m.BodySource);
            if (emptyPure)
            {
                sb.AppendLine($"    open {overrideMod}{staticMod}func {swiftSig} {{");
                sb.AppendLine("    }");
                continue;
            }

            // Standalone init → typed Model constructor.
            if (EmissionModeHelpers.ShouldEmitTypedMvu(_mode)
                && !m.IsClassSide
                && m.Selector == "init"
                && shape is not null)
            {
                sb.AppendLine($"    open {overrideMod}func initModel() -> Any? {{ {StandaloneSwiftEmit.EmitModelConstructor(shape)} }}");
                continue;
            }

            // Standalone view → SwiftUI when cascade is supported.
            if (EmissionModeHelpers.ShouldEmitComposeViews(_mode)
                && !m.IsClassSide
                && m.Selector == "view:dispatch:"
                && shape is not null)
            {
                var uiBody = StandaloneSwiftEmit.TryEmitSwiftUIViewBody(m, shape);
                if (uiBody is not null)
                {
                    sb.AppendLine("    open func usesSwiftUIView() -> Bool { true }");
                    sb.AppendLine();
                    sb.AppendLine("    @ViewBuilder");
                    sb.AppendLine("    open func swiftUIView(model: Any?, dispatch: Any?) -> some View {");
                    foreach (var line in uiBody)
                        sb.AppendLine("        " + line);
                    sb.AppendLine("    }");
                    sb.AppendLine();
                    sb.AppendLine($"    open {overrideMod}func {swiftSig} -> Any? {{ TalkDSLWidget(\"VerticalStack\") }}");
                    continue;
                }
            }

            sb.AppendLine($"    open {overrideMod}{staticMod}func {swiftSig} -> Any? {{");

            var transpiler = new MethodBodyTranspiler(
                _mapper,
                workspaceClassNames,
                ivars,
                m.Parameters.ToHashSet(StringComparer.Ordinal),
                m.Temporaries.ToHashSet(StringComparer.Ordinal),
                _mode,
                _releaseMessages);

            var bodyLines = transpiler.Transpile(m.BodySource, m.Temporaries);
            if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
                sb.AppendLine($"        // Smalltalk: {m.Selector}");
            foreach (var line in bodyLines)
                sb.AppendLine("        " + line);

            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        if (EmissionModeHelpers.ShouldEmitSourceMaps(_mode))
            sb.AppendLine("#sourceLocation()");
        sb.AppendLine();
    }

    public string EmitPackageSwift(
        ResolvedProjectSpec spec,
        string? projectRoot = null,
        string? outputDir = null,
        IReadOnlyList<string>? extraSources = null,
        bool standaloneMultiFile = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// swift-tools-version: 5.9");
        sb.AppendLine("import PackageDescription");
        sb.AppendLine();
        sb.AppendLine("let package = Package(");
        sb.AppendLine($"    name: \"{spec.Definition.Name}\",");
        sb.AppendLine("    platforms: [.iOS(.v16), .macOS(.v14)],");
        sb.AppendLine($"    products: [.executable(name: \"{spec.Definition.Name}\", targets: [\"{spec.Definition.Name}\"])],");
        sb.AppendLine("    dependencies: [");
        foreach (var lib in spec.RequiredLibraries.Where(l => l.Kind == "swift-spm"))
        {
            var pkgPath = ResolveRelativeLibPath(lib.PackageOrPath, projectRoot, outputDir);
            sb.AppendLine($"        .package(path: \"{pkgPath}\"),");
        }
        sb.AppendLine("    ],");
        sb.AppendLine("    targets: [");
        sb.AppendLine("        .executableTarget(");
        sb.AppendLine($"            name: \"{spec.Definition.Name}\",");
        sb.Append("            dependencies: [");
        var depNames = spec.RequiredLibraries.Where(l => l.Kind == "swift-spm").Select(l => $"\"{l.Name}\"");
        sb.Append(string.Join(", ", depNames));
        sb.AppendLine("],");
        sb.AppendLine("            path: \".\",");
        sb.AppendLine("            exclude: [\"Package.swift\"],");
        if (standaloneMultiFile)
        {
            // Include all .swift under the package (Runtime, Msg, model/*, App, ViewModel, main).
            sb.AppendLine("            sources: nil");
        }
        else
        {
            var sources = new List<string> { $"{spec.Definition.Name}.swift", "main.swift" };
            if (extraSources is not null)
            {
                foreach (var extra in extraSources)
                {
                    if (!sources.Contains(extra, StringComparer.Ordinal))
                        sources.Add(extra);
                }
            }
            var sourceList = string.Join(", ", sources.Select(s => $"\"{s}\""));
            sb.AppendLine($"            sources: [{sourceList}]");
        }
        sb.AppendLine("        )");
        sb.AppendLine("    ]");
        sb.AppendLine(")");
        return sb.ToString();
    }

    public string EmitMainSwift(IReadOnlyList<ClassNode> classes, ResolvedProjectSpec? spec = null)
    {
        var mvuApps = classes
            .Where(c => c.Platform is not (TargetPlatform.Android or TargetPlatform.Windows) && IsMvuSubclass(classes, c))
            .Select(c => c.Name)
            .ToList();
        var projectName = spec?.Definition.Name ?? "TalkDSLApp";
        var entryClass = spec?.Definition.EntryClass ?? mvuApps.FirstOrDefault() ?? "CounterApp";
        var hasCheckout = classes.Any(c => c.Name == "CheckoutService");

        var sb = new StringBuilder();
        if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
            sb.AppendLine("// Auto-generated TalkDSL Swift Executable Entry Point");
        sb.AppendLine("import Foundation");
        sb.AppendLine("#if canImport(SwiftUI)");
        sb.AppendLine("import SwiftUI");
        sb.AppendLine("#endif");
        sb.AppendLine("#if canImport(AppKit)");
        sb.AppendLine("import AppKit");
        sb.AppendLine("#endif");
        sb.AppendLine();
        sb.AppendLine($"let ssAvailableApps: [String] = [{string.Join(", ", mvuApps.Select(a => $"\"{a}\""))}]");
        sb.AppendLine();
        sb.AppendLine("func ssCreateMvuApp(_ name: String) -> TalkDSLMVUApp? {");
        sb.AppendLine("    switch name {");
        foreach (var app in mvuApps)
            sb.AppendLine($"    case \"{app}\": return {app}()");
        sb.AppendLine("    default: return nil");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("func ssFindLastButton(_ node: TalkDSLWidget?) -> TalkDSLWidget? {");
        sb.AppendLine("    guard let node else { return nil }");
        sb.AppendLine("    var found: TalkDSLWidget? = node.kind == \"Button\" ? node : nil");
        sb.AppendLine("    for child in node.children {");
        sb.AppendLine("        if let b = ssFindLastButton(child) { found = b }");
        sb.AppendLine("    }");
        sb.AppendLine("    return found");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("func ssRunSmokeTest(_ appName: String) {");
        sb.AppendLine("    if let app = ssCreateMvuApp(appName) {");
        sb.AppendLine("        var (model, _) = TalkDSLTransition.unwrap(app.initModel())");
        sb.AppendLine("        let dispatch: (Any?) -> Any? = { msg in");
        sb.AppendLine("            let (nextModel, _) = TalkDSLTransition.unwrap(app.update(msg, model: model))");
        sb.AppendLine("            model = nextModel");
        sb.AppendLine("            return nil");
        sb.AppendLine("        }");
        sb.AppendLine("        let tree = app.view(model, dispatch: dispatch) as? TalkDSLWidget");
        sb.AppendLine("        print(\"[Swift:\\(appName)] init=\\(ssAsString(model)) root=\\(ssAsString(tree))\")");
        sb.AppendLine("        if let btn = ssFindLastButton(tree) {");
        sb.AppendLine("            _ = ssCallBlock(btn.props[\"onTap\"] ?? nil)");
        sb.AppendLine("            print(\"[Swift:\\(appName)] after tap=\\(ssAsString(model))\")");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        if (hasCheckout)
        {
            sb.AppendLine("    let checkout = CheckoutService()");
            sb.AppendLine("    let receipt = checkout.processOrderAmount(100, taxRate: 0.08, userId: \"swift-user\")");
            sb.AppendLine("    let sealed = checkout.sealSessionToken(\"tok-123\")");
            sb.AppendLine("    print(\"[Swift:CheckoutService] total=\\(ssAsString(checkout.lastTotal)) receipt=\\(ssAsString(receipt)) sealed=\\(ssAsString(sealed))\")");
        }
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("let cliArgs = Array(CommandLine.arguments.dropFirst())");
        sb.AppendLine($"let selectedApp = cliArgs.first(where: {{ !$0.hasPrefix(\"--\") }}) ?? \"{entryClass}\"");
        sb.AppendLine("let smokeTest = cliArgs.contains(\"--smoke-test\") || cliArgs.contains(\"--headless\")");
        sb.AppendLine();
        sb.AppendLine("if smokeTest || ssCreateMvuApp(selectedApp) == nil {");
        sb.AppendLine("    ssRunSmokeTest(selectedApp)");
        sb.AppendLine("} else {");
        sb.AppendLine("#if canImport(AppKit) && canImport(SwiftUI)");
        sb.AppendLine("    struct TalkDSLLauncherView: View {");
        sb.AppendLine("        @State private var currentName: String");
        sb.AppendLine("        init(initial: String) { _currentName = State(initialValue: initial) }");
        sb.AppendLine("        var body: some View {");
        sb.AppendLine("            Group {");
        sb.AppendLine("                if let app = ssCreateMvuApp(currentName) {");
        sb.AppendLine("                    TalkDSLMVUHostView(app: app).id(currentName)");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("            .frame(minWidth: 960, minHeight: 640)");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    final class TalkDSLAppDelegate: NSObject, NSApplicationDelegate {");
        sb.AppendLine("        var window: NSWindow?");
        sb.AppendLine("        func applicationDidFinishLaunching(_ notification: Notification) {");
        sb.AppendLine("            let win = NSWindow(");
        sb.AppendLine("                contentRect: NSRect(x: 0, y: 0, width: 1100, height: 760),");
        sb.AppendLine("                styleMask: [.titled, .closable, .miniaturizable, .resizable],");
        sb.AppendLine("                backing: .buffered,");
        sb.AppendLine("                defer: false)");
        sb.AppendLine($"            win.title = \"{projectName} — Native SwiftUI (\\(selectedApp))\"");
        sb.AppendLine("            win.contentView = NSHostingView(rootView: TalkDSLLauncherView(initial: selectedApp))");
        sb.AppendLine("            win.center()");
        sb.AppendLine("            win.makeKeyAndOrderFront(nil)");
        sb.AppendLine("            self.window = win");
        sb.AppendLine("            NSApp.activate(ignoringOtherApps: true)");
        sb.AppendLine("        }");
        sb.AppendLine("        func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    let app = NSApplication.shared");
        sb.AppendLine("    let delegate = TalkDSLAppDelegate()");
        sb.AppendLine("    app.setActivationPolicy(.regular)");
        sb.AppendLine("    app.delegate = delegate");
        sb.AppendLine("    app.run()");
        sb.AppendLine("#else");
        sb.AppendLine("    ssRunSmokeTest(selectedApp)");
        sb.AppendLine("#endif");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string ResolveRelativeLibPath(string rawPath, string? projectRoot, string? outputDir)
    {
        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(outputDir))
            return rawPath;
        var fullLib = Path.GetFullPath(Path.Combine(projectRoot, rawPath));
        return Path.GetRelativePath(outputDir, fullLib).Replace('\\', '/');
    }

    private static bool IsMvuSubclass(IReadOnlyList<ClassNode> classes, ClassNode cls)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { cls.Name };
        var current = cls.SuperclassName;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (current == "SmalltalkMVUApp") return true;
            if (!visited.Add(current)) return false;
            current = classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return false;
    }

    private static HashSet<string> CollectAllInstanceVariables(IReadOnlyList<ClassNode> classes, ClassNode cls)
    {
        var ivars = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = cls;
        while (current is not null && visited.Add(current.Name))
        {
            foreach (var v in current.InstanceVariables)
                ivars.Add(v);
            current = classes.FirstOrDefault(c => c.Name == current.SuperclassName);
        }
        return ivars;
    }

    private static bool NeedsOverride(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ClassNode cls,
        MethodNode method)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { cls.Name };
        var current = cls.SuperclassName;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (current == "SmalltalkMVUApp" && !method.IsClassSide &&
                method.Selector is "init" or "update:model:" or "view:dispatch:" or "subscriptions:")
                return true;

            if (current is "ComputationBuilder" or "OptionBuilder" or "ResultBuilder" or "ListBuilder" &&
                !method.IsClassSide &&
                method.Selector is "bind:do:" or "return:" or "returnFrom:" or "zero" or "yield:" or "yieldFrom:" or "combine:with:" or "for:do:" or "merge:with:do:")
                return true;

            if (!visited.Add(current))
                break;

            if (methods.Any(m =>
                m.ClassName == current &&
                m.IsClassSide == method.IsClassSide &&
                m.Selector == method.Selector &&
                m.Parameters.Count == method.Parameters.Count &&
                m.Platform is TargetPlatform.Shared or TargetPlatform.iOS or TargetPlatform.macOS))
                return true;

            current = classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return false;
    }

    private static string MapUnarySelectorToSwift(string selector)
        => selector == "init" ? "initModel" : EscapeSwiftIdent(selector);

    private static string BuildSwiftSignature(MethodNode m)
    {
        if (m.Parameters.Count == 0)
            return $"{MapUnarySelectorToSwift(m.Selector)}()";

        var parts = m.Selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
        var sigParts = new List<string>();
        for (int i = 0; i < parts.Length && i < m.Parameters.Count; i++)
        {
            var paramName = EscapeSwiftIdent(m.Parameters[i]);
            if (i == 0)
            {
                sigParts.Add($"_ {paramName}: Any?");
            }
            else
            {
                var label = EscapeSwiftIdent(parts[i]);
                sigParts.Add(label == paramName
                    ? $"{paramName}: Any?"
                    : $"{label} {paramName}: Any?");
            }
        }
        var baseName = EscapeSwiftIdent(parts[0]);
        return $"{baseName}({string.Join(", ", sigParts)})";
    }

    private static string EscapeSwiftIdent(string name)
        => SwiftKeywords.Contains(name) ? $"`{name}`" : name;

    /// <summary>The whole Swift runtime, before unused widget renderers are pruned for a particular app.</summary>
    public static string FullRuntimeSource()
    {
        var sb = new StringBuilder();
        EmitSwiftRuntime(sb);
        return sb.ToString();
    }

    private static void EmitSwiftRuntime(StringBuilder sb)
    {
        sb.AppendLine("""
// MARK: - TalkDSL Swift Runtime

public struct TalkDSLSymbol: Hashable, CustomStringConvertible {
    public let name: String
    public init(_ name: String) { self.name = name }
    public var description: String { "#\(name)" }
}

/// A Smalltalk class used as a value, so `page new` can construct it.
public final class TalkDSLClassRef {
    public let name: String
    public let create: () -> Any?
    public init(_ name: String, _ create: @escaping () -> Any?) {
        self.name = name
        self.create = create
    }
}

public func ssNew(_ target: Any?) -> Any? {
    (target as? TalkDSLClassRef)?.create()
}

public func ssIsEmpty(_ value: Any?) -> Bool {
    if value == nil { return true }
    if let s = value as? String { return s.isEmpty }
    if let a = value as? [Any?] { return a.isEmpty }
    if let d = value as? [String: Any?] { return d.isEmpty }
    return false
}

public func ssSend(_ target: Any?, _ name: String, _ args: Any?...) -> Any? {
    // No reflective dispatch. Emitters must lower app sends to direct calls.
    if name == "new" { return ssNew(target) }
    if name == "isEmpty" && args.isEmpty { return ssIsEmpty(target) }
    if let w = target as? TalkDSLWidget {
        if args.isEmpty {
            w.props[name] = true
        } else if args.count == 1 {
            w.props[name] = args[0]
        }
        return w
    }
    guard let app = target as? TalkDSLMVUApp else {
        preconditionFailure("ssSend(\"\(name)\") requires a direct call — reflection is not allowed")
    }
    switch name {
    case "initModel": return app.initModel()
    case "update": return app.update(args.count > 0 ? args[0] : nil, model: args.count > 1 ? args[1] : nil)
    case "view": return app.view(args.count > 0 ? args[0] : nil, dispatch: args.count > 1 ? args[1] : nil)
    case "subscriptions": return app.subscriptions(args.count > 0 ? args[0] : nil)
    default:
        preconditionFailure("ssSend(\"\(name)\") requires a direct call — reflection is not allowed")
    }
}

open class TalkDSLObject: NSObject {
    public override init() { super.init() }
    open func yourself() -> Any? { return self }
}

open class TalkDSLMVUApp: TalkDSLObject, ObservableObject {
    public override init() { super.init() }
    open func initModel() -> Any? { return ssDict([]) }
    open func update(_ msg: Any?, model: Any?) -> Any? { return model }
    open func view(_ model: Any?, dispatch: Any?) -> Any? { return TalkDSLWidget("VerticalStack") }
    open func subscriptions(_ model: Any?) -> Any? { return TalkDSLSub.none }
}

public final class TalkDSLWidget: CustomStringConvertible {
    public let kind: String
    public var props: [String: Any?] = [:]
    public var children: [TalkDSLWidget] = []

    public init(_ kind: String) { self.kind = kind }

    public var description: String {
        "a \(kind)(children: \(children.count))"
    }
}

public func ssWidgetProp(_ target: Any?, _ key: String, _ value: Any?) -> Any? {
    if let w = target as? TalkDSLWidget {
        w.props[key] = value
        return w
    }
    return target
}

public func ssWidgetFlag(_ target: Any?, _ flag: String) -> Any? {
    if let w = target as? TalkDSLWidget {
        w.props[flag] = true
        return w
    }
    return target
}

public func ssWidgetAdd(_ target: Any?, _ child: Any?) -> Any? {
    if let w = target as? TalkDSLWidget, let c = child as? TalkDSLWidget {
        w.children.append(c)
        return w
    }
    return target
}

public func ssWidgetSetChild(_ target: Any?, _ index: Int, _ child: Any?) -> Any? {
    if let w = target as? TalkDSLWidget, let c = child as? TalkDSLWidget {
        while w.children.count <= index {
            w.children.append(TalkDSLWidget(""))
        }
        w.children[index] = c
        return w
    }
    return target
}

public func ssDict(_ pairs: [(Any?, Any?)]) -> [String: Any?] {
    var result: [String: Any?] = [:]
    for (k, v) in pairs {
        result[ssKeyString(k)] = v
    }
    return result
}

public func ssKeyString(_ key: Any?) -> String {
    if let sym = key as? TalkDSLSymbol { return sym.name }
    if let str = key as? String { return str }
    return ssAsString(key)
}

public func ssAt(_ collection: Any?, _ key: Any?) -> Any? {
    if let dict = collection as? [String: Any?] {
        return dict[ssKeyString(key)] ?? nil
    }
    if let arr = collection as? [Any?] {
        let idx = ssInt(key) - 1
        if idx >= 0 && idx < arr.count { return arr[idx] }
    }
    return nil
}

public func ssAtPutImmutable(_ collection: Any?, _ key: Any?, _ value: Any?) -> Any? {
    var copy = (collection as? [String: Any?]) ?? [:]
    copy[ssKeyString(key)] = value
    return copy
}

public func ssAddImmutable(_ collection: Any?, _ item: Any?) -> Any? {
    var copy = (collection as? [Any?]) ?? []
    copy.append(item)
    return copy
}

public func ssRemoveAtImmutable(_ collection: Any?, _ index: Any?) -> Any? {
    var copy = (collection as? [Any?]) ?? []
    let idx = ssInt(index) - 1
    if idx >= 0 && idx < copy.count { copy.remove(at: idx) }
    return copy
}

public func ssSize(_ collection: Any?) -> Int {
    if let arr = collection as? [Any?] { return arr.count }
    if let dict = collection as? [String: Any?] { return dict.count }
    if let str = collection as? String { return str.count }
    return 0
}

public func ssInt(_ value: Any?) -> Int {
    if let i = value as? Int { return i }
    if let d = value as? Double { return Int(d) }
    if let s = value as? String, let i = Int(s) { return i }
    return 0
}

public func ssDouble(_ value: Any?) -> Double {
    if let d = value as? Double { return d }
    if let i = value as? Int { return Double(i) }
    if let s = value as? String, let d = Double(s) { return d }
    return 0.0
}

/// MAUI CornerRadius / RoundRectangle: uniform or "TL,TR,BL,BR".
public func ssCornerShape(_ value: Any?) -> AnyShape {
    let text = ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
        .trimmingCharacters(in: CharacterSet(charactersIn: "'\""))
    let parts = text.split(whereSeparator: { $0 == "," || $0 == " " })
        .compactMap { Double($0.trimmingCharacters(in: .whitespaces)) }
    if parts.count >= 4 {
        let shape = UnevenRoundedRectangle(
            topLeadingRadius: parts[0],
            bottomLeadingRadius: parts[2],
            bottomTrailingRadius: parts[3],
            topTrailingRadius: parts[1],
            style: .continuous)
        return AnyShape(shape)
    }
    let r = parts.first ?? ssDouble(value)
    return AnyShape(RoundedRectangle(cornerRadius: CGFloat(r), style: .continuous))
}

public func ssBool(_ value: Any?) -> Bool {
    if let b = value as? Bool { return b }
    return false
}

/// HOST_PARITY: ScreenMetrics — host writes window / device size before view.
enum TalkDSLScreen {
    static var width: Int = 1024
    static var height: Int = 768
    static var orientation: String = "landscape"
    static var sizeClass: String = "expanded"
    static var platform: String = "iOS"
}

private struct FocusEventBridge: View {
    let field: AnyView
    let onFocus: Any?
    let onBlur: Any?
    @FocusState private var focused: Bool
    var body: some View {
        field
            .focused($focused)
            .onChange(of: focused) { now in
                if now { _ = ssCallBlock(onFocus) }
                else { _ = ssCallBlock(onBlur) }
            }
    }
}

public func ssAsString(_ value: Any?) -> String {
    guard let v = value else { return "nil" }
    if let s = v as? String { return s }
    // Live `StSymbol asString` returns the bare name — not `#name` (description).
    if let sym = v as? TalkDSLSymbol { return sym.name }
    if let i = v as? Int { return String(i) }
    if let d = v as? Double {
        if d.isFinite, d.rounded() == d { return String(Int(d)) }
        return String(d)
    }
    if let b = v as? Bool { return b ? "true" : "false" }
    return String(describing: v)
}

/// BugSweeper timer label "m:ss" → next second (capped at 99:59).
public func ssBugTimerNextSecond(_ value: Any?) -> String {
    let raw = ssAsString(value)
    let parts = raw.split(separator: ":", omittingEmptySubsequences: false).map(String.init)
    var total = 0
    if parts.count == 2, let m = Int(parts[0]), let s = Int(parts[1]) {
        total = m * 60 + s
    }
    total = min(total + 1, 99 * 60 + 59)
    return "\(total / 60):\(String(format: "%02d", total % 60))"
}

public func ssAsLowercase(_ value: Any?) -> String { ssAsString(value).lowercased() }
/// Interpreter parity: Math.Round (half to even) / Floor / Ceiling / Abs / Sqrt on doubles.
public func ssNumRounded(_ value: Any?) -> Double { ssDouble(value).rounded(.toNearestOrEven) }
public func ssNumTruncated(_ value: Any?) -> Double { ssDouble(value).rounded(.towardZero) }
public func ssNumFloor(_ value: Any?) -> Double { ssDouble(value).rounded(.down) }
public func ssNumCeiling(_ value: Any?) -> Double { ssDouble(value).rounded(.up) }
public func ssNumAbs(_ value: Any?) -> Double { abs(ssDouble(value)) }
public func ssNumNegated(_ value: Any?) -> Double { -ssDouble(value) }
public func ssNumSqrt(_ value: Any?) -> Double { ssDouble(value).squareRoot() }

public func ssTryParseFloat(_ value: Any?) -> Double? {
    Double(ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines))
}

/// MAUI StringFormat '{0:F1}'.
public func ssAsFixed1(_ value: Any?) -> String {
    String(format: "%.1f", ssDouble(value))
}

/// MAUI StringFormat '{0:F2}'.
public func ssAsFixed2(_ value: Any?) -> String {
    String(format: "%.2f", ssDouble(value))
}

public func ssAsFixed4(_ value: Any?) -> String {
    String(format: "%.4f", ssDouble(value))
}

public func ssAsScientific7(_ value: Any?) -> String {
    String(format: "%.7E", ssDouble(value))
}

public func ssAsGrouped0(_ value: Any?) -> String {
    let f = NumberFormatter()
    f.locale = Locale(identifier: "en_US")
    f.numberStyle = .decimal
    f.maximumFractionDigits = 0
    return f.string(from: NSNumber(value: ssDouble(value))) ?? "0"
}

public func ssAsCheckInTime(_ value: Any?) -> String {
    let raw = ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
    if raw.isEmpty { return raw }
    let formats = ["HH:mm:ss", "HH:mm", "H:mm:ss", "h:mm:ss a", "h:mm a"]
    let parser = DateFormatter()
    parser.locale = Locale(identifier: "en_US_POSIX")
    var parsed: Date? = nil
    for format in formats {
        parser.dateFormat = format
        if let date = parser.date(from: raw) {
            parsed = date
            break
        }
    }
    guard let date = parsed else { return raw }
    let out = DateFormatter()
    out.locale = Locale(identifier: "en_US_POSIX")
    out.dateFormat = "HH:mm a"
    return out.string(from: date)
}

public func ssAsServiceIcon(_ value: Any?) -> String {
    switch ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines) {
    case "Airport shuttle": return "ic_airport_shutle.png"
    case "Bath", "Shared bath": return "ic_bath.png"
    case "Breakfast": return "ic_breakfast.png"
    case "Elevator": return "ic_elevator.png"
    case "Free Wi-fi", "Free Wi-Fi": return "ic_wifi.png"
    case "Green": return "ic_green.png"
    case "Air conditioning": return "ic_air_conditioning.png"
    case "Fitness centre": return "ic_fitness_centre.png"
    case "Dryer": return "ic_dryer.png"
    case "Indoor fireplace": return "ic_indoor_fireplace.png"
    case "Gym": return "ic_gym.png"
    case "Hot tub", "Jacuzzi": return "ic_hot_tub.png"
    case "Laptop workspace", "Work Table": return "ic_table.png"
    case "Parking": return "ic_parking.png"
    case "Swimming pool", "Pool": return "ic_pool.png"
    case "TV": return "ic_tv.png"
    case "Wheelchair accessible": return "ic_wheelchair_accessible.png"
    default: return "ic_green.png"
    }
}

public func ssAsTimeSpanC(_ value: Any?) -> String {
    let raw = ssAsString(value)
    if let span = TimeInterval(raw) {
        return ssFormatTimeSpanC(span)
    }
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "h:mm:ss a"
    if let date = f.date(from: raw) {
        let cal = Calendar(identifier: .gregorian)
        let comps = cal.dateComponents([.hour, .minute, .second], from: date)
        let seconds = Double((comps.hour ?? 0) * 3600 + (comps.minute ?? 0) * 60 + (comps.second ?? 0))
        return ssFormatTimeSpanC(seconds)
    }
    return "00:00:00"
}

private func ssFormatTimeSpanC(_ seconds: Double) -> String {
    let total = Int(seconds.rounded(.towardZero))
    let sign = total < 0 ? "-" : ""
    let abs = total < 0 ? -total : total
    let h = abs / 3600
    let m = (abs % 3600) / 60
    let s = abs % 60
    return String(format: "%@%02d:%02d:%02d", sign, h, m, s)
}

public func ssAsIntToBool(_ value: Any?) -> Bool {
    ssInt(value) != 0
}

public func ssCurrentUiCultureNativeName(_ value: Any?) -> String {
    let id = Locale.current.identifier
    return Locale.current.localizedString(forIdentifier: id) ?? id
}

public func ssCurrentUiLanguage(_ value: Any?) -> String {
    let id = Locale.preferredLanguages.first ?? Locale.current.identifier
    return String(id.split(whereSeparator: { $0 == "-" || $0 == "_" }).first ?? "en").lowercased()
}

public func ssCurrentPlatform(_ value: Any?) -> String {
    #if os(iOS)
    return "ios"
    #elseif os(macOS)
    return "macos"
    #else
    return "linux"
    #endif
}

public func ssCurrentIdiom(_ value: Any?) -> String {
    #if os(iOS)
    return "phone"
    #else
    return "desktop"
    #endif
}

public func ssNowDateTimeDisplay(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateStyle = .short
    f.timeStyle = .medium
    return f.string(from: Date())
}

public func ssNowUnixSeconds(_ value: Any?) -> Int {
    Int(Date().timeIntervalSince1970)
}

public func ssParseJson(_ value: Any?) -> Any? {
    guard let data = ssAsString(value).data(using: .utf8),
          let object = try? JSONSerialization.jsonObject(with: data, options: [.fragmentsAllowed]) else { return nil }
    return ssNormalizeJson(object)
}

func ssNormalizeJson(_ value: Any) -> Any? {
    if value is NSNull { return nil }
    if let dict = value as? [String: Any] {
        var out: [String: Any?] = [:]
        for (key, item) in dict { out[key] = .some(ssNormalizeJson(item)) }
        return out
    }
    if let array = value as? [Any] { return array.map { ssNormalizeJson($0) } }
    if let text = value as? String { return text }
    if let number = value as? NSNumber {
        if CFGetTypeID(number) == CFBooleanGetTypeID() { return number.boolValue }
        return CFNumberIsFloatType(number) ? number.doubleValue : number.intValue
    }
    return value
}

public func ssNowDateTimeTicks(_ value: Any?) -> Int {
    Int(Date().timeIntervalSinceReferenceDate * 10_000_000) + 621_355_968_000_000_000
}

public func ssNowMonthName(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "MMMM"
    return f.string(from: Date())
}

public func ssNowLongDate(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "EEEE, MMMM d, yyyy"
    return f.string(from: Date())
}

/// MAUI StringFormat '{0:P0}' (e.g. 0.5 → "50%").
public func ssAsPercent0(_ value: Any?) -> String {
    let pct = Int((ssDouble(value) * 100.0).rounded())
    return "\(pct)%"
}

/// ControlGallery NamedColor — FlyoutPageDemo seed.
public func ssMauiNamedColors() -> [Any?] {
    func color(_ name: String, _ hex: String, _ r: Double, _ g: Double, _ b: Double, _ h: Double, _ s: Double, _ l: Double) -> Any? {
        ssDict([
            (TalkDSLSymbol("name"), name),
            (TalkDSLSymbol("hex"), hex),
            (TalkDSLSymbol("color"), hex),
            (TalkDSLSymbol("red"), r),
            (TalkDSLSymbol("green"), g),
            (TalkDSLSymbol("blue"), b),
            (TalkDSLSymbol("hue"), h),
            (TalkDSLSymbol("saturation"), s),
            (TalkDSLSymbol("luminosity"), l),
        ])
    }
    return [
        color("Aqua", "#00FFFF", 0, 1, 1, 0.5, 1, 0.5),
        color("Black", "#000000", 0, 0, 0, 0, 0, 0),
        color("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
        color("Fuchsia", "#FF00FF", 1, 0, 1, 5.0 / 6.0, 1, 0.5),
        color("Gray", "#808080", 0.5, 0.5, 0.5, 0, 0, 0.5),
        color("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
        color("Lime", "#00FF00", 0, 1, 0, 1.0 / 3.0, 1, 0.5),
        color("Maroon", "#800000", 0.5, 0, 0, 0, 1, 0.25),
        color("Navy", "#000080", 0, 0, 0.5, 2.0 / 3.0, 1, 0.25),
        color("Olive", "#808000", 0.5, 0.5, 0, 1.0 / 6.0, 1, 0.25),
        color("Purple", "#800080", 0.5, 0, 0.5, 5.0 / 6.0, 1, 0.25),
        color("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
        color("Silver", "#C0C0C0", 0.75, 0.75, 0.75, 0, 0, 0.75),
        color("Teal", "#008080", 0, 0.5, 0.5, 0.5, 1, 0.25),
        color("White", "#FFFFFF", 1, 1, 1, 0, 0, 1),
        color("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
    ]
}

/// ControlGallery TabbedPageDemo ItemsSource (Red/Green/Blue/Yellow).
public func ssMauiTabbedNamedColors() -> [Any?] {
    func color(_ name: String, _ hex: String, _ r: Double, _ g: Double, _ b: Double, _ h: Double, _ s: Double, _ l: Double) -> Any? {
        ssDict([
            (TalkDSLSymbol("name"), name),
            (TalkDSLSymbol("hex"), hex),
            (TalkDSLSymbol("color"), hex),
            (TalkDSLSymbol("red"), r),
            (TalkDSLSymbol("green"), g),
            (TalkDSLSymbol("blue"), b),
            (TalkDSLSymbol("hue"), h),
            (TalkDSLSymbol("saturation"), s),
            (TalkDSLSymbol("luminosity"), l),
        ])
    }
    return [
        color("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
        color("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
        color("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
        color("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
    ]
}

/// DataBindingDemos NamedColor.All — MAUI Colors fields, friendly names.
public func ssMauiNamedColorCatalog() -> [Any?] {
    var rows: [Any?] = []
    for entry in ssMauiNamedColorPalette {
        let r = Double(entry.1) / 255.0
        let g = Double(entry.2) / 255.0
        let b = Double(entry.3) / 255.0
        let hsl = ssRgbToHsl(r, g, b)
        let hex = String(format: "#%02X%02X%02X", entry.1, entry.2, entry.3)
        var friendly = ""
        for (i, ch) in entry.0.enumerated() {
            if i != 0 && ch.isUppercase { friendly.append(" ") }
            friendly.append(ch)
        }
        rows.append(ssDict([
            (TalkDSLSymbol("name"), entry.0),
            (TalkDSLSymbol("friendlyName"), friendly),
            (TalkDSLSymbol("hex"), hex),
            (TalkDSLSymbol("color"), hex),
            (TalkDSLSymbol("red"), r),
            (TalkDSLSymbol("green"), g),
            (TalkDSLSymbol("blue"), b),
            (TalkDSLSymbol("hue"), hsl.0),
            (TalkDSLSymbol("saturation"), hsl.1),
            (TalkDSLSymbol("luminosity"), hsl.2),
        ]))
    }
    return rows
}

/// ControlGallery AnimalData.All — CarouselView / CollectionView seed.
public func ssMauiAnimals() -> [Any?] {
    func animal(_ name: String, _ location: String, _ image: String, _ details: String) -> Any? {
        ssDict([
            (TalkDSLSymbol("name"), name),
            (TalkDSLSymbol("location"), location),
            (TalkDSLSymbol("image"), image),
            (TalkDSLSymbol("details"), details)
        ])
    }
    return [
        animal("Monkey", "Africa, Asia & the Americas", "monkey.png", "There are more than 260 species of monkeys. Old World monkeys live in Africa and Asia, and New World monkeys from southern Mexico to South America."),
        animal("Gorilla", "Central Africa", "gorilla.png", "Gorillas are the largest living primates. They live in family groups led by a dominant adult male, known as a silverback."),
        animal("Orangutan", "Borneo & Sumatra", "orangutan.png", "Orangutans spend most of their lives in trees, more than any other great ape. Their name comes from Malay words meaning \"person of the forest\"."),
        animal("Lion", "Africa & India", "lion.png", "Lions live in social groups called prides. A lion's roar can be heard up to 8 kilometers away."),
        animal("Tiger", "Asia", "tiger.png", "Tigers are the largest living cat species. Like fingerprints, no two tigers have the same pattern of stripes."),
        animal("Elephant", "Africa & Asia", "elephant.png", "Elephants are the largest living land animals. They use their trunks to breathe, smell, drink, and pick things up."),
        animal("Giraffe", "Africa", "giraffe.png", "Giraffes are the tallest living land animals. Despite their long necks, they have seven neck vertebrae, the same number as humans."),
        animal("Zebra", "Africa", "zebra.png", "Every zebra has its own pattern of black and white stripes. Zebras live in herds and often graze alongside wildebeest."),
        animal("Giant panda", "China", "panda.png", "Giant pandas eat almost nothing but bamboo, and can spend more than 12 hours a day eating it."),
        animal("Koala", "Australia", "koala.png", "Koalas feed almost entirely on eucalyptus leaves, and sleep for up to 20 hours a day."),
        animal("Polar bear", "The Arctic", "polar_bear.png", "Polar bears have black skin under their thick, translucent fur. They mainly hunt seals from the sea ice."),
        animal("Penguin", "Southern Hemisphere", "penguin.png", "Penguins can't fly, but their flippers make them excellent swimmers. Almost all species live in the Southern Hemisphere."),
        animal("Kangaroo", "Australia", "kangaroo.png", "Kangaroos are marsupials that carry their young, called joeys, in a pouch. They move by hopping on their powerful hind legs."),
        animal("Sloth", "Central & South America", "sloth.png", "Sloths spend most of their lives hanging upside down in trees. They move so slowly that algae can grow in their fur."),
        animal("Flamingo", "Africa, Asia, Europe & the Americas", "flamingo.png", "Flamingos get their pink color from pigments in the algae and shrimp they eat. They often rest standing on one leg."),
        animal("Red fox", "Northern Hemisphere & Australia", "fox.png", "The red fox has the widest range of any wild carnivore. It lives across Europe, Asia, North America, and North Africa, and was introduced to Australia.")
    ]
}

/// ControlGallery SearchBarDemoPage — curated MAUI property name search (Live parity).
public func ssSearchMauiProperties(_ value: Any?) -> String {
    let q = ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
    if q.isEmpty { return "No .NET MAUI properties with the name of  were found" }
    let catalog: [(String, String, String)] = [
        ("VisualElement", "Margin", "Thickness"),
        ("View", "Margin", "Thickness"),
        ("BoxView", "Color", "Color"),
        ("CheckBox", "Color", "Color"),
        ("Spinner", "Color", "Color"),
        ("ActivityIndicator", "Color", "Color"),
        ("Label", "TextColor", "Color"),
        ("Button", "TextColor", "Color"),
        ("Entry", "TextColor", "Color"),
        ("Frame", "BorderColor", "Color"),
        ("ProgressBar", "ProgressColor", "Color")
    ]
    let hits = catalog.filter { $0.1 == q }
    if hits.isEmpty { return "No .NET MAUI properties with the name of \(q) were found" }
    var s = "The "
    for (i, hit) in hits.enumerated() {
        s += "\(hit.0) type defines a property named \(q) of type \(hit.2)"
        if i < hits.count - 1 { s += "; and the " }
    }
    s += "."
    return s
}

public func ssAsCurrency(_ value: Any?) -> String {
    let n = ssDouble(value)
    let fmt = NumberFormatter()
    fmt.numberStyle = .currency
    fmt.locale = Locale(identifier: "en_US")
    return fmt.string(from: NSNumber(value: n)) ?? "$0.00"
}

public func ssDoubleToIntRatio(_ value: Any?, _ ratio: Any?) -> Int {
    Int((ssDouble(value) * ssDouble(ratio)).rounded())
}

private let ssMauiNamedColorPalette: [(String, Int, Int, Int)] = [
    ("AliceBlue", 240, 248, 255),
    ("AntiqueWhite", 250, 235, 215),
    ("Aqua", 0, 255, 255),
    ("Aquamarine", 127, 255, 212),
    ("Azure", 240, 255, 255),
    ("Beige", 245, 245, 220),
    ("Bisque", 255, 228, 196),
    ("Black", 0, 0, 0),
    ("BlanchedAlmond", 255, 235, 205),
    ("Blue", 0, 0, 255),
    ("BlueViolet", 138, 43, 226),
    ("Brown", 165, 42, 42),
    ("BurlyWood", 222, 184, 135),
    ("CadetBlue", 95, 158, 160),
    ("Chartreuse", 127, 255, 0),
    ("Chocolate", 210, 105, 30),
    ("Coral", 255, 127, 80),
    ("CornflowerBlue", 100, 149, 237),
    ("Cornsilk", 255, 248, 220),
    ("Crimson", 220, 20, 60),
    ("Cyan", 0, 255, 255),
    ("DarkBlue", 0, 0, 139),
    ("DarkCyan", 0, 139, 139),
    ("DarkGoldenrod", 184, 134, 11),
    ("DarkGray", 169, 169, 169),
    ("DarkGreen", 0, 100, 0),
    ("DarkGrey", 169, 169, 169),
    ("DarkKhaki", 189, 183, 107),
    ("DarkMagenta", 139, 0, 139),
    ("DarkOliveGreen", 85, 107, 47),
    ("DarkOrange", 255, 140, 0),
    ("DarkOrchid", 153, 50, 204),
    ("DarkRed", 139, 0, 0),
    ("DarkSalmon", 233, 150, 122),
    ("DarkSeaGreen", 143, 188, 143),
    ("DarkSlateBlue", 72, 61, 139),
    ("DarkSlateGray", 47, 79, 79),
    ("DarkSlateGrey", 47, 79, 79),
    ("DarkTurquoise", 0, 206, 209),
    ("DarkViolet", 148, 0, 211),
    ("DeepPink", 255, 20, 147),
    ("DeepSkyBlue", 0, 191, 255),
    ("DimGray", 105, 105, 105),
    ("DimGrey", 105, 105, 105),
    ("DodgerBlue", 30, 144, 255),
    ("Firebrick", 178, 34, 34),
    ("FloralWhite", 255, 250, 240),
    ("ForestGreen", 34, 139, 34),
    ("Fuchsia", 255, 0, 255),
    ("Gainsboro", 220, 220, 220),
    ("GhostWhite", 248, 248, 255),
    ("Gold", 255, 215, 0),
    ("Goldenrod", 218, 165, 32),
    ("Gray", 128, 128, 128),
    ("Green", 0, 128, 0),
    ("GreenYellow", 173, 255, 47),
    ("Grey", 128, 128, 128),
    ("Honeydew", 240, 255, 240),
    ("HotPink", 255, 105, 180),
    ("IndianRed", 205, 92, 92),
    ("Indigo", 75, 0, 130),
    ("Ivory", 255, 255, 240),
    ("Khaki", 240, 230, 140),
    ("Lavender", 230, 230, 250),
    ("LavenderBlush", 255, 240, 245),
    ("LawnGreen", 124, 252, 0),
    ("LemonChiffon", 255, 250, 205),
    ("LightBlue", 173, 216, 230),
    ("LightCoral", 240, 128, 128),
    ("LightCyan", 224, 255, 255),
    ("LightGoldenrodYellow", 250, 250, 210),
    ("LightGray", 211, 211, 211),
    ("LightGreen", 144, 238, 144),
    ("LightGrey", 211, 211, 211),
    ("LightPink", 255, 182, 193),
    ("LightSalmon", 255, 160, 122),
    ("LightSeaGreen", 32, 178, 170),
    ("LightSkyBlue", 135, 206, 250),
    ("LightSlateGray", 119, 136, 153),
    ("LightSlateGrey", 119, 136, 153),
    ("LightSteelBlue", 176, 196, 222),
    ("LightYellow", 255, 255, 224),
    ("Lime", 0, 255, 0),
    ("LimeGreen", 50, 205, 50),
    ("Linen", 250, 240, 230),
    ("Magenta", 255, 0, 255),
    ("Maroon", 128, 0, 0),
    ("MediumAquamarine", 102, 205, 170),
    ("MediumBlue", 0, 0, 205),
    ("MediumOrchid", 186, 85, 211),
    ("MediumPurple", 147, 112, 216),
    ("MediumSeaGreen", 60, 179, 113),
    ("MediumSlateBlue", 123, 104, 238),
    ("MediumSpringGreen", 0, 250, 154),
    ("MediumTurquoise", 72, 209, 204),
    ("MediumVioletRed", 199, 21, 133),
    ("MidnightBlue", 25, 25, 112),
    ("MintCream", 245, 255, 250),
    ("MistyRose", 255, 228, 225),
    ("Moccasin", 255, 228, 181),
    ("NavajoWhite", 255, 222, 173),
    ("Navy", 0, 0, 128),
    ("OldLace", 253, 245, 230),
    ("Olive", 128, 128, 0),
    ("OliveDrab", 107, 142, 35),
    ("Orange", 255, 165, 0),
    ("OrangeRed", 255, 69, 0),
    ("Orchid", 218, 112, 214),
    ("PaleGoldenrod", 238, 232, 170),
    ("PaleGreen", 152, 251, 152),
    ("PaleTurquoise", 175, 238, 238),
    ("PaleVioletRed", 216, 112, 147),
    ("PapayaWhip", 255, 239, 213),
    ("PeachPuff", 255, 218, 185),
    ("Peru", 205, 133, 63),
    ("Pink", 255, 192, 203),
    ("Plum", 221, 160, 221),
    ("PowderBlue", 176, 224, 230),
    ("Purple", 128, 0, 128),
    ("Red", 255, 0, 0),
    ("RosyBrown", 188, 143, 143),
    ("RoyalBlue", 65, 105, 225),
    ("SaddleBrown", 139, 69, 19),
    ("Salmon", 250, 128, 114),
    ("SandyBrown", 244, 164, 96),
    ("SeaGreen", 46, 139, 87),
    ("SeaShell", 255, 245, 238),
    ("Sienna", 160, 82, 45),
    ("Silver", 192, 192, 192),
    ("SkyBlue", 135, 206, 235),
    ("SlateBlue", 106, 90, 205),
    ("SlateGray", 112, 128, 144),
    ("SlateGrey", 112, 128, 144),
    ("Snow", 255, 250, 250),
    ("SpringGreen", 0, 255, 127),
    ("SteelBlue", 70, 130, 180),
    ("Tan", 210, 180, 140),
    ("Teal", 0, 128, 128),
    ("Thistle", 216, 191, 216),
    ("Tomato", 255, 99, 71),
    ("Transparent", 0, 0, 0),
    ("Turquoise", 64, 224, 208),
    ("Violet", 238, 130, 238),
    ("Wheat", 245, 222, 179),
    ("White", 255, 255, 255),
    ("WhiteSmoke", 245, 245, 245),
    ("Yellow", 255, 255, 0),
    ("YellowGreen", 154, 205, 50)
]

public func ssAsHex2(_ value: Any?) -> String {
    let n = min(255, max(0, Int(ssDouble(value).rounded())))
    return String(format: "%02X", n)
}

public func ssHexFromHsl(_ hue: Any?, _ saturation: Any?, _ luminosity: Any?) -> String {
    ssColorSeedFromRgb(ssHslToRgb(ssDouble(hue), ssDouble(saturation), ssDouble(luminosity))).hex
}

public func ssHexFromRgb(_ red: Any?, _ green: Any?, _ blue: Any?) -> String {
    ssColorSeedFromRgb((ssDouble(red), ssDouble(green), ssDouble(blue))).hex
}

public func ssHslHue(_ hex: Any?) -> Double { ssColorSeedFromHex(hex).hue }
public func ssHslSaturation(_ hex: Any?) -> Double { ssColorSeedFromHex(hex).saturation }
public func ssHslLuminosity(_ hex: Any?) -> Double { ssColorSeedFromHex(hex).luminosity }
public func ssRgbRed(_ hex: Any?) -> Double { ssColorSeedFromHex(hex).red }
public func ssRgbGreen(_ hex: Any?) -> Double { ssColorSeedFromHex(hex).green }
public func ssRgbBlue(_ hex: Any?) -> Double { ssColorSeedFromHex(hex).blue }
public func ssNearestColorName(_ hex: Any?) -> String { ssColorSeedFromHex(hex).name }

private struct SsColorSeed {
    let hex: String
    let name: String
    let hue: Double
    let saturation: Double
    let luminosity: Double
    let red: Double
    let green: Double
    let blue: Double
}

private func ssColorSeedFromHex(_ hex: Any?) -> SsColorSeed {
    ssColorSeedFromRgb(ssParseHexRgb(ssAsString(hex)))
}

private func ssColorSeedFromRgb(_ rgb: (Double, Double, Double)) -> SsColorSeed {
    let r = min(1, max(0, rgb.0))
    let g = min(1, max(0, rgb.1))
    let b = min(1, max(0, rgb.2))
    let hsl = ssRgbToHsl(r, g, b)
    let hex = String(format: "#%02X%02X%02X", ssByte(r), ssByte(g), ssByte(b))
    return SsColorSeed(hex: hex, name: ssNearestNamedColor(r, g, b), hue: hsl.0, saturation: hsl.1, luminosity: hsl.2, red: r, green: g, blue: b)
}

private func ssByte(_ channel: Double) -> Int {
    Int((min(1, max(0, channel)) * 255.0).rounded())
}

private func ssParseHexRgb(_ raw: String) -> (Double, Double, Double) {
    let key = raw.trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: "'\""))
    for entry in ssMauiNamedColorPalette {
        if entry.0.caseInsensitiveCompare(key) == .orderedSame {
            return (Double(entry.1) / 255.0, Double(entry.2) / 255.0, Double(entry.3) / 255.0)
        }
    }
    var hex = key
    if hex.hasPrefix("#") { hex = String(hex.dropFirst()) }
    if hex.count >= 6,
       let ri = Int(hex.prefix(2), radix: 16),
       let gi = Int(hex.dropFirst(2).prefix(2), radix: 16),
       let bi = Int(hex.dropFirst(4).prefix(2), radix: 16) {
        return (Double(ri) / 255.0, Double(gi) / 255.0, Double(bi) / 255.0)
    }
    return (0, 0, 0)
}

private func ssNearestNamedColor(_ r: Double, _ g: Double, _ b: Double) -> String {
    var shortest = Double.greatestFiniteMagnitude
    var closest = "Black"
    for entry in ssMauiNamedColorPalette {
        let dr = r - Double(entry.1) / 255.0
        let dg = g - Double(entry.2) / 255.0
        let db = b - Double(entry.3) / 255.0
        let distance = (dr * dr + dg * dg + db * db).squareRoot()
        if distance < shortest {
            shortest = distance
            closest = entry.0
        }
    }
    return closest
}

private func ssRgbToHsl(_ r: Double, _ g: Double, _ b: Double) -> (Double, Double, Double) {
    let maxv = max(r, max(g, b))
    let minv = min(r, min(g, b))
    let l = (maxv + minv) / 2.0
    if abs(maxv - minv) < 1e-12 { return (0, 0, l) }
    let delta = maxv - minv
    let s = l > 0.5 ? delta / (2.0 - maxv - minv) : delta / (maxv + minv)
    var h: Double
    if abs(r - maxv) < 1e-12 { h = (g - b) / delta + (g < b ? 6 : 0) }
    else if abs(g - maxv) < 1e-12 { h = (b - r) / delta + 2 }
    else { h = (r - g) / delta + 4 }
    h /= 6.0
    return (h, s, l)
}

private func ssHslToRgb(_ hIn: Double, _ s: Double, _ l: Double) -> (Double, Double, Double) {
    var h = hIn - floor(hIn)
    if s <= 0 { return (l, l, l) }
    func hue(_ p: Double, _ q: Double, _ tIn: Double) -> Double {
        var t = tIn
        if t < 0 { t += 1 }
        if t > 1 { t -= 1 }
        if t < 1.0 / 6.0 { return p + (q - p) * 6.0 * t }
        if t < 1.0 / 2.0 { return q }
        if t < 2.0 / 3.0 { return p + (q - p) * (2.0 / 3.0 - t) * 6.0 }
        return p
    }
    let q = l < 0.5 ? l * (1 + s) : l + s - l * s
    let p = 2 * l - q
    return (hue(p, q, h + 1.0 / 3.0), hue(p, q, h), hue(p, q, h - 1.0 / 3.0))
}

public func ssIncludesSubstring(_ haystack: Any?, _ needle: Any?) -> Bool {
    ssAsString(haystack).contains(ssAsString(needle))
}

public func ssBeginsWith(_ value: Any?, _ prefix: Any?) -> Bool {
    ssAsString(value).hasPrefix(ssAsString(prefix))
}

public func ssEndsWith(_ value: Any?, _ suffix: Any?) -> Bool {
    ssAsString(value).hasSuffix(ssAsString(suffix))
}

public func ssIndexOf(_ collection: Any?, _ needle: Any?) -> Int {
    let list = ssCoerceList(collection)
    let want = ssAsString(needle)
    for (i, item) in list.enumerated() {
        if ssEq(item, needle) || ssAsString(item) == want { return i + 1 }
    }
    return 0
}

public func ssIndexOfSubstring(_ haystack: Any?, _ needle: Any?) -> Int {
    let text = ssAsString(haystack)
    let found = text.range(of: ssAsString(needle))
    guard let found else { return 0 }
    return text.distance(from: text.startIndex, to: found.lowerBound) + 1
}

public func ssTrim(_ value: Any?) -> String {
    ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
}

public func ssJsonEscape(_ value: Any?) -> String {
    var out = ""
    for c in ssAsString(value) {
        switch c {
        case "\\": out += "\\\\"
        case "\"": out += "\\\""
        case "\n": out += "\\n"
        case "\r": out += "\\r"
        case "\t": out += "\\t"
        default: out.append(c)
        }
    }
    return out
}

public func ssJsonField(_ json: Any?, _ field: Any?) -> String {
    let text = ssAsString(json)
    let marker = "\"\(ssAsString(field))\":\""
    guard let range = text.range(of: marker) else { return "" }
    var i = range.upperBound
    var out = ""
    while i < text.endIndex {
        let c = text[i]
        text.formIndex(after: &i)
        if c == "\\" && i < text.endIndex {
            let n = text[i]
            text.formIndex(after: &i)
            switch n {
            case "n": out.append("\n")
            case "r": out.append("\r")
            case "t": out.append("\t")
            case "\"": out.append("\"")
            case "\\": out.append("\\")
            default: out.append(n)
            }
            continue
        }
        if c == "\"" { break }
        out.append(c)
    }
    return out
}

public func ssLocalShortTime(_ value: Any?) -> String {
    let f = DateFormatter()
    f.timeStyle = .short
    f.dateStyle = .none
    return f.string(from: Date())
}

public func ssOsEnv(_ name: Any?) -> String {
    ProcessInfo.processInfo.environment[ssAsString(name)] ?? ""
}

public func ssMauiDefaultDevicePlatform() -> String {
    #if os(iOS)
    return "iOS"
    #elseif os(macOS)
    return "MacCatalyst"
    #else
    return "Android"
    #endif
}

public func ssCopyFromTo(_ value: Any?, _ start: Any?, _ endInclusive: Any?) -> String {
    let text = ssAsString(value)
    let chars = Array(text)
    var from = ssInt(start) - 1
    var to = ssInt(endInclusive)
    if from < 0 { from = 0 }
    if to > chars.count { to = chars.count }
    if to <= from || from >= chars.count { return "" }
    return String(chars[from..<to])
}

public func ssAsUppercase(_ value: Any?) -> String { ssAsString(value).uppercased() }
public func ssNot(_ value: Any?) -> Bool { !ssBool(value) }

public func ssHeadingDateString(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "EEEE, MMM d"
    return f.string(from: Date())
}

public func ssTodayDateString(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US_POSIX")
    f.dateFormat = "yyyy-MM-dd"
    return f.string(from: Date())
}

public func ssNowUniversalSortableString(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US_POSIX")
    f.timeZone = TimeZone(secondsFromGMT: 0)
    f.dateFormat = "yyyy-MM-dd HH:mm:ss'Z'"
    return f.string(from: Date())
}

public func ssOr(_ lhs: Any?, _ rhs: Any?) -> Bool { ssBool(lhs) || ssBool(ssCallBlock(rhs)) }

public func ssAnd(_ lhs: Any?, _ rhs: Any?) -> Bool { ssBool(lhs) && ssBool(ssCallBlock(rhs)) }

public func ssInject(_ collection: Any?, _ initial: Any?, _ fn: Any?) -> Any? {
    var acc = initial
    for item in ssCoerceList(collection) {
        acc = ssCallBlock(fn, acc, item)
    }
    return acc
}

/// MAUI GridItemsLayout Span — chunk a flat list into groups of N.
public func ssInGroupsOf(_ collection: Any?, _ groupSize: Any?) -> [Any?] {
    let n = max(1, ssInt(groupSize))
    let list = ssCoerceList(collection)
    var groups: [Any?] = []
    var i = 0
    while i < list.count {
        var group: [Any?] = []
        var j = i
        while j < list.count && j < i + n {
            group.append(list[j])
            j += 1
        }
        groups.append(group)
        i += n
    }
    return groups
}

public func ssConcat(_ lhs: Any?, _ rhs: Any?) -> String {
    return ssAsString(lhs) + ssAsString(rhs)
}

public func ssAdd(_ lhs: Any?, _ rhs: Any?) -> Any {
    if let a = lhs as? Int, let b = rhs as? Int { return a + b }
    return ssDouble(lhs) + ssDouble(rhs)
}

public func ssSub(_ lhs: Any?, _ rhs: Any?) -> Any {
    if let a = lhs as? Int, let b = rhs as? Int { return a - b }
    return ssDouble(lhs) - ssDouble(rhs)
}

public func ssMul(_ lhs: Any?, _ rhs: Any?) -> Any {
    if let a = lhs as? Int, let b = rhs as? Int { return a * b }
    return ssDouble(lhs) * ssDouble(rhs)
}

public func ssDiv(_ lhs: Any?, _ rhs: Any?) -> Any {
    let r = ssDouble(rhs)
    if r == 0.0 { return 0.0 }
    return ssDouble(lhs) / r
}

public func ssIntDiv(_ lhs: Any?, _ rhs: Any?) -> Any {
    let r = ssDouble(rhs)
    if r == 0.0 { return 0 }
    if let a = lhs as? Int, let b = rhs as? Int { return a / b }
    return Int(floor(ssDouble(lhs) / r))
}

public func ssMod(_ lhs: Any?, _ rhs: Any?) -> Any {
    let r = ssDouble(rhs)
    if r == 0.0 { return 0 }
    if let a = lhs as? Int, let b = rhs as? Int { return a % b }
    return ssDouble(lhs).truncatingRemainder(dividingBy: r)
}

public func ssIfNil(_ value: Any?, _ nilBlock: Any?) -> Any? {
    return value == nil ? ssCallBlock(nilBlock) : value
}

public func ssIfNotNil(_ value: Any?, _ notNilBlock: Any?) -> Any? {
    return value == nil ? nil : ssCallBlock(notNilBlock, value)
}

public func ssIfNilIfNotNil(_ value: Any?, _ nilBlock: Any?, _ notNilBlock: Any?) -> Any? {
    return value == nil ? ssCallBlock(nilBlock) : ssCallBlock(notNilBlock, value)
}

public func ssEq(_ lhs: Any?, _ rhs: Any?) -> Bool {
    if lhs == nil && rhs == nil { return true }
    if let a = lhs as? TalkDSLOption, let b = rhs as? TalkDSLOption {
        if a.isSome != b.isSome { return false }
        return !a.isSome || ssEq(a.value, b.value)
    }
    if let a = lhs as? TalkDSLResult, let b = rhs as? TalkDSLResult {
        if a.isOk != b.isOk { return false }
        return a.isOk ? ssEq(a.value, b.value) : ssEq(a.error, b.error)
    }
    if let a = lhs as? TalkDSLSymbol, let b = rhs as? TalkDSLSymbol { return a == b }
    if let a = lhs as? String, let b = rhs as? String { return a == b }
    if let a = lhs as? Int, let b = rhs as? Int { return a == b }
    if let a = lhs as? Double, let b = rhs as? Double { return a == b }
    if let a = lhs as? Int, let b = rhs as? Double { return Double(a) == b }
    if let a = lhs as? Double, let b = rhs as? Int { return a == Double(b) }
    if let a = lhs as? Bool, let b = rhs as? Bool { return a == b }
    if let a = lhs as AnyObject?, let b = rhs as AnyObject?, a === b { return true }
    return ssAsString(lhs) == ssAsString(rhs)
}

public func ssLt(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) < ssDouble(rhs) }
public func ssGt(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) > ssDouble(rhs) }
public func ssLe(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) <= ssDouble(rhs) }
public func ssGe(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) >= ssDouble(rhs) }

@discardableResult
public func ssCallBlock(_ block: Any?) -> Any? {
    if let opt = block as? TalkDSLOption { return opt.isSome ? opt.value : nil }
    if let res = block as? TalkDSLResult { return res.isOk ? res.value : nil }
    if let fn = block as? () -> Any? { return fn() }
    if let fn = block as? (Any?) -> Any? { return fn(nil) }
    return block
}

@discardableResult
public func ssCallBlock(_ block: Any?, _ arg: Any?) -> Any? {
    if let fn = block as? (Any?) -> Any? { return fn(arg) }
    if let fn = block as? () -> Any? { return fn() }
    return block
}

@discardableResult
public func ssCallBlock(_ block: Any?, _ arg1: Any?, _ arg2: Any?) -> Any? {
    if let fn = block as? (Any?, Any?) -> Any? { return fn(arg1, arg2) }
    if let fn = block as? (Any?) -> Any? { return fn(arg1) }
    if let fn = block as? () -> Any? { return fn() }
    return block
}

public func ssMatch(_ subject: Any?, _ cases: [(Any?, Any?)]) -> Any? {
    if let opt = subject as? TalkDSLOption {
        let tag = opt.isSome ? "some" : "none"
        for (pattern, branch) in cases {
            if let sym = pattern as? TalkDSLSymbol, sym.name == tag {
                return opt.isSome ? ssCallBlock(branch, opt.value) : ssCallBlock(branch)
            }
        }
    } else if let res = subject as? TalkDSLResult {
        let tag = res.isOk ? "ok" : "error"
        for (pattern, branch) in cases {
            if let sym = pattern as? TalkDSLSymbol, sym.name == tag {
                return res.isOk ? ssCallBlock(branch, res.value) : ssCallBlock(branch, res.error)
            }
        }
    }
    var wildcard: Any? = nil
    for (pattern, branch) in cases {
        if let sym = pattern as? TalkDSLSymbol, sym.name == "_" {
            wildcard = branch
            continue
        }
        if ssEq(subject, pattern) {
            return ssCallBlock(branch, subject)
        }
    }
    return wildcard != nil ? ssCallBlock(wildcard, subject) : nil
}

// MARK: - TalkDSL F#-Style Monads & Computation Expressions

public final class TalkDSLOption: CustomStringConvertible {
    public let isSome: Bool
    public let value: Any?
    public static let none = TalkDSLOption(isSome: false, value: nil)
    private init(isSome: Bool, value: Any?) { self.isSome = isSome; self.value = value }
    public static func some(_ value: Any?) -> TalkDSLOption { TalkDSLOption(isSome: true, value: value) }
    public static func ofNullable(_ value: Any?) -> TalkDSLOption { value == nil ? .none : .some(value) }
    public var description: String { isSome ? "Some(\(ssAsString(value)))" : "None" }
}

public final class TalkDSLResult: CustomStringConvertible {
    public let isOk: Bool
    public let value: Any?
    public let error: Any?
    private init(isOk: Bool, value: Any?, error: Any?) { self.isOk = isOk; self.value = value; self.error = error }
    public static func ok(_ value: Any?) -> TalkDSLResult { TalkDSLResult(isOk: true, value: value, error: nil) }
    public static func error(_ err: Any?) -> TalkDSLResult { TalkDSLResult(isOk: false, value: nil, error: err) }
    public var description: String { isOk ? "Ok(\(ssAsString(value)))" : "Error(\(ssAsString(error)))" }
}

open class ComputationBuilder: TalkDSLObject {
    public override init() { super.init() }
    open func bind(_ m: Any?, `do` fn: Any?) -> Any? { return ssCallBlock(fn, m) }
    open func `return`(_ value: Any?) -> Any? { return value }
    open func returnFrom(_ m: Any?) -> Any? { return m }
    open func zero() -> Any? { return nil }
    open func yield(_ value: Any?) -> Any? { return self.`return`(value) }
    open func yieldFrom(_ m: Any?) -> Any? { return self.returnFrom(m) }
    open func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        return self.bind(first, do: { (_: Any?) -> Any? in ssCallBlock(secondBlock) })
    }
    open func `for`(_ collection: Any?, do bodyBlock: Any?) -> Any? {
        let items = ssCoerceList(collection)
        var acc: Any? = self.zero()
        for item in items {
            acc = self.combine(acc, with: { () -> Any? in ssCallBlock(bodyBlock, item) })
        }
        return acc
    }
    open func merge(_ first: Any?, with second: Any?, do fn: Any?) -> Any? {
        return self.bind(first, do: { (a: Any?) -> Any? in
            self.bind(second, do: { (b: Any?) -> Any? in ssCallBlock(fn, a, b) })
        })
    }
}

open class OptionBuilder: ComputationBuilder {
    public static let shared = OptionBuilder()
    public override init() { super.init() }
    open override func bind(_ m: Any?, `do` fn: Any?) -> Any? {
        let opt = ssCoerceOption(m)
        return opt.isSome ? ssCallBlock(fn, opt.value) : TalkDSLOption.none
    }
    open override func `return`(_ value: Any?) -> Any? { return TalkDSLOption.some(value) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceOption(m) }
    open override func zero() -> Any? { return TalkDSLOption.none }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        let opt = ssCoerceOption(first)
        return opt.isSome ? opt : ssCallBlock(secondBlock)
    }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        let o1 = ssCoerceOption(first)
        let o2 = ssCoerceOption(second)
        return (o1.isSome && o2.isSome) ? ssCallBlock(fn, o1.value, o2.value) : TalkDSLOption.none
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? {
        var last: Any? = TalkDSLOption.some(nil)
        for item in ssCoerceList(collection) {
            let step = ssCallBlock(bodyBlock, item)
            if let o = step as? TalkDSLOption, !o.isSome { return TalkDSLOption.none }
            last = step
        }
        return last
    }
}

open class ResultBuilder: ComputationBuilder {
    public static let shared = ResultBuilder()
    public override init() { super.init() }
    open override func bind(_ m: Any?, `do` fn: Any?) -> Any? {
        let res = ssCoerceResult(m)
        return res.isOk ? ssCallBlock(fn, res.value) : res
    }
    open override func `return`(_ value: Any?) -> Any? { return TalkDSLResult.ok(value) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceResult(m) }
    open override func zero() -> Any? { return TalkDSLResult.ok(nil) }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        if let r = first as? TalkDSLResult, !r.isOk { return r }
        return ssCallBlock(secondBlock)
    }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        let r1 = ssCoerceResult(first)
        let r2 = ssCoerceResult(second)
        if !r1.isOk { return r1 }
        if !r2.isOk { return r2 }
        return ssCallBlock(fn, r1.value, r2.value)
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? {
        var last: Any? = TalkDSLResult.ok(nil)
        for item in ssCoerceList(collection) {
            let step = ssCallBlock(bodyBlock, item)
            if let r = step as? TalkDSLResult, !r.isOk { return r }
            last = step
        }
        return last
    }
}

open class ListBuilder: ComputationBuilder {
    public static let shared = ListBuilder()
    public override init() { super.init() }
    open override func bind(_ m: Any?, `do` fn: Any?) -> Any? { return ssFlatMap(m, fn) }
    open override func `return`(_ value: Any?) -> Any? { return [Any?]([value]) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceList(m) }
    open override func zero() -> Any? { return [Any?]() }
    open override func yield(_ value: Any?) -> Any? { return [Any?]([value]) }
    open override func yieldFrom(_ m: Any?) -> Any? { return ssCoerceList(m) }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        return ssListConcat(first, ssCallBlock(secondBlock))
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? { return ssFlatMap(collection, bodyBlock) }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        var acc: [Any?] = []
        let list2 = ssCoerceList(second)
        for a in ssCoerceList(first) {
            for b in list2 {
                let mapped = ssCallBlock(fn, a, b)
                if let seq = mapped as? [Any?] { acc.append(contentsOf: seq) }
                else if mapped != nil { acc.append(mapped) }
            }
        }
        return acc
    }
}

public func ssCoerceOption(_ value: Any?) -> TalkDSLOption {
    if let o = value as? TalkDSLOption { return o }
    return value == nil ? .none : .some(value)
}

public func ssCoerceResult(_ value: Any?) -> TalkDSLResult {
    if let r = value as? TalkDSLResult { return r }
    return .ok(value)
}

public func ssCoerceList(_ value: Any?) -> [Any?] {
    if let arr = value as? [Any?] { return arr }
    if value == nil { return [] }
    return [value]
}

public func ssMonadBind(_ builder: Any?, _ m: Any?, _ fn: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.bind(m, do: fn) }
    return ssCallBlock(fn, m)
}

public func ssMonadReturn(_ builder: Any?, _ value: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.`return`(value) }
    return value
}

public func ssMonadReturnFrom(_ builder: Any?, _ m: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.returnFrom(m) }
    return m
}

public func ssMonadZero(_ builder: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.zero() }
    return nil
}

public func ssMonadYield(_ builder: Any?, _ value: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.yield(value) }
    return value
}

public func ssMonadYieldFrom(_ builder: Any?, _ m: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.yieldFrom(m) }
    return m
}

public func ssMonadCombine(_ builder: Any?, _ first: Any?, _ secondBlock: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.combine(first, with: secondBlock) }
    return ssCallBlock(secondBlock)
}

public func ssMonadFor(_ builder: Any?, _ collection: Any?, _ bodyBlock: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.`for`(collection, do: bodyBlock) }
    return nil
}

public func ssMonadMerge(_ builder: Any?, _ first: Any?, _ second: Any?, _ fn: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.merge(first, with: second, do: fn) }
    return ssCallBlock(fn, first, second)
}

public func ssIsSome(_ x: Any?) -> Bool { (x as? TalkDSLOption)?.isSome ?? false }
public func ssIsNone(_ x: Any?) -> Bool { (x as? TalkDSLOption).map { !$0.isSome } ?? (x == nil) }
public func ssIsOk(_ x: Any?) -> Bool { (x as? TalkDSLResult)?.isOk ?? false }
public func ssIsError(_ x: Any?) -> Bool { (x as? TalkDSLResult).map { !$0.isOk } ?? false }
public func ssErrorValue(_ x: Any?) -> Any? { (x as? TalkDSLResult)?.error }

public func ssDefaultValue(_ x: Any?, _ fallback: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? o.value : fallback }
    if let r = x as? TalkDSLResult { return r.isOk ? r.value : fallback }
    return x ?? fallback
}

public func ssDefaultWith(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? o.value : ssCallBlock(fn) }
    if let r = x as? TalkDSLResult { return r.isOk ? r.value : ssCallBlock(fn, r.error) }
    return x ?? ssCallBlock(fn)
}

public func ssMap(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? TalkDSLOption.some(ssCallBlock(fn, o.value)) : TalkDSLOption.none }
    if let r = x as? TalkDSLResult { return r.isOk ? TalkDSLResult.ok(ssCallBlock(fn, r.value)) : r }
    if let arr = x as? [Any?] { return arr.map { ssCallBlock(fn, $0) } }
    return x
}

public func ssMapError(_ x: Any?, _ fn: Any?) -> Any? {
    if let r = x as? TalkDSLResult { return r.isOk ? r : TalkDSLResult.error(ssCallBlock(fn, r.error)) }
    return x
}

public func ssBind(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? ssCoerceOption(ssCallBlock(fn, o.value)) : TalkDSLOption.none }
    if let r = x as? TalkDSLResult { return r.isOk ? ssCoerceResult(ssCallBlock(fn, r.value)) : r }
    if let arr = x as? [Any?] { return ssFlatMap(arr, fn) }
    return x
}

public func ssFilter(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return (o.isSome && ssBool(ssCallBlock(fn, o.value))) ? o : TalkDSLOption.none }
    if let arr = x as? [Any?] { return arr.filter { ssBool(ssCallBlock(fn, $0)) } }
    return x
}

public func ssMatchSomeNone(_ x: Any?, _ someFn: Any?, _ noneFn: Any?) -> Any? {
    let o = ssCoerceOption(x)
    return o.isSome ? ssCallBlock(someFn, o.value) : ssCallBlock(noneFn)
}

public func ssMatchOkError(_ x: Any?, _ okFn: Any?, _ errFn: Any?) -> Any? {
    let r = ssCoerceResult(x)
    return r.isOk ? ssCallBlock(okFn, r.value) : ssCallBlock(errFn, r.error)
}

public func ssCollect(_ x: Any?, _ fn: Any?) -> [Any?] {
    return ssCoerceList(x).map { ssCallBlock(fn, $0) }
}

public func ssSelect(_ x: Any?, _ fn: Any?) -> [Any?] {
    return ssCoerceList(x).filter { ssBool(ssCallBlock(fn, $0)) }
}

public func ssFlatMap(_ x: Any?, _ fn: Any?) -> [Any?] {
    var acc: [Any?] = []
    for item in ssCoerceList(x) {
        let mapped = ssCallBlock(fn, item)
        if let seq = mapped as? [Any?] { acc.append(contentsOf: seq) }
        else if mapped != nil { acc.append(mapped) }
    }
    return acc
}

public func ssListConcat(_ first: Any?, _ second: Any?) -> [Any?] {
    var acc = ssCoerceList(first)
    if let seq = second as? [Any?] { acc.append(contentsOf: seq) }
    else if second != nil { acc.append(second) }
    return acc
}

public func ss_calculate_tax(_ amount: Any?, _ taxRate: Any?) -> Double {
    let raw = ssDouble(amount) * (1.0 + ssDouble(taxRate))
    return (raw * 100.0).rounded() / 100.0
}

#if !canImport(SwiftCryptoKitWrapper)
public class BiometricVault: NSObject {
    public override init() { super.init() }
    public func sealSecret(_ plainText: String, keySeed: String) -> String {
        return "sealed:\(plainText):\(keySeed)"
    }
}
#endif

public class OfflineSyncEngine: NSObject {
    public let endpointUrl: String
    public init(endpointUrl: String = "https://api.example.com") {
        self.endpointUrl = endpointUrl
        super.init()
    }
    public func enqueueRecord(entityId: Any?, payloadJson: Any?) -> String {
        return "enqueued:\(ssAsString(entityId)):\(ssAsString(payloadJson))"
    }
}

public struct TalkDSLTaskError: Error, CustomStringConvertible, @unchecked Sendable {
    public let errorValue: Any?
    public init(_ errorValue: Any?) { self.errorValue = errorValue }
    public var description: String { ssAsString(errorValue) }
}

public final class TalkDSLTask: @unchecked Sendable, CustomStringConvertible {
    public let handle: _Concurrency.Task<Any?, Error>

    public init(_ handle: _Concurrency.Task<Any?, Error>) {
        self.handle = handle
    }

    public static func resolved(_ value: Any?) -> TalkDSLTask {
        return TalkDSLTask(_Concurrency.Task { return value })
    }

    public static func rejected(_ error: Any?) -> TalkDSLTask {
        return TalkDSLTask(_Concurrency.Task { throw TalkDSLTaskError(error) })
    }

    public static func delay(_ ms: Any?) -> TalkDSLTask {
        let millis = max(0, ssInt(ms))
        return TalkDSLTask(_Concurrency.Task.detached {
            try await _Concurrency.Task.sleep(nanoseconds: UInt64(millis) * 1_000_000)
            return nil
        })
    }

    public static func run(_ block: Any?) -> TalkDSLTask {
        return TalkDSLTask(_Concurrency.Task.detached {
            try _Concurrency.Task.checkCancellation()
            return ssCallBlock(block)
        })
    }

    public static func all(_ items: Any?) -> TalkDSLTask {
        let list = ssCoerceList(items)
        return TalkDSLTask(_Concurrency.Task.detached {
            var results: [Any?] = []
            for item in list {
                try _Concurrency.Task.checkCancellation()
                if let t = item as? TalkDSLTask {
                    results.append(try await t.handle.value)
                } else {
                    results.append(item)
                }
            }
            return results
        })
    }

    public func then(_ block: Any?) -> TalkDSLTask {
        let parent = self.handle
        return TalkDSLTask(_Concurrency.Task.detached {
            let val = try await parent.value
            try _Concurrency.Task.checkCancellation()
            let next = ssCallBlock(block, val)
            if let nested = next as? TalkDSLTask {
                return try await nested.handle.value
            }
            return next
        })
    }

    public func catchError(_ errorBlock: Any?) -> TalkDSLTask {
        let parent = self.handle
        return TalkDSLTask(_Concurrency.Task.detached {
            do {
                return try await parent.value
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                try _Concurrency.Task.checkCancellation()
                let errVal = TalkDSLTask.unwrapError(error)
                let recovered = ssCallBlock(errorBlock, errVal)
                if let nested = recovered as? TalkDSLTask {
                    return try await nested.handle.value
                }
                return recovered
            }
        })
    }

    public func finally(_ cleanupBlock: Any?) -> TalkDSLTask {
        let parent = self.handle
        return TalkDSLTask(_Concurrency.Task.detached {
            defer { _ = ssCallBlock(cleanupBlock) }
            return try await parent.value
        })
    }

    public func cancel() {
        handle.cancel()
    }

    public func awaitValue() -> Any? {
        let sem = DispatchSemaphore(value: 0)
        final class Box: @unchecked Sendable { var value: Any? = nil }
        let box = Box()
        let h = self.handle
        _Concurrency.Task.detached {
            box.value = try? await h.value
            sem.signal()
        }
        sem.wait()
        return box.value
    }

    public static func unwrapError(_ error: Error) -> Any? {
        if let ste = error as? TalkDSLTaskError {
            return ste.errorValue ?? ste.description
        }
        return error.localizedDescription
    }

    public var description: String { "a Task" }
}

public enum TalkDSLLauncher {
    public static func openUrl(_ urlObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr), url.scheme != nil else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            #if os(macOS)
            let process = Process()
            process.executableURL = URL(fileURLWithPath: "/usr/bin/open")
            process.arguments = [url.absoluteString]
            try process.run()
            return true
            #elseif canImport(UIKit)
            let opened = await UIApplication.shared.open(url)
            if !opened { throw TalkDSLTaskError("No app can open \(urlStr)") }
            return true
            #else
            throw TalkDSLTaskError("Opening URLs is not supported on this platform")
            #endif
        })
    }
}

public enum TalkDSLHttp {
    public static func get(_ urlObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            let (data, response) = try await URLSession.shared.data(from: url)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                throw TalkDSLTaskError("HTTP \(http.statusCode) (\(urlStr))")
            }
            return String(data: data, encoding: .utf8) ?? ""
        })
    }

    public static func getBytes(_ urlObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            let (data, response) = try await URLSession.shared.data(from: url)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                throw TalkDSLTaskError("HTTP \(http.statusCode) (\(urlStr))")
            }
            return data.base64EncodedString()
        })
    }

    public static func post(_ urlObj: Any?, _ headersObj: Any?, _ bodyObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        let body = ssAsString(bodyObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            var request = URLRequest(url: url)
            request.httpMethod = "POST"
            request.timeoutInterval = 90
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            if let headers = headersObj as? [String: Any?] {
                for (name, value) in headers {
                    if name.caseInsensitiveCompare("Content-Type") == .orderedSame { continue }
                    request.setValue(ssAsString(value), forHTTPHeaderField: name)
                }
            }
            request.httpBody = body.data(using: .utf8)
            let (data, response) = try await URLSession.shared.data(for: request)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                let text = String(data: data, encoding: .utf8) ?? ""
                throw TalkDSLTaskError("HTTP \(http.statusCode) \(text)")
            }
            return String(data: data, encoding: .utf8) ?? ""
        })
    }
}

public indirect enum TalkDSLCmd: @unchecked Sendable, CustomStringConvertible {
    case none
    case ofMsg(Any?)
    case delay(ms: Int, key: String?, msg: Any?)
    case batch([TalkDSLCmd])
    case cancel(String)
    case animate(String)
    case swipe(key: String, position: Int)
    case runTask(task: TalkDSLTask, key: String?, onSuccess: Any?, onError: Any?)
    case runBlock(work: Any?, key: String?, onSuccess: Any?, onError: Any?)

    public static func fromDelay(_ ms: Any?, key: Any? = nil, msg: Any?) -> TalkDSLCmd {
        let k: String? = key == nil ? nil : ssKeyString(key)
        return .delay(ms: max(0, ssInt(ms)), key: k, msg: msg)
    }

    public static func fromRun(_ work: Any?, key: Any? = nil, onSuccess: Any?, onError: Any?) -> TalkDSLCmd {
        let k: String? = key == nil ? nil : ssKeyString(key)
        return .runBlock(work: work, key: k, onSuccess: onSuccess, onError: onError)
    }

    public static func fromBatch(_ items: Any?) -> TalkDSLCmd {
        let cmds = ssCoerceList(items).compactMap { $0 as? TalkDSLCmd }
        return cmds.isEmpty ? .none : .batch(cmds)
    }

    public static func fromCancel(_ key: Any?) -> TalkDSLCmd {
        return .cancel(ssKeyString(key))
    }

    public static func fromAnimate(_ key: Any?) -> TalkDSLCmd {
        return .animate(ssKeyString(key))
    }

    public static func fromSwipe(_ key: Any?, _ position: Any?) -> TalkDSLCmd {
        return .swipe(key: ssKeyString(key), position: ssInt(position))
    }

    public var description: String {
        switch self {
        case .none: return "Cmd none"
        case .ofMsg(let m): return "Cmd ofMsg: \(ssAsString(m))"
        case .delay(let ms, _, _): return "Cmd delay: \(ms)"
        case .batch(let c): return "Cmd batch: (\(c.count))"
        case .cancel(let k): return "Cmd cancel: #\(k)"
        case .animate(let k): return "Cmd animate: #\(k)"
        case .swipe(let k, let p): return "Cmd swipe: #\(k) to: \(p)"
        case .runTask(_, let k, _, _): return k == nil ? "Cmd task" : "Cmd task(#\(k!))"
        case .runBlock(_, let k, _, _): return k == nil ? "Cmd run" : "Cmd run(#\(k!))"
        }
    }
}

public indirect enum TalkDSLSub: @unchecked Sendable, CustomStringConvertible {
    case none
    case batch([TalkDSLSub])
    case every(key: String, ms: Int, msg: Any?)

    public static func fromBatch(_ items: Any?) -> TalkDSLSub {
        let subs = ssCoerceList(items).compactMap { $0 as? TalkDSLSub }
        return subs.isEmpty ? .none : .batch(subs)
    }

    public static func fromEvery(_ key: Any?, ms: Any?, msg: Any?) -> TalkDSLSub {
        let rawKey = ssKeyString(key)
        let k = rawKey.isEmpty ? "__sub_every" : rawKey
        return .every(key: k, ms: max(10, ssInt(ms)), msg: msg)
    }

    public func flattenByKey() -> [String: (ms: Int, msg: Any?)] {
        var acc: [String: (ms: Int, msg: Any?)] = [:]
        func collect(_ s: TalkDSLSub) {
            switch s {
            case .none:
                break
            case .batch(let list):
                for child in list { collect(child) }
            case .every(let key, let ms, let msg):
                acc[key] = (ms, msg)
            }
        }
        collect(self)
        return acc
    }

    public var description: String {
        switch self {
        case .none: return "Sub none"
        case .batch(let list): return "Sub batch: (\(list.count))"
        case .every(let k, let ms, let m): return "Sub key: #\(k) every: \(ms) dispatch: \(ssAsString(m))"
        }
    }
}

public struct TalkDSLTransition: @unchecked Sendable {
    public let model: Any?
    public let cmd: TalkDSLCmd

    public init(_ model: Any?, _ cmd: TalkDSLCmd) {
        self.model = model
        self.cmd = cmd
    }

    public static func unwrap(_ value: Any?) -> (Any?, TalkDSLCmd) {
        if let t = value as? TalkDSLTransition {
            return (t.model, t.cmd)
        }
        return (value, .none)
    }
}

public func ssWithCmd(_ model: Any?, _ cmd: Any?) -> TalkDSLTransition {
    return TalkDSLTransition(model, (cmd as? TalkDSLCmd) ?? .none)
}

public func ssTaskThen(_ task: Any?, _ fn: Any?) -> TalkDSLTask {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    return t.then(fn)
}

public func ssTaskCatch(_ task: Any?, _ fn: Any?) -> TalkDSLTask {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    return t.catchError(fn)
}

public func ssTaskFinally(_ task: Any?, _ fn: Any?) -> TalkDSLTask {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    return t.finally(fn)
}

@discardableResult
public func ssTaskCancel(_ task: Any?) -> Any? {
    if let t = task as? TalkDSLTask { t.cancel() }
    return task
}

public func ssTaskAwait(_ task: Any?) -> Any? {
    if let t = task as? TalkDSLTask { return t.awaitValue() }
    return task
}

public func ssTaskToCmd(_ task: Any?, _ key: Any?, _ onSuccess: Any?, _ onError: Any?) -> TalkDSLCmd {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    let keyStr: String? = key == nil ? nil : ssKeyString(key)
    return .runTask(task: t, key: keyStr, onSuccess: onSuccess, onError: onError)
}

#if canImport(SwiftUI)
/// Bridges `Cmd animate:` → views with matching `animationKey:` (Live / Compose parity).
/// Kinds include scale/fade and MAUI NavigationPage `slideInFromRight` / `slideInFromLeft`.
enum TalkDSLAnimChrome {
    private static var pending: Set<String> = []
    private static var handlers: [String: (String) -> Void] = [:]

    static func play(key: String) {
        if let handler = handlers[key] {
            handler(key)
        } else {
            pending.insert(key)
        }
    }

    static func register(key: String, handler: @escaping (String) -> Void) {
        handlers[key] = handler
        if pending.remove(key) != nil {
            handler(key)
        }
    }

    static func unregister(key: String) {
        handlers.removeValue(forKey: key)
    }
}

/// Bridges `Cmd swipe:to:` → keyed carousel (same path as a finger page swipe).
enum TalkDSLSwipeChrome {
    private static var pending: [String: Int] = [:]
    private static var handlers: [String: (Int) -> Void] = [:]

    static func play(key: String, position: Int) {
        if let handler = handlers[key] {
            handler(position)
        } else {
            pending[key] = position
        }
    }

    static func register(key: String, handler: @escaping (Int) -> Void) {
        handlers[key] = handler
        if let pos = pending.removeValue(forKey: key) {
            handler(pos)
        }
    }

    static func unregister(key: String) {
        handlers.removeValue(forKey: key)
        pending.removeValue(forKey: key)
    }
}

/// Unwrap nested HorizontalStack from animalCards so pager indexes cards.
private func ssFlattenCarouselPages(_ node: TalkDSLWidget) -> [TalkDSLWidget] {
    var pages = node.children
    while pages.count == 1 {
        let only = pages[0]
        if only.kind == "HorizontalStack" || only.kind == "VerticalStack" {
            pages = only.children
        } else {
            break
        }
    }
    return pages
}

private func ssCarouselPageForPosition(_ position: Int, _ dotCount: Int, _ pageCount: Int) -> Int {
    guard pageCount > 0 else { return 0 }
    if dotCount <= 0 || dotCount >= pageCount {
        return max(0, min(pageCount - 1, position))
    }
    if position <= 0 { return 0 }
    if position >= dotCount - 1 { return pageCount - 1 }
    return Int((Double(position) * Double(pageCount - 1) / Double(dotCount - 1)).rounded())
}

/// HOST_PARITY: TabBarSelectionSlide — MAUI Mac Catalyst floating capsule; selection thumb slides.
private struct SsTabBar: View {
    let node: TalkDSLWidget
    private var items: [Any?] {
        if let list = node.props["items"] as? [Any?] { return list }
        return []
    }
    private var selectedName: String { ssAsString(node.props["selectedItem"] ?? "") }
    private var selectedColor: Color { ssColor(node.props["selectedColor"] ?? "#512BD4") ?? Color.purple }
    private var labelColor: Color { Color(red: 23/255, green: 21/255, blue: 31/255) }
    private var onSelect: Any? { node.props["onSelect"] }

    private func tabName(_ item: Any?) -> String {
        if let dict = item as? [AnyHashable: Any], let n = dict[TalkDSLSymbol("name")] ?? dict["name"] {
            return ssAsString(n)
        }
        return ssAsString(item)
    }

    var body: some View {
        HStack(spacing: 0) {
            ForEach(Array(items.enumerated()), id: \.offset) { _, item in
                let name = tabName(item)
                let selected = name == selectedName
                Button {
                    _ = ssCallBlock(onSelect, item)
                } label: {
                    VStack(spacing: 2) {
                        Text("\u{ef4a}")
                            .font(.custom("MaterialIcons", size: 22))
                            .foregroundStyle(selected ? selectedColor : labelColor)
                        Text(name)
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundStyle(labelColor)
                    }
                    .frame(width: 76)
                    .padding(.vertical, 6)
                    .background(
                        Capsule()
                            .fill(selected ? Color(red: 228/255, green: 225/255, blue: 235/255) : Color.clear)
                            .animation(.easeInOut(duration: 0.32), value: selectedName)
                    )
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 6)
        .background(
            Capsule()
                .fill(Color(red: 245/255, green: 243/255, blue: 249/255))
                .overlay(Capsule().stroke(Color(red: 227/255, green: 224/255, blue: 236/255), lineWidth: 1))
        )
        .frame(maxWidth: .infinity)
        .padding(.horizontal, 14)
        .padding(.top, 8)
        .padding(.bottom, 14)
    }
}

/// HOST_PARITY: WebViewSource & WebViewLocalAssetWasm — MAUI WebView / BlazorWebView (WKWebView + asset:// WASM scheme).
#if canImport(WebKit) && canImport(UIKit)
private final class SsAssetSchemeHandler: NSObject, WKURLSchemeHandler {
    private static func mimeType(for path: String) -> String {
        let lower = path.lowercased()
        if lower.hasSuffix(".wasm") { return "application/wasm" }
        if lower.hasSuffix(".js") || lower.hasSuffix(".mjs") { return "application/javascript; charset=utf-8" }
        if lower.hasSuffix(".css") { return "text/css; charset=utf-8" }
        if lower.hasSuffix(".html") || lower.hasSuffix(".htm") { return "text/html; charset=utf-8" }
        if lower.hasSuffix(".json") { return "application/json; charset=utf-8" }
        if lower.hasSuffix(".svg") { return "image/svg+xml" }
        if lower.hasSuffix(".png") { return "image/png" }
        if lower.hasSuffix(".jpg") || lower.hasSuffix(".jpeg") { return "image/jpeg" }
        if lower.hasSuffix(".ico") { return "image/x-icon" }
        if lower.hasSuffix(".woff") { return "font/woff" }
        if lower.hasSuffix(".woff2") { return "font/woff2" }
        if lower.hasSuffix(".ttf") { return "font/ttf" }
        if lower.hasSuffix(".otf") { return "font/otf" }
        if lower.hasSuffix(".eot") { return "application/vnd.ms-fontobject" }
        return "application/octet-stream"
    }

    func webView(_ webView: WKWebView, start urlSchemeTask: WKURLSchemeTask) {
        guard let url = urlSchemeTask.request.url,
              let bucket = url.host,
              !bucket.isEmpty,
              let resRoot = Bundle.main.resourceURL else {
            urlSchemeTask.didFailWithError(NSError(domain: "TalkDSLAsset", code: 404))
            return
        }
        let rawPath = url.path.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let relPath = rawPath.isEmpty ? "index.html" : rawPath
        let candidates = [
            resRoot.appendingPathComponent("WebAssets").appendingPathComponent(bucket).appendingPathComponent(relPath),
            resRoot.appendingPathComponent("Assets").appendingPathComponent(bucket).appendingPathComponent(relPath),
            resRoot.appendingPathComponent(bucket).appendingPathComponent(relPath)
        ]
        var fileUrl = candidates.first { FileManager.default.fileExists(atPath: $0.path) }
        if fileUrl == nil && !URL(fileURLWithPath: relPath).lastPathComponent.contains(".") {
            let fallbacks = [
                resRoot.appendingPathComponent("WebAssets").appendingPathComponent(bucket).appendingPathComponent("index.html"),
                resRoot.appendingPathComponent("Assets").appendingPathComponent(bucket).appendingPathComponent("index.html"),
                resRoot.appendingPathComponent(bucket).appendingPathComponent("index.html")
            ]
            fileUrl = fallbacks.first { FileManager.default.fileExists(atPath: $0.path) }
        }
        guard let resolved = fileUrl, let data = try? Data(contentsOf: resolved) else {
            let resp = HTTPURLResponse(url: url, statusCode: 404, httpVersion: "HTTP/1.1", headerFields: ["Content-Type": "text/plain"])!
            urlSchemeTask.didReceive(resp)
            urlSchemeTask.didReceive(Data("Not Found".utf8))
            urlSchemeTask.didFinish()
            return
        }
        let mime = Self.mimeType(for: resolved.path)
        let resp = HTTPURLResponse(
            url: url,
            statusCode: 200,
            httpVersion: "HTTP/1.1",
            headerFields: [
                "Content-Type": mime,
                "Content-Length": "\(data.count)",
                "Access-Control-Allow-Origin": "*",
                "Cache-Control": "no-cache"
            ]
        )!
        urlSchemeTask.didReceive(resp)
        urlSchemeTask.didReceive(data)
        urlSchemeTask.didFinish()
    }

    func webView(_ webView: WKWebView, stop urlSchemeTask: WKURLSchemeTask) {}
}

private struct SsWebView: UIViewRepresentable {
    let source: String

    final class Coordinator {
        var lastSource: String?
    }

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeUIView(context: Context) -> WKWebView {
        let config = WKWebViewConfiguration()
        config.setURLSchemeHandler(SsAssetSchemeHandler(), forURLScheme: "talkdsl-asset")
        let view = WKWebView(frame: .zero, configuration: config)
        load(source, into: view, coordinator: context.coordinator)
        return view
    }

    func updateUIView(_ uiView: WKWebView, context: Context) {
        load(source, into: uiView, coordinator: context.coordinator)
    }

    private func load(_ source: String, into view: WKWebView, coordinator: Coordinator) {
        let trimmed = source.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, coordinator.lastSource != trimmed else { return }
        coordinator.lastSource = trimmed
        if trimmed.lowercased().hasPrefix("<") {
            view.loadHTMLString(source, baseURL: nil)
            return
        }
        let resolvedStr: String
        if trimmed.lowercased().hasPrefix("asset://") {
            let rest = String(trimmed.dropFirst("asset://".count)).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            if let slash = rest.firstIndex(of: "/") {
                let bucket = String(rest[..<slash])
                let rawPath = String(rest[rest.index(after: slash)...])
                let routePath = rawPath.lowercased() == "index.html" ? "" : rawPath
                resolvedStr = "talkdsl-asset://\(bucket)/\(routePath)"
            } else {
                resolvedStr = "talkdsl-asset://\(rest)/"
            }
        } else {
            resolvedStr = trimmed
        }
        guard let url = URL(string: resolvedStr) else { return }
        view.load(URLRequest(url: url))
    }
}
#endif

#if canImport(AVKit) && canImport(UIKit)
// HOST_PARITY: VideoPlayback — MAUI Video on iOS hosts AVPlayerViewController.
private struct SsVideoPlayer: UIViewControllerRepresentable {
    let source: String
    let autoPlay: Bool
    let controls: Bool
    let looping: Bool
    let playState: String
    var seekTo: Double = -1
    // HOST_PARITY: VideoTransport — status (notReady / playing / paused), position and duration seconds.
    var onStatus: Any? = nil
    var onPosition: Any? = nil
    var onDuration: Any? = nil

    final class Coordinator {
        var lastSource: String?
        var lastPlayState = ""
        var lastSeek: Double = -1
        var endObserver: NSObjectProtocol?
        var timeObserver: Any?
        var rateObservation: NSKeyValueObservation?
        var lastStatus = ""
        var lastSecond = -1
        var lastDuration = -1
        var onStatus: Any?
        var onPosition: Any?
        var onDuration: Any?
        deinit { if let endObserver { NotificationCenter.default.removeObserver(endObserver) } }

        func report(_ player: AVPlayer?) {
            var status = "notReady"
            if let item = player?.currentItem, item.status == .readyToPlay {
                status = (player?.rate ?? 0) > 0 ? "playing" : "paused"
                let d = item.duration.seconds
                if d.isFinite && Int(d) != lastDuration {
                    lastDuration = Int(d)
                    if onDuration != nil { _ = ssCallBlock(onDuration, Double(lastDuration)) }
                }
                let sec = Int(max(0, player?.currentTime().seconds ?? 0))
                if sec != lastSecond {
                    lastSecond = sec
                    if onPosition != nil { _ = ssCallBlock(onPosition, Double(sec)) }
                }
            }
            if status != lastStatus {
                lastStatus = status
                if onStatus != nil { _ = ssCallBlock(onStatus, TalkDSLSymbol(status)) }
            }
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeUIViewController(context: Context) -> AVPlayerViewController {
        let vc = AVPlayerViewController()
        vc.player = AVPlayer()
        vc.videoGravity = .resizeAspect
        let c = context.coordinator
        c.timeObserver = vc.player?.addPeriodicTimeObserver(
            forInterval: CMTime(seconds: 0.5, preferredTimescale: 600), queue: .main
        ) { [weak vc, weak c] _ in c?.report(vc?.player) }
        c.rateObservation = vc.player?.observe(\.rate, options: [.new]) { [weak vc, weak c] _, _ in
            DispatchQueue.main.async { c?.report(vc?.player) }
        }
        apply(vc, c)
        return vc
    }

    func updateUIViewController(_ vc: AVPlayerViewController, context: Context) {
        apply(vc, context.coordinator)
    }

    static func dismantleUIViewController(_ vc: AVPlayerViewController, coordinator: Coordinator) {
        if let t = coordinator.timeObserver { vc.player?.removeTimeObserver(t) }
        coordinator.timeObserver = nil
        coordinator.rateObservation = nil
        vc.player?.pause()
    }

    private func apply(_ vc: AVPlayerViewController, _ c: Coordinator) {
        c.onStatus = onStatus
        c.onPosition = onPosition
        c.onDuration = onDuration
        if seekTo >= 0 && seekTo != c.lastSeek {
            c.lastSeek = seekTo
            vc.player?.seek(to: CMTime(seconds: seekTo, preferredTimescale: 600), toleranceBefore: .zero, toleranceAfter: .zero)
        }
        vc.showsPlaybackControls = controls
        let held = ["pause", "paused", "stop", "stopped"].contains(playState)
        let trimmed = source.trimmingCharacters(in: .whitespacesAndNewlines)
        if c.lastSource != trimmed {
            c.lastSource = trimmed
            if let endObserver = c.endObserver { NotificationCenter.default.removeObserver(endObserver) }
            c.endObserver = nil
            if let url = resolve(trimmed) {
                let item = AVPlayerItem(url: url)
                vc.player?.replaceCurrentItem(with: item)
                if looping {
                    c.endObserver = NotificationCenter.default.addObserver(
                        forName: .AVPlayerItemDidPlayToEndTime, object: item, queue: .main
                    ) { [weak vc] _ in
                        vc?.player?.seek(to: .zero)
                        vc?.player?.play()
                    }
                }
                if autoPlay && !held { vc.player?.play() }
            } else {
                vc.player?.replaceCurrentItem(with: nil)
            }
        }
        if !playState.isEmpty && playState != c.lastPlayState {
            c.lastPlayState = playState
            switch playState {
            case "play", "playing": vc.player?.play()
            case "pause", "paused": vc.player?.pause()
            case "stop", "stopped":
                vc.player?.pause()
                vc.player?.seek(to: .zero)
            default: break
            }
        }
    }

    private func resolve(_ s: String) -> URL? {
        if s.isEmpty { return nil }
        if s.contains("://") { return URL(string: s) }
        if s.hasPrefix("/") { return URL(fileURLWithPath: s) }
        let ns = s as NSString
        return Bundle.main.url(forResource: ns.deletingPathExtension, withExtension: ns.pathExtension)
    }
}

// HOST_PARITY: MediaPick — MAUI MediaPicker.PickVideosAsync → UIImagePickerController (photo library).
private struct SsMediaPickTrigger: View {
    let kind: String
    let onPicked: Any?
    let content: AnyView
    @State private var showing = false

    var body: some View {
        content
            .simultaneousGesture(TapGesture().onEnded { showing = true })
            .sheet(isPresented: $showing) {
                SsMediaPicker(kind: kind) { url in
                    showing = false
                    if let url, onPicked != nil { _ = ssCallBlock(onPicked, url.path) }
                }
            }
    }
}

private struct SsMediaPicker: UIViewControllerRepresentable {
    let kind: String
    let done: (URL?) -> Void

    final class Coordinator: NSObject, UIImagePickerControllerDelegate, UINavigationControllerDelegate {
        let done: (URL?) -> Void
        init(done: @escaping (URL?) -> Void) { self.done = done }
        func imagePickerController(
            _ picker: UIImagePickerController,
            didFinishPickingMediaWithInfo info: [UIImagePickerController.InfoKey: Any]
        ) {
            done((info[.mediaURL] ?? info[.imageURL]) as? URL)
        }
        func imagePickerControllerDidCancel(_ picker: UIImagePickerController) { done(nil) }
    }

    func makeCoordinator() -> Coordinator { Coordinator(done: done) }

    func makeUIViewController(context: Context) -> UIImagePickerController {
        let picker = UIImagePickerController()
        picker.sourceType = .photoLibrary
        picker.mediaTypes = [kind == "image" ? "public.image" : "public.movie"]
        picker.delegate = context.coordinator
        return picker
    }

    func updateUIViewController(_ picker: UIImagePickerController, context: Context) {}
}
#endif

/// HOST_PARITY: GraphicsViewAnalogClock — ControlGallery GraphicsDrawable (live time).
private struct SsAnalogClock: View {
    var body: some View {
        TimelineView(.periodic(from: .now, by: 0.1)) { context in
            Canvas { ctx, size in
                let now = context.date
                let cx = size.width / 2
                let cy = size.height / 2
                let scale = min(size.width, size.height) / 200
                let mark = Color(red: 140/255, green: 135/255, blue: 159/255)
                let hand = Color(red: 23/255, green: 21/255, blue: 31/255)
                let second = Color(red: 244/255, green: 63/255, blue: 94/255)
                for angle in stride(from: 0, to: 360, by: 6) {
                    let r: CGFloat = angle % 30 == 0 ? 4 : 2
                    var t = CGAffineTransform.identity
                        .translatedBy(x: cx, y: cy)
                        .scaledBy(x: scale, y: scale)
                        .rotated(by: CGFloat(angle) * .pi / 180)
                    let pt = CGPoint(x: 0, y: -90).applying(t)
                    let rect = CGRect(x: pt.x - r * scale, y: pt.y - r * scale, width: r * 2 * scale, height: r * 2 * scale)
                    ctx.fill(Path(ellipseIn: rect), with: .color(mark))
                }
                func handPath(_ degrees: Double, _ y0: CGFloat, _ y1: CGFloat) -> Path {
                    var p = Path()
                    var t = CGAffineTransform.identity
                        .translatedBy(x: cx, y: cy)
                        .scaledBy(x: scale, y: scale)
                        .rotated(by: CGFloat(degrees) * .pi / 180)
                    p.move(to: CGPoint(x: 0, y: y0).applying(t))
                    p.addLine(to: CGPoint(x: 0, y: y1).applying(t))
                    return p
                }
                let cal = Calendar.current
                let h = cal.component(.hour, from: now) % 12
                let m = cal.component(.minute, from: now)
                let s = cal.component(.second, from: now)
                let ms = cal.component(.nanosecond, from: now)
                let hourDeg = 30.0 * Double(h) + Double(m) / 2.0
                let minuteDeg = 6.0 * Double(m) + Double(s) / 10.0
                let secondDeg = 6.0 * Double(s) + Double(ms) * 6e-9
                ctx.stroke(handPath(hourDeg, 0, -50), with: .color(hand), style: StrokeStyle(lineWidth: 20 * scale, lineCap: .round))
                ctx.stroke(handPath(minuteDeg, 0, -70), with: .color(hand), style: StrokeStyle(lineWidth: 10 * scale, lineCap: .round))
                ctx.stroke(handPath(secondDeg, 10, -80), with: .color(second), style: StrokeStyle(lineWidth: 2 * scale, lineCap: .round))
            }
        }
    }
}

/// HOST_PARITY: RaisedButtonPress — a gradient face lifted on a drop shadow. While held the
/// face sinks by 0.75 * depth and the shadow fades almost away; release springs it back.
/// The style owns padding, size, fill and clip so the shadow is not clipped by renderNode.
/// shadowEdges: top/bottom/left/right, all, or none (default bottom + right).
/// Opposite edges cancel, so all is an even halo with no press travel.
private func ssRaisedShadowDirection(_ raw: Any?) -> (x: CGFloat, y: CGFloat, visible: Bool) {
    let text: String
    if let items = raw as? [Any?] {
        text = items.map { ssAsString($0) }.joined(separator: " ").lowercased()
    } else if let raw = raw {
        text = ssAsString(raw).lowercased()
    } else {
        text = ""
    }
    if text.contains("none") { return (0, 0, false) }
    let all = text.contains("all")
    let left = all || text.contains("left")
    let right = all || text.contains("right")
    let top = all || text.contains("top")
    let bottom = all || text.contains("bottom")
    if !left && !right && !top && !bottom { return (1, 1, true) }
    let dx: CGFloat = (right ? 1 : 0) - (left ? 1 : 0)
    let dy: CGFloat = (bottom ? 1 : 0) - (top ? 1 : 0)
    return (dx, dy, true)
}

private struct SsRaisedButtonStyle: ButtonStyle {
    let face: Color
    let edge: Color?
    let depth: CGFloat
    let dirX: CGFloat
    let dirY: CGFloat
    let shadowOn: Bool
    let corner: CGFloat
    let padding: EdgeInsets
    let width: CGFloat?
    let height: CGFloat?
    let stretch: Bool
    let pressMs: Double

    func makeBody(configuration: Configuration) -> some View {
        let p: CGFloat = configuration.isPressed ? 1 : 0
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous)
        let maxW: CGFloat? = stretch && width == nil ? CGFloat.infinity : nil
        let sheen = LinearGradient(
            colors: [Color.white.opacity(0.25), Color.clear, Color.black.opacity(0.15)],
            startPoint: .top, endPoint: .bottom)
        let rim: Color = edge ?? Color.black.opacity(0.35)
        let shadowTint: Color = Color.black.opacity(shadowOn ? Double(0.35 - 0.27 * p) : 0)
        let shadowRadius: CGFloat = max(0, depth * (1.5 - 1.25 * p)) / 2
        let lift: CGFloat = depth * (1 - 0.85 * p)
        let sink: CGFloat = depth * 0.75 * p
        let plate = configuration.label
            .padding(padding)
            .frame(width: width, height: height)
            .frame(maxWidth: maxW)
            .background(face)
            .overlay(sheen)
            .clipShape(shape)
            .overlay(shape.stroke(rim, lineWidth: 1))
        return plate
            .shadow(color: shadowTint, radius: shadowRadius, x: dirX * lift, y: dirY * lift)
            .offset(x: dirX * sink, y: dirY * sink)
            .animation(.easeOut(duration: pressMs / 1000), value: configuration.isPressed)
    }
}

/// HOST_PARITY: RaisedButtonPress — animateOnTap: (rotateTo / scalePulse) plays after the
/// spring-back, then onTap runs, matching Live and Android.
private struct SsRaisedButton<Content: View>: View {
    let style: SsRaisedButtonStyle
    let enabled: Bool
    let tapAnim: Any?
    let onTap: Any?
    let content: Content
    @State private var spin: Double = 0
    @State private var pulse: CGFloat = 1

    var body: some View {
        SwiftUI.Button(action: fire) { content }
            .buttonStyle(style)
            .disabled(!enabled)
            .rotationEffect(.degrees(spin))
            .scaleEffect(pulse)
    }

    private func fire() {
        guard enabled else { return }
        let spec = ssCallBlock(tapAnim)
        guard tapAnim != nil, spec != nil else {
            _ = ssCallBlock(onTap)
            return
        }
        let kind = ssKeyString(ssAt(spec, "kind")).trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased()
        let seconds = max(0, ssDouble(ssAt(spec, "ms") ?? 250)) / 1000
        DispatchQueue.main.asyncAfter(deadline: .now() + style.pressMs / 1000) {
            switch kind {
            case "rotateto":
                let from = ssDouble(ssAt(spec, "from") ?? 0)
                let to = ssDouble(ssAt(spec, "to") ?? 360)
                var instant = Transaction()
                instant.disablesAnimations = true
                withTransaction(instant) { spin = from }
                withAnimation(.easeInOut(duration: seconds)) { spin = to }
                DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                    withTransaction(instant) { spin = 0 }
                    _ = ssCallBlock(onTap)
                }
            case "scalepulse":
                let to = CGFloat(ssDouble(ssAt(spec, "to") ?? 1.2))
                withAnimation(.easeOut(duration: seconds)) { pulse = to }
                DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                    withAnimation(.easeIn(duration: seconds)) { pulse = 1 }
                    DispatchQueue.main.asyncAfter(deadline: .now() + seconds) { _ = ssCallBlock(onTap) }
                }
            case "vibrate", "shake":
                let steps = max(1, Int(seconds / 0.016))
                for i in 0..<steps {
                    let t = Double(i) / Double(steps)
                    let wave = sin(t * 18 * Double.pi * 2) * (1 - t)
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.016 * Double(i)) {
                        spin = wave * 6
                    }
                }
                DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                    spin = 0
                    _ = ssCallBlock(onTap)
                }
            default:
                _ = ssCallBlock(onTap)
            }
        }
    }
}

/// HOST_PARITY: CardAnimateOnTap — animateOnTap: (block or dict) plays first, then onTap:.
private struct SsCardTapHost<Content: View>: View {
    let spec: Any?
    let tap: Any?
    let content: Content
    @State private var spin: Double = 0
    @State private var shift: CGFloat = 0
    @State private var pulse: CGFloat = 1
    @State private var busy = false

    var body: some View {
        content
            .scaleEffect(pulse)
            .rotationEffect(.degrees(spin))
            .offset(x: shift)
            .contentShape(Rectangle())
            .onTapGesture { fire() }
    }

    private func fire() {
        guard !busy else { return }
        let resolved = ssCallBlock(spec)
        guard spec != nil, resolved != nil else {
            _ = ssCallBlock(tap)
            return
        }
        busy = true
        let kind = ssKeyString(ssAt(resolved, "kind")).trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased()
        let seconds = max(0.016, ssDouble(ssAt(resolved, "ms") ?? 250) / 1000)
        switch kind {
        case "rotateto":
            let from = ssDouble(ssAt(resolved, "from") ?? 0)
            let to = ssDouble(ssAt(resolved, "to") ?? 360)
            var instant = Transaction()
            instant.disablesAnimations = true
            withTransaction(instant) { spin = from }
            withAnimation(.easeInOut(duration: seconds)) { spin = to }
            DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                withTransaction(instant) { spin = 0 }
                busy = false
                _ = ssCallBlock(tap)
            }
        case "scalepulse":
            let to = CGFloat(ssDouble(ssAt(resolved, "to") ?? 1.2))
            withAnimation(.easeOut(duration: seconds)) { pulse = to }
            DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                withAnimation(.easeIn(duration: seconds)) { pulse = 1 }
                DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                    busy = false
                    _ = ssCallBlock(tap)
                }
            }
        case "vibrate", "shake":
            let steps = max(1, Int(seconds / 0.016))
            for i in 0..<steps {
                let t = Double(i) / Double(steps)
                let wave = sin(t * 18 * Double.pi * 2) * (1 - t)
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.016 * Double(i)) {
                    spin = wave * 6
                    shift = wave * 18
                }
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + seconds) {
                spin = 0
                shift = 0
                busy = false
                _ = ssCallBlock(tap)
            }
        default:
            busy = false
            _ = ssCallBlock(tap)
        }
    }
}

/// HOST_PARITY: SwipeViewReveal — swipe left to reveal rightItems:.
private struct SsSwipeView: View {
    let node: TalkDSLWidget
    let render: (TalkDSLWidget) -> AnyView
    @State private var offsetX: CGFloat = 0
    private let actionW: CGFloat = 88

    var body: some View {
        ZStack(alignment: .trailing) {
            if let actions = node.props["rightItems"] as? TalkDSLWidget {
                render(actions)
                    .frame(width: actionW)
            }
            Group {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    render(child)
                }
            }
            .offset(x: offsetX)
            .gesture(
                DragGesture()
                    .onChanged { value in
                        let dx = value.translation.width
                        offsetX = min(0, max(-actionW, dx))
                    }
                    .onEnded { value in
                        withAnimation(.easeOut(duration: 0.18)) {
                            offsetX = value.translation.width < -actionW * 0.45 ? -actionW : 0
                        }
                    }
            )
        }
        .clipped()
    }
}

/// HOST_PARITY: CarouselIndicatorPosition — carouselPosition:/onCarouselPosition:
private struct SsCarouselPager: View {
    let node: TalkDSLWidget
    let render: (TalkDSLWidget) -> AnyView
    @State private var page: Int = 0
    @State private var applying = false

    private var pages: [TalkDSLWidget] { ssFlattenCarouselPages(node) }
    private var dotCount: Int {
        max(0, Int(ssDouble(node.props["carouselDotCount"] ?? 0)))
    }
    private var swipeKey: String? {
        guard let raw = node.props["animationKey"] else { return nil }
        let k = ssKeyString(raw)
        return k.isEmpty ? nil : k
    }
    private var target: Int {
        let n = pages.count
        guard n > 0 else { return 0 }
        let pos = Int(ssDouble(node.props["carouselPosition"] ?? 0))
        return ssCarouselPageForPosition(pos, dotCount, n)
    }

    var body: some View {
        TabView(selection: $page) {
            ForEach(Array(pages.enumerated()), id: \.offset) { i, child in
                render(child)
                    .tag(i)
            }
        }
        #if os(iOS)
        .tabViewStyle(.page(indexDisplayMode: .never))
        #endif
        .onAppear {
            applying = true
            page = target
            applying = false
            if let key = swipeKey {
                TalkDSLSwipeChrome.register(key: key) { pos in
                    let pageIdx = ssCarouselPageForPosition(pos, dotCount, pages.count)
                    withAnimation(.easeOut(duration: 0.45)) {
                        applying = true
                        page = pageIdx
                        applying = false
                    }
                }
            }
        }
        .onDisappear {
            if let key = swipeKey {
                TalkDSLSwipeChrome.unregister(key: key)
            }
        }
        .onChange(of: target) { newTarget in
            guard page != newTarget else { return }
            // Dot tap updates carouselPosition: — animate the page change like a swipe.
            withAnimation(.easeOut(duration: 0.45)) {
                applying = true
                page = newTarget
                applying = false
            }
        }
        .onChange(of: page) { newPage in
            guard !applying else { return }
            if let onPos = node.props["onCarouselPosition"] {
                // Report proportional dot index when dots < pages (MAUI MaximumVisible).
                let n = pages.count
                let dots = dotCount > 0 ? dotCount : n
                let report: Int
                if dots <= 1 || n <= 1 {
                    report = 0
                } else if newPage <= 0 {
                    report = 0
                } else if newPage >= n - 1 {
                    report = dots - 1
                } else {
                    report = Int((Double(newPage) * Double(dots - 1) / Double(n - 1)).rounded())
                }
                _ = ssCallBlock(onPos, report)
            }
        }
    }
}

/// Two-way Flyout host: keeps NavigationSplitView visibility aligned with MVU isOpen
/// and only fires onDismiss after the view is armed (avoids same-frame close on open).
private struct SsFlyoutHost: View {
    let isOpen: Bool
    let paneWidth: CGFloat
    let pane: AnyView?
    let detail: AnyView?
    let onDismiss: Any?

    @State private var columnVisibility: NavigationSplitViewVisibility = .detailOnly
    @State private var syncing = false
    @State private var armed = false
    @Environment(\.horizontalSizeClass) private var sizeClass

    var body: some View {
        if sizeClass == .compact {
            // iPhone: the page stays put and the menu covers it. NavigationSplitView
            // on a compact width shows the sidebar as the whole screen.
            ZStack(alignment: .leading) {
                Group {
                    if let detail { detail } else { EmptyView() }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(Color(red: 242.0/255.0, green: 242.0/255.0, blue: 242.0/255.0))
                Color.black.opacity(isOpen ? 0.35 : 0)
                    .ignoresSafeArea()
                    .allowsHitTesting(isOpen)
                    .onTapGesture { _ = ssCallBlock(onDismiss) }
                Group {
                    if let pane { pane } else { EmptyView() }
                }
                .frame(width: paneWidth, alignment: .topLeading)
                .frame(maxHeight: .infinity, alignment: .top)
                .background(Color.white)
                .offset(x: isOpen ? 0 : -paneWidth)
                .allowsHitTesting(isOpen)
            }
            .animation(.easeOut(duration: 0.32), value: isOpen)
        } else {
        NavigationSplitView(columnVisibility: $columnVisibility) {
            // MAUI FlyoutPage chrome (light grouped background).
            Group {
                if let pane {
                    pane.navigationSplitViewColumnWidth(min: paneWidth, ideal: paneWidth, max: paneWidth)
                } else {
                    EmptyView()
                }
            }
            .background(Color(red: 242.0/255.0, green: 242.0/255.0, blue: 247.0/255.0))
        } detail: {
            Group {
                if let detail {
                    detail
                } else {
                    EmptyView()
                }
            }
            .background(Color.white)
        }
        .onAppear {
            syncing = true
            columnVisibility = isOpen ? .doubleColumn : .detailOnly
            DispatchQueue.main.async {
                syncing = false
                armed = true
            }
        }
        .onChange(of: isOpen) { open in
            syncing = true
            columnVisibility = open ? .doubleColumn : .detailOnly
            DispatchQueue.main.async { syncing = false }
        }
        .onChange(of: columnVisibility) { visibility in
            guard armed, !syncing, isOpen, visibility == .detailOnly else { return }
            _ = ssCallBlock(onDismiss)
        }
        }
    }
}

private func ssDockEdge(_ child: TalkDSLWidget) -> String? {
    let raw = ssAsString(child.props["dock"] ?? "").trimmingCharacters(in: CharacterSet(charactersIn: "# ")).lowercased()
    switch raw {
    case "top", "bottom", "left", "right", "fill", "center": return raw
    default: return nil
    }
}

private func ssOverlayPositioned(_ child: TalkDSLWidget) -> Bool {
    let h = ssAsString(child.props["alignment"] ?? "").lowercased()
    if h.contains("stretch") || h.contains("fill") { return false }
    let v = ssAsString((child.props["verticalAlignment"] ?? nil) ?? (child.props["vAlign"] ?? "")).lowercased()
    let horizontal = h.contains("center") || h.contains("middle") || h.contains("start")
        || h.contains("left") || h.contains("end") || h.contains("right")
        || h.contains("lead") || h.contains("trail")
    let vertical = v.contains("center") || v.contains("middle") || v.contains("top")
        || v.contains("bottom") || v.contains("start") || v.contains("end")
    return horizontal || vertical
}

private struct SsAbsoluteBounds {
    let x: Double
    let y: Double
    let w: Double
    let h: Double
    let xProp: Bool
    let yProp: Bool
    let wProp: Bool
    let hProp: Bool
}

private func ssParseAbsoluteBounds(_ node: TalkDSLWidget) -> SsAbsoluteBounds {
    let flagsRaw = ssAsString((node.props["layoutFlags"] ?? nil) ?? (node.props["LayoutFlags"] ?? "")).trimmingCharacters(in: CharacterSet(charactersIn: "# ")).lowercased()
    var xProp = flagsRaw.contains("all") || flagsRaw.contains("positionproportional") || flagsRaw.contains("xproportional")
    var yProp = flagsRaw.contains("all") || flagsRaw.contains("positionproportional") || flagsRaw.contains("yproportional")
    let wProp = flagsRaw.contains("all") || flagsRaw.contains("sizeproportional") || flagsRaw.contains("widthproportional")
    let hProp = flagsRaw.contains("all") || flagsRaw.contains("sizeproportional") || flagsRaw.contains("heightproportional")
    let boundsRaw = ssAsString((node.props["layoutBounds"] ?? nil) ?? (node.props["LayoutBounds"] ?? ""))
    let parts = boundsRaw.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
    func coord(_ s: String) -> Double? {
        if s.isEmpty || s.caseInsensitiveCompare("AutoSize") == .orderedSame || s == "-1" { return nil }
        return Double(s)
    }
    var x = 0.0, y = 0.0, w = -1.0, h = -1.0
    if parts.count >= 2, let px = coord(parts[0]), let py = coord(parts[1]) {
        x = px; y = py
        if parts.count >= 4 {
            if let pw = coord(parts[2]) { w = pw }
            if let ph = coord(parts[3]) { h = ph }
        }
        if flagsRaw.isEmpty && x >= 0 && x <= 1 && y >= 0 && y <= 1 {
            xProp = true; yProp = true
        }
    }
    return SsAbsoluteBounds(x: x, y: y, w: w, h: h, xProp: xProp, yProp: yProp, wProp: wProp, hProp: hProp)
}

private func ssOverlayAlignment(_ node: TalkDSLWidget) -> Alignment {
    let h = ssAsString(node.props["alignment"] ?? "").lowercased()
    let v = ssAsString((node.props["verticalAlignment"] ?? nil) ?? (node.props["vAlign"] ?? "")).lowercased()
    let horizontal: HorizontalAlignment =
        (h.contains("end") || h.contains("right") || h.contains("trail")) ? .trailing
        : (h.contains("start") || h.contains("left") || h.contains("lead")) ? .leading
        : .center
    let vertical: VerticalAlignment =
        (v.contains("bottom") || v.contains("end")) ? .bottom
        : (v.contains("top") || v.contains("start")) ? .top
        : .center
    return Alignment(horizontal: horizontal, vertical: vertical)
}

private var ssThemeIsDark = false

private func ssResolveThemeColor(_ raw: String) -> String {
    func grab(_ name: String) -> String? {
        guard let range = raw.range(of: name + "=", options: .caseInsensitive) else { return nil }
        var rest = raw[range.upperBound...]
        while rest.first == " " { rest = rest.dropFirst() }
        let end = rest.firstIndex(where: { $0 == "," || $0 == "}" }) ?? rest.endIndex
        let value = rest[..<end].trimmingCharacters(in: .whitespaces)
        return value.isEmpty ? nil : value
    }
    if ssThemeIsDark {
        return grab("Dark") ?? grab("Default") ?? grab("Light") ?? raw
    }
    return grab("Light") ?? grab("Default") ?? grab("Dark") ?? raw
}

private func ssEdgeInsets(_ value: Any?) -> EdgeInsets? {
    guard let value else { return nil }
    let parts = ssAsString(value).split(separator: ",").compactMap {
        Double($0.trimmingCharacters(in: .whitespaces))
    }
    switch parts.count {
    case 1:
        return EdgeInsets(top: parts[0], leading: parts[0], bottom: parts[0], trailing: parts[0])
    case 2:
        return EdgeInsets(top: parts[1], leading: parts[0], bottom: parts[1], trailing: parts[0])
    case 4:
        return EdgeInsets(top: parts[1], leading: parts[0], bottom: parts[3], trailing: parts[2])
    default:
        return nil
    }
}

private func ssIosFontName(_ family: String) -> String {
    let key = family.lowercased().replacingOccurrences(of: " ", with: "")
    if key.contains("fluent") { return "FluentSystemIcons-Regular" }
    if key.contains("opensans") && key.contains("semibold") { return "OpenSans-Semibold" }
    if key.contains("opensans") { return "OpenSans-Regular" }
    if key.contains("segoe") { return "SegoeUI-Semibold" }
    return family
}

private struct SsDoughnutSlice {
    let title: String
    let value: Double
    let color: Color
}

private func ssDoughnutSlices(_ raw: Any?) -> [SsDoughnutSlice] {
    let list = (raw as? [Any?]) ?? ssCoerceList(raw)
    var slices: [SsDoughnutSlice] = []
    for item in list {
        let title = ssAsString(ssDictGet(item, "title")).trimmingCharacters(in: .whitespaces)
        let value = ssDouble(ssDictGet(item, "value") ?? ssDictGet(item, "count"))
        if title.isEmpty || value <= 0 { continue }
        let color = ssColor(ssDictGet(item, "color")) ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
        slices.append(SsDoughnutSlice(title: title, value: value, color: color))
    }
    return slices
}

private func ssDictGet(_ item: Any?, _ key: String) -> Any? {
    if let map = item as? [String: Any?] {
        return map[key] ?? nil
    }
    if let map = item as? [String: Any] {
        return map[key]
    }
    if let map = item as? NSDictionary {
        return map[key]
    }
    return nil
}

private struct SsDatePickerView: View {
    // HOST_PARITY: DatePickerNativeDialog
    let node: TalkDSLWidget
    @State private var fallbackDate: Date = Date()

    private static func parseDate(_ raw: String) -> Date? {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        for pattern in ["yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy"] {
            let f = DateFormatter()
            f.locale = Locale(identifier: "en_US_POSIX")
            f.dateFormat = pattern
            if let d = f.date(from: trimmed) { return d }
        }
        return nil
    }

    private static func toIso(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd"
        return f.string(from: date)
    }

    var body: some View {
        let raw = ssAsString((node.props["value"] ?? nil) ?? (node.props["date"] ?? ""))
        let onChange = node.props["onChange"] ?? nil
        let binding = Binding<Date>(
            get: { Self.parseDate(raw) ?? fallbackDate },
            set: { next in
                fallbackDate = next
                if onChange != nil {
                    _ = ssCallBlock(onChange, Self.toIso(next))
                }
            }
        )
        return SwiftUI.DatePicker("", selection: binding, displayedComponents: [.date])
            .labelsHidden()
    }
}

private struct SsTimePickerView: View {
    // HOST_PARITY: TimePickerNativeDialog
    let node: TalkDSLWidget
    @State private var fallbackTime: Date = Calendar.current.date(bySettingHour: 9, minute: 0, second: 0, of: Date()) ?? Date()

    private static func parseTime(_ raw: String) -> Date? {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        for pattern in ["h:mm:ss a", "h:mm a", "HH:mm:ss", "HH:mm"] {
            let f = DateFormatter()
            f.locale = Locale(identifier: "en_US_POSIX")
            f.dateFormat = pattern
            if let d = f.date(from: trimmed) { return d }
        }
        return nil
    }

    private static func formatTime(_ date: Date, format: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = format == "T" ? "h:mm:ss a" : "h:mm a"
        return f.string(from: date)
    }

    var body: some View {
        let raw = ssAsString((node.props["value"] ?? nil) ?? (node.props["time"] ?? ""))
        let fmt = ssAsString(node.props["format"] ?? "")
        let onChange = node.props["onChange"] ?? nil
        let binding = Binding<Date>(
            get: { Self.parseTime(raw) ?? fallbackTime },
            set: { next in
                fallbackTime = next
                if onChange != nil {
                    _ = ssCallBlock(onChange, Self.formatTime(next, format: fmt))
                }
            }
        )
        return SwiftUI.DatePicker("", selection: binding, displayedComponents: [.hourAndMinute])
            .labelsHidden()
    }
}

private struct SsPickerView: View {
    // HOST_PARITY: PickerControl
    let node: TalkDSLWidget
    @State private var fallbackSelected: String = ""

    var body: some View {
        let items = (((node.props["items"] ?? nil) as? [Any?]) ?? []).map { ssAsString($0) }.filter { !$0.isEmpty }
        let selected = ssAsString(node.props["selectedItem"] ?? "")
        let title = ssAsString((node.props["title"] ?? nil) ?? (node.props["placeholder"] ?? ""))
        let onSelect = (node.props["onSelect"] ?? nil) ?? (node.props["onChange"] ?? nil)
        let current = (!selected.isEmpty && onSelect != nil) ? selected : fallbackSelected
        let labelText = !current.isEmpty ? current : (!title.isEmpty ? title : "Select…")
        return SwiftUI.Menu {
            ForEach(items, id: \.self) { item in
                SwiftUI.Button(item) {
                    fallbackSelected = item
                    if onSelect != nil { _ = ssCallBlock(onSelect, item) }
                }
            }
        } label: {
            HStack {
                Text(labelText)
                    .foregroundColor(current.isEmpty ? Color.gray : Color.primary)
                Spacer()
                Text("▾").foregroundColor(Color.secondary)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 10)
            .background(RoundedRectangle(cornerRadius: 10).stroke(Color.gray.opacity(0.4), lineWidth: 1))
        }
    }
}

private struct SsScrollUnboundedHeightKey: EnvironmentKey {
    static let defaultValue = false
}

private extension EnvironmentValues {
    var ssScrollUnboundedHeight: Bool {
        get { self[SsScrollUnboundedHeightKey.self] }
        set { self[SsScrollUnboundedHeightKey.self] = newValue }
    }
}

private struct SsGridCellPlace {
    let row: Int
    let col: Int
    let rowSpan: Int
    let colSpan: Int
}

/// Wraps star/auto rows to child height when a vertical ScrollView proposes unbounded height.
private struct SsGridWrapLayout: Layout {
    var spacing: CGFloat
    var colTracks: [SsGridView.Track]
    var rowCount: Int
    var colCount: Int
    var cells: [SsGridCellPlace]

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width ?? 320
        let measured = measure(width: width, subviews: subviews)
        let height = measured.rowHeights.reduce(0, +) + spacing * CGFloat(max(0, rowCount - 1))
        return CGSize(width: width, height: height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let measured = measure(width: bounds.width, subviews: subviews)
        let colOffsets = offsets(measured.colWidths)
        let rowOffsets = offsets(measured.rowHeights)
        for (i, sub) in subviews.enumerated() {
            guard i < cells.count else { continue }
            let cell = cells[i]
            let cw = span(measured.colWidths, start: cell.col, count: cell.colSpan)
            let ch = span(measured.rowHeights, start: cell.row, count: cell.rowSpan)
            sub.place(
                at: CGPoint(x: bounds.minX + colOffsets[cell.col], y: bounds.minY + rowOffsets[cell.row]),
                proposal: ProposedViewSize(width: max(0, cw), height: max(0, ch))
            )
        }
    }

    private func measure(width: CGFloat, subviews: Subviews) -> (colWidths: [CGFloat], rowHeights: [CGFloat]) {
        let colGaps = spacing * CGFloat(max(0, colCount - 1))
        var colWidths = Array(repeating: CGFloat(0), count: colCount)
        var fixedAutoW: CGFloat = 0
        var starSumW: CGFloat = 0
        for c in 0..<colCount {
            switch colTracks[c] {
            case .fixed(let f):
                colWidths[c] = f
                fixedAutoW += f
            case .auto:
                var best: CGFloat = 0
                for (i, sub) in subviews.enumerated() where i < cells.count && cells[i].col == c && cells[i].colSpan == 1 {
                    best = max(best, sub.sizeThatFits(.unspecified).width)
                }
                colWidths[c] = best
                fixedAutoW += best
            case .star(let w):
                starSumW += w
            }
        }
        let availW = max(0, width - colGaps - fixedAutoW)
        if starSumW > 0 {
            for c in 0..<colCount {
                if case .star(let w) = colTracks[c] {
                    colWidths[c] = availW * (w / starSumW)
                }
            }
        }
        var rowHeights = Array(repeating: CGFloat(0), count: rowCount)
        for r in 0..<rowCount {
            var best: CGFloat = 0
            for (i, sub) in subviews.enumerated() where i < cells.count && cells[i].row == r && cells[i].rowSpan == 1 {
                let cw = span(colWidths, start: cells[i].col, count: cells[i].colSpan)
                let h = sub.sizeThatFits(ProposedViewSize(width: max(0, cw), height: nil)).height
                best = max(best, h)
            }
            rowHeights[r] = best
        }
        return (colWidths, rowHeights)
    }

    private func span(_ sizes: [CGFloat], start: Int, count: Int) -> CGFloat {
        var sum = spacing * CGFloat(max(0, count - 1))
        for i in start..<min(sizes.count, start + count) { sum += sizes[i] }
        return sum
    }

    private func offsets(_ sizes: [CGFloat]) -> [CGFloat] {
        var res = Array(repeating: CGFloat(0), count: sizes.count)
        for i in 1..<sizes.count { res[i] = res[i - 1] + sizes[i - 1] + spacing }
        return res
    }
}

private struct SsGridView: View {
    // HOST_PARITY: Grid2DTracksAndSpans
    // HOST_PARITY: GridSpanAutoColumn — auto tracks keep a fallback width for row-spanning cells.
    // HOST_PARITY: GridStarRowInScroll — star rows wrap inside a vertical ScrollView.
    let node: TalkDSLWidget
    let render: (TalkDSLWidget) -> AnyView
    @Environment(\.ssScrollUnboundedHeight) private var scrollUnboundedHeight

    enum Track { case auto, fixed(CGFloat), star(CGFloat) }

    private static func parseTracks(_ spec: String, count: Int) -> [Track] {
        let parts = spec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        return (0..<max(1, count)).map { i in
            let token = i < parts.count ? parts[i] : "*"
            if token.lowercased() == "auto" { return .auto }
            if token == "*" { return .star(1) }
            if token.hasSuffix("*"), let w = Double(token.dropLast()), w > 0 { return .star(CGFloat(w)) }
            if let f = Double(token) { return .fixed(CGFloat(max(0, f))) }
            return .star(1)
        }
    }

    var body: some View {
        let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 0))
        let colSpec = ssAsString(node.props["columnWidths"] ?? "")
        let rowSpec = ssAsString(node.props["rowHeights"] ?? "")
        let visible = node.children.filter { child in
            guard let v = child.props["visible"] ?? nil else { return true }
            return ssBool(v)
        }
        let declCols = colSpec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.count
        let declRows = rowSpec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.count
        var colCount = max(1, Int(ssDouble(node.props["columns"] ?? 1)), declCols)
        var rowCount = max(1, Int(ssDouble(node.props["rows"] ?? 1)), declRows)
        for child in visible {
            let r = max(0, Int(ssDouble(child.props["row"] ?? 0)))
            let c = max(0, Int(ssDouble(child.props["column"] ?? 0)))
            let rs = max(1, Int(ssDouble(child.props["rowSpan"] ?? 1)))
            let cs = max(1, Int(ssDouble(child.props["columnSpan"] ?? 1)))
            if r + rs > rowCount { rowCount = r + rs }
            if c + cs > colCount { colCount = c + cs }
        }
        let colTracks = Self.parseTracks(colSpec, count: colCount)
        let rowTracks = Self.parseTracks(rowSpec, count: rowCount)
        let places: [SsGridCellPlace] = visible.enumerated().map { idx, child in
            let r = min(max(0, Int(ssDouble(child.props["row"] ?? 0))), rowCount - 1)
            let cRaw = child.props["column"] != nil ? Int(ssDouble(child.props["column"] ?? 0)) : (rowCount == 1 ? idx : 0)
            let c = min(max(0, cRaw), colCount - 1)
            let rs = min(max(1, Int(ssDouble(child.props["rowSpan"] ?? 1))), rowCount - r)
            let cs = min(max(1, Int(ssDouble(child.props["columnSpan"] ?? 1))), colCount - c)
            return SsGridCellPlace(row: r, col: c, rowSpan: rs, colSpan: cs)
        }
        if scrollUnboundedHeight {
            return AnyView(
                SsGridWrapLayout(
                    spacing: spacing,
                    colTracks: colTracks,
                    rowCount: rowCount,
                    colCount: colCount,
                    cells: places
                ) {
                    ForEach(Array(visible.enumerated()), id: \.offset) { _, child in
                        render(child)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .topLeading)
            )
        }
        return AnyView(GeometryReader { geo in
            let colGaps = spacing * CGFloat(max(0, colCount - 1))
            let rowGaps = spacing * CGFloat(max(0, rowCount - 1))
            let colWidths = Self.resolve(tracks: colTracks, total: max(0, geo.size.width - colGaps), autoFallback: 110)
            let rowHeights = Self.resolve(tracks: rowTracks, total: max(0, geo.size.height - rowGaps), autoFallback: 40)
            let colOffsets = Self.offsets(sizes: colWidths, gap: spacing)
            let rowOffsets = Self.offsets(sizes: rowHeights, gap: spacing)
            ZStack(alignment: .topLeading) {
                ForEach(Array(visible.enumerated()), id: \.offset) { idx, child in
                    let r = min(max(0, Int(ssDouble(child.props["row"] ?? 0))), rowCount - 1)
                    let cRaw = child.props["column"] != nil ? Int(ssDouble(child.props["column"] ?? 0)) : (rowCount == 1 ? idx : 0)
                    let c = min(max(0, cRaw), colCount - 1)
                    let rs = min(max(1, Int(ssDouble(child.props["rowSpan"] ?? 1))), rowCount - r)
                    let cs = min(max(1, Int(ssDouble(child.props["columnSpan"] ?? 1))), colCount - c)
                    let cw = colWidths[c..<(c + cs)].reduce(0, +) + spacing * CGFloat(max(0, cs - 1))
                    let ch = rowHeights[r..<(r + rs)].reduce(0, +) + spacing * CGFloat(max(0, rs - 1))
                    render(child)
                        .frame(width: max(0, cw), height: max(0, ch), alignment: ssOverlayAlignment(child))
                        .offset(x: colOffsets[c], y: rowOffsets[r])
                }
            }
            .frame(width: geo.size.width, height: geo.size.height, alignment: .topLeading)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        )
    }

    private static func resolve(tracks: [Track], total: CGFloat, autoFallback: CGFloat) -> [CGFloat] {
        var out = Array(repeating: CGFloat(0), count: tracks.count)
        var used: CGFloat = 0
        var starSum: CGFloat = 0
        for (i, t) in tracks.enumerated() {
            switch t {
            case .fixed(let f): out[i] = f; used += f
            case .auto: out[i] = autoFallback; used += autoFallback
            case .star(let w): starSum += w
            }
        }
        let avail = max(0, total - used)
        if starSum > 0 {
            for (i, t) in tracks.enumerated() {
                if case .star(let w) = t { out[i] = avail * (w / starSum) }
            }
        }
        return out
    }

    private static func offsets(sizes: [CGFloat], gap: CGFloat) -> [CGFloat] {
        var res = Array(repeating: CGFloat(0), count: sizes.count)
        for i in 1..<sizes.count { res[i] = res[i - 1] + sizes[i - 1] + gap }
        return res
    }
}

private struct SsStepperView: View {
    // HOST_PARITY: StepperControl
    let node: TalkDSLWidget
    @State private var fallbackVal: Double = 0

    var body: some View {
        let rawMin = ssDouble(node.props["min"] ?? 0)
        let rawMax = ssDouble(node.props["max"] ?? 100)
        let lo = min(rawMin, rawMax)
        let hi = max(rawMin, rawMax)
        let rawStep = ssDouble(node.props["increment"] ?? 1)
        let step = rawStep > 0 ? rawStep : 1
        let hasPropVal = node.props["value"] != nil
        let propVal = min(max(ssDouble(node.props["value"] ?? lo), lo), hi)
        let onChange = node.props["onChange"] ?? nil
        let binding = Binding<Double>(
            get: { (onChange != nil && hasPropVal) ? propVal : min(max(fallbackVal, lo), hi) },
            set: { next in
                let clamped = (min(max(next, lo), hi) * 10000.0).rounded() / 10000.0
                fallbackVal = clamped
                if onChange != nil { _ = ssCallBlock(onChange, clamped) }
            }
        )
        return SwiftUI.Stepper("", value: binding, in: lo...hi, step: step)
            .labelsHidden()
    }
}

private struct SsDoughnutChart: View {
    let node: TalkDSLWidget
    var body: some View {
        let height = CGFloat(ssDouble(node.props["height"] ?? 200))
        let slices = ssDoughnutSlices(node.props["slices"] ?? nil)
        Canvas { context, size in
            let total = slices.reduce(0.0) { $0 + $1.value }
            guard total > 0 else { return }
            let outer = min(size.width, size.height) * 0.30
            let thickness = outer * 0.32
            let radius = outer - thickness / 2
            let center = CGPoint(x: size.width / 2, y: size.height / 2)
            var start = 0.0
            let label = ssThemeIsDark
                ? Color(red: 195.0/255.0, green: 195.0/255.0, blue: 195.0/255.0)
                : Color(red: 13.0/255.0, green: 13.0/255.0, blue: 13.0/255.0)
            for slice in slices {
                let sweep = slice.value / total * 360.0
                var arc = Path()
                arc.addArc(
                    center: center,
                    radius: radius,
                    startAngle: .degrees(start),
                    endAngle: .degrees(start + sweep),
                    clockwise: true
                )
                context.stroke(arc, with: .color(slice.color), style: StrokeStyle(lineWidth: thickness, lineCap: .butt))
                let mid = (start + sweep / 2) * Double.pi / 180
                let edge = CGPoint(
                    x: center.x + (radius + thickness / 2) * cos(mid),
                    y: center.y + (radius + thickness / 2) * sin(mid)
                )
                let right = cos(mid) >= 0
                let end = CGPoint(x: edge.x + (right ? 28 : -28), y: edge.y)
                var line = Path()
                line.move(to: edge)
                line.addLine(to: end)
                context.stroke(line, with: .color(slice.color), lineWidth: 3)
                let count = abs(slice.value - slice.value.rounded()) < 0.001
                    ? String(Int(slice.value.rounded()))
                    : String(slice.value)
                let resolved = context.resolve(
                    Text("\(slice.title): \(count)").font(.system(size: 14)).foregroundColor(label)
                )
                let textWidth = resolved.measure(in: size).width
                let origin = CGPoint(x: right ? end.x + 8 : end.x - 8 - textWidth, y: end.y - 8)
                context.draw(resolved, at: origin, anchor: .topLeading)
                start += sweep
            }
        }
        .frame(maxWidth: .infinity)
        .frame(height: height)
    }
}

private struct SsRadialGaugeChart: View {
    let node: TalkDSLWidget
    var body: some View {
        // HOST_PARITY: RadialGaugeChart
        let minV = ssDouble(node.props["minimum"] ?? 60)
        let maxV = max(ssDouble(node.props["maximum"] ?? 90), minV + 1)
        let current = ssDouble(node.props["current"] ?? 71)
        let desired = ssDouble(node.props["desired"] ?? 76)
        let unit = ssAsString(node.props["unit"] ?? "°")
        Canvas { context, size in
            let range = maxV - minV
            func sweep(_ value: Double) -> Double { 180.0 * min(max((value - minV) / range, 0), 1) }
            let scale = size.width / 465.0
            let stroke = max(4.0, scale * 28.0)
            let radius = max(18.0, size.width / 2.0 - 4.0 * stroke)
            let cx = size.width / 2
            let cy = size.height / 2.0 + radius / 3.7
            let fontSize = max(9.0, 24.0 * scale)
            let captionMargin = 12.0
            func arc(_ sweepDeg: Double, _ color: Color) {
                guard sweepDeg > 0.2 else { return }
                var path = Path()
                path.addArc(center: CGPoint(x: cx, y: cy), radius: radius, startAngle: .degrees(180), endAngle: .degrees(180 + sweepDeg), clockwise: true)
                context.stroke(path, with: .color(color), style: StrokeStyle(lineWidth: stroke, lineCap: .round))
            }
            arc(180, Color(red: 212/255, green: 212/255, blue: 212/255))
            if desired >= current {
                arc(sweep(desired), Color(red: 55/255, green: 141/255, blue: 147/255))
                arc(sweep(current), Color(red: 23/255, green: 74/255, blue: 81/255))
            } else {
                arc(sweep(current), Color(red: 23/255, green: 74/255, blue: 81/255))
                arc(sweep(desired), Color(red: 55/255, green: 141/255, blue: 147/255))
            }
            func label(_ text: String, _ color: Color, _ x: CGFloat, _ y: CGFloat) {
                let resolved = context.resolve(Text(text).font(.system(size: fontSize, weight: .bold)).foregroundColor(color))
                context.draw(resolved, at: CGPoint(x: x, y: y), anchor: .center)
            }
            label("\(Int(minV.rounded()))\(unit)", .black, cx - radius - stroke - captionMargin, cy)
            label("\(Int(((minV + maxV) / 2).rounded()))\(unit)", .black, cx, cy - radius - stroke - 2 * scale)
            label("\(Int(maxV.rounded()))\(unit)", .black, cx + radius + stroke + captionMargin, cy)
            label("Current: \(Int(current.rounded()))\(unit)", Color(red: 23/255, green: 74/255, blue: 81/255), cx, cy - radius * 1.8 / 4)
            label("Desired: \(Int(desired.rounded()))\(unit)", Color(red: 55/255, green: 141/255, blue: 147/255), cx, cy - radius * 0.9 / 4)
        }
        .frame(maxWidth: .infinity, minHeight: 88, maxHeight: .infinity)
    }
}

private struct SsBarGaugeChart: View {
    let node: TalkDSLWidget
    var body: some View {
        // HOST_PARITY: BarGaugeChart
        let minV = ssDouble(node.props["minimum"] ?? 0)
        let maxV = max(ssDouble(node.props["maximum"] ?? 100), minV + 1)
        let current = ssDouble(node.props["current"] ?? 80)
        let unit = ssAsString(node.props["unit"] ?? "%")
        Canvas { context, size in
            let pct = min(max((current - minV) / (maxV - minV), 0), 1)
            let scale = size.width / 465.0
            let stroke = max(4.0, scale * 21.0)
            let y = size.height / 2.0 - stroke + 16
            var track = Path()
            track.move(to: CGPoint(x: 0, y: y))
            track.addLine(to: CGPoint(x: size.width, y: y))
            context.stroke(track, with: .color(Color(red: 212/255, green: 212/255, blue: 212/255)), style: StrokeStyle(lineWidth: stroke, lineCap: .round))
            if pct > 0 {
                var fill = Path()
                fill.move(to: CGPoint(x: 0, y: y))
                fill.addLine(to: CGPoint(x: size.width * pct, y: y))
                context.stroke(fill, with: .color(Color(red: 23/255, green: 74/255, blue: 81/255)), style: StrokeStyle(lineWidth: stroke, lineCap: .round))
            }
            let resolved = context.resolve(Text("\(Int(current.rounded()))\(unit)").font(.system(size: max(9.0, 16.0 * scale), weight: .bold)).foregroundColor(Color(red: 40/255, green: 55/255, blue: 72/255)))
            context.draw(resolved, at: CGPoint(x: size.width / 2 + stroke - 12, y: size.height / 2 + 16), anchor: .center)
        }
        .frame(maxWidth: .infinity, minHeight: 56, maxHeight: .infinity)
    }
}

public func ssColor(_ value: Any?) -> Color? {
    guard let v = value else { return nil }
    var raw = ((v as? TalkDSLSymbol)?.name ?? ssAsString(v)).trimmingCharacters(in: .whitespacesAndNewlines)
    if raw.lowercased().contains("appthemebinding") {
        raw = ssResolveThemeColor(raw)
    }
    switch raw.lowercased() {
    case "blue": return .blue
    case "red": return .red
    case "green": return .green
    case "yellow": return .yellow
    case "orange": return .orange
    case "purple": return .purple
    case "pink": return .pink
    case "gray", "grey": return .gray
    case "white": return .white
    case "black": return .black
    case "clear", "transparent": return .clear
    case "cyan": return .cyan
    case "teal": return .teal
    case "indigo": return .indigo
    case "mint": return .mint
    case "brown": return .brown
    default:
        let hex = raw.hasPrefix("#") ? String(raw.dropFirst()) : raw
        if hex.count == 8, let n = UInt64(hex, radix: 16) {
            let a = Double((n >> 24) & 0xFF) / 255.0
            let r = Double((n >> 16) & 0xFF) / 255.0
            let g = Double((n >> 8) & 0xFF) / 255.0
            let b = Double(n & 0xFF) / 255.0
            return Color(.sRGB, red: r, green: g, blue: b, opacity: a)
        }
        if hex.count == 6, let n = UInt64(hex, radix: 16) {
            let r = Double((n >> 16) & 0xFF) / 255.0
            let g = Double((n >> 8) & 0xFF) / 255.0
            let b = Double(n & 0xFF) / 255.0
            return Color(red: r, green: g, blue: b)
        }
        return nil
    }
}

/// TextField borders: borderColor = idle, focusBorderColor = focused.
/// multiline: true → TextEditor (MAUI Editor); typing starts at the top of a tall field.
/// searchBar: magnifier + Clear (×) when text is present (HOST_PARITY: SearchBarClearButton).
/// HOST_PARITY: SearchBarTextFieldInPlacePatch — @Binding keeps the field across onChange rebuilds.
/// HOST_PARITY: TextFieldPropertyTrigger — focusBackgroundColor: / focusForegroundColor: /
/// focusPlaceholderColor: apply while FocusState is true (MAUI Trigger Property=IsFocused).
private struct FocusBorderTextField: View {
    let placeholder: String
    @Binding var text: String
    let idleBorder: Color?
    let focusBorder: Color?
    let onSubmit: () -> Void
    var multiline: Bool = false
    var searchBar: Bool = false
    var idleBackground: Color? = nil
    var focusBackground: Color? = nil
    var idleForeground: Color? = nil
    var focusForeground: Color? = nil
    var idlePlaceholder: Color? = nil
    var focusPlaceholder: Color? = nil
    @FocusState private var focused: Bool

    private var activeBorder: Color? {
        focused ? (focusBorder ?? idleBorder) : idleBorder
    }

    private var lineWidth: CGFloat {
        guard activeBorder != nil else { return 0 }
        return (focused && focusBorder != nil) ? 3 : 2
    }

    private var activeFill: Color? {
        focused ? (focusBackground ?? idleBackground) : idleBackground
    }

    private var activeInk: Color {
        focused
            ? (focusForeground ?? idleForeground ?? Color(white: 0.1))
            : (idleForeground ?? Color(white: 0.1))
    }

    private var activeHint: Color {
        focused
            ? (focusPlaceholder ?? idlePlaceholder ?? Color(white: 0.55))
            : (idlePlaceholder ?? Color(white: 0.55))
    }

    var body: some View {
        Group {
            if multiline {
                ZStack(alignment: .topLeading) {
                    if text.isEmpty {
                        Text(placeholder)
                            .foregroundColor(activeHint)
                            .padding(.horizontal, 4)
                            .padding(.vertical, 8)
                    }
                    TextEditor(text: $text)
                        .scrollContentBackground(.hidden)
                        .foregroundColor(activeInk)
                        .frame(minHeight: 120, maxHeight: .infinity, alignment: .topLeading)
                }
            } else if searchBar {
                HStack(spacing: 6) {
                    Text("⌕")
                        .foregroundColor(Color(white: 0.55))
                    SwiftUI.TextField(placeholder, text: $text)
                        .textFieldStyle(.plain)
                        .foregroundColor(activeInk)
                        .onSubmit(onSubmit)
                    if !text.isEmpty {
                        Button(action: { text = "" }) {
                            Text("✕")
                                .foregroundColor(Color(white: 0.55))
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 8)
                .padding(.vertical, 8)
                .background(activeFill ?? Color(white: 0.96))
                .cornerRadius(10)
            } else {
                SwiftUI.TextField(placeholder, text: $text)
                    .textFieldStyle(.plain)
                    .foregroundColor(activeInk)
                    .padding(8)
                    .background(activeFill ?? Color(white: 0.96))
                    .cornerRadius(6)
                    .onSubmit(onSubmit)
            }
        }
        .focused($focused)
        .overlay(
            RoundedRectangle(cornerRadius: searchBar ? 10 : 6)
                .stroke(activeBorder ?? Color.clear, lineWidth: lineWidth)
        )
    }
}

public struct TalkDSLWidgetView: View {
    public let node: TalkDSLWidget
    public init(_ node: TalkDSLWidget) { self.node = node }
    public var body: some View { renderNode(node) }

    private func renderNode(_ node: TalkDSLWidget, stretch: Bool = false) -> AnyView {
        if let stored = node.props["visible"], let value = stored, !ssBool(value) {
            return AnyView(EmptyView())
        }
        if let stored = node.props["userAppTheme"], let theme = stored {
            ssThemeIsDark = ssAsString(theme).lowercased().contains("dark")
        }
        var base: AnyView
        switch node.kind {
        case "VerticalStack", "Card":
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            // equalChildren + rowWeight: the shell title stays content height (weight 0)
            // and the page scroll takes the rest. A plain VStack lets a ScrollView
            // squeeze that title to nothing and draw the heading through it.
            let equal = ssBool(node.props["equalChildren"] ?? nil)
            base = AnyView(VStack(alignment: .leading, spacing: spacing) {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    let specified = child.props["rowWeight"] ?? nil
                    let weight = equal ? (specified == nil ? 1.0 : ssDouble(specified)) : 0.0
                    let childAlignRaw = ssAsString(child.props["alignment"] ?? "").lowercased()
                    if weight > 0 {
                        renderNode(child)
                            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                    } else if childAlignRaw.contains("center") {
                        renderNode(child)
                            .frame(maxWidth: .infinity, alignment: .center)
                    } else if childAlignRaw.contains("right") || childAlignRaw.contains("end") || childAlignRaw.contains("trailing") {
                        renderNode(child)
                            .frame(maxWidth: .infinity, alignment: .trailing)
                    } else {
                        renderNode(child)
                    }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: equal ? .infinity : nil, alignment: .topLeading))
        case "ResponsiveStack":
            // HOST_PARITY: ResponsiveStackOrientation
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            let bp = ssDouble(node.props["breakpoint"] ?? 800)
            if TalkDSLScreen.width >= Int(bp) {
                base = AnyView(HStack(alignment: .center, spacing: spacing) {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        let fixedW = child.props["width"] != nil || child.kind == "Image" || child.kind == "ImageButton" || child.kind == "Button" || child.kind == "RaisedButton"
                        if fixedW {
                            renderNode(child)
                        } else {
                            renderNode(child).frame(maxWidth: .infinity, alignment: .leading)
                        }
                    }
                })
            } else {
                // HOST_PARITY: ResponsiveStackVerticalFill — MAUI StackLayout children default to Fill.
                base = AnyView(VStack(alignment: .leading, spacing: spacing) {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        renderNode(child, stretch: child.kind == "Label")
                    }
                })
            }
        case "HorizontalStack":
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            base = AnyView(HStack(alignment: .center, spacing: spacing) {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    let fixedW = child.props["width"] != nil || child.kind == "Image" || child.kind == "ImageButton" || child.kind == "Button" || child.kind == "RaisedButton"
                    if fixedW {
                        renderNode(child)
                    } else {
                        renderNode(child).frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            })
        case "AbsoluteLayout":
            // HOST_PARITY: AbsoluteLayout Canvas PositionProportional
            let minH = CGFloat(ssDouble(node.props["minHeight"] ?? 220))
            base = AnyView(
                GeometryReader { geo in
                    let hostW = geo.size.width
                    let hostH = max(geo.size.height, minH)
                    ZStack(alignment: .topLeading) {
                        ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                            let b = ssParseAbsoluteBounds(child)
                            let childW: CGFloat? = b.w >= 0 ? CGFloat(b.wProp ? b.w * Double(hostW) : b.w) : nil
                            let childH: CGFloat? = b.h >= 0 ? CGFloat(b.hProp ? b.h * Double(hostH) : b.h) : nil
                            let fx = b.xProp ? CGFloat(b.x) : 0
                            let fy = b.yProp ? CGFloat(b.y) : 0
                            renderNode(child)
                                .frame(width: childW, height: childH, alignment: .topLeading)
                                .frame(
                                    maxWidth: .infinity,
                                    maxHeight: .infinity,
                                    alignment: Alignment(
                                        horizontal: fx <= 0.01 ? .leading : (fx >= 0.99 ? .trailing : .center),
                                        vertical: fy <= 0.01 ? .top : (fy >= 0.99 ? .bottom : .center)
                                    )
                                )
                                .offset(
                                    x: b.xProp ? (fx > 0.01 && fx < 0.99 ? (fx - 0.5) * hostW : 0) : CGFloat(b.x),
                                    y: b.yProp ? (fy > 0.01 && fy < 0.99 ? (fy - 0.5) * hostH : 0) : CGFloat(b.y)
                                )
                        }
                    }
                    .frame(width: hostW, height: hostH, alignment: .topLeading)
                    .clipped()
                }
                .frame(maxWidth: .infinity, minHeight: minH, maxHeight: .infinity)
            )
        case "ProgressBar":
            // HOST_PARITY: ProgressBarControl
            let pbMin = ssDouble(node.props["min"] ?? node.props["minimum"] ?? 0)
            let pbMaxRaw = ssDouble(node.props["max"] ?? node.props["maximum"] ?? 1)
            let pbMax = pbMaxRaw > pbMin ? pbMaxRaw : pbMin + 1
            let pbVal = min(max(ssDouble(node.props["progress"] ?? node.props["value"] ?? pbMin), pbMin), pbMax)
            let pbAccent = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            base = AnyView(
                SwiftUI.ProgressView(value: pbVal - pbMin, total: pbMax - pbMin)
                    .tint(pbAccent)
            )
        case "WrapStack":
            // HOST_PARITY: WrapStackLayout
            let wrapGap = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            base = AnyView(
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 100), spacing: wrapGap)], spacing: wrapGap) {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        renderNode(child)
                    }
                }
            )
        case "Grid":
            // HOST_PARITY: Grid2DTracksAndSpans
            base = AnyView(SsGridView(node: node, render: { renderNode($0) }))
        case "Overlay":
            // A child with alignment is a layer (hamburger, title, + button).
            // The unaligned child is the page and sizes the stack. Giving every
            // child maxHeight and centering it clips the title into the heading.
            let layers = node.children.filter(ssOverlayPositioned)
            let bases = node.children.filter { !ssOverlayPositioned($0) }
            let fillHeight = layers.contains { child in
                let v = ssAsString((child.props["verticalAlignment"] ?? nil) ?? (child.props["vAlign"] ?? "")).lowercased()
                return v.contains("bottom") || v.contains("end")
            }
            if bases.isEmpty {
                base = AnyView(
                    ZStack {
                        ForEach(Array(layers.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                                .frame(maxWidth: .infinity, alignment: ssOverlayAlignment(child))
                        }
                    }
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .center)
                )
            } else {
                base = AnyView(
                    ZStack(alignment: .topLeading) {
                        ForEach(Array(bases.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                                .frame(
                                    maxWidth: .infinity,
                                    maxHeight: fillHeight ? .infinity : nil,
                                    alignment: .topLeading
                                )
                        }
                        ForEach(Array(layers.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                                .frame(
                                    maxWidth: .infinity,
                                    maxHeight: fillHeight ? .infinity : nil,
                                    alignment: ssOverlayAlignment(child)
                                )
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: fillHeight ? .infinity : nil, alignment: .topLeading)
                )
            }
        case "DockPanel":
            // HOST_PARITY: DockPanelSpacingZero
            // spacing: 0 is an explicit gap. Unset spacing keeps MAUI DockLayout defaults 15 / 10.
            let hasSpacing = node.props["spacing"] != nil
            let gap = hasSpacing ? ssDouble(node.props["spacing"]!) : 0.0
            let hGap = node.props["horizontalSpacing"] != nil
                ? CGFloat(ssDouble(node.props["horizontalSpacing"]!))
                : CGFloat(hasSpacing ? gap : 15)
            let vGap = node.props["verticalSpacing"] != nil
                ? CGFloat(ssDouble(node.props["verticalSpacing"]!))
                : CGFloat(hasSpacing ? gap : 10)
            let fillH = ssBool(node.props["fillHeight"] ?? nil) || node.props["height"] != nil
            let tops = node.children.filter { ssDockEdge($0) == "top" }
            let bottoms = node.children.filter { ssDockEdge($0) == "bottom" }
            let lefts = node.children.filter { ssDockEdge($0) == "left" }
            let rights = node.children.filter { ssDockEdge($0) == "right" }
            let fills = node.children.filter {
                let edge = ssDockEdge($0)
                return edge == nil || edge == "fill" || edge == "center"
            }
            base = AnyView(
                VStack(spacing: vGap) {
                    ForEach(Array(tops.enumerated()), id: \.offset) { _, child in
                        renderNode(child).frame(maxWidth: .infinity, alignment: .topLeading)
                    }
                    HStack(spacing: hGap) {
                        ForEach(Array(lefts.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                        }
                        ForEach(Array(fills.enumerated()), id: \.offset) { _, child in
                            renderNode(child).frame(maxWidth: .infinity, maxHeight: fillH ? .infinity : nil, alignment: .topLeading)
                        }
                        ForEach(Array(rights.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: fillH ? .infinity : nil, alignment: .topLeading)
                    ForEach(Array(bottoms.enumerated()), id: \.offset) { _, child in
                        renderNode(child).frame(maxWidth: .infinity, alignment: .topLeading)
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: fillH ? .infinity : nil, alignment: .topLeading)
            )
        case "Hamburger":
            let bar = ssColor((node.props["color"] ?? nil) ?? (node.props["foregroundColor"] ?? nil))
                ?? Color(red: 13.0/255.0, green: 13.0/255.0, blue: 13.0/255.0)
            let hamburgerTap = node.props["onTap"] ?? nil
            base = AnyView(
                VStack(spacing: 5) {
                    ForEach(0..<3, id: \.self) { _ in
                        RoundedRectangle(cornerRadius: 1)
                            .fill(bar)
                            .frame(width: 18, height: 2)
                    }
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 10)
                .contentShape(Rectangle())
                .onTapGesture { _ = ssCallBlock(hamburgerTap) }
            )
        case "RefreshView":
            // HOST_PARITY: RefreshViewPointerPull — gesture pull only (not fling-as-refresh).
            let onRefresh = node.props["onRefresh"] ?? nil
            base = AnyView(
                Group {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        renderNode(child)
                    }
                }
                .refreshable {
                    _ = ssCallBlock(onRefresh)
                }
            )
        case "SwipeView":
            // HOST_PARITY: SwipeViewReveal — swipe left to reveal rightItems: (not always-visible Delete).
            base = AnyView(SsSwipeView(node: node, render: { renderNode($0) }))
        case "Ellipse":
            // HOST_PARITY: EllipseShape — MAUI Ellipse fill:/stroke: (true oval).
            let ew = CGFloat(ssDouble(node.props["width"] ?? 100))
            let eh = CGFloat(ssDouble(node.props["height"] ?? 100))
            let eFill = ssColor(node.props["fill"] ?? node.props["backgroundColor"] ?? nil)
            let eStroke = ssColor(node.props["stroke"] ?? node.props["borderColor"] ?? nil)
            let eThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? node.props["borderThickness"] ?? 0))
            base = AnyView(
                Ellipse()
                    .fill(eFill ?? Color.clear)
                    .overlay(
                        Ellipse()
                            .stroke(eStroke ?? Color.clear, lineWidth: (eStroke != nil && eThick <= 0) ? 4 : eThick)
                    )
                    .frame(width: ew, height: eh)
            )
        case "Line":
            // HOST_PARITY: LineShape — MAUI Shapes Line (x1/y1/x2/y2 + stroke).
            let lx1 = CGFloat(ssDouble(node.props["x1"] ?? 0))
            let ly1 = CGFloat(ssDouble(node.props["y1"] ?? 0))
            let lx2 = CGFloat(ssDouble(node.props["x2"] ?? 0))
            let ly2 = CGFloat(ssDouble(node.props["y2"] ?? 0))
            let lStroke = ssColor(node.props["stroke"] ?? node.props["strokeColor"] ?? "#F43F5E") ?? Color(red: 0.957, green: 0.247, blue: 0.369)
            var lThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? 4))
            if lThick <= 0 { lThick = 4 }
            let minX = min(lx1, lx2)
            let minY = min(ly1, ly2)
            let maxX = max(lx1, lx2)
            let maxY = max(ly1, ly2)
            let pad = lThick
            let lw = max(lThick * 2, maxX - minX + pad * 2)
            let lh = max(lThick * 2, maxY - minY + pad * 2)
            base = AnyView(
                Path { path in
                    path.move(to: CGPoint(x: lx1 - minX + pad, y: ly1 - minY + pad))
                    path.addLine(to: CGPoint(x: lx2 - minX + pad, y: ly2 - minY + pad))
                }
                .stroke(lStroke, style: StrokeStyle(lineWidth: lThick, lineCap: .round))
                .frame(width: lw, height: lh)
            )
        case "Polygon":
            // HOST_PARITY: PolygonShape — MAUI Shapes Polygon (points + fill/stroke).
            let ptsRaw = ssAsString(node.props["points"] ?? "")
            let tokens = ptsRaw.replacingOccurrences(of: ",", with: " ")
                .split(whereSeparator: { $0.isWhitespace })
                .compactMap { Double($0) }
            var coords: [(Double, Double)] = []
            var ti = 0
            while ti + 1 < tokens.count {
                coords.append((tokens[ti], tokens[ti + 1]))
                ti += 2
            }
            let pFill = ssColor(node.props["fill"] ?? node.props["backgroundColor"] ?? "#7C5CFF") ?? Color(red: 0.486, green: 0.361, blue: 1.0)
            let pStroke = ssColor(node.props["stroke"] ?? node.props["borderColor"] ?? "")
            var pThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? 0))
            if pStroke != nil && pThick <= 0 { pThick = 3 }
            if coords.count < 3 {
                base = AnyView(Rectangle().fill(pFill).frame(width: 48, height: 48))
            } else {
                let minX = coords.map { $0.0 }.min()!
                let minY = coords.map { $0.1 }.min()!
                let maxX = coords.map { $0.0 }.max()!
                let maxY = coords.map { $0.1 }.max()!
                let pad = max(pThick, 1)
                let pw = max(pad * 2, maxX - minX + pad * 2)
                let ph = max(pad * 2, maxY - minY + pad * 2)
                base = AnyView(
                    Path { path in
                        path.move(to: CGPoint(x: coords[0].0 - minX + pad, y: coords[0].1 - minY + pad))
                        for c in coords.dropFirst() {
                            path.addLine(to: CGPoint(x: c.0 - minX + pad, y: c.1 - minY + pad))
                        }
                        path.closeSubpath()
                    }
                    .fill(pFill, style: FillStyle(eoFill: false, antialiased: true))
                    .overlay(
                        Path { path in
                            path.move(to: CGPoint(x: coords[0].0 - minX + pad, y: coords[0].1 - minY + pad))
                            for c in coords.dropFirst() {
                                path.addLine(to: CGPoint(x: c.0 - minX + pad, y: c.1 - minY + pad))
                            }
                            path.closeSubpath()
                        }
                        .stroke(pStroke ?? Color.clear, lineWidth: pThick)
                    )
                    .frame(width: pw, height: ph)
                )
            }
        case "Polyline":
            // HOST_PARITY: PolylineShape — MAUI Shapes Polyline (points + stroke, Aspect).
            let plRaw = ssAsString(node.props["points"] ?? "")
            let plTokens = plRaw.replacingOccurrences(of: ",", with: " ")
                .split(whereSeparator: { $0.isWhitespace })
                .compactMap { Double($0) }
            var plCoords: [(Double, Double)] = []
            var pli = 0
            while pli + 1 < plTokens.count {
                plCoords.append((plTokens[pli], plTokens[pli + 1]))
                pli += 2
            }
            let plStroke = ssColor(node.props["stroke"] ?? node.props["borderColor"] ?? "#F43F5E") ?? Color(red: 0.957, green: 0.247, blue: 0.369)
            var plThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? 3))
            if plThick <= 0 { plThick = 3 }
            let plJoin: CGLineJoin = {
                switch ssAsString(node.props["strokeLineJoin"] ?? "round").trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased() {
                case "bevel": return .bevel
                case "miter": return .miter
                default: return .round
                }
            }()
            let plW = CGFloat(ssDouble(node.props["width"] ?? 260))
            let plH = CGFloat(ssDouble(node.props["height"] ?? 160))
            let plAspect = ssAsString(node.props["aspect"] ?? "uniform").trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased()
            if plCoords.count < 2 {
                base = AnyView(Color.clear.frame(width: plW, height: plH))
            } else {
                let minX = plCoords.map { $0.0 }.min()!
                let minY = plCoords.map { $0.1 }.min()!
                let maxX = plCoords.map { $0.0 }.max()!
                let maxY = plCoords.map { $0.1 }.max()!
                let spanX = max(maxX - minX, 0.001)
                let spanY = max(maxY - minY, 0.001)
                base = AnyView(
                    Path { path in
                        let pad = plThick
                        let availW = max(plW - pad * 2, 1)
                        let availH = max(plH - pad * 2, 1)
                        let sx = availW / spanX
                        let sy = availH / spanY
                        let scale: CGFloat = {
                            switch plAspect {
                            case "fill", "none": return 1
                            default: return min(sx, sy)
                            }
                        }()
                        func mapX(_ x: Double) -> CGFloat {
                            if plAspect == "none" { return CGFloat(x - minX) + pad }
                            if plAspect == "fill" { return pad + CGFloat(x - minX) * sx }
                            return pad + CGFloat(x - minX) * scale
                        }
                        func mapY(_ y: Double) -> CGFloat {
                            if plAspect == "none" { return CGFloat(y - minY) + pad }
                            if plAspect == "fill" { return pad + CGFloat(y - minY) * sy }
                            return pad + CGFloat(y - minY) * scale
                        }
                        path.move(to: CGPoint(x: mapX(plCoords[0].0), y: mapY(plCoords[0].1)))
                        for c in plCoords.dropFirst() {
                            path.addLine(to: CGPoint(x: mapX(c.0), y: mapY(c.1)))
                        }
                    }
                    .stroke(plStroke, style: StrokeStyle(lineWidth: plThick, lineJoin: plJoin))
                    .frame(width: plW, height: plH)
                )
            }
        case "Video":
            let videoSrc = ssAsString(node.props["source"] ?? "")
            #if canImport(AVKit) && canImport(UIKit)
            base = AnyView(SsVideoPlayer(
                source: videoSrc,
                autoPlay: node.props["autoPlay"] == nil || ssBool(node.props["autoPlay"] ?? nil),
                controls: node.props["transportControls"] == nil || ssBool(node.props["transportControls"] ?? nil),
                looping: ssBool(node.props["isLooping"] ?? nil),
                playState: ssAsString(node.props["playState"] ?? "").trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased(),
                seekTo: node.props["seekTo"] == nil ? -1 : ssDouble(node.props["seekTo"] ?? nil),
                onStatus: node.props["onStatusChanged"] ?? nil,
                onPosition: node.props["onPositionChanged"] ?? nil,
                onDuration: node.props["onDurationChanged"] ?? nil
            ).frame(minHeight: 200).background(Color.black))
            #else
            base = AnyView(Text(videoSrc).frame(minHeight: 200))
            #endif
        case "WebView":
            // HOST_PARITY: WebViewSource — MAUI WebView source: via WKWebView.
            let webSrc = ssAsString(node.props["source"] ?? "about:blank")
            #if canImport(WebKit) && canImport(UIKit)
            base = AnyView(SsWebView(source: webSrc).frame(minHeight: 200))
            #else
            base = AnyView(Text(webSrc).frame(minHeight: 200))
            #endif
        case "TabBar":
            // HOST_PARITY: TabBarSelectionSlide — MAUI TabbedPage bar; selection animates.
            base = AnyView(SsTabBar(node: node))
        case "GraphicsView":
            // HOST_PARITY: GraphicsViewAnalogClock — MAUI GraphicsDrawable clock (live DateTime).
            let gw = CGFloat(ssDouble(node.props["width"] ?? 300))
            let gh = CGFloat(ssDouble(node.props["height"] ?? 300))
            base = AnyView(SsAnalogClock().frame(width: gw, height: gh))
        case "ScrollView":
            let horizontal = ssAsString(node.props["orientation"] ?? "").lowercased().contains("horizontal")
            let hVis = ssAsString(node.props["horizontalScrollBarVisibility"] ?? "").lowercased()
            let vVis = ssAsString(node.props["verticalScrollBarVisibility"] ?? "").lowercased()
            if horizontal {
                // HOST_PARITY: CarouselIndicatorPosition — carouselPosition:/onCarouselPosition:
                let hasPager = node.props["carouselPosition"] != nil || node.props["onCarouselPosition"] != nil
                if hasPager {
                    base = AnyView(SsCarouselPager(node: node, render: { renderNode($0) }))
                } else {
                    let showH = hVis == "always" || hVis == "visible"
                    base = AnyView(SwiftUI.ScrollView(.horizontal, showsIndicators: showH) {
                        HStack(alignment: .top, spacing: CGFloat(ssDouble(node.props["spacing"] ?? 8))) {
                            ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                                renderNode(child)
                            }
                        }
                    })
                }
            } else {
                let showV = vVis != "never" && vVis != "hidden"
                base = AnyView(SwiftUI.ScrollView(.vertical, showsIndicators: showV) {
                    VStack(alignment: .leading, spacing: CGFloat(ssDouble(node.props["spacing"] ?? 8))) {
                        ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .environment(\.ssScrollUnboundedHeight, true)
                })
            }
        case "Flyout":
            let paneWidth = CGFloat(ssDouble(node.props["paneWidth"] ?? 250))
            let isOpen = ssBool(node.props["isOpen"] ?? nil)
            let pane = node.children.count > 0 ? node.children[0] : nil
            let detail = node.children.count > 1 ? node.children[1] : nil
            let onDismiss = node.props["onDismiss"] ?? nil
            let paneView: AnyView? = (pane != nil && !(pane!.kind.isEmpty)) ? renderNode(pane!) : nil
            let detailView: AnyView? = (detail != nil && !(detail!.kind.isEmpty)) ? renderNode(detail!) : nil
            // Stable id keeps SsFlyoutHost @State across model-only MVU rebuilds.
            base = AnyView(SsFlyoutHost(
                isOpen: isOpen,
                paneWidth: paneWidth,
                pane: paneView,
                detail: detailView,
                onDismiss: onDismiss
            ).id("ss-flyout"))
        case "Label":
            let text = ssAsString(node.props["text"] ?? "")
            let size = CGFloat(ssDouble(node.props["fontSize"] ?? 16))
            let weight: Font.Weight = ssBool(node.props["bold"] ?? nil) ? .bold : .regular
            let family = ssAsString(node.props["fontFamily"] ?? "")
            let font: Font = family.isEmpty
                ? .system(size: size, weight: weight)
                : .custom(ssIosFontName(family), size: size)
            // MAUI / iOS label primary when color is omitted.
            let fg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 28.0/255.0, green: 28.0/255.0, blue: 30.0/255.0)
            var txt = Text(text).font(font).foregroundColor(fg)
            if ssBool(node.props["italic"] ?? nil) { txt = txt.italic() }
            // HOST_PARITY: LabelUnderline
            if ssBool(node.props["underline"] ?? nil) { txt = txt.underline() }
            // HOST_PARITY: LabelMaxWidth
            if let mw = node.props["maxWidth"], mw != nil {
                base = AnyView(txt.frame(maxWidth: CGFloat(ssDouble(mw!)), alignment: .leading))
            } else {
                base = AnyView(txt)
            }
        case "CheckBox":
            let checked = ssBool(node.props["isChecked"] ?? nil) || ssBool(node.props["isOn"] ?? nil)
            let onChange = node.props["onChange"] ?? nil
            let accent = ssColor(node.props["foregroundColor"] ?? nil)
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            base = AnyView(
                SwiftUI.Button(action: { _ = ssCallBlock(onChange, !checked) }) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 4)
                            .fill(checked ? accent : Color.clear)
                            .overlay(RoundedRectangle(cornerRadius: 4).stroke(accent, lineWidth: 2))
                            .frame(width: 22, height: 22)
                        if checked {
                            Image(systemName: "checkmark")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.white)
                        }
                    }
                }
                .buttonStyle(.plain)
            )
        case "RadioButton":
            // HOST_PARITY: RadioButtonControl
            let rbChecked = ssBool(node.props["isChecked"] ?? nil) || ssBool(node.props["isOn"] ?? nil)
            let rbLabel = ssAsString(node.props["text"] ?? "")
            let rbOnChange = node.props["onChange"] ?? nil
            let rbAccent = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            let rbFg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 23.0/255.0, green: 21.0/255.0, blue: 31.0/255.0)
            base = AnyView(
                SwiftUI.Button(action: {
                    if !rbChecked && rbOnChange != nil { _ = ssCallBlock(rbOnChange, true) }
                }) {
                    HStack(spacing: 10) {
                        ZStack {
                            Circle()
                                .stroke(rbChecked ? rbAccent : Color.gray, lineWidth: 2)
                                .frame(width: 20, height: 20)
                            if rbChecked {
                                Circle()
                                    .fill(rbAccent)
                                    .frame(width: 10, height: 10)
                            }
                        }
                        if !rbLabel.isEmpty {
                            Text(rbLabel)
                                .font(.system(size: 16))
                                .foregroundColor(rbFg)
                        }
                        Spacer(minLength: 0)
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            )
        case "DatePicker":
            base = AnyView(SsDatePickerView(node: node))
        case "TimePicker":
            base = AnyView(SsTimePickerView(node: node))
        case "Picker":
            base = AnyView(SsPickerView(node: node))
        case "Slider":
            // HOST_PARITY: SliderAccentTrack — MAUI MinimumTrackColor / ThumbColor / MaximumTrackColor.
            let sliderMin = ssDouble((node.props["min"] ?? nil) ?? (node.props["minimum"] ?? 0))
            let sliderMaxRaw = ssDouble((node.props["max"] ?? nil) ?? (node.props["maximum"] ?? 1))
            let sliderMax = max(sliderMaxRaw, sliderMin)
            let sliderValue = min(max(ssDouble(node.props["value"] ?? sliderMin), sliderMin), sliderMax)
            let sliderChange = node.props["onChange"] ?? nil
            let sliderBinding = Binding<Double>(
                get: { sliderValue },
                set: { newVal in _ = ssCallBlock(sliderChange, newVal) }
            )
            let sliderAccent = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            let sliderTrack = ssColor(node.props["backgroundColor"] ?? nil)
                ?? Color(red: 148.0/255.0, green: 142.0/255.0, blue: 168.0/255.0)
            base = AnyView(
                SwiftUI.Slider(value: sliderBinding, in: sliderMin...sliderMax)
                    .tint(sliderAccent)
                    .background(sliderTrack.opacity(0.15))
            )
        case "Stepper":
            base = AnyView(SsStepperView(node: node))
        case "DoughnutChart":
            base = AnyView(SsDoughnutChart(node: node))
        case "RadialGaugeChart":
            // HOST_PARITY: RadialGaugeChart
            base = AnyView(SsRadialGaugeChart(node: node))
        case "BarGaugeChart":
            // HOST_PARITY: BarGaugeChart
            base = AnyView(SsBarGaugeChart(node: node))
        case "RaisedButton":
            // HOST_PARITY: RaisedButtonPress
            // HOST_PARITY: RaisedButtonNativePress — SsRaisedButtonStyle is a SwiftUI ButtonStyle driven by
            // configuration.isPressed, already the platform press, so nativePress: renders the same.
            let raisedEnabled = node.props["enabled"] == nil || ssBool(node.props["enabled"] ?? nil)
            let raisedTap = node.props["onTap"] ?? nil
            let raisedSize = ssDouble(node.props["fontSize"] ?? 16)
            let raisedLabel = Text(ssAsString(node.props["text"] ?? ""))
                .font(.system(size: CGFloat(raisedSize > 0 ? raisedSize : 16),
                              weight: ssBool(node.props["bold"] ?? nil) ? .bold : .regular))
                .foregroundColor(ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                    ?? Color(red: 28.0/255.0, green: 28.0/255.0, blue: 30.0/255.0))
                .multilineTextAlignment(.center)
            let raisedDir = ssRaisedShadowDirection(node.props["shadowEdges"] ?? nil)
            let raisedStyle = SsRaisedButtonStyle(
                face: ssColor(node.props["backgroundColor"] ?? nil) ?? Color(red: 224.0/255.0, green: 224.0/255.0, blue: 224.0/255.0),
                edge: ssColor(node.props["borderColor"] ?? nil),
                depth: CGFloat(max(0, ssDouble(node.props["depth"] ?? 4))),
                dirX: raisedDir.x,
                dirY: raisedDir.y,
                shadowOn: raisedDir.visible,
                corner: CGFloat(ssDouble(node.props["cornerRadius"] ?? 12)),
                padding: ssEdgeInsets(node.props["padding"] ?? nil) ?? EdgeInsets(top: 10, leading: 10, bottom: 10, trailing: 10),
                width: (node.props["width"] ?? nil).map { CGFloat(ssDouble($0)) },
                height: (node.props["height"] ?? nil).map { CGFloat(ssDouble($0)) },
                stretch: stretch || ssAsString(node.props["alignment"] ?? "").lowercased().contains("stretch"),
                pressMs: max(0, ssDouble(node.props["pressAnimationMs"] ?? 80)))
            base = AnyView(SsRaisedButton(
                style: raisedStyle,
                enabled: raisedEnabled,
                tapAnim: node.props["animateOnTap"] ?? nil,
                onTap: raisedTap,
                content: raisedLabel))
        case "Button":
            // HOST_PARITY: WidgetEnabled
            let buttonEnabled = node.props["enabled"] == nil || ssBool(node.props["enabled"] ?? nil)
            let title = ssAsString(node.props["text"] ?? "Button")
            let onTap = node.props["onTap"] ?? nil
            let stretch = ssAsString(node.props["alignment"] ?? "").lowercased().contains("stretch")
            let fontSize = ssDouble(node.props["fontSize"] ?? 0)
            let size = CGFloat(fontSize > 0 ? fontSize : 16)
            let weight: Font.Weight = ssBool(node.props["bold"] ?? nil) ? .bold : .regular
            // Mac Catalyst / default MAUI Button: system-blue text when no color is set.
            let fg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 0, green: 122.0/255.0, blue: 1.0)
            // HOST_PARITY: WidgetEnabled — Disabled VisualState fill and caption.
            let disabledFg = ssColor(node.props["disabledForegroundColor"] ?? nil) ?? fg
            let disabledBg = ssColor(node.props["disabledBackgroundColor"] ?? nil)
            let buttonBg = ssColor(node.props["backgroundColor"] ?? nil)
            let shownFg = buttonEnabled ? fg : disabledFg
            let shownBg = buttonEnabled ? buttonBg : (disabledBg ?? buttonBg)
            // HOST_PARITY: ButtonPressedChrome — SwiftUI Button borderedProminent already dims on press.
            let imageSource = ssAsString(node.props["imageSource"] ?? "")
            let iconSize = CGFloat(ssDouble(node.props["imageWidth"] ?? 20))
            let corner = CGFloat(ssDouble(node.props["cornerRadius"] ?? 8))
            let buttonLabel = HStack(spacing: 8) {
                if imageSource.lowercased().hasPrefix("fonticon:") {
                    let spec = String(imageSource.dropFirst("fonticon:".count))
                    let glyph = spec.split(separator: "|", maxSplits: 1).first.map(String.init) ?? spec
                    Text(glyph)
                        .font(.custom("MaterialIcons", size: iconSize > 0 ? iconSize : 20))
                        .foregroundColor(shownFg)
                }
                Text(title)
                    .font(.system(size: size, weight: weight))
                    .foregroundColor(shownFg)
            }
            .frame(maxWidth: stretch ? .infinity : nil, alignment: .center)
            .padding(.vertical, 10)
            if shownBg != nil {
                base = AnyView(
                    SwiftUI.Button(action: { if buttonEnabled { _ = ssCallBlock(onTap) } }) {
                        buttonLabel
                    }
                    .tint(shownBg)
                    .foregroundStyle(shownFg)
                    .buttonStyle(.borderedProminent)
                    .buttonBorderShape(.roundedRectangle(radius: corner))
                    .disabled(!buttonEnabled)
                )
            } else {
                base = AnyView(
                    SwiftUI.Button(action: { if buttonEnabled { _ = ssCallBlock(onTap) } }) {
                        buttonLabel
                    }
                    .foregroundStyle(shownFg)
                    .buttonStyle(.borderless)
                    .disabled(!buttonEnabled)
                )
            }
            #if canImport(AVKit) && canImport(UIKit)
            let pickMedia = ssAsString(node.props["pickMedia"] ?? "").trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased()
            if !pickMedia.isEmpty {
                base = AnyView(SsMediaPickTrigger(kind: pickMedia, onPicked: node.props["onMediaPicked"] ?? nil, content: base))
            }
            #endif
        case "TextField":
            let currentText = ssAsString(node.props["text"] ?? "")
            let placeholder = ssAsString(node.props["placeholder"] ?? "")
            let onChange = node.props["onChange"] ?? nil
            let onSubmit = node.props["onSubmit"] ?? nil
            // HOST_PARITY: EditorMultilineTop
            let isMultiline = ssBool(node.props["multiline"] ?? nil) || ssBool(node.props["acceptsReturn"] ?? nil)
            let isSearchBar = ssBool(node.props["searchBar"] ?? nil)
            let idleBorder = ssColor((node.props["borderColor"] ?? nil) ?? (node.props["stroke"] ?? nil))
            let focusBorder = ssColor(node.props["focusBorderColor"] ?? nil)
            let binding = Binding<String>(
                get: { currentText },
                set: { newVal in _ = ssCallBlock(onChange, newVal) }
            )
            let onFocus = node.props["onFocus"] ?? nil
            let onBlur = node.props["onBlur"] ?? nil
            let field = AnyView(FocusBorderTextField(
                placeholder: placeholder,
                text: binding,
                idleBorder: idleBorder,
                focusBorder: focusBorder,
                onSubmit: { _ = ssCallBlock(onSubmit) },
                multiline: isMultiline,
                searchBar: isSearchBar,
                idleBackground: ssColor(node.props["backgroundColor"] ?? nil),
                focusBackground: ssColor(node.props["focusBackgroundColor"] ?? nil),
                idleForeground: ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil)),
                focusForeground: ssColor(node.props["focusForegroundColor"] ?? nil),
                idlePlaceholder: ssColor(node.props["placeholderColor"] ?? nil),
                focusPlaceholder: ssColor(node.props["focusPlaceholderColor"] ?? nil)
            ))
            if onFocus != nil || onBlur != nil {
                base = AnyView(FocusEventBridge(field: field, onFocus: onFocus, onBlur: onBlur))
            } else {
                base = field
            }
        case "Image", "ImageButton":
            // HOST_PARITY: ImageHeightOnlyAspect — height-only keeps aspect (no forced 56pt width).
            let src = ssAsString(node.props["source"] ?? "")
            let leaf = (src as NSString).lastPathComponent
            let name = (leaf as NSString).deletingPathExtension
            let onTap = node.props["onTap"] ?? nil
            let hasW = node.props["width"] != nil
            let hasH = node.props["height"] != nil
            let imgW = hasW ? CGFloat(ssDouble(node.props["width"]!)) : nil
            let imgH = hasH ? CGFloat(ssDouble(node.props["height"]!)) : nil
            // HOST_PARITY: ImageAspectFit — unsized AspectFit fills the layout cell.
            let aspectFit = ssBool(node.props["aspectFit"] ?? false) || ssAsString(node.props["aspect"] ?? "").lowercased().contains("fit")
            let fitParent = aspectFit && !hasW && !hasH
            var img = AnyView(
                Image(name.isEmpty ? "dotnet_bot" : name)
                    .resizable()
                    .scaledToFit()
                    .frame(width: imgW, height: imgH)
                    .frame(maxWidth: fitParent ? .infinity : nil, maxHeight: fitParent ? .infinity : nil)
            )
            if onTap != nil {
                img = AnyView(img.onTapGesture { _ = ssCallBlock(onTap) })
            }
            base = img
        case "Switch":
            let currentOn = ssBool(node.props["isOn"] ?? nil)
            let label = ssAsString(node.props["text"] ?? "")
            let onChange = node.props["onChange"] ?? nil
            let binding = Binding<Bool>(
                get: { currentOn },
                set: { newVal in _ = ssCallBlock(onChange, newVal) }
            )
            base = AnyView(SwiftUI.Toggle(label, isOn: binding))
        case "Spinner", "ActivityIndicator":
            // HOST_PARITY: ActivityIndicatorIsRunning — MAUI IsRunning circular spinner (Spinner kind).
            let running = ssBool(node.props["isRunning"] ?? nil)
            let tint = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            if running {
                base = AnyView(
                    ProgressView()
                        .progressViewStyle(CircularProgressViewStyle(tint: tint))
                        .frame(width: 36, height: 36)
                )
            } else {
                base = AnyView(Color.clear.frame(width: 36, height: 36))
            }
        case "ListView":
            let items = ((node.props["items"] ?? nil) as? [Any?]) ?? []
            let onSelect = (node.props["onSelect"] ?? nil) ?? (node.props["onTap"] ?? nil)
            let selected = ssAsString(node.props["selectedItem"] ?? "")
            // MAUI ListView rows with hairline separators and gray selection.
            base = AnyView(
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(items.enumerated()), id: \.offset) { idx, item in
                        let label = ssAsString(item)
                        let isSelected = !selected.isEmpty && label == selected
                        HStack {
                            Text(label)
                                .font(.system(size: 17))
                                .foregroundColor(Color(red: 28.0/255.0, green: 28.0/255.0, blue: 30.0/255.0))
                            Spacer()
                        }
                        .padding(.horizontal, 16)
                        .padding(.vertical, 12)
                        .frame(minHeight: 44)
                        .background(isSelected
                            ? Color(red: 229.0/255.0, green: 229.0/255.0, blue: 234.0/255.0)
                            : Color.white)
                        .overlay(alignment: .bottom) {
                            if idx < items.count - 1 {
                                Rectangle()
                                    .fill(Color(red: 198.0/255.0, green: 198.0/255.0, blue: 200.0/255.0))
                                    .frame(height: 1)
                            }
                        }
                        .contentShape(Rectangle())
                        .onTapGesture {
                            if onSelect != nil { _ = ssCallBlock(onSelect, item) }
                        }
                    }
                }
                .background(Color.white)
            )
        case "Spacer":
            let minLen = (node.props["minLength"] ?? nil).map { CGFloat(ssDouble($0)) }
            base = AnyView(SwiftUI.Spacer(minLength: minLen))
        default:
            base = AnyView(Text("[\(node.kind)]"))
        }

        var styled = base
        // Mac Catalyst MAUI Button: transparent fill by default; white fill gets a hairline border.
        let isButton = node.kind == "Button"
        let ownsBox = node.kind == "RaisedButton"
        if !ownsBox, let pad = ssEdgeInsets(node.props["padding"] ?? nil) {
            styled = AnyView(styled.padding(pad))
        } else if isButton {
            styled = AnyView(styled.padding(EdgeInsets(top: 6, leading: 8, bottom: 6, trailing: 8)))
        }
        let boxW: CGFloat? = (node.props["width"] ?? nil).map { CGFloat(ssDouble($0)) }
        let boxH: CGFloat? = (node.props["height"] ?? nil).map { CGFloat(ssDouble($0)) }
        if !ownsBox && (boxW != nil || boxH != nil) {
            styled = AnyView(styled.frame(width: boxW, height: boxH, alignment: .leading))
        }
        // Cards and columns fill the page width. An explicit width (project card 200)
        // stays fixed. A horizontal scroll proposes unbounded width, so maxWidth
        // infinity there keeps the card's own width.
        let alignRaw = ssAsString(node.props["alignment"] ?? "").lowercased()
        let packHoriz = alignRaw.contains("start") || alignRaw.contains("end") || alignRaw.contains("center")
            || alignRaw.contains("left") || alignRaw.contains("right") || alignRaw.contains("lead") || alignRaw.contains("trail")
        let fillWidth = boxW == nil && !packHoriz && !ownsBox && (node.kind == "VerticalStack" || node.kind == "Card"
            || (isButton && alignRaw.contains("stretch")) || stretch)
        if fillWidth {
            styled = AnyView(styled.frame(maxWidth: .infinity, alignment: .leading))
        }
        if ownsBox {
        } else if let start = ssColor(node.props["backgroundBrushStart"] ?? node.props["fillStart"] ?? nil),
           let end = ssColor(node.props["backgroundBrushEnd"] ?? node.props["fillEnd"] ?? nil) {
            let mid = ssColor(node.props["backgroundBrushMid"] ?? node.props["fillMid"] ?? nil)
            let stops: [Color] = mid != nil ? [start, mid!, end] : [start, end]
            let kind = ssAsString(node.props["fillKind"] ?? node.props["backgroundBrushKind"] ?? "").lowercased()
            if kind.contains("radial") {
                styled = AnyView(styled.background(
                    RadialGradient(colors: stops, center: .center, startRadius: 0, endRadius: 240)
                ))
            } else {
                styled = AnyView(styled.background(
                    LinearGradient(colors: stops, startPoint: .topLeading, endPoint: .bottomTrailing)
                ))
            }
        } else if let bg = ssColor(node.props["backgroundColor"] ?? nil) {
            styled = AnyView(styled.background(bg))
        } else if isButton {
            styled = AnyView(styled.background(Color.clear))
        }
        if !ownsBox, let radius = node.props["cornerRadius"] ?? nil {
            // HOST_PARITY: BorderAsymmetricCornerRadius
            // MAUI CornerRadius string TL,TR,BL,BR → UnevenRoundedRectangle.
            styled = AnyView(styled.clipShape(ssCornerShape(radius)))
        }
        // Margin sits outside the sized, painted box (the + button stays 60×60).
        if let margin = ssEdgeInsets(node.props["margin"] ?? nil) {
            styled = AnyView(styled.padding(margin))
        }
        if let opacity = node.props["opacity"] ?? nil {
            styled = AnyView(styled.opacity(ssDouble(opacity)))
        }
        // HOST_PARITY: WidgetRotationScale — MAUI Rotation/Scale. Image keeps its own rotation.
        if node.kind != "Image" && node.kind != "ImageButton" && (node.props["animationKey"] ?? nil) == nil {
            if let scale = node.props["scale"] ?? nil {
                styled = AnyView(styled.scaleEffect(ssDouble(scale)))
            }
            if let rotation = node.props["rotation"] ?? nil {
                styled = AnyView(styled.rotationEffect(.degrees(ssDouble(rotation))))
            }
        }
        if let tap = node.props["onTap"] ?? nil,
           node.kind != "Button", node.kind != "RaisedButton", node.kind != "Hamburger", node.kind != "CheckBox", node.kind != "RadioButton" {
            // HOST_PARITY: CardAnimateOnTap
            styled = AnyView(SsCardTapHost(spec: node.props["animateOnTap"] ?? nil, tap: tap, content: styled))
        }
        // HOST_PARITY: PageFlowDirection — MAUI FlowDirection RightToLeft mirrors the page.
        let flow = ssAsString(node.props["flowDirection"] ?? "").lowercased().trimmingCharacters(in: CharacterSet(charactersIn: "#"))
        if flow == "rtl" || flow == "righttoleft" {
            styled = AnyView(styled.environment(\.layoutDirection, .rightToLeft))
        } else if flow == "ltr" || flow == "lefttoright" {
            styled = AnyView(styled.environment(\.layoutDirection, .leftToRight))
        }
        return styled
    }
}

@MainActor
public final class TalkDSLMVUStore: ObservableObject {
    private struct ActiveSubEntry {
        let ms: Int
        let msgSig: String
        let task: _Concurrency.Task<Void, Never>
    }

    public let app: TalkDSLMVUApp
    @Published public private(set) var model: Any?
    private var activeCmds: [String: _Concurrency.Task<Void, Never>] = [:]
    private var activeSubs: [String: ActiveSubEntry] = [:]
    private var isDisposed = false

    public init(app: TalkDSLMVUApp) {
        self.app = app
        let (initModel, initCmd) = TalkDSLTransition.unwrap(app.initModel())
        self.model = initModel
        reconcileSubscriptions(app.subscriptions(initModel))
        execute(initCmd)
    }

    public func dispatch(_ msg: Any?) {
        guard !isDisposed else { return }
        let (nextModel, nextCmd) = TalkDSLTransition.unwrap(app.update(msg, model: model))
        self.model = nextModel
        reconcileSubscriptions(app.subscriptions(nextModel))
        execute(nextCmd)
    }

    public func reconcileSubscriptions(_ rawSub: Any?) {
        guard !isDisposed else { return }
        let sub = (rawSub as? TalkDSLSub) ?? .none
        let desired = sub.flattenByKey()

        for key in Array(activeSubs.keys) where desired[key] == nil {
            activeSubs.removeValue(forKey: key)?.task.cancel()
        }

        for (key, spec) in desired {
            let sig = ssAsString(spec.msg)
            if let existing = activeSubs[key], existing.ms == spec.ms && existing.msgSig == sig {
                continue
            }
            activeSubs.removeValue(forKey: key)?.task.cancel()
            let intervalNs = UInt64(max(10, spec.ms)) * 1_000_000
            let msgToSend = spec.msg
            let t = _Concurrency.Task { @MainActor [weak self] in
                while !_Concurrency.Task.isCancelled {
                    do {
                        try await _Concurrency.Task.sleep(nanoseconds: intervalNs)
                    } catch {
                        return
                    }
                    guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                    self.dispatch(msgToSend)
                }
            }
            activeSubs[key] = ActiveSubEntry(ms: spec.ms, msgSig: sig, task: t)
        }
    }

    public func execute(_ cmd: TalkDSLCmd) {
        guard !isDisposed else { return }
        switch cmd {
        case .none:
            return
        case .ofMsg(let msg):
            _Concurrency.Task { @MainActor [weak self] in
                self?.dispatch(msg)
            }
        case .batch(let cmds):
            for c in cmds { execute(c) }
        case .cancel(let key):
            activeCmds.removeValue(forKey: key)?.cancel()
        case .animate(let key):
            // Host chrome for animationKey: / Cmd animate: (scale, fade, slideInFromRight / slideInFromLeft).
            // MAUI NavigationPage PushAsync → slideInFromRight; PopAsync → slideInFromLeft.
            TalkDSLAnimChrome.play(key: key)
            break
        case .swipe(let key, let position):
            // Cmd swipe:to: — same path as a finger swipe on the keyed carousel (TabView page).
            TalkDSLSwipeChrome.play(key: key, position: position)
            break
        case .delay(let ms, let key, let msg):
            let trackKey = key ?? "__anon_\(UUID().uuidString)"
            if let k = key { activeCmds.removeValue(forKey: k)?.cancel() }
            let t = _Concurrency.Task { @MainActor [weak self] in
                defer { self?.activeCmds.removeValue(forKey: trackKey) }
                do {
                    try await _Concurrency.Task.sleep(nanoseconds: UInt64(ms) * 1_000_000)
                } catch {
                    return
                }
                guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                self.dispatch(msg)
            }
            activeCmds[trackKey] = t
        case .runBlock(let work, let key, let onSuccess, let onError):
            let trackKey = key ?? "__anon_\(UUID().uuidString)"
            if let k = key { activeCmds.removeValue(forKey: k)?.cancel() }
            let t = _Concurrency.Task { @MainActor [weak self] in
                defer { self?.activeCmds.removeValue(forKey: trackKey) }
                let worker = _Concurrency.Task.detached(priority: .userInitiated) { () -> Any? in
                    return ssCallBlock(work)
                }
                let val = await withTaskCancellationHandler {
                    await worker.value
                } onCancel: {
                    worker.cancel()
                }
                guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                if onSuccess != nil, let nextMsg = ssCallBlock(onSuccess, val) {
                    self.dispatch(nextMsg)
                } else if onError == nil {
                    return
                }
            }
            activeCmds[trackKey] = t
        case .runTask(let stTask, let key, let onSuccess, let onError):
            let trackKey = key ?? "__anon_\(UUID().uuidString)"
            if let k = key { activeCmds.removeValue(forKey: k)?.cancel() }
            let t = _Concurrency.Task { @MainActor [weak self] in
                defer { self?.activeCmds.removeValue(forKey: trackKey) }
                do {
                    let val = try await withTaskCancellationHandler {
                        try await stTask.handle.value
                    } onCancel: {
                        stTask.cancel()
                    }
                    guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                    if onSuccess != nil, let nextMsg = ssCallBlock(onSuccess, val) {
                        self.dispatch(nextMsg)
                    }
                } catch is CancellationError {
                    return
                } catch {
                    guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                    if onError != nil, let errMsg = ssCallBlock(onError, TalkDSLTask.unwrapError(error)) {
                        self.dispatch(errMsg)
                    }
                }
            }
            activeCmds[trackKey] = t
        }
    }

    public func cancelAll() {
        isDisposed = true
        for (_, t) in activeCmds { t.cancel() }
        activeCmds.removeAll()
        for (_, entry) in activeSubs { entry.task.cancel() }
        activeSubs.removeAll()
    }
}

public struct TalkDSLMVUHostView: View {
    @StateObject private var store: TalkDSLMVUStore

    public init(app: TalkDSLMVUApp) {
        self._store = StateObject(wrappedValue: TalkDSLMVUStore(app: app))
    }

    public var body: some View {
        // HOST_PARITY: ResponsiveStackResizePatch — view re-runs on every size change; StateObject keeps the page.
        GeometryReader { geo in
            let _ = {
                TalkDSLScreen.width = Int(max(1, geo.size.width))
                TalkDSLScreen.height = Int(max(1, geo.size.height))
                TalkDSLScreen.orientation = geo.size.width >= geo.size.height ? "landscape" : "portrait"
                TalkDSLScreen.sizeClass = geo.size.width < 600 ? "compact" : (geo.size.width < 840 ? "medium" : "expanded")
            }()
            let dispatch: (Any?) -> Any? = { msg in
                store.dispatch(msg)
                return nil
            }
            Group {
                if let widget = store.app.view(store.model, dispatch: dispatch) as? TalkDSLWidget {
                    TalkDSLWidgetView(widget)
                } else {
                    Text("TalkDSL App")
                }
            }
            .onDisappear {
                store.cancelAll()
            }
        }
    }
}
#endif

""");
    }

    // -------------------------------------------------------------------------
    // Smalltalk-to-Swift Method Body & Expression Transpiler
    // -------------------------------------------------------------------------
    private sealed class MethodBodyTranspiler
    {
        private readonly SelectorMapper _mapper;
        private readonly HashSet<string> _workspaceClasses;
        private readonly HashSet<string> _ivars;
        private readonly HashSet<string> _params;
        private readonly HashSet<string> _locals;
        private readonly Dictionary<string, int> _blockParamDepth = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _varTypes = new(StringComparer.Ordinal);
        private readonly NativeEmissionMode _mode;
        private readonly IReadOnlyList<string>? _releaseMessages;
        private int _tempCounter;

        public MethodBodyTranspiler(
            SelectorMapper mapper,
            HashSet<string> workspaceClasses,
            HashSet<string> ivars,
            HashSet<string> paramsSet,
            HashSet<string> localsSet,
            NativeEmissionMode mode = NativeEmissionMode.Existing,
            IReadOnlyList<string>? releaseMessages = null)
        {
            _mapper = mapper;
            _workspaceClasses = workspaceClasses;
            _ivars = ivars;
            _params = paramsSet;
            _locals = new HashSet<string>(localsSet, StringComparer.Ordinal);
            _mode = mode;
            _releaseMessages = releaseMessages;
        }

        public List<string> Transpile(string body, IReadOnlyList<string> headerTemps)
        {
            var lines = new List<string>();
            var declared = new HashSet<string>(StringComparer.Ordinal);

            foreach (var tmp in headerTemps)
            {
                if (declared.Add(tmp))
                    lines.Add($"var {EscapeSwiftIdent(tmp)}: Any? = nil");
            }

            var cleaned = StripCommentsAndPragmas(body);
            cleaned = ExtractInlineTemporaries(cleaned, declared, lines);
            cleaned = ComputationExpressionDesugarer.Desugar(cleaned);

            var statements = SplitStatements(cleaned);
            if (statements.Count == 0)
            {
                if (!EmissionModeHelpers.IsPureNative(_mode))
                    lines.Add("return nil");
                return lines;
            }

            bool endsWithReturn = false;
            for (int i = 0; i < statements.Count; i++)
            {
                var stmt = statements[i].Trim();
                if (string.IsNullOrEmpty(stmt)) continue;

                bool isLast = i == statements.Count - 1;
                var emitted = TranspileStatement(stmt, isLast, out bool returned);
                lines.AddRange(emitted);
                if (isLast) endsWithReturn = returned;
            }

            // Keep fallthrough / `^ nil` returns. Stripping them in PureNative deleted real
            // `return nil` and left non-void Swift methods without a return on some paths.
            if (!endsWithReturn)
                lines.Add("return nil");

            return lines;
        }

        private List<string> TranspileStatement(string stmt, bool isLast, out bool guaranteedReturn)
        {
            guaranteedReturn = false;

            if (stmt.StartsWith('^'))
            {
                guaranteedReturn = true;
                var expr = TranspileExpression(stmt[1..].Trim());
                return new List<string> { $"return {expr}" };
            }

            // Conditional statements (`cond ifTrue: [ ... ]`, `ifFalse:`, `ifTrue:ifFalse:`)
            // Emit native Swift `if` so non-local `^` returns inside the block work cleanly!
            if (TryTranspileConditionalStatement(stmt, out var condLines))
                return condLines;

            // Assignment (`x := expr`)
            var assignIdx = FindTopLevelAssign(stmt);
            if (assignIdx > 0)
            {
                var varName = stmt[..assignIdx].Trim();
                var rhsRaw = stmt[(assignIdx + 2)..].Trim();
                var rhsExpr = TranspileExpression(rhsRaw);

                TrackInferredType(varName, rhsRaw);

                var target = IsInstanceVar(varName)
                    ? $"self.{EscapeSwiftIdent(varName)}"
                    : EscapeSwiftIdent(varName);

                var res = new List<string> { $"{target} = {rhsExpr}" };
                if (isLast)
                {
                    res.Add($"return {target}");
                    guaranteedReturn = true;
                }
                return res;
            }

            var swiftExpr = TranspileExpression(stmt);
            if (isLast)
            {
                guaranteedReturn = true;
                return new List<string> { $"return {swiftExpr}" };
            }
            return new List<string> { $"_ = {swiftExpr}" };
        }

        private void TrackInferredType(string varName, string rhsRaw)
        {
            var m = Regex.Match(rhsRaw, @"^([A-Z][A-Za-z0-9_]*)\s+new$");
            if (m.Success)
                _varTypes[varName] = m.Groups[1].Value;
        }

        private bool IsBlockParam(string name)
            => _blockParamDepth.TryGetValue(name, out var d) && d > 0;

        private bool IsInstanceVar(string name)
            => _ivars.Contains(name) && !_locals.Contains(name) && !_params.Contains(name) && !IsBlockParam(name);

        private bool IsLocallyBound(string name)
            => _locals.Contains(name) || _params.Contains(name) || _ivars.Contains(name) || IsBlockParam(name);

        private bool TryTranspileConditionalStatement(string stmt, out List<string> lines)
        {
            lines = new List<string>();
            if (FindTopLevelAssign(stmt) > 0) return false;
            var kwParts = SplitKeywordMessage(stmt);
            if (kwParts is null) return false;

            var (receiverRaw, selector, argRaws) = kwParts.Value;
            if (selector is not ("ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:"))
                return false;

            var condExpr = TranspileExpression(receiverRaw);

            if (selector == "ifTrue:" && IsBracketBlock(argRaws[0]))
            {
                lines.Add($"if ssBool({condExpr}) {{");
                foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn: true))
                    lines.Add("    " + inner);
                lines.Add("}");
                return true;
            }

            if (selector == "ifFalse:" && IsBracketBlock(argRaws[0]))
            {
                lines.Add($"if !ssBool({condExpr}) {{");
                foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn: true))
                    lines.Add("    " + inner);
                lines.Add("}");
                return true;
            }

            if (selector == "ifTrue:ifFalse:" && IsBracketBlock(argRaws[0]) && IsBracketBlock(argRaws[1]))
            {
                lines.Add($"if ssBool({condExpr}) {{");
                foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn: true))
                    lines.Add("    " + inner);
                lines.Add("} else {");
                foreach (var inner in TranspileBlockStatements(argRaws[1], allowNonLocalReturn: true))
                    lines.Add("    " + inner);
                lines.Add("}");
                return true;
            }

            return false;
        }

        private List<string> TranspileBlockStatements(string bracketedBlock, bool allowNonLocalReturn)
        {
            var inner = bracketedBlock[1..^1].Trim();
            var pipeIdx = FindBlockParamSeparator(inner);
            if (pipeIdx >= 0)
                inner = inner[(pipeIdx + 1)..].Trim();

            var result = new List<string>();
            var tempSet = new HashSet<string>(StringComparer.Ordinal);
            inner = ExtractInlineTemporaries(inner, tempSet, result);

            var stmts = SplitStatements(inner);
            for (int i = 0; i < stmts.Count; i++)
            {
                var s = stmts[i].Trim();
                if (string.IsNullOrEmpty(s)) continue;
                bool isLast = i == stmts.Count - 1;

                if (s.StartsWith('^'))
                {
                    result.Add($"return {TranspileExpression(s[1..].Trim())}");
                }
                else if (allowNonLocalReturn && TryTranspileConditionalStatement(s, out var nested))
                {
                    result.AddRange(nested);
                }
                else
                {
                    var assignIdx = FindTopLevelAssign(s);
                    if (assignIdx > 0)
                    {
                        var v = s[..assignIdx].Trim();
                        var r = TranspileExpression(s[(assignIdx + 2)..].Trim());
                        var target = IsInstanceVar(v) ? $"self.{EscapeSwiftIdent(v)}" : EscapeSwiftIdent(v);
                        result.Add($"{target} = {r}");
                        if (!allowNonLocalReturn && isLast)
                            result.Add($"return {target}");
                    }
                    else
                    {
                        var e = TranspileExpression(s);
                        if (!allowNonLocalReturn && isLast)
                            result.Add($"return {e}");
                        else
                            result.Add($"_ = {e}");
                    }
                }
            }

            if (!allowNonLocalReturn && result.Count == 0)
                result.Add("return nil");

            return result;
        }

        private string TranspileExpression(string raw)
        {
            var expr = raw.Trim();
            if (string.IsNullOrEmpty(expr)) return "nil";

            // Strip outer matching parentheses
            while (expr.StartsWith('(') && expr.EndsWith(')') && IsSingleBalancedGroup(expr, '(', ')'))
                expr = expr[1..^1].Trim();

            // Cascade (`receiver msg1; msg2; yourself`)
            var cascadeParts = SplitTopLevel(expr, ';');
            if (cascadeParts.Count > 1)
                return TranspileCascade(cascadeParts);

            // Dictionary literal `#{ ... }`
            if (expr.StartsWith("#{") && expr.EndsWith('}') && IsSingleBalancedGroup(expr[1..], '{', '}'))
                return $"ssDict({TranspileAssociationList(expr[2..^1])})";

            // Array literal `#( ... )`
            if (expr.StartsWith("#(") && expr.EndsWith(')') && IsSingleBalancedGroup(expr[1..], '(', ')'))
                return TranspileArrayLiteral(expr[2..^1]);

            // Block literal `[ ... ]`
            if (IsBracketBlock(expr))
                return TranspileBlockLiteral(expr);

            // String literal `'...'`
            if (IsSingleStringLiteral(expr))
                return EscapeSwiftString(UnescapeSmalltalkString(expr[1..^1]));

            // Symbol literal `#foo`
            if (expr.StartsWith('#') && Regex.IsMatch(expr, @"^#[A-Za-z0-9_]+$"))
            {
                var symbol = expr[1..];
                if (EmissionModeHelpers.ShouldEmitReleaseMessages(_mode)
                    && ReleaseMessageCatalog.Contains(_releaseMessages, symbol))
                    return $"Msg.{symbol}";
                return $"TalkDSLSymbol({EscapeSwiftString(symbol)})";
            }

            // Quoted symbol literal `#'api-key'`
            if (expr.Length > 3 && expr[0] == '#' && IsSingleStringLiteral(expr[1..]))
                return $"TalkDSLSymbol({EscapeSwiftString(UnescapeSmalltalkString(expr[2..^1]))})";

            // Numeric literal
            if (int.TryParse(expr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
                return intVal.ToString(CultureInfo.InvariantCulture);
            if (double.TryParse(expr, NumberStyles.Float, CultureInfo.InvariantCulture, out var dblVal))
                return dblVal.ToString(CultureInfo.InvariantCulture);

            // Primitive literals & identifiers
            if (expr is "nil" or "true" or "false" or "self" or "super")
                return expr;

            if (Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                if (!IsLocallyBound(expr) && !_workspaceClasses.Contains(expr))
                {
                    if (expr is "option" or "maybe") return "OptionBuilder.shared";
                    if (expr == "result") return "ResultBuilder.shared";
                    if (expr is "list" or "seq") return "ListBuilder.shared";
                }
                if (!IsLocallyBound(expr) && _workspaceClasses.Contains(expr))
                    return $"TalkDSLClassRef({EscapeSwiftString(expr)}) {{ {EscapeSwiftIdent(expr)}() }}";
                return IsInstanceVar(expr) ? $"self.{EscapeSwiftIdent(expr)}" : EscapeSwiftIdent(expr);
            }

            // Keyword message (`receiver kw1: arg1 kw2: arg2`)
            var kw = SplitKeywordMessage(expr);
            if (kw is not null)
            {
                var (recvRaw, selector, argRaws) = kw.Value;
                return TranspileKeywordSend(recvRaw, selector, argRaws);
            }

            // Binary message (`left op right`)
            var bin = SplitTopLevelBinaryOp(expr);
            if (bin is not null)
            {
                var (leftRaw, op, rightRaw) = bin.Value;
                var left = TranspileExpression(leftRaw);
                var right = TranspileExpression(rightRaw);
                return op switch
                {
                    "," => $"ssConcat({left}, {right})",
                    "+" => $"ssAdd({left}, {right})",
                    "-" => $"ssSub({left}, {right})",
                    "*" => $"ssMul({left}, {right})",
                    "//" => $"ssIntDiv({left}, {right})",
                    "\\\\" or "%" => $"ssMod({left}, {right})",
                    "/" => $"ssDiv({left}, {right})",
                    "==" or "=" => $"ssEq({left}, {right})",
                    "~=" or "!=" => $"!ssEq({left}, {right})",
                    "<" => $"ssLt({left}, {right})",
                    ">" => $"ssGt({left}, {right})",
                    "<=" => $"ssLe({left}, {right})",
                    ">=" => $"ssGe({left}, {right})",
                    _ => $"ssEq({left}, {right})"
                };
            }

            // Unary message chain (`receiver msg1 msg2 ...`)
            var tokens = TokenizeTopLevel(expr);
            if (tokens.Count >= 2)
            {
                var current = TranspileExpression(tokens[0]);
                var currentRaw = tokens[0];
                for (int i = 1; i < tokens.Count; i++)
                {
                    current = TranspileUnarySend(currentRaw, current, tokens[i]);
                    currentRaw = "";
                }
                return current;
            }

            return EscapeSwiftIdent(expr);
        }

        private string TranspileCascade(List<string> parts)
        {
            var first = parts[0].Trim();
            var (recvRaw, firstMsg) = SplitCascadeReceiverAndFirstMessage(first);
            var recvSwift = TranspileExpression(recvRaw);
            var widgetCascade = IsWidgetNewReceiver(recvRaw);
            var tmp = $"_r{++_tempCounter}";

            var stmts = new List<string> { $"let {tmp}: Any? = {recvSwift}" };

            void EmitCascadeMsg(string msg, bool isLast)
            {
                var m = msg.Trim();
                if (m == "yourself")
                {
                    if (isLast) stmts.Add($"return {tmp}");
                    return;
                }

                string call;
                var kw = SplitKeywordMessage($"{tmp} {m}");
                if (kw is not null)
                {
                    call = TranspileKeywordSend(tmp, kw.Value.Selector, kw.Value.Args, receiverAlreadyTranspiled: true, forceWidgetProps: widgetCascade);
                }
                else
                {
                    call = TranspileUnarySend("", tmp, m);
                }

                stmts.Add(isLast ? $"return {call}" : $"_ = {call}");
            }

            if (!string.IsNullOrWhiteSpace(firstMsg))
                EmitCascadeMsg(firstMsg, isLast: false);

            for (int i = 1; i < parts.Count; i++)
                EmitCascadeMsg(parts[i], isLast: i == parts.Count - 1);

            return $"{{ () -> Any? in {string.Join("; ", stmts)} }}()";
        }

        private static (string Receiver, string FirstMessage) SplitCascadeReceiverAndFirstMessage(string firstSegment)
        {
            var kw = SplitKeywordMessage(firstSegment);
            if (kw is not null)
            {
                var recv = kw.Value.Receiver;
                var rest = firstSegment[recv.Length..].Trim();
                return (recv, rest);
            }

            var tokens = TokenizeTopLevel(firstSegment);
            if (tokens.Count >= 2)
            {
                // Preserve `VerticalStack new` as receiver if there are trailing messages; otherwise last unary is the first message
                if (tokens.Count == 2 && tokens[1] == "new")
                    return (firstSegment, "");
                var recv = string.Join(" ", tokens.Take(tokens.Count - 1));
                return (recv, tokens[^1]);
            }

            return (firstSegment, "");
        }

        private string TranspileUnarySend(string rawReceiver, string swiftReceiver, string selector)
        {
            if (selector == "yourself")
                return swiftReceiver;

            if (selector == "new")
            {
                if (BuiltInClassCatalog.IsWidgetClass(rawReceiver))
                    return $"TalkDSLWidget({EscapeSwiftString(rawReceiver)})";
                if (!string.IsNullOrEmpty(rawReceiver) && char.IsUpper(rawReceiver[0]))
                    return $"{rawReceiver}()";
            }

            if (rawReceiver == "Option" && selector == "none")
                return "TalkDSLOption.none";
            if (rawReceiver == "Cmd" && selector == "none")
                return "TalkDSLCmd.none";
            if (rawReceiver == "Sub" && selector == "none")
                return "TalkDSLSub.none";

            if (selector == "size") return $"ssSize({swiftReceiver})";
            if (selector == "asString") return $"ssAsString({swiftReceiver})";
            if (selector == "asCurrency") return $"ssAsCurrency({swiftReceiver})";
            if (selector == "tryParseFloat") return $"ssTryParseFloat({swiftReceiver})";
            if (selector == "searchMauiProperties") return $"ssSearchMauiProperties({swiftReceiver})";
            if (selector == "asFixed1") return $"ssAsFixed1({swiftReceiver})";
            if (selector == "asFixed2") return $"ssAsFixed2({swiftReceiver})";
            if (selector == "asFixed4") return $"ssAsFixed4({swiftReceiver})";
            if (selector == "asScientific7") return $"ssAsScientific7({swiftReceiver})";
            if (selector == "asGrouped0") return $"ssAsGrouped0({swiftReceiver})";
            if (selector == "asTimeSpanC") return $"ssAsTimeSpanC({swiftReceiver})";
            if (selector == "asCheckInTime") return $"ssAsCheckInTime({swiftReceiver})";
            if (selector == "asServiceIcon") return $"ssAsServiceIcon({swiftReceiver})";
            if (selector == "asIntToBool") return $"ssAsIntToBool({swiftReceiver})";
            if (selector == "asHex2") return $"ssAsHex2({swiftReceiver})";
            if (selector == "hslHue") return $"ssHslHue({swiftReceiver})";
            if (selector == "hslSaturation") return $"ssHslSaturation({swiftReceiver})";
            if (selector == "hslLuminosity") return $"ssHslLuminosity({swiftReceiver})";
            if (selector == "rgbRed") return $"ssRgbRed({swiftReceiver})";
            if (selector == "rgbGreen") return $"ssRgbGreen({swiftReceiver})";
            if (selector == "rgbBlue") return $"ssRgbBlue({swiftReceiver})";
            if (selector == "nearestColorName") return $"ssNearestColorName({swiftReceiver})";
            if (selector == "asPercent0") return $"ssAsPercent0({swiftReceiver})";
            if (selector == "mauiAnimals") return "ssMauiAnimals()";
            if (selector == "mauiNamedColors") return "ssMauiNamedColors()";
            if (selector == "mauiNamedColorCatalog") return "ssMauiNamedColorCatalog()";
            if (selector == "currentUiCultureNativeName") return $"ssCurrentUiCultureNativeName({swiftReceiver})";
            if (selector == "currentUiLanguage") return $"ssCurrentUiLanguage({swiftReceiver})";
            if (selector == "currentPlatform") return $"ssCurrentPlatform({swiftReceiver})";
            if (selector == "currentIdiom") return $"ssCurrentIdiom({swiftReceiver})";
            if (selector == "nowDateTimeDisplay") return $"ssNowDateTimeDisplay({swiftReceiver})";
            if (selector == "nowDateTimeTicks") return $"ssNowDateTimeTicks({swiftReceiver})";
            if (selector == "nowUnixSeconds") return $"ssNowUnixSeconds({swiftReceiver})";
            if (selector == "parseJson") return $"ssParseJson({swiftReceiver})";
            if (selector == "isNullOrEmpty")
                return $"({{ (v: Any?) -> Bool in if let s = v as? String {{ return s.isEmpty }}; return v == nil }})({swiftReceiver})";
            if (selector == "isNullOrWhiteSpace")
                return $"({{ (v: Any?) -> Bool in if let s = v as? String {{ return s.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }}; return v == nil }})({swiftReceiver})";
            if (selector == "nowMonthName") return $"ssNowMonthName({swiftReceiver})";
            if (selector == "nowLongDate") return $"ssNowLongDate({swiftReceiver})";
            if (selector == "mauiTabbedNamedColors") return "ssMauiTabbedNamedColors()";
            if (selector == "asLowercase") return $"ssAsLowercase({swiftReceiver})";
            // Numeric unaries the interpreter answers natively (Screen width rounded, …).
            if (selector is "rounded" or "truncated" or "floor" or "ceiling" or "abs" or "negated" or "sqrt")
                return $"ssNum{char.ToUpperInvariant(selector[0])}{selector[1..]}({swiftReceiver})";
            if (selector == "not") return $"ssNot({swiftReceiver})";
            if (selector == "notNil") return $"({swiftReceiver} != nil)";
            if (selector == "isNil") return $"({swiftReceiver} == nil)";
            if (selector == "asUppercase") return $"ssAsUppercase({swiftReceiver})";
            if (selector is "trim" or "trimmed") return $"ssTrim({swiftReceiver})";
            if (selector == "jsonEscape") return $"ssJsonEscape({swiftReceiver})";
            if (selector == "localShortTime") return $"ssLocalShortTime({swiftReceiver})";
            if (selector == "mauiDefaultDevicePlatform") return "ssMauiDefaultDevicePlatform()";
            if (selector == "todayDateString") return $"ssTodayDateString({swiftReceiver})";
            if (selector == "headingDateString") return $"ssHeadingDateString({swiftReceiver})";
            if (selector == "nowUniversalSortableString") return $"ssNowUniversalSortableString({swiftReceiver})";
            if (selector == "asInteger") return $"ssInt({swiftReceiver})";
            if (selector == "asNumber") return $"ssDouble({swiftReceiver})";
            if (selector == "bugTimerNextSecond") return $"ssBugTimerNextSecond({swiftReceiver})";
            if (selector == "value") return $"ssCallBlock({swiftReceiver})";
            if (selector == "cancel") return $"ssTaskCancel({swiftReceiver})";
            if (selector == "await") return $"ssTaskAwait({swiftReceiver})";
            if (selector == "isSome") return $"ssIsSome({swiftReceiver})";
            if (selector == "isNone") return $"ssIsNone({swiftReceiver})";
            if (selector == "isOk") return $"ssIsOk({swiftReceiver})";
            if (selector == "isError") return $"ssIsError({swiftReceiver})";
            if (selector == "error") return $"ssErrorValue({swiftReceiver})";
            if (selector == "zero" && rawReceiver != "super") return $"ssMonadZero({swiftReceiver})";
            if (WidgetFlagSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetFlag(selector) || WidgetPropertyMethods.IsFlag(selector))
                return $"ssWidgetFlag({swiftReceiver}, {EscapeSwiftString(selector)})";

            if (rawReceiver == "Screen")
            {
                return selector switch
                {
                    "width" => "TalkDSLScreen.width",
                    "height" => "TalkDSLScreen.height",
                    "orientation" => "TalkDSLSymbol(TalkDSLScreen.orientation)",
                    "sizeClass" => "TalkDSLSymbol(TalkDSLScreen.sizeClass)",
                    "platform" => "TalkDSLScreen.platform",
                    _ => "nil"
                };
            }

            if (rawReceiver == "Transcript" && selector == "cr")
                return "{ print(\"\"); return nil }()";

            if (selector is "halt" or "inspect")
                return swiftReceiver;

            if (selector == "isEmpty") return $"ssIsEmpty({swiftReceiver})";

            var mappedName = MapUnarySelectorToSwift(selector);
            if (rawReceiver is "self" or "super"
                || (selector == "new" && _workspaceClasses.Contains(rawReceiver)))
                return $"{swiftReceiver}.{mappedName}()";
            if (TryResolveClassSideReceiver(rawReceiver, swiftReceiver, out var className))
                return $"{EscapeSwiftIdent(className)}.{mappedName}()";
            if (selector == "new")
                return $"ssNew({swiftReceiver})";
            if (IsMvuAppLifecycleMethod(mappedName, 0))
                return $"({swiftReceiver} as! TalkDSLMVUApp).{mappedName}()";
            return $"ssSend({swiftReceiver}, {EscapeSwiftString(mappedName)})";
        }

        private bool TryResolveClassSideReceiver(
            string rawReceiver, string swiftReceiver, out string className)
        {
            className = "";
            if (!string.IsNullOrEmpty(rawReceiver)
                && Regex.IsMatch(rawReceiver, @"^[A-Z][A-Za-z0-9_]*$")
                && (_workspaceClasses.Contains(rawReceiver)
                    || BuiltInClassCatalog.GetSuperclassName(rawReceiver) is not null))
            {
                className = rawReceiver;
                return true;
            }

            var m = Regex.Match(
                swiftReceiver,
                @"^(?:TalkDSL)?ClassRef\(\s*""([A-Za-z_][A-Za-z0-9_]*)""");
            if (m.Success)
            {
                className = m.Groups[1].Value;
                return true;
            }

            return false;
        }

        private static bool IsMvuAppLifecycleMethod(string methodName, int argCount)
            => (methodName, argCount) switch
            {
                ("initModel", 0) => true,
                ("update", 2) => true,
                ("view", 2) => true,
                ("subscriptions", 1) => true,
                _ => false
            };

        private static bool IsWidgetNewReceiver(string recvRaw)
        {
            var tokens = recvRaw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return tokens.Length >= 2
                && tokens[^1] == "new"
                && BuiltInClassCatalog.IsWidgetClass(tokens[0]);
        }

        private string TranspileKeywordSend(string recvRaw, string selector, List<string> argRaws, bool receiverAlreadyTranspiled = false, bool forceWidgetProps = false)
        {
            var recvTrim = recvRaw.Trim();
            var recvSwift = receiverAlreadyTranspiled ? recvTrim : TranspileExpression(recvTrim);

            // Pattern matching (`msg match: #{ ... }`)
            if (selector == "match:" && argRaws.Count == 1)
            {
                var argTrim = argRaws[0].Trim();
                if (argTrim.StartsWith("#{") && argTrim.EndsWith('}'))
                    return $"ssMatch({recvSwift}, {TranspileAssociationList(argTrim[2..^1])})";
            }

            var swiftArgs = argRaws.Select(TranspileExpression).ToList();

            if (forceWidgetProps
                && swiftArgs.Count == 1
                && (WidgetPropSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetProp(selector) || WidgetPropertyMethods.IsProp(selector))
                && recvTrim is not "self" and not "super")
                return $"ssWidgetProp({recvSwift}, {EscapeSwiftString(selector.TrimEnd(':'))}, {swiftArgs[0]})";

            // Built-in Option & Result constructors
            if (recvTrim == "Option" && selector == "some:" && swiftArgs.Count == 1)
                return $"TalkDSLOption.some({swiftArgs[0]})";
            if (recvTrim == "Option" && selector == "ofNullable:" && swiftArgs.Count == 1)
                return $"TalkDSLOption.ofNullable({swiftArgs[0]})";
            if (recvTrim == "Result" && selector == "ok:" && swiftArgs.Count == 1)
                return $"TalkDSLResult.ok({swiftArgs[0]})";
            if (recvTrim == "Result" && selector == "error:" && swiftArgs.Count == 1)
                return $"TalkDSLResult.error({swiftArgs[0]})";

            // Built-in Async Task, Http, and MVU Cmd constructors & combinators
            if (recvTrim == "Task" && selector == "run:" && swiftArgs.Count == 1)
                return $"TalkDSLTask.run({swiftArgs[0]})";
            if (recvTrim == "Task" && selector == "delay:" && swiftArgs.Count == 1)
                return $"TalkDSLTask.delay({swiftArgs[0]})";
            if (recvTrim == "Task" && selector == "resolved:" && swiftArgs.Count == 1)
                return $"TalkDSLTask.resolved({swiftArgs[0]})";
            if (recvTrim == "Task" && selector == "rejected:" && swiftArgs.Count == 1)
                return $"TalkDSLTask.rejected({swiftArgs[0]})";
            if (recvTrim == "Task" && selector == "all:" && swiftArgs.Count == 1)
                return $"TalkDSLTask.all({swiftArgs[0]})";
            if (recvTrim == "Launcher" && selector == "openUrl:" && swiftArgs.Count == 1)
                return $"TalkDSLLauncher.openUrl({swiftArgs[0]})";
            if (recvTrim == "Http" && selector == "get:" && swiftArgs.Count == 1)
                return $"TalkDSLHttp.get({swiftArgs[0]})";
            if (recvTrim == "Http" && selector == "getBytes:" && swiftArgs.Count == 1)
                return $"TalkDSLHttp.getBytes({swiftArgs[0]})";
            if (recvTrim == "Http" && selector == "post:headers:body:" && swiftArgs.Count == 3)
                return $"TalkDSLHttp.post({swiftArgs[0]}, {swiftArgs[1]}, {swiftArgs[2]})";
            if (recvTrim == "Os" && selector == "env:" && swiftArgs.Count == 1)
                return $"ssOsEnv({swiftArgs[0]})";
            if (recvTrim == "Cmd" && selector is "ofMsg:" or "dispatch:" && swiftArgs.Count == 1)
                return $"TalkDSLCmd.ofMsg({swiftArgs[0]})";
            if (recvTrim == "Cmd" && selector is "delay:msg:" or "delay:dispatch:" && swiftArgs.Count == 2)
                return $"TalkDSLCmd.fromDelay({swiftArgs[0]}, msg: {swiftArgs[1]})";
            if (recvTrim == "Cmd" && selector == "delay:key:msg:" && swiftArgs.Count == 3)
                return $"TalkDSLCmd.fromDelay({swiftArgs[0]}, key: {swiftArgs[1]}, msg: {swiftArgs[2]})";
            if (recvTrim == "Cmd" && selector == "key:delay:dispatch:" && swiftArgs.Count == 3)
                return $"TalkDSLCmd.fromDelay({swiftArgs[1]}, key: {swiftArgs[0]}, msg: {swiftArgs[2]})";
            if (recvTrim == "Cmd" && selector == "run:onSuccess:onError:" && swiftArgs.Count == 3)
                return $"TalkDSLCmd.fromRun({swiftArgs[0]}, onSuccess: {swiftArgs[1]}, onError: {swiftArgs[2]})";
            if (recvTrim == "Cmd" && selector == "key:run:onSuccess:onError:" && swiftArgs.Count == 4)
                return $"TalkDSLCmd.fromRun({swiftArgs[1]}, key: {swiftArgs[0]}, onSuccess: {swiftArgs[2]}, onError: {swiftArgs[3]})";
            if (recvTrim == "Cmd" && selector == "batch:" && swiftArgs.Count == 1)
                return $"TalkDSLCmd.fromBatch({swiftArgs[0]})";
            if (recvTrim == "Cmd" && selector == "cancel:" && swiftArgs.Count == 1)
                return $"TalkDSLCmd.fromCancel({swiftArgs[0]})";
            if (recvTrim == "Cmd" && selector == "animate:" && swiftArgs.Count == 1)
                return $"TalkDSLCmd.fromAnimate({swiftArgs[0]})";
            if (recvTrim == "Cmd" && selector == "swipe:to:" && swiftArgs.Count == 2)
                return $"TalkDSLCmd.fromSwipe({swiftArgs[0]}, {swiftArgs[1]})";
            if (recvTrim == "Sub" && selector == "batch:" && swiftArgs.Count == 1)
                return $"TalkDSLSub.fromBatch({swiftArgs[0]})";
            if (recvTrim == "Sub" && selector == "key:every:dispatch:" && swiftArgs.Count == 3)
                return $"TalkDSLSub.fromEvery({swiftArgs[0]}, ms: {swiftArgs[1]}, msg: {swiftArgs[2]})";
            if (selector == "withCmd:" && swiftArgs.Count == 1)
                return $"ssWithCmd({recvSwift}, {swiftArgs[0]})";
            if (selector == "then:" && swiftArgs.Count == 1)
                return $"ssTaskThen({recvSwift}, {swiftArgs[0]})";
            if (selector == "catch:" && swiftArgs.Count == 1)
                return $"ssTaskCatch({recvSwift}, {swiftArgs[0]})";
            if (selector == "finally:" && swiftArgs.Count == 1)
                return $"ssTaskFinally({recvSwift}, {swiftArgs[0]})";
            if (selector == "toCmdOnSuccess:onError:" && swiftArgs.Count == 2)
                return $"ssTaskToCmd({recvSwift}, nil, {swiftArgs[0]}, {swiftArgs[1]})";
            if (selector == "toCmdKey:onSuccess:onError:" && swiftArgs.Count == 3)
                return $"ssTaskToCmd({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]}, {swiftArgs[2]})";

            // Built-in collection & block messages
            if (selector == "at:" && swiftArgs.Count == 1)
                return $"ssAt({recvSwift}, {swiftArgs[0]})";
            if (selector == "at:putImmutable:" && swiftArgs.Count == 2)
                return $"ssAtPutImmutable({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
            if (selector == "addImmutable:" && swiftArgs.Count == 1)
                return $"ssAddImmutable({recvSwift}, {swiftArgs[0]})";
            if (selector == "removeAtImmutable:" && swiftArgs.Count == 1)
                return $"ssRemoveAtImmutable({recvSwift}, {swiftArgs[0]})";
            if (selector == "value:" && swiftArgs.Count == 1)
                return $"ssCallBlock({recvSwift}, {swiftArgs[0]})";
            if (selector == "value:value:" && swiftArgs.Count == 2)
                return $"ssCallBlock({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
            if (selector == "collect:" && swiftArgs.Count == 1)
                return $"ssCollect({recvSwift}, {swiftArgs[0]})";
            if (selector == "select:" && swiftArgs.Count == 1)
                return $"ssSelect({recvSwift}, {swiftArgs[0]})";
            if (selector == "inject:into:" && swiftArgs.Count == 2)
                return $"ssInject({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
            if (selector == "inGroupsOf:" && swiftArgs.Count == 1)
                return $"ssInGroupsOf({recvSwift}, {swiftArgs[0]})";
            if (selector == "doubleToIntRatio:" && swiftArgs.Count == 1)
                return $"ssDoubleToIntRatio({recvSwift}, {swiftArgs[0]})";
            if (selector == "hexFromHsl:saturation:luminosity:" && swiftArgs.Count == 3)
                return $"ssHexFromHsl({swiftArgs[0]}, {swiftArgs[1]}, {swiftArgs[2]})";
            if (selector == "hexFromRgb:green:blue:" && swiftArgs.Count == 3)
                return $"ssHexFromRgb({swiftArgs[0]}, {swiftArgs[1]}, {swiftArgs[2]})";
            if (selector == "includesSubstring:" && swiftArgs.Count == 1)
                return $"ssIncludesSubstring({recvSwift}, {swiftArgs[0]})";
            if (selector == "indexOf:" && swiftArgs.Count == 1)
                return $"ssIndexOf({recvSwift}, {swiftArgs[0]})";
            if (selector == "indexOfSubstring:" && swiftArgs.Count == 1)
                return $"ssIndexOfSubstring({recvSwift}, {swiftArgs[0]})";
            if (selector == "jsonField:" && swiftArgs.Count == 1)
                return $"ssJsonField({recvSwift}, {swiftArgs[0]})";
            if (selector == "beginsWith:" && swiftArgs.Count == 1)
                return $"ssBeginsWith({recvSwift}, {swiftArgs[0]})";
            if (selector == "endsWith:" && swiftArgs.Count == 1)
                return $"ssEndsWith({recvSwift}, {swiftArgs[0]})";
            if (selector == "copyFrom:to:" && swiftArgs.Count == 2)
                return $"ssCopyFromTo({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
            if (selector == "or:" && swiftArgs.Count == 1)
                return $"ssOr({recvSwift}, {swiftArgs[0]})";
            if (selector == "and:" && swiftArgs.Count == 1)
                return $"ssAnd({recvSwift}, {swiftArgs[0]})";
            if (selector == "flatMap:" && swiftArgs.Count == 1)
                return $"ssFlatMap({recvSwift}, {swiftArgs[0]})";
            if (selector == "concat:" && swiftArgs.Count == 1)
                return $"ssListConcat({recvSwift}, {swiftArgs[0]})";

            // F#-style computation expression builder protocol (skip for `super` to preserve direct super dispatch)
            if (recvTrim != "super")
            {
                if (selector == "bind:do:" && swiftArgs.Count == 2)
                    return $"ssMonadBind({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
                if (selector == "return:" && swiftArgs.Count == 1)
                    return $"ssMonadReturn({recvSwift}, {swiftArgs[0]})";
                if (selector == "returnFrom:" && swiftArgs.Count == 1)
                    return $"ssMonadReturnFrom({recvSwift}, {swiftArgs[0]})";
                if (selector == "yield:" && swiftArgs.Count == 1)
                    return $"ssMonadYield({recvSwift}, {swiftArgs[0]})";
                if (selector == "yieldFrom:" && swiftArgs.Count == 1)
                    return $"ssMonadYieldFrom({recvSwift}, {swiftArgs[0]})";
                if (selector == "combine:with:" && swiftArgs.Count == 2)
                    return $"ssMonadCombine({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
                if (selector == "for:do:" && swiftArgs.Count == 2)
                    return $"ssMonadFor({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
                if (selector == "merge:with:do:" && swiftArgs.Count == 3)
                    return $"ssMonadMerge({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]}, {swiftArgs[2]})";
            }

            // Option / Result instance combinators
            if (selector == "defaultValue:" && swiftArgs.Count == 1)
                return $"ssDefaultValue({recvSwift}, {swiftArgs[0]})";
            if (selector == "defaultWith:" && swiftArgs.Count == 1)
                return $"ssDefaultWith({recvSwift}, {swiftArgs[0]})";
            if (selector == "map:" && swiftArgs.Count == 1)
                return $"ssMap({recvSwift}, {swiftArgs[0]})";
            if (selector == "mapError:" && swiftArgs.Count == 1)
                return $"ssMapError({recvSwift}, {swiftArgs[0]})";
            if (selector == "bind:" && swiftArgs.Count == 1)
                return $"ssBind({recvSwift}, {swiftArgs[0]})";
            if (selector == "filter:" && swiftArgs.Count == 1)
                return $"ssFilter({recvSwift}, {swiftArgs[0]})";
            if (selector == "matchSome:none:" && swiftArgs.Count == 2)
                return $"ssMatchSomeNone({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";
            if (selector == "matchOk:error:" && swiftArgs.Count == 2)
                return $"ssMatchOkError({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";

            // Widget container & property messages
            if (selector == "add:" && swiftArgs.Count == 1)
                return $"ssWidgetAdd({recvSwift}, {swiftArgs[0]})";
            if (selector == "flyout:" && swiftArgs.Count == 1)
                return $"ssWidgetSetChild({recvSwift}, 0, {swiftArgs[0]})";
            if (selector == "detail:" && swiftArgs.Count == 1)
                return $"ssWidgetSetChild({recvSwift}, 1, {swiftArgs[0]})";
            if ((WidgetPropSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetProp(selector) || WidgetPropertyMethods.IsProp(selector))
                && swiftArgs.Count == 1
                && recvTrim is not "self" and not "super")
                return $"ssWidgetProp({recvSwift}, {EscapeSwiftString(selector.TrimEnd(':'))}, {swiftArgs[0]})";

            // Transcript
            if (recvTrim == "Transcript" && selector is "show:" or "showCr:" && swiftArgs.Count == 1)
                return $"{{ print(ssAsString({swiftArgs[0]})); return nil }}()";

            // Conditional expression form
            if (selector == "ifTrue:" && swiftArgs.Count == 1)
                return $"(ssBool({recvSwift}) ? ssCallBlock({swiftArgs[0]}) : nil)";
            if (selector == "ifFalse:" && swiftArgs.Count == 1)
                return $"(!ssBool({recvSwift}) ? ssCallBlock({swiftArgs[0]}) : nil)";
            if (selector == "ifTrue:ifFalse:" && swiftArgs.Count == 2)
                return $"(ssBool({recvSwift}) ? ssCallBlock({swiftArgs[0]}) : ssCallBlock({swiftArgs[1]}))";
            if (selector == "ifFalse:ifTrue:" && swiftArgs.Count == 2)
                return $"(ssBool({recvSwift}) ? ssCallBlock({swiftArgs[1]}) : ssCallBlock({swiftArgs[0]}))";
            if (selector == "ifNil:" && swiftArgs.Count == 1)
                return $"ssIfNil({recvSwift}, {swiftArgs[0]})";
            if (selector == "ifNotNil:" && swiftArgs.Count == 1)
                return $"ssIfNotNil({recvSwift}, {swiftArgs[0]})";
            if (selector == "ifNil:ifNotNil:" && swiftArgs.Count == 2)
                return $"ssIfNilIfNotNil({recvSwift}, {swiftArgs[0]}, {swiftArgs[1]})";

            // SelectorMapper interop rules (PricingEngine, BiometricVault, OfflineSyncEngine, etc.)
            var receiverTypeHint = _varTypes.TryGetValue(recvTrim, out var inferred) ? inferred : recvTrim;
            var rule = _mapper.FindRule(receiverTypeHint, selector);
            if (rule is not null && !string.IsNullOrWhiteSpace(rule.SwiftTemplate))
            {
                var rendered = rule.SwiftTemplate;
                var typedRecv = _varTypes.TryGetValue(recvTrim, out var typeName)
                    ? $"({recvSwift} as! {typeName})"
                    : recvSwift;
                rendered = rendered.Replace("{receiver}", typedRecv);
                for (int i = 0; i < swiftArgs.Count; i++)
                {
                    var argCode = receiverTypeHint == "BiometricVault"
                        ? $"ssAsString({swiftArgs[i]})"
                        : swiftArgs[i];
                    rendered = rendered.Replace($"{{{i}}}", argCode);
                }
                return rendered;
            }

            // General Swift method call (self, super, workspace class instances)
            var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
            var callArgs = new List<string>();
            for (int i = 0; i < parts.Length && i < swiftArgs.Count; i++)
            {
                callArgs.Add(i == 0
                    ? swiftArgs[i]
                    : $"{EscapeSwiftIdent(parts[i])}: {swiftArgs[i]}");
            }

            var methodName = EscapeSwiftIdent(parts[0]);
            if (recvTrim is "self" or "super")
                return $"{(recvTrim == "self" ? "self" : "super")}.{methodName}({string.Join(", ", callArgs)})";

            if (TryResolveClassSideReceiver(recvTrim, recvSwift, out var className))
                return $"{EscapeSwiftIdent(className)}.{methodName}({string.Join(", ", callArgs)})";

            if (_varTypes.TryGetValue(recvTrim, out var knownType))
                return $"({recvSwift} as! {knownType}).{methodName}({string.Join(", ", callArgs)})";

            if (_workspaceClasses.Contains(recvTrim))
                return $"{recvSwift}.{methodName}({string.Join(", ", callArgs)})";

            if (IsMvuAppLifecycleMethod(methodName, swiftArgs.Count))
                return $"({recvSwift} as! TalkDSLMVUApp).{methodName}({string.Join(", ", callArgs)})";

            return swiftArgs.Count == 0
                ? $"ssSend({recvSwift}, {EscapeSwiftString(methodName)})"
                : $"ssSend({recvSwift}, {EscapeSwiftString(methodName)}, {string.Join(", ", swiftArgs)})";
        }

        private string TranspileAssociationList(string inner)
        {
            var entries = SplitStatements(inner);
            var pairs = new List<string>();
            foreach (var entry in entries)
            {
                var arrow = FindTopLevelArrow(entry);
                if (arrow < 0) continue;
                var k = TranspileExpression(entry[..arrow].Trim());
                var v = TranspileExpression(entry[(arrow + 2)..].Trim());
                pairs.Add($"({k}, {v})");
            }
            return $"[{string.Join(", ", pairs)}]";
        }

        private string TranspileArrayLiteral(string inner)
        {
            var tokens = TokenizeTopLevel(inner);
            var elems = tokens.Select(TranspileExpression);
            return $"[Any?]([{string.Join(", ", elems)}])";
        }

        private string TranspileBlockLiteral(string blockExpr)
        {
            var inner = blockExpr[1..^1].Trim();
            var parameters = new List<string>();
            var pipeIdx = FindBlockParamSeparator(inner);
            if (pipeIdx >= 0)
            {
                var paramPart = inner[..pipeIdx].Trim();
                foreach (Match pm in Regex.Matches(paramPart, @":([A-Za-z_][A-Za-z0-9_]*)"))
                    parameters.Add(pm.Groups[1].Value);
                inner = inner[(pipeIdx + 1)..].Trim();
            }

            foreach (var p in parameters)
                _blockParamDepth[p] = _blockParamDepth.GetValueOrDefault(p) + 1;

            List<string> bodyLines;
            try
            {
                bodyLines = TranspileBlockStatements("[" + inner + "]", allowNonLocalReturn: false);
            }
            finally
            {
                foreach (var p in parameters)
                    _blockParamDepth[p] = Math.Max(0, _blockParamDepth.GetValueOrDefault(p) - 1);
            }

            // Swift closure parameters are immutable; `[ :col :x | col := … ]` rebinds through a var copy.
            bool Assigned(string p) => Regex.IsMatch(inner, $@"(?<![A-Za-z0-9_:#]){Regex.Escape(p)}\s*:=");
            var sig = parameters.Count == 0
                ? "() -> Any? in"
                : $"({string.Join(", ", parameters.Select(p => $"{EscapeSwiftIdent(Assigned(p) ? p + "__arg" : p)}: Any?"))}) -> Any? in";
            var copies = parameters.Where(Assigned)
                .Select(p => $"var {EscapeSwiftIdent(p)}: Any? = {EscapeSwiftIdent(p + "__arg")}");

            return $"{{ {sig} {string.Join("; ", copies.Concat(bodyLines))} }}";
        }

        // ---------------------------------------------------------------------
        // Lexical Helpers
        // ---------------------------------------------------------------------

        private static string StripCommentsAndPragmas(string source)
        {
            var sb = new StringBuilder(source.Length);
            bool inStr = false;
            bool inComment = false;
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (!inComment && c == '\'')
                {
                    inStr = !inStr;
                    sb.Append(c);
                    continue;
                }
                if (!inStr && c == '"')
                {
                    inComment = !inComment;
                    continue;
                }
                if (!inComment) sb.Append(c);
            }

            var noComments = sb.ToString();
            return Regex.Replace(noComments, @"<[A-Za-z_][A-Za-z0-9_]*:[^>]+>", " ").Trim();
        }

        private string ExtractInlineTemporaries(string text, HashSet<string> declared, List<string> outLines)
        {
            var trimmed = text.TrimStart();
            if (!trimmed.StartsWith('|')) return text;
            var endPipe = trimmed.IndexOf('|', 1);
            if (endPipe <= 0) return text;
            var namesPart = trimmed[1..endPipe];
            if (!Regex.IsMatch(namesPart, @"^[\sA-Za-z_][A-Za-z0-9_\s]*$")) return text;

            foreach (var name in namesPart.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                _locals.Add(name);
                if (declared.Add(name))
                    outLines.Add($"var {EscapeSwiftIdent(name)}: Any? = nil");
            }
            return trimmed[(endPipe + 1)..].TrimStart();
        }

        private static List<string> SplitStatements(string text)
        {
            var result = new List<string>();
            var sb = new StringBuilder();
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\'')
                {
                    if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                    {
                        sb.Append("''");
                        i++;
                        continue;
                    }
                    inStr = !inStr;
                    sb.Append(c);
                    continue;
                }
                if (!inStr)
                {
                    if (c == '(') paren++;
                    else if (c == ')') paren--;
                    else if (c == '[') bracket++;
                    else if (c == ']') bracket--;
                    else if (c == '{') brace++;
                    else if (c == '}') brace--;
                    else if (c == '.' && paren == 0 && bracket == 0 && brace == 0)
                    {
                        bool isDecimal = i > 0 && char.IsDigit(text[i - 1])
                                      && i + 1 < text.Length && char.IsDigit(text[i + 1]);
                        if (!isDecimal)
                        {
                            var s = sb.ToString().Trim();
                            if (s.Length > 0) result.Add(s);
                            sb.Clear();
                            continue;
                        }
                    }
                }
                sb.Append(c);
            }

            var tail = sb.ToString().Trim();
            if (tail.Length > 0) result.Add(tail);
            return result;
        }

        private static List<string> SplitTopLevel(string text, char sep)
        {
            var result = new List<string>();
            var sb = new StringBuilder();
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\'')
                {
                    if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                    {
                        sb.Append("''");
                        i++;
                        continue;
                    }
                    inStr = !inStr;
                    sb.Append(c);
                    continue;
                }
                if (!inStr)
                {
                    if (c == '(') paren++;
                    else if (c == ')') paren--;
                    else if (c == '[') bracket++;
                    else if (c == ']') bracket--;
                    else if (c == '{') brace++;
                    else if (c == '}') brace--;
                    else if (c == sep && paren == 0 && bracket == 0 && brace == 0)
                    {
                        result.Add(sb.ToString());
                        sb.Clear();
                        continue;
                    }
                }
                sb.Append(c);
            }
            result.Add(sb.ToString());
            return result;
        }

        private static List<string> TokenizeTopLevel(string text)
        {
            var tokens = new List<string>();
            int i = 0;
            while (i < text.Length)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                if (i >= text.Length) break;

                int start = i;
                char c = text[i];

                if (c == '\'')
                {
                    i++;
                    while (i < text.Length)
                    {
                        if (text[i] == '\'' && i + 1 < text.Length && text[i + 1] == '\'') { i += 2; continue; }
                        if (text[i] == '\'') { i++; break; }
                        i++;
                    }
                    tokens.Add(text[start..i]);
                    continue;
                }

                if (c == '#' && i + 1 < text.Length && (text[i + 1] == '(' || text[i + 1] == '{'))
                {
                    char open = text[i + 1];
                    char close = open == '(' ? ')' : '}';
                    i += 2;
                    int depth = 1;
                    bool inStr = false;
                    while (i < text.Length && depth > 0)
                    {
                        if (text[i] == '\'') inStr = !inStr;
                        else if (!inStr)
                        {
                            if (text[i] == open) depth++;
                            else if (text[i] == close) depth--;
                        }
                        i++;
                    }
                    tokens.Add(text[start..i]);
                    continue;
                }

                if (c is '(' or '[' or '{')
                {
                    char close = c == '(' ? ')' : c == '[' ? ']' : '}';
                    i++;
                    int depth = 1;
                    bool inStr = false;
                    while (i < text.Length && depth > 0)
                    {
                        if (text[i] == '\'') inStr = !inStr;
                        else if (!inStr)
                        {
                            if (text[i] == c) depth++;
                            else if (text[i] == close) depth--;
                        }
                        i++;
                    }
                    tokens.Add(text[start..i]);
                    continue;
                }

                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('(' or ')' or '[' or ']' or '{' or '}'))
                    i++;
                // Lone ')' / ']' / '}' (or other single punctuation) must advance — otherwise we
                // append empty tokens forever and OOM (Array dimensions exceeded).
                if (i == start)
                    i++;

                tokens.Add(text[start..i]);
            }
            return tokens;
        }

        private static (string Receiver, string Selector, List<string> Args)? SplitKeywordMessage(string expr)
        {
            var tokens = TokenizeTopLevel(expr);
            int firstKwIdx = -1;
            for (int i = 1; i < tokens.Count; i++)
            {
                if (IsKeywordToken(tokens[i]))
                {
                    firstKwIdx = i;
                    break;
                }
            }
            if (firstKwIdx < 1) return null;

            var receiver = string.Join(" ", tokens.Take(firstKwIdx));
            var selector = new StringBuilder();
            var args = new List<string>();

            int i2 = firstKwIdx;
            while (i2 < tokens.Count)
            {
                if (!IsKeywordToken(tokens[i2])) return null;
                selector.Append(tokens[i2]);
                i2++;
                var argTokens = new List<string>();
                while (i2 < tokens.Count && !IsKeywordToken(tokens[i2]))
                {
                    argTokens.Add(tokens[i2]);
                    i2++;
                }
                if (argTokens.Count == 0) return null;
                args.Add(string.Join(" ", argTokens));
            }

            return (receiver, selector.ToString(), args);
        }

        private static bool IsKeywordToken(string tok)
            => tok.Length >= 2 && tok.EndsWith(':') && char.IsLetter(tok[0]) && tok[..^1].All(ch => char.IsLetterOrDigit(ch) || ch == '_');

        private static (string Left, string Op, string Right)? SplitTopLevelBinaryOp(string expr)
        {
            var ops = new[] { "==", "~=", "!=", "<=", ">=", "//", "\\\\", "+", "-", "*", "/", "%", ",", "<", ">", "=" };
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false;

            for (int i = 0; i < expr.Length; i++)
            {
                char c = expr[i];
                if (c == '\'') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (paren == 0 && bracket == 0 && brace == 0 && i > 0)
                {
                    foreach (var op in ops)
                    {
                        if (i + op.Length < expr.Length && expr.AsSpan(i, op.Length).SequenceEqual(op))
                        {
                            // Don't split `:=` or `->` or unary negative number after operator
                            if (op == "=" && (expr[i - 1] == ':' || expr[i - 1] == '=' || expr[i - 1] == '~' || expr[i - 1] == '!' || expr[i - 1] == '<' || expr[i - 1] == '>'))
                                continue;
                            if (op == "-" && i + 1 < expr.Length && expr[i + 1] == '>')
                                continue;
                            var left = expr[..i].Trim();
                            var right = expr[(i + op.Length)..].Trim();
                            if (left.Length > 0 && right.Length > 0)
                                return (left, op, right);
                        }
                    }
                }
            }
            return null;
        }

        private static int FindTopLevelAssign(string text)
        {
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false;
            for (int i = 0; i < text.Length - 1; i++)
            {
                char c = text[i];
                if (c == '\'') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (paren == 0 && bracket == 0 && brace == 0 && c == ':' && text[i + 1] == '=')
                    return i;
            }
            return -1;
        }

        private static int FindTopLevelArrow(string text)
        {
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false;
            for (int i = 0; i < text.Length - 1; i++)
            {
                char c = text[i];
                if (c == '\'') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (paren == 0 && bracket == 0 && brace == 0 && c == '-' && text[i + 1] == '>')
                    return i;
            }
            return -1;
        }

        private static int FindBlockParamSeparator(string inner)
        {
            var trimmed = inner.TrimStart();
            if (!trimmed.StartsWith(':')) return -1;
            int pipe = inner.IndexOf('|');
            if (pipe < 0) return -1;
            var before = inner[..pipe].Trim();
            return Regex.IsMatch(before, @"^(?::[A-Za-z_][A-Za-z0-9_]*\s*)+$") ? pipe : -1;
        }

        private static bool IsBracketBlock(string expr)
            => expr.StartsWith('[') && expr.EndsWith(']') && IsSingleBalancedGroup(expr, '[', ']');

        private static bool IsSingleStringLiteral(string expr)
        {
            if (expr.Length < 2 || expr[0] != '\'' || expr[^1] != '\'') return false;
            for (int i = 1; i < expr.Length - 1; i++)
            {
                if (expr[i] == '\'')
                {
                    if (i + 1 < expr.Length - 1 && expr[i + 1] == '\'') { i++; continue; }
                    return false;
                }
            }
            return true;
        }

        private static bool IsSingleBalancedGroup(string expr, char open, char close)
        {
            if (expr.Length < 2 || expr[0] != open || expr[^1] != close) return false;
            int depth = 0;
            bool inStr = false;
            for (int i = 0; i < expr.Length; i++)
            {
                char c = expr[i];
                if (c == '\'') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == open) depth++;
                else if (c == close)
                {
                    depth--;
                    if (depth == 0 && i < expr.Length - 1) return false;
                }
            }
            return depth == 0;
        }

        private static string UnescapeSmalltalkString(string s)
            => s.Replace("''", "'");

        private static string EscapeSwiftString(string s)
            => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";
    }
}
