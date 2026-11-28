using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Lowers MAUI Behaviors, Effects, VisualStateManager, Triggers, and gestures into
/// ViewModel state/commands so they migrate through the MVU pipeline instead of
/// remaining as XAML widget attachments.
/// </summary>
public static class MauiInteractionHoister
{
    private static readonly HashSet<string> VisualProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "BackgroundColor", "Background", "TextColor", "Color", "FontSize", "FontAttributes",
        "Opacity", "Padding", "Margin", "CornerRadius", "WidthRequest", "HeightRequest",
        "IsVisible", "IsEnabled", "Shadow", "Stroke", "StrokeThickness", "BorderColor"
    };

    public static void Hoist(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            var vm = page.ViewModel ?? EnsureSyntheticVm(page, project);
            HoistTree(page.RootContent, page, vm, project);
            HoistTree(page.FlyoutContent, page, vm, project);
            HoistTree(page.DetailContent, page, vm, project);

            // Second pass: strip attachment subtrees after they were consumed.
            StripAttachmentSubtrees(page.RootContent);
            StripAttachmentSubtrees(page.FlyoutContent);
            StripAttachmentSubtrees(page.DetailContent);
        }

        if (project.HoistedInteractions.Count > 0)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                project.RootDirectory,
                null,
                "MauiInteractionHoister",
                $"Hoisted {project.HoistedInteractions.Count} Behavior/Effect/VSM/Trigger/gesture attachment(s) into ViewModel state/commands."));
        }
    }

    private static MauiViewModelInfo EnsureSyntheticVm(MauiPageInfo page, MauiProjectInfo project)
    {
        var vm = new MauiViewModelInfo
        {
            ClassName = page.PageName + "ViewModel",
            FilePath = page.XamlFilePath
        };
        page.ViewModel = vm;
        project.ViewModels.Add(vm);
        return vm;
    }

    private static void HoistTree(
        MauiXamlNode? node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        if (node is null) return;

        // Children first so nested attachments are processed.
        foreach (var child in node.Children.ToList())
            HoistTree(child, page, vm, project);

        HoistBehaviorsAndEffects(node, page, vm, project);
        HoistVisualStateManager(node, page, vm, project);
        HoistTriggers(node, page, vm, project);
        HoistGestures(node, page, vm, project);
        HoistRefreshAndMisc(node, page, vm, project);
    }

    private static void HoistBehaviorsAndEffects(
        MauiXamlNode node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        var attachmentParents = node.Children
            .Where(c =>
                c.ElementName.EndsWith(".Behaviors", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.Equals("Behaviors", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.EndsWith(".Effects", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.Equals("Effects", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var parent in attachmentParents)
        {
            var isEffect = parent.ElementName.Contains("Effect", StringComparison.OrdinalIgnoreCase);
            foreach (var attachment in parent.Children.ToList())
            {
                var typeName = attachment.ElementName;
                if (TryHoistEventToCommand(node, attachment, vm, project, page))
                    continue;

                if (TryHoistSelectAllOnFocus(node, attachment, vm, project, page))
                    continue;

                // Pull attached Effect.* visual props from the host (e.g. FocusBorderEffect.BorderColor).
                BakeAttachedVisualPropsFromHost(node, project.StyleCatalog);

                if (isEffect && TryBakeFocusBorderEffect(node, attachment, project.StyleCatalog))
                {
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Effect",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"{typeName} → TextField focusBorderColor: (idle borderColor: stays separate)."
                    });
                    continue;
                }

                if (TryBakeStaticVisualSetters(node, attachment, project.StyleCatalog))
                {
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = isEffect ? "Effect" : "Behavior",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"Baked visual setters from {typeName} onto {node.ElementName}."
                    });
                    continue;
                }

                if (isEffect && TryBakeEffectChrome(node, attachment, project.StyleCatalog))
                {
                    // Visual chrome migrated; remaining focus drawing is optional platform work.
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Effect",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"{typeName} chrome baked (BorderColor); remaining platform focus drawing is optional via Platforms/*.st."
                    });
                    continue;
                }

                // Unanalyzable custom behavior/effect → stub command + gap.
                var stubMsg = MauiNaming.ToCamelCase(
                    (isEffect ? "effect_" : "behavior_") + SanitizeTypeName(typeName));
                EnsureStubCommand(vm, stubMsg, typeName, page.XamlFilePath, attachment.Line);
                var gap = new MauiHoistedInteraction
                {
                    Kind = isEffect ? "Effect" : "Behavior",
                    SourceType = typeName,
                    SourceFile = page.XamlFilePath,
                    Line = attachment.Line,
                    ControlElement = node.ElementName,
                    MessageSymbol = stubMsg,
                    Summary = $"Custom {typeName} lowered to stub message #{stubMsg}; native platform code needs .ios.st/.android.st or interop.",
                    IsStubGap = true
                };
                gap.GapSuggestion = MauiGapSuggestionBuilder.FromStubInteraction(gap);
                Record(project, vm, gap);
                project.Diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Gap,
                    Path.GetRelativePath(project.RootDirectory, page.XamlFilePath),
                    attachment.Line,
                    typeName,
                    $"Custom {(isEffect ? "Effect" : "Behavior")} '{typeName}' on <{node.ElementName}> was hoisted to ViewModel stub #{stubMsg}.",
                    "Port platform drawing/handlers into Platforms/*.st or smallsharp.interop.json.",
                    gap.GapSuggestion));
            }
        }
    }

    private static bool TryHoistSelectAllOnFocus(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiViewModelInfo vm,
        MauiProjectInfo project,
        MauiPageInfo page)
    {
        var type = attachment.ElementName;
        if (!type.Contains("SelectAllOnFocus", StringComparison.OrdinalIgnoreCase)
            && !type.Contains("SelectAll", StringComparison.OrdinalIgnoreCase))
            return false;

        host.Attributes["selectAllOnFocus"] = "true";
        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "Behavior",
            SourceType = type,
            SourceFile = page.XamlFilePath,
            Line = attachment.Line,
            ControlElement = host.ElementName,
            Summary = $"{type} → TextField selectAllOnFocus: true (platform selection APIs optional)."
        });
        return true;
    }

    private static void BakeAttachedVisualPropsFromHost(MauiXamlNode host, MauiStyleCatalog? catalog)
    {
        foreach (var key in host.Attributes.Keys.ToList())
        {
            var leaf = key;
            var dot = key.LastIndexOf('.');
            if (dot >= 0)
                leaf = key[(dot + 1)..];
            if (!VisualProps.Contains(leaf) && !leaf.Equals("BorderColor", StringComparison.OrdinalIgnoreCase))
                continue;
            if (host.Attributes.ContainsKey(leaf) && !key.Equals(leaf, StringComparison.Ordinal))
                continue;
            var value = host.Attributes[key];
            if (catalog is not null && catalog.TryResolveResource(value, out var resolved))
                value = resolved;
            host.Attributes[leaf] = value;
        }
    }

    /// <summary>
    /// FocusBorderEffect.BorderColor → FocusBorderColor (focused stroke).
    /// Idle <c>borderColor:</c> is a separate TextField prop and is not overwritten.
    /// </summary>
    private static bool TryBakeFocusBorderEffect(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiStyleCatalog? catalog)
    {
        var type = attachment.ElementName;
        if (!type.Contains("FocusBorder", StringComparison.OrdinalIgnoreCase))
            return false;

        BakeAttachedVisualPropsFromHost(host, catalog);

        string? color = null;
        if (host.Attributes.TryGetValue("BorderColor", out var bc))
            color = bc;
        else
        {
            foreach (var kv in host.Attributes)
            {
                if (kv.Key.EndsWith(".BorderColor", StringComparison.OrdinalIgnoreCase) ||
                    kv.Key.Equals("FocusBorderColor", StringComparison.OrdinalIgnoreCase))
                {
                    color = kv.Value;
                    break;
                }
            }
        }

        if (color is null && attachment.Attributes.TryGetValue("BorderColor", out var attBc))
            color = attBc;

        if (color is null)
            return false;

        if (catalog is not null && catalog.TryResolveResource(color, out var resolved))
            color = resolved;

        host.Attributes["FocusBorderColor"] = color;
        // Do not leave BorderColor as the idle stroke — that belongs to borderColor: only.
        host.Attributes.Remove("BorderColor");
        foreach (var key in host.Attributes.Keys.ToList())
        {
            if (key.EndsWith(".BorderColor", StringComparison.OrdinalIgnoreCase) &&
                key.Contains("FocusBorder", StringComparison.OrdinalIgnoreCase))
                host.Attributes.Remove(key);
        }

        return true;
    }

    private static bool TryBakeEffectChrome(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiStyleCatalog? catalog)
    {
        var baked = TryBakeStaticVisualSetters(host, attachment, catalog);
        BakeAttachedVisualPropsFromHost(host, catalog);
        return baked || HasBakedBorderChrome(host);
    }

    private static bool HasBakedBorderChrome(MauiXamlNode host)
        => host.Attributes.ContainsKey("BorderColor")
           || host.Attributes.ContainsKey("FocusBorderColor")
           || host.Attributes.ContainsKey("Stroke")
           || host.Attributes.ContainsKey("StrokeThickness");

    private static bool TryHoistEventToCommand(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiViewModelInfo vm,
        MauiProjectInfo project,
        MauiPageInfo page)
    {
        // CommunityToolkit EventToCommandBehavior and similar.
        string? eventName = null;
        string? commandPath = null;

        if (attachment.Attributes.TryGetValue("EventName", out var ev))
            eventName = ev;
        if (attachment.Bindings.TryGetValue("Command", out var cmdBind))
            commandPath = cmdBind.Path;
        else if (attachment.Attributes.TryGetValue("Command", out var cmdAttr))
            commandPath = cmdAttr;

        // Some behaviors use ClickedCommand / TappedCommand property names.
        foreach (var kv in attachment.Bindings)
        {
            if (kv.Key.EndsWith("Command", StringComparison.OrdinalIgnoreCase) && commandPath is null)
                commandPath = kv.Value.Path;
        }

        var type = attachment.ElementName;
        if (type.Contains("EventToCommand", StringComparison.OrdinalIgnoreCase) ||
            type.Contains("EventToCommandBehavior", StringComparison.OrdinalIgnoreCase) ||
            (eventName is not null && commandPath is not null))
        {
            eventName ??= InferDefaultEvent(host.ElementName);
            commandPath ??= "HoistedCommand";
            var msg = ResolveOrCreateCommand(vm, commandPath, page.XamlFilePath, attachment.Line);
            var ssEvent = MapMauiEventToSmallSharp(eventName, host.ElementName);
            host.HoistedEventCommands[ssEvent] = msg;

            // Prefer the resolved leaf command name so emitters don't invent #bindingContextFoo.
            var leafPath = MauiNaming.NormalizeCommandPath(commandPath);
            if (ssEvent == "onTap")
                host.Bindings["Command"] = new MauiBinding(leafPath, null, null, $"{{Binding {leafPath}}}");

            Record(project, vm, new MauiHoistedInteraction
            {
                Kind = "Behavior",
                SourceType = type,
                SourceFile = page.XamlFilePath,
                Line = attachment.Line,
                ControlElement = host.ElementName,
                MessageSymbol = msg,
                Summary = $"EventToCommand ({eventName}) → #{msg} via {ssEvent}."
            });
            return true;
        }

        return false;
    }

    private static bool TryBakeStaticVisualSetters(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiStyleCatalog? catalog)
    {
        var baked = false;
        foreach (var attr in attachment.Attributes)
        {
            if (!VisualProps.Contains(attr.Key)) continue;
            if (host.Attributes.ContainsKey(attr.Key) || host.Bindings.ContainsKey(attr.Key))
                continue;
            var value = attr.Value;
            if (catalog is not null && catalog.TryResolveResource(value, out var resolved))
                value = resolved;
            host.Attributes[attr.Key] = value;
            baked = true;
        }

        // Nested Setter elements inside the behavior/effect.
        foreach (var setter in attachment.Children.Where(c => c.ElementName.Equals("Setter", StringComparison.OrdinalIgnoreCase)))
        {
            if (!setter.Attributes.TryGetValue("Property", out var prop)) continue;
            if (!VisualProps.Contains(prop)) continue;
            if (host.Attributes.ContainsKey(prop) || host.Bindings.ContainsKey(prop)) continue;
            if (!setter.Attributes.TryGetValue("Value", out var val)) continue;
            if (catalog is not null && catalog.TryResolveResource(val, out var resolved))
                val = resolved;
            host.Attributes[prop] = val;
            baked = true;
        }

        return baked;
    }

    private static void HoistVisualStateManager(
        MauiXamlNode node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        var vsmParents = node.Children
            .Where(c =>
                c.ElementName.Contains("VisualStateManager", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.Equals("VisualStateGroups", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.EndsWith(".VisualStateGroups", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (vsmParents.Count == 0) return;

        var stateKey = "visualState";
        var controlName = node.Attributes.GetValueOrDefault("x:Name")
                          ?? node.Attributes.GetValueOrDefault("Name")
                          ?? node.Attributes.GetValueOrDefault("xName");
        if (!string.IsNullOrWhiteSpace(controlName))
        {
            stateKey = MauiNaming.ToCamelCase(controlName!) + "State";
        }
        else if (!string.Equals(node.ElementName, "ContentPage", StringComparison.OrdinalIgnoreCase))
        {
            stateKey = MauiNaming.ToCamelCase(node.ElementName) + "State";
        }

        EnsureStateProperty(vm, stateKey, "'Normal'", page.XamlFilePath, node.Line);
        node.VisualStateModelKey = stateKey;

        foreach (var parent in vsmParents)
        {
            foreach (var group in FlattenVisualStateGroups(parent))
            {
                foreach (var state in group.Children.Where(c => c.ElementName.Equals("VisualState", StringComparison.OrdinalIgnoreCase)))
                {
                    var stateName = state.Attributes.GetValueOrDefault("Name")
                                    ?? state.Attributes.GetValueOrDefault("x:Name")
                                    ?? "Normal";
                    var setters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var setter in EnumerateSetters(state))
                    {
                        if (!setter.Attributes.TryGetValue("Property", out var prop)) continue;
                        if (!setter.Attributes.TryGetValue("Value", out var val)) continue;
                        if (project.StyleCatalog is not null &&
                            project.StyleCatalog.TryResolveResource(val, out var resolved))
                            val = resolved;
                        setters[prop] = val;
                        // Apply Normal setters onto the node as defaults when not already set.
                        if (stateName.Equals("Normal", StringComparison.OrdinalIgnoreCase) &&
                            VisualProps.Contains(prop) &&
                            !node.Attributes.ContainsKey(prop) &&
                            !node.Bindings.ContainsKey(prop))
                        {
                            node.Attributes[prop] = val;
                        }
                    }

                    node.VisualStateSetters[stateName] = setters;
                }
            }
        }

        // Message to set visual state explicitly (used by triggers / future callers).
        var setMsg = "set" + char.ToUpperInvariant(stateKey[0]) + stateKey[1..];
        if (!vm.Commands.Any(c => c.MessageSymbol.Equals(setMsg, StringComparison.OrdinalIgnoreCase)))
        {
            var cmd = new MauiCommandInfo
            {
                CommandName = setMsg + "Command",
                MessageSymbol = setMsg,
                MethodName = setMsg,
                ParameterName = "value",
                SourceFile = page.XamlFilePath,
                Line = node.Line
            };
            cmd.Operations.Add(new SetPropertyOp(stateKey, "(msg at: #value)"));
            vm.Commands.Add(cmd);
        }

        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "VisualState",
            SourceType = "VisualStateManager",
            SourceFile = page.XamlFilePath,
            Line = node.Line,
            ControlElement = node.ElementName,
            ModelKey = stateKey,
            MessageSymbol = setMsg,
            Summary = $"VisualStateManager → model #{stateKey} with {node.VisualStateSetters.Count} state(s)."
        });
    }

    private static IEnumerable<MauiXamlNode> FlattenVisualStateGroups(MauiXamlNode parent)
    {
        if (parent.ElementName.Equals("VisualStateGroup", StringComparison.OrdinalIgnoreCase))
        {
            yield return parent;
            yield break;
        }

        foreach (var child in parent.Children)
        {
            if (child.ElementName.Equals("VisualStateGroupList", StringComparison.OrdinalIgnoreCase) ||
                child.ElementName.Equals("VisualStateGroup", StringComparison.OrdinalIgnoreCase) ||
                child.ElementName.Contains("VisualStateGroup", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var nested in FlattenVisualStateGroups(child))
                    yield return nested;
            }
            else if (child.ElementName.Equals("VisualState", StringComparison.OrdinalIgnoreCase))
            {
                // Group omitted — wrap as synthetic.
                yield return parent;
                yield break;
            }
        }
    }

    private static void HoistTriggers(
        MauiXamlNode node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        var triggerParents = node.Children
            .Where(c =>
                c.ElementName.EndsWith(".Triggers", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.Equals("Triggers", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var parent in triggerParents)
        {
            foreach (var trigger in parent.Children.ToList())
            {
                var kind = trigger.ElementName;
                if (kind.Equals("DataTrigger", StringComparison.OrdinalIgnoreCase))
                {
                    // Binding + Value → derived bool key; setters applied when true via view match.
                    string? bindingPath = null;
                    if (trigger.Bindings.TryGetValue("Binding", out var b))
                        bindingPath = b.Path;
                    else if (trigger.Attributes.TryGetValue("Binding", out var rawBind) &&
                             MauiXamlParser.TryParseBinding(rawBind, out var parsed))
                        bindingPath = parsed.Path;

                    trigger.Attributes.TryGetValue("Value", out var expected);
                    expected ??= "True";

                    if (!string.IsNullOrWhiteSpace(bindingPath))
                    {
                        var srcKey = MauiNaming.ToCamelCase(bindingPath!);
                        EnsureStateProperty(vm, srcKey, "false", page.XamlFilePath, trigger.Line);
                        var flagKey = srcKey + "Trigger";
                        EnsureStateProperty(vm, flagKey, "false", page.XamlFilePath, trigger.Line);

                        // Store triggered setters under a synthetic visual state name.
                        var setters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var setter in EnumerateSetters(trigger))
                        {
                            if (!setter.Attributes.TryGetValue("Property", out var prop)) continue;
                            if (!setter.Attributes.TryGetValue("Value", out var val)) continue;
                            if (project.StyleCatalog?.TryResolveResource(val, out var resolved) == true)
                                val = resolved;
                            setters[prop] = val;
                        }

                        node.VisualStateModelKey ??= flagKey;
                        node.VisualStateSetters["Triggered"] = setters;
                        // Also keep Normal empty so view can branch.
                        node.VisualStateSetters.TryAdd("Normal", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

                        Record(project, vm, new MauiHoistedInteraction
                        {
                            Kind = "Trigger",
                            SourceType = kind,
                            SourceFile = page.XamlFilePath,
                            Line = trigger.Line,
                            ControlElement = node.ElementName,
                            ModelKey = flagKey,
                            Summary = $"DataTrigger on {bindingPath}=={expected} → #{flagKey} / view match."
                        });
                    }
                    else
                    {
                        StubUnknownTrigger(trigger, kind, node, page, vm, project);
                    }
                }
                else if (kind.Equals("EventTrigger", StringComparison.OrdinalIgnoreCase))
                {
                    var eventName = trigger.Attributes.GetValueOrDefault("Event") ?? "Clicked";
                    var msg = MauiNaming.ToCamelCase("on" + eventName);
                    EnsureStubCommand(vm, msg, kind, page.XamlFilePath, trigger.Line);
                    var ssEvent = MapMauiEventToSmallSharp(eventName, node.ElementName);
                    node.HoistedEventCommands[ssEvent] = msg;
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Trigger",
                        SourceType = kind,
                        SourceFile = page.XamlFilePath,
                        Line = trigger.Line,
                        ControlElement = node.ElementName,
                        MessageSymbol = msg,
                        Summary = $"EventTrigger {eventName} → #{msg}."
                    });
                }
                else
                {
                    StubUnknownTrigger(trigger, kind, node, page, vm, project);
                }
            }
        }
    }

    private static void StubUnknownTrigger(
        MauiXamlNode trigger,
        string kind,
        MauiXamlNode host,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        var msg = MauiNaming.ToCamelCase("trigger_" + SanitizeTypeName(kind));
        EnsureStubCommand(vm, msg, kind, page.XamlFilePath, trigger.Line);
        var gap = new MauiHoistedInteraction
        {
            Kind = "Trigger",
            SourceType = kind,
            SourceFile = page.XamlFilePath,
            Line = trigger.Line,
            ControlElement = host.ElementName,
            MessageSymbol = msg,
            Summary = $"{kind} stubbed as #{msg}.",
            IsStubGap = true
        };
        gap.GapSuggestion = MauiGapSuggestionBuilder.FromStubInteraction(gap);
        Record(project, vm, gap);
        project.Diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Gap,
            Path.GetRelativePath(project.RootDirectory, page.XamlFilePath),
            trigger.Line,
            kind,
            $"{kind} on <{host.ElementName}> was hoisted to stub #{msg}.",
            "Express the trigger condition as model state and style branches in view:dispatch:.",
            gap.GapSuggestion));
    }

    private static void HoistGestures(
        MauiXamlNode node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        var gestureParents = node.Children
            .Where(c =>
                c.ElementName.EndsWith(".GestureRecognizers", StringComparison.OrdinalIgnoreCase) ||
                c.ElementName.Equals("GestureRecognizers", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var parent in gestureParents)
        {
            foreach (var gesture in parent.Children.ToList())
            {
                var type = gesture.ElementName;
                string? commandPath = null;
                if (gesture.Bindings.TryGetValue("Command", out var cmd))
                    commandPath = cmd.Path;
                else if (gesture.Attributes.TryGetValue("Command", out var attr))
                    commandPath = attr;

                if (type.Contains("Tap", StringComparison.OrdinalIgnoreCase))
                {
                    var msg = commandPath is not null
                        ? ResolveOrCreateCommand(vm, commandPath, page.XamlFilePath, gesture.Line)
                        : ResolveOrCreateCommand(vm, "TappedCommand", page.XamlFilePath, gesture.Line);
                    node.HoistedEventCommands["onTap"] = msg;
                    if (!node.Bindings.ContainsKey("Command"))
                        node.Bindings["Command"] = new MauiBinding(
                            commandPath ?? "TappedCommand", null, null, "{Binding TappedCommand}");
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Gesture",
                        SourceType = type,
                        SourceFile = page.XamlFilePath,
                        Line = gesture.Line,
                        ControlElement = node.ElementName,
                        MessageSymbol = msg,
                        Summary = $"TapGestureRecognizer → #{msg}."
                    });
                }
                else
                {
                    var msg = MauiNaming.ToCamelCase("gesture_" + SanitizeTypeName(type));
                    EnsureStubCommand(vm, msg, type, page.XamlFilePath, gesture.Line);
                    var gap = new MauiHoistedInteraction
                    {
                        Kind = "Gesture",
                        SourceType = type,
                        SourceFile = page.XamlFilePath,
                        Line = gesture.Line,
                        ControlElement = node.ElementName,
                        MessageSymbol = msg,
                        Summary = $"{type} stubbed as #{msg}.",
                        IsStubGap = true
                    };
                    gap.GapSuggestion = MauiGapSuggestionBuilder.FromStubInteraction(gap);
                    Record(project, vm, gap);
                    project.Diagnostics.Add(new MauiMigrationDiagnostic(
                        MauiDiagnosticSeverity.Gap,
                        Path.GetRelativePath(project.RootDirectory, page.XamlFilePath),
                        gesture.Line,
                        type,
                        $"Gesture '{type}' on <{node.ElementName}> was hoisted to stub #{msg}.",
                        "Map swipe/pan gestures to explicit MVU messages if needed.",
                        gap.GapSuggestion));
                }
            }
        }
    }

    private static void HoistRefreshAndMisc(
        MauiXamlNode node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        if (node.ElementName.Equals("RefreshView", StringComparison.OrdinalIgnoreCase) &&
            node.Bindings.TryGetValue("Command", out var refreshCmd))
        {
            var msg = ResolveOrCreateCommand(vm, refreshCmd.Path, page.XamlFilePath, node.Line);
            node.HoistedEventCommands["onTap"] = msg;
            Record(project, vm, new MauiHoistedInteraction
            {
                Kind = "Behavior",
                SourceType = "RefreshView.Command",
                SourceFile = page.XamlFilePath,
                Line = node.Line,
                ControlElement = node.ElementName,
                MessageSymbol = msg,
                Summary = $"RefreshView.Command → #{msg}."
            });
        }

        // IsEnabled bound → keep as opacity/interaction via model; record for report.
        if (node.Bindings.TryGetValue("IsEnabled", out var enabledBind))
        {
            var key = MauiNaming.ToCamelCase(enabledBind.Path);
            EnsureStateProperty(vm, key, "true", page.XamlFilePath, node.Line);
            Record(project, vm, new MauiHoistedInteraction
            {
                Kind = "Trigger",
                SourceType = "IsEnabled",
                SourceFile = page.XamlFilePath,
                Line = node.Line,
                ControlElement = node.ElementName,
                ModelKey = key,
                Summary = $"IsEnabled binding → model #{key}."
            });
        }
    }

    private static IEnumerable<MauiXamlNode> EnumerateSetters(MauiXamlNode parent)
    {
        foreach (var child in parent.Children)
        {
            if (child.ElementName.Equals("Setter", StringComparison.OrdinalIgnoreCase))
                yield return child;
            else if (child.ElementName.EndsWith(".Setters", StringComparison.OrdinalIgnoreCase) ||
                     child.ElementName.Equals("Setters", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var nested in child.Children.Where(c => c.ElementName.Equals("Setter", StringComparison.OrdinalIgnoreCase)))
                    yield return nested;
            }
        }
    }

    private static void StripAttachmentSubtrees(MauiXamlNode? node)
    {
        if (node is null) return;
        node.Children.RemoveAll(c =>
            c.ElementName.EndsWith(".Behaviors", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.Equals("Behaviors", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.EndsWith(".Effects", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.Equals("Effects", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.Contains("VisualStateManager", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.EndsWith(".VisualStateGroups", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.Equals("VisualStateGroups", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.EndsWith(".Triggers", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.Equals("Triggers", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.EndsWith(".GestureRecognizers", StringComparison.OrdinalIgnoreCase) ||
            c.ElementName.Equals("GestureRecognizers", StringComparison.OrdinalIgnoreCase));
        foreach (var child in node.Children)
            StripAttachmentSubtrees(child);
    }

    private static void Record(MauiProjectInfo project, MauiViewModelInfo vm, MauiHoistedInteraction item)
    {
        vm.HoistedInteractions.Add(item);
        project.HoistedInteractions.Add(item);
    }

    private static void EnsureStateProperty(
        MauiViewModelInfo vm,
        string key,
        string defaultExpr,
        string sourceFile,
        int line)
    {
        if (vm.Properties.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            return;
        vm.Properties.Add(new MauiStateProperty
        {
            ClrName = char.ToUpperInvariant(key[0]) + key[1..],
            Key = key,
            TypeName = defaultExpr is "true" or "false" ? "bool" : "string",
            SmallSharpDefault = defaultExpr,
            SourceFile = sourceFile,
            Line = line
        });
    }

    private static void EnsureStubCommand(
        MauiViewModelInfo vm,
        string messageSymbol,
        string sourceType,
        string sourceFile,
        int line)
    {
        if (vm.Commands.Any(c => c.MessageSymbol.Equals(messageSymbol, StringComparison.OrdinalIgnoreCase)))
            return;
        var cmd = new MauiCommandInfo
        {
            CommandName = messageSymbol + "Command",
            MessageSymbol = messageSymbol,
            MethodName = messageSymbol,
            SourceFile = sourceFile,
            Line = line
        };
        cmd.Operations.Add(new UnsupportedStatementOp(
            $"// hoisted from {sourceType}",
            $"Stub for hoisted {sourceType}",
            line));
        vm.Commands.Add(cmd);
    }

    private static string ResolveOrCreateCommand(
        MauiViewModelInfo vm,
        string commandPath,
        string sourceFile,
        int line)
    {
        var leaf = MauiNaming.NormalizeCommandPath(commandPath);
        var msg = MauiNaming.CommandToMessageSymbol(leaf);
        var existing = vm.Commands.FirstOrDefault(c =>
            c.CommandName.Equals(leaf, StringComparison.OrdinalIgnoreCase) ||
            c.CommandName.Equals(leaf.EndsWith("Command", StringComparison.OrdinalIgnoreCase) ? leaf : leaf + "Command", StringComparison.OrdinalIgnoreCase) ||
            c.MessageSymbol.Equals(msg, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing.MessageSymbol;

        var cmd = new MauiCommandInfo
        {
            CommandName = leaf.EndsWith("Command", StringComparison.OrdinalIgnoreCase) ? leaf : leaf + "Command",
            MessageSymbol = msg,
            MethodName = msg,
            SourceFile = sourceFile,
            Line = line
        };
        vm.Commands.Add(cmd);
        return msg;
    }

    private static string InferDefaultEvent(string elementName) => elementName switch
    {
        "Button" => "Clicked",
        "Entry" or "Editor" or "TextField" => "TextChanged",
        "Switch" => "Toggled",
        "ListView" or "CollectionView" => "SelectionChanged",
        _ => "Tapped"
    };

    private static string MapMauiEventToSmallSharp(string mauiEvent, string elementName)
    {
        if (mauiEvent.Contains("Complete", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Submit", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Return", StringComparison.OrdinalIgnoreCase))
            return "onSubmit";
        if (mauiEvent.Contains("Focus", StringComparison.OrdinalIgnoreCase))
            return "onFocus";
        if (mauiEvent.Contains("Click", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Tap", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Press", StringComparison.OrdinalIgnoreCase))
            return "onTap";
        if (mauiEvent.Contains("Text", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Change", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Toggle", StringComparison.OrdinalIgnoreCase))
            return "onChange";
        if (mauiEvent.Contains("Select", StringComparison.OrdinalIgnoreCase))
            return "onSelect";
        return elementName is "Button" or "Label" or "Image" ? "onTap" : "onTap";
    }

    private static string SanitizeTypeName(string typeName)
    {
        var t = typeName;
        var dot = t.LastIndexOf('.');
        if (dot >= 0) t = t[(dot + 1)..];
        return Regex.Replace(t, @"[^A-Za-z0-9_]", "");
    }
}

internal static class MauiAttrExtensions
{
    public static string? GetValueOrDefault(this Dictionary<string, string> dict, string key)
        => dict.TryGetValue(key, out var v) ? v : null;
}
