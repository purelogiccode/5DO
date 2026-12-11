using System;
using FiveDo.Host.Osd;

namespace FiveDo.Tests.Host;

/// <summary>Covers badge propagation through the on-screen notification queue (UX-42).</summary>
public sealed class OsdNotificationsTests
{
    [Fact]
    public void Enqueue_CarriesTheBadgeUrl()
    {
        var notifications = new OsdNotifications();
        DateTimeOffset now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

        OsdMessage? message = notifications.Enqueue(
            "Achievement unlocked",
            OsdSeverity.Success,
            now,
            " https://media.retroachievements.org/Badge/1.png ");

        Assert.NotNull(message);
        Assert.Equal("https://media.retroachievements.org/Badge/1.png", message.BadgeUrl);
        Assert.Same(message, Assert.Single(notifications.Messages));
    }

    [Fact]
    public void Enqueue_DefaultsTheBadgeUrlToEmpty()
    {
        var notifications = new OsdNotifications();

        OsdMessage? message = notifications.Enqueue(
            "Screenshot",
            OsdSeverity.Info,
            DateTimeOffset.UtcNow);

        Assert.NotNull(message);
        Assert.Equal(string.Empty, message.BadgeUrl);
    }

    [Fact]
    public void Enqueue_StillIgnoresEmptyText()
    {
        var notifications = new OsdNotifications();

        Assert.Null(notifications.Enqueue("  ", OsdSeverity.Info, DateTimeOffset.UtcNow));
        Assert.Empty(notifications.Messages);
    }
}
