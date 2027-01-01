using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.WebInjection;

/// <summary>
/// Installs the injection middleware in front of the host pipeline, the same way File
/// Transformation does (jellyfin/jellyfin#9095 pattern).
/// </summary>
public sealed class ShokohomeStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.UseMiddleware<ShokohomeInjectionMiddleware>();
            next(app);
        };
    }
}
