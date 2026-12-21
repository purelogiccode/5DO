using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using FiveDo.Core;

namespace FiveDo.Storage;

/// <summary>Supported byte-oriented patch formats.</summary>
public enum DiscPatchFormat
{
    /// <summary>IPS patch, normally a 24-bit address table.</summary>
    Ips,

    /// <summary>BPS patch with source and target CRC-32 checks.</summary>
    Bps,

    /// <summary>xdelta3/VCDIFF patch (RFC 3284) with optional secondary compression.</summary>
    Xdelta3,
}

/// <summary>Summary of a successfully applied disc patch.</summary>
/// <param name="Format">Patch format that was applied.</param>
/// <param name="SourceBytes">Source image size in bytes.</param>
/// <param name="TargetBytes">Patched image size in bytes.</param>
/// <param name="SourceSha256">Lowercase SHA-256 of the source image.</param>
/// <param name="TargetSha256">Lowercase SHA-256 of the patched image.</param>
/// <param name="SourceCrc32">BPS source CRC-32, or <see langword="null"/> for IPS/xdelta3.</param>
/// <param name="TargetCrc32">BPS target CRC-32, or <see langword="null"/> for IPS/xdelta3.</param>
/// <param name="PatchCrc32">BPS patch CRC-32, or <see langword="null"/> for IPS/xdelta3.</param>
/// <param name="SecondaryCompressor">
/// xdelta3 secondary compressor label, or <see langword="null"/> for IPS/BPS.
/// </param>
/// <param name="WindowCount">xdelta3 target-window count, or zero for IPS/BPS.</param>
/// <param name="ApplicationHeader">xdelta3 application header, or <see langword="null"/>.</param>
/// <param name="DeclaredSourceSha256">Source SHA-256 embedded in the xdelta3 application header.</param>
/// <param name="DeclaredTargetSha256">Target SHA-256 embedded in the xdelta3 application header.</param>
/// <param name="OutputBytes">
/// Size of the file that was written. This differs from <paramref name="TargetBytes"/> when the
/// patched image is re-encoded into a CHD container.
/// </param>
/// <param name="OutputSha256">
/// SHA-256 of the file that was written. This differs from <paramref name="TargetSha256"/> when
/// the patched image is re-encoded into a CHD container.
/// </param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "The patch CRC is part of the public result for CLI and tooling evidence.")]
public sealed record DiscPatchResult(
    DiscPatchFormat Format,
    long SourceBytes,
    long TargetBytes,
    string SourceSha256,
    string TargetSha256,
    uint? SourceCrc32,
    uint? TargetCrc32,
    uint? PatchCrc32,
    string? SecondaryCompressor = null,
    int WindowCount = 0,
    string? ApplicationHeader = null,
    string? DeclaredSourceSha256 = null,
    string? DeclaredTargetSha256 = null,
    long? OutputBytes = null,
    string? OutputSha256 = null);

/// <summary>Thrown when a disc patch is malformed, mismatched, or cannot be applied.</summary>
public sealed class DiscPatchException : Exception
{
    /// <summary>Initializes an empty patch error.</summary>
    public DiscPatchException()
        : base("The disc patch could not be applied.")
    {
    }

