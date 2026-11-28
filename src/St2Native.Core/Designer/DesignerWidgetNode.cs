using St2Native.Core.Workspace;

namespace St2Native.Core.Designer;

public sealed record DesignerPaletteItem(
    string Kind,
    string Category,
    string Summary,
    bool IsContainer);

public sealed record MvuAppMetadata(
    string ClassName,
    IReadOnlyList<string> ModelKeys,
    IReadOnlyList<string> MessageSymbols);

public sealed class DesignerWidgetNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Kind { get; set; } = "VerticalStack";
    public Dictionary<string, string> Properties { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DesignerWidgetNode> Children { get; } = new();

    public bool IsContainer => DesignerWidgetCatalog.IsContainerKind(Kind);

    public string? GetProp(string key)
        => Properties.TryGetValue(key, out var val) ? val : null;

    public void SetOrRemoveProp(string key, string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
            Properties.Remove(key);
        else
            Properties[key] = expression.Trim();
    }

    public bool HasFlag(string flag) => Flags.Contains(flag);

    public void SetFlag(string flag, bool enabled)
    {
        if (enabled) Flags.Add(flag);
        else Flags.Remove(flag);
    }

    public DesignerWidgetNode DeepClone(bool preserveIds = true)
    {
        var copy = new DesignerWidgetNode
        {
            Id = preserveIds ? Id : Guid.NewGuid().ToString("N")[..8],
            Kind = Kind
        };
        foreach (var kv in Properties)
            copy.Properties[kv.Key] = kv.Value;
        foreach (var f in Flags)
            copy.Flags.Add(f);
        foreach (var child in Children)
            copy.Children.Add(child.DeepClone(preserveIds));
        return copy;
    }

    public DesignerWidgetNode? FindById(string id)
    {
        if (Id == id) return this;
        foreach (var child in Children)
        {
            var found = child.FindById(id);
            if (found is not null) return found;
        }
        return null;
    }

    public DesignerWidgetNode? FindParentOf(string childId)
    {
        foreach (var child in Children)
        {
            if (child.Id == childId) return this;
            var nested = child.FindParentOf(childId);
            if (nested is not null) return nested;
        }
        return null;
    }

    public string GetOutlineSummary()
    {
        var label = GetProp("text") ?? GetProp("isOn") ?? GetProp("placeholder") ?? GetProp("items") ?? GetProp("source");
        if (string.IsNullOrWhiteSpace(label))
            return IsContainer ? $"{Kind} ({Children.Count})" : Kind;

        var trimmed = label.Trim();
        if (trimmed.Length > 28) trimmed = trimmed[..25] + "...";
        return $"{Kind}: {trimmed}";
    }
}

public static class DesignerWidgetCatalog
{
    private static readonly HashSet<string> ContainerKinds = new(StringComparer.Ordinal)
    {
        "VerticalStack",
        "HorizontalStack",
        "ResponsiveStack",
        "Card",
        "ScrollView",
        "Flyout"
    };

    public static IReadOnlyList<DesignerPaletteItem> Palette { get; } = new[]
    {
        new DesignerPaletteItem("VerticalStack", "Layouts", "Stack children top-to-bottom", true),
        new DesignerPaletteItem("HorizontalStack", "Layouts", "Stack children side-by-side", true),
        new DesignerPaletteItem("ResponsiveStack", "Layouts", "Adaptive stack by breakpoint", true),
        new DesignerPaletteItem("Card", "Layouts", "Rounded framed surface", true),
        new DesignerPaletteItem("ScrollView", "Layouts", "Scrollable viewport container", true),
        new DesignerPaletteItem("Flyout", "Layouts", "Navigation drawer with detail content", true),
        new DesignerPaletteItem("Label", "Controls", "Static or model-bound text", false),
        new DesignerPaletteItem("Button", "Controls", "Interactive MVU dispatch button", false),
        new DesignerPaletteItem("TextField", "Controls", "Editable single-line text input", false),
        new DesignerPaletteItem("Switch", "Controls", "Interactive boolean toggle switch", false),
        new DesignerPaletteItem("ListView", "Controls", "Collection-bound vertical list", false),
        new DesignerPaletteItem("Image", "Controls", "Asset or remote image", false),
        new DesignerPaletteItem("Spacer", "Controls", "Flexible layout gap", false)
    };

    public static bool IsContainerKind(string kind) => ContainerKinds.Contains(kind);

    public static bool IsKnownWidgetKind(string kind)
        => BuiltInClassCatalog.IsWidgetClass(kind) || Palette.Any(p => p.Kind == kind);

    public static DesignerWidgetNode CreateDefault(string kind)
    {
        var node = new DesignerWidgetNode { Kind = kind };
        switch (kind)
        {
            case "VerticalStack":
                node.Properties["spacing"] = "12";
                node.Properties["padding"] = "16";
                break;
            case "HorizontalStack":
                node.Properties["spacing"] = "10";
                break;
            case "ResponsiveStack":
                node.Properties["spacing"] = "12";
                node.Properties["breakpoint"] = "600";
                break;
            case "Card":
                node.Properties["padding"] = "16";
                node.Properties["cornerRadius"] = "10";
                node.Properties["spacing"] = "8";
                break;
            case "ScrollView":
                node.Properties["orientation"] = "#vertical";
                break;
            case "Flyout":
                node.Properties["isOpen"] = "false";
                node.Properties["paneWidth"] = "250";
                node.Properties["onDismiss"] = "[ dispatch value: #closeMenu ]";
                break;
            case "Label":
                node.Properties["text"] = "'New Label'";
                node.Properties["fontSize"] = "16";
                break;
            case "Button":
                node.Properties["text"] = "'Button'";
                node.Properties["onTap"] = "[ dispatch value: #action ]";
                break;
            case "TextField":
                node.Properties["text"] = "''";
                node.Properties["placeholder"] = "'Enter text...'";
                node.Properties["onChange"] = "[ :val | dispatch value: #{ #type -> #setText. #value -> val } ]";
                break;
            case "Switch":
                node.Properties["isOn"] = "false";
                node.Properties["onChange"] = "[ :val | dispatch value: #{ #type -> #setEnabled. #value -> val } ]";
                break;
            case "ListView":
                node.Properties["items"] = "#( 'Item 1' 'Item 2' )";
                node.Properties["spacing"] = "8";
                break;
            case "Image":
                node.Properties["source"] = "'logo.png'";
                node.Flags.Add("aspectFit");
                break;
            case "Spacer":
                node.Properties["minLength"] = "12";
                break;
        }
        return node;
    }

    public static string FormatSmalltalkString(string text)
        => "'" + text.Replace("'", "''") + "'";

    public static bool TryUnquoteSmalltalkString(string? expr, out string unquoted)
    {
        unquoted = string.Empty;
        if (string.IsNullOrWhiteSpace(expr)) return false;
        var trimmed = expr.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '\'' || trimmed[^1] != '\'')
            return false;

        // Ensure there is no unescaped quote inside (which would mean `'a', 'b'` concatenation).
        for (int i = 1; i < trimmed.Length - 1; i++)
        {
            if (trimmed[i] == '\'')
            {
                if (i + 1 < trimmed.Length - 1 && trimmed[i + 1] == '\'')
                {
                    i++;
                    continue;
                }
                return false;
            }
        }

        unquoted = trimmed[1..^1].Replace("''", "'");
        return true;
    }
}
