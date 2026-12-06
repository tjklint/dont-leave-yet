using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Dataset;

/// <summary>
/// How a local file was matched to a cut in the shared dataset.
/// </summary>
public enum MatchKind
{
    /// <summary>Same runtime (within a couple of seconds): times used as they are.</summary>
    Exact,

    /// <summary>PAL speed-up (25 fps vs 23.976): every time scaled by the runtime ratio.</summary>
    Pal,

    /// <summary>Different runtime: times measured back from the end of the file.</summary>
    FromEnd,
}

/// <summary>
/// A dataset cut converted to timestamps for one local file.
/// </summary>
/// <param name="Timestamps">Timestamps in the local file's time.</param>
/// <param name="Kind">How it matched.</param>
public sealed record CutMatch(SceneTimestamps Timestamps, MatchKind Kind);

/// <summary>
/// Matches a local file to the best cut of a movie and converts its times.
/// </summary>
public static class CutMatcher
{
    /// <summary>Runtimes this close count as the same file.</summary>
    public const double ExactToleranceSec = 2;

    /// <summary>The PAL speed-up ratio, 23.976 / 25.</summary>
    public const double PalRatio = 24000.0 / 1001.0 / 25.0;

    /// <summary>How far off the PAL ratio a file may be (about 5 s on a two-hour movie).</summary>
    public const double PalTolerance = 0.0007;

    /// <summary>Beyond this runtime difference the file is probably a different edit; don't guess.</summary>
    public const double MaxFromEndDiffSec = 15 * 60;

    /// <summary>
    /// Finds the best cut for a file.
    /// </summary>
    /// <param name="entry">Dataset entry.</param>
    /// <param name="fileRuntimeSec">Local file runtime.</param>
    /// <returns>The match, or null when no cut fits (flags still apply; no segments).</returns>
    public static CutMatch? Match(DatasetEntry entry, double fileRuntimeSec)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (fileRuntimeSec <= 0 || entry.Cuts.Count == 0)
        {
            return null;
        }

        var exact = entry.Cuts
            .Where(c => Math.Abs(c.RuntimeSec - fileRuntimeSec) <= ExactToleranceSec)
            .OrderBy(c => Math.Abs(c.RuntimeSec - fileRuntimeSec))
            .ThenByDescending(c => c.Confirmations)
            .FirstOrDefault();
        if (exact is not null)
        {
            return Build(exact, s => s, MatchKind.Exact, fileRuntimeSec);
        }

        var pal = entry.Cuts
            .Where(c => Math.Abs((fileRuntimeSec / c.RuntimeSec) - PalRatio) <= PalTolerance)
            .OrderByDescending(c => c.Confirmations)
            .FirstOrDefault();
        if (pal is not null)
        {
            var ratio = fileRuntimeSec / pal.RuntimeSec;
            return Build(pal, s => s * ratio, MatchKind.Pal, fileRuntimeSec);
        }

        var closest = entry.Cuts
            .Where(c => Math.Abs(c.RuntimeSec - fileRuntimeSec) <= MaxFromEndDiffSec)
            .OrderBy(c => Math.Abs(c.RuntimeSec - fileRuntimeSec))
            .ThenByDescending(c => c.Confirmations)
            .FirstOrDefault();
        if (closest is not null)
        {
            var shift = fileRuntimeSec - closest.RuntimeSec;
            return Build(closest, s => s + shift, MatchKind.FromEnd, fileRuntimeSec);
        }

        return null;
    }

    private static CutMatch? Build(DatasetCut cut, Func<double, double> map, MatchKind kind, double fileRuntimeSec)
    {
        var scenes = new List<CreditsScene>();
        foreach (var s in cut.Scenes)
        {
            if (!TryType(s.Type, out var type))
            {
                return null;
            }

            scenes.Add(new CreditsScene(type, Round(map(s.StartSec)), Round(Math.Min(map(s.EndSec), fileRuntimeSec))));
        }

        double? credits = cut.CreditsStartSec is { } cs ? Round(map(cs)) : null;
        var timestamps = new SceneTimestamps(credits, fileRuntimeSec, scenes);

        // A verified "no scene" cut is a valid match with no scenes; otherwise the result must
        // still make sense in the local file (shifting can push times off the start).
        if (scenes.Count > 0 && timestamps.Validate().Count > 0)
        {
            return null;
        }

        return new CutMatch(timestamps, kind);
    }

    private static bool TryType(string type, out SceneType sceneType)
        => Enum.TryParse(type, ignoreCase: true, out sceneType) && Enum.IsDefined(sceneType);

    private static double Round(double sec) => Math.Round(sec, 1);
}
