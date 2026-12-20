using System.Text;
using St2Native.Core.Ast;

namespace St2Native.Core.Emitters;

/// <summary>
/// ViewModel / UDF-reducer handoff shapes for Standalone SwiftUI (any MVU app in the workspace).
/// </summary>
internal static class StandaloneSwiftArchEmit
{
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

        sb.AppendLine($"public final class {vm}: ObservableObject {{");
        sb.AppendLine($"    private let app = {shape.ClassName}()");
        sb.AppendLine($"    @Published public private(set) var uiState: {model}");
        sb.AppendLine();
        sb.AppendLine("    public init() {");
        sb.AppendLine($"        let initial = app.initModel()");
        sb.AppendLine($"        self.uiState = (initial as? {model}) ?? {StandaloneSwiftEmit.EmitModelConstructor(shape)}");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    private func apply(_ msg: Msg) {");
        sb.AppendLine("        let next = app.update(msg, model: uiState)");
        sb.AppendLine($"        if let typed = next as? {model} {{ uiState = typed }}");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /// Widget-IR bridge. Prefer on* from screens.");
        sb.AppendLine("    func applyMsg(_ msg: Msg) { apply(msg) }");
        sb.AppendLine();

        foreach (var msg in shape.Messages.Where(m => m.PayloadFields.Count == 0))
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            var caseName = StandaloneMvuAnalyzer.Camel(msg.Name);
            sb.AppendLine($"    public func on{pascal}() {{ apply(.{caseName}) }}");
        }

        foreach (var msg in shape.Messages.Where(m => m.PayloadFields.Count > 0))
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            var caseName = StandaloneMvuAnalyzer.Camel(msg.Name);
            var parms = string.Join(", ", msg.PayloadFields.Select(f =>
                $"{StandaloneMvuAnalyzer.Camel(f)}: Any? = nil"));
            var args = string.Join(", ", msg.PayloadFields.Select(f =>
                $"{StandaloneMvuAnalyzer.Camel(f)}: {StandaloneMvuAnalyzer.Camel(f)}"));
            sb.AppendLine($"    public func on{pascal}({parms}) {{ apply(.{caseName}({args})) }}");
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
        var reduce = Camel(shape.ClassName) + "Reduce";

        sb.AppendLine($"public typealias {action} = Msg");
        sb.AppendLine();
        sb.AppendLine($"public func {reduce}(state: {model}, action: {action}) -> {model} {{");
        sb.AppendLine($"    let app = {shape.ClassName}()");
        sb.AppendLine("    let next = app.update(action, model: state)");
        sb.AppendLine($"    return (next as? {model}) ?? state");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine($"public final class {vm}: ObservableObject {{");
        sb.AppendLine($"    @Published public private(set) var uiState: {model} = {StandaloneSwiftEmit.EmitModelConstructor(shape)}");
        sb.AppendLine();
        sb.AppendLine($"    public func dispatch(_ action: {action}) {{");
        sb.AppendLine($"        uiState = {reduce}(state: uiState, action: action)");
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
        sb.AppendLine("public struct " + screen + ": View {");
        sb.AppendLine($"    @StateObject private var vm: {vm}");
        sb.AppendLine();
        sb.AppendLine($"    public init(vm: {vm} = {vm}()) {{");
        sb.AppendLine("        _vm = StateObject(wrappedValue: vm)");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public var body: some View {");
        sb.AppendLine("        let state = vm.uiState");

        if (viewMethod is not null)
        {
            var body = StandaloneSwiftEmit.TryEmitSwiftUIViewBodyForState(
                viewMethod, shape, stateVar: "state",
                dispatchVar: viewModelStyle ? "vm" : "dispatch",
                prelude: viewModelStyle
                    ? null
                    : new List<string> { "let dispatch: (Msg) -> Void = { vm.dispatch($0) }" },
                viewModelStyle: viewModelStyle);
            if (body is not null)
            {
                foreach (var line in body)
                    sb.AppendLine("        " + line);
                sb.AppendLine("    }");
                sb.AppendLine("}");
                sb.AppendLine();
                return;
            }
        }

        sb.AppendLine("        Text(\"Open via MVU widget host or extend SwiftUI emission.\")");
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
