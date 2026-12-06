using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Dataset;

/// <summary>
/// A ready-to-open submission.
/// </summary>
/// <param name="Url">GitHub "new issue" link with the form filled in.</param>
/// <param name="Json">The submission JSON, for copying by hand.</param>
public sealed record Submission(string Url, string Json);

/// <summary>
/// Builds the pre-filled GitHub issue that the submission bot turns into a dataset entry.
/// Mirrors the bot's checks so people don't open an issue that will be rejected.
/// </summary>
public static class SubmissionBuilder
{
    /// <summary>The issue form in the repo.</summary>
    public const string NewIssueUrl = "https://github.com/tjklint/dont-leave-yet/issues/new";

    /// <summary>Scenes and credits must be in this last part of the movie (same as the bot).</summary>
    public const double TailFraction = 0.4;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    /// <summary>
    /// Builds the submission, or returns why it can't be shared.
    /// </summary>
    /// <param name="tmdbId">TMDB id.</param>
    /// <param name="title">Movie title.</param>
    /// <param name="year">Release year.</param>
    /// <param name="runtimeSec">File runtime.</param>
    /// <param name="timestamps">Timestamps to share.</param>
    /// <returns>The submission, or problems.</returns>
    public static (Submission? Submission, IReadOnlyList<string> Problems) Build(
        int tmdbId,
        string title,
        int? year,
        double runtimeSec,
        SceneTimestamps timestamps)
    {
        ArgumentNullException.ThrowIfNull(timestamps);

        var problems = new List<string>();
        if (tmdbId <= 0)
        {
            problems.Add("This movie has no TMDB id. Identify it in Jellyfin first.");
        }

        if (runtimeSec < 60)
        {
            problems.Add("Jellyfin doesn't know this movie's runtime yet.");
        }

        var tailStart = runtimeSec * (1 - TailFraction);
        if (timestamps.CreditsStartSec is { } cs && cs < tailStart)
        {
            problems.Add("The credits start is too early to share (it must be in the last 40% of the movie).");
        }

        if (timestamps.Scenes.Any(s => s.StartSec < tailStart))
        {
            problems.Add("A scene starts too early to share (it must be in the last 40% of the movie).");
        }

        problems.AddRange(timestamps.Validate());
        if (problems.Count > 0)
        {
            return (null, problems);
        }

        var body = new Dictionary<string, object>
        {
            ["schema"] = 1,
            ["tmdbId"] = tmdbId,
            ["title"] = title.Trim(),
            ["runtimeSec"] = Round(runtimeSec),
        };
        if (timestamps.CreditsStartSec is { } credits)
        {
            body["creditsStartSec"] = Round(credits);
        }

        body["scenes"] = timestamps.Scenes
            .OrderBy(s => s.StartSec)
            .Select(s => new Dictionary<string, object>
            {
                ["type"] = s.Type == SceneType.Mid ? "mid" : "post",
                ["startSec"] = Round(s.StartSec),
                ["endSec"] = Round(Math.Min(s.EndSec, runtimeSec)),
            })
            .ToList();

        var json = JsonSerializer.Serialize(body, JsonOptions);
        var issueTitle = "Scene times: " + title.Trim() + (year is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({year})"));
        var url = NewIssueUrl
            + "?template=submission.yml"
            + "&title=" + Uri.EscapeDataString(issueTitle)
            + "&submission=" + Uri.EscapeDataString(json);
        return (new Submission(url, json), problems);
    }

    private static double Round(double sec) => Math.Round(sec, 1);
}
