using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Interpreter;

public record StSymbol(string Name)
{
    public override string ToString() => $"#{Name}";
}

public class StInstance
{
    public string ClassName { get; }
    public Dictionary<string, object?> Fields { get; } = new();
    public StInstance(string className) => ClassName = className;
    public override string ToString() => $"a {ClassName}";
}

public class StBlock
{
    public List<string> Parameters { get; }
    public string Body { get; }
    public Dictionary<string, object?> CapturedEnv { get; }
    private readonly SmalltalkInterpreter _interpreter;

    public StBlock(List<string> parameters, string body, Dictionary<string, object?> capturedEnv, SmalltalkInterpreter interpreter)
    {
        Parameters = parameters;
        Body = body;
        CapturedEnv = new Dictionary<string, object?>(capturedEnv);
        _interpreter = interpreter;
    }

    public virtual object? Value(params object?[] args)
    {
        var env = new Dictionary<string, object?>(CapturedEnv);
        for (int i = 0; i < Parameters.Count && i < args.Length; i++)
            env[Parameters[i]] = args[i];
        var paramSig = Parameters.Count > 0
            ? $"[{string.Join(" ", Parameters.Select(p => ":" + p))} | ...]"
            : "[ ... ]";
        _interpreter.EnterBlock();
        _interpreter.Debugger.PushFrame(new DebugFrame
        {
            MethodDisplayName = paramSig,
            IsBlock = true,
            MethodSource = Body,
            Env = env
        });
        object? result = null;
        try
        {
            result = _interpreter.EvalBlockBody(Body, env);
            return result;
        }
        catch (SmalltalkInterpreter.NonLocalReturn nlr)
        {
            result = nlr.Value;
            throw;
        }
        finally
        {
            _interpreter.Debugger.PopFrame(result);
            _interpreter.ExitBlock();
        }
    }
}

public class StWidgetNode
{
    public string Kind { get; set; } = string.Empty;
    public Dictionary<string, object?> Props { get; } = new();
    public List<StWidgetNode> Children { get; } = new();
    public StBlock? OnTap { get; set; }
}

public class SmalltalkInterpreter
{
    private readonly string _projectRoot;
    private List<ClassNode> _classes;
    private List<MethodNode> _methods;

    public SmalltalkDebugger Debugger { get; } = new();

    public SmalltalkInterpreter(string projectRoot, List<ClassNode> classes, List<MethodNode> methods)
    {
        _projectRoot = projectRoot;
        _classes = classes;
        _methods = methods;
    }

    public void ReloadDefinitions(List<ClassNode> classes, List<MethodNode> methods)
    {
        _classes = classes;
        _methods = methods;
    }

    public StInstance Instantiate(string className)
    {
        var inst = new StInstance(className);
        var chain = new List<ClassNode>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            var cls = _classes.FirstOrDefault(c => c.Name == current);
            if (cls is null) break;
            chain.Add(cls);
            current = cls.SuperclassName;
        }

