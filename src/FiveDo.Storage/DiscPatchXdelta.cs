using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace FiveDo.Storage;

public static partial class DiscPatch
{
    /// <summary>
    /// Reads patch metadata without applying the patch.
    /// </summary>
    /// <param name="patchPath">IPS, BPS, or xdelta3 patch path.</param>
    /// <param name="sourcePath">
    /// Optional source image path. When supplied, the source size and any embedded
    /// source SHA-256/CRC-32 are checked. A CHD source is compared through its extracted
    /// 2048-byte data track.
    /// </param>
    /// <param name="chdParentPath">Optional parent CHD for a differential CHD source.</param>
    /// <returns>Patch metadata.</returns>
    /// <exception cref="ArgumentException">Thrown when a path is empty.</exception>
    /// <exception cref="DiscPatchException">Thrown when the patch is malformed or a hash does not match.</exception>
    /// <exception cref="IOException">Thrown when the patch or source cannot be read.</exception>
    public static DiscPatchInfo Inspect(
        string patchPath,
        string? sourcePath = null,
        string? chdParentPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patchPath);
        string patchFull = Path.GetFullPath(patchPath);
        if (!File.Exists(patchFull))
        {
            throw new DiscPatchException($"The patch file '{patchPath}' does not exist.");
        }

        var patchInfo = new FileInfo(patchFull);
        if (patchInfo.Length > MaxPatchBytes)
        {
            throw new DiscPatchException(
                $"The patch is {patchInfo.Length} bytes; the maximum is {MaxPatchBytes}.");
        }

