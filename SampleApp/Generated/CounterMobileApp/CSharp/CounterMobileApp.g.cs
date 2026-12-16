#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TalkDSL.Generated;

// =========================================================================
// TalkDSL C# NativeAOT Runtime
// =========================================================================

public class TalkDSLObject
{
    public virtual object? Yourself() => this;
}

public abstract class TalkDSLMVUApp : TalkDSLObject
{
    public virtual object? Init() => TalkDSLRuntime.Dict();
    public virtual object? UpdateModel(object? msg, object? model) => model;
    public virtual object? ViewDispatch(object? model, object? dispatch) => new TalkDSLWidget("VerticalStack");
    public virtual object? Subscriptions(object? model) => TalkDSLSub.None;
}

public readonly record struct TalkDSLSymbol(string Name)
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
        TalkDSLSymbol sym => sym.ToString(),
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
        TalkDSLSymbol sym => sym.ToString(),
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

    public static int DoubleToIntRatio(object? value, object? ratio)
        => (int)Math.Round(Double(value) * Double(ratio));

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
        if (lhs is TalkDSLSymbol sa && rhs is TalkDSLSymbol sb) return sa == sb;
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

// =========================================================================
// Canonical AppIr Primitive Schema Types & Native AOT Bindings
// =========================================================================

public enum AppIrErrorKind
{
    None = 0,
    InvalidArgument = 1,
    NotFound = 2,
    PermissionDenied = 3,
    Cancelled = 4,
    Timeout = 5,
    NetworkError = 6,
    HttpStatusError = 7,
    IoError = 8,
    CryptoError = 9,
    FormatError = 10,
    UnsupportedOperation = 11
}

public readonly record struct AppIrUnit
{
    public static readonly AppIrUnit Value = default;
}

public readonly record struct AppIrOptional<T>(bool HasValue, T? Value)
{
    public static AppIrOptional<T> None => new(false, default);
    public static AppIrOptional<T> Some(T value) => new(true, value);
    public static AppIrOptional<T> OfNullable(T? value) => value is null ? None : Some(value);

    public TResult Match<TResult>(Func<T, TResult> onSome, Func<TResult> onNone)
        => HasValue ? onSome(Value!) : onNone();
}

public readonly record struct AppIrResult<T>(bool IsOk, T? Value, AppIrErrorKind Error, string? ErrorDetail)
{
    public static AppIrResult<T> Ok(T value) => new(true, value, AppIrErrorKind.None, null);
    public static AppIrResult<T> Fail(AppIrErrorKind error, string? detail = null) => new(false, default, error, detail);

    public TResult Match<TResult>(Func<T, TResult> onOk, Func<AppIrErrorKind, string?, TResult> onError)
        => IsOk ? onOk(Value!) : onError(Error, ErrorDetail);

    public TalkDSLResult ToRuntimeResult()
        => IsOk ? TalkDSLResult.Ok(Value) : TalkDSLResult.Fail($"{Error}: {ErrorDetail ?? ""}".TrimEnd(':', ' '));
}

public static class TalkDSLPrimitives
{
    private static readonly HttpClient PrimitiveHttpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static AppIrResult<double> PricingCalculateTax(double amount, double taxRate)
    {
        if (double.IsNaN(amount) || double.IsInfinity(amount) || double.IsNaN(taxRate) || double.IsInfinity(taxRate))
            return AppIrResult<double>.Fail(AppIrErrorKind.InvalidArgument, "Amount and taxRate must be finite.");
        return AppIrResult<double>.Ok(Math.Round(amount * (1.0 + taxRate), 2));
    }

