using System.Text.RegularExpressions;
using St2Native.Core.AppIr;
using St2Native.Core.Ast;

namespace St2Native.Core.Primitives;

public enum PrimitiveDiagnosticSeverity
{
    Warning,
    Error
}

public sealed record PrimitiveValidationDiagnostic(
    string Code,
    PrimitiveDiagnosticSeverity Severity,
    string Message,
    string? FilePath = null,
    int Line = 0,
    string? ClassName = null,
    string? MethodSelector = null,
    string? PrimitiveQualifiedName = null);

public sealed class PrimitiveValidationException : Exception
{
    public IReadOnlyList<PrimitiveValidationDiagnostic> Diagnostics { get; }

    public PrimitiveValidationException(IReadOnlyList<PrimitiveValidationDiagnostic> diagnostics)
        : base(FormatMessage(diagnostics))
    {
        Diagnostics = diagnostics;
    }

    private static string FormatMessage(IReadOnlyList<PrimitiveValidationDiagnostic> diagnostics)
        => "TalkDSL primitive contract validation failed:\n" +
           string.Join("\n", diagnostics.Select(d =>
               $"  [{d.Code}] {d.FilePath ?? "<contract>"}:{d.Line} ({d.ClassName}>>{d.MethodSelector}): {d.Message}"));
}

/// <summary>
/// Compile-time validator for canonical AppIr primitive contracts and TalkDSL call sites.
/// Verifies contract schema soundness, arity, static parameter type compatibility, and
/// direct/transitive IsPure enforcement across render:/view:dispatch: methods before emission.
/// </summary>
public static partial class PrimitiveContractValidator
{
    private static readonly Regex QualifiedNamePattern = new(
        @"^[a-z][a-z0-9]*(\.[a-z][a-z0-9_]*)*\.[A-Z][A-Za-z0-9_]*$",
        RegexOptions.Compiled);

    private static readonly HashSet<string> UniversalObjectSelectors = new(StringComparer.Ordinal)
    {
        "new", "yourself", "asString", "isNil", "notNil", "class", "inspect", "halt"
    };

    private static readonly Regex TypedAssignPattern = new(
        @"\b(?<var>[a-z_][A-Za-z0-9_]*)\s*:=\s*(?<cls>[A-Z][A-Za-z0-9_]*)\s+new\b",
        RegexOptions.Compiled);

    private static readonly Regex SelfHelperCallPattern = new(
        @"\bself\s+(?<sel>[a-z][A-Za-z0-9_]*:?)",
        RegexOptions.Compiled);

    public static IReadOnlyList<PrimitiveValidationDiagnostic> ValidateContracts(CanonicalPrimitiveCatalog catalog)
    {
        var diagnostics = new List<PrimitiveValidationDiagnostic>();
        var seenQualified = new HashSet<string>(StringComparer.Ordinal);

        foreach (var c in catalog.All)
        {
            if (string.IsNullOrWhiteSpace(c.QualifiedName) || !QualifiedNamePattern.IsMatch(c.QualifiedName))
            {
                diagnostics.Add(new PrimitiveValidationDiagnostic(
                    "TDSL_PRIM_CONTRACT",
                    PrimitiveDiagnosticSeverity.Error,
                    $"Primitive '{c.ReceiverType}>>{c.Selector}' has invalid QualifiedName '{c.QualifiedName}'. Expected dotted name like 'io.talkdsl.domain.Name'.",
                    PrimitiveQualifiedName: c.QualifiedName));
            }
            else if (!seenQualified.Add(c.QualifiedName))
            {
                diagnostics.Add(new PrimitiveValidationDiagnostic(
                    "TDSL_PRIM_CONTRACT",
                    PrimitiveDiagnosticSeverity.Error,
                    $"Duplicate primitive QualifiedName '{c.QualifiedName}'.",
                    PrimitiveQualifiedName: c.QualifiedName));
            }

            if (string.IsNullOrWhiteSpace(c.ReceiverType) || string.IsNullOrWhiteSpace(c.Selector))
            {
                diagnostics.Add(new PrimitiveValidationDiagnostic(
                    "TDSL_PRIM_CONTRACT",
                    PrimitiveDiagnosticSeverity.Error,
                    $"Primitive '{c.QualifiedName}' must declare both ReceiverType and Selector.",
                    PrimitiveQualifiedName: c.QualifiedName));
            }

            var expectedArity = c.Selector.Count(ch => ch == ':');
            if (c.InputSchema.Parameters.Count != expectedArity)
            {
                diagnostics.Add(new PrimitiveValidationDiagnostic(
                    "TDSL_PRIM_ARITY",
                    PrimitiveDiagnosticSeverity.Error,
                    $"Primitive '{c.QualifiedName}' selector '{c.Selector}' expects {expectedArity} parameter(s) but InputSchema declares {c.InputSchema.Parameters.Count}.",
                    PrimitiveQualifiedName: c.QualifiedName));
            }

            if (c.ErrorKinds.Count == 0 || c.OutputSchema.ErrorKinds.Count == 0)
            {
                diagnostics.Add(new PrimitiveValidationDiagnostic(
                    "TDSL_PRIM_CONTRACT",
                    PrimitiveDiagnosticSeverity.Error,
                    $"Primitive '{c.QualifiedName}' must declare a non-empty closed ErrorKind set.",
                    PrimitiveQualifiedName: c.QualifiedName));
            }

            foreach (var p in c.InputSchema.Parameters)
                ValidateCanonicalTypeGraph(c.QualifiedName, $"input '{p.Name}'", p.Type, diagnostics);

            ValidateCanonicalTypeGraph(c.QualifiedName, "output", c.OutputSchema, diagnostics);
        }

        return diagnostics;
    }

