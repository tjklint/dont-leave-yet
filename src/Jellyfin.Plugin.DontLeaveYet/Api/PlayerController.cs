using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Player;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DontLeaveYet.Api;

/// <summary>
/// Endpoints the web player script uses.
/// </summary>
[ApiController]
[Route("DontLeaveYet")]
public class PlayerController : ControllerBase
{
    private const string ClientResource = "Jellyfin.Plugin.DontLeaveYet.Player.client.js";
    private readonly ILibraryManager _libraryManager;
    private readonly IMediaSegmentManager _segmentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerController"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="segmentManager">Media segment manager.</param>
    public PlayerController(ILibraryManager libraryManager, IMediaSegmentManager segmentManager)
    {
        _libraryManager = libraryManager;
        _segmentManager = segmentManager;
    }

    /// <summary>
    /// What the player should show during this movie's credits.
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <returns>The notice, or 204 when the movie has no scene.</returns>
    [HttpGet("Playback/{itemId}")]
    [Authorize]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<PlaybackNotice>> GetPlayback([FromRoute] Guid itemId)
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        if (!config.ShowPlayerNotice || _libraryManager.GetItemById(itemId) is not Movie movie)
        {
            return NoContent();
        }

        var local = TimestampStore.Default?.GetAll() ?? new Dictionary<Guid, SceneTimestamps>();
        var shared = config.UseSharedDataset ? DatasetStore.Default?.Load() : null;
        var tmdbId = movie.GetProviderId(MediaBrowser.Model.Entities.MetadataProvider.Tmdb);
        var flags = TmdbKeywords.FromTags(movie.Tags).Or(TimestampResolver.SharedFlags(tmdbId, shared));
        var timestamps = TimestampResolver.Resolve(movie.Id, tmdbId, movie.RunTimeTicks, local, shared)?.Timestamps;
        if (!flags.Any && timestamps is null)
        {
            return NoContent();
        }

        var outros = await _segmentManager
            .GetSegmentsAsync(movie, [MediaSegmentType.Outro], _libraryManager.GetLibraryOptions(movie))
            .ConfigureAwait(false);

        var served = SegmentAdjuster.AsServed(outros.Select(o => new SegmentSpan(o.StartTicks, o.EndTicks)).ToList(), timestamps, config.TrimOtherOutros);
        var notice = PlaybackNoticePlanner.Plan(flags, timestamps, served, movie.RunTimeTicks, config);
        return notice is null ? NoContent() : notice;
    }

    /// <summary>
    /// The web player script.
    /// </summary>
    /// <returns>JavaScript.</returns>
    [HttpGet("client.js")]
    [AllowAnonymous]
    [Produces("application/javascript")]
    public ActionResult GetClientScript()
    {
        var stream = typeof(PlayerController).Assembly.GetManifestResourceStream(ClientResource);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=3600";
        return File(stream, "application/javascript");
    }
}
