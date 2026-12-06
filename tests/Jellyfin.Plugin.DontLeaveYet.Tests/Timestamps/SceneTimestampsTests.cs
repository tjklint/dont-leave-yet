using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Timestamps;

public class SceneTimestampsTests
{
    [Theory]
    [InlineData("1:52:30", 6750)]
    [InlineData("112:30", 6750)]
    [InlineData("6750", 6750)]
    [InlineData("9:56", 596)]
    [InlineData("0:05.5", 5.5)]
    public void Parses_times(string text, double expected)
    {
        Assert.True(TimeText.TryParse(text, out var seconds));
        Assert.Equal(expected, seconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1:60")]
    [InlineData("1:2:3:4")]
    [InlineData("-5")]
    [InlineData("1.5:00")]
    public void Rejects_bad_times(string text)
    {
        Assert.False(TimeText.TryParse(text, out _));
    }

    [Fact]
    public void Formats_times()
    {
        Assert.Equal("1:52:30", TimeText.Format(6750));
        Assert.Equal("9:56", TimeText.Format(596));
    }

    [Fact]
    public void Valid_timestamps_have_no_problems()
    {
        var ts = new SceneTimestamps(490, 596, [new CreditsScene(SceneType.Post, 580, 594)]);
        Assert.Empty(ts.Validate());
    }

    [Fact]
    public void Catches_common_mistakes()
    {
        Assert.NotEmpty(new SceneTimestamps(null, null, []).Validate());
        Assert.NotEmpty(new SceneTimestamps(null, 596, [new CreditsScene(SceneType.Post, 590, 580)]).Validate());
        Assert.NotEmpty(new SceneTimestamps(null, 596, [new CreditsScene(SceneType.Post, 590, 700)]).Validate());
        Assert.NotEmpty(new SceneTimestamps(600, null, [new CreditsScene(SceneType.Mid, 500, 520)]).Validate());
        Assert.NotEmpty(new SceneTimestamps(null, null,
            [new CreditsScene(SceneType.Mid, 500, 560), new CreditsScene(SceneType.Post, 550, 590)]).Validate());
    }
}

public class SceneTimestampsFlagsTests
{
    [Fact]
    public void Timestamps_turn_into_flags_and_combine_with_tags()
    {
        var ts = new SceneTimestamps(null, null, [new CreditsScene(SceneType.Post, 580, 594)]);

        Assert.Equal(new Jellyfin.Plugin.DontLeaveYet.Detection.CreditsScenes(false, true), ts.ToFlags());
        Assert.Equal(
            new Jellyfin.Plugin.DontLeaveYet.Detection.CreditsScenes(true, true),
            new Jellyfin.Plugin.DontLeaveYet.Detection.CreditsScenes(true, false).Or(ts.ToFlags()));
    }
}
