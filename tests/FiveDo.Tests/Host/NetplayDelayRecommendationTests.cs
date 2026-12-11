using FiveDo.Host.Netplay;

namespace FiveDo.Tests.Host;

/// <summary>Covers the advisory netplay input-delay recommendation (NET-03).</summary>
public sealed class NetplayDelayRecommendationTests
{
    [Theory]
    [InlineData(0, 60, 2)]
    [InlineData(-1, 60, 2)]
    [InlineData(1, 60, 3)]
    [InlineData(100, 60, 5)]
    [InlineData(1000, 60, 30)]
    [InlineData(100, 50, 5)]
    public void RecommendFrames_UsesTheOneWayLatencyAndSafetyMargin(
        double rtt,
        int fieldsPerSecond,
        byte expected)
    {
        Assert.Equal(
            expected,
            NetplayDelayRecommendation.RecommendFrames(rtt, fieldsPerSecond));
    }

    [Fact]
    public void RecommendFrames_ClampsToTheSupportedRange()
    {
        Assert.Equal(
            NetplayDelayRecommendation.MinimumFrames,
            NetplayDelayRecommendation.RecommendFrames(0));
        Assert.Equal(
            NetplayDelayRecommendation.MaximumFrames,
            NetplayDelayRecommendation.RecommendFrames(100000));
    }
}
