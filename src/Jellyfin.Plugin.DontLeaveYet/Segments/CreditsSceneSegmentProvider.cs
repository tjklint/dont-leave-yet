using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaSegments;

namespace Jellyfin.Plugin.DontLeaveYet.Segments;

/// <summary>
/// Media segment provider that emits Outro segments split around credits scenes.
/// </summary>
public sealed class CreditsSceneSegmentProvider : IMediaSegmentProvider
{
    /// <summary>Provider name shown in library settings.</summary>
    public const string ProviderName = "Don't Leave Yet";

    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditsSceneSegmentProvider"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    public CreditsSceneSegmentProvider(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public Task<IReadOnlyList<MediaSegmentDto>> GetMediaSegments(MediaSegmentGenerationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var item = _libraryManager.GetItemById(request.ItemId);
        if (item?.RunTimeTicks is not > 0)
        {
            return Task.FromResult<IReadOnlyList<MediaSegmentDto>>([]);
        }

        var local = TimestampStore.Default?.GetAll() ?? new Dictionary<Guid, SceneTimestamps>();
        var shared = Plugin.Instance?.Configuration.UseSharedDataset == true ? DatasetStore.Default?.Load() : null;
        var timestamps = TimestampResolver.Resolve(item.Id, item.GetProviderId(MetadataProvider.Tmdb), item.RunTimeTicks, local, shared)?.Timestamps;
        if (timestamps is null)
        {
            return Task.FromResult<IReadOnlyList<MediaSegmentDto>>([]);
        }

        var fileEndSec = item.RunTimeTicks.Value / (double)TimeSpan.TicksPerSecond;
        IReadOnlyList<MediaSegmentDto> segments = OutroPlanner.Plan(timestamps, fileEndSec)
            .Select(span => new MediaSegmentDto
            {
                ItemId = request.ItemId,
                Type = MediaSegmentType.Outro,
                StartTicks = (long)(span.StartSec * TimeSpan.TicksPerSecond),
                EndTicks = (long)(span.EndSec * TimeSpan.TicksPerSecond),
            })
            .ToList();

        return Task.FromResult(segments);
    }

    /// <inheritdoc />
    public ValueTask<bool> Supports(BaseItem item) => ValueTask.FromResult(item is Movie);

    /// <inheritdoc />
    public Task CleanupExtractedData(Guid itemId, CancellationToken cancellationToken)
    {
        // Timestamps are user data, not extracted analysis, so they survive a segment prune.
        return Task.CompletedTask;
    }
}
