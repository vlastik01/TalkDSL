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
            LinkLineColorLabels(page.RootContent);

            // Second pass: strip attachment subtrees after they were consumed.
            StripAttachmentSubtrees(page.RootContent);
            StripAttachmentSubtrees(page.FlyoutContent);
            StripAttachmentSubtrees(page.DetailContent);
        }

        foreach (var page in project.Pages)
        {
            if (page.ViewModel is not null)
                EnsureEmptyCommandsHaveStatusFeedback(page.ViewModel);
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

    /// <summary>
    /// XAML Command bindings and unparsed method bodies can leave empty update arms;
    /// give them a #status write so Live shows feedback instead of a silent no-op.
    /// </summary>
    private static void EnsureEmptyCommandsHaveStatusFeedback(MauiViewModelInfo vm)
    {
        foreach (var cmd in vm.Commands)
        {
            if (cmd.Operations.Count > 0 &&
                !cmd.Operations.All(o => o is UnsupportedStatementOp))
                continue;

            EnsureStatusProperty(vm);
            if (cmd.Operations.OfType<SetPropertyOp>().Any(o =>
                    o.TargetKey.Equals("status", StringComparison.OrdinalIgnoreCase)))
                continue;

            cmd.Operations.Insert(0, new SetPropertyOp(
                "status",
                MauiNaming.EscapeSmalltalkString($"{cmd.MessageSymbol} fired")));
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
        foreach (var sub in TemplateSubtrees(node))
            HoistTree(sub, page, vm, project);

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

                if (TryHoistIconTintColorBehavior(node, attachment, vm, project, page))
                    continue;

                if (TryHoistImageTouchBehavior(node, attachment, vm, project, page))
                    continue;

                if (TryHoistTouchBehavior(node, attachment, vm, project, page))
                    continue;

                if (TryHoistAnimationBehavior(node, attachment, vm, project, page))
                    continue;

                // BorderlessEntryEffect → idle TextField with no stroke (TalkDSL Entry default is already light).
                if (isEffect &&
                    typeName.Contains("BorderlessEntry", StringComparison.OrdinalIgnoreCase) &&
                    node.ElementName is "Entry" or "Editor")
                {
                    node.Attributes["BorderThickness"] = "0";
                    node.Attributes["BorderColor"] = "Transparent";
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Effect",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"{typeName} → TextField borderThickness: 0."
                    });
                    continue;
                }

                // MultilineButtonEffect only wraps the caption; Button text already keeps newlines.
                if (isEffect &&
                    typeName.Contains("MultilineButton", StringComparison.OrdinalIgnoreCase) &&
                    node.ElementName is "Button")
                {
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Effect",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"{typeName} → Button caption wrap (newline Text)."
                    });
                    continue;
                }

                // TouchEffect tap → host onTap; capture / gallery stay MVU commands.
                if (isEffect &&
                    typeName.Equals("TouchEffect", StringComparison.OrdinalIgnoreCase))
                {
                    if (attachment.Attributes.TryGetValue("TapAction", out var tapAction) &&
                        !string.IsNullOrWhiteSpace(tapAction))
                    {
                        var tapMsg = MauiNaming.ToCamelCase(
                            tapAction.Replace("Async", "", StringComparison.Ordinal)
                                .Replace("On", "", StringComparison.Ordinal));
                        if (string.IsNullOrWhiteSpace(tapMsg))
                            tapMsg = "tapEffect";
                        node.HoistedEventCommands["onTap"] = tapMsg;
                    }

                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Effect",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"{typeName} tap → onTap: (platform touch tracking stays on the host)."
                    });
                    continue;
                }

                // UnderlineTextEffect / UnderlineEffect on a Label → built-in Label underline.
                if (isEffect &&
                    typeName.Contains("Underline", StringComparison.OrdinalIgnoreCase) &&
                    node.ElementName is "Label" or "HyperlinkLabel")
                {
                    node.Attributes["TextDecorations"] = "Underline";
                    Record(project, vm, new MauiHoistedInteraction
                    {
                        Kind = "Effect",
                        SourceType = typeName,
                        SourceFile = page.XamlFilePath,
                        Line = attachment.Line,
                        ControlElement = node.ElementName,
                        Summary = $"{typeName} → Label underline."
                    });
                    continue;
                }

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
                    "Port platform drawing/handlers into Platforms/*.st or talkdsl.interop.json.",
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

    /// <summary>
    /// CommunityToolkit <c>IconTintColorBehavior</c> → declarative <c>tintColor:</c> on Image / ImageButton.
    /// Literal TintColor only; bound TintColor still falls through to a stub gap.
    /// </summary>
    private static bool TryHoistIconTintColorBehavior(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiViewModelInfo vm,
        MauiProjectInfo project,
        MauiPageInfo page)
    {
        var type = attachment.ElementName;
        if (!type.Contains("IconTintColor", StringComparison.OrdinalIgnoreCase))
            return false;

        // Binding TintColor needs model wiring — leave as stub for catalog/hand-tune.
        if (attachment.Bindings.ContainsKey("TintColor"))
            return false;

        if (!attachment.Attributes.TryGetValue("TintColor", out var tintRaw) ||
            string.IsNullOrWhiteSpace(tintRaw))
            return false;

        host.Attributes["tintColor"] = NormalizeIconTintColor(tintRaw.Trim());
        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "Behavior",
            SourceType = type,
            SourceFile = page.XamlFilePath,
            Line = attachment.Line,
            ControlElement = host.ElementName,
            Summary = $"{type} → tintColor: {host.Attributes["tintColor"]} (Image OpacityMask)."
        });
        return true;
    }

    private static string NormalizeIconTintColor(string raw)
    {
        if (raw.StartsWith('#'))
            return raw;
        // Common MAUI named colors → hex so Live Color.Parse always works.
        if (raw.Equals("Red", StringComparison.OrdinalIgnoreCase)) return "#FF0000";
        if (raw.Equals("Green", StringComparison.OrdinalIgnoreCase)) return "#008000";
        if (raw.Equals("Blue", StringComparison.OrdinalIgnoreCase)) return "#0000FF";
        if (raw.Equals("Black", StringComparison.OrdinalIgnoreCase)) return "#000000";
        if (raw.Equals("White", StringComparison.OrdinalIgnoreCase)) return "#FFFFFF";
        if (raw.Equals("Purple", StringComparison.OrdinalIgnoreCase)) return "#800080";
        if (raw.Equals("LightGreen", StringComparison.OrdinalIgnoreCase)) return "#90EE90";
        if (raw.Equals("Orange", StringComparison.OrdinalIgnoreCase)) return "#FFA500";
        if (raw.Equals("Gold", StringComparison.OrdinalIgnoreCase)) return "#FFD700";
        if (raw.Equals("Yellow", StringComparison.OrdinalIgnoreCase)) return "#FFFF00";
        if (raw.Equals("Gray", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("Grey", StringComparison.OrdinalIgnoreCase)) return "#808080";
        return raw;
    }

    /// <summary>
    /// CommunityToolkit <c>ImageTouchBehavior</c> → <c>source:</c> / <c>pressedSource:</c> / <c>onTap:</c>.
    /// </summary>
    private static bool TryHoistImageTouchBehavior(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiViewModelInfo vm,
        MauiProjectInfo project,
        MauiPageInfo page)
    {
        var type = attachment.ElementName;
        if (!type.Contains("ImageTouchBehavior", StringComparison.OrdinalIgnoreCase))
            return false;

        if (attachment.Attributes.TryGetValue("DefaultImageSource", out var defSrc) &&
            !string.IsNullOrWhiteSpace(defSrc) &&
            !host.Attributes.ContainsKey("Source") &&
            !host.Bindings.ContainsKey("Source"))
        {
            host.Attributes["Source"] = defSrc.Trim();
        }

        if (attachment.Attributes.TryGetValue("PressedImageSource", out var pressed) &&
            !string.IsNullOrWhiteSpace(pressed))
        {
            host.Attributes["pressedSource"] = pressed.Trim();
        }

        string? commandPath = null;
        if (attachment.Bindings.TryGetValue("Command", out var cmdBind))
            commandPath = cmdBind.Path;
        else if (attachment.Attributes.TryGetValue("Command", out var cmdAttr))
            commandPath = cmdAttr;

        string? msg = null;
        if (!string.IsNullOrWhiteSpace(commandPath))
        {
            msg = ResolveOrCreateCommand(vm, commandPath, page.XamlFilePath, attachment.Line);
            host.HoistedEventCommands["onTap"] = msg;
            var leafPath = MauiNaming.NormalizeCommandPath(commandPath);
            host.Bindings["Command"] = new MauiBinding(leafPath, null, null, $"{{Binding {leafPath}}}");
        }

        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "Behavior",
            SourceType = type,
            SourceFile = page.XamlFilePath,
            Line = attachment.Line,
            ControlElement = host.ElementName,
            MessageSymbol = msg,
            Summary = $"{type} → source:/pressedSource:/onTap: (ImageTouchBehavior)."
        });
        return true;
    }

    /// <summary>
    /// CommunityToolkit <c>TouchBehavior</c> → <c>onTap:</c> / <c>onLongPress:</c> / <c>animateOnTap:</c>.
    /// </summary>
    private static bool TryHoistTouchBehavior(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiViewModelInfo vm,
        MauiProjectInfo project,
        MauiPageInfo page)
    {
        var type = attachment.ElementName;
        // ImageTouchBehavior is handled separately.
        if (!type.Contains("TouchBehavior", StringComparison.OrdinalIgnoreCase) ||
            type.Contains("ImageTouchBehavior", StringComparison.OrdinalIgnoreCase))
            return false;

        string? commandPath = null;
        if (attachment.Bindings.TryGetValue("Command", out var cmdBind))
            commandPath = cmdBind.Path;
        else if (attachment.Attributes.TryGetValue("Command", out var cmdAttr))
            commandPath = cmdAttr;

        string? longPressPath = null;
        if (attachment.Bindings.TryGetValue("LongPressCommand", out var lpBind))
            longPressPath = lpBind.Path;
        else if (attachment.Attributes.TryGetValue("LongPressCommand", out var lpAttr))
            longPressPath = lpAttr;

        string? msg = null;
        if (!string.IsNullOrWhiteSpace(commandPath))
        {
            msg = ResolveOrCreateCommand(vm, commandPath, page.XamlFilePath, attachment.Line);
            host.HoistedEventCommands["onTap"] = msg;
            var leafPath = MauiNaming.NormalizeCommandPath(commandPath);
            host.Bindings["Command"] = new MauiBinding(leafPath, null, null, $"{{Binding {leafPath}}}");
        }

        string? longMsg = null;
        if (!string.IsNullOrWhiteSpace(longPressPath))
        {
            longMsg = ResolveOrCreateCommand(vm, longPressPath, page.XamlFilePath, attachment.Line);
            host.HoistedEventCommands["onLongPress"] = longMsg;
        }

        var anim = BuildTouchBehaviorAnimationSpec(attachment);
        if (anim is not null)
            host.HoistedAnimations["animateOnTap"] = anim;

        if (attachment.Attributes.TryGetValue("HoveredBackgroundColor", out var hoverBg) &&
            !string.IsNullOrWhiteSpace(hoverBg))
        {
            var resolved = hoverBg.Trim();
            if (project.StyleCatalog is not null &&
                project.StyleCatalog.TryResolveResource(resolved, out var hoverResolved))
                resolved = hoverResolved;
            host.Attributes["hoveredBackgroundColor"] = NormalizeIconTintColor(resolved);
        }

        if (attachment.Attributes.TryGetValue("HoveredScale", out var hoverScaleRaw) &&
            double.TryParse(hoverScaleRaw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var hoverScale) &&
            Math.Abs(hoverScale - 1.0) > 0.001)
        {
            host.Attributes["hoveredScale"] = hoverScale.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        }

        if (attachment.Attributes.TryGetValue("PressedBackgroundColor", out var pressedBg) &&
            !string.IsNullOrWhiteSpace(pressedBg))
        {
            var resolved = pressedBg.Trim();
            if (project.StyleCatalog is not null &&
                project.StyleCatalog.TryResolveResource(resolved, out var pressedResolved))
                resolved = pressedResolved;
            host.Attributes["pressedBackgroundColor"] = NormalizeIconTintColor(resolved);
        }

        if (attachment.Attributes.TryGetValue("PressedRotation", out var pressedRotRaw) &&
            double.TryParse(pressedRotRaw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var pressedRot) &&
            Math.Abs(pressedRot) > 0.001)
        {
            host.Attributes["pressedRotation"] = pressedRot.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        }

        if (attachment.Attributes.TryGetValue("DefaultAnimationDuration", out var durAttr) &&
            int.TryParse(durAttr, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var durMs) &&
            durMs > 0 &&
            (host.Attributes.ContainsKey("pressedBackgroundColor") ||
             host.Attributes.ContainsKey("pressedRotation")))
        {
            host.Attributes["pressAnimationMs"] = durMs.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        }

        var summaryParts = new List<string>();
        if (msg is not null) summaryParts.Add($"onTap: #{msg}");
        if (longMsg is not null) summaryParts.Add($"onLongPress: #{longMsg}");
        if (anim is not null) summaryParts.Add($"animateOnTap: {anim.Kind}");
        if (host.Attributes.ContainsKey("hoveredBackgroundColor"))
            summaryParts.Add("hoveredBackgroundColor:");
        if (host.Attributes.ContainsKey("hoveredScale"))
            summaryParts.Add($"hoveredScale: {host.Attributes["hoveredScale"]}");
        if (host.Attributes.ContainsKey("pressedBackgroundColor"))
            summaryParts.Add("pressedBackgroundColor:");
        if (host.Attributes.ContainsKey("pressedRotation"))
            summaryParts.Add($"pressedRotation: {host.Attributes["pressedRotation"]}");

        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "Behavior",
            SourceType = type,
            SourceFile = page.XamlFilePath,
            Line = attachment.Line,
            ControlElement = host.ElementName,
            MessageSymbol = msg ?? longMsg,
            Summary = summaryParts.Count == 0
                ? $"{type} → declarative touch chrome"
                : $"{type} → {string.Join("; ", summaryParts)}"
        });
        return true;
    }

    private static MauiAnimationSpec? BuildTouchBehaviorAnimationSpec(MauiXamlNode attachment)
    {
        var ms = 250;
        if (attachment.Attributes.TryGetValue("DefaultAnimationDuration", out var durRaw) &&
            int.TryParse(durRaw, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var parsedDur))
            ms = Math.Max(1, parsedDur);
        else if (attachment.Attributes.TryGetValue("PressedAnimationDuration", out var pressDurRaw) &&
                 int.TryParse(pressDurRaw, System.Globalization.NumberStyles.Integer,
                     System.Globalization.CultureInfo.InvariantCulture, out var parsedPress))
            ms = Math.Max(1, parsedPress);

        double? pressedOpacity = null;
        if (attachment.Attributes.TryGetValue("PressedOpacity", out var opacityRaw) &&
            double.TryParse(opacityRaw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var opacity) &&
            opacity is > 0 and < 1)
        {
            pressedOpacity = opacity;
        }

        if (attachment.Attributes.TryGetValue("PressedScale", out var scaleRaw) &&
            double.TryParse(scaleRaw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var scale) &&
            Math.Abs(scale - 1.0) > 0.001)
        {
            return new MauiAnimationSpec
            {
                Kind = "scalePulse",
                To = scale,
                Ms = ms,
                Opacity = pressedOpacity
            };
        }

        if (pressedOpacity is double fadeTo)
        {
            return new MauiAnimationSpec { Kind = "fadePulse", To = fadeTo, Ms = ms };
        }

        // PressedTranslationY approximated as a light scale pulse.
        // PressedRotation / PressedBackgroundColor are declarative host props (not animateOnTap).
        if (attachment.Attributes.ContainsKey("PressedTranslationY"))
        {
            return new MauiAnimationSpec { Kind = "scalePulse", To = 0.92, Ms = Math.Min(ms, 150) };
        }

        return null;
    }

    /// <summary>
    /// CommunityToolkit AnimationBehavior → declarative host chrome
    /// (<c>animateOnTap:</c> / <c>animateOnFocus:</c> / <c>animationKey:</c> + <c>Cmd animate:</c>).
    /// </summary>
    private static bool TryHoistAnimationBehavior(
        MauiXamlNode host,
        MauiXamlNode attachment,
        MauiViewModelInfo vm,
        MauiProjectInfo project,
        MauiPageInfo page)
    {
        var type = attachment.ElementName;
        if (!type.Contains("AnimationBehavior", StringComparison.OrdinalIgnoreCase))
            return false;

        attachment.Attributes.TryGetValue("EventName", out var eventName);
        eventName ??= "";
        var animateOnTapLiteral = attachment.Attributes.TryGetValue("AnimateOnTap", out var aot) &&
                                  (aot.Equals("True", StringComparison.OrdinalIgnoreCase) ||
                                   aot.Equals("true", StringComparison.OrdinalIgnoreCase));
        var animateOnTapBound = attachment.Bindings.TryGetValue("AnimateOnTap", out var aotBinding);

        string? commandPath = null;
        if (attachment.Bindings.TryGetValue("AnimateCommand", out var animCmd))
            commandPath = animCmd.Path;
        else if (attachment.Attributes.TryGetValue("AnimateCommand", out var animAttr))
            commandPath = animAttr;

        var wantsTap =
            animateOnTapLiteral ||
            animateOnTapBound ||
            eventName.Equals("Clicked", StringComparison.OrdinalIgnoreCase) ||
            eventName.Equals("Tapped", StringComparison.OrdinalIgnoreCase);
        var wantsFocus = eventName.Equals("Focused", StringComparison.OrdinalIgnoreCase);
        var wantsBlur = eventName.Equals("Unfocused", StringComparison.OrdinalIgnoreCase);

        if (!wantsTap && !wantsFocus && !wantsBlur && string.IsNullOrWhiteSpace(commandPath))
            return false;

        var spec = ParseAnimationType(attachment) ?? new MauiAnimationSpec();
        var summaryParts = new List<string>();

        if (animateOnTapBound)
        {
            EnsureBoolProperty(vm, "animateOnTapEnabled", "false");
            host.AnimateOnTapGateKey = "animateOnTapEnabled";
            host.HoistedAnimations["animateOnTap"] = spec;
            var switchName = ExtractReferenceName(aotBinding!.RawExpression) ?? "AnimateOnTapToggle";
            WireNamedSwitchToBool(page.RootContent, switchName, "animateOnTapEnabled");
            summaryParts.Add($"animateOnTap gated by #animateOnTapEnabled (Switch {switchName})");
        }
        else if (wantsTap)
        {
            host.HoistedAnimations["animateOnTap"] = spec;
            summaryParts.Add($"animateOnTap: {spec.Kind}");
        }

        if (wantsFocus)
        {
            host.HoistedAnimations["animateOnFocus"] = spec;
            summaryParts.Add($"animateOnFocus: {spec.Kind}");
        }

        if (wantsBlur)
        {
            host.HoistedAnimations["animateOnBlur"] = spec;
            summaryParts.Add($"animateOnBlur: {spec.Kind}");
        }

        string? animKey = null;
        if (!string.IsNullOrWhiteSpace(commandPath))
        {
            animKey = TryGetXamlName(host, out var xName)
                ? MauiNaming.ToCamelCase(xName)
                : MauiNaming.ToCamelCase($"anim_{host.ElementName}_{attachment.Line}");
            host.AnimationKey = animKey;
            host.HoistedAnimations["animate"] = spec;
            if (wantsTap && !host.HoistedAnimations.ContainsKey("animateOnTap"))
                host.HoistedAnimations["animateOnTap"] = spec;
            WireTriggerCommandsToAnimate(vm, commandPath, animKey);
            summaryParts.Add($"animationKey: #{animKey} / Cmd animate:");
        }

        if (spec.Kind is "scalePulse" or "scaleTo" or "fadePulse")
        {
            // Known chrome — no status-only stub command.
        }
        else
        {
            EnsureStatusProperty(vm);
            var msg = MauiNaming.ToCamelCase($"animate_{host.ElementName}_{attachment.Line}");
            EnsureAnimationFeedbackCommand(vm, msg, host.ElementName, type, page.XamlFilePath, attachment.Line);
            if (wantsTap && !host.HoistedEventCommands.ContainsKey("onTap"))
                host.HoistedEventCommands["onTap"] = msg;
        }

        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "Behavior",
            SourceType = type,
            SourceFile = page.XamlFilePath,
            Line = attachment.Line,
            ControlElement = host.ElementName,
            MessageSymbol = animKey,
            Summary = $"{type} → {string.Join("; ", summaryParts)}"
        });

        project.Diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            Path.GetRelativePath(project.RootDirectory, page.XamlFilePath),
            attachment.Line,
            type,
            $"AnimationBehavior on <{host.ElementName}> → host chrome ({string.Join(", ", summaryParts)}).",
            "Live Avalonia plays scale/fade; Snackbar side-effects stay as #status when present."));
        return true;
    }

    private static MauiAnimationSpec? ParseAnimationType(MauiXamlNode attachment)
    {
        MauiXamlNode? animNode = null;
        foreach (var child in attachment.Children)
        {
            if (child.ElementName.EndsWith("AnimationType", StringComparison.OrdinalIgnoreCase) ||
                child.ElementName.Equals("AnimationType", StringComparison.OrdinalIgnoreCase))
            {
                animNode = child.Children.FirstOrDefault();
                break;
            }

            if (child.ElementName.Contains("Animation", StringComparison.OrdinalIgnoreCase) ||
                child.ElementName.Contains("Scale", StringComparison.OrdinalIgnoreCase) ||
                child.ElementName.Contains("Fade", StringComparison.OrdinalIgnoreCase))
            {
                animNode = child;
                break;
            }
        }

        if (animNode is null) return null;

        var name = animNode.ElementName;
        var ms = 100;
        if (animNode.Attributes.TryGetValue("Length", out var lenRaw) &&
            int.TryParse(lenRaw, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var parsedLen))
            ms = parsedLen;

        if (name.Contains("Fade", StringComparison.OrdinalIgnoreCase))
        {
            if (!animNode.Attributes.ContainsKey("Length"))
                ms = 300;
            var opacity = 0.3;
            if (animNode.Attributes.TryGetValue("Opacity", out var opRaw) &&
                double.TryParse(opRaw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var op))
                opacity = op;
            return new MauiAnimationSpec { Kind = "fadePulse", To = opacity, Ms = ms };
        }

        if (name.Contains("ScaleTo", StringComparison.OrdinalIgnoreCase))
        {
            var scale = 1.05;
            if (animNode.Attributes.TryGetValue("Scale", out var scRaw) &&
                double.TryParse(scRaw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var sc))
                scale = sc;
            return new MauiAnimationSpec { Kind = "scaleTo", To = scale, Ms = ms };
        }

        if (name.Contains("Scale", StringComparison.OrdinalIgnoreCase))
        {
            // SampleScaleAnimation hardcodes 1.2 ↔ 1.
            return new MauiAnimationSpec { Kind = "scalePulse", To = 1.2, Ms = ms };
        }

        return null;
    }

    private static void EnsureBoolProperty(MauiViewModelInfo vm, string key, string defaultExpr)
    {
        if (vm.Properties.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            return;
        vm.Properties.Add(new MauiStateProperty
        {
            ClrName = char.ToUpperInvariant(key[0]) + key[1..],
            Key = key,
            TypeName = "bool",
            TalkDSLDefault = defaultExpr,
            SourceFile = vm.FilePath,
            Line = 0
        });
    }

    private static string? ExtractReferenceName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        // {Binding Source={x:Reference AnimateOnTapToggle}, Path=IsToggled, ...}
        var marker = "x:Reference";
        var idx = raw.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var after = raw[(idx + marker.Length)..].Trim();
        after = after.TrimStart('{', ' ', '\t');
        var end = after.IndexOfAny(new[] { '}', ',', ' ' });
        return end < 0 ? after.Trim() : after[..end].Trim();
    }

    private static void WireNamedSwitchToBool(MauiXamlNode? root, string switchName, string propKey)
    {
        var sw = FindNodeByXName(root, switchName);
        if (sw is null) return;
        if (!sw.ElementName.Equals("Switch", StringComparison.OrdinalIgnoreCase) &&
            !sw.ElementName.Contains("Switch", StringComparison.OrdinalIgnoreCase))
            return;
        sw.Bindings["IsToggled"] = new MauiBinding(propKey, null, null, propKey);
    }

    private static bool TryGetXamlName(MauiXamlNode node, out string name)
    {
        // MauiXamlParser stores x:Name under LocalName "Name".
        if (node.Attributes.TryGetValue("x:Name", out name!) && !string.IsNullOrWhiteSpace(name))
            return true;
        if (node.Attributes.TryGetValue("Name", out name!) && !string.IsNullOrWhiteSpace(name))
            return true;
        name = "";
        return false;
    }

    private static MauiXamlNode? FindNodeByXName(MauiXamlNode? node, string name)
    {
        if (node is null) return null;
        if (TryGetXamlName(node, out var n) &&
            n.Equals(name, StringComparison.OrdinalIgnoreCase))
            return node;
        foreach (var child in node.Children)
        {
            var found = FindNodeByXName(child, name);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>
    /// MAUI TriggerAnimationCommand executes the Behavior's AnimateCommand — map to Cmd animate: #key.
    /// </summary>
    private static void WireTriggerCommandsToAnimate(MauiViewModelInfo vm, string animateCommandPath, string animationKey)
    {
        var leaf = MauiNaming.NormalizeCommandPath(animateCommandPath);
        foreach (var cmd in vm.Commands.ToList())
        {
            var mentions = cmd.Operations.OfType<UnsupportedStatementOp>()
                .Any(u => u.RawCSharp.Contains(leaf, StringComparison.OrdinalIgnoreCase) ||
                          u.RawCSharp.Contains("AnimateFromViewModel", StringComparison.OrdinalIgnoreCase));
            var isTrigger = cmd.MessageSymbol.Equals("triggerAnimation", StringComparison.OrdinalIgnoreCase) ||
                            cmd.CommandName.Contains("TriggerAnimation", StringComparison.OrdinalIgnoreCase);
            if (!mentions && !isTrigger) continue;

            EnsureStatusProperty(vm);
            cmd.Operations.Clear();
            cmd.Operations.Add(new SetPropertyOp(
                "status",
                MauiNaming.EscapeSmalltalkString("Border animation triggered")));
            cmd.Operations.Add(new AnimateCmdOp(animationKey));
        }
    }

    private static void EnsureStatusProperty(MauiViewModelInfo vm)
    {
        if (vm.Properties.Any(p => p.Key.Equals("status", StringComparison.OrdinalIgnoreCase)))
            return;
        vm.Properties.Add(new MauiStateProperty
        {
            ClrName = "Status",
            Key = "status",
            TypeName = "string",
            TalkDSLDefault = "''",
            SourceFile = vm.FilePath,
            Line = 0
        });
    }

    private static void EnsureAnimationFeedbackCommand(
        MauiViewModelInfo vm,
        string messageSymbol,
        string controlElement,
        string sourceType,
        string sourceFile,
        int line)
    {
        var existing = vm.Commands.FirstOrDefault(c =>
            c.MessageSymbol.Equals(messageSymbol, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (!existing.Operations.OfType<SetPropertyOp>().Any(o => o.TargetKey.Equals("status", StringComparison.OrdinalIgnoreCase)))
            {
                existing.Operations.Insert(0, new SetPropertyOp(
                    "status",
                    MauiNaming.EscapeSmalltalkString($"{sourceType} on {controlElement}")));
            }
            return;
        }

        var cmd = new MauiCommandInfo
        {
            CommandName = messageSymbol + "Command",
            MessageSymbol = messageSymbol,
            MethodName = messageSymbol,
            SourceFile = sourceFile,
            Line = line
        };
        cmd.Operations.Add(new SetPropertyOp(
            "status",
            MauiNaming.EscapeSmalltalkString($"{sourceType} on {controlElement}")));
        vm.Commands.Add(cmd);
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
            var ssEvent = MapMauiEventToTalkDSL(eventName, host.ElementName);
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

    /// <summary>
    /// Entry subclass with a <c>LineColor</c> visual state (the renderer draws it as the underline):
    /// stamp the per-state colour as a model expression so the field gets a coloured underline,
    /// and Focused/Normal follow focus.
    /// </summary>
    private static void StampLineColor(MauiXamlNode node, string stateKey, string setMsg, MauiStyleCatalog? catalog)
    {
        if (!node.VisualStateSetters.Values.Any(s => s.ContainsKey("LineColor")))
            return;
        string? Color(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            if (raw.Trim().StartsWith('#')) return raw.Trim();
            return catalog?.TryResolveColorToken(raw, out var hex) == true ? hex : null;
        }
        var textColor = Color(node.Attributes.GetValueOrDefault("TextColor")) ?? "#FFFFFF";
        var normal = node.VisualStateSetters.TryGetValue("Normal", out var normalSetters)
            ? Color(normalSetters.GetValueOrDefault("LineColor")) ?? textColor
            : textColor;
        var expr = MauiNaming.EscapeSmalltalkString(normal);
        foreach (var (state, setters) in node.VisualStateSetters)
        {
            if (state.Equals("Normal", StringComparison.OrdinalIgnoreCase) ||
                Color(setters.GetValueOrDefault("LineColor")) is not { } color)
                continue;
            expr = $"(((model at: #{stateKey}) asString = '{state}') ifTrue: [ {MauiNaming.EscapeSmalltalkString(color)} ] ifFalse: [ {expr} ])";
        }
        node.Attributes["ssLineColorExpr"] = expr;
        if (node.VisualStateSetters.ContainsKey("Focused"))
            node.Attributes["ssFocusStateMsg"] = setMsg;
        // LineColor is the only state difference: one field plus an underline replaces the match: copies.
        if (node.VisualStateSetters.Values.All(s => s.Keys.All(k => k.Equals("LineColor", StringComparison.OrdinalIgnoreCase))))
            node.VisualStateSetters.Clear();
    }

    /// <summary>Label <c>TextColor="{Binding LineColor, Source={Reference Entry}}"</c> takes the entry's line colour.</summary>
    private static void LinkLineColorLabels(MauiXamlNode? root)
    {
        if (root is null) return;
        var byName = new Dictionary<string, MauiXamlNode>(StringComparer.Ordinal);
        void Index(MauiXamlNode n)
        {
            var name = n.Attributes.GetValueOrDefault("x:Name") ?? n.Attributes.GetValueOrDefault("Name");
            if (!string.IsNullOrWhiteSpace(name) && n.Attributes.ContainsKey("ssLineColorExpr"))
                byName[name] = n;
            foreach (var c in n.Children) Index(c);
        }
        Index(root);
        if (byName.Count == 0) return;
        void Link(MauiXamlNode n)
        {
            if (n.Bindings.TryGetValue("TextColor", out var b) &&
                b.Path.EndsWith("LineColor", StringComparison.Ordinal) &&
                Regex.Match(b.RawExpression, @"Reference\s+(?<name>\w+)") is { Success: true } m &&
                byName.TryGetValue(m.Groups["name"].Value, out var entry))
            {
                n.Bindings.Remove("TextColor");
                n.Attributes.Remove("TextColor");
                n.Attributes["ssColorExpr"] = entry.Attributes["ssLineColorExpr"];
            }
            foreach (var c in n.Children) Link(c);
        }
        Link(root);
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
        StampLineColor(node, stateKey, setMsg, project.StyleCatalog);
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
                    string? bindingRaw = null;
                    if (trigger.Bindings.TryGetValue("Binding", out var b))
                    {
                        bindingPath = b.Path;
                        bindingRaw = b.RawExpression;
                    }
                    else if (trigger.Attributes.TryGetValue("Binding", out var rawBind) &&
                             MauiXamlParser.TryParseBinding(rawBind, out var parsed))
                    {
                        bindingPath = parsed.Path;
                        bindingRaw = parsed.RawExpression ?? rawBind;
                    }

                    trigger.Attributes.TryGetValue("Value", out var expected);
                    expected ??= "True";

                    // MultiMathExpressionConverter DataTrigger (e.g. sum >= 60).
                    if (!string.IsNullOrWhiteSpace(trigger.MultiMathExpression) &&
                        trigger.MultiMathKeys.Count > 0)
                    {
                        var setters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var setter in EnumerateSetters(trigger))
                        {
                            if (!setter.Attributes.TryGetValue("Property", out var prop)) continue;
                            if (!setter.Attributes.TryGetValue("Value", out var val)) continue;
                            if (project.StyleCatalog?.TryResolveResource(val, out var resolved) == true)
                                val = resolved;
                            setters[prop] = val;
                        }

                        node.MultiMathExpression = trigger.MultiMathExpression;
                        node.MultiMathKeys.Clear();
                        node.MultiMathKeys.AddRange(trigger.MultiMathKeys);
                        foreach (var key in node.MultiMathKeys)
                            EnsureStateProperty(vm, key, "0", page.XamlFilePath, trigger.Line);
                        node.VisualStateSetters["Triggered"] = setters;
                        node.VisualStateSetters.TryAdd(
                            "Normal",
                            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                        // Value="False" → show Triggered when expression is false.
                        node.Attributes["ssMultiMathTriggerWhenFalse"] =
                            expected.Equals("False", StringComparison.OrdinalIgnoreCase) ? "true" : "false";

                        Record(project, vm, new MauiHoistedInteraction
                        {
                            Kind = "Trigger",
                            SourceType = "MultiMathExpressionConverter",
                            SourceFile = page.XamlFilePath,
                            Line = trigger.Line,
                            ControlElement = node.ElementName,
                            ModelKey = node.MultiMathKeys[0],
                            Summary =
                                $"MultiMath DataTrigger '{node.MultiMathExpression}' → live ifTrue:ifFalse:."
                        });
                        continue;
                    }

                    // VariableMultiValueConverter DataTrigger (All / Any / GreaterThan).
                    if (!string.IsNullOrWhiteSpace(trigger.VariableMultiCondition) &&
                        trigger.VariableMultiKeys.Count > 0)
                    {
                        var setters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var setter in EnumerateSetters(trigger))
                        {
                            if (!setter.Attributes.TryGetValue("Property", out var prop)) continue;
                            if (!setter.Attributes.TryGetValue("Value", out var val)) continue;
                            if (project.StyleCatalog?.TryResolveResource(val, out var resolved) == true)
                                val = resolved;
                            setters[prop] = val;
                        }

                        node.VariableMultiCondition = trigger.VariableMultiCondition;
                        node.VariableMultiCount = trigger.VariableMultiCount;
                        node.VariableMultiKeys.Clear();
                        node.VariableMultiKeys.AddRange(trigger.VariableMultiKeys);
                        foreach (var key in node.VariableMultiKeys)
                            EnsureStateProperty(vm, key, "false", page.XamlFilePath, trigger.Line);
                        node.VisualStateSetters["Triggered"] = setters;
                        node.VisualStateSetters.TryAdd(
                            "Normal",
                            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

                        Record(project, vm, new MauiHoistedInteraction
                        {
                            Kind = "Trigger",
                            SourceType = "VariableMultiValueConverter",
                            SourceFile = page.XamlFilePath,
                            Line = trigger.Line,
                            ControlElement = node.ElementName,
                            ModelKey = node.VariableMultiKeys[0],
                            Summary =
                                $"VariableMulti DataTrigger '{node.VariableMultiCondition}' → live ifTrue:ifFalse:."
                        });
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(bindingPath))
                    {
                        var srcKey = MauiNaming.ToCamelCase(bindingPath!);
                        EnsureStateProperty(vm, srcKey, "false", page.XamlFilePath, trigger.Line);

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

                        var enumMember = System.Text.RegularExpressions.Regex.Match(
                            expected, @"^\{x:Static\s+(?:[A-Za-z_][\w]*:)?[A-Za-z_][\w.]*\.(?<m>[A-Za-z_]\w*)\s*\}$");
                        var isNull = System.Text.RegularExpressions.Regex.IsMatch(expected, @"^\{x:Null\s*\}$");
                        if ((enumMember.Success || isNull) && setters.Count > 0)
                        {
                            // Value="{x:Null}" → empty member: the emitter tests (model at: #key) asString isEmpty.
                            node.EnumDataTriggers.Add(new MauiEnumDataTrigger(
                                srcKey, isNull ? "" : MauiNaming.ToCamelCase(enumMember.Groups["m"].Value), setters));
                            Record(project, vm, new MauiHoistedInteraction
                            {
                                Kind = "Trigger",
                                SourceType = "EnumDataTrigger",
                                SourceFile = page.XamlFilePath,
                                Line = trigger.Line,
                                ControlElement = node.ElementName,
                                ModelKey = srcKey,
                                Summary = isNull
                                    ? $"DataTrigger on {bindingPath}==null → live (model at: #{srcKey}) asString isEmpty."
                                    : $"DataTrigger on {bindingPath}=={expected} → live (model at: #{srcKey}) == #{MauiNaming.ToCamelCase(enumMember.Groups["m"].Value)}."
                            });
                            continue;
                        }

                        // IsEqual / IsNotEqual: stamp compare metadata for the emitter (Triggers stripped).
                        var raw = bindingRaw ?? "";
                        var isNotEqual = raw.Contains("IsNotEqualConverter", StringComparison.OrdinalIgnoreCase);
                        var isEqual = raw.Contains("IsEqualConverter", StringComparison.OrdinalIgnoreCase) && !isNotEqual;
                        if (isEqual || isNotEqual)
                        {
                            node.IsEqualBindingPath = bindingPath;
                            node.IsEqualNegated = isNotEqual;
                            var compareTo = "MAUI";
                            var paramMatch = System.Text.RegularExpressions.Regex.Match(
                                raw,
                                @"ConverterParameter\s*=\s*\{StaticResource\s+(?<k>[A-Za-z0-9_]+)\}",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            if (paramMatch.Success)
                            {
                                compareTo = paramMatch.Groups["k"].Value;
                                if (project.StyleCatalog?.TryResolveResource(compareTo, out var cmpResolved) == true)
                                    compareTo = cmpResolved;
                            }
                            else
                            {
                                var litMatch = System.Text.RegularExpressions.Regex.Match(
                                    raw,
                                    @"ConverterParameter\s*=\s*(?<v>'[^']*'|""[^""]*""|[^\s,}]+)",
                                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                if (litMatch.Success)
                                    compareTo = litMatch.Groups["v"].Value.Trim('\'', '"');
                            }

                            node.IsEqualCompareTo = compareTo;
                            node.VisualStateSetters["Triggered"] = setters;
                            node.VisualStateSetters.TryAdd(
                                "Normal",
                                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                            // Skip hollow *Trigger flag — emitter emits live isEqualTo:.
                            var kindName = isNotEqual ? "IsNotEqualConverter" : "IsEqualConverter";
                            Record(project, vm, new MauiHoistedInteraction
                            {
                                Kind = "Trigger",
                                SourceType = kindName,
                                SourceFile = page.XamlFilePath,
                                Line = trigger.Line,
                                ControlElement = node.ElementName,
                                ModelKey = srcKey,
                                Summary =
                                    $"{kindName} DataTrigger on {bindingPath} vs '{compareTo}' → isEqualTo:."
                            });
                        }
                        else if ((expected.Equals("True", StringComparison.OrdinalIgnoreCase) ||
                                  expected.Equals("False", StringComparison.OrdinalIgnoreCase)) &&
                                 setters.Count > 0 &&
                                 !raw.Contains("Converter=", StringComparison.OrdinalIgnoreCase))
                        {
                            // Live boolean DataTrigger on #srcKey (e.g. CheckBox IsChecked / Switch IsToggled):
                            // skip hollow *Trigger flag; emitter emits live ifTrue:ifFalse: against #srcKey.
                            node.DataTriggerBoolModelKey = srcKey;
                            node.DataTriggerBoolExpected = expected.Equals("True", StringComparison.OrdinalIgnoreCase);
                            node.VisualStateSetters["Triggered"] = setters;
                            node.VisualStateSetters.TryAdd(
                                "Normal",
                                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

                            Record(project, vm, new MauiHoistedInteraction
                            {
                                Kind = "Trigger",
                                SourceType = kind,
                                SourceFile = page.XamlFilePath,
                                Line = trigger.Line,
                                ControlElement = node.ElementName,
                                ModelKey = srcKey,
                                Summary = $"DataTrigger on {bindingPath}=={expected} → live #{srcKey} boolean branch."
                            });
                        }
                        else
                        {
                            var flagKey = srcKey + "Trigger";
                            EnsureStateProperty(vm, flagKey, "false", page.XamlFilePath, trigger.Line);

                            node.VisualStateModelKey ??= flagKey;
                            node.VisualStateSetters["Triggered"] = setters;
                            // Also keep Normal empty so view can branch.
                            node.VisualStateSetters.TryAdd(
                                "Normal",
                                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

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
                    var ssEvent = MapMauiEventToTalkDSL(eventName, node.ElementName);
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
                    // Demo gallery cards emit #pushPage / drill taps; NavigateCommand is unused.
                    if (page.DemoEntries.Count > 0 &&
                        commandPath is not null &&
                        MauiNaming.CommandToMessageSymbol(MauiNaming.NormalizeCommandPath(commandPath))
                            .Equals("navigate", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var msg = commandPath is not null
                        ? ResolveOrCreateCommand(vm, commandPath, page.XamlFilePath, gesture.Line)
                        : ResolveOrCreateCommand(vm, "TappedCommand", page.XamlFilePath, gesture.Line);
                    EnsureStatusProperty(vm);
                    EnsureAnimationFeedbackCommand(
                        vm, msg, node.ElementName, type, page.XamlFilePath, gesture.Line);
                    // Keep an earlier Behavior onTap (e.g. AnimationBehavior) if already wired.
                    if (!node.HoistedEventCommands.ContainsKey("onTap"))
                        node.HoistedEventCommands["onTap"] = msg;
                    if (!node.Bindings.ContainsKey("Command"))
                        node.Bindings["Command"] = new MauiBinding(
                            commandPath ?? "TappedCommand", null, null, "{Binding TappedCommand}");
                    if (gesture.Bindings.TryGetValue("CommandParameter", out var tapParam) &&
                        tapParam.Path is "." or "" &&
                        !node.Bindings.ContainsKey("CommandParameter"))
                        node.Bindings["CommandParameter"] = tapParam;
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
            node.HoistedEventCommands["onRefresh"] = msg;
            if (node.Bindings.TryGetValue("IsRefreshing", out var refreshingBind))
            {
                var key = MauiNaming.ToCamelCase(refreshingBind.Path);
                EnsureStateProperty(vm, key, "false", page.XamlFilePath, node.Line);
            }
            else
                EnsureStateProperty(vm, "isRefreshing", "false", page.XamlFilePath, node.Line);
            Record(project, vm, new MauiHoistedInteraction
            {
                Kind = "Behavior",
                SourceType = "RefreshView.Command",
                SourceFile = page.XamlFilePath,
                Line = node.Line,
                ControlElement = node.ElementName,
                MessageSymbol = msg,
                Summary = $"RefreshView.Command → #{msg} (onRefresh: + isRefreshing:)."
            });
        }

        // Attached list behaviors (e.g. ItemTappedCommandListView.ItemTappedCommand="{Binding X}")
        // → onSelect: so each row dispatches #{ #type -> #x. #value -> item }.
        if (node.ElementName is "ListView" or "CollectionView" &&
            !node.HoistedEventCommands.ContainsKey("onSelect"))
        {
            var attached = node.Bindings.FirstOrDefault(b =>
                b.Key.Contains('.') &&
                (b.Key.EndsWith("ItemTappedCommand", StringComparison.Ordinal) ||
                 b.Key.EndsWith("ItemSelectedCommand", StringComparison.Ordinal)) &&
                !string.IsNullOrWhiteSpace(b.Value.Path));
            if (attached.Value is not null)
            {
                var msg = ResolveOrCreateCommand(vm, attached.Value.Path, page.XamlFilePath, node.Line);
                node.HoistedEventCommands["onSelect"] = msg;
                Record(project, vm, new MauiHoistedInteraction
                {
                    Kind = "Behavior",
                    SourceType = attached.Key,
                    SourceFile = page.XamlFilePath,
                    Line = node.Line,
                    ControlElement = node.ElementName,
                    MessageSymbol = msg,
                    Summary = $"{attached.Key} → onSelect: #{msg} with the tapped row as #value."
                });
            }
        }

        // MAUI SwipeItem.Command → rightItems: Button onTap: (revealed by SwipeView host).
        if (node.ElementName.Equals("SwipeItem", StringComparison.OrdinalIgnoreCase) &&
            node.Bindings.TryGetValue("Command", out var swipeCmd))
        {
            var msg = ResolveOrCreateCommand(vm, swipeCmd.Path, page.XamlFilePath, node.Line);
            node.HoistedEventCommands["onTap"] = msg;
            Record(project, vm, new MauiHoistedInteraction
            {
                Kind = "Behavior",
                SourceType = "SwipeItem.Command",
                SourceFile = page.XamlFilePath,
                Line = node.Line,
                ControlElement = node.ElementName,
                MessageSymbol = msg,
                Summary = $"SwipeItem.Command → #{msg} (SwipeView rightItems: onTap:)."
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

        // Attached property (not Entry.Behaviors child): mct:SetFocusOnEntryCompletedBehavior.NextElement.
        TryHoistSetFocusOnEntryCompleted(node, page, vm, project);
    }

    /// <summary>
    /// CommunityToolkit <c>SetFocusOnEntryCompletedBehavior.NextElement</c> →
    /// <c>focusKey:</c> / <c>nextFocusKey:</c> on TextField (Live Enter advances focus).
    /// </summary>
    private static bool TryHoistSetFocusOnEntryCompleted(
        MauiXamlNode node,
        MauiPageInfo page,
        MauiViewModelInfo vm,
        MauiProjectInfo project)
    {
        if (!TryGetNextElementRaw(node, out var nextRaw))
            return false;

        var nextXamlName = ResolveXamlReferenceName(nextRaw);
        if (string.IsNullOrWhiteSpace(nextXamlName))
            return false;

        if (!TryGetXamlName(node, out var selfName) || string.IsNullOrWhiteSpace(selfName))
            selfName = node.ElementName + node.Line;

        var selfKey = MauiNaming.ToCamelCase(selfName);
        var nextKey = MauiNaming.ToCamelCase(nextXamlName);
        node.Attributes["focusKey"] = selfKey;
        node.Attributes["nextFocusKey"] = nextKey;

        var target = FindNodeByXName(page.RootContent, nextXamlName)
            ?? FindNodeByXName(page.FlyoutContent, nextXamlName)
            ?? FindNodeByXName(page.DetailContent, nextXamlName);
        if (target is not null)
            target.Attributes["focusKey"] = nextKey;

        Record(project, vm, new MauiHoistedInteraction
        {
            Kind = "Behavior",
            SourceType = "SetFocusOnEntryCompletedBehavior",
            SourceFile = page.XamlFilePath,
            Line = node.Line,
            ControlElement = node.ElementName,
            Summary = $"SetFocusOnEntryCompleted.NextElement → focusKey: #{selfKey}; nextFocusKey: #{nextKey}."
        });
        return true;
    }

    private static bool TryGetNextElementRaw(MauiXamlNode node, out string raw)
    {
        foreach (var key in new[]
                 {
                     "SetFocusOnEntryCompletedBehavior.NextElement",
                     "NextElement"
                 })
        {
            if (node.Attributes.TryGetValue(key, out raw!) && !string.IsNullOrWhiteSpace(raw))
                return true;
        }

        foreach (var kv in node.Attributes)
        {
            if (kv.Key.Contains("SetFocusOnEntryCompleted", StringComparison.OrdinalIgnoreCase) &&
                kv.Key.EndsWith("NextElement", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(kv.Value))
            {
                raw = kv.Value;
                return true;
            }
        }

        raw = "";
        return false;
    }

    private static string? ResolveXamlReferenceName(string raw)
    {
        var fromMarkup = ExtractReferenceName(raw);
        if (!string.IsNullOrWhiteSpace(fromMarkup))
            return fromMarkup;

        var cleaned = raw.Trim().Trim('{', '}').Trim();
        if (cleaned.StartsWith("x:Reference", StringComparison.OrdinalIgnoreCase))
            return ExtractReferenceName("{" + cleaned + "}");

        if (cleaned.Length > 0 &&
            cleaned.IndexOfAny(new[] { ' ', '{', '}', '=', ',' }) < 0)
            return cleaned;

        return null;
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
        foreach (var sub in TemplateSubtrees(node))
            StripAttachmentSubtrees(sub);
    }

    private static IEnumerable<MauiXamlNode> TemplateSubtrees(MauiXamlNode node)
    {
        if (node.ItemTemplate is not null) yield return node.ItemTemplate;
        if (node.InvalidItemTemplate is not null) yield return node.InvalidItemTemplate;
        if (node.Header is not null) yield return node.Header;
        if (node.Footer is not null) yield return node.Footer;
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
            TalkDSLDefault = defaultExpr,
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
        {
            if (existing.Operations.Count == 0 ||
                existing.Operations.All(o => o is UnsupportedStatementOp))
            {
                EnsureStatusProperty(vm);
                if (!existing.Operations.OfType<SetPropertyOp>().Any(o =>
                        o.TargetKey.Equals("status", StringComparison.OrdinalIgnoreCase)))
                {
                    existing.Operations.Insert(0, new SetPropertyOp(
                        "status",
                        MauiNaming.EscapeSmalltalkString($"{msg} fired")));
                }
            }
            return existing.MessageSymbol;
        }

        EnsureStatusProperty(vm);
        var cmd = new MauiCommandInfo
        {
            CommandName = leaf.EndsWith("Command", StringComparison.OrdinalIgnoreCase) ? leaf : leaf + "Command",
            MessageSymbol = msg,
            MethodName = msg,
            SourceFile = sourceFile,
            Line = line
        };
        cmd.Operations.Add(new SetPropertyOp(
            "status",
            MauiNaming.EscapeSmalltalkString($"{msg} fired")));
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

    private static string MapMauiEventToTalkDSL(string mauiEvent, string elementName)
    {
        if (mauiEvent.Contains("Complete", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Submit", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Return", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Equals("SearchButtonPressed", StringComparison.OrdinalIgnoreCase))
            return "onSubmit";
        if (mauiEvent.Contains("Focus", StringComparison.OrdinalIgnoreCase))
            return "onFocus";
        // List ItemTapped / ItemSelected → onSelect: so the row value is passed (ItemTappedEventArgsConverter).
        if (mauiEvent.Equals("ItemTapped", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Equals("ItemSelected", StringComparison.OrdinalIgnoreCase) ||
            (mauiEvent.Contains("Select", StringComparison.OrdinalIgnoreCase) &&
             !mauiEvent.Contains("Deselect", StringComparison.OrdinalIgnoreCase)))
            return "onSelect";
        if (mauiEvent.Contains("Click", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Tap", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Press", StringComparison.OrdinalIgnoreCase))
            return "onTap";
        if (mauiEvent.Contains("Text", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Change", StringComparison.OrdinalIgnoreCase) ||
            mauiEvent.Contains("Toggle", StringComparison.OrdinalIgnoreCase))
            return "onChange";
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
