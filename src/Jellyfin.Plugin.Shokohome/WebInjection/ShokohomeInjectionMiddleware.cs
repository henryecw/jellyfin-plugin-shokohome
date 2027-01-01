using System.Text;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.WebInjection;

/// <summary>
/// Injects the shokohome loader into the served jellyfin-web entry document. This is the only
/// place where the plugin touches web-client delivery, and it never modifies files on disk:
///  - only GET/HEAD requests for the web root are considered;
///  - only when homepage replacement is enabled;
///  - only 200 text/html responses are transformed; everything else passes through untouched;
///  - any failure falls back to the original response.
/// </summary>
public sealed class ShokohomeInjectionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ShokohomeInjectionMiddleware> _logger;

    public ShokohomeInjectionMiddleware(RequestDelegate next, ILogger<ShokohomeInjectionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, IServerConfigurationManager serverConfigurationManager)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(serverConfigurationManager);

        var plugin = Plugin.Instance;
        var config = plugin?.Configuration;
        if (plugin is null || config is null || !config.HomepageEnabled)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        if ((!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            || !IsWebRootRequest(context.Request.Path.Value, serverConfigurationManager.GetNetworkConfiguration().BaseUrl))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var originalBody = context.Response.Body;

        // Ask the upstream pipeline for an uncompressed document so it can be transformed. The
        // transformed response is served uncompressed as well.
        context.Request.Headers.Remove("Accept-Encoding");

        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await _next(context).ConfigureAwait(false);

            byte[]? transformed = null;
            if (context.Response.StatusCode == StatusCodes.Status200OK
                && buffer.Length > 0
                && context.Response.ContentType is not null
                && context.Response.ContentType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    transformed = Transform(buffer, serverConfigurationManager, Plugin.GetCurrentPluginVersion());
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "shokohome: HTML transformation failed; serving the original document.");
                }
            }

            context.Response.Body = originalBody;

            if (transformed is not null)
            {
                context.Response.ContentLength = transformed.Length;
                context.Response.Headers.Remove("Content-Encoding");
                context.Response.Headers.Remove("ETag");
                context.Response.Headers.Remove("Last-Modified");
                context.Response.Headers.CacheControl = "no-cache";
                if (!HttpMethods.IsHead(context.Request.Method))
                {
                    await originalBody.WriteAsync(transformed, context.RequestAborted).ConfigureAwait(false);
                }
            }
            else
            {
                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody, context.RequestAborted).ConfigureAwait(false);
            }
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    /// <summary>
    /// Matches only the web client entry document under the configured base URL, so unrelated
    /// paths that merely end in "/web" are never transformed.
    /// </summary>
    internal static bool IsWebRootRequest(string? requestPath, string? baseUrl)
    {
        if (string.IsNullOrEmpty(requestPath))
        {
            return false;
        }

        var prefix = string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : "/" + baseUrl!.Trim('/');
        if (prefix.Length > 0 && requestPath.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            requestPath = requestPath.Substring(prefix.Length);
        }
        else if (prefix.Length == 0)
        {
            // No base URL configured: the full path must be the web root.
        }
        else
        {
            // A base URL is configured but the request is outside it; do not transform.
            return false;
        }

        return HtmlInjector.IsWebRootPath(requestPath);
    }

    private static byte[] Transform(MemoryStream buffer, IServerConfigurationManager serverConfigurationManager, string version)
    {
        buffer.Position = 0;
        string html;
        using (var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true))
        {
            html = reader.ReadToEnd();
        }

        var baseUrl = serverConfigurationManager.GetNetworkConfiguration().BaseUrl ?? string.Empty;
        var injected = HtmlInjector.Inject(html, baseUrl, version);
        return Encoding.UTF8.GetBytes(injected);
    }
}
