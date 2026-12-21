using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Workspace;

/// <summary>
/// Classic Smalltalk-style implementors / senders queries over workspace + built-in methods.
/// Senders use a conservative source scan of method bodies (not a full message AST).
/// </summary>
public static class SelectorBrowser
{
    private static readonly HashSet<char> BinarySelectorChars = new("+-*/\\~<>=@%|&?,!");

    public static string? NormalizeSelector(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var s = raw.Trim();
        var gt = s.LastIndexOf(">>", StringComparison.Ordinal);
        if (gt >= 0)
            s = s[(gt + 2)..].Trim();

        if (s.StartsWith('#'))
            s = s[1..].Trim();

        // Drop trailing parameter names from a method header selection:
        // "allConditionOn: model" → "allConditionOn:"
        if (s.Contains(' ') || s.Contains('\t'))
        {
            var rebuilt = TryRebuildKeywordSelector(s);
            if (rebuilt is null)
                return null;
            s = rebuilt;
        }

        if (s.Length == 0)
            return null;

        if (IsBinarySelector(s))
            return s;

        if (!IsPlausibleIdentifierSelector(s))
            return null;

        return s;
    }

    /// <summary>
    /// Resolve a selector from an explicit selection, or from the token under <paramref name="caretOffset"/>.
    /// </summary>
    public static string? ResolveSelector(string text, string? selectedText, int caretOffset)
    {
        var fromSelection = NormalizeSelector(selectedText);
        if (fromSelection is not null)
            return fromSelection;

        return NormalizeSelector(ExtractTokenAt(text, caretOffset));
    }

    /// <summary>
    /// Resolve a workspace or built-in class name from an explicit selection, or from the
    /// identifier under <paramref name="caretOffset"/>. Returns null for non-class tokens.
    /// </summary>
    public static string? ResolveClassName(SmalltalkWorkspace? workspace, string text, string? selectedText, int caretOffset)
    {
        var raw = string.IsNullOrWhiteSpace(selectedText)
            ? ExtractTokenAt(text, caretOffset)
            : selectedText.Trim();
        if (string.IsNullOrEmpty(raw))
            return null;

        var name = raw.TrimStart('#').TrimEnd(':');
        if (name.EndsWith(" class", StringComparison.Ordinal))
            name = name[..^" class".Length].TrimEnd();
        if (name.Length == 0 || !char.IsUpper(name[0]) || !name.All(IsIdentifierChar))
            return null;

        if (BuiltInClassCatalog.TryGet(name, out _))
            return name;
        return workspace?.Classes.Any(c => string.Equals(c.Name, name, StringComparison.Ordinal)) == true
            ? name
            : null;
    }

    public static IReadOnlyList<MethodNode> FindImplementors(SmalltalkWorkspace workspace, string selector)
    {
        var key = NormalizeSelector(selector);
        if (key is null)
            return Array.Empty<MethodNode>();

        var results = new List<MethodNode>();
        foreach (var m in workspace.AllMethods)
        {
            if (string.Equals(m.Selector, key, StringComparison.Ordinal))
                results.Add(m);
        }

        foreach (var builtIn in BuiltInClassCatalog.All)
        {
            foreach (var m in builtIn.Methods)
            {
                if (string.Equals(m.Selector, key, StringComparison.Ordinal))
                    results.Add(m);
            }
        }

        return results
            .OrderBy(m => m.ClassName, StringComparer.Ordinal)
            .ThenBy(m => m.IsClassSide)
            .ThenBy(m => m.Selector, StringComparer.Ordinal)
            .ToList();
    }

    public static IReadOnlyList<MethodNode> FindSenders(SmalltalkWorkspace workspace, string selector)
    {
        var key = NormalizeSelector(selector);
        if (key is null)
            return Array.Empty<MethodNode>();

        var pattern = BuildSendPattern(key);
        if (pattern is null)
            return Array.Empty<MethodNode>();

        var results = new List<MethodNode>();
        foreach (var m in workspace.AllMethods)
        {
            var body = m.BodySource ?? string.Empty;
            if (body.Length == 0)
                continue;
            if (pattern.IsMatch(body))
                results.Add(m);
        }

        foreach (var builtIn in BuiltInClassCatalog.All)
        {
            foreach (var m in builtIn.Methods)
            {
                var body = m.BodySource ?? string.Empty;
                if (body.Length == 0)
                    continue;
                if (pattern.IsMatch(body))
                    results.Add(m);
            }
        }

        return results
            .OrderBy(m => m.ClassName, StringComparer.Ordinal)
            .ThenBy(m => m.IsClassSide)
            .ThenBy(m => m.Selector, StringComparer.Ordinal)
            .ToList();
    }

