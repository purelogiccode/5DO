using System;
using FiveDo.Core;

namespace FiveDo.Audio;

/// <summary>
/// Applies pitch-preserving time stretching to live audio and forwards everything else
/// unchanged.
/// </summary>
/// <remarks>
/// The wrapper is installed only around the live output, after channel swapping and before
/// any tee that feeds a recorder. At ratio one it is a direct pass-through with no added
/// latency. Capture and hashing sinks stay outside this wrapper, so emulated PCM,
/// recordings, the audio hash, and save states keep their original samples.
/// </remarks>
public sealed class TimeStretchAudioSink : IAudioSink
{
    /// <summary>Number of input frames accumulated before one processing block.</summary>
    public const int BlockFrames = 256;

    /// <summary>Smallest supported playback ratio (0.5x slow motion).</summary>
    public const double MinimumPlaybackRatio = 0.5;

    private const int OutputCapacityFrames = 8_192;

    private readonly IAudioSink _inner;
    private readonly TimeStretchProcessor _processor = new();
    private readonly float[] _input = new float[BlockFrames * TimeStretchProcessor.Channels];
    private readonly float[] _output = new float[OutputCapacityFrames * TimeStretchProcessor.Channels];
    private int _inputCount;

    /// <summary>Initializes a time-stretching live sink.</summary>
    /// <param name="inner">Live sink that receives the stretched output.</param>
    /// <param name="maximumPlaybackRatio">
    /// Highest ratio that may be stretched. Ratios above this are refused so the caller can
    /// mute the stream.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="inner"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the maximum is outside the supported range.</exception>
    public TimeStretchAudioSink(IAudioSink inner, double maximumPlaybackRatio = 4)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfLessThan(
            maximumPlaybackRatio,
            MinimumPlaybackRatio);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumPlaybackRatio, 4);
        _inner = inner;
        MaximumPlaybackRatio = maximumPlaybackRatio;
    }

    /// <summary>Gets the highest playback ratio accepted by this sink.</summary>
    public double MaximumPlaybackRatio { get; }

    /// <summary>Gets the current playback ratio. One means bypass.</summary>
    public double PlaybackRatio => _processor.PlaybackRatio;

    /// <summary>Gets the wrapped live sink.</summary>
    public IAudioSink Inner => _inner;

    /// <summary>Gets the stage latency contributed by the current window, in milliseconds.</summary>
    public double StageLatencyMilliseconds => _processor.StageLatencyMilliseconds;

    private bool IsBypass => Math.Abs(_processor.PlaybackRatio - 1) <= 1e-9;

    /// <inheritdoc />
    public bool TrySetTimeStretch(double playbackRatio)
    {
        if (!double.IsFinite(playbackRatio) || playbackRatio <= 0)
        {
            return false;
        }

        if (Math.Abs(playbackRatio - 1) <= 1e-9)
        {
            if (!IsBypass)
            {
                _processor.SetPlaybackRatio(1);
                _inputCount = 0;
                _inner.Reset();
            }

            return true;
        }

        if (playbackRatio < MinimumPlaybackRatio
            || playbackRatio > MaximumPlaybackRatio)
        {
            if (!IsBypass)
            {
                _processor.SetPlaybackRatio(1);
                _inputCount = 0;
                _inner.Reset();
            }

            return false;
        }

        if (Math.Abs(_processor.PlaybackRatio - playbackRatio) > 1e-9)
        {
            _processor.SetPlaybackRatio(playbackRatio);
            _inputCount = 0;
            _inner.Reset();
        }

        return true;
    }

    /// <inheritdoc />
    public void PushSample(uint packedSample)
    {
        if (IsBypass)
        {
            _inner.PushSample(packedSample);
            return;
        }

        AudioSample sample = AudioSample.FromPacked(packedSample);
        _input[_inputCount * TimeStretchProcessor.Channels] = sample.Left / 32768f;
        _input[(_inputCount * TimeStretchProcessor.Channels) + 1] = sample.Right / 32768f;
        _inputCount++;
        if (_inputCount == BlockFrames)
        {
            ProcessBlock();
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        _processor.Reset();
        _inputCount = 0;
        _inner.Reset();
    }

    private void ProcessBlock()
    {
        int outputFrames = _processor.Process(
            _input.AsSpan(0, _inputCount * TimeStretchProcessor.Channels),
            _output);
        for (var frame = 0; frame < outputFrames; frame++)
        {
            int source = frame * TimeStretchProcessor.Channels;
            short left = ToPcm16(_output[source]);
            short right = ToPcm16(_output[source + 1]);
            _inner.PushSample(new AudioSample(left, right).Packed);
        }

        _inputCount = 0;
    }

    private static short ToPcm16(float value)
    {
        float scaled = value * 32768f;
        if (scaled >= short.MaxValue)
        {
            return short.MaxValue;
        }

        if (scaled <= short.MinValue)
        {
            return short.MinValue;
        }

        return (short)MathF.Round(scaled);
    }
}
