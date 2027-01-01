using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Api.Dto;

/// <summary>
/// Homepage layout descriptor for the authenticated user. Section data is loaded separately.
/// </summary>
public sealed class HomeDto
{
    public bool HomepageEnabled { get; set; }

    public bool HeroEnabled { get; set; }

    public IReadOnlyList<SectionDescriptorDto> Sections { get; set; } = Array.Empty<SectionDescriptorDto>();

    public IReadOnlyList<HeroCard> Heroes { get; set; } = Array.Empty<HeroCard>();

    public string? CurrentSeason { get; set; }

    public bool ShokoConfigured { get; set; }

    public bool ShokoAvailable { get; set; }
}

public sealed class SectionDescriptorDto
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string DisplayMode { get; set; } = DisplayModes.Landscape;

    public int Limit { get; set; }
}

public sealed class StatusDto
{
    public bool HomepageEnabled { get; set; }

    public bool ShokoConfigured { get; set; }

    public bool ShokoAvailable { get; set; }

    public string CurrentSeason { get; set; } = string.Empty;

    public int EnabledSections { get; set; }

    public string PluginVersion { get; set; } = string.Empty;
}

public sealed class SeasonListDto
{
    public string CurrentSeason { get; set; } = string.Empty;

    public string CalendarSeason { get; set; } = string.Empty;

    public IReadOnlyList<SeasonDto> Seasons { get; set; } = Array.Empty<SeasonDto>();
}

public sealed class SeasonDto
{
    public int Year { get; set; }

    public string Season { get; set; } = string.Empty;

    public int Count { get; set; }

    public bool IsCurrent { get; set; }

    public string? PosterUrl { get; set; }
}

public sealed class SeasonDetailDto
{
    public int Year { get; set; }

    public string Season { get; set; } = string.Empty;

    public bool IsCurrent { get; set; }

    public IReadOnlyList<SeasonAnimeDto> Items { get; set; } = Array.Empty<SeasonAnimeDto>();
}

public sealed class SeasonAnimeDto
{
    public int AniDbId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string? Overview { get; set; }

    public IReadOnlyList<string> Studios { get; set; } = Array.Empty<string>();

    public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();

    public int? EpisodeCount { get; set; }

    /// <summary>Gets or sets Unknown, Upcoming or Finished.</summary>
    public string AiringStatus { get; set; } = "Unknown";

    public bool InLibrary { get; set; }

    public Guid? ItemId { get; set; }

    public string? ImageTag { get; set; }

    public string? PosterUrl { get; set; }

    public int? NextEpisodeNumber { get; set; }

    public DateTimeOffset? NextAirDate { get; set; }

    public DateOnly? NextAirDateOnly { get; set; }

    public bool IsDateOnly { get; set; }
}

public sealed class ScheduleDto
{
    public DateTimeOffset From { get; set; }

    public DateTimeOffset To { get; set; }

    public IReadOnlyList<ScheduleEntryDto> Items { get; set; } = Array.Empty<ScheduleEntryDto>();
}

public sealed class ScheduleEntryDto
{
    public Guid AiringId { get; set; }

    public string SeriesTitle { get; set; } = string.Empty;

    public int? AniDbAnimeId { get; set; }

    public int? EpisodeNumber { get; set; }

    public string? EpisodeTitle { get; set; }

    public bool IsDateOnly { get; set; }

    public DateOnly? AirDateOnly { get; set; }

    public DateTimeOffset? AiredAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public bool IsDelayed { get; set; }

    public bool IsEstimated { get; set; }

    public string? Source { get; set; }

    public string? Channel { get; set; }

    public bool InLibrary { get; set; }

    public Guid? ItemId { get; set; }

    public string? ImageTag { get; set; }

    public string? PosterUrl { get; set; }

    public string? Overview { get; set; }

    public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();
}

/// <summary>
/// Admin API: configuration plus the schemas needed to render the configuration page.
/// The Shoko API key is never included; only whether one is stored.
/// </summary>
public sealed class AdminConfigDto
{
    public bool HomepageEnabled { get; set; }

    public bool HeroEnabled { get; set; }

    public bool HeroRotate { get; set; }

    public string HeroSource { get; set; } = "auto";

    public int HeroLimit { get; set; } = 3;

