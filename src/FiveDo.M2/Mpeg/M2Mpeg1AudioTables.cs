using System;
using System.Numerics;

namespace FiveDo.M2.Mpeg;

/// <summary>
/// One Layer II bit-allocation entry: quantizer levels, codeword width and
/// requantization coefficients for a (subband, allocation) pair.
/// </summary>
internal readonly struct M2MpegAllocation
{
    /// <summary>Initializes an allocation entry for the given number of quantization levels.</summary>
    /// <param name="levels">Number of quantization levels, or zero for an unused subband.</param>
    public M2MpegAllocation(ushort levels)
    {
        Levels = levels;
        if (levels == 0)
        {
            Bits = 0;
            MsBit = 0;
            QuantClass = 0;
            Grouped = false;
            return;
        }

        int msBit = 31 - BitOperations.LeadingZeroCount((uint)(levels - 1));
        MsBit = (byte)msBit;
        Grouped = levels is 3 or 5 or 9;
        Bits = (byte)(Grouped ? levels switch
        {
            3 => 5,
            5 => 7,
            _ => 10,
        } : msBit + 1);
        QuantClass = GetQuantClass(levels);
    }

    /// <summary>Gets the number of quantization levels (zero for silence).</summary>
    public ushort Levels { get; }

    /// <summary>Gets the number of bits for one codeword (three grouped samples or one ungrouped sample).</summary>
    public byte Bits { get; }

    /// <summary>Gets the number of fractional bits in an ungrouped sample code.</summary>
    public byte MsBit { get; }

    /// <summary>Gets the requantization coefficient class index.</summary>
    public byte QuantClass { get; }

    /// <summary>Gets a value indicating whether three samples share one grouped codeword.</summary>
    public bool Grouped { get; }

    private static byte GetQuantClass(ushort levels)
    {
        return levels switch
        {
            3 => 0,
            5 => 1,
            7 => 2,
            9 => 3,
            15 => 4,
            31 => 5,
            63 => 6,
            127 => 7,
            255 => 8,
            511 => 9,
            1023 => 10,
            2047 => 11,
            4095 => 12,
            8191 => 13,
            16383 => 14,
            32767 => 15,
            65535 => 16,
            _ => throw new InvalidOperationException(
                FormattableString.Invariant($"Unsupported MPEG Layer II quantization level count {levels}.")),
        };
    }
}

/// <summary>Layer II bit-allocation table (ISO/IEC 11172-3 Table B.2a-d).</summary>
internal sealed class M2MpegAllocationTable
{
    /// <summary>Initializes a bit-allocation table.</summary>
    /// <param name="sblimit">First subband that is never allocated bits.</param>
    /// <param name="nbal">Allocation field width in bits for each subband.</param>
    /// <param name="rows">Allocation entries indexed by subband and allocation value.</param>
    public M2MpegAllocationTable(int sblimit, int[] nbal, M2MpegAllocation[][] rows)
    {
        Sblimit = sblimit;
        Nbal = nbal;
        Rows = rows;
    }

    /// <summary>Gets the first subband that is never allocated bits.</summary>
    public int Sblimit { get; }

    /// <summary>Gets the allocation field width for each subband.</summary>
    public int[] Nbal { get; }

    /// <summary>Gets allocation entries indexed by subband and allocation value.</summary>
    public M2MpegAllocation[][] Rows { get; }
}

/// <summary>
/// ISO/IEC 11172-3 Layer II constants: allocation tables, quantization
/// coefficients, scalefactors and the synthesis filter bank coefficients.
/// </summary>
/// <remarks>
/// All tables are standard normative values from ISO/IEC 11172-3 Annex B
/// (Tables B.1, B.2a-d, B.3 and B.4) and the synthesis matrix formula of
/// clause 2.4.3.3.
/// </remarks>
internal static class M2Mpeg1AudioTables
{
    private static readonly ushort[] LevelsA =
    [
        0, 3, 7, 15, 31, 63, 127, 255, 511, 1023, 2047, 4095, 8191, 16383, 32767, 65535,
    ];

