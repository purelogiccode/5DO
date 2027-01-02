using System;
using System.Runtime.CompilerServices;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>Fills a buffer with interleaved stereo source frames for one source tap.</summary>
/// <param name="stereo">Destination buffer for the configured source-divide stereo frames.</param>
internal delegate void M2LofiSourceGenerator(Span<float> stereo);

/// <summary>
/// MAME-compatible low-fidelity stream resampler for fixed-rate source streams.
/// </summary>
/// <remarks>
/// Mirrors MAME's default <c>audio_resampler_lofi</c> route: source frames are averaged
/// over <c>1 + fs / ft</c> samples when downsampling, a four-point cubic interpolation
/// table is evaluated with a 24-bit fixed-point phase accumulator, and four zero-history
/// source taps provide startup latency. The default constructor configures the YMZ280B
/// 88,200 Hz to 44,100 Hz route; other source rates (such as the 1,536,000 Hz DSPP DAC
/// streams) use the rate-aware constructor and can be initialized at an absolute
/// destination sample index to reproduce MAME's phase and lookback history. State is
/// part of the machine save state so resumed audio produces the same sample sequence.
/// </remarks>
internal sealed class M2LofiResampler : IM2Stateful
{
    private const int YMZSourceRate = 88_200;
    private const int DestinationSampleRate = 44_100;

    private static readonly float[][] InterpolationTable = CreateInterpolationTable();

    private readonly int _sourceRate;
    private readonly int _destinationRate;
    private readonly int _sourceDivide;
    private readonly uint _step;
    private readonly M2LofiSourceGenerator _source;
    private readonly float[] _sourceChunk;
    private uint _phase;
    private float _s0Left;
    private float _s0Right;
    private float _s1Left;
    private float _s1Right;
    private float _s2Left;
    private float _s2Right;
    private float _s3Left;
    private float _s3Right;

    /// <summary>Initializes the default YMZ280B 88.2 kHz to 44.1 kHz resampler.</summary>
    /// <param name="source">Generator for three native-rate stereo frames per source tap.</param>
    public M2LofiResampler(M2LofiSourceGenerator source)
        : this(YMZSourceRate, DestinationSampleRate, source)
    {
    }

