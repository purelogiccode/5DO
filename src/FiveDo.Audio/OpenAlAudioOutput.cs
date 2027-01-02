using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using FiveDo.Core;

namespace FiveDo.Audio;

/// <summary>
/// Live stereo audio output through OpenAL Soft.
/// </summary>
/// <remarks>
/// <para>
/// The emulation thread calls <see cref="PushSample"/> into a lock-free ring buffer. A dedicated
/// audio thread keeps <see cref="BufferCount"/> queued OpenAL buffers filled from that ring.
/// OpenAL's basic current-context state is process-wide, so the output makes its context
/// current per thread through <c>ALC_EXT_thread_local_context</c> when available. This keeps
/// concurrent outputs (live device switching or the Settings test tone) from resetting each
/// other's context.
/// </para>
/// <para>
/// Live outputs monitor the active device for disconnect (<c>ALC_EXT_disconnect</c>), default
/// endpoint changes (OpenAL Soft's extended default-device specifier), and source/queue health.
/// When a device disappears or fails, the fill loop closes its source/buffers and reopens the
/// device without touching the emulated machine or the audio ring's producer. A configured device
/// that is unavailable falls back to the system default and is retried; when it reappears, output
/// switches back to it. Device transitions are surfaced through <see cref="DeviceNotice"/>.
/// </para>
/// <para>
/// Construction returns <see langword="null"/> from <see cref="TryCreate(int, out string?, IAppLogger?)"/> when no
/// device/context is available, so headless runs and CI fall back to silence. A resilient live
/// output created with <see cref="TryCreateLive(int, string?, int, out string?, IAppLogger?)"/> stays alive while
/// waiting for a device and begins playback when one appears. Feed-loop failures recover by
/// reopening rather than terminating emulation.
/// </para>
/// <para>
/// Set <c>FIVEDO_AUDIO_TAP</c> to a path prefix to record the exact queued PCM and a per-buffer
/// timing log; see <see cref="AudioTap"/>.
/// </para>
/// </remarks>
public sealed class OpenAlAudioOutput : IAudioSink, IDisposable
{
    private const int SampleRate = EmulatorConstants.SoundClock;
    private const int DefaultBufferMilliseconds = 100;
    private const int DefaultHealthCheckIntervalMilliseconds = 250;
    private const int DefaultRetryIntervalMilliseconds = 500;
    private const int QueueErrorFailureThreshold = 4;
    private const int HealthErrorFailureThreshold = 4;
    private const int PlayRestartFailureThreshold = 4;
    private const int StoppedWithQueuedFailureThreshold = 125;

    /// <summary>The smallest supported audio sync offset in milliseconds.</summary>
    public const int MinSyncMilliseconds = -512;

    /// <summary>The largest supported audio sync offset in milliseconds.</summary>
    public const int MaxSyncMilliseconds = 512;

    static OpenAlAudioOutput()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // OpenAL Soft 1.23.1's PipeWire backend registers an atexit handler. Silk.NET
        // unloads libopenal when the last ALContext is disposed, which leaves the handler
        // pointing at unmapped code and segfaults during process exit. Taking one extra
        // reference keeps the library mapped; the OS reclaims it at process exit.
        string local = Path.Combine(AppContext.BaseDirectory, "libopenal.so");
        if (File.Exists(local) && NativeLibrary.TryLoad(local, out _))
        {
            return;
        }

        if (NativeLibrary.TryLoad("libopenal.so.1", out _))
        {
            return;
        }

