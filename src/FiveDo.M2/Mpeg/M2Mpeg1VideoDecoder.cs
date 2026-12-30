using System;
using System.Runtime.InteropServices;

namespace FiveDo.M2.Mpeg;

/// <summary>
/// Decoded 4:2:0 picture planes used by the M2 MPEG-1 video decoder.
/// </summary>
internal sealed class M2Mpeg1Picture
{
    /// <summary>Initializes a new picture with the given coded dimensions.</summary>
    /// <param name="width">Coded width in pixels (multiple of 16).</param>
    /// <param name="height">Coded height in pixels (multiple of 16).</param>
    public M2Mpeg1Picture(int width, int height)
    {
        Width = width;
        Height = height;
        Y = new byte[width * height];
        Cb = new byte[width * height / 4];
        Cr = new byte[width * height / 4];
        Array.Fill(Cb, (byte)128);
        Array.Fill(Cr, (byte)128);
    }

    /// <summary>Gets the coded width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the coded height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the luma plane.</summary>
    public byte[] Y { get; }

    /// <summary>Gets the Cb chroma plane.</summary>
    public byte[] Cb { get; }

    /// <summary>Gets the Cr chroma plane.</summary>
    public byte[] Cr { get; }
}

/// <summary>
/// Picture parameters programmed into the M2 MPEG unit registers before a decode.
/// </summary>
internal struct M2Mpeg1PictureParameters
{
    public int MbWidth;
    public int MbHeight;
    public int PictureType;
    public int ForwardRSize;
    public int BackwardRSize;
    public bool ForwardFullPel;
    public bool BackwardFullPel;
    public byte[] IntraQuant;
    public byte[] NonIntraQuant;
}

/// <summary>
/// Pure C# MPEG-1 video picture (slice) decoder for ISO/IEC 11172-2 streams.
/// </summary>
/// <remarks>
/// Implements the picture-layer decoder used by the 3DO M2 MPEG unit: slice
/// start-code scanning, macroblock address/type/pattern VLCs, intra and
/// non-intra coefficient decoding with mismatch control, double-precision
/// separable inverse DCT, half-pel motion compensation and I/P/B prediction.
/// Sequence, GOP and picture headers are parsed by the guest driver and supplied
/// through the unit registers, matching the M2 hardware split.
/// </remarks>
internal sealed class M2Mpeg1VideoDecoder
{
    private const int PictureTypeI = 1;
    private const int PictureTypeP = 2;
    private const int PictureTypeB = 3;

    private const byte MbIntra = 0x01;
    private const byte MbPattern = 0x02;
    private const byte MbBackward = 0x04;
    private const byte MbForward = 0x08;
    private const byte MbQuant = 0x10;

    private static readonly VlcEntry[] MbAddrInc =
    [
        new(0x1, 1, 1), new(0x3, 3, 2), new(0x2, 3, 3), new(0x3, 4, 4), new(0x2, 4, 5),
        new(0x3, 5, 6), new(0x2, 5, 7), new(0x7, 7, 8), new(0x6, 7, 9), new(0xb, 8, 10),
        new(0xa, 8, 11), new(0x9, 8, 12), new(0x8, 8, 13), new(0x7, 8, 14), new(0x6, 8, 15),
        new(0x17, 10, 16), new(0x16, 10, 17), new(0x15, 10, 18), new(0x14, 10, 19),
        new(0x13, 10, 20), new(0x12, 10, 21), new(0x23, 11, 22), new(0x22, 11, 23),
        new(0x21, 11, 24), new(0x20, 11, 25), new(0x1f, 11, 26), new(0x1e, 11, 27),
        new(0x1d, 11, 28), new(0x1c, 11, 29), new(0x1b, 11, 30), new(0x1a, 11, 31),
        new(0x19, 11, 32), new(0x18, 11, 33),
    ];

    private static readonly VlcEntry[] MbTypeI =
    [
        new(0x1, 1, MbIntra), new(0x1, 2, MbQuant | MbIntra),
    ];

    private static readonly VlcEntry[] MbTypeP =
    [
        new(0x1, 1, MbForward | MbPattern), new(0x1, 2, MbPattern), new(0x1, 3, MbForward),
        new(0x3, 5, MbIntra), new(0x2, 5, MbQuant | MbForward | MbPattern),
        new(0x1, 5, MbQuant | MbPattern), new(0x1, 6, MbQuant | MbIntra),
    ];

