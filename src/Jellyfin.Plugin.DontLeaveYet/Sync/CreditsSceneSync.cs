using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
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
public sealed record SyncResult(int Movies, int Flagged, int TagsChanged, int CollectionsChanged, int TaglinesChanged);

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

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditsSceneSync"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="collectionManager">Collection manager.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="tmdb">TMDB client for the API fallback, or null to disable it.</param>
    /// <param name="keywordCachePath">Where to cache TMDB lookups.</param>
    public CreditsSceneSync(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        ILogger logger,
        TmdbKeywordClient? tmdb = null,
        string? keywordCachePath = null)
    {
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
        for (var i = 0; i < movies.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var movie = movies[i];

            var scenes = TmdbKeywords.FromTags(movie.Tags);
            if (local.TryGetValue(movie.Id, out var timestamps))
            {
                scenes = scenes.Or(timestamps.ToFlags());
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

            progress.Report(80.0 * (i + 1) / Math.Max(1, movies.Count));
        }

        cache?.Save();
        var collectionsChanged = await SyncCollectionsAsync(wanted, owned, cancellationToken).ConfigureAwait(false);
        progress.Report(100);

        var result = new SyncResult(movies.Count, flagged, tagsChanged, collectionsChanged, taglinesChanged);
        LogResult(_logger, result.Movies, result.Flagged, result.TagsChanged, result.CollectionsChanged, result.TaglinesChanged);
        return result;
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Don't Leave Yet: scanned {Movies} movies, {Flagged} with credits scenes, updated tags on {TagsChanged}, changed {CollectionsChanged} collections, updated {TaglinesChanged} taglines")]
    private static partial void LogResult(ILogger logger, int movies, int flagged, int tagsChanged, int collectionsChanged, int taglinesChanged);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Don't Leave Yet: TMDB rejected the API key; skipping the TMDB fallback for this run")]
    private static partial void LogTmdbKeyRejected(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Don't Leave Yet: TMDB lookup failed for {Movie}")]
    private static partial void LogTmdbLookupFailed(ILogger logger, Exception ex, string movie);

    [LoggerMessage(Level = LogLevel.Information, Message = "Don't Leave Yet: created collection {Name} with {Count} movies")]
    private static partial void LogCreatedCollection(ILogger logger, string name, int count);
}
