using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FiveDo.Storage;

/// <summary>Metadata parsed from a VCDIFF/xdelta3 patch header.</summary>
/// <param name="SecondaryCompressorId">Secondary compressor identifier, or zero.</param>
/// <param name="SecondaryCompressor">Secondary compressor label.</param>
/// <param name="ApplicationHeader">Application header text, or <see langword="null"/>.</param>
/// <param name="SourceName">Source name parsed from the application header.</param>
/// <param name="TargetName">Target name parsed from the application header.</param>
/// <param name="SourceSha256">Source SHA-256 parsed from the application header.</param>
/// <param name="TargetSha256">Target SHA-256 parsed from the application header.</param>
/// <param name="WindowCount">Number of target windows.</param>
/// <param name="TargetBytes">Sum of the target-window lengths.</param>
/// <param name="MinimumSourceBytes">Largest source segment end offset.</param>
internal sealed record VcdiffInfo(
    byte SecondaryCompressorId,
    string SecondaryCompressor,
    string? ApplicationHeader,
    string? SourceName,
    string? TargetName,
    string? SourceSha256,
    string? TargetSha256,
    int WindowCount,
    long TargetBytes,
    long MinimumSourceBytes);

/// <summary>
/// Minimal VCDIFF (RFC 3284) decoder for xdelta3 patches.
/// </summary>
/// <remarks>
/// The decoder supports the default RFC 3284 instruction table, source and target copies,
/// LZMA and DJW secondary compression, per-window Adler-32 checks, and multiple windows.
/// Application-defined code tables and VCD_TARGET windows are rejected because xdelta3
/// itself does not emit them. FGK secondary compression is reported by <see cref="ParseInfo"/>
/// but rejected by <see cref="Apply"/>.
/// </remarks>
internal static class Vcdiff
{
    internal const long MaxImageBytes = 4L * 1024 * 1024 * 1024;
    internal const int MaxWindowBytes = 64 * 1024 * 1024;
    internal const int MaxSectionBytes = 64 * 1024 * 1024;
    internal const int MaxSecondaryBytes = 512 * 1024 * 1024;

    internal const byte SecondaryDjw = 1;
    internal const byte SecondaryLzma = 2;
    internal const byte SecondaryFgk = 16;

    private const byte HeaderSecondary = 1;
    private const byte HeaderCodeTable = 2;
    private const byte HeaderApplication = 4;
    private const byte WindowSource = 1;
    private const byte WindowTarget = 2;
    private const byte WindowAdler32 = 4;
    private const byte DeltaDataCompressed = 1;
    private const byte DeltaInstCompressed = 2;
    private const byte DeltaAddrCompressed = 4;

    internal const int Noop = 0;
    internal const int Add = 1;
    internal const int Run = 2;
    internal const int Copy = 3;

    private static readonly InstructionEntry[] InstructionTable = BuildInstructionTable();

    /// <summary>Parses the patch header and window headers without applying the patch.</summary>
    /// <param name="patch">Patch bytes.</param>
    /// <returns>Header and window metadata.</returns>
    /// <exception cref="DiscPatchException">Thrown when the VCDIFF stream is malformed or unsupported.</exception>
    internal static VcdiffInfo ParseInfo(ReadOnlySpan<byte> patch)
    {
        try
        {
            return ParseInfoCore(patch);
        }
        catch (Exception exception) when (exception is OverflowException or IndexOutOfRangeException)
        {
            throw new DiscPatchException(
                "The xdelta3 patch contains an invalid size, offset, or index.",
                exception);
        }
    }

