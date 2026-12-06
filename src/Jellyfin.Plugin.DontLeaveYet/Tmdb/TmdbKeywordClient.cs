using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.DontLeaveYet.Tmdb;

/// <summary>
/// Fetches a movie's keyword ids from the TMDB API. Only used when Jellyfin's own TMDb
/// provider didn't save keywords as tags.
/// </summary>
public sealed class TmdbKeywordClient
{
    private const string BaseUrl = "https://api.themoviedb.org/3/movie/";
    private readonly HttpClient _http;

    /// <summary>
    /// Initializes a new instance of the <see cref="TmdbKeywordClient"/> class.
    /// </summary>
    /// <param name="http">HTTP client.</param>
    public TmdbKeywordClient(HttpClient http)
    {
        _http = http;
    }

    /// <summary>
    /// Gets keyword ids for a TMDB movie.
    /// </summary>
    /// <param name="tmdbId">TMDB movie id.</param>
    /// <param name="apiKey">A v3 API key, or a v4 read access token (starts with "eyJ").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Keyword ids, or null when TMDB doesn't know the movie.</returns>
    public async Task<IReadOnlyList<int>?> GetKeywordIdsAsync(string tmdbId, string apiKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tmdbId);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        var isBearer = apiKey.StartsWith("eyJ", StringComparison.Ordinal);
        var url = BaseUrl + Uri.EscapeDataString(tmdbId) + "/keywords"
            + (isBearer ? string.Empty : "?api_key=" + Uri.EscapeDataString(apiKey));

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url));
        if (isBearer)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ParseKeywordIds(json);
    }

    /// <summary>
    /// Parses the <c>/movie/{id}/keywords</c> response.
    /// </summary>
    /// <param name="json">Response body.</param>
    /// <returns>Keyword ids.</returns>
    public static IReadOnlyList<int> ParseKeywordIds(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("keywords", out var keywords) || keywords.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return keywords.EnumerateArray()
            .Where(k => k.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number)
            .Select(k => k.GetProperty("id").GetInt32())
            .ToList();
    }

    /// <summary>
    /// Formats a TMDB id for logging.
    /// </summary>
    /// <param name="tmdbId">TMDB id.</param>
    /// <returns>A short description.</returns>
    public static string Describe(string tmdbId) => string.Format(CultureInfo.InvariantCulture, "tmdb:{0}", tmdbId);
}
