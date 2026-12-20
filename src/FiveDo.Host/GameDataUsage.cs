using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FiveDo.Cheats;

namespace FiveDo.Host;

/// <summary>Categories of per-game data tracked by the data manager.</summary>
public enum GameDataCategory
{
    /// <summary>Manual save states and the rolling autosave.</summary>
    SaveStates,

    /// <summary>Screenshot images and their JSON sidecars.</summary>
    Screenshots,

    /// <summary>GIF, MP4, and WAV captures in the screenshot folder.</summary>
    Recordings,

    /// <summary>Per-game cheat files.</summary>
    Cheats,

    /// <summary>Disc-patch files, patched images, and the saved patch profile.</summary>
    Patches,

    /// <summary>Local or cached cover art resolved for the game.</summary>
    Covers,

    /// <summary>Offline metadata and library state records.</summary>
    Metadata,
}

/// <summary>How a <see cref="GameDataItem"/> is removed.</summary>
public enum GameDataItemKind
{
    /// <summary>A normal file on disk.</summary>
    File,

    /// <summary>A record inside <c>library-metadata.json</c>.</summary>
    MetadataRecord,

    /// <summary>A record inside <c>library-state.json</c>.</summary>
    LibraryStateRecord,

    /// <summary>A profile inside <c>settings.json</c>.</summary>
    PatchProfile,
}

/// <summary>One file or record attributed to a game.</summary>
/// <param name="Category">Owning data category.</param>
/// <param name="Kind">Removal mechanism.</param>
/// <param name="Path">File path, or the JSON document that owns a record.</param>
/// <param name="Key">Record key for non-file items; empty for files.</param>
/// <param name="Size">Size in bytes, or the estimated serialized record size.</param>
/// <param name="Description">Short user-facing description.</param>
/// <param name="CanDelete">Whether the item may be removed by this service.</param>
/// <param name="RefusalReason">Why deletion is refused, or an empty string.</param>
public sealed record GameDataItem(
    GameDataCategory Category,
    GameDataItemKind Kind,
    string Path,
    string Key,
    long Size,
    string Description,
    bool CanDelete,
    string RefusalReason = "")
{
    /// <summary>Gets the human-readable size.</summary>
    public string SizeText => GameDataUsage.FormatBytes(Size);

    /// <summary>Gets a one-line label for lists and CLI output.</summary>
    public string DisplayText => $"{Description} - {SizeText}";
}

/// <summary>Files and records in one data category.</summary>
/// <param name="Category">Data category.</param>
/// <param name="Items">Items attributed to the category.</param>
public sealed record GameDataCategoryUsage(
    GameDataCategory Category,
    IReadOnlyList<GameDataItem> Items)
{
    /// <summary>Gets the category label.</summary>
    public string DisplayName => Category switch
    {
        GameDataCategory.SaveStates => "Save states",
        GameDataCategory.Screenshots => "Screenshots",
        GameDataCategory.Recordings => "Recordings",
        GameDataCategory.Cheats => "Cheats",
        GameDataCategory.Patches => "Patches",
        GameDataCategory.Covers => "Covers",
        _ => "Metadata",
    };

    /// <summary>Gets the number of files and records in the category.</summary>
    public int FileCount => Items.Count;

    /// <summary>Gets the total size in bytes.</summary>
    public long TotalBytes => Items.Sum(item => item.Size);

    /// <summary>Gets a value indicating whether the category has anything to show.</summary>
    public bool HasItems => Items.Count > 0;

    /// <summary>Gets a value indicating whether at least one item can be removed.</summary>
    public bool CanDelete => Items.Any(item => item.CanDelete);

    /// <summary>Gets the compact count and size line.</summary>
    public string SummaryText => string.Create(
        CultureInfo.InvariantCulture,
        $"{FileCount} item(s) - {GameDataUsage.FormatBytes(TotalBytes)}");

    /// <summary>Gets the first item path for the open-folder action.</summary>
    public string PathText => Items.Count > 0 ? Items[0].Path : string.Empty;
}

/// <summary>Disk usage and file inventory for one game.</summary>
/// <param name="Game">Game identity used for the inspection.</param>
/// <param name="Categories">One entry per category, in display order.</param>
public sealed record GameDataUsage(GameDataGame Game, IReadOnlyList<GameDataCategoryUsage> Categories)
{
    /// <summary>Gets the total size in bytes.</summary>
    public long TotalBytes => Categories.Sum(category => category.TotalBytes);

    /// <summary>Gets a value indicating whether any data was found.</summary>
    public bool HasData => Categories.Any(category => category.HasItems);

    /// <summary>Gets the human-readable total size.</summary>
    public string TotalSizeText => FormatBytes(TotalBytes);

    /// <summary>Gets one category by name.</summary>
    /// <param name="category">Category to find.</param>
    /// <returns>The category usage.</returns>
    public GameDataCategoryUsage Get(GameDataCategory category)
    {
        return Categories.First(candidate => candidate.Category == category);
    }

