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

    /// <summary><c>self menu: model dispatch: dispatch</c> kept verbatim when this node is a helper call.</summary>
    public string? LinkedCall { get; set; }
    /// <summary>Compact selector of <see cref="LinkedCall"/>, such as <c>menu:model:dispatch:</c>.</summary>
    public string? LinkedSelector { get; set; }
    /// <summary>Receiver of a <c>match:</c> screen switch, such as <c>(model at: #screen)</c>.</summary>
    public string? MatchReceiver { get; set; }
    /// <summary>Branch key when this node is one arm of a screen match (<c>#detail</c>, <c>#_</c>).</summary>
    public string? MatchKey { get; set; }
    /// <summary>Method whose source owns this widget. Helper calls keep their own selector.</summary>
    public string? OwnerSelector { get; set; }
    /// <summary>Depth-first <c>Widget new</c> index inside <see cref="OwnerSelector"/>. Matches the Live window stamp.</summary>
    public int OriginIndex { get; set; } = -1;

    public bool IsMethodLink => !string.IsNullOrEmpty(LinkedCall);
    public bool IsScreenMatch => !string.IsNullOrEmpty(MatchReceiver);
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
            Kind = Kind,
            LinkedCall = LinkedCall,
            LinkedSelector = LinkedSelector,
            MatchReceiver = MatchReceiver,
            MatchKey = MatchKey,
            OwnerSelector = OwnerSelector,
            OriginIndex = OriginIndex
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
        if (IsMethodLink)
            return LinkedSelector ?? LinkedCall ?? "self";
        if (IsScreenMatch)
            return "match: " + MatchReceiver;
        var label = GetProp("text") ?? GetProp("isOn") ?? GetProp("placeholder") ?? GetProp("items") ?? GetProp("source");
        var prefix = string.IsNullOrEmpty(MatchKey) ? "" : MatchKey + " ";
        if (string.IsNullOrWhiteSpace(label))
            return prefix + (IsContainer ? $"{Kind} ({Children.Count})" : Kind);

        var trimmed = label.Trim();
        if (trimmed.Length > 28) trimmed = trimmed[..25] + "...";
        return $"{prefix}{Kind}: {trimmed}";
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
        "Flyout",
        "Grid"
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
        new DesignerPaletteItem("RaisedButton", "Controls", "3D push button that sinks while held", false),
        new DesignerPaletteItem("TextField", "Controls", "Editable single-line text input", false),
        new DesignerPaletteItem("Switch", "Controls", "Interactive boolean toggle switch", false),
        new DesignerPaletteItem("ListView", "Controls", "Collection-bound vertical list", false),
        new DesignerPaletteItem("Image", "Controls", "Asset or remote image", false),
        new DesignerPaletteItem("Spacer", "Controls", "Flexible layout gap", false),
        new DesignerPaletteItem("Grid", "Layouts", "Star rows and columns", true),
        new DesignerPaletteItem("BoxView", "Controls", "Filled rectangle", false),
        new DesignerPaletteItem("CheckBox", "Controls", "Boolean checkbox", false),
        new DesignerPaletteItem("Slider", "Controls", "Numeric slider", false),
        new DesignerPaletteItem("Picker", "Controls", "Single-choice picker", false),
        new DesignerPaletteItem("SearchBar", "Controls", "Search field", false),
        new DesignerPaletteItem("ActivityIndicator", "Controls", "Busy spinner", false),
        new DesignerPaletteItem("WebView", "Controls", "Embedded web content", false)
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
            case "RaisedButton":
                node.Properties["text"] = "'Press'";
                node.Properties["backgroundColor"] = "'#FFF59D'";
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
            case "Grid":
                node.Properties["columns"] = "2";
                node.Properties["spacing"] = "8";
                break;
            case "BoxView":
                node.Properties["backgroundColor"] = "'#00897B'";
                node.Properties["height"] = "8";
                break;
            case "CheckBox":
                node.Properties["text"] = "'Done'";
                node.Properties["isOn"] = "false";
                node.Properties["onChange"] = "[ :val | dispatch value: #{ #type -> #setDone. #value -> val } ]";
                break;
            case "Slider":
                node.Properties["value"] = "0";
                node.Properties["onChange"] = "[ :val | dispatch value: #{ #type -> #setValue. #value -> val } ]";
                break;
            case "Picker":
                node.Properties["items"] = "#( 'One' 'Two' )";
                node.Properties["onSelect"] = "[ :item | dispatch value: #{ #type -> #pick. #value -> item asString } ]";
                break;
            case "SearchBar":
                node.Properties["text"] = "''";
                node.Properties["placeholder"] = "'Search'";
                node.Properties["onChange"] = "[ :val | dispatch value: #{ #type -> #setQuery. #value -> val } ]";
                break;
            case "ActivityIndicator":
                node.Properties["isRunning"] = "true";
                break;
            case "WebView":
                node.Properties["source"] = "'https://example.com'";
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
