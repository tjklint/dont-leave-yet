using System;
using System.IO;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Timestamps;

public sealed class TimestampStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dly-ts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Set_get_remove_round_trip()
    {
        var store = new TimestampStore(Path.Combine(_dir, "timestamps.json"));
        var id = Guid.NewGuid();
        var ts = new SceneTimestamps(490, 596, [new CreditsScene(SceneType.Post, 580, 594)]);

        Assert.Null(store.Get(id));
        store.Set(id, ts);

        var reread = new TimestampStore(Path.Combine(_dir, "timestamps.json")).Get(id);
        Assert.NotNull(reread);
        Assert.Equal(490, reread.CreditsStartSec);
        Assert.Equal(SceneType.Post, Assert.Single(reread.Scenes).Type);

        Assert.True(store.Remove(id));
        Assert.False(store.Remove(id));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Enum_is_saved_as_text()
    {
        var path = Path.Combine(_dir, "timestamps.json");
        new TimestampStore(path).Set(Guid.NewGuid(), new SceneTimestamps(null, null, [new CreditsScene(SceneType.Mid, 1, 2)]));

        Assert.Contains("\"Mid\"", File.ReadAllText(path), StringComparison.Ordinal);
    }
}
