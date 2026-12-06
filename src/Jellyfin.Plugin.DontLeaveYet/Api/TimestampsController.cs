using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DontLeaveYet.Api;

/// <summary>
/// A movie for the timestamp picker.
/// </summary>
/// <param name="ItemId">Item id.</param>
/// <param name="Name">Title.</param>
/// <param name="Year">Year.</param>
/// <param name="RuntimeSec">Runtime in seconds.</param>
/// <param name="Flagged">Whether TMDB tags say it has a credits scene.</param>
/// <param name="HasTimestamps">Whether local timestamps exist.</param>
public sealed record MovieChoice(Guid ItemId, string Name, int? Year, double? RuntimeSec, bool Flagged, bool HasTimestamps);

/// <summary>
/// A scene as typed on the config page.
/// </summary>
/// <param name="Type">"Mid" or "Post".</param>
/// <param name="Start">Start time, e.g. "1:52:30".</param>
/// <param name="End">End time.</param>
public sealed record SceneInput(string Type, string Start, string End);

/// <summary>
/// Timestamps as typed on the config page.
/// </summary>
/// <param name="CreditsStart">When the credits start (optional).</param>
/// <param name="Scenes">Scenes.</param>
public sealed record TimestampsInput(string? CreditsStart, IReadOnlyList<SceneInput> Scenes);

/// <summary>
/// Saved timestamps with the movie's name, for the config page list.
/// </summary>
/// <param name="ItemId">Item id.</param>
/// <param name="Name">Title.</param>
/// <param name="Timestamps">Timestamps.</param>
public sealed record TimestampsEntry(Guid ItemId, string Name, SceneTimestamps Timestamps);

/// <summary>
/// Admin endpoints for local scene timestamps.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("DontLeaveYet")]
[Produces(MediaTypeNames.Application.Json)]
public class TimestampsController : ControllerBase
{
    private static readonly string[] NoTimestamps = ["Save timestamps for this movie first."];
    private readonly ILibraryManager _libraryManager;
    private readonly IMediaSegmentManager _segmentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimestampsController"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="segmentManager">Media segment manager.</param>
    public TimestampsController(ILibraryManager libraryManager, IMediaSegmentManager segmentManager)
    {
        _libraryManager = libraryManager;
        _segmentManager = segmentManager;
    }

    private static TimestampStore Store => TimestampStore.Default
        ?? throw new InvalidOperationException("Plugin is not initialized.");

