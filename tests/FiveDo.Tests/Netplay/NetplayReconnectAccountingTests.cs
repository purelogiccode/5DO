using System;
using FiveDo.Cli;

namespace FiveDo.Tests.Netplay;

/// <summary>
/// Covers join frame accounting after a mid-session reconnect rebases onto the host state.
/// The join can run ahead by the input delay before timing out, so the rebased host frame
/// must determine how many frames remain rather than the pre-reconnect executed counter.
/// </summary>
public sealed class NetplayReconnectAccountingTests
{
    [Theory]
    [InlineData(0, 0, 3000, 0)]
    [InlineData(0, 203, 3000, 203)]
    [InlineData(0, 2990, 3000, 2990)]
    [InlineData(0, 3000, 3000, 3000)]
    [InlineData(0, 3500, 3000, 3000)]
    [InlineData(120, 123, 50, 3)]
    [InlineData(0, -5, 3000, 0)]
    public void CompletedFramesForState_UsesRebasedHostFrame(
        long initialStartFrame,
        long stateStartFrame,
        long targetFrames,
        long expected)
    {
        Assert.Equal(
            expected,
            NetplayCommand.CompletedFramesForState(initialStartFrame, stateStartFrame, targetFrames));
    }

    [Fact]
    public void CompletedFramesForState_RejectsNegativeTarget()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => NetplayCommand.CompletedFramesForState(0, 0, -1));
    }
}
