using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.DontLeaveYet.Timestamps;

/// <summary>
/// Kind of credits scene.
/// </summary>
public enum SceneType
{
    /// <summary>During the credits.</summary>
    Mid,

    /// <summary>After the credits.</summary>
    Post,
}

/// <summary>
/// One credits scene, in seconds from the start of the file.
/// </summary>
/// <param name="Type">Mid or post.</param>
/// <param name="StartSec">Scene start.</param>
/// <param name="EndSec">Scene end.</param>
public sealed record CreditsScene(SceneType Type, double StartSec, double EndSec);

/// <summary>
/// Timestamps for one movie file. Mirrors one "cut" in the shared dataset format.
/// </summary>
/// <param name="CreditsStartSec">When the credits start, if known.</param>
/// <param name="RuntimeSec">File runtime when the timestamps were taken, for matching later.</param>
/// <param name="Scenes">Scenes, in any order.</param>
public sealed record SceneTimestamps(double? CreditsStartSec, double? RuntimeSec, IReadOnlyList<CreditsScene> Scenes)
{
    /// <summary>
    /// Gets which kinds of scenes these timestamps describe.
    /// </summary>
    /// <returns>The scene flags.</returns>
    public Detection.CreditsScenes ToFlags()
        => new(Scenes.Any(s => s.Type == SceneType.Mid), Scenes.Any(s => s.Type == SceneType.Post));

    /// <summary>
    /// Checks the timestamps make sense.
    /// </summary>
    /// <returns>A list of problems; empty when valid.</returns>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Scenes.Count == 0)
        {
            problems.Add("Add at least one scene.");
        }

        foreach (var s in Scenes)
        {
            if (s.StartSec < 0 || s.EndSec <= s.StartSec)
            {
                problems.Add($"{s.Type} scene must end after it starts.");
            }

            if (RuntimeSec is > 0 && s.EndSec > RuntimeSec + 1)
            {
                problems.Add($"{s.Type} scene ends after the end of the movie.");
            }

            if (CreditsStartSec is not null && s.StartSec < CreditsStartSec)
            {
                problems.Add($"{s.Type} scene starts before the credits.");
            }
        }

        var ordered = Scenes.OrderBy(s => s.StartSec).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].StartSec < ordered[i - 1].EndSec)
            {
                problems.Add("Scenes overlap.");
                break;
            }
        }

        return problems;
    }
}

/// <summary>
/// Parses and formats times like "1:52:30", "112:30" or "6750".
/// </summary>
public static class TimeText
{
    /// <summary>
    /// Parses h:mm:ss, m:ss or plain seconds (decimals allowed in the last part).
    /// </summary>
    /// <param name="text">Text to parse.</param>
    /// <param name="seconds">Parsed seconds.</param>
    /// <returns>True when it parsed.</returns>
    public static bool TryParse(string? text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Split(':');
        if (parts.Length > 3)
        {
            return false;
        }

        double total = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            var isLast = i == parts.Length - 1;
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                || value < 0
                || (!isLast && value != Math.Floor(value))
                || (i > 0 && value >= 60))
            {
                return false;
            }

            total = (total * 60) + value;
        }

        seconds = total;
        return true;
    }

    /// <summary>
    /// Formats seconds as h:mm:ss or m:ss.
    /// </summary>
    /// <param name="seconds">Seconds.</param>
    /// <returns>Formatted time.</returns>
    public static string Format(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", t.Minutes, t.Seconds);
    }
}
