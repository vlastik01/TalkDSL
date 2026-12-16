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
        sb.AppendLine("import kotlinx.coroutines.flow.update");
    }

    public static void EmitForApps(
        StringBuilder sb,
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes,
        IReadOnlyList<MethodNode> methods,
        StandaloneArchitecture arch)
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
            EmitOneApp(sb, shape, methods, arch);
    }

    /// <summary>Body only (no package/imports) for one app's ViewModel or UDF file.</summary>
    public static void EmitOneApp(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        IReadOnlyList<MethodNode> methods,
        StandaloneArchitecture arch)
    {
        var viewMethod = methods.FirstOrDefault(m =>
            m.ClassName == shape.ClassName && m.Selector == "view:dispatch:" && !m.IsClassSide);
        if (arch == StandaloneArchitecture.UdfReducer)
            EmitUdf(sb, shape, viewMethod);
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
        sb.AppendLine($"    private val _uiState = MutableStateFlow(app.init() as {model})");
        sb.AppendLine($"    val uiState: StateFlow<{model}> = _uiState.asStateFlow()");
        sb.AppendLine();
        // Msg stays module-internal; screens only call on* methods.
        sb.AppendLine("    private fun apply(msg: Msg) {");
        sb.AppendLine($"        _uiState.update {{ cur ->");
        sb.AppendLine($"            val next = app.updateModel(msg, cur)");
        sb.AppendLine($"            (next as? {model}) ?: cur");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /** Widget-IR bridge (ComposeView fallback). Prefer on* from screens. */");
        sb.AppendLine("    internal fun applyMsg(msg: Msg) = apply(msg)");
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

        EmitScreen(sb, shape, viewMethod, screen, vm, viewModelStyle: true);
    }

    private static void EmitUdf(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        MethodNode? viewMethod)
    {
        var model = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        var vm = shape.ClassName + "ViewModel";
        var screen = shape.ClassName + "Screen";
        var action = shape.ClassName + "Action";

        // Action mirrors Msg so UDF teams get a reducer-shaped API without duplicating payloads.
        sb.AppendLine($"typealias {action} = Msg");
        sb.AppendLine();
        sb.AppendLine($"fun {Camel(shape.ClassName)}Reduce(state: {model}, action: {action}): {model} {{");
        sb.AppendLine($"    val app = {shape.ClassName}()");
        sb.AppendLine($"    val next = app.updateModel(action, state)");
        sb.AppendLine($"    return (next as? {model}) ?: state");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine($"class {vm} : ViewModel() {{");
        sb.AppendLine($"    private val _uiState = MutableStateFlow({StandaloneKotlinEmit.EmitModelConstructor(shape)})");
        sb.AppendLine($"    val uiState: StateFlow<{model}> = _uiState.asStateFlow()");
        sb.AppendLine();
        sb.AppendLine($"    fun dispatch(action: {action}) {{");
        sb.AppendLine($"        _uiState.update {{ {Camel(shape.ClassName)}Reduce(it, action) }}");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();

        EmitScreen(sb, shape, viewMethod, screen, vm, viewModelStyle: false);
    }

    private static void EmitScreen(
        StringBuilder sb,
        StandaloneMvuAnalyzer.AppShape shape,
        MethodNode? viewMethod,
        string screen,
        string vm,
        bool viewModelStyle)
    {
        sb.AppendLine("@Composable");
        sb.AppendLine($"fun {screen}(vm: {vm} = viewModel()) {{");
        sb.AppendLine("    val state by vm.uiState.collectAsState()");
        if (!viewModelStyle)
            sb.AppendLine("    val dispatch: (Msg) -> Unit = vm::dispatch");

        if (viewMethod is not null)
        {
            var body = StandaloneKotlinEmit.TryEmitComposeViewBodyForState(
                viewMethod, shape, stateVar: "state", dispatchVar: viewModelStyle ? "vm" : "dispatch",
                prelude: null, viewModelStyle: viewModelStyle);
            if (body is not null)
            {
                foreach (var line in body)
                    sb.AppendLine("    " + line);
                sb.AppendLine("}");
                sb.AppendLine();
                return;
            }
        }

        // Fallback: host the MVU ComposeView / widget path via a throwaway app instance.
        sb.AppendLine($"    val app = androidx.compose.runtime.remember {{ {shape.ClassName}() }}");
        sb.AppendLine("    if (app.usesComposeView()) {");
        if (viewModelStyle)
            sb.AppendLine("        app.ComposeView(state) { msg -> vm.applyMsg(msg as Msg) }");
        else
            sb.AppendLine("        app.ComposeView(state, dispatch)");
        sb.AppendLine("    } else {");
        sb.AppendLine("        Text(\"Open this screen via the MVU widget host or extend Compose emission.\")");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static string Camel(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
