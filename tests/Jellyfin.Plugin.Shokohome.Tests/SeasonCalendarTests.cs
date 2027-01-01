using Jellyfin.Plugin.Shokohome.Shoko;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class SeasonCalendarTests
{
    [Theory]
    [InlineData(1, 2026, "Winter")]
    [InlineData(3, 2026, "Winter")]
    [InlineData(4, 2026, "Spring")]
    [InlineData(6, 2026, "Spring")]
    [InlineData(7, 2026, "Summer")]
    [InlineData(9, 2026, "Summer")]
    [InlineData(10, 2026, "Fall")]
    [InlineData(12, 2026, "Fall")]
    public void FromDate_MapsMonthsToSeasons(int month, int year, string expected)
    {
        var season = ShokoSeason.FromDate(new DateTimeOffset(year, month, 15, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(new ShokoSeason(year, expected), season);
    }

    [Fact]
    public void FromDate_NeverHardcodesASeason()
    {
        Assert.Equal(new ShokoSeason(2024, "Winter"), ShokoSeason.FromDate(new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new ShokoSeason(2031, "Summer"), ShokoSeason.FromDate(new DateTimeOffset(2031, 8, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("Winter", "Winter")]
    [InlineData("winter", "Winter")]
    [InlineData("SPRING", "Spring")]
    [InlineData("Summer", "Summer")]
    [InlineData("Fall", "Fall")]
    [InlineData("Autumn", "Fall")]
    public void Normalize_HandlesCaseAndAutumnAlias(string input, string expected)
    {
        Assert.Equal(expected, ShokoSeason.Normalize(input));
        Assert.True(ShokoSeason.IsValid(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Monsoon")]
    public void InvalidSeasonNames(string? input)
    {
        Assert.False(ShokoSeason.IsValid(input));
        Assert.Equal("Winter", ShokoSeason.Normalize(input));
    }

    [Fact]
    public void Next_WrapsToNextYearAfterFall()
    {
        Assert.Equal(new ShokoSeason(2026, "Spring"), ShokoSeason.Next(new ShokoSeason(2026, "Winter")));
        Assert.Equal(new ShokoSeason(2026, "Summer"), ShokoSeason.Next(new ShokoSeason(2026, "Spring")));
        Assert.Equal(new ShokoSeason(2026, "Fall"), ShokoSeason.Next(new ShokoSeason(2026, "Summer")));
        Assert.Equal(new ShokoSeason(2027, "Winter"), ShokoSeason.Next(new ShokoSeason(2026, "Fall")));
    }

    [Fact]
    public void Previous_WrapsToPreviousYearBeforeWinter()
    {
        Assert.Equal(new ShokoSeason(2025, "Fall"), ShokoSeason.Previous(new ShokoSeason(2026, "Winter")));
        Assert.Equal(new ShokoSeason(2026, "Winter"), ShokoSeason.Previous(new ShokoSeason(2026, "Spring")));
    }

    [Fact]
    public void Ordering_IsChronological()
    {
        var winter2026 = new ShokoSeason(2026, "Winter");
        var fall2026 = new ShokoSeason(2026, "Fall");
        var winter2027 = new ShokoSeason(2027, "Winter");

        Assert.True(winter2026.IsBefore(fall2026));
        Assert.True(fall2026.IsBefore(winter2027));
        Assert.False(winter2027.IsBefore(winter2026));
        Assert.False(winter2026.IsBefore(winter2026));
        Assert.True(fall2026.Order > winter2026.Order);
    }

    [Fact]
    public void ToString_IsHumanReadable()
    {
        Assert.Equal("Spring 2026", new ShokoSeason(2026, "Spring").ToString());
    }
}
