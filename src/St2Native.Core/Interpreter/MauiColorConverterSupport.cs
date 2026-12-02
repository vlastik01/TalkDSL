using System.Globalization;
using System.Reflection;
using Microsoft.Maui.Graphics;

namespace St2Native.Core.Interpreter;

/// <summary>
/// MAUI CommunityToolkit ColorsConverter sample helpers:
/// named <see cref="Colors"/> list + converter metrics (RGB/CMYK/HSL/…).
/// </summary>
internal static class MauiColorConverterSupport
{
    private static readonly Lazy<IReadOnlyList<string>> ColorNamesLazy = new(LoadColorNames);
    private static readonly Lazy<Dictionary<string, Color>> ColorsByNameLazy = new(LoadColorsByName);

    public static IReadOnlyList<string> ColorNames => ColorNamesLazy.Value;

    public static Dictionary<object, object?> MetricsFor(string colorNameOrHex)
    {
        var color = ResolveColor(colorNameOrHex) ?? Colors.White;
        var inv = CultureInfo.InvariantCulture;
        var r = ToByte(color.Red * 255);
        var g = ToByte(color.Green * 255);
        var b = ToByte(color.Blue * 255);
        var aByte = ToByte(color.Alpha * 255);
        var k = PercentBlackKey(color);
        var cyan = PercentCyan(color, k);
        var magenta = PercentMagenta(color, k);
        var yellow = PercentYellow(color, k);
        var hue = color.GetHue() * 360.0;
        var sat = color.GetSaturation();
        var lum = color.GetLuminosity();
        var blackOrWhite = IsDark(color) ? Colors.Black : Colors.White;
        var forText = IsDarkForTheEye(color) ? Colors.White : Colors.Black;
        var gray = GrayScale(color);
        var inverse = Color.FromRgb(1 - color.Red, 1 - color.Green, 1 - color.Blue);

        return new Dictionary<object, object?>
        {
            [Sym("hex")] = ToRgbHex(color),
            [Sym("hexRgba")] = ToRgbaHex(color),
            [Sym("rgb")] = $"RGB({r},{g},{b})",
            [Sym("rgba")] = $"RGBA({r},{g},{b},{color.Alpha.ToString(inv)})",
            [Sym("cmyk")] = $"CMYK({cyan.ToString("P0", inv)},{magenta.ToString("P0", inv)},{yellow.ToString("P0", inv)},{k.ToString("P0", inv)})",
            [Sym("cmyka")] = $"CMYKA({cyan.ToString("P0", inv)},{magenta.ToString("P0", inv)},{yellow.ToString("P0", inv)},{k.ToString("P0", inv)},{color.Alpha.ToString(inv)})",
            [Sym("hsl")] = $"HSL({hue.ToString("0", inv)},{sat.ToString("P0", inv)},{lum.ToString("P0", inv)})",
            [Sym("hsla")] = $"HSLA({hue.ToString("0", inv)},{sat.ToString("P0", inv)},{lum.ToString("P0", inv)},{color.Alpha.ToString(inv)})",
            [Sym("blackKey")] = k.ToString(inv),
            [Sym("byteAlpha")] = aByte.ToString(inv),
            [Sym("byteRed")] = r.ToString(inv),
            [Sym("byteGreen")] = g.ToString(inv),
            [Sym("byteBlue")] = b.ToString(inv),
            [Sym("percentCyan")] = cyan.ToString(inv),
            [Sym("percentMagenta")] = magenta.ToString(inv),
            [Sym("percentYellow")] = yellow.ToString(inv),
            [Sym("degreeHue")] = hue.ToString(inv),
            [Sym("blackOrWhite")] = ColorDisplay(blackOrWhite),
            [Sym("blackOrWhiteHex")] = ToRgbHex(blackOrWhite),
            [Sym("colorForText")] = ColorDisplay(forText),
            [Sym("colorForTextHex")] = ToRgbHex(forText),
            [Sym("grayscale")] = ColorDisplay(gray),
            [Sym("grayscaleHex")] = ToRgbHex(gray),
            [Sym("inverse")] = ColorDisplay(inverse),
            [Sym("inverseHex")] = ToRgbHex(inverse),
        };
    }

    public static List<object?> ColorNamesAsList()
        => ColorNames.Cast<object?>().ToList();

    private static Color? ResolveColor(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var key = raw.Trim().Trim('#');
        if (ColorsByNameLazy.Value.TryGetValue(raw.Trim(), out var named))
            return named;
        if (ColorsByNameLazy.Value.TryGetValue(key, out named))
            return named;
        try
        {
            return Color.Parse(raw.StartsWith('#') ? raw : "#" + raw);
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<string> LoadColorNames()
        => typeof(Colors)
            .GetFields(BindingFlags.Static | BindingFlags.Public)
            .Where(f => f.FieldType == typeof(Color))
            .Select(f => f.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    private static Dictionary<string, Color> LoadColorsByName()
    {
        var map = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in typeof(Colors).GetFields(BindingFlags.Static | BindingFlags.Public))
        {
            if (f.FieldType != typeof(Color)) continue;
            if (f.GetValue(null) is Color c)
                map[f.Name] = c;
        }
        return map;
    }

    private static StSymbol Sym(string name) => new(name);

    private static string ColorDisplay(Color c)
        => $"Color [R={c.Red}, G={c.Green}, B={c.Blue}, A={c.Alpha}]";

    private static string ToRgbHex(Color c)
        => $"#{ToByte(c.Red * 255):X2}{ToByte(c.Green * 255):X2}{ToByte(c.Blue * 255):X2}";

    private static string ToRgbaHex(Color c)
        => $"#{ToByte(c.Red * 255):X2}{ToByte(c.Green * 255):X2}{ToByte(c.Blue * 255):X2}{ToByte(c.Alpha * 255):X2}";

    private static float PercentBlackKey(Color color)
        => 1 - Math.Max(Math.Max(color.Red, color.Green), color.Blue);

    private static float PercentCyan(Color color, float k)
        => (1 - k) is 0 ? 0 : (1 - color.Red - k) / (1 - k);

    private static float PercentMagenta(Color color, float k)
        => (1 - k) is 0 ? 0 : (1 - color.Green - k) / (1 - k);

    private static float PercentYellow(Color color, float k)
        => (1 - k) is 0 ? 0 : (1 - color.Blue - k) / (1 - k);

    private static bool IsDark(Color color)
        => ToByte(color.Red * 255) + ToByte(color.Green * 255) + ToByte(color.Blue * 255) <= 127 * 3;

    private static bool IsDarkForTheEye(Color color)
        => (ToByte(color.Red * 255) * 0.299)
           + (ToByte(color.Green * 255) * 0.587)
           + (ToByte(color.Blue * 255) * 0.114) <= 186;

    private static Color GrayScale(Color color)
    {
        var avg = (color.Red + color.Blue + color.Green) / 3;
        return Color.FromRgb(avg, avg, avg);
    }

    private static byte ToByte(float input)
        => (byte)Math.Round(Math.Clamp(input, 0, 255));
}
