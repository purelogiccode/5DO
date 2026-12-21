using System;

namespace FiveDo.M2;

/// <summary>
/// Fixed-point conversions between wall-clock units and M2 CPU clock ticks.
/// </summary>
public static class M2Timing
{
    /// <summary>CPU clock ticks per second.</summary>
    public const ulong TicksPerSecond = M2Constants.CpuClockHz;

    /// <summary>Converts microseconds to CPU clock ticks, rounding up.</summary>
    /// <param name="microseconds">Duration in microseconds.</param>
    /// <returns>Duration in CPU clock ticks.</returns>
    public static ulong FromMicroseconds(ulong microseconds)
    {
        return (ulong)(((UInt128)microseconds * TicksPerSecond + 999_999) / 1_000_000);
    }

    /// <summary>Converts nanoseconds to CPU clock ticks, rounding up.</summary>
    /// <param name="nanoseconds">Duration in nanoseconds.</param>
    /// <returns>Duration in CPU clock ticks.</returns>
    public static ulong FromNanoseconds(ulong nanoseconds)
    {
        return (ulong)(((UInt128)nanoseconds * TicksPerSecond + 999_999_999) / 1_000_000_000);
    }

    /// <summary>Converts milliseconds to CPU clock ticks, rounding up.</summary>
    /// <param name="milliseconds">Duration in milliseconds.</param>
    /// <returns>Duration in CPU clock ticks.</returns>
    public static ulong FromMilliseconds(ulong milliseconds)
    {
        return (ulong)(((UInt128)milliseconds * TicksPerSecond + 999) / 1_000);
    }

    /// <summary>Returns the period of a frequency in CPU clock ticks, rounded to nearest.</summary>
    /// <param name="hertz">Frequency in hertz.</param>
    /// <returns>Period in CPU clock ticks.</returns>
    public static ulong PeriodForHertz(ulong hertz)
    {
        if (hertz == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hertz), hertz, "Frequency must be positive.");
        }

        return (ulong)(((UInt128)TicksPerSecond + (hertz / 2)) / hertz);
    }

    /// <summary>Returns the absolute tick for sample <paramref name="index"/> at <paramref name="hertz"/>.</summary>
    /// <param name="index">Zero-based sample index.</param>
    /// <param name="hertz">Sample rate in hertz.</param>
    /// <returns>Absolute CPU clock tick, truncated to whole ticks.</returns>
    public static ulong TickForSample(ulong index, uint hertz)
    {
        if (hertz == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hertz), hertz, "Sample rate must be positive.");
        }

        return (ulong)(((UInt128)index * TicksPerSecond) / hertz);
    }
}
