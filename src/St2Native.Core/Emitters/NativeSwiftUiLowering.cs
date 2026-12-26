using System.Globalization;
using System.Text;
using St2Native.Core.AppIrBridge;
using St2Native.Core.Ast;
using St2Native.Core.Workspace;

namespace St2Native.Core.Emitters;

/// <summary>
/// Lowers TalkDSL method AST into typed Swift and SwiftUI.
/// </summary>
internal sealed class NativeSwiftUiLowering
{
    private static readonly HashSet<string> CatalogWidgets =
        BuiltInClassCatalog.All.Where(c => c.IsWidget).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

    private static readonly HashSet<string> SupportedWidgets = new(StringComparer.Ordinal)
    {
        "VerticalStack", "HorizontalStack", "WrapStack", "ResponsiveStack",
        "ScrollView", "Card", "Grid", "Overlay", "DockPanel", "AbsoluteLayout",
        "Label", "Button", "RaisedButton", "Image", "ImageButton", "Ellipse",
        "ListView", "TextField", "Switch", "CheckBox", "RadioButton", "Slider",
        "Stepper", "Picker", "ProgressBar", "Spinner", "ActivityIndicator",
        "Spacer", "DatePicker", "TimePicker", "WebView", "RefreshView",
        "SwipeView", "Flyout", "TabBar", "AvatarView", "Hamburger",
        "ModalLayer", "Line", "BoxView", "SearchBar", "Entry",
        "Video", "DrawingView", "DrawingPreview", "GraphicsView",
        "Polygon", "Polyline", "Path", "DoughnutChart", "RadialGaugeChart",
        "BarGaugeChart", "EasingCard", "EasingTrack", "CameraView",
        "BugBoard", "LifeBoard"
    };

    private readonly NativeComposeProgram _program;
    private readonly StringBuilder _sb = new();
    private int _indent;
    private readonly Dictionary<string, string> _locals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WidgetTree> _widgetLocals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StxNode> _viewExprLocals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _injectDictLocals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _openWidgetLocals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _widgetSlotParams = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _appLocals = new(StringComparer.Ordinal);
    private string _modelName = "state";
    private string _modelType;
    private string _dispatchName = "onAction";
    private string? _widgetExtraMod;
    private string _msgName = "msg";
    private bool _inView;
    private NativeComposeMethod? _method;

    public NativeSwiftUiLowering(NativeComposeProgram program)
    {
        _program = program;
        _modelType = program.AppModelType;
    }

    public string EmitLogicMethod(NativeComposeMethod method, string modelType)
    {
        Reset(method, modelType, inView: false);
        var parameters = LogicParams(method);
        var ret = SwiftReturn(ReturnType(method, modelType));
        Line($"func {method.KotlinName}({parameters}) -> {ret} {{");
        _indent++;
        foreach (var tmp in method.Body.Temporaries)
            _locals[tmp] = "Any?";
        EmitLogicStatements(method.Body.Statements, ret);
        if (!EndsWithReturn(method.Body.Statements) && ret != "Void")
            Line("return " + (_locals.ContainsKey(_modelName) ? Ident(_modelName) : "state"));
        _indent--;
        Line("}");
        return _sb.ToString();
    }

    public string EmitViewMethod(NativeComposeMethod method, string modelType)
    {
        Reset(method, modelType, inView: true);
        var isScreen = method.Node.Selector is "view:dispatch:" or "render:";
        if (isScreen)
        {
            Line($"struct {method.KotlinName}: View {{");
            _indent++;
            Line($"var model: {modelType}");
            Line("var dispatch: (Msg) -> Void");
            Line("var body: some View {");
            _indent++;
            Line("VStack(alignment: .leading, spacing: 0) {");
            _indent++;
            foreach (var tmp in method.Body.Temporaries)
                _locals[tmp] = "Any?";
            EmitViewStatements(method.Body.Statements);
            _indent--;
            Line("}");
            _indent--;
            Line("}");
            _indent--;
            Line("}");
            return _sb.ToString();
        }

        var parameters = ViewParams(method, modelType);
        Line("@ViewBuilder");
        Line($"func {method.KotlinName}({parameters}) -> some View {{");
        _indent++;
        Line("VStack(alignment: .leading, spacing: 0) {");
        _indent++;
        foreach (var tmp in method.Body.Temporaries)
            _locals[tmp] = "Any?";
        EmitViewStatements(method.Body.Statements);
        _indent--;
        Line("}");
        _indent--;
        Line("}");
        return _sb.ToString();
    }

    public string EmitInitFunction(NativeComposeApp app, string functionName, string modelType)
    {
        Reset(app.Init!, modelType, inView: false);
        Line($"func {functionName}() -> {modelType} {{");
        _indent++;
        var root = NativeComposeProgram.RootExpr(app.Init!.Body);
        if (root is StxDictionary dict)
        {
            Line($"return {modelType}(");
            _indent++;
            var fields = modelType == _program.AppModelType ? _program.Entry.Fields : app.Fields;
            for (var i = 0; i < fields.Count; i++)
            {
                var field = fields[i];
                var comma = i < fields.Count - 1 ? "," : "";
                var init = FindInit(dict, field.Name) ?? field.Initial;
                var expr = init is null ? NativeUiTypes.DefaultSwift(field.KotlinType) : LowerExpr(init, field.KotlinType);
                Line($"{Ident(field.Name)}: {expr}{comma}");
            }
            _indent--;
            Line(")");
        }
        else if (root is not null)
        {
            Line("return " + LowerExpr(root, modelType));
        }
        else
        {
            Line($"return {modelType}()");
        }
        _indent--;
        Line("}");
        return _sb.ToString();
    }

    private void Reset(NativeComposeMethod method, string modelType, bool inView)
    {
        _sb.Clear();
        _indent = 0;
        _locals.Clear();
        _widgetLocals.Clear();
        _viewExprLocals.Clear();
        _injectDictLocals.Clear();
        _openWidgetLocals.Clear();
        _widgetSlotParams.Clear();
        _appLocals.Clear();
        _declared.Clear();
        _method = method;
        _modelType = modelType;
        _inView = inView;
        _widgetExtraMod = null;
        foreach (var p in method.Node.Parameters)
        {
            var id = Ident(p);
            if (p is "model")
            {
                _modelName = id;
                _locals[p] = modelType;
            }
            else if (p is "dispatch")
            {
                _dispatchName = id;
                _locals[p] = "(Msg) -> Void";
            }
            else if (p is "msg")
            {
                _msgName = id;
                _locals[p] = "Msg";
            }
            else
            {
                if (inView && IsWidgetSlotParam(method, p))
                {
                    _widgetSlotParams.Add(p);
                    _locals[p] = "AnyView";
                }
                else
                    _locals[p] = GuessParamType(p, method);
            }
        }
        if (method.Node.Parameters.Contains("model"))
            _modelName = Ident("model");
        if (method.Node.Parameters.Contains("dispatch"))
            _dispatchName = Ident("dispatch");
    }

    private string LogicParams(NativeComposeMethod method)
    {
        var parts = new List<string>();
        foreach (var p in method.Node.Parameters)
        {
            if (p == "model") parts.Add($"_ {Ident(p)}: {_modelType}");
            else if (p == "msg") parts.Add($"_ {Ident(p)}: Msg");
            else parts.Add($"_ {Ident(p)}: {NativeUiTypes.SwiftType(GuessParamType(p, method))}");
        }
        return string.Join(", ", parts);
    }

    private string ViewParams(NativeComposeMethod method, string modelType)
    {
        var parts = new List<string>();
        foreach (var p in method.Node.Parameters)
        {
            if (p == "model") parts.Add($"_ {Ident(p)}: {modelType}");
            else if (p == "dispatch") parts.Add($"_ {Ident(p)}: @escaping (Msg) -> Void");
            else if (IsWidgetSlotParam(method, p)) parts.Add($"_ {Ident(p)}: AnyView");
            else parts.Add($"_ {Ident(p)}: {NativeUiTypes.SwiftType(GuessParamType(p, method))}");
        }
        if (method.Node.Parameters.All(p => p != "dispatch") && method.IsView)
            parts.Add("_ onAction: @escaping (Msg) -> Void");
        return string.Join(", ", parts);
    }

    private static bool IsWidgetSlotParam(NativeComposeMethod method, string name)
    {
        if (name is "model" or "dispatch" or "msg") return false;
        var found = false;
        void Visit(StxNode? node)
        {
            if (node is null || found) return;
            switch (node)
            {
                case StxSend { Selector: "add:", Arguments.Count: 1 } add
                    when add.Arguments[0] is StxVariable v && v.Name == name:
                    found = true;
                    return;
                case StxSend send:
                    Visit(send.Receiver);
                    foreach (var a in send.Arguments) Visit(a);
                    return;
                case StxCascade cascade:
                    Visit(cascade.Receiver);
                    foreach (var m in cascade.Messages)
                    {
                        if (m.Selector == "add:" && m.Arguments.Count == 1
                            && m.Arguments[0] is StxVariable cv && cv.Name == name)
                        {
                            found = true;
                            return;
                        }
                        foreach (var a in m.Arguments) Visit(a);
                    }
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Visit(s);
                    return;
                case StxAssign assign:
                    Visit(assign.Value);
                    return;
                case StxReturn ret:
                    Visit(ret.Value);
                    return;
            }
        }
        foreach (var s in method.Body.Statements) Visit(s);
        return found;
    }

    private string GuessParamType(string name, NativeComposeMethod method)
    {
        if (name is "page" or "dest" or "name" or "title") return "String";
        if (name is "item") return ListElement("items") ?? "Person";
        if (name is "items") return _program.FieldType("items");
        if (name is "group") return ListElement("groups") ?? ListElement("demoCatalog") ?? "DemoGroup";
        if (name is "demo") return NestedDemoType();
        if (name is "groups") return _program.FieldType("groups");
        return "Any?";
    }

    private string? ListElement(string field)
    {
        var t = _program.FieldType(field);
        return t.StartsWith("List<", StringComparison.Ordinal) && t.EndsWith('>') ? t[5..^1] : null;
    }

    private string NestedDemoType()
    {
        var group = ListElement("groups") ?? ListElement("demoCatalog");
        if (group is null) return "DemoItem";
        var rec = _program.Records.FirstOrDefault(r => r.Name == group);
        var demos = rec?.Fields.FirstOrDefault(f => f.Name == "demos")?.KotlinType;
        if (demos is not null && demos.StartsWith("List<", StringComparison.Ordinal))
            return demos[5..^1];
        return "DemoItem";
    }

    private string ReturnType(NativeComposeMethod method, string modelType)
    {
        if (method.Node.Selector is "update:model:" or "init") return modelType;
        if (method.Node.Selector.Contains("model:", StringComparison.Ordinal) && !method.IsView)
            return modelType;
        if (method.IsView) return "()";
        if (method.Node.Selector.StartsWith("hides", StringComparison.Ordinal)) return "Boolean";
        if (method.Node.Selector.Contains("Title", StringComparison.OrdinalIgnoreCase)
            || method.Node.Selector.StartsWith("pageTitle", StringComparison.Ordinal))
            return "String";
        if (method.Node.Parameters.Contains("model") && !method.IsView)
            return modelType;
        return "Any?";
    }

    private void EmitLogicStatements(IReadOnlyList<StxNode> statements, string ret)
    {
        foreach (var stmt in statements)
            EmitLogicStatement(stmt, ret);
    }

    private void EmitLogicStatement(StxNode stmt, string ret)
    {
        switch (stmt)
        {
            case StxAssign assign:
                if (_locals.GetValueOrDefault(assign.Name) is null or "Any?")
                {
                    // keep var
                }
                var assigned = LowerExpr(assign.Value, _locals.GetValueOrDefault(assign.Name));
                if (_locals.GetValueOrDefault(assign.Name) is null or "Any?" && !assignAlreadyDeclared(assign.Name))
                    Line($"var {Ident(assign.Name)} = {assigned}");
                else
                    Line($"{Ident(assign.Name)} = {assigned}");
                InferLocal(assign.Name, assign.Value);
                return;
            case StxReturn retNode:
                Line("return " + LowerExpr(retNode.Value, ret == "Any?" || ret == "Unit" ? null : ret));
                return;
            case StxSend send when send.Selector is "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:":
                EmitLogicIf(send, ret);
                return;
            default:
                var expr = LowerExpr(stmt, null);
                if (!string.IsNullOrWhiteSpace(expr) && expr != "()" && expr != "EmptyView()")
                    Line(expr);
                return;
        }
    }

    private void EmitLogicIf(StxSend send, string ret)
    {
        var cond = LowerExpr(send.Receiver, "Boolean");
        if (send.Selector == "ifTrue:")
        {
            Line($"if ({cond}) {{");
            _indent++;
            EmitLogicBlock(send.Arguments[0], ret);
            _indent--;
            Line("}");
            return;
        }
        if (send.Selector == "ifFalse:")
        {
            Line($"if (!({cond})) {{");
            _indent++;
            EmitLogicBlock(send.Arguments[0], ret);
            _indent--;
            Line("}");
            return;
        }
        Line($"if ({cond}) {{");
        _indent++;
        EmitLogicBlock(send.Arguments[0], ret);
        _indent--;
        Line("} else {");
        _indent++;
        EmitLogicBlock(send.Arguments[1], ret);
        _indent--;
        Line("}");
    }