    private static VcdiffInfo ParseInfoCore(ReadOnlySpan<byte> patch)
    {
        Header header = ReadHeader(patch);
        var offset = header.Offset;
        var windows = 0;
        long targetBytes = 0;
        long minimumSourceBytes = 0;
        while (offset < patch.Length)
        {
            WindowHeader window = ReadWindowHeader(patch, ref offset, header);
            windows++;
            targetBytes = checked(targetBytes + window.TargetLength);
            if (targetBytes > MaxImageBytes)
            {
                throw new DiscPatchException("The xdelta3 target image is larger than 4 GiB.");
            }

            if ((window.Indicator & WindowSource) != 0)
            {
                minimumSourceBytes = Math.Max(
                    minimumSourceBytes,
                    checked(window.CopyOffset + window.CopyLength));
            }
        }

        if (windows == 0)
        {
            throw new DiscPatchException("The xdelta3 patch contains no target windows.");
        }

        ParseApplicationHeader(
            header.ApplicationHeader,
            out var sourceName,
            out var targetName,
            out var sourceSha256,
            out var targetSha256);
        return new VcdiffInfo(
            header.SecondaryCompressorId,
            SecondaryName(header.SecondaryCompressorId),
            header.ApplicationHeader,
            sourceName,
            targetName,
            sourceSha256,
            targetSha256,
            windows,
            targetBytes,
            minimumSourceBytes);
    }

    /// <summary>Applies a VCDIFF/xdelta3 patch to a source stream.</summary>
    /// <param name="source">Seekable source image stream.</param>
    /// <param name="patch">Patch bytes.</param>
    /// <param name="target">Patched output stream.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="DiscPatchException">Thrown when the patch is malformed or mismatched.</exception>
    internal static long Apply(Stream source, ReadOnlySpan<byte> patch, Stream target)
    {
        try
        {
            return ApplyCore(source, patch, target);
        }
        catch (Exception exception) when (exception is OverflowException or IndexOutOfRangeException)
        {
            throw new DiscPatchException(
                "The xdelta3 patch contains an invalid size, offset, or index.",
                exception);
        }
    }

    private static long ApplyCore(Stream source, ReadOnlySpan<byte> patch, Stream target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        Header header = ReadHeader(patch);
        if (header.SecondaryCompressorId == SecondaryFgk)
        {
            throw new DiscPatchException(
                "FGK adaptive-Huffman xdelta3 patches are not supported. "
                + "Re-encode the patch with xdelta3 -S lzma or -S djw.");
        }

        long sourceLength = source.Length;
        List<WindowData> windows = ReadWindows(patch, header);
        byte[][] dataSections = DecompressSections(
            windows,
            header.SecondaryCompressorId,
            SectionKind.Data);
        byte[][] instSections = DecompressSections(
            windows,
            header.SecondaryCompressorId,
            SectionKind.Instructions);
        byte[][] addrSections = DecompressSections(
            windows,
            header.SecondaryCompressorId,
            SectionKind.Addresses);

        long total = 0;
        for (var index = 0; index < windows.Count; index++)
        {
            WindowData window = windows[index];
            WindowHeader info = window.Info;
            if ((info.Indicator & WindowTarget) != 0)
            {
                throw new DiscPatchException("VCD_TARGET xdelta3 windows are not supported.");
            }

            if ((info.Indicator & WindowSource) != 0)
            {
                if (info.CopyOffset > sourceLength
                    || info.CopyLength > sourceLength - info.CopyOffset)
                {
                    throw new DiscPatchException(
                        $"The xdelta3 patch needs source bytes {info.CopyOffset}.."
                        + $"{info.CopyOffset + info.CopyLength}, but the image has {sourceLength} bytes.");
                }
            }

            if (info.TargetLength > MaxWindowBytes)
            {
                throw new DiscPatchException(
                    $"The xdelta3 target window is {info.TargetLength} bytes; "
                    + $"the maximum is {MaxWindowBytes}.");
            }

            var decoded = new byte[checked((int)info.TargetLength)];
            var decoder = new WindowDecoder(
                source,
                sourceLength,
                info.CopyOffset,
                info.CopyLength,
                dataSections[index],
                instSections[index],
                addrSections[index],
                decoded);
            decoder.Decode();
            if ((info.Indicator & WindowAdler32) != 0)
            {
                uint actual = Adler32(decoded);
                if (actual != info.Checksum)
                {
                    throw new DiscPatchException(
                        $"The xdelta3 target window Adler-32 is 0x{actual:x8}, "
                        + $"not the recorded 0x{info.Checksum:x8}.");
                }
            }

            target.Write(decoded);
            total = checked(total + info.TargetLength);
            if (total > MaxImageBytes)
            {
                throw new DiscPatchException("The xdelta3 target image is larger than 4 GiB.");
            }
        }

        return total;
    }

