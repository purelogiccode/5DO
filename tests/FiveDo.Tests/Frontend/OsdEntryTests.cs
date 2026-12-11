using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host.Osd;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the OSD badge presentation flag.</summary>
public sealed class OsdEntryTests
{
    [Fact]
    public void HasBadge_IsTrueForANonEmptyUrl()
    {
        var entry = new OsdEntry(
            "Achievement unlocked",
            OsdSeverity.Success,
            "https://media.retroachievements.org/Badge/1.png");

        Assert.True(entry.HasBadge);
        Assert.Equal("https://media.retroachievements.org/Badge/1.png", entry.BadgeUrl);
    }

    [Fact]
    public void HasBadge_IsFalseWithoutAUrl()
    {
        var entry = new OsdEntry("Screenshot", OsdSeverity.Info);

        Assert.False(entry.HasBadge);
        Assert.Equal(string.Empty, entry.BadgeUrl);
    }
}
