using System;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;
using FiveDo.Input;

namespace FiveDo.Tests.Frontend;

public sealed class OverlayControllerTests
{
    [Fact]
    public void RecordPresentedFrame_TracksCadenceSamples()
    {
        var controller = new OverlayController();
        long timestamp = 1_000_000;
        for (var i = 0; i < 5; i++)
        {
            controller.RecordPresentedFrame(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        Assert.True(controller.TryGetCadenceSnapshot(1000.0 / 60, out PresentCadenceSnapshot snapshot));
        Assert.Equal(4, snapshot.Samples);
        Assert.InRange(snapshot.Hertz, 59.9, 60.1);
        int count = controller.CopyCadenceSamples(out double[] samples);
        Assert.Equal(4, count);
        Assert.Equal(PresentCadenceMonitor.WindowCapacity, samples.Length);
        Assert.All(samples[..count], sample => Assert.InRange(sample, 16.66, 16.67));
    }

    [Fact]
    public void ResetCadence_ClearsSamplesAndLogWindow()
    {
        var controller = new OverlayController();
        long timestamp = 2_000_000;
        for (var i = 0; i < 4; i++)
        {
            controller.RecordPresentedFrame(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        controller.TryBeginCadenceLog(Stopwatch.Frequency * 20, out _);
        controller.ResetCadence();

        Assert.False(controller.TryGetCadenceSnapshot(out _));

        for (var i = 0; i < 4; i++)
        {
            controller.RecordPresentedFrame(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        // If ResetCadence had not cleared the log timer, this call would be a log.
        Assert.False(controller.TryBeginCadenceLog(Stopwatch.Frequency * 31, out _));
    }

    [Fact]
    public void TryBeginCadenceLog_RequiresTenSecondsBetweenLogs()
    {
        var controller = new OverlayController();
        long timestamp = 3_000_000;
        for (var i = 0; i < 5; i++)
        {
            controller.RecordPresentedFrame(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        long start = Stopwatch.Frequency * 10;
        Assert.False(controller.TryBeginCadenceLog(start, out _));
        Assert.False(controller.TryBeginCadenceLog(start + (Stopwatch.Frequency * 10) - 1, out _));
        Assert.True(controller.TryBeginCadenceLog(start + (Stopwatch.Frequency * 10), out PresentCadenceSnapshot cadence));
        Assert.Equal(4, cadence.Samples);
        Assert.False(controller.TryBeginCadenceLog(start + (Stopwatch.Frequency * 10) + 1, out _));
        controller.ResetCadenceMonitor();
        Assert.False(controller.TryBeginCadenceLog(start + (Stopwatch.Frequency * 21), out _));
        Assert.False(controller.TryGetCadenceSnapshot(out _));
    }

    [Fact]
    public void BuildDisplayStatus_FormatsModesAndConsumesPresentedWindow()
    {
        var controller = new OverlayController();
        controller.RecordPresentedFrame(Stopwatch.GetTimestamp());

        string defaultStatus = controller.BuildDisplayStatus(60, frameInterpolationActive: false, vrrActive: false, Stopwatch.GetTimestamp());
        Assert.Equal(string.Empty, defaultStatus);
        Assert.Equal(0, controller.PresentedFrameCount);

        controller.RecordPresentedFrame(Stopwatch.GetTimestamp());
        string interpolated = controller.BuildDisplayStatus(120, frameInterpolationActive: true, vrrActive: false, Stopwatch.GetTimestamp());
        Assert.StartsWith("  display ", interpolated, StringComparison.Ordinal);
        Assert.EndsWith(" Hz interp", interpolated, StringComparison.Ordinal);
        Assert.Equal(0, controller.PresentedFrameCount);

        string vrr = controller.BuildDisplayStatus(120, frameInterpolationActive: false, vrrActive: true, Stopwatch.GetTimestamp());
        Assert.StartsWith("  display ", vrr, StringComparison.Ordinal);
        Assert.EndsWith(" Hz vrr", vrr, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayDrag_TracksPointerDeltaAndEndsOnce()
    {
        var controller = new OverlayController();

        Assert.False(controller.EndOverlayDrag());
        controller.BeginOverlayDrag(new Point(100, 100), offsetX: 10, offsetY: 20);
        Assert.True(controller.IsOverlayDragging);
        Assert.True(controller.TryDragOverlay(new Point(130, 90), out double x, out double y));
        Assert.Equal(40, x);
        Assert.Equal(10, y);

        Assert.True(controller.EndOverlayDrag());
        Assert.False(controller.IsOverlayDragging);
        Assert.False(controller.TryDragOverlay(new Point(150, 80), out _, out _));
        Assert.False(controller.EndOverlayDrag());
    }

    [Theory]
    [InlineData(100, 50, 1200, 800, 400, 200, 100, 50)]
    [InlineData(2000, 2000, 1200, 800, 400, 200, 792, 592)]
    [InlineData(-50, -60, 1200, 800, 400, 200, -8, -8)]
    [InlineData(10, 10, 100, 100, 400, 200, -8, -8)]
    public void ClampOverlayOffset_KeepsPanelInsideSurface(
        double x,
        double y,
        double surfaceWidth,
        double surfaceHeight,
        double panelWidth,
        double panelHeight,
        double expectedX,
        double expectedY)
    {
        (double actualX, double actualY) = OverlayController.ClampOverlayOffset(
            x,
            y,
            surfaceWidth,
            surfaceHeight,
            panelWidth,
            panelHeight);

        Assert.Equal(expectedX, actualX);
        Assert.Equal(expectedY, actualY);
    }

    [Fact]
    public void FormatTextHelpers_ProduceStableOverlayAndInputStrings()
    {
        var status = new CoreStatus(
            Frames: 123,
            ProgramCounter: 0x00001234,
            Cycles: 456,
            FramesPerSecond: 59.94,
            TargetFramesPerSecond: 60.0)
        {
            PresentedFramesPerSecond = 59.5,
            FrameSkipMode = FrameSkipMode.Auto,
            FrameSkipCadence = 2,
            Player1 = ControllerState.Empty.With(ControllerButton.A),
            InputPlayer = 2,
            SkippedFrames = 3,
            DiscPresent = true,
            LagFrames = 2,
            IsLagFrame = true,
            CoreMilliseconds = 2.5,
        };

        Assert.Equal("frame 123 \u00b7 lag 2 LAG \u00b7 skip 3 \u00b7 disc", OverlayController.FormatInputFrameText(status));
        Assert.Equal(
            "frame 123 \u00b7 lag 2 \u00b7 skip 3 \u00b7 tray open",
            OverlayController.FormatInputFrameText(status with { IsLagFrame = false, DiscPresent = false, TrayOpen = true }));
        Assert.Equal(
            "frame 123 \u00b7 lag 2 \u00b7 skip 3 \u00b7 no disc",
            OverlayController.FormatInputFrameText(status with { IsLagFrame = false, DiscPresent = false, TrayOpen = false }));
        Assert.Equal(
            $"P2 {PbusDecoder.FormatButtons(status.Player1)}",
            OverlayController.FormatInputButtonsText(status));
        Assert.Equal(
            $"core {2.5,4:F2} ms  gpu {3.25,4:F2} ms  present {1.5,4:F2} ms  audio 5 ms",
            OverlayController.FormatCadenceStages(status, gpuMilliseconds: 3.25, presentMilliseconds: 1.5, stageAudio: "  audio 5 ms"));
        Assert.Equal(
            $"core {2.5,4:F2} ms  present {1.5,4:F2} ms  audio 5 ms",
            OverlayController.FormatCadenceStages(status, gpuMilliseconds: null, presentMilliseconds: 1.5, stageAudio: "  audio 5 ms"));
        string overlay = OverlayController.FormatOverlayStatus(
            status,
            "  display 120 Hz interp",
            "present 1.23 ms",
            "  audio 12ms",
            "  shown 59.5",
            " (Auto)",
            "  in 1.2/2.4ms",
            "  ra1");
        Assert.Contains("59.9/60.00 fps  display 120 Hz interp  shown 59.5 (Auto)", overlay, StringComparison.Ordinal);
        Assert.Contains("456 cyc  PC 0x00001234  present 1.23 ms  audio 12ms  in 1.2/2.4ms  ra1", overlay, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatCadenceHelpers_IncludePercentilesAndDrops()
    {
        var controller = new OverlayController();
        long timestamp = 4_000_000;
        for (var i = 0; i < 5; i++)
        {
            controller.RecordPresentedFrame(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        Assert.True(controller.TryGetCadenceSnapshot(1000.0 / 60, out PresentCadenceSnapshot cadence));
        string stats = OverlayController.FormatCadenceStats(cadence);
        Assert.StartsWith("p50 ", stats, StringComparison.Ordinal);
        Assert.Contains("  p95 ", stats, StringComparison.Ordinal);
        Assert.Contains("  p99 ", stats, StringComparison.Ordinal);
        Assert.Contains("  max ", stats, StringComparison.Ordinal);
        Assert.Contains("  drop ", stats, StringComparison.Ordinal);
        Assert.EndsWith(" Hz", stats, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatAudioMeter_DecaysPeakBetweenCalls()
    {
        var controller = new OverlayController();

        string first = controller.FormatAudioMeter(0.5f);
        string expectedFirst = $"{new string('\u2588', 5)}{new string('\u2591', 5)} "
            + 0.5f.ToString("F2", CultureInfo.CurrentCulture);
        Assert.Equal(expectedFirst, first);

        string second = controller.FormatAudioMeter(0f);
        int filled = 0;
        while (filled < second.Length && second[filled] == '\u2588')
        {
            filled++;
        }

        Assert.InRange(filled, 4, 5);
        Assert.Contains('\u2591', second);
    }
}
