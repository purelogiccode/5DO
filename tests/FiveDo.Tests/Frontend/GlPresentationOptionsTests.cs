using System;
using System.IO;
using FiveDo.Frontend.Avalonia.Controls;

namespace FiveDo.Tests.Frontend;

public sealed class GlPresentationOptionsTests
{
    [Theory]
    [InlineData(null, GlPresentationMode.Auto)]
    [InlineData("", GlPresentationMode.Auto)]
    [InlineData("auto", GlPresentationMode.Auto)]
    [InlineData("default", GlPresentationMode.Auto)]
    [InlineData("wgl", GlPresentationMode.WglSwap)]
    [InlineData("swap", GlPresentationMode.WglSwap)]
    [InlineData("swapbuffers", GlPresentationMode.WglSwap)]
    [InlineData("dxgi", GlPresentationMode.DxgiFlip)]
    [InlineData("flip", GlPresentationMode.DxgiFlip)]
    [InlineData("dxgi-flip", GlPresentationMode.DxgiFlip)]
    public void TryParse_AcceptsModeNames(string? text, GlPresentationMode expected)
    {
        Assert.True(GlPresentationOptions.TryParse(text, out GlPresentationMode mode));
        Assert.Equal(expected, mode);
    }

    [Theory]
    [InlineData("metal")]
    [InlineData("vulkan")]
    [InlineData("wgl2")]
    public void TryParse_RejectsUnknownModes(string text)
    {
        Assert.False(GlPresentationOptions.TryParse(text, out _));
    }

    [Theory]
    [InlineData(GlPresentationMode.Auto, true, true)]
    [InlineData(GlPresentationMode.Auto, false, false)]
    [InlineData(GlPresentationMode.DxgiFlip, true, true)]
    [InlineData(GlPresentationMode.DxgiFlip, false, false)]
    [InlineData(GlPresentationMode.WglSwap, true, false)]
    public void ShouldUseDxgiFlip_RequiresInteropAndNonWglMode(
        GlPresentationMode requested,
        bool interopAvailable,
        bool expected)
    {
        Assert.Equal(expected, GlPresentationOptions.ShouldUseDxgiFlip(requested, interopAvailable));
    }

    [Fact]
    public void IsLocalOpenGlProxyPath_DetectsApplicationLocalProxy()
    {
        var systemDirectory = Path.Combine(Path.GetTempPath(), "fake-windows", "System32");
        var systemPath = Path.Combine(systemDirectory, "opengl32.dll");
        var localPath = Path.Combine(Path.GetTempPath(), "fake-app", "opengl32.dll");

        Assert.False(GlPresentationOptions.IsLocalOpenGlProxyPath(systemPath, systemDirectory));
        Assert.True(GlPresentationOptions.IsLocalOpenGlProxyPath(localPath, systemDirectory));
        Assert.False(GlPresentationOptions.IsLocalOpenGlProxyPath(null, systemDirectory));
        Assert.False(GlPresentationOptions.IsLocalOpenGlProxyPath(localPath, null));
    }

    [Fact]
    public void HasLocalOpenGlProxy_FindsAdjacentProxyDll()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-proxy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            Assert.False(GlPresentationOptions.HasLocalOpenGlProxy(directory));
            File.WriteAllBytes(Path.Combine(directory, "opengl32.dll"), [0]);
            Assert.True(GlPresentationOptions.HasLocalOpenGlProxy(directory));
            Assert.False(GlPresentationOptions.HasLocalOpenGlProxy(string.Empty));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
