namespace Jellyfin.Plugin.DontLeaveYet.Detection;

/// <summary>
/// Which kinds of credits scenes a movie has.
/// </summary>
/// <param name="Mid">The movie has a scene during the credits.</param>
/// <param name="Post">The movie has a scene after the credits.</param>
public readonly record struct CreditsScenes(bool Mid, bool Post)
{
    /// <summary>
    /// Gets a value for a movie with no known credits scenes.
    /// </summary>
    public static CreditsScenes None => default;

    /// <summary>
    /// Gets a value indicating whether the movie has any credits scene.
    /// </summary>
    public bool Any => Mid || Post;

    /// <summary>
    /// Combines two sources (e.g. TMDB tags and local timestamps).
    /// </summary>
    /// <param name="other">The other source.</param>
    /// <returns>Scenes found by either source.</returns>
    public CreditsScenes Or(CreditsScenes other) => new(Mid || other.Mid, Post || other.Post);
}
