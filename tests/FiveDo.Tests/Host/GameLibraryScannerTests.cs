using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class GameLibraryScannerTests
{
    [Fact]
    public void Scan_FindsSupportedImagesAndReportsErrors()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);

        File.WriteAllBytes(Path.Combine(directory.Path, "broken.iso"), new byte[100]);
        File.WriteAllText(Path.Combine(directory.Path, "notes.txt"), "ignore me");
        Directory.CreateDirectory(Path.Combine(directory.Path, "sub"));
        using (FileStream file = File.Create(Path.Combine(directory.Path, "sub", "nested.bin")))
        {
            file.Write(new byte[2048]);
        }

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan([directory.Path]);

        Assert.Equal(3, entries.Count);
        GameLibraryEntry game = Assert.Single(entries, entry => entry.Path.EndsWith("game.iso", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("ISO", game.Format);
        Assert.Equal(3, game.SectorCount);
        Assert.Equal("game", game.Name);
        Assert.False(game.Known);
        Assert.Contains(entries, entry => entry.Path.EndsWith("broken.iso", StringComparison.OrdinalIgnoreCase) && entry.Error.Length > 0);
        Assert.Contains(entries, entry => entry.Path.EndsWith("nested.bin", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(entries, entry => entry.Path.EndsWith("notes.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Scan_FindsZipAndSevenZipContainers()
    {
        using var directory = new TempDirectory();
        var zipPath = Path.Combine(directory.Path, "game.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            ZipArchiveEntry entry = archive.CreateEntry("game.iso");
            using Stream stream = entry.Open();
            stream.Write(BuildIso(3));
        }

        var sevenZipPath = Path.Combine(directory.Path, "game.7z");
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "TestData", "archive-cue.7z"),
            sevenZipPath);

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan([directory.Path]);

        Assert.Equal(2, entries.Count);
        GameLibraryEntry zip = Assert.Single(
            entries,
            entry => entry.Path.EndsWith("game.zip", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("ZIP", zip.Format);
        Assert.Equal(3, zip.SectorCount);
        Assert.Empty(zip.Error);
        GameLibraryEntry sevenZip = Assert.Single(
            entries,
            entry => entry.Path.EndsWith("game.7z", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("7Z", sevenZip.Format);
        Assert.Equal(4, sevenZip.SectorCount);
        Assert.Empty(sevenZip.Error);
    }

    [Fact]
    public void Scan_CorruptArchive_ReportsAnErrorEntryInsteadOfFailingTheScan()
    {
        using var directory = new TempDirectory();
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "TestData", "archive-corrupt-directory.zip"),
            Path.Combine(directory.Path, "broken.zip"));
        WriteIso(Path.Combine(directory.Path, "game.iso"), sectors: 2);

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan([directory.Path]);

        Assert.Equal(2, entries.Count);
        GameLibraryEntry broken = Assert.Single(
            entries,
            entry => entry.Path.EndsWith("broken.zip", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(broken.Error);
        Assert.Contains(
            entries,
            entry => entry.Path.EndsWith("game.iso", StringComparison.OrdinalIgnoreCase)
                && entry.Error.Length == 0);
    }

    [Fact]
    public void Scan_PairsAnM2RomZipWithItsSetDiscFolder()
    {
        using var directory = new TempDirectory();
        var zipPath = Path.Combine(directory.Path, "polystar.zip");
        WriteZip(zipPath, new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["623b01.8q"] = [1, 2, 3, 4],
            ["93c46.7k"] = new byte[128],
        });
        var setFolder = Path.Combine(directory.Path, "polystar");
        Directory.CreateDirectory(setFolder);
        var discPath = Path.Combine(setFolder, "623jaa02.chd");
        File.WriteAllBytes(discPath, [0x4D, 0x43, 0x48, 0x44]);

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan([directory.Path]);

        GameLibraryEntry entry = Assert.Single(entries);
        Assert.Equal(GamePlatform.M2, entry.Platform);
        Assert.True(entry.IsM2);
        Assert.Equal("M2", entry.Format);
        Assert.Equal("polystar", entry.M2SetName);
        Assert.Equal(zipPath, entry.M2RomZipPath, ignoreCase: true);
        Assert.Equal(discPath, entry.Path, ignoreCase: true);
        Assert.Equal("Tobe! Polystars (ver JAA)", entry.Name);
        Assert.True(entry.Known);
        Assert.Empty(entry.Error);
    }

    [Fact]
    public void Scan_PairsCloneDiscWithParentM2RomZip()
    {
        using var directory = new TempDirectory();
        var zipPath = Path.Combine(directory.Path, "evilngt.zip");
        WriteZip(zipPath, new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["636a01.8q"] = [9, 8, 7],
            ["93c46.7k"] = new byte[128],
            ["m48t58y.9n"] = new byte[8192],
            ["810a03.16h"] = [5, 6],
        });
        var setFolder = Path.Combine(directory.Path, "hellngt");
        Directory.CreateDirectory(setFolder);
        var discPath = Path.Combine(setFolder, "810eaa02.chd");
        File.WriteAllBytes(discPath, [0x4D, 0x43, 0x48, 0x44]);

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan([directory.Path]);

        GameLibraryEntry entry = Assert.Single(entries);
        Assert.Equal(GamePlatform.M2, entry.Platform);
        Assert.Equal("hellngt", entry.M2SetName);
        Assert.Equal(zipPath, entry.M2RomZipPath, ignoreCase: true);
        Assert.Equal("Hell Night (ver EAA)", entry.Name);
    }

    [Fact]
    public void Inspect_ReturnsNullForUnknownExtension()
    {
        Assert.Null(GameLibraryScanner.Inspect(Path.Combine(Path.GetTempPath(), "not-a-disc.txt")));
    }

    [Fact]
    public void Scan_FindsCoverArtNextToADisc()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);

        var coverPath = Path.Combine(directory.Path, "game.png");
        File.WriteAllBytes(coverPath, [0x89, 0x50, 0x4E, 0x47]);

        GameLibraryEntry entry = Assert.Single(GameLibraryScanner.Scan([directory.Path]));

        Assert.Equal(coverPath, entry.CoverPath);
    }

    [Fact]
    public void FindCover_ReturnsEmptyWhenThereIsNoSiblingImage()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        File.WriteAllBytes(isoPath, new byte[2048]);

        Assert.Equal(string.Empty, GameLibraryScanner.FindCover(isoPath));
    }

    [Fact]
    public void Scan_UsesConfiguredCoverDirectory()
    {
        using var discs = new TempDirectory();
        using var covers = new TempDirectory();
        var isoPath = Path.Combine(discs.Path, "Battle Chess (Europe).iso");
        WriteIso(isoPath, sectors: 1);
        var coverPath = Path.Combine(covers.Path, "Battle Chess (Europe).png");
        File.WriteAllBytes(coverPath, [0x89, 0x50, 0x4E, 0x47]);

        GameLibraryEntry entry = Assert.Single(
            GameLibraryScanner.Scan([discs.Path], coverDirectory: covers.Path));

        Assert.Equal(coverPath, entry.CoverPath);
    }

    [Fact]
    public void FindCover_PrefersSiblingOverConfiguredDirectory()
    {
        using var discs = new TempDirectory();
        using var covers = new TempDirectory();
        var isoPath = Path.Combine(discs.Path, "game.iso");
        WriteIso(isoPath, sectors: 1);
        var sibling = Path.Combine(discs.Path, "game.png");
        File.WriteAllBytes(sibling, [0x89, 0x50, 0x4E, 0x47]);
        File.WriteAllBytes(
            Path.Combine(covers.Path, "game.png"),
            [0x89, 0x50, 0x4E, 0x47]);

        Assert.Equal(sibling, GameLibraryScanner.FindCover(isoPath, covers.Path));
    }

    [Fact]
    public void FindCover_FallsBackToConfiguredDirectory()
    {
        using var discs = new TempDirectory();
        using var covers = new TempDirectory();
        var isoPath = Path.Combine(discs.Path, "game.iso");
        WriteIso(isoPath, sectors: 1);
        var coverPath = Path.Combine(covers.Path, "game.jpg");
        File.WriteAllBytes(coverPath, [0xFF, 0xD8, 0xFF, 0xD9]);

        Assert.Equal(coverPath, GameLibraryScanner.FindCover(isoPath, covers.Path));
    }

    [Fact]
    public void FindCover_PrefersPngOverJpgInConfiguredDirectory()
    {
        using var discs = new TempDirectory();
        using var covers = new TempDirectory();
        var isoPath = Path.Combine(discs.Path, "game.iso");
        WriteIso(isoPath, sectors: 1);
        var pngPath = Path.Combine(covers.Path, "game.png");
        File.WriteAllBytes(pngPath, [0x89, 0x50, 0x4E, 0x47]);
        File.WriteAllBytes(Path.Combine(covers.Path, "game.jpg"), [0xFF, 0xD8, 0xFF, 0xD9]);

        Assert.Equal(pngPath, GameLibraryScanner.FindCover(isoPath, covers.Path));
    }

    [Fact]
    public void BeginScan_AppliesCoversToCachedEntries()
    {
        using var discs = new TempDirectory();
        using var covers = new TempDirectory();
        var isoPath = Path.Combine(discs.Path, "game.iso");
        WriteIso(isoPath, sectors: 1);
        var coverPath = Path.Combine(covers.Path, "game.png");
        File.WriteAllBytes(coverPath, [0x89, 0x50, 0x4E, 0x47]);
        var cachePath = Path.Combine(discs.Path, "library-cache.json");

        GameLibraryEntry first = Assert.Single(
            GameLibraryScanner.Scan([discs.Path], cachePath: cachePath, coverDirectory: covers.Path));
        Assert.Equal(coverPath, first.CoverPath);

        GameLibraryScanResult cached = GameLibraryScanner.BeginScan(
            [discs.Path],
            cachePath: cachePath,
            coverDirectory: covers.Path);
        GameLibraryEntry cachedEntry = Assert.Single(cached.Entries);
        Assert.False(cachedEntry.Pending);
        Assert.Equal(coverPath, cachedEntry.CoverPath);
    }

    [Fact]
    public void LoadCachedEntries_ReturnsCachedEntriesWithoutWalkingFolders()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);
        var cachePath = Path.Combine(directory.Path, "library-cache.json");
        Assert.Single(GameLibraryScanner.Scan([directory.Path], cachePath: cachePath));

        File.Delete(isoPath);
        IReadOnlyList<GameLibraryEntry> cached = GameLibraryScanner.LoadCachedEntries(
            [directory.Path],
            cachePath);

        GameLibraryEntry entry = Assert.Single(cached);
        Assert.Equal(3, entry.SectorCount);
        Assert.False(entry.Pending);
        Assert.Equal(string.Empty, entry.Error);
    }

    [Fact]
    public void LoadCachedEntries_IgnoresFoldersOutsideTheConfiguredLibrary()
    {
        using var included = new TempDirectory();
        using var excluded = new TempDirectory();
        var includedPath = Path.Combine(included.Path, "included.iso");
        var excludedPath = Path.Combine(excluded.Path, "excluded.iso");
        WriteIso(includedPath, sectors: 1);
        WriteIso(excludedPath, sectors: 2);
        var cachePath = Path.Combine(included.Path, "library-cache.json");
        Assert.Equal(2, GameLibraryScanner.Scan([included.Path, excluded.Path], cachePath: cachePath).Count);

        IReadOnlyList<GameLibraryEntry> cached = GameLibraryScanner.LoadCachedEntries(
            [included.Path],
            cachePath);

        GameLibraryEntry entry = Assert.Single(cached);
        Assert.Equal(includedPath, entry.Path);
    }

    [Fact]
    public void Scan_UsesCachedMetadataForUnchangedFiles()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);
        var cachePath = Path.Combine(directory.Path, "library-cache.json");

        GameLibraryEntry first = Assert.Single(
            GameLibraryScanner.Scan([directory.Path], cachePath: cachePath));
        Assert.Equal(3, first.SectorCount);
        Assert.True(File.Exists(cachePath));
        Assert.False(File.Exists(cachePath + ".tmp"));

        using (new FileStream(isoPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            GameLibraryEntry cached = Assert.Single(
                GameLibraryScanner.Scan([directory.Path], cachePath: cachePath));
            Assert.Equal(3, cached.SectorCount);
            Assert.Equal(string.Empty, cached.Error);
        }

        WriteIso(isoPath, sectors: 5);
        File.SetLastWriteTimeUtc(isoPath, DateTime.UtcNow.AddMinutes(1));
        GameLibraryEntry changed = Assert.Single(
            GameLibraryScanner.Scan([directory.Path], cachePath: cachePath));
        Assert.Equal(5, changed.SectorCount);
    }

    [Fact]
    public void BeginScan_ListsFilesBeforeMetadataInspection()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);
        var cachePath = Path.Combine(directory.Path, "library-cache.json");

        GameLibraryScanResult initial = GameLibraryScanner.BeginScan(
            [directory.Path],
            cachePath: cachePath);
        GameLibraryEntry placeholder = Assert.Single(initial.Entries);
        Assert.True(placeholder.Pending);
        Assert.Equal("game", placeholder.Name);
        Assert.Single(initial.PendingPaths);

        GameLibraryEntry enriched = Assert.Single(
            GameLibraryScanner.InspectPending(initial.PendingPaths, cachePath));
        Assert.False(enriched.Pending);
        Assert.Equal(3, enriched.SectorCount);

        GameLibraryScanResult cached = GameLibraryScanner.BeginScan(
            [directory.Path],
            cachePath: cachePath);
        GameLibraryEntry cachedEntry = Assert.Single(cached.Entries);
        Assert.False(cachedEntry.Pending);
        Assert.Equal(3, cachedEntry.SectorCount);
        Assert.Empty(cached.PendingPaths);
    }

    [Fact]
    public void Scan_CanListDuplicateCopiesWhenDeduplicationIsDisabled()
    {
        using var directory = new TempDirectory();
        WriteIso(Path.Combine(directory.Path, "game (GoodTools).iso"), sectors: 3);
        WriteIso(Path.Combine(directory.Path, "game (Redump).iso"), sectors: 3);

        GameLibraryEntry deduplicated = Assert.Single(GameLibraryScanner.Scan([directory.Path]));
        Assert.Equal(3, deduplicated.SectorCount);

        IReadOnlyList<GameLibraryEntry> all = GameLibraryScanner.Scan(
            [directory.Path],
            deduplicate: false);
        Assert.Equal(2, all.Count);
        Assert.All(all, entry => Assert.Equal(3, entry.SectorCount));
        Assert.Single(all.Select(entry => entry.GameId).Distinct(StringComparer.OrdinalIgnoreCase));

        GameLibraryScanResult listed = GameLibraryScanner.BeginScan(
            [directory.Path],
            deduplicate: false);
        Assert.Equal(2, listed.ImageCount);
        Assert.Equal(2, listed.Entries.Count);
    }

    [Fact]
    public void Scan_DeduplicatesTheSameGameFoundInMultipleFolders()
    {
        using var first = new TempDirectory();
        using var second = new TempDirectory();
        var firstPath = Path.Combine(first.Path, "game.iso");
        WriteIso(firstPath, sectors: 3);
        WriteIso(Path.Combine(second.Path, "game (copy).iso"), sectors: 3);

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan([first.Path, second.Path]);

        GameLibraryEntry entry = Assert.Single(entries);
        Assert.Equal(firstPath, entry.Path);
        Assert.Equal(3, entry.SectorCount);
        Assert.Equal(string.Empty, entry.Error);
    }

    [Fact]
    public void Deduplicate_PrefersAReadableCopyOfTheSameGame()
    {
        const string gameId = "0123456789abcdef0123456789abcdef";
        var unreadable = new GameLibraryEntry(
            "bad.iso",
            "ISO",
            0,
            gameId,
            "Game",
            false,
            "broken image");
        var readable = new GameLibraryEntry(
            "good.iso",
            "ISO",
            3,
            gameId,
            "Game",
            true,
            string.Empty);

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Deduplicate([unreadable, readable]);

        GameLibraryEntry entry = Assert.Single(entries);
        Assert.Equal("good.iso", entry.Path);
        Assert.Equal(string.Empty, entry.Error);
    }

    [Fact]
    public void Scan_RebuildsACorruptCache()
    {
        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);
        var cachePath = Path.Combine(directory.Path, "library-cache.json");
        File.WriteAllText(cachePath, "{ this is not json");

        GameLibraryEntry entry = Assert.Single(
            GameLibraryScanner.Scan([directory.Path], cachePath: cachePath));

        Assert.Equal(3, entry.SectorCount);
        Assert.Equal(string.Empty, entry.Error);
    }

    [Fact]
    public void Scan_ToleratesAnInvalidFileTimestamp()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TempDirectory();
        var isoPath = Path.Combine(directory.Path, "game.iso");
        WriteIso(isoPath, sectors: 3);
        var cachePath = Path.Combine(directory.Path, "library-cache.json");

        Assert.True(TestFileTimes.TrySetInvalidLastWriteTime(isoPath));
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = new FileInfo(isoPath).LastWriteTimeUtc);

        GameLibraryScanResult initial = GameLibraryScanner.BeginScan(
            [directory.Path],
            cachePath: cachePath);
        Assert.Single(initial.Entries);
        Assert.Single(initial.PendingPaths);
        Assert.Equal(1, initial.ImageCount);

        GameLibraryEntry enriched = Assert.Single(
            GameLibraryScanner.InspectPending(initial.PendingPaths, cachePath));
        Assert.Equal(3, enriched.SectorCount);
        Assert.Equal(string.Empty, enriched.Error);

        // The cached record has no timestamp, so unchanged files still reuse it instead
        // of reopening and hashing the image on every scan.
        GameLibraryScanResult cached = GameLibraryScanner.BeginScan(
            [directory.Path],
            cachePath: cachePath);
        GameLibraryEntry cachedEntry = Assert.Single(cached.Entries);
        Assert.False(cachedEntry.Pending);
        Assert.Equal(3, cachedEntry.SectorCount);
        Assert.Empty(cached.PendingPaths);
    }

    private static void WriteZip(string path, IReadOnlyDictionary<string, byte[]> entries)
    {
        using FileStream stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (KeyValuePair<string, byte[]> entry in entries)
        {
            ZipArchiveEntry zipEntry = archive.CreateEntry(entry.Key);
            using Stream entryStream = zipEntry.Open();
            entryStream.Write(entry.Value);
        }
    }

    private static void WriteIso(string path, int sectors)
    {
        File.WriteAllBytes(path, BuildIso(sectors));
    }

    private static byte[] BuildIso(int sectors)
    {
        var data = new byte[2048 * sectors];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(0xA5 ^ (i & 0xFF));
        }

        return data;
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"fivedo-lib-{Guid.NewGuid():N}");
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
