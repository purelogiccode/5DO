using System;

namespace FiveDo.Audio;

/// <summary>
/// Streaming WSOLA time-stretch processor for interleaved stereo PCM.
/// </summary>
/// <remarks>
/// <para>
/// WSOLA (waveform-similarity overlap-add) changes duration without changing pitch by
/// overlap-adding windowed input segments selected around a nominal analysis hop. The
/// output hop stays fixed; the analysis hop is scaled by the playback ratio. A similarity
/// search keeps the waveform phase continuous across windows.
/// </para>
/// <para>
/// A ratio of one is a bypass. Ratios below one stretch (slow motion); ratios above one
/// compress (fast-forward). The window length grows with the compression ratio so a 4x
/// stream still has a full overlap-add blend at the output. All buffers are allocated once,
/// and <see cref="Process"/> is allocation-free after construction.
/// </para>
/// </remarks>
public sealed class TimeStretchProcessor
{
    /// <summary>Number of interleaved channels handled by the processor.</summary>
    public const int Channels = 2;

    /// <summary>Maximum number of input frames buffered by one processor.</summary>
    public const int MaximumInputFrames = 65_536;

    /// <summary>Smallest supported playback ratio (0.5x slow motion).</summary>
    public const double MinimumPlaybackRatio = 0.5;

    /// <summary>Largest supported playback ratio (4x fast-forward).</summary>
    public const double MaximumPlaybackRatio = 4.0;

