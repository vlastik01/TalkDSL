namespace St2Native.Core.AppIr;

public sealed record AppIrDiagnostic(string Code, string Message, bool IsError)
{
    public override string ToString() => $"{(IsError ? "error" : "warning")} {Code}: {Message}";
}

/// <summary>Structural checks for <see cref="AppIrDocument"/> (references, duplicates, types, roles).</summary>
public static class AppIrDocumentValidator
{
    public static IReadOnlyList<AppIrDiagnostic> Validate(AppIrDocument doc)
    {
        var diags = new List<AppIrDiagnostic>();
        void Error(string code, string message) => diags.Add(new AppIrDiagnostic(code, message, true));
        void Warn(string code, string message) => diags.Add(new AppIrDiagnostic(code, message, false));

        if (doc.Schema != AppIrDocument.CurrentSchema)
            Error("APPIR001", $"Unsupported schema '{doc.Schema}' (expected '{AppIrDocument.CurrentSchema}').");
        if (doc.Pattern is not ("mvu" or "mvvm"))
            Error("APPIR002", $"Pattern must be 'mvu' or 'mvvm', got '{doc.Pattern}'.");

        var app = doc.App;
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var actions = new HashSet<string>(StringComparer.Ordinal);
        if (app is not null)
        {
            if (string.IsNullOrWhiteSpace(app.ClassName))
                Error("APPIR010", "App className is empty.");
            foreach (var field in app.State)
            {
                if (!fields.Add(field.Name))
                    Error("APPIR011", $"Duplicate state field '{field.Name}'.");
                if (field.Type is not null && !AppIrTypeNormalizer.TryParseCanonical(field.Type, out _, out var typeError))
                    Error("APPIR012", $"Field '{field.Name}' has invalid type '{field.Type}': {typeError}");
            }
            if (app.Update is not null)
            {
                foreach (var action in app.Update.Actions)
                {
                    if (!actions.Add(action.Name))
                        Error("APPIR020", $"Duplicate action '{action.Name}'.");
                    CheckBlock(action.Body, $"action '{action.Name}'");
                }
                if (app.Update.Default is not null)
                    CheckBlock(app.Update.Default, "default action");
            }
            var viewNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var view in app.Views)
            {
                if (!viewNames.Add(view.Name))
                    Error("APPIR030", $"Duplicate view '{view.Name}'.");
                if (view.Parameters.Count != view.Name.Count(c => c == ':'))
                    Error("APPIR031", $"View '{view.Name}' declares {view.Parameters.Count} parameter(s).");
                VisitExpr(view.Root, $"view '{view.Name}'");
            }
            foreach (var vm in app.ViewModels)
            {
                foreach (var p in vm.Properties.Where(p => fields.Count > 0 && !fields.Contains(p)))
                    Warn("APPIR040", $"View model '{vm.Name}' property '{p}' is not a state field.");
                foreach (var c in vm.Commands.Where(c => actions.Count > 0 && !actions.Contains(c.Action)))
                    Warn("APPIR041", $"View model '{vm.Name}' command '{c.Name}' targets unknown action '{c.Action}'.");
            }
        }

