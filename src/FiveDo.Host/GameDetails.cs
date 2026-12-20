using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>
/// Aggregates the scanner entry, offline metadata, save slots, screenshots, and
/// compatibility data shown by the library details pane.
/// </summary>
public sealed record GameDetailsInfo(
    GameLibraryEntry Entry,
    IReadOnlyList<string> Media,
    IReadOnlyList<SaveStateSlotInfo> SaveSlots,
    int ScreenshotCount,
    CompatibilityInfo? Compatibility,
    long FileSize)
{
    /// <summary>Gets the uppercase game identifier, or an empty string.</summary>
    public string GameIdText => string.IsNullOrWhiteSpace(Entry.GameId)
        ? string.Empty
        : Entry.GameId.Trim().ToUpperInvariant();

    /// <summary>Gets the formatted sector count, or an empty string.</summary>
    public string SectorText => Entry.SectorCount > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{Entry.SectorCount:N0} sectors")
        : string.Empty;

    /// <summary>Gets the human-readable image size, or an empty string.</summary>
    public string FileSizeText => FileSize > 0 ? FormatBytes(FileSize) : string.Empty;

    /// <summary>Gets the formatted play time, or an empty string.</summary>
    public string PlaytimeText => Entry.PlaytimeText;

    /// <summary>Gets the formatted last-played time, or an empty string.</summary>
    public string LastPlayedText => Entry.LastPlayedText;

    /// <summary>Gets the launch count, or an empty string when never launched.</summary>
    public string LaunchCountText => Entry.LaunchCount > 0
        ? Entry.LaunchCount.ToString(CultureInfo.InvariantCulture)
        : string.Empty;

    /// <summary>Gets the player count, or an empty string when unknown.</summary>
    public string PlayersText => Entry.Players > 0
        ? Entry.Players.ToString(CultureInfo.InvariantCulture)
        : string.Empty;

    /// <summary>Gets the screenshot count, or an empty string when none exist.</summary>
    public string ScreenshotCountText => ScreenshotCount > 0
        ? ScreenshotCount.ToString(CultureInfo.InvariantCulture)
        : string.Empty;

    /// <summary>Gets a value indicating whether a compatibility entry exists.</summary>
    public bool HasCompatibility => Compatibility is not null;

    /// <summary>Gets a value indicating whether enabled in-memory patches exist.</summary>
    public bool HasGamePatches => Entry.HasGamePatches;

    /// <summary>Gets the game-patch status text.</summary>
    public string GamePatchText => Entry.HasGamePatches ? Entry.GamePatchBadge : "None";

    /// <summary>Gets the game-patch tooltip text.</summary>
    public string GamePatchTip => Entry.GamePatchTip;

    /// <summary>Gets a value indicating whether this game has save slots.</summary>
    public bool HasSaveSlots => SaveSlots.Count > 0;

    /// <summary>Gets a value indicating whether this game has manual media attachments.</summary>
    public bool HasMedia => Media.Count > 0;

    /// <summary>Gets a value indicating whether the metadata overlay has a description.</summary>
    public bool HasDescription => !string.IsNullOrWhiteSpace(Entry.Description);

    /// <summary>Gets a value indicating whether the user marked the game as a favorite.</summary>
    public bool IsFavorite => Entry.Favorite;

    /// <summary>Gets the hidden-state label, or an empty string when visible.</summary>
    public string HiddenText => Entry.Hidden ? "Hidden" : string.Empty;

    /// <summary>Gets the user completion state label ("Not set" when unset).</summary>
    public string CompletionStatusText => Entry.CompletionStatus switch
    {
        LibraryCompletionStatus.Playing => "Playing",
        LibraryCompletionStatus.Completed => "Completed",
        LibraryCompletionStatus.Abandoned => "Abandoned",
        _ => "Not set",
    };

    /// <summary>Gets the completion summary with the completion date, or an empty string.</summary>
    public string CompletionText => Entry.CompletionText;

    /// <summary>Gets a value indicating whether the completion date is known.</summary>
    public bool HasCompletionDate => Entry.CompletedAtUtc is not null;

    /// <summary>Gets the local completion date, or an empty string.</summary>
    public string CompletedAtText => Entry.CompletedAtUtc is null
        ? string.Empty
        : Entry.CompletedAtUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    /// <summary>
    /// Creates the details aggregate, filtering save slots to the game ID (or display name
    /// when the game has no ID) and sorting them newest first.
    /// </summary>
    /// <param name="entry">Decorated scanner entry.</param>
    /// <param name="metadata">Matching offline metadata record, or <see langword="null"/>.</param>
    /// <param name="saveSlots">Every slot in the configured save-state directory.</param>
    /// <param name="screenshotCount">Number of screenshots whose name matches the game.</param>
    /// <param name="compatibility">Matching compatibility entry, or <see langword="null"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The details aggregate.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the entry or slot sequence is null.</exception>
    public static GameDetailsInfo Create(
        GameLibraryEntry entry,
        LibraryMetadataRecord? metadata,
        IEnumerable<SaveStateSlotInfo> saveSlots,
        int screenshotCount,
        CompatibilityInfo? compatibility,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(saveSlots);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);

        SaveStateSlotInfo[] slots = saveSlots
            .Where(slot => slot.Exists && SaveSlotQuery.MatchesGame(slot, entry))
            .OrderByDescending(slot => slot.SavedAtUtc ?? DateTimeOffset.MinValue)
            .ThenBy(slot => slot.Slot)
            .ToArray();
        string[] media = metadata?.Media
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];
        return new GameDetailsInfo(
            entry,
            media,
            slots,
            Math.Max(0, screenshotCount),
            compatibility,
            ReadFileSize(entry.Path, log));
    }

    private static long ReadFileSize(string path, IAppLogger logger)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return 0;
        }

        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.Length : 0;
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or NotSupportedException
            or PathTooLongException
            or UnauthorizedAccessException)
        {
            logger.Debug($"Library details could not read the image size for {path}.", exception);
            return 0;
        }
    }

    private static string FormatBytes(long bytes)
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
