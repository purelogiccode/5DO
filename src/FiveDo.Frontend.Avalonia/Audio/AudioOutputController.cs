using System;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Osd;

namespace FiveDo.Frontend.Avalonia.Audio;

/// <summary>Creates a live audio output or returns <see langword="null"/> with an error.</summary>
internal delegate ILiveAudioOutput? LiveAudioOutputFactory(
    int bufferMilliseconds,
    string? deviceName,
    int syncMilliseconds,
    out string? error,
    IAppLogger logger);

/// <summary>
/// Owns the desktop shell's live OpenAL output, device-notice forwarding, and the live
/// branch of the emulated audio sink chain.
/// </summary>
/// <remarks>
/// Configuration is applied on the UI thread. When the active output changes or is
/// disabled, the sink is rebuilt through the supplied callback before the previous output
/// is disposed so the core thread never pushes into a disposed sink. Device notices are
/// marshaled to the UI thread and deduplicated per output sequence.
/// </remarks>
internal sealed class AudioOutputController : IDisposable
{
    private readonly IAppLogger _logger;
    private readonly LiveAudioOutputFactory _factory;
    private readonly Action<Action> _postToUi;
    private readonly Action<string, OsdSeverity> _showOsd;
    private ILiveAudioOutput? _output;
    private TimeStretchAudioSink? _timeStretchSink;
    private long _lastNoticeSequence;
    private string _device;
    private int _bufferMilliseconds;
    private int _syncMilliseconds;
    private bool _channelSwap;
    private bool _timeStretchEnabled;
    private int _timeStretchMaxSpeed;

    /// <summary>Initializes the controller from the loaded application settings.</summary>
    /// <param name="logger">Logger for audio output and device notices.</param>
    /// <param name="initial">Settings providing initial device and sink configuration.</param>
    /// <param name="postToUi">Marshals a callback onto the UI thread.</param>
    /// <param name="showOsd">Displays a device notice in the desktop OSD.</param>
    /// <param name="factory">Optional live output factory for tests.</param>
    public AudioOutputController(
        IAppLogger logger,
        AppSettings initial,
        Action<Action> postToUi,
        Action<string, OsdSeverity> showOsd,
        LiveAudioOutputFactory? factory = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(postToUi);
        ArgumentNullException.ThrowIfNull(showOsd);
        _logger = logger;
        _postToUi = postToUi;
        _showOsd = showOsd;
        _factory = factory ?? CreateOpenAlOutput;
        _device = initial.AudioDevice;
        _bufferMilliseconds = initial.AudioBufferMilliseconds;
        _syncMilliseconds = initial.AudioSyncMilliseconds;
        _channelSwap = initial.AudioChannelSwap;
        _timeStretchEnabled = initial.AudioTimeStretchEnabled;
        _timeStretchMaxSpeed = initial.AudioTimeStretchMaxSpeed;
    }

    /// <summary>Gets the active live output, or <see langword="null"/> when audio is disabled or unavailable.</summary>
    public ILiveAudioOutput? Output => _output;

    /// <summary>Gets a value indicating whether live channel swapping is enabled.</summary>
    public bool ChannelSwap => _channelSwap;

    /// <summary>Gets a value indicating whether live time stretching is enabled.</summary>
    public bool TimeStretchEnabled => _timeStretchEnabled;

    /// <summary>Gets the maximum playback ratio eligible for live time stretching.</summary>
    public int TimeStretchMaxSpeed => _timeStretchMaxSpeed;

    /// <summary>Gets the active time-stretch stage, if one was built into the sink chain.</summary>
    public TimeStretchAudioSink? TimeStretchSink => _timeStretchSink;

    /// <summary>Gets a value indicating whether fast-forward audio can be time-stretched.</summary>
    public bool IsTimeStretchActive => _timeStretchEnabled && _output is not null;

    /// <summary>
    /// Ensures the live output matches <paramref name="effective"/> before a machine is
    /// created. No sink rebuild is requested because no machine exists yet.
    /// </summary>
    /// <param name="effective">Effective per-game settings.</param>
    public void EnsureInitialized(AppSettings effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        _ = ApplyOutput(effective, hasMachine: false, refreshSink: null);
    }

