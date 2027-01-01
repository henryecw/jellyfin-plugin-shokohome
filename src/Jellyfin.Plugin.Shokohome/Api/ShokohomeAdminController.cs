using System.Net.Mime;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Services;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Shokohome.Api;

/// <summary>
/// Administrator endpoints. All require Jellyfin's elevated (administrator) policy.
/// </summary>
[Authorize(Policy = Policies.RequiresElevation)]
[ApiController]
[Route("Shokohome/Admin")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class ShokohomeAdminController : ControllerBase
{
    private readonly AdminService _admin;
    private readonly IUserManager _userManager;

    public ShokohomeAdminController(AdminService admin, IUserManager userManager)
    {
        _admin = admin;
        _userManager = userManager;
    }

    /// <summary>
    /// Gets the current configuration, provider schemas, libraries, Shoko status and cache status.
    /// The Shoko API key is never returned; only whether one is stored.
    /// </summary>
    [HttpGet("Config")]
    public async Task<ActionResult<AdminStateDto>> GetConfig(CancellationToken cancellationToken)
    {
        var user = User.GetCurrentUser(_userManager);
        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(await _admin.GetStateAsync(user, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Validates and saves the configuration.
    /// </summary>
    [HttpPut("Config")]
    public async Task<ActionResult<AdminConfigDto>> SaveConfig([FromBody] AdminConfigDto configuration, CancellationToken cancellationToken)
    {
        if (configuration is null)
        {
            return BadRequest(new { error = "invalid_configuration", message = "A configuration document is required." });
        }

        return Ok(await _admin.SaveAsync(configuration, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Resets the homepage configuration to the built-in defaults.
    /// </summary>
    [HttpPost("Config/Reset")]
    public async Task<ActionResult<AdminConfigDto>> ResetConfig()
    {
        return Ok(await _admin.ResetAsync().ConfigureAwait(false));
    }

    /// <summary>
    /// Tests the Shoko connection with the supplied values, or the stored settings when fields
    /// are omitted.
    /// </summary>
    [HttpPost("Shoko/Test")]
    public async Task<ActionResult<ShokoTestResponse>> TestShoko([FromBody] ShokoTestRequest? request, CancellationToken cancellationToken)
    {
        var result = await _admin.TestShokoAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(new ShokoTestResponse { Ok = result.Ok, Message = result.Message });
    }

    /// <summary>
    /// Gets cache statistics.
    /// </summary>
    [HttpGet("Cache")]
    public ActionResult<CacheStatusDto> GetCache()
    {
        return Ok(_admin.GetCacheStatus());
    }

    /// <summary>
    /// Clears cached Shoko and library data and resets the Shoko failure backoff.
    /// </summary>
    [HttpPost("Cache/Refresh")]
    public ActionResult<CacheStatusDto> RefreshCache()
    {
        return Ok(_admin.RefreshCaches());
    }
}
