using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host.Ipc;

namespace FiveDo.Tests.Ipc;

public sealed class IpcControlSocketTests
{
    private const string Token = "test-token-0123456789abcdefghijklmnopqrstuvwxyz";

    [Fact]
    public void Endpoint_UsesLocalTransportOnly()
    {
        using var directory = new TempDirectory();

        IpcEndpoint endpoint = IpcEndpoint.Resolve(directory.Path);

        Assert.False(endpoint.IsNetworkTransport);
        Assert.Contains("control", endpoint.Name, StringComparison.Ordinal);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(IpcTransportKind.NamedPipe, endpoint.Transport);
            Assert.StartsWith(@"\\.\pipe\5do-control-", endpoint.DisplayPath, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(IpcTransportKind.UnixDomainSocket, endpoint.Transport);
            Assert.Equal(endpoint.Name, endpoint.DisplayPath);
            Assert.True(
                Encoding.UTF8.GetByteCount(endpoint.Name) <= IpcEndpoint.MaxSocketPathBytes,
                $"Socket path is too long: {endpoint.Name}");
        }
    }

    [Fact]
    public void ResolveSocketPath_UsesDedicatedTempDirectoryForLongDataDirectories()
    {
        using var directory = new TempDirectory();
        string longData = Path.Combine(directory.Path, new string('a', 128));
        string scope = IpcEndpoint.ComputeScope(longData);

        string socketPath = IpcEndpoint.ResolveSocketPath(longData, scope);

        if (socketPath.StartsWith(Path.GetTempPath(), StringComparison.Ordinal))
        {
            string? socketDirectory = Path.GetDirectoryName(socketPath);
            Assert.NotNull(socketDirectory);
            Assert.False(string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                Path.TrimEndingDirectorySeparator(socketDirectory),
                StringComparison.Ordinal));
            Assert.Equal("5do-" + scope, Path.GetFileName(socketDirectory));
        }

