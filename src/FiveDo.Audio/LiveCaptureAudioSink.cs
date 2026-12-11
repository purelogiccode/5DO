using System;
using FiveDo.Core;

namespace FiveDo.Audio;

/// <summary>
/// Splits live output from raw capture (WAV/MP4) and suppresses capture while a live
/// time-stretch stage is active.
/// </summary>
/// <remarks>
/// The desktop shell attaches this sink when both a live OpenAL output and a recorder are
/// present. Normal playback forwards to both branches. During fast-forward or slow motion,
/// the live branch receives the same raw emulated stream (and may stretch it), while the
/// capture branch is muted exactly as the previous all-sink mute behaved. At ratio one the
/// capture branch resumes. This keeps recordings free of stretched audio and keeps the
/// emulated hash/state stream untouched.
/// </remarks>
public sealed class LiveCaptureAudioSink : IAudioSink
{
    private readonly IAudioSink? _live;
    private readonly IAudioSink? _capture;
    private bool _captureSuppressed;

    /// <summary>Initializes a live/capture split sink.</summary>
    /// <param name="live">Live output branch, or <see langword="null"/>.</param>
    /// <param name="capture">Raw capture branch, or <see langword="null"/>.</param>
    public LiveCaptureAudioSink(IAudioSink? live, IAudioSink? capture)
    {
        _live = live;
        _capture = capture;
    }

    /// <summary>Gets the live output branch.</summary>
    public IAudioSink? Live => _live;

    /// <summary>Gets the raw capture branch.</summary>
    public IAudioSink? Capture => _capture;

    /// <summary>Gets a value indicating whether capture is suppressed by time stretching.</summary>
    public bool CaptureSuppressed => _captureSuppressed;

    /// <inheritdoc />
    public void PushSample(uint packedSample)
    {
        _live?.PushSample(packedSample);
        if (!_captureSuppressed)
        {
            _capture?.PushSample(packedSample);
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        _live?.Reset();
        _capture?.Reset();
    }

    /// <inheritdoc />
    public bool TrySetTimeStretch(double playbackRatio)
    {
        bool accepted = _live?.TrySetTimeStretch(playbackRatio) == true;
        _captureSuppressed = accepted
            && Math.Abs(playbackRatio - 1) > 1e-9;
        return accepted;
    }
}
