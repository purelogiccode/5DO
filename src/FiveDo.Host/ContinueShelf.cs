using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>
/// One resumable game on the Continue shelf: the decorated library entry plus the newest
/// state that belongs to it.
/// </summary>
/// <param name="Entry">Decorated library entry.</param>
/// <param name="State">Newest manual slot or the rolling autosave.</param>
/// <param name="IsAutoSave">
/// Whether <paramref name="State"/> is the rolling autosave instead of a manual slot.
/// </param>
public sealed record ContinueEntry(
    GameLibraryEntry Entry,
    SaveStateSlotInfo State,
    bool IsAutoSave)
{
    /// <summary>Gets the save time, or <see cref="DateTimeOffset.MinValue"/> when unknown.</summary>
    public DateTimeOffset SavedAtUtc => State.SavedAtUtc ?? DateTimeOffset.MinValue;

    /// <summary>Gets the frame count recorded in the state.</summary>
    public long FramesExecuted => State.FramesExecuted;

    /// <summary>Gets the manual slot number, or -1 for the autosave.</summary>
    public int Slot => IsAutoSave ? -1 : State.Slot;

    /// <summary>Gets the state file path.</summary>
    public string StatePath => State.StatePath;

    /// <summary>Gets the display label for the state ("Autosave" or "Slot 3").</summary>
    public string StateLabel => IsAutoSave
        ? "Autosave"
        : string.Create(CultureInfo.InvariantCulture, $"Slot {State.DisplaySlot}");

    /// <summary>Gets the local save time, or an empty string when the sidecar is missing.</summary>
    public string SavedAtText => State.SavedAtUtc is null
        ? string.Empty
        : State.SavedAtUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    /// <summary>Gets the tooltip text for the Continue action.</summary>
    public string ContinueTip => SavedAtText.Length == 0
        ? $"Continue {Entry.Name} from {StateLabel}."
        : $"Continue {Entry.Name} from {StateLabel} saved {SavedAtText}.";
}

/// <summary>
/// Builds the Continue shelf: the most recently played games that have a resumable state.
/// </summary>
/// <remarks>
/// Every game is resumed from its newest state. A manual slot wins a tie against the
/// rolling autosave, so an explicit save is never shadowed by an equally new autosave.
/// Autosaves live in each game's own directory and are matched by the game ID recorded in
/// their header and metadata.
/// </remarks>
public static class ContinueShelf
{
    /// <summary>Default number of games shown on the shelf.</summary>
    public const int DefaultMaxEntries = 5;

    /// <summary>Builds the Continue shelf from prepared entries and slot metadata.</summary>
    /// <param name="entries">Decorated library entries.</param>
    /// <param name="manualSlots">Every numbered slot in the configured save directory.</param>
    /// <param name="autoSave">The inspected rolling autosave, or <see langword="null"/>.</param>
    /// <param name="maxEntries">Maximum number of games to return.</param>
    /// <returns>
    /// Resumable games ordered by the most recent play time, then title.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when entries or slots are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the limit is negative.</exception>
    public static IReadOnlyList<ContinueEntry> Build(
        IEnumerable<GameLibraryEntry> entries,
        IEnumerable<SaveStateSlotInfo> manualSlots,
        SaveStateSlotInfo? autoSave,
        int maxEntries = DefaultMaxEntries)
    {
        return BuildCore(
            entries,
            manualSlots,
            autoSave is null ? [] : [autoSave],
            maxEntries);
    }

    /// <summary>Builds the Continue shelf from the configured save directory.</summary>
    /// <param name="entries">Decorated library entries.</param>
    /// <param name="saveDirectory">
    /// Save-state root that holds each game's numbered slots and autosave; empty disables
    /// the shelf.
    /// </param>
    /// <param name="slotCount">Number of numbered slots to inspect per game.</param>
    /// <param name="maxEntries">Maximum number of games to return.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>Resumable games ordered by the most recent play time, then title.</returns>
    /// <exception cref="ArgumentNullException">Thrown when entries is null.</exception>
    public static IReadOnlyList<ContinueEntry> Build(
        IEnumerable<GameLibraryEntry> entries,
        string? saveDirectory,
        int slotCount = 10,
        int maxEntries = DefaultMaxEntries,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            return [];
        }

        try
        {
            int clampedSlotCount = Math.Clamp(slotCount, 1, 100);
            SaveStateLayout.MigrateLegacyLayout(saveDirectory, log);
            IReadOnlyList<SaveStateSlotInfo> slots = SaveStateLayout.ListAllSlots(
                saveDirectory,
                clampedSlotCount);
            IReadOnlyList<SaveStateSlotInfo> autoSaves = SaveStateLayout.ListAllAutoSaves(saveDirectory);
            return BuildCore(entries, slots, autoSaves, maxEntries);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The Continue shelf could not inspect {saveDirectory}."),
                exception);
            return [];
        }
    }

    private static ContinueEntry[] BuildCore(
        IEnumerable<GameLibraryEntry> entries,
        IEnumerable<SaveStateSlotInfo> manualSlots,
        IReadOnlyList<SaveStateSlotInfo> autoSaves,
        int maxEntries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(manualSlots);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);

        SaveStateSlotInfo[] slots = manualSlots
            .Where(slot => slot.Exists && slot.SavedAtUtc is not null)
            .ToArray();
        SaveStateSlotInfo[] autoSaveSlots = autoSaves
            .Where(slot => slot.Exists && slot.SavedAtUtc is not null)
            .ToArray();
        var resumable = new List<ContinueEntry>();
        foreach (GameLibraryEntry entry in entries)
        {
            if (entry.Hidden || entry.LastPlayedUtc is null)
            {
                continue;
            }

            SaveStateSlotInfo? newest = null;
            foreach (SaveStateSlotInfo slot in slots)
            {
                if (SaveSlotQuery.MatchesGame(slot, entry) && IsNewer(slot, newest))
                {
                    newest = slot;
                }
            }

            SaveStateSlotInfo? newestAutoSave = null;
            foreach (SaveStateSlotInfo autoSave in autoSaveSlots)
            {
                if (SaveSlotQuery.MatchesGame(autoSave, entry)
                    && IsNewer(autoSave, newestAutoSave))
                {
                    newestAutoSave = autoSave;
                }
            }

            var isAutoSave = false;
            if (newestAutoSave is not null && IsNewer(newestAutoSave, newest))
            {
                newest = newestAutoSave;
                isAutoSave = true;
            }

            if (newest is not null)
            {
                resumable.Add(new ContinueEntry(entry, newest, isAutoSave));
            }
        }

        return resumable
            .OrderByDescending(candidate => candidate.Entry.LastPlayedUtc)
            .ThenBy(candidate => candidate.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Entry.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxEntries)
            .ToArray();
    }

    private static bool IsNewer(SaveStateSlotInfo candidate, SaveStateSlotInfo? current)
    {
        if (current is null)
        {
            return true;
        }

        var candidateTime = candidate.SavedAtUtc ?? DateTimeOffset.MinValue;
        var currentTime = current.SavedAtUtc ?? DateTimeOffset.MinValue;
        return candidateTime > currentTime;
    }
}
