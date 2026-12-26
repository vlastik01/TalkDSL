using System.Text;
using St2Native.Core.Ast;
using St2Native.Core.Project;

namespace St2Native.Core.Emitters;

public sealed record SwiftUiEmitFile(string RelativePath, string Contents);

/// <summary>
/// Emits a maintainable SwiftUI program from TalkDSL for
/// <see cref="NativeEmissionMode.NativeUi"/>.
/// </summary>
public static class NativeSwiftUiEmitter
{
    public static IReadOnlyList<SwiftUiEmitFile> EmitFiles(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ResolvedProjectSpec? spec,
        StandaloneArchitecture architecture)
    {
        var program = NativeComposeProgram.Lift(classes, methods, spec);
        var files = new List<SwiftUiEmitFile>
        {
            new("AppUi.swift", NativeSwiftUiUi.EmitAppUi()),
            new("Models.swift", EmitModels(program)),
            new("Msg.swift", EmitMsg(program)),
            new("AppLogic.swift", EmitLogic(program)),
            new("Screens.swift", EmitScreens(program)),
            new("iOSApp.swift", EmitIosApp(program, architecture))
        };
        if (StandaloneArchitectureHelpers.UsesViewModelHost(architecture))
            files.Add(new SwiftUiEmitFile("AppViewModel.swift", EmitViewModel(program, architecture)));
        return files;
    }

    public static string JoinForPreview(IReadOnlyList<SwiftUiEmitFile> files)
    {
        var sb = new StringBuilder();
        foreach (var file in files)
        {
            sb.AppendLine("// ---- " + file.RelativePath + " ----");
            sb.AppendLine(file.Contents);
        }
        return sb.ToString();
    }

    private static string EmitModels(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.AppendLine("import Foundation");
        sb.AppendLine();
        foreach (var record in program.Records)
        {
            sb.AppendLine($"struct {record.Name}: Equatable {{");
            foreach (var f in record.Fields)
                sb.AppendLine($"    var {Ident(f.Name)}: {NativeUiTypes.SwiftType(f.KotlinType)} = {NativeUiTypes.DefaultSwift(f.KotlinType)}");
            sb.AppendLine("}");
            sb.AppendLine();
        }

        var model = program.Entry;
        sb.AppendLine($"struct {program.AppModelType}: Equatable {{");
        foreach (var f in model.Fields)
            sb.AppendLine($"    var {Ident(f.Name)}: {NativeUiTypes.SwiftType(f.KotlinType)} = {NativeUiTypes.DefaultSwift(f.KotlinType)}");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine($"func stPut(_ model: {program.AppModelType}, _ key: String, _ value: Any) -> {program.AppModelType} {{");
        sb.AppendLine("    var next = model");
        sb.AppendLine("    switch key {");
        foreach (var f in model.Fields)
        {
            var assign = f.KotlinType switch
            {
                "Boolean" => $"next.{Ident(f.Name)} = (value as? Bool) ?? (stString(value) == \"true\")",
                "Int" => $"next.{Ident(f.Name)} = stInt(value)",
                "Double" => $"next.{Ident(f.Name)} = stDouble(value)",
                "String" => $"next.{Ident(f.Name)} = stString(value)",
                _ when f.KotlinType.StartsWith("List<", StringComparison.Ordinal) =>
                    $"if let typed = value as? {NativeUiTypes.SwiftType(f.KotlinType)} {{ next.{Ident(f.Name)} = typed }}",
                _ => $"if let typed = value as? {NativeUiTypes.SwiftType(f.KotlinType)} {{ next.{Ident(f.Name)} = typed }} else {{ next.{Ident(f.Name)} = next.{Ident(f.Name)} }}"
            };
            sb.AppendLine($"    case \"{f.Name}\": {assign}");
        }
        sb.AppendLine("    default: break");
        sb.AppendLine("    }");
        sb.AppendLine("    return next");
        sb.AppendLine("}");
        sb.AppendLine();
        if (model.Fields.Any(f => f.Name == "navTransition"))
        {
            sb.AppendLine($"func stCopyNav(_ model: {program.AppModelType}, _ kind: String) -> {program.AppModelType} {{");
            sb.AppendLine("    var next = model");
            sb.AppendLine("    next.navTransition = kind");
            sb.AppendLine("    return next");
            sb.AppendLine("}");
        }
        else
        {
            sb.AppendLine($"func stCopyNav(_ model: {program.AppModelType}, _ kind: String) -> {program.AppModelType} {{ model }}");
        }
        sb.AppendLine();
        return sb.ToString();
    }