    private static readonly VlcEntry[] MbTypeB =
    [
        new(0x2, 2, MbForward | MbBackward), new(0x3, 2, MbForward | MbBackward | MbPattern),
        new(0x2, 3, MbBackward), new(0x3, 3, MbBackward | MbPattern),
        new(0x2, 4, MbForward), new(0x3, 4, MbForward | MbPattern),
        new(0x3, 5, MbIntra), new(0x2, 5, MbQuant | MbForward | MbBackward | MbPattern),
        new(0x3, 6, MbQuant | MbForward | MbPattern), new(0x2, 6, MbQuant | MbBackward | MbPattern),
        new(0x1, 6, MbQuant | MbIntra),
    ];

    private static readonly VlcEntry[] MotionCode =
    [
        new(0x1, 1, 0),
        new(0x2, 3, 1), new(0x3, 3, 1, 1), new(0x2, 4, 2), new(0x3, 4, 2, 1),
        new(0x2, 5, 3), new(0x3, 5, 3, 1), new(0x6, 7, 4), new(0x7, 7, 4, 1),
        new(0xa, 8, 5), new(0xb, 8, 5, 1), new(0x8, 8, 6), new(0x9, 8, 6, 1),
        new(0x6, 8, 7), new(0x7, 8, 7, 1), new(0x16, 10, 8), new(0x17, 10, 8, 1),
        new(0x14, 10, 9), new(0x15, 10, 9, 1), new(0x12, 10, 10), new(0x13, 10, 10, 1),
        new(0x22, 11, 11), new(0x23, 11, 11, 1), new(0x20, 11, 12), new(0x21, 11, 12, 1),
        new(0x1e, 11, 13), new(0x1f, 11, 13, 1), new(0x1c, 11, 14), new(0x1d, 11, 14, 1),
        new(0x1a, 11, 15), new(0x1b, 11, 15, 1), new(0x18, 11, 16), new(0x19, 11, 16, 1),
    ];

    private static readonly VlcEntry[] CodedBlockPattern =
    [
        new(0x7, 3, 60), new(0xd, 4, 4), new(0xc, 4, 8), new(0xb, 4, 16), new(0xa, 4, 32),
        new(0x13, 5, 12), new(0x12, 5, 48), new(0x11, 5, 20), new(0x10, 5, 40), new(0xf, 5, 28),
        new(0xe, 5, 44), new(0xd, 5, 52), new(0xc, 5, 56), new(0xb, 5, 1), new(0xa, 5, 61),
        new(0x9, 5, 2), new(0x8, 5, 62), new(0xf, 6, 24), new(0xe, 6, 36), new(0xd, 6, 3),
        new(0xc, 6, 63), new(0x17, 7, 5), new(0x16, 7, 9), new(0x15, 7, 17), new(0x14, 7, 33),
        new(0x13, 7, 6), new(0x12, 7, 10), new(0x11, 7, 18), new(0x10, 7, 34), new(0x1f, 8, 7),
        new(0x1e, 8, 11), new(0x1d, 8, 19), new(0x1c, 8, 35), new(0x1b, 8, 13), new(0x1a, 8, 49),
        new(0x19, 8, 21), new(0x18, 8, 41), new(0x17, 8, 14), new(0x16, 8, 50), new(0x15, 8, 22),
        new(0x14, 8, 42), new(0x13, 8, 15), new(0x12, 8, 51), new(0x11, 8, 23), new(0x10, 8, 43),
        new(0xf, 8, 25), new(0xe, 8, 37), new(0xd, 8, 26), new(0xc, 8, 38), new(0xb, 8, 29),
        new(0xa, 8, 45), new(0x9, 8, 53), new(0x8, 8, 57), new(0x7, 8, 30), new(0x6, 8, 46),
        new(0x5, 8, 54), new(0x4, 8, 58), new(0x7, 9, 31), new(0x6, 9, 47), new(0x5, 9, 55),
        new(0x4, 9, 59), new(0x3, 9, 27), new(0x2, 9, 39),
    ];

    private static readonly VlcEntry[] DcSizeLum =
    [
        new(0x4, 3, 0), new(0x0, 2, 1), new(0x1, 2, 2), new(0x5, 3, 3), new(0x6, 3, 4),
        new(0xe, 4, 5), new(0x1e, 5, 6), new(0x3e, 6, 7), new(0x7e, 7, 8),
    ];

    private static readonly VlcEntry[] DcSizeChr =
    [
        new(0x0, 2, 0), new(0x1, 2, 1), new(0x2, 2, 2), new(0x6, 3, 3), new(0xe, 4, 4),
        new(0x1e, 5, 5), new(0x3e, 6, 6), new(0x7e, 7, 7), new(0xfe, 8, 8),
    ];

