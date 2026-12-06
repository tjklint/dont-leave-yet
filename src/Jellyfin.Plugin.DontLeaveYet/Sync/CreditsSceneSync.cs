using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model.Entities;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;
using Jellyfin.Plugin.DontLeaveYet.Tmdb;
using System.Net.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DontLeaveYet.Sync;

/// <summary>
/// Totals from one sync run.
/// </summary>
/// <param name="Movies">Movies scanned.</param>
/// <param name="Flagged">Movies with a credits scene.</param>
/// <param name="TagsChanged">Movies whose tags were updated.</param>
/// <param name="CollectionsChanged">Collections created or updated.</param>
/// <param name="TaglinesChanged">Movies whose tagline banner was added, changed or removed.</param>
/// <param name="SharedDownloaded">Shared-dataset entries downloaded this run.</param>
public sealed record SyncResult(int Movies, int Flagged, int TagsChanged, int CollectionsChanged, int TaglinesChanged, int SharedDownloaded = 0);

/// <summary>
/// Applies credits-scene flags to the library: friendly tags and collections.
/// </summary>
public sealed partial class CreditsSceneSync
{
    private readonly ILibraryManager _libraryManager;
    private readonly ICollectionManager _collectionManager;
    private readonly ILogger _logger;
    private readonly TmdbKeywordClient? _tmdb;
    private readonly string? _keywordCachePath;
    private readonly DatasetClient? _dataset;
    private readonly DatasetStore? _datasetStore;
    private readonly IMediaSegmentManager? _segmentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditsSceneSync"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="collectionManager">Collection manager.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="tmdb">TMDB client for the API fallback, or null to disable it.</param>
    /// <param name="keywordCachePath">Where to cache TMDB lookups.</param>
    /// <param name="dataset">Shared dataset client, or null to disable downloads.</param>
    /// <param name="datasetStore">Where the downloaded dataset is kept.</param>
    /// <param name="segmentManager">Used to refresh skip segments when shared times change.</param>
    public CreditsSceneSync(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        ILogger logger,
        TmdbKeywordClient? tmdb = null,
        string? keywordCachePath = null,
        DatasetClient? dataset = null,
        DatasetStore? datasetStore = null,
        IMediaSegmentManager? segmentManager = null)
    {
        _dataset = dataset;
        _datasetStore = datasetStore;
        _segmentManager = segmentManager;
        _libraryManager = libraryManager;
        _collectionManager = collectionManager;
        _logger = logger;
        _tmdb = tmdb;
        _keywordCachePath = keywordCachePath;
    }

