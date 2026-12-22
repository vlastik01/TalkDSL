using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Parsing;
using St2Native.Core.Workspace;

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
    /// <summary>Defining scope; outer temps are shared with it so <c>x := …</c> inside the block is visible after it.</summary>
    private readonly Dictionary<string, object?>? _outerEnv;

    public StBlock(List<string> parameters, string body, Dictionary<string, object?> capturedEnv, SmalltalkInterpreter interpreter)
    {
        Parameters = parameters;
        Body = body;
        CapturedEnv = new Dictionary<string, object?>(capturedEnv);
        _outerEnv = capturedEnv;
        _interpreter = interpreter;
    }

    public virtual object? Value(params object?[] args)
    {
        var env = new Dictionary<string, object?>(CapturedEnv);
        if (_outerEnv is not null)
        {
            foreach (var key in CapturedEnv.Keys)
            {
                if (_outerEnv.TryGetValue(key, out var current))
                    env[key] = current;
            }
        }
        var entryValues = new Dictionary<string, object?>(env);
        for (int i = 0; i < Parameters.Count && i < args.Length; i++)
            env[Parameters[i]] = args[i];
        try
        {
            return EvalWithFrame(env);
        }
        finally
        {
            WriteBackOuterTemps(env, entryValues);
        }
    }

    private void WriteBackOuterTemps(Dictionary<string, object?> env, Dictionary<string, object?> entryValues)
    {
        if (_outerEnv is null)
            return;
        foreach (var (key, before) in entryValues)
        {
            if (key == "self" || Parameters.Contains(key))
                continue;
            if (!env.TryGetValue(key, out var after) || ReferenceEquals(before, after) || Equals(before, after))
                continue;
            _outerEnv[key] = after;
            CapturedEnv[key] = after;
        }
    }

    private object? EvalWithFrame(Dictionary<string, object?> env)
    {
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
    public StBlock? OnDismiss { get; set; }
    /// <summary>Class that ran the method which evaluated <c>Widget new</c>.</summary>
    public string? OriginClass { get; set; }
    /// <summary>Selector of that method (<c>listScreen:model:dispatch:</c>).</summary>
    public string? OriginSelector { get; set; }
    /// <summary>Depth-first creation index inside <see cref="OriginSelector"/>.</summary>
    public int OriginIndex { get; set; } = -1;
    /// <summary>Property → selector text of the <c>styles</c> rule that set it (not written on the widget).</summary>
    public Dictionary<string, string> StyleSources { get; } = new();
}

public class SmalltalkInterpreter
{
    private readonly string _projectRoot;
    private volatile IReadOnlyList<ClassNode> _classes;
    private volatile IReadOnlyList<MethodNode> _methods;

    public SmalltalkDebugger Debugger { get; } = new();

    public SmalltalkInterpreter(string projectRoot, List<ClassNode> classes, List<MethodNode> methods)
    {
        _projectRoot = projectRoot;
        _classes = classes.ToArray();
        _methods = methods.ToArray();
    }

    public void ReloadDefinitions(List<ClassNode> classes, List<MethodNode> methods)
    {
        _classes = classes.ToArray();
        _methods = methods.ToArray();
    }

    public StInstance Instantiate(string className)
    {
        var classesSnapshot = _classes;
        var inst = new StInstance(className);
        var chain = new List<ClassNode>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            var cls = classesSnapshot.FirstOrDefault(c => c.Name == current);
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
    private readonly AsyncLocal<string?> _activeMvuPhase = new();
    private readonly Stack<WidgetOriginScope> _widgetOrigins = new();

    private sealed class WidgetOriginScope
    {
        public string ClassName = "";
        public string Selector = "";
        public int Next;
    }

    internal sealed class NonLocalReturn(object? value) : Exception
    {
        public object? Value { get; } = value;
    }

    internal void EnterBlock() => _blockDepth.Value++;
    internal void ExitBlock() => _blockDepth.Value = Math.Max(0, _blockDepth.Value - 1);

    internal bool IsInPureMvuPhase(out string phaseName)
    {
        phaseName = _activeMvuPhase.Value ?? string.Empty;
        return !string.IsNullOrEmpty(phaseName);
    }

    public IDisposable EnterMvuPhase(string phaseName)
    {
        var previous = _activeMvuPhase.Value;
        _activeMvuPhase.Value = phaseName;
        return new MvuPhaseScope(this, previous);
    }

    private sealed class MvuPhaseScope(SmalltalkInterpreter owner, string? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._activeMvuPhase.Value = previous;
        }
    }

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
            StOption opt => opt.IsSome ? $"Some({FormatValue(opt.Value, depth + 1)})" : "None",
            StResult res => res.IsOk ? $"Ok({FormatValue(res.Value, depth + 1)})" : $"Error({FormatValue(res.Error, depth + 1)})",
            StMonadBuilder bld => bld.ToString(),
            StTask t => t.ToString(),
            StCmd c => c.ToString(),
            StSub s => s.ToString(),
            StTransition tr => $"Transition({FormatValue(tr.Model, depth + 1)}, {tr.Command})",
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

    /// <summary>
    /// Inspector display. Dictionaries and arrays break onto indented lines;
    /// scalars stay on one line. Compact <see cref="FormatValue"/> is unchanged
    /// for the transcript and eval result.
    /// </summary>
    public static string FormatValuePretty(object? value) => FormatPretty(value, 0);

    private static string FormatPretty(object? value, int depth)
    {
        if (value is null) return "nil";
        if (depth > 8) return "...";

        if (value is Dictionary<object, object?> dict)
        {
            if (dict.Count == 0) return "#{ }";
            if (PreferCompact(dict))
                return FormatValue(dict, depth);

            var pad = new string(' ', depth * 2);
            var inner = new string(' ', (depth + 1) * 2);
            var entries = dict.ToList();
            var lines = new string[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                var comma = i < entries.Count - 1 ? "." : "";
                lines[i] = $"{inner}{FormatPretty(entries[i].Key, depth + 1)} -> {FormatPretty(entries[i].Value, depth + 1)}{comma}";
            }

            return "#{\n" + string.Join("\n", lines) + "\n" + pad + "}";
        }

        if (value is List<object?> list)
        {
            if (list.Count == 0) return "#( )";
            if (PreferCompact(list))
                return FormatValue(list, depth);

            var pad = new string(' ', depth * 2);
            var inner = new string(' ', (depth + 1) * 2);
            var lines = list.Select(item => $"{inner}{FormatPretty(item, depth + 1)}");
            return "#(\n" + string.Join("\n", lines) + "\n" + pad + ")";
        }

        return FormatValue(value, depth);
    }

    private static bool PreferCompact(Dictionary<object, object?> dict)
        => dict.Count <= 1
            && dict.Values.All(v => v is not Dictionary<object, object?> and not List<object?>);

    private static bool PreferCompact(List<object?> list)
        => list.Count <= 4
            && list.All(v => v is not Dictionary<object, object?> and not List<object?>)
            && FormatValue(list).Length <= 60;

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

        // nil / object null checks (MAUI IsNullConverter / IsNotNullConverter / IsString*).
        if (receiver is null)
        {
            if (selector == "isNil") return true;
            if (selector == "notNil") return false;
            if (selector is "isNullOrEmpty" or "isNullOrWhiteSpace") return true;
            if (selector is "notNullOrEmpty" or "notNullOrWhiteSpace") return false;
            // Standard Smalltalk nil guards used throughout Shared MVU apps.
            if (selector == "ifNil:" && args.Length > 0)
                return args[0] is StBlock nb ? nb.Value() : args[0];
            if (selector == "ifNotNil:" && args.Length > 0)
                return null;
            if (selector == "ifNil:ifNotNil:" && args.Length > 1)
                return args[0] is StBlock nb2 ? nb2.Value() : args[0];
            if (selector == "asString") return "";
            return null;
        }

        if (selector == "isNil") return false;
        if (selector == "notNil") return true;
        if (selector == "ifNil:" && args.Length > 0)
            return receiver;
        if (selector == "ifNotNil:" && args.Length > 0)
            return args[0] is StBlock nnb ? nnb.Value(receiver) : args[0];
        if (selector == "ifNil:ifNotNil:" && args.Length > 1)
            return args[1] is StBlock nnb2 ? nnb2.Value(receiver) : args[1];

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

            if (!sref.IsClassSide && selector == "subscriptions:" && sref.StartClassName == "SmalltalkMVUApp")
                return StSub.None;

            if (!sref.IsClassSide && IsMonadBuilderBase(sref.StartClassName))
                return EvalInheritedMonadBuilderMessage(sref.Receiver, sref.StartClassName, selector, args);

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

            if (selector == "subscriptions:" && InheritsFrom(inst.ClassName, "SmalltalkMVUApp"))
                return StSub.None;
            if (selector == "init" && InheritsFrom(inst.ClassName, "SmalltalkMVUApp"))
                return new Dictionary<object, object?>();

