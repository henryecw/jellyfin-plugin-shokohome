namespace Jellyfin.Plugin.Shokohome.Shoko;

// DTOs for Shoko Server 6 API v3 responses. Property names match the wire format
// (PascalCase, enum values as strings); deserialization is case-insensitive.
// Only the fields shokohome uses are declared; unknown fields are ignored.

public sealed class ShokoImage
{
    public Guid UID { get; set; }

    public string? ContentType { get; set; }

    public bool Available { get; set; }

    public bool Disabled { get; set; }
}

public sealed class ShokoAiringSeason
{
    public int Year { get; set; }

    /// <summary>Winter, Spring, Summer or Fall.</summary>
    public string AnimeSeason { get; set; } = string.Empty;

    public int Count { get; set; }

    public bool IsCurrent { get; set; }

    public ShokoImage? Poster { get; set; }

    public ShokoImage? Backdrop { get; set; }
}

public sealed class ShokoSeasonWithYear
{
    public int Year { get; set; }

    public string AnimeSeason { get; set; } = string.Empty;
}

public sealed class ShokoNamedItem
{
    public string Name { get; set; } = string.Empty;
}

public sealed class ShokoSeasonAnime
{
    /// <summary>AniDB anime id.</summary>
    public int ID { get; set; }

    /// <summary>Shoko series id when the anime is in the Shoko collection.</summary>
    public int? ShokoID { get; set; }

    public string Type { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public ShokoImage? Poster { get; set; }

    public string? Overview { get; set; }

    public int? EpisodeCount { get; set; }

    public bool Restricted { get; set; }

    public List<ShokoNamedItem> Studios { get; set; } = new();

    public List<ShokoNamedItem> Tags { get; set; } = new();

    public int VideoCount { get; set; }

    public ShokoSeasonWithYear? StartSeason { get; set; }

    public bool IsStartSeasonOverridden { get; set; }

    /// <summary>Unknown, Upcoming or Finished.</summary>
    public string AiringStatus { get; set; } = "Unknown";

    public ShokoEpisodeAiring? NextAiring { get; set; }

    public List<ShokoEpisodeAiring> OtherAirings { get; set; } = new();
}

public sealed class ShokoAiringIds
{
    public int? ShokoEpisode { get; set; }

    public int? AnidbEpisode { get; set; }

    public int? ShokoSeries { get; set; }

    public int? AnidbAnime { get; set; }
}

public sealed class ShokoAiringSeries
{
    public int? ShokoID { get; set; }

    public int? AnidbID { get; set; }

    public string Title { get; set; } = string.Empty;
}

public sealed class ShokoAiringSource
{
    public Guid ID { get; set; }

    public string Name { get; set; } = string.Empty;
}

public sealed class ShokoChannelReference
{
    public Guid ID { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? CountryCode { get; set; }
}

public sealed class ShokoEpisodeAiring
{
    public Guid ID { get; set; }

    public bool IsDateOnly { get; set; }

    /// <summary>Calendar date for date-only entries (AniDB air date, no time).</summary>
    public DateOnly? AirDate { get; set; }

    /// <summary>Broadcast/streaming start in UTC when a schedule provider supplied a time.</summary>
    public DateTimeOffset? AiredAt { get; set; }

    public DateTimeOffset? OriginalAiredAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public bool IsDelayed { get; set; }

    public bool IsEstimated { get; set; }

    public ShokoAiringSource? Source { get; set; }

    public ShokoChannelReference? Channel { get; set; }

    public ShokoAiringIds IDs { get; set; } = new();

    public int? SequenceNumber { get; set; }

    public bool IsResolved { get; set; }

    public string? Type { get; set; }

    public int? Number { get; set; }

    public string? EpisodeTitle { get; set; }

    public ShokoAiringSeries? Series { get; set; }

    public ShokoImage? Poster { get; set; }
}

public sealed class ShokoRelationIds
{
    public int? Shoko { get; set; }

    public int? AniDB { get; set; }
}

public sealed class ShokoSeriesRelation
{
    public ShokoRelationIds IDs { get; set; } = new();

    public ShokoRelationIds RelatedIDs { get; set; } = new();

    /// <summary>Prequel, Sequel, MainStory, FullStory, SideStory, ...</summary>
    public string Type { get; set; } = string.Empty;

    public string? Source { get; set; }

    public bool Verified { get; set; }
}
