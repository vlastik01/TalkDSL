using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class RpnCalculatorLogicTests
{
    [Fact]
    public void Wikipedia_example_is_33_and_view_is_a_landscape_grid()
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "..", "maui-samples", "11.0", "Apps", "RpnCalculator", "RpnCalculator-TalkDSL"));
        Assert.True(Directory.Exists(root), root);

        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var page = interp.Evaluate("RpnCalculatorApp new");
        var model = Assert.IsType<Dictionary<object, object?>>(interp.SendMessage(page, "init"));

        // 5 ENTER 3 ENTER 4 ENTER + × 2 ENTER −  →  33
        model = Digit(interp, page, model, "5");
        model = Send(interp, page, model, new StSymbol("enter"));
        model = Digit(interp, page, model, "3");
        model = Send(interp, page, model, new StSymbol("enter"));
        model = Digit(interp, page, model, "4");
        model = Send(interp, page, model, new StSymbol("enter"));
        model = Op(interp, page, model, "binaryOperation", "add");
        model = Op(interp, page, model, "binaryOperation", "multiply");
        model = Digit(interp, page, model, "2");
        model = Send(interp, page, model, new StSymbol("enter"));
        model = Op(interp, page, model, "binaryOperation", "subtract");

        Assert.Equal("33", Dict(model, "xStackValue")?.ToString());
        Assert.Equal("", Dict(model, "yStackValue")?.ToString());
        Assert.Equal("0", Dict(model, "entry")?.ToString());

        var typed = Assert.IsType<Dictionary<object, object?>>(interp.SendMessage(page, "init"));
        typed = Digit(interp, page, typed, "2");
        typed = Digit(interp, page, typed, "2");
        typed = Op(interp, page, typed, "binaryOperation", "add");
        typed = Digit(interp, page, typed, "2");
        Assert.Equal("222", Dict(typed, "entry")?.ToString());
        Assert.Equal("", Dict(typed, "xStackValue")?.ToString());

        typed = Assert.IsType<Dictionary<object, object?>>(interp.SendMessage(page, "init"));
        typed = Digit(interp, page, typed, "2");
        typed = Digit(interp, page, typed, "2");
        typed = Send(interp, page, typed, new StSymbol("enter"));
        typed = Digit(interp, page, typed, "2");
        typed = Send(interp, page, typed, new StSymbol("enter"));
        typed = Op(interp, page, typed, "binaryOperation", "add");
        Assert.Equal("0", Dict(typed, "entry")?.ToString());
        Assert.Equal("24", Dict(typed, "xStackValue")?.ToString());

        var dispatch = interp.Evaluate("[ :msg | msg ]");
        var tree = interp.SendMessage(page, "view:dispatch:", model, dispatch);
        var grid = Assert.IsType<StWidgetNode>(tree);
        Assert.Equal("Grid", grid.Kind);
        Assert.Equal(8d, Convert.ToDouble(grid.Props["columns"]));
        Assert.Equal(6d, Convert.ToDouble(grid.Props["rows"]));
        Assert.Contains(grid.Children, c => c.Kind == "Card" && Convert.ToDouble(c.Props["columnSpan"]) == 4);
        Assert.Contains(grid.Children, c => c.Kind == "Button" && c.Props["text"]?.ToString() == "ENTER");
    }

    private static Dictionary<object, object?> Digit(
        SmalltalkInterpreter interp, object? page, Dictionary<object, object?> model, string digit)
        => Op(interp, page, model, "digit", digit);

    private static Dictionary<object, object?> Op(
        SmalltalkInterpreter interp, object? page, Dictionary<object, object?> model, string type, string value)
        => Send(interp, page, model, new Dictionary<object, object?>
        {
            [new StSymbol("type")] = new StSymbol(type),
            [new StSymbol("value")] = value
        });

    private static Dictionary<object, object?> Send(
        SmalltalkInterpreter interp, object? page, Dictionary<object, object?> model, object msg)
    {
        var result = interp.SendMessage(page, "update:model:", msg, model);
        if (result is StTransition tr)
            result = tr.Model;
        return Assert.IsType<Dictionary<object, object?>>(result);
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
