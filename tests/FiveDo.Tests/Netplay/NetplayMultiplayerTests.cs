using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host.Netplay;
using FiveDo.Input;
using FiveDo.Lobby.Protocol;
using FiveDo.Machine;
using FiveDo.Video;

namespace FiveDo.Tests.Netplay;

internal sealed class InMemoryHub
{
    private readonly ConcurrentDictionary<byte, InMemoryHubTransport> _members = new();

    public InMemoryHubTransport Add(byte slot)
    {
        var transport = new InMemoryHubTransport(this, slot);
        if (!_members.TryAdd(slot, transport))
        {
            throw new InvalidOperationException($"Slot {slot} is already in the hub.");
        }

        return transport;
    }

    public IReadOnlyList<byte> Slots(byte except)
    {
        return _members.Keys.Where(slot => slot != except).OrderBy(static slot => slot).ToArray();
    }

    public void Deliver(byte destination, byte source, ReadOnlySpan<byte> packet)
    {
        if (_members.TryGetValue(destination, out InMemoryHubTransport? target))
        {
            target.Enqueue(source, packet);
        }
    }
}

internal sealed class InMemoryHubTransport : IMultiPeerNetplayTransport
{
    private readonly InMemoryHub _hub;
    private readonly ConcurrentQueue<(byte Source, byte[] Packet)> _inbox = new();

    public InMemoryHubTransport(InMemoryHub hub, byte localSlot)
    {
        _hub = hub;
        LocalSlot = localSlot;
    }

    public byte LocalSlot { get; }

    public IReadOnlyList<byte> Peers => _hub.Slots(LocalSlot);

    public bool HasRemote => true;

    public void Enqueue(byte source, ReadOnlySpan<byte> packet)
    {
        _inbox.Enqueue((source, packet.ToArray()));
    }

    public void Send(ReadOnlySpan<byte> packet)
    {
        if (LocalSlot != 0)
        {
            SendTo(0, packet);
            return;
        }

        foreach (byte slot in Peers)
        {
            SendTo(slot, packet);
        }
    }

    public void SendTo(byte playerSlot, ReadOnlySpan<byte> packet)
    {
        _hub.Deliver(playerSlot, LocalSlot, packet);
    }

    public bool TryReceive(Span<byte> destination, out int length)
    {
        return TryReceiveFrom(destination, out length, out _);
    }

    public bool TryReceiveFrom(Span<byte> destination, out int length, out byte sourceSlot)
    {
        if (_inbox.TryDequeue(out (byte Source, byte[] Packet) entry))
        {
            entry.Packet.CopyTo(destination);
            length = entry.Packet.Length;
            sourceSlot = entry.Source;
            return true;
        }

        length = 0;
        sourceSlot = 0;
        return false;
    }

    public void Dispose()
    {
    }
}

public sealed class NetplayMultiplayerTests
{
    private const ulong ContentHash = 0x3333_4444_5555_6666;
    private const ulong SessionId = 0x5D0_0000_0000_0042;

    [Fact]
    public async Task Session_FourPlayersCompleteDeterministically()
    {
        const int frames = 120;
        var hub = new InMemoryHub();
        byte[] delays = [2, 3, 4, 2];
        LockstepSession[] sessions = new LockstepSession[4];
        for (byte slot = 0; slot < 4; slot++)
        {
            InMemoryHubTransport transport = hub.Add(slot);
            sessions[slot] = CreateSession(transport, slot, 4, delays, isSpectator: false);
            Assert.True(sessions[slot].StartNegotiated());
        }

        var applied = new ConcurrentQueue<(long Frame, uint Hash)>[4];
        var tasks = new Task<bool>[4];
        for (byte slot = 0; slot < 4; slot++)
        {
            byte local = slot;
            applied[slot] = new ConcurrentQueue<(long, uint)>();
            LockstepSession session = sessions[slot];
            tasks[slot] = RunOnDedicatedThread(() =>
                RunPeer(session, frames, applied[local]));
        }

        bool[] results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(45));
        for (var slot = 0; slot < 4; slot++)
        {
            Assert.True(results[slot], $"slot {slot}: {sessions[slot].FailureMessage}");
            Assert.Null(sessions[slot].Desync);
            Assert.Equal(NetplaySessionState.Completed, sessions[slot].State);
            Assert.Equal(frames, applied[slot].Count);
            Assert.Equal(applied[0].ToArray(), applied[slot].ToArray());
            sessions[slot].Dispose();
        }

