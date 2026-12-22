using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using St2Native.Core.Workspace;

namespace St2Native.Core.Emitters;

internal static class CSharpCodegenHelpers
{
    internal static readonly HashSet<string> WidgetPropSelectors = new(StringComparer.Ordinal)
    {
        "spacing:", "padding:", "margin:", "backgroundColor:", "foregroundColor:", "color:",
        "cornerRadius:", "width:", "height:", "opacity:", "alignment:", "visible:",
        "text:", "fontSize:", "onTap:", "onSelect:", "items:", "selectedItem:", "placeholder:", "isOn:", "onChange:",
        "onSubmit:", "selectAllOnFocus:", "borderColor:", "borderThickness:", "focusBorderColor:", "focusBackgroundColor:", "focusForegroundColor:", "focusPlaceholderColor:",
        "stroke:", "strokeThickness:",
        "source:", "minLength:", "elevation:", "orientation:", "breakpoint:",
        "isOpen:", "paneWidth:", "onDismiss:",
        "dock:", "lastChildFill:", "horizontalSpacing:", "verticalSpacing:",
        "equalChildren:", "userAppTheme:",
        "animateOnTap:", "animateOnFocus:", "animateOnBlur:", "animate:", "animationKey:",
        "wrap:", "maxWidth:", "shadowColor:", "shadowOpacity:", "shadowRadius:", "shadowOffset:",
        "onFocus:", "onBlur:",
        // BugBoard (BugSweeper) — remigrate: BuiltInClassCatalog + BundledResolvedGaps/BugBoard.md
        "rows:", "cols:", "bugs:", "boardKey:", "boardGeneration:",
        "onFlagged:", "onStarted:", "onEnded:"
    };

    internal static readonly HashSet<string> WidgetFlagSelectors = new(StringComparer.Ordinal)
    {
        "bold", "italic", "aspectFit"
    };

