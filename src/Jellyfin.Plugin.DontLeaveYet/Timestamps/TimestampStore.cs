using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DontLeaveYet.Timestamps;

/// <summary>
/// Local scene timestamps, keyed by Jellyfin item id, saved as JSON in the plugin data folder.
/// Local entries always win over the shared dataset.
/// </summary>
public sealed class TimestampStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly object FileLock = new();
    private readonly string _path;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimestampStore"/> class.
    /// </summary>
    /// <param name="path">JSON file path.</param>
    public TimestampStore(string path)
    {
        _path = path;
    }

    /// <summary>
    /// Gets the default store in the plugin data folder, or null before the plugin is loaded.
    /// </summary>
    public static TimestampStore? Default => Plugin.Instance is null
        ? null
        : new TimestampStore(Path.Combine(Plugin.Instance.DataFolderPath, "timestamps.json"));

    /// <summary>
    /// Reads all entries.
    /// </summary>
    /// <returns>Entries by item id.</returns>
    public IReadOnlyDictionary<Guid, SceneTimestamps> GetAll()
    {
        lock (FileLock)
        {
            return Read();
        }
    }

    /// <summary>
    /// Gets one movie's timestamps.
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <returns>Timestamps, or null.</returns>
    public SceneTimestamps? Get(Guid itemId) => GetAll().GetValueOrDefault(itemId);

    /// <summary>
    /// Saves one movie's timestamps.
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <param name="timestamps">Timestamps.</param>
    public void Set(Guid itemId, SceneTimestamps timestamps)
    {
        lock (FileLock)
        {
            var all = Read();
            all[itemId] = timestamps;
            Write(all);
        }
    }

    /// <summary>
    /// Removes one movie's timestamps.
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <returns>True when something was removed.</returns>
    public bool Remove(Guid itemId)
    {
        lock (FileLock)
        {
            var all = Read();
            if (!all.Remove(itemId))
            {
                return false;
            }

            Write(all);
            return true;
        }
    }

    private Dictionary<Guid, SceneTimestamps> Read()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        var raw = JsonSerializer.Deserialize<Dictionary<string, SceneTimestamps>>(File.ReadAllText(_path), JsonOptions) ?? [];
        return raw
            .Where(kv => Guid.TryParse(kv.Key, out _))
            .ToDictionary(kv => Guid.Parse(kv.Key), kv => kv.Value);
    }

    private void Write(Dictionary<Guid, SceneTimestamps> all)
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var raw = all.ToDictionary(kv => kv.Key.ToString("N"), kv => kv.Value);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(raw, JsonOptions));
        File.Move(tmp, _path, overwrite: true);
    }
}
