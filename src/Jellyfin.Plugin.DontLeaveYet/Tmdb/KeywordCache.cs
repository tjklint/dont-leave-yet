using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Jellyfin.Plugin.DontLeaveYet.Tmdb;

/// <summary>
/// A cached TMDB keyword lookup.
/// </summary>
/// <param name="KeywordIds">Keyword ids; empty when TMDB had none or didn't know the movie.</param>
/// <param name="FetchedUtc">When it was fetched.</param>
public sealed record CachedKeywords(IReadOnlyList<int> KeywordIds, DateTime FetchedUtc);

/// <summary>
/// JSON file cache of TMDB keyword lookups, so each movie is fetched at most once per <see cref="MaxAge"/>.
/// </summary>
public sealed class KeywordCache
{
    /// <summary>How long a lookup stays fresh.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private readonly string _path;
    private readonly Dictionary<string, CachedKeywords> _entries;

    private KeywordCache(string path, Dictionary<string, CachedKeywords> entries)
    {
        _path = path;
        _entries = entries;
    }

    /// <summary>
    /// Loads the cache, starting empty when the file is missing or unreadable.
    /// </summary>
    /// <param name="path">Cache file path.</param>
    /// <returns>The cache.</returns>
    public static KeywordCache Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var entries = JsonSerializer.Deserialize<Dictionary<string, CachedKeywords>>(File.ReadAllText(path));
                if (entries is not null)
                {
                    return new KeywordCache(path, entries);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // A corrupt cache is just refetched.
        }

        return new KeywordCache(path, []);
    }

    /// <summary>
    /// Gets a fresh entry.
    /// </summary>
    /// <param name="tmdbId">TMDB id.</param>
    /// <param name="nowUtc">Current time.</param>
    /// <returns>The entry, or null when missing or stale.</returns>
    public CachedKeywords? GetFresh(string tmdbId, DateTime nowUtc)
        => _entries.TryGetValue(tmdbId, out var e) && nowUtc - e.FetchedUtc < MaxAge ? e : null;

    /// <summary>
    /// Stores an entry.
    /// </summary>
    /// <param name="tmdbId">TMDB id.</param>
    /// <param name="keywordIds">Keyword ids.</param>
    /// <param name="nowUtc">Current time.</param>
    public void Set(string tmdbId, IReadOnlyList<int> keywordIds, DateTime nowUtc)
        => _entries[tmdbId] = new CachedKeywords(keywordIds, nowUtc);

    /// <summary>
    /// Writes the cache to disk.
    /// </summary>
    public void Save()
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_entries));
        File.Move(tmp, _path, overwrite: true);
    }
}
