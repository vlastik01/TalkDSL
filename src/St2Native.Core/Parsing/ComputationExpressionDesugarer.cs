using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Parsing;

/// <summary>
/// Desugars F#-style computation expressions (<c>builder { ... }</c>) into pure SmallSharp Smalltalk
/// so that <c>SmalltalkInterpreter</c>, <c>SwiftEmitter</c>, <c>KotlinEmitter</c>, and C# emitters
/// execute and transpile monadic code with full parity.
/// </summary>
public static class ComputationExpressionDesugarer
{
    private static readonly Regex LetBangRegex = new(
        @"^let!\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::=|=)\s*(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex AndBangRegex = new(
        @"^and!\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::=|=)\s*(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex LetPlainRegex = new(
        @"^let\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::=|=)\s*(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex DoBangRegex = new(
        @"^do!\s+(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ForBangRegex = new(
        @"^for!\s+([A-Za-z_][A-Za-z0-9_]*)\s+in:?\s+(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ReturnBangRegex = new(
        @"^return!\s+(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ReturnRegex = new(
        @"^return\s+(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex YieldBangRegex = new(
        @"^yield!\s+(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex YieldRegex = new(
        @"^yield\s+(.+)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly HashSet<string> StopWordsBeforeBuilder = new(StringComparer.Ordinal)
    {
        "return", "yield", "let", "in"
    };

    public static string Desugar(string source)
    {
        if (string.IsNullOrEmpty(source) || !source.Contains('{'))
            return source;

        int counter = 0;
        return DesugarRegion(source, ref counter);
    }

    private static string DesugarRegion(string source, ref int counter)
    {
        if (string.IsNullOrEmpty(source) || !source.Contains('{'))
            return source;

        var output = new StringBuilder(source.Length + 64);
        bool inStr = false;
        bool inComment = false;

        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];

            if (!inComment && c == '\'')
            {
                if (inStr && i + 1 < source.Length && source[i + 1] == '\'')
                {
                    output.Append("''");
                    i++;
                    continue;
                }
                inStr = !inStr;
                output.Append(c);
                continue;
            }

            if (!inStr && c == '"')
            {
                inComment = !inComment;
                output.Append(c);
                continue;
            }

            if (inStr || inComment)
            {
                output.Append(c);
                continue;
            }

            // Dictionary literal `#{ ... }` — keep literal syntax, recursively desugar inside it.
            if (c == '#' && i + 1 < source.Length && source[i + 1] == '{')
            {
                int closeDict = FindMatchingBrace(source, i + 1);
                if (closeDict > i + 1)
                {
                    var dictInner = source.Substring(i + 2, closeDict - (i + 2));
                    output.Append("#{");
                    output.Append(DesugarRegion(dictInner, ref counter));
                    output.Append('}');
                    i = closeDict;
                    continue;
                }
            }

            // Potential computation expression: `<builderExpr> { ... }`
            if (c == '{')
            {
                int closeBrace = FindMatchingBrace(source, i);
                if (closeBrace > i && TryExtractTrailingBuilder(output, out var builderExpr, out var removeStart))
                {
                    var innerBody = source.Substring(i + 1, closeBrace - i - 1);
                    output.Length = removeStart;

                    var desugaredBuilder = DesugarRegion(builderExpr, ref counter).Trim();
                    var builderVar = $"_ce{counter++}";
                    var desugaredBody = DesugarComputationBody(innerBody, builderVar, ref counter);

                    output.Append($"([ :{builderVar} | {desugaredBody} ] value: ({desugaredBuilder}))");
                    i = closeBrace;
                    continue;
                }
            }

            output.Append(c);
        }

