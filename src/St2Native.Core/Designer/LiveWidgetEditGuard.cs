using System.Text.RegularExpressions;

namespace St2Native.Core.Designer;

/// <summary>Rejects values that cannot belong on a widget property, so chat/agent edits cannot write junk such as <c>thick 1</c> into a color.</summary>
public static class LiveWidgetEditGuard
{
    private static readonly Regex Hex = new(@"^#?[0-9A-Fa-f]{3,8}$", RegexOptions.Compiled);
    private static readonly Regex Number = new(@"^-?\d+(\.\d+)?$", RegexOptions.Compiled);
    private static readonly HashSet<string> ColorNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "white", "black", "red", "green", "blue", "yellow", "orange", "purple", "pink",
        "gray", "grey", "transparent", "cyan", "magenta", "brown"
    };
    private static readonly HashSet<string> NumberKeys = new(StringComparer.Ordinal)
    {
        "padding", "margin", "spacing", "cornerRadius", "borderThickness", "borderWidth",
        "width", "height", "opacity", "fontSize", "elevation", "rotation", "scale",
        "shadowOpacity", "shadowRadius", "characterSpacing", "maxWidth"
    };

    public static string? Check(string key, string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0)
            return null;
        if (LiveWidgetSource.IsColorKey(key))
            return CheckColor(key, v);
        if (NumberKeys.Contains(key) && !LooksLikeExpression(v) && !Number.IsMatch(v) && !LooksLikeThickness(v))
            return $"{key} needs a number or an expression, not '{v}'.";
        return null;
    }

    private static string? CheckColor(string key, string v)
    {
        var bare = Unwrap(v);
        if (Hex.IsMatch(bare) || ColorNames.Contains(bare.TrimStart('#')))
            return null;
        if (LooksLikeExpression(v) || v.Contains("AppThemeBinding", StringComparison.Ordinal))
            return null;
        return $"{key} needs a color such as #FFFFFF, white, or an AppThemeBinding, not '{v}'.";
    }

    private static bool LooksLikeExpression(string v)
        => v.StartsWith('\'') || v.StartsWith('(') || v.StartsWith('#') || v.StartsWith('[')
           || v.Contains(" ifTrue:", StringComparison.Ordinal) || v.Contains("AppThemeBinding", StringComparison.Ordinal);

    private static bool LooksLikeThickness(string v)
        => Regex.IsMatch(v.Trim('\''), @"^-?\d+(\.\d+)?(,-?\d+(\.\d+)?){1,3}$");

    private static string Unwrap(string v)
    {
        if (v.Length >= 2 && v[0] == '\'' && v[^1] == '\'')
            return v[1..^1].Replace("''", "'");
        return v;
    }
}
