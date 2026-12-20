using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Machine;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>
/// Manages numbered quick-save slots under one directory.
/// </summary>
/// <remarks>
/// Use <see cref="ForGame"/> to scope the manager to a game's
/// <c>&lt;save directory&gt;/&lt;GAMEID&gt;</c> directory. Each slot is a native
/// <c>.tdos</c> state plus an optional JSON sidecar with the game name and save time.
/// The state header remains authoritative for the game ID and frame count; the sidecar is
/// metadata only and may be missing for states copied from elsewhere. Writes are atomic
/// and loading never mutates the slot index on failure.
/// </remarks>
public sealed class SaveStateSlotManager
{
    private const string StateExtension = ".tdos";
    private const string MetadataExtension = ".json";
    private const string ThumbnailExtension = ".png";

    private readonly IAppLogger _logger;

    /// <summary>Initializes a new instance of the <see cref="SaveStateSlotManager"/> class.</summary>
    /// <param name="directory">Directory that holds the slot files.</param>
    /// <param name="slotCount">Number of slots. Defaults to ten.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <exception cref="ArgumentException">Thrown when the directory is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the slot count is not positive.</exception>
    public SaveStateSlotManager(string directory, int slotCount = 10, IAppLogger? logger = null)
    {
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.State);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfLessThan(slotCount, 1);
        Directory = Path.GetFullPath(directory);
        GameId = string.Empty;
        SlotCount = slotCount;
    }

    internal SaveStateSlotManager(string directory, int slotCount, string gameId)
        : this(directory, slotCount)
    {
        GameId = SaveStateLayout.NormalizeGameId(gameId);
    }

    /// <summary>Creates a slot manager scoped to one game's subdirectory.</summary>
    /// <param name="saveDirectory">Root save-state directory.</param>
    /// <param name="gameId">4DO game ID; the first eight characters are used.</param>
    /// <param name="slotCount">Number of slots. Defaults to ten.</param>
    /// <returns>A manager whose directory is <c>&lt;saveDirectory&gt;/&lt;GAMEID&gt;</c>.</returns>
    /// <exception cref="ArgumentException">Thrown when the directory or game ID is empty or invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the slot count is not positive.</exception>
    public static SaveStateSlotManager ForGame(
        string saveDirectory,
        string? gameId,
        int slotCount = 10)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        string normalized = SaveStateLayout.NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            throw new ArgumentException(
                "A 3DO game ID is required for per-game save-state storage.",
                nameof(gameId));
        }

        string root = Path.GetFullPath(saveDirectory);
        string directory = SaveStateLayout.GetGameDirectory(root, normalized);
        return new SaveStateSlotManager(directory, slotCount, normalized);
    }

    /// <summary>Gets the absolute slot directory.</summary>
    public string Directory { get; }

    /// <summary>Gets the normalized game ID for a scoped manager, or an empty string for a raw manager.</summary>
    public string GameId { get; }

    /// <summary>Gets a value indicating whether this manager is scoped to one game ID.</summary>
    public bool IsPerGame => GameId.Length > 0;

    /// <summary>Gets the number of slots.</summary>
    public int SlotCount { get; }

    /// <summary>Gets the current slot. Use <see cref="Select"/>, <see cref="Next"/>, or <see cref="Previous"/> to change it.</summary>
    public int CurrentSlot { get; private set; }

    /// <summary>Gets the state file path for a slot.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <returns>The state path.</returns>
    public string GetStatePath(int slot)
    {
        ValidateSlot(slot);
        return Path.Combine(Directory, $"slot-{slot:D2}{StateExtension}");
    }

    /// <summary>Gets the metadata sidecar path for a slot.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <returns>The metadata path.</returns>
    public string GetMetadataPath(int slot)
    {
        ValidateSlot(slot);
        return Path.Combine(Directory, $"slot-{slot:D2}{MetadataExtension}");
    }

    /// <summary>Gets the screenshot thumbnail path for a slot.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <returns>The thumbnail path.</returns>
    public string GetThumbnailPath(int slot)
    {
        ValidateSlot(slot);
        return Path.Combine(Directory, $"slot-{slot:D2}{ThumbnailExtension}");
    }

    /// <summary>Checks whether a slot contains a state file.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <returns><see langword="true"/> when the state file exists.</returns>
    public bool Exists(int slot)
    {
        return File.Exists(GetStatePath(slot));
    }

    /// <summary>Selects a slot.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <returns>The selected slot.</returns>
    public int Select(int slot)
    {
        ValidateSlot(slot);
        CurrentSlot = slot;
        return CurrentSlot;
    }

    /// <summary>Advances to the next slot, wrapping at the end.</summary>
    /// <param name="existingOnly">When true, skip empty slots; the current slot is kept when none exist.</param>
    /// <returns>The selected slot.</returns>
    public int Next(bool existingOnly = false)
    {
        return Move(1, existingOnly);
    }

    /// <summary>Moves to the previous slot, wrapping at the start.</summary>
    /// <param name="existingOnly">When true, skip empty slots; the current slot is kept when none exist.</param>
    /// <returns>The selected slot.</returns>
    public int Previous(bool existingOnly = false)
    {
        return Move(-1, existingOnly);
    }

    /// <summary>Saves the machine to a slot and writes its metadata.</summary>
    /// <param name="machine">Machine to save.</param>
    /// <param name="gameId">Game ID stored in the state header.</param>
    /// <param name="gameName">Display name stored in the sidecar.</param>
    /// <param name="slot">Slot to write, or <see langword="null"/> for <see cref="CurrentSlot"/>.</param>
    /// <param name="retroAchievementsState">
    /// Optional RetroAchievements progress payload stored as a separate state section.
    /// </param>
    /// <param name="name">Optional user name; <see langword="null"/> keeps the previous name.</param>
    /// <param name="notes">Optional user notes; <see langword="null"/> keeps the previous notes.</param>
    /// <param name="patchSetHash">Optional active game patch-set hash stored in the header.</param>
    /// <returns>The written slot information.</returns>
    public SaveStateSlotInfo Save(
        FiveDoMachine machine,
        string? gameId = null,
        string? gameName = null,
        int? slot = null,
        byte[]? retroAchievementsState = null,
        string? name = null,
        string? notes = null,
        string? patchSetHash = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        var target = slot ?? CurrentSlot;
        ValidateSlot(target);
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
                    $"Save slot {target + 1} belongs to game {GameId}, not {gameId}.",
                    nameof(gameId));
            }
        }

        System.IO.Directory.CreateDirectory(Directory);
        SaveStateSlotMetadata? previous = ReadMetadata(target);

        string statePath = GetStatePath(target);
        if (retroAchievementsState is { Length: > 0 })
        {
            using var buffer = new MemoryStream();
            machine.SaveState(buffer, gameId, patchSetHash: patchSetHash);
            FiveDoStateDocument document = FiveDoStateDocument.Parse(buffer.ToArray());
            document.Replace(StateSectionIds.RetroAchievements, 1, retroAchievementsState);
            WriteStateFile(statePath, document.Write());
        }
        else
        {
            machine.SaveStateToFile(statePath, gameId, patchSetHash: patchSetHash);
        }

        WriteThumbnail(machine, target);
        var metadata = new SaveStateSlotMetadata(
            target,
            gameId ?? string.Empty,
            gameName ?? string.Empty,
            DateTimeOffset.UtcNow,
            machine.FramesExecuted,
            name ?? previous?.Name ?? string.Empty,
            notes ?? previous?.Notes ?? string.Empty);
        try
        {
            WriteMetadata(target, metadata);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or JsonException or NotSupportedException)
        {
            // The sidecar is optional; the state file is already complete.
            _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"Save-slot metadata could not be written for slot {target}."), exception);
        }

        CurrentSlot = target;
        return Inspect(target);
    }

    /// <summary>Loads a slot into the machine.</summary>
    /// <param name="machine">Machine to load.</param>
    /// <param name="slot">Slot to read, or <see langword="null"/> for <see cref="CurrentSlot"/>.</param>
    /// <param name="expectedGameId">
    /// Optional game ID of the disc currently inserted. A mismatch is reported through
    /// <see cref="FiveDoMachine.StateWarnings"/> rather than rejected.
    /// </param>
    /// <param name="expectedPatchSetHash">
    /// Optional active game patch-set hash. A mismatch is reported through
    /// <see cref="FiveDoMachine.StateWarnings"/> rather than rejected.
    /// </param>
    /// <returns>The loaded slot information.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the slot has no state file.</exception>
    public SaveStateSlotInfo Load(
        FiveDoMachine machine,
        int? slot = null,
        string? expectedGameId = null,
        string? expectedPatchSetHash = null)
    {
        return LoadWithProgress(machine, slot, expectedGameId, out _, expectedPatchSetHash);
    }

    /// <summary>Loads a slot and returns its optional RetroAchievements progress section.</summary>
    /// <param name="machine">Machine to load.</param>
    /// <param name="slot">Slot to read, or <see langword="null"/> for <see cref="CurrentSlot"/>.</param>
    /// <param name="expectedGameId">
    /// Optional game ID of the disc currently inserted. A mismatch is reported through
    /// <see cref="FiveDoMachine.StateWarnings"/> rather than rejected.
    /// </param>
    /// <param name="retroAchievementsState">
    /// Receives the RetroAchievements section payload, or <see langword="null"/> when the
    /// state was written without one.
    /// </param>
    /// <param name="expectedPatchSetHash">
    /// Optional active game patch-set hash. A mismatch is reported through
    /// <see cref="FiveDoMachine.StateWarnings"/> rather than rejected.
    /// </param>
    /// <returns>The loaded slot information.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the slot has no state file.</exception>
    public SaveStateSlotInfo LoadWithProgress(
        FiveDoMachine machine,
        int? slot,
        string? expectedGameId,
        out byte[]? retroAchievementsState,
        string? expectedPatchSetHash = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        var target = slot ?? CurrentSlot;
        ValidateSlot(target);
        var path = GetStatePath(target);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Save slot {target} is empty.", path);
        }

        retroAchievementsState = null;
        if (IsPerGame)
        {
            try
            {
                string stateGameId = SaveSlotQuery.NormalizeGameId(
                    StateInspector.ReadHeader(path).DiscHash);
                if (stateGameId.Length > 0
                    && !string.Equals(stateGameId, GameId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"Save slot {target + 1} belongs to game {stateGameId}, not {GameId}.");
                }
            }
            catch (InvalidStateException)
            {
                // Let the machine loader report the malformed state with its normal error.
            }
        }

        byte[] stateData = File.ReadAllBytes(path);
        try
        {
            FiveDoStateDocument document = FiveDoStateDocument.Parse(stateData);
            FiveDoStateSection? progress = document.Find(StateSectionIds.RetroAchievements);
            if (progress is not null)
            {
                retroAchievementsState = progress.Payload;
                document.Remove(StateSectionIds.RetroAchievements);
                stateData = document.Write();
            }
        }
        catch (InvalidStateException)
        {
            // Let the machine loader report the malformed state with its normal error.
        }

        machine.LoadState(new MemoryStream(stateData), expectedGameId, expectedPatchSetHash);
        CurrentSlot = target;
        return Inspect(target);
    }

    /// <summary>Deletes a slot's state and metadata.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <returns><see langword="true"/> when a state file was removed.</returns>
    public bool Delete(int slot)
    {
        ValidateSlot(slot);
        var statePath = GetStatePath(slot);
        var removed = File.Exists(statePath);
        File.Delete(statePath);
        File.Delete(GetMetadataPath(slot));
        File.Delete(GetThumbnailPath(slot));
        return removed;
    }

    /// <summary>Updates the user name and notes for an existing slot.</summary>
    /// <param name="slot">Zero-based slot number.</param>
    /// <param name="name">New user name; empty clears it.</param>
    /// <param name="notes">New user notes; empty clears them.</param>
    /// <returns>The updated slot information.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the slot has no state file.</exception>
    public SaveStateSlotInfo UpdateMetadata(int slot, string? name, string? notes)
    {
        ValidateSlot(slot);
        if (!File.Exists(GetStatePath(slot)))
        {
            throw new FileNotFoundException($"Save slot {slot} is empty.", GetStatePath(slot));
        }

        SaveStateSlotInfo info = Inspect(slot);
        SaveStateSlotMetadata metadata = ReadMetadata(slot)
            ?? new SaveStateSlotMetadata(
                slot,
                info.GameId,
                info.GameName,
                DateTimeOffset.UtcNow,
                info.FramesExecuted);
        metadata = metadata with
        {
            Name = name ?? metadata.Name,
            Notes = notes ?? metadata.Notes,
        };
        WriteMetadata(slot, metadata);
        return Inspect(slot);
    }

    /// <summary>Lists every slot, including empty ones.</summary>
    /// <returns>Slot information ordered by slot number.</returns>
    public IReadOnlyList<SaveStateSlotInfo> List()
    {
        var result = new List<SaveStateSlotInfo>(SlotCount);
        for (var slot = 0; slot < SlotCount; slot++)
        {
            result.Add(Inspect(slot));
        }

        return result;
    }

    private SaveStateSlotInfo Inspect(int slot)
    {
        var statePath = GetStatePath(slot);
        if (!File.Exists(statePath))
        {
            return new SaveStateSlotInfo(
                slot,
                statePath,
                false,
                string.Empty,
                string.Empty,
                null,
                -1,
                0,
                string.Empty,
                Name: string.Empty,
                Notes: string.Empty);
        }

        var info = new FileInfo(statePath);
        SaveStateSlotMetadata? metadata = ReadMetadata(slot);
        var thumbnailPath = File.Exists(GetThumbnailPath(slot)) ? GetThumbnailPath(slot) : string.Empty;
        try
        {
            StateInfo state = StateInspector.ReadHeader(statePath);
            return new SaveStateSlotInfo(
                slot,
                statePath,
                true,
                state.DiscHash,
                metadata?.GameName ?? string.Empty,
                metadata?.SavedAtUtc,
                state.FramesExecuted,
                info.Length,
                string.Empty,
                thumbnailPath,
                metadata?.Name ?? string.Empty,
                metadata?.Notes ?? string.Empty);
        }
        catch (Exception exception) when (exception is InvalidStateException or IOException or UnauthorizedAccessException)
        {
            _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"Save slot {slot} could not be inspected."), exception);
            return new SaveStateSlotInfo(
                slot,
                statePath,
                true,
                metadata?.GameId ?? string.Empty,
                metadata?.GameName ?? string.Empty,
                metadata?.SavedAtUtc,
                -1,
                info.Length,
                exception.Message,
                thumbnailPath,
                metadata?.Name ?? string.Empty,
                metadata?.Notes ?? string.Empty);
        }
    }

    private int Move(int delta, bool existingOnly)
    {
        if (!existingOnly)
        {
            CurrentSlot = (CurrentSlot + delta + SlotCount) % SlotCount;
            return CurrentSlot;
        }

        for (var step = 1; step <= SlotCount; step++)
        {
            var candidate = (CurrentSlot + (delta * step) + (SlotCount * SlotCount)) % SlotCount;
            if (Exists(candidate))
            {
                CurrentSlot = candidate;
                return CurrentSlot;
            }
        }

        return CurrentSlot;
    }

    private void WriteStateFile(string path, byte[] bytes)
    {
        var temporary = path + "." + Path.GetRandomFileName() + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    private void WriteThumbnail(FiveDoMachine machine, int slot)
    {
        VdlFrame frame = machine.Frame;
        if (frame.SourceWidth <= 0 || frame.SourceHeight <= 0)
        {
            return;
        }

        try
        {
            var buffer = new FrameBuffer(frame.SourceWidth, frame.SourceHeight);
            FrameAssembler.Assemble(frame, buffer, buffer.Width, buffer.Height);
            PngDumper.Write(buffer, GetThumbnailPath(slot));
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            // A thumbnail is optional; never fail a state save because the preview could not be written.
            _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"Save-slot thumbnail could not be written for slot {slot}."), exception);
        }
    }

    private void WriteMetadata(int slot, SaveStateSlotMetadata metadata)
    {
        var path = GetMetadataPath(slot);
        var temporary = path + "." + Path.GetRandomFileName() + ".tmp";
        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(metadata, SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"The temporary save-slot file {path} could not be deleted."), exception);
        }
    }

    private SaveStateSlotMetadata? ReadMetadata(int slot)
    {
        var path = GetMetadataPath(slot);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(
                File.ReadAllText(path),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"Save-slot metadata could not be read for slot {slot}."), exception);
            return null;
        }
    }

    private void ValidateSlot(int slot)
    {
        if (slot < 0 || slot >= SlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, $"The slot must be between 0 and {SlotCount - 1}.");
        }
    }
}
