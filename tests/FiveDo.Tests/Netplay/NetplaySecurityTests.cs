using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Cli;
using FiveDo.Host.Netplay;
using FiveDo.Input;
using FiveDo.Lobby.Protocol;
using FiveDo.Machine;

namespace FiveDo.Tests.Netplay;

internal sealed class SecurityTestTransport : INetplayTransport
{
    private readonly Lock _gate = new();
    private readonly Queue<byte[]> _inbox = new();
    private readonly List<byte[]> _sent = [];
    private Func<byte[], byte[]>? _mutateNext;

    public SecurityTestTransport? Peer { get; set; }

    public bool HasRemote => Peer is not null;

    public IReadOnlyList<byte[]> Sent
    {
        get
        {
            lock (_gate)
            {
                return [.. _sent];
            }
        }
    }

    public void MutateNext(Func<byte[], byte[]> mutation)
    {
        lock (_gate)
        {
            _mutateNext = mutation;
        }
    }

    public void DeliverRawToPeer(byte[] packet)
    {
        Peer!.Enqueue([.. packet]);
    }

    public void DeliverPlaintextToPeer(ReadOnlySpan<byte> packet)
    {
        Peer!.Enqueue(packet.ToArray());
    }

    public void Send(ReadOnlySpan<byte> packet)
    {
        byte[] copy = packet.ToArray();
        lock (_gate)
        {
            _sent.Add([.. copy]);
            if (_mutateNext is not null)
            {
                copy = _mutateNext(copy);
                _mutateNext = null;
            }
        }

        Peer?.Enqueue(copy);
    }

    public bool TryReceive(Span<byte> destination, out int length)
    {
        lock (_gate)
        {
            if (_inbox.Count == 0)
            {
                length = 0;
                return false;
            }

            byte[] packet = _inbox.Dequeue();
            packet.CopyTo(destination);
            length = packet.Length;
            return true;
        }
    }

    public void Dispose()
    {
    }

    private void Enqueue(byte[] packet)
    {
        lock (_gate)
        {
            _inbox.Enqueue(packet);
        }
    }
}

public sealed class NetplaySecurityTests
{
    private static readonly byte[] SharedSecret =
    [
        1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
        17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
    ];

    [Fact]
    public void LobbyApiClient_RefusesPlainHttpUnlessExplicitlyAllowed()
    {
        Assert.Throws<ArgumentException>(() => new LobbyApiClient(new Uri("http://127.0.0.1:8080")));
        using var allowed = new LobbyApiClient(
            new Uri("http://127.0.0.1:8080"),
            httpClient: null,
            allowInsecureLan: true);
        Assert.True(allowed.AllowInsecureLan);
        Assert.Equal("http://127.0.0.1:8080/", allowed.BaseUri.ToString());
    }

    [Fact]
    public void LobbyTlsPolicy_SignalUriRequiresWssByDefault()
    {
        RoomConnectionInfo room = CreateRoom();
        Uri https = new("https://lobby.example.com");
        Uri signal = LobbyTlsPolicy.CreateSignalUri(https, room, allowInsecureLan: false);
        Assert.Equal("wss", signal.Scheme);
        Assert.Equal("/v1/signal", signal.AbsolutePath);
        Assert.DoesNotContain("token", signal.Query, StringComparison.OrdinalIgnoreCase);

        Uri http = new("http://127.0.0.1:8080");
        Assert.Throws<ArgumentException>(() => LobbyTlsPolicy.CreateSignalUri(
            http,
            room,
            allowInsecureLan: false));
        Uri insecure = LobbyTlsPolicy.CreateSignalUri(http, room, allowInsecureLan: true);
        Assert.Equal("ws", insecure.Scheme);
    }

