using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class ResponsiveStackResizeTests
{
    [Fact]
    public void Live_and_desktop_rerender_on_every_resize_and_reapply_ResponsiveStack_orientation()
    {
        // MAUI AdaptiveTrigger / OnSizeAllocated follow every resize. Live used to re-render only
        // on the 800 crossing, and the widget diff skips unchanged subtrees (the Card holding the
        // ResponsiveStack), so orientation must flip from Window.SizeChanged, not from a node diff.
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var live = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "MainWindow.axaml.cs"));
        var desktop = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "CSharpDesktopEmitter.cs"));

        Assert.Contains("HOST_PARITY: ResponsiveStackResizePatch", live, StringComparison.Ordinal);
        Assert.Contains("_responsiveStacks.Add(", live, StringComparison.Ordinal);
        Assert.Contains("RefreshResponsiveStacks();", live, StringComparison.Ordinal);
        Assert.Contains("_resizeRenderPending", live, StringComparison.Ordinal);
        Assert.DoesNotContain("var crossed = (prevW >= 800)", live, StringComparison.Ordinal);

        Assert.Contains("HOST_PARITY: ResponsiveStackResizePatch", desktop, StringComparison.Ordinal);
        Assert.DoesNotContain("var crossed = (prevW >= 800)", desktop, StringComparison.Ordinal);
    }

    [Fact]
    public void Android_rotation_keeps_the_page_and_rerenders_on_size_change()
    {
        // Rotating used to recreate MainActivity, which rebuilt the MVU store and dropped back to the hub.
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        Assert.Contains("android:configChanges=\"\"orientation|screenSize|screenLayout|smallestScreenSize", kotlin, StringComparison.Ordinal);
        Assert.Contains("LaunchedEffect(cfg.screenWidthDp, cfg.screenHeightDp)", kotlin, StringComparison.Ordinal);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "ResponsiveStackResizePatch");
        Assert.True(row.Live && row.Swift && row.Kotlin);
    }

    [Fact]
    public void Vertical_ResponsiveStack_stretches_Label_children_on_every_host()
    {
        // MAUI AdaptiveTrigger demo: vertical StackLayout Labels (HorizontalOptions=Fill) span the card.
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        var swift = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "SwiftEmitter.cs"));
        Assert.Contains("LocalTalkDSLStretchLabel provides (child.kind == \"\"Label\"\")", kotlin, StringComparison.Ordinal);
        Assert.Contains("LocalTalkDSLStretchLabel.current", kotlin, StringComparison.Ordinal);
        Assert.Contains("renderNode(child, stretch: child.kind == \"Label\")", swift, StringComparison.Ordinal);

        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "ResponsiveStackVerticalFill");
        Assert.True(row.Live && row.Swift && row.Kotlin);
    }
}
