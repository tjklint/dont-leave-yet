using System;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Segments;

public class SegmentAdjusterTests
{
    private static long S(double seconds) => (long)(seconds * TimeSpan.TicksPerSecond);

    private static (double Start, double End)[] Sec(System.Collections.Generic.IEnumerable<AdjustedOutro> outros)
        => outros.Select(o => (o.StartTicks / 1e7, o.EndTicks / 1e7)).ToArray();

    [Fact]
    public void Intro_skippers_outro_to_the_end_is_cut_at_the_scene()
    {
        var result = SegmentAdjuster.Adjust(
            [new SegmentSpan(S(490), S(634.6))],
            [new CreditsScene(SceneType.Post, 618.8, 634.3)]);

        // The bit after the scene is under 3 s, so it goes.
        Assert.Equal([(490.0, 618.8)], Sec(result));
    }

    [Fact]
    public void Mid_and_post_scenes_split_one_outro_into_pieces()
    {
        var result = SegmentAdjuster.Adjust(
            [new SegmentSpan(S(8000), S(8600))],
            [new CreditsScene(SceneType.Mid, 8100, 8200), new CreditsScene(SceneType.Post, 8500, 8560)]);

        Assert.Equal([(8000.0, 8100.0), (8200.0, 8500.0), (8560.0, 8600.0)], Sec(result));
        Assert.All(result, o => Assert.Equal(0, o.SourceIndex));
    }

    [Fact]
    public void Overlapping_outros_from_two_plugins_become_one()
    {
        var result = SegmentAdjuster.Adjust(
            [new SegmentSpan(S(495), S(618.8)), new SegmentSpan(S(490), S(634.6))],
            [new CreditsScene(SceneType.Post, 618.8, 634.3)]);

        var only = Assert.Single(result);
        Assert.Equal((490.0, 618.8), (only.StartTicks / 1e7, only.EndTicks / 1e7));
        Assert.Equal(1, only.SourceIndex);
    }

    [Fact]
    public void Outros_that_miss_the_scenes_are_left_alone()
    {
        var outros = new[] { new SegmentSpan(S(100), S(200)), new SegmentSpan(S(150), S(300)) };

        var result = SegmentAdjuster.Adjust(outros, [new CreditsScene(SceneType.Post, 618.8, 634.3)]);

        Assert.Equal([(100.0, 200.0), (150.0, 300.0)], Sec(result));
    }

    [Fact]
    public void No_scenes_means_no_change()
    {
        var result = SegmentAdjuster.Adjust([new SegmentSpan(S(490), S(634.6))], []);

        Assert.Equal([(490.0, 634.6)], Sec(result));
    }

    [Fact]
    public void An_outro_starting_inside_a_scene_keeps_the_part_after_it()
    {
        var result = SegmentAdjuster.Adjust(
            [new SegmentSpan(S(8150), S(8600))],
            [new CreditsScene(SceneType.Mid, 8100, 8200)]);

        Assert.Equal([(8200.0, 8600.0)], Sec(result));
    }
}
