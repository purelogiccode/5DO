using System;

namespace FiveDo.M2.Mpeg;

/// <summary>
/// Pure C# MPEG-1 Layer II (ISO/IEC 11172-3) audio frame decoder.
/// </summary>
/// <remarks>
/// Decodes one MPEG-1 Layer II frame at a time to interleaved 16-bit PCM. It
/// supports 32/44.1/48 kHz streams, mono/stereo/dual-channel/joint-stereo
/// (intensity stereo) modes, all four Layer II allocation tables, CRC-protected
/// frames, grouped codewords, scalefactor selection and the 32-band
/// polyphase synthesis filter bank. The decoder keeps the synthesis filter
/// history across frames; call <see cref="Reset"/> to clear it.
/// </remarks>
internal sealed class M2Mpeg1AudioDecoder
{
    /// <summary>Number of PCM samples per channel in one Layer II frame.</summary>
    public const int SamplesPerChannel = 1152;

    private const int MaxSubbands = 32;
    private const int SlotsPerFrame = 36;

    private static readonly int[] BitrateTable =
    [
        0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0,
    ];

    private static readonly int[] SampleRateTable = [44100, 48000, 32000, 0];

    private readonly M2MpegAllocation[][] _allocations =
    [
        new M2MpegAllocation[MaxSubbands],
        new M2MpegAllocation[MaxSubbands],
    ];

    private readonly byte[][] _scfsi =
    [
        new byte[MaxSubbands],
        new byte[MaxSubbands],
    ];

    private readonly byte[][] _scaleIndexes =
    [
        new byte[MaxSubbands * 3],
        new byte[MaxSubbands * 3],
    ];

    private readonly ushort[][] _codes =
    [
        new ushort[MaxSubbands * 3],
        new ushort[MaxSubbands * 3],
    ];

    private readonly double[][] _subbandSamples =
    [
        new double[SlotsPerFrame * MaxSubbands],
        new double[SlotsPerFrame * MaxSubbands],
    ];

    private readonly double[][] _history =
    [
        new double[1024],
        new double[1024],
    ];

    private readonly double[] _v = new double[64];
    private readonly double[] _u = new double[512];

    /// <summary>Gets the sample rate in hertz of the last decoded frame.</summary>
    public int SampleRate { get; private set; }

    /// <summary>Gets the number of channels (1 or 2) of the last decoded frame.</summary>
    public int ChannelCount { get; private set; }

    /// <summary>Gets the total bitrate in kbit/s of the last decoded frame.</summary>
    public int BitrateKbps { get; private set; }

    /// <summary>Gets the channel mode of the last decoded frame (0 stereo, 1 joint, 2 dual, 3 mono).</summary>
    public int ChannelMode { get; private set; }

    /// <summary>Gets the first joint-stereo intensity subband of the last decoded frame.</summary>
    public int Bound { get; private set; }

    /// <summary>Gets a value indicating whether the last decoded frame carried a CRC word.</summary>
    public bool HasCrc { get; private set; }

    /// <summary>Gets the byte length of the last decoded frame.</summary>
    public int FrameByteCount { get; private set; }

    /// <summary>Gets the number of frames decoded since construction or <see cref="Reset"/>.</summary>
    public long DecodedFrameCount { get; private set; }

    /// <summary>Clears synthesis filter history and frame counters.</summary>
    public void Reset()
    {
        Array.Clear(_history[0]);
        Array.Clear(_history[1]);
        SampleRate = 0;
        ChannelCount = 0;
        BitrateKbps = 0;
        ChannelMode = 0;
        Bound = 0;
        HasCrc = false;
        FrameByteCount = 0;
        DecodedFrameCount = 0;
    }

