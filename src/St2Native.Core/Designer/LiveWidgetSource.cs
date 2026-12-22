using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;

namespace St2Native.Core.Designer;

/// <summary>
/// One <c>key: value</c> or unary flag in a widget cascade.
/// <paramref name="IsOverride"/> marks a value set at the call site for one copy only.
/// </summary>
/// <param name="WrittenIn">Selector of the method whose source holds <paramref name="Value"/> when it is not the widget's own method.</param>
/// <param name="Via">The argument keyword (e.g. <c>face:</c>) that carries the value from <paramref name="WrittenIn"/> down to the widget.</param>
public sealed record LiveWidgetProperty(
    string Key,
    string Value,
    bool IsFlag,
    bool IsLiteral,
    bool IsOverride = false,
    string? WrittenIn = null,
    string? Via = null);

/// <summary>A value a <c>styles</c> rule gave a widget: <paramref name="Value"/> as source text, <paramref name="Rule"/> its selector.</summary>
public sealed record LiveStyledValue(string Key, string Value, string Rule);

/// <summary>
/// Where one copy of a helper-built widget is added: the parent widget (by origin) and the copy's
/// position among the parent's <c>add:</c> children.
/// </summary>
public sealed record LiveWidgetCallSite(string ParentClass, string ParentSelector, int ParentIndex, int ChildPosition, int ChildCount);

/// <summary>
/// One method call on the way from the screen down to a widget: <paramref name="MethodSelector"/> builds the
/// subtree that <paramref name="Site"/> adds.
/// </summary>
public sealed record LiveWidgetInvocation(string MethodClass, string MethodSelector, LiveWidgetCallSite Site);

/// <summary>A selector the widget's class accepts but the cascade does not set yet.</summary>
public sealed record LiveWidgetOption(string Key, bool IsFlag, string Protocol, string Summary);

public sealed record LiveWidgetSheet(
    string ClassName,
    string Selector,
    int OriginIndex,
    string Kind,
    IReadOnlyList<LiveWidgetProperty> Properties,
    IReadOnlyList<LiveWidgetOption> Options);

/// <summary>
/// Reads and edits one property of one widget in the method that created it,
/// changing only that cascade message and leaving the rest of the file as written.
/// </summary>
public static class LiveWidgetSource
{
    private static readonly HashSet<string> SheetProtocols = new(StringComparer.Ordinal)
    {
        "styling", "sizing", "layout", "typography", "content", "appearance", "style"
    };

    /// <summary>Cascade messages that build structure or wire code; the sheet never shows them.</summary>
    private static readonly HashSet<string> StructuralKeys = new(StringComparer.Ordinal)
    {
        "add", "yourself", "flyout", "detail", "content", "items"
    };

    private static readonly HashSet<string> TextKeys = new(StringComparer.Ordinal)
    {
        "text", "placeholder", "title", "fontFamily", "source"
    };

    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{3,8}$", RegexOptions.Compiled);
    private static readonly Regex LiteralValue = new(
        @"^(-?\d+(\.\d+)?|'([^']|'')*'|#[A-Za-z_][A-Za-z0-9_]*|true|false|nil)$",
        RegexOptions.Compiled);

    public static bool TryRead(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        out LiveWidgetSheet sheet,
        out string? error)
    {
        sheet = new LiveWidgetSheet(className, selector, originIndex, "", [], []);
        if (!TryLocate(workspace, className, selector, originIndex, out var located, out error))
            return false;

        var props = ReadProperties(located.Source, located.Cascade);
        var present = props.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var options = OptionsFor(located.Kind).Where(o => !present.Contains(o.Key)).ToList();
        sheet = new LiveWidgetSheet(className, selector, originIndex, located.Kind, props, options);
        return true;
    }

    /// <summary>Set <paramref name="key"/> to <paramref name="value"/>. An empty value removes the message.</summary>
    public static bool TrySet(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        string key,
        string? value,
        out string? error)
    {
        key = key.Trim().TrimEnd(':');
        if (!IsIdentifier(key))
        {
            error = $"'{key}' is not a property name.";
            return false;
        }
        if (!TryLocate(workspace, className, selector, originIndex, out var located, out error))
            return false;

        var expr = NormalizeValue(key, value);
        var seg = located.Cascade.Segments.FirstOrDefault(s => s.Key == key && !s.IsFlag && !s.IsComplex);
        string updated;
        if (seg is not null)
        {
            updated = expr.Length == 0
                ? RemoveSegment(located.Source, located.Cascade, seg)
                : located.Source[..seg.ValueStart] + " " + expr + located.Source[seg.ValueEnd..];
        }
        else
        {
            if (expr.Length == 0)
                return Done(out error);
            updated = InsertSegment(located.Source, located.Cascade, $"{key}: {expr}");
        }
        return Save(workspace, located, updated, out error);
    }

    public static bool TrySetFlag(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        string flag,
        bool enabled,
        out string? error)
    {
        if (!IsIdentifier(flag))
        {
            error = $"'{flag}' is not a flag name.";
            return false;
        }
        if (!TryLocate(workspace, className, selector, originIndex, out var located, out error))
            return false;

        var seg = located.Cascade.Segments.FirstOrDefault(s => s.Key == flag && s.IsFlag);
        if (enabled == (seg is not null))
            return Done(out error);
        var updated = enabled
            ? InsertSegment(located.Source, located.Cascade, flag)
            : RemoveSegment(located.Source, located.Cascade, seg!);
        return Save(workspace, located, updated, out error);
    }

    /// <summary>
    /// Read the widget as one copy sees it: the helper's cascade with the call-site overrides on top.
    /// </summary>
    public static bool TryReadCopy(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        LiveWidgetCallSite site,
        out LiveWidgetSheet sheet,
        out string? error)
    {
        if (!TryRead(workspace, className, selector, originIndex, out sheet, out error))
            return false;
        if (!TryLocateCallSite(workspace, site, out var call, out error))
            return false;

        var overrides = ReadProperties(call.Parent.Source, call.Overrides);
        var byKey = overrides.ToDictionary(p => p.Key, StringComparer.Ordinal);
        var merged = sheet.Properties
            .Select(p => byKey.Remove(p.Key, out var o) ? o with { IsOverride = true } : p)
            .Concat(byKey.Values.Select(o => o with { IsOverride = true }))
            .ToList();
        var present = merged.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        sheet = sheet with
        {
            Properties = merged,
            Options = OptionsFor(sheet.Kind).Where(o => !present.Contains(o.Key)).ToList()
        };
        return true;
    }

    /// <summary>Set a value on one copy only, in the cascade where the caller adds it. An empty value removes the override.</summary>
    public static bool TrySetCopy(SmalltalkWorkspace workspace, LiveWidgetCallSite site, string key, string? value, out string? error)
    {
        key = key.Trim().TrimEnd(':');
        if (!IsIdentifier(key))
        {
            error = $"'{key}' is not a property name.";
            return false;
        }
        if (!TryLocateCallSite(workspace, site, out var call, out error))
            return false;
        var expr = NormalizeValue(key, value);
        var seg = call.Overrides?.Segments.FirstOrDefault(s => s.Key == key && !s.IsFlag && !s.IsComplex);
        return EditCopy(workspace, call, seg, expr.Length == 0 ? null : $"{key}: {expr}", seg is null ? null : expr, out error);
    }

    public static bool TrySetFlagCopy(SmalltalkWorkspace workspace, LiveWidgetCallSite site, string flag, bool enabled, out string? error)
    {
        if (!IsIdentifier(flag))
        {
            error = $"'{flag}' is not a flag name.";
            return false;
        }
        if (!TryLocateCallSite(workspace, site, out var call, out error))
            return false;
        var seg = call.Overrides?.Segments.FirstOrDefault(s => s.Key == flag && s.IsFlag);
        if (enabled == (seg is not null))
            return Done(out error);
        return EditCopy(workspace, call, seg, enabled ? flag : null, null, out error);
    }