    /// <summary>
    /// Runs a full sync.
    /// </summary>
    /// <param name="config">Plugin settings.</param>
    /// <param name="progress">Progress, 0 to 100.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Totals for the run.</returns>
    public async Task<SyncResult> RunAsync(PluginConfiguration config, IProgress<double> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(progress);

        var owned = LabelPlanner.OwnedLabels(config);
        var banners = TaglinePlanner.PossibleBanners(config);
        var wanted = config.ManageCollections
            ? LabelPlanner.ActiveLabels(config).ToDictionary(l => l, _ => new HashSet<Guid>(), StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, HashSet<Guid>>(StringComparer.OrdinalIgnoreCase);

        var movies = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie],
            Recursive = true,
            IsVirtualItem = false,
        });

        int flagged = 0, tagsChanged = 0, taglinesChanged = 0;
        var fallback = _tmdb is not null && _keywordCachePath is not null && !string.IsNullOrWhiteSpace(config.TmdbApiKey);
        var cache = fallback ? KeywordCache.Load(_keywordCachePath!) : null;
        var local = TimestampStore.Default?.GetAll() ?? new Dictionary<Guid, SceneTimestamps>();
        var (shared, downloaded) = config.UseSharedDataset
            ? await RefreshDatasetAsync(movies, cancellationToken).ConfigureAwait(false)
            : (null, new HashSet<string>());
        progress.Report(5);

        var segmentsToRefresh = new List<BaseItem>();
        for (var i = 0; i < movies.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var movie = movies[i];

            var tmdbId = movie.GetProviderId(MetadataProvider.Tmdb);
            var scenes = TmdbKeywords.FromTags(movie.Tags).Or(TimestampResolver.SharedFlags(tmdbId, shared));
            var resolved = TimestampResolver.Resolve(movie.Id, tmdbId, movie.RunTimeTicks, local, shared);
            if (resolved is not null)
            {
                scenes = scenes.Or(resolved.Timestamps.ToFlags());
            }

            // New or changed shared times: rebuild this movie's skip segments now, not in 12 hours.
            if (resolved?.Source != TimestampSource.Local && tmdbId is not null && downloaded.Contains(tmdbId))
            {
                segmentsToRefresh.Add(movie);
            }

            if (!scenes.Any && fallback)
            {
                (scenes, fallback) = await LookUpAsync(movie, config.TmdbApiKey, cache!, cancellationToken).ConfigureAwait(false);
            }
            var labels = LabelPlanner.LabelsFor(scenes, config);
            if (scenes.Any)
            {
                flagged++;
            }

            foreach (var label in labels)
            {
                if (wanted.TryGetValue(label, out var members))
                {
                    members.Add(movie.Id);
                }
            }

            // With tags turned off, an empty wanted list removes any labels we added earlier.
            var newTags = LabelPlanner.PlanTags(movie.Tags ?? [], config.AddTags ? labels : [], owned);
            if (newTags is not null)
            {
                movie.Tags = newTags;
                tagsChanged++;
            }

            // With the banner turned off, a null banner strips ours and restores the original tagline.
            var newTagline = TaglinePlanner.Plan(movie.Tagline, config.AddTagline ? TaglinePlanner.BannerFor(labels) : null, banners);
            if (newTagline is not null)
            {
                movie.Tagline = newTagline;
                taglinesChanged++;
            }

            if (newTags is not null || newTagline is not null)
            {
                await movie.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
            }

            progress.Report(5 + (75.0 * (i + 1) / Math.Max(1, movies.Count)));
        }

        cache?.Save();
        await RefreshSegmentsAsync(segmentsToRefresh, cancellationToken).ConfigureAwait(false);
        var collectionsChanged = await SyncCollectionsAsync(wanted, owned, cancellationToken).ConfigureAwait(false);
        progress.Report(100);

        var result = new SyncResult(movies.Count, flagged, tagsChanged, collectionsChanged, taglinesChanged, downloaded.Count);
        LogResult(_logger, result.Movies, result.Flagged, result.TagsChanged, result.CollectionsChanged, result.TaglinesChanged, result.SharedDownloaded);
        return result;
    }

    /// <summary>
    /// Downloads the shared index and the entries for movies in this library that are new or
    /// changed. Network problems fall back to the last saved snapshot.
    /// </summary>
    private async Task<(DatasetSnapshot? Snapshot, HashSet<string> Downloaded)> RefreshDatasetAsync(
        IReadOnlyList<BaseItem> movies,
        CancellationToken cancellationToken)
    {
        var downloaded = new HashSet<string>(StringComparer.Ordinal);
        if (_datasetStore is null)
        {
            return (null, downloaded);
        }

        var snapshot = _datasetStore.Load();
        if (_dataset is null)
        {
            return (snapshot, downloaded);
        }

        try
        {
            var index = await _dataset.GetIndexAsync(cancellationToken).ConfigureAwait(false);
            var libraryIds = movies.Select(m => m.GetProviderId(MetadataProvider.Tmdb)).OfType<string>();
            var entries = snapshot.Entries
                .Where(kv => index.Movies.ContainsKey(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);

            foreach (var id in snapshot.PlanDownloads(index, libraryIds))
            {
                if (!int.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tmdbId))
                {
                    continue;
                }

                var entry = await _dataset.GetEntryAsync(tmdbId, cancellationToken).ConfigureAwait(false);
                if (entry is not null)
                {
                    entries[id] = entry;
                    downloaded.Add(id);
                }
            }

            snapshot = new DatasetSnapshot(index, entries);
            _datasetStore.Save(snapshot);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogDatasetFailed(_logger, ex);
        }

        return (snapshot, downloaded);
    }

    private async Task RefreshSegmentsAsync(List<BaseItem> movies, CancellationToken cancellationToken)
    {
        if (_segmentManager is null)
        {
            return;
        }

        foreach (var movie in movies)
        {
            await _segmentManager
                .RunSegmentPluginProviders(movie, _libraryManager.GetLibraryOptions(movie), false, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Looks a movie up through the TMDB API (cached). Returns whether to keep using the
    /// fallback this run; a rejected key turns it off so we don't hammer TMDB.
    /// </summary>
    private async Task<(CreditsScenes Scenes, bool KeepGoing)> LookUpAsync(
        BaseItem movie,
        string apiKey,
        KeywordCache cache,
        CancellationToken cancellationToken)
    {
        var tmdbId = movie.GetProviderId(MetadataProvider.Tmdb);
        if (string.IsNullOrWhiteSpace(tmdbId))
        {
            return (CreditsScenes.None, true);
        }

        var now = DateTime.UtcNow;
        var cached = cache.GetFresh(tmdbId, now);
        if (cached is not null)
        {
            return (TmdbKeywords.FromKeywordIds(cached.KeywordIds), true);
        }

        try
        {
            var ids = await _tmdb!.GetKeywordIdsAsync(tmdbId, apiKey, cancellationToken).ConfigureAwait(false) ?? [];
            cache.Set(tmdbId, ids, now);
            return (TmdbKeywords.FromKeywordIds(ids), true);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized)
        {
            LogTmdbKeyRejected(_logger);
            return (CreditsScenes.None, false);
        }
        catch (HttpRequestException ex)
        {
            LogTmdbLookupFailed(_logger, ex, TmdbKeywordClient.Describe(tmdbId));
            return (CreditsScenes.None, true);
        }
    }

    private async Task<int> SyncCollectionsAsync(
        Dictionary<string, HashSet<Guid>> wanted,
        ISet<string> owned,
        CancellationToken cancellationToken)
    {
        var boxSets = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.BoxSet],
                Recursive = true,
            })
            .OfType<BoxSet>()
            .Where(b => b.Name is not null && owned.Contains(b.Name))
            .GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var existing = boxSets.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.GetLinkedChildren().Select(c => c.Id).ToHashSet(),
            StringComparer.OrdinalIgnoreCase);

        var changes = CollectionPlanner.Plan(wanted, existing);
        foreach (var change in changes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!boxSets.TryGetValue(change.Name, out var boxSet))
            {
                if (change.Add.Count == 0)
                {
                    continue;
                }

                await _collectionManager.CreateCollectionAsync(new CollectionCreationOptions
                {
                    Name = change.Name,
                    IsLocked = true,
                    ItemIdList = change.Add.Select(id => id.ToString("N")).ToArray(),
                }).ConfigureAwait(false);
                LogCreatedCollection(_logger, change.Name, change.Add.Count);
                continue;
            }

            if (change.Add.Count > 0)
            {
                await _collectionManager.AddToCollectionAsync(boxSet.Id, change.Add).ConfigureAwait(false);
            }

            if (change.Remove.Count > 0)
            {
                await _collectionManager.RemoveFromCollectionAsync(boxSet.Id, change.Remove).ConfigureAwait(false);
            }
        }

        return changes.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Don't Leave Yet: scanned {Movies} movies, {Flagged} with credits scenes, updated tags on {TagsChanged}, changed {CollectionsChanged} collections, updated {TaglinesChanged} taglines, downloaded {SharedDownloaded} shared entries")]
    private static partial void LogResult(ILogger logger, int movies, int flagged, int tagsChanged, int collectionsChanged, int taglinesChanged, int sharedDownloaded);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Don't Leave Yet: couldn't download the shared dataset; using the last saved copy")]
    private static partial void LogDatasetFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Don't Leave Yet: TMDB rejected the API key; skipping the TMDB fallback for this run")]
    private static partial void LogTmdbKeyRejected(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Don't Leave Yet: TMDB lookup failed for {Movie}")]
    private static partial void LogTmdbLookupFailed(ILogger logger, Exception ex, string movie);

    [LoggerMessage(Level = LogLevel.Information, Message = "Don't Leave Yet: created collection {Name} with {Count} movies")]
    private static partial void LogCreatedCollection(ILogger logger, string name, int count);
}
