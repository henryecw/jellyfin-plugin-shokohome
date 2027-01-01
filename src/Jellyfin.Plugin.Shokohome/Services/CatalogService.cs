using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// Builds the Seasonal Anime and Anime Schedule page data from Shoko, annotated with local
/// library availability and artwork. All methods return null when Shoko cannot answer.
/// </summary>
public sealed class CatalogService
{
    private readonly ShokoMetadataService _shoko;
    private readonly ShokoLibraryIndexService _indexService;
    private readonly JellyfinLibraryService _library;
    private readonly TimeProvider _time;

    public CatalogService(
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

    public async Task<SeasonListDto?> GetSeasonsAsync(User user, CancellationToken cancellationToken)
    {
        var seasons = await _shoko.GetSeasonsAsync(cancellationToken).ConfigureAwait(false);
        if (seasons is null)
        {
            return null;
        }

        var current = await _shoko.GetCurrentSeasonAsync(cancellationToken).ConfigureAwait(false);
        var calendar = ShokoSeason.FromDate(_time.GetUtcNow());

        return new SeasonListDto
        {
            CurrentSeason = (current ?? calendar).ToString(),
            CalendarSeason = calendar.ToString(),
            Seasons = seasons
                .Where(s => ShokoSeason.IsValid(s.AnimeSeason))
                .Select(s => new SeasonDto
                {
                    Year = s.Year,
                    Season = ShokoSeason.Normalize(s.AnimeSeason),
                    Count = s.Count,
                    IsCurrent = s.IsCurrent,
                    PosterUrl = ProxyUrl(s.Poster)
                })
                .ToList()
        };
    }

    public async Task<SeasonDetailDto?> GetSeasonAsync(User user, int year, string season, CancellationToken cancellationToken)
    {
        if (year is < 1950 or > 2100 || !ShokoSeason.IsValid(season))
        {
            return null;
        }

        var requested = new ShokoSeason(year, ShokoSeason.Normalize(season));
        var chart = await _shoko.GetSeasonAsync(requested, cancellationToken).ConfigureAwait(false);
        if (chart is null)
        {
            return null;
        }

        var index = await _indexService.GetIndexAsync(user, cancellationToken).ConfigureAwait(false);
        var current = await _shoko.GetCurrentSeasonAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<SeasonAnimeDto>(chart.Count);

        foreach (var anime in chart)
        {
            if (anime.Restricted)
            {
                continue;
            }

            var item = index.Find(anime.ShokoID, anime.ID);
            string? imageTag = null;
            if (item is not null)
            {
                imageTag = PrimaryTag(_library.GetDto(item, user));
            }

            var dto = new SeasonAnimeDto
            {
                AniDbId = anime.ID,
                Title = anime.Title,
                Type = anime.Type,
                Overview = anime.Overview,
                Studios = anime.Studios.Select(s => s.Name).Where(n => n.Length > 0).ToList(),
                Tags = anime.Tags.Select(t => t.Name).Where(n => n.Length > 0).Take(8).ToList(),
                EpisodeCount = anime.EpisodeCount,
                AiringStatus = string.IsNullOrWhiteSpace(anime.AiringStatus) ? "Unknown" : anime.AiringStatus,
                InLibrary = item is not null,
                ItemId = item?.Id,
                ImageTag = imageTag,
                PosterUrl = ProxyUrl(anime.Poster),
                NextEpisodeNumber = anime.NextAiring?.Number
            };

            if (anime.NextAiring is { } next)
            {
                var reliable = AiringTime.ReliableStart(next);
                if (reliable is { } time)
                {
                    dto.NextAirDate = time.ToUniversalTime();
                    dto.IsDateOnly = false;
                }
                else if (next.AirDate is { } date)
                {
                    dto.NextAirDateOnly = date;
                    dto.IsDateOnly = true;
                }
            }

            items.Add(dto);
        }

        return new SeasonDetailDto
        {
            Year = year,
            Season = requested.Season,
            IsCurrent = current.HasValue && current.Value.Order == requested.Order,
            Items = items
        };
    }

    public async Task<ScheduleDto?> GetScheduleAsync(User user, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (to <= from || (to - from) > TimeSpan.FromDays(62))
        {
            return null;
        }

        var airings = await _shoko.GetAiringsAsync(from, to, cancellationToken).ConfigureAwait(false);
        if (airings is null)
        {
            return null;
        }

        var index = await _indexService.GetIndexAsync(user, cancellationToken).ConfigureAwait(false);
        var dtoCache = new Dictionary<Guid, BaseItemDto>();
        var entries = new List<ScheduleEntryDto>(airings.Count);

        foreach (var airing in airings)
        {
            var item = index.Find(airing.IDs.ShokoSeries, airing.IDs.AnidbAnime);
            var entry = new ScheduleEntryDto
            {
                AiringId = airing.ID,
                SeriesTitle = item?.Name ?? (string.IsNullOrWhiteSpace(airing.Series?.Title) ? "Unknown anime" : airing.Series!.Title),
                AniDbAnimeId = airing.IDs.AnidbAnime,
                EpisodeNumber = airing.Number,
                EpisodeTitle = airing.EpisodeTitle,
                IsDateOnly = airing.IsDateOnly,
                AirDateOnly = airing.IsDateOnly ? airing.AirDate : null,
                AiredAt = AiringTime.ReliableStart(airing)?.ToUniversalTime(),
                EndsAt = AiringTime.ReliableEnd(airing)?.ToUniversalTime(),
                IsDelayed = airing.IsDelayed,
                IsEstimated = airing.IsEstimated,
                Source = airing.Source?.Name,
                Channel = airing.Channel?.Name,
                InLibrary = item is not null,
                ItemId = item?.Id,
                PosterUrl = ProxyUrl(airing.Poster)
            };

            if (item is not null)
            {
                if (!dtoCache.TryGetValue(item.Id, out var dto))
                {
                    dto = _library.GetDto(item, user);
                    dtoCache[item.Id] = dto;
                }

                entry.ImageTag = PrimaryTag(dto);
                entry.Overview = dto.Overview;
                entry.Tags = dto.Genres?.Take(4).ToList() ?? new List<string>();
            }

            entries.Add(entry);
        }

        var ordered = entries
            .OrderBy(e => e.AiredAt ?? (e.AirDateOnly is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : DateTimeOffset.MaxValue))
            .ThenBy(e => e.SeriesTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ScheduleDto
        {
            From = from,
            To = to,
            Items = ordered
        };
    }

    private static string? ProxyUrl(ShokoImage? image)
    {
        return image is { Available: true, Disabled: false }
            ? "Shokohome/Images/shoko/" + image.UID.ToString("D")
            : null;
    }

    private static string? PrimaryTag(BaseItemDto dto)
    {
        return dto.ImageTags is not null && dto.ImageTags.TryGetValue(ImageType.Primary, out var tag) && !string.IsNullOrEmpty(tag)
            ? tag
            : null;
    }
}
