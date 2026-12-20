using System;
using FiveDo.Audio;
using FiveDo.Core;

namespace FiveDo.Frontend.Avalonia.Audio;

/// <summary>
/// Abstraction over a live OpenAL output so the desktop shell's audio controller can be
/// exercised without an audio device.
/// </summary>
internal interface ILiveAudioOutput : IAudioSink, IDisposable
{
    /// <summary>Gets or sets the output gain.</summary>
    float Volume { get; set; }

    /// <summary>Gets the most recent device transition notice, if any.</summary>
    AudioDeviceNotice? LastNotice { get; }

    /// <summary>Raised when the output switches, loses, or restores a device.</summary>
    event EventHandler<AudioDeviceNoticeEventArgs>? DeviceNotice;

    /// <summary>Gets the current queued audio latency in milliseconds.</summary>
    double LatencyMilliseconds { get; }

    /// <summary>Gets the number of frames buffered in the output ring.</summary>
    int BufferedFrames { get; }

    /// <summary>Gets the number of queued OpenAL buffers.</summary>
    long QueuedBuffers { get; }

    /// <summary>Gets the number of underrun buffers.</summary>
    long UnderrunBuffers { get; }

    /// <summary>Gets the total number of dropped samples.</summary>
    long SamplesDropped { get; }

    /// <summary>Gets the total number of accepted samples.</summary>
    long SamplesPushed { get; }

    /// <summary>Gets the number of queued frames.</summary>
    long QueuedFrames { get; }

    /// <summary>Gets the count of OpenAL errors.</summary>
    long AlErrors { get; }

    /// <summary>Gets the most recent OpenAL error message.</summary>
    string? LastAlError { get; }

    /// <summary>Gets a value indicating whether exact PCM tapping is enabled.</summary>
    bool TapEnabled { get; }

    /// <summary>Gets the tap output prefix.</summary>
    string? TapPath { get; }

    /// <summary>Gets the tap error, if any.</summary>
    string? TapError { get; }

    /// <summary>Reads and resets the most recent peak level.</summary>
    float TakePeakLevel();
}

/// <summary>Adapts a live <see cref="OpenAlAudioOutput"/> to <see cref="ILiveAudioOutput"/>.</summary>
internal sealed class OpenAlLiveAudioOutput : ILiveAudioOutput
{
    private readonly OpenAlAudioOutput _inner;

    /// <summary>Wraps a live OpenAL output.</summary>
    /// <param name="inner">Output instance to forward calls to.</param>
    public OpenAlLiveAudioOutput(OpenAlAudioOutput inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc />
    public float Volume
    {
        get => _inner.Volume;
        set => _inner.Volume = value;
    }

    /// <inheritdoc />
    public AudioDeviceNotice? LastNotice => _inner.LastNotice;

    /// <inheritdoc />
    public event EventHandler<AudioDeviceNoticeEventArgs>? DeviceNotice
    {
        add => _inner.DeviceNotice += value;
        remove => _inner.DeviceNotice -= value;
    }

    /// <inheritdoc />
    public double LatencyMilliseconds => _inner.LatencyMilliseconds;

    /// <inheritdoc />
    public int BufferedFrames => _inner.BufferedFrames;

    /// <inheritdoc />
    public long QueuedBuffers => _inner.QueuedBuffers;

    /// <inheritdoc />
    public long UnderrunBuffers => _inner.UnderrunBuffers;

    /// <inheritdoc />
    public long SamplesDropped => _inner.SamplesDropped;

    /// <inheritdoc />
    public long SamplesPushed => _inner.SamplesPushed;

    /// <inheritdoc />
    public long QueuedFrames => _inner.QueuedFrames;

    /// <inheritdoc />
    public long AlErrors => _inner.AlErrors;

    /// <inheritdoc />
    public string? LastAlError => _inner.LastAlError;

    /// <inheritdoc />
    public bool TapEnabled => _inner.TapEnabled;

    /// <inheritdoc />
    public string? TapPath => _inner.TapPath;

    /// <inheritdoc />
    public string? TapError => _inner.TapError;

    /// <inheritdoc />
    public float TakePeakLevel() => _inner.TakePeakLevel();

    /// <inheritdoc />
    public void PushSample(uint packedSample) => _inner.PushSample(packedSample);

    /// <inheritdoc />
    public void Reset() => _inner.Reset();

    /// <inheritdoc />
    public bool TrySetTimeStretch(double playbackRatio) =>
        ((IAudioSink)_inner).TrySetTimeStretch(playbackRatio);

    /// <inheritdoc />
    public void Dispose() => _inner.Dispose();
}
