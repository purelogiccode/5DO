using System.Threading.Tasks;
using FiveDo.Frontend.Avalonia.Views;

namespace FiveDo.Tests.Frontend;

public sealed class ViewerSnapshotBrokerTests
{
    [Fact]
    public void Get_BeforeAnyCapture_ReturnsNullAtVersionZero()
    {
        var broker = new ViewerSnapshotBroker<Snapshot>();

        (Snapshot? snapshot, long version) = broker.Get();

        Assert.Null(snapshot);
        Assert.Equal(0, version);
        Assert.Null(broker.Peek());
    }

    [Fact]
    public void Publish_StoresLatestSnapshotAndAdvancesVersion()
    {
        var broker = new ViewerSnapshotBroker<Snapshot>();
        var first = new Snapshot(1);
        var second = new Snapshot(2);

        broker.Publish(first);
        (Snapshot? snapshot, long version) = broker.Get();

        Assert.Same(first, snapshot);
        Assert.Equal(1, version);
        Assert.Same(first, broker.Peek());

        broker.Publish(second);
        (snapshot, version) = broker.Get();

        Assert.Same(second, snapshot);
        Assert.Equal(2, version);
    }

    [Fact]
    public void Request_CoalescesUntilConsumed()
    {
        var broker = new ViewerSnapshotBroker<Snapshot>();

        Assert.False(broker.ConsumeRequest());

        broker.Request();
        broker.Request();

        Assert.True(broker.ConsumeRequest());
        Assert.False(broker.ConsumeRequest());

        broker.Request();
        Assert.True(broker.ConsumeRequest());
    }

    [Fact]
    public void Invalidate_ClearsSnapshotPendingRequestAndAdvancesVersion()
    {
        var broker = new ViewerSnapshotBroker<Snapshot>();
        broker.Publish(new Snapshot(1));
        broker.Request();

        broker.Invalidate();

        (Snapshot? snapshot, long version) = broker.Get();
        Assert.Null(snapshot);
        Assert.Equal(2, version);
        Assert.False(broker.ConsumeRequest());
    }

    [Fact]
    public async Task ConcurrentPublishAndGet_KeepSnapshotAndVersionConsistent()
    {
        var broker = new ViewerSnapshotBroker<Snapshot>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task publisher = Task.Run(() =>
        {
            started.SetResult();
            for (var version = 1; version <= 2_000; version++)
            {
                broker.Publish(new Snapshot(version));
            }
        });

        await started.Task;
        long previous = 0;
        while (!publisher.IsCompleted)
        {
            (Snapshot? snapshot, long version) = broker.Get();
            Assert.True(version >= previous);
            previous = version;
            if (snapshot is not null)
            {
                Assert.Equal(version, snapshot.Version);
            }
        }

        await publisher;
        (Snapshot? last, long finalVersion) = broker.Get();
        Assert.Equal(2_000, finalVersion);
        Assert.Equal(2_000, last?.Version);
    }

    private sealed record Snapshot(long Version);
}
