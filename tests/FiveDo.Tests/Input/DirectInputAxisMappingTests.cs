using FiveDo.Frontend.Avalonia.Input;

namespace FiveDo.Tests.Input;

public sealed class DirectInputAxisMappingTests
{
    [Fact]
    public void Detect_ClassicLayout_WhenTheRxRyPairRestsAtCenter()
    {
        int[] axes = [0, 0, -10000, 0, 0, 10000, 0, 0];

        Assert.Equal(DirectInputLayout.Classic, DirectInputAxisMapping.Detect(axes));
    }

    [Fact]
    public void Detect_PlayStationLayout_WhenTheZRzPairRestsAtCenter()
    {
        int[] axes = [0, 0, 80, -10000, -10000, -156, 0, 0];

        Assert.Equal(DirectInputLayout.PlayStation, DirectInputAxisMapping.Detect(axes));
    }

    [Fact]
    public void Detect_AmbiguousRest_FallsBackToClassic()
    {
        Assert.Equal(DirectInputLayout.Classic, DirectInputAxisMapping.Detect(new int[8]));
    }

    [Fact]
    public void TryDetect_DeflectedPairs_ReturnsNullUntilARestSample()
    {
        int[] axes = [0, 0, 10000, 10000, 10000, 10000, 0, 0];

        Assert.Null(DirectInputAxisMapping.TryDetect(axes));
    }

    [Fact]
    public void Normalize_SwapsThePlayStationStickAndTriggerPairs()
    {
        int[] axes = [10, 20, 30, 40, 50, 60, 70, 80];
        int[] destination = new int[8];

        DirectInputAxisMapping.Normalize(axes, DirectInputLayout.PlayStation, destination);

        Assert.Equal([10, 20, 40, 30, 60, 50, 70, 80], destination);
    }

    [Fact]
    public void Normalize_PreservesTheClassicOrder()
    {
        int[] axes = [10, 20, 30, 40, 50, 60, 70, 80];
        int[] destination = new int[8];

        DirectInputAxisMapping.Normalize(axes, DirectInputLayout.Classic, destination);

        Assert.Equal(axes, destination);
    }
}
