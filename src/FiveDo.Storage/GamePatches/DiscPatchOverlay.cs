using System;
using System.Security.Cryptography;
using FiveDo.Core;

namespace FiveDo.Storage;

/// <summary>Result of applying one patch in memory to a disc source.</summary>
/// <param name="Disc">Patched disc view. The caller owns and must dispose it.</param>
/// <param name="Result">Patch metadata, including the clean source and patched SHA-256 values.</param>
public sealed record DiscPatchOverlayResult(PatchedDiscSource Disc, DiscPatchResult Result);

public static partial class DiscPatch
{
    /// <summary>
    /// Applies a patch to a clean disc source without writing a patched image.
    /// </summary>
    /// <remarks>
    /// Only the changed byte ranges are retained. The source must expose 2048-byte
    /// cooked sectors and must not be a tracked raw container; convert BIN/CUE, CHD,
    /// CDI, NRG, MDS, or CCD images to an ISO/IMG first. The caller keeps ownership of
    /// <paramref name="source"/> when this method throws; on success, ownership moves to
    /// the returned <see cref="PatchedDiscSource"/>.
    /// </remarks>
    /// <param name="source">Clean 2048-byte source image.</param>
    /// <param name="patch">IPS, BPS, or xdelta3 patch bytes.</param>
    /// <param name="expectedSourceSha256">Optional expected clean-image SHA-256.</param>
    /// <param name="expectedTargetSha256">Optional expected patched-image SHA-256.</param>
    /// <param name="expectedPatchSha256">Optional expected patch-file SHA-256.</param>
    /// <returns>The patched disc view and patch metadata.</returns>
    /// <exception cref="DiscPatchException">
    /// Thrown when the patch is malformed, mismatched, or the source container cannot be
    /// patched in memory.
    /// </exception>
    public static DiscPatchOverlayResult ApplyOverlay(
        IDiscSource source,
        ReadOnlySpan<byte> patch,
        string? expectedSourceSha256 = null,
        string? expectedTargetSha256 = null,
        string? expectedPatchSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        IDiscSource rawSource = UnwrapPrefetch(source);
        if (rawSource.SectorSize != DiscSourceStream.SectorBytes)
        {
            throw new DiscPatchException(
                $"In-memory game patches need a 2048-byte cooked image, not a "
                + $"{rawSource.SectorSize}-byte source.");
        }

        if (rawSource is ITrackedDiscSource)
        {
            throw new DiscPatchException(
                "In-memory game patches currently support single-track ISO/IMG sources. "
                + "Convert BIN/CUE, CHD, CDI, NRG, MDS, or CCD images to an ISO first.");
        }

        long sourceLength = (long)source.SectorCount * DiscSourceStream.SectorBytes;
        if (sourceLength > MaxImageBytes)
        {
            throw new DiscPatchException(
                $"The source image is {sourceLength} bytes; the maximum is {MaxImageBytes}.");
        }

        string? normalizedSource = NormalizeExpectedHash(expectedSourceSha256, "--source-sha256");
        string? normalizedTarget = NormalizeExpectedHash(expectedTargetSha256, "--target-sha256");
        string? normalizedPatch = NormalizeExpectedHash(expectedPatchSha256, "--patch-sha256");

        if (normalizedPatch is not null)
        {
            string patchSha = Convert.ToHexStringLower(SHA256.HashData(patch));
            if (!string.Equals(patchSha, normalizedPatch, StringComparison.Ordinal))
            {
                throw new DiscPatchException(
                    $"The patch SHA-256 is {patchSha}, not the expected {normalizedPatch}.");
            }
        }

        using var sourceHashStream = new DiscSourceStream(source);
        string sourceSha = Convert.ToHexStringLower(SHA256.HashData(sourceHashStream));
        if (normalizedSource is not null
            && !string.Equals(sourceSha, normalizedSource, StringComparison.Ordinal))
        {
            throw new DiscPatchException(
                $"The source SHA-256 is {sourceSha}, not the expected {normalizedSource}.");
        }

        DiscPatchFormat format = DetectFormat(patch);
        using var overlayBaseline = new DiscSourceStream(source);
        var overlay = new PatchOverlayStream(overlayBaseline, MaxImageBytes);
        using var applySource = new DiscSourceStream(source);
        DiscPatchResult result = format switch
        {
            DiscPatchFormat.Ips => ApplyIps(applySource, patch, overlay, sourceSha),
            DiscPatchFormat.Bps => ApplyBps(applySource, patch, overlay, sourceSha),
            _ => ApplyXdelta(applySource, patch, overlay, sourceSha),
        };

        if (overlay.Length % DiscSourceStream.SectorBytes != 0)
        {
            throw new DiscPatchException(
                $"The patched image is {overlay.Length} bytes, not a whole number of "
                + "2048-byte sectors.");
        }

        overlay.Position = 0;
        string targetSha = Convert.ToHexStringLower(SHA256.HashData(overlay));
        if (result.DeclaredTargetSha256 is not null
            && !string.Equals(result.DeclaredTargetSha256, targetSha, StringComparison.Ordinal))
        {
            throw new DiscPatchException(
                $"The patched SHA-256 is {targetSha}, "
                + $"not the xdelta3 header value {result.DeclaredTargetSha256}.");
        }

        if (normalizedTarget is not null
            && !string.Equals(targetSha, normalizedTarget, StringComparison.Ordinal))
        {
            throw new DiscPatchException(
                $"The patched SHA-256 is {targetSha}, not the expected {normalizedTarget}.");
        }

        result = result with
        {
            TargetBytes = overlay.Length,
            TargetSha256 = targetSha,
        };

        PatchOverlay sealedOverlay = overlay.Seal();
        return new DiscPatchOverlayResult(new PatchedDiscSource(source, sealedOverlay), result);
    }

    /// <summary>Checks whether a source can be patched in memory.</summary>
    /// <param name="source">Source image.</param>
    /// <returns><see langword="true"/> for a 2048-byte single-track source.</returns>
    public static bool SupportsInMemoryPatch(IDiscSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        IDiscSource rawSource = UnwrapPrefetch(source);
        return rawSource.SectorSize == DiscSourceStream.SectorBytes && rawSource is not ITrackedDiscSource;
    }

    private static IDiscSource UnwrapPrefetch(IDiscSource source)
    {
        while (source is PrefetchingDiscSource prefetch)
        {
            source = prefetch.InnerSource;
        }

        return source;
    }
}
