using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class OnIdiomResolverTests
{
    [Fact]
    public void Phone_picks_the_phone_track_and_hides_the_desktop_panel()
    {
        Assert.Equal("*", OnIdiomResolver.ResolveValue("{OnIdiom Phone='*', Default='*,500'}", isPhone: true));
        Assert.Equal(false, OnIdiomResolver.ResolveValue("{OnIdiom Phone=False, Default=True}", isPhone: true));
        Assert.Equal(25d, OnIdiomResolver.ResolveValue("{OnIdiom Phone=25, Default=50}", isPhone: true));
        Assert.Equal("15,0", OnIdiomResolver.ResolveValue("{OnIdiom Phone='15,0', Default='25,0'}", isPhone: true));
    }

    [Fact]
    public void Desktop_picks_default_when_desktop_is_absent()
    {
        Assert.Equal("*,500", OnIdiomResolver.ResolveValue("{OnIdiom Phone='*', Default='*,500'}", isPhone: false));
        Assert.Equal(true, OnIdiomResolver.ResolveValue("{OnIdiom Phone=False, Default=True}", isPhone: false));
        Assert.Equal(50d, OnIdiomResolver.ResolveValue("{OnIdiom Phone=25, Default=50}", isPhone: false));
        Assert.Equal("68,*", OnIdiomResolver.ResolveValue("{OnIdiom Phone='*', Default='68,*'}", isPhone: false));
    }

    [Fact]
    public void Plain_values_pass_through()
    {
        Assert.Equal("*,500", OnIdiomResolver.ResolveValue("*,500", isPhone: true));
        Assert.Null(OnIdiomResolver.ResolveValue(null, isPhone: false));
        Assert.Equal(true, OnIdiomResolver.ResolveValue(true, isPhone: true));
    }
}
