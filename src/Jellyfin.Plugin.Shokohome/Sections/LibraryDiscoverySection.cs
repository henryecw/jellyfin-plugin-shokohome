using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// Deterministic, library-metadata-only discovery: random, unwatched, top rated or recently watched
/// anime, optionally filtered by genre or studio. No external recommendation service is involved.
/// </summary>
public sealed class LibraryDiscoverySection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Select(
            "mode",
            "Mode",
            "random",
            new[]
            {
                new SectionOptionChoice("random", "Random anime"),
                new SectionOptionChoice("unwatched", "Unwatched anime"),
                new SectionOptionChoice("top-rated", "Highly rated anime"),
                new SectionOptionChoice("recently-watched", "Recently watched anime")
            },
            "How candidates are chosen from your libraries."),
        SectionOption.Text("genre", "Genre filter", string.Empty, "Optional Jellyfin genre, e.g. Action."),
        SectionOption.Text("studio", "Studio filter", string.Empty, "Optional Jellyfin studio name."),
        SectionOption.Bool("animeOnly", "Anime only", true, "Hide media that is not identified as anime.")
    };

    private readonly JellyfinLibraryService _library;

    public LibraryDiscoverySection(JellyfinLibraryService library)
    {
        _library = library;
    }

    public override string Id => "library-discovery";

    public override string DefaultTitle => "Discover Anime";

    public override string Description => "Random, unwatched, highly rated or recently watched anime from your libraries.";

    public override string DefaultDisplayMode => DisplayModes.Poster;

    public override int DefaultLimit => 12;

    public override bool EnabledByDefault => false;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        var mode = request.Options.GetChoice("mode", "random", "random", "unwatched", "top-rated", "recently-watched");
        var genre = request.Options.GetString("genre").Trim();
        var studio = request.Options.GetString("studio").Trim();
        var animeOnly = request.Options.GetBool("animeOnly", true);

        var fetchLimit = Math.Clamp(request.Limit * 20, 200, 500);
        var candidates = _library.GetDiscoveryCandidates(request.User, mode, genre.Length > 0 ? genre : null, fetchLimit);

        IEnumerable<MediaBrowser.Controller.Entities.BaseItem> filtered = candidates;
        if (studio.Length > 0)
        {
            filtered = filtered.Where(i => i.Studios is not null && i.Studios.Any(s => string.Equals(s, studio, StringComparison.OrdinalIgnoreCase)));
        }

        if (animeOnly)
        {
            filtered = filtered.Where(_library.IsAnime);
        }

        var pool = filtered.ToList();
        if (mode is "random" or "unwatched")
        {
            Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pool));
        }

        var cards = pool.Take(request.Limit).Select(item => _library.ToCard(item, request.User)).ToList();
        return Task.FromResult(Ok(request, cards));
    }
}
