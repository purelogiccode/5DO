using System;
using System.IO;
using System.Text.Json;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Headless 3DO M2 diagnostic snapshot: board/media identity, storage state, input
/// configuration, and optional live machine counters.
/// </summary>
/// <param name="SetName">M2 set name.</param>
/// <param name="DisplayName">Board display name.</param>
/// <param name="RamMegabytes">Total main RAM in megabytes.</param>
/// <param name="Raster">Raster timing preset.</param>
/// <param name="InputProfile">Board input profile.</param>
/// <param name="BootRomBytes">Boot ROM size in bytes.</param>
/// <param name="EepromBytes">Default EEPROM image size in bytes.</param>
/// <param name="TimekeeperBytes">Default timekeeper image size in bytes.</param>
/// <param name="Ymz280bBytes">YMZ280B sample ROM size in bytes.</param>
/// <param name="RomZipPath">ROM ZIP path.</param>
/// <param name="DiscPath">Optional disc image path.</param>
/// <param name="TrackCount">Disc track count.</param>
/// <param name="SectorCount">Disc sector count.</param>
/// <param name="SaveDirectory">Per-set save-state directory.</param>
/// <param name="ExistingSlots">Number of existing manual save slots (0-10).</param>
/// <param name="AutoSavePath">Rolling autosave file path.</param>
/// <param name="AutoSaveExists">Whether the rolling autosave file exists.</param>
/// <param name="NvramDirectory">Per-set NVRAM directory.</param>
/// <param name="EepromPresent">Whether the persisted EEPROM file exists.</param>
/// <param name="TimekeeperPresent">Whether the persisted timekeeper file exists.</param>
/// <param name="BatteryPresent">Whether the persisted home battery file exists.</param>
/// <param name="InputConfigName">Configured input profile name.</param>
/// <param name="PadCount">Configured home control-port pad count.</param>
/// <param name="MouseEnabled">Whether the mouse pod is configured.</param>
/// <param name="StereoGlassesEnabled">Whether the stereo-glasses pod is configured.</param>
/// <param name="AnalogStickEnabled">Whether the analog-stick pod is configured.</param>
/// <param name="SteeringWheelEnabled">Whether the steering-wheel pod is configured.</param>
/// <param name="LightGunEnabled">Whether the light-gun pod is configured.</param>
/// <param name="KeyboardEnabled">Whether the keyboard pod is configured.</param>
/// <param name="SplitterEnabled">Whether the splitter pod is configured.</param>
/// <param name="DipOverride">Optional DIP switch override.</param>
/// <param name="Cpu1Pc">Optional live CPU 1 program counter.</param>
/// <param name="Cpu2Pc">Optional live CPU 2 program counter.</param>
/// <param name="SchedulerTime">Optional live scheduler time.</param>
/// <param name="CtrlPortDmaTransfers">Optional live control-port DMA transfer count.</param>
public sealed record M2DiagnosticsReport(
    string SetName,
    string DisplayName,
    int RamMegabytes,
    string Raster,
    string InputProfile,
    int BootRomBytes,
    int EepromBytes,
    int TimekeeperBytes,
    int Ymz280bBytes,
    string RomZipPath,
    string? DiscPath,
    int TrackCount,
    int SectorCount,
    string SaveDirectory,
    int ExistingSlots,
    string AutoSavePath,
    bool AutoSaveExists,
    string NvramDirectory,
    bool EepromPresent,
    bool TimekeeperPresent,
    bool BatteryPresent,
    string InputConfigName,
    int PadCount,
    bool MouseEnabled,
    bool StereoGlassesEnabled,
    bool AnalogStickEnabled,
    bool SteeringWheelEnabled,
    bool LightGunEnabled,
    bool KeyboardEnabled,
    bool SplitterEnabled,
    byte? DipOverride,
    uint? Cpu1Pc,
    uint? Cpu2Pc,
    ulong? SchedulerTime,
    ulong? CtrlPortDmaTransfers);