    /// <summary>Attempts to decode one MPEG-1 Layer II frame from the start of <paramref name="data"/>.</summary>
    /// <param name="data">Input bytes beginning with an MPEG audio frame header.</param>
    /// <param name="pcm">Destination for interleaved 16-bit PCM samples.</param>
    /// <param name="bytesConsumed">Receives the frame byte length on success, or zero on failure.</param>
    /// <returns><see langword="true"/> when a complete frame was decoded.</returns>
    public bool TryDecodeFrame(ReadOnlySpan<byte> data, Span<short> pcm, out int bytesConsumed)
    {
        bytesConsumed = 0;
        if (!TryParseHeader(data, out FrameHeader header))
        {
            return false;
        }

        int requiredSamples = SamplesPerChannel * header.Channels;
        if (pcm.Length < requiredSamples)
        {
            return false;
        }

        ReadOnlySpan<byte> frame = data[..header.FrameBytes];
        int sideInfoOffset = 4 + (header.HasCrc ? 2 : 0);
        var reader = new BitReader(frame, sideInfoOffset * 8);
        M2MpegAllocationTable table = M2Mpeg1AudioTables.AllocationTables[header.TableIndex];
        int bound = header.Mode == 1
            ? Math.Min(4 * (header.ModeExtension + 1), table.Sblimit)
            : table.Sblimit;

        ClearFrameScratch(header.Channels);
        if (!ParseAllocations(ref reader, header, table, bound))
        {
            return false;
        }

        if (!ParseScaleFactors(ref reader, header, table))
        {
            return false;
        }

        if (!ParseSubbandSamples(ref reader, header, table, bound))
        {
            return false;
        }

        SampleRate = header.SampleRate;
        ChannelCount = header.Channels;
        BitrateKbps = header.BitrateKbps;
        ChannelMode = header.Mode;
        Bound = bound;
        HasCrc = header.HasCrc;
        FrameByteCount = header.FrameBytes;

        for (int slot = 0; slot < SlotsPerFrame; slot++)
        {
            for (int channel = 0; channel < header.Channels; channel++)
            {
                SynthesizeSlot(channel, slot, header.Channels, pcm);
            }
        }

        DecodedFrameCount++;
        bytesConsumed = header.FrameBytes;
        return true;
    }

    private void ClearFrameScratch(int channels)
    {
        for (int channel = 0; channel < channels; channel++)
        {
            Array.Clear(_allocations[channel]);
            Array.Clear(_codes[channel]);
            Array.Clear(_subbandSamples[channel]);
        }
    }

    private bool ParseAllocations(
        ref BitReader reader,
        in FrameHeader header,
        M2MpegAllocationTable table,
        int bound)
    {
        for (int sb = 0; sb < bound; sb++)
        {
            for (int channel = 0; channel < header.Channels; channel++)
            {
                if (!reader.TryRead(table.Nbal[sb], out int allocation))
                {
                    return false;
                }

                _allocations[channel][sb] = table.Rows[sb][allocation];
            }
        }

        if (header.Mode == 1)
        {
            for (int sb = bound; sb < table.Sblimit; sb++)
            {
                if (!reader.TryRead(table.Nbal[sb], out int allocation))
                {
                    return false;
                }

                M2MpegAllocation entry = table.Rows[sb][allocation];
                _allocations[0][sb] = entry;
                _allocations[1][sb] = entry;
            }
        }

        return true;
    }

    private bool ParseScaleFactors(
        ref BitReader reader,
        in FrameHeader header,
        M2MpegAllocationTable table)
    {
        for (int sb = 0; sb < table.Sblimit; sb++)
        {
            for (int channel = 0; channel < header.Channels; channel++)
            {
                if (_allocations[channel][sb].Levels == 0)
                {
                    continue;
                }

                if (!reader.TryRead(2, out int scfsi))
                {
                    return false;
                }

                _scfsi[channel][sb] = (byte)scfsi;
            }
        }

        for (int sb = 0; sb < table.Sblimit; sb++)
        {
            for (int channel = 0; channel < header.Channels; channel++)
            {
                if (_allocations[channel][sb].Levels == 0)
                {
                    continue;
                }

                byte[] indexes = _scaleIndexes[channel];
                int baseIndex = sb * 3;
                switch (_scfsi[channel][sb])
                {
                    case 0:
                        if (!reader.TryRead(6, out int s0)
                            || !reader.TryRead(6, out int s1)
                            || !reader.TryRead(6, out int s2))
                        {
                            return false;
                        }

                        indexes[baseIndex] = (byte)s0;
                        indexes[baseIndex + 1] = (byte)s1;
                        indexes[baseIndex + 2] = (byte)s2;
                        break;
                    case 1:
                        if (!reader.TryRead(6, out int first)
                            || !reader.TryRead(6, out int second))
                        {
                            return false;
                        }

                        indexes[baseIndex] = (byte)first;
                        indexes[baseIndex + 1] = (byte)first;
                        indexes[baseIndex + 2] = (byte)second;
                        break;
                    case 2:
                        if (!reader.TryRead(6, out int shared))
                        {
                            return false;
                        }

                        indexes[baseIndex] = (byte)shared;
                        indexes[baseIndex + 1] = (byte)shared;
                        indexes[baseIndex + 2] = (byte)shared;
                        break;
                    default:
                        if (!reader.TryRead(6, out int early)
                            || !reader.TryRead(6, out int late))
                        {
                            return false;
                        }

                        indexes[baseIndex] = (byte)early;
                        indexes[baseIndex + 1] = (byte)late;
                        indexes[baseIndex + 2] = (byte)late;
                        break;
                }
            }
        }

        return true;
    }