    private static readonly ushort[] LevelsB =
    [
        0, 3, 5, 7, 9, 15, 31, 63, 127, 255, 511, 1023, 2047, 4095, 8191, 65535,
    ];

    private static readonly ushort[] LevelsC =
    [
        0, 3, 5, 7, 9, 15, 31, 65535,
    ];

    private static readonly ushort[] LevelsD =
    [
        0, 3, 5, 65535,
    ];

    private static readonly ushort[] LevelsE =
    [
        0, 3, 5, 9, 15, 31, 63, 127, 255, 511, 1023, 2047, 4095, 8191, 16383, 32767,
    ];

    private static readonly ushort[] LevelsF =
    [
        0, 3, 5, 9, 15, 31, 63, 127,
    ];

    private static readonly ushort[] LevelsZero = [0];

    /// <summary>Layer II quantization C constants indexed by class (Table B.4).</summary>
    public static readonly double[] C =
    [
        1.33333333333,
        1.60000000000,
        1.14285714286,
        1.77777777777,
        1.06666666666,
        1.03225806452,
        1.01587301587,
        1.00787401575,
        1.00392156863,
        1.00195694716,
        1.00097751711,
        1.00048851979,
        1.00024420024,
        1.00012208522,
        1.00006103888,
        1.00003051851,
        1.00001525902,
    ];

    /// <summary>Layer II quantization D constants indexed by class (Table B.4).</summary>
    public static readonly double[] D =
    [
        0.5,
        0.5,
        0.25,
        0.5,
        0.125,
        0.0625,
        0.03125,
        0.015625,
        0.0078125,
        0.00390625,
        0.001953125,
        0.0009765625,
        0.00048828125,
        0.00024414063,
        0.00012207031,
        0.00006103516,
        0.00003051758,
    ];

    /// <summary>Gets the four MPEG-1 Layer II bit-allocation tables (B.2a-d).</summary>
    public static readonly M2MpegAllocationTable[] AllocationTables =
    [
        CreateTable(
            27,
            (3, 4, LevelsA),
            (8, 4, LevelsB),
            (12, 3, LevelsC),
            (4, 2, LevelsD),
            (5, 0, LevelsZero)),
        CreateTable(
            30,
            (3, 4, LevelsA),
            (8, 4, LevelsB),
            (12, 3, LevelsC),
            (7, 2, LevelsD),
            (2, 0, LevelsZero)),
        CreateTable(
            8,
            (2, 4, LevelsE),
            (6, 3, LevelsF),
            (24, 0, LevelsZero)),
        CreateTable(
            12,
            (2, 4, LevelsE),
            (10, 3, LevelsF),
            (20, 0, LevelsZero)),
    ];

    /// <summary>Gets the 64 Layer I/II scalefactors (Table B.1); index 63 is undefined.</summary>
    public static readonly double[] Scalefactors = CreateScalefactors();

    /// <summary>
    /// Gets the synthesis matrix N[i][k] flattened as 64 rows of 32
    /// coefficients: cos((16 + i)(2k + 1) pi / 64).
    /// </summary>
    public static readonly double[] Matrix = CreateMatrix();

