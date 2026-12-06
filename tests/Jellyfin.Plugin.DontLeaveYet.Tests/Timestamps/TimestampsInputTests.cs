using System;
using Jellyfin.Plugin.DontLeaveYet.Api;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Timestamps;

public class TimestampsInputTests
{
    private static readonly long BunnyRuntime = 596 * TimeSpan.TicksPerSecond;

    [Fact]
    public void Parses_typed_times_into_timestamps()
    {
        var (ts, problems) = TimestampsController.Parse(
            new TimestampsInput("8:10", [new SceneInput("post", "9:40", "9:54")]),
            BunnyRuntime);

        Assert.Empty(problems);
        Assert.NotNull(ts);
        Assert.Equal(490, ts.CreditsStartSec);
        Assert.Equal(596, ts.RuntimeSec);
        var scene = Assert.Single(ts.Scenes);
        Assert.Equal(SceneType.Post, scene.Type);
        Assert.Equal(580, scene.StartSec);
    }

    [Fact]
    public void Reports_unreadable_input()
    {
        var (ts, problems) = TimestampsController.Parse(
            new TimestampsInput("soon", [new SceneInput("bonus", "9:40", "9:54")]),
            BunnyRuntime);

        Assert.Null(ts);
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void Reports_invalid_timestamps()
    {
        var (_, problems) = TimestampsController.Parse(
            new TimestampsInput(null, [new SceneInput("Post", "9:40", "11:00")]),
            BunnyRuntime);

        Assert.Contains(problems, p => p.Contains("after the end", StringComparison.Ordinal));
    }
}
