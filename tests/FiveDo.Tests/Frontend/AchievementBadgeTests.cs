using System;
using FiveDo.Achievements.Models;
using FiveDo.Frontend.Avalonia.Controls;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers RetroAchievements badge URL and lock-state selection.</summary>
public sealed class AchievementBadgeTests
{
    [Fact]
    public void DisplayBadgeUrl_UsesTheUnlockedBadgeWhenUnlocked()
    {
        var progress = new AchievementProgress
        {
            BadgeUrl = "https://media.retroachievements.org/Badge/1.png",
            BadgeLockedUrl = "https://media.retroachievements.org/Badge/1_lock.png",
            Unlocked = true,
        };

        Assert.Equal(progress.BadgeUrl, progress.DisplayBadgeUrl);
    }

    [Fact]
    public void DisplayBadgeUrl_UsesTheLockedBadgeWhenLocked()
    {
        var progress = new AchievementProgress
        {
            BadgeUrl = "https://media.retroachievements.org/Badge/1.png",
            BadgeLockedUrl = "https://media.retroachievements.org/Badge/1_lock.png",
            Unlocked = false,
        };

        Assert.Equal(progress.BadgeLockedUrl, progress.DisplayBadgeUrl);
    }

    [Fact]
    public void AsyncBadge_RejectsANonHttpUrlWithoutStartingALoad()
    {
        var badge = new AsyncBadge
        {
            Url = "file:///C:/badge.png",
        };

        Assert.Null(badge.Source);
    }

    [Theory]
    [InlineData("https://media.retroachievements.org/Badge/1.png", true)]
    [InlineData("http://media.retroachievements.org/Badge/1.png", true)]
    [InlineData("file:///C:/badge.png", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void BadgeUrlPolicy_OnlyAcceptsHttpAndHttps(string? value, bool expected)
    {
        Assert.Equal(expected, BadgeUrlPolicy.TryCreate(value, out Uri? uri));
        if (expected)
        {
            Assert.NotNull(uri);
        }
        else
        {
            Assert.Null(uri);
        }
    }
}
