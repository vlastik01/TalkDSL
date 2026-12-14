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
}
