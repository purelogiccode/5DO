using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using FiveDo.Input;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Host.Netplay;

/// <summary>
/// Options shared by both peers of a lockstep session.
/// </summary>
public sealed record NetplayOptions
{
    /// <summary>The largest input lead accepted by the wire protocol.</summary>
    public const byte MaximumInputDelayFrames = 120;

    /// <summary>The maximum number of players supported by a session.</summary>
    public const byte MaximumPlayerCount = 4;

    /// <summary>Gets the local role. The host owns player 1; a joining peer owns its assigned slot.</summary>
    public NetplayRole Role { get; init; }

    /// <summary>Gets the number of emulated frames local input is sampled ahead for peers without a per-player override.</summary>
    /// <remarks>Zero still works on loopback; LAN and internet sessions should use 2-6.</remarks>
    public byte InputDelayFrames { get; init; } = 2;

    /// <summary>Gets the connected player count, 2 through 4.</summary>
    public byte PlayerCount { get; init; } = 2;

    /// <summary>
    /// Gets the zero-based local player slot. Leave at <see cref="byte.MaxValue"/> to use
    /// slot 0 for the host and slot 1 for a join.
    /// </summary>
    public byte LocalSlot { get; init; } = byte.MaxValue;

    /// <summary>Gets whether the local peer is a read-only spectator.</summary>
    public bool IsSpectator { get; init; }

    /// <summary>Gets optional per-player input delays indexed by player slot.</summary>
    public byte[] PlayerInputDelays { get; init; } = [];

    /// <summary>Gets the session identifier. The host generates one when this is zero.</summary>
    public ulong SessionId { get; init; }

    /// <summary>Gets the BIOS/disc/tuning fingerprint both peers must share.</summary>
    public ulong ContentHash { get; init; }

    /// <summary>Gets the first emulated frame in the session.</summary>
    public long FirstFrame { get; init; }

    /// <summary>
    /// Gets whether cumulative audio hashes are part of desync detection. Frame hashes
    /// are always compared. Desktop sessions disable audio comparison when the live
    /// audio sink cannot guarantee a frame-aligned sample baseline.
    /// </summary>
    public bool CompareAudioHashes { get; init; } = true;

    /// <summary>Gets how long a peer waits for a required datagram before giving up.</summary>
    public TimeSpan StepTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Validates the option ranges.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value is out of range.</exception>
    /// <exception cref="ArgumentException">Thrown when the delay profile is malformed.</exception>
    [SuppressMessage(
        "Meziantou.Analyzer",
        "MA0015",
        Justification = "Validates record properties, which are not method parameters.")]
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(FirstFrame);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(InputDelayFrames, MaximumInputDelayFrames);
        ArgumentOutOfRangeException.ThrowIfLessThan(PlayerCount, (byte)2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(PlayerCount, MaximumPlayerCount);
        if (PlayerInputDelays is { Length: > 0 })
        {
            if (PlayerInputDelays.Length != PlayerCount)
            {
                throw new ArgumentException("PlayerInputDelays must have one entry per player.", nameof(PlayerInputDelays));
            }

            foreach (byte delay in PlayerInputDelays)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThan(delay, MaximumInputDelayFrames);
            }
        }

        byte slot = ResolveLocalSlot();
        if (!IsSpectator && slot >= PlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(LocalSlot), "The local slot is outside the player count.");
        }

        if (!IsSpectator && Role == NetplayRole.Host && slot != 0)
        {
            throw new ArgumentException("The hosting peer must own slot 0.", nameof(LocalSlot));
        }

        if (!IsSpectator && Role == NetplayRole.Join && slot == 0)
        {
            throw new ArgumentException("The joining peer cannot own the host slot.", nameof(LocalSlot));
        }

        if (StepTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(StepTimeout), "The step timeout must be positive.");
        }
    }

    /// <summary>Gets the resolved local slot, or <see cref="byte.MaxValue"/> for a spectator.</summary>
    /// <returns>The local slot.</returns>
    public byte ResolveLocalSlot()
    {
        if (IsSpectator)
        {
            return byte.MaxValue;
        }

        if (LocalSlot != byte.MaxValue)
        {
            return LocalSlot;
        }

        return Role == NetplayRole.Host ? (byte)0 : (byte)1;
    }

    /// <summary>Gets the configured input delay for a player slot.</summary>
    /// <param name="playerSlot">Zero-based player slot.</param>
    /// <returns>The delay in emulated frames.</returns>
    public byte GetInputDelay(byte playerSlot)
    {
        if (PlayerInputDelays is { Length: > 0 })
        {
            return playerSlot < PlayerInputDelays.Length
                ? PlayerInputDelays[playerSlot]
                : InputDelayFrames;
        }

        return InputDelayFrames;
    }

    /// <summary>Gets the largest input delay across all players.</summary>
    /// <returns>The maximum delay in emulated frames.</returns>
    public byte GetMaximumInputDelay()
    {
        byte maximum = InputDelayFrames;
        if (PlayerInputDelays is { Length: > 0 })
        {
            foreach (byte delay in PlayerInputDelays)
            {
                maximum = Math.Max(maximum, delay);
            }
        }

        return maximum;
    }
}

/// <summary>
/// The lifecycle state of a lockstep session.
/// </summary>
public enum NetplaySessionState
{
    /// <summary>The session has been constructed but not started.</summary>
    Created = 0,

    /// <summary>The peers are exchanging the opening handshake.</summary>
    Handshaking = 1,

    /// <summary>The peers are exchanging inputs and hashes.</summary>
    Running = 2,

    /// <summary>The requested frame count completed normally.</summary>
    Completed = 3,

    /// <summary>The frame or audio hashes diverged.</summary>
    Desynchronized = 4,

    /// <summary>A required datagram did not arrive before the deadline.</summary>
    TimedOut = 5,

    /// <summary>The handshake or a packet was invalid, or the local peer stopped.</summary>
    Failed = 6,
}

