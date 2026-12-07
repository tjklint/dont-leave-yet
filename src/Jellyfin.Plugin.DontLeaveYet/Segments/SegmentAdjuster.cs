using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Segments;

/// <summary>
/// An Outro after adjusting, with the index of the segment it came from.
/// </summary>
/// <param name="StartTicks">Start.</param>
/// <param name="EndTicks">End.</param>
/// <param name="SourceIndex">Index of the original segment it was cut from.</param>
public readonly record struct AdjustedOutro(long StartTicks, long EndTicks, int SourceIndex);

/// <summary>
/// Cuts every provider's Outro segments around known scenes, so Skip stops at each scene
/// whichever plugin found the credits. Overlapping Outros (for example Intro Skipper's and ours)
/// become one, so the skip button doesn't show twice.
/// </summary>
public static class SegmentAdjuster
{
    /// <summary>Outros this close together are treated as one.</summary>
    public static readonly long JoinTicks = TimeSpan.FromSeconds(1).Ticks;

    /// <summary>Pieces shorter than this are dropped (jellyfin-web ignores prompts under 3 s).</summary>
    public static readonly long MinTicks = TimeSpan.FromSeconds(OutroPlanner.MinSpanSec).Ticks;

    /// <summary>
    /// Adjusts Outros. Without scenes, or when no Outro touches a scene, they come back unchanged.
    /// </summary>
    /// <param name="outros">Outro segments from every provider, in any order.</param>
    /// <param name="scenes">Known scenes.</param>
    /// <returns>The adjusted Outros, ordered by start.</returns>
    public static IReadOnlyList<AdjustedOutro> Adjust(IReadOnlyList<SegmentSpan> outros, IReadOnlyList<CreditsScene> scenes)
    {
        ArgumentNullException.ThrowIfNull(outros);
        ArgumentNullException.ThrowIfNull(scenes);

        var unchanged = outros
            .Select((o, i) => new AdjustedOutro(o.StartTicks, o.EndTicks, i))
            .OrderBy(o => o.StartTicks)
            .ToList();

        var cuts = scenes
            .Select(s => (Start: Ticks(s.StartSec), End: Ticks(s.EndSec)))
            .Where(s => s.End > s.Start)
            .OrderBy(s => s.Start)
            .ToList();

        if (cuts.Count == 0 || !unchanged.Any(o => cuts.Any(c => o.StartTicks < c.End && o.EndTicks > c.Start)))
        {
            return unchanged;
        }

        // Join overlapping Outros, keeping the earliest one's identity.
        var joined = new List<AdjustedOutro>();
        foreach (var o in unchanged)
        {
            if (joined.Count > 0 && o.StartTicks <= joined[^1].EndTicks + JoinTicks)
            {
                var last = joined[^1];
                joined[^1] = last with { EndTicks = Math.Max(last.EndTicks, o.EndTicks) };
            }
            else
            {
                joined.Add(o);
            }
        }

        // Remove every scene from every Outro.
        var result = new List<AdjustedOutro>();
        foreach (var o in joined)
        {
            var start = o.StartTicks;
            foreach (var c in cuts)
            {
                if (c.End <= start || c.Start >= o.EndTicks)
                {
                    continue;
                }

                Add(result, start, Math.Min(c.Start, o.EndTicks), o.SourceIndex);
                start = Math.Max(start, c.End);
            }

            Add(result, start, o.EndTicks, o.SourceIndex);
        }

        return result;
    }

    /// <summary>
    /// The Outros players will get: adjusted when trimming is on and scene times are known.
    /// </summary>
    /// <param name="outros">Stored Outro segments from every provider.</param>
    /// <param name="timestamps">Scene times, if known.</param>
    /// <param name="trim">Whether trimming other providers' Outros is on.</param>
    /// <returns>Outros as served.</returns>
    public static IReadOnlyList<SegmentSpan> AsServed(IReadOnlyList<SegmentSpan> outros, SceneTimestamps? timestamps, bool trim)
    {
        ArgumentNullException.ThrowIfNull(outros);
        return trim && timestamps is not null
            ? Adjust(outros, timestamps.Scenes).Select(o => new SegmentSpan(o.StartTicks, o.EndTicks)).ToList()
            : outros;
    }

    private static void Add(List<AdjustedOutro> result, long start, long end, int source)
    {
        if (end - start >= MinTicks)
        {
            result.Add(new AdjustedOutro(start, end, source));
        }
    }

    private static long Ticks(double sec) => (long)(sec * TimeSpan.TicksPerSecond);
}
