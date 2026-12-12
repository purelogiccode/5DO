using System;
using System.Collections.Generic;

namespace FiveDo.Host;

/// <summary>Save-slot collection filters exposed by the slot manager window.</summary>
public enum SaveSlotFilter
{
    /// <summary>Show every slot.</summary>
    All,

    /// <summary>Show only slots recorded for one game ID.</summary>
    CurrentGame,
}

/// <summary>Save-slot sort orders exposed by the slot manager window.</summary>
public enum SaveSlotSort
{
    /// <summary>Sort by slot number.</summary>
    Slot,

    /// <summary>Sort by the user name or game name.</summary>
    Name,

    /// <summary>Sort by save time, newest first.</summary>
    Newest,

    /// <summary>Sort by emulated frame count, highest first.</summary>
    Frames,
}

/// <summary>Search, filter, and sort rules for the save-slot manager.</summary>
public static class SaveSlotQuery
{
    /// <summary>Applies a search, filter, and sort order to slot information.</summary>
    /// <param name="slots">Slots to process.</param>
    /// <param name="gameId">Current game ID for <see cref="SaveSlotFilter.CurrentGame"/>.</param>
    /// <param name="query">Search text; empty matches everything.</param>
    /// <param name="filter">Collection filter.</param>
    /// <param name="sort">Sort order.</param>
    /// <returns>A new, sorted list.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="slots"/> is null.</exception>
    public static IReadOnlyList<SaveStateSlotInfo> Apply(
        IEnumerable<SaveStateSlotInfo> slots,
        string? gameId,
        string? query,
        SaveSlotFilter filter,
        SaveSlotSort sort)
    {
        ArgumentNullException.ThrowIfNull(slots);
        var result = new List<SaveStateSlotInfo>();
        foreach (SaveStateSlotInfo slot in slots)
        {
            if (Matches(slot, gameId, query, filter))
            {
                result.Add(slot);
            }
        }

        result.Sort((left, right) => Compare(left, right, sort));
        return result;
    }

    /// <summary>Returns whether a slot matches the search text and collection filter.</summary>
    /// <param name="slot">Slot to test.</param>
    /// <param name="gameId">Current game ID for <see cref="SaveSlotFilter.CurrentGame"/>.</param>
    /// <param name="query">Search text; empty matches everything.</param>
    /// <param name="filter">Collection filter.</param>
    /// <returns><see langword="true"/> when the slot should be visible.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="slot"/> is null.</exception>
    public static bool Matches(
        SaveStateSlotInfo slot,
        string? gameId,
        string? query,
        SaveSlotFilter filter)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (filter == SaveSlotFilter.CurrentGame
            && !string.IsNullOrWhiteSpace(gameId)
            && !string.Equals(slot.GameId, gameId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var trimmed = query.Trim();
        return Contains(slot.Name, trimmed)
               || Contains(slot.GameName, trimmed)
               || Contains(slot.Notes, trimmed)
               || Contains(slot.GameId, trimmed)
               || Contains(slot.DisplaySlot.ToString(System.Globalization.CultureInfo.InvariantCulture), trimmed);
    }

    /// <summary>Compares two slots for the requested sort order.</summary>
    /// <param name="left">Left slot.</param>
    /// <param name="right">Right slot.</param>
    /// <param name="sort">Sort order.</param>
    /// <returns>A negative, zero, or positive value.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a slot is null.</exception>
    public static int Compare(SaveStateSlotInfo left, SaveStateSlotInfo right, SaveSlotSort sort)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        int order = sort switch
        {
            SaveSlotSort.Name => CompareNames(left, right) is var nameOrder and not 0
                ? nameOrder
                : left.Slot.CompareTo(right.Slot),
            SaveSlotSort.Newest => CompareSavedAt(right, left) is var dateOrder and not 0
                ? dateOrder
                : left.Slot.CompareTo(right.Slot),
            SaveSlotSort.Frames => right.FramesExecuted.CompareTo(left.FramesExecuted) is var frameOrder and not 0
                ? frameOrder
                : left.Slot.CompareTo(right.Slot),
            _ => left.Slot.CompareTo(right.Slot),
        };
        return order;
    }

    /// <summary>Returns whether a slot belongs to a library game.</summary>
    /// <param name="slot">Slot to test.</param>
    /// <param name="entry">Library entry to match.</param>
    /// <returns>
    /// <see langword="true"/> when the slot records the same game ID, or the same display
    /// name for a game without an ID.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when a slot or entry is null.</exception>
    public static bool MatchesGame(SaveStateSlotInfo slot, GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(entry);
        return MatchesGame(slot, entry.GameId, entry.Name);
    }

    /// <summary>Returns whether a slot belongs to a game ID or display name.</summary>
    /// <param name="slot">Slot to test.</param>
    /// <param name="gameId">Game ID, or empty for an unknown disc.</param>
    /// <param name="gameName">Display name used when the game has no ID.</param>
    /// <returns><see langword="true"/> when the slot belongs to the game.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a slot is null.</exception>
    public static bool MatchesGame(SaveStateSlotInfo slot, string? gameId, string? gameName)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var normalizedId = NormalizeGameId(gameId);
        if (normalizedId.Length > 0)
        {
            return string.Equals(NormalizeGameId(slot.GameId), normalizedId, StringComparison.OrdinalIgnoreCase);
        }

        return !string.IsNullOrWhiteSpace(gameName)
            && string.Equals(slot.GameName.Trim(), gameName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Normalizes a 4DO game ID for comparisons.</summary>
    /// <param name="gameId">Raw game ID.</param>
    /// <returns>The trimmed uppercase ID, limited to eight characters.</returns>
    public static string NormalizeGameId(string? gameId)
    {
        var normalized = gameId?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static int CompareNames(SaveStateSlotInfo left, SaveStateSlotInfo right)
    {
        return StringComparer.OrdinalIgnoreCase.Compare(left.DisplayName, right.DisplayName);
    }

    private static int CompareSavedAt(SaveStateSlotInfo left, SaveStateSlotInfo right)
    {
        if (left.SavedAtUtc is null && right.SavedAtUtc is null)
        {
            return 0;
        }

        if (left.SavedAtUtc is null)
        {
            return -1;
        }

        if (right.SavedAtUtc is null)
        {
            return 1;
        }

        return left.SavedAtUtc.Value.CompareTo(right.SavedAtUtc.Value);
    }

    private static bool Contains(string? value, string query)
    {
        return !string.IsNullOrEmpty(value)
            && value.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}
