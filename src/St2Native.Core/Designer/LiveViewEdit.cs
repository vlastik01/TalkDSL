using St2Native.Core.Workspace;

namespace St2Native.Core.Designer;

public sealed record LiveEditProps(string Kind, string Text, string BackgroundColor, string Padding);

/// <summary>
/// Reads and writes one widget inside the method that created it.
/// The Live window stamps that method and a creation index on each control.
/// </summary>
public static class LiveViewEdit
{
    public static bool TryRead(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        out LiveEditProps props,
        out string? error)
    {
        props = new LiveEditProps("", "", "", "");
        var node = FindOwned(workspace, className, selector, originIndex, out error);
        if (node is null)
            return false;
        props = new LiveEditProps(
            node.Kind,
            node.GetProp("text") ?? "",
            node.GetProp("backgroundColor") ?? "",
            node.GetProp("padding") ?? "");
        return true;
    }

    public static bool TryApply(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        string text,
        string backgroundColor,
        string padding,
        out string? error)
    {
        var method = ViewTreeParser.FindInstanceMethod(workspace, className, selector);
        if (method is null)
        {
            error = $"{className}>>{selector} was not found.";
            return false;
        }

        var parsed = ViewTreeParser.ParseBody(method.BodySource);
        if (!parsed.Success || parsed.Root is null)
        {
            error = parsed.Error ?? "Could not parse the method that owns this widget.";
            return false;
        }

        ViewTreeParser.LinkHelpers(workspace, className, parsed.Root, new HashSet<string>(StringComparer.Ordinal));
        ViewTreeParser.AssignOrigins(parsed.Root, selector, 0);
        var node = ViewTreeParser.FindByOrigin(parsed.Root, selector, originIndex);
        if (node is null)
        {
            error = $"No widget #{originIndex} in {selector}.";
            return false;
        }

        node.SetOrRemoveProp("text", NormalizeExpression(text, quotePlain: true));
        node.SetOrRemoveProp("backgroundColor", NormalizeExpression(backgroundColor, quotePlain: true));
        node.SetOrRemoveProp("padding", NormalizeExpression(padding, quotePlain: false));

        var source = ViewTreeEmitter.EmitMethod(method, MethodRoot(parsed.Root, selector));
        workspace.SaveMethodSource(method, source, rebuildTargets: false);
        error = null;
        return true;
    }

    private static DesignerWidgetNode? FindOwned(
        SmalltalkWorkspace workspace,
        string className,
        string selector,
        int originIndex,
        out string? error)
    {
        var method = ViewTreeParser.FindInstanceMethod(workspace, className, selector);
        if (method is null)
        {
            error = $"{className}>>{selector} was not found.";
            return null;
        }

        var parsed = ViewTreeParser.ParseBody(method.BodySource);
        if (!parsed.Success || parsed.Root is null)
        {
            error = parsed.Error ?? "Could not parse the method that owns this widget.";
            return null;
        }

        ViewTreeParser.LinkHelpers(workspace, className, parsed.Root, new HashSet<string>(StringComparer.Ordinal));
        ViewTreeParser.AssignOrigins(parsed.Root, selector, 0);
        var node = ViewTreeParser.FindByOrigin(parsed.Root, selector, originIndex);
        if (node is null)
            error = $"No widget #{originIndex} in {selector}.";
        else
            error = null;
        return node;
    }

    /// <summary>
    /// The node <see cref="ViewTreeEmitter.EmitMethod"/> should print for <paramref name="selector"/>.
    /// Helper calls inside this method are a different method's root.
    /// </summary>
    private static DesignerWidgetNode MethodRoot(DesignerWidgetNode parsedRoot, string selector)
    {
        if (string.Equals(parsedRoot.OwnerSelector, selector, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(parsedRoot.OwnerSelector))
            return parsedRoot;
        return parsedRoot;
    }

    public static string NormalizeExpression(string? raw, bool quotePlain)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";
        var trimmed = raw.Trim();
        if (!quotePlain)
            return trimmed;
        if (trimmed.StartsWith('\'') || trimmed.StartsWith('(') ||
            trimmed.Contains("model", StringComparison.Ordinal) ||
            trimmed is "true" or "false")
            return trimmed;
        if (trimmed.StartsWith('#') && (trimmed.Length < 2 || !char.IsDigit(trimmed[1])))
            return trimmed;
        return DesignerWidgetCatalog.FormatSmalltalkString(trimmed);
    }
}
