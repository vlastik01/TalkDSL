namespace St2Native.Core.Migration.Maui;

/// <summary>
/// One Live host behavior the Swift and Kotlin emitters must implement too.
/// Markers are source snippets. A missing marker is a gap: the phone build will not do what Live does.
/// </summary>
public sealed record HostParityCheck(
    string Subject,
    string WhatToFix,
    string LiveMarker,
    string SwiftMarker,
    string KotlinMarker);

public sealed record HostParityRow(
    string Subject,
    string WhatToFix,
    bool Live,
    bool Swift,
    bool Kotlin)
{
    public bool IsGap => Live && (!Swift || !Kotlin);
}

/// <summary>
/// Compares the Live host with the SwiftUI and Compose emitters.
/// MigrationGaps only covers MAUI → Smalltalk. This report covers Live → native hosts.
/// </summary>
public static class HostParityReport
{
    public static IReadOnlyList<HostParityCheck> Checks { get; } =
    [
        new(
            "FlyoutSlide",
            "The menu slides over the page in 320ms and the shade fades. " +
            "Live keeps the SplitView (TrySlideFlyout). " +
            "Swift offsets the pane with easeOut(duration: 0.32). " +
            "Kotlin opens the drawer with tween(320). " +
            "Inserting the pane only while it is open makes it pop.",
            "TrySlideFlyout",
            "easeOut(duration: 0.32)",
            "tween(320)"),
        new(
            "CardBackgroundBrush",
            "MAUI LinearGradientBrush on Border/Card (LoginFlow Welcome hero) is backgroundBrushStart/End. " +
            "Live paints ParseCardBackgroundBrush (diagonal, or radial when fillKind is radial). " +
            "Swift uses LinearGradient topLeading→bottomTrailing. " +
            "Kotlin uses Brush.linearGradient Offset.Infinite so the card is not a blank white box.",
            "ParseCardBackgroundBrush",
            "LinearGradient(colors:",
            "backgroundBrushStart"),
        new(
            "NavigationPageSlide",
            "PushAsync slides the new page in from the right; PopAsync reveals from the left. " +
            "Live plays slideInFromRight / slideInFromLeft via Cmd animate:. " +
            "Swift TalkDSLAnimChrome.play bridges the same keys. " +
            "Kotlin AnimChrome handles slideinfromright / slideinfromleft with offsetX.",
            "slideInFromRight",
            "slideInFromRight",
            "slideinfromright"),
        new(
            "BorderAsymmetricCornerRadius",
            "MAUI RoundRectangle CornerRadius=\"40,0,0,40\" is TL,TR,BL,BR (diagonal on Border demo). " +
            "Live ParseCornerRadiusProp and desktop ParseDesktopCornerRadius map to Avalonia TL,TR,BR,BL. " +
            "Swift ssCornerShape uses UnevenRoundedRectangle. " +
            "Kotlin cornerShape maps to RoundedCornerShape topStart/topEnd/bottomEnd/bottomStart.",
            "HOST_PARITY: BorderAsymmetricCornerRadius",
            "HOST_PARITY: BorderAsymmetricCornerRadius",
            "HOST_PARITY: BorderAsymmetricCornerRadius"),
        new(
            "EditorMultilineTop",
            "MAUI Editor is a tall multiline field; typing starts on the first line (top), not vertically centered. " +
            "Live sets AcceptsReturn + VerticalContentAlignment.Top for multiline: true. " +
            "Swift uses TextEditor with topLeading alignment. " +
            "Kotlin sets singleLine=false and fillMaxHeight for multiline.",
            "HOST_PARITY: EditorMultilineTop",
            "HOST_PARITY: EditorMultilineTop",
            "HOST_PARITY: EditorMultilineTop"),
        new(
            "ImageHeightOnlyAspect",
            "MAUI ImageButton HeightRequest-only keeps intrinsic aspect (tall rocket, not a 56px square). " +
            "Live BuildImageControl leaves width NaN when only height: is set. " +
            "Desktop emitter skips Width when NaN. " +
            "Kotlin Image/ImageButton applies height without forcing width.",
            "HOST_PARITY: ImageHeightOnlyAspect",
            "HOST_PARITY: ImageHeightOnlyAspect",
            "HOST_PARITY: ImageHeightOnlyAspect"),
        new(
            "SearchBarClearButton",
            "MAUI SearchBar shows a trailing Clear (×) when text is present. " +
            "Live WrapSearchChrome and desktop WrapDesktopSearchChrome add the × column. " +
            "Swift FocusBorderTextField searchBar shows ✕. " +
            "Kotlin TextField trailingIcon clears when searchBar text is non-empty.",
            "HOST_PARITY: SearchBarClearButton",
            "HOST_PARITY: SearchBarClearButton",
            "HOST_PARITY: SearchBarClearButton"),
        new(
            "SearchBarTextFieldInPlacePatch",
            "SearchBar onChange rebuilds the MVU tree each keystroke. " +
            "Live FindMountedTextBox unwraps Border→Grid chrome so TryPatchTextFieldInPlace keeps the TextBox focused. " +
            "Swift FocusBorderTextField keeps @Binding text without remounting the field identity for searchBar. " +
            "Kotlin remember(tfv) keeps the Compose TextField across model text updates.",
            "HOST_PARITY: SearchBarTextFieldInPlacePatch",
            "HOST_PARITY: SearchBarTextFieldInPlacePatch",
            "HOST_PARITY: SearchBarTextFieldInPlacePatch"),
        new(
            "TextFieldPropertyTrigger",
            "MAUI Trigger Property=IsFocused sets Entry BackgroundColor / TextColor / PlaceholderColor. " +
            "Live WireTextFieldPropertyTriggerChrome applies focusBackgroundColor: on GotFocus. " +
            "Swift FocusEventBridge + focusBackgroundColor. " +
            "Kotlin TextFieldDefaults focusedContainerColor from focusBackgroundColor:.",
            "HOST_PARITY: TextFieldPropertyTrigger",
            "HOST_PARITY: TextFieldPropertyTrigger",
            "HOST_PARITY: TextFieldPropertyTrigger"),
        new(
            "TextFieldColorToFluentResources",
            "MAUI Trigger EnterActions/ExitActions (FadeTriggerAction) tween Entry BackgroundColor over 1s on IsFocused. " +
            "Migrated as animateOnFocus:/animateOnBlur: (Anim backgroundColorTo:…). " +
            "Live SetControlBackground tweens the TextBox fill through Fluent TextControlBackground* resources " +
            "and cancels a running fade on the same field. Kotlin tweens the TextField container color " +
            "with a Compose Animatable keyed on focus. Swift does not play animateOnFocus: yet.",
            "HOST_PARITY: TextFieldColorToFluentResources",
            "HOST_PARITY: TextFieldColorToFluentResources",
            "HOST_PARITY: TextFieldColorToFluentResources"),
        new(
            "ActivityIndicatorIsRunning",
            "MAUI ActivityIndicator IsRunning shows a circular busy spinner. " +
            "Live/desktop rotate a stroked ellipse; Swift uses ProgressView; Kotlin uses CircularProgressIndicator.",
            "HOST_PARITY: ActivityIndicatorIsRunning",
            "HOST_PARITY: ActivityIndicatorIsRunning",
            "HOST_PARITY: ActivityIndicatorIsRunning"),
        new(
            "CarouselIndicatorPosition",
            "MAUI CarouselView Position ↔ IndicatorView: each page is one viewport wide; " +
            "when dots match pages the nearest page is the highlighted dot; Cmd swipe:to: scrubs Offset like a finger swipe. " +
            "A dot tap keeps the previous Offset and animates to the tapped page (no hard snap on rebuild). " +
            "A finger swipe snaps the page left edge to the carousel window. " +
            "Live/desktop WireCarouselPager FitCarouselPagesToViewport; Swift SsCarouselPager TabView; Kotlin pager pageWidth.",
            "HOST_PARITY: CarouselIndicatorPosition",
            "HOST_PARITY: CarouselIndicatorPosition",
            "HOST_PARITY: CarouselIndicatorPosition"),
        new(
            "RefreshViewPointerPull",
            "MAUI RefreshView.Command is gesture pull-to-refresh only. " +
            "Live WireRefreshPull arms on pointer drag at Offset.Y≈0 (no PointerWheelChanged — flings were false-firing). " +
            "Swift uses .refreshable. Kotlin uses PullToRefreshBox.",
            "HOST_PARITY: RefreshViewPointerPull",
            "HOST_PARITY: RefreshViewPointerPull",
            "HOST_PARITY: RefreshViewPointerPull"),
        new(
            "SwipeViewReveal",
            "MAUI SwipeView reveals RightItems only after a left swipe; Delete is not always visible. " +
            "Live BuildSwipeView translates content over rightItems:. " +
            "Swift offset + DragGesture; Kotlin offset + horizontal drag.",
            "HOST_PARITY: SwipeViewReveal",
            "HOST_PARITY: SwipeViewReveal",
            "HOST_PARITY: SwipeViewReveal"),
        new(
            "RaisedButtonPress",
            "RaisedButton is a gradient face lifted on a drop shadow cast toward shadowEdges: (default bottom + right). " +
            "While held, the face sinks toward the shadow by 0.75 * depth: and the shadow nearly disappears; " +
            "release springs it back, then onTap: runs. " +
            "Live/desktop Border BoxShadow + TranslateTransform; Swift ButtonStyle isPressed offset + shadow; " +
            "Kotlin Animatable graphicsLayer translation + drawBehind setShadowLayer.",
            "HOST_PARITY: RaisedButtonPress",
            "HOST_PARITY: RaisedButtonPress",
            "HOST_PARITY: RaisedButtonPress"),
        new(
            "RaisedButtonNativePress",
            "RaisedButton nativePress: true uses each platform's own button press: Avalonia Button :pressed style " +
            "setters + BoxShadows/TransformOperations transitions; Compose Material Button interactionSource " +
            "isPressed + buttonElevation; SwiftUI ButtonStyle isPressed. Tap waits for the settle before onTap:.",
            "HOST_PARITY: RaisedButtonNativePress",
            "HOST_PARITY: RaisedButtonNativePress",
            "HOST_PARITY: RaisedButtonNativePress"),
        new(
            "EllipseShape",
            "MAUI Ellipse is a true oval with Fill and/or Stroke — not a Card with cornerRadius. " +
            "Live/desktop Avalonia Ellipse; Swift Ellipse; Kotlin Canvas drawOval.",
            "HOST_PARITY: EllipseShape",
            "HOST_PARITY: EllipseShape",
            "HOST_PARITY: EllipseShape"),
        new(
            "GraphicsViewAnalogClock",
            "MAUI GraphicsView + GraphicsDrawable draws an analog clock from DateTime.Now. " +
            "Live AnalogClockControl + 100ms InvalidateVisual; Swift TimelineView Canvas; Kotlin Canvas + LaunchedEffect.",
            "HOST_PARITY: GraphicsViewAnalogClock",
            "HOST_PARITY: GraphicsViewAnalogClock",
            "HOST_PARITY: GraphicsViewAnalogClock"),
        new(
            "LineShape",
            "MAUI Shapes Line draws a stroke between (X1,Y1) and (X2,Y2) — not a Spacer rule. " +
            "Live/desktop Avalonia Line; Swift Path stroke; Kotlin Canvas drawLine.",
            "HOST_PARITY: LineShape",
            "HOST_PARITY: LineShape",
            "HOST_PARITY: LineShape"),
        new(
            "PolygonShape",
            "MAUI Shapes Polygon draws a closed fill from a PointCollection — not a Path pentagon. " +
            "Live/desktop Avalonia Polygon; Swift Path fill+stroke; Kotlin Canvas drawPath.",
            "HOST_PARITY: PolygonShape",
            "HOST_PARITY: PolygonShape",
            "HOST_PARITY: PolygonShape"),
        new(
            "PolylineShape",
            "MAUI Shapes Polyline draws an open stroke from a PointCollection with Aspect scaling — not a Path M-shape. " +
            "Live/desktop Avalonia Polyline; Swift Path stroke; Kotlin Canvas drawPath.",
            "HOST_PARITY: PolylineShape",
            "HOST_PARITY: PolylineShape",
            "HOST_PARITY: PolylineShape"),
        new(
            "WebViewSource",
            "MAUI WebView loads Source (URL or HTML). " +
            "Live WKWebView via libTalkDSLWebView; Swift SsWebView; Kotlin android.webkit.WebView.",
            "HOST_PARITY: WebViewSource",
            "HOST_PARITY: WebViewSource",
            "HOST_PARITY: WebViewSource"),
        new(
            "WebViewLocalAssetWasm",
            "MAUI BlazorWebView compiles Razor + wwwroot into Assets/blazor/ (Blazor WebAssembly) and loads via asset://blazor/index.html. " +
            "Live serves via loopback HTTP (application/wasm + SPA fallback); Swift uses WKURLSchemeHandler; Kotlin intercepts https://<bucket>.appassets.talkdsl.local/.",
            "WebViewLocalAssetWasm",
            "WebViewLocalAssetWasm",
            "WebViewLocalAssetWasm"),
        new(
            "TabBarSelectionSlide",
            "MAUI TabbedPage selection pill slides between tabs; bar docks to the bottom under fillHeight. " +
            "Live LiveTabBarControl; Swift/Kotlin TabBar hosts animate selection.",
            "HOST_PARITY: TabBarSelectionSlide",
            "HOST_PARITY: TabBarSelectionSlide",
            "HOST_PARITY: TabBarSelectionSlide"),
        new(
            "AbsoluteLayoutPositionProportional",
            "MAUI AbsoluteLayout positions children via layoutBounds (x,y / x,y,w,h / AutoSize) and layoutFlags (PositionProportional). " +
            "Live Canvas SetLeft/SetTop; Swift GeometryReader; Kotlin TalkDSLAbsoluteLayout.",
            "HOST_PARITY: AbsoluteLayout Canvas PositionProportional",
            "HOST_PARITY: AbsoluteLayout Canvas PositionProportional",
            "HOST_PARITY: AbsoluteLayout Canvas PositionProportional"),
        new(
            "DatePickerNativeDialog",
            "MAUI DatePicker displays formatted date (value:/format:) and opens a native date picker invoking onChange: with yyyy-MM-dd. " +
            "Live BuildDatePickerControl; Swift SsDatePickerView; Kotlin TalkDSLDatePicker.",
            "HOST_PARITY: DatePickerNativeDialog",
            "HOST_PARITY: DatePickerNativeDialog",
            "HOST_PARITY: DatePickerNativeDialog"),
        new(
            "RadioButtonControl",
            "MAUI RadioButton renders a circular radio indicator + caption and invokes onChange: true when selected in its group. " +
            "Live Avalonia RadioButton; Swift RadioButton row; Kotlin Material3 RadioButton.",
            "HOST_PARITY: RadioButtonControl",
            "HOST_PARITY: RadioButtonControl",
            "HOST_PARITY: RadioButtonControl"),
        new(
            "StepperControl",
            "MAUI Stepper increments/decrements numeric value within min/max by increment and invokes onChange:. " +
            "Live Avalonia Stepper; Swift SsStepperView; Kotlin TalkDSLStepper.",
            "HOST_PARITY: StepperControl",
            "HOST_PARITY: StepperControl",
            "HOST_PARITY: StepperControl"),
        new(
            "TimePickerNativeDialog",
            "MAUI TimePicker displays formatted time (value:/format:) and opens a native time picker invoking onChange:. " +
            "Live BuildTimePickerControl; Swift SsTimePickerView; Kotlin TalkDSLTimePicker.",
            "HOST_PARITY: TimePickerNativeDialog",
            "HOST_PARITY: TimePickerNativeDialog",
            "HOST_PARITY: TimePickerNativeDialog"),
        new(
            "PickerControl",
            "MAUI Picker displays selected item/title and opens a selection menu/dialog invoking onSelect:. " +
            "Live BuildPickerControl; Swift SsPickerView; Kotlin TalkDSLPicker.",
            "HOST_PARITY: PickerControl",
            "HOST_PARITY: PickerControl",
            "HOST_PARITY: PickerControl"),
        new(
            "Grid2DTracksAndSpans",
            "MAUI 2D Grid honors rows:/rowHeights: and columns:/columnWidths: (auto, *, fixed) plus child row:/column:/rowSpan:/columnSpan:. " +
            "Live BuildStarGrid; Swift SsGridView; Kotlin TalkDSLGrid.",
            "HOST_PARITY: Grid2DTracksAndSpans",
            "HOST_PARITY: Grid2DTracksAndSpans",
            "HOST_PARITY: Grid2DTracksAndSpans"),
        new(
            "ProgressBarControl",
            "MAUI ProgressBar renders a determinate horizontal progress bar honoring progress:/foregroundColor:/height:. " +
            "Live Avalonia ProgressBar; Swift ProgressView; Kotlin LinearProgressIndicator.",
            "HOST_PARITY: ProgressBarControl",
            "HOST_PARITY: ProgressBarControl",
            "HOST_PARITY: ProgressBarControl"),
        new(
            "RadialGaugeChart",
            "Microcharts TemperatureChart draws an upper semicircle with Current/Desired captions. " +
            "Live, desktop, Swift, and Kotlin hosts draw RadialGaugeChart from minimum/maximum/current/desired.",
            "HOST_PARITY: RadialGaugeChart",
            "HOST_PARITY: RadialGaugeChart",
            "HOST_PARITY: RadialGaugeChart"),
        new(
            "BarGaugeChart",
            "Microcharts LightChart draws a horizontal rounded bar with a percent caption. " +
            "Live, desktop, Swift, and Kotlin hosts draw BarGaugeChart from minimum/maximum/current.",
            "HOST_PARITY: BarGaugeChart",
            "HOST_PARITY: BarGaugeChart",
            "HOST_PARITY: BarGaugeChart"),
        new(
            "ImageAspectFit",
            "MAUI Image AspectFit fills the layout cell and letterboxes the bitmap. " +
            "Unsized aspectFit images must not collapse to the 56px thumbnail default.",
            "HOST_PARITY: ImageAspectFit",
            "HOST_PARITY: ImageAspectFit",
            "HOST_PARITY: ImageAspectFit"),
        new(
            "WrapStackLayout",
            "MAUI FlexLayout Wrap / WrapStack arranges children left-to-right wrapping onto new rows. " +
            "Live Avalonia WrapPanel; Swift LazyVGrid adaptive; Kotlin TalkDSLWrapStack.",
            "HOST_PARITY: WrapStackLayout",
            "HOST_PARITY: WrapStackLayout",
            "HOST_PARITY: WrapStackLayout"),
        new(
            "LabelUnderline",
            "MAUI TextDecorations=Underline and HyperlinkLabel draw a line under the caption. " +
            "Live sets TextDecorations.Underline. Swift uses Text.underline(). " +
            "Kotlin sets TextDecoration.Underline.",
            "HOST_PARITY: LabelUnderline",
            "HOST_PARITY: LabelUnderline",
            "HOST_PARITY: LabelUnderline"),
        new(
            "WidgetEnabled",
            "MAUI IsEnabled and Command CanExecute disable the control. " +
            "Live ignores taps when enabled: false and paints disabledBackgroundColor / disabledForegroundColor. " +
            "Swift disables the Button and uses those Disabled VisualState colors. Kotlin sets enabled and disabledContainerColor.",
            "HOST_PARITY: WidgetEnabled",
            "HOST_PARITY: WidgetEnabled",
            "HOST_PARITY: WidgetEnabled"),
        new(
            "ButtonPressedChrome",
            "Press indication uses each host's Button chrome. " +
            "Live and desktop host Avalonia Fluent Button :pressed (scale 0.98, ButtonBackgroundPressed). " +
            "SwiftUI Button uses borderedProminent, which dims on press. " +
            "Compose Material3 Button keeps its ripple.",
            "ButtonBackgroundPressed",
            "borderedProminent",
            "HOST_PARITY: ButtonPressedChrome"),
        new(
            "SliderAccentTrack",
            "MAUI Slider MinimumTrackColor / ThumbColor paint the filled track and thumb; MaximumTrackColor paints the rest. " +
            "Live ApplyMauiSliderChrome sets Fluent SliderTrackValueFill / SliderThumbBackground / SliderTrackFill and thickens the track toward the MAUI bar. " +
            "SwiftUI.Slider uses .tint. Kotlin SliderDefaults uses accent and maxTrack.",
            "HOST_PARITY: SliderAccentTrack",
            "HOST_PARITY: SliderAccentTrack",
            "HOST_PARITY: SliderAccentTrack"),
        new(
            "PageFlowDirection",
            "MAUI FlowDirection RightToLeft mirrors the page. " +
            "Live and desktop set Control.FlowDirection. Swift uses layoutDirection. Kotlin provides LocalLayoutDirection Rtl.",
            "HOST_PARITY: PageFlowDirection",
            "HOST_PARITY: PageFlowDirection",
            "HOST_PARITY: PageFlowDirection"),
        new(
            "GridSpanAutoColumn",
            "A Grid child with rowSpan still sizes Auto columns. " +
            "Live GridSpanSlot reports the child's width and zero height. " +
            "Kotlin Auto columns include colSpan==1 children even when rowSpan > 1. " +
            "Swift auto tracks keep the fallback width used by row-spanning cells.",
            "HOST_PARITY: GridSpanAutoColumn",
            "HOST_PARITY: GridSpanAutoColumn",
            "HOST_PARITY: GridSpanAutoColumn"),
        new(
            "WidgetRotationScale",
            "MAUI Rotation and Scale apply to labels and other views, not only images. " +
            "Live ApplyWidgetTransform composes ScaleTransform and RotateTransform. " +
            "Swift uses scaleEffect and rotationEffect. " +
            "Kotlin wraps the widget in graphicsLayer rotationZ / scaleX / scaleY.",
            "HOST_PARITY: WidgetRotationScale",
            "HOST_PARITY: WidgetRotationScale",
            "HOST_PARITY: WidgetRotationScale"),
        new(
            "DockPanelSpacingZero",
            "DockPanel spacing: 0 is an explicit gap between docked chrome and the page. " +
            "Unset spacing keeps MAUI DockLayout defaults. " +
            "Live, desktop, Swift, and Kotlin treat a present 0 as 0, not as the 10px fallback.",
            "HOST_PARITY: DockPanelSpacingZero",
            "HOST_PARITY: DockPanelSpacingZero",
            "HOST_PARITY: DockPanelSpacingZero"),
        new(
            "ScreenMetrics",
            "Screen width/height/orientation follow the host window. Live writes ScreenMetrics before view.",
            "HOST_PARITY: ScreenMetrics",
            "HOST_PARITY: ScreenMetrics",
            "HOST_PARITY: ScreenMetrics"),
        new(
            "LabelMaxWidth",
            "MAUI MaximumWidthRequest caps Label width so captions wrap.",
            "HOST_PARITY: LabelMaxWidth",
            "HOST_PARITY: LabelMaxWidth",
            "HOST_PARITY: LabelMaxWidth"),
        new(
            "ResponsiveStackOrientation",
            "ResponsiveStack is horizontal when Screen width is at least breakpoint (default 800).",
            "HOST_PARITY: ResponsiveStackOrientation",
            "HOST_PARITY: ResponsiveStackOrientation",
            "HOST_PARITY: ResponsiveStackOrientation"),
        new(
            "ResponsiveStackResizePatch",
            "Resize / rotation keeps the current page and re-renders so ResponsiveStack and Screen width follow (MAUI AdaptiveTrigger). Android must not recreate the activity.",
            "HOST_PARITY: ResponsiveStackResizePatch",
            "HOST_PARITY: ResponsiveStackResizePatch",
            "HOST_PARITY: ResponsiveStackResizePatch"),
        new(
            "ResponsiveStackVerticalFill",
            "Vertical ResponsiveStack stretches Label children across the parent (MAUI StackLayout HorizontalOptions=Fill), so a Label background spans the card.",
            "HOST_PARITY: ResponsiveStackVerticalFill",
            "HOST_PARITY: ResponsiveStackVerticalFill",
            "HOST_PARITY: ResponsiveStackVerticalFill"),
        new(
            "VideoPlayback",
            "Video plays source: (URL or bundled asset) in the platform player with autoPlay:, transportControls:, isLooping:, playState:.",
            "HOST_PARITY: VideoPlayback",
            "HOST_PARITY: VideoPlayback",
            "HOST_PARITY: VideoPlayback"),
        new(
            "VideoTransport",
            "Video reports onStatusChanged: (#notReady / #playing / #paused), onPositionChanged:, onDurationChanged: and seeks on seekTo:.",
            "HOST_PARITY: VideoTransport",
            "HOST_PARITY: VideoTransport",
            "HOST_PARITY: VideoTransport"),
        new(
            "MediaPick",
            "Button pickMedia: #video / #image opens the platform media picker and passes the path to onMediaPicked:.",
            "HOST_PARITY: MediaPick",
            "HOST_PARITY: MediaPick",
            "HOST_PARITY: MediaPick"),
        new(
            "GridCellDescendants",
            "A Grid cell sizes its direct child. Nested Labels wrap so Auto,*,Auto rows keep title and description. Android must clear LocalTalkDSLGridCell before rendering Card/VerticalStack children.",
            "HOST_PARITY: GridCellDescendants",
            "SsGridView",
            "HOST_PARITY: GridCellDescendants"),
        new(
            "CardAnimateOnTap",
            "Card animateOnTap: (Anim dict or zero-arg block) plays first, then onTap:. Live PlayWidgetAnimationThen; Android talkdslPlayAnim then ssCallBlock; iOS SsCardTapHost.",
            "HOST_PARITY: CardAnimateOnTap",
            "HOST_PARITY: CardAnimateOnTap",
            "HOST_PARITY: CardAnimateOnTap"),
        new(
            "GridStarRowInScroll",
            "A Grid with rowHeights: * inside ScrollView wraps to its rows. Android must not fillMaxHeight under unbounded scroll height, or CollectionView item rows collapse to 0.",
            "HOST_PARITY: GridStarRowInScroll",
            "HOST_PARITY: GridStarRowInScroll",
            "HOST_PARITY: GridStarRowInScroll")
    ];

