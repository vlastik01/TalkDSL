using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Workspace;

namespace St2Native.Core.Designer;

public sealed record ViewTreeParseResult(
    bool Success,
    DesignerWidgetNode? Root,
    string? Error,
    bool IsDynamicOverride = false);

public static class ViewTreeParser
{
    private static readonly Regex WidgetNewPrefixRegex = new(
        @"^(?<kind>[A-Z][A-Za-z0-9_]*)\s+new(?:\s+(?<rest>.*))?$",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex SingleKeywordRegex = new(
        @"^(?<key>[a-zA-Z_][A-Za-z0-9_]*):\s*(?<val>.+)$",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex UnaryFlagRegex = new(
        @"^(?<flag>[a-zA-Z_][A-Za-z0-9_]*)$",
        RegexOptions.Compiled);

    public static ViewTreeParseResult ParseMethod(MethodNode method)
        => ParseBody(method.BodySource);

    public static ViewTreeParseResult ParseBody(string bodySource)
    {
        if (string.IsNullOrWhiteSpace(bodySource))
            return new ViewTreeParseResult(false, null, "Method body is empty.");

        var cleaned = StripLeadingCommentsAndPragmas(bodySource).Trim();
        if (cleaned.StartsWith('|'))
        {
            var closePipe = cleaned.IndexOf('|', 1);
            if (closePipe > 0)
                cleaned = cleaned[(closePipe + 1)..].Trim();
        }

        // Find the returned expression (usually starts with `^`).
        var returnExpr = ExtractReturnExpression(cleaned);
        if (string.IsNullOrWhiteSpace(returnExpr))
            return new ViewTreeParseResult(false, null, "No widget return expression (^ ...) found in view:dispatch:.");

        var unwrapped = StripOuterParens(returnExpr.Trim().TrimEnd('.').Trim());
        if (unwrapped.StartsWith("super ", StringComparison.Ordinal) ||
            unwrapped.StartsWith("(super ", StringComparison.Ordinal))
        {
            return new ViewTreeParseResult(
                false,
                null,
                "This view:dispatch: delegates to 'super view:dispatch:'. You can preview it live or replace it with a standalone editable root stack.",
                IsDynamicOverride: true);
        }

        return ParseWidgetExpression(unwrapped);
    }

    public static ViewTreeParseResult ParseWidgetExpression(string expr)
    {
        var trimmed = StripOuterParens(StripLeadingCommentsAndPragmas(expr).Trim());
        if (string.IsNullOrWhiteSpace(trimmed))
            return new ViewTreeParseResult(false, null, "Empty widget expression.");

        var m = WidgetNewPrefixRegex.Match(trimmed);
        if (!m.Success)
        {
            return new ViewTreeParseResult(
                false,
                null,
                $"Expected '<WidgetClass> new ...' expression, got: {Truncate(trimmed, 80)}");
        }

        var kind = m.Groups["kind"].Value;
        if (!DesignerWidgetCatalog.IsKnownWidgetKind(kind))
        {
            return new ViewTreeParseResult(
                false,
                null,
                $"Class '{kind}' is not a built-in SmallSharp-UI widget.");
        }

        var node = new DesignerWidgetNode { Kind = kind };
        var rest = m.Groups["rest"].Success ? m.Groups["rest"].Value.Trim() : string.Empty;
        if (string.IsNullOrEmpty(rest))
            return new ViewTreeParseResult(true, node, null);

        var segments = SplitTopLevel(rest, ';');
        foreach (var rawSeg in segments)
        {
            var seg = StripLeadingCommentsAndPragmas(rawSeg).Trim();
            if (string.IsNullOrEmpty(seg)) continue;

            if (seg.Equals("yourself", StringComparison.Ordinal))
                continue;

            var flagMatch = UnaryFlagRegex.Match(seg);
            if (flagMatch.Success)
            {
                node.Flags.Add(flagMatch.Groups["flag"].Value);
                continue;
            }

            var kwMatch = SingleKeywordRegex.Match(seg);
            if (!kwMatch.Success)
            {
                return new ViewTreeParseResult(
                    false,
                    null,
                    $"Could not parse widget cascade message: {Truncate(seg, 80)}");
            }

            var key = kwMatch.Groups["key"].Value;
            var val = kwMatch.Groups["val"].Value.Trim();

            if (key.Equals("add", StringComparison.Ordinal))
            {
                var childRes = ParseWidgetExpression(val);
                if (!childRes.Success || childRes.Root is null)
                    return new ViewTreeParseResult(false, null, $"Invalid child widget in 'add:': {childRes.Error}");
                node.Children.Add(childRes.Root);
            }
            else
            {
                node.Properties[key] = val;
            }
        }

        return new ViewTreeParseResult(true, node, null);
    }

    public static MvuAppMetadata ExtractMvuMetadata(SmalltalkWorkspace workspace, string className)
    {
        var modelKeys = new SortedSet<string>(StringComparer.Ordinal);
        var messageSymbols = new SortedSet<string>(StringComparer.Ordinal);

        // Walk inheritance chain so subclasses inherit init keys & update messages.
        var chain = GetInheritanceChain(workspace, className);
        foreach (var clsName in chain)
        {
            var initMethod = workspace.AllMethods.FirstOrDefault(m =>
                m.ClassName == clsName && !m.IsClassSide && m.Selector == "init");
            if (initMethod is not null)
            {
                foreach (Match km in Regex.Matches(initMethod.BodySource, @"#([a-zA-Z_][A-Za-z0-9_]*)\s*->"))
                    modelKeys.Add(km.Groups[1].Value);
            }

            var updateMethod = workspace.AllMethods.FirstOrDefault(m =>
                m.ClassName == clsName && !m.IsClassSide && m.Selector == "update:model:");
            if (updateMethod is not null)
            {
                // #msg -> [ ... ] inside match:
                foreach (Match mm in Regex.Matches(updateMethod.BodySource, @"#([a-zA-Z_][A-Za-z0-9_]*)\s*->\s*\["))
                {
                    var sym = mm.Groups[1].Value;
                    if (sym != "_") messageSymbols.Add(sym);
                }

                // (msg == #increment)
                foreach (Match eqm in Regex.Matches(updateMethod.BodySource, @"\bmsg(?:Type)?\s*==\s*#([a-zA-Z_][A-Za-z0-9_]*)"))
                    messageSymbols.Add(eqm.Groups[1].Value);

                // model at: #key
                foreach (Match am in Regex.Matches(updateMethod.BodySource, @"\bmodel\s+at:\s*#([a-zA-Z_][A-Za-z0-9_]*)"))
                    modelKeys.Add(am.Groups[1].Value);
            }
        }

        // Also evaluate init if available to capture dynamically constructed dictionary keys.
        try
        {
            using (workspace.Interpreter.Debugger.Suspend())
            {
                var inst = workspace.Interpreter.Instantiate(className);
                var rawInit = workspace.Interpreter.SendMessage(inst, "init");
                var (initModel, _) = Interpreter.StTransition.Unwrap(rawInit);
                if (initModel is IDictionary<object, object?> dict)
                {
                    foreach (var key in dict.Keys)
                    {
                        var k = key?.ToString()?.TrimStart('#');
                        if (!string.IsNullOrWhiteSpace(k))
                            modelKeys.Add(k);
                    }
                }
            }
        }
        catch
        {
        }

        return new MvuAppMetadata(className, modelKeys.ToList(), messageSymbols.ToList());
    }

    private static List<string> GetInheritanceChain(SmalltalkWorkspace workspace, string startClassName)
    {
        var chain = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? curr = startClassName;
        while (!string.IsNullOrWhiteSpace(curr) && visited.Add(curr))
        {
            chain.Add(curr);
            var cls = workspace.Classes.FirstOrDefault(c => c.Name == curr);
            curr = cls?.SuperclassName;
        }
        return chain;
    }

    private static string ExtractReturnExpression(string body)
    {
        bool inString = false;
        bool inComment = false;
        int paren = 0, bracket = 0, brace = 0;

        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (!inComment && c == '\'')
            {
                if (inString && i + 1 < body.Length && body[i + 1] == '\'') { i++; continue; }
                inString = !inString;
                continue;
            }
            if (!inString && c == '"')
            {
                inComment = !inComment;
                continue;
            }
            if (inString || inComment) continue;

            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (c == '^' && paren == 0 && bracket == 0 && brace == 0)
            {
                return body[(i + 1)..].Trim();
            }
        }

        // Fallback: treat entire body as expression if no explicit caret.
        return body.Trim();
    }

    private static List<string> SplitTopLevel(string text, char separator)
    {
        var result = new List<string>();
        int start = 0;
        bool inString = false;
        bool inComment = false;
        int paren = 0, bracket = 0, brace = 0;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (!inComment && c == '\'')
            {
                if (inString && i + 1 < text.Length && text[i + 1] == '\'') { i++; continue; }
                inString = !inString;
                continue;
            }
            if (!inString && c == '"')
            {
                inComment = !inComment;
                continue;
            }
            if (inString || inComment) continue;

            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (c == separator && paren == 0 && bracket == 0 && brace == 0)
            {
                result.Add(text[start..i]);
                start = i + 1;
            }
        }

        if (start <= text.Length)
            result.Add(text[start..]);
        return result;
    }