    public static IReadOnlyList<PrimitiveValidationDiagnostic> ValidateMethods(
        IReadOnlyList<MethodNode> methods,
        CanonicalPrimitiveCatalog catalog)
    {
        var diagnostics = new List<PrimitiveValidationDiagnostic>();
        diagnostics.AddRange(ValidateContracts(catalog));

        // 1. Scan every method for primitive call sites and validate arity + parameter types.
        var directImpureByMethod = new Dictionary<(string ClassName, string Selector), List<(AppIrPrimitiveContract Contract, int Line)>>();

        foreach (var method in methods)
        {
            var varTypes = InferLocalPrimitiveTypes(method.BodySource, catalog);
            var calls = ExtractPrimitiveCalls(method, catalog, varTypes);

            foreach (var call in calls)
            {
                if (UniversalObjectSelectors.Contains(call.Selector))
                    continue;

                if (!catalog.TryGetByCall(call.ReceiverType, call.Selector, out var contract))
                {
                    // Check if same receiver has a matching keyword prefix with wrong arity.
                    var candidates = catalog.ForReceiver(call.ReceiverType);
                    var firstKeyword = call.Selector.Split(':')[0];
                    var near = candidates.FirstOrDefault(c => c.Selector.StartsWith(firstKeyword + ":", StringComparison.Ordinal) || c.Selector == firstKeyword);
                    if (near is not null)
                    {
                        diagnostics.Add(new PrimitiveValidationDiagnostic(
                            "TDSL_PRIM_ARITY",
                            PrimitiveDiagnosticSeverity.Error,
                            $"Primitive '{call.ReceiverType}>>{call.Selector}' has wrong arity ({call.Arguments.Count} arg(s)); expected selector '{near.Selector}' ({near.Arity} arg(s)) for '{near.QualifiedName}'.",
                            FilePath: method.FilePath,
                            Line: call.Line,
                            ClassName: method.ClassName,
                            MethodSelector: method.Selector,
                            PrimitiveQualifiedName: near.QualifiedName));
                    }
                    else
                    {
                        diagnostics.Add(new PrimitiveValidationDiagnostic(
                            "TDSL_PRIM_UNREGISTERED",
                            PrimitiveDiagnosticSeverity.Error,
                            $"Unregistered closed-world primitive selector '{call.ReceiverType}>>{call.Selector}'.",
                            FilePath: method.FilePath,
                            Line: call.Line,
                            ClassName: method.ClassName,
                            MethodSelector: method.Selector));
                    }
                    continue;
                }

                if (call.Arguments.Count != contract.Arity)
                {
                    diagnostics.Add(new PrimitiveValidationDiagnostic(
                        "TDSL_PRIM_ARITY",
                        PrimitiveDiagnosticSeverity.Error,
                        $"Primitive '{contract.QualifiedName}' expects {contract.Arity} argument(s), got {call.Arguments.Count}.",
                        FilePath: method.FilePath,
                        Line: call.Line,
                        ClassName: method.ClassName,
                        MethodSelector: method.Selector,
                        PrimitiveQualifiedName: contract.QualifiedName));
                    continue;
                }

                for (int i = 0; i < contract.Arity; i++)
                {
                    var expected = contract.InputSchema.Parameters[i];
                    var argRaw = call.Arguments[i];
                    var inferred = InferArgumentKind(argRaw);
                    if (inferred is not null && !IsCompatible(inferred.Value, expected.Type))
                    {
                        diagnostics.Add(new PrimitiveValidationDiagnostic(
                            "TDSL_PRIM_TYPE",
                            PrimitiveDiagnosticSeverity.Error,
                            $"Argument {i + 1} ('{expected.Name}') of '{contract.QualifiedName}' expects {expected.Type.CanonicalName} but received {FormatInferredKind(inferred.Value)} ({argRaw.Trim()}).",
                            FilePath: method.FilePath,
                            Line: call.Line,
                            ClassName: method.ClassName,
                            MethodSelector: method.Selector,
                            PrimitiveQualifiedName: contract.QualifiedName));
                    }
                }

                if (!contract.IsPure)
                {
                    var key = (method.ClassName, method.Selector);
                    if (!directImpureByMethod.TryGetValue(key, out var list))
                    {
                        list = new List<(AppIrPrimitiveContract, int)>();
                        directImpureByMethod[key] = list;
                    }
                    list.Add((contract, call.Line));
                }
            }
        }

        // 2. Enforce IsPure on render:/view:dispatch: and transitively reachable helper methods (TDSL_PRIM_PURITY).
        var methodLookup = methods
            .GroupBy(m => (m.ClassName, m.Selector))
            .ToDictionary(g => g.Key, g => g.First());

        var selfEdges = BuildSelfCallGraph(methods);

        foreach (var method in methods.Where(IsRenderMethod))
        {
            var visited = new HashSet<(string, string)>();
            var queue = new Queue<((string ClassName, string Selector) Node, List<string> Chain)>();
            queue.Enqueue(((method.ClassName, method.Selector), new List<string>()));

            while (queue.Count > 0)
            {
                var (curr, chain) = queue.Dequeue();
                if (!visited.Add(curr))
                    continue;

                if (directImpureByMethod.TryGetValue(curr, out var impureCalls))
                {
                    foreach (var (contract, line) in impureCalls)
                    {
                        var via = chain.Count == 0
                            ? ""
                            : $" (transitively via {string.Join(" -> ", chain)})";
                        diagnostics.Add(new PrimitiveValidationDiagnostic(
                            "TDSL_PRIM_PURITY",
                            PrimitiveDiagnosticSeverity.Error,
                            $"Impure primitive '{contract.QualifiedName}' (IsPure = false) cannot be called from render method '{method.ClassName}>>{method.Selector}'{via}.",
                            FilePath: method.FilePath,
                            Line: chain.Count == 0 ? line : method.StartLine,
                            ClassName: method.ClassName,
                            MethodSelector: method.Selector,
                            PrimitiveQualifiedName: contract.QualifiedName));
                    }
                }

                if (selfEdges.TryGetValue(curr, out var callees))
                {
                    foreach (var callee in callees)
                    {
                        if (!visited.Contains(callee) && methodLookup.ContainsKey(callee))
                        {
                            var nextChain = new List<string>(chain) { $"{callee.ClassName}>>{callee.Selector}" };
                            queue.Enqueue((callee, nextChain));
                        }
                    }
                }
            }
        }

        return diagnostics;
    }