        byte[] patch = File.ReadAllBytes(patchFull);
        DiscPatchFormat format = DetectFormat(patch);
        PreparedPatchSource? prepared = null;
        try
        {
            string? sourceFull = null;
            long? sourceLength = null;
            bool sourceIsChd = false;
            if (!string.IsNullOrWhiteSpace(sourcePath))
            {
                sourceFull = Path.GetFullPath(sourcePath);
                if (!File.Exists(sourceFull))
                {
                    throw new DiscPatchException($"The source image '{sourcePath}' does not exist.");
                }

                ValidateImagePath(sourceFull);
                sourceIsChd = IsChdPath(sourceFull);
                prepared = PreparePatchSource(sourceFull, chdParentPath);
                sourceFull = prepared.Path;
                sourceLength = new FileInfo(sourceFull).Length;
            }

            DiscPatchInfo info = format switch
            {
                DiscPatchFormat.Ips => InspectIps(patch),
                DiscPatchFormat.Bps => InspectBps(patch, sourceFull, sourceLength),
                _ => InspectXdelta(patch, sourceFull, sourceLength),
            };

            if (sourceIsChd)
            {
                info = info with
                {
                    Note = AppendNote(
                        info.Note,
                        "The CHD source was compared through its extracted 2048-byte data track."),
                };
            }

            return info;
        }
        finally
        {
            prepared?.Dispose();
        }
    }

    private static DiscPatchResult ApplyXdelta(
        Stream source,
        ReadOnlySpan<byte> patch,
        Stream target,
        string sourceSha)
    {
        VcdiffInfo info = Vcdiff.ParseInfo(patch);
        if (info.SourceSha256 is not null
            && !string.Equals(info.SourceSha256, sourceSha, StringComparison.Ordinal))
        {
            throw new DiscPatchException(
                $"The source SHA-256 is {sourceSha}, "
                + $"not the xdelta3 header value {info.SourceSha256}.");
        }

        long targetBytes = Vcdiff.Apply(source, patch, target);
        target.SetLength(targetBytes);
        return new DiscPatchResult(
            DiscPatchFormat.Xdelta3,
            source.Length,
            targetBytes,
            sourceSha,
            string.Empty,
            SourceCrc32: null,
            TargetCrc32: null,
            PatchCrc32: null,
            info.SecondaryCompressor,
            info.WindowCount,
            info.ApplicationHeader,
            info.SourceSha256,
            info.TargetSha256);
    }

    private static DiscPatchInfo InspectXdelta(
        byte[] patch,
        string? sourceFull,
        long? sourceLength)
    {
        VcdiffInfo info = Vcdiff.ParseInfo(patch);
        bool? sourceMatches = null;
        if (sourceLength is not null)
        {
            sourceMatches = sourceLength >= info.MinimumSourceBytes;
            if (sourceMatches == true && info.SourceSha256 is not null)
            {
                sourceMatches = string.Equals(
                    ComputeSha256(sourceFull!),
                    info.SourceSha256,
                    StringComparison.Ordinal);
            }
        }

        string? note = info.SecondaryCompressorId == Vcdiff.SecondaryFgk
            ? "FGK secondary compression is reported but not supported by the apply path."
            : null;
        return new DiscPatchInfo(
            DiscPatchFormat.Xdelta3,
            patch.LongLength,
            info.MinimumSourceBytes,
            info.TargetBytes,
            null,
            null,
            null,
            info.SecondaryCompressor,
            info.ApplicationHeader,
            info.SourceName,
            info.TargetName,
            info.SourceSha256,
            info.TargetSha256,
            info.WindowCount,
            sourceMatches,
            note);
    }

    private static DiscPatchInfo InspectBps(
        byte[] patch,
        string? sourceFull,
        long? sourceLength)
    {
        BpsInfo info = ParseBpsInfo(patch);
        bool? sourceMatches = null;
        if (sourceLength is not null)
        {
            sourceMatches = sourceLength == info.SourceBytes;
            if (sourceMatches == true)
            {
                using FileStream stream = File.OpenRead(sourceFull!);
                sourceMatches = DiscPatchCrc32.Compute(stream) == info.SourceCrc32;
            }
        }

        return new DiscPatchInfo(
            DiscPatchFormat.Bps,
            patch.LongLength,
            info.SourceBytes,
            info.TargetBytes,
            info.SourceCrc32,
            info.TargetCrc32,
            info.PatchCrc32,
            null,
            info.MetadataText,
            null,
            null,
            null,
            null,
            1,
            sourceMatches,
            info.MetadataText);
    }

    private static DiscPatchInfo InspectIps(byte[] patch)
    {
        long targetBytes = ParseIpsTargetBytes(patch);
        return new DiscPatchInfo(
            DiscPatchFormat.Ips,
            patch.LongLength,
            null,
            targetBytes,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            1,
            null,
            "IPS has no embedded source size or checksums.");
    }

    private static long ParseIpsTargetBytes(ReadOnlySpan<byte> patch)
    {
        if (patch.Length < 8
            || patch[0] != (byte)'P'
            || patch[1] != (byte)'A'
            || patch[2] != (byte)'T'
            || patch[3] != (byte)'C'
            || patch[4] != (byte)'H')
        {
            throw new DiscPatchException("The IPS patch is truncated or has a bad header.");
        }

        var offset = 5;
        long targetBytes = 0;
        while (true)
        {
            Require(patch, offset, 3, "IPS record header");
            int address = (patch[offset] << 16) | (patch[offset + 1] << 8) | patch[offset + 2];
            offset += 3;
            if (address == 0x454F46)
            {
                return targetBytes;
            }

            Require(patch, offset, 2, "IPS record size");
            int size = (patch[offset] << 8) | patch[offset + 1];
            offset += 2;
            long end;
            if (size == 0)
            {
                Require(patch, offset, 3, "IPS run record");
                int runLength = (patch[offset] << 8) | patch[offset + 1];
                offset += 3;
                if (runLength == 0)
                {
                    throw new DiscPatchException("The IPS patch contains an empty run record.");
                }

                end = (long)address + runLength;
            }
            else
            {
                Require(patch, offset, size, "IPS record data");
                offset += size;
                end = (long)address + size;
            }

            targetBytes = Math.Max(targetBytes, end);
            if (targetBytes > MaxImageBytes)
            {
                throw new DiscPatchException("The IPS patch would create an image larger than 4 GiB.");
            }
        }
    }

    private static BpsInfo ParseBpsInfo(ReadOnlySpan<byte> patch)
    {
        if (patch.Length < 4 + 3 + 12
            || patch[0] != (byte)'B'
            || patch[1] != (byte)'P'
            || patch[2] != (byte)'S'
            || patch[3] != (byte)'1')
        {
            throw new DiscPatchException("The BPS patch is truncated or has a bad header.");
        }

        var offset = 4;
        long sourceSize = ReadBpsNumber(patch, ref offset);
        long targetSize = ReadBpsNumber(patch, ref offset);
        long metadataSize = ReadBpsNumber(patch, ref offset);
        if (sourceSize is < 0 or > MaxImageBytes || targetSize is < 0 or > MaxImageBytes)
        {
            throw new DiscPatchException("The BPS patch declares an unsupported image size.");
        }

        if (metadataSize < 0 || metadataSize > patch.Length - offset - 12)
        {
            throw new DiscPatchException("The BPS patch declares an invalid metadata length.");
        }

        string? metadataText = null;
        if (metadataSize > 0)
        {
            byte[] metadata = patch.Slice(offset, checked((int)metadataSize)).ToArray();
            if (IsPrintable(metadata))
            {
                metadataText = Encoding.UTF8.GetString(metadata);
            }
        }

        int trailer = patch.Length - 12;
        uint expectedPatchCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch[^4..]);
        uint actualPatchCrc = DiscPatchCrc32.Compute(patch[..^4]);
        if (expectedPatchCrc != actualPatchCrc)
        {
            throw new DiscPatchException(
                $"The BPS patch CRC-32 is 0x{actualPatchCrc:x8}, not the recorded 0x{expectedPatchCrc:x8}.");
        }

        uint sourceCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch.Slice(trailer, 4));
        uint targetCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch.Slice(trailer + 4, 4));
        uint tailCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch.Slice(trailer + 8, 4));
        if (tailCrc != expectedPatchCrc)
        {
            throw new DiscPatchException("The BPS patch CRC-32 appears twice with different values.");
        }

        return new BpsInfo(sourceSize, targetSize, sourceCrc, targetCrc, expectedPatchCrc, metadataText);
    }

    private static bool IsPrintable(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0)
        {
            return false;
        }

        foreach (byte value in data)
        {
            if (value is < 0x20 and not (0x09 or 0x0A or 0x0D))
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct BpsInfo(
        long SourceBytes,
        long TargetBytes,
        uint SourceCrc32,
        uint TargetCrc32,
        uint PatchCrc32,
        string? MetadataText);
}
