using System;
using System.Collections.Generic;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.Audio;
using FiveDo.Host;
using FiveDo.Host.Osd;

namespace FiveDo.Tests.Frontend;

public sealed class AudioOutputControllerTests
{
    [Fact]
    public void Constructor_ReadsInitialAudioSettingsWithoutOpeningADevice()
    {
        using var controller = CreateController(
            new AppSettings
            {
                AudioDevice = "Test Device",
                AudioChannelSwap = true,
                AudioTimeStretchEnabled = true,
                AudioTimeStretchMaxSpeed = 3,
            },
            out _);

        Assert.Null(controller.Output);
        Assert.True(controller.ChannelSwap);
        Assert.True(controller.TimeStretchEnabled);
        Assert.Equal(3, controller.TimeStretchMaxSpeed);
        Assert.False(controller.IsTimeStretchActive);
    }

    [Fact]
    public void ApplySettings_CreatesOutputAndRefreshesMachineSink()
    {
        var settings = new AppSettings
        {
            AudioEnabled = true,
            AudioDevice = "USB DAC",
            AudioBufferMilliseconds = 80,
            AudioSyncMilliseconds = -20,
            Volume = 0.6f,
        };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        var refreshes = 0;

        controller.ApplySettings(settings, hasMachine: true, () => refreshes++);

        FakeLiveAudioOutput output = Assert.Single(outputs);
        Assert.Same(output, controller.Output);
        Assert.Equal("USB DAC", output.CreatedDevice);
        Assert.Equal(80, output.CreatedBufferMilliseconds);
        Assert.Equal(-20, output.CreatedSyncMilliseconds);
        Assert.Equal(0.6f, output.Volume);
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public void ApplySettings_ReusesOutputAndUpdatesVolumeWhenConfigurationMatches()
    {
        var settings = new AppSettings
        {
            AudioEnabled = true,
            AudioDevice = "USB DAC",
            AudioBufferMilliseconds = 100,
            Volume = 0.5f,
        };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        var refreshes = 0;

        settings.Volume = 0.25f;
        controller.ApplySettings(settings, hasMachine: true, () => refreshes++);

        FakeLiveAudioOutput output = Assert.Single(outputs);
        Assert.Equal(0.25f, output.Volume);
        Assert.False(output.Disposed);
        Assert.Equal(0, refreshes);
    }

    [Theory]
    [InlineData("AudioChannelSwap")]
    [InlineData("AudioTimeStretchEnabled")]
    [InlineData("AudioTimeStretchMaxSpeed")]
    public void ApplySettings_ChannelOrTimeStretchChangeRebuildsSinkWithSameOutput(string changedSetting)
    {
        var settings = new AppSettings { AudioEnabled = true };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        var refreshes = 0;

        switch (changedSetting)
        {
            case "AudioChannelSwap":
                settings.AudioChannelSwap = true;
                break;
            case "AudioTimeStretchEnabled":
                settings.AudioTimeStretchEnabled = true;
                break;
            default:
                settings.AudioTimeStretchMaxSpeed = 2;
                break;
        }

        controller.ApplySettings(settings, hasMachine: true, () => refreshes++);

        Assert.Single(outputs);
        Assert.False(outputs[0].Disposed);
        Assert.Equal(1, refreshes);
        Assert.Equal(settings.AudioChannelSwap, controller.ChannelSwap);
        Assert.Equal(settings.AudioTimeStretchEnabled, controller.TimeStretchEnabled);
        Assert.Equal(settings.AudioTimeStretchMaxSpeed, controller.TimeStretchMaxSpeed);
    }

    [Fact]
    public void ApplySettings_DisablesOutput_RefreshesSinkBeforeDisposeAndUnsubscribes()
    {
        var settings = new AppSettings { AudioEnabled = true };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        var order = new List<string>();
        FakeLiveAudioOutput output = outputs[0];
        output.OnDispose = () => order.Add("dispose");
        settings.AudioEnabled = false;

        controller.ApplySettings(settings, hasMachine: true, () => order.Add("refresh"));

        Assert.Null(controller.Output);
        Assert.True(output.Disposed);
        Assert.False(output.HasEventSubscribers);
        Assert.Equal(["refresh", "dispose"], order);
    }

    [Fact]
    public void ApplySettings_WhenDisableRefreshThrows_KeepsOutputAndRetiresOnRetry()
    {
        var settings = new AppSettings { AudioEnabled = true };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput output = outputs[0];
        settings.AudioEnabled = false;

        Assert.Throws<InvalidOperationException>(
            () => controller.ApplySettings(settings, hasMachine: true, () => throw new InvalidOperationException("stopping")));

        Assert.Same(output, controller.Output);
        Assert.False(output.Disposed);
        Assert.True(output.HasEventSubscribers);

        controller.ApplySettings(settings, hasMachine: true, () => { });

        Assert.Null(controller.Output);
        Assert.True(output.Disposed);
        Assert.False(output.HasEventSubscribers);
    }

    [Fact]
    public void ApplySettings_WhenReplacementRefreshThrows_RollsBackAndDisposesReplacement()
    {
        var settings = new AppSettings { AudioEnabled = true, AudioDevice = "First" };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput first = outputs[0];
        settings.AudioDevice = "Second";

        Assert.Throws<InvalidOperationException>(
            () => controller.ApplySettings(settings, hasMachine: true, () => throw new InvalidOperationException("stopping")));

        Assert.Equal(2, outputs.Count);
        Assert.Same(first, controller.Output);
        Assert.False(first.Disposed);
        Assert.True(outputs[1].Disposed);
        Assert.False(outputs[1].HasEventSubscribers);

        controller.ApplySettings(settings, hasMachine: true, () => { });

        Assert.Equal(3, outputs.Count);
        Assert.Same(outputs[2], controller.Output);
        Assert.Equal("Second", outputs[2].CreatedDevice);
        Assert.True(first.Disposed);
    }

    [Fact]
    public void ApplySettings_WhenChannelChangeRefreshThrows_RestoresChannelSettings()
    {
        var settings = new AppSettings { AudioEnabled = true };
        using var controller = CreateController(settings, out _);
        controller.EnsureInitialized(settings);
        settings.AudioChannelSwap = true;

        Assert.Throws<InvalidOperationException>(
            () => controller.ApplySettings(settings, hasMachine: true, () => throw new InvalidOperationException("stopping")));

        Assert.False(controller.ChannelSwap);

        var refreshes = 0;
        controller.ApplySettings(settings, hasMachine: true, () => refreshes++);

        Assert.True(controller.ChannelSwap);
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public void ApplySettings_WhenDisablingWithoutOutput_StillRefreshesSinkForMachine()
    {
        var settings = new AppSettings { AudioEnabled = false };
        using var controller = CreateController(settings, out _);
        var refreshes = 0;

        controller.ApplySettings(settings, hasMachine: true, () => refreshes++);

        Assert.Equal(1, refreshes);
        Assert.Null(controller.Output);
    }

    [Fact]
    public void ApplySettings_RecreatesOutputOnConfigurationChangeAndRetiresPrevious()
    {
        var settings = new AppSettings
        {
            AudioEnabled = true,
            AudioDevice = "First",
        };
        using var controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput first = outputs[0];
        var order = new List<string>();
        first.OnDispose = () => order.Add("dispose-first");
        settings.AudioDevice = "Second";

        controller.ApplySettings(settings, hasMachine: true, () => order.Add("refresh"));

        Assert.Equal(2, outputs.Count);
        Assert.Same(outputs[1], controller.Output);
        Assert.Equal("Second", outputs[1].CreatedDevice);
        Assert.True(first.Disposed);
        Assert.False(outputs[1].Disposed);
        Assert.Equal(["refresh", "dispose-first"], order);
    }

    [Fact]
    public void ApplySettings_WhenReplacementFails_KeepsPreviousOutput()
    {
        var settings = new AppSettings { AudioEnabled = true };
        using var controller = CreateController(
            settings,
            out List<FakeLiveAudioOutput> outputs,
            failAfterFirst: true);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput first = outputs[0];
        settings.AudioBufferMilliseconds = 200;
        var refreshes = 0;

        controller.ApplySettings(settings, hasMachine: true, () => refreshes++);

        Assert.Same(first, controller.Output);
        Assert.False(first.Disposed);
        Assert.Equal(0, refreshes);
    }

    [Fact]
    public void BuildLiveSink_WrapsChannelSwapAndTimeStretchWhenEnabled()
    {
        var settings = new AppSettings
        {
            AudioEnabled = true,
            AudioChannelSwap = true,
            AudioTimeStretchEnabled = true,
            AudioTimeStretchMaxSpeed = 4,
        };
        using var controller = CreateController(settings, out _);
        controller.EnsureInitialized(settings);

        IAudioSink? sink = controller.BuildLiveSink();

        Assert.IsType<TimeStretchAudioSink>(sink);
        Assert.Same(sink, controller.TimeStretchSink);
        Assert.True(controller.IsTimeStretchActive);
    }

    [Fact]
    public void BuildLiveSink_ReturnsNullWhenOutputUnavailable()
    {
        var settings = new AppSettings { AudioEnabled = true };
        using var controller = CreateController(settings, out _, failFirst: true);

        Assert.Null(controller.Output);
        Assert.Null(controller.BuildLiveSink());
        Assert.Null(controller.TimeStretchSink);
    }

    [Fact]
    public void DeviceNotices_AreMarshaledFilteredAndDeduplicated()
    {
        var settings = new AppSettings { AudioEnabled = true };
        var notices = new List<(string Message, OsdSeverity Severity)>();
        using var controller = CreateController(
            settings,
            out List<FakeLiveAudioOutput> outputs,
            notices: notices);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput output = outputs[0];

        output.RaiseNotice(new AudioDeviceNotice(
            AudioDeviceNoticeKind.DeviceLost,
            "Device lost",
            null,
            null,
            null,
            Sequence: 1));
        output.RaiseNotice(new AudioDeviceNotice(
            AudioDeviceNoticeKind.DeviceLost,
            "Duplicate",
            null,
            null,
            null,
            Sequence: 1));
        output.RaiseNotice(new AudioDeviceNotice(
            AudioDeviceNoticeKind.DeviceRestored,
            "Restored",
            null,
            null,
            null,
            Sequence: 2));

        Assert.Equal(2, notices.Count);
        Assert.Equal(("Device lost", OsdSeverity.Warning), notices[0]);
        Assert.Equal(("Restored", OsdSeverity.Success), notices[1]);
    }

    [Fact]
    public void DeviceNotices_FromReplacedOutputAreIgnored()
    {
        var settings = new AppSettings { AudioEnabled = true };
        var notices = new List<(string Message, OsdSeverity Severity)>();
        using var controller = CreateController(
            settings,
            out List<FakeLiveAudioOutput> outputs,
            notices: notices);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput first = outputs[0];
        settings.AudioBufferMilliseconds = 200;
        controller.ApplySettings(settings, hasMachine: false, () => { });

        first.RaiseNotice(new AudioDeviceNotice(
            AudioDeviceNoticeKind.DeviceLost,
            "Old output",
            null,
            null,
            null,
            Sequence: 1));

        Assert.Empty(notices);
    }

    [Fact]
    public void InitialLastNotice_IsReportedWhenOutputIsCreated()
    {
        var settings = new AppSettings { AudioEnabled = true };
        var notices = new List<(string Message, OsdSeverity Severity)>();
        using var controller = CreateController(
            settings,
            out _,
            notices: notices,
            initialNotice: new AudioDeviceNotice(
                AudioDeviceNoticeKind.DeviceFallback,
                "Using fallback",
                "USB DAC",
                "Default",
                null,
                Sequence: 1));

        controller.EnsureInitialized(settings);

        Assert.Equal([("Using fallback", OsdSeverity.Warning)], notices);
    }

    [Fact]
    public void Dispose_RetiresOutputAndIsIdempotent()
    {
        var settings = new AppSettings { AudioEnabled = true };
        AudioOutputController controller = CreateController(settings, out List<FakeLiveAudioOutput> outputs);
        controller.EnsureInitialized(settings);
        FakeLiveAudioOutput output = outputs[0];

        controller.Dispose();
        controller.Dispose();

        Assert.Null(controller.Output);
        Assert.True(output.Disposed);
        Assert.False(output.HasEventSubscribers);
    }

    private static AudioOutputController CreateController(
        AppSettings settings,
        out List<FakeLiveAudioOutput> outputs,
        bool failAfterFirst = false,
        bool failFirst = false,
        List<(string Message, OsdSeverity Severity)>? notices = null,
        AudioDeviceNotice? initialNotice = null)
    {
        var created = new List<FakeLiveAudioOutput>();
        outputs = created;
        notices ??= [];
        LiveAudioOutputFactory factory = (
            bufferMilliseconds,
            deviceName,
            syncMilliseconds,
            out error,
            _) =>
        {
            if (failFirst || (failAfterFirst && created.Count > 0))
            {
                error = "no device";
                return null;
            }

            error = null;
            var output = new FakeLiveAudioOutput(
                bufferMilliseconds,
                deviceName,
                syncMilliseconds,
                initialNotice);
            created.Add(output);
            return output;
        };
        return new AudioOutputController(
            NullAppLogger.Instance,
            settings,
            action => action(),
            (message, severity) => notices.Add((message, severity)),
            factory);
    }

    private sealed class FakeLiveAudioOutput : ILiveAudioOutput
    {
        private EventHandler<AudioDeviceNoticeEventArgs>? _deviceNotice;

        public FakeLiveAudioOutput(
            int bufferMilliseconds,
            string? deviceName,
            int syncMilliseconds,
            AudioDeviceNotice? lastNotice)
        {
            CreatedBufferMilliseconds = bufferMilliseconds;
            CreatedDevice = deviceName;
            CreatedSyncMilliseconds = syncMilliseconds;
            LastNotice = lastNotice;
        }

        public int CreatedBufferMilliseconds { get; }

        public string? CreatedDevice { get; }

        public int CreatedSyncMilliseconds { get; }

        public bool Disposed { get; private set; }

        public Action? OnDispose { get; set; }

        public bool HasEventSubscribers => _deviceNotice is not null;

        public float Volume { get; set; }

        public AudioDeviceNotice? LastNotice { get; }

        public double LatencyMilliseconds => 12.5;

        public int BufferedFrames => 512;

        public long QueuedBuffers => 3;

        public long UnderrunBuffers => 1;

        public long SamplesDropped => 4;

        public long SamplesPushed => 100;

        public long QueuedFrames => 1024;

        public long AlErrors => 5;

        public string LastAlError => "none";

        public bool TapEnabled => false;

        public string? TapPath => null;

        public string? TapError => null;

        public event EventHandler<AudioDeviceNoticeEventArgs>? DeviceNotice
        {
            add => _deviceNotice += value;
            remove => _deviceNotice -= value;
        }

        public void PushSample(uint packedSample)
        {
        }

        public void Reset()
        {
        }

        public bool TrySetTimeStretch(double playbackRatio)
        {
            return true;
        }

        public float TakePeakLevel()
        {
            return 0.5f;
        }

        public void RaiseNotice(AudioDeviceNotice notice)
        {
            _deviceNotice?.Invoke(this, new AudioDeviceNoticeEventArgs(notice));
        }

        public void Dispose()
        {
            if (Disposed)
            {
                return;
            }

            Disposed = true;
            OnDispose?.Invoke();
        }
    }
}
