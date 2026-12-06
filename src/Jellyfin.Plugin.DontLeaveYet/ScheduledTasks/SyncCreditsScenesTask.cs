using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Sync;
using Jellyfin.Plugin.DontLeaveYet.Tmdb;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DontLeaveYet.ScheduledTasks;

/// <summary>
/// Scheduled task that tags flagged movies and keeps the collections up to date.
/// </summary>
public sealed class SyncCreditsScenesTask : IScheduledTask
{
    /// <summary>
    /// The task key, used by the config page's "Run now" button.
    /// </summary>
    public const string TaskKey = "DontLeaveYetSync";

    private readonly CreditsSceneSync _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncCreditsScenesTask"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="collectionManager">Collection manager.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="httpClientFactory">HTTP client factory, for the TMDB fallback and shared dataset.</param>
    /// <param name="segmentManager">Media segment manager.</param>
    public SyncCreditsScenesTask(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        ILogger<SyncCreditsScenesTask> logger,
        IHttpClientFactory httpClientFactory,
        IMediaSegmentManager segmentManager)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        var cachePath = Plugin.Instance is null ? null : Path.Combine(Plugin.Instance.DataFolderPath, "tmdb-keywords.json");
        _sync = new CreditsSceneSync(
            libraryManager,
            collectionManager,
            logger,
            new TmdbKeywordClient(httpClientFactory.CreateClient()),
            cachePath,
            new DatasetClient(httpClientFactory.CreateClient()),
            DatasetStore.Default,
            segmentManager);
    }

    /// <inheritdoc />
    public string Name => "Refresh credits-scene flags";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Downloads shared scene times, tags movies that have mid- or post-credits scenes and updates the collections.";

    /// <inheritdoc />
    public string Category => "Don't Leave Yet";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration
            ?? throw new InvalidOperationException("Plugin is not initialized.");
        return _sync.RunAsync(config, progress, cancellationToken);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.IntervalTrigger,
            IntervalTicks = TimeSpan.FromHours(24).Ticks,
        };
    }
}
