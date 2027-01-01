namespace Jellyfin.Plugin.Shokohome.WebInjection;

/// <summary>
/// Pure HTML transformation for the served jellyfin-web entry page. Adds a marker meta tag, the
/// versioned plugin stylesheet and the deferred plugin script. Contains no logic beyond adding
/// those tags so it can be unit tested independently of ASP.NET.
/// </summary>
public static class HtmlInjector
{
    public const string MarkerMetaName = "shokohome-plugin";

    public static bool IsInjected(string? html)
    {
        return html is not null
            && html.Contains($"name=\"{MarkerMetaName}\"", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Injects the shokohome tags into the HTML document. Returns the input unchanged when it has
    /// already been injected or is empty.
    /// </summary>
    /// <param name="html">The served HTML document.</param>
    /// <param name="rootPath">The Jellyfin base URL path (may be empty).</param>
    /// <param name="version">The plugin version, used for cache busting.</param>
    public static string Inject(string html, string rootPath, string version)
    {
        if (string.IsNullOrEmpty(html) || IsInjected(html))
        {
            return html;
        }

        var root = string.IsNullOrWhiteSpace(rootPath) ? string.Empty : "/" + rootPath.Trim('/');
        var cache = Uri.EscapeDataString(string.IsNullOrWhiteSpace(version) ? "0" : version);

        var tags =
            $"<meta name=\"{MarkerMetaName}\" content=\"{cache}\">"
            + $"<link rel=\"stylesheet\" href=\"{root}/Shokohome/web/shokohome.css?v={cache}\">"
            + $"<script type=\"text/javascript\" src=\"{root}/Shokohome/web/shokohome.js?v={cache}\" defer></script>";

        var bodyEnd = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (bodyEnd >= 0)
        {
            return html.Insert(bodyEnd, tags);
        }

        var htmlEnd = html.LastIndexOf("</html>", StringComparison.OrdinalIgnoreCase);
        if (htmlEnd >= 0)
        {
            return html.Insert(htmlEnd, tags);
        }

        return html + tags;
    }

    /// <summary>
    /// True when an application-relative request path addresses the web client entry document
    /// (/web, /web/ or /web/index.html). The middleware strips the configured base URL first.
    /// </summary>
    public static bool IsWebRootPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var trimmed = path.TrimEnd('/');
        return trimmed.Equals("/web", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("/web/index.html", StringComparison.OrdinalIgnoreCase);
    }
}
