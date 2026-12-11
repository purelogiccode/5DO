using System;
using System.Diagnostics;
using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the presented-frame cadence monitor used by the desktop shell.</summary>
[Collection("Allocation")]
public sealed class PresentCadenceMonitorTests
{
    [Fact]
    public void Snapshot_ReportsCadenceAndPercentiles()
    {
        var monitor = new PresentCadenceMonitor();
        long timestamp = 1_000_000;
        for (var i = 0; i < 60; i++)
        {
            monitor.Add(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        Assert.True(monitor.TryGetSnapshot(out PresentCadenceSnapshot snapshot));
        Assert.Equal(59, snapshot.Samples);
        Assert.InRange(snapshot.Hertz, 59.9, 60.1);
        Assert.InRange(snapshot.MeanMilliseconds, 16.66, 16.67);
        Assert.InRange(snapshot.P50Milliseconds, 16.66, 16.67);
        Assert.InRange(snapshot.P95Milliseconds, 16.66, 16.67);
        Assert.InRange(snapshot.P99Milliseconds, 16.66, 16.67);
    }

    [Fact]
    public void Snapshot_RequiresAtLeastTwoIntervals()
    {
        var monitor = new PresentCadenceMonitor();
        monitor.Add(1_000_000);

        Assert.False(monitor.TryGetSnapshot(out _));

        monitor.Add(1_000_000 + Stopwatch.Frequency / 60);
        monitor.Add(1_000_000 + (Stopwatch.Frequency * 2 / 60));
        Assert.True(monitor.TryGetSnapshot(out PresentCadenceSnapshot snapshot));
        Assert.Equal(2, snapshot.Samples);
    }

    [Fact]
    public void PauseIntervalClearsTheWindow()
    {
        var monitor = new PresentCadenceMonitor();
        long timestamp = 1_000_000;
        monitor.Add(timestamp);
        monitor.Add(timestamp + Stopwatch.Frequency / 60);
        monitor.Add(timestamp + (Stopwatch.Frequency * 3 / 60));

        Assert.True(monitor.TryGetSnapshot(out _));

        monitor.Add(timestamp + Stopwatch.Frequency * 2);
        Assert.False(monitor.TryGetSnapshot(out _));

        monitor.Add(timestamp + Stopwatch.Frequency * 2 + Stopwatch.Frequency / 60);
        monitor.Add(timestamp + Stopwatch.Frequency * 2 + (Stopwatch.Frequency * 2 / 60));
        Assert.True(monitor.TryGetSnapshot(out PresentCadenceSnapshot snapshot));
        Assert.Equal(2, snapshot.Samples);
    }

    [Fact]
    public void Snapshot_CountsLateIntervalsAsDropped()
    {
        var monitor = new PresentCadenceMonitor();
        long frame = Stopwatch.Frequency / 60;
        long timestamp = 1_000_000;
        monitor.Add(timestamp);
        for (var i = 0; i < 4; i++)
        {
            timestamp += frame;
            monitor.Add(timestamp);
        }

        timestamp += frame * 2;
        monitor.Add(timestamp);

        Assert.True(monitor.TryGetSnapshot(1000.0 / 60, out PresentCadenceSnapshot snapshot));
        Assert.Equal(5, snapshot.Samples);
        Assert.Equal(1, snapshot.DroppedFrames);
        Assert.Equal(snapshot.P99Milliseconds, snapshot.Timing.P99Ms);
    }

    [Fact]
    public void CopySamples_ReturnsChronologicalWindowAndNewestWhenTruncated()
    {
        var monitor = new PresentCadenceMonitor();
        long timestamp = 1_000_000;
        for (var i = 0; i < 6; i++)
        {
            monitor.Add(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        var samples = new double[10];
        Assert.Equal(5, monitor.CopySamples(samples));
        Assert.All(samples[..5], sample => Assert.InRange(sample, 16.66, 16.67));

        var small = new double[2];
        Assert.Equal(2, monitor.CopySamples(small));
        Assert.InRange(small[0], 16.66, 16.67);
    }

    [Fact]
    public void Snapshot_DoesNotAllocateInSteadyState()
    {
        var monitor = new PresentCadenceMonitor();
        long timestamp = 1_000_000;
        for (var i = 0; i < PresentCadenceMonitor.WindowCapacity + 1; i++)
        {
            monitor.Add(timestamp);
            timestamp += Stopwatch.Frequency / 60;
        }

        var samples = new double[PresentCadenceMonitor.WindowCapacity];
        for (var i = 0; i < 60; i++)
        {
            _ = monitor.TryGetSnapshot(1000.0 / 60, out _);
            _ = monitor.CopySamples(samples);
        }

        // Tiered JIT can replace the hot path after the warmup. Measure two full
        // windows and assert the second one; the first absorbs any late recompilation.
        for (var pass = 0; pass < 2; pass++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 60; i++)
            {
                _ = monitor.TryGetSnapshot(1000.0 / 60, out _);
                _ = monitor.CopySamples(samples);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (pass == 1)
            {
                Assert.Equal(0, allocated);
            }
        }
    }

    [Fact]
    public void ResetClearsSamplesAndPreviousTimestamp()
    {
        var monitor = new PresentCadenceMonitor();
        long timestamp = 1_000_000;
        monitor.Add(timestamp);
        monitor.Add(timestamp + Stopwatch.Frequency / 60);

        monitor.Reset();

        Assert.False(monitor.TryGetSnapshot(out _));
        monitor.Add(timestamp + Stopwatch.Frequency * 2);
        Assert.False(monitor.TryGetSnapshot(out _));
    }

    [Fact]
    public void NonMonotonicTimestampsAreIgnored()
    {
        var monitor = new PresentCadenceMonitor();
        monitor.Add(1_000_000);
        monitor.Add(1_000_000 + Stopwatch.Frequency / 60);
        monitor.Add(1_000_000);
        monitor.Add(1_000_000 + (Stopwatch.Frequency * 2 / 60));

        Assert.True(monitor.TryGetSnapshot(out PresentCadenceSnapshot snapshot));
        Assert.Equal(2, snapshot.Samples);
    }
}
