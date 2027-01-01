using System.Globalization;
using System.Net.Mime;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Services;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Shokohome.Api;

/// <summary>
/// Seasonal Anime and Anime Schedule page data (Shoko-backed).
/// </summary>
[Authorize]
[ApiController]
[Route("Shokohome/Catalog")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class ShokohomeCatalogController : ControllerBase
{
    private readonly CatalogService _catalog;
    private readonly IUserManager _userManager;

    public ShokohomeCatalogController(CatalogService catalog, IUserManager userManager)
    {
        _catalog = catalog;
        _userManager = userManager;
    }

    /// <summary>
    /// Lists the seasons Shoko knows about, newest first, with the current season flagged.
    /// </summary>
    [HttpGet("Seasons")]
    public async Task<ActionResult<SeasonListDto>> GetSeasons(CancellationToken cancellationToken)
    {
        var user = User.GetCurrentUser(_userManager);
        if (user is null)
        {
            return Unauthorized();
        }

        var result = await _catalog.GetSeasonsAsync(user, cancellationToken).ConfigureAwait(false);
        return result is null ? ShokoUnavailable() : Ok(result);
    }

    /// <summary>
    /// Gets the anime chart of one season.
    /// </summary>
    [HttpGet("Seasons/{year:int}/{season}")]
    public async Task<ActionResult<SeasonDetailDto>> GetSeason([FromRoute] int year, [FromRoute] string season, CancellationToken cancellationToken)
    {
        var user = User.GetCurrentUser(_userManager);
        if (user is null)
        {
            return Unauthorized();
        }

        if (year is < 1950 or > 2100 || !ShokoSeason.IsValid(season))
        {
            return BadRequest(new { error = "invalid_season", message = "Season must be Winter, Spring, Summer or Fall and the year must be between 1950 and 2100." });
        }

        var result = await _catalog.GetSeasonAsync(user, year, season, cancellationToken).ConfigureAwait(false);
        return result is null ? ShokoUnavailable() : Ok(result);
    }

    /// <summary>
    /// Gets airings in a time window. Both bounds must be ISO 8601 date-times with an offset
    /// (for example 2026-10-04T00:00:00+02:00); the window may span at most 62 days.
    /// </summary>
    [HttpGet("Schedule")]
    public async Task<ActionResult<ScheduleDto>> GetSchedule([FromQuery] string? from, [FromQuery] string? to, CancellationToken cancellationToken)
    {
        var user = User.GetCurrentUser(_userManager);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!TryParseOffsetDateTime(from, out var fromDate) || !TryParseOffsetDateTime(to, out var toDate))
        {
            return BadRequest(new { error = "invalid_range", message = "from and to must be ISO 8601 date-times with an offset." });
        }

        if (toDate <= fromDate || (toDate - fromDate) > TimeSpan.FromDays(62))
        {
            return BadRequest(new { error = "invalid_range", message = "The window must be positive and at most 62 days." });
        }

        var result = await _catalog.GetScheduleAsync(user, fromDate, toDate, cancellationToken).ConfigureAwait(false);
        return result is null ? ShokoUnavailable() : Ok(result);
    }

    private static ObjectResult ShokoUnavailable()
    {
        return new ObjectResult(new
        {
            error = "shoko_unavailable",
            message = "Airing data is unavailable because Shoko is not configured or cannot be reached."
        })
        {
            StatusCode = StatusCodes.Status503ServiceUnavailable
        };
    }

    private static bool TryParseOffsetDateTime(string? value, out DateTimeOffset result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        // Require an explicit offset so a local time is never silently interpreted in server time.
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out result)
            && (value.Contains('Z', StringComparison.OrdinalIgnoreCase) || value.Contains('+', StringComparison.Ordinal) || value.LastIndexOf('-') > 10);
    }
}
