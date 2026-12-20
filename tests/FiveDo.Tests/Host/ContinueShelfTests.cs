using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-61 Continue-shelf precedence and ordering.</summary>
public sealed class ContinueShelfTests
{
    [Fact]
    public void Build_PrefersTheNewestStateAndKeepsManualSlotsOnATie()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        GameLibraryEntry game = CreateEntry("game.iso", "F3AF1B13", "Game", now);
        SaveStateSlotInfo[] slots =
        [
            new(0, "slot-00.tdos", true, "F3AF1B13", "Game", now.AddHours(-2), 100, 10, string.Empty),
            new(1, "slot-01.tdos", true, "F3AF1B13", "Game", now.AddHours(-1), 200, 20, string.Empty),
        ];
        var newerAutoSave = new SaveStateSlotInfo(
            0, "autosave/slot-00.tdos", true, "F3AF1B13", "Game", now, 300, 30, string.Empty);

        ContinueEntry fromAutoSave = Assert.Single(ContinueShelf.Build([game], slots, newerAutoSave));
        Assert.True(fromAutoSave.IsAutoSave);
        Assert.Equal(-1, fromAutoSave.Slot);
        Assert.Equal("Autosave", fromAutoSave.StateLabel);
        Assert.Equal(300, fromAutoSave.FramesExecuted);

        var olderAutoSave = newerAutoSave with { SavedAtUtc = now.AddHours(-3) };
        ContinueEntry fromManual = Assert.Single(ContinueShelf.Build([game], slots, olderAutoSave));
        Assert.False(fromManual.IsAutoSave);
        Assert.Equal(1, fromManual.Slot);
        Assert.Equal("Slot 2", fromManual.StateLabel);

