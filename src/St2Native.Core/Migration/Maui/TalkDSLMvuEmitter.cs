using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Interpreter;

namespace St2Native.Core.Migration.Maui;

public static partial class TalkDSLMvuEmitter
{
    public sealed record EmitOutput(
        string AppStSource,
        string ProjectsStSource,
        string EntryClassName,
        string ProjectManifestClassName,
        int PropertiesEmitted,
        int CommandsEmitted,
        int WidgetsMapped);

    public static EmitOutput Emit(MauiProjectInfo project)
    {
        var appSb = new StringBuilder();
        var totalProps = 0;
        var totalCmds = 0;
        var totalWidgets = 0;

        // Code-only C# reflection ContentPage (e.g. MAUI ClassHierarchy) — emit full pure MVU app
        // with pre-extracted hierarchy data instead of a blank starter stub.
        if (project.Pages.Count == 0 && project.CodeOnlyClassHierarchy is not null)
            return EmitCodeOnlyClassHierarchy(project, project.CodeOnlyClassHierarchy);

        // If no pages were discovered, synthesize a minimal stub app so the output workspace still builds.
        if (project.Pages.Count == 0)
        {
            var fallbackName = project.ProjectName.EndsWith("App", StringComparison.Ordinal)
                ? project.ProjectName
                : project.ProjectName + "App";
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning,
                project.RootDirectory,
                null,
                "Pages",
                "No MAUI ContentPage XAML files were found; emitted a starter SmalltalkMVUApp stub."));

            appSb.AppendLine($"SmalltalkMVUApp subclass: #{fallbackName}");
            appSb.AppendLine("    instanceVariableNames: ''");
            appSb.AppendLine("    classVariableNames: ''.");
            appSb.AppendLine();
            appSb.AppendLine($"{fallbackName} >> init [");
            appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
            appSb.AppendLine("    ^ #{ #title -> 'Migrated MAUI App' }");
            appSb.AppendLine("]");
            appSb.AppendLine();
            appSb.AppendLine($"{fallbackName} >> update: msg model: model [");
            appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
            appSb.AppendLine("    ^ msg match: #{");
            appSb.AppendLine("        #_ -> [ model ]");
            appSb.AppendLine("    }");
            appSb.AppendLine("]");
            appSb.AppendLine();
            appSb.AppendLine($"{fallbackName} >> view: model dispatch: dispatch [");
            appSb.AppendLine("    <protocol: 'ui-views'>");
            appSb.AppendLine("    ^ VerticalStack new");
            appSb.AppendLine("        spacing: 12;");
            appSb.AppendLine("        padding: 20;");
            appSb.AppendLine("        add: (Label new text: (model at: #title); fontSize: 22; bold; yourself);");
            appSb.AppendLine("        yourself");
            appSb.AppendLine("]");

            var manifestNameFallback = project.ProjectName + "Project";
            return new EmitOutput(
                appSb.ToString(),
                EmitProjectManifest(project.ProjectName, manifestNameFallback, fallbackName),
                fallbackName,
                manifestNameFallback,
                1, 0, 2);
        }

        string? entryClassName = null;
        for (int pIdx = 0; pIdx < project.Pages.Count; pIdx++)
        {
            var page = project.Pages[pIdx];
            if (pIdx > 0) appSb.AppendLine();

            var isEntry = !string.IsNullOrWhiteSpace(project.EntryPageName) &&
                          page.PageName.Equals(project.EntryPageName, StringComparison.OrdinalIgnoreCase);
            if (isEntry) entryClassName = page.AppClassName;

            var ctx = EmitPage(page, project, project.Diagnostics, appSb);
            totalProps += ctx.PropertiesEmitted;
            totalCmds += ctx.CommandsEmitted;
            totalWidgets += ctx.WidgetsMapped;
        }

        if (project.UsesFlyoutChrome)
        {
            appSb.AppendLine();
            appSb.AppendLine("\"Shared fallback for the migrated flyout status bar. Platform files override this selector.\"");
            appSb.AppendLine("SmalltalkObject subclass: #FlyoutChrome");
            appSb.AppendLine("    instanceVariableNames: ''");
            appSb.AppendLine("    classVariableNames: ''.");
            appSb.AppendLine();
            appSb.AppendLine("FlyoutChrome class >> applyStatusBarForRoute: route [");
            appSb.AppendLine("    <protocol: 'native-shared'>");
            appSb.AppendLine("    ^ 'status:' , route asString");
            appSb.AppendLine("]");
        }

        if (TalkDSLNavStackEmitter.TryAppendShell(project, appSb, out var shellEntry))
            entryClassName = shellEntry;
        else if (TalkDSLPushPopNavEmitter.TryAppendShell(project, appSb, out var pushPopEntry))
            entryClassName = pushPopEntry;
        else if (TalkDSLModalPageEmitter.TryAppendShell(project, appSb, out var modalEntry))
            entryClassName = modalEntry;
        else if (TalkDSLShellChromeEmitter.TryAppendShell(project, appSb, out var appShellEntry))
            entryClassName = appShellEntry;

        entryClassName ??= project.Pages[0].AppClassName;
        var manifestClassName = project.ProjectName.EndsWith("Project", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "Project";

        var projectsSt = EmitProjectManifest(project.ProjectName, manifestClassName, entryClassName);

        return new EmitOutput(
            appSb.ToString(),
            projectsSt,
            entryClassName,
            manifestClassName,
            totalProps,
            totalCmds,
            totalWidgets);
    }

    private sealed class PageEmitContext
    {
        public Dictionary<string, MauiStateProperty> PropsByClr { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, MauiStateProperty> PropsByKey { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<MauiStateProperty> OrderedProps { get; } = new();
        public Dictionary<string, MauiCommandInfo> CommandsByName { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> EditableKeys { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Property keys bound through <c>DateTimeOffsetConverter</c> (Label shows offset display).</summary>
        public HashSet<string> DateTimeOffsetKeys { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Enum name keys shown via <c>EnumToIntConverter</c> (Label shows 0-based index).</summary>
        public HashSet<string> EnumToIntKeys { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int WidgetsMapped { get; set; }
        public int PropertiesEmitted => OrderedProps.Count;
        public int CommandsEmitted => CommandsByName.Count;

        /// <summary>
        /// Page uses CommunityToolkit AppTheme (UserAppTheme toggle and/or AppThemeBinding values).
        /// </summary>
        public bool UsesAppTheme { get; set; }

        /// <summary>
        /// Page has a Switch / UserAppTheme handler that writes <c>#isDarkTheme</c>.
        /// AppThemeBinding-only pages keep the flag and skip the unused toggle branch.
        /// </summary>
        public bool HasAppThemeToggle { get; set; }

        /// <summary>Code-behind sets page <c>FlowDirection</c> from a Switch.</summary>
        public bool HasFlowDirectionToggle { get; set; }

        /// <summary>
        /// Localization Notes page: unbound Entry plus an AddButton with no Clicked handler.
        /// </summary>
        public bool HasUnboundNoteComposer { get; set; }

        /// <summary>
        /// Page hosts sample <c>EasingCard</c> widgets — emit editor drill-in model + update branches.
        /// </summary>
        public bool HasEasingGallery { get; set; }

        /// <summary>
        /// Page is the Animations <c>EasingEditorPage</c> (play / reset track chrome).
        /// </summary>
        public bool IsEasingEditorPage { get; set; }

        /// <summary>
        /// Code-behind <c>DemoInfo</c> rows for BindableLayout home galleries.
        /// </summary>
        public List<MauiDemoEntry> DemoEntries { get; } = new();
        public MauiXamlNode? RootContent { get; set; }

        public bool HasDemoGallery => DemoEntries.Count > 0;

        /// <summary>Page code-behind calls <c>FadeToAsync</c> on a named image.</summary>
        public bool HasFadeToAsyncDemo { get; set; }

        /// <summary><c>fade</c> / <c>rotate</c> / <c>scale</c> / <c>translate</c> bot-image demos.</summary>
        public string? BotAnimDemo { get; set; }

        public bool HasBotAnimDemo =>
            !string.IsNullOrWhiteSpace(BotAnimDemo) || HasFadeToAsyncDemo;

        /// <summary>BugSweeper <c>Board</c> AbsoluteLayout game widget.</summary>
        public bool HasBugBoard { get; set; }

        /// <summary>Game of Life AbsoluteLayout culture plate.</summary>
        public bool HasLifeBoard { get; set; }

        /// <summary>MAUI OnButtonClicked → #clickCount / #clickStatus label.</summary>
        public bool HasButtonClickCounter { get; set; }

        /// <summary>MAUI OnImageButtonClicked → #clickCount / #clickStatus label.</summary>
        public bool HasImageButtonClickCounter { get; set; }

        /// <summary>MAUI RadioButton CheckedChanged → #colorStatus / #fruitStatus.</summary>
        public bool HasRadioButtonChoiceLabels { get; set; }

        /// <summary>MAUI SearchBar SearchButtonPressed → #searchQuery / #searchResults.</summary>
        public bool HasSearchBarPropertySearch { get; set; }

        /// <summary>MAUI Slider x:Reference Value → #value / label StringFormat.</summary>
        public bool HasSliderValueLabel { get; set; }

        /// <summary>MAUI Stepper x:Reference Value → #value / label StringFormat.</summary>
        public bool HasStepperValueLabel { get; set; }

        /// <summary>MAUI Switch DataTrigger IsToggled → #isToggled / True|False label.</summary>
        public bool HasSwitchIsToggledLabel { get; set; }

        /// <summary>MAUI ActivityIndicator IsRunning ← runningSwitch.IsToggled → #isRunning.</summary>
        public bool HasActivityIndicatorRunningSwitch { get; set; }

        /// <summary>MAUI ProgressBarDemo timer advances #progress; label StringFormat P0.</summary>
        public bool HasProgressBarTimerDemo { get; set; }

        /// <summary>MAUI IndicatorView + CarouselView Position dots (#indicatorIndex).</summary>
        public bool HasIndicatorCarouselDemo { get; set; }

        /// <summary>CarouselView ItemsSource key that IndicatorView dots follow.</summary>
        public string IndicatorItemsKey { get; set; } = "animals";

        /// <summary>MAUI IndicatorView.MaximumVisible (ControlGallery demo uses 12).</summary>
        public int IndicatorMaximumVisible { get; set; } = 12;

        public string IndicatorIdleColor { get; set; } = "#C4B5FD";
        public string IndicatorSelectedColor { get; set; } = "#512BD4";
        public int IndicatorDotSize { get; set; } = 12;
        public string? IndicatorDotsMargin { get; set; }
        public bool IndicatorItemsHaveName { get; set; } = true;

        /// <summary>FlyoutPage hosts another migrated page as Detail / Flyout.</summary>
        public string? HostedDetailAppClassName { get; set; }
        public string? HostedFlyoutAppClassName { get; set; }

        /// <summary>MAUI RefreshView pull-to-refresh + FlexLayout item cards.</summary>
        public bool HasRefreshViewDemo { get; set; }

        /// <summary>MAUI SwipeView RightItems Delete + animal/list rows.</summary>
        public bool HasSwipeViewDemo { get; set; }
        public bool HasVideoStatus { get; set; }
        public bool HasVideoPosition { get; set; }
        public bool HasVideoTransport { get; set; }
        public bool HasMediaPick { get; set; }
        /// <summary>"targetKey|rowField" — a row tap copies the row's video source into the model key the Video reads.</summary>
        public string? VideoSelect { get; set; }
        /// <summary>Clicked handler → transport kind (toggle / play / pause / stop) from MauiVideoHoister.</summary>
        public List<(string Handler, string Kind)> VideoCommands { get; } = new();

        /// <summary>MAUI FlyoutPage + NamedColor list → detail swatch / RGB / HSL.</summary>
        public bool HasNamedColorFlyoutDemo { get; set; }

        /// <summary>MAUI TabbedPage + NamedColor ItemsSource → bottom tabs + swatch / RGB / HSL.</summary>
        public bool HasNamedColorTabbedDemo { get; set; }

        public string ClassName { get; set; } = "";
        public MauiStyleCatalog? StyleCatalog { get; set; }
        public string CodeBehindText { get; set; } = "";
        public string ViewModelText { get; set; } = "";
        public bool HasNamedSliderSource { get; set; }
        public string NamedSliderDefault { get; set; } = "0";
        public bool HasReverseOpacityBinding { get; set; }
        public bool HasDateTimeStaticBinding { get; set; }
        public bool HasPiStaticBinding { get; set; }
        public string? CollectionSelectMessage { get; set; }
        public string? CollectionPushPageKey { get; set; }
        public List<string> CollectionCopyKeys { get; } = new();
        public bool HasSelectedItemColorPreview { get; set; }

        /// <summary>Page is hosted by a PushModalAsync shell (<c>#pushModal</c>).</summary>
        public bool UsesModalNavigation { get; set; }

        /// <summary>Project uses Navigation.PushAsync; gallery cards push a stack page.</summary>
        public bool UsesPushPopNavigation { get; set; }

        /// <summary>Page chrome is a HeaderFooterPage ControlTemplate.</summary>
        public bool UsesHeaderFooterChrome { get; set; }

        /// <summary>Footer label text follows <c>#originalTemplate</c>.</summary>
        public bool RewritesThemeLabel { get; set; }

        public List<string> ExtraMethods { get; } = new();
        public MauiViewModelInfo? ViewModel { get; init; }

        public int TemplatedListCount { get; set; }

        public MauiStateProperty EnsureProperty(string clrName, bool isCollection = false, bool isBoolean = false)
        {
            if (PropsByClr.TryGetValue(clrName, out var existing))
                return existing;

            var key = MauiNaming.ToCamelCase(clrName);
            if (PropsByKey.TryGetValue(key, out var existingKey))
                return existingKey;

            var synthesized = new MauiStateProperty
            {
                ClrName = clrName,
                Key = key,
                TypeName = isCollection ? "ObservableCollection<string>" : (isBoolean ? "bool" : "string"),
                IsCollection = isCollection,
                TalkDSLDefault = isCollection ? "#( )" : (isBoolean ? "false" : "''")
            };
            PropsByClr[clrName] = synthesized;
            PropsByKey[key] = synthesized;
            OrderedProps.Add(synthesized);
            return synthesized;
        }
    }

    private static PageEmitContext EmitPage(
        MauiPageInfo page,
        MauiProjectInfo project,
        List<MauiMigrationDiagnostic> diagnostics,
        StringBuilder sb)
    {
        var ctx = new PageEmitContext
        {
            ClassName = page.AppClassName,
            UsesModalNavigation = project.UsesModalNavigation,
            UsesPushPopNavigation = project.UsesPushPopNavigation,
            UsesHeaderFooterChrome = page.UsesHeaderFooterChrome,
            RewritesThemeLabel = page.RewritesThemeLabel,
            RootContent = page.RootContent,
            StyleCatalog = project.StyleCatalog,
            CodeBehindText = ReadPageCodeBehind(page),
            ViewModelText = page.ViewModel is { FilePath: { Length: > 0 } vmPath } && File.Exists(vmPath)
                ? File.ReadAllText(vmPath)
                : "",
            ViewModel = page.ViewModel
        };

        if (page.ViewModel is { } vm)
        {
            foreach (var prop in vm.Properties)
            {
                if (!ctx.PropsByKey.ContainsKey(prop.Key))
                {
                    ctx.PropsByClr[prop.ClrName] = prop;
                    ctx.PropsByKey[prop.Key] = prop;
                    ctx.OrderedProps.Add(prop);
                }
            }

            foreach (var cmd in vm.Commands)
            {
                ctx.CommandsByName[cmd.CommandName] = cmd;
            }
        }

        // Detect IndicatorView before CollectXamlBindings so CarouselView skips the hollow
        // #selectCarouselItem command (Indicator owns Position → #indicatorIndex).
        ctx.HasIndicatorCarouselDemo = page.HasIndicatorCarouselDemo ||
                                       TreeHasIndicatorCarouselDemo(page.RootContent) ||
                                       TreeHasIndicatorCarouselDemo(page.FlyoutContent) ||
                                       TreeHasIndicatorCarouselDemo(page.DetailContent);
        if (ctx.HasIndicatorCarouselDemo)
        {
            CaptureIndicatorCarouselBinding(page, ctx);
            EnsureIndicatorCarouselDemoModel(ctx);
        }
        if (page.IsFlyoutPage)
        {
            ctx.HostedDetailAppClassName = HostedAppClassName(project, page.DetailHostPageName);
            ctx.HostedFlyoutAppClassName = HostedAppClassName(project, page.FlyoutHostPageName);
        }
        ctx.HasRefreshViewDemo = page.RootContent is not null && TreeHasRefreshViewDemo(page.RootContent);
        if (ctx.HasRefreshViewDemo)
            EnsureRefreshViewDemoModel(ctx);
        ctx.HasSwipeViewDemo = page.RootContent is not null && TreeHasSwipeViewDemo(page.RootContent);
        if (ctx.HasSwipeViewDemo)
            EnsureSwipeViewDemoModel(ctx);
        ScanVideoTransport(page.RootContent, ctx);
        ScanVideoTransport(page.FlyoutContent, ctx);
        ScanVideoTransport(page.DetailContent, ctx);

        // Gallery cards own navigation (#pushPage / drill). Collect that before Command
        // bindings so NavigateCommand does not leave a hollow #navigate / #status stub.
        foreach (var demo in page.DemoEntries)
            ctx.DemoEntries.Add(demo);

        // Pre-scan XAML bindings to capture two-way Entry/Editor bindings & any unbound properties.
        if (page.RootContent is not null)
            CollectXamlBindings(page.RootContent, ctx);
        if (page.FlyoutContent is not null)
            CollectXamlBindings(page.FlyoutContent, ctx);
        if (page.DetailContent is not null)
            CollectXamlBindings(page.DetailContent, ctx);
        ApplyNamedColorSelectorSeeds(page, ctx);
        DetectDataBindingPage(page, project, ctx);

        ExpandNestedObjectOps(page, ctx, project);

        ctx.UsesAppTheme = page.UsesUserAppTheme
            || TreeHasAppThemeMarkup(page.RootContent)
            || TreeHasAppThemeMarkup(page.FlyoutContent)
            || TreeHasAppThemeMarkup(page.DetailContent);
        ctx.HasAppThemeToggle = ctx.UsesAppTheme && (
            page.UsesUserAppTheme
            || TreeContainsElement(page.RootContent, "Switch")
            || TreeContainsElement(page.FlyoutContent, "Switch")
            || TreeContainsElement(page.DetailContent, "Switch"));

        ctx.HasEasingGallery = TreeContainsElement(page.RootContent, "EasingCard");
        ctx.IsEasingEditorPage =
            page.PageName.Contains("EasingEditor", StringComparison.OrdinalIgnoreCase)
            || page.AppClassName.Contains("EasingEditor", StringComparison.OrdinalIgnoreCase)
            || page.XamlFilePath.Contains("EasingEditor", StringComparison.OrdinalIgnoreCase);
        if (ctx.HasEasingGallery || ctx.IsEasingEditorPage)
            EnsureEasingGalleryModel(ctx);

        if (TreeContainsElement(page.RootContent, "Board"))
            EnsureBugBoardModel(ctx);

        if (TreeContainsGameOfLifeAbsoluteLayout(page.RootContent) ||
            page.XamlFilePath.Contains("GameOfLife", StringComparison.OrdinalIgnoreCase) ||
            page.AppClassName.Contains("GameOfLife", StringComparison.OrdinalIgnoreCase))
            EnsureLifeBoardModel(ctx);

        if (ctx.HasDemoGallery && !ctx.UsesPushPopNavigation)
            EnsureDemoGalleryModel(ctx);
        if (ctx.HasDemoGallery && ctx.UsesPushPopNavigation)
            SeedPushPopDemoGallery(ctx);
        if (ctx.UsesHeaderFooterChrome)
        {
            var original = ctx.EnsureProperty("OriginalTemplate", isBoolean: true);
            original.TalkDSLDefault = "true";
        }

        ctx.HasFadeToAsyncDemo = page.HasFadeToAsyncDemo;
        ctx.BotAnimDemo = page.BotAnimDemo
            ?? (page.HasFadeToAsyncDemo ? "fade" : null);
        if (ctx.HasBotAnimDemo)
            EnsureBotAnimDemoModel(ctx);

        ctx.HasButtonClickCounter = page.HasButtonClickCounter ||
                                    TreeHasButtonClickCounter(page.RootContent);
        if (ctx.HasButtonClickCounter)
            EnsureButtonClickCounterModel(ctx);
        ctx.HasImageButtonClickCounter = page.HasImageButtonClickCounter ||
                                         TreeHasImageButtonClickCounter(page.RootContent);
        if (ctx.HasImageButtonClickCounter)
            EnsureImageButtonClickCounterModel(ctx);
        ctx.HasRadioButtonChoiceLabels = page.HasRadioButtonChoiceLabels ||
                                         TreeHasRadioButtonChoiceLabels(page.RootContent);
        if (ctx.HasRadioButtonChoiceLabels)
            EnsureRadioButtonChoiceLabelsModel(ctx);
        ctx.HasSearchBarPropertySearch = page.HasSearchBarPropertySearch ||
                                         TreeHasSearchBarPropertySearch(page.RootContent);
        if (ctx.HasSearchBarPropertySearch)
            EnsureSearchBarPropertySearchModel(ctx);
        ctx.HasSliderValueLabel = page.HasSliderValueLabel ||
                                  TreeHasSliderValueLabel(page.RootContent);
        ctx.HasStepperValueLabel = page.HasStepperValueLabel ||
                                   TreeHasStepperValueLabel(page.RootContent);
        if (ctx.HasSliderValueLabel || ctx.HasStepperValueLabel)
            EnsureSliderValueLabelModel(ctx);
        ctx.HasSwitchIsToggledLabel = page.HasSwitchIsToggledLabel ||
                                      TreeHasSwitchIsToggledLabel(page.RootContent);
        if (ctx.HasSwitchIsToggledLabel)
            EnsureSwitchIsToggledLabelModel(ctx);
        ctx.HasActivityIndicatorRunningSwitch = page.HasActivityIndicatorRunningSwitch ||
                                                TreeHasActivityIndicatorRunningSwitch(page.RootContent);
        if (ctx.HasActivityIndicatorRunningSwitch)
            EnsureActivityIndicatorRunningSwitchModel(ctx);
        ctx.HasProgressBarTimerDemo = page.HasProgressBarTimerDemo ||
                                      TreeHasProgressBarTimerDemo(page.RootContent);
        if (ctx.HasProgressBarTimerDemo)
            EnsureProgressBarTimerDemoModel(ctx);

        if (ctx.CodeBehindText.Contains("FlowDirection.RightToLeft", StringComparison.Ordinal))
        {
            ctx.HasFlowDirectionToggle = true;
            var rtl = ctx.EnsureProperty("RtlFlow", isBoolean: true);
            rtl.TalkDSLDefault = "false";
            ctx.EditableKeys.Add(rtl.Key);
        }

        if (TreeHasAddNoteButton(page.RootContent) && TreeHasUnboundEntry(page.RootContent))
        {
            ctx.HasUnboundNoteComposer = true;
            var noteText = ctx.EnsureProperty("NoteText");
            noteText.TalkDSLDefault = "''";
            ctx.EditableKeys.Add(noteText.Key);
            var notes = ctx.EnsureProperty("Notes", isCollection: true);
            notes.TalkDSLDefault = "#( )";
        }

        if (ctx.UsesAppTheme)
        {
            ctx.EnsureProperty("IsDarkTheme", isBoolean: true);
            if (ctx.HasAppThemeToggle)
            {
                var status = ctx.EnsureProperty("Status");
                if (string.IsNullOrWhiteSpace(status.TalkDSLDefault) || status.TalkDSLDefault == "''")
                    status.TalkDSLDefault = "'Light theme'";
            }
        }

        if (page.IsFlyoutPage)
        {
            ctx.EnsureProperty("IsFlyoutOpen", isBoolean: true);
            EnsureFlyoutCommand(ctx, "CloseFlyoutCommand", "closeFlyout", new SetPropertyOp("isFlyoutOpen", "false"));
            EnsureFlyoutCommand(ctx, "ToggleFlyoutCommand", "toggleFlyout", new ToggleBoolOp("isFlyoutOpen"));
            // ListView menu rows dispatch #selectMenuItem with the row string (see ListView onSelect:).
            if (!ctx.CommandsByName.ContainsKey("SelectMenuItemCommand"))
            {
                var selectOps = new List<MauiActionOp>();
                if (ctx.PropsByKey.ContainsKey("route"))
                    selectOps.Add(new SetPropertyOp("route", "(msg at: #value)"));
                // Mirror chrome calls used by Select* commands when present.
                if (ctx.CommandsByName.Values.Any(c => c.Operations.OfType<NativeChromeOp>().Any()))
                    selectOps.Add(new NativeChromeOp("(msg at: #value)"));
                selectOps.Add(new SetPropertyOp("isFlyoutOpen", "false"));
                EnsureFlyoutCommand(ctx, "SelectMenuItemCommand", "selectMenuItem", selectOps.ToArray());
            }

            if (IsNamedColorFlyoutDemo(page))
            {
                ctx.HasNamedColorFlyoutDemo = true;
                EnsureNamedColorFlyoutDemo(ctx);
            }
        }

        if (IsNamedColorTabbedDemo(page))
        {
            ctx.HasNamedColorTabbedDemo = true;
            EnsureNamedColorTabbedDemo(ctx);
        }

        PrepareTemplatedListSeeds(page, ctx);
        EnsureMicrochartGaugeModel(page, ctx);

        var cls = page.AppClassName;
        sb.AppendLine($"\"Migrated from MAUI {Path.GetFileName(page.XamlFilePath)}" +
                      (page.ViewModel is not null ? $" + {page.ViewModel.ClassName}" : "") + "\"");
        sb.AppendLine($"SmalltalkMVUApp subclass: #{cls}");
        sb.AppendLine("    instanceVariableNames: ''");
        sb.AppendLine("    classVariableNames: ''.");
        sb.AppendLine();

        // 1. init
        if (ctx.HasNamedColorFlyoutDemo)
            EmitNamedColorFlyoutInit(cls, sb);
        else if (ctx.HasNamedColorTabbedDemo)
            EmitNamedColorTabbedInit(cls, sb);
        else
            EmitInit(cls, ctx, sb);
        sb.AppendLine();

        // 2. update:model:
        EmitUpdate(cls, ctx, sb);
        sb.AppendLine();

        // 3. view:dispatch:
        EmitView(cls, page, ctx, diagnostics, sb, project);

        foreach (var helper in ctx.ViewModel?.HelperMethods ?? new List<string>())
            ctx.ExtraMethods.Add(helper.Replace("{cls}", cls, StringComparison.Ordinal));
        foreach (var method in ctx.ExtraMethods)
        {
            sb.AppendLine();
            sb.AppendLine(method);
        }

        if (ctx.HasDemoGallery && !ctx.UsesPushPopNavigation)
            EmitDemoGalleryHelpers(cls, ctx, sb);

        foreach (var prop in ctx.OrderedProps)
            page.ShellSeedDefaults[prop.Key] = prop.TalkDSLDefault;

        return ctx;
    }

    private static void EnsureFlyoutCommand(PageEmitContext ctx, string commandName, string message, params MauiActionOp[] ops)
    {
        if (ctx.CommandsByName.ContainsKey(commandName))
            return;
        var cmd = new MauiCommandInfo
        {
            CommandName = commandName,
            MessageSymbol = message,
            MethodName = message
        };
        foreach (var op in ops)
            cmd.Operations.Add(op);
        ctx.CommandsByName[commandName] = cmd;
    }

    private static void CollectXamlBindings(MauiXamlNode node, PageEmitContext ctx)
    {
        var el = node.ElementName;
        if (el is "ListView" or "CollectionView" &&
            !node.HoistedEventCommands.ContainsKey("onSelect") &&
            !node.Attributes.ContainsKey("SelectionChanged") &&
            !node.Attributes.ContainsKey("ssVideoSelect"))
            TwoWaySelectedItemMessage(node, ctx);
        if (el is "Entry" or "Editor")
        {
            if (node.Bindings.TryGetValue("Text", out var tb) && tb.Path != ".")
            {
                var prop = ctx.EnsureProperty(tb.Path);
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "Switch")
        {
            if (node.Bindings.TryGetValue("IsToggled", out var tb) && tb.Path != ".")
            {
                var prop = ctx.EnsureProperty(tb.Path, isBoolean: true);
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "Slider" or "Stepper")
        {
            if (node.Bindings.TryGetValue("Value", out var valueBinding) && valueBinding.Path != ".")
            {
                var prop = ctx.EnsureProperty(valueBinding.Path);
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "ProgressBar")
        {
            if (node.Bindings.TryGetValue("Progress", out var progressBinding) && progressBinding.Path != ".")
                ctx.EnsureProperty(progressBinding.Path);
        }
        else if (el is "CheckBox" or "RadioButton")
        {
            if (node.Bindings.TryGetValue("IsChecked", out var isCheckedBinding) && isCheckedBinding.Path != ".")
            {
                var prop = ctx.EnsureProperty(isCheckedBinding.Path, isBoolean: true);
                ctx.EditableKeys.Add(prop.Key);
            }
            else if (el is "CheckBox")
            {
                // Unbound CheckBox (e.g. x:Name only) — keep checked state in MVU.
                var prop = ctx.EnsureProperty("IsChecked", isBoolean: true);
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "SearchBar")
        {
            if (node.Bindings.TryGetValue("Text", out var searchText) && searchText.Path != ".")
            {
                var prop = ctx.EnsureProperty(searchText.Path);
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "DatePicker")
        {
            if (node.Bindings.TryGetValue("Date", out var dateBind) && dateBind.Path != ".")
            {
                var prop = ctx.EnsureProperty(dateBind.Path);
                prop.TalkDSLDefault = "'' todayDateString";
                ctx.EditableKeys.Add(prop.Key);
                if ((dateBind.RawExpression ?? "").Contains("DateTimeOffsetConverter", StringComparison.OrdinalIgnoreCase))
                    ctx.DateTimeOffsetKeys.Add(prop.Key);
            }
            else
            {
                var prop = ctx.EnsureProperty("SelectedDate");
                prop.TalkDSLDefault = "'' todayDateString";
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "DateRangePicker")
        {
            var (startName, endName) = DateRangePropertyNames(ctx);
            foreach (var name in new[] { startName, endName })
            {
                var prop = ctx.EnsureProperty(name);
                prop.TalkDSLDefault = "'' todayDateString";
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "TimePicker")
        {
            if (node.Bindings.TryGetValue("Time", out var timeBind) && timeBind.Path != ".")
            {
                var prop = ctx.EnsureProperty(timeBind.Path);
                prop.TalkDSLDefault = "'12:00:00 AM'";
                ctx.EditableKeys.Add(prop.Key);
            }
            else
            {
                var prop = ctx.EnsureProperty("SelectedTime");
                prop.TalkDSLDefault = "'12:00:00 AM'";
                ctx.EditableKeys.Add(prop.Key);
            }
        }
        else if (el is "CollectionView" or "ListView" or "CarouselView" or "Picker")
        {
            if (el is "Picker")
            {
                SeedPickerBindings(node, ctx);
            }
            else if (IsIndexToArrayItemList(node))
            {
                var arrayProp = ctx.EnsureProperty("StringArray", isCollection: true);
                arrayProp.TalkDSLDefault =
                    "#( 'Value 0' 'Value 1' 'Value 2' 'Value 3' 'Value 4' 'Value 5' 'Value 6' 'Value 7' )";
                var indexPath = node.Bindings.TryGetValue("SelectedItem", out var idxSel) && idxSel.Path != "."
                    ? idxSel.Path
                    : "SelectedIndex";
                var indexProp = ctx.EnsureProperty(indexPath);
                indexProp.TalkDSLDefault = "0";
                EnsureFlyoutCommand(
                    ctx,
                    "SetSelectedIndexCommand",
                    "setSelectedIndex",
                    new SetPropertyOp(indexProp.Key, "(msg at: #value) asNumber"));
                EnsureFlyoutCommand(
                    ctx,
                    "SelectArrayItemCommand",
                    "selectArrayItem",
                    new SetPropertyOp(
                        indexProp.Key,
                        $"((msg at: #value) asString arrayItemIndexIn: (model at: #{arrayProp.Key}))"));
            }
            else if (node.Bindings.TryGetValue("ItemsSource", out var ib) && ib.Path != ".")
            {
                var rawItems = ib.RawExpression ?? "";
                if (rawItems.Contains("StringToListConverter", StringComparison.OrdinalIgnoreCase))
                {
                    // String binding split into list rows — keep as string property.
                    var labelProp = ctx.EnsureProperty(ib.Path, isCollection: false);
                    if (string.IsNullOrWhiteSpace(labelProp.TalkDSLDefault) ||
                        labelProp.TalkDSLDefault == "''" ||
                        labelProp.TalkDSLDefault == "#( )")
                        labelProp.TalkDSLDefault =
                            MauiNaming.EscapeSmalltalkString("Item 1,Item 2,Item 3");
                }
                else
                {
                    ctx.EnsureProperty(ib.Path, isCollection: true);
                }
            }

            if (el is "CarouselView")
            {
                ctx.EnsureProperty("SelectedItem");
                if (!ctx.PropsByKey.ContainsKey("status"))
                    ctx.EnsureProperty("Status");
                // IndicatorView demo owns a richer #selectCarouselItem (updates #indicatorIndex).
                if (!ctx.HasIndicatorCarouselDemo)
                {
                    EnsureFlyoutCommand(
                        ctx,
                        "SelectCarouselItemCommand",
                        "selectCarouselItem",
                        new SetPropertyOp("selectedItem", "(msg at: #value) asString"),
                        new SetPropertyOp("status", "('Selected ' , (msg at: #value) asString)"));
                }
            }
        }
        else if (el is "Image")
        {
            if (node.Bindings.TryGetValue("Source", out var imgSrc) && imgSrc.Path != ".")
            {
                var prop = ctx.EnsureProperty(imgSrc.Path);
                // Seed before EmitInit — ImageResourceConverter leaf assets (XCT.png / MCT.png).
                if ((imgSrc.RawExpression ?? "").Contains("ImageResourceConverter", StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''"))
                {
                    prop.TalkDSLDefault = GuessImageResourceDefault(prop.Key, prop.ClrName);
                }
            }
        }
        else if (node.Bindings.TryGetValue("Text", out var lb) && lb.Path != ".")
        {
            ctx.EnsureProperty(lb.Path);
        }
        else if (el.Equals("BoxView", StringComparison.OrdinalIgnoreCase) &&
                 node.Bindings.TryGetValue("Color", out var boxColor) &&
                 boxColor.Path != ".")
        {
            ctx.EnsureProperty(boxColor.Path);
        }

        if (node.Bindings.TryGetValue("IsVisible", out var visBind) && visBind.Path != ".")
            ctx.EnsureProperty(visBind.Path);

        if (node.Bindings.TryGetValue("Command", out var cb) && cb.Path != ".")
        {
            if (!TryResolveExistingCommand(ctx, cb.Path, out _))
            {
                var msg = MauiNaming.CommandToMessageSymbol(cb.Path);
                // Demo gallery cards already dispatch #pushPage / drill; a #navigate stub is unused.
                if (!(ctx.HasDemoGallery && msg.Equals("navigate", StringComparison.OrdinalIgnoreCase)))
                {
                    var stub = new MauiCommandInfo
                    {
                        CommandName = cb.Path,
                        MessageSymbol = msg,
                        MethodName = cb.Path
                    };
                    // Silent empty arms feel broken in Live; surface a status write.
                    if (!ctx.PropsByKey.ContainsKey("status"))
                        ctx.EnsureProperty("Status");
                    stub.Operations.Add(new SetPropertyOp(
                        "status",
                        MauiNaming.EscapeSmalltalkString($"{msg} fired")));
                    ctx.CommandsByName[cb.Path] = stub;
                }
            }
        }

        foreach (var child in node.Children)
            CollectXamlBindings(child, ctx);
    }

    private static void EmitInit(string cls, PageEmitContext ctx, StringBuilder sb)
    {
        sb.AppendLine($"{cls} >> init [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        if (ctx.OrderedProps.Count == 0)
        {
            sb.AppendLine("    ^ #{ }");
        }
        else
        {
            var initCmd = ctx.ViewModel?.InitCmdExpr;
            sb.AppendLine(initCmd is null ? "    ^ #{" : "    ^ (#{");
            for (int i = 0; i < ctx.OrderedProps.Count; i++)
            {
                var prop = ctx.OrderedProps[i];
                var sep = i < ctx.OrderedProps.Count - 1 ? "." : "";
                sb.AppendLine($"        #{prop.Key} -> {prop.TalkDSLDefault}{sep}");
            }
            sb.AppendLine(initCmd is null ? "    }" : $"    }}) withCmd: {initCmd}");
        }
        sb.AppendLine("]");
    }

    private static void EmitUpdate(string cls, PageEmitContext ctx, StringBuilder sb)
    {
        sb.AppendLine($"{cls} >> update: msg model: model [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    | rawType msgType |");
        sb.AppendLine("    rawType := msg at: #type.");
        sb.AppendLine("    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].");
        sb.AppendLine("    ^ msgType match: #{");

        var emittedBranches = new HashSet<string>(StringComparer.Ordinal);

        // Two-way Entry/Editor setters: #set<Prop> -> [ model at: #<key> putImmutable: (msg at: #value) ]
        foreach (var key in ctx.EditableKeys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var setterSym = "set" + char.ToUpperInvariant(key[0]) + (key.Length > 1 ? key[1..] : "");
            if (emittedBranches.Add(setterSym))
            {
                sb.AppendLine($"        #{setterSym} -> [");
                if (TryBuildNamedColorSelectorSetter(ctx, key, out var colorBody))
                {
                    foreach (var line in colorBody.Split('\n'))
                        sb.AppendLine($"            {line}");
                }
                else
                    sb.AppendLine($"            model at: #{key} putImmutable: (msg at: #value)");
                sb.AppendLine("        ].");
            }
        }

        // Command branches + any follow-up async completion branches.
        var asyncFollowUpBranches = new List<(string Symbol, string Body)>();

        foreach (var cmd in ctx.CommandsByName.Values)
        {
            // LifeBoard owns Run/Clear/About/lifeStopped — skip hollow Clicked stubs.
            if (ctx.HasLifeBoard && IsLifeBoardOwnedMessage(cmd.MessageSymbol))
                continue;
            // Gallery cards dispatch #pushPage; drop a leftover hollow NavigateCommand stub.
            if (ctx.HasDemoGallery &&
                cmd.MessageSymbol.Equals("navigate", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!emittedBranches.Add(cmd.MessageSymbol))
                continue;

            var body = BuildCommandBranchBody(cmd.Operations, asyncFollowUpBranches);
            sb.AppendLine($"        #{cmd.MessageSymbol} -> [");
            foreach (var line in body.Split('\n'))
                sb.AppendLine($"            {line}");
            sb.AppendLine("        ].");
        }

        foreach (var (sym, body) in asyncFollowUpBranches)
        {
            if (!emittedBranches.Add(sym))
                continue;
            sb.AppendLine($"        #{sym} -> [");
            foreach (var line in body.Split('\n'))
                sb.AppendLine($"            {line}");
            sb.AppendLine("        ].");
        }

        if (ctx.HasAppThemeToggle && ctx.HasVideoStatus && emittedBranches.Add("switch_Toggled"))
        {
            sb.AppendLine("        #switch_Toggled -> [");
            sb.AppendLine("            model at: #isDarkTheme putImmutable: ((msg at: #value) == true)");
            sb.AppendLine("        ].");
        }
        if (ctx.HasAppThemeToggle && emittedBranches.Add("switch_Toggled"))
        {
            sb.AppendLine("        #switch_Toggled -> [");
            sb.AppendLine("            | next dark |");
            sb.AppendLine("            dark := (msg at: #value) == true.");
            sb.AppendLine("            next := model at: #isDarkTheme putImmutable: dark.");
            sb.AppendLine("            next at: #status putImmutable: (dark ifTrue: [ 'Dark theme' ] ifFalse: [ 'Light theme' ])");
            sb.AppendLine("        ].");
        }

        if (ctx.HasEasingGallery || ctx.IsEasingEditorPage)
            EmitEasingGalleryUpdateBranches(sb, emittedBranches, includeOpenClose: ctx.HasEasingGallery);

        if (ctx.HasDemoGallery && !ctx.UsesPushPopNavigation)
            EmitDemoGalleryUpdateBranches(sb, emittedBranches);
        if (ctx.HasDemoGallery && ctx.UsesPushPopNavigation)
        {
            EmitPushPopDemoGalleryUpdateBranches(sb, emittedBranches);
            // Branches call self applyDemoFilter: — define it even when the view binds neither
            // filterOptions nor groups (native emitters cannot compile an undefined self send).
            EnsurePushPopDemoGalleryMethods(ctx);
        }
        if (ctx.UsesHeaderFooterChrome && emittedBranches.Add("changeTheme"))
        {
            sb.AppendLine("        #changeTheme -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #originalTemplate putImmutable: (((model at: #originalTemplate) == true) ifTrue: [ false ] ifFalse: [ true ]).");
            sb.AppendLine("            next at: #status putImmutable: 'Theme'");
            sb.AppendLine("        ].");
        }

        if (ctx.HasBotAnimDemo)
            EmitBotAnimDemoUpdateBranches(ctx, sb, emittedBranches);

        if (ctx.HasBugBoard)
            EmitBugBoardUpdateBranches(sb, emittedBranches);

        if (ctx.HasLifeBoard)
            EmitLifeBoardUpdateBranches(sb, emittedBranches);

        if (ctx.HasButtonClickCounter)
            EmitButtonClickCounterUpdateBranches(sb, emittedBranches);

        if (ctx.HasImageButtonClickCounter)
            EmitImageButtonClickCounterUpdateBranches(sb, emittedBranches);

        if (ctx.HasRadioButtonChoiceLabels)
            EmitRadioButtonChoiceLabelsUpdateBranches(sb, emittedBranches);

        if (ctx.HasSearchBarPropertySearch)
            EmitSearchBarPropertySearchUpdateBranches(sb, emittedBranches);

        if (ctx.HasSliderValueLabel || ctx.HasStepperValueLabel)
            EmitSliderValueLabelUpdateBranches(sb, emittedBranches);

        if (ctx.HasSwitchIsToggledLabel)
            EmitSwitchIsToggledLabelUpdateBranches(sb, emittedBranches);

        if (ctx.HasActivityIndicatorRunningSwitch)
            EmitActivityIndicatorRunningSwitchUpdateBranches(sb, emittedBranches);

        if (ctx.HasUnboundNoteComposer && emittedBranches.Add("addNote"))
        {
            sb.AppendLine("        #addNote -> [");
            sb.AppendLine("            | text notes next |");
            sb.AppendLine("            text := ((model at: #noteText) asString) trim.");
            sb.AppendLine("            (text isEmpty)");
            sb.AppendLine("                ifTrue: [ model ]");
            sb.AppendLine("                ifFalse: [");
            sb.AppendLine("                    notes := model at: #notes.");
            sb.AppendLine("                    (notes == nil) ifTrue: [ notes := #( ) ].");
            sb.AppendLine("                    next := model at: #notes putImmutable: (notes addImmutable: text).");
            sb.AppendLine("                    next at: #noteText putImmutable: ''");
            sb.AppendLine("                ]");
            sb.AppendLine("        ].");
        }

        if (ctx.HasProgressBarTimerDemo)
            EmitProgressBarTimerDemoUpdateBranches(sb, emittedBranches);

        if (ctx.HasIndicatorCarouselDemo)
            EmitIndicatorCarouselDemoUpdateBranches(sb, ctx, emittedBranches);

        if (ctx.HasRefreshViewDemo)
            EmitRefreshViewDemoUpdateBranches(sb, emittedBranches);
        if (ctx.HasSwipeViewDemo)
            EmitSwipeViewDemoUpdateBranches(sb, emittedBranches);

        if (ctx.HasNamedColorFlyoutDemo)
            EmitNamedColorFlyoutUpdateBranches(sb, emittedBranches);
        if (ctx.HasNamedColorTabbedDemo)
            EmitNamedColorTabbedUpdateBranches(sb, emittedBranches);

        EmitCollectionSelectUpdateBranch(ctx, sb, emittedBranches);

        if (ctx.HasVideoStatus || ctx.HasVideoPosition || ctx.HasVideoTransport)
            EmitVideoTransportUpdateBranches(cls, ctx, sb, emittedBranches);
        if (ctx.HasMediaPick && emittedBranches.Add("mediaPicked"))
        {
            sb.AppendLine("        #mediaPicked -> [");
            sb.AppendLine("            model at: #source putImmutable: (msg at: #value)");
            sb.AppendLine("        ].");
        }

        sb.AppendLine("        #_ -> [ " + FlyoutHostedUpdateFallback(ctx) + " ]");
        sb.AppendLine("    }");
        sb.AppendLine("]");

        if (ctx.HasProgressBarTimerDemo)
            EmitProgressBarTimerDemoSubscriptions(cls, sb);

        if (ctx.HasIndicatorCarouselDemo)
            EmitIndicatorCarouselDemoExtraMethods(cls, ctx);

        if (ctx.HasRefreshViewDemo)
            EmitRefreshViewDemoExtraMethods(cls, ctx);
        if (ctx.HasSwipeViewDemo)
            EmitSwipeViewDemoExtraMethods(cls, ctx);
    }

    /// <summary>
    /// HOST_PARITY: VideoTransport — Video reports Status / Position / Duration; code-behind transport handlers
    /// (classified by MauiVideoHoister) set #playState; PositionSlider drags set #seekTo.
    /// </summary>
    private static void EmitVideoTransportUpdateBranches(
        string cls,
        PageEmitContext ctx,
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        void Branch(string sym, params string[] body)
        {
            if (!emittedBranches.Add(sym)) return;
            sb.AppendLine($"        #{sym} -> [");
            foreach (var line in body) sb.AppendLine($"            {line}");
            sb.AppendLine("        ].");
        }

        if (ctx.HasVideoStatus)
            Branch("videoStatus", "model at: #status putImmutable: (msg at: #value)");
        if (ctx.HasVideoPosition)
        {
            Branch("videoPosition",
                "self videoTimes: model position: (msg at: #value) duration: (model at: #durationSeconds)");
            Branch("videoDuration",
                "self videoTimes: model position: (model at: #positionSeconds) duration: (msg at: #value)");
            Branch("videoSeek",
                "(self videoTimes: model position: (msg at: #value) duration: (model at: #durationSeconds)) at: #seekTo putImmutable: (msg at: #value)");
            ctx.ExtraMethods.Add(
                $"{cls} >> videoTimes: model position: pos duration: dur [\n" +
                "    <protocol: 'mvu-lifecycle'>\n" +
                "    | p d next |\n" +
                "    p := (pos == nil) ifTrue: [ 0 ] ifFalse: [ pos truncated ].\n" +
                "    d := (dur == nil) ifTrue: [ 0 ] ifFalse: [ dur truncated ].\n" +
                "    next := model at: #positionSeconds putImmutable: p.\n" +
                "    next := next at: #durationSeconds putImmutable: d.\n" +
                "    next := next at: #position putImmutable: (self videoClock: p).\n" +
                "    ^ next at: #timeToEnd putImmutable: (self videoClock: d - p)\n" +
                "]");
            ctx.ExtraMethods.Add(
                $"{cls} >> videoClock: secs [\n" +
                "    <protocol: 'mvu-lifecycle'>\n" +
                "    | s |\n" +
                "    s := (secs < 0) ifTrue: [ 0 ] ifFalse: [ secs ].\n" +
                "    ^ (self videoPad2: s // 3600) , ':' , (self videoPad2: (s // 60) \\\\ 60) , ':' , (self videoPad2: s \\\\ 60)\n" +
                "]");
            ctx.ExtraMethods.Add(
                $"{cls} >> videoPad2: n [\n" +
                "    <protocol: 'mvu-lifecycle'>\n" +
                "    ^ (n < 10) ifTrue: [ '0' , n asString ] ifFalse: [ n asString ]\n" +
                "]");
        }

        foreach (var (handler, kind) in ctx.VideoCommands)
        {
            var sym = MapClickedHandlerSymbol(handler);
            switch (kind)
            {
                case "toggle":
                    Branch(sym,
                        "((model at: #status) == #playing)",
                        "    ifTrue: [ model at: #playState putImmutable: #pause ]",
                        "    ifFalse: [ ((model at: #status) == #paused)",
                        "        ifTrue: [ model at: #playState putImmutable: #play ]",
                        "        ifFalse: [ model ] ]");
                    break;
                default:
                    Branch(sym, $"model at: #playState putImmutable: #{kind}");
                    break;
            }
        }
    }

    private static void ScanVideoTransport(MauiXamlNode? node, PageEmitContext ctx)
    {
        if (node is null) return;
        if (node.Attributes.ContainsKey("ssVideoStatus")) ctx.HasVideoStatus = true;
        if (node.Attributes.ContainsKey("ssVideoPosition") || node.Attributes.ContainsKey("ssVideoPositionSlider"))
            ctx.HasVideoPosition = true;
        if (node.Attributes.ContainsKey("ssVideoTransport")) ctx.HasVideoTransport = true;
        if (node.Attributes.ContainsKey("ssPickMedia")) ctx.HasMediaPick = true;
        if (node.Attributes.TryGetValue("ssVideoSelect", out var videoSelect)) ctx.VideoSelect = videoSelect;
        if (node.Attributes.TryGetValue("ssVideoCommand", out var kind) &&
            node.Attributes.TryGetValue("Clicked", out var handler) &&
            ctx.VideoCommands.All(c => c.Handler != handler.Trim()))
            ctx.VideoCommands.Add((handler.Trim(), kind));
        foreach (var child in node.Children) ScanVideoTransport(child, ctx);
        ScanVideoTransport(node.ItemTemplate, ctx);
    }

    private static void EnsureButtonClickCounterModel(PageEmitContext ctx)
    {
        var count = ctx.EnsureProperty("ClickCount");
        count.TypeName = "int";
        count.TalkDSLDefault = "0";
        var status = ctx.EnsureProperty("ClickStatus");
        status.TalkDSLDefault = "'0 button clicks'";
    }

    private static void EnsureImageButtonClickCounterModel(PageEmitContext ctx)
    {
        // Dedicated keys — avoid colliding with Button demo #clickCount/#clickStatus in a shared shell model.
        var count = ctx.EnsureProperty("ImageButtonClickCount");
        count.TypeName = "int";
        count.TalkDSLDefault = "0";
        var status = ctx.EnsureProperty("ImageButtonClickStatus");
        status.TalkDSLDefault = "'0 ImageButton clicks'";
    }

    private static void EmitButtonClickCounterUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("buttonClicked"))
            return;

        sb.AppendLine("        #buttonClicked -> [");
        sb.AppendLine("            | next count status |");
        sb.AppendLine("            count := model at: #clickCount.");
        sb.AppendLine("            (count == nil) ifTrue: [ count := 0 ].");
        sb.AppendLine("            count := (count asInteger) + 1.");
        sb.AppendLine("            status := (count asString) , ' button click' , (count = 1 ifTrue: [ '' ] ifFalse: [ 's' ]).");
        sb.AppendLine("            next := model at: #clickCount putImmutable: count.");
        sb.AppendLine("            next at: #clickStatus putImmutable: status");
        sb.AppendLine("        ].");
    }

    private static void EmitImageButtonClickCounterUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("imageButtonClicked"))
            return;

        sb.AppendLine("        #imageButtonClicked -> [");
        sb.AppendLine("            | next count status |");
        sb.AppendLine("            count := model at: #imageButtonClickCount.");
        sb.AppendLine("            (count == nil) ifTrue: [ count := 0 ].");
        sb.AppendLine("            count := (count asInteger) + 1.");
        sb.AppendLine("            status := (count asString) , ' ImageButton click' , (count = 1 ifTrue: [ '' ] ifFalse: [ 's' ]).");
        sb.AppendLine("            next := model at: #imageButtonClickCount putImmutable: count.");
        sb.AppendLine("            next at: #imageButtonClickStatus putImmutable: status");
        sb.AppendLine("        ].");
    }

    private static bool TreeHasAddNoteButton(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.Attributes.TryGetValue("ssAddNoteButton", out var stamped) &&
            stamped.Equals("true", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasAddNoteButton(child))
                return true;
        }
        return TreeHasAddNoteButton(node.ItemTemplate);
    }

    private static bool TreeHasUnboundEntry(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase) &&
            !node.Bindings.ContainsKey("Text") &&
            !node.Attributes.ContainsKey("Name") &&
            !node.Attributes.ContainsKey("x:Name"))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasUnboundEntry(child))
                return true;
        }
        return TreeHasUnboundEntry(node.ItemTemplate);
    }

    private static bool TreeHasButtonClickCounter(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase) &&
            !node.Attributes.ContainsKey("ssVideoCommand") &&
            node.Attributes.TryGetValue("Clicked", out var clicked) &&
            clicked.Contains("ButtonClicked", StringComparison.OrdinalIgnoreCase) &&
            !clicked.Contains("ImageButtonClicked", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.Attributes.TryGetValue("Text", out var text) &&
            Regex.IsMatch(text.Trim(), @"^\d+\s+button\s+clicks?$", RegexOptions.IgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasButtonClickCounter(child))
                return true;
        }
        return false;
    }

    private static bool TreeHasImageButtonClickCounter(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("ImageButton", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("Clicked", out var clicked) &&
            clicked.Contains("ImageButtonClicked", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.Attributes.TryGetValue("Text", out var text) &&
            Regex.IsMatch(text.Trim(), @"^\d+\s+ImageButton\s+clicks?$", RegexOptions.IgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasImageButtonClickCounter(child))
                return true;
        }
        return false;
    }

    private static void EnsureRadioButtonChoiceLabelsModel(PageEmitContext ctx)
    {
        var colorChoice = ctx.EnsureProperty("ColorChoice");
        colorChoice.TalkDSLDefault = "''";
        var fruitChoice = ctx.EnsureProperty("FruitChoice");
        fruitChoice.TalkDSLDefault = "''";
        var colorStatus = ctx.EnsureProperty("ColorStatus");
        colorStatus.TalkDSLDefault = "'You have chosen:'";
        var fruitStatus = ctx.EnsureProperty("FruitStatus");
        fruitStatus.TalkDSLDefault = "'You have chosen:'";
    }

    private static void EmitRadioButtonChoiceLabelsUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("selectColorChoice"))
        {
            sb.AppendLine("        #selectColorChoice -> [");
            sb.AppendLine("            | next choice |");
            sb.AppendLine("            choice := (msg at: #value) asString.");
            sb.AppendLine("            next := model at: #colorChoice putImmutable: choice.");
            sb.AppendLine("            next at: #colorStatus putImmutable: ('You have chosen: ' , choice)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("selectFruitChoice"))
        {
            sb.AppendLine("        #selectFruitChoice -> [");
            sb.AppendLine("            | next choice |");
            sb.AppendLine("            choice := (msg at: #value) asString.");
            sb.AppendLine("            next := model at: #fruitChoice putImmutable: choice.");
            sb.AppendLine("            next at: #fruitStatus putImmutable: ('You have chosen: ' , choice)");
            sb.AppendLine("        ].");
        }
    }

    private static bool TreeHasRadioButtonChoiceLabels(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("RadioButton", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("CheckedChanged", out var handler) &&
            (handler.Contains("ColorsRadioButton", StringComparison.OrdinalIgnoreCase) ||
             handler.Contains("FruitsRadioButton", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (node.Attributes.TryGetValue("Text", out var text) &&
            text.Trim().StartsWith("You have chosen:", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasRadioButtonChoiceLabels(child))
                return true;
        }
        return false;
    }

    private static void EnsureSearchBarPropertySearchModel(PageEmitContext ctx)
    {
        var query = ctx.EnsureProperty("SearchQuery");
        query.TalkDSLDefault = "''";
        var results = ctx.EnsureProperty("SearchResults");
        results.TalkDSLDefault =
            "'Results appear here. Try searching for Color or Margin.'";
    }

    private static bool IsNamedColorTabbedDemo(MauiPageInfo page)
    {
        // TabbedPage roots often unwrap to an empty stack (ItemsSource/ItemTemplate are props).
        var name = page.PageName ?? "";
        if (!name.Contains("TabbedPage", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            var text = File.ReadAllText(page.XamlFilePath);
            return text.Contains("NamedColor", StringComparison.OrdinalIgnoreCase) &&
                   text.Contains("ItemsSource", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void EnsureNamedColorTabbedDemo(PageEmitContext ctx)
    {
        ctx.EnsureProperty("TabbedTabs").TalkDSLDefault = "'' mauiTabbedNamedColors";
        ctx.EnsureProperty("TabbedColorName").TalkDSLDefault = "'Red'";
        ctx.EnsureProperty("TabbedColor").TalkDSLDefault = "'#FF0000'";
        ctx.EnsureProperty("TabbedRed").TalkDSLDefault = "1";
        ctx.EnsureProperty("TabbedGreen").TalkDSLDefault = "0";
        ctx.EnsureProperty("TabbedBlue").TalkDSLDefault = "0";
        ctx.EnsureProperty("TabbedHue").TalkDSLDefault = "0";
        ctx.EnsureProperty("TabbedSaturation").TalkDSLDefault = "1";
        ctx.EnsureProperty("TabbedLuminosity").TalkDSLDefault = "0.5";
    }

    private static void EmitNamedColorTabbedInit(string cls, StringBuilder sb)
    {
        sb.AppendLine($"{cls} >> init [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    | tabs first |");
        sb.AppendLine("    \"MAUI TabbedPageDemo ItemsSource: Red, Green, Blue, Yellow — first tab selected.\"");
        sb.AppendLine("    tabs := '' mauiTabbedNamedColors.");
        sb.AppendLine("    first := tabs at: 1.");
        sb.AppendLine("    ^ #{");
        sb.AppendLine("        #tabbedTabs -> tabs.");
        sb.AppendLine("        #tabbedColorName -> (first at: #name).");
        sb.AppendLine("        #tabbedColor -> (first at: #hex).");
        sb.AppendLine("        #tabbedRed -> (first at: #red).");
        sb.AppendLine("        #tabbedGreen -> (first at: #green).");
        sb.AppendLine("        #tabbedBlue -> (first at: #blue).");
        sb.AppendLine("        #tabbedHue -> (first at: #hue).");
        sb.AppendLine("        #tabbedSaturation -> (first at: #saturation).");
        sb.AppendLine("        #tabbedLuminosity -> (first at: #luminosity).");
        sb.AppendLine("        #tabbedIndex -> 1.");
        sb.AppendLine("        #tabbedNav -> #none");
        sb.AppendLine("    }");
        sb.AppendLine("]");
    }

    private static void EmitNamedColorTabbedUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("selectTab"))
            return;
        sb.AppendLine("        #selectTab -> [");
        sb.AppendLine("            | item next name tabs idx oldIdx nav |");
        sb.AppendLine("            item := msg at: #value.");
        sb.AppendLine("            (item == nil) ifTrue: [ ^ model ].");
        sb.AppendLine("            name := (item at: #name) asString.");
        sb.AppendLine("            tabs := model at: #tabbedTabs.");
        sb.AppendLine("            idx := (1 to: (tabs size)) inject: 1 into: [ :found :i |");
        sb.AppendLine("                ((((tabs at: i) at: #name) asString) = name) ifTrue: [ i ] ifFalse: [ found ]");
        sb.AppendLine("            ].");
        sb.AppendLine("            oldIdx := ((model at: #tabbedIndex) ifNil: [ 1 ]).");
        sb.AppendLine("            nav := (idx > oldIdx) ifTrue: [ #push ] ifFalse: [ #pop ].");
        sb.AppendLine("            next := model at: #tabbedColorName putImmutable: name.");
        sb.AppendLine("            next := next at: #tabbedColor putImmutable: (item at: #hex).");
        sb.AppendLine("            next := next at: #tabbedRed putImmutable: (item at: #red).");
        sb.AppendLine("            next := next at: #tabbedGreen putImmutable: (item at: #green).");
        sb.AppendLine("            next := next at: #tabbedBlue putImmutable: (item at: #blue).");
        sb.AppendLine("            next := next at: #tabbedHue putImmutable: (item at: #hue).");
        sb.AppendLine("            next := next at: #tabbedSaturation putImmutable: (item at: #saturation).");
        sb.AppendLine("            next := next at: #tabbedLuminosity putImmutable: (item at: #luminosity).");
        sb.AppendLine("            next := next at: #tabbedIndex putImmutable: idx.");
        sb.AppendLine("            next := next at: #tabbedNav putImmutable: nav.");
        sb.AppendLine("            next withCmd: (Cmd animate: #tabbedBody)");
        sb.AppendLine("        ].");
    }

    private static void EmitNamedColorTabbedView(StringBuilder sb)
    {
        sb.AppendLine("    \"MAUI TabbedPage NamedColor demo: fillHeight + TabBar dock bottom (HOST_PARITY: TabBarSelectionSlide).\"");
        sb.AppendLine("    ^ DockPanel new");
        sb.AppendLine("        fillHeight: true;");
        sb.AppendLine("        horizontalSpacing: 0;");
        sb.AppendLine("        verticalSpacing: 0;");
        sb.AppendLine("        backgroundColor: '#F6F5FA';");
        sb.AppendLine("        userAppTheme: #light;");
        sb.AppendLine("        add: (TabBar new");
        sb.AppendLine("            items: (model at: #tabbedTabs);");
        sb.AppendLine("            selectedItem: (model at: #tabbedColorName) asString;");
        sb.AppendLine("            selectedColor: '#512BD4';");
        sb.AppendLine("            unselectedColor: '#6B6682';");
        sb.AppendLine("            onSelect: [ :item | dispatch value: #{ #type -> #selectTab. #value -> item } ];");
        sb.AppendLine("            dock: #bottom;");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        add: (self pageBody: model);");
        sb.AppendLine("        yourself");
    }

    private static void AppendNamedColorTabbedHelpers(string cls, PageEmitContext ctx)
    {
        ctx.ExtraMethods.Add(
            $"{cls} >> pageBody: model [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | nav anim |\n" +
            "    nav := ((model at: #tabbedNav) ifNil: [ #none ]) asString.\n" +
            "    anim := (nav = 'push')\n" +
            "        ifTrue: [ Anim slideInFromRight ]\n" +
            "        ifFalse: [ (nav = 'pop') ifTrue: [ Anim slideInFromLeft ] ifFalse: [ nil ] ].\n" +
            "    ^ ScrollView new\n" +
            "        backgroundColor: '#F6F5FA';\n" +
            "        animationKey: #tabbedBody;\n" +
            "        animate: anim;\n" +
            "        add: (VerticalStack new\n" +
            "            spacing: 24;\n" +
            "            padding: '20,24';\n" +
            "            add: (Card new cornerRadius: 32; width: 160; height: 160; alignment: #center; borderThickness: 0; backgroundColor: (model at: #tabbedColor); yourself);\n" +
            "            add: (Card new\n" +
            "                padding: 20;\n" +
            "                cornerRadius: 24;\n" +
            "                backgroundColor: '#FFFFFF';\n" +
            "                borderColor: '#E3E0EC';\n" +
            "                borderThickness: 1;\n" +
            "                add: (DockPanel new\n" +
            "                    equalChildren: true;\n" +
            "                    spacing: 16;\n" +
            "                    add: (VerticalStack new\n" +
            "                        spacing: 6;\n" +
            "                        add: (Label new text: 'RGB'; fontSize: 12; fontFamily: 'InterSemiBold'; characterSpacing: 1.2; color: '#512BD4'; yourself);\n" +
            "                        add: (Label new text: ('R = ', ((model at: #tabbedRed) asFixed2)); fontSize: 16; color: '#17151F'; yourself);\n" +
            "                        add: (Label new text: ('G = ', ((model at: #tabbedGreen) asFixed2)); fontSize: 16; color: '#17151F'; yourself);\n" +
            "                        add: (Label new text: ('B = ', ((model at: #tabbedBlue) asFixed2)); fontSize: 16; color: '#17151F'; yourself);\n" +
            "                        yourself);\n" +
            "                    add: (VerticalStack new\n" +
            "                        spacing: 6;\n" +
            "                        add: (Label new text: 'HSL'; fontSize: 12; fontFamily: 'InterSemiBold'; characterSpacing: 1.2; color: '#512BD4'; yourself);\n" +
            "                        add: (Label new text: ('Hue = ', ((model at: #tabbedHue) asFixed2)); fontSize: 16; color: '#17151F'; yourself);\n" +
            "                        add: (Label new text: ('Saturation = ', ((model at: #tabbedSaturation) asFixed2)); fontSize: 16; color: '#17151F'; yourself);\n" +
            "                        add: (Label new text: ('Luminosity = ', ((model at: #tabbedLuminosity) asFixed2)); fontSize: 16; color: '#17151F'; yourself);\n" +
            "                        yourself);\n" +
            "                    yourself);\n" +
            "                yourself);\n" +
            "            yourself);\n" +
            "        yourself\n" +
            "]");
    }

    private static bool IsNamedColorFlyoutDemo(MauiPageInfo page)
    {
        if (!page.IsFlyoutPage) return false;
        if (!string.IsNullOrWhiteSpace(page.XamlFilePath) &&
            File.Exists(page.XamlFilePath))
        {
            try
            {
                var text = File.ReadAllText(page.XamlFilePath);
                if (text.Contains("NamedColor", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch
            {
                /* best-effort */
            }
        }
        return TreeContainsNamedColor(page.FlyoutContent) ||
               TreeContainsNamedColor(page.DetailContent);
    }

    private static bool TreeContainsNamedColor(MauiXamlNode? node)
    {
        if (node is null) return false;
        foreach (var kv in node.Attributes)
        {
            if (kv.Value.Contains("NamedColor", StringComparison.OrdinalIgnoreCase) ||
                (kv.Key.Equals("Color", StringComparison.OrdinalIgnoreCase) &&
                 kv.Value.Equals("Aqua", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        foreach (var child in node.Children)
        {
            if (TreeContainsNamedColor(child))
                return true;
        }
        return false;
    }

    private static void EnsureNamedColorFlyoutDemo(PageEmitContext ctx)
    {
        // Dedicated keys — never reuse shared gallery #items / ColorsConverter #selectedColor.
        ctx.EnsureProperty("NamedColors").TalkDSLDefault = "'' mauiNamedColors";
        ctx.EnsureProperty("FlyoutColorName").TalkDSLDefault = "'Aqua'";
        ctx.EnsureProperty("FlyoutColor").TalkDSLDefault = "'#00FFFF'";
        ctx.EnsureProperty("FlyoutRed").TalkDSLDefault = "0";
        ctx.EnsureProperty("FlyoutGreen").TalkDSLDefault = "1";
        ctx.EnsureProperty("FlyoutBlue").TalkDSLDefault = "1";
        ctx.EnsureProperty("FlyoutHue").TalkDSLDefault = "0.5";
        ctx.EnsureProperty("FlyoutSaturation").TalkDSLDefault = "1";
        ctx.EnsureProperty("FlyoutLuminosity").TalkDSLDefault = "0.5";
        EnsureFlyoutCommand(ctx, "ShowFlyoutClicked", "showFlyoutClicked",
            new SetPropertyOp("isFlyoutOpen", "true"));
    }

    private static void EmitNamedColorFlyoutInit(string cls, StringBuilder sb)
    {
        sb.AppendLine($"{cls} >> init [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    | items first |");
        sb.AppendLine("    \"MAUI FlyoutPageDemoPage: collectionView.SelectedItem = ItemsSource[0] (Aqua).\"");
        sb.AppendLine("    \"Use #namedColors — not shared #items (mauiAnimals / RefreshView).\"");
        sb.AppendLine("    items := '' mauiNamedColors.");
        sb.AppendLine("    first := items at: 1.");
        sb.AppendLine("    ^ #{");
        sb.AppendLine("        #namedColors -> items.");
        sb.AppendLine("        #flyoutColorName -> (first at: #name).");
        sb.AppendLine("        #flyoutColor -> (first at: #hex).");
        sb.AppendLine("        #flyoutRed -> (first at: #red).");
        sb.AppendLine("        #flyoutGreen -> (first at: #green).");
        sb.AppendLine("        #flyoutBlue -> (first at: #blue).");
        sb.AppendLine("        #flyoutHue -> (first at: #hue).");
        sb.AppendLine("        #flyoutSaturation -> (first at: #saturation).");
        sb.AppendLine("        #flyoutLuminosity -> (first at: #luminosity).");
        sb.AppendLine("        #isFlyoutOpen -> false");
        sb.AppendLine("    }");
        sb.AppendLine("]");
    }

    private static void EmitNamedColorFlyoutUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("showFlyoutClicked"))
        {
            sb.AppendLine("        #showFlyoutClicked -> [");
            sb.AppendLine("            model at: #isFlyoutOpen putImmutable: true");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("selectColor"))
        {
            sb.AppendLine("        #selectColor -> [");
            sb.AppendLine("            | item next |");
            sb.AppendLine("            item := msg at: #value.");
            sb.AppendLine("            (item == nil) ifTrue: [ ^ model ].");
            sb.AppendLine("            next := model at: #flyoutColorName putImmutable: (item at: #name).");
            sb.AppendLine("            next := next at: #flyoutColor putImmutable: (item at: #hex).");
            sb.AppendLine("            next := next at: #flyoutRed putImmutable: (item at: #red).");
            sb.AppendLine("            next := next at: #flyoutGreen putImmutable: (item at: #green).");
            sb.AppendLine("            next := next at: #flyoutBlue putImmutable: (item at: #blue).");
            sb.AppendLine("            next := next at: #flyoutHue putImmutable: (item at: #hue).");
            sb.AppendLine("            next := next at: #flyoutSaturation putImmutable: (item at: #saturation).");
            sb.AppendLine("            next := next at: #flyoutLuminosity putImmutable: (item at: #luminosity).");
            sb.AppendLine("            next at: #isFlyoutOpen putImmutable: false");
            sb.AppendLine("        ].");
        }
    }

    private static void EmitNamedColorFlyoutView(StringBuilder sb)
    {
        sb.AppendLine("    \"MAUI FlyoutPage NamedColor demo: list + swatch / RGB / HSL / Choose a color.\"");
        sb.AppendLine("    ^ Flyout new");
        sb.AppendLine("        isOpen: (model at: #isFlyoutOpen);");
        sb.AppendLine("        paneWidth: 280;");
        sb.AppendLine("        onDismiss: [ dispatch value: #closeFlyout ];");
        sb.AppendLine("        flyout: (VerticalStack new");
        sb.AppendLine("            equalChildren: true;");
        sb.AppendLine("            spacing: 12;");
        sb.AppendLine("            padding: '12,16,12,0';");
        sb.AppendLine("            backgroundColor: '#FFFFFF';");
        sb.AppendLine("            add: (VerticalStack new");
        sb.AppendLine("                padding: '8,0';");
        sb.AppendLine("                spacing: 6;");
        sb.AppendLine("                rowWeight: 0;");
        sb.AppendLine("                add: (Label new text: 'PAGES'; fontSize: 12; fontFamily: 'InterSemiBold'; characterSpacing: 1.2; color: '#512BD4'; yourself);");
        sb.AppendLine("                add: (Label new text: 'FlyoutPage'; fontSize: 28; fontFamily: 'InterBold'; color: '#17151F'; yourself);");
        sb.AppendLine("                add: (Label new text: 'Pick a color to show it in the detail page.'; fontSize: 13; fontFamily: 'InterRegular'; color: '#5B5670'; yourself);");
        sb.AppendLine("                yourself);");
        sb.AppendLine("            add: (ScrollView new");
        sb.AppendLine("                rowWeight: 1;");
        sb.AppendLine("                add: (self itemRows: (model at: #namedColors) model: model dispatch: dispatch);");
        sb.AppendLine("                yourself);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        detail: (ScrollView new");
        sb.AppendLine("            backgroundColor: '#F6F5FA';");
        sb.AppendLine("            add: (VerticalStack new");
        sb.AppendLine("                spacing: 24;");
        sb.AppendLine("                padding: '20,24';");
        sb.AppendLine("                add: (Card new cornerRadius: 32; width: 160; height: 160; alignment: #center; borderThickness: 0; backgroundColor: (model at: #flyoutColor); yourself);");
        sb.AppendLine("                add: (Card new");
        sb.AppendLine("                    padding: 20;");
        sb.AppendLine("                    cornerRadius: 24;");
        sb.AppendLine("                    backgroundColor: '#FFFFFF';");
        sb.AppendLine("                    borderColor: '#E3E0EC';");
        sb.AppendLine("                    borderThickness: 1;");
        sb.AppendLine("                    add: (DockPanel new");
        sb.AppendLine("                        equalChildren: true;");
        sb.AppendLine("                        spacing: 16;");
        sb.AppendLine("                        add: (VerticalStack new");
        sb.AppendLine("                            spacing: 6;");
        sb.AppendLine("                            add: (Label new text: 'RGB'; fontSize: 12; fontFamily: 'InterSemiBold'; characterSpacing: 1.2; color: '#512BD4'; yourself);");
        sb.AppendLine("                            add: (Label new text: ('R = ', ((model at: #flyoutRed) asFixed2)); fontSize: 16; color: '#17151F'; yourself);");
        sb.AppendLine("                            add: (Label new text: ('G = ', ((model at: #flyoutGreen) asFixed2)); fontSize: 16; color: '#17151F'; yourself);");
        sb.AppendLine("                            add: (Label new text: ('B = ', ((model at: #flyoutBlue) asFixed2)); fontSize: 16; color: '#17151F'; yourself);");
        sb.AppendLine("                            yourself);");
        sb.AppendLine("                        add: (VerticalStack new");
        sb.AppendLine("                            spacing: 6;");
        sb.AppendLine("                            add: (Label new text: 'HSL'; fontSize: 12; fontFamily: 'InterSemiBold'; characterSpacing: 1.2; color: '#512BD4'; yourself);");
        sb.AppendLine("                            add: (Label new text: ('Hue = ', ((model at: #flyoutHue) asFixed2)); fontSize: 16; color: '#17151F'; yourself);");
        sb.AppendLine("                            add: (Label new text: ('Saturation = ', ((model at: #flyoutSaturation) asFixed2)); fontSize: 16; color: '#17151F'; yourself);");
        sb.AppendLine("                            add: (Label new text: ('Luminosity = ', ((model at: #flyoutLuminosity) asFixed2)); fontSize: 16; color: '#17151F'; yourself);");
        sb.AppendLine("                            yourself);");
        sb.AppendLine("                        yourself);");
        sb.AppendLine("                    yourself);");
        sb.AppendLine("                add: (Button new text: 'Choose a color'; padding: '20,12'; cornerRadius: 14; backgroundColor: '#ECE7FF'; fontSize: 16; fontFamily: 'InterSemiBold'; foregroundColor: '#2A1077'; alignment: #stretch; onTap: [ dispatch value: #showFlyoutClicked ]; yourself);");
        sb.AppendLine("                yourself);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself");
    }

    private static void AppendNamedColorFlyoutHelpers(string cls, PageEmitContext ctx)
    {
        ctx.ExtraMethods.Add(
            $"{cls} >> itemRows: items model: model dispatch: dispatch [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    ^ items inject: (VerticalStack new spacing: 0; yourself) into: [ :col :item |\n" +
            "        col add: (self itemRow: item model: model dispatch: dispatch)\n" +
            "    ]\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> itemRow: item model: model dispatch: dispatch [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | selected bg |\n" +
            "    selected := ((item at: #name) asString) = ((model at: #flyoutColorName) asString).\n" +
            "    bg := selected ifTrue: [ '#EDE9FE' ] ifFalse: [ '#00000000' ].\n" +
            "    ^ Card new\n" +
            "        padding: '8,10';\n" +
            "        cornerRadius: 0;\n" +
            "        borderThickness: 0;\n" +
            "        backgroundColor: bg;\n" +
            "        onTap: [ dispatch value: #{ #type -> #selectColor. #value -> item } ];\n" +
            "        add: (DockPanel new\n" +
            "            spacing: 12;\n" +
            "            add: (Card new dock: #left; cornerRadius: 8; width: 24; height: 24; borderThickness: 1; borderColor: '#C9C4D6'; backgroundColor: (item at: #hex); padding: 0; yourself);\n" +
            "            add: (Label new text: (item at: #name) asString; verticalAlignment: #center; color: '#17151F'; yourself);\n" +
            "            yourself);\n" +
            "        yourself\n" +
            "]");
    }

    private static void EmitSearchBarPropertySearchUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("setSearchQuery"))
        {
            sb.AppendLine("        #setSearchQuery -> [");
            sb.AppendLine("            model at: #searchQuery putImmutable: (msg at: #value) asString");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("search"))
        {
            sb.AppendLine("        #search -> [");
            sb.AppendLine("            model at: #searchResults putImmutable: ((model at: #searchQuery) asString searchMauiProperties)");
            sb.AppendLine("        ].");
        }
    }

    private static bool TreeHasSearchBarPropertySearch(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("SearchBar", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("SearchButtonPressed", out var handler) &&
            handler.Contains("SearchBar", StringComparison.OrdinalIgnoreCase))
            return true;
        if (TryXamlNameModelKey(node, out var name) &&
            name.Equals("resultsLabel", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasSearchBarPropertySearch(child))
                return true;
        }
        return false;
    }

    private static void EnsureSliderValueLabelModel(PageEmitContext ctx)
    {
        var value = ctx.EnsureProperty("Value");
        value.TypeName = "double";
        value.TalkDSLDefault = "0";
    }

    private static void EmitSliderValueLabelUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("setValue"))
            return;

        sb.AppendLine("        #setValue -> [");
        sb.AppendLine("            model at: #value putImmutable: (msg at: #value)");
        sb.AppendLine("        ].");
    }

    private static bool TreeHasSliderValueLabel(MauiXamlNode? node)
        => TreeHasReferencedValueLabel(node, "Slider value is");

    private static bool TreeHasStepperValueLabel(MauiXamlNode? node)
        => TreeHasReferencedValueLabel(node, "Stepper value is");

    private static bool TreeHasReferencedValueLabel(MauiXamlNode? node, string formatPrefix)
    {
        if (node is null) return false;
        if (node.Bindings.TryGetValue("Text", out var textBind))
        {
            var raw = textBind.RawExpression ?? "";
            if (raw.Contains("x:Reference", StringComparison.OrdinalIgnoreCase) &&
                textBind.Path.Equals("Value", StringComparison.OrdinalIgnoreCase) &&
                (raw.Contains(formatPrefix, StringComparison.OrdinalIgnoreCase) ||
                 (textBind.StringFormat ?? "").Contains(formatPrefix, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        foreach (var child in node.Children)
        {
            if (TreeHasReferencedValueLabel(child, formatPrefix))
                return true;
        }
        return false;
    }

    private static void EnsureSwitchIsToggledLabelModel(PageEmitContext ctx)
    {
        var toggled = ctx.EnsureProperty("IsToggled", isBoolean: true);
        toggled.TalkDSLDefault = "false";
    }

    private static void EmitSwitchIsToggledLabelUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("setIsToggled"))
            return;

        sb.AppendLine("        #setIsToggled -> [");
        sb.AppendLine("            model at: #isToggled putImmutable: ((msg at: #value) == true)");
        sb.AppendLine("        ].");
    }

    private static bool TreeHasSwitchIsToggledLabel(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.Attributes.TryGetValue("Text", out var text) &&
            text.Contains("Switch is now False", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.VisualStateSetters.TryGetValue("Triggered", out var setters) &&
            setters.TryGetValue("Text", out var triggeredText) &&
            triggeredText.Contains("Switch is now True", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasSwitchIsToggledLabel(child))
                return true;
        }
        return false;
    }

    private static void EnsureActivityIndicatorRunningSwitchModel(PageEmitContext ctx)
    {
        // MAUI demo Switch IsToggled="True" — spinner starts running.
        var running = ctx.EnsureProperty("IsRunning", isBoolean: true);
        running.TalkDSLDefault = "true";
    }

    private static void EmitActivityIndicatorRunningSwitchUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("setIsRunning"))
            return;

        sb.AppendLine("        #setIsRunning -> [");
        sb.AppendLine("            model at: #isRunning putImmutable: ((msg at: #value) == true)");
        sb.AppendLine("        ].");
    }

    private static bool TreeHasActivityIndicatorRunningSwitch(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("Switch", StringComparison.OrdinalIgnoreCase) &&
            TryXamlNameModelKey(node, out var switchName) &&
            switchName.Contains("running", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.ElementName.Equals("ActivityIndicator", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("IsRunning", out var runBind) &&
            runBind.Contains("runningSwitch", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasActivityIndicatorRunningSwitch(child))
                return true;
        }
        return false;
    }

    private static void EnsureProgressBarTimerDemoModel(PageEmitContext ctx)
    {
        var progress = ctx.EnsureProperty("Progress");
        progress.TypeName = "double";
        progress.TalkDSLDefault = "0";
    }

    private static void EmitProgressBarTimerDemoUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (!emittedBranches.Add("progressTick"))
            return;

        sb.AppendLine("        #progressTick -> [");
        sb.AppendLine("            | p next |");
        sb.AppendLine("            p := (model at: #progress) ifNil: [ 0 ].");
        sb.AppendLine("            (p >= 1) ifTrue: [ ^ model ].");
        sb.AppendLine("            next := p + 0.01.");
        sb.AppendLine("            (next > 1) ifTrue: [ next := 1 ].");
        sb.AppendLine("            model at: #progress putImmutable: next");
        sb.AppendLine("        ].");
    }

    private static void EnsureIndicatorCarouselDemoModel(PageEmitContext ctx)
    {
        if (ctx.IndicatorItemsHaveName)
        {
            var animals = ctx.EnsureProperty("Animals", isCollection: true);
            if (string.IsNullOrWhiteSpace(animals.TalkDSLDefault) ||
                animals.TalkDSLDefault == "#( )" ||
                animals.TalkDSLDefault == "''")
                animals.TalkDSLDefault = "'' mauiAnimals";
            ctx.EnsureProperty("SelectedItem");
        }
        else
        {
            ctx.EnsureProperty(ctx.IndicatorItemsKey, isCollection: true);
        }
        var index = ctx.EnsureProperty("IndicatorIndex");
        index.TypeName = "int";
        index.TalkDSLDefault = "0";
        if (!ctx.PropsByKey.ContainsKey("status"))
            ctx.EnsureProperty("Status");
    }

    private static void CaptureIndicatorCarouselBinding(MauiPageInfo page, PageEmitContext ctx)
    {
        var carousel = FindPageXamlDescendant(page, "CarouselView");
        var indicator = FindPageXamlDescendant(page, "IndicatorView");

        var itemsPath = "Animals";
        if (carousel is not null &&
            carousel.Bindings.TryGetValue("ItemsSource", out var itemsBind) &&
            !string.IsNullOrWhiteSpace(itemsBind.Path) &&
            itemsBind.Path != ".")
            itemsPath = itemsBind.Path;

        ctx.IndicatorItemsKey = MauiNaming.ToCamelCase(itemsPath);
        ctx.IndicatorItemsHaveName = itemsPath.Equals("Animals", StringComparison.OrdinalIgnoreCase);

        if (indicator is null)
            return;

        if (indicator.Attributes.TryGetValue("MaximumVisible", out var maxText) &&
            int.TryParse(maxText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var max) &&
            max > 0)
            ctx.IndicatorMaximumVisible = max;

        if (indicator.Attributes.TryGetValue("IndicatorSize", out var sizeText) &&
            double.TryParse(sizeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) &&
            size > 0)
            ctx.IndicatorDotSize = (int)Math.Round(size);

        ctx.IndicatorIdleColor = ResolveIndicatorColor(
            indicator, "IndicatorColor", ctx.StyleCatalog, ctx.IndicatorIdleColor);
        ctx.IndicatorSelectedColor = ResolveIndicatorColor(
            indicator, "SelectedIndicatorColor", ctx.StyleCatalog, ctx.IndicatorSelectedColor);

        if (indicator.Attributes.TryGetValue("Margin", out var margin) &&
            !string.IsNullOrWhiteSpace(margin))
            ctx.IndicatorDotsMargin = margin.Trim();
        else if (!ctx.IndicatorItemsHaveName)
            ctx.IndicatorDotsMargin = "0,0,0,8";
    }

    private static string ResolveIndicatorColor(
        MauiXamlNode indicator,
        string attr,
        MauiStyleCatalog? catalog,
        string fallback)
    {
        if (!indicator.Attributes.TryGetValue(attr, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;
        raw = raw.Trim();
        if (catalog?.TryResolveColorToken(raw, out var hex) == true && !string.IsNullOrWhiteSpace(hex))
            return hex;
        if (raw.StartsWith('#'))
            return raw;
        if (raw.Equals("White", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("WhiteColor", StringComparison.OrdinalIgnoreCase))
            return "#FFFFFF";
        return fallback;
    }

    private static string? HostedAppClassName(MauiProjectInfo project, string? pageName)
    {
        if (string.IsNullOrWhiteSpace(pageName))
            return null;
        return project.Pages.FirstOrDefault(p =>
            p.PageName.Equals(pageName, StringComparison.Ordinal))?.AppClassName;
    }

    private static string FlyoutHostedUpdateFallback(PageEmitContext ctx)
    {
        var detail = ctx.HostedDetailAppClassName;
        var flyout = ctx.HostedFlyoutAppClassName;
        if (string.IsNullOrWhiteSpace(detail) && string.IsNullOrWhiteSpace(flyout))
            return "model";
        if (!string.IsNullOrWhiteSpace(detail) && !string.IsNullOrWhiteSpace(flyout) &&
            !detail.Equals(flyout, StringComparison.Ordinal))
        {
            return "| next | next := " + detail +
                   " new update: msg model: model. (next == model) ifTrue: [ " +
                   flyout + " new update: msg model: model ] ifFalse: [ next ]";
        }
        var hosted = !string.IsNullOrWhiteSpace(detail) ? detail : flyout;
        return hosted + " new update: msg model: model";
    }

    private static MauiXamlNode? FindPageXamlDescendant(MauiPageInfo page, string elementName)
    {
        if (page.RootContent is not null)
        {
            var found = FindXamlDescendant(page.RootContent, elementName);
            if (found is not null) return found;
        }
        if (page.FlyoutContent is not null)
        {
            var found = FindXamlDescendant(page.FlyoutContent, elementName);
            if (found is not null) return found;
        }
        if (page.DetailContent is not null)
            return FindXamlDescendant(page.DetailContent, elementName);
        return null;
    }

    private static void EnsureRefreshViewDemoModel(PageEmitContext ctx)
    {
        var refreshing = ctx.EnsureProperty("IsRefreshing", isBoolean: true);
        refreshing.TalkDSLDefault = "false";
        var items = ctx.EnsureProperty("Items", isCollection: true);
        items.TalkDSLDefault = "(self makeItems: 50 startingAt: 1)";
        var next = ctx.EnsureProperty("NextItemNumber");
        next.TypeName = "int";
        next.TalkDSLDefault = "51";
    }

    private static void EnsureSwipeViewDemoModel(PageEmitContext ctx)
    {
        var items = ctx.EnsureProperty("Items", isCollection: true);
        if (string.IsNullOrWhiteSpace(items.TalkDSLDefault) || items.TalkDSLDefault == "#( )")
            items.TalkDSLDefault = "('' mauiAnimals)";
    }

    private static bool TreeHasRefreshViewDemo(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("RefreshView", StringComparison.OrdinalIgnoreCase))
            return !IsBoundRefreshView(node);
        foreach (var child in node.Children)
            if (TreeHasRefreshViewDemo(child))
                return true;
        return false;
    }

    /// <summary>A RefreshView whose bound command was lowered from C#; stub commands keep the gallery demo.</summary>
    private static bool IsBoundRefreshView(MauiXamlNode node) =>
        node.Attributes.ContainsKey(MauiServiceLowering.LoweredRefreshAttribute);

    private static bool TreeHasSwipeViewDemo(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("SwipeView", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.ItemTemplate is not null && TreeHasSwipeViewDemo(node.ItemTemplate))
            return true;
        foreach (var child in node.Children)
            if (TreeHasSwipeViewDemo(child))
                return true;
        return false;
    }

    private static MauiXamlNode? FindXamlDescendant(MauiXamlNode node, string elementName)
    {
        if (node.ElementName.Equals(elementName, StringComparison.OrdinalIgnoreCase))
            return node;
        if (node.ItemTemplate is not null)
        {
            var inTemplate = FindXamlDescendant(node.ItemTemplate, elementName);
            if (inTemplate is not null)
                return inTemplate;
        }
        foreach (var child in node.Children)
        {
            var found = FindXamlDescendant(child, elementName);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static void EmitRefreshViewDemoUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("refresh"))
        {
            sb.AppendLine("        #refresh -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            (((model at: #isRefreshing) == true) ifTrue: [ ^ model ]).");
            sb.AppendLine("            next := model at: #isRefreshing putImmutable: true.");
            sb.AppendLine("            ^ next withCmd: (Cmd delay: 2000 msg: #{ #type -> #refreshDone })");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("refreshDone"))
        {
            sb.AppendLine("        #refreshDone -> [");
            sb.AppendLine("            | items start added next n |");
            sb.AppendLine("            items := (model at: #items) ifNil: [ #( ) ].");
            sb.AppendLine("            start := (model at: #nextItemNumber) ifNil: [ ((items size) + 1) ].");
            sb.AppendLine("            added := self makeItems: 50 startingAt: start.");
            sb.AppendLine("            items := added inject: items into: [ :acc :item | acc addImmutable: item ].");
            sb.AppendLine("            n := start + 50.");
            sb.AppendLine("            next := model at: #items putImmutable: items.");
            sb.AppendLine("            next := next at: #nextItemNumber putImmutable: n.");
            sb.AppendLine("            next at: #isRefreshing putImmutable: false");
            sb.AppendLine("        ].");
        }
    }

    private static void EmitRefreshViewDemoExtraMethods(string cls, PageEmitContext ctx)
    {
        ctx.ExtraMethods.Add(
            $"{cls} >> palette [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    ^ #( '#7C5CFF' '#3B82F6' '#0284C7' '#0D9488' '#16A34A' '#F59E0B' '#EA580C' '#F43F5E' '#EC4899' )\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> makeItems: count startingAt: start [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | palette |\n" +
            "    palette := self palette.\n" +
            "    ^ (1 to: count) inject: #( ) into: [ :items :i |\n" +
            "        items addImmutable: #{\n" +
            "            #name -> ('Item ' , ((start + i - 1) asString)).\n" +
            "            #color -> (palette atRandom)\n" +
            "        }\n" +
            "    ]\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> refreshItemCard: item [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    ^ VerticalStack new\n" +
            "        width: 96;\n" +
            "        spacing: 6;\n" +
            "        margin: 6;\n" +
            "        add: (Card new\n" +
            "            width: 96;\n" +
            "            height: 96;\n" +
            "            cornerRadius: 20;\n" +
            "            padding: 0;\n" +
            "            borderThickness: 0;\n" +
            "            backgroundColor: ((item at: #color) ifNil: [ '#7C5CFF' ]);\n" +
            "            yourself);\n" +
            "        add: (Label new\n" +
            "            text: ((item at: #name) ifNil: [ '' ]) asString;\n" +
            "            fontSize: 13;\n" +
            "            fontFamily: 'InterRegular';\n" +
            "            alignment: #center;\n" +
            "            color: '{AppThemeBinding Light=#5B5670, Dark=#ADA8BF}';\n" +
            "            yourself);\n" +
            "        yourself\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> refreshItemsWrap: model [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | items |\n" +
            "    items := (model at: #items) ifNil: [ #( ) ].\n" +
            "    ^ items inject: (WrapStack new spacing: 0; yourself) into: [ :row :item |\n" +
            "        row add: (self refreshItemCard: item)\n" +
            "    ]\n" +
            "]");
    }

    private static void EmitSwipeViewDemoUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("deleteAnimal"))
        {
            sb.AppendLine("        #deleteAnimal -> [");
            sb.AppendLine("            | name items next |");
            sb.AppendLine("            name := (msg at: #value) asString.");
            sb.AppendLine("            items := (model at: #items) ifNil: [ #( ) ].");
            sb.AppendLine("            next := items select: [ :a | (((a at: #name) asString) = name) not ].");
            sb.AppendLine("            model at: #items putImmutable: next");
            sb.AppendLine("        ].");
        }
    }

    private static void EmitSwipeViewDemoExtraMethods(string cls, PageEmitContext ctx)
    {
        ctx.ExtraMethods.Add(
            $"{cls} >> swipeItemRow: item dispatch: dispatch [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | name |\n" +
            "    name := (item at: #name) asString.\n" +
            "    ^ SwipeView new\n" +
            "        rightItems: (Button new\n" +
            "            text: 'Delete';\n" +
            "            width: 88;\n" +
            "            backgroundColor: '#BE123C';\n" +
            "            foregroundColor: '#FFFFFF';\n" +
            "            onTap: [ dispatch value: #{ #type -> #deleteAnimal. #value -> name } ];\n" +
            "            yourself);\n" +
            "        add: (Card new\n" +
            "            padding: 12;\n" +
            "            cornerRadius: 18;\n" +
            "            add: (DockPanel new\n" +
            "                spacing: 14;\n" +
            "                add: (Image new source: ((item at: #image) ifNil: [ '' ]) asString; width: 40; height: 40; yourself);\n" +
            "                add: (VerticalStack new\n" +
            "                    spacing: 2;\n" +
            "                    add: (Label new text: name; fontFamily: 'InterSemiBold'; yourself);\n" +
            "                    add: (Label new text: ((item at: #location) ifNil: [ '' ]) asString; yourself);\n" +
            "                    yourself);\n" +
            "                yourself);\n" +
            "            yourself);\n" +
            "        yourself\n" +
            "]");
    }

    private static void EmitIndicatorCarouselDemoUpdateBranches(
        StringBuilder sb,
        PageEmitContext ctx,
        HashSet<string> emittedBranches)
    {
        var itemsKey = ctx.IndicatorItemsKey;
        if (emittedBranches.Add("selectCarouselItem"))
        {
            sb.AppendLine("        #selectCarouselItem -> [");
            if (ctx.IndicatorItemsHaveName)
            {
                sb.AppendLine("            | name animals names page next dot |");
                sb.AppendLine("            name := (msg at: #value) asString.");
                sb.AppendLine($"            animals := (model at: #{itemsKey}) ifNil: [ #( ) ].");
                sb.AppendLine("            names := animals collect: [ :a | (a at: #name) asString ].");
                sb.AppendLine("            page := names indexOf: name.");
                sb.AppendLine("            (page < 1) ifTrue: [ page := 1 ].");
                sb.AppendLine("            page := page - 1.");
                sb.AppendLine("            dot := self dotForPage: page animals: animals.");
                sb.AppendLine("            next := model at: #selectedItem putImmutable: name.");
                sb.AppendLine("            next := next at: #indicatorIndex putImmutable: dot.");
                sb.AppendLine("            next at: #status putImmutable: ('Selected ' , name)");
            }
            else
            {
                sb.AppendLine("            model");
            }
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("selectIndicator"))
        {
            sb.AppendLine("        #selectIndicator -> [");
            sb.AppendLine("            | idx animals page animal next |");
            sb.AppendLine("            \"From carousel scroll — highlight tracks Offset like a swipe.\"");
            sb.AppendLine("            idx := (msg at: #value) asInteger.");
            sb.AppendLine($"            animals := (model at: #{itemsKey}) ifNil: [ #( ) ].");
            sb.AppendLine("            (idx < 0) ifTrue: [ idx := 0 ].");
            sb.AppendLine("            (((model at: #indicatorIndex) ifNil: [ -1 ]) = idx) ifTrue: [ ^ model ].");
            sb.AppendLine("            page := self pageForDot: idx animals: animals.");
            sb.AppendLine("            (page < 0) ifTrue: [ ^ model ].");
            sb.AppendLine("            (page >= (animals size)) ifTrue: [ ^ model ].");
            if (ctx.IndicatorItemsHaveName)
            {
                sb.AppendLine("            animal := animals at: (page + 1).");
                sb.AppendLine("            next := model at: #indicatorIndex putImmutable: idx.");
                sb.AppendLine("            next := next at: #selectedItem putImmutable: ((animal at: #name) asString).");
                sb.AppendLine("            next at: #status putImmutable: ('Selected ' , ((animal at: #name) asString))");
            }
            else
            {
                sb.AppendLine("            model at: #indicatorIndex putImmutable: idx");
            }
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("swipeToIndicator"))
        {
            sb.AppendLine("        #swipeToIndicator -> [");
            sb.AppendLine("            | idx next |");
            sb.AppendLine("            \"Dot tap → highlight that dot and animate the carousel to the same page.\"");
            sb.AppendLine("            idx := (msg at: #value) asInteger.");
            sb.AppendLine("            (idx < 0) ifTrue: [ idx := 0 ].");
            sb.AppendLine("            (((model at: #indicatorIndex) ifNil: [ -1 ]) = idx) ifTrue: [ ^ model ].");
            sb.AppendLine("            next := model at: #indicatorIndex putImmutable: idx.");
            sb.AppendLine("            ^ next withCmd: (Cmd swipe: #indicatorCarousel to: idx)");
            sb.AppendLine("        ].");
        }
    }

    private static void EmitIndicatorCarouselDemoExtraMethods(string cls, PageEmitContext ctx)
    {
        var itemsKey = ctx.IndicatorItemsKey;
        var maxVisible = ctx.IndicatorMaximumVisible;
        var dotSize = ctx.IndicatorDotSize;
        var radius = Math.Max(1, dotSize / 2);
        var selected = ctx.IndicatorSelectedColor.Replace("'", "''", StringComparison.Ordinal);
        var idle = ctx.IndicatorIdleColor.Replace("'", "''", StringComparison.Ordinal);
        var marginLine = string.IsNullOrWhiteSpace(ctx.IndicatorDotsMargin)
            ? ""
            : $"        margin: '{ctx.IndicatorDotsMargin.Replace("'", "''", StringComparison.Ordinal)}';\n";
        var valignLine = string.IsNullOrWhiteSpace(ctx.IndicatorDotsMargin) && ctx.IndicatorItemsHaveName
            ? ""
            : "        verticalAlignment: #end;\n";
        ctx.ExtraMethods.Add(
            $"{cls} >> visibleDotCount: animals [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | count max |\n" +
            "    count := animals size.\n" +
            $"    max := {maxVisible}.\n" +
            "    (count < 1) ifTrue: [ ^ 0 ].\n" +
            "    ^ (count > max) ifTrue: [ max ] ifFalse: [ count ]\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> dotForPage: page animals: animals [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | pages dots |\n" +
            "    pages := animals size.\n" +
            "    dots := self visibleDotCount: animals.\n" +
            "    (pages <= 1) ifTrue: [ ^ 0 ].\n" +
            "    (dots <= 1) ifTrue: [ ^ 0 ].\n" +
            "    (page <= 0) ifTrue: [ ^ 0 ].\n" +
            "    (page >= (pages - 1)) ifTrue: [ ^ dots - 1 ].\n" +
            "    ^ (((page asNumber) * (dots - 1) / (pages - 1)) + 0.5) asInteger\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> pageForDot: dot animals: animals [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | pages dots |\n" +
            "    pages := animals size.\n" +
            "    dots := self visibleDotCount: animals.\n" +
            "    (pages <= 1) ifTrue: [ ^ 0 ].\n" +
            "    (dots <= 1) ifTrue: [ ^ 0 ].\n" +
            "    (dot <= 0) ifTrue: [ ^ 0 ].\n" +
            "    (dot >= (dots - 1)) ifTrue: [ ^ pages - 1 ].\n" +
            "    ^ (((dot asNumber) * (pages - 1) / (dots - 1)) + 0.5) asInteger\n" +
            "]");
        ctx.ExtraMethods.Add(
            $"{cls} >> indicatorDots: model dispatch: dispatch [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | animals visible highlight |\n" +
            $"    animals := (model at: #{itemsKey}) ifNil: [ #( ) ].\n" +
            "    visible := self visibleDotCount: animals.\n" +
            "    (visible < 1) ifTrue: [ ^ HorizontalStack new yourself ].\n" +
            "    highlight := (model at: #indicatorIndex) ifNil: [ 0 ].\n" +
            "    (highlight >= visible) ifTrue: [ highlight := visible - 1 ].\n" +
            "    (highlight < 0) ifTrue: [ highlight := 0 ].\n" +
            "    ^ (1 to: visible) inject: (HorizontalStack new\n" +
            "        spacing: 8;\n" +
            "        alignment: #center;\n" +
            valignLine +
            marginLine +
            "        pageKey: #indicatorDots;\n" +
            "        yourself) into: [ :row :i |\n" +
            "        | on |\n" +
            "        on := ((highlight + 1) = i).\n" +
            "        row add: (Card new\n" +
            $"            width: {dotSize};\n" +
            $"            height: {dotSize};\n" +
            $"            cornerRadius: {radius};\n" +
            "            padding: 0;\n" +
            "            borderThickness: 0;\n" +
            $"            backgroundColor: (on ifTrue: [ '{selected}' ] ifFalse: [ '{idle}' ]);\n" +
            "            onTap: [ dispatch value: #{ #type -> #swipeToIndicator. #value -> (i - 1) } ];\n" +
            "            yourself)\n" +
            "    ]\n" +
            "]");
    }

    private static bool TreeHasIndicatorCarouselDemo(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("IndicatorView", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeHasIndicatorCarouselDemo(child))
                return true;
        }
        return false;
    }

    private static void EmitProgressBarTimerDemoSubscriptions(string cls, StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine($"{cls} >> subscriptions: model [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    ^ Sub key: #progressBar every: 100 dispatch: #progressTick");
        sb.AppendLine("]");
    }

    private static bool TreeHasProgressBarTimerDemo(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
        {
            if (node.Bindings.TryGetValue("Text", out var textBind) &&
                textBind.Path.Equals("Progress", StringComparison.OrdinalIgnoreCase) &&
                (textBind.StringFormat ?? "").Contains("P0", StringComparison.OrdinalIgnoreCase))
                return true;
            if (node.Attributes.TryGetValue("Text", out var lit) &&
                lit.Contains("{0:P0}", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (var child in node.Children)
        {
            if (TreeHasProgressBarTimerDemo(child))
                return true;
        }

        return false;
    }

    private static void EmitEasingGalleryUpdateBranches(
        StringBuilder sb,
        HashSet<string> emittedBranches,
        bool includeOpenClose)
    {
        if (includeOpenClose && emittedBranches.Add("openEasingEditor"))
        {
            sb.AppendLine("        #openEasingEditor -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #showEditor putImmutable: true.");
            sb.AppendLine("            next := next at: #editorTitle putImmutable: ((msg at: #title) asString).");
            sb.AppendLine("            next := next at: #editorEasing putImmutable: ((msg at: #easing) asString).");
            sb.AppendLine("            next := next at: #editorPathData putImmutable: ((msg at: #pathData) asString).");
            sb.AppendLine("            next := next at: #editorPathStroke putImmutable: ((msg at: #pathStroke) asString).");
            sb.AppendLine("            next := next at: #isPlaying putImmutable: false.");
            sb.AppendLine("            next := next at: #duration putImmutable: 2500.");
            sb.AppendLine("            next := next at: #rate putImmutable: 16.");
            sb.AppendLine("            next at: #isLooping putImmutable: false");
            sb.AppendLine("        ].");
        }

        if (includeOpenClose && emittedBranches.Add("closeEasingEditor"))
        {
            sb.AppendLine("        #closeEasingEditor -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #showEditor putImmutable: false.");
            sb.AppendLine("            next := next at: #isPlaying putImmutable: false.");
            sb.AppendLine("            next at: #resetEpoch putImmutable: (((model at: #resetEpoch) asInteger) + 1)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("playEasing"))
        {
            sb.AppendLine("        #playEasing -> [");
            sb.AppendLine("            | next playing |");
            sb.AppendLine("            playing := (model at: #isPlaying) == true.");
            sb.AppendLine("            playing ifTrue: [");
            sb.AppendLine("                next := model at: #isPlaying putImmutable: false.");
            sb.AppendLine("                ^ next at: #resetEpoch putImmutable: (((model at: #resetEpoch) asInteger) + 1)");
            sb.AppendLine("            ].");
            sb.AppendLine("            next := model at: #isPlaying putImmutable: true.");
            sb.AppendLine("            next at: #playEpoch putImmutable: (((model at: #playEpoch) asInteger) + 1)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("resetEasing"))
        {
            sb.AppendLine("        #resetEasing -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #isPlaying putImmutable: false.");
            sb.AppendLine("            next at: #resetEpoch putImmutable: (((model at: #resetEpoch) asInteger) + 1)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("easingPlayDone"))
        {
            sb.AppendLine("        #easingPlayDone -> [");
            sb.AppendLine("            ((model at: #isLooping) == true)");
            sb.AppendLine("                ifTrue: [ model ]");
            sb.AppendLine("                ifFalse: [ model at: #isPlaying putImmutable: false ]");
            sb.AppendLine("        ].");
        }
    }

    private static string BuildCommandBranchBody(
        List<MauiActionOp> ops,
        List<(string Symbol, string Body)> asyncFollowUps)
    {
        if (ops.Count == 0)
            return "model";

        if (ops.Count == 1 && ops[0] is RawBranchOp raw)
        {
            asyncFollowUps.AddRange(raw.FollowUps);
            return raw.Body;
        }

        // Split leading guard (e.g., if (string.IsNullOrWhiteSpace(NewTaskText)) return;)
        if (ops[0] is GuardReturnIfEmptyOp guard)
        {
            var restBody = BuildCommandBranchBody(ops.Skip(1).ToList(), asyncFollowUps);
            var indentedRest = string.Join("\n", restBody.Split('\n').Select(l => "    " + l));
            return $"(((model at: #{guard.PropertyKey}) == '')\n" +
                   "    ifTrue: [ model ]\n" +
                   "    ifFalse: [\n" +
                   $"{indentedRest}\n" +
                   "    ])";
        }

        var lines = new List<string>();
        var stateOps = new List<MauiActionOp>();
        string? attachedCmdExpr = null;

        foreach (var op in ops)
        {
            switch (op)
            {
                case NativeChromeOp chrome:
                    lines.Add($"FlyoutChrome applyStatusBarForRoute: {chrome.RouteExpr}.");
                    break;

                case UnsupportedStatementOp unsup:
                    var safeComment = unsup.RawCSharp.Replace("\"", "'");
                    lines.Add($"\"TODO (MAUI line {unsup.Line}): {safeComment}\"");
                    // Keep the page interactive when VM bodies are Snackbar/native-only.
                    if (!stateOps.OfType<SetPropertyOp>().Any(o => o.TargetKey.Equals("status", StringComparison.OrdinalIgnoreCase)))
                        stateOps.Add(new SetPropertyOp("status", MauiNaming.EscapeSmalltalkString($"Triggered (line {unsup.Line})")));
                    break;

                case AnimateCmdOp animOp:
                    attachedCmdExpr = $"(Cmd animate: #{animOp.AnimationKey})";
                    break;

                case DelayCmdOp delayOp:
                    attachedCmdExpr = $"(Cmd delay: {delayOp.DelayMsExpr} key: #{delayOp.KeySymbol} msg: #{delayOp.CompletionMsgSymbol})";
                    var followBody = BuildCommandBranchBody(delayOp.FollowUpOps, asyncFollowUps);
                    asyncFollowUps.Add((delayOp.CompletionMsgSymbol, followBody));
                    break;

                case HttpGetCmdOp httpOp:
                {
                    var httpSelector = httpOp.AsBytes ? "getBytes:" : "get:";
                    attachedCmdExpr =
                        $"((Http {httpSelector} {httpOp.UrlExpr})\n" +
                        $"    toCmdKey: #{httpOp.KeySymbol}\n" +
                        $"    onSuccess: [ :body | #{{ #type -> #{httpOp.LoadedMsgSymbol}. #payload -> body }} ]\n" +
                        $"    onError: [ :err | #{{ #type -> #{httpOp.FailedMsgSymbol}. #error -> err }} ])";

                    // Emit loaded & failed follow-up branches.
                    var loadedOps = new List<MauiActionOp>();
                    if (!string.IsNullOrWhiteSpace(httpOp.BusyFlagKey))
                        loadedOps.Add(new SetPropertyOp(httpOp.BusyFlagKey!, "false"));
                    if (!string.IsNullOrWhiteSpace(httpOp.StatusTargetKey))
                        loadedOps.Add(new SetPropertyOp(httpOp.StatusTargetKey!, "'Loaded'"));
                    if (!string.IsNullOrWhiteSpace(httpOp.ResultTargetKey))
                    {
                        var payloadExpr = httpOp.AsBytes
                            ? "('data:image/png;base64,' , (msg at: #payload) asString)"
                            : "(msg at: #payload)";
                        loadedOps.Add(new SetPropertyOp(httpOp.ResultTargetKey!, payloadExpr));
                    }
                    if (!string.IsNullOrWhiteSpace(httpOp.SuccessLabelKey) &&
                        !string.IsNullOrWhiteSpace(httpOp.SuccessLabelExpr))
                        loadedOps.Add(new SetPropertyOp(httpOp.SuccessLabelKey!, httpOp.SuccessLabelExpr!));
                    asyncFollowUps.Add((httpOp.LoadedMsgSymbol, BuildCommandBranchBody(loadedOps, asyncFollowUps)));

                    var failedOps = new List<MauiActionOp>();
                    if (!string.IsNullOrWhiteSpace(httpOp.BusyFlagKey))
                        failedOps.Add(new SetPropertyOp(httpOp.BusyFlagKey!, "false"));
                    if (!string.IsNullOrWhiteSpace(httpOp.StatusTargetKey))
                        failedOps.Add(new SetPropertyOp(httpOp.StatusTargetKey!, "'Error'"));
                    if (!string.IsNullOrWhiteSpace(httpOp.ErrorTargetKey) &&
                        !string.Equals(httpOp.ErrorTargetKey, httpOp.ResultTargetKey, StringComparison.OrdinalIgnoreCase))
                        failedOps.Add(new SetPropertyOp(httpOp.ErrorTargetKey!, "(msg at: #error)"));
                    else if (!string.IsNullOrWhiteSpace(httpOp.StatusTargetKey))
                        failedOps.Add(new SetPropertyOp(httpOp.StatusTargetKey!, "('Error: ' , (msg at: #error) asString)"));
                    asyncFollowUps.Add((httpOp.FailedMsgSymbol, BuildCommandBranchBody(failedOps, asyncFollowUps)));
                    break;
                }

                default:
                    stateOps.Add(op);
                    break;
            }
        }

        string finalModelExpr;
        if (stateOps.Count == 0)
        {
            finalModelExpr = "model";
        }
        else if (stateOps.Count == 1)
        {
            finalModelExpr = EmitSingleStateOp("model", stateOps[0]);
        }
        else
        {
            // Use block-local temporary `| next |` for deterministic sequential updates.
            lines.Insert(0, "| next |");
            lines.Add("next := model.");
            foreach (var sop in stateOps)
            {
                var stepExpr = EmitSingleStateOp("next", sop);
                lines.Add($"next := {stepExpr}.");
            }
            finalModelExpr = "next";
        }

        if (attachedCmdExpr is not null)
        {
            var wrappedModel = finalModelExpr.Contains(' ') ? $"({finalModelExpr})" : finalModelExpr;
            lines.Add($"{wrappedModel}\n    withCmd: {attachedCmdExpr}");
        }
        else
        {
            lines.Add(finalModelExpr);
        }

        return string.Join("\n", lines);
    }

    private static string EmitSingleStateOp(string modelVar, MauiActionOp op)
    {
        static string RebindModel(string expr, string mv)
            => mv == "model" ? expr : expr.Replace("(model at:", $"({mv} at:", StringComparison.Ordinal);

        return op switch
        {
            SetPropertyOp set =>
                $"{modelVar} at: #{set.TargetKey} putImmutable: {RebindModel(set.TalkDSLExpr, modelVar)}",

            IncrementPropertyOp inc =>
                $"{modelVar} at: #{inc.TargetKey} putImmutable: (({modelVar} at: #{inc.TargetKey}) {(inc.Subtract ? "-" : "+")} {RebindModel(inc.DeltaExpr, modelVar)})",

            ToggleBoolOp tog =>
                $"{modelVar} at: #{tog.TargetKey} putImmutable: (({modelVar} at: #{tog.TargetKey}) ifTrue: [ false ] ifFalse: [ true ])",

            CollectionAddOp add =>
                $"{modelVar} at: #{add.TargetKey} putImmutable: (({modelVar} at: #{add.TargetKey}) addImmutable: {RebindModel(add.ItemExpr, modelVar)})",

            CollectionRemoveAtOp rem when rem.IsLast =>
                $"((((({modelVar} at: #{rem.TargetKey}) size) > 0) ifTrue: [ {modelVar} at: #{rem.TargetKey} putImmutable: (({modelVar} at: #{rem.TargetKey}) removeAtImmutable: (({modelVar} at: #{rem.TargetKey}) size)) ] ifFalse: [ {modelVar} ]))",

            CollectionRemoveAtOp rem =>
                $"((((({modelVar} at: #{rem.TargetKey}) size) > 0) ifTrue: [ {modelVar} at: #{rem.TargetKey} putImmutable: (({modelVar} at: #{rem.TargetKey}) removeAtImmutable: {RebindModel(rem.IndexExpr, modelVar)}) ] ifFalse: [ {modelVar} ]))",

            CollectionClearOp clr =>
                $"{modelVar} at: #{clr.TargetKey} putImmutable: #( )",

            CollectionRemoveMatchingOp rem =>
                $"{modelVar} at: #{rem.TargetKey} putImmutable: (({modelVar} at: #{rem.TargetKey}) select: [ :item | ((((item at: #{rem.FieldKey}) asString) = ({RebindModel(rem.ValueExpr, modelVar)}) asString) not) ])",

            CollectionRemoveItemOp rem =>
                $"{modelVar} at: #{rem.TargetKey} putImmutable: (({modelVar} at: #{rem.TargetKey}) select: [ :row | (row = ({RebindModel(rem.ValueExpr, modelVar)})) not ])",

            ConditionalMutationOp cond =>
                EmitConditionalMutation(modelVar, cond),

            _ => modelVar
        };
    }

    private static string EmitConditionalMutation(string modelVar, ConditionalMutationOp cond)
    {
        var condition = modelVar == "model"
            ? cond.ConditionExpr
            : cond.ConditionExpr.Replace("(model at:", $"({modelVar} at:", StringComparison.Ordinal);
        if (cond.ThenOps.Count == 0)
            return modelVar;
        var lines = new List<string> { "| branch |", $"branch := {modelVar}." };
        var cursor = "branch";
        foreach (var op in cond.ThenOps)
        {
            lines.Add($"branch := {EmitSingleStateOp(cursor, op)}.");
            cursor = "branch";
        }
        lines.Add("branch");
        var body = string.Join(" ", lines);
        return $"(({condition}) ifTrue: [ {body} ] ifFalse: [ {modelVar} ])";
    }

    private static void EmitView(
        string cls,
        MauiPageInfo page,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        StringBuilder sb,
        MauiProjectInfo project)
    {
        sb.AppendLine($"{cls} >> view: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");

        if (ctx.HasNamedColorTabbedDemo)
        {
            ctx.WidgetsMapped++;
            // HOST_PARITY: TabbedPageNamedColor — bottom tabs + swatch / RGB / HSL.
            EmitNamedColorTabbedView(sb);
            sb.AppendLine("]");
            AppendNamedColorTabbedHelpers(cls, ctx);
            return;
        }

        if (page.IsFlyoutPage)
        {
            ctx.WidgetsMapped++;
            if (ctx.HasNamedColorFlyoutDemo)
            {
                // HOST_PARITY: FlyoutPageNamedColor — NamedColor list + detail swatch / RGB / HSL.
                EmitNamedColorFlyoutView(sb);
                sb.AppendLine("]");
                AppendNamedColorFlyoutHelpers(cls, ctx);
                return;
            }
            // MAUI ContentPage defaults: light surfaces. Detail gets NavigationPage chrome (Menu + title).
            var flyoutExpr = TryHostedPageView(project, page.FlyoutHostPageName)
                ?? (page.FlyoutContent is null
                    ? "VerticalStack new spacing: 12; padding: 16; backgroundColor: '#FFFFFF'; yourself"
                    : EnsureMauiSurface(EmitWidgetExpression(page.FlyoutContent, ctx, diagnostics, indentLevel: 2), "#FFFFFF"));
            var hostedDetail = TryHostedPageView(project, page.DetailHostPageName);
            var detailBody = hostedDetail
                ?? (page.DetailContent is null
                    ? "VerticalStack new spacing: 12; padding: 20; backgroundColor: '#FFFFFF'; yourself"
                    : EnsureMauiSurface(EmitWidgetExpression(page.DetailContent, ctx, diagnostics, indentLevel: 3), "#FFFFFF"));
            var detailTitle = string.IsNullOrWhiteSpace(page.DetailTitle) ? "Detail" : page.DetailTitle!;
            // Hosted pages already own their chrome. Title="{Binding Name}" is not a literal chrome title.
            var detailExpr = hostedDetail is not null || detailTitle.Contains("Binding", StringComparison.OrdinalIgnoreCase)
                ? detailBody
                : WrapDetailWithNavigationChrome(detailBody, detailTitle);
            sb.AppendLine("    ^ Flyout new");
            sb.AppendLine("        isOpen: (model at: #isFlyoutOpen);");
            sb.AppendLine("        paneWidth: 280;");
            sb.AppendLine("        onDismiss: [ dispatch value: #closeFlyout ];");
            sb.AppendLine($"        flyout: ({flyoutExpr});");
            sb.AppendLine($"        detail: ({detailExpr});");
            sb.AppendLine("        yourself");
            sb.AppendLine("]");
            return;
        }

        if (ctx.IsEasingEditorPage && !ctx.HasEasingGallery)
        {
            // Replace hollow Path/BoxView migrate with Path + EasingTrack gallery editor.
            var editorExpr = EmitInlineEasingEditorView(includeBackButton: false);
            if (ctx.UsesAppTheme)
                editorExpr = EnsureUserAppThemeCascade(editorExpr);
            sb.AppendLine($"    ^ {editorExpr}");
            sb.AppendLine("]");
            return;
        }

        if (page.RootContent is null)
        {
            sb.AppendLine("    ^ VerticalStack new");
            sb.AppendLine("        spacing: 12;");
            sb.AppendLine("        padding: 20;");
            sb.AppendLine("        yourself");
            sb.AppendLine("]");
            return;
        }

        var expr = EmitWidgetExpression(page.RootContent, ctx, diagnostics, indentLevel: 1);
        if (ctx.UsesAppTheme)
            expr = EnsureUserAppThemeCascade(expr);
        if (ctx.HasFlowDirectionToggle)
            expr = EnsureFlowDirectionCascade(expr);
        if (ctx.HasEasingGallery)
            expr = WrapEasingGalleryWithEditor(expr);
        if (ctx.HasDemoGallery && !ctx.UsesPushPopNavigation)
            expr = WrapDemoGalleryWithDrill(expr);
        if (!ctx.UsesPushPopNavigation && !page.HideNavigationBar &&
            NavBarColor(page.NavBarBackground) is { } barBg && !string.IsNullOrWhiteSpace(page.Title) &&
            !page.Title.Contains("Binding", StringComparison.OrdinalIgnoreCase))
            expr = WrapSinglePageNavigationBar(expr, page.Title, barBg, NavBarColor(page.NavBarTextColor) ?? "'#000000'");
        if (ctx.UsesHeaderFooterChrome)
            expr = WrapHeaderFooterChrome(expr, cls, ctx);
        if (IsColorToPageAnim(ctx.BotAnimDemo))
            expr = EnsureColorToPageChrome(expr);
        if (page.RootContent is not null &&
            page.RootContent.Attributes.TryGetValue("ssPageBackground", out var pageBgExpr) &&
            !string.IsNullOrWhiteSpace(pageBgExpr) &&
            !expr.Contains("backgroundColor:", StringComparison.Ordinal))
        {
            var newIdx = expr.IndexOf(" new", StringComparison.Ordinal);
            if (newIdx >= 0)
                expr = expr.Insert(newIdx + " new".Length, $"\n        backgroundColor: {pageBgExpr};");
        }
        if (ctx.ViewModelText.Contains("ShowConfirmAsync", StringComparison.Ordinal))
        {
            expr =
                "Overlay new\n" +
                "        fillHeight: true;\n" +
                $"        add: ({expr});\n" +
                "        add: ((((model at: #popupKind) asString) = 'alertYesNo') ifFalse: [ Overlay new yourself ] ifTrue: [\n" +
                "            ModalLayer new\n" +
                "                onDismiss: [ dispatch value: #popupCancel ];\n" +
                "                add: (Card new\n" +
                "                    padding: 20;\n" +
                "                    cornerRadius: 28;\n" +
                "                    backgroundColor: '#F2F2F7';\n" +
                "                    add: (VerticalStack new\n" +
                "                        spacing: 12;\n" +
                "                        add: (Label new text: (model at: #popupTitle) asString; fontSize: 17; alignment: #center; yourself);\n" +
                "                        add: (Label new text: (model at: #popupMessage) asString; fontSize: 13; alignment: #center; yourself);\n" +
                "                        add: (HorizontalStack new\n" +
                "                            spacing: 8;\n" +
                "                            add: (Button new text: (model at: #popupCancel) asString; padding: '14,12'; cornerRadius: 14; backgroundColor: '#E5E5EA'; foregroundColor: '#007AFF'; alignment: #stretch; onTap: [ dispatch value: #popupCancel ]; yourself);\n" +
                "                            add: (Button new text: (model at: #popupAccept) asString; padding: '14,12'; cornerRadius: 14; backgroundColor: '#E5E5EA'; foregroundColor: '#007AFF'; alignment: #stretch; onTap: [ dispatch value: #popupAccept ]; yourself);\n" +
                "                            yourself);\n" +
                "                        yourself);\n" +
                "                    yourself);\n" +
                "                yourself ]);\n" +
                "        yourself";
        }
        else if (ctx.CodeBehindText.Contains("DisplayAlertAsync", StringComparison.Ordinal) ||
            ctx.CodeBehindText.Contains("DisplayAlert(", StringComparison.Ordinal))
        {
            var alertButton = ctx.ViewModel?.Properties.Any(p => p.Key == "popupButton") == true
                ? "(model at: #popupButton) asString"
                : "'Cool'";
            expr =
                "Overlay new\n" +
                "        fillHeight: true;\n" +
                $"        add: ({expr});\n" +
                "        add: ((((model at: #popupKind) asString) = 'none' or: [ ((model at: #popupKind) asString) = '' ]) ifTrue: [ Overlay new yourself ] ifFalse: [\n" +
                "            ModalLayer new\n" +
                "                onDismiss: [ dispatch value: #popupCancel ];\n" +
                "                add: (Card new\n" +
                "                    padding: 20;\n" +
                "                    cornerRadius: 28;\n" +
                "                    backgroundColor: '#F2F2F7';\n" +
                "                    add: (VerticalStack new\n" +
                "                        spacing: 12;\n" +
                "                        add: (Label new text: (model at: #popupTitle) asString; fontSize: 17; fontFamily: 'InterBold'; alignment: #center; yourself);\n" +
                "                        add: (Label new text: (model at: #popupMessage) asString; fontSize: 13; fontFamily: 'InterRegular'; alignment: #center; yourself);\n" +
                $"                        add: (Button new text: {alertButton}; padding: '14,12'; cornerRadius: 14; backgroundColor: '#E5E5EA'; foregroundColor: '#007AFF'; alignment: #stretch; onTap: [ dispatch value: #popupCancel ]; yourself);\n" +
                "                        yourself);\n" +
                "                    yourself);\n" +
                "                yourself ]);\n" +
                "        yourself";
        }
        expr = EnsurePageKeyCascade(expr, page.PageName);
        // Keep #status in the model/footer only — an in-view Status label breaks visual parity with MAUI.
        sb.AppendLine($"    ^ {expr}");
        sb.AppendLine("]");
    }

    private static void EnsureDemoGalleryModel(PageEmitContext ctx)
    {
        var nav = ctx.EnsureProperty("NavigateTo");
        if (string.IsNullOrWhiteSpace(nav.TalkDSLDefault) || nav.TalkDSLDefault == "''")
            nav.TalkDSLDefault = "''";
        var drill = ctx.EnsureProperty("DrillModel");
        drill.TalkDSLDefault = "nil";
    }

    private static void EnsureBotAnimDemoModel(PageEmitContext ctx)
    {
        if (IsColorToPageAnim(ctx.BotAnimDemo))
        {
            // MAUI ContentPage BackgroundColor (Animations BackgroundLight) + ColorTo target.
            var pageBg = ctx.EnsureProperty("PageBackground");
            if (string.IsNullOrWhiteSpace(pageBg.TalkDSLDefault) || pageBg.TalkDSLDefault == "''")
                pageBg.TalkDSLDefault = "'#F6F5FA'";
            var target = ctx.EnsureProperty("AnimTargetHex");
            target.TalkDSLDefault = "''";
            if (!ctx.PropsByKey.ContainsKey("status"))
                ctx.EnsureProperty("Status").TalkDSLDefault = "'Ready'";
            return;
        }

        var phase = ctx.EnsureProperty("AnimPhase");
        phase.TalkDSLDefault = "''";
        // Keep legacy fadePhase for Fade remigrates / contracts that still mention it.
        if (string.Equals(ctx.BotAnimDemo, "fade", StringComparison.OrdinalIgnoreCase) ||
            ctx.HasFadeToAsyncDemo)
        {
            var fadePhase = ctx.EnsureProperty("FadePhase");
            fadePhase.TalkDSLDefault = "''";
        }
        if (!ctx.PropsByKey.ContainsKey("status"))
            ctx.EnsureProperty("Status").TalkDSLDefault = "'Ready'";
    }

    private static bool IsColorToPageAnim(string? botAnimDemo)
        => string.Equals(botAnimDemo, "colorPage", StringComparison.OrdinalIgnoreCase);

    private static string EnsurePageKeyCascade(string expr, string pageName)
    {
        var key = TalkDSLNavStackEmitter.PageKey(pageName);
        if (string.IsNullOrWhiteSpace(expr) || expr.Contains("pageKey:", StringComparison.Ordinal))
            return expr;
        var newIdx = expr.IndexOf(" new", StringComparison.Ordinal);
        if (newIdx < 0)
            return expr;
        var insertAt = newIdx + " new".Length;
        return expr.Insert(insertAt, $"\n        pageKey: #{key};");
    }

    private static bool TryXamlNameModelKey(MauiXamlNode node, out string key)
    {
        key = "";
        if (!node.Attributes.TryGetValue("Name", out var raw) &&
            !node.Attributes.TryGetValue("x:Name", out raw))
            return false;
        raw = raw.Trim();
        foreach (var suffix in new[] { "Entry", "Editor", "Field", "Box", "Label", "Input" })
        {
            if (raw.Length > suffix.Length &&
                raw.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                raw = raw[..^suffix.Length];
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        key = MauiNaming.ToCamelCase(raw);
        return true;
    }

    private static bool TryMapClickedPush(string codeBehind, string handler, out string pageKey)
    {
        pageKey = "";
        if (string.IsNullOrWhiteSpace(codeBehind) || string.IsNullOrWhiteSpace(handler))
            return false;
        var method = Regex.Match(
            codeBehind,
            @"\b" + Regex.Escape(handler.Trim()) + @"\s*\([^)]*\)\s*\{(?<body>[\s\S]*?)\}",
            RegexOptions.Multiline);
        if (!method.Success)
            return false;
        var push = Regex.Match(
            method.Groups["body"].Value,
            @"PushAsync\s*\(\s*new\s+(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<page>[A-Za-z_][A-Za-z0-9_]*)\s*\(");
        if (!push.Success)
            return false;
        pageKey = TalkDSLNavStackEmitter.PageKey(push.Groups["page"].Value);
        return pageKey.Length > 0;
    }

    private static string MapClickedHandlerSymbol(string handler)
    {
        var h = handler.Trim();
        if (h.Contains("Logout", StringComparison.OrdinalIgnoreCase))
            return "logout";
        if (h.Contains("Login", StringComparison.OrdinalIgnoreCase))
            return "login";
        if (h.Contains("SignUp", StringComparison.OrdinalIgnoreCase) ||
            h.Contains("Sign Up", StringComparison.OrdinalIgnoreCase))
            return "signUp";
        return MauiNaming.ToCamelCase(h.Replace("On", "", StringComparison.Ordinal));
    }

    /// <summary>
    /// MAUI NavigationPageDemo StyleId="LabelDemoPage" + PushAsync → TalkDSL route #labelDemo.
    /// </summary>
    private static bool TryMapStyleIdDemoPushRoute(MauiXamlNode node, out string routeKey)
    {
        routeKey = "";
        if (!node.Attributes.TryGetValue("StyleId", out var styleId) ||
            string.IsNullOrWhiteSpace(styleId))
            return false;
        styleId = styleId.Trim();
        // Prefer *DemoPage (ControlGallery); also accept *Demo.
        if (styleId.EndsWith("DemoPage", StringComparison.OrdinalIgnoreCase))
            styleId = styleId[..^"Page".Length];
        else if (!styleId.EndsWith("Demo", StringComparison.OrdinalIgnoreCase))
            return false;
        routeKey = MauiNaming.ToCamelCase(styleId);
        return routeKey.Length > 0;
    }

    private static bool IsBotImageAnimKind(string? botAnimDemo)
        => !string.IsNullOrWhiteSpace(botAnimDemo)
           && !IsColorToPageAnim(botAnimDemo);

    private static void EmitBotAnimDemoUpdateBranches(
        PageEmitContext ctx,
        StringBuilder sb,
        HashSet<string> emittedBranches)
    {
        var kind = (ctx.BotAnimDemo ?? "fade").Trim().ToLowerInvariant();
        if (kind is "fade" || ctx.HasFadeToAsyncDemo)
        {
            EmitFadeToAsyncUpdateBranches(sb, emittedBranches);
            return;
        }

        if (kind == "colorpage")
        {
            EmitColorToPageUpdateBranches(sb, emittedBranches);
            return;
        }

        if (emittedBranches.Add("sampleMsg"))
        {
            sb.AppendLine("        #sampleMsg -> [");
            sb.AppendLine("            self update: (msg at: #msg) model: model");
            sb.AppendLine("        ].");
        }

        if (kind == "rotate")
        {
            // MAUI: WhenAny(RotateTo 360, TranslateTo hop) then TranslateTo land; Rotation = 0.
            if (emittedBranches.Add("clickedAsync"))
            {
                sb.AppendLine("        #clickedAsync -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: 'flip'.");
                sb.AppendLine("            next := next at: #status putImmutable: 'Flipping…'.");
                sb.AppendLine("            next withCmd: (Cmd batch: #(");
                sb.AppendLine("                (Cmd animate: #botImg)");
                sb.AppendLine("                (Cmd delay: 500 key: #botFlip msg: #{ #type -> #sampleMsg. #msg -> #botAnimLand })");
                sb.AppendLine("            ))");
                sb.AppendLine("        ].");
            }

            if (emittedBranches.Add("botAnimLand"))
            {
                sb.AppendLine("        #botAnimLand -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: 'land'.");
                sb.AppendLine("            next withCmd: (Cmd batch: #(");
                sb.AppendLine("                (Cmd animate: #botImg)");
                sb.AppendLine("                (Cmd delay: 250 key: #botFlipDone msg: #{ #type -> #sampleMsg. #msg -> #botAnimDone })");
                sb.AppendLine("            ))");
                sb.AppendLine("        ].");
            }

            if (emittedBranches.Add("botAnimDone"))
            {
                sb.AppendLine("        #botAnimDone -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: ''.");
                sb.AppendLine("            next at: #status putImmutable: 'Ready'");
                sb.AppendLine("        ].");
            }

            return;
        }

        if (kind == "scale")
        {
            if (emittedBranches.Add("clickedAsync"))
            {
                sb.AppendLine("        #clickedAsync -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: 'out'.");
                sb.AppendLine("            next := next at: #status putImmutable: 'Scaling out…'.");
                sb.AppendLine("            next withCmd: (Cmd batch: #(");
                sb.AppendLine("                (Cmd animate: #botImg)");
                sb.AppendLine("                (Cmd delay: 1000 key: #botScale msg: #{ #type -> #sampleMsg. #msg -> #botAnimIn })");
                sb.AppendLine("            ))");
                sb.AppendLine("        ].");
            }

            if (emittedBranches.Add("botAnimIn"))
            {
                sb.AppendLine("        #botAnimIn -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: 'in'.");
                sb.AppendLine("            next := next at: #status putImmutable: 'Scaling in…'.");
                sb.AppendLine("            next withCmd: (Cmd batch: #(");
                sb.AppendLine("                (Cmd animate: #botImg)");
                sb.AppendLine("                (Cmd delay: 400 key: #botScaleDone msg: #{ #type -> #sampleMsg. #msg -> #botAnimDone })");
                sb.AppendLine("            ))");
                sb.AppendLine("        ].");
            }

            if (emittedBranches.Add("botAnimDone"))
            {
                sb.AppendLine("        #botAnimDone -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: ''.");
                sb.AppendLine("            next at: #status putImmutable: 'Ready'");
                sb.AppendLine("        ].");
            }

            return;
        }

        if (kind == "translate")
        {
            if (emittedBranches.Add("clickedAsync"))
            {
                sb.AppendLine("        #clickedAsync -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: 'out'.");
                sb.AppendLine("            next := next at: #status putImmutable: 'Flying…'.");
                sb.AppendLine("            next withCmd: (Cmd batch: #(");
                sb.AppendLine("                (Cmd animate: #botImg)");
                sb.AppendLine("                (Cmd delay: 1000 key: #botFly msg: #{ #type -> #sampleMsg. #msg -> #botAnimIn })");
                sb.AppendLine("            ))");
                sb.AppendLine("        ].");
            }

            if (emittedBranches.Add("botAnimIn"))
            {
                sb.AppendLine("        #botAnimIn -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: 'in'.");
                sb.AppendLine("            next withCmd: (Cmd batch: #(");
                sb.AppendLine("                (Cmd animate: #botImg)");
                sb.AppendLine("                (Cmd delay: 1000 key: #botFlyDone msg: #{ #type -> #sampleMsg. #msg -> #botAnimDone })");
                sb.AppendLine("            ))");
                sb.AppendLine("        ].");
            }

            if (emittedBranches.Add("botAnimDone"))
            {
                sb.AppendLine("        #botAnimDone -> [");
                sb.AppendLine("            | next |");
                sb.AppendLine("            next := model at: #animPhase putImmutable: ''.");
                sb.AppendLine("            next at: #status putImmutable: 'Ready'");
                sb.AppendLine("        ].");
            }
        }
    }

    private static void EmitColorToPageUpdateBranches(StringBuilder sb, HashSet<string> emittedBranches)
    {
        // MAUI CustomAnimationPage: ColorTo(from, random, c => BackgroundColor = c), length 250.
        if (emittedBranches.Add("sampleMsg"))
        {
            sb.AppendLine("        #sampleMsg -> [");
            sb.AppendLine("            self update: (msg at: #msg) model: model");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("clickedAsync"))
        {
            sb.AppendLine("        #clickedAsync -> [");
            sb.AppendLine("            | next hex |");
            sb.AppendLine("            hex := Random rgbHex.");
            sb.AppendLine("            next := model at: #animTargetHex putImmutable: hex.");
            sb.AppendLine("            next := next at: #status putImmutable: 'Coloring…'.");
            sb.AppendLine("            next withCmd: (Cmd batch: #(");
            sb.AppendLine("                (Cmd animate: #pageBg)");
            sb.AppendLine("                (Cmd delay: 250 key: #colorPage msg: #{ #type -> #sampleMsg. #msg -> #colorPageDone })");
            sb.AppendLine("            ))");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("colorPageDone"))
        {
            sb.AppendLine("        #colorPageDone -> [");
            sb.AppendLine("            | next hex |");
            sb.AppendLine("            hex := (model at: #animTargetHex) asString.");
            sb.AppendLine("            (hex = '') ifTrue: [ ^ model at: #status putImmutable: 'Ready' ].");
            sb.AppendLine("            next := model at: #pageBackground putImmutable: hex.");
            sb.AppendLine("            next := next at: #animTargetHex putImmutable: ''.");
            sb.AppendLine("            next at: #status putImmutable: 'Ready'");
            sb.AppendLine("        ].");
        }
    }

    /// <summary>
    /// Page-root ColorTo chrome: live background + animationKey for Cmd animate: #pageBg.
    /// </summary>
    private static string EnsureColorToPageChrome(string widgetExpr)
    {
        var cascades =
            "backgroundColor: (model at: #pageBackground);\n" +
            "        animationKey: #pageBg;\n" +
            "        animate: ((((model at: #animTargetHex) asString) = '') ifTrue: [ nil ] ifFalse: [ #{ #kind -> #colorTo. #background -> (model at: #animTargetHex). #ms -> 250. #easing -> 'Linear'. #rate -> 16 } ]);\n" +
            "        ";

        // Prefer inserting before the first root add: so nested cards keep their own backgrounds.
        var addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
        if (addIdx >= 0)
        {
            var lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            var pad = widgetExpr[lineStart..addIdx];
            // Drop a static root backgroundColor: so the model drives the surface during ColorTo.
            widgetExpr = StripRootBackgroundColorCascade(widgetExpr, addIdx);
            addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
            lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            pad = widgetExpr[lineStart..addIdx];
            return widgetExpr.Insert(addIdx, cascades.Replace("\n        ", "\n" + pad));
        }

        var semiIdx = widgetExpr.LastIndexOf("; yourself", StringComparison.Ordinal);
        if (semiIdx >= 0)
            return widgetExpr.Insert(semiIdx, "; backgroundColor: (model at: #pageBackground); animationKey: #pageBg; animate: ((((model at: #animTargetHex) asString) = '') ifTrue: [ nil ] ifFalse: [ #{ #kind -> #colorTo. #background -> (model at: #animTargetHex). #ms -> 250. #easing -> 'Linear'. #rate -> 16 } ])");

        return widgetExpr;
    }

    private static string StripRootBackgroundColorCascade(string widgetExpr, int beforeAddIdx)
    {
        var head = widgetExpr[..beforeAddIdx];
        var match = Regex.Match(
            head,
            @"^\s*backgroundColor:\s*[^;]+;\s*\n",
            RegexOptions.Multiline);
        if (!match.Success)
            return widgetExpr;
        // Only strip when the match sits in the root cascade (after the last newline before add: is fine).
        return widgetExpr.Remove(match.Index, match.Length);
    }

    private static string EmitBotAnimSpecExpression(PageEmitContext ctx)
    {
        var kind = (ctx.BotAnimDemo ?? "fade").Trim().ToLowerInvariant();
        return kind switch
        {
            "rotate" =>
                "((((model at: #animPhase) asString) = 'flip') ifTrue: [ #{ #kind -> #parallel. #anims -> #( #{ #kind -> #rotateTo. #from -> 0. #to -> 360. #ms -> 500. #easing -> 'CubicInOut' } #{ #kind -> #translateTo. #x -> 0. #y -> -50. #ms -> 250. #easing -> 'CubicInOut' } ) } ] ifFalse: [ (((model at: #animPhase) asString) = 'land') ifTrue: [ #{ #kind -> #sequence. #anims -> #( #{ #kind -> #translateTo. #x -> 0. #y -> 0. #ms -> 250. #easing -> 'CubicInOut' } #{ #kind -> #rotateTo. #to -> 0. #ms -> 1 } ) } ] ifFalse: [ nil ] ])",
            "scale" =>
                "((((model at: #animPhase) asString) = 'out') ifTrue: [ #{ #kind -> #scaleTo. #from -> 1. #to -> 0. #ms -> 400. #easing -> 'SpringIn' } ] ifFalse: [ (((model at: #animPhase) asString) = 'in') ifTrue: [ #{ #kind -> #scaleTo. #from -> 0. #to -> 1. #ms -> 400. #easing -> 'SpringOut' } ] ifFalse: [ nil ] ])",
            "translate" =>
                "((((model at: #animPhase) asString) = 'out') ifTrue: [ #{ #kind -> #parallel. #anims -> #( #{ #kind -> #translateTo. #x -> 160. #y -> 0. #ms -> 1000. #easing -> 'CubicInOut' } #{ #kind -> #scaleTo. #from -> 1. #to -> 0.4. #ms -> 1000. #easing -> 'CubicInOut' } ) } ] ifFalse: [ (((model at: #animPhase) asString) = 'in') ifTrue: [ #{ #kind -> #parallel. #anims -> #( #{ #kind -> #translateTo. #fromX -> -160. #x -> 0. #y -> 0. #ms -> 1000. #easing -> 'CubicInOut' } #{ #kind -> #scaleTo. #from -> 0.4. #to -> 1. #ms -> 1000. #easing -> 'CubicInOut' } ) } ] ifFalse: [ nil ] ])",
            _ => // fade
                "((((model at: #fadePhase) asString) = 'out') ifTrue: [ #{ #kind -> #fadeTo. #from -> 1. #to -> 0. #ms -> 250 } ] ifFalse: [ (((model at: #fadePhase) asString) = 'in') ifTrue: [ #{ #kind -> #fadeTo. #from -> 0. #to -> 1. #ms -> 250 } ] ifFalse: [ nil ] ])"
        };
    }

    private static void EmitFadeToAsyncUpdateBranches(StringBuilder sb, HashSet<string> emittedBranches)
    {
        // MAUI OnClickedAsync: FadeToAsync(0) → Delay(1000) → FadeToAsync(1)
        if (emittedBranches.Add("clickedAsync"))
        {
            sb.AppendLine("        #clickedAsync -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #fadePhase putImmutable: 'out'.");
            sb.AppendLine("            next := next at: #animPhase putImmutable: 'out'.");
            sb.AppendLine("            next := next at: #status putImmutable: 'Fading out…'.");
            sb.AppendLine("            next withCmd: (Cmd batch: #(");
            sb.AppendLine("                (Cmd animate: #botImg)");
            sb.AppendLine("                (Cmd delay: 1000 key: #fadeGhost msg: #{ #type -> #sampleMsg. #msg -> #fadeGhostBack })");
            sb.AppendLine("            ))");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("fadeGhostBack"))
        {
            sb.AppendLine("        #fadeGhostBack -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #fadePhase putImmutable: 'in'.");
            sb.AppendLine("            next := next at: #animPhase putImmutable: 'in'.");
            sb.AppendLine("            next := next at: #status putImmutable: 'Fading in…'.");
            sb.AppendLine("            next withCmd: (Cmd batch: #(");
            sb.AppendLine("                (Cmd animate: #botImg)");
            sb.AppendLine("                (Cmd delay: 300 key: #fadeGhostDone msg: #{ #type -> #sampleMsg. #msg -> #fadeGhostDone })");
            sb.AppendLine("            ))");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("fadeGhostDone"))
        {
            sb.AppendLine("        #fadeGhostDone -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #fadePhase putImmutable: ''.");
            sb.AppendLine("            next := next at: #animPhase putImmutable: ''.");
            sb.AppendLine("            next at: #status putImmutable: 'Ready'");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("sampleMsg"))
        {
            sb.AppendLine("        #sampleMsg -> [");
            sb.AppendLine("            self update: (msg at: #msg) model: model");
            sb.AppendLine("        ].");
        }
    }

    private static void EmitDemoGalleryUpdateBranches(StringBuilder sb, HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("openDrill"))
        {
            sb.AppendLine("        #openDrill -> [");
            sb.AppendLine("            | page next name |");
            sb.AppendLine("            name := (msg at: #value) asString.");
            sb.AppendLine("            page := self drillClassFor: name.");
            sb.AppendLine("            next := model at: #status putImmutable: ('Open ' , name).");
            sb.AppendLine("            next := next at: #navigateTo putImmutable: name.");
            sb.AppendLine("            (page == nil) ifTrue: [ ^ next at: #drillModel putImmutable: nil ].");
            sb.AppendLine("            next at: #drillModel putImmutable: (page new init)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("closeDrill"))
        {
            sb.AppendLine("        #closeDrill -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #navigateTo putImmutable: ''.");
            sb.AppendLine("            next := next at: #drillModel putImmutable: nil.");
            sb.AppendLine("            next at: #status putImmutable: 'Demos'");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("drillMsg"))
        {
            // Inline forward so the branch is not treated as a hollow TODO stub.
            sb.AppendLine("        #drillMsg -> [");
            sb.AppendLine("            | dest page res cmd drill next |");
            sb.AppendLine("            dest := ((model at: #navigateTo) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #navigateTo) asString ].");
            sb.AppendLine("            (dest size = 0) ifTrue: [ ^ model ].");
            sb.AppendLine("            page := self drillClassFor: dest.");
            sb.AppendLine("            (page == nil) ifTrue: [ ^ model ].");
            sb.AppendLine("            res := page new update: (msg at: #msg) model: (model at: #drillModel).");
            sb.AppendLine("            cmd := res cmd.");
            sb.AppendLine("            drill := (cmd == nil) ifTrue: [ res ] ifFalse: [ res model ].");
            sb.AppendLine("            next := model at: #drillModel putImmutable: drill.");
            sb.AppendLine("            (cmd == nil) ifTrue: [ ^ next ].");
            sb.AppendLine("            next withCmd: cmd");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("sampleMsg"))
        {
            sb.AppendLine("        #sampleMsg -> [");
            sb.AppendLine("            | nav dest page res cmd drill next inner |");
            sb.AppendLine("            nav := ((model at: #navigateTo) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #navigateTo) asString ].");
            sb.AppendLine("            (nav size = 0) ifTrue: [ ^ self update: (msg at: #msg) model: model ].");
            sb.AppendLine("            inner := msg at: #msg.");
            sb.AppendLine("            dest := nav.");
            sb.AppendLine("            page := self drillClassFor: dest.");
            sb.AppendLine("            (page == nil) ifTrue: [ ^ model ].");
            sb.AppendLine("            res := page new update: inner model: (model at: #drillModel).");
            sb.AppendLine("            cmd := res cmd.");
            sb.AppendLine("            drill := (cmd == nil) ifTrue: [ res ] ifFalse: [ res model ].");
            sb.AppendLine("            next := model at: #drillModel putImmutable: drill.");
            sb.AppendLine("            (cmd == nil) ifTrue: [ ^ next ].");
            sb.AppendLine("            next withCmd: cmd");
            sb.AppendLine("        ].");
        }
    }

    private static string WrapDemoGalleryWithDrill(string galleryExpr)
    {
        return
            "(((model at: #navigateTo) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #navigateTo) asString ]) size > 0 ifTrue: [\n" +
            "        self drillView: (model at: #navigateTo) asString model: model dispatch: dispatch\n" +
            "    ] ifFalse: [\n" +
            "        " + galleryExpr.Replace("\n", "\n        ") + "\n" +
            "    ]";
    }

    private static void EmitDemoGalleryHelpers(string cls, PageEmitContext ctx, StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine($"{cls} >> drillClassFor: name [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    ^ name asString match: #{");
        foreach (var demo in ctx.DemoEntries)
        {
            var appClass = DemoPageTypeToAppClass(demo.PageType);
            var key = MauiNaming.EscapeSmalltalkString(demo.Title);
            sb.AppendLine($"        {key} -> [ {appClass} ].");
        }
        sb.AppendLine("        #_ -> [ nil ]");
        sb.AppendLine("    }");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{cls} >> openDrill: name status: statusText model: model [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    | page next |");
        sb.AppendLine("    page := self drillClassFor: name.");
        sb.AppendLine("    next := model at: #status putImmutable: statusText.");
        sb.AppendLine("    next := next at: #navigateTo putImmutable: name.");
        sb.AppendLine("    (page == nil) ifTrue: [ ^ next at: #drillModel putImmutable: nil ].");
        sb.AppendLine("    ^ next at: #drillModel putImmutable: (page new init)");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{cls} >> forwardDrillMsg: inner model: model [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    | dest page res cmd drill next |");
        sb.AppendLine("    dest := (model at: #navigateTo) asString.");
        sb.AppendLine("    (dest size = 0) ifTrue: [ ^ model ].");
        sb.AppendLine("    page := self drillClassFor: dest.");
        sb.AppendLine("    (page == nil) ifTrue: [ ^ model ].");
        sb.AppendLine("    res := page new update: inner model: (model at: #drillModel).");
        sb.AppendLine("    cmd := res cmd.");
        sb.AppendLine("    drill := (cmd == nil) ifTrue: [ res ] ifFalse: [ res model ].");
        sb.AppendLine("    next := model at: #drillModel putImmutable: drill.");
        sb.AppendLine("    (cmd == nil) ifTrue: [ ^ next ].");
        sb.AppendLine("    ^ next withCmd: cmd");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{cls} >> drillView: name model: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | page body |");
        sb.AppendLine("    page := self drillClassFor: name.");
        sb.AppendLine("    (page == nil) ifTrue: [");
        sb.AppendLine("        ^ Label new text: ('Unknown drill ' , name); color: '#B00020'; yourself");
        sb.AppendLine("    ].");
        sb.AppendLine("    body := page new");
        sb.AppendLine("        view: (model at: #drillModel)");
        sb.AppendLine("        dispatch: [ :m | dispatch value: #{ #type -> #drillMsg. #msg -> m } ].");
        sb.AppendLine("    ^ DockPanel new");
        sb.AppendLine("        backgroundColor: '#FFFFFF';");
        sb.AppendLine("        add: (HorizontalStack new");
        sb.AppendLine("            dock: #top;");
        sb.AppendLine("            padding: 10;");
        sb.AppendLine("            spacing: 12;");
        sb.AppendLine("            backgroundColor: '#FFFFFF';");
        sb.AppendLine("            add: (Button new");
        sb.AppendLine("                text: 'Back';");
        sb.AppendLine("                padding: 8;");
        sb.AppendLine("                cornerRadius: 8;");
        sb.AppendLine("                backgroundColor: '#F2F2F7';");
        sb.AppendLine("                foregroundColor: '#1C1C1E';");
        sb.AppendLine("                onTap: [ dispatch value: #closeDrill ];");
        sb.AppendLine("                yourself);");
        sb.AppendLine("            add: (Label new text: name; alignment: #center; fontSize: 17; bold; color: '#1C1C1E'; yourself);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        add: body;");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
    }

    private static string DemoPageTypeToAppClass(string pageType)
    {
        var name = pageType.Trim();
        if (name.EndsWith("App", StringComparison.Ordinal))
            return name;
        return name + "App";
    }

    private static bool TryDemoList(MauiXamlNode node, PageEmitContext ctx, out string? listName)
    {
        listName = null;
        if (node.Bindings.TryGetValue("ItemsSource", out var demoItems) &&
            !string.IsNullOrWhiteSpace(demoItems.Path))
        {
            listName = demoItems.Path;
            if (IsDemoListPath(listName, ctx))
                return true;
        }
        return node.HasItemTemplate && ctx.DemoEntries.Count > 0 &&
               ctx.DemoEntries.All(d => string.IsNullOrWhiteSpace(d.ListName));
    }

    private static bool IsDemoListPath(string path, PageEmitContext ctx)
    {
        if (path.Equals("Demos", StringComparison.OrdinalIgnoreCase))
            return true;
        return ctx.DemoEntries.Any(d =>
            !string.IsNullOrWhiteSpace(d.ListName) &&
            d.ListName.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    private static string EmitBindableRows(
        MauiXamlNode node,
        string itemsPath,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var prop = ctx.EnsureProperty(itemsPath, isCollection: true);
        var n = ++ctx.TemplatedListCount;
        var suffix = n == 1 ? "" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rows = "bindableRows" + suffix;
        var row = "bindableRow" + suffix;
        var expr = EmitWidgetExpression(UnwrapPlainContentView(node.ItemTemplate!), ctx, diagnostics, indentLevel + 1)
            .Replace("(model at: #", "(item at: #", StringComparison.Ordinal)
            .Replace("#value -> (model at:", "#value -> (item at:", StringComparison.Ordinal);
        var extra = new StringBuilder();
        extra.AppendLine($"{ctx.ClassName} >> {rows}: items dispatch: dispatch [");
        extra.AppendLine("    <protocol: 'ui-views'>");
        extra.AppendLine("    ^ items inject: (VerticalStack new spacing: 20; yourself) into: [ :col :item |");
        extra.AppendLine($"        col add: (self {row}: item dispatch: dispatch)");
        extra.AppendLine("    ]");
        extra.AppendLine("]");
        extra.AppendLine();
        extra.AppendLine($"{ctx.ClassName} >> {row}: item dispatch: dispatch [");
        extra.AppendLine("    <protocol: 'ui-views'>");
        extra.AppendLine($"    ^ {expr.Trim()}");
        extra.Append("]");
        ctx.ExtraMethods.Add(extra.ToString());
        return $"self {rows}: (model at: #{prop.Key}) dispatch: dispatch";
    }

    private static string WrapHeaderFooterChrome(string bodyExpr, string cls, PageEmitContext ctx)
    {
        ctx.ExtraMethods.Add(
            $"{cls} >> headerFooterChrome: body model: model [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | bar ink buttonInk |\n" +
            "    ((model at: #originalTemplate) == true)\n" +
            "        ifTrue: [\n" +
            "            bar := '{AppThemeBinding Light=#ECE7FF, Dark=#2D2363}'.\n" +
            "            ink := '{AppThemeBinding Light=#2A1077, Dark=#E5DEFF}'.\n" +
            "            buttonInk := '{AppThemeBinding Light=#FFFFFF, Dark=#1B0C52}'\n" +
            "        ]\n" +
            "        ifFalse: [\n" +
            "            bar := '#0F766E'.\n" +
            "            ink := '#FFFFFF'.\n" +
            "            buttonInk := '#0F766E'\n" +
            "        ].\n" +
            "    ^ body\n" +
            "]");
        // Chrome colors are baked into the expanded template. Theme swap recolors the bands.
        return
            "(((model at: #originalTemplate) == true)\n" +
            "        ifTrue: [\n" +
            "            " + bodyExpr.Replace("\n", "\n            ") + "\n" +
            "        ]\n" +
            "        ifFalse: [\n" +
            "            " + RecolorHeaderFooter(bodyExpr).Replace("\n", "\n            ") + "\n" +
            "        ])";
    }

    private static string RecolorHeaderFooter(string expr)
    {
        return expr
            .Replace("{AppThemeBinding Light=#ECE7FF, Dark=#2D2363}", "#0F766E", StringComparison.Ordinal)
            .Replace("{AppThemeBinding Light=#2A1077, Dark=#E5DEFF}", "#FFFFFF", StringComparison.Ordinal)
            .Replace("{AppThemeBinding Light=#512BD4, Dark=#A893FF}", "#FFFFFF", StringComparison.Ordinal)
            .Replace("{AppThemeBinding Light=#FFFFFF, Dark=#1B0C52}", "#0F766E", StringComparison.Ordinal);
    }

    private static IEnumerable<string> EmitDemoGalleryCards(
        PageEmitContext ctx,
        string? listName,
        int indentLevel,
        MauiXamlNode? itemTemplate)
    {
        var pad = new string(' ', indentLevel * 4);
        var inner = new string(' ', (indentLevel + 1) * 4);
        var deeper = new string(' ', (indentLevel + 2) * 4);
        var chrome = ReadDemoGalleryCardChrome(ctx, itemTemplate);
        var demos = ctx.DemoEntries.Where(d =>
            string.IsNullOrWhiteSpace(listName) ||
            string.IsNullOrWhiteSpace(d.ListName) ||
            d.ListName.Equals(listName, StringComparison.OrdinalIgnoreCase));
        foreach (var demo in demos)
        {
            var title = MauiNaming.EscapeSmalltalkString(demo.Title);
            var desc = MauiNaming.EscapeSmalltalkString(demo.Description);
            var icon = ResolveDemoGlyph(demo);
            var accent = ResolveDemoAccent(demo);
            if (string.IsNullOrWhiteSpace(demo.Accent))
            {
                var tile = DemoTileAccent(ctx);
                if (!string.IsNullOrWhiteSpace(tile))
                    accent = tile;
            }
            var tap = ctx.UsesPushPopNavigation
                ? $"onTap: [ dispatch value: #{{ #type -> #pushPage. #value -> #{TalkDSLNavStackEmitter.PageKey(demo.PageType)} }} ];"
                : $"onTap: [ dispatch value: #{{ #type -> #openDrill. #value -> {title} }} ];";
            var glyphLabel = icon.Material
                ? $"Label new text: {MauiNaming.EscapeSmalltalkString(icon.Glyph)}; fontFamily: 'MaterialIcons'; fontSize: 22; color: #white; alignment: #center; yourself"
                : $"Label new text: {MauiNaming.EscapeSmalltalkString(icon.Glyph)}; alignment: #center; fontSize: 18; bold; color: #white; yourself";
            // MAUI Icon style: HorizontalTextAlignment Center, VerticalTextAlignment Center.
            // MacCatalyst draws that chevron 17px in from the card edge. The same Material glyph
            // with padding 14 sits 22px in, so a -5 trailing margin lands on the MAUI inset.
            var chevron = icon.Material
                ? "Label new text: '" + "\ue5cc" + "'; fontFamily: 'MaterialIcons'; fontSize: 22; color: " + chrome.Chevron + "; alignment: #center; margin: '0,0,-5,0'; yourself"
                : "Label new text: '›'; fontSize: 22; color: " + chrome.ChevronFallback + "; alignment: #center; margin: '0,0,-5,0'; yourself";
            var sb = new StringBuilder();
            sb.AppendLine("Card new");
            sb.AppendLine($"{pad}padding: {chrome.Padding};");
            sb.AppendLine($"{pad}cornerRadius: {(icon.Material ? chrome.CornerRadius : 16)};");
            sb.AppendLine($"{pad}backgroundColor: {chrome.Background};");
            sb.AppendLine($"{pad}borderColor: {chrome.Border};");
            sb.AppendLine($"{pad}borderThickness: 1;");
            sb.AppendLine($"{pad}{tap}");
            // MAUI DemoCardTemplate is Auto,*,Auto with ColumnSpacing 14, chevron on the trailing edge.
            sb.AppendLine($"{pad}add: (Grid new");
            sb.AppendLine($"{inner}columns: 3;");
            sb.AppendLine($"{inner}columnWidths: 'auto,*,auto';");
            sb.AppendLine($"{inner}spacing: 14;");
            sb.AppendLine($"{inner}add: (Card new");
            sb.AppendLine($"{deeper}width: 44;");
            sb.AppendLine($"{deeper}height: 44;");
            sb.AppendLine($"{deeper}cornerRadius: 12;");
            sb.AppendLine($"{deeper}padding: 0;");
            sb.AppendLine($"{deeper}borderThickness: 0;");
            sb.AppendLine($"{deeper}verticalAlignment: #center;");
            sb.AppendLine($"{deeper}backgroundColor: '{accent}';");
            sb.AppendLine($"{deeper}add: ({glyphLabel});");
            sb.AppendLine($"{deeper}yourself);");
            sb.AppendLine($"{inner}add: (VerticalStack new");
            sb.AppendLine($"{deeper}spacing: 2;");
            sb.AppendLine($"{deeper}column: 1;");
            sb.AppendLine($"{deeper}verticalAlignment: #center;");
            sb.AppendLine($"{deeper}add: (Label new text: {title}; fontSize: 17; fontFamily: 'InterSemiBold'; color: {chrome.Title}; yourself);");
            sb.AppendLine($"{deeper}add: (Label new text: {desc}; fontSize: 13; fontFamily: 'InterRegular'; color: {chrome.Description}; yourself);");
            sb.AppendLine($"{deeper}yourself);");
            sb.AppendLine($"{inner}add: ({chevron.Replace("yourself", "column: 2; verticalAlignment: #center; yourself")});");
            sb.AppendLine($"{inner}yourself);");
            sb.Append($"{pad}yourself");
            yield return sb.ToString().TrimEnd();
        }
    }

    private readonly record struct DemoGalleryCardChrome(
        string Padding,
        int CornerRadius,
        string Background,
        string Border,
        string Title,
        string Description,
        string Chevron,
        string ChevronFallback);

    /// <summary>
    /// Home-gallery cards copy the BindableLayout item template after styles resolve, so
    /// <c>Style=Card</c> keeps <c>{AppThemeBinding Light=…, Dark=…}</c> instead of light hex.
    /// </summary>
    private static DemoGalleryCardChrome ReadDemoGalleryCardChrome(PageEmitContext ctx, MauiXamlNode? itemTemplate)
    {
        var card = FindDemoGalleryCardNode(itemTemplate);
        var title = FindDemoGalleryBoundLabel(itemTemplate, "Title");
        var description = FindDemoGalleryBoundLabel(itemTemplate, "Description");
        var chevron = FindDemoGalleryChevronLabel(itemTemplate);
        var catalog = ctx.StyleCatalog;
        var background = DemoTemplateColor(card, "Background", "BackgroundColor")
            ?? QuoteThemeOrFallback(catalog, "SurfaceLight", "SurfaceDark", "#FFFFFF", "#1D1B27");
        var border = DemoTemplateColor(card, "BorderColor", "Stroke")
            ?? QuoteThemeOrFallback(catalog, "OutlineLight", "OutlineDark", "#E3E0EC", "#353146");
        var titleColor = DemoTemplateColor(title, "TextColor", "Color")
            ?? QuoteThemeOrFallback(catalog, "TextPrimaryLight", "TextPrimaryDark", "#17151F", "#F4F2FA");
        var descriptionColor = DemoTemplateColor(description, "TextColor", "Color")
            ?? QuoteThemeOrFallback(catalog, "TextSecondaryLight", "TextSecondaryDark", "#5B5670", "#ADA8BF");
        var chevronColor = DemoTemplateColor(chevron, "TextColor", "Color")
            ?? QuoteThemeOrFallback(catalog, "TextTertiaryLight", "TextTertiaryDark", "#6B6682", "#8C879F");
        var padding = "14";
        if (card is not null &&
            card.Attributes.TryGetValue("Padding", out var padRaw) &&
            !string.IsNullOrWhiteSpace(padRaw))
            padding = padRaw.Contains(',', StringComparison.Ordinal)
                ? MauiNaming.EscapeSmalltalkString(padRaw.Trim())
                : padRaw.Trim();
        var radius = 18;
        if (card is not null && TryExtractFirstNumber(card, "CornerRadius", out var radiusText) &&
            int.TryParse(radiusText, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var parsedRadius))
            radius = parsedRadius;
        return new DemoGalleryCardChrome(
            padding, radius, background, border, titleColor, descriptionColor, chevronColor, "'#9CA3AF'");
    }

    private static string QuoteThemeOrFallback(
        MauiStyleCatalog? catalog,
        string lightKey,
        string darkKey,
        string fallbackLight,
        string fallbackDark)
    {
        if (catalog is not null &&
            catalog.TryResolveColorToken(lightKey, out _) &&
            catalog.TryResolveColorToken(darkKey, out _))
            return MauiNaming.EscapeSmalltalkString(catalog.ThemeBinding(lightKey, darkKey, fallbackLight, fallbackDark));
        return MauiNaming.EscapeSmalltalkString(fallbackLight);
    }

    private static string? DemoTemplateColor(MauiXamlNode? node, params string[] attrs)
    {
        if (node is null) return null;
        foreach (var attr in attrs)
        {
            if (TryExtractColor(node, attr, out var color) && !string.IsNullOrWhiteSpace(color))
                return color;
        }
        return null;
    }

    private static MauiXamlNode? FindDemoGalleryCardNode(MauiXamlNode? itemTemplate)
    {
        if (itemTemplate is null) return null;
        var root = UnwrapPlainContentView(itemTemplate);
        if (root.ElementName.Equals("Border", StringComparison.OrdinalIgnoreCase) ||
            root.ElementName.Equals("Frame", StringComparison.OrdinalIgnoreCase))
            return root;
        return FindXamlDescendant(root, "Border") ?? FindXamlDescendant(root, "Frame");
    }

    private static MauiXamlNode? FindDemoGalleryBoundLabel(MauiXamlNode? itemTemplate, string path)
    {
        if (itemTemplate is null) return null;
        foreach (var node in WalkXaml(UnwrapPlainContentView(itemTemplate)))
        {
            if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
                continue;
            if (node.Bindings.TryGetValue("Text", out var binding) &&
                (binding.Path.Equals(path, StringComparison.OrdinalIgnoreCase) ||
                 binding.Path.EndsWith("." + path, StringComparison.OrdinalIgnoreCase)))
                return node;
        }
        return null;
    }

    private static MauiXamlNode? FindDemoGalleryChevronLabel(MauiXamlNode? itemTemplate)
    {
        if (itemTemplate is null) return null;
        MauiXamlNode? last = null;
        foreach (var node in WalkXaml(UnwrapPlainContentView(itemTemplate)))
        {
            if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
                continue;
            if (node.Bindings.TryGetValue("Text", out var binding) &&
                (binding.Path.Equals("Title", StringComparison.OrdinalIgnoreCase) ||
                 binding.Path.Equals("Description", StringComparison.OrdinalIgnoreCase) ||
                 binding.Path.Equals("Glyph", StringComparison.OrdinalIgnoreCase) ||
                 binding.Path.EndsWith(".Title", StringComparison.OrdinalIgnoreCase) ||
                 binding.Path.EndsWith(".Description", StringComparison.OrdinalIgnoreCase) ||
                 binding.Path.EndsWith(".Glyph", StringComparison.OrdinalIgnoreCase)))
                continue;
            last = node;
            if (node.GridColumn == 2)
                return node;
            if (node.Attributes.TryGetValue("Text", out var text) &&
                (text.Contains("Chevron", StringComparison.OrdinalIgnoreCase) ||
                 text.Contains('\ue5cc') ||
                 text.Contains('›')))
                return node;
        }
        return last;
    }

    private static IEnumerable<MauiXamlNode> WalkXaml(MauiXamlNode node)
    {
        yield return node;
        foreach (var child in node.Children)
        {
            foreach (var nested in WalkXaml(child))
                yield return nested;
        }
    }

    private static (string Glyph, bool Material) ResolveDemoGlyph(MauiDemoEntry demo)
    {
        var name = demo.Glyph ?? "";
        var mapped = name switch
        {
            "Link" => "\ue157",
            "AccountTree" => "\ue97a",
            "Style" => "\ue41d",
            "ViewAgenda" => "\ue8e9",
            "Groups" => "\uf233",
            "WebAsset" => "\ue069",
            "FindInPage" => "\ue880",
            "Opacity" => "\ue3af",
            "RotateRight" => "\ue419",
            "ZoomOutMap" => "\ue56b",
            "OpenWith" => "\ue89f",
            "Palette" => "\ue40a",
            "ShowChart" => "\ue6e1",
            "Code" => "\ue86f",
            "DataObject" => "\uead3",
            "DataArray" => "\uead1",
            "SwapHoriz" => "\ue8d4",
            "TextFormat" => "\ue165",
            "Tune" => "\ue429",
            "Route" => "\ueacd",
            "TouchApp" => "\ue913",
            "ToggleOn" => "\ue9f6",
            "Colorize" => "\ue3b8",
            "Person" => "\ue7fd",
            "NorthWest" => "\uf1e2",
            "DashboardCustomize" => "\ue99b",
            "HelpOutline" => "\ue8fd",
            "FormatQuote" => "\ue244",
            "CallMerge" => "\ue0b3",
            "Merge" => "\ueb98",
            "Layers" => "\ue53b",
            "ExpandMore" => "\ue5cf",
            "PersonAdd" => "\ue7fe",
            "Dialpad" => "\ue0bc",
            "Bolt" => "\uea0b",
            "ListAlt" => "\ue0ee",
            "CompareArrows" => "\ue915",
            "FormatColorFill" => "\ue23a",
            "Checklist" => "\ue6b1",
            "Animation" => "\ue71c",
            "AspectRatio" => "\ue85b",
            "Devices" => "\ue1b1",
            "ScreenRotation" => "\ue1c1",
            "Notes" => "\ue26c",
            "ViewList" => "\ue8ef",
            "Widgets" => "\ue75e",
            "AltRoute" => "\uf184",
            "Check" => "\ue5ca",
            "Close" => "\ue5cd",
            _ => ""
        };
        if (mapped.Length > 0)
            return (mapped, true);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var lit = ResolveMaterialIconLiteral("{x:Static local:MaterialIcons." + name + "}");
            if (!lit.StartsWith("{x:Static", StringComparison.Ordinal))
                return (lit, true);
        }
        if (!string.IsNullOrWhiteSpace(demo.Title))
            return (demo.Title.Trim()[..1].ToUpperInvariant(), false);
        return ("?", false);
    }

    private static string? DemoTileAccent(PageEmitContext ctx)
    {
        var root = ctx.RootContent;
        string? found = null;
        void Walk(MauiXamlNode? node)
        {
            if (node is null || found is not null)
                return;
            if (node.Attributes.TryGetValue("Background", out var bg) &&
                bg.StartsWith('#') &&
                node.Attributes.TryGetValue("WidthRequest", out var w) &&
                w is "44")
            {
                found = bg;
                return;
            }
            if (node.ItemTemplate is not null)
                Walk(node.ItemTemplate);
            foreach (var child in node.Children)
                Walk(child);
        }
        Walk(root);
        return found;
    }

    private static string ResolveDemoAccent(MauiDemoEntry demo)
    {
        var accent = demo.Accent ?? "";
        if (accent.Contains("Page", StringComparison.OrdinalIgnoreCase) ||
            accent.Contains("Teal", StringComparison.OrdinalIgnoreCase))
            return "#0D9488";
        if (accent.Contains("Control", StringComparison.OrdinalIgnoreCase) ||
            accent.Contains("Violet", StringComparison.OrdinalIgnoreCase))
            return "#7C5CFF";
        if (string.Equals(demo.ListName, "PageDemos", StringComparison.OrdinalIgnoreCase))
            return "#0D9488";
        if (string.Equals(demo.ListName, "ControlDemos", StringComparison.OrdinalIgnoreCase))
            return "#7C5CFF";
        return DemoAccentHex(accent);
    }

    private static string DemoAccentHex(string accent) => accent switch
    {
        "Blue" => "#3B82F6",
        "Violet" => "#7C5CFF",
        "Teal" => "#0D9488",
        "Sky" => "#0284C7",
        "Orange" => "#EA580C",
        "Green" => "#16A34A",
        "Rose" => "#F43F5E",
        "Pink" => "#EC4899",
        "DeepTeal" => "#0F766E",
        "DeepViolet" => "#5B21B6",
        "DeepBlue" => "#1D4ED8",
        "DeepRose" => "#BE123C",
        "DeepPink" => "#BE185D",
        _ => "#EC4899"
    };

    private static void SeedPushPopDemoGallery(PageEmitContext ctx)
    {
        var count = ctx.EnsureProperty("DemoCount");
        if (string.IsNullOrWhiteSpace(count.TalkDSLDefault) || count.TalkDSLDefault is "''" or "0")
            count.TalkDSLDefault = ctx.DemoEntries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var filters = ctx.EnsureProperty("FilterOptions", isCollection: true);
        if (string.IsNullOrWhiteSpace(filters.TalkDSLDefault) || filters.TalkDSLDefault is "#( )" or "''")
        {
            var names = new List<string> { "All" };
            foreach (var demo in ctx.DemoEntries)
            {
                var name = string.IsNullOrWhiteSpace(demo.ListName) ? "Demos" : demo.ListName!;
                if (!names.Contains(name, StringComparer.Ordinal))
                    names.Add(name);
            }
            filters.TalkDSLDefault = "#( " + string.Join(" ", names.Select(n => "#{ #name -> " + MauiNaming.EscapeSmalltalkString(n) + " }")) + " )";
        }

        ctx.EnsureProperty("SearchText").TalkDSLDefault = "''";
        ctx.EnsureProperty("SelectedFilter").TalkDSLDefault = "'All'";

        var catalog = ctx.EnsureProperty("DemoCatalog", isCollection: true);
        var grouped = BuildGroupedDemoCatalogLiteral(ctx);
        if (string.IsNullOrWhiteSpace(catalog.TalkDSLDefault) || catalog.TalkDSLDefault is "#( )" or "''")
            catalog.TalkDSLDefault = grouped;

        var groups = ctx.EnsureProperty("Groups", isCollection: true);
        if (string.IsNullOrWhiteSpace(groups.TalkDSLDefault) || groups.TalkDSLDefault is "#( )" or "''")
            groups.TalkDSLDefault = grouped;
    }

    private static string BuildGroupedDemoCatalogLiteral(PageEmitContext ctx)
    {
        var groups = new List<string>();
        foreach (var category in ctx.DemoEntries.Select(d => d.ListName ?? "Demos").Distinct(StringComparer.Ordinal))
        {
            var demos = ctx.DemoEntries.Where(d => string.Equals(d.ListName ?? "Demos", category, StringComparison.Ordinal)).ToList();
            var accent = ResolveDemoAccent(demos[0]);
            var rows = demos.Select(demo =>
            {
                var icon = ResolveDemoGlyph(demo);
                var pageKey = TalkDSLNavStackEmitter.PageKey(demo.PageType);
                return "#{ #title -> " + MauiNaming.EscapeSmalltalkString(demo.Title) +
                       ". #description -> " + MauiNaming.EscapeSmalltalkString(demo.Description) +
                       ". #glyph -> " + MauiNaming.EscapeSmalltalkString(icon.Glyph) +
                       ". #accent -> " + MauiNaming.EscapeSmalltalkString(ResolveDemoAccent(demo)) +
                       ". #category -> " + MauiNaming.EscapeSmalltalkString(category) +
                       ". #page -> #" + pageKey +
                       ". #pageName -> " + MauiNaming.EscapeSmalltalkString(demo.PageType) + " }";
            });
            groups.Add("#{ #name -> " + MauiNaming.EscapeSmalltalkString(category) +
                       ". #count -> " + demos.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                       ". #accent -> " + MauiNaming.EscapeSmalltalkString(accent) +
                       ". #demos -> #( " + string.Join(" ", rows) + " ) }");
        }
        return "#( " + string.Join(" ", groups) + " )";
    }

    private static void EmitPushPopDemoGalleryUpdateBranches(StringBuilder sb, HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("searchDemos"))
        {
            sb.AppendLine("        #searchDemos -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #searchText putImmutable: (((msg at: #value) asString) trim).");
            sb.AppendLine("            self applyDemoFilter: next");
            sb.AppendLine("        ].");
        }
        if (emittedBranches.Add("selectDemoFilter"))
        {
            sb.AppendLine("        #selectDemoFilter -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #selectedFilter putImmutable: ((msg at: #value) asString).");
            sb.AppendLine("            self applyDemoFilter: next");
            sb.AppendLine("        ].");
        }
    }

    private static void EnsurePushPopDemoGalleryMethods(PageEmitContext ctx)
    {
        if (ctx.ExtraMethods.Any(m => m.Contains(">> applyDemoFilter:", StringComparison.Ordinal)))
            return;

        ctx.ExtraMethods.Add(
            ctx.ClassName + " >> applyDemoFilter: model [\n" +
            "    <protocol: 'mvu-lifecycle'>\n" +
            "    | q selected groups |\n" +
            "    q := (((model at: #searchText) asString) asLowercase).\n" +
            "    selected := (model at: #selectedFilter) asString.\n" +
            "    groups := (model at: #demoCatalog) inject: #( ) into: [ :acc :group |\n" +
            "        | demos |\n" +
            "        ((selected == 'All') or: [ selected == ((group at: #name) asString) ])\n" +
            "            ifTrue: [\n" +
            "                demos := (group at: #demos) select: [ :d |\n" +
            "                    (q size == 0) or: [\n" +
            "                        ((((d at: #title) asString) asLowercase) includesSubstring: q) or: [\n" +
            "                            ((((d at: #description) asString) asLowercase) includesSubstring: q) or: [\n" +
            "                                (((d at: #pageName) asString) asLowercase) includesSubstring: q\n" +
            "                            ]\n" +
            "                        ]\n" +
            "                    ]\n" +
            "                ].\n" +
            "                ((demos size) > 0)\n" +
            "                    ifTrue: [ acc addImmutable: (#{ #name -> (group at: #name). #count -> (demos size). #accent -> (group at: #accent). #demos -> demos }) ]\n" +
            "                    ifFalse: [ acc ]\n" +
            "            ]\n" +
            "            ifFalse: [ acc ]\n" +
            "    ].\n" +
            "    ^ model at: #groups putImmutable: groups\n" +
            "]");

        ctx.ExtraMethods.Add(
            ctx.ClassName + " >> demoFilterChips: model dispatch: dispatch [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    ^ (model at: #filterOptions) inject: (HorizontalStack new spacing: 8; yourself) into: [ :row :item |\n" +
            "        | selected |\n" +
            "        selected := (((item at: #name) asString) == ((model at: #selectedFilter) asString)).\n" +
            "        row add: (Card new\n" +
            "            padding: '18,0';\n" +
            "            cornerRadius: 22;\n" +
            "            height: 44;\n" +
            "            backgroundColor: (selected ifTrue: [ '{AppThemeBinding Light=#512BD4, Dark=#A893FF}' ] ifFalse: [ '{AppThemeBinding Light=#FFFFFF, Dark=#1D1B27}' ]);\n" +
            "            borderColor: (selected ifTrue: [ '{AppThemeBinding Light=#512BD4, Dark=#A893FF}' ] ifFalse: [ '{AppThemeBinding Light=#E3E0EC, Dark=#353146}' ]);\n" +
            "            borderThickness: 1;\n" +
            "            onTap: [ dispatch value: #{ #type -> #selectDemoFilter. #value -> ((item at: #name) asString) } ];\n" +
            "            add: (Label new\n" +
            "                text: (item at: #name) asString;\n" +
            "                verticalAlignment: #center;\n" +
            "                fontSize: 14;\n" +
            "                fontFamily: 'InterMedium';\n" +
            "                color: (selected ifTrue: [ '{AppThemeBinding Light=#FFFFFF, Dark=#1B0C52}' ] ifFalse: [ '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}' ]);\n" +
            "                yourself);\n" +
            "            yourself)\n" +
            "    ]\n" +
            "]");

        ctx.ExtraMethods.Add(
            ctx.ClassName + " >> demoGallery: model dispatch: dispatch [\n" +
            "    <protocol: 'ui-views'>\n" +
            "    | groups |\n" +
            "    groups := model at: #groups.\n" +
            "    ((groups size) == 0) ifTrue: [\n" +
            "        ^ VerticalStack new\n" +
            "            padding: '24,48';\n" +
            "            spacing: 8;\n" +
            "            add: (Label new text: '" + "\uea76" + "'; fontFamily: 'MaterialIcons'; fontSize: 40; alignment: #center; color: '{AppThemeBinding Light=#6B6682, Dark=#8C879F}'; yourself);\n" +
            "            add: (Label new text: 'No demos found'; fontSize: 17; fontFamily: 'InterSemiBold'; alignment: #center; color: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'; yourself);\n" +
            "            add: (Label new text: 'Try a different name or category.'; fontSize: 13; fontFamily: 'InterRegular'; alignment: #center; color: '{AppThemeBinding Light=#5B5670, Dark=#ADA8BF}'; yourself);\n" +
            "            yourself\n" +
            "    ].\n" +
            "    ^ groups inject: (VerticalStack new spacing: 0; yourself) into: [ :col :group |\n" +
            "        col add: (Grid new\n" +
            "            columns: 3;\n" +
            "            columnWidths: 'auto,*,auto';\n" +
            "            padding: '24,20,24,8';\n" +
            "            spacing: 10;\n" +
            "            add: (Ellipse new width: 8; height: 8; fill: ((group at: #accent) asString); verticalAlignment: #center; yourself);\n" +
            "            add: (Label new text: (((group at: #name) asString) asUppercase); column: 1; fontSize: 13; fontFamily: 'InterSemiBold'; characterSpacing: 1; color: '{AppThemeBinding Light=#5B5670, Dark=#ADA8BF}'; verticalAlignment: #center; yourself);\n" +
            "            add: (Label new text: ((group at: #count) asString); column: 2; fontSize: 13; fontFamily: 'InterRegular'; color: '{AppThemeBinding Light=#5B5670, Dark=#ADA8BF}'; verticalAlignment: #center; yourself);\n" +
            "            yourself).\n" +
            "        col := (group at: #demos) inject: col into: [ :stack :demo |\n" +
            "            stack add: (VerticalStack new\n" +
            "                spacing: 0;\n" +
            "                padding: '20,5';\n" +
            "                add: (Card new\n" +
            "                    padding: 14;\n" +
            "                    cornerRadius: 18;\n" +
            "                    backgroundColor: '{AppThemeBinding Light=#FFFFFF, Dark=#1D1B27}';\n" +
            "                    borderColor: '{AppThemeBinding Light=#E3E0EC, Dark=#353146}';\n" +
            "                    borderThickness: 1;\n" +
            "                    onTap: [ dispatch value: #{ #type -> #pushPage. #value -> (demo at: #page) } ];\n" +
            "                    add: (Grid new\n" +
            "                        columns: 3;\n" +
            "                        columnWidths: 'auto,*,auto';\n" +
            "                        spacing: 14;\n" +
            "                        add: (Card new\n" +
            "                            width: 44;\n" +
            "                            height: 44;\n" +
            "                            cornerRadius: 12;\n" +
            "                            padding: 0;\n" +
            "                            borderThickness: 0;\n" +
            "                            verticalAlignment: #center;\n" +
            "                            backgroundColor: ((demo at: #accent) asString);\n" +
            "                            add: (Label new text: ((demo at: #glyph) asString); fontFamily: 'MaterialIcons'; fontSize: 22; color: #white; alignment: #center; yourself);\n" +
            "                            yourself);\n" +
            "                        add: (VerticalStack new\n" +
            "                            spacing: 2;\n" +
            "                            column: 1;\n" +
            "                            verticalAlignment: #center;\n" +
            "                            add: (Label new text: ((demo at: #title) asString); fontSize: 17; fontFamily: 'InterSemiBold'; color: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'; yourself);\n" +
            "                            add: (Label new text: ((demo at: #description) asString); fontSize: 13; fontFamily: 'InterRegular'; color: '{AppThemeBinding Light=#5B5670, Dark=#ADA8BF}'; yourself);\n" +
            "                            yourself);\n" +
            "                        add: (Label new text: '" + "\ue5cc" + "'; fontFamily: 'MaterialIcons'; fontSize: 22; color: " + QuoteThemeOrFallback(ctx.StyleCatalog, "TextTertiaryLight", "TextTertiaryDark", "#6B6682", "#8C879F") + "; alignment: #center; margin: '0,0,-5,0'; column: 2; verticalAlignment: #center; yourself);\n" +
            "                        yourself);\n" +
            "                    yourself);\n" +
            "                yourself)\n" +
            "        ].\n" +
            "        col\n" +
            "    ]\n" +
            "]");
    }

    private static string EmitGroupedDemoGallery(PageEmitContext ctx, MauiXamlNode node, string pad, int indentLevel)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ScrollView new");
        sb.AppendLine($"{pad}rowWeight: 1;");
        sb.AppendLine($"{pad}add: (self demoGallery: model dispatch: dispatch);");
        if (node.Footer is not null)
        {
            var footer = EmitWidgetExpression(node.Footer, ctx, new List<MauiMigrationDiagnostic>(), indentLevel + 1).Trim();
            sb.AppendLine($"{pad}add: ({footer});");
        }
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static void EnsureEasingGalleryModel(PageEmitContext ctx)
    {
        ctx.EnsureProperty("ShowEditor", isBoolean: true);
        ctx.EnsureProperty("EditorTitle").TalkDSLDefault = "''";
        ctx.EnsureProperty("EditorEasing").TalkDSLDefault = "'Linear'";
        ctx.EnsureProperty("EditorPathData").TalkDSLDefault = "''";
        ctx.EnsureProperty("EditorPathStroke").TalkDSLDefault = "'#EC4899'";
        ctx.EnsureProperty("IsPlaying", isBoolean: true);
        var duration = ctx.EnsureProperty("Duration");
        duration.TalkDSLDefault = "2500";
        ctx.EditableKeys.Add(duration.Key);
        var rate = ctx.EnsureProperty("Rate");
        rate.TalkDSLDefault = "16";
        ctx.EditableKeys.Add(rate.Key);
        var looping = ctx.EnsureProperty("IsLooping", isBoolean: true);
        ctx.EditableKeys.Add(looping.Key);
        var playEpoch = ctx.EnsureProperty("PlayEpoch");
        playEpoch.TalkDSLDefault = "0";
        var resetEpoch = ctx.EnsureProperty("ResetEpoch");
        resetEpoch.TalkDSLDefault = "0";
    }

    private static bool TreeContainsElement(MauiXamlNode? node, string elementName)
    {
        if (node is null) return false;
        if (node.ElementName.Equals(elementName, StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeContainsElement(child, elementName))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Gallery ↔ inline easing editor (MAUI double-tap → <c>EasingEditorPage</c>).
    /// </summary>
    private static string WrapEasingGalleryWithEditor(string galleryExpr)
    {
        return
            "((model at: #showEditor) == true) ifTrue: [\n" +
            "        " + EmitInlineEasingEditorView(includeBackButton: true).Replace("\n", "\n        ") + "\n" +
            "    ] ifFalse: [\n" +
            "        " + galleryExpr.Replace("\n", "\n        ") + "\n" +
            "    ]";
    }

    private static string EmitInlineEasingEditorView(bool includeBackButton)
    {
        var backLine = includeBackButton
            ? "                    add: (Button new text: '← Easings'; onTap: [ dispatch value: #closeEasingEditor ]; foregroundColor: '#007AFF'; backgroundColor: '#00000000'; yourself);\n"
            : "";
        // Verbatim string — ST `#{}` dicts must not be parsed as C# interpolation holes.
        var body = @"
ScrollView new
    add: (VerticalStack new
        spacing: 16;
        padding: 20;
__BACK__        add: (Label new text: 'Animation · Easing editor'; fontSize: 12; color: '#7C3AED'; yourself);
        add: (Label new text: (model at: #editorTitle) asString; fontSize: 28; bold; yourself);
        add: (Label new text: 'An Animation with two child animations moves the tile using this easing. Tap play, then try another duration, rate, or looping.'; fontSize: 16; color: '#5B5670'; yourself);
        add: (Card new
            padding: 0;
            cornerRadius: 16;
            backgroundColor: '#FFFFFF';
            borderColor: '#E3E0EC';
            strokeThickness: 1;
            add: (VerticalStack new
                spacing: 0;
                add: (Path new
                    data: (model at: #editorPathData) asString;
                    stroke: (model at: #editorPathStroke) asString;
                    strokeThickness: 2.5;
                    width: 280;
                    height: 180;
                    yourself);
                add: (EasingTrack new
                    easing: (model at: #editorEasing) asString;
                    durationMs: (model at: #duration);
                    rateMs: (model at: #rate);
                    isPlaying: ((model at: #isPlaying) == true);
                    isLooping: ((model at: #isLooping) == true);
                    playEpoch: (model at: #playEpoch);
                    resetEpoch: (model at: #resetEpoch);
                    onDone: [ dispatch value: #easingPlayDone ];
                    height: 80;
                    yourself);
                yourself);
            yourself);
        add: (Card new
            padding: 16;
            cornerRadius: 16;
            backgroundColor: '#FFFFFF';
            add: (VerticalStack new
                spacing: 12;
                add: (HorizontalStack new
                    spacing: 16;
                    alignment: #center;
                    add: (Button new text: 'Reset'; onTap: [ dispatch value: #resetEasing ]; backgroundColor: '#5B21B6'; foregroundColor: '#FFFFFF'; cornerRadius: 24; padding: 12; yourself);
                    add: (Button new text: (((model at: #isPlaying) == true) ifTrue: [ 'Pause' ] ifFalse: [ 'Play' ]); onTap: [ dispatch value: #playEasing ]; backgroundColor: '#BE185D'; foregroundColor: '#FFFFFF'; cornerRadius: 24; padding: 12; yourself);
                    yourself);
                add: (Label new text: 'Duration'; yourself);
                add: (Slider new value: (model at: #duration); min: 0; max: 3000; onChange: [ :val | dispatch value: #{ #type -> #setDuration. #value -> val } ]; yourself);
                add: (Label new text: ((model at: #duration) asString , ' ms'); yourself);
                add: (Label new text: 'Rate'; yourself);
                add: (TextField new text: (model at: #rate) asString; onChange: [ :val | dispatch value: #{ #type -> #setRate. #value -> val } ]; yourself);
                add: (HorizontalStack new
                    spacing: 12;
                    add: (Label new text: 'Loop'; yourself);
                    add: (Switch new isOn: (model at: #isLooping); onChange: [ :val | dispatch value: #{ #type -> #setIsLooping. #value -> val } ]; yourself);
                    yourself);
                yourself);
            yourself);
        yourself);
    yourself".TrimStart();
        return body.Replace("__BACK__", backLine, StringComparison.Ordinal).Trim();
    }

    private static bool TreeHasAppThemeMarkup(MauiXamlNode? node)
    {
        if (node is null) return false;
        foreach (var raw in node.Attributes.Values)
        {
            if (AppThemeBindingResolver.IsAppThemeBinding(raw) ||
                AppThemeBindingResolver.IsAppThemeResource(raw, out _))
                return true;
        }

        foreach (var child in node.Children)
        {
            if (TreeHasAppThemeMarkup(child))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Inject <c>userAppTheme:</c> so Live / desktop hosts resolve AppThemeBinding without flipping Fluent chrome.
    /// </summary>
    private static string EnsureFlowDirectionCascade(string widgetExpr)
    {
        const string cascade =
            "flowDirection: (((model at: #rtlFlow) == true) ifTrue: [ #rtl ] ifFalse: [ #ltr ])";
        if (widgetExpr.Contains("flowDirection:", StringComparison.Ordinal))
            return widgetExpr;

        var addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
        if (addIdx >= 0)
        {
            var lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            var pad = widgetExpr[lineStart..addIdx];
            return widgetExpr.Insert(addIdx, $"{cascade};\n{pad}");
        }

        var semiIdx = widgetExpr.LastIndexOf("; yourself", StringComparison.Ordinal);
        if (semiIdx >= 0)
            return widgetExpr.Insert(semiIdx, "; " + cascade);
        return widgetExpr;
    }

    private static string EnsureUserAppThemeCascade(string widgetExpr)
    {
        const string cascade =
            "userAppTheme: (((model at: #isDarkTheme) == true) ifTrue: [ #dark ] ifFalse: [ #light ])";
        if (widgetExpr.Contains("userAppTheme:", StringComparison.Ordinal))
            return widgetExpr;

        var addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
        if (addIdx >= 0)
        {
            var lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            var pad = widgetExpr[lineStart..addIdx];
            return widgetExpr.Insert(addIdx, $"{cascade};\n{pad}");
        }

        var semiIdx = widgetExpr.LastIndexOf("; yourself", StringComparison.Ordinal);
        if (semiIdx >= 0)
            return widgetExpr.Insert(semiIdx, $"; {cascade}");

        var bareIdx = widgetExpr.LastIndexOf("yourself", StringComparison.Ordinal);
        if (bareIdx >= 0)
            return widgetExpr.Insert(bareIdx, $"{cascade}; ");

        return widgetExpr;
    }

    /// <summary>
    /// Wraps Detail content in Mac Catalyst / MAUI NavigationPage chrome: page title only
    /// (hamburger is platform chrome; body keeps "Open menu" for explicit toggle).
    /// Skips when the Detail tree already includes a title row.
    /// </summary>
    private static string? TryHostedPageView(MauiProjectInfo project, string? pageName)
    {
        if (string.IsNullOrWhiteSpace(pageName))
            return null;
        var hosted = project.Pages.FirstOrDefault(p =>
            p.PageName.Equals(pageName, StringComparison.Ordinal));
        if (hosted is null || string.IsNullOrWhiteSpace(hosted.AppClassName))
            return null;
        return $"{hosted.AppClassName} new view: model dispatch: dispatch";
    }

    private static string WrapDetailWithNavigationChrome(string detailBody, string title)
    {
        if (DetailAlreadyHasNavigationChrome(detailBody, title))
            return detailBody;

        var escapedTitle = MauiNaming.EscapeSmalltalkString(title);
        return
            "VerticalStack new\n" +
            "            spacing: 0;\n" +
            "            backgroundColor: '#FFFFFF';\n" +
            "            add: (VerticalStack new\n" +
            "                spacing: 0;\n" +
            "                backgroundColor: '#FFFFFF';\n" +
            $"                add: (Label new text: {escapedTitle}; fontSize: 17; bold; color: '#1C1C1E'; padding: 12; yourself);\n" +
            "                yourself);\n" +
            $"            add: ({detailBody});\n" +
            "            yourself";
    }

    /// <summary>A single page inside a colored <c>NavigationPage</c>: title bar on top, page content filling the rest.</summary>
    private static string WrapSinglePageNavigationBar(string body, string title, string background, string foreground) =>
        "VerticalStack new\n" +
        "        equalChildren: true;\n" +
        "        spacing: 0;\n" +
        "        fillHeight: true;\n" +
        "        add: (Card new\n" +
        "            padding: '16,14';\n" +
        "            cornerRadius: 0;\n" +
        "            borderThickness: 0;\n" +
        "            rowWeight: 0;\n" +
        $"            backgroundColor: {background};\n" +
        $"            add: (Label new text: {MauiNaming.EscapeSmalltalkString(title)}; fontSize: 20; bold; color: {foreground}; yourself);\n" +
        "            yourself);\n" +
        $"        add: (({body}) rowWeight: 1; yourself);\n" +
        "        yourself";

    private static string? NavBarColor(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var value = raw.Trim();
        if (value.StartsWith('#')) return MauiNaming.EscapeSmalltalkString(value);
        return value.All(char.IsLetter) && !value.Equals("Transparent", StringComparison.OrdinalIgnoreCase)
            ? "#" + value.ToLowerInvariant()
            : null;
    }

    private static bool DetailAlreadyHasNavigationChrome(string detailBody, string title)
    {
        var escapedTitle = MauiNaming.EscapeSmalltalkString(title);
        // Avoid double title when Detail XAML/body already renders the NavigationPage title.
        return detailBody.Contains($"text: {escapedTitle}", StringComparison.Ordinal)
            && detailBody.Contains("fontSize: 17", StringComparison.Ordinal);
    }

    /// <summary>
    /// Ensures a migrated stack/card carries a MAUI ContentPage-like surface color when XAML omitted BackgroundColor.
    /// Nested button/label colors must not count as the root surface.
    /// </summary>
    private static string EnsureMauiSurface(string widgetExpr, string hexBackground)
    {
        // Only inspect root cascades before the first child add so nested button backgrounds
        // do not suppress the page/flyout surface color.
        var addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
        var probeEnd = addIdx >= 0 ? addIdx : widgetExpr.Length;
        var head = widgetExpr.AsSpan(0, probeEnd);
        if (head.Contains("backgroundColor:", StringComparison.Ordinal))
            return widgetExpr;

        // Multi-line containers end with a bare "yourself" line (no leading ';').
        // Insert the surface color as a cascade immediately before the first root "add:".
        if (addIdx >= 0)
        {
            var lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            var pad = widgetExpr[lineStart..addIdx];
            return widgetExpr.Insert(addIdx, $"backgroundColor: '{hexBackground}';\n{pad}");
        }

        // Single-line leaf/container: insert before the terminating yourself.
        var semiIdx = widgetExpr.LastIndexOf("; yourself", StringComparison.Ordinal);
        if (semiIdx >= 0)
            return widgetExpr.Insert(semiIdx, $"; backgroundColor: '{hexBackground}'");

        var bareIdx = widgetExpr.LastIndexOf("yourself", StringComparison.Ordinal);
        if (bareIdx >= 0)
            return widgetExpr.Insert(bareIdx, $"backgroundColor: '{hexBackground}'; ");

        return widgetExpr;
    }

    /// <summary>
    /// CollectionView / CarouselView item templates are not string rows. Build one card per item with
    /// <c>inject:into:</c>, and open a modal from the row when the page uses PushModalAsync.
    /// </summary>
    private static void PrepareTemplatedListSeeds(MauiPageInfo page, PageEmitContext ctx)
    {
        void Walk(MauiXamlNode? node)
        {
            if (node is null)
                return;
            if ((node.ElementName is "CollectionView" or "ListView" or "CarouselView") &&
                node.ItemTemplate is not null)
            {
                var itemsPath = "Items";
                if (node.Bindings.TryGetValue("ItemsSource", out var itemsBind) &&
                    !string.IsNullOrWhiteSpace(itemsBind.Path) &&
                    itemsBind.Path != ".")
                    itemsPath = itemsBind.Path;
                var prop = ctx.EnsureProperty(itemsPath, isCollection: true);
                if (UsesAnimalDataSeed(page, node))
                {
                    prop.TalkDSLDefault = "'' mauiAnimals";
                }
                else if (UsesNamedColorCatalogSeed(node))
                {
                    prop.TalkDSLDefault = "'' mauiNamedColorCatalog";
                }
                else if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) ||
                         prop.TalkDSLDefault is "#( )" or "''")
                {
                    var seed = TalkDSLModalPageEmitter.SeedExpressionForPage(page.CodeBehindFilePath);
                    if (seed is not null)
                        prop.TalkDSLDefault = seed;
                }
            }
            foreach (var child in node.Children)
                Walk(child);
        }

        Walk(page.RootContent);
    }

    private static bool UsesAnimalDataSeed(MauiPageInfo page, MauiXamlNode node)
    {
        if (node.Bindings.TryGetValue("ItemsSource", out var bind) &&
            bind.Path.Equals("Animals", StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
            return false;
        var text = File.ReadAllText(page.CodeBehindFilePath);
        return text.Contains("AnimalData", StringComparison.Ordinal);
    }

    private static string EmitTemplatedCollection(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        ctx.WidgetsMapped++;
        var isCarousel = node.ElementName.Equals("CarouselView", StringComparison.OrdinalIgnoreCase);
        var isHorizontal = isCarousel ||
            (node.Attributes.TryGetValue("ItemsLayoutOrientation", out var layoutOrient) &&
             layoutOrient.Equals("Horizontal", StringComparison.OrdinalIgnoreCase));
        var itemsPath = "Items";
        if (node.Bindings.TryGetValue("ItemsSource", out var itemsBind) &&
            !string.IsNullOrWhiteSpace(itemsBind.Path) &&
            itemsBind.Path != ".")
            itemsPath = itemsBind.Path;
        var itemsExpr = $"(model at: #{itemsPath})";
        MauiBinding? itemsBindForConv = null;
        node.Bindings.TryGetValue("ItemsSource", out itemsBindForConv);
        if (itemsBindForConv is not null &&
            TryEmitStringToListConverterExpr(itemsBindForConv, ctx, out var stringToListItems))
        {
            itemsExpr = stringToListItems;
            itemsPath = ctx.EnsureProperty(itemsBindForConv.Path, isCollection: false).Key;
        }
        else
        {
            var itemsProp = ctx.EnsureProperty(itemsPath, isCollection: true);
            if (itemsPath.Equals("Animals", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(itemsProp.TalkDSLDefault) ||
                 itemsProp.TalkDSLDefault == "#( )" ||
                 itemsProp.TalkDSLDefault == "''"))
            {
                itemsProp.TalkDSLDefault = "'' mauiAnimals";
            }
            if (UsesNamedColorCatalogSeed(node) &&
                (string.IsNullOrWhiteSpace(itemsProp.TalkDSLDefault) ||
                 itemsProp.TalkDSLDefault is "#( )" or "''"))
                itemsProp.TalkDSLDefault = "'' mauiNamedColorCatalog";
            itemsPath = itemsProp.Key;
            itemsExpr = $"(model at: #{itemsPath})";
        }

        var n = ++ctx.TemplatedListCount;
        var suffix = n == 1 ? "" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rows = (isCarousel ? "animalCards" : "itemRows") + suffix;
        var row = (isCarousel ? "animalCard" : "itemRow") + suffix;
        var pair = "itemPair" + suffix;
        var pad = new string(' ', (indentLevel + 1) * 4);
        var stackClass = isHorizontal ? "HorizontalStack" : "VerticalStack";
        var stackSpacing = isHorizontal ? "8" : "0";
        if (isHorizontal &&
            node.Attributes.TryGetValue("ItemsLayoutItemSpacing", out var itemSpaceText) &&
            double.TryParse(itemSpaceText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var itemSpace) &&
            itemSpace >= 0)
            stackSpacing = ((int)Math.Round(itemSpace)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var gridSpan = 1;
        if (!isCarousel &&
            node.Attributes.TryGetValue("ItemsLayoutSpan", out var spanText) &&
            int.TryParse(spanText, out var parsedSpan) &&
            parsedSpan > 1)
            gridSpan = parsedSpan;
        var vItemSpace = 12;
        if (node.Attributes.TryGetValue("ItemsLayoutVerticalSpacing", out var vSpaceText) &&
            double.TryParse(vSpaceText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var vParsed))
            vItemSpace = (int)Math.Round(vParsed);
        var hItemSpace = 12;
        if (node.Attributes.TryGetValue("ItemsLayoutHorizontalSpacing", out var hSpaceText) &&
            double.TryParse(hSpaceText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var hParsed))
            hItemSpace = (int)Math.Round(hParsed);
        if (gridSpan > 1)
            stackSpacing = vItemSpace.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var expr = EmitWidgetExpression(UnwrapPlainContentView(node.ItemTemplate!), ctx, diagnostics, indentLevel + 1);
        expr = expr.Replace("(model at: #", "(item at: #", StringComparison.Ordinal);
        if (node.InvalidItemTemplate is not null)
        {
            var invalid = EmitWidgetExpression(node.InvalidItemTemplate, ctx, diagnostics, indentLevel + 1)
                .Replace("(model at: #", "(item at: #", StringComparison.Ordinal);
            var yearKey = string.IsNullOrWhiteSpace(node.TemplateSelectorYearKey) ? "dateOfBirthYear" : node.TemplateSelectorYearKey;
            var minYear = node.TemplateSelectorMinYear ?? 1980;
            expr =
                "(((item at: #" + yearKey + ") asNumber) >= " + minYear + ")\n" +
                "        ifTrue: [\n            " + expr.Trim().Replace("\n", "\n            ") + "\n        ]\n" +
                "        ifFalse: [\n            " + invalid.Trim().Replace("\n", "\n            ") + "\n        ]";
        }
        // TwoWay SelectedItem (Booking suggestions) and ItemTappedCommand (Booking hotels)
        // must win over PushModalAsync menu rows.
        var twoWayTap = !isCarousel ? TwoWaySelectedItemMessage(node, ctx) : null;
        var hoistedSelect = !isCarousel && node.HoistedEventCommands.TryGetValue("onSelect", out var selCmd)
            ? selCmd
            : null;
        var tap = twoWayTap
            ?? hoistedSelect
            ?? (ctx.UsesModalNavigation
                ? "pushModal"
                : isCarousel
                    ? "selectCarouselItem"
                    : node.Attributes.TryGetValue("SelectionChanged", out var selectionHandler)
                        ? MapClickedHandlerSymbol(selectionHandler)
                        : node.Attributes.ContainsKey("ssVideoSelect")
                            ? "selectVideo"
                            : ctx.HasSelectedItemColorPreview
                                ? "collectionViewSelectionChanged"
                                : null);
        if (tap is not null)
        {
            var valueExpr = isCarousel
                ? "(item at: #name) asString"
                : "item";
            var tapStmt = $"onTap: [ dispatch value: #{{ #type -> #{tap}. #value -> {valueExpr} }} ]; ";
            var yourself = expr.LastIndexOf("yourself", StringComparison.Ordinal);
            expr = yourself >= 0
                ? expr[..yourself] + tapStmt + expr[yourself..]
                : expr + " " + tapStmt.TrimEnd();
        }

        var extra = new StringBuilder();
        if (gridSpan > 1)
        {
            var colWidths = string.Join(",", Enumerable.Repeat("*", gridSpan));
            extra.AppendLine($"{ctx.ClassName} >> {rows}: items dispatch: dispatch [");
            extra.AppendLine("    <protocol: 'ui-views'>");
            extra.AppendLine(
                $"    ^ (items inGroupsOf: {gridSpan}) inject: (VerticalStack new spacing: {stackSpacing}; yourself) into: [ :col :group |");
            extra.AppendLine($"        col add: (self {pair}: group dispatch: dispatch)");
            extra.AppendLine("    ]");
            extra.AppendLine("]");
            extra.AppendLine();
            extra.AppendLine($"{ctx.ClassName} >> {pair}: pair dispatch: dispatch [");
            extra.AppendLine("    <protocol: 'ui-views'>");
            extra.AppendLine("    | grid |");
            extra.AppendLine("    grid := Grid new");
            extra.AppendLine($"        columnWidths: '{colWidths}';");
            extra.AppendLine($"        spacing: {hItemSpace};");
            extra.AppendLine("        yourself.");
            extra.AppendLine("    ^ (1 to: (pair size)) inject: grid into: [ :g :i |");
            extra.AppendLine(
                $"        g add: ((self {row}: (pair at: i) dispatch: dispatch) column: (i - 1); yourself)");
            extra.AppendLine("    ]");
            extra.AppendLine("]");
            extra.AppendLine();
        }
        else
        {
            extra.AppendLine($"{ctx.ClassName} >> {rows}: items dispatch: dispatch [");
            extra.AppendLine("    <protocol: 'ui-views'>");
            extra.AppendLine(
                $"    ^ items inject: ({stackClass} new spacing: {stackSpacing}; yourself) into: [ :col :item |");
            extra.AppendLine($"        col add: (self {row}: item dispatch: dispatch)");
            extra.AppendLine("    ]");
            extra.AppendLine("]");
            extra.AppendLine();
        }

        extra.AppendLine($"{ctx.ClassName} >> {row}: item dispatch: dispatch [");
        extra.AppendLine("    <protocol: 'ui-views'>");
        extra.AppendLine($"    ^ {expr.Trim()}");
        extra.Append("]");
        ctx.ExtraMethods.Add(extra.ToString());

        // IndicatorView Position: pages as direct ScrollView children (no nested HorizontalStack)
        // so Live WireCarouselPager can index cards and update dots.
        if (isCarousel && ctx.HasIndicatorCarouselDemo)
        {
            var heightLine = "";
            if (node.Attributes.TryGetValue("HeightRequest", out var heightReqInd) &&
                double.TryParse(heightReqInd, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var hInd) && hInd > 0)
                heightLine = $"        height: {hInd.ToString(System.Globalization.CultureInfo.InvariantCulture)};\n";
            var marginLine = "";
            if (node.Attributes.TryGetValue("Margin", out var marginInd) && !string.IsNullOrWhiteSpace(marginInd))
                marginLine = $"        margin: {MauiNaming.EscapeSmalltalkString(marginInd)};\n";
            ctx.ExtraMethods.Add(
                $"{ctx.ClassName} >> indicatorCarousel: model dispatch: dispatch [\n" +
                "    <protocol: 'ui-views'>\n" +
                "    | scroll animals dots |\n" +
                $"    animals := {itemsExpr} ifNil: [ #( ) ].\n" +
                "    dots := self visibleDotCount: animals.\n" +
                "    scroll := ScrollView new\n" +
                "        orientation: #horizontal;\n" +
                marginLine +
                heightLine +
                $"        spacing: {stackSpacing};\n" +
                "        padding: '20,0';\n" +
                "        animationKey: #indicatorCarousel;\n" +
                "        carouselDotCount: dots;\n" +
                "        carouselPosition: (model at: #indicatorIndex);\n" +
                "        onCarouselPosition: [ :idx | dispatch value: #{ #type -> #selectIndicator. #value -> idx } ];\n" +
                "        yourself.\n" +
                $"    ^ animals inject: scroll into: [ :sv :item |\n" +
                $"        sv add: (self {row}: item dispatch: dispatch)\n" +
                "    ]\n" +
                "]");
            return "self indicatorCarousel: model dispatch: dispatch";
        }

        if (ctx.HasDemoGallery && ctx.UsesPushPopNavigation &&
            itemsPath.Equals("filterOptions", StringComparison.OrdinalIgnoreCase))
        {
            EnsurePushPopDemoGalleryMethods(ctx);
            var chipSb = new StringBuilder();
            chipSb.AppendLine("ScrollView new");
            chipSb.AppendLine($"{pad}orientation: #horizontal;");
            if (node.Attributes.TryGetValue("HorizontalScrollBarVisibility", out var chipBar) &&
                !string.IsNullOrWhiteSpace(chipBar))
                chipSb.AppendLine($"{pad}horizontalScrollBarVisibility: #{chipBar.Trim().ToLowerInvariant()};");
            else
                chipSb.AppendLine($"{pad}horizontalScrollBarVisibility: #never;");
            if (node.Attributes.TryGetValue("Margin", out var chipMargin) && !string.IsNullOrWhiteSpace(chipMargin))
                chipSb.AppendLine($"{pad}margin: {MauiNaming.EscapeSmalltalkString(chipMargin)};");
            chipSb.AppendLine($"{pad}height: 44;");
            chipSb.AppendLine($"{pad}add: (HorizontalStack new");
            chipSb.AppendLine($"{pad}    spacing: {stackSpacing};");
            if (node.Header is not null)
            {
                var header = EmitWidgetExpression(node.Header, ctx, diagnostics, indentLevel + 2).Trim();
                chipSb.AppendLine($"{pad}    add: ({header});");
            }
            chipSb.AppendLine($"{pad}    add: (self demoFilterChips: model dispatch: dispatch);");
            if (node.Footer is not null)
            {
                var footer = EmitWidgetExpression(node.Footer, ctx, diagnostics, indentLevel + 2).Trim();
                chipSb.AppendLine($"{pad}    add: ({footer});");
            }
            chipSb.AppendLine($"{pad}    yourself);");
            chipSb.Append($"{pad}yourself");
            return chipSb.ToString();
        }

        if (ctx.HasDemoGallery && ctx.UsesPushPopNavigation &&
            itemsPath.Equals("groups", StringComparison.OrdinalIgnoreCase))
        {
            EnsurePushPopDemoGalleryMethods(ctx);
            return EmitGroupedDemoGallery(ctx, node, pad, indentLevel);
        }

        var sb = new StringBuilder();
        sb.AppendLine("ScrollView new");
        if (isHorizontal)
            sb.AppendLine($"{pad}orientation: #horizontal;");
        if (node.Attributes.TryGetValue("Margin", out var margin) && !string.IsNullOrWhiteSpace(margin))
            sb.AppendLine($"{pad}margin: {MauiNaming.EscapeSmalltalkString(margin)};");
        if (node.Attributes.TryGetValue("HeightRequest", out var heightReq) &&
            double.TryParse(heightReq, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var h) && h > 0)
            sb.AppendLine($"{pad}height: {h.ToString(System.Globalization.CultureInfo.InvariantCulture)};");
        if (node.Attributes.TryGetValue("BackgroundColor", out var listBg) && listBg.Trim().StartsWith('#'))
            sb.AppendLine($"{pad}backgroundColor: {MauiNaming.EscapeSmalltalkString(listBg.Trim())};");
        sb.AppendLine($"{pad}add: ({stackClass} new");
        sb.AppendLine($"{pad}    spacing: {stackSpacing};");
        if (isCarousel)
            sb.AppendLine($"{pad}    padding: '20,0';");
        if (node.Header is not null)
        {
            var header = EmitWidgetExpression(node.Header, ctx, diagnostics, indentLevel + 2).Trim();
            sb.AppendLine($"{pad}    add: ({header});");
        }
        sb.AppendLine($"{pad}    add: (self {rows}: {itemsExpr} dispatch: dispatch);");
        if (node.Footer is not null)
        {
            var footer = EmitWidgetExpression(node.Footer, ctx, diagnostics, indentLevel + 2).Trim();
            sb.AppendLine($"{pad}    add: ({footer});");
        }
        sb.AppendLine($"{pad}    yourself);");
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static string ResolveMicrochartWidget(MauiXamlNode node, PageEmitContext ctx)
    {
        if (!node.Bindings.TryGetValue("Chart", out var bind) ||
            string.IsNullOrWhiteSpace(bind.Path) || bind.Path == ".")
            return "DoughnutChart";
        var path = bind.Path;
        var vm = ctx.ViewModelText ?? "";
        if (vm.Contains("TemperatureChart", StringComparison.Ordinal) &&
            path.Contains("Temperature", StringComparison.OrdinalIgnoreCase))
            return "RadialGaugeChart";
        if (vm.Contains("LightChart", StringComparison.Ordinal) &&
            (path.Contains("Light", StringComparison.OrdinalIgnoreCase) ||
             path.Contains("Ambient", StringComparison.OrdinalIgnoreCase)))
            return "BarGaugeChart";
        return "DoughnutChart";
    }

    private static void EnsureMicrochartGaugeModel(MauiPageInfo page, PageEmitContext ctx)
    {
        void Walk(MauiXamlNode? node)
        {
            if (node is null) return;
            if (node.ElementName.Equals("ChartView", StringComparison.OrdinalIgnoreCase) &&
                node.Bindings.TryGetValue("Chart", out var bind) &&
                !string.IsNullOrWhiteSpace(bind.Path) && bind.Path != ".")
            {
                var kind = ResolveMicrochartWidget(node, ctx);
                if (kind == "RadialGaugeChart")
                    SeedGaugeChartProperties(ctx, bind.Path, radial: true);
                else if (kind == "BarGaugeChart")
                    SeedGaugeChartProperties(ctx, bind.Path, radial: false);
            }
            foreach (var child in node.Children)
                Walk(child);
        }

        Walk(page.RootContent);
        Walk(page.FlyoutContent);
        Walk(page.DetailContent);
    }

    private static void SeedGaugeChartProperties(PageEmitContext ctx, string chartPath, bool radial)
    {
        var prefix = GaugeChartPrefix(chartPath);
        void Seed(string clrSuffix, string fallback)
        {
            var prop = ctx.EnsureProperty(prefix + clrSuffix);
            prop.TalkDSLDefault = fallback;
            prop.TypeName = "double";
        }

        if (radial)
        {
            Seed("Minimum", "60");
            Seed("Maximum", "90");
            Seed("Current", "71");
            Seed("Desired", "76");
        }
        else
        {
            Seed("Minimum", "0");
            Seed("Maximum", "100");
            Seed("Current", "80");
        }
    }

    private static string GaugeChartPrefix(string chartPath)
    {
        var prefix = MauiNaming.ToCamelCase(chartPath);
        if (prefix.EndsWith("Chart", StringComparison.OrdinalIgnoreCase) && prefix.Length > 5)
            prefix = prefix[..^5];
        return prefix;
    }

    private static void EmitGaugeChartBindings(
        PageEmitContext ctx,
        string chartPath,
        List<string> cascades,
        bool radial)
    {
        SeedGaugeChartProperties(ctx, chartPath, radial);
        var prefix = GaugeChartPrefix(chartPath);
        void Bind(string clrSuffix, string keySuffix)
        {
            var prop = ctx.EnsureProperty(prefix + clrSuffix);
            cascades.Add($"{keySuffix}: (model at: #{prop.Key})");
        }

        if (radial)
        {
            Bind("Minimum", "minimum");
            Bind("Maximum", "maximum");
            Bind("Current", "current");
            Bind("Desired", "desired");
            cascades.Add("unit: '°'");
        }
        else
        {
            Bind("Minimum", "minimum");
            Bind("Maximum", "maximum");
            Bind("Current", "current");
            cascades.Add("unit: '%'");
        }
    }

    private static string EmitWidgetExpression(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var expr = EmitWidgetExpressionCore(node, ctx, diagnostics, indentLevel);
        if (node.EnumDataTriggers.Count == 0 || node.Attributes.ContainsKey("ssEnumTriggersApplied"))
            return expr;
        // Layout containers return before the leaf cascade pass: inject the trigger cascades here.
        var cascades = new List<string>();
        ApplyEnumDataTriggerCascades(node, cascades);
        foreach (var cascade in cascades)
            expr = InjectCascade(expr, cascade);
        return expr;
    }

    private static string InjectCascade(string widgetExpr, string cascade)
    {
        var addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
        if (addIdx >= 0)
        {
            var lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            var pad = widgetExpr[lineStart..addIdx];
            return widgetExpr.Insert(addIdx, $"{cascade};\n{pad}");
        }
        var yourselfIdx = widgetExpr.LastIndexOf(" yourself", StringComparison.Ordinal);
        if (yourselfIdx < 0)
            return widgetExpr;
        return widgetExpr[..yourselfIdx].TrimEnd().EndsWith(';')
            ? widgetExpr.Insert(yourselfIdx, $" {cascade};")
            : widgetExpr.Insert(yourselfIdx, $"; {cascade};");
    }

    private static string EmitWidgetExpressionCore(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', (indentLevel + 1) * 4);
        var el = node.ElementName;

        if ((el is "CollectionView" or "ListView" or "CarouselView") && node.ItemTemplate is not null)
            return EmitTemplatedCollection(node, ctx, diagnostics, indentLevel);

        // MAUI IndicatorView → dynamic Position dots (see HasIndicatorCarouselDemo).
        if (el.Equals("IndicatorView", StringComparison.OrdinalIgnoreCase))
        {
            ctx.WidgetsMapped++;
            ctx.HasIndicatorCarouselDemo = true;
            EnsureIndicatorCarouselDemoModel(ctx);
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                node.SourceFile,
                node.Line,
                "IndicatorView",
                "MAUI <IndicatorView> → indicatorDots: (#indicatorIndex + MaximumVisible 12).",
                "Carousel #selectCarouselItem updates Position; tap a dot dispatches #selectIndicator."));
            return "self indicatorDots: model dispatch: dispatch";
        }

        // MAUI SwipeView → SwipeView rightItems: + content (HOST_PARITY: SwipeViewReveal).
        if (el.Equals("SwipeView", StringComparison.OrdinalIgnoreCase))
        {
            ctx.WidgetsMapped++;
            ctx.HasSwipeViewDemo = true;
            EnsureSwipeViewDemoModel(ctx);
            var content = node.Children.FirstOrDefault(c =>
                !c.ElementName.Contains("RightItems", StringComparison.OrdinalIgnoreCase) &&
                !c.ElementName.Equals("SwipeItems", StringComparison.OrdinalIgnoreCase) &&
                !c.ElementName.Equals("SwipeItem", StringComparison.OrdinalIgnoreCase));
            var swipeItem = FindXamlDescendant(node, "SwipeItem");
            var actionText = "Delete";
            var actionBg = "#BE123C";
            var actionMsg = "deleteAnimal";
            if (swipeItem is not null)
            {
                if (swipeItem.Attributes.TryGetValue("Text", out var t) && !string.IsNullOrWhiteSpace(t))
                    actionText = t.Replace("'", "''", StringComparison.Ordinal).Trim();
                if (swipeItem.HoistedEventCommands.TryGetValue("onTap", out var hoisted))
                    actionMsg = hoisted;
            }

            var contentExpr = content is null
                ? "Card new yourself"
                : EmitWidgetExpression(content, ctx, diagnostics, indentLevel + 1).Trim();
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                node.SourceFile,
                node.Line,
                "SwipeView",
                "MAUI <SwipeView> → SwipeView rightItems:/add: (swipe left to reveal).",
                "Live BuildSwipeView; HOST_PARITY: SwipeViewReveal."));
            // Item-template rows use swipeItemRow: so Delete gets the animal name.
            if (ctx.TemplatedListCount > 0)
                return "self swipeItemRow: item dispatch: dispatch";
            return
                "SwipeView new\n" +
                $"{pad}    rightItems: (Button new\n" +
                $"{pad}        text: '{actionText}';\n" +
                $"{pad}        width: 88;\n" +
                $"{pad}        backgroundColor: '{actionBg}';\n" +
                $"{pad}        foregroundColor: '#FFFFFF';\n" +
                $"{pad}        onTap: [ dispatch value: #{{ #type -> #{actionMsg} }} ];\n" +
                $"{pad}        yourself);\n" +
                $"{pad}    add: ({contentExpr});\n" +
                $"{pad}    yourself";
        }

        // MAUI RefreshView → RefreshView isRefreshing:/onRefresh: around ScrollView content.
        if (el.Equals("RefreshView", StringComparison.OrdinalIgnoreCase) && IsBoundRefreshView(node))
        {
            ctx.WidgetsMapped++;
            var child = node.Children.FirstOrDefault();
            var childExpr = child is null
                ? "ScrollView new yourself"
                : EmitWidgetExpression(child, ctx, diagnostics, indentLevel + 1).Trim();
            var refreshingKey = node.Bindings.TryGetValue("IsRefreshing", out var refreshingBinding)
                ? MauiNaming.ToCamelCase(refreshingBinding.Path)
                : "isRefreshing";
            ctx.EnsureProperty(refreshingBinding?.Path ?? "IsRefreshing", isBoolean: true);
            var refreshMsg = node.Bindings.TryGetValue("Command", out var refreshCmd)
                ? ResolveCommandSymbol(refreshCmd.Path, ctx)
                : "refresh";
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                node.SourceFile,
                node.Line,
                "BoundRefreshView",
                $"MAUI <RefreshView> → RefreshView isRefreshing: #{refreshingKey} / onRefresh: #{refreshMsg}."));
            if (child is not null && child.ElementName is not ("ScrollView" or "CollectionView" or "ListView"))
                childExpr = $"ScrollView new add: ({childExpr}); yourself";
            return
                "RefreshView new\n" +
                $"{pad}    isRefreshing: ((model at: #{refreshingKey}) == true);\n" +
                $"{pad}    onRefresh: [ dispatch value: #{{ #type -> #{refreshMsg} }} ];\n" +
                $"{pad}    add: ({childExpr});\n" +
                $"{pad}    yourself";
        }

        if (el.Equals("RefreshView", StringComparison.OrdinalIgnoreCase))
        {
            ctx.WidgetsMapped++;
            ctx.HasRefreshViewDemo = true;
            EnsureRefreshViewDemoModel(ctx);
            var child = node.Children.FirstOrDefault();
            var childExpr = child is null
                ? "ScrollView new yourself"
                : EmitWidgetExpression(child, ctx, diagnostics, indentLevel + 1).Trim();
            var refreshMsg = node.HoistedEventCommands.TryGetValue("onRefresh", out var hoisted)
                ? hoisted
                : "refresh";
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                node.SourceFile,
                node.Line,
                "RefreshView",
                "MAUI <RefreshView> → RefreshView isRefreshing:/onRefresh: (pull-to-refresh).",
                "Live BuildRefreshView; Cmd delay: 2000 → #refreshDone adds items."));
            return
                "RefreshView new\n" +
                $"{pad}    isRefreshing: ((model at: #isRefreshing) == true);\n" +
                $"{pad}    onRefresh: [ dispatch value: #{{ #type -> #{refreshMsg} }} ];\n" +
                $"{pad}    add: ({childExpr});\n" +
                $"{pad}    yourself";
        }

        // Empty filled Grid (hotel tab hairline / selected underline) is a Card, not a stretching stack.
        if (el == "Grid" && node.Children.Count == 0 &&
            (TryExtractColor(node, "BackgroundColor", out _) ||
             TryExtractColor(node, "Background", out _) ||
             TryExtractFirstNumber(node, "HeightRequest", out _)))
        {
            ctx.WidgetsMapped++;
            return EmitEmptyFilledGrid(node, ctx, diagnostics);
        }

        // Grid: first-class TalkDSL Grid when spans or fixed tracks matter; else flatten to stacks.
        if (el == "Grid")
        {
            ctx.WidgetsMapped++;
            if (ShouldEmitFirstClassGrid(node))
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "Grid",
                    "MAUI <Grid> with spans/fixed tracks emitted as first-class Grid (columnWidths:/rowHeights:).",
                    "Live BuildStarGrid + desktop emitter honor auto/star/pixel tracks and rowSpan/columnSpan."));
                return EmitMauiGrid(node, ctx, diagnostics, indentLevel);
            }

            if (IsHeroDecorationGrid(node))
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "Ellipse.HeroDecor",
                    "MAUI hero Ellipse decorations emit as Overlay behind the banner content.",
                    "Negative Margin keeps the circles clipped to the hero card."));
            }
            else
            {
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    node.SourceFile,
                    node.Line,
                    "Grid",
                    "MAUI <Grid> was flattened into nested VerticalStack/HorizontalStack rows for MVP.",
                    "Refine spacing/alignment in view:dispatch: if exact proportional columns are required."));
            }

            return EmitGridAsStacks(node, ctx, diagnostics, indentLevel);
        }

        // CameraView → first-class preview widget (Live Mac host uses FlashCap / AVFoundation).
        if (el.Equals("CameraView", StringComparison.OrdinalIgnoreCase))
            return EmitCameraView(node, ctx, diagnostics);

        // Xamarin camera pages host a custom preview in <ContentPresenter x:Name="cameraControl">.
        if (el.Equals("ContentPresenter", StringComparison.OrdinalIgnoreCase) &&
            IsCameraPreviewPresenter(node))
            return EmitCameraView(node, ctx, diagnostics);

        // DrawingView / CanvasView → first-class ink canvas widget.
        if (el.Equals("DrawingView", StringComparison.OrdinalIgnoreCase) ||
            el.Equals("CanvasView", StringComparison.OrdinalIgnoreCase))
            return EmitDrawingView(node, ctx, diagnostics);

        // Animations sample EasingCard → first-class gallery card (curve + tap preview + editor).
        if (el.Equals("EasingCard", StringComparison.OrdinalIgnoreCase))
            return EmitEasingCard(node, ctx, diagnostics);

        // MAUI Shapes Path → TalkDSL Path (curve data); do not collapse to Spacer.
        if (el.Equals("Path", StringComparison.OrdinalIgnoreCase))
            return EmitPathWidget(node, ctx, diagnostics);

        // FlexLayout Wrap + Basis=100% section headers → WrapStack / VerticalStack segments.
        if (el.Equals("FlexLayout", StringComparison.OrdinalIgnoreCase))
            return EmitFlexLayout(node, ctx, diagnostics, indentLevel);

        // BugSweeper sample Board (AbsoluteLayout + Tile) → first-class BugBoard host widget.
        if (el.Equals("Board", StringComparison.OrdinalIgnoreCase))
            return EmitBugBoard(node, ctx, diagnostics);

        // Game of Life AbsoluteLayout culture plate (filled from code-behind GameCell views).
        if (el.Equals("AbsoluteLayout", StringComparison.OrdinalIgnoreCase) &&
            IsGameOfLifeAbsoluteLayout(node, ctx))
            return EmitLifeBoard(node, ctx, diagnostics);

        // Common MAUI controls without a 1:1 widget → declarative stand-ins (no Gap Label).
        if (TryEmitDeclarativeStandIn(el, node, ctx, diagnostics, out var standIn))
            return standIn;

        string? widgetClass = el switch
        {
            "VerticalStackLayout" => "VerticalStack",
            "HorizontalStackLayout" => "HorizontalStack",
            "StackLayout" => node.Attributes.TryGetValue("ssAdaptiveBreakpoint", out _)
                ? "ResponsiveStack"
                : (node.Attributes.TryGetValue("Orientation", out var orient) &&
                             orient.Equals("Horizontal", StringComparison.OrdinalIgnoreCase)
                ? "HorizontalStack"
                : "VerticalStack"),
            "ScrollView" => "ScrollView",
            "Frame" or "Border" => "Card",
            // DockLayout → DockPanel (MAUI edges + last-child fill). Other layout shells stay stacks.
            "DockLayout" => "DockPanel",
            "AbsoluteLayout" => "AbsoluteLayout",
            "ContentView" or "UniformItemsLayout" or "SemanticOrderView" => "VerticalStack",
            "Label" or "HyperlinkLabel" => "Label",
            "ContentPresenter" => "VerticalStack",
            "Button" => "Button",
            "ImageButton" => "ImageButton",
            "AvatarView" => "AvatarView",
            "Entry" or "Editor" or "SearchBar" => "TextField",
            "DatePicker" => "DatePicker",
            "TimePicker" => "TimePicker",
            "Switch" => "Switch",
            "CheckBox" => "CheckBox",
            "RadioButton" => "RadioButton",
            "Slider" => "Slider",
            "Stepper" => "Stepper",
            "ProgressBar" => "ProgressBar",
            // MAUI ActivityIndicator → TalkDSL Spinner (ActivityIndicator is a Spinner subclass).
            "ActivityIndicator" => "Spinner",
            // CarouselView with ItemTemplate is handled above as horizontal ScrollView cards.
            "CollectionView" or "ListView" or "CarouselView" => "ListView",
            "Picker" => "Picker",
            "Image" => "Image",
            "WebView" or "BlazorWebView" => "WebView",
            "Video" => "Video",
            // Custom star-rating ContentView (Rating + ImageFullStar/ImageEmptyStar bindables).
            "StarRating" => "Label",
            // Range calendar (SelectedDates + SelectRange) → check-in / check-out DatePicker pair.
            "DateRangePicker" => "HorizontalStack",
            // Xamarin.Forms.Maps / MAUI Maps Map (and subclasses) → OpenStreetMap embed centered on the pins.
            "Map" => "WebView",
            "SfCircularChart" => "DoughnutChart",
            // Microcharts.Forms ChartView (Chart="{Binding X}" built in the view model).
            "ChartView" => ResolveMicrochartWidget(node, ctx),
            // Colored BoxView fills a Grid cell (ControlGallery) → Card, not Spacer.
            // HeightRequest=0 placeholders (Sky strip) stay Spacer so Auto rows stay tight.
            "BoxView" when HasSolidBoxFill(node) && !IsZeroSizeBox(node) => "Card",
            "BoxView" => "Spacer",
            // MAUI Slider subclass bound to a Video's Duration + Position (VideoDemos PositionSlider).
            _ when node.Attributes.ContainsKey("ssVideoPositionSlider") => "Slider",
            _ => null
        };

        if (widgetClass is null)
        {
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                node.SourceFile,
                node.Line,
                el,
                $"MAUI control <{el}> does not have a direct built-in TalkDSL widget in MVP; emitted a placeholder Label.",
                "Replace with a custom View subclass or compose using built-in TalkDSL widgets."));

            return $"Label new text: {MauiNaming.EscapeSmalltalkString($"[Unsupported MAUI control: {el}]")}; fontSize: 13; color: #gray; yourself";
        }

        ctx.WidgetsMapped++;
        var cascades = new List<string>();

        AppendCommonVisualProps(node, cascades, diagnostics, ctx);

        // ColorsConverter BoxView preview — bind fill to #backgroundColor when present.
        if (node.ElementName.Equals("BoxView", StringComparison.OrdinalIgnoreCase) &&
            ctx.PropsByKey.ContainsKey("backgroundColor"))
        {
            cascades.RemoveAll(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal));
            cascades.Add("backgroundColor: (model at: #backgroundColor)");
        }
        else if (node.ElementName.Equals("BoxView", StringComparison.OrdinalIgnoreCase) &&
                 node.Bindings.TryGetValue("Color", out var boxColorBind) &&
                 !string.IsNullOrWhiteSpace(boxColorBind.Path) &&
                 boxColorBind.Path != ".")
        {
            var colorProp = ctx.EnsureProperty(boxColorBind.Path);
            cascades.RemoveAll(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal));
            cascades.Add($"backgroundColor: (model at: #{colorProp.Key})");
        }

        switch (widgetClass)
        {
            case "HorizontalStack" when el == "DateRangePicker":
            {
                var (startName, endName) = DateRangePropertyNames(ctx);
                cascades.Insert(0, "spacing: 12");
                foreach (var name in new[] { startName, endName })
                {
                    var key = ctx.EnsureProperty(name).Key;
                    var setter = "set" + char.ToUpperInvariant(key[0]) + key[1..];
                    var caption = Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
                    cascades.Add(
                        "add: (VerticalStack new spacing: 4; " +
                        $"add: (Label new text: {MauiNaming.EscapeSmalltalkString(caption)}; fontSize: 13; color: '#6B6B6B'; yourself); " +
                        $"add: (DatePicker new value: (model at: #{key}) asString; " +
                        $"onChange: [ :val | dispatch value: #{{ #type -> #{setter}. #value -> val }} ]; yourself); yourself)");
                }
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "DateRangePicker",
                    $"Range calendar rendered as {startName} / {endName} DatePickers (two-way)."));
                break;
            }

            case "WebView" when el == "Map":
            {
                var pinsBinding = new[] { "CustomPins", "Pins", "ItemsSource" }
                    .Select(n => node.Bindings.TryGetValue(n, out var b) ? b : null)
                    .FirstOrDefault(b => b is not null && !string.IsNullOrWhiteSpace(b.Path) && b.Path != ".");
                var pinsExpr = pinsBinding is null
                    ? "#( )"
                    : $"(model at: #{ctx.EnsureProperty(pinsBinding.Path, isCollection: true).Key})";
                cascades.Insert(0, $"source: (self mapUrlFor: {pinsExpr})");
                // Every pin, fitted into view (the OSM embed page shows only one marker). The tile URL has to
                // work without a Referer, which WebViews loading an HTML string do not send.
                var helper =
                    $"{ctx.ClassName} >> mapUrlFor: pins [\n" +
                    "    <protocol: 'ui-views'>\n" +
                    "    | markers |\n" +
                    "    ((pins == nil) or: [ pins isEmpty ]) ifTrue: [ ^ 'https://www.openstreetmap.org/export/embed.html?bbox=-180,-60,180,80&layer=mapnik' ].\n" +
                    "    markers := pins inject: '' into: [ :acc :pin | acc , (self mapMarkerFor: pin) ].\n" +
                    "    ^ '<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
                    "<link rel=\"stylesheet\" href=\"https://unpkg.com/leaflet@1.9.4/dist/leaflet.css\">" +
                    "<script src=\"https://unpkg.com/leaflet@1.9.4/dist/leaflet.js\"></script>" +
                    "<style>html,body,#map{margin:0;height:100%}</style></head><body><div id=\"map\"></div><script>" +
                    "var map=L.map(''map'',{zoomControl:false});" +
                    "L.tileLayer(''https://tile.openstreetmap.org/{z}/{x}/{y}.png'',{maxZoom:19,attribution:''&copy; OpenStreetMap contributors''}).addTo(map);" +
                    "var pts=[];' , markers , 'map.fitBounds(pts,{padding:[40,40],maxZoom:15});</script></body></html>'\n" +
                    "]\n\n" +
                    $"{ctx.ClassName} >> mapMarkerFor: pin [\n" +
                    "    <protocol: 'ui-views'>\n" +
                    "    | lat lon label at |\n" +
                    "    lat := pin at: #latitude.\n" +
                    "    lon := pin at: #longitude.\n" +
                    "    (lat == nil) ifTrue: [ lat := (pin at: #position) at: #latitude. lon := (pin at: #position) at: #longitude ].\n" +
                    "    label := pin at: #label.\n" +
                    "    (label == nil) ifTrue: [ label := pin at: #name ].\n" +
                    "    (label == nil) ifTrue: [ label := '' ].\n" +
                    "    at := '[' , lat asString , ',' , lon asString , ']'.\n" +
                    "    ^ 'pts.push(' , at , ');L.marker(' , at , ').addTo(map).bindTooltip(\"' , label asString , '\");'\n" +
                    "]";
                if (!ctx.ExtraMethods.Contains(helper))
                    ctx.ExtraMethods.Add(helper);
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "Map",
                    $"Map rendered as a Leaflet/OpenStreetMap WebView showing every pin of {pinsExpr}."));
                break;
            }

            case "Label" when el == "StarRating":
            {
                var ratingExpr = node.Attributes.TryGetValue("Rating", out var fixedRating)
                    ? fixedRating
                    : "0";
                if (node.Bindings.TryGetValue("Rating", out var ratingBinding) &&
                    !string.IsNullOrWhiteSpace(ratingBinding.Path) && ratingBinding.Path != ".")
                    ratingExpr = $"(model at: #{ctx.EnsureProperty(ratingBinding.Path).Key})";
                cascades.Insert(0, $"text: (self starRating: {ratingExpr})");
                if (!cascades.Any(c => c.StartsWith("color:", StringComparison.Ordinal)))
                    cascades.Add("color: '#F5A623'");
                var helper =
                    $"{ctx.ClassName} >> starRating: value [\n" +
                    "    <protocol: 'ui-views'>\n" +
                    "    | r |\n" +
                    "    r := (value == nil) ifTrue: [ 0 ] ifFalse: [ value asNumber rounded ].\n" +
                    "    r := (r < 0) ifTrue: [ 0 ] ifFalse: [ (r > 5) ifTrue: [ 5 ] ifFalse: [ r ] ].\n" +
                    "    ^ '★★★★★☆☆☆☆☆' copyFrom: 6 - r to: 10 - r\n" +
                    "]";
                if (!ctx.ExtraMethods.Contains(helper))
                    ctx.ExtraMethods.Add(helper);
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "StarRating",
                    $"Star-rating control rendered as a ★☆ Label from {ratingExpr} (0–5, rounded)."));
                break;
            }

            case "Label":
            {
                var textExpr = ResolveTextExpression(node, ctx, fallback: "");
                if (TryXamlNameModelKey(node, out var labelKey) &&
                    labelKey.Equals("message", StringComparison.OrdinalIgnoreCase) &&
                    (textExpr == "''" || textExpr == MauiNaming.EscapeSmalltalkString("")))
                    textExpr = "(model at: #message) asString";
                // BugSweeper FormattedString bound to Board.FlaggedTileCount / BugCount.
                if (node.Attributes.ContainsKey("ssBugCountLabel"))
                {
                    EnsureBugBoardModel(ctx);
                    textExpr =
                        "(((model at: #flaggedTileCount) asString) , ' / ' , ((model at: #bugCount) asString) , ' bugs')";
                }
                else if (node.Attributes.TryGetValue("ssFormattedText", out var formatted) &&
                         !string.IsNullOrWhiteSpace(formatted))
                {
                    textExpr = ResolveFormattedResources(formatted, ctx);
                }
                else if (ctx.HasBugBoard && textExpr == MauiNaming.EscapeSmalltalkString("0:00"))
                {
                    textExpr = "(model at: #timeText) asString";
                }
                else if (ctx.HasButtonClickCounter &&
                         (Regex.IsMatch(
                              textExpr.Trim('\''),
                              @"^\d+\s+button\s+clicks?$",
                              RegexOptions.IgnoreCase) ||
                          (TryXamlNameModelKey(node, out var clickLabel) &&
                           clickLabel.Equals("label", StringComparison.OrdinalIgnoreCase))))
                {
                    textExpr =
                        "(((model at: #clickStatus) == nil) ifTrue: [ '0 button clicks' ] ifFalse: [ (model at: #clickStatus) asString ])";
                }
                else if (ctx.HasImageButtonClickCounter &&
                         (Regex.IsMatch(
                              textExpr.Trim('\''),
                              @"^\d+\s+ImageButton\s+clicks?$",
                              RegexOptions.IgnoreCase) ||
                          (TryXamlNameModelKey(node, out var imgClickLabel) &&
                           imgClickLabel.Equals("label", StringComparison.OrdinalIgnoreCase))))
                {
                    textExpr =
                        "(((model at: #imageButtonClickStatus) == nil) ifTrue: [ '0 ImageButton clicks' ] ifFalse: [ (model at: #imageButtonClickStatus) asString ])";
                }
                else if (ctx.HasRadioButtonChoiceLabels &&
                         TryXamlNameModelKey(node, out var choiceLabelName))
                {
                    if (choiceLabelName.Equals("colorLabel", StringComparison.OrdinalIgnoreCase))
                    {
                        textExpr =
                            "(((model at: #colorStatus) == nil) ifTrue: [ 'You have chosen:' ] ifFalse: [ (model at: #colorStatus) asString ])";
                    }
                    else if (choiceLabelName.Equals("fruitLabel", StringComparison.OrdinalIgnoreCase))
                    {
                        textExpr =
                            "(((model at: #fruitStatus) == nil) ifTrue: [ 'You have chosen:' ] ifFalse: [ (model at: #fruitStatus) asString ])";
                    }
                }
                else if (ctx.HasSearchBarPropertySearch &&
                         TryXamlNameModelKey(node, out var searchResultsLabel) &&
                         searchResultsLabel.Equals("resultsLabel", StringComparison.OrdinalIgnoreCase))
                {
                    textExpr =
                        "(((model at: #searchResults) == nil) ifTrue: [ 'Results appear here. Try searching for Color or Margin.' ] ifFalse: [ (model at: #searchResults) asString ])";
                }
                else if (ctx.HasSwitchIsToggledLabel &&
                         (textExpr.Contains("Switch is now False", StringComparison.OrdinalIgnoreCase) ||
                          (node.VisualStateSetters.TryGetValue("Triggered", out var swSetters) &&
                           swSetters.TryGetValue("Text", out var swTrue) &&
                           swTrue.Contains("Switch is now True", StringComparison.OrdinalIgnoreCase))))
                {
                    textExpr =
                        "(((model at: #isToggled) == true) ifTrue: [ 'Switch is now True' ] ifFalse: [ 'Switch is now False' ])";
                    // Prefer live ifTrue:ifFalse: over hollow isToggledTrigger match:.
                    node.VisualStateModelKey = null;
                    node.VisualStateSetters.Clear();
                }
                if (node.Attributes.ContainsKey("ssUiCultureNativeName"))
                    textExpr = "('' currentUiCultureNativeName)";
                if (node.Attributes.TryGetValue("TextTransform", out var transform) &&
                    transform.Equals("Uppercase", StringComparison.OrdinalIgnoreCase))
                {
                    if (textExpr.Length >= 2 && textExpr[0] == '\'')
                        textExpr = MauiNaming.EscapeSmalltalkString(
                            textExpr.Trim('\'').Replace("''", "'").ToUpperInvariant());
                    else if (!textExpr.Contains("asUppercase", StringComparison.Ordinal))
                        textExpr = $"({textExpr}) asUppercase";
                }
                string? styleFamilyExpr = null;
                if (TryEmitBoolStyleBinding(node, ctx, out var styleText, out var styleColor, out var styleFamily, out var styleItalic, out var styleBold))
                {
                    textExpr = styleText;
                    if (!string.IsNullOrWhiteSpace(styleFamily))
                    {
                        if (styleFamily.StartsWith("((", StringComparison.Ordinal))
                            styleFamilyExpr = styleFamily;
                        else
                            node.Attributes["FontFamily"] = styleFamily;
                    }
                    if (styleItalic == "true")
                        node.Attributes["FontAttributes"] = "Italic";
                    if (styleBold == "true")
                        node.Attributes["FontAttributes"] = (node.Attributes.GetValueOrDefault("FontAttributes") ?? "") + ", Bold";
                }
                cascades.Insert(0, $"text: {textExpr}");
                if (TryExtractFirstNumber(node, "FontSize", out var fs))
                    cascades.Add($"fontSize: {fs}");
                AppendFontAttributes(node, cascades);
                if (!string.IsNullOrWhiteSpace(styleItalic) && styleItalic != "true")
                    cascades.Add($"italic: {styleItalic}");
                if (!string.IsNullOrWhiteSpace(styleBold) && styleBold != "true")
                    cascades.Add($"bold: {styleBold}");
                if (!string.IsNullOrWhiteSpace(styleFamilyExpr))
                {
                    cascades.RemoveAll(c => c.StartsWith("fontFamily:", StringComparison.Ordinal));
                    cascades.Add($"fontFamily: {styleFamilyExpr}");
                }
                AppendTypography(node, cascades);
                if (TryEmitBoolColorBinding(node, ctx, out var boolColor))
                    cascades.Add($"color: {boolColor}");
                else if (!string.IsNullOrWhiteSpace(styleColor))
                    cascades.Add($"color: {styleColor}");
                else if (TryExtractColor(node, "TextColor", out var tc) || TryExtractColor(node, "Color", out tc))
                    cascades.Add($"color: {tc}");
                else
                    cascades.Add("color: '#17151F'"); // Colors.xaml TextPrimaryLight
                if (node.Bindings.TryGetValue("BackgroundColor", out var bgBind) &&
                    TryEmitCompareConverterExpr(bgBind, ctx, out var bgExpr))
                    cascades.Add($"backgroundColor: {bgExpr}");
                if (node.Bindings.TryGetValue("IsVisible", out var visBind))
                {
                    if (TryEmitEnumToBoolVisibleExpr(visBind, ctx, out var visExpr))
                        cascades.Add($"visible: {visExpr}");
                    else if (TryBuildIsStringNullnessBoolExpr(visBind, ctx, out var stringVisExpr))
                        cascades.Add($"visible: ({stringVisExpr})");
                }
                if (node.Attributes.ContainsKey("ssThemeToggleLabel"))
                {
                    cascades.RemoveAll(c => c.StartsWith("text:", StringComparison.Ordinal));
                    cascades.Insert(0,
                        "text: (((model at: #originalTemplate) == true) ifTrue: [ 'Teal Theme' ] ifFalse: [ 'Violet Theme' ])");
                }
                if (node.Attributes.TryGetValue("TextDecorations", out var decorations) &&
                    decorations.Contains("Underline", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("underline");
                if (node.ElementName.Equals("HyperlinkLabel", StringComparison.OrdinalIgnoreCase) &&
                    node.Attributes.TryGetValue("Url", out var href) &&
                    !string.IsNullOrWhiteSpace(href) &&
                    !href.TrimStart().StartsWith('{'))
                {
                    if (!cascades.Contains("underline"))
                        cascades.Add("underline");
                    cascades.Add(
                        $"onTap: [ dispatch value: #{{ #type -> #openUrl. #value -> {MauiNaming.EscapeSmalltalkString(href.Trim())} }} ]");
                }
                AppendHoistedEvents(node, cascades, ctx, prefer: "onTap");
                AppendHoistedAnimations(node, cascades);
                break;
            }

            case "Button":
            {
                var textExpr = ResolveTextExpression(node, ctx, fallback: "Button");
                // Game of Life Run! ↔ Pause label while the plate is ticking.
                if (ctx.HasLifeBoard &&
                    (textExpr == MauiNaming.EscapeSmalltalkString("Run!") ||
                     textExpr.Equals("'Run!'", StringComparison.Ordinal)))
                    textExpr = "(model at: #runLabel)";
                cascades.Insert(0, $"text: {textExpr}");
                if (ctx.HasBugBoard &&
                    textExpr.Contains("Play another", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Add("visible: ((model at: #showPlayAgain) == true)");
                    // MAUI MainPage Margin="0,110,0,0" — below center so it clears the ribbon.
                    if (!cascades.Any(c => c.StartsWith("margin:", StringComparison.Ordinal)))
                        cascades.Add("margin: '0,110,0,0'");
                    // Style Padding="20,0" — horizontal only (uniform 20 + height 44 clips the label).
                    cascades.RemoveAll(c => c.StartsWith("padding:", StringComparison.Ordinal));
                    cascades.Add("padding: '20,0'");
                    // MAUI DisplayPlayAgainButton — ScaleTo SpringOut from 0.
                    cascades.Add("animationKey: #playAgainBtn");
                    cascades.Add(
                        "animate: #{ #kind -> #scaleTo. #from -> 0. #to -> 2.2. #ms -> 1000. #easing -> 'SpringOut' }");
                }
                if (TryExtractFirstNumber(node, "FontSize", out var bfs))
                    cascades.Add($"fontSize: {bfs}");
                AppendFontAttributes(node, cascades);
                AppendTypography(node, cascades);
                // Mac Catalyst / default MAUI Button: borderless system-blue text (not purple fill).
                if (!cascades.Any(c => c.StartsWith("foregroundColor:", StringComparison.Ordinal) ||
                                       c.StartsWith("color:", StringComparison.Ordinal)))
                {
                    if (TryExtractColor(node, "TextColor", out var tc) || TryExtractColor(node, "Color", out tc))
                        cascades.Add($"foregroundColor: {tc}");
                    else
                        cascades.Add("foregroundColor: '#007AFF'");
                }
                if (!cascades.Any(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal)))
                    cascades.Add("backgroundColor: '#00000000'");
                if (!cascades.Any(c => c.StartsWith("cornerRadius:", StringComparison.Ordinal)))
                    cascades.Add("cornerRadius: 0");
                if (!cascades.Any(c => c.StartsWith("padding:", StringComparison.Ordinal)))
                    cascades.Add("padding: 8");
                if (!cascades.Any(c => c.StartsWith("alignment:", StringComparison.Ordinal)))
                    cascades.Add("alignment: #stretch");
                if (TryExtractColor(node, "ssDisabledBackground", out var disabledBg))
                    cascades.Add($"disabledBackgroundColor: {disabledBg}");
                if (TryExtractColor(node, "ssDisabledForeground", out var disabledFg))
                    cascades.Add($"disabledForegroundColor: {disabledFg}");

                if (node.Attributes.TryGetValue("ssEnabledWhen", out var ssEnabled) &&
                    !string.IsNullOrWhiteSpace(ssEnabled))
                    cascades.Add($"enabled: {ssEnabled}");
                else if (node.Attributes.TryGetValue("IsEnabled", out var btnEnabled) &&
                    btnEnabled.Equals("False", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("enabled: false");
                else if (node.Bindings.TryGetValue("Command", out var canCmd) &&
                         TryResolveExistingCommand(ctx, canCmd.Path, out var canInfo) &&
                         !string.IsNullOrWhiteSpace(canInfo.CanExecuteExpr))
                {
                    var enabledExpr = canInfo.CanExecuteExpr!;
                    if (node.Attributes.TryGetValue("CommandParameter", out var canParam))
                        enabledExpr = enabledExpr.Replace("(msg at: #value)", MauiNaming.EscapeSmalltalkString(canParam), StringComparison.Ordinal);
                    enabledExpr = RewriteNestedCanExecute(enabledExpr, ctx);
                    cascades.Add($"enabled: {enabledExpr}");
                }

                if (TryEmitGravatarSource(node, ctx, cascades, propName: "imageSource"))
                {
                    // GravatarImageSource on Button.ImageSource
                }
                else if (node.Attributes.TryGetValue("Source", out var btnImgSrc) ||
                    node.Attributes.TryGetValue("ImageSource", out btnImgSrc))
                {
                    cascades.Add($"imageSource: {MauiNaming.EscapeSmalltalkString(btnImgSrc)}");
                    if (node.Attributes.TryGetValue("ImageWidth", out var imgW) && !string.IsNullOrWhiteSpace(imgW))
                        cascades.Add($"imageWidth: {imgW.Trim()}");
                    if (node.Attributes.TryGetValue("ImageHeight", out var imgH) && !string.IsNullOrWhiteSpace(imgH))
                        cascades.Add($"imageHeight: {imgH.Trim()}");
                }
                if (node.Attributes.TryGetValue("ContentLayout", out var contentLayout) &&
                    !string.IsNullOrWhiteSpace(contentLayout))
                {
                    var layoutParts = contentLayout.Split(',');
                    var position = layoutParts[0].Trim().ToLowerInvariant();
                    var layoutSymbol = position switch
                    {
                        "top" => "#top",
                        "bottom" => "#bottom",
                        "right" => "#right",
                        "left" => "#left",
                        _ => null
                    };
                    if (layoutSymbol is not null)
                        cascades.Add($"contentLayout: {layoutSymbol}");
                    if (layoutParts.Length > 1 &&
                        double.TryParse(layoutParts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var layoutGap))
                    {
                        cascades.Add($"contentSpacing: {layoutGap.ToString(CultureInfo.InvariantCulture)}");
                    }
                }
                if (TryExtractFirstNumber(node, "MinimumWidthRequest", out var minWidth) &&
                    double.TryParse(minWidth, NumberStyles.Float, CultureInfo.InvariantCulture, out var minWidthValue) &&
                    minWidthValue > 0)
                    cascades.Add($"minimumWidth: {minWidth}");
                if (TryExtractColor(node, "tintColor", out var btnTint) ||
                    TryExtractColor(node, "TintColor", out btnTint))
                    cascades.Add($"tintColor: {btnTint}");

                if (node.Bindings.TryGetValue("Command", out var cmdBinding))
                {
                    var msgSym = ResolveCommandSymbol(cmdBinding.Path, ctx);
                    if (node.Bindings.TryGetValue("CommandParameter", out var paramBinding))
                    {
                        if (paramBinding.Path is "." or "")
                            cascades.Add($"onTap: [ dispatch value: #{{ #type -> #{msgSym}. #value -> item }} ]");
                        else
                        {
                            var paramKey = MauiNaming.ToCamelCase(paramBinding.Path);
                            cascades.Add($"onTap: [ dispatch value: #{{ #type -> #{msgSym}. #value -> (model at: #{paramKey}) }} ]");
                        }
                    }
                    else if (node.Attributes.TryGetValue("CommandParameter", out var literalParam))
                    {
                        cascades.Add($"onTap: [ dispatch value: #{{ #type -> #{msgSym}. #value -> {MauiNaming.EscapeSmalltalkString(literalParam)} }} ]");
                    }
                    else
                    {
                        cascades.Add($"onTap: [ dispatch value: #{msgSym} ]");
                    }
                }
                else if (node.Attributes.TryGetValue("ssPickMedia", out var pickKind))
                {
                    // HOST_PARITY: MediaPick — code-behind MediaPicker + FileVideoSource → host picker → #source.
                    ctx.HasMediaPick = true;
                    cascades.Add($"pickMedia: #{pickKind}");
                    cascades.Add("onMediaPicked: [ :path | dispatch value: #{ #type -> #mediaPicked. #value -> path } ]");
                }
                else if (node.Attributes.TryGetValue("Clicked", out var clickedHandler))
                {
                    // MAUI NavigationPageDemoPage: StyleId + PushAsync → gallery #openControl route.
                    if (TryMapStyleIdDemoPushRoute(node, out var demoRoute))
                        cascades.Add(
                            $"onTap: [ dispatch value: #{{ #type -> #openControl. #route -> #{demoRoute} }} ]");
                    else if (TryMapClickedPush(ctx.CodeBehindText, clickedHandler, out var pushKey))
                    {
                        cascades.Add($"onTap: [ dispatch value: #{{ #type -> #pushPage. #value -> #{pushKey} }} ]");
                    }
                    else
                    {
                        var sym = MapClickedHandlerSymbol(clickedHandler);
                        cascades.Add($"onTap: [ dispatch value: #{sym} ]");
                    }
                }
                else if (ctx.HasUnboundNoteComposer &&
                         node.Attributes.TryGetValue("ssAddNoteButton", out var addNote) &&
                         addNote.Equals("true", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Add("onTap: [ dispatch value: #addNote ]");
                }
                else
                {
                    AppendHoistedEvents(node, cascades, ctx, prefer: "onTap");
                }
                AppendHoistedAnimations(node, cascades);
                break;
            }

            case "TextField":
            {
                if (node.ElementName.Equals("SearchBar", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("searchBar");
                // MAUI Editor → multiline TextField (AcceptsReturn + top-aligned caret).
                if (el.Equals("Editor", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("multiline: true");
                if (ctx.HasSearchBarPropertySearch &&
                    node.ElementName.Equals("SearchBar", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Insert(0, "text: (model at: #searchQuery) asString");
                    cascades.Add(
                        "onChange: [ :val | dispatch value: #{ #type -> #setSearchQuery. #value -> val } ]");
                    cascades.Add("onSubmit: [ dispatch value: #search ]");
                    cascades.Add("focusKey: #searchQuery");
                }
                else if (ctx.HasDemoGallery && ctx.UsesPushPopNavigation &&
                         node.ElementName.Equals("SearchBar", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Insert(0, "text: (model at: #searchText) asString");
                    cascades.Add(
                        "onChange: [ :val | dispatch value: #{ #type -> #searchDemos. #value -> val } ]");
                    cascades.Add("focusKey: #searchText");
                }
                else if (node.Bindings.TryGetValue("Text", out var textBinding) && textBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(textBinding.Path);
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"text: (model at: #{prop.Key}) asString");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                    if (!cascades.Any(c => c.StartsWith("focusKey:", StringComparison.Ordinal)))
                        cascades.Add($"focusKey: #{prop.Key}");
                }
                else if (ctx.HasUnboundNoteComposer &&
                         node.ElementName.Equals("Entry", StringComparison.OrdinalIgnoreCase) &&
                         !node.Bindings.ContainsKey("Text") &&
                         !node.Attributes.ContainsKey("Name"))
                {
                    cascades.Insert(0, "text: (model at: #noteText) asString");
                    cascades.Add("onChange: [ :val | dispatch value: #{ #type -> #setNoteText. #value -> val } ]");
                    cascades.Add("focusKey: #noteText");
                }
                else if (TryXamlNameModelKey(node, out var namedKey))
                {
                    var prop = ctx.EnsureProperty(char.ToUpperInvariant(namedKey[0]) + namedKey[1..]);
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"text: (model at: #{prop.Key}) asString");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                    cascades.Add($"focusKey: #{prop.Key}");
                }
                else if (node.Attributes.TryGetValue("Text", out var litText))
                {
                    cascades.Insert(0, $"text: {MauiNaming.EscapeSmalltalkString(litText)}");
                }

                if (node.Attributes.TryGetValue("Placeholder", out var ph))
                    cascades.Add($"placeholder: {MauiNaming.EscapeSmalltalkString(ph)}");
                if (node.Attributes.TryGetValue("IsPassword", out var isPassword) &&
                    isPassword.Equals("true", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("isPassword: true");
                if (TryExtractFirstNumber(node, "FontSize", out var tfs))
                    cascades.Add($"fontSize: {tfs}");
                AppendTypography(node, cascades);
                if (TryExtractColor(node, "TextColor", out var ttc))
                    cascades.Add($"foregroundColor: {ttc}");
                if (TryExtractColor(node, "PlaceholderColor", out var placeholderColor))
                    cascades.Add($"placeholderColor: {placeholderColor}");
                // Idle stroke (unfocused). FocusBorderEffect bakes FocusBorderColor instead.
                // MAUI Entry often clears the platform border — emit transparent idle + dark focus
                // so Live/Android show the ring only while focused (TipCalc Field / BorderStyle.None).
                if (TryExtractColor(node, "BorderColor", out var border) ||
                    TryExtractColor(node, "Stroke", out border))
                    cascades.Add($"borderColor: {border}");
                else if (TryExtractColor(node, "BackgroundColor", out var entryBg) &&
                         entryBg.Contains("transparent", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Add("borderColor: #transparent");
                    if (!TryExtractColor(node, "FocusBorderColor", out _))
                        cascades.Add("focusBorderColor: '#1C1C1E'");
                }
                if (TryExtractColor(node, "FocusBorderColor", out var focusBorder))
                    cascades.Add($"focusBorderColor: {focusBorder}");
                if (node.Attributes.TryGetValue("BorderThickness", out var entryBorderTh) &&
                    entryBorderTh.Equals("0", StringComparison.Ordinal))
                    cascades.Add("borderThickness: 0");
                if (node.Attributes.TryGetValue("selectAllOnFocus", out var saof) &&
                    saof.Equals("true", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("selectAllOnFocus: true");
                // SetFocusOnEntryCompletedBehavior.NextElement → focusKey: / nextFocusKey:.
                if (node.Attributes.TryGetValue("focusKey", out var focusKey) &&
                    !string.IsNullOrWhiteSpace(focusKey))
                    cascades.Add($"focusKey: #{MauiNaming.ToCamelCase(focusKey)}");
                if (node.Attributes.TryGetValue("nextFocusKey", out var nextFocusKey) &&
                    !string.IsNullOrWhiteSpace(nextFocusKey))
                    cascades.Add($"nextFocusKey: #{MauiNaming.ToCamelCase(nextFocusKey)}");
                // Property-search SearchBar already owns onChange/onSubmit.
                if (!(ctx.HasSearchBarPropertySearch &&
                      node.ElementName.Equals("SearchBar", StringComparison.OrdinalIgnoreCase)))
                    AppendHoistedEvents(node, cascades, ctx, prefer: "onChange");
                AppendHoistedAnimations(node, cascades);
                break;
            }

            case "DatePicker":
            {
                if (node.Bindings.TryGetValue("Date", out var dateBinding) && dateBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(dateBinding.Path);
                    prop.TalkDSLDefault = "'' todayDateString";
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    if ((dateBinding.RawExpression ?? "").Contains("DateTimeOffsetConverter", StringComparison.OrdinalIgnoreCase))
                        ctx.DateTimeOffsetKeys.Add(prop.Key);
                    cascades.Insert(0, $"value: (model at: #{prop.Key}) asString");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }
                else
                {
                    var prop = ctx.EnsureProperty("SelectedDate");
                    prop.TalkDSLDefault = "'' todayDateString";
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"value: (model at: #{prop.Key}) asString");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }

                if (node.Attributes.TryGetValue("Format", out var dpFormat) &&
                    !string.IsNullOrWhiteSpace(dpFormat) &&
                    !dpFormat.TrimStart().StartsWith('{'))
                    cascades.Add($"format: {MauiNaming.EscapeSmalltalkString(dpFormat.Trim())}");

                AppendHoistedEvents(node, cascades, ctx, prefer: "onChange");
                break;
            }

            case "TimePicker":
            {
                if (node.Bindings.TryGetValue("Time", out var timeBinding) && timeBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(timeBinding.Path);
                    prop.TalkDSLDefault = "'12:00:00 AM'";
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"value: (model at: #{prop.Key}) asString");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }
                else
                {
                    var prop = ctx.EnsureProperty("SelectedTime");
                    prop.TalkDSLDefault = "'12:00:00 AM'";
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"value: (model at: #{prop.Key}) asString");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }

                if (node.Attributes.TryGetValue("Format", out var tpFormat) &&
                    !string.IsNullOrWhiteSpace(tpFormat) &&
                    !tpFormat.TrimStart().StartsWith('{'))
                    cascades.Add($"format: {MauiNaming.EscapeSmalltalkString(tpFormat.Trim())}");

                AppendHoistedEvents(node, cascades, ctx, prefer: "onChange");
                break;
            }

            case "CheckBox":
            {
                if (node.Bindings.TryGetValue("IsChecked", out var checkedBinding) && checkedBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(checkedBinding.Path, isBoolean: true);
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"isChecked: (model at: #{prop.Key})");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }
                else
                {
                    var prop = ctx.EnsureProperty("IsChecked", isBoolean: true);
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"isChecked: (model at: #{prop.Key})");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }

                if (TryExtractColor(node, "Color", out var cbColor))
                    cascades.Add($"foregroundColor: {cbColor}");
                if (node.Attributes.TryGetValue("IsEnabled", out var cbEnabledAttr) &&
                    cbEnabledAttr.Equals("False", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("enabled: false");
                AppendHoistedEvents(node, cascades, ctx, prefer: "onChange");
                break;
            }

            case "Switch":
            {
                if (node.Bindings.TryGetValue("IsToggled", out var toggleBinding) && toggleBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(toggleBinding.Path, isBoolean: true);
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    var rawToggle = toggleBinding.RawExpression ?? "";
                    if (rawToggle.Contains("InvertedBoolConverter", StringComparison.OrdinalIgnoreCase))
                    {
                        // Read-only inverted mirror (sample second Switch).
                        cascades.Insert(0, $"isOn: ((model at: #{prop.Key}) not)");
                    }
                    else
                    {
                        cascades.Insert(0, $"isOn: (model at: #{prop.Key})");
                        // OneWayToSource / TwoWay / default — user toggles write the model.
                        cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                    }
                }
                else if (ctx.HasSwitchIsToggledLabel &&
                         node.ElementName.Equals("Switch", StringComparison.OrdinalIgnoreCase))
                {
                    // ControlGallery: unbound Switch + DataTrigger Label on IsToggled.
                    cascades.Insert(0, "isOn: (model at: #isToggled)");
                    cascades.Add(
                        "onChange: [ :val | dispatch value: #{ #type -> #setIsToggled. #value -> val } ]");
                }
                else if (ctx.HasActivityIndicatorRunningSwitch &&
                         node.ElementName.Equals("Switch", StringComparison.OrdinalIgnoreCase) &&
                         TryXamlNameModelKey(node, out var runSwitchName) &&
                         runSwitchName.Contains("running", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Insert(0, "isOn: (model at: #isRunning)");
                    cascades.Add(
                        "onChange: [ :val | dispatch value: #{ #type -> #setIsRunning. #value -> val } ]");
                }
                else if (ctx.HasFlowDirectionToggle &&
                         node.ElementName.Equals("Switch", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Insert(0, "isOn: (model at: #rtlFlow)");
                    cascades.Add("onChange: [ :val | dispatch value: #{ #type -> #setRtlFlow. #value -> val } ]");
                }
                else if (ctx.HasAppThemeToggle &&
                         node.Attributes.TryGetValue("Toggled", out var themeToggle) &&
                         (themeToggle.Contains("Theme", StringComparison.OrdinalIgnoreCase) ||
                          themeToggle.Contains("Switch_Toggled", StringComparison.OrdinalIgnoreCase) ||
                          ctx.CodeBehindText.Contains("UserAppTheme", StringComparison.Ordinal)))
                {
                    // AppTheme sample: Switch drives UserAppTheme via #isDarkTheme.
                    cascades.Insert(0, "isOn: (model at: #isDarkTheme)");
                }
                else if (TryNamedSwitchKey(node, out var switchKey))
                {
                    var prop = ctx.EnsureProperty(char.ToUpperInvariant(switchKey[0]) + switchKey[1..], isBoolean: true);
                    prop.TalkDSLDefault = "false";
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    ctx.EditableKeys.Add(prop.Key);
                    cascades.Insert(0, $"isOn: (model at: #{prop.Key})");
                    cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
                }
                else
                {
                    var boolLit = node.Attributes.TryGetValue("IsToggled", out var litToggle) &&
                                  litToggle.Equals("true", StringComparison.OrdinalIgnoreCase)
                        ? "true"
                        : "false";
                    cascades.Insert(0, $"isOn: {boolLit}");

                    if (node.Attributes.TryGetValue("Toggled", out var toggledHandler))
                    {
                        var sym = MauiNaming.ToCamelCase(toggledHandler.Replace("On", ""));
                        cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{sym}. #value -> val }} ]");
                    }
                }

                if (TryExtractColor(node, "OnColor", out var onColor) ||
                    TryExtractColor(node, "Color", out onColor))
                    cascades.Add($"foregroundColor: {onColor}");
                if (node.Attributes.TryGetValue("IsEnabled", out var isEnabledAttr) &&
                    isEnabledAttr.Equals("False", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("enabled: false");
                AppendHoistedEvents(node, cascades, ctx, prefer: "onChange");
                break;
            }

            case "RadioButton":
            {
                var radioLabel = ResolveTextExpression(node, ctx, fallback: "");
                if (radioLabel == "''" && node.Attributes.TryGetValue("Content", out var contentLit))
                    radioLabel = MauiNaming.EscapeSmalltalkString(
                        contentLit.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim());
                var contentPlain = radioLabel.Length >= 2 && radioLabel[0] == '\''
                    ? radioLabel.Trim('\'').Replace("''", "'")
                    : "";

                if (node.Bindings.TryGetValue("IsChecked", out var radioChecked) && radioChecked.Path != ".")
                {
                    var prop = ctx.EnsureProperty(radioChecked.Path, isBoolean: true);
                    var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
                    cascades.Insert(0, $"isChecked: (model at: #{prop.Key})");
                    cascades.Add(
                        $"onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{{ #type -> #{setterSym}. #value -> true }} ] ]");
                }
                else if (ctx.HasRadioButtonChoiceLabels &&
                         node.Attributes.TryGetValue("CheckedChanged", out var checkedHandler) &&
                         !string.IsNullOrWhiteSpace(contentPlain))
                {
                    var choiceKey = checkedHandler.Contains("Fruit", StringComparison.OrdinalIgnoreCase)
                        ? "fruitChoice"
                        : "colorChoice";
                    var msgSym = checkedHandler.Contains("Fruit", StringComparison.OrdinalIgnoreCase)
                        ? "selectFruitChoice"
                        : "selectColorChoice";
                    cascades.Insert(0,
                        $"isChecked: (((model at: #{choiceKey}) asString) = {MauiNaming.EscapeSmalltalkString(contentPlain)})");
                    cascades.Add(
                        $"onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{{ #type -> #{msgSym}. #value -> {MauiNaming.EscapeSmalltalkString(contentPlain)} }} ] ]");
                }
                else if (node.Attributes.TryGetValue("IsChecked", out var litChecked) &&
                         litChecked.Equals("True", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Insert(0, "isChecked: true");
                }
                else
                {
                    cascades.Insert(0, "isChecked: false");
                }

                if (radioLabel != "''" && !cascades.Any(c => c.StartsWith("text:", StringComparison.Ordinal)))
                    cascades.Add($"text: {radioLabel}");

                if (node.Attributes.TryGetValue("GroupName", out var groupName) &&
                    !string.IsNullOrWhiteSpace(groupName))
                    cascades.Add($"group: {MauiNaming.EscapeSmalltalkString(groupName)}");

                if (!cascades.Any(c => c.StartsWith("onChange:", StringComparison.Ordinal)))
                    AppendHoistedEvents(node, cascades, ctx, prefer: "onChange");
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "RadioButton",
                    "MAUI <RadioButton> → TalkDSL RadioButton (isChecked:/text:/group:/onChange:).",
                    "Keep exclusive selection in update:model:; fire onChange only when checked."));
                break;
            }

            case "Slider" when node.Attributes.ContainsKey("ssVideoPositionSlider"):
            {
                // HOST_PARITY: VideoTransport — PositionSlider: Maximum = Duration seconds, Value = Position, drag seeks.
                ctx.HasVideoPosition = true;
                cascades.Add("min: 0");
                cascades.Add("max: (((model at: #durationSeconds) <= 0) ifTrue: [ 1 ] ifFalse: [ model at: #durationSeconds ])");
                cascades.Add("value: (model at: #positionSeconds)");
                cascades.Add("sliderKey: #videoPosition");
                cascades.Add("onChange: [ :v | dispatch value: #{ #type -> #videoSeek. #value -> v } ]");
                break;
            }

            case "Slider":
            {
                EmitNumericRangeControl(node, ctx, cascades, includeIncrement: false);
                if (TryExtractColor(node, "MinimumTrackColor", out var track) ||
                    TryExtractColor(node, "ThumbColor", out track))
                    cascades.Add($"foregroundColor: {track}");
                if (TryExtractColor(node, "MaximumTrackColor", out var maxTrack))
                    cascades.Add($"backgroundColor: {maxTrack}");
                break;
            }

            case "Stepper":
            {
                EmitNumericRangeControl(node, ctx, cascades, includeIncrement: true);
                break;
            }

            case "DoughnutChart" when node.Bindings.TryGetValue("Chart", out var chartBinding) &&
                                      !string.IsNullOrWhiteSpace(chartBinding.Path) && chartBinding.Path != ".":
            {
                var chartProp = ctx.EnsureProperty(chartBinding.Path, isCollection: true);
                cascades.Insert(0, $"slices: (model at: #{chartProp.Key})");
                if (node.Attributes.TryGetValue("IsVisible", out var chartVis) &&
                    chartVis.Equals("False", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("visible: false");
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "ChartView",
                    $"Microcharts ChartView mapped to DoughnutChart; slices: bound to #{chartProp.Key}.",
                    $"Fill #{chartProp.Key} in update:model: with #{{ #title -> … . #value -> … . #color -> … }} entries (Microcharts ChartEntry Label/Value/Color)."));
                break;
            }

            case "RadialGaugeChart" when node.Bindings.TryGetValue("Chart", out var radialBinding) &&
                                         !string.IsNullOrWhiteSpace(radialBinding.Path) && radialBinding.Path != ".":
            {
                EmitGaugeChartBindings(ctx, radialBinding.Path, cascades, radial: true);
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "ChartView",
                    $"Microcharts TemperatureChart mapped to RadialGaugeChart for #{MauiNaming.ToCamelCase(radialBinding.Path)}.",
                    "Seed minimum/maximum/current/desired from the room sensor values."));
                break;
            }

            case "BarGaugeChart" when node.Bindings.TryGetValue("Chart", out var barBinding) &&
                                      !string.IsNullOrWhiteSpace(barBinding.Path) && barBinding.Path != ".":
            {
                EmitGaugeChartBindings(ctx, barBinding.Path, cascades, radial: false);
                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "ChartView",
                    $"Microcharts LightChart mapped to BarGaugeChart for #{MauiNaming.ToCamelCase(barBinding.Path)}.",
                    "Seed minimum/maximum/current from the ambient-light sensor values."));
                break;
            }

            case "ProgressBar":
            {
                if (node.Bindings.TryGetValue("Progress", out var progressBinding) && progressBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(progressBinding.Path);
                    cascades.Insert(0, $"progress: (model at: #{prop.Key})");
                }
                else if (ctx.HasProgressBarTimerDemo)
                {
                    cascades.Insert(0, "progress: (model at: #progress)");
                }
                else if (TryExtractFirstNumber(node, "Progress", out var litProgress))
                {
                    cascades.Insert(0, $"progress: {litProgress}");
                }
                else
                {
                    cascades.Insert(0, "progress: 0");
                }

                if (TryExtractColor(node, "ProgressColor", out var progressColor))
                    cascades.Add($"foregroundColor: {progressColor}");
                cascades.Add("height: 8");
                break;
            }

            case "Spinner":
            {
                if (ctx.HasActivityIndicatorRunningSwitch)
                {
                    cascades.Insert(0, "isRunning: (model at: #isRunning)");
                }
                else if (node.Bindings.TryGetValue("IsRunning", out var runningBind) && runningBind.Path != ".")
                {
                    var prop = ctx.EnsureProperty(runningBind.Path, isBoolean: true);
                    cascades.Insert(0, $"isRunning: (model at: #{prop.Key})");
                }
                else if (node.Bindings.TryGetValue("IsVisible", out var visBind) && visBind.Path != ".")
                {
                    var prop = ctx.EnsureProperty(visBind.Path, isBoolean: true);
                    cascades.Insert(0, $"isRunning: (model at: #{prop.Key})");
                }
                else if (node.Attributes.TryGetValue("IsRunning", out var litRun) &&
                         litRun.Equals("False", StringComparison.OrdinalIgnoreCase))
                {
                    cascades.Insert(0, "isRunning: false");
                }
                else
                {
                    cascades.Insert(0, "isRunning: true");
                }

                if (TryExtractColor(node, "Color", out var actColor) ||
                    TryExtractColor(node, "foregroundColor", out actColor))
                    cascades.Add($"foregroundColor: {actColor}");

                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "ActivityIndicator",
                    "MAUI <ActivityIndicator> → TalkDSL Spinner (ActivityIndicator subclass) isRunning:/foregroundColor:.",
                    "Keep busy state in update:model:; toggle via Switch #setIsRunning when IsRunning binds to a named Switch."));
                break;
            }

            case "Picker":
            {
                EmitPickerCascades(node, ctx, cascades);
                break;
            }

            case "ListView":
            {
                if (TryEmitIndexToArrayItemListView(node, ctx, cascades))
                {
                    // IndexToArrayItemConverter sample — items/selectedItem/onSelect wired.
                }
                else if (node.Bindings.TryGetValue("ItemsSource", out var itemsBinding) &&
                         TryEmitStringToListConverterExpr(itemsBinding, ctx, out var stringToListItems))
                {
                    cascades.Insert(0, $"items: {stringToListItems}");
                }
                else if (node.Bindings.TryGetValue("ItemsSource", out itemsBinding) && itemsBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(itemsBinding.Path, isCollection: true);
                    cascades.Insert(0, $"items: (model at: #{prop.Key})");
                }
                else
                {
                    cascades.Insert(0, "items: #( )");
                }

                if (!cascades.Any(c => c.StartsWith("spacing:", StringComparison.Ordinal)) &&
                    !node.Attributes.ContainsKey("Spacing"))
                    cascades.Add("spacing: 8");

                // Highlight the active route / TwoWay SelectedItem like MAUI ListView selection.
                if (!cascades.Any(c => c.StartsWith("selectedItem:", StringComparison.Ordinal)))
                {
                    if (node.Bindings.TryGetValue("SelectedItem", out var selItem) && selItem.Path != ".")
                    {
                        var selProp = ctx.EnsureProperty(selItem.Path);
                        cascades.Add($"selectedItem: (model at: #{selProp.Key})");
                    }
                    else if (ctx.PropsByKey.ContainsKey("route"))
                        cascades.Add("selectedItem: (model at: #route)");
                    else if (el.Equals("CarouselView", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.EnsureProperty("SelectedItem");
                        cascades.Add("selectedItem: (model at: #selectedItem)");
                    }
                }

                // Make rows tappable in the live desktop host / emitters that honor onSelect:.
                if (!cascades.Any(c => c.StartsWith("onSelect:", StringComparison.Ordinal)))
                {
                    if (ctx.CommandsByName.ContainsKey("SelectMenuItemCommand"))
                    {
                        cascades.Add(
                            "onSelect: [ :item | dispatch value: #{ #type -> #selectMenuItem. #value -> item asString } ]");
                    }
                    else if (el.Equals("CarouselView", StringComparison.OrdinalIgnoreCase))
                    {
                        cascades.Add(
                            "onSelect: [ :item | dispatch value: #{ #type -> #selectCarouselItem. #value -> item asString } ]");
                    }
                    else
                    {
                        AppendHoistedEvents(node, cascades, ctx, prefer: "onSelect");
                    }
                }

                if (el.Equals("CarouselView", StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add(new MauiMigrationDiagnostic(
                        MauiDiagnosticSeverity.Info,
                        node.SourceFile,
                        node.Line,
                        "CarouselView",
                        "MAUI <CarouselView> composed as ListView (peek/snap approximated; MediaElement rows are titles until a media host exists).",
                        "Seed #itemSource strings in init; optional later: horizontal pager host or rich row widgets."));
                }

                if (node.HasItemTemplate)
                {
                    diagnostics.Add(new MauiMigrationDiagnostic(
                        MauiDiagnosticSeverity.Warning,
                        node.SourceFile,
                        node.Line,
                        $"{el}.ItemTemplate",
                        $"Custom <{el}.ItemTemplate> simplified to TalkDSL ListView string rows.",
                        "For rich row layouts, map over the collection in view:dispatch: or extend ListView."));
                }
                break;
            }

            case "Image":
            {
                if (TryEmitGravatarSource(node, ctx, cascades))
                {
                    // GravatarImageSource → gravatarUrlDefault:
                }
                else if (node.Bindings.TryGetValue("Source", out var srcBinding) && srcBinding.Path != ".")
                {
                    var prop = ctx.EnsureProperty(srcBinding.Path);
                    var rawSrc = srcBinding.RawExpression ?? "";
                    if (rawSrc.Contains("ImageResourceConverter", StringComparison.OrdinalIgnoreCase))
                    {
                        // Embedded resource id → Assets leaf (XCT.png / MCT.png).
                        if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) ||
                            prop.TalkDSLDefault == "''")
                        {
                            prop.TalkDSLDefault = GuessImageResourceDefault(prop.Key, prop.ClrName);
                        }
                        cascades.Insert(0,
                            $"source: ((model at: #{prop.Key}) asString asImageResourceFileName)");
                    }
                    else
                    {
                        var sourceExpr = $"(model at: #{prop.Key}) asString";
                        if (rawSrc.Contains("ServiceNameToIconConverter", StringComparison.OrdinalIgnoreCase))
                            sourceExpr = $"({sourceExpr} asServiceIcon)";
                        else if (TryBindingFallback(srcBinding, ctx, sourceExpr, out var fallbackSource))
                            sourceExpr = fallbackSource;
                        else if ((node.Attributes.TryGetValue("LoadingPlaceholder", out var placeholder) ||
                                  node.Attributes.TryGetValue("ErrorPlaceholder", out placeholder)) &&
                                 !string.IsNullOrWhiteSpace(placeholder) &&
                                 !placeholder.TrimStart().StartsWith('{'))
                        {
                            // FFImageLoading CachedImage placeholder shows until the bound source loads.
                            sourceExpr = $"({sourceExpr} isEmpty ifTrue: [ {MauiNaming.EscapeSmalltalkString(placeholder.Trim())} ] ifFalse: [ {sourceExpr} ])";
                        }
                        cascades.Insert(0, $"source: {sourceExpr}");
                    }
                }
                else if (node.Attributes.TryGetValue("Source", out var src))
                    cascades.Insert(0, $"source: {MauiNaming.EscapeSmalltalkString(src)}");
                if (node.Attributes.TryGetValue("pressedSource", out var pressed) ||
                    node.Attributes.TryGetValue("PressedImageSource", out pressed))
                    cascades.Add($"pressedSource: {MauiNaming.EscapeSmalltalkString(pressed)}");
                if (node.Attributes.TryGetValue("Aspect", out var aspect))
                {
                    // AspectFill contains "Fit", so Fill has to win.
                    if (aspect.Contains("Fill", StringComparison.OrdinalIgnoreCase))
                        cascades.Add("aspect: #fill");
                    else if (aspect.Contains("Fit", StringComparison.OrdinalIgnoreCase))
                        cascades.Add("aspectFit");
                }
                if (TryExtractFirstNumber(node, "Rotation", out var imageRotation))
                    cascades.Add($"rotation: {imageRotation}");
                if (TryExtractColor(node, "tintColor", out var imgTint) ||
                    TryExtractColor(node, "TintColor", out imgTint))
                    cascades.Add($"tintColor: {imgTint}");
                if (ctx.HasBotAnimDemo && IsBotImageAnimKind(ctx.BotAnimDemo))
                {
                    cascades.Add("animationKey: #botImg");
                    cascades.Add($"animate: {EmitBotAnimSpecExpression(ctx)}");
                    if (!cascades.Any(c => c.StartsWith("alignment:", StringComparison.Ordinal)))
                        cascades.Add("alignment: #center");
                }
                AppendHoistedEvents(node, cascades, ctx, prefer: "onTap");
                AppendHoistedAnimations(node, cascades);
                break;
            }

            case "Video":
            {
                // HOST_PARITY: VideoPlayback — MauiVideoHoister already resolved Source (URL / StaticResource / ResourceVideoSource).
                if (node.Bindings.TryGetValue("Source", out var videoBind) && videoBind.Path != ".")
                {
                    var prop = ctx.EnsureProperty(videoBind.Path);
                    cascades.Insert(0, $"source: (model at: #{prop.Key}) asString");
                }
                else if (node.Attributes.ContainsKey("ssVideoPickSource"))
                {
                    cascades.Insert(0, "source: (model at: #source) asString");
                }
                else if (node.Attributes.TryGetValue("Source", out var videoSrc) && !string.IsNullOrWhiteSpace(videoSrc))
                {
                    cascades.Insert(0, $"source: {MauiNaming.EscapeSmalltalkString(videoSrc.Trim())}");
                }
                if (node.Attributes.TryGetValue("AutoPlay", out var autoPlay) && IsFalseLiteral(autoPlay))
                    cascades.Add("autoPlay: false");
                if (node.Attributes.TryGetValue("AreTransportControlsEnabled", out var transport) && IsFalseLiteral(transport))
                    cascades.Add("transportControls: false");
                if (node.Attributes.TryGetValue("IsLooping", out var looping) &&
                    looping.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                    cascades.Add("isLooping: true");
                // HOST_PARITY: VideoTransport — Status / Position / Duration flow back into the model;
                // code-behind Play / Pause / Stop and PositionSlider seeks flow out through playState: / seekTo:.
                if (node.Attributes.ContainsKey("ssVideoTransport"))
                {
                    ctx.HasVideoTransport = true;
                    cascades.Add("playState: (model at: #playState)");
                }
                if (node.Attributes.ContainsKey("ssVideoStatus"))
                {
                    ctx.HasVideoStatus = true;
                    cascades.Add("onStatusChanged: [ :s | dispatch value: #{ #type -> #videoStatus. #value -> s } ]");
                }
                if (node.Attributes.ContainsKey("ssVideoPosition") || ctx.HasVideoPosition)
                {
                    ctx.HasVideoPosition = true;
                    cascades.Add("seekTo: (model at: #seekTo)");
                    cascades.Add("onPositionChanged: [ :p | dispatch value: #{ #type -> #videoPosition. #value -> p } ]");
                    cascades.Add("onDurationChanged: [ :d | dispatch value: #{ #type -> #videoDuration. #value -> d } ]");
                }
                break;
            }

            case "WebView":
            {
                // HOST_PARITY: WebViewSource & WebViewLocalAssetWasm — MAUI WebView / BlazorWebView → source:.
                if (el.Equals("BlazorWebView", StringComparison.Ordinal))
                {
                    var hostPage = node.Attributes.TryGetValue("HostPage", out var hp) ? hp : "wwwroot/index.html";
                    var assetUrl = MauiBlazorWasmPublisher.ResolveHostPageSource(hostPage);
                    cascades.Insert(0, $"source: {MauiNaming.EscapeSmalltalkString(assetUrl)}");
                }
                else if (node.Bindings.TryGetValue("Source", out var webBind) && webBind.Path != ".")
                {
                    var prop = ctx.EnsureProperty(webBind.Path);
                    cascades.Insert(0, $"source: (model at: #{prop.Key}) asString");
                }
                else if (node.Attributes.TryGetValue("Source", out var webSrc) &&
                         !string.IsNullOrWhiteSpace(webSrc))
                {
                    cascades.Insert(0, $"source: {MauiNaming.EscapeSmalltalkString(webSrc.Trim())}");
                }
                else
                {
                    cascades.Insert(0, "source: 'about:blank'");
                }

                break;
            }

            case "ImageButton":
            {
                // MAUI ImageButton — image-only; same source path as Image.
                if (TryEmitGravatarSource(node, ctx, cascades))
                {
                    // GravatarImageSource → source:
                }
                else if (node.Bindings.TryGetValue("Source", out var imgBtnSrc) && imgBtnSrc.Path != ".")
                {
                    var prop = ctx.EnsureProperty(imgBtnSrc.Path);
                    cascades.Insert(0, $"source: (model at: #{prop.Key}) asString");
                }
                else if (node.Attributes.TryGetValue("Source", out var imgBtnLit))
                    cascades.Insert(0, $"source: {MauiNaming.EscapeSmalltalkString(imgBtnLit)}");
                if (node.Attributes.TryGetValue("Clicked", out var imgBtnClicked))
                {
                    var sym = MapClickedHandlerSymbol(imgBtnClicked);
                    cascades.Add($"onTap: [ dispatch value: #{sym} ]");
                }
                else
                    AppendHoistedEvents(node, cascades, ctx, prefer: "onTap");
                AppendHoistedAnimations(node, cascades);
                break;
            }

            case "AvatarView":
            {
                if (TryEmitGravatarSource(node, ctx, cascades))
                {
                    // Gravatar on AvatarView.ImageSource
                }
                else if ((node.Bindings.TryGetValue("ImageSource", out var avSrcBinding) ||
                          node.Bindings.TryGetValue("Source", out avSrcBinding)) &&
                         avSrcBinding.Path != ".")
                {
                    var srcProp = ctx.EnsureProperty(avSrcBinding.Path);
                    cascades.Insert(0, $"source: (model at: #{srcProp.Key}) asString");
                }
                else if (node.Attributes.TryGetValue("Source", out var avSrc) ||
                         node.Attributes.TryGetValue("ImageSource", out avSrc))
                    cascades.Insert(0, $"source: {MauiNaming.EscapeSmalltalkString(avSrc)}");

                if (node.Bindings.TryGetValue("Text", out var avTextBinding) &&
                    avTextBinding.Path != ".")
                {
                    var textProp = ctx.EnsureProperty(avTextBinding.Path);
                    cascades.Insert(0, $"text: (model at: #{textProp.Key}) asString");
                }
                else if (node.Attributes.TryGetValue("Text", out var avText) &&
                         !string.IsNullOrWhiteSpace(avText))
                    cascades.Insert(0, $"text: {MauiNaming.EscapeSmalltalkString(avText)}");

                if (TryExtractColor(node, "TextColor", out var avTc))
                    cascades.Add($"textColor: {avTc}");
                if (TryExtractFirstNumber(node, "FontSize", out var avFs))
                    cascades.Add($"fontSize: {avFs}");
                if (node.Attributes.TryGetValue("FontAttributes", out var fa) &&
                    !string.IsNullOrWhiteSpace(fa))
                {
                    if (fa.Contains("Bold", StringComparison.OrdinalIgnoreCase))
                        cascades.Add("bold: true");
                    if (fa.Contains("Italic", StringComparison.OrdinalIgnoreCase))
                        cascades.Add("italic: true");
                }

                // Replace Truncated cornerRadius from AppendCommonVisualProps with full MAUI string.
                cascades.RemoveAll(c => c.StartsWith("cornerRadius:", StringComparison.Ordinal));
                if (node.Attributes.TryGetValue("CornerRadius", out var avCorners) &&
                    !string.IsNullOrWhiteSpace(avCorners))
                {
                    cascades.Add(avCorners.Contains(',')
                        ? $"cornerRadius: {MauiNaming.EscapeSmalltalkString(avCorners.Trim())}"
                        : $"cornerRadius: {avCorners.Trim()}");
                }
                else
                    cascades.Add("cornerRadius: 32");

                if (TryExtractFirstNumber(node, "BorderWidth", out var avBw))
                    cascades.Add($"borderWidth: {avBw}");
                else
                    cascades.Add("borderWidth: 2");

                if (node.Attributes.TryGetValue("ssStrokeStart", out var strokeStart) &&
                    node.Attributes.TryGetValue("ssStrokeEnd", out var strokeEnd))
                {
                    cascades.Add($"borderBrushStart: {MauiNaming.EscapeSmalltalkString(strokeStart)}");
                    cascades.Add($"borderBrushEnd: {MauiNaming.EscapeSmalltalkString(strokeEnd)}");
                }
                else if (TryExtractColor(node, "BorderColor", out var avBorder) ||
                         TryExtractColor(node, "Stroke", out avBorder))
                    cascades.Add($"borderColor: {avBorder}");

                if (node.Attributes.TryGetValue("ssFillStart", out var fillStart) &&
                    node.Attributes.TryGetValue("ssFillEnd", out var fillEnd))
                {
                    cascades.Add($"backgroundBrushStart: {MauiNaming.EscapeSmalltalkString(fillStart)}");
                    cascades.Add($"backgroundBrushEnd: {MauiNaming.EscapeSmalltalkString(fillEnd)}");
                }

                if (node.Attributes.TryGetValue("StrokeShape", out var strokeShape) &&
                    !string.IsNullOrWhiteSpace(strokeShape) &&
                    strokeShape.Contains("Polyline", StringComparison.OrdinalIgnoreCase))
                    cascades.Add($"strokeShape: {MauiNaming.EscapeSmalltalkString(strokeShape.Trim())}");

                if (node.Attributes.TryGetValue("ssClipWidth", out var clipWidth) &&
                    !string.IsNullOrWhiteSpace(clipWidth))
                    cascades.Add($"clipWidth: {clipWidth.Trim()}");

                if (node.Attributes.TryGetValue("ssShadowBrush", out var shBrush) &&
                    !string.IsNullOrWhiteSpace(shBrush))
                    cascades.Add($"shadowColor: {MauiNaming.EscapeSmalltalkString(shBrush.Trim())}");
                if (node.Attributes.TryGetValue("ssShadowOpacity", out var shOp) &&
                    !string.IsNullOrWhiteSpace(shOp))
                    cascades.Add($"shadowOpacity: {shOp.Trim()}");
                if (node.Attributes.TryGetValue("ssShadowRadius", out var shRad) &&
                    !string.IsNullOrWhiteSpace(shRad))
                    cascades.Add($"shadowRadius: {shRad.Trim()}");
                if (node.Attributes.TryGetValue("ssShadowOffset", out var shOff) &&
                    !string.IsNullOrWhiteSpace(shOff))
                    cascades.Add($"shadowOffset: {MauiNaming.EscapeSmalltalkString(shOff.Trim())}");

                if (TryExtractFirstNumber(node, "Rotation", out var rotationDeg))
                    cascades.Add($"rotation: {rotationDeg}");

                diagnostics.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Info,
                    node.SourceFile,
                    node.Line,
                    "AvatarView",
                    "MAUI <AvatarView> emitted as first-class AvatarView (image/text + stroke/fill).",
                    "Live + desktop hosts clip image or show initials with solid/gradient stroke and fill; StrokeShape Polyline → strokeShape:; Shadow → shadowColor:/Opacity:/Radius:/Offset:."));
                break;
            }

            case "Spacer":
            {
                if (TryExtractFirstNumber(node, "HeightRequest", out var h))
                {
                    cascades.Add($"height: {h}");
                    cascades.Add($"minLength: {h}");
                }
                else if (TryExtractFirstNumber(node, "WidthRequest", out var w))
                    cascades.Add($"minLength: {w}");
                else
                    cascades.Add("minLength: 12");

                // VariableMultiValueConverter BoxView — red/green from All/Any/GreaterThan.
                if (TryEmitVariableMultiBackground(node, cascades))
                {
                    // Condition-driven fill already added.
                }
                // ColorsConverter BoxView preview — bind fill to #backgroundColor when present.
                else if (el.Equals("BoxView", StringComparison.OrdinalIgnoreCase) &&
                    ctx.PropsByKey.ContainsKey("backgroundColor"))
                    cascades.Add("backgroundColor: (model at: #backgroundColor)");
                break;
            }

            case "ScrollView":
            {
                if (node.Attributes.TryGetValue("Orientation", out var so))
                {
                    if (so.Equals("Both", StringComparison.OrdinalIgnoreCase))
                        cascades.Add("orientation: #both");
                    else if (so.Equals("Horizontal", StringComparison.OrdinalIgnoreCase))
                        cascades.Add("orientation: #horizontal");
                }
                if (node.Attributes.TryGetValue("HorizontalScrollBarVisibility", out var hVis) &&
                    !string.IsNullOrWhiteSpace(hVis))
                {
                    cascades.Add($"horizontalScrollBarVisibility: #{hVis.Trim().ToLowerInvariant()}");
                }
                if (node.Attributes.TryGetValue("VerticalScrollBarVisibility", out var vVis) &&
                    !string.IsNullOrWhiteSpace(vVis))
                {
                    cascades.Add($"verticalScrollBarVisibility: #{vVis.Trim().ToLowerInvariant()}");
                }
                goto case "__layoutChildren";
            }

            case "AbsoluteLayout":
            case "VerticalStack":
            case "HorizontalStack":
            case "ResponsiveStack":
            case "WrapStack":
            case "Card":
            case "__layoutChildren":
            {
                if (widgetClass is "Card" or "VerticalStack" or "HorizontalStack" or "ResponsiveStack" or "WrapStack")
                {
                    if (widgetClass == "Card")
                    {
                        if (TryExtractFirstNumber(node, "Shadow", out var elev) ||
                            TryExtractFirstNumber(node, "Elevation", out elev))
                            cascades.Add($"elevation: {elev}");
                        else if (node.Attributes.ContainsKey("Shadow") ||
                                 node.Children.Any(c => c.ElementName.Contains("Shadow", StringComparison.OrdinalIgnoreCase)))
                            cascades.Add("elevation: 4");

                        // Border.Background LinearGradientBrush → Card fill gradient.
                        if (node.Attributes.TryGetValue("ssFillStart", out var cardFillStart) &&
                            node.Attributes.TryGetValue("ssFillEnd", out var cardFillEnd) &&
                            !string.IsNullOrWhiteSpace(cardFillStart) &&
                            !string.IsNullOrWhiteSpace(cardFillEnd))
                        {
                            cascades.Add(
                                $"backgroundBrushStart: {MauiNaming.EscapeSmalltalkString(cardFillStart.Trim())}");
                            if (node.Attributes.TryGetValue("ssFillMid", out var cardFillMid) &&
                                !string.IsNullOrWhiteSpace(cardFillMid))
                            {
                                cascades.Add(
                                    $"backgroundBrushMid: {MauiNaming.EscapeSmalltalkString(cardFillMid.Trim())}");
                            }
                            cascades.Add(
                                $"backgroundBrushEnd: {MauiNaming.EscapeSmalltalkString(cardFillEnd.Trim())}");
                        }

                        if (TryExtractColor(node, "BorderColor", out var cardBorder) ||
                            TryExtractColor(node, "Stroke", out cardBorder))
                            cascades.Add($"borderColor: {cardBorder}");

                        if (TryExtractFirstNumber(node, "StrokeThickness", out var strokeTh))
                            cascades.Add($"borderThickness: {strokeTh}");
                        else if (node.Attributes.TryGetValue("StrokeThickness", out var strokeThLit) &&
                                 strokeThLit.Equals("0", StringComparison.Ordinal))
                            cascades.Add("borderThickness: 0");
                        if (node.Attributes.TryGetValue("StrokeDashArray", out var dash) &&
                            !string.IsNullOrWhiteSpace(dash))
                            cascades.Add($"strokeDashArray: {MauiNaming.EscapeSmalltalkString(dash.Trim())}");

                        // Border.Shadow → Live Card shadowColor/Opacity/Radius/Offset.
                        if (node.Attributes.TryGetValue("ssShadowBrush", out var cardShadowBrush) &&
                            !string.IsNullOrWhiteSpace(cardShadowBrush))
                            cascades.Add($"shadowColor: {MauiNaming.EscapeSmalltalkString(cardShadowBrush.Trim())}");
                        if (node.Attributes.TryGetValue("ssShadowOpacity", out var cardShadowOpacity) &&
                            !string.IsNullOrWhiteSpace(cardShadowOpacity))
                            cascades.Add($"shadowOpacity: {cardShadowOpacity.Trim()}");
                        if (node.Attributes.TryGetValue("ssShadowRadius", out var cardShadowRadius) &&
                            !string.IsNullOrWhiteSpace(cardShadowRadius))
                            cascades.Add($"shadowRadius: {cardShadowRadius.Trim()}");
                        if (node.Attributes.TryGetValue("ssShadowOffset", out var cardShadowOffset) &&
                            !string.IsNullOrWhiteSpace(cardShadowOffset))
                            cascades.Add($"shadowOffset: {MauiNaming.EscapeSmalltalkString(cardShadowOffset.Trim())}");

                        // MAUI Border default Padding is 0. Live Card defaults unsized
                        // padding to 16, which insets a flag Image and leaves square corners
                        // inside the rounded frame.
                        if (node.ElementName.Equals("Border", StringComparison.OrdinalIgnoreCase) &&
                            !cascades.Any(c => c.StartsWith("padding:", StringComparison.Ordinal)) &&
                            !node.Attributes.ContainsKey("Padding"))
                            cascades.Add("padding: 0");
                        // Sized Frame / Avatar without Padding — same zero pad as MAUI.
                        else if (!cascades.Any(c => c.StartsWith("padding:", StringComparison.Ordinal)) &&
                            !node.Attributes.ContainsKey("Padding") &&
                            TryExtractFirstNumber(node, "WidthRequest", out _) &&
                            TryExtractFirstNumber(node, "HeightRequest", out _))
                            cascades.Add("padding: 0");

                        // MAUI BoxView is a filled rectangle — no ContentView hairline.
                        if (node.ElementName.Equals("BoxView", StringComparison.OrdinalIgnoreCase) &&
                            !cascades.Any(c => c.StartsWith("borderThickness:", StringComparison.Ordinal)))
                            cascades.Add("borderThickness: 0");
                    }

                    // TouchBehavior / ImageTouchBehavior hoist onto layouts and cards.
                    AppendHoistedEvents(node, cascades, ctx, prefer: "onTap");
                    AppendHoistedAnimations(node, cascades);

                    // BugSweeper ribbons — code-behind toggles IsVisible; bind to #gameRibbon.
                    // MAUI Style Ribbon Margin=0,0,0,110 sits above center (Play again is below).
                    // End-game: Cmd animate: #congratsRibbon / #consolationRibbon (scale/rotate).
                    if (node.Attributes.TryGetValue("Name", out var ribbonName))
                    {
                        if (ribbonName.Equals("congratulationsText", StringComparison.OrdinalIgnoreCase))
                        {
                            EnsureBugBoardModel(ctx);
                            cascades.Add("visible: (((model at: #gameRibbon) asString) = 'congrats')");
                            if (!cascades.Any(c => c.StartsWith("margin:", StringComparison.Ordinal)))
                                cascades.Add("margin: '0,0,0,110'");
                            cascades.Add("animationKey: #congratsRibbon");
                            cascades.Add(
                                "animate: #{ #kind -> #parallel. #anims -> #( #{ #kind -> #scaleTo. #from -> 0. #to -> 1.8. #ms -> 1000. #easing -> 'CubicOut' } #{ #kind -> #rotateTo. #from -> 0. #to -> 1080. #ms -> 1000. #easing -> 'CubicOut' } ) }");
                        }
                        else if (ribbonName.Equals("consolationText", StringComparison.OrdinalIgnoreCase))
                        {
                            EnsureBugBoardModel(ctx);
                            cascades.Add("visible: (((model at: #gameRibbon) asString) = 'consolation')");
                            if (!cascades.Any(c => c.StartsWith("margin:", StringComparison.Ordinal)))
                                cascades.Add("margin: '0,0,0,110'");
                            cascades.Add("animationKey: #consolationRibbon");
                            cascades.Add(
                                "animate: #{ #kind -> #scaleTo. #from -> 0. #to -> 2.0. #ms -> 5000. #easing -> 'Linear' }");
                        }
                    }
                }

                // BindableLayout.ItemsSource + DemoInfo rows → tappable gallery cards.
                if (widgetClass == "VerticalStack" &&
                    ctx.HasDemoGallery &&
                    TryDemoList(node, ctx, out var demoList))
                {
                    var cards = EmitDemoGalleryCards(ctx, demoList, indentLevel + 1, node.ItemTemplate).ToList();
                    foreach (var demoCard in cards)
                        cascades.Add($"add: ({demoCard})");
                    diagnostics.Add(new MauiMigrationDiagnostic(
                        MauiDiagnosticSeverity.Info,
                        node.SourceFile,
                        node.Line,
                        "BindableLayout.Demos",
                        $"Emitted {cards.Count} DemoInfo gallery card(s).",
                        ctx.UsesPushPopNavigation
                            ? "Code-behind DemoInfo + NavigateCommand → TalkDSL #pushPage."
                            : "Code-behind DemoInfo + NavigateCommand → TalkDSL drillView:/openDrill:."));
                    break;
                }

                // BindableLayout of templated rows (People cards) stays a VerticalStack of item rows.
                if (widgetClass == "VerticalStack" &&
                    node.ItemTemplate is not null &&
                    node.Bindings.TryGetValue("ItemsSource", out var bindableItems) &&
                    !string.IsNullOrWhiteSpace(bindableItems.Path) &&
                    !IsDemoListPath(bindableItems.Path, ctx))
                {
                    cascades.Add($"add: ({EmitBindableRows(node, bindableItems.Path, ctx, diagnostics, indentLevel + 1)})");
                    if (node.Attributes.TryGetValue("ssEmptyViewText", out var emptyText) &&
                        !string.IsNullOrWhiteSpace(emptyText))
                    {
                        var listKey = MauiNaming.ToCamelCase(bindableItems.Path);
                        cascades.Add(
                            $"add: (Label new text: {MauiNaming.EscapeSmalltalkString(emptyText)}; padding: '16'; fontSize: 13; visible: ((((model at: #{listKey}) size) = 0)); yourself)");
                    }
                    break;
                }

                foreach (var child in node.Children)
                {
                    // Skip leftover attachment nodes if any survived stripping.
                    if (IsAttachmentElementName(child.ElementName))
                        continue;
                    var childExpr = EmitWidgetExpression(child, ctx, diagnostics, indentLevel + 1);
                    cascades.Add($"add: ({childExpr})");
                    if (ctx.HasUnboundNoteComposer &&
                        child.Attributes.TryGetValue("ssAddNoteButton", out var addNoteChild) &&
                        addNoteChild.Equals("true", StringComparison.OrdinalIgnoreCase))
                    {
                        cascades.Add(
                            "add: ((((model at: #notes) == nil) ifTrue: [ #( ) ] ifFalse: [ model at: #notes ]) inject: (VerticalStack new spacing: 8; yourself) into: [ :col :note | col add: (Label new text: (note asString); fontSize: 16; fontFamily: 'InterRegular'; color: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'; yourself) ])");
                    }
                }
                break;
            }
        }

        ApplyTriggerParityCascades(node, cascades);

        // IsEqualConverter DataTrigger → live ifTrue:ifFalse: (avoid hollow *Trigger flags).
        if (TryEmitIsEqualTriggerLabel(node, cascades, out var isEqualExpr))
            return isEqualExpr;

        // MultiMathExpressionConverter Label (sum result or validation DataTrigger).
        if (TryEmitMultiMathLabel(node, cascades, out var multiMathExpr))
            return multiMathExpr;

        // VariableMultiValueConverter Label (All / Any / GreaterThan bool MultiBinding).
        if (TryEmitVariableMultiLabel(node, cascades, ctx, out var variableMultiExpr))
            return variableMultiExpr;

        ApplyEnumDataTriggerCascades(node, cascades);

        // Boolean DataTrigger (Value="True"/"False", no converter) → live ifTrue:ifFalse: on #srcKey.
        if (TryApplyOrEmitBoolDataTriggerWidget(widgetClass, node, cascades, pad, indentLevel, out var boolTriggerExpr))
            return boolTriggerExpr;

        if (node.Attributes.TryGetValue("ssColorExpr", out var colorExpr))
        {
            cascades.RemoveAll(c => c.StartsWith("color:", StringComparison.Ordinal));
            cascades.Add($"color: {colorExpr}");
        }

        if (widgetClass == "TextField" && node.Attributes.TryGetValue("ssLineColorExpr", out var lineExpr))
            return EmitUnderlinedField(widgetClass, cascades, node, lineExpr, pad, indentLevel);

        // VSM / DataTrigger: wrap widget in a match: on the hoisted model key.
        if (!string.IsNullOrWhiteSpace(node.VisualStateModelKey) && node.VisualStateSetters.Count > 0)
            return EmitVisualStateWrappedWidget(widgetClass, cascades, node, pad, indentLevel);

        if (cascades.Count == 0)
            return $"{widgetClass} new yourself";

        // Keep simple leaf widgets concise on one line when possible.
        bool isContainer = widgetClass is "VerticalStack" or "HorizontalStack" or "ResponsiveStack" or "WrapStack" or "ScrollView" or "Card";
        if (!isContainer && cascades.Count <= 4 && cascades.All(c => !c.Contains('\n')))
        {
            return $"{widgetClass} new {string.Join("; ", cascades)}; yourself";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{widgetClass} new");
        foreach (var c in cascades)
            sb.AppendLine($"{pad}{c};");
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static void ApplyTriggerParityCascades(MauiXamlNode node, List<string> cascades)
    {
        if (TryExtractFirstNumber(node, "MaximumWidthRequest", out var maxWidth) &&
            !cascades.Any(c => c.StartsWith("maxWidth:", StringComparison.Ordinal)))
            cascades.Add($"maxWidth: {maxWidth}");
        if (node.Attributes.TryGetValue("ssTextExpr", out var textExpr) &&
            !string.IsNullOrWhiteSpace(textExpr))
        {
            cascades.RemoveAll(c => c.StartsWith("text:", StringComparison.Ordinal));
            cascades.Add($"text: {textExpr}");
        }
        if (node.Attributes.TryGetValue("ssEnabledWhen", out var enabledWhen) &&
            !string.IsNullOrWhiteSpace(enabledWhen))
        {
            cascades.RemoveAll(c => c.StartsWith("enabled:", StringComparison.Ordinal));
            cascades.Add($"enabled: {enabledWhen}");
        }
        if (node.Attributes.TryGetValue("ssFocusKey", out var ssFocusKey) &&
            !cascades.Any(c => c.StartsWith("focusKey:", StringComparison.Ordinal)))
            cascades.Add($"focusKey: #{ssFocusKey}");
        if (node.Attributes.TryGetValue("ssNumericValidate", out var numKey))
        {
            cascades.RemoveAll(c => c.StartsWith("foregroundColor:", StringComparison.Ordinal));
            cascades.Add(
                $"foregroundColor: ((((((model at: #{numKey}) asString) size) = 0) ifTrue: [ '{{AppThemeBinding Light=#17151F, Dark=#F4F2FA}}' ] ifFalse: [ ((((model at: #{numKey}) asString) tryParseFloat) isNil ifTrue: [ '#FF0000' ] ifFalse: [ '{{AppThemeBinding Light=#17151F, Dark=#F4F2FA}}' ]) ]))");
        }
        if (node.Attributes.TryGetValue("ssFocusBg", out var focusBg))
        {
            // Host TextFieldPropertyTrigger — declarative IsFocused setters (no focusedKey MVU).
            if (!cascades.Any(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal)))
                cascades.Add("backgroundColor: '{AppThemeBinding Light=#EAE7F3, Dark=#2A2737}'");
            if (!cascades.Any(c => c.StartsWith("foregroundColor:", StringComparison.Ordinal)))
                cascades.Add("foregroundColor: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'");
            if (!cascades.Any(c => c.StartsWith("placeholderColor:", StringComparison.Ordinal)))
                cascades.Add("placeholderColor: '{AppThemeBinding Light=#6B6682, Dark=#8C879F}'");
            cascades.RemoveAll(c =>
                c.StartsWith("focusBackgroundColor:", StringComparison.Ordinal) ||
                c.StartsWith("focusForegroundColor:", StringComparison.Ordinal) ||
                c.StartsWith("focusPlaceholderColor:", StringComparison.Ordinal));
            cascades.Add($"focusBackgroundColor: {focusBg}");
            var focusFg = node.Attributes.TryGetValue("ssFocusFg", out var ffg) && !string.IsNullOrWhiteSpace(ffg)
                ? ffg
                : "'#17151F'";
            var focusPh = node.Attributes.TryGetValue("ssFocusPh", out var fph) && !string.IsNullOrWhiteSpace(fph)
                ? fph
                : "'#3F3B4D'";
            cascades.Add($"focusForegroundColor: {focusFg}");
            cascades.Add($"focusPlaceholderColor: {focusPh}");
        }
        if (node.Attributes.TryGetValue("ssFadeEnter", out _))
            AppendFadeTriggerActions(node, cascades);
        if (node.Attributes.TryGetValue("ssPopOnTap", out _) &&
            !cascades.Any(c => c.StartsWith("animateOnTap:", StringComparison.Ordinal)))
        {
            cascades.Add("animateOnTap: (Anim sequence: ((#( ) addImmutable: (Anim scaleTo: 2 from: 1 ms: 250)) addImmutable: (Anim scaleTo: 1 from: 2 ms: 250)))");
        }
        if (node.Attributes.TryGetValue("ssAdaptiveBreakpoint", out var abp) &&
            !cascades.Any(c => c.StartsWith("breakpoint:", StringComparison.Ordinal)))
            cascades.Add($"breakpoint: {abp}");
        if (node.Attributes.TryGetValue("ssBackgroundExpr", out var bgExpr) &&
            !string.IsNullOrWhiteSpace(bgExpr))
        {
            cascades.RemoveAll(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal));
            cascades.Add($"backgroundColor: {bgExpr}");
        }
    }

    /// <summary>
    /// Trigger IsFocused EnterActions/ExitActions color tween (FadeTriggerAction) →
    /// animateOnFocus:/animateOnBlur: colorTo. Host tweens the field fill (TextFieldColorToFluentResources).
    /// </summary>
    private static void AppendFadeTriggerActions(MauiXamlNode node, List<string> cascades)
    {
        var fallback = MauiColorTriggerActionExtractor.SampleFadeDefault;
        var enterBg = node.Attributes.GetValueOrDefault("ssFadeEnterBg") ?? fallback.EnterBackground;
        var exitBg = node.Attributes.GetValueOrDefault("ssFadeExitBg");
        var ms = node.Attributes.GetValueOrDefault("ssFadeMs") ?? fallback.Ms.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var easing = node.Attributes.GetValueOrDefault("ssFadeEasing") ?? fallback.Easing;
        string Spec(string bg) =>
            $"#{{ #kind -> #colorTo. #background -> '{bg}'. #ms -> {ms}. #easing -> #{easing}. #rate -> 16 }}";
        if (!cascades.Any(c => c.StartsWith("animateOnFocus:", StringComparison.Ordinal)))
            cascades.Add($"animateOnFocus: {Spec(enterBg)}");
        if (exitBg is not null && !cascades.Any(c => c.StartsWith("animateOnBlur:", StringComparison.Ordinal)))
            cascades.Add($"animateOnBlur: {Spec(exitBg)}");
    }

    private static void AppendCommonVisualProps(
        MauiXamlNode node,
        List<string> cascades,
        List<MauiMigrationDiagnostic> diagnostics,
        PageEmitContext? ctx = null)
    {
        if (TryEmitThicknessProp(node, "Padding", "padding", cascades))
        {
            // emitted
        }
        if (TryEmitThicknessProp(node, "Margin", "margin", cascades))
        {
            // emitted — do not map Margin → padding (clips Overlay ribbons / Play again).
        }

        if (TryExtractFirstNumber(node, "Spacing", out var spacing))
            cascades.Add($"spacing: {spacing}");
        // MAUI CornerRadius / StrokeShape RoundRectangle may be "40,0,0,40" (asymmetric).
        if (node.Attributes.TryGetValue("CornerRadius", out var cornerRaw) &&
            !string.IsNullOrWhiteSpace(cornerRaw))
        {
            if (cornerRaw.Contains(',', StringComparison.Ordinal))
                cascades.Add($"cornerRadius: {MauiNaming.EscapeSmalltalkString(cornerRaw.Trim())}");
            else if (TryExtractFirstNumber(node, "CornerRadius", out var radius))
                cascades.Add($"cornerRadius: {radius}");
        }
        else if (TryExtractFirstNumber(node, "CornerRadius", out var radiusOnly))
            cascades.Add($"cornerRadius: {radiusOnly}");
        if (TryExtractFirstNumber(node, "WidthRequest", out var width))
            cascades.Add($"width: {width}");
        if (TryExtractFirstNumber(node, "MaximumWidthRequest", out var maxWidth))
            cascades.Add($"maxWidth: {maxWidth}");
        if (node.Attributes.TryGetValue("ssTextExpr", out var textExpr) &&
            !string.IsNullOrWhiteSpace(textExpr))
        {
            cascades.RemoveAll(c => c.StartsWith("text:", StringComparison.Ordinal));
            cascades.Add($"text: {textExpr}");
        }
        if (node.Attributes.TryGetValue("ssEnabledWhen", out var enabledWhen) &&
            !string.IsNullOrWhiteSpace(enabledWhen))
        {
            cascades.RemoveAll(c => c.StartsWith("enabled:", StringComparison.Ordinal));
            cascades.Add($"enabled: {enabledWhen}");
        }
        if (node.Attributes.TryGetValue("ssFocusKey", out var ssFocusKey) &&
            !cascades.Any(c => c.StartsWith("focusKey:", StringComparison.Ordinal)))
            cascades.Add($"focusKey: #{ssFocusKey}");
        if (node.Attributes.TryGetValue("ssNumericValidate", out var numKey))
        {
            cascades.RemoveAll(c => c.StartsWith("foregroundColor:", StringComparison.Ordinal));
            cascades.Add(
                $"foregroundColor: ((((((model at: #{numKey}) asString) size) = 0) ifTrue: [ '{{AppThemeBinding Light=#17151F, Dark=#F4F2FA}}' ] ifFalse: [ ((((model at: #{numKey}) asString) tryParseFloat) isNil ifTrue: [ '#FF0000' ] ifFalse: [ '{{AppThemeBinding Light=#17151F, Dark=#F4F2FA}}' ]) ]))");
        }
        if (node.Attributes.TryGetValue("ssFocusBg", out var focusBg))
        {
            if (!cascades.Any(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal)))
                cascades.Add("backgroundColor: '{AppThemeBinding Light=#EAE7F3, Dark=#2A2737}'");
            if (!cascades.Any(c => c.StartsWith("foregroundColor:", StringComparison.Ordinal)))
                cascades.Add("foregroundColor: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'");
            if (!cascades.Any(c => c.StartsWith("placeholderColor:", StringComparison.Ordinal)))
                cascades.Add("placeholderColor: '{AppThemeBinding Light=#6B6682, Dark=#8C879F}'");
            cascades.RemoveAll(c =>
                c.StartsWith("focusBackgroundColor:", StringComparison.Ordinal) ||
                c.StartsWith("focusForegroundColor:", StringComparison.Ordinal) ||
                c.StartsWith("focusPlaceholderColor:", StringComparison.Ordinal));
            cascades.Add($"focusBackgroundColor: {focusBg}");
            var focusFg = node.Attributes.TryGetValue("ssFocusFg", out var ffg) && !string.IsNullOrWhiteSpace(ffg)
                ? ffg
                : "'#17151F'";
            var focusPh = node.Attributes.TryGetValue("ssFocusPh", out var fph) && !string.IsNullOrWhiteSpace(fph)
                ? fph
                : "'#3F3B4D'";
            cascades.Add($"focusForegroundColor: {focusFg}");
            cascades.Add($"focusPlaceholderColor: {focusPh}");
        }
        if (node.Attributes.TryGetValue("ssFadeEnter", out _))
            AppendFadeTriggerActions(node, cascades);
        if (node.Attributes.TryGetValue("ssPopOnTap", out _))
        {
            if (!cascades.Any(c => c.StartsWith("animateOnTap:", StringComparison.Ordinal)))
                cascades.Add("animateOnTap: (Anim sequence: ((#( ) addImmutable: (Anim scaleTo: 2 from: 1 ms: 250)) addImmutable: (Anim scaleTo: 1 from: 2 ms: 250)))");
        }
        if (node.Attributes.TryGetValue("ssAdaptiveBreakpoint", out var abp) &&
            !cascades.Any(c => c.StartsWith("breakpoint:", StringComparison.Ordinal)))
            cascades.Add($"breakpoint: {abp}");
        if (node.Attributes.TryGetValue("ssBackgroundExpr", out var bgExpr) &&
            !string.IsNullOrWhiteSpace(bgExpr))
        {
            cascades.RemoveAll(c => c.StartsWith("backgroundColor:", StringComparison.Ordinal));
            cascades.Add($"backgroundColor: {bgExpr}");
        }
        if (TryExtractFirstNumber(node, "HeightRequest", out var height))
            cascades.Add($"height: {height}");
        else if (TryExtractFirstNumber(node, "MinimumHeightRequest", out var minHeight))
            cascades.Add($"minHeight: {minHeight}");

        var hasOpacity = TryExtractFirstNumber(node, "Opacity", out var opacity);
        if (node.Attributes.TryGetValue("IsVisible", out var vis) &&
            vis.Equals("False", StringComparison.OrdinalIgnoreCase))
        {
            cascades.Add("opacity: 0");
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                node.SourceFile,
                node.Line,
                $"{node.ElementName}.IsVisible",
                "IsVisible=False mapped to opacity: 0 (layout space may still be reserved)."));
        }
        else if (hasOpacity)
        {
            cascades.Add($"opacity: {opacity}");
        }
        else if (ctx is not null && TryEmitBoundOpacity(node, ctx, out var boundOpacity))
        {
            cascades.Add($"opacity: {boundOpacity}");
        }
        else if (TryEmitBoolDataTriggerOpacity(node, out var triggerOpacity))
        {
            cascades.Add($"opacity: {triggerOpacity}");
        }

        if (ctx is not null)
            AppendBoundRotationAndScale(node, ctx, cascades);
        else
            AppendLiteralRotationAndScale(node, cascades);

        if (node.Bindings.TryGetValue("IsVisible", out var visBind) &&
            !string.IsNullOrWhiteSpace(visBind.Path) &&
            visBind.Path != ".")
        {
            var visKey = MauiNaming.ToCamelCase(visBind.Path);
            if (!cascades.Any(c => c.StartsWith("visible:", StringComparison.Ordinal)))
                cascades.Add(IsInverseBoolBinding(visBind)
                    ? $"visible: (((model at: #{visKey}) == true) not)"
                    : $"visible: ((model at: #{visKey}) == true)");
        }
        else if (node.Attributes.TryGetValue("ssVisibleKey", out var stampedVis) &&
                 !cascades.Any(c => c.StartsWith("visible:", StringComparison.Ordinal)))
        {
            cascades.Add($"visible: ((model at: #{stampedVis}) == true)");
        }

        if (node.Bindings.TryGetValue("IsEnabled", out var enBind) &&
            !string.IsNullOrWhiteSpace(enBind.Path) &&
            enBind.Path != "." &&
            !cascades.Any(c => c.StartsWith("enabled:", StringComparison.Ordinal)))
        {
            if (ctx is not null && TryEmitReferencedTextLengthEnabled(enBind, out var lengthEnabled))
                cascades.Add($"enabled: {lengthEnabled}");
            else
                cascades.Add($"enabled: (model at: #{MauiNaming.ToCamelCase(enBind.Path)})");
        }

        if (TryExtractColor(node, "BackgroundColor", out var bg) ||
            TryExtractColor(node, "Background", out bg))
            cascades.Add($"backgroundColor: {bg}");
        else if (node.ElementName.Equals("BoxView", StringComparison.OrdinalIgnoreCase) &&
                 TryExtractColor(node, "Color", out bg))
            cascades.Add($"backgroundColor: {bg}");

        if (TryExtractColor(node, "hoveredBackgroundColor", out var hoverBg) ||
            TryExtractColor(node, "HoveredBackgroundColor", out hoverBg))
            cascades.Add($"hoveredBackgroundColor: {hoverBg}");

        if (node.Attributes.TryGetValue("hoveredScale", out var hoverScale) ||
            node.Attributes.TryGetValue("HoveredScale", out hoverScale))
        {
            if (double.TryParse(hoverScale, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var hs) &&
                Math.Abs(hs - 1.0) > 0.001)
            {
                cascades.Add($"hoveredScale: {hs.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        if (TryExtractColor(node, "pressedBackgroundColor", out var pressedBg) ||
            TryExtractColor(node, "PressedBackgroundColor", out pressedBg))
            cascades.Add($"pressedBackgroundColor: {pressedBg}");

        if (TryExtractFirstNumber(node, "pressedOpacity", out var pressedOpacity) ||
            TryExtractFirstNumber(node, "PressedOpacity", out pressedOpacity))
            cascades.Add($"pressedOpacity: {pressedOpacity}");

        if (node.Attributes.TryGetValue("pressedRotation", out var pressedRot) ||
            node.Attributes.TryGetValue("PressedRotation", out pressedRot))
        {
            if (double.TryParse(pressedRot, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var pr) &&
                Math.Abs(pr) > 0.001)
            {
                cascades.Add($"pressedRotation: {pr.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        if (node.Attributes.TryGetValue("pressAnimationMs", out var pressMsRaw) &&
            int.TryParse(pressMsRaw, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var pressMs) &&
            pressMs > 0)
        {
            cascades.Add($"pressAnimationMs: {pressMs}");
        }

        if (TryMapIdiomAlignment(node, "HorizontalOptions", out var idiomAlign))
            cascades.Add($"alignment: {idiomAlign}");
        else if (TryMapHorizontalAlignment(node, out var align))
            cascades.Add($"alignment: #{align}");
        else if (TryMapFlexAlignSelf(node, out var alignSelf))
            cascades.Add($"alignment: #{alignSelf}");
        if (TryMapVerticalAlignment(node, out var vAlign))
            cascades.Add($"verticalAlignment: #{vAlign}");

        // MAUI AbsoluteLayout.LayoutBounds / LayoutFlags (attached or leaf alias).
        if (TryGetAbsoluteLayoutBounds(node, out var bounds))
            cascades.Add($"layoutBounds: {MauiNaming.EscapeSmalltalkString(bounds)}");
        if (TryGetAbsoluteLayoutFlags(node, out var flags))
            cascades.Add($"layoutFlags: #{flags}");

        AppendGridCellPlacement(node, cascades);
    }

    private static string InjectGridCellPlacement(string widgetExpr, MauiXamlNode node, int indentLevel)
    {
        var place = new List<string>();
        AppendGridCellPlacement(node, place);
        if (place.Count == 0)
            return widgetExpr;
        var pad = new string(' ', (indentLevel + 1) * 4);
        var nl = widgetExpr.IndexOf('\n');
        if (nl < 0)
        {
            var yourself = widgetExpr.LastIndexOf("yourself", StringComparison.Ordinal);
            var chunk = string.Join("; ", place) + "; ";
            return yourself >= 0
                ? widgetExpr[..yourself] + chunk + widgetExpr[yourself..]
                : widgetExpr + " " + chunk.TrimEnd();
        }
        var lines = string.Join("", place.Select(p => $"{pad}{p};\n"));
        return widgetExpr[..nl] + "\n" + lines + widgetExpr[(nl + 1)..];
    }

    private static bool IsGridPlacementCascade(string cascade) =>
        cascade.StartsWith("row:", StringComparison.Ordinal) ||
        cascade.StartsWith("column:", StringComparison.Ordinal) ||
        cascade.StartsWith("rowSpan:", StringComparison.Ordinal) ||
        cascade.StartsWith("columnSpan:", StringComparison.Ordinal);

    private static void AppendGridCellPlacement(MauiXamlNode node, List<string> cascades)
    {
        var rowSpan = Math.Max(1, node.GridRowSpan);
        var colSpan = Math.Max(1, node.GridColumnSpan);
        if (node.GridRow == 0 && node.GridColumn == 0 && rowSpan == 1 && colSpan == 1)
            return;

        cascades.Add($"row: {node.GridRow}");
        cascades.Add($"column: {node.GridColumn}");
        if (rowSpan > 1)
            cascades.Add($"rowSpan: {rowSpan}");
        if (colSpan > 1)
            cascades.Add($"columnSpan: {colSpan}");
    }

    private static bool IsFalseLiteral(string? raw) =>
        (raw ?? "").Trim().Equals("false", StringComparison.OrdinalIgnoreCase);

    private static bool HasSolidBoxFill(MauiXamlNode node)
    {
        // Any Color / Background paint (hex, named, or {StaticResource …}) is a filled box —
        // map to Card, not Spacer (ControlGallery BoxViewDemo Sky rectangle).
        if (node.Attributes.TryGetValue("Color", out var color) &&
            !string.IsNullOrWhiteSpace(color))
            return true;
        if (node.Bindings.TryGetValue("Color", out var colorBind) &&
            !string.IsNullOrWhiteSpace(colorBind.Path))
            return true;
        if (TryExtractColor(node, "Color", out _))
            return true;
        if (TryExtractColor(node, "BackgroundColor", out _) ||
            TryExtractColor(node, "Background", out _))
            return true;
        return false;
    }

    /// <summary>
    /// BindingContext Color="Sienna" seeds HSL/RGB selector keys so Live starts on the MAUI swatch.
    /// </summary>
    private static void ApplyNamedColorSelectorSeeds(MauiPageInfo page, PageEmitContext ctx)
    {
        if (!page.BindingContextAttributes.TryGetValue("Color", out var named) ||
            string.IsNullOrWhiteSpace(named))
            return;
        if (!MauiColorSelectorSupport.TrySeed(named, out var seed))
            return;

        var inv = CultureInfo.InvariantCulture;
        void Set(string key, string value)
        {
            if (!ctx.PropsByKey.TryGetValue(key, out var prop))
                return;
            prop.TalkDSLDefault = value;
            if (page.ViewModel is not null)
            {
                var vmProp = page.ViewModel.Properties.FirstOrDefault(p =>
                    p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (vmProp is not null)
                    vmProp.TalkDSLDefault = value;
            }
        }

        var hasHsl = ctx.PropsByKey.ContainsKey("hue") &&
                     ctx.PropsByKey.ContainsKey("saturation") &&
                     ctx.PropsByKey.ContainsKey("luminosity");
        var hasRgb = ctx.PropsByKey.ContainsKey("red") &&
                     ctx.PropsByKey.ContainsKey("green") &&
                     ctx.PropsByKey.ContainsKey("blue");
        if (!hasHsl && !hasRgb)
            return;

        ctx.EnsureProperty("Color");
        ctx.EnsureProperty("Name");
        Set("color", MauiNaming.EscapeSmalltalkString(seed.Hex));
        Set("name", MauiNaming.EscapeSmalltalkString(seed.Name));
        if (hasHsl)
        {
            Set("hue", seed.Hue.ToString("G9", inv));
            Set("saturation", seed.Saturation.ToString("G9", inv));
            Set("luminosity", seed.Luminosity.ToString("G9", inv));
        }
        if (hasRgb)
        {
            Set("red", seed.Red.ToString("G9", inv));
            Set("green", seed.Green.ToString("G9", inv));
            Set("blue", seed.Blue.ToString("G9", inv));
        }
    }

    private static bool TryBuildNamedColorSelectorSetter(PageEmitContext ctx, string key, out string body)
    {
        body = "";
        var hasHsl = ctx.PropsByKey.ContainsKey("hue") &&
                     ctx.PropsByKey.ContainsKey("saturation") &&
                     ctx.PropsByKey.ContainsKey("luminosity") &&
                     ctx.PropsByKey.ContainsKey("color");
        var hasRgb = ctx.PropsByKey.ContainsKey("red") &&
                     ctx.PropsByKey.ContainsKey("green") &&
                     ctx.PropsByKey.ContainsKey("blue") &&
                     ctx.PropsByKey.ContainsKey("color");

        if (hasHsl && key is "hue" or "saturation" or "luminosity")
        {
            var hue = key == "hue" ? "(msg at: #value)" : "(model at: #hue)";
            var sat = key == "saturation" ? "(msg at: #value)" : "(model at: #saturation)";
            var lum = key == "luminosity" ? "(msg at: #value)" : "(model at: #luminosity)";
            body =
                "| next color |\n" +
                $"color := ('' hexFromHsl: {hue} saturation: {sat} luminosity: {lum}).\n" +
                "next := model at: #hue putImmutable: (color hslHue).\n" +
                "next := next at: #saturation putImmutable: (color hslSaturation).\n" +
                "next := next at: #luminosity putImmutable: (color hslLuminosity).\n" +
                "next := next at: #color putImmutable: color.\n" +
                (ctx.PropsByKey.ContainsKey("name")
                    ? "next at: #name putImmutable: (color nearestColorName)"
                    : "next");
            return true;
        }

        if (hasRgb && key is "red" or "green" or "blue")
        {
            var red = key == "red" ? "(msg at: #value)" : "(model at: #red)";
            var green = key == "green" ? "(msg at: #value)" : "(model at: #green)";
            var blue = key == "blue" ? "(msg at: #value)" : "(model at: #blue)";
            body =
                "| next color |\n" +
                $"color := ('' hexFromRgb: {red} green: {green} blue: {blue}).\n" +
                "next := model at: #red putImmutable: (color rgbRed).\n" +
                "next := next at: #green putImmutable: (color rgbGreen).\n" +
                "next := next at: #blue putImmutable: (color rgbBlue).\n" +
                "next := next at: #color putImmutable: color.\n" +
                (ctx.PropsByKey.ContainsKey("name")
                    ? "next at: #name putImmutable: (color nearestColorName)"
                    : "next");
            return true;
        }

        return false;
    }

    private static bool IsZeroSizeBox(MauiXamlNode node)
    {
        if (TryExtractFirstNumber(node, "HeightRequest", out var hText) &&
            double.TryParse(hText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var h) &&
            h <= 0)
            return true;
        if (TryExtractFirstNumber(node, "WidthRequest", out var wText) &&
            double.TryParse(wText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var w) &&
            w <= 0)
            return true;
        return false;
    }

    private static bool TryMapFlexAlignSelf(MauiXamlNode node, out string align)
    {
        align = "";
        foreach (var key in new[] { "FlexLayout.AlignSelf", "AlignSelf", "Flex.AlignSelf" })
        {
            if (!node.Attributes.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
                continue;
            align = raw.Trim().ToLowerInvariant() switch
            {
                "center" => "center",
                "start" or "flexstart" => "start",
                "end" or "flexend" => "end",
                "stretch" => "stretch",
                _ => ""
            };
            return align.Length > 0;
        }

        return false;
    }

    private static bool TryGetAbsoluteLayoutBounds(MauiXamlNode node, out string bounds)
    {
        bounds = "";
        foreach (var key in new[]
                 {
                     "AbsoluteLayout.LayoutBounds", "LayoutBounds", "layoutBounds"
                 })
        {
            if (node.Attributes.TryGetValue(key, out var raw) && !string.IsNullOrWhiteSpace(raw))
            {
                bounds = raw.Trim();
                return true;
            }
        }

        return false;
    }

    private static bool TryGetAbsoluteLayoutFlags(MauiXamlNode node, out string flagsCamel)
    {
        flagsCamel = "";
        foreach (var key in new[]
                 {
                     "AbsoluteLayout.LayoutFlags", "LayoutFlags", "layoutFlags"
                 })
        {
            if (!node.Attributes.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
                continue;
            var t = raw.Trim();
            if (t.Contains("PositionProportional", StringComparison.OrdinalIgnoreCase))
            {
                flagsCamel = "positionProportional";
                return true;
            }

            flagsCamel = MauiNaming.ToCamelCase(t.Replace("|", "", StringComparison.Ordinal).Trim());
            return flagsCamel.Length > 0;
        }

        return false;
    }

    private static void AppendFontAttributes(MauiXamlNode node, List<string> cascades)
    {
        if (!node.Attributes.TryGetValue("FontAttributes", out var fa)) return;
        if (fa.Contains("Bold", StringComparison.OrdinalIgnoreCase))
        {
            var family = node.Attributes.TryGetValue("FontFamily", out var ff) ? ff.Trim() : "";
            if (family.Length == 0 || family.Equals("InterRegular", StringComparison.OrdinalIgnoreCase))
            {
                node.Attributes["FontFamily"] = "InterBold";
                if (!cascades.Any(c => c.StartsWith("fontFamily:", StringComparison.Ordinal)))
                    cascades.Add("fontFamily: 'InterBold'");
            }
            else
                cascades.Add("bold");
        }
        if (fa.Contains("Italic", StringComparison.OrdinalIgnoreCase)) cascades.Add("italic");
    }

    /// <summary>
    /// MAUI FontFamily + CharacterSpacing (1/100 em) for Label, Button, and Entry styles.
    /// </summary>
    private static void AppendTypography(MauiXamlNode node, List<string> cascades)
    {
        if (node.Attributes.TryGetValue("FontFamily", out var family) &&
            !string.IsNullOrWhiteSpace(family) &&
            !cascades.Any(c => c.StartsWith("fontFamily:", StringComparison.Ordinal)))
            cascades.Add($"fontFamily: {MauiNaming.EscapeSmalltalkString(family.Trim())}");
        if (TryExtractFirstNumber(node, "CharacterSpacing", out var tracking))
            cascades.Add($"characterSpacing: {tracking}");
    }

    private static (string Start, string End) DateRangePropertyNames(PageEmitContext ctx)
    {
        foreach (var (start, end) in new[]
                 {
                     ("From", "Until"), ("From", "To"), ("CheckIn", "CheckOut"),
                     ("StartDate", "EndDate"), ("Start", "End"),
                 })
        {
            if (ctx.PropsByKey.ContainsKey(MauiNaming.ToCamelCase(start)) &&
                ctx.PropsByKey.ContainsKey(MauiNaming.ToCamelCase(end)))
                return (start, end);
        }
        return ("RangeStart", "RangeEnd");
    }

    private static void AppendHoistedEvents(
        MauiXamlNode node,
        List<string> cascades,
        PageEmitContext ctx,
        string prefer)
    {
        foreach (var kv in node.HoistedEventCommands)
        {
            var evt = kv.Key;
            var msg = kv.Value;
            if (cascades.Any(c => c.StartsWith(evt + ":", StringComparison.Ordinal)))
                continue;
            // Prefer filters alternate event names (e.g. skip onChange when onTap wins),
            // but keep companion gestures like onLongPress alongside onTap.
            if (!string.IsNullOrEmpty(prefer) &&
                evt != prefer &&
                !IsCompanionHoistedEvent(prefer, evt) &&
                node.HoistedEventCommands.ContainsKey(prefer))
                continue;
            cascades.Add(evt == "onSelect"
                ? $"{evt}: [ :item | dispatch value: #{{ #type -> #{msg}. #value -> item asString }} ]"
                : evt is "onChange"
                    ? $"{evt}: [ :val | dispatch value: #{{ #type -> #{msg}. #value -> val }} ]"
                    : evt is "onTap" or "onLongPress" &&
                      node.Bindings.TryGetValue("CommandParameter", out var tapParam) &&
                      tapParam.Path is "." or ""
                        ? $"{evt}: [ dispatch value: #{{ #type -> #{msg}. #value -> item }} ]"
                    : evt is "onSubmit" or "onFocus" or "onTap" or "onLongPress"
                        ? $"{evt}: [ dispatch value: #{msg} ]"
                        : $"{evt}: [ dispatch value: #{msg} ]");
        }
    }

    private static bool IsCompanionHoistedEvent(string preferred, string other)
        => preferred.Equals("onTap", StringComparison.OrdinalIgnoreCase) &&
           other.Equals("onLongPress", StringComparison.OrdinalIgnoreCase);

    private static void AppendHoistedAnimations(MauiXamlNode node, List<string> cascades)
    {
        if (!string.IsNullOrWhiteSpace(node.AnimationKey) &&
            !cascades.Any(c => c.StartsWith("animationKey:", StringComparison.Ordinal)))
            cascades.Add($"animationKey: #{node.AnimationKey}");

        foreach (var kv in node.HoistedAnimations)
        {
            var prop = kv.Key;
            if (cascades.Any(c => c.StartsWith(prop + ":", StringComparison.Ordinal)))
                continue;
            var dict = kv.Value.ToSmalltalkDict();
            if (prop.Equals("animateOnTap", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(node.AnimateOnTapGateKey))
            {
                cascades.Add(
                    $"{prop}: (((model at: #{node.AnimateOnTapGateKey}) == true) ifTrue: [ {dict} ] ifFalse: [ nil ])");
            }
            else
            {
                cascades.Add($"{prop}: {dict}");
            }
        }
    }

    private static bool TryMapAlignment(MauiXamlNode node, out string align)
        => TryMapHorizontalAlignment(node, out align);

    /// <summary>
    /// HorizontalOptions / HorizontalTextAlignment → <c>alignment:</c>.
    /// VerticalOptions is not a horizontal pack; that became centered Welcome text on Android.
    /// </summary>
    private static bool TryMapHorizontalAlignment(MauiXamlNode node, out string align)
    {
        align = "start";
        string? raw = null;
        if (node.Attributes.TryGetValue("HorizontalOptions", out var ho))
            raw = ho;
        else if (node.Attributes.TryGetValue("HorizontalTextAlignment", out var hta))
            raw = hta;
        if (raw is null) return false;
        align = NormalizeMauiAlign(raw);
        return true;
    }

    /// <summary>
    /// <c>{OnIdiom Desktop='Center', Phone='FillAndExpand'}</c> → a <c>'' currentIdiom</c> choice,
    /// so a phone stretches the control while desktop keeps it centred.
    /// </summary>
    private static bool TryMapIdiomAlignment(MauiXamlNode node, string attr, out string expr)
    {
        expr = "";
        if (!node.Attributes.TryGetValue(attr, out var raw) || !OnIdiomResolver.IsOnIdiom(raw) ||
            !OnIdiomResolver.TryResolve(raw, isPhone: true, out var phone) ||
            !OnIdiomResolver.TryResolve(raw, isPhone: false, out var desktop))
            return false;
        var p = NormalizeMauiAlign(phone);
        var d = NormalizeMauiAlign(desktop);
        expr = p == d ? $"#{d}" : $"((('' currentIdiom) = 'phone') ifTrue: [ #{p} ] ifFalse: [ #{d} ])";
        return true;
    }

    private static bool TryMapVerticalAlignment(MauiXamlNode node, out string align)
    {
        align = "start";
        string? raw = null;
        if (node.Attributes.TryGetValue("VerticalOptions", out var vo))
            raw = vo;
        else if (node.Attributes.TryGetValue("VerticalTextAlignment", out var vta))
            raw = vta;
        if (raw is null) return false;
        align = NormalizeMauiAlign(raw);
        return true;
    }

    private static string NormalizeMauiAlign(string raw)
        => raw.Trim().ToLowerInvariant() switch
        {
            "start" or "left" or "top" or "leading" => "start",
            "center" => "center",
            "end" or "right" or "bottom" or "trailing" => "end",
            "fill" or "fillandexpand" or "stretch" => "stretch",
            _ when raw.Contains("Center", StringComparison.OrdinalIgnoreCase) => "center",
            _ when raw.Contains("End", StringComparison.OrdinalIgnoreCase) => "end",
            _ when raw.Contains("Fill", StringComparison.OrdinalIgnoreCase) => "stretch",
            _ => "start"
        };

    /// <summary>
    /// Compose remaining high-frequency MAUI controls that lack a 1:1 TalkDSL widget
    /// (RatingView, MediaElement, Expander, Ellipse, lazy views).
    /// </summary>
    private static bool TryEmitDeclarativeStandIn(
        string el,
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        out string expression)
    {
        expression = "";
        string? expr = el switch
        {
            "RatingView" =>
                "Label new text: '★★★★☆'; alignment: #center; fontSize: 18; color: '#F9A825'; yourself",
            "MediaElement" =>
                "Card new height: 160; cornerRadius: 8; backgroundColor: '#1C1C1E'; padding: 12; add: (Label new text: 'Media'; alignment: #center; color: '#FFFFFF'; yourself); yourself",
            "Expander" =>
                "VerticalStack new spacing: 4; add: (Button new text: 'Expand'; yourself); yourself",
            "Ellipse" => EmitEllipseStandIn(node),
            "Line" => EmitLineStandIn(node),
            "Polygon" => EmitPolygonStandIn(node),
            "Polyline" => EmitPolylineStandIn(node),
            "GraphicsView" => EmitGraphicsViewClock(node),
            "MyView" or "MyViewLazyView" or "CustomLazyView" =>
                "Card new padding: 8; add: (Label new text: 'View'; yourself); yourself",
            // SkiaSharp SKCanvasView paints detection boxes over the camera; keep a clear overlay.
            "SKCanvasView" =>
                "Card new padding: 0; borderThickness: 0; backgroundColor: #transparent; yourself",
            _ => null
        };

        if (el.Equals("NullableBoolComponentWithLabel", StringComparison.OrdinalIgnoreCase))
        {
            expression = EmitNullableBoolComponentWithLabel(node, ctx);
            ctx.WidgetsMapped++;
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                node.SourceFile,
                node.Line,
                el,
                "MAUI <NullableBoolComponentWithLabel> → Label with visible: from IsString* converter.",
                "Declarative visible: + Label; no custom host widget."));
            return true;
        }

        if (expr is null)
            return false;

        ctx.WidgetsMapped++;
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            el,
            $"MAUI <{el}> composed as declarative TalkDSL stand-in (no first-class host widget yet).",
            "Prefer widget props / MVU; optional later: first-class host widget."));
        expression = expr;
        return true;
    }

    /// <summary>
    /// Sample <c>NullableBoolComponentWithLabel</c>: caption Label shown only while converter is true.
    /// </summary>
    private static string EmitNullableBoolComponentWithLabel(MauiXamlNode node, PageEmitContext ctx)
    {
        var caption =
            "The converter's result can also be bound to a nullable bool (bool?). This label shows only while the result is true.";
        if (node.Attributes.TryGetValue("Text", out var textAttr) && !string.IsNullOrWhiteSpace(textAttr))
            caption = textAttr;

        var visibleExpr = "false";
        if (node.Bindings.TryGetValue("NullableIsVisible", out var visBind) &&
            TryBuildIsStringNullnessBoolExpr(visBind, ctx, out var boolExpr))
            visibleExpr = boolExpr;
        else if (node.Attributes.TryGetValue("NullableIsVisible", out var rawVis) &&
                 MauiXamlParser.TryParseBinding(rawVis, out var parsed) &&
                 TryBuildIsStringNullnessBoolExpr(parsed, ctx, out boolExpr))
            visibleExpr = boolExpr;

        return
            $"Label new text: {MauiNaming.EscapeSmalltalkString(caption)}; " +
            $"visible: ({visibleExpr}); color: '#888888'; yourself";
    }

    private static void EnsureBugBoardModel(PageEmitContext ctx)
    {
        ctx.HasBugBoard = true;
        var flagged = ctx.EnsureProperty("FlaggedTileCount");
        flagged.TalkDSLDefault = "0";
        var bugs = ctx.EnsureProperty("BugCount");
        bugs.TalkDSLDefault = "10";
        var time = ctx.EnsureProperty("TimeText");
        if (string.IsNullOrWhiteSpace(time.TalkDSLDefault) || time.TalkDSLDefault == "''")
            time.TalkDSLDefault = "'0:00'";
        var gen = ctx.EnsureProperty("BoardGeneration");
        gen.TalkDSLDefault = "0";
        var ribbon = ctx.EnsureProperty("GameRibbon");
        ribbon.TalkDSLDefault = "''";
        var showPlay = ctx.EnsureProperty("ShowPlayAgain", isBoolean: true);
        showPlay.TalkDSLDefault = "false";
        var playing = ctx.EnsureProperty("IsGameInProgress", isBoolean: true);
        playing.TalkDSLDefault = "false";
    }

    private static void EmitBugBoardUpdateBranches(StringBuilder sb, HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("boardFlagged"))
        {
            sb.AppendLine("        #boardFlagged -> [");
            sb.AppendLine("            model at: #flaggedTileCount putImmutable: (msg at: #value)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("boardStarted"))
        {
            sb.AppendLine("        #boardStarted -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #isGameInProgress putImmutable: true.");
            sb.AppendLine("            next := next at: #gameRibbon putImmutable: ''.");
            sb.AppendLine("            next := next at: #showPlayAgain putImmutable: false.");
            sb.AppendLine("            next withCmd: (Cmd delay: 1000 key: #bugTimer msg: #{ #type -> #sampleMsg. #msg -> #boardTick })");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("boardTick"))
        {
            sb.AppendLine("        #boardTick -> [");
            sb.AppendLine("            | next sec |");
            sb.AppendLine("            ((model at: #isGameInProgress) == true) ifFalse: [ ^ model ].");
            sb.AppendLine("            sec := ((model at: #timeText) asString bugTimerNextSecond).");
            sb.AppendLine("            next := model at: #timeText putImmutable: sec.");
            sb.AppendLine("            next withCmd: (Cmd delay: 1000 key: #bugTimer msg: #{ #type -> #sampleMsg. #msg -> #boardTick })");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("boardEnded"))
        {
            // MAUI DisplayWonAnimation / DisplayLostAnimation then DisplayPlayAgainButton.
            sb.AppendLine("        #boardEnded -> [");
            sb.AppendLine("            | next won |");
            sb.AppendLine("            won := (msg at: #value) == true.");
            sb.AppendLine("            next := model at: #isGameInProgress putImmutable: false.");
            sb.AppendLine("            next := next at: #gameRibbon putImmutable: (won ifTrue: [ 'congrats' ] ifFalse: [ 'consolation' ]).");
            sb.AppendLine("            next := next at: #showPlayAgain putImmutable: false.");
            sb.AppendLine("            won ifTrue: [");
            sb.AppendLine("                ^ next withCmd: (Cmd batch: #(");
            sb.AppendLine("                    (Cmd animate: #congratsRibbon)");
            sb.AppendLine("                    (Cmd delay: 1200 key: #bugEndPlay msg: #{ #type -> #sampleMsg. #msg -> #boardEndShowPlay })");
            sb.AppendLine("                ))");
            sb.AppendLine("            ].");
            sb.AppendLine("            next withCmd: (Cmd batch: #(");
            sb.AppendLine("                (Cmd animate: #consolationRibbon)");
            sb.AppendLine("                (Cmd delay: 5000 key: #bugEndPlay msg: #{ #type -> #sampleMsg. #msg -> #boardEndShowPlay })");
            sb.AppendLine("            ))");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("boardEndShowPlay"))
        {
            sb.AppendLine("        #boardEndShowPlay -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #showPlayAgain putImmutable: true.");
            sb.AppendLine("            next withCmd: (Cmd animate: #playAgainBtn)");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("playAgainButtonClicked"))
        {
            sb.AppendLine("        #playAgainButtonClicked -> [");
            sb.AppendLine("            | next gen |");
            sb.AppendLine("            gen := ((model at: #boardGeneration) asString asInteger) + 1.");
            sb.AppendLine("            next := model at: #boardGeneration putImmutable: gen.");
            sb.AppendLine("            next := next at: #flaggedTileCount putImmutable: 0.");
            sb.AppendLine("            next := next at: #timeText putImmutable: '0:00'.");
            sb.AppendLine("            next := next at: #gameRibbon putImmutable: ''.");
            sb.AppendLine("            next := next at: #showPlayAgain putImmutable: false.");
            sb.AppendLine("            next at: #isGameInProgress putImmutable: false");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("sampleMsg"))
        {
            sb.AppendLine("        #sampleMsg -> [");
            sb.AppendLine("            self update: (msg at: #msg) model: model");
            sb.AppendLine("        ].");
        }
    }

    private static string EmitBugBoard(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        EnsureBugBoardModel(ctx);
        ctx.WidgetsMapped++;
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "BugBoard",
            "MAUI BugSweeper <Board> → TalkDSL BugBoard host (9×9, 10 bugs).",
            "Tap = flag; double-tap = expose. boardGeneration: resets on Play again."));

        return
            "BugBoard new\n" +
            "                rows: 9;\n" +
            "                cols: 9;\n" +
            "                bugs: 10;\n" +
            "                boardKey: #board;\n" +
            "                boardGeneration: (model at: #boardGeneration);\n" +
            "                height: 360;\n" +
            "                onFlagged: [ :n | dispatch value: #{ #type -> #boardFlagged. #value -> n } ];\n" +
            "                onStarted: [ dispatch value: #boardStarted ];\n" +
            "                onEnded: [ :won | dispatch value: #{ #type -> #boardEnded. #value -> won } ];\n" +
            "                yourself";
    }

    private static bool TreeContainsGameOfLifeAbsoluteLayout(MauiXamlNode? node)
    {
        if (node is null) return false;
        if (node.ElementName.Equals("AbsoluteLayout", StringComparison.OrdinalIgnoreCase) &&
            IsGameOfLifeAbsoluteLayout(node, ctx: null!))
            return true;
        foreach (var child in node.Children)
        {
            if (TreeContainsGameOfLifeAbsoluteLayout(child))
                return true;
        }
        return false;
    }

    private static bool IsGameOfLifeAbsoluteLayout(MauiXamlNode node, PageEmitContext? ctx)
    {
        _ = ctx;
        var path = node.SourceFile ?? "";
        if (path.Contains("GameOfLife", StringComparison.OrdinalIgnoreCase))
            return true;
        // MauiXamlParser stores x:Name as Attributes["Name"].
        if ((node.Attributes.TryGetValue("Name", out var name) ||
             node.Attributes.TryGetValue("x:Name", out name)) &&
            name.Equals("absoluteLayout", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static void EnsureLifeBoardModel(PageEmitContext ctx)
    {
        ctx.HasLifeBoard = true;
        var gen = ctx.EnsureProperty("BoardGeneration");
        gen.TalkDSLDefault = "0";
        var running = ctx.EnsureProperty("IsRunning", isBoolean: true);
        running.TalkDSLDefault = "false";
        var runLabel = ctx.EnsureProperty("RunLabel");
        if (string.IsNullOrWhiteSpace(runLabel.TalkDSLDefault) || runLabel.TalkDSLDefault == "''")
            runLabel.TalkDSLDefault = "'Run!'";
        var about = ctx.EnsureProperty("IsAboutOpen", isBoolean: true);
        about.TalkDSLDefault = "false";
    }

    private static bool IsLifeBoardOwnedMessage(string symbol) =>
        symbol.Equals("runButtonClicked", StringComparison.OrdinalIgnoreCase) ||
        symbol.Equals("clearButtonClicked", StringComparison.OrdinalIgnoreCase) ||
        symbol.Equals("aboutButtonClicked", StringComparison.OrdinalIgnoreCase) ||
        symbol.Equals("lifeStopped", StringComparison.OrdinalIgnoreCase) ||
        symbol.Equals("closeAbout", StringComparison.OrdinalIgnoreCase) ||
        symbol.Equals("closeButtonClicked", StringComparison.OrdinalIgnoreCase);

    private static void EmitLifeBoardUpdateBranches(StringBuilder sb, HashSet<string> emittedBranches)
    {
        if (emittedBranches.Add("runButtonClicked"))
        {
            sb.AppendLine("        #runButtonClicked -> [");
            sb.AppendLine("            | running next |");
            sb.AppendLine("            running := (model at: #isRunning) == true.");
            sb.AppendLine("            running ifTrue: [");
            sb.AppendLine("                next := model at: #isRunning putImmutable: false.");
            sb.AppendLine("                ^ next at: #runLabel putImmutable: 'Run!'");
            sb.AppendLine("            ].");
            sb.AppendLine("            next := model at: #isRunning putImmutable: true.");
            sb.AppendLine("            next at: #runLabel putImmutable: 'Pause'");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("lifeStopped"))
        {
            sb.AppendLine("        #lifeStopped -> [");
            sb.AppendLine("            | next |");
            sb.AppendLine("            next := model at: #isRunning putImmutable: false.");
            sb.AppendLine("            next at: #runLabel putImmutable: 'Run!'");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("clearButtonClicked"))
        {
            sb.AppendLine("        #clearButtonClicked -> [");
            sb.AppendLine("            | next gen |");
            sb.AppendLine("            gen := ((model at: #boardGeneration) asString asInteger) + 1.");
            sb.AppendLine("            next := model at: #boardGeneration putImmutable: gen.");
            sb.AppendLine("            next := next at: #isRunning putImmutable: false.");
            sb.AppendLine("            next at: #runLabel putImmutable: 'Run!'");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("aboutButtonClicked"))
        {
            sb.AppendLine("        #aboutButtonClicked -> [");
            sb.AppendLine("            model at: #isAboutOpen putImmutable: true");
            sb.AppendLine("        ].");
        }

        if (emittedBranches.Add("closeAbout"))
        {
            sb.AppendLine("        #closeAbout -> [");
            sb.AppendLine("            model at: #isAboutOpen putImmutable: false");
            sb.AppendLine("        ].");
        }
    }

    private static string EmitLifeBoard(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        EnsureLifeBoardModel(ctx);
        ctx.WidgetsMapped++;
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "LifeBoard",
            "MAUI Game of Life <AbsoluteLayout> → TalkDSL LifeBoard host (Conway plate).",
            "Tap toggles cells; isRunning: advances generations; boardGeneration: clears."));

        return
            "LifeBoard new\n" +
            "                boardKey: #life;\n" +
            "                boardGeneration: (model at: #boardGeneration);\n" +
            "                isRunning: ((model at: #isRunning) == true);\n" +
            "                tickMs: 250;\n" +
            "                liveColor: '{AppThemeBinding Light=#1F8A4C, Dark=#6CF5A6}';\n" +
            "                deadColor: '{AppThemeBinding Light=#E9F1DF, Dark=#13332D}';\n" +
            "                onStopped: [ dispatch value: #lifeStopped ];\n" +
            "                yourself";
    }

    /// <summary>
    /// MAUI <c>FlexLayout</c> with <c>Wrap</c> → <c>WrapStack</c>.
    /// Children with <c>FlexLayout.Basis="100%"</c> become full-width section breaks
    /// (VerticalStack of WrapStack segments + headers) so Easings "Custom easings" wraps correctly.
    /// </summary>
    private static string EmitFlexLayout(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var expr = EmitFlexLayoutChildren(node, ctx, diagnostics, indentLevel);
        if (node.Attributes.TryGetValue("Margin", out var margin) && !string.IsNullOrWhiteSpace(margin))
        {
            if (!OnIdiomResolver.IsOnIdiom(margin))
                expr = InjectCascadeAfterNew(expr, $"margin: {MauiNaming.EscapeSmalltalkString(margin)}");
            else if (OnIdiomResolver.TryStringIntentExpression(margin, out var idiomMargin))
                expr = InjectCascadeAfterNew(expr, $"margin: {idiomMargin}");
        }
        return expr;
    }

    private static string EmitFlexLayoutChildren(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        ctx.WidgetsMapped++;
        var wrap = node.Attributes.TryGetValue("Wrap", out var wrapAttr) &&
                   wrapAttr.Equals("Wrap", StringComparison.OrdinalIgnoreCase);
        // RefreshView demo: BindableLayout Items → WrapStack of refreshItemCard: (not empty Wrap).
        if (ctx.HasRefreshViewDemo &&
            wrap &&
            (node.Bindings.ContainsKey("ItemsSource") || node.HasItemTemplate))
            return "self refreshItemsWrap: model";
        var isColumn = node.Attributes.TryGetValue("Direction", out var dirAttr) &&
                       dirAttr.Equals("Column", StringComparison.OrdinalIgnoreCase);
        // Direction=Column → VerticalStack; Wrap → WrapStack; else row HorizontalStack.
        var stackKind = wrap ? "WrapStack" : (isColumn ? "VerticalStack" : "HorizontalStack");
        var pad = new string(' ', indentLevel * 4);

        var visibleChildren = node.Children
            .Where(c => !IsAttachmentElementName(c.ElementName))
            .ToList();

        // Partition on Basis=100% section headers (full-row flex breaks).
        var segments = new List<(MauiXamlNode? Break, List<MauiXamlNode> Items)>();
        List<MauiXamlNode>? current = null;
        foreach (var child in visibleChildren)
        {
            if (IsFlexBasisFullWidth(child))
            {
                if (current is { Count: > 0 })
                    segments.Add((null, current));
                current = new List<MauiXamlNode>();
                segments.Add((child, new List<MauiXamlNode>()));
            }
            else
            {
                current ??= new List<MauiXamlNode>();
                current.Add(child);
            }
        }

        if (current is { Count: > 0 })
            segments.Add((null, current));

        // No section breaks → single stack (possibly Column with Order/Grow).
        if (segments.Count <= 1 && segments.All(s => s.Break is null))
        {
            var items = segments.Count == 1 ? segments[0].Items : visibleChildren;
            if (isColumn && items.Any(c => FlexGrow(c) > 0 && !IsFlexGrowSpacer(c)))
                return EmitFlexColumnWithGrowWeights(items, ctx, diagnostics, indentLevel);
            if (isColumn)
                return EmitFlexColumnWithOrderAndGrow(items, ctx, diagnostics, indentLevel);
            var rowExpr = EmitStackWithChildren(stackKind, items, ctx, diagnostics, indentLevel, spacing: 8);
            if (!wrap && node.Attributes.TryGetValue("JustifyContent", out var justify))
            {
                var justifyAlign = justify.Trim().ToLowerInvariant() switch
                {
                    "center" => "center",
                    "end" or "flex-end" => "end",
                    _ => null
                };
                if (justifyAlign is not null)
                    rowExpr = InjectCascadeAfterNew(rowExpr, $"alignment: #{justifyAlign}");
            }
            // Row cross axis: AlignItems End pins the row to the bottom of its cell (sign-up footer).
            if (!wrap && !isColumn && TryFlexRowAlignItems(node, out var rowVAlign))
                rowExpr = InjectCascadeAfterNew(rowExpr, $"verticalAlignment: {rowVAlign}");
            return rowExpr;
        }

        // Section breaks → VerticalStack of headers + wrap rows.
        var sb = new StringBuilder();
        sb.AppendLine("VerticalStack new");
        sb.AppendLine($"{pad}spacing: 8;");
        foreach (var (brk, items) in segments)
        {
            if (brk is not null)
            {
                var breakExpr = EmitWidgetExpression(brk, ctx, diagnostics, indentLevel + 1);
                sb.AppendLine($"{pad}add: ({breakExpr});");
            }

            if (items.Count == 0)
                continue;

            var row = EmitStackWithChildren(stackKind, items, ctx, diagnostics, indentLevel + 1, spacing: 8);
            sb.AppendLine($"{pad}add: ({row});");
        }

        sb.Append($"{pad}yourself");
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "FlexLayout",
            "Emitted FlexLayout Wrap as WrapStack with Basis=100% section breaks.",
            "MAUI FlexLayout.Wrap + FlexLayout.Basis → TalkDSL WrapStack / VerticalStack."));
        return sb.ToString();
    }

    /// <summary>
    /// MAUI <c>FlexLayout Direction="Column"</c> with <c>Order</c> / <c>Grow</c>
    /// (ControlGallery monkey cards: image Order=-1 on top, Grow spacer + Button at bottom).
    /// </summary>
    private static string EmitFlexColumnWithOrderAndGrow(
        List<MauiXamlNode> children,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', indentLevel * 4);
        var ordered = children
            .Select((c, i) => (Node: c, Index: i, Order: GetFlexOrder(c)))
            .OrderBy(x => x.Order)
            .ThenBy(x => x.Index)
            .Select(x => x.Node)
            .ToList();

        // Grow spacer + trailing Button → DockPanel (button docked bottom, content fills).
        MauiXamlNode? growSpacer = null;
        MauiXamlNode? bottomButton = null;
        for (var i = ordered.Count - 1; i >= 0; i--)
        {
            var c = ordered[i];
            if (bottomButton is null &&
                c.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase))
            {
                bottomButton = c;
                continue;
            }

            if (growSpacer is null && IsFlexGrowSpacer(c))
            {
                growSpacer = c;
                break;
            }
        }

        if (bottomButton is not null && growSpacer is not null)
        {
            var content = ordered
                .Where(c => !ReferenceEquals(c, bottomButton) && !ReferenceEquals(c, growSpacer))
                .ToList();
            var sb = new StringBuilder();
            sb.AppendLine("DockPanel new");
            sb.AppendLine($"{pad}fillHeight;");
            var btnExpr = EmitWidgetExpression(bottomButton, ctx, diagnostics, indentLevel + 1);
            // Inject dock: #bottom after "Button new".
            btnExpr = InjectCascadeAfterNew(btnExpr, "dock: #bottom");
            sb.AppendLine($"{pad}add: ({btnExpr});");
            var body = EmitStackWithChildren("VerticalStack", content, ctx, diagnostics, indentLevel + 1, spacing: 0);
            sb.AppendLine($"{pad}add: ({body});");
            sb.Append($"{pad}yourself");
            diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                bottomButton.SourceFile,
                bottomButton.Line,
                "FlexLayout",
                "Emitted FlexLayout Direction=Column with Grow + Button as DockPanel.",
                "MAUI FlexLayout.Order / Grow → image-first VerticalStack + docked Learn more."));
            return sb.ToString();
        }

        return EmitStackWithChildren("VerticalStack", ordered, ctx, diagnostics, indentLevel, spacing: 0);
    }

    private static bool IsBottomOrCenterFlexRow(MauiXamlNode node)
        => node.ElementName.Equals("FlexLayout", StringComparison.OrdinalIgnoreCase) &&
           !(node.Attributes.TryGetValue("Direction", out var dir) && dir.StartsWith("Column", StringComparison.OrdinalIgnoreCase)) &&
           !(node.Attributes.TryGetValue("Wrap", out var wrap) && wrap.Equals("Wrap", StringComparison.OrdinalIgnoreCase)) &&
           TryFlexRowAlignItems(node, out _);

    private static bool TryFlexRowAlignItems(MauiXamlNode node, out string expr)
    {
        expr = "";
        if (!node.Attributes.TryGetValue("FlexLayout.AlignItems", out var raw) &&
            !node.Attributes.TryGetValue("AlignItems", out raw))
            return false;
        static string? Map(string v) => v.Trim().ToLowerInvariant() switch
        {
            "end" or "flex-end" => "end",
            "center" => "center",
            _ => null
        };
        if (OnIdiomResolver.IsOnIdiom(raw))
        {
            if (!OnIdiomResolver.TryResolve(raw, isPhone: true, out var phone) ||
                !OnIdiomResolver.TryResolve(raw, isPhone: false, out var desktop))
                return false;
            var p = Map(phone) ?? "start";
            var d = Map(desktop) ?? "start";
            if (p == "start" && d == "start") return false;
            expr = p == d ? $"#{d}" : $"((('' currentIdiom) = 'phone') ifTrue: [ #{p} ] ifFalse: [ #{d} ])";
            return true;
        }
        var align = Map(raw);
        if (align is null) return false;
        expr = $"#{align}";
        return true;
    }

    private static int GetFlexOrder(MauiXamlNode node)
    {
        foreach (var key in new[] { "FlexLayout.Order", "Order", "Flex.Order" })
        {
            if (node.Attributes.TryGetValue(key, out var raw) &&
                int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var order))
                return order;
        }

        return 0;
    }

    /// <summary>
    /// <c>&lt;DataTrigger Binding="{Binding IsEnabled}" Value="False"&gt;&lt;Setter Property="Opacity" Value="0.5"/&gt;</c>
    /// → <c>(((model at: #isEnabled) == true) ifTrue: [ 1 ] ifFalse: [ 0.5 ])</c>.
    /// </summary>
    private static bool TryEmitBoolDataTriggerOpacity(MauiXamlNode node, out string expr)
    {
        expr = "";
        if (string.IsNullOrWhiteSpace(node.DataTriggerBoolModelKey) ||
            !node.VisualStateSetters.TryGetValue("Triggered", out var setters) ||
            !setters.TryGetValue("Opacity", out var raw) ||
            !double.TryParse(raw.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var triggered))
            return false;
        var lit = triggered.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var key = node.DataTriggerBoolModelKey;
        expr = node.DataTriggerBoolExpected
            ? $"(((model at: #{key}) == true) ifTrue: [ {lit} ] ifFalse: [ 1 ])"
            : $"(((model at: #{key}) == true) ifTrue: [ 1 ] ifFalse: [ {lit} ])";
        return true;
    }

    /// <summary>Boolean-negating converters (InverseBoolConverter, InvertedBoolConverter, NegateBooleanConverter).</summary>
    private static bool IsInverseBoolBinding(MauiBinding binding) =>
        Regex.IsMatch(binding.RawExpression ?? "", @"Converter\s*=\s*\{\s*StaticResource\s+\w*(Invers|Invert|Negat|Not)\w*\}",
            RegexOptions.IgnoreCase);

    private static double FlexGrow(MauiXamlNode node)
    {
        foreach (var key in new[] { "FlexLayout.Grow", "Grow", "Flex.Grow" })
        {
            if (node.Attributes.TryGetValue(key, out var raw) &&
                double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var g))
                return g;
        }
        return 0;
    }

    /// <summary>
    /// Column FlexLayout whose children use <c>FlexLayout.Grow</c>: grown children share the
    /// leftover height (star rows), the rest stay content-sized.
    /// </summary>
    private static string EmitFlexColumnWithGrowWeights(
        List<MauiXamlNode> children,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', indentLevel * 4);
        var sb = new StringBuilder();
        sb.AppendLine("VerticalStack new");
        sb.AppendLine($"{pad}equalChildren: true;");
        sb.AppendLine($"{pad}spacing: 0;");
        foreach (var child in children.OrderBy(GetFlexOrder))
        {
            var childExpr = EmitWidgetExpression(child, ctx, diagnostics, indentLevel + 1);
            var weight = Math.Max(0, FlexGrow(child));
            // match:/ifTrue: children pick a widget per state; weight the row, not one branch.
            if (!Regex.IsMatch(childExpr, @"^[A-Z]\w*\s+new\b"))
                childExpr = $"VerticalStack new spacing: 0; add: ({childExpr}); yourself";
            childExpr = InjectRowWeight(childExpr, weight);
            sb.AppendLine($"{pad}add: ({childExpr});");
        }
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static bool IsFlexGrowSpacer(MauiXamlNode node)
    {
        var grow = false;
        foreach (var key in new[] { "FlexLayout.Grow", "Grow", "Flex.Grow" })
        {
            if (node.Attributes.TryGetValue(key, out var raw) &&
                double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var g) &&
                g > 0)
            {
                grow = true;
                break;
            }
        }

        if (!grow)
            return false;

        // Empty Label used as flex spacer (ControlGallery FlexLayout cards).
        if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
            return false;
        if (node.Attributes.TryGetValue("Text", out var text) && !string.IsNullOrWhiteSpace(text))
            return false;
        return true;
    }

    private static string InjectCascadeAfterNew(string expr, string cascade)
    {
        const string marker = " new";
        var idx = expr.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0)
            return expr;
        var insertAt = idx + marker.Length;
        return expr.Insert(insertAt, $"\n    {cascade};");
    }

    private static bool IsFlexBasisFullWidth(MauiXamlNode node)
    {
        foreach (var key in new[] { "Basis", "FlexLayout.Basis", "Flex.Basis" })
        {
            if (node.Attributes.TryGetValue(key, out var basis) &&
                basis.Contains("100%", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string EmitStackWithChildren(
        string stackKind,
        List<MauiXamlNode> children,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel,
        double spacing)
    {
        var pad = new string(' ', indentLevel * 4);
        var sb = new StringBuilder();
        sb.AppendLine($"{stackKind} new");
        sb.AppendLine($"{pad}spacing: {spacing.ToString(CultureInfo.InvariantCulture)};");
        foreach (var child in children)
        {
            var childExpr = EmitWidgetExpression(child, ctx, diagnostics, indentLevel + 1);
            sb.AppendLine($"{pad}add: ({childExpr});");
        }

        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    /// <summary>
    /// MAUI Animations sample <c>EasingCard</c> → first-class TalkDSL <c>EasingCard</c>
    /// (curve Path + axis/box preview on tap + double-tap editor).
    /// </summary>
    private static string EmitEasingCard(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        ctx.WidgetsMapped++;
        ctx.HasEasingGallery = true;
        EnsureEasingGalleryModel(ctx);

        var title = "Easing";
        if (node.Attributes.TryGetValue("CardTitle", out var titleAttr) &&
            !string.IsNullOrWhiteSpace(titleAttr))
            title = titleAttr.Trim();

        var easing = "Linear";
        if (node.Attributes.TryGetValue("EasingStyle", out var easingAttr) &&
            !string.IsNullOrWhiteSpace(easingAttr))
            easing = ExtractEasingName(easingAttr);

        var pathChild = node.Children.FirstOrDefault(c =>
            c.ElementName.Equals("Path", StringComparison.OrdinalIgnoreCase));
        var pathData = "";
        if (pathChild is not null &&
            pathChild.Attributes.TryGetValue("Data", out var dataAttr) &&
            !string.IsNullOrWhiteSpace(dataAttr))
            pathData = dataAttr.Trim();

        var pathStroke = ResolvePathStrokeLiteral(pathChild);
        var titleLit = MauiNaming.EscapeSmalltalkString(title);
        var pathLit = MauiNaming.EscapeSmalltalkString(pathData);
        var easingIdent = new string(easing.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());
        if (string.IsNullOrWhiteSpace(easingIdent))
            easingIdent = "Linear";

        var cascades = new List<string>
        {
            $"title: {titleLit}",
            $"easing: #{easingIdent}",
            $"pathData: {pathLit}",
            $"pathStroke: {pathStroke}",
            "width: 140",
            "height: 140",
            "cornerRadius: 16",
            "backgroundColor: '#FFFFFF'",
            "borderColor: '#E3E0EC'",
            "strokeThickness: 1",
            "onDoubleTap: [ dispatch value: #{" +
            $" #type -> #openEasingEditor. #title -> {titleLit}. #easing -> '{easingIdent}'. " +
            $"#pathData -> {pathLit}. #pathStroke -> {pathStroke} " +
            "} ]"
        };

        AppendCommonVisualProps(node, cascades, diagnostics, ctx);

        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "EasingCard",
            "MAUI sample <EasingCard> → TalkDSL EasingCard (Path curve, tap axis/box preview, double-tap editor).",
            "Live/desktop host BuildEasingCardControl; EasingTrack for editor play strip."));

        return "EasingCard new " + string.Join("; ", cascades) + "; yourself";
    }

    private static string ResolvePathStrokeLiteral(MauiXamlNode? pathNode)
    {
        if (pathNode is null)
            return "'#EC4899'";

        static bool IsMarkupOrResource(string? raw)
            => !string.IsNullOrWhiteSpace(raw) &&
               (raw.Contains('{', StringComparison.Ordinal) ||
                raw.Contains("StaticResource", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("AppThemeBinding", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("Gradient", StringComparison.OrdinalIgnoreCase));

        if (pathNode.Attributes.TryGetValue("Stroke", out var strokeRaw) && IsMarkupOrResource(strokeRaw))
            return "'#EC4899'";
        if (pathNode.Attributes.TryGetValue("Color", out var colorRaw) && IsMarkupOrResource(colorRaw))
            return "'#EC4899'";

        if (TryExtractColor(pathNode, "Stroke", out var solid) ||
            TryExtractColor(pathNode, "Color", out solid))
        {
            // TryExtractColor accepts any string — reject unresolved markup leftovers.
            if (!solid.Contains('{', StringComparison.Ordinal) &&
                !solid.Contains("StaticResource", StringComparison.OrdinalIgnoreCase))
                return solid;
        }

        if (pathNode.Attributes.TryGetValue("ssStrokeStart", out var start) &&
            !string.IsNullOrWhiteSpace(start) &&
            !IsMarkupOrResource(start))
            return MauiNaming.EscapeSmalltalkString(start.Trim());

        return "'#EC4899'";
    }

    /// <summary>
    /// Keep AppThemeBinding fills as TalkDSL strings. Solid colors use the same quoted form as stroke:.
    /// </summary>
    private static string FormatPathFillLiteral(MauiXamlNode node, string raw)
    {
        if (TryExtractColor(node, "Fill", out var solid) &&
            !solid.Contains('{', StringComparison.Ordinal) &&
            !solid.Contains("StaticResource", StringComparison.OrdinalIgnoreCase) &&
            !solid.Contains("AppThemeBinding", StringComparison.OrdinalIgnoreCase))
            return solid;
        return MauiNaming.EscapeSmalltalkString(raw.Trim());
    }

    private static string EmitPathWidget(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        ctx.WidgetsMapped++;
        var cascades = new List<string>();
        if (node.Attributes.TryGetValue("Data", out var data) && !string.IsNullOrWhiteSpace(data))
            cascades.Add($"data: {MauiNaming.EscapeSmalltalkString(data.Trim())}");
        else if (node.Bindings.TryGetValue("Data", out var dataBind) && dataBind.Path != ".")
        {
            var prop = ctx.EnsureProperty(dataBind.Path);
            cascades.Add($"data: (model at: #{prop.Key}) asString");
        }

        var hasFill = node.Attributes.TryGetValue("Fill", out var fillRaw) &&
                       !string.IsNullOrWhiteSpace(fillRaw);
        if (hasFill)
        {
            cascades.Add($"fill: {FormatPathFillLiteral(node, fillRaw!)}");
            cascades.Add("alignment: #stretch");
        }
        else
            cascades.Add($"stroke: {ResolvePathStrokeLiteral(node)}");
        if (TryExtractFirstNumber(node, "StrokeThickness", out var thickness))
            cascades.Add($"strokeThickness: {thickness}");
        else
            cascades.Add(hasFill ? "strokeThickness: 0" : "strokeThickness: 2.5");
        if (TryExtractFirstNumber(node, "WidthRequest", out var width))
            cascades.Add($"width: {width}");
        else if (!hasFill)
            cascades.Add("width: 124");
        if (TryExtractFirstNumber(node, "HeightRequest", out var height))
            cascades.Add($"height: {height}");
        else
            cascades.Add(hasFill ? "height: 10" : "height: 84");

        AppendCommonVisualProps(node, cascades, diagnostics, ctx);
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "Path",
            "MAUI <Path> → TalkDSL Path (SVG-ish data: + stroke:).",
            "Host StreamGeometry.Parse; Stretch Uniform."));

        return "Path new " + string.Join("; ", cascades) + "; yourself";
    }

    /// <summary>
    /// Parse MAUI <c>EasingStyle="{x:Static Easing.BounceIn}"</c> / bare names into a host easing key.
    /// </summary>
    private static string ExtractEasingName(string raw)
    {
        var trimmed = raw.Trim();
        var match = System.Text.RegularExpressions.Regex.Match(
            trimmed,
            @"\.([A-Za-z][A-Za-z0-9_]*)\s*\}?\s*$");
        if (match.Success)
            return match.Groups[1].Value;
        if (trimmed.StartsWith('{', StringComparison.Ordinal))
            return "Linear";
        return trimmed.TrimStart('#').Trim();
    }

    /// <summary>
    /// MAUI CommunityToolkit <c>DrawingView</c> (also accepted as <c>CanvasView</c>) → TalkDSL ink canvas.
    /// </summary>
    private static string EmitDrawingView(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        ctx.WidgetsMapped++;
        var cascades = new List<string>
        {
            "drawingKey: 'drawingViewMain'",
            "multiLine: true"
        };

        if (TryExtractFirstNumber(node, "WidthRequest", out var width))
            cascades.Add($"width: {width}");
        else
            cascades.Add("width: 300");

        if (TryExtractFirstNumber(node, "HeightRequest", out var height))
            cascades.Add($"height: {height}");
        else
            cascades.Add("height: 200");

        if (TryExtractColor(node, "LineColor", out var lineColor) ||
            TryExtractColor(node, "Stroke", out lineColor))
            cascades.Add($"lineColor: {lineColor}");
        else
            cascades.Add("lineColor: 'Green'");

        if (TryExtractFirstNumber(node, "LineWidth", out var lineWidth))
            cascades.Add($"lineWidth: {lineWidth}");
        else
            cascades.Add("lineWidth: 5");

        // Sample page uses a blue→yellow gradient fill behind the ink.
        cascades.Add("backgroundBrushStart: 'Blue'");
        cascades.Add("backgroundBrushEnd: 'Yellow'");

        AppendCommonVisualProps(node, cascades, diagnostics, ctx);
        AppendHoistedEvents(node, cascades, ctx, prefer: "onLineStarted");

        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            node.ElementName,
            "MAUI <DrawingView> → TalkDSL DrawingView (Live + desktop ink canvas; CanvasView alias).",
            "Bump clearEpoch:/seedNonce: from Clear / Add-line commands; wire onLine* / onPoint: in Shared when needed."));

        return "DrawingView new " + string.Join("; ", cascades) + "; yourself";
    }

    private static bool IsCameraPreviewPresenter(MauiXamlNode node)
    {
        if (node.Attributes.TryGetValue("Name", out var name) &&
            name.Contains("camera", StringComparison.OrdinalIgnoreCase))
            return true;
        var file = node.SourceFile ?? "";
        return file.Contains("Camera", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Emit MAUI <c>CameraView</c> as first-class TalkDSL <c>CameraView</c>.
    /// Live Mac host binds <c>isPreviewing:</c> to FlashCap / AVFoundation.
    /// </summary>
    private static string EmitCameraView(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        ctx.WidgetsMapped++;
        var cascades = new List<string>();

        if (TryExtractFirstNumber(node, "HeightRequest", out var height))
            cascades.Add($"height: {height}");
        else
            cascades.Add("height: 280");

        if (TryExtractFirstNumber(node, "WidthRequest", out var width))
            cascades.Add($"width: {width}");

        // Ensure common CameraView binding keys exist on the model when present on the node.
        if (node.Bindings.TryGetValue("IsTorchOn", out var torch) && torch.Path != ".")
            ctx.EnsureProperty(torch.Path, isBoolean: true);
        if (node.Bindings.TryGetValue("ZoomFactor", out var zoom) && zoom.Path != ".")
            ctx.EnsureProperty(zoom.Path, isBoolean: false);
        if (node.Bindings.TryGetValue("SelectedCamera", out var cam) && cam.Path != ".")
            ctx.EnsureProperty(cam.Path, isBoolean: false);
        if (node.Bindings.TryGetValue("CameraFlashMode", out var flash) && flash.Path != ".")
            ctx.EnsureProperty(flash.Path, isBoolean: false);

        var previewProp = ctx.EnsureProperty("isPreviewing", isBoolean: true);
        cascades.Insert(0, $"isPreviewing: ((model at: #{previewProp.Key}) == true)");
        cascades.Add("cameraName: 'Mac camera'");
        cascades.Add("captureSeq: (model at: #captureSeq)");
        ctx.EnsureProperty("captureSeq", isBoolean: false);

        AppendCommonVisualProps(node, cascades, diagnostics, ctx);

        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "CameraView",
            "MAUI <CameraView> → TalkDSL CameraView (Live Mac: FlashCap / AVFoundation).",
            "Drive #isPreviewing / #captureSeq in update:model:; grant Camera permission on macOS."));

        return "CameraView new " + string.Join("; ", cascades) + "; yourself";
    }

    private static bool IsAttachmentElementName(string name)
        => name.EndsWith(".Behaviors", StringComparison.OrdinalIgnoreCase)
           || name.Equals("Behaviors", StringComparison.OrdinalIgnoreCase)
           || name.EndsWith(".Effects", StringComparison.OrdinalIgnoreCase)
           || name.Equals("Effects", StringComparison.OrdinalIgnoreCase)
           || name.Contains("VisualState", StringComparison.OrdinalIgnoreCase)
           || name.EndsWith(".Triggers", StringComparison.OrdinalIgnoreCase)
           || name.Equals("Triggers", StringComparison.OrdinalIgnoreCase)
           || name.EndsWith(".GestureRecognizers", StringComparison.OrdinalIgnoreCase)
           || name.Equals("GestureRecognizers", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Live boolean DataTrigger (Value="True"/"False", no converter):
    /// for a Label whose only triggered setter is Text, rewrites the text: cascade inline
    /// (and returns false so normal Label emission completes); otherwise wraps the widget in
    /// <c>((model at: #key) == true) ifTrue: [...] ifFalse: [...]</c>.
    /// </summary>
    private static bool TryApplyOrEmitBoolDataTriggerWidget(
        string widgetClass,
        MauiXamlNode node,
        List<string> cascades,
        string pad,
        int indentLevel,
        out string expr)
    {
        expr = "";
        if (string.IsNullOrWhiteSpace(node.DataTriggerBoolModelKey))
            return false;
        if (!node.VisualStateSetters.TryGetValue("Triggered", out var trigSetters) || trigSetters.Count == 0)
            return false;

        var key = node.DataTriggerBoolModelKey!;
        var expectTrue = node.DataTriggerBoolExpected;

        // Clean inline text: for single-Text Label triggers (e.g. CheckBox / Switch status labels).
        if (widgetClass == "Label" &&
            trigSetters.Count == 1 &&
            trigSetters.TryGetValue("Text", out var triggeredText))
        {
            var textIdx = cascades.FindIndex(c => c.StartsWith("text: ", StringComparison.Ordinal));
            var baseTextExpr = textIdx >= 0 ? cascades[textIdx]["text: ".Length..] : "''";
            var trigTextExpr = MauiNaming.EscapeSmalltalkString(triggeredText);
            var trueBranch = expectTrue ? trigTextExpr : baseTextExpr;
            var falseBranch = expectTrue ? baseTextExpr : trigTextExpr;
            var liveText = $"text: (((model at: #{key}) == true) ifTrue: [ {trueBranch} ] ifFalse: [ {falseBranch} ])";
            if (textIdx >= 0) cascades[textIdx] = liveText;
            else cascades.Insert(0, liveText);
            node.VisualStateModelKey = null;
            return false;
        }

        // General multi-setter boolean DataTrigger → ifTrue:ifFalse: widget pair.
        var merged = new List<string>(cascades);
        foreach (var setter in trigSetters)
        {
            var cascade = MapVisualSetterToCascade(setter.Key, setter.Value);
            if (cascade is null) continue;
            var prefix = cascade.Split(':')[0] + ":";
            merged.RemoveAll(c => c.StartsWith(prefix, StringComparison.Ordinal));
            if (setter.Key.Equals("TextColor", StringComparison.OrdinalIgnoreCase))
                merged.RemoveAll(c => c.StartsWith("color:", StringComparison.Ordinal));
            merged.Add(cascade);
            if (setter.Key.Equals("TextColor", StringComparison.OrdinalIgnoreCase))
                merged.Add($"color: {FormatColorLiteral(setter.Value.Trim())}");
        }

        var trueCascades = expectTrue ? merged : cascades;
        var falseCascades = expectTrue ? cascades : merged;
        var branchPad = new string(' ', (indentLevel + 2) * 4);
        string FormatWidget(List<string> list)
        {
            if (list.Count == 0) return $"{widgetClass} new yourself";
            if (list.Count <= 4 && list.All(c => !c.Contains('\n')))
                return $"{widgetClass} new {string.Join("; ", list)}; yourself";
            var w = new StringBuilder();
            w.AppendLine($"{widgetClass} new");
            foreach (var c in list) w.AppendLine($"{branchPad}    {c};");
            w.Append($"{branchPad}    yourself");
            return w.ToString();
        }

        var sb = new StringBuilder();
        sb.AppendLine($"(((model at: #{key}) == true)");
        sb.AppendLine($"{pad}    ifTrue: [ {FormatWidget(trueCascades)} ]");
        sb.Append($"{pad}    ifFalse: [ {FormatWidget(falseCascades)} ])");
        expr = sb.ToString();
        return true;
    }

    /// <summary>
    /// Entry whose renderer draws a <c>LineColor</c> underline: the field (borderless) over a
    /// 1px bar coloured by the visual state; focus moves the state to Focused and back to Normal.
    /// </summary>
    private static string EmitUnderlinedField(
        string widgetClass,
        List<string> cascades,
        MauiXamlNode node,
        string lineExpr,
        string pad,
        int indentLevel)
    {
        var field = new List<string>(cascades);
        if (node.Attributes.TryGetValue("ssFocusStateMsg", out var focusMsg))
        {
            field.RemoveAll(c => c.StartsWith("onFocus:", StringComparison.Ordinal) || c.StartsWith("onBlur:", StringComparison.Ordinal));
            field.Add($"onFocus: [ dispatch value: #{{ #type -> #{focusMsg}. #value -> 'Focused' }} ]");
            field.Add($"onBlur: [ dispatch value: #{{ #type -> #{focusMsg}. #value -> 'Normal' }} ]");
        }
        // The stack carries the layout (width/alignment/margin); the field fills it.
        var layout = field
            .Where(c => c.StartsWith("width:", StringComparison.Ordinal) ||
                        c.StartsWith("alignment:", StringComparison.Ordinal) ||
                        c.StartsWith("margin:", StringComparison.Ordinal) ||
                        c.StartsWith("rowWeight:", StringComparison.Ordinal))
            .ToList();
        field.RemoveAll(layout.Contains);
        field.RemoveAll(c => c.StartsWith("borderColor:", StringComparison.Ordinal) ||
                             c.StartsWith("focusBorderColor:", StringComparison.Ordinal));
        field.Add("borderColor: #transparent");
        field.Add("focusBorderColor: #transparent");
        var inner = new string(' ', (indentLevel + 1) * 4);
        var sb = new StringBuilder();
        sb.AppendLine("VerticalStack new");
        sb.AppendLine($"{pad}spacing: 0;");
        foreach (var c in layout)
            sb.AppendLine($"{pad}{c};");
        sb.AppendLine($"{pad}add: ({widgetClass} new");
        foreach (var c in field)
            sb.AppendLine($"{inner}{c};");
        sb.AppendLine($"{inner}yourself);");
        sb.AppendLine($"{pad}add: (VerticalStack new height: 1; backgroundColor: {lineExpr}; yourself);");
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    /// <summary>
    /// Emit a match: on the hoisted visual-state model key, with per-state cascade overrides.
    /// </summary>
    private static string EmitVisualStateWrappedWidget(
        string widgetClass,
        List<string> baseCascades,
        MauiXamlNode node,
        string pad,
        int indentLevel)
    {
        var key = node.VisualStateModelKey!;
        var innerPad = new string(' ', (indentLevel + 2) * 4);
        var branchPad = new string(' ', (indentLevel + 3) * 4);
        var sb = new StringBuilder();
        sb.AppendLine($"(model at: #{key}) match: #{{");

        foreach (var state in node.VisualStateSetters.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            var merged = new List<string>(baseCascades);
            foreach (var setter in state.Value)
            {
                var cascade = MapVisualSetterToCascade(setter.Key, setter.Value);
                if (cascade is null) continue;
                var prefix = cascade.Split(':')[0] + ":";
                merged.RemoveAll(c => c.StartsWith(prefix, StringComparison.Ordinal));
                // TextColor also replaces a prior color: cascade on labels.
                if (setter.Key.Equals("TextColor", StringComparison.OrdinalIgnoreCase))
                    merged.RemoveAll(c => c.StartsWith("color:", StringComparison.Ordinal));
                merged.Add(cascade);
                if (setter.Key.Equals("TextColor", StringComparison.OrdinalIgnoreCase))
                    merged.Add($"color: {FormatColorLiteral(setter.Value.Trim())}");
            }

            // Keep MAUI VisualState names (Normal/Disabled/...) as symbol text.
            var stateSym = Regex.Replace(state.Key, @"[^A-Za-z0-9_]", "");
            if (string.IsNullOrEmpty(stateSym)) stateSym = "state";
            sb.AppendLine($"{innerPad}#{stateSym} -> [");
            if (merged.Count == 0)
            {
                sb.AppendLine($"{branchPad}{widgetClass} new yourself");
            }
            else if (merged.Count <= 4 && merged.All(c => !c.Contains('\n')))
            {
                sb.AppendLine($"{branchPad}{widgetClass} new {string.Join("; ", merged)}; yourself");
            }
            else
            {
                sb.AppendLine($"{branchPad}{widgetClass} new");
                foreach (var c in merged)
                    sb.AppendLine($"{branchPad}    {c};");
                sb.AppendLine($"{branchPad}    yourself");
            }
            sb.AppendLine($"{innerPad}].");
        }

        // Default / Normal fallback.
        sb.AppendLine($"{innerPad}#_ -> [");
        if (baseCascades.Count == 0)
            sb.AppendLine($"{branchPad}{widgetClass} new yourself");
        else if (baseCascades.Count <= 4 && baseCascades.All(c => !c.Contains('\n')))
            sb.AppendLine($"{branchPad}{widgetClass} new {string.Join("; ", baseCascades)}; yourself");
        else
        {
            sb.AppendLine($"{branchPad}{widgetClass} new");
            foreach (var c in baseCascades)
                sb.AppendLine($"{branchPad}    {c};");
            sb.AppendLine($"{branchPad}    yourself");
        }
        sb.AppendLine($"{innerPad}]");
        sb.Append($"{pad}}}");
        return sb.ToString();
    }

    /// <summary>
    /// Enum DataTriggers (<c>Value="{x:Static VideoStatus.Playing}"</c>) → one live cascade per property:
    /// <c>text: (((model at: #status) == #playing) ifTrue: [ '⏸ Pause' ] ifFalse: [ base ])</c>.
    /// Later triggers on the same property nest outside earlier ones (MAUI: last matching trigger wins).
    /// </summary>
    private static void ApplyEnumDataTriggerCascades(MauiXamlNode node, List<string> cascades)
    {
        if (node.EnumDataTriggers.Count == 0)
            return;
        node.Attributes["ssEnumTriggersApplied"] = "true";
        var byProp = new Dictionary<string, List<(string Key, string Member, string Value)>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var trigger in node.EnumDataTriggers)
        {
            foreach (var (prop, value) in trigger.Setters)
            {
                var cascade = MapEnumTriggerSetter(prop, value);
                if (cascade is null) continue;
                var sel = cascade[..cascade.IndexOf(':')];
                if (!byProp.TryGetValue(sel, out var list))
                {
                    byProp[sel] = list = new();
                    order.Add(sel);
                }
                list.Add((trigger.ModelKey, trigger.Member, cascade[(sel.Length + 1)..].Trim()));
            }
        }
        foreach (var sel in order)
        {
            if (sel == "visible")
                cascades.RemoveAll(c => c.StartsWith("opacity: 0", StringComparison.Ordinal));
            var idx = cascades.FindIndex(c => c.StartsWith(sel + ": ", StringComparison.Ordinal));
            var expr = idx >= 0
                ? cascades[idx][(sel.Length + 2)..]
                : sel == "visible" && node.Attributes.TryGetValue("IsVisible", out var vis) &&
                  vis.Trim().Equals("False", StringComparison.OrdinalIgnoreCase)
                    ? "false"
                    : EnumTriggerBaseValue(sel);
            foreach (var (key, member, value) in byProp[sel])
            {
                var cond = member.Length == 0
                    ? $"((model at: #{key}) asString isEmpty)"
                    : $"((model at: #{key}) == #{member})";
                expr = $"({cond} ifTrue: [ {value} ] ifFalse: [ {expr} ])";
            }
            if (idx >= 0) cascades[idx] = $"{sel}: {expr}";
            else cascades.Add($"{sel}: {expr}");
        }
    }

    private static string? MapEnumTriggerSetter(string mauiProp, string value)
    {
        var v = value.Trim();
        if (mauiProp.Equals("IsEnabled", StringComparison.OrdinalIgnoreCase))
            return $"enabled: {(v.Equals("False", StringComparison.OrdinalIgnoreCase) ? "false" : "true")}";
        if (mauiProp.Equals("IsRunning", StringComparison.OrdinalIgnoreCase))
            return $"isRunning: {(v.Equals("False", StringComparison.OrdinalIgnoreCase) ? "false" : "true")}";
        if (mauiProp.Equals("IsVisible", StringComparison.OrdinalIgnoreCase))
            return $"visible: {(v.Equals("False", StringComparison.OrdinalIgnoreCase) ? "false" : "true")}";
        return MapVisualSetterToCascade(mauiProp, v);
    }

    private static string EnumTriggerBaseValue(string selector) => selector switch
    {
        "enabled" => "true",
        "visible" => "true",
        "isRunning" => "false",
        "opacity" => "1",
        _ => "nil"
    };

    private static string? MapVisualSetterToCascade(string mauiProp, string value)
    {
        if (string.IsNullOrWhiteSpace(mauiProp)) return null;
        var v = value.Trim();
        if (v.StartsWith('{', StringComparison.Ordinal)) return null;

        return mauiProp switch
        {
            _ when mauiProp.Equals("Text", StringComparison.OrdinalIgnoreCase)
                => $"text: {MauiNaming.EscapeSmalltalkString(v)}",
            _ when mauiProp.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase) ||
                   mauiProp.Equals("Background", StringComparison.OrdinalIgnoreCase)
                => $"backgroundColor: {FormatColorLiteral(v)}",
            _ when mauiProp.Equals("TextColor", StringComparison.OrdinalIgnoreCase)
                // Buttons use foregroundColor:; labels use color:. Emit both-compatible foregroundColor
                // and also color so either widget picks it up.
                => $"foregroundColor: {FormatColorLiteral(v)}",
            _ when mauiProp.Equals("Color", StringComparison.OrdinalIgnoreCase)
                => $"color: {FormatColorLiteral(v)}",
            _ when mauiProp.Equals("FontSize", StringComparison.OrdinalIgnoreCase)
                => $"fontSize: {v}",
            _ when mauiProp.Equals("Opacity", StringComparison.OrdinalIgnoreCase)
                => $"opacity: {v}",
            _ when mauiProp.Equals("Padding", StringComparison.OrdinalIgnoreCase) ||
                   mauiProp.Equals("Margin", StringComparison.OrdinalIgnoreCase)
                => $"padding: {v.Split(',', ' ').FirstOrDefault() ?? v}",
            _ when mauiProp.Equals("CornerRadius", StringComparison.OrdinalIgnoreCase)
                => $"cornerRadius: {v.Split(',', ' ').FirstOrDefault() ?? v}",
            _ when mauiProp.Equals("WidthRequest", StringComparison.OrdinalIgnoreCase)
                => $"width: {v}",
            _ when mauiProp.Equals("HeightRequest", StringComparison.OrdinalIgnoreCase)
                => $"height: {v}",
            _ when mauiProp.Equals("IsVisible", StringComparison.OrdinalIgnoreCase)
                => v.Equals("False", StringComparison.OrdinalIgnoreCase) ? "opacity: 0" : "opacity: 1",
            _ when mauiProp.Equals("FontAttributes", StringComparison.OrdinalIgnoreCase) &&
                   v.Contains("Bold", StringComparison.OrdinalIgnoreCase)
                => "bold",
            _ => null
        };
    }

    private static string FormatColorLiteral(string raw)
    {
        var t = raw.Trim();
        if (t.StartsWith('#'))
            return MauiNaming.EscapeSmalltalkString(t);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "blue", "red", "green", "yellow", "orange", "purple", "pink",
            "gray", "grey", "white", "black", "transparent", "clear",
            "cyan", "teal", "indigo", "mint", "brown"
        };
        if (known.Contains(t))
            return "#" + t.ToLowerInvariant();
        return MauiNaming.EscapeSmalltalkString(t);
    }

    /// <summary>MAUI GraphicsView + GraphicsDrawable → GraphicsView drawable: #clock (centered in Card).</summary>
    private static string EmitGraphicsViewClock(MauiXamlNode node)
    {
        var w = TryExtractFirstNumber(node, "WidthRequest", out var width) ? width : "300";
        var h = TryExtractFirstNumber(node, "HeightRequest", out var height) ? height : "300";
        var parts = new List<string>
        {
            $"width: {w}",
            $"height: {h}",
            "drawable: #clock",
            "alignment: #center",
            "verticalAlignment: #center"
        };
        return "GraphicsView new " + string.Join("; ", parts) + "; yourself";
    }

    private static string EmitLineStandIn(MauiXamlNode node)
    {
        // HOST_PARITY: LineShape — MAUI Shapes Line (not Spacer rule).
        var parts = new List<string>();
        if (TryExtractFirstNumber(node, "X1", out var x1)) parts.Add($"x1: {x1}");
        else parts.Add("x1: 0");
        if (TryExtractFirstNumber(node, "Y1", out var y1)) parts.Add($"y1: {y1}");
        else parts.Add("y1: 0");
        if (TryExtractFirstNumber(node, "X2", out var x2)) parts.Add($"x2: {x2}");
        else parts.Add("x2: 40");
        if (TryExtractFirstNumber(node, "Y2", out var y2)) parts.Add($"y2: {y2}");
        else parts.Add("y2: 120");
        if (TryExtractColor(node, "Stroke", out var strokeColor))
            parts.Add($"stroke: {strokeColor}");
        else
            parts.Add("stroke: '#F43F5E'");
        if (TryExtractFirstNumber(node, "StrokeThickness", out var thick))
            parts.Add($"strokeThickness: {thick}");
        else
            parts.Add("strokeThickness: 4");
        if (node.Attributes.TryGetValue("StrokeLineCap", out var cap) && !string.IsNullOrWhiteSpace(cap))
        {
            var capSym = cap.Trim().TrimStart('#').ToLowerInvariant() switch
            {
                "flat" or "butt" => "flat",
                "square" => "square",
                _ => "round"
            };
            parts.Add($"strokeLineCap: #{capSym}");
        }
        else
            parts.Add("strokeLineCap: #round");
        if (TryMapAlignment(node, out var align))
            parts.Add($"alignment: #{align}");
        else
            parts.Add("alignment: #center");
        if (TryMapVerticalAlignment(node, out var valign))
            parts.Add($"verticalAlignment: #{valign}");
        else
            parts.Add("verticalAlignment: #center");
        return "Line new " + string.Join("; ", parts) + "; yourself";
    }

    private static string EmitPolygonStandIn(MauiXamlNode node)
    {
        // HOST_PARITY: PolygonShape — MAUI Shapes Polygon (Points + Fill/Stroke).
        var parts = new List<string>();
        var pointsRaw = node.Attributes.TryGetValue("Points", out var pts) && !string.IsNullOrWhiteSpace(pts)
            ? pts.Trim()
            : "0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200, 144 48";
        parts.Add($"points: {MauiNaming.EscapeSmalltalkString(pointsRaw)}");
        if (TryExtractMauiBrushColor(node, "Fill", out var fillColor) ||
            TryExtractMauiBrushColor(node, "BackgroundColor", out fillColor))
            parts.Add($"fill: {fillColor}");
        else
            parts.Add("fill: '#7C5CFF'");
        if (TryExtractMauiBrushColor(node, "Stroke", out var strokeColor))
            parts.Add($"stroke: {strokeColor}");
        else
            parts.Add("stroke: '#F59E0B'");
        if (TryExtractFirstNumber(node, "StrokeThickness", out var thick))
            parts.Add($"strokeThickness: {thick}");
        else
            parts.Add("strokeThickness: 3");
        if (TryMapAlignment(node, out var align))
            parts.Add($"alignment: #{align}");
        else
            parts.Add("alignment: #center");
        if (TryMapVerticalAlignment(node, out var valign))
            parts.Add($"verticalAlignment: #{valign}");
        else
            parts.Add("verticalAlignment: #center");
        return "Polygon new " + string.Join("; ", parts) + "; yourself";
    }

    private static string EmitPolylineStandIn(MauiXamlNode node)
    {
        // HOST_PARITY: PolylineShape — MAUI Shapes Polyline (Points + Stroke, Aspect).
        var parts = new List<string>();
        var pointsRaw = node.Attributes.TryGetValue("Points", out var pts) && !string.IsNullOrWhiteSpace(pts)
            ? pts.Trim()
            : "0,0 10,30 15,0 18,60 23,30 35,30 40,0 43,60 48,30 100,30";
        parts.Add($"points: {MauiNaming.EscapeSmalltalkString(pointsRaw)}");
        if (TryExtractMauiBrushColor(node, "Stroke", out var strokeColor))
            parts.Add($"stroke: {strokeColor}");
        else
            parts.Add("stroke: '#F43F5E'");
        if (TryExtractFirstNumber(node, "StrokeThickness", out var thick))
            parts.Add($"strokeThickness: {thick}");
        else
            parts.Add("strokeThickness: 3");
        if (node.Attributes.TryGetValue("StrokeLineJoin", out var join) && !string.IsNullOrWhiteSpace(join))
        {
            var joinSym = join.Trim().TrimStart('#').ToLowerInvariant() switch
            {
                "bevel" => "bevel",
                "miter" => "miter",
                _ => "round"
            };
            parts.Add($"strokeLineJoin: #{joinSym}");
        }
        else
            parts.Add("strokeLineJoin: #round");
        if (node.Attributes.TryGetValue("Aspect", out var aspect) && !string.IsNullOrWhiteSpace(aspect))
        {
            var aspectSym = aspect.Trim().TrimStart('#').ToLowerInvariant() switch
            {
                "none" => "none",
                "fill" => "fill",
                "uniformtofill" => "uniformToFill",
                _ => "uniform"
            };
            parts.Add($"aspect: #{aspectSym}");
        }
        else
            parts.Add("aspect: #uniform");
        if (TryExtractFirstNumber(node, "WidthRequest", out var w))
            parts.Add($"width: {w}");
        else
            parts.Add("width: 260");
        if (TryExtractFirstNumber(node, "HeightRequest", out var h))
            parts.Add($"height: {h}");
        else
            parts.Add("height: 160");
        if (TryMapAlignment(node, out var align))
            parts.Add($"alignment: #{align}");
        else
            parts.Add("alignment: #center");
        if (TryMapVerticalAlignment(node, out var valign))
            parts.Add($"verticalAlignment: #{valign}");
        else
            parts.Add("verticalAlignment: #center");
        return "Polyline new " + string.Join("; ", parts) + "; yourself";
    }

    /// <summary>Hex or known Colors.xaml keys (Violet, Amber, …) → TalkDSL color literal.</summary>
    private static bool TryExtractMauiBrushColor(MauiXamlNode node, string attrName, out string talkDSLColor)
    {
        talkDSLColor = string.Empty;
        if (!node.Attributes.TryGetValue(attrName, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;
        raw = raw.Trim();
        var key = raw;
        var m = System.Text.RegularExpressions.Regex.Match(raw, @"StaticResource\s+(?<k>[A-Za-z0-9_]+)");
        if (m.Success)
            key = m.Groups["k"].Value;
        var hex = key.TrimStart('{', '}').Trim() switch
        {
            "Violet" => "#7C5CFF",
            "Amber" => "#F59E0B",
            "Rose" => "#F43F5E",
            "DeepViolet" => "#5B21B6",
            _ when key.StartsWith('#') => key,
            _ => null
        };
        if (hex is not null)
        {
            talkDSLColor = MauiNaming.EscapeSmalltalkString(hex);
            return true;
        }
        return TryExtractColor(node, attrName, out talkDSLColor);
    }

    private static string EmitEllipseStandIn(MauiXamlNode node)
    {
        var w = TryExtractFirstNumber(node, "WidthRequest", out var width) ? width : "100";
        var h = TryExtractFirstNumber(node, "HeightRequest", out var height) ? height : "100";

        // Catalog encodes RadialGradientBrush StageGlow as radial:#center:#edge — keep Card stand-in.
        var fillRaw = node.Attributes.TryGetValue("Fill", out var fr) ? fr.Trim()
            : node.Attributes.TryGetValue("BackgroundColor", out var bg) ? bg.Trim() : "";
        if (TryParseRadialFill(fillRaw, out var radialCenter, out var radialEdge))
        {
            var radius = "50";
            if (double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var wd) &&
                double.TryParse(h, NumberStyles.Float, CultureInfo.InvariantCulture, out var hd))
                radius = (Math.Min(wd, hd) / 2.0).ToString(CultureInfo.InvariantCulture);
            var radialParts = new List<string>
            {
                $"width: {w}",
                $"height: {h}",
                $"cornerRadius: {radius}",
                "borderThickness: 0",
                $"backgroundBrushStart: {MauiNaming.EscapeSmalltalkString(radialCenter)}",
                $"backgroundBrushEnd: {MauiNaming.EscapeSmalltalkString(radialEdge)}",
                "fillKind: #radial"
            };
            if (TryMapAlignment(node, out var radialAlign))
                radialParts.Add($"alignment: #{radialAlign}");
            return "Card new " + string.Join("; ", radialParts) + "; yourself";
        }

        // HOST_PARITY: EllipseShape — real Ellipse fill:/stroke: (not Card pill).
        var parts = new List<string>
        {
            $"width: {w}",
            $"height: {h}"
        };
        if (TryExtractColor(node, "Fill", out var fillColor) ||
            TryExtractColor(node, "BackgroundColor", out fillColor))
            parts.Add($"fill: {fillColor}");
        if (TryExtractColor(node, "Stroke", out var strokeColor))
        {
            parts.Add($"stroke: {strokeColor}");
            if (TryExtractFirstNumber(node, "StrokeThickness", out var thick))
                parts.Add($"strokeThickness: {thick}");
            else
                parts.Add("strokeThickness: 4");
        }
        else if (!parts.Exists(p => p.StartsWith("fill:", StringComparison.Ordinal)))
            parts.Add("fill: '#7C5CFF'");

        if (TryMapAlignment(node, out var align))
            parts.Add($"alignment: #{align}");
        if (TryMapVerticalAlignment(node, out var vAlign))
            parts.Add($"verticalAlignment: #{vAlign}");
        if (node.Attributes.TryGetValue("Margin", out var margin) && !string.IsNullOrWhiteSpace(margin))
            parts.Add($"margin: {MauiNaming.EscapeSmalltalkString(margin.Trim())}");
        return "Ellipse new " + string.Join("; ", parts) + "; yourself";
    }

    /// <summary>Parse catalog <c>radial:#59EC4899:#00EC4899</c> StageGlow encoding.</summary>
    private static bool TryParseRadialFill(string? raw, out string center, out string edge)
    {
        center = "";
        edge = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var t = raw.Trim().Trim('\'', '"');
        if (!t.StartsWith("radial:", StringComparison.OrdinalIgnoreCase))
            return false;
        var body = t["radial:".Length..];
        var parts = body.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        center = parts[0];
        edge = parts[1];
        return center.Length > 0 && edge.Length > 0;
    }

    private static bool IsDecorativeOverlayShape(MauiXamlNode node) =>
        node.ElementName.Equals("Ellipse", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Demo-stage cells: Ellipse glow + Image share a Grid cell (Fade/Rotate/Scale/Translate).
    /// Hero banners keep decorative Ellipses in an Overlay behind the banner copy.
    /// </summary>
    private static bool IsStageSubject(MauiXamlNode node) =>
        node.ElementName.Equals("Image", StringComparison.OrdinalIgnoreCase) ||
        node.ElementName.Equals("ImageButton", StringComparison.OrdinalIgnoreCase) ||
        node.ElementName.Equals("BoxView", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Same-cell Grid overlays keep the last non-decorative child as the content.
    /// Stage glow Ellipses behind Images are emitted as Overlay.
    /// Hero Ellipses stay decorations and are layered behind the content Grid.
    /// </summary>
    private static List<(MauiXamlNode? Primary, MauiXamlNode? StageGlow)> CollapseOverlayCells(
        IEnumerable<MauiXamlNode> cells)
    {
        return cells
            .GroupBy(c => c.GridColumn)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var list = g.ToList();
                var glow = list.LastOrDefault(IsDecorativeOverlayShape);
                var primary = list.Where(c => !IsDecorativeOverlayShape(c)).LastOrDefault()
                              ?? list.Last();
                // Keep Ellipse only when it backlights a stage Image (StageGlow pattern).
                if (glow is not null && list.Any(IsStageSubject))
                    return (primary, glow);
                return (primary, (MauiXamlNode?)null);
            })
            .ToList();
    }

    /// <summary>
    /// BugSweeper single-cell Grid: garden Board under CONGRATULATIONS / TOO BAD ribbons and Play again.
    /// </summary>
    private static string EmitBugBoardCellOverlay(
        IReadOnlyList<MauiXamlNode> cells,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        EnsureBugBoardModel(ctx);
        var pad = new string(' ', indentLevel * 4);
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            cells[0].SourceFile,
            cells[0].Line,
            "Board.OverlayCell",
            "MAUI same-cell Board + ribbons + Play again → Overlay (Board kept; siblings not collapsed away).",
            "gameRibbon / showPlayAgain drive ribbon and button visibility."));

        var sb = new StringBuilder();
        sb.AppendLine("Overlay new");
        foreach (var cell in cells)
        {
            var expr = EmitWidgetExpression(cell, ctx, diagnostics, indentLevel + 1);
            sb.AppendLine($"{pad}add: ({expr});");
        }
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static string EmitStageOverlay(
        MauiXamlNode glow,
        MauiXamlNode content,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', (indentLevel + 1) * 4);
        var glowExpr = EmitWidgetExpression(glow, ctx, diagnostics, indentLevel + 1);
        var contentExpr = EmitWidgetExpression(content, ctx, diagnostics, indentLevel + 1);
        // Size Overlay to the glow so the pink disc frames the image.
        var w = TryExtractFirstNumber(glow, "WidthRequest", out var width) ? width : "260";
        var h = TryExtractFirstNumber(glow, "HeightRequest", out var height) ? height : "260";
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            glow.SourceFile,
            glow.Line,
            "Ellipse.StageGlow",
            "MAUI stage Ellipse + Image same-cell Grid → Overlay (pink glow behind subject).",
            "RadialGradientBrush StageGlow resolves to center stop color on remigrate."));
        return
            "Overlay new\n" +
            $"{pad}width: {w};\n" +
            $"{pad}height: {h};\n" +
            $"{pad}add: ({glowExpr});\n" +
            $"{pad}add: ({contentExpr});\n" +
            $"{pad}yourself";
    }

    /// <summary>
    /// First-class Grid when children span cells or tracks use fixed pixels
    /// (ControlGallery Auto,*,100 + RowSpan). Pure star / Auto,*,Auto list rows stay stacks.
    /// <summary>
    /// MAUI empty Grid used as a filled bar (tab separator HeightRequest 1 / selected underline 2).
    /// Overlay children stretch, so the bar must keep HeightRequest and VerticalOptions End.
    /// </summary>
    private static string EmitEmptyFilledGrid(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var cascades = new List<string>();
        if (TryExtractFirstNumber(node, "HeightRequest", out var height))
            cascades.Add($"height: {height}");
        if (TryExtractColor(node, "BackgroundColor", out var bg) ||
            TryExtractColor(node, "Background", out bg))
            cascades.Add($"backgroundColor: {bg}");
        if (TryMapVerticalAlignment(node, out var vAlign))
            cascades.Add($"verticalAlignment: #{vAlign}");
        if (TryEmitThicknessProp(node, "Margin", "margin", out var margin))
            cascades.Add(margin);
        cascades.Add("borderThickness: 0");
        cascades.Add("padding: 0");
        AppendCommonVisualProps(node, cascades, diagnostics, ctx);
        // AppendCommonVisualProps repeats height/background/margin/verticalAlignment.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unique = new List<string>();
        foreach (var cascade in cascades)
        {
            var key = cascade.Split(':')[0];
            if (!seen.Add(key))
                continue;
            unique.Add(cascade);
        }

        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            node.SourceFile,
            node.Line,
            "Grid.EmptyFill",
            "Empty MAUI Grid with BackgroundColor/HeightRequest → Card (tab hairline / underline).",
            "Keep HeightRequest and VerticalOptions End so Overlay does not stretch the bar over the label."));
        return "Card new " + string.Join("; ", unique) + "; yourself";
    }

    private static bool ShouldEmitFirstClassGrid(MauiXamlNode grid)
    {
        if (grid.Children.Any(c => c.GridRowSpan > 1 || c.GridColumnSpan > 1))
            return true;

        return TrackListHasAbsolute(GetGridTrackList(grid, "RowDefinitions")) ||
               TrackListHasAbsolute(GetGridTrackList(grid, "ColumnDefinitions"));
    }

    private static string GetGridTrackList(MauiXamlNode grid, string attributeName)
    {
        if (grid.Attributes.TryGetValue(attributeName, out var defs) &&
            !string.IsNullOrWhiteSpace(defs))
            return defs.Trim();
        return "";
    }

    private static bool TrackListHasAbsolute(string defs)
    {
        if (string.IsNullOrWhiteSpace(defs))
            return false;

        foreach (var part in defs.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            if (p.Equals("Auto", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("*", StringComparison.Ordinal) ||
                p.Equals("Star", StringComparison.OrdinalIgnoreCase))
                continue;
            if (p.EndsWith('*'))
            {
                var star = p[..^1];
                if (star.Length == 0 || star == "1")
                    continue;
                if (double.TryParse(star, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out _))
                    return true;
                continue;
            }
            if (double.TryParse(p, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out _))
                return true;
        }

        return false;
    }

    private static string FormatTalkDslTrackList(string defs, int fallbackCount)
    {
        var parts = string.IsNullOrWhiteSpace(defs)
            ? Array.Empty<string>()
            : defs.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            if (fallbackCount <= 0)
                return "*";
            return string.Join(",", Enumerable.Repeat("*", fallbackCount));
        }

        var normalized = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            var p = part.Trim();
            if (p.Equals("Auto", StringComparison.OrdinalIgnoreCase))
                normalized.Add("auto");
            else if (p.Equals("Star", StringComparison.OrdinalIgnoreCase))
                normalized.Add("*");
            else
                normalized.Add(p);
        }

        return string.Join(",", normalized);
    }

    private static string EmitMauiGrid(
        MauiXamlNode grid,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', (indentLevel + 1) * 4);
        var rowDefs = GetGridTrackList(grid, "RowDefinitions");
        var colDefs = GetGridTrackList(grid, "ColumnDefinitions");
        var rowCount = Math.Max(
            CountTrackParts(rowDefs),
            grid.Children.Count == 0 ? 1 : grid.Children.Max(c => c.GridRow + Math.Max(1, c.GridRowSpan)));
        var colCount = Math.Max(
            CountTrackParts(colDefs),
            grid.Children.Count == 0 ? 1 : grid.Children.Max(c => c.GridColumn + Math.Max(1, c.GridColumnSpan)));
        if (rowCount < 1) rowCount = 1;
        if (colCount < 1) colCount = 1;

        var sb = new StringBuilder();
        sb.AppendLine("Grid new");
        sb.AppendLine($"{pad}columns: {colCount};");
        sb.AppendLine($"{pad}rows: {rowCount};");
        sb.AppendLine($"{pad}columnWidths: {MauiNaming.EscapeSmalltalkString(FormatTalkDslTrackList(colDefs, colCount))};");
        sb.AppendLine($"{pad}rowHeights: {MauiNaming.EscapeSmalltalkString(FormatTalkDslTrackList(rowDefs, rowCount))};");

        if (TryExtractFirstNumber(grid, "RowSpacing", out var rs) ||
            TryExtractFirstNumber(grid, "ColumnSpacing", out rs) ||
            TryExtractFirstNumber(grid, "Spacing", out rs))
            sb.AppendLine($"{pad}spacing: {rs};");
        else
            sb.AppendLine($"{pad}spacing: 8;");

        if (TryEmitThicknessProp(grid, "Padding", "padding", out var padCascade))
            sb.AppendLine($"{pad}{padCascade};");
        if (TryExtractColor(grid, "BackgroundColor", out var gridBg) ||
            TryExtractColor(grid, "Background", out gridBg))
            sb.AppendLine($"{pad}backgroundColor: {gridBg};");
        if (TryExtractFirstNumber(grid, "WidthRequest", out var gridWidth))
            sb.AppendLine($"{pad}width: {gridWidth};");

        var gridCascades = new List<string>();
        AppendCommonVisualProps(grid, gridCascades, diagnostics, ctx);
        AppendHoistedEvents(grid, gridCascades, ctx, prefer: "onTap");
        foreach (var cascade in gridCascades)
        {
            if (cascade.StartsWith("enabled:", StringComparison.Ordinal) ||
                cascade.StartsWith("visible:", StringComparison.Ordinal) ||
                cascade.StartsWith("onTap:", StringComparison.Ordinal) ||
                cascade.StartsWith("onLongPress:", StringComparison.Ordinal) ||
                IsGridPlacementCascade(cascade))
                sb.AppendLine($"{pad}{cascade};");
        }

        var cellGroups = grid.Children.GroupBy(c => (c.GridRow, c.GridColumn)).ToList();
        var hasOverlappingSpan = grid.Children.Any(span =>
            (span.GridColumnSpan > 1 || span.GridRowSpan > 1) &&
            grid.Children.Any(other => !ReferenceEquals(other, span) &&
                other.GridColumn >= span.GridColumn && other.GridColumn < span.GridColumn + Math.Max(1, span.GridColumnSpan) &&
                other.GridRow >= span.GridRow && other.GridRow < span.GridRow + Math.Max(1, span.GridRowSpan)));
        IEnumerable<IGrouping<(int GridRow, int GridColumn), MauiXamlNode>> orderedCells = hasOverlappingSpan
            ? cellGroups.OrderBy(g => grid.Children.IndexOf(g.First()))
            : cellGroups.OrderBy(g => g.Key.GridRow).ThenBy(g => g.Key.GridColumn);
        foreach (var cell in orderedCells)
        {
            var siblings = cell.OrderBy(c => c.GridColumn).ToList();
            string expr;
            if (IsHeroDecorationRow(siblings))
            {
                expr = EmitHeroDecorationOverlay(siblings, ctx, diagnostics, indentLevel + 1);
                expr = InjectGridCellPlacement(expr, siblings.First(c => !IsDecorativeOverlayShape(c)), indentLevel + 1);
            }
            else if (siblings.Count > 1 && siblings.Count(c => !IsDecorativeOverlayShape(c)) > 1)
            {
                // Calculator display: history + result + rule share one spanned cell.
                expr = EmitStackedGridCell(siblings, ctx, diagnostics, indentLevel + 1);
                expr = InjectGridCellPlacement(expr, siblings[0], indentLevel + 1);
            }
            else if (siblings.Count > 1 &&
                     siblings.Any(IsDecorativeOverlayShape) &&
                     siblings.Any(IsStageSubject))
            {
                var glow = siblings.Last(IsDecorativeOverlayShape);
                var primary = siblings.Last(c => !IsDecorativeOverlayShape(c));
                expr = EmitStageOverlay(glow, primary, ctx, diagnostics, indentLevel + 1);
                expr = InjectGridCellPlacement(expr, primary, indentLevel + 1);
            }
            else
            {
                expr = EmitWidgetExpression(siblings[^1], ctx, diagnostics, indentLevel + 1);
            }
            sb.AppendLine($"{pad}add: ({expr});");
        }

        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static int CountTrackParts(string defs)
    {
        if (string.IsNullOrWhiteSpace(defs))
            return 0;
        return defs.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static bool TryEmitThicknessProp(
        MauiXamlNode node,
        string mauiName,
        string talkName,
        out string cascade)
    {
        cascade = "";
        var list = new List<string>();
        if (!TryEmitThicknessProp(node, mauiName, talkName, list) || list.Count == 0)
            return false;
        cascade = list[0];
        return true;
    }

    /// <summary>
    /// An inlined template control (<c>&lt;templates:SuggestionItemTemplate/&gt;</c> → ContentView) with no
    /// props of its own: emit its content directly. A VerticalStack wrapper would give the content
    /// unbounded height, collapsing its star rows.
    /// </summary>
    private static MauiXamlNode UnwrapPlainContentView(MauiXamlNode node)
    {
        while (node.ElementName.Equals("ContentView", StringComparison.Ordinal) &&
               node.Children.Count == 1 &&
               node.Bindings.Count == 0 &&
               node.Attributes.Keys.All(k => k == MauiStyleCatalog.CustomTypeAttribute) &&
               node.HoistedEventCommands.Count == 0)
            node = node.Children[0];
        return node;
    }

    private static string EmitGridAsStacks(
        MauiXamlNode grid,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', (indentLevel + 1) * 4);
        var rows = grid.Children
            .GroupBy(c => c.GridRow)
            .OrderBy(g => g.Key)
            .ToList();

        // Single-cell layering Grid (content + busy overlay): a VerticalStack wrapper would give the
        // layers unbounded height, so star rows inside them collapse.
        if (rows.Count == 1 &&
            rows[0].Count() > 1 &&
            rows[0].Select(c => c.GridColumn).Distinct().Count() == 1 &&
            rows[0].Count(c => !IsDecorativeOverlayShape(c)) > 1 &&
            !grid.Attributes.Keys.Any(k => k is "Padding" or "BackgroundColor" or "Background" or "Margin"
                or "IsVisible" or "HorizontalOptions" or "VerticalOptions" or "ssBackgroundExpr") &&
            !rows[0].Any(c => c.ElementName.Equals("Board", StringComparison.OrdinalIgnoreCase) || TreeContainsElement(c, "Board")))
            return InjectGridCellPlacement(EmitStackedGridCell(rows[0].ToList(), ctx, diagnostics, indentLevel), grid, indentLevel);

        // One child centered/bottomed in a plain Grid (caption bar): a stack would pin it to the top.
        // A lone scrolling list keeps the cell's height the same way (its items' star rows need it).
        if (grid.Children.Count == 1 &&
            !grid.Attributes.ContainsKey("RowDefinitions") &&
            !grid.Attributes.ContainsKey("ColumnDefinitions") &&
            ((grid.Children[0].Attributes.TryGetValue("VerticalOptions", out var onlyVOpt) &&
              (onlyVOpt.StartsWith("Center", StringComparison.OrdinalIgnoreCase) ||
               onlyVOpt.StartsWith("End", StringComparison.OrdinalIgnoreCase))) ||
             grid.Children[0].HasItemTemplate ||
             grid.Children[0].ElementName is "ScrollView" or "CollectionView" or "ListView" or "CarouselView" ||
             IsBottomOrCenterFlexRow(grid.Children[0])))
        {
            var overlayPad = new string(' ', (indentLevel + 1) * 4);
            var ov = new StringBuilder();
            ov.AppendLine("Overlay new");
            var ovPadding = new List<string>();
            if (TryEmitThicknessProp(grid, "Padding", "padding", ovPadding))
                ov.AppendLine($"{overlayPad}{ovPadding[0]};");
            if (TryExtractColor(grid, "BackgroundColor", out var ovBg) || TryExtractColor(grid, "Background", out ovBg))
                ov.AppendLine($"{overlayPad}backgroundColor: {ovBg};");
            if (TryExtractFirstNumber(grid, "HeightRequest", out var ovHeight))
                ov.AppendLine($"{overlayPad}height: {ovHeight};");
            if (grid.Attributes.TryGetValue("VerticalOptions", out var ovVOpt))
            {
                var ovV = ovVOpt.StartsWith("End", StringComparison.OrdinalIgnoreCase) ? "end"
                    : ovVOpt.StartsWith("Center", StringComparison.OrdinalIgnoreCase) ? "center"
                    : ovVOpt.StartsWith("Start", StringComparison.OrdinalIgnoreCase) ? "start"
                    : null;
                if (ovV is not null)
                    ov.AppendLine($"{overlayPad}verticalAlignment: #{ovV};");
            }
            var ovCascades = new List<string>();
            AppendCommonVisualProps(grid, ovCascades, diagnostics, ctx);
            AppendHoistedEvents(grid, ovCascades, ctx, prefer: "onTap");
            foreach (var cascade in ovCascades.Where(c =>
                         c.StartsWith("visible:", StringComparison.Ordinal) ||
                         c.StartsWith("onTap:", StringComparison.Ordinal) ||
                         IsGridPlacementCascade(c)))
                ov.AppendLine($"{overlayPad}{cascade};");
            ov.AppendLine($"{overlayPad}add: ({EmitWidgetExpression(grid.Children[0], ctx, diagnostics, indentLevel + 1)});");
            ov.Append($"{overlayPad}yourself");
            return ov.ToString();
        }

        // Auto,*,Auto,Auto (Game of Life) and *,*,* (Calculator) both need equalChildren star/Auto rows.
        var rowWeights = ParseGridRowWeights(grid);
        var useStarRows = rowWeights.Count > 0 && rowWeights.Any(w => w > 0);
        var sb = new StringBuilder();
        sb.AppendLine("VerticalStack new");
        if (useStarRows)
            sb.AppendLine($"{pad}equalChildren: true;");
        if (TryExtractFirstNumber(grid, "RowSpacing", out var rs))
            sb.AppendLine($"{pad}spacing: {rs};");
        else
            sb.AppendLine($"{pad}spacing: 8;");
        var padCascades = new List<string>();
        if (TryEmitThicknessProp(grid, "Padding", "padding", padCascades))
            sb.AppendLine($"{pad}{padCascades[0]};");
        // SampleKeyboard / other Grid styles — keep the panel fill after flattening.
        // StateTrigger / CompareStateTrigger VSM fill (MauiTriggerParityHoister ssBackgroundExpr) wins.
        if (grid.Attributes.TryGetValue("ssBackgroundExpr", out var gridBgExpr) &&
            !string.IsNullOrWhiteSpace(gridBgExpr))
            sb.AppendLine($"{pad}backgroundColor: {gridBgExpr};");
        else if (TryExtractColor(grid, "BackgroundColor", out var gridBg) ||
                 TryExtractColor(grid, "Background", out gridBg))
            sb.AppendLine($"{pad}backgroundColor: {gridBg};");
        if (TryMapAlignment(grid, out var gridAlign))
            sb.AppendLine($"{pad}alignment: #{gridAlign};");
        var flatCascades = new List<string>();
        AppendCommonVisualProps(grid, flatCascades, diagnostics, ctx);
        AppendHoistedEvents(grid, flatCascades, ctx, prefer: "onTap");
        foreach (var cascade in flatCascades)
        {
            if (cascade.StartsWith("enabled:", StringComparison.Ordinal) ||
                cascade.StartsWith("visible:", StringComparison.Ordinal) ||
                cascade.StartsWith("onTap:", StringComparison.Ordinal) ||
                cascade.StartsWith("onLongPress:", StringComparison.Ordinal) ||
                cascade.StartsWith("opacity:", StringComparison.Ordinal) ||
                cascade.StartsWith("height:", StringComparison.Ordinal) ||
                cascade.StartsWith("margin:", StringComparison.Ordinal) ||
                cascade.StartsWith("verticalAlignment:", StringComparison.Ordinal) ||
                IsGridPlacementCascade(cascade))
                sb.AppendLine($"{pad}{cascade};");
        }

        var starColCount = CountStarColumns(grid);
        var rowIndex = 0;
        foreach (var rowGroup in rows)
        {
            // A cell spanning columns overlaps its neighbours, so XAML order (z-order) must survive.
            var rowCells = rowGroup.Any(c => c.GridColumnSpan > 1)
                ? rowGroup.ToList()
                : rowGroup.OrderBy(c => c.GridColumn).ToList();
            // BugSweeper board cell: Board + ribbons + Play again share one Grid cell.
            // CollapseOverlayCells would keep only the last sibling and drop the Board.
            if (rowCells.Count > 1 &&
                rowCells.Select(c => c.GridColumn).Distinct().Count() == 1 &&
                rowCells.Any(c =>
                    c.ElementName.Equals("Board", StringComparison.OrdinalIgnoreCase) ||
                    TreeContainsElement(c, "Board")))
            {
                sb.AppendLine($"{pad}add: ({EmitBugBoardCellOverlay(rowCells, ctx, diagnostics, indentLevel + 1)});");
                rowIndex++;
                continue;
            }

            // Hero banner: decorative Ellipses share the cell with the copy Grid.
            // CollapseOverlayCells would drop the circles.
            if (IsHeroDecorationRow(rowCells))
            {
                var heroExpr = EmitHeroDecorationOverlay(rowCells, ctx, diagnostics, indentLevel + 1);
                if (useStarRows && rowIndex < rowWeights.Count)
                    heroExpr = InjectRowWeight(heroExpr, rowWeights[rowIndex]);
                sb.AppendLine($"{pad}add: ({heroExpr});");
                rowIndex++;
                continue;
            }

            // Calculator display row: history Label + result Label + BoxView share one cell —
            // do not collapse to the last sibling.
            if (rowCells.Count > 1 &&
                rowCells.Select(c => c.GridColumn).Distinct().Count() == 1 &&
                rowCells.Count(c => !IsDecorativeOverlayShape(c)) > 1)
            {
                var stackExpr = EmitStackedGridCell(rowCells, ctx, diagnostics, indentLevel + 1);
                if (useStarRows && rowIndex < rowWeights.Count)
                    stackExpr = InjectRowWeight(stackExpr, rowWeights[rowIndex]);
                sb.AppendLine($"{pad}add: ({stackExpr});");
                rowIndex++;
                continue;
            }

            var orderedCols = CollapseOverlayCells(rowCells);
            string rowExpr;
            if (orderedCols.Count == 1)
            {
                var (primary, glow) = orderedCols[0];
                rowExpr = glow is not null && primary is not null
                    ? EmitStageOverlay(glow, primary, ctx, diagnostics, indentLevel + 1)
                    : EmitWidgetExpression(primary!, ctx, diagnostics, indentLevel + 1);
            }
            else
            {
                var colPad = new string(' ', (indentLevel + 2) * 4);
                var rowSb = new StringBuilder();
                // MAUI *,*,* Grid rows → DockPanel equalChildren (spread), not left-packed HorizontalStack.
                var useEqualCols = starColCount >= 2;
                var colCount = useEqualCols
                    ? Math.Max(starColCount, orderedCols.Max(c => c.Primary?.GridColumn ?? 0) + 1)
                    : orderedCols.Count;
                if (useEqualCols)
                {
                    rowSb.AppendLine("DockPanel new");
                    rowSb.AppendLine($"{colPad}equalChildren: true;");
                    if (TryExtractFirstNumber(grid, "ColumnSpacing", out var csEq))
                        rowSb.AppendLine($"{colPad}spacing: {csEq};");
                    else
                        rowSb.AppendLine($"{colPad}spacing: 8;");
                    var byCol = orderedCols
                        .Select((cell, idx) => (cell, idx))
                        .ToDictionary(
                            t => t.cell.Primary?.GridColumn ?? t.idx,
                            t => t.cell);
                    for (var col = 0; col < colCount; col++)
                    {
                        if (byCol.TryGetValue(col, out var cell))
                        {
                            var cellExpr = cell.StageGlow is not null && cell.Primary is not null
                                ? EmitStageOverlay(cell.StageGlow, cell.Primary, ctx, diagnostics, indentLevel + 2)
                                : EmitWidgetExpression(cell.Primary!, ctx, diagnostics, indentLevel + 2);
                            rowSb.AppendLine($"{colPad}add: ({cellExpr});");
                        }
                        else
                        {
                            rowSb.AppendLine($"{colPad}add: (Label new text: ''; yourself);");
                        }
                    }
                }
                else if (TryEmitAutoStarAutoDockRow(
                             grid, orderedCols, ctx, diagnostics, indentLevel + 2, out var dockRow))
                {
                    // MAUI Auto,*,Auto (avatar | text | chevron) — DockPanel, not a packed stack.
                    rowSb.Append(dockRow);
                }
                else
                {
                    rowSb.AppendLine("HorizontalStack new");
                    if (TryExtractFirstNumber(grid, "ColumnSpacing", out var cs))
                        rowSb.AppendLine($"{colPad}spacing: {cs};");
                    else
                        rowSb.AppendLine($"{colPad}spacing: 8;");
                    foreach (var cell in orderedCols)
                    {
                        var cellExpr = cell.StageGlow is not null && cell.Primary is not null
                            ? EmitStageOverlay(cell.StageGlow, cell.Primary, ctx, diagnostics, indentLevel + 2)
                            : EmitWidgetExpression(cell.Primary!, ctx, diagnostics, indentLevel + 2);
                        rowSb.AppendLine($"{colPad}add: ({cellExpr});");
                    }
                }
                rowSb.Append($"{colPad}yourself");
                rowExpr = rowSb.ToString();
            }

            if (useStarRows && rowIndex < rowWeights.Count)
                rowExpr = InjectRowWeight(rowExpr, rowWeights[rowIndex]);
            sb.AppendLine($"{pad}add: ({rowExpr});");
            rowIndex++;
        }

        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    private static bool IsHeroDecorationGrid(MauiXamlNode grid) =>
        grid.Children.Count > 1 &&
        grid.Children.GroupBy(c => c.GridRow).All(g => IsHeroDecorationRow(g.ToList()));

    private static bool IsHeroDecorationRow(IReadOnlyList<MauiXamlNode> rowCells) =>
        rowCells.Any(IsDecorativeOverlayShape) &&
        !rowCells.Any(IsStageSubject) &&
        rowCells.Count(c => !IsDecorativeOverlayShape(c)) >= 1 &&
        rowCells.Select(c => c.GridColumn).Distinct().Count() == 1;

    /// <summary>
    /// Hero banner Grid: translucent Ellipses behind the copy, clipped by the card.
    /// </summary>
    private static string EmitHeroDecorationOverlay(
        IReadOnlyList<MauiXamlNode> cells,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', indentLevel * 4);
        var sb = new StringBuilder();
        sb.AppendLine("Overlay new");
        foreach (var cell in cells.Where(IsDecorativeOverlayShape))
        {
            var expr = EmitWidgetExpression(cell, ctx, diagnostics, indentLevel + 1);
            sb.AppendLine($"{pad}add: ({expr});");
        }
        foreach (var cell in cells.Where(c => !IsDecorativeOverlayShape(c)))
        {
            var expr = EmitWidgetExpression(cell, ctx, diagnostics, indentLevel + 1);
            sb.AppendLine($"{pad}add: ({expr});");
        }
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    /// <summary>
    /// Same-cell Labels + BoxView (Calculator display) → Overlay so CollapseOverlayCells cannot drop them.
    /// </summary>
    private static string EmitStackedGridCell(
        IReadOnlyList<MauiXamlNode> cells,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel)
    {
        var pad = new string(' ', indentLevel * 4);
        var deeper = new string(' ', (indentLevel + 1) * 4);
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Info,
            cells[0].SourceFile,
            cells[0].Line,
            "Grid.StackedCell",
            "MAUI same-cell Labels/BoxView → Overlay (history + result + rule kept).",
            "Calculator display row uses alignment: #end inside the Overlay."));

        var sb = new StringBuilder();
        sb.AppendLine("Overlay new");
        foreach (var cell in cells)
        {
            var expr = EmitWidgetExpression(cell, ctx, diagnostics, indentLevel + 1);
            sb.AppendLine($"{deeper}add: ({expr});");
        }
        sb.Append($"{pad}yourself");
        return sb.ToString();
    }

    /// <summary>
    /// Parse MAUI <c>RowDefinitions</c> into TalkDSL <c>rowWeight:</c> values:
    /// <c>Auto</c> / absolute → 0; <c>*</c> → 1; <c>2*</c> → 2.
    /// Empty when definitions are missing.
    /// </summary>
    private static List<double> ParseGridRowWeights(MauiXamlNode grid)
    {
        var weights = new List<double>();
        if (!grid.Attributes.TryGetValue("RowDefinitions", out var defs) ||
            string.IsNullOrWhiteSpace(defs))
            return weights;

        foreach (var part in defs.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            if (p.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                weights.Add(0);
                continue;
            }

            if (p.Equals("*", StringComparison.Ordinal) ||
                p.Equals("Star", StringComparison.OrdinalIgnoreCase))
            {
                weights.Add(1);
                continue;
            }

            var starIdx = p.IndexOf('*');
            if (starIdx > 0 &&
                double.TryParse(p[..starIdx], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var w) &&
                w > 0)
            {
                weights.Add(w);
                continue;
            }

            if (p.Contains('*', StringComparison.Ordinal))
            {
                weights.Add(1);
                continue;
            }

            // Absolute pixel rows → content-sized Auto in TalkDSL.
            weights.Add(0);
        }

        return weights;
    }

    private static string InjectRowWeight(string widgetExpr, double weight)
    {
        var w = weight.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var addIdx = widgetExpr.IndexOf("add:", StringComparison.Ordinal);
        if (addIdx >= 0)
        {
            var lineStart = widgetExpr.LastIndexOf('\n', addIdx) + 1;
            var pad = widgetExpr[lineStart..addIdx];
            return widgetExpr.Insert(addIdx, $"rowWeight: {w};\n{pad}");
        }

        var semiIdx = widgetExpr.LastIndexOf("; yourself", StringComparison.Ordinal);
        if (semiIdx >= 0)
            return widgetExpr.Insert(semiIdx, $"; rowWeight: {w}");

        // Leaf widget: `LifeBoard new … yourself` without nested add:.
        var yourselfIdx = widgetExpr.LastIndexOf(" yourself", StringComparison.Ordinal);
        if (yourselfIdx >= 0)
            return widgetExpr[..yourselfIdx].TrimEnd().EndsWith(';')
                ? widgetExpr.Insert(yourselfIdx, $" rowWeight: {w};")
                : widgetExpr.Insert(yourselfIdx, $"; rowWeight: {w};");
        return widgetExpr;
    }

    /// <summary>
    /// Count star-sized columns in <c>ColumnDefinitions</c> (e.g. <c>*, *, *</c> → 3).
    /// Used so remigrate emits <c>DockPanel equalChildren:</c> instead of a left-packed stack.
    /// </summary>
    private static int CountStarColumns(MauiXamlNode grid)
    {
        if (!grid.Attributes.TryGetValue("ColumnDefinitions", out var defs) ||
            string.IsNullOrWhiteSpace(defs))
            return 0;

        var count = 0;
        foreach (var part in defs.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            // Only star tracks participate in equalChildren. Auto,* is icon+text, not 50/50.
            if (p.Contains('*', StringComparison.Ordinal) ||
                p.Equals("Star", StringComparison.OrdinalIgnoreCase))
                count++;
        }
        return count;
    }

    /// <summary>
    /// MAUI <c>Auto,*,Auto</c> (or <c>Auto,*</c> / <c>*,Auto</c>) list rows → DockPanel so the
    /// trailing icon stays at the trailing edge. A HorizontalStack packs the chevron next to text.
    /// </summary>
    private static bool TryEmitAutoStarAutoDockRow(
        MauiXamlNode grid,
        IReadOnlyList<(MauiXamlNode? Primary, MauiXamlNode? StageGlow)> orderedCols,
        PageEmitContext ctx,
        List<MauiMigrationDiagnostic> diagnostics,
        int indentLevel,
        out string expr)
    {
        expr = "";
        if (!grid.Attributes.TryGetValue("ColumnDefinitions", out var defs) ||
            string.IsNullOrWhiteSpace(defs))
            return false;

        var tracks = defs.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .ToList();
        if (tracks.Count < 2 || orderedCols.Count < 2)
            return false;

        static bool IsStar(string t) =>
            t.Contains('*', StringComparison.Ordinal) ||
            t.Equals("Star", StringComparison.OrdinalIgnoreCase);
        static bool IsAuto(string t) =>
            t.Equals("Auto", StringComparison.OrdinalIgnoreCase) ||
            (!IsStar(t) && double.TryParse(t, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _));

        var starIdx = -1;
        for (var i = 0; i < tracks.Count; i++)
        {
            if (!IsStar(tracks[i]))
                continue;
            if (starIdx >= 0)
                return false; // multiple stars → equalChildren path or packed stack
            starIdx = i;
        }
        if (starIdx < 0)
            return false;
        for (var i = 0; i < tracks.Count; i++)
        {
            if (i == starIdx)
                continue;
            if (!IsAuto(tracks[i]))
                return false;
        }

        var byCol = new Dictionary<int, (MauiXamlNode? Primary, MauiXamlNode? StageGlow)>();
        for (var i = 0; i < orderedCols.Count; i++)
        {
            var cell = orderedCols[i];
            var col = cell.Primary?.GridColumn ?? i;
            byCol[col] = cell;
        }

        string CellExpr((MauiXamlNode? Primary, MauiXamlNode? StageGlow) cell) =>
            cell.StageGlow is not null && cell.Primary is not null
                ? EmitStageOverlay(cell.StageGlow, cell.Primary, ctx, diagnostics, indentLevel)
                : EmitWidgetExpression(cell.Primary!, ctx, diagnostics, indentLevel);

        string InjectDock(string widgetExpr, string dock)
        {
            var dockPad = new string(' ', (indentLevel + 1) * 4);
            var nl = widgetExpr.IndexOf('\n');
            if (nl < 0)
            {
                var yourself = widgetExpr.LastIndexOf("yourself", StringComparison.Ordinal);
                return yourself >= 0
                    ? widgetExpr[..yourself] + $"dock: #{dock}; " + widgetExpr[yourself..]
                    : widgetExpr + $" dock: #{dock};";
            }
            return widgetExpr[..nl] + $"\n{dockPad}dock: #{dock};" + widgetExpr[nl..];
        }

        var pad = new string(' ', indentLevel * 4);
        var sb = new StringBuilder();
        sb.AppendLine("DockPanel new");
        if (TryExtractFirstNumber(grid, "ColumnSpacing", out var cs))
            sb.AppendLine($"{pad}spacing: {cs};");
        else
            sb.AppendLine($"{pad}spacing: 14;");

        // Avalonia docks first; fill child last. Left Autos, then right Autos, then star fill.
        // Caller appends the trailing yourself.
        for (var col = 0; col < starIdx; col++)
        {
            if (!byCol.TryGetValue(col, out var cell) || cell.Primary is null)
                continue;
            sb.AppendLine($"{pad}add: ({InjectDock(CellExpr(cell), "left")});");
        }
        for (var col = tracks.Count - 1; col > starIdx; col--)
        {
            if (!byCol.TryGetValue(col, out var cell) || cell.Primary is null)
                continue;
            sb.AppendLine($"{pad}add: ({InjectDock(CellExpr(cell), "right")});");
        }
        if (byCol.TryGetValue(starIdx, out var fill) && fill.Primary is not null)
            sb.AppendLine($"{pad}add: ({CellExpr(fill)});");
        expr = sb.ToString().TrimEnd();
        return true;
    }

    /// <summary>
    /// Shared emit for MAUI <c>Slider</c> / <c>Stepper</c>: value:/min:/max: (+ increment:) + onChange:.
    /// </summary>
    /// <summary><c>Maximum="{Binding TemperatureMaximum}"</c> → model key, when its default is a number.</summary>
    private static string? NumericBoundKey(MauiXamlNode node, string attribute, PageEmitContext ctx)
    {
        if (!node.Bindings.TryGetValue(attribute, out var bind) || bind.Path is "." or "" || bind.Path.Contains('.'))
            return null;
        var prop = ctx.EnsureProperty(bind.Path);
        return double.TryParse(prop.TalkDSLDefault, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
            ? prop.Key
            : null;
    }

    private static void EmitNumericRangeControl(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<string> cascades,
        bool includeIncrement)
    {
        if (node.Bindings.TryGetValue("Value", out var valueBinding) && valueBinding.Path != ".")
        {
            var prop = ctx.EnsureProperty(valueBinding.Path);
            var setterSym = "set" + char.ToUpperInvariant(prop.Key[0]) + (prop.Key.Length > 1 ? prop.Key[1..] : "");
            cascades.Insert(0, $"value: (model at: #{prop.Key})");
            cascades.Add($"onChange: [ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]");
            if (!includeIncrement &&
                !cascades.Any(c => c.StartsWith("sliderKey:", StringComparison.Ordinal)))
                cascades.Add($"sliderKey: #{prop.Key}");
        }
        else if (ctx.HasSliderValueLabel &&
                 !includeIncrement &&
                 node.ElementName.Equals("Slider", StringComparison.OrdinalIgnoreCase))
        {
            // ControlGallery: unbound Slider + Label x:Reference Path=Value.
            cascades.Insert(0, "value: (model at: #value)");
            cascades.Add(
                "onChange: [ :val | dispatch value: #{ #type -> #setValue. #value -> val } ]");
            cascades.Add("sliderKey: #value");
        }
        else if (ctx.HasNamedSliderSource &&
                 !includeIncrement &&
                 node.ElementName.Equals("Slider", StringComparison.OrdinalIgnoreCase))
        {
            var prop = ctx.EnsureProperty("SliderValue");
            prop.TypeName = "double";
            prop.TalkDSLDefault = ctx.NamedSliderDefault;
            ctx.EditableKeys.Add(prop.Key);
            cascades.Insert(0, "value: (model at: #sliderValue)");
            cascades.Add(
                "onChange: [ :val | dispatch value: #{ #type -> #setSliderValue. #value -> val } ]");
            cascades.Add("sliderKey: #sliderValue");
        }
        else if (ctx.HasStepperValueLabel &&
                 includeIncrement &&
                 node.ElementName.Equals("Stepper", StringComparison.OrdinalIgnoreCase))
        {
            // ControlGallery: unbound Stepper + Label x:Reference Path=Value.
            cascades.Insert(0, "value: (model at: #value)");
            cascades.Add(
                "onChange: [ :val | dispatch value: #{ #type -> #setValue. #value -> val } ]");
        }
        else if (TryExtractFirstNumber(node, "Value", out var litValue))
        {
            cascades.Insert(0, $"value: {litValue}");
        }
        else
        {
            cascades.Insert(0, "value: 0");
        }

        if (TryExtractFirstNumber(node, "Minimum", out var min))
            cascades.Add($"min: {min}");
        else if (NumericBoundKey(node, "Minimum", ctx) is { } minKey)
            cascades.Add($"min: (model at: #{minKey})");
        else
            cascades.Add("min: 0");

        if (TryExtractFirstNumber(node, "Maximum", out var max))
            cascades.Add($"max: {max}");
        else if (NumericBoundKey(node, "Maximum", ctx) is { } maxKey)
            cascades.Add($"max: (model at: #{maxKey})");
        else
            cascades.Add("max: 1");

        if (includeIncrement)
        {
            if (TryExtractFirstNumber(node, "Increment", out var inc))
                cascades.Add($"increment: {inc}");
            else
                cascades.Add("increment: 1");
        }
    }

    private static string ResolveTextExpression(MauiXamlNode node, PageEmitContext ctx, string fallback)
    {
        if (node.Bindings.TryGetValue("Text", out var binding))
        {
            if (TryEmitCompareConverterExpr(binding, ctx, out var compareExpr))
                return $"({compareExpr}) asString";

            if (TryEmitDoubleToIntConverterExpr(binding, ctx, out var doubleToIntExpr))
                return doubleToIntExpr;

            if (TryEmitFloatToIntConverterExpr(binding, ctx, out var floatToIntExpr))
                return floatToIntExpr;

            if (TryEmitIntToBoolConverterExpr(binding, ctx, out var intToBoolExpr))
                return intToBoolExpr;

            if (TryEmitIsListNullOrEmptyConverterExpr(binding, ctx, out var listEmptyExpr))
                return listEmptyExpr;

            if (TryEmitIsNullConverterExpr(binding, ctx, out var isNullExpr))
                return isNullExpr;

            if (TryEmitIsStringNullnessConverterExpr(binding, ctx, out var stringNullExpr))
                return stringNullExpr;

            if (TryEmitListToStringConverterExpr(binding, ctx, out var listToStringExpr))
                return listToStringExpr;

            if (TryEmitMathExpressionConverterExpr(node, binding, ctx, out var mathExpr))
                return mathExpr;

            if (TryEmitMultiOrTextCaseConverterExpr(binding, ctx, out var multiExpr))
                return multiExpr;

            if (TryEmitStateToBooleanConverterExpr(binding, ctx, out var stateBoolExpr))
                return stateBoolExpr;

            if (TryEmitStaticBindingText(node, binding, ctx, out var staticText))
                return staticText;
            if (TryEmitBoolObjectText(binding, ctx, out var boolText))
                return boolText;

            var prop = ctx.EnsureProperty(ResolveBindingModelName(binding, ctx));
            // DateTimeOffsetConverter demo Label shows "M/d/yyyy h:mm:ss tt +00:00".
            if (ctx.DateTimeOffsetKeys.Contains(prop.Key))
                return $"((model at: #{prop.Key}) asString asDateTimeOffsetDisplay)";

            // CheckInTimeConverter — DateTime.Parse then HH:mm tt (Booking hotel Information).
            if ((binding.RawExpression ?? "").Contains("CheckInTimeConverter", StringComparison.OrdinalIgnoreCase))
                return $"((model at: #{prop.Key}) asString asCheckInTime)";

            // EnumToIntConverter Label — underlying int (= index in AllStates for IssueState).
            var rawText = binding.RawExpression ?? "";
            if (rawText.Contains("EnumToIntConverter", StringComparison.OrdinalIgnoreCase) ||
                ctx.EnumToIntKeys.Contains(prop.Key))
            {
                ctx.EnumToIntKeys.Add(prop.Key);
                var states = ctx.EnsureProperty("AllStates", isCollection: true);
                states.TalkDSLDefault = "'' mauiIssueStateNames";
                return $"(((model at: #{prop.Key}) asString) enumToIntIn: (model at: #allStates)) asString";
            }

            // x:Reference Slider Value / ProgressBar Progress (+ StringFormat) keep numeric keys.
            var rawBind = binding.RawExpression ?? "";
            var numericRef = rawBind.Contains("x:Reference", StringComparison.OrdinalIgnoreCase) &&
                             (binding.Path.Equals("Value", StringComparison.OrdinalIgnoreCase) ||
                              binding.Path.Equals("Progress", StringComparison.OrdinalIgnoreCase));
            var valExpr = numericRef
                ? $"(model at: #{prop.Key})"
                : $"(model at: #{prop.Key}) asString";

            string textExpr;
            if (!string.IsNullOrEmpty(binding.StringFormat))
            {
                if (binding.Path.Equals("Time", StringComparison.OrdinalIgnoreCase) &&
                    binding.StringFormat.Contains("{0:c}", StringComparison.Ordinal))
                {
                    var timeKey = ResolveBindingModelName(binding, ctx);
                    textExpr = BuildFormattedStringExpression(
                        binding.StringFormat.Replace("{0:c}", "{0}", StringComparison.Ordinal),
                        $"((model at: #{MauiNaming.ToCamelCase(timeKey)}) asTimeSpanC)");
                }
                else
                    textExpr = BuildFormattedStringExpression(binding.StringFormat, valExpr);
            }
            else
            {
                textExpr = valExpr.EndsWith(" asString", StringComparison.Ordinal)
                    ? valExpr
                    : $"{valExpr} asString";
            }

            if (TryBindingFallback(binding, ctx, textExpr, out var fallbackText))
                return fallbackText;
            return textExpr;
        }

        if (node.Attributes.TryGetValue("Text", out var lit))
            return MauiNaming.EscapeSmalltalkString(
                ResolveConstantsLiteral(ResolveMaterialIconLiteral(lit)));

        if (node.Attributes.TryGetValue("Content", out var content))
            return MauiNaming.EscapeSmalltalkString(
                ResolveMaterialIconLiteral(
                    content.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim()));

        return MauiNaming.EscapeSmalltalkString(fallback);
    }

    /// <summary>
    /// MAUI Material Icons font codepoints need that OTF; Live maps common names to Unicode stand-ins.
    /// </summary>
    private static string ResolveMaterialIconLiteral(string lit)
    {
        var m = Regex.Match(
            lit,
            @"\{x:Static\s+[^}]*MaterialIcons\.(?<name>[A-Za-z0-9_]+)\}",
            RegexOptions.IgnoreCase);
        if (!m.Success)
            return lit;

        return m.Groups["name"].Value switch
        {
            "TouchApp" => "👆",
            "PlayArrow" => "▶",
            "Pause" => "⏸",
            "Replay" => "↻",
            "ChevronRight" => "\ue5cc",
            "ShowChart" => "\ue6e1",
            "Link" => "\ue157",
            "AccountTree" => "\ue97a",
            "Style" => "\ue41d",
            "ViewAgenda" => "\ue8e9",
            "Groups" => "\uf233",
            "FindInPage" => "\ue880",
            "Opacity" => "◌",
            "Palette" => "🎨",
            "RotateRight" => "↻",
            "OpenWith" => "⤢",
            "ZoomOutMap" => "⛶",
            // Material Icons Round codepoints (LoginFlow / gallery / PassingData Icon style).
            "Event" => "\ue878",
            "Info" => "\ue88e",
            "Key" => "\ue73c",
            "Mail" => "\ue158",
            "TaskAlt" => "\ue2e6",
            "Schedule" => "\ue8b5",
            "DataObject" => "\uead3",
            "Help" => "\ue887",
            "Share" => "\ue80d",
            "Delete" => "\ue872",
            "Person" => "\ue7fd",
            "Face" => "\ue87c",
            "Pets" => "\ue91d",
            "Backspace" => "\ue14a",
            "ExpandMore" => "\ue5cf",
            "ExpandLess" => "\ue5ce",
            "Calculate" => "\uea5f",
            "LooksOne" => "\ue400",
            "LooksTwo" => "\ue401",
            "Looks3" => "\ue3fb",
            "LooksThree" => "\ue3fb",
            "Looks4" => "\ue3fd",
            "LooksFour" => "\ue3fd",
            "Menu" => "\ue5d2",
            "Tab" => "\ue8d8",
            "WebAsset" => "\ue069",
            "Folder" => "\ue2c7",
            "Layers" => "\ue53b",
            "Article" => "\uef42",
            "SubdirectoryArrowRight" => "\ue5da",
            "Circle" => "\uef4a",
            "Notes" => "\ue26c",
            "ViewList" => "\ue8ef",
            "Widgets" => "\ue75e",
            "AltRoute" => "\uf184",
            "Check" => "\ue5ca",
            "Close" => "\ue5cd",
            _ => "•"
        };
    }

    private static string ResolveConstantsLiteral(string lit)
    {
        return Regex.Replace(
            lit,
            @"\{x:Static\s+[^}]*Constants\.(?<name>[A-Za-z0-9_]+)\}",
            m => m.Groups["name"].Value switch
            {
                "Username" => "Xamarin",
                "Password" => "password",
                _ => m.Value
            },
            RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Seed MVU props for MAUI <c>Picker</c>: EnumToBool platforms, EnumToInt states,
    /// ColorsConverter, or generic ItemsSource.
    /// </summary>
    private static void SeedPickerBindings(MauiXamlNode node, PageEmitContext ctx)
    {
        if (IsEnumPlatformPicker(node))
        {
            var platforms = ctx.EnsureProperty("Platforms", isCollection: true);
            platforms.TalkDSLDefault = "'' mauiDevicePlatformNames";
            var selected = ctx.EnsureProperty(
                node.Bindings.TryGetValue("SelectedItem", out var sel) && sel.Path != "."
                    ? sel.Path
                    : "SelectedPlatform");
            selected.TalkDSLDefault = "'' mauiDefaultDevicePlatform";
            EnsureFlyoutCommand(
                ctx,
                "SelectPlatformCommand",
                "selectPlatform",
                new SetPropertyOp(selected.Key, "(msg at: #value) asString"));
            return;
        }

        if (IsEnumToIntStatePicker(node))
        {
            var allStates = ctx.EnsureProperty("AllStates", isCollection: true);
            allStates.TalkDSLDefault = "'' mauiIssueStateNames";
            var selected = ctx.EnsureProperty(
                node.Bindings.TryGetValue("SelectedIndex", out var idx) && idx.Path != "."
                    ? idx.Path
                    : "SelectedState");
            selected.TalkDSLDefault = "'None'";
            ctx.EnumToIntKeys.Add(selected.Key);
            EnsureFlyoutCommand(
                ctx,
                "SelectStateCommand",
                "selectState",
                new SetPropertyOp(selected.Key, "(msg at: #value) asString"));
            return;
        }

        if (node.Bindings.TryGetValue("ItemsSource", out var itemsBind) && itemsBind.Path != ".")
        {
            ctx.EnsureProperty(itemsBind.Path, isCollection: true);
            if (node.Bindings.TryGetValue("SelectedItem", out var selectedBind) && selectedBind.Path != ".")
            {
                var selected = ctx.EnsureProperty(selectedBind.Path);
                var msg = "select" + char.ToUpperInvariant(selected.Key[0]) + selected.Key[1..];
                EnsureFlyoutCommand(
                    ctx,
                    "Select" + selected.Key + "Command",
                    msg,
                    new SetPropertyOp(selected.Key, "(msg at: #value) asString"));
            }
            return;
        }

        // ControlGallery PickerDemo: inline <Picker.Items><x:String>Aqua</x:String>…
        if (TryGetInlinePickerItems(node, out var inlineItems) && inlineItems.Count > 0)
        {
            SeedInlinePickerColorBox(ctx, inlineItems);
            return;
        }

        // ColorsConverter / unbound Picker — seed color names + metrics.
        var colorNamesFallback = ctx.EnsureProperty("ColorNames", isCollection: true);
        colorNamesFallback.TalkDSLDefault = "'' mauiColorNames";
        var selectedColorFallback = ctx.EnsureProperty("SelectedColor");
        selectedColorFallback.TalkDSLDefault = "'MediumOrchid'";
        var metrics = ctx.EnsureProperty("Metrics");
        metrics.TalkDSLDefault = "'MediumOrchid' colorConverterMetrics";
        var bgFallback = ctx.EnsureProperty("BackgroundColor");
        bgFallback.TalkDSLDefault = "(('MediumOrchid' colorConverterMetrics) at: #hex)";
        EnsureFlyoutCommand(
            ctx,
            "SelectColorCommand",
            "selectColor",
            new SetPropertyOp("selectedColor", "(msg at: #value) asString"),
            new SetPropertyOp("metrics", "((msg at: #value) asString colorConverterMetrics)"),
            new SetPropertyOp("backgroundColor", "((model at: #metrics) at: #hex)"));
    }

    /// <summary>
    /// Templated <c>ListView SelectedItem="{Binding Suggestion, Mode=TwoWay}"</c>: a row tap stores the row
    /// (its <c>#value</c> for <c>{Binding}</c> string rows), flags <c>#selectedItem</c> on the rows when the
    /// template reads it, and applies setter side effects such as
    /// <c>IsNextEnabled = string.IsNullOrEmpty(suggestion) ? false : true;</c>.
    /// </summary>
    private static string? TwoWaySelectedItemMessage(MauiXamlNode node, PageEmitContext ctx)
    {
        if (node.ItemTemplate is null ||
            !node.Bindings.TryGetValue("SelectedItem", out var sel) || sel.Path is "." or "" ||
            !node.Bindings.TryGetValue("ItemsSource", out var items) || items.Path is "." or "")
            return null;
        var itemsKey = ctx.EnsureProperty(items.Path, isCollection: true).Key;
        var selected = ctx.EnsureProperty(sel.Path);
        var msg = "select" + char.ToUpperInvariant(selected.Key[0]) + selected.Key[1..];
        var templateBindings = Descendants(node.ItemTemplate).SelectMany(n => n.Bindings.Values).ToList();
        var stringRows = templateBindings.Any(b => b.Path is "." or "");
        var value = stringRows ? "((msg at: #value) at: #value)" : "(msg at: #value)";
        var ops = new List<MauiActionOp> { new SetPropertyOp(selected.Key, value) };
        if (templateBindings.Any(b => b.Path == "SelectedItem"))
        {
            var same = stringRows ? $"((r at: #value) = {value})" : $"(r = {value})";
            ops.Add(new SetPropertyOp(itemsKey,
                $"((model at: #{itemsKey}) collect: [ :r | r at: #selectedItem putImmutable: {same} ])"));
        }
        foreach (Match side in Regex.Matches(PropertyBlock(ctx.ViewModelText, sel.Path),
                     @"\b(?<p>[A-Z][A-Za-z0-9_]*)\s*=\s*(?:!\s*string\.IsNullOrEmpty\s*\(\s*[A-Za-z_][A-Za-z0-9_]*\s*\)" +
                     @"|string\.IsNullOrEmpty\s*\(\s*[A-Za-z_][A-Za-z0-9_]*\s*\)\s*\?\s*false\s*:\s*true)\s*;"))
        {
            var target = ctx.EnsureProperty(side.Groups["p"].Value, isBoolean: true);
            ops.Add(new SetPropertyOp(target.Key, $"({value} asString isEmpty not)"));
        }
        EnsureFlyoutCommand(ctx, "Select" + selected.Key + "Command", msg, ops.ToArray());
        return msg;
    }

    private static IEnumerable<MauiXamlNode> Descendants(MauiXamlNode node)
    {
        yield return node;
        foreach (var child in node.Children)
        {
            foreach (var d in Descendants(child))
                yield return d;
        }
    }

    /// <summary>Body of <c>public T Name { get …; set { … } }</c> in ViewModel source.</summary>
    private static string PropertyBlock(string code, string propertyName)
    {
        if (string.IsNullOrEmpty(code))
            return "";
        var head = Regex.Match(code, @"\bpublic\s+[A-Za-z_][A-Za-z0-9_<>,\.\?\s]*\s" + Regex.Escape(propertyName) + @"\s*\{");
        if (!head.Success)
            return "";
        var depth = 0;
        for (var i = head.Index + head.Length - 1; i < code.Length; i++)
        {
            if (code[i] == '{')
                depth++;
            else if (code[i] == '}' && --depth == 0)
                return code[(head.Index + head.Length)..i];
        }
        return "";
    }

    private static bool IsEnumPlatformPicker(MauiXamlNode node)
    {
        if (node.Bindings.TryGetValue("ItemsSource", out var items) &&
            items.Path.Contains("Platform", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.Bindings.TryGetValue("SelectedItem", out var selected) &&
            selected.Path.Contains("Platform", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static bool IsEnumToIntStatePicker(MauiXamlNode node)
    {
        if (node.Bindings.TryGetValue("SelectedIndex", out var idx) &&
            (idx.RawExpression ?? "").Contains("EnumToIntConverter", StringComparison.OrdinalIgnoreCase))
            return true;
        if (node.Bindings.TryGetValue("ItemsSource", out var items) &&
            items.Path.Contains("AllStates", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static void EmitPickerCascades(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<string> cascades)
    {
        if (IsEnumPlatformPicker(node))
        {
            var platforms = ctx.EnsureProperty("Platforms", isCollection: true);
            platforms.TalkDSLDefault = "'' mauiDevicePlatformNames";
            var selectedKey = node.Bindings.TryGetValue("SelectedItem", out var sel) && sel.Path != "."
                ? ctx.EnsureProperty(sel.Path).Key
                : ctx.EnsureProperty("SelectedPlatform").Key;
            cascades.Insert(0, "items: (model at: #platforms)");
            cascades.Add($"selectedItem: (model at: #{selectedKey})");
            EnsureFlyoutCommand(
                ctx,
                "SelectPlatformCommand",
                "selectPlatform",
                new SetPropertyOp(selectedKey, "(msg at: #value) asString"));
            cascades.Add(
                "onSelect: [ :item | dispatch value: #{ #type -> #selectPlatform. #value -> item asString } ]");
            return;
        }

        if (IsEnumToIntStatePicker(node))
        {
            var allStates = ctx.EnsureProperty("AllStates", isCollection: true);
            allStates.TalkDSLDefault = "'' mauiIssueStateNames";
            var selectedProp = node.Bindings.TryGetValue("SelectedIndex", out var idx) && idx.Path != "."
                ? ctx.EnsureProperty(idx.Path)
                : ctx.EnsureProperty("SelectedState");
            selectedProp.TalkDSLDefault = "'None'";
            ctx.EnumToIntKeys.Add(selectedProp.Key);
            cascades.Insert(0, "items: (model at: #allStates)");
            cascades.Add($"selectedItem: (model at: #{selectedProp.Key})");
            EnsureFlyoutCommand(
                ctx,
                "SelectStateCommand",
                "selectState",
                new SetPropertyOp(selectedProp.Key, "(msg at: #value) asString"));
            cascades.Add(
                "onSelect: [ :item | dispatch value: #{ #type -> #selectState. #value -> item asString } ]");
            return;
        }

        if (node.Bindings.TryGetValue("ItemsSource", out var itemsBind) && itemsBind.Path != ".")
        {
            var itemsProp = ctx.EnsureProperty(itemsBind.Path, isCollection: true);
            cascades.Insert(0, $"items: (model at: #{itemsProp.Key})");
            if (node.Bindings.TryGetValue("SelectedItem", out var selectedBind) && selectedBind.Path != ".")
            {
                var selected = ctx.EnsureProperty(selectedBind.Path);
                cascades.Add($"selectedItem: (model at: #{selected.Key})");
                var msg = "select" + char.ToUpperInvariant(selected.Key[0]) + selected.Key[1..];
                EnsureFlyoutCommand(
                    ctx,
                    "Select" + selected.Key + "Command",
                    msg,
                    new SetPropertyOp(selected.Key, "(msg at: #value) asString"));
                cascades.Add(
                    $"onSelect: [ :item | dispatch value: #{{ #type -> #{msg}. #value -> item asString }} ]");
            }
            return;
        }

        // Inline Picker.Items (ControlGallery color list) before ColorsConverter fallback.
        if (TryGetInlinePickerItems(node, out var inlineCascades) && inlineCascades.Count > 0)
        {
            SeedInlinePickerColorBox(ctx, inlineCascades);
            cascades.Insert(0, "items: (model at: #colorNames)");
            cascades.Add("selectedItem: (model at: #selectedColor)");
            if (node.Attributes.TryGetValue("Title", out var pickerTitle) &&
                !string.IsNullOrWhiteSpace(pickerTitle))
                cascades.Add($"title: {MauiNaming.EscapeSmalltalkString(pickerTitle.Trim())}");
            cascades.Add(
                "onSelect: [ :item | dispatch value: #{ #type -> #selectColor. #value -> item asString } ]");
            return;
        }

        // ColorsConverter default
        var colorNames = ctx.EnsureProperty("ColorNames", isCollection: true);
        colorNames.TalkDSLDefault = "'' mauiColorNames";
        var selectedColor = ctx.EnsureProperty("SelectedColor");
        selectedColor.TalkDSLDefault = "'MediumOrchid'";
        cascades.Insert(0, "items: (model at: #colorNames)");
        cascades.Add("selectedItem: (model at: #selectedColor)");
        EnsureFlyoutCommand(
            ctx,
            "SelectColorCommand",
            "selectColor",
            new SetPropertyOp("selectedColor", "(msg at: #value) asString"),
            new SetPropertyOp("metrics", "((msg at: #value) asString colorConverterMetrics)"),
            new SetPropertyOp("backgroundColor", "((model at: #metrics) at: #hex)"));
        cascades.Add(
            "onSelect: [ :item | dispatch value: #{ #type -> #selectColor. #value -> item asString } ]");
    }

    private static void SeedInlinePickerColorBox(PageEmitContext ctx, IReadOnlyList<string> inlineItems)
    {
        var colorNames = ctx.EnsureProperty("ColorNames", isCollection: true);
        colorNames.TalkDSLDefault = FormatSmalltalkStringArray(inlineItems);
        var selectedColor = ctx.EnsureProperty("SelectedColor");
        selectedColor.TalkDSLDefault = "''";
        var bg = ctx.EnsureProperty("BackgroundColor");
        bg.TalkDSLDefault = "'#000000'";
        EnsureFlyoutCommand(
            ctx,
            "SelectColorCommand",
            "selectColor",
            new SetPropertyOp("selectedColor", "(msg at: #value) asString"),
            new SetPropertyOp(
                "backgroundColor",
                "(((msg at: #value) asString colorConverterMetrics) at: #hex)"));
    }

    private static bool TryGetInlinePickerItems(MauiXamlNode node, out List<string> items)
    {
        items = new List<string>();
        if (!node.Attributes.TryGetValue("Items", out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;
        foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!string.IsNullOrWhiteSpace(line))
                items.Add(line);
        }
        return items.Count > 0;
    }

    private static string FormatSmalltalkStringArray(IReadOnlyList<string> items)
    {
        var parts = items.Select(MauiNaming.EscapeSmalltalkString);
        return "#(" + string.Join(" ", parts) + ")";
    }

    /// <summary>
    /// Label + DataTrigger with <c>IsEqualConverter</c> / <c>IsNotEqualConverter</c>.
    /// Uses hoisted <see cref="MauiXamlNode.IsEqualBindingPath"/> because Triggers are stripped.
    /// Equal branch = base Text/TextColor; not-equal branch = Triggered setters.
    /// </summary>
    private static bool TryEmitIsEqualTriggerLabel(
        MauiXamlNode node,
        List<string> cascades,
        out string expr)
    {
        expr = "";
        if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
            return false;

        var comparePath = node.IsEqualBindingPath;
        var compareTo = node.IsEqualCompareTo ?? "MAUI";
        var negated = node.IsEqualNegated;

        // Equal → base attrs; not-equal → Triggered setters (same for IsEqual and IsNotEqual samples).
        string equalText = negated ? "No, it does not" : "Yes, it does!";
        string equalColor = negated ? "#FF0000" : "#008000";
        string notEqualText = negated ? "Yes, it does!" : "No, it doesn't";
        string notEqualColor = negated ? "#008000" : "#FF0000";

        // Fallback: Triggers still present (pre-strip / tests).
        if (string.IsNullOrWhiteSpace(comparePath))
        {
            foreach (var child in node.Children)
            {
                if (!child.ElementName.EndsWith("Triggers", StringComparison.OrdinalIgnoreCase) &&
                    !child.ElementName.Equals("Triggers", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (var trigger in child.Children)
                {
                    if (!trigger.ElementName.Equals("DataTrigger", StringComparison.OrdinalIgnoreCase))
                        continue;
                    MauiBinding? bind = null;
                    if (trigger.Bindings.TryGetValue("Binding", out var b))
                        bind = b;
                    var raw = bind?.RawExpression ?? trigger.Attributes.GetValueOrDefault("Binding") ?? "";
                    var isNotEq = raw.Contains("IsNotEqualConverter", StringComparison.OrdinalIgnoreCase);
                    var isEq = raw.Contains("IsEqualConverter", StringComparison.OrdinalIgnoreCase) && !isNotEq;
                    if (!isEq && !isNotEq)
                        continue;
                    negated = isNotEq;
                    comparePath = bind?.Path;
                    var paramMatch = Regex.Match(
                        raw,
                        @"ConverterParameter\s*=\s*\{StaticResource\s+(?<k>[A-Za-z0-9_]+)\}",
                        RegexOptions.IgnoreCase);
                    if (paramMatch.Success)
                        compareTo = paramMatch.Groups["k"].Value;
                    foreach (var setter in trigger.Children.Where(c =>
                                 c.ElementName.Equals("Setter", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (!setter.Attributes.TryGetValue("Property", out var prop)) continue;
                        if (!setter.Attributes.TryGetValue("Value", out var val)) continue;
                        if (prop.Equals("Text", StringComparison.OrdinalIgnoreCase))
                            notEqualText = val;
                        if (prop.Equals("TextColor", StringComparison.OrdinalIgnoreCase))
                            notEqualColor = NormalizeNamedColor(val);
                    }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(comparePath))
            return false;

        if (node.VisualStateSetters.TryGetValue("Triggered", out var triggered))
        {
            if (triggered.TryGetValue("Text", out var t) && !string.IsNullOrWhiteSpace(t))
                notEqualText = t;
            if (triggered.TryGetValue("TextColor", out var tc) && !string.IsNullOrWhiteSpace(tc))
                notEqualColor = NormalizeNamedColor(tc);
        }

        if (node.Attributes.TryGetValue("Text", out var baseText) && !string.IsNullOrWhiteSpace(baseText))
            equalText = baseText;
        if (node.Attributes.TryGetValue("TextColor", out var baseColor) && !string.IsNullOrWhiteSpace(baseColor))
            equalColor = NormalizeNamedColor(baseColor);

        var key = MauiNaming.ToCamelCase(comparePath!);
        var equalTextLit = MauiNaming.EscapeSmalltalkString(equalText);
        var notEqualTextLit = MauiNaming.EscapeSmalltalkString(notEqualText);
        var compareLit = MauiNaming.EscapeSmalltalkString(compareTo);
        var equalColorLit = MauiNaming.EscapeSmalltalkString(equalColor);
        var notEqualColorLit = MauiNaming.EscapeSmalltalkString(notEqualColor);
        var fontSize = cascades.FirstOrDefault(c => c.StartsWith("fontSize:", StringComparison.Ordinal)) ?? "fontSize: 24";

        expr =
            $"Label new text: ((((model at: #{key}) asString) isEqualTo: {compareLit}) ifTrue: [ {equalTextLit} ] ifFalse: [ {notEqualTextLit} ]); " +
            $"alignment: #stretch; {fontSize}; " +
            $"color: ((((model at: #{key}) asString) isEqualTo: {compareLit}) ifTrue: [ {equalColorLit} ] ifFalse: [ {notEqualColorLit} ]); yourself";
        return true;
    }

    private static string NormalizeNamedColor(string val) =>
        val.Equals("Red", StringComparison.OrdinalIgnoreCase) ? "#FF0000" :
        val.Equals("Green", StringComparison.OrdinalIgnoreCase) ? "#008000" :
        val;

    private static bool IsIndexToArrayItemList(MauiXamlNode node)
    {
        if (node.Bindings.TryGetValue("SelectedItem", out var sel) &&
            (sel.RawExpression ?? "").Contains("IndexToArrayItemConverter", StringComparison.OrdinalIgnoreCase))
            return true;
        return node.Attributes.TryGetValue("ItemsSource", out var itemsAttr) &&
               itemsAttr.Contains("StringArray", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// CommunityToolkit <c>IndexToArrayItemConverter</c> CollectionView/ListView:
    /// items from StringArray sample + selectedItem via index ↔ item helpers.
    /// </summary>
    private static bool TryEmitIndexToArrayItemListView(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<string> cascades)
    {
        MauiBinding? selBind = null;
        var selectedRaw = "";
        if (node.Bindings.TryGetValue("SelectedItem", out var sb))
        {
            selBind = sb;
            selectedRaw = sb.RawExpression ?? "";
        }
        if (!selectedRaw.Contains("IndexToArrayItemConverter", StringComparison.OrdinalIgnoreCase) &&
            !(node.Attributes.TryGetValue("ItemsSource", out var itemsAttr) &&
              itemsAttr.Contains("StringArray", StringComparison.OrdinalIgnoreCase)))
            return false;

        var arrayProp = ctx.EnsureProperty("StringArray", isCollection: true);
        arrayProp.TalkDSLDefault =
            "#( 'Value 0' 'Value 1' 'Value 2' 'Value 3' 'Value 4' 'Value 5' 'Value 6' 'Value 7' )";
        var indexProp = ctx.EnsureProperty(
            selBind is { Path: not "." } ? selBind.Path : "SelectedIndex");
        indexProp.TalkDSLDefault = "0";

        EnsureFlyoutCommand(
            ctx,
            "SetSelectedIndexCommand",
            "setSelectedIndex",
            new SetPropertyOp(indexProp.Key, "(msg at: #value) asNumber"));
        EnsureFlyoutCommand(
            ctx,
            "SelectArrayItemCommand",
            "selectArrayItem",
            new SetPropertyOp(
                indexProp.Key,
                $"((msg at: #value) asString arrayItemIndexIn: (model at: #{arrayProp.Key}))"));

        cascades.Insert(0, $"items: (model at: #{arrayProp.Key})");
        cascades.Add(
            $"selectedItem: (((model at: #{indexProp.Key}) asNumber) indexToArrayItem: (model at: #{arrayProp.Key}))");
        cascades.Add("spacing: 0");
        cascades.Add(
            "onSelect: [ :item | dispatch value: #{ #type -> #selectArrayItem. #value -> item asString } ]");
        return true;
    }

    /// <summary>
    /// Sample defaults for ImageResourceConverter properties when VM init is not lowered.
    /// </summary>
    private static string GuessImageResourceDefault(string key, string clrName)
    {
        var blob = key + " " + clrName;
        if (blob.Contains("xamarin", StringComparison.OrdinalIgnoreCase) ||
            blob.Contains("xct", StringComparison.OrdinalIgnoreCase))
            return "'XCT.png'";
        if (blob.Contains("maui", StringComparison.OrdinalIgnoreCase) ||
            blob.Contains("mct", StringComparison.OrdinalIgnoreCase))
            return "'MCT.png'";
        return "'dotnet_bot.png'";
    }

    /// <summary>
    /// Lower CommunityToolkit <c>EnumToBoolConverter</c> IsVisible bindings to
    /// <c>visible: (platform enumToBoolTrueValues: #( ... ))</c>.
    /// </summary>
    private static bool TryEmitEnumToBoolVisibleExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        var looksEnumToBool =
            raw.Contains("EnumToBoolConverter", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("MobileConverter", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("DesktopConverter", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("PlatformConverter", StringComparison.OrdinalIgnoreCase);
        if (!looksEnumToBool)
            return false;

        var trueValues = new List<string>();
        if (raw.Contains("MobileConverter", StringComparison.OrdinalIgnoreCase))
            trueValues.AddRange(["Android", "iOS"]);
        else if (raw.Contains("DesktopConverter", StringComparison.OrdinalIgnoreCase))
            trueValues.AddRange(["MacCatalyst", "WinUI"]);
        else
        {
            var paramMatch = Regex.Match(
                raw,
                @"ConverterParameter\s*=\s*\{x:Static[^}]*\.(?<e>[A-Za-z0-9_]+)\}",
                RegexOptions.IgnoreCase);
            if (paramMatch.Success)
                trueValues.Add(paramMatch.Groups["e"].Value);
            else
            {
                foreach (Match m in Regex.Matches(
                             raw,
                             @"<(?:[\w.]+:)?MyDevicePlatform>(?<e>[A-Za-z0-9_]+)</",
                             RegexOptions.IgnoreCase))
                    trueValues.Add(m.Groups["e"].Value);
            }
        }

        if (trueValues.Count == 0)
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        var listLit = "#( " + string.Join(" ", trueValues.Select(v => $"'{v}'")) + " )";
        expr = $"(((model at: #{prop.Key}) asString) enumToBoolTrueValues: {listLit})";
        return true;
    }

    /// <summary>
    /// Lower CommunityToolkit <c>IntToBoolConverter</c> Text bindings to
    /// <c>(((model at: #number) asNumber) asIntToBool) asString</c>.
    /// </summary>
    private static bool TryEmitIntToBoolConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("IntToBoolConverter", StringComparison.OrdinalIgnoreCase))
            return false;
        var prop = ctx.EnsureProperty(binding.Path);
        expr = $"(((model at: #{prop.Key}) asNumber) asIntToBool) asString";
        return true;
    }

    /// <summary>
    /// Emit Label driven by <c>MultiMathExpressionConverter</c> (sum result or validation trigger).
    /// </summary>
    private static bool TryEmitMultiMathLabel(
        MauiXamlNode node,
        List<string> cascades,
        out string expr)
    {
        expr = "";
        if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.IsNullOrWhiteSpace(node.MultiMathExpression) || node.MultiMathKeys.Count == 0)
            return false;

        var valuesExpr = BuildMultiMathValuesExpr(node.MultiMathKeys);
        var formulaLit = MauiNaming.EscapeSmalltalkString(node.MultiMathExpression!);
        var mathExpr = $"({formulaLit} multiMathValues: {valuesExpr})";

        if (!node.VisualStateSetters.ContainsKey("Triggered"))
        {
            // Sum / numeric result Label.
            expr =
                $"Label new text: ({mathExpr}) asString; alignment: #center; color: #black; yourself";
            return true;
        }

        var trueText = node.Attributes.GetValueOrDefault("Text") ?? "Valid";
        var trueColor = "#008000";
        if (node.Attributes.TryGetValue("TextColor", out var tc) &&
            tc.Equals("Green", StringComparison.OrdinalIgnoreCase))
            trueColor = "#008000";

        var falseText = "Error";
        var falseColor = "#FF0000";
        if (node.VisualStateSetters.TryGetValue("Triggered", out var triggered))
        {
            if (triggered.TryGetValue("Text", out var t) && !string.IsNullOrWhiteSpace(t))
                falseText = t;
            if (triggered.TryGetValue("TextColor", out var ftc) && !string.IsNullOrWhiteSpace(ftc))
                falseColor = NormalizeNamedColor(ftc);
        }

        var whenFalse = node.Attributes.GetValueOrDefault("ssMultiMathTriggerWhenFalse")
            ?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;

        // DataTrigger Value=False → Triggered setters when expression is false.
        var passBranch = whenFalse
            ? $"ifTrue: [ {MauiNaming.EscapeSmalltalkString(trueText)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(falseText)} ]"
            : $"ifTrue: [ {MauiNaming.EscapeSmalltalkString(falseText)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(trueText)} ]";
        var colorBranch = whenFalse
            ? $"ifTrue: [ {MauiNaming.EscapeSmalltalkString(trueColor)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(falseColor)} ]"
            : $"ifTrue: [ {MauiNaming.EscapeSmalltalkString(falseColor)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(trueColor)} ]";

        expr =
            $"Label new text: (({mathExpr}) {passBranch}); alignment: #center; " +
            $"color: (({mathExpr}) {colorBranch}); yourself";
        return true;
    }

    private static string BuildMultiMathValuesExpr(IReadOnlyList<string> keys)
    {
        var valuesExpr = "#( )";
        foreach (var key in keys)
            valuesExpr = $"({valuesExpr} addImmutable: ((model at: #{key}) asNumber))";
        return valuesExpr;
    }

    /// <summary>
    /// Emit Label driven by <c>VariableMultiValueConverter</c> MultiBinding.
    /// </summary>
    private static bool TryEmitVariableMultiLabel(
        MauiXamlNode node,
        List<string> cascades,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        if (!node.ElementName.Equals("Label", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.IsNullOrWhiteSpace(node.VariableMultiCondition) || node.VariableMultiKeys.Count == 0)
            return false;

        foreach (var key in node.VariableMultiKeys)
        {
            if (!ctx.PropsByKey.ContainsKey(key))
            {
                var prop = ctx.EnsureProperty(key);
                prop.TalkDSLDefault = "false";
            }
        }

        var boolExpr = BuildVariableMultiBoolExpr(node);
        expr =
            $"Label new text: ({boolExpr}) asString; color: #black; yourself";
        return true;
    }

    /// <summary>
    /// Emit BoxView/Spacer <c>backgroundColor:</c> from VariableMulti DataTrigger (Red → Green).
    /// </summary>
    private static bool TryEmitVariableMultiBackground(MauiXamlNode node, List<string> cascades)
    {
        if (string.IsNullOrWhiteSpace(node.VariableMultiCondition) || node.VariableMultiKeys.Count == 0)
            return false;

        var boolExpr = BuildVariableMultiBoolExpr(node);
        var falseColor = NormalizeNamedColor(node.Attributes.GetValueOrDefault("BackgroundColor") ?? "Red");
        var trueColor = "#008000";
        if (node.VisualStateSetters.TryGetValue("Triggered", out var triggered) &&
            triggered.TryGetValue("BackgroundColor", out var bg) &&
            !string.IsNullOrWhiteSpace(bg))
            trueColor = NormalizeNamedColor(bg);

        cascades.Add(
            $"backgroundColor: (({boolExpr}) ifTrue: [ {MauiNaming.EscapeSmalltalkString(trueColor)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(falseColor)} ])");
        return true;
    }

    private static string BuildVariableMultiBoolExpr(MauiXamlNode node)
    {
        var valuesExpr = "#( )";
        foreach (var key in node.VariableMultiKeys)
            valuesExpr = $"({valuesExpr} addImmutable: (model at: #{key}))";

        var condition = node.VariableMultiCondition ?? "All";
        if (condition.Equals("Any", StringComparison.OrdinalIgnoreCase))
            return $"({valuesExpr} variableMultiAny)";
        if (condition.Equals("GreaterThan", StringComparison.OrdinalIgnoreCase))
            return $"({valuesExpr} variableMultiGreaterThan: {node.VariableMultiCount})";
        return $"({valuesExpr} variableMultiAll)";
    }

    /// <summary>
    /// Lower <c>StateToBooleanConverter</c> Text bindings (optional StringFormat).
    /// </summary>
    private static bool TryEmitStateToBooleanConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("StateToBooleanConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''")
            prop.TalkDSLDefault = MauiNaming.EscapeSmalltalkString("None");

        var state = "Success";
        var stateMatch = Regex.Match(
            raw,
            @"StateToCompare\s*=\s*(?<v>[A-Za-z0-9_]+)",
            RegexOptions.IgnoreCase);
        if (stateMatch.Success)
            state = stateMatch.Groups["v"].Value;
        else
        {
            var paramMatch = Regex.Match(
                raw,
                @"ConverterParameter\s*=\s*(?<v>'[^']*'|""[^""]*""|[^\s,}]+)",
                RegexOptions.IgnoreCase);
            if (paramMatch.Success)
                state = paramMatch.Groups["v"].Value.Trim('\'', '"');
        }

        var boolExpr =
            $"(((model at: #{prop.Key}) asString) isEqualTo: {MauiNaming.EscapeSmalltalkString(state)})";
        if (!string.IsNullOrEmpty(binding.StringFormat))
            expr = BuildFormattedStringExpression(binding.StringFormat, $"({boolExpr}) asString");
        else
            expr = $"({boolExpr}) asString";
        return true;
    }

    /// <summary>
    /// Lower sample <c>MultiConverter</c> (TextCase Upper → IsNotEqual MAUI) and TextCase-only bindings.
    /// </summary>
    private static bool TryEmitMultiOrTextCaseConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";

        // MultiConverter sample: Upper then IsNotEqual "MAUI" → True/False string.
        if (raw.Contains("MultiConverter", StringComparison.OrdinalIgnoreCase) &&
            !raw.Contains("MultiMath", StringComparison.OrdinalIgnoreCase) &&
            !raw.Contains("VariableMultiValue", StringComparison.OrdinalIgnoreCase) &&
            (raw.Contains("MyMultiConverter", StringComparison.OrdinalIgnoreCase) ||
             raw.Contains("IsNotEqual", StringComparison.OrdinalIgnoreCase) ||
             raw.Contains("MultiParams", StringComparison.OrdinalIgnoreCase)))
        {
            var prop = ctx.EnsureProperty(binding.Path);
            if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''")
                prop.TalkDSLDefault = MauiNaming.EscapeSmalltalkString("Steven");
            expr =
                $"(((((model at: #{prop.Key}) asString) asUppercase) isEqualTo: 'MAUI') not) asString";
            return true;
        }

        // TextCase / UpperCase MultiConverter → uppercase string.
        if (raw.Contains("TextCaseConverter", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("UpperCaseConverter", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("MyUpperCaseConverter", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("UpperCaseParams", StringComparison.OrdinalIgnoreCase))
        {
            var prop = ctx.EnsureProperty(binding.Path);
            expr = $"((model at: #{prop.Key}) asString) asUppercase";
            return true;
        }

        return false;
    }

    /// <summary>
    /// Lower <c>MathExpressionConverter</c> Text bindings (optional FormattedText prefix).
    /// </summary>
    private static bool TryEmitMathExpressionConverterExpr(
        MauiXamlNode node,
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("MathExpressionConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''")
            prop.TalkDSLDefault = "50";

        var formula = "x";
        var paramMatch = Regex.Match(
            raw,
            @"ConverterParameter\s*=\s*(?<v>'[^']*'|""[^""]*""|[^\s,}]+)",
            RegexOptions.IgnoreCase);
        if (paramMatch.Success)
            formula = paramMatch.Groups["v"].Value.Trim('\'', '"');

        var math =
            $"(((model at: #{prop.Key}) asNumber) mathExpression: {MauiNaming.EscapeSmalltalkString(formula)}) asString";
        if (node.Attributes.TryGetValue("Text", out var prefix) &&
            !string.IsNullOrWhiteSpace(prefix) &&
            !prefix.StartsWith('{', StringComparison.Ordinal))
        {
            expr = $"({MauiNaming.EscapeSmalltalkString(prefix)} , {math})";
        }
        else
        {
            expr = math;
        }

        return true;
    }

    /// <summary>
    /// Emit Image/Button <c>source:</c> or <c>imageSource:</c> from stamped <c>GravatarImageSource</c>.
    /// </summary>
    private static bool TryEmitGravatarSource(
        MauiXamlNode node,
        PageEmitContext ctx,
        List<string> cascades,
        string propName = "source")
    {
        if (!node.Attributes.TryGetValue("ssGravatar", out var flag) ||
            !flag.Equals("true", StringComparison.OrdinalIgnoreCase))
            return false;

        var emailPath = node.Attributes.GetValueOrDefault("ssGravatarEmailPath") ?? "Email";
        var defaultPath = node.Attributes.GetValueOrDefault("ssGravatarDefaultPath") ?? "DefaultGravatarSelected";
        var emailProp = ctx.EnsureProperty(emailPath);
        // Empty email keeps Gravatar d= so Default Image visibly switches.
        if (string.IsNullOrWhiteSpace(emailProp.TalkDSLDefault))
            emailProp.TalkDSLDefault = "''";
        var defaultProp = ctx.EnsureProperty(defaultPath);
        if (string.IsNullOrWhiteSpace(defaultProp.TalkDSLDefault) || defaultProp.TalkDSLDefault == "''")
            defaultProp.TalkDSLDefault = MauiNaming.EscapeSmalltalkString("MysteryPerson");

        var itemsProp = ctx.EnsureProperty("DefaultGravatarItems", isCollection: true);
        if (string.IsNullOrWhiteSpace(itemsProp.TalkDSLDefault) || itemsProp.TalkDSLDefault == "#( )")
        {
            itemsProp.TalkDSLDefault =
                "#( 'MysteryPerson' 'FileNotFound' 'Identicon' 'MonsterId' 'Retro' 'Robohash' 'Wavatar' 'Blank' )";
        }

        cascades.Insert(0,
            $"{propName}: (((model at: #{emailProp.Key}) asString) gravatarUrlDefault: ((model at: #{defaultProp.Key}) asString))");
        return true;
    }

    /// <summary>
    /// Lower <c>StringToListConverter</c> ItemsSource bindings to
    /// <c>((model at: #key) asString stringToListSeparators: #( ',' '.' ';' ))</c>.
    /// </summary>
    private static bool TryEmitStringToListConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("StringToListConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path, isCollection: false);
        if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''" ||
            prop.TalkDSLDefault == "#( )")
            prop.TalkDSLDefault = MauiNaming.EscapeSmalltalkString("Item 1,Item 2,Item 3");

        // Sample code-behind: Separators = [",", ".", ";"], SplitOptions = RemoveEmptyEntries.
        var seps = "#( ',' '.' ';' )";
        var sepMatch = Regex.Match(
            raw,
            @"Separators\s*=\s*\[(?<v>[^\]]*)\]",
            RegexOptions.IgnoreCase);
        if (sepMatch.Success)
        {
            var parts = sepMatch.Groups["v"].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => MauiNaming.EscapeSmalltalkString(p.Trim('"', '\'')))
                .Where(p => p.Length > 2)
                .ToList();
            if (parts.Count > 0)
                seps = "#( " + string.Join(" ", parts) + " )";
        }

        expr = $"((model at: #{prop.Key}) asString stringToListSeparators: {seps})";
        return true;
    }

    /// <summary>
    /// Lower <c>ListToStringConverter</c> Text bindings to
    /// <c>((model at: #key) listToStringSeparator: ' ')</c>.
    /// </summary>
    private static bool TryEmitListToStringConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("ListToStringConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path, isCollection: true);
        if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''" ||
            prop.TalkDSLDefault == "#( )")
        {
            prop.TalkDSLDefault = "#( 'This' 'Is' 'The' 'ListToStringConverter' )";
        }

        var sep = " ";
        var paramMatch = Regex.Match(
            raw,
            @"ConverterParameter\s*=\s*(?<v>'[^']*'|""[^""]*""|[^\s,}]+)",
            RegexOptions.IgnoreCase);
        if (paramMatch.Success)
            sep = paramMatch.Groups["v"].Value.Trim('\'', '"');

        expr = $"((model at: #{prop.Key}) listToStringSeparator: {MauiNaming.EscapeSmalltalkString(sep)})";
        return true;
    }

    /// <summary>
    /// Lower IsStringNullOrEmpty / WhiteSpace (+ Not*) Text bindings to bool <c>asString</c>.
    /// </summary>
    private static bool TryEmitIsStringNullnessConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        if (!TryBuildIsStringNullnessBoolExpr(binding, ctx, out var boolExpr))
            return false;
        expr = $"({boolExpr}) asString";
        return true;
    }

    private static bool TryBuildIsStringNullnessBoolExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string boolExpr)
    {
        boolExpr = "";
        var raw = binding.RawExpression ?? "";
        string? unary = null;
        if (raw.Contains("IsStringNotNullOrEmptyConverter", StringComparison.OrdinalIgnoreCase))
            unary = "notNullOrEmpty";
        else if (raw.Contains("IsStringNullOrEmptyConverter", StringComparison.OrdinalIgnoreCase))
            unary = "isNullOrEmpty";
        else if (raw.Contains("IsStringNotNullOrWhiteSpaceConverter", StringComparison.OrdinalIgnoreCase))
            unary = "notNullOrWhiteSpace";
        else if (raw.Contains("IsStringNullOrWhiteSpaceConverter", StringComparison.OrdinalIgnoreCase))
            unary = "isNullOrWhiteSpace";
        if (unary is null)
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        boolExpr = $"((model at: #{prop.Key}) asString) {unary}";
        return true;
    }

    /// <summary>
    /// Lower <c>IsNullConverter</c> / <c>IsNotNullConverter</c> Text bindings to
    /// <c>isNil</c> / <c>notNil</c> (bool <c>asString</c> → True/False).
    /// </summary>
    private static bool TryEmitIsNullConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        var isNotNull = raw.Contains("IsNotNullConverter", StringComparison.OrdinalIgnoreCase);
        var isNull = raw.Contains("IsNullConverter", StringComparison.OrdinalIgnoreCase) && !isNotNull;
        if (!isNotNull && !isNull)
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        expr = isNotNull
            ? $"((model at: #{prop.Key}) notNil) asString"
            : $"((model at: #{prop.Key}) isNil) asString";
        return true;
    }

    /// <summary>
    /// Lower <c>IsListNotNullOrEmptyConverter</c> / <c>IsListNullOrEmptyConverter</c> Text bindings
    /// to <c>notEmpty</c> / <c>isEmpty</c> (bool <c>asString</c> → True/False).
    /// </summary>
    private static bool TryEmitIsListNullOrEmptyConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        var isNotEmpty = raw.Contains("IsListNotNullOrEmptyConverter", StringComparison.OrdinalIgnoreCase);
        var isEmpty = raw.Contains("IsListNullOrEmptyConverter", StringComparison.OrdinalIgnoreCase) &&
                      !isNotEmpty;
        if (!isNotEmpty && !isEmpty)
            return false;

        var prop = ctx.EnsureProperty(binding.Path, isCollection: true);
        if (string.IsNullOrWhiteSpace(prop.TalkDSLDefault) || prop.TalkDSLDefault == "''")
        {
            prop.TalkDSLDefault =
                "#( 'Item 0' 'Item 1' 'Item 2' 'Item 3' 'Item 4' 'Item 5' )";
        }

        expr = isNotEmpty
            ? $"((model at: #{prop.Key}) notEmpty) asString"
            : $"((model at: #{prop.Key}) isEmpty) asString";
        return true;
    }

    /// <summary>
    /// Lower CommunityToolkit <c>DoubleToIntConverter</c> Text bindings to
    /// <c>((model at: #input) asNumber) doubleToIntRatio: N</c>.
    /// </summary>
    private static bool TryEmitDoubleToIntConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("DoubleToIntConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        var ratio = 1.0;
        var paramMatch = Regex.Match(
            raw,
            @"ConverterParameter\s*=\s*(?<num>-?[0-9]+(?:\.[0-9]+)?)",
            RegexOptions.IgnoreCase);
        if (paramMatch.Success &&
            double.TryParse(
                paramMatch.Groups["num"].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedParam))
            ratio = parsedParam;
        else
        {
            var ratioMatch = Regex.Match(
                raw,
                @"Ratio\s*=\s*(?<num>-?[0-9]+(?:\.[0-9]+)?)",
                RegexOptions.IgnoreCase);
            if (ratioMatch.Success &&
                double.TryParse(
                    ratioMatch.Groups["num"].Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var parsedRatio))
                ratio = parsedRatio;
        }

        var ratioLit = ratio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        expr = $"(((model at: #{prop.Key}) asNumber) doubleToIntRatio: {ratioLit}) asString";
        return true;
    }

    /// <summary>
    /// Lower sample <c>FloatToIntConverter</c> Text bindings:
    /// <c>((model at: #red) asNumber) doubleToIntRatio: 255</c>, then StringFormat X2.
    /// </summary>
    private static bool TryEmitFloatToIntConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        if (!raw.Contains("FloatToIntConverter", StringComparison.OrdinalIgnoreCase) &&
            !raw.Contains("floatToInt", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        var ratio = 1.0;
        var paramMatch = Regex.Match(
            raw,
            @"ConverterParameter\s*=\s*(?<num>-?[0-9]+(?:\.[0-9]+)?)",
            RegexOptions.IgnoreCase);
        if (paramMatch.Success &&
            double.TryParse(
                paramMatch.Groups["num"].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedParam))
            ratio = parsedParam;

        var ratioLit = ratio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var intExpr = $"(((model at: #{prop.Key}) asNumber) doubleToIntRatio: {ratioLit})";
        expr = string.IsNullOrEmpty(binding.StringFormat)
            ? intExpr + " asString"
            : BuildFormattedStringExpression(binding.StringFormat, intExpr);
        return true;
    }

    /// <summary>
    /// Lower CommunityToolkit <c>CompareConverter</c> / sample <c>CompareDoubleToColorConverter</c>
    /// bindings to <c>compareConverter:comparingValue:</c> (bool) or
    /// <c>…trueObject:falseObject:</c> (e.g. LightGreen / PaleVioletRed).
    /// </summary>
    private static bool TryEmitCompareConverterExpr(
        MauiBinding binding,
        PageEmitContext ctx,
        out string expr)
    {
        expr = "";
        var raw = binding.RawExpression ?? "";
        // Inline mct:CompareConverter, typed CompareDoubleToColor*, or StaticResource keys used by the sample.
        if (!raw.Contains("CompareConverter", StringComparison.OrdinalIgnoreCase) &&
            !raw.Contains("CompareDoubleToColor", StringComparison.OrdinalIgnoreCase) &&
            !raw.Contains("isLargerThanOneConverter", StringComparison.OrdinalIgnoreCase))
            return false;

        var prop = ctx.EnsureProperty(binding.Path);
        var op = "GreaterOrEqual";
        var opMatch = Regex.Match(
            raw,
            @"ComparisonOperator\s*=\s*(?<op>GreaterOrEqual|Greater|SmallerOrEqual|Smaller|Equal|NotEqual)",
            RegexOptions.IgnoreCase);
        if (opMatch.Success)
            op = opMatch.Groups["op"].Value;

        double comparing = 5;
        var cmpMatch = Regex.Match(
            raw,
            @"ComparingValue\s*=\s*(?:\{StaticResource\s+(?<res>[A-Za-z0-9_]+)\}|(?<num>-?[0-9]+(?:\.[0-9]+)?))",
            RegexOptions.IgnoreCase);
        if (cmpMatch.Success &&
            cmpMatch.Groups["num"].Success &&
            double.TryParse(cmpMatch.Groups["num"].Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            comparing = parsed;
        else if (raw.Contains("ComparingValue=\"5\"", StringComparison.Ordinal) ||
                 raw.Contains("ComparingValue=\"5.0\"", StringComparison.Ordinal) ||
                 raw.Contains("ComparingValue={StaticResource ComparingValue}", StringComparison.OrdinalIgnoreCase))
            comparing = 5;

        var trueObj = TryExtractCompareObject(raw, "TrueObject");
        var falseObj = TryExtractCompareObject(raw, "FalseObject");
        // Resource-based converters (isLargerThanOneConverter) use Greater + LightGreen/PaleVioletRed.
        if (trueObj is null && falseObj is null &&
            raw.Contains("isLargerThanOneConverter", StringComparison.OrdinalIgnoreCase))
        {
            op = "Greater";
            comparing = 5;
            trueObj = "#90EE90";
            falseObj = "#DB7093";
        }

        var valueExpr = $"((model at: #{prop.Key}) asNumber)";
        var cmpLit = comparing.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (trueObj is not null && falseObj is not null)
        {
            expr =
                $"{valueExpr} compareConverter: #{op} comparingValue: {cmpLit} " +
                $"trueObject: {MauiNaming.EscapeSmalltalkString(trueObj)} " +
                $"falseObject: {MauiNaming.EscapeSmalltalkString(falseObj)}";
        }
        else
        {
            expr = $"{valueExpr} compareConverter: #{op} comparingValue: {cmpLit}";
        }

        return true;
    }

    private static string? TryExtractCompareObject(string raw, string key)
    {
        var m = Regex.Match(
            raw,
            key + @"\s*=\s*(?:""(?<q>[^""]+)""|(?<id>LightGreen|PaleVioletRed|Red|Green|Blue|White|Black))",
            RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        if (m.Groups["q"].Success)
            return NormalizeCompareColorName(m.Groups["q"].Value);
        return NormalizeCompareColorName(m.Groups["id"].Value);
    }

    private static string NormalizeCompareColorName(string name)
    {
        if (name.StartsWith('#')) return name;
        return name.ToLowerInvariant() switch
        {
            "lightgreen" => "#90EE90",
            "palevioletred" => "#DB7093",
            "red" => "#FF0000",
            "green" => "#008000",
            "blue" => "#0000FF",
            "white" => "#FFFFFF",
            "black" => "#000000",
            _ => name
        };
    }

    private static string BuildFormattedStringExpression(string format, string argExpr)
    {
        var idx = FindFormatPlaceholder(format, out var closeIdx);
        if (idx < 0 || closeIdx < 0)
            return MauiNaming.EscapeSmalltalkString(UnescapeFormatLiteral(format));

        var placeholder = format[idx..(closeIdx + 1)];
        // MAUI StringFormat='{0:C}' → Number>>asCurrency (en-US $X.XX).
        if (placeholder.Contains(":C", StringComparison.Ordinal))
        {
            var currencyExpr = argExpr.EndsWith(" asString", StringComparison.Ordinal)
                ? argExpr[..^" asString".Length] + " asCurrency"
                : "(" + argExpr + ") asCurrency";
            var prefix = UnescapeFormatLiteral(format[..idx]);
            var suffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
            if (prefix.Length == 0 && suffix.Length == 0)
                return currencyExpr;
            var curParts = new List<string>();
            if (prefix.Length > 0) curParts.Add(MauiNaming.EscapeSmalltalkString(prefix));
            curParts.Add(currencyExpr);
            if (suffix.Length > 0) curParts.Add(MauiNaming.EscapeSmalltalkString(suffix));
            return "(" + string.Join(", ", curParts) + ")";
        }

        // MAUI StringFormat='{0:F1}' → Number>>asFixed1 (Slider value labels).
        if (Regex.IsMatch(placeholder, @":F1\b", RegexOptions.IgnoreCase))
        {
            var fixedExpr = argExpr.EndsWith(" asString", StringComparison.Ordinal)
                ? argExpr[..^" asString".Length] + " asFixed1"
                : "(" + argExpr + ") asFixed1";
            var fPrefix = UnescapeFormatLiteral(format[..idx]);
            var fSuffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
            if (fPrefix.Length == 0 && fSuffix.Length == 0)
                return fixedExpr;
            var fParts = new List<string>();
            if (fPrefix.Length > 0) fParts.Add(MauiNaming.EscapeSmalltalkString(fPrefix));
            fParts.Add(fixedExpr);
            if (fSuffix.Length > 0) fParts.Add(MauiNaming.EscapeSmalltalkString(fSuffix));
            return "(" + string.Join(", ", fParts) + ")";
        }

        // MAUI StringFormat='{0:F2}' → Number>>asFixed2 (FlyoutPage RGB/HSL labels).
        if (Regex.IsMatch(placeholder, @":F2\b", RegexOptions.IgnoreCase))
        {
            var fixed2Expr = argExpr.EndsWith(" asString", StringComparison.Ordinal)
                ? argExpr[..^" asString".Length] + " asFixed2"
                : "(" + argExpr + ") asFixed2";
            var f2Prefix = UnescapeFormatLiteral(format[..idx]);
            var f2Suffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
            if (f2Prefix.Length == 0 && f2Suffix.Length == 0)
                return fixed2Expr;
            var f2Parts = new List<string>();
            if (f2Prefix.Length > 0) f2Parts.Add(MauiNaming.EscapeSmalltalkString(f2Prefix));
            f2Parts.Add(fixed2Expr);
            if (f2Suffix.Length > 0) f2Parts.Add(MauiNaming.EscapeSmalltalkString(f2Suffix));
            return "(" + string.Join(", ", f2Parts) + ")";
        }

        // MAUI StringFormat='{0:X2}' → Number>>asHex2 (RGB FloatToIntConverter labels).
        if (Regex.IsMatch(placeholder, @":X2\b", RegexOptions.IgnoreCase))
        {
            var hexExpr = argExpr.EndsWith(" asString", StringComparison.Ordinal)
                ? argExpr[..^" asString".Length] + " asHex2"
                : "(" + argExpr + ") asHex2";
            var xPrefix = UnescapeFormatLiteral(format[..idx]);
            var xSuffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
            if (xPrefix.Length == 0 && xSuffix.Length == 0)
                return hexExpr;
            var xParts = new List<string>();
            if (xPrefix.Length > 0) xParts.Add(MauiNaming.EscapeSmalltalkString(xPrefix));
            xParts.Add(hexExpr);
            if (xSuffix.Length > 0) xParts.Add(MauiNaming.EscapeSmalltalkString(xSuffix));
            return "(" + string.Join(", ", xParts) + ")";
        }

        if (Regex.IsMatch(placeholder, @":F4\b", RegexOptions.IgnoreCase))
            return WrapFormat(format, idx, closeIdx, FormatNumberExpr(argExpr, "asFixed4"));
        if (Regex.IsMatch(placeholder, @":E7\b", RegexOptions.IgnoreCase))
            return WrapFormat(format, idx, closeIdx, FormatNumberExpr(argExpr, "asScientific7"));
        if (Regex.IsMatch(placeholder, @":N0\b", RegexOptions.IgnoreCase))
            return WrapFormat(format, idx, closeIdx, FormatNumberExpr(argExpr, "asGrouped0"));

        // MAUI StringFormat='{0:P0}' → Number>>asPercent0 (ProgressBar "50% complete").
        if (Regex.IsMatch(placeholder, @":P0\b", RegexOptions.IgnoreCase))
        {
            var pctExpr = argExpr.EndsWith(" asString", StringComparison.Ordinal)
                ? argExpr[..^" asString".Length] + " asPercent0"
                : "(" + argExpr + ") asPercent0";
            var pPrefix = UnescapeFormatLiteral(format[..idx]);
            var pSuffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
            if (pPrefix.Length == 0 && pSuffix.Length == 0)
                return pctExpr;
            var pParts = new List<string>();
            if (pPrefix.Length > 0) pParts.Add(MauiNaming.EscapeSmalltalkString(pPrefix));
            pParts.Add(pctExpr);
            if (pSuffix.Length > 0) pParts.Add(MauiNaming.EscapeSmalltalkString(pSuffix));
            return "(" + string.Join(", ", pParts) + ")";
        }

        var plainPrefix = UnescapeFormatLiteral(format[..idx]);
        var plainSuffix = UnescapeFormatLiteral(format[(closeIdx + 1)..]);
        var parts = new List<string>();
        if (plainPrefix.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(plainPrefix));
        parts.Add(argExpr.EndsWith(" asString", StringComparison.Ordinal) ||
                  argExpr.Contains(" asFixed", StringComparison.Ordinal) ||
                  argExpr.Contains(" asCurrency", StringComparison.Ordinal)
            ? argExpr
            : argExpr + " asString");
        if (plainSuffix.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(plainSuffix));

        return "(" + string.Join(", ", parts) + ")";
    }

    private static int FindFormatPlaceholder(string format, out int closeIdx)
    {
        closeIdx = -1;
        for (var i = 0; i < format.Length; i++)
        {
            if (format[i] != '{')
                continue;
            if (i + 1 < format.Length && format[i + 1] == '{')
            {
                i++;
                continue;
            }
            if (i + 1 < format.Length && format[i + 1] == '0')
            {
                closeIdx = format.IndexOf('}', i);
                return closeIdx < 0 ? -1 : i;
            }
        }
        return -1;
    }

    private static string UnescapeFormatLiteral(string text)
        => text.Replace("{{", "{", StringComparison.Ordinal).Replace("}}", "}", StringComparison.Ordinal);

    private static bool TryResolveExistingCommand(
        PageEmitContext ctx,
        string bindingPath,
        out MauiCommandInfo cmd)
    {
        var leaf = MauiNaming.NormalizeCommandPath(bindingPath);
        var stem = leaf.EndsWith("Command", StringComparison.OrdinalIgnoreCase) && leaf.Length > "Command".Length
            ? leaf[..^"Command".Length]
            : leaf;
        var msg = MauiNaming.CommandToMessageSymbol(leaf);

        if (ctx.CommandsByName.TryGetValue(bindingPath, out cmd!) ||
            ctx.CommandsByName.TryGetValue(leaf, out cmd!) ||
            ctx.CommandsByName.TryGetValue(leaf + "Command", out cmd!) ||
            ctx.CommandsByName.TryGetValue(stem + "Command", out cmd!) ||
            ctx.CommandsByName.TryGetValue("On" + stem + "Command", out cmd!) ||
            ctx.CommandsByName.TryGetValue(msg, out cmd!))
            return true;

        // Match by message symbol (RelayCommand OnFoo → foo after On-strip).
        cmd = ctx.CommandsByName.Values.FirstOrDefault(c =>
            c.MessageSymbol.Equals(msg, StringComparison.OrdinalIgnoreCase) ||
            c.MessageSymbol.Equals(MauiNaming.ToCamelCase("On" + stem), StringComparison.OrdinalIgnoreCase))!;
        return cmd is not null;
    }

    private static void ExpandNestedObjectOps(MauiPageInfo page, PageEmitContext ctx, MauiProjectInfo project)
    {
        if (ctx.PropsByKey.TryGetValue("age", out var ageProp) &&
            (string.IsNullOrWhiteSpace(ageProp.TalkDSLDefault) || ageProp.TalkDSLDefault == "''"))
            ageProp.TalkDSLDefault = "0";

        foreach (var cmd in ctx.CommandsByName.Values)
        {
            for (var i = 0; i < cmd.Operations.Count; i++)
            {
                if (cmd.Operations[i] is SetPropertyOp set && set.TalkDSLExpr.StartsWith("ssNew:", StringComparison.Ordinal))
                {
                    var typeName = set.TalkDSLExpr["ssNew:".Length..];
                    var nested = FindViewModel(project, typeName);
                    var dict = BuildNestedDict(nested, ctx, live: false);
                    cmd.Operations[i] = new SetPropertyOp(set.TargetKey, dict);
                    if (nested is not null)
                    {
                        foreach (var prop in nested.Properties)
                        {
                            if (ctx.PropsByKey.ContainsKey(prop.Key))
                                cmd.Operations.Insert(++i, new SetPropertyOp(prop.Key, prop.TalkDSLDefault));
                        }
                    }
                }
                else if (cmd.Operations[i] is CollectionAddOp add && add.ItemExpr.StartsWith("ssItem:", StringComparison.Ordinal))
                {
                    var nestedKey = add.ItemExpr["ssItem:".Length..];
                    var nestedType = ctx.PropsByKey.TryGetValue(nestedKey, out var nestedProp) ? nestedProp.TypeName : "";
                    var nested = FindViewModel(project, nestedType.Split('.').Last());
                    cmd.Operations[i] = new CollectionAddOp(add.TargetKey, BuildNestedDict(nested, ctx, live: true));
                }
            }
        }
    }

    private static MauiViewModelInfo? FindViewModel(MauiProjectInfo project, string typeName)
        => project.ViewModels.FirstOrDefault(v => v.ClassName.Equals(typeName, StringComparison.OrdinalIgnoreCase));

    private static string BuildNestedDict(MauiViewModelInfo? nested, PageEmitContext ctx, bool live)
    {
        var keys = new List<string>();
        if (nested is not null)
        {
            foreach (var prop in nested.Properties.Where(p => !p.IsCollection))
                keys.Add(prop.Key);
        }
        foreach (var key in new[] { "name", "age", "skills" })
        {
            if (ctx.PropsByKey.ContainsKey(key) && !keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                keys.Add(key);
        }
        if (keys.Count == 0)
            return "#{}";
        var parts = keys.Select(key =>
        {
            if (live && ctx.PropsByKey.ContainsKey(key))
                return $"#{key} -> (model at: #{key})";
            var def = nested?.Properties.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.TalkDSLDefault
                      ?? (key.Equals("age", StringComparison.OrdinalIgnoreCase) ? "0" : "''");
            return $"#{key} -> {def}";
        });
        return "#{ " + string.Join(". ", parts) + " }";
    }

    private static string RewriteNestedCanExecute(string expr, PageEmitContext ctx)
    {
        foreach (var key in new[] { "name", "age", "skills" })
        {
            if (!ctx.PropsByKey.ContainsKey(key)) continue;
            expr = expr.Replace($"at: #{key})", $"at: #{key})", StringComparison.Ordinal);
            expr = Regex.Replace(
                expr,
                @"\(\(model at: #\w+\) at: #" + key + @"\)",
                $"(model at: #{key})");
        }
        return expr;
    }

    private static string ResolveCommandSymbol(string bindingPath, PageEmitContext ctx)
    {
        if (TryResolveExistingCommand(ctx, bindingPath, out var cmd))
            return cmd.MessageSymbol;
        return MauiNaming.CommandToMessageSymbol(MauiNaming.NormalizeCommandPath(bindingPath));
    }

    /// <summary>
    /// Emit <c>padding:</c> / <c>margin:</c> as a single number or a quoted thickness
    /// (<c>'20,0'</c> / <c>'0,110,0,0'</c>) so Live can apply MAUI non-uniform Thickness.
    /// </summary>
    private static bool TryEmitThicknessProp(
        MauiXamlNode node,
        string attrName,
        string talkProp,
        List<string> cascades)
    {
        if (!node.Attributes.TryGetValue(attrName, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;
        raw = raw.Trim();
        if (MauiNaming.HasIntent(raw))
        {
            cascades.Add($"{talkProp}: {MauiNaming.EscapeSmalltalkString(raw)}");
            return true;
        }
        if (raw.StartsWith('{', StringComparison.Ordinal))
            return false;
        var parts = raw.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        if (parts.Length == 1 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            cascades.Add($"{talkProp}: {parts[0]}");
            return true;
        }
        if (parts.All(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
        {
            cascades.Add($"{talkProp}: {MauiNaming.EscapeSmalltalkString(string.Join(",", parts))}");
            return true;
        }
        return false;
    }

    private static bool TryExtractFirstNumber(MauiXamlNode node, string attrName, out string numText)
    {
        numText = string.Empty;
        if (!node.Attributes.TryGetValue(attrName, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;

        // Handle Thickness ("16,12" -> 16) and named FontSize ("Title", "Header", etc.).
        if (attrName.Equals("FontSize", StringComparison.OrdinalIgnoreCase))
        {
            var named = raw.Trim().ToLowerInvariant() switch
            {
                "micro" => "10",
                "small" => "12",
                "body" => "14",
                "default" => "14",
                "medium" => "16",
                "subtitle" => "18",
                "large" => "20",
                "title" => "24",
                "header" => "28",
                _ => null
            };
            if (named is not null)
            {
                numText = named;
                return true;
            }
        }

        if (OnIdiomResolver.IsOnIdiom(raw))
            return attrName is "HeightRequest" or "WidthRequest" or "MaximumWidthRequest" or "MinimumHeightRequest"
                   && OnIdiomResolver.TryNumericIntentExpression(raw, out numText);

        var firstToken = raw.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (firstToken is not null &&
            double.TryParse(firstToken, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
        {
            numText = d == Math.Floor(d)
                ? ((long)d).ToString(CultureInfo.InvariantCulture)
                : d.ToString("0.##", CultureInfo.InvariantCulture);
            return true;
        }

        return false;
    }

    private static bool TryExtractColor(MauiXamlNode node, string attrName, out string talkDSLColor)
    {
        talkDSLColor = string.Empty;
        if (!node.Attributes.TryGetValue(attrName, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;

        raw = raw.Trim();
        if (raw.StartsWith('#'))
        {
            talkDSLColor = MauiNaming.EscapeSmalltalkString(raw);
            return true;
        }

        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "blue", "red", "green", "yellow", "orange", "purple", "pink",
            "gray", "grey", "white", "black", "transparent", "clear",
            "cyan", "teal", "indigo", "mint", "brown"
        };
        if (known.Contains(raw))
        {
            talkDSLColor = "#" + raw.ToLowerInvariant();
            return true;
        }

        talkDSLColor = MauiNaming.EscapeSmalltalkString(raw);
        return true;
    }

    private static EmitOutput EmitCodeOnlyClassHierarchy(
        MauiProjectInfo project,
        MauiCodeOnlyClassHierarchyInfo info)
    {
        var className = project.ProjectName.EndsWith("App", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "App";
        var manifestClassName = project.ProjectName.EndsWith("Project", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "Project";

        string ThemeColor(string lightKey, string darkKey, string fallbackLight, string fallbackDark)
        {
            var light = project.StyleCatalog is not null &&
                        project.StyleCatalog.TryResolveColorToken(lightKey, out var lh)
                ? lh
                : fallbackLight;
            var dark = project.StyleCatalog is not null &&
                       project.StyleCatalog.TryResolveColorToken(darkKey, out var dh)
                ? dh
                : fallbackDark;
            return $"{{AppThemeBinding Light={light}, Dark={dark}}}";
        }

        var pageBg = ThemeColor("BackgroundLight", "BackgroundDark", "#F6F5FA", "#0F0E14");
        var surfaceBg = ThemeColor("SurfaceLight", "SurfaceDark", "#FFFFFF", "#1D1B27");
        var outlineColor = ThemeColor("OutlineLight", "OutlineDark", "#E3E0EC", "#353146");
        var primaryColor = ThemeColor("PrimaryLight", "PrimaryDark", "#512BD4", "#A893FF");
        var textPrimary = ThemeColor("TextPrimaryLight", "TextPrimaryDark", "#17151F", "#F4F2FA");
        var textSecondary = ThemeColor("TextSecondaryLight", "TextSecondaryDark", "#5B5670", "#ADA8BF");

        var sb = new StringBuilder();
        sb.AppendLine($"\"Migrated from MAUI code-only reflection page: {info.SourceFile}\"");
        sb.AppendLine("\"Hierarchy entries were pre-extracted at migration time from Microsoft.Maui.Controls so all TalkDSL hosts and Native AOT targets run without runtime reflection.\"");
        sb.AppendLine($"SmalltalkMVUApp subclass: #{className}");
        sb.AppendLine("    instanceVariableNames: ''");
        sb.AppendLine("    classVariableNames: ''.");
        sb.AppendLine();

        sb.AppendLine($"{className} >> init [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    ^ #{");
        sb.AppendLine($"        #entries -> self hierarchyEntries");
        sb.AppendLine("    }");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{className} >> update: msg model: model [");
        sb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        sb.AppendLine("    ^ msg match: #{");
        sb.AppendLine("        #_ -> [ model ]");
        sb.AppendLine("    }");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{className} >> view: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | entries header listSurface |");
        sb.AppendLine("    entries := (model at: #entries) ifNil: [ self hierarchyEntries ].");
        sb.AppendLine("    header := VerticalStack new");
        sb.AppendLine("        rowWeight: 0;");
        sb.AppendLine("        spacing: 6;");
        sb.AppendLine($"        add: (Label new text: {MauiNaming.EscapeSmalltalkString(info.Eyebrow)}; fontFamily: 'InterSemiBold'; fontSize: 12; characterSpacing: 1.2; color: {MauiNaming.EscapeSmalltalkString(primaryColor)}; yourself);");
        sb.AppendLine($"        add: (Label new text: {MauiNaming.EscapeSmalltalkString(info.Title)}; fontFamily: 'InterBold'; fontSize: 28; color: {MauiNaming.EscapeSmalltalkString(textPrimary)}; yourself);");
        sb.AppendLine($"        add: (Label new text: {MauiNaming.EscapeSmalltalkString(info.Lead)}; fontFamily: 'InterRegular'; fontSize: 16; color: {MauiNaming.EscapeSmalltalkString(textSecondary)}; wrap: true; yourself);");
        sb.AppendLine("        add: (self legendBar: (entries size));");
        sb.AppendLine("        yourself.");
        sb.AppendLine("    listSurface := Card new");
        sb.AppendLine("        rowWeight: 1;");
        sb.AppendLine("        padding: 0;");
        sb.AppendLine("        cornerRadius: 24;");
        sb.AppendLine("        borderThickness: 1;");
        sb.AppendLine($"        borderColor: {MauiNaming.EscapeSmalltalkString(outlineColor)};");
        sb.AppendLine($"        backgroundColor: {MauiNaming.EscapeSmalltalkString(surfaceBg)};");
        sb.AppendLine("        add: (ScrollView new");
        sb.AppendLine("            add: (self typeListView: entries);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself.");
        sb.AppendLine("    ^ VerticalStack new");
        sb.AppendLine("        equalChildren: true;");
        sb.AppendLine("        spacing: 16;");
        sb.AppendLine("        padding: '20,16,20,24';");
        sb.AppendLine($"        backgroundColor: {MauiNaming.EscapeSmalltalkString(pageBg)};");
        sb.AppendLine("        add: header;");
        sb.AppendLine("        add: listSurface;");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{className} >> legendBar: typeCount [");
        sb.AppendLine("    <protocol: 'mvu'>");
        sb.AppendLine("    | abstractPill otherPill countLabel |");
        sb.AppendLine("    abstractPill := Card new");
        sb.AppendLine("        padding: '12,5';");
        sb.AppendLine("        cornerRadius: 14;");
        sb.AppendLine("        borderThickness: 1;");
        sb.AppendLine($"        borderColor: {MauiNaming.EscapeSmalltalkString(outlineColor)};");
        sb.AppendLine($"        backgroundColor: {MauiNaming.EscapeSmalltalkString(surfaceBg)};");
        sb.AppendLine("        margin: '0,4,8,4';");
        sb.AppendLine($"        add: (Label new text: {MauiNaming.EscapeSmalltalkString(info.AbstractLegend)}; fontFamily: 'InterSemiBold'; fontSize: 13; color: {MauiNaming.EscapeSmalltalkString(primaryColor)}; yourself);");
        sb.AppendLine("        yourself.");
        sb.AppendLine("    otherPill := Card new");
        sb.AppendLine("        padding: '12,5';");
        sb.AppendLine("        margin: '0,4,8,4';");
        sb.AppendLine("        cornerRadius: 14;");
        sb.AppendLine("        borderThickness: 1;");
        sb.AppendLine($"        borderColor: {MauiNaming.EscapeSmalltalkString(outlineColor)};");
        sb.AppendLine($"        backgroundColor: {MauiNaming.EscapeSmalltalkString(surfaceBg)};");
        sb.AppendLine($"        add: (Label new text: {MauiNaming.EscapeSmalltalkString(info.OtherLegend)}; fontFamily: 'InterRegular'; fontSize: 13; color: {MauiNaming.EscapeSmalltalkString(textPrimary)}; yourself);");
        sb.AppendLine("        yourself.");
        sb.AppendLine("    countLabel := Label new");
        sb.AppendLine("        text: ((typeCount asString) , ' types');");
        sb.AppendLine("        fontFamily: 'InterRegular';");
        sb.AppendLine("        fontSize: 13;");
        sb.AppendLine($"        color: {MauiNaming.EscapeSmalltalkString(textSecondary)};");
        sb.AppendLine("        margin: '4,4,0,4';");
        sb.AppendLine("        yourself.");
        sb.AppendLine("    ^ WrapStack new");
        sb.AppendLine("        spacing: 8;");
        sb.AppendLine("        margin: '0,6,0,0';");
        sb.AppendLine("        add: abstractPill;");
        sb.AppendLine("        add: otherPill;");
        sb.AppendLine("        add: countLabel;");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{className} >> typeListView: entries [");
        sb.AppendLine("    <protocol: 'mvu'>");
        sb.AppendLine("    ^ entries inject: (VerticalStack new padding: '20,16'; spacing: 6; yourself) into: [ :stack :entry |");
        sb.AppendLine("        stack add: (self typeRow: entry); yourself");
        sb.AppendLine("    ]");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{className} >> typeRow: entry [");
        sb.AppendLine("    <protocol: 'mvu'>");
        sb.AppendLine("    | name level isAbstract indent |");
        sb.AppendLine("    name := (entry at: 1) asString.");
        sb.AppendLine("    level := entry at: 2.");
        sb.AppendLine("    isAbstract := (entry at: 3) == true.");
        sb.AppendLine("    indent := ((level * 20) asString) , ',0,0,0'.");
        sb.AppendLine("    ^ Label new");
        sb.AppendLine("        text: name;");
        sb.AppendLine("        fontSize: 15;");
        sb.AppendLine("        margin: indent;");
        sb.AppendLine("        fontFamily: (isAbstract ifTrue: [ 'InterSemiBold' ] ifFalse: [ 'InterRegular' ]);");
        sb.AppendLine($"        color: (isAbstract ifTrue: [ {MauiNaming.EscapeSmalltalkString(primaryColor)} ] ifFalse: [ {MauiNaming.EscapeSmalltalkString(textPrimary)} ]);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{className} >> hierarchyEntries [");
        sb.AppendLine("    <protocol: 'mvu'>");
        sb.AppendLine("    ^ #(");
        foreach (var entry in info.Entries)
        {
            var isAbs = entry.IsAbstract ? "true" : "false";
            sb.AppendLine($"        #({MauiNaming.EscapeSmalltalkString(entry.Name)} {entry.Level} {isAbs})");
        }
        sb.AppendLine("    )");
        sb.AppendLine("]");

        return new EmitOutput(
            sb.ToString(),
            EmitProjectManifest(project.ProjectName, manifestClassName, className),
            className,
            manifestClassName,
            1,
            0,
            10 + info.Entries.Count);
    }

    private static string EmitProjectManifest(string projectName, string manifestClassName, string entryClassName)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"TalkDSLProject subclass: #{manifestClassName}");
        sb.AppendLine("    instanceVariableNames: ''");
        sb.AppendLine("    classVariableNames: ''.");
        sb.AppendLine();
        sb.AppendLine($"{manifestClassName} class >> spec [");
        sb.AppendLine("    <protocol: 'project-spec'>");
        sb.AppendLine("    ^ #{");
        sb.AppendLine($"        #name -> {MauiNaming.EscapeSmalltalkString(projectName)}.");
        sb.AppendLine($"        #entryClass -> #{entryClassName}.");
        sb.AppendLine("        #packages -> #( ).");
        sb.AppendLine("        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).");
        sb.AppendLine("        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).");
        sb.AppendLine("        #interopLibraries -> #( ).");
        sb.AppendLine("        #assets -> #( )");
        sb.AppendLine("    }");
        sb.AppendLine("]");
        return sb.ToString();
    }
}
