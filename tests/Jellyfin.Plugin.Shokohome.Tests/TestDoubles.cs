using System.Net;
using System.Text;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Tests;

internal sealed class FakeTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 4, 10, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}

internal sealed class FakeConfigProvider : IPluginConfigurationProvider
{
    public PluginConfiguration Config { get; set; } = new PluginConfiguration();

    public int SaveCount { get; private set; }

    public PluginConfiguration GetConfiguration() => Config;

    public void Save(PluginConfiguration configuration)
    {
        Config = configuration;
        SaveCount++;
    }
}

internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

    public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        _handler = handler;
    }

    public List<string> RequestUris { get; } = new();

    public string? LastApiKey { get; private set; }

    public static FakeHandler Json(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        }));
    }

    public static FakeHandler Status(HttpStatusCode status)
    {
        return new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)));
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestUris.Add(request.RequestUri?.AbsoluteUri ?? string.Empty);
        if (request.Headers.TryGetValues("apikey", out var values))
        {
            LastApiKey = values.FirstOrDefault();
        }

        return _handler(request, cancellationToken);
    }
}

internal sealed class FakeSectionProvider : ISectionProvider
{
    public FakeSectionProvider(
        string id,
        bool enabledByDefault = true,
        string defaultTitle = "Default",
        string defaultDisplayMode = DisplayModes.Landscape,
        int defaultLimit = 12,
        IReadOnlyList<SectionOptionDefinition>? options = null,
        SectionAvailability? availability = null)
    {
        Id = id;
        EnabledByDefault = enabledByDefault;
        DefaultTitle = defaultTitle;
        DefaultDisplayMode = defaultDisplayMode;
        DefaultLimit = defaultLimit;
        Options = options ?? Array.Empty<SectionOptionDefinition>();
        Availability = availability ?? SectionAvailability.Ok;
    }

    public string Id { get; }

    public string DefaultTitle { get; }

    public string Description => "Test provider " + Id;

    public string DefaultDisplayMode { get; }

    public int DefaultLimit { get; }

    public bool EnabledByDefault { get; }

    public IReadOnlyList<SectionOptionDefinition> Options { get; }

    public SectionAvailability Availability { get; set; }

    public Task<SectionAvailability> GetAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(Availability);

    public Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        return Task.FromResult(SectionResult.Ok(Id, request.Title, request.DisplayMode, Array.Empty<HomeCard>()));
    }
}

internal static class Fixtures
{
    public const string SeasonsJson = """
        [
          {"Year":2026,"AnimeSeason":"Spring","Count":54,"IsCurrent":true,"Poster":{"UID":"11111111-1111-1111-1111-111111111111","ContentType":"image/jpeg","Available":true,"Disabled":false}},
          {"Year":2026,"AnimeSeason":"Winter","Count":60,"IsCurrent":false},
          {"Year":2025,"AnimeSeason":"Fall","Count":58,"IsCurrent":false}
        ]
        """;

    public const string SeasonChartJson = """
        [
          {
            "ID":17000,"ShokoID":42,"Type":"TV","Title":"Example Anime",
            "Poster":{"UID":"22222222-2222-2222-2222-222222222222","ContentType":"image/jpeg","Available":true,"Disabled":false},
            "Overview":"A synopsis.","EpisodeCount":12,"Restricted":false,
            "Studios":[{"Name":"Studio Example"}],
            "Tags":[{"Name":"Action"},{"Name":"Fantasy"}],
            "VideoCount":8,
            "StartSeason":{"Year":2025,"AnimeSeason":"Spring"},
            "IsStartSeasonOverridden":false,
            "AiringStatus":"Upcoming",
            "NextAiring":{
              "ID":"33333333-3333-3333-3333-333333333333","IsDateOnly":false,
              "AirDate":"2026-04-12","AiredAt":"2026-04-12T15:30:00Z","OriginalAiredAt":"2026-04-12T15:00:00Z","EndsAt":"2026-04-12T16:00:00Z",
              "IsDelayed":false,"IsEstimated":false,
              "IDs":{"ShokoEpisode":100,"AnidbEpisode":200,"ShokoSeries":42,"AnidbAnime":17000},
              "IsResolved":true,"Type":"Episode","Number":5,"EpisodeTitle":"Example Title"
            },
            "OtherAirings":[]
          },
          {
            "ID":17001,"ShokoID":null,"Type":"Movie","Title":"External Movie",
            "Overview":null,"EpisodeCount":1,"Restricted":false,"Studios":[],"Tags":[],"VideoCount":0,
            "StartSeason":{"Year":2026,"AnimeSeason":"Spring"},
            "IsStartSeasonOverridden":false,"AiringStatus":"Unknown",
            "NextAiring":{
              "ID":"44444444-4444-4444-4444-444444444444","IsDateOnly":true,"AirDate":"2026-04-20",
              "AiredAt":null,"IDs":{"AnidbAnime":17001},"IsResolved":false,"Type":"Episode","Number":1
            },
            "OtherAirings":[]
          }
        ]
        """;

    public const string AiringsJson = """
        [
          {
            "ID":"55555555-5555-5555-5555-555555555555","IsDateOnly":false,
            "AirDate":"2026-04-12","AiredAt":"2026-04-12T15:30:00Z","EndsAt":"2026-04-12T16:00:00Z",
            "IsDelayed":true,"IsEstimated":false,
            "Source":{"ID":"66666666-6666-6666-6666-666666666666","Name":"Example Provider"},
            "Channel":{"ID":"77777777-7777-7777-7777-777777777777","Name":"Example Channel","CountryCode":"JP"},
            "IDs":{"ShokoEpisode":100,"AnidbEpisode":200,"ShokoSeries":42,"AnidbAnime":17000},
            "IsResolved":true,"Type":"Episode","Number":5,"EpisodeTitle":"Example Title",
            "Series":{"ShokoID":42,"AnidbID":17000,"Title":"Example Anime"},
            "Poster":{"UID":"88888888-8888-8888-8888-888888888888","ContentType":"image/jpeg","Available":true,"Disabled":false}
          }
        ]
        """;

    public const string RelationsJson = """
        [
          {"IDs":{"Shoko":42,"AniDB":17000},"RelatedIDs":{"Shoko":41,"AniDB":16000},"Type":"Prequel","Source":"AniDB","Verified":true},
          {"IDs":{"Shoko":42,"AniDB":17000},"RelatedIDs":{"Shoko":43,"AniDB":18000},"Type":"Sequel","Source":"AniDB","Verified":false}
        ]
        """;

    public static PluginConfiguration ShokoConfiguredConfig(string baseUrl = "http://shoko:8111", string apiKey = "test-key")
    {
        return new PluginConfiguration
        {
            Shoko = new ShokoOptions
            {
                Enabled = true,
                BaseUrl = baseUrl,
                ApiKey = apiKey,
                TimeoutSeconds = 10,
                AiringHorizonDays = 14
            }
        };
    }
}
