using System.Text;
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
    /// Built-in TalkDSL-UI classes. <c>Flyout</c> is included so <c>Flyout new</c>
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
    /// <summary>
    /// A view return: a widget cascade, a <c>self helper: model dispatch: dispatch</c> call,
    /// or a <c>match:</c> screen switch whose arms are either.
    /// </summary>
    public static UiWidgetParseResult ParseViewExpression(string expr, Func<string, bool>? isKnownWidgetKind = null)
    {
        isKnownWidgetKind ??= IsUiWidgetClass;
        var trimmed = StripOuterParens(StripLeadingCommentsAndPragmas(expr).Trim()).TrimEnd('.').Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return new UiWidgetParseResult(false, null, "Empty widget expression.");
        if (TrySplitTopLevelMatch(trimmed, out var receiver, out var dictBody))
            return ParseScreenMatch(receiver, dictBody, isKnownWidgetKind);
        return ParseWidgetExpression(trimmed, isKnownWidgetKind, allowViewCalls: true);
    }

    public static UiWidgetParseResult ParseWidgetExpression(string expr, Func<string, bool>? isKnownWidgetKind = null, bool allowViewCalls = false)
    {
        isKnownWidgetKind ??= IsUiWidgetClass;
        var trimmed = StripOuterParens(StripLeadingCommentsAndPragmas(expr).Trim());
        if (string.IsNullOrWhiteSpace(trimmed))
            return new UiWidgetParseResult(false, null, "Empty widget expression.");

        if (allowViewCalls && TryParseSelfCall(trimmed, out var call, out var selector))
        {
            var link = new UiWidgetNode { Kind = "MethodLink" };
            link.Properties["call"] = call;
            link.Properties["selector"] = selector;
            return new UiWidgetParseResult(true, link, null);
        }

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
                $"Class '{kind}' is not a built-in TalkDSL-UI widget.");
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
                var childRes = ParseWidgetExpression(val, isKnownWidgetKind, allowViewCalls);
                if (!childRes.Success || childRes.Root is null)
                    return new UiWidgetParseResult(false, null, $"Invalid child widget in 'add:': {childRes.Error}");
                node.Children.Add(childRes.Root);
            }
            else if (TryChildSlot(key, out var slot))
            {
                var childRes = ParseWidgetExpression(val, isKnownWidgetKind, allowViewCalls);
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

    private static bool TrySplitTopLevelMatch(string text, out string receiver, out string dictBody)
    {
        receiver = "";
        dictBody = "";
        bool inString = false, inComment = false;
        int paren = 0, bracket = 0, brace = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (!AdvanceLexical(text, ref i, ref inString, ref inComment, c))
                continue;
            if (inString || inComment) continue;
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (paren == 0 && bracket == 0 && brace == 0 &&
                     i + 7 <= text.Length && text.AsSpan(i, 7).SequenceEqual(" match:"))
            {
                receiver = text[..i].Trim();
                dictBody = text[(i + 7)..].Trim();
                return receiver.Length > 0 && dictBody.StartsWith("#{", StringComparison.Ordinal);
            }
        }
        return false;
    }

    private static UiWidgetParseResult ParseScreenMatch(string receiver, string dictBody, Func<string, bool> isKnownWidgetKind)
    {
        var inner = dictBody.Trim();
        if (inner.StartsWith("#{", StringComparison.Ordinal))
            inner = inner[2..];
        if (inner.EndsWith('}'))
            inner = inner[..^1];

        var node = new UiWidgetNode { Kind = "ScreenMatch" };
        node.Properties["receiver"] = receiver.Trim();
        foreach (var part in SplitTopLevel(inner, '.'))
        {
            var seg = part.Trim();
            if (seg.Length == 0) continue;
            if (!TryParseMatchBranch(seg, out var key, out var blockBody))
            {
                return new UiWidgetParseResult(false, null, $"Could not parse match arm: {Truncate(seg, 80)}");
            }

            var child = ParseViewExpression(blockBody, isKnownWidgetKind);
            if (!child.Success || child.Root is null)
                return new UiWidgetParseResult(false, null, child.Error ?? "Invalid match arm.");
            child.Root.Properties["matchKey"] = key;
            node.Children.Add(child.Root);
        }

        if (node.Children.Count == 0)
            return new UiWidgetParseResult(false, null, "match: dictionary has no arms.");
        return new UiWidgetParseResult(true, node, null);
    }

    private static bool TryParseMatchBranch(string seg, out string key, out string blockBody)
    {
        key = "";
        blockBody = "";
        var arrow = seg.IndexOf("->", StringComparison.Ordinal);
        if (arrow <= 0) return false;
        key = seg[..arrow].Trim();
        if (!key.StartsWith('#')) return false;
        var rest = seg[(arrow + 2)..].Trim();
        if (rest.Length < 2 || rest[0] != '[') return false;
        int depth = 0;
        bool inString = false, inComment = false;
        int close = -1;
        for (int i = 0; i < rest.Length; i++)
        {
            char c = rest[i];
            if (!AdvanceLexical(rest, ref i, ref inString, ref inComment, c))
                continue;
            if (inString || inComment) continue;
            if (c == '[') depth++;
            else if (c == ']')
            {
                depth--;
                if (depth == 0)
                {
                    close = i;
                    break;
                }
            }
        }
        if (close < 1) return false;
        blockBody = rest[1..close].Trim();
        return blockBody.Length > 0;
    }

    private static bool TryParseSelfCall(string expr, out string call, out string selector)
    {
        call = "";
        selector = "";
        var s = expr.Trim();
        if (!s.StartsWith("self", StringComparison.Ordinal)) return false;
        if (s.Length > 4 && !char.IsWhiteSpace(s[4])) return false;
        if (SplitTopLevel(s, ';').Count(part => !string.IsNullOrWhiteSpace(part)) > 1) return false;

        var message = s[4..].Trim();
        if (message.Length == 0) return false;
        var sb = new StringBuilder();
        bool inString = false, inComment = false;
        int paren = 0, bracket = 0, brace = 0;
        for (int i = 0; i < message.Length; i++)
        {
            char c = message[i];
            if (!AdvanceLexical(message, ref i, ref inString, ref inComment, c))
                continue;
            if (inString || inComment) continue;
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (c == ':' && paren == 0 && bracket == 0 && brace == 0)
            {
                int k = i - 1;
                while (k >= 0 && (char.IsLetterOrDigit(message[k]) || message[k] == '_'))
                    k--;
                if (k < 0 || char.IsWhiteSpace(message[k]))
                {
                    var kw = message[(k + 1)..(i + 1)];
                    if (kw.Length > 1)
                        sb.Append(kw);
                }
            }
        }

        if (sb.Length == 0) return false;
        call = s;
        selector = sb.ToString();
        return true;
    }

    private static bool AdvanceLexical(string text, ref int i, ref bool inString, ref bool inComment, char c)
    {
        if (!inComment && c == '\'')
        {
            if (inString && i + 1 < text.Length && text[i + 1] == '\'')
            {
                i++;
                return false;
            }
            inString = !inString;
            return false;
        }
        if (!inString && c == '"')
        {
            inComment = !inComment;
            return false;
        }
        return true;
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
