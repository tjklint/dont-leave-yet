using System;
using System.Collections.Generic;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Dataset;

/// <summary>
/// Where a movie's timestamps came from.
/// </summary>
public enum TimestampSource
{
    /// <summary>Typed in on this server.</summary>
    Local,

    /// <summary>The shared dataset.</summary>
    Shared,
}

/// <summary>
/// A movie's resolved timestamps.
/// </summary>
/// <param name="Timestamps">Timestamps in the local file's time.</param>
/// <param name="Source">Where they came from.</param>
/// <param name="Match">How a shared cut matched; null for local timestamps.</param>
public sealed record ResolvedTimestamps(SceneTimestamps Timestamps, TimestampSource Source, MatchKind? Match);

/// <summary>
/// Picks a movie's timestamps: local ones always win, then the shared dataset.
/// </summary>
public static class TimestampResolver
{
    /// <summary>
    /// Resolves timestamps for one movie.
    /// </summary>
    /// <param name="itemId">Jellyfin item id.</param>
    /// <param name="tmdbId">TMDB id, if known.</param>
    /// <param name="runtimeTicks">File runtime.</param>
    /// <param name="local">Local timestamps.</param>
    /// <param name="shared">Shared dataset snapshot, or null when turned off.</param>
    /// <returns>Timestamps, or null when there are none.</returns>
    public static ResolvedTimestamps? Resolve(
        Guid itemId,
        string? tmdbId,
        long? runtimeTicks,
        IReadOnlyDictionary<Guid, SceneTimestamps> local,
        DatasetSnapshot? shared)
    {
        ArgumentNullException.ThrowIfNull(local);

        if (local.TryGetValue(itemId, out var mine))
        {
            return new ResolvedTimestamps(mine, TimestampSource.Local, null);
        }

        if (shared is null || string.IsNullOrEmpty(tmdbId) || runtimeTicks is not > 0
            || !shared.Entries.TryGetValue(tmdbId, out var entry))
        {
            return null;
        }

        var match = CutMatcher.Match(entry, runtimeTicks.Value / (double)TimeSpan.TicksPerSecond);
        return match is null ? null : new ResolvedTimestamps(match.Timestamps, TimestampSource.Shared, match.Kind);
    }

    /// <summary>
    /// Scene flags from the shared index, even when no cut matches the local file.
    /// </summary>
    /// <param name="tmdbId">TMDB id.</param>
    /// <param name="shared">Shared dataset snapshot.</param>
    /// <returns>Flags.</returns>
    public static CreditsScenes SharedFlags(string? tmdbId, DatasetSnapshot? shared)
        => shared?.Index is not null && !string.IsNullOrEmpty(tmdbId) && shared.Index.Movies.TryGetValue(tmdbId, out var e)
            ? new CreditsScenes(e.Mid, e.Post)
            : CreditsScenes.None;
}