    public IReadOnlyList<Guid> IncludedLibraries { get; set; } = Array.Empty<Guid>();

    public IReadOnlyList<SectionConfigDto> Sections { get; set; } = Array.Empty<SectionConfigDto>();

    public AdminShokoDto Shoko { get; set; } = new();

    public AdminCacheDto Cache { get; set; } = new();

    public AdminAnimeDto Anime { get; set; } = new();
}

public sealed class SectionConfigDto
{
    public string Id { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    public string Title { get; set; } = string.Empty;

    public int Limit { get; set; }

    public string DisplayMode { get; set; } = string.Empty;

    public IReadOnlyList<SectionOptionValue> Options { get; set; } = Array.Empty<SectionOptionValue>();
}

public sealed class AdminShokoDto
{
    public bool Enabled { get; set; } = true;

    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the new API key when saving. Leave empty to keep the stored key.</summary>
    public string? ApiKey { get; set; }

    public bool ClearApiKey { get; set; }

    public bool HasApiKey { get; set; }

    public int TimeoutSeconds { get; set; } = 10;

    public int AiringHorizonDays { get; set; } = 14;
}

public sealed class AdminCacheDto
{
    public int SeasonalTtlMinutes { get; set; } = 360;

    public int AiringTtlMinutes { get; set; } = 15;

    public int RelationsTtlMinutes { get; set; } = 720;

    public int StaleMinutes { get; set; } = 720;

    public bool BackgroundRefresh { get; set; } = true;
}

public sealed class AdminAnimeDto
{
    public bool UseProviderIds { get; set; } = true;

    public bool UseGenreTags { get; set; } = true;

    public IReadOnlyList<string> GenreTags { get; set; } = new[] { "Anime" };

    public bool UsePathPatterns { get; set; }

    public IReadOnlyList<string> PathPatterns { get; set; } = Array.Empty<string>();
}

public sealed class AdminStateDto
{
    public AdminConfigDto Config { get; set; } = new();

    public IReadOnlyList<SectionDefinitionDto> Definitions { get; set; } = Array.Empty<SectionDefinitionDto>();

    public IReadOnlyList<LibraryDto> Libraries { get; set; } = Array.Empty<LibraryDto>();

    public ShokoStatusDto Shoko { get; set; } = new();

    public CacheStatusDto Cache { get; set; } = new();
}

public sealed class SectionDefinitionDto
{
    public string Id { get; set; } = string.Empty;

    public string DefaultTitle { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string DefaultDisplayMode { get; set; } = string.Empty;

    public int DefaultLimit { get; set; }

    public bool EnabledByDefault { get; set; }

    public IReadOnlyList<SectionOptionSchemaDto> Options { get; set; } = Array.Empty<SectionOptionSchemaDto>();

    public bool Available { get; set; }

    public string? UnavailableReason { get; set; }
}

public sealed class SectionOptionSchemaDto
{
    public string Key { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Type { get; set; } = "bool";

    public string DefaultValue { get; set; } = string.Empty;

    public IReadOnlyList<SectionOptionChoiceDto> Choices { get; set; } = Array.Empty<SectionOptionChoiceDto>();

    public int? Min { get; set; }

    public int? Max { get; set; }
}

public sealed class SectionOptionChoiceDto
{
    public string Value { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;
}

public sealed class LibraryDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? CollectionType { get; set; }
}

public sealed class ShokoStatusDto
{
    public bool Configured { get; set; }

    public bool Available { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset? LastSuccessAt { get; set; }

    public DateTimeOffset? LastFailureAt { get; set; }

    public int ConsecutiveFailures { get; set; }
}

public sealed class ShokoTestRequest
{
    public string? BaseUrl { get; set; }

    public string? ApiKey { get; set; }
}

public sealed class ShokoTestResponse
{
    public bool Ok { get; set; }

    public string Message { get; set; } = string.Empty;
}

public sealed class CacheStatusDto
{
    public int Entries { get; set; }

    public long Hits { get; set; }

    public long StaleHits { get; set; }

    public long Misses { get; set; }

    public long Failures { get; set; }

    public IReadOnlyList<CacheEntryDto> Keys { get; set; } = Array.Empty<CacheEntryDto>();
}

public sealed class CacheEntryDto
{
    public string Key { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public bool IsStale { get; set; }
}
