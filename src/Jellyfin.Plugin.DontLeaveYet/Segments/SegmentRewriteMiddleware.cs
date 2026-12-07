using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Plugin.DontLeaveYet.Dataset;
using Jellyfin.Plugin.DontLeaveYet.Http;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.DontLeaveYet.Segments;

/// <summary>
/// Cuts other plugins' Outro segments (Intro Skipper, TheIntroDB…) at known scenes as players
/// fetch them. Their stored segments are never changed, so turning this off restores them.
/// </summary>
public sealed partial class SegmentRewriteMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="SegmentRewriteMiddleware"/> class.
    /// </summary>
    /// <param name="next">Next middleware.</param>
    public SegmentRewriteMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Gets the item id from a segment request path, or null for other requests.
    /// </summary>
    /// <param name="method">HTTP method.</param>
    /// <param name="path">Request path, possibly with a base URL in front.</param>
    /// <returns>The item id.</returns>
    public static Guid? ItemIdFromPath(string method, string? path)
    {
        if (!HttpMethods.IsGet(method) || path is null)
        {
            return null;
        }

        var match = SegmentsPath().Match(path);
        return match.Success && Guid.TryParse(match.Groups[1].Value, out var id) ? id : null;
    }

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var config = Plugin.Instance?.Configuration;
        var itemId = config?.TrimOtherOutros == true
            ? ItemIdFromPath(context.Request.Method, context.Request.PathBase + context.Request.Path)
            : null;
        var scenes = itemId is null ? null : ScenesFor(context.RequestServices, itemId.Value, config!.UseSharedDataset);
        if (scenes is null || scenes.Count == 0)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        await ResponseCapture.RunAsync(context, _next, "application/json", body => SegmentResponseRewriter.Rewrite(body, scenes))
            .ConfigureAwait(false);
    }

    private static IReadOnlyList<CreditsScene>? ScenesFor(IServiceProvider services, Guid itemId, bool useShared)
    {
        var library = services.GetService<ILibraryManager>();
        if (library?.GetItemById(itemId) is not Movie movie)
        {
            return null;
        }

        var local = TimestampStore.Default?.GetAll() ?? new Dictionary<Guid, SceneTimestamps>();
        var shared = useShared ? DatasetStore.Default?.Load() : null;
        return TimestampResolver.Resolve(movie.Id, movie.GetProviderId(MetadataProvider.Tmdb), movie.RunTimeTicks, local, shared)?.Timestamps.Scenes;
    }

    [GeneratedRegex(@"/MediaSegments/([0-9a-fA-F-]{32,36})/?$", RegexOptions.IgnoreCase)]
    private static partial Regex SegmentsPath();
}