    private static List<WindowData> ReadWindows(ReadOnlySpan<byte> patch, Header header)
    {
        var windows = new List<WindowData>();
        var offset = header.Offset;
        while (offset < patch.Length)
        {
            WindowHeader info = ReadWindowHeader(patch, ref offset, header);
            int dataStart = info.SectionsStart;
            int instStart = checked(dataStart + info.DataLength);
            int addrStart = checked(instStart + info.InstLength);
            int sectionsEnd = checked(addrStart + info.AddrLength);
            if (sectionsEnd != info.DeltaEnd)
            {
                throw new DiscPatchException("The xdelta3 window sections do not match its delta length.");
            }

            windows.Add(new WindowData(
                info,
                patch.Slice(dataStart, info.DataLength).ToArray(),
                patch.Slice(instStart, info.InstLength).ToArray(),
                patch.Slice(addrStart, info.AddrLength).ToArray()));
        }

        if (windows.Count == 0)
        {
            throw new DiscPatchException("The xdelta3 patch contains no target windows.");
        }

        return windows;
    }

    private static byte[][] DecompressSections(
        List<WindowData> windows,
        byte secondaryId,
        SectionKind kind)
    {
        var result = new byte[windows.Count][];
        if (secondaryId == 0)
        {
            for (var index = 0; index < windows.Count; index++)
            {
                result[index] = GetSection(windows[index], kind);
            }

            return result;
        }

        if (secondaryId == SecondaryDjw)
        {
            for (var index = 0; index < windows.Count; index++)
            {
                WindowData window = windows[index];
                result[index] = VcdiffSecondary.Decompress(
                    GetSection(window, kind),
                    IsCompressed(window.Info, kind),
                    secondaryId);
            }

            return result;
        }

        if (secondaryId != SecondaryLzma)
        {
            throw new DiscPatchException(
                $"The xdelta3 patch uses unsupported secondary compressor {secondaryId}.");
        }

        var compressedIndexes = new List<int>();
        var payloads = new List<byte[]>();
        var declaredSizes = new List<int>();
        long totalSize = 0;
        for (var index = 0; index < windows.Count; index++)
        {
            WindowData window = windows[index];
            byte[] section = GetSection(window, kind);
            if (!IsCompressed(window.Info, kind))
            {
                result[index] = section;
                continue;
            }

            var offset = 0;
            long declaredSize = ReadVarint(section, ref offset);
            if (declaredSize <= 0
                || declaredSize > MaxSectionBytes)
            {
                throw new DiscPatchException(
                    $"The xdelta3 LZMA section declares an invalid size of {declaredSize} bytes.");
            }

            totalSize = checked(totalSize + declaredSize);
            if (totalSize > MaxSecondaryBytes)
            {
                throw new DiscPatchException(
                    "The xdelta3 LZMA sections are larger than the supported limit.");
            }

            compressedIndexes.Add(index);
            payloads.Add(section[offset..]);
            declaredSizes.Add(checked((int)declaredSize));
        }

        if (compressedIndexes.Count == 0)
        {
            return result;
        }

        using var concatenated = new MemoryStream();
        foreach (byte[] payload in payloads)
        {
            concatenated.Write(payload);
        }

        byte[] decoded = VcdiffSecondary.DecompressLzmaStream(
            concatenated.ToArray(),
            checked((int)totalSize));
        var decodedOffset = 0;
        for (var index = 0; index < compressedIndexes.Count; index++)
        {
            int size = declaredSizes[index];
            result[compressedIndexes[index]] = decoded.AsSpan(decodedOffset, size).ToArray();
            decodedOffset += size;
        }

        return result;
    }

