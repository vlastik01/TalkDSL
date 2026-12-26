using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Emitters;

/// <summary>
/// Swift snippets for <see cref="NativeEmissionMode.Standalone"/>: typed Model, payload Msg,
/// and direct SwiftUI views for common widget cascades.
/// </summary>
internal static class StandaloneSwiftEmit
{
    public static void EmitMsg(
        StringBuilder sb,
        IReadOnlyList<StandaloneMvuAnalyzer.MsgShape> messages,
        bool internalApi = false)
    {
        if (messages.Count == 0) return;
        var vis = internalApi ? "internal " : "public ";
        if (internalApi)
            sb.AppendLine("// Internal bridge for update — not part of the ViewModel public API.");
        // Any? payloads are not Equatable; keep Msg as a plain enum (Release uses Equatable for symbol-only cases).
        sb.AppendLine($"{vis}enum Msg {{");
        foreach (var msg in messages)
        {
            var caseName = StandaloneMvuAnalyzer.Camel(msg.Name);
            if (msg.PayloadFields.Count == 0)
            {
                sb.AppendLine($"    case {caseName}");
                continue;
            }

            var paramsList = string.Join(
                ", ",
                msg.PayloadFields.Select(f => $"{StandaloneMvuAnalyzer.Camel(f)}: Any? = nil"));
            sb.AppendLine($"    case {caseName}({paramsList})");
        }
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine($"{vis}/// Payload access for update (`msg at: #field`).");
        sb.AppendLine($"{vis}func ssMsgAt(_ msg: Any?, _ key: Any?) -> Any? {{");
        sb.AppendLine("    let k = ssKeyString(key)");
        sb.AppendLine("    if k == \"type\" { return msg }");
        sb.AppendLine("    guard let m = msg as? Msg else { return nil }");
        sb.AppendLine("    switch m {");
        foreach (var msg in messages.Where(m => m.PayloadFields.Count > 0))
        {
            var caseName = StandaloneMvuAnalyzer.Camel(msg.Name);
            var binds = string.Join(", ", msg.PayloadFields.Select(f =>
                $"let {StandaloneMvuAnalyzer.Camel(f)}"));
            sb.AppendLine($"    case .{caseName}({binds}):");
            sb.AppendLine("        switch k {");
            foreach (var f in msg.PayloadFields)
            {
                var camel = StandaloneMvuAnalyzer.Camel(f);
                sb.AppendLine($"        case \"{f}\": return {camel}");
            }
            sb.AppendLine("        default: return nil");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    default: return nil");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    public static void EmitModel(StringBuilder sb, StandaloneMvuAnalyzer.AppShape shape)
    {
        var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        if (shape.Fields.Count == 0)
        {
            sb.AppendLine($"public struct {typeName} {{");
            sb.AppendLine("    public var unused: Any? = nil");
            sb.AppendLine("    public init(unused: Any? = nil) { self.unused = unused }");
            sb.AppendLine("}");
            sb.AppendLine();
            return;
        }

        sb.AppendLine($"public struct {typeName} {{");
        foreach (var f in shape.Fields)
            sb.AppendLine($"    public var {f.Name}: Any?");
        sb.AppendLine();
        sb.Append("    public init(");
        sb.Append(string.Join(", ", shape.Fields.Select(f =>
            $"{f.Name}: Any? = {ToSwiftDefault(f.DefaultKotlin)}")));
        sb.AppendLine(") {");
        foreach (var f in shape.Fields)
            sb.AppendLine($"        self.{f.Name} = {f.Name}");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    /// <summary>
    /// Standalone Swift keeps typed Model structs, but <c>view:dispatch:</c> still reads
    /// fields with <c>ssAt</c>. Nested pages also receive the shell model.
    /// </summary>
    public static string ApplyModelCollectionAccess(
        string runtime,
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        if (shapes.Count == 0)
            return runtime;

        const string oldAt = """
public func ssAt(_ collection: Any?, _ key: Any?) -> Any? {
    if let dict = collection as? [String: Any?] {
        return dict[ssKeyString(key)] ?? nil
    }
    if let arr = collection as? [Any?] {
        let idx = ssInt(key) - 1
        if idx >= 0 && idx < arr.count { return arr[idx] }
    }
    return nil
}
""";
        const string oldPut = """
public func ssAtPutImmutable(_ collection: Any?, _ key: Any?, _ value: Any?) -> Any? {
    var copy = (collection as? [String: Any?]) ?? [:]
    copy[ssKeyString(key)] = value
    return copy
}
""";
        if (!runtime.Contains(oldAt, StringComparison.Ordinal) || !runtime.Contains(oldPut, StringComparison.Ordinal))
            throw new InvalidOperationException("Standalone Swift runtime is missing ssAt / ssAtPutImmutable.");

        return runtime
            .Replace(oldAt, EmitModelAwareSsAt(shapes), StringComparison.Ordinal)
            .Replace(oldPut, EmitModelAwareSsAtPutImmutable(shapes), StringComparison.Ordinal);
    }

    private static string EmitModelAwareSsAt(
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("public func ssAt(_ collection: Any?, _ key: Any?) -> Any? {");
        sb.AppendLine("    let k = ssKeyString(key)");
        foreach (var shape in shapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
        {
            var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
            sb.AppendLine($"    if let model = collection as? {typeName} {{");
            sb.AppendLine("        switch k {");
            if (shape.Fields.Count == 0)
                sb.AppendLine("        case \"unused\": return model.unused");
            else
            {
                foreach (var f in shape.Fields)
                    sb.AppendLine($"        case \"{f.Name}\": return model.{f.Name}");
            }
            sb.AppendLine("        default: return nil");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
        }
        sb.AppendLine("    if let dict = collection as? [String: Any?] {");
        sb.AppendLine("        return dict[k] ?? nil");
        sb.AppendLine("    }");
        sb.AppendLine("    if let arr = collection as? [Any?] {");
        sb.AppendLine("        let idx = ssInt(key) - 1");
        sb.AppendLine("        if idx >= 0 && idx < arr.count { return arr[idx] }");
        sb.AppendLine("    }");
        sb.AppendLine("    return nil");
        sb.AppendLine("}");
        return sb.ToString().TrimEnd();
    }

    private static string EmitModelAwareSsAtPutImmutable(
        IReadOnlyDictionary<string, StandaloneMvuAnalyzer.AppShape> shapes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("public func ssAtPutImmutable(_ collection: Any?, _ key: Any?, _ value: Any?) -> Any? {");
        sb.AppendLine("    let k = ssKeyString(key)");
        foreach (var shape in shapes.Values.OrderBy(s => s.ClassName, StringComparer.Ordinal))
        {
            var typeName = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
            sb.AppendLine($"    if var model = collection as? {typeName} {{");
            sb.AppendLine("        switch k {");
            if (shape.Fields.Count == 0)
                sb.AppendLine("        case \"unused\": model.unused = value");
            else
            {
                foreach (var f in shape.Fields)
                    sb.AppendLine($"        case \"{f.Name}\": model.{f.Name} = value");
            }
            sb.AppendLine("        default: break");
            sb.AppendLine("        }");
            sb.AppendLine("        return model");
            sb.AppendLine("    }");
        }
        sb.AppendLine("    var copy = (collection as? [String: Any?]) ?? [:]");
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
        var args = string.Join(", ", shape.Fields.Select(f =>
            $"{f.Name}: {ToSwiftDefault(f.DefaultKotlin)}"));
        return $"{typeName}({args})";
    }

    public static List<string>? TryEmitSwiftUIViewBody(
        MethodNode viewMethod,
        StandaloneMvuAnalyzer.AppShape shape)
    {
        var modelType = StandaloneMvuAnalyzer.ModelTypeName(shape.ClassName);
        var prelude = new List<string>
        {
            $"let m = (model as? {modelType}) ?? {EmitModelConstructor(shape)}",
            "let d: (Msg) -> Void = { msg in _ = ssCallBlock(dispatch, msg) }"
        };
        return TryEmitSwiftUIViewBodyForState(
            viewMethod, shape, stateVar: "m", dispatchVar: "d", prelude, viewModelStyle: false);
    }

    public static List<string>? TryEmitSwiftUIViewBodyForState(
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
            EmitCascadeAsSwiftUI(body, lines, indent: "", stateVar, dispatchVar, viewModelStyle);
        }
        catch (NotSupportedException)
        {
            return null;
        }

        return lines;
    }

    public static string? TryEmitPayloadMsg(string dictInner, Func<string, string> transpileExpr)
    {
        var typeMatch = Regex.Match(dictInner, @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)");
        if (!typeMatch.Success) return null;
        var caseName = StandaloneMvuAnalyzer.Camel(typeMatch.Groups[1].Value);
        var fields = new List<(string Name, string Value)>();
        foreach (Match m in Regex.Matches(dictInner, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->\s*([^.}]+)"))
        {
            var key = m.Groups[1].Value;
            if (key == "type") continue;
            var raw = m.Groups[2].Value.Trim().TrimEnd('.');
            fields.Add((StandaloneMvuAnalyzer.Camel(key), transpileExpr(raw)));
        }
        if (fields.Count == 0)
            return $"Msg.{caseName}";
        var args = string.Join(", ", fields.Select(f => $"{f.Name}: {f.Value}"));
        return $"Msg.{caseName}({args})";
    }

    private static void EmitCascadeAsSwiftUI(
        string expr, List<string> lines, string indent, string stateVar, string dispatchVar,
        bool viewModelStyle)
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
                EmitVStack(props, children, lines, indent, stateVar, dispatchVar, viewModelStyle);
                break;
            case "HorizontalStack":
                EmitHStack(props, children, lines, indent, stateVar, dispatchVar, viewModelStyle);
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
        string msg, Dictionary<string, string> props, List<string> children)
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

    private static void EmitVStack(
        Dictionary<string, string> props, List<string> children, List<string> lines,
        string indent, string stateVar, string dispatchVar, bool viewModelStyle)
    {
        var spacing = props.TryGetValue("spacing", out var sp) ? SwiftNumber(sp) : "8";
        lines.Add($"{indent}VStack(spacing: {spacing}) {{");
        foreach (var child in children)
            EmitCascadeAsSwiftUI(StripOuterParens(child), lines, indent + "    ", stateVar, dispatchVar, viewModelStyle);
        lines.Add($"{indent}}}");
        if (props.TryGetValue("padding", out var pad))
            lines[^1] = $"{indent}}}.padding({SwiftNumber(pad)})";
    }

    private static void EmitHStack(
        Dictionary<string, string> props, List<string> children, List<string> lines,
        string indent, string stateVar, string dispatchVar, bool viewModelStyle)
    {
        var spacing = props.TryGetValue("spacing", out var sp) ? SwiftNumber(sp) : "8";
        lines.Add($"{indent}HStack(spacing: {spacing}) {{");
        foreach (var child in children)
            EmitCascadeAsSwiftUI(StripOuterParens(child), lines, indent + "    ", stateVar, dispatchVar, viewModelStyle);
        lines.Add($"{indent}}}");
        if (props.TryGetValue("padding", out var pad))
            lines[^1] = $"{indent}}}.padding({SwiftNumber(pad)})";
    }

    private static void EmitText(
        Dictionary<string, string> props, List<string> lines, string indent, string stateVar)
    {
        var textExpr = props.TryGetValue("text", out var t) ? SmalltalkTextToSwift(t, stateVar) : "\"\"";
        var line = $"{indent}Text(ssAsString({textExpr}))";
        if (props.TryGetValue("fontSize", out var fs))
            line += $".font(.system(size: {SwiftNumber(fs)}))";
        if (props.ContainsKey("bold"))
            line += ".bold()";
        lines.Add(line);
    }

    private static void EmitButton(
        Dictionary<string, string> props, List<string> lines, string indent,
        string stateVar, string dispatchVar, bool viewModelStyle)
    {
        var label = props.TryGetValue("text", out var t) ? SmalltalkTextToSwift(t, stateVar) : "\"\"";
        var onTap = props.TryGetValue("onTap", out var tap)
            ? ComposeOnTap(tap, dispatchVar, viewModelStyle)
            : "{}";
        lines.Add($"{indent}Button(action: {onTap}) {{ Text(ssAsString({label})) }}");
    }

    private static string ComposeOnTap(string block, string dispatchVar, bool viewModelStyle)
    {
        block = block.Trim();
        if (block.StartsWith('[') && block.EndsWith(']'))
            block = block[1..^1].Trim();
        var m = Regex.Match(block, @"dispatch\s+value:\s*#([A-Za-z_][A-Za-z0-9_]*)");
        if (m.Success)
        {
            var caseName = StandaloneMvuAnalyzer.Camel(m.Groups[1].Value);
            var pascal = StandaloneMvuAnalyzer.Pascal(m.Groups[1].Value);
            if (viewModelStyle)
                return $"{{ {dispatchVar}.on{pascal}() }}";
            return $"{{ {dispatchVar}(.{caseName}) }}";
        }
        var dict = Regex.Match(block, @"dispatch\s+value:\s*#\{([^}]*)\}");
        if (dict.Success)
        {
            if (viewModelStyle)
            {
                var call = TryEmitViewModelPayloadCall(dict.Groups[1].Value, dispatchVar,
                    e => SmalltalkTextToSwift(e, "m"));
                if (call is not null)
                    return $"{{ {call} }}";
            }
            else
            {
                var msg = TryEmitPayloadMsg(dict.Groups[1].Value, e => SmalltalkTextToSwift(e, "m"));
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
        var args = string.Join(", ", fields.Select(f => $"{f.Name}: {f.Value}"));
        return $"{vmVar}.on{pascal}({args})";
    }

    private static string SmalltalkTextToSwift(string expr, string stateVar)
    {
        expr = expr.Trim();
        if (expr.StartsWith('\'') && expr.EndsWith('\''))
        {
            var inner = expr[1..^1].Replace("''", "'", StringComparison.Ordinal);
            return $"\"{inner.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
        }

        if (expr.Contains("model at:", StringComparison.Ordinal))
        {
            expr = Regex.Replace(expr, @"\(\s*model\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)\s*\)\s*asString",
                m => $"ssAsString({stateVar}.{m.Groups[1].Value})");
            expr = Regex.Replace(expr, @"model\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)\s*asString",
                m => $"ssAsString({stateVar}.{m.Groups[1].Value})");
            expr = Regex.Replace(expr, @"model\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)",
                m => $"{stateVar}.{m.Groups[1].Value}");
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

    private static string ToSwiftDefault(string kotlinDefault)
    {
        if (kotlinDefault == "null") return "nil";
        if (kotlinDefault == "emptyList<Any?>()") return "[] as [Any?]";
        if (kotlinDefault == "linkedMapOf<String, Any?>()") return "[:] as [String: Any?]";
        if (kotlinDefault.StartsWith("TalkDSLSymbol(", StringComparison.Ordinal))
            return kotlinDefault; // scrubbed later to Named(
        return kotlinDefault;
    }

    private static string SwiftNumber(string raw)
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
        if (s.StartsWith('(') && s.EndsWith(')'))
            return s[1..^1].Trim();
        return s;
    }

    private static List<string> SplitTopLevel(string expr, char sep)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < expr.Length; i++)
        {
            var c = expr[i];
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (c == sep && depth == 0)
            {
                parts.Add(expr[start..i]);
                start = i + 1;
            }
        }
        if (start < expr.Length)
            parts.Add(expr[start..]);
        return parts;
    }
}
