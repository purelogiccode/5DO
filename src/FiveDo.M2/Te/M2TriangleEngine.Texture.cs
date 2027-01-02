using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace FiveDo.M2;

public sealed partial class M2TriangleEngine
{
    private void LoadTexture()
    {
        switch (_tm[TmTexLdCntl] & TxtLdCntlLdModeMask)
        {
            case TxtLdCntlLdModeTexLoad:
                if ((_tm[TmTexLdCntl] & TxtLdCntlCompressed) != 0)
                {
                    LoadCompressedTexture();
                }
                else
                {
                    LoadRegularTexture();
                }

                break;
            case TxtLdCntlLdModeMmdma:
                LoadTextureMmdma();
                break;
            case TxtLdCntlLdModePipLoad:
                LoadTexturePip();
                break;
        }
    }

    private void LoadCompressedTexture()
    {
        uint srcAddr = _tm[TmTexLdSrcBase];
        uint bitOffs = _tm[TmTexLdCntl] & TxtLdCntlSrcBitOffs;
        uint dstAddr = _tm[TmTexLdDstBase] << 3;
        int texels = unchecked((int)_tm[TmTexByteCnt]);
        uint dstType = _tm[TmTexExpType];
        uint dstBits = GetTramBitdepth();
        if (texels <= 0 || dstBits == 0 || dstBits > 32u)
        {
            return;
        }

        uint srcConst0 = _tm[TmTexSrcConst0];
        uint srcConst1 = _tm[TmTexSrcConst1];
        uint srcConst2 = _tm[TmTexSrcConst2];
        uint srcConst3 = _tm[TmTexSrcConst3];
        uint srcType01 = _tm[TmTexSrcType01];
        uint srcType23 = _tm[TmTexSrcType23];
        M2Memory ram = GetRam();
        var reader = new CompressedBitReader(
            ram.Data,
            (uint)(ram.Size - 1),
            GetRamOffsetFor(ram, srcAddr),
            (int)bitOffs);
        uint statTexelBytes = 0;

        while (texels > 0)
        {
            uint cntl = reader.ReadBits(8);
            uint type = (cntl >> 6) & 3u;
            uint cnst = type switch
            {
                0 => srcConst0,
                1 => srcConst1,
                2 => srcConst2,
                _ => srcConst3,
            };

            uint srcType = (type & 2u) != 0 ? srcType23 : srcType01;
            if ((type & 1u) != 0)
            {
                srcType >>= 16;
            }

            bool isTransparent = (srcType & TxtExpFormTransparent) != 0;
            bool isLiteral = (srcType & TxtExpFormLiteral) != 0;
            bool hasColor = (srcType & TxtExpFormColorOn) != 0;
            bool hasAlpha = (srcType & TxtExpFormAlphaOn) != 0;
            bool hasSsb = (srcType & TxtExpFormSsbOn) != 0;
            uint cnt = (cntl & (isTransparent ? 0x3Fu : 0x1Fu)) + 1u;
            bool isString = !isTransparent && (cntl & 0x20u) != 0;

            int srcCdepth = (int)(srcType & TxtExpFormCdepthMask);
            int srcAdepth = (int)((srcType & TxtExpFormAdepthMask) >> TxtExpFormAdepthShift);
            int srcColorBits = hasColor ? (isLiteral ? srcCdepth * 3 : srcCdepth) : 0;

            if (isTransparent)
            {
                uint value = ExpandCompressedTexel(srcType, cnst, true, 0, 0, 0, dstType);
                dstAddr = WriteTramConstantRun(dstAddr, value, cnt, dstBits);
            }
            else if (isString)
            {
                for (uint i = 0; i < cnt; i++)
                {
                    uint rawSsb = hasSsb ? reader.ReadBits(1) : 0u;
                    uint rawAlpha = hasAlpha ? reader.ReadBits(srcAdepth) : 0u;
                    uint rawColor = hasColor ? reader.ReadBits(srcColorBits) : 0u;
                    statTexelBytes += 4u;
                    uint value = ExpandCompressedTexel(srcType, cnst, false, rawColor, rawAlpha, rawSsb, dstType);
                    WriteTramRawBits(dstAddr, value, (int)dstBits);
                    dstAddr += dstBits;
                }
            }
            else
            {
                uint rawSsb = hasSsb ? reader.ReadBits(1) : 0u;
                uint rawAlpha = hasAlpha ? reader.ReadBits(srcAdepth) : 0u;
                uint rawColor = hasColor ? reader.ReadBits(srcColorBits) : 0u;
                statTexelBytes += 4u;
                uint value = ExpandCompressedTexel(srcType, cnst, false, rawColor, rawAlpha, rawSsb, dstType);
                dstAddr = WriteTramConstantRun(dstAddr, value, cnt, dstBits);
            }

            texels = unchecked(texels - (int)cnt);
        }

        _statTexelBytes = unchecked(_statTexelBytes + statTexelBytes);
    }

    private static uint ExpandCompressedTexel(
        uint srcType,
        uint cnst,
        bool isTransparent,
        uint rawColor,
        uint rawAlpha,
        uint rawSsb,
        uint dstType)
    {
        bool srcColorOn = (srcType & TxtExpFormColorOn) != 0;
        bool srcAlphaOn = (srcType & TxtExpFormAlphaOn) != 0;
        bool srcSsbOn = (srcType & TxtExpFormSsbOn) != 0;
        bool srcLiteral = (srcType & TxtExpFormLiteral) != 0;
        uint srcCdepth = srcType & TxtExpFormCdepthMask;
        uint srcAdepth = (srcType & TxtExpFormAdepthMask) >> TxtExpFormAdepthShift;

        bool dstColorOn = (dstType & TxtExpFormColorOn) != 0;
        bool dstAlphaOn = (dstType & TxtExpFormAlphaOn) != 0;
        bool dstSsbOn = (dstType & TxtExpFormSsbOn) != 0;
        bool dstLiteral = (dstType & TxtExpFormLiteral) != 0;
        uint dstCdepth = dstType & TxtExpFormCdepthMask;
        uint dstAdepth = (dstType & TxtExpFormAdepthMask) >> TxtExpFormAdepthShift;

        uint dstColor = 0;
        if (dstColorOn)
        {
            if (dstLiteral)
            {
                dstColor = !isTransparent && srcLiteral && srcColorOn
                    ? ExpandLiteralColor(rawColor, (int)srcCdepth, (int)dstCdepth)
                    : ExpandConstantLiteralColor(cnst, (int)dstCdepth);
            }
            else if (!isTransparent && !srcLiteral && srcColorOn)
            {
                dstColor = (rawColor + (cnst & 0xFFu)) & MaskLowBits(dstCdepth);
            }
            else
            {
                dstColor = (cnst & 0xFFu) & MaskLowBits(dstCdepth);
            }
        }

        uint dstAlpha = 0;
        if (dstAlphaOn)
        {
            if (!isTransparent && srcAlphaOn)
            {
                dstAlpha = ExpandBits(rawAlpha, (int)srcAdepth, (int)dstAdepth);
            }
            else
            {
                uint constantAlpha = (cnst >> 24) & 0x7Fu;
                if (dstAdepth == 4u)
                {
                    dstAlpha = constantAlpha >> 3;
                }
                else if (dstAdepth == 7u)
                {
                    dstAlpha = constantAlpha;
                }
                else
                {
                    dstAlpha = ExpandBits(constantAlpha, 7, (int)dstAdepth);
                }
            }

            dstAlpha &= MaskLowBits(dstAdepth);
        }

        uint dstSsb = 0;
        if (dstSsbOn)
        {
            dstSsb = !isTransparent && srcSsbOn ? (rawSsb & 1u) : ((cnst >> 31) & 1u);
        }

        uint colorBits = dstColorOn ? (dstLiteral ? dstCdepth * 3u : dstCdepth) : 0u;
        uint alphaBits = dstAlphaOn ? dstAdepth : 0u;
        return (dstColor & MaskLowBits(colorBits))
            | ((dstAlpha & MaskLowBits(dstAdepth)) << (int)colorBits)
            | ((dstSsb & 1u) << (int)(colorBits + alphaBits));
    }

    private static uint ExpandLiteralColor(uint value, int srcDepth, int dstDepth)
    {
        if (srcDepth <= 0 || dstDepth <= 0)
        {
            return 0;
        }

        uint srcMask = MaskLowBits((uint)srcDepth);
        uint result = 0;
        for (int i = 0; i < 3; i++)
        {
            uint component = (value >> (i * srcDepth)) & srcMask;
            result |= ExpandBits(component, srcDepth, dstDepth) << (i * dstDepth);
        }

        return result;
    }

    private static uint ExpandConstantLiteralColor(uint cnst, int dstDepth)
    {
        if (dstDepth <= 0)
        {
            return 0;
        }

        uint blue = cnst & 0xFFu;
        uint green = (cnst >> 8) & 0xFFu;
        uint red = (cnst >> 16) & 0xFFu;
        if (dstDepth != 8)
        {
            blue = ExpandBits(blue, 8, dstDepth);
            green = ExpandBits(green, 8, dstDepth);
            red = ExpandBits(red, 8, dstDepth);
        }

        uint mask = MaskLowBits((uint)dstDepth);
        return (blue & mask) | ((green & mask) << dstDepth) | ((red & mask) << (dstDepth * 2));
    }

