namespace St2Native.Core.Migration.Maui;

public enum MauiDiagnosticSeverity
{
    Info,
    Warning,
    Gap
}

public enum MauiGapCategory
{
    Effect,
    Behavior,
    HandlerOrControl,
    NuGet,
    Platform,
    Other
}

public enum FlyoutMigrationMode
{
    Deterministic,
    FlyoutAgent
}

public sealed record FlyoutRouteReason(string Code, string Source, string Message, bool BlocksDeterministic);

public sealed record FlyoutRouteDecision(
    FlyoutMigrationMode Mode,
    IReadOnlyList<FlyoutRouteReason> Reasons,
    bool AppliesToFlyout);

/// <summary>Copy-pasteable TalkDSL stubs for a migration gap.</summary>
public sealed record MauiGapSuggestion(
    MauiGapCategory Category,
    string SuggestedSmalltalk,
    string SuggestedHostNotes,
    string? SuggestedInterop = null,
    string? AgentPrompt = null);

public sealed record MauiMigrationDiagnostic(
    MauiDiagnosticSeverity Severity,
    string SourceFile,
    int? Line,
    string Subject,
    string Message,
    string? Suggestion = null,
    MauiGapSuggestion? GapSuggestion = null);

public sealed record MauiBinding(
    string Path,
    string? StringFormat,
    string? Mode,
    string RawExpression);

