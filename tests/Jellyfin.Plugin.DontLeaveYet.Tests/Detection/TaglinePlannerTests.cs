using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Detection;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Detection;

public class TaglinePlannerTests
{
    private static readonly PluginConfiguration Config = new();
    private static readonly System.Collections.Generic.IReadOnlyList<string> Banners = TaglinePlanner.PossibleBanners(Config);

    [Fact]
    public void Banner_is_prefixed_to_existing_tagline()
    {
        Assert.Equal(
            "Stay after the credits · Heroes aren't born. They're built.",
            TaglinePlanner.Plan("Heroes aren't born. They're built.", "Stay after the credits", Banners));
    }

    [Fact]
    public void Banner_alone_when_there_is_no_tagline()
    {
        Assert.Equal("Stay after the credits", TaglinePlanner.Plan(null, "Stay after the credits", Banners));
    }

    [Fact]
    public void Applying_twice_changes_nothing()
    {
        Assert.Null(TaglinePlanner.Plan("Stay after the credits · Built.", "Stay after the credits", Banners));
    }

    [Fact]
    public void Removing_banner_restores_original()
    {
        Assert.Equal("Built.", TaglinePlanner.Plan("Stay after the credits · Built.", null, Banners));
        Assert.Equal(string.Empty, TaglinePlanner.Plan("Stay after the credits", null, Banners));
    }

    [Fact]
    public void Switching_banner_keeps_original()
    {
        Assert.Equal(
            "Mid-credits scene and Post-credits scene · Built.",
            TaglinePlanner.Plan("Stay after the credits · Built.", "Mid-credits scene and Post-credits scene", Banners));
    }

    [Fact]
    public void Unrelated_tagline_is_left_alone_when_not_flagged()
    {
        Assert.Null(TaglinePlanner.Plan("Just a tagline", null, Banners));
    }

    [Fact]
    public void BannerFor_joins_detailed_labels()
    {
        Assert.Equal("Mid-credits scene and Post-credits scene", TaglinePlanner.BannerFor(["Mid-credits scene", "Post-credits scene"]));
        Assert.Null(TaglinePlanner.BannerFor([]));
    }
}
