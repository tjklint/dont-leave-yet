using System;
using Jellyfin.Plugin.DontLeaveYet.Player;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Jellyfin.Plugin.DontLeaveYet.Http;

/// <summary>
/// Puts the plugin's middleware in front of Jellyfin's own pipeline.
/// </summary>
public sealed class PluginStartupFilter : IStartupFilter
{
    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.UseMiddleware<WebInjectionMiddleware>();
            app.UseMiddleware<SegmentRewriteMiddleware>();
            next(app);
        };
}
