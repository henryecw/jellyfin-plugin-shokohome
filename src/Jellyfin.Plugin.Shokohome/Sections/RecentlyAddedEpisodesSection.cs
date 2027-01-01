using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;

namespace Jellyfin.Plugin.Shokohome.Sections;

public sealed class RecentlyAddedEpisodesSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("animeOnly", "Anime only", true, "Hide episodes that do not belong to anime series.")
    };

    private readonly JellyfinLibraryService _library;

    public RecentlyAddedEpisodesSection(JellyfinLibraryService library)
    {
        _library = library;
    }

    public override string Id => "recently-added-episodes";

    public override string DefaultTitle => "Recently Added Episodes";

    public override string Description => "Newly added anime episodes in your libraries, newest first.";

    public override string DefaultDisplayMode => DisplayModes.Landscape;

    public override int DefaultLimit => 16;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        var animeOnly = request.Options.GetBool("animeOnly", true);
        var fetchLimit = Math.Clamp(request.Limit * 8, 80, 400);
        var items = _library.GetRecentlyAddedEpisodes(request.User, fetchLimit);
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
