using System.Threading;
using FiveDo.Frontend.Avalonia.Input;

namespace FiveDo.Tests.Input;

public sealed class DirectInputGamepadSourceTests
{
    [Fact]
    public void TryJoinWorker_NullWorker_ReturnsTrue()
    {
        Assert.True(DirectInputGamepadSource.TryJoinWorker(null));
    }

    [Fact]
    public void TryJoinWorker_CurrentThread_ReturnsFalse()
    {
        Assert.False(DirectInputGamepadSource.TryJoinWorker(Thread.CurrentThread));
    }

    [Fact]
    public void TryJoinWorker_UnstartedThread_IsTreatedAsStopped()
    {
        var worker = new Thread(static () => { });

        Assert.True(DirectInputGamepadSource.TryJoinWorker(worker));
    }

    [Fact]
    public void TryJoinWorker_StartedThread_JoinsAndReturnsTrue()
    {
        var worker = new Thread(static () => { });
        worker.Start();

        Assert.True(DirectInputGamepadSource.TryJoinWorker(worker));
    }

    [Fact]
    public void EmptySample_AcceptsAPovOnlyDirection()
    {
        var axes = new int[DirectInputStateTranslator.AxisCount];
        var buttons = new byte[DirectInputStateTranslator.ButtonCount];

        Assert.True(DirectInputGamepadSource.IsEmptySample(axes, [0xFFFFFFFFu], buttons));
        Assert.False(DirectInputGamepadSource.IsEmptySample(axes, [9000u], buttons));
    }

    [Theory]
    [InlineData(unchecked((int)0x8007001E), 0, true)]
    [InlineData(unchecked((int)0x8007001E), unchecked((int)0x8007001E), false)]
    [InlineData(unchecked((int)0x8007000C), unchecked((int)0x8007000C), true)]
    public void PollRetention_KeepsReacquiredInputLostDevices(int pollResult, int acquireResult, bool retained)
    {
        Assert.Equal(retained, DirectInputGamepadSource.ShouldRetainAfterPoll(pollResult, acquireResult));
    }
}
