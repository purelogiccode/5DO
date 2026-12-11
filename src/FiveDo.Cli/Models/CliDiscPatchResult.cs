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
    uint? PatchCrc32);