    /// <summary>
    /// Read the widget with every value shown where it is written: a property set from a method parameter
    /// (<c>backgroundColor: face</c>) shows the caller's argument (<c>face: '#FBC02D'</c>), following
    /// <paramref name="chain"/> outward until it reaches a literal. Values computed in code stay as written.
    /// <paramref name="site"/> is where the caller adds this widget when it is the one its method returns,
    /// so overrides sent there (<c>(self counterButton: …) margin: …</c>) show too.
    /// </summary>
    public static bool TryReadTraced(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        IReadOnlyList<LiveWidgetInvocation>? chain,
        LiveWidgetCallSite? site,
        out LiveWidgetSheet sheet,
        out string? error)
    {
        var read = site is not null
            ? TryReadCopy(workspace, className, selector, originIndex, site, out sheet, out error)
            : TryRead(workspace, className, selector, originIndex, out sheet, out error);
        if (!read)
            return false;

        var props = sheet.Properties.Select(p =>
        {
            if (p.IsOverride)
                return p with { WrittenIn = site!.ParentSelector };
            if (p.IsFlag || p.IsLiteral || !IsIdentifier(p.Value))
                return p;
            return TryTrace(workspace, className, selector, p.Value, chain, out var traced)
                ? p with { Value = traced.Value, IsLiteral = true, WrittenIn = traced.Call.Site.ParentSelector, Via = traced.Keyword }
                : p;
        }).ToList();
        sheet = sheet with { Properties = props };
        return true;
    }

    /// <summary>
    /// Set <paramref name="key"/> where its value is written (see <see cref="TryReadTraced"/>): the caller's
    /// argument for a parameter, the call-site override when there is one, otherwise the widget's own method.
    /// </summary>
    public static bool TrySetTraced(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        IReadOnlyList<LiveWidgetInvocation>? chain,
        LiveWidgetCallSite? site,
        string key,
        string? value,
        out string? error)
    {
        key = key.Trim().TrimEnd(':');
        if (!IsIdentifier(key))
        {
            error = $"'{key}' is not a property name.";
            return false;
        }
        if (site is not null && TryLocateCallSite(workspace, site, out var call, out _)
            && call.Overrides?.Segments.Any(s => s.Key == key && !s.IsFlag && !s.IsComplex) == true)
            return TrySetCopy(workspace, site, key, value, out error);

        if (!TryLocate(workspace, className, selector, originIndex, out var leaf, out error))
            return false;
        var seg = leaf.Cascade.Segments.FirstOrDefault(s => s.Key == key && !s.IsFlag && !s.IsComplex);
        var current = seg is null ? "" : leaf.Source[seg.ValueStart..seg.ValueEnd].Trim();
        if (seg is null || LiteralValue.IsMatch(current) || !IsIdentifier(current)
            || !leaf.Method.Parameters.Contains(current, StringComparer.Ordinal))
            return TrySet(workspace, className, selector, originIndex, key, value, out error);

        var expr = NormalizeValue(key, value);
        if (!TryTrace(workspace, className, selector, current, chain, out var traced))
        {
            error = $"{key} comes from the argument {current}, which the caller computes. Open the method to change it.";
            return false;
        }
        if (expr.Length == 0)
        {
            error = $"{key} is passed in as {traced.Keyword} by {traced.Call.Site.ParentSelector}; set a value instead of removing it.";
            return false;
        }
        var s = traced.Call.Located.Source;
        var updated = s[..traced.ArgStart] + expr + s[traced.ArgEnd..];
        return Save(workspace, traced.Call.Located, updated, out error);
    }

