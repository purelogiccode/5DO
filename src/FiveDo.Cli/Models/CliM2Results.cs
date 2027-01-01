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
    string NvramDirectory);

internal sealed record CliM2StateInfoResult(
    bool Ok,
    string Path,
    int FormatVersion,
    string SetName,
    int PayloadBytes,
    long FileBytes);
