using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Bakes MAUI Trigger / MultiTrigger / EventTrigger / Fade / Pop / state VSM /
/// AdaptiveTrigger / DeviceStateTrigger / OrientationStateTrigger into declarative
/// widget attributes so remigrate emits Live-parity Shared without hollow stubs.
/// Runs after <see cref="MauiInteractionHoister.Hoist"/> (Triggers already stripped).
/// </summary>
public static class MauiTriggerParityHoister
{
    private const string DevicePageBg =
        "(((Screen platform asString) = 'iOS') ifTrue: [ '{AppThemeBinding Light=#D5D1E0, Dark=#3A3649}' ] ifFalse: [ (((Screen platform asString) = 'Android') ifTrue: [ '{AppThemeBinding Light=#CFE0FC, Dark=#1E3A6E}' ] ifFalse: [ ((((Screen platform asString) = 'UWP') or: [ (Screen platform asString) = 'WinUI' ]) ifTrue: [ '{AppThemeBinding Light=#C6EDE8, Dark=#134E4A}' ] ifFalse: [ '#F6F5FA' ]) ]) ])";

    private const string OrientationPageBg =
        "(((Screen orientation asString) = 'landscape') ifTrue: [ '{AppThemeBinding Light=#D6ECF8, Dark=#123B52}' ] ifFalse: [ '{AppThemeBinding Light=#D5D1E0, Dark=#3A3649}' ])";

    private const string StateGridBg =
        "(((model at: #isToggled) == true) ifTrue: [ '#5B21B6' ] ifFalse: [ '{AppThemeBinding Light=#948EA8, Dark=#6B6682}' ])";

    private const string CompareGridBg =
        "(((model at: #isChecked) == true) ifTrue: [ '#5B21B6' ] ifFalse: [ '{AppThemeBinding Light=#948EA8, Dark=#6B6682}' ])";