    public static AppIrResult<string> CryptoSealSecret(string plainText, string keySeed)
    {
        if (plainText is null || keySeed is null)
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "PlainText and keySeed are required.");
        var digest = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(plainText + keySeed));
        return AppIrResult<string>.Ok(Convert.ToBase64String(digest));
    }

    public static AppIrResult<AppIrOptional<string>> OsEnv(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return AppIrResult<AppIrOptional<string>>.Fail(AppIrErrorKind.InvalidArgument, "Variable name is required.");
        var value = Environment.GetEnvironmentVariable(name);
        return AppIrResult<AppIrOptional<string>>.Ok(AppIrOptional<string>.OfNullable(value));
    }

    public static AppIrResult<string> SyncEnqueueRecord(string entityId, string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(entityId))
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "EntityId is required.");
        return AppIrResult<string>.Ok($"QUEUED[{entityId}] -> local ({payloadJson})");
    }

    public static AppIrResult<AppIrUnit> TranscriptShow(string message)
    {
        Console.WriteLine(message);
        return AppIrResult<AppIrUnit>.Ok(AppIrUnit.Value);
    }

    public static AppIrResult<long> ScreenWidth() => AppIrResult<long>.Ok(1024L);
    public static AppIrResult<long> ScreenHeight() => AppIrResult<long>.Ok(768L);
    public static AppIrResult<IReadOnlyList<string>> SpeechLocales()
        => AppIrResult<IReadOnlyList<string>>.Ok(new[] { "en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN" });

    public static async Task<AppIrResult<string>> HttpGetAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "Invalid URL.");
        try
        {
            using var resp = await PrimitiveHttpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AppIrResult<string>.Fail(AppIrErrorKind.HttpStatusError, $"HTTP {(int)resp.StatusCode}");
            var text = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return AppIrResult<string>.Ok(text);
        }
        catch (OperationCanceledException)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.Cancelled);
        }
        catch (HttpRequestException ex)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.NetworkError, ex.Message);
        }
    }

    public static async Task<AppIrResult<byte[]>> HttpGetBytesAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return AppIrResult<byte[]>.Fail(AppIrErrorKind.InvalidArgument, "Invalid URL.");
        try
        {
            using var resp = await PrimitiveHttpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AppIrResult<byte[]>.Fail(AppIrErrorKind.HttpStatusError, $"HTTP {(int)resp.StatusCode}");
            var bytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return AppIrResult<byte[]>.Ok(bytes);
        }
        catch (OperationCanceledException)
        {
            return AppIrResult<byte[]>.Fail(AppIrErrorKind.Cancelled);
        }
        catch (HttpRequestException ex)
        {
            return AppIrResult<byte[]>.Fail(AppIrErrorKind.NetworkError, ex.Message);
        }
    }

    public static async Task<AppIrResult<string>> HttpPostAsync(
        string url,
        IReadOnlyDictionary<string, string> headers,
        string body,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "Invalid URL.");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, uri);
            var contentType = "application/json";
            foreach (var kv in headers)
            {
                if (string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                    contentType = kv.Value;
                else
                    req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
            }
            req.Content = new StringContent(body ?? string.Empty, System.Text.Encoding.UTF8, contentType);
            using var resp = await PrimitiveHttpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AppIrResult<string>.Fail(AppIrErrorKind.HttpStatusError, $"HTTP {(int)resp.StatusCode}");
            var text = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return AppIrResult<string>.Ok(text);
        }
        catch (OperationCanceledException)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.Cancelled);
        }
        catch (HttpRequestException ex)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.NetworkError, ex.Message);
        }
    }
    public static readonly IReadOnlyList<string> RegisteredContracts = new[]
    {
        "io.talkdsl.http.Get",
        "io.talkdsl.http.GetBytes",
        "io.talkdsl.http.Post",
        "io.talkdsl.os.Env",
        "io.talkdsl.io.TranscriptShow",
        "io.talkdsl.io.TranscriptShowCr",
        "io.talkdsl.io.TranscriptCr",
        "io.talkdsl.io.TranscriptClear",
        "io.talkdsl.random.RgbHex",
        "io.talkdsl.random.RandomRgbHex",
        "io.talkdsl.storage.PickFolder",
        "io.talkdsl.storage.PickFolderInitial",
        "io.talkdsl.storage.CountFiles",
        "io.talkdsl.speech.Listen",
        "io.talkdsl.speech.Stop",
        "io.talkdsl.speech.Locales",
        "io.talkdsl.speech.Speak",
        "io.talkdsl.speech.SpeakLocale",
        "io.talkdsl.ui.ScreenWidth",
        "io.talkdsl.ui.ScreenHeight",
        "io.talkdsl.ui.ScreenOrientation",
        "io.talkdsl.ui.ScreenSizeClass",
        "io.talkdsl.pricing.CalculateTax",
        "io.talkdsl.crypto.SealSecret",
        "io.talkdsl.sync.EnqueueRecord",
    };
}

