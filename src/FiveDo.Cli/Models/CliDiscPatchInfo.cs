namespace FiveDo.Cli;

internal sealed record CliDiscPatchInfo(
    bool Ok,
    string Patch,
    string? Source,
    string Format,
    long PatchBytes,
    long? SourceBytes,
    long? TargetBytes,
    uint? SourceCrc32,
    uint? TargetCrc32,
    uint? PatchCrc32,
    string? SecondaryCompressor,
    string? ApplicationHeader,
    string? SourceName,
    string? TargetName,
    string? SourceSha256,
    string? TargetSha256,
    int WindowCount,
    bool? SourceSizeMatches,
    string? Note);
