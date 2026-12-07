using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.DontLeaveYet.Configuration;

/// <summary>
/// Plugin settings, edited on the dashboard config page.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether visible labels hide the mid/post split and scene count,
    /// and the skip button just says "Skip credits". Off by default.
    /// </summary>
    public bool SpoilerSafe { get; set; }

    /// <summary>
    /// Gets or sets the label used for every flagged movie in spoiler-safe mode.
    /// </summary>
    public string SpoilerSafeLabel { get; set; } = "Stay after the credits";

    /// <summary>
    /// Gets or sets the label for movies with a mid-credits scene (detailed mode).
    /// </summary>
    public string MidCreditsLabel { get; set; } = "Mid-credits scene";

    /// <summary>
    /// Gets or sets the label for movies with a post-credits scene (detailed mode).
    /// </summary>
    public string PostCreditsLabel { get; set; } = "Post-credits scene";

    /// <summary>
    /// Gets or sets a value indicating whether friendly tags are added to movies.
    /// </summary>
    public bool AddTags { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether collections are kept in sync.
    /// </summary>
    public bool ManageCollections { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a tagline banner is prepended. Off by default.
    /// </summary>
    public bool AddTagline { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether scene times are downloaded from the shared dataset.
    /// </summary>
    public bool UseSharedDataset { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the web player shows a notice during the credits
    /// and relabels the skip button.
    /// </summary>
    public bool ShowPlayerNotice { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether other plugins' Outro segments (for example Intro
    /// Skipper's) are cut at known scenes when players fetch them.
    /// </summary>
    public bool TrimOtherOutros { get; set; } = true;

    /// <summary>
    /// Gets or sets an optional TMDB API key, used only when keyword tags are missing.
    /// </summary>
    public string TmdbApiKey { get; set; } = string.Empty;
}
