using FiveDo.Host.Netplay;

namespace FiveDo.Tests.Host;

/// <summary>Covers the netplay quality bands and status summary (NET-03).</summary>
public sealed class NetplayQualityTests
{
    [Fact]
    public void Evaluate_ReturnsGoodForAFreshSession()
    {
        Assert.Equal(NetplayQuality.Good, NetplayQualityEvaluator.Evaluate(new NetplayMetrics()));
    }

    [Theory]
    [InlineData(79, 0, NetplayQuality.Good)]
    [InlineData(80, 0, NetplayQuality.Fair)]
    [InlineData(199, 2, NetplayQuality.Fair)]
    [InlineData(200, 0, NetplayQuality.Poor)]
    [InlineData(0, 10, NetplayQuality.Poor)]
    [InlineData(0, 2, NetplayQuality.Fair)]
    [InlineData(0, 1, NetplayQuality.Good)]
    public void Evaluate_UsesWaitAndResendThresholds(
        double maxWait,
        long resends,
        NetplayQuality expected)
    {
        var metrics = new NetplayMetrics();
        metrics.RecordWait(maxWait);
        for (var index = 0; index < resends; index++)
        {
            metrics.RecordResend();
        }

        Assert.Equal(expected, NetplayQualityEvaluator.Evaluate(metrics));
    }

    [Fact]
    public void Describe_IncludesTheBandWaitAndResends()
    {
        var metrics = new NetplayMetrics();
        metrics.RecordWait(120);
        metrics.RecordResend();

        string text = NetplayQualityEvaluator.Describe(metrics);

        Assert.Contains("Fair", text, System.StringComparison.Ordinal);
        Assert.Contains("max wait 120 ms", text, System.StringComparison.Ordinal);
        Assert.Contains("resends 1", text, System.StringComparison.Ordinal);
        Assert.DoesNotContain("RTT", text, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_AppendsTheHandshakeRttWhenMeasured()
    {
        string text = NetplayQualityEvaluator.Describe(new NetplayMetrics(), 37.4);

        Assert.Contains("RTT 37 ms", text, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_AppendsDelayAndRecommendationWhenKnown()
    {
        string text = NetplayQualityEvaluator.Describe(
            new NetplayMetrics(),
            handshakeRttMilliseconds: 37.4,
            inputDelayFrames: 4,
            suggestedDelayFrames: 3);

        Assert.Contains("delay 4f", text, System.StringComparison.Ordinal);
        Assert.Contains("suggest 3f", text, System.StringComparison.Ordinal);
    }
}
