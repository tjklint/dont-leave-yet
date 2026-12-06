using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.DontLeaveYet.Risk;

/// <summary>
/// Segment providers in one movie library that matter for skip-credits.
/// </summary>
/// <param name="Library">Library name.</param>
/// <param name="OurProviderEnabled">Whether this plugin's segment provider is on.</param>
/// <param name="OtherProviders">Other enabled providers that can mark credits over a scene.</param>
public sealed record LibraryConflict(string Library, bool OurProviderEnabled, IReadOnlyList<string> OtherProviders)
{
    /// <summary>
    /// Gets a value indicating whether the library needs attention.
    /// </summary>
    public bool NeedsAttention => !OurProviderEnabled || OtherProviders.Count > 0;
}

/// <summary>
/// Works out which segment providers are active in a library.
/// </summary>
public static class ProviderConflicts
{
    /// <summary>
    /// Checks one library.
    /// </summary>
    /// <param name="library">Library name.</param>
    /// <param name="allProviders">Every installed segment provider name.</param>
    /// <param name="disabledProviders">Providers turned off in this library.</param>
    /// <param name="ourProvider">This plugin's provider name.</param>
    /// <returns>The library's state.</returns>
    public static LibraryConflict Check(
        string library,
        IEnumerable<string> allProviders,
        IEnumerable<string> disabledProviders,
        string ourProvider)
    {
        ArgumentNullException.ThrowIfNull(allProviders);
        ArgumentNullException.ThrowIfNull(disabledProviders);

        var disabled = new HashSet<string>(disabledProviders, StringComparer.OrdinalIgnoreCase);
        var enabled = allProviders.Where(p => !disabled.Contains(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return new LibraryConflict(
            library,
            enabled.Contains(ourProvider, StringComparer.OrdinalIgnoreCase),
            enabled.Where(p => !string.Equals(p, ourProvider, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList());
    }
}
