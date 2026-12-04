using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class AppThemeBindingResolverTests
{
    [Theory]
    [InlineData("{AppThemeBinding Light=Green, Dark=Red}", false, "Green")]
    [InlineData("{AppThemeBinding Light=Green, Dark=Red}", true, "Red")]
    [InlineData("{AppThemeBinding Light=dotnet_bot.png, Dark=avatar_icon.png}", true, "avatar_icon.png")]
    [InlineData("{AppThemeBinding Light={StaticResource White}, Dark={StaticResource Gray950}}", false, "White")]
    [InlineData("{mct:AppThemeBinding Light=#FFFFFF, Dark=#212121}", true, "#212121")]
    public void TryResolve_picks_light_or_dark_side(string raw, bool isDark, string expected)
    {
        Assert.True(AppThemeBindingResolver.TryResolve(raw, isDark, out var resolved));
        Assert.Equal(expected, resolved);
    }

    [Fact]
    public void BuildBindingMarkup_round_trips_through_TryResolve()
    {
        var markup = AppThemeBindingResolver.BuildBindingMarkup("Green", "Red");
        Assert.True(AppThemeBindingResolver.TryResolve(markup, isDark: false, out var light));
        Assert.True(AppThemeBindingResolver.TryResolve(markup, isDark: true, out var dark));
        Assert.Equal("Green", light);
        Assert.Equal("Red", dark);
    }
}
