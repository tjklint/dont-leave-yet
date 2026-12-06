using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.DontLeaveYet.Detection;

/// <summary>
/// TMDB keywords that mark credits scenes. Jellyfin's built-in TMDb provider saves keyword
/// names as movie tags, so we match on the name there and on the id against the TMDB API.
/// </summary>
public static class TmdbKeywords
{
    /// <summary>TMDB keyword id for "aftercreditsstinger" (post-credits scene).</summary>
    public const int AfterCreditsId = 179430;

    /// <summary>TMDB keyword id for "duringcreditsstinger" (mid-credits scene).</summary>
    public const int DuringCreditsId = 179431;

    /// <summary>TMDB keyword name for a post-credits scene.</summary>
    public const string AfterCreditsName = "aftercreditsstinger";

    /// <summary>TMDB keyword name for a mid-credits scene.</summary>
    public const string DuringCreditsName = "duringcreditsstinger";

    /// <summary>
    /// Reads credits-scene flags from a movie's tags.
    /// </summary>
    /// <param name="tags">The movie's tags. Null is treated as empty.</param>
    /// <returns>The detected scenes.</returns>
    public static CreditsScenes FromTags(IEnumerable<string>? tags)
    {
        if (tags is null)
        {
            return CreditsScenes.None;
        }

        bool mid = false, post = false;
        foreach (var raw in tags)
        {
            var tag = raw?.Trim();
            if (string.Equals(tag, DuringCreditsName, StringComparison.OrdinalIgnoreCase))
            {
                mid = true;
            }
            else if (string.Equals(tag, AfterCreditsName, StringComparison.OrdinalIgnoreCase))
            {
                post = true;
            }
        }

        return new CreditsScenes(mid, post);
    }

    /// <summary>
    /// Reads credits-scene flags from TMDB keyword ids (the API fallback).
    /// </summary>
    /// <param name="keywordIds">Keyword ids returned by <c>/movie/{id}/keywords</c>.</param>
    /// <returns>The detected scenes.</returns>
    public static CreditsScenes FromKeywordIds(IEnumerable<int>? keywordIds)
    {
        if (keywordIds is null)
        {
            return CreditsScenes.None;
        }

        bool mid = false, post = false;
        foreach (var id in keywordIds)
        {
            mid |= id == DuringCreditsId;
            post |= id == AfterCreditsId;
        }

        return new CreditsScenes(mid, post);
    }
}
