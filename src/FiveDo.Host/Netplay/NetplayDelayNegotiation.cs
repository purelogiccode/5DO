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
}