    internal static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
        "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
        "void", "volatile", "while"
    };

    internal static string EscapeIdent(string name)
        => CSharpKeywords.Contains(name) ? $"@{name}" : name;

    internal static string ToPascalCase(string selector)
    {
        var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return selector;
        return string.Concat(parts.Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    }

    internal static string EscapeString(string s)
        => "\"" + s
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t")
         + "\"";

    internal static HashSet<string> CollectAllInstanceVariables(IReadOnlyList<ClassNode> classes, ClassNode cls)
    {
        var ivars = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = cls;
        while (current is not null && visited.Add(current.Name))
        {
            foreach (var v in current.InstanceVariables)
                ivars.Add(v);
            current = classes.FirstOrDefault(c => c.Name == current.SuperclassName);
        }
        return ivars;
    }

    internal static bool IsMvuSubclass(IReadOnlyList<ClassNode> classes, ClassNode cls)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { cls.Name };
        var current = cls.SuperclassName;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (current == "SmalltalkMVUApp") return true;
            if (!visited.Add(current)) return false;
            current = classes.FirstOrDefault(c => c.Name == current)?.SuperclassName ?? "";
        }
        return false;
    }

    internal static void EmitSharedRuntimeClasses(StringBuilder sb)
    {
        sb.AppendLine("""
public interface ITalkDSLSymbolName
{
    string Name { get; }
}

public readonly record struct TalkDSLSymbol(string Name) : ITalkDSLSymbolName
{
    public override string ToString() => $"#{Name}";
}

public sealed class TalkDSLWidget
{
    public string Kind { get; }
    public Dictionary<string, object?> Props { get; } = new(StringComparer.Ordinal);
    public List<TalkDSLWidget> Children { get; } = new();

    public TalkDSLWidget(string kind) => Kind = kind;

    public object? GetProp(string key)
    {
        if (Props.TryGetValue(key, out var exact)) return exact;
        foreach (var kv in Props)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }
        return null;
    }

    public string StringProp(string key, string fallback = "")
        => GetProp(key) is { } v ? TalkDSLRuntime.AsString(v) : fallback;

    public double DoubleProp(string key, double fallback = 0.0)
        => GetProp(key) is { } v ? TalkDSLRuntime.Double(v) : fallback;

    public bool TryGetDoubleProp(string key, out double value)
    {
        var raw = GetProp(key);
        if (raw is null)
        {
            value = 0.0;
            return false;
        }

        // Multi-value strings ("40,0,0,40") are not scalars — callers use ParseDesktopCornerRadius.
        if (raw is string s)
        {
            var t = s.Trim().Trim('\'', '"');
            if (t.IndexOfAny([',', ' ']) >= 0)
            {
                value = 0.0;
                return false;
            }
        }

        value = TalkDSLRuntime.Double(raw);
        return true;
    }

    public bool BoolProp(string key) => TalkDSLRuntime.Bool(GetProp(key));

    public override string ToString() => $"a {Kind}(children: {Children.Count})";
}

public static class TalkDSLRuntime
{
    public static object? WidgetProp(object? target, string key, object? value)
    {
        if (target is TalkDSLWidget w)
        {
            w.Props[key] = value;
            return w;
        }
        return target;
    }

    public static object? WidgetFlag(object? target, string flag)
    {
        if (target is TalkDSLWidget w)
        {
            w.Props[flag] = true;
            return w;
        }
        return target;
    }

    public static object? WidgetAdd(object? target, object? child)
    {
        if (target is TalkDSLWidget w && child is TalkDSLWidget c)
        {
            w.Children.Add(c);
            return w;
        }
        return target;
    }

    public static object? WidgetSetChild(object? target, int index, object? child)
    {
        if (target is TalkDSLWidget w && child is TalkDSLWidget c)
        {
            while (w.Children.Count <= index)
                w.Children.Add(new TalkDSLWidget(""));
            w.Children[index] = c;
            return w;
        }
        return target;
    }

    public static Dictionary<string, object?> Dict(params (object? Key, object? Value)[] pairs)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (k, v) in pairs)
            result[KeyString(k)] = v;
        return result;
    }

    public static string KeyString(object? key) => key switch
    {
        TalkDSLSymbol sym => sym.Name,
        string s => s,
        _ => AsString(key)
    };

    public static object? At(object? collection, object? key)
    {
        if (collection is IDictionary<string, object?> sdict)
            return sdict.TryGetValue(KeyString(key), out var val) ? val : null;
        if (collection is System.Collections.IDictionary dict)
        {
            var k = KeyString(key);
            return dict.Contains(k) ? dict[k] : null;
        }
        if (collection is IList<object?> list)
        {
            var idx = Int(key) - 1;
            if (idx >= 0 && idx < list.Count) return list[idx];
        }
        return null;
    }

    public static Dictionary<string, object?> AtPutImmutable(object? collection, object? key, object? value)
    {
        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (collection is IDictionary<string, object?> sdict)
        {
            foreach (var kv in sdict)
                copy[kv.Key] = kv.Value;
        }
        else if (collection is System.Collections.IDictionary dict)
        {
            foreach (System.Collections.DictionaryEntry entry in dict)
                copy[KeyString(entry.Key)] = entry.Value;
        }
        copy[KeyString(key)] = value;
        return copy;
    }

    public static List<object?> AddImmutable(object? collection, object? item)
    {
        var copy = collection is IEnumerable<object?> seq ? new List<object?>(seq) : new List<object?>();
        copy.Add(item);
        return copy;
    }

    public static List<object?> RemoveAtImmutable(object? collection, object? index)
    {
        var copy = collection is IEnumerable<object?> seq ? new List<object?>(seq) : new List<object?>();
        var idx = Int(index) - 1;
        if (idx >= 0 && idx < copy.Count) copy.RemoveAt(idx);
        return copy;
    }

    public static int Size(object? collection) => collection switch
    {
        ICollection<object?> list => list.Count,
        IDictionary<string, object?> dict => dict.Count,
        System.Collections.ICollection col => col.Count,
        string s => s.Length,
        _ => 0
    };

    public static int Int(object? value) => value switch
    {
        int i => i,
        long l => (int)l,
        double d => (int)d,
        float f => (int)f,
        decimal m => (int)m,
        string s when int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0
    };

    public static double Double(object? value) => value switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        decimal m => (double)m,
        string s when double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0.0
    };

    public static bool Bool(object? value) => value is true;

    public static bool Not(object? value) => !Bool(value);

    public static string AsString(object? value) => value switch
    {
        null => "nil",
        string s => s,
        ITalkDSLSymbolName sym => sym.Name,
        int i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
        long l => l.ToString(System.Globalization.CultureInfo.InvariantCulture),
        double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        _ => value.ToString() ?? ""
    };

    /// <summary>BugSweeper timer label "m:ss" → next second (capped at 99:59).</summary>
    public static string BugTimerNextSecond(object? value)
    {
        var raw = AsString(value);
        var parts = raw.Split(':');
        var total = 0;
        if (parts.Length == 2 &&
            int.TryParse(parts[0], out var m) &&
            int.TryParse(parts[1], out var s))
            total = m * 60 + s;
        total = Math.Min(total + 1, 99 * 60 + 59);
        return $"{total / 60}:{total % 60:D2}";
    }

    public static string FormatValue(object? value) => value switch
    {
        null => "nil",
        string s => $"'{s}'",
        ITalkDSLSymbolName sym => "#" + sym.Name,
        bool b => b ? "true" : "false",
        IDictionary<string, object?> dict => "#{ " + string.Join(". ", dict.Select(kv => $"#{kv.Key} -> {FormatValue(kv.Value)}")) + " }",
        IList<object?> list => "#( " + string.Join(" ", list.Select(FormatValue)) + " )",
        _ => AsString(value)
    };

    public static string Concat(object? lhs, object? rhs) => AsString(lhs) + AsString(rhs);

    public static double? TryParseFloat(object? value)
    {
        var text = AsString(value).Trim();
        return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? n
            : null;
    }

    /// <summary>ControlGallery SearchBarDemoPage — curated MAUI property name lookup.</summary>
    public static string SearchMauiProperties(object? value)
    {
        var q = AsString(value).Trim();
        if (q.Length == 0) return "No .NET MAUI properties with the name of  were found";
        var catalog = new (string Type, string Prop, string PropType)[]
        {
            ("VisualElement", "Margin", "Thickness"),
            ("View", "Margin", "Thickness"),
            ("BoxView", "Color", "Color"),
            ("CheckBox", "Color", "Color"),
            ("Spinner", "Color", "Color"),
            ("ActivityIndicator", "Color", "Color"),
            ("Label", "TextColor", "Color"),
            ("Button", "TextColor", "Color"),
            ("Entry", "TextColor", "Color"),
            ("Frame", "BorderColor", "Color"),
            ("ProgressBar", "ProgressColor", "Color")
        };
        var hits = catalog.Where(c => c.Prop == q).ToArray();
        if (hits.Length == 0) return $"No .NET MAUI properties with the name of {q} were found";
        var sb = new StringBuilder("The ");
        for (int i = 0; i < hits.Length; i++)
        {
            sb.Append($"{hits[i].Type} type defines a property named {q} of type {hits[i].PropType}");
            if (i + 1 < hits.Length) sb.Append("; and the ");
        }
        sb.Append('.');
        return sb.ToString();
    }

    /// <summary>MAUI StringFormat '{0:F1}'.</summary>
    public static string AsFixed1(object? value)
        => Double(value).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>MAUI StringFormat '{0:F2}'.</summary>
    public static string AsFixed2(object? value)
        => Double(value).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    public static string AsFixed4(object? value)
        => Double(value).ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    public static string AsScientific7(object? value)
        => Double(value).ToString("E7", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    public static string AsGrouped0(object? value)
        => Double(value).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    public static string AsTimeSpanC(object? value)
    {
        var raw = AsString(value);
        if (TimeSpan.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out var span) ||
            TimeSpan.TryParse(raw, System.Globalization.CultureInfo.GetCultureInfo("en-US"), out span))
            return span.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        if (DateTime.TryParse(raw, System.Globalization.CultureInfo.GetCultureInfo("en-US"),
                System.Globalization.DateTimeStyles.None, out var clock))
            return clock.TimeOfDay.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        return TimeSpan.Zero.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string AsCheckInTime(object? value)
    {
        var raw = AsString(value);
        if (string.IsNullOrWhiteSpace(raw))
            return raw;
        try
        {
            var date = DateTime.Parse(raw, System.Globalization.CultureInfo.CurrentCulture);
            return date.ToString("HH:mm tt", System.Globalization.CultureInfo.CurrentCulture);
        }
        catch
        {
            return raw;
        }
    }

    public static string AsServiceIcon(object? value)
    {
        var name = AsString(value).Trim();
        var icon = name switch
        {
            "Airport shuttle" => "ic_airport_shutle",
            "Bath" or "Shared bath" => "ic_bath",
            "Breakfast" => "ic_breakfast",
            "Elevator" => "ic_elevator",
            "Free Wi-fi" or "Free Wi-Fi" => "ic_wifi",
            "Green" => "ic_green",
            "Air conditioning" => "ic_air_conditioning",
            "Fitness centre" => "ic_fitness_centre",
            "Dryer" => "ic_dryer",
            "Indoor fireplace" => "ic_indoor_fireplace",
            "Gym" => "ic_gym",
            "Hot tub" or "Jacuzzi" => "ic_hot_tub",
            "Laptop workspace" or "Work Table" => "ic_table",
            "Parking" => "ic_parking",
            "Swimming pool" or "Pool" => "ic_pool",
            "TV" => "ic_tv",
            "Wheelchair accessible" => "ic_wheelchair_accessible",
            _ => "ic_green"
        };
        return icon + ".png";
    }

    public static bool AsIntToBool(object? value) => Int(value) != 0;

    public static string CurrentUiCultureNativeName(object? value)
        => System.Globalization.CultureInfo.CurrentUICulture.NativeName;

    public static string CurrentUiLanguage(object? value)
        => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    public static string CurrentPlatform(object? value)
        => OperatingSystem.IsAndroid() ? "android"
            : OperatingSystem.IsIOS() ? "ios"
            : OperatingSystem.IsMacOS() ? "macos"
            : OperatingSystem.IsWindows() ? "windows"
            : "linux";

    public static string CurrentIdiom(object? value)
        => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() ? "phone" : "desktop";

    public static string NowDateTimeDisplay(object? value)
        => DateTime.Now.ToString(System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    public static long NowDateTimeTicks(object? value) => DateTime.Now.Ticks;

    public static long NowUnixSeconds(object? value) => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public static object? ParseJson(object? value)
    {
        var text = AsString(value);
        var i = 0;
        try { return ParseJsonValue(text, ref i); }
        catch (Exception) { return null; }
    }

    static void SkipJsonWhitespace(string t, ref int i)
    {
        while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
    }

    static object? ParseJsonValue(string t, ref int i)
    {
        SkipJsonWhitespace(t, ref i);
        if (i >= t.Length) return null;
        var c = t[i];
        if (c == '{')
        {
            var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
            i++;
            SkipJsonWhitespace(t, ref i);
            if (i < t.Length && t[i] == '}') { i++; return dict; }
            while (i < t.Length)
            {
                SkipJsonWhitespace(t, ref i);
                var key = ParseJsonString(t, ref i);
                SkipJsonWhitespace(t, ref i);
                i++;
                dict[key] = ParseJsonValue(t, ref i);
                SkipJsonWhitespace(t, ref i);
                if (i < t.Length && t[i] == ',') { i++; continue; }
                i++;
                break;
            }
            return dict;
        }
        if (c == '[')
        {
            var list = new List<object?>();
            i++;
            SkipJsonWhitespace(t, ref i);
            if (i < t.Length && t[i] == ']') { i++; return list; }
            while (i < t.Length)
            {
                list.Add(ParseJsonValue(t, ref i));
                SkipJsonWhitespace(t, ref i);
                if (i < t.Length && t[i] == ',') { i++; continue; }
                i++;
                break;
            }
            return list;
        }
        if (c == '"') return ParseJsonString(t, ref i);
        if (string.CompareOrdinal(t, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (string.CompareOrdinal(t, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (string.CompareOrdinal(t, i, "null", 0, 4) == 0) { i += 4; return null; }
        var start = i;
        while (i < t.Length && "+-0123456789.eE".IndexOf(t[i]) >= 0) i++;
        var number = t[start..i];
        if (long.TryParse(number, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var whole))
            return whole is >= int.MinValue and <= int.MaxValue ? (int)whole : whole;
        return double.Parse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
    }

    static string ParseJsonString(string t, ref int i)
    {
        var sb = new System.Text.StringBuilder();
        i++;
        while (i < t.Length)
        {
            var c = t[i++];
            if (c == '"') break;
            if (c == '\\' && i < t.Length)
            {
                var n = t[i++];
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u' when i + 4 <= t.Length:
                        sb.Append((char)Convert.ToInt32(t.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: sb.Append(n); break;
                }
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static string NowMonthName(object? value)
        => DateTime.Now.ToString("MMMM", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    public static string NowLongDate(object? value)
        => DateTime.Now.ToString("D", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    /// <summary>MAUI StringFormat '{0:P0}' (e.g. 0.5 → "50%").</summary>
    public static string AsPercent0(object? value)
    {
        var pct = (int)Math.Round(Double(value) * 100.0, MidpointRounding.AwayFromZero);
        return pct.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>MAUI GridItemsLayout Span — chunk a list into groups of N.</summary>
    public static List<object?> InGroupsOf(object? items, object? groupSize)
    {
        var n = Math.Max(1, Int(groupSize));
        var list = items is IEnumerable<object?> seq && items is not string
            ? seq.ToList()
            : new List<object?>();
        var groups = new List<object?>();
        for (var i = 0; i < list.Count; i += n)
        {
            var group = new List<object?>();
            for (var j = i; j < list.Count && j < i + n; j++)
                group.Add(list[j]);
            groups.Add(group);
        }
        return groups;
    }

    /// <summary>ControlGallery NamedColor seed (name/hex/rgb/hsl dicts).</summary>
    public static List<object?> MauiNamedColors()
    {
        static Dictionary<object, object?> C(
            string name, string hex,
            double red, double green, double blue,
            double hue, double saturation, double luminosity)
            => new()
            {
                [new TalkDSLSymbol("name")] = name,
                [new TalkDSLSymbol("hex")] = hex,
                [new TalkDSLSymbol("color")] = hex,
                [new TalkDSLSymbol("red")] = red,
                [new TalkDSLSymbol("green")] = green,
                [new TalkDSLSymbol("blue")] = blue,
                [new TalkDSLSymbol("hue")] = hue,
                [new TalkDSLSymbol("saturation")] = saturation,
                [new TalkDSLSymbol("luminosity")] = luminosity,
            };
        return new List<object?>
        {
            C("Aqua", "#00FFFF", 0, 1, 1, 0.5, 1, 0.5),
            C("Black", "#000000", 0, 0, 0, 0, 0, 0),
            C("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
            C("Fuchsia", "#FF00FF", 1, 0, 1, 5.0 / 6.0, 1, 0.5),
            C("Gray", "#808080", 0.5, 0.5, 0.5, 0, 0, 0.5),
            C("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
            C("Lime", "#00FF00", 0, 1, 0, 1.0 / 3.0, 1, 0.5),
            C("Maroon", "#800000", 0.5, 0, 0, 0, 1, 0.25),
            C("Navy", "#000080", 0, 0, 0.5, 2.0 / 3.0, 1, 0.25),
            C("Olive", "#808000", 0.5, 0.5, 0, 1.0 / 6.0, 1, 0.25),
            C("Purple", "#800080", 0.5, 0, 0.5, 5.0 / 6.0, 1, 0.25),
            C("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
            C("Silver", "#C0C0C0", 0.75, 0.75, 0.75, 0, 0, 0.75),
            C("Teal", "#008080", 0, 0.5, 0.5, 0.5, 1, 0.25),
            C("White", "#FFFFFF", 1, 1, 1, 0, 0, 1),
            C("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
        };
    }

    /// <summary>DataBindingDemos NamedColor.All — MAUI Colors fields, friendly names.</summary>
    public static List<object?> MauiNamedColorCatalog()
    {
        var list = new List<object?>();
        foreach (var entry in MauiNamedColorPalette)
        {
            var r = entry.R / 255.0;
            var g = entry.G / 255.0;
            var b = entry.B / 255.0;
            RgbToHsl(r, g, b, out var h, out var s, out var l);
            var hex = $"#{entry.R:X2}{entry.G:X2}{entry.B:X2}";
            var friendly = new StringBuilder();
            for (var i = 0; i < entry.Name.Length; i++)
            {
                if (i != 0 && char.IsUpper(entry.Name[i]))
                    friendly.Append(' ');
                friendly.Append(entry.Name[i]);
            }
            list.Add(new Dictionary<object, object?>
            {
                [new TalkDSLSymbol("name")] = entry.Name,
                [new TalkDSLSymbol("friendlyName")] = friendly.ToString(),
                [new TalkDSLSymbol("hex")] = hex,
                [new TalkDSLSymbol("color")] = hex,
                [new TalkDSLSymbol("red")] = r,
                [new TalkDSLSymbol("green")] = g,
                [new TalkDSLSymbol("blue")] = b,
                [new TalkDSLSymbol("hue")] = h,
                [new TalkDSLSymbol("saturation")] = s,
                [new TalkDSLSymbol("luminosity")] = l,
            });
        }
        return list;
    }

    /// <summary>ControlGallery TabbedPageDemo ItemsSource (Red/Green/Blue/Yellow).</summary>
    public static List<object?> MauiTabbedNamedColors()
    {
        static Dictionary<object, object?> C(
            string name, string hex,
            double red, double green, double blue,
            double hue, double saturation, double luminosity)
            => new()
            {
                [new TalkDSLSymbol("name")] = name,
                [new TalkDSLSymbol("hex")] = hex,
                [new TalkDSLSymbol("color")] = hex,
                [new TalkDSLSymbol("red")] = red,
                [new TalkDSLSymbol("green")] = green,
                [new TalkDSLSymbol("blue")] = blue,
                [new TalkDSLSymbol("hue")] = hue,
                [new TalkDSLSymbol("saturation")] = saturation,
                [new TalkDSLSymbol("luminosity")] = luminosity,
            };
        return new List<object?>
        {
            C("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
            C("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
            C("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
            C("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
        };
    }

    /// <summary>ControlGallery AnimalData.All seed (name/location/image/details dicts).</summary>
    public static List<object?> MauiAnimals()
    {
        static Dictionary<object, object?> A(string name, string location, string image, string details)
            => new()
            {
                [new TalkDSLSymbol("name")] = name,
                [new TalkDSLSymbol("location")] = location,
                [new TalkDSLSymbol("image")] = image,
                [new TalkDSLSymbol("details")] = details,
            };
        return new List<object?>
        {
            A("Monkey", "Africa, Asia & the Americas", "monkey.png", "There are more than 260 species of monkeys. Old World monkeys live in Africa and Asia, and New World monkeys from southern Mexico to South America."),
            A("Gorilla", "Central Africa", "gorilla.png", "Gorillas are the largest living primates. They live in family groups led by a dominant adult male, known as a silverback."),
            A("Orangutan", "Borneo & Sumatra", "orangutan.png", "Orangutans spend most of their lives in trees, more than any other great ape. Their name comes from Malay words meaning \"person of the forest\"."),
            A("Lion", "Africa & India", "lion.png", "Lions live in social groups called prides. A lion's roar can be heard up to 8 kilometers away."),
            A("Tiger", "Asia", "tiger.png", "Tigers are the largest living cat species. Like fingerprints, no two tigers have the same pattern of stripes."),
            A("Elephant", "Africa & Asia", "elephant.png", "Elephants are the largest living land animals. They use their trunks to breathe, smell, drink, and pick things up."),
            A("Giraffe", "Africa", "giraffe.png", "Giraffes are the tallest living land animals. Despite their long necks, they have seven neck vertebrae, the same number as humans."),
            A("Zebra", "Africa", "zebra.png", "Every zebra has its own pattern of black and white stripes. Zebras live in herds and often graze alongside wildebeest."),
            A("Giant panda", "China", "panda.png", "Giant pandas eat almost nothing but bamboo, and can spend more than 12 hours a day eating it."),
            A("Koala", "Australia", "koala.png", "Koalas feed almost entirely on eucalyptus leaves, and sleep for up to 20 hours a day."),
            A("Polar bear", "The Arctic", "polar_bear.png", "Polar bears have black skin under their thick, translucent fur. They mainly hunt seals from the sea ice."),
            A("Penguin", "Southern Hemisphere", "penguin.png", "Penguins can't fly, but their flippers make them excellent swimmers. Almost all species live in the Southern Hemisphere."),
            A("Kangaroo", "Australia", "kangaroo.png", "Kangaroos are marsupials that carry their young, called joeys, in a pouch. They move by hopping on their powerful hind legs."),
            A("Sloth", "Central & South America", "sloth.png", "Sloths spend most of their lives hanging upside down in trees. They move so slowly that algae can grow in their fur."),
            A("Flamingo", "Africa, Asia, Europe & the Americas", "flamingo.png", "Flamingos get their pink color from pigments in the algae and shrimp they eat. They often rest standing on one leg."),
            A("Red fox", "Northern Hemisphere & Australia", "fox.png", "The red fox has the widest range of any wild carnivore. It lives across Europe, Asia, North America, and North Africa, and was introduced to Australia."),
        };
    }

    public static string AsCurrency(object? value)
        => Double(value).ToString("C", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    public static string HeadingDateString(object? value)
        => DateTime.Now.ToString("dddd, MMM d", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    public static string TodayDateString(object? value)
        => DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static string NowUniversalSortableString(object? value)
        => DateTime.Now.ToString("u", System.Globalization.CultureInfo.InvariantCulture);

    public static string LocalShortTime(object? value)
        => DateTime.Now.ToString("t");

    public static string JsonEscape(object? value)
    {
        var text = AsString(value);
        var sb = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    public static int IndexOf(object? collection, object? needle)
    {
        var list = CoerceList(collection);
        var want = AsString(needle);
        for (var i = 0; i < list.Count; i++)
        {
            var item = list[i];
            if (Equals(item, needle) || string.Equals(AsString(item), want, StringComparison.Ordinal))
                return i + 1;
        }
        return 0;
    }

    public static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string s => s.Length == 0,
        System.Collections.ICollection c => c.Count == 0,
        _ => false
    };

    public static string CopyFromTo(object? value, object? start, object? endInclusive)
    {
        var text = AsString(value);
        var from = Math.Max(Int(start) - 1, 0);
        var to = Math.Min(Int(endInclusive), text.Length);
        return to <= from || from >= text.Length ? "" : text[from..to];
    }

    public static bool BeginsWith(object? value, object? prefix)
        => AsString(value).StartsWith(AsString(prefix), StringComparison.Ordinal);

    public static bool EndsWith(object? value, object? suffix)
        => AsString(value).EndsWith(AsString(suffix), StringComparison.Ordinal);

    public static bool IncludesSubstring(object? value, object? part)
        => AsString(value).Contains(AsString(part), StringComparison.Ordinal);

    public static bool Or(object? lhs, object? rhs) => Bool(lhs) || Bool(CallBlock(rhs));

    public static bool And(object? lhs, object? rhs) => Bool(lhs) && Bool(CallBlock(rhs));

    public static object? NumUnary(object? value, string selector)
    {
        var d = Double(value);
        return selector switch
        {
            "rounded" => (long)Math.Round(d, MidpointRounding.AwayFromZero),
            "truncated" => (long)Math.Truncate(d),
            "floor" => (long)Math.Floor(d),
            "ceiling" => (long)Math.Ceiling(d),
            "abs" => value is long or int ? Math.Abs((long)d) : Math.Abs(d),
            "negated" => value is long or int ? -(long)d : -d,
            "sqrt" => Math.Sqrt(d),
            _ => value
        };
    }

    public static int IndexOfSubstring(object? haystack, object? needle)
    {
        var at = AsString(haystack).IndexOf(AsString(needle), StringComparison.Ordinal);
        return at < 0 ? 0 : at + 1;
    }

    public static string JsonField(object? json, object? field)
    {
        var text = AsString(json);
        var marker = "\"" + AsString(field) + "\":\"";
        var i = text.IndexOf(marker, StringComparison.Ordinal);
        if (i < 0) return "";
        i += marker.Length;
        var sb = new StringBuilder();
        while (i < text.Length)
        {
            var c = text[i++];
            if (c == '\\' && i < text.Length)
            {
                var n = text[i++];
                sb.Append(n switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    '"' => '"',
                    '\\' => '\\',
                    _ => n
                });
                continue;
            }
            if (c == '"') break;
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static string MauiDefaultDevicePlatform()
        => OperatingSystem.IsWindows() ? "WinUI"
            : OperatingSystem.IsMacOS() ? "MacCatalyst"
            : OperatingSystem.IsIOS() ? "iOS"
            : "Android";

    public static int ScreenMetricWidth = 1024;
    public static int ScreenMetricHeight = 768;
    public static string ScreenMetricOrientation = "landscape";
    public static string ScreenMetricSizeClass = "expanded";
    public static string ScreenMetricPlatform = MauiDefaultDevicePlatform();

    public static void SetScreenMetrics(int width, int height, string? orientation, string? platform)
    {
        ScreenMetricWidth = Math.Max(1, width);
        ScreenMetricHeight = Math.Max(1, height);
        var raw = (orientation ?? "").Trim();
        ScreenMetricOrientation = raw.Contains("portrait", StringComparison.OrdinalIgnoreCase)
            ? "portrait"
            : (raw.Length == 0 ? (ScreenMetricWidth >= ScreenMetricHeight ? "landscape" : "portrait") : "landscape");
        ScreenMetricPlatform = string.IsNullOrWhiteSpace(platform) ? MauiDefaultDevicePlatform() : platform.Trim();
        ScreenMetricSizeClass = ScreenMetricWidth < 600 ? "compact" : ScreenMetricWidth < 840 ? "medium" : "expanded";
    }

    public static long ScreenWidth() => ScreenMetricWidth;
    public static long ScreenHeight() => ScreenMetricHeight;
    public static TalkDSLSymbol ScreenOrientation() => new(ScreenMetricOrientation);
    public static TalkDSLSymbol ScreenSizeClass() => new(ScreenMetricSizeClass);
    public static string ScreenPlatform() => ScreenMetricPlatform;

    public static int DoubleToIntRatio(object? value, object? ratio)
        => (int)Math.Round(Double(value) * Double(ratio));

    private static readonly (string Name, byte R, byte G, byte B)[] MauiNamedColorPalette =
    [
        ("AliceBlue", 240, 248, 255),
        ("AntiqueWhite", 250, 235, 215),
        ("Aqua", 0, 255, 255),
        ("Aquamarine", 127, 255, 212),
        ("Azure", 240, 255, 255),
        ("Beige", 245, 245, 220),
        ("Bisque", 255, 228, 196),
        ("Black", 0, 0, 0),
        ("BlanchedAlmond", 255, 235, 205),
        ("Blue", 0, 0, 255),
        ("BlueViolet", 138, 43, 226),
        ("Brown", 165, 42, 42),
        ("BurlyWood", 222, 184, 135),
        ("CadetBlue", 95, 158, 160),
        ("Chartreuse", 127, 255, 0),
        ("Chocolate", 210, 105, 30),
        ("Coral", 255, 127, 80),
        ("CornflowerBlue", 100, 149, 237),
        ("Cornsilk", 255, 248, 220),
        ("Crimson", 220, 20, 60),
        ("Cyan", 0, 255, 255),
        ("DarkBlue", 0, 0, 139),
        ("DarkCyan", 0, 139, 139),
        ("DarkGoldenrod", 184, 134, 11),
        ("DarkGray", 169, 169, 169),
        ("DarkGreen", 0, 100, 0),
        ("DarkGrey", 169, 169, 169),
        ("DarkKhaki", 189, 183, 107),
        ("DarkMagenta", 139, 0, 139),
        ("DarkOliveGreen", 85, 107, 47),
        ("DarkOrange", 255, 140, 0),
        ("DarkOrchid", 153, 50, 204),
        ("DarkRed", 139, 0, 0),
        ("DarkSalmon", 233, 150, 122),
        ("DarkSeaGreen", 143, 188, 143),
        ("DarkSlateBlue", 72, 61, 139),
        ("DarkSlateGray", 47, 79, 79),
        ("DarkSlateGrey", 47, 79, 79),
        ("DarkTurquoise", 0, 206, 209),
        ("DarkViolet", 148, 0, 211),
        ("DeepPink", 255, 20, 147),
        ("DeepSkyBlue", 0, 191, 255),
        ("DimGray", 105, 105, 105),
        ("DimGrey", 105, 105, 105),
        ("DodgerBlue", 30, 144, 255),
        ("Firebrick", 178, 34, 34),
        ("FloralWhite", 255, 250, 240),
        ("ForestGreen", 34, 139, 34),
        ("Fuchsia", 255, 0, 255),
        ("Gainsboro", 220, 220, 220),
        ("GhostWhite", 248, 248, 255),
        ("Gold", 255, 215, 0),
        ("Goldenrod", 218, 165, 32),
        ("Gray", 128, 128, 128),
        ("Green", 0, 128, 0),
        ("GreenYellow", 173, 255, 47),
        ("Grey", 128, 128, 128),
        ("Honeydew", 240, 255, 240),
        ("HotPink", 255, 105, 180),
        ("IndianRed", 205, 92, 92),
        ("Indigo", 75, 0, 130),
        ("Ivory", 255, 255, 240),
        ("Khaki", 240, 230, 140),
        ("Lavender", 230, 230, 250),
        ("LavenderBlush", 255, 240, 245),
        ("LawnGreen", 124, 252, 0),
        ("LemonChiffon", 255, 250, 205),
        ("LightBlue", 173, 216, 230),
        ("LightCoral", 240, 128, 128),
        ("LightCyan", 224, 255, 255),
        ("LightGoldenrodYellow", 250, 250, 210),
        ("LightGray", 211, 211, 211),
        ("LightGreen", 144, 238, 144),
        ("LightGrey", 211, 211, 211),
        ("LightPink", 255, 182, 193),
        ("LightSalmon", 255, 160, 122),
        ("LightSeaGreen", 32, 178, 170),
        ("LightSkyBlue", 135, 206, 250),
        ("LightSlateGray", 119, 136, 153),
        ("LightSlateGrey", 119, 136, 153),
        ("LightSteelBlue", 176, 196, 222),
        ("LightYellow", 255, 255, 224),
        ("Lime", 0, 255, 0),
        ("LimeGreen", 50, 205, 50),
        ("Linen", 250, 240, 230),
        ("Magenta", 255, 0, 255),
        ("Maroon", 128, 0, 0),
        ("MediumAquamarine", 102, 205, 170),
        ("MediumBlue", 0, 0, 205),
        ("MediumOrchid", 186, 85, 211),
        ("MediumPurple", 147, 112, 216),
        ("MediumSeaGreen", 60, 179, 113),
        ("MediumSlateBlue", 123, 104, 238),
        ("MediumSpringGreen", 0, 250, 154),
        ("MediumTurquoise", 72, 209, 204),
        ("MediumVioletRed", 199, 21, 133),
        ("MidnightBlue", 25, 25, 112),
        ("MintCream", 245, 255, 250),
        ("MistyRose", 255, 228, 225),
        ("Moccasin", 255, 228, 181),
        ("NavajoWhite", 255, 222, 173),
        ("Navy", 0, 0, 128),
        ("OldLace", 253, 245, 230),
        ("Olive", 128, 128, 0),
        ("OliveDrab", 107, 142, 35),
        ("Orange", 255, 165, 0),
        ("OrangeRed", 255, 69, 0),
        ("Orchid", 218, 112, 214),
        ("PaleGoldenrod", 238, 232, 170),
        ("PaleGreen", 152, 251, 152),
        ("PaleTurquoise", 175, 238, 238),
        ("PaleVioletRed", 216, 112, 147),
        ("PapayaWhip", 255, 239, 213),
        ("PeachPuff", 255, 218, 185),
        ("Peru", 205, 133, 63),
        ("Pink", 255, 192, 203),
        ("Plum", 221, 160, 221),
        ("PowderBlue", 176, 224, 230),
        ("Purple", 128, 0, 128),
        ("Red", 255, 0, 0),
        ("RosyBrown", 188, 143, 143),
        ("RoyalBlue", 65, 105, 225),
        ("SaddleBrown", 139, 69, 19),
        ("Salmon", 250, 128, 114),
        ("SandyBrown", 244, 164, 96),
        ("SeaGreen", 46, 139, 87),
        ("SeaShell", 255, 245, 238),
        ("Sienna", 160, 82, 45),
        ("Silver", 192, 192, 192),
        ("SkyBlue", 135, 206, 235),
        ("SlateBlue", 106, 90, 205),
        ("SlateGray", 112, 128, 144),
        ("SlateGrey", 112, 128, 144),
        ("Snow", 255, 250, 250),
        ("SpringGreen", 0, 255, 127),
        ("SteelBlue", 70, 130, 180),
        ("Tan", 210, 180, 140),
        ("Teal", 0, 128, 128),
        ("Thistle", 216, 191, 216),
        ("Tomato", 255, 99, 71),
        ("Transparent", 0, 0, 0),
        ("Turquoise", 64, 224, 208),
        ("Violet", 238, 130, 238),
        ("Wheat", 245, 222, 179),
        ("White", 255, 255, 255),
        ("WhiteSmoke", 245, 245, 245),
        ("Yellow", 255, 255, 0),
        ("YellowGreen", 154, 205, 50)
    ];

    /// <summary>MAUI StringFormat '{0:X2}'.</summary>
    public static string AsHex2(object? value)
    {
        var n = (int)Math.Round(Double(value), MidpointRounding.AwayFromZero);
        n = Math.Clamp(n, 0, 255);
        return n.ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string HexFromHsl(object? hue, object? saturation, object? luminosity)
        => ColorSeedFromHsl(hue, saturation, luminosity).Hex;

    public static string HexFromRgb(object? red, object? green, object? blue)
        => ColorSeedFromRgb(red, green, blue).Hex;

    public static double HslHue(object? hex) => ColorSeedFromHex(hex).Hue;
    public static double HslSaturation(object? hex) => ColorSeedFromHex(hex).Saturation;
    public static double HslLuminosity(object? hex) => ColorSeedFromHex(hex).Luminosity;
    public static double RgbRed(object? hex) => ColorSeedFromHex(hex).Red;
    public static double RgbGreen(object? hex) => ColorSeedFromHex(hex).Green;
    public static double RgbBlue(object? hex) => ColorSeedFromHex(hex).Blue;
    public static string NearestColorName(object? hex) => ColorSeedFromHex(hex).Name;

    private readonly record struct ColorSeed(string Hex, string Name, double Hue, double Saturation, double Luminosity, double Red, double Green, double Blue);

    private static ColorSeed ColorSeedFromHsl(object? hue, object? saturation, object? luminosity)
    {
        HslToRgb(Double(hue), Double(saturation), Double(luminosity), out var r, out var g, out var b);
        return ColorSeedFromRgb01(r, g, b);
    }

    private static ColorSeed ColorSeedFromRgb(object? red, object? green, object? blue)
        => ColorSeedFromRgb01(Double(red), Double(green), Double(blue));

    private static ColorSeed ColorSeedFromHex(object? hex)
    {
        ParseHexRgb(AsString(hex), out var r, out var g, out var b);
        return ColorSeedFromRgb01(r, g, b);
    }

    private static ColorSeed ColorSeedFromRgb01(double r, double g, double b)
    {
        r = Math.Clamp(r, 0, 1); g = Math.Clamp(g, 0, 1); b = Math.Clamp(b, 0, 1);
        RgbToHsl(r, g, b, out var h, out var s, out var l);
        var hex = $"#{ToByte(r):X2}{ToByte(g):X2}{ToByte(b):X2}";
        return new ColorSeed(hex, NearestNamedColor(r, g, b), h, s, l, r, g, b);
    }

    private static int ToByte(double channel) => (int)Math.Round(Math.Clamp(channel, 0, 1) * 255.0);

    private static void ParseHexRgb(string raw, out double r, out double g, out double b)
    {
        r = g = b = 0;
        var key = (raw ?? "").Trim().Trim('\'', '"');
        foreach (var entry in MauiNamedColorPalette)
        {
            if (entry.Name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                r = entry.R / 255.0; g = entry.G / 255.0; b = entry.B / 255.0;
                return;
            }
        }
        var hex = key.StartsWith('#') ? key[1..] : key;
        if (hex.Length >= 6 &&
            int.TryParse(hex[..2], System.Globalization.NumberStyles.HexNumber, null, out var ri) &&
            int.TryParse(hex[2..4], System.Globalization.NumberStyles.HexNumber, null, out var gi) &&
            int.TryParse(hex[4..6], System.Globalization.NumberStyles.HexNumber, null, out var bi))
        {
            r = ri / 255.0; g = gi / 255.0; b = bi / 255.0;
        }
    }

    private static string NearestNamedColor(double r, double g, double b)
    {
        var shortest = double.MaxValue;
        var closest = "Black";
        foreach (var entry in MauiNamedColorPalette)
        {
            var dr = r - entry.R / 255.0;
            var dg = g - entry.G / 255.0;
            var db = b - entry.B / 255.0;
            var distance = Math.Sqrt(dr * dr + dg * dg + db * db);
            if (distance < shortest)
            {
                shortest = distance;
                closest = entry.Name;
            }
        }
        return closest;
    }

    private static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
    {
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        l = (max + min) / 2.0;
        if (Math.Abs(max - min) < 1e-12)
        {
            h = 0; s = 0; return;
        }
        var delta = max - min;
        s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);
        if (Math.Abs(r - max) < 1e-12) h = (g - b) / delta + (g < b ? 6 : 0);
        else if (Math.Abs(g - max) < 1e-12) h = (b - r) / delta + 2;
        else h = (r - g) / delta + 4;
        h /= 6.0;
    }

    private static void HslToRgb(double h, double s, double l, out double r, out double g, out double b)
    {
        h = h - Math.Floor(h);
        if (s <= 0) { r = g = b = l; return; }
        double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 1.0 / 2.0) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }
        var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p = 2 * l - q;
        r = Hue(p, q, h + 1.0 / 3.0);
        g = Hue(p, q, h);
        b = Hue(p, q, h - 1.0 / 3.0);
    }

    public static object Add(object? lhs, object? rhs)
    {
        if (lhs is int a && rhs is int b) return a + b;
        return Double(lhs) + Double(rhs);
    }

    public static object Sub(object? lhs, object? rhs)
    {
        if (lhs is int a && rhs is int b) return a - b;
        return Double(lhs) - Double(rhs);
    }

    public static object Mul(object? lhs, object? rhs)
    {
        if (lhs is int a && rhs is int b) return a * b;
        return Double(lhs) * Double(rhs);
    }

    public static object Div(object? lhs, object? rhs)
    {
        var r = Double(rhs);
        if (r == 0.0) return 0.0;
        return Double(lhs) / r;
    }

    public static object IntDiv(object? lhs, object? rhs)
    {
        var r = Double(rhs);
        if (r == 0.0) return 0;
        if (lhs is int a && rhs is int b) return a / b;
        return (int)Math.Floor(Double(lhs) / r);
    }

    public static object Mod(object? lhs, object? rhs)
    {
        var r = Double(rhs);
        if (r == 0.0) return 0;
        if (lhs is int a && rhs is int b) return a % b;
        return Double(lhs) % r;
    }

    public static object? IfNil(object? value, object? nilBlock)
        => value is null ? CallBlock(nilBlock) : value;

    public static object? IfNotNil(object? value, object? notNilBlock)
        => value is null ? null : CallBlock(notNilBlock, value);

    public static object? IfNilIfNotNil(object? value, object? nilBlock, object? notNilBlock)
        => value is null ? CallBlock(nilBlock) : CallBlock(notNilBlock, value);

    public static bool Eq(object? lhs, object? rhs)
    {
        if (lhs is null && rhs is null) return true;
        if (lhs is null || rhs is null) return false;
        if (ReferenceEquals(lhs, rhs)) return true;
        if (lhs is TalkDSLOption oa && rhs is TalkDSLOption ob)
            return oa.IsSome == ob.IsSome && (!oa.IsSome || Eq(oa.Value, ob.Value));
        if (lhs is TalkDSLResult ra && rhs is TalkDSLResult rb)
            return ra.IsOk == rb.IsOk && (ra.IsOk ? Eq(ra.Value, rb.Value) : Eq(ra.Error, rb.Error));
        if (lhs is ITalkDSLSymbolName sa && rhs is ITalkDSLSymbolName sb) return string.Equals(sa.Name, sb.Name, StringComparison.Ordinal);
        if (lhs is string a && rhs is string b) return string.Equals(a, b, StringComparison.Ordinal);
        if (lhs is int ia && rhs is int ib) return ia == ib;
        if (lhs is double da && rhs is double db) return da == db;
        if (lhs is (int or long or double or float or decimal) && rhs is (int or long or double or float or decimal))
            return Double(lhs) == Double(rhs);
        if (lhs is bool ba && rhs is bool bb) return ba == bb;
        return string.Equals(AsString(lhs), AsString(rhs), StringComparison.Ordinal);
    }

    public static bool Lt(object? lhs, object? rhs) => Double(lhs) < Double(rhs);
    public static bool Gt(object? lhs, object? rhs) => Double(lhs) > Double(rhs);
    public static bool Le(object? lhs, object? rhs) => Double(lhs) <= Double(rhs);
    public static bool Ge(object? lhs, object? rhs) => Double(lhs) >= Double(rhs);

    public static object? CallBlock(object? block) => block switch
    {
        TalkDSLOption opt => opt.IsSome ? opt.Value : null,
        TalkDSLResult res => res.IsOk ? res.Value : null,
        Func<object?> fn0 => fn0(),
        Func<object?, object?> fn1 => fn1(null),
        Action act0 => InvokeAction(act0),
        _ => block
    };

    public static object? CallBlock(object? block, object? arg) => block switch
    {
        Func<object?, object?> fn1 => fn1(arg),
        Func<object?> fn0 => fn0(),
        Action<object?> act1 => InvokeAction(() => act1(arg)),
        _ => block
    };

    public static object? CallBlock(object? block, object? arg1, object? arg2) => block switch
    {
        Func<object?, object?, object?> fn2 => fn2(arg1, arg2),
        Func<object?, object?> fn1 => fn1(arg1),
        Func<object?> fn0 => fn0(),
        _ => block
    };

    private static object? InvokeAction(Action action)
    {
        action();
        return null;
    }

    public static object? Match(object? subject, params (object? Pattern, object? Branch)[] cases)
    {
        if (subject is TalkDSLOption opt)
        {
            var tag = opt.IsSome ? "some" : "none";
            foreach (var (pattern, branch) in cases)
            {
                if (pattern is TalkDSLSymbol sym && sym.Name == tag)
                    return opt.IsSome ? CallBlock(branch, opt.Value) : CallBlock(branch);
            }
        }
        else if (subject is TalkDSLResult res)
        {
            var tag = res.IsOk ? "ok" : "error";
            foreach (var (pattern, branch) in cases)
            {
                if (pattern is TalkDSLSymbol sym && sym.Name == tag)
                    return res.IsOk ? CallBlock(branch, res.Value) : CallBlock(branch, res.Error);
            }
        }
        object? wildcard = null;
        foreach (var (pattern, branch) in cases)
        {
            if (pattern is TalkDSLSymbol sym && sym.Name == "_")
            {
                wildcard = branch;
                continue;
            }
            if (Eq(subject, pattern))
                return CallBlock(branch, subject);
        }
        return wildcard is not null ? CallBlock(wildcard, subject) : null;
    }

    public static TalkDSLOption CoerceOption(object? val) => val switch
    {
        TalkDSLOption o => o,
        null => TalkDSLOption.None,
        _ => TalkDSLOption.Some(val)
    };

    public static TalkDSLResult CoerceResult(object? val) => val switch
    {
        TalkDSLResult r => r,
        _ => TalkDSLResult.Ok(val)
    };

    public static List<object?> CoerceList(object? val) => val switch
    {
        List<object?> list => new List<object?>(list),
        IEnumerable<object?> seq when val is not string => seq.ToList(),
        null => new List<object?>(),
        _ => new List<object?> { val }
    };

    public static object? MonadBind(object? builder, object? m, object? fn)
        => builder is ComputationBuilder b ? b.BindDo(m, fn) : CallBlock(fn, m);
    public static object? MonadReturn(object? builder, object? value)
        => builder is ComputationBuilder b ? b.Return(value) : value;
    public static object? MonadReturnFrom(object? builder, object? m)
        => builder is ComputationBuilder b ? b.ReturnFrom(m) : m;
    public static object? MonadZero(object? builder)
        => builder is ComputationBuilder b ? b.Zero() : null;
    public static object? MonadYield(object? builder, object? value)
        => builder is ComputationBuilder b ? b.Yield(value) : value;
    public static object? MonadYieldFrom(object? builder, object? m)
        => builder is ComputationBuilder b ? b.YieldFrom(m) : m;
    public static object? MonadCombine(object? builder, object? first, object? secondBlock)
        => builder is ComputationBuilder b ? b.CombineWith(first, secondBlock) : CallBlock(secondBlock);
    public static object? MonadFor(object? builder, object? collection, object? bodyBlock)
        => builder is ComputationBuilder b ? b.ForDo(collection, bodyBlock) : null;
    public static object? MonadMerge(object? builder, object? first, object? second, object? fn)
        => builder is ComputationBuilder b ? b.MergeWithDo(first, second, fn) : CallBlock(fn, first, second);

    public static bool IsSome(object? x) => x is TalkDSLOption o && o.IsSome;
    public static bool IsNone(object? x) => x is TalkDSLOption o ? !o.IsSome : x is null;
    public static bool IsOk(object? x) => x is TalkDSLResult r && r.IsOk;
    public static bool IsError(object? x) => x is TalkDSLResult r && !r.IsOk;
    public static object? ErrorValue(object? x) => x is TalkDSLResult r ? r.Error : null;

    public static object? DefaultValue(object? x, object? fallback) => x switch
    {
        TalkDSLOption o => o.IsSome ? o.Value : fallback,
        TalkDSLResult r => r.IsOk ? r.Value : fallback,
        _ => x ?? fallback
    };

    public static object? DefaultWith(object? x, object? fn) => x switch
    {
        TalkDSLOption o => o.IsSome ? o.Value : CallBlock(fn),
        TalkDSLResult r => r.IsOk ? r.Value : CallBlock(fn, r.Error),
        _ => x ?? CallBlock(fn)
    };

    public static object? Map(object? x, object? fn) => x switch
    {
        TalkDSLOption o => o.IsSome ? TalkDSLOption.Some(CallBlock(fn, o.Value)) : TalkDSLOption.None,
        TalkDSLResult r => r.IsOk ? TalkDSLResult.Ok(CallBlock(fn, r.Value)) : r,
        IEnumerable<object?> seq when x is not string => seq.Select(item => CallBlock(fn, item)).ToList(),
        _ => x
    };

    public static object? MapError(object? x, object? fn)
        => x is TalkDSLResult r && !r.IsOk ? TalkDSLResult.Fail(CallBlock(fn, r.Error)) : x;

    public static object? Bind(object? x, object? fn) => x switch
    {
        TalkDSLOption o => o.IsSome ? CoerceOption(CallBlock(fn, o.Value)) : TalkDSLOption.None,
        TalkDSLResult r => r.IsOk ? CoerceResult(CallBlock(fn, r.Value)) : r,
        IEnumerable<object?> seq when x is not string => FlatMap(seq, fn),
        _ => x
    };

    public static object? Filter(object? x, object? fn) => x switch
    {
        TalkDSLOption o => o.IsSome && Bool(CallBlock(fn, o.Value)) ? o : TalkDSLOption.None,
        IEnumerable<object?> seq when x is not string => seq.Where(item => Bool(CallBlock(fn, item))).ToList(),
        _ => x
    };

    public static object? MatchSomeNone(object? x, object? someFn, object? noneFn)
    {
        var o = CoerceOption(x);
        return o.IsSome ? CallBlock(someFn, o.Value) : CallBlock(noneFn);
    }

    public static object? MatchOkError(object? x, object? okFn, object? errFn)
    {
        var r = CoerceResult(x);
        return r.IsOk ? CallBlock(okFn, r.Value) : CallBlock(errFn, r.Error);
    }

    public static List<object?> Collect(object? x, object? fn)
        => CoerceList(x).Select(item => CallBlock(fn, item)).ToList();

    public static List<object?> Select(object? x, object? fn)
        => CoerceList(x).Where(item => Bool(CallBlock(fn, item))).ToList();

    public static object? InjectInto(object? x, object? initial, object? fn)
    {
        var acc = initial;
        foreach (var item in CoerceList(x))
            acc = CallBlock(fn, acc, item);
        return acc;
    }

    public static List<object?> FlatMap(object? x, object? fn)
    {
        var acc = new List<object?>();
        foreach (var item in CoerceList(x))
        {
            var mapped = CallBlock(fn, item);
            if (mapped is IEnumerable<object?> seq && mapped is not string) acc.AddRange(seq);
            else if (mapped is not null) acc.Add(mapped);
        }
        return acc;
    }

    public static List<object?> ListConcat(object? first, object? second)
    {
        var acc = CoerceList(first);
        if (second is IEnumerable<object?> seq && second is not string) acc.AddRange(seq);
        else if (second is not null) acc.Add(second);
        return acc;
    }

    public static TalkDSLTransition WithCmd(object? model, object? cmd)
        => new(model, cmd as TalkDSLCmd ?? TalkDSLCmd.None);

    public static object? TaskThen(object? task, object? fn)
        => task is TalkDSLTask t ? t.Then(fn) : TalkDSLTask.Resolved(task).Then(fn);

    public static object? TaskCatch(object? task, object? fn)
        => task is TalkDSLTask t ? t.Catch(fn) : TalkDSLTask.Resolved(task);

    public static object? TaskFinally(object? task, object? fn)
        => task is TalkDSLTask t ? t.Finally(fn) : TalkDSLTask.Resolved(task).Finally(fn);

    public static object? TaskCancel(object? task)
    {
        if (task is TalkDSLTask t) t.Cancel();
        return task;
    }

    public static object? TaskAwait(object? task)
        => task is TalkDSLTask t ? t.Await() : task;

    public static TalkDSLCmd TaskToCmd(object? task, object? key, object? onSuccess, object? onError)
    {
        var t = task as TalkDSLTask ?? TalkDSLTask.Resolved(task);
        var keyStr = key is null ? null : KeyString(key);
        return TalkDSLCmd.FromTask(t, keyStr, onSuccess, onError);
    }
}

public sealed class TalkDSLTaskException : Exception
{
    public object? ErrorValue { get; }
    public TalkDSLTaskException(object? errorValue)
        : base(errorValue is null ? "Task failed" : TalkDSLRuntime.AsString(errorValue))
        => ErrorValue = errorValue;
}

public sealed class TalkDSLTask
{
    public Task<object?> InnerTask { get; }
    public CancellationTokenSource Cts { get; }

    internal TalkDSLTask(Task<object?> innerTask, CancellationTokenSource cts)
    {
        InnerTask = innerTask;
        Cts = cts;
    }

    public static TalkDSLTask Resolved(object? value)
        => new(Task.FromResult(value), new CancellationTokenSource());

    public static TalkDSLTask Rejected(object? error)
        => new(Task.FromException<object?>(new TalkDSLTaskException(error)), new CancellationTokenSource());

    public static TalkDSLTask Delay(object? ms)
    {
        var cts = new CancellationTokenSource();
        var delayMs = Math.Max(0, TalkDSLRuntime.Int(ms));
        return new TalkDSLTask(RunDelayAsync(delayMs, cts.Token), cts);
    }

    private static async Task<object?> RunDelayAsync(int delayMs, CancellationToken ct)
    {
        await Task.Delay(delayMs, ct).ConfigureAwait(false);
        return null;
    }

    public static TalkDSLTask Run(object? block)
    {
        var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var task = Task.Run<object?>(() =>
        {
            ct.ThrowIfCancellationRequested();
            return TalkDSLRuntime.CallBlock(block);
        }, ct);
        return new TalkDSLTask(task, cts);
    }

    public static TalkDSLTask All(object? items)
    {
        var cts = new CancellationTokenSource();
        var list = TalkDSLRuntime.CoerceList(items);
        var tasks = list.Select(it => it is TalkDSLTask t ? t.InnerTask : Task.FromResult(it)).ToArray();
        return new TalkDSLTask(RunAllAsync(tasks, cts.Token), cts);
    }

    private static async Task<object?> RunAllAsync(Task<object?>[] tasks, CancellationToken ct)
    {
        var results = await Task.WhenAll(tasks).WaitAsync(ct).ConfigureAwait(false);
        return results.ToList<object?>();
    }

    public TalkDSLTask Then(object? block)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        return new TalkDSLTask(RunThenAsync(InnerTask, block, childCts.Token), childCts);
    }

    private static async Task<object?> RunThenAsync(Task<object?> antecedent, object? block, CancellationToken ct)
    {
        var val = await antecedent.WaitAsync(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        var next = TalkDSLRuntime.CallBlock(block, val);
        if (next is TalkDSLTask nested)
            return await nested.InnerTask.WaitAsync(ct).ConfigureAwait(false);
        return next;
    }

    public TalkDSLTask Catch(object? errorBlock)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        return new TalkDSLTask(RunCatchAsync(InnerTask, errorBlock, childCts.Token), childCts);
    }

    private static async Task<object?> RunCatchAsync(Task<object?> antecedent, object? errorBlock, CancellationToken ct)
    {
        try
        {
            return await antecedent.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            var next = TalkDSLRuntime.CallBlock(errorBlock, UnwrapError(ex));
            if (next is TalkDSLTask nested)
                return await nested.InnerTask.WaitAsync(ct).ConfigureAwait(false);
            return next;
        }
    }

    public TalkDSLTask Finally(object? cleanupBlock)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        return new TalkDSLTask(RunFinallyAsync(InnerTask, cleanupBlock, childCts.Token), childCts);
    }

    private static async Task<object?> RunFinallyAsync(Task<object?> antecedent, object? cleanupBlock, CancellationToken ct)
    {
        try
        {
            return await antecedent.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _ = TalkDSLRuntime.CallBlock(cleanupBlock);
        }
    }

    public void Cancel()
    {
        try { Cts.Cancel(); } catch (ObjectDisposedException) { }
    }

    public object? Await()
    {
        try { return InnerTask.GetAwaiter().GetResult(); }
        catch (TalkDSLTaskException ex) { throw new InvalidOperationException(ex.Message, ex); }
    }

    public static object? UnwrapError(Exception ex)
    {
        var cur = ex is AggregateException agg && agg.InnerExceptions.Count == 1 ? agg.InnerExceptions[0] : ex;
        return cur is TalkDSLTaskException ste ? (ste.ErrorValue ?? ste.Message) : cur.Message;
    }

    public override string ToString() => InnerTask.Status switch
    {
        TaskStatus.RanToCompletion => "a Task(resolved)",
        TaskStatus.Faulted => "a Task(rejected)",
        TaskStatus.Canceled => "a Task(cancelled)",
        _ => "a Task(pending)"
    };
}

public static class TalkDSLLauncher
{
    public static TalkDSLTask OpenUrl(object? urlObj)
    {
        var url = TalkDSLRuntime.AsString(urlObj);
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
            return TalkDSLTask.Rejected("Invalid URL: " + url);
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            return TalkDSLTask.Resolved(true);
        }
        catch (Exception ex)
        {
            return TalkDSLTask.Rejected(ex.Message);
        }
    }
}

public static class TalkDSLHttp
{
    private static readonly HttpClient SharedClient = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public static TalkDSLTask Get(object? urlObj)
    {
        var url = TalkDSLRuntime.AsString(urlObj);
        var cts = new CancellationTokenSource();
        return new TalkDSLTask(RunGetAsync(url, cts.Token), cts);
    }

    public static TalkDSLTask Post(object? urlObj, object? headers, object? bodyObj)
    {
        var url = TalkDSLRuntime.AsString(urlObj);
        var body = TalkDSLRuntime.AsString(bodyObj);
        var cts = new CancellationTokenSource();
        return new TalkDSLTask(RunPostAsync(url, headers, body, cts.Token), cts);
    }

    public static TalkDSLTask GetBytes(object? urlObj)
    {
        var url = TalkDSLRuntime.AsString(urlObj);
        var cts = new CancellationTokenSource();
        return new TalkDSLTask(RunGetBytesAsync(url, cts.Token), cts);
    }

    private static readonly HttpClient PostClient = new()
    {
        Timeout = TimeSpan.FromSeconds(90)
    };

    private static async Task<object?> RunPostAsync(string url, object? headers, string body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };
        if (headers is System.Collections.IDictionary dict)
        {
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                var name = entry.Key?.ToString() ?? "";
                if (name.StartsWith('#')) name = name[1..];
                if (name.Length == 0 || name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    continue;
                request.Headers.TryAddWithoutValidation(name, entry.Value?.ToString() ?? "");
            }
        }
        using var resp = await PostClient.SendAsync(request, ct).ConfigureAwait(false);
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new TalkDSLTaskException($"HTTP {(int)resp.StatusCode} {text}");
        return text;
    }

    private static async Task<object?> RunGetAsync(string url, CancellationToken ct)
    {
        using var resp = await SharedClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new TalkDSLTaskException($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase} ({url})");
        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private static async Task<object?> RunGetBytesAsync(string url, CancellationToken ct)
    {
        using var resp = await SharedClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new TalkDSLTaskException($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase} ({url})");
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return Convert.ToBase64String(bytes);
    }
}

public enum TalkDSLCmdKind { None, OfMsg, Delay, Batch, Cancel, RunTask, RunBlock, Animate, Swipe }

public sealed class TalkDSLCmd
{
    public static readonly TalkDSLCmd None = new(TalkDSLCmdKind.None);

    public TalkDSLCmdKind Kind { get; }
    public object? Message { get; }
    public int DelayMs { get; }
    public string? Key { get; }
    public IReadOnlyList<TalkDSLCmd> Commands { get; }
    public TalkDSLTask? Task { get; }
    public object? WorkBlock { get; }
    public object? OnSuccess { get; }
    public object? OnError { get; }

    private TalkDSLCmd(
        TalkDSLCmdKind kind,
        object? message = null,
        int delayMs = 0,
        string? key = null,
        IReadOnlyList<TalkDSLCmd>? commands = null,
        TalkDSLTask? task = null,
        object? workBlock = null,
        object? onSuccess = null,
        object? onError = null)
    {
        Kind = kind;
        Message = message;
        DelayMs = delayMs;
        Key = key;
        Commands = commands ?? Array.Empty<TalkDSLCmd>();
        Task = task;
        WorkBlock = workBlock;
        OnSuccess = onSuccess;
        OnError = onError;
    }

    public static TalkDSLCmd OfMsg(object? msg) => new(TalkDSLCmdKind.OfMsg, message: msg);

    public static TalkDSLCmd Delay(object? ms, object? msg, object? key = null)
        => new(TalkDSLCmdKind.Delay, message: msg, delayMs: Math.Max(0, TalkDSLRuntime.Int(ms)), key: key is null ? null : TalkDSLRuntime.KeyString(key));

    public static TalkDSLCmd Batch(object? items)
    {
        var list = TalkDSLRuntime.CoerceList(items).OfType<TalkDSLCmd>().Where(c => c.Kind != TalkDSLCmdKind.None).ToList();
        return list.Count == 0 ? None : new TalkDSLCmd(TalkDSLCmdKind.Batch, commands: list);
    }

    public static TalkDSLCmd Cancel(object? key)
        => new(TalkDSLCmdKind.Cancel, key: TalkDSLRuntime.KeyString(key));

    /// <summary>Host chrome animation by key (Live Avalonia); no-op on hosts without AnimateKeyHandler.</summary>
    public static TalkDSLCmd Animate(object? animationKey)
        => new(TalkDSLCmdKind.Animate, key: TalkDSLRuntime.KeyString(animationKey));

    /// <summary>Host chrome: swipe keyed carousel to Position (same path as a finger swipe).</summary>
    public static TalkDSLCmd Swipe(object? animationKey, object? position)
        => new(TalkDSLCmdKind.Swipe, key: TalkDSLRuntime.KeyString(animationKey), message: position);

    public static TalkDSLCmd FromTask(TalkDSLTask task, string? key, object? onSuccess, object? onError)
        => new(TalkDSLCmdKind.RunTask, key: key, task: task, onSuccess: onSuccess, onError: onError);

    public static TalkDSLCmd Run(object? workBlock, object? onSuccess, object? onError, object? key = null)
        => new(TalkDSLCmdKind.RunBlock, key: key is null ? null : TalkDSLRuntime.KeyString(key), workBlock: workBlock, onSuccess: onSuccess, onError: onError);

    public override string ToString() => Kind switch
    {
        TalkDSLCmdKind.None => "Cmd none",
        TalkDSLCmdKind.OfMsg => $"Cmd ofMsg: {TalkDSLRuntime.FormatValue(Message)}",
        TalkDSLCmdKind.Delay => $"Cmd delay: {DelayMs}",
        TalkDSLCmdKind.Batch => $"Cmd batch: ({Commands.Count})",
        TalkDSLCmdKind.Cancel => $"Cmd cancel: #{Key}",
        TalkDSLCmdKind.RunTask => Key is null ? "Cmd task" : $"Cmd task(#{Key})",
        TalkDSLCmdKind.RunBlock => Key is null ? "Cmd run" : $"Cmd run(#{Key})",
        TalkDSLCmdKind.Animate => $"Cmd animate: #{Key}",
        TalkDSLCmdKind.Swipe => $"Cmd swipe: #{Key} to: {TalkDSLRuntime.FormatValue(Message)}",
        _ => "Cmd"
    };
}

public enum TalkDSLSubKind { None, Batch, Every }

public sealed class TalkDSLSub
{
    public static readonly TalkDSLSub None = new(TalkDSLSubKind.None);

    public TalkDSLSubKind Kind { get; }
    public string Key { get; }
    public int IntervalMs { get; }
    public object? Message { get; }
    public IReadOnlyList<TalkDSLSub> Subscriptions { get; }

    private TalkDSLSub(
        TalkDSLSubKind kind,
        string key = "",
        int intervalMs = 0,
        object? message = null,
        IReadOnlyList<TalkDSLSub>? subscriptions = null)
    {
        Kind = kind;
        Key = key;
        IntervalMs = intervalMs;
        Message = message;
        Subscriptions = subscriptions ?? Array.Empty<TalkDSLSub>();
    }

    public static TalkDSLSub Every(object? key, object? ms, object? msg)
    {
        var k = TalkDSLRuntime.KeyString(key);
        if (string.IsNullOrWhiteSpace(k)) k = "__sub_every";
        return new TalkDSLSub(TalkDSLSubKind.Every, key: k, intervalMs: Math.Max(10, TalkDSLRuntime.Int(ms)), message: msg);
    }

    public static TalkDSLSub Batch(object? items)
    {
        var list = TalkDSLRuntime.CoerceList(items).OfType<TalkDSLSub>().Where(s => s.Kind != TalkDSLSubKind.None).ToList();
        return list.Count == 0 ? None : new TalkDSLSub(TalkDSLSubKind.Batch, subscriptions: list);
    }

    public Dictionary<string, TalkDSLSub> FlattenByKey()
    {
        var acc = new Dictionary<string, TalkDSLSub>(StringComparer.Ordinal);
        Collect(this, acc);
        return acc;
    }

    private static void Collect(TalkDSLSub sub, Dictionary<string, TalkDSLSub> acc)
    {
        switch (sub.Kind)
        {
            case TalkDSLSubKind.Every:
                acc[sub.Key] = sub;
                break;
            case TalkDSLSubKind.Batch:
                foreach (var child in sub.Subscriptions)
                    Collect(child, acc);
                break;
        }
    }

    public override string ToString() => Kind switch
    {
        TalkDSLSubKind.None => "Sub none",
        TalkDSLSubKind.Batch => $"Sub batch: ({Subscriptions.Count})",
        TalkDSLSubKind.Every => $"Sub key: #{Key} every: {IntervalMs} dispatch: {TalkDSLRuntime.FormatValue(Message)}",
        _ => "Sub"
    };
}

public sealed record TalkDSLTransition(object? Model, TalkDSLCmd Cmd)
{
    public static (object? Model, TalkDSLCmd Cmd) Unwrap(object? value)
        => value is TalkDSLTransition t ? (t.Model, t.Cmd) : (value, TalkDSLCmd.None);
}

public sealed class TalkDSLCmdRunner : IDisposable
{
    private sealed record ActiveSubEntry(int IntervalMs, string MessageSignature, CancellationTokenSource Cts);

    private readonly Action<object?> _dispatch;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveSubEntry> _activeSubs = new(StringComparer.Ordinal);
    private readonly object _subLock = new();
    private int _inFlight;
    private volatile bool _disposed;

    public TalkDSLCmdRunner(Action<object?> dispatch) => _dispatch = dispatch;

    /// <summary>Optional host hook for <see cref="TalkDSLCmdKind.Animate"/> (Live Avalonia / desktop chrome).</summary>
    public Action<string>? AnimateKeyHandler { get; set; }

    /// <summary>Optional host hook for <see cref="TalkDSLCmdKind.Swipe"/> — (animationKey, position).</summary>
    public Action<string, int>? SwipeHandler { get; set; }

    public int InFlightCount => Volatile.Read(ref _inFlight);

    public int ActiveSubscriptionCount
    {
        get
        {
            lock (_subLock)
                return _activeSubs.Count;
        }
    }

    public event Action? StateChanged;

    public void Execute(TalkDSLCmd cmd)
    {
        if (_disposed || cmd.Kind == TalkDSLCmdKind.None) return;

        switch (cmd.Kind)
        {
            case TalkDSLCmdKind.OfMsg:
                _dispatch(cmd.Message);
                break;

            case TalkDSLCmdKind.Batch:
                foreach (var child in cmd.Commands)
                    Execute(child);
                break;

            case TalkDSLCmdKind.Animate:
                // Desktop/native hosts may wire AnimateKeyHandler; default is a safe no-op.
                if (!string.IsNullOrEmpty(cmd.Key))
                    AnimateKeyHandler?.Invoke(cmd.Key);
                break;

            case TalkDSLCmdKind.Swipe:
                if (!string.IsNullOrEmpty(cmd.Key) && SwipeHandler is not null)
                    SwipeHandler.Invoke(cmd.Key, TalkDSLRuntime.Int(cmd.Message));
                break;

            case TalkDSLCmdKind.Cancel:
                if (!string.IsNullOrEmpty(cmd.Key) && _active.TryRemove(cmd.Key, out var existing))
                {
                    try { existing.Cancel(); } catch (ObjectDisposedException) { }
                    try { existing.Dispose(); } catch (ObjectDisposedException) { }
                    StateChanged?.Invoke();
                }
                break;

            case TalkDSLCmdKind.Delay:
            {
                var cts = Register(cmd.Key, out var trackKey);
                var ct = cts.Token;
                Interlocked.Increment(ref _inFlight);
                StateChanged?.Invoke();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(cmd.DelayMs, ct).ConfigureAwait(false);
                        if (!ct.IsCancellationRequested && !_disposed)
                            _dispatch(cmd.Message);
                    }
                    catch (OperationCanceledException) { }
                    finally
                    {
                        Interlocked.Decrement(ref _inFlight);
                        Release(trackKey, cts);
                    }
                }, ct);
                break;
            }

            case TalkDSLCmdKind.RunBlock when cmd.WorkBlock is not null:
            {
                var cts = Register(cmd.Key, out var trackKey);
                var ct = cts.Token;
                Interlocked.Increment(ref _inFlight);
                StateChanged?.Invoke();
                _ = Task.Run(() =>
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        var val = TalkDSLRuntime.CallBlock(cmd.WorkBlock);
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnSuccess is not null)
                        {
                            var msg = TalkDSLRuntime.CallBlock(cmd.OnSuccess, val);
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnError is not null)
                        {
                            var msg = TalkDSLRuntime.CallBlock(cmd.OnError, TalkDSLTask.UnwrapError(ex));
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    finally
                    {
                        Interlocked.Decrement(ref _inFlight);
                        Release(trackKey, cts);
                    }
                });
                break;
            }

            case TalkDSLCmdKind.RunTask when cmd.Task is not null:
            {
                var task = cmd.Task;
                var cts = Register(cmd.Key, out var trackKey);
                var ct = cts.Token;
                var reg = ct.Register(() => task.Cancel());
                Interlocked.Increment(ref _inFlight);
                StateChanged?.Invoke();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var val = await task.InnerTask.WaitAsync(ct).ConfigureAwait(false);
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnSuccess is not null)
                        {
                            var msg = TalkDSLRuntime.CallBlock(cmd.OnSuccess, val);
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnError is not null)
                        {
                            var msg = TalkDSLRuntime.CallBlock(cmd.OnError, TalkDSLTask.UnwrapError(ex));
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    finally
                    {
                        reg.Dispose();
                        Interlocked.Decrement(ref _inFlight);
                        Release(trackKey, cts);
                    }
                });
                break;
            }
        }
    }

    public void ReconcileSubscriptions(object? rawSub)
    {
        if (_disposed) return;

        var sub = rawSub as TalkDSLSub ?? TalkDSLSub.None;
        var desired = sub.FlattenByKey();
        bool changed = false;

        lock (_subLock)
        {
            if (_disposed) return;

            var toRemove = _activeSubs.Keys.Where(k => !desired.ContainsKey(k)).ToList();
            foreach (var key in toRemove)
            {
                if (_activeSubs.Remove(key, out var removed))
                {
                    try { removed.Cts.Cancel(); } catch (ObjectDisposedException) { }
                    try { removed.Cts.Dispose(); } catch (ObjectDisposedException) { }
                    changed = true;
                }
            }

            foreach (var (key, spec) in desired)
            {
                var sig = TalkDSLRuntime.FormatValue(spec.Message);
                if (_activeSubs.TryGetValue(key, out var existing))
                {
                    if (existing.IntervalMs == spec.IntervalMs && string.Equals(existing.MessageSignature, sig, StringComparison.Ordinal))
                        continue;

                    try { existing.Cts.Cancel(); } catch (ObjectDisposedException) { }
                    try { existing.Cts.Dispose(); } catch (ObjectDisposedException) { }
                    _activeSubs.Remove(key);
                }

                var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
                _activeSubs[key] = new ActiveSubEntry(spec.IntervalMs, sig, cts);
                StartEverySubscription(spec, cts.Token);
                changed = true;
            }
        }

        if (changed)
            StateChanged?.Invoke();
    }

    private void StartEverySubscription(TalkDSLSub spec, CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(spec.IntervalMs));
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    if (ct.IsCancellationRequested || _disposed) break;
                    _dispatch(spec.Message);
                }
            }
            catch (OperationCanceledException) { }
        }, ct);
    }

    private CancellationTokenSource Register(string? key, out string trackKey)
    {
        trackKey = string.IsNullOrEmpty(key) ? $"__anon_{Guid.NewGuid():N}" : key;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        if (!string.IsNullOrEmpty(key) && _active.TryGetValue(key, out var prev))
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
        }
        _active[trackKey] = cts;
        return cts;
    }

    private void Release(string trackKey, CancellationTokenSource cts)
    {
        if (_active.TryGetValue(trackKey, out var cur) && ReferenceEquals(cur, cts))
            _active.TryRemove(trackKey, out _);
        try { cts.Dispose(); } catch (ObjectDisposedException) { }
        StateChanged?.Invoke();
    }

    public void CancelAll()
    {
        foreach (var kv in _active.ToArray())
        {
            if (_active.TryRemove(kv.Key, out var cts))
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                try { cts.Dispose(); } catch (ObjectDisposedException) { }
            }
        }
        lock (_subLock)
        {
            foreach (var entry in _activeSubs.Values)
            {
                try { entry.Cts.Cancel(); } catch (ObjectDisposedException) { }
                try { entry.Cts.Dispose(); } catch (ObjectDisposedException) { }
            }
            _activeSubs.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelAll();
        try { _lifetimeCts.Cancel(); } catch (ObjectDisposedException) { }
        try { _lifetimeCts.Dispose(); } catch (ObjectDisposedException) { }
    }
}

public sealed class TalkDSLOption
{
    public bool IsSome { get; }
    public object? Value { get; }
    public static readonly TalkDSLOption None = new(false, null);
    private TalkDSLOption(bool isSome, object? value) { IsSome = isSome; Value = value; }
    public static TalkDSLOption Some(object? value) => new(true, value);
    public static TalkDSLOption OfNullable(object? value) => value is null ? None : Some(value);
    public override string ToString() => IsSome ? $"Some({TalkDSLRuntime.AsString(Value)})" : "None";
}

public sealed class TalkDSLResult
{
    public bool IsOk { get; }
    public object? Value { get; }
    public object? Error { get; }
    private TalkDSLResult(bool isOk, object? value, object? error) { IsOk = isOk; Value = value; Error = error; }
    public static TalkDSLResult Ok(object? value) => new(true, value, null);
    public static TalkDSLResult Fail(object? error) => new(false, null, error);
    public override string ToString() => IsOk ? $"Ok({TalkDSLRuntime.AsString(Value)})" : $"Error({TalkDSLRuntime.AsString(Error)})";
}

public class ComputationBuilder
{
    public virtual object? Yourself() => this;
    public virtual object? BindDo(object? m, object? fn) => TalkDSLRuntime.CallBlock(fn, m);
    public virtual object? Return(object? value) => value;
    public virtual object? ReturnFrom(object? m) => m;
    public virtual object? Zero() => null;
    public virtual object? Yield(object? value) => Return(value);
    public virtual object? YieldFrom(object? m) => ReturnFrom(m);
    public virtual object? CombineWith(object? first, object? secondBlock)
        => BindDo(first, (Func<object?, object?>)(_ => TalkDSLRuntime.CallBlock(secondBlock)));
    public virtual object? ForDo(object? collection, object? bodyBlock)
    {
        object? acc = Zero();
        foreach (var item in TalkDSLRuntime.CoerceList(collection))
        {
            var cur = item;
            acc = CombineWith(acc, (Func<object?>)(() => TalkDSLRuntime.CallBlock(bodyBlock, cur)));
        }
        return acc;
    }
    public virtual object? MergeWithDo(object? first, object? second, object? fn)
        => BindDo(first, (Func<object?, object?>)(a => BindDo(second, (Func<object?, object?>)(b => TalkDSLRuntime.CallBlock(fn, a, b)))));
}

public class OptionBuilder : ComputationBuilder
{
    public static readonly OptionBuilder Shared = new();
    public override object? BindDo(object? m, object? fn)
    {
        var opt = TalkDSLRuntime.CoerceOption(m);
        return opt.IsSome ? TalkDSLRuntime.CallBlock(fn, opt.Value) : TalkDSLOption.None;
    }
    public override object? Return(object? value) => TalkDSLOption.Some(value);
    public override object? ReturnFrom(object? m) => TalkDSLRuntime.CoerceOption(m);
    public override object? Zero() => TalkDSLOption.None;
    public override object? CombineWith(object? first, object? secondBlock)
    {
        var opt = TalkDSLRuntime.CoerceOption(first);
        return opt.IsSome ? opt : TalkDSLRuntime.CallBlock(secondBlock);
    }
    public override object? MergeWithDo(object? first, object? second, object? fn)
    {
        var o1 = TalkDSLRuntime.CoerceOption(first);
        var o2 = TalkDSLRuntime.CoerceOption(second);
        return o1.IsSome && o2.IsSome ? TalkDSLRuntime.CallBlock(fn, o1.Value, o2.Value) : TalkDSLOption.None;
    }
}

public class ResultBuilder : ComputationBuilder
{
    public static readonly ResultBuilder Shared = new();
    public override object? BindDo(object? m, object? fn)
    {
        var res = TalkDSLRuntime.CoerceResult(m);
        return res.IsOk ? TalkDSLRuntime.CallBlock(fn, res.Value) : res;
    }
    public override object? Return(object? value) => TalkDSLResult.Ok(value);
    public override object? ReturnFrom(object? m) => TalkDSLRuntime.CoerceResult(m);
    public override object? Zero() => TalkDSLResult.Ok(null);
    public override object? CombineWith(object? first, object? secondBlock)
        => first is TalkDSLResult r && !r.IsOk ? r : TalkDSLRuntime.CallBlock(secondBlock);
    public override object? MergeWithDo(object? first, object? second, object? fn)
    {
        var r1 = TalkDSLRuntime.CoerceResult(first);
        var r2 = TalkDSLRuntime.CoerceResult(second);
        if (!r1.IsOk) return r1;
        if (!r2.IsOk) return r2;
        return TalkDSLRuntime.CallBlock(fn, r1.Value, r2.Value);
    }
}

public class ListBuilder : ComputationBuilder
{
    public static readonly ListBuilder Shared = new();
    public override object? BindDo(object? m, object? fn) => TalkDSLRuntime.FlatMap(m, fn);
    public override object? Return(object? value) => new List<object?> { value };
    public override object? ReturnFrom(object? m) => TalkDSLRuntime.CoerceList(m);
    public override object? Zero() => new List<object?>();
    public override object? Yield(object? value) => new List<object?> { value };
    public override object? YieldFrom(object? m) => TalkDSLRuntime.CoerceList(m);
    public override object? CombineWith(object? first, object? secondBlock)
        => TalkDSLRuntime.ListConcat(first, TalkDSLRuntime.CallBlock(secondBlock));
    public override object? ForDo(object? collection, object? bodyBlock) => TalkDSLRuntime.FlatMap(collection, bodyBlock);
    public override object? MergeWithDo(object? first, object? second, object? fn)
    {
        var acc = new List<object?>();
        var list2 = TalkDSLRuntime.CoerceList(second);
        foreach (var a in TalkDSLRuntime.CoerceList(first))
        {
            foreach (var b in list2)
            {
                var mapped = TalkDSLRuntime.CallBlock(fn, a, b);
                if (mapped is IEnumerable<object?> seq && mapped is not string) acc.AddRange(seq);
                else if (mapped is not null) acc.Add(mapped);
            }
        }
        return acc;
    }
}

public class OfflineSyncEngine
{
    public string EndpointUrl { get; }
    public OfflineSyncEngine(string endpointUrl = "https://api.example.com") => EndpointUrl = endpointUrl;

    public string EnqueueRecord(object? entityId, object? payloadJson)
        => $"QUEUED[{TalkDSLRuntime.AsString(entityId)}] -> {EndpointUrl} ({TalkDSLRuntime.AsString(payloadJson)})";
}
""");
    }
}

