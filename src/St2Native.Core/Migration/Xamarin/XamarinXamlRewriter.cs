namespace St2Native.Core.Migration.Xamarin;

/// <summary>
/// Xamarin.Forms → MAUI XAML rewrite as plain text replacements, so whitespace, attribute order and comments
/// stay exactly as the team wrote them.
/// </summary>
public static class XamarinXamlRewriter
{
    public const string FormsXmlns = "http://xamarin.com/schemas/2014/forms";
    public const string MauiXmlns = "http://schemas.microsoft.com/dotnet/2021/maui";
    private const string XamarinToolkitXmlns = "http://xamarin.com/schemas/2020/toolkit";

    private static readonly (string From, string To)[] Replacements =
    [
        (FormsXmlns, MauiXmlns),
        ("clr-namespace:Xamarin.Forms", "clr-namespace:Microsoft.Maui.Controls"),
        ("assembly=Xamarin.Forms.Core", "assembly=Microsoft.Maui.Controls"),
        ("assembly=Xamarin.Forms.Xaml", "assembly=Microsoft.Maui.Controls.Xaml"),
    ];

    private static readonly string[] BuiltInIconElements =
        ["ToolbarItem", "MenuItem", "Page", "ContentPage", "TabbedPage", "NavigationPage", "CarouselPage", "MasterDetailPage", "FlyoutPage"];

    public static readonly string[] PageRootElements =
        ["ContentPage", "TabbedPage", "NavigationPage", "CarouselPage", "MasterDetailPage", "FlyoutPage"];

    /// <param name="pageTypes">Simple names of the app's own pages, so <c>Icon</c> on <c>&lt;views:CatalogView&gt;</c> is renamed too.</param>
    public static (string? NewText, List<(string Message, int Line)> Gaps) Rewrite(string text, IReadOnlySet<string>? pageTypes = null)
    {
        var gaps = new List<(string, int)>();
        var updated = text;
        foreach (var (from, to) in Replacements)
            updated = updated.Replace(from, to, StringComparison.Ordinal);

        // Properties removed in MAUI (obsolete since Xamarin.Forms 4).
        updated = RenameAttribute(updated, ["Button"], "BorderRadius", "CornerRadius");
        updated = RenameSetterProperty(updated, "Button", "BorderRadius", "CornerRadius");
        updated = RenameAttribute(updated, [.. BuiltInIconElements, .. pageTypes ?? new HashSet<string>()], "Icon", "IconImageSource");

        AddGapIfPresent(text, "<RelativeLayout", "`RelativeLayout` is not in MAUI Controls. Replace it with `Grid` (or `AbsoluteLayout`).", gaps);
        AddGapIfPresent(text, XamarinToolkitXmlns, "Xamarin Community Toolkit XAML namespace. Replace with `CommunityToolkit.Maui` (`http://schemas.microsoft.com/dotnet/2022/maui/toolkit`) and check each control / behavior.", gaps);

        return (updated == text ? null : updated, gaps);
    }

