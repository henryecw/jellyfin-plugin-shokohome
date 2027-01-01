using System.Globalization;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Shoko;

namespace Jellyfin.Plugin.Shokohome.Sections;

internal static class ShokoSectionHelpers
{
    public const string NotConfiguredMessage = "Shoko integration is not configured. Add the Shoko server URL and API key in the shokohome settings to enable airing data.";

    public const string UnavailableMessage = "Shoko Server is currently unavailable. Airing data will return when the connection is restored.";

    public static SectionAvailability Availability(ShokoMetadataService shoko)
    {
        return shoko.IsConfigured() ? SectionAvailability.Ok : SectionAvailability.Unavailable(NotConfiguredMessage);
    }

    /// <summary>
    /// Card for an anime that is not in the Jellyfin library. Artwork is served through the
    /// shokohome Shoko image proxy.
    /// </summary>
    public static HomeCard ExternalCard(ShokoSeasonAnime anime)
    {
        var posterUid = anime.Poster is { Available: true, Disabled: false } poster ? poster.UID : (Guid?)null;

        return new HomeCard
        {
            Key = "anidb:" + anime.ID.ToString(CultureInfo.InvariantCulture),
            Title = anime.Title,
            Subtitle = anime.Studios.Count > 0 ? anime.Studios[0].Name : anime.Type,
            Overview = anime.Overview,
            ImageUrl = posterUid is { } uid ? "Shokohome/Images/shoko/" + uid.ToString("D") : null,
            InLibrary = false,
            Badge = anime.Type,
            Tags = anime.Tags.Take(4).Select(t => t.Name).Where(n => n.Length > 0).ToList(),
            TotalEpisodes = anime.EpisodeCount,
            Source = "shoko",
            ItemType = anime.Type,
            IsPlayable = false
        };
    }

    /// <summary>
    /// Sort key for an anime's next airing: reliable instant, else date-only midnight, else max.
    /// </summary>
    public static DateTimeOffset SortKey(ShokoEpisodeAiring? airing)
    {
        return airing is not null && AiringTime.StartKey(airing) is { } key ? key : DateTimeOffset.MaxValue;
    }
}
