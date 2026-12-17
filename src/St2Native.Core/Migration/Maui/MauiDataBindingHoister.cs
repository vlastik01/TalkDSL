using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Data-binding chrome that remigrate must bake before emit:
/// Separator hairlines, Expander grids, RelativeSource Self size,
/// FontImageSource glyphs, and CardViewExpander tap-to-hide.
/// </summary>
internal static class MauiDataBindingHoister
{
    public static void Apply(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            RewriteTree(page.RootContent);
            RewriteTree(page.FlyoutContent);
            RewriteTree(page.DetailContent);
            if (page.RootContent?.ItemTemplate is not null)
                RewriteTree(page.RootContent.ItemTemplate);
        }
    }

    public static void ApplyAfterStyles(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            RewriteFontIcons(page.RootContent);
            RewriteFontIcons(page.FlyoutContent);
            RewriteFontIcons(page.DetailContent);
            StampExpanderCards(page);
            BakeExpandedChevrons(page.RootContent);
            SeedPageFullname(page);
        }
    }

    public static void WireExpanderTaps(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            var vm = page.ViewModel;
            if (vm is null) continue;
            var code = page.CodeBehindFilePath is not null && File.Exists(page.CodeBehindFilePath)
                ? File.ReadAllText(page.CodeBehindFilePath)
                : "";
            var hides = code.Contains("IsVisible = false", StringComparison.Ordinal) ||
                        code.Contains("IsVisible=false", StringComparison.Ordinal);
            if (hides)
                WireHide(page.RootContent, vm);
            var expanded = vm.Properties.FirstOrDefault(p => p.Key.Equals("isExpanded", StringComparison.OrdinalIgnoreCase));
            if (expanded is not null)
                expanded.TalkDSLDefault = "true";
            else if (page.RootContent is not null && TreeHasMaterial(page.RootContent, "\ue5ce"))
                EnsureBool(vm, "isExpanded", "true");
        }
    }

    private static void RewriteTree(MauiXamlNode? node)
    {
        if (node is null) return;

        if (node.ElementName.Equals("Separator", StringComparison.OrdinalIgnoreCase))
        {
            node.ElementName = "BoxView";
            if (!node.Attributes.ContainsKey("HeightRequest"))
                node.Attributes["HeightRequest"] = "1";
            if (!node.Attributes.ContainsKey("Color") && !node.Bindings.ContainsKey("Color"))
                node.Attributes["Color"] = "{AppThemeBinding Light=#E3E0EC, Dark=#353146}";
        }

        if (node.ElementName.Equals("Expander", StringComparison.OrdinalIgnoreCase))
            node.ElementName = "Grid";

        if (node.Bindings.TryGetValue("HeightRequest", out var heightBind) &&
            IsSelfPath(heightBind, "WidthRequest") &&
            node.Attributes.TryGetValue("WidthRequest", out var width) &&
            !string.IsNullOrWhiteSpace(width) &&
            !width.TrimStart().StartsWith('{'))
        {
            node.Attributes["HeightRequest"] = width;
            node.Bindings.Remove("HeightRequest");
        }

        if (node.ItemTemplate is not null)
            RewriteTree(node.ItemTemplate);
        foreach (var child in node.Children)
            RewriteTree(child);
    }

    private static bool IsSelfPath(MauiBinding binding, string path)
    {
        var raw = binding.RawExpression ?? "";
        return binding.Path.Equals(path, StringComparison.OrdinalIgnoreCase) &&
               raw.Contains("RelativeSource", StringComparison.OrdinalIgnoreCase) &&
               raw.Contains("Self", StringComparison.OrdinalIgnoreCase);
    }

    private static void RewriteFontIcons(MauiXamlNode? node)
    {
        if (node is null) return;
        if (node.ElementName.Equals("Image", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("Source", out var src) &&
            src.StartsWith("fonticon:", StringComparison.Ordinal))
        {
            var body = src["fonticon:".Length..];
            var bar = body.LastIndexOf('|');
            var glyphRaw = bar >= 0 ? body[..bar] : body;
            var color = bar >= 0 ? body[(bar + 1)..] : "White";
            node.ElementName = "Label";
            node.Attributes["Text"] = ResolveGlyph(glyphRaw);
            node.Attributes["FontFamily"] = "MaterialIcons";
            node.Attributes["TextColor"] = color;
            node.Attributes["HorizontalTextAlignment"] = "Center";
            node.Attributes["VerticalTextAlignment"] = "Center";
            node.Attributes.Remove("Source");
        }
        if (node.ItemTemplate is not null)
            RewriteFontIcons(node.ItemTemplate);
        foreach (var child in node.Children)
            RewriteFontIcons(child);
    }

    private static string ResolveGlyph(string raw)
    {
        var m = Regex.Match(raw, @"MaterialIcons\.(?<name>[A-Za-z0-9_]+)", RegexOptions.IgnoreCase);
        var name = m.Success ? m.Groups["name"].Value : raw.Trim();
        return name switch
        {
            "Person" => "\ue7fd",
            "Face" => "\ue87c",
            "Pets" => "\ue91d",
            "Backspace" => "\ue14a",
            "ExpandMore" => "\ue5cf",
            "ExpandLess" => "\ue5ce",
            _ => name.Length == 1 ? name : "\ue7fd"
        };
    }

    private static void StampExpanderCards(MauiPageInfo page)
    {
        var index = 0;
        void Walk(MauiXamlNode? node)
        {
            if (node is null) return;
            if (node.ElementName.Equals("CardViewExpander", StringComparison.OrdinalIgnoreCase) ||
                node.Attributes.ContainsKey("IsExpanded") ||
                node.Bindings.ContainsKey("IsExpanded"))
            {
                index++;
                var key = "cardVisible" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                node.Attributes["ssVisibleKey"] = key;
                StampVisible(node, key);
            }
            foreach (var child in node.Children)
                Walk(child);
        }
        Walk(page.RootContent);
    }

    private static bool LooksLikeExpanderCard(MauiXamlNode node)
    {
        // Expanded CardViewExpander templates keep ExpandMore and a tap handler host.
        return TreeHasText(node, "ExpandMore") || TreeHasMaterial(node, "\ue5cf");
    }

    private static bool TreeHasText(MauiXamlNode node, string needle)
    {
        if (node.Attributes.TryGetValue("Text", out var text) &&
            text.Contains(needle, StringComparison.OrdinalIgnoreCase))
            return true;
        return node.Children.Any(c => TreeHasText(c, needle));
    }

    private static bool TreeHasMaterial(MauiXamlNode node, string glyph)
    {
        if (node.Attributes.TryGetValue("Text", out var text) && text.Contains(glyph, StringComparison.Ordinal))
            return true;
        return node.Children.Any(c => TreeHasMaterial(c, glyph));
    }

    private static void StampVisible(MauiXamlNode node, string key)
    {
        node.Attributes["ssVisibleKey"] = key;
        if (node.Bindings.ContainsKey("IsVisible") ||
            (node.Attributes.TryGetValue("IsVisible", out var vis) && vis.Contains("MultiBinding", StringComparison.OrdinalIgnoreCase)))
        {
            node.Bindings["IsVisible"] = new MauiBinding(key, null, null, "{Binding " + key + "}");
            node.Attributes.Remove("IsVisible");
        }
        foreach (var child in node.Children)
            StampVisible(child, key);
    }

    private static void BakeExpandedChevrons(MauiXamlNode? node)
    {
        if (node is null) return;
        var expanded = (node.Attributes.TryGetValue("IsExpanded", out var flag) &&
                        flag.Equals("True", StringComparison.OrdinalIgnoreCase)) ||
                       node.Attributes.ContainsKey("ssVisibleKey");
        if (expanded)
            ReplaceExpandMore(node);
        foreach (var child in node.Children)
            BakeExpandedChevrons(child);
    }

    private static void ReplaceExpandMore(MauiXamlNode node)
    {
        if (node.Attributes.TryGetValue("Text", out var text))
        {
            if (text.Contains("ExpandMore", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("\ue5cf", StringComparison.Ordinal))
                node.Attributes["Text"] = "\ue5ce";
        }
        foreach (var child in node.Children)
            ReplaceExpandMore(child);
    }

    private static void WireHide(MauiXamlNode? node, MauiViewModelInfo vm)
    {
        if (node is null) return;
        if (node.Attributes.TryGetValue("ssVisibleKey", out var key) &&
            node.HoistedEventCommands.ContainsKey("onTap"))
        {
            EnsureBool(vm, key, "true");
            var msg = "hide" + char.ToUpperInvariant(key[0]) + key[1..];
            if (!vm.Commands.Any(c => c.MessageSymbol.Equals(msg, StringComparison.OrdinalIgnoreCase)))
            {
                var cmd = new MauiCommandInfo
                {
                    CommandName = msg,
                    MessageSymbol = msg,
                    MethodName = msg
                };
                cmd.Operations.Add(new SetPropertyOp(key, "false"));
                vm.Commands.Add(cmd);
            }
            node.HoistedEventCommands["onTap"] = msg;
        }
        foreach (var child in node.Children)
            WireHide(child, vm);
    }

    private static void EnsureBool(MauiViewModelInfo vm, string key, string defaultValue)
    {
        if (vm.Properties.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            return;
        vm.Properties.Add(new MauiStateProperty
        {
            ClrName = key,
            Key = key,
            TypeName = "bool",
            TalkDSLDefault = defaultValue
        });
    }

    private static void SeedPageFullname(MauiPageInfo page)
    {
        if (page.ViewModel is null || string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
            return;
        var text = File.ReadAllText(page.CodeBehindFilePath);
        var fore = Regex.Match(text, @"Forename\s*=\s*""(?<v>[^""]*)""");
        var sur = Regex.Match(text, @"Surname\s*=\s*""(?<v>[^""]*)""");
        if (!fore.Success || !sur.Success) return;
        var full = (fore.Groups["v"].Value + " " + sur.Groups["v"].Value).Trim();
        var prop = page.ViewModel.Properties.FirstOrDefault(p => p.Key.Equals("fullname", StringComparison.OrdinalIgnoreCase));
        if (prop is null)
        {
            page.ViewModel.Properties.Add(new MauiStateProperty
            {
                ClrName = "Fullname",
                Key = "fullname",
                TypeName = "string",
                TalkDSLDefault = MauiNaming.EscapeSmalltalkString(full)
            });
        }
        else if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''")
            prop.TalkDSLDefault = MauiNaming.EscapeSmalltalkString(full);
    }
}