        // Initialize from root superclass down to leaf class so inherited ivars exist on the instance.
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            foreach (var ivar in chain[i].InstanceVariables)
                inst.Fields.TryAdd(ivar, null);
        }
        return inst;
    }

    private readonly AsyncLocal<int> _blockDepth = new();

    internal sealed class NonLocalReturn(object? value) : Exception
    {
        public object? Value { get; } = value;
    }

    internal void EnterBlock() => _blockDepth.Value++;
    internal void ExitBlock() => _blockDepth.Value = Math.Max(0, _blockDepth.Value - 1);

    public static string FormatValue(object? value, int depth = 0)
    {
        if (value is null) return "nil";
        if (depth > 3) return value.ToString() ?? "...";
        return value switch
        {
            bool b => b ? "true" : "false",
            string s => $"'{s}'",
            StSymbol sym => sym.ToString(),
            SuperRef sref => string.IsNullOrEmpty(sref.StartClassName)
                ? $"super -> {FormatValue(sref.Receiver, depth + 1)}"
                : $"super ({sref.StartClassName}) -> {FormatValue(sref.Receiver, depth + 1)}",
            StInstance inst => inst.ToString(),
            StWidgetNode w => $"a {w.Kind}(children: {w.Children.Count})",
            StBlock blk => blk.Parameters.Count > 0
                ? $"[ {string.Join(" ", blk.Parameters.Select(p => ":" + p))} | {blk.Body} ]"
                : $"[ {blk.Body} ]",
            Dictionary<object, object?> dict =>
                $"#{{ {string.Join(". ", dict.Select(kv => $"{FormatValue(kv.Key, depth + 1)} -> {FormatValue(kv.Value, depth + 1)}"))} }}",
            List<object?> list =>
                $"#( {string.Join(" ", list.Select(item => FormatValue(item, depth + 1)))} )",
            _ => value.ToString() ?? "nil"
        };
    }

    private static string FormatForTranscript(object? value) => value switch
    {
        null => "nil",
        string s => s,
        _ => FormatValue(value)
    };

    public object? Evaluate(string expression, Dictionary<string, object?>? env = null)
    {
        env ??= new Dictionary<string, object?>();
        bool pushedRoot = Debugger.CurrentDepth == 0;
        if (pushedRoot)
        {
            Debugger.PushFrame(new DebugFrame
            {
                MethodDisplayName = "<Workspace>",
                MethodSource = expression,
                Env = env
            });
        }

        object? result = null;
        try
        {
            result = EvalBlockBody(expression, env);
            return result;
        }
        catch (NonLocalReturn nlr)
        {
            result = nlr.Value;
            return result;
        }
        finally
        {
            if (pushedRoot)
                Debugger.PopFrame(result);
        }
    }

    public object? SendMessage(object? receiver, string selector, params object?[] args)
    {
        if (selector == "halt")
        {
            Debugger.TriggerHalt("self halt");
            return UnwrapSuper(receiver);
        }

        if (selector == "haltIf:" && args.Length > 0)
        {
            var cond = args[0] is StBlock condBlock ? condBlock.Value() : args[0];
            if (Equals(cond, true))
                Debugger.TriggerHalt("self haltIf:");
            return UnwrapSuper(receiver);
        }

        if (selector == "inspect")
        {
            var target = UnwrapSuper(receiver);
            Debugger.WriteTranscript($"[INSPECT] {FormatValue(target)}\n");
            return target;
        }

        if (receiver is null) return null;

        if (receiver is SuperRef sref)
        {
            if (!string.IsNullOrEmpty(sref.StartClassName))
            {
                var superMethod = FindMethod(sref.StartClassName, selector, sref.IsClassSide);
                if (superMethod is not null)
                    return InvokeMethod(superMethod, sref.Receiver, args);
            }

            if (sref.IsClassSide && selector == "new" && sref.Receiver is ClassRef superClassRef)
                return Instantiate(superClassRef.ClassName);

            if (!sref.IsClassSide && selector == "init" && sref.StartClassName == "SmalltalkMVUApp")
                return new Dictionary<object, object?>();

            if (selector == "yourself")
                return sref.Receiver;

            if (selector == "asString")
                return sref.Receiver is StSymbol superSym ? superSym.Name : sref.Receiver.ToString();

            if (selector == "match:" && args.Length > 0 && args[0] is Dictionary<object, object?> superCases)
                return EvalMatch(sref.Receiver, superCases);

            return null;
        }

        if (receiver is ClassRef cref)
        {
            var clsMethod = FindMethod(cref.ClassName, selector, isClassSide: true);
            if (clsMethod is not null)
                return InvokeMethod(clsMethod, cref, args);
            if (selector == "new")
                return Instantiate(cref.ClassName);
        }

        if (receiver is StInstance inst)
        {
            var method = FindMethod(inst.ClassName, selector, isClassSide: false);
            if (method is not null)
                return InvokeMethod(method, inst, args);
        }

        if (receiver is StWidgetNode widget)
        {
            if (selector == "yourself") return widget;
            if (selector == "add:" && args.Length > 0 && args[0] is StWidgetNode child)
            {
                widget.Children.Add(child);
                return widget;
            }
            if (selector == "bold" || selector == "italic")
            {
                widget.Props[selector] = true;
                return widget;
            }
            if (selector.EndsWith(':') && args.Length > 0)
            {
                widget.Props[selector.TrimEnd(':')] = args[0];
                return widget;
            }
            if (selector == "onTap:" && args.Length > 0 && args[0] is StBlock tapBlock)
            {
                widget.OnTap = tapBlock;
                return widget;
            }
        }

        if (receiver is StBlock block)
        {
            if (selector == "value") return block.Value();
            if (selector == "value:") return block.Value(args.ElementAtOrDefault(0));
            if (selector == "value:value:") return block.Value(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1));
        }

        if (receiver is bool b)
        {
            if (selector == "ifTrue:" && args[0] is StBlock tb) return b ? tb.Value() : null;
            if (selector == "ifFalse:" && args[0] is StBlock fb) return !b ? fb.Value() : null;
            if (selector == "ifTrue:ifFalse:" && args[0] is StBlock tb2 && args[1] is StBlock fb2)
                return b ? tb2.Value() : fb2.Value();
        }

        if (receiver is Dictionary<object, object?> dict)
        {
            if (selector == "at:" && args.Length > 0)
                return TryDictGet(dict, args[0]);
            if (selector == "at:put:" && args.Length > 1)
            {
                dict[args[0]!] = args[1];
                return args[1];
            }
            if (selector == "at:putImmutable:" && args.Length > 1)
            {
                var copy = new Dictionary<object, object?>(dict);
                SetDictKey(copy, args[0]!, args[1]);
                return copy;
            }
        }

        if (receiver is List<object?> list)
        {
            if (selector == "size") return list.Count;
            if (selector == "isEmpty") return list.Count == 0;
            if (selector == "notEmpty") return list.Count > 0;
            if (selector == "addImmutable:" && args.Length > 0)
            {
                var copy = new List<object?>(list) { args[0] };
                return copy;
            }
            if (selector == "removeAtImmutable:" && args.Length > 0)
            {
                var copy = new List<object?>(list);
                int idx = Convert.ToInt32(args[0]) - 1;
                if (idx >= 0 && idx < copy.Count) copy.RemoveAt(idx);
                return copy;
            }
            if (selector == "collect:" && args[0] is StBlock cb)
                return list.Select(item => cb.Value(item)).ToList();
            if (selector == "select:" && args[0] is StBlock sb)
                return list.Where(item => Equals(sb.Value(item), true)).ToList();
        }

        if (selector == "match:" && args.Length > 0 && args[0] is Dictionary<object, object?> cases)
            return EvalMatch(receiver, cases);

        if (receiver is GlobalPrimitive prim)
            return EvalPrimitive(prim.Name, selector, args);

        if (selector == "asString") return receiver is StSymbol sym ? sym.Name : receiver.ToString();
        if (selector == "yourself") return receiver;

        return null;
    }

    private object? EvalMatch(object receiver, Dictionary<object, object?> cases)
    {
        var matched = TryDictGet(cases, receiver);
        if (matched is StBlock mb) return mb.Value(receiver);
        if (matched is not null) return matched;

        var wildcard = TryDictGet(cases, new StSymbol("_"));
        if (wildcard is StBlock wb) return wb.Value(receiver);
        return wildcard;
    }

    private static object? UnwrapSuper(object? value) => value is SuperRef sr ? sr.Receiver : value;

    private string FindSuperclassName(string className)
        => _classes.FirstOrDefault(c => c.Name == className)?.SuperclassName ?? string.Empty;

    private MethodNode? FindMethod(string className, string selector, bool isClassSide)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            var m = _methods.FirstOrDefault(x =>
                x.ClassName == current &&
                x.IsClassSide == isClassSide &&
                x.Selector == selector);
            if (m is not null) return m;
            current = _classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return null;
    }

    private object? InvokeMethod(MethodNode method, object receiver, object?[] args)
    {
        var superclassName = FindSuperclassName(method.ClassName);
        var env = new Dictionary<string, object?>
        {
            ["self"] = receiver,
            ["super"] = new SuperRef(receiver, superclassName, method.IsClassSide)
        };
        foreach (var tmp in method.Temporaries)
            env[tmp] = null;
        for (int i = 0; i < method.Parameters.Count && i < args.Length; i++)
            env[method.Parameters[i]] = args[i];

        Debugger.PushFrame(new DebugFrame
        {
            MethodDisplayName = SmalltalkDebugger.MakeBreakpointKey(method.ClassName, method.Selector, method.IsClassSide),
            ClassName = method.ClassName,
            Selector = method.Selector,
            IsClassSide = method.IsClassSide,
            FilePath = method.FilePath,
            StartLine = method.StartLine,
            MethodSource = method.RawSource,
            Env = env
        });

        object? result = null;
        try
        {
            result = UnwrapSuper(EvalBlockBody(method.BodySource, env));
        }
        catch (NonLocalReturn nlr)
        {
            result = UnwrapSuper(nlr.Value);
        }
        finally
        {
            Debugger.PopFrame(result);
        }

        return result;
    }

    internal object? EvalBlockBody(string body, Dictionary<string, object?> env)
    {
        var clean = Regex.Replace(body, "\"[^\"]*\"", " ").Trim();
        if (string.IsNullOrWhiteSpace(clean)) return null;

        var tempMatch = Regex.Match(clean, @"^\|\s*([A-Za-z_][A-Za-z0-9_\s]*)\|\s*", RegexOptions.Singleline);
        if (tempMatch.Success)
        {
            foreach (var tmp in tempMatch.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                env.TryAdd(tmp.Trim(), null);
            clean = clean[tempMatch.Length..].Trim();
            if (string.IsNullOrWhiteSpace(clean)) return null;
        }

        var statements = SplitTopLevel(clean, '.')
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .ToList();
        object? lastVal = null;

        for (int i = 0; i < statements.Count; i++)
        {
            var stmt = statements[i];
            var inlineTemp = Regex.Match(stmt, @"^\|\s*([A-Za-z_][A-Za-z0-9_\s]*)\|\s*", RegexOptions.Singleline);
            if (inlineTemp.Success)
            {
                foreach (var tmp in inlineTemp.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    env.TryAdd(tmp.Trim(), null);
                stmt = stmt[inlineTemp.Length..].Trim();
                if (string.IsNullOrEmpty(stmt)) continue;
            }

            Debugger.OnBeforeStatement(stmt, i, statements.Count, env);

            bool isReturn = stmt.StartsWith('^');
            if (isReturn) stmt = stmt[1..].Trim();

            var assignMatch = Regex.Match(stmt, @"^([A-Za-z_][A-Za-z0-9_]*)\s*:=\s*(.+)$", RegexOptions.Singleline);
            if (assignMatch.Success)
            {
                var varName = assignMatch.Groups[1].Value;
                var val = UnwrapSuper(EvalExpression(assignMatch.Groups[2].Value.Trim(), env));
                if (!env.ContainsKey(varName) &&
                    env.TryGetValue("self", out var selfObj) &&
                    selfObj is StInstance selfInst &&
                    selfInst.Fields.ContainsKey(varName))
                {
                    selfInst.Fields[varName] = val;
                }
                else
                {
                    env[varName] = val;
                }
                lastVal = val;
            }
            else
            {
                lastVal = EvalExpression(stmt, env);
            }

            if (isReturn)
            {
                lastVal = UnwrapSuper(lastVal);
                if (_blockDepth.Value > 0)
                    throw new NonLocalReturn(lastVal);
                return lastVal;
            }
        }

        return UnwrapSuper(lastVal);
    }

    private object? EvalExpression(string expr, Dictionary<string, object?> env)
    {
        expr = expr.Trim();
        if (string.IsNullOrEmpty(expr)) return null;

        if (expr.StartsWith('(') && FindClosingDelimiter(expr, 0, '(', ')') == expr.Length - 1)
            return EvalExpression(expr[1..^1], env);

        if (expr.StartsWith("#{") && expr.EndsWith('}'))
        {
            var inner = expr[2..^1].Trim();
            var dict = new Dictionary<object, object?>();
            foreach (var entry in SplitTopLevel(inner, '.'))
            {
                var e = entry.Trim();
                if (string.IsNullOrEmpty(e)) continue;
                var arrowIdx = FindTopLevelToken(e, "->");
                if (arrowIdx > 0)
                {
                    var k = EvalExpression(e[..arrowIdx].Trim(), env);
                    var v = EvalExpression(e[(arrowIdx + 2)..].Trim(), env);
                    if (k is not null) dict[k] = v;
                }
            }
            return dict;
        }

        if (expr.StartsWith("#(") && expr.EndsWith(')'))
        {
            var inner = expr[2..^1].Trim();
            return SplitTopLevelWhitespace(inner).Select(tok => EvalExpression(tok, env)).ToList();
        }

        if (expr.StartsWith('[') && FindClosingDelimiter(expr, 0, '[', ']') == expr.Length - 1)
        {
            var inner = expr[1..^1].Trim();
            var parameters = new List<string>();
            var body = inner;
            var barIdx = FindTopLevelToken(inner, "|");
            if (barIdx >= 0 && inner.TrimStart().StartsWith(':'))
            {
                parameters = inner[..barIdx]
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.TrimStart(':'))
                    .ToList();
                body = inner[(barIdx + 1)..].Trim();
            }
            return new StBlock(parameters, body, env, this);
        }

        if (expr.StartsWith('\'') && expr.Length >= 2 && expr.IndexOf('\'', 1) == expr.Length - 1)
            return expr[1..^1];

        if (expr.StartsWith('#') && !expr.Contains(' '))
            return new StSymbol(expr[1..]);

        if (double.TryParse(expr, out var num))
            return expr.Contains('.') ? num : (int)num;

        if (expr == "true") return true;
        if (expr == "false") return false;
        if (expr == "nil") return null;

        if (Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            if (env.TryGetValue(expr, out var v)) return v;
            if (env.TryGetValue("self", out var selfVal) &&
                selfVal is StInstance selfInst &&
                selfInst.Fields.TryGetValue(expr, out var fieldVal))
                return fieldVal;
            if (_classes.Any(c => c.Name == expr)) return new ClassRef(expr);
            return new GlobalPrimitive(expr);
        }

        var cascadeParts = SplitTopLevel(expr, ';');
        if (cascadeParts.Count > 1)
        {
            var (receiverExpr, firstMsg) = SplitReceiverAndMessage(cascadeParts[0]);
            var receiver = EvalExpression(receiverExpr, env);
            firstMsg = firstMsg.Trim();

            // `HorizontalStack new spacing: 12; yourself` — leading unaries (new)
            // produce the object that receives the keyword and the rest of the cascade.
            var firstKeywords = FindTopLevelKeywords(firstMsg);
            if (firstKeywords.Count > 0 && firstKeywords[0].Start > 0)
            {
                var leadingUnary = firstMsg[..firstKeywords[0].Start].Trim();
                foreach (var tok in SplitTopLevelWhitespace(leadingUnary))
                    receiver = SendMessage(receiver, tok.Trim());
                firstMsg = firstMsg[firstKeywords[0].Start..].Trim();
            }

            var lastResult = EvalSingleMessageChain(receiver, firstMsg, env);
            for (int i = 1; i < cascadeParts.Count; i++)
                lastResult = EvalSingleMessageChain(receiver, cascadeParts[i].Trim(), env);
            return lastResult;
        }

        var topKeywords = FindTopLevelKeywords(expr);
        if (topKeywords.Count > 0 && topKeywords[0].Start > 0)
        {
            var recVal = EvalExpression(expr[..topKeywords[0].Start].Trim(), env);
            return EvalSingleMessageChain(recVal, expr[topKeywords[0].Start..].Trim(), env);
        }

        foreach (var op in new[] { "==", ">=", "<=", ">", "<", "+", "-", "*", "/", "," })
        {
            var opIdx = FindTopLevelBinaryOp(expr, op);
            if (opIdx > 0)
            {
                var left = EvalExpression(expr[..opIdx].Trim(), env);
                var right = EvalExpression(expr[(opIdx + op.Length)..].Trim(), env);
                return ApplyBinaryOp(op, left, right);
            }
        }

        var (recText, msgText) = SplitReceiverAndMessage(expr);
        if (!string.IsNullOrEmpty(msgText))
        {
            var recVal = EvalExpression(recText, env);
            return EvalSingleMessageChain(recVal, msgText, env);
        }

        return null;
    }

    private object? EvalSingleMessageChain(object? receiver, string msgChain, Dictionary<string, object?> env)
    {
        msgChain = msgChain.Trim();
        if (string.IsNullOrEmpty(msgChain)) return receiver;

        var kwPositions = FindTopLevelKeywords(msgChain);
        if (kwPositions.Count > 0)
        {
            if (kwPositions[0].Start > 0)
            {
                var leadingUnary = msgChain[..kwPositions[0].Start].Trim();
                foreach (var tok in SplitTopLevelWhitespace(leadingUnary))
                {
                    receiver = SendMessage(receiver, tok.Trim());
                }
            }

            var selector = "";
            var args = new List<object?>();
            for (int i = 0; i < kwPositions.Count; i++)
            {
                var (kw, start, endOfColon) = kwPositions[i];
                selector += kw;
                int nextStart = (i + 1 < kwPositions.Count) ? kwPositions[i + 1].Start : msgChain.Length;
                var argText = msgChain[endOfColon..nextStart].Trim();
                args.Add(UnwrapSuper(EvalExpression(argText, env)));
            }
            return SendMessage(receiver, selector, args.ToArray());
        }

        var unaryTokens = SplitTopLevelWhitespace(msgChain);
        var current = receiver;
        foreach (var tok in unaryTokens)
        {
            current = SendMessage(current, tok.Trim());
        }
        return current;
    }

    private static object? ApplyBinaryOp(string op, object? left, object? right)
    {
        left = UnwrapSuper(left);
        right = UnwrapSuper(right);
        if (op == ",") return $"{left}{right}";
        if (op == "==") return Equals(left, right);
        double l = Convert.ToDouble(left ?? 0);
        double r = Convert.ToDouble(right ?? 0);
        return op switch
        {
            "+" => (left is int && right is int) ? (int)(l + r) : l + r,
            "-" => (left is int && right is int) ? (int)(l - r) : l - r,
            "*" => (left is int && right is int) ? (int)(l * r) : l * r,
            "/" => r == 0 ? 0 : l / r,
            ">" => l > r,
            "<" => l < r,
            ">=" => l >= r,
            "<=" => l <= r,
            _ => null
        };
    }

    private object? EvalPrimitive(string name, string selector, object?[] args)
    {
        if (selector == "new" && name is "VerticalStack" or "HorizontalStack" or "ResponsiveStack" or "Card" or "ScrollView" or "ListView" or "TextField" or "Label" or "Button" or "Image" or "Spacer")
            return new StWidgetNode { Kind = name };

        if (name == "Transcript")
        {
            switch (selector)
            {
                case "show:":
                    Debugger.WriteTranscript(FormatForTranscript(args.ElementAtOrDefault(0)));
                    return new GlobalPrimitive("Transcript");
                case "showCr:":
                    Debugger.WriteTranscript(FormatForTranscript(args.ElementAtOrDefault(0)) + "\n");
                    return new GlobalPrimitive("Transcript");
                case "cr":
                    Debugger.WriteTranscript("\n");
                    return new GlobalPrimitive("Transcript");
                case "clear":
                    Debugger.ClearTranscript();
                    return new GlobalPrimitive("Transcript");
            }
        }

        if (name == "PricingEngine" && selector == "calculateTotalFor:taxRate:")
            return Math.Round(Convert.ToDouble(args[0]) * (1.0 + Convert.ToDouble(args[1])), 2);

        if (name == "Screen")
        {
            return selector switch
            {
                "width" => 1024,
                "height" => 768,
                "orientation" => new StSymbol("landscape"),
                "sizeClass" => new StSymbol("expanded"),
                _ => null
            };
        }

        return null;
    }

    private static object? TryDictGet(Dictionary<object, object?> dict, object? key)
    {
        if (key is null) return null;
        if (dict.TryGetValue(key, out var direct)) return direct;
        var keyStr = key is StSymbol s ? s.Name : key.ToString();
        foreach (var kv in dict)
        {
            var kStr = kv.Key is StSymbol ks ? ks.Name : kv.Key.ToString();
            if (kStr == keyStr) return kv.Value;
        }
        return null;
    }

    private static void SetDictKey(Dictionary<object, object?> dict, object key, object? val)
    {
        var keyStr = key is StSymbol s ? s.Name : key.ToString();
        var existing = dict.Keys.FirstOrDefault(k => (k is StSymbol ks ? ks.Name : k.ToString()) == keyStr);
        if (existing is not null) dict[existing] = val;
        else dict[key] = val;
    }

    private static (string Receiver, string Message) SplitReceiverAndMessage(string expr)
    {
        expr = expr.Trim();
        int idx = 0;
        if (expr.StartsWith('(')) idx = FindClosingDelimiter(expr, 0, '(', ')') + 1;
        else if (expr.StartsWith('[')) idx = FindClosingDelimiter(expr, 0, '[', ']') + 1;
        else if (expr.StartsWith("#{")) idx = FindClosingDelimiter(expr, 1, '{', '}') + 1;
        else if (expr.StartsWith("#(")) idx = FindClosingDelimiter(expr, 1, '(', ')') + 1;
        else if (expr.StartsWith('\''))
        {
            idx = expr.IndexOf('\'', 1) + 1;
        }
        else
        {
            while (idx < expr.Length && !char.IsWhiteSpace(expr[idx])) idx++;
        }

        if (idx <= 0 || idx >= expr.Length) return (expr, "");
        return (expr[..idx].Trim(), expr[idx..].Trim());
    }

    private static List<string> SplitTopLevel(string text, char separator)
    {
        var result = new List<string>();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        int start = 0;

        for (int i = 0; i < text.Length; i++)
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
            else if (c == separator && paren == 0 && bracket == 0 && brace == 0)
            {
                // Keep decimal literals (0.08) intact; statement dots are followed by whitespace or EOF.
                if (separator == '.' && i > 0 && i + 1 < text.Length
                    && char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]))
                    continue;

                result.Add(text[start..i]);
                start = i + 1;
            }
        }
        result.Add(text[start..]);
        return result;
    }

    private static List<string> SplitTopLevelWhitespace(string text)
    {
        var result = new List<string>();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        int start = -1;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'') inStr = !inStr;
            if (!inStr)
            {
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
            }

            if (!inStr && paren == 0 && bracket == 0 && brace == 0 && char.IsWhiteSpace(c))
            {
                if (start >= 0) { result.Add(text[start..i]); start = -1; }
            }
            else if (start < 0) start = i;
        }
        if (start >= 0) result.Add(text[start..]);
        return result;
    }

    private static List<(string Keyword, int Start, int EndOfColon)> FindTopLevelKeywords(string text)
    {
        var list = new List<(string, int, int)>();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;

        for (int i = 0; i < text.Length; i++)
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

            if (paren == 0 && bracket == 0 && brace == 0 && char.IsLetter(c) && (i == 0 || char.IsWhiteSpace(text[i - 1])))
            {
                int j = i;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_')) j++;
                if (j < text.Length && text[j] == ':' && (j + 1 >= text.Length || text[j + 1] != '='))
                {
                    list.Add((text[i..(j + 1)], i, j + 1));
                    i = j;
                }
            }
        }
        return list;
    }

    private static int FindTopLevelToken(string text, string token)
    {
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        for (int i = 0; i <= text.Length - token.Length; i++)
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

            if (paren == 0 && bracket == 0 && brace == 0 && text.AsSpan(i).StartsWith(token))
                return i;
        }
        return -1;
    }

    private static int FindTopLevelBinaryOp(string text, string op)
    {
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        for (int i = 0; i <= text.Length - op.Length; i++)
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

            if (i == 0 || paren != 0 || bracket != 0 || brace != 0 || !text.AsSpan(i).StartsWith(op))
                continue;

            if (op == "-" && i + 1 < text.Length && char.IsDigit(text[i + 1]) && char.IsWhiteSpace(text[i - 1]))
                continue;
            if (char.IsWhiteSpace(text[i - 1]) || op == ",")
                return i;
        }
        return -1;
    }

    private static int FindClosingDelimiter(string text, int openIndex, char openChar, char closeChar)
    {
        int depth = 0;
        bool inStr = false;
        for (int i = openIndex; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == openChar) depth++;
            else if (c == closeChar)
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    private record ClassRef(string ClassName);
    private record GlobalPrimitive(string Name);
    internal sealed record SuperRef(object Receiver, string StartClassName, bool IsClassSide);
}