            var monadBase = FindInheritedMonadBuilderBase(inst.ClassName);
            if (monadBase is not null)
            {
                var handled = TryEvalInheritedMonadBuilderMessage(inst, monadBase, selector, args, out var monadVal);
                if (handled) return monadVal;
            }
        }

        if (receiver is StOption opt)
        {
            if (selector == "match:" && args.Length > 0 && args[0] is Dictionary<object, object?> optCases)
                return EvalMatch(opt, optCases);
            return EvalOptionMessage(opt, selector, args);
        }

        if (receiver is StResult res)
        {
            if (selector == "match:" && args.Length > 0 && args[0] is Dictionary<object, object?> resCases)
                return EvalMatch(res, resCases);
            return EvalResultMessage(res, selector, args);
        }

        if (receiver is StMonadBuilder monadBuilder)
            return EvalBuiltInMonadBuilderMessage(monadBuilder, selector, args);

        if (receiver is StTask task)
            return EvalTaskMessage(task, selector, args);

        if (receiver is StTransition transition)
        {
            if (selector == "model") return transition.Model;
            if (selector == "cmd") return transition.Command;
            if (selector == "yourself") return transition;
        }

        if (receiver is StCmd cmd)
        {
            if (selector == "yourself") return cmd;
            if (selector == "asString") return cmd.ToString();
        }

        if (receiver is StSub sub)
        {
            if (selector == "yourself") return sub;
            if (selector == "asString") return sub.ToString();
        }

        if (receiver is StStyleSheet styleSheet)
        {
            if (selector == "rule:set:" && args.Length == 2 && args[1] is Dictionary<object, object?> ruleProps)
            {
                var selectorText = args[0] is StSymbol ruleSym ? ruleSym.Name : args[0]?.ToString() ?? "";
                styleSheet.AddRule(selectorText, ruleProps);
                return styleSheet;
            }
            if (selector == "yourself") return styleSheet;
        }

        if (receiver is StWidgetNode widget)
        {
            if (selector == "yourself") return widget;
            if (selector == "add:" && args.Length > 0 && args[0] is StWidgetNode child)
            {
                widget.Children.Add(child);
                return widget;
            }
            if (selector == "flyout:" && args.Length > 0 && args[0] is StWidgetNode flyoutChild)
            {
                SetWidgetChild(widget, 0, flyoutChild);
                return widget;
            }
            if (selector == "detail:" && args.Length > 0 && args[0] is StWidgetNode detailChild)
            {
                SetWidgetChild(widget, 1, detailChild);
                return widget;
            }
            if (selector == "isOpen:" && args.Length > 0)
            {
                widget.Props["isOpen"] = args[0];
                return widget;
            }
            if (selector == "paneWidth:" && args.Length > 0)
            {
                widget.Props["paneWidth"] = args[0];
                return widget;
            }
            if (selector == "onDismiss:" && args.Length > 0)
            {
                widget.Props["onDismiss"] = args[0];
                if (args[0] is StBlock dismissBlock)
                    widget.OnDismiss = dismissBlock;
                return widget;
            }
            if (selector is "bold" or "italic" or "aspectFit" or "searchBar" ||
                BuiltInClassCatalog.IsWidgetFlag(selector) ||
                WidgetPropertyMethods.IsFlag(selector))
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
            // Short-circuit and:/or: — argument is a zero-arg block.
            if (selector == "and:" && args.Length > 0)
            {
                if (!b) return false;
                return args[0] is StBlock ab ? Equals(ab.Value(), true) : Equals(args[0], true);
            }
            if (selector == "or:" && args.Length > 0)
            {
                if (b) return true;
                return args[0] is StBlock ob ? Equals(ob.Value(), true) : Equals(args[0], true);
            }
            if (selector == "not") return !b;
            if (selector == "asString") return b ? "True" : "False";
        }

        if (receiver is Dictionary<object, object?> dict)
        {
            if (selector == "size") return dict.Count;
            if (selector == "isEmpty") return dict.Count == 0;
            if (selector == "notEmpty") return dict.Count > 0;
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

        if (receiver is string str)
        {
            if (selector == "size") return str.Length;
            if (selector == "isEmpty") return str.Length == 0;
            if (selector == "notEmpty") return str.Length > 0;
            // MAUI TextCaseConverter / MultiConverter (Upper / Lower).
            if (selector == "asUppercase") return str.ToUpperInvariant();
            if (selector == "asLowercase") return str.ToLowerInvariant();
            // MAUI MultiMathExpressionConverter — formula string + x0..xn values list.
            if (selector == "multiMathValues:" && args.Length == 1)
            {
                var vals = args[0] as List<object?> ?? new List<object?>();
                var vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < vals.Count; i++)
                    vars["x" + i] = Convert.ToDouble(vals[i] ?? 0);
                if (vals.Count > 0)
                    vars["x"] = Convert.ToDouble(vals[0] ?? 0);
                return EvalMathExpressionWithVars(str, vars);
            }
            // MAUI IsStringNullOrEmpty / IsStringNullOrWhiteSpace (+ Not* variants).
            if (selector == "isNullOrEmpty") return string.IsNullOrEmpty(str);
            if (selector == "notNullOrEmpty") return !string.IsNullOrEmpty(str);
            if (selector == "isNullOrWhiteSpace") return string.IsNullOrWhiteSpace(str);
            if (selector == "notNullOrWhiteSpace") return !string.IsNullOrWhiteSpace(str);
            if (selector == "asInteger")
                return int.TryParse(str, out var n) ? n : 0;
            if (selector == "asNumber")
            {
                if (double.TryParse(
                        str.Trim(),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var dn))
                    return dn;
                return 0.0;
            }
            if (selector == "asFixed1")
                return MauiColorSelectorSupport.ToDouble(str).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            if (selector == "asFixed2")
                return MauiColorSelectorSupport.ToDouble(str).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            if (selector == "asHex2")
                return MauiColorSelectorSupport.AsHex2(str);
            if (selector == "hslHue")
                return MauiColorSelectorSupport.HslHue(str);
            if (selector == "hslSaturation")
                return MauiColorSelectorSupport.HslSaturation(str);
            if (selector == "hslLuminosity")
                return MauiColorSelectorSupport.HslLuminosity(str);
            if (selector == "rgbRed")
                return MauiColorSelectorSupport.RgbRed(str);
            if (selector == "rgbGreen")
                return MauiColorSelectorSupport.RgbGreen(str);
            if (selector == "rgbBlue")
                return MauiColorSelectorSupport.RgbBlue(str);
            if (selector == "nearestColorName")
                return MauiColorSelectorSupport.NearestColorName(str);
            if (selector == "hexFromHsl:saturation:luminosity:" && args.Length == 3)
                return MauiColorSelectorSupport.HexFromHsl(args[0], args[1], args[2]);
            if (selector == "hexFromRgb:green:blue:" && args.Length == 3)
                return MauiColorSelectorSupport.HexFromRgb(args[0], args[1], args[2]);
            // MAUI DoubleToIntConverter — (int)Math.Round(value * ratio).
            if (selector == "doubleToIntRatio:" && args.Length == 1)
            {
                var value = double.TryParse(
                    str.Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var dn)
                    ? dn
                    : 0.0;
                return EvalDoubleToInt(value, args[0]);
            }
            // MAUI DatePicker / DateTimeOffsetConverter — today's yyyy-MM-dd (any receiver).
            if (selector == "todayDateString")
                return DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            // MAUI shell title: DateTime.Now.ToString("dddd, MMM d") in en-US ("Friday, Dec 11").
            if (selector == "headingDateString")
                return DateTime.Now.ToString("dddd, MMM d", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            // MAUI DateTime.Now.ToString("u") — universal sortable with Z (PassingData constructor).
            if (selector == "nowUniversalSortableString")
                return DateTime.Now.ToString("u", System.Globalization.CultureInfo.InvariantCulture);
            // DateTimeOffset.ToString() stand-in: "M/d/yyyy h:mm:ss tt +00:00" (en-US, UTC midnight).
            if (selector == "asDateTimeOffsetDisplay")
                return FormatDateTimeOffsetDisplay(str);
            // MAUI NumericValidationBehavior — nil when not a number (NaN path).
            if (selector == "tryParseFloat")
            {
                if (double.TryParse(
                        str.Trim(),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var d))
                    return d;
                return null;
            }
            if (selector == "decimalPlaceCount")
            {
                var t = str.Trim();
                var idx = t.IndexOf('.');
                if (idx < 0) idx = t.IndexOf(',');
                return idx < 0 ? 0 : t.Length - idx - 1;
            }
            // MAUI CharactersValidationBehavior: count chars matching CharacterType flags.
            if (selector == "countCharacterType:" && args.Length > 0)
            {
                var typeName = args[0] is StSymbol ts ? ts.Name : args[0]?.ToString() ?? "Any";
                return CountMatchingCharacterType(str, typeName);
            }
            // MAUI EmailValidationBehavior: ^[^@\s]+@[^@\s]+\.[^@\s]+$ (IgnoreCase) after Trim.
            if (selector == "isValidEmail")
                return IsValidEmailAddress(str);
            // MAUI UriValidationBehavior: Uri.IsWellFormedUriString(value, UriKind).
            if (selector == "isValidUriKind:" && args.Length > 0)
            {
                var kindName = args[0] is StSymbol uk ? uk.Name : args[0]?.ToString() ?? "Absolute";
                return IsWellFormedUriString(str, kindName);
            }
            // MAUI TextValidationBehavior — digits-only sample / RegexPattern parity.
            if (selector == "isAllDigits")
                return str.Length > 0 && str.All(char.IsDigit);
            if (selector == "matchesRegex:" && args.Length > 0)
            {
                var pattern = args[0]?.ToString() ?? "";
                try
                {
                    return Regex.IsMatch(str, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
                }
                catch (ArgumentException)
                {
                    return false;
                }
                catch (RegexMatchTimeoutException)
                {
                    return false;
                }
            }
            // MAUI IsNullOrWhiteSpace / migrator emit `trim`; catalog samples also use `trimmed`.
            if (selector is "trim" or "trimmed")
                return str.Trim();
            if (selector == "jsonEscape")
                return JsonEscape(str);
            if (selector == "localShortTime")
                return DateTime.Now.ToString("t");
            if (selector == "jsonField:" && args.Length > 0)
                return JsonStringField(str, args[0]?.ToString() ?? "");
            if (selector == "parseJson")
                return ParseJsonText(str);
            if (selector == "indexOfSubstring:" && args.Length > 0)
            {
                var at = str.IndexOf(args[0]?.ToString() ?? "", StringComparison.Ordinal);
                return at < 0 ? 0 : at + 1;
            }
            if (selector == "includesSubstring:" && args.Length > 0)
            {
                var needle = args[0]?.ToString() ?? "";
                return str.Contains(needle, StringComparison.CurrentCulture);
            }
            // Smalltalk 1-based inclusive copy (RPN entry / backspace).
            if (selector == "beginsWith:" && args.Length > 0)
                return str.StartsWith(args[0]?.ToString() ?? "", StringComparison.Ordinal);
            if (selector == "copyFrom:to:" && args.Length > 1)
            {
                var start = Convert.ToInt32(args[0] ?? 1) - 1;
                var end = Convert.ToInt32(args[1] ?? 0);
                if (start < 0) start = 0;
                if (end > str.Length) end = str.Length;
                if (end <= start || start >= str.Length) return "";
                return str[start..end];
            }
            // StatusBar / Color preview — build '#AARRGGBB' from 0..1 channel floats.
            if (selector == "rgbaHexR:g:b:a:" && args.Length == 4)
                return FormatRgbaHex(args[0], args[1], args[2], args[3]);
            // MAUI ColorsConverter — typeof(Colors) field names (Picker ItemsSource).
            if (selector == "mauiColorNames")
                return MauiColorConverterSupport.ColorNamesAsList();
            // ControlGallery AnimalData.All — CarouselView / CollectionView / IndicatorView.
            if (selector == "mauiAnimals")
                return MauiAnimalDataSupport.AnimalsAsList();
            // ControlGallery NamedColor list — FlyoutPageDemo color picker.
            if (selector == "mauiNamedColors")
                return MauiNamedColorSupport.ColorsAsList();
            if (selector == "mauiNamedColorCatalog")
                return MauiNamedColorSupport.CatalogAsList();
            if (selector == "currentUiCultureNativeName")
                return System.Globalization.CultureInfo.CurrentUICulture.NativeName;
            if (selector == "currentUiLanguage")
                return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (selector == "currentPlatform")
                return OperatingSystem.IsMacOS() ? "macos" : OperatingSystem.IsWindows() ? "windows" : "linux";
            if (selector == "currentIdiom")
                return ScreenMetrics.IsPhone ? "phone" : "desktop";
            if (selector == "nowDateTimeDisplay")
                return DateTime.Now.ToString(System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            if (selector == "nowDateTimeTicks")
                return DateTime.Now.Ticks;
            if (selector == "nowUnixSeconds")
                return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (selector == "nowMonthName")
                return DateTime.Now.ToString("MMMM", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            if (selector == "nowLongDate")
                return DateTime.Now.ToString("D", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            if (selector == "asTimeSpanC")
                return FormatTimeSpanC(str);
            // MAUI CheckInTimeConverter — DateTime.Parse then HH:mm tt.
            if (selector == "asCheckInTime")
                return FormatCheckInTime(str);
            // MAUI ServiceNameToIconConverter — service name → ic_*.png.
            if (selector == "asServiceIcon")
                return ToServiceIcon(str);
            if (selector == "asFixed4")
                return MauiColorSelectorSupport.ToDouble(str).ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
            if (selector == "asScientific7")
                return MauiColorSelectorSupport.ToDouble(str).ToString("E7", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            if (selector == "asGrouped0")
                return MauiColorSelectorSupport.ToDouble(str).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            // ControlGallery TabbedPageDemo ItemsSource (Red/Green/Blue/Yellow).
            if (selector == "mauiTabbedNamedColors")
                return MauiNamedColorSupport.TabbedColorsAsList();
            // MAUI EnumToBoolConverter sample — MyDevicePlatform names.
            if (selector == "mauiDevicePlatformNames")
                return new List<object?> { "Android", "iOS", "MacCatalyst", "WinUI" };
            // Default SelectedPlatform ≈ DeviceInfo.Platform (desktop Live → MacCatalyst / WinUI).
            if (selector == "mauiDefaultDevicePlatform")
                return OperatingSystem.IsWindows() ? "WinUI"
                    : OperatingSystem.IsMacOS() ? "MacCatalyst"
                    : OperatingSystem.IsIOS() ? "iOS"
                    : "Android";
            // MAUI EnumToBoolConverter — true when receiver is in TrueValues list.
            if (selector == "enumToBoolTrueValues:" && args.Length == 1)
                return EvalEnumToBoolTrueValues(str, args[0]);
            // MAUI EnumToIntConverter sample — IssueState names (Enum.GetNames).
            if (selector == "mauiIssueStateNames")
                return new List<object?>
                {
                    "None", "New", "Open", "Waiting", "Developing", "WantFix", "Rejected", "Resolved"
                };
            // MAUI EnumToIntConverter — 0-based index of receiver in names list (= underlying int for contiguous enums).
            if (selector == "enumToIntIn:" && args.Length == 1)
                return EvalEnumToIntIn(str, args[0]);
            // MAUI ImageResourceConverter — embedded id → leaf file name (…Embedded.XCT.png → XCT.png).
            if (selector == "asImageResourceFileName")
                return ToImageResourceFileName(str);
            // MAUI IndexToArrayItemConverter ConvertBack — item → 0-based index in array.
            if (selector == "arrayItemIndexIn:" && args.Length == 1)
                return EvalArrayItemIndexIn(str, args[0]);
            // MAUI IsEqualConverter — string equality vs ConverterParameter.
            if (selector == "isEqualTo:" && args.Length == 1)
                return string.Equals(str, args[0]?.ToString() ?? "", StringComparison.Ordinal);
            // MAUI StringToListConverter — split by separator list (RemoveEmptyEntries).
            if (selector == "stringToListSeparators:" && args.Length == 1)
            {
                var seps = (args[0] as List<object?> ?? new List<object?>())
                    .Select(x => x?.ToString() ?? "")
                    .Where(s => s.Length > 0)
                    .ToArray();
                if (seps.Length == 0)
                    seps = [" "];
                return str.Split(seps, StringSplitOptions.RemoveEmptyEntries)
                    .Cast<object?>()
                    .ToList();
            }
            // MAUI GravatarImageSource — email → https://www.gravatar.com/avatar/{md5}?d=…
            if (selector == "gravatarUrlDefault:" && args.Length == 1)
                return BuildGravatarUrl(str, args[0]?.ToString() ?? "mp");
            // MAUI ColorTo* converters → metrics dictionary (hex/rgb/cmyk/hsl/…).
            if (selector == "colorConverterMetrics")
                return MauiColorConverterSupport.MetricsFor(str);
            // ControlGallery SearchBarDemoPage — curated .NET MAUI property name search.
            if (selector == "searchMauiProperties")
                return MauiSearchBarSupport.SearchProperties(str);
            // BugSweeper timer label "m:ss" → next second (capped display).
            if (selector == "bugTimerNextSecond")
            {
                var parts = str.Split(':');
                var total = 0;
                if (parts.Length == 2 &&
                    int.TryParse(parts[0], out var m) &&
                    int.TryParse(parts[1], out var s))
                    total = m * 60 + s;
                total = Math.Min(total + 1, 99 * 60 + 59);
                return $"{total / 60}:{total % 60:D2}";
            }
            // MAUI MaskedBehavior: insert literal mask chars; unmasked slots default to 'X'.
            if (selector == "applyInputMask:" && args.Length > 0)
            {
                var mask = args[0]?.ToString() ?? "";
                return ApplyInputMask(str, mask, 'X');
            }
            if (selector == "applyInputMask:unmaskedCharacter:" && args.Length > 1)
            {
                var mask = args[0]?.ToString() ?? "";
                var chRaw = args[1] is StSymbol us ? us.Name : args[1]?.ToString() ?? "X";
                var unmasked = string.IsNullOrEmpty(chRaw) ? 'X' : chRaw[0];
                return ApplyInputMask(str, mask, unmasked);
            }
        }

        if (receiver is int or long or double or float or decimal)
        {
            if (selector == "asInteger") return Convert.ToInt32(receiver);
            if (selector == "asNumber") return Convert.ToDouble(receiver);
            if (selector == "asString") return Convert.ToString(receiver, System.Globalization.CultureInfo.InvariantCulture);
            // MAUI RpnCalculator Math.* on the X register (radians, same as System.Math).
            if (selector == "sin") return Math.Sin(Convert.ToDouble(receiver));
            if (selector == "cos") return Math.Cos(Convert.ToDouble(receiver));
            if (selector == "tan") return Math.Tan(Convert.ToDouble(receiver));
            if (selector == "asin") return Math.Asin(Convert.ToDouble(receiver));
            if (selector == "acos") return Math.Acos(Convert.ToDouble(receiver));
            if (selector == "atan") return Math.Atan(Convert.ToDouble(receiver));
            if (selector == "ln") return Math.Log(Convert.ToDouble(receiver));
            if (selector == "log10") return Math.Log10(Convert.ToDouble(receiver));
            if (selector == "exp") return Math.Exp(Convert.ToDouble(receiver));
            if (selector == "sqrt") return Math.Sqrt(Convert.ToDouble(receiver));
            if (selector == "negated") return -Convert.ToDouble(receiver);
            if (selector == "abs") return Math.Abs(Convert.ToDouble(receiver));
            if (selector == "floor") return Math.Floor(Convert.ToDouble(receiver));
            if (selector == "ceiling") return Math.Ceiling(Convert.ToDouble(receiver));
            if (selector == "rounded") return Math.Round(Convert.ToDouble(receiver));
            if (selector == "truncated") return receiver is int or long ? receiver : (int)Math.Truncate(Convert.ToDouble(receiver));
            if (selector == "to:" && args.Length > 0)
            {
                int from = Convert.ToInt32(receiver);
                int to = Convert.ToInt32(args[0] ?? 0);
                var range = new List<object?>();
                if (to >= from)
                    for (int i = from; i <= to; i++) range.Add(i);
                else
                    for (int i = from; i >= to; i--) range.Add(i);
                return range;
            }
            if (selector == "raisedTo:" && args.Length > 0)
                return Math.Pow(Convert.ToDouble(receiver), Convert.ToDouble(args[0] ?? 0));
            // MAUI StringFormat='{0:C}' / currency labels (TipCalc TipAmount / Total).
            if (selector == "asCurrency")
                return Convert.ToDouble(receiver).ToString("C", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            // MAUI StringFormat='{0:F1}' / ControlGallery Slider value label.
            if (selector == "asFixed1")
                return MauiColorSelectorSupport.ToDouble(receiver).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            // MAUI StringFormat='{0:F2}' / ControlGallery FlyoutPage RGB/HSL labels.
            if (selector == "asFixed2")
                return MauiColorSelectorSupport.ToDouble(receiver).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            if (selector == "asFixed4")
                return MauiColorSelectorSupport.ToDouble(receiver).ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
            if (selector == "asScientific7")
                return MauiColorSelectorSupport.ToDouble(receiver).ToString("E7", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            if (selector == "asGrouped0")
                return MauiColorSelectorSupport.ToDouble(receiver).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            if (selector == "asTimeSpanC")
                return FormatTimeSpanC(Convert.ToString(receiver, System.Globalization.CultureInfo.InvariantCulture) ?? "");
            if (selector == "asCheckInTime")
                return FormatCheckInTime(Convert.ToString(receiver, System.Globalization.CultureInfo.InvariantCulture) ?? "");
            if (selector == "asServiceIcon")
                return ToServiceIcon(Convert.ToString(receiver, System.Globalization.CultureInfo.InvariantCulture) ?? "");
            if (selector == "asHex2")
                return MauiColorSelectorSupport.AsHex2(receiver);
            // MAUI StringFormat='{0:P0}' / ControlGallery ProgressBar label ("50%").
            if (selector == "asPercent0")
            {
                var pct = (int)Math.Round(Convert.ToDouble(receiver) * 100.0, MidpointRounding.AwayFromZero);
                return pct.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
            }
            // MAUI DoubleToIntConverter — (int)Math.Round(value * ratio).
            if (selector == "doubleToIntRatio:" && args.Length == 1)
                return EvalDoubleToInt(Convert.ToDouble(receiver), args[0]);
            // MAUI IndexToArrayItemConverter ConvertFrom — index → array item.
            if (selector == "indexToArrayItem:" && args.Length == 1)
                return EvalIndexToArrayItem(Convert.ToInt32(receiver), args[0]);
            // MAUI IntToBoolConverter — 0 → false, any other int → true.
            if (selector == "asIntToBool")
                return Convert.ToInt32(receiver) != 0;
            // MAUI CompareConverter — value compareConverter: op comparingValue: threshold [trueObject: t falseObject: f]
            if (selector == "compareConverter:comparingValue:" && args.Length == 2)
                return EvalCompareConverter(Convert.ToDouble(receiver), args[0], Convert.ToDouble(args[1] ?? 0), null, null);
            if (selector == "compareConverter:comparingValue:trueObject:falseObject:" && args.Length == 4)
                return EvalCompareConverter(
                    Convert.ToDouble(receiver),
                    args[0],
                    Convert.ToDouble(args[1] ?? 0),
                    args[2],
                    args[3]);
            // MAUI NumericValidationBehavior.Interval — IEEERemainder with relative tolerance.
            if (selector == "isMultipleOf:" && args.Length > 0)
                return IsNumericMultipleOf(Convert.ToDouble(receiver), Convert.ToDouble(args[0] ?? 0));
            // MAUI MathExpressionConverter — evaluate expression with x = receiver.
            if (selector == "mathExpression:" && args.Length == 1)
                return EvalMathExpression(Convert.ToDouble(receiver), args[0]?.ToString() ?? "");
        }

        if (receiver is List<object?> list)
        {
            if (selector == "size") return list.Count;
            if (selector == "isEmpty") return list.Count == 0;
            if (selector == "notEmpty") return list.Count > 0;
            // MAUI ListToStringConverter — join non-blank items with Separator.
            if (selector == "listToStringSeparator:" && args.Length == 1)
            {
                var sep = args[0]?.ToString() ?? "";
                var parts = list
                    .Select(x => x?.ToString() ?? "")
                    .Where(s => !string.IsNullOrWhiteSpace(s));
                return string.Join(sep, parts);
            }
            // MAUI VariableMultiValueConverter — All / Any / GreaterThan over bool list.
            if (selector == "variableMultiAll")
                return list.Count > 0 && list.All(IsTruthy);
            if (selector == "variableMultiAny")
                return list.Any(IsTruthy);
            if (selector == "variableMultiGreaterThan:" && args.Length == 1)
            {
                var threshold = Convert.ToInt32(args[0] ?? 0);
                return list.Count(IsTruthy) > threshold;
            }
            if (selector == "at:" && args.Length > 0)
            {
                var idx = Convert.ToInt32(args[0]) - 1;
                return (idx >= 0 && idx < list.Count) ? list[idx] : null;
            }
            // 1-based index of value, or 0 when missing (MAUI Picker SelectedIndex helpers).
            if (selector == "indexOf:" && args.Length > 0)
            {
                var needle = args[0];
                for (var i = 0; i < list.Count; i++)
                {
                    if (Equals(list[i], needle) ||
                        string.Equals(list[i]?.ToString(), needle?.ToString(), StringComparison.Ordinal))
                        return i + 1;
                }
                return 0;
            }
            // Uniform pick for MAUI samples that re-randomize Picker values after an action.
            if (selector == "atRandom")
                return list.Count == 0 ? null : list[Random.Shared.Next(list.Count)];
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
            if (selector == "at:putImmutable:" && args.Length > 1)
            {
                var copy = new List<object?>(list);
                int idx = Convert.ToInt32(args[0]) - 1;
                if (idx >= 0 && idx < copy.Count) copy[idx] = args[1];
                return copy;
            }
            // MAUI GridItemsLayout Span — chunk a flat list into row groups (1-based Smalltalk lists).
            if (selector == "inGroupsOf:" && args.Length == 1)
            {
                var n = Math.Max(1, Convert.ToInt32(args[0] ?? 1));
                var groups = new List<object?>();
                for (var i = 0; i < list.Count; i += n)
                {
                    var group = new List<object?>();
                    for (var j = i; j < list.Count && j < i + n; j++)
                        group.Add(list[j]);
                    groups.Add(group);
                }
                return groups;
            }
            if (selector == "inject:into:" && args.Length > 1 && args[1] is StBlock injectBlock)
            {
                var acc = args[0];
                foreach (var item in list)
                    acc = injectBlock.Value(acc, item);
                return acc;
            }
            if (selector == "collect:" && args[0] is StBlock cb)
                return list.Select(item => cb.Value(item)).ToList();
            if (selector == "select:" && args[0] is StBlock sb)
                return list.Where(item => Equals(sb.Value(item), true)).ToList();
            if (selector == "flatMap:" && args[0] is StBlock fb)
            {
                var flat = new List<object?>();
                foreach (var item in list)
                {
                    var mapped = fb.Value(item);
                    if (mapped is IEnumerable<object?> seq && mapped is not string)
                        flat.AddRange(seq);
                    else if (mapped is not null)
                        flat.Add(mapped);
                }
                return flat;
            }
            if (selector == "concat:" && args.Length > 0)
            {
                var combined = new List<object?>(list);
                if (args[0] is IEnumerable<object?> other && args[0] is not string)
                    combined.AddRange(other);
                else if (args[0] is not null)
                    combined.Add(args[0]);
                return combined;
            }
        }

        if (selector == "withCmd:" && args.Length > 0)
            return new StTransition(receiver, args[0] as StCmd ?? StCmd.None);

        if (selector == "match:" && args.Length > 0 && args[0] is Dictionary<object, object?> cases)
            return EvalMatch(receiver, cases);

        if (receiver is GlobalPrimitive prim)
            return EvalPrimitive(prim.Name, selector, args);

        if (selector == "asString") return receiver is StSymbol sym ? sym.Name : receiver.ToString();
        if (selector == "yourself") return receiver;

        // A send to a workspace class that no class in its chain defines is a bug in the .st code
        // (usually a typo); returning nil would make it silently do nothing.
        if (receiver is StInstance unknownInst && IsWorkspaceClass(unknownInst.ClassName))
            throw new MessageNotUnderstoodException(unknownInst.ClassName, selector, isClassSide: false);
        if (receiver is ClassRef unknownCls && IsWorkspaceClass(unknownCls.ClassName))
            throw new MessageNotUnderstoodException(unknownCls.ClassName, selector, isClassSide: true);

        return null;
    }

    private bool IsWorkspaceClass(string className) => _classes.Any(c => c.Name == className);

    private object? EvalTaskMessage(StTask task, string selector, object?[] args)
    {
        return selector switch
        {
            "then:" when args.ElementAtOrDefault(0) is StBlock blk => task.Then(blk, this),
            "catch:" when args.ElementAtOrDefault(0) is StBlock blk => task.Catch(blk, this),
            "finally:" when args.ElementAtOrDefault(0) is StBlock blk => task.Finally(blk, this),
            "cancel" => CancelAndReturn(task),
            "await" => task.Await(this),
            "toCmdOnSuccess:onError:" => task.ToCmd(
                key: null,
                onSuccess: args.ElementAtOrDefault(0) as StBlock,
                onError: args.ElementAtOrDefault(1) as StBlock),
            "toCmdKey:onSuccess:onError:" => task.ToCmd(
                key: ToKeyString(args.ElementAtOrDefault(0)),
                onSuccess: args.ElementAtOrDefault(1) as StBlock,
                onError: args.ElementAtOrDefault(2) as StBlock),
            "yourself" => task,
            "asString" => task.ToString(),
            _ => null
        };
    }

    private static StTask CancelAndReturn(StTask task)
    {
        task.Cancel();
        return task;
    }

    private static string? ToKeyString(object? value) => value switch
    {
        null => null,
        StSymbol sym => sym.Name,
        string s => s,
        _ => value.ToString()
    };

    private object? EvalMatch(object receiver, Dictionary<object, object?> cases)
    {
        if (receiver is StOption opt)
        {
            var tag = new StSymbol(opt.IsSome ? "some" : "none");
            var tagged = TryDictGet(cases, tag);
            if (tagged is StBlock tb) return opt.IsSome ? tb.Value(opt.Value) : tb.Value();
            if (tagged is not null) return tagged;
        }
        else if (receiver is StResult res)
        {
            var tag = new StSymbol(res.IsOk ? "ok" : "error");
            var tagged = TryDictGet(cases, tag);
            if (tagged is StBlock tb) return res.IsOk ? tb.Value(res.Value) : tb.Value(res.Error);
            if (tagged is not null) return tagged;
        }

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

    private bool InheritsFrom(string className, string ancestorName)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            if (string.Equals(current, ancestorName, StringComparison.Ordinal))
                return true;
            current = _classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return false;
    }

    private MethodNode? FindMethod(string className, string selector, bool isClassSide)
    {
        var classesSnapshot = _classes;
        var methodsSnapshot = _methods;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            var matches = methodsSnapshot.Where(x =>
                x.ClassName == current &&
                x.IsClassSide == isClassSide &&
                x.Selector == selector).ToList();
            // Live is the desktop host. Platform files (.ios.st / .android.st / .win.st)
            // are for emitters; the shared method is the Live implementation.
            var m = matches.FirstOrDefault(x => x.Platform == TargetPlatform.Shared)
                    ?? matches.FirstOrDefault();
            if (m is not null) return m;
            current = classesSnapshot.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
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

        IDisposable? mvuPhaseScope = !method.IsClassSide && method.Selector is "update:model:" or "view:dispatch:" or "subscriptions:"
            ? EnterMvuPhase($"{method.ClassName}>>{method.Selector}")
            : null;

        _widgetOrigins.Push(new WidgetOriginScope
        {
            ClassName = method.ClassName,
            Selector = method.Selector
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
            if (_widgetOrigins.Count > 0)
                _widgetOrigins.Pop();
            mvuPhaseScope?.Dispose();
            Debugger.PopFrame(result);
        }

        return result;
    }

    internal object? EvalBlockBody(string body, Dictionary<string, object?> env)
    {
        var desugared = ComputationExpressionDesugarer.Desugar(body);
        // Strip Smalltalk "comments" without touching "…" characters inside 'string' literals.
        var clean = StripSmalltalkComments(desugared).Trim();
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
        var statementRanges = Debugger.MapExecutingStatementRanges(statements);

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

            var range = i < statementRanges.Count ? statementRanges[i] : default;
            bool cascade = SplitTopLevel(stmt, ';').Count > 1;
            Debugger.OnBeforeStatement(
                stmt,
                i,
                statements.Count,
                env,
                range.Start,
                range.End,
                entryOnly: cascade);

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

        // Array literal ONLY when `#(`'s matching `)` is the end of the expression.
        // Otherwise `#( ) addImmutable: (model at: #x)` is wrongly treated as one array
        // because it starts with `#(` and happens to end with the arg's `)`.
        if (expr.StartsWith("#("))
        {
            var arrayClose = FindClosingDelimiter(expr, 1, '(', ')');
            if (arrayClose == expr.Length - 1)
            {
                var inner = expr[2..^1].Trim();
                return SplitTopLevelWhitespace(inner).Select(tok => EvalExpression(tok, env)).ToList();
            }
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

        if (expr.StartsWith('\'') && TryParseSmalltalkString(expr, out var strLit, out var strLen) &&
            strLen == expr.Length)
            return strLit;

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
            if (expr is "option" or "maybe") return StMonadBuilder.Option;
            if (expr == "result") return StMonadBuilder.Result;
            if (expr is "list" or "seq") return StMonadBuilder.List;
            return new GlobalPrimitive(expr);
        }

        var cascadeParts = SplitTopLevel(expr, ';');
        if (cascadeParts.Count > 1)
        {
            Debugger.OnBeforeStatement(cascadeParts[0].Trim(), 0, cascadeParts.Count, env, allowMethodBreakpoint: false);
            var (receiverExpr, firstMsg) = SplitReceiverAndMessage(cascadeParts[0]);
            var receiver = EvalExpression(receiverExpr, env);
            firstMsg = firstMsg.Trim();

            // `HorizontalStack new spacing: 12; yourself` and
            // `TextField new searchBar; text: …; yourself` — every unary but the
            // last builds the cascade receiver. The last unary, or the keyword
            // message, is the first cascaded send.
            var firstKeywords = FindTopLevelKeywords(firstMsg);
            if (firstKeywords.Count == 0)
            {
                var unaries = SplitTopLevelWhitespace(firstMsg);
                if (unaries.Count > 1)
                {
                    for (var u = 0; u < unaries.Count - 1; u++)
                        receiver = SendMessage(receiver, unaries[u].Trim());
                    firstMsg = unaries[^1].Trim();
                }
            }
            else if (firstKeywords[0].Start > 0)
            {
                var leadingUnary = firstMsg[..firstKeywords[0].Start].Trim();
                foreach (var tok in SplitTopLevelWhitespace(leadingUnary))
                    receiver = SendMessage(receiver, tok.Trim());
                firstMsg = firstMsg[firstKeywords[0].Start..].Trim();
            }

            var lastResult = EvalSingleMessageChain(receiver, firstMsg, env);
            for (int i = 1; i < cascadeParts.Count; i++)
            {
                var part = cascadeParts[i].Trim();
                Debugger.OnBeforeStatement(part, i, cascadeParts.Count, env, allowMethodBreakpoint: false);
                lastResult = EvalSingleMessageChain(receiver, part, env);
            }
            return lastResult;
        }

        var topKeywords = FindTopLevelKeywords(expr);
        if (topKeywords.Count > 0 && topKeywords[0].Start > 0)
        {
            var recVal = EvalExpression(expr[..topKeywords[0].Start].Trim(), env);
            return EvalSingleMessageChain(recVal, expr[topKeywords[0].Start..].Trim(), env);
        }

        // Longer ops before shorter ("//" before "/", Smalltalk "\\" modulo = two backslashes).
        // "=" after "==" / "~=" / "!=" so those are matched first (same as emitters).
        foreach (var op in new[] { "==", "~=", "!=", ">=", "<=", "//", "\\\\", "=", ">", "<", "+", "-", "*", "/", "," })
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

    private static void SetWidgetChild(StWidgetNode widget, int index, StWidgetNode child)
    {
        while (widget.Children.Count <= index)
            widget.Children.Add(new StWidgetNode());
        widget.Children[index] = child;
    }

    private static object? ApplyBinaryOp(string op, object? left, object? right)
    {
        left = UnwrapSuper(left);
        right = UnwrapSuper(right);
        if (op == ",") return $"{left}{right}";
        if (op is "==" or "=") return SameValue(left, right);
        if (op is "~=" or "!=") return !SameValue(left, right);
        double l = Convert.ToDouble(left ?? 0);
        double r = Convert.ToDouble(right ?? 0);
        return op switch
        {
            "+" => (left is int && right is int) ? (int)(l + r) : l + r,
            "-" => (left is int && right is int) ? (int)(l - r) : l - r,
            "*" => (left is int && right is int) ? (int)(l * r) : l * r,
            "/" => r == 0 ? 0 : l / r,
            // Smalltalk integer division / modulo (ControlGallery AbsoluteLayout bounce).
            "//" => r == 0 ? 0 : (left is int && right is int)
                ? Math.DivRem(Convert.ToInt32(left), Convert.ToInt32(right), out _)
                : Math.Floor(l / r),
            "\\\\" => r == 0 ? 0 : (left is int && right is int)
                ? Convert.ToInt32(left) % Convert.ToInt32(right)
                : l % r,
            ">" => l > r,
            "<" => l < r,
            ">=" => l >= r,
            "<=" => l <= r,
            _ => null
        };
    }

    private static bool SameValue(object? left, object? right)
    {
        if (left is int or long or double or float or decimal &&
            right is int or long or double or float or decimal)
            return Convert.ToDouble(left) == Convert.ToDouble(right);
        if (left is Dictionary<object, object?> leftDict && right is Dictionary<object, object?> rightDict)
        {
            if (leftDict.Count != rightDict.Count) return false;
            foreach (var pair in leftDict)
            {
                if (!rightDict.TryGetValue(pair.Key, out var other) &&
                    !rightDict.Keys.Any(k => string.Equals(k?.ToString(), pair.Key?.ToString(), StringComparison.Ordinal)))
                    return false;
                var matchKey = rightDict.ContainsKey(pair.Key)
                    ? pair.Key
                    : rightDict.Keys.First(k => string.Equals(k?.ToString(), pair.Key?.ToString(), StringComparison.Ordinal));
                if (!SameValue(pair.Value, rightDict[matchKey]))
                    return false;
            }
            return true;
        }
        return Equals(left, right);
    }

    /// <summary>
    /// Apply the rules <paramref name="app"/> returns from <c>styles</c> (when it defines one) to a tree
    /// that <c>view:dispatch:</c> just built.
    /// </summary>
    public void ApplyStyles(object? app, StWidgetNode root)
    {
        if (app is not StInstance inst || FindMethod(inst.ClassName, "styles", isClassSide: false) is null)
            return;
        if (SendMessage(app, "styles") is StStyleSheet sheet)
            sheet.Apply(root);
    }

    private object? EvalPrimitive(string name, string selector, object?[] args)
    {
        if (name == "StyleSheet" && selector == "new")
            return new StStyleSheet();
        if (selector == "new" && SmalltalkParser.IsUiWidgetClass(name))
        {
            var widget = new StWidgetNode { Kind = name };
            if (_widgetOrigins.Count > 0)
            {
                var scope = _widgetOrigins.Peek();
                widget.OriginClass = scope.ClassName;
                widget.OriginSelector = scope.Selector;
                widget.OriginIndex = scope.Next++;
            }
            return widget;
        }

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

        // MAUI CustomAnimationPage GetRandomColour → Color.FromRgb(rand.Next(256), …).
        if (name == "Random" && selector is "rgbHex" or "randomRgbHex")
            return $"#{Random.Shared.Next(256):X2}{Random.Shared.Next(256):X2}{Random.Shared.Next(256):X2}";

        if (name == "PricingEngine" && selector == "calculateTotalFor:taxRate:")
            return Math.Round(Convert.ToDouble(args[0]) * (1.0 + Convert.ToDouble(args[1])), 2);

        if (name == "Option")
        {
            return selector switch
            {
                "some:" => StOption.Some(args.ElementAtOrDefault(0)),
                "none" => StOption.None,
                "ofNullable:" => StOption.OfNullable(args.ElementAtOrDefault(0)),
                _ => null
            };
        }

        if (name == "Result")
        {
            return selector switch
            {
                "ok:" => StResult.Ok(args.ElementAtOrDefault(0)),
                "error:" => StResult.Fail(args.ElementAtOrDefault(0)),
                _ => null
            };
        }

        if (name == "Task")
        {
            return selector switch
            {
                "run:" when args.ElementAtOrDefault(0) is StBlock blk => StTask.Run(blk, this),
                "delay:" => StTask.Delay(Convert.ToInt32(args.ElementAtOrDefault(0) ?? 0)),
                "resolved:" => StTask.Resolved(args.ElementAtOrDefault(0)),
                "rejected:" => StTask.Rejected(args.ElementAtOrDefault(0)),
                "all:" when args.ElementAtOrDefault(0) is IEnumerable<object?> seq => StTask.All(seq),
                _ => null
            };
        }

        if (name == "Os")
        {
            return selector switch
            {
                "env:" => Environment.GetEnvironmentVariable(args.ElementAtOrDefault(0)?.ToString() ?? "") ?? "",
                _ => null
            };
        }

        if (name == "Http")
        {
            return selector switch
            {
                "get:" => StTask.HttpGet(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty,
                    Debugger.CaptureOriginSummary()),
                "getBytes:" => StTask.HttpGetBytes(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty,
                    Debugger.CaptureOriginSummary()),
                "post:headers:body:" => StTask.HttpPost(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty,
                    args.ElementAtOrDefault(1),
                    args.ElementAtOrDefault(2)?.ToString() ?? string.Empty,
                    Debugger.CaptureOriginSummary()),
                _ => null
            };
        }

        if (name == "Launcher")
        {
            return selector switch
            {
                "openUrl:" => StTask.OpenUrl(args.ElementAtOrDefault(0)?.ToString() ?? string.Empty),
                _ => null
            };
        }

        if (name == "FolderPicker")
        {
            return selector switch
            {
                "pick" => StTask.FolderPick(
                    null,
                    Debugger.CaptureOriginSummary()),
                "pickInitial:" => StTask.FolderPick(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty,
                    Debugger.CaptureOriginSummary()),
                "countFiles:" => StTask.CountFilesInFolder(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty),
                _ => null
            };
        }

        if (name == "SpeechToText")
        {
            return selector switch
            {
                "startLocale:onDevice:" => StTask.SpeechListen(
                    args.ElementAtOrDefault(0)?.ToString() ?? "en-US",
                    IsTruthy(args.ElementAtOrDefault(1)),
                    Debugger.CaptureOriginSummary()),
                "stop" => InvokeSpeechStop(),
                "locales" => new List<object?> { "en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN" },
                _ => null
            };
        }

        if (name == "TextToSpeech")
        {
            return selector switch
            {
                "speak:" => StTask.Speak(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty,
                    null,
                    Debugger.CaptureOriginSummary()),
                "speak:locale:" => StTask.Speak(
                    args.ElementAtOrDefault(0)?.ToString() ?? string.Empty,
                    args.ElementAtOrDefault(1)?.ToString(),
                    Debugger.CaptureOriginSummary()),
                _ => null
            };
        }

        if (name == "Cmd")
        {
            return selector switch
            {
                "none" => StCmd.None,
                "ofMsg:" or "dispatch:" => StCmd.OfMsg(args.ElementAtOrDefault(0)),
                "delay:msg:" or "delay:dispatch:" => StCmd.Delay(
                    Convert.ToInt32(args.ElementAtOrDefault(0) ?? 0),
                    args.ElementAtOrDefault(1)),
                "delay:key:msg:" => StCmd.Delay(
                    Convert.ToInt32(args.ElementAtOrDefault(0) ?? 0),
                    args.ElementAtOrDefault(2),
                    ToKeyString(args.ElementAtOrDefault(1))),
                "key:delay:dispatch:" => StCmd.Delay(
                    Convert.ToInt32(args.ElementAtOrDefault(1) ?? 0),
                    args.ElementAtOrDefault(2),
                    ToKeyString(args.ElementAtOrDefault(0))),
                "run:onSuccess:onError:" when args.ElementAtOrDefault(0) is StBlock workBlk => StCmd.Run(
                    workBlk,
                    null,
                    args.ElementAtOrDefault(1) as StBlock,
                    args.ElementAtOrDefault(2) as StBlock,
                    Debugger.CaptureOriginSummary()),
                "key:run:onSuccess:onError:" when args.ElementAtOrDefault(1) is StBlock workBlk => StCmd.Run(
                    workBlk,
                    ToKeyString(args.ElementAtOrDefault(0)),
                    args.ElementAtOrDefault(2) as StBlock,
                    args.ElementAtOrDefault(3) as StBlock,
                    Debugger.CaptureOriginSummary()),
                "batch:" when args.ElementAtOrDefault(0) is IEnumerable<object?> seq => StCmd.Batch(seq),
                "cancel:" => StCmd.Cancel(ToKeyString(args.ElementAtOrDefault(0)) ?? string.Empty),
                "animate:" => StCmd.Animate(ToKeyString(args.ElementAtOrDefault(0)) ?? string.Empty),
                "swipe:to:" => StCmd.Swipe(
                    ToKeyString(args.ElementAtOrDefault(0)) ?? string.Empty,
                    args.ElementAtOrDefault(1)),
                _ => null
            };
        }

        if (name == "Sub")
        {
            return selector switch
            {
                "none" => StSub.None,
                "batch:" when args.ElementAtOrDefault(0) is IEnumerable<object?> seq => StSub.Batch(seq),
                "key:every:dispatch:" => StSub.Every(
                    ToKeyString(args.ElementAtOrDefault(0)) ?? string.Empty,
                    Convert.ToInt32(args.ElementAtOrDefault(1) ?? 1000),
                    args.ElementAtOrDefault(2)),
                _ => null
            };
        }

        if (name == "OptionBuilder" && selector == "new") return StMonadBuilder.Option;
        if (name == "ResultBuilder" && selector == "new") return StMonadBuilder.Result;
        if (name == "ListBuilder" && selector == "new") return StMonadBuilder.List;
        if (name == "ComputationBuilder" && selector == "new") return new StInstance("ComputationBuilder");

        if (name == "Screen")
        {
            return selector switch
            {
                "width" => ScreenMetrics.Width,
                "height" => ScreenMetrics.Height,
                "orientation" => new StSymbol(ScreenMetrics.IsLandscape ? "landscape" : "portrait"),
                "sizeClass" => new StSymbol(ScreenMetrics.SizeClass),
                "platform" => ScreenMetrics.Platform,
                _ => null
            };
        }

        return null;
    }

    private static object? ParseJsonText(string text)
    {
        var i = 0;
        try { return ParseJsonValue(text, ref i); }
        catch (Exception) { return null; }
    }

    private static void SkipJsonWhitespace(string t, ref int i)
    {
        while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
    }

    private static object? ParseJsonValue(string t, ref int i)
    {
        SkipJsonWhitespace(t, ref i);
        if (i >= t.Length) return null;
        var c = t[i];
        if (c == '{')
        {
            var dict = new Dictionary<object, object?>();
            i++;
            SkipJsonWhitespace(t, ref i);
            if (i < t.Length && t[i] == '}') { i++; return dict; }
            while (i < t.Length)
            {
                SkipJsonWhitespace(t, ref i);
                var key = ParseJsonString(t, ref i);
                SkipJsonWhitespace(t, ref i);
                i++;
                dict[key] = ParseJsonValue(t, ref i);
                SkipJsonWhitespace(t, ref i);
                if (i < t.Length && t[i] == ',') { i++; continue; }
                i++;
                break;
            }
            return dict;
        }
        if (c == '[')
        {
            var list = new List<object?>();
            i++;
            SkipJsonWhitespace(t, ref i);
            if (i < t.Length && t[i] == ']') { i++; return list; }
            while (i < t.Length)
            {
                list.Add(ParseJsonValue(t, ref i));
                SkipJsonWhitespace(t, ref i);
                if (i < t.Length && t[i] == ',') { i++; continue; }
                i++;
                break;
            }
            return list;
        }
        if (c == '"') return ParseJsonString(t, ref i);
        if (string.CompareOrdinal(t, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (string.CompareOrdinal(t, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (string.CompareOrdinal(t, i, "null", 0, 4) == 0) { i += 4; return null; }
        var start = i;
        while (i < t.Length && "+-0123456789.eE".IndexOf(t[i]) >= 0) i++;
        var number = t[start..i];
        if (long.TryParse(number, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var whole))
            return whole is >= int.MinValue and <= int.MaxValue ? (int)whole : whole;
        return double.Parse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ParseJsonString(string t, ref int i)
    {
        var sb = new System.Text.StringBuilder();
        i++;
        while (i < t.Length)
        {
            var c = t[i++];
            if (c == '"') break;
            if (c == '\\' && i < t.Length)
            {
                var n = t[i++];
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u' when i + 4 <= t.Length:
                        sb.Append((char)Convert.ToInt32(t.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: sb.Append(n); break;
                }
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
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

    /// <summary>
    /// CommunityToolkit <c>IndexToArrayItemConverter.ConvertFrom</c>.
    /// </summary>
    private static object? EvalIndexToArrayItem(int index, object? arrayRaw)
    {
        var list = arrayRaw switch
        {
            List<object?> l => l,
            IEnumerable<object?> e => e.ToList(),
            _ => null
        };
        if (list is null || index < 0 || index >= list.Count)
            return list is { Count: > 0 } ? list[0] : "";
        return list[index];
    }

    /// <summary>
    /// CommunityToolkit <c>IndexToArrayItemConverter.ConvertBackTo</c>.
    /// </summary>
    private static int EvalArrayItemIndexIn(string value, object? arrayRaw)
    {
        var list = arrayRaw switch
        {
            List<object?> l => l,
            IEnumerable<object?> e => e.ToList(),
            _ => null
        };
        if (list is null) return 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i]?.ToString(), value, StringComparison.Ordinal))
                return i;
        }
        return 0;
    }

    /// <summary>
    /// Leaf file name for MAUI embedded image resource ids
    /// (e.g. <c>CommunityToolkit.Maui.Sample.Resources.Embedded.XCT.png</c> → <c>XCT.png</c>).
    /// </summary>
    private static string ToImageResourceFileName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";
        var trimmed = raw.Trim();
        var m = Regex.Match(
            trimmed,
            @"([A-Za-z0-9_\-]+\.(?:png|jpe?g|gif|webp|bmp))$",
            RegexOptions.IgnoreCase);
        if (m.Success)
            return m.Groups[1].Value;
        return Path.GetFileName(trimmed);
    }

    /// <summary>
    /// CommunityToolkit <c>EnumToIntConverter</c> stand-in: 0-based index in ordered enum names
    /// (matches contiguous <c>IssueState</c> underlying ints).
    /// </summary>
    private static int EvalEnumToIntIn(string value, object? namesRaw)
    {
        var needle = value?.Trim() ?? "";
        var names = namesRaw switch
        {
            List<object?> list => list,
            IEnumerable<object?> enumerable => enumerable.ToList(),
            _ => null
        };
        if (names is null || names.Count == 0)
            return 0;
        for (var i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i]?.ToString(), needle, StringComparison.Ordinal))
                return i;
        }
        return 0;
    }

    /// <summary>
    /// CommunityToolkit <c>EnumToBoolConverter</c> with <c>TrueValues</c> (or parameter list).
    /// </summary>
    private static bool EvalEnumToBoolTrueValues(string value, object? trueValuesRaw)
    {
        var needle = value?.Trim() ?? "";
        if (trueValuesRaw is List<object?> list)
            return list.Any(v => string.Equals(v?.ToString(), needle, StringComparison.Ordinal));
        if (trueValuesRaw is IEnumerable<object?> enumerable)
            return enumerable.Any(v => string.Equals(v?.ToString(), needle, StringComparison.Ordinal));
        if (trueValuesRaw is string single)
            return string.Equals(single.Trim(), needle, StringComparison.Ordinal);
        return false;
    }

    /// <summary>
    /// CommunityToolkit <c>DoubleToIntConverter</c>: <c>(int)Math.Round(value * ratio)</c>.
    /// </summary>
    private static int EvalDoubleToInt(double value, object? ratioRaw)
    {
        var ratio = 1.0;
        if (ratioRaw is int or long or double or float or decimal)
            ratio = Convert.ToDouble(ratioRaw);
        else if (ratioRaw is string s &&
                 double.TryParse(
                     s.Trim(),
                     System.Globalization.NumberStyles.Float,
                     System.Globalization.CultureInfo.InvariantCulture,
                     out var parsed))
            ratio = parsed;
        return (int)Math.Round(value * ratio);
    }

    /// <summary>
    /// Formats a date string as MAUI <c>DateTimeOffset.ToString()</c> for en-US with UTC offset
    /// (e.g. <c>12/31/2026 12:00:00 AM +00:00</c>).
    /// </summary>
    /// <summary>MAUI TimeSpan ToString("c"): [-][d.]hh:mm:ss[.fffffff].</summary>
    private static string FormatTimeSpanC(string raw)
    {
        TimeSpan span;
        if (TimeSpan.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out span) ||
            TimeSpan.TryParse(raw, System.Globalization.CultureInfo.GetCultureInfo("en-US"), out span))
            return span.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        if (DateTime.TryParse(raw, System.Globalization.CultureInfo.GetCultureInfo("en-US"),
                System.Globalization.DateTimeStyles.None, out var clock))
            return clock.TimeOfDay.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        return TimeSpan.Zero.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>MAUI CheckInTimeConverter: DateTime.Parse then ToString("HH:mm tt").</summary>
    internal static string FormatCheckInTime(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return raw ?? "";
        try
        {
            var date = DateTime.Parse(raw, System.Globalization.CultureInfo.CurrentCulture);
            return date.ToString("HH:mm tt", System.Globalization.CultureInfo.CurrentCulture);
        }
        catch
        {
            return raw;
        }
    }

    /// <summary>
    /// MAUI ServiceNameToIconConverter, plus the fake-hotel names the phone list actually uses
    /// (Free Wi-Fi, Pool, Jacuzzi).
    /// </summary>
    internal static string ToServiceIcon(string raw)
    {
        var name = (raw ?? "").Trim();
        var icon = name switch
        {
            "Airport shuttle" => "ic_airport_shutle",
            "Bath" or "Shared bath" => "ic_bath",
            "Breakfast" => "ic_breakfast",
            "Elevator" => "ic_elevator",
            "Free Wi-fi" or "Free Wi-Fi" => "ic_wifi",
            "Green" => "ic_green",
            "Air conditioning" => "ic_air_conditioning",
            "Fitness centre" => "ic_fitness_centre",
            "Dryer" => "ic_dryer",
            "Indoor fireplace" => "ic_indoor_fireplace",
            "Gym" => "ic_gym",
            "Hot tub" or "Jacuzzi" => "ic_hot_tub",
            "Laptop workspace" or "Work Table" => "ic_table",
            "Parking" => "ic_parking",
            "Swimming pool" or "Pool" => "ic_pool",
            "TV" => "ic_tv",
            "Wheelchair accessible" => "ic_wheelchair_accessible",
            _ => "ic_green"
        };
        return icon + ".png";
    }

    private static string FormatDateTimeOffsetDisplay(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return FormatDateTimeOffsetDisplay(DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        var trimmed = raw.Trim();
        DateTime date;
        if (!DateTime.TryParseExact(
                trimmed,
                new[] { "yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy", "yyyy/MM/dd" },
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out date) &&
            !DateTime.TryParse(trimmed, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out date))
        {
            date = DateTime.Today;
        }

        var dto = new DateTimeOffset(date.Date, TimeSpan.Zero);
        return dto.ToString("M/d/yyyy h:mm:ss tt zzz", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
    }

    /// <summary>
    /// Mirrors CommunityToolkit.Maui <c>CompareConverter</c> / sample <c>CompareDoubleToColorConverter</c>.
    /// </summary>
    private static object? EvalCompareConverter(
        double value,
        object? operatorRaw,
        double comparingValue,
        object? trueObject,
        object? falseObject)
    {
        var opName = operatorRaw is StSymbol sym
            ? sym.Name
            : operatorRaw?.ToString()?.TrimStart('#') ?? "Equal";
        var cmp = value.CompareTo(comparingValue);
        var pass = opName.ToLowerInvariant() switch
        {
            "smaller" => cmp < 0,
            "smallerorequal" => cmp <= 0,
            "equal" => cmp == 0,
            "notequal" => cmp != 0,
            "greaterorequal" => cmp >= 0,
            "greater" => cmp > 0,
            _ => cmp == 0
        };

        var hasObjects = trueObject is not null || falseObject is not null;
        if (hasObjects)
            return pass ? (trueObject ?? false) : (falseObject ?? false);
        return pass;
    }

    /// <summary>
    /// MAUI <c>MathExpressionConverter</c> / <c>MultiMathExpressionConverter</c>:
    /// <c>x</c> / <c>x0</c>… plus <c>+ - * / ( )</c> and comparisons <c>&gt;= &lt;= &gt; &lt; == !=</c>.
    /// </summary>
    private static object EvalMathExpression(double x, string expression)
        => EvalMathExpressionWithVars(expression, new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["x"] = x,
            ["x0"] = x
        });

    private static object EvalMathExpressionWithVars(string expression, IReadOnlyDictionary<string, double> vars)
    {
        var raw = (expression ?? "").Trim().Trim('\'', '"');
        if (string.IsNullOrWhiteSpace(raw))
            return vars.TryGetValue("x", out var alone) ? alone : 0.0;

        var replaced = raw.ToLowerInvariant();
        // Replace longer keys first (x0 before x).
        foreach (var kv in vars.OrderByDescending(k => k.Key.Length))
        {
            replaced = System.Text.RegularExpressions.Regex.Replace(
                replaced,
                $@"\b{System.Text.RegularExpressions.Regex.Escape(kv.Key.ToLowerInvariant())}\b",
                kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // Decode XML entities that may survive from XAML (&gt;=).
        replaced = replaced.Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);

        try
        {
            var i = 0;
            object ParseComparison()
            {
                var left = ParseExpr();
                SkipWs();
                if (i + 1 < replaced.Length)
                {
                    var two = replaced[i..(i + 2)];
                    if (two is ">=" or "<=" or "==" or "!=")
                    {
                        i += 2;
                        var right = ParseExpr();
                        return two switch
                        {
                            ">=" => left >= right,
                            "<=" => left <= right,
                            "==" => left == right,
                            "!=" => left != right,
                            _ => left
                        };
                    }
                }

                if (i < replaced.Length && replaced[i] is '>' or '<')
                {
                    var op = replaced[i++];
                    var right = ParseExpr();
                    return op == '>' ? left > right : left < right;
                }

                return left;
            }

            double ParseExpr()
            {
                var v = ParseTerm();
                while (i < replaced.Length)
                {
                    SkipWs();
                    if (i >= replaced.Length) break;
                    var op = replaced[i];
                    if (op is not ('+' or '-')) break;
                    i++;
                    var r = ParseTerm();
                    v = op == '+' ? v + r : v - r;
                }
                return v;
            }

            double ParseTerm()
            {
                var v = ParseFactor();
                while (i < replaced.Length)
                {
                    SkipWs();
                    if (i >= replaced.Length) break;
                    var op = replaced[i];
                    if (op is not ('*' or '/')) break;
                    i++;
                    var r = ParseFactor();
                    v = op == '*' ? v * r : (r == 0 ? double.NaN : v / r);
                }
                return v;
            }

            double ParseFactor()
            {
                SkipWs();
                if (i < replaced.Length && replaced[i] == '(')
                {
                    i++;
                    var v = ParseExpr();
                    SkipWs();
                    if (i < replaced.Length && replaced[i] == ')') i++;
                    return v;
                }

                if (i < replaced.Length && replaced[i] == '-')
                {
                    i++;
                    return -ParseFactor();
                }

                var start = i;
                while (i < replaced.Length &&
                       (char.IsDigit(replaced[i]) || replaced[i] is '.' or 'e' or 'E' or '+' or '-'))
                {
                    if (replaced[i] is '+' or '-' && i > start && replaced[i - 1] is not ('e' or 'E'))
                        break;
                    i++;
                }

                var num = replaced[start..i];
                return double.TryParse(
                    num,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var d)
                    ? d
                    : double.NaN;
            }

            void SkipWs()
            {
                while (i < replaced.Length && char.IsWhiteSpace(replaced[i])) i++;
            }

            return ParseComparison();
        }
        catch
        {
            return double.NaN;
        }
    }

    /// <summary>
    /// Mirrors CommunityToolkit.Maui <c>NumericValidationBehavior.IsMultipleOf</c>.
    /// </summary>
    private static bool IsNumericMultipleOf(double value, double interval)
    {
        if (!double.IsFinite(value))
            return false;
        if (interval == 0)
            return value == 0;
        const double relativeTolerance = 4.440892098500626E-16; // 2^-51
        return Math.Abs(Math.IEEERemainder(value, interval)) <= Math.Abs(value) * relativeTolerance;
    }

    /// <summary>0..1 RGBA channels → <c>#AARRGGBB</c> for Live preview (StatusBar desktop stand-in).</summary>
    private static string FormatRgbaHex(object? rObj, object? gObj, object? bObj, object? aObj)
    {
        static byte Chan(object? v)
        {
            double d = 0;
            try { d = Convert.ToDouble(v); } catch { /* leave 0 */ }
            return (byte)Math.Clamp((int)Math.Round(d * 255.0), 0, 255);
        }

        var r = Chan(rObj);
        var g = Chan(gObj);
        var b = Chan(bObj);
        var a = Chan(aObj);
        return $"#{a:X2}{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>
    /// Mirrors CommunityToolkit.Maui <c>MaskedBehavior.ApplyMask</c> / <c>RemoveMask</c>.
    /// Literal mask characters (anything other than <paramref name="unmaskedCharacter"/>) are inserted
    /// at fixed positions as the user types.
    /// </summary>
    private static string ApplyInputMask(string text, string mask, char unmaskedCharacter)
    {
        if (string.IsNullOrEmpty(mask))
            return text;
        if (string.IsNullOrWhiteSpace(text))
            return text;

        var maskPositions = new Dictionary<int, char>();
        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i] != unmaskedCharacter)
                maskPositions[i] = mask[i];
        }

        if (text.Length > mask.Length)
            text = text.Remove(text.Length - 1);

        var maskChars = maskPositions.Values.Distinct().ToArray();
        if (maskChars.Length > 0)
            text = string.Join(string.Empty, text.Split(maskChars));

        foreach (var position in maskPositions)
        {
            if (text.Length < position.Key + 1)
                continue;
            var value = position.Value.ToString();
            if (text.Substring(position.Key, 1) != value)
                text = text.Insert(position.Key, value);
        }

        return text;
    }

    /// <summary>
    /// Mirrors CommunityToolkit.Maui <c>EmailValidationBehavior</c> primary regex
    /// (<c>^[^@\s]+@[^@\s]+\.[^@\s]+$</c>, IgnoreCase) after trim — sample uses DecorationsFlags.Trim.
    /// </summary>
    private static string JsonEscape(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>First JSON string value of <paramref name="field"/>, with simple escapes undone.</summary>
    private static string JsonStringField(string json, string field)
    {
        var marker = "\"" + field + "\":\"";
        var i = json.IndexOf(marker, StringComparison.Ordinal);
        if (i < 0) return "";
        i += marker.Length;
        var sb = new StringBuilder();
        while (i < json.Length)
        {
            var c = json[i++];
            if (c == '\\' && i < json.Length)
            {
                var n = json[i++];
                sb.Append(n switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    '"' => '"',
                    '\\' => '\\',
                    _ => n
                });
                continue;
            }
            if (c == '"') break;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool IsValidEmailAddress(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
            return false;
        try
        {
            return Regex.IsMatch(
                trimmed,
                @"^[^@\s]+@[^@\s]+\.[^@\s]+$",
                RegexOptions.IgnoreCase,
                TimeSpan.FromMilliseconds(250));
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// Mirrors CommunityToolkit.Maui <c>UriValidationBehavior</c> /
    /// <see cref="Uri.IsWellFormedUriString(string?, UriKind)"/>.
    /// </summary>
    private static bool IsWellFormedUriString(string text, string kindName)
    {
        var trimmed = text.Trim();
        var kind = kindName.Trim() switch
        {
            "Relative" => UriKind.Relative,
            "RelativeOrAbsolute" => UriKind.RelativeOrAbsolute,
            _ => UriKind.Absolute,
        };
        return Uri.IsWellFormedUriString(trimmed, kind);
    }

    /// <summary>
    /// Mirrors CommunityToolkit.Maui <c>CharactersValidationBehavior</c> / <c>CharacterType</c> flags.
    /// Counts characters that match any predicate enabled by the named type.
    /// </summary>
    private static int CountMatchingCharacterType(string text, string typeName)
    {
        var flags = ParseCharacterTypeFlags(typeName);
        if (flags == CharacterTypeFlags.None)
            flags = CharacterTypeFlags.Any;

        var count = 0;
        foreach (var c in text)
        {
            if (CharacterMatchesType(c, flags))
                count++;
        }
        return count;
    }

    [Flags]
    private enum CharacterTypeFlags
    {
        None = 0,
        LowercaseLetter = 1,
        UppercaseLetter = 2,
        Letter = LowercaseLetter | UppercaseLetter,
        Digit = 4,
        Alphanumeric = Letter | Digit,
        Whitespace = 8,
        NonAlphanumericSymbol = 16,
        LowercaseLatinLetter = 32,
        UppercaseLatinLetter = 64,
        LatinLetter = LowercaseLatinLetter | UppercaseLatinLetter,
        Any = Alphanumeric | NonAlphanumericSymbol | Whitespace
    }

    private static CharacterTypeFlags ParseCharacterTypeFlags(string typeName)
    {
        var name = (typeName ?? "Any").Trim().TrimStart('#');
        return name.ToLowerInvariant() switch
        {
            "lowercaseletter" => CharacterTypeFlags.LowercaseLetter,
            "uppercaseletter" => CharacterTypeFlags.UppercaseLetter,
            "letter" => CharacterTypeFlags.Letter,
            "digit" => CharacterTypeFlags.Digit,
            "alphanumeric" => CharacterTypeFlags.Alphanumeric,
            "whitespace" => CharacterTypeFlags.Whitespace,
            "nonalphanumericsymbol" => CharacterTypeFlags.NonAlphanumericSymbol,
            "lowercaselatinletter" => CharacterTypeFlags.LowercaseLatinLetter,
            "uppercaselatinletter" => CharacterTypeFlags.UppercaseLatinLetter,
            "latinletter" => CharacterTypeFlags.LatinLetter,
            "any" => CharacterTypeFlags.Any,
            _ => CharacterTypeFlags.Any
        };
    }

    private static bool CharacterMatchesType(char c, CharacterTypeFlags flags)
    {
        if (flags.HasFlag(CharacterTypeFlags.LowercaseLetter) && char.IsLower(c)) return true;
        if (flags.HasFlag(CharacterTypeFlags.UppercaseLetter) && char.IsUpper(c)) return true;
        if (flags.HasFlag(CharacterTypeFlags.Digit) && char.IsDigit(c)) return true;
        if (flags.HasFlag(CharacterTypeFlags.Whitespace) && char.IsWhiteSpace(c)) return true;
        if (flags.HasFlag(CharacterTypeFlags.NonAlphanumericSymbol) &&
            !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)) return true;
        if (flags.HasFlag(CharacterTypeFlags.LowercaseLatinLetter) && c is >= 'a' and <= 'z') return true;
        if (flags.HasFlag(CharacterTypeFlags.UppercaseLatinLetter) && c is >= 'A' and <= 'Z') return true;
        return false;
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
            idx = TryParseSmalltalkString(expr, out _, out var strLen) ? strLen : expr.IndexOf('\'', 1) + 1;
        }
        else
        {
            while (idx < expr.Length && !char.IsWhiteSpace(expr[idx])) idx++;
        }

        if (idx <= 0 || idx >= expr.Length) return (expr, "");
        return (expr[..idx].Trim(), expr[idx..].Trim());
    }

    /// <summary>
    /// Parse a Smalltalk <c>'…'</c> string with <c>''</c> → apostrophe. Returns the decoded
    /// value and the number of source characters consumed (including quotes).
    /// </summary>
    private static bool TryParseSmalltalkString(string expr, out string value, out int length)
    {
        value = "";
        length = 0;
        if (string.IsNullOrEmpty(expr) || expr[0] != '\'') return false;
        var sb = new System.Text.StringBuilder();
        for (var i = 1; i < expr.Length; i++)
        {
            if (expr[i] == '\'')
            {
                if (i + 1 < expr.Length && expr[i + 1] == '\'')
                {
                    sb.Append('\'');
                    i++;
                    continue;
                }

                value = sb.ToString();
                length = i + 1;
                return true;
            }

            sb.Append(expr[i]);
        }

        return false;
    }

    /// <summary>
    /// Remove <c>"…"</c> comments while leaving double quotes inside <c>'string'</c> literals alone.
    /// </summary>
    private static string StripSmalltalkComments(string source)
    {
        if (string.IsNullOrEmpty(source)) return source;
        var sb = new System.Text.StringBuilder(source.Length);
        var inStr = false;
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            if (c == '\'')
            {
                sb.Append(c);
                if (inStr && i + 1 < source.Length && source[i + 1] == '\'')
                {
                    sb.Append('\'');
                    i++;
                    continue;
                }

                inStr = !inStr;
                continue;
            }

            if (inStr)
            {
                sb.Append(c);
                continue;
            }

            if (c == '"')
            {
                i++;
                while (i < source.Length && source[i] != '"')
                    i++;
                sb.Append(' ');
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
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
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    i++;
                    continue;
                }
                inStr = !inStr;
                continue;
            }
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
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    i++;
                    continue;
                }
                inStr = !inStr;
            }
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
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    i++;
                    continue;
                }
                inStr = !inStr;
                continue;
            }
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
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    i++;
                    continue;
                }
                inStr = !inStr;
                continue;
            }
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

    private object? EvalOptionMessage(StOption opt, string selector, object?[] args)
    {
        return selector switch
        {
            "isSome" => opt.IsSome,
            "isNone" => !opt.IsSome,
            "value" => opt.IsSome ? opt.Value : null,
            "defaultValue:" => opt.IsSome ? opt.Value : args.ElementAtOrDefault(0),
            "defaultWith:" => opt.IsSome
                ? opt.Value
                : (args.ElementAtOrDefault(0) is StBlock fb ? fb.Value() : args.ElementAtOrDefault(0)),
            "map:" => opt.IsSome && args.ElementAtOrDefault(0) is StBlock mb
                ? StOption.Some(mb.Value(opt.Value))
                : StOption.None,
            "bind:" => opt.IsSome && args.ElementAtOrDefault(0) is StBlock bb
                ? CoerceOption(bb.Value(opt.Value))
                : StOption.None,
            "filter:" => opt.IsSome && args.ElementAtOrDefault(0) is StBlock flt && Equals(flt.Value(opt.Value), true)
                ? opt
                : StOption.None,
            "matchSome:none:" => opt.IsSome
                ? (args.ElementAtOrDefault(0) is StBlock sb ? sb.Value(opt.Value) : args.ElementAtOrDefault(0))
                : (args.ElementAtOrDefault(1) is StBlock nb ? nb.Value() : args.ElementAtOrDefault(1)),
            "asString" => opt.ToString(),
            "yourself" => opt,
            _ => null
        };
    }

    private object? EvalResultMessage(StResult res, string selector, object?[] args)
    {
        return selector switch
        {
            "isOk" => res.IsOk,
            "isError" => !res.IsOk,
            "value" => res.IsOk ? res.Value : null,
            "error" => res.IsOk ? null : res.Error,
            "defaultValue:" => res.IsOk ? res.Value : args.ElementAtOrDefault(0),
            "defaultWith:" => res.IsOk
                ? res.Value
                : (args.ElementAtOrDefault(0) is StBlock fb ? fb.Value(res.Error) : args.ElementAtOrDefault(0)),
            "map:" => res.IsOk && args.ElementAtOrDefault(0) is StBlock mb
                ? StResult.Ok(mb.Value(res.Value))
                : res,
            "mapError:" => !res.IsOk && args.ElementAtOrDefault(0) is StBlock meb
                ? StResult.Fail(meb.Value(res.Error))
                : res,
            "bind:" => res.IsOk && args.ElementAtOrDefault(0) is StBlock bb
                ? CoerceResult(bb.Value(res.Value))
                : res,
            "matchOk:error:" => res.IsOk
                ? (args.ElementAtOrDefault(0) is StBlock ob ? ob.Value(res.Value) : args.ElementAtOrDefault(0))
                : (args.ElementAtOrDefault(1) is StBlock eb ? eb.Value(res.Error) : args.ElementAtOrDefault(1)),
            "asString" => res.ToString(),
            "yourself" => res,
            _ => null
        };
    }

    private object? EvalBuiltInMonadBuilderMessage(StMonadBuilder builder, string selector, object?[] args)
    {
        if (selector == "yourself") return builder;
        if (selector == "asString") return builder.ToString();

        switch (builder.Kind)
        {
            case BuiltInMonadKind.Option:
                return selector switch
                {
                    "bind:do:" => args.ElementAtOrDefault(0) is StOption opt
                        ? (opt.IsSome ? InvokeBlock(args.ElementAtOrDefault(1), opt.Value) : StOption.None)
                        : (args.ElementAtOrDefault(0) is null ? StOption.None : InvokeBlock(args.ElementAtOrDefault(1), args[0])),
                    "return:" => StOption.Some(args.ElementAtOrDefault(0)),
                    "returnFrom:" => CoerceOption(args.ElementAtOrDefault(0)),
                    "zero" => StOption.None,
                    "yield:" => StOption.Some(args.ElementAtOrDefault(0)),
                    "yieldFrom:" => CoerceOption(args.ElementAtOrDefault(0)),
                    "combine:with:" => CoerceOption(args.ElementAtOrDefault(0)) is { IsSome: true } firstOpt
                        ? firstOpt
                        : InvokeBlock(args.ElementAtOrDefault(1)),
                    "merge:with:do:" => EvalOptionMerge(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1), args.ElementAtOrDefault(2)),
                    "for:do:" => EvalOptionFor(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1)),
                    _ => null
                };

            case BuiltInMonadKind.Result:
                return selector switch
                {
                    "bind:do:" => args.ElementAtOrDefault(0) is StResult r
                        ? (r.IsOk ? InvokeBlock(args.ElementAtOrDefault(1), r.Value) : r)
                        : InvokeBlock(args.ElementAtOrDefault(1), args.ElementAtOrDefault(0)),
                    "return:" => StResult.Ok(args.ElementAtOrDefault(0)),
                    "returnFrom:" => CoerceResult(args.ElementAtOrDefault(0)),
                    "zero" => StResult.Ok(null),
                    "yield:" => StResult.Ok(args.ElementAtOrDefault(0)),
                    "yieldFrom:" => CoerceResult(args.ElementAtOrDefault(0)),
                    "combine:with:" => args.ElementAtOrDefault(0) is StResult firstRes && !firstRes.IsOk
                        ? firstRes
                        : InvokeBlock(args.ElementAtOrDefault(1)),
                    "merge:with:do:" => EvalResultMerge(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1), args.ElementAtOrDefault(2)),
                    "for:do:" => EvalResultFor(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1)),
                    _ => null
                };

            case BuiltInMonadKind.List:
                return selector switch
                {
                    "bind:do:" or "for:do:" => EvalListFlatMap(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1)),
                    "return:" or "yield:" => new List<object?> { args.ElementAtOrDefault(0) },
                    "returnFrom:" or "yieldFrom:" => CoerceList(args.ElementAtOrDefault(0)),
                    "zero" => new List<object?>(),
                    "combine:with:" => EvalListCombine(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1)),
                    "merge:with:do:" => EvalListMerge(args.ElementAtOrDefault(0), args.ElementAtOrDefault(1), args.ElementAtOrDefault(2)),
                    _ => null
                };
        }

        return null;
    }

    private object? InvokeBlock(object? block, params object?[] args)
        => block is StBlock b ? b.Value(args) : block;

    private static StOption CoerceOption(object? val) => val switch
    {
        StOption o => o,
        null => StOption.None,
        _ => StOption.Some(val)
    };

    private static StResult CoerceResult(object? val) => val switch
    {
        StResult r => r,
        _ => StResult.Ok(val)
    };

    private static List<object?> CoerceList(object? val) => val switch
    {
        List<object?> list => new List<object?>(list),
        IEnumerable<object?> seq when val is not string => seq.ToList(),
        null => new List<object?>(),
        _ => new List<object?> { val }
    };

    private static object? InvokeSpeechStop()
    {
        StTask.SpeechStop();
        return true;
    }

    private static bool IsTruthy(object? val) => val switch
    {
        bool b => b,
        null => false,
        string s => !string.IsNullOrWhiteSpace(s) &&
                    !s.Equals("false", StringComparison.OrdinalIgnoreCase) &&
                    !s.Equals("0", StringComparison.Ordinal),
        int or long or short or byte => Convert.ToInt64(val) != 0,
        double or float or decimal => Convert.ToDouble(val) != 0.0,
        _ => true
    };

    private static string BuildGravatarUrl(string email, string defaultImage)
    {
        var normalized = (email ?? "").Trim().ToLowerInvariant();
        var d = defaultImage.Trim() switch
        {
            "MysteryPerson" or "mp" or "" => "mp",
            "FileNotFound" or "404" => "404",
            "Identicon" or "identicon" => "identicon",
            "MonsterId" or "monsterid" => "monsterid",
            "Wavatar" or "wavatar" => "wavatar",
            "Retro" or "retro" => "retro",
            "Robohash" or "robohash" => "robohash",
            "Blank" or "blank" => "blank",
            _ => defaultImage.Trim().ToLowerInvariant()
        };
        // Empty email → no hash (MAUI IsEmpty path) but keep d= so Default Image still switches.
        if (string.IsNullOrEmpty(normalized))
            return $"https://www.gravatar.com/avatar/?d={Uri.EscapeDataString(d)}&s=128";

        var hashBytes = MD5.HashData(Encoding.UTF8.GetBytes(normalized));
        var hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        // Gravatar serves a registered avatar when one exists and ignores d= unless forced.
        return $"https://www.gravatar.com/avatar/{hash}?d={Uri.EscapeDataString(d)}&s=128";
    }

    private object? EvalOptionMerge(object? m1, object? m2, object? fn)
    {
        var o1 = CoerceOption(m1);
        var o2 = CoerceOption(m2);
        return o1.IsSome && o2.IsSome ? InvokeBlock(fn, o1.Value, o2.Value) : StOption.None;
    }

    private object? EvalOptionFor(object? col, object? fn)
    {
        var items = CoerceList(col);
        object? last = StOption.Some(null);
        foreach (var item in items)
        {
            var step = InvokeBlock(fn, item);
            if (step is StOption { IsSome: false }) return StOption.None;
            last = step;
        }
        return last;
    }

    private object? EvalResultMerge(object? m1, object? m2, object? fn)
    {
        var r1 = CoerceResult(m1);
        var r2 = CoerceResult(m2);
        if (!r1.IsOk) return r1;
        if (!r2.IsOk) return r2;
        return InvokeBlock(fn, r1.Value, r2.Value);
    }

    private object? EvalResultFor(object? col, object? fn)
    {
        var items = CoerceList(col);
        object? last = StResult.Ok(null);
        foreach (var item in items)
        {
            var step = InvokeBlock(fn, item);
            if (step is StResult { IsOk: false }) return step;
            last = step;
        }
        return last;
    }

    private List<object?> EvalListFlatMap(object? col, object? fn)
    {
        var acc = new List<object?>();
        foreach (var item in CoerceList(col))
        {
            var mapped = InvokeBlock(fn, item);
            if (mapped is IEnumerable<object?> seq && mapped is not string)
                acc.AddRange(seq);
            else if (mapped is not null)
                acc.Add(mapped);
        }
        return acc;
    }

    private List<object?> EvalListCombine(object? first, object? secondBlock)
    {
        var acc = CoerceList(first);
        var second = InvokeBlock(secondBlock);
        if (second is IEnumerable<object?> seq && second is not string)
            acc.AddRange(seq);
        else if (second is not null)
            acc.Add(second);
        return acc;
    }

    private List<object?> EvalListMerge(object? col1, object? col2, object? fn)
    {
        var list1 = CoerceList(col1);
        var list2 = CoerceList(col2);
        var acc = new List<object?>();
        foreach (var a in list1)
        {
            foreach (var b in list2)
            {
                var mapped = InvokeBlock(fn, a, b);
                if (mapped is IEnumerable<object?> seq && mapped is not string)
                    acc.AddRange(seq);
                else if (mapped is not null)
                    acc.Add(mapped);
            }
        }
        return acc;
    }

    private static bool IsMonadBuilderBase(string? className)
        => className is "ComputationBuilder" or "OptionBuilder" or "ResultBuilder" or "ListBuilder";

    private string? FindInheritedMonadBuilderBase(string className)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            if (IsMonadBuilderBase(current)) return current;
            current = _classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return null;
    }

    private object? EvalInheritedMonadBuilderMessage(object receiver, string baseClassName, string selector, object?[] args)
    {
        TryEvalInheritedMonadBuilderMessage(receiver, baseClassName, selector, args, out var result);
        return result;
    }

    private bool TryEvalInheritedMonadBuilderMessage(
        object receiver,
        string baseClassName,
        string selector,
        object?[] args,
        out object? result)
    {
        if (baseClassName == "OptionBuilder")
        {
            result = EvalBuiltInMonadBuilderMessage(StMonadBuilder.Option, selector, args);
            return selector is "bind:do:" or "return:" or "returnFrom:" or "zero" or "yield:" or "yieldFrom:" or "combine:with:" or "for:do:" or "merge:with:do:";
        }
        if (baseClassName == "ResultBuilder")
        {
            result = EvalBuiltInMonadBuilderMessage(StMonadBuilder.Result, selector, args);
            return selector is "bind:do:" or "return:" or "returnFrom:" or "zero" or "yield:" or "yieldFrom:" or "combine:with:" or "for:do:" or "merge:with:do:";
        }
        if (baseClassName == "ListBuilder")
        {
            result = EvalBuiltInMonadBuilderMessage(StMonadBuilder.List, selector, args);
            return selector is "bind:do:" or "return:" or "returnFrom:" or "zero" or "yield:" or "yieldFrom:" or "combine:with:" or "for:do:" or "merge:with:do:";
        }

        // Default ComputationBuilder protocol delegating to subclass overrides where applicable.
        switch (selector)
        {
            case "bind:do:":
                result = InvokeBlock(args.ElementAtOrDefault(1), args.ElementAtOrDefault(0));
                return true;
            case "return:":
                result = args.ElementAtOrDefault(0);
                return true;
            case "returnFrom:":
                result = args.ElementAtOrDefault(0);
                return true;
            case "zero":
                result = null;
                return true;
            case "yield:":
                result = SendMessage(receiver, "return:", args.ElementAtOrDefault(0));
                return true;
            case "yieldFrom:":
                result = SendMessage(receiver, "returnFrom:", args.ElementAtOrDefault(0));
                return true;
            case "combine:with:":
            {
                var cont = new NativeStBlock(this, _ => InvokeBlock(args.ElementAtOrDefault(1)));
                result = SendMessage(receiver, "bind:do:", args.ElementAtOrDefault(0), cont);
                return true;
            }
            case "merge:with:do:":
            {
                var second = args.ElementAtOrDefault(1);
                var fn = args.ElementAtOrDefault(2);
                var outer = new NativeStBlock(this, aArgs =>
                {
                    var a = aArgs.ElementAtOrDefault(0);
                    var inner = new NativeStBlock(this, bArgs =>
                        InvokeBlock(fn, a, bArgs.ElementAtOrDefault(0)));
                    return SendMessage(receiver, "bind:do:", second, inner);
                });
                result = SendMessage(receiver, "bind:do:", args.ElementAtOrDefault(0), outer);
                return true;
            }
            case "for:do:":
            {
                var items = CoerceList(args.ElementAtOrDefault(0));
                var bodyFn = args.ElementAtOrDefault(1);
                object? acc = SendMessage(receiver, "zero");
                foreach (var item in items)
                {
                    var currentItem = item;
                    var stepBlock = new NativeStBlock(this, _ => InvokeBlock(bodyFn, currentItem));
                    acc = SendMessage(receiver, "combine:with:", acc, stepBlock);
                }
                result = acc;
                return true;
            }
            default:
                result = null;
                return false;
        }
    }

    private record ClassRef(string ClassName);
    private record GlobalPrimitive(string Name);
    internal sealed record SuperRef(object Receiver, string StartClassName, bool IsClassSide);
}
