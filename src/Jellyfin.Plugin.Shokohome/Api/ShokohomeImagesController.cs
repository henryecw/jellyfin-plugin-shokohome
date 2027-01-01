using Jellyfin.Plugin.Shokohome.Shoko;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Shokohome.Api;

/// <summary>
/// Proxies Shoko artwork through Jellyfin so the browser never talks to Shoko directly and the
/// Shoko API key never leaves the server. Only GUID image ids are accepted.
/// </summary>
[Authorize]
[ApiController]
[Route("Shokohome/Images")]
public sealed class ShokohomeImagesController : ControllerBase
{
    private readonly ShokoMetadataService _shoko;

    public ShokohomeImagesController(ShokoMetadataService shoko)
    {
        _shoko = shoko;
    }

    [HttpGet("shoko/{imageId:guid}")]
    public async Task<IActionResult> GetShokoImage([FromRoute] Guid imageId, CancellationToken cancellationToken)
    {
        var payload = await _shoko.GetImageAsync(imageId, cancellationToken).ConfigureAwait(false);
        if (payload is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=3600";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(payload.Bytes, payload.ContentType);
    }
}
