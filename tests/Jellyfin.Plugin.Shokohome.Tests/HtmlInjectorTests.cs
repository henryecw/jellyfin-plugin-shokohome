using Jellyfin.Plugin.Shokohome.WebInjection;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class HtmlInjectorTests
{
    private const string Document = "<!doctype html><html><head><title>Jellyfin</title></head><body><div id=\"reactRoot\"></div></body></html>";

    [Fact]
    public void Inject_AddsMarkerStylesheetAndDeferredScript_BeforeBodyEnd()
    {
        var result = HtmlInjector.Inject(Document, string.Empty, "1.2.3.4");

        Assert.True(HtmlInjector.IsInjected(result));
        Assert.Contains("<meta name=\"shokohome-plugin\" content=\"1.2.3.4\">", result);
        Assert.Contains("<link rel=\"stylesheet\" href=\"/Shokohome/web/shokohome.css?v=1.2.3.4\">", result);
        Assert.Contains("<script type=\"text/javascript\" src=\"/Shokohome/web/shokohome.js?v=1.2.3.4\" defer></script>", result);
        Assert.True(result.IndexOf("shokohome.js", StringComparison.Ordinal) < result.IndexOf("</body>", StringComparison.Ordinal));
        Assert.StartsWith("<!doctype html><html><head><title>Jellyfin</title></head><body>", result);
        Assert.EndsWith("</body></html>", result);
    }

    [Fact]
    public void Inject_IncludesBaseUrlInAssetPaths()
    {
        var result = HtmlInjector.Inject(Document, "/jellyfin/", "1.0.0.0");

        Assert.Contains("href=\"/jellyfin/Shokohome/web/shokohome.css?v=1.0.0.0\"", result);
        Assert.Contains("src=\"/jellyfin/Shokohome/web/shokohome.js?v=1.0.0.0\"", result);
    }

    [Fact]
    public void Inject_IsIdempotent()
    {
        var once = HtmlInjector.Inject(Document, string.Empty, "1.0.0.0");
        var twice = HtmlInjector.Inject(once, string.Empty, "1.0.0.0");

        Assert.Equal(once, twice);
        Assert.Equal(1, CountOccurrences(twice, "shokohome.js"));
    }

    [Fact]
    public void Inject_WithoutBodyTag_InsertsBeforeHtmlEnd()
    {
        var html = "<html><head></head><div>app</div></html>";

        var result = HtmlInjector.Inject(html, string.Empty, "1.0.0.0");

        Assert.True(result.IndexOf("shokohome.js", StringComparison.Ordinal) < result.IndexOf("</html>", StringComparison.Ordinal));
        Assert.EndsWith("</html>", result);
    }

    [Fact]
    public void Inject_WithoutClosingTags_Appends()
    {
        var result = HtmlInjector.Inject("<div>app</div>", string.Empty, "1.0.0.0");

        Assert.EndsWith("shokohome.js?v=1.0.0.0\" defer></script>", result);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Inject_EmptyHtml_ReturnsUnchanged(string? html)
    {
        Assert.Equal(html, HtmlInjector.Inject(html!, string.Empty, "1.0.0.0"));
    }

    [Fact]
    public void Inject_EscapesVersionInAttributeAndQuery()
    {
        var result = HtmlInjector.Inject(Document, string.Empty, "1.0\" onload=\"x");

        Assert.DoesNotContain("\" onload=\"", result);
        Assert.Contains("content=\"1.0%22%20onload%3D%22x\"", result);
    }

    [Fact]
    public void Inject_OnlyMethodBody_NotExistingScript()
    {
        var html = "<html><body><script>var x = '</body>';</script></body></html>";

        var result = HtmlInjector.Inject(html, string.Empty, "1.0.0.0");

        // The last </body> belongs to the document, so the tags land after the inline script.
        var scriptClose = result.IndexOf("</script>", StringComparison.Ordinal);
        var injected = result.IndexOf("shokohome-plugin", StringComparison.Ordinal);
        var bodyClose = result.LastIndexOf("</body>", StringComparison.Ordinal);
        Assert.True(scriptClose >= 0);
        Assert.True(injected > scriptClose);
        Assert.True(injected < bodyClose);
    }

    [Theory]
    [InlineData("/web")]
    [InlineData("/web/")]
    [InlineData("/web/index.html")]
    [InlineData("/WEB/Index.HTML")]
    public void IsWebRootPath_MatchesWebRoot(string path)
    {
        Assert.True(HtmlInjector.IsWebRootPath(path));
    }

    [Theory]
    [InlineData("/web/main.js")]
    [InlineData("/web/index.html.map")]
    [InlineData("/Shokohome/Home")]
    [InlineData("/web/images/logo.png")]
    [InlineData("/website/web")]
    [InlineData("")]
    [InlineData(null)]
    public void IsWebRootPath_DoesNotMatchOtherPaths(string? path)
    {
        Assert.False(HtmlInjector.IsWebRootPath(path));
    }

    [Theory]
    [InlineData("/web/index.html", null, true)]
    [InlineData("/web/", "", true)]
    [InlineData("/web", "  ", true)]
    [InlineData("/jellyfin/web/index.html", "jellyfin", true)]
    [InlineData("/jellyfin/web", "/jellyfin/", true)]
    [InlineData("/web/index.html", "jellyfin", false)]
    [InlineData("/jellyfin/web/main.js", "jellyfin", false)]
    [InlineData("/website/web", null, false)]
    [InlineData("/other/web", "jellyfin", false)]
    [InlineData("", null, false)]
    public void IsWebRootRequest_RespectsTheConfiguredBaseUrl(string requestPath, string? baseUrl, bool expected)
    {
        Assert.Equal(expected, ShokohomeInjectionMiddleware.IsWebRootRequest(requestPath, baseUrl));
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }
}
