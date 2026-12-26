using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class HostParityReportTests
{
    [Fact]
    public void Flyout_slide_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var slide = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "FlyoutSlide");
        Assert.True(slide.Live);
        Assert.True(slide.Swift);
        Assert.True(slide.Kotlin);
        Assert.False(slide.IsGap);
    }

    [Fact]
    public void NavigationPage_slide_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var slide = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "NavigationPageSlide");
        Assert.True(slide.Live);
        Assert.True(slide.Swift);
        Assert.True(slide.Kotlin);
        Assert.False(slide.IsGap);
    }

    [Fact]
    public void DatePicker_native_dialog_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var dp = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "DatePickerNativeDialog");
        Assert.True(dp.Live);
        Assert.True(dp.Swift);
        Assert.True(dp.Kotlin);
        Assert.False(dp.IsGap);
    }

    [Fact]
    public void RadioButton_control_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var rb = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "RadioButtonControl");
        Assert.True(rb.Live);
        Assert.True(rb.Swift);
        Assert.True(rb.Kotlin);
        Assert.False(rb.IsGap);
    }

    [Fact]
    public void Stepper_control_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var st = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "StepperControl");
        Assert.True(st.Live);
        Assert.True(st.Swift);
        Assert.True(st.Kotlin);
        Assert.False(st.IsGap);
    }

    [Fact]
    public void TimePicker_and_Picker_are_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        foreach (var subject in new[] { "TimePickerNativeDialog", "PickerControl", "Grid2DTracksAndSpans", "ProgressBarControl", "WrapStackLayout", "LabelUnderline", "RadialGaugeChart", "BarGaugeChart", "ImageAspectFit", "GridCellDescendants", "CardAnimateOnTap", "GridStarRowInScroll" })
        {
            var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == subject);
            Assert.True(row.Live);
            Assert.True(row.Swift);
            Assert.True(row.Kotlin);
            Assert.False(row.IsGap);
        }
    }

    [Fact]
    public void Card_background_brush_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var brush = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "CardBackgroundBrush");
        Assert.True(brush.Live);
        Assert.True(brush.Swift);
        Assert.True(brush.Kotlin);
        Assert.False(brush.IsGap);
    }

    [Fact]
    public void Border_asymmetric_corner_radius_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var corners = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "BorderAsymmetricCornerRadius");
        Assert.True(corners.Live);
        Assert.True(corners.Swift);
        Assert.True(corners.Kotlin);
        Assert.False(corners.IsGap);
    }

    [Fact]
    public void ActivityIndicator_isRunning_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "ActivityIndicatorIsRunning");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void CarouselIndicatorPosition_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "CarouselIndicatorPosition");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("FitCarouselPagesToViewport", live, StringComparison.Ordinal);
        Assert.Contains("CarouselDotIndex", live, StringComparison.Ordinal);
        Assert.Contains("carouselPosition: still needs an animated SnapTo", live, StringComparison.Ordinal);
        Assert.Contains("CarouselPageOffsetX", live, StringComparison.Ordinal);
        Assert.Contains("MvuTapIdleBrush", live, StringComparison.Ordinal);
        Assert.Contains("TryPatchFlyoutInPlace", live, StringComparison.Ordinal);
        Assert.Contains("carousel rebuild keeps the previous Offset so a dot tap can animate", live, StringComparison.Ordinal);
        Assert.Contains("finger swipe snaps the page left edge to the carousel window", live, StringComparison.Ordinal);
        var desktop = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "CSharpDesktopEmitter.cs"));
        Assert.Contains("FitCarouselPagesToViewport", desktop, StringComparison.Ordinal);
        Assert.Contains("CarouselDotIndex", desktop, StringComparison.Ordinal);
        Assert.Contains("carousel rebuild keeps the previous Offset so a dot tap can animate", desktop, StringComparison.Ordinal);
        Assert.Contains("finger swipe snaps the page left edge to the carousel window", desktop, StringComparison.Ordinal);
        var swift = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "SwiftEmitter.cs"));
        Assert.Contains("Dot tap updates carouselPosition:", swift, StringComparison.Ordinal);
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        Assert.Contains("Modifier.width(pageWidth)", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun pageForDot(dot: Int)", kotlin, StringComparison.Ordinal);
        Assert.Contains("finger swipe snaps the page left edge to the carousel window", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void RefreshView_pointer_pull_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "RefreshViewPointerPull");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        // Live must not reintroduce wheel/trackpad fling → #refresh.
        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        var wireStart = live.IndexOf("private void WireRefreshPull(", StringComparison.Ordinal);
        Assert.True(wireStart >= 0);
        var wireEnd = live.IndexOf("private void WireCarouselPager(", wireStart, StringComparison.Ordinal);
        Assert.True(wireEnd > wireStart);
        var wire = live[wireStart..wireEnd];
        Assert.Contains("HOST_PARITY: RefreshViewPointerPull", wire, StringComparison.Ordinal);
        Assert.DoesNotContain("PointerWheelChangedEvent", wire, StringComparison.Ordinal);
    }

    [Fact]
    public void SwipeView_reveal_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "SwipeViewReveal");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("BuildSwipeView", live, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: SwipeViewReveal", live, StringComparison.Ordinal);
        // Must not regress to always-visible inline Delete rows.
        Assert.DoesNotContain("actions shown inline on Live", live, StringComparison.Ordinal);
    }

    [Fact]
    public void RaisedButton_native_press_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "RaisedButtonNativePress");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("BoxShadowsTransition", live, StringComparison.Ordinal);
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        Assert.Contains("collectIsPressedAsState", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void RaisedButton_press_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "RaisedButtonPress");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        // Tap fires after the spring-back on Live; dispatching on press would cut the animation short.
        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        var start = live.IndexOf("private Control BuildRaisedButton(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var body = live[start..live.IndexOf("private static Color ShadeRaisedColor(", start, StringComparison.Ordinal)];
        Assert.True(body.IndexOf("await AnimateTo(0)", StringComparison.Ordinal)
                    < body.IndexOf("EnqueueMvuWork(", StringComparison.Ordinal));
    }

    [Fact]
    public void EllipseShape_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "EllipseShape");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void GraphicsViewAnalogClock_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "GraphicsViewAnalogClock");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("AnalogClockControl", live, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: GraphicsViewAnalogClock", live, StringComparison.Ordinal);
    }

    [Fact]
    public void LineShape_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "LineShape");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void WebViewSource_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "WebViewSource");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("HOST_PARITY: WebViewSource", live, StringComparison.Ordinal);
    }

    [Fact]
    public void TabBarSelectionSlide_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "TabBarSelectionSlide");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("HOST_PARITY: TabBarSelectionSlide", live, StringComparison.Ordinal);
        Assert.Contains("LiveTabBarControl", live, StringComparison.Ordinal);
    }

    [Fact]
    public void AbsoluteLayout_position_proportional_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "AbsoluteLayoutPositionProportional");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void Slider_accent_track_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "SliderAccentTrack");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void Button_pressed_chrome_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "ButtonPressedChrome");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void Page_flow_direction_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "PageFlowDirection");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void Widget_rotation_and_scale_are_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "WidgetRotationScale");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void Grid_row_span_sizes_auto_columns_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "GridSpanAutoColumn");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "MainWindow.axaml.cs"));
        Assert.Contains("HOST_PARITY: GridSpanAutoColumn", live, StringComparison.Ordinal);
        Assert.Contains("return new Size(Child.DesiredSize.Width, 0);", live, StringComparison.Ordinal);
        Assert.DoesNotContain("return new Size(0, 0);", live, StringComparison.Ordinal);

        var desktop = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "CSharpDesktopEmitter.cs"));
        Assert.Contains("HOST_PARITY: GridSpanAutoColumn", desktop, StringComparison.Ordinal);
        Assert.Contains("return new Size(Child.DesiredSize.Width, 0);", desktop, StringComparison.Ordinal);
    }

    [Fact]
    public void DockPanel_spacing_zero_is_present_on_live_swift_and_kotlin()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "DockPanelSpacingZero");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);

        var desktop = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "CSharpDesktopEmitter.cs"));
        Assert.Contains("HOST_PARITY: DockPanelSpacingZero", desktop, StringComparison.Ordinal);
    }

    [Fact]
    public void Screen_metrics_label_maxwidth_and_responsive_stack_are_present()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        foreach (var subject in new[] { "ScreenMetrics", "LabelMaxWidth", "ResponsiveStackOrientation" })
        {
            var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == subject);
            Assert.True(row.Live, subject + " Live");
            Assert.True(row.Swift, subject + " Swift");
            Assert.True(row.Kotlin, subject + " Kotlin");
            Assert.False(row.IsGap);
        }
    }
}