    private bool ParseSubbandSamples(
        ref BitReader reader,
        in FrameHeader header,
        M2MpegAllocationTable table,
        int bound)
    {
        for (int granule = 0; granule < 12; granule++)
        {
            for (int sb = 0; sb < bound; sb++)
            {
                for (int channel = 0; channel < header.Channels; channel++)
                {
                    ushort[] codes = _codes[channel];
                    int codeIndex = sb * 3;
                    if (!TryReadBandCodes(
                        ref reader,
                        _allocations[channel][sb],
                        out ushort s0,
                        out ushort s1,
                        out ushort s2))
                    {
                        return false;
                    }

                    codes[codeIndex] = s0;
                    codes[codeIndex + 1] = s1;
                    codes[codeIndex + 2] = s2;
                }
            }

            if (header.Mode == 1)
            {
                for (int sb = bound; sb < table.Sblimit; sb++)
                {
                    if (!TryReadBandCodes(
                        ref reader,
                        _allocations[0][sb],
                        out ushort s0,
                        out ushort s1,
                        out ushort s2))
                    {
                        return false;
                    }

                    int codeIndex = sb * 3;
                    _codes[0][codeIndex] = s0;
                    _codes[0][codeIndex + 1] = s1;
                    _codes[0][codeIndex + 2] = s2;
                    _codes[1][codeIndex] = s0;
                    _codes[1][codeIndex + 1] = s1;
                    _codes[1][codeIndex + 2] = s2;
                }
            }

            RequantizeGranule(header.Channels, table, granule);
        }

        return true;
    }

    private void RequantizeGranule(int channels, M2MpegAllocationTable table, int granule)
    {
        int part = granule >> 2;
        for (int channel = 0; channel < channels; channel++)
        {
            double[] subbandSamples = _subbandSamples[channel];
            ushort[] codes = _codes[channel];
            byte[] scaleIndexes = _scaleIndexes[channel];
            M2MpegAllocation[] allocations = _allocations[channel];
            for (int sb = 0; sb < table.Sblimit; sb++)
            {
                M2MpegAllocation allocation = allocations[sb];
                if (allocation.Levels == 0)
                {
                    continue;
                }

                double scale = M2Mpeg1AudioTables.Scalefactors[scaleIndexes[(sb * 3) + part]]
                    * M2Mpeg1AudioTables.C[allocation.QuantClass];
                double offset = M2Mpeg1AudioTables.D[allocation.QuantClass];
                int msBit = allocation.MsBit;
                double fractionStep = 1.0 / (1 << msBit);
                int codeIndex = sb * 3;
                for (int sample = 0; sample < 3; sample++)
                {
                    int code = codes[codeIndex + sample];
                    double fraction = (code >> msBit) == 0 ? -1.0 : 0.0;
                    fraction += (code & ((1 << msBit) - 1)) * fractionStep;
                    int slot = (granule * 3) + sample;
                    subbandSamples[(slot * MaxSubbands) + sb] = scale * (fraction + offset);
                }
            }
        }
    }

    private void SynthesizeSlot(int channel, int slot, int channels, Span<short> pcm)
    {
        double[] history = _history[channel];
        double[] subbandSamples = _subbandSamples[channel];
        int sourceBase = slot * MaxSubbands;
        double[] matrix = M2Mpeg1AudioTables.Matrix;
        for (int i = 0; i < 64; i++)
        {
            double sum = 0;
            int matrixBase = i * 32;
            for (int k = 0; k < MaxSubbands; k++)
            {
                sum += subbandSamples[sourceBase + k] * matrix[matrixBase + k];
            }

            _v[i] = sum;
        }

        Array.Copy(history, 0, history, 64, history.Length - 64);
        Array.Copy(_v, 0, history, 0, 64);
        double[] u = _u;
        for (int i = 0; i < 8; i++)
        {
            int historyBase = i * 128;
            int uBase = i * 64;
            for (int j = 0; j < 32; j++)
            {
                u[uBase + j] = history[historyBase + j];
                u[uBase + 32 + j] = history[historyBase + 96 + j];
            }
        }

        double[] window = M2Mpeg1AudioTables.Window;
        int sampleBase = slot * 32;
        for (int j = 0; j < 32; j++)
        {
            double sum = 0;
            for (int i = 0; i < 16; i++)
            {
                int index = j + (i * 32);
                sum += u[index] * window[index];
            }

            int value = (int)Math.Round(sum * 32768.0);
            value = Math.Clamp(value, short.MinValue, short.MaxValue);
            pcm[((sampleBase + j) * channels) + channel] = (short)value;
        }
    }

