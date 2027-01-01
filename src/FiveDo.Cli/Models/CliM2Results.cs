using System.Collections.Generic;
using FiveDo.Host.M2;

namespace FiveDo.Cli;

internal sealed record CliM2InfoResult(
    bool Ok,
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
    int SectorCount);

internal sealed record CliM2VerifyResult(
    bool Ok,
    bool Verified,
    string SetName,
    string DisplayName,
    int BootRomBytes,
    bool HasEeprom,
    bool HasTimekeeper,
    bool HasYmz280b,
    string? DiscPath,
    int TrackCount,
    int SectorCount);

internal sealed record CliM2RunResult(
    bool Ok,
    string SetName,
    string DisplayName,
    int Frames,
    double Seconds,
    double FramesPerSecond,
    long Fields,
    uint FrameHash,
    string? StateIn,
    string? StateOut,
    string? FrameOut,
    string? WavOut,
    string NvramDirectory,
    string? InputScript,
    string? AutoSaveIn,
    string? AutoSaveOut);

internal sealed record CliM2StateInfoResult(
    bool Ok,
    string Path,
    int FormatVersion,
    string SetName,
    int PayloadBytes,
    long FileBytes);

internal sealed record CliM2NvramResult(
    bool Ok,
    string Action,
    string SetName,
    string Directory,
    string EepromPath,
    bool EepromExists,
    string TimekeeperPath,
    bool TimekeeperExists,
    string BatteryPath,
    bool BatteryExists);

internal sealed record CliM2SlotEntry(
    int Slot,
    string Path,
    bool Exists,
    int FormatVersion,
    string SetName,
    int PayloadBytes,
    long FileBytes);

internal sealed record CliM2SlotsResult(
    bool Ok,
    string SetName,
    string Directory,
    IReadOnlyList<CliM2SlotEntry> Slots);

internal sealed record CliM2SmokeResult(
    bool Ok,
    bool Verified,
    string SetName,
    string DisplayName,
    int Frames,
    bool Match,
    uint FrameHash,
    double Seconds,
    string? InputScript);

internal sealed record CliM2AutoSaveResult(
    bool Ok,
    string Action,
    string SetName,
    string Path,
    string Directory,
    bool Exists,
    int FormatVersion,
    string StateSetName,
    int PayloadBytes,
    long FileBytes);

internal sealed record CliM2DiagnosticsResult(
    bool Ok,
    M2DiagnosticsReport Report);
