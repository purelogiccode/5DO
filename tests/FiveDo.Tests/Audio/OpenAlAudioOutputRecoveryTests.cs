using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using FiveDo.Audio;
using FiveDo.Core;

namespace FiveDo.Tests.Audio;

public sealed class OpenAlAudioOutputRecoveryTests
{
    private const string Speakers = "OpenAL Soft on Speakers";
    private const string Headphones = "OpenAL Soft on Headphones";
    private const string Hdmi = "OpenAL Soft on HDMI";

    [Fact]
    public void FailedSwitchToConfigured_KeepsFallbackSessionActive()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.AddDevice(Headphones, connected: false);

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: Headphones,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.True(output.HasDevice);
        Assert.True(output.IsUsingFallbackDevice);
        Assert.Equal(Speakers, output.CurrentDeviceName);
        PushConstantFrames(output, 5000);
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Fallback device did not queue audio.");

        environment.FailMakeCurrentForSession = 2;
        environment.SetConnected(Headphones, connected: true);
        Assert.True(
            WaitUntil(() => environment.SessionsOpened >= 2),
            "The configured-device retry did not open a candidate session.");
        Thread.Sleep(80);
        Assert.True(output.HasDevice);
        Assert.True(output.IsUsingFallbackDevice);
        Assert.Equal(Speakers, output.CurrentDeviceName);
        Assert.False(output.DeviceFailed);

        environment.FailMakeCurrentForSession = 0;
        Assert.True(
            WaitUntil(
                output,
                target => IsOnDevice(target, Headphones) && !target.IsUsingFallbackDevice),
            "Output did not switch after the candidate context failure cleared.");

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void DefaultDeviceChange_SwitchesSessionAndKeepsRawAudioHash()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.AddDevice(Headphones);

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.True(output.HasDevice);
        Assert.Equal(Speakers, output.CurrentDeviceName);
        Assert.Equal(1, output.DeviceOpenCount);

        var hashing = new HashingAudioSink(output);
        var expected = new PcmHasher();
        var notices = Subscribe(output);
        PushDeterministicFrames(hashing, expected, frameCount: 5000);
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Initial device did not queue audio.");

        environment.DefaultDevice = Headphones;
        Assert.True(
            WaitUntil(output, target => IsOnDevice(target, Headphones)),
            "Output did not move to the new default device.");
        Assert.Equal(2, output.DeviceOpenCount);
        Assert.True(WaitUntil(() => HasNotice(notices, notice =>
            notice.Kind == AudioDeviceNoticeKind.DeviceSwitched
            && notice.Message.Contains(Headphones, StringComparison.Ordinal))));

