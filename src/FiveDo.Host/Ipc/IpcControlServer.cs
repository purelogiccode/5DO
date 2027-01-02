using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host.Ipc;

/// <summary>
/// Serves the local JSON control protocol over a named pipe or Unix domain socket.
/// </summary>
/// <remarks>
/// <para>
/// Every connection must present the token stored by <see cref="IpcTokenStore"/> before
/// any command runs. The server never opens a TCP listener: Windows uses a named pipe
/// created with <c>PipeOptions.CurrentUserOnly</c> and Unix-like systems use an
/// owner-only Unix domain socket file.
/// </para>
/// <para>
/// Frames are one JSON object per line (UTF-8, <c>\n</c>-terminated). Requests are
/// processed sequentially per connection; connections are independent.
/// </para>
/// </remarks>
public sealed class IpcControlServer : IAsyncDisposable
{
    private readonly IIpcSessionControl _session;
    private readonly IAppLogger _logger;
    private readonly IpcListener _listener;
    private readonly string _token;
    private readonly string _version;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<long, IpcConnection> _connections = new();
    private readonly ConcurrentDictionary<long, Task> _handlers = new();
    private long _nextConnectionId;
    private Task? _acceptLoop;
    private int _started;
    private int _stopped;

    /// <summary>Initializes a new instance of the <see cref="IpcControlServer"/> class.</summary>
    /// <param name="session">The session surface to control.</param>
    /// <param name="endpoint">The local endpoint to bind.</param>
    /// <param name="token">The bearer token clients must present.</param>
    /// <param name="version">Optional product version reported by <c>hello</c>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <exception cref="IpcEndpointUnavailableException">Another process owns the endpoint.</exception>
    public IpcControlServer(
        IIpcSessionControl session,
        IpcEndpoint endpoint,
        string token,
        string? version = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        _session = session;
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        Endpoint = endpoint;
        _token = token;
        _version = version ?? ResolveVersion();
        _listener = IpcTransport.Create(endpoint, _logger);
    }

    /// <summary>Gets the bound endpoint.</summary>
    public IpcEndpoint Endpoint { get; }

    /// <summary>Gets the product version reported to clients.</summary>
    public string Version => _version;

    /// <summary>Gets the number of open client connections.</summary>
    public int ConnectedClients => _connections.Count;

    /// <summary>Gets a value indicating whether the accept loop is running.</summary>
    public bool IsListening => Volatile.Read(ref _started) == 1 && _acceptLoop is { IsCompleted: false };

