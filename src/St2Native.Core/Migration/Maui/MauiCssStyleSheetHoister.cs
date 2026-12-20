using System.Globalization;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Applies Xamarin.Forms / MAUI CSS (<c>&lt;StyleSheet Source="…"/&gt;</c>) to the XAML tree as the
/// equivalent attributes (<c>flex-direction: column</c> → <c>Direction="Column"</c>, <c>margin</c> →
/// <c>Margin</c>, …). Runs before the style catalog: inline values beat CSS, and CSS beats <c>Style=</c>.
/// Only simple selectors are supported: <c>.class</c>, <c>#id</c>, <c>Element</c>, <c>^Element</c>, <c>Element.class</c>.
/// </summary>
internal static class MauiCssStyleSheetHoister
{
    private static readonly Regex StyleSheetSource = new(
        @"<StyleSheet\b[^>]*\bSource\s*=\s*""(?<src>[^""]+)""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex Comment = new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Rule = new(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}", RegexOptions.Compiled);
    private static readonly Regex SimpleSelector = new(
        @"^(?<el>\^?[A-Za-z_][A-Za-z0-9_]*)?(?:(?<cls>\.[A-Za-z_][A-Za-z0-9_-]*)|(?<id>#[A-Za-z_][A-Za-z0-9_-]*))?$",
        RegexOptions.Compiled);

    private sealed record CssRule(string? Element, string? Class, string? Id, int Specificity, int Order,
        List<(string Prop, string Value)> Decls);

