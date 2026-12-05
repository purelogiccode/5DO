using System.Diagnostics;
using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the presented-frame cadence monitor used by the desktop shell.</summary>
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
