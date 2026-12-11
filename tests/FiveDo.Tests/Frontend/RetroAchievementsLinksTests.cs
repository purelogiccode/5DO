using System;
using FiveDo.Frontend.Avalonia.Views;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers official RetroAchievements page links (UX-42).</summary>
public sealed class RetroAchievementsLinksTests
{
    [Fact]
    public void LeaderboardPage_UsesTheConfiguredHostAndId()
    {
        Assert.Equal(
            "https://retroachievements.org/leaderboard/1234",
            RetroAchievementsLinks.LeaderboardPage("https://retroachievements.org/", 1234).AbsoluteUri);
        Assert.Equal(
            "https://ra.example.com/base/leaderboard/9",
            RetroAchievementsLinks.LeaderboardPage("https://ra.example.com/base", 9).AbsoluteUri);
    }

    [Theory]
    [InlineData("ftp://retroachievements.org")]
    [InlineData("not a url")]
    public void LeaderboardPage_RejectsNonHttpHosts(string host)
    {
        Assert.Throws<ArgumentException>(() => RetroAchievementsLinks.LeaderboardPage(host, 1));
    }

    [Fact]
    public void LeaderboardPage_RejectsAZeroId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RetroAchievementsLinks.LeaderboardPage("https://retroachievements.org", 0));
    }
}
