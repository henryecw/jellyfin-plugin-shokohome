using Jellyfin.Plugin.Shokohome.Shoko;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// Classification rules for the Returning Series section, kept separate so they can be unit
/// tested without Shoko or Jellyfin services.
/// </summary>
public static class ReturningRules
{
    private static readonly HashSet<string> PriorRelationTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Prequel",
        "MainStory",
        "FullStory"
    };

    /// <summary>
    /// A series is a continuation when its AniDB start season is earlier than the season it is
    /// listed in (Shoko's own definition of a continuing series in a season chart).
    /// </summary>
    public static bool StartedEarlier(ShokoSeasonWithYear? startSeason, ShokoSeason season)
    {
        if (startSeason is null || !ShokoSeason.IsValid(startSeason.AnimeSeason))
        {
            return false;
        }

        return new ShokoSeason(startSeason.Year, ShokoSeason.Normalize(startSeason.AnimeSeason)).IsBefore(season);
    }

    /// <summary>
    /// True for AniDB relation types that express "continues from an earlier story".
    /// Types such as Sequel, SideStory, AlternativeVersion or SharedCharacters do not make the
    /// current series a returning one on their own.
    /// </summary>
    public static bool IsPriorRelation(string? relationType)
    {
        return !string.IsNullOrWhiteSpace(relationType) && PriorRelationTypes.Contains(relationType);
    }

    /// <summary>
    /// A season entry is returning when it started earlier (continuation) or when its Shoko/AniDB
    /// relations connect it to an earlier series that is present in the library. New, unrelated
    /// anime are therefore never classified as returning.
    /// </summary>
    public static bool IsReturning(bool startedEarlier, IEnumerable<ShokoSeriesRelation>? relations, Func<ShokoRelationIds, bool> relatedInLibrary)
    {
        ArgumentNullException.ThrowIfNull(relatedInLibrary);

        if (startedEarlier)
        {
            return true;
        }

        if (relations is null)
        {
            return false;
        }

        foreach (var relation in relations)
        {
            if (relation is not null && IsPriorRelation(relation.Type) && relatedInLibrary(relation.RelatedIDs))
            {
                return true;
            }
        }

        return false;
    }
}
