namespace Jellyfin.Plugin.Shokohome.Shoko;

/// <summary>
/// A yearly anime season (Winter, Spring, Summer, Fall). Nothing in shokohome hardcodes a
/// particular season or year: the current season is reported by Shoko, or computed from the
/// current date as a fallback for labels.
/// </summary>
public readonly record struct ShokoSeason(int Year, string Season)
{
    public static readonly string[] SeasonNames = { "Winter", "Spring", "Summer", "Fall" };

    public static int IndexOf(string? season)
    {
        if (string.Equals(season, "Autumn", StringComparison.OrdinalIgnoreCase))
        {
            // AniDB/Shoko accept Autumn as an alias for Fall.
            return 3;
        }

        for (var i = 0; i < SeasonNames.Length; i++)
        {
            if (string.Equals(SeasonNames[i], season, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public static string Normalize(string? season)
    {
        var index = IndexOf(season);
        return index >= 0 ? SeasonNames[index] : SeasonNames[0];
    }

    public static bool IsValid(string? season) => IndexOf(season) >= 0;

    public static ShokoSeason Next(ShokoSeason season)
    {
        var index = IndexOf(season.Season);
        if (index < 0)
        {
            index = 0;
        }

        return index == SeasonNames.Length - 1
            ? new ShokoSeason(season.Year + 1, SeasonNames[0])
            : new ShokoSeason(season.Year, SeasonNames[index + 1]);
    }

    public static ShokoSeason Previous(ShokoSeason season)
    {
        var index = IndexOf(season.Season);
        if (index <= 0)
        {
            return new ShokoSeason(season.Year - 1, SeasonNames[SeasonNames.Length - 1]);
        }

        return new ShokoSeason(season.Year, SeasonNames[index - 1]);
    }

    /// <summary>
    /// Calendar-based season for a point in time (Winter = Jan-Mar, Spring = Apr-Jun,
    /// Summer = Jul-Sep, Fall = Oct-Dec). Used only when Shoko does not report the current season.
    /// </summary>
    public static ShokoSeason FromDate(DateTimeOffset date)
    {
        var month = date.Month;
        var seasonIndex = month switch
        {
            1 or 2 or 3 => 0,
            4 or 5 or 6 => 1,
            7 or 8 or 9 => 2,
            _ => 3
        };

        return new ShokoSeason(date.Year, SeasonNames[seasonIndex]);
    }

    public int Order
    {
        get
        {
            var index = IndexOf(Season);
            return (Year * 4) + (index < 0 ? 0 : index);
        }
    }

    public bool IsBefore(ShokoSeason other) => Order < other.Order;

    public override string ToString() => $"{Season} {Year}";
}
