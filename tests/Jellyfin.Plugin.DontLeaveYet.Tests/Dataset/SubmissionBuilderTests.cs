using System;
using System.Text.Json;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Dataset;

public class SubmissionBuilderTests
{
    private static readonly SceneTimestamps Bbb = new(495, 634.6, [new CreditsScene(SceneType.Post, 618.8, 634.3)]);

    [Fact]
    public void Builds_the_json_the_bot_expects()
    {
        var (sub, problems) = SubmissionBuilder.Build(10378, "Big Buck Bunny", 2008, 634.6, Bbb);

        Assert.Empty(problems);
        Assert.NotNull(sub);
        Assert.Equal(
            """{"schema":1,"tmdbId":10378,"title":"Big Buck Bunny","runtimeSec":634.6,"creditsStartSec":495,"scenes":[{"type":"post","startSec":618.8,"endSec":634.3}]}""",
            sub.Json);
    }

    [Fact]
    public void Url_opens_the_issue_form_prefilled()
    {
        var (sub, _) = SubmissionBuilder.Build(10378, "Big Buck Bunny", 2008, 634.6, Bbb);
        var uri = new Uri(sub!.Url);

        Assert.Equal("github.com", uri.Host);
        Assert.Contains("template=submission.yml", uri.Query, StringComparison.Ordinal);
        Assert.Contains("title=Scene%20times%3A%20Big%20Buck%20Bunny%20%282008%29", uri.Query, StringComparison.Ordinal);

        var field = Uri.UnescapeDataString(uri.Query.Split("&submission=")[1]);
        Assert.Equal(10378, JsonDocument.Parse(field).RootElement.GetProperty("tmdbId").GetInt32());
    }

    [Fact]
    public void Refuses_what_the_bot_would_reject()
    {
        var early = new SceneTimestamps(null, 634.6, [new CreditsScene(SceneType.Mid, 100, 120)]);

        var (sub, problems) = SubmissionBuilder.Build(10378, "Big Buck Bunny", 2008, 634.6, early);

        Assert.Null(sub);
        Assert.Contains(problems, p => p.Contains("too early", StringComparison.Ordinal));
    }

    [Fact]
    public void Needs_a_tmdb_id()
    {
        var (sub, problems) = SubmissionBuilder.Build(0, "Home video", null, 634.6, Bbb);

        Assert.Null(sub);
        Assert.Contains(problems, p => p.Contains("TMDB", StringComparison.Ordinal));
    }
}
