using System.Text;
using St2Native.Core.Ast;
using St2Native.Core.Project;

namespace St2Native.Core.Emitters;

/// <summary>
/// Emits a maintainable Jetpack Compose program from TalkDSL for
/// <see cref="NativeEmissionMode.NativeUi"/>.
/// </summary>
public static class NativeComposeEmitter
{
    public static IReadOnlyList<KotlinEmitFile> EmitFiles(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ResolvedProjectSpec? spec,
        StandaloneArchitecture architecture)
    {
        var program = NativeComposeProgram.Lift(classes, methods, spec);
        var files = new List<KotlinEmitFile>
        {
            new("AppUi.kt", NativeComposeUi.EmitAppUi(program.PackageName)),
            new("Models.kt", EmitModels(program)),
            new("Msg.kt", EmitMsg(program)),
            new("AppLogic.kt", EmitLogic(program)),
            new("Screens.kt", EmitScreens(program)),
            new("MainActivity.kt", EmitMainActivity(program, architecture))
        };
        if (StandaloneArchitectureHelpers.UsesViewModelHost(architecture))
            files.Add(new KotlinEmitFile("AppViewModel.kt", EmitViewModel(program, architecture)));
        return files;
    }

    public static string JoinForPreview(IReadOnlyList<KotlinEmitFile> files)
    {
        var sb = new StringBuilder();
        foreach (var file in files)
        {
            sb.AppendLine("// ---- " + file.RelativePath + " ----");
            sb.AppendLine(file.Contents);
        }
        return sb.ToString();
    }

