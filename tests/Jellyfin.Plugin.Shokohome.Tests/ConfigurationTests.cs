using Jellyfin.Plugin.Shokohome.Configuration;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class ConfigurationTests
{
    [Fact]
    public void MigrateAndNormalize_Null_ReturnsUsableDefaults()
    {
        var config = ConfigurationValidator.MigrateAndNormalize(null);

        Assert.NotNull(config);
        Assert.Equal(PluginConfiguration.CurrentConfigVersion, config.ConfigVersion);
        Assert.True(config.HomepageEnabled);
        Assert.True(config.HeroEnabled);
        Assert.NotNull(config.Sections);
        Assert.NotNull(config.Shoko);
        Assert.NotNull(config.Cache);
        Assert.NotNull(config.Anime);
        Assert.Equal(new[] { "Anime" }, config.Anime.GenreTags);
        Assert.Equal("auto", config.HeroSource);
        Assert.Equal(3, config.HeroLimit);
    }

    [Theory]
    [InlineData("auto", "auto")]
    [InlineData(" Latest-Aired ", "latest-aired")]
    [InlineData("TOP-RATED", "top-rated")]
    [InlineData("recently-added", "recently-added")]
    [InlineData("random", "random")]
    [InlineData("bogus", "auto")]
    [InlineData("", "auto")]
    [InlineData(null, "auto")]
    public void Normalize_HeroSource(string? input, string expected)
    {
        var config = new PluginConfiguration { HeroSource = input! };

        ConfigurationValidator.Normalize(config);

        Assert.Equal(expected, config.HeroSource);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(1, 1)]
    [InlineData(10, 10)]
    [InlineData(11, 10)]
    [InlineData(999, 10)]
    public void Normalize_ClampsHeroLimit(int input, int expected)
    {
        var config = new PluginConfiguration { HeroLimit = input };

        ConfigurationValidator.Normalize(config);

        Assert.Equal(expected, config.HeroLimit);
    }

    [Fact]
    public void Normalize_ClampsLimitsTimeoutsAndTtls()
    {
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "a", Limit = 500 },
                new() { Id = "b", Limit = -4 }
            },
            Shoko = new ShokoOptions { TimeoutSeconds = 0, AiringHorizonDays = 999 },
            Cache = new CacheOptions { SeasonalTtlMinutes = 1, AiringTtlMinutes = 0, RelationsTtlMinutes = 999999, StaleMinutes = -5 }
        };

        ConfigurationValidator.Normalize(config);

        Assert.Equal(50, config.Sections[0].Limit);
        Assert.Equal(0, config.Sections[1].Limit);
        Assert.Equal(1, config.Shoko.TimeoutSeconds);
        Assert.Equal(60, config.Shoko.AiringHorizonDays);
        Assert.Equal(5, config.Cache.SeasonalTtlMinutes);
        Assert.Equal(1, config.Cache.AiringTtlMinutes);
        Assert.Equal(43200, config.Cache.RelationsTtlMinutes);
        Assert.Equal(0, config.Cache.StaleMinutes);
    }

    [Fact]
    public void Normalize_RemovesDuplicateAndEmptySections_PreservingOrder()
    {
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "first" },
                new() { Id = "  " },
                new() { Id = "second" },
                new() { Id = "FIRST" }
            }
        };

        ConfigurationValidator.Normalize(config);

        Assert.Equal(new[] { "first", "second" }, config.Sections.Select(s => s.Id).ToArray());
    }

    [Fact]
    public void Normalize_KeepsUnknownSectionIds()
    {
        // Unknown ids (e.g. from a newer plugin version) survive so a downgrade does not lose them.
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig> { new() { Id = "future-section", Enabled = false } }
        };

        ConfigurationValidator.Normalize(config);

        Assert.Single(config.Sections);
        Assert.Equal("future-section", config.Sections[0].Id);
        Assert.False(config.Sections[0].Enabled);
    }

    [Fact]
    public void Normalize_InvalidDisplayModeBecomesEmpty_SoProviderDefaultIsUsed()
    {
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "a", DisplayMode = " POSTER " },
                new() { Id = "b", DisplayMode = "carousel" }
            }
        };

        ConfigurationValidator.Normalize(config);

        Assert.Equal("poster", config.Sections[0].DisplayMode);
        Assert.Equal(string.Empty, config.Sections[1].DisplayMode);
    }

    [Theory]
    [InlineData("http://shoko:8111/", "http://shoko:8111")]
    [InlineData("  https://shoko.example.com/base/  ", "https://shoko.example.com/base")]
    [InlineData("ftp://shoko:8111", "")]
    [InlineData("not a url", "")]
    [InlineData("", "")]
    public void Normalize_ShokoBaseUrl(string input, string expected)
    {
        var config = new PluginConfiguration { Shoko = new ShokoOptions { BaseUrl = input } };

        ConfigurationValidator.Normalize(config);

        Assert.Equal(expected, config.Shoko.BaseUrl);
    }

    [Fact]
    public void Normalize_TrimsAndDeduplicatesOptions_KeepingLast()
    {
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new()
                {
                    Id = "a",
                    Options = new List<SectionOptionValue>
                    {
                        new() { Key = " mode ", Value = "random" },
                        new() { Key = "", Value = "ignored" },
                        new() { Key = "MODE", Value = "top-rated" }
                    }
                }
            }
        };

        ConfigurationValidator.Normalize(config);

        var options = config.Sections[0].Options;
        Assert.Single(options);
        Assert.Equal("mode", options[0].Key);
        Assert.Equal("top-rated", options[0].Value);
    }

    [Fact]
    public void Normalize_CleansAnimeListsAndLibraries()
    {
        var id = Guid.NewGuid();
        var config = new PluginConfiguration
        {
            IncludedLibraries = new List<Guid> { id, id, Guid.Empty },
            Anime = new AnimeIdentificationOptions
            {
                GenreTags = new List<string> { " Anime ", "", "anime", "Animation" },
                PathPatterns = new List<string> { " /Anime/ ", "/Anime/" }
            }
        };

        ConfigurationValidator.Normalize(config);

        Assert.Equal(new[] { id, Guid.Empty }, config.IncludedLibraries.ToArray());
        Assert.Equal(new[] { "Anime", "Animation" }, config.Anime.GenreTags.ToArray());
        Assert.Equal(new[] { "/Anime/" }, config.Anime.PathPatterns.ToArray());
    }

    [Fact]
    public void Normalize_FutureConfigVersion_IsClampedToCurrent()
    {
        var config = new PluginConfiguration { ConfigVersion = 99 };

        var migrated = ConfigurationValidator.MigrateAndNormalize(config);

        Assert.Equal(PluginConfiguration.CurrentConfigVersion, migrated.ConfigVersion);
    }

    [Fact]
    public void Normalize_NullSubObjectsAndCollections_AreReplaced()
    {
        var config = new PluginConfiguration
        {
            Sections = null!,
            IncludedLibraries = null!,
            Shoko = null!,
            Cache = null!,
            Anime = null!
        };

        var migrated = ConfigurationValidator.MigrateAndNormalize(config);

        Assert.NotNull(migrated.Sections);
        Assert.NotNull(migrated.IncludedLibraries);
        Assert.NotNull(migrated.Shoko);
        Assert.NotNull(migrated.Cache);
        Assert.NotNull(migrated.Anime);
        Assert.NotNull(migrated.Shoko.BaseUrl);
        Assert.NotNull(migrated.Shoko.ApiKey);
    }

    [Theory]
    [InlineData(" Currently-Airing ", "currently-airing")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("../../etc/passwd", "../../etc/passwd")]
    public void NormalizeSectionId(string? input, string expected)
    {
        Assert.Equal(expected, ConfigurationValidator.NormalizeSectionId(input));
    }

    [Fact]
    public void NormalizeSectionId_RejectsOverlongInput()
    {
        Assert.Equal(string.Empty, ConfigurationValidator.NormalizeSectionId(new string('a', 65)));
    }
}