public static class TalkDSLFlyoutBindings
{
    public const double CompactPaneLength = 0;
    public const int FlyoutSlot = 0;
    public const int DetailSlot = 1;

    public static string Describe(TalkDSLWidget node)
    {
        var paneWidth = node.DoubleProp("paneWidth", 250);
        var isOpen = node.BoolProp("isOpen");
        var hasPane = node.Children.Count > FlyoutSlot && node.Children[FlyoutSlot].Kind.Length > 0;
        var hasDetail = node.Children.Count > DetailSlot && node.Children[DetailSlot].Kind.Length > 0;
        return "Avalonia.Controls.SplitView"
            + " OpenPaneLength=" + paneWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " CompactPaneLength=" + CompactPaneLength.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " IsPaneOpen=" + isOpen
            + " DisplayMode=" + (isOpen ? "Inline|Overlay" : "detail")
            + " Pane=" + (hasPane ? "Children[0]" : "empty")
            + " Content=" + (hasDetail ? "Children[1]" : "empty");
    }
}

public static class PricingEngineExports
{
    public static double CalculateTax(double amount, double taxRate)
        => Math.Round(amount * (1.0 + taxRate), 2);
}

public static class DotNetVault
{
    public static string SealSecret(string plainText, string keySeed)
        => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(plainText + keySeed)));
}

public static class LocalSyncQueue
{
    public static string Enqueue(object? entityId, object? payloadJson)
        => $"QUEUED[{TalkDSLRuntime.AsString(entityId)}] -> local ({TalkDSLRuntime.AsString(payloadJson)})";
}
public sealed class Msg
{
    private Msg(string name) { Name = name; }
    public string Name { get; }
    public override string ToString() => "#" + Name;
    public static readonly Msg AddSample = new("addSample");
    public static readonly Msg CancelAll = new("cancelAll");
    public static readonly Msg CancelJob = new("cancelJob");
    public static readonly Msg ClearBanner = new("clearBanner");
    public static readonly Msg CloseMenu = new("closeMenu");
    public static readonly Msg Decrement = new("decrement");
    public static readonly Msg Error = new("error");
    public static readonly Msg FetchHttp = new("fetchHttp");
    public static readonly Msg HttpFailed = new("httpFailed");
    public static readonly Msg HttpLoaded = new("httpLoaded");
    public static readonly Msg Increment = new("increment");
    public static readonly Msg JobDone = new("jobDone");
    public static readonly Msg JobFailed = new("jobFailed");
    public static readonly Msg Payload = new("payload");
    public static readonly Msg RemoveLast = new("removeLast");
    public static readonly Msg RunJob = new("runJob");
    public static readonly Msg ShowHome = new("showHome");
    public static readonly Msg ShowSettings = new("showSettings");
    public static readonly Msg StartTimer = new("startTimer");
    public static readonly Msg Tick = new("tick");
    public static readonly Msg TimerDone = new("timerDone");
    public static readonly Msg Toggle = new("toggle");
    public static readonly Msg ToggleMenu = new("toggleMenu");
    public static readonly Msg Type = new("type");
    public static readonly Msg Value = new("value");
}

