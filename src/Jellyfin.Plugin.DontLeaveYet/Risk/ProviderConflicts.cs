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
/// <param name="TrimsOthers">Whether other providers' Outros are cut at known scenes.</param>
public sealed record LibraryConflict(string Library, bool OurProviderEnabled, IReadOnlyList<string> OtherProviders, bool TrimsOthers = false)
{
    /// <summary>
    /// Gets a value indicating whether the library needs attention. With trimming on, other
    /// providers are fine; only a library with no credits provider at all needs a look.
    /// </summary>
    public bool NeedsAttention => TrimsOthers
        ? !OurProviderEnabled && OtherProviders.Count == 0
        : !OurProviderEnabled || OtherProviders.Count > 0;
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
    /// <param name="trimsOthers">Whether other providers' Outros are cut at known scenes.</param>
    /// <returns>The library's state.</returns>
    public static LibraryConflict Check(
        string library,
        IEnumerable<string> allProviders,
        IEnumerable<string> disabledProviders,
        string ourProvider,
        bool trimsOthers = false)
    {
        ArgumentNullException.ThrowIfNull(allProviders);
        ArgumentNullException.ThrowIfNull(disabledProviders);

        var disabled = new HashSet<string>(disabledProviders, StringComparer.OrdinalIgnoreCase);
        var enabled = allProviders.Where(p => !disabled.Contains(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return new LibraryConflict(
            library,
            enabled.Contains(ourProvider, StringComparer.OrdinalIgnoreCase),
            enabled.Where(p => !string.Equals(p, ourProvider, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList(),
            trimsOthers);
    }
}
