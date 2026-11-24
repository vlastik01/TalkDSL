using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Parsing;

public static class PharoImporter
{
    private static readonly Regex TonelClassHeaderRegex = new(
        @"Class\s*{(?<meta>[^}]*)}",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TonelMethodRegex = new(
        @"(?:\{\s*#category\s*:\s*'(?<cat>[^']+)'\s*\}\s*)?(?<cls>[A-Za-z0-9_]+)\s+(?<kind>class\s+>>|>>)\s*(?<sig>[^\[]+)\[",
        RegexOptions.Compiled);

    private static readonly Regex ChunkClassDefRegex = new(
        @"(?<super>[A-Za-z0-9_.]+)\s+subclass:\s*#(?<name>[A-Za-z0-9_]+)\s+instanceVariableNames:\s*'(?<ivars>[^']*)'\s+classVariableNames:\s*'(?<cvars>[^']*)'",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex ChunkMethodsHeaderRegex = new(
        @"^(?<cls>[A-Za-z0-9_]+)(?<kind>\s+class)?\s+methodsFor:\s*'(?<cat>[^']+)'",
        RegexOptions.Compiled | RegexOptions.Singleline);

    public static bool IsTonelFormat(string content) =>
        TonelClassHeaderRegex.IsMatch(content) || Regex.IsMatch(content, @"\{\s*#category\s*:");

    public static bool IsChunkFormat(string content) =>
        !IsTonelFormat(content) && content.Contains('!') && ChunkMethodsHeaderRegex.IsMatch(content.Replace("!", "\n"));

    public static string ConvertToSmallSharp(string rawContent)
    {
        if (IsTonelFormat(rawContent)) return ConvertTonel(rawContent);
        if (IsChunkFormat(rawContent)) return ConvertChunk(rawContent);
        return rawContent;
    }

    public static string ConvertTonel(string content)
    {
        var sb = new StringBuilder();
        var classMatch = TonelClassHeaderRegex.Match(content);
        if (classMatch.Success)
        {
            var meta = classMatch.Groups["meta"].Value;
            var name = ExtractTonelSymbol(meta, "name") ?? "ImportedPharoClass";
            var superName = ExtractTonelSymbol(meta, "superclass") ?? "SmalltalkObject";
            if (superName == "Object") superName = "SmalltalkObject";
            var ivars = ExtractTonelArray(meta, "instVars");
            var cvars = ExtractTonelArray(meta, "classVars");

            sb.AppendLine($"{superName} subclass: #{name}");
            sb.AppendLine($"    instanceVariableNames: '{string.Join(" ", ivars)}'");
            sb.AppendLine($"    classVariableNames: '{string.Join(" ", cvars)}'.");
            sb.AppendLine();
        }

        var seenMethods = new Dictionary<string, string>();
        var methodOrder = new List<string>();

        foreach (Match m in TonelMethodRegex.Matches(content))
        {
            var category = m.Groups["cat"].Success ? m.Groups["cat"].Value.Trim() : "pharo-imported";
            var cls = m.Groups["cls"].Value.Trim();
            var kind = m.Groups["kind"].Value.Trim();
            var sig = m.Groups["sig"].Value.Trim();

            int bodyStart = m.Index + m.Length;
            int bodyEnd = FindMatchingBracket(content, bodyStart);
            if (bodyEnd < 0) continue;

            var body = content.Substring(bodyStart, bodyEnd - bodyStart).Trim();
            var methodBlock = new StringBuilder();
            methodBlock.AppendLine($"{cls} {kind} {sig} [");
            methodBlock.AppendLine($"    <protocol: '{category}'>");
            foreach (var line in body.Split('\n'))
                if (!string.IsNullOrWhiteSpace(line))
                    methodBlock.AppendLine($"    {line.Trim()}");
            methodBlock.AppendLine("]");

            var key = $"{cls}|{kind}|{NormalizeSelectorFromSignature(sig)}";
            if (!seenMethods.ContainsKey(key)) methodOrder.Add(key);
            seenMethods[key] = methodBlock.ToString();
        }

        foreach (var key in methodOrder)
            sb.AppendLine(seenMethods[key]);

        return sb.ToString().Trim() + Environment.NewLine;
    }

    public static string ConvertChunk(string content)
    {
        var sb = new StringBuilder();
        var chunks = SplitChunks(content);
        var seenClasses = new Dictionary<string, string>();
        var classOrder = new List<string>();
        var seenMethods = new Dictionary<string, string>();
        var methodOrder = new List<string>();

        string? currentClass = null;
        bool currentIsClassSide = false;
        string currentCategory = "pharo-imported";
        bool readingMethods = false;

        foreach (var rawChunk in chunks)
        {
            var chunk = rawChunk.Trim();
            if (string.IsNullOrEmpty(chunk)) { readingMethods = false; continue; }

            var clsMatch = ChunkClassDefRegex.Match(chunk);
            if (clsMatch.Success && !readingMethods)
            {
                var superName = clsMatch.Groups["super"].Value.Trim();
                if (superName == "Object") superName = "SmalltalkObject";
                var name = clsMatch.Groups["name"].Value.Trim();
                var def = $"{superName} subclass: #{name}\n" +
                          $"    instanceVariableNames: '{clsMatch.Groups["ivars"].Value.Trim()}'\n" +
                          $"    classVariableNames: '{clsMatch.Groups["cvars"].Value.Trim()}'.\n";
                if (!seenClasses.ContainsKey(name)) classOrder.Add(name);
                seenClasses[name] = def;
                continue;
            }

            var hdrMatch = ChunkMethodsHeaderRegex.Match(chunk);
            if (hdrMatch.Success)
            {
                currentClass = hdrMatch.Groups["cls"].Value.Trim();
                currentIsClassSide = hdrMatch.Groups["kind"].Success;
                currentCategory = hdrMatch.Groups["cat"].Value.Trim();
                readingMethods = true;
                continue;
            }

            if (readingMethods && currentClass is not null)
            {
                var lines = chunk.Replace("\r\n", "\n").Split('\n');
                var sigLine = lines[0].Trim();
                var kindToken = currentIsClassSide ? "class >>" : ">>";

                var methodBlock = new StringBuilder();
                methodBlock.AppendLine($"{currentClass} {kindToken} {sigLine} [");
                methodBlock.AppendLine($"    <protocol: '{currentCategory}'>");
                foreach (var bl in lines.Skip(1))
                    if (!string.IsNullOrWhiteSpace(bl))
                        methodBlock.AppendLine($"    {bl.Trim()}");
                methodBlock.AppendLine("]");

                var key = $"{currentClass}|{kindToken}|{NormalizeSelectorFromSignature(sigLine)}";
                if (!seenMethods.ContainsKey(key)) methodOrder.Add(key);
                seenMethods[key] = methodBlock.ToString();
            }
        }

        foreach (var cName in classOrder) sb.AppendLine(seenClasses[cName]);
        foreach (var mKey in methodOrder) sb.AppendLine(seenMethods[mKey]);
        return sb.ToString().Trim() + Environment.NewLine;
    }

    private static string NormalizeSelectorFromSignature(string sig)
    {
        var parts = sig.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && !parts[0].Contains(':')) return parts[0];
        var selector = new StringBuilder();
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].EndsWith(':')) { selector.Append(parts[i]); i++; }
        return selector.ToString();
    }

    private static List<string> SplitChunks(string content)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool inString = false, inComment = false;
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (!inComment && c == '\'') { inString = !inString; current.Append(c); continue; }
            if (!inString && c == '"') { inComment = !inComment; current.Append(c); continue; }
            if (!inString && !inComment && c == '!')
            {
                if (i + 1 < content.Length && content[i + 1] == '!') { current.Append('!'); i++; continue; }
                result.Add(current.ToString());
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        if (current.Length > 0) result.Add(current.ToString());
        return result;
    }

    private static string? ExtractTonelSymbol(string meta, string key)
    {
        var m = Regex.Match(meta, $@"#{Regex.Escape(key)}\s*:\s*#(?<val>[A-Za-z0-9_]+)");
        return m.Success ? m.Groups["val"].Value : null;
    }

    private static List<string> ExtractTonelArray(string meta, string key)
    {
        var m = Regex.Match(meta, $@"#{Regex.Escape(key)}\s*:\s*\[(?<items>[^\]]*)\]");
        return !m.Success ? new List<string>() : Regex.Matches(m.Groups["items"].Value, @"'([^']+)'").Select(x => x.Groups[1].Value).ToList();
    }

    private static int FindMatchingBracket(string text, int startAfterOpen)
    {
        int depth = 1;
        bool inString = false, inComment = false;
        for (int i = startAfterOpen; i < text.Length; i++)
        {
            char c = text[i];
            if (!inComment && c == '\'') { inString = !inString; continue; }
            if (!inString && c == '"') { inComment = !inComment; continue; }
            if (inString || inComment) continue;
            if (c == '[') depth++;
            else if (c == ']' && --depth == 0) return i;
        }
        return -1;
    }
}