public partial class CounterApp : TalkDSLMVUApp
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("count"), 0), (new TalkDSLSymbol("step"), 1));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? count = null;
        object? step = null;
        count = TalkDSLRuntime.At(model, new TalkDSLSymbol("count"));
        step = TalkDSLRuntime.At(model, new TalkDSLSymbol("step"));
        if (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(msg, Msg.Increment)))
        {
            return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("count"), TalkDSLRuntime.Add(count, step));
        }
        if (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(msg, Msg.Decrement)))
        {
            return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("count"), TalkDSLRuntime.Sub(count, step));
        }
        return model;
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "text", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("count")))); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 16); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 24); _ = TalkDSLRuntime.WidgetProp(_r1, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Decrement); })); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", TalkDSLRuntime.Concat("Count: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("count"))))); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 28); _ = TalkDSLRuntime.WidgetFlag(_r2, "bold"); return _r2; }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r3, "spacing", 20); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", "-"); _ = TalkDSLRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Decrement); })); return _r4; }))()); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", "+"); _ = TalkDSLRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Increment); })); return _r5; }))()); return _r3; }))()); return _r1; }))();
    }
}

public partial class TodoApp : TalkDSLMVUApp
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("items"), new List<object?> { "Design TalkDSL AST", "Extract Native Project", "Ship Zero-Bridge App" }));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? items = null;
        items = TalkDSLRuntime.At(model, new TalkDSLSymbol("items"));
        return TalkDSLRuntime.Match(msg, (Msg.AddSample, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("items"), TalkDSLRuntime.AddImmutable(items, "New Task Item")); })), (Msg.RemoveLast, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("items"), TalkDSLRuntime.RemoveAtImmutable(items, TalkDSLRuntime.Size(items))); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", "TalkDSL Todo List"); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 24); return TalkDSLRuntime.WidgetFlag(_r2, "bold"); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r3, "spacing", 10); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", "+ Add Task"); return TalkDSLRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.AddSample); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", "Remove Last"); return TalkDSLRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.RemoveLast); })); }))()); return _r3; }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("ListView"); _ = TalkDSLRuntime.WidgetProp(_r6, "items", TalkDSLRuntime.At(model, new TalkDSLSymbol("items"))); return TalkDSLRuntime.WidgetProp(_r6, "spacing", 8); }))()); return _r1; }))();
    }
}

public partial class CheckoutService : TalkDSLObject
{
    public object? lastTotal;
    public object? lastSyncReceipt;

    public virtual object? ProcessOrderAmountTaxRateUserId(object? amount, object? rate, object? uid)
    {
        object? total = null;
        object? syncEngine = null;
        total = PricingEngineExports.CalculateTax(TalkDSLRuntime.Double(amount), TalkDSLRuntime.Double(rate));
        this.lastTotal = total;
        syncEngine = new OfflineSyncEngine();
        this.lastSyncReceipt = LocalSyncQueue.Enqueue(uid, "{\"status\":\"paid\"}");
        return this.lastSyncReceipt;
    }
}

public partial class MyCounterApp : CounterApp
{

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = base.ViewDispatch(model, dispatch); _ = TalkDSLRuntime.WidgetProp(_r1, "backgroundColor", new TalkDSLSymbol("blue")); return _r1; }))();
    }
}

