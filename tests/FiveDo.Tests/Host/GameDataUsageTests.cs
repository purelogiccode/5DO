using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-62 per-game data usage, scoped deletion, and orphan cleanup.</summary>
public sealed class GameDataUsageTests
{
    [Fact]
    public void Inspect_ReportsEveryCategoryAndMatchesFileSizes()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);

        GameDataUsage usage = fixture.Service.Inspect(fixture.Game);

        Assert.Equal("ABCD1234", usage.Game.GameId);
        Assert.True(usage.HasData);
        Assert.Equal(7, usage.Categories.Count);
        Assert.Equal(6, usage.Get(GameDataCategory.SaveStates).FileCount);
        Assert.Equal(2, usage.Get(GameDataCategory.Screenshots).FileCount);
        Assert.Equal(1, usage.Get(GameDataCategory.Recordings).FileCount);
        Assert.Equal(1, usage.Get(GameDataCategory.Cheats).FileCount);
        Assert.Equal(3, usage.Get(GameDataCategory.Patches).FileCount);
        Assert.Equal(1, usage.Get(GameDataCategory.Covers).FileCount);
        Assert.Equal(2, usage.Get(GameDataCategory.Metadata).FileCount);

        foreach (GameDataCategoryUsage category in usage.Categories)
        {
            Assert.Equal(category.Items.Sum(item => item.Size), category.TotalBytes);
            foreach (GameDataItem item in category.Items.Where(item => item.Kind == GameDataItemKind.File))
            {
                Assert.Equal(new FileInfo(item.Path).Length, item.Size);
            }
        }

        Assert.Equal(usage.Categories.Sum(category => category.TotalBytes), usage.TotalBytes);
        Assert.All(
            usage.Get(GameDataCategory.SaveStates).Items,
            item => Assert.StartsWith(fixture.SaveDirectory, item.Path, StringComparison.OrdinalIgnoreCase));
        Assert.All(
            usage.Get(GameDataCategory.Screenshots).Items,
            item => Assert.StartsWith(fixture.ScreenshotDirectory, item.Path, StringComparison.OrdinalIgnoreCase));
        Assert.All(
            usage.Get(GameDataCategory.Cheats).Items,
            item => Assert.StartsWith(fixture.CheatsDirectory, item.Path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DeleteCategory_RemovesOnlyThatGamesScreenshotFiles()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);
        string otherScreenshot = Path.Combine(fixture.ScreenshotDirectory, "Other Game-20261212-120000-f000001.png");
        File.WriteAllBytes(otherScreenshot, new byte[64]);

        GameDataDeleteResult result = fixture.Service.DeleteCategory(
            fixture.Game,
            GameDataCategory.Screenshots);

        Assert.True(result.Ok);
        Assert.Equal(2, result.Deleted);
        Assert.False(File.Exists(fixture.ScreenshotPath));
        Assert.False(File.Exists(fixture.ScreenshotPath + ".json"));
        Assert.True(File.Exists(otherScreenshot));
        Assert.True(File.Exists(fixture.RecordingPath));
        Assert.True(File.Exists(fixture.CheatPath));
        Assert.Equal(0, fixture.Service.Inspect(fixture.Game).Get(GameDataCategory.Screenshots).FileCount);
    }

    [Fact]
    public void DeleteCategory_RemovesMetadataAndPathKeyedStateRecords()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);
        Assert.NotNull(LibraryMetadataCatalog.Load(fixture.MetadataPath).Find("ABCD1234", fixture.DiscPath));
        Assert.NotNull(LibraryStateStore.Load(fixture.LibraryStatePath).Find("ABCD1234", fixture.DiscPath));

        GameDataDeleteResult result = fixture.Service.DeleteCategory(
            fixture.Game,
            GameDataCategory.Metadata);

        Assert.True(result.Ok);
        Assert.Equal(2, result.Deleted);
        Assert.True(File.Exists(fixture.MetadataPath));
        Assert.True(File.Exists(fixture.LibraryStatePath));
        Assert.Null(LibraryMetadataCatalog.Load(fixture.MetadataPath).Find("ABCD1234", fixture.DiscPath));
        Assert.Null(LibraryStateStore.Load(fixture.LibraryStatePath).Find("ABCD1234", fixture.DiscPath));
    }

    [Fact]
    public void DeleteCategory_RefusesUserPatchAndSharedCoverFiles()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);

        GameDataDeleteResult patches = fixture.Service.DeleteCategory(
            fixture.Game,
            GameDataCategory.Patches);
        Assert.True(patches.Ok);
        Assert.Equal(1, patches.Deleted);
        Assert.Equal(2, patches.Refused.Count);
        Assert.True(File.Exists(fixture.PatchPath));
        Assert.True(File.Exists(fixture.PatchedPath));
        Assert.Null(fixture.Settings.GetDiscPatchProfile("ABCD1234"));
        Assert.True(fixture.Service.ConsumeSettingsChanged());

        var cachedCover = Path.Combine(fixture.CoverCacheDirectory, "images", "abc.webp");
        Directory.CreateDirectory(Path.GetDirectoryName(cachedCover)!);
        File.WriteAllBytes(cachedCover, new byte[32]);
        GameDataGame cachedGame = fixture.Game with { CoverPath = cachedCover };
        GameDataCategoryUsage covers = fixture.Service.Inspect(cachedGame).Get(GameDataCategory.Covers);
        GameDataItem item = Assert.Single(covers.Items);
        Assert.False(item.CanDelete);
        Assert.Contains("shared", item.RefusalReason, StringComparison.OrdinalIgnoreCase);

        GameDataDeleteResult deleted = fixture.Service.DeleteCategory(
            cachedGame,
            GameDataCategory.Covers);
        Assert.Equal(0, deleted.Deleted);
        Assert.Single(deleted.Refused);
        Assert.True(File.Exists(cachedCover));
    }

    [Fact]
    public void ScanOrphans_ReportsThirtyTwoCharacterCheatFiles()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);
        string orphanCheat = Path.Combine(
            fixture.CheatsDirectory,
            "0123456789ABCDEF0123456789ABCDEF.json");
        File.WriteAllText(orphanCheat, "{}");

        GameDataOrphanScan scan = fixture.Service.ScanOrphans([fixture.Game]);

        Assert.Contains(
            scan.Items,
            item => string.Equals(item.Path, orphanCheat, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ScanOrphans_IsDryRunAndCleanRemovesOnlyOrphanedData()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);

        string orphanDirectory = SaveStateLayout.GetGameDirectory(
            fixture.SaveDirectory,
            "DEADBEEF");
        Directory.CreateDirectory(orphanDirectory);
        string orphanState = Path.Combine(orphanDirectory, "slot-02.tdos");
        File.WriteAllBytes(orphanState, new byte[32]);
        File.WriteAllText(
            Path.Combine(orphanDirectory, "slot-02.json"),
            JsonSerializer.Serialize(
                new SaveStateSlotMetadata(
                    2,
                    "DEADBEEF",
                    "Removed Game",
                    DateTimeOffset.UtcNow,
                    10),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
        string orphanScreenshot = Path.Combine(
            fixture.ScreenshotDirectory,
            "Removed Game-20261212-130000-f000002.png");
        File.WriteAllBytes(orphanScreenshot, new byte[48]);
        string orphanRecording = Path.Combine(
            fixture.ScreenshotDirectory,
            "Removed Game-20261212-130000.gif");
        File.WriteAllBytes(orphanRecording, new byte[24]);
        string orphanCheat = Path.Combine(fixture.CheatsDirectory, "DEADBEEF.json");
        File.WriteAllText(orphanCheat, "{}");
        LibraryMetadataStore.Upsert(
            new LibraryMetadataRecord
            {
                GameId = "DEADBEEF",
                Path = Path.Combine(folder.Path, "Removed Game.iso"),
                Title = "Removed Game",
            },
            fixture.MetadataPath);
        LibraryState state = LibraryStateStore.Load(fixture.LibraryStatePath);
        state.Games["id:DEADBEEF"] = new LibraryGameState { PlaytimeSeconds = 5 };
        LibraryStateStore.Save(state, fixture.LibraryStatePath);
        fixture.Settings.SetDiscPatchProfile(
            "DEADBEEF",
            new DiscPatchProfile
            {
                GameName = "Removed Game",
                PatchPath = Path.Combine(folder.Path, "removed.ips"),
            });

        GameDataOrphanScan scan = fixture.Service.ScanOrphans([fixture.Game]);

        Assert.True(scan.HasItems);
        Assert.Contains(
            scan.Items,
            item => string.Equals(item.Path, orphanState, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            scan.Items,
            item => string.Equals(item.Path, orphanScreenshot, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            scan.Items,
            item => string.Equals(item.Path, orphanRecording, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            scan.Items,
            item => string.Equals(item.Path, orphanCheat, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            scan.Items,
            item => item.Kind == GameDataItemKind.MetadataRecord
                && string.Equals(item.Key, "id:DEADBEEF", StringComparison.Ordinal));
        Assert.Contains(
            scan.Items,
            item => item.Kind == GameDataItemKind.LibraryStateRecord
                && string.Equals(item.Key, "id:DEADBEEF", StringComparison.Ordinal));
        Assert.Contains(
            scan.Items,
            item => item.Kind == GameDataItemKind.PatchProfile
                && string.Equals(item.Key, "DEADBEEF", StringComparison.Ordinal));
        Assert.True(File.Exists(orphanState));
        Assert.True(File.Exists(orphanScreenshot));
        Assert.True(File.Exists(orphanRecording));
        Assert.True(File.Exists(orphanCheat));

        GameDataDeleteResult cleanup = fixture.Service.CleanOrphans(scan);

        Assert.True(cleanup.Ok);
        Assert.False(File.Exists(orphanState));
        Assert.False(File.Exists(orphanScreenshot));
        Assert.False(File.Exists(orphanRecording));
        Assert.False(File.Exists(orphanCheat));
        Assert.Null(LibraryMetadataCatalog.Load(fixture.MetadataPath).Find("DEADBEEF", string.Empty));
        Assert.False(LibraryStateStore.Load(fixture.LibraryStatePath).Games.ContainsKey("id:DEADBEEF"));
        Assert.Null(fixture.Settings.GetDiscPatchProfile("DEADBEEF"));
        Assert.True(fixture.Service.ConsumeSettingsChanged());

        Assert.True(File.Exists(fixture.StatePath));
        Assert.True(File.Exists(fixture.ScreenshotPath));
        Assert.True(File.Exists(fixture.RecordingPath));
        Assert.True(File.Exists(fixture.CheatPath));
        Assert.NotNull(LibraryMetadataCatalog.Load(fixture.MetadataPath).Find("ABCD1234", fixture.DiscPath));
        Assert.NotNull(LibraryStateStore.Load(fixture.LibraryStatePath).Find("ABCD1234", fixture.DiscPath));
    }

    [Fact]
    public void OrphanAndCategoryCleanup_IgnoreUnrelatedFilesInSharedFolders()
    {
        using var folder = new TempFolder();
        Fixture fixture = CreateFixture(folder);
        string personalImage = Path.Combine(fixture.ScreenshotDirectory, "Test Game.png");
        string personalVideo = Path.Combine(fixture.ScreenshotDirectory, "holiday.mp4");
        string personalJson = Path.Combine(fixture.CheatsDirectory, "notes.json");
        File.WriteAllBytes(personalImage, new byte[16]);
        File.WriteAllBytes(personalVideo, new byte[16]);
        File.WriteAllText(personalJson, "{}");

        GameDataUsage usage = fixture.Service.Inspect(fixture.Game);
        Assert.Equal(2, usage.Get(GameDataCategory.Screenshots).FileCount);

        GameDataOrphanScan scan = fixture.Service.ScanOrphans([fixture.Game]);
        Assert.DoesNotContain(
            scan.Items,
            item => string.Equals(item.Path, personalImage, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Path, personalVideo, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Path, personalJson, StringComparison.OrdinalIgnoreCase));

        GameDataDeleteResult categoryCleanup = fixture.Service.DeleteCategory(
            fixture.Game,
            GameDataCategory.Screenshots);
        Assert.Equal(2, categoryCleanup.Deleted);
        Assert.True(File.Exists(personalImage));

        GameDataDeleteResult orphanCleanup = fixture.Service.CleanOrphans(scan);
        Assert.True(orphanCleanup.Ok);
        Assert.True(File.Exists(personalImage));
        Assert.True(File.Exists(personalVideo));
        Assert.True(File.Exists(personalJson));
    }

    private static Fixture CreateFixture(TempFolder folder)
    {
        string root = folder.Path;
        string save = Path.Combine(root, "states");
        string screens = Path.Combine(root, "screenshots");
        string cheats = Path.Combine(root, "cheats");
        string covers = Path.Combine(root, "covers");
        string cache = Path.Combine(root, "cover-cache");
        Directory.CreateDirectory(save);
        Directory.CreateDirectory(screens);
        Directory.CreateDirectory(cheats);
        Directory.CreateDirectory(covers);
        Directory.CreateDirectory(cache);

        string disc = Path.Combine(root, "Test Game.iso");
        File.WriteAllBytes(disc, new byte[4096]);
        string metadataPath = Path.Combine(root, "library-metadata.json");
        string libraryStatePath = Path.Combine(root, "library-state.json");
        string gameDirectory = SaveStateLayout.GetGameDirectory(save, "ABCD1234");
        string otherGameDirectory = SaveStateLayout.GetGameDirectory(save, "0BADF00D");
        Directory.CreateDirectory(gameDirectory);
        Directory.CreateDirectory(otherGameDirectory);
        string statePath = Path.Combine(gameDirectory, "slot-00.tdos");
        File.WriteAllBytes(statePath, new byte[128]);
        File.WriteAllText(
            Path.Combine(gameDirectory, "slot-00.json"),
            JsonSerializer.Serialize(
                new SaveStateSlotMetadata(
                    0,
                    "ABCD1234",
                    "Test Game",
                    DateTimeOffset.UtcNow,
                    100),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
        File.WriteAllBytes(Path.Combine(gameDirectory, "slot-00.png"), new byte[16]);
        File.WriteAllBytes(Path.Combine(otherGameDirectory, "slot-01.tdos"), new byte[32]);
        File.WriteAllText(
            Path.Combine(otherGameDirectory, "slot-01.json"),
            JsonSerializer.Serialize(
                new SaveStateSlotMetadata(
                    1,
                    "0BADF00D",
                    "Other Game",
                    DateTimeOffset.UtcNow,
                    20),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));

        string autoSaveDirectory = SaveStateLayout.GetAutoSaveDirectory(save, "ABCD1234");
        Directory.CreateDirectory(autoSaveDirectory);
        File.WriteAllBytes(Path.Combine(autoSaveDirectory, "slot-00.tdos"), new byte[96]);
        File.WriteAllText(
            Path.Combine(autoSaveDirectory, "slot-00.json"),
            JsonSerializer.Serialize(
                new SaveStateSlotMetadata(
                    0,
                    "ABCD1234",
                    "Test Game",
                    DateTimeOffset.UtcNow,
                    90),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
        File.WriteAllBytes(Path.Combine(autoSaveDirectory, "slot-00.png"), new byte[12]);

        string screenshot = Path.Combine(screens, "Test Game-20261212-120000-f000123.png");
        File.WriteAllBytes(screenshot, new byte[80]);
        new ScreenshotMetadata
        {
            GameName = "Test Game",
            GameId = "ABCD1234",
            Frame = 123,
        }.Save(screenshot);
        string recording = Path.Combine(screens, "Test Game-20261212-120000.gif");
        File.WriteAllBytes(recording, new byte[40]);
        string cheat = Path.Combine(cheats, "ABCD1234.json");
        File.WriteAllText(cheat, "{}");

        string cover = Path.Combine(covers, "Test Game.png");
        File.WriteAllBytes(cover, new byte[24]);
        string patch = Path.Combine(root, "test.ips");
        File.WriteAllBytes(patch, new byte[8]);
        string patched = Path.Combine(root, "Test Game-patched.iso");
        File.WriteAllBytes(patched, new byte[64]);

        var settings = new AppSettings
        {
            SaveDirectory = save,
            ScreenshotDirectory = screens,
            CheatsDirectory = cheats,
            CoverDirectory = covers,
            SaveSlotCount = 10,
        };
        settings.SetDiscPatchProfile(
            "ABCD1234",
            new DiscPatchProfile
            {
                GameName = "Test Game",
                PatchPath = patch,
                OutputPath = patched,
                LastUsedUtc = DateTime.UtcNow,
            });

        LibraryMetadataStore.Upsert(
            new LibraryMetadataRecord
            {
                GameId = "ABCD1234",
                Path = disc,
                Title = "Test Game",
                Developer = "Test Studio",
            },
            metadataPath);
        LibraryState state = LibraryStateStore.Load(libraryStatePath);
        state.Games["path:" + Path.GetFullPath(disc)] = new LibraryGameState
        {
            PlaytimeSeconds = 42,
            Favorite = true,
        };
        LibraryStateStore.Save(state, libraryStatePath);

        var options = new GameDataOptions
        {
            Settings = settings,
            SaveDirectory = save,
            ScreenshotDirectory = screens,
            CheatsDirectory = cheats,
            CoverDirectory = covers,
            CoverCacheDirectory = cache,
            MetadataPath = metadataPath,
            LibraryStatePath = libraryStatePath,
            SlotCount = 10,
        };
        return new Fixture(
            settings,
            new GameDataService(options),
            new GameDataGame("ABCD1234", "Test Game", disc, cover),
            save,
            screens,
            cheats,
            cache,
            disc,
            metadataPath,
            libraryStatePath,
            statePath,
            screenshot,
            recording,
            cheat,
            patch,
            patched);
    }

    private sealed record Fixture(
        AppSettings Settings,
        GameDataService Service,
        GameDataGame Game,
        string SaveDirectory,
        string ScreenshotDirectory,
        string CheatsDirectory,
        string CoverCacheDirectory,
        string DiscPath,
        string MetadataPath,
        string LibraryStatePath,
        string StatePath,
        string ScreenshotPath,
        string RecordingPath,
        string CheatPath,
        string PatchPath,
        string PatchedPath);

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-game-data-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup for a temporary test folder.
            }
        }
    }
}
