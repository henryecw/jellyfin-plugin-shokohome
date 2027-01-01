using System.Runtime.InteropServices;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// Composes the homepage for a user: the effective layout, the optional hero and per-section
/// data. Section failures are contained: one failing section never breaks the homepage.
/// </summary>
public sealed class HomeService
{
    private readonly HomeLayoutService _layout;
    private readonly JellyfinLibraryService _library;
    private readonly ShokoMetadataService _shoko;
    private readonly IPluginConfigurationProvider _config;
    private readonly TimeProvider _time;
    private readonly ILogger<HomeService> _logger;

    public HomeService(
        HomeLayoutService layout,
        JellyfinLibraryService library,
        ShokoMetadataService shoko,
        IPluginConfigurationProvider config,
        ILogger<HomeService> logger,
        TimeProvider? timeProvider = null)
    {
        _layout = layout;
        _library = library;
        _shoko = shoko;
        _config = config;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
    }

    public async Task<HomeDto> GetHomeAsync(User user, CancellationToken cancellationToken)
    {
        var config = _config.GetConfiguration();
        if (!config.HomepageEnabled)
        {
            return new HomeDto { HomepageEnabled = false };
        }

        var enabled = _layout.ResolveEnabled(config);
        var sections = enabled
            .Select(s => new SectionDescriptorDto
            {
                Id = s.Provider.Id,
                Title = s.Title,
                DisplayMode = s.DisplayMode,
                Limit = s.Limit
            })
            .ToList();

        var heroes = config.HeroEnabled
            ? await BuildHeroesAsync(user, config, cancellationToken).ConfigureAwait(false)
            : new List<HeroCard>();

        var shokoConfigured = _shoko.IsConfigured(config);
        var current = await _shoko.GetCurrentSeasonAsync(cancellationToken).ConfigureAwait(false)
            ?? ShokoSeason.FromDate(_time.GetUtcNow());

        return new HomeDto
        {
            HomepageEnabled = true,
            HeroEnabled = config.HeroEnabled,
            Sections = sections,
            Heroes = heroes,
            CurrentSeason = current.ToString(),
            ShokoConfigured = shokoConfigured,
            ShokoAvailable = _shoko.GetStatus().IsAvailable
        };
    }

    /// <summary>
    /// Returns the section result, or null when the section is unknown or disabled.
    /// </summary>
    public async Task<SectionResult?> GetSectionAsync(User user, string sectionId, CancellationToken cancellationToken)
    {
        var config = _config.GetConfiguration();
        if (!config.HomepageEnabled)
        {
            return null;
        }

        var section = _layout.Find(config, sectionId);
        if (section is null || !section.Enabled)
        {
            return null;
        }

        try
        {
            var availability = await section.Provider.GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
            if (!availability.Available)
            {
                return SectionResult.Unavailable(
                    section.Provider.Id,
                    section.Title,
                    section.DisplayMode,
                    availability.Reason ?? "This section is currently unavailable.");
            }

            return await section.Provider.GetDataAsync(section.CreateRequest(user), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Section {SectionId} failed for user {UserId}.", section.Provider.Id, user.Id);
            return SectionResult.Error(section.Provider.Id, section.Title, section.DisplayMode, "This section could not be loaded right now.");
        }
    }

    public async Task<StatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var config = _config.GetConfiguration();
        var current = await _shoko.GetCurrentSeasonAsync(cancellationToken).ConfigureAwait(false) ?? ShokoSeason.FromDate(_time.GetUtcNow());

        return new StatusDto
        {
            HomepageEnabled = config.HomepageEnabled,
            ShokoConfigured = _shoko.IsConfigured(config),
            ShokoAvailable = _shoko.GetStatus().IsAvailable,
            CurrentSeason = current.ToString(),
            EnabledSections = _layout.ResolveEnabled(config).Count,
            PluginVersion = Plugin.GetCurrentPluginVersion()
        };
    }

    private async Task<List<HeroCard>> BuildHeroesAsync(User user, PluginConfiguration config, CancellationToken cancellationToken)
    {
        var source = ConfigurationValidator.NormalizeHeroSource(config.HeroSource);
        var poolSize = Math.Clamp(config.HeroLimit, 1, 10);
        var max = config.HeroRotate ? poolSize : 1;

        // Continue-watching items are always loaded: they decide the resume targets for hero buttons.
        var resume = _library.GetResumeItems(user, 24, includeMovies: true);

        List<BaseItem> candidates;
        switch (source)
        {
            case "latest-aired":
                candidates = BuildLatestAiredCandidates(user, cancellationToken);
                break;
            case "top-rated":
                candidates = AnimeOnly(_library.GetDiscoveryCandidates(user, "top-rated", null, 60));
                break;
            case "recently-added":
                candidates = AnimeOnly(_library.GetRecentlyAddedShows(user, 60, includeSeries: true, includeMovies: true));
                break;
            case "random":
                candidates = AnimeOnly(_library.GetDiscoveryCandidates(user, "random", null, 160));
                Random.Shared.Shuffle(CollectionsMarshal.AsSpan(candidates));
                break;
            default:
                candidates = BuildAutoCandidates(user, resume, max);
                if (config.HeroRotate)
                {
                    Random.Shared.Shuffle(CollectionsMarshal.AsSpan(candidates));
                }

                break;
        }

        var heroes = new List<HeroCard>();
        foreach (var item in candidates.Take(max))
        {
            var hero = await BuildHeroAsync(item, resume, user, cancellationToken).ConfigureAwait(false);
            if (hero is not null)
            {
                heroes.Add(hero);
            }
        }

        return heroes;
    }

