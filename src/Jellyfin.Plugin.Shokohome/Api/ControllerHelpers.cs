using System.Security.Claims;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Shokohome.Api;

internal static class ControllerHelpers
{
    /// <summary>
    /// Claim type Jellyfin's authentication handler puts the authenticated user id in.
    /// </summary>
    public const string UserIdClaimType = "Jellyfin-UserId";

    public static Guid GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirst(UserIdClaimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : Guid.Empty;
    }

    /// <summary>
    /// Resolves the authenticated user from the request context. Never from request parameters.
    /// </summary>
    public static User? GetCurrentUser(this ClaimsPrincipal principal, IUserManager userManager)
    {
        var id = principal.GetUserId();
        return id == Guid.Empty ? null : userManager.GetUserById(id);
    }
}
