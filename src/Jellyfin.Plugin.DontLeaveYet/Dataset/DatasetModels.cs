using System.Collections.Generic;
using System.Text.Json;

namespace Jellyfin.Plugin.DontLeaveYet.Dataset;

/// <summary>
/// One movie in <c>data/index.json</c>.
/// </summary>
/// <param name="Verdict">"scenes" or "none" (verified no scene).</param>
/// <param name="Mid">Whether any cut has a mid-credits scene.</param>
/// <param name="Post">Whether any cut has a post-credits scene.</param>
/// <param name="Updated">When the movie's file last changed (YYYY-MM-DD).</param>
public sealed record DatasetIndexEntry(string Verdict, bool Mid, bool Post, string? Updated);

/// <summary>
/// <c>data/index.json</c>: which movies the shared dataset has.
/// </summary>
/// <param name="Schema">Format version.</param>
/// <param name="Movies">Movies by TMDB id.</param>
public sealed record DatasetIndex(int Schema, IReadOnlyDictionary<string, DatasetIndexEntry> Movies);

/// <summary>
/// A scene in one cut of the shared dataset.
/// </summary>
/// <param name="Type">"mid" or "post".</param>
/// <param name="StartSec">Start, from the start of the file.</param>
/// <param name="EndSec">End.</param>
/// <param name="FromEndSec">Start, measured back from the end of the file.</param>
public sealed record DatasetScene(string Type, double StartSec, double EndSec, double FromEndSec);

/// <summary>
/// One cut (edition) of a movie in the shared dataset.
/// </summary>
/// <param name="RuntimeSec">Runtime of the file the times were taken from.</param>
/// <param name="CreditsStartSec">When the credits start, if known.</param>
/// <param name="Scenes">Scenes; empty means verified no scene.</param>
/// <param name="Confirmations">How many people agree on these times.</param>
public sealed record DatasetCut(double RuntimeSec, double? CreditsStartSec, IReadOnlyList<DatasetScene> Scenes, int Confirmations);

/// <summary>
/// <c>data/{tmdbId}.json</c>.
/// </summary>
/// <param name="Schema">Format version.</param>
/// <param name="TmdbId">TMDB id.</param>
/// <param name="Title">Title.</param>
/// <param name="Verdict">"scenes" or "none".</param>
/// <param name="Cuts">Cuts.</param>
/// <param name="Updated">Last change (YYYY-MM-DD).</param>
public sealed record DatasetEntry(int Schema, int TmdbId, string Title, string Verdict, IReadOnlyList<DatasetCut> Cuts, string? Updated);

/// <summary>
/// JSON settings for the dataset files.
/// </summary>
public static class DatasetJson
{
    /// <summary>Gets the serializer options (camelCase, like the files).</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web) { WriteIndented = false };
}
