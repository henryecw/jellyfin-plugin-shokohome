using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// Anime with a new season, sequel or continuation airing now or scheduled for the next season.
/// Classification uses Shoko's season chart:
///  - a series whose start season is earlier than the season it airs in is a continuation;
///  - a series starting in the season is a returning series only when Shoko/AniDB relations
///    (Prequel / MainStory / FullStory) connect it to an earlier series in the library.
/// This avoids treating unrelated new anime as returning.
/// </summary>
public sealed class ReturningSeriesSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("libraryOnly", "Library only", true, "Only show returning series that are in your Jellyfin library."),
        SectionOption.Bool("showNextEpisode", "Show next episode", true, "Show the next episode number and air date."),
        SectionOption.Bool("showCountdown", "Show countdown", true, "Show a countdown when a reliable time is known."),
        SectionOption.Bool("showPreviousSeason", "Show previous season", true, "Show the related previous series as context when Shoko relations identify one in your library.")
    };

    private readonly ShokoMetadataService _shoko;
    private readonly ShokoLibraryIndexService _indexService;
    private readonly JellyfinLibraryService _library;

    public ReturningSeriesSection(ShokoMetadataService shoko, ShokoLibraryIndexService indexService, JellyfinLibraryService library)
    {
        _shoko = shoko;
        _indexService = indexService;
        _library = library;
    }

    public override string Id => "returning-series";

    public override string DefaultTitle => "Returning Series";

    public override string Description => "Sequel seasons and continuing series airing now or starting next season.";

    public override string DefaultDisplayMode => DisplayModes.Poster;

    public override int DefaultLimit => 12;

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

        var next = await _shoko.GetNextSeasonAsync(cancellationToken).ConfigureAwait(false);
        var charts = new List<(ShokoSeason Season, IReadOnlyList<ShokoSeasonAnime> Chart)>();
        var seenSeasons = new HashSet<int>();
        foreach (var season in new[] { current.Value, next })
        {
            if (!seenSeasons.Add(season.Order))
            {
                continue;
            }

            var chart = await _shoko.GetSeasonAsync(season, cancellationToken).ConfigureAwait(false);
            if (chart is not null)
            {
                charts.Add((season, chart));
            }
        }

        if (charts.Count == 0)
        {
            return Unavailable(request, ShokoSectionHelpers.UnavailableMessage);
        }

        var libraryOnly = request.Options.GetBool("libraryOnly", true);
        var showNextEpisode = request.Options.GetBool("showNextEpisode", true);
        var showCountdown = request.Options.GetBool("showCountdown", true);
        var showPreviousSeason = request.Options.GetBool("showPreviousSeason", true);
        var index = await _indexService.GetIndexAsync(request.User, cancellationToken).ConfigureAwait(false);

        var candidates = new List<(ShokoSeasonAnime Anime, ShokoSeason Season, BaseItem? Item, string? PreviousTitle)>();
        var seenAnime = new HashSet<int>();

        foreach (var (season, chart) in charts)
        {
            foreach (var anime in chart)
            {
                if (anime.Restricted || !seenAnime.Add(anime.ID))
                {
                    continue;
                }

                var item = index.Find(anime.ShokoID, anime.ID);
                if (libraryOnly && item is null)
                {
                    continue;
                }

                var startedEarlier = ReturningRules.StartedEarlier(anime.StartSeason, season);
                var isReturning = startedEarlier;
                string? previousTitle = null;

                if ((!isReturning || showPreviousSeason) && anime.ShokoID is int shokoSeriesId)
                {
                    var relations = await _shoko.GetRelationsAsync(shokoSeriesId, cancellationToken).ConfigureAwait(false);
                    if (relations is not null)
                    {
                        isReturning = ReturningRules.IsReturning(startedEarlier, relations, relatedIds => index.FindRelated(relatedIds) is not null);
                        foreach (var relation in relations)
                        {
                            if (!ReturningRules.IsPriorRelation(relation.Type))
                            {
                                continue;
                            }

                            var related = index.FindRelated(relation.RelatedIDs);
                            if (related is not null)
                            {
                                previousTitle = related.Name;
                                break;
                            }
                        }
                    }
                }

                if (!isReturning)
                {
                    continue;
                }

                candidates.Add((anime, season, item, showPreviousSeason ? previousTitle : null));
            }
        }

        var ordered = candidates
            .OrderBy(c => c.Item is null ? 1 : 0)
            .ThenBy(c => ShokoSectionHelpers.SortKey(c.Anime.NextAiring))
            .Take(request.Limit)
            .ToList();

        var cards = new List<HomeCard>(ordered.Count);
        foreach (var (anime, season, item, previousTitle) in ordered)
        {
            var card = item is not null ? _library.ToCard(item, request.User) : ShokoSectionHelpers.ExternalCard(anime);
            card.Subtitle = season.ToString();
            card.Note = previousTitle is not null ? $"Continues after \u201c{previousTitle}\u201d" : null;

            if (showNextEpisode && anime.NextAiring is { } nextAiring)
            {
                AiringTime.ApplyToCard(card, nextAiring, showCountdown);
            }

            card.Badge = "Returning";
            cards.Add(card);
        }

        return Ok(request, cards, current.Value.ToString(), "seasons");
    }
}
