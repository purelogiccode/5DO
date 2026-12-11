using FiveDo.Achievements.Models;
using FiveDo.Frontend.Avalonia.Views;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the in-game achievement badge overlay gate (UX-42).</summary>
public sealed class AchievementOverlayTests
{
    [Fact]
    public void ShouldShow_ReturnsTrueForAnEnabledUnlock()
    {
        var notification = new AchievementNotification
        {
            Kind = AchievementNotificationKind.AchievementUnlocked,
        };

        Assert.True(MainWindow.ShouldShowAchievementOverlay(notification, notificationsEnabled: true));
    }

    [Fact]
    public void ShouldShow_ReturnsFalseWhenNotificationsAreOff()
    {
        var notification = new AchievementNotification
        {
            Kind = AchievementNotificationKind.AchievementUnlocked,
        };

        Assert.False(MainWindow.ShouldShowAchievementOverlay(notification, notificationsEnabled: false));
    }

    [Theory]
    [InlineData(AchievementNotificationKind.AchievementProgress)]
    [InlineData(AchievementNotificationKind.LeaderboardStarted)]
    [InlineData(AchievementNotificationKind.Error)]
    public void ShouldShow_ReturnsFalseForOtherNotifications(AchievementNotificationKind kind)
    {
        var notification = new AchievementNotification { Kind = kind };

        Assert.False(MainWindow.ShouldShowAchievementOverlay(notification, notificationsEnabled: true));
    }
}
