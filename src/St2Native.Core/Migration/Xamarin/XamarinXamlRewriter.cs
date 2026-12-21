using System.Text;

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
        updated = UseNestedTypeSeparator(updated);
        updated = OnPlatformAttributesToOnElements(updated);
        updated = IosShadowSettersToShadow(updated);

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

    private static readonly System.Text.RegularExpressions.Regex TypeArguments = new(
        @"(?<=\bx:TypeArguments="")[^""]*(?="")", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// <c>local:Outer.Inner</c> → <c>local:Outer+Inner</c> in <c>x:TypeArguments</c>. Xamarin accepted the dot; the MAUI XAML
    /// source generator needs the CLR nested-type separator. After an xmlns prefix a dot can only mean nesting.
    /// </summary>
    private static string UseNestedTypeSeparator(string text) =>
        TypeArguments.Replace(text, m => string.Join(",", m.Value.Split(',').Select(arg =>
        {
            var colon = arg.IndexOf(':');
            return colon < 0 || arg[..colon].Trim() == "x" ? arg : arg[..(colon + 1)] + arg[(colon + 1)..].Replace('.', '+');
        })));

    private static readonly System.Text.RegularExpressions.Regex OnPlatformElement = new(
        @"<OnPlatform\b(?<attrs>[^>]*?)(?<close>/?)>", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex PlatformAttribute = new(
        @"\s+(?<platform>Android|iOS|UWP|macOS|WinPhone)=""(?<value>[^""]*)""", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// <c>&lt;OnPlatform x:TypeArguments="x:String" Android="a" iOS="b" /&gt;</c> → <c>&lt;On Platform="…" Value="…" /&gt;</c> children.
    /// MAUI's <c>OnPlatform&lt;T&gt;</c> dropped the per-platform properties, so the attribute form resolves to null at run time
    /// (the <c>{OnPlatform Android=…}</c> markup extension still has them and is left alone).
    /// </summary>
    private static string OnPlatformAttributesToOnElements(string text)
    {
        if (!text.Contains("<OnPlatform", StringComparison.Ordinal))
            return text;
        return OnPlatformElement.Replace(text, m =>
        {
            var attrs = m.Groups["attrs"].Value;
            var platforms = PlatformAttribute.Matches(attrs);
            if (platforms.Count == 0)
                return m.Value;
            var lineStart = text.LastIndexOf('\n', m.Index) + 1;
            var indent = new string(text[lineStart..m.Index].TakeWhile(char.IsWhiteSpace).ToArray());
            var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var children = new StringBuilder();
            foreach (System.Text.RegularExpressions.Match p in platforms)
            {
                var platform = p.Groups["platform"].Value switch { "UWP" => "WinUI", "macOS" => "MacCatalyst", var name => name };
                if (platform != "WinPhone")
                    children.Append($"{newline}{indent}  <On Platform=\"{platform}\" Value=\"{p.Groups["value"].Value}\" />");
            }
            var kept = PlatformAttribute.Replace(attrs, "").TrimEnd();
            return m.Groups["close"].Value.Length > 0
                ? $"<OnPlatform{kept}>{children}{newline}{indent}</OnPlatform>"
                : $"<OnPlatform{kept}>{children}";
        });
    }

    private static readonly System.Text.RegularExpressions.Regex StyleBlock = new(
        @"<Style\b[^>]*(?<!/)>.*?</Style>", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex IosShadowSetter = new(
        @"(?<indent>[ \t]*)<Setter\s+Property=""(?:\w+:)?VisualElement\.(?<name>IsShadowEnabled|ShadowColor|ShadowOffset|ShadowOpacity|ShadowRadius)""\s*(?:Value=""(?<value>[^""]*)""\s*/>|>\s*(?<content>[^<]*?)\s*</Setter>)[ \t]*(?:\r?\n)?",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// iOS-specific shadow setters (<c>ios:VisualElement.IsShadowEnabled</c>, <c>ShadowColor</c>, …) compile in MAUI but do nothing;
    /// a style that enables them gets one cross-platform <c>Shadow</c> setter instead (iOS defaults: opacity 0.5, radius 10).
    /// </summary>
    private static string IosShadowSettersToShadow(string text)
    {
        if (!text.Contains("VisualElement.IsShadowEnabled", StringComparison.Ordinal))
            return text;
        return StyleBlock.Replace(text, style =>
        {
            var setters = IosShadowSetter.Matches(style.Value);
            var values = setters.ToDictionary(s => s.Groups["name"].Value,
                s => s.Groups["value"].Success ? s.Groups["value"].Value : s.Groups["content"].Value.Trim());
            if (!values.TryGetValue("IsShadowEnabled", out var enabled) || !enabled.Equals("true", StringComparison.OrdinalIgnoreCase))
                return style.Value;
            var indent = setters[0].Groups["indent"].Value;
            var newline = style.Value.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var shadow = $"<Shadow Brush=\"{values.GetValueOrDefault("ShadowColor", "Black")}\""
                + (values.TryGetValue("ShadowOffset", out var offset) ? $" Offset=\"{offset}\"" : "")
                + $" Opacity=\"{values.GetValueOrDefault("ShadowOpacity", "0.5")}\""
                + $" Radius=\"{values.GetValueOrDefault("ShadowRadius", "10")}\" />";
            var replacement = $"{indent}<Setter Property=\"Shadow\">{newline}{indent}  {shadow}{newline}{indent}</Setter>{newline}";
            var first = true;
            return IosShadowSetter.Replace(style.Value, _ =>
            {
                if (!first)
                    return "";
                first = false;
                return replacement;
            });
        });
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
