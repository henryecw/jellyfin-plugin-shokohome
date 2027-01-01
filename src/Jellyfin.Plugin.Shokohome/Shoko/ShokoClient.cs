using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.Shokohome.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.Shoko;

public sealed class ShokoApiException : Exception
{
    public ShokoApiException(string message)
        : base(message)
    {
    }

    public ShokoApiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed record ShokoImagePayload(byte[] Bytes, string ContentType);

/// <summary>
/// Typed HTTP client for Shoko Server 6 API v3. Uses the <c>apikey</c> header. All routes were
/// verified against the ShokoServer source (AiringScheduleController, SeriesController,
/// ImageController).
/// </summary>
public sealed class ShokoClient
{
    public const int MaxImageBytes = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly HttpClient _httpClient;
    private readonly IPluginConfigurationProvider _config;
    private readonly ILogger<ShokoClient> _logger;

    [ActivatorUtilitiesConstructor]
    public ShokoClient(IPluginConfigurationProvider config, ILogger<ShokoClient> logger)
        : this(
            new HttpClient(new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                AutomaticDecompression = DecompressionMethods.All
            }),
            config,
            logger)
    {
    }

    public ShokoClient(HttpClient httpClient, IPluginConfigurationProvider config, ILogger<ShokoClient> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Checks connectivity and credentials against the season endpoint. Throws
    /// <see cref="ShokoApiException"/> with an actionable message on failure.
    /// </summary>
    public async Task TestConnectionAsync(string baseUrl, string apiKey, CancellationToken cancellationToken)
    {
        var seasons = await SendAsync<List<ShokoAiringSeason>>(
            "/api/v3/AiringSchedule/Season?inCollection=true",
            baseUrl,
            apiKey,
            cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Shoko connection test succeeded; {Count} seasons returned.", seasons?.Count ?? 0);
    }

    public Task<List<ShokoAiringSeason>> GetSeasonsAsync(CancellationToken cancellationToken)
    {
        // inCollection=true: every anime Shoko has AniDB data for, in or out of the collection.
        return SendAsync<List<ShokoAiringSeason>>("/api/v3/AiringSchedule/Season?inCollection=true", null, null, cancellationToken);
    }

    public Task<List<ShokoSeasonAnime>> GetSeasonAsync(int year, string season, CancellationToken cancellationToken)
    {
        var path = $"/api/v3/AiringSchedule/Season/{year.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{Uri.EscapeDataString(season)}?inCollection=true&includeUnresolved=true&includeEstimates=true";
        return SendAsync<List<ShokoSeasonAnime>>(path, null, null, cancellationToken);
    }

    public Task<List<ShokoEpisodeAiring>> GetAiringsAsync(DateTimeOffset from, DateTimeOffset to, bool includeDateOnly, CancellationToken cancellationToken)
    {
        var path = "/api/v3/AiringSchedule/Airing"
            + "?from=" + Uri.EscapeDataString(from.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture))
            + "&to=" + Uri.EscapeDataString(to.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture))
            + "&inCollection=true"
            + "&includeUnresolved=true"
            + "&includeEstimates=true"
            + "&includeDateOnly=" + (includeDateOnly ? "true" : "false")
            // Ask Shoko to attach series info, poster and episode title to each airing so entries
            // outside the library still have a title, artwork and episode name in the schedule.
            + "&include=Series,Poster,EpisodeTitle"
            // Regular episodes only: without this Shoko also lists creditless OP/ED ("Credits") airings.
            + "&type=Episode";

        return SendAsync<List<ShokoEpisodeAiring>>(path, null, null, cancellationToken);
    }

    public Task<List<ShokoSeriesRelation>> GetRelationsAsync(int shokoSeriesId, CancellationToken cancellationToken)
    {
        var path = $"/api/v3/Series/{shokoSeriesId.ToString(System.Globalization.CultureInfo.InvariantCulture)}/Relations";
        return SendAsync<List<ShokoSeriesRelation>>(path, null, null, cancellationToken);
    }

    /// <summary>
    /// Fetches image bytes from Shoko for the image proxy. Returns null when the image is missing
    /// or too large.
    /// </summary>
    public async Task<ShokoImagePayload?> GetImageAsync(Guid imageUid, CancellationToken cancellationToken)
    {
        var settings = GetSettings();
        var url = settings.BaseUrl.TrimEnd('/') + "/api/v3/Image/" + imageUid.ToString("D");
        using var request = CreateRequest(url, settings.ApiKey);
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*", 0.5));

        try
        {
            using var timeoutCts = CreateTimeoutToken(settings.TimeoutSeconds, cancellationToken);
            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            if (response.Content.Headers.ContentLength is > MaxImageBytes)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeoutCts.Token).ConfigureAwait(false);
            if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
            {
                return null;
            }

            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (string.IsNullOrWhiteSpace(contentType) || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                contentType = "image/jpeg";
            }

            return new ShokoImagePayload(bytes, contentType);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ShokoApiException("Timed out fetching an image from Shoko Server.");
        }
        catch (HttpRequestException ex)
        {
            throw new ShokoApiException("Unable to reach Shoko Server: " + ex.Message, ex);
        }
    }

    private ShokoOptions GetSettings()
    {
        return _config.GetConfiguration().Shoko ?? new ShokoOptions();
    }

    private async Task<T> SendAsync<T>(string pathAndQuery, string? baseUrlOverride, string? apiKeyOverride, CancellationToken cancellationToken)
    {
        var settings = GetSettings();
        var baseUrl = (baseUrlOverride ?? settings.BaseUrl ?? string.Empty).Trim().TrimEnd('/');
        var apiKey = (apiKeyOverride ?? settings.ApiKey ?? string.Empty).Trim();

        if (baseUrl.Length == 0)
        {
            throw new ShokoApiException("Shoko server URL is not configured.");
        }

        if (apiKey.Length == 0)
        {
            throw new ShokoApiException("Shoko API key is not configured.");
        }

        using var request = CreateRequest(baseUrl + pathAndQuery, apiKey);

        try
        {
            using var timeoutCts = CreateTimeoutToken(settings.TimeoutSeconds, cancellationToken);
            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var route = pathAndQuery.Split('?')[0];
                throw new ShokoApiException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => $"Shoko Server rejected the API key (HTTP {(int)response.StatusCode}). Check the key in Shoko under Settings -> API Keys.",
                    HttpStatusCode.NotFound => $"Shoko Server does not provide {route} (HTTP 404). Is this Shoko Server 6 or newer with the airing schedule API available?",
                    _ => $"Shoko Server returned HTTP {(int)response.StatusCode} for {route}."
                });
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeoutCts.Token).ConfigureAwait(false);
            return result ?? throw new ShokoApiException("Shoko Server returned an empty response.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ShokoApiException("Timed out contacting Shoko Server.");
        }
        catch (HttpRequestException ex)
        {
            throw new ShokoApiException("Unable to reach Shoko Server: " + ex.Message, ex);
        }
        catch (JsonException ex)
        {
            throw new ShokoApiException("Shoko Server returned an unexpected response format.", ex);
        }
    }

    private static HttpRequestMessage CreateRequest(string url, string apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("apikey", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static CancellationTokenSource CreateTimeoutToken(int timeoutSeconds, CancellationToken cancellationToken)
    {
        var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 120)));
        return timeoutCts;
    }
}