    private static byte[] GetSection(WindowData window, SectionKind kind)
    {
        return kind switch
        {
            SectionKind.Data => window.Data,
            SectionKind.Instructions => window.Instructions,
            _ => window.Addresses,
        };
    }

    private static bool IsCompressed(WindowHeader header, SectionKind kind)
    {
        byte bit = kind switch
        {
            SectionKind.Data => DeltaDataCompressed,
            SectionKind.Instructions => DeltaInstCompressed,
            _ => DeltaAddrCompressed,
        };
        return (header.DeltaIndicator & bit) != 0;
    }

    private enum SectionKind
    {
        Data,
        Instructions,
        Addresses,
    }

    private sealed record WindowData(
        WindowHeader Info,
        byte[] Data,
        byte[] Instructions,
        byte[] Addresses);

    /// <summary>Reads a VCDIFF integer.</summary>
    /// <param name="data">Source bytes.</param>
    /// <param name="offset">Current offset; advanced past the integer.</param>
    /// <returns>The decoded integer.</returns>
    internal static long ReadVarint(ReadOnlySpan<byte> data, ref int offset)
    {
        long value = 0;
        for (var count = 0; count < 10; count++)
        {
            Require(data, offset, 1, "VCDIFF integer");
            byte current = data[offset++];
            if (value > (long.MaxValue >> 7))
            {
                throw new DiscPatchException("The xdelta3 patch contains an overlong integer.");
            }

            value = (value << 7) | (uint)(current & 0x7F);
            if ((current & 0x80) == 0)
            {
                return value;
            }
        }

        throw new DiscPatchException("The xdelta3 patch contains an overlong integer.");
    }

    private static Header ReadHeader(ReadOnlySpan<byte> patch)
    {
        Require(patch, 0, 5, "VCDIFF header");
        if (patch[0] != 0xD6 || patch[1] != 0xC3 || patch[2] != 0xC4 || patch[3] != 0x00)
        {
            throw new DiscPatchException("The patch does not start with the xdelta3/VCDIFF magic bytes.");
        }

        var offset = 4;
        byte indicator = patch[offset++];
        if ((indicator & ~(HeaderSecondary | HeaderCodeTable | HeaderApplication)) != 0)
        {
            throw new DiscPatchException("The xdelta3 header has unknown indicator bits.");
        }

        byte secondary = 0;
        if ((indicator & HeaderSecondary) != 0)
        {
            Require(patch, offset, 1, "xdelta3 secondary compressor");
            secondary = patch[offset++];
            if (secondary is not (SecondaryDjw or SecondaryLzma or SecondaryFgk))
            {
                throw new DiscPatchException(
                    $"The xdelta3 patch uses unknown secondary compressor {secondary}.");
            }
        }

        if ((indicator & HeaderCodeTable) != 0)
        {
            throw new DiscPatchException(
                "xdelta3 patches with an application-defined code table are not supported.");
        }

        string? applicationHeader = null;
        if ((indicator & HeaderApplication) != 0)
        {
            long length = ReadVarint(patch, ref offset);
            if (length < 0 || length > patch.Length - offset)
            {
                throw new DiscPatchException("The xdelta3 application header length is invalid.");
            }

            applicationHeader = Encoding.UTF8
                .GetString(patch.Slice(offset, checked((int)length)))
                .TrimEnd('\0');
            offset += checked((int)length);
        }

        return new Header(secondary, applicationHeader, offset);
    }