    /// <summary>
    /// Lists movies for the picker, flagged ones first.
    /// </summary>
    /// <returns>Movies.</returns>
    [HttpGet("Movies")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<MovieChoice>> GetMovies()
    {
        var saved = Store.GetAll();
        var movies = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Movie],
                Recursive = true,
                IsVirtualItem = false,
            })
            .Select(m => new MovieChoice(
                m.Id,
                m.Name,
                m.ProductionYear,
                m.RunTimeTicks / (double)TimeSpan.TicksPerSecond,
                TmdbKeywords.FromTags(m.Tags).Any,
                saved.ContainsKey(m.Id)))
            .OrderByDescending(m => m.Flagged)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Ok(movies);
    }

    /// <summary>
    /// Lists saved timestamps.
    /// </summary>
    /// <returns>Entries.</returns>
    [HttpGet("Timestamps")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<TimestampsEntry>> GetTimestamps()
    {
        var entries = Store.GetAll()
            .Select(kv => new TimestampsEntry(kv.Key, _libraryManager.GetItemById(kv.Key)?.Name ?? "(removed movie)", kv.Value))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(entries);
    }

    /// <summary>
    /// Saves timestamps for a movie.
    /// </summary>
    /// <param name="itemId">Movie id.</param>
    /// <param name="input">Typed timestamps.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved timestamps, or the problems found.</returns>
    [HttpPut("Timestamps/{itemId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SceneTimestamps>> PutTimestamps([FromRoute] Guid itemId, [FromBody] TimestampsInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var movie = _libraryManager.GetItemById(itemId);
        if (movie is null)
        {
            return NotFound();
        }

        var (timestamps, problems) = Parse(input, movie.RunTimeTicks);
        if (timestamps is null || problems.Count > 0)
        {
            return BadRequest(problems);
        }

        Store.Set(itemId, timestamps);
        await RefreshSegmentsAsync(movie, cancellationToken).ConfigureAwait(false);
        return Ok(timestamps);
    }

    /// <summary>
    /// Deletes a movie's timestamps.
    /// </summary>
    /// <param name="itemId">Movie id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>No content.</returns>
    [HttpDelete("Timestamps/{itemId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteTimestamps([FromRoute] Guid itemId, CancellationToken cancellationToken)
    {
        if (!Store.Remove(itemId))
        {
            return NotFound();
        }

        var movie = _libraryManager.GetItemById(itemId);
        if (movie is not null)
        {
            await RefreshSegmentsAsync(movie, cancellationToken).ConfigureAwait(false);
        }

        return NoContent();
    }

    /// <summary>
    /// Builds the link that shares a movie's saved timestamps with everyone (a pre-filled GitHub issue).
    /// </summary>
    /// <param name="itemId">Movie id.</param>
    /// <returns>The link, or why it can't be shared.</returns>
    [HttpGet("Share/{itemId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<Submission> GetShare([FromRoute] Guid itemId)
    {
        var movie = _libraryManager.GetItemById(itemId);
        if (movie is null)
        {
            return NotFound();
        }

        var timestamps = Store.Get(itemId);
        if (timestamps is null)
        {
            return BadRequest(NoTimestamps);
        }

        _ = int.TryParse(movie.GetProviderId(MediaBrowser.Model.Entities.MetadataProvider.Tmdb), NumberStyles.None, CultureInfo.InvariantCulture, out var tmdbId);
        var runtime = (movie.RunTimeTicks ?? 0) / (double)TimeSpan.TicksPerSecond;
        var (submission, problems) = SubmissionBuilder.Build(tmdbId, movie.Name, movie.ProductionYear, runtime, timestamps);
        return submission is null ? BadRequest(problems) : Ok(submission);
    }

    /// <summary>
    /// Re-runs segment providers for one movie so the skip button changes right away
    /// instead of at the next 12-hourly segment task.
    /// </summary>
    private Task RefreshSegmentsAsync(BaseItem movie, CancellationToken cancellationToken)
        => _segmentManager.RunSegmentPluginProviders(movie, _libraryManager.GetLibraryOptions(movie), false, cancellationToken);

    /// <summary>
    /// Converts typed times into validated timestamps.
    /// </summary>
    /// <param name="input">Typed timestamps.</param>
    /// <param name="runtimeTicks">Movie runtime.</param>
    /// <returns>Timestamps (null when unparseable) and problems.</returns>
    internal static (SceneTimestamps? Timestamps, IReadOnlyList<string> Problems) Parse(TimestampsInput input, long? runtimeTicks)
    {
        var problems = new List<string>();

        double? creditsStart = null;
        if (!string.IsNullOrWhiteSpace(input.CreditsStart))
        {
            if (TimeText.TryParse(input.CreditsStart, out var cs))
            {
                creditsStart = cs;
            }
            else
            {
                problems.Add($"Can't read the credits start time \"{input.CreditsStart}\".");
            }
        }

        var scenes = new List<CreditsScene>();
        foreach (var s in input.Scenes ?? [])
        {
            if (!Enum.TryParse<SceneType>(s.Type, ignoreCase: true, out var type))
            {
                problems.Add($"Unknown scene type \"{s.Type}\".");
                continue;
            }

            if (!TimeText.TryParse(s.Start, out var start) || !TimeText.TryParse(s.End, out var end))
            {
                problems.Add($"Can't read the {type} scene times.");
                continue;
            }

            scenes.Add(new CreditsScene(type, start, end));
        }

        if (problems.Count > 0)
        {
            return (null, problems);
        }

        var runtime = runtimeTicks is > 0 ? runtimeTicks.Value / (double)TimeSpan.TicksPerSecond : (double?)null;
        var timestamps = new SceneTimestamps(creditsStart, runtime, scenes.OrderBy(s => s.StartSec).ToList());
        return (timestamps, timestamps.Validate());
    }
}
