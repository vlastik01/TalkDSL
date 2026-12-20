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

        // ContentPage and subclasses used as XAML roots (e.g. CommunityToolkit BasePage).
        if (!IsMigratablePageRoot(root.Name.LocalName))
        {
            if (!root.Name.LocalName.Equals("ResourceDictionary", StringComparison.Ordinal) &&
                !root.Name.LocalName.Equals("Application", StringComparison.Ordinal) &&
                !root.Name.LocalName.Equals("Shell", StringComparison.Ordinal))
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    relativePath,
                    GetLine(root),
                    root.Name.LocalName,
                    $"Skipping XAML root <{root.Name.LocalName}>; migrates ContentPage / *Page roots (not Shell/ContentView)."));
            }
            return null;
        }

        var xClass = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "Class")?.Value;
        var pageName = !string.IsNullOrWhiteSpace(xClass)
            ? xClass.Split('.').Last()
            : Path.GetFileNameWithoutExtension(xamlPath);

        // Abstract/base page definitions (Pages/Base/BasePage) are not runnable apps.
        if (pageName.Equals("BasePage", StringComparison.OrdinalIgnoreCase) ||
            relativePath.Contains($"{Path.DirectorySeparatorChar}Base{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
            relativePath.Contains("/Base/", StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                relativePath,
                GetLine(root),
                pageName,
                $"Skipping base page definition <{root.Name.LocalName}> '{pageName}'."));
            return null;
        }

        var dataType = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "DataType")?.Value;

        string? bindingContextType = null;
        var bcElement = root.Elements()
            .FirstOrDefault(e =>
                e.Name.LocalName.Equals("ContentPage.BindingContext", StringComparison.Ordinal) ||
                e.Name.LocalName.EndsWith(".BindingContext", StringComparison.Ordinal));
        XElement? bindingContextObject = null;
        if (bcElement is not null)
        {
            bindingContextObject = bcElement.Elements().FirstOrDefault();
            bindingContextType = bindingContextObject?.Name.LocalName;
        }

        // Locate visual content child (ignoring *.Resources, *.BindingContext, TitleView, ToolbarItems, etc.).
        XElement? contentElement = null;
        XElement? titleViewElement = null;
        foreach (var child in root.Elements())
        {
            var local = child.Name.LocalName;
            if (local.Equals("ContentPage.Content", StringComparison.Ordinal) ||
                local.EndsWith(".Content", StringComparison.Ordinal))
            {
                contentElement = child.Elements().FirstOrDefault();
                break;
            }
            if (local.EndsWith(".TitleView", StringComparison.Ordinal) ||
                local.Equals("Shell.TitleView", StringComparison.Ordinal))
            {
                titleViewElement = child.Elements().FirstOrDefault() ?? child;
                continue;
            }
            if (local.Contains('.'))
            {
                // Page-level Resources / attached props are ingested elsewhere.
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
            ExplicitBindingContextType = bindingContextType,
            RootElementName = root.Name.LocalName,
            Title = root.Attributes()
                .FirstOrDefault(a => a.Name.LocalName.Equals("Title", StringComparison.OrdinalIgnoreCase))
                ?.Value?.Trim(),
            HeaderText = root.Attributes()
                .FirstOrDefault(a => a.Name.LocalName.Equals("HeaderText", StringComparison.OrdinalIgnoreCase))
                ?.Value?.Trim(),
            ControlTemplateKey = MauiStyleCatalog.ExtractResourceKey(
                root.Attributes()
                    .FirstOrDefault(a => a.Name.LocalName.Equals("ControlTemplate", StringComparison.OrdinalIgnoreCase))
                    ?.Value ?? ""),
            HideNavigationBar = root.Attributes().Any(a =>
                (a.Name.LocalName.Equals("HasNavigationBar", StringComparison.OrdinalIgnoreCase) ||
                 a.Name.LocalName.EndsWith(".HasNavigationBar", StringComparison.OrdinalIgnoreCase)) &&
                a.Value.Equals("False", StringComparison.OrdinalIgnoreCase))
        };

        if (root.Name.LocalName.Equals("NavigationPage", StringComparison.Ordinal))
        {
            page.NavBarBackground = AndroidPropertyValue(root, "BarBackgroundColor");
            page.NavBarTextColor = AndroidPropertyValue(root, "BarTextColor");
        }
        ReadToolbarItems(root, page);

        if (bindingContextObject is not null)
        {
            foreach (var attr in bindingContextObject.Attributes())
            {
                if (attr.IsNamespaceDeclaration) continue;
                var name = attr.Name.LocalName;
                if (name is "Class" or "FactoryMethod" or "Key" or "Name" or "Type")
                    continue;
                if (!string.IsNullOrWhiteSpace(attr.Value))
                    page.BindingContextAttributes[name] = attr.Value.Trim();
            }
        }

        MauiXamlNode? body = null;
        if (contentElement is not null)
            body = ParseElement(contentElement, relativePath, diagnostics);

        // Shell.TitleView / NavigationPage.TitleView → prepend as chrome (no Shell runtime).
        if (titleViewElement is not null)
        {
            var titleNode = ParseElement(titleViewElement, relativePath, diagnostics);
            if (titleNode is not null)
            {
                var stack = new MauiXamlNode
                {
                    ElementName = "VerticalStackLayout",
                    SourceFile = relativePath,
                    Line = GetLine(root)
                };
                stack.Attributes["Spacing"] = "8";
                stack.Children.Add(titleNode);
                if (body is not null)
                    stack.Children.Add(body);
                page.RootContent = stack;
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    relativePath,
                    GetLine(titleViewElement),
                    pageName,
                    "Baked Shell.TitleView / *.TitleView into the page VerticalStack (no Shell chrome)."));
            }
            else
            {
                page.RootContent = body;
            }
        }
        else
        {
            page.RootContent = body;
        }

        if (page.RootContent is null)
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                relativePath,
                GetLine(root),
                pageName,
                "Page has no visual content child; emitting an empty VerticalStack."));
        }

        return page;
    }

    /// <summary>
    /// True for ContentPage and typical subclasses used as XAML roots (BasePage, CustomPage, …).
    /// Shell / ContentView / ResourceDictionary stay excluded.
    /// </summary>
    public static bool IsMigratablePageRoot(string localName)
    {
        if (string.IsNullOrWhiteSpace(localName)) return false;
        if (localName.Equals("ContentPage", StringComparison.Ordinal)) return true;
        if (localName.Equals("Shell", StringComparison.Ordinal)) return false;
        if (localName.Equals("ContentView", StringComparison.Ordinal)) return false;
        if (localName.Equals("ResourceDictionary", StringComparison.Ordinal)) return false;
        if (localName.Equals("Application", StringComparison.Ordinal)) return false;
        // CommunityToolkit and app-specific page bases: BasePage, GalleryPage, etc.
        return localName.EndsWith("Page", StringComparison.Ordinal);
    }

    /// <summary>
    /// Parses a XAML-defined reusable control (x:Class root that is not a page, e.g. a ContentView,
    /// ViewCell or Grid item template). Returns the control's class name and its visual tree:
    /// the root's content for ContentView / ViewCell, otherwise the root element itself.
    /// </summary>
    public static (string ClassName, MauiXamlNode Content)? ParseControl(
        string xamlPath,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        XDocument doc;
        try { doc = XDocument.Load(xamlPath, LoadOptions.SetLineInfo); }
        catch { return null; }

        var root = doc.Root;
        if (root is null) return null;
        var rootName = root.Name.LocalName;
        if (IsMigratablePageRoot(rootName) ||
            rootName is "FlyoutPage" or "Shell" or "ResourceDictionary" or "Application")
            return null;

        var xClass = root.Attributes().FirstOrDefault(a => a.Name.LocalName == "Class")?.Value;
        if (string.IsNullOrWhiteSpace(xClass)) return null;
        var className = xClass.Split('.').Last();

        if (rootName is "ContentView" or "ViewCell")
        {
            var content = root.Elements().FirstOrDefault(e =>
                              e.Name.LocalName.EndsWith(".Content", StringComparison.Ordinal) ||
                              e.Name.LocalName.EndsWith(".View", StringComparison.Ordinal))
                          ?.Elements().FirstOrDefault()
                          ?? root.Elements().FirstOrDefault(e => !e.Name.LocalName.Contains('.'));
            if (content is null) return null;
            return (className, ParseElement(content, relativePath, diagnostics));
        }

        return (className, ParseElement(root, relativePath, diagnostics));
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

        var dataType = root.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "DataType")?.Value;

        var page = new MauiPageInfo
        {
            PageName = pageName,
            XamlFilePath = xamlPath,
            ExplicitDataType = dataType,
            IsFlyoutPage = true,
            IsPresentedExpression = root.Attributes()
                .FirstOrDefault(a => a.Name.LocalName == "IsPresented")?.Value
        };

        MauiXamlNode? flyout = null;
        MauiXamlNode? detail = null;
        string? flyoutTitle = null;
        string? detailTitle = null;
        foreach (var child in root.Elements())
        {
            var local = child.Name.LocalName;
            if (local.Equals("FlyoutPage.Flyout", StringComparison.Ordinal))
            {
                flyoutTitle = ReadSlotPageTitle(child);
                flyout = ParseSlot(child, relativePath, diagnostics);
            }
            else if (local.Equals("FlyoutPage.Detail", StringComparison.Ordinal))
            {
                detailTitle = ReadSlotPageTitle(child);
                detail = ParseSlot(child, relativePath, diagnostics);
            }
        }

        page.FlyoutContent = flyout;
        page.DetailContent = detail;
        page.FlyoutTitle = flyoutTitle;
        page.DetailTitle = detailTitle;

        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            relativePath,
            GetLine(root),
            pageName,
            "MAUI FlyoutPage lowered to TalkDSL Flyout (Children[0] = flyout, Children[1] = detail). IsPresented becomes #isFlyoutOpen. No FlyoutPageHandler or Microsoft.Maui dependency is emitted."));

        if (flyout is null || detail is null)
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                relativePath,
                GetLine(root),
                pageName,
                "FlyoutPage is missing FlyoutPage.Flyout or FlyoutPage.Detail; the empty slot becomes an empty VerticalStack."));
        }

        return page;
    }

    private static MauiXamlNode? ParseSlot(
        XElement slotElement,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var inner = FirstContentElement(slotElement);
        if (inner is null) return null;
        return UnwrapShell(ParseElement(inner, relativePath, diagnostics));
    }

    /// <summary>
    /// Reads <c>ContentPage.Title</c> (or nested NavigationPage/ContentPage Title) before shell unwrap,
    /// so Detail can emit Mac Catalyst NavigationPage chrome ("Menu" + centered title).
    /// </summary>
    private static string? ReadSlotPageTitle(XElement slotElement)
    {
        var inner = FirstContentElement(slotElement);
        while (inner is not null)
        {
            var title = inner.Attributes()
                .FirstOrDefault(a => a.Name.LocalName.Equals("Title", StringComparison.OrdinalIgnoreCase))
                ?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(title))
                return title;

            if (inner.Name.LocalName is "NavigationPage" or "ContentPage" or "FlyoutPage")
            {
                inner = FirstContentElement(inner);
                continue;
            }
            break;
        }
        return null;
    }

    /// <summary>
    /// Skips XAML constructor wrappers such as <c>x:Arguments</c> so NavigationPage detail
    /// content is the real <c>ContentPage</c>, not an unsupported "Arguments" control.
    /// </summary>
    private static XElement? FirstContentElement(XElement parent)
    {
        foreach (var child in parent.Elements())
        {
            if (IsXamlDirectiveElement(child.Name.LocalName))
            {
                var nested = FirstContentElement(child);
                if (nested is not null) return nested;
                continue;
            }
            return child;
        }
        return null;
    }

    private static bool IsXamlDirectiveElement(string localName)
        => localName is "Arguments" or "NameScope" or "Shared" or "Key" or "FactoryMethod";

    /// <summary>
    /// First visual inside a property element. Unwraps <c>DataTemplate</c>.
    /// </summary>
    internal static MauiXamlNode? FirstPropertyVisual(
        System.Xml.Linq.XElement propertyElement,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        foreach (var grand in propertyElement.Elements())
        {
            var name = grand.Name.LocalName;
            if (name.Equals("DataTemplate", StringComparison.OrdinalIgnoreCase))
            {
                var inner = grand.Elements().FirstOrDefault(e => !IsXamlDirectiveElement(e.Name.LocalName));
                if (inner is not null)
                    return ParseElement(inner, relativePath, diagnostics);
                continue;
            }
            if (IsXamlDirectiveElement(name))
                continue;
            return ParseElement(grand, relativePath, diagnostics);
        }
        return null;
    }

    private static MauiXamlNode UnwrapShell(MauiXamlNode node)
    {
        // x:Arguments was sometimes parsed as a fake child named Arguments — drop it.
        if (IsXamlDirectiveElement(node.ElementName))
        {
            if (node.Children.Count == 1)
                return UnwrapShell(node.Children[0]);
            if (node.Children.Count > 1)
            {
                var stack = new MauiXamlNode
                {
                    ElementName = "VerticalStackLayout",
                    SourceFile = node.SourceFile,
                    Line = node.Line
                };
                foreach (var child in node.Children)
                    stack.Children.Add(UnwrapShell(child));
                return stack;
            }
            return new MauiXamlNode
            {
                ElementName = "VerticalStackLayout",
                SourceFile = node.SourceFile,
                Line = node.Line
            };
        }

        if (node.ElementName is "ContentPage" or "NavigationPage" or "TabbedPage" or "FlyoutPage")
        {
            if (node.Children.Count == 1)
                return UnwrapShell(node.Children[0]);
            if (node.Children.Count > 1)
            {
                var stack = new MauiXamlNode
                {
                    ElementName = "VerticalStackLayout",
                    SourceFile = node.SourceFile,
                    Line = node.Line
                };
                foreach (var child in node.Children)
                    stack.Children.Add(UnwrapShell(child));
                return stack;
            }
            // Empty flyout Detail placeholders (`<ContentPage BackgroundColor="Transparent" />`)
            // are shells, not unsupported ContentPage widgets.
            return new MauiXamlNode
            {
                ElementName = "VerticalStackLayout",
                SourceFile = node.SourceFile,
                Line = node.Line
            };
        }
        return node;
    }

    internal static MauiXamlNode ParseElement(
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
            if (localName == "Grid.RowSpan" && int.TryParse(val, out var rowSpan) && rowSpan > 0)
            {
                node.GridRowSpan = rowSpan;
                continue;
            }
            if (localName == "Grid.ColumnSpan" && int.TryParse(val, out var colSpan) && colSpan > 0)
            {
                node.GridColumnSpan = colSpan;
                continue;
            }

            if (TryParseBinding(val, out var binding))
            {
                node.Bindings[localName] = binding;
                // BindableLayout.ItemsSource / similar → leaf alias for emitters.
                var bindDot = localName.LastIndexOf('.');
                if (bindDot >= 0 && bindDot < localName.Length - 1)
                {
                    var bindLeaf = localName[(bindDot + 1)..];
                    if (!node.Bindings.ContainsKey(bindLeaf))
                        node.Bindings[bindLeaf] = binding;
                }
            }
            else if (val.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase) ||
                     val.StartsWith("{DynamicResource", StringComparison.OrdinalIgnoreCase))
            {
                // Leave the markup in place; MauiStyleCatalog resolves it during ApplyToTree.
                node.Attributes[localName] = val;
                // Attached props (e.g. FocusBorderEffect.BorderColor) also under the leaf name.
                StoreAttachedLeafAlias(node, localName, val);
            }
            else
            {
                node.Attributes[localName] = val;
                StoreAttachedLeafAlias(node, localName, val);
                // StrokeShape="RoundRectangle 28" → CornerRadius for Card emission.
                if (localName.Equals("StrokeShape", StringComparison.OrdinalIgnoreCase) &&
                    val.StartsWith("RoundRectangle", StringComparison.OrdinalIgnoreCase) &&
                    !node.Attributes.ContainsKey("CornerRadius"))
                {
                    var parts = val.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]))
                        node.Attributes["CornerRadius"] = parts[1];
                }
            }
        }

        foreach (var child in el.Elements())
        {
            var childName = child.Name.LocalName;
            if (IsXamlDirectiveElement(childName))
            {
                foreach (var grand in child.Elements())
                {
                    if (IsXamlDirectiveElement(grand.Name.LocalName)) continue;
                    node.Children.Add(ParseElement(grand, relativePath, diagnostics));
                }
                continue;
            }

            if (childName.Contains('.'))
            {
                var propName = childName[(childName.IndexOf('.') + 1)..];
                // <Image.Source><OnPlatform x:TypeArguments="ImageSource"><On Platform="Android, iOS" Value="…"/>
                if (child.Elements().Count() == 1 &&
                    child.Elements().First().Name.LocalName == "OnPlatform" &&
                    OnPlatformResolver.TryResolveElementIntent(child.Elements().First(), out var platformValue))
                {
                    node.Attributes[propName] = platformValue;
                    continue;
                }
                if (propName.Equals("ItemTemplate", StringComparison.OrdinalIgnoreCase))
                {
                    node.HasItemTemplate = true;
                    node.ItemTemplate = FirstPropertyVisual(child, relativePath, diagnostics);
                }
                else if (propName.Equals("ItemsLayout", StringComparison.OrdinalIgnoreCase))
                {
                    // MAUI <GridItemsLayout Span="2" VerticalItemSpacing="12" …/>
                    var gridLayout = child.Elements()
                        .FirstOrDefault(e => e.Name.LocalName.Equals("GridItemsLayout", StringComparison.OrdinalIgnoreCase));
                    if (gridLayout is not null)
                    {
                        var spanAttr = gridLayout.Attribute("Span")?.Value?.Trim();
                        if (int.TryParse(spanAttr, out var span) && span > 0)
                            node.Attributes["ItemsLayoutSpan"] = span.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var vSpace = gridLayout.Attribute("VerticalItemSpacing")?.Value?.Trim();
                        if (!string.IsNullOrWhiteSpace(vSpace))
                            node.Attributes["ItemsLayoutVerticalSpacing"] = vSpace;
                        var hSpace = gridLayout.Attribute("HorizontalItemSpacing")?.Value?.Trim();
                        if (!string.IsNullOrWhiteSpace(hSpace))
                            node.Attributes["ItemsLayoutHorizontalSpacing"] = hSpace;
                    }
                    var linear = child.Elements()
                        .FirstOrDefault(e => e.Name.LocalName.Equals("LinearItemsLayout", StringComparison.OrdinalIgnoreCase));
                    if (linear is not null)
                    {
                        var orient = linear.Attribute("Orientation")?.Value?.Trim();
                        if (!string.IsNullOrWhiteSpace(orient))
                            node.Attributes["ItemsLayoutOrientation"] = orient;
                        var itemSpace = linear.Attribute("ItemSpacing")?.Value?.Trim();
                        if (!string.IsNullOrWhiteSpace(itemSpace))
                            node.Attributes["ItemsLayoutItemSpacing"] = itemSpace;
                    }
                }
                else if (propName.Equals("Header", StringComparison.OrdinalIgnoreCase))
                {
                    node.Header = FirstPropertyVisual(child, relativePath, diagnostics);
                }
                else if (propName.Equals("Footer", StringComparison.OrdinalIgnoreCase))
                {
                    node.Footer = FirstPropertyVisual(child, relativePath, diagnostics);
                }
                else if (propName.Equals("Content", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("Children", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var grand in child.Elements())
                    {
                        if (IsXamlDirectiveElement(grand.Name.LocalName))
                        {
                            foreach (var nested in grand.Elements())
                                node.Children.Add(ParseElement(nested, relativePath, diagnostics));
                        }
                        else
                            node.Children.Add(ParseElement(grand, relativePath, diagnostics));
                    }
                }
                else if (propName.Equals("RowDefinitions", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("ColumnDefinitions", StringComparison.OrdinalIgnoreCase))
                {
                    // Nested <RowDefinition Height="Auto"/> / <ColumnDefinition Width="*"/> →
                    // shorthand attribute so emitters can read RowDefinitions / ColumnDefinitions.
                    var tracks = new List<string>();
                    foreach (var def in child.Elements())
                    {
                        var defName = def.Name.LocalName;
                        if (defName.Equals("RowDefinition", StringComparison.OrdinalIgnoreCase))
                            tracks.Add(def.Attribute("Height")?.Value?.Trim() ?? "*");
                        else if (defName.Equals("ColumnDefinition", StringComparison.OrdinalIgnoreCase))
                            tracks.Add(def.Attribute("Width")?.Value?.Trim() ?? "*");
                    }
                    if (tracks.Count > 0)
                        node.Attributes[propName] = string.Join(",", tracks);
                }
                else if (propName.Equals("StrokeShape", StringComparison.OrdinalIgnoreCase))
                {
                    var rr = child.Elements().FirstOrDefault(e => e.Name.LocalName == "RoundRectangle");
                    var cr = rr?.Attribute("CornerRadius")?.Value;
                    if (!string.IsNullOrWhiteSpace(cr))
                        node.Attributes["CornerRadius"] = cr;
                    // Preserve Polyline / other inline StrokeShape text if present.
                    var strokeText = child.Value?.Trim();
                    if (!string.IsNullOrWhiteSpace(strokeText) &&
                        strokeText.StartsWith("Polyline", StringComparison.OrdinalIgnoreCase))
                        node.Attributes["StrokeShape"] = strokeText;
                }
                else if (propName.Equals("Clip", StringComparison.OrdinalIgnoreCase))
                {
                    // AvatarView.Clip RectangleGeometry Rect="0,0,24,48" → left half-star.
                    var rg = child.Elements().FirstOrDefault(e =>
                        e.Name.LocalName.Equals("RectangleGeometry", StringComparison.OrdinalIgnoreCase));
                    var rect = rg?.Attribute("Rect")?.Value;
                    if (!string.IsNullOrWhiteSpace(rect))
                    {
                        var parts = rect.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 3 &&
                            double.TryParse(parts[2], System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var clipW) &&
                            clipW > 0)
                        {
                            node.Attributes["ssClipWidth"] = clipW.ToString(
                                System.Globalization.CultureInfo.InvariantCulture);
                        }
                    }
                }
                else if (propName.Equals("Shadow", StringComparison.OrdinalIgnoreCase))
                {
                    StampShadowAttributes(node, child);
                }
                else if (IsInteractionAttachmentProperty(propName) ||
                         propName.Equals("AnimationType", StringComparison.OrdinalIgnoreCase))
                {
                    // Keep Behaviors/Effects/VSM/Triggers/gestures/AnimationType so the hoister can lower them.
                    node.Children.Add(ParseElement(child, relativePath, diagnostics));
                }
                else if (propName.Equals("ItemsSource", StringComparison.OrdinalIgnoreCase))
                {
                    // <CollectionView.ItemsSource><x:Array>…</x:Array> seeds TalkDSL list rows.
                    ParseStaticItemsSource(node, child);
                }
                else if (propName.Equals("Items", StringComparison.OrdinalIgnoreCase))
                {
                    // <Picker.Items><x:String>Aqua</x:String>… → Items attribute (newline-separated).
                    var entries = new List<string>();
                    foreach (var grand in child.Elements())
                    {
                        var local = grand.Name.LocalName;
                        if (local.Equals("String", StringComparison.OrdinalIgnoreCase))
                        {
                            var text = grand.Value?.Trim();
                            if (!string.IsNullOrEmpty(text))
                                entries.Add(text);
                        }
                    }
                    if (entries.Count > 0)
                        node.Attributes["Items"] = string.Join("\n", entries);
                }
                else if (propName.Equals("FormattedText", StringComparison.OrdinalIgnoreCase))
                {
                    ApplyFormattedText(node, child);
                }
                else if (propName.Equals("EmptyView", StringComparison.OrdinalIgnoreCase))
                {
                    var empty = FirstPropertyVisual(child, relativePath, diagnostics);
                    var emptyText = empty?.Attributes.GetValueOrDefault("Text");
                    if (string.IsNullOrWhiteSpace(emptyText))
                        emptyText = empty?.Children.Select(c => c.Attributes.GetValueOrDefault("Text")).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
                    if (!string.IsNullOrWhiteSpace(emptyText))
                        node.Attributes["ssEmptyViewText"] = emptyText;
                }
                else if (propName.Equals("Text", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("Binding", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("Value", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("Color", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("TextColor", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("Style", StringComparison.OrdinalIgnoreCase))
                {
                    TryApplyMultiMathBinding(node, child);
                    TryApplyVariableMultiBinding(node, child);
                    TryApplyPropertyBinding(node, propName, child);
                }
                else if (propName.Equals("Source", StringComparison.OrdinalIgnoreCase) ||
                         propName.Equals("ImageSource", StringComparison.OrdinalIgnoreCase))
                {
                    TryApplyGravatarImageSource(node, child);
                    TryApplyFontImageSource(node, child);
                }
                else if (propName.Equals("Stroke", StringComparison.OrdinalIgnoreCase))
                {
                    TryApplyStrokeBrush(node, child);
                }
                else if (propName.Equals("Background", StringComparison.OrdinalIgnoreCase))
                {
                    TryApplyBackgroundBrush(node, child);
                }
                continue;
            }

            node.Children.Add(ParseElement(child, relativePath, diagnostics));
        }

        return node;
    }

    /// <summary>
    /// Harvest <c>&lt;Label.Text&gt;&lt;Binding …/&gt;&lt;/Label.Text&gt;</c> (and Value/Color)
    /// including Converter / ConverterParameter children.
    /// </summary>
    public static bool TryApplyPropertyBinding(MauiXamlNode node, string propName, XElement propertyElement)
    {
        var bindEl = propertyElement.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("Binding", StringComparison.OrdinalIgnoreCase));
        if (bindEl is null)
            return false;

        var parts = new List<string>();
        foreach (var attr in bindEl.Attributes())
        {
            if (attr.IsNamespaceDeclaration) continue;
            var name = attr.Name.LocalName;
            if (string.IsNullOrWhiteSpace(attr.Value)) continue;
            parts.Add($"{name}={attr.Value.Trim()}");
        }

        var converterParam = bindEl.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("Binding.ConverterParameter", StringComparison.OrdinalIgnoreCase));
        if (converterParam is not null)
        {
            var literal = converterParam.Elements().FirstOrDefault()?.Value?.Trim()
                          ?? converterParam.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(literal) &&
                !parts.Any(p => p.StartsWith("ConverterParameter=", StringComparison.OrdinalIgnoreCase)))
                parts.Add("ConverterParameter=" + literal);
        }

        var converter = bindEl.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("Binding.Converter", StringComparison.OrdinalIgnoreCase));
        if (converter is not null)
        {
            foreach (var converterEl in converter.DescendantsAndSelf())
            {
                if (!converterEl.Name.LocalName.Equals("Binding", StringComparison.OrdinalIgnoreCase) &&
                    !converterEl.Name.LocalName.Equals("Binding.Converter", StringComparison.OrdinalIgnoreCase))
                    parts.Add("Converter=" + converterEl.Name.LocalName);
            }
            foreach (var attr in converter.DescendantsAndSelf().SelectMany(e => e.Attributes()))
            {
                if (attr.IsNamespaceDeclaration || string.IsNullOrWhiteSpace(attr.Value))
                    continue;
                var key = attr.Name.LocalName;
                if (key is "TrueObject" or "FalseObject" or "ConverterParameter")
                    parts.Add(key + "=" + attr.Value.Trim());
            }
            foreach (var setter in converter.Descendants().Where(e => e.Name.LocalName.Equals("Setter", StringComparison.OrdinalIgnoreCase)))
            {
                var prop = setter.Attribute("Property")?.Value?.Trim();
                var val = setter.Attribute("Value")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(prop) || string.IsNullOrWhiteSpace(val))
                    continue;
                parts.Add("StyleSetter." + prop + "=" + val);
            }
        }

        var raw = parts.Count == 0 ? "{Binding}" : "{Binding " + string.Join(", ", parts) + "}";
        if (!TryParseBinding(raw, out var binding))
            return false;
        node.Bindings[propName] = binding;
        return true;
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
        int depth = 0;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'' && !inDouble) { inSingle = !inSingle; current.Append(c); continue; }
            if (c == '"' && !inSingle) { inDouble = !inDouble; current.Append(c); continue; }
            if (c == '{' && !inSingle && !inDouble)
            {
                depth++;
                current.Append(c);
                continue;
            }
            if (c == '}' && !inSingle && !inDouble)
            {
                if (depth > 0) depth--;
                current.Append(c);
                continue;
            }
            if (c == ',' && !inSingle && !inDouble && depth == 0)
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

    private static bool IsInteractionAttachmentProperty(string propName)
        => propName.Equals("Behaviors", StringComparison.OrdinalIgnoreCase)
           || propName.Equals("Effects", StringComparison.OrdinalIgnoreCase)
           || propName.Equals("Triggers", StringComparison.OrdinalIgnoreCase)
           || propName.Equals("GestureRecognizers", StringComparison.OrdinalIgnoreCase)
           || propName.Equals("VisualStateGroups", StringComparison.OrdinalIgnoreCase)
           || propName.Equals("Setters", StringComparison.OrdinalIgnoreCase)
           || propName.Contains("VisualState", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Capture <c>MultiBinding</c> + <c>MultiMathExpressionConverter</c> under Label.Text / DataTrigger.Binding.
    /// </summary>
    public static bool TryApplyMultiMathBinding(MauiXamlNode node, XElement propertyElement)
    {
        var multi = propertyElement.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("MultiBinding", StringComparison.OrdinalIgnoreCase));
        if (multi is null)
            return false;

        var converter = multi.Attribute("Converter")?.Value ?? "";
        if (!converter.Contains("MultiMathExpressionConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var param = multi.Attribute("ConverterParameter")?.Value?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(param))
            return false;

        node.MultiMathExpression = param;
        node.MultiMathKeys.Clear();
        foreach (var bindEl in multi.Elements().Where(e => e.Name.LocalName.Equals("Binding", StringComparison.OrdinalIgnoreCase)))
        {
            var path = bindEl.Attribute("Path")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(path))
                continue;
            node.MultiMathKeys.Add(MauiNaming.ToCamelCase(path!));
        }

        return node.MultiMathKeys.Count > 0;
    }

    /// <summary>
    /// Capture <c>MultiBinding</c> + <c>VariableMultiValueConverter</c> (All / Any / GreaterThan).
    /// </summary>
    public static bool TryApplyVariableMultiBinding(MauiXamlNode node, XElement propertyElement)
    {
        var multi = propertyElement.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("MultiBinding", StringComparison.OrdinalIgnoreCase));
        if (multi is null)
            return false;

        var converter = multi.Attribute("Converter")?.Value ?? "";
        var conditionAttr = multi.Attribute("ConditionType")?.Value?.Trim() ?? "";
        var condition = ResolveVariableMultiCondition(converter, conditionAttr);
        if (condition is null)
            return false;

        node.VariableMultiCondition = condition;
        var countAttr = multi.Attribute("Count")?.Value?.Trim();
        if (int.TryParse(countAttr, out var count) && count > 0)
            node.VariableMultiCount = count;
        else if (condition.Equals("GreaterThan", StringComparison.OrdinalIgnoreCase))
            node.VariableMultiCount = 2;

        node.VariableMultiKeys.Clear();
        foreach (var bindEl in multi.Elements().Where(e => e.Name.LocalName.Equals("Binding", StringComparison.OrdinalIgnoreCase)))
        {
            var path = bindEl.Attribute("Path")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(path))
                continue;
            node.VariableMultiKeys.Add(MauiNaming.ToCamelCase(path!));
        }

        return node.VariableMultiKeys.Count > 0;
    }

    /// <summary>
    /// Capture nested <c>GravatarImageSource</c> under Image/Button/AvatarView Source.
    /// </summary>
    /// <summary>Button.ImageSource FontImageSource → <c>fonticon:glyph|color</c>.</summary>
    private static void TryApplyFontImageSource(MauiXamlNode node, XElement propertyElement)
    {
        var font = propertyElement.DescendantsAndSelf()
            .FirstOrDefault(e => e.Name.LocalName.Equals("FontImageSource", StringComparison.OrdinalIgnoreCase));
        if (font is null)
            return;
        var glyph = font.Attribute("Glyph")?.Value?.Trim()
                    ?? font.Attributes().FirstOrDefault(a => a.Name.LocalName == "Glyph")?.Value?.Trim()
                    ?? "";
        if (string.IsNullOrWhiteSpace(glyph))
            return;
        var color = font.Attribute("Color")?.Value?.Trim()
                    ?? font.Attributes().FirstOrDefault(a => a.Name.LocalName == "Color")?.Value?.Trim()
                    ?? "White";
        node.Attributes["ImageSource"] = "fonticon:" + glyph + "|" + color;
        var size = font.Attribute("Size")?.Value?.Trim()
                   ?? font.Attributes().FirstOrDefault(a => a.Name.LocalName == "Size")?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(size))
        {
            node.Attributes["ImageWidth"] = size;
            node.Attributes["ImageHeight"] = size;
        }
    }

    public static bool TryApplyGravatarImageSource(MauiXamlNode node, XElement propertyElement)
    {
        var gravatar = propertyElement.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("GravatarImageSource", StringComparison.OrdinalIgnoreCase));
        if (gravatar is null)
            return false;

        node.Attributes["ssGravatar"] = "true";
        foreach (var attr in gravatar.Attributes())
        {
            var name = attr.Name.LocalName;
            var val = attr.Value?.Trim() ?? "";
            if (string.IsNullOrEmpty(val)) continue;
            if (val.StartsWith("{Binding", StringComparison.OrdinalIgnoreCase) &&
                TryParseBinding(val, out var bind))
            {
                if (name.Equals("Email", StringComparison.OrdinalIgnoreCase))
                    node.Attributes["ssGravatarEmailPath"] = bind.Path;
                else if (name.Equals("Image", StringComparison.OrdinalIgnoreCase))
                    node.Attributes["ssGravatarDefaultPath"] = bind.Path;
                else if (name.Equals("CachingEnabled", StringComparison.OrdinalIgnoreCase))
                    node.Attributes["ssGravatarCachePath"] = bind.Path;
                else if (name.Equals("CacheValidity", StringComparison.OrdinalIgnoreCase))
                    node.Attributes["ssGravatarCacheValidityPath"] = bind.Path;
            }
            else if (name.Equals("Email", StringComparison.OrdinalIgnoreCase))
                node.Attributes["ssGravatarEmail"] = val;
            else if (name.Equals("Image", StringComparison.OrdinalIgnoreCase))
                node.Attributes["ssGravatarDefault"] = val;
        }

        return true;
    }

    /// <summary>
    /// Capture solid or vertical <c>LinearGradientBrush</c> Stroke (AvatarView blue→red sample).
    /// </summary>
    public static bool TryApplyStrokeBrush(MauiXamlNode node, XElement propertyElement)
        => TryApplyGradientOrSolidBrush(propertyElement, node, stroke: true);

    /// <summary>
    /// Capture solid or vertical <c>LinearGradientBrush</c> Background (AvatarViewColors Gold→Red).
    /// </summary>
    public static bool TryApplyBackgroundBrush(MauiXamlNode node, XElement propertyElement)
        => TryApplyGradientOrSolidBrush(propertyElement, node, stroke: false);

    private static bool TryApplyGradientOrSolidBrush(XElement propertyElement, MauiXamlNode node, bool stroke)
    {
        var gradient = propertyElement.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("LinearGradientBrush", StringComparison.OrdinalIgnoreCase));
        if (gradient is not null)
        {
            // GradientStop may be direct children or under GradientStopCollection.
            var stops = gradient.Descendants()
                .Where(e => e.Name.LocalName.Equals("GradientStop", StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Attribute("Color")?.Value?.Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Cast<string>()
                .ToList();
            if (stops.Count >= 2)
            {
                if (stroke)
                {
                    node.Attributes["ssStrokeStart"] = stops[0];
                    node.Attributes["ssStrokeEnd"] = stops[^1];
                }
                else
                {
                    node.Attributes["ssFillStart"] = stops[0];
                    if (stops.Count >= 3)
                        node.Attributes["ssFillMid"] = stops[stops.Count / 2];
                    node.Attributes["ssFillEnd"] = stops[^1];
                }
                return true;
            }
        }

        var solid = propertyElement.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("SolidColorBrush", StringComparison.OrdinalIgnoreCase));
        var solidColor = solid?.Attribute("Color")?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(solidColor))
        {
            node.Attributes[stroke ? "Stroke" : "BackgroundColor"] = solidColor!;
            return true;
        }

        return false;
    }

    private static string? ResolveVariableMultiCondition(string converter, string conditionAttr)
    {
        if (!string.IsNullOrWhiteSpace(conditionAttr))
            return conditionAttr;

        if (converter.Contains("VariableMultiValueConverter", StringComparison.OrdinalIgnoreCase))
        {
            var typeMatch = Regex.Match(
                converter,
                @"ConditionType\s*=\s*(?<v>[A-Za-z]+)",
                RegexOptions.IgnoreCase);
            if (typeMatch.Success)
                return typeMatch.Groups["v"].Value;
        }

        // Sample StaticResource keys: AllTrueConverter / AnyTrueConverter / GreaterThanConverter.
        if (converter.Contains("AllTrue", StringComparison.OrdinalIgnoreCase) ||
            converter.Contains("AllConverter", StringComparison.OrdinalIgnoreCase))
            return "All";
        if (converter.Contains("AnyTrue", StringComparison.OrdinalIgnoreCase) ||
            converter.Contains("AnyConverter", StringComparison.OrdinalIgnoreCase))
            return "Any";
        if (converter.Contains("GreaterThan", StringComparison.OrdinalIgnoreCase))
            return "GreaterThan";
        if (converter.Contains("VariableMultiValue", StringComparison.OrdinalIgnoreCase))
            return "All";

        return null;
    }

    /// <summary>
    /// Flatten Label.FormattedText / Span trees into Text (+ optional Text binding for MathExpression spans).
    /// </summary>
    private static void ApplyFormattedText(MauiXamlNode node, XElement formattedTextProp)
    {
        var sb = new System.Text.StringBuilder();
        string? mathBindRaw = null;
        foreach (var span in formattedTextProp.Descendants().Where(e => e.Name.LocalName == "Span"))
        {
            var textAttr = span.Attribute("Text") ?? span.Attributes().FirstOrDefault(a => a.Name.LocalName == "Text");
            // Keep leading/trailing spaces between Spans ("Tap" + " to flag…" ≠ "Tapto").
            var val = textAttr?.Value ?? "";
            if (string.IsNullOrEmpty(val)) continue;
            var trimmedCheck = val.Trim();
            if (trimmedCheck.Length == 0)
            {
                sb.Append(val);
                continue;
            }
            if (trimmedCheck.Contains("NewLine", StringComparison.OrdinalIgnoreCase) ||
                trimmedCheck.Contains("{x:Static", StringComparison.OrdinalIgnoreCase) &&
                trimmedCheck.Contains("Environment", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append('\n');
                continue;
            }

            if (trimmedCheck.StartsWith('{', StringComparison.Ordinal))
            {
                if (trimmedCheck.Contains("MathExpressionConverter", StringComparison.OrdinalIgnoreCase))
                    mathBindRaw = val;
                // Board FlaggedTileCount / BugCount FormattedString bindings — stamp for emitter.
                else if (trimmedCheck.Contains("Binding", StringComparison.OrdinalIgnoreCase))
                {
                    if (trimmedCheck.Contains("FlaggedTileCount", StringComparison.OrdinalIgnoreCase) ||
                        trimmedCheck.Contains("BugCount", StringComparison.OrdinalIgnoreCase))
                        node.Attributes["ssBugCountLabel"] = "true";
                    else if (TryParseBinding(val, out var spanBind))
                    {
                        var path = MauiNaming.ToCamelCase(spanBind.Path);
                        var piece = string.IsNullOrEmpty(spanBind.StringFormat)
                            ? $"(model at: #{path}) asString"
                            : BuildSpanFormat(spanBind.StringFormat, $"(model at: #{path}) asString");
                        var rawSpan = spanBind.RawExpression ?? "";
                        var token = ReadMarkupToken(rawSpan, "TargetNullValue");
                        if (!string.IsNullOrWhiteSpace(token))
                        {
                            piece =
                                $"((((model at: #{path}) == nil) or: [ (((model at: #{path}) asString) size) = 0 ]) ifTrue: [ {MauiNaming.EscapeSmalltalkString(token)} ] ifFalse: [ {piece} ])";
                        }
                        var prior = node.Attributes.GetValueOrDefault("ssFormattedText");
                        node.Attributes["ssFormattedText"] = string.IsNullOrEmpty(prior)
                            ? piece
                            : prior + " , " + piece;
                    }
                }
                else if (trimmedCheck.Contains("MaterialIcons.", StringComparison.OrdinalIgnoreCase) ||
                         trimmedCheck.Contains("Constants.", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(val);
                }
                continue;
            }

            sb.Append(val);
        }

        if (sb.Length > 0 && !node.Attributes.ContainsKey("Text"))
            node.Attributes["Text"] = sb.ToString().TrimEnd();

        if (mathBindRaw is not null &&
            !node.Bindings.ContainsKey("Text") &&
            TryParseBinding(mathBindRaw, out var mathBind))
        {
            node.Bindings["Text"] = mathBind;
        }
    }

    private static string ReadMarkupToken(string raw, string key)
    {
        var at = raw.IndexOf(key + "=", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            return "";
        var i = at + key.Length + 1;
        while (i < raw.Length && char.IsWhiteSpace(raw[i]))
            i++;
        if (i >= raw.Length)
            return "";
        if (raw[i] == '{')
        {
            var depth = 0;
            var start = i;
            for (; i < raw.Length; i++)
            {
                if (raw[i] == '{') depth++;
                else if (raw[i] == '}')
                {
                    depth--;
                    if (depth == 0)
                        return raw[start..(i + 1)];
                }
            }
            return raw[start..];
        }
        var end = raw.IndexOfAny([',', '}'], i);
        var token = end < 0 ? raw[i..] : raw[i..end];
        return token.Trim().Trim('\'', '"');
    }

    private static string BuildSpanFormat(string format, string argExpr)
    {
        var idx = format.IndexOf("{0}", StringComparison.Ordinal);
        if (idx < 0)
            return argExpr;
        var prefix = format[..idx];
        var suffix = format[(idx + 3)..];
        var parts = new List<string>();
        if (prefix.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(prefix));
        parts.Add(argExpr);
        if (suffix.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(suffix));
        return parts.Count == 1 ? parts[0] : "(" + string.Join(" , ", parts) + ")";
    }

    /// <summary>
    /// Harvest <c>x:Array</c> object rows from <c>CollectionView.ItemsSource</c>.
    /// </summary>
    private static void ParseStaticItemsSource(MauiXamlNode node, XElement itemsSource)
    {
        var array = itemsSource.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals("Array", StringComparison.OrdinalIgnoreCase));
        if (array is null)
            return;

        foreach (var item in array.Elements())
        {
            if (IsXamlDirectiveElement(item.Name.LocalName))
                continue;
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var attr in item.Attributes())
            {
                var name = attr.Name.LocalName;
                if (name.Contains('.') || name is "Key" or "Type" or "DataType")
                    continue;
                row[MauiNaming.ToCamelCase(name)] = attr.Value;
            }
            if (row.Count > 0)
                node.StaticItems.Add(row);
        }

        if (node.StaticItems.Count == 0)
            return;

        if (!node.Bindings.ContainsKey("ItemsSource"))
            node.Bindings["ItemsSource"] = new MauiBinding("Items", null, null, "{Binding Items}");
    }

    /// <summary>
    /// XAML attached properties arrive as Type.Property (e.g. FocusBorderEffect.BorderColor).
    /// Mirror the leaf name so Behavior/Effect baking and widget emitters can find them.
    /// </summary>
    private static void StoreAttachedLeafAlias(MauiXamlNode node, string localName, string val)
    {
        var dot = localName.LastIndexOf('.');
        if (dot < 0 || dot >= localName.Length - 1) return;
        var leaf = localName[(dot + 1)..];
        if (leaf.Length == 0 || node.Attributes.ContainsKey(leaf)) return;
        node.Attributes[leaf] = val;
    }

    /// <summary>
    /// Stamp MAUI <c>Shadow</c> Brush/Opacity/Radius/Offset onto ssShadow* attrs for AvatarView emission.
    /// </summary>
    internal static void StampShadowAttributes(MauiXamlNode node, XElement shadowHost)
    {
        var shadow = shadowHost.Name.LocalName.Equals("Shadow", StringComparison.OrdinalIgnoreCase)
            ? shadowHost
            : shadowHost.Elements().FirstOrDefault(e =>
                e.Name.LocalName.Equals("Shadow", StringComparison.OrdinalIgnoreCase));
        // Setter.Value → <Shadow …/> may be nested one level deeper.
        shadow ??= shadowHost.Descendants().FirstOrDefault(e =>
            e.Name.LocalName.Equals("Shadow", StringComparison.OrdinalIgnoreCase));
        if (shadow is null) return;

        string? Attr(string name) =>
            shadow.Attribute(name)?.Value
            ?? shadow.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        var brush = Attr("Brush");
        if (!string.IsNullOrWhiteSpace(brush))
            node.Attributes["ssShadowBrush"] = brush.Trim();
        var opacity = Attr("Opacity");
        if (!string.IsNullOrWhiteSpace(opacity))
            node.Attributes["ssShadowOpacity"] = opacity.Trim();
        var radius = Attr("Radius");
        if (!string.IsNullOrWhiteSpace(radius))
            node.Attributes["ssShadowRadius"] = radius.Trim();
        var offset = Attr("Offset");
        if (!string.IsNullOrWhiteSpace(offset))
            node.Attributes["ssShadowOffset"] = offset.Trim();
    }

    /// <summary>
    /// Attribute value, or the Android <c>On</c> of an <c>OnPlatform</c> property element
    /// (the migrated head is Android).
    /// </summary>
    private static string? AndroidPropertyValue(XElement root, string property)
    {
        var attr = root.Attributes().FirstOrDefault(a => a.Name.LocalName == property)?.Value?.Trim();
        if (!string.IsNullOrEmpty(attr))
            return attr;
        var element = root.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith("." + property, StringComparison.Ordinal));
        var onPlatform = element?.Elements().FirstOrDefault(e => e.Name.LocalName == "OnPlatform");
        if (onPlatform is null)
            return null;
        foreach (var on in onPlatform.Elements().Where(e => e.Name.LocalName == "On"))
        {
            var platforms = on.Attribute("Platform")?.Value ?? "";
            if (platforms.Split(',').Any(p => p.Trim().Equals("Android", StringComparison.OrdinalIgnoreCase)))
                return on.Attribute("Value")?.Value?.Trim();
        }
        return onPlatform.Attribute("Android")?.Value?.Trim() ?? onPlatform.Attribute("Default")?.Value?.Trim();
    }

    private static readonly Regex ToolbarCommandRegex = new(@"\{\s*Binding\s+(?:Path\s*=\s*)?(?<path>[\w.]+)", RegexOptions.CultureInvariant);

    private static void ReadToolbarItems(XElement root, MauiPageInfo page)
    {
        var items = root.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith(".ToolbarItems", StringComparison.Ordinal));
        if (items is null)
            return;
        foreach (var item in items.Elements().Where(e => e.Name.LocalName == "ToolbarItem"))
        {
            var command = item.Attribute("Command")?.Value ?? "";
            var match = ToolbarCommandRegex.Match(command);
            page.ToolbarItems.Add(new MauiToolbarItem(
                item.Attribute("Text")?.Value?.Trim() ?? "",
                AndroidPropertyValue(item, "IconImageSource") ?? AndroidPropertyValue(item, "Icon"),
                match.Success ? match.Groups["path"].Value : null));
        }
    }

    private static int GetLine(XObject obj)
        => obj is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;
}
