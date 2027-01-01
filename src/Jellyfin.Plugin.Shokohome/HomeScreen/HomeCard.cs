namespace Jellyfin.Plugin.Shokohome.HomeScreen;

/// <summary>
/// One card rendered by the homepage frontend. Library items reference their Jellyfin item id and
/// image tags; external (Shoko discovery) entries have no <see cref="ItemId"/> and may use a proxied poster.
/// </summary>
public sealed class HomeCard
{
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets the Jellyfin item id for library cards; null for external discovery entries.</summary>
    public Guid? ItemId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Subtitle { get; set; }

    public string? EpisodeTitle { get; set; }

    /// <summary>Gets a contextual note shown under the subtitle (e.g. "After \"Previous Season\"").</summary>
    public string? Note { get; set; }

    public string? Overview { get; set; }

    /// <summary>Gets the image tag of the referenced Jellyfin item's primary image.</summary>
    public string? ImageTag { get; set; }

    /// <summary>Gets the image tag of the Jellyfin item's backdrop image (hero use).</summary>
    public string? BackdropTag { get; set; }

    /// <summary>Gets the Jellyfin item id supplying the backdrop (usually the same item).</summary>
    public Guid? BackdropItemId { get; set; }

    /// <summary>Gets the series item id for episodes (poster fallback).</summary>
    public Guid? SeriesItemId { get; set; }

    public string? SeriesImageTag { get; set; }

    /// <summary>Gets the series name for episodes.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets a URL of the Shoko image proxy for external entries.</summary>
    public string? ImageUrl { get; set; }

    public string? Badge { get; set; }

    public bool InLibrary { get; set; }

    /// <summary>Gets a short pre-formatted date hint (e.g. "Tue 21:00") for external entries.</summary>
    public string? AirDateText { get; set; }

    /// <summary>Gets the reliable broadcast/streaming time in UTC. Null for date-only or unknown entries.</summary>
    public DateTimeOffset? AirDate { get; set; }

    /// <summary>Gets the calendar date when no reliable time exists.</summary>
    public DateOnly? AirDateOnly { get; set; }

    public bool IsDateOnly { get; set; }

    public int? EpisodeNumber { get; set; }

    public int? SeasonNumber { get; set; }

    public long? PlaybackPositionTicks { get; set; }

    public long? RunTimeTicks { get; set; }

    public double? PlayedPercentage { get; set; }

    public string? MediaType { get; set; }

    public string? ItemType { get; set; }

    public bool IsPlayable { get; set; }

    /// <summary>Gets "resume" or "play" when the card can start playback directly.</summary>
    public string? PlaybackAction { get; set; }

    public string? DetailsUrl { get; set; }

    public double? CommunityRating { get; set; }

    public int? ProductionYear { get; set; }

    public string? Source { get; set; }

    /// <summary>Gets optional extra fields for specialized cards (e.g. studios, genres, episodes).</summary>
    public IReadOnlyList<string>? Tags { get; set; }

    public int? TotalEpisodes { get; set; }
}

/// <summary>
/// Hero content rendered at the top of the homepage.
/// </summary>
public sealed class HeroCard
{
    public Guid? ItemId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Overview { get; set; }

    public string? ImageTag { get; set; }

    public string? BackdropTag { get; set; }

    public string? ImageUrl { get; set; }

    public string? Subtitle { get; set; }

    public int? ProductionYear { get; set; }

    public double? CommunityRating { get; set; }

    public IReadOnlyList<string>? Tags { get; set; }

    /// <summary>Gets the item to open details for.</summary>
    public Guid? DetailsItemId { get; set; }

    /// <summary>Gets the playable item id for the Watch/Resume button (next episode, movie, or series).</summary>
    public Guid? PlayItemId { get; set; }

    public string? PlayAction { get; set; }

    public string? PlayLabel { get; set; }

    public long? PlaybackPositionTicks { get; set; }
}
