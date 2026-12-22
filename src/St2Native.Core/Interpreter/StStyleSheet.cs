using System.Text.RegularExpressions;

namespace St2Native.Core.Interpreter;

/// <summary>
/// CSS-like rules an app returns from <c>styles</c>. After <c>view:dispatch:</c> builds the tree,
/// <see cref="Apply"/> fills in each widget's properties from the rules that match it, by kind,
/// style class, the method that drew it, its ancestors, and its position among its siblings.
/// Values written on the widget (or where its method is called) always win over rules.
/// </summary>
public sealed class StStyleSheet
{
    public List<StStyleRule> Rules { get; } = new();

    public void AddRule(string selectorText, Dictionary<object, object?> properties)
    {
        var props = new List<KeyValuePair<string, object?>>();
        foreach (var (key, value) in properties)
        {
            var name = key is StSymbol sym ? sym.Name : key?.ToString()?.TrimStart('#').Trim() ?? "";
            if (name.Length > 0)
                props.Add(new(name.TrimEnd(':'), value));
        }
        foreach (var part in selectorText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            Rules.Add(new StStyleRule(StStyleSelector.Parse(part), props, Rules.Count));
    }

    /// <summary>Set matching rule values on every widget under <paramref name="root"/> that has not set them itself.</summary>
    public void Apply(StWidgetNode root)
    {
        if (Rules.Count == 0)
            return;
        var path = new List<(StWidgetNode Node, int Index, int SiblingCount)>();
        Walk(root, 0, 1, path);
    }

    private void Walk(StWidgetNode node, int index, int siblings, List<(StWidgetNode Node, int Index, int SiblingCount)> path)
    {
        path.Add((node, index, siblings));
        var explicitKeys = node.Props.Keys.ToHashSet(StringComparer.Ordinal);
        var matching = Rules
            .Where(r => r.Selector.Matches(path))
            .OrderBy(r => r.Selector.Specificity)
            .ThenBy(r => r.Order);
        foreach (var rule in matching)
        {
            foreach (var (key, value) in rule.Properties)
            {
                if (explicitKeys.Contains(key) || value is false)
                    continue;
                node.Props[key] = value;
                node.StyleSources[key] = rule.Selector.Text;
            }
        }

        var children = node.Children;
        for (var i = 0; i < children.Count; i++)
            Walk(children[i], i, children.Count, path);
        path.RemoveAt(path.Count - 1);
    }
}

public sealed record StStyleRule(StStyleSelector Selector, IReadOnlyList<KeyValuePair<string, object?>> Properties, int Order);

/// <summary>
/// <c>Card RaisedButton</c>, <c>HorizontalStack &gt; RaisedButton</c>, <c>RaisedButton.danger</c>,
/// <c>counterCard: Label</c>, <c>RaisedButton:first</c>, <c>Label:nth(2)</c>, <c>*</c>.
/// A lowercase name is a method: it matches what that method draws (for <c>counterCard: Label</c>,
/// any Label drawn by <c>counterCard:</c> or inside a widget it drew).
/// </summary>
public sealed class StStyleSelector
{
    private static readonly Regex CompoundPart = new(
        @"\G(?:(?<kind>[A-Z][A-Za-z0-9_]*)|(?<any>\*)|(?<method>[a-z_][A-Za-z0-9_]*:?)|\.(?<cls>[A-Za-z_][A-Za-z0-9_-]*)|:(?<pseudo>first|last|nth\(\s*\d+\s*\)))",
        RegexOptions.Compiled);

    public string Text { get; }
    /// <summary>(classes + positions + methods, kinds); higher wins, like CSS.</summary>
    public (int, int) Specificity { get; }
    private readonly List<(Compound Part, bool ChildOfPrevious)> _parts;

    private StStyleSelector(string text, List<(Compound Part, bool ChildOfPrevious)> parts)
    {
        Text = text;
        _parts = parts;
        Specificity = (parts.Sum(p => p.Part.Classes.Count + p.Part.Positions.Count + (p.Part.Method is null ? 0 : 1)),
            parts.Count(p => p.Part.Kind is not null));
    }

    public static StStyleSelector Parse(string text)
    {
        var tokens = Regex.Split(text.Trim().Replace(">", " > "), @"\s+").Where(t => t.Length > 0).ToList();
        var parts = new List<(Compound Part, bool ChildOfPrevious)>();
        var child = false;
        foreach (var token in tokens)
        {
            if (token == ">")
            {
                child = true;
                continue;
            }
            parts.Add((ParseCompound(token, text), child));
            child = false;
        }
        if (parts.Count == 0)
            throw new InvalidOperationException($"Empty style selector '{text}'.");
        return new StStyleSelector(text.Trim(), parts);
    }

