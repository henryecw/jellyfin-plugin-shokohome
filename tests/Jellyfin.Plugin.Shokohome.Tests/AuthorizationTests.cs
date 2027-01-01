using System.Reflection;
using System.Security.Claims;
using Jellyfin.Plugin.Shokohome.Api;
using Jellyfin.Plugin.Shokohome.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class AuthorizationTests
{
    private static AuthorizeAttribute? ControllerAuthorize(Type controller)
    {
        return controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).FirstOrDefault();
    }

    [Theory]
    [InlineData(typeof(ShokohomeHomeController))]
    [InlineData(typeof(ShokohomeCatalogController))]
    [InlineData(typeof(ShokohomeImagesController))]
    public void UserEndpoints_RequireAnAuthenticatedUser_WithoutElevation(Type controller)
    {
        var attribute = ControllerAuthorize(controller);

        Assert.NotNull(attribute);
        Assert.True(string.IsNullOrEmpty(attribute!.Policy));
    }

    [Fact]
    public void AdminController_RequiresElevationPolicy()
    {
        var attribute = ControllerAuthorize(typeof(ShokohomeAdminController));

        Assert.NotNull(attribute);
        Assert.Equal(Policies.RequiresElevation, attribute!.Policy);
        Assert.Equal("RequiresElevation", Policies.RequiresElevation);
    }

    [Theory]
    [InlineData(typeof(ShokohomeHomeController))]
    [InlineData(typeof(ShokohomeCatalogController))]
    [InlineData(typeof(ShokohomeImagesController))]
    public void UserEndpoints_AcceptNoUserIdParameter_SoOnlyTheAuthenticatedUserIsUsed(Type controller)
    {
        foreach (var method in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            foreach (var parameter in method.GetParameters())
            {
                Assert.DoesNotContain("userId", parameter.Name, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void WebAssets_AreAnonymous_ButWhitelistedByFile()
    {
        var controller = typeof(ShokohomeWebController);
        var allowAnonymous = controller.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true);
        Assert.NotEmpty(allowAnonymous);

        // Even though the controller is anonymous, only the two known assets resolve.
        Assert.Null(EmbeddedAssets.GetWebAsset("config.html"));
        Assert.Null(EmbeddedAssets.GetWebAsset("../appsettings.json"));
        Assert.Null(EmbeddedAssets.GetWebAsset(null));
        Assert.NotNull(EmbeddedAssets.GetWebAsset("shokohome.js"));
        Assert.NotNull(EmbeddedAssets.GetWebAsset("shokohome.css"));
    }

    [Fact]
    public void EmbeddedAssets_ContainTheFrontendAndConfigPage()
    {
        var script = EmbeddedAssets.GetWebAsset("shokohome.js");
        var style = EmbeddedAssets.GetWebAsset("shokohome.css");
        var config = EmbeddedAssets.ReadText(EmbeddedAssets.ConfigPageResource);

        Assert.EndsWith("text/javascript; charset=utf-8", script!.Value.ContentType);
        Assert.EndsWith("text/css; charset=utf-8", style!.Value.ContentType);
        var js = System.Text.Encoding.UTF8.GetString(script.Value.Bytes);
        Assert.Contains("Shokohome/Home", js);
        Assert.Contains("emby-itemscontainer", js);
        Assert.DoesNotContain("innerHTML", js);
        Assert.Contains("shokohome-admin", config);
        Assert.Contains("Shokohome/Admin/Config", config);

        // jellyfin-web's dashboard (viewContainer.js) only treats a plugin page as a page view when
        // the HTML contains data-role="page"; without it loadView() throws on view.classList and
        // renders a blank settings page.
        Assert.Contains("data-role=\"page\"", config);
        Assert.Contains("pluginConfigurationPage", config);
        // The page must not look like a jQuery page to jellyfin-web's hasjQuery heuristic.
        Assert.DoesNotContain("$(", config);
        Assert.DoesNotContain("$.", config);
    }

    [Fact]
    public void GetUserId_ParsesJellyfinClaim()
    {
        var id = Guid.NewGuid();
        var principal = Principal(id.ToString("N"));

        Assert.Equal(id, principal.GetUserId());
    }

    [Fact]
    public void GetUserId_WithMissingOrInvalidClaim_ReturnsEmpty()
    {
        Assert.Equal(Guid.Empty, new ClaimsPrincipal(new ClaimsIdentity()).GetUserId());
        Assert.Equal(Guid.Empty, Principal("not-a-guid").GetUserId());
    }

    private static ClaimsPrincipal Principal(string value)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ControllerHelpers.UserIdClaimType, value) }, "test"));
    }
}
