using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Emitters;

/// <summary>
/// Kotlin snippets for <see cref="NativeEmissionMode.Standalone"/>: typed Model, payload Msg,
/// and direct Compose views for common widget cascades.
/// </summary>
internal static class StandaloneKotlinEmit
{
    public static void EmitModelsAndMessages(
        StringBuilder sb,
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        if (shapes.Count == 0) return;

        // Shared Msg across the project (same as Release) but with payload data classes.
        var merged = MergedMessages(shapes.Values);
        EmitMsg(sb, merged);
        foreach (var shape in shapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
            EmitModel(sb, shape);
    }

    public static IReadOnlyList<StandaloneMvuAnalyzer.MsgShape> MergedMessages(
        IEnumerable<StandaloneMvuAnalyzer.AppShape> shapes)
        => MergeMessages(shapes);

    public static void EmitMsg(
        StringBuilder sb,
        IReadOnlyList<StandaloneMvuAnalyzer.MsgShape> messages,
        bool internalApi = false)
    {
        if (messages.Count == 0) return;
        var vis = internalApi ? "internal " : "";
        if (internalApi)
            sb.AppendLine("// Internal bridge for updateModel — not part of the ViewModel public API.");
        sb.AppendLine($"{vis}sealed class Msg(override val msgTag: String) : TalkDSLMvuMsg {{");
        foreach (var msg in messages)
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            var tag = msg.Name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
            if (msg.PayloadFields.Count == 0)
            {
                sb.AppendLine($"    data object {pascal} : Msg(\"{tag}\")");
                continue;
            }

            var paramsList = string.Join(
                ", ",
                msg.PayloadFields.Select(f => $"val {StandaloneMvuAnalyzer.Camel(f)}: Any? = null"));
            sb.AppendLine($"    data class {pascal}({paramsList}) : Msg(\"{tag}\")");
        }
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** Payload access for updateModel (`msg at: #field`). */");
        sb.AppendLine($"{vis}fun ssMsgAt(msg: Any?, key: Any?): Any? {{");
        sb.AppendLine("    val k = ssKeyString(key)");
        sb.AppendLine("    if (k == \"type\") return msg");
        sb.AppendLine("    return when (msg) {");
        foreach (var msg in messages.Where(m => m.PayloadFields.Count > 0))
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(msg.Name);
            sb.AppendLine($"        is Msg.{pascal} -> when (k) {{");
            foreach (var f in msg.PayloadFields)
            {
                var camel = StandaloneMvuAnalyzer.Camel(f);
                sb.AppendLine($"            \"{f}\" -> msg.{camel}");
            }
            sb.AppendLine("            else -> null");
            sb.AppendLine("        }");
        }
        sb.AppendLine("        else -> null");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    public static void EmitModel(StringBuilder sb, StandaloneMvuAnalyzer.AppShape shape)
    {
        var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        if (shape.Fields.Count == 0)
        {
            sb.AppendLine($"data class {typeName}(val unused: Any? = null)");
            sb.AppendLine();
            return;
        }

        sb.AppendLine($"data class {typeName}(");
        for (var i = 0; i < shape.Fields.Count; i++)
        {
            var f = shape.Fields[i];
            var comma = i < shape.Fields.Count - 1 ? "," : "";
            sb.AppendLine($"    val {f.Name}: {f.KotlinType} = {f.DefaultKotlin}{comma}");
        }
        sb.AppendLine(")");
        sb.AppendLine();
    }

    /// <summary>
    /// When the view cascade is a small known set of widgets, emit a Compose body;
    /// otherwise return null so the caller keeps Widget IR.
    /// </summary>
    public static List<string>? TryEmitComposeViewBody(
        MethodNode viewMethod,
        StandaloneMvuAnalyzer.AppShape shape)
    {
        var modelType = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        var prelude = new List<string>
        {
            $"val m = model as? {modelType} ?: return",
            "val d: (Msg) -> Unit = { msg -> ssCallBlock(dispatch, msg); Unit }"
        };
        return TryEmitComposeViewBodyForState(
            viewMethod, shape, stateVar: "m", dispatchVar: "d", prelude, viewModelStyle: false);
    }