        _ = NativeLibrary.TryLoad("libopenal.so", out _);
    }

    private readonly IAppLogger _logger;
    private readonly int _bufferFrames;
    private readonly int _bufferCount;
    private readonly int _prefillFrames;
    private readonly IOpenAlBackendFactory _backend;
    private readonly string _requestedDeviceName;
    private readonly int _healthCheckIntervalMs;
    private readonly int _retryIntervalMs;
    private readonly AudioRingBuffer _ring;
    private readonly Lock _ringGate = new();
    private readonly AudioTap? _tap;
    private readonly string? _tapPath;
    private readonly string? _tapError;
    private readonly Thread _thread;
    private readonly CancellationTokenSource _stop = new();
    private readonly short[] _samples;
    private readonly float[] _floatFrames;
    private readonly float[] _pushFrame = new float[2];
    private static readonly float[] SilenceChunk = new float[1024];
    private readonly int _syncOffsetFrames;
    private IOpenAlBackendSession? _initialSession;
    private volatile bool _disposed;
    private volatile bool _flushRequested;
    private volatile float _volume = 1f;
    private volatile bool _hasDevice;
    private volatile string? _currentDeviceName;
    private volatile bool _usingFallback;
    private volatile AudioDeviceNotice? _lastNotice;
    private long _noticeSequence;
    private int _deviceOpenCount;
    private long _samplesPushed;
    private long _samplesDropped;
    private long _underrunBuffers;
    private long _queuedBuffers;
    private long _queuedFrames;
    private long _alErrors;
    private volatile string? _lastAlError;
    private int _peakBits;
    private volatile bool _deviceFailed;
    private int _silenceFramesRemaining;
    private int _dropFramesRemaining;

    // Owner: fill thread after the constructor hands off the initial session.
    private bool _everOpened;
    private bool _waitStateNotified;
    private string? _lastDeviceName;
    private bool _lastWasFallback;

    private sealed class ActiveSession
    {
        public ActiveSession(IOpenAlBackendSession session, IAppLogger logger)
        {
            Session = session;
            Buffers = session.Buffers;
            BufferFrameCounts = new int[Buffers.Length];
            Unqueue = new uint[Buffers.Length];
            FreeBuffers = new AudioBufferPool(Buffers);
            try
            {
                DefaultDeviceName = session.GetDefaultDeviceName();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                logger.Debug("The default audio device name could not be read.", exception);
            }
        }

        public IOpenAlBackendSession Session { get; }

        public uint[] Buffers { get; }

        public int[] BufferFrameCounts { get; }

        public uint[] Unqueue { get; }

        public AudioBufferPool FreeBuffers { get; }

        public int Queued { get; set; }

        public long QueuedFrames { get; set; }

        public bool Started { get; set; }

        public int QueueErrors { get; set; }

        public int HealthErrors { get; set; }

        public int PlayRestartFailures { get; set; }

        public int StoppedChecks { get; set; }

        public string? DefaultDeviceName { get; set; }
    }

    private OpenAlAudioOutput(
        IOpenAlBackendFactory backend,
        IOpenAlBackendSession? session,
        bool fallback,
        string? requestedDeviceName,
        int capacityFrames,
        AudioBufferConfiguration configuration,
        string? openError,
        int healthCheckIntervalMs,
        int retryIntervalMs,
        IAppLogger logger)
    {
        _backend = backend;
        _logger = logger;
        _requestedDeviceName = string.IsNullOrWhiteSpace(requestedDeviceName)
            ? string.Empty
            : requestedDeviceName;
        _healthCheckIntervalMs = Math.Max(1, healthCheckIntervalMs);
        _retryIntervalMs = Math.Max(1, retryIntervalMs);
        _ring = new AudioRingBuffer(capacityFrames);
        _bufferFrames = configuration.BufferFrames;
        _bufferCount = configuration.BufferCount;
        _prefillFrames = configuration.PrefillFrames;
        _syncOffsetFrames = configuration.SyncOffsetFrames;
        _silenceFramesRemaining = Math.Max(0, _syncOffsetFrames);
        _dropFramesRemaining = Math.Max(0, -_syncOffsetFrames);
        _samples = new short[_bufferFrames * 2];
        _floatFrames = new float[_bufferFrames * 2];

        if (session is not null)
        {
            try
            {
                if (session.Buffers.Length != _bufferCount)
                {
                    throw new InvalidOperationException(
                        "The OpenAL session did not create the expected buffers.");
                }

                _initialSession = session;
                string? deviceName = session.DeviceName;
                Interlocked.Increment(ref _deviceOpenCount);
                _hasDevice = true;
                _currentDeviceName = deviceName;
                _usingFallback = fallback;
                _everOpened = true;
                _lastDeviceName = deviceName;
                _lastWasFallback = fallback;
                if (fallback)
                {
                    string display = string.IsNullOrWhiteSpace(deviceName)
                        ? "the default device"
                        : deviceName;
                    PublishNotice(
                        AudioDeviceNoticeKind.DeviceFallback,
                        $"Audio device '{_requestedDeviceName}' is unavailable; using '{display}'. "
                        + "Retrying the configured device.",
                        deviceName,
                        openError);
                }
            }
            catch
            {
                DisposeSessionSafely(session, _logger);
                _initialSession = null;
                throw;
            }
        }
        else
        {
            InitializeWaiting(openError);
        }

        var tapPrefix = Environment.GetEnvironmentVariable(AudioTap.EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(tapPrefix))
        {
            _tapPath = tapPrefix;
            try
            {
                _tap = new AudioTap(tapPrefix);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _tapError = exception.Message;
                _logger.WithoutBugReport().Warning(
                    "Audio tap could not be created; continuing without it.",
                    exception);
            }
        }

        _thread = new Thread(FillLoop)
        {
            IsBackground = true,
            Name = "3DO audio",
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.Start();
    }

    /// <summary>Gets or sets the output gain (0-1). Safe to change while audio is running.</summary>
    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    /// <summary>Gets the number of samples accepted since creation.</summary>
    public long SamplesPushed => Interlocked.Read(ref _samplesPushed);

    /// <summary>Gets the number of samples dropped because the ring was full.</summary>
    public long SamplesDropped => Interlocked.Read(ref _samplesDropped);

    /// <summary>Gets the number of buffers that had to be padded because the ring ran dry.</summary>
    public long UnderrunBuffers => Interlocked.Read(ref _underrunBuffers);

    /// <summary>Gets the number of buffers currently queued on the OpenAL source.</summary>
    public long QueuedBuffers => Interlocked.Read(ref _queuedBuffers);

    /// <summary>Gets the number of frames currently queued on the OpenAL source.</summary>
    public long QueuedFrames => Interlocked.Read(ref _queuedFrames);

    /// <summary>Gets the number of OpenAL errors observed while queueing buffers.</summary>
    public long AlErrors => Interlocked.Read(ref _alErrors);

    /// <summary>Gets the most recent OpenAL error, or <see langword="null"/> when none occurred.</summary>
    public string? LastAlError => _lastAlError;

    /// <summary>Gets a value indicating whether the PCM tap is recording.</summary>
    public bool TapEnabled => _tap is not null;

    /// <summary>Gets the tap path prefix, or <see langword="null"/> when the tap was not requested.</summary>
    public string? TapPath => _tapPath;

    /// <summary>Gets the tap creation error, or <see langword="null"/> when the tap was created or not requested.</summary>
    public string? TapError => _tapError;

    /// <summary>Gets the number of stereo frames waiting in the emulation ring.</summary>
    public int BufferedFrames => RingFramesAvailable();

    /// <summary>Gets the approximate output latency from the ring and queued buffers.</summary>
    public double LatencyMilliseconds =>
        (QueuedFrames + BufferedFrames) * 1000.0 / SampleRate;

    /// <summary>
    /// Gets a value indicating whether the fill loop terminated after an unrecoverable error.
    /// Transient device loss and reopen attempts keep the loop alive and are reported through
    /// <see cref="DeviceNotice"/> instead.
    /// </summary>
    public bool DeviceFailed => _deviceFailed;

    /// <summary>Gets a value indicating whether a playback device is currently open.</summary>
    public bool HasDevice => _hasDevice;

    /// <summary>Gets the resolved name of the currently open device, or <see langword="null"/> while waiting.</summary>
    public string? CurrentDeviceName => _currentDeviceName;

    /// <summary>Gets the configured device name, or <see langword="null"/> when the default device is used.</summary>
    public string? RequestedDeviceName =>
        _requestedDeviceName.Length == 0 ? null : _requestedDeviceName;

    /// <summary>Gets a value indicating whether the default device is active as a fallback.</summary>
    public bool IsUsingFallbackDevice => _usingFallback;

    /// <summary>Gets the number of OpenAL playback sessions opened by this output.</summary>
    public int DeviceOpenCount => Volatile.Read(ref _deviceOpenCount);

    /// <summary>Gets the most recent device transition notice, if any.</summary>
    public AudioDeviceNotice? LastNotice => _lastNotice;

    /// <summary>
    /// Raised from the audio fill thread when the output moves to another device, falls back to
    /// the default device, loses a device, waits for one, or recovers. Handlers must marshal to
    /// their UI thread and must not block.
    /// </summary>
    public event EventHandler<AudioDeviceNoticeEventArgs>? DeviceNotice;

    /// <summary>Gets the output sample rate.</summary>
    public const int OutputSampleRate = SampleRate;

    /// <summary>Gets the OpenAL buffer size used for silence padding and queue chunks.</summary>
    public int BufferFrames => _bufferFrames;

    /// <summary>Gets the number of OpenAL buffers queued by the fill loop.</summary>
    public int BufferCount => _bufferCount;

    /// <summary>Gets the ring frames required before playback starts.</summary>
    public int PrefillFrames => _prefillFrames;

    /// <summary>Gets the configured audio sync offset in milliseconds.</summary>
    public int SyncOffsetMilliseconds => _syncOffsetFrames * 1000 / SampleRate;

    /// <summary>
    /// Computes the queue shape for a requested latency in milliseconds.
    /// </summary>
    /// <param name="milliseconds">Requested target latency, clamped to 20-500 ms.</param>
    /// <param name="syncMilliseconds">
    /// Audio sync offset, clamped to -512 to 512 ms. Positive values delay audio by
    /// inserting silence; negative values advance it by dropping initial samples.
    /// </param>
    /// <returns>Buffer frames, buffer count, prefill frames, ring capacity, and sync offset.</returns>
    public static AudioBufferConfiguration ComputeBufferConfiguration(
        int milliseconds,
        int syncMilliseconds = 0)
    {
        int clamped = Math.Clamp(milliseconds, 20, 500);
        int targetFrames = (int)((long)SampleRate * clamped / 1000);
        const int bufferFrames = 256;
        int bufferCount = Math.Clamp(
            (targetFrames + bufferFrames - 1) / bufferFrames,
            4,
            32);
        int prefillFrames = Math.Max(bufferFrames, bufferCount * bufferFrames / 2);
        int syncFrames = (int)((long)SampleRate
            * Math.Clamp(syncMilliseconds, MinSyncMilliseconds, MaxSyncMilliseconds) / 1000);
        int ringCapacity = Math.Max(targetFrames * 2, bufferCount * bufferFrames * 2);
        ringCapacity += Math.Abs(syncFrames);
        return new AudioBufferConfiguration(
            bufferFrames,
            bufferCount,
            prefillFrames,
            ringCapacity,
            syncFrames);
    }

    /// <summary>Takes the peak absolute level of the audio queued since the previous call.</summary>
    /// <returns>A value from 0 to 1, or zero when nothing was queued.</returns>
    public float TakePeakLevel()
    {
        var bits = Interlocked.Exchange(ref _peakBits, 0);
        return BitConverter.Int32BitsToSingle(bits);
    }

    /// <summary>Tries to open the default OpenAL device.</summary>
    /// <param name="capacityFrames">Ring-buffer capacity in stereo frames.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>A running output, or <see langword="null"/> when OpenAL is unavailable.</returns>
    public static OpenAlAudioOutput? TryCreate(int capacityFrames = 4096, IAppLogger? logger = null)
    {
        return TryCreate(capacityFrames, out _, logger);
    }

    /// <summary>Tries to open the default OpenAL device and reports why it failed.</summary>
    /// <param name="capacityFrames">Ring-buffer capacity in stereo frames.</param>
    /// <param name="error">Receives a diagnostic message when the result is null.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>A running output, or <see langword="null"/> when OpenAL is unavailable.</returns>
    public static OpenAlAudioOutput? TryCreate(int capacityFrames, out string? error, IAppLogger? logger = null)
    {
        AudioBufferConfiguration configuration = ComputeBufferConfiguration(DefaultBufferMilliseconds);
        return TryCreateCore(
            Math.Max(capacityFrames, configuration.RingCapacityFrames),
            deviceName: null,
            configuration,
            retryWhenUnavailable: false,
            BackendFor(logger),
            DefaultHealthCheckIntervalMilliseconds,
            DefaultRetryIntervalMilliseconds,
            out error,
            logger);
    }

    /// <summary>Tries to open an OpenAL device with a requested latency.</summary>
    /// <param name="bufferMilliseconds">Target buffer latency, 20-500 ms.</param>
    /// <param name="deviceName">Device name, or <see langword="null"/> for the default device.</param>
    /// <param name="error">Receives a diagnostic message when the result is null.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>A running output, or <see langword="null"/> when OpenAL is unavailable.</returns>
    public static OpenAlAudioOutput? TryCreate(
        int bufferMilliseconds,
        string? deviceName,
        out string? error,
        IAppLogger? logger = null)
    {
        return TryCreate(bufferMilliseconds, deviceName, syncMilliseconds: 0, out error, logger);
    }

    /// <summary>Tries to open an OpenAL device with a requested latency and audio sync offset.</summary>
    /// <param name="bufferMilliseconds">Target buffer latency, 20-500 ms.</param>
    /// <param name="deviceName">Device name, or <see langword="null"/> for the default device.</param>
    /// <param name="syncMilliseconds">Audio sync offset, -512 to 512 ms.</param>
    /// <param name="error">Receives a diagnostic message when the result is null.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>A running output, or <see langword="null"/> when OpenAL is unavailable.</returns>
    public static OpenAlAudioOutput? TryCreate(
        int bufferMilliseconds,
        string? deviceName,
        int syncMilliseconds,
        out string? error,
        IAppLogger? logger = null)
    {
        AudioBufferConfiguration configuration = ComputeBufferConfiguration(
            bufferMilliseconds,
            syncMilliseconds);
        return TryCreateCore(
            configuration.RingCapacityFrames,
            deviceName,
            configuration,
            retryWhenUnavailable: false,
            BackendFor(logger),
            DefaultHealthCheckIntervalMilliseconds,
            DefaultRetryIntervalMilliseconds,
            out error,
            logger);
    }

    /// <summary>
    /// Opens a live OpenAL output that waits for a device when none is available at start and
    /// recovers from endpoint loss, default-device changes, and fill-loop failures.
    /// </summary>
    /// <param name="bufferMilliseconds">Target buffer latency, 20-500 ms.</param>
    /// <param name="deviceName">
    /// Configured device name, or <see langword="null"/> for the system default. A configured
    /// device that is unavailable falls back to the default device and is retried.
    /// </param>
    /// <param name="syncMilliseconds">Audio sync offset, -512 to 512 ms.</param>
    /// <param name="error">Receives a diagnostic when the OpenAL runtime itself is unavailable.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>
    /// A running or waiting output, or <see langword="null"/> only when the native OpenAL
    /// runtime cannot be loaded or initialized.
    /// </returns>
    public static OpenAlAudioOutput? TryCreateLive(
        int bufferMilliseconds,
        string? deviceName,
        int syncMilliseconds,
        out string? error,
        IAppLogger? logger = null)
    {
        AudioBufferConfiguration configuration = ComputeBufferConfiguration(
            bufferMilliseconds,
            syncMilliseconds);
        return TryCreateCore(
            configuration.RingCapacityFrames,
            deviceName,
            configuration,
            retryWhenUnavailable: true,
            BackendFor(logger),
            DefaultHealthCheckIntervalMilliseconds,
            DefaultRetryIntervalMilliseconds,
            out error,
            logger);
    }

    internal static OpenAlAudioOutput? TryCreateForTests(
        AudioBufferConfiguration configuration,
        string? deviceName,
        bool retryWhenUnavailable,
        IOpenAlBackendFactory backend,
        int healthCheckIntervalMs,
        int retryIntervalMs,
        out string? error,
        IAppLogger? logger = null)
    {
        return TryCreateCore(
            configuration.RingCapacityFrames,
            deviceName,
            configuration,
            retryWhenUnavailable,
            backend,
            healthCheckIntervalMs,
            retryIntervalMs,
            out error,
            logger);
    }

    private static OpenAlSoftBackend BackendFor(IAppLogger? logger)
    {
        return logger is null ? OpenAlSoftBackend.Instance : new OpenAlSoftBackend(logger);
    }

    private static OpenAlAudioOutput? TryCreateCore(
        int capacityFrames,
        string? deviceName,
        AudioBufferConfiguration configuration,
        bool retryWhenUnavailable,
        IOpenAlBackendFactory backend,
        int healthCheckIntervalMs,
        int retryIntervalMs,
        out string? error,
        IAppLogger? logger = null)
    {
        error = null;
        IAppLogger log = logger ?? NullAppLogger.Instance;
        if (!backend.HasRuntime(out string? runtimeError))
        {
            error = runtimeError ?? "The OpenAL runtime is unavailable.";
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"OpenAL runtime is unavailable: {error}."));
            return null;
        }

        IOpenAlBackendSession? session;
        var fallback = false;
        string? openError;
        if (retryWhenUnavailable)
        {
            session = TryOpenNewSession(
                backend,
                deviceName,
                configuration.BufferCount,
                allowFallback: true,
                out fallback,
                out openError);
        }
        else
        {
            session = backend.TryOpen(
                string.IsNullOrWhiteSpace(deviceName) ? string.Empty : deviceName,
                configuration.BufferCount,
                out openError);
            if (session is null)
            {
                error = openError ?? "No OpenAL playback device was found.";
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"OpenAL audio output could not be created: {error}."));
                return null;
            }
        }

        try
        {
            return new OpenAlAudioOutput(
                backend,
                session,
                fallback,
                deviceName,
                capacityFrames,
                configuration,
                openError,
                healthCheckIntervalMs,
                retryIntervalMs,
                log);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            DisposeSessionSafely(session, log);
            error = exception.Message;
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"OpenAL audio output could not be created: {exception.Message}."),
                exception);
            return null;
        }
    }

    private static IOpenAlBackendSession? TryOpenNewSession(
        IOpenAlBackendFactory backend,
        string? requestedDeviceName,
        int bufferCount,
        bool allowFallback,
        out bool fallback,
        out string? error)
    {
        fallback = false;
        error = null;
        string configured = string.IsNullOrWhiteSpace(requestedDeviceName)
            ? string.Empty
            : requestedDeviceName;
        if (configured.Length > 0)
        {
            IOpenAlBackendSession? configuredSession = backend.TryOpen(
                configured,
                bufferCount,
                out string? configuredError);
            if (configuredSession is not null)
            {
                return configuredSession;
            }

            error = configuredError ?? "The configured device is unavailable.";
            if (!allowFallback)
            {
                return null;
            }

            IOpenAlBackendSession? defaultSession = backend.TryOpen(
                string.Empty,
                bufferCount,
                out string? defaultError);
            if (defaultSession is not null)
            {
                fallback = true;
                return defaultSession;
            }

            error = $"{error} Default device: {defaultError ?? "unavailable"}.";
            return null;
        }

        IOpenAlBackendSession? session = backend.TryOpen(string.Empty, bufferCount, out error);
        return session;
    }

    /// <summary>Enumerates the OpenAL playback devices visible to the process.</summary>
    /// <param name="logger">Optional logger for enumeration diagnostics.</param>
    /// <returns>Device names; the list may contain only the default device when enumeration is unsupported.</returns>
    public static IReadOnlyList<string> EnumerateDevices(IAppLogger? logger = null)
    {
        return BackendFor(logger).EnumerateDevices();
    }

    /// <summary>Drops buffered and queued samples after a machine reset or state load.</summary>
    public void Reset()
    {
        _silenceFramesRemaining = Math.Max(0, _syncOffsetFrames);
        _dropFramesRemaining = Math.Max(0, -_syncOffsetFrames);
        _flushRequested = true;
    }

    /// <inheritdoc />
    public void PushSample(uint packedSample)
    {
        if (_disposed)
        {
            return;
        }

        if (_dropFramesRemaining > 0)
        {
            _dropFramesRemaining--;
            return;
        }

        // Positive sync offsets delay the stream by queueing the entire silence prefix
        // ahead of the first real sample. The ring has enough extra capacity from
        // ComputeBufferConfiguration; if it is temporarily full, drop this incoming
        // sample rather than placing it ahead of the remaining silence.
        if (_silenceFramesRemaining > 0)
        {
            while (_silenceFramesRemaining > 0)
            {
                int frames = Math.Min(_silenceFramesRemaining, SilenceChunk.Length / 2);
                int written;
                lock (_ringGate)
                {
                    written = _ring.Write(SilenceChunk.AsSpan(0, frames * 2));
                }

                if (written <= 0)
                {
                    break;
                }

                _silenceFramesRemaining -= written;
                Interlocked.Add(ref _samplesPushed, written);
                if (written < frames)
                {
                    break;
                }
            }

            if (_silenceFramesRemaining > 0)
            {
                Interlocked.Increment(ref _samplesDropped);
                return;
            }
        }

        var sample = AudioSample.FromPacked(packedSample);
        _pushFrame[0] = sample.Left / 32768f;
        _pushFrame[1] = sample.Right / 32768f;
        int sampleWritten;
        lock (_ringGate)
        {
            sampleWritten = _ring.Write(_pushFrame);
        }

        if (sampleWritten == 1)
        {
            Interlocked.Increment(ref _samplesPushed);
        }
        else
        {
            Interlocked.Increment(ref _samplesDropped);
        }
    }

    private void PublishNotice(
        AudioDeviceNoticeKind kind,
        string message,
        string? deviceName = null,
        string? error = null)
    {
        var notice = new AudioDeviceNotice(
            kind,
            message,
            _requestedDeviceName.Length == 0 ? null : _requestedDeviceName,
            deviceName,
            error,
            Interlocked.Increment(ref _noticeSequence));
        _lastNotice = notice;
        EventHandler<AudioDeviceNoticeEventArgs>? handler = DeviceNotice;
        if (handler is null)
        {
            return;
        }

        try
        {
            handler(this, new AudioDeviceNoticeEventArgs(notice));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.Debug("Audio device notice handler failed.", exception);
        }
    }

    private void InitializeWaiting(string? openError)
    {
        _hasDevice = false;
        _currentDeviceName = null;
        _usingFallback = false;
        _everOpened = false;
        _lastDeviceName = null;
        _lastWasFallback = false;
        _waitStateNotified = true;
        string message = _requestedDeviceName.Length > 0
            ? $"Audio device '{_requestedDeviceName}' is unavailable; waiting for it to appear."
            : "No audio output device is available; waiting for one.";
        PublishNotice(AudioDeviceNoticeKind.DeviceWaiting, message, error: openError);
    }

    private void PublishWaitingIfNeeded(string? error)
    {
        if (_waitStateNotified)
        {
            return;
        }

        string message = _requestedDeviceName.Length > 0 && !_lastWasFallback
            ? $"Audio device '{_requestedDeviceName}' is unavailable; waiting for it to appear."
            : "No audio output device is available; waiting for one.";
        PublishNotice(AudioDeviceNoticeKind.DeviceWaiting, message, error: error);
        _waitStateNotified = true;
    }

    private void ActivateRecoveredSession(string? deviceName, bool fallback, string? fallbackError)
    {
        string display = string.IsNullOrWhiteSpace(deviceName)
            ? (fallback ? "the default device" : _requestedDeviceName)
            : deviceName;
        bool wasEverOpened = _everOpened;
        bool previousFallback = _lastWasFallback;
        string? previousDevice = _lastDeviceName;

        Interlocked.Increment(ref _deviceOpenCount);
        _hasDevice = true;
        _currentDeviceName = deviceName;
        _usingFallback = fallback;
        _everOpened = true;
        _lastDeviceName = deviceName;
        _lastWasFallback = fallback;
        _waitStateNotified = false;

        if (fallback && !previousFallback)
        {
            PublishNotice(
                AudioDeviceNoticeKind.DeviceFallback,
                $"Audio device '{_requestedDeviceName}' is unavailable; using '{display}'. "
                + "Retrying the configured device.",
                deviceName,
                fallbackError);
            return;
        }

        if (!fallback && previousFallback)
        {
            PublishNotice(
                AudioDeviceNoticeKind.DeviceSwitched,
                $"Audio switched to configured device '{display}'.",
                deviceName);
            return;
        }

        if (!wasEverOpened)
        {
            PublishNotice(
                AudioDeviceNoticeKind.DeviceOpened,
                $"Audio playback started on '{display}'.",
                deviceName);
            return;
        }

        if (!string.Equals(previousDevice, deviceName, StringComparison.Ordinal))
        {
            PublishNotice(
                AudioDeviceNoticeKind.DeviceSwitched,
                $"Audio moved to '{display}'.",
                deviceName);
            return;
        }

        PublishNotice(
            AudioDeviceNoticeKind.DeviceRestored,
            $"Audio playback restored on '{display}'.",
            deviceName);
    }

    private bool HandleFlush(ref ActiveSession? active)
    {
        _flushRequested = false;
        if (active is not null)
        {
            active.Session.SourceStop();
            if (active.Queued > 0
                && !active.Session.TryUnqueueBuffers(active.Queued, active.Unqueue, out string? error))
            {
                _lastAlError = error ?? "alSourceUnqueueBuffers failed.";
                Interlocked.Increment(ref _alErrors);
                lock (_ringGate)
                {
                    _ring.Clear();
                }

                return false;
            }

            active.Queued = 0;
            active.QueuedFrames = 0;
            active.Started = false;
            active.PlayRestartFailures = 0;
            active.StoppedChecks = 0;
            active.QueueErrors = 0;
            active.HealthErrors = 0;
            Array.Clear(active.BufferFrameCounts);
            active.FreeBuffers.Reset(active.Buffers);
            Interlocked.Exchange(ref _queuedBuffers, 0);
            Interlocked.Exchange(ref _queuedFrames, 0);
        }

        lock (_ringGate)
        {
            _ring.Clear();
        }

        return true;
    }

    private void MaintainSession(
        ref ActiveSession? active,
        long now,
        ref long nextRetryMs,
        ref long nextConfiguredRetryMs)
    {
        if (active is null)
        {
            return;
        }

        if (_usingFallback && _requestedDeviceName.Length > 0 && now >= nextConfiguredRetryMs)
        {
            nextConfiguredRetryMs = now + _retryIntervalMs;
            TrySwitchToConfigured(ref active);
            if (active is null)
            {
                nextRetryMs = now + _retryIntervalMs;
                return;
            }
        }

        bool connected;
        bool defaultChanged;
        try
        {
            connected = active.Session.IsConnected;
            defaultChanged = connected
                && (_requestedDeviceName.Length == 0 || _usingFallback)
                && IsDefaultDeviceChanged(active);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            HandleLoss(ref active, exception.Message, defaultChange: false);
            nextRetryMs = now + _retryIntervalMs;
            return;
        }

        if (!connected)
        {
            string name = _currentDeviceName ?? _requestedDeviceName;
            string reason = string.IsNullOrWhiteSpace(name)
                ? "The audio output device was disconnected."
                : $"The audio device '{name}' was disconnected.";
            HandleLoss(ref active, reason, defaultChange: false);
            nextRetryMs = now + _retryIntervalMs;
            return;
        }

        if (defaultChanged)
        {
            HandleLoss(ref active, "The default audio device changed.", defaultChange: true);
            nextRetryMs = now;
        }
    }

    private static bool IsDefaultDeviceChanged(ActiveSession active)
    {
        string? currentDefault = active.Session.GetDefaultDeviceName();
        if (string.IsNullOrWhiteSpace(currentDefault))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(active.DefaultDeviceName))
        {
            active.DefaultDeviceName = currentDefault;
            return false;
        }

        // Compare default-to-default transitions. Comparing the opened device name with
        // the OS default misidentifies non-Core-Audio OpenAL backends and virtual devices
        // on Windows as a perpetual change and causes an endless reopen loop.
        return !string.Equals(active.DefaultDeviceName, currentDefault, StringComparison.Ordinal);
    }

    private void TrySwitchToConfigured(ref ActiveSession? active)
    {
        IOpenAlBackendSession? candidate = _backend.TryOpen(
            _requestedDeviceName,
            _bufferCount,
            out _);
        if (candidate is null)
        {
            return;
        }

        string? previousDevice = _currentDeviceName;
        bool previousFallback = _usingFallback;
        try
        {
            if (!candidate.MakeCurrent() || candidate.Buffers.Length != _bufferCount)
            {
                DisposeSessionSafely(candidate, _logger);
                // The existing fallback session was never replaced; restore its context
                // and keep its state so the configured-device retry can continue.
                if (active is not null)
                {
                    try
                    {
                        if (!active.Session.MakeCurrent())
                        {
                            _logger.Debug("The fallback OpenAL context could not be restored after a failed device switch.");
                        }
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        _logger.Debug("Restoring the fallback OpenAL context failed.", exception);
                    }
                }

                return;
            }

            DisposeActiveSessionOnly(ref active);
            Interlocked.Increment(ref _deviceOpenCount);
            active = new ActiveSession(candidate, _logger);
            string? deviceName = candidate.DeviceName;
            _hasDevice = true;
            _currentDeviceName = deviceName;
            _usingFallback = false;
            _lastDeviceName = deviceName;
            _lastWasFallback = false;
            _waitStateNotified = false;
            string display = string.IsNullOrWhiteSpace(deviceName)
                ? _requestedDeviceName
                : deviceName;
            PublishNotice(
                AudioDeviceNoticeKind.DeviceSwitched,
                $"Audio switched to configured device '{display}'.",
                deviceName);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            DisposeSessionSafely(candidate, _logger);
            HandleSwitchBackFailure(previousDevice, previousFallback, exception.Message);
        }
    }

    private void HandleSwitchBackFailure(
        string? previousDevice,
        bool previousFallback,
        string reason)
    {
        _lastDeviceName = previousDevice;
        _lastWasFallback = previousFallback;
        _hasDevice = false;
        _currentDeviceName = null;
        _usingFallback = false;
        PublishNotice(
            AudioDeviceNoticeKind.DeviceLost,
            "Audio device failed while switching; retrying.",
            previousDevice,
            reason);
        _waitStateNotified = true;
    }

    private void HandleLoss(ref ActiveSession? active, string reason, bool defaultChange)
    {
        string? previousName = _currentDeviceName;
        bool previousFallback = _usingFallback;
        DisposeActiveSessionOnly(ref active);
        _lastDeviceName = previousName;
        _lastWasFallback = previousFallback;
        _hasDevice = false;
        _currentDeviceName = null;
        _usingFallback = false;
        if (defaultChange)
        {
            _waitStateNotified = false;
            return;
        }

        string label = previousName ?? _requestedDeviceName;
        string message = string.IsNullOrWhiteSpace(label)
            ? "The audio output device failed or disconnected; retrying."
            : $"Audio device '{label}' failed or disconnected; retrying.";
        PublishNotice(AudioDeviceNoticeKind.DeviceLost, message, previousName, reason);
        _waitStateNotified = true;
    }

    private void TryRecover(ref ActiveSession? active)
    {
        if (active is not null)
        {
            return;
        }

        IOpenAlBackendSession? session = TryOpenNewSession(
            _backend,
            _requestedDeviceName,
            _bufferCount,
            allowFallback: true,
            out bool fallback,
            out string? openError);
        if (session is null)
        {
            PublishWaitingIfNeeded(openError);
            return;
        }

        try
        {
            if (!session.MakeCurrent() || session.Buffers.Length != _bufferCount)
            {
                DisposeSessionSafely(session, _logger);
                PublishWaitingIfNeeded("The OpenAL context could not be made current on the audio thread.");
                return;
            }

            active = new ActiveSession(session, _logger);
            ActivateRecoveredSession(session.DeviceName, fallback, openError);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            DisposeSessionSafely(session, _logger);
            _logger.Debug("OpenAL audio recovery failed.", exception);
            PublishWaitingIfNeeded(exception.Message);
        }
    }

    private void DisposeActiveSessionOnly(ref ActiveSession? active)
    {
        ActiveSession? state = active;
        active = null;
        if (state is null)
        {
            return;
        }

        DisposeSessionSafely(state.Session, _logger);
        Interlocked.Exchange(ref _queuedBuffers, 0);
        Interlocked.Exchange(ref _queuedFrames, 0);
    }

    private static void DisposeSessionSafely(IOpenAlBackendSession? session, IAppLogger logger)
    {
        if (session is null)
        {
            return;
        }

        try
        {
            session.Dispose();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            logger.Debug("OpenAL session disposal failed.", exception);
        }
    }

    private int BufferSlot(ActiveSession state, uint name)
    {
        for (var i = 0; i < state.Buffers.Length; i++)
        {
            if (state.Buffers[i] == name)
            {
                return i;
            }
        }

        return -1;
    }

    private void RecordAlError(string? error)
    {
        Interlocked.Increment(ref _alErrors);
        _lastAlError = error ?? "OpenAL call failed.";
    }

    private int RingFramesAvailable()
    {
        lock (_ringGate)
        {
            return _ring.FramesAvailable;
        }
    }

    private bool ProcessActiveSession(ref ActiveSession? active)
    {
        ActiveSession? state = active;
        if (state is null)
        {
            return true;
        }

        IOpenAlBackendSession session = state.Session;
        var healthOk = true;
        if (!session.TryGetProcessedBuffers(out int processed, out string? processedError))
        {
            RecordAlError(processedError);
            healthOk = false;
            if (++state.HealthErrors >= HealthErrorFailureThreshold)
            {
                return false;
            }
        }
        else if (processed > 0)
        {
            if (!session.TryUnqueueBuffers(processed, state.Unqueue, out string? unqueueError))
            {
                RecordAlError(unqueueError);
                healthOk = false;
                if (++state.HealthErrors >= HealthErrorFailureThreshold)
                {
                    return false;
                }
            }
            else
            {
                for (var i = 0; i < processed; i++)
                {
                    var name = state.Unqueue[i];
                    var slot = BufferSlot(state, name);
                    if (slot >= 0)
                    {
                        state.QueuedFrames -= state.BufferFrameCounts[slot];
                        state.BufferFrameCounts[slot] = 0;
                    }

                    state.FreeBuffers.Return(name);
                }

                state.Queued = Math.Max(0, state.Queued - processed);
                Interlocked.Exchange(ref _queuedBuffers, state.Queued);
                Interlocked.Exchange(ref _queuedFrames, state.QueuedFrames);
            }
        }

        var batchPeak = 0f;
        while (state.Queued < _bufferCount && !_stop.IsCancellationRequested)
        {
            // The emulation emits a burst of samples once per video frame while the
            // device drains steadily, so build a lead in the ring before the first
            // block is queued. Without it the ring empties between bursts and the
            // device plays a gap.
            if (!state.Started && RingFramesAvailable() < _prefillFrames)
            {
                break;
            }

            // Only ever fill a buffer the source no longer owns. The queued count
            // is not a buffer index: OpenAL releases the oldest buffers first, so
            // indexing by it would rewrite audio that is still attached and about
            // to play, which is heard as clicks and time jumps.
            if (!state.FreeBuffers.TryRent(out var buffer))
            {
                break;
            }

            // Queue exactly what the emulation produced. The DSP emits whole
            // frames (735 samples at 60 Hz), so padding a short read to a fixed
            // block size would insert audible silence on nearly every block.
            // OpenAL accepts variable-size buffers, so concatenate the samples
            // as they arrive and never synthesise gaps.
            int frames;
            lock (_ringGate)
            {
                frames = _ring.Read(_floatFrames);
            }

            var underrun = false;
            if (frames == 0)
            {
                if (state.Queued > 0)
                {
                    // The queue still has buffered audio; wait for more samples
                    // rather than padding silence into the stream.
                    state.FreeBuffers.Return(buffer);
                    break;
                }

                // The queue is empty and the ring is dry: emit one silent block so
                // the source keeps running instead of underrunning and restarting.
                frames = _bufferFrames;
                Array.Clear(_floatFrames);
                underrun = true;
                Interlocked.Increment(ref _underrunBuffers);
            }

            var gain = _volume;
            var peak = 0f;
            for (var i = 0; i < frames * 2; i++)
            {
                var limited = AudioSoftLimiter.Limit(_floatFrames[i] * gain);
                var absolute = MathF.Abs(limited);
                if (absolute > peak)
                {
                    peak = absolute;
                }

                _samples[i] = (short)Math.Clamp(
                    (int)(limited * 32767f),
                    short.MinValue,
                    short.MaxValue);
            }

            if (peak > batchPeak)
            {
                batchPeak = peak;
            }

            if (!session.BufferData(buffer, _samples, frames, out string? dataError))
            {
                RecordAlError(dataError);
                _lastAlError = dataError ?? "alBufferData failed.";
                state.FreeBuffers.Return(buffer);
                if (++state.QueueErrors >= QueueErrorFailureThreshold)
                {
                    return false;
                }

                continue;
            }

            if (!session.TryQueueBuffer(buffer, out string? queueError))
            {
                RecordAlError(queueError);
                _lastAlError = queueError ?? "alSourceQueueBuffers failed.";
                state.FreeBuffers.Return(buffer);
                if (++state.QueueErrors >= QueueErrorFailureThreshold)
                {
                    return false;
                }

                continue;
            }

            state.QueueErrors = 0;
            var slot = BufferSlot(state, buffer);
            if (slot >= 0)
            {
                state.BufferFrameCounts[slot] = frames;
            }

            state.Queued++;
            state.QueuedFrames += frames;
            Interlocked.Exchange(ref _queuedBuffers, state.Queued);
            Interlocked.Exchange(ref _queuedFrames, state.QueuedFrames);

            if (!state.Started)
            {
                if (!session.TrySourcePlay(out string? playError))
                {
                    RecordAlError(playError);
                    _lastAlError = playError ?? "alSourcePlay failed.";
                    return false;
                }

                state.Started = true;
            }

            _tap?.Write(
                _samples.AsSpan(0, frames * 2),
                frames,
                RingFramesAvailable(),
                state.Queued,
                state.QueuedFrames,
                underrun,
                peak,
                null);
        }

        if (batchPeak > 0f)
        {
            Interlocked.Exchange(ref _peakBits, BitConverter.SingleToInt32Bits(batchPeak));
        }

        if (state.Started)
        {
            if (!session.TryGetSourcePlaying(out bool playing, out string? stateError))
            {
                RecordAlError(stateError);
                healthOk = false;
                if (++state.HealthErrors >= HealthErrorFailureThreshold)
                {
                    return false;
                }
            }
            else if (playing)
            {
                state.PlayRestartFailures = 0;
                state.StoppedChecks = 0;
            }
            else if (state.Queued > 0)
            {
                if (!session.TrySourcePlay(out string? playError))
                {
                    RecordAlError(playError);
                    _lastAlError = playError ?? "alSourcePlay failed.";
                    if (++state.PlayRestartFailures >= PlayRestartFailureThreshold)
                    {
                        return false;
                    }
                }
                else if (++state.StoppedChecks >= StoppedWithQueuedFailureThreshold)
                {
                    _lastAlError = "The OpenAL source stopped while buffers were queued.";
                    return false;
                }
            }
        }

        // Reset only after every health check in this pass succeeded, otherwise a
        // persistent unqueue or source-state failure never reaches the threshold.
        if (healthOk)
        {
            state.HealthErrors = 0;
        }

        return true;
    }

    private void FillLoop()
    {
        MultimediaThreadToken multimediaToken = default;
        ActiveSession? active = null;
        long nextHealthMs;
        long nextRetryMs;
        long nextConfiguredRetryMs;
        try
        {
            // Register as a multimedia thread so Windows schedules it ahead of ordinary
            // UI/render work. Without this the fill loop can miss its wake-up under load
            // and the device queue underruns, which is heard as crackle.
            multimediaToken = MultimediaThread.Begin("Pro Audio");

            IOpenAlBackendSession? initial = _initialSession;
            _initialSession = null;
            if (initial is not null)
            {
                try
                {
                    if (!initial.MakeCurrent() || initial.Buffers.Length != _bufferCount)
                    {
                        DisposeSessionSafely(initial, _logger);
                        HandleLoss(
                            ref active,
                            "The OpenAL context could not be made current on the audio thread.",
                            defaultChange: false);
                    }
                    else
                    {
                        active = new ActiveSession(initial, _logger);
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    DisposeSessionSafely(initial, _logger);
                    HandleLoss(ref active, exception.Message, defaultChange: false);
                }
            }

            long start = Environment.TickCount64;
            nextHealthMs = start + _healthCheckIntervalMs;
            nextRetryMs = start + _retryIntervalMs;
            nextConfiguredRetryMs = start + _retryIntervalMs;

            while (!_stop.IsCancellationRequested)
            {
                long now = Environment.TickCount64;
                try
                {
                    if (_flushRequested && !HandleFlush(ref active))
                    {
                        HandleLoss(
                            ref active,
                            _lastAlError ?? "The OpenAL queue could not be flushed.",
                            defaultChange: false);
                        nextRetryMs = now + _retryIntervalMs;
                        Thread.Sleep(2);
                        continue;
                    }

                    if (active is null)
                    {
                        if (now >= nextRetryMs)
                        {
                            nextRetryMs = now + _retryIntervalMs;
                            TryRecover(ref active);
                            if (active is not null)
                            {
                                nextHealthMs = now + _healthCheckIntervalMs;
                                nextConfiguredRetryMs = now + _retryIntervalMs;
                            }
                        }

                        Thread.Sleep(2);
                        continue;
                    }

                    if (now >= nextHealthMs)
                    {
                        nextHealthMs = now + _healthCheckIntervalMs;
                        MaintainSession(ref active, now, ref nextRetryMs, ref nextConfiguredRetryMs);
                        if (active is null)
                        {
                            Thread.Sleep(2);
                            continue;
                        }
                    }

                    if (!ProcessActiveSession(ref active))
                    {
                        HandleLoss(
                            ref active,
                            _lastAlError ?? "The OpenAL device stopped responding.",
                            defaultChange: false);
                        nextRetryMs = now + _retryIntervalMs;
                        Thread.Sleep(2);
                        continue;
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _logger.Debug("OpenAL audio output error; recovering.", exception);
                    HandleLoss(ref active, exception.Message, defaultChange: false);
                    nextRetryMs = now + _retryIntervalMs;
                }

                Thread.Sleep(2);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A lost device or driver failure must not crash emulation.
            _deviceFailed = true;
            _logger.WithoutBugReport().Error(
                "OpenAL audio fill loop stopped; the device failed.",
                exception);
        }
        finally
        {
            DisposeActiveSessionOnly(ref active);
            IOpenAlBackendSession? leftover = _initialSession;
            _initialSession = null;
            if (leftover is not null)
            {
                DisposeSessionSafely(leftover, _logger);
            }

            _hasDevice = false;
            _currentDeviceName = null;
            _usingFallback = false;
            multimediaToken.Dispose();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();
        if (!_thread.Join(1000))
        {
            // The fill thread is stuck inside an OpenAL call. Leave the shared context
            // and tap alive rather than destroying objects it may still be using.
            _logger.WithoutBugReport().Warning(
                "The OpenAL fill thread did not stop within the shutdown window.");
            return;
        }

        _tap?.Dispose();
        _stop.Dispose();
    }
}

/// <summary>OpenAL queue sizing derived from a requested latency.</summary>
/// <param name="BufferFrames">Frames per queued OpenAL buffer.</param>
/// <param name="BufferCount">Maximum queued buffers.</param>
/// <param name="PrefillFrames">Ring frames buffered before playback starts.</param>
/// <param name="RingCapacityFrames">Suggested ring-buffer capacity.</param>
/// <param name="SyncOffsetFrames">
/// Positive frames of silence inserted before the stream, or negative frames dropped from
/// the head. Zero keeps the historical queue shape.
/// </param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct AudioBufferConfiguration(
    int BufferFrames,
    int BufferCount,
    int PrefillFrames,
    int RingCapacityFrames,
    int SyncOffsetFrames = 0);