        var roleCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in doc.Files)
        {
            if (!paths.Add(file.Path))
                Error("APPIR050", $"Duplicate file '{file.Path}'.");
            if (Path.IsPathRooted(file.Path) || file.Path.Split('/', '\\').Contains(".."))
                Error("APPIR051", $"File path must be relative to the project root: '{file.Path}'.");
            foreach (var method in file.Items.OfType<AppIrMethodItem>())
            {
                switch (method.Role)
                {
                    case "raw":
                        if (string.IsNullOrEmpty(method.Source))
                            Error("APPIR052", $"Raw method {method.Class}>>{method.Selector} has no source.");
                        break;
                    case "init" or "update":
                        roleCounts[method.Role] = roleCounts.GetValueOrDefault(method.Role) + 1;
                        if (app is null) Error("APPIR053", $"Method {method.Selector} has role '{method.Role}' but there is no app.");
                        else if (method.Role == "update" && app.Update is null) Error("APPIR054", "Method with role 'update' but the app has no update section.");
                        break;
                    case "view":
                        if (app is null || app.Views.All(v => v.Name != method.Selector))
                            Error("APPIR055", $"Method {method.Selector} has role 'view' but no such view exists.");
                        break;
                    default:
                        Error("APPIR056", $"Unknown method role '{method.Role}' on {method.Class}>>{method.Selector}.");
                        break;
                }
            }
        }
        foreach (var (role, count) in roleCounts.Where(r => r.Value > 1))
            Error("APPIR057", $"{count} methods have role '{role}'.");

        return diags;

        void CheckBlock(AppIrOpBlock block, string where)
        {
            switch (block.Style)
            {
                case "raw":
                    if (string.IsNullOrWhiteSpace(block.Code)) Error("APPIR021", $"{where}: raw block has no code.");
                    return;
                case "chain" or "sequence":
                    break;
                default:
                    Error("APPIR022", $"{where}: unknown block style '{block.Style}'.");
                    return;
            }
            for (int i = 0; i < block.Ops.Count; i++)
            {
                var op = block.Ops[i];
                string? field = op switch
                {
                    AppIrSetOp s => s.Field,
                    AppIrToggleOp t => t.Field,
                    AppIrAddOp a => a.Field,
                    AppIrRemoveAtOp r => r.Field,
                    _ => null
                };
                if (field is not null && fields.Count > 0 && !fields.Contains(field))
                    Warn("APPIR023", $"{where}: op writes field '{field}' that is not in state.");
                switch (op)
                {
                    case AppIrWhenOp conditional:
                        if (block.Style != "chain" || i != 0)
                            Error("APPIR024", $"{where}: 'when' must be the first op of a chain block.");
                        VisitExpr(conditional.Condition, where);
                        CheckBlock(conditional.Then, where);
                        CheckBlock(conditional.Else, where);
                        break;
                    case AppIrRawOp when block.Style != "sequence":
                        Error("APPIR025", $"{where}: raw ops are only allowed in sequence blocks.");
                        break;
                    case AppIrSetOp s: VisitExpr(s.Value, where); break;
                    case AppIrAddOp a: VisitExpr(a.Value, where); break;
                    case AppIrRemoveAtOp r: VisitExpr(r.Index, where); break;
                    case AppIrEffectOp e: VisitExpr(e.Command, where); break;
                }
            }
        }

        void VisitExpr(AppIrExpr? expr, string where)
        {
            switch (expr)
            {
                case null:
                    return;
                case AppIrFieldExpr f:
                    if (fields.Count > 0 && !fields.Contains(f.Name))
                        Warn("APPIR060", $"{where}: reads field '{f.Name}' that is not in state.");
                    return;
                case AppIrDispatchExpr d:
                    if (actions.Count > 0 && !actions.Contains(d.Action))
                        Warn("APPIR061", $"{where}: dispatches unknown action '{d.Action}'.");
                    d.Payload?.ForEach(p => VisitExpr(p.Value, where));
                    return;
                case AppIrRawExpr r:
                    if (r.Lang is not null && r.Lang != "talkdsl")
                        Error("APPIR062", $"{where}: {r.Lang} code cannot be printed as TalkDSL.");
                    return;
                case AppIrListExpr l: l.Items.ForEach(i => VisitExpr(i, where)); return;
                case AppIrRecordExpr rec: rec.Fields.ForEach(x => VisitExpr(x.Value, where)); return;
                case AppIrUnaryExpr u: VisitExpr(u.Operand, where); return;
                case AppIrBinaryExpr b: VisitExpr(b.Left, where); VisitExpr(b.Right, where); return;
                case AppIrIfExpr i:
                    VisitExpr(i.Condition, where); VisitExpr(i.Then, where); VisitExpr(i.Else, where);
                    if (i.Then is null && i.Else is null) Error("APPIR063", $"{where}: 'if' needs a branch.");
                    return;
                case AppIrWidgetExpr w:
                    foreach (var m in w.Members)
                    {
                        int set = (m.Prop is not null ? 1 : 0) + (m.Flag is not null ? 1 : 0) + (m.Child is not null ? 1 : 0);
                        if (set != 1 || (m.Prop is not null && m.Value is null))
                            Error("APPIR064", $"{where}: {w.Widget} member must be exactly one of prop+value, flag or child.");
                        VisitExpr(m.Value, where);
                        VisitExpr(m.Child, where);
                    }
                    return;
                case AppIrViewRefExpr v: v.Args.ForEach(a => VisitExpr(a, where)); return;
                case AppIrMatchExpr m: VisitExpr(m.On, where); m.Cases.ForEach(c => VisitExpr(c.Body, where)); return;
            }
        }
    }
}