    /// <summary>
    /// Compose body for ViewModel / UDF screens where state + dispatch are already in scope.
    /// When <paramref name="viewModelStyle"/> is true, taps call <c>vm.onFoo()</c> (no Msg).
    /// </summary>
    public static List<string>? TryEmitComposeViewBodyForState(
        MethodNode viewMethod,
        StandaloneMvuAnalyzer.AppShape shape,
        string stateVar,
        string dispatchVar,
        List<string>? prelude = null,
        bool viewModelStyle = false)
    {
        var body = EmissionModeHelpers.StripCommentsAndPragmas(viewMethod.BodySource ?? "");
        body = body.Trim();
        if (body.StartsWith('^'))
            body = body[1..].Trim();

        if (!Regex.IsMatch(body, @"^(VerticalStack|HorizontalStack)\s+new\b"))
            return null;

        var lines = prelude is null ? new List<string>() : new List<string>(prelude);
        try
        {
            EmitCascadeAsCompose(body, lines, indent: "", stateVar, dispatchVar, viewModelStyle);
        }
        catch (NotSupportedException)
        {
            return null;
        }

        return lines;
    }

    /// <summary>
    /// Nested MVU pages share the shell model. <c>ssAt</c> / <c>ssAtPutImmutable</c> must read
    /// and copy every generated Model type without reflection, or a page <c>view:dispatch:</c>
    /// crashes on a hard cast to its own Model.
    /// </summary>
    public static string ApplyModelCollectionAccess(
        string runtime,
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        if (shapes.Count == 0)
            return runtime;

        const string oldAt = """
fun ssAt(collection: Any?, key: Any?): Any? {
    if (collection is Map<*, *>) {
        return collection[ssKeyString(key)]
    }
    if (collection is List<*>) {
        val idx = ssInt(key) - 1
        if (idx in collection.indices) return collection[idx]
    }
    return null
}
""";
        const string oldPut = """
fun ssAtPutImmutable(collection: Any?, key: Any?, value: Any?): Map<String, Any?> {
    val copy = linkedMapOf<String, Any?>()
    if (collection is Map<*, *>) {
        for ((k, v) in collection) {
            copy[ssKeyString(k)] = v
        }
    }
    copy[ssKeyString(key)] = value
    return copy
}
""";
        if (!runtime.Contains(oldAt, StringComparison.Ordinal) || !runtime.Contains(oldPut, StringComparison.Ordinal))
            throw new InvalidOperationException("Standalone Kotlin runtime is missing ssAt / ssAtPutImmutable.");

        return runtime
            .Replace(oldAt, EmitModelAwareSsAt(shapes), StringComparison.Ordinal)
            .Replace(oldPut, EmitModelAwareSsAtPutImmutable(shapes), StringComparison.Ordinal);
    }

