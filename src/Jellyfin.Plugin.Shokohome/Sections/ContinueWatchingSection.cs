using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;

namespace Jellyfin.Plugin.Shokohome.Sections;

public sealed class ContinueWatchingSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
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

    public override string Description => "Anime the current user has started but not finished, with resume progress.";

    public override string DefaultDisplayMode => DisplayModes.Landscape;

    public override int DefaultLimit => 12;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        var hideCompleted = request.Options.GetBool("hideCompleted", true);
        var includeMovies = request.Options.GetBool("includeMovies", true);
        var animeOnly = request.Options.GetBool("animeOnly", true);

        var fetchLimit = Math.Clamp(request.Limit * 6, 60, 300);
        var items = _library.GetResumeItems(request.User, fetchLimit, includeMovies);
        var cards = new List<HomeCard>();

        foreach (var item in items)
        {
            if (cards.Count >= request.Limit)
            {
                break;
            }

            var dto = _library.GetDto(item, request.User);
            if (hideCompleted && dto.UserData?.Played == true)
            {
                continue;
            }

            if (animeOnly && !_library.IsAnime(item))
            {
                continue;
            }

            cards.Add(JellyfinLibraryService.MapCard(item, dto));
        }

        return Task.FromResult(Ok(request, cards));
    }
}
