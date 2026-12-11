using FiveDo.Achievements.Models;
using FiveDo.Frontend.Avalonia.Views;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the UX-42 screenshot-on-unlock gate.</summary>
public sealed class AchievementScreenshotTests
{
    [Fact]
    public void ShouldCapture_ReturnsTrueForAnEnabledUnlock()
    {
        var notification = new AchievementNotification
        {
            Kind = AchievementNotificationKind.AchievementUnlocked,
            AchievementId = 42,
        };

        Assert.True(MainWindow.ShouldCaptureAchievementScreenshot(notification, enabled: true));
    }

    [Fact]
    public void ShouldCapture_ReturnsFalseWhenTheOptionIsOff()
    {
        var notification = new AchievementNotification
        {
            Kind = AchievementNotificationKind.AchievementUnlocked,
        };

        Assert.False(MainWindow.ShouldCaptureAchievementScreenshot(notification, enabled: false));
    }

    [Theory]
    [InlineData(AchievementNotificationKind.AchievementProgress)]
    [InlineData(AchievementNotificationKind.LeaderboardStarted)]
    [InlineData(AchievementNotificationKind.Error)]
    public void ShouldCapture_ReturnsFalseForOtherNotifications(AchievementNotificationKind kind)
    {
        var notification = new AchievementNotification { Kind = kind };

        Assert.False(MainWindow.ShouldCaptureAchievementScreenshot(notification, enabled: true));
    }
}
