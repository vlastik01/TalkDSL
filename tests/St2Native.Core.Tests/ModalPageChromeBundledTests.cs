using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// Locks reusable PushModalAsync slide helpers (ModalPageChrome + Anim modalSlide*).
/// </summary>
public class ModalPageChromeBundledTests
{
    [Fact]
    public void Bundled_gaps_define_modal_page_chrome_and_slide_specs()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var modalMd = File.ReadAllText(Path.Combine(
            repo!,
            "src/St2Native.Core/Migration/Maui/BundledResolvedGaps/ModalPageChrome.md"));
        var animMd = File.ReadAllText(Path.Combine(
            repo,
            "src/St2Native.Core/Migration/Maui/BundledResolvedGaps/Anim.md"));
        var templateSt = File.ReadAllText(Path.Combine(
            repo,
            "MauiSamples/SampleMAUI/SampleMAUI-TalkDSL/Shared/ModalPageChrome.st"));

        Assert.Contains("ModalPageChrome class >> withModal:", modalMd, StringComparison.Ordinal);
        Assert.Contains("withModalPop:", modalMd, StringComparison.Ordinal);
        Assert.Contains("applyToPage:", modalMd, StringComparison.Ordinal);
        Assert.Contains("modalSlideUp", animMd, StringComparison.Ordinal);
        Assert.Contains("modalSlideDown", animMd, StringComparison.Ordinal);
        Assert.Contains("#ms -> 320", animMd, StringComparison.Ordinal);
        Assert.Contains("ModalPageChrome class >> applyToPage:", templateSt, StringComparison.Ordinal);
        Assert.Contains("stackBase: basePage modal: modalPage model: model", templateSt, StringComparison.Ordinal);
        Assert.Contains("Overlay new", templateSt, StringComparison.Ordinal);
        Assert.Contains("Cmd animate: #modalPage", templateSt, StringComparison.Ordinal);
        Assert.Contains("modalPopFinished", templateSt, StringComparison.Ordinal);
        Assert.Contains("stackBase:modal:model:", modalMd, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_declares_ModalPageChrome_navigation_helpers()
    {
        Assert.True(BuiltInClassCatalog.TryGet("ModalPageChrome", out var def));
        Assert.Contains(def!.Methods, m => m.Selector == "withModal:model:");
        Assert.Contains(def.Methods, m => m.Selector == "withModalPop:");
        Assert.Contains(def.Methods, m => m.Selector == "applyToPage:model:");
        Assert.Contains(def.Methods, m => m.Selector == "stackBase:modal:model:");
    }
}
