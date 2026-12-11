using System;

namespace FiveDo.Host.Netplay;

/// <summary>Resolves the host-owned and join-requested input delay.</summary>
public static class NetplayDelayNegotiation
{
    /// <summary>Resolves the delay both peers use for the session.</summary>
    /// <param name="hostDelay">Host-configured input delay.</param>
    /// <param name="requestedDelay">Join-requested input delay.</param>
    /// <param name="autoTune">Whether the host accepts a higher join request.</param>
    /// <returns>The negotiated delay.</returns>
    public static byte Resolve(byte hostDelay, byte requestedDelay, bool autoTune)
    {
        if (!autoTune
            || requestedDelay <= hostDelay
            || requestedDelay > NetplayDelayRecommendation.MaximumFrames)
        {
            return hostDelay;
        }

        return requestedDelay;
    }

    /// <summary>
    /// Raises the current delay to the latency-derived recommendation when auto-tuning is
    /// enabled. A fresh join uses this before the state transfer, so the very first session
    /// starts with a suitable delay instead of waiting for a reconnect.
    /// </summary>
    /// <param name="currentDelay">Delay currently offered by the host.</param>
    /// <param name="rttMilliseconds">Measured control-channel round-trip time.</param>
    /// <param name="autoTune">Whether the join wants automatic selection.</param>
    /// <returns>
    /// The delay to request. Automatic tuning never raises a delay above
    /// <see cref="NetplayDelayRecommendation.MaximumFrames"/>; a manually configured higher
    /// delay is preserved by the host because the request is lower than its own value.
    /// </returns>
    public static byte Recommend(byte currentDelay, double rttMilliseconds, bool autoTune)
    {
        if (!autoTune)
        {
            return currentDelay;
        }

        byte recommended = NetplayDelayRecommendation.RecommendFrames(rttMilliseconds);
        byte resolved = Resolve(currentDelay, recommended, autoTune: true);
        return Math.Min(resolved, NetplayDelayRecommendation.MaximumFrames);
    }
}