    /// <summary>Initializes a patch error.</summary>
    /// <param name="message">Human-readable failure reason.</param>
    public DiscPatchException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a patch error with an inner exception.</summary>
    /// <param name="message">Human-readable failure reason.</param>
    /// <param name="innerException">Underlying I/O or validation failure.</param>
    public DiscPatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Applies user-supplied IPS, BPS, or xdelta3 patches to a single-file disc image.
/// </summary>
/// <remarks>
/// <para>
/// The source image is never modified. The caller supplies a distinct output path and the
/// patched image is written to a temporary file before it is moved into place. BPS patches
/// always validate the embedded source, target, and patch CRC-32 values; xdelta3 patches
/// validate each target window's Adler-32 and any source/target SHA-256 values embedded in
/// the application header. Both formats can additionally be checked with an expected source
/// and target SHA-256.
/// </para>
/// <para>
/// ISO, BIN, and IMG images are patched directly. A CHD source is first decompressed to its
/// 2048-byte data track in a temporary ISO, then the patch is applied to that image. When
/// the output path ends in <c>.chd</c>, the patched image is re-encoded as a flat
/// 2048-byte-unit CHD. This is not an in-place CHD update: the CHD block map is compressed
/// as a whole, so changing a hunk requires rewriting the file. CUE, CDI, NRG, MDS, and CCD
/// containers are rejected with a typed error so the user can convert or extract the data
/// track first.
/// </para>
/// </remarks>
public static partial class DiscPatch
{
    /// <summary>Largest patch accepted by the loader.</summary>
    /// <remarks>
    /// xdelta3 patches for disc-sized sources can be tens of megabytes; 256 MiB leaves
    /// room for the largest translations in the supported collection while bounding
    /// memory use when the patch is read into a byte array.
    /// </remarks>
    public const int MaxPatchBytes = 256 * 1024 * 1024;

    /// <summary>Largest source or patched image accepted by the applier.</summary>
    public const long MaxImageBytes = 4L * 1024 * 1024 * 1024;

    private const int CopyBufferSize = 1024 * 1024;
    private static readonly string[] SupportedExtensions = [".iso", ".bin", ".img", ".chd"];

    /// <summary>Detects a patch format from its header.</summary>
    /// <param name="patch">Patch bytes.</param>
    /// <returns>The detected format.</returns>
    /// <exception cref="DiscPatchException">Thrown when the header is unknown or truncated.</exception>
    public static DiscPatchFormat DetectFormat(ReadOnlySpan<byte> patch)
    {
        if (patch.Length >= 5
            && patch[0] == (byte)'P'
            && patch[1] == (byte)'A'
            && patch[2] == (byte)'T'
            && patch[3] == (byte)'C'
            && patch[4] == (byte)'H')
        {
            return DiscPatchFormat.Ips;
        }

        if (patch.Length >= 4
            && patch[0] == (byte)'B'
            && patch[1] == (byte)'P'
            && patch[2] == (byte)'S'
            && patch[3] == (byte)'1')
        {
            return DiscPatchFormat.Bps;
        }

        if (patch.Length >= 5
            && patch[0] == 0xD6
            && patch[1] == 0xC3
            && patch[2] == 0xC4
            && patch[3] == 0x00)
        {
            return DiscPatchFormat.Xdelta3;
        }

        throw new DiscPatchException(
            "The patch is not an IPS (PATCH), BPS (BPS1), or xdelta3/VCDIFF file.");
    }

    /// <summary>Applies a patch to an in-memory image.</summary>
    /// <param name="source">Source image bytes.</param>
    /// <param name="patch">Patch bytes.</param>
    /// <returns>The patched image bytes.</returns>
    /// <exception cref="DiscPatchException">Thrown when the patch is malformed or mismatched.</exception>
    public static byte[] ApplyToBytes(ReadOnlySpan<byte> source, ReadOnlySpan<byte> patch)
    {
        DiscPatchFormat format = DetectFormat(patch);
        using var sourceStream = new MemoryStream(source.ToArray(), writable: false);
        using var targetStream = new MemoryStream();
        DiscPatchResult? result = null;
        switch (format)
        {
            case DiscPatchFormat.Ips:
                _ = ApplyIps(sourceStream, patch, targetStream, string.Empty);
                break;
            case DiscPatchFormat.Bps:
                _ = ApplyBps(sourceStream, patch, targetStream, string.Empty);
                break;
            default:
                string sourceSha = Convert
                    .ToHexString(SHA256.HashData(source))
                    .ToLowerInvariant();
                result = ApplyXdelta(sourceStream, patch, targetStream, sourceSha);
                break;
        }

        byte[] target = targetStream.ToArray();
        if (result?.DeclaredTargetSha256 is not null)
        {
            string targetSha = Convert
                .ToHexString(SHA256.HashData(target))
                .ToLowerInvariant();
            if (!string.Equals(result.DeclaredTargetSha256, targetSha, StringComparison.Ordinal))
            {
                throw new DiscPatchException(
                    $"The patched SHA-256 is {targetSha}, "
                    + $"not the xdelta3 header value {result.DeclaredTargetSha256}.");
            }
        }

        return target;
    }

