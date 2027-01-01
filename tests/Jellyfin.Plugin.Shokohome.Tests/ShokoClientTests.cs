using System.Net;
using System.Net.Http.Headers;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.Shoko;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class ShokoClientTests
{
    private static ShokoClient CreateClient(FakeHandler handler, out FakeConfigProvider config, string baseUrl = "http://shoko:8111", string apiKey = "test-key")
    {
        config = new FakeConfigProvider { Config = Fixtures.ShokoConfiguredConfig(baseUrl, apiKey) };
        return new ShokoClient(new HttpClient(handler), config, NullLogger<ShokoClient>.Instance);
    }

    [Fact]
    public async Task GetSeasons_UsesExpectedRoute_WithApiKeyHeader()
    {
        var handler = FakeHandler.Json(Fixtures.SeasonsJson);
        var client = CreateClient(handler, out _);

        var seasons = await client.GetSeasonsAsync(CancellationToken.None);

        Assert.Equal("http://shoko:8111/api/v3/AiringSchedule/Season?inCollection=true", handler.RequestUris[0]);
        Assert.Equal("test-key", handler.LastApiKey);
        Assert.Equal(3, seasons.Count);
        var current = Assert.Single(seasons, s => s.IsCurrent);
        Assert.Equal(2026, current.Year);
        Assert.Equal("Spring", current.AnimeSeason);
        Assert.Equal(54, current.Count);
        Assert.True(current.Poster?.Available);
        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), current.Poster?.UID);
    }

    [Fact]
    public async Task GetSeason_ParsesChart_WithReliableAndDateOnlyAiring()
    {
        var handler = FakeHandler.Json(Fixtures.SeasonChartJson);
        var client = CreateClient(handler, out _);

        var chart = await client.GetSeasonAsync(2026, "Spring", CancellationToken.None);

        Assert.Equal("http://shoko:8111/api/v3/AiringSchedule/Season/2026/Spring?inCollection=true&includeUnresolved=true&includeEstimates=true", handler.RequestUris[0]);
        Assert.Equal(2, chart.Count);

        var first = chart[0];
        Assert.Equal(17000, first.ID);
        Assert.Equal(42, first.ShokoID);
        Assert.Equal("TV", first.Type);
        Assert.Equal("Example Anime", first.Title);
        Assert.Equal("A synopsis.", first.Overview);
        Assert.Equal(12, first.EpisodeCount);
        Assert.Equal("Studio Example", first.Studios[0].Name);
        Assert.Equal(new[] { "Action", "Fantasy" }, first.Tags.Select(t => t.Name).ToArray());
        Assert.Equal("Upcoming", first.AiringStatus);
        Assert.Equal(2025, first.StartSeason?.Year);
        Assert.Equal("Spring", first.StartSeason?.AnimeSeason);
        Assert.NotNull(first.NextAiring);
        Assert.False(first.NextAiring!.IsDateOnly);
        Assert.Equal(new DateTimeOffset(2026, 4, 12, 15, 30, 0, TimeSpan.Zero), first.NextAiring.AiredAt);
        Assert.Equal(5, first.NextAiring.Number);
        Assert.Equal("Example Title", first.NextAiring.EpisodeTitle);
        Assert.Equal(42, first.NextAiring.IDs.ShokoSeries);
        Assert.Equal(17000, first.NextAiring.IDs.AnidbAnime);

        var second = chart[1];
        Assert.Null(second.ShokoID);
        Assert.True(second.NextAiring!.IsDateOnly);
        Assert.Null(second.NextAiring.AiredAt);
        Assert.Equal(new DateOnly(2026, 4, 20), second.NextAiring.AirDate);
        Assert.False(second.NextAiring.IsResolved);
    }

    [Fact]
    public async Task GetAirings_ConvertsWindowToUtc_AndEncodesParameters()
    {
        var handler = FakeHandler.Json(Fixtures.AiringsJson);
        var client = CreateClient(handler, out _);
        var from = new DateTimeOffset(2026, 4, 10, 0, 0, 0, TimeSpan.FromHours(2));
        var to = new DateTimeOffset(2026, 4, 17, 0, 0, 0, TimeSpan.FromHours(2));

        var airings = await client.GetAiringsAsync(from, to, includeDateOnly: true, CancellationToken.None);

        var uri = handler.RequestUris[0];
        Assert.StartsWith("http://shoko:8111/api/v3/AiringSchedule/Airing?", uri);
        Assert.Contains("from=2026-04-09T22%3A00%3A00Z", uri);
        Assert.Contains("to=2026-04-16T22%3A00%3A00Z", uri);
        Assert.Contains("includeDateOnly=true", uri);
        Assert.Contains("inCollection=true", uri);
        Assert.Contains("include=Series,Poster,EpisodeTitle", uri);
        Assert.Contains("type=Episode", uri);
        Assert.Single(airings);
        var airing = airings[0];
        Assert.Equal(5, airing.Number);
        Assert.True(airing.IsDelayed);
        Assert.Equal("Example Provider", airing.Source?.Name);
        Assert.Equal("Example Channel", airing.Channel?.Name);
        Assert.Equal("Example Anime", airing.Series?.Title);
        Assert.Equal(42, airing.IDs.ShokoSeries);
        Assert.NotNull(airing.Poster);
        Assert.Equal(Guid.Parse("88888888-8888-8888-8888-888888888888"), airing.Poster!.UID);
    }

    [Fact]
    public async Task GetAirings_DateOnlyFlagFalse_IsSent()
    {
        var handler = FakeHandler.Json("[]");
        var client = CreateClient(handler, out _);

        await client.GetAiringsAsync(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), includeDateOnly: false, CancellationToken.None);

        Assert.Contains("includeDateOnly=false", handler.RequestUris[0]);
    }

    [Fact]
    public async Task GetRelations_UsesSeriesRelationsRoute_AndParsesTypes()
    {
        var handler = FakeHandler.Json(Fixtures.RelationsJson);
        var client = CreateClient(handler, out _);

        var relations = await client.GetRelationsAsync(42, CancellationToken.None);

        Assert.Equal("http://shoko:8111/api/v3/Series/42/Relations", handler.RequestUris[0]);
        Assert.Equal(2, relations.Count);
        Assert.Equal("Prequel", relations[0].Type);
        Assert.Equal(41, relations[0].RelatedIDs.Shoko);
        Assert.Equal(16000, relations[0].RelatedIDs.AniDB);
        Assert.Equal("Sequel", relations[1].Type);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "API key")]
    [InlineData(HttpStatusCode.Forbidden, "API key")]
    [InlineData(HttpStatusCode.NotFound, "Shoko Server 6")]
    [InlineData(HttpStatusCode.InternalServerError, "HTTP 500")]
    public async Task NonSuccessStatus_ThrowsActionableShokoApiException(HttpStatusCode status, string expectedFragment)
    {
        var client = CreateClient(FakeHandler.Status(status), out _);

        var ex = await Assert.ThrowsAsync<ShokoApiException>(() => client.GetSeasonsAsync(CancellationToken.None));

        Assert.Contains(expectedFragment, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InvalidJson_ThrowsShokoApiException()
    {
        var client = CreateClient(FakeHandler.Json("<html>not json</html>"), out _);

        var ex = await Assert.ThrowsAsync<ShokoApiException>(() => client.GetSeasonsAsync(CancellationToken.None));

        Assert.Contains("unexpected response", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task JsonNull_ThrowsShokoApiException()
    {
        var client = CreateClient(FakeHandler.Json("null"), out _);

        await Assert.ThrowsAsync<ShokoApiException>(() => client.GetSeasonsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task MissingBaseUrl_ThrowsConfigurationError()
    {
        var handler = FakeHandler.Json("[]");
        var client = CreateClient(handler, out _, baseUrl: "  ");

        var ex = await Assert.ThrowsAsync<ShokoApiException>(() => client.GetSeasonsAsync(CancellationToken.None));

        Assert.Contains("URL is not configured", ex.Message);
        Assert.Empty(handler.RequestUris);
    }

    [Fact]
    public async Task MissingApiKey_ThrowsConfigurationError()
    {
        var handler = FakeHandler.Json("[]");
        var client = CreateClient(handler, out _, apiKey: "  ");

        var ex = await Assert.ThrowsAsync<ShokoApiException>(() => client.GetSeasonsAsync(CancellationToken.None));

        Assert.Contains("API key is not configured", ex.Message);
        Assert.Empty(handler.RequestUris);
    }

    [Fact]
    public async Task Timeout_ThrowsTimedOutException()
    {
        var handler = new FakeHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = CreateClient(handler, out var config);
        config.Config.Shoko.TimeoutSeconds = 1;

        var ex = await Assert.ThrowsAsync<ShokoApiException>(() => client.GetSeasonsAsync(CancellationToken.None));

        Assert.Contains("Timed out", ex.Message);
    }

    [Fact]
    public async Task TestConnection_Succeeds_WithExplicitCredentials()
    {
        var handler = FakeHandler.Json(Fixtures.SeasonsJson);
        var client = CreateClient(handler, out _);

        await client.TestConnectionAsync("http://other-shoko:8111/", "other-key", CancellationToken.None);

        Assert.Equal("http://other-shoko:8111/api/v3/AiringSchedule/Season?inCollection=true", handler.RequestUris[0]);
        Assert.Equal("other-key", handler.LastApiKey);
    }

    [Fact]
    public async Task GetImage_ReturnsBytesAndContentType()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var handler = new FakeHandler((_, _) =>
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        var client = CreateClient(handler, out _);
        var uid = Guid.Parse("99999999-9999-9999-9999-999999999999");

        var payload = await client.GetImageAsync(uid, CancellationToken.None);

        Assert.Equal("http://shoko:8111/api/v3/Image/99999999-9999-9999-9999-999999999999", handler.RequestUris[0]);
        Assert.NotNull(payload);
        Assert.Equal(bytes, payload!.Bytes);
        Assert.Equal("image/png", payload.ContentType);
    }

    [Fact]
    public async Task GetImage_NotFound_ReturnsNull()
    {
        var client = CreateClient(FakeHandler.Status(HttpStatusCode.NotFound), out _);

        var payload = await client.GetImageAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(payload);
    }
}
