using System;
using System.Buffers.Binary;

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

        M2Memory ram = GetRam();
        var reader = new CompressedBitReader(ram, GetRamOffsetFor(ram, srcAddr), (int)bitOffs);

        while (texels > 0)
        {
            uint cntl = reader.ReadBits(8);
            uint type = (cntl >> 6) & 3u;
            uint cnst = type switch
            {
                0 => _tm[TmTexSrcConst0],
                1 => _tm[TmTexSrcConst1],
                2 => _tm[TmTexSrcConst2],
                _ => _tm[TmTexSrcConst3],
            };

            uint srcType = (type & 2u) != 0 ? _tm[TmTexSrcType23] : _tm[TmTexSrcType01];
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
                for (uint i = 0; i < cnt; i++)
                {
                    WriteTramRawBits(dstAddr, value, (int)dstBits);
                    dstAddr += dstBits;
                }
            }
            else if (isString)
            {
                for (uint i = 0; i < cnt; i++)
                {
                    uint rawSsb = hasSsb ? reader.ReadBits(1) : 0u;
                    uint rawAlpha = hasAlpha ? reader.ReadBits(srcAdepth) : 0u;
                    uint rawColor = hasColor ? reader.ReadBits(srcColorBits) : 0u;
                    _statTexelBytes += 4;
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
                _statTexelBytes += 4;
                uint value = ExpandCompressedTexel(srcType, cnst, false, rawColor, rawAlpha, rawSsb, dstType);
                for (uint i = 0; i < cnt; i++)
                {
                    WriteTramRawBits(dstAddr, value, (int)dstBits);
                    dstAddr += dstBits;
                }
            }

            texels = unchecked(texels - (int)cnt);
        }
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

    private void WriteTramRawBits(uint rawBitAddress, uint value, int bitCount)
    {
        if (bitCount <= 0)
        {
            return;
        }

        int remaining = bitCount;
        uint wordIndex = rawBitAddress >> 5;
        uint bitOffset = rawBitAddress & 31u;
        while (remaining > 0)
        {
            int chunk = (int)Math.Min((uint)remaining, 32u - bitOffset);
            uint chunkMask = MaskLowBits((uint)chunk);
            uint chunkValue = (value >> (remaining - chunk)) & chunkMask;
            int shift = (int)(32u - bitOffset - (uint)chunk);
            uint rawWord = BinaryPrimitives.ReverseEndianness(ReadTramRawWord(wordIndex));
            uint mask = chunkMask << shift;
            rawWord = (rawWord & ~mask) | (chunkValue << shift);
            WriteTramRawWord(wordIndex, BinaryPrimitives.ReverseEndianness(rawWord));
            remaining -= chunk;
            wordIndex++;
            bitOffset = 0;
        }
    }

    private struct CompressedBitReader
    {
        private readonly M2Memory _ram;
        private readonly uint _ramMask;
        private uint _bytePos;
        private ulong _buffer;
        private int _bitCount;

        public CompressedBitReader(M2Memory ram, uint ramOffset, int bitOffset)
        {
            _ram = ram;
            _ramMask = (uint)(ram.Size - 1);
            _bytePos = ramOffset & _ramMask;
            _buffer = 0;
            _bitCount = 0;
            int skip = bitOffset & 7;
            if (skip != 0)
            {
                ReadBits(skip);
            }
        }

        public uint ReadBits(int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            while (_bitCount < count)
            {
                _buffer = (_buffer << 8) | _ram.ReadByte(_bytePos);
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
            while (bytes > 0)
            {
                uint data = ReadBus8(srcAddr);
                WriteTramRawByte(dstAddr, (byte)data);
                dstAddr++;
                srcAddr++;
                bytes--;
                _statTexelBytes++;
            }
        }
        else if ((_tm[TmTexCntl] & TxtCntlMmdmaPipOn) != 0)
        {
            bytes &= ~3u;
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
            uint uwshift = 0;
            uint vwshift = 0;
            while (uw < 0x0040_0000 && uwshift < 7)
            {
                uw <<= 1;
                uwshift++;
            }

            while (vw < 0x0040_0000 && vwshift < 7)
            {
                vw <<= 1;
                vwshift++;
            }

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

    private static uint NrInvert(uint num, out uint shiftAmount)
    {
        if (num == 0)
        {
            shiftAmount = 0;
            return 0;
        }

        int shift = 0;
        while ((num << shift) < 0x0080_0000u)
        {
            shift++;
        }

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

    private uint LodCalc()
    {
        // MAME's lod_calc always returns zero; multiple LOD selection is not implemented.
        return 0;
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

    private void GetTextureColor(
        uint u,
        uint v,
        uint lod,
        uint texdepth,
        uint filter,
        out uint r,
        out uint g,
        out uint b,
        out uint a,
        out uint s)
    {
        r = 0;
        g = 0;
        b = 0;
        a = 0;
        s = 0;
        switch (filter)
        {
            case TxtAddrCntlFilterSelPoint:
            case TxtAddrCntlFilterSelLinear:
                AddrCalc(u, v, lod, out uint texaddr, out uint texbit, texdepth);
                GetTexel(texaddr, texbit, texdepth, out r, out g, out b, out a, out s);
                break;
            case TxtAddrCntlFilterSelBilinear:
            case TxtAddrCntlFilterSelQuasiTri:
                AddrCalc(u, v, lod, out texaddr, out texbit, texdepth);
                GetTexel(texaddr, texbit, texdepth, out uint r0, out uint g0, out uint b0, out uint a0, out uint s0);
                AddrCalc(u + 0x10, v, lod, out texaddr, out texbit, texdepth);
                GetTexel(texaddr, texbit, texdepth, out uint r1, out uint g1, out uint b1, out uint a1, out uint s1);
                AddrCalc(u, v + 0x10, lod, out texaddr, out texbit, texdepth);
                GetTexel(texaddr, texbit, texdepth, out uint r2, out uint g2, out uint b2, out uint a2, out uint s2);
                AddrCalc(u + 0x10, v + 0x10, lod, out texaddr, out texbit, texdepth);
                GetTexel(texaddr, texbit, texdepth, out uint r3, out uint g3, out uint b3, out uint a3, out uint s3);

                uint ufrac = u & 0xFu;
                uint vfrac = v & 0xFu;
                uint omUfrac = 0x10u - ufrac;
                uint omVfrac = 0x10u - vfrac;
                s0 *= 0xFFu;
                s1 *= 0xFFu;
                s2 *= 0xFFu;
                s3 *= 0xFFu;
                uint rl = (r0 * omUfrac) + (r1 * ufrac);
                uint gl = (g0 * omUfrac) + (g1 * ufrac);
                uint bl = (b0 * omUfrac) + (b1 * ufrac);
                uint al = (a0 * omUfrac) + (a1 * ufrac);
                uint sl = (s0 * omUfrac) + (s1 * ufrac);
                uint ru = (r2 * omUfrac) + (r3 * ufrac);
                uint gu = (g2 * omUfrac) + (g3 * ufrac);
                uint bu = (b2 * omUfrac) + (b3 * ufrac);
                uint au = (a2 * omUfrac) + (a3 * ufrac);
                uint su = (s2 * omUfrac) + (s3 * ufrac);
                r = ((rl * omVfrac) + (ru * vfrac)) >> 8;
                g = ((gl * omVfrac) + (gu * vfrac)) >> 8;
                b = ((bl * omVfrac) + (bu * vfrac)) >> 8;
                a = ((al * omVfrac) + (au * vfrac)) >> 8;
                s = ((sl * omVfrac) + (su * vfrac)) >> 10 != 0 ? 1u : 0u;
                break;
        }
    }

    private void AddrCalc(uint u, uint v, uint lod, out uint texAddr, out uint texBit, uint tdepth)
    {
        uint uMask = (_tm[TmUvMask] & TxtUvMaskUMaskMask) >> TxtUvMaskUMaskShift;
        uint vMask = _tm[TmUvMask] & TxtUvMaskVMaskMask;
        uint uMax = (_tm[TmUvMax] & TxtUvMaxUMaxMask) >> TxtUvMaxUMaxShift;
        uint vMax = _tm[TmUvMax] & TxtUvMaxVMaxMask;
        uint u0 = u >> 4;
        uint v0 = v >> 4;
        u0 &= uMask;
        v0 &= vMask;
        uMax &= uMask;
        vMax &= vMask;
        u0 = Math.Min(u0, uMax);
        v0 = Math.Min(v0, vMax);

        uint lodMax = _tm[TmTexAddrCntl] & TxtAddrCntlLodMaxMask;
        uint lodShift = unchecked((lodMax - lod) & 3u);
        uint vOffset = unchecked((v0 * (uMax + 1u)) << (int)lodShift);
        uint offset = unchecked((vOffset + u0) >> (int)lodShift);
        offset = unchecked(offset * tdepth);
        uint baseAddr = lod switch
        {
            0 => _tm[TmTexLodBase0],
            1 => _tm[TmTexLodBase1],
            2 => _tm[TmTexLodBase2],
            3 => _tm[TmTexLodBase3],
            _ => 0u,
        };
        uint adsum = unchecked((baseAddr << 3) + offset);
        texAddr = adsum / 32u;
        texBit = adsum & 31u;
    }

    private void GetTexel(
        uint texAddr,
        uint texBit,
        uint tdepth,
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
        uint texType = _tm[TmTexExpType];
        _statTexelReads++;
        uint texel = ReadTramBits(texAddr, texBit, tdepth);

        uint cDepth = (texType & TxtExpFormCdepthMask) >> TxtExpFormCdepthShift;
        uint aDepth = (texType & TxtExpFormAdepthMask) >> TxtExpFormAdepthShift;
        uint iDepth = cDepth;

        byte rtex;
        byte gtex;
        byte btex;
        if ((texType & TxtExpFormLiteral) != 0)
        {
            if ((texType & TxtExpFormColorOn) != 0)
            {
                uint mask = (1u << (int)cDepth) - 1u;
                btex = (byte)(texel & mask);
                texel >>= (int)cDepth;
                gtex = (byte)(texel & mask);
                texel >>= (int)cDepth;
                rtex = (byte)(texel & mask);
                texel >>= (int)cDepth;
            }
            else
            {
                rtex = 0;
                gtex = 0;
                btex = 0;
            }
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
        if ((texType & TxtExpFormIndexOn) != 0 && (texType & TxtExpFormLiteral) == 0)
        {
            uint pipIdx = texel & ((1u << (int)iDepth) - 1u);
            uint pipAddr = (_tm[TmTexPipCntl] & TxtPipCntlIndexOffset) + pipIdx;
            uint pipVal = _pip[pipAddr & 0xFFu];
            bpip = (byte)(pipVal & 0xFFu);
            gpip = (byte)((pipVal >> 8) & 0xFFu);
            rpip = (byte)((pipVal >> 16) & 0xFFu);
            apip = (byte)((pipVal >> 24) & 0x7Fu);
            ssbpip = (byte)(pipVal >> 31);
            texel >>= (int)iDepth;
        }

        byte atex = 0;
        if ((texType & TxtExpFormAlphaOn) != 0)
        {
            uint mask = (1u << (int)aDepth) - 1u;
            atex = (byte)(texel & mask);
            if (aDepth == 4)
            {
                atex = (byte)((atex << 3) | (atex >> 1));
            }

            texel >>= (int)aDepth;
        }

        byte ssbtex = (texType & TxtExpFormSsbOn) != 0 ? (byte)(texel & 1u) : (byte)0;
        switch ((_tm[TmTexPipCntl] & TxtPipCntlSsbSelMask) >> TxtPipCntlSsbSelShift)
        {
            case TxtPipCntlSelConstant:
                {
                    uint cnst = ssbtex != 0 ? _tm[TmTexSrcConst1] : _tm[TmTexSrcConst0];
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

        switch ((_tm[TmTexPipCntl] & TxtPipCntlColorSelMask) >> TxtPipCntlColorSelShift)
        {
            case TxtPipCntlSelConstant:
                {
                    uint cnst = ssb != 0 ? _tm[TmTexSrcConst1] : _tm[TmTexSrcConst0];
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

        switch ((_tm[TmTexPipCntl] & TxtPipCntlAlphaSelMask) >> TxtPipCntlAlphaSelShift)
        {
            case TxtPipCntlSelConstant:
                {
                    uint cnst = ssb != 0 ? _tm[TmTexSrcConst1] : _tm[TmTexSrcConst0];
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

    private uint ReadTramBits(uint rawWordAddress, uint bitOffset, uint bitCount)
    {
        if (bitCount == 0)
        {
            return 0;
        }

        uint word0 = BinaryPrimitives.ReverseEndianness(ReadTramRawWord(rawWordAddress));
        if (bitOffset + bitCount <= 32u)
        {
            int shift = (int)(32u - bitOffset - bitCount);
            return (uint)((word0 >> shift) & MaskBits(bitCount));
        }

        uint word1 = BinaryPrimitives.ReverseEndianness(ReadTramRawWord(rawWordAddress + 1));
        ulong stream = ((ulong)word0 << 32) | word1;
        int longShift = (int)(64u - bitOffset - bitCount);
        ulong value = stream >> longShift;
        return bitCount == 32u ? (uint)value : (uint)(value & MaskBits(bitCount));
    }

    private static ulong MaskBits(uint bitCount)
    {
        return bitCount >= 32u ? 0xFFFF_FFFFul : (1ul << (int)bitCount) - 1ul;
    }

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
        out uint ro,
        out uint go,
        out uint bo,
        out uint ao)
    {
        uint texTabCntl = _tm[TmTexTabCntl];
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
            (texTabCntl & TxtTabCntlCAselMask) >> TxtTabCntlCAselShift,
            ri,
            gi,
            bi,
            ai,
            rt,
            gt,
            bt,
            at,
            ssbt,
            out ar,
            out ag,
            out ab);
        SelectLerp(
            (texTabCntl & TxtTabCntlCBselMask) >> TxtTabCntlCBselShift,
            ri,
            gi,
            bi,
            ai,
            rt,
            gt,
            bt,
            at,
            ssbt,
            out br,
            out bg,
            out bb);
        SelectLerp(
            (texTabCntl & TxtTabCntlCTselMask) >> TxtTabCntlCTselShift,
            ri,
            gi,
            bi,
            ai,
            rt,
            gt,
            bt,
            at,
            ssbt,
            out tr,
            out tg,
            out tb);

        if (((texTabCntl & TxtTabCntlBlendOpMask) >> TxtTabCntlBlendOpShift) == TxtTabCntlBlendOpLerp)
        {
            rbl = Lerp((byte)ar, (byte)br, (byte)tr);
            gbl = Lerp((byte)ag, (byte)bg, (byte)tg);
            bbl = Lerp((byte)ab, (byte)bb, (byte)tb);
        }
        else
        {
            SelectMul(
                (texTabCntl & TxtTabCntlAAselMask) >> TxtTabCntlAAselShift,
                ai,
                at,
                ssbt,
                out uint aa);
            SelectMul(
                (texTabCntl & TxtTabCntlABselMask) >> TxtTabCntlABselShift,
                ai,
                at,
                ssbt,
                out uint ba);
            rbl = Multiply((byte)ar, (byte)br);
            gbl = Multiply((byte)ag, (byte)bg);
            bbl = Multiply((byte)ab, (byte)bb);
            abl = Multiply((byte)aa, (byte)ba);
        }

        switch ((texTabCntl & TxtTabCntlCOselMask) >> TxtTabCntlCOselShift)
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

        switch ((texTabCntl & TxtTabCntlAOselMask) >> TxtTabCntlAOselShift)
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
                    uint cnst = ssbt != 0 ? _tm[TmTexSrcConst3] : _tm[TmTexSrcConst2];
                    byte aval = (byte)((cnst >> 24) & 0x7Fu);
                    aval = (byte)((aval << 1) | (aval >> 6));
                    ar = aval;
                    ag = aval;
                    ab = aval;
                    break;
                }
            case TxtTabCntlAbtselCconst:
                {
                    uint cnst = ssbt != 0 ? _tm[TmTexSrcConst3] : _tm[TmTexSrcConst2];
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

    private void SelectMul(uint sel, uint ai, uint at, uint ssbt, out uint value)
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
                    uint cnst = ssbt != 0 ? _tm[TmTexSrcConst3] : _tm[TmTexSrcConst2];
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
