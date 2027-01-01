using System.Text.Json;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class AdminMapperTests
{
    private static (HomeLayoutService Layout, SectionRegistry Registry) CreateLayout()
    {
        var alpha = new FakeSectionProvider("alpha", defaultTitle: "Alpha", options: new[] { SectionOption.Bool("flag", "Flag", true) });
        var beta = new FakeSectionProvider("beta", enabledByDefault: false, defaultTitle: "Beta", defaultDisplayMode: DisplayModes.Poster);
        var registry = new SectionRegistry(new ISectionProvider[] { alpha, beta });
        return (new HomeLayoutService(registry), registry);
    }

    [Fact]
    public void ToDto_NeverIncludesTheApiKey()
    {
        var (layout, _) = CreateLayout();
        var config = Fixtures.ShokoConfiguredConfig(apiKey: "super-secret-key");

        var dto = AdminMapper.ToDto(config, layout);

        Assert.Null(dto.Shoko.ApiKey);
        Assert.True(dto.Shoko.HasApiKey);
        Assert.False(dto.Shoko.ClearApiKey);
        var json = JsonSerializer.Serialize(dto, JsonSerializerOptions.Web);
        Assert.DoesNotContain("super-secret-key", json);
    }

    [Fact]
    public void ToDto_NoStoredKey_HasApiKeyFalse()
    {
        var (layout, _) = CreateLayout();
        var config = new PluginConfiguration();

        var dto = AdminMapper.ToDto(config, layout);

        Assert.False(dto.Shoko.HasApiKey);
    }

    [Fact]
    public void ToDto_ExposesEffectiveSectionSettingsWithOptionDefaults()
    {
        var (layout, _) = CreateLayout();
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "beta", Enabled = true, Title = "My Beta" }
            }
        };

        var dto = AdminMapper.ToDto(config, layout);

        Assert.Equal(new[] { "beta", "alpha" }, dto.Sections.Select(s => s.Id).ToArray());
        Assert.Equal("My Beta", dto.Sections[0].Title);
        Assert.Equal(DisplayModes.Poster, dto.Sections[0].DisplayMode);
        Assert.Equal(12, dto.Sections[0].Limit);
        Assert.Equal("flag", dto.Sections[1].Options.Single().Key);
        Assert.Equal("true", dto.Sections[1].Options.Single().Value);
    }

    [Fact]
    public void FromDto_BlankApiKey_KeepsStoredKey()
    {
        var (_, registry) = CreateLayout();
        var existing = Fixtures.ShokoConfiguredConfig(apiKey: "stored-key");
        var dto = AdminMapper.ToDto(existing, new HomeLayoutService(registry));
        dto.Shoko.ApiKey = null;
        dto.Shoko.HasApiKey = false;

        var result = AdminMapper.FromDto(dto, existing, registry);

        Assert.Equal("stored-key", result.Shoko.ApiKey);
    }

    [Fact]
    public void FromDto_NewApiKey_ReplacesStoredKey()
    {
        var (_, registry) = CreateLayout();
        var existing = Fixtures.ShokoConfiguredConfig(apiKey: "stored-key");
        var dto = AdminMapper.ToDto(existing, new HomeLayoutService(registry));
        dto.Shoko.ApiKey = "  new-key  ";

        var result = AdminMapper.FromDto(dto, existing, registry);

        Assert.Equal("new-key", result.Shoko.ApiKey);
    }

    [Fact]
    public void FromDto_ClearApiKey_RemovesStoredKey_EvenWhenANewKeyIsAlsoSent()
    {
        var (_, registry) = CreateLayout();
        var existing = Fixtures.ShokoConfiguredConfig(apiKey: "stored-key");
        var dto = AdminMapper.ToDto(existing, new HomeLayoutService(registry));
        dto.Shoko.ApiKey = "ignored";
        dto.Shoko.ClearApiKey = true;

        var result = AdminMapper.FromDto(dto, existing, registry);

        Assert.Equal(string.Empty, result.Shoko.ApiKey);
    }

    [Fact]
    public void FromDto_DropsUnknownAndDuplicateSections()
    {
        var (_, registry) = CreateLayout();
        var dto = new AdminConfigDto
        {
            Sections = new List<SectionConfigDto>
            {
                new() { Id = "beta", Enabled = true },
                new() { Id = "does-not-exist", Enabled = true },
                new() { Id = "BETA", Enabled = false },
                new() { Id = "alpha", Enabled = true }
            }
        };

        var config = AdminMapper.FromDto(dto, new PluginConfiguration(), registry);

        Assert.Equal(new[] { "beta", "alpha" }, config.Sections.Select(s => s.Id).ToArray());
        Assert.True(config.Sections[0].Enabled);
    }

    [Fact]
    public void FromDto_ClampsAndNormalisesValues()
    {
        var (_, registry) = CreateLayout();
        var libraryId = Guid.NewGuid();
        var dto = new AdminConfigDto
        {
            HeroSource = "not-a-source",
            HeroLimit = 50,
            IncludedLibraries = new[] { libraryId, libraryId },
            Sections = new List<SectionConfigDto>
            {
                new()
                {
                    Id = "alpha",
                    Limit = 500,
                    Title = "  My Title  ",
                    DisplayMode = "POSTER",
                    Options = new List<SectionOptionValue>
                    {
                        new() { Key = " flag ", Value = " false " },
                        new() { Key = "unknown-option", Value = "x" }
                    }
                }
            },
            Shoko = new AdminShokoDto { Enabled = true, BaseUrl = "ftp://bad", TimeoutSeconds = 0, AiringHorizonDays = 1000 },
            Cache = new AdminCacheDto { SeasonalTtlMinutes = 1, AiringTtlMinutes = 0, RelationsTtlMinutes = 1, StaleMinutes = -1 },
            Anime = new AdminAnimeDto { GenreTags = new[] { " Anime ", "anime", "Animation" } }
        };

        var config = AdminMapper.FromDto(dto, new PluginConfiguration(), registry);

        Assert.Equal(new[] { libraryId }, config.IncludedLibraries.ToArray());
        Assert.Equal("auto", config.HeroSource);
        Assert.Equal(10, config.HeroLimit); // clamped from 50
        Assert.Equal(50, config.Sections[0].Limit);
        Assert.Equal("My Title", config.Sections[0].Title);
        Assert.Equal("poster", config.Sections[0].DisplayMode);
        Assert.False(config.Sections[0].Options.First().OptionsOrDefaultBool());
        Assert.Equal(string.Empty, config.Shoko.BaseUrl);
        Assert.Equal(1, config.Shoko.TimeoutSeconds);
        Assert.Equal(60, config.Shoko.AiringHorizonDays);
        Assert.Equal(5, config.Cache.SeasonalTtlMinutes);
        Assert.Equal(1, config.Cache.AiringTtlMinutes);
        Assert.Equal(5, config.Cache.RelationsTtlMinutes);
        Assert.Equal(0, config.Cache.StaleMinutes);
        Assert.Equal(new[] { "Anime", "Animation" }, config.Anime.GenreTags.ToArray());
    }

    [Fact]
    public void FromDto_NullCollections_AreTolerated()
    {
        var (_, registry) = CreateLayout();
        var dto = new AdminConfigDto
        {
            Sections = null!,
            IncludedLibraries = null!,
            Shoko = null!,
            Cache = null!,
            Anime = null!
        };

        var config = AdminMapper.FromDto(dto, new PluginConfiguration(), registry);

        Assert.NotNull(config);
        Assert.Empty(config.Sections);
        Assert.NotNull(config.Shoko);
        Assert.NotNull(config.Cache);
        Assert.NotNull(config.Anime);
    }

    [Fact]
    public void RoundTrip_PreservesSettingsAndNeverLeaksKeyInDto()
    {
        var (layout, registry) = CreateLayout();
        var original = new PluginConfiguration
        {
            HomepageEnabled = true,
            HeroEnabled = false,
            HeroRotate = true,
            HeroSource = "latest-aired",
            HeroLimit = 7,
            IncludedLibraries = new List<Guid> { Guid.NewGuid() },
            Sections = new List<SectionConfig>
            {
                new()
                {
                    Id = "alpha",
                    Enabled = false,
                    Title = "Renamed",
                    Limit = 7,
                    DisplayMode = "poster",
                    Options = new List<SectionOptionValue> { new() { Key = "flag", Value = "false" } }
                }
            },
            Shoko = new ShokoOptions { Enabled = true, BaseUrl = "http://shoko:8111", ApiKey = "key", TimeoutSeconds = 5, AiringHorizonDays = 10 },
            Cache = new CacheOptions { SeasonalTtlMinutes = 120, AiringTtlMinutes = 5, RelationsTtlMinutes = 60, StaleMinutes = 30, BackgroundRefresh = false },
            Anime = new AnimeIdentificationOptions { UseProviderIds = false, UseGenreTags = true, GenreTags = new List<string> { "Anime", "OVA" }, UsePathPatterns = true, PathPatterns = new List<string> { "/anime/" } }
        };

        var dto = AdminMapper.ToDto(original, layout);
        var roundTripped = AdminMapper.FromDto(dto, original, registry);
        var dtoAgain = AdminMapper.ToDto(roundTripped, layout);

        Assert.Equal(original.HeroRotate, roundTripped.HeroRotate);
        Assert.Equal(original.HeroEnabled, roundTripped.HeroEnabled);
        Assert.Equal("latest-aired", roundTripped.HeroSource);
        Assert.Equal(7, roundTripped.HeroLimit);
        Assert.Equal(dto.HeroSource, dtoAgain.HeroSource);
        Assert.Equal(dto.HeroLimit, dtoAgain.HeroLimit);
        Assert.Equal(original.IncludedLibraries, roundTripped.IncludedLibraries);
        Assert.Equal("key", roundTripped.Shoko.ApiKey);
        Assert.Equal(dto.HeroRotate, dtoAgain.HeroRotate);
        Assert.Equal(dto.Shoko.BaseUrl, dtoAgain.Shoko.BaseUrl);
        Assert.Equal(dto.Anime.GenreTags, dtoAgain.Anime.GenreTags);
        Assert.Equal(dto.Cache.SeasonalTtlMinutes, dtoAgain.Cache.SeasonalTtlMinutes);
        Assert.Equal(dto.Sections[0].Title, dtoAgain.Sections[0].Title);
        Assert.Null(dtoAgain.Shoko.ApiKey);
    }
}

internal static class TestOptionExtensions
{
    public static bool OptionsOrDefaultBool(this SectionOptionValue value)
    {
        return bool.Parse(value.Value);
    }
}