    private static string StripOuterParens(string text)
    {
        var s = text.Trim();
        while (s.Length >= 2 && s[0] == '(' && s[^1] == ')')
        {
            bool wrapsWhole = true;
            bool inString = false;
            bool inComment = false;
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!inComment && c == '\'')
                {
                    if (inString && i + 1 < s.Length && s[i + 1] == '\'') { i++; continue; }
                    inString = !inString;
                    continue;
                }
                if (!inString && c == '"') { inComment = !inComment; continue; }
                if (inString || inComment) continue;

                if (c == '(') depth++;
                else if (c == ')')
                {
                    depth--;
                    if (depth == 0 && i < s.Length - 1)
                    {
                        wrapsWhole = false;
                        break;
                    }
                }
            }
            if (!wrapsWhole) break;
            s = s[1..^1].Trim();
        }
        return s;
    }

    private static string StripLeadingCommentsAndPragmas(string text)
    {
        var s = text.TrimStart();
        while (true)
        {
            if (s.StartsWith('"'))
            {
                var end = s.IndexOf('"', 1);
                if (end > 0)
                {
                    s = s[(end + 1)..].TrimStart();
                    continue;
                }
            }
            if (s.StartsWith("<protocol:", StringComparison.Ordinal))
            {
                var end = s.IndexOf('>');
                if (end > 0)
                {
                    s = s[(end + 1)..].TrimStart();
                    continue;
                }
            }
            break;
        }
        return s;
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..(max - 3)] + "...";
}
