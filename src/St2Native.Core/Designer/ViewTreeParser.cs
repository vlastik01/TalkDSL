using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Parsing;
using St2Native.Core.Workspace;

namespace St2Native.Core.Designer;

public sealed record ViewTreeParseResult(
    bool Success,
    DesignerWidgetNode? Root,
    string? Error,
    bool IsDynamicOverride = false);

public static class ViewTreeParser
{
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
            return new ViewTreeParseResult(false, null,
                cleaned.Contains('^')
                    ? "This widget is chosen in code (returned inside a block); edit its method in the browser."
                    : "No widget return expression (^ ...) found in view:dispatch:.");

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

    /// <summary>
    /// Parse <c>view:dispatch:</c> and inline helper methods and <c>match:</c> screens
    /// so each widget records the method that owns it.
    /// </summary>
    public static ViewTreeParseResult ParseApp(SmalltalkWorkspace workspace, string className)
    {
        var method = FindInstanceMethod(workspace, className, "view:dispatch:");
        if (method is null)
            return new ViewTreeParseResult(false, null, $"{className} does not define view:dispatch:.");

        var parsed = ParseMethod(method);
        if (!parsed.Success || parsed.Root is null)
            return parsed;

        LinkHelpers(workspace, className, parsed.Root, new HashSet<string>(StringComparer.Ordinal));
        AssignOrigins(parsed.Root, method.Selector, 0);
        return parsed;
    }

    public static MethodNode? FindInstanceMethod(SmalltalkWorkspace workspace, string className, string selector)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = className;
        while (!string.IsNullOrWhiteSpace(current) && visited.Add(current))
        {
            var method = workspace.AllMethods.FirstOrDefault(m =>
                m.ClassName == current && !m.IsClassSide && m.Selector == selector);
            if (method is not null)
                return method;
            current = workspace.Classes.FirstOrDefault(c => c.Name == current)?.SuperclassName;
        }
        return null;
    }

    public static void LinkHelpers(
        SmalltalkWorkspace workspace,
        string className,
        DesignerWidgetNode node,
        HashSet<string> stack)
    {
        if (node.IsMethodLink && node.LinkedSelector is string selector)
        {
            if (!stack.Add(selector))
                return;
            var method = FindInstanceMethod(workspace, className, selector);
            if (method is not null)
            {
                var parsed = ParseBody(method.BodySource);
                if (parsed.Success && parsed.Root is not null)
                {
                    node.Children.Clear();
                    node.Children.Add(parsed.Root);
                    LinkHelpers(workspace, className, parsed.Root, stack);
                }
            }
            stack.Remove(selector);
            return;
        }

        foreach (var child in node.Children.ToList())
            LinkHelpers(workspace, className, child, stack);
    }

    /// <summary>
    /// Number <c>Widget new</c> in the order the interpreter creates them.
    /// A <c>match:</c> arm starts at the same index because only one arm runs.
    /// A helper call numbers its own method from zero.
    /// </summary>
    public static int AssignOrigins(DesignerWidgetNode node, string ownerSelector, int next)
    {
        node.OwnerSelector = ownerSelector;
        if (node.IsMethodLink)
        {
            if (node.Children.Count > 0 && node.LinkedSelector is string selector)
                AssignOrigins(node.Children[0], selector, 0);
            return next;
        }

        if (node.IsScreenMatch)
        {
            foreach (var branch in node.Children)
                AssignOrigins(branch, ownerSelector, next);
            return next;
        }

        node.OriginIndex = next++;
        foreach (var child in node.Children)
            next = AssignOrigins(child, ownerSelector, next);
        return next;
    }

    public static DesignerWidgetNode? FindByOrigin(DesignerWidgetNode node, string selector, int originIndex)
    {
        if (!node.IsMethodLink && !node.IsScreenMatch &&
            node.OriginIndex == originIndex &&
            string.Equals(node.OwnerSelector, selector, StringComparison.Ordinal))
            return node;

        if (node.IsMethodLink)
        {
            if (node.Children.Count > 0)
                return FindByOrigin(node.Children[0], selector, originIndex);
            return null;
        }

        foreach (var child in node.Children)
        {
            var found = FindByOrigin(child, selector, originIndex);
            if (found is not null)
                return found;
        }
        return null;
    }

    public static ViewTreeParseResult ParseWidgetExpression(string expr)
    {
        var parsed = SmalltalkParser.ParseViewExpression(expr, DesignerWidgetCatalog.IsKnownWidgetKind);
        if (!parsed.Success || parsed.Root is null)
            return new ViewTreeParseResult(false, null, parsed.Error);
        return new ViewTreeParseResult(true, ToDesigner(parsed.Root), null);
    }

    private static readonly HashSet<string> StructuralKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "call", "selector", "receiver", "matchKey"
    };

    private static DesignerWidgetNode ToDesigner(UiWidgetNode src)
    {
        var node = new DesignerWidgetNode { Kind = src.Kind };
        if (string.Equals(src.Kind, "MethodLink", StringComparison.Ordinal))
        {
            src.Properties.TryGetValue("call", out var call);
            src.Properties.TryGetValue("selector", out var selector);
            node.LinkedCall = call;
            node.LinkedSelector = selector;
        }
        if (string.Equals(src.Kind, "ScreenMatch", StringComparison.Ordinal))
        {
            src.Properties.TryGetValue("receiver", out var receiver);
            node.MatchReceiver = receiver;
        }
        if (src.Properties.TryGetValue("matchKey", out var matchKey))
            node.MatchKey = matchKey;

        foreach (var kv in src.Properties)
        {
            if (StructuralKeys.Contains(kv.Key))
                continue;
            node.Properties[kv.Key] = kv.Value;
        }
        foreach (var flag in src.Flags)
            node.Flags.Add(flag);
        foreach (var child in src.Children)
            node.Children.Add(ToDesigner(child));
        return node;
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

        // Returns only inside blocks (ifTrue: [ ^ … ]) — the widget is chosen in code.
        if (body.Contains('^'))
            return string.Empty;
        // Fallback: treat entire body as expression if no explicit caret.
        return body.Trim();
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
}
