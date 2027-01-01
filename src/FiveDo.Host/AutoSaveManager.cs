using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Machine;

namespace FiveDo.Host;

/// <summary>Describes the result of an autosave restore attempt.</summary>
/// <param name="Loaded">Whether the state was loaded into the machine.</param>
/// <param name="Message">An actionable status or refusal message.</param>
public sealed record AutoSaveLoadResult(bool Loaded, string Message);

/// <summary>
/// Owns the single rolling autosave written by the desktop shell.
/// </summary>
/// <remarks>
/// Use <see cref="ForGame"/> to scope the autosave to
/// <c>&lt;save directory&gt;/&lt;GAMEID&gt;/autosave</c>. The autosave lives in its own
/// directory with one private slot, so manual slots and other games' autosaves are never
/// touched. The state header records the disc and BIOS hashes; a restore is refused when
/// either differs from the current machine. Writes are atomic and reuse the same metadata
/// and thumbnail path as a manual slot.
/// </remarks>
public sealed class AutoSaveManager
{
    private const int AutoSaveSlot = 0;

    /// <summary>Initializes a manager under the configured save-state directory.</summary>
    /// <param name="saveDirectory">Directory that also holds the numbered manual slots.</param>
    /// <exception cref="ArgumentException">Thrown when the directory is empty.</exception>
    public AutoSaveManager(string saveDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        string rootDirectory = Path.GetFullPath(saveDirectory);
        Directory = Path.Combine(rootDirectory, "autosave");
        GameId = string.Empty;
        _slots = new SaveStateSlotManager(Directory, slotCount: 1);
    }

    private AutoSaveManager(string directory, string gameId)
    {
        Directory = Path.GetFullPath(directory);
        GameId = SaveStateLayout.NormalizeGameId(gameId);
        _slots = new SaveStateSlotManager(Directory, slotCount: 1);
    }

    /// <summary>Creates an autosave manager scoped to one game's subdirectory.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="gameId">4DO game ID; the first eight characters are used.</param>
    /// <returns>
    /// A manager whose directory is <c>&lt;saveDirectory&gt;/&lt;GAMEID&gt;/autosave</c>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when the directory or game ID is empty or invalid.</exception>
    public static AutoSaveManager ForGame(string saveDirectory, string? gameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        string normalized = SaveStateLayout.NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            throw new ArgumentException(
                "A 3DO game ID is required for per-game autosave storage.",
                nameof(gameId));
        }

