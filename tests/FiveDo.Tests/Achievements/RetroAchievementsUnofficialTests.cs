using FiveDo.Achievements;
using FiveDo.Achievements.Models;

namespace FiveDo.Tests.Achievements;

/// <summary>Covers the opt-in unofficial achievement activation rule (UX-42).</summary>
public sealed class RetroAchievementsUnofficialTests
{
    [Theory]
    [InlineData(3u, false, false, true)]
    [InlineData(3u, true, false, true)]
    [InlineData(3u, false, true, false)]
    [InlineData(5u, false, false, false)]
    [InlineData(5u, true, false, true)]
    [InlineData(5u, true, true, false)]
    public void ShouldActivate_RespectsOfficialStatusAndTheOptIn(
        uint flags,
        bool includeUnofficial,
        bool unlocked,
        bool expected)
    {
        var achievement = new RaAchievement
        {
            Id = 42,
            Flags = flags,
        };

        Assert.Equal(
            expected,
            RetroAchievementsService.ShouldActivateAchievement(
                achievement,
                includeUnofficial,
                unlocked));
    }

    [Fact]
    public void StatusText_DistinguishesUnofficialFromOfficial()
    {
        Assert.Equal("Locked", Progress(official: true, unlocked: false).StatusText);
        Assert.Equal("Unlocked", Progress(official: true, unlocked: true).StatusText);
        Assert.Equal("Unofficial", Progress(official: false, unlocked: false).StatusText);
        Assert.Equal("Unofficial (unlocked)", Progress(official: false, unlocked: true).StatusText);
    }

    private static AchievementProgress Progress(bool official, bool unlocked) => new()
    {
        IsOfficial = official,
        Unlocked = unlocked,
    };
}
