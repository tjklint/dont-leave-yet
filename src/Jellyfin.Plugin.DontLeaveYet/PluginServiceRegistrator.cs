using Jellyfin.Plugin.DontLeaveYet.Player;
using Jellyfin.Plugin.DontLeaveYet.Segments;
using MediaBrowser.Controller;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.DontLeaveYet;

/// <summary>
/// Registers the plugin's services with Jellyfin.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IMediaSegmentProvider, CreditsSceneSegmentProvider>();
        serviceCollection.AddTransient<IStartupFilter, WebInjectionStartupFilter>();
    }
}