    private static string EmitModelAwareSsAt(
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("fun ssAt(collection: Any?, key: Any?): Any? {");
        sb.AppendLine("    val k = ssKeyString(key)");
        sb.AppendLine("    when (collection) {");
        foreach (var shape in shapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
        {
            var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
            sb.AppendLine($"        is {typeName} -> return when (k) {{");
            if (shape.Fields.Count == 0)
                sb.AppendLine("            \"unused\" -> collection.unused");
            else
            {
                foreach (var f in shape.Fields)
                    sb.AppendLine($"            \"{f.Name}\" -> collection.{f.Name}");
            }
            sb.AppendLine("            else -> null");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    }");
        sb.AppendLine("    if (collection is Map<*, *>) {");
        sb.AppendLine("        return collection[k]");
        sb.AppendLine("    }");
        sb.AppendLine("    if (collection is List<*>) {");
        sb.AppendLine("        val idx = ssInt(key) - 1");
        sb.AppendLine("        if (idx in collection.indices) return collection[idx]");
        sb.AppendLine("    }");
        sb.AppendLine("    return null");
        sb.AppendLine("}");
        return sb.ToString().TrimEnd();
    }

    private static string EmitModelAwareSsAtPutImmutable(
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("fun ssAtPutImmutable(collection: Any?, key: Any?, value: Any?): Any? {");
        sb.AppendLine("    val k = ssKeyString(key)");
        sb.AppendLine("    when (collection) {");
        foreach (var shape in shapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
        {
            var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
            sb.AppendLine($"        is {typeName} -> return when (k) {{");
            if (shape.Fields.Count == 0)
                sb.AppendLine("            \"unused\" -> collection.copy(unused = value)");
            else
            {
                foreach (var f in shape.Fields)
                    sb.AppendLine($"            \"{f.Name}\" -> collection.copy({f.Name} = value)");
            }
            sb.AppendLine("            else -> collection");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    }");
        sb.AppendLine("    val copy = linkedMapOf<String, Any?>()");
        sb.AppendLine("    if (collection is Map<*, *>) {");
        sb.AppendLine("        for ((mk, mv) in collection) {");
        sb.AppendLine("            copy[ssKeyString(mk)] = mv");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("    copy[k] = value");
        sb.AppendLine("    return copy");
        sb.AppendLine("}");
        return sb.ToString().TrimEnd();
    }

    public static string EmitModelConstructor(StandaloneMvuAnalyzer.AppShape shape)
    {
        var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        if (shape.Fields.Count == 0)
            return $"{typeName}()";
        var args = string.Join(", ", shape.Fields.Select(f => $"{f.Name} = {f.DefaultKotlin}"));
        return $"{typeName}({args})";
    }

    /// <summary>
    /// Rewrite a type-tagged dict literal into Msg.Foo(...) when possible.
    /// </summary>
    public static string? TryEmitPayloadMsg(string dictInner, Func<string, string> transpileExpr)
    {
        var typeMatch = Regex.Match(dictInner, @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)");
        if (!typeMatch.Success) return null;
        var msgName = typeMatch.Groups[1].Value;
        var pascal = StandaloneMvuAnalyzer.Pascal(msgName);
        var fields = new List<(string Name, string Value)>();
        foreach (Match m in Regex.Matches(dictInner, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->\s*([^.}]+)"))
        {
            var key = m.Groups[1].Value;
            if (key == "type") continue;
            var raw = m.Groups[2].Value.Trim().TrimEnd('.');
            fields.Add((StandaloneMvuAnalyzer.Camel(key), transpileExpr(raw)));
        }

        if (fields.Count == 0)
            return $"Msg.{pascal}";
        var args = string.Join(", ", fields.Select(f => $"{f.Name} = {f.Value}"));
        return $"Msg.{pascal}({args})";
    }

    private static IReadOnlyList<StandaloneMvuAnalyzer.MsgShape> MergeMessages(
        IEnumerable<StandaloneMvuAnalyzer.AppShape> shapes)
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var shape in shapes)
        {
            foreach (var msg in shape.Messages)
            {
                if (!map.TryGetValue(msg.Name, out var set))
                {
                    set = new HashSet<string>(StringComparer.Ordinal);
                    map[msg.Name] = set;
                }
                foreach (var f in msg.PayloadFields)
                    set.Add(f);
            }
        }

        return map.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new StandaloneMvuAnalyzer.MsgShape(
                kv.Key,
                kv.Value.OrderBy(x => x, StringComparer.Ordinal).ToList()))
            .ToList();
    }

    private static void EmitCascadeAsCompose(
        string expr, List<string> lines, string indent, string stateVar, string dispatchVar,
        bool viewModelStyle = false)
    {
        var parts = SplitTopLevel(expr, ';');
        if (parts.Count == 0)
            throw new NotSupportedException("empty cascade");

        var first = parts[0].Trim();
        string kind;
        var props = new Dictionary<string, string>(StringComparer.Ordinal);
        var children = new List<string>();

        if (Regex.IsMatch(first, @"^(VerticalStack|HorizontalStack|Label|Button)\s+new\b"))
        {
            kind = Regex.Match(first, @"^(VerticalStack|HorizontalStack|Label|Button)").Groups[1].Value;
            var afterNew = first[(first.IndexOf("new", StringComparison.Ordinal) + 3)..].Trim();
            if (afterNew.Length > 0)
                ApplyMessage(afterNew, props, children);
        }
        else
            throw new NotSupportedException(first);

        for (var i = 1; i < parts.Count; i++)
        {
            var p = parts[i].Trim();
            if (p is "yourself" or "") continue;
            ApplyMessage(p, props, children);
        }

        switch (kind)
        {
            case "VerticalStack":
                EmitColumn(props, children, lines, indent, stateVar, dispatchVar, viewModelStyle);
                break;
            case "HorizontalStack":
                EmitRow(props, children, lines, indent, stateVar, dispatchVar, viewModelStyle);
                break;
            case "Label":
                EmitText(props, lines, indent, stateVar);
                break;
            case "Button":
                EmitButton(props, lines, indent, stateVar, dispatchVar, viewModelStyle);
                break;
            default:
                throw new NotSupportedException(kind);
        }
    }

