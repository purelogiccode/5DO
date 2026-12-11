namespace FiveDo.Cli;

internal sealed record CliDiscPatchResult(
    bool Ok,
    string Source,
    string Patch,
    string Output,
    string Format,
    long SourceBytes,
    long TargetBytes,
    string SourceSha256,
    string TargetSha256,
    uint? SourceCrc32,
    uint? TargetCrc32,
    uint? PatchCrc32,
    string? SecondaryCompressor,
    int WindowCount,
    string? ApplicationHeader,
    string? DeclaredSourceSha256,
    string? DeclaredTargetSha256,
    long? OutputBytes,
    string? OutputSha256);