    private static readonly VlcEntry[] DctCoeff =
    [
        new(0x3, 2, 0, 1), new(0x3, 3, 1, 1), new(0x4, 4, 0, 2), new(0x5, 4, 2, 1),
        new(0x5, 5, 0, 3), new(0x7, 5, 3, 1), new(0x6, 5, 4, 1), new(0x6, 6, 1, 2),
        new(0x7, 6, 5, 1), new(0x5, 6, 6, 1), new(0x4, 6, 7, 1), new(0x6, 7, 0, 4),
        new(0x4, 7, 2, 2), new(0x7, 7, 8, 1), new(0x5, 7, 9, 1), new(0x26, 8, 0, 5),
        new(0x21, 8, 0, 6), new(0x25, 8, 1, 3), new(0x24, 8, 3, 2), new(0x27, 8, 10, 1),
        new(0x23, 8, 11, 1), new(0x22, 8, 12, 1), new(0x20, 8, 13, 1), new(0xa, 10, 0, 7),
        new(0xc, 10, 1, 4), new(0xb, 10, 2, 3), new(0xf, 10, 4, 2), new(0x9, 10, 5, 2),
        new(0xe, 10, 14, 1), new(0xd, 10, 15, 1), new(0x8, 10, 16, 1), new(0x1d, 12, 0, 8),
        new(0x18, 12, 0, 9), new(0x13, 12, 0, 10), new(0x10, 12, 0, 11), new(0x1b, 12, 1, 5),
        new(0x14, 12, 2, 4), new(0x1c, 12, 3, 3), new(0x12, 12, 4, 3), new(0x1e, 12, 6, 2),
        new(0x15, 12, 7, 2), new(0x11, 12, 8, 2), new(0x1f, 12, 17, 1), new(0x1a, 12, 18, 1),
        new(0x19, 12, 19, 1), new(0x17, 12, 20, 1), new(0x16, 12, 21, 1), new(0x1a, 13, 0, 12),
        new(0x19, 13, 0, 13), new(0x18, 13, 0, 14), new(0x17, 13, 0, 15), new(0x16, 13, 1, 6),
        new(0x15, 13, 1, 7), new(0x14, 13, 2, 5), new(0x13, 13, 3, 4), new(0x12, 13, 5, 3),
        new(0x11, 13, 9, 2), new(0x10, 13, 10, 2), new(0x1f, 13, 22, 1), new(0x1e, 13, 23, 1),
        new(0x1d, 13, 24, 1), new(0x1c, 13, 25, 1), new(0x1b, 13, 26, 1), new(0x1f, 14, 0, 16),
        new(0x1e, 14, 0, 17), new(0x1d, 14, 0, 18), new(0x1c, 14, 0, 19), new(0x1b, 14, 0, 20),
        new(0x1a, 14, 0, 21), new(0x19, 14, 0, 22), new(0x18, 14, 0, 23), new(0x17, 14, 0, 24),
        new(0x16, 14, 0, 25), new(0x15, 14, 0, 26), new(0x14, 14, 0, 27), new(0x13, 14, 0, 28),
        new(0x12, 14, 0, 29), new(0x11, 14, 0, 30), new(0x10, 14, 0, 31), new(0x18, 15, 0, 32),
        new(0x17, 15, 0, 33), new(0x16, 15, 0, 34), new(0x15, 15, 0, 35), new(0x14, 15, 0, 36),
        new(0x13, 15, 0, 37), new(0x12, 15, 0, 38), new(0x11, 15, 0, 39), new(0x10, 15, 0, 40),
        new(0x1f, 15, 1, 8), new(0x1e, 15, 1, 9), new(0x1d, 15, 1, 10), new(0x1c, 15, 1, 11),
        new(0x1b, 15, 1, 12), new(0x1a, 15, 1, 13), new(0x19, 15, 1, 14), new(0x13, 16, 1, 15),
        new(0x12, 16, 1, 16), new(0x11, 16, 1, 17), new(0x10, 16, 1, 18), new(0x14, 16, 6, 3),
        new(0x1a, 16, 11, 2), new(0x19, 16, 12, 2), new(0x18, 16, 13, 2), new(0x17, 16, 14, 2),
        new(0x16, 16, 15, 2), new(0x15, 16, 16, 2), new(0x1f, 16, 27, 1), new(0x1e, 16, 28, 1),
        new(0x1d, 16, 29, 1), new(0x1c, 16, 30, 1), new(0x1b, 16, 31, 1),
    ];

