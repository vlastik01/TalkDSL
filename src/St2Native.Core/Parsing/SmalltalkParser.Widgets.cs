using System.Text.RegularExpressions;
using St2Native.Core.Workspace;

namespace St2Native.Core.Parsing;

public partial class SmalltalkParser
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

    /// <summary>
    /// Built-in SmallSharp-UI classes. <c>Flyout</c> is included so <c>Flyout new</c>
    /// parses as a UI widget node.
    /// </summary>
    public static bool IsUiWidgetClass(string name)
        => name.Equals("Flyout", StringComparison.Ordinal) || BuiltInClassCatalog.IsWidgetClass(name);

    /// <summary>
    /// Parse a <c>Widget new</c> cascade. <c>flyout:</c> and <c>detail:</c> land in
    /// <c>Children[0]</c> and <c>Children[1]</c> even when <c>detail:</c> is sent first.
    /// <c>isOpen:</c>, <c>paneWidth:</c>, and <c>onDismiss:</c> stay in <c>Properties</c>,
    /// including a block such as <c>[ dispatch value: #closeFlyout ]</c>.
    /// Nested parentheses, brackets, braces, blocks, comments, and string literals
    /// are not treated as cascade separators. <c>; yourself</c> ends the cascade.
    /// </summary>
    public static UiWidgetParseResult ParseWidgetExpression(string expr, Func<string, bool>? isKnownWidgetKind = null)
    {
        isKnownWidgetKind ??= IsUiWidgetClass;
        var trimmed = StripOuterParens(StripLeadingCommentsAndPragmas(expr).Trim());
        if (string.IsNullOrWhiteSpace(trimmed))
            return new UiWidgetParseResult(false, null, "Empty widget expression.");

        var m = WidgetNewPrefixRegex.Match(trimmed);
        if (!m.Success)
        {
            return new UiWidgetParseResult(
                false,
                null,
                $"Expected '<WidgetClass> new ...' expression, got: {Truncate(trimmed, 80)}");
        }

        var kind = m.Groups["kind"].Value;
        if (isKnownWidgetKind is not null && !isKnownWidgetKind(kind))
        {
            return new UiWidgetParseResult(
                false,
                null,
                $"Class '{kind}' is not a built-in SmallSharp-UI widget.");
        }

        var node = new UiWidgetNode { Kind = kind };
        var rest = m.Groups["rest"].Success ? m.Groups["rest"].Value.Trim() : string.Empty;
        if (string.IsNullOrEmpty(rest))
            return new UiWidgetParseResult(true, node, null);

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
                return new UiWidgetParseResult(
                    false,
                    null,
                    $"Could not parse widget cascade message: {Truncate(seg, 80)}");
            }

            var key = kwMatch.Groups["key"].Value;
            var val = kwMatch.Groups["val"].Value.Trim();

            if (key.Equals("add", StringComparison.Ordinal))
            {
                var childRes = ParseWidgetExpression(val, isKnownWidgetKind);
                if (!childRes.Success || childRes.Root is null)
                    return new UiWidgetParseResult(false, null, $"Invalid child widget in 'add:': {childRes.Error}");
                node.Children.Add(childRes.Root);
            }
            else if (TryChildSlot(key, out var slot))
            {
                var childRes = ParseWidgetExpression(val, isKnownWidgetKind);
                if (!childRes.Success || childRes.Root is null)
                    return new UiWidgetParseResult(false, null, $"Invalid child widget in '{key}:': {childRes.Error}");
                SetChildSlot(node, slot, childRes.Root);
            }
            else if (key is "isOpen" or "paneWidth" or "onDismiss")
            {
                node.Properties[key] = val;
            }
            else
            {
                node.Properties[key] = val;
            }
        }

        return new UiWidgetParseResult(true, node, null);
    }

    private static bool TryChildSlot(string key, out int slot)
    {
        if (key.Equals("flyout", StringComparison.Ordinal))
        {
            slot = 0;
            return true;
        }

        if (key.Equals("detail", StringComparison.Ordinal))
        {
            slot = 1;
            return true;
        }

        slot = -1;
        return false;
    }

    private static void SetChildSlot(UiWidgetNode node, int index, UiWidgetNode child)
    {
        while (node.Children.Count <= index)
            node.Children.Add(new UiWidgetNode());
        node.Children[index] = child;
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
