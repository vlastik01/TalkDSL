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

    [Fact]
    public void PopupsPageApp_as_root_unwraps_sampleMsg_delay_tick()
    {
        // Live launch prefers the selected class; if that is PopupsPageApp, Cmd delay
        // still delivers the AppShell-shaped #{ #type -> #sampleMsg. #msg -> #openedEventTick }.
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "MauiSamples", "SampleMAUI", "SampleMAUI-TalkDSL"));
        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var page = interp.Evaluate("PopupsPageApp new");
        var model = interp.SendMessage(page, "init");

        var opened = Assert.IsType<StTransition>(interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("handleOpenedEventSimplePopupButtonClicked"),
            model));
        Assert.Equal(StCmdKind.Delay, opened.Command.Kind);

        var ticked = interp.SendMessage(page, "update:model:", opened.Command.Message, opened.Model);
        var after = Assert.IsType<Dictionary<object, object?>>(ticked);
        Assert.Equal("Opened Event Popup", Dict(after, "popupTitle")?.ToString()?.Trim('\''));
    }

    [Fact]
    public void ReturnResult_close_shows_display_alert_stand_in()
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "MauiSamples", "SampleMAUI", "SampleMAUI-TalkDSL"));
        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var page = interp.Evaluate("PopupsPageApp new");
        var model = interp.SendMessage(page, "init");

        var opened = Unwrap(interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("handleReturnResultPopupButtonClicked"),
            model));
        Assert.Equal(true, Dict(Assert.IsType<Dictionary<object, object?>>(opened), "isPopupOpen"));

        var afterClose = Unwrap(interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("closeReturnResult"),
            opened));
        var closed = Assert.IsType<Dictionary<object, object?>>(afterClose);
        Assert.Equal(false, Dict(closed, "isPopupOpen"));
        Assert.Equal(true, Dict(closed, "isAlertOpen"));
        Assert.Equal("Popup Result Returned", Dict(closed, "alertTitle")?.ToString()?.Trim('\''));
        Assert.Equal("Result: Close button tapped", Dict(closed, "alertBody")?.ToString()?.Trim('\''));

        var afterOutsideOpen = Unwrap(interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("handleReturnResultPopupButtonClicked"),
            closed));
        var afterOutside = Unwrap(interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("closePopupOutside"),
            afterOutsideOpen));
        var outside = Assert.IsType<Dictionary<object, object?>>(afterOutside);
        Assert.Equal(true, Dict(outside, "isAlertOpen"));
        Assert.Contains(
            "Closed without the CLOSE button",
            Dict(outside, "alertBody")?.ToString() ?? "",
            StringComparison.Ordinal);
    }

    private static object? Unwrap(object? value) => value is StTransition t ? t.Model : value;

    [Fact]
    public void OpenedEvent_view_uses_blue_stroke_and_centered_card()
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "MauiSamples", "SampleMAUI", "SampleMAUI-TalkDSL"));
        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var page = interp.Evaluate("PopupsPageApp new");
        var model = interp.SendMessage(page, "init");
        var opened = Assert.IsType<StTransition>(interp.SendMessage(
            page,
            "update:model:",
            new StSymbol("handleOpenedEventSimplePopupButtonClicked"),
            model));
        var sampleModel = Assert.IsType<Dictionary<object, object?>>(opened.Model);

        var tree = interp.SendMessage(page, "view:dispatch:", sampleModel, new StBlock(
            new List<string> { "msg" },
            "",
            new Dictionary<string, object?>(),
            interp));
        var overlay = Assert.IsType<StWidgetNode>(tree);
        Assert.Equal("Overlay", overlay.Kind);
        var layer = overlay.Children.Last();
        Assert.Equal("ModalLayer", layer.Kind);
        var card = layer.Children[0];
        Assert.Equal("Card", card.Kind);
        Assert.Equal("#0000FF", card.Props["borderColor"]?.ToString());
        Assert.Equal(20d, Convert.ToDouble(card.Props["borderThickness"]));
        Assert.Equal("center", card.Props["alignment"]?.ToString()?.TrimStart('#'));
        Assert.Equal("#FFFFFF", card.Props["backgroundColor"]?.ToString());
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
