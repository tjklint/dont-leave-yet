using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DontLeaveYet.Api;

/// <summary>
/// Admin endpoints used by the config page.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("DontLeaveYet")]
[Produces(MediaTypeNames.Application.Json)]
public class DontLeaveYetController : ControllerBase
{
    private readonly RiskReportService _riskReport;
    private readonly ILibraryManager _libraryManager;
    private readonly IMediaSegmentManager _segmentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="DontLeaveYetController"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="segmentManager">Media segment manager.</param>
    public DontLeaveYetController(ILibraryManager libraryManager, IMediaSegmentManager segmentManager)
    {
        _riskReport = new RiskReportService(libraryManager, segmentManager);
        _libraryManager = libraryManager;
        _segmentManager = segmentManager;
    }

    /// <summary>
    /// Lists segment providers per movie library, flagging other providers that can mark
    /// credits over a scene and libraries where this plugin's provider is off.
    /// </summary>
    /// <returns>One entry per movie library.</returns>
    [HttpGet("Conflicts")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<LibraryConflict>> GetConflicts()
    {
        var providers = _segmentManager.GetSupportedProviders(new Movie()).Select(p => p.Name).ToList();
        var conflicts = _libraryManager.GetVirtualFolders()
            .Where(f => f.CollectionType is null || f.CollectionType == CollectionTypeOptions.movies)
            .Select(f => ProviderConflicts.Check(
                f.Name,
                providers,
                f.LibraryOptions?.DisabledMediaSegmentProviders ?? [],
                CreditsSceneSegmentProvider.ProviderName,
                Plugin.Instance?.Configuration.TrimOtherOutros ?? true))
            .ToList();

        return Ok(conflicts);
    }

    /// <summary>
    /// Lists flagged movies whose skip-credits segment would jump past the scene.
    /// </summary>
    /// <returns>The at-risk movies.</returns>
    [HttpGet("Risk")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AtRiskMovie>>> GetRisk()
    {
        return Ok(await _riskReport.GetAtRiskAsync().ConfigureAwait(false));
    }
}
