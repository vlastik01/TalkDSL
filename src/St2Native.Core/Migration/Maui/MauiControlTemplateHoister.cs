using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Bakes MAUI <c>ControlTemplate</c>, <c>TemplateBinding</c>, and ContentView XAML
/// (CardView / CardViewUI / HeaderFooterPage) into the page tree so remigrate emits
/// the templated cards instead of placeholder labels.
/// </summary>
internal static class MauiControlTemplateHoister
{
    private static readonly Regex TemplateBindingRegex = new(
        @"^\{\s*TemplateBinding\s+(?:Path\s*=\s*)?(?<path>[A-Za-z_][A-Za-z0-9_.]*)\s*\}$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HashSet<string> CardTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "CardView", "CardViewUI", "CardViewExpander"
    };

    public static void Apply(MauiProjectInfo project)
    {
        var templates = new Dictionary<string, Dictionary<string, XElement>>(StringComparer.OrdinalIgnoreCase);
        var dataTemplates = new Dictionary<string, Dictionary<string, XElement>>(StringComparer.OrdinalIgnoreCase);
        var implicitTemplates = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var contentViews = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
        var selectors = new Dictionary<string, Dictionary<string, SelectorResource>>(StringComparer.OrdinalIgnoreCase);
        var selectorRules = LoadSelectorRules(project.RootDirectory);

        foreach (var xaml in Directory.GetFiles(project.RootDirectory, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !IsIgnored(project.RootDirectory, f))
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            XDocument doc;
            try { doc = XDocument.Load(xaml, LoadOptions.SetLineInfo); }
            catch { continue; }
            if (doc.Root is null) continue;

            if (doc.Root.Name.LocalName.Equals("ContentView", StringComparison.OrdinalIgnoreCase))
            {
                var visual = doc.Root.Elements().FirstOrDefault(e => !e.Name.LocalName.Contains('.'));
                if (visual is not null)
                    contentViews[doc.Root.Name.LocalName.Equals("ContentView", StringComparison.OrdinalIgnoreCase)
                        ? ClassName(doc.Root) ?? Path.GetFileNameWithoutExtension(xaml)
                        : ClassName(doc.Root) ?? Path.GetFileNameWithoutExtension(xaml)] = visual;
            }

            foreach (var dict in ResourceDictionaries(doc.Root))
            {
                foreach (var child in dict.Elements())
                {
                    var key = child.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value;
                    if (string.IsNullOrWhiteSpace(key))
                        continue;
                    if (child.Name.LocalName.Equals("ControlTemplate", StringComparison.OrdinalIgnoreCase))
                    {
                        var visual = child.Elements().FirstOrDefault(e => !e.Name.LocalName.Contains('.'));
                        if (visual is not null)
                            Bucket(templates, xaml)[key] = visual;
                    }
                    else if (child.Name.LocalName.Equals("DataTemplate", StringComparison.OrdinalIgnoreCase))
                    {
                        var visual = child.Elements().FirstOrDefault(e => !e.Name.LocalName.Contains('.'));
                        if (visual is not null)
                            Bucket(dataTemplates, xaml)[key] = visual;
                    }
                    else if (child.Name.LocalName.EndsWith("DataTemplateSelector", StringComparison.OrdinalIgnoreCase) ||
                             child.Attributes().Any(a => a.Name.LocalName is "ValidTemplate" or "InvalidTemplate"))
                    {
                        var validKey = MauiStyleCatalog.ExtractResourceKey(
                            child.Attributes().FirstOrDefault(a => a.Name.LocalName == "ValidTemplate")?.Value ?? "");
                        var invalidKey = MauiStyleCatalog.ExtractResourceKey(
                            child.Attributes().FirstOrDefault(a => a.Name.LocalName == "InvalidTemplate")?.Value ?? "");
                        if (!string.IsNullOrWhiteSpace(validKey) && !string.IsNullOrWhiteSpace(invalidKey))
                        {
                            if (!selectors.TryGetValue(xaml, out var bucket))
                            {
                                bucket = new Dictionary<string, SelectorResource>(StringComparer.OrdinalIgnoreCase);
                                selectors[xaml] = bucket;
                            }
                            bucket[key] = new SelectorResource(child.Name.LocalName, validKey, invalidKey);
                        }
                    }
                }

                foreach (var style in dict.Elements().Where(e => e.Name.LocalName.Equals("Style", StringComparison.OrdinalIgnoreCase)))
                {
                    var target = style.Attribute("TargetType")?.Value;
                    if (string.IsNullOrWhiteSpace(target) || style.Attribute("Key") is not null)
                        continue;
                    var setter = style.Elements().FirstOrDefault(e =>
                        e.Name.LocalName.Equals("Setter", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(e.Attribute("Property")?.Value, "ControlTemplate", StringComparison.OrdinalIgnoreCase));
                    var templateKey = MauiStyleCatalog.ExtractResourceKey(setter?.Attribute("Value")?.Value ?? "");
                    if (string.IsNullOrWhiteSpace(templateKey))
                        continue;
                    var leaf = target.Contains(':') ? target[(target.LastIndexOf(':') + 1)..] : target;
                    if (!implicitTemplates.TryGetValue(xaml, out var map))
                    {
                        map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        implicitTemplates[xaml] = map;
                    }
                    map[leaf] = templateKey;
                }
            }
        }

        foreach (var page in project.Pages)
        {
            var relative = Path.GetRelativePath(project.RootDirectory, page.XamlFilePath);
            implicitTemplates.TryGetValue(page.XamlFilePath, out var pageImplicit);
            var pageTemplates = LookupBucket(templates, page.XamlFilePath);
            // Application DataTemplates (App.xaml AnimalTemplate) are visible to every page.
            var pageDataTemplates = MergeResourceBuckets(dataTemplates, page.XamlFilePath);
            selectors.TryGetValue(page.XamlFilePath, out var pageSelectors);
            pageSelectors ??= new Dictionary<string, SelectorResource>(StringComparer.OrdinalIgnoreCase);

            if (page.RootContent is not null)
            {
                // ContentPage whose only child is a ContentView (AnimalDetailView) must expand
                // that root. ExpandTree only walks children, so a root ContentView stayed a placeholder.
                if (contentViews.ContainsKey(page.RootContent.ElementName))
                {
                    var expandedRoot = ExpandContentViewTemplate(
                        page.RootContent, relative, contentViews, project.Diagnostics);
                    if (expandedRoot is not null)
                        page.RootContent = expandedRoot;
                }
                if (CardTypes.Contains(page.RootContent.ElementName))
                {
                    var expandedRoot = ExpandCard(page.RootContent, page, relative, pageTemplates, pageImplicit, contentViews, project.Diagnostics);
                    if (expandedRoot is not null)
                        page.RootContent = expandedRoot;
                }
                ExpandTree(page.RootContent, page, relative, pageTemplates, pageDataTemplates, pageSelectors, selectorRules, pageImplicit, contentViews, project.Diagnostics);
                if (page.RootContent.ItemTemplate is not null)
                    ExpandTree(page.RootContent.ItemTemplate, page, relative, pageTemplates, pageDataTemplates, pageSelectors, selectorRules, pageImplicit, contentViews, project.Diagnostics);
                if (page.RootContent.InvalidItemTemplate is not null)
                    ExpandTree(page.RootContent.InvalidItemTemplate, page, relative, pageTemplates, pageDataTemplates, pageSelectors, selectorRules, pageImplicit, contentViews, project.Diagnostics);
            }

            WrapHeaderFooter(page, relative, MergeBuckets(templates), project.Diagnostics);
        }
    }

    private static void WrapHeaderFooter(
        MauiPageInfo page,
        string relative,
        Dictionary<string, XElement> templates,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var rootName = page.RootElementName ?? "";
        var isHeaderFooter = rootName.Equals("HeaderFooterPage", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(page.ControlTemplateKey, "SecondaryColorTemplate", StringComparison.OrdinalIgnoreCase);
        if (!isHeaderFooter || page.RootContent is null)
            return;

        page.UsesHeaderFooterChrome = true;
        if (!string.IsNullOrWhiteSpace(page.CodeBehindFilePath) && File.Exists(page.CodeBehindFilePath))
        {
            var code = File.ReadAllText(page.CodeBehindFilePath);
            page.RewritesThemeLabel = code.Contains("GetTemplateChild", StringComparison.Ordinal) &&
                                      code.Contains("changeThemeLabel", StringComparison.Ordinal);
        }

        var key = page.ControlTemplateKey ?? "SecondaryColorTemplate";
        if (!templates.TryGetValue(key, out var visual) &&
            !templates.TryGetValue("SecondaryColorTemplate", out visual))
            return;

        var chrome = MauiXamlParser.ParseElement(visual, relative, diagnostics);
        BakeTemplate(chrome, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HeaderText"] = page.HeaderText ?? ""
        }, new Dictionary<string, MauiBinding>(StringComparer.OrdinalIgnoreCase));
        ReplaceContentPresenter(chrome, page.RootContent);
        StampThemeChrome(chrome, page);
        // MAUI Grid default RowSpacing is 0. Star header/body/footer must meet flush.
        if (!chrome.Attributes.ContainsKey("RowSpacing"))
            chrome.Attributes["RowSpacing"] = "0";
        page.RootContent = chrome;
    }

    private static void StampThemeChrome(MauiXamlNode node, MauiPageInfo page)
    {
        if (node.Attributes.TryGetValue("Name", out var name) &&
            name.Equals("changeThemeLabel", StringComparison.OrdinalIgnoreCase))
        {
            node.HoistedEventCommands["onTap"] = "changeTheme";
            if (page.RewritesThemeLabel)
                node.Attributes["ssThemeToggleLabel"] = "true";
        }
        foreach (var child in node.Children)
            StampThemeChrome(child, page);
    }

    private static void ReplaceContentPresenter(MauiXamlNode node, MauiXamlNode content)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            if (node.Children[i].ElementName.Equals("ContentPresenter", StringComparison.OrdinalIgnoreCase))
            {
                var slot = node.Children[i];
                content.GridRow = slot.GridRow;
                content.GridColumn = slot.GridColumn;
                content.GridRowSpan = slot.GridRowSpan;
                content.GridColumnSpan = slot.GridColumnSpan;
                node.Children[i] = content;
                return;
            }
            ReplaceContentPresenter(node.Children[i], content);
        }
    }

    private static void ExpandTree(
        MauiXamlNode node,
        MauiPageInfo page,
        string relative,
        Dictionary<string, XElement> templates,
        Dictionary<string, XElement> dataTemplates,
        Dictionary<string, SelectorResource> selectors,
        Dictionary<string, SelectorRule> selectorRules,
        Dictionary<string, string>? pageImplicit,
        Dictionary<string, XElement> contentViews,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        if (node.Attributes.TryGetValue("ItemTemplate", out var itemTemplateMarkup))
        {
            var key = MauiStyleCatalog.ExtractResourceKey(itemTemplateMarkup);
            if (!string.IsNullOrWhiteSpace(key) && dataTemplates.TryGetValue(key, out var visual))
            {
                node.HasItemTemplate = true;
                node.ItemTemplate = MauiXamlParser.ParseElement(visual, relative, diagnostics);
            }
            else if (!string.IsNullOrWhiteSpace(key) &&
                     selectors.TryGetValue(key, out var selector) &&
                     dataTemplates.TryGetValue(selector.ValidKey, out var validVisual) &&
                     dataTemplates.TryGetValue(selector.InvalidKey, out var invalidVisual))
            {
                node.HasItemTemplate = true;
                node.ItemTemplate = MauiXamlParser.ParseElement(validVisual, relative, diagnostics);
                node.InvalidItemTemplate = MauiXamlParser.ParseElement(invalidVisual, relative, diagnostics);
                if (selectorRules.TryGetValue(selector.TypeName, out var rule))
                {
                    node.TemplateSelectorMinYear = rule.MinYear;
                    node.TemplateSelectorYearKey = rule.YearKey;
                }
                else
                {
                    node.TemplateSelectorMinYear = 1980;
                    node.TemplateSelectorYearKey = "dateOfBirthYear";
                }
            }
        }

        node.ItemTemplate = ExpandContentViewTemplate(node.ItemTemplate, relative, contentViews, diagnostics);
        node.InvalidItemTemplate = ExpandContentViewTemplate(node.InvalidItemTemplate, relative, contentViews, diagnostics);

        if (node.ItemTemplate is not null)
        {
            if (CardTypes.Contains(node.ItemTemplate.ElementName))
            {
                var expandedItem = ExpandCard(node.ItemTemplate, page, relative, templates, pageImplicit, contentViews, diagnostics);
                if (expandedItem is not null)
                    node.ItemTemplate = expandedItem;
            }
            ExpandTree(node.ItemTemplate, page, relative, templates, dataTemplates, selectors, selectorRules, pageImplicit, contentViews, diagnostics);
        }

        if (node.InvalidItemTemplate is not null)
        {
            if (CardTypes.Contains(node.InvalidItemTemplate.ElementName))
            {
                var expandedInvalid = ExpandCard(node.InvalidItemTemplate, page, relative, templates, pageImplicit, contentViews, diagnostics);
                if (expandedInvalid is not null)
                    node.InvalidItemTemplate = expandedInvalid;
            }
            ExpandTree(node.InvalidItemTemplate, page, relative, templates, dataTemplates, selectors, selectorRules, pageImplicit, contentViews, diagnostics);
        }

        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (contentViews.ContainsKey(child.ElementName))
            {
                var expandedView = ExpandContentViewTemplate(child, relative, contentViews, diagnostics);
                if (expandedView is not null)
                {
                    node.Children[i] = expandedView;
                    child = expandedView;
                }
            }
            if (CardTypes.Contains(child.ElementName))
            {
                var expanded = ExpandCard(child, page, relative, templates, pageImplicit, contentViews, diagnostics);
                if (expanded is not null)
                {
                    expanded.GridRow = child.GridRow;
                    expanded.GridColumn = child.GridColumn;
                    expanded.GridRowSpan = child.GridRowSpan;
                    expanded.GridColumnSpan = child.GridColumnSpan;
                    node.Children[i] = expanded;
                    child = expanded;
                }
            }
            ExpandTree(child, page, relative, templates, dataTemplates, selectors, selectorRules, pageImplicit, contentViews, diagnostics);
        }
    }

    private static MauiXamlNode? ExpandContentViewTemplate(
        MauiXamlNode? template,
        string relative,
        Dictionary<string, XElement> contentViews,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        if (template is null || !contentViews.TryGetValue(template.ElementName, out var visual))
            return template;
        var expanded = MauiXamlParser.ParseElement(visual, relative, diagnostics);
        expanded.GridRow = template.GridRow;
        expanded.GridColumn = template.GridColumn;
        expanded.GridRowSpan = template.GridRowSpan;
        expanded.GridColumnSpan = template.GridColumnSpan;
        return expanded;
    }

    private static MauiXamlNode? ExpandCard(
        MauiXamlNode card,
        MauiPageInfo page,
        string relative,
        Dictionary<string, XElement> templates,
        Dictionary<string, string>? pageImplicit,
        Dictionary<string, XElement> contentViews,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        XElement? visual = null;
        var templateKey = card.Attributes.TryGetValue("ControlTemplate", out var markup)
            ? MauiStyleCatalog.ExtractResourceKey(markup)
            : null;
        if (string.IsNullOrWhiteSpace(templateKey) &&
            pageImplicit is not null &&
            pageImplicit.TryGetValue(card.ElementName, out var implicitKey))
            templateKey = implicitKey;

        if (!string.IsNullOrWhiteSpace(templateKey))
            templates.TryGetValue(templateKey, out visual);
        if (visual is null && contentViews.TryGetValue(card.ElementName, out var contentVisual))
            visual = contentVisual;
        if (visual is null)
            return null;

        var expanded = MauiXamlParser.ParseElement(visual, relative, diagnostics);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in card.Attributes)
            values[pair.Key] = pair.Value;
        ApplyCardDefaults(values);
        BakeTemplate(expanded, values, card.Bindings);
        return expanded;
    }

    private static void ApplyCardDefaults(Dictionary<string, string> values)
    {
        if (!values.ContainsKey("CardColor"))
            values["CardColor"] = "{AppThemeBinding Light=#FFFFFF, Dark=#1D1B27}";
        if (!values.ContainsKey("BorderColor"))
            values["BorderColor"] = "{AppThemeBinding Light=#948EA8, Dark=#6E6982}";
        if (!values.ContainsKey("IconBackgroundColor"))
            values["IconBackgroundColor"] = "{AppThemeBinding Light=#EFEDF6, Dark=#2A2737}";
    }

    private static void BakeTemplate(
        MauiXamlNode node,
        Dictionary<string, string> values,
        Dictionary<string, MauiBinding> bindings)
    {
        foreach (var key in node.Attributes.Keys.ToList())
        {
            var raw = node.Attributes[key];
            var path = TemplatePath(raw);
            if (path is null)
            {
                if (TryComplexBindingPath(raw, out var complexPath))
                    node.Bindings[key] = new MauiBinding(complexPath, null, null, raw);
                continue;
            }
            ApplyBoundValue(node, key, path, values, bindings);
            if (node.Attributes.TryGetValue(key, out var leftover) && TemplatePath(leftover) is not null)
                node.Attributes[key] = "";
        }

        foreach (var key in node.Bindings.Keys.ToList())
        {
            var path = node.Bindings[key].Path;
            if (string.IsNullOrWhiteSpace(path) || path == ".")
                continue;
            if (!values.ContainsKey(path) && !bindings.ContainsKey(path))
                continue;
            ApplyBoundValue(node, key, path, values, bindings);
        }

        if (node.Attributes.TryGetValue("CommandParameter", out var parameterMarkup))
        {
            var path = TemplatePath(parameterMarkup);
            if (path is not null)
                ApplyBoundValue(node, "CommandParameter", path, values, bindings);
        }

        foreach (var child in node.Children)
            BakeTemplate(child, values, bindings);
    }

    private static void ApplyBoundValue(
        MauiXamlNode node,
        string property,
        string path,
        Dictionary<string, string> values,
        Dictionary<string, MauiBinding> bindings)
    {
        if (bindings.TryGetValue(path, out var binding))
        {
            node.Bindings[property] = binding;
            node.Attributes.Remove(property);
            return;
        }
        if (values.TryGetValue(path, out var value))
        {
            node.Attributes[property] = value;
            node.Bindings.Remove(property);
        }
    }

    private static string? TemplatePath(string raw)
    {
        var match = TemplateBindingRegex.Match(raw.Trim());
        return match.Success ? match.Groups["path"].Value : null;
    }

    private static bool TryComplexBindingPath(string raw, out string path)
    {
        path = "";
        if (!raw.TrimStart().StartsWith("{Binding", StringComparison.OrdinalIgnoreCase))
            return false;
        var match = Regex.Match(raw, @"\bPath\s*=\s*(?<path>[A-Za-z_][A-Za-z0-9_.]*)");
        if (!match.Success)
            return false;
        path = match.Groups["path"].Value;
        return true;
    }

    private static Dictionary<string, XElement> Bucket(
        Dictionary<string, Dictionary<string, XElement>> map,
        string file)
    {
        if (!map.TryGetValue(file, out var bucket))
        {
            bucket = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            map[file] = bucket;
        }
        return bucket;
    }

    private static Dictionary<string, XElement> LookupBucket(
        Dictionary<string, Dictionary<string, XElement>> map,
        string file)
        => map.TryGetValue(file, out var bucket)
            ? bucket
            : new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, XElement> MergeBuckets(
        Dictionary<string, Dictionary<string, XElement>> map)
    {
        var merged = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var bucket in map.Values)
        {
            foreach (var pair in bucket)
                merged[pair.Key] = pair.Value;
        }
        return merged;
    }

    /// <summary>
    /// App.xaml / Application.Resources first, then the page dictionary so a page key wins.
    /// </summary>
    private static Dictionary<string, XElement> MergeResourceBuckets(
        Dictionary<string, Dictionary<string, XElement>> map,
        string pageFile)
    {
        var merged = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in map)
        {
            if (!Path.GetFileName(pair.Key).Equals("App.xaml", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var item in pair.Value)
                merged[item.Key] = item.Value;
        }
        if (map.TryGetValue(pageFile, out var pageBucket))
        {
            foreach (var item in pageBucket)
                merged[item.Key] = item.Value;
        }
        return merged;
    }

    private static IEnumerable<XElement> ResourceDictionaries(XElement root)
    {
        foreach (var child in root.Elements())
        {
            var local = child.Name.LocalName;
            if (local.Equals("ResourceDictionary", StringComparison.Ordinal) ||
                local.EndsWith(".Resources", StringComparison.Ordinal))
            {
                foreach (var nested in child.Elements())
                {
                    if (nested.Name.LocalName.Equals("ResourceDictionary", StringComparison.Ordinal))
                        yield return nested;
                    else
                        yield return child;
                }
                if (!child.Elements().Any())
                    yield return child;
            }
        }
    }

    private static string? ClassName(XElement root)
    {
        var cls = root.Attributes().FirstOrDefault(a => a.Name.LocalName == "Class")?.Value;
        return string.IsNullOrWhiteSpace(cls) ? null : cls.Split('.').Last();
    }

    private static Dictionary<string, SelectorRule> LoadSelectorRules(string root)
    {
        var rules = new Dictionary<string, SelectorRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(root, "*DataTemplateSelector.cs", SearchOption.AllDirectories)
                     .Where(f => !IsIgnored(root, f)))
        {
            var text = File.ReadAllText(file);
            var type = Path.GetFileNameWithoutExtension(file);
            var year = Regex.Match(text, @"\.Year\s*>=\s*(?<year>\d+)");
            var minYear = year.Success && int.TryParse(year.Groups["year"].Value, out var parsed) ? parsed : 1980;
            var yearKey = text.Contains("DateOfBirth", StringComparison.Ordinal) ? "dateOfBirthYear" : "year";
            rules[type] = new SelectorRule(minYear, yearKey);
        }
        return rules;
    }

    private readonly record struct SelectorResource(string TypeName, string ValidKey, string InvalidKey);
    private readonly record struct SelectorRule(int MinYear, string YearKey);

    private static bool IsIgnored(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
        return rel.Split('/').Any(s =>
            s.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
            s.Equals(".git", StringComparison.OrdinalIgnoreCase));
    }
}
