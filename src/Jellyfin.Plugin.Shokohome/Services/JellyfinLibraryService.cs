using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Shokohome.Anime;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.TV;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Library;
using MediaBrowser.Model.Querying;
using MediaTypeEnum = Jellyfin.Data.Enums.MediaType;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// All Jellyfin library access used by the homepage. Queries are scoped to the libraries the
/// authenticated user can see and, if configured, to the administrator's included libraries.
/// User-specific state is always computed for the supplied user and never cached.
/// </summary>
public sealed class JellyfinLibraryService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserViewManager _userViewManager;
    private readonly ITVSeriesManager _tvSeriesManager;
    private readonly IDtoService _dtoService;
    private readonly IPluginConfigurationProvider _config;

    public JellyfinLibraryService(
        ILibraryManager libraryManager,
        IUserViewManager userViewManager,
        ITVSeriesManager tvSeriesManager,
        IDtoService dtoService,
        IPluginConfigurationProvider config)
    {
        _libraryManager = libraryManager;
        _userViewManager = userViewManager;
        _tvSeriesManager = tvSeriesManager;
        _dtoService = dtoService;
        _config = config;
    }

    /// <summary>
    /// Library ids visible to the user intersected with the configured included libraries.
    /// An empty array means the user has no accessible (included) library.
    /// </summary>
    public Guid[] GetScopedLibraryIds(User user)
    {
        var configured = _config.GetConfiguration().IncludedLibraries ?? new List<Guid>();
        var views = _userViewManager.GetUserViews(new UserViewQuery { User = user });
        var allowed = new HashSet<Guid>();
        if (views is not null)
        {
            foreach (var view in views)
            {
                allowed.Add(view.Id);
            }
        }

        if (configured.Count > 0)
        {
            allowed.IntersectWith(configured);
        }

        return allowed.ToArray();
    }

    public BaseItem? GetItem(Guid id)
    {
        return id == Guid.Empty ? null : _libraryManager.GetItemById(id);
    }

    /// <summary>
    /// Libraries visible to the user as simple descriptors (for the admin library selector).
    /// </summary>
    public IReadOnlyList<Api.Dto.LibraryDto> GetUserLibraries(User user)
    {
        var views = _userViewManager.GetUserViews(new UserViewQuery { User = user });
        if (views is null)
        {
            return Array.Empty<Api.Dto.LibraryDto>();
        }

        return views
            .Select(v => new Api.Dto.LibraryDto
            {
                Id = v.Id,
                Name = v.Name,
                CollectionType = _libraryManager.GetContentType(v)?.ToString()
            })
            .ToList();
    }

    public bool IsAnime(BaseItem item)
    {
        var options = _config.GetConfiguration().Anime ?? new AnimeIdentificationOptions();
        return AnimeClassifier.IsAnime(item, options, id => _libraryManager.GetItemById(id));
    }

    public bool IsInScope(BaseItem item, HashSet<Guid> scope)
    {
        var folders = _libraryManager.GetCollectionFolders(item);
        if (folders is { Count: > 0 })
        {
            return folders.Any(f => scope.Contains(f.Id));
        }

        return scope.Contains(item.Id);
    }

    /// <summary>
    /// Raw resumable items for the user, newest activity first.
    /// </summary>
    public IReadOnlyList<BaseItem> GetResumeItems(User user, int fetchLimit, bool includeMovies)
    {
        var scope = GetScopedLibraryIds(user);
        if (scope.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IsVirtualItem = false,
            IsFolder = false,
            IsResumable = true,
            MediaTypes = new[] { MediaTypeEnum.Video },
            IncludeItemTypes = includeMovies
                ? new[] { BaseItemKind.Episode, BaseItemKind.Movie }
                : new[] { BaseItemKind.Episode },
            AncestorIds = scope,
            OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.DatePlayed, SortOrder.Descending) },
            Limit = fetchLimit,
            EnableTotalRecordCount = false
        };

        return _libraryManager.GetItemsResult(query).Items ?? Array.Empty<BaseItem>();
    }

    /// <summary>
    /// Next episodes computed by Jellyfin's own TV series manager.
    /// </summary>
    public IReadOnlyList<BaseItem> GetNextUpItems(User user, int fetchLimit)
    {
        var query = new NextUpQuery
        {
            User = user,
            Limit = fetchLimit,
            EnableTotalRecordCount = false
        };

        var dtoOptions = new DtoOptions(false) { EnableImages = false, EnableUserData = true };
        var result = _tvSeriesManager.GetNextUp(query, dtoOptions);
        return (result.Items ?? Array.Empty<BaseItem>()).Where(i => !i.IsVirtualItem).ToList();
    }

    public BaseItem? GetNextUpForSeries(User user, Guid seriesId)
    {
        var query = new NextUpQuery
        {
            User = user,
            SeriesId = seriesId,
            Limit = 1,
            EnableTotalRecordCount = false
        };

        var result = _tvSeriesManager.GetNextUp(query, new DtoOptions(false) { EnableImages = false, EnableUserData = true });
        return result.Items?.FirstOrDefault(i => !i.IsVirtualItem);
    }

    public IReadOnlyList<BaseItem> GetRecentlyAddedEpisodes(User user, int fetchLimit)
    {
        var scope = GetScopedLibraryIds(user);
        if (scope.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IsVirtualItem = false,
            IsFolder = false,
            IncludeItemTypes = new[] { BaseItemKind.Episode },
            AncestorIds = scope,
            OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.DateCreated, SortOrder.Descending) },
            Limit = fetchLimit,
            EnableTotalRecordCount = false
        };

        return _libraryManager.GetItemsResult(query).Items ?? Array.Empty<BaseItem>();
    }

    /// <summary>
    /// Recently added series and/or movies, newest first.
    /// </summary>
    public IReadOnlyList<BaseItem> GetRecentlyAddedShows(User user, int fetchLimit, bool includeSeries, bool includeMovies)
    {
        var scope = GetScopedLibraryIds(user);
        if (scope.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        var types = new List<BaseItemKind>();
        if (includeSeries)
        {
            types.Add(BaseItemKind.Series);
        }

        if (includeMovies)
        {
            types.Add(BaseItemKind.Movie);
        }

        if (types.Count == 0)
        {
            return Array.Empty<BaseItem>();
        }

        // Note: do NOT set IsFolder = false here. Series are folders in Jellyfin's model and
        // would be excluded by that filter; movies are not folders, so no folder filter is needed.
        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IsVirtualItem = false,
            IncludeItemTypes = types.ToArray(),
            AncestorIds = scope,
            OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.DateCreated, SortOrder.Descending) },
            Limit = fetchLimit,
            EnableTotalRecordCount = false
        };

        return _libraryManager.GetItemsResult(query).Items ?? Array.Empty<BaseItem>();
    }

    /// <summary>
    /// All series and movies in scope. Used to build the provider-ID index for Shoko matching.
    /// </summary>
    public IReadOnlyList<BaseItem> GetAllShowsAndMovies(User user)
    {
        var scope = GetScopedLibraryIds(user);
        if (scope.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        // Series are folders in Jellyfin's model; a folder filter would exclude them and break
        // Shoko provider-ID matching, so only the item types are restricted here.
        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IsVirtualItem = false,
            IncludeItemTypes = new[] { BaseItemKind.Series, BaseItemKind.Movie },
            AncestorIds = scope,
            EnableTotalRecordCount = false
        };

        return _libraryManager.GetItemsResult(query).Items ?? Array.Empty<BaseItem>();
    }

    /// <summary>
    /// Candidates for the library discovery section. Filtering to anime and optional genre/studio
    /// happens afterwards so over-fetching can satisfy the requested limit.
    /// </summary>
    public IReadOnlyList<BaseItem> GetDiscoveryCandidates(User user, string mode, string? genre, int fetchLimit)
    {
        var scope = GetScopedLibraryIds(user);
        if (scope.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        // No IsFolder filter: series are folders and would otherwise be excluded.
        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IsVirtualItem = false,
            IncludeItemTypes = new[] { BaseItemKind.Series, BaseItemKind.Movie },
            AncestorIds = scope,
            Limit = fetchLimit,
            EnableTotalRecordCount = false
        };

        if (!string.IsNullOrWhiteSpace(genre))
        {
            query.Genres = new[] { genre.Trim() };
        }

        switch (mode)
        {
            case "unwatched":
                query.IsPlayed = false;
                query.OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.SortName, SortOrder.Ascending) };
                break;
            case "top-rated":
                query.MinCommunityRating = 7.0;
                query.OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.CommunityRating, SortOrder.Descending) };
                break;
            case "recently-watched":
                query.IsPlayed = true;
                query.OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.DatePlayed, SortOrder.Descending) };
                break;
            default:
                query.OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.SortName, SortOrder.Ascending) };
                break;
        }

        return _libraryManager.GetItemsResult(query).Items ?? Array.Empty<BaseItem>();
    }

    /// <summary>
    /// Seasons whose premiere date falls on or after <paramref name="since"/>, newest first.
    /// Used by the "Latest aired seasons" hero source; callers map each season to its series.
    /// </summary>
    public IReadOnlyList<BaseItem> GetLatestAiredSeasons(User user, DateTime sinceUtc, int fetchLimit)
    {
        var scope = GetScopedLibraryIds(user);
        if (scope.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        // No IsFolder filter: seasons are folders in Jellyfin's model.
        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IsVirtualItem = false,
            IncludeItemTypes = new[] { BaseItemKind.Season },
            AncestorIds = scope,
            MinPremiereDate = sinceUtc,
            OrderBy = new (ItemSortBy, SortOrder)[] { (ItemSortBy.PremiereDate, SortOrder.Descending) },
            Limit = fetchLimit,
            EnableTotalRecordCount = false
        };

        return _libraryManager.GetItemsResult(query).Items ?? Array.Empty<BaseItem>();
    }

    public BaseItemDto GetDto(BaseItem item, User user)
    {
        var options = new DtoOptions(false)
        {
            EnableImages = true,
            EnableUserData = true,
            ImageTypeLimit = 1,
            ImageTypes = new[] { ImageType.Primary, ImageType.Backdrop, ImageType.Thumb },
            Fields = new[]
            {
                ItemFields.Overview,
                ItemFields.Genres,
                ItemFields.Studios,
                ItemFields.PrimaryImageAspectRatio,
                ItemFields.Tags,
                ItemFields.DateCreated
            }
        };

        return _dtoService.GetBaseItemDto(item, options, user, null);
    }

    /// <summary>
    /// Maps a Jellyfin item to a homepage card using the item's DTO and user data.
    /// </summary>
    public HomeCard ToCard(BaseItem item, User user, string? badge = null)
    {
        var dto = GetDto(item, user);
        return MapCard(item, dto, badge);
    }

    public static HomeCard MapCard(BaseItem item, BaseItemDto dto, string? badge = null)
    {
        var isEpisode = dto.Type == BaseItemKind.Episode;
        var primaryTag = GetImageTag(dto, ImageType.Primary);
        var backdropTag = dto.BackdropImageTags?.FirstOrDefault();
        var itemType = dto.Type.ToString();
        var mediaType = dto.MediaType.ToString();
        var isVideo = dto.MediaType == MediaTypeEnum.Video;
        var isPlayable = isVideo && (dto.Type == BaseItemKind.Episode || dto.Type == BaseItemKind.Movie);
        var position = dto.UserData?.PlaybackPositionTicks ?? 0;

        var title = isEpisode && !string.IsNullOrWhiteSpace(dto.SeriesName)
            ? dto.SeriesName!
            : dto.Name ?? item.Name;

        return new HomeCard
        {
            Key = dto.Id.ToString("N"),
            ItemId = dto.Id == Guid.Empty ? null : dto.Id,
            Title = title,
            Subtitle = isEpisode ? FormatEpisodeLabel(dto.ParentIndexNumber, dto.IndexNumber) : dto.ProductionYear?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            EpisodeTitle = isEpisode ? dto.Name : null,
            Overview = dto.Overview,
            ImageTag = primaryTag,
            BackdropTag = backdropTag,
            BackdropItemId = backdropTag is not null ? dto.Id : null,
            SeriesItemId = dto.SeriesId,
            SeriesImageTag = dto.SeriesPrimaryImageTag,
            SeriesName = dto.SeriesName,
            Badge = badge,
            InLibrary = true,
            EpisodeNumber = dto.IndexNumber,
            SeasonNumber = dto.ParentIndexNumber,
            PlaybackPositionTicks = position,
            RunTimeTicks = dto.RunTimeTicks,
            PlayedPercentage = dto.UserData?.PlayedPercentage,
            MediaType = mediaType,
            ItemType = itemType,
            IsPlayable = isPlayable,
            PlaybackAction = isPlayable ? (position > 0 && dto.UserData?.Played != true ? "resume" : "play") : null,
            DetailsUrl = "#/details?id=" + dto.Id.ToString("N"),
            CommunityRating = dto.CommunityRating,
            ProductionYear = dto.ProductionYear,
            Source = "jellyfin",
            Tags = dto.Genres,
            TotalEpisodes = null
        };
    }

    public static string? FormatEpisodeLabel(int? season, int? episode)
    {
        var parts = new List<string>();
        if (season is > 0)
        {
            parts.Add("S" + season.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (episode is > 0)
        {
            parts.Add("E" + episode.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return parts.Count > 0 ? string.Join(" ", parts) : null;
    }

    private static string? GetImageTag(BaseItemDto dto, ImageType type)
    {
        if (dto.ImageTags is not null && dto.ImageTags.TryGetValue(type, out var tag) && !string.IsNullOrEmpty(tag))
        {
            return tag;
        }

        return null;
    }
}
