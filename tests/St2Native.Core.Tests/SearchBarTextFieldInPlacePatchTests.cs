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
    public void PropertyTrigger_focus_fill_overrides_Fluent_TextControl_resources_on_Live_and_desktop()
    {
        // Fluent :focus paints PART_BorderElement from TextControlBackgroundFocused, which
        // outranks TextBox.Background — setting Background alone leaves the amber invisible.
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var live = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "MainWindow.axaml.cs"));
        var desktop = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "CSharpDesktopEmitter.cs"));
        foreach (var src in new[] { live, desktop })
        {
            Assert.Contains("\"TextControlBackgroundFocused\"", src, StringComparison.Ordinal);
            Assert.Contains("\"TextControlForegroundFocused\"", src, StringComparison.Ordinal);
            Assert.Contains("\"TextControlPlaceholderForegroundFocused\"", src, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Live_colorTo_animation_drives_TextBox_fill_for_trigger_enter_exit_actions()
    {
        // FadeTriggerAction → animateOnFocus:/animateOnBlur: colorTo. Live must tween the TextBox
        // through Fluent resources and not let focus chrome snap the fill back to idle.
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var live = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "MainWindow.axaml.cs"));
        Assert.Contains("HOST_PARITY: TextFieldColorToFluentResources", live, StringComparison.Ordinal);
        Assert.Contains("case TextBox fieldBox:", live, StringComparison.Ordinal);
        Assert.Contains("AnimationOwnsSurface", live, StringComparison.Ordinal);
        Assert.Contains("ColorAnimationGenerations", live, StringComparison.Ordinal);
        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "TextFieldColorToFluentResources");
        Assert.True(row.Live);
        Assert.True(row.Kotlin);
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        Assert.Contains("androidx.compose.animation.Animatable(fadeIdleBg)", kotlin, StringComparison.Ordinal);
        Assert.Contains("val idleBg = if (fadeOwnsFill) fadeFill.value", kotlin, StringComparison.Ordinal);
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
