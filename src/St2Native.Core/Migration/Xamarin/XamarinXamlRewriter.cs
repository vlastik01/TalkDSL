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

    public static (string? NewText, List<(string Message, int Line)> Gaps) Rewrite(string text)
    {
        var gaps = new List<(string, int)>();
        var updated = text;
        foreach (var (from, to) in Replacements)
            updated = updated.Replace(from, to, StringComparison.Ordinal);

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
