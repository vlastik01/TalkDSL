using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Emitters;

/// <summary>
/// Literal MVU message symbols collected from Smalltalk so a release emit can
/// print them as <c>Msg</c> objects. Model keys and other symbols stay symbols.
/// </summary>
internal static class ReleaseMessageCatalog
{
    private static readonly Regex MatchDict = new(
        @"match:\s*#\{",
        RegexOptions.Compiled);

    private static readonly Regex MatchKey = new(
        @"#([A-Za-z_][A-Za-z0-9_]*)\s*->",
        RegexOptions.Compiled);

    private static readonly Regex DispatchValue = new(
        @"\bdispatch\s+value:\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    private static readonly Regex CmdMessage = new(
        @"\bmsg:\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    private static readonly Regex TypeTag = new(
        @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    private static readonly Regex MsgEquals = new(
        @"\bmsg(?:Type)?\s*==\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    public static IReadOnlyList<string> Collect(IEnumerable<MethodNode> methods)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var method in methods)
        {
            var body = method.BodySource ?? "";
            CollectMatchKeys(body, names);
            Add(DispatchValue, body, names);
            Add(CmdMessage, body, names);
            Add(TypeTag, body, names);
            Add(MsgEquals, body, names);
        }

        return names.OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    public static bool Contains(IReadOnlyList<string>? names, string symbol)
        => names is not null && names.Contains(symbol, StringComparer.Ordinal);

    public static string Pascal(string symbol)
    {
        if (symbol.Length == 0) return symbol;
        return char.ToUpperInvariant(symbol[0]) + symbol[1..];
    }

    private static readonly HashSet<string> CSharpReservedMembers = new(StringComparer.Ordinal)
    {
        "Name", "Equals", "GetHashCode", "GetType", "ToString", "MemberwiseClone", "ReferenceEquals"
    };

    /// <summary><c>#name</c> → <c>Msg.Name_</c>: a static field cannot share a name with <c>Msg.Name</c> or an object member.</summary>
    public static string CSharpMember(string symbol)
    {
        var pascal = Pascal(symbol);
        return CSharpReservedMembers.Contains(pascal) ? pascal + "_" : pascal;
    }

    public static void EmitKotlin(StringBuilder sb, IReadOnlyList<string> names)
    {
        if (names.Count == 0) return;
        sb.AppendLine("sealed class Msg {");
        foreach (var name in names)
            sb.AppendLine($"    data object {Pascal(name)} : Msg()");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    public static void EmitSwift(StringBuilder sb, IReadOnlyList<string> names)
    {
        if (names.Count == 0) return;
        sb.AppendLine("public enum Msg: Equatable {");
        foreach (var name in names)
            sb.AppendLine($"    case {name}");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    public static void EmitCSharp(StringBuilder sb, IReadOnlyList<string> names)
    {
        if (names.Count == 0) return;
        sb.AppendLine("public sealed class Msg : ITalkDSLSymbolName");
        sb.AppendLine("{");
        sb.AppendLine("    private Msg(string name) { Name = name; }");
        sb.AppendLine("    public string Name { get; }");
        sb.AppendLine("    public override string ToString() => \"#\" + Name;");
        foreach (var name in names)
        {
            sb.Append("    public static readonly Msg ").Append(CSharpMember(name))
                .Append(" = new(\"").Append(name).AppendLine("\");");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void Add(Regex pattern, string body, HashSet<string> names)
    {
        foreach (Match match in pattern.Matches(body))
        {
            var name = match.Groups[1].Value;
            if (name != "_")
                names.Add(name);
        }
    }

    private static void CollectMatchKeys(string body, HashSet<string> names)
    {
        foreach (Match start in MatchDict.Matches(body))
        {
            var close = FindDictClose(body, start.Index + start.Length - 1);
            if (close < 0) continue;
            var inner = body[(start.Index + start.Length)..close];
            foreach (Match key in MatchKey.Matches(inner))
            {
                var name = key.Groups[1].Value;
                if (name != "_")
                    names.Add(name);
            }
        }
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
}
