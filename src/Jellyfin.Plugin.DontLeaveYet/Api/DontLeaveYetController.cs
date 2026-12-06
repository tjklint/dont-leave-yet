using System.Collections.Generic;
using System.Net.Mime;
using System.Threading.Tasks;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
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

    /// <summary>
    /// Initializes a new instance of the <see cref="DontLeaveYetController"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="segmentManager">Media segment manager.</param>
    public DontLeaveYetController(ILibraryManager libraryManager, IMediaSegmentManager segmentManager)
    {
        _riskReport = new RiskReportService(libraryManager, segmentManager);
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