/// <summary>
/// Details of the first frame or audio divergence detected by a session.
/// </summary>
/// <param name="Frame">Frame where the hashes differ.</param>
/// <param name="LocalFrameHash">Local frame hash.</param>
/// <param name="RemoteFrameHash">Remote frame hash.</param>
/// <param name="LocalAudioHash">Local cumulative audio hash.</param>
/// <param name="RemoteAudioHash">Remote cumulative audio hash.</param>
/// <param name="LocalAudioSamples">Local cumulative sample count.</param>
/// <param name="RemoteAudioSamples">Remote cumulative sample count.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct NetplayDesync(
    long Frame,
    uint LocalFrameHash,
    uint RemoteFrameHash,
    uint LocalAudioHash,
    uint RemoteAudioHash,
    long LocalAudioSamples,
    long RemoteAudioSamples);

/// <summary>
/// One peer of a delay-based lockstep session. The two-player path sends local input
/// directly to the single remote peer. Three/four-player sessions use a host star: joins
/// send their own input to the host, the host relays every player's input to all leaves,
/// and a read-only spectator consumes the same stream while sending no input.
/// </summary>
/// <remarks>
/// <para>
/// Each player samples local input ahead by that player's negotiated delay. Every input
/// packet carries the newest eight samples, so short loss heals without retransmission;
/// an explicit request asks the host for the missing frame history. The host compares
/// every joining player's hash against its authoritative frame and audio hashes, while
/// joins and spectators compare against the host.
/// </para>
/// <para>
/// A session is not thread-safe. Each peer must be driven from one thread.
/// </para>
/// </remarks>
public sealed class LockstepSession : IDisposable
{
    /// <summary>
    /// How long a peer keeps waiting for the final input after the remote announces a normal
    /// completion. The completing peer stays in <see cref="Complete"/> for the same window,
    /// so it can answer the resend request that recovers a lost last-frame packet.
    /// </summary>
    private static readonly TimeSpan CompletionGrace = TimeSpan.FromSeconds(2);

    /// <summary>The maximum number of received chat lines kept for the caller.</summary>
    private const int MaximumQueuedChatMessages = 64;

    private readonly INetplayTransport _transport;
    private readonly NetplayOptions _options;
    private readonly Func<long, ControllerState> _localInput;
    private readonly byte _localSlot;
    private readonly bool _spectator;
    private readonly bool _multiPeerMode;
    private readonly byte _maximumInputDelay;
    private readonly Dictionary<long, ControllerButton>[] _playerInputs;
    private readonly ControllerState[] _lastAppliedInputs;
    private readonly Dictionary<long, NetplayHash>[] _remoteHashesBySlot;
    private readonly Dictionary<long, NetplayHash> _localHashes = [];
    private readonly Dictionary<byte, uint> _lastRemoteChatSequences = [];
    private readonly HashSet<byte> _completedPeers = [];
    private readonly ConcurrentQueue<string> _outgoingChat = new();
    private readonly ConcurrentQueue<string> _incomingChat = new();
    private readonly byte[] _pendingChatPacket = new byte[NetplayCodec.MaxPacketSize];
    private int _pendingChatLength;
    private int _pendingChatSends;
    private uint _nextChatSequence;
    private readonly byte[] _lastInputPacket = new byte[NetplayCodec.MaxPacketSize];
    private int _lastInputPacketLength;
    private readonly byte[] _receiveBuffer = new byte[NetplayCodec.MaxPacketSize];
    private readonly byte[] _sendBuffer = new byte[NetplayCodec.MaxPacketSize];
    private readonly NetplayInputEntry[] _sendHistory = new NetplayInputEntry[NetplayCodec.InputRedundancy];
    private readonly NetplayInputEntry[] _receiveHistory = new NetplayInputEntry[NetplayCodec.InputRedundancy];
    private readonly Stopwatch _handshakeClock = new();
    private readonly Stopwatch _waitClock = new();
    private readonly Stopwatch _resendClock = new();
    private readonly Stopwatch _completionClock = new();
    private bool _lastInputPacketValid;
    private bool _localCompleted;
    private bool _remoteCompleted;
    private bool _stopRequested;
    private NetplayByeReason _stopReason = NetplayByeReason.PeerStopped;
    private long _nextLocalFrame;
    private long _lastHandshakeSend;
    private NetplayHello? _pendingHandshake;
    private NetplayHello? _pendingAcknowledgement;
    private bool _disposed;

