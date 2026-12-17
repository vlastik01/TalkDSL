using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// Live SearchBar chrome wraps TextBox in Border→Grid. In-place MVU patch must unwrap it
/// or each keystroke replaces the editor and focus is lost.
/// </summary>
public class SearchBarTextFieldInPlacePatchTests
{
    [Fact]
    public void Live_FindMountedTextBox_unwraps_SearchBar_grid_chrome()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var live = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "MainWindow.axaml.cs"));
        Assert.Contains("HOST_PARITY: SearchBarTextFieldInPlacePatch", live, StringComparison.Ordinal);
        Assert.Contains("FindMountedTextBox", live, StringComparison.Ordinal);
        Assert.Contains("shell.Child is Grid grid", live, StringComparison.Ordinal);
        Assert.Contains("TryPatchTextFieldInPlace", live, StringComparison.Ordinal);
        // Property trigger amber fill: chrome must patch while the field stays focused.
        Assert.Contains("HOST_PARITY: TextFieldFocusChromeInPlacePatch", live, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: TextFieldPropertyTrigger", live, StringComparison.Ordinal);
        Assert.Contains("WireTextFieldPropertyTriggerChrome", live, StringComparison.Ordinal);
        Assert.Contains("focusBackgroundColor", live, StringComparison.Ordinal);
        Assert.Contains("ApplyTextFieldChromeFromNode", live, StringComparison.Ordinal);
        Assert.Contains("_suppressTextFieldBlurDispatch", live, StringComparison.Ordinal);
    }

    [Fact]
    public void HostParity_TextFieldPropertyTrigger_is_closed()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "TextFieldPropertyTrigger");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }

    [Fact]
    public void HostParity_SearchBarTextFieldInPlacePatch_is_closed()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "SearchBarTextFieldInPlacePatch");
        Assert.True(row.Live);
        Assert.True(row.Swift);
        Assert.True(row.Kotlin);
        Assert.False(row.IsGap);
    }
}
