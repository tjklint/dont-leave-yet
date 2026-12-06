using Jellyfin.Plugin.DontLeaveYet.Segments;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Segments;

public class OutroPlannerTests
{
    [Fact]
    public void Post_credits_scene_splits_credits_in_two()
    {
        // Big Buck Bunny: credits at 8:10, post-credits gag 9:40-9:54, file ends 9:56.
        var ts = new SceneTimestamps(490, 596, [new CreditsScene(SceneType.Post, 580, 594)]);

        var spans = OutroPlanner.Plan(ts, 596);

        // The 2 s tail after the scene is too short to bother with.
        Assert.Equal([new OutroSpan(490, 580)], spans);
    }

    [Fact]
    public void Mid_and_post_scenes_give_three_segments()
    {
        var ts = new SceneTimestamps(
            7000,
            7600,
            [new CreditsScene(SceneType.Post, 7500, 7560), new CreditsScene(SceneType.Mid, 7100, 7200)]);

        Assert.Equal(
            [new OutroSpan(7000, 7100), new OutroSpan(7200, 7500), new OutroSpan(7560, 7600)],
            OutroPlanner.Plan(ts, 7600));
    }

    [Fact]
    public void Without_credits_start_only_segments_after_scenes_are_emitted()
    {
        var ts = new SceneTimestamps(null, 7600, [new CreditsScene(SceneType.Mid, 7100, 7200)]);

        Assert.Equal([new OutroSpan(7200, 7600)], OutroPlanner.Plan(ts, 7600));
    }

    [Fact]
    public void Scene_right_at_credits_start_skips_the_empty_segment()
    {
        var ts = new SceneTimestamps(7000, 7600, [new CreditsScene(SceneType.Mid, 7001, 7100)]);

        Assert.Equal([new OutroSpan(7100, 7600)], OutroPlanner.Plan(ts, 7600));
    }

    [Fact]
    public void No_scenes_or_unknown_runtime_gives_nothing()
    {
        Assert.Empty(OutroPlanner.Plan(new SceneTimestamps(7000, null, []), 7600));
        Assert.Empty(OutroPlanner.Plan(new SceneTimestamps(7000, null, [new CreditsScene(SceneType.Post, 7500, 7560)]), 0));
    }
}