    [Fact]
    public async Task ControlChannel_RefusesEncryptionPolicyMismatch()
    {
        using var listener = new NetplayControlListener(0, IPAddress.Loopback);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<NetplayControlChannel> accept = listener.AcceptAsync(
            cancellation.Token,
            new NetplayChannelOptions { Mode = NetplaySecurityMode.Encrypted });
        Task<NetplayControlChannel> connect = NetplayControlChannel.ConnectAsync(
            "127.0.0.1",
            listener.LocalEndPoint.Port,
            cancellation.Token,
            new NetplayChannelOptions { Mode = NetplaySecurityMode.LanDebugPlaintext });

        await Assert.ThrowsAsync<InvalidDataException>(() => accept);
        await Assert.ThrowsAsync<InvalidDataException>(() => connect);
    }

    [Fact]
    public async Task ControlChannel_RefusesWrongPreSharedKeyAndAcceptsMatchingKey()
    {
        using var listener = new NetplayControlListener(0, IPAddress.Loopback);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        byte[] otherKey = [.. SharedSecret];
        otherKey[0] ^= 0xFF;
        Task<NetplayControlChannel> acceptFail = listener.AcceptAsync(
            cancellation.Token,
            new NetplayChannelOptions { PreSharedKey = SharedSecret });
        Task<NetplayControlChannel> connectFail = NetplayControlChannel.ConnectAsync(
            "127.0.0.1",
            listener.LocalEndPoint.Port,
            cancellation.Token,
            new NetplayChannelOptions { PreSharedKey = otherKey });
        await Assert.ThrowsAsync<InvalidDataException>(() => acceptFail);
        await Assert.ThrowsAsync<InvalidDataException>(() => connectFail);

        Task<NetplayControlChannel> accept = listener.AcceptAsync(
            cancellation.Token,
            new NetplayChannelOptions { PreSharedKey = SharedSecret });
        using NetplayControlChannel client = await NetplayControlChannel.ConnectAsync(
            "127.0.0.1",
            listener.LocalEndPoint.Port,
            cancellation.Token,
            new NetplayChannelOptions { PreSharedKey = SharedSecret });
        using NetplayControlChannel server = await accept;
        await client.SendAsync(new byte[] { 1, 2, 3 }, cancellation.Token);
        byte[]? received = await server.ReceiveAsync(cancellation.Token);
        Assert.Equal(new byte[] { 1, 2, 3 }, received);
        await server.SendAsync(new byte[] { 9, 8 }, cancellation.Token);
        Assert.Equal(new byte[] { 9, 8 }, await client.ReceiveAsync(cancellation.Token));
    }

    [Fact]
    public async Task ControlChannel_RoundTripsEncryptedPayload()
    {
        using var listener = new NetplayControlListener(0, IPAddress.Loopback);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<NetplayControlChannel> accept = listener.AcceptAsync(cancellation.Token);
        using NetplayControlChannel client = await NetplayControlChannel.ConnectAsync(
            "127.0.0.1",
            listener.LocalEndPoint.Port,
            cancellation.Token);
        using NetplayControlChannel server = await accept;
        await client.SendAsync(new byte[] { 1 }, cancellation.Token);
        byte[]? received = await server.ReceiveAsync(cancellation.Token);
        Assert.Equal(new byte[] { 1 }, received);
    }

