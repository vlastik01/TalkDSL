using System.Text;
using St2Native.Core.Ast;

namespace St2Native.Core.Emitters;

/// <summary>
/// ViewModel / UDF-reducer handoff shapes for Standalone (any MVU app in the workspace).
/// Logic stays driven by the generated app's <c>updateModel</c>; the public API is what the team chose.
/// </summary>
internal static class StandaloneKotlinArchEmit
{
    public static void EmitImports(StringBuilder sb, StandaloneArchitecture arch)
    {
        if (!StandaloneArchitectureHelpers.UsesViewModelHost(arch)) return;
        sb.AppendLine("import androidx.compose.runtime.collectAsState");
        sb.AppendLine("import androidx.compose.runtime.getValue");
        sb.AppendLine("import androidx.lifecycle.ViewModel");
        sb.AppendLine("import androidx.lifecycle.viewmodel.compose.viewModel");
        sb.AppendLine("import kotlinx.coroutines.flow.MutableStateFlow");
        sb.AppendLine("import kotlinx.coroutines.flow.StateFlow");
        sb.AppendLine("import kotlinx.coroutines.flow.asStateFlow");
    }

    public static void EmitForApps(
        StringBuilder sb,
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes,
        IReadOnlyList<MethodNode> methods,
        StandaloneArchitecture arch,
        bool hasMsg = true)
    {
        if (!StandaloneArchitectureHelpers.UsesViewModelHost(arch) || shapes.Count == 0)
            return;

        sb.AppendLine("// -------------------------------------------------------------------------");
        sb.AppendLine(arch == StandaloneArchitecture.ViewModel
            ? "// Architecture: ViewModel + StateFlow (team choice)"
            : "// Architecture: UDF reducer + ViewModel.dispatch (team choice)");
        sb.AppendLine("// -------------------------------------------------------------------------");
        sb.AppendLine();

        foreach (var shape in shapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
            EmitOneApp(sb, shape, methods, arch, hasMsg);
    }

    /// <summary>Body only (no package/imports) for one app's ViewModel or UDF file.</summary>
    public static void EmitOneApp(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        IReadOnlyList<MethodNode> methods,
        StandaloneArchitecture arch,
        bool hasMsg = true)
    {
        var viewMethod = methods.FirstOrDefault(m =>
            m.ClassName == shape.ClassName && m.Selector == "view:dispatch:" && !m.IsClassSide);
        if (arch == StandaloneArchitecture.UdfReducer)
            EmitUdf(sb, shape, viewMethod, hasMsg);
        else
            EmitViewModel(sb, shape, viewMethod);
    }

    private static void EmitViewModel(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        MethodNode? viewMethod)
    {
        var model = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        var vm = shape.ClassName + "ViewModel";
        var screen = shape.ClassName + "Screen";

        sb.AppendLine($"class {vm} : ViewModel() {{");
        sb.AppendLine($"    private val app = {shape.ClassName}()");
        sb.AppendLine("    private val store = TalkDSLMVUStore(app)");
        sb.AppendLine($"    private val _uiState = MutableStateFlow((store.model as? {model}) ?: {StandaloneKotlinEmit.EmitModelConstructor(shape)})");
        sb.AppendLine($"    val uiState: StateFlow<{model}> = _uiState.asStateFlow()");
        sb.AppendLine();
        sb.AppendLine("    private val _widgetTree = MutableStateFlow<TalkDSLWidget?>(if (app.usesComposeView()) null else store.render())");
        sb.AppendLine("    internal val widgetTree: StateFlow<TalkDSLWidget?> = _widgetTree.asStateFlow()");
        sb.AppendLine();
        sb.AppendLine("    private val unsubscribeStore = store.subscribe { nextModel, nextTree ->");
        sb.AppendLine($"        (nextModel as? {model})?.let {{ _uiState.value = it }}");
        sb.AppendLine("        if (!app.usesComposeView()) {");
        sb.AppendLine("            _widgetTree.value = nextTree ?: store.render()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    init {");
        sb.AppendLine($"        (store.model as? {model})?.let {{ _uiState.value = it }}");
        sb.AppendLine("        if (!app.usesComposeView()) {");
        sb.AppendLine("            _widgetTree.value = store.render()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        // Msg stays module-internal; screens only call on* methods.
        sb.AppendLine("    private fun apply(msg: Any?) {");
        sb.AppendLine("        store.dispatch(msg)");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /** Widget-IR bridge (ComposeView / Widget host fallback). Prefer on* from screens. */");
        sb.AppendLine("    internal fun applyMsg(msg: Any?) = apply(msg)");
        sb.AppendLine();
        sb.AppendLine("    internal fun refreshTree() {");
        sb.AppendLine("        if (!app.usesComposeView()) {");
        sb.AppendLine("            _widgetTree.value = store.render()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    override fun onCleared() {");
        sb.AppendLine("        unsubscribeStore()");
        sb.AppendLine("        store.dispose()");
        sb.AppendLine("        super.onCleared()");
        sb.AppendLine("    }");
        sb.AppendLine();

        foreach (var msg in shape.Messages.Where(m => m.PayloadFields.Count == 0))
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            sb.AppendLine($"    fun on{pascal}() = apply(Msg.{pascal})");
        }

        foreach (var msg in shape.Messages.Where(m => m.PayloadFields.Count > 0))
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            var parms = string.Join(", ", msg.PayloadFields.Select(f =>
                $"{StandaloneMvuAnalyzer.Camel(f)}: Any? = null"));
            var args = string.Join(", ", msg.PayloadFields.Select(f =>
                $"{StandaloneMvuAnalyzer.Camel(f)} = {StandaloneMvuAnalyzer.Camel(f)}"));
            sb.AppendLine($"    fun on{pascal}({parms}) = apply(Msg.{pascal}({args}))");
        }

        sb.AppendLine("}");
        sb.AppendLine();

        EmitScreen(sb, shape, viewMethod, screen, vm, viewModelStyle: true, hasMsg: true);
    }

