using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// Pure mapping between persisted configuration and the admin API DTOs. The Shoko API key is
/// write-only: it is never copied into the DTO, only the HasApiKey flag is exposed.
/// </summary>
public static class AdminMapper
{
    public static AdminConfigDto ToDto(PluginConfiguration config, HomeLayoutService layout)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(layout);

        var shoko = config.Shoko ?? new ShokoOptions();
        var cache = config.Cache ?? new CacheOptions();
        var anime = config.Anime ?? new AnimeIdentificationOptions();

        return new AdminConfigDto
        {
            HomepageEnabled = config.HomepageEnabled,
            HeroEnabled = config.HeroEnabled,
            HeroRotate = config.HeroRotate,
            HeroSource = ConfigurationValidator.NormalizeHeroSource(config.HeroSource),
            HeroLimit = Math.Clamp(config.HeroLimit, 1, 10),
            IncludedLibraries = config.IncludedLibraries?.ToList() ?? new List<Guid>(),
            Sections = layout.Resolve(config).Select(s => new SectionConfigDto
            {
                Id = s.Provider.Id,
                Enabled = s.Enabled,
                Title = s.Config.Title ?? string.Empty,
                Limit = s.Limit,
                DisplayMode = s.DisplayMode,
                Options = s.Provider.Options.Select(o => new SectionOptionValue
                {
                    Key = o.Key,
                    Value = s.Options.GetString(o.Key, o.DefaultValue)
                }).ToList()
            }).ToList(),
            Shoko = new AdminShokoDto
            {
                Enabled = shoko.Enabled,
                BaseUrl = shoko.BaseUrl,
                ApiKey = null,
                ClearApiKey = false,
                HasApiKey = !string.IsNullOrWhiteSpace(shoko.ApiKey),
                TimeoutSeconds = shoko.TimeoutSeconds,
                AiringHorizonDays = shoko.AiringHorizonDays
            },
            Cache = new AdminCacheDto
            {
                SeasonalTtlMinutes = cache.SeasonalTtlMinutes,
                AiringTtlMinutes = cache.AiringTtlMinutes,
                RelationsTtlMinutes = cache.RelationsTtlMinutes,
                StaleMinutes = cache.StaleMinutes,
                BackgroundRefresh = cache.BackgroundRefresh
            },
            Anime = new AdminAnimeDto
            {
                UseProviderIds = anime.UseProviderIds,
                UseGenreTags = anime.UseGenreTags,
                GenreTags = anime.GenreTags?.ToList() ?? new List<string>(),
                UsePathPatterns = anime.UsePathPatterns,
                PathPatterns = anime.PathPatterns?.ToList() ?? new List<string>()
            }
        };
    }

    /// <summary>
    /// Builds a normalised configuration from an admin request, preserving the stored Shoko API
    /// key unless a new key is supplied or ClearApiKey is set.
    /// </summary>
    public static PluginConfiguration FromDto(AdminConfigDto dto, PluginConfiguration existing, SectionRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(dto);
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(registry);

        var shoko = dto.Shoko ?? new AdminShokoDto();
        string apiKey;
        if (shoko.ClearApiKey)
        {
            apiKey = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(shoko.ApiKey))
        {
            apiKey = shoko.ApiKey!.Trim();
        }
        else
        {
            apiKey = existing.Shoko?.ApiKey ?? string.Empty;
        }

        // Only known providers are accepted from the request; unknown ids are dropped.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sections = new List<SectionConfig>();
        foreach (var section in dto.Sections ?? Array.Empty<SectionConfigDto>())
        {
            if (section is null || string.IsNullOrWhiteSpace(section.Id))
            {
                continue;
            }

            var id = section.Id.Trim();
            if (registry.Get(id) is null || !seen.Add(id))
            {
                continue;
            }

            sections.Add(new SectionConfig
            {
                Id = id,
                Enabled = section.Enabled,
                Title = (section.Title ?? string.Empty).Trim(),
                Limit = section.Limit,
                DisplayMode = (section.DisplayMode ?? string.Empty).Trim(),
                Options = (section.Options ?? Array.Empty<SectionOptionValue>())
                    .Where(o => o is not null && !string.IsNullOrWhiteSpace(o.Key))
                    .Select(o => new SectionOptionValue { Key = o.Key.Trim(), Value = (o.Value ?? string.Empty).Trim() })
                    .ToList()
            });
        }

        var cache = dto.Cache ?? new AdminCacheDto();
        var anime = dto.Anime ?? new AdminAnimeDto();

        var config = new PluginConfiguration
        {
            ConfigVersion = PluginConfiguration.CurrentConfigVersion,
            HomepageEnabled = dto.HomepageEnabled,
            HeroEnabled = dto.HeroEnabled,
            HeroRotate = dto.HeroRotate,
            HeroSource = ConfigurationValidator.NormalizeHeroSource(dto.HeroSource),
            HeroLimit = Math.Clamp(dto.HeroLimit == 0 ? 3 : dto.HeroLimit, 1, 10),
            IncludedLibraries = (dto.IncludedLibraries ?? Array.Empty<Guid>()).Distinct().ToList(),
            Sections = sections,
            Shoko = new ShokoOptions
            {
                Enabled = shoko.Enabled,
                BaseUrl = (shoko.BaseUrl ?? string.Empty).Trim(),
                ApiKey = apiKey,
                TimeoutSeconds = shoko.TimeoutSeconds,
                AiringHorizonDays = shoko.AiringHorizonDays
            },
            Cache = new CacheOptions
            {
                SeasonalTtlMinutes = cache.SeasonalTtlMinutes,
                AiringTtlMinutes = cache.AiringTtlMinutes,
                RelationsTtlMinutes = cache.RelationsTtlMinutes,
                StaleMinutes = cache.StaleMinutes,
                BackgroundRefresh = cache.BackgroundRefresh
            },
            Anime = new AnimeIdentificationOptions
            {
                UseProviderIds = anime.UseProviderIds,
                UseGenreTags = anime.UseGenreTags,
                GenreTags = (anime.GenreTags ?? Array.Empty<string>()).ToList(),
                UsePathPatterns = anime.UsePathPatterns,
                PathPatterns = (anime.PathPatterns ?? Array.Empty<string>()).ToList()
            }
        };

        ConfigurationValidator.Normalize(config);
        return config;
    }
}
