using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// Locks reusable NavigationPage slide helpers (NavStackChrome + Anim slide kinds).
/// </summary>
public class NavStackChromeBundledTests
{
    [Fact]
    public void Bundled_gaps_define_nav_stack_chrome_and_slide_specs()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var navMd = File.ReadAllText(Path.Combine(
            repo!,
            "src/St2Native.Core/Migration/Maui/BundledResolvedGaps/NavStackChrome.md"));
        var animMd = File.ReadAllText(Path.Combine(
            repo,
            "src/St2Native.Core/Migration/Maui/BundledResolvedGaps/Anim.md"));
        var templateSt = File.ReadAllText(Path.Combine(
            repo,
            "MauiSamples/SampleMAUI/SampleMAUI-TalkDSL/Shared/NavStackChrome.st"));

        Assert.Contains("NavStackChrome class >> withNav:", navMd, StringComparison.Ordinal);
        Assert.Contains("applyToScroll:", navMd, StringComparison.Ordinal);
        Assert.Contains("slideInFromRight", animMd, StringComparison.Ordinal);
        Assert.Contains("#ms -> 320", animMd, StringComparison.Ordinal);
        Assert.Contains("NavStackChrome class >> applyToScroll:", templateSt, StringComparison.Ordinal);
        Assert.Contains("Cmd animate: animKey", templateSt, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_declares_NavStackChrome_navigation_helpers()
    {
        Assert.True(BuiltInClassCatalog.TryGet("NavStackChrome", out var def));
        Assert.Contains(def!.Methods, m => m.Selector == "withNav:model:");
        Assert.Contains(def.Methods, m => m.Selector == "applyToScroll:model:");
    }
}