    [Fact]
    public async Task EncryptedTransport_RoundTripsAndRejectsTamperReplayAndPlaintext()
    {
        (EncryptedNetplayTransport host, EncryptedNetplayTransport join, SecurityTestTransport hostInner, SecurityTestTransport joinInner) = CreateEncryptedPair();
        using (host)
        using (join)
        {
            byte[] hostPayload = [10, 20, 30, 40, 50];
            byte[] joinPayload = [60, 70, 80, 90];
            host.Send(hostPayload);
            join.Send(joinPayload);
            var hostReceived = new List<byte[]>();
            var joinReceived = new List<byte[]>();
            Pump(host, join, hostReceived, joinReceived, expectedHost: 1, expectedJoin: 1);
            Assert.Single(joinReceived);
            Assert.Equal(hostPayload, joinReceived[0]);
            Assert.Single(hostReceived);
            Assert.Equal(joinPayload, hostReceived[0]);

            byte[] firstWire = hostInner.Sent[^1];
            Assert.False(firstWire.AsSpan().SequenceEqual(hostPayload));
            Assert.Equal(-1, firstWire.AsSpan().IndexOf(hostPayload));

            hostInner.MutateNext(static packet =>
            {
                packet[^1] ^= 0xFF;
                return packet;
            });
            host.Send([1, 1, 1, 1]);
            Assert.False(join.TryReceive(new byte[256], out _));

            host.Send([2, 2, 2, 2]);
            Assert.True(join.TryReceive(new byte[256], out int length));
            Assert.Equal(4, length);
            byte[] lastWire = hostInner.Sent[^1];
            hostInner.DeliverRawToPeer(lastWire);
            Assert.False(join.TryReceive(new byte[256], out _));

            joinInner.DeliverPlaintextToPeer([0x35, 0x44, 0x4E, 0x50, 1, 3, 0, 0]);
            Assert.False(host.TryReceive(new byte[256], out _));
        }
    }

