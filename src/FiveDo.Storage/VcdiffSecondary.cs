using System;
using System.Buffers.Binary;
using System.IO;
using SharpCompress.Common;
using SharpCompress.Compressors.Xz.Filters;

namespace FiveDo.Storage;

/// <summary>
/// Decodes xdelta3 secondary-compressed VCDIFF sections.
/// </summary>
internal static class VcdiffSecondary
{
    /// <summary>Decompresses a VCDIFF section when its compression bit is set.</summary>
    /// <param name="section">Section bytes as stored in the window.</param>
    /// <param name="compressed">Whether the section is secondary-compressed.</param>
    /// <param name="secondaryId">Secondary compressor identifier.</param>
    /// <returns>The decompressed section.</returns>
    /// <exception cref="DiscPatchException">Thrown when the section is malformed or unsupported.</exception>
    internal static byte[] Decompress(ReadOnlySpan<byte> section, bool compressed, byte secondaryId)
    {
        if (!compressed)
        {
            return section.ToArray();
        }

        if (secondaryId == 0)
        {
            throw new DiscPatchException(
                "The xdelta3 window marks a compressed section without a secondary compressor.");
        }

        var offset = 0;
        long declaredSize = Vcdiff.ReadVarint(section, ref offset);
        if (declaredSize <= 0 || declaredSize > Vcdiff.MaxSectionBytes)
        {
            throw new DiscPatchException(
                $"The xdelta3 secondary section declares an invalid size of {declaredSize} bytes.");
        }

        ReadOnlySpan<byte> payload = section[offset..];
        byte[] output = secondaryId switch
        {
            Vcdiff.SecondaryLzma => DecompressLzmaStream(payload, checked((int)declaredSize)),
            Vcdiff.SecondaryDjw => DjwDecoder.Decode(payload, checked((int)declaredSize)),
            Vcdiff.SecondaryFgk => throw new DiscPatchException(
                "FGK adaptive-Huffman xdelta3 patches are not supported. "
                + "Re-encode the patch with xdelta3 -S lzma or -S djw."),
            _ => throw new DiscPatchException(
                $"The xdelta3 patch uses unknown secondary compressor {secondaryId}."),
        };
        if (output.Length != declaredSize)
        {
            throw new DiscPatchException(
                $"The xdelta3 secondary section produced {output.Length} bytes, "
                + $"not the declared {declaredSize}.");
        }

        return output;
    }

    internal static byte[] DecompressLzmaStream(ReadOnlySpan<byte> payload, int size)
    {
        try
        {
            if (payload.Length < 13)
            {
                throw new DiscPatchException("The xdelta3 LZMA section is truncated.");
            }

            ReadOnlySpan<byte> magic = [0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00];
            if (!payload[..6].SequenceEqual(magic))
            {
                throw new DiscPatchException("The xdelta3 LZMA section is not an XZ stream.");
            }

            uint expectedStreamCrc = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(8, 4));
            uint actualStreamCrc = DiscPatchCrc32.Compute(payload.Slice(6, 2));
            if (expectedStreamCrc != actualStreamCrc)
            {
                throw new DiscPatchException("The xdelta3 LZMA stream header CRC-32 is invalid.");
            }

            int blockHeaderSize = (payload[12] + 1) * 4;
            if (blockHeaderSize < 8)
            {
                throw new DiscPatchException("The xdelta3 LZMA block header is invalid.");
            }

            int blockStart = 12;
            int blockEnd = checked(blockStart + blockHeaderSize);
            if (blockEnd > payload.Length)
            {
                throw new DiscPatchException("The xdelta3 LZMA block header is truncated.");
            }

            uint expectedBlockCrc = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(blockEnd - 4, 4));
            uint actualBlockCrc = DiscPatchCrc32.Compute(payload.Slice(blockStart, blockHeaderSize - 4));
            if (expectedBlockCrc != actualBlockCrc)
            {
                throw new DiscPatchException("The xdelta3 LZMA block header CRC-32 is invalid.");
            }

