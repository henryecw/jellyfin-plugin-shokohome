using Jellyfin.Plugin.Shokohome.Caching;
using Jellyfin.Plugin.Shokohome.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.Shoko;

public sealed record ShokoTestResult(bool Ok, string Message);

/// <summary>
/// Cached, coalesced access to Shoko metadata for the airing features. Every method returns null
/// when Shoko is not configured, unavailable, or the request failed, so callers can degrade
/// gracefully. Only shared data is cached here.
/// </summary>
public sealed class ShokoMetadataService
{
    public const string CachePrefix = "shoko:";

    private readonly ShokoClient _client;
    private readonly AppCache _cache;
    private readonly ShokoConnectionState _state;
    private readonly IPluginConfigurationProvider _config;
    private readonly TimeProvider _time;
    private readonly ILogger<ShokoMetadataService> _logger;

    public ShokoMetadataService(
        ShokoClient client,
        AppCache cache,
        ShokoConnectionState state,
        IPluginConfigurationProvider config,
        ILogger<ShokoMetadataService> logger,
        TimeProvider? timeProvider = null)
    {
        _client = client;
        _cache = cache;
        _state = state;
        _config = config;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
    }

    public bool IsConfigured(PluginConfiguration? config = null)
    {
        var shoko = (config ?? _config.GetConfiguration()).Shoko ?? new ShokoOptions();
        return shoko.Enabled && !string.IsNullOrWhiteSpace(shoko.BaseUrl) && !string.IsNullOrWhiteSpace(shoko.ApiKey);
    }

    public ShokoConnectionSnapshot GetStatus() => _state.GetSnapshot();

    /// <summary>
    /// Tests the supplied (or stored) Shoko settings and updates the connection state.
    /// </summary>
    public async Task<ShokoTestResult> TestConnectionAsync(string? baseUrl, string? apiKey, CancellationToken cancellationToken)
    {
        var shoko = _config.GetConfiguration().Shoko ?? new ShokoOptions();
        var url = string.IsNullOrWhiteSpace(baseUrl) ? shoko.BaseUrl : baseUrl!.Trim();
        var key = string.IsNullOrWhiteSpace(apiKey) ? shoko.ApiKey : apiKey!.Trim();

        if (string.IsNullOrWhiteSpace(url))
        {
            return new ShokoTestResult(false, "Enter the Shoko server URL first (for example http://shoko:8111).");
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            return new ShokoTestResult(false, "Enter a Shoko API key (Shoko Web UI: Settings -> API Keys).");
        }

        try
        {
            await _client.TestConnectionAsync(url, key, cancellationToken).ConfigureAwait(false);
            _state.ReportSuccess();
            return new ShokoTestResult(true, "Connected to Shoko Server. The airing schedule API is available.");
        }
        catch (ShokoApiException ex)
        {
            _state.ReportFailure(ex.Message);
            return new ShokoTestResult(false, ex.Message);
        }
    }

