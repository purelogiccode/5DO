using System;

namespace FiveDo.Host.Netplay;

/// <summary>
/// Converts a measured join handshake round-trip time into an advisory input-delay
/// recommendation. The result is intentionally conservative and remains a local hint;
/// the host still owns the negotiated delay.
/// </summary>
public static class NetplayDelayRecommendation
{
    /// <summary>Gets the minimum recommended input delay.</summary>
    public const byte MinimumFrames = 2;

    /// <summary>Gets the maximum recommended input delay.</summary>
    public const byte MaximumFrames = 30;

    /// <summary>Gets the safety margin added after the one-way latency estimate.</summary>
    public const int SafetyFrames = 2;

    /// <summary>Recommends an input delay for a handshake RTT.</summary>
    /// <param name="rttMilliseconds">Measured round-trip time, or zero when unknown.</param>
    /// <param name="fieldsPerSecond">Console field rate used for the conversion.</param>
    /// <returns>Frames in the inclusive range 2 through 30.</returns>
    public static byte RecommendFrames(double rttMilliseconds, int fieldsPerSecond = 60)
    {
        if (double.IsNaN(rttMilliseconds)
            || double.IsInfinity(rttMilliseconds)
            || rttMilliseconds <= 0
            || fieldsPerSecond <= 0)
        {
            return MinimumFrames;
        }

        double frameMilliseconds = 1000.0 / fieldsPerSecond;
        int frames = (int)Math.Ceiling((rttMilliseconds / 2.0) / frameMilliseconds) + SafetyFrames;
        return (byte)Math.Clamp(frames, MinimumFrames, MaximumFrames);
    }
}
