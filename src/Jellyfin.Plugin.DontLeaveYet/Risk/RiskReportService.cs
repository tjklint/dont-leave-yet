using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.DontLeaveYet.Risk;

/// <summary>
/// A movie whose skip-credits button would jump past its credits scene.
/// </summary>
/// <param name="ItemId">Movie id.</param>
/// <param name="Name">Movie title.</param>
/// <param name="Year">Release year.</param>
/// <param name="SecondsFromEnd">Without timestamps: how far before the end the Outro stops. With timestamps: how many seconds of the scene get skipped.</param>
public sealed record AtRiskMovie(Guid ItemId, string Name, int? Year, double SecondsFromEnd);

/// <summary>
/// Builds the skip-credits risk report for the config page.
/// </summary>
public sealed class RiskReportService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IMediaSegmentManager _segmentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="RiskReportService"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="segmentManager">Media segment manager.</param>
    public RiskReportService(ILibraryManager libraryManager, IMediaSegmentManager segmentManager)
    {
        _libraryManager = libraryManager;
        _segmentManager = segmentManager;
    }

    /// <summary>
    /// Lists flagged movies whose Outro segment runs to the end of the file.
    /// </summary>
    /// <returns>At-risk movies, sorted by title.</returns>
    public async Task<IReadOnlyList<AtRiskMovie>> GetAtRiskAsync()
    {
        var movies = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie],
            Recursive = true,
            IsVirtualItem = false,
        });

        var local = TimestampStore.Default?.GetAll() ?? new Dictionary<Guid, SceneTimestamps>();
        var shared = Plugin.Instance?.Configuration.UseSharedDataset == true ? DatasetStore.Default?.Load() : null;
        var result = new List<AtRiskMovie>();
        foreach (var movie in movies)
        {
            var tmdbId = movie.GetProviderId(MetadataProvider.Tmdb);
            var scenes = TmdbKeywords.FromTags(movie.Tags).Or(TimestampResolver.SharedFlags(tmdbId, shared));
            var timestamps = TimestampResolver.Resolve(movie.Id, tmdbId, movie.RunTimeTicks, local, shared)?.Timestamps;
            if (timestamps is not null)
            {
                scenes = scenes.Or(timestamps.ToFlags());
            }

            if (!scenes.Any)
            {
                continue;
            }

            var outros = await _segmentManager
                .GetSegmentsAsync(movie, [MediaSegmentType.Outro], _libraryManager.GetLibraryOptions(movie))
                .ConfigureAwait(false);

            var spans = SegmentAdjuster.AsServed(
                outros.Select(s => new SegmentSpan(s.StartTicks, s.EndTicks)).ToList(),
                timestamps,
                Plugin.Instance?.Configuration.TrimOtherOutros ?? true);

            // Known scene times give an exact answer; otherwise guess from how close the Outro gets to the end.
            var seconds = timestamps is not null
                ? OutroRisk.CoveredSceneSeconds(timestamps.Scenes.Select(s => s.StartSec), spans)
                : OutroRisk.SecondsFromEnd(scenes, movie.RunTimeTicks, spans);

            if (seconds is not null)
            {
                result.Add(new AtRiskMovie(movie.Id, movie.Name, movie.ProductionYear, seconds.Value));
            }
        }

        return result.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
