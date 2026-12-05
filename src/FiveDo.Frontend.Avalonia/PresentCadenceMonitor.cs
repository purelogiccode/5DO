using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Tracks the interval between presented frames so the shell can report the
/// cadence the display is actually receiving.
/// </summary>
/// <remarks>
/// The monitor runs on the UI thread. It keeps a short rolling window, ignores
/// gaps long enough to be a pause or debugger stop, and exposes nearest-rank
/// percentiles for the diagnostics log.
/// </remarks>
internal sealed class PresentCadenceMonitor
{
    private const int Capacity = 300;
    private const double MaximumIntervalMilliseconds = 1000.0;

    private readonly double[] _intervals = new double[Capacity];
    private long _lastTimestamp;
    private int _count;
    private int _next;

    /// <summary>Records the timestamp of a presented frame.</summary>
    /// <param name="timestamp">A <see cref="Stopwatch"/> timestamp.</param>
    public void Add(long timestamp)
    {
        long previous = _lastTimestamp;
        if (previous == 0)
        {
            _lastTimestamp = timestamp;
            return;
        }

        if (timestamp <= previous)
        {
            return;
        }

        _lastTimestamp = timestamp;

        double milliseconds = (timestamp - previous) * 1000.0 / Stopwatch.Frequency;
        if (milliseconds > MaximumIntervalMilliseconds)
        {
            // A pause, state load, debugger stop, or window drag is not a display cadence.
            ClearSamples();
            return;
        }

        _intervals[_next] = milliseconds;
        _next = (_next + 1) % Capacity;
        if (_count < Capacity)
        {
            _count++;
        }
    }

    /// <summary>Clears the rolling window and the previous timestamp.</summary>
    public void Reset()
    {
        ClearSamples();
        _lastTimestamp = 0;
    }

    /// <summary>Gets a snapshot of the current rolling interval window.</summary>
    /// <param name="snapshot">The computed cadence, or the default value when fewer than two samples exist.</param>
    /// <returns><see langword="true"/> when at least two intervals were recorded.</returns>
    public bool TryGetSnapshot(out PresentCadenceSnapshot snapshot)
    {
        if (_count < 2)
        {
            snapshot = default;
            return false;
        }

        var sorted = new double[_count];
        Array.Copy(_intervals, sorted, _count);
        Array.Sort(sorted);

        double mean = 0;
        foreach (double interval in sorted)
        {
            mean += interval;
        }

        mean /= sorted.Length;
        snapshot = new PresentCadenceSnapshot(
            Samples: sorted.Length,
            MeanMilliseconds: mean,
            P50Milliseconds: Percentile(sorted, 50),
            P95Milliseconds: Percentile(sorted, 95),
            P99Milliseconds: Percentile(sorted, 99),
            Hertz: mean > 0 ? 1000.0 / mean : 0);
        return true;
    }

    private void ClearSamples()
    {
        _count = 0;
        _next = 0;
    }

    private static double Percentile(double[] sorted, double percentile)
    {
        var rank = (int)Math.Ceiling(percentile / 100.0 * sorted.Length) - 1;
        return sorted[Math.Clamp(rank, 0, sorted.Length - 1)];
    }
}

/// <summary>One rolling snapshot of presented-frame intervals.</summary>
/// <param name="Samples">Number of intervals in the snapshot.</param>
/// <param name="MeanMilliseconds">Mean interval in milliseconds.</param>
/// <param name="P50Milliseconds">Median interval in milliseconds.</param>
/// <param name="P95Milliseconds">95th-percentile interval in milliseconds.</param>
/// <param name="P99Milliseconds">99th-percentile interval in milliseconds.</param>
/// <param name="Hertz">Cadence derived from the mean interval.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct PresentCadenceSnapshot(
    int Samples,
    double MeanMilliseconds,
    double P50Milliseconds,
    double P95Milliseconds,
    double P99Milliseconds,
    double Hertz);
