using System.Text.Json;
using System.Text.RegularExpressions;
using St2Native.Core.Interpreter;

namespace St2Native.Core.Designer;

/// <summary>
/// Widget tree the desktop interpreter just built, as one JSON text frame
/// a phone can draw without recompiling.
/// </summary>
public static class LiveSceneCodec
{
    private static readonly Regex DispatchSymbolRegex = new(
        @"dispatch\s+value:\s+#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    private static readonly Regex DispatchTypeRegex = new(
        @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    public static string ToSceneCommand(StWidgetNode root)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("command", "scene");
            writer.WritePropertyName("root");
            WriteNode(writer, root);
            writer.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string ReleaseCommand { get; } = """{"command":"release"}""";

    private static void WriteNode(Utf8JsonWriter writer, StWidgetNode node)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", node.Kind ?? "");
        WriteProp(writer, "text", node);
        WriteProp(writer, "placeholder", node);
        WriteProp(writer, "fontSize", node);
        WriteProp(writer, "spacing", node);
        WriteProp(writer, "padding", node);
        WriteProp(writer, "backgroundColor", node);
        WriteProp(writer, "foregroundColor", node);
        WriteProp(writer, "color", node);
        WriteProp(writer, "isOpen", node);
        var tap = MessageName(BlockProp(node, "onTap") ?? node.OnTap);
        if (tap is not null)
            writer.WriteString("onTap", tap);
        var change = MessageName(node.Props.TryGetValue("onChange", out var onChange) ? onChange as StBlock : null);
        if (change is not null)
            writer.WriteString("onChange", change);
        var select = MessageName(node.Props.TryGetValue("onSelect", out var onSelect) ? onSelect as StBlock : null);
        if (select is not null)
            writer.WriteString("onSelect", select);
        if (node.Props.TryGetValue("items", out var items) && items is IEnumerable<object?> list && items is not string)
        {
            writer.WritePropertyName("items");
            writer.WriteStartArray();
            foreach (var item in list)
                writer.WriteStringValue(ItemText(item));
            writer.WriteEndArray();
        }
        writer.WritePropertyName("children");
        writer.WriteStartArray();
        foreach (var child in node.Children)
        {
            if (string.IsNullOrEmpty(child.Kind))
                continue;
            WriteNode(writer, child);
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static StBlock? BlockProp(StWidgetNode node, string name)
        => node.Props.TryGetValue(name, out var value) ? value as StBlock : null;

    private static void WriteProp(Utf8JsonWriter writer, string name, StWidgetNode node)
    {
        if (!node.Props.TryGetValue(name, out var value) || value is null || value is StBlock)
            return;
        writer.WriteString(name, ItemText(value));
    }

    private static string ItemText(object? value) => value switch
    {
        null => "",
        StSymbol sym => sym.Name,
        bool b => b ? "true" : "false",
        _ => value.ToString() ?? ""
    };

    public static string? MessageName(StBlock? block)
    {
        if (block is null || string.IsNullOrWhiteSpace(block.Body))
            return null;
        var typed = DispatchTypeRegex.Match(block.Body);
        if (typed.Success)
            return typed.Groups[1].Value;
        var symbol = DispatchSymbolRegex.Match(block.Body);
        return symbol.Success ? symbol.Groups[1].Value : null;
    }
}