    /// <summary>Formats a byte count for display.</summary>
    /// <param name="bytes">Byte count.</param>
    /// <returns>A compact human-readable size.</returns>
    public static string FormatBytes(long bytes)
    {
        const double Kilobyte = 1024;
        const double Megabyte = Kilobyte * 1024;
        const double Gigabyte = Megabyte * 1024;
        return bytes switch
        {
            >= (long)Gigabyte => string.Create(
                CultureInfo.InvariantCulture,
                $"{bytes / Gigabyte:0.##} GB"),
            >= (long)Megabyte => string.Create(
                CultureInfo.InvariantCulture,
                $"{bytes / Megabyte:0.##} MB"),
            >= (long)Kilobyte => string.Create(
                CultureInfo.InvariantCulture,
                $"{bytes / Kilobyte:0.#} KB"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
        };
    }
}

/// <summary>A game used for data inspection and orphan matching.</summary>
/// <param name="GameId">4DO game ID, or an empty string.</param>
/// <param name="GameName">Display title.</param>
/// <param name="DiscPath">Full disc path, or an empty string for a placeholder.</param>
/// <param name="CoverPath">Resolved cover path, or an empty string.</param>
public sealed record GameDataGame(
    string GameId,
    string GameName,
    string DiscPath,
    string CoverPath = "")
{
    /// <summary>Creates a query from a scanner entry.</summary>
    /// <param name="entry">Library entry.</param>
    /// <returns>The data query.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the entry is null.</exception>
    public static GameDataGame FromEntry(GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new GameDataGame(entry.GameId, entry.Name, entry.Path, entry.CoverPath);
    }
}

/// <summary>Configuration that decides which folders and stores are managed.</summary>
public sealed class GameDataOptions
{
    /// <summary>Gets or sets the application settings that own patch profiles.</summary>
    public AppSettings Settings { get; set; } = new();

    /// <summary>Gets or sets a save-state directory override.</summary>
    public string SaveDirectory { get; set; } = string.Empty;

    /// <summary>Gets or sets a screenshot directory override.</summary>
    public string ScreenshotDirectory { get; set; } = string.Empty;

    /// <summary>Gets or sets a cheat directory override.</summary>
    public string CheatsDirectory { get; set; } = string.Empty;

    /// <summary>Gets or sets a local cover directory override.</summary>
    public string CoverDirectory { get; set; } = string.Empty;

    /// <summary>Gets or sets a cover-cache directory override.</summary>
    public string CoverCacheDirectory { get; set; } = string.Empty;

    /// <summary>Gets or sets an offline metadata path override.</summary>
    public string MetadataPath { get; set; } = string.Empty;

    /// <summary>Gets or sets a library-state path override.</summary>
    public string LibraryStatePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the number of manual save slots to inspect.</summary>
    public int SlotCount { get; set; }

    /// <summary>Creates options from persisted settings.</summary>
    /// <param name="settings">Application settings.</param>
    /// <returns>Options that use every configured path.</returns>
    /// <exception cref="ArgumentNullException">Thrown when settings are null.</exception>
    public static GameDataOptions FromSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new GameDataOptions
        {
            Settings = settings,
            SlotCount = settings.SaveSlotCount,
        };
    }
}

/// <summary>Result of a scoped or orphan cleanup.</summary>
/// <param name="Deleted">Number of files or records removed.</param>
/// <param name="BytesFreed">Approximate bytes removed.</param>
/// <param name="Refused">Items that were intentionally not removed.</param>
/// <param name="Errors">Items that failed during removal.</param>
public sealed record GameDataDeleteResult(
    int Deleted,
    long BytesFreed,
    IReadOnlyList<string> Refused,
    IReadOnlyList<string> Errors)
{
    /// <summary>Gets a value indicating whether no deletion failed unexpectedly.</summary>
    public bool Ok => Errors.Count == 0;
}

/// <summary>A dry-run list of data that no longer belongs to a library game.</summary>
/// <param name="Items">Orphan candidates.</param>
public sealed record GameDataOrphanScan(IReadOnlyList<GameDataItem> Items)
{
    /// <summary>Gets the number of candidates.</summary>
    public int Count => Items.Count;

    /// <summary>Gets the total size in bytes.</summary>
    public long TotalBytes => Items.Sum(item => item.Size);

    /// <summary>Gets a value indicating whether any candidate was found.</summary>
    public bool HasItems => Items.Count > 0;

    /// <summary>Gets the human-readable total size.</summary>
    public string TotalSizeText => GameDataUsage.FormatBytes(TotalBytes);
}

/// <summary>
/// Measures and cleans the per-game data written by 5DO.
/// </summary>
/// <remarks>
/// The service only enumerates the configured save, screenshot, cheat, cover, metadata,
/// and library-state locations. File deletion is limited to items it discovered itself;
/// user-owned patch and cover files outside the managed folders are reported but refused.
/// Online cover-cache images are shared by hash and are never treated as a single game's
/// orphaned cover.
/// </remarks>
public sealed class GameDataService
{
    private static readonly GameDataCategory[] Categories =
    [
        GameDataCategory.SaveStates,
        GameDataCategory.Screenshots,
        GameDataCategory.Recordings,
        GameDataCategory.Cheats,
        GameDataCategory.Patches,
        GameDataCategory.Covers,
        GameDataCategory.Metadata,
    ];

    private static readonly string[] RecordingExtensions = [".gif", ".mp4", ".wav"];

    private readonly AppSettings _settings;
    private readonly int _slotCount;
    private bool _settingsChanged;

