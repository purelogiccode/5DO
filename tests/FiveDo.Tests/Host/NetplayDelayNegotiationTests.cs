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
}
