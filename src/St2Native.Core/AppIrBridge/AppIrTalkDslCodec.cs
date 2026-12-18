using St2Native.Core.AppIr;

namespace St2Native.Core.AppIrBridge;

/// <summary>Names of the method parameters/temps that give TalkDSL expressions their AppIr meaning.</summary>
public sealed record AppIrCodecScope(string Model = "model", string? Msg = null, string? Dispatch = null, string? Temp = null);

/// <summary>
/// Converts between TalkDSL syntax and AppIr expressions/ops. Lifting is verify-or-raw at every node:
/// a structured form is used only when lowering it reproduces the original tree.
/// </summary>
public static class AppIrTalkDslCodec
{
    private const string Talkdsl = "talkdsl";

    // ------------------------------------------------------------ expressions: lift

    public static AppIrExpr LiftExpr(StxNode node, AppIrCodecScope scope)
    {
        AppIrExpr? lifted = null;
        try
        {
            lifted = TryLiftExpr(node, scope);
        }
        catch (InvalidOperationException)
        {
            lifted = null;
        }
        if (lifted is not null && lifted is not AppIrRawExpr && SameTree(LowerExpr(lifted, scope), node))
            return lifted;
        return Raw(node);
    }

    private static AppIrRawExpr Raw(StxNode node) => new() { Code = StSyntax.Print(node) };

    private static AppIrExpr? TryLiftExpr(StxNode node, AppIrCodecScope scope)
    {
        switch (node)
        {
            case StxLiteral lit:
                return LiftLiteral(lit);
            case StxLiteralArray arr:
                return new AppIrListExpr { Items = arr.Elements.Select(e => LiftExpr(e, scope)).ToList() };
            case StxDictionary dict:
            {
                var fields = new List<AppIrNamedExpr>();
                foreach (var item in dict.Items)
                {
                    if (!IsAssociation(item, out var key, out var value)) return null;
                    fields.Add(new AppIrNamedExpr { Name = key, Value = LiftExpr(value, scope) });
                }
                return new AppIrRecordExpr { Fields = fields };
            }
            case StxVariable v:
                if (scope.Msg is not null && v.Name == scope.Msg) return new AppIrPayloadExpr();
                return new AppIrVarExpr { Name = v.Name };
            case StxBlock block:
                return TryLiftDispatch(block, scope);
            case StxCascade cascade:
                return TryLiftWidget(cascade, scope);
            case StxSend send:
                return TryLiftSend(send, scope);
            default:
                return null;
        }
    }

    private static AppIrExpr LiftLiteral(StxLiteral lit) => lit.Kind switch
    {
        StxLiteralKind.Integer => new AppIrLiteralExpr { Type = "int", Value = lit.Text },
        StxLiteralKind.Float => new AppIrLiteralExpr { Type = "float", Value = lit.Text },
        StxLiteralKind.String => new AppIrLiteralExpr { Type = "string", Value = lit.Text },
        StxLiteralKind.Symbol => new AppIrLiteralExpr { Type = "symbol", Value = lit.Text },
        StxLiteralKind.Character => new AppIrLiteralExpr { Type = "char", Value = lit.Text },
        StxLiteralKind.True => new AppIrLiteralExpr { Type = "bool", Value = "true" },
        StxLiteralKind.False => new AppIrLiteralExpr { Type = "bool", Value = "false" },
        _ => new AppIrLiteralExpr { Type = "nil" }
    };

    private static AppIrExpr? TryLiftSend(StxSend send, AppIrCodecScope scope)
    {
        if (send.Selector == "at:" && send.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Symbol } key && send.Receiver is StxVariable recv)
        {
            if (recv.Name == scope.Model) return new AppIrFieldExpr { Name = key.Text };
            if (scope.Temp is not null && recv.Name == scope.Temp) return new AppIrFieldExpr { Name = key.Text, At = "current" };
            if (scope.Msg is not null && recv.Name == scope.Msg) return new AppIrPayloadExpr { Key = key.Text };
        }

        if (send.Receiver is StxVariable { Name: "self" })
            return new AppIrViewRefExpr { Selector = send.Selector, Args = send.Arguments.Select(a => LiftExpr(a, scope)).ToList() };

