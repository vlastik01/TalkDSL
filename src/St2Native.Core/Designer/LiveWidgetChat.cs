using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Designer;

/// <summary>One change the property-sheet chat wants applied to the selected widget.</summary>
public enum LiveWidgetChatOp
{
    Set,
    Remove,
    Flag,
    Query,
    List,
    Help
}

/// <summary>A planned edit or a read-only reply. <paramref name="FlagOn"/> is used when <see cref="Op"/> is <see cref="LiveWidgetChatOp.Flag"/>.</summary>
public sealed record LiveWidgetChatEdit(LiveWidgetChatOp Op, string? Key = null, string? Value = null, bool FlagOn = false);

/// <summary>What the chat understood: a reply to show, plus any edits to apply.</summary>
public sealed record LiveWidgetChatPlan(string Reply, IReadOnlyList<LiveWidgetChatEdit> Edits, bool Understood);

/// <summary>
/// Turns a chat line about the selected widget into property-sheet edits.
/// Understands Smalltalk cascades (<c>padding: 20</c>) and short English (<c>set padding to 20</c>).
/// </summary>
public static class LiveWidgetChat
{
    private static readonly Regex Number = new(@"^-?\d+(\.\d+)?$", RegexOptions.Compiled);
    private static readonly Regex Hex = new(@"^#?[0-9A-Fa-f]{3,8}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pad"] = "padding",
        ["padding"] = "padding",
        ["margin"] = "margin",
        ["radius"] = "cornerRadius",
        ["corners"] = "cornerRadius",
        ["corner"] = "cornerRadius",
        ["rounded"] = "cornerRadius",
        ["cornerradius"] = "cornerRadius",
        ["background"] = "backgroundColor",
        ["bg"] = "backgroundColor",
        ["fill"] = "backgroundColor",
        ["backgroundcolor"] = "backgroundColor",
        ["foreground"] = "foregroundColor",
        ["fg"] = "foregroundColor",
        ["textcolor"] = "textColor",
        ["color"] = "color",
        ["border"] = "borderColor",
        ["bordercolor"] = "borderColor",
        ["borderthickness"] = "borderThickness",
        ["borderwidth"] = "borderWidth",
        ["width"] = "width",
        ["height"] = "height",
        ["opacity"] = "opacity",
        ["fontsize"] = "fontSize",
        ["size"] = "fontSize",
        ["text"] = "text",
        ["title"] = "title",
        ["placeholder"] = "placeholder",
        ["spacing"] = "spacing",
        ["elevation"] = "elevation"
    };

    private static readonly Dictionary<string, string> ColorNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["white"] = "#FFFFFF",
        ["black"] = "#000000",
        ["red"] = "#FF3B30",
        ["green"] = "#34C759",
        ["blue"] = "#007AFF",
        ["yellow"] = "#FFCC00",
        ["orange"] = "#FF9500",
        ["purple"] = "#AF52DE",
        ["pink"] = "#FF2D55",
        ["gray"] = "#8E8E93",
        ["grey"] = "#8E8E93",
        ["transparent"] = "#00000000"
    };

    public static string Greeting(string kind)
        => $"Editing this {kind}. Try: set padding to 20, make background white, or padding: 18; cornerRadius: 24. Type help for more.";

    public static LiveWidgetChatPlan Plan(
        string message,
        string kind,
        IReadOnlyList<LiveWidgetProperty> properties,
        IReadOnlyList<LiveWidgetOption> options)
    {
        var text = (message ?? "").Trim();
        if (text.Length == 0)
            return new LiveWidgetChatPlan("Type a change for this widget.", [], false);

        var keys = Keys(properties, options);
        if (IsHelp(text))
            return new LiveWidgetChatPlan(HelpText(kind, keys), [new LiveWidgetChatEdit(LiveWidgetChatOp.Help)], true);
        if (IsList(text))
            return new LiveWidgetChatPlan(ListText(kind, properties), [new LiveWidgetChatEdit(LiveWidgetChatOp.List)], true);

        var clauses = SplitClauses(text, keys);
        var edits = new List<LiveWidgetChatEdit>();
        var notes = new List<string>();
        foreach (var clause in clauses)
        {
            if (!TryPlanClause(clause, properties, options, keys, out var edit, out var note))
                return new LiveWidgetChatPlan(note, [], false);
            edits.Add(edit);
            notes.Add(note);
        }

        var mutating = edits.Where(e => e.Op is LiveWidgetChatOp.Set or LiveWidgetChatOp.Remove or LiveWidgetChatOp.Flag).ToList();
        return new LiveWidgetChatPlan(string.Join(" ", notes), mutating.Count > 0 ? mutating : edits, true);
    }

    private static bool TryPlanClause(
        string clause,
        IReadOnlyList<LiveWidgetProperty> properties,
        IReadOnlyList<LiveWidgetOption> options,
        HashSet<string> keys,
        out LiveWidgetChatEdit edit,
        out string note)
    {
        edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Help);
        note = "";
        var text = clause.Trim().TrimEnd('.', '!', '?');
        if (text.Length == 0)
        {
            note = "That line was empty.";
            return false;
        }

        if (TryQuery(text, properties, options, keys, out edit, out note))
            return edit.Key is not null || edit.Op == LiveWidgetChatOp.List;
        if (note.Length > 0)
            return false;
        if (TryRemove(text, properties, options, keys, out edit, out note))
            return edit.Key is not null;
        if (note.Length > 0)
            return false;
        if (TryFlag(text, properties, options, keys, out edit, out note))
            return edit.Key is not null;
        if (note.Length > 0)
            return false;
        if (TryDelta(text, properties, keys, options, out edit, out note))
            return edit.Key is not null && edit.Value is not null;
        if (note.Length > 0)
            return false;
        if (TrySet(text, properties, options, keys, out edit, out note))
            return edit.Key is not null && (edit.Op == LiveWidgetChatOp.Flag || edit.Value is not null);
        if (note.Length > 0)
            return false;

        note = $"I didn't catch that. {HelpHint(keys)}";
        return false;
    }

    private static bool TryQuery(
        string text,
        IReadOnlyList<LiveWidgetProperty> properties,
        IReadOnlyList<LiveWidgetOption> options,
        HashSet<string> keys,
        out LiveWidgetChatEdit edit,
        out string note)
    {
        edit = default!;
        note = "";
        var m = Regex.Match(text, @"^(what(?:'s| is)|show|get)\s+(?:the\s+)?(.+?)(?:\s+of this)?$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return false;
        if (!TryResolveKey(m.Groups[2].Value, keys, options, out var key, out var option, out note))
            return false;
        var current = properties.FirstOrDefault(p => p.Key.Equals(key, StringComparison.Ordinal));
        edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Query, key);
        note = current is null
            ? option is { IsFlag: true } ? $"{key} is off." : $"{key} is not set."
            : current.IsFlag ? $"{key} is on." : $"{key} is {current.Value}.";
        return true;
    }

    private static bool TryRemove(
        string text,
        IReadOnlyList<LiveWidgetProperty> properties,
        IReadOnlyList<LiveWidgetOption> options,
        HashSet<string> keys,
        out LiveWidgetChatEdit edit,
        out string note)
    {
        edit = default!;
        note = "";
        var m = Regex.Match(text, @"^(remove|clear|delete|unset|drop)\s+(?:the\s+)?(.+)$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return false;
        if (!TryResolveKey(m.Groups[2].Value, keys, options, out var key, out var option, out note))
            return false;
        if (option is { IsFlag: true } || properties.Any(p => p.Key == key && p.IsFlag))
        {
            edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Flag, key, FlagOn: false);
            note = $"Turned off {key}.";
            return true;
        }
        edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Remove, key, "");
        note = $"Removed {key}.";
        return true;
    }

    private static bool TryFlag(
        string text,
        IReadOnlyList<LiveWidgetProperty> properties,
        IReadOnlyList<LiveWidgetOption> options,
        HashSet<string> keys,
        out LiveWidgetChatEdit edit,
        out string note)
    {
        edit = default!;
        note = "";
        var on = Regex.Match(text, @"^(turn on|enable|add|set)\s+(?:the\s+)?(.+)$", RegexOptions.IgnoreCase);
        var off = Regex.Match(text, @"^(turn off|disable)\s+(?:the\s+)?(.+)$", RegexOptions.IgnoreCase);
        Match? m = on.Success ? on : off.Success ? off : null;
        var flagOn = on.Success;
        if (m is null)
        {
            if (TryResolveKey(text, keys, options, out var bare, out var bareOpt, out _)
                && (bareOpt is { IsFlag: true } || properties.Any(p => p.Key == bare && p.IsFlag)))
            {
                edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Flag, bare, FlagOn: true);
                note = $"Turned on {bare}.";
                return true;
            }
            return false;
        }

        if (!TryResolveKey(m.Groups[2].Value, keys, options, out var key, out var option, out note))
        {
            note = "";
            return false;
        }
        if (option is not { IsFlag: true } && !properties.Any(p => p.Key == key && p.IsFlag))
        {
            if (on.Success && m.Groups[1].Value is "set" or "add")
            {
                note = "";
                return false;
            }
            note = $"{key} is a value, not a flag. Try: set {key} to …";
            return false;
        }
        edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Flag, key, FlagOn: flagOn);
        note = flagOn ? $"Turned on {key}." : $"Turned off {key}.";
        return true;
    }

    private static bool TryDelta(
        string text,
        IReadOnlyList<LiveWidgetProperty> properties,
        HashSet<string> keys,
        IReadOnlyList<LiveWidgetOption> options,
        out LiveWidgetChatEdit edit,
        out string note)
    {
        edit = default!;
        note = "";
        var m = Regex.Match(text,
            @"^(increase|decrease|raise|lower|bump)\s+(?:the\s+)?(.+?)(?:\s+by\s+(-?\d+(?:\.\d+)?))?$",
            RegexOptions.IgnoreCase);
        if (!m.Success)
            return false;
        if (!TryResolveKey(m.Groups[2].Value, keys, options, out var key, out _, out note))
            return false;
        var current = properties.FirstOrDefault(p => p.Key.Equals(key, StringComparison.Ordinal));
        if (current is null || !Number.IsMatch(current.Value.Trim()))
        {
            note = current is null
                ? $"{key} is not set, so I can't change it by an amount. Set it to a number first."
                : $"{key} is {current.Value}, which isn't a number I can add to.";
            return false;
        }
        var step = m.Groups[3].Success ? m.Groups[3].Value : "1";
        if (!double.TryParse(current.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var now)
            || !double.TryParse(step, NumberStyles.Float, CultureInfo.InvariantCulture, out var delta))
        {
            note = $"I couldn't read {key} as a number.";
            return false;
        }
        var down = m.Groups[1].Value is "decrease" or "lower";
        var next = down ? now - delta : now + delta;
        var formatted = next == Math.Truncate(next)
            ? ((long)next).ToString(CultureInfo.InvariantCulture)
            : next.ToString(CultureInfo.InvariantCulture);
        edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Set, key, formatted);
        note = $"Set {key} to {formatted}.";
        return true;
    }

    private static bool TrySet(
        string text,
        IReadOnlyList<LiveWidgetProperty> properties,
        IReadOnlyList<LiveWidgetOption> options,
        HashSet<string> keys,
        out LiveWidgetChatEdit edit,
        out string note)
    {
        edit = default!;
        note = "";
        string? rawKey = null;
        string? rawValue = null;

        var cascade = Regex.Match(text, @"^([A-Za-z_][A-Za-z0-9_]*)\s*:\s*(.+)$");
        var assigned = Regex.Match(text, @"^([A-Za-z_][A-Za-z0-9_ ]*?)\s*=\s*(.+)$");
        var english = Regex.Match(text,
            @"^(?:please\s+)?(?:set|change|make|update|put)\s+(?:the\s+)?(.+?)\s+(?:to|=)\s+(.+)$",
            RegexOptions.IgnoreCase);
        var makeBare = Regex.Match(text,
            @"^(?:please\s+)?(?:set|change|make|update)\s+(?:the\s+)?(.+?)\s+(.+)$",
            RegexOptions.IgnoreCase);
        var pair = Regex.Match(text, @"^([A-Za-z_][A-Za-z0-9_]*)\s+(.+)$");

        if (cascade.Success) { rawKey = cascade.Groups[1].Value; rawValue = cascade.Groups[2].Value; }
        else if (assigned.Success) { rawKey = assigned.Groups[1].Value; rawValue = assigned.Groups[2].Value; }
        else if (english.Success) { rawKey = english.Groups[1].Value; rawValue = english.Groups[2].Value; }
        else if (makeBare.Success) { rawKey = makeBare.Groups[1].Value; rawValue = makeBare.Groups[2].Value; }
        else if (pair.Success) { rawKey = pair.Groups[1].Value; rawValue = pair.Groups[2].Value; }
        else
            return false;

        if (!TryResolveKey(rawKey!, keys, options, out var key, out var option, out note))
            return false;
        key = PreferBorderKey(key, rawValue!, keys);
        option = options.FirstOrDefault(o => o.Key.Equals(key, StringComparison.Ordinal));
        if (option is { IsFlag: true })
        {
            var on = rawValue!.Trim() is not ("false" or "off" or "no" or "0");
            edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Flag, key, FlagOn: on);
            note = on ? $"Turned on {key}." : $"Turned off {key}.";
            return true;
        }

        var value = NormalizeChatValue(key, rawValue!);
        if (value.Length == 0)
        {
            note = $"Type a value for {key}.";
            return false;
        }
        edit = new LiveWidgetChatEdit(LiveWidgetChatOp.Set, key, value);
        note = properties.Any(p => p.Key == key) ? $"Set {key} to {value}." : $"Added {key}: {value}.";
        return true;
    }

    private static bool TryResolveKey(
        string raw,
        HashSet<string> keys,
        IReadOnlyList<LiveWidgetOption> options,
        out string key,
        out LiveWidgetOption? option,
        out string note)
    {
        option = null;
        note = "";
        var token = raw.Trim().TrimEnd(':');
        token = Regex.Replace(token, @"^(the|its|this)\s+", "", RegexOptions.IgnoreCase).Trim();
        if (Aliases.TryGetValue(token.Replace(" ", ""), out var alias))
            token = alias;
        else if (Aliases.TryGetValue(token, out alias))
            token = alias;

        if (token.Equals("color", StringComparison.OrdinalIgnoreCase) && !keys.Contains("color") && keys.Contains("backgroundColor"))
            token = "backgroundColor";
        if ((token.Equals("border", StringComparison.OrdinalIgnoreCase) || token.Equals("borderColor", StringComparison.OrdinalIgnoreCase))
            && !keys.Contains("borderColor"))
        {
            if (keys.Contains("borderThickness")) token = "borderThickness";
            else if (keys.Contains("borderWidth")) token = "borderWidth";
        }

        var match = keys.FirstOrDefault(k => k.Equals(token, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            key = token;
            note = $"This widget has no property named '{raw.Trim()}'.";
            return false;
        }
        key = match;
        option = options.FirstOrDefault(o => o.Key.Equals(match, StringComparison.Ordinal));
        return true;
    }

    /// <summary>When the user says "border" with a number, prefer thickness over color.</summary>
    public static string PreferBorderKey(string key, string value, HashSet<string> keys)
    {
        if (!key.Equals("borderColor", StringComparison.Ordinal) && !key.Equals("border", StringComparison.OrdinalIgnoreCase))
            return key;
        if (!Number.IsMatch(value.Trim()))
            return keys.Contains("borderColor") ? "borderColor" : key;
        if (keys.Contains("borderThickness")) return "borderThickness";
        if (keys.Contains("borderWidth")) return "borderWidth";
        return key;
    }

    private static string NormalizeChatValue(string key, string raw)
    {
        var v = raw.Trim().TrimEnd('.');
        if (v.Length >= 2 && ((v[0] == '"' && v[^1] == '"') || (v[0] == '\'' && v[^1] == '\'')))
            v = v[1..^1];
        if (LiveWidgetSource.IsColorKey(key) || key is "color")
        {
            if (ColorNames.TryGetValue(v, out var hex))
                return hex;
            if (Hex.IsMatch(v))
                return v.StartsWith('#') ? v : "#" + v;
            if (v.StartsWith('#') && v.Length > 1 && !v.Contains(' '))
                return v;
        }
        return v;
    }

    private static HashSet<string> Keys(IReadOnlyList<LiveWidgetProperty> properties, IReadOnlyList<LiveWidgetOption> options)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in properties) keys.Add(p.Key);
        foreach (var o in options) keys.Add(o.Key);
        return keys;
    }

    private static List<string> SplitClauses(string text, HashSet<string> keys)
    {
        var parts = new List<string>();
        foreach (var line in text.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ands = Regex.Split(line, @"\s+and\s+", RegexOptions.IgnoreCase);
            if (ands.Length > 1 && ands.All(a => LooksLikeClause(a, keys)))
                parts.AddRange(ands.Select(a => a.Trim()));
            else
                parts.Add(line);
        }
        return parts;
    }

    private static bool LooksLikeClause(string text, HashSet<string> keys)
    {
        var t = text.Trim();
        if (t.Contains(':') || t.Contains('=')) return true;
        if (Regex.IsMatch(t, @"^(set|change|make|remove|clear|increase|decrease|turn|enable|disable|what|show|help)\b", RegexOptions.IgnoreCase))
            return true;
        var first = t.Split(' ', 2)[0].TrimEnd(':');
        return keys.Contains(first) || Aliases.ContainsKey(first);
    }

    private static bool IsHelp(string text)
        => text.Equals("help", StringComparison.OrdinalIgnoreCase)
           || text.Equals("?", StringComparison.Ordinal)
           || text.StartsWith("how do i", StringComparison.OrdinalIgnoreCase);

    private static bool IsList(string text)
        => Regex.IsMatch(text, @"^(list|show)(\s+(the\s+)?(properties|props|values))?$", RegexOptions.IgnoreCase)
           || text.Equals("properties", StringComparison.OrdinalIgnoreCase);

    private static string ListText(string kind, IReadOnlyList<LiveWidgetProperty> properties)
    {
        if (properties.Count == 0)
            return $"This {kind} has no properties set.";
        var sb = new StringBuilder();
        sb.Append("This ").Append(kind).Append(" has ");
        sb.Append(string.Join(", ", properties.Select(p => p.IsFlag ? p.Key : $"{p.Key} {p.Value}")));
        sb.Append('.');
        return sb.ToString();
    }

    private static string HelpText(string kind, HashSet<string> keys)
    {
        var sample = keys.Contains("padding") ? "padding" : keys.FirstOrDefault() ?? "padding";
        return $"Edit this {kind} in chat. Examples: set {sample} to 20 · {sample}: 20 · make background white · remove {sample} · increase {sample} by 4 · list · padding: 18; cornerRadius: 24.";
    }

    private static string HelpHint(HashSet<string> keys)
        => HelpText("widget", keys);
}
