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
