using Jellyfin.Plugin.Shokohome.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.Shokohome.Anime;

/// <summary>
/// Decides whether a Jellyfin item is anime. Provider IDs come first (written by Shokofin and
/// AniDB metadata plugins), then configured genres/tags, then optional path substrings.
/// </summary>
public static class AnimeClassifier
{
    /// <summary>
    /// Provider ID keys considered authoritative markers of anime metadata.
    /// </summary>
    public static readonly IReadOnlyList<string> AnimeProviderIdKeys = new[]
    {
        "AniDB",
        "Shoko Series",
        "Shoko Episode",
        "Shoko Group"
    };

    /// <summary>
    /// Checks an item. Episodes additionally consult their series when a lookup is supplied.
    /// </summary>
    public static bool IsAnime(BaseItem? item, AnimeIdentificationOptions options, Func<Guid, BaseItem?>? seriesLookup = null)
    {
        if (item is null || options is null)
        {
            return false;
        }

        if (MatchesOwnMetadata(item, options))
        {
            return true;
        }

        if (item is Episode { SeriesId: var seriesId } && seriesId != Guid.Empty && seriesLookup is not null)
        {
            var series = seriesLookup(seriesId);
            if (series is not null && MatchesOwnMetadata(series, options))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks only the item's own metadata (no series lookup).
    /// </summary>
    public static bool MatchesOwnMetadata(BaseItem item, AnimeIdentificationOptions options)
    {
        if (options.UseProviderIds && HasAnimeProviderId(item.ProviderIds))
        {
            return true;
        }

        if (options.UseGenreTags && HasAnimeGenreOrTag(item, options))
        {
            return true;
        }

        if (options.UsePathPatterns && MatchesPath(item.Path, options))
        {
            return true;
        }

        return false;
    }

    public static bool HasAnimeProviderId(IReadOnlyDictionary<string, string>? providerIds)
    {
        if (providerIds is null || providerIds.Count == 0)
        {
            return false;
        }

        foreach (var key in AnimeProviderIdKeys)
        {
            foreach (var pair in providerIds)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasAnimeGenreOrTag(BaseItem item, AnimeIdentificationOptions options)
    {
        if (options.GenreTags is null || options.GenreTags.Count == 0)
        {
            return false;
        }

        foreach (var wanted in options.GenreTags)
        {
            if (string.IsNullOrWhiteSpace(wanted))
            {
                continue;
            }

            if (Contains(item.Genres, wanted) || Contains(item.Tags, wanted))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(string[]? values, string wanted)
    {
        if (values is null)
        {
            return false;
        }

        foreach (var value in values)
        {
            if (string.Equals(value, wanted, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesPath(string? path, AnimeIdentificationOptions options)
    {
        if (string.IsNullOrEmpty(path) || options.PathPatterns is null || options.PathPatterns.Count == 0)
        {
            return false;
        }

        foreach (var pattern in options.PathPatterns)
        {
            if (!string.IsNullOrWhiteSpace(pattern) && path.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
