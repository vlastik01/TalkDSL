using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class OpenedEventPopupTests
{
    [Fact]
    public void OpenedEvent_handler_returns_delay_and_tick_updates_title()
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "MauiSamples", "SampleMAUI", "SampleMAUI-TalkDSL"));
        Assert.True(Directory.Exists(root), root);

        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var page = interp.Evaluate("PopupsPageApp new");
        var model = interp.SendMessage(page, "init");

        var opened = interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("handleOpenedEventSimplePopupButtonClicked"),
            model);

        Assert.IsType<StTransition>(opened);
        var tr = (StTransition)opened!;
        Assert.Equal(StCmdKind.Delay, tr.Command.Kind);
        Assert.Equal(1000, tr.Command.DelayMs);

        var sampleModel = Assert.IsType<Dictionary<object, object?>>(tr.Model);
        Assert.Equal(true, Dict(sampleModel, "isPopupOpen"));
        Assert.Equal("openedEvent", Dict(sampleModel, "popupKind")?.ToString()?.TrimStart('#'));
        Assert.Equal("This Title Is About To Change", Dict(sampleModel, "popupTitle")?.ToString()?.Trim('\''));

        var after = interp.SendMessage(page, "update:model:", new StSymbol("openedEventTick"), sampleModel);
        var next = Assert.IsType<Dictionary<object, object?>>(after);
        Assert.Equal("Opened Event Popup", Dict(next, "popupTitle")?.ToString()?.Trim('\''));
        Assert.Contains(
            "updated after the popup was rendered",
            Dict(next, "popupBody")?.ToString() ?? "",
            StringComparison.Ordinal);
    }

    [Fact]
    public void AppShell_forwards_openedEvent_delay_cmd()
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "MauiSamples", "SampleMAUI", "SampleMAUI-TalkDSL"));
        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var shell = interp.Evaluate("AppShellApp new");
        var model = interp.SendMessage(shell, "init");

        var selected = interp.SendMessage(
            shell,
            "update:model:",
            new Dictionary<object, object?>
            {
                [new StSymbol("type")] = new StSymbol("selectSample"),
                [new StSymbol("value")] = "Popups"
            },
            model);
        model = selected is StTransition st ? st.Model : selected;

        var opened = interp.SendMessage(
            shell,
            "update:model:",
            new Dictionary<object, object?>
            {
                [new StSymbol("type")] = new StSymbol("sampleMsg"),
                [new StSymbol("msg")] = new StSymbol("handleOpenedEventSimplePopupButtonClicked")
            },
            model);

        Assert.IsType<StTransition>(opened);
        var tr = (StTransition)opened!;
        Assert.Equal(StCmdKind.Delay, tr.Command.Kind);

        var shellModel = Assert.IsType<Dictionary<object, object?>>(tr.Model);
        var sampleModel = Assert.IsType<Dictionary<object, object?>>(Dict(shellModel, "sampleModel"));
        Assert.Equal(true, Dict(sampleModel, "isPopupOpen"));

        var ticked = interp.SendMessage(
            shell,
            "update:model:",
            tr.Command.Message,
            shellModel);
        var afterShell = ticked is StTransition t2 ? t2.Model : ticked;
        var afterSample = Assert.IsType<Dictionary<object, object?>>(
            Dict(Assert.IsType<Dictionary<object, object?>>(afterShell), "sampleModel"));
        Assert.Equal("Opened Event Popup", Dict(afterSample, "popupTitle")?.ToString()?.Trim('\''));
    }

    private static object? Dict(Dictionary<object, object?> d, string key)
    {
        foreach (var kv in d)
        {
            var k = kv.Key is StSymbol s ? s.Name : kv.Key?.ToString();
            if (string.Equals(k, key, StringComparison.Ordinal))
                return kv.Value;
        }
        return null;
    }
}
