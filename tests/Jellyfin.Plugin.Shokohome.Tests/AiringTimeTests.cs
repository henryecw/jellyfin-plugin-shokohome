using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Shoko;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class AiringTimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 4, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ReliableStart_IsNullForDateOnlyEntries_EvenWhenOtherFieldsAreSet()
    {
        var airing = new ShokoEpisodeAiring
        {
            IsDateOnly = true,
            AirDate = new DateOnly(2026, 4, 12),
            AiredAt = Now,
            OriginalAiredAt = Now
        };

        Assert.Null(AiringTime.ReliableStart(airing));
        Assert.Null(AiringTime.ReliableEnd(airing));
    }

    [Fact]
    public void ReliableStart_PrefersAiredAt_ThenOriginalAiredAt()
    {
        var aired = new DateTimeOffset(2026, 4, 12, 15, 30, 0, TimeSpan.Zero);
        var original = new DateTimeOffset(2026, 4, 12, 15, 0, 0, TimeSpan.Zero);

        var both = new ShokoEpisodeAiring { AiredAt = aired, OriginalAiredAt = original };
        var onlyOriginal = new ShokoEpisodeAiring { OriginalAiredAt = original };
        var neither = new ShokoEpisodeAiring { AirDate = new DateOnly(2026, 4, 12) };

        Assert.Equal(aired, AiringTime.ReliableStart(both));
        Assert.Equal(original, AiringTime.ReliableStart(onlyOriginal));
        Assert.Null(AiringTime.ReliableStart(neither));
    }

    [Fact]
    public void IsUpcomingOrAiring_ReliableTime()
    {
        Assert.True(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring { AiredAt = Now.AddHours(1) }, Now));
        Assert.True(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring { AiredAt = Now.AddMinutes(-10) }, Now));
        Assert.False(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring { AiredAt = Now.AddHours(-2) }, Now));
    }

    [Fact]
    public void IsUpcomingOrAiring_CurrentlyAiring_IsStillUpcomingUntilItEnds()
    {
        var airing = new ShokoEpisodeAiring { AiredAt = Now.AddMinutes(-50), EndsAt = Now.AddMinutes(10) };

        Assert.True(AiringTime.IsUpcomingOrAiring(airing, Now));
        airing.EndsAt = Now.AddMinutes(-1);
        Assert.False(AiringTime.IsUpcomingOrAiring(airing, Now));
    }

    [Fact]
    public void IsUpcomingOrAiring_DateOnly_UsesCalendarDate()
    {
        Assert.True(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring { IsDateOnly = true, AirDate = new DateOnly(2026, 4, 12) }, Now));
        Assert.True(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring { IsDateOnly = true, AirDate = new DateOnly(2026, 4, 20) }, Now));
        Assert.False(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring { IsDateOnly = true, AirDate = new DateOnly(2026, 4, 11) }, Now));
        Assert.False(AiringTime.IsUpcomingOrAiring(new ShokoEpisodeAiring(), Now));
    }

    [Fact]
    public void ApplyToCard_ReliableTime_WithCountdown_EmitsAirDateInstant()
    {
        var card = new HomeCard();
        var airing = new ShokoEpisodeAiring
        {
            Number = 5,
            AiredAt = new DateTimeOffset(2026, 4, 12, 15, 30, 0, TimeSpan.FromHours(2))
        };

        AiringTime.ApplyToCard(card, airing, allowCountdown: true);

        Assert.Equal(5, card.EpisodeNumber);
        Assert.Equal(new DateTimeOffset(2026, 4, 12, 13, 30, 0, TimeSpan.Zero), card.AirDate);
        Assert.Equal(TimeSpan.Zero, card.AirDate!.Value.Offset); // normalised to UTC for the client
        Assert.Null(card.AirDateOnly);
        Assert.False(card.IsDateOnly);
    }

    [Fact]
    public void ApplyToCard_ReliableTime_WithoutCountdown_EmitsDateOnly()
    {
        var card = new HomeCard();
        var airing = new ShokoEpisodeAiring
        {
            Number = 5,
            AiredAt = new DateTimeOffset(2026, 4, 12, 15, 30, 0, TimeSpan.Zero)
        };

        AiringTime.ApplyToCard(card, airing, allowCountdown: false);

        Assert.Null(card.AirDate);
        Assert.Equal(new DateOnly(2026, 4, 12), card.AirDateOnly);
        Assert.False(card.IsDateOnly);
    }

    [Fact]
    public void ApplyToCard_DateOnlyEntry_NeverGetsCountdownCapableInstant()
    {
        var card = new HomeCard();
        var airing = new ShokoEpisodeAiring
        {
            Number = 3,
            IsDateOnly = true,
            AirDate = new DateOnly(2026, 4, 20)
        };

        AiringTime.ApplyToCard(card, airing, allowCountdown: true);

        Assert.Null(card.AirDate);
        Assert.Equal(new DateOnly(2026, 4, 20), card.AirDateOnly);
        Assert.True(card.IsDateOnly);
    }

    [Fact]
    public void ApplyToCard_UnresolvedAiringWithoutBadge_MarksTba()
    {
        var card = new HomeCard();
        AiringTime.ApplyToCard(card, new ShokoEpisodeAiring { IsResolved = false, IsDateOnly = true, AirDate = new DateOnly(2026, 4, 20) }, true);

        Assert.Equal("TBA", card.Badge);
        Assert.Null(card.EpisodeNumber);
    }
}