internal sealed class CSharpMethodBodyTranspiler
{
    /// <summary>Owning class for a class-side (static) method: <c>self</c> sends become static calls.</summary>
    public string? ClassSideOwner { get; init; }

    private readonly SelectorMapper _mapper;
    private readonly bool _isDesktop;
    private readonly HashSet<string> _workspaceClasses;
    private readonly HashSet<string> _ivars;
    private readonly HashSet<string> _params;
    private readonly HashSet<string> _locals;
    private readonly Dictionary<string, int> _blockParamDepth = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _varTypes = new(StringComparer.Ordinal);
    private readonly NativeEmissionMode _mode;
    private readonly IReadOnlyList<string>? _releaseMessages;
    private int _tempCounter;

    public CSharpMethodBodyTranspiler(
        SelectorMapper mapper,
        bool isDesktop,
        HashSet<string> workspaceClasses,
        HashSet<string> ivars,
        HashSet<string> paramsSet,
        HashSet<string> localsSet,
        NativeEmissionMode mode = NativeEmissionMode.Existing,
        IReadOnlyList<string>? releaseMessages = null)
    {
        _mapper = mapper;
        _isDesktop = isDesktop;
        _workspaceClasses = workspaceClasses;
        _ivars = ivars;
        _params = paramsSet;
        _locals = new HashSet<string>(localsSet, StringComparer.Ordinal);
        _mode = mode;
        _releaseMessages = releaseMessages;
    }

