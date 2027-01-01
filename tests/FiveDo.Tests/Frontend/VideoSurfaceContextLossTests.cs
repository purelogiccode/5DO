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

        bool native = VideoSurface.UsesNativeWindowsSurface;
        MethodInfo onLost = typeof(VideoSurface).GetMethod(
            "OnOpenGlLost",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("OnOpenGlLost was not found.");
        onLost.Invoke(surface, parameters: null);

        if (native)
        {
            // The native WGL game surface is independent of Avalonia's compositor
            // context; losing the UI context must not disturb the game presenter.
            Assert.False(lost);
            Assert.False(failed);
            Assert.False(surface.IsOpenGlAvailable);
            return;
        }

        Assert.True(lost);
        Assert.False(failed);
        Assert.False(surface.IsOpenGlAvailable);
    }
}