    private const int DefaultOutputHopFrames = 512;
    private const int MaximumWindowMultiple = 4;
    private const float TwoPi = 2f * MathF.PI;

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "PrivateFieldCanBeConvertedToLocalVariable",
        Justification = "Exposed through SampleRate and StageLatencyMilliseconds for diagnostics.")]
    private readonly int _sampleRate;
    private readonly int _outputHopFrames;
    private readonly int _searchFrames;
    private readonly float[] _input = new float[MaximumInputFrames * Channels];
    private readonly float[] _overlapAdd;
    private readonly float[] _reference;
    private readonly float[] _window;
    private int _inputCount;
    private long _inputStartFrame;
    private long _analysisFrame;
    private bool _primed;
    private double _playbackRatio = 1;
    private int _windowFrames;
    private int _analysisHopFrames;
    private float _windowScale = 1f;

    /// <summary>Initializes a time-stretch processor.</summary>
    /// <param name="sampleRate">Sample rate in hertz. Defaults to 44.1 kHz.</param>
    /// <param name="outputHopFrames">Output hop in frames. Defaults to 512 (about 11.6 ms).</param>
    /// <param name="searchFrames">Similarity search radius in frames. Defaults to half the output hop.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a parameter is outside its supported range.</exception>
    public TimeStretchProcessor(
        int sampleRate = 44_100,
        int outputHopFrames = DefaultOutputHopFrames,
        int? searchFrames = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8_000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sampleRate, 192_000);
        ArgumentOutOfRangeException.ThrowIfLessThan(outputHopFrames, 64);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(outputHopFrames, 2_048);
        _sampleRate = sampleRate;
        _outputHopFrames = outputHopFrames;
        int search = searchFrames ?? Math.Max(8, outputHopFrames / 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(search, 0, nameof(searchFrames));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(search, outputHopFrames, nameof(searchFrames));
        _searchFrames = search;
        int maximumWindowFrames = outputHopFrames * MaximumWindowMultiple;
        _overlapAdd = new float[maximumWindowFrames * Channels];
        _reference = new float[outputHopFrames * Channels];
        _window = new float[maximumWindowFrames];
        ConfigureWindow(1);
    }

    /// <summary>Gets the sample rate in hertz.</summary>
    public int SampleRate => _sampleRate;

    /// <summary>Gets the current playback ratio. One means bypass.</summary>
    public double PlaybackRatio => _playbackRatio;

    /// <summary>Gets the output hop in frames.</summary>
    public int OutputHopFrames => _outputHopFrames;

    /// <summary>Gets the current window length in frames.</summary>
    public int WindowFrames => _windowFrames;

    /// <summary>Gets the current analysis hop in frames.</summary>
    public int AnalysisHopFrames => _analysisHopFrames;

    /// <summary>Gets the stage latency contributed by the current window, in milliseconds.</summary>
    public double StageLatencyMilliseconds => Math.Abs(_playbackRatio - 1) <= 1e-9
        ? 0
        : _windowFrames * 1000.0 / _sampleRate;

    private bool IsBypass => Math.Abs(_playbackRatio - 1) <= 1e-9;

    /// <summary>Sets the playback ratio and resets buffered audio when it changes.</summary>
    /// <param name="playbackRatio">
    /// Playback speed relative to normal: 1 is bypass, 2 compresses to half the duration,
    /// and 0.5 stretches to twice the duration. Supported range is 0.5 to 4.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the ratio is not finite or is outside the supported 0.5-4 range.
    /// </exception>
    public void SetPlaybackRatio(double playbackRatio)
    {
        if (!double.IsFinite(playbackRatio)
            || playbackRatio < MinimumPlaybackRatio
            || playbackRatio > MaximumPlaybackRatio)
        {
            throw new ArgumentOutOfRangeException(
                nameof(playbackRatio),
                playbackRatio,
                $"The playback ratio must be between {MinimumPlaybackRatio} and {MaximumPlaybackRatio}.");
        }

        if (Math.Abs(playbackRatio - _playbackRatio) <= 1e-9)
        {
            return;
        }

        _playbackRatio = playbackRatio;
        ConfigureWindow(playbackRatio);
        Reset();
    }

    /// <summary>Drops buffered input, overlap-add state, and the similarity reference.</summary>
    public void Reset()
    {
        _inputCount = 0;
        _inputStartFrame = 0;
        _analysisFrame = 0;
        _primed = false;
        Array.Clear(_overlapAdd);
        Array.Clear(_reference);
    }

    /// <summary>Gets the maximum output frames a call can produce for a given input size.</summary>
    /// <param name="inputFrames">Input frame count.</param>
    /// <returns>Required output capacity in stereo frames.</returns>
    public int MaximumOutputFrames(int inputFrames)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inputFrames);
        if (IsBypass)
        {
            return inputFrames;
        }

        long totalInputFrames = (long)inputFrames + _inputCount;
        double requiredFrames = Math.Ceiling(totalInputFrames / _playbackRatio) + _windowFrames;
        if (!double.IsFinite(requiredFrames) || requiredFrames >= int.MaxValue)
        {
            return int.MaxValue;
        }

        return (int)requiredFrames;
    }

    /// <summary>Processes interleaved stereo frames and writes time-stretched output.</summary>
    /// <param name="inputInterleaved">Input frames, left then right per frame.</param>
    /// <param name="outputInterleaved">
    /// Output buffer. It must have room for <see cref="MaximumOutputFrames"/> frames.
    /// </param>
    /// <returns>The number of output frames written.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when the input is not stereo, the output is too small, or the input buffer
    /// would exceed <see cref="MaximumInputFrames"/>.
    /// </exception>
    public int Process(ReadOnlySpan<float> inputInterleaved, Span<float> outputInterleaved)
    {
        if ((inputInterleaved.Length & (Channels - 1)) != 0)
        {
            throw new ArgumentException(
                "Input must contain complete interleaved stereo frames.",
                nameof(inputInterleaved));
        }

        int inputFrames = inputInterleaved.Length / Channels;
        int outputCapacityFrames = outputInterleaved.Length / Channels;
        if (IsBypass)
        {
            int copyFrames = Math.Min(inputFrames, outputCapacityFrames);
            inputInterleaved[..(copyFrames * Channels)].CopyTo(outputInterleaved);
            return copyFrames;
        }

        if (inputFrames > MaximumInputFrames - _inputCount)
        {
            throw new ArgumentException(
                $"One call may not buffer more than {MaximumInputFrames} input frames.",
                nameof(inputInterleaved));
        }

        if (outputCapacityFrames < MaximumOutputFrames(inputFrames))
        {
            throw new ArgumentException(
                "The output buffer is too small for the processed input.",
                nameof(outputInterleaved));
        }

        inputInterleaved.CopyTo(_input.AsSpan(_inputCount * Channels));
        _inputCount += inputFrames;

        var written = 0;
        if (!_primed)
        {
            if (_inputCount < _windowFrames)
            {
                Compact();
                return 0;
            }

            AddWindow(0);
            written += WriteHop(outputInterleaved, written);
            ShiftOverlapAdd();
            UpdateReference(0);
            _primed = true;
            _analysisFrame = _inputStartFrame;
        }

        while (true)
        {
            long inputEnd = _inputStartFrame + _inputCount;
            long nominal = _analysisFrame + _analysisHopFrames;
            long maximumStart = inputEnd - _windowFrames;
            if (maximumStart < nominal)
            {
                break;
            }

            long minimumStart = Math.Max(nominal - _searchFrames, _inputStartFrame);
            long maximumSearchStart = Math.Min(nominal + _searchFrames, maximumStart);
            int relativeNominal = (int)(nominal - _inputStartFrame);
            int selected = FindBestWindow(
                (int)(minimumStart - _inputStartFrame),
                (int)(maximumSearchStart - _inputStartFrame),
                relativeNominal);
            AddWindow(selected);
            written += WriteHop(outputInterleaved, written);
            ShiftOverlapAdd();
            UpdateReference(selected);
            // Advance the nominal timeline, not the similarity-selected position. Using
            // the selected position would let a repeated correlation peak pull the
            // analysis timeline backward and change the overall duration.
            _analysisFrame = nominal;
        }

        Compact();
        return written;
    }

    private void ConfigureWindow(double playbackRatio)
    {
        int multiple = playbackRatio > 1
            ? Math.Clamp((int)Math.Ceiling(playbackRatio), 2, MaximumWindowMultiple)
            : 2;
        _windowFrames = _outputHopFrames * multiple;
        _analysisHopFrames = Math.Max(1, (int)Math.Round(_outputHopFrames * playbackRatio));
        // A periodic Hann window sums to `multiple / 2` when overlapped at the output
        // hop, so scale each window by 2 / multiple to keep the steady-state gain at one.
        _windowScale = 2f / multiple;
        for (var i = 0; i < _windowFrames; i++)
        {
            _window[i] = 0.5f - (0.5f * MathF.Cos(TwoPi * i / _windowFrames));
        }
    }

    private int FindBestWindow(int minimumStart, int maximumStart, int nominalStart)
    {
        int bestStart = Math.Clamp(nominalStart, minimumStart, maximumStart);
        double bestScore = ScoreWindow(bestStart);
        for (var start = minimumStart; start <= maximumStart; start++)
        {
            if (start == bestStart)
            {
                continue;
            }

            double score = ScoreWindow(start);
            if (score > bestScore + 1e-12)
            {
                bestScore = score;
                bestStart = start;
            }
        }

        return bestStart;
    }

    private double ScoreWindow(int start)
    {
        double correlation = 0;
        double energy = 0;
        int inputIndex = start * Channels;
        for (var frame = 0; frame < _reference.Length / Channels; frame++)
        {
            float left = _input[inputIndex];
            float right = _input[inputIndex + 1];
            float mono = left + right;
            float referenceMono = _reference[frame * Channels] + _reference[(frame * Channels) + 1];
            correlation += mono * referenceMono;
            energy += mono * mono;
            inputIndex += Channels;
        }

        return energy > 1e-12
            ? correlation / Math.Sqrt(energy)
            : 0;
    }

    private void AddWindow(int relativeStart)
    {
        int inputIndex = relativeStart * Channels;
        for (var frame = 0; frame < _windowFrames; frame++)
        {
            float gain = _window[frame] * _windowScale;
            int destination = frame * Channels;
            _overlapAdd[destination] += _input[inputIndex] * gain;
            _overlapAdd[destination + 1] += _input[inputIndex + 1] * gain;
            inputIndex += Channels;
        }
    }

    private int WriteHop(Span<float> output, int writtenFrames)
    {
        int hopSamples = _outputHopFrames * Channels;
        _overlapAdd.AsSpan(0, hopSamples).CopyTo(output.Slice(writtenFrames * Channels));
        return _outputHopFrames;
    }

    private void ShiftOverlapAdd()
    {
        int remainingFrames = _windowFrames - _outputHopFrames;
        int remainingSamples = remainingFrames * Channels;
        Array.Copy(
            _overlapAdd,
            _outputHopFrames * Channels,
            _overlapAdd,
            0,
            remainingSamples);
        Array.Clear(_overlapAdd, remainingSamples, _outputHopFrames * Channels);
    }

    private void UpdateReference(int relativeStart)
    {
        int referenceStart = relativeStart + _outputHopFrames;
        Array.Copy(
            _input,
            referenceStart * Channels,
            _reference,
            0,
            _reference.Length);
    }

    private void Compact()
    {
        long earliest = _primed
            ? _analysisFrame + _analysisHopFrames - _searchFrames
            : _inputStartFrame;
        if (earliest < _inputStartFrame)
        {
            earliest = _inputStartFrame;
        }

        int dropFrames = (int)(earliest - _inputStartFrame);
        if (dropFrames <= 0)
        {
            return;
        }

        if (dropFrames >= _inputCount)
        {
            _inputCount = 0;
            _inputStartFrame = earliest;
            return;
        }

        int remainingFrames = _inputCount - dropFrames;
        Array.Copy(
            _input,
            dropFrames * Channels,
            _input,
            0,
            remainingFrames * Channels);
        _inputCount = remainingFrames;
        _inputStartFrame = earliest;
    }
}
