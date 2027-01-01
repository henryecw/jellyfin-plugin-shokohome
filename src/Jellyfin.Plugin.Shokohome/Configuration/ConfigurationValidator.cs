namespace Jellyfin.Plugin.Shokohome.Configuration;

/// <summary>
/// Migration and validation of persisted configuration. Never throws on invalid input:
/// values are normalised so a broken configuration cannot prevent the server from starting.
/// </summary>
public static class ConfigurationValidator
{
    public const int MinLimit = 1;
    public const int MaxLimit = 50;

    /// <summary>Allowed hero sources; the first entry is the default.</summary>
    public static readonly string[] HeroSources = { "auto", "latest-aired", "top-rated", "recently-added", "random" };

    /// <summary>
    /// Applies ordered migrations and returns the normalised configuration.
    /// </summary>
    public static PluginConfiguration MigrateAndNormalize(PluginConfiguration? configuration)
    {
        var config = configuration ?? new PluginConfiguration();

        // Versioned migration steps would run here, e.g.:
        // if (config.ConfigVersion < 2) { ... }
        if (config.ConfigVersion > PluginConfiguration.CurrentConfigVersion)
        {
            // Configuration written by a newer plugin version: keep it as-is, only normalise.
            config.ConfigVersion = PluginConfiguration.CurrentConfigVersion;
        }

        Normalize(config);
        config.ConfigVersion = PluginConfiguration.CurrentConfigVersion;
        return config;
    }

    public static void Normalize(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        config.Sections ??= new List<SectionConfig>();
        config.IncludedLibraries ??= new List<Guid>();
        config.Shoko ??= new ShokoOptions();
        config.Cache ??= new CacheOptions();
        config.Anime ??= new AnimeIdentificationOptions();

        // Remove null/duplicate section entries while keeping order.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        config.Sections = config.Sections
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Id))
            .Where(s => seen.Add(s.Id.Trim()))
            .ToList();

        foreach (var section in config.Sections)
        {
            section.Id = section.Id.Trim();
            section.Title = (section.Title ?? string.Empty).Trim();
            section.DisplayMode = NormalizeDisplayMode(section.DisplayMode);
            section.Limit = section.Limit <= 0 ? 0 : Math.Clamp(section.Limit, MinLimit, MaxLimit);
            section.Options ??= new List<SectionOptionValue>();
            section.Options = section.Options
                .Where(o => o is not null && !string.IsNullOrWhiteSpace(o.Key))
                .GroupBy(o => o.Key.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new SectionOptionValue { Key = g.Key, Value = g.Last().Value })
                .ToList();
        }

        config.IncludedLibraries = config.IncludedLibraries.Distinct().ToList();

        config.HeroSource = NormalizeHeroSource(config.HeroSource);
        config.HeroLimit = Math.Clamp(config.HeroLimit, 1, 10);

        config.Shoko.Enabled = config.Shoko.Enabled;
        config.Shoko.BaseUrl = NormalizeBaseUrl(config.Shoko.BaseUrl);
        config.Shoko.ApiKey = (config.Shoko.ApiKey ?? string.Empty).Trim();
        config.Shoko.TimeoutSeconds = Math.Clamp(config.Shoko.TimeoutSeconds, 1, 120);
        config.Shoko.AiringHorizonDays = Math.Clamp(config.Shoko.AiringHorizonDays, 1, 60);

        config.Cache.SeasonalTtlMinutes = Math.Clamp(config.Cache.SeasonalTtlMinutes, 5, 10080);
        config.Cache.AiringTtlMinutes = Math.Clamp(config.Cache.AiringTtlMinutes, 1, 1440);
        config.Cache.RelationsTtlMinutes = Math.Clamp(config.Cache.RelationsTtlMinutes, 5, 43200);
        config.Cache.StaleMinutes = Math.Clamp(config.Cache.StaleMinutes, 0, 43200);

        config.Anime.GenreTags ??= new List<string>();
        config.Anime.PathPatterns ??= new List<string>();
        config.Anime.GenreTags = CleanList(config.Anime.GenreTags);
        config.Anime.PathPatterns = CleanList(config.Anime.PathPatterns);
    }

    /// <summary>
    /// Normalises a user supplied section id for lookups. Returns an empty string for invalid input.
    /// </summary>
    public static string NormalizeSectionId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return string.Empty;
        }

        var trimmed = id.Trim().ToLowerInvariant();
        return trimmed.Length <= 64 ? trimmed : string.Empty;
    }

    public static string NormalizeHeroSource(string? source)
    {
        var value = (source ?? string.Empty).Trim().ToLowerInvariant();
        return HeroSources.Contains(value) ? value : HeroSources[0];
    }

    private static string NormalizeDisplayMode(string? mode)
    {
        var value = (mode ?? string.Empty).Trim().ToLowerInvariant();
        return value is "landscape" or "poster" ? value : string.Empty;
    }

    private static string NormalizeBaseUrl(string? url)
    {
        var value = (url ?? string.Empty).Trim().TrimEnd('/');
        if (value.Length == 0)
        {
            return string.Empty;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? value
            : string.Empty;
    }

    private static List<string> CleanList(IEnumerable<string> values)
    {
        return values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
