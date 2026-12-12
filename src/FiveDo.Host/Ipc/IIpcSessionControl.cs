using System;
using System.Threading;
using System.Threading.Tasks;

namespace FiveDo.Host.Ipc;

/// <summary>
/// The session surface an <see cref="IpcControlServer"/> drives.
/// </summary>
/// <remarks>
/// Implementations marshal work to whatever thread owns the emulated machine. The server
/// calls one method at a time per connection and never calls these members from the core
/// emulation thread, so an implementation may show UI or wait for a frame boundary.
/// </remarks>
public interface IIpcSessionControl
{
    /// <summary>Gets a snapshot of the running session.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The session status.</returns>
    ValueTask<IpcStatusResult> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Gets information about the loaded game.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The game information.</returns>
    ValueTask<IpcGameResult> GetGameAsync(CancellationToken cancellationToken);

    /// <summary>Starts emulation, optionally opening a disc first.</summary>
    /// <param name="discPath">An absolute disc image path, or <see langword="null"/> to resume the loaded game.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resulting session state.</returns>
    ValueTask<IpcActionResult> StartAsync(string? discPath, CancellationToken cancellationToken);

    /// <summary>Stops emulation and returns to the library.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resulting session state.</returns>
    ValueTask<IpcActionResult> StopAsync(CancellationToken cancellationToken);

    /// <summary>Pauses emulation.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resulting session state.</returns>
    ValueTask<IpcActionResult> PauseAsync(CancellationToken cancellationToken);

    /// <summary>Resumes emulation.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resulting session state.</returns>
    ValueTask<IpcActionResult> ResumeAsync(CancellationToken cancellationToken);

    /// <summary>Writes the current state to a save slot.</summary>
    /// <param name="slot">The zero-based slot, or <see langword="null"/> for the selected slot.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The written slot.</returns>
    ValueTask<IpcSlotResult> SaveAsync(int? slot, CancellationToken cancellationToken);

    /// <summary>Loads a save slot into the running machine.</summary>
    /// <param name="slot">The zero-based slot, or <see langword="null"/> for the selected slot.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The loaded slot.</returns>
    ValueTask<IpcSlotResult> LoadAsync(int? slot, CancellationToken cancellationToken);

    /// <summary>Captures a screenshot of the current frame.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The written screenshot.</returns>
    ValueTask<IpcScreenshotResult> ScreenshotAsync(CancellationToken cancellationToken);

    /// <summary>Lists the cheats for the loaded game.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The cheat entries.</returns>
    ValueTask<IpcCheatResult[]> ListCheatsAsync(CancellationToken cancellationToken);

    /// <summary>Enables or disables one cheat.</summary>
    /// <param name="id">The cheat identifier returned by <see cref="ListCheatsAsync"/>.</param>
    /// <param name="enabled">The requested state.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated cheat entry.</returns>
    ValueTask<IpcCheatResult> SetCheatAsync(string id, bool enabled, CancellationToken cancellationToken);

    /// <summary>Lists the runtime game patches for the loaded game.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The patch entries.</returns>
    ValueTask<IpcPatchResult[]> ListPatchesAsync(CancellationToken cancellationToken);

    /// <summary>Enables or disables one runtime game patch.</summary>
    /// <param name="id">The patch identifier returned by <see cref="ListPatchesAsync"/>.</param>
    /// <param name="enabled">The requested state.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated patch entry.</returns>
    ValueTask<IpcPatchResult> SetPatchAsync(string id, bool enabled, CancellationToken cancellationToken);
}

/// <summary>
/// Thrown by <see cref="IIpcSessionControl"/> implementations to return a typed error
/// instead of an <see cref="IpcErrorCodes.InternalError"/>.
/// </summary>
public sealed class IpcCommandException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="IpcCommandException"/> class.</summary>
    public IpcCommandException()
        : this(IpcErrorCodes.InternalError, "The command failed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcCommandException"/> class.</summary>
    /// <param name="message">A human-readable explanation.</param>
    public IpcCommandException(string message)
        : this(IpcErrorCodes.InternalError, message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcCommandException"/> class.</summary>
    /// <param name="code">One of the <see cref="IpcErrorCodes"/> constants.</param>
    /// <param name="message">A human-readable explanation safe to show to a user.</param>
    public IpcCommandException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Initializes a new instance of the <see cref="IpcCommandException"/> class.</summary>
    /// <param name="message">A human-readable explanation.</param>
    /// <param name="innerException">The underlying failure.</param>
    public IpcCommandException(string message, Exception innerException)
        : this(IpcErrorCodes.InternalError, message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcCommandException"/> class.</summary>
    /// <param name="code">One of the <see cref="IpcErrorCodes"/> constants.</param>
    /// <param name="message">A human-readable explanation.</param>
    /// <param name="innerException">The underlying failure.</param>
    public IpcCommandException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>Gets the typed error code.</summary>
    public string Code { get; }
}
