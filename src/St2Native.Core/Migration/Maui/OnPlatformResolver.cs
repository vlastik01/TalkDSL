using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Resolves Xamarin.Forms / MAUI <c>{OnPlatform Android=…, iOS=…, Default=…}</c> markup and
/// <c>&lt;OnPlatform x:Key=… Android="…"/&gt;</c> resources to one value for the shared TalkDSL tree.
/// Android wins (the mobile head most projects ship), then Default, then iOS, then any platform.
/// Font paths like <c>Poppins-Regular.ttf#Poppins</c> become the family file name <c>Poppins-Regular</c>.
/// </summary>
public static class OnPlatformResolver
{
    private static readonly Regex MarkupRegex = new(
        @"^\{\s*OnPlatform\s*(?<body>.*)\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex NamedArgRegex = new(
        @"(?<name>Android|iOS|UWP|WinPhone|WinUI|MacCatalyst|macOS|Tizen|GTK|WPF|Default)\s*=\s*(?<value>'[^']*'|""[^""]*""|\{[^{}]*\}|[^,\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] Preference = ["Android", "Default", "iOS"];

    public static bool TryResolve(string? raw, out string resolved)
    {
        resolved = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var match = MarkupRegex.Match(raw.Trim());
        if (!match.Success) return false;

        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match arg in NamedArgRegex.Matches(match.Groups["body"].Value))
        {
            var value = arg.Groups["value"].Value.Trim();
            if (value.Length >= 2 &&
                ((value[0] == '\'' && value[^1] == '\'') || (value[0] == '"' && value[^1] == '"')))
                value = value[1..^1];
            args.TryAdd(arg.Groups["name"].Value, value);
        }

        var picked = Pick(args);
        if (picked is null) return false;
        resolved = NormalizeFont(picked);
        return true;
    }

    /// <summary>
    /// Like <see cref="TryResolve"/>, but differing string values become a
    /// <see cref="MauiNaming.PlatformMarker"/> that the emitter turns into a per-host choice.
    /// Equal, numeric, or color values resolve to one value because the emitter parses those types.
    /// </summary>
    public static bool TryResolveIntent(string? raw, out string resolved)
    {
        resolved = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var match = MarkupRegex.Match(raw.Trim());
        if (!match.Success) return false;
        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match arg in NamedArgRegex.Matches(match.Groups["body"].Value))
        {
            var value = arg.Groups["value"].Value.Trim();
            if (value.Length >= 2 &&
                ((value[0] == '\'' && value[^1] == '\'') || (value[0] == '"' && value[^1] == '"')))
                value = value[1..^1];
            args.TryAdd(arg.Groups["name"].Value, value);
        }
        return TryIntent(args, out resolved);
    }

    /// <summary><see cref="TryResolveElement"/> with intent for <c>x:String</c> / <c>Thickness</c> resources.</summary>
    public static bool TryResolveElementIntent(XElement el, out string resolved)
    {
        var type = el.Attributes().FirstOrDefault(a => a.Name.LocalName == "TypeArguments")?.Value ?? "";
        if (!type.EndsWith("String", StringComparison.OrdinalIgnoreCase) &&
            !type.EndsWith("Thickness", StringComparison.OrdinalIgnoreCase) &&
            !type.EndsWith("ImageSource", StringComparison.OrdinalIgnoreCase))
            return TryResolveElement(el, out resolved);
        return TryIntent(CollectElementArgs(el), out resolved);
    }

    private static bool TryIntent(Dictionary<string, string> args, out string resolved)
    {
        resolved = string.Empty;
        var picked = Pick(args);
        if (string.IsNullOrWhiteSpace(picked)) return false;

        var byPlatform = new List<(string Platform, string Value)>();
        foreach (var (name, value) in args)
        {
            var platform = name.ToLowerInvariant() switch
            {
                "android" => "android",
                "ios" => "ios",
                "uwp" or "winphone" or "winui" => "windows",
                "default" => "default",
                _ => null
            };
            if (platform is not null && value.Length > 0 && byPlatform.All(p => p.Platform != platform))
                byPlatform.Add((platform, NormalizeFont(value)));
        }

        var distinct = byPlatform.Select(p => p.Value).Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count <= 1 ||
            distinct.All(v => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)) ||
            distinct.All(v => v.StartsWith('#')))
        {
            resolved = NormalizeFont(picked);
            return true;
        }
        resolved = MauiNaming.PlatformMarker(byPlatform);
        return true;
    }

    private static Dictionary<string, string> CollectElementArgs(XElement el)
    {
        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var attr in el.Attributes())
        {
            if (NamedArgRegex.IsMatch(attr.Name.LocalName + "=x") && attr.Name.Namespace == XNamespace.None)
                args.TryAdd(attr.Name.LocalName, attr.Value.Trim());
        }
        foreach (var on in el.Elements().Where(e => e.Name.LocalName == "On"))
        {
            var value = on.Attribute("Value")?.Value?.Trim() ?? on.Value.Trim();
            foreach (var platform in (on.Attribute("Platform")?.Value ?? "").Split(',',
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                args.TryAdd(platform, value);
        }
        return args;
    }

    /// <summary><c>&lt;OnPlatform Android="…"/&gt;</c> or <c>&lt;On Platform="Android" Value="…"/&gt;</c> children.</summary>
    public static bool TryResolveElement(XElement el, out string resolved)
    {
        resolved = string.Empty;
        var picked = Pick(CollectElementArgs(el));
        if (string.IsNullOrWhiteSpace(picked)) return false;
        resolved = NormalizeFont(picked);
        return true;
    }

    private static string? Pick(Dictionary<string, string> args)
    {
        foreach (var name in Preference)
        {
            if (args.TryGetValue(name, out var value) && value.Length > 0)
                return value;
        }
        return args.Values.FirstOrDefault(v => v.Length > 0);
    }

    private static string NormalizeFont(string value)
    {
        var hash = value.IndexOf('#');
        var file = hash > 0 ? value[..hash] : value;
        if (file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
            file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
            return Path.GetFileNameWithoutExtension(file.Replace('\\', '/'));
        return value;
    }
}
