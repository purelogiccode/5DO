namespace FiveDo.Storage;

/// <summary>
/// Metadata read from an IPS, BPS, or xdelta3 patch without applying it.
/// </summary>
/// <param name="Format">Detected patch format.</param>
/// <param name="PatchBytes">Patch file size in bytes.</param>
/// <param name="SourceBytes">
/// Declared source size for BPS, the minimum source size for xdelta3, or
/// <see langword="null"/> for IPS.
/// </param>
/// <param name="TargetBytes">
/// Declared target size for BPS/xdelta3, or the minimum target end offset for IPS.
/// </param>
/// <param name="SourceCrc32">BPS source CRC-32, or <see langword="null"/>.</param>
/// <param name="TargetCrc32">BPS target CRC-32, or <see langword="null"/>.</param>
/// <param name="PatchCrc32">BPS patch CRC-32, or <see langword="null"/>.</param>
/// <param name="SecondaryCompressor">
/// xdelta3 secondary compressor label (`none`, `djw`, `lzma`, `fgk`), or
/// <see langword="null"/> for IPS/BPS.
/// </param>
/// <param name="ApplicationHeader">xdelta3 application header, or <see langword="null"/>.</param>
/// <param name="SourceName">Source name embedded in the xdelta3 application header.</param>
/// <param name="TargetName">Target name embedded in the xdelta3 application header.</param>
/// <param name="SourceSha256">Source SHA-256 embedded in the xdelta3 application header.</param>
/// <param name="TargetSha256">Target SHA-256 embedded in the xdelta3 application header.</param>
/// <param name="WindowCount">Number of xdelta3 target windows, or 1 for IPS/BPS.</param>
/// <param name="SourceSizeMatches">
/// Whether the supplied source file satisfies the declared or minimum source size.
/// <see langword="null"/> when no source was supplied or the format declares no size.
/// </param>
/// <param name="Note">Human-readable format note, or <see langword="null"/>.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "The CLI, desktop, and tests consume the patch metadata.")]
public sealed record DiscPatchInfo(
    DiscPatchFormat Format,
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
