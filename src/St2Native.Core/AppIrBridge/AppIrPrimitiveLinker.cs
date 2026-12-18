using St2Native.Core.AppIr;
using St2Native.Core.Primitives;

namespace St2Native.Core.AppIrBridge;

/// <summary>
/// Connects the app layer of AppIr to its primitive-contract layer: records which contracts each effect
/// calls and reports impure primitives reachable from views.
/// </summary>
public static class AppIrPrimitiveLinker
{
    public static IReadOnlyList<AppIrDiagnostic> Link(AppIrDocument doc, CanonicalPrimitiveCatalog catalog)
    {
        var diags = new List<AppIrDiagnostic>();
        var app = doc.App;
        if (app is null) return diags;

        if (app.Update is not null)
        {
            var scope = new AppIrCodecScope(Model: app.Update.ModelParameter, Msg: app.Update.MessageParameter);
            foreach (var action in app.Update.Actions)
                LinkBlock(action.Body, scope, catalog, diags, action.Name);
        }

        foreach (var view in app.Views)
        {
            var scope = TalkDslToAppIr.ViewScope(view.Parameters);
            foreach (var contract in Calls(AppIrTalkDslCodec.LowerExpr(view.Root, scope), catalog).Where(c => !c.IsPure))
                diags.Add(new AppIrDiagnostic("APPIR070",
                    $"view '{view.Name}' calls impure primitive {contract.QualifiedName}; move it to an action effect.", true));
        }
        return diags;
    }

    private static void LinkBlock(AppIrOpBlock block, AppIrCodecScope scope, CanonicalPrimitiveCatalog catalog, List<AppIrDiagnostic> diags, string action)
    {
        var blockScope = block.Style == "sequence" ? scope with { Temp = block.Temp ?? "next" } : scope;
        foreach (var op in block.Ops)
        {
            switch (op)
            {
                case AppIrEffectOp effect:
                {
                    var names = Calls(AppIrTalkDslCodec.LowerExpr(effect.Command, blockScope), catalog)
                        .Select(c => c.QualifiedName).Distinct(StringComparer.Ordinal).ToList();
                    effect.Primitives = names.Count > 0 ? names : null;
                    break;
                }
                case AppIrWhenOp conditional:
                    LinkBlock(conditional.Then, scope, catalog, diags, action);
                    LinkBlock(conditional.Else, scope, catalog, diags, action);
                    break;
            }
        }
    }

    /// <summary>Primitive contracts called anywhere in <paramref name="node"/> (<c>Receiver selector: …</c> with a class receiver).</summary>
    public static IEnumerable<AppIrPrimitiveContract> Calls(StxNode node, CanonicalPrimitiveCatalog catalog)
    {
        var found = new List<AppIrPrimitiveContract>();
        void Visit(StxNode? n)
        {
            switch (n)
            {
                case null:
                    return;
                case StxSend send:
                    if (send.Receiver is StxVariable v && v.Name.Length > 0 && char.IsUpper(v.Name[0])
                        && catalog.TryGetByCall(v.Name, send.Selector, out var contract))
                        found.Add(contract);
                    Visit(send.Receiver);
                    foreach (var a in send.Arguments) Visit(a);
                    return;
                case StxCascade cascade:
                    Visit(cascade.Receiver);
                    foreach (var m in cascade.Messages)
                    {
                        if (cascade.Receiver is StxVariable cv && cv.Name.Length > 0 && char.IsUpper(cv.Name[0])
                            && catalog.TryGetByCall(cv.Name, m.Selector, out var cc))
                            found.Add(cc);
                        foreach (var a in m.Arguments) Visit(a);
                    }
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Visit(s);
                    return;
                case StxAssign assign: Visit(assign.Value); return;
                case StxReturn ret: Visit(ret.Value); return;
                case StxDictionary dict: foreach (var i in dict.Items) Visit(i); return;
                case StxBraceArray brace: foreach (var i in brace.Items) Visit(i); return;
                case StxLiteralArray arr: foreach (var i in arr.Elements) Visit(i); return;
            }
        }
        Visit(node);
        return found;
    }
}