    /// <summary>Starts accepting connections.</summary>
    /// <exception cref="InvalidOperationException">The server was already started.</exception>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _stopped) == 1, this);
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            throw new InvalidOperationException("The IPC control server is already started.");
        }

        _acceptLoop = AcceptLoopAsync(_stop.Token);
        _logger.Information(
            string.Create(
                CultureInfo.InvariantCulture,
                $"IPC control socket listening on {Endpoint.DisplayPath} for the current user only."));
    }

    /// <summary>
    /// Stops accepting connections and closes open client streams without waiting for
    /// in-flight command handlers.
    /// </summary>
    /// <remarks>
    /// This overload is safe to call from the UI thread during shutdown, where waiting for
    /// a handler that marshals back to the UI thread would deadlock. Use
    /// <see cref="DisposeAsync"/> when the caller can wait for handlers to finish.
    /// </remarks>
    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            _listener.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            _logger.Debug("The IPC listener could not be closed cleanly.", exception);
        }

        foreach (IpcConnection connection in _connections.Values)
        {
            try
            {
                connection.Stream.Dispose();
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException)
            {
                _logger.Debug("An IPC client stream could not be closed cleanly.", exception);
            }
        }

        _logger.Debug("IPC control socket stopped.");
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Stop();
        if (_acceptLoop is { } loop)
        {
            await IgnoreCancellationAsync(loop).ConfigureAwait(false);
        }

        Task[] handlers = [.. _handlers.Values];
        if (handlers.Length > 0)
        {
            await IgnoreCancellationAsync(Task.WhenAll(handlers)).ConfigureAwait(false);
        }

        _stop.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            IpcConnection connection;
            try
            {
                connection = await _listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception exception) when (exception is IOException or SocketException)
            {
                _logger.Debug("The IPC accept loop could not accept a connection.", exception);
                continue;
            }

            long id = Interlocked.Increment(ref _nextConnectionId);
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _connections[id] = connection;
            Task handler = HandleConnectionAsync(id, connection, start.Task, cancellationToken);
            _handlers[id] = handler;
            start.SetResult();
        }
    }

    private async Task HandleConnectionAsync(
        long connectionId,
        IpcConnection connection,
        Task start,
        CancellationToken cancellationToken)
    {
        await start.ConfigureAwait(false);
        var reader = new IpcFrameReader(connection.Stream);
        var authenticated = false;
        var authenticationFailures = 0;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                string? line;
                using (var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    idle.CancelAfter(IpcProtocol.IdleTimeout);
                    try
                    {
                        line = await reader.ReadLineAsync(idle.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        _logger.Debug(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Closing idle IPC connection {connection.Description}."));
                        break;
                    }
                }

                if (line is null)
                {
                    break;
                }

                if (line.Length == 0)
                {
                    continue;
                }

                IpcRequest? request;
                try
                {
                    request = JsonSerializer.Deserialize(line, IpcJsonContext.Default.IpcRequest);
                }
                catch (JsonException exception)
                {
                    _logger.Debug("An IPC request line was not valid JSON.", exception);
                    await WriteResponseAsync(
                        Failure(0, IpcErrorCodes.InvalidJson, "The request line is not valid JSON."),
                        connection,
                        cancellationToken).ConfigureAwait(false);
                    break;
                }

                if (request is null)
                {
                    await WriteResponseAsync(
                        Failure(0, IpcErrorCodes.InvalidJson, "The request line must be a JSON object."),
                        connection,
                        cancellationToken).ConfigureAwait(false);
                    break;
                }

                if (!authenticated)
                {
                    if (!IpcTokenStore.Matches(_token, request.Token))
                    {
                        authenticationFailures++;
                        _logger.Debug(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"An IPC client at {connection.Description} presented an invalid token."));
                        await WriteResponseAsync(
                            Failure(
                                request.Id,
                                IpcErrorCodes.Unauthorized,
                                "A valid control token is required."),
                            connection,
                            cancellationToken).ConfigureAwait(false);
                        if (authenticationFailures >= IpcProtocol.MaxAuthenticationFailures)
                        {
                            break;
                        }

                        continue;
                    }

                    authenticated = true;
                }
                else if (request.Token is not null && !IpcTokenStore.Matches(_token, request.Token))
                {
                    await WriteResponseAsync(
                        Failure(
                            request.Id,
                            IpcErrorCodes.Unauthorized,
                            "The presented control token does not match this session."),
                        connection,
                        cancellationToken).ConfigureAwait(false);
                    break;
                }

                if (request.Protocol is { } protocol && protocol != IpcProtocol.Version)
                {
                    await WriteResponseAsync(
                        Failure(
                            request.Id,
                            IpcErrorCodes.UnsupportedVersion,
                            $"This session speaks IPC protocol version {IpcProtocol.Version}."),
                        connection,
                        cancellationToken).ConfigureAwait(false);
                    break;
                }

                IpcResponse response = await DispatchAsync(request, cancellationToken)
                    .ConfigureAwait(false);
                await WriteResponseAsync(response, connection, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (IpcFrameTooLargeException)
        {
            await TryWriteAsync(
                Failure(
                    0,
                    IpcErrorCodes.FrameTooLarge,
                    $"The request line exceeds {IpcProtocol.MaxRequestBytes} bytes."),
                connection).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The server is stopping.
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The client disconnected.
        }
        catch (Exception exception)
        {
            _logger.Warning("An IPC connection failed unexpectedly.", exception);
        }
        finally
        {
            _connections.TryRemove(connectionId, out _);
            _handlers.TryRemove(connectionId, out _);
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<IpcResponse> DispatchAsync(
        IpcRequest request,
        CancellationToken cancellationToken)
    {
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        string command = (request.Command ?? string.Empty).Trim().ToLowerInvariant();
        try
        {
            return command switch
            {
                "hello" => Success(
                    request.Id,
                    await HelloAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcHelloResult),
                "ping" => Success(
                    request.Id,
                    new IpcPingResult(IpcProtocol.Version),
                    IpcJsonContext.Default.IpcPingResult),
                "status" => Success(
                    request.Id,
                    await _session.GetStatusAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcStatusResult),
                "game" => Success(
                    request.Id,
                    await _session.GetGameAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcGameResult),
                "frame" => await FrameAsync(request.Id, cancellationToken).ConfigureAwait(false),
                "fps" => await FpsAsync(request.Id, cancellationToken).ConfigureAwait(false),
                "paused" => await PausedAsync(request.Id, cancellationToken).ConfigureAwait(false),
                "start" => Success(
                    request.Id,
                    await _session.StartAsync(request.Disc, cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcActionResult),
                "stop" => Success(
                    request.Id,
                    await _session.StopAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcActionResult),
                "pause" => Success(
                    request.Id,
                    await _session.PauseAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcActionResult),
                "resume" => Success(
                    request.Id,
                    await _session.ResumeAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcActionResult),
                "save" => Success(
                    request.Id,
                    await _session.SaveAsync(ValidateSlot(request.Slot), cancellationToken)
                        .ConfigureAwait(false),
                    IpcJsonContext.Default.IpcSlotResult),
                "load" => Success(
                    request.Id,
                    await _session.LoadAsync(ValidateSlot(request.Slot), cancellationToken)
                        .ConfigureAwait(false),
                    IpcJsonContext.Default.IpcSlotResult),
                "screenshot" => Success(
                    request.Id,
                    await _session.ScreenshotAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcScreenshotResult),
                "cheats" => Success(
                    request.Id,
                    await _session.ListCheatsAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcCheatResultArray),
                "cheat" => Success(
                    request.Id,
                    await _session.SetCheatAsync(
                        RequireTarget(request.Target),
                        RequireEnabled(request.Enabled),
                        cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcCheatResult),
                "patches" => Success(
                    request.Id,
                    await _session.ListPatchesAsync(cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcPatchResultArray),
                "patch" => Success(
                    request.Id,
                    await _session.SetPatchAsync(
                        RequireTarget(request.Target),
                        RequireEnabled(request.Enabled),
                        cancellationToken).ConfigureAwait(false),
                    IpcJsonContext.Default.IpcPatchResult),
                _ => Failure(
                    request.Id,
                    IpcErrorCodes.UnknownCommand,
                    command.Length == 0
                        ? "The request has no command."
                        : $"The command '{command}' is not supported."),
            };
        }
        catch (IpcCommandException exception)
        {
            return Failure(request.Id, exception.Code, exception.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.Warning(string.Create(CultureInfo.InvariantCulture, $"The IPC command {command} failed."), exception);
            return Failure(
                request.Id,
                IpcErrorCodes.InternalError,
                "The command failed unexpectedly. See the 5DO log for details.");
        }
    }

    private async Task<IpcResponse> FrameAsync(long id, CancellationToken cancellationToken)
    {
        IpcStatusResult status = await _session.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return Success(
            id,
            new IpcFrameResult(status.Frame, status.PresentedFrames),
            IpcJsonContext.Default.IpcFrameResult);
    }

    private async Task<IpcResponse> FpsAsync(long id, CancellationToken cancellationToken)
    {
        IpcStatusResult status = await _session.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return Success(
            id,
            new IpcFpsResult(status.Fps, status.TargetFps, status.PresentedFps),
            IpcJsonContext.Default.IpcFpsResult);
    }

    private async Task<IpcResponse> PausedAsync(long id, CancellationToken cancellationToken)
    {
        IpcStatusResult status = await _session.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return Success(id, new IpcPausedResult(status.Paused), IpcJsonContext.Default.IpcPausedResult);
    }

    private async Task<IpcHelloResult> HelloAsync(CancellationToken cancellationToken)
    {
        IpcStatusResult status = await _session.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return new IpcHelloResult(
            IpcProtocol.ApplicationName,
            _version,
            IpcProtocol.Version,
            Endpoint.DisplayPath,
            status.Running,
            status.Game);
    }

    private static int? ValidateSlot(int? slot)
    {
        if (slot is < 0 or > 99)
        {
            throw new IpcCommandException(
                IpcErrorCodes.InvalidArgument,
                "The slot must be between 0 and 99.");
        }

        return slot;
    }

    private static string RequireTarget(string? target)
    {
        return string.IsNullOrWhiteSpace(target)
            ? throw new IpcCommandException(
                IpcErrorCodes.InvalidArgument,
                "The 'target' field is required for this command.")
            : target.Trim();
    }

    private static bool RequireEnabled(bool? enabled)
    {
        return enabled
            ?? throw new IpcCommandException(
                IpcErrorCodes.InvalidArgument,
                "The 'enabled' field is required for this command.");
    }

    private static IpcResponse Success<T>(long id, T result, JsonTypeInfo<T> typeInfo)
    {
        return new IpcResponse
        {
            Id = id,
            Ok = true,
            Protocol = IpcProtocol.Version,
            Result = JsonSerializer.SerializeToElement(result, typeInfo),
        };
    }

    private static IpcResponse Failure(long id, string code, string message)
    {
        return new IpcResponse
        {
            Id = id,
            Ok = false,
            Protocol = IpcProtocol.Version,
            Error = new IpcError(code, message),
        };
    }

    private static async ValueTask WriteResponseAsync(
        IpcResponse response,
        IpcConnection connection,
        CancellationToken cancellationToken)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(response, IpcJsonContext.Default.IpcResponse);
        await IpcFrameWriter.WriteAsync(connection.Stream, bytes, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask TryWriteAsync(IpcResponse response, IpcConnection connection)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await WriteResponseAsync(response, connection, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException
            or ObjectDisposedException
            or OperationCanceledException)
        {
            // The client is already gone.
        }
    }

    private static async Task IgnoreCancellationAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected while stopping.
        }
    }

    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "The product version is cosmetic; any failure falls back to a constant.")]
    private static string ResolveVersion()
    {
        try
        {
            var assembly = typeof(IpcControlServer).Assembly;
            var informational = assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
            if (informational.Length > 0
                && informational[0] is System.Reflection.AssemblyInformationalVersionAttribute attribute
                && !string.IsNullOrWhiteSpace(attribute.InformationalVersion))
            {
                var value = attribute.InformationalVersion;
                int separator = value.IndexOf('+', StringComparison.Ordinal);
                return separator > 0 ? value[..separator] : value;
            }

            return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }
        catch (Exception)
        {
            return "0.0.0";
        }
    }
}