public sealed class MauiXamlNode
{
    public string ElementName { get; set; } = string.Empty;
    public string SourceFile { get; set; } = string.Empty;
    public int Line { get; set; }
    public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, MauiBinding> Bindings { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<MauiXamlNode> Children { get; } = new();
    public int GridRow { get; set; }
    public int GridColumn { get; set; }
    public int GridRowSpan { get; set; } = 1;
    public int GridColumnSpan { get; set; } = 1;
    public bool HasItemTemplate { get; set; }

    /// <summary>CollectionView/ListView item template root (DataTemplate unwrapped).</summary>
    public MauiXamlNode? ItemTemplate { get; set; }

    /// <summary>DataTemplateSelector InvalidTemplate visual. Valid template stays on <see cref="ItemTemplate"/>.</summary>
    public MauiXamlNode? InvalidItemTemplate { get; set; }

    /// <summary>Year threshold from <c>DateOfBirth.Year &gt;= N</c> in the selector.</summary>
    public int? TemplateSelectorMinYear { get; set; }

    /// <summary>Item key holding the birth year, typically <c>dateOfBirthYear</c>.</summary>
    public string? TemplateSelectorYearKey { get; set; }

    /// <summary>Literal <c>x:Array</c> rows from <c>CollectionView.ItemsSource</c>.</summary>
    public List<Dictionary<string, string>> StaticItems { get; } = new();

    /// <summary>CollectionView.Header visual root.</summary>
    public MauiXamlNode? Header { get; set; }

    /// <summary>CollectionView.Footer visual root.</summary>
    public MauiXamlNode? Footer { get; set; }

    /// <summary>Visual-state key on the MVU model when VSM was hoisted for this control.</summary>
    public string? VisualStateModelKey { get; set; }

    /// <summary>VSM state name → visual attribute overrides (already resolved).</summary>
    public Dictionary<string, Dictionary<string, string>> VisualStateSetters { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Event name on the TalkDSL widget (onTap/onChange/onSelect) → command message symbol.</summary>
    public Dictionary<string, string> HoistedEventCommands { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Host chrome animations from AnimationBehavior (animateOnTap / animateOnFocus / animateOnBlur / animate).
    /// </summary>
    public Dictionary<string, MauiAnimationSpec> HoistedAnimations { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Register for <c>Cmd animate: #key</c> (AnimateCommand OneWayToSource).</summary>
    public string? AnimationKey { get; set; }

    /// <summary>When set, <c>animateOnTap:</c> is gated by this boolean model key (Switch-bound AnimateOnTap).</summary>
    public string? AnimateOnTapGateKey { get; set; }

    /// <summary>
    /// Label DataTrigger with <c>IsEqualConverter</c> / <c>IsNotEqualConverter</c>:
    /// binding path compared via <c>isEqualTo:</c>. Stamped before Triggers are stripped.
    /// </summary>
    public string? IsEqualBindingPath { get; set; }

    /// <summary>ConverterParameter / StaticResource value for <see cref="IsEqualBindingPath"/>.</summary>
    public string? IsEqualCompareTo { get; set; }

    /// <summary>True when the DataTrigger used <c>IsNotEqualConverter</c> (invert equality).</summary>
    public bool IsEqualNegated { get; set; }

    /// <summary>Model key for a boolean DataTrigger (Value="True" / "False") without a converter.</summary>
    public string? DataTriggerBoolModelKey { get; set; }

    /// <summary>Expected boolean value for <see cref="DataTriggerBoolModelKey"/>.</summary>
    public bool DataTriggerBoolExpected { get; set; } = true;

    /// <summary>
    /// DataTriggers whose Value is an enum member (<c>{x:Static controls:VideoStatus.Playing}</c>):
    /// each applies its setters while <c>(model at: #ModelKey) == #member</c>. Several may share a node.
    /// </summary>
    public List<MauiEnumDataTrigger> EnumDataTriggers { get; } = new();

    /// <summary>
    /// <c>MultiMathExpressionConverter</c> formula (e.g. <c>x0 + x1 + x2</c>) from MultiBinding.
    /// </summary>
    public string? MultiMathExpression { get; set; }

    /// <summary>CamelCase model keys for MultiMath MultiBinding paths (order = x0, x1, …).</summary>
    public List<string> MultiMathKeys { get; } = new();

    /// <summary>
    /// <c>VariableMultiValueConverter</c> condition: <c>All</c>, <c>Any</c>, or <c>GreaterThan</c>.
    /// </summary>
    public string? VariableMultiCondition { get; set; }

    /// <summary>Count threshold for <c>GreaterThan</c> (sample uses 2).</summary>
    public int VariableMultiCount { get; set; } = 2;

    /// <summary>CamelCase bool model keys for VariableMulti MultiBinding paths.</summary>
    public List<string> VariableMultiKeys { get; } = new();
}

/// <summary>Declarative Live/host animation for migrated AnimationBehavior AnimationType.</summary>
public sealed class MauiAnimationSpec
{
    public string Kind { get; set; } = "scalePulse"; // scalePulse | scaleTo | fadePulse | slideUp | slideDown | colorTo
    public double To { get; set; } = 1.2;
    public int Ms { get; set; } = 100;
    /// <summary>Optional MAUI TouchBehavior <c>PressedOpacity</c> held with scale.</summary>
    public double? Opacity { get; set; }
    /// <summary>Optional MAUI <c>Easing</c> name (Linear, BounceIn, CubicOut, …) for host <c>ApplyEasing</c>.</summary>
    public string? Easing { get; set; }

    public string ToSmalltalkDict()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var opacityPart = Opacity is double o
            ? $". #opacity -> {o.ToString(inv)}"
            : "";
        var easingPart = !string.IsNullOrWhiteSpace(Easing)
            ? $". #easing -> #{Easing.Trim().TrimStart('#')}"
            : "";
        return $"#{{ #kind -> #{Kind}. #to -> {To.ToString(inv)}. #ms -> {Ms}{opacityPart}{easingPart} }}";
    }
}

/// <summary>Record of a Behavior/Effect/VSM/Trigger/gesture lowered onto the ViewModel.</summary>
public sealed class MauiHoistedInteraction
{
    public string Kind { get; set; } = string.Empty; // Behavior | Effect | VisualState | Trigger | Gesture
    public string SourceType { get; set; } = string.Empty;
    public string SourceFile { get; set; } = string.Empty;
    public int Line { get; set; }
    public string? ControlElement { get; set; }
    public string? ModelKey { get; set; }
    public string? MessageSymbol { get; set; }
    public string Summary { get; set; } = string.Empty;
    public bool IsStubGap { get; set; }
    public MauiGapSuggestion? GapSuggestion { get; set; }
}

public sealed class MauiStateProperty
{
    public string ClrName { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string TypeName { get; set; } = "string";
    public bool IsCollection { get; set; }
    public string TalkDSLDefault { get; set; } = "''";
    public string SourceFile { get; set; } = string.Empty;
    public int Line { get; set; }
}

public abstract record MauiActionOp;

public sealed record SetPropertyOp(string TargetKey, string TalkDSLExpr) : MauiActionOp;

public sealed record IncrementPropertyOp(string TargetKey, string DeltaExpr, bool Subtract) : MauiActionOp;

public sealed record ToggleBoolOp(string TargetKey) : MauiActionOp;

public sealed record CollectionAddOp(string TargetKey, string ItemExpr) : MauiActionOp;

public sealed record CollectionRemoveAtOp(string TargetKey, string IndexExpr, bool IsLast) : MauiActionOp;

/// <summary>
/// <c>People.Remove(People.FirstOrDefault(p =&gt; p.Name.Equals(name)))</c> —
/// drop the first item whose field equals the command parameter.
/// </summary>
public sealed record CollectionRemoveMatchingOp(string TargetKey, string FieldKey, string ValueExpr) : MauiActionOp;

/// <summary>
/// <c>Employees.Remove(employee as Person)</c> — drop the row equal to the command parameter.
/// </summary>
public sealed record CollectionRemoveItemOp(string TargetKey, string ValueExpr) : MauiActionOp;

/// <summary>MAUI <c>if (cond) { mutations }</c> that does not return early.</summary>
public sealed record ConditionalMutationOp(string ConditionExpr, List<MauiActionOp> ThenOps) : MauiActionOp;

public sealed record CollectionClearOp(string TargetKey) : MauiActionOp;

public sealed record GuardReturnIfEmptyOp(string PropertyKey) : MauiActionOp;

public sealed record DelayCmdOp(
    string DelayMsExpr,
    string KeySymbol,
    string CompletionMsgSymbol,
    List<MauiActionOp> FollowUpOps) : MauiActionOp;

public sealed record HttpGetCmdOp(
    string UrlExpr,
    string KeySymbol,
    string? ResultTargetKey,
    string? ErrorTargetKey,
    string? StatusTargetKey,
    string LoadedMsgSymbol,
    string FailedMsgSymbol,
    bool AsBytes = false,
    string? BusyFlagKey = null,
    string? SuccessLabelKey = null,
    string? SuccessLabelExpr = null) : MauiActionOp;

public sealed record UnsupportedStatementOp(string RawCSharp, string Reason, int Line) : MauiActionOp;

public sealed record NativeChromeOp(string RouteExpr) : MauiActionOp;

/// <summary>
/// MVVM <c>NavigationService.NavigateToAsync&lt;TViewModel&gt;()</c> (eShop/SmartHotel style).
/// <see cref="MauiProjectScanner"/> resolves it to a <c>#stack</c> push once pages are known.
/// </summary>
public sealed record PushPageOp(string TargetType, string RawCSharp, int Line) : MauiActionOp;

/// <summary>MVVM <c>NavigationService.NavigateBackAsync()</c> / <c>Navigation.PopAsync()</c> inside a command.</summary>
public sealed record PopPageOp(string RawCSharp, int Line) : MauiActionOp;

/// <summary>
/// A complete, already-translated <c>update:model:</c> branch body plus follow-up branches
/// (async completions) for logic lowered from C# by <see cref="MauiServiceLowering"/>.
/// </summary>
public sealed record RawBranchOp(string Body, IReadOnlyList<(string Symbol, string Body)> FollowUps) : MauiActionOp;

/// <summary>Host plays the widget registered under <see cref="AnimationKey"/> via <c>Cmd animate:</c>.</summary>
public sealed record AnimateCmdOp(string AnimationKey) : MauiActionOp;

public sealed class MauiCommandInfo
{
    public string CommandName { get; set; } = string.Empty;
    public string MessageSymbol { get; set; } = string.Empty;
    public string MethodName { get; set; } = string.Empty;
    public bool IsAsync { get; set; }
    public string? ParameterName { get; set; }
    public List<MauiActionOp> Operations { get; } = new();
    /// <summary>TalkDSL boolean for MAUI <c>Command</c> <c>canExecute</c>. Null when the command always runs.</summary>
    public string? CanExecuteExpr { get; set; }
    public string SourceFile { get; set; } = string.Empty;
    public int Line { get; set; }
}

public sealed class MauiViewModelInfo
{
    public string ClassName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public List<MauiStateProperty> Properties { get; } = new();
    public List<MauiCommandInfo> Commands { get; } = new();
    public List<MauiHoistedInteraction> HoistedInteractions { get; } = new();
    /// <summary>Extra methods for the emitted app class; <c>{cls}</c> is replaced by its name.</summary>
    public List<string> HelperMethods { get; } = new();
    /// <summary>Command started by <c>init</c> (e.g. a refresh on first appearance).</summary>
    public string? InitCmdExpr { get; set; }
    /// <summary>Translated body for the page's CollectionView selection message (<c>item</c> is the row).</summary>
    public string? SelectionBranchBody { get; set; }
}

public sealed record MauiEnumDataTrigger(string ModelKey, string Member, Dictionary<string, string> Setters);

/// <summary>A <c>ToolbarItem</c>: icon (or text) bound to a view-model command path.</summary>
public sealed record MauiToolbarItem(string Text, string? Icon, string? CommandPath);

public sealed class MauiPageInfo
{
    public string PageName { get; set; } = string.Empty;
    public string AppClassName { get; set; } = string.Empty;
    public string XamlFilePath { get; set; } = string.Empty;
    public string? CodeBehindFilePath { get; set; }
    /// <summary>Shell.SearchHandler Placeholder, when the page declares one.</summary>
    public string? SearchPlaceholder { get; set; }
    public bool SearchShowsResults { get; set; }
    public string? ExplicitDataType { get; set; }
    public string? ExplicitBindingContextType { get; set; }
    /// <summary>
    /// Literal attributes on the XAML BindingContext object
    /// (e.g. <c>&lt;local:HslColorViewModel Color="Sienna" /&gt;</c>).
    /// </summary>
    public Dictionary<string, string> BindingContextAttributes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public MauiXamlNode? RootContent { get; set; }
    public MauiXamlNode? FlyoutContent { get; set; }
    public MauiXamlNode? DetailContent { get; set; }
    /// <summary>ContentPage.Title from FlyoutPage.Flyout (typically "Menu").</summary>
    public string? FlyoutTitle { get; set; }
    /// <summary>ContentPage.Title from FlyoutPage.Detail (typically "Detail"); drives NavigationPage chrome.</summary>
    public string? DetailTitle { get; set; }
    /// <summary>ContentPage.Title from the page XAML. Drives NavigationPage chrome.</summary>
    public string? Title { get; set; }
    /// <summary><c>OnAppearing</c> starts a refresh (<c>refreshView.IsRefreshing = true</c>) when the list is empty.</summary>
    public bool RefreshOnAppearing { get; set; }
    /// <summary>False when <c>NavigationPage.HasNavigationBar</c> is False.</summary>
    public bool HideNavigationBar { get; set; }
    /// <summary>XAML root local name, e.g. HeaderFooterPage.</summary>
    public string? RootElementName { get; set; }
    /// <summary>StaticResource key of the page ControlTemplate, if any.</summary>
    public string? ControlTemplateKey { get; set; }
    /// <summary>HeaderFooterPage.HeaderText baked into the page template.</summary>
    public string? HeaderText { get; set; }
    /// <summary><c>NavigationPage</c> subclass <c>BarBackgroundColor</c> (Android value), e.g. Transparent.</summary>
    public string? NavBarBackground { get; set; }
    /// <summary><c>NavigationPage</c> subclass <c>BarTextColor</c>.</summary>
    public string? NavBarTextColor { get; set; }
    /// <summary><c>ContentPage.ToolbarItems</c>: shown at the right of the navigation bar.</summary>
    public List<MauiToolbarItem> ToolbarItems { get; } = new();
    /// <summary>Page is a HeaderFooterPage whose template swaps on Change Theme.</summary>
    public bool UsesHeaderFooterChrome { get; set; }
    /// <summary>AccessTemplateElementPage rewrites the footer label after OnApplyTemplate.</summary>
    public bool RewritesThemeLabel { get; set; }
    public bool IsFlyoutPage { get; set; }
    public string? IsPresentedExpression { get; set; }
    /// <summary>Migrated page hosted in <c>FlyoutPage.Flyout</c> (e.g. MenuView).</summary>
    public string? FlyoutHostPageName { get; set; }
    /// <summary>Migrated page hosted in <c>FlyoutPage.Detail</c>, including the page MainViewModel opens after login.</summary>
    public string? DetailHostPageName { get; set; }
    public MauiViewModelInfo? ViewModel { get; set; }

    /// <summary>
    /// Code-behind toggles <c>Application.Current.UserAppTheme</c> (CommunityToolkit AppTheme sample).
    /// </summary>
    public bool UsesUserAppTheme { get; set; }

    /// <summary>
    /// Home-gallery demos from code-behind <c>DemoInfo</c> / BindableLayout lists
    /// (e.g. Animations MainPage).
    /// </summary>
    public List<MauiDemoEntry> DemoEntries { get; } = new();

    /// <summary>
    /// Final MVU init defaults from the page emitter. Push/pop shells copy these
    /// so Live reads the same keys the page view binds.
    /// </summary>
    public Dictionary<string, string> ShellSeedDefaults { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Model keys the ViewModel fills from <c>navigationData</c> in <c>InitializeAsync</c>; a push
    /// must keep the caller's value instead of reseeding the page default.
    /// </summary>
    public HashSet<string> NavigationDataKeys { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Code-behind uses <c>FadeToAsync</c> on an image (Animations FadePage).
    /// </summary>
    public bool HasFadeToAsyncDemo { get; set; }

    /// <summary>
    /// Bot-image / page demo animation from code-behind:
    /// <c>fade</c>, <c>rotate</c>, <c>scale</c>, <c>translate</c>, or <c>colorPage</c> (ColorTo on page BackgroundColor).
    /// </summary>
    public string? BotAnimDemo { get; set; }

    /// <summary>
    /// Code-behind <c>OnButtonClicked</c> increments a click counter label
    /// (<c>N button click(s)</c>) — ControlGallery Button demo.
    /// </summary>
    public bool HasButtonClickCounter { get; set; }

    /// <summary>
    /// Code-behind <c>OnImageButtonClicked</c> increments
    /// (<c>N ImageButton click(s)</c>) — ControlGallery ImageButton demo.
    /// </summary>
    public bool HasImageButtonClickCounter { get; set; }

    /// <summary>
    /// Code-behind <c>OnColorsRadioButtonCheckedChanged</c> /
    /// <c>OnFruitsRadioButtonCheckedChanged</c> updates "You have chosen:" labels.
    /// </summary>
    public bool HasRadioButtonChoiceLabels { get; set; }

    /// <summary>
    /// ControlGallery SearchBarDemoPage: <c>SearchButtonPressed</c> reflects MAUI
    /// property names into <c>resultsLabel</c>.
    /// </summary>
    public bool HasSearchBarPropertySearch { get; set; }

    /// <summary>
    /// ControlGallery SliderDemoPage: Label binds <c>Source={x:Reference slider}, Path=Value</c>.
    /// </summary>
    public bool HasSliderValueLabel { get; set; }

    /// <summary>
    /// ControlGallery StepperDemoPage: Label binds <c>Source={x:Reference stepper}, Path=Value</c>.
    /// </summary>
    public bool HasStepperValueLabel { get; set; }

    /// <summary>
    /// ControlGallery SwitchDemoPage: Label DataTrigger on Switch <c>IsToggled</c>
    /// ("Switch is now True/False").
    /// </summary>
    public bool HasSwitchIsToggledLabel { get; set; }

    /// <summary>
    /// ControlGallery ActivityIndicatorDemoPage: ActivityIndicator
    /// <c>IsRunning</c> bound to <c>runningSwitch.IsToggled</c>.
    /// </summary>
    public bool HasActivityIndicatorRunningSwitch { get; set; }

    /// <summary>
    /// ControlGallery ProgressBarDemoPage: timer advances Progress;
    /// Label binds <c>Path=Progress, StringFormat='{0:P0} complete'</c>.
    /// </summary>
    public bool HasProgressBarTimerDemo { get; set; }

    /// <summary>
    /// ControlGallery IndicatorViewDemoPage: CarouselView + IndicatorView Position dots.
    /// </summary>
    public bool HasIndicatorCarouselDemo { get; set; }
}

/// <summary>One BindableLayout demo row (title, subtitle, destination page type).</summary>
public sealed record MauiDemoEntry(
    string Title,
    string Description,
    string PageType,
    string? Glyph = null,
    string? Accent = null,
    string? ListName = null);

public sealed class MauiProjectInfo
{
    public string ProjectName { get; set; } = string.Empty;
    public string RootDirectory { get; set; } = string.Empty;
    public string? CsprojPath { get; set; }
    public string? EntryPageName { get; set; }
    /// <summary>Ordered ShellContent / FlyoutItem page names from AppShell (first existing XAML page wins).</summary>
    public List<string> ShellRoutePageNames { get; } = new();
    public MauiShellChrome? ShellChrome { get; set; }
    public bool UsesShellChromeHub { get; set; }
    public List<MauiPageInfo> Pages { get; } = new();
    public List<MauiViewModelInfo> ViewModels { get; } = new();
    public List<string> PlatformFiles { get; } = new();
    public List<string> RemovedMauiHandlers { get; } = new();
    public bool UsesFlyoutChrome { get; set; }
    /// <summary>MAUI <c>InsertPageBefore</c> / <c>PopToRootAsync</c> login-style NavigationPage stack.</summary>
    public bool UsesInsertPageNavigation { get; set; }

    /// <summary>MAUI <c>Navigation.PushAsync</c> / <c>PopAsync</c> hierarchical stack (not InsertPageBefore).</summary>
    public bool UsesPushPopNavigation { get; set; }

    /// <summary>Page in a <c>MasterDetailPage.Master</c> / <c>FlyoutPage.Flyout</c> slot (e.g. MenuView).</summary>
    public string? MenuPageName { get; set; }

    /// <summary>Resx strings referenced by migrated views, by culture ("" is neutral) then key.</summary>
    public SortedDictionary<string, SortedDictionary<string, string>> LocalizedStrings { get; } = new(StringComparer.Ordinal);

    /// <summary>MAUI <c>PushModalAsync</c> full-page modal (not a centered popup).</summary>
    public bool UsesModalNavigation { get; set; }
    public List<MauiMigrationDiagnostic> Diagnostics { get; } = new();
    public MauiStyleCatalog? StyleCatalog { get; set; }

    /// <summary>XAML files of reusable controls inlined into pages; their keyed resources style the inlined trees.</summary>
    public HashSet<string> InlinedControlXamlFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<MauiHoistedInteraction> HoistedInteractions { get; } = new();
    /// <summary>Code-only C# reflection ContentPage (e.g. MAUI ClassHierarchy) when no XAML page exists.</summary>
    public MauiCodeOnlyClassHierarchyInfo? CodeOnlyClassHierarchy { get; set; }
}

/// <summary>Parsed AppShell flyout, tabs, and menu items for the Shell chrome hub.</summary>
public sealed class MauiShellChrome
{
    public bool FlyoutEnabled { get; set; } = true;
    public string? FlyoutBackgroundImage { get; set; }
    public string? FlyoutHeaderClass { get; set; }
    public string? FlyoutFooterClass { get; set; }
    public List<MauiShellRoute> Routes { get; } = new();
    public List<MauiShellMenuItem> MenuItems { get; } = new();
}

public sealed class MauiShellRoute
{
    public string PageName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? FlyoutIcon { get; set; }
    public string? FlyoutTitle { get; set; }
    public string? TabGroup { get; set; }
    public string? TabTitle { get; set; }
}

public sealed class MauiShellMenuItem
{
    public string Text { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Url { get; set; }
}

public sealed class MauiMigrationResult
{
    public string ProjectName { get; set; } = string.Empty;
    public string InputDirectory { get; set; } = string.Empty;
    public string OutputDirectory { get; set; } = string.Empty;
    public string EntryClassName { get; set; } = string.Empty;
    public string ProjectManifestClassName { get; set; } = string.Empty;
    public List<string> GeneratedFiles { get; } = new();
    public string ReportPath { get; set; } = string.Empty;
    public string ReportMarkdown { get; set; } = string.Empty;
    public string? MigrationGapsDirectory { get; set; }
    public List<string> GapSuggestionFiles { get; } = new();
    public List<MauiMigrationDiagnostic> Diagnostics { get; } = new();
    public bool ValidationSucceeded { get; set; }
    public string? ValidationError { get; set; }
    public bool RouteApplies { get; set; }
    public FlyoutMigrationMode RouteMode { get; set; } = FlyoutMigrationMode.Deterministic;
    public FlyoutMigrationMode ClassifiedMode { get; set; } = FlyoutMigrationMode.Deterministic;
    public bool Promoted { get; set; }
    public bool EscalatedToAgent { get; set; }
    public bool EmissionGatePassed { get; set; }
    public bool BuildGatePassed { get; set; }
    public string? RouteReportPath { get; set; }
    public List<string> RouteReasons { get; } = new();
    public List<string> GateErrors { get; } = new();
    public int PagesMigrated { get; set; }
    public int PropertiesMigrated { get; set; }
    public int CommandsMigrated { get; set; }
    public int WidgetsMapped { get; set; }

    public int InfoCount => Diagnostics.Count(d => d.Severity == MauiDiagnosticSeverity.Info);
    public int WarningCount => Diagnostics.Count(d => d.Severity == MauiDiagnosticSeverity.Warning);
    public int GapCount => Diagnostics.Count(d => d.Severity == MauiDiagnosticSeverity.Gap);
}

internal static class MauiNaming
{
    public static string ToCamelCase(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "value";
        var cleaned = name.Trim().TrimStart('_');
        if (cleaned.Length == 0) return "value";
        var sb = new System.Text.StringBuilder(cleaned.Length);
        foreach (char c in cleaned)
        {
            if (char.IsLetterOrDigit(c) || c == '_')
                sb.Append(c);
        }
        if (sb.Length == 0) return "value";
        if (char.IsDigit(sb[0])) sb.Insert(0, 'v');
        sb[0] = char.ToLowerInvariant(sb[0]);
        return sb.ToString();
    }

    public static string ToPascalCase(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "MigratedApp";
        var parts = name.Split(new[] { '-', '_', '.', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var sb = new System.Text.StringBuilder();
        foreach (var part in parts)
        {
            var cleaned = new string(part.Where(char.IsLetterOrDigit).ToArray());
            if (cleaned.Length == 0) continue;
            sb.Append(char.ToUpperInvariant(cleaned[0]));
            if (cleaned.Length > 1) sb.Append(cleaned[1..]);
        }
        if (sb.Length == 0) return "MigratedApp";
        if (char.IsDigit(sb[0])) sb.Insert(0, 'M');
        return sb.ToString();
    }

    public static string CommandToMessageSymbol(string commandName)
    {
        var baseName = NormalizeCommandPath(commandName);
        if (baseName.EndsWith("Command", StringComparison.Ordinal) && baseName.Length > "Command".Length)
            baseName = baseName[..^"Command".Length];
        if (baseName.EndsWith("Async", StringComparison.Ordinal) && baseName.Length > "Async".Length)
            baseName = baseName[..^"Async".Length];
        return ToCamelCase(baseName);
    }

    /// <summary>
    /// Unwraps Binding paths like BindingContext.IncrementTapCommand / ThisPage.Foo.Command → IncrementTapCommand.
    /// </summary>
    public static string NormalizeCommandPath(string commandName)
    {
        var baseName = (commandName ?? "").Trim();
        if (baseName.Length == 0) return baseName;
        // Drop markup noise if a raw Binding string slipped through.
        if (baseName.StartsWith("{Binding", StringComparison.OrdinalIgnoreCase))
        {
            var inner = baseName.Trim('{', '}');
            const string prefix = "Binding";
            if (inner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                inner = inner[prefix.Length..].Trim();
            var comma = inner.IndexOf(',');
            if (comma >= 0) inner = inner[..comma];
            baseName = inner.Trim();
        }
        if (baseName.Contains('.'))
            baseName = baseName.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[^1];
        if (baseName.StartsWith("BindingContext", StringComparison.OrdinalIgnoreCase) &&
            baseName.Length == "BindingContext".Length)
            return "Command";
        return baseName;
    }

    /// <summary>
    /// Intent markers let hoisters keep meaning in attribute strings until emission:
    /// a localized resx key or a per-platform value. <see cref="EscapeSmalltalkString"/>
    /// expands them into TalkDSL expressions, so every <c>text:</c> / <c>fontFamily:</c> /
    /// <c>margin:</c> path emits the intent without knowing about it.
    /// </summary>
    public const char IntentOpen = '\uE000';
    public const char IntentClose = '\uE001';
    private const char IntentSep = '\u001F';

    public const string LocalizedStringsClass = "LocalizedStrings";

    public static string LocalizedMarker(string key, string? format) =>
        $"{IntentOpen}l{IntentSep}{key}{IntentSep}{format}{IntentClose}";

    /// <summary>Platforms are <c>android</c>, <c>ios</c>, <c>windows</c>, and <c>default</c>.</summary>
    public static string PlatformMarker(IEnumerable<(string Platform, string Value)> values) =>
        $"{IntentOpen}p{IntentSep}{string.Join(IntentSep, values.SelectMany(v => new[] { v.Platform, v.Value }))}{IntentClose}";

    public static bool HasIntent(string? value) => value is not null && value.Contains(IntentOpen);

    public static string EscapeSmalltalkString(string value)
    {
        if (!HasIntent(value))
            return Quote(value);

        var parts = new List<string>();
        var i = 0;
        while (i < value.Length)
        {
            var open = value.IndexOf(IntentOpen, i);
            var close = open < 0 ? -1 : value.IndexOf(IntentClose, open);
            if (open < 0 || close < 0)
            {
                parts.Add(Quote(value[i..]));
                break;
            }
            if (open > i)
                parts.Add(Quote(value[i..open]));
            parts.Add(IntentExpression(value[(open + 1)..close]));
            i = close + 1;
        }
        return parts.Count == 1 ? parts[0] : "(" + string.Join(" , ", parts) + ")";
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    private static string IntentExpression(string body)
    {
        var fields = body.Split(IntentSep);
        if (fields[0] == "l" && fields.Length >= 2)
        {
            var lookup = $"({LocalizedStringsClass} localized: #{fields[1]})";
            var format = fields.Length > 2 ? fields[2] : "";
            if (format.Length == 0 || !format.Contains("{0}", StringComparison.Ordinal))
                return lookup;
            var pieces = format.Split("{0}");
            var exprs = new List<string>();
            for (var p = 0; p < pieces.Length; p++)
            {
                if (pieces[p].Length > 0) exprs.Add(Quote(pieces[p]));
                if (p < pieces.Length - 1) exprs.Add(lookup);
            }
            return "(" + string.Join(" , ", exprs) + ")";
        }

        if (fields[0] == "p")
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var f = 1; f + 1 < fields.Length; f += 2)
                values.TryAdd(fields[f], fields[f + 1]);
            var fallback = values.GetValueOrDefault("default")
                           ?? values.GetValueOrDefault("android")
                           ?? values.GetValueOrDefault("ios")
                           ?? values.Values.FirstOrDefault() ?? "";
            var expr = EscapeSmalltalkString(fallback);
            foreach (var platform in new[] { "windows", "android", "ios" })
            {
                if (!values.TryGetValue(platform, out var v) || v == fallback) continue;
                expr = $"((('' currentPlatform) = '{platform}') ifTrue: [ {EscapeSmalltalkString(v)} ] ifFalse: [ {expr} ])";
            }
            return expr;
        }

        return Quote(body);
    }
}
