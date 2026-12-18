using System.Text;
using St2Native.Core.Ast;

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
        "onChange",
        "isOpen",
        "paneWidth",
        "onDismiss"
    };

    private static readonly string[] PreferredFlagOrder =
    {
        "bold",
        "italic",
        "aspectFit"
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

    public static Dictionary<string, DesignerWidgetNode> CollectMethodRoots(string entrySelector, DesignerWidgetNode root)
    {
        var roots = new Dictionary<string, DesignerWidgetNode>(StringComparer.Ordinal);
        roots[string.IsNullOrEmpty(root.OwnerSelector) ? entrySelector : root.OwnerSelector] = root;
        WalkMethodRoots(root, roots);
        return roots;
    }

    public static string EmitMethod(MethodNode method, DesignerWidgetNode root)
    {
        var header = method.RawSource
            .Split('\n')[0]
            .Trim()
            .TrimEnd();
        if (!header.EndsWith('['))
            header = header.TrimEnd() + " [";
        var protocol = string.IsNullOrWhiteSpace(method.Protocol) ? "ui-views" : method.Protocol;
        var expr = EmitWidgetExpression(root, indentLevel: 1);
        var sb = new StringBuilder();
        sb.AppendLine(header);
        sb.AppendLine($"    <protocol: '{protocol}'>");
        if (method.Temporaries.Count > 0)
            sb.AppendLine($"    | {string.Join(' ', method.Temporaries)} |");
        sb.AppendLine($"    ^ {expr}");
        sb.Append(']');
        return sb.ToString();
    }

    private static void WalkMethodRoots(DesignerWidgetNode node, Dictionary<string, DesignerWidgetNode> roots)
    {
        if (node.IsMethodLink && node.LinkedSelector is string selector && node.Children.Count > 0)
        {
            roots[selector] = node.Children[0];
            WalkMethodRoots(node.Children[0], roots);
            return;
        }

        foreach (var child in node.Children)
            WalkMethodRoots(child, roots);
    }

    public static string EmitWidgetExpression(DesignerWidgetNode node, int indentLevel = 0)
    {
        if (!string.IsNullOrWhiteSpace(node.LinkedCall))
            return node.LinkedCall.Trim();
        if (node.IsScreenMatch)
            return EmitScreenMatch(node);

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

        if (node.Kind == "Flyout")
        {
            if (node.Children.Count > 0 && !string.IsNullOrEmpty(node.Children[0].Kind))
                segments.Add($"flyout: ({EmitWidgetExpression(node.Children[0], indentLevel + 1)})");
            if (node.Children.Count > 1 && !string.IsNullOrEmpty(node.Children[1].Kind))
                segments.Add($"detail: ({EmitWidgetExpression(node.Children[1], indentLevel + 1)})");
            for (int i = 2; i < node.Children.Count; i++)
            {
                if (string.IsNullOrEmpty(node.Children[i].Kind)) continue;
                segments.Add($"add: ({EmitWidgetExpression(node.Children[i], indentLevel + 1)})");
            }
        }
        else
        {
            foreach (var child in node.Children)
            {
                if (string.IsNullOrEmpty(child.Kind)) continue;
                segments.Add($"add: ({EmitWidgetExpression(child, indentLevel + 1)})");
            }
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

    private static string EmitScreenMatch(DesignerWidgetNode node)
    {
        var sb = new StringBuilder();
        sb.Append(node.MatchReceiver?.Trim());
        sb.AppendLine(" match: #{");
        foreach (var child in node.Children)
        {
            var key = string.IsNullOrWhiteSpace(child.MatchKey) ? "#_" : child.MatchKey;
            var expr = EmitWidgetExpression(child, indentLevel: 2).Replace("\n", "\n        ");
            sb.Append("        ");
            sb.Append(key);
            sb.Append(" -> [ ");
            sb.Append(expr);
            sb.AppendLine(" ].");
        }
        sb.Append("    }");
        return sb.ToString();
    }
}
