using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class WordPuzzleLogicTests
{
    [Fact]
    public void Slide_moves_a_tile_into_the_empty_square_and_randomize_shuffles()
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "..", "maui-samples", "11.0", "Apps", "WordPuzzle", "WordPuzzle-TalkDSL"));
        Assert.True(Directory.Exists(root), root);

        var ws = new SmalltalkWorkspace(root);
        ws.Reload();
        var interp = ws.Interpreter;
        var page = interp.Evaluate("WordPuzzleApp new");
        var model = Assert.IsType<Dictionary<object, object?>>(interp.SendMessage(page, "init"));
        Assert.Equal("00:00:00", Dict(model, "timeText")?.ToString());
        Assert.Equal(0, Convert.ToInt32(Order(model)[15]));

        model = Send(interp, page, model, new Dictionary<object, object?>
        {
            [new StSymbol("type")] = new StSymbol("tap"),
            [new StSymbol("row")] = 4,
            [new StSymbol("col")] = 3
        });
        var order = Order(model);
        Assert.Equal(0, Convert.ToInt32(order[14]));
        Assert.Equal(15, Convert.ToInt32(order[15]));
        Assert.Equal(3, Convert.ToInt32(Dict(model, "emptyCol")));

        var shuffled = Send(interp, page, model, new StSymbol("randomize"));
        Assert.Equal(true, Dict(shuffled, "playing"));
        Assert.NotEqual(
            string.Join(",", order.Select(x => Convert.ToInt32(x))),
            string.Join(",", Order(shuffled).Select(x => Convert.ToInt32(x))));

        var tree = interp.SendMessage(page, "view:dispatch:", shuffled, interp.Evaluate("[ :msg | msg ]"));
        var rootWidget = Assert.IsType<StWidgetNode>(tree);
        Assert.Equal("HorizontalStack", rootWidget.Kind);
        Assert.Contains(rootWidget.Children, c => c.Kind == "Card");
    }

    private static List<object?> Order(Dictionary<object, object?> model)
        => Assert.IsType<List<object?>>(Dict(model, "order"));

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