    /// <summary>Initializes a new lockstep session.</summary>
    /// <param name="transport">Datagram transport for this peer.</param>
    /// <param name="options">Session options. Both peers must use matching values.</param>
    /// <param name="localInput">
    /// Samples the local controller state for a frame number. The session asks for a
    /// future frame ahead of the applied one according to the local player's delay.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public LockstepSession(
        INetplayTransport transport,
        NetplayOptions options,
        Func<long, ControllerState> localInput)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(localInput);
        options.Validate();
        if (options.PlayerCount > 2 && transport is not IMultiPeerNetplayTransport)
        {
            throw new ArgumentException(
                "Multi-player sessions require a transport that reports source slots.",
                nameof(transport));
        }

        _transport = transport;
        _options = options;
        _localInput = localInput;
        _localSlot = options.ResolveLocalSlot();
        _spectator = options.IsSpectator;
        // The host-star routing and source-slot validation are also required for two-player
        // rooms with spectators (and for any transport that addresses more than one peer).
        _multiPeerMode = options.PlayerCount > 2
            || _spectator
            || transport is IMultiPeerNetplayTransport;
        _maximumInputDelay = options.GetMaximumInputDelay();
        _nextLocalFrame = options.FirstFrame;
        _lastHandshakeSend = -1000;
        _playerInputs = new Dictionary<long, ControllerButton>[options.PlayerCount];
        _remoteHashesBySlot = new Dictionary<long, NetplayHash>[options.PlayerCount];
        _lastAppliedInputs = new ControllerState[options.PlayerCount];
        for (var i = 0; i < options.PlayerCount; i++)
        {
            _playerInputs[i] = [];
            _remoteHashesBySlot[i] = [];
        }

        SessionId = options.SessionId;
        if (options.Role == NetplayRole.Host && SessionId == 0)
        {
            Span<byte> bytes = stackalloc byte[8];
            RandomNumberGenerator.Fill(bytes);
            SessionId = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        }
    }

    /// <summary>Gets the session identifier. The join learns it from the acknowledgement.</summary>
    public ulong SessionId { get; private set; }

    /// <summary>Gets the local player index. The host is player 1; the join is player 2.</summary>
    public byte LocalPlayerIndex => _localSlot;

    /// <summary>Gets the resolved local player slot, or <see cref="byte.MaxValue"/> for a spectator.</summary>
    public byte LocalSlot => _localSlot;

    /// <summary>Gets whether the local peer is a read-only spectator.</summary>
    public bool IsSpectator => _spectator;

    /// <summary>Gets the current session state.</summary>
    public NetplaySessionState State { get; private set; }

    /// <summary>Gets the next frame the caller will execute.</summary>
    public long Frame { get; private set; }

    /// <summary>Gets the local input applied to the frame returned by the last successful step.</summary>
    public ControllerState LocalInput { get; private set; }

    /// <summary>Gets the first remote input applied to the frame returned by the last successful step.</summary>
    public ControllerState RemoteInput { get; private set; }

    /// <summary>Gets the first detected divergence, when the session desynchronized.</summary>
    public NetplayDesync? Desync { get; private set; }

    /// <summary>Gets the failure or timeout explanation, when the session did not complete.</summary>
    public string? FailureMessage { get; private set; }

    /// <summary>Gets the negotiated session options.</summary>
    public NetplayOptions Options => _options;

    /// <summary>Gets the session counters.</summary>
    public NetplayMetrics Metrics { get; } = new();

    /// <summary>Gets the number of frames executed since the last successful start.</summary>
    public long FramesExecuted => Frame - _options.FirstFrame;

    /// <summary>Gets the input applied to the last executed frame for a player slot.</summary>
    /// <param name="playerSlot">Zero-based player slot.</param>
    /// <returns>The controller state.</returns>
    public ControllerState GetAppliedInput(byte playerSlot)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(playerSlot, _options.PlayerCount);
        return _lastAppliedInputs[playerSlot];
    }

    /// <summary>Runs the opening handshake and primes the delayed input queue.</summary>
    /// <remarks>The direct datagram handshake supports the two-player path only.</remarks>
    /// <returns><see langword="true"/> when both peers are running.</returns>
    public bool Start()
    {
        ThrowIfDisposed();
        if (State != NetplaySessionState.Created)
        {
            throw new InvalidOperationException("The session has already been started.");
        }

        if (_options.PlayerCount != 2 || _spectator)
        {
            State = NetplaySessionState.Failed;
            FailureMessage = "Multi-player and spectator sessions require the reliable control handshake.";
            return false;
        }

        State = NetplaySessionState.Handshaking;
        _handshakeClock.Restart();
        var started = _options.Role == NetplayRole.Host ? StartHost() : StartJoin();
        if (!started)
        {
            return false;
        }

        _handshakeClock.Stop();
        return BeginRunning();
    }

    /// <summary>Starts a session whose handshake and state sync completed on the control channel.</summary>
    /// <remarks>
    /// The caller must already have validated the content hash and loaded the transferred
    /// machine state. Use <see cref="Start"/> for the standalone UDP handshake.
    /// </remarks>
    /// <returns><see langword="true"/> when the input queue was primed.</returns>
    public bool StartNegotiated()
    {
        ThrowIfDisposed();
        if (State != NetplaySessionState.Created)
        {
            throw new InvalidOperationException("The session has already been started.");
        }

        State = NetplaySessionState.Running;
        return BeginRunning();
    }

    /// <summary>Requests a thread-safe stop from another thread.</summary>
    /// <remarks>
    /// The session thread observes the request, sends a close packet, and returns from
    /// <see cref="Step"/>. This method does not touch the transport or session buffers.
    /// </remarks>
    /// <param name="reason">Close reason.</param>
    public void RequestStop(NetplayByeReason reason = NetplayByeReason.PeerStopped)
    {
        _stopReason = reason;
        Volatile.Write(ref _stopRequested, true);
    }

    private bool BeginRunning()
    {
        State = NetplaySessionState.Running;
        Frame = _options.FirstFrame;
        if (!_spectator)
        {
            byte localDelay = _options.GetInputDelay(_localSlot);
            while (_nextLocalFrame < _options.FirstFrame + localDelay)
            {
                _playerInputs[_localSlot][_nextLocalFrame] = _localInput(_nextLocalFrame).Buttons;
                _nextLocalFrame++;
            }
        }

        SendInputPacket();
        PumpChat();
        _resendClock.Restart();
        return true;
    }

    /// <summary>Advances one frame after collecting all players' input.</summary>
    /// <remarks>
    /// The caller runs the machine immediately after a <see langword="true"/> result,
    /// then calls <see cref="PublishHash"/> with that frame's hashes.
    /// </remarks>
    /// <returns><see langword="true"/> when the frame can be executed.</returns>
    public bool Step()
    {
        ThrowIfDisposed();
        if (Volatile.Read(ref _stopRequested))
        {
            Fail(NetplaySessionState.Failed, _stopReason, "The local peer requested a stop.");
            return false;
        }

        Pump();
        if (State == NetplaySessionState.Completed && !HasAllInputs(Frame))
        {
            // The remote's completion bye can arrive before its held final input packet is
            // drained. Give the transport the completion grace to deliver it so the local
            // peer does not stop one frame short.
            var completionWait = Stopwatch.StartNew();
            while (!HasAllInputs(Frame)
                && completionWait.Elapsed < CompletionGrace)
            {
                Pump();
                if (!HasAllInputs(Frame))
                {
                    Thread.Sleep(1);
                }
            }

            if (!HasAllInputs(Frame))
            {
                return false;
            }
        }

        if (State != NetplaySessionState.Running && State != NetplaySessionState.Completed)
        {
            return false;
        }

        var frame = Frame;
        if (!_spectator)
        {
            byte localDelay = _options.GetInputDelay(_localSlot);
            while (_nextLocalFrame <= frame + localDelay)
            {
                _playerInputs[_localSlot][_nextLocalFrame] = _localInput(_nextLocalFrame).Buttons;
                _nextLocalFrame++;
            }
        }

        SendInputPacket();
        PumpChat();
        _waitClock.Restart();
        _resendClock.Restart();
        var spin = new SpinWait();
        while (!HasAllInputs(frame))
        {
            Pump();
            if (HasAllInputs(frame))
            {
                break;
            }

            if (Volatile.Read(ref _stopRequested))
            {
                RecordWait();
                Fail(NetplaySessionState.Failed, _stopReason, "The local peer requested a stop.");
                return false;
            }

            if (State != NetplaySessionState.Running)
            {
                RecordWait();
                return false;
            }

            if (_remoteCompleted && _completionClock.Elapsed > CompletionGrace)
            {
                RecordWait();
                State = NetplaySessionState.Completed;
                return false;
            }

            if (_waitClock.Elapsed > _options.StepTimeout)
            {
                RecordWait();
                Fail(NetplaySessionState.TimedOut, NetplayByeReason.Timeout, $"Timed out waiting for frame {frame} input.");
                return false;
            }

            if (_resendClock.ElapsedMilliseconds >= 50)
            {
                if (ResendInputPacket())
                {
                    Metrics.RecordResend();
                }

                SendInputRequest(frame);
                _resendClock.Restart();
            }

            spin.SpinOnce();
        }

        RecordWait();
        for (var player = 0; player < _options.PlayerCount; player++)
        {
            _lastAppliedInputs[player] = new ControllerState(_playerInputs[player][frame]);
        }

        LocalInput = _spectator ? ControllerState.Empty : _lastAppliedInputs[_localSlot];
        RemoteInput = _lastAppliedInputs[FirstRemotePlayer()];
        Frame = frame + 1;
        Prune(frame);
        if (_remoteCompleted && !_localCompleted)
        {
            _localCompleted = true;
            if (!_spectator)
            {
                SendBye(NetplayByeReason.Normal);
            }

            State = NetplaySessionState.Completed;
        }

        return true;
    }

    /// <summary>Publishes the hashes produced by the frame that was just executed.</summary>
    /// <param name="frame">Executed frame number.</param>
    /// <param name="frameHash">Deterministic frame hash.</param>
    /// <param name="audioHash">Cumulative PCM hash.</param>
    /// <param name="audioSamples">Cumulative stereo sample count.</param>
    public void PublishHash(long frame, uint frameHash, uint audioHash, long audioSamples)
    {
        ThrowIfDisposed();
        if (State != NetplaySessionState.Running)
        {
            return;
        }

        var hash = new NetplayHash(frame, frameHash, audioHash, audioSamples);
        _localHashes[frame] = hash;
        if (!_spectator)
        {
            var length = NetplayCodec.WriteHash(_sendBuffer, hash);
            BroadcastOrSend(_sendBuffer.AsSpan(0, length));
        }

        for (var slot = 0; slot < _options.PlayerCount; slot++)
        {
            if (slot == _localSlot)
            {
                continue;
            }

            if (_remoteHashesBySlot[slot].TryGetValue(frame, out NetplayHash remote))
            {
                CompareHashes(hash, remote);
            }
        }
    }

    /// <summary>Closes a running session normally.</summary>
    /// <remarks>
    /// The peer may still be one frame behind and waiting for the final input packet. A
    /// normal completion therefore keeps this peer pumping resend requests for the grace
    /// window before it stops. Spectators do not send a close packet.
    /// </remarks>
    public void Complete()
    {
        if (State != NetplaySessionState.Running)
        {
            return;
        }

        _localCompleted = true;
        if (!_spectator)
        {
            SendBye(NetplayByeReason.Normal);
        }

        if (_remoteCompleted)
        {
            State = NetplaySessionState.Completed;
            return;
        }

        var grace = Stopwatch.StartNew();
        while (State == NetplaySessionState.Running && grace.Elapsed < CompletionGrace)
        {
            Pump();
            if (State != NetplaySessionState.Running)
            {
                break;
            }

            Thread.Sleep(1);
        }

        if (State == NetplaySessionState.Running)
        {
            State = NetplaySessionState.Completed;
        }
    }

    /// <summary>Queues an in-session chat line for the other peers.</summary>
    /// <param name="text">Chat text. Control characters are removed.</param>
    /// <returns><see langword="true"/> when printable text was queued.</returns>
    public bool SendChat(string text)
    {
        ThrowIfDisposed();
        string? normalized = NetplayChatText.Normalize(text);
        if (normalized is null
            || _spectator
            || State is not (NetplaySessionState.Running or NetplaySessionState.Handshaking)
            || _outgoingChat.Count >= MaximumQueuedChatMessages)
        {
            return false;
        }

        _outgoingChat.Enqueue(normalized);
        return true;
    }

    /// <summary>Removes one chat line received from another peer.</summary>
    /// <param name="text">Chat text, or <see langword="null"/> when the queue is empty.</param>
    /// <returns><see langword="true"/> when a line was available.</returns>
    public bool TryDequeueChat([NotNullWhen(true)] out string? text)
    {
        return _incomingChat.TryDequeue(out text);
    }

    /// <summary>Stops the session and notifies the peers.</summary>
    /// <param name="reason">Close reason.</param>
    public void Stop(NetplayByeReason reason)
    {
        if (State is NetplaySessionState.Running or NetplaySessionState.Handshaking)
        {
            SendBye(reason);
            State = NetplaySessionState.Failed;
            FailureMessage ??= $"The local peer stopped the session ({reason}).";
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (State is NetplaySessionState.Running or NetplaySessionState.Handshaking)
        {
            SendBye(NetplayByeReason.PeerStopped);
            State = NetplaySessionState.Failed;
        }

        _disposed = true;
        _transport.Dispose();
    }

    private bool StartHost()
    {
        while (State == NetplaySessionState.Handshaking
            && _handshakeClock.Elapsed <= _options.StepTimeout)
        {
            Pump();
            if (_pendingHandshake is { } hello)
            {
                _pendingHandshake = null;
                if (hello.Role != NetplayRole.Join
                    || hello.PlayerCount != _options.PlayerCount
                    || hello.InputDelay != _options.InputDelayFrames
                    || hello.FirstFrame != _options.FirstFrame
                    || hello.ContentHash != _options.ContentHash
                    || (hello.SessionId != 0 && hello.SessionId != SessionId))
                {
                    Fail(
                        NetplaySessionState.Failed,
                        NetplayByeReason.ContentMismatch,
                        "The joining peer's BIOS, disc, tuning, or protocol settings do not match.");
                    return false;
                }

                SendHelloAck();
                return true;
            }

            Thread.Sleep(1);
        }

        if (State != NetplaySessionState.Handshaking)
        {
            return false;
        }

        Fail(
            NetplaySessionState.TimedOut,
            NetplayByeReason.Timeout,
            "Timed out waiting for a joining peer.");
        return false;
    }

    private void SendHelloAck()
    {
        var acknowledgement = new NetplayHello(
            SessionId,
            _options.ContentHash,
            _options.FirstFrame,
            NetplayRole.Host,
            _options.InputDelayFrames,
            _options.PlayerCount);
        var length = NetplayCodec.WriteHello(
            _sendBuffer,
            NetplayMessageType.HelloAck,
            acknowledgement);
        SendPacket(_sendBuffer.AsSpan(0, length));
    }

    private bool StartJoin()
    {
        while (State == NetplaySessionState.Handshaking
            && _handshakeClock.Elapsed <= _options.StepTimeout)
        {
            if (_handshakeClock.ElapsedMilliseconds - _lastHandshakeSend >= 100)
            {
                _lastHandshakeSend = _handshakeClock.ElapsedMilliseconds;
                var hello = new NetplayHello(
                    0,
                    _options.ContentHash,
                    _options.FirstFrame,
                    NetplayRole.Join,
                    _options.InputDelayFrames,
                    _options.PlayerCount);
                var length = NetplayCodec.WriteHello(_sendBuffer, NetplayMessageType.Hello, hello);
                SendPacket(_sendBuffer.AsSpan(0, length));
            }

            Pump();
            if (_pendingAcknowledgement is { } acknowledgement)
            {
                _pendingAcknowledgement = null;
                if (acknowledgement.Role != NetplayRole.Host
                    || acknowledgement.PlayerCount != _options.PlayerCount
                    || acknowledgement.InputDelay != _options.InputDelayFrames
                    || acknowledgement.FirstFrame != _options.FirstFrame
                    || acknowledgement.ContentHash != _options.ContentHash)
                {
                    Fail(
                        NetplaySessionState.Failed,
                        NetplayByeReason.ContentMismatch,
                        "The hosting peer's BIOS, disc, tuning, or protocol settings do not match.");
                    return false;
                }

                if (_options.SessionId != 0 && acknowledgement.SessionId != _options.SessionId)
                {
                    Fail(
                        NetplaySessionState.Failed,
                        NetplayByeReason.ContentMismatch,
                        "The hosting peer's session identifier does not match.");
                    return false;
                }

                SessionId = acknowledgement.SessionId;
                return true;
            }

            Thread.Sleep(1);
        }

        if (State != NetplaySessionState.Handshaking)
        {
            return false;
        }

        Fail(
            NetplaySessionState.TimedOut,
            NetplayByeReason.Timeout,
            "Timed out waiting for the hosting peer.");
        return false;
    }

    private void Pump()
    {
        for (var processed = 0; processed < 64; processed++)
        {
            int length;
            byte source;
            try
            {
                if (_transport is IMultiPeerNetplayTransport multi)
                {
                    if (!multi.TryReceiveFrom(_receiveBuffer, out length, out source))
                    {
                        return;
                    }
                }
                else
                {
                    if (!_transport.TryReceive(_receiveBuffer, out length))
                    {
                        return;
                    }

                    source = DefaultRemoteSlot();
                }

                Metrics.RecordReceived(length);
            }
            catch (Exception exception) when (exception is SocketException
                or ObjectDisposedException
                or IOException)
            {
                // A transport can lose its socket while the OS tears down a network path.
                // Treat it like an empty queue; the step timeout drives reconnection.
                return;
            }

            ReadOnlySpan<byte> packet = _receiveBuffer.AsSpan(0, length);
            if (!NetplayCodec.TryPeekType(packet, out NetplayMessageType type)
                || !IsAuthorizedSource(type, source))
            {
                // Stray traffic and packets from slots that cannot send this message type
                // are ignored before payload parsing can fail the session.
                continue;
            }

            switch (type)
            {
                case NetplayMessageType.Hello:
                    if (!NetplayCodec.TryReadHello(packet, type, out NetplayHello hello))
                    {
                        Fail(NetplaySessionState.Failed, NetplayByeReason.ProtocolError, "Malformed hello packet.");
                        return;
                    }

                    _pendingHandshake = hello;
                    if (State == NetplaySessionState.Running)
                    {
                        SendHelloAck();
                    }

                    break;
                case NetplayMessageType.HelloAck:
                    if (!NetplayCodec.TryReadHello(packet, type, out NetplayHello ack))
                    {
                        Fail(NetplaySessionState.Failed, NetplayByeReason.ProtocolError, "Malformed hello acknowledgement.");
                        return;
                    }

                    _pendingAcknowledgement = ack;
                    break;
                case NetplayMessageType.Input:
                    HandleInputPacket(packet, source);
                    break;
                case NetplayMessageType.Hash:
                    if (!NetplayCodec.TryReadHash(packet, out NetplayHash hash))
                    {
                        Fail(NetplaySessionState.Failed, NetplayByeReason.ProtocolError, "Malformed hash packet.");
                        return;
                    }

                    HandleHashPacket(hash, source);
                    break;
                case NetplayMessageType.InputRequest:
                    if (!NetplayCodec.TryReadInputRequest(packet, out var requestedFrame))
                    {
                        if (LobbyProtocol.IsSpectatorSlot(source))
                        {
                            // A read-only spectator can request missing inputs, but a
                            // malformed request must not terminate the players' session.
                            break;
                        }

                        Fail(
                            NetplaySessionState.Failed,
                            NetplayByeReason.ProtocolError,
                            "Malformed input request.");
                        return;
                    }

                    RespondToInputRequest(requestedFrame, source);
                    break;
                case NetplayMessageType.Chat:
                    if (NetplayCodec.TryReadChat(packet, out NetplayChatMessage chat))
                    {
                        HandleChatPacket(chat, source);
                    }

                    break;
                case NetplayMessageType.Bye:
                    if (!NetplayCodec.TryReadBye(packet, out NetplayByeReason reason))
                    {
                        Fail(NetplaySessionState.Failed, NetplayByeReason.ProtocolError, "Malformed close packet.");
                        return;
                    }

                    HandleByePacket(reason, source);
                    break;
            }
        }
    }

    private void HandleInputPacket(ReadOnlySpan<byte> packet, byte source)
    {
        if (!NetplayCodec.TryReadInput(
                packet,
                out var player,
                _receiveHistory,
                out var count))
        {
            Fail(
                NetplaySessionState.Failed,
                NetplayByeReason.ProtocolError,
                $"Malformed input packet ({packet.Length} bytes).");
            return;
        }

        bool accept;
        bool forward = false;
        if (_multiPeerMode)
        {
            if (_localSlot == 0)
            {
                accept = source < _options.PlayerCount && player == source;
                forward = accept;
            }
            else
            {
                accept = source == 0
                    && player < _options.PlayerCount
                    && (_spectator || player != _localSlot);
            }
        }
        else
        {
            byte remote = _localSlot == 0 ? (byte)1 : (byte)0;
            accept = source == remote && player == remote;
        }

        if (!accept)
        {
            return;
        }

        AcceptInput(player, _receiveHistory.AsSpan(0, count));
        if (forward)
        {
            BroadcastOrSend(packet, except: source);
        }
    }

    private void HandleHashPacket(in NetplayHash hash, byte source)
    {
        bool accept;
        if (_multiPeerMode)
        {
            if (_localSlot == 0)
            {
                accept = source >= 1 && source < _options.PlayerCount;
            }
            else
            {
                accept = source == 0;
            }
        }
        else
        {
            accept = source == DefaultRemoteSlot();
        }

        if (accept)
        {
            AcceptHash(hash, source);
        }
    }

    private void HandleChatPacket(
        in NetplayChatMessage chat,
        byte source)
    {
        if (_multiPeerMode && _localSlot == 0)
        {
            if (source == 0 || source >= _options.PlayerCount)
            {
                return;
            }

            AcceptChat(chat, source);
            // Leaves receive host and relayed leaf chat from the same source slot, so
            // the host re-sequences relayed lines under its own monotonic chat counter.
            uint sequence = ++_nextChatSequence;
            int length = NetplayCodec.WriteChat(_sendBuffer, sequence, chat.Text);
            BroadcastOrSend(_sendBuffer.AsSpan(0, length), except: source);
            return;
        }

        if (_multiPeerMode && source != 0)
        {
            return;
        }

        if (!_spectator)
        {
            AcceptChat(chat, source);
        }
    }

    private bool IsAuthorizedSource(NetplayMessageType type, byte source)
    {
        if (!_multiPeerMode)
        {
            return source == DefaultRemoteSlot();
        }

        if (type is NetplayMessageType.Hello or NetplayMessageType.HelloAck)
        {
            if (State != NetplaySessionState.Handshaking)
            {
                return false;
            }

            return _localSlot == 0
                ? source >= 1 && source < _options.PlayerCount
                : source == 0;
        }

        if (_localSlot == 0)
        {
            if (LobbyProtocol.IsSpectatorSlot(source))
            {
                return type == NetplayMessageType.InputRequest;
            }

            return source >= 1 && source < _options.PlayerCount;
        }

        return source == 0;
    }

    private void HandleByePacket(NetplayByeReason reason, byte source)
    {
        if (_multiPeerMode && _localSlot == 0)
        {
            if (source >= _options.PlayerCount)
            {
                return;
            }

            if (source == 0)
            {
                return;
            }

            if (reason == NetplayByeReason.Normal)
            {
                _ = _completedPeers.Add(source);
                if (AllPlayerPeersCompleted())
                {
                    _remoteCompleted = true;
                    _completionClock.Restart();
                    if (_localCompleted)
                    {
                        State = NetplaySessionState.Completed;
                    }
                }

                return;
            }

            if (reason == NetplayByeReason.PeerStopped)
            {
                _remoteCompleted = true;
                FailureMessage = null;
                State = NetplaySessionState.Completed;
                return;
            }

            if (reason == NetplayByeReason.Desync)
            {
                if (State is not (NetplaySessionState.Completed or NetplaySessionState.Desynchronized))
                {
                    State = NetplaySessionState.Desynchronized;
                    FailureMessage = "The remote peer reported a state desync.";
                }

                return;
            }

            Fail(
                NetplaySessionState.Failed,
                reason,
                $"The remote peer stopped the session ({reason}).");
            return;
        }

        if (_multiPeerMode && source != 0)
        {
            return;
        }

        if (reason == NetplayByeReason.Normal)
        {
            _remoteCompleted = true;
            _completionClock.Restart();
            if (_localCompleted)
            {
                State = NetplaySessionState.Completed;
            }

            return;
        }

        if (reason == NetplayByeReason.PeerStopped)
        {
            _remoteCompleted = true;
            FailureMessage = null;
            State = NetplaySessionState.Completed;
            return;
        }

        if (reason == NetplayByeReason.Desync)
        {
            if (State is not (NetplaySessionState.Completed or NetplaySessionState.Desynchronized))
            {
                State = NetplaySessionState.Desynchronized;
                FailureMessage = "The remote peer reported a state desync.";
            }

            return;
        }

        Fail(
            NetplaySessionState.Failed,
            reason,
            $"The remote peer stopped the session ({reason}).");
    }

    private void AcceptInput(byte player, ReadOnlySpan<NetplayInputEntry> entries)
    {
        if (player >= _options.PlayerCount)
        {
            return;
        }

        // A fast host can run far ahead of a read-only spectator, and a peer with a large
        // symmetric input delay can legitimately transmit entries up to twice the maximum
        // delay ahead. Keep enough of that future window to avoid discarding inputs that
        // will be needed after the local peer catches up.
        long futureHorizon = _spectator
            ? Frame + 4096
            : Frame + (_maximumInputDelay * 2L) + NetplayCodec.InputRedundancy;
        Dictionary<long, ControllerButton> inputs = _playerInputs[player];
        foreach (NetplayInputEntry entry in entries)
        {
            if (entry.Frame < Frame)
            {
                Metrics.RecordRedundantInput();
                continue;
            }

            if (entry.Frame > futureHorizon)
            {
                continue;
            }

            if (!inputs.TryAdd(entry.Frame, entry.Buttons))
            {
                Metrics.RecordDuplicateInput();
            }
        }
    }

    private void AcceptHash(in NetplayHash hash, byte source)
    {
        if (hash.Frame < _options.FirstFrame || hash.Frame > Frame + 16)
        {
            return;
        }

        Dictionary<long, NetplayHash> remoteHashes = _remoteHashesBySlot[source];
        remoteHashes[hash.Frame] = hash;
        if (_localHashes.TryGetValue(hash.Frame, out NetplayHash local))
        {
            CompareHashes(local, hash);
        }
    }

    private void AcceptChat(in NetplayChatMessage chat, byte source)
    {
        if (_lastRemoteChatSequences.TryGetValue(source, out uint last)
            && chat.Sequence <= last)
        {
            return;
        }

        _lastRemoteChatSequences[source] = chat.Sequence;
        if (_incomingChat.Count >= MaximumQueuedChatMessages)
        {
            _incomingChat.TryDequeue(out _);
        }

        _incomingChat.Enqueue(chat.Text);
    }

    private void PumpChat()
    {
        if (_spectator)
        {
            return;
        }

        if (_pendingChatSends > 0)
        {
            BroadcastOrSend(_pendingChatPacket.AsSpan(0, _pendingChatLength));
            _pendingChatSends--;
            return;
        }

        if (!_outgoingChat.TryDequeue(out string? text))
        {
            return;
        }

        uint sequence = ++_nextChatSequence;
        _pendingChatLength = NetplayCodec.WriteChat(_pendingChatPacket, sequence, text);
        BroadcastOrSend(_pendingChatPacket.AsSpan(0, _pendingChatLength));
        _pendingChatSends = NetplayCodec.ChatRedundancy - 1;
    }

    private void CompareHashes(in NetplayHash local, in NetplayHash remote)
    {
        if (State != NetplaySessionState.Running)
        {
            return;
        }

        var framesMatch = local.FrameHash == remote.FrameHash;
        var audioMatches = !_options.CompareAudioHashes
            || (local.AudioHash == remote.AudioHash
                && local.AudioSamples == remote.AudioSamples);
        if (framesMatch && audioMatches)
        {
            return;
        }

        Desync = new NetplayDesync(
            local.Frame,
            local.FrameHash,
            remote.FrameHash,
            local.AudioHash,
            remote.AudioHash,
            local.AudioSamples,
            remote.AudioSamples);
        SendBye(NetplayByeReason.Desync);
        State = NetplaySessionState.Desynchronized;
        FailureMessage =
            $"Frame {local.Frame} diverged (frame {local.FrameHash:X8} vs {remote.FrameHash:X8}, "
            + $"audio {local.AudioHash:X8}/{local.AudioSamples} vs {remote.AudioHash:X8}/{remote.AudioSamples}).";
    }

    private void SendInputPacket()
    {
        if (_spectator)
        {
            return;
        }

        long newest = _nextLocalFrame - 1;
        // A delay larger than the packet's redundancy window must still include the
        // frame every peer is currently waiting for; send the current window first and
        // let later packets slide forward.
        long maximumUseful = Frame + NetplayCodec.InputRedundancy - 1;
        if (newest > maximumUseful)
        {
            newest = maximumUseful;
        }

        var oldest = Math.Max(_options.FirstFrame, newest - NetplayCodec.InputRedundancy + 1);
        var count = 0;
        Dictionary<long, ControllerButton> inputs = _playerInputs[_localSlot];
        for (var frame = oldest; frame <= newest; frame++)
        {
            if (inputs.TryGetValue(frame, out ControllerButton buttons))
            {
                _sendHistory[count++] = new NetplayInputEntry(frame, buttons);
            }
        }

        if (count == 0)
        {
            return;
        }

        var length = NetplayCodec.WriteInput(
            _sendBuffer,
            _localSlot,
            _sendHistory.AsSpan(0, count));
        _sendBuffer.AsSpan(0, length).CopyTo(_lastInputPacket);
        _lastInputPacketLength = length;
        _lastInputPacketValid = true;
        BroadcastOrSend(_sendBuffer.AsSpan(0, length));
    }

    private void SendInputHistoryForPlayer(byte player, long newest, byte? targetPeer)
    {
        var oldest = Math.Max(_options.FirstFrame, newest - NetplayCodec.InputRedundancy + 1);
        var count = 0;
        Dictionary<long, ControllerButton> inputs = _playerInputs[player];
        for (var frame = oldest; frame <= newest; frame++)
        {
            if (inputs.TryGetValue(frame, out ControllerButton buttons))
            {
                _sendHistory[count++] = new NetplayInputEntry(frame, buttons);
            }
        }

        if (count == 0)
        {
            return;
        }

        var length = NetplayCodec.WriteInput(_sendBuffer, player, _sendHistory.AsSpan(0, count));
        if (targetPeer is { } target)
        {
            SendPacketTo(target, _sendBuffer.AsSpan(0, length));
        }
        else
        {
            BroadcastOrSend(_sendBuffer.AsSpan(0, length));
        }
    }

    private void SendInputRequest(long frame)
    {
        var length = NetplayCodec.WriteInputRequest(_sendBuffer, frame);
        BroadcastOrSend(_sendBuffer.AsSpan(0, length));
    }

    private void RespondToInputRequest(long frame, byte requester)
    {
        if (_multiPeerMode && _localSlot == 0)
        {
            for (byte player = 0; player < _options.PlayerCount; player++)
            {
                if (_playerInputs[player].ContainsKey(frame))
                {
                    long newest = frame + NetplayCodec.InputRedundancy - 1;
                    if (player == _localSlot)
                    {
                        newest = Math.Min(_nextLocalFrame - 1, newest);
                    }

                    SendInputHistoryForPlayer(player, newest, requester);
                }
            }

            return;
        }

        if (_spectator)
        {
            return;
        }

        if (_playerInputs[_localSlot].ContainsKey(frame))
        {
            long newest = Math.Min(_nextLocalFrame - 1, frame + NetplayCodec.InputRedundancy - 1);
            SendInputHistoryForPlayer(_localSlot, newest, targetPeer: null);
        }
    }

    private bool ResendInputPacket()
    {
        if (!_lastInputPacketValid || _spectator)
        {
            return false;
        }

        BroadcastOrSend(_lastInputPacket.AsSpan(0, _lastInputPacketLength));
        return true;
    }

    private bool HasAllInputs(long frame)
    {
        if (_spectator)
        {
            for (byte player = 0; player < _options.PlayerCount; player++)
            {
                if (!_playerInputs[player].ContainsKey(frame))
                {
                    return false;
                }
            }

            return true;
        }

        for (byte player = 0; player < _options.PlayerCount; player++)
        {
            if (player == _localSlot)
            {
                continue;
            }

            if (!_playerInputs[player].ContainsKey(frame))
            {
                return false;
            }
        }

        return true;
    }

    private bool AllPlayerPeersCompleted()
    {
        for (byte player = 1; player < _options.PlayerCount; player++)
        {
            if (!_completedPeers.Contains(player))
            {
                return false;
            }
        }

        return true;
    }

    private byte FirstRemotePlayer()
    {
        return _localSlot == 0 ? (byte)1 : (byte)0;
    }

    private byte DefaultRemoteSlot()
    {
        return _localSlot == 0 ? (byte)1 : (byte)0;
    }

    private void BroadcastOrSend(ReadOnlySpan<byte> packet, byte? except = null)
    {
        if (_multiPeerMode && _localSlot == 0 && _transport is IMultiPeerNetplayTransport multi)
        {
            foreach (byte peer in multi.Peers)
            {
                if (except == peer)
                {
                    continue;
                }

                SendPacketTo(peer, packet);
            }

            return;
        }

        SendPacket(packet);
    }

    private void SendPacketTo(byte peer, ReadOnlySpan<byte> packet)
    {
        if (!_transport.HasRemote)
        {
            return;
        }

        try
        {
            if (_transport is IMultiPeerNetplayTransport multi)
            {
                multi.SendTo(peer, packet);
            }
            else
            {
                _transport.Send(packet);
            }

            Metrics.RecordSent(packet.Length);
        }
        catch (Exception exception) when (exception is SocketException
            or ObjectDisposedException
            or IOException
            or InvalidOperationException)
        {
            // A dropped send is indistinguishable from packet loss to the peer. Never let
            // a transient OS socket error abort the emulation thread; the next resend or
            // the step timeout drives recovery.
        }
    }

    private void SendPacket(ReadOnlySpan<byte> packet)
    {
        if (!_transport.HasRemote)
        {
            return;
        }

        try
        {
            _transport.Send(packet);
            Metrics.RecordSent(packet.Length);
        }
        catch (Exception exception) when (exception is SocketException
            or ObjectDisposedException
            or IOException
            or InvalidOperationException)
        {
            // A dropped send is indistinguishable from packet loss to the peer.
        }
    }

    private void SendBye(NetplayByeReason reason)
    {
        if (!_transport.HasRemote || _spectator)
        {
            return;
        }

        var length = NetplayCodec.WriteBye(_sendBuffer, reason);
        BroadcastOrSend(_sendBuffer.AsSpan(0, length));
    }

    private void RecordWait()
    {
        Metrics.RecordWait(_waitClock.Elapsed.TotalMilliseconds);
        _waitClock.Stop();
    }

    private void Prune(long frame)
    {
        for (var player = 0; player < _options.PlayerCount; player++)
        {
            RemoveBefore(_playerInputs[player], frame - NetplayCodec.InputRedundancy - 2);
            RemoveBefore(_remoteHashesBySlot[player], frame - 600);
        }

        RemoveBefore(_localHashes, frame - 600);
    }

    private static void RemoveBefore<T>(Dictionary<long, T> values, long frame)
    {
        if (values.Count < 128)
        {
            return;
        }

        List<long>? expired = null;
        foreach (long key in values.Keys)
        {
            if (key < frame)
            {
                (expired ??= []).Add(key);
            }
        }

        if (expired is null)
        {
            return;
        }

        foreach (long key in expired)
        {
            values.Remove(key);
        }
    }

    private void Fail(NetplaySessionState state, NetplayByeReason reason, string message)
    {
        if (State is NetplaySessionState.Completed or NetplaySessionState.Desynchronized)
        {
            return;
        }

        if (State is NetplaySessionState.Running or NetplaySessionState.Handshaking)
        {
            SendBye(reason);
        }

        State = state;
        FailureMessage = message;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
