using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Host.Netplay.Lobby;

/// <summary>
/// A UDP transport that registers with an authenticated lobby, punches direct NAT paths
/// for the host-star topology, and falls back to the lobby's opaque UDP relay.
/// </summary>
/// <remarks>
/// Lobby registration, peer exchange, punches, and relay registration are signed with the
/// slot token and a monotonically increasing nonce; bearer tokens never travel over UDP.
/// Direct game datagrams are exchanged raw between peer sockets. Relayed datagrams use the
/// relay-data wrapper so the host can tell which leaf sent each opaque payload. The
/// transport itself does not encrypt game packets; wrap it with
/// <see cref="EncryptedNetplayTransport"/>.
/// </remarks>
public sealed class LobbyNetplayTransport : IMultiPeerNetplayTransport
{
    private readonly Socket _socket;
    private readonly IPEndPoint _rendezvous;
    private readonly IPEndPoint? _relay;
    private readonly ulong _roomId;
    private readonly Guid _token;
    private readonly byte _slot;
    private readonly int _maxPlayers;
    private readonly int _maxSpectators;
    private readonly LobbyTransportMode _configuredMode;
    private readonly TimeSpan _directTimeout;
    private readonly TimeSpan _registerInterval;
    private readonly TimeSpan _punchInterval;
    private readonly TimeSpan _relayHelloInterval;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly byte[] _receiveBuffer = new byte[LobbyProtocol.MaxDatagramSize];
    private readonly Dictionary<byte, IPEndPoint> _directPeers = [];
    private readonly Dictionary<byte, TimeSpan> _directLastSeen = [];
    private readonly Dictionary<byte, TimeSpan> _directKnownAt = [];
    private ulong _clientNonce;
    private TimeSpan _lastRegister;
    private TimeSpan _lastPunch = TimeSpan.MinValue;
    private TimeSpan _lastRelayHello = TimeSpan.MinValue;
    private bool _relayRegistered;
    private bool _relayActive;
    private bool _disposed;

    /// <summary>Initializes a lobby-assisted transport.</summary>
    /// <param name="options">Lobby and transport options.</param>
    /// <exception cref="ArgumentException">Thrown when options are invalid or IPv4 is unavailable.</exception>
    public LobbyNetplayTransport(LobbyTransportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            throw new ArgumentException("A lobby host is required.", nameof(options));
        }