    /// <summary>Applies a patch file to a disc image and writes a new patched image.</summary>
    /// <param name="sourcePath">Source ISO, BIN, IMG, or CHD path.</param>
    /// <param name="patchPath">IPS, BPS, or xdelta3 patch path.</param>
    /// <param name="outputPath">
    /// New patched image path. It must differ from both inputs. An <c>.iso</c>, <c>.bin</c>,
    /// or <c>.img</c> output receives the patched 2048-byte image; a <c>.chd</c> output is
    /// re-encoded as a flat 2048-byte-unit CHD.
    /// </param>
    /// <param name="expectedSourceSha256">Optional expected source SHA-256.</param>
    /// <param name="expectedTargetSha256">Optional expected patched SHA-256.</param>
    /// <param name="chdParentPath">Optional parent CHD for a differential CHD source.</param>
    /// <param name="logger">Optional logger for disc diagnostics.</param>
    /// <returns>Patch details, including both SHA-256 values.</returns>
    /// <exception cref="ArgumentException">Thrown when a path is empty or equal to another path.</exception>
    /// <exception cref="DiscPatchException">Thrown when the patch is malformed or a hash does not match.</exception>
    /// <exception cref="IOException">Thrown when an input cannot be read or the output cannot be written.</exception>
    public static DiscPatchResult Apply(
        string sourcePath,
        string patchPath,
        string outputPath,
        string? expectedSourceSha256 = null,
        string? expectedTargetSha256 = null,
        string? chdParentPath = null,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(patchPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        string sourceFull = Path.GetFullPath(sourcePath);
        string patchFull = Path.GetFullPath(patchPath);
        string outputFull = Path.GetFullPath(outputPath);
        if (PathsEqual(sourceFull, outputFull))
        {
            throw new ArgumentException(
                "The patched output must be a new file; the source image is never modified.",
                nameof(outputPath));
        }

        if (PathsEqual(patchFull, outputFull))
        {
            throw new ArgumentException(
                "The patched output must not overwrite the patch file.",
                nameof(outputPath));
        }

        if (!File.Exists(sourceFull))
        {
            throw new DiscPatchException($"The source image '{sourcePath}' does not exist.");
        }

        ValidateImagePath(sourceFull);
        bool outputIsChd = IsChdPath(outputFull);
        if (!outputIsChd && !IsSupportedImagePath(outputFull))
        {
            throw new DiscPatchException(
                $"The patched output must be an ISO, BIN, IMG, or CHD file. "
                + $"'{Path.GetFileName(outputPath)}' has an unsupported extension.");
        }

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

        using PreparedPatchSource prepared = PreparePatchSource(sourceFull, chdParentPath, logger);
        var sourceInfo = new FileInfo(prepared.Path);
        if (sourceInfo.Length > MaxImageBytes)
        {
            throw new DiscPatchException(
                $"The source image is {sourceInfo.Length} bytes; the maximum is {MaxImageBytes}.");
        }

        string sourceSha = ComputeSha256(prepared.Path);
        string? normalizedSource = NormalizeExpectedHash(expectedSourceSha256, "--source-sha256");
        if (normalizedSource is not null
            && !string.Equals(normalizedSource, sourceSha, StringComparison.Ordinal))
        {
            throw new DiscPatchException(
                $"The source SHA-256 is {sourceSha}, not the expected {normalizedSource}.");
        }

        string? normalizedTarget = NormalizeExpectedHash(expectedTargetSha256, "--target-sha256");
        string outputDirectory = Path.GetDirectoryName(outputFull) ?? ".";
        Directory.CreateDirectory(outputDirectory);
        if (File.Exists(outputFull))
        {
            throw new DiscPatchException(
                $"The output file '{outputPath}' already exists. Choose a new patched-image path.");
        }

        string? temporaryImagePath = outputFull + ".tmp-" + Guid.NewGuid().ToString("N");
        string? temporaryChdPath = null;
        try
        {
            DiscPatchResult result;
            using (var source = new FileStream(
                       prepared.Path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.Read,
                       CopyBufferSize,
                       FileOptions.SequentialScan))
            using (var target = new FileStream(
                       temporaryImagePath,
                       FileMode.CreateNew,
                       FileAccess.ReadWrite,
                       FileShare.None,
                       CopyBufferSize,
                       FileOptions.SequentialScan))
            {
                result = format switch
                {
                    DiscPatchFormat.Ips => ApplyIps(source, patch, target, sourceSha),
                    DiscPatchFormat.Bps => ApplyBps(source, patch, target, sourceSha),
                    _ => ApplyXdelta(source, patch, target, sourceSha),
                };
                target.Flush(flushToDisk: true);
            }

            string targetSha = ComputeSha256(temporaryImagePath);
            if (normalizedTarget is not null
                && !string.Equals(normalizedTarget, targetSha, StringComparison.Ordinal))
            {
                throw new DiscPatchException(
                    $"The patched SHA-256 is {targetSha}, not the expected {normalizedTarget}.");
            }

            if (result.DeclaredTargetSha256 is not null
                && !string.Equals(result.DeclaredTargetSha256, targetSha, StringComparison.Ordinal))
            {
                throw new DiscPatchException(
                    $"The patched SHA-256 is {targetSha}, "
                    + $"not the xdelta3 header value {result.DeclaredTargetSha256}.");
            }

            string outputSha;
            long outputBytes;
            if (outputIsChd)
            {
                temporaryChdPath = outputFull + ".tmp-" + Guid.NewGuid().ToString("N");
                try
                {
                    using IDiscSource patched = DiscImageFactory.Open(temporaryImagePath, logger: logger);
                    DiscImageWriter.Write(patched, temporaryChdPath, DiscImageFormat.Chd);
                }
                catch (Exception exception) when (exception is IOException
                    or NotSupportedException
                    or ArgumentException)
                {
                    throw new DiscPatchException(
                        $"The patched image could not be encoded as CHD: {exception.Message}",
                        exception);
                }

                File.Move(temporaryChdPath, outputFull, overwrite: false);
                temporaryChdPath = null;
                outputBytes = new FileInfo(outputFull).Length;
                outputSha = ComputeSha256(outputFull);
            }
            else
            {
                File.Move(temporaryImagePath, outputFull, overwrite: false);
                temporaryImagePath = null;
                outputBytes = new FileInfo(outputFull).Length;
                outputSha = targetSha;
            }

            return result with
            {
                TargetSha256 = targetSha,
                OutputBytes = outputBytes,
                OutputSha256 = outputSha,
            };
        }
        finally
        {
            TryDelete(temporaryImagePath);
            TryDelete(temporaryChdPath);
        }
    }

    /// <summary>Validates that a path is a supported single-file data image.</summary>
    /// <param name="path">Image path.</param>
    /// <exception cref="DiscPatchException">Thrown when the container needs extraction first.</exception>
    public static void ValidateImagePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!IsSupportedImagePath(path))
        {
            var extension = Path.GetExtension(path);
            throw new DiscPatchException(
                $"Disc patches support ISO, BIN, IMG, and CHD images. "
                + $"'{Path.GetFileName(path)}' is a {extension} file; convert or extract its data track first.");
        }
    }

