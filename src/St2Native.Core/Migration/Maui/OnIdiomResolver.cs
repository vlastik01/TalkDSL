using System.Globalization;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Resolves MAUI <c>{OnIdiom Phone=…, Default=…}</c> to the value for the current idiom.
/// The markup string stays on the widget so Live, desktop, and Android share one tree.
/// Phone is MAUI's rule: smallest width under 600dp. Every other idiom uses Desktop, then Default.
/// </summary>
public static class OnIdiomResolver
{
    private static readonly Regex MarkupRegex = new(
        @"^\{\s*OnIdiom\s*(?<body>.*)\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex NamedArgRegex = new(
        @"(?<name>Phone|Tablet|Desktop|Default|TV|Watch)\s*=\s*(?<value>'[^']*'|""[^""]*""|\{[^{}]*\}|[^,\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsOnIdiom(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return MarkupRegex.IsMatch(raw.Trim().Trim('\'', '"'));
    }

    public static bool TryResolve(string? raw, bool isPhone, out string resolved)
    {
        resolved = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var match = MarkupRegex.Match(raw.Trim().Trim('\'', '"'));
        if (!match.Success) return false;

        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match arg in NamedArgRegex.Matches(match.Groups["body"].Value))
        {
            var value = arg.Groups["value"].Value.Trim();
            if (value.Length >= 2 &&
                ((value[0] == '\'' && value[^1] == '\'') || (value[0] == '"' && value[^1] == '"')))
                value = value[1..^1];
            args[arg.Groups["name"].Value] = value;
        }

        string? picked = isPhone
            ? First(args, "Phone", "Default", "Desktop")
            : First(args, "Desktop", "Default", "Tablet", "Phone");
        if (string.IsNullOrEmpty(picked)) return false;
        resolved = picked;
        return true;
    }

    /// <summary>
    /// Numeric OnIdiom as a TalkDSL expression on <c>'' currentIdiom</c>, so AOT targets pick the
    /// idiom at runtime. A side without a value takes the other side's value.
    /// </summary>
    public static bool TryNumericIntentExpression(string? raw, out string expr)
    {
        expr = string.Empty;
        if (!TryResolve(raw, isPhone: true, out var phone) || !TryResolve(raw, isPhone: false, out var desktop))
            return false;
        if (!double.TryParse(phone, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ||
            !double.TryParse(desktop, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            return false;
        var phoneText = p.ToString(CultureInfo.InvariantCulture);
        var desktopText = d.ToString(CultureInfo.InvariantCulture);
        expr = phoneText == desktopText
            ? desktopText
            : $"((('' currentIdiom) = 'phone') ifTrue: [ {phoneText} ] ifFalse: [ {desktopText} ])";
        return true;
    }

    /// <summary>String-valued OnIdiom (Thickness, etc.) as a <c>'' currentIdiom</c> expression.</summary>
    public static bool TryStringIntentExpression(string? raw, out string expr)
    {
        expr = string.Empty;
        if (!TryResolve(raw, isPhone: true, out var phone) || !TryResolve(raw, isPhone: false, out var desktop))
            return false;
        expr = phone == desktop
            ? MauiNaming.EscapeSmalltalkString(desktop)
            : $"((('' currentIdiom) = 'phone') ifTrue: [ {MauiNaming.EscapeSmalltalkString(phone)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(desktop)} ])";
        return true;
    }

    /// <summary>Booleans and bare numbers become bool/double. Tracks like <c>*,500</c> stay strings.</summary>
    public static object? ResolveValue(object? raw, bool isPhone)
    {
        if (raw is not string text || !IsOnIdiom(text)) return raw;
        if (!TryResolve(text, isPhone, out var picked)) return raw;
        if (picked.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (picked.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        if (picked.IndexOfAny([',', '*', ' ']) < 0 &&
            double.TryParse(picked, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return number;
        return picked;
    }

    private static string? First(Dictionary<string, string> args, params string[] names)
    {
        foreach (var name in names)
        {
            if (args.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value))
                return value;
        }
        return null;
    }
}
