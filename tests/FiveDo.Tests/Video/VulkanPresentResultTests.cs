using FiveDo.Video.Vulkan;
using Silk.NET.Vulkan;

namespace FiveDo.Tests.Video;

/// <summary>
/// Regression coverage for MoltenVK's valid <c>VK_SUBOPTIMAL_KHR</c> acquire and present
/// results. Treating them as fatal used to tear down the macOS native surface.
/// </summary>
public sealed class VulkanPresentResultTests
{
    [Theory]
    [InlineData(Result.Success, true)]
    [InlineData(Result.SuboptimalKhr, true)]
    [InlineData(Result.Timeout, true)]
    [InlineData(Result.NotReady, true)]
    [InlineData(Result.ErrorOutOfDateKhr, false)]
    [InlineData(Result.ErrorSurfaceLostKhr, false)]
    [InlineData(Result.ErrorDeviceLost, false)]
    public void IsAcquireResultValid_AcceptsSuboptimalAndTransientResults(
        Result result,
        bool expected)
    {
        Assert.Equal(expected, VulkanOffscreenRenderer.IsAcquireResultValid(result));
    }

    [Theory]
    [InlineData(Result.Success, false)]
    [InlineData(Result.SuboptimalKhr, true)]
    [InlineData(Result.ErrorOutOfDateKhr, true)]
    [InlineData(Result.ErrorSurfaceLostKhr, false)]
    [InlineData(Result.Timeout, false)]
    public void NeedsSwapchainRecreateOnPresent_RecreatesOnlyForStaleSwapchains(
        Result result,
        bool expected)
    {
        Assert.Equal(expected, VulkanOffscreenRenderer.NeedsSwapchainRecreateOnPresent(result));
    }
}