    public static string? ExtractTokenAt(string text, int caretOffset)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        var i = Math.Clamp(caretOffset, 0, text.Length);
        // Prefer the character left of the caret when sitting on a boundary.
        if (i > 0 && (i == text.Length || !IsSelectorBodyChar(text[i])))
            i--;

        if (i < 0 || i >= text.Length)
            return null;

        if (IsBinarySelectorChar(text[i]))
        {
            var start = i;
            while (start > 0 && IsBinarySelectorChar(text[start - 1]))
                start--;
            var end = i + 1;
            while (end < text.Length && IsBinarySelectorChar(text[end]))
                end++;
            return text[start..end];
        }

        if (!IsIdentifierChar(text[i]) && text[i] != ':')
            return null;

        var left = i;
        while (left > 0 && IsIdentifierChar(text[left - 1]))
            left--;

        var right = i + 1;
        while (right < text.Length && (IsIdentifierChar(text[right]) || text[right] == ':'))
            right++;

        // Trim a trailing ':'-run only when it continues a keyword selector,
        // but keep interior colons: at:put:
        var token = text[left..right];
        if (token.Length == 0)
            return null;

        // If we landed only on ':' characters, expand left into the keyword.
        if (token.All(c => c == ':'))
            return null;

        return token;
    }

    private static string? TryRebuildKeywordSelector(string headerish)
    {
        // "at: key put: value" → "at:put:"
        // "allConditionOn: model" → "allConditionOn:"
        var parts = headerish.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return null;

        var keywords = new List<string>();
        for (var idx = 0; idx < parts.Length; idx++)
        {
            var part = parts[idx];
            if (!part.EndsWith(':'))
            {
                // Parameter name — skip
                if (keywords.Count == 0)
                    return null;
                continue;
            }

            var name = part.TrimEnd(':');
            if (name.Length == 0 || !name.All(IsIdentifierChar))
                return null;
            keywords.Add(part);
        }

        return keywords.Count == 0 ? null : string.Concat(keywords);
    }

    private static bool IsPlausibleIdentifierSelector(string s)
    {
        if (IsBinarySelector(s))
            return true;

        if (s.Contains(':'))
        {
            var chunks = s.Split(':', StringSplitOptions.None);
            // "at:put:" → ["at", "put", ""]
            if (chunks.Length < 2 || chunks[^1].Length != 0)
                return false;
            for (var i = 0; i < chunks.Length - 1; i++)
            {
                if (chunks[i].Length == 0 || !chunks[i].All(IsIdentifierChar))
                    return false;
            }
            return true;
        }

        return s.Length > 0 && s.All(IsIdentifierChar);
    }

    private static bool IsBinarySelector(string s)
        => s.Length > 0 && s.All(IsBinarySelectorChar);

    private static bool IsBinarySelectorChar(char c) => BinarySelectorChars.Contains(c);

    private static bool IsIdentifierChar(char c)
        => char.IsLetterOrDigit(c) || c == '_';

    private static bool IsSelectorBodyChar(char c)
        => IsIdentifierChar(c) || c == ':' || IsBinarySelectorChar(c);

    private static Regex? BuildSendPattern(string selector)
    {
        if (IsBinarySelector(selector))
        {
            // Avoid matching inside identifiers; binary ops are punctuation.
            var escaped = Regex.Escape(selector);
            return new Regex($@"(?<![\w:]){escaped}(?![\w:])", RegexOptions.CultureInvariant);
        }

        if (selector.Contains(':'))
        {
            // Require each keyword fragment in order (allows args between parts).
            var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return null;

            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                    sb.Append(@".{0,200}?");
                // Not preceded by # / identifier char; keyword ends with :
                sb.Append($@"(?<![#\w]){Regex.Escape(parts[i])}:");
            }

            return new Regex(sb.ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline);
        }

        // Unary: word boundary, not a keyword start (no trailing ':'), not a symbol (#name).
        return new Regex($@"(?<![#\w]){Regex.Escape(selector)}(?![\w:])", RegexOptions.CultureInvariant);
    }
}