    private static bool IsSupportedImagePath(string path)
    {
        var extension = Path.GetExtension(path);
        return Array.Exists(
            SupportedExtensions,
            candidate => string.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsChdPath(string path)
    {
        return string.Equals(
            Path.GetExtension(path),
            ".chd",
            StringComparison.OrdinalIgnoreCase);
    }

    private static PreparedPatchSource PreparePatchSource(string sourceFull, string? chdParentPath, IAppLogger? logger = null)
    {
        if (!IsChdPath(sourceFull))
        {
            return new PreparedPatchSource(sourceFull, temporary: false);
        }

        string temporaryPath = Path.Combine(
            Path.GetTempPath(),
            $"5do-patch-source-{Guid.NewGuid():N}.iso");
        try
        {
            using IDiscSource source = DiscImageFactory.Open(sourceFull, chdParentPath, logger: logger);
            DiscImageWriter.Write(source, temporaryPath, DiscImageFormat.Iso);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or NotSupportedException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            TryDelete(temporaryPath);
            throw new DiscPatchException(
                $"The CHD source '{Path.GetFileName(sourceFull)}' could not be read as a data-only "
                + $"2048-byte disc image: {exception.Message}",
                exception);
        }

        return new PreparedPatchSource(temporaryPath, temporary: true);
    }

    private static string AppendNote(string? existing, string note)
    {
        return string.IsNullOrWhiteSpace(existing) ? note : existing + " " + note;
    }

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best-effort cleanup; the caller's original failure is more important.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup; the caller's original failure is more important.
        }
    }

