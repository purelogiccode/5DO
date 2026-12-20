using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

public sealed class DisplayRefreshControllerTests
{
    [Fact]
    public void Apply_CpuFallbackAtHighRateRetimesSurfaceAndEnablesInterpolation()
    {
        var harness = new Harness();
        var settings = new AppSettings
        {
            DisplayRefreshRate = 120,
            FrameInterpolation = true,
        };

        harness.Controller.Apply(settings, running: true, cpuFallback: true);

        Assert.Equal(
            TimeSpan.FromSeconds(1.0 / 120),
            Assert.Single(harness.CpuIntervals));
        Assert.Equal(120, harness.Controller.ConfiguredRefreshRate);
        Assert.True(harness.Controller.FrameInterpolationActive);
        Assert.False(harness.Controller.VrrActive);
        Assert.False(harness.Controller.FrameLoopActive);
        Assert.Empty(harness.Timers);
        Assert.Equal(0, harness.PresentCount);
    }

    [Fact]
    public void Apply_CpuFallbackWithVrrKeepsDefaultIntervalAndDisablesVrrAndInterpolation()
    {
        var harness = new Harness();
        var settings = new AppSettings
        {
            DisplayRefreshRate = 120,
            Vrr = true,
            FrameInterpolation = true,
        };

        harness.Controller.Apply(settings, running: true, cpuFallback: true);

        Assert.Equal(
            TimeSpan.FromMilliseconds(16),
            Assert.Single(harness.CpuIntervals));
        Assert.False(harness.Controller.VrrActive);
        Assert.False(harness.Controller.FrameInterpolationActive);
        Assert.Empty(harness.Timers);
    }

    [Fact]
    public void Apply_VrrOnGpuPresentationUsesSourcePacingWithoutTimerOrLoop()
    {
        var harness = new Harness();
        var settings = new AppSettings
        {
            DisplayRefreshRate = 60,
            Vrr = true,
        };

        harness.Controller.Apply(settings, running: true, cpuFallback: false);

        Assert.True(harness.Controller.VrrActive);
        Assert.Equal(60, harness.Controller.ConfiguredRefreshRate);
        Assert.False(harness.Controller.FrameInterpolationActive);
        Assert.False(harness.Controller.FrameLoopActive);
        Assert.Empty(harness.Timers);
        Assert.Equal(0, harness.PresentCount);
    }

    [Fact]
    public void Apply_MatchDisplayStartsCompositorLoopAndGenerationRestartCancelsStaleCallbacks()
    {
        var harness = new Harness();
        var settings = new AppSettings { DisplayRefreshRate = 0 };

        harness.Controller.Apply(settings, running: true, cpuFallback: false);

        Assert.True(harness.Controller.FrameLoopActive);
        Assert.Equal(1, harness.PresentCount);
        Action firstCallback = Assert.Single(harness.AnimationFrames);
        Assert.False(harness.Controller.FrameInterpolationActive);

        firstCallback();
        Assert.Equal(2, harness.PresentCount);
        Action staleCallback = harness.AnimationFrames[^1];

        harness.Controller.RestartCompositorLoop();
        Assert.Equal(3, harness.PresentCount);

        harness.Controller.Stop();
        Assert.False(harness.Controller.FrameLoopActive);
        int presentsAfterStop = harness.PresentCount;
        staleCallback();
        harness.AnimationFrames[^1]();
        Assert.Equal(presentsAfterStop, harness.PresentCount);
    }

    [Fact]
    public void Apply_FixedHighRateStartsTimerAndStopStopsIt()
    {
        var harness = new Harness();
        var settings = new AppSettings
        {
            DisplayRefreshRate = 144,
            FrameInterpolation = true,
        };

        harness.Controller.Apply(settings, running: true, cpuFallback: false);

        FakeTimer timer = Assert.Single(harness.Timers);
        Assert.Equal(TimeSpan.FromSeconds(1.0 / 144), timer.Interval);
        Assert.True(timer.Started);
        Assert.True(harness.Controller.FrameInterpolationActive);
        Assert.False(harness.Controller.FrameLoopActive);

        timer.Tick();
        Assert.Equal(1, harness.PresentCount);

        harness.Controller.Stop();
        Assert.True(timer.Stopped);
        Assert.False(harness.Controller.FrameLoopActive);
    }

    [Fact]
    public void Apply_WhileNotRunningUpdatesRateWithoutStartingPresentation()
    {
        var harness = new Harness();
        var settings = new AppSettings
        {
            DisplayRefreshRate = 120,
            FrameInterpolation = true,
        };

        harness.Controller.Apply(settings, running: false, cpuFallback: false);

        Assert.Equal(120, harness.Controller.ConfiguredRefreshRate);
        Assert.False(harness.Controller.VrrActive);
        Assert.False(harness.Controller.FrameInterpolationActive);
        Assert.False(harness.Controller.FrameLoopActive);
        Assert.Empty(harness.Timers);
        Assert.Equal(0, harness.PresentCount);
    }

    [Fact]
    public void Apply_OutOfRangeRateFallsBackToDefault()
    {
        var harness = new Harness();
        var settings = new AppSettings
        {
            DisplayRefreshRate = AppSettings.MaxDisplayRefreshRate + 1,
        };

        harness.Controller.Apply(settings, running: true, cpuFallback: true);

        Assert.Equal(AppSettings.DefaultDisplayRefreshRate, harness.Controller.ConfiguredRefreshRate);
        Assert.Equal(TimeSpan.FromMilliseconds(16), Assert.Single(harness.CpuIntervals));
    }

    private sealed class Harness
    {
        public Harness()
        {
            Controller = new DisplayRefreshController(
                NullAppLogger.Instance,
                () => true,
                interval => CpuIntervals.Add(interval),
                () => PresentCount++,
                callback => AnimationFrames.Add(callback),
                (interval, tick) =>
                {
                    var timer = new FakeTimer(interval, tick);
                    Timers.Add(timer);
                    return timer;
                });
        }

        public DisplayRefreshController Controller { get; }

        public List<TimeSpan> CpuIntervals { get; } = [];

        public List<Action> AnimationFrames { get; } = [];

        public List<FakeTimer> Timers { get; } = [];

        public int PresentCount { get; private set; }
    }

    private sealed class FakeTimer : IDisplayRefreshTimer
    {
        private readonly Action _tick;

        public FakeTimer(TimeSpan interval, Action tick)
        {
            Interval = interval;
            _tick = tick;
        }

        public TimeSpan Interval { get; }

        public bool Started { get; private set; }

        public bool Stopped { get; private set; }

        public void Start() => Started = true;

        public void Stop() => Stopped = true;

        public void Tick() => _tick();
    }
}