    /// <summary>
    /// Default hero: series the user is watching, then the highest rated anime in the library.
    /// </summary>
    private List<BaseItem> BuildAutoCandidates(User user, IReadOnlyList<BaseItem> resume, int max)
    {
        var seen = new HashSet<Guid>();
        var candidates = new List<BaseItem>();

        foreach (var item in resume)
        {
            var target = ResolveHeroTarget(item);
            if (target is not null && seen.Add(target.Id) && _library.IsAnime(target))
            {
                candidates.Add(target);
            }
        }

        if (candidates.Count < max)
        {
            foreach (var item in _library.GetDiscoveryCandidates(user, "top-rated", null, 24))
            {
                if (seen.Add(item.Id) && _library.IsAnime(item))
                {
                    candidates.Add(item);
                }
            }
        }

        return candidates;
    }

    /// <summary>
    /// Seasons that premiered within the last year, newest first, mapped to their series.
    /// </summary>
    private List<BaseItem> BuildLatestAiredCandidates(User user, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var since = _time.GetUtcNow().UtcDateTime.AddDays(-365);
        var seen = new HashSet<Guid>();
        var candidates = new List<BaseItem>();

        foreach (var season in _library.GetLatestAiredSeasons(user, since, 80))
        {
            if (season is not Season tvSeason || tvSeason.SeriesId == Guid.Empty)
            {
                continue;
            }

            var series = _library.GetItem(tvSeason.SeriesId);
            if (series is not null && seen.Add(series.Id) && _library.IsAnime(series))
            {
                candidates.Add(series);
            }
        }

        return candidates;
    }

    private List<BaseItem> AnimeOnly(IReadOnlyList<BaseItem> items)
    {
        return items.Where(i => _library.IsAnime(i) && i is Series or Movie).ToList();
    }

    private async Task<HeroCard?> BuildHeroAsync(BaseItem item, IReadOnlyList<BaseItem> resume, User user, CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var dto = _library.GetDto(item, user);
        if (dto.ImageTags is null && (dto.BackdropImageTags is null || dto.BackdropImageTags.Length == 0))
        {
            // Without any artwork a hero looks broken; skip the item.
            return null;
        }

        string? primaryTag = null;
        if (dto.ImageTags is not null && dto.ImageTags.TryGetValue(ImageType.Primary, out var tag))
        {
            primaryTag = tag;
        }

        var hero = new HeroCard
        {
            ItemId = dto.Id,
            DetailsItemId = dto.Id,
            Title = dto.Name ?? item.Name,
            Overview = dto.Overview,
            ImageTag = primaryTag,
            BackdropTag = dto.BackdropImageTags?.FirstOrDefault(),
            Subtitle = dto.Genres is { Length: > 0 } ? dto.Genres[0] : dto.Type.ToString(),
            ProductionYear = dto.ProductionYear,
            CommunityRating = dto.CommunityRating,
            Tags = dto.Genres?.Take(4).ToList()
        };

        BaseItem? playable = null;
        string? action = null;

        if (item is Movie)
        {
            playable = item;
            action = (dto.UserData?.PlaybackPositionTicks ?? 0) > 0 ? "resume" : "play";
        }
        else if (item is Series)
        {
            var resumeEpisode = resume.OfType<Episode>().FirstOrDefault(e => e.SeriesId == item.Id);
            if (resumeEpisode is not null)
            {
                playable = resumeEpisode;
                action = "resume";
            }
            else
            {
                var next = _library.GetNextUpForSeries(user, item.Id);
                if (next is not null)
                {
                    playable = next;
                    action = "play";
                }
            }
        }

        if (playable is not null)
        {
            var playDto = _library.GetDto(playable, user);
            hero.PlayItemId = playDto.Id;
            hero.PlayAction = action;
            hero.PlayLabel = action == "resume" ? "Resume" : (item is Movie ? "Play" : "Watch");
            hero.PlaybackPositionTicks = playDto.UserData?.PlaybackPositionTicks ?? 0;
        }

        return hero;
    }

    private BaseItem? ResolveHeroTarget(BaseItem item)
    {
        if (item is Episode episode && episode.SeriesId != Guid.Empty)
        {
            return _library.GetItem(episode.SeriesId);
        }

        return item is Movie ? item : null;
    }
}
