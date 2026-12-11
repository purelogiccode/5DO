using FiveDo.Frontend.Avalonia;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the UX-44 interface-scale bounds and sizing math.</summary>
public sealed class UiScaleManagerTests
{
    [Theory]
    [InlineData(50, AppSettings.MinUiScale)]
    [InlineData(99, AppSettings.MinUiScale)]
    [InlineData(100, 100)]
    [InlineData(150, 150)]
    [InlineData(200, 200)]
    [InlineData(250, AppSettings.MaxUiScale)]
    public void Normalize_ClampsToTheSupportedRange(int requested, int expected)
    {
        Assert.Equal(expected, UiScaleManager.Normalize(requested));
    }

    [Theory]
    [InlineData(100, 100, 100)]
    [InlineData(100, 150, 150)]
    [InlineData(100, 200, 200)]
    [InlineData(700, 150, 1050)]
    public void ScaleDimension_MultipliesThePercent(double value, int percent, double expected)
    {
        Assert.Equal(expected, UiScaleManager.ScaleDimension(value, percent));
    }

    [Fact]
    public void ScaleDimension_PreservesAnUnsetDimension()
    {
        Assert.True(double.IsNaN(UiScaleManager.ScaleDimension(double.NaN, 150)));
    }

    [Theory]
    [InlineData(800, 1920, 800)]
    [InlineData(2200, 1920, 1920)]
    [InlineData(800, 0, 800)]
    [InlineData(900, 1040, 900)]
    [InlineData(1200, 1040, 1040)]
    public void ClampDimension_RespectsAPositiveScreenLimit(double value, double maximum, double expected)
    {
        Assert.Equal(expected, UiScaleManager.ClampDimension(value, maximum));
    }
}