    public List<string> Transpile(string body, IReadOnlyList<string> headerTemps)
    {
        var lines = new List<string>();
        var declared = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tmp in headerTemps)
        {
            if (declared.Add(tmp))
                lines.Add($"object? {CSharpCodegenHelpers.EscapeIdent(tmp)} = null;");
        }

        var cleaned = StripCommentsAndPragmas(body);
        cleaned = ExtractInlineTemporaries(cleaned, declared, lines);
        cleaned = ComputationExpressionDesugarer.Desugar(cleaned);

        var statements = SplitStatements(cleaned);
        if (statements.Count == 0)
        {
            if (!EmissionModeHelpers.IsPureNative(_mode))
                lines.Add("return null;");
            return lines;
        }

        bool endsWithReturn = false;
        for (int i = 0; i < statements.Count; i++)
        {
            var stmt = statements[i].Trim();
            if (string.IsNullOrEmpty(stmt)) continue;

            bool isLast = i == statements.Count - 1;
            var emitted = TranspileStatement(stmt, isLast, out bool returned);
            lines.AddRange(emitted);
            if (isLast) endsWithReturn = returned;
        }

        // Keep fallthrough / `^ nil` returns. PureNative must not strip a trailing `return null;`
        // that came from an explicit caret or from a needed synthetic fallthrough after early returns.
        if (!endsWithReturn)
            lines.Add("return null;");

