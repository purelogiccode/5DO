using System.Globalization;

namespace FiveDo.Madam;

/// <summary>
/// Aggregate CEL-rasterizer work collected while <see cref="Madam.ProfileCel"/> is enabled.
/// </summary>
/// <param name="Lists">Number of CEL lists drawn.</param>
/// <param name="Commands">Number of CEL commands dispatched to a rasterizer.</param>
/// <param name="PackedCommands">Packed CELs dispatched.</param>
/// <param name="LiteralCommands">Literal CELs dispatched.</param>
/// <param name="LrCommands">LR-format CELs dispatched.</param>
/// <param name="ArbitraryCommands">CELs that selected arbitrary-quad texel mapping.</param>
/// <param name="Pixels">Frame-buffer pixels written by the rasterizer.</param>
/// <param name="Texels">Source texels walked by arbitrary-quad mapping.</param>
/// <param name="ElapsedMilliseconds">Time spent inside CEL rasterizer calls.</param>
/// <param name="MaxCommandMilliseconds">Longest single-command rasterizer time.</param>
public sealed record CelProfileStats(
    long Lists,
    long Commands,
    long PackedCommands,
    long LiteralCommands,
    long LrCommands,
    long ArbitraryCommands,
    long Pixels,
    long Texels,
    double ElapsedMilliseconds,
    double MaxCommandMilliseconds)
{
    /// <summary>Gets a value indicating whether any work was recorded.</summary>
    public bool HasWork => Lists > 0 || Commands > 0;

    /// <summary>Gets the average rasterizer time per command.</summary>
    public double AverageCommandMilliseconds =>
        Commands > 0 ? ElapsedMilliseconds / Commands : 0;

    /// <summary>Gets a compact text summary for diagnostics.</summary>
    public string Summary => string.Create(
        CultureInfo.InvariantCulture,
        $"lists={Lists} commands={Commands} packed={PackedCommands} literal={LiteralCommands} "
        + $"lr={LrCommands} arbitrary={ArbitraryCommands} pixels={Pixels} texels={Texels} "
        + $"elapsed={ElapsedMilliseconds:F3}ms max={MaxCommandMilliseconds:F3}ms");
}
