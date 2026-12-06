using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Configuration;

namespace Jellyfin.Plugin.DontLeaveYet.Detection;

/// <summary>
/// Plans the optional tagline banner. The banner is a prefix ("Stay after the credits · original
/// tagline"), so removing it restores the original without storing anything.
/// </summary>
public static class TaglinePlanner
{
    /// <summary>Separator between the banner and the original tagline.</summary>
    public const string Separator = " · ";

    /// <summary>
    /// Gets the banner text for a movie, or null when it has no scene.
    /// </summary>
    /// <param name="labels">The movie's labels from <see cref="LabelPlanner.LabelsFor"/>.</param>
    /// <returns>The banner, or null.</returns>
    public static string? BannerFor(IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var parts = labels.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        return parts.Count == 0 ? null : string.Join(" and ", parts);
    }

    /// <summary>
    /// Gets every banner this plugin could have written, longest first.
    /// </summary>
    /// <param name="config">Plugin settings.</param>
    /// <returns>Possible banners.</returns>
    public static IReadOnlyList<string> PossibleBanners(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var banners = new HashSet<string>(StringComparer.Ordinal)
        {
            config.SpoilerSafeLabel,
            config.MidCreditsLabel,
            config.PostCreditsLabel,
            config.MidCreditsLabel + " and " + config.PostCreditsLabel,
        };
        banners.RemoveWhere(string.IsNullOrWhiteSpace);
        return banners.OrderByDescending(b => b.Length).ToList();
    }

    /// <summary>
    /// Computes the new tagline.
    /// </summary>
    /// <param name="current">Current tagline (may be null).</param>
    /// <param name="banner">Banner to show, or null to remove ours.</param>
    /// <param name="possibleBanners">Banners we may have written before.</param>
    /// <returns>The new tagline, or null when nothing changes. Empty string means "no tagline".</returns>
    public static string? Plan(string? current, string? banner, IReadOnlyList<string> possibleBanners)
    {
        ArgumentNullException.ThrowIfNull(possibleBanners);

        var original = Strip(current ?? string.Empty, possibleBanners);
        var next = banner is null
            ? original
            : original.Length == 0 ? banner : banner + Separator + original;

        return string.Equals(next, current ?? string.Empty, StringComparison.Ordinal) ? null : next;
    }

    private static string Strip(string tagline, IReadOnlyList<string> possibleBanners)
    {
        foreach (var banner in possibleBanners)
        {
            if (string.Equals(tagline, banner, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            if (tagline.StartsWith(banner + Separator, StringComparison.Ordinal))
            {
                return tagline[(banner.Length + Separator.Length)..];
            }
        }

        return tagline;
    }
}