    /// <summary>Gets the 257 unique window coefficients (indices 0-256), scaled by 1/65536.</summary>
    private static readonly int[] WindowHalf =
    [
        0, -1, -1, -1, -1, -1, -1, -2, -2, -2, -2, -3, -3, -4, -4, -5,
        -5, -6, -7, -7, -8, -9, -10, -11, -13, -14, -16, -17, -19, -21, -24, -26,
        -29, -31, -35, -38, -41, -45, -49, -53, -58, -63, -68, -73, -79, -85, -91, -97,
        -104, -111, -117, -125, -132, -139, -147, -154, -161, -169, -176, -183, -190, -196, -202, -208,
        213, 218, 222, 225, 227, 228, 228, 227, 224, 221, 215, 208, 200, 189, 177, 163,
        146, 127, 106, 83, 57, 29, -2, -36, -72, -111, -153, -197, -244, -294, -347, -401,
        -459, -519, -581, -645, -711, -779, -848, -919, -991, -1064, -1137, -1210, -1283, -1356, -1428, -1498,
        -1567, -1634, -1698, -1759, -1817, -1870, -1919, -1962, -2001, -2032, -2057, -2075, -2085, -2087, -2080, -2063,
        2037, 2000, 1952, 1893, 1822, 1739, 1644, 1535, 1414, 1280, 1131, 970, 794, 605, 402, 185,
        -45, -288, -545, -814, -1095, -1388, -1692, -2006, -2330, -2663, -3004, -3351, -3705, -4063, -4425, -4788,
        -5153, -5517, -5879, -6237, -6589, -6935, -7271, -7597, -7910, -8209, -8491, -8755, -8998, -9219, -9416, -9585,
        -9727, -9838, -9916, -9959, -9966, -9935, -9863, -9750, -9592, -9389, -9139, -8840, -8492, -8092, -7640, -7134,
        6574, 5959, 5288, 4561, 3776, 2935, 2037, 1082, 70, -998, -2122, -3300, -4533, -5818, -7154, -8540,
        -9975, -11455, -12980, -14548, -16155, -17799, -19478, -21189, -22929, -24694, -26482, -28289, -30112, -31947, -33791, -35640,
        -37489, -39336, -41176, -43006, -44821, -46617, -48390, -50137, -51853, -53534, -55178, -56778, -58333, -59838, -61289, -62684,
        -64019, -65290, -66494, -67629, -68692, -69679, -70590, -71420, -72169, -72835, -73415, -73908, -74313, -74630, -74856, -74992,
        75038,
    ];

    /// <summary>
    /// Gets the 512 ISO/IEC 11172-3 synthesis window coefficients (Table B.3),
    /// reconstructed from the standard 16-bit fixed-point values.
    /// </summary>
    public static readonly double[] Window = CreateWindow();

    private static M2MpegAllocationTable CreateTable(
        int sblimit,
        params (int Count, int Nbal, ushort[] Levels)[] segments)
    {
        var nbal = new int[32];
        var rows = new M2MpegAllocation[32][];
        int sb = 0;
        foreach ((int count, int width, ushort[] levels) in segments)
        {
            for (int i = 0; i < count; i++, sb++)
            {
                nbal[sb] = width;
                var entries = new M2MpegAllocation[16];
                for (int allocation = 0; allocation < entries.Length; allocation++)
                {
                    ushort levelCount = allocation < levels.Length ? levels[allocation] : (ushort)0;
                    entries[allocation] = new M2MpegAllocation(levelCount);
                }

                rows[sb] = entries;
            }
        }

        return new M2MpegAllocationTable(sblimit, nbal, rows);
    }

    private static double[] CreateScalefactors()
    {
        var values = new double[64];
        for (int i = 0; i < 63; i++)
        {
            values[i] = Math.Pow(2.0, (3.0 - i) / 3.0);
        }

        // Index 63 is undefined by Table B.1; treat it as silence like the M2 decoder.
        values[63] = 1e-20;
        return values;
    }

    private static double[] CreateMatrix()
    {
        var matrix = new double[64 * 32];
        for (int i = 0; i < 64; i++)
        {
            for (int k = 0; k < 32; k++)
            {
                matrix[(i * 32) + k] = Math.Cos((16 + i) * ((2 * k) + 1) * Math.PI / 64.0);
            }
        }

        return matrix;
    }

    private static double[] CreateWindow()
    {
        var window = new double[512];
        for (int i = 0; i <= 256; i++)
        {
            window[i] = WindowHalf[i] / 65536.0;
        }

        for (int i = 1; i < 256; i++)
        {
            // The standard table repeats the three 64-sample boundary values
            // (indices 64, 128 and 192) with the same sign.
            window[512 - i] = i % 64 == 0 ? window[i] : -window[i];
        }

        return window;
    }
}
