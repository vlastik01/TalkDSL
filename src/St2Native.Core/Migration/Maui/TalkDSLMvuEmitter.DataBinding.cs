using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

public static partial class TalkDSLMvuEmitter
{
    private static string ReadPageCodeBehind(MauiPageInfo page)
    {
        if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
            return "";
        return File.ReadAllText(page.CodeBehindFilePath);
    }

    private static void DetectDataBindingPage(MauiPageInfo page, MauiProjectInfo project, PageEmitContext ctx)
    {
        var xaml = !string.IsNullOrWhiteSpace(page.XamlFilePath) && File.Exists(page.XamlFilePath)
            ? File.ReadAllText(page.XamlFilePath)
            : "";
        ctx.HasDateTimeStaticBinding = xaml.Contains("DateTime.Now", StringComparison.Ordinal);
        ctx.HasPiStaticBinding = xaml.Contains("Math.PI", StringComparison.Ordinal);
        if (ctx.HasDateTimeStaticBinding)
        {
            SeedHelper(ctx, "NowDisplay", "'' nowDateTimeDisplay");
            SeedHelper(ctx, "NowTicks", "'' nowDateTimeTicks");
            SeedHelper(ctx, "NowMonth", "'' nowMonthName");
            SeedHelper(ctx, "NowLongDate", "'' nowLongDate");
        }
        if (ctx.HasPiStaticBinding)
            SeedHelper(ctx, "Pi", "3.141592653589793");

        StampInheritedBindingSources(page.RootContent, null);
        StampStaticBindingContexts(page.RootContent, null);
        DetectNamedSlider(page.RootContent, ctx);
        if (ctx.CodeBehindText.Contains("SetBinding", StringComparison.Ordinal) &&
            (ctx.CodeBehindText.Contains("Rotation", StringComparison.Ordinal) ||
             ctx.CodeBehindText.Contains("Scale", StringComparison.Ordinal)))
        {
            ctx.HasNamedSliderSource = true;
            if (TreeHasSliderValue(page.RootContent, out var sliderValue))
                ctx.NamedSliderDefault = sliderValue;
        }

        DetectReverseOpacity(page.RootContent, ctx);
        DetectSelectedItemColorPreview(page.RootContent, ctx);
        DetectCollectionSelection(page, project, ctx);

        if (ctx.HasReverseOpacityBinding)
        {
            var opacity = ctx.EnsureProperty("Opacity");
            opacity.TypeName = "double";
            opacity.TalkDSLDefault = "1";
            ctx.EditableKeys.Add(opacity.Key);
        }

        if (ctx.HasNamedSliderSource)
        {
            var slider = ctx.EnsureProperty("SliderValue");
            slider.TypeName = "double";
            slider.TalkDSLDefault = ctx.NamedSliderDefault;
            ctx.EditableKeys.Add(slider.Key);
        }
        EnsureNamedControls(page.RootContent, ctx);
        if (ctx.HasSelectedItemColorPreview)
        {
            var color = ctx.EnsureProperty("Color");
            if (string.IsNullOrWhiteSpace(color.TalkDSLDefault) || color.TalkDSLDefault == "''")
                color.TalkDSLDefault = "''";
        }
    }