        if (send.Arguments.Count == 0)
        {
            if (send.Selector == "new" && send.Receiver is StxVariable kind && IsClassName(kind.Name))
                return new AppIrWidgetExpr { Widget = kind.Name };
            return new AppIrUnaryExpr { Op = send.Selector, Operand = LiftExpr(send.Receiver, scope) };
        }

        if (StSyntax.IsBinary(send.Selector))
            return new AppIrBinaryExpr { Op = send.Selector, Left = LiftExpr(send.Receiver, scope), Right = LiftExpr(send.Arguments[0], scope) };

        switch (send.Selector)
        {
            case "ifTrue:ifFalse:":
            case "ifFalse:ifTrue:":
            {
                if (!TrySingleExprBlock(send.Arguments[0], out var first) || !TrySingleExprBlock(send.Arguments[1], out var second))
                    return null;
                bool elseFirst = send.Selector == "ifFalse:ifTrue:";
                return new AppIrIfExpr
                {
                    Condition = LiftExpr(send.Receiver, scope),
                    Then = LiftExpr(elseFirst ? second! : first!, scope),
                    Else = LiftExpr(elseFirst ? first! : second!, scope),
                    ElseFirst = elseFirst
                };
            }
            case "ifTrue:":
                return TrySingleExprBlock(send.Arguments[0], out var onlyThen)
                    ? new AppIrIfExpr { Condition = LiftExpr(send.Receiver, scope), Then = LiftExpr(onlyThen!, scope) }
                    : null;
            case "ifFalse:":
                return TrySingleExprBlock(send.Arguments[0], out var onlyElse)
                    ? new AppIrIfExpr { Condition = LiftExpr(send.Receiver, scope), Else = LiftExpr(onlyElse!, scope) }
                    : null;
            case "match:":
            {
                if (send.Arguments[0] is not StxDictionary dict) return null;
                var cases = new List<AppIrMatchCase>();
                foreach (var item in dict.Items)
                {
                    if (!IsAssociation(item, out var caseKey, out var caseValue) || !TrySingleExprBlock(caseValue, out var body))
                        return null;
                    cases.Add(new AppIrMatchCase { Value = caseKey, Body = LiftExpr(body!, scope) });
                }
                return new AppIrMatchExpr { On = LiftExpr(send.Receiver, scope), Cases = cases };
            }
        }
        return null;
    }

    private static AppIrExpr? TryLiftWidget(StxCascade cascade, AppIrCodecScope scope)
    {
        if (cascade.Receiver is not StxSend { Selector: "new", Arguments.Count: 0, Receiver: StxVariable kind } || !IsClassName(kind.Name))
            return null;
        var messages = cascade.Messages;
        if (messages.Count < 2 || messages[^1] is not { Selector: "yourself", Arguments.Count: 0 })
            return null;
        var widget = new AppIrWidgetExpr { Widget = kind.Name };
        foreach (var m in messages.Take(messages.Count - 1))
        {
            if (m.Arguments.Count == 0 && !StSyntax.IsBinary(m.Selector))
                widget.Members.Add(new AppIrWidgetMember { Flag = m.Selector });
            else if (m.Selector == "add:")
                widget.Members.Add(new AppIrWidgetMember { Child = LiftExpr(m.Arguments[0], scope) });
            else if (m.Arguments.Count == 1 && StSyntax.IsKeyword(m.Selector))
                widget.Members.Add(new AppIrWidgetMember { Prop = m.Selector[..^1], Value = LiftExpr(m.Arguments[0], scope) });
            else
                return null;
        }
        return widget;
    }

    private static AppIrExpr? TryLiftDispatch(StxBlock block, AppIrCodecScope scope)
    {
        if (scope.Dispatch is null || block.Parameters.Count > 1 || block.Temporaries.Count > 0 || block.Statements.Count != 1)
            return null;
        if (block.Statements[0] is not StxSend { Selector: "value:", Receiver: StxVariable d } send || d.Name != scope.Dispatch)
            return null;
        var param = block.Parameters.Count == 1 ? block.Parameters[0] : null;
        switch (send.Arguments[0])
        {
            case StxLiteral { Kind: StxLiteralKind.Symbol } sym:
                return new AppIrDispatchExpr { Action = sym.Text, Param = param };
            case StxDictionary dict when dict.Items.Count > 0
                && IsAssociation(dict.Items[0], out var typeKey, out var typeValue)
                && typeKey == "type" && typeValue is StxLiteral { Kind: StxLiteralKind.Symbol } action:
            {
                var payload = new List<AppIrNamedExpr>();
                foreach (var item in dict.Items.Skip(1))
                {
                    if (!IsAssociation(item, out var k, out var v)) return null;
                    payload.Add(new AppIrNamedExpr { Name = k, Value = LiftExpr(v, scope) });
                }
                return new AppIrDispatchExpr { Action = action.Text, Param = param, Payload = payload };
            }
            default:
                return null;
        }
    }

    // ------------------------------------------------------------ expressions: lower

    public static StxNode LowerExpr(AppIrExpr expr, AppIrCodecScope scope)
    {
        switch (expr)
        {
            case AppIrLiteralExpr lit:
                return lit.Type switch
                {
                    "int" => new StxLiteral(StxLiteralKind.Integer, lit.Value ?? "0"),
                    "float" => new StxLiteral(StxLiteralKind.Float, lit.Value ?? "0.0"),
                    "string" => new StxLiteral(StxLiteralKind.String, lit.Value ?? string.Empty),
                    "symbol" => new StxLiteral(StxLiteralKind.Symbol, lit.Value ?? string.Empty),
                    "char" => new StxLiteral(StxLiteralKind.Character, lit.Value ?? " "),
                    "bool" => lit.Value == "true" ? new StxLiteral(StxLiteralKind.True, "true") : new StxLiteral(StxLiteralKind.False, "false"),
                    "nil" => new StxLiteral(StxLiteralKind.Nil, "nil"),
                    _ => throw new InvalidOperationException($"Unknown literal type '{lit.Type}'.")
                };
            case AppIrListExpr list:
                return new StxLiteralArray(list.Items.Select(i => LowerExpr(i, scope)).ToList());
            case AppIrRecordExpr record:
                return new StxDictionary(record.Fields.Select(f => Association(f.Name, LowerExpr(f.Value, scope))).ToList());
            case AppIrFieldExpr field:
            {
                var receiver = field.At == "current"
                    ? scope.Temp ?? throw new InvalidOperationException($"Field '{field.Name}' reads the current state outside a sequence block.")
                    : scope.Model;
                return new StxSend(new StxVariable(receiver), "at:", new StxNode[] { Symbol(field.Name) });
            }
            case AppIrPayloadExpr payload:
            {
                var msg = new StxVariable(scope.Msg ?? throw new InvalidOperationException("Message payload used outside update."));
                return payload.Key is null ? msg : new StxSend(msg, "at:", new StxNode[] { Symbol(payload.Key) });
            }
            case AppIrVarExpr v:
                return new StxVariable(v.Name);
            case AppIrUnaryExpr unary:
                return new StxSend(LowerExpr(unary.Operand, scope), unary.Op, Array.Empty<StxNode>());
            case AppIrBinaryExpr binary:
                return new StxSend(LowerExpr(binary.Left, scope), binary.Op, new[] { LowerExpr(binary.Right, scope) });
            case AppIrIfExpr ife:
            {
                var cond = LowerExpr(ife.Condition, scope);
                StxNode? thenBlock = ife.Then is null ? null : Block(LowerExpr(ife.Then, scope));
                StxNode? elseBlock = ife.Else is null ? null : Block(LowerExpr(ife.Else, scope));
                if (thenBlock is not null && elseBlock is not null)
                    return ife.ElseFirst
                        ? new StxSend(cond, "ifFalse:ifTrue:", new[] { elseBlock, thenBlock })
                        : new StxSend(cond, "ifTrue:ifFalse:", new[] { thenBlock, elseBlock });
                if (thenBlock is not null) return new StxSend(cond, "ifTrue:", new[] { thenBlock });
                if (elseBlock is not null) return new StxSend(cond, "ifFalse:", new[] { elseBlock });
                throw new InvalidOperationException("'if' needs a then or else branch.");
            }
            case AppIrWidgetExpr widget:
            {
                var ctor = new StxSend(new StxVariable(widget.Widget), "new", Array.Empty<StxNode>());
                if (widget.Members.Count == 0) return ctor;
                var messages = widget.Members.Select(m => LowerMember(m, scope)).ToList();
                messages.Add(new StxMessage("yourself", Array.Empty<StxNode>()));
                return new StxCascade(ctor, messages);
            }
            case AppIrDispatchExpr dispatch:
            {
                var d = new StxVariable(scope.Dispatch ?? throw new InvalidOperationException("Dispatch used outside a view."));
                StxNode arg = dispatch.Payload is null
                    ? Symbol(dispatch.Action)
                    : new StxDictionary(new[] { Association("type", Symbol(dispatch.Action)) }
                        .Concat(dispatch.Payload.Select(p => Association(p.Name, LowerExpr(p.Value, scope)))).ToList());
                var parameters = dispatch.Param is null ? Array.Empty<string>() : new[] { dispatch.Param };
                return new StxBlock(parameters, Array.Empty<string>(), new StxNode[] { new StxSend(d, "value:", new[] { arg }) });
            }
            case AppIrViewRefExpr viewRef:
                return new StxSend(new StxVariable("self"), viewRef.Selector, viewRef.Args.Select(a => LowerExpr(a, scope)).ToList());
            case AppIrMatchExpr match:
                return new StxSend(LowerExpr(match.On, scope), "match:", new StxNode[]
                {
                    new StxDictionary(match.Cases.Select(c => Association(c.Value, Block(LowerExpr(c.Body, scope)))).ToList())
                });
            case AppIrRawExpr raw:
            {
                if (raw.Lang is not null && raw.Lang != Talkdsl)
                    throw new InvalidOperationException($"Cannot print {raw.Lang} code as TalkDSL: {raw.Code}");
                if (!StSyntax.TryParseExpression(raw.Code, out var node, out var error))
                    throw new InvalidOperationException($"Invalid TalkDSL in raw expression: {error}\n{raw.Code}");
                return node!;
            }
            default:
                throw new InvalidOperationException($"Unknown AppIr expression {expr.GetType().Name}.");
        }
    }

    private static StxMessage LowerMember(AppIrWidgetMember member, AppIrCodecScope scope)
    {
        if (member.Flag is not null) return new StxMessage(member.Flag, Array.Empty<StxNode>());
        if (member.Child is not null) return new StxMessage("add:", new[] { LowerExpr(member.Child, scope) });
        if (member.Prop is not null && member.Value is not null)
            return new StxMessage(member.Prop + ":", new[] { LowerExpr(member.Value, scope) });
        throw new InvalidOperationException("Widget member needs a prop with a value, a flag or a child.");
    }

    // ------------------------------------------------------------ op blocks

    public static AppIrOpBlock LiftOpBlock(StxBlock block, AppIrCodecScope scope)
    {
        AppIrOpBlock? lifted = null;
        try
        {
            lifted = TryLiftOpBlock(block, scope);
        }
        catch (InvalidOperationException)
        {
            lifted = null;
        }
        if (lifted is not null && SameTree(LowerOpBlock(lifted, scope), block))
            return lifted;
        return new AppIrOpBlock { Style = "raw", Code = StSyntax.Print(block) };
    }

    private static AppIrOpBlock? TryLiftOpBlock(StxBlock block, AppIrCodecScope scope)
    {
        if (block.Parameters.Count > 0) return null;
        if (block.Temporaries.Count == 0 && block.Statements.Count == 1)
        {
            var ops = TryLiftChain(block.Statements[0], scope);
            return ops is null ? null : new AppIrOpBlock { Style = "chain", Ops = ops };
        }
        if (block.Temporaries.Count != 1 || block.Statements.Count < 2) return null;
        var temp = block.Temporaries[0];
        var stmts = block.Statements;
        if (stmts[0] is not StxAssign { Value: StxVariable start } first || first.Name != temp || start.Name != scope.Model) return null;
        if (stmts[^1] is not StxVariable last || last.Name != temp) return null;

        var seqScope = scope with { Temp = temp };
        var result = new AppIrOpBlock { Style = "sequence", Temp = temp };
        foreach (var stmt in stmts.Skip(1).Take(stmts.Count - 2))
        {
            AppIrOp? op = null;
            if (stmt is StxAssign assign && assign.Name == temp && assign.Value is StxSend step && step.Receiver is StxVariable r && r.Name == temp)
                op = TryLiftStep(step, seqScope, sequence: true);
            result.Ops.Add(op ?? new AppIrRawOp { Code = StSyntax.Print(stmt) });
        }
        return result;
    }

    private static List<AppIrOp>? TryLiftChain(StxNode node, AppIrCodecScope scope)
    {
        if (node is StxVariable v && v.Name == scope.Model)
            return new List<AppIrOp>();
        if (node is not StxSend send) return null;

        if (send.Selector == "ifTrue:ifFalse:"
            && send.Arguments[0] is StxBlock thenBlock && send.Arguments[1] is StxBlock elseBlock)
        {
            return new List<AppIrOp>
            {
                new AppIrWhenOp
                {
                    Condition = LiftExpr(send.Receiver, scope),
                    Then = LiftOpBlock(thenBlock, scope),
                    Else = LiftOpBlock(elseBlock, scope)
                }
            };
        }

        var op = TryLiftStep(send, scope, sequence: false);
        if (op is null) return null;
        var before = TryLiftChain(send.Receiver, scope);
        if (before is null) return null;
        before.Add(op);
        return before;
    }

    /// <summary>One state transformation applied to <paramref name="send"/>'s receiver.</summary>
    private static AppIrOp? TryLiftStep(StxSend send, AppIrCodecScope scope, bool sequence)
    {
        if (send.Selector == "withCmd:")
            return new AppIrEffectOp { Command = LiftExpr(send.Arguments[0], scope) };
        if (send.Selector != "at:putImmutable:" || send.Arguments[0] is not StxLiteral { Kind: StxLiteralKind.Symbol } key)
            return null;

        var field = key.Text;
        var value = send.Arguments[1];
        var readsSelf = (StxNode n) => n is StxSend { Selector: "at:", Receiver: StxVariable rv, Arguments: [StxLiteral { Kind: StxLiteralKind.Symbol } k] }
            && k.Text == field && rv.Name == (sequence ? scope.Temp : scope.Model);

        if (value is StxSend vs && readsSelf(vs.Receiver))
        {
            if (vs.Selector == "ifTrue:ifFalse:"
                && IsBlockOf(vs.Arguments[0], StxLiteralKind.False) && IsBlockOf(vs.Arguments[1], StxLiteralKind.True))
                return new AppIrToggleOp { Field = field };
            if (vs.Selector == "addImmutable:")
                return new AppIrAddOp { Field = field, Value = LiftExpr(vs.Arguments[0], scope) };
            if (vs.Selector == "removeAtImmutable:")
                return new AppIrRemoveAtOp { Field = field, Index = LiftExpr(vs.Arguments[0], scope) };
        }
        return new AppIrSetOp { Field = field, Value = LiftExpr(value, scope) };
    }

    public static StxBlock LowerOpBlock(AppIrOpBlock block, AppIrCodecScope scope)
    {
        switch (block.Style)
        {
            case "raw":
                if (!StSyntax.TryParseExpression(block.Code ?? string.Empty, out var node, out var error) || node is not StxBlock rawBlock)
                    throw new InvalidOperationException($"Raw op block must be a TalkDSL block: {error}\n{block.Code}");
                return rawBlock;
            case "chain":
            {
                StxNode acc = new StxVariable(scope.Model);
                for (int i = 0; i < block.Ops.Count; i++)
                {
                    var op = block.Ops[i];
                    if (op is AppIrWhenOp when)
                    {
                        if (i != 0) throw new InvalidOperationException("'when' must be the first op of a chain block.");
                        acc = new StxSend(LowerExpr(when.Condition, scope), "ifTrue:ifFalse:", new StxNode[]
                        {
                            LowerOpBlock(when.Then, scope), LowerOpBlock(when.Else, scope)
                        });
                        continue;
                    }
                    acc = LowerStep(acc, op, scope, sequence: false);
                }
                return Block(acc);
            }
            case "sequence":
            {
                var temp = block.Temp ?? "next";
                var seqScope = scope with { Temp = temp };
                var stmts = new List<StxNode> { new StxAssign(temp, new StxVariable(scope.Model)) };
                foreach (var op in block.Ops)
                {
                    if (op is AppIrRawOp raw)
                    {
                        if (!StSyntax.TryParseExpression(raw.Code, out var rawNode, out var rawError))
                            throw new InvalidOperationException($"Invalid TalkDSL in raw op: {rawError}\n{raw.Code}");
                        stmts.Add(rawNode!);
                        continue;
                    }
                    if (op is AppIrWhenOp) throw new InvalidOperationException("'when' is not supported in sequence blocks.");
                    stmts.Add(new StxAssign(temp, LowerStep(new StxVariable(temp), op, seqScope, sequence: true)));
                }
                stmts.Add(new StxVariable(temp));
                return new StxBlock(Array.Empty<string>(), new[] { temp }, stmts);
            }
            default:
                throw new InvalidOperationException($"Unknown op block style '{block.Style}'.");
        }
    }

    private static StxNode LowerStep(StxNode receiver, AppIrOp op, AppIrCodecScope scope, bool sequence)
    {
        StxNode ReadSelf(string field) => new StxSend(new StxVariable(sequence ? scope.Temp! : scope.Model), "at:", new StxNode[] { Symbol(field) });
        StxNode Put(string field, StxNode value) => new StxSend(receiver, "at:putImmutable:", new[] { Symbol(field), value });

        return op switch
        {
            AppIrSetOp set => Put(set.Field, LowerExpr(set.Value, scope)),
            AppIrToggleOp toggle => Put(toggle.Field, new StxSend(ReadSelf(toggle.Field), "ifTrue:ifFalse:", new StxNode[]
            {
                Block(new StxLiteral(StxLiteralKind.False, "false")), Block(new StxLiteral(StxLiteralKind.True, "true"))
            })),
            AppIrAddOp add => Put(add.Field, new StxSend(ReadSelf(add.Field), "addImmutable:", new[] { LowerExpr(add.Value, scope) })),
            AppIrRemoveAtOp removeAt => Put(removeAt.Field, new StxSend(ReadSelf(removeAt.Field), "removeAtImmutable:", new[] { LowerExpr(removeAt.Index, scope) })),
            AppIrEffectOp effect => new StxSend(receiver, "withCmd:", new[] { LowerExpr(effect.Command, scope) }),
            AppIrRawOp => throw new InvalidOperationException("Raw ops are only supported in sequence blocks."),
            _ => throw new InvalidOperationException($"Unsupported op {op.GetType().Name} here.")
        };
    }

    // ------------------------------------------------------------ helpers

    public static bool SameTree(StxNode a, StxNode b) => StSyntax.Dump(a) == StSyntax.Dump(b);

    public static StxNode Symbol(string name) => new StxLiteral(StxLiteralKind.Symbol, name);

    public static StxNode Association(string key, StxNode value) => new StxSend(Symbol(key), "->", new[] { value });

    public static StxBlock Block(StxNode statement) => new(Array.Empty<string>(), Array.Empty<string>(), new[] { statement });

    public static bool IsAssociation(StxNode node, out string key, out StxNode value)
    {
        if (node is StxSend { Selector: "->", Receiver: StxLiteral { Kind: StxLiteralKind.Symbol } k } send)
        {
            key = k.Text;
            value = send.Arguments[0];
            return true;
        }
        key = string.Empty;
        value = node;
        return false;
    }

    private static bool TrySingleExprBlock(StxNode node, out StxNode? statement)
    {
        if (node is StxBlock { Parameters.Count: 0, Temporaries.Count: 0, Statements.Count: 1 } block && block.Statements[0] is not StxReturn)
        {
            statement = block.Statements[0];
            return true;
        }
        statement = null;
        return false;
    }

    private static bool IsBlockOf(StxNode node, StxLiteralKind kind)
        => TrySingleExprBlock(node, out var s) && s is StxLiteral lit && lit.Kind == kind;

    private static bool IsClassName(string name) => name.Length > 0 && char.IsUpper(name[0]);

    /// <summary>Best-effort canonical AppIr type of a literal initial value; null when unknown.</summary>
    public static string? InferType(AppIrExpr expr) => expr switch
    {
        AppIrLiteralExpr { Type: "string" } or AppIrLiteralExpr { Type: "symbol" } => "String",
        AppIrLiteralExpr { Type: "int" } => "Int64",
        AppIrLiteralExpr { Type: "float" } => "Float64",
        AppIrLiteralExpr { Type: "bool" } => "Bool",
        AppIrListExpr list when list.Items.Count > 0 && list.Items.Select(InferType).Distinct().Count() == 1 && InferType(list.Items[0]) is { } element
            => $"List<{element}>",
        _ => null
    };
}