    private sealed class PreparedPatchSource : IDisposable
    {
        public PreparedPatchSource(string path, bool temporary)
        {
            Path = path;
            _temporary = temporary;
        }

        private readonly bool _temporary;

        public string Path { get; }

        public void Dispose()
        {
            if (_temporary)
            {
                TryDelete(Path);
            }
        }
    }

    private static DiscPatchResult ApplyIps(
        Stream source,
        ReadOnlySpan<byte> patch,
        Stream target,
        string sourceSha)
    {
        if (patch.Length < 8)
        {
            throw new DiscPatchException("The IPS patch is truncated.");
        }

        source.Position = 0;
        source.CopyTo(target);
        long targetLength = source.Length;
        var offset = 5;
        while (true)
        {
            Require(patch, offset, 3, "IPS record header");
            var address = (patch[offset] << 16) | (patch[offset + 1] << 8) | patch[offset + 2];
            offset += 3;
            if (address == 0x454F46)
            {
                break;
            }

            Require(patch, offset, 2, "IPS record size");
            var size = (patch[offset] << 8) | patch[offset + 1];
            offset += 2;
            if (size == 0)
            {
                Require(patch, offset, 3, "IPS run record");
                var runLength = (patch[offset] << 8) | patch[offset + 1];
                offset += 2;
                if (runLength == 0)
                {
                    throw new DiscPatchException("The IPS patch contains an empty run record.");
                }

                byte value = patch[offset++];
                target.Position = address;
                for (var i = 0; i < runLength; i++)
                {
                    target.WriteByte(value);
                }

                targetLength = Math.Max(targetLength, (long)address + runLength);
                if (targetLength > MaxImageBytes)
                {
                    throw new DiscPatchException("The IPS patch would create an image larger than 4 GiB.");
                }

                continue;
            }

            Require(patch, offset, size, "IPS record data");
            target.Position = address;
            target.Write(patch.Slice(offset, size));
            offset += size;
            targetLength = Math.Max(targetLength, (long)address + size);
            if (targetLength > MaxImageBytes)
            {
                throw new DiscPatchException("The IPS patch would create an image larger than 4 GiB.");
            }
        }

        target.SetLength(targetLength);
        return new DiscPatchResult(
            DiscPatchFormat.Ips,
            source.Length,
            targetLength,
            sourceSha,
            string.Empty,
            SourceCrc32: null,
            TargetCrc32: null,
            PatchCrc32: null);
    }

