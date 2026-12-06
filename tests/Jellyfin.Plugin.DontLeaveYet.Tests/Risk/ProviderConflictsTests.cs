using Jellyfin.Plugin.DontLeaveYet.Risk;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Risk;

public class ProviderConflictsTests
{
    private const string Ours = "Don't Leave Yet";

    [Fact]
    public void Other_enabled_provider_is_a_conflict()
    {
        var c = ProviderConflicts.Check("Movies", [Ours, "Intro Skipper"], [], Ours);

        Assert.True(c.OurProviderEnabled);
        Assert.Equal(["Intro Skipper"], c.OtherProviders);
        Assert.True(c.NeedsAttention);
    }

    [Fact]
    public void Disabled_others_and_ours_on_is_clean()
    {
        var c = ProviderConflicts.Check("Movies", [Ours, "Intro Skipper", "TheIntroDB"], ["intro skipper", "TheIntroDB"], Ours);

        Assert.Empty(c.OtherProviders);
        Assert.False(c.NeedsAttention);
    }

    [Fact]
    public void Our_provider_turned_off_needs_attention()
    {
        var c = ProviderConflicts.Check("Movies", [Ours], [Ours], Ours);

        Assert.False(c.OurProviderEnabled);
        Assert.True(c.NeedsAttention);
    }
}
