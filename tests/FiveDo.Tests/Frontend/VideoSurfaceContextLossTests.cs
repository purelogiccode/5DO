using System;
using System.Reflection;
using FiveDo.Frontend.Avalonia.Controls;

namespace FiveDo.Tests.Frontend;

public sealed class VideoSurfaceContextLossTests
{
    [Fact]
    public void LosingTheContextWaitsForRecoveryInsteadOfFailing()
    {
        using var surface = new VideoSurface();
        var lost = false;
        var failed = false;
        surface.OpenGlLost += (_, _) => lost = true;
        surface.OpenGlFailed += (_, _) => failed = true;

        MethodInfo onLost = typeof(VideoSurface).GetMethod(
            "OnOpenGlLost",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("OnOpenGlLost was not found.");
        onLost.Invoke(surface, parameters: null);

        Assert.True(lost);
        Assert.False(failed);
        Assert.False(surface.IsOpenGlAvailable);
    }
}
