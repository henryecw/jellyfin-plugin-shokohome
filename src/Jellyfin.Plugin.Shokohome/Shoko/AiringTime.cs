using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Shoko;

/// <summary>
/// Interprets airing entries without pretending a date-only AniDB entry has a broadcast time.
/// A reliable instant exists only when Shoko's airing-schedule providers reported one.
/// </summary>
public static class AiringTime
{
    /// <summary>
    /// The broadcast/streaming start in UTC, or null for date-only / unknown entries.
    /// </summary>
    public static DateTimeOffset? ReliableStart(ShokoEpisodeAiring airing)
    {
        if (airing.IsDateOnly)
        {
            return null;
        }

        return airing.AiredAt ?? airing.OriginalAiredAt;
    }

    public static DateTimeOffset? ReliableEnd(ShokoEpisodeAiring airing)
    {
        return airing.IsDateOnly ? null : airing.EndsAt;
    }

    /// <summary>
    /// A sortable instant: the reliable start when known, otherwise midnight UTC of the
    /// date-only air date, otherwise null.
    /// </summary>
    public static DateTimeOffset? StartKey(ShokoEpisodeAiring airing)
    {
        var reliable = ReliableStart(airing);
        if (reliable is not null)
        {
            return reliable;
        }

        if (airing.AirDate is { } date)
        {
            return new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }

        return null;
    }

    /// <summary>
    /// True when the airing has not finished yet: it starts in the near future, is currently on
    /// air, or is date-only for today or later.
    /// </summary>
    public static bool IsUpcomingOrAiring(ShokoEpisodeAiring airing, DateTimeOffset now)
    {
        var start = StartKey(airing);
        if (start is null)
        {
            return false;
        }

        if (ReliableEnd(airing) is { } ends && ends >= now)
        {
            return true;
        }

        // Re-check with the reliable instant when it exists so a date-only entry for today counts.
        var reliable = ReliableStart(airing);
        if (reliable is not null)
        {
            return reliable.Value >= now.AddMinutes(-30);
        }

        if (airing.AirDate is { } date)
        {
            return date >= DateOnly.FromDateTime(now.UtcDateTime);
        }

        return false;
    }

    /// <summary>
    /// Applies an airing's next-episode information to a card. Countdown-capable data is only
    /// emitted when a reliable time exists and the administrator allowed countdowns.
    /// </summary>
    public static void ApplyToCard(HomeCard card, ShokoEpisodeAiring airing, bool allowCountdown)
    {
        card.EpisodeNumber = airing.Number ?? card.EpisodeNumber;
        if (!airing.IsResolved && card.Badge is null)
        {
            card.Badge = "TBA";
        }

        var reliable = ReliableStart(airing);
        if (reliable is { } time)
        {
            if (allowCountdown)
            {
                card.AirDate = time.ToUniversalTime();
                card.AirDateOnly = null;
                card.IsDateOnly = false;
            }
            else
            {
                card.AirDate = null;
                card.AirDateOnly = DateOnly.FromDateTime(time.UtcDateTime);
                card.IsDateOnly = false;
            }
        }
        else if (airing.AirDate is { } date)
        {
            card.AirDate = null;
            card.AirDateOnly = date;
            card.IsDateOnly = true;
        }
    }
}
