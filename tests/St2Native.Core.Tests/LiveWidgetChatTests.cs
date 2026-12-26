using St2Native.Core.Designer;
using Xunit;

namespace St2Native.Core.Tests;

public class LiveWidgetChatTests
{
    private static readonly LiveWidgetProperty[] CardProps =
    [
        new("padding", "14", false, true),
        new("cornerRadius", "18", false, true),
        new("backgroundColor", "'#FFFFFF'", false, true),
        new("borderThickness", "10", false, true)
    ];

    private static IReadOnlyList<LiveWidgetOption> CardOptions => LiveWidgetSource.OptionsFor("Card");

    [Fact]
    public void Sets_padding_from_english_and_cascade()
    {
        var english = LiveWidgetChat.Plan("set padding to 20", "Card", CardProps, CardOptions);
        Assert.True(english.Understood);
        Assert.Equal(LiveWidgetChatOp.Set, english.Edits[0].Op);
        Assert.Equal("padding", english.Edits[0].Key);
        Assert.Equal("20", english.Edits[0].Value);

        var cascade = LiveWidgetChat.Plan("padding: 18; cornerRadius: 24", "Card", CardProps, CardOptions);
        Assert.True(cascade.Understood);
        Assert.Equal(2, cascade.Edits.Count);
        Assert.Equal("18", cascade.Edits[0].Value);
        Assert.Equal("cornerRadius", cascade.Edits[1].Key);
        Assert.Equal("24", cascade.Edits[1].Value);
    }

    [Fact]
    public void Maps_background_and_color_names()
    {
        var plan = LiveWidgetChat.Plan("make background white", "Card", CardProps, CardOptions);
        Assert.True(plan.Understood);
        Assert.Equal("backgroundColor", plan.Edits[0].Key);
        Assert.Equal("#FFFFFF", plan.Edits[0].Value);
    }

    [Fact]
    public void Border_with_a_number_means_thickness()
    {
        var plan = LiveWidgetChat.Plan("set border to 2", "Card", CardProps, CardOptions);
        Assert.True(plan.Understood);
        Assert.Equal("borderThickness", plan.Edits[0].Key);
        Assert.Equal("2", plan.Edits[0].Value);
    }

    [Fact]
    public void Increase_padding_uses_the_current_number()
    {
        var plan = LiveWidgetChat.Plan("increase padding by 4", "Card", CardProps, CardOptions);
        Assert.True(plan.Understood);
        Assert.Equal("18", plan.Edits[0].Value);
    }

    [Fact]
    public void Lists_and_answers_questions_without_edits()
    {
        var list = LiveWidgetChat.Plan("list", "Card", CardProps, CardOptions);
        Assert.True(list.Understood);
        Assert.DoesNotContain(list.Edits, e => e.Op is LiveWidgetChatOp.Set or LiveWidgetChatOp.Remove);
        Assert.Contains("padding 14", list.Reply);

        var query = LiveWidgetChat.Plan("what's the padding?", "Card", CardProps, CardOptions);
        Assert.True(query.Understood);
        Assert.Contains("14", query.Reply);
    }

    [Fact]
    public void Unknown_property_is_rejected()
    {
        var plan = LiveWidgetChat.Plan("set flux to 3", "Card", CardProps, CardOptions);
        Assert.False(plan.Understood);
        Assert.Empty(plan.Edits);
    }
}
