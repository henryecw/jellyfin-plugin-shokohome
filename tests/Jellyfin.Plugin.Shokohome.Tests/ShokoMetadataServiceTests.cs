using Jellyfin.Plugin.Shokohome.Caching;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.Shoko;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class ShokoMetadataServiceTests
{
    private sealed class Harness
    {
        public required FakeHandler Handler { get; init; }

        public required FakeConfigProvider Config { get; init; }

        public required FakeTimeProvider Time { get; init; }

        public required ShokoConnectionState State { get; init; }

        public required AppCache Cache { get; init; }

        public required ShokoMetadataService Service { get; init; }
    }

    private static Harness Create(FakeHandler handler, PluginConfiguration? config = null, DateTimeOffset? now = null)
    {
        var time = new FakeTimeProvider();
        if (now.HasValue)
        {
            time.Now = now.Value;
        }

        var configProvider = new FakeConfigProvider { Config = config ?? Fixtures.ShokoConfiguredConfig() };
        var cache = new AppCache(time);
        var state = new ShokoConnectionState(time);
        var client = new ShokoClient(new HttpClient(handler), configProvider, NullLogger<ShokoClient>.Instance);
        var service = new ShokoMetadataService(client, cache, state, configProvider, NullLogger<ShokoMetadataService>.Instance, time);
        return new Harness { Handler = handler, Config = configProvider, Time = time, State = state, Cache = cache, Service = service };
    }

    [Fact]
    public void IsConfigured_RequiresEnabledUrlAndKey()
    {
        var h = Create(FakeHandler.Json("[]"));

        Assert.True(h.Service.IsConfigured());
        Assert.False(h.Service.IsConfigured(new PluginConfiguration { Shoko = new ShokoOptions { Enabled = false, BaseUrl = "http://x", ApiKey = "k" } }));
        Assert.False(h.Service.IsConfigured(new PluginConfiguration { Shoko = new ShokoOptions { Enabled = true, BaseUrl = "", ApiKey = "k" } }));
        Assert.False(h.Service.IsConfigured(new PluginConfiguration { Shoko = new ShokoOptions { Enabled = true, BaseUrl = "http://x", ApiKey = "" } }));
    }

    [Fact]
    public async Task NotConfigured_ReturnsNull_WithoutCallingShoko()
    {
        var h = Create(FakeHandler.Json(Fixtures.SeasonsJson), new PluginConfiguration());

        var seasons = await h.Service.GetSeasonsAsync(CancellationToken.None);
        var chart = await h.Service.GetSeasonAsync(new ShokoSeason(2026, "Spring"), CancellationToken.None);
        var airings = await h.Service.GetUpcomingAiringsAsync(CancellationToken.None);

        Assert.Null(seasons);
        Assert.Null(chart);
        Assert.Null(airings);
        Assert.Empty(h.Handler.RequestUris);
    }

    [Fact]
    public async Task GetSeasons_IsCached_AndReportsAvailable()
    {
        var h = Create(FakeHandler.Json(Fixtures.SeasonsJson));

        var first = await h.Service.GetSeasonsAsync(CancellationToken.None);
        var second = await h.Service.GetSeasonsAsync(CancellationToken.None);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Single(h.Handler.RequestUris);
        Assert.True(h.State.IsAvailable);
        Assert.Null(h.State.LastError);
    }

    [Fact]
    public async Task GetCurrentSeason_UsesIsCurrentFromShoko_NotTheCalendar()
    {
        // Calendar date is January (winter) but Shoko says Spring 2026 is current.
        var h = Create(FakeHandler.Json(Fixtures.SeasonsJson), now: new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero));

        var current = await h.Service.GetCurrentSeasonAsync(CancellationToken.None);

        Assert.Equal(new ShokoSeason(2026, "Spring"), current);
    }

    [Fact]
    public async Task GetCurrentSeason_WithoutCurrentFlag_FallsBackToCalendar()
    {
        var json = """[{"Year":2025,"AnimeSeason":"Fall","Count":10,"IsCurrent":false}]""";
        var h = Create(FakeHandler.Json(json), now: new DateTimeOffset(2026, 4, 10, 0, 0, 0, TimeSpan.Zero));

        var current = await h.Service.GetCurrentSeasonAsync(CancellationToken.None);

        Assert.Equal(new ShokoSeason(2026, "Spring"), current);
    }

    [Fact]
    public async Task GetCurrentSeason_WhenShokoIsDown_FallsBackToCalendar()
    {
        var h = Create(FakeHandler.Status(System.Net.HttpStatusCode.ServiceUnavailable), now: new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero));

        var current = await h.Service.GetCurrentSeasonAsync(CancellationToken.None);

        Assert.Equal(new ShokoSeason(2026, "Fall"), current);
    }

    [Fact]
    public async Task GetSeason_RequestsChartAndCachesPerSeason()
    {
        var h = Create(FakeHandler.Json(Fixtures.SeasonChartJson));

        var spring = await h.Service.GetSeasonAsync(new ShokoSeason(2026, "spring"), CancellationToken.None);
        var again = await h.Service.GetSeasonAsync(new ShokoSeason(2026, "Spring"), CancellationToken.None);
        var winter = await h.Service.GetSeasonAsync(new ShokoSeason(2026, "Winter"), CancellationToken.None);

        Assert.NotNull(spring);
        Assert.Same(spring, again);
        Assert.NotNull(winter);
        Assert.Equal(2, h.Handler.RequestUris.Count);
        Assert.Contains("/Season/2026/Spring?", h.Handler.RequestUris[0]);
        Assert.Contains("/Season/2026/Winter?", h.Handler.RequestUris[1]);
    }

    [Fact]
    public async Task Failure_ReturnsNull_RecordsError_AndBacksOff()
    {
        var h = Create(FakeHandler.Status(System.Net.HttpStatusCode.InternalServerError));

        var first = await h.Service.GetSeasonsAsync(CancellationToken.None);
        var second = await h.Service.GetSeasonsAsync(CancellationToken.None);

        Assert.Null(first);
        Assert.Null(second);
        Assert.Single(h.Handler.RequestUris); // second call was short-circuited by backoff
        Assert.False(h.State.IsAvailable);
        Assert.False(string.IsNullOrEmpty(h.State.LastError));
        Assert.Equal(1, h.State.ConsecutiveFailures);

        h.Time.Advance(ShokoConnectionState.Backoff(1) + TimeSpan.FromSeconds(1));
        await h.Service.GetSeasonsAsync(CancellationToken.None);

        Assert.Equal(2, h.Handler.RequestUris.Count); // retried after backoff
        Assert.Equal(2, h.State.ConsecutiveFailures);
    }

    [Fact]
    public async Task Failure_DoesNotCacheNull_AndRecoversAfterBackoff()
    {
        var fail = true;
        var handler = new FakeHandler((req, ct) =>
        {
            if (fail)
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(Fixtures.SeasonsJson, System.Text.Encoding.UTF8, "application/json")
            });
        });
        var h = Create(handler);

        Assert.Null(await h.Service.GetSeasonsAsync(CancellationToken.None));
        fail = false;
        h.Time.Advance(TimeSpan.FromSeconds(31));
        var recovered = await h.Service.GetSeasonsAsync(CancellationToken.None);

        Assert.NotNull(recovered);
        Assert.Equal(3, recovered!.Count);
        Assert.True(h.State.IsAvailable);
        Assert.Equal(0, h.State.ConsecutiveFailures);
    }

    [Fact]
    public async Task GetUpcomingAirings_UsesConfiguredHorizon_FromStartOfUtcDay()
    {
        var config = Fixtures.ShokoConfiguredConfig();
        config.Shoko.AiringHorizonDays = 7;
        var h = Create(FakeHandler.Json(Fixtures.AiringsJson), config, now: new DateTimeOffset(2026, 4, 10, 12, 30, 0, TimeSpan.Zero));

        var airings = await h.Service.GetUpcomingAiringsAsync(CancellationToken.None);

        Assert.NotNull(airings);
        var uri = h.Handler.RequestUris[0];
        Assert.Contains("from=2026-04-10T00%3A00%3A00Z", uri);
        Assert.Contains("to=2026-04-17T00%3A00%3A00Z", uri);
        Assert.Contains("includeDateOnly=true", uri);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(0, 63)]
    public async Task GetAirings_InvalidWindow_ReturnsNullWithoutRequest(int fromOffsetDays, int toOffsetDays)
    {
        var h = Create(FakeHandler.Json(Fixtures.AiringsJson));
        var from = new DateTimeOffset(2026, 4, 10, 0, 0, 0, TimeSpan.Zero);

        var result = await h.Service.GetAiringsAsync(from.AddDays(fromOffsetDays), from.AddDays(toOffsetDays), CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(h.Handler.RequestUris);
    }

    [Fact]
    public async Task GetAirings_ValidWindow_CallsShokoAndReturnsEntries()
    {
        var h = Create(FakeHandler.Json(Fixtures.AiringsJson));
        var from = new DateTimeOffset(2026, 4, 10, 0, 0, 0, TimeSpan.Zero);

        var result = await h.Service.GetAiringsAsync(from, from.AddDays(7), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Single(result!);
        Assert.Single(h.Handler.RequestUris);
    }

    [Fact]
    public async Task GetRelations_IsCachedPerSeries()
    {
        var h = Create(FakeHandler.Json(Fixtures.RelationsJson));

        var first = await h.Service.GetRelationsAsync(42, CancellationToken.None);
        var second = await h.Service.GetRelationsAsync(42, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Single(h.Handler.RequestUris);
        Assert.Equal("http://shoko:8111/api/v3/Series/42/Relations", h.Handler.RequestUris[0]);
    }

    [Fact]
    public async Task InvalidateCaches_ForcesFreshFetch()
    {
        var h = Create(FakeHandler.Json(Fixtures.SeasonsJson));

        await h.Service.GetSeasonsAsync(CancellationToken.None);
        h.Service.InvalidateCaches();
        await h.Service.GetSeasonsAsync(CancellationToken.None);

        Assert.Equal(2, h.Handler.RequestUris.Count);
    }

    [Fact]
    public async Task TestConnection_Success_UpdatesConnectionState()
    {
        var h = Create(FakeHandler.Json(Fixtures.SeasonsJson));

        var result = await h.Service.TestConnectionAsync(null, null, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Contains("Connected", result.Message);
        Assert.True(h.State.IsAvailable);
    }

    [Fact]
    public async Task TestConnection_ValidationFailure_ReturnsActionableMessage()
    {
        var h = Create(FakeHandler.Json(Fixtures.SeasonsJson), new PluginConfiguration());

        var missingUrl = await h.Service.TestConnectionAsync(null, "key", CancellationToken.None);
        var missingKey = await h.Service.TestConnectionAsync("http://shoko:8111", null, CancellationToken.None);

        Assert.False(missingUrl.Ok);
        Assert.Contains("URL", missingUrl.Message);
        Assert.False(missingKey.Ok);
        Assert.Contains("API key", missingKey.Message);
        Assert.Empty(h.Handler.RequestUris);
    }

    [Fact]
    public async Task TestConnection_ShokoFailure_ReturnsMessageAndMarksUnavailable()
    {
        var h = Create(FakeHandler.Status(System.Net.HttpStatusCode.Unauthorized));

        var result = await h.Service.TestConnectionAsync("http://shoko:8111", "bad-key", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Contains("API key", result.Message);
        Assert.False(h.State.IsAvailable);
    }
}