        return output.ToString();
    }

    private static string DesugarComputationBody(string body, string builderVar, ref int counter)
    {
        var stripped = StripComments(body).Trim();
        if (string.IsNullOrEmpty(stripped))
            return $"{builderVar} zero";

        var clauses = SplitClauses(stripped);
        if (clauses.Count == 0)
            return $"{builderVar} zero";

        return DesugarClauses(clauses, 0, builderVar, ref counter);
    }

    private static string DesugarClauses(List<string> clauses, int index, string builderVar, ref int counter)
    {
        if (index >= clauses.Count)
            return $"{builderVar} zero";

        var clause = clauses[index].Trim();
        bool hasNext = index + 1 < clauses.Count;

        // 1. `let! x = expr` (with optional `and! y = expr2` applicative bindings)
        var letBang = LetBangRegex.Match(clause);
        if (letBang.Success)
        {
            var varName = letBang.Groups[1].Value;
            var rhsExpr = DesugarRegion(letBang.Groups[2].Value.Trim(), ref counter);

            // Collect consecutive `and! y = expr` clauses
            var andBindings = new List<(string Name, string Expr)>();
            int nextIdx = index + 1;
            while (nextIdx < clauses.Count)
            {
                var andMatch = AndBangRegex.Match(clauses[nextIdx].Trim());
                if (!andMatch.Success) break;
                andBindings.Add((
                    andMatch.Groups[1].Value,
                    DesugarRegion(andMatch.Groups[2].Value.Trim(), ref counter)));
                nextIdx++;
            }

            var rest = nextIdx < clauses.Count
                ? DesugarClauses(clauses, nextIdx, builderVar, ref counter)
                : $"{builderVar} return: {varName}";

            if (andBindings.Count == 0)
            {
                return $"{builderVar} bind: ({rhsExpr}) do: [ :{varName} | {rest} ]";
            }

            // Pair `let! a = e1` + `and! b = e2` using `merge:with:do: [ :a :b | ... ]`.
            // Any extra `and!` bindings chain cleanly inside the continuation.
            var innerCont = rest;
            for (int k = andBindings.Count - 1; k >= 1; k--)
            {
                var extra = andBindings[k];
                innerCont = $"{builderVar} bind: ({extra.Expr}) do: [ :{extra.Name} | {innerCont} ]";
            }

            var second = andBindings[0];
            return $"{builderVar} merge: ({rhsExpr}) with: ({second.Expr}) do: [ :{varName} :{second.Name} | {innerCont} ]";
        }

        // 2. `do! expr`
        var doBang = DoBangRegex.Match(clause);
        if (doBang.Success)
        {
            var expr = DesugarRegion(doBang.Groups[1].Value.Trim(), ref counter);
            var rest = hasNext
                ? DesugarClauses(clauses, index + 1, builderVar, ref counter)
                : $"{builderVar} zero";
            return $"{builderVar} bind: ({expr}) do: [ :_ignored | {rest} ]";
        }

        // 3. `for! x in collection`
        var forBang = ForBangRegex.Match(clause);
        if (forBang.Success)
        {
            var varName = forBang.Groups[1].Value;
            var colExpr = DesugarRegion(forBang.Groups[2].Value.Trim(), ref counter);
            var rest = hasNext
                ? DesugarClauses(clauses, index + 1, builderVar, ref counter)
                : $"{builderVar} zero";
            return $"{builderVar} for: ({colExpr}) do: [ :{varName} | {rest} ]";
        }

        // 4. `let x = expr` (lexical immutable local binding)
        var letPlain = LetPlainRegex.Match(clause);
        if (letPlain.Success)
        {
            var varName = letPlain.Groups[1].Value;
            var rhsExpr = DesugarRegion(letPlain.Groups[2].Value.Trim(), ref counter);
            var rest = hasNext
                ? DesugarClauses(clauses, index + 1, builderVar, ref counter)
                : $"{builderVar} return: {varName}";
            return $"([ :{varName} | {rest} ] value: ({rhsExpr}))";
        }

        // 5. `return! expr`
        var retBang = ReturnBangRegex.Match(clause);
        if (retBang.Success)
        {
            var expr = DesugarRegion(retBang.Groups[1].Value.Trim(), ref counter);
            var retCall = $"{builderVar} returnFrom: ({expr})";
            if (!hasNext) return retCall;
            var rest = DesugarClauses(clauses, index + 1, builderVar, ref counter);
            return $"{builderVar} combine: ({retCall}) with: [ {rest} ]";
        }

        // 6. `return expr`
        var ret = ReturnRegex.Match(clause);
        if (ret.Success)
        {
            var expr = DesugarRegion(ret.Groups[1].Value.Trim(), ref counter);
            var retCall = $"{builderVar} return: ({expr})";
            if (!hasNext) return retCall;
            var rest = DesugarClauses(clauses, index + 1, builderVar, ref counter);
            return $"{builderVar} combine: ({retCall}) with: [ {rest} ]";
        }

        // 7. `yield! expr`
        var yieldBang = YieldBangRegex.Match(clause);
        if (yieldBang.Success)
        {
            var expr = DesugarRegion(yieldBang.Groups[1].Value.Trim(), ref counter);
            var yieldCall = $"{builderVar} yieldFrom: ({expr})";
            if (!hasNext) return yieldCall;
            var rest = DesugarClauses(clauses, index + 1, builderVar, ref counter);
            return $"{builderVar} combine: ({yieldCall}) with: [ {rest} ]";
        }

        // 8. `yield expr`
        var yld = YieldRegex.Match(clause);
        if (yld.Success)
        {
            var expr = DesugarRegion(yld.Groups[1].Value.Trim(), ref counter);
            var yieldCall = $"{builderVar} yield: ({expr})";
            if (!hasNext) return yieldCall;
            var rest = DesugarClauses(clauses, index + 1, builderVar, ref counter);
            return $"{builderVar} combine: ({yieldCall}) with: [ {rest} ]";
        }

        // 9. Monadic conditional (`cond ifTrue: [ ... ]`, `ifFalse:`, `ifTrue:ifFalse:`)
        if (TryDesugarMonadicConditional(clause, builderVar, ref counter, out var condExpr))
        {
            if (!hasNext) return condExpr;
            var rest = DesugarClauses(clauses, index + 1, builderVar, ref counter);
            return $"{builderVar} combine: ({condExpr}) with: [ {rest} ]";
        }

        // 10. Monadic pattern match (`expr match: #{ #a -> [ return 1 ]. #_ -> [ return 0 ] }`)
        if (TryDesugarMonadicMatch(clause, builderVar, ref counter, out var matchExpr))
        {
            if (!hasNext) return matchExpr;
            var rest = DesugarClauses(clauses, index + 1, builderVar, ref counter);
            return $"{builderVar} combine: ({matchExpr}) with: [ {rest} ]";
        }

        // 11. Plain Smalltalk statement (e.g. side-effect, `Transcript showCr: ...`, ivar assignment)
        var plain = DesugarRegion(clause, ref counter);
        if (!hasNext)
            return plain;

        var nextCont = DesugarClauses(clauses, index + 1, builderVar, ref counter);
        return $"{plain}. {nextCont}";
    }

    private static bool TryDesugarMonadicConditional(
        string clause,
        string builderVar,
        ref int counter,
        out string result)
    {
        result = string.Empty;
        var kw = SplitKeywordMessage(clause);
        if (kw is null) return false;

        var (recvRaw, selector, argRaws) = kw.Value;
        if (selector is not ("ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:"))
            return false;

        if (selector == "ifTrue:" && argRaws.Count == 1 && IsBracketBlock(argRaws[0]))
        {
            var inner = UnwrapBlockBody(argRaws[0], out var paramHeader);
            if (!ContainsMonadicClause(inner)) return false;

            var cond = DesugarRegion(recvRaw, ref counter);
            var thenBody = DesugarComputationBody(inner, builderVar, ref counter);
            result = $"(({cond}) ifTrue: [ {paramHeader}{thenBody} ] ifFalse: [ {builderVar} zero ])";
            return true;
        }

        if (selector == "ifFalse:" && argRaws.Count == 1 && IsBracketBlock(argRaws[0]))
        {
            var inner = UnwrapBlockBody(argRaws[0], out var paramHeader);
            if (!ContainsMonadicClause(inner)) return false;

            var cond = DesugarRegion(recvRaw, ref counter);
            var elseBody = DesugarComputationBody(inner, builderVar, ref counter);
            result = $"(({cond}) ifTrue: [ {builderVar} zero ] ifFalse: [ {paramHeader}{elseBody} ])";
            return true;
        }

        if (selector == "ifTrue:ifFalse:" && argRaws.Count == 2 &&
            IsBracketBlock(argRaws[0]) && IsBracketBlock(argRaws[1]))
        {
            var inner1 = UnwrapBlockBody(argRaws[0], out var p1);
            var inner2 = UnwrapBlockBody(argRaws[1], out var p2);
            if (!ContainsMonadicClause(inner1) && !ContainsMonadicClause(inner2))
                return false;

            var cond = DesugarRegion(recvRaw, ref counter);
            var body1 = DesugarComputationBody(inner1, builderVar, ref counter);
            var body2 = DesugarComputationBody(inner2, builderVar, ref counter);
            result = $"(({cond}) ifTrue: [ {p1}{body1} ] ifFalse: [ {p2}{body2} ])";
            return true;
        }

        return false;
    }

    private static bool TryDesugarMonadicMatch(
        string clause,
        string builderVar,
        ref int counter,
        out string result)
    {
        result = string.Empty;
        var kw = SplitKeywordMessage(clause);
        if (kw is null) return false;

        var (recvRaw, selector, argRaws) = kw.Value;
        if (selector != "match:" || argRaws.Count != 1) return false;

        var dictRaw = argRaws[0].Trim();
        if (!dictRaw.StartsWith("#{") || !dictRaw.EndsWith('}')) return false;

        var innerDict = dictRaw[2..^1];
        var entries = SplitTopLevel(innerDict, '.');
        bool anyMonadic = false;
        var parsedEntries = new List<(string Key, string Value, bool IsBlock, string ParamHeader, string BlockBody)>();

        foreach (var rawEntry in entries)
        {
            var e = rawEntry.Trim();
            if (string.IsNullOrEmpty(e)) continue;
            var arrowIdx = FindTopLevelArrow(e);
            if (arrowIdx < 0) return false;

            var k = e[..arrowIdx].Trim();
            var v = e[(arrowIdx + 2)..].Trim();
            if (IsBracketBlock(v))
            {
                var body = UnwrapBlockBody(v, out var paramHeader);
                if (ContainsMonadicClause(body)) anyMonadic = true;
                parsedEntries.Add((k, v, true, paramHeader, body));
            }
            else
            {
                parsedEntries.Add((k, v, false, "", ""));
            }
        }

        if (!anyMonadic) return false;

        var desugaredRecv = DesugarRegion(recvRaw, ref counter);
        var renderedEntries = new List<string>(parsedEntries.Count);
        foreach (var entry in parsedEntries)
        {
            var desugaredKey = DesugarRegion(entry.Key, ref counter);
            if (entry.IsBlock)
            {
                var desugaredBlock = ContainsMonadicClause(entry.BlockBody)
                    ? DesugarComputationBody(entry.BlockBody, builderVar, ref counter)
                    : DesugarRegion(entry.BlockBody, ref counter);
                renderedEntries.Add($"{desugaredKey} -> [ {entry.ParamHeader}{desugaredBlock} ]");
            }
            else
            {
                renderedEntries.Add($"{desugaredKey} -> {DesugarRegion(entry.Value, ref counter)}");
            }
        }

        result = $"(({desugaredRecv}) match: #{{ {string.Join(". ", renderedEntries)} }})";
        return true;
    }

    private static bool ContainsMonadicClause(string body)
    {
        var clauses = SplitClauses(StripComments(body).Trim());
        foreach (var raw in clauses)
        {
            var c = raw.Trim();
            if (LetBangRegex.IsMatch(c) ||
                AndBangRegex.IsMatch(c) ||
                DoBangRegex.IsMatch(c) ||
                ForBangRegex.IsMatch(c) ||
                ReturnBangRegex.IsMatch(c) ||
                ReturnRegex.IsMatch(c) ||
                YieldBangRegex.IsMatch(c) ||
                YieldRegex.IsMatch(c) ||
                LetPlainRegex.IsMatch(c))
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryExtractTrailingBuilder(StringBuilder output, out string builderExpr, out int removeStart)
    {
        builderExpr = string.Empty;
        removeStart = output.Length;

        int end = output.Length;
        while (end > 0 && char.IsWhiteSpace(output[end - 1]))
            end--;

        if (end == 0) return false;

        // If preceded by `#` (e.g. `#{`), this is a dictionary literal, not a computation expression.
        if (output[end - 1] == '#') return false;

        int pos = end;
        int tokenCount = 0;

        while (pos > 0)
        {
            int cur = pos;
            while (cur > 0 && char.IsWhiteSpace(output[cur - 1]))
                cur--;

            if (cur == 0) break;

            // Only keep walking across spaces/tabs on the same line (or at least stop on statement boundaries).
            if (tokenCount > 0 && HasNewlineBetween(output, cur, pos))
                break;

            char last = output[cur - 1];
            if (last == ')')
            {
                int open = FindMatchingOpenParenBackwards(output, cur - 1);
                if (open < 0) break;
                // `#(...)` array literal is not a builder expression.
                if (open > 0 && output[open - 1] == '#') break;
                pos = open;
                tokenCount++;
                continue;
            }

            if (char.IsLetterOrDigit(last) || last == '_')
            {
                int wordStart = cur - 1;
                while (wordStart > 0 && (char.IsLetterOrDigit(output[wordStart - 1]) || output[wordStart - 1] == '_'))
                    wordStart--;

                // Must start with letter or underscore (not a number literal like `42 { ... }`).
                if (!char.IsLetter(output[wordStart]) && output[wordStart] != '_')
                    break;

                // Symbol `#foo` or block param `:foo` is not a builder expression.
                if (wordStart > 0 && (output[wordStart - 1] == '#' || output[wordStart - 1] == ':'))
                    break;

                var word = output.ToString(wordStart, cur - wordStart);
                if (tokenCount > 0 && StopWordsBeforeBuilder.Contains(word))
                    break;

                pos = wordStart;
                tokenCount++;
                continue;
            }

            break;
        }

        if (tokenCount == 0) return false;

        builderExpr = output.ToString(pos, end - pos).Trim();
        if (string.IsNullOrEmpty(builderExpr)) return false;

        removeStart = pos;
        return true;
    }

    private static bool HasNewlineBetween(StringBuilder sb, int start, int end)
    {
        for (int i = start; i < end; i++)
            if (sb[i] == '\n' || sb[i] == '\r') return true;
        return false;
    }

    private static int FindMatchingOpenParenBackwards(StringBuilder sb, int closeIdx)
    {
        int depth = 0;
        bool inStr = false;
        for (int i = closeIdx; i >= 0; i--)
        {
            char c = sb[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == ')') depth++;
            else if (c == '(')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    private static int FindMatchingBrace(string text, int openIndex)
    {
        int depth = 0;
        bool inStr = false;
        bool inComment = false;
        for (int i = openIndex; i < text.Length; i++)
        {
            char c = text[i];
            if (!inComment && c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'') { i++; continue; }
                inStr = !inStr;
                continue;
            }
            if (!inStr && c == '"')
            {
                inComment = !inComment;
                continue;
            }
            if (inStr || inComment) continue;
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    private static List<string> SplitClauses(string text)
    {
        var clauses = new List<string>();
        var sb = new StringBuilder();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    sb.Append("''");
                    i++;
                    continue;
                }
                inStr = !inStr;
                sb.Append(c);
                continue;
            }

            if (!inStr)
            {
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (paren == 0 && bracket == 0 && brace == 0)
                {
                    if (c == '.')
                    {
                        bool isDecimal = i > 0 && char.IsDigit(text[i - 1])
                                      && i + 1 < text.Length && char.IsDigit(text[i + 1]);
                        if (!isDecimal)
                        {
                            var s = sb.ToString().Trim();
                            if (s.Length > 0) clauses.Add(s);
                            sb.Clear();
                            continue;
                        }
                    }
                    else if (c == '\n' && sb.Length > 0 && StartsNewClauseAfterNewline(text, i + 1))
                    {
                        var s = sb.ToString().Trim();
                        if (s.Length > 0) clauses.Add(s);
                        sb.Clear();
                        continue;
                    }
                }
            }

            sb.Append(c);
        }

        var tail = sb.ToString().Trim();
        if (tail.Length > 0) clauses.Add(tail);
        return clauses;
    }

    private static bool StartsNewClauseAfterNewline(string text, int startIdx)
    {
        int i = startIdx;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        if (i >= text.Length) return false;

        var slice = text.AsSpan(i);
        if (StartsWithKeywordThenSpace(slice, "let!") ||
            StartsWithKeywordThenSpace(slice, "and!") ||
            StartsWithKeywordThenSpace(slice, "do!") ||
            StartsWithKeywordThenSpace(slice, "for!") ||
            StartsWithKeywordThenSpace(slice, "return!") ||
            StartsWithKeywordThenSpace(slice, "return") ||
            StartsWithKeywordThenSpace(slice, "yield!") ||
            StartsWithKeywordThenSpace(slice, "yield"))
        {
            return true;
        }

        // `let <ident> =` or `let <ident> :=`
        if (StartsWithKeywordThenSpace(slice, "let"))
        {
            var rest = text[i..];
            if (Regex.IsMatch(rest, @"^let\s+[A-Za-z_][A-Za-z0-9_]*\s*(?::=|=(?!=))"))
                return true;
        }

        return false;
    }

    private static bool StartsWithKeywordThenSpace(ReadOnlySpan<char> slice, string keyword)
    {
        if (slice.Length <= keyword.Length) return false;
        if (!slice.StartsWith(keyword, StringComparison.Ordinal)) return false;
        return char.IsWhiteSpace(slice[keyword.Length]);
    }

    private static string StripComments(string source)
    {
        var sb = new StringBuilder(source.Length);
        bool inStr = false;
        bool inComment = false;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (!inComment && c == '\'')
            {
                if (inStr && i + 1 < source.Length && source[i + 1] == '\'')
                {
                    sb.Append("''");
                    i++;
                    continue;
                }
                inStr = !inStr;
                sb.Append(c);
                continue;
            }
            if (!inStr && c == '"')
            {
                inComment = !inComment;
                continue;
            }
            if (!inComment) sb.Append(c);
        }
        return sb.ToString();
    }

    private static string UnwrapBlockBody(string bracketBlock, out string paramHeader)
    {
        var inner = bracketBlock[1..^1].Trim();
        paramHeader = string.Empty;
        var trimmed = inner.TrimStart();
        if (trimmed.StartsWith(':'))
        {
            int pipe = inner.IndexOf('|');
            if (pipe >= 0)
            {
                var before = inner[..pipe].Trim();
                if (Regex.IsMatch(before, @"^(?::[A-Za-z_][A-Za-z0-9_]*\s*)+$"))
                {
                    paramHeader = before + " | ";
                    return inner[(pipe + 1)..].Trim();
                }
            }
        }
        return inner;
    }

    private static bool IsBracketBlock(string expr)
    {
        expr = expr.Trim();
        if (expr.Length < 2 || expr[0] != '[' || expr[^1] != ']') return false;
        int depth = 0;
        bool inStr = false;
        for (int i = 0; i < expr.Length; i++)
        {
            char c = expr[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == '[') depth++;
            else if (c == ']')
            {
                depth--;
                if (depth == 0 && i < expr.Length - 1) return false;
            }
        }
        return depth == 0;
    }

    private static List<string> SplitTopLevel(string text, char sep)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'') { sb.Append("''"); i++; continue; }
                inStr = !inStr;
                sb.Append(c);
                continue;
            }
            if (!inStr)
            {
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (c == sep && paren == 0 && bracket == 0 && brace == 0)
                {
                    if (sep == '.' && i > 0 && i + 1 < text.Length &&
                        char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]))
                    {
                        sb.Append(c);
                        continue;
                    }
                    result.Add(sb.ToString());
                    sb.Clear();
                    continue;
                }
            }
            sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    private static int FindTopLevelArrow(string text)
    {
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        for (int i = 0; i < text.Length - 1; i++)
        {
            char c = text[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (paren == 0 && bracket == 0 && brace == 0 && c == '-' && text[i + 1] == '>')
                return i;
        }
        return -1;
    }

    private static List<string> TokenizeTopLevel(string text)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i >= text.Length) break;

            int start = i;
            char c = text[i];

            if (c == '\'')
            {
                i++;
                while (i < text.Length)
                {
                    if (text[i] == '\'' && i + 1 < text.Length && text[i + 1] == '\'') { i += 2; continue; }
                    if (text[i] == '\'') { i++; break; }
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }

            if (c == '#' && i + 1 < text.Length && (text[i + 1] == '(' || text[i + 1] == '{'))
            {
                char open = text[i + 1];
                char close = open == '(' ? ')' : '}';
                i += 2;
                int depth = 1;
                bool inStr = false;
                while (i < text.Length && depth > 0)
                {
                    if (text[i] == '\'') inStr = !inStr;
                    else if (!inStr)
                    {
                        if (text[i] == open) depth++;
                        else if (text[i] == close) depth--;
                    }
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }

            if (c is '(' or '[' or '{')
            {
                char close = c == '(' ? ')' : c == '[' ? ']' : '}';
                i++;
                int depth = 1;
                bool inStr = false;
                while (i < text.Length && depth > 0)
                {
                    if (text[i] == '\'') inStr = !inStr;
                    else if (!inStr)
                    {
                        if (text[i] == c) depth++;
                        else if (text[i] == close) depth--;
                    }
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }

            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('(' or ')' or '[' or ']' or '{' or '}'))
                i++;

            tokens.Add(text[start..i]);
        }
        return tokens;
    }

    private static (string Receiver, string Selector, List<string> Args)? SplitKeywordMessage(string expr)
    {
        var tokens = TokenizeTopLevel(expr);
        int firstKwIdx = -1;
        for (int i = 1; i < tokens.Count; i++)
        {
            if (IsKeywordToken(tokens[i]))
            {
                firstKwIdx = i;
                break;
            }
        }
        if (firstKwIdx < 1) return null;

        var receiver = string.Join(" ", tokens.Take(firstKwIdx));
        var selector = new StringBuilder();
        var args = new List<string>();

        int i2 = firstKwIdx;
        while (i2 < tokens.Count)
        {
            if (!IsKeywordToken(tokens[i2])) return null;
            selector.Append(tokens[i2]);
            i2++;
            var argTokens = new List<string>();
            while (i2 < tokens.Count && !IsKeywordToken(tokens[i2]))
            {
                argTokens.Add(tokens[i2]);
                i2++;
            }
            if (argTokens.Count == 0) return null;
            args.Add(string.Join(" ", argTokens));
        }

        return (receiver, selector.ToString(), args);
    }

    private static bool IsKeywordToken(string tok)
        => tok.Length >= 2 && tok.EndsWith(':') && char.IsLetter(tok[0]) && tok[..^1].All(ch => char.IsLetterOrDigit(ch) || ch == '_');
}
