using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class HostParityReportTests
{
    [Fact]
    public void Flyout_slide_is_reported_until_swift_and_kotlin_match_live()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var slide = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "FlyoutSlide");
        Assert.True(slide.Live);
        Assert.False(slide.Swift);
        Assert.False(slide.Kotlin);
        Assert.True(slide.IsGap);

        var text = HostParityReport.Format([slide]);
        Assert.Contains("What to fix:", text);
        Assert.Contains("if isOpen", text);
    }
}
