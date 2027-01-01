using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Shokohome.Configuration;

/// <summary>
/// Persisted server-wide configuration for shokohome.
/// </summary>
public sealed class PluginConfiguration : BasePluginConfiguration
{
    public const int CurrentConfigVersion = 1;

    public int ConfigVersion { get; set; } = CurrentConfigVersion;

    /// <summary>
    /// Gets or sets a value indicating whether the homepage is taken over by shokohome.
    /// When false no script is injected and the stock Jellyfin homepage is untouched.
    /// </summary>
    public bool HomepageEnabled { get; set; } = true;

    public bool HeroEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the hero rotates between featured items on each page load.
    /// </summary>
    public bool HeroRotate { get; set; }

    /// <summary>
    /// Gets or sets the hero source: auto (continue watching then top rated), latest-aired
    /// (seasons that premiered in the last year), top-rated, recently-added or random.
    /// </summary>
    public string HeroSource { get; set; } = "auto";

    /// <summary>
    /// Gets or sets how many candidates the rotating hero can use (1-10). Only one hero is
    /// shown while <see cref="HeroRotate"/> is off.
    /// </summary>
    public int HeroLimit { get; set; } = 3;

    /// <summary>
    /// Gets or sets the libraries included in homepage queries. Empty means all accessible libraries.
    /// </summary>
    public List<Guid> IncludedLibraries { get; set; } = new();

    /// <summary>
    /// Gets or sets the ordered section configuration. Missing providers are appended with defaults.
    /// </summary>
    public List<SectionConfig> Sections { get; set; } = new();

    public ShokoOptions Shoko { get; set; } = new();

    public CacheOptions Cache { get; set; } = new();

    public AnimeIdentificationOptions Anime { get; set; } = new();
}

/// <summary>
/// Configuration of one homepage section. Option values are stored as key/value pairs
/// so they survive plugin upgrades and new options pick up provider defaults.
/// </summary>
public sealed class SectionConfig
{
    public string Id { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets an optional title override. Empty uses the provider's default title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the item limit. 0 uses the provider's default.</summary>
    public int Limit { get; set; }

    /// <summary>Gets or sets the display mode ("landscape" or "poster"). Empty uses the provider's default.</summary>
    public string DisplayMode { get; set; } = string.Empty;

    public List<SectionOptionValue> Options { get; set; } = new();

    public string? GetOption(string key)
    {
        foreach (var option in Options)
        {
            if (string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return option.Value;
            }
        }

        return null;
    }

    public void SetOption(string key, string? value)
    {
        foreach (var option in Options)
        {
            if (string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                option.Value = value ?? string.Empty;
                return;
            }
        }

        Options.Add(new SectionOptionValue { Key = key, Value = value ?? string.Empty });
    }
}

public sealed class SectionOptionValue
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

public sealed class ShokoOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the Shoko Server base URL, e.g. http://shoko:8111.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the Shoko API key. Write-only through the admin API; never returned to clients.</summary>
    public string ApiKey { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>Gets or sets how many days ahead the airing window extends.</summary>
    public int AiringHorizonDays { get; set; } = 14;
}

public sealed class CacheOptions
{
    public int SeasonalTtlMinutes { get; set; } = 360;

    public int AiringTtlMinutes { get; set; } = 15;

    public int RelationsTtlMinutes { get; set; } = 720;

    public int StaleMinutes { get; set; } = 720;

    public bool BackgroundRefresh { get; set; } = true;
}

public sealed class AnimeIdentificationOptions
{
    /// <summary>Gets or sets a value indicating whether items with AniDB/Shoko provider IDs count as anime.</summary>
    public bool UseProviderIds { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether genres/tags are used as a fallback rule.</summary>
    public bool UseGenreTags { get; set; } = true;

    public List<string> GenreTags { get; set; } = new() { "Anime" };

    /// <summary>Gets or sets a value indicating whether file paths are matched against configured substrings.</summary>
    public bool UsePathPatterns { get; set; }

    public List<string> PathPatterns { get; set; } = new();
}