        Assert.True(Encoding.UTF8.GetByteCount(socketPath) <= IpcEndpoint.MaxSocketPathBytes);
    }

    [Fact]
    public void Server_WrapsUnixBindFailureAsEndpointUnavailable()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TempDirectory();
        IpcEndpoint endpoint = IpcEndpoint.Resolve(directory.Path);
        Directory.CreateDirectory(endpoint.Name);

        Assert.Throws<IpcEndpointUnavailableException>(
            () => new IpcControlServer(new FakeSession(), endpoint, Token));
    }

    [Fact]
    public void Endpoint_IsScopedByDataDirectory()
    {
        using var first = new TempDirectory();
        using var second = new TempDirectory();

        IpcEndpoint firstEndpoint = IpcEndpoint.Resolve(first.Path);
        IpcEndpoint secondEndpoint = IpcEndpoint.Resolve(second.Path);

        Assert.NotEqual(firstEndpoint.Name, secondEndpoint.Name, StringComparer.Ordinal);
    }

    [Fact]
    public void Endpoint_NormalizesTrailingSeparatorAndCase()
    {
        using var directory = new TempDirectory();
        IpcEndpoint plain = IpcEndpoint.Resolve(directory.Path);
        IpcEndpoint trailing = IpcEndpoint.Resolve(directory.Path + Path.DirectorySeparatorChar);

        Assert.Equal(plain.Name, trailing.Name, StringComparer.Ordinal);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(plain.Name, IpcEndpoint.Resolve(directory.Path.ToUpperInvariant()).Name, StringComparer.Ordinal);
            Assert.Equal(plain.Name, IpcEndpoint.Resolve(directory.Path.ToLowerInvariant()).Name, StringComparer.Ordinal);
        }
    }

    [Fact]
    public void TokenStore_CreatesStableOwnerOnlyToken()
    {
        using var directory = new TempDirectory();

        string token = IpcTokenStore.EnsureToken(directory.Path);
        string again = IpcTokenStore.EnsureToken(directory.Path);
        string rotated = IpcTokenStore.RotateToken(directory.Path);

        Assert.Equal(43, token.Length);
        Assert.Equal(token, again, StringComparer.Ordinal);
        Assert.NotEqual(token, rotated, StringComparer.Ordinal);
        Assert.Equal(
            rotated,
            IpcTokenStore.TryReadToken(directory.Path),
            StringComparer.Ordinal);
        Assert.True(IpcTokenStore.Matches(rotated, rotated));
        Assert.False(IpcTokenStore.Matches(rotated, token));
        Assert.False(IpcTokenStore.Matches(rotated, null));

        string path = IpcTokenStore.GetTokenPath(directory.Path);
        Assert.True(File.Exists(path));
        if (!OperatingSystem.IsWindows())
        {
            UnixFileMode mode = File.GetUnixFileMode(path);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
        }

        IpcTokenStore.Delete(directory.Path);
        Assert.Null(IpcTokenStore.TryReadToken(directory.Path));
    }

    [Fact]
    public async Task Server_RestrictsUnixSocketToTheOwner()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(server.Endpoint, Token, cts.Token);
        Assert.True(File.Exists(server.Endpoint.Name));

        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite,
            File.GetUnixFileMode(server.Endpoint.Name));
        string? socketDirectory = Path.GetDirectoryName(server.Endpoint.Name);
        Assert.NotNull(socketDirectory);
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(socketDirectory));
    }

    [Fact]
    public async Task Server_RejectsUnauthenticatedRequest()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        using Stream stream = await ConnectRawAsync(server.Endpoint, cts.Token);
        var reader = new StreamReader(stream, Encoding.UTF8);
        await WriteLineAsync(stream, "{\"id\":1,\"command\":\"status\"}", cts.Token);

        IpcResponse response = await ReadResponseAsync(reader, cts.Token);

        Assert.False(response.Ok);
        Assert.Equal(1, response.Id);
        Assert.Equal(IpcErrorCodes.Unauthorized, response.Error?.Code);
    }

    [Fact]
    public async Task Server_ClosesAfterRepeatedAuthenticationFailures()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        using Stream stream = await ConnectRawAsync(server.Endpoint, cts.Token);
        var reader = new StreamReader(stream, Encoding.UTF8);
        for (var attempt = 1; attempt <= IpcProtocol.MaxAuthenticationFailures; attempt++)
        {
            await WriteLineAsync(
                stream,
                $"{{\"id\":{attempt},\"token\":\"wrong-{attempt}\",\"command\":\"status\"}}",
                cts.Token);
            IpcResponse response = await ReadResponseAsync(reader, cts.Token);
            Assert.Equal(IpcErrorCodes.Unauthorized, response.Error?.Code);
        }

        Assert.Null(await ReadLineAsync(reader, cts.Token));
    }

    [Fact]
    public async Task Server_RejectsWrongTokenOnClient()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(
            server.Endpoint,
            "the-wrong-token",
            cts.Token);

        IpcResponse response = await SendAsync(client, "status", cts.Token);

        Assert.False(response.Ok);
        Assert.Equal(IpcErrorCodes.Unauthorized, response.Error?.Code);
    }

    [Fact]
    public async Task Server_AnswersStatusAndLifecycleCommands()
    {
        using var directory = new TempDirectory();
        var session = new FakeSession
        {
            Status = new IpcStatusResult(
                Running: true,
                Paused: false,
                Faulted: false,
                Game: "Crash 'n Burn",
                Disc: @"C:\games\cnb.iso",
                Frame: 1234,
                PresentedFrames: 1200,
                Fps: 59.94,
                TargetFps: 60.0,
                PresentedFps: 59.5,
                Speed: 2,
                SaveSlot: 3,
                SaveSlotCount: 10),
        };
        await using IpcControlServer server = StartServer(directory.Path, session);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(server.Endpoint, Token, cts.Token);

        IpcResponse hello = await SendAsync(client, "hello", cts.Token);
        IpcResponse status = await SendAsync(client, "status", cts.Token);
        IpcResponse frame = await SendAsync(client, "frame", cts.Token);
        IpcResponse fps = await SendAsync(client, "fps", cts.Token);
        IpcResponse paused = await SendAsync(client, "paused", cts.Token);
        IpcResponse game = await SendAsync(client, "game", cts.Token);
        IpcResponse ping = await SendAsync(client, "ping", cts.Token);

        Assert.True(hello.Ok);
        IpcHelloResult? helloResult = Deserialize(hello.Result, IpcJsonContext.Default.IpcHelloResult);
        Assert.NotNull(helloResult);
        Assert.Equal(IpcProtocol.Version, helloResult.Protocol);
        Assert.Equal("5DO", helloResult.Application);
        Assert.Equal("Crash 'n Burn", helloResult.Game);

        IpcStatusResult? statusResult = Deserialize(
            status.Result,
            IpcJsonContext.Default.IpcStatusResult);
        Assert.NotNull(statusResult);
        Assert.True(statusResult.Running);
        Assert.Equal(1234, statusResult.Frame);
        Assert.Equal(3, statusResult.SaveSlot);

        IpcFrameResult? frameResult = Deserialize(frame.Result, IpcJsonContext.Default.IpcFrameResult);
        Assert.Equal(1200, frameResult?.PresentedFrames);

        IpcFpsResult? fpsResult = Deserialize(fps.Result, IpcJsonContext.Default.IpcFpsResult);
        Assert.Equal(60.0, fpsResult?.TargetFps);

        IpcPausedResult? pausedResult = Deserialize(
            paused.Result,
            IpcJsonContext.Default.IpcPausedResult);
        Assert.False(pausedResult?.Paused);

        IpcGameResult? gameResult = Deserialize(game.Result, IpcJsonContext.Default.IpcGameResult);
        Assert.Equal("cnb", gameResult?.GameId);

        IpcPingResult? pingResult = Deserialize(ping.Result, IpcJsonContext.Default.IpcPingResult);
        Assert.Equal(IpcProtocol.Version, pingResult?.Protocol);
    }

    [Fact]
    public async Task Server_DispatchesControlCommandsToSession()
    {
        using var directory = new TempDirectory();
        var session = new FakeSession();
        await using IpcControlServer server = StartServer(directory.Path, session);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(server.Endpoint, Token, cts.Token);

        await SendAsync(client, "pause", cts.Token);
        await SendAsync(client, "resume", cts.Token);
        await SendAsync(client, "stop", cts.Token);
        await SendAsync(client, "save", cts.Token, slot: 4);
        await SendAsync(client, "load", cts.Token);
        await SendAsync(client, "screenshot", cts.Token);
        IpcResponse cheats = await SendAsync(client, "cheats", cts.Token);
        await SendAsync(client, "cheat", cts.Token, target: "Infinite Cash", enabled: true);
        IpcResponse patches = await SendAsync(client, "patches", cts.Token);
        await SendAsync(client, "patch", cts.Token, target: "Widescreen", enabled: false);
        await SendAsync(client, "start", cts.Token, disc: "/games/cnb.iso");

        string[] expected =
        [
            "pause",
            "resume",
            "stop",
            "save:4",
            "load:current",
            "screenshot",
            "cheats",
            "cheat:Infinite Cash:true",
            "patches",
            "patch:Widescreen:false",
            "start:/games/cnb.iso",
        ];
        Assert.Equal(expected, session.Calls, StringComparer.Ordinal);

        IpcCheatResult[]? cheatList = Deserialize(cheats.Result, IpcJsonContext.Default.IpcCheatResultArray);
        Assert.NotNull(cheatList);
        Assert.Single(cheatList);
        Assert.Equal("Infinite Cash", cheatList[0].Name);

        IpcPatchResult[]? patchList = Deserialize(patches.Result, IpcJsonContext.Default.IpcPatchResultArray);
        Assert.NotNull(patchList);
        Assert.Single(patchList);
        Assert.Equal("Widescreen", patchList[0].Name);
    }

    [Fact]
    public async Task Server_ReturnsTypedErrorsFromSession()
    {
        using var directory = new TempDirectory();
        var session = new FakeSession
        {
            SaveError = new IpcCommandException(
                IpcErrorCodes.SlotUnavailable,
                "Slot 7 is empty."),
            PatchError = new IpcCommandException(
                IpcErrorCodes.Unsupported,
                "Runtime patches are not available."),
        };
        await using IpcControlServer server = StartServer(directory.Path, session);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(server.Endpoint, Token, cts.Token);

        IpcResponse save = await SendAsync(client, "save", cts.Token, slot: 7);
        IpcResponse patch = await SendAsync(
            client,
            "patch",
            cts.Token,
            target: "Widescreen",
            enabled: true);

        Assert.False(save.Ok);
        Assert.Equal(IpcErrorCodes.SlotUnavailable, save.Error?.Code);
        Assert.Equal("Slot 7 is empty.", save.Error?.Message);
        Assert.False(patch.Ok);
        Assert.Equal(IpcErrorCodes.Unsupported, patch.Error?.Code);
    }

    [Fact]
    public async Task Server_RejectsMalformedCommands()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(server.Endpoint, Token, cts.Token);

        IpcResponse unknown = await SendAsync(client, "frobnicate", cts.Token);
        IpcResponse negativeSlot = await SendAsync(client, "save", cts.Token, slot: -1);
        IpcResponse missingTarget = await SendAsync(client, "cheat", cts.Token, enabled: true);
        IpcResponse missingEnabled = await SendAsync(
            client,
            "patch",
            cts.Token,
            target: "Widescreen");

        Assert.Equal(IpcErrorCodes.UnknownCommand, unknown.Error?.Code);
        Assert.Equal(IpcErrorCodes.InvalidArgument, negativeSlot.Error?.Code);
        Assert.Equal(IpcErrorCodes.InvalidArgument, missingTarget.Error?.Code);
        Assert.Equal(IpcErrorCodes.InvalidArgument, missingEnabled.Error?.Code);
    }

    [Fact]
    public async Task Server_RejectsInvalidJsonAndUnsupportedProtocol()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        using (Stream stream = await ConnectRawAsync(server.Endpoint, cts.Token))
        {
            var reader = new StreamReader(stream, Encoding.UTF8);
            await WriteLineAsync(stream, "{ this is not json", cts.Token);
            IpcResponse response = await ReadResponseAsync(reader, cts.Token);
            Assert.Equal(IpcErrorCodes.InvalidJson, response.Error?.Code);
        }

        using (Stream stream = await ConnectRawAsync(server.Endpoint, cts.Token))
        {
            var reader = new StreamReader(stream, Encoding.UTF8);
            await WriteLineAsync(
                stream,
                $"{{\"id\":5,\"token\":\"{Token}\",\"protocol\":99,\"command\":\"status\"}}",
                cts.Token);
            IpcResponse response = await ReadResponseAsync(reader, cts.Token);
            Assert.Equal(5, response.Id);
            Assert.Equal(IpcErrorCodes.UnsupportedVersion, response.Error?.Code);
        }
    }

    [Fact]
    public async Task Server_AcceptsLargeResponsesAboveRequestLimit()
    {
        using var directory = new TempDirectory();
        var session = new FakeSession
        {
            Cheats = Enumerable.Range(0, 1500)
                .Select(index => new IpcCheatResult(
                    $"Cheat {index}",
                    $"Cheat {index}",
                    new string('x', 64),
                    index % 2 == 0))
                .ToArray(),
        };
        await using IpcControlServer server = StartServer(directory.Path, session);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(server.Endpoint, Token, cts.Token);

        IpcResponse response = await SendAsync(client, "cheats", cts.Token);

        Assert.True(response.Ok);
        IpcCheatResult[]? cheats = Deserialize(response.Result, IpcJsonContext.Default.IpcCheatResultArray);
        Assert.NotNull(cheats);
        Assert.Equal(1500, cheats.Length);
    }

    [Fact]
    public async Task Server_RejectsOversizedRequestLine()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        using Stream stream = await ConnectRawAsync(server.Endpoint, cts.Token);
        var reader = new StreamReader(stream, Encoding.UTF8);
        string oversized = new string('a', IpcProtocol.MaxRequestBytes + 1024);
        Task write = WriteLineAsync(stream, oversized, cts.Token);

        IpcResponse response = await ReadResponseAsync(reader, cts.Token);
        Assert.Equal(IpcErrorCodes.FrameTooLarge, response.Error?.Code);

        try
        {
            await write;
        }
        catch (IOException)
        {
            // The server closed the connection while the client was still writing.
        }
    }

    [Fact]
    public async Task Server_FramesLinesAcrossPartialWrites()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        using Stream stream = await ConnectRawAsync(server.Endpoint, cts.Token);
        var reader = new StreamReader(stream, Encoding.UTF8);
        byte[] request = Encoding.UTF8.GetBytes(
            $"{{\"id\":11,\"token\":\"{Token}\",\"command\":\"ping\"}}\r\n");
        for (var index = 0; index < request.Length; index++)
        {
            await stream.WriteAsync(request.AsMemory(index, 1), cts.Token);
            await stream.FlushAsync(cts.Token);
        }

        IpcResponse response = await ReadResponseAsync(reader, cts.Token);
        Assert.True(response.Ok);
        Assert.Equal(11, response.Id);
    }

    [Fact]
    public async Task Server_HandlesConcurrentClients()
    {
        using var directory = new TempDirectory();
        await using IpcControlServer server = StartServer(directory.Path, new FakeSession());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        Task[] clients = new Task[4];
        IpcEndpoint endpoint = server.Endpoint;
        CancellationToken cancellationToken = cts.Token;
        for (var index = 0; index < clients.Length; index++)
        {
            clients[index] = Task.Run(
                () => RunClientAsync(endpoint, Token, cancellationToken),
                cancellationToken);
        }

        await Task.WhenAll(clients).WaitAsync(TimeSpan.FromSeconds(30), cts.Token);
    }

    [Fact]
    public async Task Server_ReleasesEndpointWhenDisposed()
    {
        using var directory = new TempDirectory();
        IpcEndpoint endpoint = IpcEndpoint.Resolve(directory.Path);
        var session = new FakeSession();

        var first = new IpcControlServer(session, endpoint, Token);
        first.Start();
        await first.DisposeAsync().AsTask();

        await using var second = new IpcControlServer(session, endpoint, Token);
        second.Start();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using IpcControlClient client = await ConnectClientAsync(endpoint, Token, cts.Token);
        IpcResponse response = await SendAsync(client, "ping", cts.Token);
        Assert.True(response.Ok);
    }

    private static IpcControlServer StartServer(string dataDirectory, IIpcSessionControl session)
    {
        var server = new IpcControlServer(
            session,
            IpcEndpoint.Resolve(dataDirectory),
            Token,
            version: "1.23.0");
        server.Start();
        return server;
    }

    private static async Task RunClientAsync(
        IpcEndpoint endpoint,
        string token,
        CancellationToken cancellationToken)
    {
        IpcControlClient client = await ConnectClientAsync(endpoint, token, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            for (var request = 0; request < 5; request++)
            {
                IpcResponse response = await SendAsync(client, "ping", cancellationToken)
                    .ConfigureAwait(false);
                Assert.True(response.Ok);
            }
        }
        finally
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static Task<IpcControlClient> ConnectClientAsync(
        IpcEndpoint endpoint,
        string token,
        CancellationToken cancellationToken)
    {
        return IpcControlClient.ConnectAsync(endpoint, token, cancellationToken).AsTask();
    }

    private static Task<IpcResponse> SendAsync(
        IpcControlClient client,
        string command,
        CancellationToken cancellationToken,
        int? slot = null,
        string? target = null,
        bool? enabled = null,
        string? disc = null)
    {
        return client.SendAsync(
            command,
            slot,
            target,
            enabled,
            disc,
            timeout: null,
            cancellationToken).AsTask();
    }

    private static async Task<Stream> ConnectRawAsync(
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
            await pipe.ConnectAsync(cancellationToken).ConfigureAwait(false);
            return pipe;
        }

        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.Name), cancellationToken)
            .ConfigureAwait(false);
        return new NetworkStream(socket, ownsSocket: true);
    }

    private static async Task WriteLineAsync(Stream stream, string line, CancellationToken cancellationToken)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        return reader.ReadLineAsync(cancellationToken).AsTask();
    }

    private static async Task<IpcResponse> ReadResponseAsync(
        StreamReader reader,
        CancellationToken cancellationToken)
    {
        string? line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        Assert.NotNull(line);
        IpcResponse? response = JsonSerializer.Deserialize(line, IpcJsonContext.Default.IpcResponse);
        Assert.NotNull(response);
        return response;
    }

    private static T? Deserialize<T>(JsonElement? element, JsonTypeInfo<T> typeInfo)
    {
        Assert.NotNull(element);
        return element.Value.Deserialize(typeInfo);
    }

    private sealed class FakeSession : IIpcSessionControl
    {
        public IpcStatusResult Status { get; set; } = new(
            Running: false,
            Paused: false,
            Faulted: false,
            Game: null,
            Disc: null,
            Frame: 0,
            PresentedFrames: 0,
            Fps: 0,
            TargetFps: 0,
            PresentedFps: 0,
            Speed: 1,
            SaveSlot: 0,
            SaveSlotCount: 10);

        public List<string> Calls { get; } = [];

        public IpcCommandException? SaveError { get; set; }

        public IpcCheatResult[]? Cheats { get; set; }

        public IpcCommandException? PatchError { get; set; }

        public ValueTask<IpcStatusResult> GetStatusAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(Status);
        }

        public ValueTask<IpcGameResult> GetGameAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(new IpcGameResult(
                Status.Game,
                Status.Disc,
                "cnb",
                "NTSC",
                Status.Running,
                Status.Paused,
                Status.Frame));
        }

        public ValueTask<IpcActionResult> StartAsync(string? discPath, CancellationToken cancellationToken)
        {
            Calls.Add("start:" + (discPath ?? "<current>"));
            return ValueTask.FromResult(new IpcActionResult(Running: true, Paused: false));
        }

        public ValueTask<IpcActionResult> StopAsync(CancellationToken cancellationToken)
        {
            Calls.Add("stop");
            return ValueTask.FromResult(new IpcActionResult(Running: false, Paused: false));
        }

        public ValueTask<IpcActionResult> PauseAsync(CancellationToken cancellationToken)
        {
            Calls.Add("pause");
            return ValueTask.FromResult(new IpcActionResult(Running: false, Paused: true));
        }

        public ValueTask<IpcActionResult> ResumeAsync(CancellationToken cancellationToken)
        {
            Calls.Add("resume");
            return ValueTask.FromResult(new IpcActionResult(Running: true, Paused: false));
        }

        public ValueTask<IpcSlotResult> SaveAsync(int? slot, CancellationToken cancellationToken)
        {
            Calls.Add(
                "save:" + (slot?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "current"));
            if (SaveError is not null)
            {
                throw SaveError;
            }

            return ValueTask.FromResult(new IpcSlotResult(slot ?? 0, "/saves/slot.tdos", 100));
        }

        public ValueTask<IpcSlotResult> LoadAsync(int? slot, CancellationToken cancellationToken)
        {
            Calls.Add(
                "load:" + (slot?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "current"));
            return ValueTask.FromResult(new IpcSlotResult(slot ?? 0, "/saves/slot.tdos", 100));
        }

        public ValueTask<IpcScreenshotResult> ScreenshotAsync(CancellationToken cancellationToken)
        {
            Calls.Add("screenshot");
            return ValueTask.FromResult(new IpcScreenshotResult("/shots/shot.png", 320, 240));
        }

        public ValueTask<IpcCheatResult[]> ListCheatsAsync(CancellationToken cancellationToken)
        {
            Calls.Add("cheats");
            return ValueTask.FromResult(
                Cheats ?? [new IpcCheatResult("Infinite Cash", "Infinite Cash", "Test", true)]);
        }

        public ValueTask<IpcCheatResult> SetCheatAsync(
            string id,
            bool enabled,
            CancellationToken cancellationToken)
        {
            Calls.Add($"cheat:{id}:{(enabled ? "true" : "false")}");
            return ValueTask.FromResult(new IpcCheatResult(id, id, "Test", enabled));
        }

        public ValueTask<IpcPatchResult[]> ListPatchesAsync(CancellationToken cancellationToken)
        {
            Calls.Add("patches");
            return ValueTask.FromResult<IpcPatchResult[]>(
                [new IpcPatchResult("Widescreen", "Widescreen", "Test", "Video", false)]);
        }

        public ValueTask<IpcPatchResult> SetPatchAsync(
            string id,
            bool enabled,
            CancellationToken cancellationToken)
        {
            Calls.Add($"patch:{id}:{(enabled ? "true" : "false")}");
            if (PatchError is not null)
            {
                throw PatchError;
            }

            return ValueTask.FromResult(new IpcPatchResult(id, id, "Test", "Video", enabled));
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-ipc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // A background handler may still hold a socket file for a moment.
            }
        }
    }
}