            var position = blockStart + 1;
            byte flags = payload[position++];
            int filterCount = (flags & 0x03) + 1;
            bool compressedSizePresent = (flags & 0x40) != 0;
            bool uncompressedSizePresent = (flags & 0x80) != 0;
            byte lzmaProperty = 0;
            var foundLzma2 = false;
            for (var filter = 0; filter < filterCount; filter++)
            {
                long filterId = ReadXzVariable(payload, ref position);
                long propertyLength = ReadXzVariable(payload, ref position);
                if (propertyLength < 0 || propertyLength > int.MaxValue
                    || position > blockEnd - 4 - propertyLength)
                {
                    throw new DiscPatchException("The xdelta3 LZMA filter properties are truncated.");
                }

                if (filterId == 0x21)
                {
                    if (propertyLength != 1)
                    {
                        throw new DiscPatchException("The xdelta3 LZMA2 filter has invalid properties.");
                    }

                    lzmaProperty = payload[position];
                    foundLzma2 = true;
                }

                position += checked((int)propertyLength);
            }

            long compressedSize = -1;
            if (compressedSizePresent)
            {
                compressedSize = ReadXzVariable(payload, ref position);
            }

            if (uncompressedSizePresent)
            {
                _ = ReadXzVariable(payload, ref position);
            }

            if (!foundLzma2)
            {
                throw new DiscPatchException("The xdelta3 LZMA section has no LZMA2 filter.");
            }

            if (position > blockEnd - 4)
            {
                throw new DiscPatchException("The xdelta3 LZMA block header is malformed.");
            }

            int dataStart = blockEnd;
            int dataLength = compressedSize >= 0
                ? checked((int)compressedSize)
                : payload.Length - dataStart;
            if (dataLength < 0 || dataStart > payload.Length - dataLength)
            {
                throw new DiscPatchException("The xdelta3 LZMA compressed data length is invalid.");
            }

            using var input = new MemoryStream(payload.Slice(dataStart, dataLength).ToArray(), writable: false);
            using var filterStream = new Lzma2Filter();
            filterStream.Init([lzmaProperty]);
            filterStream.SetBaseStream(input);
            var output = new byte[size];
            var total = 0;
            while (total < size)
            {
                int read = filterStream.Read(output, total, size - total);
                if (read <= 0)
                {
                    throw new DiscPatchException(
                        "The xdelta3 LZMA section ended before the declared output size.");
                }

                total += read;
            }

            return output;
        }
        catch (DiscPatchException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or InvalidFormatException
            or NotSupportedException
            or ArgumentException
            or IndexOutOfRangeException)
        {
            throw new DiscPatchException("The xdelta3 LZMA section is malformed.", exception);
        }
    }

    private static long ReadXzVariable(ReadOnlySpan<byte> data, ref int position)
    {
        long value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            if (position >= data.Length)
            {
                throw new DiscPatchException("The xdelta3 LZMA header is truncated.");
            }

            byte current = data[position++];
            value |= (long)(current & 0x7F) << shift;
            if ((current & 0x80) == 0)
            {
                return value;
            }
        }

        throw new DiscPatchException("The xdelta3 LZMA header contains an overlong integer.");
    }
}

/// <summary>
/// Decoder for xdelta3's DJW static-Huffman secondary compressor.
/// </summary>
/// <remarks>
/// This is a direct port of the reference decoder in xdelta3-djw.h. It is intentionally
/// self-contained because the format is an xdelta3 extension rather than an RFC 3284
/// requirement.
/// </remarks>
internal static class DjwDecoder
{
    private const int MaxCodeLength = 20;
    private const int TotalCodes = MaxCodeLength + 2;
    private const int BasicCodes = 5;
    private const int RunCodes = 2;
    private const int Extra12Offset = BasicCodes + RunCodes;
    private const int ExtraCodeBits = 4;
    private const int GroupBits = 3;
    private const int SectorSizeMultiplier = 5;
    private const int SectorSizeBits = 5;
    private const int MaxCodeLengthCodeLength = 15;
    private const int CodeLengthCodeLengthBits = 4;
    private const int MaxGroupSelectorCodeLength = 7;
    private const int GroupSelectorCodeLengthBits = 3;
    private const int AlphabetSize = 256;

    private static readonly byte[] InitialCodeLengthMtf =
    [
        0,
        4, 5, 6, 7, 8,
        9, 10, 3, 11, 2, 12, 13, 1, 14, 15, 16, 17, 18, 19, 20,
    ];