    private void EmitLogicBlock(StxNode node, string ret)
    {
        if (node is not StxBlock block)
        {
            Line(LowerExpr(node, ret));
            return;
        }
        foreach (var tmp in block.Temporaries)
            _locals[tmp] = "Any?";
        foreach (var stmt in block.Statements)
            EmitLogicStatement(stmt, ret);
    }

    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);

    private bool assignAlreadyDeclared(string name)
    {
        if (_declared.Contains(name) || _method?.Node.Parameters.Contains(name) == true)
            return true;
        _declared.Add(name);
        return false;
    }

    private bool IsViewExpression(StxNode node)
    {
        node = Unwrap(node);
        if (TryBuildWidget(node, out _)) return true;
        if (node is StxVariable v) return _widgetLocals.ContainsKey(v.Name) || _viewExprLocals.ContainsKey(v.Name);
        if (node is StxSend send)
        {
            if (send.Selector is "applyToScroll:model:" or "view:dispatch:" or "add:" or "inject:into:")
                return true;
            if (send.Selector == "match:" && send.Arguments[0] is StxDictionary cases)
                return cases.Items.Any(item => TryMatchCase(item, out _, out var value) && IsViewExpression(value));
            if (send.Selector is "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:" or "ifFalse:ifTrue:")
                return send.Arguments.Any(IsViewExpression);
            if (IsViewHelperSend(send)) return true;
        }
        if (node is StxBlock block)
            return block.Statements.Any(IsViewExpression);
        if (node is StxReturn ret)
            return IsViewExpression(ret.Value);
        if (node is StxCascade) return true;
        return false;
    }

    private void RememberViewLocal(string name, StxNode value)
    {
        if (TryBuildWidget(value, out var tree))
        {
            _widgetLocals[name] = tree;
            return;
        }
        if (TryBindAppLocal(name, value))
        {
            Line($"let {Ident(name)} = {LowerExpr(value, null)}");
            _locals[name] = "String";
            return;
        }
        if (TryBindInjectDict(name, value))
            return;
        if (TryBindInjectField(name, value))
            return;
        if (IsViewExpression(value))
        {
            _viewExprLocals[name] = value;
            return;
        }
        Line($"let {Ident(name)} = {LowerExpr(value, null)}");
        InferLocal(name, value);
    }

    private void EmitViewStatements(IReadOnlyList<StxNode> statements)
    {
        for (var i = 0; i < statements.Count; i++)
        {
            var stmt = statements[i];
            var last = i == statements.Count - 1;
            var rest = statements.Skip(i + 1).ToList();
            switch (stmt)
            {
                case StxAssign assign:
                    RememberViewLocal(assign.Name, assign.Value);
                    break;
                case StxReturn ret:
                    EmitViewValue(ret.Value);
                    return;
                case StxSend send when send.Selector is "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:":
                    if (TryEmitViewEarlyReturnIf(send, rest))
                        return;
                    EmitViewIf(send);
                    break;
                case StxSend send when send.Selector == "add:" && send.Arguments.Count == 1:
                    EmitViewAdd(send);
                    break;
                default:
                    if (last) EmitViewValue(stmt);
                    else if (IsViewExpression(stmt))
                        EmitViewValue(stmt);
                    else
                    {
                        var expr = LowerExpr(stmt, null);
                        if (!string.IsNullOrWhiteSpace(expr))
                            Line(expr);
                    }
                    break;
            }
        }
    }

    private bool TryEmitViewEarlyReturnIf(StxSend send, IReadOnlyList<StxNode> rest)
    {
        var trueReturns = send.Selector is "ifTrue:" or "ifTrue:ifFalse:" && ViewBlockReturns(send.Arguments[0]);
        var falseReturns = send.Selector is "ifFalse:" && ViewBlockReturns(send.Arguments[0])
            || send.Selector is "ifTrue:ifFalse:" && send.Arguments.Count > 1 && ViewBlockReturns(send.Arguments[1]);
        if (!trueReturns && !falseReturns)
            return false;

        var cond = LowerExpr(send.Receiver, "Boolean");
        if (send.Selector == "ifTrue:")
        {
            Line($"if ({cond}) {{");
            _indent++;
            EmitViewBlock(send.Arguments[0]);
            _indent--;
            Line("} else {");
            _indent++;
            EmitViewStatements(rest);
            _indent--;
            Line("}");
            return true;
        }
        if (send.Selector == "ifFalse:")
        {
            Line($"if (!({cond})) {{");
            _indent++;
            EmitViewBlock(send.Arguments[0]);
            _indent--;
            Line("} else {");
            _indent++;
            EmitViewStatements(rest);
            _indent--;
            Line("}");
            return true;
        }

        Line($"if ({cond}) {{");
        _indent++;
        EmitViewBlock(send.Arguments[0]);
        _indent--;
        Line("} else {");
        _indent++;
        EmitViewBlock(send.Arguments[1]);
        _indent--;
        Line("}");
        if (!(trueReturns && falseReturns) && rest.Count > 0)
            EmitViewStatements(rest);
        return true;
    }

    private static bool ViewBlockReturns(StxNode node)
    {
        if (node is StxReturn) return true;
        if (node is StxBlock block)
            return block.Statements.Any(ViewBlockReturns);
        if (node is StxSend send && send.Selector is "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:")
            return send.Arguments.Any(ViewBlockReturns);
        return false;
    }

    private void EmitViewAdd(StxSend send)
    {
        if (TryBuildWidget(send.Arguments[0], out var child))
        {
            EmitWidget(child);
            return;
        }
        EmitViewValue(send.Arguments[0]);
    }

    private void EmitViewIf(StxSend send)
    {
        var cond = LowerExpr(send.Receiver, "Boolean");
        if (send.Selector == "ifTrue:")
        {
            Line($"if ({cond}) {{");
            _indent++;
            EmitViewBlock(send.Arguments[0]);
            _indent--;
            Line("}");
            return;
        }
        if (send.Selector == "ifFalse:")
        {
            Line($"if (!({cond})) {{");
            _indent++;
            EmitViewBlock(send.Arguments[0]);
            _indent--;
            Line("}");
            return;
        }
        Line($"if ({cond}) {{");
        _indent++;
        EmitViewBlock(send.Arguments[0]);
        _indent--;
        Line("} else {");
        _indent++;
        EmitViewBlock(send.Arguments[1]);
        _indent--;
        Line("}");
    }

    private void EmitViewBlock(StxNode node)
    {
        if (node is not StxBlock block)
        {
            EmitViewValue(node);
            return;
        }
        EmitViewStatements(block.Statements);
    }

    private void EmitViewValue(StxNode node)
    {
        node = Unwrap(node);
        if (node is StxLiteral { Kind: StxLiteralKind.Nil })
            return;
        if (node is StxVariable v && _widgetLocals.TryGetValue(v.Name, out var localTree))
        {
            if (_openWidgetLocals.Contains(v.Name))
            {
                _indent--;
                Line("}");
                _openWidgetLocals.Remove(v.Name);
                return;
            }
            EmitWidget(localTree);
            return;
        }
        if (node is StxVariable slot && _widgetSlotParams.Contains(slot.Name))
        {
            Line(Ident(slot.Name));
            return;
        }
        if (node is StxVariable paramSlot && _method?.Node.Parameters.Contains(paramSlot.Name) == true
            && paramSlot.Name is not ("model" or "dispatch" or "msg"))
        {
            return;
        }
        if (node is StxVariable ve && _viewExprLocals.TryGetValue(ve.Name, out var stored))
        {
            if (stored is StxVariable self && self.Name == ve.Name)
            {
                Line("EmptyView()");
                return;
            }
            EmitViewValue(stored);
            return;
        }
        if (TryEmitInject(node))
            return;
        if (TryBindInjectDict("_", node))
            return;
        if (node is StxSend send)
        {
            if (send.Selector is "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:")
            {
                EmitViewIf(send);
                return;
            }
            if (send.Selector == "add:" && send.Arguments.Count == 1)
            {
                EmitViewAdd(send);
                return;
            }
            if (send.Selector == "match:" && send.Arguments[0] is StxDictionary cases)
            {
                EmitViewMatch(send.Receiver, cases);
                return;
            }
            if (send.Selector == "applyToScroll:model:")
            {
                EmitViewValue(send.Arguments[0]);
                return;
            }
            if (IsViewHelperSend(send))
            {
                if (!TryInlineViewHelper(send))
                    Line(LowerViewCall(send));
                return;
            }
        }
        if (node is StxLiteral { Kind: StxLiteralKind.String } empty && string.IsNullOrEmpty(empty.Text))
            return;
        if (node is StxSend { Selector: "view:dispatch:", Arguments.Count: 2 } pageView)
        {
            Line(LowerDynamicPageView(pageView));
            return;
        }
        if (node is StxSend chrome && IsClassSide(chrome, out var chromeClass, out _)
            && chromeClass == "ModalPageChrome")
        {
            EmitViewValue(chrome.Arguments[0]);
            if (chrome.Arguments.Count > 1) EmitViewValue(chrome.Arguments[1]);
            return;
        }
        if (TryBuildWidget(node, out var tree))
        {
            EmitWidget(tree);
            return;
        }
        if (node is StxCascade cascade)
        {
            foreach (var msg in cascade.Messages)
            {
                if (msg.Selector == "add:" && msg.Arguments.Count == 1)
                    EmitViewAdd(new StxSend(cascade.Receiver, "add:", msg.Arguments));
            }
            return;
        }
        throw Fail("view expression", node);
    }

    private void EmitViewMatch(StxNode on, StxDictionary cases)
    {
        Line($"switch stString({LowerExpr(on, "String")}) {{");
        _indent++;
        foreach (var item in cases.Items)
        {
            if (!TryMatchCase(item, out var key, out var value))
                throw Fail("match case", item);
            if (key == "_")
                Line("default:");
            else
                Line($"case \"{Escape(key)}\":");
            _indent++;
            EmitViewBlock(value);
            _indent--;
        }
        if (!cases.Items.Any(item => TryMatchCase(item, out var key, out _) && key == "_"))
        {
            Line("default:");
            _indent++;
            Line("EmptyView()");
            _indent--;
        }
        _indent--;
        Line("}");
    }

    private bool TryEmitInject(StxNode node)
    {
        node = Unwrap(node);
        if (node is not StxSend { Selector: "inject:into:", Arguments.Count: 2 } send)
            return false;
        if (send.Arguments[1] is not StxBlock { Parameters.Count: 2 } block)
            return false;

        var acc = block.Parameters[0];
        var item = block.Parameters[1];
        var itemType = ElementTypeOf(send.Receiver);
        _locals[item] = itemType;
        _locals[acc] = "Widget";

        if (TryEmitDictInject(send, acc, item, itemType))
            return true;

        var seedIsLocal = send.Arguments[0] is StxVariable seedVar
            && (_widgetLocals.ContainsKey(seedVar.Name) || _locals.ContainsKey(seedVar.Name));
        WidgetTree? seed = null;
        if (!seedIsLocal && !TryBuildWidget(send.Arguments[0], out seed))
            return false;

        if (seed is not null)
        {
            EmitLayoutOpen(seed);
            _indent++;
            foreach (var child in seed.Children)
                EmitWidget(child);
        }
        Line($"ForEach(Array(stArray({LowerExpr(send.Receiver, null)}).enumerated()), id: \\.offset) {{ _, {Ident(item)} in");
        _indent++;
        foreach (var stmt in block.Statements)
            EmitInjectStatement(stmt, acc);
        _indent--;
        Line("}");
        if (seed is not null)
        {
            _indent--;
            Line("}");
        }
        return true;
    }

    private bool TryBindInjectDict(string name, StxNode value)
    {
        value = Unwrap(value);
        if (value is not StxSend { Selector: "inject:into:", Arguments.Count: 2 } send)
            return false;
        if (send.Arguments[0] is not StxDictionary)
            return false;
        if (send.Arguments[1] is not StxBlock { Parameters.Count: 2 } block)
            return false;
        if (!TryEmitDictInject(send, block.Parameters[0], block.Parameters[1], ElementTypeOf(send.Receiver)))
            return false;
        if (_injectDictLocals.TryGetValue(block.Parameters[0], out var fields))
            _injectDictLocals[name] = fields;
        return true;
    }

    private bool TryBindInjectField(string name, StxNode value)
    {
        value = Unwrap(value);
        if (value is not StxSend { Selector: "at:", Arguments.Count: 1 } send)
            return false;
        if (send.Receiver is not StxVariable recv || !_injectDictLocals.TryGetValue(recv.Name, out var fields))
            return false;
        if (send.Arguments[0] is not StxLiteral { Kind: StxLiteralKind.Symbol } key)
            return false;
        if (!fields.TryGetValue(key.Text, out var field))
            return false;
        if (_widgetLocals.TryGetValue(field, out var tree) || _openWidgetLocals.Contains(field))
        {
            if (_widgetLocals.TryGetValue(field, out tree!))
                _widgetLocals[name] = tree;
            if (_openWidgetLocals.Contains(field))
            {
                _openWidgetLocals.Add(name);
                _widgetLocals[name] = _widgetLocals[field];
            }
            return true;
        }
        Line($"let {Ident(name)} = {field}");
        _locals[name] = "Any?";
        return true;
    }

    private bool TryEmitDictInject(StxSend send, string acc, string item, string itemType)
    {
        if (send.Arguments[0] is not StxDictionary seed)
            return false;
        WidgetTree? layout = null;
        string? layoutKey = null;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in seed.Items)
        {
            if (!TryDictEntry(entry, out var key, out var value))
                return false;
            if (TryBuildWidget(value, out var tree))
            {
                layout = tree;
                layoutKey = key;
                continue;
            }
            var local = Ident(acc + "_" + key);
            Line($"var {local} = {LowerExpr(value, null)}");
            fields[key] = local;
            _locals[local] = "Any?";
        }
        if (layout is null || layoutKey is null)
            return false;

        EmitLayoutOpen(layout);
        _indent++;
        foreach (var child in layout.Children)
            EmitWidget(child);
        _locals[item] = itemType;
        _locals[acc] = "Any?";
        _injectDictLocals[acc] = fields;
        fields[layoutKey] = layoutKey;
        _widgetLocals[layoutKey] = layout;
        Line($"ForEach(Array(stArray({LowerExpr(send.Receiver, null)}).enumerated()), id: \\.offset) {{ _, {Ident(item)} in");
        _indent++;
        foreach (var stmt in send.Arguments[1] is StxBlock block ? block.Statements : Array.Empty<StxNode>())
            EmitDictInjectStatement(stmt, acc, layoutKey);
        _indent--;
        Line("}");
        _openWidgetLocals.Add(layoutKey);
        _injectDictLocals[acc] = fields;
        return true;
    }

    private void EmitDictInjectStatement(StxNode stmt, string acc, string layoutKey)
    {
        stmt = Unwrap(stmt);
        switch (stmt)
        {
            case StxAssign assign:
                if (TryBindInjectField(assign.Name, assign.Value))
                    return;
                if (assign.Value is StxVariable v && _widgetLocals.ContainsKey(v.Name))
                {
                    _widgetLocals[assign.Name] = _widgetLocals[v.Name];
                    if (_openWidgetLocals.Contains(v.Name))
                        _openWidgetLocals.Add(assign.Name);
                    return;
                }
                Line($"let {Ident(assign.Name)} = {LowerExpr(assign.Value, null)}");
                InferLocal(assign.Name, assign.Value);
                return;
            case StxSend { Selector: "at:put:", Arguments.Count: 2 } put
                when put.Receiver is StxVariable recv && recv.Name == acc
                    && put.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Symbol } key
                    && _injectDictLocals.TryGetValue(acc, out var fields)
                    && fields.TryGetValue(key.Text, out var dest)
                    && dest != layoutKey:
                Line($"{dest} = {LowerExpr(put.Arguments[1], null)}");
                return;
            case StxSend { Selector: "add:", Arguments.Count: 1 } add
                when add.Receiver is StxVariable rows && (_widgetLocals.ContainsKey(rows.Name) || rows.Name == layoutKey):
                EmitViewAdd(add);
                return;
            case StxSend send when send.Selector is "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:":
                EmitDictInjectIf(send, acc, layoutKey);
                return;
            default:
                if (stmt is StxVariable v2 && v2.Name == acc) return;
                EmitViewValue(stmt);
                return;
        }
    }

    private void EmitDictInjectIf(StxSend send, string acc, string layoutKey)
    {
        var cond = LowerExpr(send.Receiver, "Boolean");
        void Body(StxNode node)
        {
            if (node is StxBlock block)
            {
                foreach (var stmt in block.Statements)
                    EmitDictInjectStatement(stmt, acc, layoutKey);
            }
            else EmitDictInjectStatement(node, acc, layoutKey);
        }
        if (send.Selector == "ifTrue:")
        {
            Line($"if ({cond}) {{");
            _indent++;
            Body(send.Arguments[0]);
            _indent--;
            Line("}");
            return;
        }
        if (send.Selector == "ifFalse:")
        {
            Line($"if (!({cond})) {{");
            _indent++;
            Body(send.Arguments[0]);
            _indent--;
            Line("}");
            return;
        }
        Line($"if ({cond}) {{");
        _indent++;
        Body(send.Arguments[0]);
        _indent--;
        Line("} else {");
        _indent++;
        Body(send.Arguments[1]);
        _indent--;
        Line("}");
    }

    private static bool TryDictEntry(StxNode item, out string key, out StxNode value)
    {
        if (AppIrTalkDslCodec.IsAssociation(item, out key, out value))
            return true;
        if (item is StxSend { Selector: "->", Arguments.Count: 1 } send)
        {
            key = send.Receiver switch
            {
                StxLiteral lit => lit.Text,
                StxVariable v => v.Name,
                _ => ""
            };
            value = send.Arguments[0];
            return key.Length > 0;
        }
        key = "";
        value = item;
        return false;
    }

    private void EmitInjectStatement(StxNode stmt, string acc)
    {
        stmt = Unwrap(stmt);
        switch (stmt)
        {
            case StxAssign assign:
                if (assign.Value is StxSend { Selector: "inject:into:" })
                {
                    if (!TryEmitInject(assign.Value))
                        throw Fail("view inject", assign.Value);
                    _locals[assign.Name] = "Widget";
                    return;
                }
                if (assign.Value is StxSend { Selector: "add:", Arguments.Count: 1 } added)
                {
                    EmitViewAdd(added);
                    _locals[assign.Name] = "Widget";
                    return;
                }
                if (TryBuildWidget(assign.Value, out var tree))
                {
                    _widgetLocals[assign.Name] = tree;
                    return;
                }
                Line($"let {Ident(assign.Name)} = {LowerExpr(assign.Value, null)}");
                InferLocal(assign.Name, assign.Value);
                return;
            case StxSend { Selector: "add:", Arguments.Count: 1 } add
                when add.Receiver is StxVariable v && v.Name == acc:
                EmitViewValue(add.Arguments[0]);
                return;
            case StxSend send when send.Selector is "ifTrue:" or "ifTrue:ifFalse:":
                EmitViewIf(send);
                return;
            default:
                if (stmt is StxVariable v2 && v2.Name == acc) return;
                EmitViewValue(stmt);
                return;
        }
    }

    private void EmitLayoutOpen(WidgetTree seed)
    {
        var spacing = Pt(seed.Prop("spacing") ?? "0");
        if (seed.Kind is "HorizontalStack")
        {
            Line($"HStack(alignment: .center, spacing: {spacing}) {{");
            return;
        }
        Line($"VStack(alignment: .leading, spacing: {spacing}) {{");
    }

    private void EmitWidget(WidgetTree tree)
    {
        if (tree.Kind == "HelperCall")
        {
            if (tree.HelperCall is not null) Line(tree.HelperCall);
            else if (tree.HelperExpr is not null) EmitViewValue(tree.HelperExpr);
            return;
        }
        if (!SupportedWidgets.Contains(tree.Kind) && CatalogWidgets.Contains(tree.Kind))
            throw new NativeComposeException($"NativeUI cannot lower widget '{tree.Kind}' yet.");
        if (!CatalogWidgets.Contains(tree.Kind) && tree.Kind != "Widget")
            throw new NativeComposeException($"NativeUI cannot lower unknown widget '{tree.Kind}'.");

        var mods = WidgetMods(tree);
        switch (tree.Kind)
        {
            case "VerticalStack":
            case "ResponsiveStack":
                Line($"VStack(alignment: .leading, spacing: {Pt(tree.Prop("spacing") ?? "0")}) {{");
                _indent++;
                foreach (var c in tree.Children) EmitWidget(c);
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            case "HorizontalStack":
            case "WrapStack":
                Line($"HStack(alignment: .center, spacing: {Pt(tree.Prop("spacing") ?? "0")}) {{");
                _indent++;
                foreach (var c in tree.Children) EmitWidget(c);
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            case "ScrollView":
                Line("ScrollView {");
                _indent++;
                Line("VStack(alignment: .leading, spacing: 0) {");
                _indent++;
                foreach (var c in tree.Children) EmitWidget(c);
                _indent--;
                Line("}");
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            case "Card":
                EmitCard(tree, mods);
                return;
            case "Overlay":
            case "AbsoluteLayout":
            case "ModalLayer":
                Line("ZStack {");
                _indent++;
                foreach (var c in tree.Children)
                {
                    var align = Align(c);
                    if (align is not null)
                    {
                        Line($"ZStack(alignment: {align}) {{");
                        _indent++;
                        EmitWidget(c);
                        _indent--;
                        Line("}");
                    }
                    else EmitWidget(c);
                }
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            case "DockPanel":
                EmitDock(tree, mods);
                return;
            case "Grid":
                EmitGrid(tree, mods);
                return;
            case "Label":
                EmitLabel(tree, mods);
                return;
            case "Button":
            case "RaisedButton":
                Line($"Button(action: {{ {ClickAction(tree)} }}) {{");
                _indent++;
                Line($"Text(stString({LowerProp(tree, "text", "\"Button\"")}))");
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            case "Image":
            case "ImageButton":
            case "AvatarView":
                EmitImage(tree, mods);
                return;
            case "Ellipse":
                Line($"Circle().fill(parseColor(stString({LowerProp(tree, "fill", "\"#000000\"")})))");
                Line($".frame(width: {Pt(tree.Prop("width") ?? "8")}, height: {Pt(tree.Prop("height") ?? "8")})");
                ApplyMods(mods);
                return;
            case "ListView":
                EmitListView(tree, mods);
                return;
            case "TextField":
            case "Entry":
            case "SearchBar":
                Line($"TalkTextField(text: stString({LowerProp(tree, "text", "\"\"")}), onChange: {{ newValue in {TextChange(tree)} }})");
                ApplyMods(mods);
                return;
            case "Switch":
                Line($"Toggle(\"\", isOn: .constant({LowerProp(tree, "isOn", "false")}))");
                Line($".onChange(of: {LowerProp(tree, "isOn", "false")}) {{ _ in {ToggleAction(tree)} }}");
                ApplyMods(mods);
                return;
            case "CheckBox":
                Line($"Toggle(isOn: .constant({LowerProp(tree, "isChecked", "false")})) {{ EmptyView() }}");
                Line(".toggleStyle(.switch)");
                ApplyMods(mods);
                return;
            case "Slider":
                Line($"Slider(value: .constant(stDouble({LowerProp(tree, "value", "0")})))");
                ApplyMods(mods);
                return;
            case "ProgressBar":
                Line("ProgressView()");
                ApplyMods(mods);
                return;
            case "Spinner":
            case "ActivityIndicator":
                Line("ProgressView()");
                ApplyMods(mods);
                return;
            case "Spacer":
                Line($"Spacer().frame(height: {Pt(tree.Prop("height") ?? "8")})");
                ApplyMods(mods);
                return;
            case "WebView":
                Line($"TalkWebView(source: stString({LowerProp(tree, "source", "\"\"")}))");
                ApplyMods(mods);
                return;
            case "Picker":
                Line($"Text(stString({LowerProp(tree, "title", "\"Picker\"")}))");
                ApplyMods(mods);
                return;
            case "DatePicker":
                Line("DatePicker(\"\", selection: .constant(Date()), displayedComponents: .date).labelsHidden()");
                ApplyMods(mods);
                return;
            case "TimePicker":
                Line("DatePicker(\"\", selection: .constant(Date()), displayedComponents: .hourAndMinute).labelsHidden()");
                ApplyMods(mods);
                return;
            case "Stepper":
                Line($"Stepper(value: .constant(stDouble({LowerProp(tree, "value", "0")}))) {{ EmptyView() }}");
                ApplyMods(mods);
                return;
            case "RadioButton":
                Line($"Toggle(isOn: .constant({LowerProp(tree, "isChecked", "false")})) {{ Text(stString({LowerProp(tree, "text", "\"\"")})) }}");
                ApplyMods(mods);
                return;
            case "RefreshView":
            case "SwipeView":
            case "Flyout":
            case "TabBar":
            case "Hamburger":
                Line("VStack(alignment: .leading, spacing: 0) {");
                _indent++;
                foreach (var c in tree.Children) EmitWidget(c);
                if (tree.Children.Count == 0)
                    Line($"Text(\"{tree.Kind}\")");
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            case "Line":
                Line("Rectangle().fill(parseColor(\"#E3E0EC\")).frame(height: 1)");
                ApplyMods(mods);
                return;
            case "BoxView":
                Line($"Rectangle().fill(parseColor(stString({LowerProp(tree, "color", "\"#000000\"")})))");
                ApplyMods(mods);
                return;
            case "Video":
            case "DrawingView":
            case "DrawingPreview":
            case "GraphicsView":
            case "Polygon":
            case "Polyline":
            case "Path":
            case "DoughnutChart":
            case "RadialGaugeChart":
            case "BarGaugeChart":
            case "EasingCard":
            case "EasingTrack":
            case "CameraView":
            case "BugBoard":
            case "LifeBoard":
                Line("VStack(alignment: .leading, spacing: 0) {");
                _indent++;
                foreach (var c in tree.Children) EmitWidget(c);
                if (tree.Children.Count == 0)
                    Line($"RoundedRectangle(cornerRadius: 8).stroke(parseColor(\"#E3E0EC\")).frame(height: 48).overlay(Text(\"{tree.Kind}\").font(.caption))");
                _indent--;
                Line("}");
                ApplyMods(mods);
                return;
            default:
                throw new NativeComposeException($"NativeUI cannot lower widget '{tree.Kind}'.");
        }
    }

    private void EmitCard(WidgetTree tree, List<string> mods)
    {
        var bg = tree.PropNodes.TryGetValue("backgroundColor", out var bgNode)
            ? $"parseColor(stString({LowerExpr(bgNode, "String")}))"
            : tree.PropNodes.ContainsKey("backgroundBrushStart")
                ? "Color.clear"
                : "Color(.secondarySystemBackground)";
        var radius = Pt(tree.Prop("cornerRadius") ?? "12");
        var pad = tree.Prop("padding");
        Line("VStack(alignment: .leading, spacing: 0) {");
        _indent++;
        if (tree.Children.Count == 1) EmitWidget(tree.Children[0]);
        else
        {
            foreach (var c in tree.Children) EmitWidget(c);
        }
        _indent--;
        Line("}");
        if (pad is not null)
            Line($".padding({Padding(pad)})");
        Line($".background({bg})");
        if (tree.PropNodes.ContainsKey("backgroundBrushStart"))
        {
            var a = LowerProp(tree, "backgroundBrushStart", "\"#000000\"");
            var b = LowerProp(tree, "backgroundBrushMid", a);
            var c = LowerProp(tree, "backgroundBrushEnd", b);
            Line($".background(LinearGradient(colors: [parseColor(stString({a})), parseColor(stString({b})), parseColor(stString({c}))], startPoint: .topLeading, endPoint: .bottomTrailing))");
        }
        Line($".clipShape(RoundedRectangle(cornerRadius: {radius}))");
        var thickness = tree.Prop("borderThickness");
        if (thickness is not null && thickness is not "0" and not "0.0")
        {
            var borderColor = tree.PropNodes.TryGetValue("borderColor", out var borderNode)
                ? $"parseColor(stString({LowerExpr(borderNode, "String")}))"
                : "parseColor(\"#E3E0EC\")";
            Line($".overlay(RoundedRectangle(cornerRadius: {radius}).stroke({borderColor}, lineWidth: {Pt(thickness)}))");
        }
        if (tree.Blocks.ContainsKey("onTap"))
            Line($".onTapGesture {{ {ClickAction(tree)} }}");
        ApplyMods(mods);
    }

    private void EmitDock(WidgetTree tree, List<string> mods)
    {
        if (tree.PropNodes.TryGetValue("backgroundColor", out var bgNode))
            mods.Insert(0, $".background(parseColor(stString({LowerExpr(bgNode, "String")})))");
        Line("VStack(alignment: .leading, spacing: 0) {");
        _indent++;
        var top = tree.Children.Where(c => (c.Prop("dock") ?? "").Contains("top")).ToList();
        var bottom = tree.Children.Where(c => (c.Prop("dock") ?? "").Contains("bottom")).ToList();
        var rest = tree.Children.Except(top).Except(bottom).ToList();
        foreach (var c in top) EmitWidget(c);
        if (rest.Any(c => (c.Prop("dock") ?? "") is "left" or "right" || rest.Count > 1 && rest.Any(x => x.Prop("dock") is "left" or "right")))
        {
            Line("HStack(alignment: .center, spacing: 0) {");
            _indent++;
            var fillChild = rest.LastOrDefault(c => (c.Prop("dock") ?? "") is not "left" and not "right");
            foreach (var c in rest)
            {
                if (c == fillChild)
                {
                    _widgetExtraMod = ".frame(maxWidth: .infinity)";
                    EmitWidget(c);
                    _widgetExtraMod = null;
                }
                else EmitWidget(c);
            }
            _indent--;
            Line("}");
            Line(".frame(maxWidth: .infinity, minHeight: 44)");
        }
        else
        {
            Line("VStack(alignment: .leading, spacing: 0) {");
            _indent++;
            foreach (var c in rest) EmitWidget(c);
            _indent--;
            Line("}");
            Line(".frame(maxWidth: .infinity)");
        }
        foreach (var c in bottom) EmitWidget(c);
        _indent--;
        Line("}");
        if (tree.Flag("fillHeight") || tree.Prop("fillHeight") is "true" or "True")
            Line(".frame(maxWidth: .infinity, maxHeight: .infinity)");
        else
            Line(".frame(maxWidth: .infinity)");
        ApplyMods(mods);
    }

    private void EmitGrid(WidgetTree tree, List<string> mods)
    {
        var cols = tree.Prop("columns") ?? "1";
        var rows = tree.Prop("rows") ?? "0";
        var colW = tree.Prop("columnWidths") ?? "\"*\"";
        var rowH = tree.Prop("rowHeights") ?? "\"*\"";
        Line($"TalkGrid(columns: {cols}, rows: {rows}, columnWidths: {QuoteIfNeeded(colW)}, rowHeights: {QuoteIfNeeded(rowH)}, spacing: {Pt(tree.Prop("spacing") ?? "0")}) {{");
        _indent++;
        var autoCol = 0;
        var autoRow = 0;
        var colCount = int.TryParse(cols, out var cc) ? Math.Max(cc, 1) : 1;
        foreach (var child in tree.Children)
        {
            var row = child.Prop("row") ?? autoRow.ToString(CultureInfo.InvariantCulture);
            var col = child.Prop("column") ?? autoCol.ToString(CultureInfo.InvariantCulture);
            var rs = child.Prop("rowSpan") ?? "1";
            var cs = child.Prop("columnSpan") ?? "1";
            var hAlign = (child.Prop("alignment") ?? "start").Trim('"', '#');
            var vAlign = (child.Prop("verticalAlignment") ?? "start").Trim('"', '#');
            Line($"TalkGridItem(row: {row}, column: {col}, rowSpan: {rs}, columnSpan: {cs}, hAlign: \"{hAlign}\", vAlign: \"{vAlign}\") {{");
            _indent++;
            EmitWidget(child);
            _indent--;
            Line("}");
            autoCol++;
            if (autoCol >= colCount) { autoCol = 0; autoRow++; }
        }
        _indent--;
        Line("}");
        ApplyMods(mods);
    }

    private void EmitLabel(WidgetTree tree, List<string> mods)
    {
        var text = LowerProp(tree, "text", "\"\"");
        var color = tree.PropNodes.TryGetValue("color", out var cNode)
            ? $"parseColor(stString({LowerExpr(cNode, "String")}))"
            : "Color.primary";
        var size = tree.Prop("fontSize") ?? "14";
        var font = tree.PropNodes.TryGetValue("fontFamily", out var fNode) ? LowerExpr(fNode, "String") : "\"\"";
        var align = (tree.Prop("alignment") ?? "").Trim('"');
        var textAlign = align.Contains("center") ? ".center" : align.Contains("end") ? ".trailing" : ".leading";
        var spacing = tree.Prop("characterSpacing");
        Line($"Text(stString({text}))");
        Line($".foregroundColor({color})");
        Line($".font(appFont(stString({font}), size: {Pt(size)}))");
        Line($".multilineTextAlignment({textAlign})");
        if (spacing is not null)
            Line($".kerning({spacing})");
        ApplyMods(mods);
    }

    private void EmitImage(WidgetTree tree, List<string> mods)
    {
        var source = LowerProp(tree, "source", "\"\"");
        Line($"TalkImage(source: stString({source}))");
        ApplyMods(mods);
    }

    private void EmitListView(WidgetTree tree, List<string> mods)
    {
        var items = tree.PropNodes.TryGetValue("items", out var node) ? LowerExpr(node, null) : "[Any]()";
        Line("VStack(alignment: .leading, spacing: 0) {");
        _indent++;
        var elem = tree.PropNodes.TryGetValue("items", out var itemsNode) ? TypeOf(itemsNode) : null;
        var title = elem is not null && elem.StartsWith("List<", StringComparison.Ordinal)
            && _program.Records.FirstOrDefault(r => r.Name == elem[5..^1])?.Fields.Any(f => f.Name == "name") == true
            ? "stString(item.name)"
            : "listItemTitle(item)";
        Line($"ForEach(Array(stArray({items}).enumerated()), id: \\.offset) {{ index, item in");
        _indent++;
        Line($"Text({title})");
        Line(".font(.system(size: 17))");
        Line(".frame(maxWidth: .infinity, alignment: .leading)");
        Line(".padding(.horizontal, 16)");
        Line(".padding(.vertical, 12)");
        Line($"if index != stArray({items}).count - 1 {{");
        _indent++;
        Line("Rectangle().fill(parseColor(\"{AppThemeBinding Light=#E3E0EC, Dark=#353146}\")).frame(height: 1)");
        _indent--;
        Line("}");
        _indent--;
        Line("}");
        _indent--;
        Line("}");
        ApplyMods(mods);
    }

    private List<string> WidgetMods(WidgetTree tree)
    {
        var mods = new List<string>();
        if (tree.Prop("margin") is { } margin) mods.Add(PaddingMod(margin));
        if (tree.Prop("padding") is { } pad && tree.Kind is not "Card") mods.Add(PaddingMod(pad));
        if (tree.Prop("width") is { } w) mods.Add($".frame(width: {Pt(w)})");
        if (tree.Prop("height") is { } h) mods.Add($".frame(height: {Pt(h)})");
        var fills = tree.Flag("fillWidth") || tree.Flag("fillHeight")
            || tree.Prop("fillWidth") is "true" or "True"
            || tree.Prop("fillHeight") is "true" or "True"
            || tree.Kind is "Card" or "ListView" or "ScrollView" or "Grid" or "DockPanel" or "Border";
        if (fills && tree.Prop("width") is null)
            mods.Add(".frame(maxWidth: .infinity)");
        if (!string.IsNullOrEmpty(_widgetExtraMod))
            mods.Add(_widgetExtraMod);
        if (tree.Kind is not "Card" and not "Button" and not "RaisedButton"
            && (tree.Blocks.ContainsKey("onTap") || tree.Blocks.ContainsKey("onClick")))
            mods.Add($".onTapGesture {{ {ClickAction(tree)} }}");
        return mods;
    }

    private void ApplyMods(List<string> mods)
    {
        foreach (var mod in mods)
            Line(mod);
    }

    private string ClickAction(WidgetTree tree)
    {
        if (!tree.Blocks.TryGetValue("onTap", out var block) && !tree.Blocks.TryGetValue("onClick", out block))
            return "";
        return LowerDispatchBlock(block);
    }

    private string TextChange(WidgetTree tree)
    {
        if (!tree.Blocks.TryGetValue("onTextChanged", out var block)
            && !tree.Blocks.TryGetValue("onChange", out block)
            && !tree.Blocks.TryGetValue("onSubmit", out block))
            return "";
        var action = LowerDispatchBlock(block);
        if (string.IsNullOrWhiteSpace(action)) return "";
        if (action.Contains("value:", StringComparison.Ordinal) || action.Contains("value =", StringComparison.Ordinal))
            return action;
        var close = action.LastIndexOf(')');
        if (close < 0) return action;
        var open = action.LastIndexOf('(', close);
        if (open < 0) return action;
        var inner = action[(open + 1)..close].Trim();
        var insert = inner.Length == 0 ? "value: newValue" : ", value: newValue";
        return action[..open] + "(" + inner + insert + action[close..];
    }

    private string WithTap(WidgetTree tree, string modifier)
    {
        return modifier;
    }

    private string ToggleAction(WidgetTree tree)
    {
        if (!tree.Blocks.TryGetValue("onToggled", out var block)
            && !tree.Blocks.TryGetValue("onChanged", out block)
            && !tree.Blocks.TryGetValue("onChange", out block))
            return "";
        return LowerDispatchBlock(block);
    }

    private string LowerDispatchBlock(StxNode node)
    {
        if (node is StxBlock { Statements.Count: 1 } block)
            return LowerDispatchExpr(block.Statements[0] is StxReturn r ? r.Value : block.Statements[0]);
        return "";
    }

    private string LowerDispatchExpr(StxNode node)
    {
        node = Unwrap(node);
        if (node is StxSend { Selector: "value:", Arguments.Count: 1 } send
            && send.Receiver is StxVariable v && (v.Name == "dispatch" || v.Name == _dispatchName))
            return $"{Ident(_dispatchName == "dispatch" ? "dispatch" : _dispatchName)}({LowerMsg(send.Arguments[0])})";
        return LowerExpr(node, null);
    }

    private string LowerMsg(StxNode node)
    {
        node = Unwrap(node);
        if (node is StxLiteral { Kind: StxLiteralKind.Symbol } sym)
        {
            var shape0 = _program.Messages.FirstOrDefault(m => m.Name == sym.Text);
            if (shape0 is { PayloadFields.Count: > 0 })
                return PayloadMsg(sym.Text);
            return "Msg." + StandaloneMvuAnalyzer.Pascal(sym.Text);
        }
        if (node is StxDictionary dict)
        {
            string? typeLit = null;
            string? typeExpr = null;
            var args = new List<string>();
            foreach (var item in dict.Items)
            {
                if (!AppIrTalkDslCodec.IsAssociation(item, out var key, out var value)) continue;
                if (key == "type" && value is StxLiteral { Kind: StxLiteralKind.Symbol } t)
                    typeLit = t.Text;
                else if (key == "type")
                    typeExpr = LowerExpr(value, "String");
                else
                    args.Add($"{StandaloneMvuAnalyzer.Camel(key)}: stString({LowerExpr(value, "String")})");
            }
            if (typeLit is null && typeExpr is null) throw Fail("message", node);
            if (typeLit is null)
                return DynamicMsg(typeExpr!, args);
            var pascal = StandaloneMvuAnalyzer.Pascal(typeLit);
            var shape = _program.Messages.FirstOrDefault(m => m.Name == typeLit);
            if (shape is null || shape.PayloadFields.Count == 0)
                return "Msg." + pascal;
            return $"Msg.{pascal}({string.Join(", ", args)})";
        }
        return DynamicMsg(LowerExpr(node, null), []);
    }

    private string DynamicMsg(string typeExpr, List<string> args)
    {
        var branches = _program.Messages.Select(m =>
        {
            var p = StandaloneMvuAnalyzer.Pascal(m.Name);
            var call = m.PayloadFields.Count == 0 ? "Msg." + p : $"Msg.{p}({string.Join(", ", args)})";
            return $"\"{m.Name}\" -> {call}";
        }).ToList();
        var fallback = _program.Messages.FirstOrDefault() is { } first
            ? PayloadMsg(first.Name)
            : "Msg.NoOp";
        if (branches.Count == 0)
            return fallback;
        return "stDynamicMsg(stString(" + typeExpr + "), [" + string.Join(", ", _program.Messages.Select(m => "\"" + m.Name + "\"")) + "])";
    }

    private string PayloadMsg(string name)
    {
        var pascal = StandaloneMvuAnalyzer.Pascal(name);
        var shape = _program.Messages.FirstOrDefault(m => m.Name == name);
        if (shape is null || shape.PayloadFields.Count == 0)
            return "Msg." + pascal;
        var args = string.Join(", ", shape.PayloadFields.Select(f => StandaloneMvuAnalyzer.Camel(f) + ": \"\""));
        return $"Msg.{pascal}({args})";
    }

    private string LowerProp(WidgetTree tree, string name, string fallback)
        => tree.PropNodes.TryGetValue(name, out var node) ? LowerExpr(node, null) : fallback;

    public string LowerExpr(StxNode node, string? expected)
    {
        node = Unwrap(node);
        switch (node)
        {
            case StxLiteral lit:
                return LowerLiteral(lit, expected);
            case StxVariable v:
                return LowerVariable(v);
            case StxLiteralArray arr:
                return LowerList(arr.Elements, expected);
            case StxBraceArray brace:
                return LowerList(brace.Items, expected);
            case StxDictionary dict:
                return LowerDict(dict, expected);
            case StxBlock block:
                return LowerBlockExpr(block, expected);
            case StxSend send:
                return LowerSend(send, expected);
            case StxCascade cascade:
                if (TryBuildWidget(cascade, out _))
                    throw Fail("widget in expression context", cascade);
                return LowerExpr(cascade.Receiver, expected);
            case StxAssign assign:
                return $"{Ident(assign.Name)} = {LowerExpr(assign.Value, expected)}";
            case StxReturn ret:
                return LowerExpr(ret.Value, expected);
            default:
                throw Fail("expression", node);
        }
    }

    private string LowerLiteral(StxLiteral lit, string? expected)
    {
        switch (lit.Kind)
        {
            case StxLiteralKind.True: return "true";
            case StxLiteralKind.False: return "false";
            case StxLiteralKind.Nil: return expected == "Boolean" ? "false" : "nil";
            case StxLiteralKind.Integer: return lit.Text;
            case StxLiteralKind.Float: return lit.Text.Contains('.') ? lit.Text : lit.Text + ".0";
            case StxLiteralKind.String:
                return "\"" + Escape(lit.Text) + "\"";
            case StxLiteralKind.Symbol:
                if (lit.Text is "white") return "\"#FFFFFF\"";
                if (lit.Text is "black") return "\"#000000\"";
                if (expected == "Boolean") return lit.Text;
                return "\"" + Escape(lit.Text) + "\"";
            default:
                return "\"" + Escape(lit.Text) + "\"";
        }
    }

    private string LowerVariable(StxVariable v)
    {
        if (v.Name is "nil") return "nil";
        if (v.Name is "true") return "true";
        if (v.Name is "false") return "false";
        if (v.Name is "self" or "super") return "self";
        if (_locals.ContainsKey(v.Name) || v.Name is "model" or "dispatch" or "msg")
            return Ident(v.Name);
        if (IsAppClass(v.Name))
            return "\"" + v.Name + "\"";
        if (char.IsUpper(v.Name[0]))
            return v.Name;
        return Ident(v.Name);
    }

    private string LowerList(IReadOnlyList<StxNode> items, string? expected)
    {
        var elem = expected is not null && expected.StartsWith("List<", StringComparison.Ordinal) ? expected[5..^1] : null;
        if (items.Count == 0) return elem is null ? "[String]()" : $"[{NativeUiTypes.SwiftType(elem)}]()";
        var parts = items.Select(i =>
        {
            if (elem == "Person" && i is StxLiteral { Kind: StxLiteralKind.String } s)
                return $"Person(name: \"{Escape(s.Text)}\")";
            return LowerExpr(i, elem);
        });
        return "[" + string.Join(", ", parts) + "]";
    }

    private string LowerDict(StxDictionary dict, string? expected)
    {
        var keys = new List<string>();
        var values = new List<(string Key, StxNode Value)>();
        foreach (var item in dict.Items)
        {
            if (!AppIrTalkDslCodec.IsAssociation(item, out var key, out var value))
                throw Fail("dictionary entry", item);
            keys.Add(key);
            values.Add((key, value));
        }
        if (keys.Contains("type"))
            return LowerMsg(dict);

        if (expected == _program.AppModelType || expected == _modelType)
            return LowerModelDict(values, expected ?? _program.AppModelType);

        var record = expected is not null && _program.Records.Any(r => r.Name == expected)
            ? _program.Records.First(r => r.Name == expected)
            : _program.FindRecord(keys);
        if (record is null && (keys.Contains("isDarkTheme") || keys.Contains("stack")
            || keys.All(k => _program.Entry.Fields.Any(f => f.Name == k) || (_program.Apps.SelectMany(a => a.Fields).Any(f => f.Name == k)))))
            return LowerModelDict(values, _program.AppModelType);
        if (record is null)
            throw Fail("record literal without a matching type", dict);

        var args = new List<string>();
        foreach (var field in record.Fields)
        {
            var match = values.FirstOrDefault(v => v.Key == field.Name);
            var expr = match.Value is null ? NativeUiTypes.DefaultSwift(field.KotlinType) : LowerExpr(match.Value, field.KotlinType);
            args.Add($"{Ident(field.Name)}: {Coerce(expr, field.KotlinType)}");
        }
        return record.Name + "(" + string.Join(", ", args) + ")";
    }

    private string LowerModelDict(List<(string Key, StxNode Value)> values, string modelType)
    {
        var fields = modelType == _program.AppModelType ? _program.Entry.Fields : _program.Apps.FirstOrDefault(a => a.ModelType == modelType)?.Fields ?? _program.Entry.Fields;
        var args = new List<string>();
        foreach (var field in fields)
        {
            var match = values.FirstOrDefault(v => v.Key == field.Name);
            var expr = match.Value is null ? NativeUiTypes.DefaultSwift(field.KotlinType) : Coerce(LowerExpr(match.Value, field.KotlinType), field.KotlinType);
            args.Add($"{Ident(field.Name)}: {expr}");
        }
        return modelType + "(" + string.Join(", ", args) + ")";
    }

    private string LowerBlockExpr(StxBlock block, string? expected)
        => LowerBlockAsValue(block, expected);

    private string LowerBlockAsValue(StxBlock block, string? expected)
    {
        if (block.Temporaries.Count == 0 && block.Statements.Count == 1)
            return LowerExpr(block.Statements[0] is StxReturn r ? r.Value : block.Statements[0], expected);

        var inner = new NativeSwiftUiLowering(_program)
        {
            _modelName = _modelName,
            _modelType = _modelType,
            _dispatchName = _dispatchName,
            _msgName = _msgName,
            _inView = _inView,
            _method = _method
        };
        foreach (var kv in _locals) inner._locals[kv.Key] = kv.Value;
        inner._indent = 1;
        inner.Line("{ () -> " + inner.ExprReturn(expected) + " in");
        inner._indent++;
        foreach (var tmp in block.Temporaries)
            inner._locals[tmp] = "Any?";
        for (var i = 0; i < block.Statements.Count; i++)
        {
            var stmt = block.Statements[i];
            var last = i == block.Statements.Count - 1;
            if (stmt is StxReturn ret)
            {
                inner.Line("return " + inner.LowerExpr(ret.Value, expected));
            }
            else if (last && stmt is not StxAssign)
            {
                inner.Line("return " + inner.LowerExpr(stmt, expected));
            }
            else
            {
                inner.EmitLogicStatement(stmt, expected ?? "Any?");
            }
        }
        if (block.Statements.Count == 0 || block.Statements[^1] is StxAssign)
            inner.Line("return " + Ident(_modelName));
        inner._indent--;
        inner.Line("}()");
        return inner._sb.ToString().TrimEnd();
    }

    private string LowerSend(StxSend send, string? expected)
    {
        var sel = send.Selector;
        if (sel == "new")
        {
            if (send.Receiver is StxVariable cls && IsAppClass(cls.Name))
                return "\"" + cls.Name + "\"";
            return LowerExpr(send.Receiver, expected);
        }
        if (sel == "yourself")
            return LowerExpr(send.Receiver, expected);
        if (sel == "init" && send.Receiver is StxSend { Selector: "new" } initNew)
            return LowerDynamicInit(initNew.Receiver);
        if (sel == "view:dispatch:" && send.Arguments.Count == 2)
            return LowerDynamicPageView(send);

        if (sel == "at:" && send.Arguments.Count == 1)
            return LowerAt(send, expected);
        if (sel == "at:putImmutable:" && send.Arguments.Count == 2)
            return LowerPut(send);
        if (sel == "putImmutable:" && send.Arguments.Count == 2)
            return LowerPut(send);
        if (sel == "addImmutable:" && send.Arguments.Count == 1)
            return $"stAdd({LowerExpr(send.Receiver, null)}, {LowerExpr(send.Arguments[0], null)})";
        if (sel == "removeAtImmutable:" && send.Arguments.Count == 1)
            return $"stDropLast({LowerExpr(send.Receiver, null)})";
        if (sel == "asString")
            return $"stString({LowerExpr(send.Receiver, null)})";
        if (sel == "asLowercase")
            return $"stString({LowerExpr(send.Receiver, "String")}).lowercased()";
        if (sel == "asUppercase")
            return $"stString({LowerExpr(send.Receiver, "String")}).uppercased()";
        if (sel == "trim")
            return $"stString({LowerExpr(send.Receiver, "String")}).trimmingCharacters(in: .whitespacesAndNewlines)";
        if (sel == "asNumber")
            return $"stDouble({LowerExpr(send.Receiver, null)})";
        if (sel == "asInteger")
            return $"Int(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel == "rounded")
            return $"Int(stDouble({LowerExpr(send.Receiver, null)}).rounded())";
        if (sel == "truncated")
            return $"Int(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel == "size")
            return $"stSize({LowerExpr(send.Receiver, null)})";
        if (sel is "isEmpty" or "isNil")
            return $"(stSize({LowerExpr(send.Receiver, null)}) == 0)";
        if (sel == "isNullOrWhiteSpace")
            return $"stString({LowerExpr(send.Receiver, null)}).trimmingCharacters(in: .whitespacesAndNewlines).isEmpty";
        if (sel == "tryParseFloat")
            return $"stOptionalDouble({LowerExpr(send.Receiver, null)})";
        if (sel == ",")
            return $"(stString({LowerExpr(send.Receiver, null)}) + stString({LowerExpr(send.Arguments[0], null)}))";
        if (sel == "indexOfSubstring:" && send.Arguments.Count == 1)
            return $"stIndexOfSubstring(stString({LowerExpr(send.Receiver, null)}), stString({LowerExpr(send.Arguments[0], "String")}))";
        if (sel == "indexOf:" && send.Arguments.Count == 1)
            return $"stIndexOf({LowerExpr(send.Receiver, null)}, {LowerExpr(send.Arguments[0], null)})";
        if (sel == "inGroupsOf:" && send.Arguments.Count == 1)
            return $"stChunked({LowerExpr(send.Receiver, null)}, max(stInt({LowerExpr(send.Arguments[0], null)}), 1))";
        if (sel == "raisedTo:" && send.Arguments.Count == 1)
            return $"pow(stDouble({LowerExpr(send.Receiver, null)}), stDouble({LowerExpr(send.Arguments[0], null)}))";
        if (sel is "asFixed1")
            return $"stAsFixed({LowerExpr(send.Receiver, null)}, 1)";
        if (sel is "asFixed2")
            return $"stAsFixed({LowerExpr(send.Receiver, null)}, 2)";
        if (sel is "asFixed4")
            return $"stAsFixed({LowerExpr(send.Receiver, null)}, 4)";
        if (sel == "hexFromHsl:saturation:luminosity:" && send.Arguments.Count == 3)
            return $"stHexFromHsl({LowerExpr(send.Arguments[0], null)}, {LowerExpr(send.Arguments[1], null)}, {LowerExpr(send.Arguments[2], null)})";
        if (sel == "hexFromRgb:green:blue:" && send.Arguments.Count == 3)
            return $"stHexFromRgb({LowerExpr(send.Arguments[0], null)}, {LowerExpr(send.Arguments[1], null)}, {LowerExpr(send.Arguments[2], null)})";
        if (sel is "hslHue")
            return $"stHslHue({LowerExpr(send.Receiver, null)})";
        if (sel is "hslSaturation")
            return $"stHslSaturation({LowerExpr(send.Receiver, null)})";
        if (sel is "hslLuminosity")
            return $"stHslLuminosity({LowerExpr(send.Receiver, null)})";
        if (sel is "rgbRed")
            return $"stRgbRed({LowerExpr(send.Receiver, null)})";
        if (sel is "rgbGreen")
            return $"stRgbGreen({LowerExpr(send.Receiver, null)})";
        if (sel is "rgbBlue")
            return $"stRgbBlue({LowerExpr(send.Receiver, null)})";
        if (sel is "nearestColorName")
            return $"stNearestColorName({LowerExpr(send.Receiver, null)})";
        if (sel is "todayDateString")
            return "stTodayDateString()";
        if (sel is "headingDateString")
            return "stHeadingDateString()";
        if (sel is "nowDateTimeTicks")
            return "stNowDateTimeTicks()";
        if (sel is "nowUniversalSortableString")
            return "stNowSortable()";
        if (sel is "mauiDefaultDevicePlatform")
            return "\"iOS\"";
        if (sel == "width" && send.Receiver is StxVariable { Name: "Screen" })
            return "stScreenWidth()";
        if (sel == "height" && send.Receiver is StxVariable { Name: "Screen" })
            return "stScreenHeight()";
        if (sel is "log10")
            return $"log10(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "abs")
            return $"abs(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "sqrt")
            return $"sqrt(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "bugTimerNextSecond")
            return LowerExpr(send.Receiver, expected);
        if (sel == "includesSubstring:" && send.Arguments.Count == 1)
            return $"stString({LowerExpr(send.Receiver, "String")}).contains(stString({LowerExpr(send.Arguments[0], "String")}))";
        if (sel is "~=" or "~~")
            return $"({LowerExpr(send.Receiver, null)} != {LowerExpr(send.Arguments[0], null)})";
        if (sel is "==" or "=")
        {
            if (send.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Symbol } msgSym
                && send.Receiver is StxVariable mv && (mv.Name == "msg" || mv.Name == _msgName || mv.Name == "msgType"))
                return $"stMsgIs({Ident(_msgName)}, \"{msgSym.Text}\")";
            if (send.Receiver is StxLiteral { Kind: StxLiteralKind.Symbol } msgSym2
                && send.Arguments[0] is StxVariable mv2 && (mv2.Name == "msg" || mv2.Name == _msgName))
                return $"stMsgIs({Ident(_msgName)}, \"{msgSym2.Text}\")";
            if (send.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Nil } || send.Arguments[0] is StxVariable { Name: "nil" })
                return $"stIsNil({LowerExpr(send.Receiver, null)})";
            if (send.Receiver is StxLiteral { Kind: StxLiteralKind.Nil } || send.Receiver is StxVariable { Name: "nil" })
                return $"stIsNil({LowerExpr(send.Arguments[0], null)})";
            return $"({LowerExpr(send.Receiver, null)} == {LowerExpr(send.Arguments[0], null)})";
        }
        if (sel is "+" or "-" or "*" or "/")
            return $"(stDouble({LowerExpr(send.Receiver, null)}) {sel} stDouble({LowerExpr(send.Arguments[0], null)}))";
        if (sel == "//")
            return $"(Int(stDouble({LowerExpr(send.Receiver, null)})) / max(Int(stDouble({LowerExpr(send.Arguments[0], null)})), 1))";
        if (sel is "\\" or "\\\\")
            return $"(Int(stDouble({LowerExpr(send.Receiver, null)})) % max(Int(stDouble({LowerExpr(send.Arguments[0], null)})), 1))";
        if (sel == "ln")
            return $"log(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is ">" or "<" or ">=" or "<=")
            return $"({LowerExpr(send.Receiver, null)} {sel} {LowerExpr(send.Arguments[0], null)})";
        if (sel == "not")
            return $"!({LowerExpr(send.Receiver, "Boolean")})";
        if (sel is "and:" or "&")
        {
            var rightAnd = send.Arguments[0] is StxBlock andBlock ? LowerBlockExpr(andBlock, "Boolean") : LowerExpr(send.Arguments[0], "Boolean");
            return $"(({LowerExpr(send.Receiver, "Boolean")}) && ({rightAnd}))";
        }
        if (sel is "or:" or "|")
        {
            var right = send.Arguments[0] is StxBlock b ? LowerBlockExpr(b, "Boolean") : LowerExpr(send.Arguments[0], "Boolean");
            return $"(({LowerExpr(send.Receiver, "Boolean")}) || ({right}))";
        }
        if (sel == "ifTrue:ifFalse:" && send.Arguments.Count == 2)
        {
            var t = send.Arguments[0] is StxBlock tb ? LowerBlockAsValue(tb, expected) : LowerExpr(send.Arguments[0], expected);
            var f = send.Arguments[1] is StxBlock fb ? LowerBlockAsValue(fb, expected) : LowerExpr(send.Arguments[1], expected);
            return $"(({LowerExpr(send.Receiver, "Boolean")}) ? ({t}) : ({f}))";
        }
        if (sel == "ifTrue:" && send.Arguments.Count == 1)
        {
            var t = send.Arguments[0] is StxBlock tb ? LowerBlockAsValue(tb, expected) : LowerExpr(send.Arguments[0], expected);
            return $"(({LowerExpr(send.Receiver, "Boolean")}) ? ({t}) : nil)";
        }
        if (sel == "ifFalse:ifTrue:" && send.Arguments.Count == 2)
        {
            var f = send.Arguments[0] is StxBlock fb ? LowerBlockAsValue(fb, expected) : LowerExpr(send.Arguments[0], expected);
            var t = send.Arguments[1] is StxBlock tb ? LowerBlockAsValue(tb, expected) : LowerExpr(send.Arguments[1], expected);
            return $"(({LowerExpr(send.Receiver, "Boolean")}) ? ({t}) : ({f}))";
        }
        if (sel == "ifFalse:" && send.Arguments.Count == 1)
        {
            var f = send.Arguments[0] is StxBlock fb ? LowerBlockAsValue(fb, expected) : LowerExpr(send.Arguments[0], expected);
            return $"((!({LowerExpr(send.Receiver, "Boolean")})) ? ({f}) : nil)";
        }
        if (sel == "match:" && send.Arguments[0] is StxDictionary cases)
            return LowerMatchExpr(send.Receiver, cases, expected);
        if (sel == "inject:into:" && send.Arguments[1] is StxBlock block)
            return LowerInjectExpr(send.Receiver, send.Arguments[0], block, expected);
        if (sel == "select:" && send.Arguments[0] is StxBlock selBlock)
            return LowerSelect(send.Receiver, selBlock);
        if (sel == "collect:" && send.Arguments[0] is StxBlock colBlock)
            return LowerCollect(send.Receiver, colBlock);
        if (sel == "concat:" && send.Arguments.Count == 1)
            return $"({LowerExpr(send.Receiver, null)} + {LowerExpr(send.Arguments[0], null)})";
        if (sel == "to:" && send.Arguments.Count == 1)
            return $"Array(stInt({LowerExpr(send.Receiver, null)})...stInt({LowerExpr(send.Arguments[0], null)}))";
        if (sel == "copyFrom:to:" && send.Arguments.Count == 2)
            return $"stCopyFromTo(stString({LowerExpr(send.Receiver, "String")}), stInt({LowerExpr(send.Arguments[0], null)}), stInt({LowerExpr(send.Arguments[1], null)}))";
        if (sel == "doubleToIntRatio:" && send.Arguments.Count == 1)
            return $"Int(stDouble({LowerExpr(send.Receiver, null)}) * stDouble({LowerExpr(send.Arguments[0], null)}))";
        if (sel == "cmd")
            return $"{LowerExpr(send.Receiver, null)}";
        if (sel == "localShortTime")
            return "stLocalShortTime()";
        if (sel == "mauiAnimals")
            return "[Any]()";
        if (sel is "mauiNamedColorCatalog" or "mauiNamedColors")
            return "[Any]()";
        if (sel is "asHex2")
            return $"stAsHex2({LowerExpr(send.Receiver, null)})";
        if (sel is "asTimeSpanC")
            return $"stAsTimeSpanC({LowerExpr(send.Receiver, null)})";
        if (sel is "colorConverterMetrics")
            return $"stColorConverterMetrics({LowerExpr(send.Receiver, null)})";
        if (sel is "asGrouped0")
            return $"stAsGrouped0({LowerExpr(send.Receiver, null)})";
        if (sel is "asScientific7")
            return $"stAsScientific7({LowerExpr(send.Receiver, null)})";
        if (sel is "asPercent0")
            return $"(stString(Int((stDouble({LowerExpr(send.Receiver, null)}) * 100.0).rounded())) + \"%\")";
        if (sel is "searchMauiProperties")
            return $"stSearchMauiProperties({LowerExpr(send.Receiver, null)})";
        if (sel is "mauiTabbedNamedColors")
            return "[\"Red\", \"Green\", \"Blue\", \"Yellow\"]";
        if (sel is "jsonEscape")
            return $"stJsonEscape(stString({LowerExpr(send.Receiver, "String")}))";
        if (sel is "model")
            return LowerExpr(send.Receiver, expected);
        if (sel is "asCurrency")
            return $"(\"$\" + stString(stDouble({LowerExpr(send.Receiver, null)})))";
        if (sel is "exp")
            return $"exp(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "atRandom")
            return $"stArray({LowerExpr(send.Receiver, null)}).first as Any";
        if (sel == "stringToListSeparators:" && send.Arguments.Count == 1)
            return $"stSplit(stString({LowerExpr(send.Receiver, "String")}), stString({LowerExpr(send.Arguments[0], null)}))";
        if (sel == "at:put:" && send.Arguments.Count == 2)
            return LowerExpr(send.Receiver, expected);
        if (sel is "currentUiCultureNativeName")
            return "Locale.current.localizedString(forIdentifier: Locale.current.identifier) ?? Locale.current.identifier";
        if (sel is "nowMonthName")
            return "stNowMonthName()";
        if (sel is "nowDateTimeDisplay")
            return "stNowDateTimeDisplay()";
        if (sel is "notNil")
            return $"(!stIsNil({LowerExpr(send.Receiver, null)}))";
        if (sel is "notNil" or "notEmpty")
            return $"(!stIsNil({LowerExpr(send.Receiver, null)}))";
        if (sel == "beginsWith:" && send.Arguments.Count == 1)
            return $"stString({LowerExpr(send.Receiver, "String")}).hasPrefix(stString({LowerExpr(send.Arguments[0], "String")}))";
        if (sel == "jsonField:" && send.Arguments.Count == 1)
            return LowerExpr(send.Receiver, expected);
        if (sel is "sin")
            return $"sin(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "cos")
            return $"cos(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "tan")
            return $"tan(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "asin")
            return $"asin(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "acos")
            return $"acos(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "atan")
            return $"atan(stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "negated")
            return $"(-stDouble({LowerExpr(send.Receiver, null)}))";
        if (sel is "nowLongDate")
            return "stNowLongDate()";
        if (sel is "none" && send.Receiver is StxVariable { Name: "Sub" })
            return "()";
        if (sel == "init" && send.Arguments.Count == 0)
            return LowerExpr(send.Receiver, expected);
        if (sel == "ifNil:" && send.Arguments[0] is StxBlock nilBlock)
            return $"({LowerExpr(send.Receiver, null)} ?: {LowerBlockAsValue(nilBlock, expected)})";
        if (sel == "withCmd:")
            return LowerExpr(send.Receiver, expected);
        if (sel == "value:" && send.Receiver is StxVariable dv && dv.Name is "dispatch")
            return $"{Ident("dispatch")}({LowerMsg(send.Arguments[0])})";

        if (IsSelfSend(send, out var selfSel))
            return LowerSelfCall(selfSel, send.Arguments, expected);
        if (TryAppInstanceSend(send, expected, out var appCall))
            return appCall;
        if (IsClassSide(send, out var className, out var classSel))
            return LowerClassCall(className, classSel, send.Arguments, expected);

        if (sel == "update:model:" && send.Arguments.Count == 2)
            return LowerDynamicUpdate(send);

        throw Fail("send " + sel, send);
    }

    private string LowerDynamicUpdate(StxSend send)
    {
        var page = PageKeyExpr(send.Receiver);
        var msg = LowerExpr(send.Arguments[0], "Msg");
        var model = LowerExpr(send.Arguments[1], _program.AppModelType);
        var branches = PageBranches(a => $"update{a.ClassName}({msg}, {model})");
        var fallback = _program.Entry.Fields.Any(f => f.Name == "route")
            ? PageWhen(Ident(_modelName) + ".route", PageBranches(a => $"update{a.ClassName}({msg}, {model})"), model, _program.AppModelType)
            : model;
        return PageWhen(page, branches, fallback, _program.AppModelType);
    }

    private string LowerDynamicInit(StxNode receiver)
    {
        var page = PageKeyExpr(receiver);
        var branches = PageBranches(a => $"initial{a.ClassName}State()");
        return PageWhen(page, branches, _program.AppModelType + "()", _program.AppModelType);
    }

    private string LowerDynamicPageView(StxSend send)
    {
        var page = PageKeyExpr(send.Receiver);
        var model = LowerExpr(send.Arguments[0], _program.AppModelType);
        var dispatch = LowerExpr(send.Arguments[1], null);
        var branches = PageBranches(a => $"AnyView({a.ClassName}Screen(model: {model}, dispatch: {dispatch}))");
        var fallback = _program.Entry.Fields.Any(f => f.Name == "route")
            ? PageWhen(Ident(_modelName) + ".route", PageBranches(a => $"AnyView({a.ClassName}Screen(model: {model}, dispatch: {dispatch}))"), "AnyView(EmptyView())", "AnyView")
            : "AnyView(EmptyView())";
        return PageWhen(page, branches, fallback, "AnyView");
    }

    private string PageKeyExpr(StxNode receiver)
    {
        receiver = Unwrap(receiver);
        if (receiver is StxSend { Selector: "new" } neu)
            receiver = Unwrap(neu.Receiver);
        if (receiver is StxVariable cls && IsAppClass(cls.Name))
            return "\"" + cls.Name + "\"";
        return LowerExpr(receiver, "String");
    }

    private IEnumerable<string> PageBranches(Func<NativeComposeApp, string> body)
    {
        foreach (var app in _program.Apps)
        {
            var camel = char.ToLowerInvariant(app.ClassName[0]) + app.ClassName[1..];
            var route = RouteKey(app.ClassName);
            yield return $"case \"{app.ClassName}\", \"{camel}\", \"{route}\": return {body(app)}";
        }
    }

    private static string RouteKey(string className)
    {
        var name = className.EndsWith("PageApp", StringComparison.Ordinal)
            ? className[..^7]
            : className.EndsWith("App", StringComparison.Ordinal) ? className[..^3] : className;
        return name.Length == 0 ? className : char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static string PageWhen(string page, IEnumerable<string> branches, string fallback, string ret)
        => "{ () -> " + ret + " in switch stString(" + page + ") {\n    " + string.Join("\n    ", branches) + "\n    default: return " + fallback + "\n} }()";

    private bool IsAppClass(string name)
        => _program.Apps.Any(a => a.ClassName == name);

    private bool TryBindAppLocal(string name, StxNode value)
    {
        value = Unwrap(value);
        if (value is StxSend { Selector: "new", Receiver: StxVariable cls } && IsAppClass(cls.Name))
        {
            _appLocals[name] = cls.Name;
            return true;
        }
        if (value is StxVariable v && IsAppClass(v.Name))
        {
            _appLocals[name] = v.Name;
            return true;
        }
        return false;
    }

    private bool TryAppInstanceSend(StxSend send, string? expected, out string call)
    {
        call = "";
        string? className = send.Receiver switch
        {
            StxVariable v when IsAppClass(v.Name) => v.Name,
            StxVariable v when _appLocals.TryGetValue(v.Name, out var localClass) => localClass,
            StxSend { Selector: "new", Receiver: StxVariable v } when IsAppClass(v.Name) => v.Name,
            _ => null
        };
        if (className is null) return false;
        var helper = FindHelper(className, send.Selector);
        if (helper is null) return false;
        if (helper.IsView)
        {
            call = helper.KotlinName + "(" + string.Join(", ", send.Arguments.Select(a => LowerExpr(a, null))) + ")";
            return true;
        }
        call = helper.KotlinName + "(" + string.Join(", ", send.Arguments.Select(a => LowerExpr(a, null))) + ")";
        _ = expected;
        return true;
    }

    private string LowerAt(StxSend send, string? expected)
    {
        var recv = Unwrap(send.Receiver);
        var key = send.Arguments[0];
        if (key is StxLiteral { Kind: StxLiteralKind.Symbol } sym)
        {
            if (recv is StxVariable mv && (mv.Name == "msg" || mv.Name == _msgName))
            {
                if (sym.Text == "type") return Ident(_msgName);
                return MsgPayload(_msgName, sym.Text);
            }
            if (IsModelReceiver(recv, out var modelExpr))
                return modelExpr + "." + Ident(sym.Text);
            if (recv is StxVariable dictLocal && _injectDictLocals.TryGetValue(dictLocal.Name, out var fields)
                && fields.TryGetValue(sym.Text, out var fieldExpr))
                return fieldExpr;
            var recvExpr = LowerExpr(recv, null);
            var recvType = TypeOf(recv);
            if (recvType is not null && _program.Records.Any(r => r.Name == recvType))
                return recvExpr + "." + Ident(sym.Text);
            if (recvType == _modelType || recvType == _program.AppModelType)
                return recvExpr + "." + Ident(sym.Text);
            return recvExpr + "." + Ident(sym.Text);
        }

        var list = LowerExpr(recv, null);
        var index = LowerExpr(key, "Int");
        if (key is StxSend { Selector: "size" })
            return "stLast(" + list + ")";
        return "stAt(" + list + ", stInt(" + index + "))";
    }

    private string MsgPayload(string msgName, string field)
    {
        var camel = StandaloneMvuAnalyzer.Camel(field);
        var hits = _program.Messages.Where(m => m.PayloadFields.Contains(field)).ToList();
        if (hits.Count == 0) return "\"\"";
        return $"stMsgField({Ident(msgName)}, \"{field}\")";
    }

    private string LowerPut(StxSend send)
    {
        var recv = LowerExpr(send.Receiver, _modelType);
        if (send.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Symbol } key)
        {
            var fieldType = _program.FieldType(key.Text);
            var value = Coerce(LowerExpr(send.Arguments[1], fieldType), fieldType);
            return $"stPut({recv}, \"{key.Text}\", {value})";
        }
        var dynKey = LowerExpr(send.Arguments[0], "String");
        var dynValue = LowerExpr(send.Arguments[1], null);
        return $"stPut({recv}, stString({dynKey}), {dynValue})";
    }

    private string LowerMatchExpr(StxNode on, StxDictionary cases, string? expected)
    {
        var sb = new StringBuilder();
        var onExpr = LowerExpr(on, null);
        var msgMatch = Unwrap(on) is StxVariable v && (v.Name == _msgName || v.Name is "msg" or "msgType");
        var ret = ExprReturn(expected);
        sb.Append(msgMatch ? "({ () -> " + ret + " in switch " + Ident(_msgName) + " { " : "({ () -> " + ret + " in switch stString(" + onExpr + ") { ");
        var first = true;
        foreach (var item in cases.Items)
        {
            if (!TryMatchCase(item, out var key, out var value))
                throw Fail("match case", item);
            if (!first) sb.Append('\n');
            first = false;
            sb.Append("    ");
            if (key == "_") sb.Append("default: return ");
            else if (msgMatch) sb.Append("case .").Append(StandaloneMvuAnalyzer.Pascal(key)).Append(": return ");
            else sb.Append("case \"").Append(Escape(key)).Append("\": return ");
            sb.Append(LowerMatchBody(value, expected));
        }
        var hasDefault = cases.Items.Any(item => TryMatchCase(item, out var key, out _) && key == "_");
        if (first || !hasDefault)
        {
            if (!first) sb.Append('\n');
            sb.Append("    default: return ").Append(_inView ? "AnyView(EmptyView())" : Ident(_modelName));
        }
        sb.Append("\n} }())");
        return sb.ToString();
    }

    private static bool TryMatchCase(StxNode item, out string key, out StxNode value)
    {
        if (AppIrTalkDslCodec.IsAssociation(item, out key, out value))
            return true;
        if (item is StxSend { Selector: "->", Arguments.Count: 1 } send)
        {
            key = send.Receiver switch
            {
                StxLiteral lit => lit.Text,
                StxVariable v => v.Name,
                _ => send.Receiver.ToString() ?? ""
            };
            value = send.Arguments[0];
            return key.Length > 0;
        }
        key = "";
        value = item;
        return false;
    }


    private string LowerMatchBody(StxNode value, string? expected)
    {
        if (value is StxBlock block)
        {
            return LowerBlockAsValue(block, expected);
        }
        return LowerExpr(value, expected);
    }

    private string LowerInjectExpr(StxNode receiver, StxNode seed, StxBlock block, string? expected)
    {
        var acc = block.Parameters[0];
        var item = block.Parameters[1];
        var itemType = ElementTypeOf(receiver);
        var listType = expected;
        if (string.IsNullOrEmpty(listType) || listType == _modelType || listType == _program.AppModelType || listType is "Any?" or "Any")
            listType = GuessInjectListType(block) ?? ("List<" + itemType + ">");
        var seedExpr = LowerExpr(seed, listType);
        var body = LowerInjectBody(block, acc, item, itemType, listType);
        return $"stArray({LowerExpr(receiver, null)}).reduce({seedExpr}) {{ {Ident(acc)}, {Ident(item)} in {body} }}";
    }

    private string? GuessInjectListType(StxBlock block)
    {
        var dump = StSyntax.Dump(block);
        if (dump.Contains("DemoGroup", StringComparison.Ordinal) || dump.Contains("lit(Symbol:demos)", StringComparison.Ordinal))
            return "List<DemoGroup>";
        if (dump.Contains("lit(Symbol:name)", StringComparison.Ordinal) && dump.Contains("lit(Symbol:age)", StringComparison.Ordinal))
            return "List<Person>";
        return null;
    }

    private string LowerInjectBody(StxBlock block, string acc, string item, string itemType, string? expected)
    {
        var inner = new NativeSwiftUiLowering(_program)
        {
            _modelName = _modelName,
            _modelType = _modelType,
            _msgName = _msgName,
            _inView = _inView,
            _method = _method
        };
        foreach (var kv in _locals) inner._locals[kv.Key] = kv.Value;
        inner._locals[acc] = expected ?? "Any?";
        inner._locals[item] = itemType;
        if (block.Statements.Count == 1 && block.Temporaries.Count == 0)
            return inner.LowerExpr(block.Statements[0] is StxReturn r ? r.Value : block.Statements[0], expected);

        inner._indent = 1;
        inner.Line("{ () -> " + inner.ExprReturn(expected) + " in");
        inner._indent++;
        inner.Line($"var {Ident(acc)} = {Ident(acc)}");
        foreach (var tmp in block.Temporaries)
            inner._locals[tmp] = "Any?";
        for (var i = 0; i < block.Statements.Count; i++)
        {
            var stmt = block.Statements[i];
            var last = i == block.Statements.Count - 1;
            if (stmt is StxReturn ret)
                inner.Line("return " + inner.LowerExpr(ret.Value, expected));
            else if (last && stmt is not StxAssign)
                inner.Line("return " + inner.LowerExpr(stmt, expected));
            else
                inner.EmitLogicStatement(stmt, expected ?? "Any?");
        }
        if (block.Statements.Count == 0 || block.Statements[^1] is StxAssign)
            inner.Line("return " + Ident(acc));
        inner._indent--;
        inner.Line("}()");
        return inner._sb.ToString().TrimEnd();
    }

    private string LowerSelect(StxNode receiver, StxBlock block)
    {
        var item = block.Parameters[0];
        var itemType = ElementTypeOf(receiver);
        var pred = block.Statements.Count == 1
            ? new NativeSwiftUiLowering(_program).AlsoLocals(_locals, item, itemType, _modelName, _modelType, _inView)
                .LowerExpr(block.Statements[0] is StxReturn r ? r.Value : block.Statements[0], "Boolean")
            : "true";
        return $"stArray({LowerExpr(receiver, null)}).filter {{ {Ident(item)} in {pred} }}";
    }

    private string LowerCollect(StxNode receiver, StxBlock block)
    {
        var item = block.Parameters.FirstOrDefault() ?? "item";
        var itemType = ElementTypeOf(receiver);
        var body = block.Statements.Count == 1
            ? new NativeSwiftUiLowering(_program).AlsoLocals(_locals, item, itemType, _modelName, _modelType, _inView)
                .LowerExpr(block.Statements[0] is StxReturn r ? r.Value : block.Statements[0], null)
            : LowerBlockAsValue(block, null);
        return $"stArray({LowerExpr(receiver, null)}).map {{ {Ident(item)} in {body} }}";
    }

    private NativeSwiftUiLowering AlsoLocals(
        Dictionary<string, string> locals, string item, string itemType, string modelName, string modelType, bool inView)
    {
        foreach (var kv in locals) _locals[kv.Key] = kv.Value;
        _locals[item] = itemType;
        _modelName = modelName;
        _modelType = modelType;
        _inView = inView;
        return this;
    }

    private bool IsViewHelperSend(StxSend send)
    {
        if (send.Receiver is StxVariable { Name: "self" } or StxVariable { Name: "super" })
            return FindHelper(_method?.Node.ClassName ?? "", send.Selector)?.IsView == true
                || send.Selector.Contains("dispatch:", StringComparison.Ordinal);
        if (send.Selector == "view:dispatch:") return true;
        if (send.Selector == "applyToScroll:model:") return true;
        if (ReceiverAppClass(send.Receiver) is { } appClass
            && FindHelper(appClass, send.Selector) is { IsView: true })
            return true;
        return false;
    }

    private string? ReceiverAppClass(StxNode receiver)
    {
        receiver = Unwrap(receiver);
        return receiver switch
        {
            StxVariable v when IsAppClass(v.Name) => v.Name,
            StxVariable v when _appLocals.TryGetValue(v.Name, out var local) => local,
            StxSend { Selector: "new", Receiver: StxVariable v } when IsAppClass(v.Name) => v.Name,
            _ => null
        };
    }

    private bool TryInlineViewHelper(StxSend send)
    {
        if (!IsSelfSend(send, out var sel)) return false;
        var helper = FindHelper(_method?.Node.ClassName ?? "", sel);
        if (helper is not { IsView: true }) return false;
        if (!send.Arguments.Any(a => TryBuildWidget(a, out _) || IsViewExpression(a)))
            return false;

        var savedWidgets = new Dictionary<string, WidgetTree>(_widgetLocals, StringComparer.Ordinal);
        var savedExprs = new Dictionary<string, StxNode>(_viewExprLocals, StringComparer.Ordinal);
        var savedLocals = new Dictionary<string, string>(_locals, StringComparer.Ordinal);
        var parms = helper.Node.Parameters;
        for (var i = 0; i < send.Arguments.Count && i < parms.Count; i++)
        {
            var p = parms[i];
            if (p is "model" or "dispatch") continue;
            if (TryBuildWidget(send.Arguments[i], out var tree))
                _widgetLocals[p] = tree;
            else if (IsViewExpression(send.Arguments[i]))
                _viewExprLocals[p] = send.Arguments[i];
            else
            {
                Line($"let {Ident(p)} = {LowerExpr(send.Arguments[i], null)}");
                _locals[p] = "Any?";
            }
        }
        foreach (var tmp in helper.Body.Temporaries)
            _locals[tmp] = "Any?";
        EmitViewStatements(helper.Body.Statements);
        _widgetLocals.Clear();
        foreach (var kv in savedWidgets) _widgetLocals[kv.Key] = kv.Value;
        _viewExprLocals.Clear();
        foreach (var kv in savedExprs) _viewExprLocals[kv.Key] = kv.Value;
        _locals.Clear();
        foreach (var kv in savedLocals) _locals[kv.Key] = kv.Value;
        return true;
    }

    private string LowerViewCall(StxSend send)
    {
        if (send.Selector == "applyToScroll:model:")
        {
            // Caller uses EmitViewValue on the scroll body.
            return "";
        }
        if (send.Selector == "view:dispatch:" && send.Arguments.Count == 2)
            return LowerDynamicPageView(send);
        if (ReceiverAppClass(send.Receiver) is { } appClass)
        {
            var helper = FindHelper(appClass, send.Selector);
            var name = helper?.KotlinName
                ?? NativeComposeProgram.KotlinMethodName(appClass, new MethodNode { ClassName = appClass, Selector = send.Selector });
            var args = send.Arguments.Select(a => TryBuildWidget(a, out _) || IsViewExpression(a) ? "EmptyView()" : LowerExpr(a, null)).ToList();
            if (helper is { IsView: true } && send.Arguments.All(a => a is not StxVariable { Name: "dispatch" })
                && helper.Node.Parameters.All(p => p != "dispatch"))
                args.Add(Ident(_dispatchName));
            if (helper is { IsView: true } && helper.Node.Parameters.Contains("dispatch")
                && send.Arguments.All(a => a is not StxVariable { Name: "dispatch" }))
                args.Add(Ident(_dispatchName));
            return $"{name}({string.Join(", ", args)})";
        }
        if (IsSelfSend(send, out var sel))
        {
            var helper = FindHelper(_method!.Node.ClassName, sel);
            var name = helper?.KotlinName
                ?? NativeComposeProgram.KotlinMethodName(_method!.Node.ClassName, new MethodNode { ClassName = _method.Node.ClassName, Selector = sel });
            var args = send.Arguments.Select(a => TryBuildWidget(a, out _) || IsViewExpression(a) ? "EmptyView()" : LowerExpr(a, null)).ToList();
            if (helper is { IsView: true } && send.Arguments.All(a => a is not StxVariable { Name: "dispatch" }))
                args.Add(Ident(_dispatchName));
            return $"{name}({string.Join(", ", args)})";
        }
        throw Fail("view call", send);
    }

    private string LowerSelfCall(string selector, IReadOnlyList<StxNode> args, string? expected)
    {
        var helper = FindHelper(_method?.Node.ClassName ?? "", selector);
        var name = helper?.KotlinName
            ?? NativeComposeProgram.KotlinMethodName(_method?.Node.ClassName ?? "App", new MethodNode { Selector = selector });
        var parts = new List<string>();
        var keywords = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < args.Count; i++)
            parts.Add(LowerExpr(args[i], null));
        _ = keywords;
        _ = expected;
        return $"{name}({string.Join(", ", parts)})";
    }

    private string LowerClassCall(string className, string selector, IReadOnlyList<StxNode> args, string? expected)
    {
        if (className == "NavStackChrome" && selector == "withNav:model:")
        {
            var kind = LowerExpr(args[0], "String");
            var model = LowerExpr(args[1], _modelType);
            return $"stCopyNav({model}, stString({kind}))";
        }
        if (className == "NavStackChrome" && selector == "applyToScroll:model:")
            return LowerExpr(args[0], expected);
        if (className is "Cmd" or "Sub")
            return "()";
        if (className == "ModalPageChrome" && selector == "stackBase:modal:model:")
            return LowerExpr(args[0], expected);
        var helper = FindHelper(className, selector, classSide: true);
        var name = helper?.KotlinName ?? selector.Split(':')[0];
        return $"{className}.{name}({string.Join(", ", args.Select(a => LowerExpr(a, null)))})";
    }

    private NativeComposeMethod? FindHelper(string className, string selector, bool classSide = false)
    {
        var app = _program.Apps.FirstOrDefault(a => a.ClassName == className);
        var fromApp = app?.Methods.FirstOrDefault(m => m.Node.Selector == selector);
        if (fromApp is not null) return fromApp;
        _program.Helpers.TryGetValue(NativeComposeProgram.HelperKey(className, classSide, selector), out var helper);
        return helper;
    }

    private bool IsSelfSend(StxSend send, out string selector)
    {
        selector = send.Selector;
        return send.Receiver is StxVariable { Name: "self" or "super" };
    }

    private static bool IsClassSide(StxSend send, out string className, out string selector)
    {
        className = "";
        selector = send.Selector;
        if (send.Receiver is StxVariable v && v.Name.Length > 0 && char.IsUpper(v.Name[0])
            && !BuiltInClassCatalog.IsWidgetClass(v.Name))
        {
            className = v.Name;
            return true;
        }
        return false;
    }

    private bool TryBuildWidget(StxNode node, out WidgetTree tree)
    {
        tree = null!;
        node = Unwrap(node);
        if (node is StxVariable v && _widgetLocals.TryGetValue(v.Name, out var local))
        {
            tree = local;
            return true;
        }
        if (node is StxVariable slot && _widgetSlotParams.Contains(slot.Name))
        {
            tree = new WidgetTree("HelperCall") { HelperCall = Ident(slot.Name) };
            return true;
        }
        if (node is StxVariable ve && _viewExprLocals.TryGetValue(ve.Name, out var stored)
            && !(stored is StxVariable same && same.Name == ve.Name)
            && TryBuildWidget(stored, out tree))
            return true;
        if (node is StxVariable viewLocal && _viewExprLocals.TryGetValue(viewLocal.Name, out var viewStored))
        {
            tree = new WidgetTree("HelperCall") { HelperExpr = viewStored };
            return true;
        }
        if (node is StxSend { Selector: "new", Receiver: StxVariable kind } && CatalogWidgets.Contains(kind.Name))
        {
            tree = new WidgetTree(kind.Name);
            return true;
        }
        if (node is StxCascade cascade && TryBuildWidget(cascade.Receiver, out tree))
        {
            foreach (var msg in cascade.Messages)
                ApplyWidgetMessage(tree, msg.Selector, msg.Arguments);
            Realize(tree);
            return true;
        }
        if (node is StxSend send && send.Selector != "applyToScroll:model:" && TryBuildWidget(send.Receiver, out tree))
        {
            ApplyWidgetMessage(tree, send.Selector, send.Arguments);
            Realize(tree);
            return true;
        }
        if (node is StxSend { Selector: "applyToScroll:model:" } apply)
            return TryBuildWidget(apply.Arguments[0], out tree);
        if (TryBuildHelperWidget(node, out tree))
            return true;
        return false;
    }

    private bool TryBuildHelperWidget(StxNode node, out WidgetTree tree)
    {
        tree = null!;
        node = Unwrap(node);
        if (node is StxSend send && IsViewHelperSend(send) && send.Selector != "applyToScroll:model:")
        {
            tree = new WidgetTree("HelperCall") { HelperCall = LowerViewCall(send) };
            return true;
        }
        if (node is StxCascade cascade && TryBuildHelperWidget(cascade.Receiver, out tree))
        {
            foreach (var msg in cascade.Messages)
                ApplyWidgetMessage(tree, msg.Selector, msg.Arguments);
            return true;
        }
        if (node is StxSend send2 && send2.Selector != "applyToScroll:model:" && TryBuildHelperWidget(send2.Receiver, out tree))
        {
            ApplyWidgetMessage(tree, send2.Selector, send2.Arguments);
            return true;
        }
        return false;
    }

    private void Realize(WidgetTree tree)
    {
        if (tree.Children.Count == tree.ChildNodes.Count && tree.Children.Count > 0)
            return;
        tree.Children.Clear();
        foreach (var child in tree.ChildNodes)
        {
            if (!TryBuildWidget(child, out var built))
            {
                if (TryBuildHelperWidget(child, out built))
                {
                }
                else if (child is StxVariable slot && _widgetSlotParams.Contains(slot.Name))
                {
                    built = new WidgetTree("HelperCall") { HelperCall = Ident(slot.Name) };
                }
                else if (child is StxVariable childVar && _viewExprLocals.TryGetValue(childVar.Name, out var storedChild))
                {
                    built = new WidgetTree("HelperCall") { HelperExpr = storedChild };
                }
                else if (child is StxSend { Selector: "ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:" or "inject:into:" } or StxSend { Selector: "match:" } or StxSend { Selector: "applyToScroll:model:" }
                    || IsViewExpression(child))
                {
                    built = new WidgetTree("HelperCall") { HelperExpr = child };
                }
                else
                    throw Fail("widget child", child);
            }
            tree.Children.Add(built);
        }
    }

    private static void ApplyWidgetMessage(WidgetTree tree, string selector, IReadOnlyList<StxNode> args)
    {
        if (selector is "yourself" or "new") return;
        if (selector == "add:" && args.Count == 1)
        {
            tree.ChildNodes.Add(args[0]);
            return;
        }
        if (selector.EndsWith(':') && args.Count == 1)
        {
            var name = selector[..^1];
            if (args[0] is StxBlock)
                tree.Blocks[name] = args[0];
            else
                tree.PropNodes[name] = args[0];
            return;
        }
        tree.Flags.Add(selector);
    }

    private bool IsModelReceiver(StxNode recv, out string expr)
    {
        recv = Unwrap(recv);
        if (recv is StxVariable v && (v.Name == "model" || v.Name == _modelName || _locals.GetValueOrDefault(v.Name) == _modelType))
        {
            expr = Ident(v.Name);
            return true;
        }
        expr = "";
        return false;
    }

    private string? TypeOf(StxNode node)
    {
        node = Unwrap(node);
        if (node is StxVariable v)
        {
            if (v.Name == "model") return _modelType;
            if (_locals.TryGetValue(v.Name, out var t) && t != "Any?") return t;
        }
        if (node is StxSend { Selector: "at:", Arguments: [StxLiteral { Kind: StxLiteralKind.Symbol } key] } send)
        {
            if (IsModelReceiver(send.Receiver, out _))
                return _program.FieldType(key.Text);
            var parent = TypeOf(send.Receiver);
            var rec = _program.Records.FirstOrDefault(r => r.Name == parent);
            return rec?.Fields.FirstOrDefault(f => f.Name == key.Text)?.KotlinType;
        }
        return null;
    }

    private string ElementTypeOf(StxNode list)
    {
        var t = TypeOf(list);
        if (t is not null && t.StartsWith("List<", StringComparison.Ordinal))
            return t[5..^1];
        var lowered = TypeOf(Unwrap(list));
        _ = lowered;
        if (list is StxSend { Selector: "at:", Arguments: [StxLiteral { Kind: StxLiteralKind.Symbol } key] })
            return ListElement(key.Text) ?? "Any?";
        return "Any?";
    }

    private void InferLocal(string name, StxNode value)
    {
        var t = TypeOf(value);
        if (t is not null) _locals[name] = t;
        else if (value is StxSend { Selector: "at:", Arguments: [StxLiteral { Kind: StxLiteralKind.Symbol } key] } send
                 && IsModelReceiver(send.Receiver, out _))
            _locals[name] = _program.FieldType(key.Text);
        else if (Unwrap(value) is StxVariable v && _locals.TryGetValue(v.Name, out var vt))
            _locals[name] = vt;
        else
            _locals[name] = "Any?";
    }

    private string SizeOf(StxNode receiver)
    {
        var expr = LowerExpr(receiver, null);
        var t = TypeOf(receiver);
        if (t == "String") return "stString(" + expr + ").count";
        return "stSize(" + expr + ")";
    }

    private string Coerce(string expr, string type)
    {
        if (type.StartsWith("List<", StringComparison.Ordinal) || _program.Records.Any(r => r.Name == type))
            return expr;
        if (type == "String") return expr.StartsWith("stString(", StringComparison.Ordinal) ? expr : $"stString({expr})";
        if (type == "Boolean") return expr;
        if (type == "Int") return $"stInt({expr})";
        if (type == "Double") return $"stDouble({expr})";
        return expr;
    }

    private static string Pt(string raw)
    {
        raw = raw.Trim().Trim('"');
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
            return n.ToString(CultureInfo.InvariantCulture);
        return "stDouble(" + raw + ")";
    }

    private static string Dp(string raw) => Pt(raw);

    private static string Padding(string raw)
    {
        raw = raw.Trim().Trim('\'', '"');
        var parts = raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        static string NonNeg(string p) => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n < 0 ? "0" : p;
        return parts.Length switch
        {
            1 => NonNeg(parts[0]),
            2 => $"EdgeInsets(top: {NonNeg(parts[1])}, leading: {NonNeg(parts[0])}, bottom: {NonNeg(parts[1])}, trailing: {NonNeg(parts[0])})",
            4 => $"EdgeInsets(top: {NonNeg(parts[1])}, leading: {NonNeg(parts[0])}, bottom: {NonNeg(parts[3])}, trailing: {NonNeg(parts[2])})",
            _ => "0"
        };
    }

    private static string PaddingMod(string raw)
    {
        raw = raw.Trim().Trim('\'', '"');
        var parts = raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        double Num(string p) => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;
        if (parts.Length == 4)
        {
            var start = Num(parts[0]); var top = Num(parts[1]); var end = Num(parts[2]); var bottom = Num(parts[3]);
            var ox = (start < 0 ? start : 0) - (end < 0 ? end : 0);
            var oy = (top < 0 ? top : 0) - (bottom < 0 ? bottom : 0);
            var pad = $".padding({Padding(raw)})";
            if (ox == 0 && oy == 0) return pad;
            return $".offset(x: {ox.ToString(CultureInfo.InvariantCulture)}, y: {oy.ToString(CultureInfo.InvariantCulture)})" + pad;
        }
        return ".padding(" + Padding(raw) + ")";
    }

    private static string? Align(WidgetTree tree)
    {
        var h = tree.Prop("alignment");
        var v = tree.Prop("verticalAlignment");
        if (h is null && v is null) return null;
        var hs = (h ?? "start").Trim('"');
        var vs = (v ?? "start").Trim('"');
        return (vs, hs) switch
        {
            ("start", "end") => ".topTrailing",
            ("end", "start") => ".bottomLeading",
            ("center", "center") => ".center",
            ("center", _) => ".leading",
            (_, "center") => ".center",
            ("end", "end") => ".bottomTrailing",
            _ => ".topLeading"
        };
    }

    private static string QuoteIfNeeded(string raw)
    {
        raw = raw.Trim();
        if (raw.StartsWith('"')) return raw;
        if (int.TryParse(raw, out _)) return raw;
        return "\"" + raw.Trim('\'') + "\"";
    }

    private static StxNode Unwrap(StxNode node)
    {
        while (true)
        {
            if (node is StxReturn r) { node = r.Value; continue; }
            return node;
        }
    }

    private static StxNode? FindInit(StxDictionary dict, string name)
    {
        foreach (var item in dict.Items)
        {
            if (AppIrTalkDslCodec.IsAssociation(item, out var key, out var value) && key == name)
                return value;
        }
        return null;
    }

    private static bool EndsWithReturn(IReadOnlyList<StxNode> statements)
        => statements.Count > 0 && statements[^1] is StxReturn;

    private void Line(string text)
    {
        _sb.Append(new string(' ', _indent * 4));
        _sb.AppendLine(text);
    }

    private NativeComposeException Fail(string what, StxNode node)
        => new($"NativeUI could not lower {what} in {_method?.Node.ClassName}>>{_method?.Node.Selector}: {StSyntax.Dump(node)}");

    private static string Ident(string name)
    {
        if (name is "model") return "model";
        if (name is "dispatch") return "dispatch";
        return SwiftKeywords.Contains(name) ? "`" + name + "`" : name;
    }

    private static readonly HashSet<string> SwiftKeywords = new(StringComparer.Ordinal)
    {
        "associatedtype", "class", "deinit", "enum", "extension", "fileprivate", "func",
        "import", "init", "inout", "internal", "let", "open", "operator", "private",
        "protocol", "public", "rethrows", "static", "struct", "subscript", "typealias",
        "var", "break", "case", "continue", "default", "defer", "do", "else",
        "fallthrough", "for", "guard", "if", "in", "repeat", "return", "switch",
        "where", "while", "as", "Any", "catch", "false", "is", "nil", "super",
        "self", "Self", "throw", "throws", "true", "try", "Type", "Protocol"
    };

    private static string SwiftReturn(string host)
        => host == "Unit" ? "Void" : NativeUiTypes.SwiftType(host);

    private string ExprReturn(string? expected)
    {
        if (_inView) return "AnyView";
        if (string.IsNullOrEmpty(expected) || expected is "Any?" or "Any")
            return _modelType;
        return NativeUiTypes.SwiftType(expected);
    }

    private static string Escape(string text)
        => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    private sealed class WidgetTree
    {
        public WidgetTree(string kind) => Kind = kind;
        public string Kind { get; }
        public Dictionary<string, StxNode> PropNodes { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, StxNode> Blocks { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Flags { get; } = new(StringComparer.Ordinal);
        public List<StxNode> ChildNodes { get; } = new();
        public List<WidgetTree> Children { get; } = new();
        public Dictionary<string, string> Props { get; } = new(StringComparer.Ordinal);
        public string? HelperCall { get; set; }
        public StxNode? HelperExpr { get; set; }

        public string? Prop(string name)
        {
            if (PropNodes.TryGetValue(name, out var node) && node is StxLiteral lit)
                return lit.Text;
            return null;
        }

        public bool Flag(string name) => Flags.Contains(name);
    }

}