    public static void Apply(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            var rules = LoadRules(page.XamlFilePath, project.RootDirectory);
            if (rules.Count == 0) continue;
            ApplyTree(page.RootContent, rules);
            ApplyTree(page.FlyoutContent, rules);
            ApplyTree(page.DetailContent, rules);
        }
    }

    private static List<CssRule> LoadRules(string xamlPath, string root)
    {
        var rules = new List<CssRule>();
        if (string.IsNullOrEmpty(xamlPath) || !File.Exists(xamlPath)) return rules;
        var xaml = File.ReadAllText(xamlPath);
        foreach (Match m in StyleSheetSource.Matches(xaml))
        {
            var src = m.Groups["src"].Value.Replace('\\', '/');
            var path = src.StartsWith('/')
                ? Path.Combine(root, src.TrimStart('/'))
                : Path.Combine(Path.GetDirectoryName(xamlPath) ?? root, src);
            if (File.Exists(path))
                Parse(File.ReadAllText(path), rules);
        }
        return rules;
    }

    private static void Parse(string css, List<CssRule> rules)
    {
        css = Comment.Replace(css, "");
        foreach (Match rule in Rule.Matches(css))
        {
            var decls = new List<(string, string)>();
            foreach (var decl in rule.Groups["body"].Value.Split(';'))
            {
                var colon = decl.IndexOf(':');
                if (colon <= 0) continue;
                var prop = decl[..colon].Trim().ToLowerInvariant();
                var value = decl[(colon + 1)..].Trim();
                if (prop.Length > 0 && value.Length > 0)
                    decls.Add((prop, value));
            }
            if (decls.Count == 0) continue;
            foreach (var raw in rule.Groups["sel"].Value.Split(','))
            {
                var sel = SimpleSelector.Match(raw.Trim());
                if (!sel.Success || raw.Trim().Length == 0) continue;
                var el = sel.Groups["el"].Success ? sel.Groups["el"].Value.TrimStart('^') : null;
                var cls = sel.Groups["cls"].Success ? sel.Groups["cls"].Value[1..] : null;
                var id = sel.Groups["id"].Success ? sel.Groups["id"].Value[1..] : null;
                var specificity = (id is null ? 0 : 100) + (cls is null ? 0 : 10) + (el is null ? 0 : 1);
                rules.Add(new CssRule(el, cls, id, specificity, rules.Count, decls));
            }
        }
    }

    private static void ApplyTree(MauiXamlNode? node, List<CssRule> rules)
    {
        if (node is null) return;
        ApplyNode(node, rules);
        foreach (var child in node.Children)
            ApplyTree(child, rules);
        ApplyTree(node.ItemTemplate, rules);
        ApplyTree(node.Header, rules);
        ApplyTree(node.Footer, rules);
    }

    private static void ApplyNode(MauiXamlNode node, List<CssRule> rules)
    {
        var classes = node.Attributes.TryGetValue("StyleClass", out var sc)
            ? sc.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            : [];
        node.Attributes.TryGetValue("StyleId", out var styleId);
        var matched = rules
            .Where(r => (r.Element is null || r.Element.Equals(node.ElementName, StringComparison.OrdinalIgnoreCase))
                        && (r.Class is null || classes.Contains(r.Class, StringComparer.Ordinal))
                        && (r.Id is null || string.Equals(r.Id, styleId, StringComparison.Ordinal)))
            .OrderBy(r => r.Specificity).ThenBy(r => r.Order)
            .ToList();
        if (matched.Count == 0) return;

        var inline = new HashSet<string>(node.Attributes.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var (prop, value) in node.Bindings)
        {
            // Bindings to another element's property ({Reference X}) have no model key to bind; CSS may replace them,
            // except an entry's LineColor, which the interaction hoister links to the entry's visual state.
            if (!value.RawExpression.Contains("Reference", StringComparison.Ordinal) ||
                value.Path.EndsWith("LineColor", StringComparison.Ordinal))
                inline.Add(prop);
        }

        var computed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var margin = new double?[4];
        var padding = new double?[4];
        foreach (var rule in matched)
        {
            foreach (var (prop, value) in rule.Decls)
                Map(prop, value, computed, margin, padding);
        }
        if (margin.Any(v => v is not null)) computed["Margin"] = Thickness(margin);
        if (padding.Any(v => v is not null)) computed["Padding"] = Thickness(padding);

        foreach (var (attr, value) in computed)
        {
            if (inline.Contains(attr)) continue;
            node.Bindings.Remove(attr);
            node.Attributes[attr] = value;
        }
    }

    private static void Map(string prop, string value, Dictionary<string, string> o, double?[] margin, double?[] padding)
    {
        switch (prop)
        {
            case "flex-direction":
                o["Direction"] = value.StartsWith("column", StringComparison.OrdinalIgnoreCase) ? "Column" : "Row";
                break;
            case "flex-wrap":
                o["Wrap"] = value.Equals("nowrap", StringComparison.OrdinalIgnoreCase) ? "NoWrap" : "Wrap";
                break;
            case "justify-content":
                o["JustifyContent"] = FlexKeyword(value);
                break;
            case "align-items":
                o["AlignItems"] = FlexKeyword(value);
                break;
            case "align-content":
                o["AlignContent"] = FlexKeyword(value);
                break;
            case "align-self":
                o["FlexLayout.AlignSelf"] = FlexKeyword(value);
                break;
            case "flex-grow":
                o["FlexLayout.Grow"] = value;
                break;
            case "flex-shrink":
                o["FlexLayout.Shrink"] = value;
                break;
            case "flex-basis":
                o["FlexLayout.Basis"] = value;
                break;
            case "order":
                o["FlexLayout.Order"] = value;
                break;
            case "margin":
                Box(value, margin);
                break;
            case "padding":
                Box(value, padding);
                break;
            case "margin-left": Side(value, margin, 0); break;
            case "margin-top": Side(value, margin, 1); break;
            case "margin-right": Side(value, margin, 2); break;
            case "margin-bottom": Side(value, margin, 3); break;
            case "padding-left": Side(value, padding, 0); break;
            case "padding-top": Side(value, padding, 1); break;
            case "padding-right": Side(value, padding, 2); break;
            case "padding-bottom": Side(value, padding, 3); break;
            case "height": o["HeightRequest"] = Number(value); break;
            case "width": o["WidthRequest"] = Number(value); break;
            case "min-height": o["MinimumHeightRequest"] = Number(value); break;
            case "min-width": o["MinimumWidthRequest"] = Number(value); break;
            case "color": o["TextColor"] = value; break;
            case "background-color":
            case "background":
                o["BackgroundColor"] = value;
                break;
            case "font-size": o["FontSize"] = Number(value); break;
            case "font-family": o["FontFamily"] = value.Trim('"', '\''); break;
            case "font-style":
            case "font-weight":
                if (value is "bold" or "italic" or "700" or "800" or "900")
                    o["FontAttributes"] = value == "italic" ? "Italic" : "Bold";
                break;
            case "text-align":
                o["HorizontalTextAlignment"] = value.ToLowerInvariant() switch
                {
                    "left" or "start" => "Start",
                    "right" or "end" => "End",
                    "center" => "Center",
                    _ => "Start"
                };
                break;
            case "vertical-align":
                o["VerticalTextAlignment"] = value.ToLowerInvariant() switch
                {
                    "top" => "Start",
                    "bottom" => "End",
                    _ => "Center"
                };
                break;
            case "opacity":
                // opacity: 0 is the start frame of an entrance animation that is not migrated.
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var op) && op > 0)
                    o["Opacity"] = value;
                break;
            case "visibility":
                o["IsVisible"] = value.Equals("hidden", StringComparison.OrdinalIgnoreCase)
                                 || value.Equals("collapse", StringComparison.OrdinalIgnoreCase) ? "False" : "True";
                break;
        }
    }

    private static string FlexKeyword(string value) => value.ToLowerInvariant() switch
    {
        "flex-start" or "start" => "Start",
        "flex-end" or "end" => "End",
        "center" => "Center",
        "stretch" => "Stretch",
        "space-between" => "SpaceBetween",
        "space-around" => "SpaceAround",
        "space-evenly" => "SpaceEvenly",
        "baseline" => "Start",
        _ => "Start"
    };

    private static string Number(string value) => value.Trim().Replace("px", "", StringComparison.OrdinalIgnoreCase);

    private static double? Parse(string v) =>
        double.TryParse(Number(v), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    // CSS order is top right bottom left; XAML Thickness is left,top,right,bottom.
    private static void Box(string value, double?[] box)
    {
        var p = value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray();
        if (p.Any(v => v is null)) return;
        (double? t, double? r, double? b, double? l) = p.Length switch
        {
            1 => (p[0], p[0], p[0], p[0]),
            2 => (p[0], p[1], p[0], p[1]),
            3 => (p[0], p[1], p[2], p[1]),
            >= 4 => (p[0], p[1], p[2], p[3]),
            _ => (null, null, null, null)
        };
        if (t is null) return;
        box[0] = l; box[1] = t; box[2] = r; box[3] = b;
    }

    private static void Side(string value, double?[] box, int index)
    {
        if (Parse(value) is { } d) box[index] = d;
    }

    private static string Thickness(double?[] box) =>
        string.Join(",", box.Select(v => (v ?? 0).ToString(CultureInfo.InvariantCulture)));
}
