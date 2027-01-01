using System.Net.Mime;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Shokohome.Api;

/// <summary>
/// Homepage endpoints for authenticated users. Every result is computed for the authenticated
/// user only; there is no user id parameter.
/// </summary>
[Authorize]
[ApiController]
[Route("Shokohome/Home")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class ShokohomeHomeController : ControllerBase
{
    private readonly HomeService _home;
    private readonly IUserManager _userManager;

    public ShokohomeHomeController(HomeService home, IUserManager userManager)
    {
        _home = home;
        _userManager = userManager;
    }

    /// <summary>
    /// Gets the homepage layout: enabled sections in order, hero items and catalog status.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<HomeDto>> GetHome(CancellationToken cancellationToken)
    {
        var user = User.GetCurrentUser(_userManager);
        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(await _home.GetHomeAsync(user, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Gets the data of one enabled section for the authenticated user.
    /// </summary>
    [HttpGet("Sections/{sectionId}")]
    public async Task<ActionResult<SectionResult>> GetSection([FromRoute] string sectionId, CancellationToken cancellationToken)
    {
        var user = User.GetCurrentUser(_userManager);
        if (user is null)
        {
            return Unauthorized();
        }

        var result = await _home.GetSectionAsync(user, sectionId, cancellationToken).ConfigureAwait(false);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("Status")]
    public async Task<ActionResult<StatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        return Ok(await _home.GetStatusAsync(cancellationToken).ConfigureAwait(false));
    }
}
