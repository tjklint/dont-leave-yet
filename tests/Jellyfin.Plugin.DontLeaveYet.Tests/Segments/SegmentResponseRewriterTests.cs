using System;
using System.Linq;
using System.Text.Json;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Segments;

public class SegmentResponseRewriterTests
{
    private static readonly CreditsScene[] Post = [new CreditsScene(SceneType.Post, 618.8, 634.3)];

    // What /MediaSegments returned for a movie with Intro Skipper on, plus an intro.
    private const string IntroSkipper = """
        {"Items":[
          {"Id":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","ItemId":"8c2f335e765f30a6ed0b0e09068952c6","Type":"Intro","StartTicks":0,"EndTicks":300000000},
          {"Id":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","ItemId":"8c2f335e765f30a6ed0b0e09068952c6","Type":"Outro","StartTicks":4900000000,"EndTicks":6346000000}
        ],"TotalRecordCount":2,"StartIndex":0}
        """;

    private static JsonElement[] Items(string json) => JsonDocument.Parse(json).RootElement.GetProperty("Items").EnumerateArray().ToArray();

    [Fact]
    public void Cuts_the_outro_at_the_scene_and_keeps_everything_else()
    {
        var json = SegmentResponseRewriter.Rewrite(IntroSkipper, Post);

        Assert.NotNull(json);
        var items = Items(json);
        Assert.Equal(2, items.Length);
        Assert.Equal("Intro", items[0].GetProperty("Type").GetString());
        Assert.Equal(4900000000, items[1].GetProperty("StartTicks").GetInt64());
        Assert.Equal(6188000000, items[1].GetProperty("EndTicks").GetInt64());
        Assert.Equal("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", items[1].GetProperty("Id").GetString());
        Assert.Equal(2, JsonDocument.Parse(json).RootElement.GetProperty("TotalRecordCount").GetInt32());
    }

    [Fact]
    public void Extra_pieces_get_their_own_ids()
    {
        CreditsScene[] mid = [new CreditsScene(SceneType.Mid, 520, 540)];

        var items = Items(SegmentResponseRewriter.Rewrite(IntroSkipper, mid)!);

        Assert.Equal(3, items.Length);
        var ids = items.Select(i => i.GetProperty("Id").GetString()).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(5200000000, items[1].GetProperty("EndTicks").GetInt64());
        Assert.Equal(5400000000, items[2].GetProperty("StartTicks").GetInt64());
    }

    [Fact]
    public void Leaves_the_body_alone_when_nothing_changes()
    {
        CreditsScene[] early = [new CreditsScene(SceneType.Mid, 100, 120)];

        Assert.Null(SegmentResponseRewriter.Rewrite(IntroSkipper, early));
        Assert.Null(SegmentResponseRewriter.Rewrite(IntroSkipper, []));
        Assert.Null(SegmentResponseRewriter.Rewrite("""{"Items":[],"TotalRecordCount":0}""", Post));
    }

    [Theory]
    [InlineData("GET", "/MediaSegments/8c2f335e765f30a6ed0b0e09068952c6", true)]
    [InlineData("GET", "/jellyfin/MediaSegments/8c2f335e-765f-30a6-ed0b-0e09068952c6", true)]
    [InlineData("POST", "/MediaSegments/8c2f335e765f30a6ed0b0e09068952c6", false)]
    [InlineData("GET", "/MediaSegments/Providers", false)]
    [InlineData("GET", "/Items/8c2f335e765f30a6ed0b0e09068952c6", false)]
    public void Only_segment_lists_are_touched(string method, string path, bool expected)
    {
        Assert.Equal(expected, SegmentRewriteMiddleware.ItemIdFromPath(method, path) is not null);
    }
}
