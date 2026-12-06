using System;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Dataset;

public class DatasetStoreTests
{
    // Real files from data/ in this repo.
    private const string IndexJson = """
        {"schema":1,"updated":"2026-12-06","movies":{"10378":{"verdict":"scenes","mid":false,"post":true,"updated":"2026-12-06"}}}
        """;

    private const string EntryJson = """
        {"schema":1,"tmdbId":10378,"title":"Big Buck Bunny","verdict":"scenes","cuts":[{"runtimeSec":634.6,"creditsStartSec":495,
        "scenes":[{"type":"post","startSec":618.8,"endSec":634.3,"fromEndSec":15.8}],"confirmations":1,"contributors":["tjklint"]}],"updated":"2026-12-06"}
        """;

    [Fact]
    public void Parses_the_repo_files()
    {
        var index = DatasetClient.ParseIndex(IndexJson);
        var entry = DatasetClient.ParseEntry(EntryJson);

        Assert.True(index.Movies["10378"].Post);
        Assert.Equal(15.8, entry.Cuts[0].Scenes[0].FromEndSec);
        Assert.Equal(495, entry.Cuts[0].CreditsStartSec);
    }

    [Fact]
    public void Rejects_other_schema_versions()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => DatasetClient.ParseIndex("""{"schema":2,"movies":{}}"""));
    }

    [Fact]
    public void Downloads_only_listed_movies_that_are_new_or_changed()
    {
        var index = DatasetClient.ParseIndex("""
            {"schema":1,"movies":{"1":{"verdict":"scenes","mid":true,"post":false,"updated":"2026-12-06"},
            "2":{"verdict":"scenes","mid":true,"post":false,"updated":"2026-12-07"},
            "3":{"verdict":"none","mid":false,"post":false,"updated":"2026-12-01"}}}
            """);
        var entry = DatasetClient.ParseEntry(EntryJson);
        var snapshot = new DatasetSnapshot(index, new Dictionary<string, DatasetEntry>
        {
            ["1"] = entry with { Updated = "2026-12-06" },
            ["2"] = entry with { Updated = "2026-12-01" },
        });

        // 1 is current, 2 changed, 3 is new, 4 isn't in the dataset.
        Assert.Equal(["2", "3"], snapshot.PlanDownloads(index, ["1", "2", "3", "4", "3"]));
    }

    [Fact]
    public void Snapshot_round_trips_through_the_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "dly-" + Guid.NewGuid().ToString("N"), "dataset.json");
        var store = new DatasetStore(path);
        Assert.Null(store.Load().Index);

        var snapshot = new DatasetSnapshot(DatasetClient.ParseIndex(IndexJson), new Dictionary<string, DatasetEntry> { ["10378"] = DatasetClient.ParseEntry(EntryJson) });
        store.Save(snapshot);

        var loaded = store.Load();
        Assert.Equal("Big Buck Bunny", loaded.Entries["10378"].Title);
        Assert.True(loaded.Index!.Movies["10378"].Post);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void Local_timestamps_win_over_the_dataset()
    {
        var id = Guid.NewGuid();
        var snapshot = new DatasetSnapshot(DatasetClient.ParseIndex(IndexJson), new Dictionary<string, DatasetEntry> { ["10378"] = DatasetClient.ParseEntry(EntryJson) });
        var runtime = (long)(634.6 * TimeSpan.TicksPerSecond);
        var mine = new SceneTimestamps(490, 634.6, [new CreditsScene(SceneType.Post, 600, 630)]);

        var fromShared = TimestampResolver.Resolve(id, "10378", runtime, new Dictionary<Guid, SceneTimestamps>(), snapshot);
        var fromLocal = TimestampResolver.Resolve(id, "10378", runtime, new Dictionary<Guid, SceneTimestamps> { [id] = mine }, snapshot);

        Assert.Equal(TimestampSource.Shared, fromShared!.Source);
        Assert.Equal(618.8, fromShared.Timestamps.Scenes[0].StartSec);
        Assert.Equal(TimestampSource.Local, fromLocal!.Source);
        Assert.Same(mine, fromLocal.Timestamps);
        Assert.Null(TimestampResolver.Resolve(id, "10378", runtime, new Dictionary<Guid, SceneTimestamps>(), null));
    }

    [Fact]
    public void Index_flags_apply_without_a_matching_cut()
    {
        var snapshot = new DatasetSnapshot(DatasetClient.ParseIndex(IndexJson), new Dictionary<string, DatasetEntry>());

        Assert.True(TimestampResolver.SharedFlags("10378", snapshot).Post);
        Assert.False(TimestampResolver.SharedFlags("999", snapshot).Any);
        Assert.False(TimestampResolver.SharedFlags("10378", null).Any);
    }
}