    private static readonly System.Text.RegularExpressions.Regex ObsoleteElement = new(
        @"<(" + string.Join('|', XamarinCSharpRewriter.ObsoleteControls.Keys) + @")(?=[\s/>])",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex ExpandOption = new(
        @"=""(Start|Center|End|Fill)AndExpand""", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Elements and values that still compile in MAUI 11 but are obsolete (left unchanged; reported as a Modernize gap).</summary>
    public static List<(string Message, int Line)> FindObsoleteApis(string text)
    {
        var found = new List<(string, int)>();
        foreach (System.Text.RegularExpressions.Match m in ObsoleteElement.Matches(text))
        {
            var name = m.Groups[1].Value;
            found.Add(($"`<{name}>` still compiles in MAUI but is obsolete ({XamarinCSharpRewriter.ObsoleteControls[name]}).", LineAt(text, m.Index)));
        }
        foreach (System.Text.RegularExpressions.Match m in ExpandOption.Matches(text))
            found.Add(($"`{m.Groups[1].Value}AndExpand` still compiles in MAUI but StackLayout expansion is obsolete (use a `Grid`).", LineAt(text, m.Index)));
        return found.OrderBy(f => f.Item2).ToList();
    }

    private static readonly System.Text.RegularExpressions.Regex FrameTag = new(
        @"<(/?)Frame(?=[\s/>.])(\.\w+)?([^>]*?)(/?)>", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Replaces <c>&lt;Frame&gt;</c> with <c>&lt;Border&gt;</c> inside the given custom views. On Android MAUI's Frame consumes
    /// touches, so the views' compatibility renderers would never see them. Xamarin defaults are kept (padding 20, corner 5,
    /// no outline unless <c>BorderColor</c>). Hosts containing a named Frame are left alone (code-behind may use it).
    /// </summary>
    public static (string Text, int Replaced) ReplaceFramesInside(string text, IReadOnlyCollection<string> hostTypes)
    {
        if (hostTypes.Count == 0 || !text.Contains("<Frame", StringComparison.Ordinal))
            return (text, 0);
        var names = string.Join('|', hostTypes.Select(System.Text.RegularExpressions.Regex.Escape));
        var host = new System.Text.RegularExpressions.Regex(
            @"<((?:\w+:)?(?:" + names + @"))(?=[\s>])[^>]*(?<!/)>.*?</\1\s*>",
            System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var replaced = 0;
        var result = host.Replace(text, h =>
        {
            var frames = FrameTag.Matches(h.Value);
            if (frames.Count == 0 || frames.Any(f => f.Groups[3].Value.Contains("x:Name=", StringComparison.Ordinal)))
                return h.Value;
            return FrameTag.Replace(h.Value, f =>
            {
                var (close, property, attributes, selfClose) = (f.Groups[1].Value, f.Groups[2].Value, f.Groups[3].Value, f.Groups[4].Value);
                if (close.Length > 0 || property.Length > 0)
                    return $"<{close}Border{property}{attributes}{selfClose}>";
                replaced++;
                return $"<Border{ToBorderAttributes(attributes)}{selfClose}>";
            });
        });
        return (result, replaced);
    }

    /// <summary>Maps Frame attributes to Border ones in place, so line numbers do not move.</summary>
    private static string ToBorderAttributes(string attributes)
    {
        var added = "";
        bool Swap(string name, Func<string, string> replacement)
        {
            var m = System.Text.RegularExpressions.Regex.Match(attributes, @"(?<=\s)" + name + @"=""([^""]*)""");
            if (!m.Success)
                return false;
            attributes = attributes[..m.Index] + replacement(m.Groups[1].Value) + attributes[(m.Index + m.Length)..];
            return true;
        }

        if (!Swap("CornerRadius", v => $"StrokeShape=\"RoundRectangle {v}\""))
            added += " StrokeShape=\"RoundRectangle 5\"";
        if (!Swap("BorderColor", v => $"Stroke=\"{v}\"") && !Swap("IsClippedToBounds", _ => "StrokeThickness=\"0\""))
            added += " StrokeThickness=\"0\"";
        Swap("IsClippedToBounds", _ => "");
        Swap("HasShadow", _ => "");
        attributes = System.Text.RegularExpressions.Regex.Replace(attributes, @"[ \t]+(?=\r?\n|$)", "");
        if (!System.Text.RegularExpressions.Regex.IsMatch(attributes, @"\sPadding="""))
            added += " Padding=\"20\"";
        return added + attributes;
    }

    /// <summary>
    /// Renames <c>from="…"</c> to <c>to="…"</c> inside start tags of the given elements (any XML prefix),
    /// and the property elements <c>&lt;Element.from&gt;</c> / <c>&lt;/Element.from&gt;</c>.
    /// </summary>
    private static string RenameAttribute(string text, IReadOnlyCollection<string> elements, string from, string to)
    {
        if (elements.Count == 0 || !text.Contains(from, StringComparison.Ordinal))
            return text;
        var names = string.Join('|', elements.Select(System.Text.RegularExpressions.Regex.Escape));
        var tag = new System.Text.RegularExpressions.Regex(
            @"<(?:[\w.]+:)?(?:" + names + @")(?=[\s/>])[^>]*>",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var attribute = new System.Text.RegularExpressions.Regex(@"(?<=\s)" + from + @"(?=\s*="")",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var propertyElement = new System.Text.RegularExpressions.Regex(
            @"(?<=</?(?:\w+:)?(?:" + names + @")\.)" + from + @"(?=\s*>)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return propertyElement.Replace(tag.Replace(text, m => attribute.Replace(m.Value, to)), to);
    }

    private static string RenameSetterProperty(string text, string targetType, string from, string to)
    {
        if (!text.Contains($"Property=\"{from}\"", StringComparison.Ordinal))
            return text;
        var style = new System.Text.RegularExpressions.Regex(
            @"<Style\b[^>]*TargetType=""(?:\{x:Type\s+)?(?:\w+:)?" + targetType + @"\}?""[^>]*>.*?</Style>",
            System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return style.Replace(text, m => m.Value.Replace($"Property=\"{from}\"", $"Property=\"{to}\"", StringComparison.Ordinal));
    }

    private static int LineAt(string text, int index) => 1 + text.AsSpan(0, index).Count('\n');

    private static void AddGapIfPresent(string text, string token, string message, List<(string, int)> gaps)
    {
        var index = text.IndexOf(token, StringComparison.Ordinal);
        if (index < 0)
            return;
        var line = 1 + text.AsSpan(0, index).Count('\n');
        gaps.Add((message, line));
    }
}
