using St2Native.Core.Designer;
using Xunit;

namespace St2Native.Core.Tests;

public class LiveWidgetAgentPlanTests
{
    [Fact]
    public void Reads_reply_and_edits_from_json()
    {
        var plan = LiveWidgetAgentPlan.Parse("""
            {"reply":"Restored the border color.","edits":[{"op":"restore","key":"borderColor"},{"op":"set","key":"padding","value":"20"}]}
            """);
        Assert.Equal("Restored the border color.", plan.Reply);
        Assert.Equal(2, plan.Edits.Count);
        Assert.Equal("restore", plan.Edits[0].Op);
        Assert.Equal("borderColor", plan.Edits[0].Key);
        Assert.Equal("20", plan.Edits[1].Value);
    }

    [Fact]
    public void Reads_json_inside_a_fence()
    {
        var plan = LiveWidgetAgentPlan.Parse("""
            ```json
            {"reply":"Set padding.","edits":[{"op":"set","key":"padding","value":"18"}]}
            ```
            """);
        Assert.Equal("padding", plan.Edits[0].Key);
        Assert.Equal("18", plan.Edits[0].Value);
    }

    [Fact]
    public void Plain_text_has_no_edits()
    {
        var plan = LiveWidgetAgentPlan.Parse("Padding is 14.");
        Assert.Equal("Padding is 14.", plan.Reply);
        Assert.Empty(plan.Edits);
    }
}
