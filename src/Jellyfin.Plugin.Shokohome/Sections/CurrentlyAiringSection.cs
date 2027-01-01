using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// Anime of the currently airing season from Shoko's season chart. Library items are matched by
/// provider IDs; external entries are discovery-only cards without Jellyfin playback.
/// </summary>
public sealed class CurrentlyAiringSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("libraryOnly", "Library only", true, "Only show anime that are in your Jellyfin library. Disable to include external seasonal anime as discovery entries."),
        SectionOption.Bool("showNextEpisode", "Show next episode", true, "Show the next episode number for each anime."),
        SectionOption.Bool("showCountdown", "Show countdown", true, "Show a countdown when Shoko has a reliable broadcast or streaming time. Date-only AniDB entries never get a countdown.")
    };

    private readonly ShokoMetadataService _shoko;
    private readonly ShokoLibraryIndexService _indexService;
    private readonly JellyfinLibraryService _library;

    public CurrentlyAiringSection(ShokoMetadataService shoko, ShokoLibraryIndexService indexService, JellyfinLibraryService library)
    {
        _shoko = shoko;
        _indexService = indexService;
        _library = library;
    }

    public override string Id => "currently-airing";

    public override string DefaultTitle => "Currently Airing";

    public override string Description => "Anime airing in the current season, with next episode information.";

    public override string DefaultDisplayMode => DisplayModes.Landscape;

    public override int DefaultLimit => 16;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionAvailability> GetAvailabilityAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(ShokoSectionHelpers.Availability(_shoko));
    }

    public override async Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        if (!_shoko.IsConfigured())
        {
            return Unavailable(request, ShokoSectionHelpers.NotConfiguredMessage);
        }

        var current = await _shoko.GetCurrentSeasonAsync(cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return Unavailable(request, ShokoSectionHelpers.UnavailableMessage);
        }

        var season = current.Value;
        var viewMore = $"seasons:{season.Year}:{ShokoSeason.Normalize(season.Season)}";
        var chart = await _shoko.GetSeasonAsync(season, cancellationToken).ConfigureAwait(false);
        if (chart is null)
        {
            return Unavailable(request, ShokoSectionHelpers.UnavailableMessage, viewMore);
        }

        var libraryOnly = request.Options.GetBool("libraryOnly", true);
        var showNextEpisode = request.Options.GetBool("showNextEpisode", true);
        var showCountdown = request.Options.GetBool("showCountdown", true);
        var index = await _indexService.GetIndexAsync(request.User, cancellationToken).ConfigureAwait(false);

        var candidates = new List<(ShokoSeasonAnime Anime, BaseItem? Item)>();
        foreach (var anime in chart)
        {
            if (anime.Restricted)
            {
                continue;
            }

            var item = index.Find(anime.ShokoID, anime.ID);
            if (libraryOnly && item is null)
            {
                continue;
            }

            candidates.Add((anime, item));
        }

        // Library anime first, then by next airing time (entries without an airing last).
        var ordered = candidates
            .OrderBy(c => c.Item is null ? 1 : 0)
            .ThenBy(c => ShokoSectionHelpers.SortKey(c.Anime.NextAiring))
            .Take(request.Limit)
            .ToList();

        var cards = new List<HomeCard>(ordered.Count);
        foreach (var (anime, item) in ordered)
        {
            var card = item is not null ? _library.ToCard(item, request.User) : ShokoSectionHelpers.ExternalCard(anime);
            card.Source = "shoko";
            card.Badge = anime.Type;

            if (showNextEpisode && anime.NextAiring is { } next)
            {
                AiringTime.ApplyToCard(card, next, showCountdown);
            }

            cards.Add(card);
        }

        return Ok(request, cards, season.ToString(), viewMore);
    }
}