        Assert.All(applied[0], item => Assert.NotEqual(0u, item.Hash));
    }

    [Fact]
    public async Task Session_ThreePlayersAndSpectatorObserveSameFrames()
    {
        const int frames = 120;
        var hub = new InMemoryHub();
        byte[] delays = [2, 3, 2];
        var sessions = new List<LockstepSession>();
        for (byte slot = 0; slot < 3; slot++)
        {
            InMemoryHubTransport transport = hub.Add(slot);
            LockstepSession session = CreateSession(transport, slot, 3, delays, isSpectator: false);
            Assert.True(session.StartNegotiated());
            sessions.Add(session);
        }

        byte spectatorSlot = LobbyProtocol.SpectatorSlot(0);
        InMemoryHubTransport spectatorTransport = hub.Add(spectatorSlot);
        LockstepSession spectator = CreateSession(
            spectatorTransport,
            spectatorSlot,
            3,
            delays,
            isSpectator: true);
        Assert.True(spectator.StartNegotiated());
        sessions.Add(spectator);

        var applied = new ConcurrentQueue<(long Frame, uint Hash)>[4];
        var tasks = new Task<bool>[4];
        for (var index = 0; index < 4; index++)
        {
            int local = index;
            applied[local] = new ConcurrentQueue<(long, uint)>();
            LockstepSession session = sessions[local];
            tasks[local] = RunOnDedicatedThread(() =>
            {
                var framesSeen = new ConcurrentQueue<(long, uint)>();
                bool ok = RunPeer(session, frames, framesSeen);
                applied[local] = framesSeen;
                return ok;
            });
        }

        bool[] results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(45));
        for (var index = 0; index < 4; index++)
        {
            Assert.True(results[index], $"peer {index}: {sessions[index].FailureMessage}");
            Assert.Null(sessions[index].Desync);
            Assert.Equal(NetplaySessionState.Completed, sessions[index].State);
            Assert.Equal(frames, applied[index].Count);
            Assert.Equal(applied[0].ToArray(), applied[index].ToArray());
        }

        Assert.True(spectator.IsSpectator);
        Assert.Equal(byte.MaxValue, spectator.LocalPlayerIndex);
        Assert.False(spectator.SendChat("spectators are read-only"));
        foreach (LockstepSession session in sessions)
        {
            session.Dispose();
        }
    }

    [Fact]
    public async Task MachinePeers_ThreePlayersAndSpectatorRunSameFrames()
    {
        const int frames = 30;
        var hub = new InMemoryHub();
        byte[] delays = [2, 2, 2];
        var hostMachine = NetplayTestMachines.CreateSyntheticMachine();
        var p2Machine = NetplayTestMachines.CreateSyntheticMachine();
        var p3Machine = NetplayTestMachines.CreateSyntheticMachine();
        var spectatorMachine = NetplayTestMachines.CreateSyntheticMachine();
        LockstepSession host = CreateSession(hub.Add(0), 0, 3, delays, false);
        LockstepSession p2 = CreateSession(hub.Add(1), 1, 3, delays, false);
        LockstepSession p3 = CreateSession(hub.Add(2), 2, 3, delays, false);
        LockstepSession spectator = CreateSession(
            hub.Add(LobbyProtocol.SpectatorSlot(0)),
            LobbyProtocol.SpectatorSlot(0),
            3,
            delays,
            true);
        Assert.True(host.StartNegotiated());
        Assert.True(p2.StartNegotiated());
        Assert.True(p3.StartNegotiated());
        Assert.True(spectator.StartNegotiated());
        using var hostPeer = new NetplayMachinePeer(hostMachine, host);
        using var p2Peer = new NetplayMachinePeer(p2Machine, p2);
        using var p3Peer = new NetplayMachinePeer(p3Machine, p3);
        using var spectatorPeer = new NetplayMachinePeer(spectatorMachine, spectator);

        var hashes = new ConcurrentQueue<uint>[4];
        for (var i = 0; i < 4; i++)
        {
            hashes[i] = new ConcurrentQueue<uint>();
        }

        Task<bool>[] tasks =
        [
            RunOnDedicatedThread(() => RunMachinePeer(hostPeer, frames, hashes[0])),
            RunOnDedicatedThread(() => RunMachinePeer(p2Peer, frames, hashes[1])),
            RunOnDedicatedThread(() => RunMachinePeer(p3Peer, frames, hashes[2])),
            RunOnDedicatedThread(() => RunMachinePeer(spectatorPeer, frames, hashes[3])),
        ];

        bool[] results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(45));
        Assert.All(results, static result => Assert.True(result));
        Assert.Equal(frames, hashes[0].Count);
        Assert.Equal(hashes[0].ToArray(), hashes[1].ToArray());
        Assert.Equal(hashes[0].ToArray(), hashes[2].ToArray());
        Assert.Equal(hashes[0].ToArray(), hashes[3].ToArray());
        host.Dispose();
        p2.Dispose();
        p3.Dispose();
        spectator.Dispose();
    }

    [Fact]
    public async Task MachinePeers_MultiPlayerResumesTransferredState()
    {
        const int firstSegment = 20;
        const int secondSegment = 20;
        byte[] delays = [2, 2, 2];
        FiveDoMachine hostMachine = NetplayTestMachines.CreateSyntheticMachine();
        FiveDoMachine p2Machine = NetplayTestMachines.CreateSyntheticMachine();
        FiveDoMachine p3Machine = NetplayTestMachines.CreateSyntheticMachine();
        FiveDoMachine spectatorMachine = NetplayTestMachines.CreateSyntheticMachine();
        var firstHub = new InMemoryHub();
        LockstepSession firstHost = CreateSession(firstHub.Add(0), 0, 3, delays, false);
        LockstepSession firstP2 = CreateSession(firstHub.Add(1), 1, 3, delays, false);
        LockstepSession firstP3 = CreateSession(firstHub.Add(2), 2, 3, delays, false);
        LockstepSession firstSpectator = CreateSession(
            firstHub.Add(LobbyProtocol.SpectatorSlot(0)),
            LobbyProtocol.SpectatorSlot(0),
            3,
            delays,
            true);
        using (var hostPeer = new NetplayMachinePeer(hostMachine, firstHost))
        using (var p2Peer = new NetplayMachinePeer(p2Machine, firstP2))
        using (var p3Peer = new NetplayMachinePeer(p3Machine, firstP3))
        using (var spectatorPeer = new NetplayMachinePeer(spectatorMachine, firstSpectator))
        {
            Assert.True(firstHost.StartNegotiated());
            Assert.True(firstP2.StartNegotiated());
            Assert.True(firstP3.StartNegotiated());
            Assert.True(firstSpectator.StartNegotiated());
            Task<bool>[] firstTasks =
            [
                RunOnDedicatedThread(() => RunMachineFrames(hostPeer, firstSegment)),
                RunOnDedicatedThread(() => RunMachineFrames(p2Peer, firstSegment)),
                RunOnDedicatedThread(() => RunMachineFrames(p3Peer, firstSegment)),
                RunOnDedicatedThread(() => RunMachineFrames(spectatorPeer, firstSegment)),
            ];
            bool[] firstResults = await Task.WhenAll(firstTasks).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.All(firstResults, static result => Assert.True(result));
        }

        firstHost.Dispose();
        firstP2.Dispose();
        firstP3.Dispose();
        firstSpectator.Dispose();
        Assert.Equal(firstSegment, hostMachine.FramesExecuted);
        NetplayStateMessage state = NetplayStateTransfer.Capture(hostMachine, null);
        Assert.True(NetplayStateTransfer.TryApply(p2Machine, state, null, out string? e2), e2);
        Assert.True(NetplayStateTransfer.TryApply(p3Machine, state, null, out string? e3), e3);
        Assert.True(NetplayStateTransfer.TryApply(spectatorMachine, state, null, out string? es), es);

        var resumedHub = new InMemoryHub();
        LockstepSession host = CreateSession(resumedHub.Add(0), 0, 3, delays, false, firstSegment);
        LockstepSession p2 = CreateSession(resumedHub.Add(1), 1, 3, delays, false, firstSegment);
        LockstepSession p3 = CreateSession(resumedHub.Add(2), 2, 3, delays, false, firstSegment);
        LockstepSession spectator = CreateSession(
            resumedHub.Add(LobbyProtocol.SpectatorSlot(0)),
            LobbyProtocol.SpectatorSlot(0),
            3,
            delays,
            true,
            firstSegment);
        Assert.True(host.StartNegotiated());
        Assert.True(p2.StartNegotiated());
        Assert.True(p3.StartNegotiated());
        Assert.True(spectator.StartNegotiated());
        using var resumedHostPeer = new NetplayMachinePeer(hostMachine, host);
        using var resumedP2Peer = new NetplayMachinePeer(p2Machine, p2);
        using var resumedP3Peer = new NetplayMachinePeer(p3Machine, p3);
        using var resumedSpectatorPeer = new NetplayMachinePeer(spectatorMachine, spectator);
        var hashes = new ConcurrentQueue<uint>[4];
        for (var i = 0; i < 4; i++)
        {
            hashes[i] = new ConcurrentQueue<uint>();
        }

        Task<bool>[] resumedTasks =
        [
            RunOnDedicatedThread(() => RunMachinePeer(resumedHostPeer, secondSegment, hashes[0])),
            RunOnDedicatedThread(() => RunMachinePeer(resumedP2Peer, secondSegment, hashes[1])),
            RunOnDedicatedThread(() => RunMachinePeer(resumedP3Peer, secondSegment, hashes[2])),
            RunOnDedicatedThread(() => RunMachinePeer(resumedSpectatorPeer, secondSegment, hashes[3])),
        ];
        bool[] resumed = await Task.WhenAll(resumedTasks).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.All(resumed, static result => Assert.True(result));
        Assert.Equal(firstSegment + secondSegment, hostMachine.FramesExecuted);
        Assert.Equal(secondSegment, hashes[0].Count);
        Assert.Equal(hashes[0].ToArray(), hashes[1].ToArray());
        Assert.Equal(hashes[0].ToArray(), hashes[2].ToArray());
        Assert.Equal(hashes[0].ToArray(), hashes[3].ToArray());
        host.Dispose();
        p2.Dispose();
        p3.Dispose();
        spectator.Dispose();
    }

    [Fact]
    public void PbusSource_AssignsFourControllers()
    {
        var source = new NetplayPbusSource();
        ControllerState[] controllers =
        [
            new ControllerState(ControllerButton.A),
            new ControllerState(ControllerButton.B),
            new ControllerState(ControllerButton.Left),
            new ControllerState(ControllerButton.Right),
        ];
        source.SetControllers(controllers);
        Span<byte> packet = stackalloc byte[32];
        int length = source.GetPbusData(packet);
        ControllerState[] decoded = PbusDecoder.Decode(packet[..length]);
        Assert.Equal(controllers, decoded[..4]);
        Assert.All(decoded[4..], static state => Assert.Equal(ControllerState.Empty, state));
    }

    [Fact]
    public void Options_ValidatePerPlayerDelaysAndPlayerBounds()
    {
        var valid = new NetplayOptions
        {
            Role = NetplayRole.Host,
            PlayerCount = 4,
            LocalSlot = 0,
            PlayerInputDelays = [2, 3, 4, 5],
        };
        valid.Validate();

        var badCount = valid with { PlayerCount = 5 };
        Assert.Throws<ArgumentOutOfRangeException>(badCount.Validate);

        var badDelayLength = valid with { PlayerInputDelays = [2, 3] };
        Assert.Throws<ArgumentException>(badDelayLength.Validate);

        var badSlot = new NetplayOptions
        {
            Role = NetplayRole.Join,
            PlayerCount = 4,
            LocalSlot = 4,
        };
        Assert.Throws<ArgumentOutOfRangeException>(badSlot.Validate);
    }

    private static LockstepSession CreateSession(
        InMemoryHubTransport transport,
        byte slot,
        int playerCount,
        byte[] delays,
        bool isSpectator,
        long firstFrame = 0)
    {
        bool host = slot == 0;
        return new LockstepSession(
            transport,
            new NetplayOptions
            {
                Role = host ? NetplayRole.Host : NetplayRole.Join,
                PlayerCount = (byte)playerCount,
                LocalSlot = isSpectator ? byte.MaxValue : slot,
                IsSpectator = isSpectator,
                PlayerInputDelays = delays,
                InputDelayFrames = delays[0],
                SessionId = SessionId,
                ContentHash = ContentHash,
                FirstFrame = firstFrame,
                StepTimeout = TimeSpan.FromSeconds(10),
            },
            frame => InputFor(slot, frame));
    }

    private static ControllerState InputFor(byte slot, long frame)
    {
        if (slot == byte.MaxValue)
        {
            return ControllerState.Empty;
        }

        ControllerButton button = (slot + ((frame / 17) % 3)) switch
        {
            0 => ControllerButton.A,
            1 => ControllerButton.B,
            2 => ControllerButton.Left,
            3 => ControllerButton.Right,
            _ => ControllerButton.P,
        };
        return new ControllerState(button);
    }

    private static uint HashFrame(LockstepSession session, long frame)
    {
        Span<byte> bytes = stackalloc byte[4 + (NetplayOptions.MaximumPlayerCount * 2)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, (int)frame);
        int offset = 4;
        for (byte player = 0; player < session.Options.PlayerCount; player++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[offset..], (ushort)session.GetAppliedInput(player).Buttons);
            offset += 2;
        }

        return FrameHasher.HashBytes(bytes[..offset]);
    }

    private static bool RunPeer(
        LockstepSession session,
        int frames,
        ConcurrentQueue<(long Frame, uint Hash)> hashes)
    {
        for (var i = 0; i < frames; i++)
        {
            if (!session.Step())
            {
                return session.State == NetplaySessionState.Completed;
            }

            var frame = session.Frame - 1;
            uint hash = HashFrame(session, frame);
            session.PublishHash(frame, hash, 0, 0);
            hashes.Enqueue((frame, hash));
        }

        session.Complete();
        return session.State == NetplaySessionState.Completed;
    }

    private static bool RunMachineFrames(NetplayMachinePeer peer, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            if (!peer.RunFrame().Advanced)
            {
                return false;
            }
        }

        return true;
    }

    private static bool RunMachinePeer(
        NetplayMachinePeer peer,
        int frames,
        ConcurrentQueue<uint> hashes)
    {
        for (var i = 0; i < frames; i++)
        {
            NetplayFrameResult result = peer.RunFrame();
            if (!result.Advanced)
            {
                return peer.Session.State == NetplaySessionState.Completed;
            }

            hashes.Enqueue(result.FrameHash);
        }

        peer.Session.Complete();
        return peer.Session.State == NetplaySessionState.Completed;
    }

    private static Task<T> RunOnDedicatedThread<T>(Func<T> work)
    {
        return Task.Factory.StartNew(
            work,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }
}