    private static string Header(NativeComposeProgram program, params string[] extraImports)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"package {program.PackageName}");
        sb.AppendLine();
        foreach (var line in extraImports)
        {
            if (line.Length > 0)
                sb.AppendLine(line);
        }
        if (extraImports.Length > 0) sb.AppendLine();
        return sb.ToString();
    }

    private static string EmitModels(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.Append(Header(program));
        foreach (var record in program.Records)
        {
            sb.AppendLine($"data class {record.Name}(");
            for (var i = 0; i < record.Fields.Count; i++)
            {
                var f = record.Fields[i];
                var comma = i < record.Fields.Count - 1 ? "," : "";
                sb.AppendLine($"    val {f.Name}: {f.KotlinType} = {f.DefaultKotlin}{comma}");
            }
            sb.AppendLine(")");
            sb.AppendLine();
        }

        var model = program.Entry;
        sb.AppendLine($"data class {program.AppModelType}(");
        for (var i = 0; i < model.Fields.Count; i++)
        {
            var f = model.Fields[i];
            var comma = i < model.Fields.Count - 1 ? "," : "";
            sb.AppendLine($"    val {f.Name}: {f.KotlinType} = {f.DefaultKotlin}{comma}");
        }
        sb.AppendLine(")");
        sb.AppendLine();
        return sb.ToString();
    }

    private static string EmitMsg(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.Append(Header(program));
        sb.AppendLine("sealed class Msg {");
        foreach (var msg in program.Messages)
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            if (msg.PayloadFields.Count == 0)
            {
                sb.AppendLine($"    data object {pascal} : Msg()");
                continue;
            }
            var args = string.Join(", ", msg.PayloadFields.Select(f => $"val {StandaloneMvuAnalyzer.Camel(f)}: String = \"\""));
            sb.AppendLine($"    data class {pascal}({args}) : Msg()");
        }
        if (program.Messages.Count == 0)
            sb.AppendLine("    data object NoOp : Msg()");
        sb.AppendLine("}");
        sb.AppendLine();
        return sb.ToString();
    }

    private static string EmitLogic(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.Append(Header(program));
        var lowering = new NativeComposeLowering(program);
        foreach (var app in program.Apps)
        {
            sb.Append(lowering.EmitInitFunction(app, "initial" + app.ClassName + "State", program.AppModelType));
            sb.AppendLine();
            foreach (var method in app.Methods)
            {
                if (method.IsView || method.Node.Selector is "init" or "view:dispatch:" or "render:")
                    continue;
                sb.Append(lowering.EmitLogicMethod(method, program.AppModelType));
                sb.AppendLine();
            }
        }
        foreach (var helper in program.Helpers.Values.Where(h => !h.IsView && h.Node.Selector != "init"))
        {
            if (helper.Node.ClassName is "NavStackChrome" or "Cmd" or "Anim")
                continue;
            try
            {
                sb.Append(lowering.EmitLogicMethod(helper, program.AppModelType));
                sb.AppendLine();
            }
            catch (NativeComposeException)
            {
                // Class-side helpers that are not needed by this app stay out of the Android program.
            }
        }
        return sb.ToString();
    }

    private static string EmitScreens(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.Append(Header(program,
            "import androidx.compose.foundation.background",
            "import androidx.compose.foundation.border",
            "import androidx.compose.foundation.clickable",
            "import androidx.compose.foundation.layout.Arrangement",
            "import androidx.compose.foundation.layout.Box",
            "import androidx.compose.foundation.layout.Column",
            "import androidx.compose.foundation.layout.PaddingValues",
            "import androidx.compose.foundation.layout.Row",
            "import androidx.compose.foundation.layout.fillMaxSize",
            "import androidx.compose.foundation.layout.fillMaxWidth",
            "import androidx.compose.foundation.layout.height",
            "import androidx.compose.foundation.layout.padding",
            "import androidx.compose.foundation.layout.size",
            "import androidx.compose.foundation.layout.offset",
            "import androidx.compose.foundation.layout.width",
            "import androidx.compose.foundation.rememberScrollState",
            "import androidx.compose.foundation.shape.CircleShape",
            "import androidx.compose.foundation.shape.RoundedCornerShape",
            "import androidx.compose.foundation.verticalScroll",
            "import androidx.compose.material3.Button",
            "import androidx.compose.material3.Card",
            "import androidx.compose.material3.CardDefaults",
            "import androidx.compose.material3.Checkbox",
            "import androidx.compose.material3.CircularProgressIndicator",
            "import androidx.compose.material3.LinearProgressIndicator",
            "import androidx.compose.material3.MaterialTheme",
            "import androidx.compose.material3.OutlinedTextField",
            "import androidx.compose.material3.Slider",
            "import androidx.compose.material3.Switch",
            "import androidx.compose.material3.Text",
            "import androidx.compose.runtime.Composable",
            "import androidx.compose.runtime.getValue",
            "import androidx.compose.runtime.mutableStateOf",
            "import androidx.compose.runtime.remember",
            "import androidx.compose.runtime.setValue",
            "import androidx.compose.ui.Alignment",
            "import androidx.compose.ui.Modifier",
            "import androidx.compose.ui.draw.clip",
            "import androidx.compose.ui.graphics.Brush",
            "import androidx.compose.ui.graphics.Color",
            "import androidx.compose.ui.text.style.TextAlign",
            "import androidx.compose.ui.unit.dp",
            "import androidx.compose.ui.unit.sp"));
        var lowering = new NativeComposeLowering(program);
        foreach (var app in program.Apps)
        {
            foreach (var method in app.Methods.Where(m => m.IsView))
            {
                sb.Append(lowering.EmitViewMethod(method, program.AppModelType));
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    private static string EmitViewModel(NativeComposeProgram program, StandaloneArchitecture architecture)
    {
        var update = "update" + program.EntryClass;
        var init = "initial" + program.EntryClass + "State";
        var reduce = architecture == StandaloneArchitecture.UdfReducer
            ? $"    fun reduce(state: {program.AppModelType}, action: Msg): {program.AppModelType} = {update}(action, state)\n"
            : "";
        var body = architecture == StandaloneArchitecture.UdfReducer
            ? "        _state.value = reduce(_state.value, action)"
            : $"        _state.value = {update}(action, _state.value)";
        return Header(program,
            "import androidx.lifecycle.ViewModel",
            "import kotlinx.coroutines.flow.MutableStateFlow",
            "import kotlinx.coroutines.flow.StateFlow",
            "import kotlinx.coroutines.flow.asStateFlow")
            + $$"""
class AppViewModel : ViewModel() {
    private val _state = MutableStateFlow({{init}}())
    val state: StateFlow<{{program.AppModelType}}> = _state.asStateFlow()

{{reduce}}    fun dispatch(action: Msg) {
{{body}}
    }
}
""";
    }

    private static string EmitMainActivity(NativeComposeProgram program, StandaloneArchitecture architecture)
    {
        var screen = program.EntryClass + "Screen";
        var init = "initial" + program.EntryClass + "State";
        var update = "update" + program.EntryClass;
        var vmHost = StandaloneArchitectureHelpers.UsesViewModelHost(architecture);
        var canPop = program.Entry.Fields.Any(f => f.Name == "stack")
            && program.Messages.Any(m => m.Name.Equals("pop", StringComparison.OrdinalIgnoreCase));
        var imports = Header(program,
            "import android.os.Bundle",
            "import androidx.activity.ComponentActivity",
            canPop ? "import androidx.activity.compose.BackHandler" : "",
            "import androidx.activity.compose.setContent",
            "import androidx.activity.enableEdgeToEdge",
            "import androidx.compose.foundation.layout.WindowInsets",
            "import androidx.compose.foundation.layout.fillMaxSize",
            "import androidx.compose.foundation.layout.safeDrawing",
            "import androidx.compose.foundation.layout.windowInsetsPadding",
            "import androidx.compose.material3.MaterialTheme",
            "import androidx.compose.material3.Surface",
            "import androidx.compose.runtime.CompositionLocalProvider",
            "import androidx.compose.runtime.getValue",
            "import androidx.compose.runtime.mutableStateOf",
            "import androidx.compose.runtime.remember",
            "import androidx.compose.runtime.setValue",
            "import androidx.compose.ui.Modifier",
            vmHost ? "import androidx.compose.runtime.collectAsState" : "import androidx.compose.runtime.mutableStateOf",
            vmHost ? "import androidx.lifecycle.viewmodel.compose.viewModel" : "import androidx.compose.runtime.remember");

        var backVm = canPop
            ? "                BackHandler(enabled = model.stack.size > 1) { vm.dispatch(Msg.Pop) }\n"
            : "";
        var backMvu = canPop
            ? $"                BackHandler(enabled = model.stack.size > 1) {{ model = {update}(Msg.Pop, model) }}\n"
            : "";
        var content = vmHost
            ? $$"""
                val vm: AppViewModel = viewModel()
                val model by vm.state.collectAsState()
{{backVm}}                CompositionLocalProvider(LocalDarkTheme provides model.isDarkTheme) {
                    {{screen}}(model = model, dispatch = vm::dispatch)
                }
"""
            : $$"""
                var model by remember { mutableStateOf({{init}}()) }
{{backMvu}}                CompositionLocalProvider(LocalDarkTheme provides model.isDarkTheme) {
                    {{screen}}(model = model, dispatch = { action -> model = {{update}}(action, model) })
                }
""";

        return imports + $$"""
class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            MaterialTheme {
                Surface(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing)) {
{{content}}                }
            }
        }
    }
}
""";
    }
}
