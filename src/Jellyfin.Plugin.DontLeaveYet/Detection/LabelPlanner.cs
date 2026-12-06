using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Configuration;

namespace Jellyfin.Plugin.DontLeaveYet.Detection;

/// <summary>
/// Decides which visible labels a movie gets, honoring spoiler-safe mode, and computes
/// tag edits that only touch labels this plugin owns.
/// </summary>
public static class LabelPlanner
{
    /// <summary>
    /// Gets the labels a movie should show.
    /// </summary>
    /// <param name="scenes">Detected scenes.</param>
    /// <param name="config">Plugin settings.</param>
    /// <returns>Labels in display order; empty when there is no scene.</returns>
    public static IReadOnlyList<string> LabelsFor(CreditsScenes scenes, PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!scenes.Any)
        {
            return [];
        }

        if (config.SpoilerSafe)
        {
            return [config.SpoilerSafeLabel];
        }

        var labels = new List<string>(2);
        if (scenes.Mid)
        {
            labels.Add(config.MidCreditsLabel);
        }

        if (scenes.Post)
        {
            labels.Add(config.PostCreditsLabel);
        }

        return labels;
    }

    /// <summary>
    /// Gets the labels the current settings can produce (one collection each).
    /// </summary>
    /// <param name="config">Plugin settings.</param>
    /// <returns>The active labels.</returns>
    public static IReadOnlyList<string> ActiveLabels(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        IEnumerable<string> labels = config.SpoilerSafe
            ? [config.SpoilerSafeLabel]
            : [config.MidCreditsLabel, config.PostCreditsLabel];

        return labels
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Gets every label this plugin may have written, so stale ones can be removed when
    /// settings or flags change.
    /// </summary>
    /// <param name="config">Plugin settings.</param>
    /// <param name="previousLabels">Labels from earlier settings, if the user renamed them.</param>
    /// <returns>A case-insensitive set of owned labels.</returns>
    public static ISet<string> OwnedLabels(PluginConfiguration config, IEnumerable<string>? previousLabels = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            config.SpoilerSafeLabel,
            config.MidCreditsLabel,
            config.PostCreditsLabel,
        };

        if (previousLabels is not null)
        {
            owned.UnionWith(previousLabels);
        }

        owned.RemoveWhere(string.IsNullOrWhiteSpace);
        return owned;
    }

    /// <summary>
    /// Computes a movie's new tag list: removes owned labels that are no longer wanted, adds
    /// wanted ones, and leaves every other tag (including TMDB's) untouched.
    /// </summary>
    /// <param name="currentTags">The movie's current tags.</param>
    /// <param name="wantedLabels">Labels the movie should have.</param>
    /// <param name="ownedLabels">Labels this plugin manages.</param>
    /// <returns>The new tag array, or null when nothing changes.</returns>
    public static string[]? PlanTags(
        IReadOnlyList<string> currentTags,
        IReadOnlyList<string> wantedLabels,
        ISet<string> ownedLabels)
    {
        ArgumentNullException.ThrowIfNull(currentTags);
        ArgumentNullException.ThrowIfNull(wantedLabels);
        ArgumentNullException.ThrowIfNull(ownedLabels);

        var wanted = new HashSet<string>(wantedLabels.Where(l => !string.IsNullOrWhiteSpace(l)), StringComparer.OrdinalIgnoreCase);

        var result = currentTags
            .Where(t => !ownedLabels.Contains(t) || wanted.Contains(t))
            .ToList();

        foreach (var label in wantedLabels)
        {
            if (!string.IsNullOrWhiteSpace(label) && !result.Contains(label, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(label);
            }
        }

        return result.SequenceEqual(currentTags, StringComparer.Ordinal) ? null : result.ToArray();
    }
}