    public static IReadOnlyList<HostParityRow> Evaluate(string repoRoot)
    {
        var live = Read(Path.Combine(repoRoot, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        var swift = Read(Path.Combine(repoRoot, "src", "St2Native.Core", "Emitters", "SwiftEmitter.cs"));
        var kotlin = Read(Path.Combine(repoRoot, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        return Checks.Select(check => new HostParityRow(
            check.Subject,
            check.WhatToFix,
            live.Contains(check.LiveMarker, StringComparison.Ordinal),
            swift.Contains(check.SwiftMarker, StringComparison.Ordinal),
            kotlin.Contains(check.KotlinMarker, StringComparison.Ordinal))).ToList();
    }

    public static string Format(IReadOnlyList<HostParityRow> rows)
    {
        var gaps = rows.Where(r => r.IsGap).ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# Host parity gaps");
        sb.AppendLine();
        sb.AppendLine("Smalltalk says what the screen does. Each host does it on its own.");
        sb.AppendLine("Live can implement a behavior while the SwiftUI and Compose emitters still skip it.");
        sb.AppendLine("A device build then does not match the Live window.");
        sb.AppendLine();
        sb.AppendLine("`MigrationGaps/` is written only by `migrate-maui`. It lists MAUI that did not become Smalltalk.");
        sb.AppendLine("This file is written by `st2native host-parity`. It lists Live behaviors the native emitters still lack.");
        sb.AppendLine();
        sb.AppendLine("Checks live in `HostParityReport.Checks`. Each check looks for a source marker:");
        sb.AppendLine("`MainWindow.axaml.cs` (Live), `SwiftEmitter.cs` (iOS), `KotlinAndroidEmitter.cs` (Android).");
        sb.AppendLine("A row closes when the missing emitter contains its marker. Run the command again to refresh this file.");
        sb.AppendLine();
        sb.AppendLine("```bash");
        sb.AppendLine("dotnet run --project src/St2Native.Cli -- host-parity");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("Exit code 2 means at least one gap is open. Exit code 0 means every listed behavior is in all three hosts.");
        sb.AppendLine();
        sb.AppendLine($"Gaps: {gaps.Count}");
        sb.AppendLine();
        foreach (var row in rows)
        {
            sb.AppendLine($"## {row.Subject}");
            sb.AppendLine();
            sb.AppendLine($"- **Live:** {Mark(row.Live)}");
            sb.AppendLine($"- **Swift:** {Mark(row.Swift)}");
            sb.AppendLine($"- **Kotlin:** {Mark(row.Kotlin)}");
            if (row.IsGap)
            {
                sb.AppendLine($"- **What to fix:** {row.WhatToFix}");
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string? TryFindRepoRoot(string start)
    {
        var dir = start;
        while (!string.IsNullOrEmpty(dir))
        {
            var marker = Path.Combine(dir, "src", "St2Native.Core", "Emitters", "SwiftEmitter.cs");
            if (File.Exists(marker))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return null;
    }

    private static string Mark(bool present) => present ? "present" : "missing";

    private static string Read(string path)
        => File.Exists(path) ? File.ReadAllText(path) : "";
}