    public static void ValidateOrThrow(IReadOnlyList<MethodNode> methods, CanonicalPrimitiveCatalog catalog)
    {
        var errors = ValidateMethods(methods, catalog)
            .Where(d => d.Severity == PrimitiveDiagnosticSeverity.Error)
            .ToList();
        if (errors.Count > 0)
            throw new PrimitiveValidationException(errors);
    }

    private static bool IsRenderMethod(MethodNode method)
        => !method.IsClassSide &&
           (string.Equals(method.Selector, "render:", StringComparison.Ordinal) ||
            string.Equals(method.Selector, "view:dispatch:", StringComparison.Ordinal));

    private static void ValidateCanonicalTypeGraph(
        string qualifiedName,
        string slot,
        AppIrType root,
        List<PrimitiveValidationDiagnostic> diagnostics)
    {
        foreach (var node in AppIrTypes.Walk(root))
        {
            if (AppIrTypeNormalizer.IsForbiddenPlatformType(node.CanonicalName))
            {
                diagnostics.Add(new PrimitiveValidationDiagnostic(
                    "TDSL_PRIM_CONTRACT",
                    PrimitiveDiagnosticSeverity.Error,
                    $"Primitive '{qualifiedName}' {slot} references forbidden platform type '{node.CanonicalName}'.",
                    PrimitiveQualifiedName: qualifiedName));
            }
        }
    }