    /// <summary>Decompresses a DJW section to the declared output size.</summary>
    /// <param name="input">Compressed bytes after the VCDIFF size integer.</param>
    /// <param name="outputSize">Declared decompressed size.</param>
    /// <returns>The decompressed section.</returns>
    /// <exception cref="DiscPatchException">Thrown when the DJW stream is malformed.</exception>
    internal static byte[] Decode(ReadOnlySpan<byte> input, int outputSize)
    {
        if (outputSize <= 0)
        {
            throw new DiscPatchException("The xdelta3 DJW section has an empty output size.");
        }

        var reader = new BitReader(input.ToArray());
        int groups = reader.ReadBits(GroupBits) + 1;

        int sectorSize;
        if (groups > 1)
        {
            sectorSize = (reader.ReadBits(SectorSizeBits) + 1) * SectorSizeMultiplier;
        }
        else
        {
            sectorSize = outputSize;
        }

        int sectors = (outputSize + sectorSize - 1) / sectorSize;
        byte[] codeLengthCodeLengths = ReadCodeLengthCodeLengths(reader);
        var codeLengthDecoder = new HuffmanDecoder(
            codeLengthCodeLengths,
            TotalCodes,
            MaxCodeLengthCodeLength);
        var codeLengthMtf = new byte[MaxCodeLength + 1];
        Array.Copy(InitialCodeLengthMtf, codeLengthMtf, codeLengthMtf.Length);

        var codeLengths = new byte[groups * AlphabetSize];
        DecodeMtf1And2(
            reader,
            codeLengthDecoder,
            codeLengthMtf,
            codeLengths,
            codeLengths.Length,
            skipOffset: AlphabetSize);

        var groupDecoders = new HuffmanDecoder[groups];
        for (var group = 0; group < groups; group++)
        {
            var lengths = new byte[AlphabetSize];
            Array.Copy(codeLengths, group * AlphabetSize, lengths, 0, AlphabetSize);
            groupDecoders[group] = new HuffmanDecoder(lengths, AlphabetSize, MaxCodeLength);
        }

        byte[]? selectors = null;
        if (groups > 1)
        {
            var selectorCodeLengths = new byte[groups + 1];
            for (var i = 0; i < selectorCodeLengths.Length; i++)
            {
                selectorCodeLengths[i] = (byte)reader.ReadBits(GroupSelectorCodeLengthBits);
            }

            var selectorDecoder = new HuffmanDecoder(
                selectorCodeLengths,
                groups + 1,
                MaxGroupSelectorCodeLength);
            var selectorMtf = new byte[groups + 1];
            for (var i = 0; i < selectorMtf.Length; i++)
            {
                selectorMtf[i] = (byte)i;
            }

            selectors = new byte[sectors];
            DecodeMtf1And2(
                reader,
                selectorDecoder,
                selectorMtf,
                selectors,
                sectors,
                skipOffset: 0);
        }

        var output = new byte[outputSize];
        var outputPosition = 0;
        for (var sector = 0; sector < sectors; sector++)
        {
            int group = groups > 1 ? selectors![sector] : 0;
            if (group >= groups)
            {
                throw new DiscPatchException(
                    $"The xdelta3 DJW section selects group {group} of {groups}.");
            }

            HuffmanDecoder decoder = groupDecoders[group];
            int count = Math.Min(sectorSize, outputSize - outputPosition);
            for (var i = 0; i < count; i++)
            {
                output[outputPosition++] = (byte)decoder.DecodeSymbol(reader);
            }
        }

        if (outputPosition != outputSize)
        {
            throw new DiscPatchException(
                $"The xdelta3 DJW section produced {outputPosition} bytes, "
                + $"not the declared {outputSize}.");
        }

        return output;
    }

    private static byte[] ReadCodeLengthCodeLengths(BitReader reader)
    {
        var lengths = new byte[TotalCodes];
        int count = reader.ReadBits(ExtraCodeBits) + Extra12Offset;
        for (var i = 0; i < count; i++)
        {
            lengths[i] = (byte)reader.ReadBits(CodeLengthCodeLengthBits);
        }

        return lengths;
    }

    private static void DecodeMtf1And2(
        BitReader reader,
        HuffmanDecoder decoder,
        byte[] mtf,
        byte[] values,
        int count,
        int skipOffset)
    {
        var position = 0;
        var repeat = 0;
        var mtfValue = 0;
        var shift = 0;
        while (position < count)
        {
            if (skipOffset != 0
                && position >= skipOffset
                && values[position - skipOffset] == 0)
            {
                values[position++] = 0;
                continue;
            }

            if (repeat != 0)
            {
                values[position++] = mtf[0];
                repeat--;
                continue;
            }

            if (mtfValue != 0)
            {
                values[position++] = (byte)UpdateMtf(mtf, mtfValue);
                mtfValue = 0;
                continue;
            }

            int symbol = decoder.DecodeSymbol(reader);
            if (symbol <= 1)
            {
                repeat = (symbol + 1) << shift;
                mtfValue = 0;
                shift++;
            }
            else
            {
                mtfValue = symbol - 1;
                shift = 0;
            }
        }

        if (repeat != 0)
        {
            throw new DiscPatchException("The xdelta3 DJW section has an invalid repeat code.");
        }
    }