public partial class AsyncDemoApp : TalkDSLMVUApp
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("status"), "Idle"), (new TalkDSLSymbol("ticks"), 0), (new TalkDSLSymbol("response"), "Click Start Timer or Fetch HTTP"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = TalkDSLRuntime.At(msg, Msg.Type);
        msgType = (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(rawType, null)) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return msg; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return TalkDSLRuntime.Match(msgType, (Msg.StartTimer, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Timer running (800ms)..."), TalkDSLCmd.Delay(800, Msg.TimerDone, new TalkDSLSymbol("timer"))); })), (Msg.TimerDone, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Timer completed"), new TalkDSLSymbol("ticks"), TalkDSLRuntime.Add(TalkDSLRuntime.At(model, new TalkDSLSymbol("ticks")), 1)); })), (Msg.FetchHttp, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Fetching https://httpbin.org/uuid ..."), TalkDSLRuntime.TaskToCmd(TalkDSLHttp.Get("https://httpbin.org/uuid"), Msg.FetchHttp, (Func<object?, object?>)((object? body) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.HttpLoaded), (Msg.Payload, body)); }), (Func<object?, object?>)((object? err) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.HttpFailed), (Msg.Error, err)); }))); })), (Msg.HttpLoaded, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "HTTP Loaded"), new TalkDSLSymbol("response"), TalkDSLRuntime.At(msg, Msg.Payload)); })), (Msg.HttpFailed, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "HTTP Error"), new TalkDSLSymbol("response"), TalkDSLRuntime.At(msg, Msg.Error)); })), (Msg.CancelAll, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Cancelled in-flight commands"), TalkDSLCmd.Batch(new List<object?> { TalkDSLCmd.Cancel(new TalkDSLSymbol("timer")), TalkDSLCmd.Cancel(Msg.FetchHttp) })); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", "TalkDSL Async MVU Demo"); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 24); return TalkDSLRuntime.WidgetFlag(_r2, "bold"); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r3, "text", TalkDSLRuntime.Concat("Status: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("status"))))); return TalkDSLRuntime.WidgetProp(_r3, "fontSize", 16); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", TalkDSLRuntime.Concat("Completed Timers: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("ticks"))))); return TalkDSLRuntime.WidgetProp(_r4, "fontSize", 16); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", TalkDSLRuntime.Concat("Response: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("response"))))); return TalkDSLRuntime.WidgetProp(_r5, "fontSize", 14); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r6, "spacing", 10); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r7, "text", "Start Timer (800ms)"); return TalkDSLRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.StartTimer); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r8, "text", "Fetch HTTP"); return TalkDSLRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.FetchHttp); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r9, "text", "Cancel Active"); return TalkDSLRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.CancelAll); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class AsyncTimerApp : TalkDSLMVUApp
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("running"), false), (new TalkDSLSymbol("seconds"), 0), (new TalkDSLSymbol("banner"), "Ready"), (new TalkDSLSymbol("result"), "None"));
    }

    public override object? Subscriptions(object? model)
    {
        if (TalkDSLRuntime.Bool(TalkDSLRuntime.At(model, new TalkDSLSymbol("running"))))
        {
            return TalkDSLSub.Every(new TalkDSLSymbol("clock"), 1000, Msg.Tick);
        }
        return TalkDSLSub.None;
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = TalkDSLRuntime.At(msg, Msg.Type);
        msgType = (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(rawType, null)) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return msg; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return TalkDSLRuntime.Match(msgType, (Msg.Toggle, (Func<object?>)(() => { object? nextRunning = null; nextRunning = (TalkDSLRuntime.Bool(TalkDSLRuntime.At(model, new TalkDSLSymbol("running"))) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return false; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return true; }))); return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("running"), nextRunning), new TalkDSLSymbol("banner"), (TalkDSLRuntime.Bool(nextRunning) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return "Timer running"; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return "Timer paused"; })))); })), (Msg.Tick, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("seconds"), TalkDSLRuntime.Add(TalkDSLRuntime.At(model, new TalkDSLSymbol("seconds")), 1)); })), (Msg.RunJob, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("banner"), "Computing in background..."), TalkDSLCmd.Run((Func<object?>)(() => { return TalkDSLRuntime.Mul(TalkDSLRuntime.Add(100, 25), 4); }), (Func<object?, object?>)((object? val) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.JobDone), (Msg.Value, val)); }), (Func<object?, object?>)((object? err) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.JobFailed), (Msg.Error, err)); }), new TalkDSLSymbol("compute"))); })), (Msg.JobDone, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("result"), TalkDSLRuntime.AsString(TalkDSLRuntime.At(msg, Msg.Value))), new TalkDSLSymbol("banner"), "Background job finished"), TalkDSLCmd.Delay(1200, Msg.ClearBanner)); })), (Msg.JobFailed, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("result"), TalkDSLRuntime.AsString(TalkDSLRuntime.At(msg, Msg.Error))), new TalkDSLSymbol("banner"), "Background job failed"); })), (Msg.CancelJob, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("banner"), "Cancelled background job"), TalkDSLCmd.Batch(new List<object?> { TalkDSLCmd.Cancel(new TalkDSLSymbol("compute")), TalkDSLCmd.Delay(600, Msg.ClearBanner) })); })), (Msg.ClearBanner, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("banner"), "Ready"); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", "TalkDSL Multitasking (Cmd + Sub)"); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 22); return TalkDSLRuntime.WidgetFlag(_r2, "bold"); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r3, "text", TalkDSLRuntime.Concat("Elapsed Seconds: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("seconds"))))); return TalkDSLRuntime.WidgetProp(_r3, "fontSize", 18); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", TalkDSLRuntime.Concat("Banner: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("banner"))))); return TalkDSLRuntime.WidgetProp(_r4, "fontSize", 15); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", TalkDSLRuntime.Concat("Last Job Result: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("result"))))); return TalkDSLRuntime.WidgetProp(_r5, "fontSize", 15); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r6, "spacing", 10); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r7, "text", "Start / Pause Timer"); return TalkDSLRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Toggle); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r8, "text", "Run Background Job"); return TalkDSLRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.RunJob); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r9, "text", "Cancel Job"); return TalkDSLRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.CancelJob); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class FlyoutMenuApp : TalkDSLMVUApp
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("menuOpen"), false), (new TalkDSLSymbol("page"), "Home"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        return TalkDSLRuntime.Match(msg, (Msg.ToggleMenu, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("menuOpen"), (TalkDSLRuntime.Bool(TalkDSLRuntime.At(model, new TalkDSLSymbol("menuOpen"))) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return false; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return true; })))); })), (Msg.CloseMenu, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("menuOpen"), false); })), (Msg.ShowHome, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("page"), "Home"), new TalkDSLSymbol("menuOpen"), false); })), (Msg.ShowSettings, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("page"), "Settings"), new TalkDSLSymbol("menuOpen"), false); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("Flyout"); _ = TalkDSLRuntime.WidgetProp(_r1, "isOpen", TalkDSLRuntime.At(model, new TalkDSLSymbol("menuOpen"))); _ = TalkDSLRuntime.WidgetProp(_r1, "paneWidth", 250); _ = TalkDSLRuntime.WidgetProp(_r1, "onDismiss", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.CloseMenu); })); _ = TalkDSLRuntime.WidgetSetChild(_r1, 0, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r2, "spacing", 12); _ = TalkDSLRuntime.WidgetProp(_r2, "padding", 16); _ = TalkDSLRuntime.WidgetProp(_r2, "backgroundColor", "#1E1E2E"); _ = TalkDSLRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r3, "text", "Menu"); _ = TalkDSLRuntime.WidgetProp(_r3, "fontSize", 20); _ = TalkDSLRuntime.WidgetFlag(_r3, "bold"); return _r3; }))()); _ = TalkDSLRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", "Home"); _ = TalkDSLRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.ShowHome); })); return _r4; }))()); _ = TalkDSLRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", "Settings"); _ = TalkDSLRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.ShowSettings); })); return _r5; }))()); return _r2; }))()); _ = TalkDSLRuntime.WidgetSetChild(_r1, 1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r6, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r6, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r7, "text", "Open menu"); _ = TalkDSLRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.ToggleMenu); })); return _r7; }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r8, "text", TalkDSLRuntime.Concat("Page: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("page"))))); _ = TalkDSLRuntime.WidgetProp(_r8, "fontSize", 22); _ = TalkDSLRuntime.WidgetFlag(_r8, "bold"); return _r8; }))()); return _r6; }))()); return _r1; }))();
    }
}

