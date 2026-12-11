using System;
using System.Globalization;

namespace FiveDo.Host.Netplay;

/// <summary>Coarse connection-quality band shown while a netplay session is active.</summary>
public enum NetplayQuality
{
    /// <summary>The remote input is arriving within the normal lockstep window.</summary>
    Good = 0,

    /// <summary>The session is waiting longer than usual or resending some input.</summary>
    Fair = 1,

    /// <summary>The session is frequently waiting or resending input.</summary>
    Poor = 2,
}

/// <summary>
/// Turns the lockstep wait and resend counters into a user-visible quality band. The
/// thresholds are intentionally coarse: they describe the delay-based session, not the
/// raw network round-trip time.
/// </summary>
public static class NetplayQualityEvaluator
{
    /// <summary>Gets the maximum wait before the session is considered fair.</summary>
    public const double FairWaitMilliseconds = 80;

    /// <summary>Gets the maximum wait before the session is considered poor.</summary>
    public const double PoorWaitMilliseconds = 200;

    /// <summary>Gets the resend count that marks the session as fair.</summary>
    public const long FairResendCount = 2;

    /// <summary>Gets the resend count that marks the session as poor.</summary>
    public const long PoorResendCount = 10;

    /// <summary>Evaluates the session metrics.</summary>
    /// <param name="metrics">Lockstep counters.</param>
    /// <returns>The quality band.</returns>
    public static NetplayQuality Evaluate(NetplayMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        if (metrics.MaxWaitMilliseconds >= PoorWaitMilliseconds
            || metrics.InputResends >= PoorResendCount)
        {
            return NetplayQuality.Poor;
        }

        if (metrics.MaxWaitMilliseconds >= FairWaitMilliseconds
            || metrics.InputResends >= FairResendCount)
        {
            return NetplayQuality.Fair;
        }

        return NetplayQuality.Good;
    }

    /// <summary>Formats a compact quality summary for the status bar.</summary>
    /// <param name="metrics">Lockstep counters.</param>
    /// <param name="handshakeRttMilliseconds">
    /// Measured join handshake round-trip time, or zero when unavailable.
    /// </param>
    /// <param name="inputDelayFrames">Negotiated input delay, or zero when unknown.</param>
    /// <param name="suggestedDelayFrames">Advisory delay recommendation, or zero when unknown.</param>
    /// <returns>The quality band, maximum wait, resend count, optional RTT, and delay hints.</returns>
    public static string Describe(
        NetplayMetrics metrics,
        double handshakeRttMilliseconds = 0,
        int inputDelayFrames = 0,
        int suggestedDelayFrames = 0)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        string rtt = handshakeRttMilliseconds > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $" · RTT {handshakeRttMilliseconds:0} ms")
            : string.Empty;
        string delay = inputDelayFrames > 0
            ? string.Create(CultureInfo.InvariantCulture, $" · delay {inputDelayFrames}f")
            : string.Empty;
        string suggestion = suggestedDelayFrames > 0
            ? string.Create(CultureInfo.InvariantCulture, $" · suggest {suggestedDelayFrames}f")
            : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Evaluate(metrics)} · max wait {metrics.MaxWaitMilliseconds:0} ms · resends {metrics.InputResends}{rtt}{delay}{suggestion}");
    }
}