    private static WindowHeader ReadWindowHeader(
        ReadOnlySpan<byte> patch,
        ref int offset,
        Header header)
    {
        Require(patch, offset, 1, "xdelta3 window indicator");
        byte indicator = patch[offset++];
        if ((indicator & ~(WindowSource | WindowTarget | WindowAdler32)) != 0)
        {
            throw new DiscPatchException("The xdelta3 window has unknown indicator bits.");
        }

        if ((indicator & (WindowSource | WindowTarget)) == (WindowSource | WindowTarget))
        {
            throw new DiscPatchException("The xdelta3 window sets both VCD_SOURCE and VCD_TARGET.");
        }

        long copyLength = 0;
        long copyOffset = 0;
        if ((indicator & (WindowSource | WindowTarget)) != 0)
        {
            copyLength = ReadVarint(patch, ref offset);
            copyOffset = ReadVarint(patch, ref offset);
        }

        long deltaLength = ReadVarint(patch, ref offset);
        int deltaStart = offset;
        long targetLength = ReadVarint(patch, ref offset);
        Require(patch, offset, 1, "xdelta3 delta indicator");
        byte deltaIndicator = patch[offset++];
        if ((deltaIndicator & ~(DeltaDataCompressed | DeltaInstCompressed | DeltaAddrCompressed)) != 0)
        {
            throw new DiscPatchException("The xdelta3 window has unknown delta indicator bits.");
        }

        if (deltaIndicator != 0 && header.SecondaryCompressorId == 0)
        {
            throw new DiscPatchException(
                "The xdelta3 window marks compressed sections but the header has no secondary compressor.");
        }

        long dataLength = ReadVarint(patch, ref offset);
        long instLength = ReadVarint(patch, ref offset);
        long addrLength = ReadVarint(patch, ref offset);
        if (dataLength > int.MaxValue || instLength > int.MaxValue || addrLength > int.MaxValue)
        {
            throw new DiscPatchException("The xdelta3 window section length is invalid.");
        }

        uint adler32 = 0;
        var hasAdler32 = (indicator & WindowAdler32) != 0;
        if (hasAdler32)
        {
            Require(patch, offset, 4, "xdelta3 Adler-32");
            adler32 = BinaryPrimitives.ReadUInt32BigEndian(patch.Slice(offset, 4));
            offset += 4;
        }

        if (targetLength > MaxWindowBytes)
        {
            throw new DiscPatchException(
                $"The xdelta3 target window is {targetLength} bytes; "
                + $"the maximum is {MaxWindowBytes}.");
        }

        long headerBytes = offset - deltaStart;
        long sectionsLength = checked(dataLength + instLength + addrLength);
        if (headerBytes + sectionsLength != deltaLength)
        {
            throw new DiscPatchException("The xdelta3 window sections do not match its delta length.");
        }

        int sectionsStart = offset;
        long deltaEnd = checked(deltaStart + deltaLength);
        if (deltaEnd > patch.Length)
        {
            throw new DiscPatchException("The xdelta3 window extends past the end of the patch.");
        }

        offset = checked((int)deltaEnd);
        return new WindowHeader(
            indicator,
            copyLength,
            copyOffset,
            deltaIndicator,
            targetLength,
            checked((int)dataLength),
            checked((int)instLength),
            checked((int)addrLength),
            sectionsStart,
            deltaEnd,
            adler32);
    }

    private static void ParseApplicationHeader(
        string? applicationHeader,
        out string? sourceName,
        out string? targetName,
        out string? sourceSha256,
        out string? targetSha256)
    {
        sourceName = null;
        targetName = null;
        sourceSha256 = null;
        targetSha256 = null;
        if (string.IsNullOrEmpty(applicationHeader))
        {
            return;
        }

        int separator = applicationHeader.IndexOf("//", StringComparison.Ordinal);
        if (separator < 0)
        {
            return;
        }

        ParseApplicationPart(
            applicationHeader[..separator],
            out targetName,
            out targetSha256);
        ParseApplicationPart(
            applicationHeader[(separator + 2)..],
            out sourceName,
            out sourceSha256);
    }

    private static void ParseApplicationPart(
        string part,
        out string? name,
        out string? sha256)
    {
        name = null;
        sha256 = null;
        part = part.TrimEnd('/');
        int hashIndex = part.LastIndexOf('#');
        if (hashIndex >= 0
            && part.Length - hashIndex - 1 == 64
            && IsHex(part.AsSpan(hashIndex + 1)))
        {
            sha256 = part[(hashIndex + 1)..].ToLowerInvariant();
            part = part[..hashIndex].TrimEnd('/');
        }

        if (part.Length > 0)
        {
            name = part;
        }
    }