    private static DiscPatchResult ApplyBps(
        Stream source,
        ReadOnlySpan<byte> patch,
        Stream target,
        string sourceSha)
    {
        if (patch.Length < 4 + 3 + 12)
        {
            throw new DiscPatchException("The BPS patch is truncated.");
        }

        var offset = 4;
        long sourceSize = ReadBpsNumber(patch, ref offset);
        long targetSize = ReadBpsNumber(patch, ref offset);
        long metadataSize = ReadBpsNumber(patch, ref offset);
        if (sourceSize is < 0 or > MaxImageBytes || targetSize is < 0 or > MaxImageBytes)
        {
            throw new DiscPatchException("The BPS patch declares an unsupported image size.");
        }

        if (metadataSize < 0 || metadataSize > patch.Length - offset)
        {
            throw new DiscPatchException("The BPS patch declares an invalid metadata length.");
        }

        offset += checked((int)metadataSize);
        if (source.Length != sourceSize)
        {
            throw new DiscPatchException(
                $"The BPS patch expects a {sourceSize}-byte source, but the image is {source.Length} bytes.");
        }

        if (targetSize > int.MaxValue)
        {
            throw new DiscPatchException("The BPS target image is too large for this build.");
        }

        uint expectedPatchCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch[^4..]);
        uint actualPatchCrc = DiscPatchCrc32.Compute(patch[..^4]);
        if (expectedPatchCrc != actualPatchCrc)
        {
            throw new DiscPatchException(
                $"The BPS patch CRC-32 is 0x{actualPatchCrc:x8}, not the recorded 0x{expectedPatchCrc:x8}.");
        }

        target.SetLength(targetSize);
        long outputOffset = 0;
        long sourceRelative = 0;
        long targetRelative = 0;
        var buffer = new byte[CopyBufferSize];
        while (outputOffset < targetSize)
        {
            Require(patch, offset, 1, "BPS action");
            byte action = patch[offset++];
            int command = action & 0x03;
            long length = (action >> 2) + 1;
            if (length == 64)
            {
                length = ReadBpsNumber(patch, ref offset);
            }

            if (length <= 0 || length > int.MaxValue || outputOffset + length > targetSize)
            {
                throw new DiscPatchException("The BPS patch contains an invalid action length.");
            }

            switch (command)
            {
                case 0:
                    if (outputOffset + length > source.Length)
                    {
                        throw new DiscPatchException("A BPS source read exceeds the source image.");
                    }

                    source.Position = outputOffset;
                    CopyExactly(source, target, length, buffer);
                    break;
                case 1:
                    Require(patch, offset, checked((int)length), "BPS literal data");
                    target.Write(patch.Slice(offset, checked((int)length)));
                    offset += checked((int)length);
                    break;
                case 2:
                    sourceRelative += ReadBpsSigned(patch, ref offset);
                    if (sourceRelative < 0 || sourceRelative + length > source.Length)
                    {
                        throw new DiscPatchException("A BPS source copy exceeds the source image.");
                    }

                    source.Position = sourceRelative;
                    CopyExactly(source, target, length, buffer);
                    sourceRelative += length;
                    break;
                default:
                    targetRelative += ReadBpsSigned(patch, ref offset);
                    if (targetRelative < 0 || targetRelative >= outputOffset)
                    {
                        throw new DiscPatchException("A BPS target copy points outside the written data.");
                    }

                    for (long i = 0; i < length; i++)
                    {
                        target.Position = targetRelative + i;
                        var value = target.ReadByte();
                        if (value < 0)
                        {
                            throw new DiscPatchException("A BPS target copy could not read the target image.");
                        }

                        target.Position = outputOffset + i;
                        target.WriteByte((byte)value);
                    }

                    targetRelative += length;
                    break;
            }

            outputOffset += length;
        }

        if (offset + 12 != patch.Length)
        {
            throw new DiscPatchException("The BPS patch has an unexpected length after its actions.");
        }