    /// <summary>Initializes a resampler for an arbitrary source and destination rate.</summary>
    /// <param name="sourceRate">Source stream sample rate in hertz.</param>
    /// <param name="destinationRate">Destination stream sample rate in hertz.</param>
    /// <param name="source">Generator for one source-divide of native stereo frames per tap.</param>
    public M2LofiResampler(int sourceRate, int destinationRate, M2LofiSourceGenerator source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (sourceRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceRate), sourceRate, "Source sample rate must be positive.");
        }

        if (destinationRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationRate), destinationRate, "Destination sample rate must be positive.");
        }

        _sourceRate = sourceRate;
        _destinationRate = destinationRate;
        _sourceDivide = sourceRate <= destinationRate ? 1 : 1 + (sourceRate / destinationRate);
        _step = (uint)(((ulong)sourceRate * 0x100_0000UL / (ulong)destinationRate) / (ulong)_sourceDivide);
        _source = source;
        _sourceChunk = new float[_sourceDivide * 2];
        Reset();
    }

    /// <summary>Initializes a resampler aligned to an absolute MAME destination sample index.</summary>
    /// <param name="sourceRate">Source stream sample rate in hertz.</param>
    /// <param name="destinationRate">Destination stream sample rate in hertz.</param>
    /// <param name="initialDestinationSample">Absolute destination sample index of the first output.</param>
    /// <param name="source">Generator positioned at the source sample index returned by <see cref="ComputeStart"/>.</param>
    public M2LofiResampler(
        int sourceRate,
        int destinationRate,
        long initialDestinationSample,
        M2LofiSourceGenerator source)
        : this(sourceRate, destinationRate, source)
    {
        ResetToDestination(initialDestinationSample);
    }

    /// <summary>Resets the resampler history and phase accumulator.</summary>
    public void Reset()
    {
        _phase = 0;
        _s0Left = 0;
        _s0Right = 0;
        _s1Left = 0;
        _s1Right = 0;
        _s2Left = 0;
        _s2Right = 0;
        _s3Left = 0;
        _s3Right = 0;
    }

    /// <summary>Resets and initializes phase/history for a MAME absolute destination sample index.</summary>
    /// <param name="destinationSample">Absolute destination sample index of the next output frame.</param>
    public void ResetToDestination(long destinationSample)
    {
        Reset();
        (_, uint phase) = ComputeStart(_sourceRate, _destinationRate, destinationSample);
        _phase = phase;
        ReadSourceTap(out _s0Left, out _s0Right);
        ReadSourceTap(out _s1Left, out _s1Right);
        ReadSourceTap(out _s2Left, out _s2Right);
        ReadSourceTap(out _s3Left, out _s3Right);
    }

    /// <summary>Computes MAME's initial source sample index and 24-bit phase for a destination sample.</summary>
    /// <param name="sourceRate">Source stream sample rate in hertz.</param>
    /// <param name="destinationRate">Destination stream sample rate in hertz.</param>
    /// <param name="destinationSample">Absolute destination sample index.</param>
    /// <returns>The adjusted source index after the four-tap lookback and the starting 24-bit phase.</returns>
    public static (long SourceSampleIndex, uint Phase) ComputeStart(
        int sourceRate,
        int destinationRate,
        long destinationSample)
    {
        if (sourceRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceRate), sourceRate, "Source sample rate must be positive.");
        }

        if (destinationRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationRate), destinationRate, "Destination sample rate must be positive.");
        }

        if (destinationSample < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationSample), destinationSample, "Destination sample must be nonnegative.");
        }

        int sourceDivide = sourceRate <= destinationRate ? 1 : 1 + (sourceRate / destinationRate);
        ulong destination = (ulong)destinationSample;
        ulong destinationRateValue = (ulong)destinationRate;
        ulong sourceRateValue = (ulong)sourceRate;
        ulong seconds = destination / destinationRateValue;
        uint dsamp = (uint)(destination % destinationRateValue);
        ulong ssamp = dsamp * sourceRateValue * 0x1000UL / destinationRateValue;
        ulong ssample = (ssamp >> 12) + (sourceRateValue * seconds);
        uint phase = (uint)(ssamp & 0xFFF);
        if (sourceDivide > 1)
        {
            uint delta = (uint)(ssample % (ulong)sourceDivide);
            phase = (phase | (delta << 12)) / (uint)sourceDivide;
            ssample -= delta;
        }

        long sourceSampleIndex = checked((long)ssample) - (4L * sourceDivide);
        return (sourceSampleIndex, phase << 12);
    }

    /// <summary>Generates one destination-rate stereo output frame.</summary>
    /// <param name="left">Receives the left sample before routing gain.</param>
    /// <param name="right">Receives the right sample before routing gain.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void GenerateFrame(out float left, out float right)
    {
        int phase = (int)(_phase >> 12);
        float[] table0 = InterpolationTable[0];
        float[] table1 = InterpolationTable[1];
        float f0Inverse = table0[0x1000 - phase];
        float f1Inverse = table1[0x1000 - phase];
        float f1 = table1[phase];
        float f0 = table0[phase];
        left = (-_s0Left * f0Inverse) + (_s1Left * f1Inverse) + (_s2Left * f1) - (_s3Left * f0);
        right = (-_s0Right * f0Inverse) + (_s1Right * f1Inverse) + (_s2Right * f1) - (_s3Right * f0);

        uint nextPhase = _phase + _step;
        if ((nextPhase & 0x100_0000u) != 0)
        {
            nextPhase &= 0x00FF_FFFFu;
            _s0Left = _s1Left;
            _s0Right = _s1Right;
            _s1Left = _s2Left;
            _s1Right = _s2Right;
            _s2Left = _s3Left;
            _s2Right = _s3Right;
            ReadSourceTap(out _s3Left, out _s3Right);
        }

        _phase = nextPhase;
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_phase);
        writer.WriteSingle(_s0Left);
        writer.WriteSingle(_s0Right);
        writer.WriteSingle(_s1Left);
        writer.WriteSingle(_s1Right);
        writer.WriteSingle(_s2Left);
        writer.WriteSingle(_s2Right);
        writer.WriteSingle(_s3Left);
        writer.WriteSingle(_s3Right);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _phase = reader.ReadUInt32();
        if (_phase > 0x00FF_FFFFu)
        {
            throw new InvalidOperationException("M2 lofi resampler phase is out of range.");
        }

        _s0Left = reader.ReadSingle();
        _s0Right = reader.ReadSingle();
        _s1Left = reader.ReadSingle();
        _s1Right = reader.ReadSingle();
        _s2Left = reader.ReadSingle();
        _s2Right = reader.ReadSingle();
        _s3Left = reader.ReadSingle();
        _s3Right = reader.ReadSingle();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ReadSourceTap(out float left, out float right)
    {
        _source(_sourceChunk);
        float sumLeft = 0;
        float sumRight = 0;
        for (int i = 0; i < _sourceDivide; i++)
        {
            sumLeft += _sourceChunk[i * 2];
            sumRight += _sourceChunk[(i * 2) + 1];
        }

        left = sumLeft / _sourceDivide;
        right = sumRight / _sourceDivide;
    }

    private static float[][] CreateInterpolationTable()
    {
        var table = new float[2][];
        table[0] = new float[0x1001];
        table[1] = new float[0x1001];
        for (int i = 1; i < 4096; i++)
        {
            float p = (float)(i / 4096.0);
            table[0][i] = ((p - (p * p * p)) / 6f);
        }

        for (int i = 1; i < 2049; i++)
        {
            float p = (float)(i / 4096.0);
            table[1][i] = p + ((p * p - (p * p * p)) / 2f);
        }

        for (int i = 2049; i < 4096; i++)
        {
            table[1][i] = (float)(1.0 + table[0][i] + table[0][4096 - i] - table[1][4096 - i]);
        }

        table[0][0] = 0f;
        table[0][0x1000] = 0f;
        table[1][0] = 0f;
        table[1][0x1000] = 1f;
        return table;
    }
}