    private static string EmitMsg(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.AppendLine("import Foundation");
        sb.AppendLine();
        sb.AppendLine("enum Msg: Equatable {");
        if (program.Messages.Count == 0)
            sb.AppendLine("    case NoOp");
        foreach (var msg in program.Messages)
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            if (msg.PayloadFields.Count == 0)
            {
                sb.AppendLine($"    case {pascal}");
                continue;
            }
            var args = string.Join(", ", msg.PayloadFields.Select(f => $"{StandaloneMvuAnalyzer.Camel(f)}: String"));
            sb.AppendLine($"    case {pascal}({args})");
        }
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("func stMsgIs(_ msg: Msg, _ name: String) -> Bool {");
        sb.AppendLine("    switch (msg, name) {");
        foreach (var msg in program.Messages)
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            sb.AppendLine($"    case (.{pascal}, \"{msg.Name}\"): return true");
            sb.AppendLine($"    case (.{pascal}, \"{pascal}\"): return true");
        }
        sb.AppendLine("    default: return false");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("func stMsgField(_ msg: Msg, _ field: String) -> String {");
        sb.AppendLine("    switch msg {");
        foreach (var msg in program.Messages.Where(m => m.PayloadFields.Count > 0))
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            var binds = string.Join(", ", msg.PayloadFields.Select(f => $"let {StandaloneMvuAnalyzer.Camel(f)}"));
            sb.AppendLine($"    case .{pascal}({binds}):");
            sb.AppendLine("        switch field {");
            foreach (var f in msg.PayloadFields)
                sb.AppendLine($"        case \"{f}\": return {StandaloneMvuAnalyzer.Camel(f)}");
            sb.AppendLine("        default: return \"\"");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    default: return \"\"");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("func stDynamicMsg(_ typeName: String, _ names: [String]) -> Msg {");
        sb.AppendLine("    let key = typeName.trimmingCharacters(in: CharacterSet(charactersIn: \"#\"))");
        sb.AppendLine("    switch key {");
        foreach (var msg in program.Messages)
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            if (msg.PayloadFields.Count == 0)
                sb.AppendLine($"    case \"{msg.Name}\": return .{pascal}");
            else
            {
                var args = string.Join(", ", msg.PayloadFields.Select(f => $"{StandaloneMvuAnalyzer.Camel(f)}: \"\""));
                sb.AppendLine($"    case \"{msg.Name}\": return .{pascal}({args})");
            }
        }
        var fallback = program.Messages.FirstOrDefault() is { } first
            ? (first.PayloadFields.Count == 0
                ? "." + StandaloneMvuAnalyzer.Pascal(first.Name)
                : "." + StandaloneMvuAnalyzer.Pascal(first.Name) + "(" + string.Join(", ", first.PayloadFields.Select(f => StandaloneMvuAnalyzer.Camel(f) + ": \"\"")) + ")")
            : ".NoOp";
        sb.AppendLine($"    default: return {fallback}");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        return sb.ToString();
    }

    private static string EmitLogic(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.AppendLine("import Foundation");
        sb.AppendLine();
        var lowering = new NativeSwiftUiLowering(program);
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
            }
        }
        return sb.ToString();
    }

    private static string EmitScreens(NativeComposeProgram program)
    {
        var sb = new StringBuilder();
        sb.AppendLine("import SwiftUI");
        sb.AppendLine();
        var lowering = new NativeSwiftUiLowering(program);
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
            ? $"    func reduce(_ state: {program.AppModelType}, _ action: Msg) -> {program.AppModelType} {{ {update}(action, state) }}\n"
            : "";
        var body = architecture == StandaloneArchitecture.UdfReducer
            ? "        model = reduce(model, action)"
            : $"        model = {update}(action, model)";
        return $$"""
import Foundation
import Combine

final class AppViewModel: ObservableObject {
    @Published var model: {{program.AppModelType}} = {{init}}()

{{reduce}}    func dispatch(_ action: Msg) {
{{body}}
    }
}
""";
    }

    private static string EmitIosApp(NativeComposeProgram program, StandaloneArchitecture architecture)
    {
        var screen = program.EntryClass + "Screen";
        var init = "initial" + program.EntryClass + "State";
        var update = "update" + program.EntryClass;
        var vmHost = StandaloneArchitectureHelpers.UsesViewModelHost(architecture);
        var body = vmHost
            ? $$"""
        {{screen}}(model: vm.model, dispatch: vm.dispatch)
            .onAppear { talkDarkTheme = vm.model.isDarkTheme }
            .onChange(of: vm.model) { model in talkDarkTheme = model.isDarkTheme }
"""
            : $$"""
        {{screen}}(model: model, dispatch: { action in model = {{update}}(action, model) })
            .onAppear { talkDarkTheme = model.isDarkTheme }
            .onChange(of: model) { value in talkDarkTheme = value.isDarkTheme }
""";
        var state = vmHost
            ? "    @StateObject private var vm = AppViewModel()"
            : $"    @State private var model = {init}()";
        var hostEq = program.Entry.Fields.Any(f => f.Name == "isDarkTheme")
            ? body
            : (vmHost
                ? $"        {screen}(model: vm.model, dispatch: vm.dispatch)\n"
                : $"        {screen}(model: model, dispatch: {{ action in model = {update}(action, model) }})\n");

        return $$"""
import SwiftUI

@main
struct NativeUiIOSApp: App {
    var body: some Scene {
        WindowGroup {
            NativeUiHost()
        }
    }
}

struct NativeUiHost: View {
{{state}}

    var body: some View {
{{hostEq}}    }
}
""";
    }

    private static string Ident(string name)
    {
        string[] keywords =
        [
            "associatedtype", "class", "deinit", "enum", "extension", "fileprivate", "func",
            "import", "init", "inout", "internal", "let", "open", "operator", "private",
            "protocol", "public", "rethrows", "static", "struct", "subscript", "typealias",
            "var", "break", "case", "continue", "default", "defer", "do", "else",
            "fallthrough", "for", "guard", "if", "in", "repeat", "return", "switch",
            "where", "while", "as", "Any", "catch", "false", "is", "nil", "super",
            "self", "Self", "throw", "throws", "true", "try"
        ];
        return keywords.Contains(name) ? "`" + name + "`" : name;
    }
}
