using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host.Ipc;

/// <summary>A bidirectional local connection accepted by the IPC server.</summary>
internal sealed class IpcConnection : IAsyncDisposable
{
    public IpcConnection(Stream stream, string description)
    {
        Stream = stream;
        Description = description;
    }

    public Stream Stream { get; }

    public string Description { get; }

    public ValueTask DisposeAsync()
    {
        return Stream.DisposeAsync();
    }
}

/// <summary>Accepts local IPC connections for one transport family.</summary>
internal abstract class IpcListener : IAsyncDisposable
{
    public abstract ValueTask<IpcConnection> AcceptAsync(CancellationToken cancellationToken);

    public abstract ValueTask DisposeAsync();
}

/// <summary>Creates the platform listener for an endpoint.</summary>
internal static class IpcTransport
{
    public static IpcListener Create(IpcEndpoint endpoint, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (endpoint.Transport == IpcTransportKind.NamedPipe)
        {
            return new NamedPipeIpcListener(endpoint.Name);
        }

        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        return new UnixSocketIpcListener(endpoint.Name, log);
    }
}

/// <summary>Accepts Windows named-pipe connections restricted to the current user.</summary>
internal sealed class NamedPipeIpcListener : IpcListener
{
    private readonly string _pipeName;
    private System.IO.Pipes.NamedPipeServerStream? _pending;

    public NamedPipeIpcListener(string pipeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        _pipeName = pipeName;
    }

    public override async ValueTask<IpcConnection> AcceptAsync(CancellationToken cancellationToken)
    {
        _pending ??= new System.IO.Pipes.NamedPipeServerStream(
            _pipeName,
            System.IO.Pipes.PipeDirection.InOut,
            System.IO.Pipes.NamedPipeServerStream.MaxAllowedServerInstances,
            System.IO.Pipes.PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly,
            inBufferSize: 64 * 1024,
            outBufferSize: 64 * 1024);

        var server = _pending;
        await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
        _pending = null;
        return new IpcConnection(server, @"\\.\pipe\" + _pipeName);
    }

    public override ValueTask DisposeAsync()
    {
        if (_pending is { } pending)
        {
            _pending = null;
            pending.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>Accepts Unix domain socket connections.</summary>
internal sealed class UnixSocketIpcListener : IpcListener
{
    private readonly Socket _socket;
    private readonly string _path;
    private readonly IAppLogger _logger;

    public UnixSocketIpcListener(string socketPath, IAppLogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(socketPath);
        _logger = logger;
        _path = Path.GetFullPath(socketPath);
        PreparePath(_path);
        _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            _socket.Bind(new UnixDomainSocketEndPoint(_path));
            _socket.Listen(backlog: 8);
            HardenSocketFile(_path, _logger);
        }
        catch (Exception exception) when (exception is SocketException
            or ArgumentException
            or IOException
            or UnauthorizedAccessException)
        {
            _socket.Dispose();
            throw new IpcEndpointUnavailableException(
                $"The IPC control socket '{_path}' could not be opened: {exception.Message}",
                exception);
        }
        catch
        {
            _socket.Dispose();
            throw;
        }
    }

    public override async ValueTask<IpcConnection> AcceptAsync(CancellationToken cancellationToken)
    {
        Socket accepted = await _socket.AcceptAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // TCP_NODELAY (Socket.NoDelay) is meaningless for AF_UNIX and fails on Linux.
            return new IpcConnection(new NetworkStream(accepted, ownsSocket: true), _path);
        }
        catch
        {
            accepted.Dispose();
            throw;
        }
    }

    public override ValueTask DisposeAsync()
    {
        _socket.Dispose();
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.Debug($"The stale IPC socket file {_path} could not be removed.", exception);
        }

        return ValueTask.CompletedTask;
    }

    private static void PreparePath(string socketPath)
    {
        var directory = Path.GetDirectoryName(socketPath);
        if (string.IsNullOrEmpty(directory))
        {
            throw new InvalidOperationException("The IPC socket path has no directory.");
        }

        Directory.CreateDirectory(directory);
        IpcTokenStore.HardenDirectory(directory);
        if (!File.Exists(socketPath))
        {
            return;
        }

        if (CanConnect(socketPath))
        {
            throw new IpcEndpointUnavailableException(
                $"Another 5DO instance is already listening on {socketPath}.");
        }

        File.Delete(socketPath);
    }

    private static bool CanConnect(string socketPath)
    {
        try
        {
            using var probe = new Socket(
                AddressFamily.Unix,
                SocketType.Stream,
                ProtocolType.Unspecified);
            probe.Connect(new UnixDomainSocketEndPoint(socketPath));
            return true;
        }
        catch (Exception exception) when (exception is SocketException or IOException)
        {
            return false;
        }
    }

    private static void HardenSocketFile(string socketPath, IAppLogger logger)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(
                socketPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug($"The IPC socket file {socketPath} could not be hardened.", exception);
        }
    }
}

/// <summary>Thrown when the endpoint is already owned by another process.</summary>
public sealed class IpcEndpointUnavailableException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="IpcEndpointUnavailableException"/> class.</summary>
    public IpcEndpointUnavailableException()
        : base("The IPC endpoint is already in use.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcEndpointUnavailableException"/> class.</summary>
    /// <param name="message">The reason the endpoint could not be opened.</param>
    public IpcEndpointUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcEndpointUnavailableException"/> class.</summary>
    /// <param name="message">The reason the endpoint could not be opened.</param>
    /// <param name="innerException">The underlying failure.</param>
    public IpcEndpointUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