        uint expectedSourceCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch.Slice(offset, 4));
        uint expectedTargetCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch.Slice(offset + 4, 4));
        uint expectedPatchTailCrc = BinaryPrimitives.ReadUInt32LittleEndian(patch.Slice(offset + 8, 4));
        if (expectedPatchTailCrc != expectedPatchCrc)
        {
            throw new DiscPatchException("The BPS patch CRC-32 appears twice with different values.");
        }

        source.Position = 0;
        uint sourceCrc = DiscPatchCrc32.Compute(source);
        if (sourceCrc != expectedSourceCrc)
        {
            throw new DiscPatchException(
                $"The source CRC-32 is 0x{sourceCrc:x8}, not the recorded 0x{expectedSourceCrc:x8}.");
        }

        target.Position = 0;
        uint targetCrc = DiscPatchCrc32.Compute(target);
        if (targetCrc != expectedTargetCrc)
        {
            throw new DiscPatchException(
                $"The patched CRC-32 is 0x{targetCrc:x8}, not the recorded 0x{expectedTargetCrc:x8}.");
        }

        return new DiscPatchResult(
            DiscPatchFormat.Bps,
            sourceSize,
            targetSize,
            sourceSha,
            string.Empty,
            sourceCrc,
            targetCrc,
            actualPatchCrc);
    }

    private static void CopyExactly(Stream source, Stream target, long length, byte[] buffer)
    {
        long remaining = length;
        while (remaining > 0)
        {
            int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read <= 0)
            {
                throw new DiscPatchException("A BPS action reached the end of the source image unexpectedly.");
            }

            target.Write(buffer, 0, read);
            remaining -= read;
        }
    }

    private static long ReadBpsNumber(ReadOnlySpan<byte> patch, ref int offset)
    {
        long value = 0;
        long shift = 1;
        while (true)
        {
            Require(patch, offset, 1, "BPS number");
            byte current = patch[offset++];
            try
            {
                value = checked(value + ((current & 0x7F) * shift));
                if ((current & 0x80) != 0)
                {
                    return value;
                }

                if (shift > (1L << 49))
                {
                    throw new DiscPatchException("The BPS patch contains an overlong number.");
                }

                shift <<= 7;
                value = checked(value + shift);
            }
            catch (OverflowException exception)
            {
                throw new DiscPatchException("The BPS patch contains an overlong number.", exception);
            }
        }
    }

    private static long ReadBpsSigned(ReadOnlySpan<byte> patch, ref int offset)
    {
        long encoded = ReadBpsNumber(patch, ref offset);
        return (encoded & 1) != 0 ? -(encoded >> 1) : encoded >> 1;
    }

    private static void Require(ReadOnlySpan<byte> patch, int offset, int count, string section)
    {
        if (offset < 0 || count < 0 || offset + count > patch.Length)
        {
            throw new DiscPatchException($"The patch is truncated while reading {section}.");
        }
    }

    private static string ComputeSha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? NormalizeExpectedHash(string? expected, string option)
    {
        if (string.IsNullOrWhiteSpace(expected))
        {
            return null;
        }

        var text = expected.Trim();
        if (text.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            text = text[7..].Trim();
        }

        if (text.Length != 64 || !IsHex(text))
        {
            throw new ArgumentException($"{option} must be a 64-character SHA-256 hex string.", option);
        }

        return text.ToLowerInvariant();
    }

    private static bool IsHex(string text)
    {
        foreach (var character in text)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}

/// <summary>IEEE 802.3 CRC-32 used by BPS patches.</summary>
internal static class DiscPatchCrc32
{
    private static readonly uint[] Table = CreateTable();

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    public static uint Compute(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        uint crc = 0xFFFFFFFF;
        var buffer = new byte[1024 * 1024];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                crc = Table[(crc ^ buffer[i]) & 0xFF] ^ (crc >> 8);
            }
        }

        return ~crc;
    }

    private static uint[] CreateTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[i] = value;
        }

        return table;
    }
}
