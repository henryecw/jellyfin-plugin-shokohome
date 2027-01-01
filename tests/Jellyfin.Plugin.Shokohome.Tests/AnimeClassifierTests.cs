using Jellyfin.Plugin.Shokohome.Anime;
using Jellyfin.Plugin.Shokohome.Configuration;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class AnimeClassifierTests
{
    private static readonly AnimeIdentificationOptions Defaults = new();

    [Theory]
    [InlineData("AniDB")]
    [InlineData("Shoko Series")]
    [InlineData("Shoko Episode")]
    [InlineData("Shoko Group")]
    [InlineData("anidb")]
    public void ProviderId_MarksItemAsAnime(string key)
    {
        var item = new Series { Name = "Show", ProviderIds = new Dictionary<string, string> { [key] = "123" } };

        Assert.True(AnimeClassifier.IsAnime(item, Defaults));
    }

    [Fact]
    public void EmptyProviderIdValue_DoesNotCount()
    {
        var item = new Series { Name = "Show", ProviderIds = new Dictionary<string, string> { ["AniDB"] = "  " } };

        Assert.False(AnimeClassifier.IsAnime(item, Defaults));
    }

    [Fact]
    public void UnrelatedProviderIds_DoNotCount()
    {
        var item = new Series { Name = "Show", ProviderIds = new Dictionary<string, string> { ["Tmdb"] = "123", ["Imdb"] = "tt1" } };

        Assert.False(AnimeClassifier.IsAnime(item, Defaults));
    }

    [Fact]
    public void GenreAnime_MarksItemAsAnime_WhenGenreRuleIsEnabled()
    {
        var item = new Series { Name = "Show", Genres = new[] { "Action", "Anime" } };

        Assert.True(AnimeClassifier.IsAnime(item, Defaults));
    }

    [Fact]
    public void TagAnime_MarksItemAsAnime()
    {
        var item = new Series { Name = "Show", Tags = new[] { "anime" } };

        Assert.True(AnimeClassifier.IsAnime(item, Defaults));
    }

    [Fact]
    public void AnimationGenre_IsNotEnough_ByDefault()
    {
        var item = new Series { Name = "Western Cartoon", Genres = new[] { "Animation" } };

        Assert.False(AnimeClassifier.IsAnime(item, Defaults));
    }

    [Fact]
    public void GenreRule_CanBeDisabled()
    {
        var item = new Series { Name = "Show", Genres = new[] { "Anime" } };
        var options = new AnimeIdentificationOptions { UseGenreTags = false };

        Assert.False(AnimeClassifier.IsAnime(item, options));
    }

    [Fact]
    public void ProviderIdRule_CanBeDisabled()
    {
        var item = new Series { Name = "Show", ProviderIds = new Dictionary<string, string> { ["AniDB"] = "1" } };
        var options = new AnimeIdentificationOptions { UseProviderIds = false };

        Assert.False(AnimeClassifier.IsAnime(item, options));
    }

    [Fact]
    public void CustomGenreList_IsRespected()
    {
        var item = new Series { Name = "Show", Genres = new[] { "Japanese Animation" } };
        var options = new AnimeIdentificationOptions { GenreTags = new List<string> { "Japanese Animation" } };

        Assert.True(AnimeClassifier.IsAnime(item, options));
    }

    [Fact]
    public void PathPatterns_AreAppliedOnlyWhenEnabled()
    {
        var item = new Series { Name = "Show", Path = "/media/anime/Show" };
        var disabled = new AnimeIdentificationOptions { UsePathPatterns = false, PathPatterns = new List<string> { "/anime/" } };
        var enabled = new AnimeIdentificationOptions { UsePathPatterns = true, PathPatterns = new List<string> { "/anime/" } };
        var unmatched = new AnimeIdentificationOptions { UsePathPatterns = true, PathPatterns = new List<string> { "/cartoons/" } };

        Assert.False(AnimeClassifier.IsAnime(item, disabled));
        Assert.True(AnimeClassifier.IsAnime(item, enabled));
        Assert.False(AnimeClassifier.IsAnime(item, unmatched));
    }

    [Fact]
    public void Episode_InheritsClassificationFromItsSeries_WhenLookupIsSupplied()
    {
        var seriesId = Guid.NewGuid();
        var series = new Series { Id = seriesId, Name = "Anime Series", Genres = new[] { "Anime" } };
        var episode = new Episode { Name = "Ep 1", SeriesId = seriesId };

        Assert.True(AnimeClassifier.IsAnime(episode, Defaults, id => id == seriesId ? series : null));
    }

    [Fact]
    public void Episode_WithoutSeriesLookup_OrNonAnimeSeries_IsNotAnime()
    {
        var seriesId = Guid.NewGuid();
        var series = new Series { Id = seriesId, Name = "Drama", Genres = new[] { "Drama" } };
        var episode = new Episode { Name = "Ep 1", SeriesId = seriesId };

        Assert.False(AnimeClassifier.IsAnime(episode, Defaults, id => id == seriesId ? series : null));
        Assert.False(AnimeClassifier.IsAnime(episode, Defaults));
    }

    [Fact]
    public void Episode_WithOwnAnimeProviderId_IsAnimeWithoutLookup()
    {
        var episode = new Episode { Name = "Ep 1", ProviderIds = new Dictionary<string, string> { ["Shoko Episode"] = "900" } };

        Assert.True(AnimeClassifier.IsAnime(episode, Defaults));
    }

    [Fact]
    public void NullItem_IsNotAnime()
    {
        Assert.False(AnimeClassifier.IsAnime(null, Defaults));
    }
}
