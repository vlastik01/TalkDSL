using System.Globalization;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Emitters;

/// <summary>
/// Infers typed MVU <c>Model</c> fields and payload <c>Msg</c> shapes from Smalltalk
/// for <see cref="NativeEmissionMode.Standalone"/> Kotlin emission.
/// </summary>
internal static class StandaloneMvuAnalyzer
{
    private static readonly Regex InitAssoc = new(
        @"#([A-Za-z_][A-Za-z0-9_]*)\s*->\s*([^.}]+)",
        RegexOptions.Compiled);

    private static readonly Regex MsgAt = new(
        @"\bmsg\s+at:\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    private static readonly Regex TypePayloadDict = new(
        @"#\{\s*#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    public sealed record ModelField(string Name, string KotlinType, string DefaultKotlin);

    public sealed record MsgShape(string Name, IReadOnlyList<string> PayloadFields);

    public sealed record AppShape(
        string ClassName,
        IReadOnlyList<ModelField> Fields,
        IReadOnlyList<MsgShape> Messages);

    public static AppShape? Analyze(string className, IEnumerable<MethodNode> methods)
    {
        var list = methods.Where(m => m.ClassName == className && !m.IsClassSide).ToList();
        var init = list.FirstOrDefault(m => m.Selector == "init");
        if (init is null)
            return null;

        var fields = CollectModelFields(init.BodySource ?? "");
        var messageNames = ReleaseMessageCatalog.Collect(list);
        var payloads = CollectPayloads(list);
        var shapes = messageNames.Select(n => new MsgShape(
            n,
            payloads.TryGetValue(n, out var p) ? p.OrderBy(x => x, StringComparer.Ordinal).ToList()
                : Array.Empty<string>())).ToList();

        return new AppShape(className, fields, shapes);
    }

    public static Dictionary<string, AppShape> AnalyzeAll(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods)
    {
        var result = new Dictionary<string, AppShape>(StringComparer.Ordinal);
        foreach (var cls in classes.Where(c => c.SuperclassName == "SmalltalkMVUApp"))
        {
            var shape = Analyze(cls.Name, methods);
            if (shape is not null)
                result[cls.Name] = shape;
        }
        return result;
    }

    public static string ModelTypeName(string className) => className + "Model";

    public static string Pascal(string name) => ReleaseMessageCatalog.Pascal(name);

    public static string Camel(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static List<ModelField> CollectModelFields(string body)
    {
        var fields = new List<ModelField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in InitAssoc.Matches(body))
        {
            var name = m.Groups[1].Value;
            if (!seen.Add(name)) continue;
            var raw = m.Groups[2].Value.Trim().TrimEnd('.');
            fields.Add(InferField(name, raw));
        }
        return fields;
    }

    private static ModelField InferField(string name, string rawValue)
    {
        // Keep field types as Any? so transpiled ssAdd/ssEq results assign into copy(...)
        // without casts. Defaults still mirror the Smalltalk init literal.
        var v = rawValue.Trim();
        if (v is "true" or "false")
            return new ModelField(name, "Any?", v);
        if (v == "nil")
            return new ModelField(name, "Any?", "null");
        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
            return new ModelField(name, "Any?", i.ToString(CultureInfo.InvariantCulture));
        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            && v.Contains('.'))
        {
            var t = d.ToString(CultureInfo.InvariantCulture);
            if (!t.Contains('.') && !t.Contains('E') && !t.Contains('e')) t += ".0";
            return new ModelField(name, "Any?", t);
        }
        if (v.StartsWith('\'') && v.EndsWith('\''))
        {
            var inner = v[1..^1].Replace("''", "'", StringComparison.Ordinal);
            return new ModelField(name, "Any?", EscapeKotlinString(inner));
        }
        if (v.StartsWith("#(") || v.StartsWith("{"))
            return new ModelField(name, "Any?", "emptyList<Any?>()");
        if (v.StartsWith("#{"))
            return new ModelField(name, "Any?", "linkedMapOf<String, Any?>()");
        if (v.StartsWith('#') && Regex.IsMatch(v, @"^#[A-Za-z0-9_]+$"))
            return new ModelField(name, "Any?", $"TalkDSLSymbol(\"{v[1..]}\")");
        return new ModelField(name, "Any?", "null");
    }

    private static readonly Regex MatchBranch = new(
        @"#([A-Za-z_][A-Za-z0-9_]*)\s*->\s*\[",
        RegexOptions.Compiled);

    private static Dictionary<string, HashSet<string>> CollectPayloads(IEnumerable<MethodNode> methods)
    {
        var byMsg = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        void Ensure(string msgName, string field)
        {
            if (msgName is "_" or "type") return;
            if (field is "_" or "type") return;
            if (!byMsg.TryGetValue(msgName, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                byMsg[msgName] = set;
            }
            set.Add(field);
        }

        foreach (var method in methods)
        {
            var body = method.BodySource ?? "";

            // Dispatch sites: #{ #type -> #setQuery. #value -> ... }
            foreach (Match dict in TypePayloadDict.Matches(body))
            {
                var msgName = dict.Groups[1].Value;
                var close = FindDictClose(body, dict.Index + 1);
                if (close < 0) continue;
                var inner = body[dict.Index..close];
                foreach (Match key in Regex.Matches(inner, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->"))
                    Ensure(msgName, key.Groups[1].Value);
            }

            // Update match branches: #selectTab -> [ ... (msg at: #value) ... ]
            // so payload shapes work for every project, not only type-tagged dispatches.
            foreach (Match branch in MatchBranch.Matches(body))
            {
                var msgName = branch.Groups[1].Value;
                if (msgName == "_") continue;
                var start = branch.Index + branch.Length - 1; // '['
                var end = FindBracketClose(body, start);
                if (end < 0) continue;
                var branchBody = body[start..end];
                foreach (Match at in MsgAt.Matches(branchBody))
                    Ensure(msgName, at.Groups[1].Value);
            }
        }

        return byMsg;
    }

    private static int FindBracketClose(string body, int openBracket)
    {
        var depth = 0;
        for (var i = openBracket; i < body.Length; i++)
        {
            if (body[i] == '[') depth++;
            else if (body[i] == ']')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    private static int FindDictClose(string body, int openBrace)
    {
        var depth = 0;
        for (var i = openBrace; i < body.Length; i++)
        {
            if (body[i] == '{') depth++;
            else if (body[i] == '}')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    private static string EscapeKotlinString(string value)
    {
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }
}
