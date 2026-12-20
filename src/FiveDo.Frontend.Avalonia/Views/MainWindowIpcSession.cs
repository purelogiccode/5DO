using System;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host.Ipc;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Adapts the desktop shell to the transport-neutral <see cref="IIpcSessionControl"/>
/// surface. Keeping the adapter separate from <see cref="MainWindow"/> lets the IPC server
/// run against any session implementation, including the headless session used by tests.
/// </summary>
internal sealed class MainWindowIpcSession : IIpcSessionControl
{
    private readonly MainWindow _window;

    /// <summary>Initializes a new adapter around the desktop shell.</summary>
    /// <param name="window">Desktop shell that owns the session state.</param>
    public MainWindowIpcSession(MainWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
    }

    /// <inheritdoc />
    public ValueTask<IpcStatusResult> GetStatusAsync(CancellationToken cancellationToken)
    {
        return _window.GetIpcStatusAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcGameResult> GetGameAsync(CancellationToken cancellationToken)
    {
        return _window.GetIpcGameAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcActionResult> StartAsync(string? discPath, CancellationToken cancellationToken)
    {
        return _window.StartFromIpcAsync(discPath, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcActionResult> StopAsync(CancellationToken cancellationToken)
    {
        return _window.StopFromIpcAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcActionResult> PauseAsync(CancellationToken cancellationToken)
    {
        return _window.PauseFromIpcAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcActionResult> ResumeAsync(CancellationToken cancellationToken)
    {
        return _window.ResumeFromIpcAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcSlotResult> SaveAsync(int? slot, CancellationToken cancellationToken)
    {
        return _window.SaveFromIpcAsync(slot, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcSlotResult> LoadAsync(int? slot, CancellationToken cancellationToken)
    {
        return _window.LoadFromIpcAsync(slot, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcScreenshotResult> ScreenshotAsync(CancellationToken cancellationToken)
    {
        return _window.CaptureIpcScreenshotAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcCheatResult[]> ListCheatsAsync(CancellationToken cancellationToken)
    {
        return _window.ListIpcCheatsAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcCheatResult> SetCheatAsync(
        string id,
        bool enabled,
        CancellationToken cancellationToken)
    {
        return _window.SetIpcCheatAsync(id, enabled, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcPatchResult[]> ListPatchesAsync(CancellationToken cancellationToken)
    {
        return _window.ListIpcPatchesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IpcPatchResult> SetPatchAsync(
        string id,
        bool enabled,
        CancellationToken cancellationToken)
    {
        return _window.SetIpcPatchAsync(id, enabled, cancellationToken);
    }
}
