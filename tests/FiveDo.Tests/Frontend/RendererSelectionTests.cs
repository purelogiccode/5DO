using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

public sealed class RendererSelectionTests
{
    [Theory]
    [InlineData(VideoRendererKind.OpenGl)]
    [InlineData(VideoRendererKind.Vulkan)]
    [InlineData(VideoRendererKind.Direct3D11)]
    public void MacOs_MapsGpuRenderersToVulkan(VideoRendererKind kind)
    {
        Assert.Equal(
            VideoRendererKind.Vulkan,
            DisplayRefreshController.NormalizeRendererKind(kind, isMacOs: true));
    }

    [Fact]
    public void MacOs_KeepsSoftwareRenderer()
    {
        Assert.Equal(
            VideoRendererKind.Software,
            DisplayRefreshController.NormalizeRendererKind(VideoRendererKind.Software, isMacOs: true));
    }

    [Theory]
    [InlineData(VideoRendererKind.Vulkan)]
    [InlineData(VideoRendererKind.OpenGl)]
    [InlineData(VideoRendererKind.Direct3D11)]
    [InlineData(VideoRendererKind.Software)]
    public void NonMacOs_KeepsTheRequestedRenderer(VideoRendererKind kind)
    {
        Assert.Equal(kind, DisplayRefreshController.NormalizeRendererKind(kind, isMacOs: false));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void SourcePacedVrrRequiresVrrAndAGpuPresenter(
        bool vrr,
        bool cpuFallback,
        bool expected)
    {
        Assert.Equal(expected, DisplayRefreshController.UsesSourcePacedVrr(vrr, cpuFallback));
    }

    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(0, true, false, false)]
    [InlineData(0, false, true, false)]
    [InlineData(60, false, false, false)]
    public void CompositorDisplayLoopOnlyRunsForMatchDisplayWithoutVrr(
        int rate,
        bool vrr,
        bool cpuFallback,
        bool expected)
    {
        Assert.Equal(
            expected,
            DisplayRefreshController.UsesCompositorDisplayLoop(rate, vrr, cpuFallback));
    }
}
