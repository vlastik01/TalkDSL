using System.Text;

namespace St2Native.Core.Designer;

public static class ViewTreeEmitter
{
    private static readonly string[] PreferredPropOrder =
    {
        "isOn",
        "text",
        "placeholder",
        "items",
        "source",
        "fontSize",
        "spacing",
        "padding",
        "alignment",
        "orientation",
        "breakpoint",
        "elevation",
        "minLength",
        "width",
        "height",
        "cornerRadius",
        "backgroundColor",
        "foregroundColor",
        "color",
        "opacity",
        "onTap",
        "onChange"
    };

    private static readonly string[] PreferredFlagOrder =
    {
        "bold",
        "italic",
        "aspectFit",
        "flyout"
    };

    public static string EmitViewMethod(
        string className,
        DesignerWidgetNode root,
        string protocol = "ui-views")
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{className} >> view: model dispatch: dispatch [");
        sb.AppendLine($"    <protocol: '{protocol}'>");
        sb.AppendLine($"    ^ {EmitWidgetExpression(root, indentLevel: 1)}");
        sb.Append(']');
        return sb.ToString();
    }

    public static string EmitWidgetExpression(DesignerWidgetNode node, int indentLevel = 0)
    {
        var pad = new string(' ', (indentLevel + 1) * 4);
        var segments = new List<string>();

        var emittedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in PreferredPropOrder)
        {
            if (node.Properties.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
            {
                segments.Add($"{key}: {val.Trim()}");
                emittedKeys.Add(key);
            }
        }

        foreach (var kv in node.Properties.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (emittedKeys.Contains(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                continue;
            segments.Add($"{kv.Key}: {kv.Value.Trim()}");
        }

        var emittedFlags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var flag in PreferredFlagOrder)
        {
            if (node.Flags.Contains(flag))
            {
                segments.Add(flag);
                emittedFlags.Add(flag);
            }
        }

        foreach (var flag in node.Flags.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!emittedFlags.Contains(flag))
                segments.Add(flag);
        }

        foreach (var child in node.Children)
        {
            var childExpr = EmitWidgetExpression(child, indentLevel + 1);
            segments.Add($"add: ({childExpr})");
        }

        if (segments.Count == 0)
            return $"{node.Kind} new yourself";

        bool isCompactLeaf = !node.IsContainer &&
                             node.Children.Count == 0 &&
                             segments.Count <= 4 &&
                             segments.All(s => !s.Contains('\n'));

        if (isCompactLeaf)
            return $"{node.Kind} new {string.Join("; ", segments)}; yourself";

        var sb = new StringBuilder();
        sb.AppendLine($"{node.Kind} new");
        foreach (var seg in segments)
            sb.AppendLine($"{pad}{seg};");
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }
}
