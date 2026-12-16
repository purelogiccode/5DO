using System;

namespace FiveDo.Audio;

/// <summary>Classifies a live audio output device transition.</summary>
public enum AudioDeviceNoticeKind
{
    /// <summary>Playback started after waiting for a device to appear.</summary>
    DeviceOpened,

    /// <summary>Playback moved to a different device.</summary>
    DeviceSwitched,

    /// <summary>The configured device was unavailable and the default device is being used.</summary>
    DeviceFallback,

    /// <summary>The active device disconnected or failed and recovery is in progress.</summary>
    DeviceLost,

    /// <summary>No playback device is available and the output is retrying.</summary>
    DeviceWaiting,

    /// <summary>Playback was restored on the same device after a failure or reconnect.</summary>
    DeviceRestored,
}

/// <summary>Describes a live audio device transition for logging and OSD notices.</summary>
/// <param name="Kind">Transition kind.</param>
/// <param name="Message">User-facing message.</param>
/// <param name="RequestedDevice">Configured device name, or <see langword="null"/> for the default device.</param>
/// <param name="DeviceName">Resolved OpenAL device name that was opened, when available.</param>
/// <param name="Error">Underlying OpenAL error message, when applicable.</param>
/// <param name="Sequence">Monotonic notice sequence for this output.</param>
public sealed record AudioDeviceNotice(
    AudioDeviceNoticeKind Kind,
    string Message,
    string? RequestedDevice,
    string? DeviceName,
    string? Error,
    long Sequence);

/// <summary>Event arguments for an <see cref="OpenAlAudioOutput.DeviceNotice"/> event.</summary>
public sealed class AudioDeviceNoticeEventArgs : EventArgs
{
    /// <summary>Initializes event arguments for a device notice.</summary>
    /// <param name="notice">The device transition notice.</param>
    public AudioDeviceNoticeEventArgs(AudioDeviceNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        Notice = notice;
    }

    /// <summary>Gets the device transition notice.</summary>
    public AudioDeviceNotice Notice { get; }
}