    private static void ApplyMessage(
        string msg,
        Dictionary<string, string> props,
        List<string> children)
    {
        msg = msg.Trim();
        if (msg.StartsWith("add:", StringComparison.Ordinal))
        {
            children.Add(msg["add:".Length..].Trim());
            return;
        }

        var kw = Regex.Match(msg, @"^([A-Za-z_][A-Za-z0-9_]*:)\s*(.*)$", RegexOptions.Singleline);
        if (kw.Success)
        {
            props[kw.Groups[1].Value.TrimEnd(':')] = kw.Groups[2].Value.Trim();
            return;
        }

        if (msg is "bold" or "italic")
        {
            props[msg] = "true";
            return;
        }

        throw new NotSupportedException(msg);
    }

    private static void EmitColumn(
        Dictionary<string, string> props,
        List<string> children,
        List<string> lines,
        string indent,
        string stateVar,
        string dispatchVar,
        bool viewModelStyle)
    {
        var mods = BuildModifier(props, dispatchVar, viewModelStyle);
        var spaced = props.TryGetValue("spacing", out var sp)
            ? $", verticalArrangement = Arrangement.spacedBy({KotlinNumber(sp)}.dp)"
            : "";
        lines.Add($"{indent}Column(modifier = {mods}{spaced}) {{");
        foreach (var child in children)
            EmitCascadeAsCompose(StripOuterParens(child), lines, indent + "    ", stateVar, dispatchVar, viewModelStyle);
        lines.Add($"{indent}}}");
    }

    private static void EmitRow(
        Dictionary<string, string> props,
        List<string> children,
        List<string> lines,
        string indent,
        string stateVar,
        string dispatchVar,
        bool viewModelStyle)
    {
        var mods = BuildModifier(props, dispatchVar, viewModelStyle);
        var spaced = props.TryGetValue("spacing", out var sp)
            ? $", horizontalArrangement = Arrangement.spacedBy({KotlinNumber(sp)}.dp)"
            : "";
        lines.Add($"{indent}Row(modifier = {mods}{spaced}) {{");
        foreach (var child in children)
            EmitCascadeAsCompose(StripOuterParens(child), lines, indent + "    ", stateVar, dispatchVar, viewModelStyle);
        lines.Add($"{indent}}}");
    }

    private static void EmitText(
        Dictionary<string, string> props, List<string> lines, string indent, string stateVar)
    {
        var textExpr = props.TryGetValue("text", out var t) ? SmalltalkTextToKotlin(t, stateVar) : "\"\"";
        var size = props.TryGetValue("fontSize", out var fs) ? KotlinNumber(fs) : "16";
        var bold = props.ContainsKey("bold") ? ", fontWeight = FontWeight.Bold" : "";
        lines.Add($"{indent}Text(text = {textExpr}, fontSize = {size}.sp{bold})");
    }

    private static void EmitButton(
        Dictionary<string, string> props,
        List<string> lines,
        string indent,
        string stateVar,
        string dispatchVar,
        bool viewModelStyle)
    {
        var label = props.TryGetValue("text", out var t) ? SmalltalkTextToKotlin(t, stateVar) : "\"\"";
        var onClick = props.TryGetValue("onTap", out var tap)
            ? ComposeOnTap(tap, dispatchVar, viewModelStyle)
            : "{}";
        lines.Add($"{indent}Button(onClick = {onClick}) {{ Text({label}) }}");
    }

    private static string BuildModifier(
        Dictionary<string, string> props, string dispatchVar, bool viewModelStyle)
    {
        var parts = new List<string> { "Modifier" };
        if (props.TryGetValue("padding", out var pad))
            parts.Add($"padding({KotlinNumber(pad)}.dp)");
        if (props.TryGetValue("onTap", out var tap))
            parts.Add($"clickable(onClick = {ComposeOnTap(tap, dispatchVar, viewModelStyle)})");
        return string.Join(".", parts);
    }

    private static string ComposeOnTap(string block, string dispatchVar, bool viewModelStyle)
    {
        block = block.Trim();
        if (block.StartsWith('[') && block.EndsWith(']'))
            block = block[1..^1].Trim();
        // dispatch value: #increment
        var m = Regex.Match(block, @"dispatch\s+value:\s*#([A-Za-z_][A-Za-z0-9_]*)");
        if (m.Success)
        {
            var pascal = StandaloneMvuAnalyzer.Pascal(m.Groups[1].Value);
            if (viewModelStyle)
                return $"{{ {dispatchVar}.on{pascal}() }}";
            return $"{{ {dispatchVar}(Msg.{pascal}) }}";
        }
        var dict = Regex.Match(block, @"dispatch\s+value:\s*#\{([^}]*)\}");
        if (dict.Success)
        {
            if (viewModelStyle)
            {
                var call = TryEmitViewModelPayloadCall(dict.Groups[1].Value, dispatchVar,
                    e => SmalltalkTextToKotlin(e, "m"));
                if (call is not null)
                    return $"{{ {call} }}";
            }
            else
            {
                var msg = TryEmitPayloadMsg(dict.Groups[1].Value, e => SmalltalkTextToKotlin(e, "m"));
                if (msg is not null)
                    return $"{{ {dispatchVar}({msg}) }}";
            }
        }
        throw new NotSupportedException("onTap: " + block);
    }