    private static bool IsHex(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static string SecondaryName(byte id)
    {
        return id switch
        {
            0 => "none",
            SecondaryDjw => "djw",
            SecondaryLzma => "lzma",
            SecondaryFgk => "fgk",
            _ => $"unknown-{id}",
        };
    }

    internal static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint ModAdler = 65521;
        uint a = 1;
        uint b = 0;
        foreach (byte value in data)
        {
            a = (a + value) % ModAdler;
            b = (b + a) % ModAdler;
        }

        return (b << 16) | a;
    }

    internal static void Require(ReadOnlySpan<byte> data, int offset, int count, string section)
    {
        if (offset < 0 || count < 0 || offset > data.Length - count)
        {
            throw new DiscPatchException($"The xdelta3 patch is truncated while reading {section}.");
        }
    }

    private static InstructionEntry[] BuildInstructionTable()
    {
        var table = new InstructionEntry[256];
        var index = 0;
        table[index++] = new InstructionEntry(Run, 0, Noop, 0);
        table[index++] = new InstructionEntry(Add, 0, Noop, 0);
        for (var size = 1; size <= 17; size++)
        {
            table[index++] = new InstructionEntry(Add, size, Noop, 0);
        }

        for (var mode = 0; mode <= 8; mode++)
        {
            table[index++] = new InstructionEntry(Copy + mode, 0, Noop, 0);
            for (var size = 4; size <= 18; size++)
            {
                table[index++] = new InstructionEntry(Copy + mode, size, Noop, 0);
            }
        }

        for (var mode = 0; mode <= 8; mode++)
        {
            int maxCopySize = mode < 6 ? 6 : 4;
            for (var addSize = 1; addSize <= 4; addSize++)
            {
                for (var copySize = 4; copySize <= maxCopySize; copySize++)
                {
                    table[index++] = new InstructionEntry(
                        Add,
                        addSize,
                        Copy + mode,
                        copySize);
                }
            }
        }

        for (var mode = 0; mode <= 8; mode++)
        {
            table[index++] = new InstructionEntry(Copy + mode, 4, Add, 1);
        }

        if (index != 256)
        {
            throw new InvalidOperationException($"The VCDIFF instruction table has {index} entries.");
        }

        return table;
    }

    private sealed record InstructionEntry(
        int Type1,
        int Size1,
        int Type2,
        int Size2);

    private sealed record Header(
        byte SecondaryCompressorId,
        string? ApplicationHeader,
        int Offset);

    private sealed record WindowHeader(
        byte Indicator,
        long CopyLength,
        long CopyOffset,
        byte DeltaIndicator,
        long TargetLength,
        int DataLength,
        int InstLength,
        int AddrLength,
        int SectionsStart,
        long DeltaEnd,
        uint Checksum);

