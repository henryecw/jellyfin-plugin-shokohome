using Jellyfin.Plugin.Shokohome.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.Api;

/// <summary>
/// Serves the plugin's embedded frontend assets. The assets contain no secrets; they are
/// versioned by query string in the injected tags.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("Shokohome/web")]
public sealed class ShokohomeWebController : ControllerBase
{
    private readonly ILogger<ShokohomeWebController> _logger;

    public ShokohomeWebController(ILogger<ShokohomeWebController> logger)
    {
        _logger = logger;
    }

    [HttpGet("{file}")]
    public IActionResult GetAsset([FromRoute] string file)
    {
        var asset = EmbeddedAssets.GetWebAsset(file);
        if (asset is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=3600";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(asset.Value.Bytes, asset.Value.ContentType);
    }
}
