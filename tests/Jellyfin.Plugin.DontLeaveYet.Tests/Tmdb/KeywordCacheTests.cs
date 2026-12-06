using System;
using System.IO;
using Jellyfin.Plugin.DontLeaveYet.Tmdb;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Tmdb;

public sealed class KeywordCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dly-tests-" + Guid.NewGuid().ToString("N"));

    private string CachePath => Path.Combine(_dir, "tmdb-keywords.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Round_trips_through_disk()
    {
        var now = new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);
        var cache = KeywordCache.Load(CachePath);
        cache.Set("1726", [179430], now);
        cache.Save();

        var reloaded = KeywordCache.Load(CachePath);
        Assert.Equal([179430], reloaded.GetFresh("1726", now)!.KeywordIds);
    }

    [Fact]
    public void Stale_entries_are_ignored()
    {
        var then = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var cache = KeywordCache.Load(CachePath);
        cache.Set("1726", [179430], then);

        Assert.NotNull(cache.GetFresh("1726", then.AddDays(29)));
        Assert.Null(cache.GetFresh("1726", then.AddDays(31)));
    }

    [Fact]
    public void Corrupt_file_starts_empty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(CachePath, "{not json");

        Assert.Null(KeywordCache.Load(CachePath).GetFresh("1726", DateTime.UtcNow));
    }
}