    private static void EnsureNamedControls(MauiXamlNode? node, PageEmitContext ctx)
    {
        if (node is null)
            return;
        if (TryNamedSwitchKey(node, out var switchKey))
        {
            var prop = ctx.EnsureProperty(char.ToUpperInvariant(switchKey[0]) + switchKey[1..], isBoolean: true);
            prop.TalkDSLDefault = "false";
            ctx.EditableKeys.Add(prop.Key);
        }
        else if ((node.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase) ||
                  node.ElementName.Equals("Editor", StringComparison.OrdinalIgnoreCase)) &&
                 TryControlName(node, out var entryKey) &&
                 !node.Bindings.ContainsKey("Text"))
        {
            var prop = ctx.EnsureProperty(char.ToUpperInvariant(entryKey[0]) + entryKey[1..]);
            if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''")
                prop.TalkDSLDefault = "''";
            ctx.EditableKeys.Add(prop.Key);
        }
        foreach (var child in node.Children)
            EnsureNamedControls(child, ctx);
    }

    private static void SeedHelper(PageEmitContext ctx, string clrName, string value)
    {
        var prop = ctx.EnsureProperty(clrName);
        prop.TalkDSLDefault = value;
    }

    private static void StampInheritedBindingSources(MauiXamlNode? node, string? inherited)
    {
        if (node is null)
            return;
        var source = inherited;
        if (TryXamlReferenceName(node, "BindingContext", out var own))
            source = own;
        if (!string.IsNullOrWhiteSpace(source))
            node.Attributes["ssBindingSource"] = source;
        foreach (var child in node.Children)
            StampInheritedBindingSources(child, source);
        if (node.ItemTemplate is not null)
            StampInheritedBindingSources(node.ItemTemplate, source);
    }

    private static void StampStaticBindingContexts(MauiXamlNode? node, string? inherited)
    {
        if (node is null)
            return;
        var source = inherited;
        var raw = node.Attributes.GetValueOrDefault("BindingContext") ?? "";
        if (node.Bindings.TryGetValue("BindingContext", out var bind))
            raw = bind.RawExpression ?? raw;
        if (raw.Contains("DateTime.Now", StringComparison.Ordinal))
            source = "dateTime";
        else if (raw.Contains("Math.PI", StringComparison.Ordinal))
            source = "pi";
        if (!string.IsNullOrWhiteSpace(source))
            node.Attributes["ssStaticBind"] = source;
        foreach (var child in node.Children)
            StampStaticBindingContexts(child, source);
    }

    private static void DetectNamedSlider(MauiXamlNode? node, PageEmitContext ctx)
    {
        if (node is null)
            return;
        if (node.ElementName.Equals("Slider", StringComparison.OrdinalIgnoreCase) &&
            TryControlName(node, out _))
        {
            if (TreeUsesSliderValue(ctx.RootContent, node))
            {
                ctx.HasNamedSliderSource = true;
                if (node.Attributes.TryGetValue("Value", out var lit) &&
                    double.TryParse(lit, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    ctx.NamedSliderDefault = value.ToString(CultureInfo.InvariantCulture);
            }
        }
        foreach (var child in node.Children)
            DetectNamedSlider(child, ctx);
    }

    private static bool TreeUsesSliderValue(MauiXamlNode? node, MauiXamlNode slider)
    {
        if (node is null)
            return false;
        if (!ReferenceEquals(node, slider))
        {
            foreach (var pair in node.Bindings)
            {
                if (!pair.Key.Equals("Rotation", StringComparison.OrdinalIgnoreCase) &&
                    !pair.Key.Equals("Scale", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!pair.Value.Path.Equals("Value", StringComparison.OrdinalIgnoreCase))
                    continue;
                var raw = pair.Value.RawExpression ?? "";
                if (raw.Contains("x:Reference", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (node.Attributes.TryGetValue("ssBindingSource", out var source) &&
                    TryControlName(slider, out var sliderName) &&
                    source.Equals(sliderName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        foreach (var child in node.Children)
        {
            if (TreeUsesSliderValue(child, slider))
                return true;
        }
        return false;
    }

    private static bool TreeHasSliderValue(MauiXamlNode? node, out string value)
    {
        value = "0";
        if (node is null)
            return false;
        if (node.ElementName.Equals("Slider", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("Value", out var lit) &&
            double.TryParse(lit, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            value = parsed.ToString(CultureInfo.InvariantCulture);
            return true;
        }
        foreach (var child in node.Children)
        {
            if (TreeHasSliderValue(child, out value))
                return true;
        }
        return false;
    }

    private static void DetectReverseOpacity(MauiXamlNode? node, PageEmitContext ctx)
    {
        if (node is null)
            return;
        if (node.ElementName.Equals("Slider", StringComparison.OrdinalIgnoreCase) &&
            node.Bindings.TryGetValue("Value", out var bind) &&
            bind.Path.Equals("Opacity", StringComparison.OrdinalIgnoreCase))
            ctx.HasReverseOpacityBinding = true;
        foreach (var child in node.Children)
            DetectReverseOpacity(child, ctx);
    }

    private static void DetectCollectionSelection(MauiPageInfo page, MauiProjectInfo project, PageEmitContext ctx)
    {
        var list = FindSelectionList(page.RootContent) ?? FindAnyCollection(page.RootContent);
        if (list is null)
            return;
        if (list.Attributes.TryGetValue("SelectionChanged", out var handler) &&
            !string.IsNullOrWhiteSpace(handler))
            ctx.CollectionSelectMessage = MapClickedHandlerSymbol(handler);
        else if (list.Attributes.ContainsKey("ssVideoSelect"))
            ctx.CollectionSelectMessage = "selectVideo";
        else if (ctx.HasSelectedItemColorPreview)
            ctx.CollectionSelectMessage = "collectionViewSelectionChanged";
        else
            return;
        var push = Regex.Match(ctx.CodeBehindText, @"new\s+(?<page>[A-Za-z_][A-Za-z0-9_]*Page)\s*\(");
        if (push.Success && ctx.CodeBehindText.Contains("PushAsync", StringComparison.Ordinal))
        {
            ctx.CollectionPushPageKey = TalkDSLNavStackEmitter.PageKey(push.Groups["page"].Value);
            var dest = project.Pages.FirstOrDefault(p =>
                p.PageName.Equals(push.Groups["page"].Value, StringComparison.OrdinalIgnoreCase));
            if (dest?.RootContent is not null)
            {
                CollectBindingPaths(dest.RootContent, ctx.CollectionCopyKeys);
                CollectFormattedKeys(dest.RootContent, ctx.CollectionCopyKeys);
            }
        }
        if (ctx.HasSelectedItemColorPreview || DetectSelectedItemColorPreview(page.RootContent, ctx))
        {
            if (!ctx.CollectionCopyKeys.Contains("color", StringComparer.OrdinalIgnoreCase))
                ctx.CollectionCopyKeys.Add("color");
        }
    }

    private static MauiXamlNode? FindSelectionList(MauiXamlNode? node)
    {
        if (node is null)
            return null;
        if (node.ElementName is "CollectionView" or "ListView" &&
            node.Attributes.ContainsKey("SelectionChanged"))
            return node;
        foreach (var child in node.Children)
        {
            var found = FindSelectionList(child);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static MauiXamlNode? FindAnyCollection(MauiXamlNode? node)
    {
        if (node is null)
            return null;
        if (node.ElementName is "CollectionView" or "ListView")
            return node;
        foreach (var child in node.Children)
        {
            var found = FindAnyCollection(child);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static void CollectFormattedKeys(MauiXamlNode node, List<string> keys)
    {
        if (node.Attributes.TryGetValue("ssFormattedText", out var formatted))
        {
            foreach (Match match in Regex.Matches(formatted, @"model at: #(?<k>[A-Za-z_][A-Za-z0-9_]*)"))
            {
                var key = match.Groups["k"].Value;
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                    keys.Add(key);
            }
        }
        foreach (var child in node.Children)
            CollectFormattedKeys(child, keys);
    }

    private static bool DetectSelectedItemColorPreview(MauiXamlNode? node, PageEmitContext ctx)
    {
        if (node is null)
            return false;
        var hasContextBind = node.Bindings.TryGetValue("BindingContext", out var contextBind);
        var bindingContext = hasContextBind
            ? (contextBind!.RawExpression ?? contextBind.Path)
            : node.Attributes.GetValueOrDefault("BindingContext") ?? "";
        var contextIsSelected = bindingContext.Contains("SelectedItem", StringComparison.OrdinalIgnoreCase) ||
                                (hasContextBind &&
                                 contextBind!.Path.Equals("SelectedItem", StringComparison.OrdinalIgnoreCase));
        if (contextIsSelected &&
            (node.Bindings.ContainsKey("Color") || node.ElementName.Equals("BoxView", StringComparison.OrdinalIgnoreCase)))
        {
            ctx.HasSelectedItemColorPreview = true;
            return true;
        }
        foreach (var binding in node.Bindings.Values)
        {
            var raw = binding.RawExpression ?? "";
            if (raw.Contains("SelectedItem", StringComparison.OrdinalIgnoreCase) &&
                binding.Path.Equals("Color", StringComparison.OrdinalIgnoreCase))
            {
                ctx.HasSelectedItemColorPreview = true;
                return true;
            }
        }
        foreach (var child in node.Children)
        {
            if (DetectSelectedItemColorPreview(child, ctx))
                return true;
        }
        return false;
    }

    private static void CollectBindingPaths(MauiXamlNode node, List<string> keys)
    {
        foreach (var binding in node.Bindings.Values)
        {
            if (string.IsNullOrWhiteSpace(binding.Path) || binding.Path is "." or "SelectedItem")
                continue;
            var key = MauiNaming.ToCamelCase(binding.Path);
            if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                keys.Add(key);
        }
        foreach (var child in node.Children)
            CollectBindingPaths(child, keys);
    }

    private static void EmitCollectionSelectUpdateBranch(
        PageEmitContext ctx,
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (string.IsNullOrWhiteSpace(ctx.CollectionSelectMessage) ||
            !emittedBranches.Add(ctx.CollectionSelectMessage))
            return;

        if (ctx.VideoSelect is { } videoSelect)
        {
            // HOST_PARITY: VideoTransport — a row tap sets the Video source from the row's resolved resource.
            var parts = videoSelect.Split('|');
            sb.AppendLine($"        #{ctx.CollectionSelectMessage} -> [");
            sb.AppendLine($"            model at: #{parts[0]} putImmutable: ((msg at: #value) at: #{parts[^1]})");
            sb.AppendLine("        ].");
            return;
        }

        if (ctx.ViewModel?.SelectionBranchBody is { } selectionBody)
        {
            sb.AppendLine($"        #{ctx.CollectionSelectMessage} -> [");
            foreach (var line in selectionBody.Split('\n'))
                sb.AppendLine($"            {line}");
            sb.AppendLine("        ].");
            return;
        }

        sb.AppendLine($"        #{ctx.CollectionSelectMessage} -> [");
        sb.AppendLine("            | next item |");
        sb.AppendLine("            item := msg at: #value.");
        sb.AppendLine("            next := model.");
        foreach (var key in ctx.CollectionCopyKeys)
        {
            if (key.Equals("color", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("            next := next at: #color putImmutable: (((item at: #color) ifNil: [ (item at: #hex) ]) asString).");
            else
                sb.AppendLine($"            next := next at: #{key} putImmutable: (item at: #{key}).");
        }
        if (!string.IsNullOrWhiteSpace(ctx.CollectionPushPageKey) && ctx.UsesPushPopNavigation)
        {
            sb.AppendLine("            | stack |");
            sb.AppendLine("            stack := next at: #stack.");
            sb.AppendLine($"            NavStackChrome withNav: #push model: (next at: #stack putImmutable: (stack addImmutable: #{ctx.CollectionPushPageKey}))");
        }
        else
            sb.AppendLine("            next");
        sb.AppendLine("        ].");
    }

    private static bool TryNamedSwitchKey(MauiXamlNode node, out string key)
    {
        key = "";
        if (!node.ElementName.Equals("Switch", StringComparison.OrdinalIgnoreCase))
            return false;
        if (node.Bindings.ContainsKey("IsToggled"))
            return false;
        return TryControlName(node, out key);
    }

    private static bool TryControlName(MauiXamlNode node, out string key)
    {
        key = "";
        if (!node.Attributes.TryGetValue("Name", out var raw) &&
            !node.Attributes.TryGetValue("x:Name", out raw))
            return false;
        raw = raw.Trim();
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        key = MauiNaming.ToCamelCase(raw);
        return key.Length > 0;
    }

    private static bool TryXamlReferenceName(MauiXamlNode node, string attribute, out string name)
    {
        name = "";
        string? raw = null;
        if (node.Attributes.TryGetValue(attribute, out var attr))
            raw = attr;
        else if (node.Bindings.TryGetValue(attribute, out var bind))
            raw = bind.RawExpression;
        if (string.IsNullOrWhiteSpace(raw) ||
            !raw.Contains("x:Reference", StringComparison.OrdinalIgnoreCase))
            return false;
        var match = Regex.Match(raw, @"x:Reference(?:\s+Name)?\s*=?\s*\{?x:Reference\s+(?:Name=)?(?<n>[A-Za-z_][A-Za-z0-9_]*)|(?:Name=)?(?<n2>[A-Za-z_][A-Za-z0-9_]*)\s*\}");
        if (!match.Success)
            match = Regex.Match(raw, @"x:Reference[^A-Za-z_]*(?:Name=)?(?<n>[A-Za-z_][A-Za-z0-9_]*)");
        var token = match.Groups["n"].Success ? match.Groups["n"].Value : match.Groups["n2"].Value;
        if (string.IsNullOrWhiteSpace(token) || token.Equals("x", StringComparison.OrdinalIgnoreCase))
            return false;
        name = MauiNaming.ToCamelCase(token);
        return true;
    }

    private static string ResolveBindingModelName(MauiBinding binding, PageEmitContext ctx)
    {
        if (TryReferencedBindingKey(binding, out var key))
        {
            if (binding.Path.Equals("Time", StringComparison.OrdinalIgnoreCase))
                return "SelectedTime";
            if (binding.Path.Equals("Value", StringComparison.OrdinalIgnoreCase) && ctx.HasNamedSliderSource)
                return "SliderValue";
            if (binding.Path.Equals("IsToggled", StringComparison.OrdinalIgnoreCase) ||
                binding.Path.Equals("Text", StringComparison.OrdinalIgnoreCase) ||
                binding.Path.Equals("Opacity", StringComparison.OrdinalIgnoreCase))
                return char.ToUpperInvariant(key[0]) + key[1..];
        }
        if (ctx.HasNamedSliderSource &&
            binding.Path.Equals("Value", StringComparison.OrdinalIgnoreCase))
            return "SliderValue";
        return binding.Path;
    }

    private static bool TryReferencedBindingKey(MauiBinding binding, out string key)
    {
        key = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("x:Reference", StringComparison.OrdinalIgnoreCase))
            return false;
        var match = Regex.Match(raw, @"x:Reference[^A-Za-z_]*(?:Name=)?(?<n>[A-Za-z_][A-Za-z0-9_]*)");
        if (!match.Success)
            return false;
        key = MauiNaming.ToCamelCase(match.Groups["n"].Value);
        return key.Length > 0;
    }

    private static bool TryEmitStaticBindingText(MauiXamlNode node, MauiBinding binding, PageEmitContext ctx, out string expr)
    {
        expr = "";
        var stamp = node.Attributes.GetValueOrDefault("ssStaticBind") ?? "";
        if (stamp.Equals("pi", StringComparison.Ordinal) && binding.Path is "." or "")
        {
            var format = binding.StringFormat ?? "";
            if (string.IsNullOrWhiteSpace(format))
                expr = "(model at: #pi) asString";
            else
                expr = BuildFormattedStringExpression(format, "(model at: #pi)");
            return true;
        }
        if (stamp.Equals("dateTime", StringComparison.Ordinal) && binding.Path is "." or "")
        {
            var format = binding.StringFormat ?? "";
            if (format.Contains("MMMM", StringComparison.Ordinal))
                expr = BuildFormattedStringExpression(format, "(model at: #nowMonth) asString");
            else if (format.Contains("{0:D}", StringComparison.Ordinal))
                expr = BuildFormattedStringExpression(format, "(model at: #nowLongDate) asString");
            else
                expr = "(model at: #nowDisplay) asString";
            return true;
        }
        if ((stamp.Equals("dateTime", StringComparison.Ordinal) || ctx.HasDateTimeStaticBinding) &&
            binding.Path.Equals("Ticks", StringComparison.OrdinalIgnoreCase))
        {
            expr = BuildFormattedStringExpression(
                binding.StringFormat ?? "{0}",
                "(model at: #nowTicks)");
            return true;
        }
        return false;
    }

    private static bool TryEmitBoolObjectText(MauiBinding binding, PageEmitContext ctx, out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!binding.Path.Equals("IsToggled", StringComparison.OrdinalIgnoreCase) ||
            (!raw.Contains("BoolToObjectConverter", StringComparison.OrdinalIgnoreCase) &&
             (!raw.Contains("TrueObject", StringComparison.OrdinalIgnoreCase) ||
              !raw.Contains("FalseObject", StringComparison.OrdinalIgnoreCase))))
            return false;
        if (!TryReferencedBindingKey(binding, out var key))
            return false;
        if (!TryMarkupValue(raw, "TrueObject", out var trueObject) ||
            !TryMarkupValue(raw, "FalseObject", out var falseObject))
            return false;
        if (trueObject.StartsWith("{", StringComparison.Ordinal) ||
            falseObject.StartsWith("{", StringComparison.Ordinal))
            return false;
        expr =
            $"(((model at: #{key}) == true) ifTrue: [ {MauiNaming.EscapeSmalltalkString(trueObject)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(falseObject)} ])";
        return true;
    }

    private static bool TryEmitBoolColorBinding(MauiXamlNode node, PageEmitContext ctx, out string expr)
    {
        expr = "";
        if (!node.Bindings.TryGetValue("TextColor", out var binding) &&
            !node.Bindings.TryGetValue("Color", out binding))
            return false;
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("BoolToObjectConverter", StringComparison.OrdinalIgnoreCase) &&
            (!raw.Contains("TrueObject", StringComparison.OrdinalIgnoreCase) ||
             !raw.Contains("FalseObject", StringComparison.OrdinalIgnoreCase)))
            return false;
        if (!TryReferencedBindingKey(binding, out var key))
            return false;
        if (!TryMarkupValue(raw, "TrueObject", out var trueObject) ||
            !TryMarkupValue(raw, "FalseObject", out var falseObject))
            return false;
        var yes = ResolveBindingColor(trueObject, ctx);
        var no = ResolveBindingColor(falseObject, ctx);
        expr = $"(((model at: #{key}) == true) ifTrue: [ {yes} ] ifFalse: [ {no} ])";
        return true;
    }

    private static bool TryEmitBoolStyleBinding(
        MauiXamlNode node,
        PageEmitContext ctx,
        out string text,
        out string color,
        out string family,
        out string italicExpr,
        out string boldExpr)
    {
        text = "";
        color = "";
        family = "";
        italicExpr = "";
        boldExpr = "";
        if (!node.Bindings.TryGetValue("Style", out var binding))
            return false;
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("BoolToObjectConverter", StringComparison.OrdinalIgnoreCase) &&
            !raw.Contains("StyleSetter.", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!TryReferencedBindingKey(binding, out var key))
            return false;

        var setters = ReadStyleSetters(raw);
        var trueText = "";
        var falseText = "";
        var trueColor = "";
        var falseColor = "";
        var trueFamily = "";
        var falseFamily = "";
        var trueItalic = false;
        var falseItalic = false;
        var trueBold = false;
        var falseBold = false;
        var seenFalse = false;
        foreach (var (prop, val) in setters)
        {
            if (prop.Equals("Text", StringComparison.OrdinalIgnoreCase) && trueText.Length > 0)
                seenFalse = true;
            if (!seenFalse)
            {
                if (prop.Equals("Text", StringComparison.OrdinalIgnoreCase)) trueText = val;
                else if (prop.Equals("TextColor", StringComparison.OrdinalIgnoreCase)) trueColor = val;
                else if (prop.Equals("FontFamily", StringComparison.OrdinalIgnoreCase)) trueFamily = val;
                else if (prop.Equals("FontAttributes", StringComparison.OrdinalIgnoreCase))
                {
                    trueItalic = val.Contains("Italic", StringComparison.OrdinalIgnoreCase);
                    trueBold = val.Contains("Bold", StringComparison.OrdinalIgnoreCase);
                }
            }
            else
            {
                if (prop.Equals("Text", StringComparison.OrdinalIgnoreCase)) falseText = val;
                else if (prop.Equals("TextColor", StringComparison.OrdinalIgnoreCase)) falseColor = val;
                else if (prop.Equals("FontFamily", StringComparison.OrdinalIgnoreCase)) falseFamily = val;
                else if (prop.Equals("FontAttributes", StringComparison.OrdinalIgnoreCase))
                {
                    falseItalic = val.Contains("Italic", StringComparison.OrdinalIgnoreCase);
                    falseBold = val.Contains("Bold", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        if (trueText.Length == 0 && falseText.Length == 0)
            return false;
        text = $"(((model at: #{key}) == true) ifTrue: [ {MauiNaming.EscapeSmalltalkString(trueText)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(falseText)} ])";
        if (trueColor.Length > 0 || falseColor.Length > 0)
            color = $"(((model at: #{key}) == true) ifTrue: [ {ResolveBindingColor(trueColor, ctx)} ] ifFalse: [ {ResolveBindingColor(falseColor, ctx)} ])";
        if (trueFamily.Length == 0) trueFamily = falseFamily;
        if (falseFamily.Length == 0) falseFamily = trueFamily;
        if (trueFamily.Length > 0 && falseFamily.Length > 0 &&
            !trueFamily.Equals(falseFamily, StringComparison.OrdinalIgnoreCase))
        {
            family = $"(((model at: #{key}) == true) ifTrue: [ {MauiNaming.EscapeSmalltalkString(trueFamily)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(falseFamily)} ])";
        }
        else
            family = trueFamily;
        if (trueItalic != falseItalic)
            italicExpr = trueItalic
                ? $"((model at: #{key}) == true)"
                : $"((model at: #{key}) == false)";
        else if (trueItalic)
            italicExpr = "true";
        if (trueBold != falseBold)
            boldExpr = trueBold
                ? $"((model at: #{key}) == true)"
                : $"((model at: #{key}) == false)";
        else if (trueBold)
            boldExpr = "true";
        return true;
    }

    private static List<(string Prop, string Value)> ReadStyleSetters(string raw)
    {
        var setters = new List<(string Prop, string Value)>();
        var at = 0;
        while (true)
        {
            var start = raw.IndexOf("StyleSetter.", at, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
                break;
            var nameStart = start + "StyleSetter.".Length;
            var eq = raw.IndexOf('=', nameStart);
            if (eq < 0)
                break;
            var prop = raw[nameStart..eq].Trim();
            var i = eq + 1;
            while (i < raw.Length && char.IsWhiteSpace(raw[i]))
                i++;
            var valueStart = i;
            var depth = 0;
            for (; i < raw.Length; i++)
            {
                var c = raw[i];
                if (c == '{') depth++;
                else if (c == '}')
                {
                    if (depth == 0) break;
                    depth--;
                }
                else if (c == ',' && depth == 0)
                    break;
            }
            setters.Add((prop, raw[valueStart..i].Trim()));
            at = i;
        }
        return setters;
    }

    private static string ResolveBindingColor(string raw, PageEmitContext ctx)
    {
        raw = raw.Trim();
        if (raw.StartsWith("{AppThemeBinding", StringComparison.OrdinalIgnoreCase))
        {
            raw = ResolveNestedStaticResources(raw, ctx);
            return MauiNaming.EscapeSmalltalkString(raw);
        }
        if (ctx.StyleCatalog is not null && ctx.StyleCatalog.TryResolveResource(raw, out var resolved) &&
            !string.IsNullOrWhiteSpace(resolved))
            raw = resolved;
        if (raw.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase) &&
            ctx.StyleCatalog is not null &&
            ctx.StyleCatalog.TryResolveResource(raw, out resolved) &&
            !string.IsNullOrWhiteSpace(resolved))
            raw = resolved;
        if (!raw.StartsWith('#') && ctx.StyleCatalog is not null)
        {
            var key = raw.Trim('{', '}');
            if (ctx.StyleCatalog.TryResolveResource("{StaticResource " + raw + "}", out resolved) &&
                !string.IsNullOrWhiteSpace(resolved))
                raw = resolved;
        }
        return raw.StartsWith('\'') ? raw : MauiNaming.EscapeSmalltalkString(raw);
    }

    private static string ResolveNestedStaticResources(string raw, PageEmitContext ctx)
    {
        if (ctx.StyleCatalog is null || !raw.Contains("StaticResource", StringComparison.OrdinalIgnoreCase))
            return raw;
        return Regex.Replace(raw, @"\{StaticResource\s+(?<k>[A-Za-z_][A-Za-z0-9_]*)\}", m =>
        {
            if (ctx.StyleCatalog.TryResolveResource(m.Value, out var resolved) &&
                !string.IsNullOrWhiteSpace(resolved))
                return resolved;
            return m.Value;
        });
    }

    private static bool TryBindingFallback(MauiBinding binding, PageEmitContext ctx, string valueExpr, out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        string? fallback = null;
        if (TryMarkupValue(raw, "TargetNullValue", out var targetNull))
            fallback = ResolveFallbackLiteral(targetNull, ctx);
        else if (TryMarkupValue(raw, "FallbackValue", out var fallbackValue))
            fallback = ResolveFallbackLiteral(fallbackValue, ctx);
        if (string.IsNullOrWhiteSpace(fallback))
            return false;
        var key = MauiNaming.ToCamelCase(ResolveBindingModelName(binding, ctx));
        expr =
            $"((((model at: #{key}) == nil) or: [ (((model at: #{key}) asString) size) = 0 ]) ifTrue: [ {MauiNaming.EscapeSmalltalkString(fallback)} ] ifFalse: [ {valueExpr} ])";
        return true;
    }

    private static string ResolveFallbackLiteral(string raw, PageEmitContext ctx)
    {
        raw = raw.Trim().Trim('\'', '"');
        if (ctx.StyleCatalog is not null &&
            ctx.StyleCatalog.TryResolveResource(raw, out var resolved) &&
            !string.IsNullOrWhiteSpace(resolved))
            return resolved;
        if (raw.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase))
        {
            var key = raw.Replace("{StaticResource", "", StringComparison.OrdinalIgnoreCase).Trim().TrimEnd('}');
            if (ctx.StyleCatalog is not null &&
                ctx.StyleCatalog.TryResolveResource("{StaticResource " + key + "}", out resolved))
                return resolved;
        }
        return raw;
    }

    private static bool TryMarkupValue(string raw, string key, out string value)
    {
        value = "";
        var match = Regex.Match(raw, key + @"\s*=\s*(?<v>\{[^}]+\}|'[^']*'|""[^""]*""|[^,}]+)", RegexOptions.IgnoreCase);
        if (!match.Success)
            return false;
        value = match.Groups["v"].Value.Trim().Trim('\'', '"');
        return value.Length > 0;
    }

    private static bool TryEmitBoundOpacity(MauiXamlNode node, PageEmitContext ctx, out string expr)
    {
        expr = "";
        if (node.Bindings.TryGetValue("Opacity", out var bind) && bind.Path != ".")
        {
            expr = $"(model at: #{MauiNaming.ToCamelCase(ResolveBindingModelName(bind, ctx))})";
            return true;
        }
        if (ctx.HasReverseOpacityBinding &&
            node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase) &&
            TryControlName(node, out var name) &&
            name.Equals("label", StringComparison.OrdinalIgnoreCase))
        {
            expr = "(model at: #opacity)";
            return true;
        }
        return false;
    }

    private static void AppendBoundRotationAndScale(MauiXamlNode node, PageEmitContext ctx, List<string> cascades)
    {
        if (node.Bindings.TryGetValue("Rotation", out var rotation) && rotation.Path != ".")
        {
            var key = MauiNaming.ToCamelCase(ResolveRotationScaleKey(node, rotation, ctx));
            if (!cascades.Any(c => c.StartsWith("rotation:", StringComparison.Ordinal)))
                cascades.Add($"rotation: (model at: #{key})");
        }
        else
            AppendLiteralRotationAndScale(node, cascades, scaleOnly: false, rotationOnly: true);

        if (node.Bindings.TryGetValue("Scale", out var scale) && scale.Path != ".")
        {
            var key = MauiNaming.ToCamelCase(ResolveRotationScaleKey(node, scale, ctx));
            if (!cascades.Any(c => c.StartsWith("scale:", StringComparison.Ordinal)))
                cascades.Add($"scale: (model at: #{key})");
        }
        else
            AppendLiteralRotationAndScale(node, cascades, scaleOnly: true, rotationOnly: false);

        if (ctx.HasNamedSliderSource &&
            ctx.CodeBehindText.Contains("SetBinding", StringComparison.Ordinal))
        {
            var namedLabel = TryControlName(node, out var labelName) &&
                             labelName.Equals("label", StringComparison.OrdinalIgnoreCase);
            if (namedLabel &&
                ctx.CodeBehindText.Contains("Rotation", StringComparison.Ordinal) &&
                !cascades.Any(c => c.StartsWith("rotation:", StringComparison.Ordinal)))
                cascades.Add("rotation: (model at: #sliderValue)");
            if (namedLabel &&
                ctx.CodeBehindText.Contains("Scale", StringComparison.Ordinal) &&
                !cascades.Any(c => c.StartsWith("scale:", StringComparison.Ordinal)))
                cascades.Add("scale: (model at: #sliderValue)");
        }
    }

    private static string ResolveRotationScaleKey(MauiXamlNode node, MauiBinding binding, PageEmitContext ctx)
    {
        if (TryReferencedBindingKey(binding, out var key))
            return ctx.HasNamedSliderSource ? "SliderValue" : key;
        if (node.Attributes.TryGetValue("ssBindingSource", out var source) &&
            !string.IsNullOrWhiteSpace(source) &&
            ctx.HasNamedSliderSource)
            return "SliderValue";
        return ResolveBindingModelName(binding, ctx);
    }

    private static void AppendLiteralRotationAndScale(
        MauiXamlNode node,
        List<string> cascades,
        bool scaleOnly = false,
        bool rotationOnly = false)
    {
        if (!scaleOnly &&
            !node.ElementName.Equals("Image", StringComparison.OrdinalIgnoreCase) &&
            TryExtractFirstNumber(node, "Rotation", out var rotation) &&
            !cascades.Any(c => c.StartsWith("rotation:", StringComparison.Ordinal)))
            cascades.Add($"rotation: {rotation}");
        if (!rotationOnly &&
            TryExtractFirstNumber(node, "Scale", out var scale) &&
            !cascades.Any(c => c.StartsWith("scale:", StringComparison.Ordinal)))
            cascades.Add($"scale: {scale}");
    }

    private static bool TryEmitReferencedTextLengthEnabled(MauiBinding binding, out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!binding.Path.Contains("Length", StringComparison.OrdinalIgnoreCase) ||
            !TryReferencedBindingKey(binding, out var key))
            return false;
        expr = $"((((model at: #{key}) asString) size) asIntToBool)";
        return true;
    }

    private static string ResolveFormattedResources(string expr, PageEmitContext ctx)
    {
        if (ctx.StyleCatalog is null || !expr.Contains("StaticResource", StringComparison.OrdinalIgnoreCase))
            return expr;
        return Regex.Replace(expr, @"\{StaticResource\s+(?<k>[A-Za-z_][A-Za-z0-9_]*)\}", m =>
        {
            if (ctx.StyleCatalog.TryResolveResource(m.Value, out var resolved) &&
                !string.IsNullOrWhiteSpace(resolved))
                return resolved.Replace("'", "''", StringComparison.Ordinal);
            return m.Value;
        });
    }

    private static bool UsesNamedColorCatalogSeed(MauiXamlNode node)
        => node.Attributes.TryGetValue("ItemsSource", out var source) &&
           source.Contains("NamedColor.All", StringComparison.OrdinalIgnoreCase);

    private static string FormatNumberExpr(string argExpr, string selector)
    {
        if (argExpr.EndsWith(" asString", StringComparison.Ordinal))
            return argExpr[..^" asString".Length] + " " + selector;
        return "(" + argExpr + ") " + selector;
    }

    private static string WrapFormat(string format, int idx, int closeIdx, string formatted)
    {
        var prefix = UnescapeFormatLiteral(format[..idx]);
        var suffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
        if (prefix.Length == 0 && suffix.Length == 0)
            return formatted;
        var parts = new List<string>();
        if (prefix.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(prefix));
        parts.Add(formatted);
        if (suffix.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(suffix));
        return "(" + string.Join(", ", parts) + ")";
    }
}