    private static int UpdateMtf(byte[] mtf, int index)
    {
        if (index >= mtf.Length)
        {
            throw new DiscPatchException("The xdelta3 DJW section has an invalid MTF index.");
        }

        byte symbol = mtf[index];
        for (var i = index; i > 0; i--)
        {
            mtf[i] = mtf[i - 1];
        }

        mtf[0] = symbol;
        return symbol;
    }

    private sealed class HuffmanDecoder
    {
        private readonly byte[] _inorder;
        private readonly int[] _base;
        private readonly int[] _limit;
        private readonly int _minimumLength;
        private readonly int _maximumLength;
        private readonly int _symbolCount;

        public HuffmanDecoder(byte[] codeLengths, int symbolCount, int maximumCodeLength)
        {
            _symbolCount = symbolCount;
            var counts = new int[maximumCodeLength + 1];
            var maximum = 0;
            for (var i = 0; i < symbolCount; i++)
            {
                int length = codeLengths[i];
                if (length > maximumCodeLength)
                {
                    throw new DiscPatchException(
                        $"The xdelta3 DJW code length {length} exceeds {maximumCodeLength}.");
                }

                counts[length]++;
                maximum = Math.Max(maximum, length);
            }

            var minimum = 1;
            while (minimum <= maximumCodeLength && counts[minimum] == 0)
            {
                minimum++;
            }

            if (minimum > maximum)
            {
                throw new DiscPatchException("The xdelta3 DJW code-length table is empty.");
            }

            _minimumLength = minimum;
            _maximumLength = maximum;
            _base = new int[maximumCodeLength + 1];
            _limit = new int[maximumCodeLength + 1];
            var temporaryBase = new int[maximumCodeLength + 1];
            _limit[minimum] = counts[minimum] - 1;
            for (var length = minimum + 1; length <= maximum; length++)
            {
                int lastLimit = (_limit[length - 1] + 1) << 1;
                temporaryBase[length] = temporaryBase[length - 1] + counts[length - 1];
                _limit[length] = lastLimit + counts[length] - 1;
                _base[length] = lastLimit - temporaryBase[length];
            }

            _inorder = new byte[symbolCount];
            for (var symbol = 0; symbol < symbolCount; symbol++)
            {
                int length = codeLengths[symbol];
                if (length != 0)
                {
                    _inorder[temporaryBase[length]++] = (byte)symbol;
                }
            }
        }

        public int DecodeSymbol(BitReader reader)
        {
            var code = 0;
            var bits = 0;
            while (true)
            {
                if (bits == _maximumLength)
                {
                    throw new DiscPatchException("The xdelta3 DJW Huffman code is invalid.");
                }

                bits++;
                code = (code << 1) | reader.ReadBit();
                if (bits >= _minimumLength && code <= _limit[bits])
                {
                    break;
                }
            }

            int offset = code - _base[bits];
            if (offset < 0 || offset >= _symbolCount)
            {
                throw new DiscPatchException("The xdelta3 DJW Huffman symbol is out of range.");
            }

            return _inorder[offset];
        }
    }

    private sealed class BitReader(byte[] data)
    {
        private readonly byte[] _data = data;
        private int _position;
        private int _currentByte;
        private int _mask = 0x100;

        public int ReadBit()
        {
            if (_mask == 0x100)
            {
                if (_position >= _data.Length)
                {
                    throw new DiscPatchException("The xdelta3 DJW section is truncated.");
                }

                _currentByte = _data[_position++];
                _mask = 1;
            }

            int bit = (_currentByte & _mask) != 0 ? 1 : 0;
            _mask <<= 1;
            return bit;
        }

        public int ReadBits(int count)
        {
            var value = 0;
            for (var i = 0; i < count; i++)
            {
                value = (value << 1) | ReadBit();
            }

            return value;
        }
    }
}