        bool validSlot = LobbyProtocol.IsValidSlot(
            options.Slot,
            options.MaxPlayers,
            options.MaxSpectators);
        if (options.RendezvousPort is < 1 or > ushort.MaxValue
            || options.RelayPort is < 0 or > ushort.MaxValue
            || options.LocalPort is < 0 or > ushort.MaxValue
            || options.MaxPlayers is < LobbyProtocol.MinimumPlayerSlots
                or > LobbyProtocol.MaximumPlayerSlots
            || options.MaxSpectators is < 0 or > LobbyProtocol.MaximumSpectatorSlots
            || !validSlot)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "The lobby ports, room counts, or player/spectator slot are out of range.");
        }

        if (options.RoomId == 0 || options.Token == Guid.Empty)
        {
            throw new ArgumentException("A room id and slot token are required.", nameof(options));
        }

        if (options.Mode == LobbyTransportMode.Relay && options.RelayPort == 0)
        {
            throw new ArgumentException("Relay mode requires a relay port.", nameof(options));
        }

        _roomId = options.RoomId;
        _token = options.Token;
        _slot = options.Slot;
        _maxPlayers = options.MaxPlayers;
        _maxSpectators = options.MaxSpectators;
        _configuredMode = options.Mode;
        _directTimeout = options.DirectTimeout;
        _registerInterval = options.RegisterInterval;
        _punchInterval = options.PunchInterval;
        _relayHelloInterval = options.RelayHelloInterval;
        Span<byte> nonceBytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(nonceBytes);
        _clientNonce = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(nonceBytes);
        if (_clientNonce == 0)
        {
            _clientNonce = 1;
        }

        IPAddress address = ResolveIPv4(options.Host);
        _rendezvous = new IPEndPoint(address, options.RendezvousPort);
        _relay = options.RelayPort > 0 ? new IPEndPoint(address, options.RelayPort) : null;
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            _socket.Bind(new IPEndPoint(IPAddress.Any, options.LocalPort));
            _socket.ReceiveBufferSize = 64 * 1024;
            _socket.SendBufferSize = 64 * 1024;
            if (_configuredMode == LobbyTransportMode.Relay)
            {
                _relayActive = true;
                SendRelayHello();
                _lastRelayHello = _clock.Elapsed;
            }

            SendRegister();
            _lastRegister = _clock.Elapsed;

        }
        catch
        {
            _socket.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public bool HasRemote => (_relayActive && _relay is not null) || _directPeers.Count > 0;

    /// <inheritdoc />
    public IReadOnlyList<byte> Peers => _slot == 0
        ? [.. _directPeers.Keys.OrderBy(static slot => slot)]
        : _directPeers.ContainsKey(0) ? [0] : [];

    /// <summary>Gets the local UDP endpoint.</summary>
    public IPEndPoint LocalEndPoint => (IPEndPoint)_socket.LocalEndPoint!;

    /// <summary>Gets the current remote endpoint, when known.</summary>
    public IPEndPoint? RemoteEndPoint => _relayActive
        ? _relay
        : DefaultDirectPeer();

    /// <summary>Gets the host endpoint seen by a joining peer, when known.</summary>
    public IPEndPoint? PeerEndPoint => _slot == 0
        ? null
        : _directPeers.GetValueOrDefault((byte)0);

    /// <summary>Gets the observed transport path.</summary>
    public LobbyTransportMode TransportMode => _relayActive
        ? LobbyTransportMode.Relay
        : _directLastSeen.Count > 0 ? LobbyTransportMode.Direct : _configuredMode;

    /// <summary>Gets whether the relay acknowledged this endpoint.</summary>
    public bool RelayRegistered => _relayRegistered;

    /// <inheritdoc />
    public void Send(ReadOnlySpan<byte> packet)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_slot == 0)
        {
            if (_relayActive)
            {
                SendRawToRelay(packet);
                return;
            }

            IPEndPoint? first = DefaultDirectPeer();
            if (first is not null)
            {
                SendRawTo(first, packet);
            }

            return;
        }

        SendTo(0, packet);
    }

    /// <inheritdoc />
    public void SendTo(byte playerSlot, ReadOnlySpan<byte> packet)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_relayActive)
        {
            if (_relay is not null)
            {
                SendRawTo(_relay, packet);
            }

            return;
        }

        if (_slot != 0)
        {
            if (playerSlot != 0)
            {
                return;
            }

            if (_directPeers.TryGetValue(0, out IPEndPoint? host))
            {
                SendRawTo(host, packet);
            }

            return;
        }

        if (_directPeers.TryGetValue(playerSlot, out IPEndPoint? peer))
        {
            SendRawTo(peer, packet);
        }
    }

    /// <inheritdoc />
    public bool TryReceive(Span<byte> destination, out int length)
    {
        return TryReceiveFrom(destination, out length, out _);
    }

    /// <inheritdoc />
    public bool TryReceiveFrom(Span<byte> destination, out int length, out byte sourceSlot)
    {
        length = 0;
        sourceSlot = 0;
        if (_disposed)
        {
            return false;
        }

        Maintain();
        while (true)
        {
            bool readable;
            try
            {
                readable = _socket.Poll(0, SelectMode.SelectRead);
            }
            catch (SocketException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            if (!readable)
            {
                return false;
            }

            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int received;
            try
            {
                received = _socket.ReceiveFrom(_receiveBuffer, ref from);
            }
            catch (SocketException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            if (received <= 0 || from is not IPEndPoint source)
            {
                continue;
            }

            ReadOnlySpan<byte> packet = _receiveBuffer.AsSpan(0, received);
            if (LobbyDatagramCodec.IsLobbyDatagram(packet))
            {
                if (LobbyDatagramCodec.TryDecode(packet, out LobbyDatagram datagram))
                {
                    Handle(packet, datagram, source);
                }

                continue;
            }

            if (!TryResolveGamePacket(packet, source, out byte resolvedSource, out ReadOnlySpan<byte> payload)
                || payload.Length == 0
                || payload.Length > destination.Length)
            {
                continue;
            }

            payload.CopyTo(destination);
            length = payload.Length;
            sourceSlot = resolvedSource;

            return true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SendBye();
        _socket.Dispose();
    }

    private static IPAddress ResolveIPv4(string host)
    {
        if (IPAddress.TryParse(host, out IPAddress? address)
            && address.AddressFamily == AddressFamily.InterNetwork)
        {
            return address;
        }

        IPAddress[] addresses = Dns.GetHostAddresses(host);
        IPAddress? match = addresses.FirstOrDefault(
            static candidate => candidate.AddressFamily == AddressFamily.InterNetwork);
        return match ?? throw new ArgumentException("The lobby host has no IPv4 address.", nameof(host));
    }

    private IPEndPoint? DefaultDirectPeer()
    {
        if (_slot == 0)
        {
            return _directPeers.Count == 0 ? null : _directPeers.Values.First();
        }

        return _directPeers.GetValueOrDefault((byte)0);
    }

    private void Maintain()
    {
        TimeSpan now = _clock.Elapsed;
        if (now - _lastRegister >= _registerInterval)
        {
            SendRegister();
            _lastRegister = now;
        }

        if (_configuredMode == LobbyTransportMode.Relay)
        {
            ActivateRelay();
        }
        else if (_directPeers.Count > 0)
        {
            if (_configuredMode == LobbyTransportMode.Auto
                && !_relayActive
                && _relay is not null
                && AnyDirectPeerTimedOut(now))
            {
                ActivateRelay();
            }

            if (!_relayActive
                && !AllKnownPeersDirect(now)
                && (_lastPunch == TimeSpan.MinValue || now - _lastPunch >= _punchInterval))
            {
                SendPunch();
                _lastPunch = now;
            }
        }

        if (_relayActive
            && (_lastRelayHello == TimeSpan.MinValue || now - _lastRelayHello >= _relayHelloInterval))
        {
            SendRelayHello();
            _lastRelayHello = now;
        }
    }

    private void Handle(ReadOnlySpan<byte> packet, in LobbyDatagram datagram, IPEndPoint source)
    {
        if (datagram.RoomId != _roomId)
        {
            return;
        }

        switch (datagram.Type)
        {
            case LobbyDatagramType.RegisterAck:
                if (!IsFromRendezvous(source) || !LobbyDatagramCodec.VerifyTag(packet, _token))
                {
                    return;
                }

                if (datagram.PeerEndPoint is not null)
                {
                    SetPeer(datagram.PeerSlot, datagram.PeerEndPoint);
                }

                break;
            case LobbyDatagramType.Peer:
                if (!IsFromRendezvous(source) || !LobbyDatagramCodec.VerifyTag(packet, _token))
                {
                    return;
                }

                if (datagram.PeerEndPoint is not null)
                {
                    SetPeer(datagram.PeerSlot, datagram.PeerEndPoint);
                }

                break;
            case LobbyDatagramType.RelayAck:
                if (_relay is null
                    || !EndpointsEqual(source, _relay)
                    || !LobbyDatagramCodec.VerifyTag(packet, _token))
                {
                    return;
                }

                _relayRegistered = true;
                if (_relayActive || _configuredMode == LobbyTransportMode.Relay)
                {
                    _relayActive = true;
                }

                break;
            case LobbyDatagramType.Punch:
                // Punch packets are unauthenticated by design (the receiver only knows its
                // own slot token). They may refresh an already rendezvous-assigned endpoint,
                // but must never create or replace a peer mapping on their own.
                if (datagram.Slot == _slot || !IsValidPeerSlot(datagram.Slot))
                {
                    return;
                }

                if (_directPeers.TryGetValue(datagram.Slot, out IPEndPoint? known)
                    && EndpointsEqual(known, source))
                {
                    _directLastSeen[datagram.Slot] = _clock.Elapsed;
                }

                break;
        }
    }

    private bool TryResolveGamePacket(
        ReadOnlySpan<byte> packet,
        IPEndPoint source,
        out byte sourceSlot,
        out ReadOnlySpan<byte> payload)
    {
        sourceSlot = 0;
        payload = default;
        if (_relay is not null && EndpointsEqual(source, _relay))
        {
            if (!LobbyRelayData.TryUnwrap(packet, out byte relaySender, out payload))
            {
                return false;
            }

            if (_slot == 0)
            {
                if (relaySender == 0 || !IsValidPeerSlot(relaySender))
                {
                    return false;
                }
            }
            else if (relaySender != 0)
            {
                return false;
            }

            if (!_relayActive)
            {
                if (_configuredMode == LobbyTransportMode.Direct)
                {
                    return false;
                }

                ActivateRelay();
            }

            sourceSlot = relaySender;
            return true;
        }

        if (_slot == 0)
        {
            foreach ((byte slot, IPEndPoint endpoint) in _directPeers)
            {
                if (EndpointsEqual(source, endpoint))
                {
                    sourceSlot = slot;
                    payload = packet;
                    _directLastSeen[slot] = _clock.Elapsed;
                    return true;
                }
            }

            return false;
        }

        if (!_directPeers.TryGetValue(0, out IPEndPoint? host)
            || !EndpointsEqual(source, host))
        {
            return false;
        }

        _directLastSeen[0] = _clock.Elapsed;
        sourceSlot = 0;
        payload = packet;
        return true;
    }

    private bool IsValidPeerSlot(byte slot)
    {
        return slot != _slot
            && LobbyProtocol.IsValidSlot(slot, _maxPlayers, _maxSpectators);
    }

    private bool AllKnownPeersDirect(TimeSpan now)
    {
        if (_slot != 0)
        {
            return _directPeers.ContainsKey(0) && IsDirectRecent(0, now);
        }

        if (_directPeers.Count == 0)
        {
            return false;
        }

        foreach (byte slot in _directPeers.Keys)
        {
            if (!IsDirectRecent(slot, now))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsDirectRecent(byte slot, TimeSpan now)
    {
        return _directLastSeen.TryGetValue(slot, out TimeSpan lastSeen)
            && now - lastSeen < _directTimeout;
    }

    private bool AnyDirectPeerTimedOut(TimeSpan now)
    {
        if (_directPeers.Count == 0)
        {
            return false;
        }

        if (_slot != 0)
        {
            return _directPeers.ContainsKey(0) && IsDirectTimedOut(0, now);
        }

        foreach (byte slot in _directPeers.Keys)
        {
            if (IsDirectTimedOut(slot, now))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsDirectTimedOut(byte slot, TimeSpan now)
    {
        if (!_directPeers.ContainsKey(slot))
        {
            return false;
        }

        TimeSpan lastActivity = _directKnownAt.GetValueOrDefault(slot, TimeSpan.MinValue);
        if (_directLastSeen.TryGetValue(slot, out TimeSpan lastSeen) && lastSeen > lastActivity)
        {
            lastActivity = lastSeen;
        }

        return lastActivity != TimeSpan.MinValue && now - lastActivity >= _directTimeout;
    }

    private void SetPeer(byte slot, IPEndPoint? peer)
    {
        if (peer is null || peer.Port == 0 || slot == _slot || !IsValidPeerSlot(slot))
        {
            return;
        }

        if (!_directPeers.TryGetValue(slot, out IPEndPoint? existing) || !EndpointsEqual(existing, peer))
        {
            _directPeers[slot] = peer;
            _directLastSeen.Remove(slot);
            _directKnownAt[slot] = _clock.Elapsed;
        }
    }

    private void ActivateRelay()
    {
        if (_relay is null)
        {
            return;
        }

        bool wasActive = _relayActive;
        _relayActive = true;
        _directLastSeen.Clear();
        _directKnownAt.Clear();
        if (!wasActive)
        {
            SendRelayHello();
            _lastRelayHello = _clock.Elapsed;
        }
    }

    private void SendRegister()
    {
        SendDatagram(
            new LobbyDatagram(
                LobbyDatagramType.Register,
                _slot,
                _roomId,
                Guid.Empty,
                NextNonce(),
                null,
                _relay?.Port ?? 0,
                _configuredMode),
            _rendezvous);
    }

    private void SendPunch()
    {
        List<IPEndPoint> targets = [];
        if (_slot == 0)
        {
            targets.AddRange(_directPeers.Values);
        }
        else if (_directPeers.TryGetValue(0, out IPEndPoint? host))
        {
            targets.Add(host);
        }

        foreach (IPEndPoint target in targets)
        {
            SendDatagram(
                new LobbyDatagram(
                    LobbyDatagramType.Punch,
                    _slot,
                    _roomId,
                    Guid.Empty,
                    NextNonce(),
                    null,
                    0,
                    _configuredMode),
                target);
        }
    }

    private void SendRelayHello()
    {
        if (_relay is null)
        {
            return;
        }


        SendDatagram(
            new LobbyDatagram(
                LobbyDatagramType.RelayHello,
                _slot,
                _roomId,
                Guid.Empty,
                NextNonce(),
                null,
                _relay.Port,
                LobbyTransportMode.Relay),
            _relay);
    }

    private void SendBye()
    {
        ulong nonce = NextNonce();
        var bye = new LobbyDatagram(
            LobbyDatagramType.Bye,
            _slot,
            _roomId,
            Guid.Empty,
            nonce,
            null,
            _relay?.Port ?? 0,
            _configuredMode);
        SendDatagram(bye, _rendezvous);
        if (_relayActive && _relay is not null)
        {
            SendDatagram(bye, _relay);
        }
    }

    private ulong NextNonce()
    {
        _clientNonce++;
        if (_clientNonce == 0)
        {
            _clientNonce = 1;
        }

        return _clientNonce;
    }

    private void SendDatagram(LobbyDatagram datagram, IPEndPoint endpoint)
    {
        Span<byte> buffer = stackalloc byte[LobbyDatagramCodec.Size];
        _ = LobbyDatagramCodec.Encode(buffer, datagram);
        if (!LobbyDatagramCodec.TrySign(buffer, _token))
        {
            return;
        }

        SendRawTo(endpoint, buffer);
    }

    private void SendRawTo(IPEndPoint endpoint, ReadOnlySpan<byte> packet)
    {
        try
        {
            _ = _socket.SendTo(packet, endpoint);
        }
        catch (SocketException)
        {
            // UDP is best-effort. The session timeout starts the reconnect flow.
        }
        catch (ObjectDisposedException)
        {
            // Shutdown race.
        }
    }

    private void SendRawToRelay(ReadOnlySpan<byte> packet)
    {
        if (_relay is not null)
        {
            SendRawTo(_relay, packet);
        }
    }

    private bool IsFromRendezvous(IPEndPoint source)
    {
        return EndpointsEqual(source, _rendezvous);
    }

    private static bool EndpointsEqual(IPEndPoint left, IPEndPoint right)
    {
        return left.Port == right.Port && left.Address.Equals(right.Address);
    }

}
