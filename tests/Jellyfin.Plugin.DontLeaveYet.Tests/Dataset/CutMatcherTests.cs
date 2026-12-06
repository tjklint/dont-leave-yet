using System;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Dataset;

public class CutMatcherTests
{
    // Big Buck Bunny as stored in data/10378.json.
    private static readonly DatasetCut Bbb = new(634.6, 495, [new DatasetScene("post", 618.8, 634.3, 15.8)], 1);

    private static DatasetEntry Entry(params DatasetCut[] cuts) => new(1, 10378, "Big Buck Bunny", "scenes", cuts, "2026-12-06");

    [Fact]
    public void Same_runtime_uses_times_as_they_are()
    {
        var m = CutMatcher.Match(Entry(Bbb), 634.6);

        Assert.NotNull(m);
        Assert.Equal(MatchKind.Exact, m.Kind);
        Assert.Equal(495, m.Timestamps.CreditsStartSec);
        Assert.Equal(new CreditsScene(SceneType.Post, 618.8, 634.3), m.Timestamps.Scenes[0]);
    }

    [Fact]
    public void Longer_file_is_matched_from_the_end()
    {
        // Ten extra seconds of logos at the start shift everything by ten seconds.
        var m = CutMatcher.Match(Entry(Bbb), 644.6);

        Assert.NotNull(m);
        Assert.Equal(MatchKind.FromEnd, m.Kind);
        Assert.Equal(505, m.Timestamps.CreditsStartSec);
        Assert.Equal(628.8, m.Timestamps.Scenes[0].StartSec);
        Assert.Equal(644.3, m.Timestamps.Scenes[0].EndSec);
    }

    [Fact]
    public void Pal_speed_up_scales_every_time()
    {
        var two = new DatasetCut(7200, 6800, [new DatasetScene("post", 7150, 7190, 50)], 1);
        var m = CutMatcher.Match(Entry(two), 7200 * CutMatcher.PalRatio);

        Assert.NotNull(m);
        Assert.Equal(MatchKind.Pal, m.Kind);
        Assert.Equal(Math.Round(6800 * CutMatcher.PalRatio, 1), m.Timestamps.CreditsStartSec);
        Assert.Equal(Math.Round(7150 * CutMatcher.PalRatio, 1), m.Timestamps.Scenes[0].StartSec);
    }

    [Fact]
    public void Closest_cut_wins_when_there_are_several()
    {
        var extended = new DatasetCut(900, 760, [new DatasetScene("post", 884, 899, 16)], 1);
        var m = CutMatcher.Match(Entry(Bbb, extended), 899.5);

        Assert.NotNull(m);
        Assert.Equal(MatchKind.Exact, m.Kind);
        Assert.Equal(884, m.Timestamps.Scenes[0].StartSec);
    }

    [Fact]
    public void Very_different_runtime_does_not_match()
    {
        Assert.Null(CutMatcher.Match(Entry(Bbb), 634.6 + (20 * 60)));
        Assert.Null(CutMatcher.Match(Entry(Bbb), 0));
    }

    [Fact]
    public void Verified_no_scene_matches_with_no_scenes()
    {
        var none = new DatasetCut(634.6, null, [], 2);
        var m = CutMatcher.Match(Entry(none), 634.6);

        Assert.NotNull(m);
        Assert.Empty(m.Timestamps.Scenes);
    }

    [Fact]
    public void Unknown_scene_type_is_ignored()
    {
        var odd = new DatasetCut(634.6, 495, [new DatasetScene("pre", 618.8, 634.3, 15.8)], 1);
        Assert.Null(CutMatcher.Match(Entry(odd), 634.6));
    }
}
