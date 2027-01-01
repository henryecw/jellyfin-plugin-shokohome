using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// Upcoming episodes of anime in the user's library (as opposed to Currently Airing, which can
/// include external seasonal discovery entries). One card per series with its next episode.
/// </summary>
public sealed class NextEpisodesSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("showCountdown", "Show countdown", true, "Show a countdown when a reliable broadcast or streaming time is known."),
        SectionOption.Bool("showDateOnly", "Include date-only entries", true, "Include AniDB air dates that have no known time (shown as a date without countdown).")
    };

    private readonly ShokoMetadataService _shoko;
    private readonly ShokoLibraryIndexService _indexService;
    private readonly JellyfinLibraryService _library;
    private readonly TimeProvider _time;

    public NextEpisodesSection(
        ShokoMetadataService shoko,
        ShokoLibraryIndexService indexService,
        JellyfinLibraryService library,
        TimeProvider? timeProvider = null)
    {
        _shoko = shoko;
        _indexService = indexService;
        _library = library;
        _time = timeProvider ?? TimeProvider.System;
    }

    public override string Id => "next-episodes";

    public override string DefaultTitle => "Next Episodes";

    public override string Description => "Upcoming episodes of anime in your library with air dates and countdowns when reliable times exist.";

    public override string DefaultDisplayMode => DisplayModes.Landscape;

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

        var airings = await _shoko.GetUpcomingAiringsAsync(cancellationToken).ConfigureAwait(false);
        if (airings is null)
        {
            return Unavailable(request, ShokoSectionHelpers.UnavailableMessage);
        }

        var showCountdown = request.Options.GetBool("showCountdown", true);
        var showDateOnly = request.Options.GetBool("showDateOnly", true);
        var now = _time.GetUtcNow();
        var index = await _indexService.GetIndexAsync(request.User, cancellationToken).ConfigureAwait(false);

        var nextByItem = new Dictionary<Guid, (BaseItem Item, ShokoEpisodeAiring Airing, DateTimeOffset Key)>();
        foreach (var airing in airings)
        {
            if (airing.IsDateOnly && !showDateOnly)
            {
                continue;
            }

            if (!AiringTime.IsUpcomingOrAiring(airing, now))
            {
                continue;
            }

            var item = index.Find(airing.IDs.ShokoSeries, airing.IDs.AnidbAnime);
            if (item is null || item.Id == Guid.Empty)
            {
                continue;
            }

            var key = AiringTime.StartKey(airing) ?? DateTimeOffset.MaxValue;
            if (!nextByItem.TryGetValue(item.Id, out var existing) || key < existing.Key)
            {
                nextByItem[item.Id] = (item, airing, key);
            }
        }

        var cards = new List<HomeCard>();
        foreach (var (item, airing, _) in nextByItem.Values.OrderBy(v => v.Key).Take(request.Limit))
        {
            var card = _library.ToCard(item, request.User);
            card.Source = "shoko";
            AiringTime.ApplyToCard(card, airing, showCountdown);
            cards.Add(card);
        }

        return Ok(request, cards, viewMore: "schedule");
    }
}
