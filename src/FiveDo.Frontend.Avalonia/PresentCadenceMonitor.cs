using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FiveDo.Diagnostics;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Tracks the interval between presented frames so the shell can report the
/// cadence the display is actually receiving.
/// </summary>
/// <remarks>
/// The monitor runs on the UI thread. It keeps a short rolling window, ignores
/// gaps long enough to be a pause or debugger stop, and exposes nearest-rank
/// percentiles for the diagnostics log and the performance overlay. Snapshots
/// reuse a preallocated scratch buffer, so the steady-state path does not allocate.
/// </remarks>
internal sealed class PresentCadenceMonitor
{
    /// <summary>Number of presented-frame intervals retained by the rolling window.</summary>
    public const int WindowCapacity = 300;

    private const double MaximumIntervalMilliseconds = 1000.0;
    private const double DroppedFrameRatio = 1.5;

    private readonly double[] _intervals = new double[WindowCapacity];
    private readonly double[] _scratch = new double[WindowCapacity];
    private long _lastTimestamp;
    private int _count;
    private int _next;

    /// <summary>Gets the number of retained intervals.</summary>
    public int Count => _count;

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
        _next = (_next + 1) % WindowCapacity;
        if (_count < WindowCapacity)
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

    /// <summary>Copies the retained intervals in chronological order.</summary>
    /// <param name="destination">Destination span. Extra elements are left unchanged.</param>
    /// <returns>The number of intervals written.</returns>
    public int CopySamples(Span<double> destination)
    {
        int count = Math.Min(_count, destination.Length);
        int start = _next - _count;
        if (start < 0)
        {
            start += WindowCapacity;
        }

        for (var i = 0; i < count; i++)
        {
            destination[i] = _intervals[(start + i) % WindowCapacity];
        }

        // Preserve chronological order when the caller's buffer is smaller than the
        // window: keep the newest intervals instead of the oldest ones.
        if (count < _count)
        {
            int skip = _count - count;
            for (var i = 0; i < count; i++)
            {
                destination[i] = _intervals[(start + skip + i) % WindowCapacity];
            }
        }

        return count;
    }

    /// <summary>Gets a snapshot of the current rolling interval window.</summary>
    /// <param name="snapshot">The computed cadence, or the default value when fewer than two samples exist.</param>
    /// <returns><see langword="true"/> when at least two intervals were recorded.</returns>
    public bool TryGetSnapshot(out PresentCadenceSnapshot snapshot)
    {
        return TryGetSnapshot(targetFrameMilliseconds: 0, out snapshot);
    }

    /// <summary>Gets a snapshot of the current rolling interval window.</summary>
    /// <param name="targetFrameMilliseconds">
    /// Expected frame interval used to count dropped frames, or zero to skip that count.
    /// </param>
    /// <param name="snapshot">The computed cadence, or the default value when fewer than two samples exist.</param>
    /// <returns><see langword="true"/> when at least two intervals were recorded.</returns>
    public bool TryGetSnapshot(double targetFrameMilliseconds, out PresentCadenceSnapshot snapshot)
    {
        if (_count < 2)
        {
            snapshot = default;
            return false;
        }

        Span<double> sorted = _scratch.AsSpan(0, _count);
        for (var i = 0; i < _count; i++)
        {
            sorted[i] = _intervals[i];
        }

        sorted.Sort();
        FrameTimingSummary timing = FrameTiming.SummarizeSorted(sorted);
        int dropped = 0;
        if (targetFrameMilliseconds > 0)
        {
            double threshold = targetFrameMilliseconds * DroppedFrameRatio;
            foreach (double interval in sorted)
            {
                if (interval > threshold)
                {
                    dropped++;
                }
            }
        }

        snapshot = new PresentCadenceSnapshot(
            Samples: _count,
            MeanMilliseconds: timing.MeanMs,
            P50Milliseconds: timing.P50Ms,
            P95Milliseconds: timing.P95Ms,
            P99Milliseconds: timing.P99Ms,
            Hertz: timing.MeanMs > 0 ? 1000.0 / timing.MeanMs : 0,
            Timing: timing,
            DroppedFrames: dropped);
        return true;
    }

    private void ClearSamples()
    {
        _count = 0;
        _next = 0;
    }
}

/// <summary>One rolling snapshot of presented-frame intervals.</summary>
/// <param name="Samples">Number of intervals in the snapshot.</param>
/// <param name="MeanMilliseconds">Mean interval in milliseconds.</param>
/// <param name="P50Milliseconds">Median interval in milliseconds.</param>
/// <param name="P95Milliseconds">95th-percentile interval in milliseconds.</param>
/// <param name="P99Milliseconds">99th-percentile interval in milliseconds.</param>
/// <param name="Hertz">Cadence derived from the mean interval.</param>
/// <param name="Timing">The same summary expressed as a <see cref="FrameTimingSummary"/>.</param>
/// <param name="DroppedFrames">Intervals longer than 1.5 times the expected frame interval.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct PresentCadenceSnapshot(
    int Samples,
    double MeanMilliseconds,
    double P50Milliseconds,
    double P95Milliseconds,
    double P99Milliseconds,
    double Hertz,
    FrameTimingSummary Timing,
    int DroppedFrames);
