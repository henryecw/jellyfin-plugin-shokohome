using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// One list of "what to watch next": in-progress items (Continue Watching) and the next episode
/// of followed series (Jellyfin Next Up / Next Episodes) are merged into a single list, one entry
/// per series. In-progress items win when a series appears in both lists.
///
/// Ordering is interleaved by recency: in-progress items are keyed by when the user last watched
/// them, next-episode entries by when the episode was added to the library. A newly added episode
/// of a followed series therefore rises above older watch activity, as requested.
/// </summary>
public sealed class ContinueWatchingSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("includeNextUp", "Include next episodes", true, "Add the next episode of series you follow (Jellyfin Next Up) to this list. When a series has an in-progress episode, that episode is shown instead."),
        SectionOption.Bool("hideCompleted", "Hide completed items", true, "Skip items that are already marked as watched."),
        SectionOption.Bool("includeMovies", "Include movies", true, "Include partially watched anime movies."),
        SectionOption.Bool("animeOnly", "Anime only", true, "Hide non-anime media from this section.")
    };

    private readonly JellyfinLibraryService _library;

    public ContinueWatchingSection(JellyfinLibraryService library)
    {
        _library = library;
    }

    public override string Id => "continue-watching";

    public override string DefaultTitle => "Continue Watching";

    public override string Description => "What to watch next: in-progress anime and the next episode of series you follow, merged into one list.";

    public override string DefaultDisplayMode => DisplayModes.Landscape;

    public override int DefaultLimit => 12;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        var includeNextUp = request.Options.GetBool("includeNextUp", true);
        var hideCompleted = request.Options.GetBool("hideCompleted", true);
        var includeMovies = request.Options.GetBool("includeMovies", true);
        var animeOnly = request.Options.GetBool("animeOnly", true);

        var fetchLimit = Math.Clamp(request.Limit * 6, 60, 300);
        var entries = new List<Entry>();
        var seenItems = new HashSet<Guid>();
        var seenSeries = new HashSet<Guid>();

        // 1. In-progress items (resume). Keyed by the last time the user watched them.
        foreach (var item in _library.GetResumeItems(request.User, fetchLimit, includeMovies))
        {
            var dto = _library.GetDto(item, request.User);
            if (hideCompleted && dto.UserData?.Played == true)
            {
                continue;
            }

            if (animeOnly && !_library.IsAnime(item))
            {
                continue;
            }

            var card = JellyfinLibraryService.MapCard(item, dto);
            entries.Add(new Entry(card, SortKey(dto.UserData?.LastPlayedDate ?? dto.DateCreated)));
            seenItems.Add(item.Id);
            seenSeries.Add(SeriesKey(item));
        }

        // 2. Next episodes of followed series that have no in-progress item. Keyed by the date the
        //    episode was added to the library so newly added episodes surface at the top.
        if (includeNextUp)
        {
            var scope = _library.GetScopedLibraryIds(request.User).ToHashSet();
            if (scope.Count > 0)
            {
                foreach (var item in _library.GetNextUpItems(request.User, fetchLimit))
                {
                    if (item.IsVirtualItem || !_library.IsInScope(item, scope))
                    {
                        continue;
                    }

                    if (!seenItems.Add(item.Id) || seenSeries.Contains(SeriesKey(item)))
                    {
                        continue;
                    }

                    if (animeOnly && !_library.IsAnime(item))
                    {
                        continue;
                    }

                    var dto = _library.GetDto(item, request.User);
                    var card = JellyfinLibraryService.MapCard(item, dto);
                    card.Badge = "Next up";
                    entries.Add(new Entry(card, SortKey(dto.DateCreated)));
                    seenSeries.Add(SeriesKey(item));
                }
            }
        }

        // Interleave both kinds by recency and apply the configured limit.
        var cards = entries
            .OrderByDescending(e => e.SortKey)
            .ThenBy(e => e.Card.Title, StringComparer.OrdinalIgnoreCase)
            .Take(request.Limit)
            .Select(e => e.Card)
            .ToList();

        return Task.FromResult(Ok(request, cards));
    }

    /// <summary>
    /// Deduplication key: episodes of one series share the series id; anything else (movies) uses
    /// its own id so it never collides with an episode's series.
    /// </summary>
    private static Guid SeriesKey(BaseItem item)
    {
        return item is Episode { SeriesId: var seriesId } && seriesId != Guid.Empty ? seriesId : item.Id;
    }

    private static DateTimeOffset SortKey(DateTime? value)
    {
        return value is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)) : DateTimeOffset.MinValue;
    }

    private sealed record Entry(HomeCard Card, DateTimeOffset SortKey);
}
