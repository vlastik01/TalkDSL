using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Resolves MAUI / CommunityToolkit theme markup to a single Light or Dark value.
/// Supports <c>{AppThemeBinding Light=…, Dark=…}</c> and values already expanded from
/// <c>AppThemeColor</c> / <c>AppThemeObject</c> / <c>AppThemeResource</c>.
/// </summary>
public static class AppThemeBindingResolver
{
    private static readonly Regex AppThemeBindingRegex = new(
        @"^\{\s*(?:mct:)?AppThemeBinding\s*(?<body>.*)\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex AppThemeResourceRegex = new(
        @"^\{\s*(?:mct:)?AppThemeResource\s+(?:Key\s*=\s*)?(?<key>[^}\s]+)\s*\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NamedArgRegex = new(
        @"(?<name>Light|Dark|Default)\s*=\s*(?<value>\{[^{}]*\}|[^\{\},]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsAppThemeBinding(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return AppThemeBindingRegex.IsMatch(raw.Trim().Trim('\'', '"'));
    }

    public static bool IsAppThemeResource(string? raw, out string key)
    {
        key = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var m = AppThemeResourceRegex.Match(raw.Trim().Trim('\'', '"'));
        if (!m.Success) return false;
        key = m.Groups["key"].Value.Trim().Trim('\'', '"');
        return key.Length > 0;
    }

    public static string BuildBindingMarkup(string? light, string? dark, string? defaultValue = null)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(light))
            parts.Add($"Light={light.Trim()}");
        if (!string.IsNullOrWhiteSpace(dark))
            parts.Add($"Dark={dark.Trim()}");
        if (!string.IsNullOrWhiteSpace(defaultValue))
            parts.Add($"Default={defaultValue.Trim()}");
        return "{AppThemeBinding " + string.Join(", ", parts) + "}";
    }

    /// <summary>
    /// When <paramref name="raw"/> is AppThemeBinding markup, returns the Light/Dark/Default side.
    /// Nested <c>{StaticResource Key}</c> is unwrapped to <c>Key</c> for further named-color parsing.
    /// </summary>
    public static bool TryResolve(string? raw, bool isDark, out string resolved)
    {
        resolved = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var trimmed = raw.Trim().Trim('\'', '"');
        var m = AppThemeBindingRegex.Match(trimmed);
        if (!m.Success)
            return false;

        string? light = null, dark = null, def = null;
        foreach (Match arg in NamedArgRegex.Matches(m.Groups["body"].Value))
        {
            var name = arg.Groups["name"].Value;
            var value = arg.Groups["value"].Value.Trim();
            if (name.Equals("Light", StringComparison.OrdinalIgnoreCase))
                light = value;
            else if (name.Equals("Dark", StringComparison.OrdinalIgnoreCase))
                dark = value;
            else if (name.Equals("Default", StringComparison.OrdinalIgnoreCase))
                def = value;
        }

        var picked = isDark
            ? (dark ?? def ?? light)
            : (light ?? def ?? dark);

        if (string.IsNullOrWhiteSpace(picked))
            return false;

        resolved = UnwrapStaticResource(picked.Trim());
        return resolved.Length > 0;
    }

    public static string ResolveOrSelf(string? raw, bool isDark)
    {
        if (TryResolve(raw, isDark, out var resolved))
            return resolved;
        return raw?.Trim().Trim('\'', '"') ?? string.Empty;
    }

    private static string UnwrapStaticResource(string value)
    {
        var trimmed = value.Trim();
        if (!trimmed.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("{DynamicResource", StringComparison.OrdinalIgnoreCase))
            return trimmed;

        var inner = trimmed.Trim('{', '}').Trim();
        var space = inner.IndexOfAny([' ', '\t']);
        if (space < 0)
            return trimmed;
        return inner[(space + 1)..].Trim().Trim('\'', '"');
    }
}