    /// <summary>
    /// Replace one <c>self helper: …</c> call where <paramref name="step"/>'s caller adds it with the helper's
    /// widget expression, arguments substituted for parameters. The caller then owns that subtree and its
    /// widgets can be edited on their own; other calls to the helper are untouched. Overrides sent at the call
    /// (<c>(self helper: …) margin: …; yourself</c>) stay. Only helpers whose body is a single <c>^ expression</c>
    /// on the same class are inlined.
    /// </summary>
    public static bool TryInlineCall(SmalltalkWorkspace workspace, LiveWidgetInvocation step, out string? error)
    {
        if (step.MethodClass != step.Site.ParentClass)
        {
            error = $"{step.MethodSelector} is on {step.MethodClass}, not {step.Site.ParentClass}; it cannot be flattened into {step.Site.ParentSelector}.";
            return false;
        }
        if (!TryLocateCallSite(workspace, step.Site, out var call, out error))
            return false;
        var callee = ViewTreeParser.FindInstanceMethod(workspace, step.MethodClass, step.MethodSelector);
        if (callee is null)
        {
            error = $"{step.MethodClass}>>{step.MethodSelector} was not found.";
            return false;
        }
        if (callee.Temporaries.Count > 0 || !TryReturnedExpression(callee.BodySource, out var expression))
        {
            error = $"{step.MethodSelector} does more than return one widget expression; open it to flatten by hand.";
            return false;
        }

        var s = call.Parent.Source;
        int start = call.ReceiverStart, end = call.ReceiverEnd;
        var wrapped = s[start] == '(' && FindClose(s, start) == end - 1;
        var send = wrapped ? s[(start + 1)..(end - 1)] : s[start..end];
        if (!TrySplitSelfSend(send, step.MethodSelector, out var args))
        {
            error = $"{step.Site.ParentSelector} does not call {step.MethodSelector} on self here.";
            return false;
        }
        if (!TrySubstitute(expression, callee.Parameters, args, out var body, out error))
            return false;

        var lineStart = s.LastIndexOf('\n', start) + 1;
        var siteIndent = new string(s[lineStart..start].TakeWhile(char.IsWhiteSpace).ToArray());
        var calleeIndent = callee.RawSource.Contains("\n    ^") ? "    " : "";
        var lines = body.Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i].StartsWith(calleeIndent, StringComparison.Ordinal) ? lines[i][calleeIndent.Length..] : lines[i].TrimStart();
            lines[i] = siteIndent + line;
        }
        var updated = s[..start] + "(" + string.Join("\n", lines) + ")" + s[end..];
        return Save(workspace, call.Parent, updated, out error);
    }

    /// <summary>The expression of a body that is pragmas plus one <c>^ expression</c> statement.</summary>
    private static bool TryReturnedExpression(string body, out string expression)
    {
        expression = "";
        var text = Regex.Replace(body, @"^\s*(<[^>]*>\s*)*", "");
        if (!text.StartsWith('^'))
            return false;
        text = text[1..].Trim();
        if (text.EndsWith('.'))
            text = text[..^1].TrimEnd();
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var before = i;
            if (SkipLiteral(text, ref i)) continue;
            var c = text[before];
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (c == '.' && depth == 0 && !(before > 0 && char.IsDigit(text[before - 1]) && before + 1 < text.Length && char.IsDigit(text[before + 1])))
                return false;
        }
        expression = text;
        return expression.Length > 0;
    }

    /// <summary>Split <c>self a: x b: y</c> into the arguments of <paramref name="selector"/>, in order.</summary>
    private static bool TrySplitSelfSend(string send, string selector, out List<string> args)
    {
        args = new List<string>();
        var m = Regex.Match(send, @"^\s*self\s+");
        if (!m.Success)
            return false;
        var keywords = Regex.Matches(selector, @"[A-Za-z_][A-Za-z0-9_]*:").Select(k => k.Value).ToList();
        if (keywords.Count == 0)
            return send[m.Length..].Trim() == selector;

        var positions = new List<(int KeywordStart, int ArgStart)>();
        var depth = 0;
        for (var i = m.Length; i < send.Length && positions.Count < keywords.Count; i++)
        {
            var before = i;
            if (SkipLiteral(send, ref i)) continue;
            var c = send[before];
            if (c is '(' or '[' or '{') { depth++; continue; }
            if (c is ')' or ']' or '}') { depth--; continue; }
            if (depth != 0 || !(char.IsLetter(c) || c == '_') || (before > 0 && (char.IsLetterOrDigit(send[before - 1]) || send[before - 1] is '_' or '#')))
                continue;
            var kw = keywords[positions.Count];
            if (string.CompareOrdinal(send, before, kw, 0, kw.Length) == 0 && (before + kw.Length >= send.Length || send[before + kw.Length] != '='))
            {
                positions.Add((before, before + kw.Length));
                i = before + kw.Length - 1;
            }
        }
        if (positions.Count != keywords.Count || send[m.Length..positions[0].KeywordStart].Trim().Length > 0)
            return false;
        for (var k = 0; k < positions.Count; k++)
        {
            var argEnd = k + 1 < positions.Count ? positions[k + 1].KeywordStart : send.Length;
            args.Add(send[positions[k].ArgStart..argEnd].Trim());
        }
        return true;
    }

    /// <summary>Replace parameter names in <paramref name="expression"/> with argument expressions.</summary>
    private static bool TrySubstitute(string expression, IReadOnlyList<string> parameters, IReadOnlyList<string> args, out string result, out string? error)
    {
        result = expression;
        error = null;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < parameters.Count && i < args.Count; i++)
            map[parameters[i]] = IsAtomic(args[i]) ? args[i] : "(" + args[i] + ")";
        var sb = new StringBuilder();
        for (var i = 0; i < expression.Length; i++)
        {
            var before = i;
            if (SkipLiteral(expression, ref i))
            {
                sb.Append(expression, before, i - before + 1);
                continue;
            }
            var c = expression[before];
            if (!(char.IsLetter(c) || c == '_'))
            {
                sb.Append(c);
                continue;
            }
            var j = before;
            while (j < expression.Length && (char.IsLetterOrDigit(expression[j]) || expression[j] == '_')) j++;
            var word = expression[before..j];
            var prev = before > 0 ? expression[before - 1] : ' ';
            var isKeyword = j < expression.Length && expression[j] == ':' && (j + 1 >= expression.Length || expression[j + 1] != '=');
            if (prev == ':' && map.ContainsKey(word))
            {
                error = $"A block parameter :{word} has the same name as a parameter; rename it before flattening.";
                return false;
            }
            sb.Append(prev != '#' && !isKeyword && map.TryGetValue(word, out var arg) ? arg : word);
            i = j - 1;
        }
        result = sb.ToString();
        return true;
    }

    private static bool IsAtomic(string expr)
        => LiteralValue.IsMatch(expr) || IsIdentifier(expr) || (expr.StartsWith('(') && FindClose(expr, 0) == expr.Length - 1);

    /// <summary>Source text for a runtime value: <c>'text'</c>, <c>#symbol</c>, <c>12</c>, <c>true</c>.</summary>
    public static string FormatLiteral(object? value) => value switch
    {
        null => "nil",
        bool b => b ? "true" : "false",
        StSymbol sym => "#" + sym.Name,
        string s => DesignerWidgetCatalog.FormatSmalltalkString(s),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    /// <summary>
    /// Change <paramref name="key"/> in the <c>styles</c> rule whose selector is <paramref name="rule"/>
    /// (<c>rule: 'Card RaisedButton' set: #{ #fontSize -&gt; 22 }</c>). Every widget the rule matches changes.
    /// </summary>
    public static bool TrySetStyleRule(SmalltalkWorkspace workspace, string className, string rule, string key, string? value, out string? error)
    {
        var expr = NormalizeValue(key, value);
        if (expr.Length == 0)
        {
            error = $"{key} comes from the style '{rule}'. Remove it there, or set a value.";
            return false;
        }
        workspace.TryReloadIfSourcesChanged();
        var method = ViewTreeParser.FindInstanceMethod(workspace, className, "styles");
        if (method is null || string.IsNullOrEmpty(method.FilePath) || !File.Exists(method.FilePath))
        {
            error = $"{className}>>styles was not found in a saved .st file.";
            return false;
        }
        var s = method.RawSource;
        foreach (Match m in Regex.Matches(s, @"rule:\s*'((?:[^']|'')*)'\s*set:\s*#\{"))
        {
            var selectors = m.Groups[1].Value.Replace("''", "'").Split(',', StringSplitOptions.TrimEntries);
            if (!selectors.Contains(rule.Trim(), StringComparer.Ordinal))
                continue;
            var open = m.Index + m.Length - 1;
            var close = FindClose(s, open);
            if (close < 0)
                break;
            var entry = new Regex(@"#" + Regex.Escape(key) + @"\s*->\s*").Match(s, open, close - open);
            if (!entry.Success)
                break;
            var valueStart = entry.Index + entry.Length;
            var valueEnd = FindArgumentEnd(s, valueStart);
            if (valueEnd < 0 || valueEnd > close)
                break;
            var updated = s[..valueStart] + expr + s[valueEnd..];
            return TryWrite(() => workspace.SaveMethodSource(method, updated, rebuildTargets: false), out error);
        }
        error = $"Could not find #{key} in the style '{rule}' in {className}>>styles.";
        return false;
    }

    /// <summary>The caller's literal argument that a parameter of a widget-building method came from.</summary>
    private sealed record TracedValue(string Value, string Keyword, TracedCall Call, int ArgStart, int ArgEnd);

    private sealed record TracedCall(LiveWidgetCallSite Site, Located Located);

    /// <summary>
    /// Follow <paramref name="parameter"/> of <paramref name="selector"/> to the argument its caller passes,
    /// repeating while that argument is itself a parameter, until a literal. False for computed values or
    /// when <paramref name="chain"/> does not say which caller drew this copy.
    /// </summary>
    private static bool TryTrace(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        string parameter,
        IReadOnlyList<LiveWidgetInvocation>? chain,
        out TracedValue traced)
    {
        traced = null!;
        if (chain is null)
            return false;
        var currentClass = className;
        var currentSelector = selector;
        var currentParameter = parameter;
        for (var k = chain.Count - 1; k >= 0; k--)
        {
            var step = chain[k];
            if (step.MethodClass != currentClass || step.MethodSelector != currentSelector)
                return false;
            var method = ViewTreeParser.FindInstanceMethod(workspace, currentClass, currentSelector);
            if (method is null || KeywordForParameter(method, currentParameter) is not { } keyword)
                return false;
            if (!TryLocateCallSite(workspace, step.Site, out var call, out _))
                return false;

            var s = call.Parent.Source;
            var send = s[call.ReceiverStart..call.ReceiverEnd];
            if (!Regex.IsMatch(send, @"\bself\s+" + Regex.Escape(FirstKeyword(currentSelector)) + @"(?![A-Za-z0-9_])")
                || !TryFindKeywordArg(send, keyword, out var argStart, out var argEnd))
                return false;
            var arg = send[argStart..argEnd].Trim();
            if (LiteralValue.IsMatch(arg))
            {
                traced = new TracedValue(arg, keyword, new TracedCall(step.Site, call.Parent),
                    call.ReceiverStart + argStart, call.ReceiverStart + argEnd);
                return true;
            }
            if (!IsIdentifier(arg) || !call.Parent.Method.Parameters.Contains(arg, StringComparer.Ordinal))
                return false;
            currentClass = step.Site.ParentClass;
            currentSelector = step.Site.ParentSelector;
            currentParameter = arg;
        }
        return false;
    }

    /// <summary>
    /// Edit one on-screen copy by threading <paramref name="key"/> as a method argument from the unique
    /// caller down to the widget (the same pattern as <c>face:</c> / <c>radius:</c>), instead of copying methods.
    /// <paramref name="chain"/> runs from the outermost call (whose caller is drawn once) inward.
    /// <paramref name="newLeafSelector"/> is the innermost method after any new keyword was appended.
    /// </summary>
    public static bool TrySpecializeProperty(
        SmalltalkWorkspace workspace,
        IReadOnlyList<LiveWidgetInvocation> chain,
        int leafOriginIndex,
        string key,
        string? value,
        out string newLeafSelector,
        out string? error)
    {
        newLeafSelector = "";
        error = null;
        key = key.Trim().TrimEnd(':');
        if (chain.Count == 0)
        {
            error = "No call chain to specialize.";
            return false;
        }
        if (!IsIdentifier(key))
        {
            error = $"'{key}' is not a property name.";
            return false;
        }

        var expr = NormalizeValue(key, value);
        if (expr.Length == 0)
        {
            error = "Clearing a shared property on one copy is not supported yet; edit all copies, or set a value.";
            return false;
        }

        var leafStep = chain[^1];
        if (!TryLocate(workspace, leafStep.MethodClass, leafStep.MethodSelector, leafOriginIndex, out var leaf, out error))
            return false;

        var seg = leaf.Cascade.Segments.FirstOrDefault(s => s.Key == key && !s.IsFlag && !s.IsComplex);
        var keyword = key + ":";
        // Always thread a parameter named after this property. Reusing another parameter (e.g.
        // backgroundColor: face) would change every sibling that shares that argument.
        string paramName;
        string defaultExpr;
        string? otherValueFromKeyword = null;
        var leafSource = leaf.Source;
        var alreadyThreaded = MethodHasKeyword(leaf.Method.Selector, keyword)
            && seg is not null
            && IsIdentifier(leafSource[seg.ValueStart..seg.ValueEnd].Trim())
            && leaf.Method.Parameters.Contains(leafSource[seg.ValueStart..seg.ValueEnd].Trim(), StringComparer.Ordinal)
            && KeywordForParameter(leaf.Method, leafSource[seg.ValueStart..seg.ValueEnd].Trim()) == keyword;

        if (alreadyThreaded)
        {
            paramName = leafSource[seg!.ValueStart..seg.ValueEnd].Trim();
            defaultExpr = "nil";
        }
        else if (seg is not null)
        {
            var current = leafSource[seg.ValueStart..seg.ValueEnd].Trim();
            paramName = UnusedParameterName(leaf.Method, key);
            defaultExpr = current.Length == 0 ? "nil" : current;
            // When the old value was another parameter (backgroundColor: face), sibling calls keep
            // that look by copying their face: argument into the new backgroundColor: argument.
            if (IsIdentifier(current) && leaf.Method.Parameters.Contains(current, StringComparer.Ordinal))
                otherValueFromKeyword = KeywordForParameter(leaf.Method, current);
            leafSource = leafSource[..seg.ValueStart] + " " + paramName + leafSource[seg.ValueEnd..];
        }
        else
        {
            paramName = UnusedParameterName(leaf.Method, key);
            defaultExpr = "nil";
            leafSource = InsertSegment(leafSource, leaf.Cascade, $"{key}: {paramName}");
        }

        var selectors = chain.Select(c => c.MethodSelector).ToList();
        if (!MethodHasKeyword(selectors[^1], keyword))
        {
            if (!TryAppendKeyword(leafSource, keyword, paramName, out leafSource, out var newSel, out error))
                return false;
            selectors[^1] = newSel;
        }

        var updates = new Dictionary<string, (MethodNode Method, string Source)>(StringComparer.Ordinal);
        updates[UpdateKey(leaf.Method)] = (leaf.Method, leafSource);
        newLeafSelector = selectors[^1];

        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var site = chain[i].Site;
            if (!TryLocateCallSite(workspace, site, out var call, out error))
                return false;

            var parentKey = UpdateKey(call.Parent.Method);
            var parentSource = updates.TryGetValue(parentKey, out var existing) ? existing.Source : call.Parent.Source;
            if (updates.ContainsKey(parentKey))
            {
                if (!TryLocateCallSiteOnSource(call.Parent.Method, parentSource, site, out call, out error))
                    return false;
            }

            // Copy face:/etc. only at the leaf's direct caller. On outer callers (view: → card:),
            // face: means something else (card color) — use the leaf call's own face: literal instead.
            var copyFrom = i == chain.Count - 1 ? otherValueFromKeyword : null;
            var other = OuterOtherValue(defaultExpr, otherValueFromKeyword, chain, workspace) is { } outer
                && i == 0 ? outer
                : IsIdentifier(defaultExpr) ? "nil" : defaultExpr;
            if (!TrySetKeywordOnMatchingSends(
                    parentSource,
                    FirstKeyword(selectors[i]),
                    keyword,
                    specializedReceiverStart: call.ReceiverStart,
                    specializedReceiverEnd: call.ReceiverEnd,
                    specializedValue: i == 0 ? expr : paramName,
                    otherValue: other,
                    otherValueFromKeyword: copyFrom,
                    out parentSource,
                    out error))
                return false;

            if (i > 0 && !MethodHasKeyword(selectors[i - 1], keyword))
            {
                if (!TryAppendKeyword(parentSource, keyword, paramName, out parentSource, out var parentSel, out error))
                    return false;
                selectors[i - 1] = parentSel;
            }

            updates[parentKey] = (call.Parent.Method, parentSource);
        }

        return TryWrite(() => workspace.SaveMethodSources(updates.Values.ToList(), rebuildTargets: false), out error);
    }

    private static string UpdateKey(MethodNode method) => method.FilePath + "@" + method.StartOffset;

    /// <summary>
    /// Literal other copies should keep at the unique caller: the specialized leaf call's value for
    /// <paramref name="fromKeyword"/> (e.g. the button's own <c>face: '#FBC02D'</c>), not an outer
    /// method's same-named keyword (card <c>face:</c> is the card color).
    /// </summary>
    private static string? OuterOtherValue(
        string defaultExpr,
        string? fromKeyword,
        IReadOnlyList<LiveWidgetInvocation> chain,
        SmalltalkWorkspace workspace)
    {
        if (fromKeyword is null || !IsIdentifier(defaultExpr))
            return IsIdentifier(defaultExpr) ? "nil" : defaultExpr;
        if (!TryLocateCallSite(workspace, chain[^1].Site, out var call, out _))
            return "nil";
        var send = call.Parent.Source[call.ReceiverStart..call.ReceiverEnd];
        if (TryFindKeywordArg(send, fromKeyword, out var start, out var end))
            return send[start..end].Trim();
        return "nil";
    }

    /// <summary>
    /// Give one on-screen copy its own methods so it can be edited alone. Prefer
    /// <see cref="TrySpecializeProperty"/> for ordinary properties; this remains for flags and fallbacks.
    /// </summary>
    public static bool TryDetach(
        SmalltalkWorkspace workspace,
        IReadOnlyList<LiveWidgetInvocation> chain,
        out string newSelector,
        out string? error)
    {
        newSelector = "";
        error = null;
        string? parentCopy = null;
        foreach (var step in chain)
        {
            var site = parentCopy is null ? step.Site : step.Site with { ParentSelector = parentCopy };
            if (!TryLocateCallSite(workspace, site, out var call, out error))
                return false;
            var method = ViewTreeParser.FindInstanceMethod(workspace, step.MethodClass, step.MethodSelector);
            if (method is null || string.IsNullOrEmpty(method.FilePath) || !File.Exists(method.FilePath))
            {
                error = $"{step.MethodClass}>>{step.MethodSelector} was not found in a saved .st file.";
                return false;
            }

            var firstKeyword = FirstKeyword(step.MethodSelector);
            var copySelector = UnusedSelector(workspace, step.MethodClass, step.MethodSelector);
            var copyKeyword = FirstKeyword(copySelector);

            var s = call.Parent.Source;
            var receiver = s[call.ReceiverStart..call.ReceiverEnd];
            var send = Regex.Match(receiver, @"\bself\s+(" + Regex.Escape(firstKeyword) + @")(?![A-Za-z0-9_])");
            if (!send.Success)
            {
                error = $"{site.ParentSelector} does not call {step.MethodSelector} on self here; edit all copies instead.";
                return false;
            }
            int at = call.ReceiverStart + send.Groups[1].Index;
            var repointed = s[..at] + copyKeyword + s[(at + firstKeyword.Length)..];

            var fileText = File.ReadAllText(method.FilePath);
            var original = fileText[method.StartOffset..method.EndOffset];
            var header = Regex.Match(original, @">>\s*(" + Regex.Escape(firstKeyword) + @")(?![A-Za-z0-9_])");
            if (!header.Success)
            {
                error = $"Could not read the header of {step.MethodSelector}.";
                return false;
            }
            var copy = original[..header.Groups[1].Index] + copyKeyword + original[(header.Groups[1].Index + firstKeyword.Length)..];

            if (!TryWrite(() => workspace.SaveMethodSources(
                    [(call.Parent.Method, repointed), (method, original + "\n\n" + copy)],
                    rebuildTargets: false), out error))
                return false;
            parentCopy = copySelector;
            newSelector = copySelector;
        }
        return true;
    }

    /// <summary><c>counterCard:</c> for <c>counterCard:increment:</c>; the whole selector for unary ones.</summary>
    private static string FirstKeyword(string selector)
    {
        var colon = selector.IndexOf(':');
        return colon < 0 ? selector : selector[..(colon + 1)];
    }

    private static bool MethodHasKeyword(string selector, string keyword)
        => Regex.IsMatch(selector, "(?:^|:)" + Regex.Escape(keyword.TrimEnd(':')) + ":");

    private static string? KeywordForParameter(MethodNode method, string parameter)
    {
        var keywords = Regex.Matches(method.Selector, @"[A-Za-z_][A-Za-z0-9_]*:")
            .Select(m => m.Value).ToList();
        var index = method.Parameters.FindIndex(p => p == parameter);
        return index >= 0 && index < keywords.Count ? keywords[index] : null;
    }

    private static string UnusedParameterName(MethodNode method, string key)
    {
        if (!method.Parameters.Contains(key, StringComparer.Ordinal))
            return key;
        for (var n = 2; ; n++)
        {
            var candidate = key + n;
            if (!method.Parameters.Contains(candidate, StringComparer.Ordinal))
                return candidate;
        }
    }

    /// <summary>Append <c>keyword param</c> to the method header before <c>[</c>.</summary>
    private static bool TryAppendKeyword(string methodSource, string keyword, string paramName, out string updated, out string newSelector, out string? error)
    {
        updated = methodSource;
        newSelector = "";
        var header = Regex.Match(methodSource, @">>\s*([^\[\r\n]+?)\s*\[");
        if (!header.Success)
        {
            error = "Could not read the method header.";
            return false;
        }
        var oldHeader = header.Groups[1].Value.TrimEnd();
        var newHeader = oldHeader + " " + keyword + " " + paramName;
        updated = methodSource[..header.Groups[1].Index] + newHeader + methodSource[(header.Groups[1].Index + header.Groups[1].Length)..];
        newSelector = string.Concat(Regex.Matches(newHeader, @"[A-Za-z_][A-Za-z0-9_]*:").Select(m => m.Value));
        if (newSelector.Length == 0)
            newSelector = newHeader.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        error = null;
        return true;
    }

    /// <summary>Existing argument for <paramref name="keyword"/> at a non-specialized caller, or <paramref name="fallback"/>.</summary>
    private static string DefaultArgumentAtCallers(
        SmalltalkWorkspace workspace,
        IReadOnlyList<LiveWidgetInvocation> chain,
        string keyword,
        string fallback)
    {
        var site = chain[^1].Site;
        if (!TryLocateCallSite(workspace, site, out var call, out _))
            return fallback;
        var s = call.Parent.Source;
        var receiver = s[call.ReceiverStart..call.ReceiverEnd];
        if (TryFindKeywordArg(receiver, keyword, out var start, out var end))
        {
            var value = receiver[start..end].Trim();
            if (value.Length > 0)
                return value;
        }
        return fallback;
    }

    private static bool TryLocateCallSiteOnSource(MethodNode method, string source, LiveWidgetCallSite site, out CallSite call, out string? error)
    {
        call = null!;
        var bodyStart = source.IndexOf('[');
        var occurrences = FindWidgetNews(source, Math.Max(0, bodyStart + 1));
        if (site.ParentIndex < 0 || site.ParentIndex >= occurrences.Count)
        {
            error = $"No widget #{site.ParentIndex} in {site.ParentSelector}.";
            return false;
        }
        var cascade = ParseCascade(source, occurrences[site.ParentIndex].NewEnd);
        var parent = new Located(method, source, occurrences[site.ParentIndex].Kind, cascade);
        var adds = cascade.Segments.Where(x => x.Key == "add" && !x.IsFlag && !x.IsComplex).ToList();
        if (adds.Count != site.ChildCount || site.ChildPosition < 0 || site.ChildPosition >= adds.Count)
        {
            error = $"{site.ParentSelector} adds its children in a loop or a branch; edit all copies instead.";
            return false;
        }
        var add = adds[site.ChildPosition];
        int vs = add.ValueStart, ve = add.ValueEnd;
        while (vs < ve && char.IsWhiteSpace(source[vs])) vs++;
        while (ve > vs && char.IsWhiteSpace(source[ve - 1])) ve--;
        int recvStart = vs, recvEnd = ve;
        Cascade? overrides = null;
        if (source[vs] == '(' && FindClose(source, vs) == ve - 1)
        {
            int i = vs + 1;
            while (i < ve - 1 && char.IsWhiteSpace(source[i])) i++;
            int r = source[i] == '(' ? FindClose(source, i) : -1;
            if (r > i && r < ve - 1 && source[(r + 1)..(ve - 1)].Trim().Length > 0)
            {
                recvStart = i;
                recvEnd = r + 1;
                overrides = ParseCascade(source, r + 1);
            }
        }
        call = new CallSite(parent, vs, ve, recvStart, recvEnd, overrides);
        error = null;
        return true;
    }

    /// <summary>
    /// On every <c>self firstKeyword:…</c> send in <paramref name="source"/>, set <paramref name="keyword"/>
    /// to <paramref name="specializedValue"/> when the receiver spans the specialized call, otherwise to
    /// <paramref name="otherValue"/>.
    /// </summary>
    private static bool TrySetKeywordOnMatchingSends(
        string source,
        string firstKeyword,
        string keyword,
        int specializedReceiverStart,
        int specializedReceiverEnd,
        string specializedValue,
        string otherValue,
        string? otherValueFromKeyword,
        out string updated,
        out string? error)
    {
        updated = source;
        error = null;
        var pattern = @"\bself\s+" + Regex.Escape(firstKeyword) + @"(?![A-Za-z0-9_])";
        var matches = Regex.Matches(source, pattern);
        if (matches.Count == 0)
        {
            error = $"No self {firstKeyword} send found to attach {keyword}.";
            return false;
        }

        // Edit from the end so earlier offsets stay valid.
        for (var m = matches.Count - 1; m >= 0; m--)
        {
            var match = matches[m];
            var sendStart = match.Index;
            var sendEnd = FindKeywordSendEnd(updated, match.Index + match.Length);
            if (sendEnd < 0)
            {
                error = $"Could not parse the arguments of {firstKeyword}.";
                return false;
            }

            var overlapsSpecialized = sendStart < specializedReceiverEnd && sendEnd > specializedReceiverStart;
            var send = updated[sendStart..sendEnd];
            string value;
            if (overlapsSpecialized)
            {
                value = specializedValue;
            }
            else if (otherValueFromKeyword is not null
                     && TryFindKeywordArg(send, otherValueFromKeyword, out var fromStart, out var fromEnd))
            {
                value = send[fromStart..fromEnd].Trim();
            }
            else
            {
                value = otherValue;
            }

            if (TryFindKeywordArg(send, keyword, out var argStart, out var argEnd))
            {
                updated = updated[..(sendStart + argStart)] + " " + value + updated[(sendStart + argEnd)..];
            }
            else
            {
                var insertAt = sendEnd;
                updated = updated[..insertAt] + " " + keyword + " " + value + updated[insertAt..];
            }
        }
        return true;
    }

    /// <summary>Index just past the last argument of a keyword send that starts after <c>self firstKeyword</c>.</summary>
    private static int FindKeywordSendEnd(string s, int afterFirstKeyword)
    {
        int i = afterFirstKeyword;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        // Skip the first argument, then any further "keyword: arg" pairs.
        while (i < s.Length)
        {
            var argEnd = FindArgumentEnd(s, i);
            if (argEnd < 0) return -1;
            i = argEnd;
            int j = i;
            while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
            if (j >= s.Length) return i;
            // Next keyword?
            int k = j;
            while (k < s.Length && (char.IsLetterOrDigit(s[k]) || s[k] == '_')) k++;
            if (k < s.Length && s[k] == ':' && (k + 1 >= s.Length || s[k + 1] != '='))
            {
                i = k + 1;
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                continue;
            }
            return i;
        }
        return i;
    }

    private static int FindArgumentEnd(string s, int start)
    {
        if (start >= s.Length) return -1;
        if (s[start] is '(' or '[' or '{')
        {
            var close = FindClose(s, start);
            return close < 0 ? -1 : close + 1;
        }
        if (s[start] == '\'')
        {
            int i = start + 1;
            while (i < s.Length)
            {
                if (s[i] != '\'') { i++; continue; }
                if (i + 1 < s.Length && s[i + 1] == '\'') { i += 2; continue; }
                return i + 1;
            }
            return -1;
        }
        if (s[start] == '#')
        {
            int i = start + 1;
            if (i < s.Length && s[i] == '(')
            {
                var close = FindClose(s, i);
                return close < 0 ? -1 : close + 1;
            }
            if (i < s.Length && s[i] == '{')
            {
                var close = FindClose(s, i);
                return close < 0 ? -1 : close + 1;
            }
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            return i;
        }
        // Number or identifier / unary chain.
        int j = start;
        if (s[j] == '-') j++;
        if (j < s.Length && char.IsDigit(s[j]))
        {
            while (j < s.Length && (char.IsDigit(s[j]) || s[j] == '.')) j++;
            return j;
        }
        while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
        return j > start ? j : -1;
    }

    /// <summary>Relative start/end of the argument of <paramref name="keyword"/> inside a <c>self …</c> send.</summary>
    private static bool TryFindKeywordArg(string send, string keyword, out int start, out int end)
    {
        start = 0;
        end = 0;
        var kw = keyword.TrimEnd(':') + ":";
        var match = Regex.Match(send, @"(?<![A-Za-z0-9_])" + Regex.Escape(kw) + @"\s*");
        if (!match.Success) return false;
        start = match.Index + match.Length;
        end = FindArgumentEnd(send, start);
        return end > start;
    }

    /// <summary><c>counterCard2:increment:</c>, or the next number that the class does not use yet.</summary>
    private static string UnusedSelector(SmalltalkWorkspace workspace, string className, string selector)
    {
        var first = FirstKeyword(selector);
        var rest = selector[first.Length..];
        var stem = first.TrimEnd(':').TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        var colon = first.EndsWith(':') ? ":" : "";
        for (int n = 2; ; n++)
        {
            var candidate = $"{stem}{n}{colon}{rest}";
            if (ViewTreeParser.FindInstanceMethod(workspace, className, candidate) is null)
                return candidate;
        }
    }

    /// <summary>
    /// Replace <paramref name="seg"/>'s value with <paramref name="newValue"/>, remove it (<paramref name="message"/> null),
    /// or insert <paramref name="message"/> when there is no segment yet.
    /// </summary>
    private static bool EditCopy(SmalltalkWorkspace workspace, CallSite call, Segment? seg, string? message, string? newValue, out string? error)
    {
        var s = call.Parent.Source;
        string updated;
        if (seg is not null && message is not null && newValue is not null)
        {
            updated = s[..seg.ValueStart] + " " + newValue + s[seg.ValueEnd..];
        }
        else if (seg is not null && message is null)
        {
            var remaining = call.Overrides!.Segments.Count(x => x != seg && x.Key != "yourself");
            updated = remaining == 0
                ? s[..call.ValueStart] + s[call.ReceiverStart..call.ReceiverEnd] + s[call.ValueEnd..]
                : RemoveSegment(s, call.Overrides, seg);
        }
        else if (message is null)
        {
            return Done(out error);
        }
        else if (call.Overrides is not null)
        {
            updated = InsertSegment(s, call.Overrides, message);
        }
        else
        {
            var receiver = s[call.ReceiverStart..call.ReceiverEnd];
            if (!receiver.StartsWith('('))
                receiver = "(" + receiver + ")";
            updated = s[..call.ValueStart] + "(" + receiver + " " + message + "; yourself)" + s[call.ValueEnd..];
        }
        return Save(workspace, call.Parent, updated, out error);
    }

    private static List<LiveWidgetProperty> ReadProperties(string source, Cascade? cascade)
    {
        var props = new List<LiveWidgetProperty>();
        if (cascade is null)
            return props;
        foreach (var seg in cascade.Segments)
        {
            if (seg.Key is null || StructuralKeys.Contains(seg.Key) || seg.IsComplex)
                continue;
            var value = seg.IsFlag ? "" : source[seg.ValueStart..seg.ValueEnd].Trim();
            if (!seg.IsFlag && value.StartsWith('['))
                continue;
            props.Add(new LiveWidgetProperty(seg.Key, value, seg.IsFlag, seg.IsFlag || LiteralValue.IsMatch(value)));
        }
        return props;
    }

    public static IReadOnlyList<LiveWidgetOption> OptionsFor(string kind)
    {
        var result = new List<LiveWidgetOption>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        for (var current = kind; current is not null && visited.Add(current); current = BuiltInClassCatalog.GetSuperclassName(current))
        {
            if (!BuiltInClassCatalog.TryGet(current, out var spec))
                break;
            foreach (var m in spec.Methods)
            {
                if (m.IsClassSide || !SheetProtocols.Contains(m.Protocol ?? ""))
                    continue;
                var body = m.BodySource ?? "";
                var isProp = body.Contains("<primitive: #widgetProp>", StringComparison.Ordinal);
                var isFlag = body.Contains("<primitive: #widgetFlag>", StringComparison.Ordinal);
                if (!isProp && !isFlag)
                    continue;
                var parts = m.Selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 1 || (isProp && !m.Selector.EndsWith(':')))
                    continue;
                var key = parts[0];
                if (StructuralKeys.Contains(key) || !seen.Add(key))
                    continue;
                result.Add(new LiveWidgetOption(key, isFlag, m.Protocol ?? "", Summary(body)));
            }
        }
        return result.OrderBy(o => o.Key, StringComparer.Ordinal).ToList();
    }

    public static bool IsColorKey(string key)
        => key.EndsWith("Color", StringComparison.Ordinal) || key == "color";

    /// <summary>
    /// The color a literal value names: <c>'#RRGGBB'</c>, <c>#RRGGBB</c>, or a color symbol such as <c>#white</c>.
    /// Returns null for expressions.
    /// </summary>
    public static string? LiteralColorText(string value)
    {
        var v = value.Trim();
        if (v.Length >= 2 && v[0] == '\'' && v[^1] == '\'')
            v = v[1..^1].Replace("''", "'");
        else if (v.StartsWith('#') && !HexColor.IsMatch(v))
            v = v[1..];
        return v.Length == 0 || v.Contains(' ') ? null : v;
    }

    /// <summary>Quote plain text and hex colors; pass expressions through.</summary>
    public static string NormalizeValue(string key, string? raw)
    {
        var v = (raw ?? "").Trim();
        if (v.Length == 0)
            return "";
        if (IsColorKey(key) && HexColor.IsMatch(v))
            return DesignerWidgetCatalog.FormatSmalltalkString(v);
        if (TextKeys.Contains(key) && !LooksLikeExpression(v))
            return DesignerWidgetCatalog.FormatSmalltalkString(v);
        return v;
    }

    /// <summary>Text fields take plain words; wrap an expression in parentheses to keep it code.</summary>
    private static bool LooksLikeExpression(string v)
        => v.StartsWith('\'') || v.StartsWith('(') || v.StartsWith('#') || v.StartsWith('[');

    private static string Summary(string body)
    {
        var start = body.IndexOf('"');
        if (start < 0) return "";
        var end = body.IndexOf('"', start + 1);
        return end > start ? body[(start + 1)..end] : "";
    }

    private static bool Done(out string? error)
    {
        error = null;
        return true;
    }

    private static bool Save(SmalltalkWorkspace workspace, Located located, string updatedMethod, out string? error)
    {
        if (string.Equals(updatedMethod, located.Source, StringComparison.Ordinal))
            return Done(out error);
        return TryWrite(() => workspace.SaveMethodSource(located.Method, updatedMethod, rebuildTargets: false), out error);
    }

    /// <summary>The workspace refuses writes over text that changed since it was read; report that, don't throw.</summary>
    private static bool TryWrite(Action write, out string? error)
    {
        try
        {
            write();
            return Done(out error);
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool IsIdentifier(string s)
        => s.Length > 0 && (char.IsLetter(s[0]) || s[0] == '_') && s.All(c => char.IsLetterOrDigit(c) || c == '_');

    // ---- locating the widget in source -------------------------------------------------

    private sealed record Located(MethodNode Method, string Source, string Kind, Cascade Cascade);

    private sealed class Segment
    {
        public int Start;      // first non-space char of the message
        public int End;        // exclusive, before the separating ';' or terminator
        public string? Key;
        public bool IsFlag;
        public bool IsComplex;
        public int ValueStart; // right after "key:"
        public int ValueEnd;
    }

    private sealed class Cascade
    {
        public int NewEnd;     // index right after "new"
        public int End;        // exclusive end of the whole cascade
        public List<Segment> Segments = new();
        public List<int> Semicolons = new();
    }

    private static bool TryLocate(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        out Located located,
        out string? error)
    {
        located = null!;
        // Offsets come from the last parse; an edit saved from another editor moves them.
        workspace.TryReloadIfSourcesChanged();
        var method = ViewTreeParser.FindInstanceMethod(workspace, className, selector);
        if (method is null || string.IsNullOrEmpty(method.FilePath) || !File.Exists(method.FilePath))
        {
            error = $"{className}>>{selector} was not found in a saved .st file.";
            return false;
        }

        var fileText = File.ReadAllText(method.FilePath);
        if (method.StartOffset < 0 || method.EndOffset > fileText.Length || method.EndOffset <= method.StartOffset
            || !string.Equals(fileText[method.StartOffset..method.EndOffset], method.RawSource, StringComparison.Ordinal))
        {
            error = $"{className}>>{selector} changed on disk. Reload and try again.";
            return false;
        }
        var source = fileText[method.StartOffset..method.EndOffset];
        var bodyStart = source.IndexOf('[');
        var occurrences = FindWidgetNews(source, Math.Max(0, bodyStart + 1));

        int ordinal;
        var parsed = ViewTreeParser.ParseBody(method.BodySource);
        if (parsed.Success && parsed.Root is not null)
        {
            ViewTreeParser.AssignOrigins(parsed.Root, selector, 0);
            var target = ViewTreeParser.FindByOrigin(parsed.Root, selector, originIndex);
            if (target is null)
            {
                error = $"No widget #{originIndex} in {selector}.";
                return false;
            }
            var ordered = new List<DesignerWidgetNode>();
            CollectTextOrder(parsed.Root, ordered);
            ordinal = ordered.IndexOf(target);
            if (ordinal < 0 || occurrences.Count != ordered.Count || occurrences[ordinal].Kind != target.Kind)
            {
                error = $"{selector} builds widgets outside its returned tree; edit it in the browser.";
                return false;
            }
        }
        else if (!HasBranchesOrLoops(source, Math.Max(0, bodyStart + 1)))
        {
            // Straight-line code creates widgets in the order they are written.
            ordinal = originIndex;
            if (ordinal < 0 || ordinal >= occurrences.Count)
            {
                error = $"No widget #{originIndex} in {selector}.";
                return false;
            }
        }
        else
        {
            error = parsed.Error ?? $"Could not read the widgets in {selector}.";
            return false;
        }

        var cascade = ParseCascade(source, occurrences[ordinal].NewEnd);
        located = new Located(method, source, occurrences[ordinal].Kind, cascade);
        error = null;
        return true;
    }

    /// <summary>
    /// The <c>add:</c> argument that produces one copy. <see cref="ReceiverStart"/>..<see cref="ReceiverEnd"/> is the
    /// expression that builds the widget; <see cref="Overrides"/> is the cascade sent to it there, if any.
    /// </summary>
    private sealed record CallSite(Located Parent, int ValueStart, int ValueEnd, int ReceiverStart, int ReceiverEnd, Cascade? Overrides);

    private static bool TryLocateCallSite(SmalltalkWorkspace workspace, LiveWidgetCallSite site, out CallSite call, out string? error)
    {
        call = null!;
        if (!TryLocate(workspace, site.ParentClass, site.ParentSelector, site.ParentIndex, out var parent, out error))
            return false;
        var adds = parent.Cascade.Segments.Where(x => x.Key == "add" && !x.IsFlag && !x.IsComplex).ToList();
        if (adds.Count != site.ChildCount || site.ChildPosition < 0 || site.ChildPosition >= adds.Count)
        {
            error = $"{site.ParentSelector} adds its children in a loop or a branch; edit all copies instead.";
            return false;
        }

        var s = parent.Source;
        var add = adds[site.ChildPosition];
        int vs = add.ValueStart, ve = add.ValueEnd;
        while (vs < ve && char.IsWhiteSpace(s[vs])) vs++;
        while (ve > vs && char.IsWhiteSpace(s[ve - 1])) ve--;

        int recvStart = vs, recvEnd = ve;
        Cascade? overrides = null;
        if (s[vs] == '(' && FindClose(s, vs) == ve - 1)
        {
            int i = vs + 1;
            while (i < ve - 1 && char.IsWhiteSpace(s[i])) i++;
            int r = s[i] == '(' ? FindClose(s, i) : -1;
            if (r > i && r < ve - 1 && s[(r + 1)..(ve - 1)].Trim().Length > 0)
            {
                // "((self helper: …) key: value; yourself)"
                recvStart = i;
                recvEnd = r + 1;
                overrides = ParseCascade(s, r + 1);
            }
        }
        call = new CallSite(parent, vs, ve, recvStart, recvEnd, overrides);
        error = null;
        return true;
    }

    /// <summary>Index of the bracket that closes the one at <paramref name="open"/>, or -1.</summary>
    private static int FindClose(string s, int open)
    {
        int depth = 0;
        for (int i = open; i < s.Length; i++)
        {
            int before = i;
            if (SkipLiteral(s, ref i)) continue;
            char c = s[before];
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}' && --depth == 0) return i;
        }
        return -1;
    }

    private static readonly string[] BranchSelectors =
    {
        "match:", "ifTrue:", "ifFalse:", "ifNil:", "ifNotNil:", "do:", "collect:", "select:", "reject:",
        "inject:", "timesRepeat:", "to:", "whileTrue:", "whileFalse:", "with:collect:", "doWithIndex:", "keysAndValuesDo:"
    };

    private static bool HasBranchesOrLoops(string s, int from)
    {
        var code = new StringBuilder();
        for (int i = from; i < s.Length; i++)
        {
            int before = i;
            if (SkipLiteral(s, ref i)) { code.Append(' '); continue; }
            code.Append(s[before]);
        }
        var text = code.ToString();
        return BranchSelectors.Any(sel => Regex.IsMatch(text, @"(?<![A-Za-z0-9_])" + Regex.Escape(sel)));
    }

    /// <summary>Every widget node in source order, including all <c>match:</c> arms.</summary>
    private static void CollectTextOrder(DesignerWidgetNode node, List<DesignerWidgetNode> into)
    {
        if (node.IsMethodLink)
            return;
        if (!node.IsScreenMatch)
            into.Add(node);
        foreach (var child in node.Children)
            CollectTextOrder(child, into);
    }

    private static List<(string Kind, int NewEnd)> FindWidgetNews(string s, int from)
    {
        var found = new List<(string, int)>();
        for (int i = from; i < s.Length; i++)
        {
            if (SkipLiteral(s, ref i))
                continue;
            if (!char.IsUpper(s[i]) || (i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '#' || s[i - 1] == '_')))
                continue;
            int j = i;
            while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
            var name = s[i..j];
            int k = j;
            while (k < s.Length && char.IsWhiteSpace(s[k])) k++;
            if (k + 3 <= s.Length && s.AsSpan(k, 3).SequenceEqual("new") &&
                (k + 3 == s.Length || !(char.IsLetterOrDigit(s[k + 3]) || s[k + 3] == '_' || s[k + 3] == ':')) &&
                DesignerWidgetCatalog.IsKnownWidgetKind(name))
            {
                found.Add((name, k + 3));
                i = k + 2;
                continue;
            }
            i = j - 1;
        }
        return found;
    }

    /// <summary>Advance past a string, comment, or character literal starting at <paramref name="i"/>.</summary>
    private static bool SkipLiteral(string s, ref int i)
    {
        char c = s[i];
        if (c == '\'')
        {
            for (i++; i < s.Length; i++)
            {
                if (s[i] != '\'') continue;
                if (i + 1 < s.Length && s[i + 1] == '\'') { i++; continue; }
                break;
            }
            return true;
        }
        if (c == '"')
        {
            var end = s.IndexOf('"', i + 1);
            i = end < 0 ? s.Length : end;
            return true;
        }
        if (c == '$' && i + 1 < s.Length)
        {
            i++;
            return true;
        }
        return false;
    }

    private static Cascade ParseCascade(string s, int newEnd)
    {
        var cascade = new Cascade { NewEnd = newEnd };
        int depth = 0;
        int segStart = newEnd;
        int i = newEnd;
        for (; i < s.Length; i++)
        {
            int before = i;
            if (SkipLiteral(s, ref i))
                continue;
            char c = s[before];
            if (c is '(' or '[' or '{') { depth++; continue; }
            if (c is ')' or ']' or '}')
            {
                if (depth == 0) break;
                depth--;
                continue;
            }
            if (depth > 0) continue;
            if (c == '.' && !(i > 0 && char.IsDigit(s[i - 1]) && i + 1 < s.Length && char.IsDigit(s[i + 1])))
                break;
            if (c == ';')
            {
                AddSegment(s, cascade, segStart, i);
                cascade.Semicolons.Add(i);
                segStart = i + 1;
            }
        }
        AddSegment(s, cascade, segStart, i);
        cascade.End = i;
        return cascade;
    }

    private static void AddSegment(string s, Cascade cascade, int start, int end)
    {
        int a = start;
        while (a < end && char.IsWhiteSpace(s[a])) a++;
        // A comment between messages belongs to the gap, not the message.
        while (a < end && s[a] == '"')
        {
            var close = s.IndexOf('"', a + 1);
            if (close < 0 || close >= end) break;
            a = close + 1;
            while (a < end && char.IsWhiteSpace(s[a])) a++;
        }
        int b = end;
        while (b > a && char.IsWhiteSpace(s[b - 1])) b--;
        if (a >= b)
            return;

        var seg = new Segment { Start = a, End = b };
        int j = a;
        while (j < b && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
        var word = s[a..j];
        if (word.Length == 0 || !(char.IsLetter(word[0]) || word[0] == '_'))
        {
            seg.IsComplex = true;
        }
        else if (j == b)
        {
            seg.Key = word;
            seg.IsFlag = true;
        }
        else if (j < b && s[j] == ':' && (j + 1 >= b || s[j + 1] != '='))
        {
            seg.Key = word;
            seg.ValueStart = j + 1;
            seg.ValueEnd = b;
            seg.IsComplex = HasTopLevelKeyword(s, j + 1, b);
        }
        else
        {
            seg.IsComplex = true;
        }
        cascade.Segments.Add(seg);
    }

    private static bool HasTopLevelKeyword(string s, int from, int to)
    {
        int depth = 0;
        for (int i = from; i < to; i++)
        {
            int before = i;
            if (SkipLiteral(s, ref i)) continue;
            char c = s[before];
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (depth == 0 && c == ':' && i > from && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '_') &&
                     (i + 1 >= to || s[i + 1] != '='))
                return true;
        }
        return false;
    }

    private static string InsertSegment(string s, Cascade cascade, string message)
    {
        var first = cascade.Segments.FirstOrDefault();
        if (first is null)
            return s[..cascade.NewEnd] + $" {message}; yourself" + s[cascade.NewEnd..];

        var gap = s[cascade.NewEnd..first.Start];
        var nl = gap.LastIndexOf('\n');
        var insert = nl >= 0
            ? "\n" + gap[(nl + 1)..] + message + ";"
            : " " + message + ";";
        return s[..cascade.NewEnd] + insert + s[cascade.NewEnd..];
    }

    private static string RemoveSegment(string s, Cascade cascade, Segment seg)
    {
        var index = cascade.Segments.IndexOf(seg);
        var semis = cascade.Semicolons;
        if (index < semis.Count)
        {
            // "<ws>msg;" — drop from the end of the previous separator through this one.
            int from = index == 0 ? cascade.NewEnd : semis[index - 1] + 1;
            int to = semis[index] + 1;
            var gapBefore = s[from..seg.Start];
            int keep = gapBefore.LastIndexOf('\n');
            if (keep >= 0 && s[to..].TrimStart(' ', '\t').StartsWith('\n'))
            {
                // Remove the whole line.
                from += keep;
                while (to < s.Length && s[to] is ' ' or '\t') to++;
            }
            return s[..from] + s[to..];
        }

        // Last message: drop the separator before it.
        int start = index == 0 ? cascade.NewEnd : semis[index - 1];
        return s[..start] + s[seg.End..];
    }
}
