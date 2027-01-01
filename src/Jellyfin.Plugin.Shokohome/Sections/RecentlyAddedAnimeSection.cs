using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;

namespace Jellyfin.Plugin.Shokohome.Sections;

public sealed class RecentlyAddedAnimeSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("includeSeries", "Include series", true, "Show recently added anime series."),
        SectionOption.Bool("includeMovies", "Include movies", true, "Show recently added anime movies and OVAs."),
        SectionOption.Bool("animeOnly", "Anime only", true, "Hide media that is not identified as anime.")
    };

    private readonly JellyfinLibraryService _library;

    public RecentlyAddedAnimeSection(JellyfinLibraryService library)
    {
        _library = library;
    }

    public override string Id => "recently-added-anime";

    public override string DefaultTitle => "Recently Added Anime";

    public override string Description => "Recently added anime series and movies.";

    public override string DefaultDisplayMode => DisplayModes.Poster;

    public override int DefaultLimit => 16;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        var includeSeries = request.Options.GetBool("includeSeries", true);
        var includeMovies = request.Options.GetBool("includeMovies", true);
        var animeOnly = request.Options.GetBool("animeOnly", true);

        var fetchLimit = Math.Clamp(request.Limit * 8, 80, 400);
        var items = _library.GetRecentlyAddedShows(request.User, fetchLimit, includeSeries, includeMovies);
        var cards = new List<HomeCard>();

        foreach (var item in items)
        {
            if (cards.Count >= request.Limit)
            {
                break;
            }

            if (animeOnly && !_library.IsAnime(item))
            {
                continue;
            }

            cards.Add(_library.ToCard(item, request.User));
        }

        return Task.FromResult(Ok(request, cards));
    }
}
