using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiColorTriggerActionExtractorTests
{
    private static Dictionary<string, string> Attrs(string name, string value)
        => new(StringComparer.Ordinal) { [name] = value };

    [Fact]
    public void Sample_FadeTriggerAction_fades_white_to_magenta_and_back()
    {
        const string src = """
            public class FadeTriggerAction : TriggerAction<VisualElement>
            {
                public int StartsFrom { set; get; }
                protected override void Invoke(VisualElement sender)
                {
                    sender.Animate("FadeTriggerAction", new Animation((d) =>
                    {
                        var val = StartsFrom == 1 ? d : 1 - d;
                        sender.BackgroundColor = Color.FromRgb(1, val, 1);
                    }),
                    length: 1000,
                    easing: Easing.Linear);
                }
            }
            """;
        var spec = MauiColorTriggerActionExtractor.Parse(src, Attrs("StartsFrom", "0"), Attrs("StartsFrom", "1"));
        Assert.NotNull(spec);
        Assert.Equal("#FF00FF", spec!.EnterBackground);
        Assert.Equal("#FFFFFF", spec.ExitBackground);
        Assert.Equal(1000, spec.Ms);
        Assert.Equal("Linear", spec.Easing);
    }

    [Fact]
    public void Custom_TriggerAction_colors_length_and_easing_are_read_from_source()
    {
        const string src = """
            public class TintAction : TriggerAction<VisualElement>
            {
                public int Mode { set; get; }
                protected override void Invoke(VisualElement sender)
                {
                    sender.Animate("Tint", new Animation(t =>
                    {
                        var k = Mode == 1 ? t : 1 - t;
                        sender.BackgroundColor = Color.FromRgb(k, 1, 1);
                    }), length: 400, easing: Easing.CubicOut);
                }
            }
            """;
        var spec = MauiColorTriggerActionExtractor.Parse(src, Attrs("Mode", "0"), Attrs("Mode", "1"));
        Assert.NotNull(spec);
        Assert.Equal("#00FFFF", spec!.EnterBackground);
        Assert.Equal("#FFFFFF", spec.ExitBackground);
        Assert.Equal(400, spec.Ms);
        Assert.Equal("CubicOut", spec.Easing);
    }

    [Fact]
    public void Missing_source_falls_back_to_sample_fade()
    {
        var spec = MauiColorTriggerActionExtractor.Resolve(
            Path.Combine(Path.GetTempPath(), "no-such-maui-" + Guid.NewGuid().ToString("N")),
            "FadeTriggerAction",
            Attrs("StartsFrom", "0"),
            Attrs("StartsFrom", "1"));
        Assert.Equal(MauiColorTriggerActionExtractor.SampleFadeDefault, spec);
    }
}
