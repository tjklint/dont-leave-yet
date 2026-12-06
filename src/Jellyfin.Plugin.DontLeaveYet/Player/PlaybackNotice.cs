using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Player;

/// <summary>
/// A scene, as the web player sees it.
/// </summary>
/// <param name="Type">"mid" or "post", or null in spoiler-safe mode.</param>
/// <param name="StartSec">Scene start.</param>
/// <param name="EndSec">Scene end.</param>
public sealed record NoticeScene(string? Type, double StartSec, double EndSec);

/// <summary>
/// What the web player shows for one movie.
/// </summary>
/// <param name="CreditsStartSec">When the credits start, if known. The skip button is only relabelled after this.</param>
/// <param name="NoticeAtSec">When to show the notice: the credits start, or near the end when that's unknown.</param>
/// <param name="Scenes">Known scenes; empty when only the flags are known.</param>
/// <param name="Message">The notice text, e.g. "Stay after the credits".</param>
/// <param name="Hint">A second line about the skip button, or null.</param>
/// <param name="SkipLabel">Text for the skip button during the credits, or null to leave it alone.</param>
/// <param name="SkipLandsOnScene">Whether pressing Skip stops at the scene (false when another provider's Outro covers it).</param>
public sealed record PlaybackNotice(
    double? CreditsStartSec,
    double? NoticeAtSec,
    IReadOnlyList<NoticeScene> Scenes,
    string Message,
    string? Hint,
    string? SkipLabel,
    bool SkipLandsOnScene);

/// <summary>
/// Works out what the web player should say during the credits.
/// </summary>
public static class PlaybackNoticePlanner
{
    /// <summary>Skip button text when Skip stops at the scene.</summary>
    public const string SkipToScene = "Skip to the scene";

    /// <summary>Skip button text when Skip would jump over the scene.</summary>
    public const string SkipMissesScene = "Skip (misses the scene)";

    /// <summary>Hint when Skip stops at the scene.</summary>
    public const string HintLands = "Skip stops at the scene";

    /// <summary>Hint when Skip would jump over the scene.</summary>
    public const string HintMisses = "Skip jumps past it, so keep watching";

    /// <summary>Without a known credits start, show the notice this far into the movie.</summary>
    public const double FallbackNoticeFraction = 0.9;

    /// <summary>
    /// Plans the notice for one movie.
    /// </summary>
    /// <param name="flags">Scene flags from tags, the shared index and timestamps.</param>
    /// <param name="timestamps">Resolved timestamps, if any.</param>
    /// <param name="outros">Outro segments from every provider.</param>
    /// <param name="runtimeTicks">File runtime, if known.</param>
    /// <param name="config">Plugin settings (spoiler-safe mode and labels).</param>
    /// <returns>The notice, or null when the movie has no scene.</returns>
    public static PlaybackNotice? Plan(
        CreditsScenes flags,
        SceneTimestamps? timestamps,
        IEnumerable<SegmentSpan> outros,
        long? runtimeTicks,
        PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(outros);
        ArgumentNullException.ThrowIfNull(config);

        if (timestamps is not null)
        {
            flags = flags.Or(timestamps.ToFlags());
        }

        if (!flags.Any)
        {
            return null;
        }

        var spans = outros.ToList();
        var scenes = timestamps?.Scenes.OrderBy(s => s.StartSec).ToList() ?? [];
        var firstScene = scenes.Count > 0 ? scenes[0].StartSec : (double?)null;

        // Prefer the typed-in credits start, then the earliest Outro that starts before the first scene.
        var outroStart = spans
            .Select(o => o.StartTicks / (double)TimeSpan.TicksPerSecond)
            .Where(s => firstScene is null || s < firstScene)
            .Select(s => (double?)s)
            .Min();
        var creditsStart = timestamps?.CreditsStartSec ?? outroStart ?? firstScene;

        var runtimeSec = runtimeTicks is > 0 ? runtimeTicks.Value / (double)TimeSpan.TicksPerSecond : (double?)null;
        var noticeAt = creditsStart ?? runtimeSec * FallbackNoticeFraction;

        // With scene times we know exactly; without them, only an Outro running to the end is sure to miss it.
        var landsOnScene = scenes.Count > 0 && OutroRisk.CoveredSceneSeconds(scenes.Select(s => s.StartSec), spans) is null;
        var misses = scenes.Count > 0 ? !landsOnScene : OutroRisk.SecondsFromEnd(flags, runtimeTicks, spans) is not null;

        return new PlaybackNotice(
            creditsStart,
            noticeAt,
            scenes.Select(s => new NoticeScene(config.SpoilerSafe ? null : s.Type == SceneType.Mid ? "mid" : "post", s.StartSec, s.EndSec)).ToList(),
            Message(flags, config),
            landsOnScene ? HintLands : misses ? HintMisses : null,
            landsOnScene ? SkipToScene : misses ? SkipMissesScene : null,
            landsOnScene);
    }

    private static string Message(CreditsScenes flags, PluginConfiguration config)
    {
        if (config.SpoilerSafe)
        {
            return config.SpoilerSafeLabel;
        }

        return (flags.Mid, flags.Post) switch
        {
            (true, true) => "Mid- and post-credits scenes coming",
            (true, false) => config.MidCreditsLabel + " coming",
            _ => config.PostCreditsLabel + " coming",
        };
    }
}