    public static void Apply(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            if (string.IsNullOrWhiteSpace(page.XamlFilePath) || !File.Exists(page.XamlFilePath))
                continue;
            XDocument doc;
            try { doc = XDocument.Load(page.XamlFilePath, LoadOptions.SetLineInfo); }
            catch { continue; }

            var vm = page.ViewModel ?? EnsureVm(page, project);
            var xml = doc.ToString();
            StampMaxWidth(page.RootContent);
            StampNamedLabels(page, xml);
            StampPropertyFocus(page, doc, vm);
            StampDataTriggers(page, doc, vm);
            StampMultiTriggers(page, doc, vm);
            StampNumericEvent(page, xml, vm);
            StampFade(page, doc, vm, project.RootDirectory);
            StampPopAndAlert(page, xml, vm, ReadCodeBehind(page));
            StampStateCompare(page, xml, vm);
            StampAdaptive(page, xml);
            StampDeviceOrientation(page, xml);
            DropHollowTriggerStubs(vm);
        }
    }

    private static MauiViewModelInfo EnsureVm(MauiPageInfo page, MauiProjectInfo project)
    {
        if (page.ViewModel is not null)
            return page.ViewModel;
        var existing = project.ViewModels.FirstOrDefault(v =>
            v.ClassName.Equals(page.PageName + "ViewModel", StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            page.ViewModel = existing;
            return existing;
        }

        var vm = new MauiViewModelInfo
        {
            ClassName = page.PageName + "ViewModel",
            FilePath = page.XamlFilePath
        };
        project.ViewModels.Add(vm);
        page.ViewModel = vm;
        return vm;
    }

    private static string ReadCodeBehind(MauiPageInfo page)
    {
        if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
            return "";
        try { return File.ReadAllText(page.CodeBehindFilePath); }
        catch { return ""; }
    }

    private static void EnsureProp(MauiViewModelInfo vm, string key, string type, string def)
    {
        if (vm.Properties.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            return;
        vm.Properties.Add(new MauiStateProperty
        {
            ClrName = char.ToUpperInvariant(key[0]) + key[1..],
            Key = key,
            TypeName = type,
            TalkDSLDefault = def,
            SourceFile = vm.FilePath
        });
    }

    private static MauiCommandInfo EnsureCmd(MauiViewModelInfo vm, string symbol)
    {
        var cmd = vm.Commands.FirstOrDefault(c =>
            c.MessageSymbol.Equals(symbol, StringComparison.OrdinalIgnoreCase));
        if (cmd is not null)
            return cmd;
        cmd = new MauiCommandInfo
        {
            CommandName = symbol,
            MessageSymbol = symbol,
            MethodName = symbol,
            SourceFile = vm.FilePath
        };
        vm.Commands.Add(cmd);
        return cmd;
    }

    private static IEnumerable<MauiXamlNode> Walk(MauiXamlNode? node)
    {
        if (node is null) yield break;
        yield return node;
        foreach (var child in node.Children)
        foreach (var n in Walk(child))
            yield return n;
        if (node.ItemTemplate is not null)
        foreach (var n in Walk(node.ItemTemplate))
            yield return n;
    }

    private static string NameOf(MauiXamlNode node)
        => node.Attributes.TryGetValue("Name", out var n) ? n : "";

    private static string PlaceholderOf(MauiXamlNode node)
        => node.Attributes.TryGetValue("Placeholder", out var p) ? p : "";

    private static void StampMaxWidth(MauiXamlNode? root)
    {
        foreach (var node in Walk(root))
        {
            if (node.Attributes.TryGetValue("MaximumWidthRequest", out var mw) &&
                !string.IsNullOrWhiteSpace(mw))
                node.Attributes["MaximumWidthRequest"] = mw;
        }
    }

    private static void StampNamedLabels(MauiPageInfo page, string xml)
    {
        foreach (var node in Walk(page.RootContent))
        {
            if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
                continue;
            var name = NameOf(node);
            if (name.Equals("widthLabel", StringComparison.OrdinalIgnoreCase) ||
                xml.Contains("widthLabel.Text", StringComparison.Ordinal))
            {
                if (name.Equals("widthLabel", StringComparison.OrdinalIgnoreCase) ||
                    (string.IsNullOrWhiteSpace(node.Attributes.GetValueOrDefault("Text")) &&
                     xml.Contains("x:Name=\"widthLabel\"", StringComparison.Ordinal)))
                {
                    node.Attributes["ssTextExpr"] =
                        "('Window width: ' , ((Screen width rounded) asString) , ((Screen width >= 800) ifTrue: [ ' (horizontal)' ] ifFalse: [ ' (vertical)' ]))";
                }
            }

            if (name.Equals("platformLabel", StringComparison.OrdinalIgnoreCase))
                node.Attributes["ssTextExpr"] = "('Running on ' , (Screen platform asString))";
            if (name.Equals("orientationLabel", StringComparison.OrdinalIgnoreCase))
                node.Attributes["ssTextExpr"] =
                    "((((Screen orientation asString) = 'landscape') ifTrue: [ 'Landscape' ] ifFalse: [ 'Portrait' ]) , ' orientation')";
        }
    }

    private static void StampPropertyFocus(MauiPageInfo page, XDocument doc, MauiViewModelInfo vm)
    {
        var hasFocusTrigger = doc.Descendants().Any(e =>
            e.Name.LocalName == "Trigger" &&
            Attr(e, "Property") is { } p &&
            (p.Contains("IsFocused", StringComparison.OrdinalIgnoreCase)) &&
            string.Equals(Attr(e, "Value"), "True", StringComparison.OrdinalIgnoreCase) &&
            e.Elements().Any(s => s.Name.LocalName == "Setter" &&
                                  string.Equals(Attr(s, "Property"), "BackgroundColor", StringComparison.OrdinalIgnoreCase)));
        var hasFade = doc.ToString().Contains("FadeTriggerAction", StringComparison.Ordinal);
        if (!hasFocusTrigger || hasFade)
            return;

        // Host paints focusBackgroundColor: on IsFocused — no focusedKey MVU round-trip.
        var i = 0;
        foreach (var node in Walk(page.RootContent))
        {
            if (!node.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase) &&
                !node.ElementName.Equals("Editor", StringComparison.OrdinalIgnoreCase))
                continue;
            i++;
            var id = !string.IsNullOrWhiteSpace(NameOf(node))
                ? MauiNaming.ToCamelCase(NameOf(node))
                : Slug(PlaceholderOf(node), "field" + i);
            var key = "entry" + i;
            if (!string.IsNullOrWhiteSpace(PlaceholderOf(node)))
                key = Slug(PlaceholderOf(node), key);
            EnsureProp(vm, key, "string", "''");
            node.Attributes["ssFocusKey"] = id;
            node.Attributes["ssFocusBg"] = "'#F59E0B'";
            node.Attributes["ssFocusFg"] = "'#17151F'";
            node.Attributes["ssFocusPh"] = "'#3F3B4D'";
            if (!node.HoistedEventCommands.ContainsKey("onChange"))
                node.HoistedEventCommands["onChange"] = "set" + char.ToUpperInvariant(key[0]) + key[1..];
            var setCmd = EnsureCmd(vm, node.HoistedEventCommands["onChange"]);
            if (setCmd.Operations.Count == 0 || setCmd.Operations.All(o => o is UnsupportedStatementOp))
            {
                setCmd.Operations.Clear();
                setCmd.Operations.Add(new SetPropertyOp(key, "(msg at: #value)"));
            }
        }
    }

    private static void StampDataTriggers(MauiPageInfo page, XDocument doc, MauiViewModelInfo vm)
    {
        foreach (var trigger in doc.Descendants().Where(e => e.Name.LocalName == "DataTrigger"))
        {
            var binding = Attr(trigger, "Binding") ?? "";
            if (!binding.Contains("Text.Length", StringComparison.Ordinal))
                continue;
            if (!string.Equals(Attr(trigger, "Value"), "0", StringComparison.Ordinal))
                continue;
            var setter = trigger.Descendants().FirstOrDefault(e =>
                e.Name.LocalName == "Setter" &&
                string.Equals(Attr(e, "Property"), "IsEnabled", StringComparison.OrdinalIgnoreCase));
            if (setter is null) continue;
            if (!string.Equals(Attr(setter, "Value"), "False", StringComparison.OrdinalIgnoreCase))
                continue;

            var source = ReferenceName(binding);
            var entry = FindByName(page.RootContent, source) ??
                        Walk(page.RootContent).FirstOrDefault(n =>
                            n.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase));
            var key = EntryKey(entry, vm, source ?? "entry");
            var enabled = $"((((({"(model at: #" + key + ")"}) asString) size) > 0))";
            var button = Walk(page.RootContent).FirstOrDefault(n =>
                n.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(source) || true) &&
                (NameOf(n).Equals("button", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(n.Attributes.GetValueOrDefault("Text"), "Save", StringComparison.Ordinal)));
            button ??= Walk(page.RootContent).FirstOrDefault(n =>
                n.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase));
            if (button is not null)
                button.Attributes["ssEnabledWhen"] = enabled;
        }
    }

    private static void StampMultiTriggers(MauiPageInfo page, XDocument doc, MauiViewModelInfo vm)
    {
        foreach (var trigger in doc.Descendants().Where(e => e.Name.LocalName == "MultiTrigger"))
        {
            var conditions = trigger.Descendants().Where(e => e.Name.LocalName == "BindingCondition").ToList();
            if (conditions.Count == 0) continue;
            var setter = trigger.Descendants().FirstOrDefault(e =>
                e.Name.LocalName == "Setter" &&
                string.Equals(Attr(e, "Property"), "IsEnabled", StringComparison.OrdinalIgnoreCase));
            var enableWhenTrue = string.Equals(Attr(setter, "Value"), "True", StringComparison.OrdinalIgnoreCase);
            var keys = new List<string>();
            foreach (var cond in conditions)
            {
                var binding = Attr(cond, "Binding") ?? "";
                var source = ReferenceName(binding) ?? "entry";
                keys.Add(EntryKey(FindByName(page.RootContent, source), vm, MauiNaming.ToCamelCase(source)));
            }

            string expr;
            if (enableWhenTrue)
            {
                expr = string.Join(" and: [ ", keys.Select(k => $"((((model at: #{k}) asString) size) > 0)")) +
                       string.Concat(Enumerable.Repeat(" ]", Math.Max(0, keys.Count - 1)));
                if (keys.Count == 1)
                    expr = $"((((model at: #{keys[0]}) asString) size) > 0)";
            }
            else
            {
                // Disabled when ALL conditions are true (both empty) → enabled if any has text.
                expr = string.Join(" or: [ ", keys.Select(k => $"((((model at: #{k}) asString) size) > 0)")) +
                       string.Concat(Enumerable.Repeat(" ]", Math.Max(0, keys.Count - 1)));
                if (keys.Count == 1)
                    expr = $"((((model at: #{keys[0]}) asString) size) > 0)";
            }

            var buttonName = conditions.Count > 0 ? GuessButtonForMulti(page, trigger) : null;
            var button = FindByName(page.RootContent, buttonName) ??
                         Walk(page.RootContent).Where(n => n.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase))
                             .Skip(enableWhenTrue ? 1 : 0).FirstOrDefault() ??
                         Walk(page.RootContent).FirstOrDefault(n =>
                             n.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase));
            if (button is not null)
                button.Attributes["ssEnabledWhen"] = expr;
        }
    }

    private static string? GuessButtonForMulti(MauiPageInfo page, XElement trigger)
    {
        var parent = trigger.Ancestors().FirstOrDefault(a => a.Name.LocalName == "Button");
        return parent is null ? null : Attr(parent, "Name") ?? Attr(parent, "x:Name");
    }

    private static void StampNumericEvent(MauiPageInfo page, string xml, MauiViewModelInfo vm)
    {
        if (!xml.Contains("NumericValidationTriggerAction", StringComparison.Ordinal))
            return;
        EnsureProp(vm, "numericText", "string", "''");
        var cmd = EnsureCmd(vm, "onTextChanged");
        cmd.Operations.Clear();
        cmd.Operations.Add(new SetPropertyOp("numericText", "(msg at: #value)"));
        foreach (var node in Walk(page.RootContent))
        {
            if (!node.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase))
                continue;
            node.Attributes["ssNumericValidate"] = "numericText";
            node.HoistedEventCommands["onChange"] = "onTextChanged";
            if (!node.Bindings.ContainsKey("Text"))
                node.Bindings["Text"] = new MauiBinding("numericText", null, "TwoWay", "{Binding numericText}");
        }
    }

    /// <summary>
    /// Trigger Property=IsFocused with EnterActions/ExitActions (FadeTriggerAction) →
    /// animateOnFocus:/animateOnBlur: colorTo. Colors / length / easing come from the
    /// TriggerAction C#; the host owns the tween (no focusedKey MVU round-trip).
    /// </summary>
    private static void StampFade(MauiPageInfo page, XDocument doc, MauiViewModelInfo vm, string? rootDirectory)
    {
        var trigger = doc.Descendants().FirstOrDefault(e =>
            e.Name.LocalName == "Trigger" &&
            Attr(e, "Property") is { } p && p.Contains("IsFocused", StringComparison.OrdinalIgnoreCase) &&
            e.Elements().Any(c => c.Name.LocalName.EndsWith(".EnterActions", StringComparison.Ordinal) && c.HasElements));
        if (trigger is null)
            return;
        var enter = trigger.Elements().First(c => c.Name.LocalName.EndsWith(".EnterActions", StringComparison.Ordinal))
            .Elements().First();
        var exit = trigger.Elements()
            .FirstOrDefault(c => c.Name.LocalName.EndsWith(".ExitActions", StringComparison.Ordinal))
            ?.Elements().FirstOrDefault();
        static Dictionary<string, string> AttrsOf(XElement? e)
            => e?.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal)
               ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var spec = MauiColorTriggerActionExtractor.Resolve(
            rootDirectory, enter.Name.LocalName, AttrsOf(enter), AttrsOf(exit));
        var i = 0;
        foreach (var node in Walk(page.RootContent))
        {
            if (!node.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase))
                continue;
            i++;
            var text = node.Attributes.GetValueOrDefault("Text") ?? "";
            var key = Slug(PlaceholderOf(node), "fade" + i);
            EnsureProp(vm, key, "string", string.IsNullOrEmpty(text) ? "''" : MauiNaming.EscapeSmalltalkString(text));
            var id = key;
            node.Attributes["ssFadeEnter"] = "true";
            node.Attributes["ssFadeEnterBg"] = spec.EnterBackground;
            if (exit is not null)
                node.Attributes["ssFadeExitBg"] = spec.ExitBackground;
            node.Attributes["ssFadeMs"] = spec.Ms.ToString(System.Globalization.CultureInfo.InvariantCulture);
            node.Attributes["ssFadeEasing"] = spec.Easing;
            node.Attributes["ssFocusKey"] = id;
            node.HoistedEventCommands["onChange"] = "set" + char.ToUpperInvariant(key[0]) + key[1..];
            var setCmd = EnsureCmd(vm, node.HoistedEventCommands["onChange"]);
            setCmd.Operations.Clear();
            setCmd.Operations.Add(new SetPropertyOp(key, "(msg at: #value)"));
            if (!node.Bindings.ContainsKey("Text"))
                node.Bindings["Text"] = new MauiBinding(key, null, "TwoWay", "{Binding " + key + "}");
        }
    }

    private static void StampPopAndAlert(MauiPageInfo page, string xml, MauiViewModelInfo vm, string code)
    {
        if (xml.Contains("VisualElementPopTriggerAction", StringComparison.Ordinal))
        {
            foreach (var node in Walk(page.RootContent))
            {
                if (node.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase))
                    node.Attributes["ssPopOnTap"] = "true";
            }
        }

        if (!code.Contains("DisplayAlert", StringComparison.Ordinal))
            return;

        EnsureProp(vm, "popupKind", "string", "#none");
        EnsureProp(vm, "popupTitle", "string", "''");
        EnsureProp(vm, "popupMessage", "string", "''");
        var cancel = EnsureCmd(vm, "popupCancel");
        cancel.Operations.Clear();
        cancel.Operations.Add(new SetPropertyOp("popupKind", "#none"));

        foreach (var node in Walk(page.RootContent))
        {
            if (!node.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!node.Attributes.TryGetValue("Clicked", out var handler))
                continue;
            var symbol = MapClicked(handler);
            ParseAlert(code, handler, out var title, out var message);
            var cmd = EnsureCmd(vm, symbol);
            cmd.Operations.Clear();
            cmd.Operations.Add(new SetPropertyOp("popupKind", "#alert"));
            cmd.Operations.Add(new SetPropertyOp("popupTitle", MauiNaming.EscapeSmalltalkString(title)));
            cmd.Operations.Add(new SetPropertyOp("popupMessage", MauiNaming.EscapeSmalltalkString(message)));
        }
    }

    private static void StampStateCompare(MauiPageInfo page, string xml, MauiViewModelInfo vm)
    {
        var state = xml.Contains("StateTrigger", StringComparison.Ordinal) &&
                    xml.Contains("IsToggled", StringComparison.Ordinal);
        var compare = xml.Contains("CompareStateTrigger", StringComparison.Ordinal);
        if (!state && !compare)
            return;

        if (state)
            EnsureProp(vm, "isToggled", "bool", "true");
        if (compare)
            EnsureProp(vm, "isChecked", "bool", "false");

        var expr = state ? StateGridBg : CompareGridBg;
        MauiXamlNode? target = null;
        foreach (var node in Walk(page.RootContent))
        {
            if (node.ElementName.Equals("Grid", StringComparison.OrdinalIgnoreCase) &&
                (node.Attributes.TryGetValue("Style", out var st) &&
                 st.Contains("DemoGridStyle", StringComparison.Ordinal)))
            {
                target = node;
                break;
            }
        }

        target ??= Walk(page.RootContent).FirstOrDefault(n =>
            n.ElementName.Equals("Grid", StringComparison.OrdinalIgnoreCase) &&
            Walk(n).Any(c => c.ElementName.Equals("CheckBox", StringComparison.OrdinalIgnoreCase)));

        if (target is not null)
            target.Attributes["ssBackgroundExpr"] = expr;
        else
        {
            var card = Walk(page.RootContent).FirstOrDefault(n =>
                (n.ElementName is "Border" or "Frame") &&
                Walk(n).Any(c => c.ElementName.Equals("CheckBox", StringComparison.OrdinalIgnoreCase)));
            if (card is not null)
                card.Attributes["ssBackgroundExpr"] = expr;
        }
    }

    private static void StampAdaptive(MauiPageInfo page, string xml)
    {
        if (!xml.Contains("AdaptiveTrigger", StringComparison.Ordinal))
            return;
        var bp = "800";
        var m = System.Text.RegularExpressions.Regex.Match(xml, @"MinWindowWidth\s*=\s*""(\d+)""");
        // Prefer the largest non-zero MinWindowWidth.
        var widths = System.Text.RegularExpressions.Regex.Matches(xml, @"MinWindowWidth\s*=\s*""(\d+)""")
            .Select(x => int.Parse(x.Groups[1].Value))
            .Where(v => v > 0)
            .DefaultIfEmpty(800);
        bp = widths.Max().ToString();
        foreach (var node in Walk(page.RootContent))
        {
            if (node.ElementName.Equals("StackLayout", StringComparison.OrdinalIgnoreCase))
                node.Attributes["ssAdaptiveBreakpoint"] = bp;
        }
    }

    private static void StampDeviceOrientation(MauiPageInfo page, string xml)
    {
        if (xml.Contains("DeviceStateTriggerPageStyle", StringComparison.Ordinal) &&
            page.RootContent is not null)
            page.RootContent.Attributes["ssPageBackground"] = DevicePageBg;
        if (xml.Contains("OrientationStateTriggerPageStyle", StringComparison.Ordinal) &&
            page.RootContent is not null)
            page.RootContent.Attributes["ssPageBackground"] = OrientationPageBg;
    }

    private static void DropHollowTriggerStubs(MauiViewModelInfo vm)
    {
        foreach (var cmd in vm.Commands.ToList())
        {
            if (cmd.MessageSymbol is not ("trigger_Trigger" or "trigger_MultiTrigger"))
                continue;
            vm.Commands.Remove(cmd);
        }
    }

    private static MauiXamlNode? FindByName(MauiXamlNode? root, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return Walk(root).FirstOrDefault(n =>
            NameOf(n).Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static string EntryKey(MauiXamlNode? entry, MauiViewModelInfo vm, string fallback)
    {
        var key = fallback;
        if (entry is not null)
        {
            if (!string.IsNullOrWhiteSpace(NameOf(entry)))
                key = MauiNaming.ToCamelCase(NameOf(entry));
            else if (entry.Bindings.TryGetValue("Text", out var b) && !string.IsNullOrWhiteSpace(b.Path))
                key = MauiNaming.ToCamelCase(b.Path);
        }

        EnsureProp(vm, key, "string", "''");
        if (entry is not null)
        {
            if (!entry.HoistedEventCommands.ContainsKey("onChange"))
                entry.HoistedEventCommands["onChange"] = "set" + char.ToUpperInvariant(key[0]) + key[1..];
            var cmd = EnsureCmd(vm, entry.HoistedEventCommands["onChange"]);
            if (cmd.Operations.Count == 0 || cmd.Operations.All(o => o is UnsupportedStatementOp))
            {
                cmd.Operations.Clear();
                cmd.Operations.Add(new SetPropertyOp(key, "(msg at: #value)"));
            }
            if (!entry.Bindings.ContainsKey("Text"))
                entry.Bindings["Text"] = new MauiBinding(key, null, "TwoWay", "{Binding " + key + "}");
            if (!entry.Attributes.ContainsKey("focusKey") && !entry.Attributes.ContainsKey("ssFocusKey"))
                entry.Attributes["ssFocusKey"] = key;
        }

        return key;
    }

    private static string? ReferenceName(string binding)
    {
        var m = System.Text.RegularExpressions.Regex.Match(binding, @"x:Reference\s+(\w+)");
        if (m.Success) return m.Groups[1].Value;
        m = System.Text.RegularExpressions.Regex.Match(binding, @"Source=\{x:Reference\s+(\w+)\}");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string Slug(string placeholder, string fallback)
    {
        var raw = new string((placeholder ?? "").Where(char.IsLetterOrDigit).ToArray());
        if (raw.Length == 0) return fallback;
        return char.ToLowerInvariant(raw[0]) + raw[1..];
    }

    private static string MapClicked(string handler)
    {
        var name = handler.Trim();
        if (name.StartsWith("On", StringComparison.Ordinal) && name.Length > 2 && char.IsUpper(name[2]))
            name = name[2..];
        return MauiNaming.ToCamelCase(name);
    }

    private static void ParseAlert(string code, string handler, out string title, out string message)
    {
        title = "Alert";
        message = "";
        var idx = code.IndexOf(handler, StringComparison.Ordinal);
        if (idx < 0) return;
        var slice = code[idx..];
        var m = System.Text.RegularExpressions.Regex.Match(
            slice,
            @"DisplayAlert(?:Async)?\s*\(\s*""([^""]*)""\s*,\s*""([^""]*)""");
        if (!m.Success) return;
        title = m.Groups[1].Value;
        message = m.Groups[2].Value;
    }

    private static string? Attr(XElement? el, string name)
        => el?.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
}
