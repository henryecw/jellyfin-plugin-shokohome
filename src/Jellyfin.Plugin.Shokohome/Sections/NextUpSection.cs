using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;

namespace Jellyfin.Plugin.Shokohome.Sections;

/// <summary>
/// Jellyfin's own Next Up computation (next episode of series the user is watching), optionally
/// restricted to anime. Preserves an established Jellyfin feature on the new homepage.
/// </summary>
public sealed class NextUpSection : SectionProviderBase
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("animeOnly", "Anime only", true, "Hide non-anime series from this section.")
    };

    private readonly JellyfinLibraryService _library;

    public NextUpSection(JellyfinLibraryService library)
    {
        _library = library;
    }

    public override string Id => "next-up";

    public override string DefaultTitle => "Next Up";

    public override string Description => "The next episode of series you are watching, calculated by Jellyfin.";

    public override string DefaultDisplayMode => DisplayModes.Landscape;

    public override int DefaultLimit => 12;

    /// <summary>
    /// Optional section: Next Up entries are part of Continue Watching by default. This standalone
    /// provider remains available for administrators who want a separate row.
    /// </summary>
    public override bool EnabledByDefault => false;

    public override IReadOnlyList<SectionOptionDefinition> Options => Definitions;

    public override Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken)
    {
        var animeOnly = request.Options.GetBool("animeOnly", true);
        var scope = _library.GetScopedLibraryIds(request.User).ToHashSet();
        if (scope.Count == 0)
        {
            return Task.FromResult(Ok(request, Array.Empty<HomeCard>()));
        }

        var candidates = _library.GetNextUpItems(request.User, Math.Clamp(request.Limit * 6, 60, 300));
        var cards = new List<HomeCard>();

        foreach (var item in candidates)
        {
            if (cards.Count >= request.Limit)
            {
                break;
            }

            if (!_library.IsInScope(item, scope))
            {
                continue;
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
