using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>
/// Resolves the per-game save-state directory layout and migrates legacy flat slot files.
/// </summary>
/// <remarks>
/// Numbered slots and the rolling autosave live below a normalized 4DO game-ID directory:
/// <c>&lt;save directory&gt;/&lt;GAMEID&gt;/slot-NN.*</c> and
/// <c>&lt;save directory&gt;/&lt;GAMEID&gt;/autosave/slot-00.*</c>. Older flat files in the
/// save root are moved into the matching game directory without overwriting an existing
/// destination.
/// </remarks>
public static class SaveStateLayout
{
    private const string StatePattern = "slot-*.tdos";
    private const string AutoSaveDirectoryName = "autosave";
    private const string AutoSaveStateFileName = "slot-00.tdos";

    /// <summary>Normalizes a game ID for per-game storage and comparisons.</summary>
    /// <param name="gameId">Game ID, or empty/null.</param>
    /// <returns>
    /// The trimmed uppercase ID truncated to eight characters when it contains only ASCII
    /// letters and digits; otherwise an empty string.
    /// </returns>
    public static string NormalizeGameId(string? gameId)
    {
        var normalized = SaveSlotQuery.NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        foreach (char character in normalized)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_'))
            {
                return string.Empty;
            }
        }

        return normalized;
    }

    /// <summary>Gets the directory that owns one game's manual save slots.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="gameId">Game ID.</param>
    /// <returns>The full per-game directory.</returns>
    /// <exception cref="ArgumentException">Thrown when the directory or game ID is empty or invalid.</exception>
    public static string GetGameDirectory(string saveDirectory, string? gameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        var normalized = NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            throw new ArgumentException(
                "A 3DO game ID is required for per-game save-state storage.",
                nameof(gameId));
        }

        return Path.Combine(Path.GetFullPath(saveDirectory), normalized);
    }

    /// <summary>Gets the directory that owns one game's rolling autosave.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="gameId">Game ID.</param>
    /// <returns>The full per-game autosave directory.</returns>
    /// <exception cref="ArgumentException">Thrown when the directory or game ID is empty or invalid.</exception>
    public static string GetAutoSaveDirectory(string saveDirectory, string? gameId)
    {
        return Path.Combine(GetGameDirectory(saveDirectory, gameId), AutoSaveDirectoryName);
    }

    /// <summary>
    /// Moves legacy flat manual slots and the legacy rolling autosave into per-game
    /// directories. Existing destination files are left untouched.
    /// </summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The number of legacy slot sets moved.</returns>
    public static int MigrateLegacyLayout(string? saveDirectory, IAppLogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            return 0;
        }

        string root;
        try
        {
            root = Path.GetFullPath(saveDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return 0;
        }

        if (!Directory.Exists(root))
        {
            return 0;
        }

        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.State);
        var migrated = 0;
        try
        {
            foreach (string statePath in Directory.EnumerateFiles(
                root,
                StatePattern,
                SearchOption.TopDirectoryOnly))
            {
                string? gameId = ReadLegacyGameId(statePath, log);
                if (string.IsNullOrEmpty(gameId))
                {
                    continue;
                }

                string targetDirectory = GetGameDirectory(root, gameId);
                if (MoveStateSet(statePath, targetDirectory, log))
                {
                    migrated++;
                }
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Legacy manual save-state migration could not complete for {root}."),
                exception);
        }

        try
        {
            string legacyAutoSave = Path.Combine(root, AutoSaveDirectoryName, AutoSaveStateFileName);
            if (File.Exists(legacyAutoSave))
            {
                string? gameId = ReadLegacyGameId(legacyAutoSave, log);
                if (!string.IsNullOrEmpty(gameId))
                {
                    string targetDirectory = Path.Combine(
                        GetGameDirectory(root, gameId),
                        AutoSaveDirectoryName);
                    if (MoveStateSet(legacyAutoSave, targetDirectory, log))
                    {
                        migrated++;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Legacy autosave migration could not complete for {root}."),
                exception);
        }

        return migrated;
    }

    /// <summary>Enumerates all per-game slot managers, plus the legacy root when needed.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="slotCount">Number of slots per game.</param>
    /// <returns>Managers ordered by game directory name, with the legacy root last.</returns>
    /// <exception cref="ArgumentException">Thrown when the directory is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the slot count is not positive.</exception>
    public static IReadOnlyList<SaveStateSlotManager> EnumerateAllSlotManagers(
        string saveDirectory,
        int slotCount = 10)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        ArgumentOutOfRangeException.ThrowIfLessThan(slotCount, 1);
        string root = Path.GetFullPath(saveDirectory);
        var managers = new List<SaveStateSlotManager>();
        if (!Directory.Exists(root))
        {
            return managers;
        }

        foreach (string directory in Directory.EnumerateDirectories(root)
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(directory);
            if (!IsGameDirectoryName(name)
                || !Directory.EnumerateFiles(directory, StatePattern, SearchOption.TopDirectoryOnly).Any())
            {
                continue;
            }

            managers.Add(SaveStateSlotManager.ForGame(root, name, slotCount));
        }

        if (Directory.EnumerateFiles(root, StatePattern, SearchOption.TopDirectoryOnly).Any())
        {
            managers.Add(new SaveStateSlotManager(root, slotCount));
        }

        return managers;
    }

    /// <summary>Lists every slot across all per-game directories and any legacy root slots.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="slotCount">Number of slots per game.</param>
    /// <returns>All slot information.</returns>
    public static IReadOnlyList<SaveStateSlotInfo> ListAllSlots(
        string saveDirectory,
        int slotCount = 10)
    {
        var slots = new List<SaveStateSlotInfo>();
        foreach (SaveStateSlotManager manager in EnumerateAllSlotManagers(saveDirectory, slotCount))
        {
            slots.AddRange(manager.List());
        }

        return slots;
    }

    /// <summary>Enumerates all per-game autosave managers and any legacy root autosave manager.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <returns>Managers for the autosaves that exist on disk.</returns>
    /// <exception cref="ArgumentException">Thrown when the directory is empty.</exception>
    public static IReadOnlyList<AutoSaveManager> EnumerateAllAutoSaveManagers(string saveDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        string root = Path.GetFullPath(saveDirectory);
        var managers = new List<AutoSaveManager>();
        if (!Directory.Exists(root))
        {
            return managers;
        }

        foreach (string directory in Directory.EnumerateDirectories(root)
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(directory);
            if (!IsGameDirectoryName(name))
            {
                continue;
            }

            string autoSaveState = Path.Combine(directory, AutoSaveDirectoryName, AutoSaveStateFileName);
            if (File.Exists(autoSaveState))
            {
                managers.Add(AutoSaveManager.ForGame(root, name));
            }
        }

        string legacyState = Path.Combine(root, AutoSaveDirectoryName, AutoSaveStateFileName);
        if (File.Exists(legacyState))
        {
            managers.Add(new AutoSaveManager(root));
        }

        return managers;
    }

    /// <summary>Lists every existing per-game autosave and any legacy root autosave.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <returns>Autosave slot information.</returns>
    public static IReadOnlyList<SaveStateSlotInfo> ListAllAutoSaves(string saveDirectory)
    {
        var slots = new List<SaveStateSlotInfo>();
        foreach (AutoSaveManager manager in EnumerateAllAutoSaveManagers(saveDirectory))
        {
            if (manager.Exists)
            {
                slots.Add(manager.Inspect());
            }
        }

        return slots;
    }

    internal static bool IsGameDirectoryName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || string.Equals(name, AutoSaveDirectoryName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(NormalizeGameId(name), name, StringComparison.Ordinal);
    }

    private static string? ReadLegacyGameId(string statePath, IAppLogger logger)
    {
        try
        {
            string discHash = StateInspector.ReadHeader(statePath).DiscHash;
            string fromHeader = NormalizeGameId(discHash);
            if (fromHeader.Length > 0)
            {
                return fromHeader;
            }
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            // Fall back to the optional metadata sidecar below.
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Legacy save-state header could not be read for {statePath}."),
                exception);
        }

        string metadataPath = Path.ChangeExtension(statePath, ".json");
        if (!File.Exists(metadataPath))
        {
            return null;
        }

        try
        {
            SaveStateSlotMetadata? metadata = JsonSerializer.Deserialize(
                File.ReadAllText(metadataPath),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata);
            return NormalizeGameId(metadata?.GameId);
        }
        catch (Exception exception) when (exception is JsonException
            or IOException
            or UnauthorizedAccessException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Legacy save-state metadata could not be read for {metadataPath}."),
                exception);
            return null;
        }
    }

    private static bool MoveStateSet(string sourceStatePath, string targetDirectory, IAppLogger logger)
    {
        string targetStatePath = Path.Combine(targetDirectory, Path.GetFileName(sourceStatePath));
        if (File.Exists(targetStatePath))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(targetDirectory);
            File.Move(sourceStatePath, targetStatePath);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Legacy save state {sourceStatePath} could not be moved to {targetStatePath}."),
                exception);
            return false;
        }

        string sourceDirectory = Path.GetDirectoryName(sourceStatePath) ?? string.Empty;
        string sourceBaseName = Path.GetFileNameWithoutExtension(sourceStatePath);
        string targetBaseName = Path.GetFileNameWithoutExtension(targetStatePath);
        foreach (string extension in new[] { ".json", ".png" })
        {
            string source = Path.Combine(sourceDirectory, sourceBaseName + extension);
            string target = Path.Combine(targetDirectory, targetBaseName + extension);
            if (!File.Exists(source) || File.Exists(target))
            {
                continue;
            }

            try
            {
                File.Move(source, target);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                logger.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Legacy save-state companion {source} could not be moved to {target}."),
                    exception);
            }
        }

        return true;
    }
}
