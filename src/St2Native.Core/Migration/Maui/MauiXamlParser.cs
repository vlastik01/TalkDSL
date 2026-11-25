using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

public static class MauiXamlParser
{
    private static readonly Regex BindingInnerRegex = new(
        @"^\{\s*Binding\s*(?<inner>.*?)\s*\}$",
        RegexOptions.Compiled | RegexOptions.Singleline);

    public static MauiPageInfo? ParsePage(
        string xamlPath,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Load(xamlPath, LoadOptions.SetLineInfo);
        }
        catch (Exception ex)
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                relativePath,
                null,
                "XamlParse",
                $"Failed to parse XAML file: {ex.Message}"));
            return null;
        }

        var root = doc.Root;
        if (root is null) return null;

        if (root.Name.LocalName.Equals("FlyoutPage", StringComparison.Ordinal))
            return ParseFlyoutPage(root, xamlPath, relativePath, diagnostics);

        // Only migrate ContentPage roots in MVP; report ResourceDictionary / Shell / Views.
        if (!root.Name.LocalName.Equals("ContentPage", StringComparison.Ordinal))
        {
            if (!root.Name.LocalName.Equals("ResourceDictionary", StringComparison.Ordinal) &&
                !root.Name.LocalName.Equals("Application", StringComparison.Ordinal))
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    relativePath,
                    GetLine(root),
                    root.Name.LocalName,
                    $"Skipping XAML root <{root.Name.LocalName}>; MVP migrates <ContentPage> roots."));
            }
            return null;
        }

        var xClass = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "Class")?.Value;
        var pageName = !string.IsNullOrWhiteSpace(xClass)
            ? xClass.Split('.').Last()
            : Path.GetFileNameWithoutExtension(xamlPath);

        var dataType = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "DataType")?.Value;

        string? bindingContextType = null;
        var bcElement = root.Elements()
            .FirstOrDefault(e => e.Name.LocalName == "ContentPage.BindingContext");
        if (bcElement is not null)
        {
            bindingContextType = bcElement.Elements().FirstOrDefault()?.Name.LocalName;
        }

        // Locate visual content child (ignoring ContentPage.Resources, ContentPage.BindingContext, ToolbarItems, etc.).
        XElement? contentElement = null;
        foreach (var child in root.Elements())
        {
            if (child.Name.LocalName == "ContentPage.Content")
            {
                contentElement = child.Elements().FirstOrDefault();
                break;
            }
            if (child.Name.LocalName.Contains('.'))
            {
                if (child.Name.LocalName == "ContentPage.Resources")
                {
                    diagnostics.Add(new MauiMigrationDiagnostic(
                        MauiDiagnosticSeverity.Warning,
                        relativePath,
                        GetLine(child),
                        "ContentPage.Resources",
                        "Page-level XAML Resources/Styles/Converters are not automatically converted; inline visual styles are preserved."));
                }
                continue;
            }
            contentElement = child;
            break;
        }

        var page = new MauiPageInfo
        {
            PageName = pageName,
            XamlFilePath = xamlPath,
            ExplicitDataType = dataType,
            ExplicitBindingContextType = bindingContextType
        };

        if (contentElement is not null)
        {
            page.RootContent = ParseElement(contentElement, relativePath, diagnostics);
        }
        else
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                relativePath,
                GetLine(root),
                pageName,
                "ContentPage has no visual content child; emitting an empty VerticalStack."));
        }

        return page;
    }

    private static MauiPageInfo ParseFlyoutPage(
        XElement root,
        string xamlPath,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var xClass = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "Class")?.Value;
        var pageName = !string.IsNullOrWhiteSpace(xClass)
            ? xClass.Split('.').Last()
            : Path.GetFileNameWithoutExtension(xamlPath);

        var page = new MauiPageInfo
        {
            PageName = pageName,
            XamlFilePath = xamlPath
        };

        var flyoutNode = new MauiXamlNode
        {
            ElementName = "FlyoutPage",
            SourceFile = relativePath,
            Line = GetLine(root)
        };

        var flyout = FindPropertyContent(root, "Flyout");
        var detail = FindPropertyContent(root, "Detail");
        if (flyout is not null)
            flyoutNode.Children.Add(UnwrapPageVisual(flyout, relativePath, diagnostics, "flyout"));
        else
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                relativePath,
                GetLine(root),
                "FlyoutPage.Flyout",
                "FlyoutPage has no Flyout pane; emitted an empty menu placeholder."));
            flyoutNode.Children.Add(Placeholder("Empty flyout", relativePath, GetLine(root)));
        }

        if (detail is not null)
            flyoutNode.Children.Add(UnwrapPageVisual(detail, relativePath, diagnostics, "detail"));
        else
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                relativePath,
                GetLine(root),
                "FlyoutPage.Detail",
                "FlyoutPage has no Detail pane; emitted an empty detail placeholder."));
            flyoutNode.Children.Add(Placeholder("Empty detail", relativePath, GetLine(root)));
        }

        page.RootContent = flyoutNode;
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            relativePath,
            GetLine(root),
            "FlyoutPage",
            "FlyoutPage lowered to HorizontalStack flyout (first child = menu, second child = detail). NavigationPage chrome is not preserved."));
        return page;
    }

    private static XElement? FindPropertyElement(XElement parent, string property)
        => parent.Elements().FirstOrDefault(e =>
            e.Name.LocalName.Equals(property, StringComparison.OrdinalIgnoreCase) ||
            e.Name.LocalName.EndsWith("." + property, StringComparison.OrdinalIgnoreCase));

    private static XElement? FindPropertyContent(XElement parent, string property)
        => FindPropertyElement(parent, property)?.Elements().FirstOrDefault();

    private static MauiXamlNode UnwrapPageVisual(
        XElement el,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        string role)
    {
        var name = el.Name.LocalName;
        if (name.Equals("NavigationPage", StringComparison.Ordinal))
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                relativePath,
                GetLine(el),
                "NavigationPage",
                $"Flyout {role} NavigationPage is unwrapped; toolbar and navigation stack are not migrated."));
            var argHost = el.Elements().FirstOrDefault(e => e.Name.LocalName.Contains("Arguments", StringComparison.Ordinal));
            var inner = argHost?.Elements().FirstOrDefault() ?? el.Elements().FirstOrDefault(e => !e.Name.LocalName.Contains('.'));
            if (inner is null)
                return Placeholder("Empty NavigationPage", relativePath, GetLine(el));
            return UnwrapPageVisual(inner, relativePath, diagnostics, role);
        }

        if (name.Equals("ContentPage", StringComparison.Ordinal) || name.Equals("ContentView", StringComparison.Ordinal))
        {
            var contentHost = el.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith(".Content", StringComparison.Ordinal));
            var content = contentHost?.Elements().FirstOrDefault()
                ?? el.Elements().FirstOrDefault(e => !e.Name.LocalName.Contains('.'));
            var visual = content is null
                ? Placeholder("Empty page", relativePath, GetLine(el))
                : ParseElement(content, relativePath, diagnostics);

            var title = el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Title")?.Value;
            if (string.IsNullOrWhiteSpace(title))
                return visual;

            var stack = new MauiXamlNode
            {
                ElementName = "VerticalStackLayout",
                SourceFile = relativePath,
                Line = GetLine(el)
            };
            stack.Attributes["Spacing"] = "8";
            var titleLabel = new MauiXamlNode
            {
                ElementName = "Label",
                SourceFile = relativePath,
                Line = GetLine(el)
            };
            titleLabel.Attributes["Text"] = title;
            titleLabel.Attributes["FontSize"] = "22";
            titleLabel.Attributes["FontAttributes"] = "Bold";
            stack.Children.Add(titleLabel);
            stack.Children.Add(visual);
            return stack;
        }

        return ParseElement(el, relativePath, diagnostics);
    }

    private static MauiXamlNode Placeholder(string text, string relativePath, int line)
    {
        var node = new MauiXamlNode
        {
            ElementName = "Label",
            SourceFile = relativePath,
            Line = line
        };
        node.Attributes["Text"] = text;
        return node;
    }

    private static MauiXamlNode ParseElement(
        XElement el,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var node = new MauiXamlNode
        {
            ElementName = el.Name.LocalName,
            SourceFile = relativePath,
            Line = GetLine(el)
        };

        foreach (var attr in el.Attributes())
        {
            if (attr.IsNamespaceDeclaration) continue;

            var localName = attr.Name.LocalName;
            var val = attr.Value.Trim();

            if (localName == "Grid.Row" && int.TryParse(val, out var row))
            {
                node.GridRow = row;
                continue;
            }
            if (localName == "Grid.Column" && int.TryParse(val, out var col))
            {
                node.GridColumn = col;
                continue;
            }

            if (TryParseBinding(val, out var binding))
            {
                node.Bindings[localName] = binding;
            }
            else if (val.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase) ||
                     val.StartsWith("{DynamicResource", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    relativePath,
                    node.Line,
                    $"{node.ElementName}.{localName}",
                    $"Markup extension '{val}' is not resolved in MVP; attribute omitted."));
            }
            else
            {
                node.Attributes[localName] = val;
            }
        }

        foreach (var child in el.Elements())
        {
            var childName = child.Name.LocalName;
            if (childName.Contains('.'))
            {
                var propName = childName[(childName.IndexOf('.') + 1)..];
                if (propName.Equals("ItemTemplate", StringComparison.OrdinalIgnoreCase))
                {
                    node.HasItemTemplate = true;
                }
                else if (propName.Equals("Content", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("Children", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var grand in child.Elements())
                        node.Children.Add(ParseElement(grand, relativePath, diagnostics));
                }
                else if (propName.Equals("StrokeShape", StringComparison.OrdinalIgnoreCase))
                {
                    var rr = child.Elements().FirstOrDefault(e => e.Name.LocalName == "RoundRectangle");
                    var cr = rr?.Attribute("CornerRadius")?.Value;
                    if (!string.IsNullOrWhiteSpace(cr))
                        node.Attributes["CornerRadius"] = cr;
                }
                continue;
            }

            node.Children.Add(ParseElement(child, relativePath, diagnostics));
        }

        return node;
    }

    public static bool TryParseBinding(string rawValue, out MauiBinding binding)
    {
        binding = null!;
        var m = BindingInnerRegex.Match(rawValue.Trim());
        if (!m.Success) return false;

        var inner = m.Groups["inner"].Value.Trim();
        var tokens = SplitMarkupArguments(inner);

        string path = ".";
        string? stringFormat = null;
        string? mode = null;

        for (int i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i].Trim();
            if (string.IsNullOrEmpty(tok)) continue;

            var eqIdx = FindUnquotedChar(tok, '=');
            if (eqIdx < 0)
            {
                if (i == 0) path = Unquote(tok);
            }
            else
            {
                var key = tok[..eqIdx].Trim();
                var val = Unquote(tok[(eqIdx + 1)..].Trim());
                if (key.Equals("Path", StringComparison.OrdinalIgnoreCase))
                    path = val;
                else if (key.Equals("StringFormat", StringComparison.OrdinalIgnoreCase))
                    stringFormat = val;
                else if (key.Equals("Mode", StringComparison.OrdinalIgnoreCase))
                    mode = val;
            }
        }

        binding = new MauiBinding(path, stringFormat, mode, rawValue.Trim());
        return true;
    }

    private static List<string> SplitMarkupArguments(string text)
    {
        var parts = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inSingle = false;
        bool inDouble = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'' && !inDouble) { inSingle = !inSingle; current.Append(c); continue; }
            if (c == '"' && !inSingle) { inDouble = !inDouble; current.Append(c); continue; }
            if (c == ',' && !inSingle && !inDouble)
            {
                parts.Add(current.ToString());
                current.Clear();
                continue;
            }
            current.Append(c);
        }

        if (current.Length > 0)
            parts.Add(current.ToString());

        return parts;
    }

    private static int FindUnquotedChar(string text, char target)
    {
        bool inSingle = false;
        bool inDouble = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'' && !inDouble) { inSingle = !inSingle; continue; }
            if (c == '"' && !inSingle) { inDouble = !inDouble; continue; }
            if (c == target && !inSingle && !inDouble) return i;
        }
        return -1;
    }

    private static string Unquote(string s)
    {
        if (s.Length >= 2 && ((s[0] == '\'' && s[^1] == '\'') || (s[0] == '"' && s[^1] == '"')))
            return s[1..^1];
        return s;
    }

    private static int GetLine(XObject obj)
        => obj is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;
}
