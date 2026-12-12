using System;
using System.IO;
using FiveDo.Host;
using FiveDo.Storage;

namespace FiveDo.Tests.Host;

/// <summary>Covers the library game-patch badge decorator.</summary>
public sealed class LibraryPatchesTests
{
    [Fact]
    public void Apply_AddsAndRemovesTheBadgeWithEnabledEntries()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-library-patches-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new AppSettings { PatchesDirectory = directory };
            var entry = new GameLibraryEntry(
                "game.chd",
                "CHD",
                100,
                "ABC123",
                "Test Game",
                Known: true,
                Error: string.Empty);
            GamePatchDocument document = GamePatchDocument.Create("ABC123");
            document.Patches.Add(new GamePatchEntry
            {
                Id = "fix",
                Name = "Fix",
                File = "files/fix.ips",
                Format = DiscPatchFormat.Ips,
                Sha256 = new string('a', 64),
                Enabled = true,
                Order = 10,
            });
            GamePatchStore.Save(directory, document);

            GameLibraryEntry decorated = LibraryPatches.Apply(entry, settings);
            Assert.True(decorated.HasGamePatches);
            Assert.Equal("Patched", decorated.GamePatchBadge);
            Assert.Contains("1 in-memory", decorated.GamePatchTip, StringComparison.Ordinal);

            GamePatchStore.SetEnabled(directory, "ABC123", "fix", enabled: false);
            GameLibraryEntry plain = LibraryPatches.Apply(entry, settings);
            Assert.False(plain.HasGamePatches);
            Assert.Empty(plain.GamePatchBadge);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Apply_ShowsASharedGlobalEntryForItsGameOnly()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-library-patches-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new AppSettings { PatchesDirectory = directory };
            GamePatchDocument global = GamePatchDocument.Create(null);
            global.Patches.Add(new GamePatchEntry
            {
                Id = "shared",
                Name = "Shared fix",
                File = "files/shared.ips",
                Format = DiscPatchFormat.Ips,
                Sha256 = new string('b', 64),
                Enabled = true,
                Order = 0,
                Games = ["ABC123"],
            });
            GamePatchStore.Save(directory, global);
            GameLibraryEntry matched = new(
                "game.chd",
                "CHD",
                100,
                "ABC123",
                "Test Game",
                Known: true,
                Error: string.Empty);
            GameLibraryEntry other = matched with { GameId = "DEF456", Name = "Other" };

            Assert.True(LibraryPatches.Apply(matched, settings).HasGamePatches);
            Assert.False(LibraryPatches.Apply(other, settings).HasGamePatches);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