    private static Dictionary<(string ClassName, string Selector), HashSet<(string ClassName, string Selector)>> BuildSelfCallGraph(
        IReadOnlyList<MethodNode> methods)
    {
        var byClass = methods
            .GroupBy(m => m.ClassName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(m => m.Selector).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);

        var edges = new Dictionary<(string, string), HashSet<(string, string)>>();
        foreach (var method in methods)
        {
            if (!byClass.TryGetValue(method.ClassName, out var classSelectors))
                continue;

            var cleaned = StripCommentsAndStrings(method.BodySource);
            var key = (method.ClassName, method.Selector);
            foreach (Match m in SelfHelperCallPattern.Matches(cleaned))
            {
                var prefix = m.Groups["sel"].Value;
                foreach (var candidate in classSelectors)
                {
                    if (candidate == prefix || (prefix.EndsWith(':') && candidate.StartsWith(prefix, StringComparison.Ordinal)))
                    {
                        if (!edges.TryGetValue(key, out var set))
                        {
                            set = new HashSet<(string, string)>();
                            edges[key] = set;
                        }
                        set.Add((method.ClassName, candidate));
                    }
                }
            }
        }
        return edges;
    }

    private static Dictionary<string, string> InferLocalPrimitiveTypes(string body, CanonicalPrimitiveCatalog catalog)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var cleaned = StripCommentsAndStrings(body);
        foreach (Match m in TypedAssignPattern.Matches(cleaned))
        {
            var cls = m.Groups["cls"].Value;
            if (catalog.IsPrimitiveReceiver(cls))
                map[m.Groups["var"].Value] = cls;
        }
        return map;
    }

    private sealed record PrimitiveCallSite(
        string ReceiverType,
        string Selector,
        List<string> Arguments,
        int Line);

    private static List<PrimitiveCallSite> ExtractPrimitiveCalls(
        MethodNode method,
        CanonicalPrimitiveCatalog catalog,
        Dictionary<string, string> localVarTypes)
    {
        var results = new List<PrimitiveCallSite>();
        var body = method.BodySource ?? "";
        var tokens = Tokenize(body);

        for (int i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i];
            if (tok.Kind != TokKind.Identifier)
                continue;

            string? receiverType = null;
            if (catalog.IsPrimitiveReceiver(tok.Text))
                receiverType = tok.Text;
            else if (localVarTypes.TryGetValue(tok.Text, out var inferredCls))
                receiverType = inferredCls;

            if (receiverType is null)
                continue;

            // Skip assignment targets (`x := ...`) and `Class new` RHS when preceded by `:=` without message after `new`.
            if (i + 1 >= tokens.Count)
                continue;

            var next = tokens[i + 1];
            if (next.Kind == TokKind.Assign)
                continue;

            if (next.Kind == TokKind.Keyword)
            {
                var (selector, args, _) = ParseKeywordSend(tokens, i + 1);
                if (!string.IsNullOrEmpty(selector))
                {
                    results.Add(new PrimitiveCallSite(
                        receiverType,
                        selector,
                        args,
                        method.StartLine + tok.LineOffset));
                }
            }
            else if (next.Kind == TokKind.Identifier)
            {
                // Unary message send to primitive receiver (e.g. `Screen width`, `FolderPicker pick`, `Random rgbHex`).
                results.Add(new PrimitiveCallSite(
                    receiverType,
                    next.Text,
                    new List<string>(),
                    method.StartLine + tok.LineOffset));
            }
        }

        return results;
    }

    private static (string Selector, List<string> Args, int NextIndex) ParseKeywordSend(List<Tok> tokens, int startIndex)
    {
        var keywords = new List<string>();
        var args = new List<string>();
        int idx = startIndex;

        while (idx < tokens.Count && tokens[idx].Kind == TokKind.Keyword)
        {
            keywords.Add(tokens[idx].Text);
            idx++;

            var argParts = new List<string>();
            int parenDepth = 0;
            int bracketDepth = 0;
            int braceDepth = 0;

            while (idx < tokens.Count)
            {
                var t = tokens[idx];
                if (parenDepth == 0 && bracketDepth == 0 && braceDepth == 0)
                {
                    if (t.Kind is TokKind.Period or TokKind.Semicolon or TokKind.RParen or TokKind.RBracket or TokKind.RBrace)
                        break;
                    if (t.Kind == TokKind.Keyword && argParts.Count > 0)
                        break;
                }

                if (t.Kind == TokKind.LParen) parenDepth++;
                else if (t.Kind == TokKind.RParen) parenDepth--;
                else if (t.Kind == TokKind.LBracket) bracketDepth++;
                else if (t.Kind == TokKind.RBracket) bracketDepth--;
                else if (t.Kind == TokKind.LBrace) braceDepth++;
                else if (t.Kind == TokKind.RBrace) braceDepth--;

                argParts.Add(t.Text);
                idx++;
            }

            if (argParts.Count > 0)
                args.Add(string.Join(" ", argParts));
        }

        return (string.Concat(keywords), args, idx);
    }

    private enum InferredArgKind
    {
        String,
        Int64,
        Float64,
        Bool,
        Null,
        List,
        Map,
        Optional
    }

    private static InferredArgKind? InferArgumentKind(string rawArg)
    {
        var s = rawArg.Trim();
        while (s.StartsWith('(') && s.EndsWith(')') && IsBalancedParens(s[1..^1]))
            s = s[1..^1].Trim();

        if (s.Length >= 2 && s[0] == '\'' && s[^1] == '\'')
            return InferredArgKind.String;
        if (s is "true" or "false")
            return InferredArgKind.Bool;
        if (s == "nil")
            return InferredArgKind.Null;
        if (s.StartsWith("#{", StringComparison.Ordinal) && s.EndsWith('}'))
            return InferredArgKind.Map;
        if (s.StartsWith("#(", StringComparison.Ordinal) && s.EndsWith(')'))
            return InferredArgKind.List;
        if (s.StartsWith("Option ", StringComparison.Ordinal))
            return InferredArgKind.Optional;
        if (Regex.IsMatch(s, @"^-?\d+$"))
            return InferredArgKind.Int64;
        if (Regex.IsMatch(s, @"^-?\d+\.\d+$"))
            return InferredArgKind.Float64;

        // Variables / complex expressions stay unconstrained at this lightweight static pass.
        return null;
    }

    private static bool IsCompatible(InferredArgKind inferred, AppIrType expected)
    {
        if (expected is AppIrOptionalType opt)
        {
            if (inferred is InferredArgKind.Null or InferredArgKind.Optional)
                return true;
            return IsCompatible(inferred, opt.Element);
        }

        return expected.Kind switch
        {
            AppIrTypeKind.String => inferred == InferredArgKind.String,
            AppIrTypeKind.Int64 => inferred == InferredArgKind.Int64,
            AppIrTypeKind.Float64 => inferred is InferredArgKind.Float64 or InferredArgKind.Int64,
            AppIrTypeKind.Bool => inferred == InferredArgKind.Bool,
            AppIrTypeKind.List => inferred == InferredArgKind.List,
            AppIrTypeKind.Map => inferred == InferredArgKind.Map,
            AppIrTypeKind.Bytes => inferred == InferredArgKind.List,
            AppIrTypeKind.Unit => inferred == InferredArgKind.Null,
            _ => true
        };
    }

    private static string FormatInferredKind(InferredArgKind kind) => kind switch
    {
        InferredArgKind.String => "String",
        InferredArgKind.Int64 => "Int64",
        InferredArgKind.Float64 => "Float64",
        InferredArgKind.Bool => "Bool",
        InferredArgKind.Null => "nil (non-optional)",
        InferredArgKind.List => "List",
        InferredArgKind.Map => "Map",
        InferredArgKind.Optional => "Optional",
        _ => kind.ToString()
    };

    private static bool IsBalancedParens(string s)
    {
        int depth = 0;
        foreach (var c in s)
        {
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth < 0) return false;
            }
        }
        return depth == 0;
    }

    private static string StripCommentsAndStrings(string source)
    {
        if (string.IsNullOrEmpty(source)) return "";
        var chars = source.ToCharArray();
        bool inStr = false;
        bool inComment = false;
        for (int i = 0; i < chars.Length; i++)
        {
            if (inComment)
            {
                if (chars[i] == '"') inComment = false;
                if (chars[i] != '\n') chars[i] = ' ';
                continue;
            }
            if (inStr)
            {
                if (chars[i] == '\'')
                {
                    if (i + 1 < chars.Length && chars[i + 1] == '\'') { chars[i] = ' '; chars[++i] = ' '; continue; }
                    inStr = false;
                }
                if (chars[i] != '\n') chars[i] = ' ';
                continue;
            }
            if (chars[i] == '"') { inComment = true; chars[i] = ' '; }
            else if (chars[i] == '\'') { inStr = true; chars[i] = ' '; }
        }
        return new string(chars);
    }

    private enum TokKind
    {
        Identifier,
        Keyword,
        String,
        Number,
        Symbol,
        Assign,
        LParen,
        RParen,
        LBracket,
        RBracket,
        LBrace,
        RBrace,
        Period,
        Semicolon,
        Other
    }

    private readonly record struct Tok(TokKind Kind, string Text, int LineOffset);

    private static List<Tok> Tokenize(string src)
    {
        var list = new List<Tok>();
        int i = 0;
        int line = 0;

        while (i < src.Length)
        {
            char c = src[i];
            if (c == '\n') { line++; i++; continue; }
            if (char.IsWhiteSpace(c)) { i++; continue; }

            // Smalltalk comment "..."
            if (c == '"')
            {
                i++;
                while (i < src.Length && src[i] != '"')
                {
                    if (src[i] == '\n') line++;
                    i++;
                }
                if (i < src.Length) i++;
                continue;
            }

            // Smalltalk string '...'
            if (c == '\'')
            {
                int start = i;
                int startLine = line;
                i++;
                while (i < src.Length)
                {
                    if (src[i] == '\n') line++;
                    if (src[i] == '\'')
                    {
                        if (i + 1 < src.Length && src[i + 1] == '\'') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                list.Add(new Tok(TokKind.String, src[start..i], startLine));
                continue;
            }

            // Assign :=
            if (c == ':' && i + 1 < src.Length && src[i + 1] == '=')
            {
                list.Add(new Tok(TokKind.Assign, ":=", line));
                i += 2;
                continue;
            }

            // #{ or #( or #symbol
            if (c == '#')
            {
                if (i + 1 < src.Length && src[i + 1] == '{')
                {
                    list.Add(new Tok(TokKind.LBrace, "#{", line));
                    i += 2;
                    continue;
                }
                if (i + 1 < src.Length && src[i + 1] == '(')
                {
                    list.Add(new Tok(TokKind.LParen, "#(", line));
                    i += 2;
                    continue;
                }
                int start = i++;
                while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] is '_' or ':')) i++;
                list.Add(new Tok(TokKind.Symbol, src[start..i], line));
                continue;
            }

            // Number (including negative literal when not preceded by identifier/number/rparen)
            if (char.IsDigit(c) || (c == '-' && i + 1 < src.Length && char.IsDigit(src[i + 1]) &&
                (list.Count == 0 || list[^1].Kind is not (TokKind.Identifier or TokKind.Number or TokKind.RParen))))
            {
                int start = i++;
                while (i < src.Length && char.IsDigit(src[i])) i++;
                if (i + 1 < src.Length && src[i] == '.' && char.IsDigit(src[i + 1]))
                {
                    i++;
                    while (i < src.Length && char.IsDigit(src[i])) i++;
                }
                list.Add(new Tok(TokKind.Number, src[start..i], line));
                continue;
            }

            // Identifier or keyword (foo:)
            if (char.IsLetter(c) || c == '_')
            {
                int start = i++;
                while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) i++;
                if (i < src.Length && src[i] == ':' && !(i + 1 < src.Length && src[i + 1] == '='))
                {
                    i++;
                    list.Add(new Tok(TokKind.Keyword, src[start..i], line));
                }
                else
                {
                    list.Add(new Tok(TokKind.Identifier, src[start..i], line));
                }
                continue;
            }

            switch (c)
            {
                case '(': list.Add(new Tok(TokKind.LParen, "(", line)); break;
                case ')': list.Add(new Tok(TokKind.RParen, ")", line)); break;
                case '[': list.Add(new Tok(TokKind.LBracket, "[", line)); break;
                case ']': list.Add(new Tok(TokKind.RBracket, "]", line)); break;
                case '{': list.Add(new Tok(TokKind.LBrace, "{", line)); break;
                case '}': list.Add(new Tok(TokKind.RBrace, "}", line)); break;
                case '.': list.Add(new Tok(TokKind.Period, ".", line)); break;
                case ';': list.Add(new Tok(TokKind.Semicolon, ";", line)); break;
                default: list.Add(new Tok(TokKind.Other, c.ToString(), line)); break;
            }
            i++;
        }

        return list;
    }
}
