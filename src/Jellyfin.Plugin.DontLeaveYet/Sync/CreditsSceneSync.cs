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

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditsSceneSync"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="collectionManager">Collection manager.</param>
    /// <param name="logger">Logger.</param>
    public CreditsSceneSync(ILibraryManager libraryManager, ICollectionManager collectionManager, ILogger logger)
    {
        _libraryManager = libraryManager;
        _collectionManager = collectionManager;
        _logger = logger;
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
        for (var i = 0; i < movies.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var movie = movies[i];

            var scenes = TmdbKeywords.FromTags(movie.Tags);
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

        var collectionsChanged = await SyncCollectionsAsync(wanted, owned, cancellationToken).ConfigureAwait(false);
        progress.Report(100);

        var result = new SyncResult(movies.Count, flagged, tagsChanged, collectionsChanged, taglinesChanged);
        LogResult(_logger, result.Movies, result.Flagged, result.TagsChanged, result.CollectionsChanged, result.TaglinesChanged);
        return result;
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Don't Leave Yet: created collection {Name} with {Count} movies")]
    private static partial void LogCreatedCollection(ILogger logger, string name, int count);
}
