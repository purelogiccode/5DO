using FiveDo.Host.Netplay;

namespace FiveDo.Tests.Host;

/// <summary>Covers reconnect-time input-delay negotiation (NET-03).</summary>
public sealed class NetplayDelayNegotiationTests
{
    [Theory]
    [InlineData(4, 8, true, 8)]
    [InlineData(4, 8, false, 4)]
    [InlineData(8, 4, true, 8)]
    [InlineData(4, 4, true, 4)]
    [InlineData(4, 31, true, 4)]
    public void Resolve_AcceptsOnlyAHigherSupportedRequestWhenEnabled(
        byte hostDelay,
        byte requestedDelay,
        bool autoTune,
        byte expected)
    {
        Assert.Equal(
            expected,
            NetplayDelayNegotiation.Resolve(hostDelay, requestedDelay, autoTune));
    }

    [Theory]
    [InlineData(2, 0, false, 2)]
    [InlineData(2, 0, true, 2)]
    [InlineData(2, 100, true, 5)]
    [InlineData(6, 400, true, 14)]
    [InlineData(30, 400, true, 30)]
    [InlineData(40, 400, true, 30)]
    [InlineData(40, 0, true, 30)]
    public void Recommend_RaisesTheDelayFromFreshHandshakeRttOnlyWhenEnabled(
        byte currentDelay,
        double rttMilliseconds,
        bool autoTune,
        byte expected)
    {
        Assert.Equal(
            expected,
            NetplayDelayNegotiation.Recommend(currentDelay, rttMilliseconds, autoTune));
    }
}