    private sealed class WindowDecoder(
        Stream source,
        long sourceLength,
        long copyOffset,
        long copyLength,
        byte[] data,
        byte[] inst,
        byte[] addr,
        byte[] target)
    {
        private readonly long[] _near = new long[4];
        private readonly long[] _same = new long[3 * 256];
        private int _nearNext;
        private int _dataPosition;
        private int _instPosition;
        private int _addrPosition;
        private int _targetPosition;

        public void Decode()
        {
            while (_instPosition < inst.Length)
            {
                int code = inst[_instPosition++];
                InstructionEntry entry = InstructionTable[code];
                Execute(entry.Type1, entry.Size1);
                Execute(entry.Type2, entry.Size2);
            }

            if (_targetPosition != target.Length)
            {
                throw new DiscPatchException(
                    $"The xdelta3 window produced {_targetPosition} bytes, "
                    + $"not the declared {target.Length}.");
            }

            if (_dataPosition != data.Length)
            {
                throw new DiscPatchException("The xdelta3 data section has unused bytes.");
            }

            if (_addrPosition != addr.Length)
            {
                throw new DiscPatchException("The xdelta3 address section has unused bytes.");
            }
        }

        private void Execute(int type, int size)
        {
            if (type == Noop)
            {
                return;
            }

            if (size == 0)
            {
                size = checked((int)ReadVarint(inst, ref _instPosition, "instruction size"));
            }

            if (size <= 0)
            {
                throw new DiscPatchException("The xdelta3 patch contains an empty instruction.");
            }

            if (_targetPosition > target.Length - size)
            {
                throw new DiscPatchException("An xdelta3 instruction overflows the target window.");
            }

            switch (type)
            {
                case Add:
                    if (_dataPosition > data.Length - size)
                    {
                        throw new DiscPatchException("The xdelta3 ADD data section is truncated.");
                    }

                    Array.Copy(data, _dataPosition, target, _targetPosition, size);
                    _dataPosition += size;
                    _targetPosition += size;
                    break;
                case Run:
                    if (_dataPosition >= data.Length)
                    {
                        throw new DiscPatchException("The xdelta3 RUN data section is truncated.");
                    }

                    Array.Fill(target, data[_dataPosition++], _targetPosition, size);
                    _targetPosition += size;
                    break;
                default:
                    CopyBlock(type - Vcdiff.Copy, size);
                    break;
            }
        }

        private void CopyBlock(int mode, int size)
        {
            long here = copyLength + _targetPosition;
            long address;
            if (mode < 2 + _near.Length)
            {
                long value = ReadVarint(addr, ref _addrPosition, "copy address");
                address = mode switch
                {
                    0 => value,
                    1 => here - value,
                    _ => _near[mode - 2] + value,
                };
            }
            else
            {
                int sameIndex = (mode - (2 + _near.Length)) * 256 + addr[_addrPosition++];
                address = _same[sameIndex];
            }

            if (address < 0 || address >= here)
            {
                throw new DiscPatchException("An xdelta3 COPY address points outside the available data.");
            }

            UpdateCache(address);
            if (address < copyLength)
            {
                long sourcePosition = copyOffset + address;
                if (sourcePosition < 0
                    || sourcePosition > sourceLength
                    || size > sourceLength - sourcePosition)
                {
                    throw new DiscPatchException("An xdelta3 COPY exceeds the source image.");
                }

                source.Position = sourcePosition;
                ReadExactly(source, target, _targetPosition, size);
            }
            else
            {
                long targetOffset = address - copyLength;
                if (targetOffset < 0 || targetOffset >= _targetPosition)
                {
                    throw new DiscPatchException(
                        "An xdelta3 target COPY points outside the written window.");
                }

                for (var i = 0; i < size; i++)
                {
                    target[_targetPosition + i] = target[targetOffset + i];
                }
            }

            _targetPosition += size;
        }

        private void UpdateCache(long address)
        {
            _near[_nearNext] = address;
            _nearNext = (_nearNext + 1) % _near.Length;
            _same[address % _same.Length] = address;
        }

        private static long ReadVarint(byte[] data, ref int offset, string section)
        {
            long value = 0;
            for (var count = 0; count < 10; count++)
            {
                if (offset < 0 || offset >= data.Length)
                {
                    throw new DiscPatchException(
                        $"The xdelta3 patch is truncated while reading {section}.");
                }

                byte current = data[offset++];
                if (value > (long.MaxValue >> 7))
                {
                    throw new DiscPatchException("The xdelta3 patch contains an overlong integer.");
                }

                value = (value << 7) | (uint)(current & 0x7F);
                if ((current & 0x80) == 0)
                {
                    return value;
                }
            }

            throw new DiscPatchException("The xdelta3 patch contains an overlong integer.");
        }

        private static void ReadExactly(Stream input, byte[] output, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = input.Read(output, offset + total, count - total);
                if (read <= 0)
                {
                    throw new DiscPatchException("The xdelta3 COPY reached the end of the source image.");
                }

                total += read;
            }
        }
    }
}
