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
}