    [Fact]
    public void EncryptedTransport_RefusesWrongPreSharedKey()
    {
        var hostInner = new SecurityTestTransport();
        var joinInner = new SecurityTestTransport();
        hostInner.Peer = joinInner;
        joinInner.Peer = hostInner;
        byte[] wrong = [.. SharedSecret];
        wrong[0] ^= 0xAA;
        using var host = new EncryptedNetplayTransport(
            hostInner,
            CreateContext(0, 1, SharedSecret));
        using var join = new EncryptedNetplayTransport(
            joinInner,
            CreateContext(1, 0, wrong));
        host.Send([1, 2, 3]);
        join.Send([4, 5, 6]);
        var hostReceived = new List<byte[]>();
        var joinReceived = new List<byte[]>();
        Pump(host, join, hostReceived, joinReceived, expectedHost: 0, expectedJoin: 0, iterations: 200);
        Assert.Empty(hostReceived);
        Assert.Empty(joinReceived);
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToDisposedClosure",
        Justification = "The peer objects are disposed after both tasks finish.")]
    public async Task EncryptedDirectUdpSession_CompletesWithMatchingHashes()
    {
        const int frames = 60;
        using var hostUdp = new UdpNetplayTransport(0, remote: null, bindAddress: IPAddress.Loopback);
        using var joinUdp = new UdpNetplayTransport(
            0,
            new IPEndPoint(IPAddress.Loopback, hostUdp.LocalEndPoint.Port),
            IPAddress.Loopback);
        using var hostTransport = new EncryptedNetplayTransport(
            hostUdp,
            CreateContext(0, 1, preSharedKey: null, sessionId: 99, contentHash: 1234));
        using var joinTransport = new EncryptedNetplayTransport(
            joinUdp,
            CreateContext(1, 0, preSharedKey: null, sessionId: 99, contentHash: 1234));
        FiveDoMachine hostMachine = NetplayTestMachines.CreateSyntheticMachine();
        FiveDoMachine joinMachine = NetplayTestMachines.CreateSyntheticMachine();
        using var hostSession = new LockstepSession(
            hostTransport,
            CreateDirectOptions(NetplayRole.Host),
            frame => new ControllerState((frame / 10) % 2 == 0 ? ControllerButton.A : ControllerButton.None));
        using var joinSession = new LockstepSession(
            joinTransport,
            CreateDirectOptions(NetplayRole.Join),
            frame => new ControllerState((frame / 15) % 2 == 0 ? ControllerButton.B : ControllerButton.None));
        using var hostPeer = new NetplayMachinePeer(hostMachine, hostSession);
        using var joinPeer = new NetplayMachinePeer(joinMachine, joinSession);
        Assert.True(hostSession.StartNegotiated());
        Assert.True(joinSession.StartNegotiated());

        uint[] hostHashes = new uint[frames];
        uint[] joinHashes = new uint[frames];
        Task<bool> hostTask = Task.Factory.StartNew(
            () => RunMachine(hostPeer, frames, hostHashes),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        Task<bool> joinTask = Task.Factory.StartNew(
            () => RunMachine(joinPeer, frames, joinHashes),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        bool[] results = await Task.WhenAll(hostTask, joinTask).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(results[0], hostSession.FailureMessage);
        Assert.True(results[1], joinSession.FailureMessage);
        Assert.Equal(NetplaySessionState.Completed, hostSession.State);
        Assert.Equal(NetplaySessionState.Completed, joinSession.State);
        Assert.Equal(hostHashes, joinHashes);
        Assert.Null(hostSession.Desync);
        Assert.Null(joinSession.Desync);
    }

    [Fact]
    public void EncryptedUdpHost_IgnoresMalformedFirstDatagram()
    {
        using var hostUdp = new UdpNetplayTransport(0, remote: null, bindAddress: IPAddress.Loopback);
        using var host = new EncryptedNetplayTransport(
            hostUdp,
            CreateContext(0, 1, preSharedKey: null, sessionId: 99, contentHash: 1234));
        using (var stray = new System.Net.Sockets.Socket(
                   System.Net.Sockets.AddressFamily.InterNetwork,
                   System.Net.Sockets.SocketType.Dgram,
                   System.Net.Sockets.ProtocolType.Udp))
        {
            stray.SendTo(
                [1, 2, 3, 4, 5, 6, 7, 8],
                new IPEndPoint(IPAddress.Loopback, hostUdp.LocalEndPoint.Port));
        }

        var buffer = new byte[1024];
        Assert.False(host.TryReceive(buffer, out _));
        Assert.False(hostUdp.HasRemote);

        using var joinUdp = new UdpNetplayTransport(
            0,
            new IPEndPoint(IPAddress.Loopback, hostUdp.LocalEndPoint.Port),
            IPAddress.Loopback);
        using var join = new EncryptedNetplayTransport(
            joinUdp,
            CreateContext(1, 0, preSharedKey: null, sessionId: 99, contentHash: 1234));
        join.Send([9, 8, 7]);

        var received = new List<byte[]>();
        for (var attempt = 0; attempt < 100 && received.Count == 0; attempt++)
        {
            if (host.TryReceive(buffer, out int length))
            {
                received.Add(buffer.AsSpan(0, length).ToArray());
            }

            _ = join.TryReceive(buffer, out _);
            Thread.Sleep(1);
        }

        Assert.Single(received);
        Assert.Equal([9, 8, 7], received[0]);
        Assert.Equal(joinUdp.LocalEndPoint, hostUdp.RemoteEndPoint);
    }

    [Fact]
    public void NetKey_Requires64HexadecimalDigits()
    {
        byte[] key = NetplayCommand.ParseNetKey(new string('a', 64));
        Assert.Equal(32, key.Length);
        Assert.All(key, static value => Assert.Equal(0xaa, value));

        Assert.Throws<ArgumentException>(() => NetplayCommand.ParseNetKey("abcd"));
        Assert.Throws<ArgumentException>(() => NetplayCommand.ParseNetKey(new string('z', 64)));
    }

    [Fact]
    public void EncryptedTransport_RejectsInvalidLocalAndRemoteSlots()
    {
        using var inner = new SecurityTestTransport();
        Assert.Throws<ArgumentException>(() => new EncryptedNetplayTransport(
            inner,
            CreateContext(0, 1, null) with { IsSpectator = true }));
        Assert.Throws<ArgumentException>(() => new EncryptedNetplayTransport(
            inner,
            CreateContext(2, 0, null) with { PlayerCount = 4, IsSpectator = true }));
        Assert.Throws<ArgumentException>(() => new EncryptedNetplayTransport(
            inner,
            CreateContext(0, 0, null)));
    }

    [Fact]
    public void SecurityContext_PreservesLobbySecretBytes()
    {
        byte[] secret = [.. SharedSecret];
        var context = CreateContext(0, 1, secret);
        using var peer = new SecurityTestTransport();
        using var inner = new SecurityTestTransport { Peer = peer };
        peer.Peer = inner;
        using var transport = new EncryptedNetplayTransport(inner, context);
        secret[0] = 0;
        Assert.Equal((byte)1, SharedSecret[0]);
        Assert.Equal(SharedSecret, transport.Context.PreSharedKey);
    }

    private static (
        EncryptedNetplayTransport Host,
        EncryptedNetplayTransport Join,
        SecurityTestTransport HostInner,
        SecurityTestTransport JoinInner) CreateEncryptedPair()
    {
        var hostInner = new SecurityTestTransport();
        var joinInner = new SecurityTestTransport();
        hostInner.Peer = joinInner;
        joinInner.Peer = hostInner;
        return (
            new EncryptedNetplayTransport(hostInner, CreateContext(0, 1, SharedSecret)),
            new EncryptedNetplayTransport(joinInner, CreateContext(1, 0, SharedSecret)),
            hostInner,
            joinInner);
    }

    private static NetplaySecurityContext CreateContext(
        byte localSlot,
        byte defaultRemote,
        byte[]? preSharedKey,
        ulong sessionId = 55,
        ulong contentHash = 66)
    {
        return new NetplaySecurityContext
        {
            Mode = NetplaySecurityMode.Encrypted,
            LocalSlot = localSlot,
            DefaultRemoteSlot = defaultRemote,
            PlayerCount = 2,
            PreSharedKey = preSharedKey,
            SessionId = sessionId,
            ContentHash = contentHash,
        };
    }

    private static NetplayOptions CreateDirectOptions(NetplayRole role)
    {
        return new NetplayOptions
        {
            Role = role,
            InputDelayFrames = 2,
            SessionId = 99,
            ContentHash = 1234,
            FirstFrame = 0,
            StepTimeout = TimeSpan.FromSeconds(10),
        };
    }

    private static bool RunMachine(NetplayMachinePeer peer, int frames, uint[] hashes)
    {
        for (var i = 0; i < frames; i++)
        {
            NetplayFrameResult result = peer.RunFrame();
            if (!result.Advanced)
            {
                return peer.Session.State == NetplaySessionState.Completed;
            }

            hashes[i] = result.FrameHash;
        }

        peer.Session.Complete();
        return peer.Session.State == NetplaySessionState.Completed;
    }

    private static void Pump(
        EncryptedNetplayTransport host,
        EncryptedNetplayTransport join,
        List<byte[]> hostReceived,
        List<byte[]> joinReceived,
        int expectedHost,
        int expectedJoin,
        int iterations = 300)
    {
        var buffer = new byte[1024];
        for (var i = 0; i < iterations; i++)
        {
            while (hostReceived.Count < expectedHost && host.TryReceive(buffer, out int hostLength))
            {
                hostReceived.Add(buffer.AsSpan(0, hostLength).ToArray());
            }

            while (joinReceived.Count < expectedJoin && join.TryReceive(buffer, out int joinLength))
            {
                joinReceived.Add(buffer.AsSpan(0, joinLength).ToArray());
            }

            if (hostReceived.Count >= expectedHost && joinReceived.Count >= expectedJoin)
            {
                return;
            }

            Thread.Sleep(1);
        }
    }

    private static RoomConnectionInfo CreateRoom()
    {
        return new RoomConnectionInfo
        {
            UdpRoomId = "0123456789abcdef",
            JoinCode = "ABC123",
            Emulator = LobbyProtocol.Emulator5Do,
            ProtocolVersion = LobbyProtocol.Version,
            ContentId = "disc",
            MaxPlayers = 2,
            Signal = new LobbyEndpoint("lobby.example.com", 443),
            SignalPath = LobbyProtocol.SignalPath,
            ControlRelay = new LobbyEndpoint("relay.example.com", 40000),
            UdpRendezvous = new LobbyEndpoint("relay.example.com", 5700),
            UdpRelay = new LobbyEndpoint("relay.example.com", 41000),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30),
        };
    }
}
