using Jellyfin.Plugin.DontLeaveYet.Configuration;

namespace Jellyfin.Plugin.DontLeaveYet.Tests;

public class PluginConfigurationTests
{
    [Fact]
    public void Defaults_are_spoiler_safe_and_do_not_edit_metadata()
    {
        var config = new PluginConfiguration();

        Assert.False(config.SpoilerSafe);
        Assert.True(config.ManageCollections);
        Assert.False(config.AddTagline);
        Assert.Equal(string.Empty, config.TmdbApiKey);
    }
}