/// <summary>
/// Builds 3DO M2 diagnostic reports for the CLI and diagnostics bundles.
/// </summary>
public static class M2Diagnostics
{
    /// <summary>Creates a diagnostics report for loaded M2 media and storage roots.</summary>
    /// <param name="media">Loaded M2 media.</param>
    /// <param name="saveRoot">Save-state root directory.</param>
    /// <param name="nvramDirectory">Per-set NVRAM directory.</param>
    /// <param name="inputConfig">Optional input configuration; defaults to the built-in profile.</param>
    /// <param name="machine">Optional live machine for CPU/scheduler counters.</param>
    /// <returns>The diagnostic snapshot.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="media"/> is null.</exception>
    public static M2DiagnosticsReport Create(
        M2LoadedMedia media,
        string saveRoot,
        string nvramDirectory,
        M2InputConfig? inputConfig = null,
        M2Machine? machine = null)
    {
        ArgumentNullException.ThrowIfNull(media);
        ArgumentException.ThrowIfNullOrWhiteSpace(saveRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(nvramDirectory);
        M2BoardConfig config = media.Board.CreateBoardConfig();
        string saveDirectory = M2StoragePaths.ResolveStateDirectory(saveRoot, media.Board.SetName);
        int existingSlots = 0;
        for (int slot = 0; slot < 10; slot++)
        {
            if (File.Exists(M2StoragePaths.ResolveStateFile(saveRoot, media.Board.SetName, slot)))
            {
                existingSlots++;
            }
        }

        string autoSavePath = M2StoragePaths.ResolveAutoSaveFile(saveRoot, media.Board.SetName);
        M2InputConfig input = (inputConfig ?? M2InputConfig.CreateDefault()).Clone();
        input.Normalize();
        return new M2DiagnosticsReport(
            SetName: media.Board.SetName,
            DisplayName: media.Board.DisplayName,
            RamMegabytes: config.RamBank1Megabytes + config.RamBank2Megabytes,
            Raster: config.Raster.ToString(),
            InputProfile: config.InputProfile.ToString(),
            BootRomBytes: media.BootRom.Length,
            EepromBytes: media.EepromImage.Length,
            TimekeeperBytes: media.TimekeeperImage.Length,
            Ymz280bBytes: media.Ymz280bRom.Length,
            RomZipPath: media.RomZipPath,
            DiscPath: media.DiscPath,
            TrackCount: media.Disc?.Tracks.Count ?? 0,
            SectorCount: media.Disc?.SectorCount ?? 0,
            SaveDirectory: saveDirectory,
            ExistingSlots: existingSlots,
            AutoSavePath: autoSavePath,
            AutoSaveExists: File.Exists(autoSavePath),
            NvramDirectory: nvramDirectory,
            EepromPresent: File.Exists(Path.Combine(nvramDirectory, M2NvramStore.EepromFileName)),
            TimekeeperPresent: File.Exists(Path.Combine(nvramDirectory, M2NvramStore.TimekeeperFileName)),
            BatteryPresent: File.Exists(Path.Combine(nvramDirectory, M2NvramStore.BatteryFileName)),
            InputConfigName: input.Name,
            PadCount: input.PadCount,
            MouseEnabled: input.MouseEnabled,
            StereoGlassesEnabled: input.StereoGlassesEnabled,
            AnalogStickEnabled: input.AnalogStickEnabled,
            SteeringWheelEnabled: input.SteeringWheelEnabled,
            LightGunEnabled: input.LightGunEnabled,
            KeyboardEnabled: input.KeyboardEnabled,
            SplitterEnabled: input.SplitterEnabled,
            DipOverride: input.DipSwitches,
            Cpu1Pc: machine?.Cpu1.Pc,
            Cpu2Pc: machine?.Cpu2.Pc,
            SchedulerTime: machine?.Scheduler.Time,
            CtrlPortDmaTransfers: machine?.CtrlPort.DmaTransferCount);
    }

    /// <summary>Serializes a diagnostic report to camelCase JSON.</summary>
    /// <param name="report">Report to serialize.</param>
    /// <returns>Indented JSON text.</returns>
    public static string ToJson(M2DiagnosticsReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, M2DiagnosticsJsonContext.Default.M2DiagnosticsReport);
    }
}