        var tiedAutoSave = newerAutoSave with { SavedAtUtc = now.AddHours(-1) };
        ContinueEntry onTie = Assert.Single(ContinueShelf.Build([game], slots, tiedAutoSave));
        Assert.False(onTie.IsAutoSave);
        Assert.Equal(1, onTie.Slot);
    }

    [Fact]
    public void Build_IgnoresTheAutosaveWhenItBelongsToAnotherGame()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        GameLibraryEntry game = CreateEntry("game.iso", "F3AF1B13", "Game", now);
        SaveStateSlotInfo[] slots =
        [
            new(0, "slot-00.tdos", true, "F3AF1B13", "Game", now.AddHours(-1), 100, 10, string.Empty),
        ];
        var otherAutoSave = new SaveStateSlotInfo(
            0, "autosave/slot-00.tdos", true, "OTHER123", "Other", now, 300, 30, string.Empty);

        ContinueEntry entry = Assert.Single(ContinueShelf.Build([game], slots, otherAutoSave));

        Assert.False(entry.IsAutoSave);
        Assert.Equal(0, entry.Slot);
    }

    [Fact]
    public void Build_SkipsHiddenUnplayedAndStatelessGames()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        GameLibraryEntry hidden = CreateEntry("hidden.iso", "HIDDEN01", "Hidden", now) with { Hidden = true };
        GameLibraryEntry neverPlayed = CreateEntry("new.iso", "NEWGAME1", "New Game", null);
        GameLibraryEntry playedWithoutState = CreateEntry("nostate.iso", "NOSTATE1", "No State", now);
        GameLibraryEntry resumable = CreateEntry("resume.iso", "RESUME01", "Resume", now.AddMinutes(-5));
        SaveStateSlotInfo[] slots =
        [
            new(0, "slot-00.tdos", true, "HIDDEN01", "Hidden", now, 10, 10, string.Empty),
            new(1, "slot-01.tdos", true, "RESUME01", "Resume", now.AddMinutes(-6), 20, 20, string.Empty),
        ];

        ContinueEntry entry = Assert.Single(ContinueShelf.Build([hidden, neverPlayed, playedWithoutState, resumable], slots, null));

        Assert.Equal("RESUME01", entry.Entry.GameId);
    }

    [Fact]
    public void Build_OrdersByLastPlayedAndCapsTheShelf()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        GameLibraryEntry[] games =
        [
            CreateEntry("a.iso", "AAAAAAAA", "A", now.AddDays(-3)),
            CreateEntry("b.iso", "BBBBBBBB", "B", now),
            CreateEntry("c.iso", "CCCCCCCC", "C", now.AddDays(-1)),
        ];
        SaveStateSlotInfo[] slots =
        [
            new(0, "slot-00.tdos", true, "AAAAAAAA", "A", now.AddDays(-3), 10, 10, string.Empty),
            new(1, "slot-01.tdos", true, "BBBBBBBB", "B", now, 20, 20, string.Empty),
            new(2, "slot-02.tdos", true, "CCCCCCCC", "C", now.AddDays(-1), 30, 30, string.Empty),
        ];

        IReadOnlyList<ContinueEntry> shelf = ContinueShelf.Build(games, slots, null);

        Assert.Equal(["BBBBBBBB", "CCCCCCCC", "AAAAAAAA"], [shelf[0].Entry.GameId, shelf[1].Entry.GameId, shelf[2].Entry.GameId]);
        Assert.Single(ContinueShelf.Build(games, slots, null, maxEntries: 1));
        Assert.Empty(ContinueShelf.Build(games, slots, null, maxEntries: 0));
    }

    [Fact]
    public void Build_MatchesUnknownGamesByDisplayName()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        GameLibraryEntry unknown = CreateEntry("unknown.iso", string.Empty, "Unknown Game", now);
        SaveStateSlotInfo[] slots =
        [
            new(0, "slot-00.tdos", true, string.Empty, "Unknown Game", now, 10, 10, string.Empty),
            new(1, "slot-01.tdos", true, string.Empty, "Different Game", now.AddMinutes(5), 20, 20, string.Empty),
        ];

        ContinueEntry entry = Assert.Single(ContinueShelf.Build([unknown], slots, null));

        Assert.Equal(0, entry.Slot);
    }

    [Fact]
    public void Build_ReadsTheSaveDirectoryAndToleratesMissingFolders()
    {
        using var directory = new TempDirectory();
        string missing = Path.Combine(directory.Path, "missing");
        GameLibraryEntry game = CreateEntry("game.iso", "F3AF1B13", "Game", DateTimeOffset.UtcNow);

        Assert.Empty(ContinueShelf.Build([game], missing));
        Assert.Empty(ContinueShelf.Build([game], saveDirectory: null));
    }

    [Fact]
    public void Build_ReadsPerGameSlotAndAutosaveDirectories()
    {
        using var directory = new TempDirectory();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        GameLibraryEntry first = CreateEntry("first.iso", "9F7D72BC", "Alone in the Dark", now);
        GameLibraryEntry second = CreateEntry("second.iso", "D7672550", "Road Rash", now.AddMinutes(-1));
        WriteSlot(
            SaveStateLayout.GetGameDirectory(directory.Path, "9F7D72BC"),
            slot: 0,
            "9F7D72BC",
            "Alone in the Dark",
            now.AddMinutes(-5),
            frames: 100);
        WriteSlot(
            SaveStateLayout.GetAutoSaveDirectory(directory.Path, "D7672550"),
            slot: 0,
            "D7672550",
            "Road Rash",
            now.AddMinutes(-2),
            frames: 200);

        IReadOnlyList<ContinueEntry> shelf = ContinueShelf.Build([first, second], directory.Path, slotCount: 2);

        Assert.Equal(2, shelf.Count);
        Assert.Equal("9F7D72BC", shelf[0].Entry.GameId);
        Assert.False(shelf[0].IsAutoSave);
        Assert.Equal("D7672550", shelf[1].Entry.GameId);
        Assert.True(shelf[1].IsAutoSave);
    }

    private static void WriteSlot(
        string directory,
        int slot,
        string gameId,
        string gameName,
        DateTimeOffset savedAt,
        long frames)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, $"slot-{slot:D2}.tdos"), [1, 2, 3, 4]);
        File.WriteAllText(
            Path.Combine(directory, $"slot-{slot:D2}.json"),
            System.Text.Json.JsonSerializer.Serialize(
                new SaveStateSlotMetadata(slot, gameId, gameName, savedAt, frames),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
    }

    [Fact]
    public void Build_RejectsNullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => ContinueShelf.Build(null!, [], null));
        Assert.Throws<ArgumentNullException>(() => ContinueShelf.Build([], null!, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => ContinueShelf.Build([], [], null, maxEntries: -1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ContinueShelf.Build([], saveDirectory: null, maxEntries: -1));
    }

    private static GameLibraryEntry CreateEntry(string fileName, string gameId, string name, DateTimeOffset? playedAt)
    {
        return new GameLibraryEntry(
            Path.Combine(Path.GetTempPath(), fileName),
            "ISO",
            3,
            gameId,
            name,
            gameId.Length > 0,
            string.Empty)
        {
            LastPlayedUtc = playedAt?.UtcDateTime,
        };
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fivedo-continue-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