        string root = Path.GetFullPath(saveDirectory);
        string directory = SaveStateLayout.GetAutoSaveDirectory(root, normalized);
        return new AutoSaveManager(directory, normalized);
    }

    /// <summary>Gets the absolute autosave directory.</summary>
    public string Directory { get; }

    /// <summary>Gets the normalized game ID for a scoped manager, or an empty string for legacy storage.</summary>
    public string GameId { get; }

    /// <summary>Gets a value indicating whether this manager is scoped to one game ID.</summary>
    public bool IsPerGame => GameId.Length > 0;

    private SaveStateSlotManager _slots { get; }

    /// <summary>Gets the state file path.</summary>
    public string StatePath => _slots.GetStatePath(AutoSaveSlot);

    /// <summary>Gets the PNG thumbnail path. The file may not exist.</summary>
    public string ThumbnailPath => _slots.GetThumbnailPath(AutoSaveSlot);

    /// <summary>Gets a value indicating whether an autosave file exists.</summary>
    public bool Exists => _slots.Exists(AutoSaveSlot);

    /// <summary>Inspects the autosave without loading it.</summary>
    /// <returns>The slot information; an empty slot is reported when no file exists.</returns>
    public SaveStateSlotInfo Inspect()
    {
        return _slots.List()[AutoSaveSlot];
    }

    /// <summary>Writes or overwrites the rolling autosave.</summary>
    /// <param name="machine">Machine to save.</param>
    /// <param name="gameId">Disc game ID recorded in the state header.</param>
    /// <param name="gameName">Display name recorded in the sidecar.</param>
    /// <param name="achievementsProgress">Optional RetroAchievements progress section.</param>
    /// <param name="patchSetHash">Optional active game patch-set hash stored in the header.</param>
    /// <returns>The written slot information.</returns>
    public SaveStateSlotInfo Save(
        FiveDoMachine machine,
        string? gameId = null,
        string? gameName = null,
        byte[]? achievementsProgress = null,
        string? patchSetHash = null)
    {
        if (IsPerGame)
        {
            if (string.IsNullOrWhiteSpace(gameId))
            {
                gameId = GameId;
            }
            else if (!string.Equals(
                    SaveSlotQuery.NormalizeGameId(gameId),
                    GameId,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"Autosave belongs to game {GameId}, not {gameId}.",
                    nameof(gameId));
            }
        }

        return _slots.Save(
            machine,
            gameId,
            gameName,
            AutoSaveSlot,
            achievementsProgress,
            patchSetHash: patchSetHash);
    }

    /// <summary>
    /// Loads the autosave when its disc and BIOS hashes match the current machine.
    /// </summary>
    /// <param name="machine">Machine to load into.</param>
    /// <param name="expectedGameId">Current disc game ID, or empty when unknown.</param>
    /// <param name="expectedBiosHash">Current effective BIOS MD5, or empty when unknown.</param>
    /// <param name="achievementsProgress">
    /// Receives the RetroAchievements section, or <see langword="null"/> when absent.
    /// </param>
    /// <param name="expectedPatchSetHash">
    /// Optional active game patch-set hash. A mismatch is refused.
    /// </param>
    /// <returns>The restore result. A hash or format mismatch is reported, not thrown.</returns>
    public AutoSaveLoadResult TryLoad(
        FiveDoMachine machine,
        string? expectedGameId,
        string? expectedBiosHash,
        out byte[]? achievementsProgress,
        string? expectedPatchSetHash = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        achievementsProgress = null;
        if (!Exists)
        {
            return new AutoSaveLoadResult(false, "No autosave is available.");
        }

        StateInfo header;
        try
        {
            header = StateInspector.ReadHeader(StatePath);
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or UnauthorizedAccessException)
        {
            return new AutoSaveLoadResult(
                false,
                $"The autosave could not be read: {exception.Message}");
        }

        if (IsPerGame
            && !string.IsNullOrWhiteSpace(header.DiscHash)
            && !string.Equals(
                SaveSlotQuery.NormalizeGameId(header.DiscHash),
                GameId,
                StringComparison.OrdinalIgnoreCase))
        {
            return new AutoSaveLoadResult(
                false,
                $"The autosave belongs to a different disc ({ShortHash(header.DiscHash)}). "
                + "Start the current disc and save again, or delete the autosave.");
        }

        if (!string.IsNullOrWhiteSpace(expectedGameId)
            && !string.IsNullOrWhiteSpace(header.DiscHash)
            && !string.Equals(
                SaveSlotQuery.NormalizeGameId(header.DiscHash),
                SaveSlotQuery.NormalizeGameId(expectedGameId),
                StringComparison.OrdinalIgnoreCase))
        {
            return new AutoSaveLoadResult(
                false,
                $"The autosave belongs to a different disc ({ShortHash(header.DiscHash)}). "
                + "Start the current disc and save again, or delete the autosave.");
        }

        if (!string.IsNullOrWhiteSpace(expectedBiosHash)
            && !string.IsNullOrWhiteSpace(header.BiosHash)
            && !string.Equals(header.BiosHash, expectedBiosHash, StringComparison.OrdinalIgnoreCase))
        {
            return new AutoSaveLoadResult(
                false,
                $"The autosave was written with a different BIOS ({ShortHash(header.BiosHash)}). "
                + "Load that BIOS or delete the autosave.");
        }

        if (!string.Equals(
                header.PatchSetHash,
                expectedPatchSetHash ?? string.Empty,
                StringComparison.OrdinalIgnoreCase)
            && (!string.IsNullOrWhiteSpace(header.PatchSetHash)
                || !string.IsNullOrWhiteSpace(expectedPatchSetHash)))
        {
            return new AutoSaveLoadResult(
                false,
                "The autosave was written with a different game patch set. "
                + "Enable the same patches or delete the autosave.");
        }

        try
        {
            SaveStateSlotInfo info = _slots.LoadWithProgress(
                machine,
                AutoSaveSlot,
                expectedGameId,
                out achievementsProgress,
                expectedPatchSetHash);
            return new AutoSaveLoadResult(
                true,
                $"Resumed autosave at frame {info.FramesExecuted}.");
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            achievementsProgress = null;
            return new AutoSaveLoadResult(
                false,
                $"The autosave could not be loaded: {exception.Message}");
        }
    }

    /// <summary>Deletes the autosave state, sidecar, and thumbnail.</summary>
    /// <returns><see langword="true"/> when a state file was removed.</returns>
    public bool Delete()
    {
        return _slots.Delete(AutoSaveSlot);
    }

    private static string ShortHash(string hash)
    {
        return hash.Length <= 8 ? hash : hash[..8];
    }
}