    private static void EmitUdf(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        MethodNode? viewMethod,
        bool hasMsg)
    {
        var model = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        var vm = shape.ClassName + "ViewModel";
        var screen = shape.ClassName + "Screen";
        var action = shape.ClassName + "Action";
        var actionTarget = hasMsg ? "Msg" : "Any?";

        // Action mirrors Msg so UDF teams get a reducer-shaped API without duplicating payloads.
        sb.AppendLine($"typealias {action} = {actionTarget}");
        sb.AppendLine();
        sb.AppendLine($"fun {Camel(shape.ClassName)}Reduce(state: {model}, action: {action}): {model} {{");
        sb.AppendLine($"    val app = {shape.ClassName}()");
        sb.AppendLine("    val (next, _) = TalkDSLTransition.unwrap(app.updateModel(action, state))");
        sb.AppendLine($"    return (next as? {model}) ?: state");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine($"class {vm} : ViewModel() {{");
        sb.AppendLine($"    private val app = {shape.ClassName}()");
        sb.AppendLine("    private val store = TalkDSLMVUStore(app)");
        sb.AppendLine($"    private val _uiState = MutableStateFlow((store.model as? {model}) ?: {StandaloneKotlinEmit.EmitModelConstructor(shape)})");
        sb.AppendLine($"    val uiState: StateFlow<{model}> = _uiState.asStateFlow()");
        sb.AppendLine();
        sb.AppendLine("    private val _widgetTree = MutableStateFlow<TalkDSLWidget?>(if (app.usesComposeView()) null else store.render())");
        sb.AppendLine("    internal val widgetTree: StateFlow<TalkDSLWidget?> = _widgetTree.asStateFlow()");
        sb.AppendLine();
        sb.AppendLine("    private val unsubscribeStore = store.subscribe { nextModel, nextTree ->");
        sb.AppendLine($"        (nextModel as? {model})?.let {{ _uiState.value = it }}");
        sb.AppendLine("        if (!app.usesComposeView()) {");
        sb.AppendLine("            _widgetTree.value = nextTree ?: store.render()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    init {");
        sb.AppendLine($"        (store.model as? {model})?.let {{ _uiState.value = it }}");
        sb.AppendLine("        if (!app.usesComposeView()) {");
        sb.AppendLine("            _widgetTree.value = store.render()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine($"    fun dispatch(action: {action}) {{");
        sb.AppendLine("        store.dispatch(action)");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    internal fun refreshTree() {");
        sb.AppendLine("        if (!app.usesComposeView()) {");
        sb.AppendLine("            _widgetTree.value = store.render()");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    override fun onCleared() {");
        sb.AppendLine("        unsubscribeStore()");
        sb.AppendLine("        store.dispose()");
        sb.AppendLine("        super.onCleared()");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();

        EmitScreen(sb, shape, viewMethod, screen, vm, viewModelStyle: false, hasMsg: hasMsg);
    }

    private static void EmitScreen(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        MethodNode? viewMethod,
        string screen,
        string vm,
        bool viewModelStyle,
        bool hasMsg)
    {
        sb.AppendLine("@Composable");
        sb.AppendLine($"fun {screen}(vm: {vm} = viewModel()) {{");

        if (viewMethod is not null)
        {
            var body = StandaloneKotlinEmit.TryEmitComposeViewBodyForState(
                viewMethod, shape, stateVar: "state", dispatchVar: viewModelStyle ? "vm" : "dispatch",
                prelude: null, viewModelStyle: viewModelStyle);
            if (body is not null)
            {
                sb.AppendLine("    val state by vm.uiState.collectAsState()");
                if (!viewModelStyle)
                {
                    var actionType = hasMsg ? "Msg" : "Any?";
                    sb.AppendLine($"    val dispatch: ({actionType}) -> Unit = vm::dispatch");
                }
                foreach (var line in body)
                    sb.AppendLine("    " + line);
                sb.AppendLine("}");
                sb.AppendLine();
                return;
            }
        }

        // Full widget-IR Compose host: renders every TalkDSL widget (Card, Grid, ScrollView,
        // Flyout, TextField, Image, NavigationPage, WebView, etc.) backed by the ViewModel's store.
        sb.AppendLine("    val tree by vm.widgetTree.collectAsState()");
        sb.AppendLine("    TalkDSLViewModelWidgetHost(tree = tree, onRefresh = { vm.refreshTree() })");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static string Camel(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