    private static bool TryReadBandCodes(
        ref BitReader reader,
        in M2MpegAllocation allocation,
        out ushort s0,
        out ushort s1,
        out ushort s2)
    {
        if (allocation.Levels == 0)
        {
            s0 = 0;
            s1 = 0;
            s2 = 0;
            return true;
        }

        if (allocation.Grouped)
        {
            if (!reader.TryRead(allocation.Bits, out int code))
            {
                s0 = 0;
                s1 = 0;
                s2 = 0;
                return false;
            }

            int levels = allocation.Levels;
            s0 = (ushort)(code % levels);
            code /= levels;
            s1 = (ushort)(code % levels);
            code /= levels;
            s2 = (ushort)(code % levels);
            return true;
        }

        if (!reader.TryRead(allocation.Bits, out int first)
            || !reader.TryRead(allocation.Bits, out int second)
            || !reader.TryRead(allocation.Bits, out int third))
        {
            s0 = 0;
            s1 = 0;
            s2 = 0;
            return false;
        }

        s0 = (ushort)first;
        s1 = (ushort)second;
        s2 = (ushort)third;
        return true;
    }

    private static bool TryParseHeader(ReadOnlySpan<byte> data, out FrameHeader header)
    {
        header = default;
        if (data.Length < 4)
        {
            return false;
        }

        uint word = ((uint)data[0] << 24)
            | ((uint)data[1] << 16)
            | ((uint)data[2] << 8)
            | data[3];
        if ((word & 0xFFE0_0000u) != 0xFFE0_0000u)
        {
            return false;
        }

        if (((word >> 19) & 3) != 3 || ((word >> 17) & 3) != 2)
        {
            return false;
        }

        int bitrateIndex = (int)((word >> 12) & 0xF);
        int sampleRateIndex = (int)((word >> 10) & 3);
        int bitrateKbps = BitrateTable[bitrateIndex];
        int sampleRate = SampleRateTable[sampleRateIndex];
        if (bitrateKbps == 0 || sampleRate == 0)
        {
            return false;
        }

        int mode = (int)((word >> 6) & 3);
        int modeExtension = (int)((word >> 4) & 3);
        int channels = mode == 3 ? 1 : 2;
        int bitratePerChannel = bitrateKbps >> (channels - 1);
        if (channels == 1)
        {
            if (bitrateKbps > 192)
            {
                return false;
            }
        }
        else if (bitratePerChannel <= 48 && bitratePerChannel != 32 && bitratePerChannel != 48)
        {
            return false;
        }

        int tableIndex = SelectTable(bitratePerChannel, sampleRate);
        int frameBytes = (144 * bitrateKbps * 1000 / sampleRate)
            + (int)((word >> 9) & 1);
        if (frameBytes < 4 || data.Length < frameBytes)
        {
            return false;
        }

        header = new FrameHeader(
            sampleRate,
            channels,
            bitrateKbps,
            mode,
            modeExtension,
            tableIndex,
            ((word >> 16) & 1) == 0,
            frameBytes);
        return true;
    }

    private static int SelectTable(int bitratePerChannel, int sampleRate)
    {
        if (bitratePerChannel <= 48)
        {
            return sampleRate == 32000 ? 3 : 2;
        }

        return sampleRate != 48000 && bitratePerChannel >= 96 ? 1 : 0;
    }

    private readonly struct FrameHeader
    {
        public FrameHeader(
            int sampleRate,
            int channels,
            int bitrateKbps,
            int mode,
            int modeExtension,
            int tableIndex,
            bool hasCrc,
            int frameBytes)
        {
            SampleRate = sampleRate;
            Channels = channels;
            BitrateKbps = bitrateKbps;
            Mode = mode;
            ModeExtension = modeExtension;
            TableIndex = tableIndex;
            HasCrc = hasCrc;
            FrameBytes = frameBytes;
        }

        public int SampleRate { get; }

        public int Channels { get; }

        public int BitrateKbps { get; }

        public int Mode { get; }

        public int ModeExtension { get; }

        public int TableIndex { get; }

        public bool HasCrc { get; }

        public int FrameBytes { get; }
    }

    private ref struct BitReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly int _bitLength;
        private int _bitPosition;

        public BitReader(ReadOnlySpan<byte> data, int startBit)
        {
            _data = data;
            _bitLength = data.Length * 8;
            _bitPosition = startBit;
        }

        public bool TryRead(int count, out int value)
        {
            if (count == 0)
            {
                value = 0;
                return true;
            }

            if (count < 0 || count > 16 || _bitPosition + count > _bitLength)
            {
                value = 0;
                return false;
            }

            int result = 0;
            int remaining = count;
            while (remaining > 0)
            {
                int byteIndex = _bitPosition >> 3;
                int bitOffset = _bitPosition & 7;
                int available = 8 - bitOffset;
                int take = Math.Min(available, remaining);
                int bits = (_data[byteIndex] >> (available - take)) & ((1 << take) - 1);
                result = (result << take) | bits;
                _bitPosition += take;
                remaining -= take;
            }

            value = result;
            return true;
        }
    }
}
