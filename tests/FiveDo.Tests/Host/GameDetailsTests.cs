using System;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers the UX-39 library details aggregation.</summary>
public sealed class GameDetailsTests
{
    [Fact]
    public void Create_AggregatesMetadataSlotsMediaAndCompatibility()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-details-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string discPath = Path.Combine(directory, "Test Game.iso");
            File.WriteAllBytes(discPath, new byte[1536]);
            var entry = new GameLibraryEntry(
                discPath,
                "ISO",
                2048,
                "abcd1234",
                "Test Game",
                Known: true,
                Error: string.Empty)
            {
                Developer = "Test Studio",
                Publisher = "Test Publisher",
                ReleaseYear = "1995",
                Genre = "Action",
                Regions = "US",
                Players = 2,
                Description = "A test disc.",
                Favorite = true,
                PlaytimeSeconds = 3700,
                LastPlayedUtc = new DateTime(2026, 12, 9, 18, 30, 0, DateTimeKind.Utc),
                LaunchCount = 3,
            };
            var metadata = new LibraryMetadataRecord
            {
                GameId = "ABCD1234",
                Media = ["cover.png", "manual.pdf", "cover.png"],
            };
            DateTimeOffset now = DateTimeOffset.UtcNow;
            SaveStateSlotInfo[] slots =
            [
                new(0, "slot-00.tdos", true, "ABCD1234", "Test Game", now.AddHours(-2), 120, 100, string.Empty, Name: "Older"),
                new(1, "slot-01.tdos", true, "ABCD1234", "Test Game", now, 240, 200, string.Empty, Name: "Newest"),
                new(2, "slot-02.tdos", false, "ABCD1234", "Test Game", now, 360, 300, string.Empty),
                new(3, "slot-03.tdos", true, "OTHER123", "Other Game", now, 480, 400, string.Empty),
            ];
            var compatibility = new CompatibilityInfo(
                "test-game",
                "Test Game",
                "A",
                "Rendered",
                "Runs correctly.",
                "None recorded.",
                "panafz1.bin",
                null,
                null,
                [],
                null,
                "2026-12-01");

            GameDetailsInfo details = GameDetailsInfo.Create(
                entry,
                metadata,
                slots,
                screenshotCount: 4,
                compatibility);

            Assert.Equal("ABCD1234", details.GameIdText);
            Assert.Equal("2,048 sectors", details.SectorText);
            Assert.Equal("1.5 KB", details.FileSizeText);
            Assert.Equal("1h 01m", details.PlaytimeText);
            Assert.Equal("3", details.LaunchCountText);
            Assert.Equal("2", details.PlayersText);
            Assert.Equal("4", details.ScreenshotCountText);
            Assert.True(details.IsFavorite);
            Assert.True(details.HasDescription);
            Assert.True(details.HasCompatibility);
            Assert.True(details.HasMedia);
            Assert.True(details.HasSaveSlots);
            Assert.Equal(["cover.png", "manual.pdf"], details.Media);
            Assert.Equal(2, details.SaveSlots.Count);
            Assert.Equal("Newest", details.SaveSlots[0].Name);
            Assert.Equal("Older", details.SaveSlots[1].Name);
            Assert.Same(compatibility, details.Compatibility);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Create_ExposesGamePatchStatus()
    {
        var entry = new GameLibraryEntry(
            "game.iso",
            "ISO",
            100,
            "ABCD1234",
            "Test Game",
            Known: true,
            Error: string.Empty)
        {
            HasGamePatches = true,
            GamePatchBadge = "Patched",
            GamePatchTip = "1 in-memory patch enabled.",
        };

        GameDetailsInfo details = GameDetailsInfo.Create(entry, null, [], 0, null);

        Assert.True(details.HasGamePatches);
        Assert.Equal("Patched", details.GamePatchText);
        Assert.Equal("1 in-memory patch enabled.", details.GamePatchTip);
    }

    [Fact]
    public void Create_UsesNameForSlotsWhenUnknownAndToleratesMissingFiles()
    {
        string missingPath = Path.Combine(
            Path.GetTempPath(),
            "fivedo-missing-" + Guid.NewGuid().ToString("N") + ".iso");
        var entry = new GameLibraryEntry(
            missingPath,
            "ISO",
            0,
            string.Empty,
            "Unknown Game",
            Known: false,
            Error: "Unreadable image");
        SaveStateSlotInfo[] slots =
        [
            new(0, "slot-00.tdos", true, string.Empty, "Unknown Game", DateTimeOffset.UtcNow, 10, 20, string.Empty),
            new(1, "slot-01.tdos", true, string.Empty, "Different Game", DateTimeOffset.UtcNow, 30, 40, string.Empty),
        ];

        GameDetailsInfo details = GameDetailsInfo.Create(entry, null, slots, 0, null);

        Assert.Empty(details.GameIdText);
        Assert.Empty(details.SectorText);
        Assert.Empty(details.FileSizeText);
        Assert.Empty(details.ScreenshotCountText);
        Assert.Empty(details.Media);
        Assert.Single(details.SaveSlots);
        Assert.False(details.HasCompatibility);
        Assert.False(details.HasDescription);
        Assert.False(details.HasMedia);
    }

    [Fact]
    public void Create_RejectsNullArguments()
    {
        var entry = new GameLibraryEntry("game.iso", "ISO", 0, string.Empty, "Game", false, string.Empty);
        Assert.Throws<ArgumentNullException>(() => GameDetailsInfo.Create(null!, null, [], 0, null));
        Assert.Throws<ArgumentNullException>(() => GameDetailsInfo.Create(entry, null, null!, 0, null));
    }
}
