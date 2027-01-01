using Jellyfin.Plugin.Shokohome.Sections;
using Jellyfin.Plugin.Shokohome.Shoko;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class ReturningRulesTests
{
    private static readonly ShokoSeason Spring2026 = new(2026, "Spring");

    [Fact]
    public void StartedEarlier_TrueWhenStartSeasonIsOlder()
    {
        Assert.True(ReturningRules.StartedEarlier(new ShokoSeasonWithYear { Year = 2025, AnimeSeason = "Spring" }, Spring2026));
        Assert.True(ReturningRules.StartedEarlier(new ShokoSeasonWithYear { Year = 2026, AnimeSeason = "Winter" }, Spring2026));
    }

    [Fact]
    public void StartedEarlier_FalseForSameSeason_FutureSeason_OrMissingStart()
    {
        Assert.False(ReturningRules.StartedEarlier(new ShokoSeasonWithYear { Year = 2026, AnimeSeason = "Spring" }, Spring2026));
        Assert.False(ReturningRules.StartedEarlier(new ShokoSeasonWithYear { Year = 2026, AnimeSeason = "Summer" }, Spring2026));
        Assert.False(ReturningRules.StartedEarlier(new ShokoSeasonWithYear { Year = 2026, AnimeSeason = "NotASeason" }, Spring2026));
        Assert.False(ReturningRules.StartedEarlier(null, Spring2026));
    }

    [Theory]
    [InlineData("Prequel", true)]
    [InlineData("prequel", true)]
    [InlineData("MainStory", true)]
    [InlineData("FullStory", true)]
    [InlineData("Sequel", false)]
    [InlineData("SideStory", false)]
    [InlineData("AlternativeVersion", false)]
    [InlineData("SharedCharacters", false)]
    [InlineData("Summary", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsPriorRelation(string? type, bool expected)
    {
        Assert.Equal(expected, ReturningRules.IsPriorRelation(type));
    }

    [Fact]
    public void IsReturning_ContinuationIsAlwaysReturning()
    {
        Assert.True(ReturningRules.IsReturning(startedEarlier: true, relations: null, _ => false));
    }

    [Fact]
    public void IsReturning_NewAnime_WithoutRelations_IsNotReturning()
    {
        Assert.False(ReturningRules.IsReturning(startedEarlier: false, relations: null, _ => true));
        Assert.False(ReturningRules.IsReturning(startedEarlier: false, relations: Array.Empty<ShokoSeriesRelation>(), _ => true));
    }

    [Fact]
    public void IsReturning_SequelWithAPrequelInTheLibrary_IsReturning()
    {
        var relations = new[]
        {
            Relation("Sequel", relatedShokoId: 99),
            Relation("Prequel", relatedShokoId: 41)
        };

        var result = ReturningRules.IsReturning(startedEarlier: false, relations, ids => ids.Shoko == 41);

        Assert.True(result);
    }

    [Fact]
    public void IsReturning_PrequelNotInLibrary_IsNotReturning()
    {
        var relations = new[] { Relation("Prequel", relatedShokoId: 41) };

        Assert.False(ReturningRules.IsReturning(startedEarlier: false, relations, ids => ids.Shoko == 999));
    }

    [Fact]
    public void IsReturning_OnlyNonPriorRelations_IsNotReturning()
    {
        var relations = new[]
        {
            Relation("Sequel", relatedShokoId: 41),
            Relation("SideStory", relatedShokoId: 42),
            Relation("SharedCharacters", relatedShokoId: 43),
            Relation("Other", relatedShokoId: 44)
        };

        Assert.False(ReturningRules.IsReturning(startedEarlier: false, relations, _ => true));
    }

    [Fact]
    public void IsReturning_RequiresRelatedSeriesToBeTheMatchingOne()
    {
        var relations = new[] { Relation("Prequel", relatedShokoId: 41) };

        var result = ReturningRules.IsReturning(startedEarlier: false, relations, ids => ids.Shoko == 42);

        Assert.False(result);
    }

    private static ShokoSeriesRelation Relation(string type, int relatedShokoId)
    {
        return new ShokoSeriesRelation
        {
            Type = type,
            RelatedIDs = new ShokoRelationIds { Shoko = relatedShokoId }
        };
    }
}
