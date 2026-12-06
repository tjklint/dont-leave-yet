using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.DontLeaveYet.Dataset;

/// <summary>
/// Downloads the shared dataset from GitHub through jsDelivr's CDN.
/// </summary>
public sealed class DatasetClient
{
    /// <summary>Where the dataset files are served from.</summary>
    public const string BaseUrl = "https://cdn.jsdelivr.net/gh/tjklint/dont-leave-yet@main/data/";

    private readonly HttpClient _http;

    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetClient"/> class.
    /// </summary>
    /// <param name="http">HTTP client.</param>
    public DatasetClient(HttpClient http)
    {
        _http = http;
    }

    /// <summary>
    /// Downloads <c>index.json</c>.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The index.</returns>
    public async Task<DatasetIndex> GetIndexAsync(CancellationToken cancellationToken)
    {
        var json = await _http.GetStringAsync(new Uri(BaseUrl + "index.json"), cancellationToken).ConfigureAwait(false);
        return ParseIndex(json);
    }

    /// <summary>
    /// Downloads one movie's entry.
    /// </summary>
    /// <param name="tmdbId">TMDB id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The entry, or null when the dataset doesn't have it.</returns>
    public async Task<DatasetEntry?> GetEntryAsync(int tmdbId, CancellationToken cancellationToken)
    {
        var url = new Uri(BaseUrl + tmdbId.ToString(CultureInfo.InvariantCulture) + ".json");
        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ParseEntry(json);
    }

    /// <summary>
    /// Parses <c>index.json</c>.
    /// </summary>
    /// <param name="json">File contents.</param>
    /// <returns>The index.</returns>
    public static DatasetIndex ParseIndex(string json)
    {
        var index = JsonSerializer.Deserialize<DatasetIndex>(json, DatasetJson.Options);
        if (index?.Movies is null || index.Schema != 1)
        {
            throw new JsonException("Unsupported dataset index.");
        }

        return index;
    }

    /// <summary>
    /// Parses <c>{tmdbId}.json</c>.
    /// </summary>
    /// <param name="json">File contents.</param>
    /// <returns>The entry.</returns>
    public static DatasetEntry ParseEntry(string json)
    {
        var entry = JsonSerializer.Deserialize<DatasetEntry>(json, DatasetJson.Options);
        if (entry?.Cuts is null || entry.Schema != 1)
        {
            throw new JsonException("Unsupported dataset entry.");
        }

        return entry;
    }
}