    public async Task<IReadOnlyList<ShokoAiringSeason>?> GetSeasonsAsync(CancellationToken cancellationToken)
    {
        return await CachedAsync(
            CachePrefix + "seasons",
            cache => (TimeSpan.FromMinutes(cache.SeasonalTtlMinutes), TimeSpan.FromMinutes(cache.StaleMinutes)),
            async token => (IReadOnlyList<ShokoAiringSeason>?)await _client.GetSeasonsAsync(token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ShokoSeason?> GetCurrentSeasonAsync(CancellationToken cancellationToken)
    {
        var seasons = await GetSeasonsAsync(cancellationToken).ConfigureAwait(false);
        if (seasons is { Count: > 0 })
        {
            foreach (var season in seasons)
            {
                if (season.IsCurrent && ShokoSeason.IsValid(season.AnimeSeason))
                {
                    return new ShokoSeason(season.Year, ShokoSeason.Normalize(season.AnimeSeason));
                }
            }
        }

        var fallback = ShokoSeason.FromDate(_time.GetUtcNow());
        return seasons is null ? fallback : fallback;
    }

    public async Task<ShokoSeason> GetNextSeasonAsync(CancellationToken cancellationToken)
    {
        var current = await GetCurrentSeasonAsync(cancellationToken).ConfigureAwait(false) ?? ShokoSeason.FromDate(_time.GetUtcNow());
        var next = ShokoSeason.Next(current);
        var seasons = await GetSeasonsAsync(cancellationToken).ConfigureAwait(false);
        if (seasons is not null)
        {
            foreach (var season in seasons)
            {
                if (season.Year == next.Year && string.Equals(season.AnimeSeason, next.Season, StringComparison.OrdinalIgnoreCase))
                {
                    return next;
                }
            }
        }

        return next;
    }

    public async Task<IReadOnlyList<ShokoSeasonAnime>?> GetSeasonAsync(ShokoSeason season, CancellationToken cancellationToken)
    {
        var normalized = ShokoSeason.Normalize(season.Season);
        var key = $"{CachePrefix}season:{season.Year}:{normalized}";
        return await CachedAsync(
            key,
            cache => (TimeSpan.FromMinutes(cache.SeasonalTtlMinutes), TimeSpan.FromMinutes(cache.StaleMinutes)),
            async token => (IReadOnlyList<ShokoSeasonAnime>?)await _client.GetSeasonAsync(season.Year, normalized, token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ShokoSeriesRelation>?> GetRelationsAsync(int shokoSeriesId, CancellationToken cancellationToken)
    {
        var key = $"{CachePrefix}relations:{shokoSeriesId}";
        return await CachedAsync(
            key,
            cache => (TimeSpan.FromMinutes(cache.RelationsTtlMinutes), TimeSpan.FromMinutes(cache.StaleMinutes)),
            async token => (IReadOnlyList<ShokoSeriesRelation>?)await _client.GetRelationsAsync(shokoSeriesId, token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Airings in the configured upcoming window (today 00:00 UTC + horizon days).
    /// </summary>
    public async Task<IReadOnlyList<ShokoEpisodeAiring>?> GetUpcomingAiringsAsync(CancellationToken cancellationToken)
    {
        var horizon = Math.Clamp((_config.GetConfiguration().Shoko ?? new ShokoOptions()).AiringHorizonDays, 1, 60);
        var now = _time.GetUtcNow().UtcDateTime;
        var from = new DateTimeOffset(now.Date, TimeSpan.Zero);
        var to = from.AddDays(horizon);
        var key = $"{CachePrefix}airings:upcoming:{horizon}:{from:yyyyMMdd}";

        return await CachedAsync(
            key,
            cache => (TimeSpan.FromMinutes(cache.AiringTtlMinutes), TimeSpan.FromMinutes(cache.StaleMinutes)),
            async token => (IReadOnlyList<ShokoEpisodeAiring>?)await _client.GetAiringsAsync(from, to, includeDateOnly: true, token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Airings in an arbitrary window (schedule page). Windows are limited to 62 days.
    /// </summary>
    public async Task<IReadOnlyList<ShokoEpisodeAiring>?> GetAiringsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (to <= from || (to - from) > TimeSpan.FromDays(62))
        {
            return null;
        }

        var fromUtc = from.ToUniversalTime();
        var toUtc = to.ToUniversalTime();
        var key = $"{CachePrefix}airings:range:{fromUtc:yyyyMMddHH}:{toUtc:yyyyMMddHH}";

        return await CachedAsync(
            key,
            cache => (TimeSpan.FromMinutes(cache.AiringTtlMinutes), TimeSpan.FromMinutes(cache.StaleMinutes)),
            async token => (IReadOnlyList<ShokoEpisodeAiring>?)await _client.GetAiringsAsync(fromUtc, toUtc, includeDateOnly: true, token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ShokoImagePayload?> GetImageAsync(Guid imageUid, CancellationToken cancellationToken)
    {
        if (!IsConfigured() || !_state.ShouldAttempt())
        {
            return null;
        }

        try
        {
            var payload = await _client.GetImageAsync(imageUid, cancellationToken).ConfigureAwait(false);
            if (payload is not null)
            {
                _state.ReportSuccess();
            }

            return payload;
        }
        catch (ShokoApiException ex)
        {
            _state.ReportFailure(ex.Message);
            _logger.LogDebug("Shoko image fetch failed: {Message}", ex.Message);
            return null;
        }
    }

    public void InvalidateCaches()
    {
        _cache.RemoveByPrefix(CachePrefix);
    }

    public void ResetConnection()
    {
        _state.Reset();
    }

    private async Task<T?> CachedAsync<T>(
        string key,
        Func<CacheOptions, (TimeSpan Ttl, TimeSpan Stale)> ttlSelector,
        Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken)
        where T : class
    {
        var config = _config.GetConfiguration();
        if (!IsConfigured(config))
        {
            return null;
        }

        var (ttl, stale) = ttlSelector(config.Cache ?? new CacheOptions());

        try
        {
            return await _cache.GetOrCreateAsync(
                key,
                async token =>
                {
                    if (!_state.ShouldAttempt())
                    {
                        return null;
                    }

                    try
                    {
                        var value = await factory(token).ConfigureAwait(false);
                        _state.ReportSuccess();
                        return value;
                    }
                    catch (ShokoApiException ex)
                    {
                        _state.ReportFailure(ex.Message);
                        _logger.LogWarning("Shoko request failed: {Message}", ex.Message);
                        return null;
                    }
                },
                ttl,
                stale,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected failure while loading cached Shoko data {Key}.", key);
            _state.ReportFailure("Unexpected Shoko integration error.");
            return null;
        }
    }
}
