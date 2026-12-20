using System.Threading;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Thread-safe handoff for a read-only viewer snapshot captured on the core thread and
/// polled by a dialog on the UI thread.
/// </summary>
/// <remarks>
/// The core thread publishes immutable snapshots; UI callers read the current snapshot
/// and its monotonic version together under one lock. The pending-request flag is an
/// atomic latch so repeated UI requests coalesce into one core-thread capture.
/// </remarks>
/// <typeparam name="T">Immutable snapshot reference type.</typeparam>
internal sealed class ViewerSnapshotBroker<T>
    where T : class
{
    private readonly Lock _gate = new();
    private T? _snapshot;
    private long _version;
    private int _requested;

    /// <summary>Gets the current snapshot and its monotonic version.</summary>
    /// <returns>The latest snapshot (or <see langword="null"/>) and its version.</returns>
    public (T? Snapshot, long Version) Get()
    {
        lock (_gate)
        {
            return (_snapshot, _version);
        }
    }

    /// <summary>Reads the current snapshot without copying the version.</summary>
    /// <returns>The latest snapshot, or <see langword="null"/> after invalidation.</returns>
    public T? Peek()
    {
        lock (_gate)
        {
            return _snapshot;
        }
    }

    /// <summary>Stores a newly captured snapshot and advances the version.</summary>
    /// <param name="snapshot">Immutable snapshot to publish.</param>
    public void Publish(T snapshot)
    {
        lock (_gate)
        {
            _snapshot = snapshot;
            _version++;
        }
    }

    /// <summary>Marks that the next core tick should capture a fresh snapshot.</summary>
    public void Request()
    {
        Interlocked.Exchange(ref _requested, 1);
    }

    /// <summary>Atomically consumes a pending capture request.</summary>
    /// <returns><see langword="true"/> when a capture was requested since the last consume.</returns>
    public bool ConsumeRequest()
    {
        return Interlocked.Exchange(ref _requested, 0) != 0;
    }

    /// <summary>Clears the cached snapshot, drops pending requests, and advances the version.</summary>
    public void Invalidate()
    {
        Interlocked.Exchange(ref _requested, 0);
        lock (_gate)
        {
            _snapshot = null;
            _version++;
        }
    }
}
