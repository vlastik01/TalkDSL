using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Parsing;
using St2Native.Core.Primitives;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace St2Native.Core.Emitters;

public class KotlinEmitter
{
    private readonly SelectorMapper _mapper;
    private readonly NativeEmissionMode _mode;
    private readonly StandaloneArchitecture _standaloneArch;
    private IReadOnlyList<string>? _releaseMessages;
    private HashSet<string>? _payloadMessageNames;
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
        // DockPanel stretch — was falling through to reflective ssSend.
        "fillHeight:", "fillWidth:",
        // BugBoard (BugSweeper) — remigrate: BuiltInClassCatalog + BundledResolvedGaps/BugBoard.md
        "rows:", "cols:", "bugs:", "boardKey:", "boardGeneration:",
        "onFlagged:", "onStarted:", "onEnded:"
    };

    private static readonly HashSet<string> WidgetFlagSelectors = new(StringComparer.Ordinal)
    {
        "bold", "italic", "aspectFit", "searchBar", "fillHeight", "fillWidth"
    };

    private static readonly HashSet<string> KotlinKeywords = new(StringComparer.Ordinal)
    {
        "as", "break", "class", "continue", "do", "else", "false", "for", "fun",
        "if", "in", "interface", "is", "null", "object", "package", "return",
        "super", "this", "throw", "true", "try", "typealias", "typeof", "val",
        "var", "when", "while"
    };

    public KotlinEmitter(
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
            return StandaloneKotlinFileBundle.JoinForPreview(EmitFiles(classes, methods, spec));
        return EmitMonolith(classes, methods, spec);
    }

    /// <summary>
    /// Standalone multi-file package. Empty when not in <see cref="NativeEmissionMode.Standalone"/>.
    /// </summary>
    public IReadOnlyList<KotlinEmitFile> EmitFiles(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ResolvedProjectSpec? spec = null)
    {
        if (!EmissionModeHelpers.IsStandalone(_mode))
            return Array.Empty<KotlinEmitFile>();

        WidgetPropertyMethods.Register(methods);
        var primitiveCatalog = CanonicalPrimitiveCatalog.FromInteropConfig(_mapper.Config);
        PrimitiveContractValidator.ValidateOrThrow(methods, primitiveCatalog);
        _standaloneShapes = StandaloneMvuAnalyzer.AnalyzeAll(classes, methods);
        _releaseMessages = ReleaseMessageCatalog.Collect(methods);

        var libs = spec?.RequiredLibraries ?? _mapper.Config.Libraries;
        var libImports = libs.Where(l => l.Kind == "kmp-gradle").SelectMany(l => l.Imports)
            .Distinct(StringComparer.Ordinal).ToList();
        var hasOfflineSyncImport = libImports.Any(i =>
            i.Equals("com.talkdsl.sync.OfflineSyncEngine", StringComparison.Ordinal) ||
            i.EndsWith(".OfflineSyncEngine", StringComparison.Ordinal));
        var projectName = spec?.Definition.Name;
        var files = new List<KotlinEmitFile>();

        // Runtime.kt
        {
            var sb = new StringBuilder();
            AppendPackageAndImports(sb, compose: true, viewModel: false, libImports, hasOfflineSyncImport, runtimeImports: true);
            EmitKotlinRuntime(sb, includeFallbackOfflineSyncEngine: !hasOfflineSyncImport, standaloneCompose: true);
            AppIrPrimitiveLoweringEmitter.EmitKotlin(sb, primitiveCatalog);
            var runtime = StandaloneKotlinEmit.ApplyModelCollectionAccess(
                sb.ToString(),
                _standaloneShapes ?? new Dictionary<string, StandaloneMvuAnalyzer.AppShape>(StringComparer.Ordinal));
            files.Add(ScrubFile("Runtime.kt", new StringBuilder(runtime), projectName));
        }

        // Msg — public for MVU/UDF; internal-only bridge for ViewModel (not a handoff type).
        var hasMsg = false;
        _payloadMessageNames = new HashSet<string>(StringComparer.Ordinal);
        if (_standaloneShapes.Count > 0)
        {
            var merged = StandaloneKotlinEmit.MergedMessages(_standaloneShapes.Values);
            hasMsg = merged.Count > 0;
            foreach (var msg in merged.Where(m => m.PayloadFields.Count > 0))
                _payloadMessageNames.Add(msg.Name);
            if (merged.Count > 0)
            {
                var viewModelHidesMsg = _standaloneArch == StandaloneArchitecture.ViewModel;
                var sb = new StringBuilder();
                AppendPackageAndImports(sb, compose: false, viewModel: false, libImports: null, hasOfflineSyncImport: false);
                StandaloneKotlinEmit.EmitMsg(sb, merged, internalApi: viewModelHidesMsg);
                var msgPath = viewModelHidesMsg ? "internal/Msg.kt" : "Msg.kt";
                files.Add(ScrubFile(msgPath, sb, projectName));
            }
        }

        // model/<App>Model.kt
        foreach (var shape in _standaloneShapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
        {
            var sb = new StringBuilder();
            AppendPackageAndImports(sb, compose: false, viewModel: false, libImports: null, hasOfflineSyncImport: false);
            StandaloneKotlinEmit.EmitModel(sb, shape);
            files.Add(ScrubFile(
                $"model/{StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName)}.kt", sb, projectName));
        }

        var workspaceClassNames = classes.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var filteredClasses = classes
            .Where(c => c.Platform is not (TargetPlatform.iOS or TargetPlatform.macOS or TargetPlatform.Windows))
            .ToList();

        foreach (var cls in filteredClasses)
        {
            var needsCompose = cls.SuperclassName == "SmalltalkMVUApp";
            var sb = new StringBuilder();
            AppendPackageAndImports(sb, compose: needsCompose, viewModel: false, libImports, hasOfflineSyncImport);
            EmitOneClass(sb, classes, methods, cls, workspaceClassNames);
            files.Add(ScrubFile($"{cls.Name}.kt", sb, projectName));
        }

        if (StandaloneArchitectureHelpers.UsesViewModelHost(_standaloneArch))
        {
            foreach (var shape in _standaloneShapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
            {
                var sb = new StringBuilder();
                AppendPackageAndImports(sb, compose: true, viewModel: true, libImports: null, hasOfflineSyncImport: false);
                sb.AppendLine(_standaloneArch == StandaloneArchitecture.ViewModel
                    ? "// Architecture: ViewModel + StateFlow (team choice)"
                    : "// Architecture: UDF reducer + ViewModel.dispatch (team choice)");
                sb.AppendLine();
                StandaloneKotlinArchEmit.EmitOneApp(sb, shape, methods, _standaloneArch, hasMsg);
                files.Add(ScrubFile($"{shape.ClassName}ViewModel.kt", sb, projectName));
            }
        }

        return files;
    }

    private static KotlinEmitFile ScrubFile(string relativePath, StringBuilder sb, string? projectName)
        => new(relativePath.Replace('\\', '/'), StandaloneKotlinBrand.Scrub(sb.ToString(), projectName));

    private void AppendPackageAndImports(
        StringBuilder sb,
        bool compose,
        bool viewModel,
        IReadOnlyList<string>? libImports,
        bool hasOfflineSyncImport,
        bool runtimeImports = false)
    {
        sb.AppendLine("package com.talkdsl.generated");
        sb.AppendLine();
        if (runtimeImports)
        {
            sb.AppendLine("import java.net.URI");
            sb.AppendLine("import java.net.http.HttpClient");
            sb.AppendLine("import java.net.http.HttpRequest");
            sb.AppendLine("import java.net.http.HttpResponse");
            sb.AppendLine("import java.time.Duration");
            sb.AppendLine("import java.util.UUID");
            sb.AppendLine("import java.util.concurrent.CancellationException");
            sb.AppendLine("import java.util.concurrent.CompletableFuture");
            sb.AppendLine("import java.util.concurrent.CompletionException");
            sb.AppendLine("import java.util.concurrent.ConcurrentHashMap");
            sb.AppendLine("import java.util.concurrent.Executors");
            sb.AppendLine("import java.util.concurrent.ScheduledExecutorService");
            sb.AppendLine("import java.util.concurrent.TimeUnit");
            sb.AppendLine("import java.util.concurrent.atomic.AtomicBoolean");
        }
        if (compose)
        {
            sb.AppendLine("import androidx.compose.foundation.clickable");
            sb.AppendLine("import androidx.compose.foundation.layout.Arrangement");
            sb.AppendLine("import androidx.compose.foundation.layout.Column");
            sb.AppendLine("import androidx.compose.foundation.layout.Row");
            sb.AppendLine("import androidx.compose.foundation.layout.padding");
            sb.AppendLine("import androidx.compose.material3.Button");
            sb.AppendLine("import androidx.compose.material3.Text");
            sb.AppendLine("import androidx.compose.runtime.Composable");
            sb.AppendLine("import androidx.compose.ui.Modifier");
            sb.AppendLine("import androidx.compose.ui.text.font.FontWeight");
            sb.AppendLine("import androidx.compose.ui.unit.dp");
            sb.AppendLine("import androidx.compose.ui.unit.sp");
        }
        if (viewModel)
            StandaloneKotlinArchEmit.EmitImports(sb, _standaloneArch);
        if (libImports is not null)
        {
            foreach (var imp in libImports)
                sb.AppendLine($"import {imp}");
        }
        else if (hasOfflineSyncImport)
            sb.AppendLine("import com.talkdsl.sync.OfflineSyncEngine");
        sb.AppendLine();
    }

    private string EmitMonolith(IReadOnlyList<ClassNode> classes, IReadOnlyList<MethodNode> methods, ResolvedProjectSpec? spec)
    {
        var primitiveCatalog = CanonicalPrimitiveCatalog.FromInteropConfig(_mapper.Config);
        PrimitiveContractValidator.ValidateOrThrow(methods, primitiveCatalog);

        var sb = new StringBuilder();
        if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
        {
            sb.AppendLine("// Auto-generated by TalkDSL (st2native) — Kotlin / Jetpack Compose Target");
            if (spec is not null)
                sb.AppendLine($"// Extracted Project: {spec.Definition.Name} (Entry: {spec.Definition.EntryClass})");
        }
        sb.AppendLine("package com.talkdsl.generated");
        sb.AppendLine();
        sb.AppendLine("import java.net.URI");
        sb.AppendLine("import java.net.http.HttpClient");
        sb.AppendLine("import java.net.http.HttpRequest");
        sb.AppendLine("import java.net.http.HttpResponse");
        sb.AppendLine("import java.time.Duration");
        sb.AppendLine("import java.util.UUID");
        sb.AppendLine("import java.util.concurrent.CancellationException");
        sb.AppendLine("import java.util.concurrent.CompletableFuture");
        sb.AppendLine("import java.util.concurrent.CompletionException");
        sb.AppendLine("import java.util.concurrent.ConcurrentHashMap");
        sb.AppendLine("import java.util.concurrent.Executors");
        sb.AppendLine("import java.util.concurrent.ScheduledExecutorService");
        sb.AppendLine("import java.util.concurrent.TimeUnit");
        sb.AppendLine("import java.util.concurrent.atomic.AtomicBoolean");
        if (EmissionModeHelpers.ShouldEmitComposeViews(_mode))
        {
            sb.AppendLine("import androidx.compose.foundation.clickable");
            sb.AppendLine("import androidx.compose.foundation.layout.Arrangement");
            sb.AppendLine("import androidx.compose.foundation.layout.Column");
            sb.AppendLine("import androidx.compose.foundation.layout.Row");
            sb.AppendLine("import androidx.compose.foundation.layout.padding");
            sb.AppendLine("import androidx.compose.material3.Button");
            sb.AppendLine("import androidx.compose.material3.Text");
            sb.AppendLine("import androidx.compose.runtime.Composable");
            sb.AppendLine("import androidx.compose.ui.Modifier");
            sb.AppendLine("import androidx.compose.ui.text.font.FontWeight");
            sb.AppendLine("import androidx.compose.ui.unit.dp");
            sb.AppendLine("import androidx.compose.ui.unit.sp");
        }
        sb.AppendLine();

        var libs = spec?.RequiredLibraries ?? _mapper.Config.Libraries;
        var emittedImports = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lib in libs.Where(l => l.Kind == "kmp-gradle"))
        {
            foreach (var imp in lib.Imports)
            {
                if (emittedImports.Add(imp))
                    sb.AppendLine($"import {imp}");
            }
        }
        sb.AppendLine();

        var hasOfflineSyncImport = emittedImports.Any(i =>
            i.Equals("com.talkdsl.sync.OfflineSyncEngine", StringComparison.Ordinal) ||
            i.EndsWith(".OfflineSyncEngine", StringComparison.Ordinal));

        EmitKotlinRuntime(
            sb,
            includeFallbackOfflineSyncEngine: !hasOfflineSyncImport,
            standaloneCompose: EmissionModeHelpers.ShouldEmitComposeViews(_mode));
        AppIrPrimitiveLoweringEmitter.EmitKotlin(sb, primitiveCatalog);
        _standaloneShapes = EmissionModeHelpers.ShouldEmitTypedMvu(_mode)
            ? StandaloneMvuAnalyzer.AnalyzeAll(classes, methods)
            : null;
        _payloadMessageNames = _standaloneShapes is { Count: > 0 }
            ? StandaloneKotlinEmit.MergedMessages(_standaloneShapes.Values)
                .Where(m => m.PayloadFields.Count > 0)
                .Select(m => m.Name)
                .ToHashSet(StringComparer.Ordinal)
            : null;
        _releaseMessages = EmissionModeHelpers.ShouldEmitReleaseMessages(_mode)
            ? ReleaseMessageCatalog.Collect(methods)
            : null;
        if (_standaloneShapes is not null && _standaloneShapes.Count > 0)
            StandaloneKotlinEmit.EmitModelsAndMessages(sb, _standaloneShapes);
        else if (_releaseMessages is not null)
            ReleaseMessageCatalog.EmitKotlin(sb, _releaseMessages);

        var workspaceClassNames = classes.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var filteredClasses = classes
            .Where(c => c.Platform is not (TargetPlatform.iOS or TargetPlatform.macOS or TargetPlatform.Windows))
            .ToList();

        foreach (var cls in filteredClasses)
            EmitOneClass(sb, classes, methods, cls, workspaceClassNames);

        if (EmissionModeHelpers.ShouldEmitInspectorHooks(_mode))
        {
            sb.AppendLine();
            sb.AppendLine("""
object TalkDSLDevInspector {
    private var socket: java.net.http.WebSocket? = null
    @Volatile private var resumeLatch: java.util.concurrent.CountDownLatch? = null

    fun connect(hostIp: String = "10.0.2.2", port: Int = 5199) {
        try {
            val client = java.net.http.HttpClient.newHttpClient()
            socket = client.newWebSocketBuilder()
                .buildAsync(java.net.URI.create("ws://$hostIp:$port/inspector"), object : java.net.http.WebSocket.Listener {
                    override fun onText(webSocket: java.net.http.WebSocket, data: CharSequence, last: Boolean): java.util.concurrent.CompletionStage<*> {
                        if (data.toString().contains("resume")) resumeLatch?.countDown()
                        webSocket.request(1)
                        return java.util.concurrent.CompletableFuture.completedFuture(null)
                    }
                }).join()
            System.err.println("TalkDSLDevInspector: connected to ws://$hostIp:$port/inspector")
        } catch (ex: Exception) {
            socket = null
            System.err.println("TalkDSLDevInspector: connect failed ($hostIp:$port) — ${ex.message}")
        }
    }

    fun halt(location: String, file: String, line: Int) {
        val sock = socket
        if (sock == null) {
            System.err.println("TalkDSLDevInspector: not connected; ignoring halt at $location ($file:$line)")
            return
        }
        val latch = java.util.concurrent.CountDownLatch(1)
        resumeLatch = latch
        sock.sendText("{\"event\":\"halt\",\"location\":\"$location\",\"file\":\"$file\",\"line\":$line}", true)
        // Bound wait so a dead browser cannot ANR the device forever.
        if (!latch.await(10, java.util.concurrent.TimeUnit.MINUTES)) {
            System.err.println("TalkDSLDevInspector: resume timed out at $location ($file:$line)")
        }
    }
}
""");
        }

        return sb.ToString();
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
            sb.AppendLine($"// Source: {Path.GetFileName(cls.FilePath)}:{Math.Max(1, cls.StartLine)}");
        sb.AppendLine($"open class {cls.Name} : {baseType}() {{");

        var ivars = CollectAllInstanceVariables(classes, cls);
        foreach (var ivar in cls.InstanceVariables)
            sb.AppendLine($"    var {EscapeKotlinIdent(ivar)}: Any? = null");

        var clsMethods = methods
            .Where(m => m.ClassName == cls.Name &&
                        m.Platform is TargetPlatform.Shared or TargetPlatform.Android)
            .GroupBy(m => (m.Selector, m.IsClassSide))
            .Select(g => g.FirstOrDefault(m => m.Platform == TargetPlatform.Android)
                      ?? g.First())
            .ToList();

        var instanceMethods = clsMethods.Where(m => !m.IsClassSide).ToList();
        var classSideMethods = clsMethods.Where(m => m.IsClassSide).ToList();

        foreach (var m in instanceMethods)
            EmitMethod(sb, classes, methods, cls, m, workspaceClassNames, ivars, indent: "    ", isCompanion: false);

        if (classSideMethods.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("    companion object {");
            foreach (var m in classSideMethods)
                EmitMethod(sb, classes, methods, cls, m, workspaceClassNames, ivars, indent: "        ", isCompanion: true);
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        sb.AppendLine();
    }

    private void EmitMethod(
        StringBuilder sb,
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ClassNode cls,
        MethodNode m,
        HashSet<string> workspaceClassNames,
        HashSet<string> ivars,
        string indent,
        bool isCompanion)
    {
        sb.AppendLine();
        if (EmissionModeHelpers.ShouldEmitSourceMaps(_mode))
            sb.AppendLine($"{indent}// Source: {Path.GetFileName(m.FilePath)}:{Math.Max(1, m.StartLine)}");
        var methodName = EscapeKotlinIdent(ToCamelCase(m.Selector));
        var paramList = string.Join(", ", m.Parameters.Select(p => $"{EscapeKotlinIdent(p)}: Any?"));
        var funMod = isCompanion
            ? "fun"
            : NeedsOverride(classes, methods, cls, m)
                ? "override fun"
                : "open fun";
        var emptyPure = EmissionModeHelpers.IsPureNative(_mode)
            && EmissionModeHelpers.BodyIsEffectivelyEmpty(m.BodySource);
        if (emptyPure)
        {
            sb.AppendLine($"{indent}{funMod} {methodName}({paramList}) {{");
            sb.AppendLine($"{indent}}}");
            return;
        }

        StandaloneMvuAnalyzer.AppShape? shape = null;
        _standaloneShapes?.TryGetValue(cls.Name, out shape);

        // Standalone init → typed Model constructor (no map literal) when init is a pure literal dict.
        if (EmissionModeHelpers.ShouldEmitTypedMvu(_mode)
            && !isCompanion
            && m.Selector == "init"
            && shape is not null
            && StandaloneMvuAnalyzer.HasSimpleLiteralInit(m.BodySource ?? ""))
        {
            sb.AppendLine($"{indent}{funMod} {methodName}(): Any? = {StandaloneKotlinEmit.EmitModelConstructor(shape)}");
            return;
        }

        // Standalone view → @Composable when the cascade is supported.
        if (EmissionModeHelpers.ShouldEmitComposeViews(_mode)
            && !isCompanion
            && m.Selector == "view:dispatch:"
            && shape is not null)
        {
            var composeBody = StandaloneKotlinEmit.TryEmitComposeViewBody(m, shape);
            if (composeBody is not null)
            {
                sb.AppendLine($"{indent}override fun usesComposeView(): Boolean = true");
                sb.AppendLine();
                sb.AppendLine($"{indent}@Composable");
                sb.AppendLine($"{indent}override fun ComposeView(model: Any?, dispatch: Any?) {{");
                foreach (var line in composeBody)
                    sb.AppendLine($"{indent}    {line}");
                sb.AppendLine($"{indent}}}");
                sb.AppendLine();
                // Keep a stub viewDispatch for the MVU store / non-Compose hosts.
                sb.AppendLine($"{indent}{funMod} {methodName}({paramList}): Any? = TalkDSLWidget(\"VerticalStack\")");
                return;
            }
        }

        sb.AppendLine($"{indent}{funMod} {methodName}({paramList}): Any? {{");

        var sourceName = string.IsNullOrEmpty(m.FilePath) ? "unknown.st" : Path.GetFileName(m.FilePath);
        if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
        {
            var rawLines = m.BodySource.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < rawLines.Length; i++)
            {
                var trimmed = rawLines[i].Trim();
                if (trimmed.Length == 0) continue;
                var sourceLine = Math.Max(1, m.StartLine) + i + 1;
                var comment = trimmed.Replace("*/", "* /");
                sb.AppendLine($"{indent}    // ST ({sourceName}:{sourceLine}): {comment}");
            }
        }

        var transpiler = new MethodBodyTranspiler(
            _mapper,
            workspaceClassNames,
            isCompanion ? new HashSet<string>(StringComparer.Ordinal) : ivars,
            m.Parameters.ToHashSet(StringComparer.Ordinal),
            m.Temporaries.ToHashSet(StringComparer.Ordinal),
            cls.Name,
            m.Selector,
            sourceName,
            m.StartLine,
            m.BodySource,
            _mode,
            _releaseMessages,
            shape,
            _payloadMessageNames,
            _standaloneShapes?.Count ?? 0);
        var bodyLines = transpiler.Transpile(m.BodySource, m.Temporaries);
        if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
            sb.AppendLine($"{indent}    // Smalltalk: {m.Selector}");
        foreach (var line in bodyLines)
            sb.AppendLine($"{indent}    {line}");

        sb.AppendLine($"{indent}}}");
    }

    public string EmitBuildGradleKts(ResolvedProjectSpec spec, string? projectRoot = null, string? outputDir = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("plugins {");
        sb.AppendLine("    kotlin(\"jvm\") version \"2.2.21\"");
        sb.AppendLine("    application");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("repositories {");
        sb.AppendLine("    mavenCentral()");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("java {");
        sb.AppendLine("    sourceCompatibility = JavaVersion.VERSION_21");
        sb.AppendLine("    targetCompatibility = JavaVersion.VERSION_21");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("tasks.withType<org.jetbrains.kotlin.gradle.tasks.KotlinCompile>().configureEach {");
        sb.AppendLine("    compilerOptions {");
        sb.AppendLine("        jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_21)");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("sourceSets {");
        sb.AppendLine("    main {");
        sb.AppendLine("        kotlin {");
        sb.AppendLine("            srcDir(\".\")");
        sb.AppendLine("            exclude(\"*.kts\")");
        foreach (var lib in spec.RequiredLibraries.Where(l => l.Kind == "kmp-gradle"))
        {
            var kotlinSrcPath = ResolveKotlinInteropSourceDir(lib.PackageOrPath, projectRoot, outputDir);
            sb.AppendLine($"            srcDir(\"{kotlinSrcPath}\") // {lib.Name}");
        }
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("application {");
        sb.AppendLine("    mainClass.set(\"com.talkdsl.generated.MainKt\")");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public string EmitSettingsGradleKts(ResolvedProjectSpec spec)
        => $"rootProject.name = \"{spec.Definition.Name}\"\n";

    public string EmitMainKt(IReadOnlyList<ClassNode> classes, ResolvedProjectSpec? spec = null)
    {
        var mvuApps = classes
            .Where(c => c.Platform is not (TargetPlatform.iOS or TargetPlatform.macOS or TargetPlatform.Windows) && IsMvuSubclass(classes, c))
            .Select(c => c.Name)
            .ToList();
        var projectName = spec?.Definition.Name ?? "TalkDSLApp";
        var entryClass = spec?.Definition.EntryClass ?? mvuApps.FirstOrDefault() ?? "CounterApp";
        var hasCheckout = classes.Any(c => c.Name == "CheckoutService");

        var sb = new StringBuilder();
        if (EmissionModeHelpers.ShouldEmitTraceComments(_mode))
            sb.AppendLine("// Auto-generated TalkDSL Kotlin Runnable Entry Point");
        sb.AppendLine("package com.talkdsl.generated");
        sb.AppendLine();
        sb.AppendLine("import java.awt.BorderLayout");
        sb.AppendLine("import java.awt.Color");
        sb.AppendLine("import java.awt.Component");
        sb.AppendLine("import java.awt.Cursor");
        sb.AppendLine("import java.awt.Dimension");
        sb.AppendLine("import java.awt.Font");
        sb.AppendLine("import java.awt.GraphicsEnvironment");
        sb.AppendLine("import java.awt.event.MouseAdapter");
        sb.AppendLine("import java.awt.event.MouseEvent");
        sb.AppendLine("import javax.swing.BorderFactory");
        sb.AppendLine("import javax.swing.Box");
        sb.AppendLine("import javax.swing.BoxLayout");
        sb.AppendLine("import javax.swing.JButton");
        sb.AppendLine("import javax.swing.JCheckBox");
        sb.AppendLine("import javax.swing.JComboBox");
        sb.AppendLine("import javax.swing.JComponent");
        sb.AppendLine("import javax.swing.JFrame");
        sb.AppendLine("import javax.swing.JLabel");
        sb.AppendLine("import javax.swing.JPanel");
        sb.AppendLine("import javax.swing.JScrollPane");
        sb.AppendLine("import javax.swing.JTextField");
        sb.AppendLine("import javax.swing.OverlayLayout");
        sb.AppendLine("import javax.swing.SwingConstants");
        sb.AppendLine("import javax.swing.SwingUtilities");
        sb.AppendLine("import javax.swing.event.DocumentEvent");
        sb.AppendLine("import javax.swing.event.DocumentListener");
        sb.AppendLine();
        sb.AppendLine($"private val ssAvailableApps = listOf({string.Join(", ", mvuApps.Select(a => $"\"{a}\""))})");
        sb.AppendLine();
        sb.AppendLine("private fun ssCreateMvuApp(name: String): TalkDSLMVUApp? = when (name) {");
        foreach (var app in mvuApps)
            sb.AppendLine($"    \"{app}\" -> {app}()");
        sb.AppendLine("    else -> null");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("private fun ssFindLastButton(node: TalkDSLWidget?): TalkDSLWidget? {");
        sb.AppendLine("    if (node == null) return null");
        sb.AppendLine("    var found: TalkDSLWidget? = if (node.kind == \"Button\") node else null");
        sb.AppendLine("    for (child in node.children) {");
        sb.AppendLine("        ssFindLastButton(child)?.let { found = it }");
        sb.AppendLine("    }");
        sb.AppendLine("    return found");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("private fun ssRunSmokeTest(appName: String) {");
        sb.AppendLine("    ssCreateMvuApp(appName)?.let { app ->");
        sb.AppendLine("        val store = TalkDSLMVUStore(app)");
        sb.AppendLine("        try {");
        sb.AppendLine("            val tree = store.render()");
        sb.AppendLine("            println(\"[Kotlin:$appName] init=${store.model} root=$tree\")");
        sb.AppendLine("            ssFindLastButton(tree)?.let { btn ->");
        sb.AppendLine("                ssCallBlock(btn.prop(\"onTap\"))");
        sb.AppendLine("                println(\"[Kotlin:$appName] after tap=${store.model}\")");
        sb.AppendLine("            }");
        sb.AppendLine("        } finally {");
        sb.AppendLine("            store.dispose()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        if (hasCheckout)
        {
            sb.AppendLine("    val checkout = CheckoutService()");
            sb.AppendLine("    val receipt = checkout.processOrderAmountTaxRateUserId(100, 0.08, \"kotlin-user\")");
            sb.AppendLine("    val androidReceipt = checkout.syncOrderAndroid(\"kotlin-android-user\")");
            sb.AppendLine("    println(\"[Kotlin:CheckoutService] total=${checkout.lastTotal} receipt=$receipt android=$androidReceipt\")");
        }
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("private fun toAwtColor(color: TalkDSLColor?): Color? {");
        sb.AppendLine("    if (color == null) return null");
        sb.AppendLine("    val a = ((color.argb ushr 24) and 0xFF).toInt()");
        sb.AppendLine("    val r = ((color.argb ushr 16) and 0xFF).toInt()");
        sb.AppendLine("    val g = ((color.argb ushr 8) and 0xFF).toInt()");
        sb.AppendLine("    val b = (color.argb and 0xFF).toInt()");
        sb.AppendLine("    return Color(r, g, b, a)");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("private fun buildSwingWidget(node: TalkDSLWidget): JComponent {");
        sb.AppendLine("    val comp: JComponent = when (node.kind) {");
        sb.AppendLine("        \"VerticalStack\", \"Card\" -> JPanel().apply {");
        sb.AppendLine("            layout = BoxLayout(this, BoxLayout.Y_AXIS)");
        sb.AppendLine("            isOpaque = false");
        sb.AppendLine("            val sp = node.doubleProp(\"spacing\", 8.0).toInt()");
        sb.AppendLine("            node.children.forEachIndexed { idx, child ->");
        sb.AppendLine("                if (idx > 0) add(Box.createVerticalStrut(sp))");
        sb.AppendLine("                val c = buildSwingWidget(child)");
        sb.AppendLine("                c.alignmentX = Component.LEFT_ALIGNMENT");
        sb.AppendLine("                add(c)");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        \"HorizontalStack\", \"ResponsiveStack\" -> JPanel().apply {");
        sb.AppendLine("            layout = BoxLayout(this, BoxLayout.X_AXIS)");
        sb.AppendLine("            isOpaque = false");
        sb.AppendLine("            val sp = node.doubleProp(\"spacing\", 8.0).toInt()");
        sb.AppendLine("            node.children.forEachIndexed { idx, child ->");
        sb.AppendLine("                if (idx > 0) add(Box.createHorizontalStrut(sp))");
        sb.AppendLine("                add(buildSwingWidget(child))");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        \"ScrollView\" -> {");
        sb.AppendLine("            val inner = JPanel().apply {");
        sb.AppendLine("                layout = BoxLayout(this, BoxLayout.Y_AXIS)");
        sb.AppendLine("                isOpaque = false");
        sb.AppendLine("                node.children.forEach { add(buildSwingWidget(it)) }");
        sb.AppendLine("            }");
        sb.AppendLine("            JScrollPane(inner)");
        sb.AppendLine("        }");
        sb.AppendLine("        \"Flyout\" -> ssBuildFlyout(node)");
        sb.AppendLine("        \"Label\" -> JLabel(node.stringProp(\"text\", \"\")).apply {");
        sb.AppendLine("            val size = node.doubleProp(\"fontSize\", 16.0).toFloat()");
        sb.AppendLine("            val style = (if (node.boolProp(\"bold\")) Font.BOLD else 0) or (if (node.boolProp(\"italic\")) Font.ITALIC else 0)");
        sb.AppendLine("            font = font.deriveFont(style, size)");
        sb.AppendLine("            // MAUI / iOS label primary when color is omitted.");
        sb.AppendLine("            foreground = toAwtColor(node.colorProp(\"foregroundColor\") ?: node.colorProp(\"color\")) ?: Color(0x1C, 0x1C, 0x1E)");
        sb.AppendLine("        }");
        sb.AppendLine("        \"Button\" -> JButton(node.stringProp(\"text\", \"Button\")).apply {");
        sb.AppendLine("            // Mac Catalyst / default MAUI Button: system-blue text on a clear fill.");
        sb.AppendLine("            val bg = toAwtColor(node.colorProp(\"backgroundColor\"))");
        sb.AppendLine("            val isTransparent = bg == null || bg.alpha < 8");
        sb.AppendLine("            val isWhiteFill = bg != null && !isTransparent && bg.red > 240 && bg.green > 240 && bg.blue > 240");
        sb.AppendLine("            background = bg ?: Color(0, 0, 0, 0)");
        sb.AppendLine("            foreground = toAwtColor(node.colorProp(\"foregroundColor\") ?: node.colorProp(\"color\")) ?: Color(0x00, 0x7A, 0xFF)");
        sb.AppendLine("            isOpaque = !isTransparent");
        sb.AppendLine("            isContentAreaFilled = !isTransparent");
        sb.AppendLine("            isBorderPainted = isWhiteFill");
        sb.AppendLine("            if (isWhiteFill) border = BorderFactory.createLineBorder(Color(0xC6, 0xC6, 0xC8))");
        sb.AppendLine("            horizontalAlignment = SwingConstants.LEFT");
        sb.AppendLine("            val onTap = node.prop(\"onTap\")");
        sb.AppendLine("            if (onTap != null) addActionListener { ssCallBlock(onTap) }");
        sb.AppendLine("        }");
        sb.AppendLine("        \"TextField\" -> JTextField(node.stringProp(\"text\", \"\"), 20).apply {");
        sb.AppendLine("            val initialText = node.stringProp(\"text\", \"\")");
        sb.AppendLine("            val placeholder = node.stringProp(\"placeholder\", \"\")");
        sb.AppendLine("            if (placeholder.isNotEmpty()) toolTipText = placeholder");
        sb.AppendLine("            val idleBorderColor = toAwtColor(node.colorProp(\"borderColor\") ?: node.colorProp(\"stroke\"))");
        sb.AppendLine("            val focusBorderColor = toAwtColor(node.colorProp(\"focusBorderColor\"))");
        sb.AppendLine("            val stockBorder = border");
        sb.AppendLine("            fun applyFieldBorder(focused: Boolean) {");
        sb.AppendLine("                val c = if (focused) (focusBorderColor ?: idleBorderColor) else idleBorderColor");
        sb.AppendLine("                border = when {");
        sb.AppendLine("                    c != null && focused && focusBorderColor != null -> BorderFactory.createLineBorder(c, 3)");
        sb.AppendLine("                    c != null -> BorderFactory.createLineBorder(c, 2)");
        sb.AppendLine("                    else -> stockBorder");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("            if (idleBorderColor != null || focusBorderColor != null) {");
        sb.AppendLine("                applyFieldBorder(false)");
        sb.AppendLine("                addFocusListener(object : java.awt.event.FocusAdapter() {");
        sb.AppendLine("                    override fun focusGained(e: java.awt.event.FocusEvent?) = applyFieldBorder(true)");
        sb.AppendLine("                    override fun focusLost(e: java.awt.event.FocusEvent?) = applyFieldBorder(false)");
        sb.AppendLine("                })");
        sb.AppendLine("            }");
        sb.AppendLine("            val onChange = node.prop(\"onChange\")");
        sb.AppendLine("            if (onChange != null) {");
        sb.AppendLine("                document.addDocumentListener(object : DocumentListener {");
        sb.AppendLine("                    private fun notifyChange() {");
        sb.AppendLine("                        val latest = text");
        sb.AppendLine("                        if (latest != initialText) SwingUtilities.invokeLater { ssCallBlock(onChange, latest) }");
        sb.AppendLine("                    }");
        sb.AppendLine("                    override fun insertUpdate(e: DocumentEvent?) = notifyChange()");
        sb.AppendLine("                    override fun removeUpdate(e: DocumentEvent?) = notifyChange()");
        sb.AppendLine("                    override fun changedUpdate(e: DocumentEvent?) = notifyChange()");
        sb.AppendLine("                })");
        sb.AppendLine("            }");
        sb.AppendLine("            val onSubmit = node.prop(\"onSubmit\")");
        sb.AppendLine("            if (onSubmit != null) addActionListener { ssCallBlock(onSubmit) }");
        sb.AppendLine("            if (node.boolProp(\"selectAllOnFocus\")) {");
        sb.AppendLine("                addFocusListener(object : java.awt.event.FocusAdapter() {");
        sb.AppendLine("                    override fun focusGained(e: java.awt.event.FocusEvent?) {");
        sb.AppendLine("                        SwingUtilities.invokeLater { selectAll() }");
        sb.AppendLine("                    }");
        sb.AppendLine("                })");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        \"Switch\" -> JCheckBox(node.stringProp(\"text\", \"\"), node.boolProp(\"isOn\")).apply {");
        sb.AppendLine("            isOpaque = false");
        sb.AppendLine("            foreground = toAwtColor(node.colorProp(\"foregroundColor\") ?: node.colorProp(\"color\")) ?: Color(0xE6, 0xE6, 0xF0)");
        sb.AppendLine("            val onChange = node.prop(\"onChange\")");
        sb.AppendLine("            if (onChange != null) addActionListener { ssCallBlock(onChange, isSelected) }");
        sb.AppendLine("        }");
        sb.AppendLine("        \"Spacer\" -> (Box.createRigidArea(Dimension(node.doubleProp(\"minLength\", 12.0).toInt(), node.doubleProp(\"minLength\", 12.0).toInt())) as JComponent)");
        sb.AppendLine("        \"ListView\" -> JPanel().apply {");
        sb.AppendLine("            // MAUI ListView rows with hairline separators and gray selection.");
        sb.AppendLine("            layout = BoxLayout(this, BoxLayout.Y_AXIS)");
        sb.AppendLine("            isOpaque = true");
        sb.AppendLine("            background = Color.WHITE");
        sb.AppendLine("            border = BorderFactory.createMatteBorder(1, 0, 1, 0, Color(0xC6, 0xC6, 0xC8))");
        sb.AppendLine("            val items = node.prop(\"items\") as? List<*> ?: emptyList<Any?>()");
        sb.AppendLine("            val onSelect = node.prop(\"onSelect\") ?: node.prop(\"onTap\")");
        sb.AppendLine("            val selected = ssAsString(node.prop(\"selectedItem\"))");
        sb.AppendLine("            val itemFg = toAwtColor(node.colorProp(\"foregroundColor\") ?: node.colorProp(\"color\")) ?: Color(0x1C, 0x1C, 0x1E)");
        sb.AppendLine("            items.forEachIndexed { idx, item ->");
        sb.AppendLine("                val label = ssAsString(item)");
        sb.AppendLine("                val isSelected = selected.isNotEmpty() && label == selected");
        sb.AppendLine("                val row = JPanel(BorderLayout()).apply {");
        sb.AppendLine("                    isOpaque = true");
        sb.AppendLine("                    background = if (isSelected) Color(0xD1, 0xD1, 0xD6) else Color.WHITE");
        sb.AppendLine("                    border = BorderFactory.createCompoundBorder(");
        sb.AppendLine("                        if (idx == items.lastIndex) BorderFactory.createEmptyBorder()");
        sb.AppendLine("                        else BorderFactory.createMatteBorder(0, 0, 1, 0, Color(0xC6, 0xC6, 0xC8)),");
        sb.AppendLine("                        BorderFactory.createEmptyBorder(12, 16, 12, 16))");
        sb.AppendLine("                    minimumSize = Dimension(0, 44)");
        sb.AppendLine("                    preferredSize = Dimension(Int.MAX_VALUE, 44)");
        sb.AppendLine("                    maximumSize = Dimension(Int.MAX_VALUE, 44)");
        sb.AppendLine("                    add(JLabel(label).apply {");
        sb.AppendLine("                        foreground = itemFg");
        sb.AppendLine("                        font = font.deriveFont(17f)");
        sb.AppendLine("                    }, BorderLayout.CENTER)");
        sb.AppendLine("                    if (onSelect != null) {");
        sb.AppendLine("                        cursor = Cursor.getPredefinedCursor(Cursor.HAND_CURSOR)");
        sb.AppendLine("                        addMouseListener(object : MouseAdapter() {");
        sb.AppendLine("                            override fun mousePressed(e: MouseEvent?) { ssCallBlock(onSelect, item) }");
        sb.AppendLine("                        })");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                add(row)");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        else -> JLabel(\"[${node.kind}]\").apply { foreground = Color.LIGHT_GRAY }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    val pad = node.doubleProp(\"padding\", 0.0).toInt()");
        sb.AppendLine("    val bg = toAwtColor(node.colorProp(\"backgroundColor\"))");
        sb.AppendLine("    if (pad > 0 || bg != null) {");
        sb.AppendLine("        return JPanel(BorderLayout()).apply {");
        sb.AppendLine("            isOpaque = bg != null");
        sb.AppendLine("            if (bg != null) background = bg");
        sb.AppendLine("            if (pad > 0) border = BorderFactory.createEmptyBorder(pad, pad, pad, pad)");
        sb.AppendLine("            add(comp, BorderLayout.CENTER)");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("    return comp");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("private fun ssFlyoutChild(node: TalkDSLWidget, index: Int): TalkDSLWidget? =");
        sb.AppendLine("    node.children.getOrNull(index)?.takeIf { it.kind.isNotEmpty() }");
        sb.AppendLine();
        sb.AppendLine("private fun ssBuildFlyout(node: TalkDSLWidget): JComponent {");
        sb.AppendLine("    val isOpen = node.boolProp(\"isOpen\")");
        sb.AppendLine("    val paneWidth = node.doubleProp(\"paneWidth\", 250.0).toInt().coerceAtLeast(0)");
        sb.AppendLine("    val pane = ssFlyoutChild(node, 0)");
        sb.AppendLine("    val detail = ssFlyoutChild(node, 1)");
        sb.AppendLine("    val onDismiss = node.prop(\"onDismiss\")");
        sb.AppendLine("    val root = JPanel(BorderLayout())");
        sb.AppendLine("    root.isOpaque = false");
        sb.AppendLine("    val content = JPanel(BorderLayout()).apply { isOpaque = false }");
        sb.AppendLine("    if (detail != null) content.add(buildSwingWidget(detail), BorderLayout.CENTER)");
        sb.AppendLine("    // Overlay light-dismiss: a scrim above detail (not a mouse listener on detail itself),");
        sb.AppendLine("    // so buttons/fields keep working when the pane is closed and only scrim clicks dismiss.");
        sb.AppendLine("    val center: JComponent = if (isOpen && onDismiss != null) {");
        sb.AppendLine("        val stack = JPanel().apply {");
        sb.AppendLine("            layout = OverlayLayout(this)");
        sb.AppendLine("            isOpaque = false");
        sb.AppendLine("        }");
        sb.AppendLine("        // Fill the overlay stack so an empty scrim still covers the detail region.");
        sb.AppendLine("        fun fillOverlay(child: JComponent) {");
        sb.AppendLine("            child.alignmentX = 0f");
        sb.AppendLine("            child.alignmentY = 0f");
        sb.AppendLine("            child.maximumSize = Dimension(Int.MAX_VALUE, Int.MAX_VALUE)");
        sb.AppendLine("        }");
        sb.AppendLine("        fillOverlay(content)");
        sb.AppendLine("        stack.add(content)");
        sb.AppendLine("        val scrim = JPanel().apply {");
        sb.AppendLine("            isOpaque = true");
        sb.AppendLine("            background = Color(0, 0, 0, 96)");
        sb.AppendLine("            addMouseListener(object : MouseAdapter() {");
        sb.AppendLine("                override fun mousePressed(e: MouseEvent?) { ssCallBlock(onDismiss) }");
        sb.AppendLine("            })");
        sb.AppendLine("        }");
        sb.AppendLine("        fillOverlay(scrim)");
        sb.AppendLine("        stack.add(scrim)");
        sb.AppendLine("        stack");
        sb.AppendLine("    } else content");
        sb.AppendLine("    root.add(center, BorderLayout.CENTER)");
        sb.AppendLine("    if (isOpen && pane != null) {");
        sb.AppendLine("        val drawer = JPanel(BorderLayout())");
        sb.AppendLine("        drawer.preferredSize = Dimension(paneWidth, 0)");
        sb.AppendLine("        // MAUI FlyoutPage chrome (light grouped background).");
        sb.AppendLine("        drawer.background = Color(0xF2, 0xF2, 0xF7)");
        sb.AppendLine("        drawer.add(buildSwingWidget(pane), BorderLayout.CENTER)");
        sb.AppendLine("        root.add(drawer, BorderLayout.WEST)");
        sb.AppendLine("    }");
        sb.AppendLine("    return root");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/**");
        sb.AppendLine(" * Jetpack Compose mapping for Flyout. Children[0] is the drawer sheet and");
        sb.AppendLine(" * Children[1] is the detail content. isOpen drives the drawer state and");
        sb.AppendLine(" * paneWidth sizes ModalDrawerSheet. Dismissing the drawer runs onDismiss.");
        sb.AppendLine(" */");
        sb.AppendLine("@Suppress(\"unused\")");
        sb.AppendLine("private const val TalkDSLFlyoutCompose = \"\"\"");
        sb.AppendLine("@Composable");
        sb.AppendLine("fun TalkDSLFlyout(");
        sb.AppendLine("    node: TalkDSLWidget,");
        sb.AppendLine("    renderChild: @Composable (TalkDSLWidget) -> Unit");
        sb.AppendLine(") {");
        sb.AppendLine("    val isOpen = node.boolProp(\"isOpen\")");
        sb.AppendLine("    val paneWidth = node.doubleProp(\"paneWidth\", 250.0).dp");
        sb.AppendLine("    val pane = node.children.getOrNull(0)");
        sb.AppendLine("    val detail = node.children.getOrNull(1)");
        sb.AppendLine("    val onDismiss = node.prop(\"onDismiss\")");
        sb.AppendLine("    val drawerState = rememberDrawerState(");
        sb.AppendLine("        initialValue = if (isOpen) DrawerValue.Open else DrawerValue.Closed");
        sb.AppendLine("    )");
        sb.AppendLine("    var wasOpen by remember { mutableStateOf(false) }");
        sb.AppendLine("    LaunchedEffect(isOpen) {");
        sb.AppendLine("        if (isOpen && drawerState.currentValue != DrawerValue.Open) drawerState.open()");
        sb.AppendLine("        else if (!isOpen && drawerState.currentValue != DrawerValue.Closed) drawerState.close()");
        sb.AppendLine("    }");
        sb.AppendLine("    LaunchedEffect(drawerState.currentValue, isOpen) {");
        sb.AppendLine("        if (isOpen && drawerState.currentValue == DrawerValue.Open) {");
        sb.AppendLine("            wasOpen = true");
        sb.AppendLine("        } else if (wasOpen && isOpen && drawerState.currentValue == DrawerValue.Closed) {");
        sb.AppendLine("            wasOpen = false");
        sb.AppendLine("            if (onDismiss != null) ssCallBlock(onDismiss)");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("    ModalNavigationDrawer(");
        sb.AppendLine("        drawerState = drawerState,");
        sb.AppendLine("        drawerContent = {");
        sb.AppendLine("            ModalDrawerSheet(modifier = Modifier.width(paneWidth)) {");
        sb.AppendLine("                if (pane != null && pane.kind.isNotEmpty()) renderChild(pane)");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("    ) {");
        sb.AppendLine("        if (detail != null && detail.kind.isNotEmpty()) renderChild(detail)");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine("\"\"\"");
        sb.AppendLine();
        sb.AppendLine("fun main(args: Array<String>) {");
        sb.AppendLine($"    val selectedApp = args.firstOrNull {{ !it.startsWith(\"--\") }} ?: \"{entryClass}\"");
        sb.AppendLine("    val smokeTest = args.contains(\"--smoke-test\") || args.contains(\"--headless\")");
        sb.AppendLine("    val inspectorHost = args.firstOrNull { it.startsWith(\"--inspector-host=\") }?.substringAfter(\"=\")");
        if (EmissionModeHelpers.ShouldEmitInspectorHooks(_mode))
        {
            sb.AppendLine("    if (!smokeTest) {");
            sb.AppendLine("        // Emulator loopback to host is 10.0.2.2; override with --inspector-host= for device/LAN.");
            sb.AppendLine("        TalkDSLDevInspector.connect(hostIp = inspectorHost ?: \"10.0.2.2\")");
            sb.AppendLine("    }");
        }
        sb.AppendLine("    if (smokeTest || GraphicsEnvironment.isHeadless() || ssCreateMvuApp(selectedApp) == null) {");
        sb.AppendLine("        ssRunSmokeTest(selectedApp)");
        sb.AppendLine("        return");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    SwingUtilities.invokeLater {");
        sb.AppendLine($"        val frame = JFrame(\"{projectName} — Native Kotlin ($selectedApp)\")");
        sb.AppendLine("        frame.defaultCloseOperation = JFrame.EXIT_ON_CLOSE");
        sb.AppendLine("        frame.size = Dimension(720, 520)");
        sb.AppendLine("        // Light content canvas so migrated MAUI pages match ContentPage chrome.");
        sb.AppendLine("        val root = JPanel(BorderLayout()).apply { background = Color.WHITE }");
        sb.AppendLine("        val host = JPanel(BorderLayout()).apply {");
        sb.AppendLine("            background = Color.WHITE");
        sb.AppendLine("            border = BorderFactory.createEmptyBorder(0, 0, 0, 0)");
        sb.AppendLine("        }");
        sb.AppendLine("        val stateBar = JLabel(\"State: ...\").apply {");
        sb.AppendLine("            foreground = Color(0x3A, 0x3A, 0x3C)");
        sb.AppendLine("            border = BorderFactory.createEmptyBorder(8, 14, 8, 14)");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var currentStore: TalkDSLMVUStore? = null");
        sb.AppendLine("        fun mount(appName: String) {");
        sb.AppendLine("            currentStore?.dispose()");
        sb.AppendLine("            val app = ssCreateMvuApp(appName) ?: return");
        sb.AppendLine("            val store = TalkDSLMVUStore(app)");
        sb.AppendLine("            currentStore = store");
        sb.AppendLine($"            frame.title = \"{projectName} — Native Kotlin ($appName)\"");
        sb.AppendLine("            fun repaintTree(model: Any?, tree: TalkDSLWidget?) {");
        sb.AppendLine("                host.removeAll()");
        sb.AppendLine("                if (tree != null) host.add(buildSwingWidget(tree), BorderLayout.NORTH)");
        sb.AppendLine("                stateBar.text = \"State: $model\"");
        sb.AppendLine("                host.revalidate()");
        sb.AppendLine("                host.repaint()");
        sb.AppendLine("            }");
        sb.AppendLine("            store.subscribe { m, t -> SwingUtilities.invokeLater { repaintTree(m, t) } }");
        sb.AppendLine("            repaintTree(store.model, store.render())");
        sb.AppendLine("        }");
        sb.AppendLine("        frame.addWindowListener(object : java.awt.event.WindowAdapter() {");
        sb.AppendLine("            override fun windowClosing(e: java.awt.event.WindowEvent?) { currentStore?.dispose() }");
        sb.AppendLine("        })");
        sb.AppendLine();
        sb.AppendLine("        val picker = JComboBox(ssAvailableApps.toTypedArray()).apply {");
        sb.AppendLine("            selectedItem = selectedApp");
        sb.AppendLine("            addActionListener { (selectedItem as? String)?.let(::mount) }");
        sb.AppendLine("        }");
        sb.AppendLine("        val header = JPanel(BorderLayout()).apply {");
        sb.AppendLine("            background = Color(0xF2, 0xF2, 0xF7)");
        sb.AppendLine("            border = BorderFactory.createCompoundBorder(");
        sb.AppendLine("                BorderFactory.createMatteBorder(0, 0, 1, 0, Color(0xC6, 0xC6, 0xC8)),");
        sb.AppendLine("                BorderFactory.createEmptyBorder(10, 14, 10, 14))");
        sb.AppendLine($"            add(JLabel(\"{projectName} — Native Kotlin\").apply {{ foreground = Color(0x1C, 0x1C, 0x1E) }}, BorderLayout.WEST)");
        sb.AppendLine("            add(picker, BorderLayout.EAST)");
        sb.AppendLine("        }");
        sb.AppendLine("        val footer = JPanel(BorderLayout()).apply {");
        sb.AppendLine("            background = Color(0xF2, 0xF2, 0xF7)");
        sb.AppendLine("            border = BorderFactory.createMatteBorder(1, 0, 0, 0, Color(0xC6, 0xC6, 0xC8))");
        sb.AppendLine("            add(stateBar, BorderLayout.WEST)");
        sb.AppendLine("        }");
        sb.AppendLine("        root.add(header, BorderLayout.NORTH)");
        sb.AppendLine("        root.add(host, BorderLayout.CENTER)");
        sb.AppendLine("        root.add(footer, BorderLayout.SOUTH)");
        sb.AppendLine("        frame.contentPane = root");
        sb.AppendLine("        mount(selectedApp)");
        sb.AppendLine("        frame.setLocationRelativeTo(null)");
        sb.AppendLine("        frame.isVisible = true");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string ResolveKotlinInteropSourceDir(string rawPath, string? projectRoot, string? outputDir)
    {
        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(outputDir))
            return rawPath.TrimEnd('/') + "/src/commonMain/kotlin";
        var fullLib = Path.GetFullPath(Path.Combine(projectRoot, rawPath, "src", "commonMain", "kotlin"));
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

            if (current is "SmalltalkObject" or "SmalltalkMVUApp" && !method.IsClassSide &&
                method.Selector == "yourself")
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
                m.Platform is TargetPlatform.Shared or TargetPlatform.Android))
                return true;

            current = classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return false;
    }

    private static string ToCamelCase(string selector)
    {
        var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return selector;
        return parts[0] + string.Concat(parts.Skip(1).Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    }

    private static string EscapeKotlinIdent(string name)
        => KotlinKeywords.Contains(name) ? $"`{name}`" : name;

    private static void EmitKotlinRuntime(
        StringBuilder sb,
        bool includeFallbackOfflineSyncEngine,
        bool standaloneCompose = false)
    {
        sb.AppendLine("""
// =========================================================================
// TalkDSL Kotlin Runtime
// =========================================================================

data class TalkDSLSymbol(val name: String) {
    override fun toString(): String = "#$name"
}

/** A Smalltalk class used as a value, so `page new` can construct it. */
class TalkDSLClassRef(val name: String, val create: () -> Any?)

interface TalkDSLMvuMsg {
    val msgTag: String
}

open class TalkDSLObject {
    open fun yourself(): Any? = this
}
""");
        if (standaloneCompose)
        {
            sb.AppendLine("""
open class TalkDSLMVUApp : TalkDSLObject() {
    open fun init(): Any? = ssDict(emptyList())
    open fun updateModel(msg: Any?, model: Any?): Any? = model
    open fun viewDispatch(model: Any?, dispatch: Any?): Any? = TalkDSLWidget("VerticalStack")
    open fun subscriptions(model: Any?): Any? = TalkDSLSub.None
    open fun usesComposeView(): Boolean = false
    @Composable
    open fun ComposeView(model: Any?, dispatch: Any?) {
    }
}
""");
        }
        else
        {
            sb.AppendLine("""
open class TalkDSLMVUApp : TalkDSLObject() {
    open fun init(): Any? = ssDict(emptyList())
    open fun updateModel(msg: Any?, model: Any?): Any? = model
    open fun viewDispatch(model: Any?, dispatch: Any?): Any? = TalkDSLWidget("VerticalStack")
    open fun subscriptions(model: Any?): Any? = TalkDSLSub.None
    open fun usesComposeView(): Boolean = false
    open fun ComposeView(model: Any?, dispatch: Any?) {
    }
}
""");
        }

        sb.AppendLine("""
class TalkDSLWidget(val kind: String) {
    val props: MutableMap<String, Any?> = linkedMapOf()
    val children: MutableList<TalkDSLWidget> = mutableListOf()

    fun prop(key: String): Any? = ssResolveIdiomValue(props[key])
    fun stringProp(key: String, default: String = ""): String =
        prop(key)?.let { ssAsString(it) } ?: default
    fun doubleProp(key: String, default: Double = 0.0): Double =
        prop(key)?.let { ssDouble(it) } ?: default
    fun boolProp(key: String): Boolean = ssBool(prop(key))
    fun colorProp(key: String): TalkDSLColor? = ssColor(prop(key))

    override fun toString(): String = "a $kind(children: ${children.size})"
}

data class TalkDSLColor(val argb: Long)

/**
 * Live Avalonia resolves `{AppThemeBinding Light=…, Dark=…}` via userAppTheme.
 * Compose/Android set [isDark] from the root `userAppTheme:` prop so ssColor matches Live.
 */
object TalkDSLTheme {
    @Volatile
    var isDark: Boolean = false
}

/** MAUI DeviceIdiom.Phone is smallest width under 600dp. Android sets this before the tree is built. */
object TalkDSLIdiom {
    @Volatile
    var isPhone: Boolean = false
}

/** HOST_PARITY: ScreenMetrics — Android TalkDSLRoot writes configuration size before view. */
object TalkDSLScreen {
    @Volatile var width: Int = 1024
    @Volatile var height: Int = 768
    @Volatile var orientation: String = "landscape"
    @Volatile var sizeClass: String = "expanded"
    @Volatile var platform: String = "Android"
}

fun ssResolveIdiomValue(value: Any?): Any? {
    if (value !is String || !value.contains("OnIdiom", ignoreCase = true)) return value
    val body = Regex("(?i)\\{\\s*OnIdiom\\s*(.*)\\}").find(value.trim().trim('\'', '"'))?.groupValues?.get(1)
        ?: return value
    val args = linkedMapOf<String, String>()
    val named = Regex("(?i)(Phone|Tablet|Desktop|Default|TV|Watch)\\s*=\\s*('[^']*'|\"[^\"]*\"|\\{[^{}]*\\}|[^,\\s]+)")
    for (match in named.findAll(body)) {
        var picked = match.groupValues[2].trim()
        if (picked.length >= 2 && ((picked.startsWith("'") && picked.endsWith("'")) || (picked.startsWith("\"") && picked.endsWith("\""))))
            picked = picked.substring(1, picked.length - 1)
        args[match.groupValues[1].lowercase()] = picked
    }
    val chosen = (if (TalkDSLIdiom.isPhone)
        args["phone"] ?: args["default"] ?: args["desktop"]
    else
        args["desktop"] ?: args["default"] ?: args["tablet"] ?: args["phone"])
        ?: return value
    return when {
        chosen.equals("true", ignoreCase = true) -> true
        chosen.equals("false", ignoreCase = true) -> false
        !chosen.contains(',') && !chosen.contains('*') && !chosen.contains(' ') ->
            chosen.toDoubleOrNull() ?: chosen
        else -> chosen
    }
}

/** Pick Light/Dark/Default from MAUI AppThemeBinding markup (parity with AppThemeBindingResolver). */
fun ssResolveAppThemeBinding(raw: String, isDark: Boolean = TalkDSLTheme.isDark): String {
    val trimmed = raw.trim().trim('\'', '"')
    // Use escaped Regex strings (not Kotlin raw strings) — this block is inside a C# raw string.
    val marker = Regex("(?i)\\{\\s*(?:mct:)?AppThemeBinding\\s*(.*)\\}\\s*")
    val m = marker.matchEntire(trimmed) ?: return trimmed
    val body = m.groupValues.getOrNull(1) ?: return trimmed
    val argRe = Regex("(?i)(Light|Dark|Default)\\s*=\\s*(\\{[^{}]*\\}|[^\\{\\},]+)")
    var light: String? = null
    var dark: String? = null
    var def: String? = null
    for (arg in argRe.findAll(body)) {
        val name = arg.groupValues[1]
        val value = arg.groupValues[2].trim()
        when (name.lowercase()) {
            "light" -> light = value
            "dark" -> dark = value
            "default" -> def = value
        }
    }
    val picked = if (isDark) (dark ?: def ?: light) else (light ?: def ?: dark)
    return picked?.trim()?.takeIf { it.isNotEmpty() } ?: trimmed
}

fun ssColor(value: Any?): TalkDSLColor? {
    if (value == null) return null
    var raw = ((value as? TalkDSLSymbol)?.name ?: ssAsString(value)).trim()
    if (raw.contains("AppThemeBinding", ignoreCase = true))
        raw = ssResolveAppThemeBinding(raw)
    return when (raw.lowercase()) {
        "blue" -> TalkDSLColor(0xFF007AFF)
        "red" -> TalkDSLColor(0xFFFF3B30)
        "green" -> TalkDSLColor(0xFF34C759)
        "yellow" -> TalkDSLColor(0xFFFFCC00)
        "orange" -> TalkDSLColor(0xFFFF9500)
        "purple" -> TalkDSLColor(0xFFAF52DE)
        "pink" -> TalkDSLColor(0xFFFF2D55)
        "gray", "grey" -> TalkDSLColor(0xFF8E8E93)
        "white" -> TalkDSLColor(0xFFFFFFFF)
        "black" -> TalkDSLColor(0xFF000000)
        "clear", "transparent" -> TalkDSLColor(0x00000000)
        "cyan" -> TalkDSLColor(0xFF32ADE6)
        "teal" -> TalkDSLColor(0xFF30B0C7)
        "indigo" -> TalkDSLColor(0xFF5856D6)
        "mint" -> TalkDSLColor(0xFF00C7BE)
        "brown" -> TalkDSLColor(0xFFA2845E)
        else -> {
            val hex = if (raw.startsWith("#")) raw.drop(1) else raw
            when (hex.length) {
                6 -> hex.toLongOrNull(16)?.let { TalkDSLColor(0xFF000000L or it) }
                8 -> hex.toLongOrNull(16)?.let { TalkDSLColor(it) }
                else -> null
            }
        }
    }
}

class TalkDSLTaskException(val errorValue: Any?) : RuntimeException(ssAsString(errorValue))

object TalkDSLAsyncPools {
    val scheduler: ScheduledExecutorService = Executors.newScheduledThreadPool(2) { r ->
        Thread(r, "talkdsl-scheduler").apply { isDaemon = true }
    }
    val workers = Executors.newCachedThreadPool { r ->
        Thread(r, "talkdsl-worker").apply { isDaemon = true }
    }
    val httpClient: HttpClient = HttpClient.newBuilder()
        .connectTimeout(Duration.ofSeconds(15))
        .followRedirects(HttpClient.Redirect.NORMAL)
        .build()
}

class TalkDSLTask(val future: CompletableFuture<Any?>) {
    fun then(block: Any?): TalkDSLTask {
        val next = future.thenComposeAsync({ value ->
            val res = ssCallBlock(block, value)
            if (res is TalkDSLTask) res.future
            else CompletableFuture.completedFuture(res)
        }, TalkDSLAsyncPools.workers)
        return TalkDSLTask(next)
    }

    fun catchError(errorBlock: Any?): TalkDSLTask {
        val result = CompletableFuture<Any?>()
        future.whenCompleteAsync({ value, ex ->
            if (ex == null) {
                result.complete(value)
            } else {
                val root = unwrapThrowable(ex)
                if (root is CancellationException) {
                    result.cancel(true)
                } else {
                    try {
                        val recovered = ssCallBlock(errorBlock, extractErrorValue(root))
                        if (recovered is TalkDSLTask) {
                            recovered.future.whenComplete { v2, e2 ->
                                if (e2 == null) result.complete(v2) else result.completeExceptionally(e2)
                            }
                        } else {
                            result.complete(recovered)
                        }
                    } catch (t: Throwable) {
                        result.completeExceptionally(t)
                    }
                }
            }
        }, TalkDSLAsyncPools.workers)
        return TalkDSLTask(result)
    }

    fun finallyDo(cleanupBlock: Any?): TalkDSLTask {
        val result = CompletableFuture<Any?>()
        future.whenCompleteAsync({ value, ex ->
            try {
                ssCallBlock(cleanupBlock)
            } catch (cleanupEx: Throwable) {
                result.completeExceptionally(cleanupEx)
                return@whenCompleteAsync
            }
            if (ex == null) result.complete(value)
            else result.completeExceptionally(ex)
        }, TalkDSLAsyncPools.workers)
        return TalkDSLTask(result)
    }

    fun cancel() {
        future.cancel(true)
    }

    fun awaitValue(): Any? {
        return try {
            future.join()
        } catch (ex: CompletionException) {
            val root = unwrapThrowable(ex)
            throw RuntimeException(ssAsString(extractErrorValue(root)), root)
        }
    }

    override fun toString(): String = when {
        future.isCancelled -> "a Task(cancelled)"
        future.isCompletedExceptionally -> "a Task(rejected)"
        future.isDone -> "a Task(resolved)"
        else -> "a Task(pending)"
    }

    companion object {
        fun resolved(value: Any?): TalkDSLTask = TalkDSLTask(CompletableFuture.completedFuture(value))

        fun rejected(error: Any?): TalkDSLTask {
            val f = CompletableFuture<Any?>()
            f.completeExceptionally(TalkDSLTaskException(error))
            return TalkDSLTask(f)
        }

        fun delay(ms: Any?): TalkDSLTask {
            val delayMs = maxOf(0L, ssInt(ms).toLong())
            val f = CompletableFuture<Any?>()
            val scheduled = TalkDSLAsyncPools.scheduler.schedule({ f.complete(null) }, delayMs, TimeUnit.MILLISECONDS)
            f.whenComplete { _, _ -> if (f.isCancelled) scheduled.cancel(false) }
            return TalkDSLTask(f)
        }

        fun run(block: Any?): TalkDSLTask {
            val f = CompletableFuture.supplyAsync({ ssCallBlock(block) }, TalkDSLAsyncPools.workers)
            return TalkDSLTask(f)
        }

        fun all(items: Any?): TalkDSLTask {
            val list = ssCoerceList(items)
            val futures = list.map { it ->
                if (it is TalkDSLTask) it.future else CompletableFuture.completedFuture(it)
            }
            val combined = CompletableFuture.allOf(*futures.toTypedArray()).thenApply {
                futures.map { it.join() }
            }
            return TalkDSLTask(combined.thenApply { it as Any? })
        }

        fun unwrapThrowable(ex: Throwable): Throwable {
            var cur = ex
            while (cur is CompletionException && cur.cause != null) cur = cur.cause!!
            return cur
        }

        fun extractErrorValue(ex: Throwable): Any? {
            val root = unwrapThrowable(ex)
            return if (root is TalkDSLTaskException) (root.errorValue ?: root.message) else (root.message ?: root.toString())
        }
    }
}

object TalkDSLLauncher {
    fun openUrl(urlObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        if (!Regex("^[A-Za-z][A-Za-z0-9+.-]*:.+").matches(url)) return TalkDSLTask.rejected("Invalid URL: $url")
        return try {
            val os = System.getProperty("os.name").orEmpty().lowercase()
            val cmd = when {
                os.contains("mac") -> listOf("open", url)
                os.contains("win") -> listOf("rundll32", "url.dll,FileProtocolHandler", url)
                else -> listOf("xdg-open", url)
            }
            ProcessBuilder(cmd).start()
            TalkDSLTask.resolved(true)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }
}

object TalkDSLHttp {
    fun get(urlObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        return try {
            val req = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(15))
                .GET()
                .build()
            val fut = TalkDSLAsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofString())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw TalkDSLTaskException("HTTP ${resp.statusCode()} ($url)")
                    }
                    resp.body()
                }
            TalkDSLTask(fut)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }

    fun getBytes(urlObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        return try {
            val req = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(15))
                .GET()
                .build()
            val fut = TalkDSLAsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofByteArray())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw TalkDSLTaskException("HTTP ${resp.statusCode()} ($url)")
                    }
                    java.util.Base64.getEncoder().encodeToString(resp.body())
                }
            TalkDSLTask(fut)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }

    fun post(urlObj: Any?, headersObj: Any?, bodyObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        val body = ssAsString(bodyObj)
        return try {
            val builder = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(90))
                .header("Content-Type", "application/json")
            if (headersObj is Map<*, *>) {
                for ((k, v) in headersObj) {
                    val name = ssAsString(k)
                    if (name.equals("Content-Type", ignoreCase = true)) continue
                    builder.header(name, ssAsString(v))
                }
            }
            val req = builder.POST(HttpRequest.BodyPublishers.ofString(body)).build()
            val fut = TalkDSLAsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofString())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw TalkDSLTaskException("HTTP ${resp.statusCode()} ${resp.body()}")
                    }
                    resp.body()
                }
            TalkDSLTask(fut)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }
}

sealed class TalkDSLCmd {
    object None : TalkDSLCmd() { override fun toString() = "Cmd none" }
    data class OfMsg(val msg: Any?) : TalkDSLCmd()
    data class Delay(val ms: Long, val key: String?, val msg: Any?) : TalkDSLCmd()
    data class Batch(val cmds: List<TalkDSLCmd>) : TalkDSLCmd()
    data class Cancel(val key: String) : TalkDSLCmd()
    data class Animate(val key: String) : TalkDSLCmd()
    data class Swipe(val key: String, val position: Int) : TalkDSLCmd()
    data class RunTask(val task: TalkDSLTask, val key: String?, val onSuccess: Any?, val onError: Any?) : TalkDSLCmd()
    data class RunBlock(val work: Any?, val key: String?, val onSuccess: Any?, val onError: Any?) : TalkDSLCmd()

    companion object {
        fun ofMsg(msg: Any?): TalkDSLCmd = OfMsg(msg)
        fun delay(ms: Any?, msg: Any?, key: Any? = null): TalkDSLCmd =
            Delay(maxOf(0L, ssInt(ms).toLong()), key?.let { ssKeyString(it) }, msg)
        fun run(work: Any?, onSuccess: Any?, onError: Any?, key: Any? = null): TalkDSLCmd =
            RunBlock(work, key?.let { ssKeyString(it) }, onSuccess, onError)
        fun batch(items: Any?): TalkDSLCmd {
            val cmds = ssCoerceList(items).filterIsInstance<TalkDSLCmd>().filter { it !== None }
            return if (cmds.isEmpty()) None else Batch(cmds)
        }
        fun cancel(key: Any?): TalkDSLCmd = Cancel(ssKeyString(key))
        fun animate(key: Any?): TalkDSLCmd = Animate(ssKeyString(key))
        fun swipe(key: Any?, position: Any?): TalkDSLCmd = Swipe(ssKeyString(key), ssInt(position))
    }
}

/**
 * Host chrome for `Cmd animate:` — Compose/Live set [handler] to play `animationKey:` targets.
 * Placed after TalkDSLCmd so Android HTTP rewrite (TalkDSLHttp → sealed class TalkDSLCmd) keeps it.
 * Default is a no-op so JVM Swing targets stay quiet.
 */
object TalkDSLAnimateHook {
    @Volatile
    var handler: ((String) -> Unit)? = null

    fun request(key: String) {
        if (key.isBlank()) return
        handler?.invoke(key)
    }
}

/** Host chrome for `Cmd swipe:to:` — scrub keyed carousel like a finger swipe. */
object TalkDSLSwipeHook {
    @Volatile
    var handler: ((String, Int) -> Unit)? = null

    fun request(key: String, position: Int) {
        if (key.isBlank()) return
        handler?.invoke(key, position)
    }
}

sealed class TalkDSLSub {
    object None : TalkDSLSub() { override fun toString() = "Sub none" }
    data class Batch(val subs: List<TalkDSLSub>) : TalkDSLSub()
    data class Every(val key: String, val ms: Long, val msg: Any?) : TalkDSLSub()

    fun flattenByKey(): Map<String, Every> {
        val acc = linkedMapOf<String, Every>()
        fun collect(s: TalkDSLSub) {
            when (s) {
                is None -> return
                is Every -> acc[s.key] = s
                is Batch -> s.subs.forEach { collect(it) }
            }
        }
        collect(this)
        return acc
    }

    companion object {
        fun every(key: Any?, ms: Any?, msg: Any?): TalkDSLSub {
            val rawKey = ssKeyString(key)
            val k = if (rawKey.isBlank()) "__sub_every" else rawKey
            return Every(k, maxOf(10L, ssInt(ms).toLong()), msg)
        }
        fun batch(items: Any?): TalkDSLSub {
            val subs = ssCoerceList(items).filterIsInstance<TalkDSLSub>().filter { it !== None }
            return if (subs.isEmpty()) None else Batch(subs)
        }
    }
}

data class TalkDSLTransition(val model: Any?, val cmd: TalkDSLCmd) {
    companion object {
        fun unwrap(value: Any?): Pair<Any?, TalkDSLCmd> =
            if (value is TalkDSLTransition) Pair(value.model, value.cmd) else Pair(value, TalkDSLCmd.None)
    }
}

fun ssWithCmd(model: Any?, cmd: Any?): TalkDSLTransition =
    TalkDSLTransition(model, cmd as? TalkDSLCmd ?: TalkDSLCmd.None)

fun ssTaskThen(task: Any?, fn: Any?): TalkDSLTask =
    ((task as? TalkDSLTask) ?: TalkDSLTask.resolved(task)).then(fn)

fun ssTaskCatch(task: Any?, fn: Any?): TalkDSLTask =
    ((task as? TalkDSLTask) ?: TalkDSLTask.resolved(task)).catchError(fn)

fun ssTaskFinally(task: Any?, fn: Any?): TalkDSLTask =
    ((task as? TalkDSLTask) ?: TalkDSLTask.resolved(task)).finallyDo(fn)

fun ssTaskCancel(task: Any?): Any? {
    if (task is TalkDSLTask) task.cancel()
    return task
}

fun ssTaskAwait(task: Any?): Any? =
    if (task is TalkDSLTask) task.awaitValue() else task

fun ssTaskToCmd(task: Any?, key: Any?, onSuccess: Any?, onError: Any?): TalkDSLCmd {
    val t = (task as? TalkDSLTask) ?: TalkDSLTask.resolved(task)
    val keyStr = key?.let { ssKeyString(it) }
    return TalkDSLCmd.RunTask(t, keyStr, onSuccess, onError)
}

class TalkDSLMVUStore(private val app: TalkDSLMVUApp) {
    private data class ActiveSubEntry(val ms: Long, val msgSig: String, val cancel: () -> Unit)

    private val lock = Any()
    private val disposed = AtomicBoolean(false)
    private val activeCmds = ConcurrentHashMap<String, () -> Unit>()
    private val activeSubs = ConcurrentHashMap<String, ActiveSubEntry>()
    private val listeners = mutableListOf<(Any?, TalkDSLWidget?) -> Unit>()

    var model: Any? = null
        private set

    init {
        val (initModel, initCmd) = TalkDSLTransition.unwrap(app.init())
        model = initModel
        reconcileSubscriptions(app.subscriptions(initModel))
        execute(initCmd)
    }

    fun subscribe(listener: (Any?, TalkDSLWidget?) -> Unit): () -> Unit {
        synchronized(lock) { listeners.add(listener) }
        return { synchronized(lock) { listeners.remove(listener) } }
    }

    fun dispatch(msg: Any?) {
        if (disposed.get()) return
        val nextCmd: TalkDSLCmd
        val nextSub: Any?
        val snapshotModel: Any?
        val snapshotListeners: List<(Any?, TalkDSLWidget?) -> Unit>
        val tree: TalkDSLWidget?
        synchronized(lock) {
            if (disposed.get()) return
            val (m, c) = TalkDSLTransition.unwrap(app.updateModel(msg, model))
            model = m
            nextCmd = c
            nextSub = app.subscriptions(model)
            snapshotModel = model
            tree = render()
            snapshotListeners = listeners.toList()
        }
        reconcileSubscriptions(nextSub)
        // Queue Cmd animate: before listeners flush the tree so AnimChrome can consume
        // the pending key on the same frame (NavigationPage slide).
        if (nextCmd is TalkDSLCmd.Animate) {
            execute(nextCmd)
            for (listener in snapshotListeners) {
                listener(snapshotModel, tree)
            }
        } else {
            for (listener in snapshotListeners) {
                listener(snapshotModel, tree)
            }
            execute(nextCmd)
        }
    }

    fun reconcileSubscriptions(rawSub: Any?) {
        if (disposed.get()) return
        val sub = rawSub as? TalkDSLSub ?: TalkDSLSub.None
        val desired = sub.flattenByKey()

        val existingKeys = activeSubs.keys.toList()
        for (key in existingKeys) {
            if (!desired.containsKey(key)) {
                activeSubs.remove(key)?.cancel?.invoke()
            }
        }

        for ((key, spec) in desired) {
            val sig = ssAsString(spec.msg)
            val current = activeSubs[key]
            if (current != null && current.ms == spec.ms && current.msgSig == sig) {
                continue
            }
            activeSubs.remove(key)?.cancel?.invoke()
            val cancelled = AtomicBoolean(false)
            val future = TalkDSLAsyncPools.scheduler.scheduleAtFixedRate({
                if (!cancelled.get() && !disposed.get()) {
                    dispatch(spec.msg)
                }
            }, spec.ms, spec.ms, TimeUnit.MILLISECONDS)
            activeSubs[key] = ActiveSubEntry(spec.ms, sig) {
                cancelled.set(true)
                future.cancel(false)
            }
        }
    }

    fun execute(cmd: TalkDSLCmd) {
        if (disposed.get() || cmd === TalkDSLCmd.None) return
        when (cmd) {
            is TalkDSLCmd.None -> return
            is TalkDSLCmd.OfMsg -> TalkDSLAsyncPools.workers.submit { dispatch(cmd.msg) }
            is TalkDSLCmd.Batch -> cmd.cmds.forEach { execute(it) }
            is TalkDSLCmd.Cancel -> activeCmds.remove(cmd.key)?.invoke()
            is TalkDSLCmd.Animate -> TalkDSLAnimateHook.request(cmd.key)
            is TalkDSLCmd.Swipe -> TalkDSLSwipeHook.request(cmd.key, cmd.position)
            is TalkDSLCmd.Delay -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                var cancelAction: () -> Unit = {}
                val scheduled = TalkDSLAsyncPools.scheduler.schedule({
                    activeCmds.remove(trackKey, cancelAction)
                    if (!cancelled.get() && !disposed.get()) {
                        dispatch(cmd.msg)
                    }
                }, cmd.ms, TimeUnit.MILLISECONDS)
                cancelAction = {
                    cancelled.set(true)
                    scheduled.cancel(false)
                }
                if (cmd.key != null) activeCmds.put(cmd.key, cancelAction)?.invoke()
                else activeCmds[trackKey] = cancelAction
            }
            is TalkDSLCmd.RunBlock -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                var cancelAction: () -> Unit = {}
                val submitted = TalkDSLAsyncPools.workers.submit {
                    try {
                        if (cancelled.get() || disposed.get()) return@submit
                        val value = ssCallBlock(cmd.work)
                        if (!cancelled.get() && !disposed.get() && cmd.onSuccess != null) {
                            val nextMsg = ssCallBlock(cmd.onSuccess, value)
                            if (!cancelled.get() && !disposed.get() && nextMsg != null) dispatch(nextMsg)
                        }
                    } catch (ex: Throwable) {
                        val root = TalkDSLTask.unwrapThrowable(ex)
                        if (root !is CancellationException && !cancelled.get() && !disposed.get() && cmd.onError != null) {
                            val errMsg = ssCallBlock(cmd.onError, TalkDSLTask.extractErrorValue(root))
                            if (!cancelled.get() && !disposed.get() && errMsg != null) dispatch(errMsg)
                        }
                    } finally {
                        activeCmds.remove(trackKey, cancelAction)
                    }
                }
                cancelAction = {
                    cancelled.set(true)
                    submitted.cancel(true)
                }
                if (cmd.key != null) activeCmds.put(cmd.key, cancelAction)?.invoke()
                else activeCmds[trackKey] = cancelAction
            }
            is TalkDSLCmd.RunTask -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                val cancelAction: () -> Unit = {
                    cancelled.set(true)
                    cmd.task.cancel()
                }
                if (cmd.key != null) activeCmds.put(cmd.key, cancelAction)?.invoke()
                else activeCmds[trackKey] = cancelAction

                cmd.task.future.whenCompleteAsync({ value, ex ->
                    activeCmds.remove(trackKey, cancelAction)
                    if (cancelled.get() || disposed.get()) return@whenCompleteAsync
                    if (ex == null) {
                        if (cmd.onSuccess != null) {
                            val nextMsg = ssCallBlock(cmd.onSuccess, value)
                            if (!cancelled.get() && !disposed.get() && nextMsg != null) dispatch(nextMsg)
                        }
                    } else {
                        val root = TalkDSLTask.unwrapThrowable(ex)
                        if (root !is CancellationException && cmd.onError != null) {
                            val errMsg = ssCallBlock(cmd.onError, TalkDSLTask.extractErrorValue(root))
                            if (!cancelled.get() && !disposed.get() && errMsg != null) dispatch(errMsg)
                        }
                    }
                }, TalkDSLAsyncPools.workers)
            }
        }
    }

    fun render(): TalkDSLWidget? {
        val dispatcher: (Any?) -> Any? = { msg ->
            dispatch(msg)
            null
        }
        return app.viewDispatch(model, dispatcher) as? TalkDSLWidget
    }

    fun dispose() {
        if (!disposed.compareAndSet(false, true)) return
        val pending = activeCmds.keys.toList()
        for (k in pending) {
            activeCmds.remove(k)?.invoke()
        }
        val subs = activeSubs.keys.toList()
        for (k in subs) {
            activeSubs.remove(k)?.cancel?.invoke()
        }
    }
}

fun ssWidgetProp(target: Any?, key: String, value: Any?): Any? {
    if (target is TalkDSLWidget) {
        target.props[key] = value
        return target
    }
    return target
}

fun ssWidgetFlag(target: Any?, flag: String): Any? {
    if (target is TalkDSLWidget) {
        target.props[flag] = true
        return target
    }
    return target
}

fun ssWidgetAdd(target: Any?, child: Any?): Any? {
    if (target is TalkDSLWidget && child is TalkDSLWidget) {
        target.children.add(child)
        return target
    }
    return target
}

fun ssWidgetSetChild(target: Any?, index: Int, child: Any?): Any? {
    if (target is TalkDSLWidget && child is TalkDSLWidget) {
        while (target.children.size <= index) {
            target.children.add(TalkDSLWidget(""))
        }
        target.children[index] = child
        return target
    }
    return target
}

fun ssDict(pairs: List<Pair<Any?, Any?>>): Map<String, Any?> {
    val result = linkedMapOf<String, Any?>()
    for ((k, v) in pairs) {
        result[ssKeyString(k)] = v
    }
    return result
}

fun ssKeyString(key: Any?): String = when (key) {
    is TalkDSLSymbol -> key.name
    is TalkDSLMvuMsg -> key.msgTag
    is String -> key
    else -> ssAsString(key)
}

fun ssAt(collection: Any?, key: Any?): Any? {
    if (collection is Map<*, *>) {
        return collection[ssKeyString(key)]
    }
    if (collection is List<*>) {
        val idx = ssInt(key) - 1
        if (idx in collection.indices) return collection[idx]
    }
    return null
}

fun ssAtPut(target: Any?, key: Any?, value: Any?): Any? {
    val map = target as? MutableMap<Any?, Any?> ?: return value
    map[ssKeyString(key)] = value
    return value
}

fun ssNot(value: Any?): Boolean = !ssBool(value)

fun ssIsEmpty(value: Any?): Boolean = when (value) {
    null -> true
    is String -> value.isEmpty()
    is List<*> -> value.isEmpty()
    is Map<*, *> -> value.isEmpty()
    else -> false
}

fun ssSend(target: Any?, name: String, vararg args: Any?): Any? {
    // No reflection. Emitters must lower app/class sends to direct Kotlin calls.
    // ssSend remains only for builtins and TalkDSLWidget prop bags.
    if (name == "not" && args.isEmpty()) return ssNot(target)
    if (name == "isEmpty" && args.isEmpty()) return ssIsEmpty(target)
    if (name == "to" && args.size == 1 && target is Number) {
        val lo = ssInt(target)
        val hi = ssInt(args[0])
        return if (lo <= hi) (lo..hi).toList() else emptyList<Any?>()
    }
    if (name == "atRandom" && args.isEmpty() && target is List<*>) {
        return if (target.isEmpty()) null else target[kotlin.random.Random.nextInt(target.size)]
    }
    if (name == "inGroupsOf" && args.size == 1 && target is List<*>) {
        return ssInGroupsOf(target, args[0])
    }
    if (name == "new" && args.isEmpty() && target is TalkDSLClassRef) return target.create()
    if (target is TalkDSLClassRef) {
        // Class-side messages must emit as `Foo.bar()` — never reflect Companion.
        return null
    }
    if (target == null) return null
    // Widget cascades: `fillHeight: true` / bare `fillHeight` may still land here when not
    // catalogued as widgetProp. Write the props map directly (no reflective dispatch).
    if (target is TalkDSLWidget) {
        when (args.size) {
            0 -> target.props[name] = true
            1 -> target.props[name] = args[0]
            else -> return target
        }
        return target
    }
    error("ssSend(\"$name\") requires a direct call — reflection is not allowed")
}

fun ssAtPutImmutable(collection: Any?, key: Any?, value: Any?): Map<String, Any?> {
    val copy = linkedMapOf<String, Any?>()
    if (collection is Map<*, *>) {
        for ((k, v) in collection) {
            copy[ssKeyString(k)] = v
        }
    }
    copy[ssKeyString(key)] = value
    return copy
}

fun ssAddImmutable(collection: Any?, item: Any?): List<Any?> {
    val copy = mutableListOf<Any?>()
    if (collection is List<*>) copy.addAll(collection)
    copy.add(item)
    return copy
}

fun ssRemoveAtImmutable(collection: Any?, index: Any?): List<Any?> {
    val copy = mutableListOf<Any?>()
    if (collection is List<*>) copy.addAll(collection)
    val idx = ssInt(index) - 1
    if (idx in copy.indices) copy.removeAt(idx)
    return copy
}

fun ssSize(collection: Any?): Int = when (collection) {
    is List<*> -> collection.size
    is Map<*, *> -> collection.size
    is String -> collection.length
    else -> 0
}

fun ssInt(value: Any?): Int = when (value) {
    is Int -> value
    is Long -> value.toInt()
    is Double -> value.toInt()
    is Float -> value.toInt()
    is Number -> value.toInt()
    is String -> value.toIntOrNull() ?: 0
    else -> 0
}

fun ssDouble(value: Any?): Double = when (value) {
    is Double -> value
    is Float -> value.toDouble()
    is Int -> value.toDouble()
    is Long -> value.toDouble()
    is Number -> value.toDouble()
    is String -> value.toDoubleOrNull() ?: 0.0
    else -> 0.0
}

fun ssBool(value: Any?): Boolean = value as? Boolean ?: false

fun ssAsString(value: Any?): String = when (value) {
    null -> "nil"
    is String -> value
    // Live `StSymbol asString` returns the bare name — not `#name` (toString).
    // Page ids like #page1 must compare equal to 'page1' in NavigationPage samples.
    is TalkDSLSymbol -> value.name
    is Int -> value.toString()
    is Double -> if (value % 1.0 == 0.0 && value.isFinite()) value.toLong().toString() else value.toString()
    is Boolean -> if (value) "true" else "false"
    else -> value.toString()
}

/** BugSweeper timer label "m:ss" → next second (capped at 99:59). */
fun ssBugTimerNextSecond(value: Any?): String {
    val raw = ssAsString(value)
    val parts = raw.split(':')
    var total = 0
    if (parts.size == 2) {
        val m = parts[0].toIntOrNull() ?: 0
        val s = parts[1].toIntOrNull() ?: 0
        total = m * 60 + s
    }
    total = minOf(total + 1, 99 * 60 + 59)
    return "${total / 60}:${(total % 60).toString().padStart(2, '0')}"
}

fun ssConcat(lhs: Any?, rhs: Any?): String = ssAsString(lhs) + ssAsString(rhs)

fun ssAsLowercase(value: Any?): String = ssAsString(value).lowercase()

/** Interpreter parity: Math.Round (half to even) / Floor / Ceiling / Abs / Sqrt on doubles. */
fun ssNumRounded(value: Any?): Double = kotlin.math.round(ssDouble(value))
fun ssNumTruncated(value: Any?): Double = kotlin.math.truncate(ssDouble(value))
fun ssNumFloor(value: Any?): Double = kotlin.math.floor(ssDouble(value))
fun ssNumCeiling(value: Any?): Double = kotlin.math.ceil(ssDouble(value))
fun ssNumAbs(value: Any?): Double = kotlin.math.abs(ssDouble(value))
fun ssNumNegated(value: Any?): Double = -ssDouble(value)
fun ssNumSqrt(value: Any?): Double = kotlin.math.sqrt(ssDouble(value))

/** MAUI NumericValidationBehavior / Double.TryParse. nil when the text is not a number. */
fun ssTryParseFloat(value: Any?): Double? =
    ssAsString(value).trim().toDoubleOrNull()

/** MAUI StringFormat '{0:F1}'. */
fun ssAsFixed1(value: Any?): String =
    String.format(java.util.Locale.US, "%.1f", ssDouble(value))

/** MAUI StringFormat '{0:F2}'. */
fun ssAsFixed2(value: Any?): String =
    String.format(java.util.Locale.US, "%.2f", ssDouble(value))

fun ssAsFixed4(value: Any?): String =
    String.format(java.util.Locale.US, "%.4f", ssDouble(value))

fun ssAsScientific7(value: Any?): String =
    String.format(java.util.Locale.US, "%.7E", ssDouble(value))

fun ssAsGrouped0(value: Any?): String =
    String.format(java.util.Locale.US, "%,.0f", ssDouble(value))

fun ssAsCheckInTime(value: Any?): String {
    val raw = ssAsString(value).trim()
    if (raw.isEmpty()) return raw
    val patterns = listOf("HH:mm:ss", "HH:mm", "H:mm:ss", "h:mm:ss a", "h:mm a")
    for (pattern in patterns) {
        val parsed = runCatching {
            java.time.LocalTime.parse(raw, java.time.format.DateTimeFormatter.ofPattern(pattern, java.util.Locale.US))
        }.getOrNull()
        if (parsed != null) {
            val hour = parsed.hour
            val minute = parsed.minute
            val ampm = if (hour < 12) "AM" else "PM"
            return String.format(java.util.Locale.US, "%02d:%02d %s", hour, minute, ampm)
        }
    }
    return raw
}

fun ssAsServiceIcon(value: Any?): String = when (ssAsString(value).trim()) {
    "Airport shuttle" -> "ic_airport_shutle.png"
    "Bath", "Shared bath" -> "ic_bath.png"
    "Breakfast" -> "ic_breakfast.png"
    "Elevator" -> "ic_elevator.png"
    "Free Wi-fi", "Free Wi-Fi" -> "ic_wifi.png"
    "Green" -> "ic_green.png"
    "Air conditioning" -> "ic_air_conditioning.png"
    "Fitness centre" -> "ic_fitness_centre.png"
    "Dryer" -> "ic_dryer.png"
    "Indoor fireplace" -> "ic_indoor_fireplace.png"
    "Gym" -> "ic_gym.png"
    "Hot tub", "Jacuzzi" -> "ic_hot_tub.png"
    "Laptop workspace", "Work Table" -> "ic_table.png"
    "Parking" -> "ic_parking.png"
    "Swimming pool", "Pool" -> "ic_pool.png"
    "TV" -> "ic_tv.png"
    "Wheelchair accessible" -> "ic_wheelchair_accessible.png"
    else -> "ic_green.png"
}

fun ssAsTimeSpanC(value: Any?): String {
    val raw = ssAsString(value).trim()
    val clock = runCatching {
        java.time.LocalTime.parse(raw, java.time.format.DateTimeFormatter.ofPattern("h:mm:ss a", java.util.Locale.US))
    }.getOrNull()
    val seconds = clock?.toSecondOfDay() ?: runCatching { java.time.Duration.parse(raw).seconds.toInt() }.getOrDefault(0)
    val sign = if (seconds < 0) "-" else ""
    val abs = kotlin.math.abs(seconds)
    return sign + String.format(java.util.Locale.US, "%02d:%02d:%02d", abs / 3600, (abs % 3600) / 60, abs % 60)
}

fun ssAsIntToBool(value: Any?): Boolean = ssInt(value) != 0

fun ssCurrentUiCultureNativeName(value: Any?): String =
    java.util.Locale.getDefault().getDisplayName(java.util.Locale.getDefault())

fun ssCurrentUiLanguage(value: Any?): String = java.util.Locale.getDefault().language

fun ssCurrentPlatform(value: Any?): String {
    if (System.getProperty("java.vm.name").orEmpty().contains("Dalvik")) return "android"
    val os = System.getProperty("os.name").orEmpty().lowercase()
    return when {
        os.contains("mac") -> "macos"
        os.contains("win") -> "windows"
        else -> "linux"
    }
}

fun ssCurrentIdiom(value: Any?): String = if (TalkDSLIdiom.isPhone) "phone" else "desktop"

fun ssNowDateTimeDisplay(value: Any?): String =
    java.time.LocalDateTime.now().format(java.time.format.DateTimeFormatter.ofPattern("M/d/yyyy h:mm:ss a", java.util.Locale.US))

fun ssNowUnixSeconds(value: Any?): Long = java.time.Instant.now().epochSecond

fun ssParseJson(value: Any?): Any? {
    val text = ssAsString(value)
    val pos = intArrayOf(0)
    return try { ssParseJsonValue(text, pos) } catch (e: Exception) { null }
}

private fun ssSkipJsonWhitespace(t: String, p: IntArray) {
    while (p[0] < t.length && t[p[0]].isWhitespace()) p[0]++
}

private fun ssParseJsonValue(t: String, p: IntArray): Any? {
    ssSkipJsonWhitespace(t, p)
    if (p[0] >= t.length) return null
    when (t[p[0]]) {
        '{' -> {
            val map = linkedMapOf<String, Any?>()
            p[0]++
            ssSkipJsonWhitespace(t, p)
            if (p[0] < t.length && t[p[0]] == '}') { p[0]++; return map }
            while (p[0] < t.length) {
                ssSkipJsonWhitespace(t, p)
                val key = ssParseJsonString(t, p)
                ssSkipJsonWhitespace(t, p)
                p[0]++
                map[key] = ssParseJsonValue(t, p)
                ssSkipJsonWhitespace(t, p)
                if (p[0] < t.length && t[p[0]] == ',') { p[0]++; continue }
                p[0]++
                break
            }
            return map
        }
        '[' -> {
            val list = mutableListOf<Any?>()
            p[0]++
            ssSkipJsonWhitespace(t, p)
            if (p[0] < t.length && t[p[0]] == ']') { p[0]++; return list }
            while (p[0] < t.length) {
                list.add(ssParseJsonValue(t, p))
                ssSkipJsonWhitespace(t, p)
                if (p[0] < t.length && t[p[0]] == ',') { p[0]++; continue }
                p[0]++
                break
            }
            return list
        }
        '"' -> return ssParseJsonString(t, p)
    }
    if (t.startsWith("true", p[0])) { p[0] += 4; return true }
    if (t.startsWith("false", p[0])) { p[0] += 5; return false }
    if (t.startsWith("null", p[0])) { p[0] += 4; return null }
    val start = p[0]
    while (p[0] < t.length && "+-0123456789.eE".indexOf(t[p[0]]) >= 0) p[0]++
    val number = t.substring(start, p[0])
    number.toLongOrNull()?.let {
        return if (it >= Int.MIN_VALUE.toLong() && it <= Int.MAX_VALUE.toLong()) it.toInt() else it
    }
    return number.toDouble()
}

private fun ssParseJsonString(t: String, p: IntArray): String {
    val sb = StringBuilder()
    p[0]++
    while (p[0] < t.length) {
        val c = t[p[0]++]
        if (c == '"') break
        if (c == '\\' && p[0] < t.length) {
            when (val n = t[p[0]++]) {
                'n' -> sb.append('\n')
                'r' -> sb.append('\r')
                't' -> sb.append('\t')
                'b' -> sb.append('\b')
                'f' -> sb.append('\u000C')
                'u' -> { sb.append(t.substring(p[0], p[0] + 4).toInt(16).toChar()); p[0] += 4 }
                else -> sb.append(n)
            }
            continue
        }
        sb.append(c)
    }
    return sb.toString()
}

fun ssNowDateTimeTicks(value: Any?): Long {
    val instant = java.time.Instant.now()
    return instant.epochSecond * 10_000_000L + instant.nano / 100L + 621_355_968_000_000_000L
}

fun ssNowMonthName(value: Any?): String =
    java.time.LocalDate.now().format(java.time.format.DateTimeFormatter.ofPattern("MMMM", java.util.Locale.US))

fun ssNowLongDate(value: Any?): String =
    java.time.LocalDate.now().format(java.time.format.DateTimeFormatter.ofPattern("EEEE, MMMM d, yyyy", java.util.Locale.US))

/** MAUI StringFormat '{0:P0}' (e.g. 0.5 → "50%"). */
fun ssAsPercent0(value: Any?): String {
    val pct = kotlin.math.round(ssDouble(value) * 100.0).toInt()
    return "$pct%"
}

/** ControlGallery NamedColor — FlyoutPageDemo seed. */
fun ssMauiNamedColors(): List<Any?> {
    fun color(name: String, hex: String, r: Double, g: Double, b: Double, h: Double, s: Double, l: Double): Any? =
        ssDict(listOf(
            TalkDSLSymbol("name") to name,
            TalkDSLSymbol("hex") to hex,
            TalkDSLSymbol("color") to hex,
            TalkDSLSymbol("red") to r,
            TalkDSLSymbol("green") to g,
            TalkDSLSymbol("blue") to b,
            TalkDSLSymbol("hue") to h,
            TalkDSLSymbol("saturation") to s,
            TalkDSLSymbol("luminosity") to l,
        ))
    return listOf(
        color("Aqua", "#00FFFF", 0.0, 1.0, 1.0, 0.5, 1.0, 0.5),
        color("Black", "#000000", 0.0, 0.0, 0.0, 0.0, 0.0, 0.0),
        color("Blue", "#0000FF", 0.0, 0.0, 1.0, 2.0 / 3.0, 1.0, 0.5),
        color("Fuchsia", "#FF00FF", 1.0, 0.0, 1.0, 5.0 / 6.0, 1.0, 0.5),
        color("Gray", "#808080", 0.5, 0.5, 0.5, 0.0, 0.0, 0.5),
        color("Green", "#008000", 0.0, 0.5, 0.0, 1.0 / 3.0, 1.0, 0.25),
        color("Lime", "#00FF00", 0.0, 1.0, 0.0, 1.0 / 3.0, 1.0, 0.5),
        color("Maroon", "#800000", 0.5, 0.0, 0.0, 0.0, 1.0, 0.25),
        color("Navy", "#000080", 0.0, 0.0, 0.5, 2.0 / 3.0, 1.0, 0.25),
        color("Olive", "#808000", 0.5, 0.5, 0.0, 1.0 / 6.0, 1.0, 0.25),
        color("Purple", "#800080", 0.5, 0.0, 0.5, 5.0 / 6.0, 1.0, 0.25),
        color("Red", "#FF0000", 1.0, 0.0, 0.0, 0.0, 1.0, 0.5),
        color("Silver", "#C0C0C0", 0.75, 0.75, 0.75, 0.0, 0.0, 0.75),
        color("Teal", "#008080", 0.0, 0.5, 0.5, 0.5, 1.0, 0.25),
        color("White", "#FFFFFF", 1.0, 1.0, 1.0, 0.0, 0.0, 1.0),
        color("Yellow", "#FFFF00", 1.0, 1.0, 0.0, 1.0 / 6.0, 1.0, 0.5),
    )
}

/** ControlGallery TabbedPageDemo ItemsSource (Red/Green/Blue/Yellow). */
fun ssMauiTabbedNamedColors(): List<Any?> {
    fun color(name: String, hex: String, r: Double, g: Double, b: Double, h: Double, s: Double, l: Double): Any? =
        ssDict(listOf(
            TalkDSLSymbol("name") to name,
            TalkDSLSymbol("hex") to hex,
            TalkDSLSymbol("color") to hex,
            TalkDSLSymbol("red") to r,
            TalkDSLSymbol("green") to g,
            TalkDSLSymbol("blue") to b,
            TalkDSLSymbol("hue") to h,
            TalkDSLSymbol("saturation") to s,
            TalkDSLSymbol("luminosity") to l,
        ))
    return listOf(
        color("Red", "#FF0000", 1.0, 0.0, 0.0, 0.0, 1.0, 0.5),
        color("Green", "#008000", 0.0, 0.5, 0.0, 1.0 / 3.0, 1.0, 0.25),
        color("Blue", "#0000FF", 0.0, 0.0, 1.0, 2.0 / 3.0, 1.0, 0.5),
        color("Yellow", "#FFFF00", 1.0, 1.0, 0.0, 1.0 / 6.0, 1.0, 0.5),
    )
}

/** DataBindingDemos NamedColor.All — MAUI Colors fields, friendly names. */
fun ssMauiNamedColorCatalog(): List<Any?> {
    return ssMauiNamedColorPalette.map { (name, rgb) ->
        val r = rgb[0] / 255.0
        val g = rgb[1] / 255.0
        val b = rgb[2] / 255.0
        val hsl = ssRgbToHsl(r, g, b)
        val hex = String.format(java.util.Locale.US, "#%02X%02X%02X", rgb[0], rgb[1], rgb[2])
        val friendly = buildString {
            name.forEachIndexed { i, ch ->
                if (i != 0 && ch.isUpperCase()) append(' ')
                append(ch)
            }
        }
        ssDict(listOf(
            TalkDSLSymbol("name") to name,
            TalkDSLSymbol("friendlyName") to friendly,
            TalkDSLSymbol("hex") to hex,
            TalkDSLSymbol("color") to hex,
            TalkDSLSymbol("red") to r,
            TalkDSLSymbol("green") to g,
            TalkDSLSymbol("blue") to b,
            TalkDSLSymbol("hue") to hsl.first,
            TalkDSLSymbol("saturation") to hsl.second,
            TalkDSLSymbol("luminosity") to hsl.third,
        ))
    }
}

/** ControlGallery AnimalData.All — CarouselView / CollectionView seed. */
fun ssMauiAnimals(): List<Any?> = listOf(
    ssDict(listOf(TalkDSLSymbol("name") to "Monkey", TalkDSLSymbol("location") to "Africa, Asia & the Americas", TalkDSLSymbol("image") to "monkey.png", TalkDSLSymbol("details") to "There are more than 260 species of monkeys. Old World monkeys live in Africa and Asia, and New World monkeys from southern Mexico to South America.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Gorilla", TalkDSLSymbol("location") to "Central Africa", TalkDSLSymbol("image") to "gorilla.png", TalkDSLSymbol("details") to "Gorillas are the largest living primates. They live in family groups led by a dominant adult male, known as a silverback.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Orangutan", TalkDSLSymbol("location") to "Borneo & Sumatra", TalkDSLSymbol("image") to "orangutan.png", TalkDSLSymbol("details") to "Orangutans spend most of their lives in trees, more than any other great ape. Their name comes from Malay words meaning \"person of the forest\".")),
    ssDict(listOf(TalkDSLSymbol("name") to "Lion", TalkDSLSymbol("location") to "Africa & India", TalkDSLSymbol("image") to "lion.png", TalkDSLSymbol("details") to "Lions live in social groups called prides. A lion's roar can be heard up to 8 kilometers away.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Tiger", TalkDSLSymbol("location") to "Asia", TalkDSLSymbol("image") to "tiger.png", TalkDSLSymbol("details") to "Tigers are the largest living cat species. Like fingerprints, no two tigers have the same pattern of stripes.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Elephant", TalkDSLSymbol("location") to "Africa & Asia", TalkDSLSymbol("image") to "elephant.png", TalkDSLSymbol("details") to "Elephants are the largest living land animals. They use their trunks to breathe, smell, drink, and pick things up.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Giraffe", TalkDSLSymbol("location") to "Africa", TalkDSLSymbol("image") to "giraffe.png", TalkDSLSymbol("details") to "Giraffes are the tallest living land animals. Despite their long necks, they have seven neck vertebrae, the same number as humans.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Zebra", TalkDSLSymbol("location") to "Africa", TalkDSLSymbol("image") to "zebra.png", TalkDSLSymbol("details") to "Every zebra has its own pattern of black and white stripes. Zebras live in herds and often graze alongside wildebeest.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Giant panda", TalkDSLSymbol("location") to "China", TalkDSLSymbol("image") to "panda.png", TalkDSLSymbol("details") to "Giant pandas eat almost nothing but bamboo, and can spend more than 12 hours a day eating it.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Koala", TalkDSLSymbol("location") to "Australia", TalkDSLSymbol("image") to "koala.png", TalkDSLSymbol("details") to "Koalas feed almost entirely on eucalyptus leaves, and sleep for up to 20 hours a day.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Polar bear", TalkDSLSymbol("location") to "The Arctic", TalkDSLSymbol("image") to "polar_bear.png", TalkDSLSymbol("details") to "Polar bears have black skin under their thick, translucent fur. They mainly hunt seals from the sea ice.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Penguin", TalkDSLSymbol("location") to "Southern Hemisphere", TalkDSLSymbol("image") to "penguin.png", TalkDSLSymbol("details") to "Penguins can't fly, but their flippers make them excellent swimmers. Almost all species live in the Southern Hemisphere.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Kangaroo", TalkDSLSymbol("location") to "Australia", TalkDSLSymbol("image") to "kangaroo.png", TalkDSLSymbol("details") to "Kangaroos are marsupials that carry their young, called joeys, in a pouch. They move by hopping on their powerful hind legs.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Sloth", TalkDSLSymbol("location") to "Central & South America", TalkDSLSymbol("image") to "sloth.png", TalkDSLSymbol("details") to "Sloths spend most of their lives hanging upside down in trees. They move so slowly that algae can grow in their fur.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Flamingo", TalkDSLSymbol("location") to "Africa, Asia, Europe & the Americas", TalkDSLSymbol("image") to "flamingo.png", TalkDSLSymbol("details") to "Flamingos get their pink color from pigments in the algae and shrimp they eat. They often rest standing on one leg.")),
    ssDict(listOf(TalkDSLSymbol("name") to "Red fox", TalkDSLSymbol("location") to "Northern Hemisphere & Australia", TalkDSLSymbol("image") to "fox.png", TalkDSLSymbol("details") to "The red fox has the widest range of any wild carnivore. It lives across Europe, Asia, North America, and North Africa, and was introduced to Australia."))
)

/** ControlGallery SearchBarDemoPage — curated MAUI property name search (Live parity). */
fun ssSearchMauiProperties(value: Any?): String {
    val q = ssAsString(value).trim()
    if (q.isEmpty()) return "No .NET MAUI properties with the name of  were found"
    val catalog = listOf(
        "VisualElement" to ("Margin" to "Thickness"),
        "View" to ("Margin" to "Thickness"),
        "BoxView" to ("Color" to "Color"),
        "CheckBox" to ("Color" to "Color"),
        "Spinner" to ("Color" to "Color"),
        "ActivityIndicator" to ("Color" to "Color"),
        "Label" to ("TextColor" to "Color"),
        "Button" to ("TextColor" to "Color"),
        "Entry" to ("TextColor" to "Color"),
        "Frame" to ("BorderColor" to "Color"),
        "ProgressBar" to ("ProgressColor" to "Color")
    )
    val hits = catalog.filter { it.second.first == q }
    if (hits.isEmpty()) return "No .NET MAUI properties with the name of $q were found"
    return buildString {
        append("The ")
        hits.forEachIndexed { i, hit ->
            append("${hit.first} type defines a property named $q of type ${hit.second.second}")
            if (i < hits.lastIndex) append("; and the ")
        }
        append('.')
    }
}

/** MAUI StringFormat='{0:C}' (en-US). */
fun ssAsCurrency(value: Any?): String =
    java.text.NumberFormat.getCurrencyInstance(java.util.Locale.US).format(ssDouble(value))

/** MAUI DoubleToIntConverter — (int)Math.Round(value * ratio). */
fun ssDoubleToIntRatio(value: Any?, ratio: Any?): Int =
    kotlin.math.round(ssDouble(value) * ssDouble(ratio)).toInt()

private val ssMauiNamedColorPalette: List<Pair<String, IntArray>> = listOf(
    "AliceBlue" to intArrayOf(240, 248, 255),
    "AntiqueWhite" to intArrayOf(250, 235, 215),
    "Aqua" to intArrayOf(0, 255, 255),
    "Aquamarine" to intArrayOf(127, 255, 212),
    "Azure" to intArrayOf(240, 255, 255),
    "Beige" to intArrayOf(245, 245, 220),
    "Bisque" to intArrayOf(255, 228, 196),
    "Black" to intArrayOf(0, 0, 0),
    "BlanchedAlmond" to intArrayOf(255, 235, 205),
    "Blue" to intArrayOf(0, 0, 255),
    "BlueViolet" to intArrayOf(138, 43, 226),
    "Brown" to intArrayOf(165, 42, 42),
    "BurlyWood" to intArrayOf(222, 184, 135),
    "CadetBlue" to intArrayOf(95, 158, 160),
    "Chartreuse" to intArrayOf(127, 255, 0),
    "Chocolate" to intArrayOf(210, 105, 30),
    "Coral" to intArrayOf(255, 127, 80),
    "CornflowerBlue" to intArrayOf(100, 149, 237),
    "Cornsilk" to intArrayOf(255, 248, 220),
    "Crimson" to intArrayOf(220, 20, 60),
    "Cyan" to intArrayOf(0, 255, 255),
    "DarkBlue" to intArrayOf(0, 0, 139),
    "DarkCyan" to intArrayOf(0, 139, 139),
    "DarkGoldenrod" to intArrayOf(184, 134, 11),
    "DarkGray" to intArrayOf(169, 169, 169),
    "DarkGreen" to intArrayOf(0, 100, 0),
    "DarkGrey" to intArrayOf(169, 169, 169),
    "DarkKhaki" to intArrayOf(189, 183, 107),
    "DarkMagenta" to intArrayOf(139, 0, 139),
    "DarkOliveGreen" to intArrayOf(85, 107, 47),
    "DarkOrange" to intArrayOf(255, 140, 0),
    "DarkOrchid" to intArrayOf(153, 50, 204),
    "DarkRed" to intArrayOf(139, 0, 0),
    "DarkSalmon" to intArrayOf(233, 150, 122),
    "DarkSeaGreen" to intArrayOf(143, 188, 143),
    "DarkSlateBlue" to intArrayOf(72, 61, 139),
    "DarkSlateGray" to intArrayOf(47, 79, 79),
    "DarkSlateGrey" to intArrayOf(47, 79, 79),
    "DarkTurquoise" to intArrayOf(0, 206, 209),
    "DarkViolet" to intArrayOf(148, 0, 211),
    "DeepPink" to intArrayOf(255, 20, 147),
    "DeepSkyBlue" to intArrayOf(0, 191, 255),
    "DimGray" to intArrayOf(105, 105, 105),
    "DimGrey" to intArrayOf(105, 105, 105),
    "DodgerBlue" to intArrayOf(30, 144, 255),
    "Firebrick" to intArrayOf(178, 34, 34),
    "FloralWhite" to intArrayOf(255, 250, 240),
    "ForestGreen" to intArrayOf(34, 139, 34),
    "Fuchsia" to intArrayOf(255, 0, 255),
    "Gainsboro" to intArrayOf(220, 220, 220),
    "GhostWhite" to intArrayOf(248, 248, 255),
    "Gold" to intArrayOf(255, 215, 0),
    "Goldenrod" to intArrayOf(218, 165, 32),
    "Gray" to intArrayOf(128, 128, 128),
    "Green" to intArrayOf(0, 128, 0),
    "GreenYellow" to intArrayOf(173, 255, 47),
    "Grey" to intArrayOf(128, 128, 128),
    "Honeydew" to intArrayOf(240, 255, 240),
    "HotPink" to intArrayOf(255, 105, 180),
    "IndianRed" to intArrayOf(205, 92, 92),
    "Indigo" to intArrayOf(75, 0, 130),
    "Ivory" to intArrayOf(255, 255, 240),
    "Khaki" to intArrayOf(240, 230, 140),
    "Lavender" to intArrayOf(230, 230, 250),
    "LavenderBlush" to intArrayOf(255, 240, 245),
    "LawnGreen" to intArrayOf(124, 252, 0),
    "LemonChiffon" to intArrayOf(255, 250, 205),
    "LightBlue" to intArrayOf(173, 216, 230),
    "LightCoral" to intArrayOf(240, 128, 128),
    "LightCyan" to intArrayOf(224, 255, 255),
    "LightGoldenrodYellow" to intArrayOf(250, 250, 210),
    "LightGray" to intArrayOf(211, 211, 211),
    "LightGreen" to intArrayOf(144, 238, 144),
    "LightGrey" to intArrayOf(211, 211, 211),
    "LightPink" to intArrayOf(255, 182, 193),
    "LightSalmon" to intArrayOf(255, 160, 122),
    "LightSeaGreen" to intArrayOf(32, 178, 170),
    "LightSkyBlue" to intArrayOf(135, 206, 250),
    "LightSlateGray" to intArrayOf(119, 136, 153),
    "LightSlateGrey" to intArrayOf(119, 136, 153),
    "LightSteelBlue" to intArrayOf(176, 196, 222),
    "LightYellow" to intArrayOf(255, 255, 224),
    "Lime" to intArrayOf(0, 255, 0),
    "LimeGreen" to intArrayOf(50, 205, 50),
    "Linen" to intArrayOf(250, 240, 230),
    "Magenta" to intArrayOf(255, 0, 255),
    "Maroon" to intArrayOf(128, 0, 0),
    "MediumAquamarine" to intArrayOf(102, 205, 170),
    "MediumBlue" to intArrayOf(0, 0, 205),
    "MediumOrchid" to intArrayOf(186, 85, 211),
    "MediumPurple" to intArrayOf(147, 112, 216),
    "MediumSeaGreen" to intArrayOf(60, 179, 113),
    "MediumSlateBlue" to intArrayOf(123, 104, 238),
    "MediumSpringGreen" to intArrayOf(0, 250, 154),
    "MediumTurquoise" to intArrayOf(72, 209, 204),
    "MediumVioletRed" to intArrayOf(199, 21, 133),
    "MidnightBlue" to intArrayOf(25, 25, 112),
    "MintCream" to intArrayOf(245, 255, 250),
    "MistyRose" to intArrayOf(255, 228, 225),
    "Moccasin" to intArrayOf(255, 228, 181),
    "NavajoWhite" to intArrayOf(255, 222, 173),
    "Navy" to intArrayOf(0, 0, 128),
    "OldLace" to intArrayOf(253, 245, 230),
    "Olive" to intArrayOf(128, 128, 0),
    "OliveDrab" to intArrayOf(107, 142, 35),
    "Orange" to intArrayOf(255, 165, 0),
    "OrangeRed" to intArrayOf(255, 69, 0),
    "Orchid" to intArrayOf(218, 112, 214),
    "PaleGoldenrod" to intArrayOf(238, 232, 170),
    "PaleGreen" to intArrayOf(152, 251, 152),
    "PaleTurquoise" to intArrayOf(175, 238, 238),
    "PaleVioletRed" to intArrayOf(216, 112, 147),
    "PapayaWhip" to intArrayOf(255, 239, 213),
    "PeachPuff" to intArrayOf(255, 218, 185),
    "Peru" to intArrayOf(205, 133, 63),
    "Pink" to intArrayOf(255, 192, 203),
    "Plum" to intArrayOf(221, 160, 221),
    "PowderBlue" to intArrayOf(176, 224, 230),
    "Purple" to intArrayOf(128, 0, 128),
    "Red" to intArrayOf(255, 0, 0),
    "RosyBrown" to intArrayOf(188, 143, 143),
    "RoyalBlue" to intArrayOf(65, 105, 225),
    "SaddleBrown" to intArrayOf(139, 69, 19),
    "Salmon" to intArrayOf(250, 128, 114),
    "SandyBrown" to intArrayOf(244, 164, 96),
    "SeaGreen" to intArrayOf(46, 139, 87),
    "SeaShell" to intArrayOf(255, 245, 238),
    "Sienna" to intArrayOf(160, 82, 45),
    "Silver" to intArrayOf(192, 192, 192),
    "SkyBlue" to intArrayOf(135, 206, 235),
    "SlateBlue" to intArrayOf(106, 90, 205),
    "SlateGray" to intArrayOf(112, 128, 144),
    "SlateGrey" to intArrayOf(112, 128, 144),
    "Snow" to intArrayOf(255, 250, 250),
    "SpringGreen" to intArrayOf(0, 255, 127),
    "SteelBlue" to intArrayOf(70, 130, 180),
    "Tan" to intArrayOf(210, 180, 140),
    "Teal" to intArrayOf(0, 128, 128),
    "Thistle" to intArrayOf(216, 191, 216),
    "Tomato" to intArrayOf(255, 99, 71),
    "Transparent" to intArrayOf(0, 0, 0),
    "Turquoise" to intArrayOf(64, 224, 208),
    "Violet" to intArrayOf(238, 130, 238),
    "Wheat" to intArrayOf(245, 222, 179),
    "White" to intArrayOf(255, 255, 255),
    "WhiteSmoke" to intArrayOf(245, 245, 245),
    "Yellow" to intArrayOf(255, 255, 0),
    "YellowGreen" to intArrayOf(154, 205, 50)
)

fun ssAsHex2(value: Any?): String {
    val n = kotlin.math.round(ssDouble(value)).toInt().coerceIn(0, 255)
    return n.toString(16).uppercase().padStart(2, '0')
}

fun ssHexFromHsl(hue: Any?, saturation: Any?, luminosity: Any?): String =
    ssColorSeedFromRgb(ssHslToRgb(ssDouble(hue), ssDouble(saturation), ssDouble(luminosity))).first

fun ssHexFromRgb(red: Any?, green: Any?, blue: Any?): String =
    ssColorSeedFromRgb(Triple(ssDouble(red), ssDouble(green), ssDouble(blue))).first

fun ssHslHue(hex: Any?): Double = ssColorSeedFromHex(hex).second[0]
fun ssHslSaturation(hex: Any?): Double = ssColorSeedFromHex(hex).second[1]
fun ssHslLuminosity(hex: Any?): Double = ssColorSeedFromHex(hex).second[2]
fun ssRgbRed(hex: Any?): Double = ssColorSeedFromHex(hex).second[3]
fun ssRgbGreen(hex: Any?): Double = ssColorSeedFromHex(hex).second[4]
fun ssRgbBlue(hex: Any?): Double = ssColorSeedFromHex(hex).second[5]
fun ssNearestColorName(hex: Any?): String = ssColorSeedFromHex(hex).third

private fun ssColorSeedFromHex(hex: Any?): Triple<String, DoubleArray, String> {
    val rgb = ssParseHexRgb(ssAsString(hex))
    return ssColorSeedFromRgb(rgb)
}

private fun ssColorSeedFromRgb(rgb: Triple<Double, Double, Double>): Triple<String, DoubleArray, String> {
    val r = rgb.first.coerceIn(0.0, 1.0)
    val g = rgb.second.coerceIn(0.0, 1.0)
    val b = rgb.third.coerceIn(0.0, 1.0)
    val hsl = ssRgbToHsl(r, g, b)
    val hex = "#" + ssByte(r).toString(16).uppercase().padStart(2, '0') +
        ssByte(g).toString(16).uppercase().padStart(2, '0') +
        ssByte(b).toString(16).uppercase().padStart(2, '0')
    return Triple(hex, doubleArrayOf(hsl.first, hsl.second, hsl.third, r, g, b), ssNearestNamedColor(r, g, b))
}

private fun ssByte(channel: Double): Int = kotlin.math.round(channel.coerceIn(0.0, 1.0) * 255.0).toInt()

private fun ssParseHexRgb(raw: String): Triple<Double, Double, Double> {
    val key = raw.trim().trim('\'', '"')
    for ((name, rgb) in ssMauiNamedColorPalette) {
        if (name.equals(key, ignoreCase = true))
            return Triple(rgb[0] / 255.0, rgb[1] / 255.0, rgb[2] / 255.0)
    }
    val hex = if (key.startsWith("#")) key.substring(1) else key
    if (hex.length >= 6) {
        val ri = hex.substring(0, 2).toIntOrNull(16)
        val gi = hex.substring(2, 4).toIntOrNull(16)
        val bi = hex.substring(4, 6).toIntOrNull(16)
        if (ri != null && gi != null && bi != null)
            return Triple(ri / 255.0, gi / 255.0, bi / 255.0)
    }
    return Triple(0.0, 0.0, 0.0)
}

private fun ssNearestNamedColor(r: Double, g: Double, b: Double): String {
    var shortest = Double.MAX_VALUE
    var closest = "Black"
    for ((name, rgb) in ssMauiNamedColorPalette) {
        val dr = r - rgb[0] / 255.0
        val dg = g - rgb[1] / 255.0
        val db = b - rgb[2] / 255.0
        val distance = kotlin.math.sqrt(dr * dr + dg * dg + db * db)
        if (distance < shortest) {
            shortest = distance
            closest = name
        }
    }
    return closest
}

private fun ssRgbToHsl(r: Double, g: Double, b: Double): Triple<Double, Double, Double> {
    val max = maxOf(r, g, b)
    val min = minOf(r, g, b)
    val l = (max + min) / 2.0
    if (kotlin.math.abs(max - min) < 1e-12) return Triple(0.0, 0.0, l)
    val delta = max - min
    val s = if (l > 0.5) delta / (2.0 - max - min) else delta / (max + min)
    var h = when {
        kotlin.math.abs(r - max) < 1e-12 -> (g - b) / delta + if (g < b) 6.0 else 0.0
        kotlin.math.abs(g - max) < 1e-12 -> (b - r) / delta + 2.0
        else -> (r - g) / delta + 4.0
    }
    h /= 6.0
    return Triple(h, s, l)
}

private fun ssHslToRgb(hIn: Double, s: Double, l: Double): Triple<Double, Double, Double> {
    var h = hIn - kotlin.math.floor(hIn)
    if (s <= 0.0) return Triple(l, l, l)
    fun hue(p: Double, q: Double, tIn: Double): Double {
        var t = tIn
        if (t < 0) t += 1
        if (t > 1) t -= 1
        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t
        if (t < 1.0 / 2.0) return q
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0
        return p
    }
    val q = if (l < 0.5) l * (1 + s) else l + s - l * s
    val p = 2 * l - q
    return Triple(hue(p, q, h + 1.0 / 3.0), hue(p, q, h), hue(p, q, h - 1.0 / 3.0))
}

fun ssIncludesSubstring(haystack: Any?, needle: Any?): Boolean =
    ssAsString(haystack).contains(ssAsString(needle))

fun ssBeginsWith(value: Any?, prefix: Any?): Boolean = ssAsString(value).startsWith(ssAsString(prefix))

fun ssEndsWith(value: Any?, suffix: Any?): Boolean = ssAsString(value).endsWith(ssAsString(suffix))

/** 1-based collection index, or 0 when missing (Live `indexOf:`). Not Java List.indexOf (-1). */
fun ssIndexOf(collection: Any?, needle: Any?): Int {
    val list = ssCoerceList(collection)
    val want = ssAsString(needle)
    for (i in list.indices) {
        val item = list[i]
        if (item == needle || ssAsString(item) == want) return i + 1
    }
    return 0
}

fun ssIndexOfSubstring(haystack: Any?, needle: Any?): Int {
    val at = ssAsString(haystack).indexOf(ssAsString(needle))
    return if (at < 0) 0 else at + 1
}

fun ssTrim(value: Any?): String = ssAsString(value).trim()

fun ssJsonEscape(value: Any?): String {
    val sb = StringBuilder()
    for (c in ssAsString(value)) {
        when (c) {
            '\\' -> sb.append("\\\\")
            '"' -> sb.append("\\\"")
            '\n' -> sb.append("\\n")
            '\r' -> sb.append("\\r")
            '\t' -> sb.append("\\t")
            else -> sb.append(c)
        }
    }
    return sb.toString()
}

fun ssJsonField(json: Any?, field: Any?): String {
    val text = ssAsString(json)
    val marker = "\"${ssAsString(field)}\":\""
    val start = text.indexOf(marker)
    if (start < 0) return ""
    var i = start + marker.length
    val sb = StringBuilder()
    while (i < text.length) {
        val c = text[i++]
        if (c == '\\' && i < text.length) {
            when (val n = text[i++]) {
                'n' -> sb.append('\n')
                'r' -> sb.append('\r')
                't' -> sb.append('\t')
                '"' -> sb.append('"')
                '\\' -> sb.append('\\')
                else -> sb.append(n)
            }
            continue
        }
        if (c == '"') break
        sb.append(c)
    }
    return sb.toString()
}

fun ssLocalShortTime(value: Any?): String =
    java.time.LocalTime.now().format(java.time.format.DateTimeFormatter.ofLocalizedTime(java.time.format.FormatStyle.SHORT))

fun ssOsEnv(name: Any?): String = System.getenv(ssAsString(name)) ?: ""

fun ssMauiDefaultDevicePlatform(): String {
    val os = (System.getProperty("os.name") ?: "").lowercase()
    return when {
        os.contains("win") -> "WinUI"
        os.contains("mac") -> "MacCatalyst"
        else -> "Android"
    }
}

fun ssCopyFromTo(value: Any?, start: Any?, endInclusive: Any?): String {
    val text = ssAsString(value)
    var from = ssInt(start) - 1
    var to = ssInt(endInclusive)
    if (from < 0) from = 0
    if (to > text.length) to = text.length
    if (to <= from || from >= text.length) return ""
    return text.substring(from, to)
}

fun ssTodayDateString(value: Any?): String = java.time.LocalDate.now().toString()

fun ssHeadingDateString(value: Any?): String =
    java.time.LocalDate.now().format(java.time.format.DateTimeFormatter.ofPattern("EEEE, MMM d", java.util.Locale.US))

fun ssNowUniversalSortableString(value: Any?): String =
    java.time.ZonedDateTime.now(java.time.ZoneOffset.UTC)
        .format(java.time.format.DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss'Z'"))

fun ssAsUppercase(value: Any?): String = ssAsString(value).uppercase()

fun ssOr(lhs: Any?, rhs: Any?): Boolean = ssBool(lhs) || ssBool(ssCallBlock(rhs))

fun ssAnd(lhs: Any?, rhs: Any?): Boolean = ssBool(lhs) && ssBool(ssCallBlock(rhs))

fun ssInject(collection: Any?, initial: Any?, fn: Any?): Any? {
    var acc = initial
    for (item in ssCoerceList(collection))
        acc = ssCallBlock(fn, acc, item)
    return acc
}

/** MAUI GridItemsLayout Span — chunk a flat list into groups of N. */
fun ssInGroupsOf(collection: Any?, groupSize: Any?): List<Any?> {
    val n = maxOf(1, ssInt(groupSize))
    val list = ssCoerceList(collection)
    val groups = mutableListOf<Any?>()
    var i = 0
    while (i < list.size) {
        val group = mutableListOf<Any?>()
        var j = i
        while (j < list.size && j < i + n) {
            group.add(list[j])
            j++
        }
        groups.add(group)
        i += n
    }
    return groups
}

fun ssAdd(lhs: Any?, rhs: Any?): Any {
    if (lhs is Int && rhs is Int) return lhs + rhs
    return ssDouble(lhs) + ssDouble(rhs)
}

fun ssSub(lhs: Any?, rhs: Any?): Any {
    if (lhs is Int && rhs is Int) return lhs - rhs
    return ssDouble(lhs) - ssDouble(rhs)
}

fun ssMul(lhs: Any?, rhs: Any?): Any {
    if (lhs is Int && rhs is Int) return lhs * rhs
    return ssDouble(lhs) * ssDouble(rhs)
}

fun ssDiv(lhs: Any?, rhs: Any?): Any {
    val r = ssDouble(rhs)
    if (r == 0.0) return 0.0
    return ssDouble(lhs) / r
}

fun ssIntDiv(lhs: Any?, rhs: Any?): Any {
    val r = ssDouble(rhs)
    if (r == 0.0) return 0
    if (lhs is Int && rhs is Int) return lhs / rhs
    return kotlin.math.floor(ssDouble(lhs) / r).toInt()
}

fun ssMod(lhs: Any?, rhs: Any?): Any {
    val r = ssDouble(rhs)
    if (r == 0.0) return 0
    if (lhs is Int && rhs is Int) return lhs % rhs
    return ssDouble(lhs) % r
}

fun ssIfNil(value: Any?, nilBlock: Any?): Any? =
    if (value == null) ssCallBlock(nilBlock) else value

fun ssIfNotNil(value: Any?, notNilBlock: Any?): Any? =
    if (value == null) null else ssCallBlock(notNilBlock, value)

fun ssIfNilIfNotNil(value: Any?, nilBlock: Any?, notNilBlock: Any?): Any? =
    if (value == null) ssCallBlock(nilBlock) else ssCallBlock(notNilBlock, value)

fun ssEq(lhs: Any?, rhs: Any?): Boolean {
    if (lhs == null && rhs == null) return true
    if (lhs == null || rhs == null) return false
    if (lhs === rhs) return true
    if (lhs is TalkDSLOption && rhs is TalkDSLOption) {
        if (lhs.isSome != rhs.isSome) return false
        return !lhs.isSome || ssEq(lhs.value, rhs.value)
    }
    if (lhs is TalkDSLResult && rhs is TalkDSLResult) {
        if (lhs.isOk != rhs.isOk) return false
        return if (lhs.isOk) ssEq(lhs.value, rhs.value) else ssEq(lhs.error, rhs.error)
    }
    if (lhs is TalkDSLSymbol && rhs is TalkDSLSymbol) return lhs == rhs
    if (lhs is String && rhs is String) return lhs == rhs
    if (lhs is Int && rhs is Int) return lhs == rhs
    if (lhs is Double && rhs is Double) return lhs == rhs
    if (lhs is Number && rhs is Number) return lhs.toDouble() == rhs.toDouble()
    if (lhs is Boolean && rhs is Boolean) return lhs == rhs
    // Msg data objects / data classes (Standalone / Release)
    if (lhs is TalkDSLMvuMsg && rhs is TalkDSLSymbol) return lhs.msgTag == rhs.name
    if (lhs is TalkDSLSymbol && rhs is TalkDSLMvuMsg) return lhs.name == rhs.msgTag
    if (lhs == rhs) return true
    return ssAsString(lhs) == ssAsString(rhs)
}

fun ssLt(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) < ssDouble(rhs)
fun ssGt(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) > ssDouble(rhs)
fun ssLe(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) <= ssDouble(rhs)
fun ssGe(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) >= ssDouble(rhs)

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?): Any? = when (block) {
    is TalkDSLOption -> if (block.isSome) block.value else null
    is TalkDSLResult -> if (block.isOk) block.value else null
    is Function0<*> -> block.invoke()
    is Function1<*, *> -> (block as Function1<Any?, Any?>).invoke(null)
    else -> block
}

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?, arg: Any?): Any? = when (block) {
    is Function1<*, *> -> (block as Function1<Any?, Any?>).invoke(arg)
    is Function0<*> -> block.invoke()
    else -> block
}

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?, arg1: Any?, arg2: Any?): Any? = when (block) {
    is Function2<*, *, *> -> (block as Function2<Any?, Any?, Any?>).invoke(arg1, arg2)
    is Function1<*, *> -> (block as Function1<Any?, Any?>).invoke(arg1)
    is Function0<*> -> block.invoke()
    else -> block
}

fun ssMatch(subject: Any?, cases: List<Pair<Any?, Any?>>): Any? {
    if (subject is TalkDSLOption) {
        val tag = if (subject.isSome) "some" else "none"
        for ((pattern, branch) in cases) {
            if (pattern is TalkDSLSymbol && pattern.name == tag) {
                return if (subject.isSome) ssCallBlock(branch, subject.value) else ssCallBlock(branch)
            }
        }
    } else if (subject is TalkDSLResult) {
        val tag = if (subject.isOk) "ok" else "error"
        for ((pattern, branch) in cases) {
            if (pattern is TalkDSLSymbol && pattern.name == tag) {
                return if (subject.isOk) ssCallBlock(branch, subject.value) else ssCallBlock(branch, subject.error)
            }
        }
    }
    var wildcard: Any? = null
    for ((pattern, branch) in cases) {
        if (pattern is TalkDSLSymbol && pattern.name == "_") {
            wildcard = branch
            continue
        }
        if (ssEq(subject, pattern)) {
            return ssCallBlock(branch, subject)
        }
    }
    return if (wildcard != null) ssCallBlock(wildcard, subject) else null
}

// =========================================================================
// TalkDSL F#-Style Monads & Computation Expressions
// =========================================================================

class TalkDSLOption private constructor(val isSome: Boolean, val value: Any?) {
    companion object {
        val none: TalkDSLOption = TalkDSLOption(false, null)
        fun some(value: Any?): TalkDSLOption = TalkDSLOption(true, value)
        fun ofNullable(value: Any?): TalkDSLOption = if (value == null) none else some(value)
    }
    override fun toString(): String = if (isSome) "Some(${ssAsString(value)})" else "None"
}

class TalkDSLResult private constructor(val isOk: Boolean, val value: Any?, val error: Any?) {
    companion object {
        fun ok(value: Any?): TalkDSLResult = TalkDSLResult(true, value, null)
        fun error(err: Any?): TalkDSLResult = TalkDSLResult(false, null, err)
    }
    override fun toString(): String = if (isOk) "Ok(${ssAsString(value)})" else "Error(${ssAsString(error)})"
}

open class ComputationBuilder : TalkDSLObject() {
    open fun bindDo(m: Any?, fn: Any?): Any? = ssCallBlock(fn, m)
    open fun `return`(value: Any?): Any? = value
    open fun returnFrom(m: Any?): Any? = m
    open fun zero(): Any? = null
    open fun yield(value: Any?): Any? = `return`(value)
    open fun yieldFrom(m: Any?): Any? = returnFrom(m)
    open fun combineWith(first: Any?, secondBlock: Any?): Any? =
        bindDo(first, { _: Any? -> ssCallBlock(secondBlock) })
    open fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var acc: Any? = zero()
        for (item in ssCoerceList(collection)) {
            acc = combineWith(acc, { ssCallBlock(bodyBlock, item) })
        }
        return acc
    }
    open fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? =
        bindDo(first, { a: Any? -> bindDo(second, { b: Any? -> ssCallBlock(fn, a, b) }) })
}

open class OptionBuilder : ComputationBuilder() {
    companion object { val shared = OptionBuilder() }
    override fun bindDo(m: Any?, fn: Any?): Any? {
        val opt = ssCoerceOption(m)
        return if (opt.isSome) ssCallBlock(fn, opt.value) else TalkDSLOption.none
    }
    override fun `return`(value: Any?): Any? = TalkDSLOption.some(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceOption(m)
    override fun zero(): Any? = TalkDSLOption.none
    override fun combineWith(first: Any?, secondBlock: Any?): Any? {
        val opt = ssCoerceOption(first)
        return if (opt.isSome) opt else ssCallBlock(secondBlock)
    }
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val o1 = ssCoerceOption(first)
        val o2 = ssCoerceOption(second)
        return if (o1.isSome && o2.isSome) ssCallBlock(fn, o1.value, o2.value) else TalkDSLOption.none
    }
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var last: Any? = TalkDSLOption.some(null)
        for (item in ssCoerceList(collection)) {
            val step = ssCallBlock(bodyBlock, item)
            if (step is TalkDSLOption && !step.isSome) return TalkDSLOption.none
            last = step
        }
        return last
    }
}

open class ResultBuilder : ComputationBuilder() {
    companion object { val shared = ResultBuilder() }
    override fun bindDo(m: Any?, fn: Any?): Any? {
        val res = ssCoerceResult(m)
        return if (res.isOk) ssCallBlock(fn, res.value) else res
    }
    override fun `return`(value: Any?): Any? = TalkDSLResult.ok(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceResult(m)
    override fun zero(): Any? = TalkDSLResult.ok(null)
    override fun combineWith(first: Any?, secondBlock: Any?): Any? {
        if (first is TalkDSLResult && !first.isOk) return first
        return ssCallBlock(secondBlock)
    }
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val r1 = ssCoerceResult(first)
        val r2 = ssCoerceResult(second)
        if (!r1.isOk) return r1
        if (!r2.isOk) return r2
        return ssCallBlock(fn, r1.value, r2.value)
    }
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var last: Any? = TalkDSLResult.ok(null)
        for (item in ssCoerceList(collection)) {
            val step = ssCallBlock(bodyBlock, item)
            if (step is TalkDSLResult && !step.isOk) return step
            last = step
        }
        return last
    }
}

open class ListBuilder : ComputationBuilder() {
    companion object { val shared = ListBuilder() }
    override fun bindDo(m: Any?, fn: Any?): Any? = ssFlatMap(m, fn)
    override fun `return`(value: Any?): Any? = listOf<Any?>(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceList(m)
    override fun zero(): Any? = emptyList<Any?>()
    override fun yield(value: Any?): Any? = listOf<Any?>(value)
    override fun yieldFrom(m: Any?): Any? = ssCoerceList(m)
    override fun combineWith(first: Any?, secondBlock: Any?): Any? = ssListConcat(first, ssCallBlock(secondBlock))
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? = ssFlatMap(collection, bodyBlock)
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val acc = mutableListOf<Any?>()
        val list2 = ssCoerceList(second)
        for (a in ssCoerceList(first)) {
            for (b in list2) {
                val mapped = ssCallBlock(fn, a, b)
                if (mapped is List<*>) acc.addAll(mapped)
                else if (mapped != null) acc.add(mapped)
            }
        }
        return acc
    }
}

fun ssCoerceOption(value: Any?): TalkDSLOption = when (value) {
    is TalkDSLOption -> value
    null -> TalkDSLOption.none
    else -> TalkDSLOption.some(value)
}

fun ssCoerceResult(value: Any?): TalkDSLResult = when (value) {
    is TalkDSLResult -> value
    else -> TalkDSLResult.ok(value)
}

fun ssCoerceList(value: Any?): List<Any?> = when (value) {
    is List<*> -> value.toList()
    null -> emptyList()
    else -> listOf(value)
}

fun ssMonadBind(builder: Any?, m: Any?, fn: Any?): Any? =
    if (builder is ComputationBuilder) builder.bindDo(m, fn) else ssCallBlock(fn, m)

fun ssMonadReturn(builder: Any?, value: Any?): Any? =
    if (builder is ComputationBuilder) builder.`return`(value) else value

fun ssMonadReturnFrom(builder: Any?, m: Any?): Any? =
    if (builder is ComputationBuilder) builder.returnFrom(m) else m

fun ssMonadZero(builder: Any?): Any? =
    if (builder is ComputationBuilder) builder.zero() else null

fun ssMonadYield(builder: Any?, value: Any?): Any? =
    if (builder is ComputationBuilder) builder.yield(value) else value

fun ssMonadYieldFrom(builder: Any?, m: Any?): Any? =
    if (builder is ComputationBuilder) builder.yieldFrom(m) else m

fun ssMonadCombine(builder: Any?, first: Any?, secondBlock: Any?): Any? =
    if (builder is ComputationBuilder) builder.combineWith(first, secondBlock) else ssCallBlock(secondBlock)

fun ssMonadFor(builder: Any?, collection: Any?, bodyBlock: Any?): Any? =
    if (builder is ComputationBuilder) builder.forDo(collection, bodyBlock) else null

fun ssMonadMerge(builder: Any?, first: Any?, second: Any?, fn: Any?): Any? =
    if (builder is ComputationBuilder) builder.mergeWithDo(first, second, fn) else ssCallBlock(fn, first, second)

fun ssIsSome(x: Any?): Boolean = (x as? TalkDSLOption)?.isSome ?: false
fun ssIsNone(x: Any?): Boolean = (x as? TalkDSLOption)?.let { !it.isSome } ?: (x == null)
fun ssIsOk(x: Any?): Boolean = (x as? TalkDSLResult)?.isOk ?: false
fun ssIsError(x: Any?): Boolean = (x as? TalkDSLResult)?.let { !it.isOk } ?: false
fun ssErrorValue(x: Any?): Any? = (x as? TalkDSLResult)?.error

fun ssDefaultValue(x: Any?, fallback: Any?): Any? = when (x) {
    is TalkDSLOption -> if (x.isSome) x.value else fallback
    is TalkDSLResult -> if (x.isOk) x.value else fallback
    else -> x ?: fallback
}

fun ssDefaultWith(x: Any?, fn: Any?): Any? = when (x) {
    is TalkDSLOption -> if (x.isSome) x.value else ssCallBlock(fn)
    is TalkDSLResult -> if (x.isOk) x.value else ssCallBlock(fn, x.error)
    else -> x ?: ssCallBlock(fn)
}

fun ssMap(x: Any?, fn: Any?): Any? = when (x) {
    is TalkDSLOption -> if (x.isSome) TalkDSLOption.some(ssCallBlock(fn, x.value)) else TalkDSLOption.none
    is TalkDSLResult -> if (x.isOk) TalkDSLResult.ok(ssCallBlock(fn, x.value)) else x
    is List<*> -> x.map { ssCallBlock(fn, it) }
    else -> x
}

fun ssMapError(x: Any?, fn: Any?): Any? =
    if (x is TalkDSLResult && !x.isOk) TalkDSLResult.error(ssCallBlock(fn, x.error)) else x

fun ssBind(x: Any?, fn: Any?): Any? = when (x) {
    is TalkDSLOption -> if (x.isSome) ssCoerceOption(ssCallBlock(fn, x.value)) else TalkDSLOption.none
    is TalkDSLResult -> if (x.isOk) ssCoerceResult(ssCallBlock(fn, x.value)) else x
    is List<*> -> ssFlatMap(x, fn)
    else -> x
}

fun ssFilter(x: Any?, fn: Any?): Any? = when (x) {
    is TalkDSLOption -> if (x.isSome && ssBool(ssCallBlock(fn, x.value))) x else TalkDSLOption.none
    is List<*> -> x.filter { ssBool(ssCallBlock(fn, it)) }
    else -> x
}

fun ssMatchSomeNone(x: Any?, someFn: Any?, noneFn: Any?): Any? {
    val o = ssCoerceOption(x)
    return if (o.isSome) ssCallBlock(someFn, o.value) else ssCallBlock(noneFn)
}

fun ssMatchOkError(x: Any?, okFn: Any?, errFn: Any?): Any? {
    val r = ssCoerceResult(x)
    return if (r.isOk) ssCallBlock(okFn, r.value) else ssCallBlock(errFn, r.error)
}

fun ssCollect(x: Any?, fn: Any?): List<Any?> = ssCoerceList(x).map { ssCallBlock(fn, it) }
fun ssSelect(x: Any?, fn: Any?): List<Any?> = ssCoerceList(x).filter { ssBool(ssCallBlock(fn, it)) }

fun ssFlatMap(x: Any?, fn: Any?): List<Any?> {
    val acc = mutableListOf<Any?>()
    for (item in ssCoerceList(x)) {
        val mapped = ssCallBlock(fn, item)
        if (mapped is List<*>) acc.addAll(mapped)
        else if (mapped != null) acc.add(mapped)
    }
    return acc
}

fun ssListConcat(first: Any?, second: Any?): List<Any?> {
    val acc = ssCoerceList(first).toMutableList()
    if (second is List<*>) acc.addAll(second)
    else if (second != null) acc.add(second)
    return acc
}

object NativeAotBridge {
    fun calculateTax(amount: Any?, taxRate: Any?): Double {
        val raw = ssDouble(amount) * (1.0 + ssDouble(taxRate))
        return kotlin.math.round(raw * 100.0) / 100.0
    }
}

object AndroidKeystoreVault {
    fun sealSecret(plainText: Any?, keySeed: Any?): String {
        return "sealed:${ssAsString(plainText)}:${ssAsString(keySeed)}"
    }
}
""");

        if (includeFallbackOfflineSyncEngine)
        {
            sb.AppendLine("""
open class OfflineSyncEngine(val endpointUrl: String = "https://api.example.com") {
    open fun enqueueRecord(entityId: String, payloadJson: String): String {
        return "QUEUED[$entityId] -> $endpointUrl ($payloadJson)"
    }
}
""");
        }
        else
        {
            sb.AppendLine();
        }
    }

    // -------------------------------------------------------------------------
    // Smalltalk-to-Kotlin Method Body & Expression Transpiler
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
        private readonly string _className;
        private readonly string _selector;
        private readonly string _sourceFile;
        private readonly int _startLine;
        private readonly string _body;
        private readonly NativeEmissionMode _mode;
        private readonly IReadOnlyList<string>? _releaseMessages;
        private readonly StandaloneMvuAnalyzer.AppShape? _standaloneShape;
        private readonly int _standaloneAppCount;
        private readonly HashSet<string>? _payloadMessageNames;
        private readonly HashSet<string> _modelTypedLocals = new(StringComparer.Ordinal);
        private int _initDictDepth;
        private int _tempCounter;

        public MethodBodyTranspiler(
            SelectorMapper mapper,
            HashSet<string> workspaceClasses,
            HashSet<string> ivars,
            HashSet<string> paramsSet,
            HashSet<string> localsSet,
            string className,
            string selector,
            string sourceFile,
            int startLine,
            string body,
            NativeEmissionMode mode = NativeEmissionMode.Existing,
            IReadOnlyList<string>? releaseMessages = null,
            StandaloneMvuAnalyzer.AppShape? standaloneShape = null,
            HashSet<string>? payloadMessageNames = null,
            int standaloneAppCount = 0)
        {
            _mapper = mapper;
            _workspaceClasses = workspaceClasses;
            _ivars = ivars;
            _params = paramsSet;
            _locals = new HashSet<string>(localsSet, StringComparer.Ordinal);
            _className = className;
            _selector = selector;
            _sourceFile = sourceFile;
            _startLine = startLine;
            _body = body;
            _mode = mode;
            _releaseMessages = releaseMessages;
            _standaloneShape = standaloneShape;
            _standaloneAppCount = standaloneAppCount;
            _payloadMessageNames = payloadMessageNames;
            if (standaloneShape is not null && paramsSet.Contains("model"))
                _modelTypedLocals.Add("model");
        }

        private int HaltSourceLine()
        {
            var idx = _body.IndexOf("self halt", StringComparison.Ordinal);
            if (idx < 0) return Math.Max(1, _startLine);
            var lineOffset = 0;
            for (int i = 0; i < idx; i++)
                if (_body[i] == '\n') lineOffset++;
            return Math.Max(1, _startLine) + lineOffset + 1;
        }

        public List<string> Transpile(string body, IReadOnlyList<string> headerTemps)
        {
            var lines = new List<string>();
            var declared = new HashSet<string>(StringComparer.Ordinal);

            foreach (var tmp in headerTemps)
            {
                if (declared.Add(tmp))
                    lines.Add($"var {EscapeKotlinIdent(tmp)}: Any? = null");
            }

            var cleaned = StripCommentsAndPragmas(body);
            cleaned = ExtractInlineTemporaries(cleaned, declared, lines);
            cleaned = ComputationExpressionDesugarer.Desugar(cleaned);

            var statements = SplitStatements(cleaned);
            if (statements.Count == 0)
            {
                if (!EmissionModeHelpers.IsPureNative(_mode))
                    lines.Add("return null");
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

            // Always keep an explicit fallthrough / `^ nil` return. PureNative used to strip a
            // trailing `return null`, which deleted real `^ nil` and broke Kotlin ("Missing return").
            if (!endsWithReturn)
                lines.Add("return null");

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
            // Emit native Kotlin `if` so non-local `^` returns inside the block work cleanly!
            if (TryTranspileConditionalStatement(stmt, allowNonLocalReturn: !isLast, useReturnKeyword: true, out var condLines, out _))
            {
                if (isLast && condLines.Any(l => l.TrimStart().StartsWith("return ", StringComparison.Ordinal)))
                    guaranteedReturn = true;
                return condLines;
            }

            // Assignment (`x := expr`)
            var assignIdx = FindTopLevelAssign(stmt);
            if (assignIdx > 0)
            {
                var varName = stmt[..assignIdx].Trim();
                var rhsRaw = stmt[(assignIdx + 2)..].Trim();
                var rhsExpr = TranspileExpression(rhsRaw);

                TrackInferredType(varName, rhsRaw);
                TrackStandaloneModelLocal(varName, rhsExpr);

                var target = IsInstanceVar(varName)
                    ? $"this.{EscapeKotlinIdent(varName)}"
                    : EscapeKotlinIdent(varName);

                var res = new List<string> { $"{target} = {rhsExpr}" };
                if (isLast)
                {
                    res.Add($"return {target}");
                    guaranteedReturn = true;
                }
                return res;
            }

            var kotlinExpr = TranspileExpression(stmt);
            if (isLast)
            {
                guaranteedReturn = true;
                return new List<string> { $"return {kotlinExpr}" };
            }
            return new List<string> { kotlinExpr };
        }

        private void TrackInferredType(string varName, string rhsRaw)
        {
            var m = Regex.Match(rhsRaw, @"^([A-Z][A-Za-z0-9_]*)\s+new$");
            if (m.Success)
                _varTypes[varName] = m.Groups[1].Value;
        }

        private void TrackStandaloneModelLocal(string varName, string rhsKotlin)
        {
            if (_standaloneShape is null || string.IsNullOrWhiteSpace(varName))
                return;
            var modelType = StandaloneMvuAnalyzer.ModelTypeName(_className);
            if (rhsKotlin.Contains(modelType, StringComparison.Ordinal)
                || rhsKotlin.Contains(".copy(", StringComparison.Ordinal)
                    && (_modelTypedLocals.Contains(ExtractCopyRoot(rhsKotlin))
                        || rhsKotlin.Contains("model", StringComparison.Ordinal)))
            {
                _modelTypedLocals.Add(varName);
            }
        }

        private static string ExtractCopyRoot(string kotlin)
        {
            var idx = kotlin.IndexOf(".copy(", StringComparison.Ordinal);
            if (idx <= 0) return "";
            var root = kotlin[..idx].Trim();
            if (root.StartsWith('(') && root.EndsWith(')'))
                root = root[1..^1].Trim();
            // "(model as Foo)" → skip; bare "m" kept
            if (root.StartsWith("model ", StringComparison.Ordinal) || root == "model")
                return "model";
            var asIdx = root.LastIndexOf(" as ", StringComparison.Ordinal);
            if (asIdx > 0)
                root = root[..asIdx].Trim().TrimStart('(');
            return root;
        }

        private bool IsBlockParam(string name)
            => _blockParamDepth.TryGetValue(name, out var d) && d > 0;

        private bool IsInstanceVar(string name)
            => _ivars.Contains(name) && !_locals.Contains(name) && !_params.Contains(name) && !IsBlockParam(name);

        private bool IsLocallyBound(string name)
            => _locals.Contains(name) || _params.Contains(name) || _ivars.Contains(name) || IsBlockParam(name);

        private string StandaloneBoolCond(string condExpr)
        {
            if (!EmissionModeHelpers.IsStandalone(_mode))
                return $"ssBool({condExpr})";
            // msg == Msg.Foo is already Boolean — skip ssBool wrap.
            if (condExpr.Contains(" == ", StringComparison.Ordinal)
                || condExpr.Contains(" != ", StringComparison.Ordinal)
                || condExpr is "true" or "false")
                return condExpr;
            return $"ssBool({condExpr})";
        }

        private static string? TryStandaloneFieldName(string kotlinArg)
        {
            var m = Regex.Match(kotlinArg, @"^TalkDSLSymbol\(""([A-Za-z_][A-Za-z0-9_]*)""\)$");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string? TryStandaloneFieldNameFromRaw(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var t = raw.Trim();
            if (t.StartsWith('#') && Regex.IsMatch(t, @"^#[A-Za-z_][A-Za-z0-9_]*$"))
                return t[1..];
            return null;
        }

        private bool IsStandaloneModelReceiver(string recvTrim, string recvKotlin)
        {
            if (_standaloneShape is null) return false;
            if (recvTrim == "model" || recvKotlin == "model") return true;
            if (_modelTypedLocals.Contains(recvTrim) || _modelTypedLocals.Contains(recvKotlin))
                return true;
            var modelType = StandaloneMvuAnalyzer.ModelTypeName(_className);
            if (recvKotlin.Contains(modelType, StringComparison.Ordinal)) return true;
            if (recvKotlin.Contains(".copy(", StringComparison.Ordinal)
                && (recvKotlin.Contains("model", StringComparison.Ordinal)
                    || _modelTypedLocals.Any(l => recvKotlin.Contains(l, StringComparison.Ordinal))))
                return true;
            return false;
        }

        private string CastModel(string recvKotlin)
        {
            if (_standaloneShape is null) return recvKotlin;
            var modelType = StandaloneMvuAnalyzer.ModelTypeName(_className);
            if (recvKotlin == "model")
                return $"(model as {modelType})";
            if (_modelTypedLocals.Contains(recvKotlin))
                return $"({recvKotlin} as {modelType})";
            return recvKotlin;
        }

        private bool TryTranspileConditionalStatement(
            string stmt,
            bool allowNonLocalReturn,
            bool useReturnKeyword,
            out List<string> lines,
            out bool nestedEarlyReturn)
        {
            lines = new List<string>();
            nestedEarlyReturn = false;
            if (FindTopLevelAssign(stmt) > 0) return false;
            var kwParts = SplitKeywordMessage(stmt);
            if (kwParts is null) return false;

            var (receiverRaw, selector, argRaws) = kwParts.Value;
            if (selector is not ("ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:"))
                return false;

            var condExpr = TranspileExpression(receiverRaw);

            if (selector == "ifTrue:" && IsBracketBlock(argRaws[0]))
            {
                lines.Add($"if ({StandaloneBoolCond(condExpr)}) {{");
                foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn, useReturnKeyword, out var early))
                {
                    if (early) nestedEarlyReturn = true;
                    lines.Add("    " + inner);
                }
                lines.Add("}");
                return true;
            }

            if (selector == "ifFalse:" && IsBracketBlock(argRaws[0]))
            {
                lines.Add($"if (!({StandaloneBoolCond(condExpr)})) {{");
                foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn, useReturnKeyword, out var early))
                {
                    if (early) nestedEarlyReturn = true;
                    lines.Add("    " + inner);
                }
                lines.Add("}");
                return true;
            }

            if (selector == "ifTrue:ifFalse:" && IsBracketBlock(argRaws[0]) && IsBracketBlock(argRaws[1]))
            {
                lines.Add($"if ({StandaloneBoolCond(condExpr)}) {{");
                foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn, useReturnKeyword, out var early))
                {
                    if (early) nestedEarlyReturn = true;
                    lines.Add("    " + inner);
                }
                lines.Add("} else {");
                foreach (var inner in TranspileBlockStatements(argRaws[1], allowNonLocalReturn, useReturnKeyword, out var early))
                {
                    if (early) nestedEarlyReturn = true;
                    lines.Add("    " + inner);
                }
                lines.Add("}");
                return true;
            }

            return false;
        }

        private List<string> TranspileBlockStatements(
            string bracketedBlock,
            bool allowNonLocalReturn,
            bool useReturnKeyword,
            out bool hasEarlyReturn)
        {
            hasEarlyReturn = false;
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
                    // Even `ifFalse: [ ^ model ]` (caret is last in the inner block) is an early
                    // return from the enclosing match: arm — lambdas cannot express that.
                    hasEarlyReturn = true;
                    var expr = TranspileExpression(s[1..].Trim());
                    if (useReturnKeyword)
                        result.Add($"return {expr}");
                    else if (isLast)
                        result.Add(expr);
                    else
                        result.Add($"return {expr}");
                }
                else if (TryTranspileConditionalStatement(s, allowNonLocalReturn: !isLast, useReturnKeyword, out var nested, out var nestedEarly))
                {
                    if (nestedEarly || nested.Any(l => l.TrimStart().StartsWith("return ", StringComparison.Ordinal)))
                        hasEarlyReturn = true;
                    result.AddRange(nested);
                }
                else
                {
                    var assignIdx = FindTopLevelAssign(s);
                    if (assignIdx > 0)
                    {
                        var v = s[..assignIdx].Trim();
                        var rhsRaw = s[(assignIdx + 2)..].Trim();
                        var r = TranspileExpression(rhsRaw);
                        TrackInferredType(v, rhsRaw);
                        TrackStandaloneModelLocal(v, r);
                        var target = IsInstanceVar(v) ? $"this.{EscapeKotlinIdent(v)}" : EscapeKotlinIdent(v);
                        result.Add($"{target} = {r}");
                        if (!allowNonLocalReturn && isLast)
                            result.Add(useReturnKeyword ? $"return {target}" : target);
                    }
                    else
                    {
                        var e = TranspileExpression(s);
                        if (!allowNonLocalReturn && isLast)
                            result.Add(useReturnKeyword ? $"return {e}" : e);
                        else
                            result.Add(e);
                    }
                }
            }

            if (!allowNonLocalReturn && result.Count == 0)
                result.Add(useReturnKeyword ? "return null" : "null");

            return result;
        }

        private string TranspileExpression(string raw)
        {
            var expr = raw.Trim();
            if (string.IsNullOrEmpty(expr)) return "null";

            // Strip outer matching parentheses
            while (expr.StartsWith('(') && expr.EndsWith(')') && IsSingleBalancedGroup(expr, '(', ')'))
                expr = expr[1..^1].Trim();

            // Cascade (`receiver msg1; msg2; yourself`)
            var cascadeParts = SplitTopLevel(expr, ';');
            if (cascadeParts.Count > 1)
                return TranspileCascade(cascadeParts);

            // Dictionary literal `#{ ... }`
            if (expr.StartsWith("#{") && expr.EndsWith('}') && IsSingleBalancedGroup(expr[1..], '{', '}'))
            {
                var inner = expr[2..^1];
                if (EmissionModeHelpers.ShouldEmitTypedMvu(_mode))
                {
                    var payloadMsg = StandaloneKotlinEmit.TryEmitPayloadMsg(inner, TranspileExpression);
                    if (payloadMsg is not null)
                        return payloadMsg;

                    if (_selector == "init" && _standaloneShape is not null && _initDictDepth == 0)
                    {
                        var modelCtor = TryTranspileInitModelDict(inner);
                        if (modelCtor is not null)
                            return modelCtor;
                    }
                }
                _initDictDepth++;
                try
                {
                    return $"ssDict({TranspileAssociationList(inner)})";
                }
                finally
                {
                    _initDictDepth--;
                }
            }

            // Array literal `#( ... )`
            if (expr.StartsWith("#(") && expr.EndsWith(')') && IsSingleBalancedGroup(expr[1..], '(', ')'))
                return TranspileArrayLiteral(expr[2..^1]);

            // Block literal `[ ... ]`
            if (IsBracketBlock(expr))
                return TranspileBlockLiteral(expr);

            // String literal `'...'`
            if (IsSingleStringLiteral(expr))
                return EscapeKotlinString(UnescapeSmalltalkString(expr[1..^1]));

            // Symbol literal `#foo`
            if (expr.StartsWith('#') && Regex.IsMatch(expr, @"^#[A-Za-z0-9_]+$"))
            {
                var symbol = expr[1..];
                if (EmissionModeHelpers.ShouldEmitReleaseMessages(_mode)
                    && ReleaseMessageCatalog.Contains(_releaseMessages, symbol)
                    && !(_payloadMessageNames?.Contains(symbol) ?? false))
                    return $"Msg.{ReleaseMessageCatalog.Pascal(symbol)}";
                return $"TalkDSLSymbol({EscapeKotlinString(symbol)})";
            }

            // Quoted symbol literal `#'api-key'`
            if (expr.Length > 3 && expr[0] == '#' && IsSingleStringLiteral(expr[1..]))
                return $"TalkDSLSymbol({EscapeKotlinString(UnescapeSmalltalkString(expr[2..^1]))})";

            // Numeric literal
            if (int.TryParse(expr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
                return intVal.ToString(CultureInfo.InvariantCulture);
            if (double.TryParse(expr, NumberStyles.Float, CultureInfo.InvariantCulture, out var dblVal))
            {
                var dblText = dblVal.ToString(CultureInfo.InvariantCulture);
                if (expr.Contains('.') && !dblText.Contains('.') && !dblText.Contains('E') && !dblText.Contains('e'))
                    dblText += ".0";
                return dblText;
            }

            // Primitive literals & identifiers
            if (expr == "nil") return "null";
            if (expr == "self") return "this";
            if (expr is "true" or "false" or "super") return expr;

            if (Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                if (!IsLocallyBound(expr) && !_workspaceClasses.Contains(expr))
                {
                    if (expr is "option" or "maybe") return "OptionBuilder.shared";
                    if (expr == "result") return "ResultBuilder.shared";
                    if (expr is "list" or "seq") return "ListBuilder.shared";
                }
                if (!IsLocallyBound(expr) && _workspaceClasses.Contains(expr))
                    return $"TalkDSLClassRef({EscapeKotlinString(expr)}) {{ {EscapeKotlinIdent(expr)}() }}";
                return IsInstanceVar(expr) ? $"this.{EscapeKotlinIdent(expr)}" : EscapeKotlinIdent(expr);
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
                if (EmissionModeHelpers.IsStandalone(_mode)
                    && (left.StartsWith("Msg.", StringComparison.Ordinal)
                        || right.StartsWith("Msg.", StringComparison.Ordinal)))
                {
                    return op switch
                    {
                        "==" or "=" => $"{left} == {right}",
                        "~=" or "!=" => $"{left} != {right}",
                        _ => $"ssEq({left}, {right})"
                    };
                }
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

            return EscapeKotlinIdent(expr);
        }

        private string TranspileCascade(List<string> parts)
        {
            var first = parts[0].Trim();
            var (recvRaw, firstMsg) = SplitCascadeReceiverAndFirstMessage(first);
            var recvKotlin = TranspileExpression(recvRaw);
            var widgetCascade = IsWidgetNewReceiver(recvRaw);
            var tmp = $"_r{++_tempCounter}";

            var stmts = new List<string> { $"val {tmp}: Any? = {recvKotlin}" };

            void EmitCascadeMsg(string msg, bool isLast)
            {
                var m = msg.Trim();
                if (m == "yourself")
                {
                    if (isLast) stmts.Add(tmp);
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

                stmts.Add(call);
            }

            if (!string.IsNullOrWhiteSpace(firstMsg))
                EmitCascadeMsg(firstMsg, isLast: false);

            for (int i = 1; i < parts.Count; i++)
                EmitCascadeMsg(parts[i], isLast: i == parts.Count - 1);

            return $"run {{ {string.Join("; ", stmts)} }}";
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

        private string TranspileUnarySend(string rawReceiver, string kotlinReceiver, string selector)
        {
            if (selector == "yourself")
                return kotlinReceiver;

            if (selector == "new")
            {
                if (BuiltInClassCatalog.IsWidgetClass(rawReceiver))
                    return $"TalkDSLWidget({EscapeKotlinString(rawReceiver)})";
                if (rawReceiver == "OfflineSyncEngine")
                    return "OfflineSyncEngine(\"https://api.example.com\")";
                if (!string.IsNullOrEmpty(rawReceiver) && char.IsUpper(rawReceiver[0]))
                    return $"{rawReceiver}()";
            }

            if (rawReceiver == "Option" && selector == "none")
                return "TalkDSLOption.none";
            if (rawReceiver == "Cmd" && selector == "none")
                return "TalkDSLCmd.None";
            if (rawReceiver == "Sub" && selector == "none")
                return "TalkDSLSub.None";

            if (selector == "size") return $"ssSize({kotlinReceiver})";
            if (selector == "isEmpty") return $"ssIsEmpty({kotlinReceiver})";
            if (selector == "isNil") return $"({kotlinReceiver} == null)";
            if (selector == "notNil") return $"({kotlinReceiver} != null)";
            if (selector == "asString") return $"ssAsString({kotlinReceiver})";
            if (selector == "asCurrency") return $"ssAsCurrency({kotlinReceiver})";
            if (selector == "tryParseFloat") return $"ssTryParseFloat({kotlinReceiver})";
            if (selector == "searchMauiProperties") return $"ssSearchMauiProperties({kotlinReceiver})";
            if (selector == "asFixed1") return $"ssAsFixed1({kotlinReceiver})";
            if (selector == "asFixed2") return $"ssAsFixed2({kotlinReceiver})";
            if (selector == "asFixed4") return $"ssAsFixed4({kotlinReceiver})";
            if (selector == "asScientific7") return $"ssAsScientific7({kotlinReceiver})";
            if (selector == "asGrouped0") return $"ssAsGrouped0({kotlinReceiver})";
            if (selector == "asTimeSpanC") return $"ssAsTimeSpanC({kotlinReceiver})";
            if (selector == "asCheckInTime") return $"ssAsCheckInTime({kotlinReceiver})";
            if (selector == "asServiceIcon") return $"ssAsServiceIcon({kotlinReceiver})";
            if (selector == "asIntToBool") return $"ssAsIntToBool({kotlinReceiver})";
            if (selector == "asHex2") return $"ssAsHex2({kotlinReceiver})";
            if (selector == "hslHue") return $"ssHslHue({kotlinReceiver})";
            if (selector == "hslSaturation") return $"ssHslSaturation({kotlinReceiver})";
            if (selector == "hslLuminosity") return $"ssHslLuminosity({kotlinReceiver})";
            if (selector == "rgbRed") return $"ssRgbRed({kotlinReceiver})";
            if (selector == "rgbGreen") return $"ssRgbGreen({kotlinReceiver})";
            if (selector == "rgbBlue") return $"ssRgbBlue({kotlinReceiver})";
            if (selector == "nearestColorName") return $"ssNearestColorName({kotlinReceiver})";
            if (selector == "asPercent0") return $"ssAsPercent0({kotlinReceiver})";
            if (selector == "mauiAnimals") return "ssMauiAnimals()";
            if (selector == "mauiNamedColors") return "ssMauiNamedColors()";
            if (selector == "mauiNamedColorCatalog") return "ssMauiNamedColorCatalog()";
            if (selector == "currentUiCultureNativeName") return $"ssCurrentUiCultureNativeName({kotlinReceiver})";
            if (selector == "currentUiLanguage") return $"ssCurrentUiLanguage({kotlinReceiver})";
            if (selector == "currentPlatform") return $"ssCurrentPlatform({kotlinReceiver})";
            if (selector == "currentIdiom") return $"ssCurrentIdiom({kotlinReceiver})";
            if (selector == "nowDateTimeDisplay") return $"ssNowDateTimeDisplay({kotlinReceiver})";
            if (selector == "nowDateTimeTicks") return $"ssNowDateTimeTicks({kotlinReceiver})";
            if (selector == "nowUnixSeconds") return $"ssNowUnixSeconds({kotlinReceiver})";
            if (selector == "parseJson") return $"ssParseJson({kotlinReceiver})";
            if (selector == "isNullOrEmpty") return $"(({kotlinReceiver})?.toString().isNullOrEmpty())";
            if (selector == "isNullOrWhiteSpace") return $"(({kotlinReceiver})?.toString().isNullOrBlank())";
            if (selector == "nowMonthName") return $"ssNowMonthName({kotlinReceiver})";
            if (selector == "nowLongDate") return $"ssNowLongDate({kotlinReceiver})";
            if (selector == "mauiTabbedNamedColors") return "ssMauiTabbedNamedColors()";
            if (selector == "asLowercase") return $"ssAsLowercase({kotlinReceiver})";
            // Numeric unaries the interpreter answers natively (Screen width rounded, …).
            if (selector is "rounded" or "truncated" or "floor" or "ceiling" or "abs" or "negated" or "sqrt")
                return $"ssNum{char.ToUpperInvariant(selector[0])}{selector[1..]}({kotlinReceiver})";
            if (selector == "not") return $"ssNot({kotlinReceiver})";
            if (selector == "asUppercase") return $"ssAsUppercase({kotlinReceiver})";
            if (selector is "trim" or "trimmed") return $"ssTrim({kotlinReceiver})";
            if (selector == "jsonEscape") return $"ssJsonEscape({kotlinReceiver})";
            if (selector == "localShortTime") return $"ssLocalShortTime({kotlinReceiver})";
            if (selector == "mauiDefaultDevicePlatform") return "ssMauiDefaultDevicePlatform()";
            if (selector == "todayDateString") return $"ssTodayDateString({kotlinReceiver})";
            if (selector == "headingDateString") return $"ssHeadingDateString({kotlinReceiver})";
            if (selector == "nowUniversalSortableString") return $"ssNowUniversalSortableString({kotlinReceiver})";
            if (selector == "asInteger") return $"ssInt({kotlinReceiver})";
            if (selector == "asNumber") return $"ssDouble({kotlinReceiver})";
            if (selector == "bugTimerNextSecond") return $"ssBugTimerNextSecond({kotlinReceiver})";
            if (selector == "value") return $"ssCallBlock({kotlinReceiver})";
            if (selector == "cancel") return $"ssTaskCancel({kotlinReceiver})";
            if (selector == "await") return $"ssTaskAwait({kotlinReceiver})";
            if (selector == "isSome") return $"ssIsSome({kotlinReceiver})";
            if (selector == "isNone") return $"ssIsNone({kotlinReceiver})";
            if (selector == "isOk") return $"ssIsOk({kotlinReceiver})";
            if (selector == "isError") return $"ssIsError({kotlinReceiver})";
            if (selector == "error") return $"ssErrorValue({kotlinReceiver})";
            if (selector == "zero" && rawReceiver != "super") return $"ssMonadZero({kotlinReceiver})";
            if (WidgetFlagSelectors.Contains(selector) || St2Native.Core.Workspace.BuiltInClassCatalog.IsWidgetFlag(selector) || St2Native.Core.Workspace.WidgetPropertyMethods.IsFlag(selector))
                return $"ssWidgetFlag({kotlinReceiver}, {EscapeKotlinString(selector)})";

            if (rawReceiver == "Screen")
            {
                return selector switch
                {
                    "width" => "TalkDSLScreen.width",
                    "height" => "TalkDSLScreen.height",
                    "orientation" => "TalkDSLSymbol(TalkDSLScreen.orientation)",
                    "sizeClass" => "TalkDSLSymbol(TalkDSLScreen.sizeClass)",
                    "platform" => "TalkDSLScreen.platform",
                    _ => "null"
                };
            }

            if (rawReceiver == "Transcript" && selector == "cr")
                return "run { println(); null }";

            if (selector is "halt" or "inspect")
            {
                if (!EmissionModeHelpers.ShouldEmitInspectorHooks(_mode))
                    return kotlinReceiver;
                var line = HaltSourceLine();
                var location = EscapeKotlinString($"{_className}>>{_selector}");
                var file = EscapeKotlinString(string.IsNullOrEmpty(_sourceFile) ? "unknown.st" : _sourceFile);
                return $"run {{ TalkDSLDevInspector.halt({location}, {file}, {line}); {kotlinReceiver} }}";
            }

            var mappedName = EscapeKotlinIdent(ToCamelCase(selector));
            return EmitDirectOrLegacySend(rawReceiver, kotlinReceiver, mappedName, Array.Empty<string>());
        }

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
            var recvKotlin = receiverAlreadyTranspiled ? recvTrim : TranspileExpression(recvTrim);

            // Pattern matching (`msg match: #{ ... }`)
            if (selector == "match:" && argRaws.Count == 1)
            {
                var argTrim = argRaws[0].Trim();
                if (argTrim.StartsWith("#{") && argTrim.EndsWith('}'))
                    return $"ssMatch({recvKotlin}, {TranspileAssociationList(argTrim[2..^1])})";
            }

            var kotlinArgs = argRaws.Select(TranspileExpression).ToList();

            // Slider/Stepper/DatePicker value: is a widget prop. Block value: stays a call
            // unless this cascade is `Widget new`.
            if (forceWidgetProps
                && kotlinArgs.Count == 1
                && (WidgetPropSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetProp(selector) || St2Native.Core.Workspace.WidgetPropertyMethods.IsProp(selector))
                && recvTrim is not "self" and not "super")
                return $"ssWidgetProp({recvKotlin}, {EscapeKotlinString(selector.TrimEnd(':'))}, {kotlinArgs[0]})";

            // Built-in Option & Result constructors
            if (recvTrim == "Option" && selector == "some:" && kotlinArgs.Count == 1)
                return $"TalkDSLOption.some({kotlinArgs[0]})";
            if (recvTrim == "Option" && selector == "ofNullable:" && kotlinArgs.Count == 1)
                return $"TalkDSLOption.ofNullable({kotlinArgs[0]})";
            if (recvTrim == "Result" && selector == "ok:" && kotlinArgs.Count == 1)
                return $"TalkDSLResult.ok({kotlinArgs[0]})";
            if (recvTrim == "Result" && selector == "error:" && kotlinArgs.Count == 1)
                return $"TalkDSLResult.error({kotlinArgs[0]})";

            // Built-in Async Task, Http, and MVU Cmd constructors & combinators
            if (recvTrim == "Task" && selector == "run:" && kotlinArgs.Count == 1)
                return $"TalkDSLTask.run({kotlinArgs[0]})";
            if (recvTrim == "Task" && selector == "delay:" && kotlinArgs.Count == 1)
                return $"TalkDSLTask.delay({kotlinArgs[0]})";
            if (recvTrim == "Task" && selector == "resolved:" && kotlinArgs.Count == 1)
                return $"TalkDSLTask.resolved({kotlinArgs[0]})";
            if (recvTrim == "Task" && selector == "rejected:" && kotlinArgs.Count == 1)
                return $"TalkDSLTask.rejected({kotlinArgs[0]})";
            if (recvTrim == "Task" && selector == "all:" && kotlinArgs.Count == 1)
                return $"TalkDSLTask.all({kotlinArgs[0]})";
            if (recvTrim == "Launcher" && selector == "openUrl:" && kotlinArgs.Count == 1)
                return $"TalkDSLLauncher.openUrl({kotlinArgs[0]})";
            if (recvTrim == "Http" && selector == "get:" && kotlinArgs.Count == 1)
                return $"TalkDSLHttp.get({kotlinArgs[0]})";
            if (recvTrim == "Http" && selector == "getBytes:" && kotlinArgs.Count == 1)
                return $"TalkDSLHttp.getBytes({kotlinArgs[0]})";
            if (recvTrim == "Http" && selector == "post:headers:body:" && kotlinArgs.Count == 3)
                return $"TalkDSLHttp.post({kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";
            if (recvTrim == "Os" && selector == "env:" && kotlinArgs.Count == 1)
                return $"ssOsEnv({kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector is "ofMsg:" or "dispatch:" && kotlinArgs.Count == 1)
                return $"TalkDSLCmd.ofMsg({kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector is "delay:msg:" or "delay:dispatch:" && kotlinArgs.Count == 2)
                return $"TalkDSLCmd.delay({kotlinArgs[0]}, {kotlinArgs[1]})";
            if (recvTrim == "Cmd" && selector == "delay:key:msg:" && kotlinArgs.Count == 3)
                return $"TalkDSLCmd.delay({kotlinArgs[0]}, {kotlinArgs[2]}, {kotlinArgs[1]})";
            if (recvTrim == "Cmd" && selector == "key:delay:dispatch:" && kotlinArgs.Count == 3)
                return $"TalkDSLCmd.delay({kotlinArgs[1]}, {kotlinArgs[2]}, {kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector == "run:onSuccess:onError:" && kotlinArgs.Count == 3)
                return $"TalkDSLCmd.run({kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";
            if (recvTrim == "Cmd" && selector == "key:run:onSuccess:onError:" && kotlinArgs.Count == 4)
                return $"TalkDSLCmd.run({kotlinArgs[1]}, {kotlinArgs[2]}, {kotlinArgs[3]}, {kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector == "batch:" && kotlinArgs.Count == 1)
                return $"TalkDSLCmd.batch({kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector == "cancel:" && kotlinArgs.Count == 1)
                return $"TalkDSLCmd.cancel({kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector == "animate:" && kotlinArgs.Count == 1)
                return $"TalkDSLCmd.animate({kotlinArgs[0]})";
            if (recvTrim == "Cmd" && selector == "swipe:to:" && kotlinArgs.Count == 2)
                return $"TalkDSLCmd.swipe({kotlinArgs[0]}, {kotlinArgs[1]})";
            if (recvTrim == "Sub" && selector == "batch:" && kotlinArgs.Count == 1)
                return $"TalkDSLSub.batch({kotlinArgs[0]})";
            if (recvTrim == "Sub" && selector == "key:every:dispatch:" && kotlinArgs.Count == 3)
                return $"TalkDSLSub.every({kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";
            if (selector == "withCmd:" && kotlinArgs.Count == 1)
                return $"ssWithCmd({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "then:" && kotlinArgs.Count == 1)
                return $"ssTaskThen({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "catch:" && kotlinArgs.Count == 1)
                return $"ssTaskCatch({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "finally:" && kotlinArgs.Count == 1)
                return $"ssTaskFinally({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "toCmdOnSuccess:onError:" && kotlinArgs.Count == 2)
                return $"ssTaskToCmd({recvKotlin}, null, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "toCmdKey:onSuccess:onError:" && kotlinArgs.Count == 3)
                return $"ssTaskToCmd({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";

            // Standalone typed Model / Msg access
            if (EmissionModeHelpers.ShouldEmitTypedMvu(_mode))
            {
                // Prefer raw Smalltalk symbol so payload keys (#value/#payload) are not
                // rewritten to Msg.Value when that name is also a message.
                if (selector == "at:" && argRaws.Count == 1
                    && (recvTrim == "msg" || recvKotlin == "msg"))
                {
                    var rawKey = argRaws[0].Trim();
                    if (rawKey.StartsWith('#') && Regex.IsMatch(rawKey, @"^#[A-Za-z_][A-Za-z0-9_]*$"))
                        return $"ssMsgAt({recvKotlin}, TalkDSLSymbol({EscapeKotlinString(rawKey[1..])}))";
                }

                // A nav shell passes its Model into a nested page view:/update:.
                // Hard casts to the page Model crash; ssAt reads every generated Model.
                if (_standaloneAppCount <= 1 && kotlinArgs.Count >= 1)
                {
                    var fieldSym = TryStandaloneFieldName(kotlinArgs[0])
                        ?? TryStandaloneFieldNameFromRaw(argRaws.Count > 0 ? argRaws[0] : null);
                    if (fieldSym is not null)
                    {
                        if (selector == "at:" && kotlinArgs.Count == 1
                            && IsStandaloneModelReceiver(recvTrim, recvKotlin))
                            return $"{CastModel(recvKotlin)}.{fieldSym}";
                        if (selector == "at:putImmutable:" && kotlinArgs.Count == 2
                            && IsStandaloneModelReceiver(recvTrim, recvKotlin))
                            return $"{CastModel(recvKotlin)}.copy({fieldSym} = {kotlinArgs[1]})";
                    }
                }
            }

            // Built-in collection & block messages
            if (selector == "at:" && kotlinArgs.Count == 1)
                return $"ssAt({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "at:put:" && kotlinArgs.Count == 2)
                return $"ssAtPut({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "at:putImmutable:" && kotlinArgs.Count == 2)
                return $"ssAtPutImmutable({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "addImmutable:" && kotlinArgs.Count == 1)
                return $"ssAddImmutable({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "removeAtImmutable:" && kotlinArgs.Count == 1)
                return $"ssRemoveAtImmutable({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "value:" && kotlinArgs.Count == 1)
                return $"ssCallBlock({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "value:value:" && kotlinArgs.Count == 2)
                return $"ssCallBlock({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "collect:" && kotlinArgs.Count == 1)
                return $"ssCollect({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "select:" && kotlinArgs.Count == 1)
                return $"ssSelect({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "inject:into:" && kotlinArgs.Count == 2)
                return $"ssInject({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "inGroupsOf:" && kotlinArgs.Count == 1)
                return $"ssInGroupsOf({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "doubleToIntRatio:" && kotlinArgs.Count == 1)
                return $"ssDoubleToIntRatio({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "hexFromHsl:saturation:luminosity:" && kotlinArgs.Count == 3)
                return $"ssHexFromHsl({kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";
            if (selector == "hexFromRgb:green:blue:" && kotlinArgs.Count == 3)
                return $"ssHexFromRgb({kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";
            if (selector == "indexOf:" && kotlinArgs.Count == 1)
                return $"ssIndexOf({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "indexOfSubstring:" && kotlinArgs.Count == 1)
                return $"ssIndexOfSubstring({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "jsonField:" && kotlinArgs.Count == 1)
                return $"ssJsonField({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "includesSubstring:" && kotlinArgs.Count == 1)
                return $"ssIncludesSubstring({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "beginsWith:" && kotlinArgs.Count == 1)
                return $"ssBeginsWith({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "endsWith:" && kotlinArgs.Count == 1)
                return $"ssEndsWith({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "copyFrom:to:" && kotlinArgs.Count == 2)
                return $"ssCopyFromTo({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "or:" && kotlinArgs.Count == 1)
                return $"ssOr({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "and:" && kotlinArgs.Count == 1)
                return $"ssAnd({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "flatMap:" && kotlinArgs.Count == 1)
                return $"ssFlatMap({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "concat:" && kotlinArgs.Count == 1)
                return $"ssListConcat({recvKotlin}, {kotlinArgs[0]})";

            // F#-style computation expression builder protocol (skip for `super` to preserve direct super dispatch)
            if (recvTrim != "super")
            {
                if (selector == "bind:do:" && kotlinArgs.Count == 2)
                    return $"ssMonadBind({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
                if (selector == "return:" && kotlinArgs.Count == 1)
                    return $"ssMonadReturn({recvKotlin}, {kotlinArgs[0]})";
                if (selector == "returnFrom:" && kotlinArgs.Count == 1)
                    return $"ssMonadReturnFrom({recvKotlin}, {kotlinArgs[0]})";
                if (selector == "yield:" && kotlinArgs.Count == 1)
                    return $"ssMonadYield({recvKotlin}, {kotlinArgs[0]})";
                if (selector == "yieldFrom:" && kotlinArgs.Count == 1)
                    return $"ssMonadYieldFrom({recvKotlin}, {kotlinArgs[0]})";
                if (selector == "combine:with:" && kotlinArgs.Count == 2)
                    return $"ssMonadCombine({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
                if (selector == "for:do:" && kotlinArgs.Count == 2)
                    return $"ssMonadFor({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
                if (selector == "merge:with:do:" && kotlinArgs.Count == 3)
                    return $"ssMonadMerge({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]}, {kotlinArgs[2]})";
            }

            // Option / Result instance combinators
            if (selector == "defaultValue:" && kotlinArgs.Count == 1)
                return $"ssDefaultValue({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "defaultWith:" && kotlinArgs.Count == 1)
                return $"ssDefaultWith({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "map:" && kotlinArgs.Count == 1)
                return $"ssMap({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "mapError:" && kotlinArgs.Count == 1)
                return $"ssMapError({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "bind:" && kotlinArgs.Count == 1)
                return $"ssBind({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "filter:" && kotlinArgs.Count == 1)
                return $"ssFilter({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "matchSome:none:" && kotlinArgs.Count == 2)
                return $"ssMatchSomeNone({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";
            if (selector == "matchOk:error:" && kotlinArgs.Count == 2)
                return $"ssMatchOkError({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";

            // Widget container & property messages
            if (selector == "add:" && kotlinArgs.Count == 1)
                return $"ssWidgetAdd({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "flyout:" && kotlinArgs.Count == 1)
                return $"ssWidgetSetChild({recvKotlin}, 0, {kotlinArgs[0]})";
            if (selector == "detail:" && kotlinArgs.Count == 1)
                return $"ssWidgetSetChild({recvKotlin}, 1, {kotlinArgs[0]})";
            // visible: on a widget is a prop. visible: on self is an app method
            // (FavoritesPageApp >> visible:). A self/super send must stay a method call.
            if ((WidgetPropSelectors.Contains(selector) || St2Native.Core.Workspace.BuiltInClassCatalog.IsWidgetProp(selector) || St2Native.Core.Workspace.WidgetPropertyMethods.IsProp(selector))
                && kotlinArgs.Count == 1
                && recvTrim is not "self" and not "super")
                return $"ssWidgetProp({recvKotlin}, {EscapeKotlinString(selector.TrimEnd(':'))}, {kotlinArgs[0]})";

            // Transcript
            if (recvTrim == "Transcript" && selector is "show:" or "showCr:" && kotlinArgs.Count == 1)
                return $"run {{ println(ssAsString({kotlinArgs[0]})); null }}";

            // Conditional expression form
            if (selector == "ifTrue:" && kotlinArgs.Count == 1)
                return $"(if (ssBool({recvKotlin})) ssCallBlock({kotlinArgs[0]}) else null)";
            if (selector == "ifFalse:" && kotlinArgs.Count == 1)
                return $"(if (!ssBool({recvKotlin})) ssCallBlock({kotlinArgs[0]}) else null)";
            if (selector == "ifTrue:ifFalse:" && kotlinArgs.Count == 2)
                return $"(if (ssBool({recvKotlin})) ssCallBlock({kotlinArgs[0]}) else ssCallBlock({kotlinArgs[1]}))";
            if (selector == "ifFalse:ifTrue:" && kotlinArgs.Count == 2)
                return $"(if (ssBool({recvKotlin})) ssCallBlock({kotlinArgs[1]}) else ssCallBlock({kotlinArgs[0]}))";
            if (selector == "ifNil:" && kotlinArgs.Count == 1)
                return $"ssIfNil({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "ifNotNil:" && kotlinArgs.Count == 1)
                return $"ssIfNotNil({recvKotlin}, {kotlinArgs[0]})";
            if (selector == "ifNil:ifNotNil:" && kotlinArgs.Count == 2)
                return $"ssIfNilIfNotNil({recvKotlin}, {kotlinArgs[0]}, {kotlinArgs[1]})";

            // SelectorMapper interop rules (PricingEngine, BiometricVault, OfflineSyncEngine, etc.)
            var receiverTypeHint = _varTypes.TryGetValue(recvTrim, out var inferred) ? inferred : recvTrim;
            var rule = _mapper.FindRule(receiverTypeHint, selector);
            if (rule is not null && !string.IsNullOrWhiteSpace(rule.KotlinTemplate))
            {
                var rendered = rule.KotlinTemplate;
                var typedRecv = _varTypes.TryGetValue(recvTrim, out var typeName)
                    ? $"({recvKotlin} as {typeName})"
                    : recvKotlin;
                rendered = rendered.Replace("{receiver}", typedRecv);
                for (int i = 0; i < kotlinArgs.Count; i++)
                {
                    var argCode = receiverTypeHint == "OfflineSyncEngine"
                        ? $"ssAsString({kotlinArgs[i]})"
                        : kotlinArgs[i];
                    rendered = rendered.Replace($"{{{i}}}", argCode);
                }
                return rendered;
            }

            // Typed / self / class-side → direct call. No reflective ssSend.
            var methodName = EscapeKotlinIdent(ToCamelCase(selector));
            return EmitDirectOrLegacySend(recvTrim, recvKotlin, methodName, kotlinArgs);
        }

        /// <summary>
        /// Prefer a compile-time Kotlin call. <c>ssSend</c> is only for widget prop bags /
        /// builtins (no reflection). Class-side uses <c>Foo.bar()</c>, never Companion reflect.
        /// </summary>
        private string EmitDirectOrLegacySend(
            string rawReceiver,
            string kotlinReceiver,
            string methodName,
            IReadOnlyList<string> kotlinArgs)
        {
            var args = string.Join(", ", kotlinArgs);
            var callArgs = kotlinArgs.Count == 0 ? "()" : $"({args})";

            if (kotlinReceiver is "this" or "super"
                || rawReceiver is "self" or "super" or "this")
            {
                var recv = rawReceiver is "self" or "this" || kotlinReceiver == "this" ? "this" : "super";
                return $"{recv}.{methodName}{callArgs}";
            }

            if (TryResolveClassSideReceiver(rawReceiver, kotlinReceiver, out var className))
                return $"{EscapeKotlinIdent(className)}.{methodName}{callArgs}";

            if (!string.IsNullOrEmpty(rawReceiver) && _varTypes.TryGetValue(rawReceiver, out var knownType))
                return $"({kotlinReceiver} as {knownType}).{methodName}{callArgs}";

            // Untyped MVU page temps (`page := self pageFor: …`) — call through the app base
            // type instead of reflecting the concrete subclass.
            if (IsMvuAppLifecycleMethod(methodName, kotlinArgs.Count))
                return $"({kotlinReceiver} as TalkDSLMVUApp).{methodName}{callArgs}";

            // Remaining: widget prop bags / builtins only (ssSend has no Method.invoke).
            var sendArgs = kotlinArgs.Count == 0 ? "" : ", " + string.Join(", ", kotlinArgs);
            return $"ssSend({kotlinReceiver}, \"{methodName}\"{sendArgs})";
        }

        private static bool IsMvuAppLifecycleMethod(string methodName, int argCount)
            => (methodName, argCount) switch
            {
                ("init", 0) => true,
                ("updateModel", 2) => true,
                ("viewDispatch", 2) => true,
                ("subscriptions", 1) => true,
                ("usesComposeView", 0) => true,
                ("ComposeView", 2) => true,
                _ => false
            };

        private bool TryResolveClassSideReceiver(
            string rawReceiver, string kotlinReceiver, out string className)
        {
            className = "";
            // Bare class name as receiver (`Anim slideInFromRight`, `TeaserMockData demoAuthCode`).
            if (!string.IsNullOrEmpty(rawReceiver)
                && Regex.IsMatch(rawReceiver, @"^[A-Z][A-Za-z0-9_]*$")
                && (_workspaceClasses.Contains(rawReceiver)
                    || BuiltInClassCatalog.GetSuperclassName(rawReceiver) is not null))
            {
                className = rawReceiver;
                return true;
            }

            // Already lowered to ClassRef("Foo") { Foo() } — still a class-side send.
            var m = Regex.Match(
                kotlinReceiver,
                @"^(?:TalkDSL)?ClassRef\(\s*""([A-Za-z_][A-Za-z0-9_]*)""");
            if (m.Success)
            {
                className = m.Groups[1].Value;
                return true;
            }

            return false;
        }

        private string? TryTranspileInitModelDict(string inner)
        {
            if (_standaloneShape is null || _standaloneShape.Fields.Count == 0)
                return null;
            var entries = SplitStatements(inner);
            if (entries.Count == 0)
                return null;

            var allowedFields = _standaloneShape.Fields
                .Select(f => f.Name)
                .ToHashSet(StringComparer.Ordinal);
            var args = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            _initDictDepth++;
            try
            {
                foreach (var entry in entries)
                {
                    var arrow = FindTopLevelArrow(entry);
                    if (arrow < 0) return null;
                    var keyRaw = entry[..arrow].Trim();
                    if (!keyRaw.StartsWith('#')) return null;
                    var key = keyRaw[1..];
                    if (!allowedFields.Contains(key) || !seen.Add(key)) return null;
                    var valKotlin = TranspileExpression(entry[(arrow + 2)..].Trim());
                    args.Add($"{key} = {valKotlin}");
                }
            }
            finally
            {
                _initDictDepth--;
            }

            var modelType = StandaloneMvuAnalyzer.ModelTypeName(_className);
            return $"{modelType}({string.Join(", ", args)})";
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
                pairs.Add($"{k} to {v}");
            }
            return pairs.Count == 0
                ? "emptyList()"
                : $"listOf({string.Join(", ", pairs)})";
        }

        private string TranspileArrayLiteral(string inner)
        {
            var tokens = TokenizeTopLevel(inner);
            var elems = tokens.Select(TranspileExpression).ToList();
            return elems.Count == 0
                ? "emptyList<Any?>()"
                : $"listOf<Any?>({string.Join(", ", elems)})";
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
            bool hasEarlyReturn;
            try
            {
                bodyLines = TranspileBlockStatements("[" + inner + "]", allowNonLocalReturn: false, useReturnKeyword: false, out hasEarlyReturn);

                if (hasEarlyReturn)
                {
                    // Kotlin lambdas forbid bare `return`; use an anonymous function when early returns occur.
                    var fnBody = TranspileBlockStatements("[" + inner + "]", allowNonLocalReturn: false, useReturnKeyword: true, out _);
                    var paramSig = string.Join(", ", parameters.Select(p => BlockParamSig(p, inner)));
                    return $"fun({paramSig}): Any? {{ {string.Join("; ", BlockParamCopies(parameters, inner).Concat(fnBody))} }}";
                }
            }
            finally
            {
                foreach (var p in parameters)
                    _blockParamDepth[p] = Math.Max(0, _blockParamDepth.GetValueOrDefault(p) - 1);
            }

            if (parameters.Count == 0)
                return $"{{ {string.Join("; ", bodyLines)} }}";

            var lambdaParams = string.Join(", ", parameters.Select(p => BlockParamSig(p, inner)));
            return $"{{ {lambdaParams} -> {string.Join("; ", BlockParamCopies(parameters, inner).Concat(bodyLines))} }}";
        }

        // Kotlin lambda parameters are read-only; `[ :col :x | col := … ]` rebinds through a var copy.
        private static bool BlockAssignsParam(string param, string body) =>
            Regex.IsMatch(body, $@"(?<![A-Za-z0-9_:#]){Regex.Escape(param)}\s*:=");

        private static string BlockParamSig(string param, string body) =>
            BlockAssignsParam(param, body)
                ? $"{EscapeKotlinIdent(param + "__arg")}: Any?"
                : $"{EscapeKotlinIdent(param)}: Any?";

        private static IEnumerable<string> BlockParamCopies(List<string> parameters, string body) =>
            parameters.Where(p => BlockAssignsParam(p, body))
                .Select(p => $"var {EscapeKotlinIdent(p)}: Any? = {EscapeKotlinIdent(p + "__arg")}");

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
                    outLines.Add($"var {EscapeKotlinIdent(name)}: Any? = null");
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
                // Lone ')' / ']' / '}' must advance — otherwise empty tokens forever → OOM.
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

        private static string EscapeKotlinString(string s)
            => "\"" + s
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("$", "\\$")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r")
                .Replace("\t", "\\t")
             + "\"";
    }
}
