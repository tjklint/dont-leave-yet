using System;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Risk;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Risk;

public class OutroRiskTests
{
    private static long S(double seconds) => (long)(seconds * TimeSpan.TicksPerSecond);

    private static readonly CreditsScenes Post = new(false, true);

    [Fact]
    public void Outro_to_the_end_is_at_risk()
    {
        Assert.Equal(0, OutroRisk.SecondsFromEnd(Post, S(6000), [new SegmentSpan(S(5600), S(6000))]));
    }

    [Fact]
    public void Outro_ending_within_tolerance_is_at_risk()
    {
        Assert.Equal(12, OutroRisk.SecondsFromEnd(Post, S(6000), [new SegmentSpan(S(5600), S(5988))]));
    }

    [Fact]
    public void Outro_that_stops_well_before_the_end_is_safe()
    {
        Assert.Null(OutroRisk.SecondsFromEnd(Post, S(6000), [new SegmentSpan(S(5600), S(5900))]));
    }

    [Fact]
    public void Latest_outro_wins_when_there_are_several()
    {
        Assert.Equal(0, OutroRisk.SecondsFromEnd(
            Post,
            S(6000),
            [new SegmentSpan(S(5600), S(5800)), new SegmentSpan(S(5850), S(6005))]));
    }

    [Fact]
    public void No_scene_no_outro_or_unknown_runtime_is_not_reported()
    {
        Assert.Null(OutroRisk.SecondsFromEnd(CreditsScenes.None, S(6000), [new SegmentSpan(S(5600), S(6000))]));
        Assert.Null(OutroRisk.SecondsFromEnd(Post, S(6000), []));
        Assert.Null(OutroRisk.SecondsFromEnd(Post, null, [new SegmentSpan(S(5600), S(6000))]));
    }
}

public class OutroRiskWithTimestampsTests
{
    private static long S(double seconds) => (long)(seconds * TimeSpan.TicksPerSecond);

    [Fact]
    public void Our_split_outro_ending_at_the_scene_is_not_a_risk()
    {
        // Big Buck Bunny: our Outro 8:15-10:18.8, scene starts 10:18.8.
        Assert.Null(OutroRisk.CoveredSceneSeconds([618.8], [new SegmentSpan(S(495), S(618.8))]));
    }

    [Fact]
    public void Another_providers_outro_over_the_scene_is_a_risk()
    {
        var covered = OutroRisk.CoveredSceneSeconds(
            [618.8],
            [new SegmentSpan(S(495), S(618.8)), new SegmentSpan(S(495), S(634.6))]);

        Assert.NotNull(covered);
        Assert.Equal(15.8, covered.Value, 1);
    }

    [Fact]
    public void Outro_after_the_scene_is_not_a_risk()
    {
        Assert.Null(OutroRisk.CoveredSceneSeconds([7100], [new SegmentSpan(S(7200), S(7600))]));
    }
}
