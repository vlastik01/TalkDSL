using System.Globalization;
using Microsoft.Maui.Graphics;

namespace St2Native.Core.Interpreter;

/// <summary>
/// HslColorViewModel / RgbColorViewModel helpers.
/// MAUI <see cref="Color.GetHue"/> / <see cref="Color.FromHsla"/> use hue in 0..1.
/// </summary>
internal static class MauiColorSelectorSupport
{
    public static bool TrySeed(string? colorNameOrHex, out ColorSeed seed)
    {
        seed = default;
        if (!TryResolve(colorNameOrHex, out var color, out var name))
            return false;
        seed = FromColor(color, name);
        return true;
    }

    public static ColorSeed FromHsl(object? hue, object? saturation, object? luminosity)
    {
        var color = Color.FromHsla((float)ToDouble(hue), (float)ToDouble(saturation), (float)ToDouble(luminosity));
        return FromColor(color, NearestName(color));
    }

    public static ColorSeed FromRgb(object? red, object? green, object? blue)
    {
        var color = Color.FromRgb((float)ToDouble(red), (float)ToDouble(green), (float)ToDouble(blue));
        return FromColor(color, NearestName(color));
    }

    public static ColorSeed FromHex(object? hex)
        => TryResolve(hex?.ToString(), out var color, out var name)
            ? FromColor(color, NearestName(color))
            : FromColor(Colors.Black, "Black");

    public static string HexFromHsl(object? hue, object? saturation, object? luminosity)
        => FromHsl(hue, saturation, luminosity).Hex;

    public static string HexFromRgb(object? red, object? green, object? blue)
        => FromRgb(red, green, blue).Hex;

    public static double HslHue(object? hex) => FromHex(hex).Hue;
    public static double HslSaturation(object? hex) => FromHex(hex).Saturation;
    public static double HslLuminosity(object? hex) => FromHex(hex).Luminosity;
    public static double RgbRed(object? hex) => FromHex(hex).Red;
    public static double RgbGreen(object? hex) => FromHex(hex).Green;
    public static double RgbBlue(object? hex) => FromHex(hex).Blue;
    public static string NearestColorName(object? hex) => FromHex(hex).Name;

    public static string AsHex2(object? value)
    {
        var n = (int)Math.Round(ToDouble(value), MidpointRounding.AwayFromZero);
        n = Math.Clamp(n, 0, 255);
        return n.ToString("X2", CultureInfo.InvariantCulture);
    }

    public readonly record struct ColorSeed(
        string Hex,
        string Name,
        double Hue,
        double Saturation,
        double Luminosity,
        double Red,
        double Green,
        double Blue);

    private static ColorSeed FromColor(Color color, string name)
    {
        var inv = CultureInfo.InvariantCulture;
        _ = inv;
        return new ColorSeed(
            ToRgbHex(color),
            name,
            color.GetHue(),
            color.GetSaturation(),
            color.GetLuminosity(),
            color.Red,
            color.Green,
            color.Blue);
    }

    private static bool TryResolve(string? raw, out Color color, out string name)
    {
        color = Colors.Black;
        name = "Black";
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        var key = raw.Trim().Trim('\'', '"');
        foreach (var entry in MauiNamedColorPalette.All)
        {
            if (entry.Name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                color = Color.FromRgb(entry.R, entry.G, entry.B);
                name = entry.Name;
                return true;
            }
        }

        try
        {
            color = Color.Parse(key.StartsWith('#') ? key : "#" + key.TrimStart('#'));
            name = NearestName(color);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string NearestName(Color color)
    {
        var shortest = double.MaxValue;
        var closest = "Black";
        foreach (var entry in MauiNamedColorPalette.All)
        {
            var dr = color.Red - entry.R / 255.0;
            var dg = color.Green - entry.G / 255.0;
            var db = color.Blue - entry.B / 255.0;
            var distance = Math.Sqrt(dr * dr + dg * dg + db * db);
            if (distance < shortest)
            {
                shortest = distance;
                closest = entry.Name;
            }
        }
        return closest;
    }

    private static string ToRgbHex(Color c)
    {
        var r = (int)Math.Round(c.Red * 255);
        var g = (int)Math.Round(c.Green * 255);
        var b = (int)Math.Round(c.Blue * 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    internal static double ToDouble(object? value)
    {
        if (value is null) return 0;
        if (value is double d) return d;
        if (value is float f) return f;
        if (value is int i) return i;
        if (value is long l) return l;
        if (value is decimal m) return (double)m;
        var text = value.ToString() ?? "";
        return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0;
    }
}
