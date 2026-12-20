namespace St2Native.Core.Interpreter;

/// <summary>
/// ControlGallery <c>NamedColor</c> seed for FlyoutPageDemo (and similar color pickers).
/// Dict keys match MAUI bindings: Name/Color/Red/Green/Blue/Hue/Saturation/Luminosity.
/// </summary>
internal static class MauiNamedColorSupport
{
    public static List<object?> ColorsAsList()
    {
        return
        [
            Color("Aqua", "#00FFFF", 0, 1, 1, 0.5, 1, 0.5),
            Color("Black", "#000000", 0, 0, 0, 0, 0, 0),
            Color("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
            Color("Fuchsia", "#FF00FF", 1, 0, 1, 5.0 / 6.0, 1, 0.5),
            Color("Gray", "#808080", 0.5, 0.5, 0.5, 0, 0, 0.5),
            Color("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
            Color("Lime", "#00FF00", 0, 1, 0, 1.0 / 3.0, 1, 0.5),
            Color("Maroon", "#800000", 0.5, 0, 0, 0, 1, 0.25),
            Color("Navy", "#000080", 0, 0, 0.5, 2.0 / 3.0, 1, 0.25),
            Color("Olive", "#808000", 0.5, 0.5, 0, 1.0 / 6.0, 1, 0.25),
            Color("Purple", "#800080", 0.5, 0, 0.5, 5.0 / 6.0, 1, 0.25),
            Color("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
            Color("Silver", "#C0C0C0", 0.75, 0.75, 0.75, 0, 0, 0.75),
            Color("Teal", "#008080", 0, 0.5, 0.5, 0.5, 1, 0.25),
            Color("White", "#FFFFFF", 1, 1, 1, 0, 0, 1),
            Color("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
        ];
    }

    /// <summary>
    /// DataBindingDemos <c>NamedColor.All</c>: MAUI <c>Colors</c> fields, friendly names, sorted by name.
    /// </summary>
    public static List<object?> CatalogAsList()
    {
        var list = new List<object?>();
        foreach (var entry in MauiNamedColorPalette.All)
        {
            if (!MauiColorSelectorSupport.TrySeed(entry.Name, out var seed))
                continue;
            var row = Color(
                entry.Name,
                seed.Hex,
                seed.Red,
                seed.Green,
                seed.Blue,
                seed.Hue,
                seed.Saturation,
                seed.Luminosity);
            row[new StSymbol("friendlyName")] = FriendlyName(entry.Name);
            list.Add(row);
        }
        return list;
    }

    private static string FriendlyName(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (i != 0 && char.IsUpper(name[i]))
                sb.Append(' ');
            sb.Append(name[i]);
        }
        return sb.ToString();
    }

    /// <summary>
    /// ControlGallery TabbedPageDemo ItemsSource order: Red, Green, Blue, Yellow.
    /// </summary>
    public static List<object?> TabbedColorsAsList()
    {
        return
        [
            Color("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
            Color("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
            Color("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
            Color("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
        ];
    }

    private static Dictionary<object, object?> Color(
        string name, string hex,
        double red, double green, double blue,
        double hue, double saturation, double luminosity)
        => new()
        {
            [new StSymbol("name")] = name,
            [new StSymbol("hex")] = hex,
            [new StSymbol("color")] = hex,
            [new StSymbol("red")] = red,
            [new StSymbol("green")] = green,
            [new StSymbol("blue")] = blue,
            [new StSymbol("hue")] = hue,
            [new StSymbol("saturation")] = saturation,
            [new StSymbol("luminosity")] = luminosity,
        };
}
