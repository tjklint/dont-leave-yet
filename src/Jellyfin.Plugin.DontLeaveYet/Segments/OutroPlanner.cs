using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Segments;

/// <summary>
/// An Outro segment to emit, in seconds.
/// </summary>
/// <param name="StartSec">Start.</param>
/// <param name="EndSec">End.</param>
public readonly record struct OutroSpan(double StartSec, double EndSec);

/// <summary>
/// Splits the credits into Outro segments that stop right before each scene, so every app's
/// "Skip" button lands on the scene instead of jumping past it.
/// </summary>
public static class OutroPlanner
{
    /// <summary>
    /// Shortest segment worth emitting. jellyfin-web ignores skip prompts under 3 seconds.
    /// </summary>
    public const double MinSpanSec = 3;

    /// <summary>
    /// Plans Outro segments.
    /// </summary>
    /// <param name="timestamps">Scene timestamps.</param>
    /// <param name="fileEndSec">File runtime in seconds.</param>
    /// <returns>Segments in order: credits → first scene, between scenes, last scene → end.</returns>
    public static IReadOnlyList<OutroSpan> Plan(SceneTimestamps timestamps, double fileEndSec)
    {
        ArgumentNullException.ThrowIfNull(timestamps);

        var spans = new List<OutroSpan>();
        var scenes = timestamps.Scenes.OrderBy(s => s.StartSec).ToList();
        if (scenes.Count == 0 || fileEndSec <= 0)
        {
            return spans;
        }

        // Without a known credits start there is nothing to skip before the first scene.
        double? cursor = timestamps.CreditsStartSec;
        foreach (var scene in scenes)
        {
            if (cursor is not null && scene.StartSec - cursor.Value >= MinSpanSec)
            {
                spans.Add(new OutroSpan(cursor.Value, scene.StartSec));
            }

            cursor = Math.Max(cursor ?? 0, scene.EndSec);
        }

        if (cursor is not null && fileEndSec - cursor.Value >= MinSpanSec)
        {
            spans.Add(new OutroSpan(cursor.Value, fileEndSec));
        }

        return spans;
    }
}