    private static readonly byte[] ZigZag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];

    private static readonly double[,] IdctBasis = new double[8, 8];
    private static readonly double[,] IdctBasisTransposed = new double[8, 8];
    private static readonly VlcLut MbAddrIncLut = new(MbAddrInc, 11);
    private static readonly VlcLut MbTypeILut = new(MbTypeI, 2);
    private static readonly VlcLut MbTypePLut = new(MbTypeP, 6);
    private static readonly VlcLut MbTypeBLut = new(MbTypeB, 6);
    private static readonly VlcLut MotionCodeLut = new(MotionCode, 11);
    private static readonly VlcLut CodedBlockPatternLut = new(CodedBlockPattern, 9);
    private static readonly VlcLut DcSizeLumLut = new(DcSizeLum, 7);
    private static readonly VlcLut DcSizeChrLut = new(DcSizeChr, 8);
    private static readonly VlcLut DctCoeffLut = new(DctCoeff, 16);

    private readonly int[] _block = new int[64];
    private readonly int[] _pels = new int[64];
    private readonly double[,] _idctTmp = new double[8, 8];
    private readonly int[] _idctRows = new int[8];
    private readonly byte[] _prediction = new byte[2 * 3 * 256];
    private readonly int[] _dcPred = new int[3];
    private byte[] _data = [];
    private int _size;
    private int _bitPos;
    private M2Mpeg1PictureParameters _parameters;
    private M2Mpeg1Picture? _forward;
    private M2Mpeg1Picture? _backward;
    private int _pmvForwardX;
    private int _pmvForwardY;
    private int _pmvBackwardX;
    private int _pmvBackwardY;

    static M2Mpeg1VideoDecoder()
    {
        const double Pi = 3.14159265358979323846;
        for (int x = 0; x < 8; x++)
        {
            for (int u = 0; u < 8; u++)
            {
                double value = (u != 0 ? 0.5 : Math.Sqrt(0.125)) * Math.Cos((((2 * x) + 1) * u * Pi) / 16.0);
                IdctBasis[x, u] = value;
                IdctBasisTransposed[u, x] = value;
            }
        }
    }

    /// <summary>
    /// Decodes all slices of one picture into <paramref name="output"/>.
    /// </summary>
    /// <param name="data">Picture slice bytes (slice start codes through the terminating start code).</param>
    /// <param name="parameters">Picture-layer parameters from the MPEG unit registers.</param>
    /// <param name="output">Destination picture, already allocated to the coded dimensions.</param>
    /// <param name="forward">Optional forward reference picture.</param>
    /// <param name="backward">Optional backward reference picture.</param>
    /// <returns><see langword="null"/> on success; otherwise a bitstream error description.</returns>
    public string? Decode(
        byte[] data,
        M2Mpeg1PictureParameters parameters,
        M2Mpeg1Picture output,
        M2Mpeg1Picture? forward,
        M2Mpeg1Picture? backward)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(output);
        _data = data;
        _size = data.Length;
        _bitPos = 0;
        _parameters = parameters;
        _forward = forward;
        _backward = backward;
        return DecodeSlices(output);
    }

    /// <summary>Gets the bit offset reached by the decoder (diagnostic).</summary>
    public int BitPosition => _bitPos;

    private string? DecodeSlices(M2Mpeg1Picture output)
    {
        if (_parameters.PictureType < PictureTypeI || _parameters.PictureType > PictureTypeB)
        {
            return "unsupported picture type";
        }

        int mbWidth = _parameters.MbWidth;
        int mbHeight = _parameters.MbHeight;
        int mbCount = mbWidth * mbHeight;
        VlcLut mbTypeLut = _parameters.PictureType switch
        {
            PictureTypeI => MbTypeILut,
            PictureTypeP => MbTypePLut,
            _ => MbTypeBLut,
        };

        while (true)
        {
            int pos = (_bitPos + 7) >> 3;
            while (pos + 3 < _size && !(_data[pos] == 0 && _data[pos + 1] == 0 && _data[pos + 2] == 1))
            {
                pos++;
            }

            if (pos + 3 >= _size)
            {
                break;
            }

            byte code = _data[pos + 3];
            if (code < 0x01 || code > 0xaf)
            {
                break;
            }

            _bitPos = (pos + 4) * 8;
            int qscale = (int)GetBits(5);
            while (GetBits(1) != 0)
            {
                _ = GetBits(8);
            }

            int address = ((code - 1) * mbWidth) - 1;
            _dcPred[0] = 1024;
            _dcPred[1] = 1024;
            _dcPred[2] = 1024;
            _pmvForwardX = 0;
            _pmvForwardY = 0;
            _pmvBackwardX = 0;
            _pmvBackwardY = 0;
            bool first = true;
            bool previousIntra = false;
            byte mbType = 0;

            do
            {
                uint increment = 0;
                while (true)
                {
                    uint bits = PeekBits(11);
                    if (bits == 0x0f)
                    {
                        _bitPos += 11;
                    }
                    else if (bits == 0x08)
                    {
                        _bitPos += 11;
                        increment += 33;
                    }
                    else
                    {
                        int entry = MbAddrIncLut.Lookup(bits);
                        if (entry < 0)
                        {
                            return "bad macroblock address increment";
                        }

                        _bitPos += MbAddrIncLut.Length(entry);
                        increment += MbAddrInc[entry].A;
                        break;
                    }
                }

                if (!first && increment > 1 && _parameters.PictureType != PictureTypeI)
                {
                    if (_parameters.PictureType == PictureTypeP)
                    {
                        _pmvForwardX = 0;
                        _pmvForwardY = 0;
                    }

                    for (uint skip = 1; skip < increment; skip++)
                    {
                        int skipped = address + (int)skip;
                        if (skipped >= mbCount)
                        {
                            break;
                        }

                        if (_parameters.PictureType == PictureTypeP)
                        {
                            PredictMacroblock(output, skipped % mbWidth, skipped / mbWidth, true, false);
                        }
                        else
                        {
                            PredictMacroblock(
                                output,
                                skipped % mbWidth,
                                skipped / mbWidth,
                                (mbType & MbForward) != 0,
                                (mbType & MbBackward) != 0);
                        }
                    }

                    _dcPred[0] = 1024;
                    _dcPred[1] = 1024;
                    _dcPred[2] = 1024;
                    previousIntra = false;
                }

                first = false;
                address += (int)increment;
                if (address >= mbCount)
                {
                    break;
                }

                int mbx = address % mbWidth;
                int mby = address / mbWidth;
                int typeEntry = mbTypeLut.Lookup(PeekBits(mbTypeLut.Bits));
                if (typeEntry < 0)
                {
                    return "bad macroblock type";
                }

                _bitPos += mbTypeLut.Length(typeEntry);
                mbType = (byte)mbTypeLut.Value(typeEntry);

                if ((mbType & MbQuant) != 0)
                {
                    qscale = (int)GetBits(5);
                }

                if ((mbType & MbForward) != 0 && !DecodeMotionVector(ref _pmvForwardX, ref _pmvForwardY, _parameters.ForwardRSize))
                {
                    return "bad forward motion vector";
                }

                if ((mbType & MbBackward) != 0 && !DecodeMotionVector(ref _pmvBackwardX, ref _pmvBackwardY, _parameters.BackwardRSize))
                {
                    return "bad backward motion vector";
                }

                if ((mbType & MbIntra) != 0)
                {
                    _pmvForwardX = 0;
                    _pmvForwardY = 0;
                    _pmvBackwardX = 0;
                    _pmvBackwardY = 0;
                    if (!previousIntra)
                    {
                        _dcPred[0] = 1024;
                        _dcPred[1] = 1024;
                        _dcPred[2] = 1024;
                    }

                    previousIntra = true;
                    for (int b = 0; b < 6; b++)
                    {
                        int component = b < 4 ? 0 : b - 3;
                        if (!DecodeIntraBlock(component, _block, qscale))
                        {
                            return "bad intra block data";
                        }

                        AddBlock(output, mbx, mby, b, _block, true);
                    }
                }
                else
                {
                    previousIntra = false;
                    uint cbp = 0;
                    if ((mbType & MbPattern) != 0)
                    {
                        int patternEntry = CodedBlockPatternLut.Lookup(PeekBits(CodedBlockPatternLut.Bits));
                        if (patternEntry < 0)
                        {
                            return "bad coded block pattern";
                        }

                        _bitPos += CodedBlockPatternLut.Length(patternEntry);
                        cbp = CodedBlockPattern[patternEntry].A;
                    }

                    if (_parameters.PictureType == PictureTypeP)
                    {
                        if ((mbType & MbForward) == 0)
                        {
                            _pmvForwardX = 0;
                            _pmvForwardY = 0;
                        }

                        PredictMacroblock(output, mbx, mby, true, false);
                    }
                    else
                    {
                        PredictMacroblock(
                            output,
                            mbx,
                            mby,
                            (mbType & MbForward) != 0,
                            (mbType & MbBackward) != 0);
                    }

                    for (int b = 0; b < 6; b++)
                    {
                        if (((cbp >> (5 - b)) & 1) == 0)
                        {
                            continue;
                        }

                        if (!DecodeNonIntraBlock(_block, qscale))
                        {
                            return "bad non-intra block data";
                        }

                        AddBlock(output, mbx, mby, b, _block, false);
                    }
                }
            }
            while (!AtStartCode());
        }

        return null;
    }

    private uint PeekBits(int count)
    {
        int bytePos = _bitPos >> 3;
        ulong window = 0;
        if (bytePos + 8 <= _size)
        {
            window = ((ulong)_data[bytePos] << 56)
                | ((ulong)_data[bytePos + 1] << 48)
                | ((ulong)_data[bytePos + 2] << 40)
                | ((ulong)_data[bytePos + 3] << 32)
                | ((ulong)_data[bytePos + 4] << 24)
                | ((ulong)_data[bytePos + 5] << 16)
                | ((ulong)_data[bytePos + 6] << 8)
                | _data[bytePos + 7];
        }
        else
        {
            for (int i = 0; i < 8; i++)
            {
                byte value = bytePos + i < _size ? _data[bytePos + i] : (byte)0;
                window = (window << 8) | value;
            }
        }

        return (uint)((window << (_bitPos & 7)) >> (64 - count));
    }

    private uint GetBits(int count)
    {
        uint value = PeekBits(count);
        _bitPos += count;
        return value;
    }

    private bool AtStartCode()
    {
        return PeekBits(23) == 0 || (_bitPos >> 3) >= _size;
    }

    private bool DecodeIntraBlock(int component, int[] block, int qscale)
    {
        Array.Clear(block);
        VlcLut dcVlc = component != 0 ? DcSizeChrLut : DcSizeLumLut;
        int dcEntry = dcVlc.Lookup(PeekBits(dcVlc.Bits));
        if (dcEntry < 0)
        {
            return false;
        }

        _bitPos += dcVlc.Length(dcEntry);
        int size = dcVlc.Value(dcEntry);
        int diff = 0;
        if (size != 0)
        {
            diff = (int)GetBits(size);
            if ((diff & (1 << (size - 1))) == 0)
            {
                diff = diff - (1 << size) + 1;
            }
        }

        _dcPred[component] += diff * 8;
        block[0] = _dcPred[component];

        for (int i = 0; ;)
        {
            int run;
            int level;
            if (PeekBits(2) == 0x2)
            {
                _bitPos += 2;
                break;
            }
            else if (PeekBits(6) == 0x1)
            {
                _bitPos += 6;
                run = (int)GetBits(6);
                level = (int)GetBits(8);
                if (level == 0)
                {
                    level = (int)GetBits(8);
                }
                else if (level == 128)
                {
                    level = (int)GetBits(8) - 256;
                }
                else if (level > 128)
                {
                    level -= 256;
                }
            }
            else
            {
                int entry = DctCoeffLut.Lookup(PeekBits(16));
                if (entry < 0)
                {
                    return false;
                }

                _bitPos += DctCoeffLut.Length(entry);
                run = DctCoeff[entry].A;
                level = DctCoeff[entry].B;
                if (GetBits(1) != 0)
                {
                    level = -level;
                }
            }

            i += run + 1;
            if (i > 63)
            {
                return false;
            }

            int value = (2 * Math.Abs(level) * qscale * _parameters.IntraQuant[i]) / 16;
            if (value != 0 && (value & 1) == 0)
            {
                value--;
            }

            int signedValue = level < 0 ? -value : value;
            block[ZigZag[i]] = Math.Clamp(signedValue, -2048, 2047);
        }

        return true;
    }

    private bool DecodeNonIntraBlock(int[] block, int qscale)
    {
        Array.Clear(block);
        for (int i = -1; ;)
        {
            int run;
            int level;
            if (i >= 0 && PeekBits(2) == 0x2)
            {
                _bitPos += 2;
                break;
            }
            else if (i < 0 && PeekBits(1) == 0x1)
            {
                _bitPos += 1;
                run = 0;
                level = GetBits(1) != 0 ? -1 : 1;
            }
            else if (PeekBits(6) == 0x1)
            {
                _bitPos += 6;
                run = (int)GetBits(6);
                level = (int)GetBits(8);
                if (level == 0)
                {
                    level = (int)GetBits(8);
                }
                else if (level == 128)
                {
                    level = (int)GetBits(8) - 256;
                }
                else if (level > 128)
                {
                    level -= 256;
                }
            }
            else
            {
                int entry = DctCoeffLut.Lookup(PeekBits(16));
                if (entry < 0)
                {
                    return false;
                }

                _bitPos += DctCoeffLut.Length(entry);
                run = DctCoeff[entry].A;
                level = DctCoeff[entry].B;
                if (GetBits(1) != 0)
                {
                    level = -level;
                }
            }

            i += run + 1;
            if (i > 63 || level == 0)
            {
                return false;
            }

            int sign = level < 0 ? -1 : 1;
            int value = ((2 * level) + sign) * qscale * _parameters.NonIntraQuant[i] / 16;
            if ((value & 1) == 0)
            {
                value -= value > 0 ? 1 : value < 0 ? -1 : 0;
            }

            block[ZigZag[i]] = Math.Clamp(value, -2048, 2047);
        }

        return true;
    }

    private void AddBlock(M2Mpeg1Picture output, int mbx, int mby, int blockIndex, int[] block, bool intra)
    {
        InverseDct(block, _pels);
        byte[] plane;
        int stride;
        int offset;
        if (blockIndex < 4)
        {
            plane = output.Y;
            stride = output.Width;
            offset = (((mby * 16) + ((blockIndex >> 1) * 8)) * stride) + (mbx * 16) + ((blockIndex & 1) * 8);
        }
        else
        {
            plane = blockIndex == 4 ? output.Cb : output.Cr;
            stride = output.Width / 2;
            offset = ((mby * 8) * stride) + (mbx * 8);
        }

        for (int y = 0; y < 8; y++)
        {
            int row = offset + (y * stride);
            for (int x = 0; x < 8; x++)
            {
                int pel = _pels[(y * 8) + x];
                if (intra)
                {
                    plane[row + x] = (byte)Math.Clamp(pel, 0, 255);
                }
                else
                {
                    int value = plane[row + x] + Math.Clamp(pel, -256, 255);
                    plane[row + x] = (byte)Math.Clamp(value, 0, 255);
                }
            }
        }
    }

    private void InverseDct(int[] input, int[] output)
    {
        int rowCount = 0;
        for (int v = 0; v < 8; v++)
        {
            int rowBase = v * 8;
            int u = 0;
            while (u < 8 && input[rowBase + u] == 0)
            {
                u++;
            }

            if (u == 8)
            {
                continue;
            }

            _idctRows[rowCount++] = v;
            for (int x = 0; x < 8; x++)
            {
                double sum = 0;
                for (int k = u; k < 8; k++)
                {
                    int coefficient = input[rowBase + k];
                    if (coefficient != 0)
                    {
                        sum += IdctBasisTransposed[k, x] * coefficient;
                    }
                }

                _idctTmp[v, x] = sum;
            }
        }

        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                double sum = 0;
                for (int i = 0; i < rowCount; i++)
                {
                    int row = _idctRows[i];
                    sum += IdctBasis[y, row] * _idctTmp[row, x];
                }

                output[(y * 8) + x] = (int)Math.Floor(sum + 0.5);
            }
        }
    }

    private bool DecodeMotionVector(ref int x, ref int y, int rSize)
    {
        int f = 1 << rSize;
        if (!DecodeMotionComponent(ref x, rSize, f))
        {
            return false;
        }

        return DecodeMotionComponent(ref y, rSize, f);
    }

    private bool DecodeMotionComponent(ref int component, int rSize, int f)
    {
        int entry = MotionCodeLut.Lookup(PeekBits(MotionCodeLut.Bits));
        if (entry < 0)
        {
            return false;
        }

        _bitPos += MotionCodeLut.Length(entry);
        int code = MotionCode[entry].A;
        int delta = code;
        if (code != 0 && f != 1)
        {
            delta = ((code - 1) << rSize) + (int)GetBits(rSize) + 1;
        }

        if (MotionCode[entry].B != 0)
        {
            delta = -delta;
        }

        int value = component + delta;
        if (value > (16 * f) - 1)
        {
            value -= 32 * f;
        }
        else if (value < -16 * f)
        {
            value += 32 * f;
        }

        component = value;
        return true;
    }

    private void PredictMacroblock(M2Mpeg1Picture output, int mbx, int mby, bool useForward, bool useBackward)
    {
        int count = 0;
        for (int dir = 0; dir < 2; dir++)
        {
            if (!(dir != 0 ? useBackward : useForward))
            {
                continue;
            }

            M2Mpeg1Picture? reference = dir != 0 ? _backward : _forward;
            if (reference is null || reference.Width != output.Width || reference.Height != output.Height)
            {
                continue;
            }

            int mvx = dir != 0 ? _pmvBackwardX : _pmvForwardX;
            int mvy = dir != 0 ? _pmvBackwardY : _pmvForwardY;
            bool fullPel = dir != 0 ? _parameters.BackwardFullPel : _parameters.ForwardFullPel;
            if (fullPel)
            {
                mvx *= 2;
                mvy *= 2;
            }

            int cw = output.Width / 2;
            int ch = output.Height / 2;
            int baseOffset = count * 3 * 256;
            PredictBlock(reference.Y, reference.Width, reference.Height, mbx * 16, mby * 16, mvx, mvy, 16, _prediction.AsSpan(baseOffset, 256));
            PredictBlock(reference.Cb, cw, ch, mbx * 8, mby * 8, mvx / 2, mvy / 2, 8, _prediction.AsSpan(baseOffset + 256, 64));
            PredictBlock(reference.Cr, cw, ch, mbx * 8, mby * 8, mvx / 2, mvy / 2, 8, _prediction.AsSpan(baseOffset + 512, 64));
            count++;
        }

        for (int plane = 0; plane < 3; plane++)
        {
            int size = plane != 0 ? 8 : 16;
            int stride = plane != 0 ? output.Width / 2 : output.Width;
            byte[] destination = plane == 0 ? output.Y : plane == 1 ? output.Cb : output.Cr;
            int offset = ((mby * size) * stride) + (mbx * size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte value = 0;
                    if (count == 2)
                    {
                        int p0 = _prediction[(plane * 256) + (y * size) + x];
                        int p1 = _prediction[((3 + plane) * 256) + (y * size) + x];
                        value = (byte)((p0 + p1 + 1) >> 1);
                    }
                    else if (count == 1)
                    {
                        value = _prediction[(plane * 256) + (y * size) + x];
                    }

                    destination[offset + (y * stride) + x] = value;
                }
            }
        }
    }

    private static void PredictBlock(
        byte[] reference,
        int width,
        int height,
        int x,
        int y,
        int mvx,
        int mvy,
        int size,
        Span<byte> destination)
    {
        int sx = x + (mvx >> 1);
        int sy = y + (mvy >> 1);
        bool hx = (mvx & 1) != 0;
        bool hy = (mvy & 1) != 0;

        if (sx >= 0 && sy >= 0 && sx + size + (hx ? 1 : 0) <= width && sy + size + (hy ? 1 : 0) <= height)
        {
            int sourceOffset = (sy * width) + sx;
            for (int j = 0; j < size; j++)
            {
                int src = sourceOffset + (j * width);
                int dst = j * size;
                if (hx && hy)
                {
                    for (int i = 0; i < size; i++)
                    {
                        destination[dst + i] = (byte)((reference[src + i] + reference[src + i + 1] + reference[src + width + i] + reference[src + width + i + 1] + 2) >> 2);
                    }
                }
                else if (hx)
                {
                    for (int i = 0; i < size; i++)
                    {
                        destination[dst + i] = (byte)((reference[src + i] + reference[src + i + 1] + 1) >> 1);
                    }
                }
                else if (hy)
                {
                    for (int i = 0; i < size; i++)
                    {
                        destination[dst + i] = (byte)((reference[src + i] + reference[src + width + i] + 1) >> 1);
                    }
                }
                else
                {
                    for (int i = 0; i < size; i++)
                    {
                        destination[dst + i] = reference[src + i];
                    }
                }
            }

            return;
        }

        for (int j = 0; j < size; j++)
        {
            for (int i = 0; i < size; i++)
            {
                int px = sx + i;
                int py = sy + j;
                int value;
                if (hx && hy)
                {
                    value = (Sample(reference, width, height, px, py)
                        + Sample(reference, width, height, px + 1, py)
                        + Sample(reference, width, height, px, py + 1)
                        + Sample(reference, width, height, px + 1, py + 1) + 2) >> 2;
                }
                else if (hx)
                {
                    value = (Sample(reference, width, height, px, py)
                        + Sample(reference, width, height, px + 1, py) + 1) >> 1;
                }
                else if (hy)
                {
                    value = (Sample(reference, width, height, px, py)
                        + Sample(reference, width, height, px, py + 1) + 1) >> 1;
                }
                else
                {
                    value = Sample(reference, width, height, px, py);
                }

                destination[(j * size) + i] = (byte)value;
            }
        }
    }

    private static int Sample(byte[] reference, int width, int height, int x, int y)
    {
        x = Math.Clamp(x, 0, width - 1);
        y = Math.Clamp(y, 0, height - 1);
        return reference[(y * width) + x];
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct VlcEntry
    {
        public VlcEntry(ushort code, byte length, byte a, byte b = 0)
        {
            Code = code;
            Length = length;
            A = a;
            B = b;
        }

        public ushort Code { get; }

        public byte Length { get; }

        public byte A { get; }

        public byte B { get; }
    }

    private sealed class VlcLut
    {
        private readonly ushort[] _lut;
        private readonly VlcEntry[] _entries;

        public VlcLut(VlcEntry[] entries, int bits)
        {
            _entries = entries;
            Bits = bits;
            _lut = new ushort[1 << bits];
            for (int i = 0; i < entries.Length; i++)
            {
                VlcEntry entry = entries[i];
                int shift = bits - entry.Length;
                int start = entry.Code << shift;
                int count = 1 << shift;
                for (int j = 0; j < count; j++)
                {
                    _lut[start + j] = (ushort)((entry.Length << 8) | i);
                }
            }
        }

        public int Bits { get; }

        public int Lookup(uint bits)
        {
            int value = _lut[bits & (uint)(_lut.Length - 1)];
            return value == 0 ? -1 : value & 0xff;
        }

        public int Length(int index)
        {
            return _entries[index].Length;
        }

        public int Value(int index)
        {
            return _entries[index].A;
        }
    }
}