    private static Compound ParseCompound(string token, string whole)
    {
        var c = new Compound();
        var at = 0;
        while (at < token.Length)
        {
            var m = CompoundPart.Match(token, at);
            if (!m.Success || m.Length == 0)
                throw new InvalidOperationException($"Cannot read style selector '{whole}' at '{token[at..]}'.");
            if (m.Groups["kind"].Success) c.Kind = m.Groups["kind"].Value;
            else if (m.Groups["method"].Success) c.Method = m.Groups["method"].Value;
            else if (m.Groups["cls"].Success) c.Classes.Add(m.Groups["cls"].Value);
            else if (m.Groups["pseudo"].Success) c.Positions.Add(m.Groups["pseudo"].Value.Replace(" ", ""));
            at += m.Length;
        }
        return c;
    }

    /// <summary><paramref name="path"/> runs from the root to the widget being styled (last).</summary>
    internal bool Matches(IReadOnlyList<(StWidgetNode Node, int Index, int SiblingCount)> path)
    {
        var subject = path.Count - 1;
        if (!_parts[^1].Part.Matches(path[subject]))
            return false;
        return MatchLeft(path, _parts.Count - 2, subject, _parts[^1].ChildOfPrevious);
    }

    /// <summary>Match parts [0..part] against ancestors of path[below]; <paramref name="child"/> = direct parent only.</summary>
    private bool MatchLeft(IReadOnlyList<(StWidgetNode Node, int Index, int SiblingCount)> path, int part, int below, bool child)
    {
        if (part < 0)
            return true;
        var compound = _parts[part].Part;
        var nextChild = _parts[part].ChildOfPrevious;
        // A bare method scope also covers the widget that method returned itself.
        var lowest = !child && compound.IsMethodOnly ? below : below - 1;
        var highest = child ? below - 1 : 0;
        for (var i = lowest; i >= highest && i >= 0; i--)
        {
            if (compound.Matches(path[i]) && MatchLeft(path, part - 1, i, nextChild))
                return true;
        }
        return false;
    }

    private sealed class Compound
    {
        public string? Kind;
        public string? Method;
        public List<string> Classes { get; } = new();
        public List<string> Positions { get; } = new();

        public bool IsMethodOnly => Method is not null && Kind is null && Classes.Count == 0 && Positions.Count == 0;

        public bool Matches((StWidgetNode Node, int Index, int SiblingCount) at)
        {
            var node = at.Node;
            if (Kind is not null && !string.Equals(node.Kind, Kind, StringComparison.Ordinal))
                return false;
            if (Method is not null && !DrawnBy(node.OriginSelector, Method))
                return false;
            if (Classes.Count > 0)
            {
                var have = StyleClassesOf(node);
                if (!Classes.All(have.Contains))
                    return false;
            }
            foreach (var p in Positions)
            {
                var ok = p switch
                {
                    "first" => at.Index == 0,
                    "last" => at.Index == at.SiblingCount - 1,
                    _ => int.TryParse(p[4..^1], out var n) && at.Index == n - 1
                };
                if (!ok)
                    return false;
            }
            return true;
        }

        private static bool DrawnBy(string? originSelector, string method)
        {
            if (string.IsNullOrEmpty(originSelector))
                return false;
            if (method.EndsWith(':'))
            {
                var colon = originSelector.IndexOf(':');
                return colon >= 0 && string.Equals(originSelector[..(colon + 1)], method, StringComparison.Ordinal);
            }
            return string.Equals(originSelector, method, StringComparison.Ordinal);
        }
    }

    private static HashSet<string> StyleClassesOf(StWidgetNode node)
    {
        var raw = node.Props.TryGetValue("styleClass", out var v) ? v : null;
        var set = new HashSet<string>(StringComparer.Ordinal);
        void Add(object? item)
        {
            var text = item is StSymbol s ? s.Name : item?.ToString();
            if (string.IsNullOrWhiteSpace(text))
                return;
            foreach (var name in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                set.Add(name.TrimStart('#', '.'));
        }
        if (raw is IEnumerable<object?> list)
            foreach (var item in list) Add(item);
        else
            Add(raw);
        return set;
    }
}