    /// <summary>Creates a service over the configured data folders.</summary>
    /// <param name="options">Managed paths and settings.</param>
    /// <exception cref="ArgumentNullException">Thrown when options are null.</exception>
    public GameDataService(GameDataOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _settings = options.Settings;
        _slotCount = Math.Clamp(options.SlotCount > 0 ? options.SlotCount : _settings.SaveSlotCount, 1, 100);
        SaveDirectory = ResolvePath(
            options.SaveDirectory,
            () => _settings.ResolveSaveDirectory(),
            Path.Combine(AppSettingsStore.DefaultDirectory, "states"));
        ScreenshotDirectory = ResolvePath(
            options.ScreenshotDirectory,
            () => _settings.ResolveScreenshotDirectory(),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        CheatsDirectory = ResolvePath(
            options.CheatsDirectory,
            () => _settings.ResolveCheatsDirectory(),
            CheatStore.DefaultDirectory);
        CoverDirectory = ResolvePath(
            options.CoverDirectory,
            () => _settings.CoverDirectory,
            string.Empty);
        CoverCacheDirectory = ResolvePath(
            options.CoverCacheDirectory,
            () => CoverDefaults.DefaultCacheDirectory,
            CoverDefaults.DefaultCacheDirectory);
        MetadataPath = ResolvePath(
            options.MetadataPath,
            () => _settings.ResolveLibraryMetadataPath(),
            LibraryMetadataStore.DefaultPath);
        LibraryStatePath = ResolvePath(
            options.LibraryStatePath,
            () => LibraryStateStore.DefaultPath,
            LibraryStateStore.DefaultPath);
    }

    /// <summary>Gets the save-state directory.</summary>
    public string SaveDirectory { get; }

    /// <summary>Gets the screenshot directory.</summary>
    public string ScreenshotDirectory { get; }

    /// <summary>Gets the cheat directory.</summary>
    public string CheatsDirectory { get; }

    /// <summary>Gets the local cover directory, or an empty string.</summary>
    public string CoverDirectory { get; }

    /// <summary>Gets the content-addressed cover cache.</summary>
    public string CoverCacheDirectory { get; }

    /// <summary>Gets the offline metadata file.</summary>
    public string MetadataPath { get; }

    /// <summary>Gets the library-state file.</summary>
    public string LibraryStatePath { get; }

    /// <summary>Gets the settings object that owns patch profiles.</summary>
    public AppSettings Settings => _settings;

    /// <summary>Gets a value indicating whether a patch profile was removed.</summary>
    public bool SettingsChanged => _settingsChanged;

    /// <summary>Consumes the settings-changed flag.</summary>
    /// <returns><see langword="true"/> when patch profiles changed.</returns>
    public bool ConsumeSettingsChanged()
    {
        bool changed = _settingsChanged;
        _settingsChanged = false;
        return changed;
    }

    /// <summary>Measures every managed category for a game.</summary>
    /// <param name="game">Game to inspect.</param>
    /// <returns>The per-category inventory.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the game is null.</exception>
    public GameDataUsage Inspect(GameDataGame game)
    {
        ArgumentNullException.ThrowIfNull(game);
        var items = new List<GameDataItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddSaveStateItems(game, items, seen);
        AddScreenshotItems(game, items, seen);
        AddRecordingItems(game, items, seen);
        AddCheatItems(game, items, seen);
        AddPatchItems(game, items, seen);
        AddCoverItems(game, items, seen);
        AddMetadataItems(game, items, seen);

        var categories = new List<GameDataCategoryUsage>(Categories.Length);
        foreach (GameDataCategory category in Categories)
        {
            categories.Add(new GameDataCategoryUsage(
                category,
                items.Where(item => item.Category == category).ToArray()));
        }

        return new GameDataUsage(game, categories);
    }

    /// <summary>Removes every deletable item in one category for a game.</summary>
    /// <param name="game">Game whose data should be removed.</param>
    /// <param name="category">Category to clear.</param>
    /// <returns>The cleanup result.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the game is null.</exception>
    public GameDataDeleteResult DeleteCategory(GameDataGame game, GameDataCategory category)
    {
        ArgumentNullException.ThrowIfNull(game);
        GameDataUsage usage = Inspect(game);
        return DeleteItems(usage.Get(category).Items);
    }

    /// <summary>
    /// Scans the managed folders for data that no longer belongs to any supplied game.
    /// The scan never deletes anything.
    /// </summary>
    /// <param name="libraryGames">Every game that should keep its data.</param>
    /// <returns>The orphan candidates.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the game sequence is null.</exception>
    public GameDataOrphanScan ScanOrphans(IEnumerable<GameDataGame> libraryGames)
    {
        ArgumentNullException.ThrowIfNull(libraryGames);
        GameDataGame[] games = libraryGames.ToArray();
        var ids = new HashSet<string>(
            games.Select(game => NormalizeGameId(game.GameId)).Where(id => id.Length > 0),
            StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameDataGame game in games)
        {
            AddName(names, game.GameName);
            if (!string.IsNullOrWhiteSpace(game.DiscPath))
            {
                paths.Add(NormalizePath(game.DiscPath));
            }
        }

        var items = new List<GameDataItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddOrphanSaveStates(ids, names, items, seen);
        AddOrphanScreenshots(ids, names, items, seen);
        AddOrphanRecordings(names, items, seen);
        AddOrphanCheats(ids, items, seen);
        AddOrphanPatches(ids, items, seen);
        AddOrphanMetadata(ids, paths, items, seen);
        AddOrphanLibraryState(ids, paths, items, seen);
        items.Sort(static (left, right) =>
        {
            int categoryOrder = left.Category.CompareTo(right.Category);
            return categoryOrder != 0
                ? categoryOrder
                : StringComparer.OrdinalIgnoreCase.Compare(left.Path, right.Path);
        });
        return new GameDataOrphanScan(items);
    }

    /// <summary>Removes the deletable items from an orphan scan.</summary>
    /// <param name="scan">Scan produced by <see cref="ScanOrphans"/>.</param>
    /// <returns>The cleanup result.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the scan is null.</exception>
    public GameDataDeleteResult CleanOrphans(GameDataOrphanScan scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        return DeleteItems(scan.Items);
    }

    private GameDataDeleteResult DeleteItems(IReadOnlyList<GameDataItem> items)
    {
        var deleted = 0;
        long freed = 0;
        var refused = new List<string>();
        var errors = new List<string>();
        foreach (GameDataItem item in items)
        {
            if (!item.CanDelete)
            {
                refused.Add(item.RefusalReason.Length > 0
                    ? $"{item.Path}: {item.RefusalReason}"
                    : item.Path);
                continue;
            }

            try
            {
                bool removed = Remove(item);
                if (removed)
                {
                    deleted++;
                    freed += item.Size;
                }
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException
                or InvalidDataException)
            {
                errors.Add($"{item.Path}: {exception.Message}");
                Serilog.Log.Debug(exception, "Game data item {Path} could not be removed.", item.Path);
            }
        }

        return new GameDataDeleteResult(deleted, freed, refused, errors);
    }

    private bool Remove(GameDataItem item)
    {
        switch (item.Kind)
        {
            case GameDataItemKind.File:
                if (!File.Exists(item.Path))
                {
                    return false;
                }

                File.Delete(item.Path);
                return true;

            case GameDataItemKind.MetadataRecord:
                return RemoveMetadataRecord(item.Path, item.Key);

            case GameDataItemKind.LibraryStateRecord:
                return RemoveLibraryStateRecord(item.Path, item.Key);

            case GameDataItemKind.PatchProfile:
                return RemovePatchProfile(item.Key);

            default:
                return false;
        }
    }

    private void AddSaveStateItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        if (SaveDirectory.Length == 0)
        {
            return;
        }

        try
        {
            SaveStateLayout.MigrateLegacyLayout(SaveDirectory);
            if (!string.IsNullOrWhiteSpace(game.GameId))
            {
                var manager = SaveStateSlotManager.ForGame(SaveDirectory, game.GameId, _slotCount);
                foreach (SaveStateSlotInfo slot in manager.List())
                {
                    if (!slot.Exists || !SaveSlotQuery.MatchesGame(slot, game.GameId, game.GameName))
                    {
                        continue;
                    }

                    AddSaveSlotFiles(items, seen, manager, slot, "Save slot");
                }

                AddAutoSaveFiles(
                    items,
                    seen,
                    AutoSaveManager.ForGame(SaveDirectory, game.GameId),
                    game.GameId,
                    game.GameName);
                return;
            }

            foreach (SaveStateSlotManager manager in SaveStateLayout.EnumerateAllSlotManagers(
                SaveDirectory,
                _slotCount))
            {
                foreach (SaveStateSlotInfo slot in manager.List())
                {
                    if (!slot.Exists || !SaveSlotQuery.MatchesGame(slot, game.GameId, game.GameName))
                    {
                        continue;
                    }

                    AddSaveSlotFiles(items, seen, manager, slot, "Save slot");
                }
            }

            foreach (AutoSaveManager autoSave in SaveStateLayout.EnumerateAllAutoSaveManagers(SaveDirectory))
            {
                AddAutoSaveFiles(items, seen, autoSave, game.GameId, game.GameName);
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Game data could not inspect save states.");
        }
    }

    private void AddSaveSlotFiles(
        List<GameDataItem> items,
        HashSet<string> seen,
        SaveStateSlotManager manager,
        SaveStateSlotInfo slot,
        string label)
    {
        AddFile(
            items,
            seen,
            GameDataCategory.SaveStates,
            slot.StatePath,
            $"{label} {slot.DisplaySlot} state");
        AddFile(
            items,
            seen,
            GameDataCategory.SaveStates,
            manager.GetMetadataPath(slot.Slot),
            $"{label} {slot.DisplaySlot} metadata");
        AddFile(
            items,
            seen,
            GameDataCategory.SaveStates,
            manager.GetThumbnailPath(slot.Slot),
            $"{label} {slot.DisplaySlot} thumbnail");
    }

    private void AddAutoSaveFiles(
        List<GameDataItem> items,
        HashSet<string> seen,
        AutoSaveManager autoSave,
        string? gameId,
        string? gameName)
    {
        SaveStateSlotInfo auto = autoSave.Inspect();
        if (!auto.Exists || !SaveSlotQuery.MatchesGame(auto, gameId, gameName))
        {
            return;
        }

        var autoSlots = new SaveStateSlotManager(autoSave.Directory, 1);
        AddFile(items, seen, GameDataCategory.SaveStates, autoSave.StatePath, "Autosave state");
        AddFile(
            items,
            seen,
            GameDataCategory.SaveStates,
            autoSlots.GetMetadataPath(0),
            "Autosave metadata");
        AddFile(
            items,
            seen,
            GameDataCategory.SaveStates,
            autoSave.ThumbnailPath,
            "Autosave thumbnail");
    }

    private void AddScreenshotItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        if (ScreenshotDirectory.Length == 0)
        {
            return;
        }

        try
        {
            foreach (ScreenshotEntry entry in ScreenshotLibrary.List(ScreenshotDirectory))
            {
                ScreenshotMetadata? metadata = ScreenshotMetadata.Load(entry.Path);
                if (metadata is null && !ScreenshotLibrary.IsGeneratedFileName(entry.FileName))
                {
                    continue;
                }

                if (!MatchesScreenshot(entry, metadata, game))
                {
                    continue;
                }

                AddFile(items, seen, GameDataCategory.Screenshots, entry.Path, "Screenshot");
                AddFile(
                    items,
                    seen,
                    GameDataCategory.Screenshots,
                    GetScreenshotSidecarPath(entry),
                    "Screenshot metadata");
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Game data could not inspect screenshots.");
        }
    }

    private void AddRecordingItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        if (ScreenshotDirectory.Length == 0)
        {
            return;
        }

        foreach (var path in EnumerateFiles(ScreenshotDirectory, RecordingExtensions))
        {
            if (MatchesCaptureName(Path.GetFileNameWithoutExtension(path), game.GameName))
            {
                AddFile(items, seen, GameDataCategory.Recordings, path, "Recording");
            }
        }
    }

