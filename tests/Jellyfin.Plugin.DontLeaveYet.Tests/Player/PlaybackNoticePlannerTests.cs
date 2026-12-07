using System;
using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Player;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Player;

public class PlaybackNoticePlannerTests
{
    private static readonly SceneTimestamps Bbb = new(495, 634.6, [new CreditsScene(SceneType.Post, 618.8, 634.3)]);

    private static long S(double seconds) => (long)(seconds * TimeSpan.TicksPerSecond);

    [Fact]
    public void No_scene_means_no_notice()
    {
        Assert.Null(PlaybackNoticePlanner.Plan(CreditsScenes.None, null, [new SegmentSpan(S(495), S(634))], S(634.6), new PluginConfiguration()));
    }

    [Fact]
    public void Our_split_outro_lands_on_the_scene()
    {
        var notice = PlaybackNoticePlanner.Plan(CreditsScenes.None, Bbb, [new SegmentSpan(S(495), S(618.8))], S(634.6), new PluginConfiguration());

        Assert.NotNull(notice);
        Assert.Equal(495, notice.CreditsStartSec);
        Assert.True(notice.SkipLandsOnScene);
        Assert.Equal(PlaybackNoticePlanner.SkipToScene, notice.SkipLabel);
        Assert.Equal("Post-credits scene coming", notice.Message);
    }

    [Fact]
    public void Spoiler_safe_says_nothing_about_the_scene()
    {
        var notice = PlaybackNoticePlanner.Plan(CreditsScenes.None, Bbb, [new SegmentSpan(S(495), S(618.8))], S(634.6), new PluginConfiguration { SpoilerSafe = true });

        Assert.Null(Assert.Single(notice!.Scenes).Type);
        Assert.Equal(PlaybackNoticePlanner.SkipCredits, notice.SkipLabel);
        Assert.Null(notice.Message);
        Assert.True(notice.SkipLandsOnScene); // Skip still stops at the scene
    }

    [Fact]
    public void Detailed_mode_names_the_scene()
    {
        var notice = PlaybackNoticePlanner.Plan(CreditsScenes.None, Bbb, [], S(634.6), new PluginConfiguration { SpoilerSafe = false });

        Assert.Equal("post", Assert.Single(notice!.Scenes).Type);
        Assert.Equal("Post-credits scene coming", notice.Message);
    }

    [Fact]
    public void Another_providers_outro_over_the_scene_is_called_out()
    {
        var notice = PlaybackNoticePlanner.Plan(CreditsScenes.None, Bbb, [new SegmentSpan(S(490), S(634.6))], S(634.6), new PluginConfiguration());

        Assert.False(notice!.SkipLandsOnScene);
        Assert.Equal(PlaybackNoticePlanner.SkipMissesScene, notice.SkipLabel);
    }

    [Fact]
    public void Flags_only_use_the_outro_start_for_timing()
    {
        var notice = PlaybackNoticePlanner.Plan(new CreditsScenes(false, true), null, [new SegmentSpan(S(5600), S(6000))], S(6000), new PluginConfiguration());

        Assert.Equal(5600, notice!.CreditsStartSec);
        Assert.Equal(5600, notice.NoticeAtSec);
        Assert.Empty(notice.Scenes);
        Assert.False(notice.SkipLandsOnScene);
        Assert.Equal(PlaybackNoticePlanner.SkipMissesScene, notice.SkipLabel);
    }

    [Fact]
    public void Flags_only_with_a_short_outro_leave_the_button_alone()
    {
        var notice = PlaybackNoticePlanner.Plan(new CreditsScenes(false, true), null, [new SegmentSpan(S(5600), S(5700))], S(6000), new PluginConfiguration());

        Assert.Null(notice!.SkipLabel);
    }

    [Fact]
    public void Flags_only_without_an_outro_have_no_timing()
    {
        var notice = PlaybackNoticePlanner.Plan(new CreditsScenes(true, false), null, [], S(6000), new PluginConfiguration { SpoilerSafe = false });

        Assert.Null(notice!.CreditsStartSec);
        Assert.Equal(5400, notice.NoticeAtSec);
        Assert.Equal("Mid-credits scene coming", notice.Message);
    }
}