    private static string? TryEmitViewModelPayloadCall(
        string dictInner, string vmVar, Func<string, string> transpileExpr)
    {
        var typeMatch = Regex.Match(dictInner, @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)");
        if (!typeMatch.Success) return null;
        var pascal = StandaloneMvuAnalyzer.Pascal(typeMatch.Groups[1].Value);
        var fields = new List<(string Name, string Value)>();
        foreach (Match m in Regex.Matches(dictInner, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->\s*([^.}]+)"))
        {
            var key = m.Groups[1].Value;
            if (key == "type") continue;
            var raw = m.Groups[2].Value.Trim().TrimEnd('.');
            fields.Add((StandaloneMvuAnalyzer.Camel(key), transpileExpr(raw)));
        }
        if (fields.Count == 0)
            return $"{vmVar}.on{pascal}()";
        var args = string.Join(", ", fields.Select(f => $"{f.Name} = {f.Value}"));
        return $"{vmVar}.on{pascal}({args})";
    }

    private static string SmalltalkTextToKotlin(string expr, string stateVar = "m")
    {
        expr = expr.Trim();
        if (expr.StartsWith('\'') && expr.EndsWith('\''))
        {
            var inner = expr[1..^1].Replace("''", "'", StringComparison.Ordinal);
            return $"\"{inner.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
        }

        // ('Count: ', (model at: #count) asString)
        if (expr.Contains("model at:", StringComparison.Ordinal))
        {
            expr = Regex.Replace(expr, @"\(\s*model\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)\s*\)\s*asString",
                m => stateVar + "." + m.Groups[1].Value + ".toString()");
            expr = Regex.Replace(expr, @"model\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)\s*asString",
                m => stateVar + "." + m.Groups[1].Value + ".toString()");
            expr = Regex.Replace(expr, @"model\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)",
                m => stateVar + "." + m.Groups[1].Value);
            // String concat via ,
            expr = StripOuterParens(expr);
            if (expr.Contains(','))
            {
                var parts = SplitTopLevel(expr, ',');
                if (parts.Count >= 2)
                {
                    var mapped = parts.Select(p =>
                    {
                        var t = p.Trim();
                        if (t.StartsWith('\'') && t.EndsWith('\''))
                        {
                            var inner = t[1..^1].Replace("''", "'", StringComparison.Ordinal);
                            return $"\"{inner}\"";
                        }
                        return t;
                    });
                    return string.Join(" + ", mapped);
                }
            }
            return expr;
        }

        return expr;
    }

    private static string KotlinNumber(string raw)
    {
        raw = raw.Trim();
        if (double.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var d))
            return d.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return "0";
    }

    private static string StripOuterParens(string s)
    {
        s = s.Trim();
        while (s.StartsWith('(') && s.EndsWith(')') && IsBalanced(s))
            s = s[1..^1].Trim();
        return s;
    }

    private static bool IsBalanced(string s)
    {
        var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')')
            {
                depth--;
                if (depth == 0 && i != s.Length - 1) return false;
                if (depth < 0) return false;
            }
        }
        return depth == 0;
    }

    private static List<string> SplitTopLevel(string expr, char sep)
    {
        var parts = new List<string>();
        var depthParen = 0;
        var depthBracket = 0;
        var depthBrace = 0;
        var start = 0;
        for (var i = 0; i < expr.Length; i++)
        {
            var c = expr[i];
            switch (c)
            {
                case '(': depthParen++; break;
                case ')': depthParen--; break;
                case '[': depthBracket++; break;
                case ']': depthBracket--; break;
                case '{': depthBrace++; break;
                case '}': depthBrace--; break;
                default:
                    if (c == sep && depthParen == 0 && depthBracket == 0 && depthBrace == 0)
                    {
                        parts.Add(expr[start..i]);
                        start = i + 1;
                    }
                    break;
            }
        }
        parts.Add(expr[start..]);
        return parts;
    }
}