    private void AddCheatItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        if (CheatsDirectory.Length == 0 || string.IsNullOrWhiteSpace(game.GameId))
        {
            return;
        }

        AddFile(
            items,
            seen,
            GameDataCategory.Cheats,
            CheatStore.ResolvePath(CheatsDirectory, game.GameId),
            "Cheat file");
    }

    private void AddPatchItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        DiscPatchProfile? profile = _settings.GetDiscPatchProfile(game.GameId);
        if (profile is null)
        {
            return;
        }

        var key = FindPatchProfileKey(game.GameId);
        AddFile(
            items,
            seen,
            GameDataCategory.Patches,
            profile.PatchPath,
            "Disc patch",
            IsManagedPath(profile.PatchPath),
            "The patch file is outside the managed data folders.");
        AddFile(
            items,
            seen,
            GameDataCategory.Patches,
            profile.OutputPath,
            "Patched disc image",
            IsManagedPath(profile.OutputPath),
            "The patched image is outside the managed data folders.");
        AddRecord(
            items,
            seen,
            GameDataCategory.Patches,
            GameDataItemKind.PatchProfile,
            AppSettingsStore.DefaultPath,
            key,
            EstimatePatchProfileSize(key, profile),
            "Disc patch profile");
    }

    private void AddCoverItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        if (string.IsNullOrWhiteSpace(game.CoverPath))
        {
            return;
        }

        bool inCache = IsUnder(game.CoverPath, CoverCacheDirectory);
        bool inCoverDirectory = CoverDirectory.Length > 0 && IsUnder(game.CoverPath, CoverDirectory);
        AddFile(
            items,
            seen,
            GameDataCategory.Covers,
            game.CoverPath,
            inCache ? "Cached cover image" : "Cover image",
            !inCache && inCoverDirectory,
            inCache
                ? "Cached covers are content-addressed and may be shared; use Configuration > Cover Art > Clear Cover Cache."
                : "The cover is outside the configured cover folder.");
    }

    private void AddMetadataItems(GameDataGame game, List<GameDataItem> items, HashSet<string> seen)
    {
        if (!string.IsNullOrWhiteSpace(game.DiscPath))
        {
            LibraryMetadataCatalog catalog = LibraryMetadataCatalog.Load(MetadataPath);
            LibraryMetadataRecord? record = catalog.Find(game.GameId, game.DiscPath);
            if (record is not null)
            {
                AddRecord(
                    items,
                    seen,
                    GameDataCategory.Metadata,
                    GameDataItemKind.MetadataRecord,
                    MetadataPath,
                    RecordKey(record.GameId, record.Path),
                    EstimateMetadataSize(record),
                    "Offline metadata record");
            }
        }

        LibraryState state = LibraryStateStore.Load(LibraryStatePath);
        string? stateKey = FindLibraryStateKey(state, game);
        if (stateKey is not null)
        {
            LibraryGameState gameState = state.Games[stateKey];
            AddRecord(
                items,
                seen,
                GameDataCategory.Metadata,
                GameDataItemKind.LibraryStateRecord,
                LibraryStatePath,
                stateKey,
                EstimateStateSize(stateKey, gameState),
                "Library state record (favorite, play time, completion, notes)");
        }
    }

    private void AddOrphanSaveStates(
        HashSet<string> ids,
        HashSet<string> names,
        List<GameDataItem> items,
        HashSet<string> seen)
    {
        if (SaveDirectory.Length == 0)
        {
            return;
        }

        try
        {
            SaveStateLayout.MigrateLegacyLayout(SaveDirectory);
            foreach (SaveStateSlotManager manager in SaveStateLayout.EnumerateAllSlotManagers(
                SaveDirectory,
                _slotCount))
            {
                foreach (SaveStateSlotInfo slot in manager.List())
                {
                    if (!slot.Exists || IsKnownGame(slot.GameId, slot.GameName, ids, names))
                    {
                        continue;
                    }

                    AddOrphanFile(items, seen, GameDataCategory.SaveStates, slot.StatePath, "Orphaned save state");
                    AddOrphanFile(
                        items,
                        seen,
                        GameDataCategory.SaveStates,
                        manager.GetMetadataPath(slot.Slot),
                        "Orphaned save-state metadata");
                    AddOrphanFile(
                        items,
                        seen,
                        GameDataCategory.SaveStates,
                        manager.GetThumbnailPath(slot.Slot),
                        "Orphaned save-state thumbnail");
                }
            }

            foreach (AutoSaveManager autoSave in SaveStateLayout.EnumerateAllAutoSaveManagers(SaveDirectory))
            {
                SaveStateSlotInfo auto = autoSave.Inspect();
                if (!auto.Exists || IsKnownGame(auto.GameId, auto.GameName, ids, names))
                {
                    continue;
                }

                var autoSlots = new SaveStateSlotManager(autoSave.Directory, 1);
                AddOrphanFile(items, seen, GameDataCategory.SaveStates, autoSave.StatePath, "Orphaned autosave");
                AddOrphanFile(
                    items,
                    seen,
                    GameDataCategory.SaveStates,
                    autoSlots.GetMetadataPath(0),
                    "Orphaned autosave metadata");
                AddOrphanFile(
                    items,
                    seen,
                    GameDataCategory.SaveStates,
                    autoSave.ThumbnailPath,
                    "Orphaned autosave thumbnail");
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Game data could not scan save states.");
        }
    }

    private void AddOrphanScreenshots(
        HashSet<string> ids,
        HashSet<string> names,
        List<GameDataItem> items,
        HashSet<string> seen)
    {
        if (ScreenshotDirectory.Length == 0)
        {
            return;
        }

        try
        {
            foreach (ScreenshotEntry entry in ScreenshotLibrary.List(ScreenshotDirectory))
            {
                ScreenshotMetadata? metadata = ScreenshotMetadata.Load(entry.Path);
                if (metadata is null && !ScreenshotLibrary.IsGeneratedFileName(entry.FileName))
                {
                    continue;
                }

                bool known = (metadata is not null && ids.Contains(NormalizeGameId(metadata.GameId)))
                    || names.Contains(entry.GameName.Trim());
                if (known)
                {
                    continue;
                }

                AddOrphanFile(items, seen, GameDataCategory.Screenshots, entry.Path, "Orphaned screenshot");
                AddOrphanFile(
                    items,
                    seen,
                    GameDataCategory.Screenshots,
                    GetScreenshotSidecarPath(entry),
                    "Orphaned screenshot metadata");
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Game data could not scan screenshots.");
        }
    }

    private void AddOrphanRecordings(HashSet<string> names, List<GameDataItem> items, HashSet<string> seen)
    {
        if (ScreenshotDirectory.Length == 0)
        {
            return;
        }

        foreach (var path in EnumerateFiles(ScreenshotDirectory, RecordingExtensions))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (!HasCaptureTimestamp(name))
            {
                continue;
            }

            if (!MatchesAnyName(name, names))
            {
                AddOrphanFile(items, seen, GameDataCategory.Recordings, path, "Orphaned recording");
            }
        }
    }

    private void AddOrphanCheats(HashSet<string> ids, List<GameDataItem> items, HashSet<string> seen)
    {
        if (CheatsDirectory.Length == 0)
        {
            return;
        }

        foreach (var path in EnumerateFiles(CheatsDirectory, [".json"]))
        {
            var stem = Path.GetFileNameWithoutExtension(path);
            if (!IsGameIdFileStem(stem))
            {
                continue;
            }

            var id = NormalizeGameId(stem);
            if (string.Equals(id, "GLOBAL", StringComparison.OrdinalIgnoreCase)
                || ids.Contains(id))
            {
                continue;
            }

            AddOrphanFile(items, seen, GameDataCategory.Cheats, path, "Orphaned cheat file");
        }
    }

    private void AddOrphanPatches(HashSet<string> ids, List<GameDataItem> items, HashSet<string> seen)
    {
        foreach ((var key, DiscPatchProfile profile) in _settings.DiscPatchProfiles.ToArray())
        {
            if (ids.Contains(NormalizeGameId(key)))
            {
                continue;
            }

            AddRecord(
                items,
                seen,
                GameDataCategory.Patches,
                GameDataItemKind.PatchProfile,
                AppSettingsStore.DefaultPath,
                key,
                EstimatePatchProfileSize(key, profile),
                "Orphaned disc patch profile");
        }
    }

    private void AddOrphanMetadata(
        HashSet<string> ids,
        HashSet<string> paths,
        List<GameDataItem> items,
        HashSet<string> seen)
    {
        LibraryMetadata metadata = LibraryMetadataStore.Load(MetadataPath);
        foreach (LibraryMetadataRecord record in metadata.Records)
        {
            var id = NormalizeGameId(record.GameId);
            var path = string.IsNullOrWhiteSpace(record.Path) ? string.Empty : NormalizePath(record.Path);
            if (id.Length > 0 && ids.Contains(id))
            {
                continue;
            }

            if (path.Length > 0 && paths.Contains(path))
            {
                continue;
            }

            AddRecord(
                items,
                seen,
                GameDataCategory.Metadata,
                GameDataItemKind.MetadataRecord,
                MetadataPath,
                RecordKey(record.GameId, record.Path),
                EstimateMetadataSize(record),
                "Orphaned offline metadata record");
        }
    }

    private void AddOrphanLibraryState(
        HashSet<string> ids,
        HashSet<string> paths,
        List<GameDataItem> items,
        HashSet<string> seen)
    {
        LibraryState state = LibraryStateStore.Load(LibraryStatePath);
        foreach ((var key, LibraryGameState gameState) in state.Games.ToArray())
        {
            bool known;
            if (key.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
            {
                known = ids.Contains(NormalizeGameId(key[3..]));
            }
            else if (key.StartsWith("path:", StringComparison.OrdinalIgnoreCase))
            {
                known = paths.Contains(NormalizePath(key[5..]));
            }
            else
            {
                known = false;
            }

            if (known)
            {
                continue;
            }

            AddRecord(
                items,
                seen,
                GameDataCategory.Metadata,
                GameDataItemKind.LibraryStateRecord,
                LibraryStatePath,
                key,
                EstimateStateSize(key, gameState),
                "Orphaned library state record");
        }
    }

    private bool RemoveMetadataRecord(string path, string key)
    {
        LibraryMetadata metadata = LibraryMetadataStore.Load(path);
        var removed = false;
        for (var index = metadata.Records.Count - 1; index >= 0; index--)
        {
            LibraryMetadataRecord record = metadata.Records[index];
            if (!string.Equals(
                    RecordKey(record.GameId, record.Path),
                    key,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            metadata.Records.RemoveAt(index);
            removed = true;
        }

        if (removed)
        {
            LibraryMetadataStore.Save(metadata, path);
        }

        return removed;
    }

    private bool RemoveLibraryStateRecord(string path, string key)
    {
        LibraryState state = LibraryStateStore.Load(path);
        if (!state.Games.Remove(key))
        {
            return false;
        }

        LibraryStateStore.Save(state, path);
        return true;
    }

    private bool RemovePatchProfile(string key)
    {
        int before = _settings.DiscPatchProfiles.Count;
        _settings.SetDiscPatchProfile(key, null);
        if (_settings.DiscPatchProfiles.Count == before)
        {
            return false;
        }

        _settingsChanged = true;
        return true;
    }

    private string FindPatchProfileKey(string? gameId)
    {
        var normalized = NormalizeGameId(gameId);
        foreach (var key in _settings.DiscPatchProfiles.Keys)
        {
            if (string.Equals(NormalizeGameId(key), normalized, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return normalized;
    }

    private static string? FindLibraryStateKey(LibraryState state, GameDataGame game)
    {
        if (!string.IsNullOrWhiteSpace(game.DiscPath))
        {
            var idKey = string.IsNullOrWhiteSpace(game.GameId)
                ? string.Empty
                : "id:" + NormalizeGameId(game.GameId);
            if (idKey.Length > 0 && state.Games.ContainsKey(idKey))
            {
                return idKey;
            }

            var pathKey = "path:" + NormalizePath(game.DiscPath);
            if (state.Games.ContainsKey(pathKey))
            {
                return pathKey;
            }
        }

        var normalizedId = NormalizeGameId(game.GameId);
        foreach (var key in state.Games.Keys)
        {
            if (key.StartsWith("id:", StringComparison.OrdinalIgnoreCase)
                && normalizedId.Length > 0
                && string.Equals(
                    NormalizeGameId(key[3..]),
                    normalizedId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return null;
    }

    private bool IsManagedPath(string? path)
    {
        return IsUnder(path, SaveDirectory)
            || IsUnder(path, ScreenshotDirectory)
            || IsUnder(path, CheatsDirectory)
            || IsUnder(path, CoverDirectory)
            || IsUnder(path, CoverCacheDirectory);
    }

    private static bool IsUnder(string? path, string? root)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        try
        {
            var fullPath = Path.GetFullPath(path);
            var fullRoot = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return fullPath.Equals(fullRoot, StringComparison.OrdinalIgnoreCase)
                || fullPath.StartsWith(
                    fullRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return false;
        }
    }

    private static void AddFile(
        List<GameDataItem> items,
        HashSet<string> seen,
        GameDataCategory category,
        string? path,
        string description,
        bool canDelete = true,
        string refusalReason = "")
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var fullPath = Path.GetFullPath(path);
            if (!seen.Add($"file:{fullPath}"))
            {
                return;
            }

            var info = new FileInfo(fullPath);
            if (!info.Exists)
            {
                seen.Remove($"file:{fullPath}");
                return;
            }

            items.Add(new GameDataItem(
                category,
                GameDataItemKind.File,
                fullPath,
                string.Empty,
                info.Length,
                description,
                canDelete,
                refusalReason));
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or NotSupportedException
            or PathTooLongException
            or UnauthorizedAccessException)
        {
            Serilog.Log.Debug(exception, "Game data could not inspect {Path}.", path);
        }
    }

    private static void AddOrphanFile(
        List<GameDataItem> items,
        HashSet<string> seen,
        GameDataCategory category,
        string? path,
        string description)
    {
        AddFile(items, seen, category, path, description);
    }

    private static void AddRecord(
        List<GameDataItem> items,
        HashSet<string> seen,
        GameDataCategory category,
        GameDataItemKind kind,
        string path,
        string key,
        long size,
        string description)
    {
        if (!seen.Add($"{kind}:{key}:{path}"))
        {
            return;
        }

        items.Add(new GameDataItem(
            category,
            kind,
            path,
            key,
            Math.Max(1, size),
            description,
            CanDelete: true));
    }

    private static string[] EnumerateFiles(string directory, IReadOnlyCollection<string> extensions)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return [];
        }

        try
        {
            return Directory
                .EnumerateFiles(directory)
                .Where(path => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Game data could not enumerate {Directory}.", directory);
            return [];
        }
    }

    private static string GetScreenshotSidecarPath(ScreenshotEntry entry)
    {
        if (!entry.Native)
        {
            return ScreenshotMetadata.GetSidecarPath(entry.Path);
        }

        var directory = Path.GetDirectoryName(entry.Path) ?? string.Empty;
        var extension = Path.GetExtension(entry.FileName);
        var stem = Path.GetFileNameWithoutExtension(entry.FileName);
        var primaryName = stem.EndsWith("-native", StringComparison.OrdinalIgnoreCase)
            ? stem[..^"-native".Length] + extension
            : entry.FileName;
        return ScreenshotMetadata.GetSidecarPath(Path.Combine(directory, primaryName));
    }

    private static bool MatchesScreenshot(
        ScreenshotEntry entry,
        ScreenshotMetadata? metadata,
        GameDataGame game)
    {
        if (NamesMatch(entry.GameName, game.GameName))
        {
            return true;
        }

        var gameId = NormalizeGameId(game.GameId);
        return gameId.Length > 0
            && metadata is not null
            && string.Equals(NormalizeGameId(metadata.GameId), gameId, StringComparison.OrdinalIgnoreCase);
    }

    private static bool NamesMatch(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase)
            || string.Equals(SanitizeFileName(left.Trim()), SanitizeFileName(right.Trim()), StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesCaptureName(string stem, string gameName)
    {
        if (string.IsNullOrWhiteSpace(stem) || string.IsNullOrWhiteSpace(gameName))
        {
            return false;
        }

        var trimmed = stem.Trim();
        var sanitized = SanitizeFileName(gameName.Trim());
        var prefix = sanitized + "-";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var suffix = trimmed[prefix.Length..];
        return DateTime.TryParseExact(
            suffix,
            "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal,
            out _);
    }

    private static bool HasCaptureTimestamp(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem))
        {
            return false;
        }

        var trimmed = stem.Trim();
        for (int marker = trimmed.LastIndexOf('-'); marker > 0; marker = trimmed.LastIndexOf('-', marker - 1))
        {
            if (DateTime.TryParseExact(
                trimmed.AsSpan(marker + 1),
                "yyyyMMdd-HHmmss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal,
                out _))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsGameIdFileStem(string? stem)
    {
        if (string.IsNullOrWhiteSpace(stem))
        {
            return false;
        }

        var trimmed = stem.Trim();
        if (trimmed.Length != 8)
        {
            return false;
        }

        foreach (char character in trimmed)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesAnyName(string value, HashSet<string> names)
    {
        if (names.Contains(value))
        {
            return true;
        }

        var sanitized = SanitizeFileName(value);
        if (names.Contains(sanitized))
        {
            return true;
        }

        foreach (var name in names)
        {
            if (MatchesCaptureName(value, name))
            {
                return true;
            }
        }

        return false;
    }

    private static void AddName(HashSet<string> names, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        names.Add(name.Trim());
        names.Add(SanitizeFileName(name.Trim()));
    }

    private static bool IsKnownGame(
        string? gameId,
        string? gameName,
        HashSet<string> ids,
        HashSet<string> names)
    {
        var normalizedId = NormalizeGameId(gameId);
        if (normalizedId.Length > 0)
        {
            return ids.Contains(normalizedId);
        }

        return !string.IsNullOrWhiteSpace(gameName)
            && names.Contains(gameName.Trim());
    }

    private static string RecordKey(string? gameId, string? path)
    {
        var normalizedId = NormalizeGameId(gameId);
        if (normalizedId.Length > 0)
        {
            return "id:" + normalizedId;
        }

        return string.IsNullOrWhiteSpace(path) ? "invalid" : "path:" + NormalizePath(path);
    }

    private static long EstimateMetadataSize(LibraryMetadataRecord record)
    {
        try
        {
            var json = JsonSerializer.Serialize(
                new LibraryMetadata { Records = [record] },
                LibraryMetadataJsonContext.Default.LibraryMetadata);
            return Encoding.UTF8.GetByteCount(json);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Game data could not size a metadata record.");
            return 1;
        }
    }

    private static long EstimateStateSize(string key, LibraryGameState state)
    {
        try
        {
            var document = new LibraryState
            {
                Games = new Dictionary<string, LibraryGameState>(StringComparer.OrdinalIgnoreCase)
                {
                    [key] = state,
                },
            };
            var json = JsonSerializer.Serialize(
                document,
                LibraryStateJsonContext.Default.LibraryState);
            return Encoding.UTF8.GetByteCount(json);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Game data could not size a library-state record.");
            return 1;
        }
    }

    private static long EstimatePatchProfileSize(string key, DiscPatchProfile profile)
    {
        try
        {
            var json = JsonSerializer.Serialize(
                profile,
                AppSettingsJsonContext.Default.DiscPatchProfile);
            return Encoding.UTF8.GetByteCount(key) + Encoding.UTF8.GetByteCount(json);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Game data could not size a patch profile.");
            return 1;
        }
    }

    private static string NormalizeGameId(string? gameId)
    {
        var normalized = gameId?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            Serilog.Log.Debug(exception, "Game data is using the unnormalized path {Path}.", path);
            return path.Trim();
        }
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var buffer = value.ToCharArray();
        for (var index = 0; index < buffer.Length; index++)
        {
            if (Array.IndexOf(invalid, buffer[index]) >= 0)
            {
                buffer[index] = '-';
            }
        }

        return new string(buffer).Trim();
    }

    private static string ResolvePath(string explicitValue, Func<string> fallback, string defaultPath)
    {
        string value;
        try
        {
            value = string.IsNullOrWhiteSpace(explicitValue) ? fallback() : explicitValue;
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            Serilog.Log.Debug(exception, "Game data is using the default path {Path}.", defaultPath);
            value = defaultPath;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            value = defaultPath;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFullPath(value);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            Serilog.Log.Debug(exception, "Game data is using the default path {Path}.", defaultPath);
            if (string.IsNullOrWhiteSpace(defaultPath))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetFullPath(defaultPath);
            }
            catch (Exception fallbackException) when (fallbackException is ArgumentException
                or NotSupportedException
                or PathTooLongException)
            {
                Serilog.Log.Debug(fallbackException, "The default game-data path is invalid.");
                return string.Empty;
            }
        }
    }
}
