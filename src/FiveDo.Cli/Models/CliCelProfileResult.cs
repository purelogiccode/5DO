namespace FiveDo.Cli;

/// <summary>Aggregate CEL rasterizer work emitted by <c>run --cel-profile --json</c>.</summary>
internal sealed record CliCelProfileResult(
    long Lists,
    long Commands,
    long PackedCommands,
    long LiteralCommands,
    long LrCommands,
    long ArbitraryCommands,
    long Pixels,
    long Texels,
    double ElapsedMilliseconds,
    double MaxCommandMilliseconds);