        return lines;
    }

    private List<string> TranspileStatement(string stmt, bool isLast, out bool guaranteedReturn)
    {
        guaranteedReturn = false;

        if (stmt.StartsWith('^'))
        {
            guaranteedReturn = true;
            var expr = TranspileExpression(stmt[1..].Trim());
            return new List<string> { $"return {expr};" };
        }

        if (TryTranspileConditionalStatement(stmt, out var condLines))
            return condLines;

        var assignIdx = FindTopLevelAssign(stmt);
        if (assignIdx > 0)
        {
            var varName = stmt[..assignIdx].Trim();
            var rhsRaw = stmt[(assignIdx + 2)..].Trim();
            var rhsExpr = TranspileExpression(rhsRaw);

            TrackInferredType(varName, rhsRaw);

            var target = IsInstanceVar(varName)
                ? $"this.{CSharpCodegenHelpers.EscapeIdent(varName)}"
                : CSharpCodegenHelpers.EscapeIdent(varName);

            var res = new List<string> { $"{target} = {rhsExpr};" };
            if (isLast)
            {
                res.Add($"return {target};");
                guaranteedReturn = true;
            }
            return res;
        }

        var csExpr = TranspileExpression(stmt);
        if (isLast)
        {
            guaranteedReturn = true;
            return new List<string> { $"return {csExpr};" };
        }
        return new List<string> { $"_ = {csExpr};" };
    }

    private void TrackInferredType(string varName, string rhsRaw)
    {
        var m = Regex.Match(rhsRaw, @"^([A-Z][A-Za-z0-9_]*)\s+new$");
        if (m.Success)
            _varTypes[varName] = m.Groups[1].Value;
    }

    private bool IsBlockParam(string name)
        => _blockParamDepth.TryGetValue(name, out var d) && d > 0;

    private bool IsInstanceVar(string name)
        => _ivars.Contains(name) && !_locals.Contains(name) && !_params.Contains(name) && !IsBlockParam(name);

    private bool IsLocallyBound(string name)
        => _locals.Contains(name) || _params.Contains(name) || _ivars.Contains(name) || IsBlockParam(name);

    private bool TryTranspileConditionalStatement(string stmt, out List<string> lines)
    {
        lines = new List<string>();
        if (FindTopLevelAssign(stmt) > 0) return false;
        var kwParts = SplitKeywordMessage(stmt);
        if (kwParts is null) return false;

        var (receiverRaw, selector, argRaws) = kwParts.Value;
        if (selector is not ("ifTrue:" or "ifFalse:" or "ifTrue:ifFalse:"))
            return false;

        var condExpr = TranspileExpression(receiverRaw);

        if (selector == "ifTrue:" && IsBracketBlock(argRaws[0]))
        {
            lines.Add($"if (TalkDSLRuntime.Bool({condExpr}))");
            lines.Add("{");
            foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn: true))
                lines.Add("    " + inner);
            lines.Add("}");
            return true;
        }

        if (selector == "ifFalse:" && IsBracketBlock(argRaws[0]))
        {
            lines.Add($"if (!TalkDSLRuntime.Bool({condExpr}))");
            lines.Add("{");
            foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn: true))
                lines.Add("    " + inner);
            lines.Add("}");
            return true;
        }

        if (selector == "ifTrue:ifFalse:" && IsBracketBlock(argRaws[0]) && IsBracketBlock(argRaws[1]))
        {
            lines.Add($"if (TalkDSLRuntime.Bool({condExpr}))");
            lines.Add("{");
            foreach (var inner in TranspileBlockStatements(argRaws[0], allowNonLocalReturn: true))
                lines.Add("    " + inner);
            lines.Add("}");
            lines.Add("else");
            lines.Add("{");
            foreach (var inner in TranspileBlockStatements(argRaws[1], allowNonLocalReturn: true))
                lines.Add("    " + inner);
            lines.Add("}");
            return true;
        }

        return false;
    }

    private List<string> TranspileBlockStatements(string bracketedBlock, bool allowNonLocalReturn)
    {
        var inner = bracketedBlock[1..^1].Trim();
        var pipeIdx = FindBlockParamSeparator(inner);
        if (pipeIdx >= 0)
            inner = inner[(pipeIdx + 1)..].Trim();

        var result = new List<string>();
        var tempSet = new HashSet<string>(StringComparer.Ordinal);
        inner = ExtractInlineTemporaries(inner, tempSet, result);

        var stmts = SplitStatements(inner);
        for (int i = 0; i < stmts.Count; i++)
        {
            var s = stmts[i].Trim();
            if (string.IsNullOrEmpty(s)) continue;
            bool isLast = i == stmts.Count - 1;

            if (s.StartsWith('^'))
            {
                result.Add($"return {TranspileExpression(s[1..].Trim())};");
            }
            // A value block's last conditional must yield its branch value (expression form below).
            else if (!(isLast && !allowNonLocalReturn) && TryTranspileConditionalStatement(s, out var nested))
            {
                result.AddRange(nested);
            }
            else
            {
                var assignIdx = FindTopLevelAssign(s);
                if (assignIdx > 0)
                {
                    var v = s[..assignIdx].Trim();
                    var rhsRaw = s[(assignIdx + 2)..].Trim();
                    var r = TranspileExpression(rhsRaw);
                    TrackInferredType(v, rhsRaw);
                    var target = IsInstanceVar(v) ? $"this.{CSharpCodegenHelpers.EscapeIdent(v)}" : CSharpCodegenHelpers.EscapeIdent(v);
                    result.Add($"{target} = {r};");
                    if (!allowNonLocalReturn && isLast)
                        result.Add($"return {target};");
                }
                else
                {
                    var e = TranspileExpression(s);
                    if (!allowNonLocalReturn && isLast)
                        result.Add($"return {e};");
                    else
                        result.Add($"_ = {e};");
                }
            }
        }

        if (!allowNonLocalReturn && result.Count == 0)
            result.Add("return null;");

        return result;
    }

    private string TranspileExpression(string raw)
    {
        var expr = raw.Trim();
        if (string.IsNullOrEmpty(expr)) return "null";

        while (expr.StartsWith('(') && expr.EndsWith(')') && IsSingleBalancedGroup(expr, '(', ')'))
            expr = expr[1..^1].Trim();

        // Cascade (`receiver msg1; msg2; yourself`)
        var cascadeParts = SplitTopLevel(expr, ';');
        if (cascadeParts.Count > 1)
            return TranspileCascade(cascadeParts);

        // Dictionary literal `#{ ... }`
        if (expr.StartsWith("#{") && expr.EndsWith('}') && IsSingleBalancedGroup(expr[1..], '{', '}'))
            return $"TalkDSLRuntime.Dict({TranspileAssociationArgs(expr[2..^1])})";

        // Array literal `#( ... )`
        if (expr.StartsWith("#(") && expr.EndsWith(')') && IsSingleBalancedGroup(expr[1..], '(', ')'))
            return TranspileArrayLiteral(expr[2..^1]);

        // Block literal `[ ... ]`
        if (IsBracketBlock(expr))
            return TranspileBlockLiteral(expr);

        // String literal `'...'`
        if (IsSingleStringLiteral(expr))
            return CSharpCodegenHelpers.EscapeString(UnescapeSmalltalkString(expr[1..^1]));

        // Symbol literal `#foo`
        if (expr.StartsWith('#') && Regex.IsMatch(expr, @"^#[A-Za-z0-9_]+$"))
        {
            var symbol = expr[1..];
            if (EmissionModeHelpers.ShouldEmitReleaseMessages(_mode)
                && ReleaseMessageCatalog.Contains(_releaseMessages, symbol))
                return $"Msg.{ReleaseMessageCatalog.CSharpMember(symbol)}";
            return $"new TalkDSLSymbol({CSharpCodegenHelpers.EscapeString(symbol)})";
        }

        // Quoted symbol literal `#'api-key'`
        if (expr.Length > 3 && expr[0] == '#' && IsSingleStringLiteral(expr[1..]))
            return $"new TalkDSLSymbol({CSharpCodegenHelpers.EscapeString(UnescapeSmalltalkString(expr[2..^1]))})";

        // Numeric literal
        if (int.TryParse(expr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
            return intVal.ToString(CultureInfo.InvariantCulture);
        if (double.TryParse(expr, NumberStyles.Float, CultureInfo.InvariantCulture, out var dblVal))
            return dblVal.ToString(CultureInfo.InvariantCulture);

        // Primitive literals & identifiers
        if (expr == "nil") return "null";
        if (expr == "self") return ClassSideOwner ?? "this";
        if (expr == "super") return "base";
        if (expr is "true" or "false") return expr;

        if (Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            if (!IsLocallyBound(expr) && !_workspaceClasses.Contains(expr))
            {
                if (expr is "option" or "maybe") return "OptionBuilder.Shared";
                if (expr == "result") return "ResultBuilder.Shared";
                if (expr is "list" or "seq") return "ListBuilder.Shared";
            }
            return IsInstanceVar(expr) ? $"this.{CSharpCodegenHelpers.EscapeIdent(expr)}" : CSharpCodegenHelpers.EscapeIdent(expr);
        }

        // Keyword message (`receiver kw1: arg1 kw2: arg2`)
        var kw = SplitKeywordMessage(expr);
        if (kw is not null)
        {
            var (recvRaw, selector, argRaws) = kw.Value;
            return TranspileKeywordSend(recvRaw, selector, argRaws);
        }

        // Binary message (`left op right`)
        var bin = SplitTopLevelBinaryOp(expr);
        if (bin is not null)
        {
            var (leftRaw, op, rightRaw) = bin.Value;
            var left = TranspileExpression(leftRaw);
            var right = TranspileExpression(rightRaw);
            return op switch
            {
                "," => $"TalkDSLRuntime.Concat({left}, {right})",
                "+" => $"TalkDSLRuntime.Add({left}, {right})",
                "-" => $"TalkDSLRuntime.Sub({left}, {right})",
                "*" => $"TalkDSLRuntime.Mul({left}, {right})",
                "//" => $"TalkDSLRuntime.IntDiv({left}, {right})",
                "\\\\" or "%" => $"TalkDSLRuntime.Mod({left}, {right})",
                "/" => $"TalkDSLRuntime.Div({left}, {right})",
                "==" or "=" => $"TalkDSLRuntime.Eq({left}, {right})",
                "~=" or "!=" => $"!TalkDSLRuntime.Eq({left}, {right})",
                "<" => $"TalkDSLRuntime.Lt({left}, {right})",
                ">" => $"TalkDSLRuntime.Gt({left}, {right})",
                "<=" => $"TalkDSLRuntime.Le({left}, {right})",
                ">=" => $"TalkDSLRuntime.Ge({left}, {right})",
                _ => $"TalkDSLRuntime.Eq({left}, {right})"
            };
        }

        // Unary message chain (`receiver msg1 msg2 ...`)
        var tokens = TokenizeTopLevel(expr);
        if (tokens.Count >= 2)
        {
            var current = TranspileExpression(tokens[0]);
            var currentRaw = tokens[0];
            for (int i = 1; i < tokens.Count; i++)
            {
                current = TranspileUnarySend(currentRaw, current, tokens[i]);
                currentRaw = "";
            }
            return current;
        }

        return CSharpCodegenHelpers.EscapeIdent(expr);
    }

    private string TranspileCascade(List<string> parts)
    {
        var first = parts[0].Trim();
        var (recvRaw, firstMsg) = SplitCascadeReceiverAndFirstMessage(first);
        var recvCs = TranspileExpression(recvRaw);
        var widgetCascade = IsWidgetNewReceiver(recvRaw);
        var tmp = $"_r{++_tempCounter}";

        var stmts = new List<string> { $"object? {tmp} = {recvCs};" };

        void EmitCascadeMsg(string msg, bool isLast)
        {
            var m = msg.Trim();
            if (m == "yourself")
            {
                if (isLast) stmts.Add($"return {tmp};");
                return;
            }

            string call;
            var kw = SplitKeywordMessage($"{tmp} {m}");
            if (kw is not null)
            {
                call = TranspileKeywordSend(tmp, kw.Value.Selector, kw.Value.Args, receiverAlreadyTranspiled: true, forceWidgetProps: widgetCascade);
            }
            else
            {
                call = TranspileUnarySend("", tmp, m);
            }

            stmts.Add(isLast ? $"return {call};" : $"_ = {call};");
        }

        if (!string.IsNullOrWhiteSpace(firstMsg))
            EmitCascadeMsg(firstMsg, isLast: false);

        for (int i = 1; i < parts.Count; i++)
            EmitCascadeMsg(parts[i], isLast: i == parts.Count - 1);

        return $"((Func<object?>)(() => {{ {string.Join(" ", stmts)} }}))()";
    }

    private static (string Receiver, string FirstMessage) SplitCascadeReceiverAndFirstMessage(string firstSegment)
    {
        var kw = SplitKeywordMessage(firstSegment);
        if (kw is not null)
        {
            var recv = kw.Value.Receiver;
            var rest = firstSegment[recv.Length..].Trim();
            return (recv, rest);
        }

        var tokens = TokenizeTopLevel(firstSegment);
        if (tokens.Count >= 2)
        {
            if (tokens.Count == 2 && tokens[1] == "new")
                return (firstSegment, "");
            var recv = string.Join(" ", tokens.Take(tokens.Count - 1));
            return (recv, tokens[^1]);
        }

        return (firstSegment, "");
    }

    private string TranspileUnarySend(string rawReceiver, string csReceiver, string selector)
    {
        if (selector == "yourself")
            return csReceiver;

        if (selector == "new")
        {
            if (BuiltInClassCatalog.IsWidgetClass(rawReceiver))
                return $"new TalkDSLWidget({CSharpCodegenHelpers.EscapeString(rawReceiver)})";
            if (!string.IsNullOrEmpty(rawReceiver) && char.IsUpper(rawReceiver[0]))
                return $"new {rawReceiver}()";
        }

        if (rawReceiver == "Option" && selector == "none")
            return "TalkDSLOption.None";
        if (rawReceiver == "Cmd" && selector == "none")
            return "TalkDSLCmd.None";
        if (rawReceiver == "Sub" && selector == "none")
            return "TalkDSLSub.None";

        if (selector == "size") return $"TalkDSLRuntime.Size({csReceiver})";
        if (selector == "asString") return $"TalkDSLRuntime.AsString({csReceiver})";
        if (selector == "asCurrency") return $"TalkDSLRuntime.AsCurrency({csReceiver})";
        if (selector == "not") return $"TalkDSLRuntime.Not({csReceiver})";
        if (selector == "isEmpty") return $"TalkDSLRuntime.IsEmpty({csReceiver})";
        if (selector == "isNil") return $"({csReceiver} is null)";
        if (selector == "notNil") return $"({csReceiver} is not null)";
        if (selector == "notEmpty") return $"(!TalkDSLRuntime.IsEmpty({csReceiver}))";
        if (selector is "rounded" or "truncated" or "floor" or "ceiling" or "abs" or "negated" or "sqrt")
            return $"TalkDSLRuntime.NumUnary({csReceiver}, \"{selector}\")";
        if (selector == "asUppercase") return $"TalkDSLRuntime.AsString({csReceiver}).ToUpperInvariant()";
        if (selector is "trim" or "trimmed") return $"TalkDSLRuntime.AsString({csReceiver}).Trim()";
        if (selector == "jsonEscape") return $"TalkDSLRuntime.JsonEscape({csReceiver})";
        if (selector == "localShortTime") return $"TalkDSLRuntime.LocalShortTime({csReceiver})";
        if (selector == "mauiDefaultDevicePlatform") return "TalkDSLRuntime.MauiDefaultDevicePlatform()";
        if (selector == "headingDateString") return $"TalkDSLRuntime.HeadingDateString({csReceiver})";
        if (selector == "nowUniversalSortableString") return $"TalkDSLRuntime.NowUniversalSortableString({csReceiver})";
        if (selector == "todayDateString") return $"TalkDSLRuntime.TodayDateString({csReceiver})";
        if (selector == "tryParseFloat") return $"TalkDSLRuntime.TryParseFloat({csReceiver})";
        if (selector == "searchMauiProperties") return $"TalkDSLRuntime.SearchMauiProperties({csReceiver})";
        if (selector == "asFixed1") return $"TalkDSLRuntime.AsFixed1({csReceiver})";
        if (selector == "asFixed2") return $"TalkDSLRuntime.AsFixed2({csReceiver})";
        if (selector == "asFixed4") return $"TalkDSLRuntime.AsFixed4({csReceiver})";
        if (selector == "asScientific7") return $"TalkDSLRuntime.AsScientific7({csReceiver})";
        if (selector == "asGrouped0") return $"TalkDSLRuntime.AsGrouped0({csReceiver})";
        if (selector == "asTimeSpanC") return $"TalkDSLRuntime.AsTimeSpanC({csReceiver})";
        if (selector == "asCheckInTime") return $"TalkDSLRuntime.AsCheckInTime({csReceiver})";
        if (selector == "asServiceIcon") return $"TalkDSLRuntime.AsServiceIcon({csReceiver})";
        if (selector == "asIntToBool") return $"TalkDSLRuntime.AsIntToBool({csReceiver})";
        if (selector == "asHex2") return $"TalkDSLRuntime.AsHex2({csReceiver})";
        if (selector == "hslHue") return $"TalkDSLRuntime.HslHue({csReceiver})";
        if (selector == "hslSaturation") return $"TalkDSLRuntime.HslSaturation({csReceiver})";
        if (selector == "hslLuminosity") return $"TalkDSLRuntime.HslLuminosity({csReceiver})";
        if (selector == "rgbRed") return $"TalkDSLRuntime.RgbRed({csReceiver})";
        if (selector == "rgbGreen") return $"TalkDSLRuntime.RgbGreen({csReceiver})";
        if (selector == "rgbBlue") return $"TalkDSLRuntime.RgbBlue({csReceiver})";
        if (selector == "nearestColorName") return $"TalkDSLRuntime.NearestColorName({csReceiver})";
        if (selector == "asPercent0") return $"TalkDSLRuntime.AsPercent0({csReceiver})";
        if (selector == "mauiAnimals") return "TalkDSLRuntime.MauiAnimals()";
        if (selector == "mauiNamedColors") return "TalkDSLRuntime.MauiNamedColors()";
        if (selector == "mauiNamedColorCatalog") return "TalkDSLRuntime.MauiNamedColorCatalog()";
        if (selector == "currentUiCultureNativeName") return $"TalkDSLRuntime.CurrentUiCultureNativeName({csReceiver})";
        if (selector == "currentUiLanguage") return $"TalkDSLRuntime.CurrentUiLanguage({csReceiver})";
        if (selector == "currentPlatform") return $"TalkDSLRuntime.CurrentPlatform({csReceiver})";
        if (selector == "currentIdiom") return $"TalkDSLRuntime.CurrentIdiom({csReceiver})";
        if (selector == "nowDateTimeDisplay") return $"TalkDSLRuntime.NowDateTimeDisplay({csReceiver})";
        if (selector == "nowDateTimeTicks") return $"TalkDSLRuntime.NowDateTimeTicks({csReceiver})";
        if (selector == "nowUnixSeconds") return $"TalkDSLRuntime.NowUnixSeconds({csReceiver})";
        if (selector == "parseJson") return $"TalkDSLRuntime.ParseJson({csReceiver})";
        if (selector == "isNullOrEmpty") return $"string.IsNullOrEmpty(({csReceiver})?.ToString())";
        if (selector == "isNullOrWhiteSpace") return $"string.IsNullOrWhiteSpace(({csReceiver})?.ToString())";
        if (selector == "nowMonthName") return $"TalkDSLRuntime.NowMonthName({csReceiver})";
        if (selector == "nowLongDate") return $"TalkDSLRuntime.NowLongDate({csReceiver})";
        if (selector == "mauiTabbedNamedColors") return "TalkDSLRuntime.MauiTabbedNamedColors()";
        if (selector == "asInteger") return $"TalkDSLRuntime.Int({csReceiver})";
        if (selector == "asNumber") return $"TalkDSLRuntime.Double({csReceiver})";
        if (selector == "bugTimerNextSecond") return $"TalkDSLRuntime.BugTimerNextSecond({csReceiver})";
        if (selector == "value") return $"TalkDSLRuntime.CallBlock({csReceiver})";
        if (selector == "cancel") return $"TalkDSLRuntime.TaskCancel({csReceiver})";
        if (selector == "await") return $"TalkDSLRuntime.TaskAwait({csReceiver})";
        if (selector == "isSome") return $"TalkDSLRuntime.IsSome({csReceiver})";
        if (selector == "isNone") return $"TalkDSLRuntime.IsNone({csReceiver})";
        if (selector == "isOk") return $"TalkDSLRuntime.IsOk({csReceiver})";
        if (selector == "isError") return $"TalkDSLRuntime.IsError({csReceiver})";
        if (selector == "error") return $"TalkDSLRuntime.ErrorValue({csReceiver})";
        if (selector == "zero" && rawReceiver != "super") return $"TalkDSLRuntime.MonadZero({csReceiver})";
        if (CSharpCodegenHelpers.WidgetFlagSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetFlag(selector) || WidgetPropertyMethods.IsFlag(selector))
            return $"TalkDSLRuntime.WidgetFlag({csReceiver}, {CSharpCodegenHelpers.EscapeString(selector)})";

        if (rawReceiver == "Screen")
        {
            return selector switch
            {
                "width" => "TalkDSLRuntime.ScreenWidth()",
                "height" => "TalkDSLRuntime.ScreenHeight()",
                "orientation" => "TalkDSLRuntime.ScreenOrientation()",
                "sizeClass" => "TalkDSLRuntime.ScreenSizeClass()",
                "platform" => "TalkDSLRuntime.ScreenPlatform()",
                _ => "null"
            };
        }

        if (rawReceiver == "Transcript" && selector == "cr")
            return "((Func<object?>)(() => { Console.WriteLine(); return null; }))()";

        if (selector is "halt" or "inspect")
            return csReceiver;

        var mappedName = CSharpCodegenHelpers.EscapeIdent(CSharpCodegenHelpers.ToPascalCase(selector));
        var target = _varTypes.TryGetValue(rawReceiver, out var knownType)
            ? $"(({knownType}){csReceiver}!)"
            : csReceiver;

        return $"{target}.{mappedName}()";
    }

    private static bool IsWidgetNewReceiver(string recvRaw)
    {
        var tokens = recvRaw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length >= 2
            && tokens[^1] == "new"
            && BuiltInClassCatalog.IsWidgetClass(tokens[0]);
    }

    private string TranspileKeywordSend(string recvRaw, string selector, List<string> argRaws, bool receiverAlreadyTranspiled = false, bool forceWidgetProps = false)
    {
        var recvTrim = recvRaw.Trim();
        var recvCs = receiverAlreadyTranspiled ? recvTrim : TranspileExpression(recvTrim);

        // Pattern matching (`msg match: #{ ... }`)
        if (selector == "match:" && argRaws.Count == 1)
        {
            var argTrim = argRaws[0].Trim();
            if (argTrim.StartsWith("#{") && argTrim.EndsWith('}'))
            {
                var assoc = TranspileAssociationArgs(argTrim[2..^1]);
                return string.IsNullOrEmpty(assoc)
                    ? $"TalkDSLRuntime.Match({recvCs})"
                    : $"TalkDSLRuntime.Match({recvCs}, {assoc})";
            }
        }

        var csArgs = argRaws.Select(TranspileExpression).ToList();

        // MAUI GridItemsLayout Span — chunk flat items into row groups.
        if (selector == "inGroupsOf:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.InGroupsOf({recvCs}, {csArgs[0]})";

        if (forceWidgetProps
            && csArgs.Count == 1
            && (CSharpCodegenHelpers.WidgetPropSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetProp(selector) || WidgetPropertyMethods.IsProp(selector))
            && recvTrim is not "self" and not "super")
            return $"TalkDSLRuntime.WidgetProp({recvCs}, {CSharpCodegenHelpers.EscapeString(selector.TrimEnd(':'))}, {csArgs[0]})";

        // Built-in Option & Result constructors
        if (recvTrim == "Option" && selector == "some:" && csArgs.Count == 1)
            return $"TalkDSLOption.Some({csArgs[0]})";
        if (recvTrim == "Option" && selector == "ofNullable:" && csArgs.Count == 1)
            return $"TalkDSLOption.OfNullable({csArgs[0]})";
        if (recvTrim == "Result" && selector == "ok:" && csArgs.Count == 1)
            return $"TalkDSLResult.Ok({csArgs[0]})";
        if (recvTrim == "Result" && selector == "error:" && csArgs.Count == 1)
            return $"TalkDSLResult.Fail({csArgs[0]})";

        // Built-in Async Task, Http, and MVU Cmd constructors & combinators
        if (recvTrim == "Task" && selector == "run:" && csArgs.Count == 1)
            return $"TalkDSLTask.Run({csArgs[0]})";
        if (recvTrim == "Task" && selector == "delay:" && csArgs.Count == 1)
            return $"TalkDSLTask.Delay({csArgs[0]})";
        if (recvTrim == "Task" && selector == "resolved:" && csArgs.Count == 1)
            return $"TalkDSLTask.Resolved({csArgs[0]})";
        if (recvTrim == "Task" && selector == "rejected:" && csArgs.Count == 1)
            return $"TalkDSLTask.Rejected({csArgs[0]})";
        if (recvTrim == "Task" && selector == "all:" && csArgs.Count == 1)
            return $"TalkDSLTask.All({csArgs[0]})";
        if (recvTrim == "Launcher" && selector == "openUrl:" && csArgs.Count == 1)
            return $"TalkDSLLauncher.OpenUrl({csArgs[0]})";
        if (recvTrim == "Http" && selector == "get:" && csArgs.Count == 1)
            return $"TalkDSLHttp.Get({csArgs[0]})";
        if (recvTrim == "Http" && selector == "getBytes:" && csArgs.Count == 1)
            return $"TalkDSLHttp.GetBytes({csArgs[0]})";
        if (recvTrim == "Http" && selector == "post:headers:body:" && csArgs.Count == 3)
            return $"TalkDSLHttp.Post({csArgs[0]}, {csArgs[1]}, {csArgs[2]})";
        if (recvTrim == "Os" && selector == "env:" && csArgs.Count == 1)
            return $"(Environment.GetEnvironmentVariable(TalkDSLRuntime.AsString({csArgs[0]})) ?? \"\")";
        if (recvTrim == "Cmd" && selector is "ofMsg:" or "dispatch:" && csArgs.Count == 1)
            return $"TalkDSLCmd.OfMsg({csArgs[0]})";
        if (recvTrim == "Cmd" && selector is "delay:msg:" or "delay:dispatch:" && csArgs.Count == 2)
            return $"TalkDSLCmd.Delay({csArgs[0]}, {csArgs[1]})";
        if (recvTrim == "Cmd" && selector == "delay:key:msg:" && csArgs.Count == 3)
            return $"TalkDSLCmd.Delay({csArgs[0]}, {csArgs[2]}, {csArgs[1]})";
        if (recvTrim == "Cmd" && selector == "key:delay:dispatch:" && csArgs.Count == 3)
            return $"TalkDSLCmd.Delay({csArgs[1]}, {csArgs[2]}, {csArgs[0]})";
        if (recvTrim == "Cmd" && selector == "run:onSuccess:onError:" && csArgs.Count == 3)
            return $"TalkDSLCmd.Run({csArgs[0]}, {csArgs[1]}, {csArgs[2]})";
        if (recvTrim == "Cmd" && selector == "key:run:onSuccess:onError:" && csArgs.Count == 4)
            return $"TalkDSLCmd.Run({csArgs[1]}, {csArgs[2]}, {csArgs[3]}, {csArgs[0]})";
        if (recvTrim == "Cmd" && selector == "batch:" && csArgs.Count == 1)
            return $"TalkDSLCmd.Batch({csArgs[0]})";
        if (recvTrim == "Cmd" && selector == "cancel:" && csArgs.Count == 1)
            return $"TalkDSLCmd.Cancel({csArgs[0]})";
        if (recvTrim == "Cmd" && selector == "animate:" && csArgs.Count == 1)
            return $"TalkDSLCmd.Animate({csArgs[0]})";
        if (recvTrim == "Cmd" && selector == "swipe:to:" && csArgs.Count == 2)
            return $"TalkDSLCmd.Swipe({csArgs[0]}, {csArgs[1]})";
        if (recvTrim == "Sub" && selector == "batch:" && csArgs.Count == 1)
            return $"TalkDSLSub.Batch({csArgs[0]})";
        if (recvTrim == "Sub" && selector == "key:every:dispatch:" && csArgs.Count == 3)
            return $"TalkDSLSub.Every({csArgs[0]}, {csArgs[1]}, {csArgs[2]})";
        if (selector == "withCmd:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.WithCmd({recvCs}, {csArgs[0]})";
        if (selector == "then:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.TaskThen({recvCs}, {csArgs[0]})";
        if (selector == "catch:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.TaskCatch({recvCs}, {csArgs[0]})";
        if (selector == "finally:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.TaskFinally({recvCs}, {csArgs[0]})";
        if (selector == "toCmdOnSuccess:onError:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.TaskToCmd({recvCs}, null, {csArgs[0]}, {csArgs[1]})";
        if (selector == "toCmdKey:onSuccess:onError:" && csArgs.Count == 3)
            return $"TalkDSLRuntime.TaskToCmd({recvCs}, {csArgs[0]}, {csArgs[1]}, {csArgs[2]})";

        // Built-in collection & block messages
        if (selector == "at:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.At({recvCs}, {csArgs[0]})";
        if (selector == "at:putImmutable:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.AtPutImmutable({recvCs}, {csArgs[0]}, {csArgs[1]})";
        if (selector == "addImmutable:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.AddImmutable({recvCs}, {csArgs[0]})";
        if (selector == "removeAtImmutable:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.RemoveAtImmutable({recvCs}, {csArgs[0]})";
        if (selector == "doubleToIntRatio:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.DoubleToIntRatio({recvCs}, {csArgs[0]})";
        if (selector == "hexFromHsl:saturation:luminosity:" && csArgs.Count == 3)
            return $"TalkDSLRuntime.HexFromHsl({csArgs[0]}, {csArgs[1]}, {csArgs[2]})";
        if (selector == "hexFromRgb:green:blue:" && csArgs.Count == 3)
            return $"TalkDSLRuntime.HexFromRgb({csArgs[0]}, {csArgs[1]}, {csArgs[2]})";
        if (selector == "value:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.CallBlock({recvCs}, {csArgs[0]})";
        if (selector == "value:value:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.CallBlock({recvCs}, {csArgs[0]}, {csArgs[1]})";
        if (selector == "collect:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.Collect({recvCs}, {csArgs[0]})";
        if (selector == "select:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.Select({recvCs}, {csArgs[0]})";
        if (selector == "inject:into:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.InjectInto({recvCs}, {csArgs[0]}, {csArgs[1]})";
        if (selector == "flatMap:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.FlatMap({recvCs}, {csArgs[0]})";
        if (selector == "concat:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.ListConcat({recvCs}, {csArgs[0]})";

        // F#-style computation expression builder protocol
        if (recvTrim != "super")
        {
            if (selector == "bind:do:" && csArgs.Count == 2)
                return $"TalkDSLRuntime.MonadBind({recvCs}, {csArgs[0]}, {csArgs[1]})";
            if (selector == "return:" && csArgs.Count == 1)
                return $"TalkDSLRuntime.MonadReturn({recvCs}, {csArgs[0]})";
            if (selector == "returnFrom:" && csArgs.Count == 1)
                return $"TalkDSLRuntime.MonadReturnFrom({recvCs}, {csArgs[0]})";
            if (selector == "yield:" && csArgs.Count == 1)
                return $"TalkDSLRuntime.MonadYield({recvCs}, {csArgs[0]})";
            if (selector == "yieldFrom:" && csArgs.Count == 1)
                return $"TalkDSLRuntime.MonadYieldFrom({recvCs}, {csArgs[0]})";
            if (selector == "combine:with:" && csArgs.Count == 2)
                return $"TalkDSLRuntime.MonadCombine({recvCs}, {csArgs[0]}, {csArgs[1]})";
            if (selector == "for:do:" && csArgs.Count == 2)
                return $"TalkDSLRuntime.MonadFor({recvCs}, {csArgs[0]}, {csArgs[1]})";
            if (selector == "merge:with:do:" && csArgs.Count == 3)
                return $"TalkDSLRuntime.MonadMerge({recvCs}, {csArgs[0]}, {csArgs[1]}, {csArgs[2]})";
        }

        // Option / Result instance combinators
        if (selector == "defaultValue:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.DefaultValue({recvCs}, {csArgs[0]})";
        if (selector == "defaultWith:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.DefaultWith({recvCs}, {csArgs[0]})";
        if (selector == "map:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.Map({recvCs}, {csArgs[0]})";
        if (selector == "mapError:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.MapError({recvCs}, {csArgs[0]})";
        if (selector == "bind:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.Bind({recvCs}, {csArgs[0]})";
        if (selector == "filter:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.Filter({recvCs}, {csArgs[0]})";
        if (selector == "matchSome:none:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.MatchSomeNone({recvCs}, {csArgs[0]}, {csArgs[1]})";
        if (selector == "matchOk:error:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.MatchOkError({recvCs}, {csArgs[0]}, {csArgs[1]})";

        if (selector == "indexOf:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.IndexOf({recvCs}, {csArgs[0]})";
        if (selector == "copyFrom:to:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.CopyFromTo({recvCs}, {csArgs[0]}, {csArgs[1]})";
        if (selector == "beginsWith:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.BeginsWith({recvCs}, {csArgs[0]})";
        if (selector == "endsWith:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.EndsWith({recvCs}, {csArgs[0]})";
        if (selector == "includesSubstring:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.IncludesSubstring({recvCs}, {csArgs[0]})";
        if (selector == "or:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.Or({recvCs}, {csArgs[0]})";
        if (selector == "and:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.And({recvCs}, {csArgs[0]})";
        if (selector == "indexOfSubstring:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.IndexOfSubstring({recvCs}, {csArgs[0]})";
        if (selector == "jsonField:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.JsonField({recvCs}, {csArgs[0]})";

        // Widget container & property messages
        if (selector == "add:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.WidgetAdd({recvCs}, {csArgs[0]})";
        if (selector == "flyout:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.WidgetSetChild({recvCs}, 0, {csArgs[0]})";
        if (selector == "detail:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.WidgetSetChild({recvCs}, 1, {csArgs[0]})";
        if ((CSharpCodegenHelpers.WidgetPropSelectors.Contains(selector) || BuiltInClassCatalog.IsWidgetProp(selector) || WidgetPropertyMethods.IsProp(selector))
            && csArgs.Count == 1
            && recvTrim is not "self" and not "super")
            return $"TalkDSLRuntime.WidgetProp({recvCs}, {CSharpCodegenHelpers.EscapeString(selector.TrimEnd(':'))}, {csArgs[0]})";

        // Transcript
        if (recvTrim == "Transcript" && selector is "show:" or "showCr:" && csArgs.Count == 1)
            return $"((Func<object?>)(() => {{ Console.WriteLine(TalkDSLRuntime.AsString({csArgs[0]})); return null; }}))()";

        // Conditional expression form
        if (selector == "ifTrue:" && csArgs.Count == 1)
            return $"(TalkDSLRuntime.Bool({recvCs}) ? TalkDSLRuntime.CallBlock({csArgs[0]}) : null)";
        if (selector == "ifFalse:" && csArgs.Count == 1)
            return $"(!TalkDSLRuntime.Bool({recvCs}) ? TalkDSLRuntime.CallBlock({csArgs[0]}) : null)";
        if (selector == "ifTrue:ifFalse:" && csArgs.Count == 2)
            return $"(TalkDSLRuntime.Bool({recvCs}) ? TalkDSLRuntime.CallBlock({csArgs[0]}) : TalkDSLRuntime.CallBlock({csArgs[1]}))";
        if (selector == "ifFalse:ifTrue:" && csArgs.Count == 2)
            return $"(TalkDSLRuntime.Bool({recvCs}) ? TalkDSLRuntime.CallBlock({csArgs[1]}) : TalkDSLRuntime.CallBlock({csArgs[0]}))";
        if (selector == "ifNil:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.IfNil({recvCs}, {csArgs[0]})";
        if (selector == "ifNotNil:" && csArgs.Count == 1)
            return $"TalkDSLRuntime.IfNotNil({recvCs}, {csArgs[0]})";
        if (selector == "ifNil:ifNotNil:" && csArgs.Count == 2)
            return $"TalkDSLRuntime.IfNilIfNotNil({recvCs}, {csArgs[0]}, {csArgs[1]})";

        // SelectorMapper interop rules
        var receiverTypeHint = _varTypes.TryGetValue(recvTrim, out var inferred) ? inferred : recvTrim;
        var rule = _mapper.FindRule(receiverTypeHint, selector);
        var template = _isDesktop ? (rule?.CSharpDesktopTemplate ?? rule?.CSharpTemplate) : rule?.CSharpTemplate;
        if (rule is not null && !string.IsNullOrWhiteSpace(template))
        {
            var rendered = template;
            var typedRecv = _varTypes.TryGetValue(recvTrim, out var typeName) && !_isDesktop
                ? $"(({typeName}){recvCs}!)"
                : recvCs;
            rendered = rendered.Replace("{receiver}", typedRecv);
            for (int i = 0; i < csArgs.Count; i++)
            {
                var argCode = receiverTypeHint switch
                {
                    "PricingEngine" => $"TalkDSLRuntime.Double({csArgs[i]})",
                    "BiometricVault" => $"TalkDSLRuntime.AsString({csArgs[i]})",
                    _ => csArgs[i]
                };
                rendered = rendered.Replace($"{{{i}}}", argCode);
            }
            return rendered;
        }

        // Direct reflection-free canonical primitive fallbacks when no custom interop template overrides them.
        if (receiverTypeHint == "PricingEngine" && selector == "calculateTotalFor:taxRate:" && csArgs.Count == 2)
            return $"TalkDSLPrimitives.PricingCalculateTax(TalkDSLRuntime.Double({csArgs[0]}), TalkDSLRuntime.Double({csArgs[1]})).Value";
        if (receiverTypeHint == "BiometricVault" && selector == "sealSecret:withSeed:" && csArgs.Count == 2)
            return $"TalkDSLPrimitives.CryptoSealSecret(TalkDSLRuntime.AsString({csArgs[0]}), TalkDSLRuntime.AsString({csArgs[1]})).Value";
        if (receiverTypeHint == "OfflineSyncEngine" && selector == "enqueueId:payload:" && csArgs.Count == 2)
            return $"TalkDSLPrimitives.SyncEnqueueRecord(TalkDSLRuntime.AsString({csArgs[0]}), TalkDSLRuntime.AsString({csArgs[1]})).Value";

        // General C# method call (this, base, workspace class instances)
        var methodName = CSharpCodegenHelpers.EscapeIdent(CSharpCodegenHelpers.ToPascalCase(selector));
        var target = _varTypes.TryGetValue(recvTrim, out var knownType)
            ? $"(({knownType}){recvCs}!)"
            : recvCs;

        return $"{target}.{methodName}({string.Join(", ", csArgs)})";
    }

    private string TranspileAssociationArgs(string inner)
    {
        var entries = SplitStatements(inner);
        var pairs = new List<string>();
        foreach (var entry in entries)
        {
            var arrow = FindTopLevelArrow(entry);
            if (arrow < 0) continue;
            var k = TranspileExpression(entry[..arrow].Trim());
            var v = TranspileExpression(entry[(arrow + 2)..].Trim());
            pairs.Add($"({k}, {v})");
        }
        return string.Join(", ", pairs);
    }

    private string TranspileArrayLiteral(string inner)
    {
        var tokens = TokenizeTopLevel(inner);
        var elems = tokens.Select(TranspileExpression).ToList();
        return elems.Count == 0
            ? "new List<object?>()"
            : $"new List<object?> {{ {string.Join(", ", elems)} }}";
    }

    private string TranspileBlockLiteral(string blockExpr)
    {
        var inner = blockExpr[1..^1].Trim();
        var parameters = new List<string>();
        var pipeIdx = FindBlockParamSeparator(inner);
        if (pipeIdx >= 0)
        {
            var paramPart = inner[..pipeIdx].Trim();
            foreach (Match pm in Regex.Matches(paramPart, @":([A-Za-z_][A-Za-z0-9_]*)"))
                parameters.Add(pm.Groups[1].Value);
            inner = inner[(pipeIdx + 1)..].Trim();
        }

        foreach (var p in parameters)
            _blockParamDepth[p] = _blockParamDepth.GetValueOrDefault(p) + 1;

        List<string> bodyLines;
        try
        {
            bodyLines = TranspileBlockStatements("[" + inner + "]", allowNonLocalReturn: false);
        }
        finally
        {
            foreach (var p in parameters)
                _blockParamDepth[p] = Math.Max(0, _blockParamDepth.GetValueOrDefault(p) - 1);
        }

        var funcType = parameters.Count switch
        {
            0 => "Func<object?>",
            1 => "Func<object?, object?>",
            2 => "Func<object?, object?, object?>",
            _ => $"Func<{string.Join(", ", Enumerable.Repeat("object?", parameters.Count + 1))}>"
        };
        var paramList = string.Join(", ", parameters.Select(p => $"object? {CSharpCodegenHelpers.EscapeIdent(p)}"));
        return $"({funcType})(({paramList}) => {{ {string.Join(" ", bodyLines)} }})";
    }

    // -------------------------------------------------------------------------
    // Lexical Helpers
    // -------------------------------------------------------------------------

    private static string StripCommentsAndPragmas(string source)
    {
        var sb = new StringBuilder(source.Length);
        bool inStr = false;
        bool inComment = false;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (!inComment && c == '\'')
            {
                inStr = !inStr;
                sb.Append(c);
                continue;
            }
            if (!inStr && c == '"')
            {
                inComment = !inComment;
                continue;
            }
            if (!inComment) sb.Append(c);
        }

        var noComments = sb.ToString();
        return Regex.Replace(noComments, @"<[A-Za-z_][A-Za-z0-9_]*:[^>]+>", " ").Trim();
    }

    private string ExtractInlineTemporaries(string text, HashSet<string> declared, List<string> outLines)
    {
        var trimmed = text.TrimStart();
        if (!trimmed.StartsWith('|')) return text;
        var endPipe = trimmed.IndexOf('|', 1);
        if (endPipe <= 0) return text;
        var namesPart = trimmed[1..endPipe];
        if (!Regex.IsMatch(namesPart, @"^[\sA-Za-z_][A-Za-z0-9_\s]*$")) return text;

        foreach (var name in namesPart.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _locals.Add(name);
            if (declared.Add(name))
                outLines.Add($"object? {CSharpCodegenHelpers.EscapeIdent(name)} = null;");
        }
        return trimmed[(endPipe + 1)..].TrimStart();
    }

    private static List<string> SplitStatements(string text)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    sb.Append("''");
                    i++;
                    continue;
                }
                inStr = !inStr;
                sb.Append(c);
                continue;
            }
            if (!inStr)
            {
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (c == '.' && paren == 0 && bracket == 0 && brace == 0)
                {
                    bool isDecimal = i > 0 && char.IsDigit(text[i - 1])
                                  && i + 1 < text.Length && char.IsDigit(text[i + 1]);
                    if (!isDecimal)
                    {
                        var s = sb.ToString().Trim();
                        if (s.Length > 0) result.Add(s);
                        sb.Clear();
                        continue;
                    }
                }
            }
            sb.Append(c);
        }

        var tail = sb.ToString().Trim();
        if (tail.Length > 0) result.Add(tail);
        return result;
    }

    private static List<string> SplitTopLevel(string text, char sep)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'')
            {
                if (inStr && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    sb.Append("''");
                    i++;
                    continue;
                }
                inStr = !inStr;
                sb.Append(c);
                continue;
            }
            if (!inStr)
            {
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') bracket--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (c == sep && paren == 0 && bracket == 0 && brace == 0)
                {
                    result.Add(sb.ToString());
                    sb.Clear();
                    continue;
                }
            }
            sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    private static List<string> TokenizeTopLevel(string text)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i >= text.Length) break;

            int start = i;
            char c = text[i];

            if (c == '\'')
            {
                i++;
                while (i < text.Length)
                {
                    if (text[i] == '\'' && i + 1 < text.Length && text[i + 1] == '\'') { i += 2; continue; }
                    if (text[i] == '\'') { i++; break; }
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }

            if (c == '#' && i + 1 < text.Length && (text[i + 1] == '(' || text[i + 1] == '{'))
            {
                char open = text[i + 1];
                char close = open == '(' ? ')' : '}';
                i += 2;
                int depth = 1;
                bool inStr = false;
                while (i < text.Length && depth > 0)
                {
                    if (text[i] == '\'') inStr = !inStr;
                    else if (!inStr)
                    {
                        if (text[i] == open) depth++;
                        else if (text[i] == close) depth--;
                    }
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }

            if (c is '(' or '[' or '{')
            {
                char close = c == '(' ? ')' : c == '[' ? ']' : '}';
                i++;
                int depth = 1;
                bool inStr = false;
                while (i < text.Length && depth > 0)
                {
                    if (text[i] == '\'') inStr = !inStr;
                    else if (!inStr)
                    {
                        if (text[i] == c) depth++;
                        else if (text[i] == close) depth--;
                    }
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }

            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('(' or ')' or '[' or ']' or '{' or '}'))
                i++;
            // Lone ')' / ']' / '}' must advance — otherwise empty tokens forever → OOM.
            if (i == start)
                i++;

            tokens.Add(text[start..i]);
        }
        return tokens;
    }

    private static (string Receiver, string Selector, List<string> Args)? SplitKeywordMessage(string expr)
    {
        var tokens = TokenizeTopLevel(expr);
        int firstKwIdx = -1;
        for (int i = 1; i < tokens.Count; i++)
        {
            if (IsKeywordToken(tokens[i]))
            {
                firstKwIdx = i;
                break;
            }
        }
        if (firstKwIdx < 1) return null;

        var receiver = string.Join(" ", tokens.Take(firstKwIdx));
        var selector = new StringBuilder();
        var args = new List<string>();

        int i2 = firstKwIdx;
        while (i2 < tokens.Count)
        {
            if (!IsKeywordToken(tokens[i2])) return null;
            selector.Append(tokens[i2]);
            i2++;
            var argTokens = new List<string>();
            while (i2 < tokens.Count && !IsKeywordToken(tokens[i2]))
            {
                argTokens.Add(tokens[i2]);
                i2++;
            }
            if (argTokens.Count == 0) return null;
            args.Add(string.Join(" ", argTokens));
        }

        return (receiver, selector.ToString(), args);
    }

    private static bool IsKeywordToken(string tok)
        => tok.Length >= 2 && tok.EndsWith(':') && char.IsLetter(tok[0]) && tok[..^1].All(ch => char.IsLetterOrDigit(ch) || ch == '_');

    private static (string Left, string Op, string Right)? SplitTopLevelBinaryOp(string expr)
    {
        var ops = new[] { "==", "~=", "!=", "<=", ">=", "//", "\\\\", "+", "-", "*", "/", "%", ",", "<", ">", "=" };
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;

        for (int i = 0; i < expr.Length; i++)
        {
            char c = expr[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (paren == 0 && bracket == 0 && brace == 0 && i > 0)
            {
                foreach (var op in ops)
                {
                    if (i + op.Length < expr.Length && expr.AsSpan(i, op.Length).SequenceEqual(op))
                    {
                        if (op == "=" && (expr[i - 1] == ':' || expr[i - 1] == '=' || expr[i - 1] == '~' || expr[i - 1] == '!' || expr[i - 1] == '<' || expr[i - 1] == '>'))
                            continue;
                        if (op == "-" && i + 1 < expr.Length && expr[i + 1] == '>')
                            continue;
                        var left = expr[..i].Trim();
                        var right = expr[(i + op.Length)..].Trim();
                        if (left.Length > 0 && right.Length > 0)
                            return (left, op, right);
                    }
                }
            }
        }
        return null;
    }

    private static int FindTopLevelAssign(string text)
    {
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        for (int i = 0; i < text.Length - 1; i++)
        {
            char c = text[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (paren == 0 && bracket == 0 && brace == 0 && c == ':' && text[i + 1] == '=')
                return i;
        }
        return -1;
    }

    private static int FindTopLevelArrow(string text)
    {
        int paren = 0, bracket = 0, brace = 0;
        bool inStr = false;
        for (int i = 0; i < text.Length - 1; i++)
        {
            char c = text[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == '{') brace++;
            else if (c == '}') brace--;
            else if (paren == 0 && bracket == 0 && brace == 0 && c == '-' && text[i + 1] == '>')
                return i;
        }
        return -1;
    }

    private static int FindBlockParamSeparator(string inner)
    {
        var trimmed = inner.TrimStart();
        if (!trimmed.StartsWith(':')) return -1;
        int pipe = inner.IndexOf('|');
        if (pipe < 0) return -1;
        var before = inner[..pipe].Trim();
        return Regex.IsMatch(before, @"^(?::[A-Za-z_][A-Za-z0-9_]*\s*)+$") ? pipe : -1;
    }

    private static bool IsBracketBlock(string expr)
        => expr.StartsWith('[') && expr.EndsWith(']') && IsSingleBalancedGroup(expr, '[', ']');

    private static bool IsSingleStringLiteral(string expr)
    {
        if (expr.Length < 2 || expr[0] != '\'' || expr[^1] != '\'') return false;
        for (int i = 1; i < expr.Length - 1; i++)
        {
            if (expr[i] == '\'')
            {
                if (i + 1 < expr.Length - 1 && expr[i + 1] == '\'') { i++; continue; }
                return false;
            }
        }
        return true;
    }

    private static bool IsSingleBalancedGroup(string expr, char open, char close)
    {
        if (expr.Length < 2 || expr[0] != open || expr[^1] != close) return false;
        int depth = 0;
        bool inStr = false;
        for (int i = 0; i < expr.Length; i++)
        {
            char c = expr[i];
            if (c == '\'') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == open) depth++;
            else if (c == close)
            {
                depth--;
                if (depth == 0 && i < expr.Length - 1) return false;
            }
        }
        return depth == 0;
    }

    private static string UnescapeSmalltalkString(string s)
        => s.Replace("''", "'");
}