    /// <summary>
    /// Applies audio settings, recreating or retiring the live output as needed and
    /// rebuilding the machine sink when a machine is active.
    /// </summary>
    /// <param name="effective">Effective per-game settings.</param>
    /// <param name="hasMachine">Whether a machine exists whose sink must be refreshed.</param>
    /// <param name="refreshSink">Rebuilds the machine's audio sink on the core thread.</param>
    public void ApplySettings(AppSettings effective, bool hasMachine, Action refreshSink)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(refreshSink);
        bool previousChannelSwap = _channelSwap;
        bool previousTimeStretchEnabled = _timeStretchEnabled;
        int previousTimeStretchMaxSpeed = _timeStretchMaxSpeed;
        TimeStretchAudioSink? previousTimeStretchSink = _timeStretchSink;
        bool channelSwapChanged = previousChannelSwap != effective.AudioChannelSwap;
        bool timeStretchChanged = previousTimeStretchEnabled != effective.AudioTimeStretchEnabled
            || previousTimeStretchMaxSpeed != effective.AudioTimeStretchMaxSpeed;
        _channelSwap = effective.AudioChannelSwap;
        _timeStretchEnabled = effective.AudioTimeStretchEnabled;
        _timeStretchMaxSpeed = effective.AudioTimeStretchMaxSpeed;
        try
        {
            bool refreshed = ApplyOutput(effective, hasMachine, refreshSink);
            if ((channelSwapChanged || timeStretchChanged) && hasMachine && !refreshed)
            {
                refreshSink();
            }
        }
        catch
        {
            _channelSwap = previousChannelSwap;
            _timeStretchEnabled = previousTimeStretchEnabled;
            _timeStretchMaxSpeed = previousTimeStretchMaxSpeed;
            _timeStretchSink = previousTimeStretchSink;
            throw;
        }
    }

    /// <summary>
    /// Builds the live branch of the sink chain: raw output wrapped by channel swap and
    /// time stretch according to the current settings.
    /// </summary>
    /// <returns>The composed live sink, or <see langword="null"/> when audio is unavailable.</returns>
    public IAudioSink? BuildLiveSink()
    {
        IAudioSink? live = _output;
        if (live is not null && _channelSwap)
        {
            live = new ChannelSwapAudioSink(live);
        }

        _timeStretchSink = null;
        if (live is not null && _timeStretchEnabled)
        {
            _timeStretchSink = new TimeStretchAudioSink(
                live,
                Math.Clamp(_timeStretchMaxSpeed, 1, 4));
            live = _timeStretchSink;
        }

        return live;
    }

    /// <summary>Handles a device notice on the UI thread after checking it is current.</summary>
    /// <param name="output">Output that raised the notice.</param>
    /// <param name="notice">Notice payload.</param>
    internal void HandleDeviceNotice(ILiveAudioOutput output, AudioDeviceNotice notice)
    {
        if (!ReferenceEquals(output, _output) || notice.Sequence <= _lastNoticeSequence)
        {
            return;
        }

        _lastNoticeSequence = notice.Sequence;
        switch (notice.Kind)
        {
            case AudioDeviceNoticeKind.DeviceFallback:
            case AudioDeviceNoticeKind.DeviceLost:
            case AudioDeviceNoticeKind.DeviceWaiting:
                _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Warning(
                    "{Message}",
                    notice.Message);
                _showOsd(notice.Message, OsdSeverity.Warning);
                break;
            default:
                _logger.ForCategory(LogCategory.Audio).Information("{Message}", notice.Message);
                _showOsd(notice.Message, OsdSeverity.Success);
                break;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        ILiveAudioOutput? output = _output;
        _output = null;
        _timeStretchSink = null;
        Retire(output);
    }

    private bool ApplyOutput(AppSettings effective, bool hasMachine, Action? refreshSink)
    {
        bool RefreshSink()
        {
            if (hasMachine && refreshSink is not null)
            {
                refreshSink();
                return true;
            }

            return false;
        }

        if (!effective.AudioEnabled)
        {
            ILiveAudioOutput? disabledOutput = _output;
            _output = null;
            try
            {
                // Detach the sink while the old output is still alive so the core thread
                // cannot push samples into a disposed object.
                bool refreshed = RefreshSink();
                Retire(disabledOutput);
                _timeStretchSink = null;
                return refreshed;
            }
            catch
            {
                _output = disabledOutput;
                throw;
            }
        }

        bool configurationChanged =
            !string.Equals(_device, effective.AudioDevice, StringComparison.Ordinal)
            || _bufferMilliseconds != effective.AudioBufferMilliseconds
            || _syncMilliseconds != effective.AudioSyncMilliseconds;
        if (_output is not null && !configurationChanged)
        {
            _output.Volume = effective.Volume;
            return false;
        }

        ILiveAudioOutput? previous = _output;
        ILiveAudioOutput? replacement = _factory(
            effective.AudioBufferMilliseconds,
            effective.AudioDevice,
            effective.AudioSyncMilliseconds,
            out string? audioError,
            _logger);
        if (replacement is not null)
        {
            replacement.Volume = effective.Volume;
            string previousDevice = _device;
            int previousBufferMilliseconds = _bufferMilliseconds;
            int previousSyncMilliseconds = _syncMilliseconds;
            long previousNoticeSequence = _lastNoticeSequence;
            replacement.DeviceNotice += OnDeviceNotice;
            _output = replacement;
            _device = effective.AudioDevice;
            _bufferMilliseconds = effective.AudioBufferMilliseconds;
            _syncMilliseconds = effective.AudioSyncMilliseconds;
            bool refreshed;
            try
            {
                refreshed = RefreshSink();
            }
            catch
            {
                _output = previous;
                _device = previousDevice;
                _bufferMilliseconds = previousBufferMilliseconds;
                _syncMilliseconds = previousSyncMilliseconds;
                _lastNoticeSequence = previousNoticeSequence;
                Retire(replacement);
                throw;
            }

            _lastNoticeSequence = 0;
            if (replacement.LastNotice is { } initialNotice)
            {
                HandleDeviceNotice(replacement, initialNotice);
            }

            if (!refreshed)
            {
                _timeStretchSink = null;
            }

            Retire(previous);
            _logger.ForCategory(LogCategory.Audio).Information(
                "OpenAL audio ready ({SampleRate} Hz stereo, {BufferMs} ms, sync {SyncMs} ms, device {Device}).",
                OpenAlAudioOutput.OutputSampleRate,
                _bufferMilliseconds,
                _syncMilliseconds,
                string.IsNullOrWhiteSpace(_device) ? "default" : _device);
            return refreshed;
        }

        _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Warning(
            "OpenAL audio is unavailable; emulation continues silently ({Error}).",
            audioError ?? "unknown error");
        if (previous is not null)
        {
            _output = previous;
        }

        return false;
    }

    private void OnDeviceNotice(object? sender, AudioDeviceNoticeEventArgs e)
    {
        if (sender is not ILiveAudioOutput output)
        {
            return;
        }

        _postToUi(() => HandleDeviceNotice(output, e.Notice));
    }

    private void Retire(ILiveAudioOutput? output)
    {
        if (output is null)
        {
            return;
        }

        output.DeviceNotice -= OnDeviceNotice;
        output.Dispose();
    }

    private static OpenAlLiveAudioOutput? CreateOpenAlOutput(
        int bufferMilliseconds,
        string? deviceName,
        int syncMilliseconds,
        out string? error,
        IAppLogger logger)
    {
        OpenAlAudioOutput? output = OpenAlAudioOutput.TryCreateLive(
            bufferMilliseconds,
            deviceName,
            syncMilliseconds,
            out error,
            logger);
        return output is null ? null : new OpenAlLiveAudioOutput(output);
    }
}