    private static uint ExpandBits(uint value, int srcDepth, int dstDepth)
    {
        if (srcDepth <= 0 || dstDepth <= 0)
        {
            return 0;
        }

        value &= MaskLowBits((uint)srcDepth);
        if (dstDepth == srcDepth)
        {
            return value;
        }

        if (dstDepth < srcDepth)
        {
            return value >> (srcDepth - dstDepth);
        }

        uint result = 0;
        int filled = 0;
        while (filled < dstDepth)
        {
            if (filled + srcDepth <= dstDepth)
            {
                result = (result << srcDepth) | value;
                filled += srcDepth;
            }
            else
            {
                int take = dstDepth - filled;
                result = (result << take) | (value >> (srcDepth - take));
                filled += take;
            }
        }

        return result;
    }

    private static uint MaskLowBits(uint bitCount)
    {
        if (bitCount == 0)
        {
            return 0;
        }

        return bitCount >= 32u ? uint.MaxValue : (1u << (int)bitCount) - 1u;
    }

    private static readonly UInt128 Repeat6TexelPattern = CreateRepeat6TexelPattern();

    private static UInt128 CreateRepeat6TexelPattern()
    {
        UInt128 pattern = 0;
        for (int i = 0; i < 16; i++)
        {
            pattern |= (UInt128)1 << (6 * i);
        }

        return pattern;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private uint WriteTramConstantRun(uint dstAddr, uint value, uint count, uint dstBits)
    {
        if (dstBits == 8u)
        {
            while (count > 0 && (dstAddr & 31u) != 0)
            {
                WriteTramRawBits(dstAddr, value, 8);
                dstAddr += 8u;
                count--;
            }

            if (count >= 4)
            {
                uint component = value & 0xFFu;
                uint word = component | (component << 8) | (component << 16) | (component << 24);
                while (count >= 4)
                {
                    WriteTramRawWord(dstAddr, word);
                    dstAddr += 32u;
                    count -= 4;
                }
            }
        }
        else if (dstBits == 6u)
        {
            while (count > 0 && (dstAddr & 31u) != 0)
            {
                WriteTramRawBits(dstAddr, value, 6);
                dstAddr += 6u;
                count--;
            }

            if (count >= 16)
            {
                UInt128 pattern = (value & 0x3Fu) * Repeat6TexelPattern;
                uint word0 = (uint)(pattern >> 64);
                uint word1 = (uint)(pattern >> 32);
                uint word2 = (uint)pattern;
                while (count >= 16)
                {
                    WriteTramRawWord(dstAddr, word0);
                    WriteTramRawWord(dstAddr + 32u, word1);
                    WriteTramRawWord(dstAddr + 64u, word2);
                    dstAddr += 96u;
                    count -= 16;
                }
            }
        }

        while (count > 0)
        {
            WriteTramRawBits(dstAddr, value, (int)dstBits);
            dstAddr += dstBits;
            count--;
        }

        return dstAddr;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteTramRawWord(uint rawWordAddress, uint value)
    {
        uint wordIndex = rawWordAddress >> 5;
        uint byteOffset = (((wordIndex & (TramWords - 1)) ^ 1u) << 2);
        WriteTramWord(_tramData, byteOffset, value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteTramRawBits(uint rawBitAddress, uint value, int bitCount)
    {
        if (bitCount <= 0)
        {
            return;
        }

        byte[] tram = _tramData;
        uint wordIndex = rawBitAddress >> 5;
        uint bitOffset = rawBitAddress & 31u;
        if (bitOffset + (uint)bitCount <= 32u)
        {
            uint chunkMask = MaskLowBits((uint)bitCount);
            uint chunkValue = value & chunkMask;
            int shift = (int)(32u - bitOffset - (uint)bitCount);
            uint byteOffset = (((wordIndex & (TramWords - 1)) ^ 1u) << 2);
            uint rawWord = ReadTramWord(tram, byteOffset);
            uint mask = chunkMask << shift;
            rawWord = (rawWord & ~mask) | (chunkValue << shift);
            WriteTramWord(tram, byteOffset, rawWord);
            return;
        }

        int remaining = bitCount;
        while (remaining > 0)
        {
            int chunk = (int)Math.Min((uint)remaining, 32u - bitOffset);
            uint chunkMask = MaskLowBits((uint)chunk);
            uint chunkValue = (value >> (remaining - chunk)) & chunkMask;
            int shift = (int)(32u - bitOffset - (uint)chunk);
            uint byteOffset = (((wordIndex & (TramWords - 1)) ^ 1u) << 2);
            uint rawWord = ReadTramWord(tram, byteOffset);
            uint mask = chunkMask << shift;
            rawWord = (rawWord & ~mask) | (chunkValue << shift);
            WriteTramWord(tram, byteOffset, rawWord);
            remaining -= chunk;
            wordIndex++;
            bitOffset = 0;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadTramWord(byte[] tram, uint byteOffset)
    {
        return BitConverter.IsLittleEndian
            ? Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(tram), (nint)byteOffset))
            : BinaryPrimitives.ReadUInt32LittleEndian(tram.AsSpan((int)byteOffset, 4));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteTramWord(byte[] tram, uint byteOffset, uint value)
    {
        if (BitConverter.IsLittleEndian)
        {
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(tram), (nint)byteOffset), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tram.AsSpan((int)byteOffset, 4), value);
        }
    }

    private struct CompressedBitReader
    {
        private readonly byte[] _data;
        private readonly uint _ramMask;
        private uint _bytePos;
        private ulong _buffer;
        private int _bitCount;

        public CompressedBitReader(byte[] data, uint ramMask, uint ramOffset, int bitOffset)
        {
            _data = data;
            _ramMask = ramMask;
            _bytePos = ramOffset & ramMask;
            _buffer = 0;
            _bitCount = 0;
            int skip = bitOffset & 7;
            if (skip != 0)
            {
                ReadBits(skip);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ReadBits(int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            while (_bitCount < count)
            {
                _buffer = (_buffer << 8) | _data[_bytePos];
                _bytePos = (_bytePos + 1) & _ramMask;
                _bitCount += 8;
            }

            _bitCount -= count;
            ulong mask = count >= 32 ? 0xFFFF_FFFFul : (1ul << count) - 1ul;
            uint value = (uint)((_buffer >> _bitCount) & mask);
            _buffer = _bitCount == 0 ? 0ul : _buffer & ((1ul << _bitCount) - 1ul);
            return value;
        }
    }

    private void LoadRegularTexture()
    {
        uint srcAddr = _tm[TmTexLdSrcBase];
        uint srcBitOffs = _tm[TmTexLdCntl] & TxtLdCntlSrcBitOffs;
        uint dstBaseBits = unchecked(_tm[TmTexLdDstBase] * 8u);
        uint width = _tm[TmUvMax];
        uint dstRowBits = (width >> 16) & 0xFFFFu;
        uint srcRowBits = width & 0xFFFFu;
        uint rows = _tm[TmTexByteCnt] & 0x00FF_FFFFu;
        if (rows == 0 || dstRowBits == 0)
        {
            return;
        }

        M2Memory ram = GetRam();
        uint ramMask = (uint)(ram.Size - 1);
        ulong srcBaseBit = (((ulong)unchecked(srcAddr - M2Constants.MainRamBaseAddress) & ramMask) << 3) + srcBitOffs;
        for (uint row = 0; row < rows; row++)
        {
            ulong srcRowBit = srcBaseBit + ((ulong)row * srcRowBits);
            ulong dstRowBit = dstBaseBits + ((ulong)row * dstRowBits);
            CopyRamBitsToTram(ram, ramMask, srcRowBit, dstRowBit, dstRowBits);
        }

        uint tdepth = GetTramBitdepth();
        if (tdepth != 0)
        {
            uint texelsPerRow = unchecked((dstRowBits + tdepth - 1u) / tdepth);
            _statTexelBytes = unchecked(_statTexelBytes + (texelsPerRow * rows * 4u));
        }
    }

    private void CopyRamBitsToTram(M2Memory ram, uint ramMask, ulong srcBit, ulong dstBit, uint bitCount)
    {
        if (((srcBit | dstBit) & 7u) == 0)
        {
            uint srcByte = (uint)(srcBit >> 3);
            uint dstByte = (uint)(dstBit >> 3);
            uint byteCount = bitCount >> 3;
            for (uint i = 0; i < byteCount; i++)
            {
                byte value = ram.ReadByte((srcByte + i) & ramMask);
                WriteTramRawByte((dstByte + i) & (TramBytes - 1), value);
            }

            uint copiedBits = byteCount << 3;
            for (uint i = copiedBits; i < bitCount; i++)
            {
                byte value = ram.ReadByte((srcByte + byteCount) & ramMask);
                uint bit = ((uint)value >> (int)(7u - (i - copiedBits))) & 1u;
                WriteTramRawBit(dstBit + i, bit);
            }

            return;
        }

        for (uint i = 0; i < bitCount; i++)
        {
            ulong src = srcBit + i;
            byte value = ram.ReadByte((uint)(src >> 3) & ramMask);
            uint bit = ((uint)value >> (int)(7u - (uint)(src & 7ul))) & 1u;
            WriteTramRawBit(dstBit + i, bit);
        }
    }

    private void WriteTramRawBit(ulong rawBitAddress, uint value)
    {
        uint rawByteAddress = (uint)(rawBitAddress >> 3);
        byte current = ReadTramRawByte(rawByteAddress);
        byte mask = (byte)(1u << (int)(7u - (uint)(rawBitAddress & 7)));
        current = value != 0 ? (byte)(current | mask) : (byte)(current & ~mask);
        WriteTramRawByte(rawByteAddress, current);
    }

    private void LoadTextureMmdma()
    {
        uint srcAddr = _tm[TmTexLdSrcBase];
        uint dstAddr = _tm[TmTexLdDstBase];
        uint bytes = _tm[TmTexByteCnt];
        if ((_tm[TmTexCntl] & TxtCntlMmdmaTramOn) != 0)
        {
            if (bytes == 0)
            {
                return;
            }

            byte[] ram = GetRamData();
            byte[] tram = _tramData;
            uint ramMask = _ramMask;
            uint srcOffset = (srcAddr - M2Constants.MainRamBaseAddress) & ramMask;
            uint dstOffset = dstAddr & (TramBytes - 1);
            uint remaining = bytes;
            while (remaining > 0 && (dstOffset & 7u) != 0)
            {
                tram[dstOffset ^ 7u] = ram[srcOffset];
                srcOffset = (srcOffset + 1u) & ramMask;
                dstOffset = (dstOffset + 1u) & (TramBytes - 1);
                remaining--;
            }

            while (remaining >= 8 && ramMask - srcOffset >= 7u)
            {
                ulong value = Unsafe.ReadUnaligned<ulong>(
                    ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ram), (nint)srcOffset));
                Unsafe.WriteUnaligned(
                    ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(tram), (nint)dstOffset),
                    BinaryPrimitives.ReverseEndianness(value));
                srcOffset = (srcOffset + 8u) & ramMask;
                dstOffset = (dstOffset + 8u) & (TramBytes - 1);
                remaining -= 8;
            }

            while (remaining > 0)
            {
                tram[dstOffset ^ 7u] = ram[srcOffset];
                srcOffset = (srcOffset + 1u) & ramMask;
                dstOffset = (dstOffset + 1u) & (TramBytes - 1);
                remaining--;
            }

            _statTexelBytes += bytes;
        }
        else if ((_tm[TmTexCntl] & TxtCntlMmdmaPipOn) != 0)
        {
            bytes &= ~3u;
            if (bytes == 0)
            {
                return;
            }

            uint dstOffset = dstAddr & 0x3FF;
            if (BitConverter.IsLittleEndian && (dstOffset & 3u) == 0)
            {
                byte[] ram = GetRamData();
                uint ramMask = _ramMask;
                uint srcOffset = (srcAddr - M2Constants.MainRamBaseAddress) & ramMask;
                ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
                uint remaining = bytes;
                while (remaining > 0)
                {
                    uint data = ramMask - srcOffset >= 3u
                        ? ((uint)ram[srcOffset] << 24)
                            | ((uint)ram[srcOffset + 1] << 16)
                            | ((uint)ram[srcOffset + 2] << 8)
                            | ram[srcOffset + 3]
                        : ((uint)ram[srcOffset] << 24)
                            | ((uint)ram[(srcOffset + 1u) & ramMask] << 16)
                            | ((uint)ram[(srcOffset + 2u) & ramMask] << 8)
                            | ram[(srcOffset + 3u) & ramMask];
                    srcOffset = (srcOffset + 4u) & ramMask;
                    Unsafe.Add(ref pipRef, (int)(dstOffset >> 2)) = data;
                    dstOffset = (dstOffset + 4u) & 0x3FF;
                    remaining -= 4;
                }

                _statTexelBytes += bytes;
                return;
            }

            while (bytes > 0)
            {
                uint data = ReadBus32(srcAddr);
                WritePipRam32(dstAddr, data);
                dstAddr += 4;
                srcAddr += 4;
                bytes -= 4;
                _statTexelBytes += 4;
            }
        }
    }

    private void LoadTexturePip()
    {
        uint srcAddr = _tm[TmTexLdSrcBase];
        uint dstAddr = _tm[TmTexLdDstBase];
        uint bytes = _tm[TmTexByteCnt] & ~3u;
        while (bytes > 0)
        {
            uint data = ReadBus32(srcAddr);
            WritePipRam32(dstAddr, data);
            dstAddr += 4;
            srcAddr += 4;
            bytes -= 4;
            _statTexelBytes += 4;
        }
    }

    private void TexCoordGen(uint wrange, uint uw, uint vw, uint w, out uint uo, out uint vo)
    {
        if ((_es[EsCntl] & EsCntlPerspectiveOff) == 0)
        {
            uint winv = NrInvert(w, out uint wshift);
            int ushift = BitOperations.LeadingZeroCount(uw) - 9;
            int vshift = BitOperations.LeadingZeroCount(vw) - 9;
            ushift = ushift <= 0 ? 0 : (ushift >= 7 ? 7 : ushift);
            vshift = vshift <= 0 ? 0 : (vshift >= 7 ? 7 : vshift);
            uw <<= ushift;
            vw <<= vshift;
            uint uwshift = (uint)ushift;
            uint vwshift = (uint)vshift;

            uint normalizedUw = uw >> 7;
            uint normalizedVw = vw >> 7;
            ulong ur = (ulong)normalizedUw * winv;
            ulong vr = (ulong)normalizedVw * winv;
            if (uwshift > wshift)
            {
                ur >>= (int)(uwshift - wshift);
            }
            else
            {
                ur <<= (int)(wshift - uwshift);
            }

            if (vwshift > wshift)
            {
                vr >>= (int)(vwshift - wshift);
            }
            else
            {
                vr <<= (int)(wshift - vwshift);
            }

            uo = (uint)(ur >> 20);
            vo = (uint)(vr >> 20);
        }
        else
        {
            int shift = 7 + (10 - TextBits[wrange]);
            uo = uw >> shift;
            vo = vw >> shift;
        }

        uo >>= 2;
        vo >>= 2;
    }

    private static void TexCoordGenPerspective(
        uint uw,
        uint vw,
        uint winv,
        uint wshift,
        out uint uo,
        out uint vo)
    {
        int ushift = BitOperations.LeadingZeroCount(uw) - 9;
        int vshift = BitOperations.LeadingZeroCount(vw) - 9;
        ushift = ushift <= 0 ? 0 : (ushift >= 7 ? 7 : ushift);
        vshift = vshift <= 0 ? 0 : (vshift >= 7 ? 7 : vshift);
        uw <<= ushift;
        vw <<= vshift;
        uint uwshift = (uint)ushift;
        uint vwshift = (uint)vshift;

        uint normalizedUw = uw >> 7;
        uint normalizedVw = vw >> 7;
        ulong ur = (ulong)normalizedUw * winv;
        ulong vr = (ulong)normalizedVw * winv;
        if (uwshift > wshift)
        {
            ur >>= (int)(uwshift - wshift);
        }
        else
        {
            ur <<= (int)(wshift - uwshift);
        }

        if (vwshift > wshift)
        {
            vr >>= (int)(vwshift - wshift);
        }
        else
        {
            vr <<= (int)(wshift - vwshift);
        }

        uo = (uint)(ur >> 20) >> 2;
        vo = (uint)(vr >> 20) >> 2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint NrInvert(uint num, out uint shiftAmount)
    {
        if (num == 0)
        {
            shiftAmount = 0;
            return 0;
        }

        int shift = Math.Max(0, BitOperations.LeadingZeroCount(num) - 8);
        shiftAmount = (uint)shift;
        uint shfnum = num << shift;
        uint original = shfnum >> 8;
        uint firstGuess = NrRom[(shfnum >> 16) & 0x7Fu] + 128u;
        uint m = firstGuess * original;
        m = (1u << 24) - m;
        m >>= 3;
        m = firstGuess * m;
        m >>= 8;
        return m;
    }

    private uint GetTramBitdepth()
    {
        uint texType = _tm[TmTexExpType];
        uint bitdepth = 0;
        if ((texType & TxtExpFormColorOn) != 0)
        {
            uint cDepth = (texType & TxtExpFormCdepthMask) >> TxtExpFormCdepthShift;
            bitdepth += (texType & TxtExpFormLiteral) != 0 ? cDepth * 3u : cDepth;
        }

        if ((texType & TxtExpFormAlphaOn) != 0)
        {
            bitdepth += (texType & TxtExpFormAdepthMask) >> TxtExpFormAdepthShift;
        }

        if ((texType & TxtExpFormSsbOn) != 0)
        {
            bitdepth++;
        }

        return bitdepth;
    }

    private readonly struct TextureBlendPipeline
    {
        public byte Mode { get; init; }
        public uint CASel { get; init; }
        public uint CBSel { get; init; }
        public uint CTSel { get; init; }
        public uint COSel { get; init; }
        public uint AASel { get; init; }
        public uint ABSel { get; init; }
        public uint AOSel { get; init; }
        public bool BlendOpLerp { get; init; }
        public uint SrcConst2 { get; init; }
        public uint SrcConst3 { get; init; }
    }

    private TextureBlendPipeline CreateTextureBlendPipeline()
    {
        uint texTabCntl = _tm[TmTexTabCntl];
        uint caSel = (texTabCntl & TxtTabCntlCAselMask) >> TxtTabCntlCAselShift;
        uint cbSel = (texTabCntl & TxtTabCntlCBselMask) >> TxtTabCntlCBselShift;
        uint ctSel = (texTabCntl & TxtTabCntlCTselMask) >> TxtTabCntlCTselShift;
        uint coSel = (texTabCntl & TxtTabCntlCOselMask) >> TxtTabCntlCOselShift;
        uint aaSel = (texTabCntl & TxtTabCntlAAselMask) >> TxtTabCntlAAselShift;
        uint abSel = (texTabCntl & TxtTabCntlABselMask) >> TxtTabCntlABselShift;
        uint aoSel = (texTabCntl & TxtTabCntlAOselMask) >> TxtTabCntlAOselShift;
        bool lerp = ((texTabCntl & TxtTabCntlBlendOpMask) >> TxtTabCntlBlendOpShift) == TxtTabCntlBlendOpLerp;
        byte mode = 0;
        if (coSel == TxtTabCntlCOSelCt && aoSel == TxtTabCntlAOSelAt)
        {
            mode = 1;
        }
        else if (coSel == TxtTabCntlCOSelCt && aoSel == TxtTabCntlAOSelAiter)
        {
            mode = 9;
        }
        else if (!lerp
            && coSel == TxtTabCntlCOSelCt
            && aoSel == TxtTabCntlAOSelBlend
            && aaSel == TxtTabCntlAAbselAt
            && abSel == TxtTabCntlAAbselAiter)
        {
            mode = 6;
        }
        else if (coSel == TxtTabCntlCOSelCiter && aoSel == TxtTabCntlAOSelAiter)
        {
            mode = 2;
        }
        else if (caSel == TxtTabCntlAbtselCiter
            && cbSel == TxtTabCntlAbtselCt
            && coSel == TxtTabCntlCOSelBlend
            && !lerp
            && aoSel == TxtTabCntlAOSelAt)
        {
            mode = 3;
        }
        else if (caSel == TxtTabCntlAbtselCiter
            && cbSel == TxtTabCntlAbtselCt
            && coSel == TxtTabCntlCOSelBlend
            && !lerp
            && aoSel == TxtTabCntlAOSelAiter)
        {
            mode = 7;
        }
        else if (!lerp
            && coSel == TxtTabCntlCOSelBlend
            && aoSel == TxtTabCntlAOSelBlend
            && ((caSel == TxtTabCntlAbtselCt && cbSel == TxtTabCntlAbtselCiter)
                || (caSel == TxtTabCntlAbtselCiter && cbSel == TxtTabCntlAbtselCt)))
        {
            if (aaSel == 3
                && abSel == TxtTabCntlAAbselAt)
            {
                mode = 4;
            }
            else if (aaSel == TxtTabCntlAAbselAt
                && abSel == TxtTabCntlAAbselAiter)
            {
                mode = 5;
            }
        }

        return new TextureBlendPipeline
        {
            Mode = mode,
            CASel = caSel,
            CBSel = cbSel,
            CTSel = ctSel,
            COSel = coSel,
            AASel = aaSel,
            ABSel = abSel,
            AOSel = aoSel,
            BlendOpLerp = lerp,
            SrcConst2 = _tm[TmTexSrcConst2],
            SrcConst3 = _tm[TmTexSrcConst3],
        };
    }

    private readonly struct TextureSampler
    {
        public bool Enabled { get; init; }
        public uint Filter { get; init; }
        public uint Depth { get; init; }
        public uint DepthMask { get; init; }
        public uint UMask { get; init; }
        public uint VMask { get; init; }
        public uint UMax { get; init; }
        public uint VMax { get; init; }
        public uint LodShift { get; init; }
        public uint VStep { get; init; }
        public uint BaseAddressBits { get; init; }
        public bool Literal { get; init; }
        public bool ColorOn { get; init; }
        public bool AlphaOn { get; init; }
        public bool SsbOn { get; init; }
        public bool IndexMode { get; init; }
        public bool SimpleIndexPip { get; init; }
        public bool FullRange { get; init; }
        public bool AlphaDepth4 { get; init; }
        public uint CDepth { get; init; }
        public uint ADepth { get; init; }
        public uint CMask { get; init; }
        public uint AMask { get; init; }
        public uint PipIndexOffset { get; init; }
        public uint ColorSel { get; init; }
        public uint AlphaSel { get; init; }
        public uint SsbSel { get; init; }
        public uint SrcConst0 { get; init; }
        public uint SrcConst1 { get; init; }
    }

    private TextureSampler CreateTextureSampler(bool textureEnabled)
    {
        uint texType = _tm[TmTexExpType];
        uint cDepth = (texType & TxtExpFormCdepthMask) >> TxtExpFormCdepthShift;
        uint aDepth = (texType & TxtExpFormAdepthMask) >> TxtExpFormAdepthShift;
        bool literal = (texType & TxtExpFormLiteral) != 0;
        bool colorOn = (texType & TxtExpFormColorOn) != 0;
        bool indexOn = (texType & TxtExpFormIndexOn) != 0;
        bool alphaOn = (texType & TxtExpFormAlphaOn) != 0;
        bool ssbOn = (texType & TxtExpFormSsbOn) != 0;
        uint bitdepth = 0;
        if (colorOn)
        {
            bitdepth += literal ? cDepth * 3u : cDepth;
        }

        if (alphaOn)
        {
            bitdepth += aDepth;
        }

        if (ssbOn)
        {
            bitdepth++;
        }

        uint uvMask = _tm[TmUvMask];
        uint uMask = (uvMask & TxtUvMaskUMaskMask) >> TxtUvMaskUMaskShift;
        uint vMask = uvMask & TxtUvMaskVMaskMask;
        uint uvMax = _tm[TmUvMax];
        uint pipCntl = _tm[TmTexPipCntl];
        uint colorSel = (pipCntl & TxtPipCntlColorSelMask) >> TxtPipCntlColorSelShift;
        uint alphaSel = (pipCntl & TxtPipCntlAlphaSelMask) >> TxtPipCntlAlphaSelShift;
        uint ssbSel = (pipCntl & TxtPipCntlSsbSelMask) >> TxtPipCntlSsbSelShift;
        bool simpleIndexPip = indexOn
            && !literal
            && !alphaOn
            && !ssbOn
            && colorSel == TxtPipCntlSelPip
            && alphaSel == TxtPipCntlSelPip
            && ssbSel == TxtPipCntlSelPip;
        uint uMax = ((uvMax & TxtUvMaxUMaxMask) >> TxtUvMaxUMaxShift) & uMask;
        uint uMaxPlusOne = uMax + 1u;
        uint lodShift = _tm[TmTexAddrCntl] & TxtAddrCntlLodMaxMask & 3u;
        uint baseAddr = _tm[TmTexLodBase0];
        return new TextureSampler
        {
            Enabled = textureEnabled,
            Filter = textureEnabled
                ? (_tm[TmTexAddrCntl] >> TxtAddrCntlR12FilterSelShift) & TxtAddrCntlFilterSelMask
                : 0u,
            Depth = bitdepth,
            DepthMask = (uint)MaskBits(bitdepth),
            UMask = uMask,
            VMask = vMask,
            UMax = uMax,
            VMax = (uvMax & TxtUvMaxVMaxMask) & vMask,
            LodShift = lodShift,
            VStep = unchecked(uMaxPlusOne << (int)lodShift),
            BaseAddressBits = unchecked(baseAddr << 3),
            Literal = literal,
            ColorOn = colorOn,
            AlphaOn = alphaOn,
            SsbOn = ssbOn,
            IndexMode = indexOn && !literal,
            SimpleIndexPip = simpleIndexPip,
            FullRange = uMax == uMask && ((uvMax & TxtUvMaxVMaxMask) & vMask) == vMask,
            AlphaDepth4 = aDepth == 4,
            CDepth = cDepth,
            ADepth = aDepth,
            CMask = (1u << (int)cDepth) - 1u,
            AMask = (1u << (int)aDepth) - 1u,
            PipIndexOffset = pipCntl & TxtPipCntlIndexOffset,
            ColorSel = colorSel,
            AlphaSel = alphaSel,
            SsbSel = ssbSel,
            SrcConst0 = _tm[TmTexSrcConst0],
            SrcConst1 = _tm[TmTexSrcConst1],
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void GetTextureColor(
        uint u,
        uint v,
        in TextureSampler sampler,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint s)
    {
        if (sampler.SimpleIndexPip)
        {
            uint filter = sampler.Filter;
            if (filter <= TxtAddrCntlFilterSelLinear)
            {
                _statTexelReads++;
                GetTextureColorPointSimplePip(u, v, in sampler, out r, out g, out b, out a, out s);
                return;
            }

            if (filter <= TxtAddrCntlFilterSelQuasiTri)
            {
                _statTexelReads += 4u;
                GetTextureColorBilinearSimplePip(u, v, in sampler, out r, out g, out b, out a, out s);
                return;
            }
        }

        r = 0;
        g = 0;
        b = 0;
        a = 0;
        s = 0;
        switch (sampler.Filter)
        {
            case TxtAddrCntlFilterSelPoint:
            case TxtAddrCntlFilterSelLinear:
                AddrCalc(u, v, in sampler, out uint texaddr, out uint texbit);
                GetTexel(texaddr, texbit, in sampler, out r, out g, out b, out a, out s);
                break;
            case TxtAddrCntlFilterSelBilinear:
            case TxtAddrCntlFilterSelQuasiTri:
                {
                    uint uRaw = u >> 4;
                    uint vRaw = v >> 4;
                    uint u0 = uRaw & sampler.UMask;
                    if (u0 > sampler.UMax)
                    {
                        u0 = sampler.UMax;
                    }

                    uint u1 = (uRaw + 1u) & sampler.UMask;
                    if (u1 > sampler.UMax)
                    {
                        u1 = sampler.UMax;
                    }

                    uint v0 = vRaw & sampler.VMask;
                    if (v0 > sampler.VMax)
                    {
                        v0 = sampler.VMax;
                    }

                    uint v1 = (vRaw + 1u) & sampler.VMask;
                    if (v1 > sampler.VMax)
                    {
                        v1 = sampler.VMax;
                    }

                    uint row0 = unchecked(v0 * sampler.VStep);
                    uint row1 = unchecked(v1 * sampler.VStep);
                    AddrFromRow(row0, u0, in sampler, out texaddr, out texbit);
                    GetTexel(texaddr, texbit, in sampler, out uint r0, out uint g0, out uint b0, out uint a0, out uint s0);
                    AddrFromRow(row0, u1, in sampler, out texaddr, out texbit);
                    GetTexel(texaddr, texbit, in sampler, out uint r1, out uint g1, out uint b1, out uint a1, out uint s1);
                    AddrFromRow(row1, u0, in sampler, out texaddr, out texbit);
                    GetTexel(texaddr, texbit, in sampler, out uint r2, out uint g2, out uint b2, out uint a2, out uint s2);
                    AddrFromRow(row1, u1, in sampler, out texaddr, out texbit);
                    GetTexel(texaddr, texbit, in sampler, out uint r3, out uint g3, out uint b3, out uint a3, out uint s3);

                    uint ufrac = u & 0xFu;
                    uint vfrac = v & 0xFu;
                    uint omUfrac = 0x10u - ufrac;
                    uint omVfrac = 0x10u - vfrac;
                    uint rgTop = (r0 | (g0 << 16)) * omUfrac + (r1 | (g1 << 16)) * ufrac;
                    uint rgBottom = (r2 | (g2 << 16)) * omUfrac + (r3 | (g3 << 16)) * ufrac;
                    uint rgSum = rgTop * omVfrac + rgBottom * vfrac;
                    r = (rgSum >> 8) & 0xFFu;
                    g = rgSum >> 24;
                    uint baTop = (b0 | (a0 << 16)) * omUfrac + (b1 | (a1 << 16)) * ufrac;
                    uint baBottom = (b2 | (a2 << 16)) * omUfrac + (b3 | (a3 << 16)) * ufrac;
                    uint baSum = baTop * omVfrac + baBottom * vfrac;
                    b = (baSum >> 8) & 0xFFu;
                    a = baSum >> 24;
                    uint sw = (s0 * omUfrac + s1 * ufrac) * omVfrac
                        + (s2 * omUfrac + s3 * ufrac) * vfrac;
                    s = sw >= 5u ? 1u : 0u;
                    break;
                }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void GetTextureColorBilinearSimplePip(
        uint u,
        uint v,
        in TextureSampler sampler,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint s)
    {
        uint uRaw = u >> 4;
        uint vRaw = v >> 4;
        uint u0 = uRaw & sampler.UMask;
        uint u1 = (uRaw + 1u) & sampler.UMask;
        uint v0 = vRaw & sampler.VMask;
        uint v1 = (vRaw + 1u) & sampler.VMask;
        if (!sampler.FullRange)
        {
            uint uMax = sampler.UMax;
            if (u0 > uMax)
            {
                u0 = uMax;
            }

            if (u1 > uMax)
            {
                u1 = uMax;
            }

            uint vMax = sampler.VMax;
            if (v0 > vMax)
            {
                v0 = vMax;
            }

            if (v1 > vMax)
            {
                v1 = vMax;
            }
        }

        uint row0 = unchecked(v0 * sampler.VStep);
        uint row1 = unchecked(v1 * sampler.VStep);
        int lodShift = (int)sampler.LodShift;
        uint depth = sampler.Depth;
        uint depthMask = sampler.DepthMask;
        uint baseAddressBits = sampler.BaseAddressBits;
        uint pipOffset = sampler.PipIndexOffset;
        uint cMask = sampler.CMask;
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        FetchFourSimplePipValues(
            ref tramRef,
            ref pipRef,
            unchecked(baseAddressBits + (((unchecked(row0 + u0)) >> lodShift) * depth)),
            unchecked(baseAddressBits + (((unchecked(row0 + u1)) >> lodShift) * depth)),
            unchecked(baseAddressBits + (((unchecked(row1 + u0)) >> lodShift) * depth)),
            unchecked(baseAddressBits + (((unchecked(row1 + u1)) >> lodShift) * depth)),
            depth,
            depthMask,
            pipOffset,
            cMask,
            out uint p0,
            out uint p1,
            out uint p2,
            out uint p3);
        uint rg0 = ((p0 & 0xFF00u) << 8) | ((p0 >> 16) & 0xFFu);
        uint ba0 = (p0 & 0xFFu) | ((p0 & 0x7F00_0000u) >> 7) | ((p0 >> 14) & 0x1_0000u);
        uint rg1 = ((p1 & 0xFF00u) << 8) | ((p1 >> 16) & 0xFFu);
        uint ba1 = (p1 & 0xFFu) | ((p1 & 0x7F00_0000u) >> 7) | ((p1 >> 14) & 0x1_0000u);
        uint rg2 = ((p2 & 0xFF00u) << 8) | ((p2 >> 16) & 0xFFu);
        uint ba2 = (p2 & 0xFFu) | ((p2 & 0x7F00_0000u) >> 7) | ((p2 >> 14) & 0x1_0000u);
        uint rg3 = ((p3 & 0xFF00u) << 8) | ((p3 >> 16) & 0xFFu);
        uint ba3 = (p3 & 0xFFu) | ((p3 & 0x7F00_0000u) >> 7) | ((p3 >> 14) & 0x1_0000u);

        uint ufrac = u & 0xFu;
        uint vfrac = v & 0xFu;
        uint omUfrac = 0x10u - ufrac;
        uint omVfrac = 0x10u - vfrac;
        uint rgTop = rg0 * omUfrac + rg1 * ufrac;
        uint rgBottom = rg2 * omUfrac + rg3 * ufrac;
        uint rgSum = rgTop * omVfrac + rgBottom * vfrac;
        r = (rgSum >> 8) & 0xFFu;
        g = rgSum >> 24;
        uint baTop = ba0 * omUfrac + ba1 * ufrac;
        uint baBottom = ba2 * omUfrac + ba3 * ufrac;
        uint baSum = baTop * omVfrac + baBottom * vfrac;
        b = (baSum >> 8) & 0xFFu;
        a = baSum >> 24;
        uint ssMask = (p0 >> 31)
            | ((p1 >> 30) & 2u)
            | ((p2 >> 29) & 4u)
            | ((p3 >> 28) & 8u);
        s = BilinearSsbTable[(ufrac << 8) | (vfrac << 4) | ssMask];
    }

    private static readonly byte[] BilinearSsbTable = CreateBilinearSsbTable();

    private static byte[] CreateBilinearSsbTable()
    {
        var table = new byte[16 * 16 * 16];
        for (int u = 0; u < 16; u++)
        {
            for (int v = 0; v < 16; v++)
            {
                int omU = 16 - u;
                int omV = 16 - v;
                for (int mask = 0; mask < 16; mask++)
                {
                    int sw = 0;
                    if ((mask & 1) != 0)
                    {
                        sw += omU * omV;
                    }

                    if ((mask & 2) != 0)
                    {
                        sw += u * omV;
                    }

                    if ((mask & 4) != 0)
                    {
                        sw += omU * v;
                    }

                    if ((mask & 8) != 0)
                    {
                        sw += u * v;
                    }

                    table[(u << 8) | (v << 4) | mask] = (byte)(sw >= 5 ? 1 : 0);
                }
            }
        }

        return table;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddrCalc(uint u, uint v, in TextureSampler sampler, out uint texAddr, out uint texBit)
    {
        uint u0 = (u >> 4) & sampler.UMask;
        uint v0 = (v >> 4) & sampler.VMask;
        uint uMax = sampler.UMax;
        uint vMax = sampler.VMax;
        if (u0 > uMax)
        {
            u0 = uMax;
        }

        if (v0 > vMax)
        {
            v0 = vMax;
        }

        AddrFromClamped(u0, v0, in sampler, out texAddr, out texBit);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddrFromClamped(uint u0, uint v0, in TextureSampler sampler, out uint texAddr, out uint texBit)
    {
        uint vOffset = unchecked(v0 * sampler.VStep);
        AddrFromRow(vOffset, u0, in sampler, out texAddr, out texBit);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint FetchPipAt(ref uint pipRef, uint texel, uint pipOffset, uint cMask)
    {
        return Unsafe.Add(ref pipRef, (int)unchecked((pipOffset + (texel & cMask)) & 0xFFu));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadSixBitTexel(ref byte tramRef, uint adsum)
    {
        uint byteAddr = (adsum >> 3) & (TramBytes - 1);
        uint b0 = Unsafe.Add(ref tramRef, (nint)(byteAddr ^ 7u));
        uint b1 = Unsafe.Add(ref tramRef, (nint)(((byteAddr + 1u) & (TramBytes - 1)) ^ 7u));
        uint value = (b0 << 8) | b1;
        return (value >> (10 - (int)(adsum & 7u))) & 0x3Fu;
    }

    private interface ISimpleBilinearTexelReader
    {
        static abstract uint ResolveDepth(uint samplerDepth);

        static abstract void FetchFour(
            ref byte tramRef,
            ref uint pipRef,
            uint ad0,
            uint ad1,
            uint ad2,
            uint ad3,
            uint depth,
            uint depthMask,
            uint pipOffset,
            uint cMask,
            out uint p0,
            out uint p1,
            out uint p2,
            out uint p3);
    }

    private readonly struct BilinearDepth8Reader : ISimpleBilinearTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 8u;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FetchFour(
            ref byte tramRef,
            ref uint pipRef,
            uint ad0,
            uint ad1,
            uint ad2,
            uint ad3,
            uint depth,
            uint depthMask,
            uint pipOffset,
            uint cMask,
            out uint p0,
            out uint p1,
            out uint p2,
            out uint p3)
        {
            _ = depth;
            _ = depthMask;
            p0 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad0 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            p1 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad1 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            p2 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad2 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            p3 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad3 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
        }
    }

    private readonly struct BilinearDepth6Reader : ISimpleBilinearTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 6u;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FetchFour(
            ref byte tramRef,
            ref uint pipRef,
            uint ad0,
            uint ad1,
            uint ad2,
            uint ad3,
            uint depth,
            uint depthMask,
            uint pipOffset,
            uint cMask,
            out uint p0,
            out uint p1,
            out uint p2,
            out uint p3)
        {
            _ = depth;
            _ = depthMask;
            p0 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad0), pipOffset, cMask);
            p1 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad1), pipOffset, cMask);
            p2 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad2), pipOffset, cMask);
            p3 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad3), pipOffset, cMask);
        }
    }

    private readonly struct BilinearDepth2Reader : ISimpleBilinearTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 2u;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FetchFour(
            ref byte tramRef,
            ref uint pipRef,
            uint ad0,
            uint ad1,
            uint ad2,
            uint ad3,
            uint depth,
            uint depthMask,
            uint pipOffset,
            uint cMask,
            out uint p0,
            out uint p1,
            out uint p2,
            out uint p3)
        {
            _ = depth;
            _ = depthMask;
            p0 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad0), pipOffset, cMask);
            p1 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad1), pipOffset, cMask);
            p2 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad2), pipOffset, cMask);
            p3 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad3), pipOffset, cMask);
        }
    }

    private readonly struct BilinearGeneralReader : ISimpleBilinearTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            return samplerDepth;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FetchFour(
            ref byte tramRef,
            ref uint pipRef,
            uint ad0,
            uint ad1,
            uint ad2,
            uint ad3,
            uint depth,
            uint depthMask,
            uint pipOffset,
            uint cMask,
            out uint p0,
            out uint p1,
            out uint p2,
            out uint p3)
        {
            FetchGenericPipValue(ref tramRef, ref pipRef, ad0, depth, depthMask, pipOffset, cMask, out p0);
            FetchGenericPipValue(ref tramRef, ref pipRef, ad1, depth, depthMask, pipOffset, cMask, out p1);
            FetchGenericPipValue(ref tramRef, ref pipRef, ad2, depth, depthMask, pipOffset, cMask, out p2);
            FetchGenericPipValue(ref tramRef, ref pipRef, ad3, depth, depthMask, pipOffset, cMask, out p3);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FetchFourSimplePipValues<TReader>(
        ref byte tramRef,
        ref uint pipRef,
        uint ad0,
        uint ad1,
        uint ad2,
        uint ad3,
        uint depth,
        uint depthMask,
        uint pipOffset,
        uint cMask,
        out uint p0,
        out uint p1,
        out uint p2,
        out uint p3)
        where TReader : struct, ISimpleBilinearTexelReader
    {
        TReader.FetchFour(
            ref tramRef,
            ref pipRef,
            ad0,
            ad1,
            ad2,
            ad3,
            depth,
            depthMask,
            pipOffset,
            cMask,
            out p0,
            out p1,
            out p2,
            out p3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FetchFourSimplePipValues(
        ref byte tramRef,
        ref uint pipRef,
        uint ad0,
        uint ad1,
        uint ad2,
        uint ad3,
        uint depth,
        uint depthMask,
        uint pipOffset,
        uint cMask,
        out uint p0,
        out uint p1,
        out uint p2,
        out uint p3)
    {
        if (depth == 8u)
        {
            p0 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad0 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            p1 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad1 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            p2 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad2 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            p3 = FetchPipAt(
                ref pipRef,
                Unsafe.Add(ref tramRef, (nint)(((ad3 >> 3) & (TramBytes - 1)) ^ 7u)),
                pipOffset,
                cMask);
            return;
        }

        if (depth == 6u)
        {
            p0 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad0), pipOffset, cMask);
            p1 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad1), pipOffset, cMask);
            p2 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad2), pipOffset, cMask);
            p3 = FetchPipAt(ref pipRef, ReadSixBitTexel(ref tramRef, ad3), pipOffset, cMask);
            return;
        }

        if (depth == 2u)
        {
            p0 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad0), pipOffset, cMask);
            p1 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad1), pipOffset, cMask);
            p2 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad2), pipOffset, cMask);
            p3 = FetchPipAt(ref pipRef, ReadTwoBitTexel(ref tramRef, ad3), pipOffset, cMask);
            return;
        }

        FetchGenericPipValue(ref tramRef, ref pipRef, ad0, depth, depthMask, pipOffset, cMask, out p0);
        FetchGenericPipValue(ref tramRef, ref pipRef, ad1, depth, depthMask, pipOffset, cMask, out p1);
        FetchGenericPipValue(ref tramRef, ref pipRef, ad2, depth, depthMask, pipOffset, cMask, out p2);
        FetchGenericPipValue(ref tramRef, ref pipRef, ad3, depth, depthMask, pipOffset, cMask, out p3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadTwoBitTexel(ref byte tramRef, uint adsum)
    {
        uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
        return (b >> (6 - (int)(adsum & 7u))) & 0x3u;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FetchGenericPipValue(
        ref byte tramRef,
        ref uint pipRef,
        uint adsum,
        uint depth,
        uint depthMask,
        uint pipOffset,
        uint cMask,
        out uint pipValue)
    {
        uint texel = ReadDirectTramTexelFallback(ref tramRef, adsum, depth, depthMask);
        pipValue = FetchPipAt(ref pipRef, texel, pipOffset, cMask);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint AddressBitsFromRow(uint rowOffset, uint u0, in TextureSampler sampler)
    {
        uint offset = unchecked((rowOffset + u0) >> (int)sampler.LodShift);
        offset = unchecked(offset * sampler.Depth);
        return unchecked(sampler.BaseAddressBits + offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddrFromRow(uint rowOffset, uint u0, in TextureSampler sampler, out uint texAddr, out uint texBit)
    {
        uint adsum = AddressBitsFromRow(rowOffset, u0, in sampler);
        texAddr = adsum >> 5;
        texBit = adsum & 31u;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void GetTextureColorPointSimplePip(
        uint u,
        uint v,
        in TextureSampler sampler,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint ssb)
    {
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        GetTextureColorPointSimplePipRef(
            ref tramRef,
            ref pipRef,
            u,
            v,
            in sampler,
            out r,
            out g,
            out b,
            out a,
            out ssb);
    }

    private interface ISimplePointTexelReader
    {
        static abstract uint ResolveDepth(uint samplerDepth);

        static abstract uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask);
    }

    private readonly struct PointDepth1Reader : ISimplePointTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 1u;
        }

        public static uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask)
        {
            _ = depth;
            _ = depthMask;
            uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
            return (b >> (7 - (int)(adsum & 7u))) & 1u;
        }
    }

    private readonly struct PointDepth2Reader : ISimplePointTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 2u;
        }

        public static uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask)
        {
            _ = depth;
            _ = depthMask;
            return ReadTwoBitTexel(ref tramRef, adsum);
        }
    }

    private readonly struct PointDepth4Reader : ISimplePointTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 4u;
        }

        public static uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask)
        {
            _ = depth;
            _ = depthMask;
            uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
            return (b >> (4 - (int)(adsum & 7u))) & 0xFu;
        }
    }

    private readonly struct PointDepth6Reader : ISimplePointTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 6u;
        }

        public static uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask)
        {
            _ = depth;
            _ = depthMask;
            return ReadSixBitTexel(ref tramRef, adsum);
        }
    }

    private readonly struct PointDepth8Reader : ISimplePointTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            _ = samplerDepth;
            return 8u;
        }

        public static uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask)
        {
            _ = depth;
            _ = depthMask;
            return Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
        }
    }

    private readonly struct PointGeneralReader : ISimplePointTexelReader
    {
        public static uint ResolveDepth(uint samplerDepth)
        {
            return samplerDepth;
        }

        public static uint ReadTexel(ref byte tramRef, uint adsum, uint depth, uint depthMask)
        {
            return ReadSimplePipTexelFast(ref tramRef, adsum, depth, depthMask);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetTextureColorPointSimplePipDepthRef<TReader>(
        ref byte tramRef,
        ref uint pipRef,
        uint u,
        uint v,
        in TextureSampler sampler,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint ssb)
        where TReader : struct, ISimplePointTexelReader
    {
        uint u0 = (u >> 4) & sampler.UMask;
        uint v0 = (v >> 4) & sampler.VMask;
        if (!sampler.FullRange)
        {
            uint uMax = sampler.UMax;
            uint vMax = sampler.VMax;
            if (u0 > uMax)
            {
                u0 = uMax;
            }

            if (v0 > vMax)
            {
                v0 = vMax;
            }
        }

        uint depth = TReader.ResolveDepth(sampler.Depth);
        uint offset = unchecked((unchecked(v0 * sampler.VStep) + u0) >> (int)sampler.LodShift);
        uint adsum = unchecked(sampler.BaseAddressBits + (offset * depth));
        uint texel = TReader.ReadTexel(ref tramRef, adsum, depth, sampler.DepthMask);
        uint pipVal = Unsafe.Add(ref pipRef, (int)unchecked((sampler.PipIndexOffset + (texel & sampler.CMask)) & 0xFFu));
        r = (pipVal >> 16) & 0xFFu;
        g = (pipVal >> 8) & 0xFFu;
        b = pipVal & 0xFFu;
        uint alpha = (pipVal >> 24) & 0x7Fu;
        a = (alpha << 1) | (alpha >> 6);
        ssb = (pipVal >> 31) & 1u;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetTextureColorPointSimplePipRef(
        ref byte tramRef,
        ref uint pipRef,
        uint u,
        uint v,
        in TextureSampler sampler,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint ssb)
    {
        uint u0 = (u >> 4) & sampler.UMask;
        uint v0 = (v >> 4) & sampler.VMask;
        if (!sampler.FullRange)
        {
            uint uMax = sampler.UMax;
            uint vMax = sampler.VMax;
            if (u0 > uMax)
            {
                u0 = uMax;
            }

            if (v0 > vMax)
            {
                v0 = vMax;
            }
        }

        uint depth = sampler.Depth;
        uint offset = unchecked((unchecked(v0 * sampler.VStep) + u0) >> (int)sampler.LodShift);
        uint adsum = unchecked(sampler.BaseAddressBits + (offset * depth));
        GetTexelSimplePipRef(
            ref tramRef,
            ref pipRef,
            adsum,
            depth,
            sampler.DepthMask,
            sampler.PipIndexOffset,
            sampler.CMask,
            out r,
            out g,
            out b,
            out a,
            out ssb);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ReadPipValue(uint index)
    {
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        return Unsafe.Add(ref pipRef, (int)(index & 0xFFu));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadSimplePipTexelFast(ref byte tramRef, uint adsum, uint depth, uint depthMask)
    {
        if (depth == 8u)
        {
            return Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
        }

        if (depth == 6u)
        {
            return ReadSixBitTexel(ref tramRef, adsum);
        }

        if (depth == 2u)
        {
            return ReadTwoBitTexel(ref tramRef, adsum);
        }

        if (depth == 4u)
        {
            uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
            return (b >> (4 - (int)(adsum & 7u))) & 0xFu;
        }

        return ReadDirectTramTexelFallback(ref tramRef, adsum, depth, depthMask);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint ReadDirectTramTexelFallback(ref byte tramRef, uint adsum, uint depth, uint depthMask)
    {
        if (depth == 8u)
        {
            return Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
        }

        if (depth == 4u)
        {
            uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
            return (b >> (4 - (int)(adsum & 7u))) & 0xFu;
        }

        if (depth == 6u)
        {
            uint byteAddr = (adsum >> 3) & (TramBytes - 1);
            uint b0 = Unsafe.Add(ref tramRef, (nint)(byteAddr ^ 7u));
            uint b1 = Unsafe.Add(ref tramRef, (nint)(((byteAddr + 1u) & (TramBytes - 1)) ^ 7u));
            uint value = (b0 << 8) | b1;
            return (value >> (10 - (int)(adsum & 7u))) & 0x3Fu;
        }

        if (depth == 2u)
        {
            uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
            return (b >> (6 - (int)(adsum & 7u))) & 0x3u;
        }

        if (depth == 1u)
        {
            uint b = Unsafe.Add(ref tramRef, (nint)(((adsum >> 3) & (TramBytes - 1)) ^ 7u));
            return (b >> (7 - (int)(adsum & 7u))) & 1u;
        }

        if (depth == 16u)
        {
            uint byteAddr = (adsum >> 3) & (TramBytes - 1);
            uint hi = Unsafe.Add(ref tramRef, (nint)(byteAddr ^ 7u));
            uint lo = Unsafe.Add(ref tramRef, (nint)(((byteAddr + 1u) & (TramBytes - 1)) ^ 7u));
            return (hi << 8) | lo;
        }

        if (depth == 32u)
        {
            uint byteAddr = (adsum >> 3) & (TramBytes - 1);
            uint b0 = Unsafe.Add(ref tramRef, (nint)(byteAddr ^ 7u));
            uint b1 = Unsafe.Add(ref tramRef, (nint)(((byteAddr + 1u) & (TramBytes - 1)) ^ 7u));
            uint b2 = Unsafe.Add(ref tramRef, (nint)(((byteAddr + 2u) & (TramBytes - 1)) ^ 7u));
            uint b3 = Unsafe.Add(ref tramRef, (nint)(((byteAddr + 3u) & (TramBytes - 1)) ^ 7u));
            return (b0 << 24) | (b1 << 16) | (b2 << 8) | b3;
        }

        if (depth == 0u)
        {
            return 0;
        }

        uint rawWordAddress = adsum >> 5;
        uint bitOffset = adsum & 31u;
        uint wordByteOffset = (((rawWordAddress & (TramWords - 1)) ^ 1u) << 2);
        uint word0 = Unsafe.Add(ref tramRef, (nint)wordByteOffset)
            | ((uint)Unsafe.Add(ref tramRef, (nint)(wordByteOffset + 1u)) << 8)
            | ((uint)Unsafe.Add(ref tramRef, (nint)(wordByteOffset + 2u)) << 16)
            | ((uint)Unsafe.Add(ref tramRef, (nint)(wordByteOffset + 3u)) << 24);
        if (bitOffset + depth <= 32u)
        {
            return (word0 >> (int)(32u - bitOffset - depth)) & depthMask;
        }

        uint nextWordByteOffset = ((((rawWordAddress + 1u) & (TramWords - 1)) ^ 1u) << 2);
        uint word1 = Unsafe.Add(ref tramRef, (nint)nextWordByteOffset)
            | ((uint)Unsafe.Add(ref tramRef, (nint)(nextWordByteOffset + 1u)) << 8)
            | ((uint)Unsafe.Add(ref tramRef, (nint)(nextWordByteOffset + 2u)) << 16)
            | ((uint)Unsafe.Add(ref tramRef, (nint)(nextWordByteOffset + 3u)) << 24);
        ulong stream = ((ulong)word0 << 32) | word1;
        return (uint)(stream >> (int)(64u - bitOffset - depth)) & depthMask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetTexelSimplePipRef(
        ref byte tramRef,
        ref uint pipRef,
        uint adsum,
        uint depth,
        uint depthMask,
        uint pipOffset,
        uint cMask,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint ssb)
    {
        uint texel = ReadSimplePipTexelFast(ref tramRef, adsum, depth, depthMask);
        uint pipVal = Unsafe.Add(ref pipRef, (int)unchecked((pipOffset + (texel & cMask)) & 0xFFu));
        r = (pipVal >> 16) & 0xFFu;
        g = (pipVal >> 8) & 0xFFu;
        b = pipVal & 0xFFu;
        uint alpha = (pipVal >> 24) & 0x7Fu;
        a = (alpha << 1) | (alpha >> 6);
        ssb = (pipVal >> 31) & 1u;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void GetTexel(
        uint texAddr,
        uint texBit,
        in TextureSampler sampler,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint ssb)
    {
        r = 0;
        g = 0;
        b = 0;
        a = 0;
        ssb = 0;
        _statTexelReads++;
        uint texel = ReadTramBits(texAddr, texBit, in sampler);
        if (sampler.SimpleIndexPip)
        {
            uint pipIdx = texel & sampler.CMask;
            uint pipVal = ReadPipValue(sampler.PipIndexOffset + pipIdx);
            r = (pipVal >> 16) & 0xFFu;
            g = (pipVal >> 8) & 0xFFu;
            b = pipVal & 0xFFu;
            uint alpha = (pipVal >> 24) & 0x7Fu;
            a = (alpha << 1) | (alpha >> 6);
            ssb = (pipVal >> 31) & 1u;
            return;
        }

        byte rtex;
        byte gtex;
        byte btex;
        if (sampler.Literal && sampler.ColorOn)
        {
            uint mask = sampler.CMask;
            btex = (byte)(texel & mask);
            texel >>= (int)sampler.CDepth;
            gtex = (byte)(texel & mask);
            texel >>= (int)sampler.CDepth;
            rtex = (byte)(texel & mask);
            texel >>= (int)sampler.CDepth;
        }
        else
        {
            rtex = 0;
            gtex = 0;
            btex = 0;
        }

        byte rpip = 0;
        byte gpip = 0;
        byte bpip = 0;
        byte apip = 0;
        byte ssbpip = 0;
        if (sampler.IndexMode)
        {
            uint pipIdx = texel & sampler.CMask;
            uint pipAddr = (sampler.PipIndexOffset + pipIdx) & 0xFFu;
            uint pipVal = _pip[pipAddr];
            bpip = (byte)(pipVal & 0xFFu);
            gpip = (byte)((pipVal >> 8) & 0xFFu);
            rpip = (byte)((pipVal >> 16) & 0xFFu);
            apip = (byte)((pipVal >> 24) & 0x7Fu);
            ssbpip = (byte)(pipVal >> 31);
            texel >>= (int)sampler.CDepth;
        }

        byte atex = 0;
        if (sampler.AlphaOn)
        {
            atex = (byte)(texel & sampler.AMask);
            if (sampler.AlphaDepth4)
            {
                atex = (byte)((atex << 3) | (atex >> 1));
            }

            texel >>= (int)sampler.ADepth;
        }

        byte ssbtex = sampler.SsbOn ? (byte)(texel & 1u) : (byte)0;
        switch (sampler.SsbSel)
        {
            case TxtPipCntlSelConstant:
                {
                    uint cnst = ssbtex != 0 ? sampler.SrcConst1 : sampler.SrcConst0;
                    ssb = cnst >> 31;
                    break;
                }
            case TxtPipCntlSelTram:
                ssb = ssbtex;
                break;
            case TxtPipCntlSelPip:
                ssb = ssbpip;
                break;
        }

        switch (sampler.ColorSel)
        {
            case TxtPipCntlSelConstant:
                {
                    uint cnst = ssb != 0 ? sampler.SrcConst1 : sampler.SrcConst0;
                    r = (cnst >> 16) & 0xFFu;
                    g = (cnst >> 8) & 0xFFu;
                    b = cnst & 0xFFu;
                    break;
                }
            case TxtPipCntlSelTram:
                r = rtex;
                g = gtex;
                b = btex;
                break;
            case TxtPipCntlSelPip:
                r = rpip;
                g = gpip;
                b = bpip;
                break;
        }

        switch (sampler.AlphaSel)
        {
            case TxtPipCntlSelConstant:
                {
                    uint cnst = ssb != 0 ? sampler.SrcConst1 : sampler.SrcConst0;
                    a = (cnst >> 24) & 0x7Fu;
                    break;
                }
            case TxtPipCntlSelTram:
                a = atex;
                break;
            case TxtPipCntlSelPip:
                a = apip;
                break;
        }

        a = (a << 1) | (a >> 6);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ReadTramBits(uint rawWordAddress, uint bitOffset, in TextureSampler sampler)
    {
        uint bitCount = sampler.Depth;
        if (bitCount == 0)
        {
            return 0;
        }

        byte[] tram = _tramData;
        uint wordIndex = ((rawWordAddress & (TramWords - 1)) ^ 1u) << 2;
        uint word0 = ReadTramWord(tram, wordIndex);
        if (bitOffset + bitCount <= 32u)
        {
            int shift = (int)(32u - bitOffset - bitCount);
            return (word0 >> shift) & sampler.DepthMask;
        }

        uint nextWordIndex = (((rawWordAddress + 1u) & (TramWords - 1)) ^ 1u) << 2;
        uint word1 = ReadTramWord(tram, nextWordIndex);
        ulong stream = ((ulong)word0 << 32) | word1;
        int longShift = (int)(64u - bitOffset - bitCount);
        ulong value = stream >> longShift;
        return bitCount == 32u ? (uint)value : (uint)(value & sampler.DepthMask);
    }

    private static ulong MaskBits(uint bitCount)
    {
        return bitCount >= 32u ? 0xFFFF_FFFFul : (1ul << (int)bitCount) - 1ul;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Lerp(byte a, byte b, byte t)
    {
        if (t == 255)
        {
            return b;
        }

        if (t == 0)
        {
            return a;
        }

        return unchecked((byte)((((255 - t) * a) >> 8) + ((t * b) >> 8)));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Multiply(byte a, byte b)
    {
        if (b == 255)
        {
            return a;
        }

        if (a == 255)
        {
            return b;
        }

        return (byte)((a * b) >> 8);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void TextureBlend(
        uint ri,
        uint gi,
        uint bi,
        uint ai,
        uint rt,
        uint gt,
        uint bt,
        uint at,
        uint ssbt,
        in TextureBlendPipeline pipeline,
        out uint ro,
        out uint go,
        out uint bo,
        out uint ao)
    {
        switch (pipeline.Mode)
        {
            case 1:
                ro = rt;
                go = gt;
                bo = bt;
                ao = at;
                return;
            case 2:
                ro = ri;
                go = gi;
                bo = bi;
                ao = ai;
                return;
            case 3:
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = at;
                return;
        }

        uint rbl;
        uint gbl;
        uint bbl;
        uint abl = 0;
        uint ar;
        uint ag;
        uint ab;
        uint br;
        uint bg;
        uint bb;
        uint tr;
        uint tg;
        uint tb;
        SelectLerp(
            pipeline.CASel,
            ri,
            gi,
            bi,
            ai,
            rt,
            gt,
            bt,
            at,
            ssbt,
            in pipeline,
            out ar,
            out ag,
            out ab);
        SelectLerp(
            pipeline.CBSel,
            ri,
            gi,
            bi,
            ai,
            rt,
            gt,
            bt,
            at,
            ssbt,
            in pipeline,
            out br,
            out bg,
            out bb);
        SelectLerp(
            pipeline.CTSel,
            ri,
            gi,
            bi,
            ai,
            rt,
            gt,
            bt,
            at,
            ssbt,
            in pipeline,
            out tr,
            out tg,
            out tb);

        if (pipeline.BlendOpLerp)
        {
            rbl = Lerp((byte)ar, (byte)br, (byte)tr);
            gbl = Lerp((byte)ag, (byte)bg, (byte)tg);
            bbl = Lerp((byte)ab, (byte)bb, (byte)tb);
        }
        else
        {
            SelectMul(
                pipeline.AASel,
                ai,
                at,
                ssbt,
                in pipeline,
                out uint aa);
            SelectMul(
                pipeline.ABSel,
                ai,
                at,
                ssbt,
                in pipeline,
                out uint ba);
            rbl = Multiply((byte)ar, (byte)br);
            gbl = Multiply((byte)ag, (byte)bg);
            bbl = Multiply((byte)ab, (byte)bb);
            abl = Multiply((byte)aa, (byte)ba);
        }

        switch (pipeline.COSel)
        {
            case TxtTabCntlCOSelCiter:
                ro = ri;
                go = gi;
                bo = bi;
                break;
            case TxtTabCntlCOSelCt:
                ro = rt;
                go = gt;
                bo = bt;
                break;
            case TxtTabCntlCOSelBlend:
                ro = rbl;
                go = gbl;
                bo = bbl;
                break;
            default:
                ro = 0;
                go = 0;
                bo = 0;
                break;
        }

        switch (pipeline.AOSel)
        {
            case TxtTabCntlAOSelAiter:
                ao = ai;
                break;
            case TxtTabCntlAOSelAt:
                ao = at;
                break;
            case TxtTabCntlAOSelBlend:
                ao = abl;
                break;
            default:
                ao = 0;
                break;
        }
    }

    private void SelectLerp(
        uint sel,
        uint ri,
        uint gi,
        uint bi,
        uint ai,
        uint rt,
        uint gt,
        uint bt,
        uint at,
        uint ssbt,
        in TextureBlendPipeline pipeline,
        out uint ar,
        out uint ag,
        out uint ab)
    {
        switch (sel)
        {
            case TxtTabCntlAbtselAiter:
                ar = ai;
                ag = ai;
                ab = ai;
                break;
            case TxtTabCntlAbtselCiter:
                ar = ri;
                ag = gi;
                ab = bi;
                break;
            case TxtTabCntlAbtselAt:
                ar = at;
                ag = at;
                ab = at;
                break;
            case TxtTabCntlAbtselCt:
                ar = rt;
                ag = gt;
                ab = bt;
                break;
            case TxtTabCntlAbtselAconst:
                {
                    uint cnst = ssbt != 0 ? pipeline.SrcConst3 : pipeline.SrcConst2;
                    byte aval = (byte)((cnst >> 24) & 0x7Fu);
                    aval = (byte)((aval << 1) | (aval >> 6));
                    ar = aval;
                    ag = aval;
                    ab = aval;
                    break;
                }
            case TxtTabCntlAbtselCconst:
                {
                    uint cnst = ssbt != 0 ? pipeline.SrcConst3 : pipeline.SrcConst2;
                    ar = (cnst >> 16) & 0xFFu;
                    ag = (cnst >> 8) & 0xFFu;
                    ab = cnst & 0xFFu;
                    break;
                }
            default:
                ar = 0;
                ag = 0;
                ab = 0;
                break;
        }
    }

    private void SelectMul(uint sel, uint ai, uint at, uint ssbt, in TextureBlendPipeline pipeline, out uint value)
    {
        switch (sel)
        {
            case TxtTabCntlAAbselAiter:
                value = ai;
                break;
            case TxtTabCntlAAbselAt:
                value = at;
                break;
            case TxtTabCntlAAbselAconst:
                {
                    uint cnst = ssbt != 0 ? pipeline.SrcConst3 : pipeline.SrcConst2;
                    byte aval = (byte)((cnst >> 24) & 0x7Fu);
                    value = (byte)((aval << 1) | (aval >> 6));
                    break;
                }
            default:
                value = 0;
                break;
        }
    }
}
