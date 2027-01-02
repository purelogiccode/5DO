using System;
using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;

namespace FiveDo.Host.Ipc;

/// <summary>Thrown when the IPC control client cannot reach or talk to the session.</summary>
public sealed class IpcClientException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="IpcClientException"/> class.</summary>
    public IpcClientException()
        : base("The IPC control connection failed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcClientException"/> class.</summary>
    /// <param name="message">A human-readable explanation.</param>
    public IpcClientException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcClientException"/> class.</summary>
    /// <param name="message">A human-readable explanation.</param>
    /// <param name="innerException">The underlying transport failure.</param>
    public IpcClientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// A minimal client for the 5DO IPC control socket.
/// </summary>
/// <remarks>
/// The client reads the bearer token from <see cref="IpcTokenStore"/> by default and
/// attaches it to every request, so a one-shot process can authenticate without a
/// separate handshake. Requests are serialized on one connection and responses are
/// matched by the echoed identifier.
/// </remarks>
public sealed class IpcControlClient : IAsyncDisposable
{
    private readonly Stream _stream;
    private readonly IpcFrameReader _reader;
    private readonly string? _token;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _nextId;
    private bool _disposed;
    private bool _faulted;

    private IpcControlClient(Stream stream, string? token)
    {
        _stream = stream;
        _reader = new IpcFrameReader(stream, IpcProtocol.MaxResponseBytes);
        _token = token;
    }

    /// <summary>
    /// Connects to the endpoint for the active data directory.
    /// </summary>
    /// <param name="endpoint">Endpoint to connect to. Defaults to <see cref="IpcEndpoint.Resolve"/>.</param>
    /// <param name="token">Control token. Defaults to the token stored for the data directory.</param>
    /// <param name="cancellationToken">Cancels the connection attempt.</param>
    /// <returns>A connected client.</returns>
    /// <exception cref="IpcClientException">The session is not reachable or has no token.</exception>
    public static ValueTask<IpcControlClient> ConnectAsync(
        IpcEndpoint? endpoint = null,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        return ConnectAsync(endpoint, token, logger: null, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Connects to the endpoint using an optional logger for token diagnostics.
    /// </summary>
    /// <param name="endpoint">Endpoint to connect to. Defaults to <see cref="IpcEndpoint.Resolve"/>.</param>
    /// <param name="token">Control token. Defaults to the token stored for the data directory.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <param name="cancellationToken">Cancels the connection attempt.</param>
    /// <returns>A connected client.</returns>
    /// <exception cref="IpcClientException">The session is not reachable or has no token.</exception>
    public static async ValueTask<IpcControlClient> ConnectAsync(
        IpcEndpoint? endpoint,
        string? token,
        IAppLogger? logger,
        CancellationToken cancellationToken = default)
    {
        endpoint ??= IpcEndpoint.Resolve();
        token ??= IpcTokenStore.TryReadToken(logger: logger)
            ?? throw new IpcClientException(
                "No IPC control token was found. Enable the control socket in 5DO settings first.");

        Stream stream;
        try
        {
            stream = await ConnectStreamAsync(endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IpcClientException(
                $"Timed out connecting to {endpoint.DisplayPath}.",
                exception);
        }
        catch (Exception exception) when (exception is IOException
            or SocketException
            or TimeoutException
            or UnauthorizedAccessException)
        {
            throw new IpcClientException(
                $"5DO is not listening on {endpoint.DisplayPath}. Is the desktop running with IPC control enabled?",
                exception);
        }

        return new IpcControlClient(stream, token);
    }

    /// <summary>Sends one request and reads its response.</summary>
    /// <param name="command">Command name.</param>
    /// <param name="slot">Optional save slot for <c>save</c> and <c>load</c>.</param>
    /// <param name="target">Optional cheat or patch identifier.</param>
    /// <param name="enabled">Optional enabled state for toggle commands.</param>
    /// <param name="disc">Optional absolute disc path for <c>start</c>.</param>
    /// <param name="timeout">Response timeout. Defaults to <see cref="IpcProtocol.DefaultRequestTimeout"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The parsed response, including typed errors.</returns>
    /// <exception cref="IpcClientException">The connection failed or returned an unreadable frame.</exception>
    public ValueTask<IpcResponse> SendAsync(
        string command,
        int? slot = null,
        string? target = null,
        bool? enabled = null,
        string? disc = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        return SendAsync(
            new IpcRequest
            {
                Command = command,
                Slot = slot,
                Target = target,
                Enabled = enabled,
                Disc = disc,
            },
            timeout,
            cancellationToken);
    }

    /// <summary>Sends one request and reads its response.</summary>
    /// <param name="request">The request to send.</param>
    /// <param name="timeout">Response timeout. Defaults to <see cref="IpcProtocol.DefaultRequestTimeout"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The parsed response, including typed errors.</returns>
    /// <exception cref="IpcClientException">The connection failed or returned an unreadable frame.</exception>
    public async ValueTask<IpcResponse> SendAsync(
        IpcRequest request,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ObjectDisposedException.ThrowIf(_disposed, this);
        long id = request.Id != 0 ? request.Id : Interlocked.Increment(ref _nextId);
        IpcRequest framed = request with
        {
            Id = id,
            Protocol = request.Protocol ?? IpcProtocol.Version,
            Token = request.Token ?? _token,
        };

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_faulted)
            {
                throw new IpcClientException(
                    "The IPC connection was interrupted by an earlier failure. Reconnect to 5DO.");
            }

            byte[] payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                framed,
                IpcJsonContext.Default.IpcRequest);
            if (payload.Length > IpcProtocol.MaxRequestBytes)
            {
                throw new IpcClientException(
                    $"The IPC request is {payload.Length} bytes; the protocol limit is {IpcProtocol.MaxRequestBytes} bytes.");
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            linked.CancelAfter(timeout ?? IpcProtocol.DefaultRequestTimeout);
            try
            {
                await IpcFrameWriter.WriteAsync(_stream, payload, linked.Token).ConfigureAwait(false);
                string line = await _reader.ReadLineAsync(linked.Token).ConfigureAwait(false)
                    ?? throw new IpcClientException("5DO closed the IPC connection before responding.");
                IpcResponse response = System.Text.Json.JsonSerializer.Deserialize(
                           line,
                           IpcJsonContext.Default.IpcResponse)
                       ?? throw new IpcClientException("5DO returned an empty IPC response.");
                if (response.Id != id)
                {
                    Fault();
                    throw new IpcClientException(
                        $"5DO returned a response for request {response.Id} while request {id} was pending.");
                }

                return response;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Fault();
                throw;
            }
            catch (OperationCanceledException exception)
            {
                Fault();
                throw new IpcClientException("5DO did not answer the IPC request in time.", exception);
            }
            catch (IpcFrameTooLargeException exception)
            {
                Fault();
                throw new IpcClientException("5DO returned an oversized IPC response.", exception);
            }
            catch (System.Text.Json.JsonException exception)
            {
                Fault();
                throw new IpcClientException("5DO returned an unreadable IPC response.", exception);
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException)
            {
                Fault();
                throw new IpcClientException("The IPC connection failed.", exception);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        // Do not dispose the semaphore while a SendAsync may still be queued or
        // releasing it; SemaphoreSlim allocates no unmanaged handle unless AvailableWaitHandle is used.
        await _stream.DisposeAsync().ConfigureAwait(false);
    }

    private void Fault()
    {
        _faulted = true;
        try
        {
            _stream.Dispose();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The connection is already unusable.
        }
    }

    private static async ValueTask<Stream> ConnectStreamAsync(
        IpcEndpoint endpoint,
        CancellationToken cancellationToken)
    {
        if (endpoint.Transport == IpcTransportKind.NamedPipe)
        {
            var pipe = new NamedPipeClientStream(
                ".",
                endpoint.Name,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(5000, cancellationToken).ConfigureAwait(false);
                return pipe;
            }
            catch
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(
                    new UnixDomainSocketEndPoint(endpoint.Name),
                    timeout.Token)
                .ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
