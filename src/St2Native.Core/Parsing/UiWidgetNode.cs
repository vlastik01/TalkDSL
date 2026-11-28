namespace St2Native.Core.Parsing;

/// <summary>
/// Widget cascade AST. <c>flyout:</c> is <c>Children[0]</c> and <c>detail:</c> is <c>Children[1]</c>.
/// Other keyword messages stay in <see cref="Properties"/>.
/// </summary>
public sealed class UiWidgetNode
{
    public string Kind { get; set; } = string.Empty;
    public Dictionary<string, string> Properties { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Flags { get; } = new();
    public List<UiWidgetNode> Children { get; } = new();
}

public readonly record struct UiWidgetParseResult(bool Success, UiWidgetNode? Root, string? Error);
