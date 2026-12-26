using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Collects MAUI ResourceDictionary Colors/Styles and resolves Static/DynamicResource + Style setters
/// onto XAML nodes before TalkDSL emission.
/// </summary>
public sealed class MauiStyleCatalog
{
    private static readonly Regex ResourceMarkupRegex = new(
        @"^\{\s*(?:Static|Dynamic)Resource\s+(?:Key\s*=\s*)?(?<key>[^\}]+)\s*\}$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MauiStyleInfo> _styles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MauiStyleInfo> _implicitStyles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, MauiStyleInfo>> _pageImplicitStyles =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _declaredKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadedSources = new(StringComparer.OrdinalIgnoreCase);
    private bool _appResourcesLoaded;
    private string? _loadingPagePath;
    private string? _activePagePath;

    public int ColorCount => _values.Count;
    public int StyleCount => _styles.Count + _implicitStyles.Count;
    public List<string> ResolvedKeys { get; } = new();
    public List<string> UnresolvedKeys { get; } = new();

    public static MauiStyleCatalog Load(MauiProjectInfo project)
    {
        var catalog = new MauiStyleCatalog();
        var root = project.RootDirectory;

        var appXaml = Directory.GetFiles(root, "App.xaml", SearchOption.AllDirectories)
            .FirstOrDefault(f => !IsIgnoredPath(root, f));
        if (appXaml is not null)
            catalog.LoadXamlResources(appXaml, Path.GetRelativePath(root, appXaml), project.Diagnostics);

        var resourcesDir = Path.Combine(root, "Resources");
        if (Directory.Exists(resourcesDir))
        {
            foreach (var xaml in Directory.GetFiles(resourcesDir, "*.xaml", SearchOption.AllDirectories)
                         .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                catalog.LoadXamlResources(xaml, Path.GetRelativePath(root, xaml), project.Diagnostics);
            }
        }

        // Also harvest Styles/Colors at project root (common MAUI templates).
        foreach (var name in new[]
                 {
                     "Styles.xaml", "Colors.xaml", "Styles/Styles.xaml", "Styles/Colors.xaml",
                     "FontStyles.xaml", "GlobalStyles.xaml", "Sizes.xaml"
                 })
        {
            var path = Path.Combine(root, name);
            if (File.Exists(path))
                catalog.LoadXamlResources(path, name, project.Diagnostics);
        }

        // Xamarin apps keep ResourceDictionary types next to App.xaml (Colors.xaml, FontStyles.xaml).
        foreach (var xaml in Directory.GetFiles(root, "*.xaml", SearchOption.TopDirectoryOnly)
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (IsIgnoredPath(root, xaml)) continue;
            try
            {
                var doc = System.Xml.Linq.XDocument.Load(xaml);
                if (doc.Root?.Name.LocalName.Equals("ResourceDictionary", StringComparison.Ordinal) != true)
                    continue;
            }
            catch
            {
                continue;
            }

            catalog.LoadXamlResources(xaml, Path.GetRelativePath(root, xaml), project.Diagnostics);
        }

        // Page XAML loaded after this point keeps implicit styles on that page only.
        // A Decimal keypad TargetType=Button style must not restyle Enable buttons.
        catalog._appResourcesLoaded = true;
        return catalog;
    }

    /// <summary>
    /// Selects the page whose ContentPage.Resources implicit styles apply during the next ApplyToTree.
    /// </summary>
    public void UsePageResources(string? xamlPath)
    {
        _activePagePath = string.IsNullOrWhiteSpace(xamlPath) ? null : Path.GetFullPath(xamlPath);
    }

    public void ReportSummary(MauiProjectInfo project)
    {
        project.Diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            project.RootDirectory,
            null,
            "MauiStyleCatalog",
            $"Loaded {ColorCount} resource value(s) and {StyleCount} style(s) for MAUI visual parity."));
    }

    public void LoadXamlResources(string xamlPath, string relativePath, List<MauiMigrationDiagnostic> diagnostics)
    {
        var fullPath = Path.GetFullPath(xamlPath);
        if (!_loadedSources.Add(fullPath))
            return;

        var previousPage = _loadingPagePath;
        if (_appResourcesLoaded)
        {
            // Merged dictionaries stay on the page that pulled them in.
            _loadingPagePath = previousPage ?? fullPath;
            if (!_pageImplicitStyles.ContainsKey(_loadingPagePath))
                _pageImplicitStyles[_loadingPagePath] = new Dictionary<string, MauiStyleInfo>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            XDocument doc;
            try
            {
                doc = XDocument.Load(xamlPath, LoadOptions.SetLineInfo);
            }
            catch (Exception ex)
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    relativePath,
                    null,
                    "ResourceDictionary",
                    $"Failed to parse resource XAML: {ex.Message}"));
                return;
            }

            var root = doc.Root;
            if (root is null) return;

            foreach (var dict in FindResourceDictionaries(root))
                IngestDictionary(dict, xamlPath, relativePath, diagnostics);
        }
        finally
        {
            _loadingPagePath = previousPage;
        }
    }

    public bool TryResolveResource(string markupOrKey, out string value)
    {
        value = string.Empty;
        // Only resolve actual {Static|DynamicResource ...} markup — never plain attribute literals.
        if (!IsResourceMarkup(markupOrKey))
            return false;

        var key = ExtractResourceKey(markupOrKey);
        if (string.IsNullOrWhiteSpace(key))
            return false;

        if (_values.TryGetValue(key, out var found))
        {
            value = found;
            if (!ResolvedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                ResolvedKeys.Add(key);
            return true;
        }

        // Style keys live in _styles; treat a hit there as "resolved" for reporting,
        // but leave the markup for ApplyStyleSetters to expand.
        if (_styles.ContainsKey(key) || _declaredKeys.Contains(key))
        {
            if (!ResolvedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                ResolvedKeys.Add(key);
            return false;
        }

        if (!UnresolvedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            UnresolvedKeys.Add(key);
        return false;
    }

    public static bool IsResourceMarkup(string? markupOrKey)
    {
        if (string.IsNullOrWhiteSpace(markupOrKey)) return false;
        var trimmed = markupOrKey.Trim();
        return trimmed.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase)
               || trimmed.StartsWith("{DynamicResource", StringComparison.OrdinalIgnoreCase)
               || AppThemeBindingResolver.IsAppThemeResource(trimmed, out _);
    }

    public static string? ExtractResourceKey(string markupOrKey)
    {
        if (string.IsNullOrWhiteSpace(markupOrKey)) return null;
        var trimmed = markupOrKey.Trim();
        if (AppThemeBindingResolver.IsAppThemeResource(trimmed, out var appThemeKey))
            return appThemeKey;
        var m = ResourceMarkupRegex.Match(trimmed);
        if (m.Success)
            return m.Groups["key"].Value.Trim().Trim('\'', '"');
        return null;
    }

    /// <summary>
    /// Resolve Static/DynamicResource attributes and merge Style setters onto the node tree.
    /// Inline attributes always win over Style setters.
    /// </summary>
    public void ApplyToTree(MauiXamlNode? root, List<MauiMigrationDiagnostic> diagnostics)
    {
        if (root is null) return;
        ApplyToNode(root, diagnostics);
        foreach (var child in root.Children.ToList())
            ApplyToTree(child, diagnostics);
    }

    private void ApplyToNode(MauiXamlNode node, List<MauiMigrationDiagnostic> diagnostics)
    {
        // Resolve resource markups already stored as attributes (parser may leave raw or resolve).
        foreach (var key in node.Attributes.Keys.ToList())
        {
            var raw = node.Attributes[key];
            if (TryResolveResource(raw, out var resolved))
                node.Attributes[key] = resolved;
        }

        // Explicit Style=...  MAUI still applies the implicit TargetType style first;
        // keyed styles only override setters they declare (Title1 keeps Label TextColor).
        // Snapshot inline attrs once so implicit FontFamily does not block Icon/Title1.
        var inlineKeys = new HashSet<string>(
            node.Attributes.Keys.Concat(node.Bindings.Keys),
            StringComparer.OrdinalIgnoreCase);
        if (node.Attributes.TryGetValue("Style", out var styleRef))
        {
            var styleKey = ExtractResourceKey(styleRef) ?? styleRef.Trim();
            if (_styles.TryGetValue(styleKey, out var style))
            {
                if (!ResolvedKeys.Contains(styleKey, StringComparer.OrdinalIgnoreCase))
                    ResolvedKeys.Add(styleKey);
                if (TryGetImplicitStyleFor(node, out var implicitBeforeKeyed))
                    ApplyStyleSetters(node, implicitBeforeKeyed, diagnostics, inlineKeys);
                ApplyStyleSetters(node, style, diagnostics, inlineKeys);
                // Keep Style through the second catalog pass. Removing it here made that
                // pass reapply only the implicit Button style and restore Primary pressed fill
                // on Tonal buttons.
            }
            else
            {
                if (!UnresolvedKeys.Contains(styleKey, StringComparer.OrdinalIgnoreCase))
                    UnresolvedKeys.Add(styleKey);
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    node.SourceFile,
                    node.Line,
                    $"{node.ElementName}.Style",
                    $"Style '{styleRef}' was not found in ResourceDictionaries; visual setters omitted."));
            }
        }
        else if (TryGetImplicitStyleFor(node, out var implicitStyle))
        {
            ApplyStyleSetters(node, implicitStyle, diagnostics);
        }

        // Expand AppThemeBinding + StaticResource keys to hex so Live / emitters get real colors
        // (PrimaryLight → #512BD4), not unresolved theme token names.
        // Only color-valued properties — Label Text="Green" must stay the word Green, not #16A34A.
        foreach (var key in node.Attributes.Keys.ToList())
        {
            if (!IsColorValuedAttribute(key))
                continue;
            var raw = node.Attributes[key];
            if (TryExpandAppThemeBindingToColors(raw, out var expanded))
                node.Attributes[key] = expanded;
            else if (TryResolveColorToken(raw, out var tokenHex))
                node.Attributes[key] = tokenHex;
        }

        // Style StrokeShape="RoundRectangle 24" → CornerRadius for Card emission.
        if (node.Attributes.TryGetValue("StrokeShape", out var strokeShape) &&
            strokeShape.StartsWith("RoundRectangle", StringComparison.OrdinalIgnoreCase) &&
            !node.Attributes.ContainsKey("CornerRadius"))
        {
            var parts = strokeShape.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]))
                node.Attributes["CornerRadius"] = parts[1];
        }

        // Border.Stroke style setter → BorderColor for TalkDSL Card.
        if (!node.Attributes.ContainsKey("BorderColor") &&
            node.Attributes.TryGetValue("Stroke", out var stroke) &&
            !string.IsNullOrWhiteSpace(stroke))
            node.Attributes["BorderColor"] = stroke;
    }

    /// <summary>
    /// <c>{AppThemeBinding Light={StaticResource PrimaryLight}, Dark=…}</c> → binding with hex sides.
    /// </summary>
    public bool TryExpandAppThemeBindingToColors(string? raw, out string expanded)
    {
        expanded = string.Empty;
        if (!AppThemeBindingResolver.IsAppThemeBinding(raw))
            return false;

        // Resolve each side independently so Live can still flip themes.
        if (!AppThemeBindingResolver.TryResolve(raw, isDark: false, out var lightTok))
            lightTok = "";
        if (!AppThemeBindingResolver.TryResolve(raw, isDark: true, out var darkTok))
            darkTok = "";

        var light = ResolveColorTokenOrSelf(lightTok);
        var dark = ResolveColorTokenOrSelf(darkTok);
        if (string.IsNullOrWhiteSpace(light) && string.IsNullOrWhiteSpace(dark))
            return false;

        expanded = AppThemeBindingResolver.BuildBindingMarkup(
            string.IsNullOrWhiteSpace(light) ? null : light,
            string.IsNullOrWhiteSpace(dark) ? null : dark);
        return !string.Equals(expanded, raw?.Trim().Trim('\'', '"'), StringComparison.Ordinal);
    }

    /// <summary>
    /// Attributes whose values are paints — safe to rewrite Color resource keys to hex.
    /// <c>Text</c>, <c>Title</c>, placeholders, etc. must not be rewritten (Green → #16A34A).
    /// </summary>
    internal static bool IsColorValuedAttribute(string attributeName)
    {
        if (string.IsNullOrWhiteSpace(attributeName))
            return false;
        var leaf = attributeName;
        var dot = attributeName.LastIndexOf('.');
        if (dot >= 0 && dot < attributeName.Length - 1)
            leaf = attributeName[(dot + 1)..];

        return leaf.Equals("Background", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("TextColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("Color", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("Fill", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("Stroke", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("BorderColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("TintColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("ShadowColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("PlaceholderColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("CaretColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("UnderlineColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("pressedBackgroundColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("hoveredBackgroundColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("MinimumTrackColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("MaximumTrackColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("ThumbColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("OnColor", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("ssDisabledForeground", StringComparison.OrdinalIgnoreCase) ||
               leaf.Equals("ssDisabledBackground", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Light/Dark pair from Colors.xaml tokens, falling back when the app has no theme palette.
    /// </summary>
    public string ThemeBinding(string lightKey, string darkKey, string fallbackLight, string fallbackDark)
    {
        var light = TryResolveColorToken(lightKey, out var lh) ? lh : fallbackLight;
        var dark = TryResolveColorToken(darkKey, out var dh) ? dh : fallbackDark;
        return AppThemeBindingResolver.BuildBindingMarkup(light, dark);
    }

    public bool TryResolveColorToken(string? raw, out string hex)
    {
        hex = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var token = raw.Trim().Trim('\'', '"');
        if (token.StartsWith('#'))
        {
            hex = token;
            return true;
        }

        if (MauiStyleCatalog.IsResourceMarkup(token))
        {
            if (!TryResolveResource(token, out var fromMarkup))
                return false;
            token = fromMarkup;
        }

        return TryResolveColorTokenKey(token, out hex);
    }

    private string ResolveColorTokenOrSelf(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return "";
        return TryResolveColorTokenKey(token.Trim(), out var hex) ? hex : token.Trim();
    }

    private bool TryResolveColorTokenKey(string token, out string hex)
    {
        hex = string.Empty;
        if (string.IsNullOrWhiteSpace(token)) return false;
        if (token.StartsWith('#'))
        {
            hex = token;
            return true;
        }

        if (_values.TryGetValue(token, out var found) && !string.IsNullOrWhiteSpace(found))
        {
            // Nested AppThemeColor resources store binding markup — pick Light.
            if (AppThemeBindingResolver.TryResolve(found, isDark: false, out var nested) &&
                nested.StartsWith('#'))
            {
                hex = nested;
                return true;
            }

            if (found.StartsWith('#'))
            {
                hex = found;
                return true;
            }
        }

        return false;
    }

    private void ApplyStyleSetters(MauiXamlNode node, MauiStyleInfo style, List<MauiMigrationDiagnostic> diagnostics)
        => ApplyStyleSetters(node, style, diagnostics, inlineKeys: null);

    private void ApplyStyleSetters(
        MauiXamlNode node,
        MauiStyleInfo style,
        List<MauiMigrationDiagnostic> diagnostics,
        HashSet<string>? inlineKeys)
    {
        // Snapshot XAML inline attrs/bindings once. Derived Style setters must override BasedOn
        // (KeyboardKeyNumber.BackgroundColor=#80AA0000 over AvatarViewSamplesBase Black).
        // True inline attributes still win over every Style layer.
        inlineKeys ??= new HashSet<string>(
            node.Attributes.Keys.Concat(node.Bindings.Keys),
            StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(style.BasedOnKey) &&
            _styles.TryGetValue(style.BasedOnKey, out var baseStyle))
        {
            ApplyStyleSetters(node, baseStyle, diagnostics, inlineKeys);
        }

        // MAUI replaces VisualStateManager on a derived Style. Tonal Pressed is Opacity,
        // so the inherited Primary pressed fill must not flash on that button.
        if (style.HasVisualStateGroups)
        {
            if (!inlineKeys.Contains("pressedBackgroundColor"))
                node.Attributes.Remove("pressedBackgroundColor");
            if (!inlineKeys.Contains("pressedOpacity"))
                node.Attributes.Remove("pressedOpacity");
        }

        foreach (var setter in style.Setters)
        {
            if (inlineKeys.Contains(setter.Property))
                continue;

            var value = setter.Value;
            if (TryResolveResource(value, out var resolved))
                value = resolved;

            node.Attributes[setter.Property] = value;
        }
    }

    private void IngestDictionary(
        XElement dict,
        string xamlPath,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        // Merged dictionaries / Source=
        var source = dict.Attribute("Source")?.Value
                     ?? dict.Attributes().FirstOrDefault(a => a.Name.LocalName == "Source")?.Value;
        if (!string.IsNullOrWhiteSpace(source))
        {
            var mergedPath = ResolveMergedPath(xamlPath, source);
            if (mergedPath is not null && File.Exists(mergedPath))
                LoadXamlResources(mergedPath, Path.GetRelativePath(Path.GetDirectoryName(xamlPath) ?? ".", mergedPath), diagnostics);
        }

        foreach (var child in dict.Elements())
        {
            var local = child.Name.LocalName;
            if (local.Equals("ResourceDictionary", StringComparison.Ordinal))
            {
                IngestDictionary(child, xamlPath, relativePath, diagnostics);
                continue;
            }

            if (local.Equals("MergedDictionaries", StringComparison.Ordinal) ||
                local.EndsWith(".MergedDictionaries", StringComparison.Ordinal))
            {
                foreach (var nested in child.Elements())
                {
                    // Xamarin: <local:Colors /> names a ResourceDictionary type, not Source=.
                    var typePath = ResolveTypeNamedDictionary(xamlPath, nested.Name.LocalName);
                    if (typePath is not null)
                    {
                        LoadXamlResources(
                            typePath,
                            Path.GetRelativePath(Path.GetDirectoryName(xamlPath) ?? ".", typePath),
                            diagnostics);
                        continue;
                    }

                    IngestDictionary(nested, xamlPath, relativePath, diagnostics);
                }
                continue;
            }

            var key = child.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value;

            if (local.Equals("Style", StringComparison.Ordinal))
            {
                var style = ParseStyle(child);
                if (style is null) continue;
                if (!string.IsNullOrWhiteSpace(key))
                    _styles[key] = style;
                else if (!string.IsNullOrWhiteSpace(style.TargetType))
                {
                    var target = NormalizeTargetType(style.TargetType);
                    if (_loadingPagePath is not null &&
                        _pageImplicitStyles.TryGetValue(_loadingPagePath, out var pageStyles))
                        pageStyles[target] = style;
                    else
                        _implicitStyles[target] = style;
                }
                continue;
            }

            if (string.IsNullOrWhiteSpace(key))
                continue;

            if (TryExtractResourceValue(child, out var value))
                _values[key] = value;
            else
                // Page-local ControlTemplate / DataTemplate keys are expanded by the hoister.
                _declaredKeys.Add(key);
        }
    }

    /// <summary>
    /// Record <c>x:Key</c> values from a XAML file that is not a migrated page
    /// (template-only <c>Controls/*.xaml</c>) so StaticResource lookups are not reported missing.
    /// </summary>
    public void RegisterDeclaredKeys(string xamlPath)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Load(xamlPath, LoadOptions.SetLineInfo);
        }
        catch
        {
            return;
        }

        foreach (var el in doc.Descendants())
        {
            var key = el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value;
            if (!string.IsNullOrWhiteSpace(key))
                _declaredKeys.Add(key);
        }
    }

    private static MauiStyleInfo? ParseStyle(XElement styleEl)
    {
        var target = styleEl.Attribute("TargetType")?.Value
                     ?? styleEl.Attributes().FirstOrDefault(a => a.Name.LocalName == "TargetType")?.Value
                     ?? string.Empty;
        var basedOn = styleEl.Attribute("BasedOn")?.Value
                      ?? styleEl.Attributes().FirstOrDefault(a => a.Name.LocalName == "BasedOn")?.Value;
        var basedOnKey = ExtractResourceKey(basedOn ?? string.Empty);

        var style = new MauiStyleInfo
        {
            TargetType = StripTypeName(target),
            BasedOnKey = basedOnKey
        };

        foreach (var setter in styleEl.Elements().Where(e => e.Name.LocalName == "Setter"))
        {
            var prop = setter.Attribute("Property")?.Value
                       ?? setter.Attributes().FirstOrDefault(a => a.Name.LocalName == "Property")?.Value;
            if (string.IsNullOrWhiteSpace(prop))
                continue;
            var val = setter.Attribute("Value")?.Value
                      ?? setter.Attributes().FirstOrDefault(a => a.Name.LocalName == "Value")?.Value;
            if (val is not null)
            {
                style.Setters.Add(new MauiStyleSetter(prop.Trim(), val.Trim()));
                continue;
            }

            // Style VisualState Disabled / Pressed setters become button chrome.
            if (prop.Contains("VisualStateManager", StringComparison.OrdinalIgnoreCase))
            {
                style.HasVisualStateGroups = true;
                HarvestButtonVisualStates(style, setter);
            }

            // Complex Setter.Value (e.g. Shadow Brush/Opacity/Radius/Offset).
            if (prop.Equals("Shadow", StringComparison.OrdinalIgnoreCase))
            {
                var scratch = new MauiXamlNode { ElementName = "AvatarView" };
                MauiXamlParser.StampShadowAttributes(scratch, setter);
                foreach (var kv in scratch.Attributes)
                    style.Setters.Add(new MauiStyleSetter(kv.Key, kv.Value));
            }
        }

        HarvestButtonVisualStates(style, styleEl);
        return style;
    }

    private static void HarvestButtonVisualStates(MauiStyleInfo style, XElement root)
    {
        foreach (var state in root.Descendants().Where(e => e.Name.LocalName == "VisualState"))
        {
            var name = state.Attribute("Name")?.Value
                       ?? state.Attributes().FirstOrDefault(a => a.Name.LocalName == "Name")?.Value
                       ?? "";
            var disabled = name.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
            var pressed = name.Equals("Pressed", StringComparison.OrdinalIgnoreCase);
            if (!disabled && !pressed)
                continue;
            if (pressed)
                style.HasVisualStateGroups = true;
            foreach (var setter in state.Descendants().Where(e => e.Name.LocalName == "Setter"))
            {
                var prop = setter.Attribute("Property")?.Value
                           ?? setter.Attributes().FirstOrDefault(a => a.Name.LocalName == "Property")?.Value;
                var val = setter.Attribute("Value")?.Value
                          ?? setter.Attributes().FirstOrDefault(a => a.Name.LocalName == "Value")?.Value;
                if (string.IsNullOrWhiteSpace(prop) || val is null)
                    continue;
                if (disabled && prop.Equals("TextColor", StringComparison.OrdinalIgnoreCase))
                    style.Setters.Add(new MauiStyleSetter("ssDisabledForeground", val.Trim()));
                else if (disabled &&
                         (prop.Equals("Background", StringComparison.OrdinalIgnoreCase) ||
                          prop.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase)))
                    style.Setters.Add(new MauiStyleSetter("ssDisabledBackground", val.Trim()));
                else if (pressed &&
                         (prop.Equals("Background", StringComparison.OrdinalIgnoreCase) ||
                          prop.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase)))
                    style.Setters.Add(new MauiStyleSetter("pressedBackgroundColor", val.Trim()));
                else if (pressed && prop.Equals("Opacity", StringComparison.OrdinalIgnoreCase))
                    style.Setters.Add(new MauiStyleSetter("pressedOpacity", val.Trim()));
            }
        }
    }

    private bool TryGetImplicitStyle(string target, out MauiStyleInfo style)
    {
        if (_activePagePath is not null &&
            _pageImplicitStyles.TryGetValue(_activePagePath, out var pageStyles) &&
            pageStyles.TryGetValue(target, out style!))
            return true;
        return _implicitStyles.TryGetValue(target, out style!);
    }

    private static bool TryExtractResourceValue(XElement el, out string value)
    {
        value = string.Empty;
        var local = el.Name.LocalName;

        if (local.Equals("Color", StringComparison.Ordinal) ||
            local.Equals("x:String", StringComparison.Ordinal) ||
            local.Equals("String", StringComparison.Ordinal) ||
            local.Equals("Double", StringComparison.Ordinal) ||
            local.Equals("x:Double", StringComparison.Ordinal) ||
            local.Equals("Int32", StringComparison.Ordinal) ||
            local.Equals("Thickness", StringComparison.Ordinal) ||
            local.Equals("CornerRadius", StringComparison.Ordinal) ||
            local.Equals("OnPlatform", StringComparison.Ordinal))
        {
            value = (el.Value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(value))
                value = el.Attribute("Default")?.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(value) &&
                local.Equals("OnPlatform", StringComparison.Ordinal) &&
                OnPlatformResolver.TryResolveElementIntent(el, out var platformValue))
                value = platformValue;
            return !string.IsNullOrWhiteSpace(value);
        }

        // CreateHandlerDemo <controls:UriVideoSource x:Key="…" Uri="…" /> → the Video source: string.
        if (local is "UriVideoSource" or "FileVideoSource" or "ResourceVideoSource")
        {
            var attr = local switch { "UriVideoSource" => "Uri", "FileVideoSource" => "File", _ => "Path" };
            value = el.Attributes().FirstOrDefault(a => a.Name.LocalName == attr)?.Value?.Trim() ?? string.Empty;
            return value.Length > 0;
        }

        if (local.Equals("FontImageSource", StringComparison.Ordinal))
        {
            var glyph = el.Attribute("Glyph")?.Value?.Trim()
                        ?? el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Glyph")?.Value?.Trim()
                        ?? "";
            var color = el.Attribute("Color")?.Value?.Trim()
                        ?? el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Color")?.Value?.Trim()
                        ?? "White";
            if (string.IsNullOrWhiteSpace(glyph))
                return false;
            value = "fonticon:" + glyph + "|" + color;
            return true;
        }

        if (local.Equals("SolidColorBrush", StringComparison.Ordinal))
        {
            value = el.Attribute("Color")?.Value?.Trim()
                    ?? el.Value?.Trim()
                    ?? string.Empty;
            return !string.IsNullOrWhiteSpace(value);
        }

        // RadialGradientBrush (Animations StageGlow) → radial:#center:#edge for soft Ellipse glow.
        if (local.Equals("RadialGradientBrush", StringComparison.Ordinal))
        {
            var stops = el.Descendants()
                .Where(e => e.Name.LocalName.Equals("GradientStop", StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Attribute("Color")?.Value?.Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Cast<string>()
                .ToList();
            if (stops.Count >= 2)
            {
                value = $"radial:{stops[0]}:{stops[^1]}";
                return true;
            }

            if (stops.Count == 1)
            {
                value = stops[0];
                return true;
            }
        }

        // LinearGradientBrush resource → first/last stops as solid fallback (paths/strokes).
        if (local.Equals("LinearGradientBrush", StringComparison.Ordinal))
        {
            var stops = el.Descendants()
                .Where(e => e.Name.LocalName.Equals("GradientStop", StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Attribute("Color")?.Value?.Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Cast<string>()
                .ToList();
            if (stops.Count > 0)
            {
                value = stops[0];
                return true;
            }
        }

        // CommunityToolkit AppThemeColor / AppThemeObject → AppThemeBinding markup for Live host.
        if (local.Equals("AppThemeColor", StringComparison.Ordinal) ||
            local.Equals("AppThemeObject", StringComparison.Ordinal))
        {
            var light = el.Attribute("Light")?.Value?.Trim()
                        ?? el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Light")?.Value?.Trim();
            var dark = el.Attribute("Dark")?.Value?.Trim()
                       ?? el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Dark")?.Value?.Trim();
            var def = el.Attribute("Default")?.Value?.Trim()
                      ?? el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Default")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(light) && string.IsNullOrWhiteSpace(dark) &&
                string.IsNullOrWhiteSpace(def))
                return false;
            value = AppThemeBindingResolver.BuildBindingMarkup(light, dark, def);
            return true;
        }

        // Generic: use Color= or Value= or element text.
        value = el.Attribute("Color")?.Value?.Trim()
                ?? el.Attribute("Value")?.Value?.Trim()
                ?? el.Value?.Trim()
                ?? string.Empty;
        return !string.IsNullOrWhiteSpace(value);
    }

    private static IEnumerable<XElement> FindResourceDictionaries(XElement root)
    {
        if (root.Name.LocalName.Equals("ResourceDictionary", StringComparison.Ordinal))
            yield return root;

        foreach (var el in root.DescendantsAndSelf())
        {
            var name = el.Name.LocalName;
            if (name.EndsWith(".Resources", StringComparison.Ordinal) ||
                name.Equals("Resources", StringComparison.Ordinal))
            {
                foreach (var child in el.Elements())
                {
                    if (child.Name.LocalName.Equals("ResourceDictionary", StringComparison.Ordinal))
                        yield return child;
                    else
                        yield return el; // treat Resources content as a dictionary body
                }
            }
        }
    }

    private static string? ResolveMergedPath(string fromXaml, string source)
    {
        var dir = Path.GetDirectoryName(fromXaml);
        if (dir is null) return null;
        var cleaned = source.Replace('\\', '/').Trim();
        if (cleaned.StartsWith("ms-appx:///", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["ms-appx:///".Length..];
        return Path.GetFullPath(Path.Combine(dir, cleaned.Replace('/', Path.DirectorySeparatorChar)));
    }

    /// <summary>
    /// Xamarin merged dictionaries are type names (<c>&lt;local:Colors /&gt;</c>) that live in
    /// <c>Colors.xaml</c> beside App.xaml or one folder up.
    /// </summary>
    private static string? ResolveTypeNamedDictionary(string fromXaml, string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName) ||
            typeName.Equals("ResourceDictionary", StringComparison.OrdinalIgnoreCase) ||
            typeName.Contains('.', StringComparison.Ordinal))
            return null;

        var dir = Path.GetDirectoryName(fromXaml);
        for (var i = 0; i < 4 && dir is not null; i++)
        {
            var candidate = Path.Combine(dir, typeName + ".xaml");
            if (File.Exists(candidate))
                return Path.GetFullPath(candidate);
            var parent = Path.GetDirectoryName(dir);
            if (parent == dir) break;
            dir = parent;
        }

        return null;
    }

    private static string StripTypeName(string targetType)
    {
        if (string.IsNullOrWhiteSpace(targetType)) return string.Empty;
        var t = targetType.Trim().Trim('{', '}');
        // "{x:Type Button}" or "Button" or "clr-namespace:...;assembly=...Button"
        if (t.Contains("Type ", StringComparison.OrdinalIgnoreCase))
        {
            var parts = t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            t = parts[^1];
        }
        var lastDot = t.LastIndexOf('.');
        if (lastDot >= 0) t = t[(lastDot + 1)..];
        var colon = t.LastIndexOf(':');
        if (colon >= 0) t = t[(colon + 1)..];
        return NormalizeTargetType(t);
    }

    private static string NormalizeTargetType(string name)
        => name.Trim();

    /// <summary>Original custom control type, kept when the scanner renames it to its base control.</summary>
    public const string CustomTypeAttribute = "ssCustomType";

    /// <summary>XAML implicit styles match the exact type, so a custom control's own style wins over its base's.</summary>
    private bool TryGetImplicitStyleFor(MauiXamlNode node, out MauiStyleInfo style)
    {
        if (node.Attributes.TryGetValue(CustomTypeAttribute, out var customType) &&
            TryGetImplicitStyle(NormalizeTargetType(customType), out style))
            return true;
        return TryGetImplicitStyle(NormalizeTargetType(node.ElementName), out style);
    }

    private static bool IsIgnoredPath(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath);
        var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(p => p.Equals("bin", StringComparison.OrdinalIgnoreCase)
                              || p.Equals("obj", StringComparison.OrdinalIgnoreCase)
                              || p.EndsWith("-TalkDSL", StringComparison.OrdinalIgnoreCase)
                              || p.Equals("Generated", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class MauiStyleInfo
{
    public string TargetType { get; set; } = string.Empty;
    public string? BasedOnKey { get; set; }
    public bool HasVisualStateGroups { get; set; }
    public List<MauiStyleSetter> Setters { get; } = new();
}

public sealed record MauiStyleSetter(string Property, string Value);
