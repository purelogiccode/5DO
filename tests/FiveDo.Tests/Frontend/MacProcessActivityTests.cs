using System;
using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

public sealed class MacProcessActivityTests
{
    [Fact]
    public void Begin_IsNoOpOutsideMacOs()
    {
        if (OperatingSystem.IsMacOS())
        {
            // The real AppKit assertion is exercised only on the macOS validation host.
            return;
        }

        using MacProcessActivity? activity = MacProcessActivity.Begin("test");
        Assert.Null(activity);
    }
}