        environment.SetConnected(Headphones, connected: false);
        environment.DefaultDevice = Speakers;
        Assert.True(
            WaitUntil(output, target => IsOnDevice(target, Speakers)),
            "Output did not return to the previous device after disconnect.");
        Assert.Equal(3, output.DeviceOpenCount);
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceLost)));
        Assert.True(WaitUntil(() => HasNotice(notices, notice =>
            notice.Kind is AudioDeviceNoticeKind.DeviceRestored or AudioDeviceNoticeKind.DeviceSwitched)));

        PushDeterministicFrames(hashing, expected, frameCount: 2000);
        Assert.Equal(expected.Hash, hashing.Hash);
        Assert.Equal(expected.SampleCount, hashing.SampleCount);
        Assert.Equal(7000, output.SamplesPushed);
        Assert.False(output.DeviceFailed);
        output.Dispose();
    }

    [Fact]
    public void MissingDefaultDevice_WaitsAndStartsWhenEndpointAppears()
    {
        var environment = new FakeOpenAlEnvironment();
        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.False(output.HasDevice);
        Assert.Equal(AudioDeviceNoticeKind.DeviceWaiting, output.LastNotice?.Kind);
        Assert.False(output.DeviceFailed);

        var notices = Subscribe(output);
        environment.AddDevice(Headphones);
        environment.DefaultDevice = Headphones;
        Assert.True(
            WaitUntil(output, target => IsOnDevice(target, Headphones)),
            "Output did not start when an endpoint appeared.");
        Assert.Equal(1, output.DeviceOpenCount);
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceOpened)));
        Assert.False(output.DeviceFailed);

        PushConstantFrames(output, 5000);
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Endpoint never queued audio.");
        output.Dispose();
    }

    [Fact]
    public void ConfiguredDeviceMissing_FallsBackToDefaultAndReturnsWhenAvailable()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: Headphones,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.True(output.HasDevice);
        Assert.True(output.IsUsingFallbackDevice);
        Assert.Equal(Speakers, output.CurrentDeviceName);
        Assert.Equal(Headphones, output.RequestedDeviceName);
        AudioDeviceNotice fallbackNotice = output.LastNotice!;
        Assert.Equal(AudioDeviceNoticeKind.DeviceFallback, fallbackNotice.Kind);
        Assert.Contains(Headphones, fallbackNotice.Message, StringComparison.Ordinal);
        Assert.Equal(Headphones, fallbackNotice.RequestedDevice);
        Assert.Equal(Speakers, fallbackNotice.DeviceName);
        Assert.True(fallbackNotice.Sequence > 0);
        Assert.False(string.IsNullOrWhiteSpace(fallbackNotice.Error));

        var notices = Subscribe(output);
        PushConstantFrames(output, 5000);
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Fallback device did not queue audio.");

        environment.AddDevice(Headphones);
        Assert.True(
            WaitUntil(
                output,
                target => IsOnDevice(target, Headphones) && !target.IsUsingFallbackDevice),
            "Output did not return to the configured device.");
        Assert.Equal(2, output.DeviceOpenCount);
        Assert.True(WaitUntil(() => HasNotice(notices, notice =>
            notice.Kind == AudioDeviceNoticeKind.DeviceSwitched
            && notice.Message.Contains(Headphones, StringComparison.Ordinal))));
        Assert.True(
            WaitUntil(() => environment.SessionsDisposed == 1),
            "The fallback session was not disposed after switching.");

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void ConfiguredDeviceDisconnect_FallsBackAndReconnects()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.AddDevice(Headphones);

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: Headphones,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.True(output.HasDevice);
        Assert.Equal(Headphones, output.CurrentDeviceName);
        Assert.False(output.IsUsingFallbackDevice);

        var notices = Subscribe(output);
        environment.SetConnected(Headphones, connected: false);
        Assert.True(
            WaitUntil(
                output,
                target => IsOnDevice(target, Speakers) && target.IsUsingFallbackDevice),
            "Output did not fall back to the default device after disconnecting.");
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceLost)));
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceFallback)));

        environment.SetConnected(Headphones, connected: true);
        Assert.True(
            WaitUntil(
                output,
                target => IsOnDevice(target, Headphones) && !target.IsUsingFallbackDevice),
            "Output did not reconnect to the configured device.");
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceSwitched)));
        Assert.Equal(3, output.DeviceOpenCount);
        Assert.False(output.DeviceFailed);

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void ExplicitDeviceSelection_IgnoresDefaultDeviceChanges()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.AddDevice(Headphones);
        environment.AddDevice(Hdmi);

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: Headphones,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.Equal(Headphones, output.CurrentDeviceName);
        var notices = Subscribe(output);

        environment.DefaultDevice = Hdmi;
        Thread.Sleep(80);
        Assert.Equal(Headphones, output.CurrentDeviceName);
        Assert.Equal(1, output.DeviceOpenCount);
        lock (notices)
        {
            Assert.DoesNotContain(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceSwitched);
        }

        output.Dispose();
    }

    [Fact]
    public void FillLoopException_RecoversWithoutStoppingTheOutput()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.ThrowOnQueueForSession = 1;

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        var notices = Subscribe(output);
        PushConstantFrames(output, 5000);

        Assert.True(
            WaitUntil(output, target => target.DeviceOpenCount >= 2 && target.HasDevice),
            "Fill-loop exception did not reopen the device.");
        Assert.False(output.DeviceFailed);
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceLost)));
        Assert.True(WaitUntil(() => HasNotice(notices, notice =>
            notice.Kind is AudioDeviceNoticeKind.DeviceRestored or AudioDeviceNoticeKind.DeviceSwitched)));
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Recovered output did not queue audio.");

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void QueueErrors_RecoverAndCountErrors()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.FailQueueForSession = 1;

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        var notices = Subscribe(output);
        PushConstantFrames(output, 5000);

        Assert.True(
            WaitUntil(output, target => target.DeviceOpenCount >= 2 && target.HasDevice),
            "Queue errors did not trigger recovery.");
        Assert.True(output.AlErrors >= 4, $"Expected at least 4 OpenAL errors, saw {output.AlErrors}.");
        Assert.False(output.DeviceFailed);
        Assert.True(WaitUntil(() => HasNotice(notices, notice => notice.Kind == AudioDeviceNoticeKind.DeviceLost)));
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Recovered output did not queue audio.");

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void DefaultNameMismatch_DoesNotLoopWhenOpenedDeviceIsNotTheOsEndpointName()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
            ReportedDefaultDevice = Headphones,
        };
        environment.AddDevice(Speakers);
        environment.AddDevice(Headphones);

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        Assert.True(output.HasDevice);
        Assert.Equal(Speakers, output.CurrentDeviceName);
        PushConstantFrames(output, 5000);
        Assert.True(WaitUntil(output, target => target.QueuedBuffers > 0), "Output did not queue audio.");

        Thread.Sleep(120);
        Assert.Equal(1, output.DeviceOpenCount);
        Assert.Equal(Speakers, output.CurrentDeviceName);
        Assert.False(output.DeviceFailed);
        output.Dispose();
    }

    [Fact]
    public void UnqueueFailures_RecoverAfterPersistentErrors()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.FailUnqueueForSession = 1;

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        PushConstantFrames(output, 5000);

        Assert.True(
            WaitUntil(output, target => target.DeviceOpenCount >= 2 && target.HasDevice),
            "Persistent unqueue failures did not trigger recovery.");
        Assert.False(output.DeviceFailed);
        Assert.True(output.AlErrors >= 4, $"Expected at least 4 OpenAL errors, saw {output.AlErrors}.");

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void SourceStateFailures_RecoverAfterPersistentErrors()
    {
        var environment = new FakeOpenAlEnvironment
        {
            DefaultDevice = Speakers,
        };
        environment.AddDevice(Speakers);
        environment.FailSourceStateForSession = 1;

        OpenAlAudioOutput? output = CreateOutput(
            environment,
            requestedDevice: null,
            retryWhenUnavailable: true);
        Assert.NotNull(output);
        PushConstantFrames(output, 5000);

        Assert.True(
            WaitUntil(output, target => target.DeviceOpenCount >= 2 && target.HasDevice),
            "Persistent source-state failures did not trigger recovery.");
        Assert.False(output.DeviceFailed);
        Assert.True(output.AlErrors >= 4, $"Expected at least 4 OpenAL errors, saw {output.AlErrors}.");

        output.Dispose();
        AssertNoLeaks(environment);
    }

    [Fact]
    public void StrictTryCreate_WhenDeviceAbsent_ReturnsNull()
    {
        var environment = new FakeOpenAlEnvironment();
        OpenAlAudioOutput? output = OpenAlAudioOutput.TryCreateForTests(
            OpenAlAudioOutput.ComputeBufferConfiguration(100),
            deviceName: null,
            retryWhenUnavailable: false,
            environment,
            healthCheckIntervalMs: 10,
            retryIntervalMs: 10,
            out string? error);

        Assert.Null(output);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    private static OpenAlAudioOutput? CreateOutput(
        FakeOpenAlEnvironment environment,
        string? requestedDevice,
        bool retryWhenUnavailable)
    {
        return OpenAlAudioOutput.TryCreateForTests(
            OpenAlAudioOutput.ComputeBufferConfiguration(100),
            requestedDevice,
            retryWhenUnavailable,
            environment,
            healthCheckIntervalMs: 10,
            retryIntervalMs: 10,
            out _);
    }

    private static List<AudioDeviceNotice> Subscribe(OpenAlAudioOutput output)
    {
        var notices = new List<AudioDeviceNotice>();
        output.DeviceNotice += (_, args) =>
        {
            lock (notices)
            {
                notices.Add(args.Notice);
            }
        };
        return notices;
    }

    private static void PushConstantFrames(OpenAlAudioOutput output, int frameCount)
    {
        uint sample = new AudioSample(1200, -1200).Packed;
        for (var i = 0; i < frameCount; i++)
        {
            output.PushSample(sample);
        }
    }

    private static void PushDeterministicFrames(
        HashingAudioSink sink,
        PcmHasher expected,
        int frameCount)
    {
        for (var i = 0; i < frameCount; i++)
        {
            var value = (short)((i % 2000) - 1000);
            uint packed = new AudioSample(value, (short)-value).Packed;
            sink.PushSample(packed);
            expected.Add(packed);
        }
    }

    private static bool HasNotice(
        List<AudioDeviceNotice> notices,
        Func<AudioDeviceNotice, bool> predicate)
    {
        lock (notices)
        {
            return notices.Exists(notice => predicate(notice));
        }
    }
    private static bool IsOnDevice(OpenAlAudioOutput output, string deviceName)
    {
        return output.HasDevice
            && string.Equals(output.CurrentDeviceName, deviceName, StringComparison.Ordinal);
    }
    private static bool WaitUntil(Func<bool> condition, int timeoutMilliseconds = 4000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return condition();
    }

    private static bool WaitUntil(
        OpenAlAudioOutput output,
        Func<OpenAlAudioOutput, bool> condition,
        int timeoutMilliseconds = 4000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
        {
            if (condition(output))
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return condition(output);
    }

    private static void AssertNoLeaks(FakeOpenAlEnvironment environment)
    {
        Assert.True(
            WaitUntil(() => environment.SessionsDisposed == environment.SessionsOpened),
            $"Sessions opened={environment.SessionsOpened}, disposed={environment.SessionsDisposed}.");
        Assert.Equal(environment.SourcesAllocated, environment.SourcesDeleted);
        Assert.Equal(environment.BuffersAllocated, environment.BuffersDeleted);
        Assert.Equal(0, environment.ActiveSessions);
    }

    private sealed class FakeOpenAlEnvironment : IOpenAlBackendFactory
    {
        private readonly Lock _gate = new();
        private readonly List<FakeDevice> _devices = [];
        private uint _nextSource = 1;
        private uint _nextBuffer = 1;
        private int _sessionsOpened;

        public string? DefaultDevice { get; set; }

        public string? ReportedDefaultDevice { get; set; }

        public int SessionsOpened
        {
            get
            {
                lock (_gate)
                {
                    return _sessionsOpened;
                }
            }
        }

        public int SessionsDisposed { get; private set; }

        public int ActiveSessions { get; private set; }

        public int SourcesAllocated { get; private set; }

        public int SourcesDeleted { get; private set; }

        public int BuffersAllocated { get; private set; }

        public int BuffersDeleted { get; private set; }

        public int ThrowOnQueueForSession { get; set; }

        public int FailQueueForSession { get; set; }

        public int FailUnqueueForSession { get; set; }

        public int FailSourceStateForSession { get; set; }

        public int FailMakeCurrentForSession { get; set; }

        public void AddDevice(string name, bool connected = true)
        {
            lock (_gate)
            {
                _devices.Add(new FakeDevice(name, connected));
            }
        }

        public void SetConnected(string name, bool connected)
        {
            lock (_gate)
            {
                foreach (FakeDevice device in _devices)
                {
                    if (string.Equals(device.Name, name, StringComparison.Ordinal))
                    {
                        device.Connected = connected;
                        return;
                    }
                }
            }
        }

        public bool HasRuntime(out string? error)
        {
            error = null;
            return true;
        }

        public IReadOnlyList<string> EnumerateDevices()
        {
            lock (_gate)
            {
                var names = new List<string>();
                foreach (FakeDevice device in _devices)
                {
                    if (device.Connected)
                    {
                        names.Add(device.Name);
                    }
                }

                return names;
            }
        }

        public IOpenAlBackendSession? TryOpen(
            string requestedDeviceName,
            int bufferCount,
            out string? error)
        {
            lock (_gate)
            {
                FakeDevice? device;
                if (string.IsNullOrWhiteSpace(requestedDeviceName))
                {
                    device = DefaultDevice is null
                        ? null
                        : _devices.Find(item => string.Equals(
                            item.Name,
                            DefaultDevice,
                            StringComparison.Ordinal));
                }
                else
                {
                    device = _devices.Find(item => string.Equals(
                        item.Name,
                        requestedDeviceName,
                        StringComparison.Ordinal));
                }

                if (device is null || !device.Connected)
                {
                    error = "No OpenAL playback device was found.";
                    return null;
                }

                _sessionsOpened++;
                ActiveSessions++;
                SourcesAllocated++;
                BuffersAllocated += bufferCount;
                uint source = _nextSource++;
                var buffers = new uint[bufferCount];
                for (var i = 0; i < bufferCount; i++)
                {
                    buffers[i] = _nextBuffer++;
                }

                var session = new FakeSession(
                    this,
                    device,
                    source,
                    buffers,
                    _sessionsOpened);
                error = null;
                return session;
            }
        }

        internal bool IsDeviceConnected(FakeDevice device)
        {
            lock (_gate)
            {
                return device.Connected;
            }
        }

        internal void OnDispose(FakeSession session)
        {
            lock (_gate)
            {
                SessionsDisposed++;
                ActiveSessions--;
                SourcesDeleted++;
                BuffersDeleted += session.Buffers.Length;
            }
        }
    }

    private sealed class FakeDevice
    {
        public FakeDevice(string name, bool connected)
        {
            Name = name;
            Connected = connected;
        }

        public string Name { get; }

        public bool Connected { get; set; }
    }

    private sealed class FakeSession : IOpenAlBackendSession
    {
        private readonly FakeOpenAlEnvironment _environment;
        private readonly FakeDevice _device;
        private readonly uint[] _buffers;
        private readonly List<uint> _queued = [];
        private readonly int _ordinal;
        private bool _playing;
        private bool _disposed;

        public FakeSession(
            FakeOpenAlEnvironment environment,
            FakeDevice device,
            uint source,
            uint[] buffers,
            int ordinal)
        {
            _environment = environment;
            _device = device;
            Source = source;
            _buffers = buffers;
            _ordinal = ordinal;
        }

        public string DeviceName => _device.Name;

        public uint Source { get; }

        public uint[] Buffers => _buffers;

        public bool IsConnected => _environment.IsDeviceConnected(_device);

        public bool MakeCurrent() =>
            _environment.FailMakeCurrentForSession == 0
            || _ordinal < _environment.FailMakeCurrentForSession;

        public string? GetDefaultDeviceName() =>
            _environment.ReportedDefaultDevice ?? _environment.DefaultDevice;

        public bool BufferData(uint buffer, short[] samples, int frames, out string? error)
        {
            if (frames <= 0 || frames * 2 > samples.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(frames));
            }

            error = null;
            return true;
        }

        public bool TryQueueBuffer(uint buffer, out string? error)
        {
            if (_environment.ThrowOnQueueForSession == _ordinal)
            {
                throw new InvalidOperationException("Simulated OpenAL driver failure.");
            }

            if (_environment.FailQueueForSession == _ordinal)
            {
                error = "InvalidOperation";
                return false;
            }

            _queued.Add(buffer);
            error = null;
            return true;
        }

        public bool TryGetProcessedBuffers(out int processed, out string? error)
        {
            processed = _queued.Count;
            error = null;
            return true;
        }

        public bool TryUnqueueBuffers(int count, uint[] destination, out string? error)
        {
            if (_environment.FailUnqueueForSession == _ordinal
                || count > _queued.Count
                || count > destination.Length)
            {
                error = "InvalidOperation";
                return false;
            }

            for (var i = 0; i < count; i++)
            {
                destination[i] = _queued[i];
            }

            _queued.RemoveRange(0, count);
            error = null;
            return true;
        }

        public bool TryGetSourcePlaying(out bool playing, out string? error)
        {
            if (_environment.FailSourceStateForSession == _ordinal)
            {
                playing = false;
                error = "InvalidOperation";
                return false;
            }

            playing = _playing;
            error = null;
            return true;
        }

        public bool TrySourcePlay(out string? error)
        {
            _playing = true;
            error = null;
            return true;
        }

        public void SourceStop()
        {
            _playing = false;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _environment.OnDispose(this);
        }
    }
}
