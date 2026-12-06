using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Jellyfin.Plugin.DontLeaveYet.Dataset;

/// <summary>
/// The parts of the shared dataset this server uses: the index, and entries for movies in the library.
/// </summary>
/// <param name="Index">The last downloaded index, or null before the first download.</param>
/// <param name="Entries">Entries by TMDB id.</param>
public sealed record DatasetSnapshot(DatasetIndex? Index, IReadOnlyDictionary<string, DatasetEntry> Entries)
{
    /// <summary>Gets an empty snapshot.</summary>
    public static DatasetSnapshot Empty { get; } = new(null, new Dictionary<string, DatasetEntry>());

    /// <summary>
    /// Works out which entries to download: movies in the library that the index lists and
    /// that are missing locally or changed since they were downloaded.
    /// </summary>
    /// <param name="index">Fresh index.</param>
    /// <param name="libraryTmdbIds">TMDB ids of movies in the library.</param>
    /// <returns>Ids to download.</returns>
    public IReadOnlyList<string> PlanDownloads(DatasetIndex index, IEnumerable<string> libraryTmdbIds)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(libraryTmdbIds);

        return libraryTmdbIds
            .Distinct(StringComparer.Ordinal)
            .Where(id => index.Movies.TryGetValue(id, out var listed)
                && (!Entries.TryGetValue(id, out var have) || !string.Equals(have.Updated, listed.Updated, StringComparison.Ordinal)))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>
/// Saves the dataset snapshot as JSON in the plugin data folder, so playback never waits on the network.
/// </summary>
public sealed class DatasetStore
{
    private static readonly object FileLock = new();
    private readonly string _path;

    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetStore"/> class.
    /// </summary>
    /// <param name="path">JSON file path.</param>
    public DatasetStore(string path)
    {
        _path = path;
    }

    /// <summary>
    /// Gets the default store, or null before the plugin is loaded.
    /// </summary>
    public static DatasetStore? Default => Plugin.Instance is null
        ? null
        : new DatasetStore(Path.Combine(Plugin.Instance.DataFolderPath, "dataset.json"));

    /// <summary>
    /// Loads the snapshot; empty when missing or unreadable.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public DatasetSnapshot Load()
    {
        lock (FileLock)
        {
            try
            {
                if (File.Exists(_path))
                {
                    var snapshot = JsonSerializer.Deserialize<DatasetSnapshot>(File.ReadAllText(_path), DatasetJson.Options);
                    if (snapshot?.Entries is not null)
                    {
                        return snapshot;
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // A corrupt snapshot is downloaded again on the next sync.
            }

            return DatasetSnapshot.Empty;
        }
    }

    /// <summary>
    /// Saves the snapshot.
    /// </summary>
    /// <param name="snapshot">Snapshot.</param>
    public void Save(DatasetSnapshot snapshot)
    {
        lock (FileLock)
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, DatasetJson.Options));
            File.Move(tmp, _path, overwrite: true);
        }
    }
}
