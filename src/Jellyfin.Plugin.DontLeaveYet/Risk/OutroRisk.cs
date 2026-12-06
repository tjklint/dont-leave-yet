using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Detection;

namespace Jellyfin.Plugin.DontLeaveYet.Risk;

/// <summary>
/// A skip segment, in ticks.
/// </summary>
/// <param name="StartTicks">Segment start.</param>
/// <param name="EndTicks">Segment end.</param>
public readonly record struct SegmentSpan(long StartTicks, long EndTicks);

/// <summary>
/// Decides whether a skip-credits (Outro) segment would jump past a credits scene.
/// </summary>
public static class OutroRisk
{
    /// <summary>
    /// How close to the end of the file an Outro has to run to count as covering the scene.
    /// </summary>
    public static readonly TimeSpan EndTolerance = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Returns how many seconds before the end of the file the riskiest Outro ends, or null
    /// when the movie has no scene or no Outro reaches the end.
    /// </summary>
    /// <param name="scenes">Detected scenes.</param>
    /// <param name="runtimeTicks">File runtime in ticks; null or zero means unknown.</param>
    /// <param name="outros">Outro segments from every provider.</param>
    /// <returns>Seconds from the end, or null when not at risk.</returns>
    public static double? SecondsFromEnd(CreditsScenes scenes, long? runtimeTicks, IEnumerable<SegmentSpan> outros)
    {
        ArgumentNullException.ThrowIfNull(outros);

        if (!scenes.Any || runtimeTicks is not > 0)
        {
            return null;
        }

        var latestEnd = outros.Select(o => (long?)o.EndTicks).Max();
        if (latestEnd is null)
        {
            return null;
        }

        var gap = runtimeTicks.Value - latestEnd.Value;
        return gap <= EndTolerance.Ticks ? Math.Max(0, gap) / (double)TimeSpan.TicksPerSecond : null;
    }

    /// <summary>
    /// With known scene times, finds an Outro that starts before a scene and runs past its start
    /// (so Skip jumps over it). Returns seconds of the scene that get skipped, or null when no
    /// Outro covers any scene. Our own split segments end right at the scene, so they never count.
    /// </summary>
    /// <param name="sceneStartsSec">Scene start times in seconds.</param>
    /// <param name="outros">Outro segments from every provider.</param>
    /// <returns>Seconds skipped past the first covered scene start, or null.</returns>
    public static double? CoveredSceneSeconds(IEnumerable<double> sceneStartsSec, IEnumerable<SegmentSpan> outros)
    {
        ArgumentNullException.ThrowIfNull(sceneStartsSec);
        ArgumentNullException.ThrowIfNull(outros);

        // Half a second of slack for rounding between providers.
        const double SlackSec = 0.5;
        var spans = outros.ToList();
        foreach (var start in sceneStartsSec.OrderBy(s => s))
        {
            var startTicks = (long)(start * TimeSpan.TicksPerSecond);
            var covering = spans
                .Where(o => o.StartTicks < startTicks && o.EndTicks > startTicks + (long)(SlackSec * TimeSpan.TicksPerSecond))
                .Select(o => (o.EndTicks - startTicks) / (double)TimeSpan.TicksPerSecond)
                .DefaultIfEmpty(-1)
                .Max();
            if (covering > 0)
            {
                return covering;
            }
        }

        return null;
    }
}
