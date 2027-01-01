using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Host.Netplay;

/// <summary>Selects encrypted transport or the explicit LAN-debug plaintext opt-out.</summary>
public enum NetplaySecurityMode : byte
{
    /// <summary>Encrypt and authenticate control and game transport.</summary>
    Encrypted = 0,

    /// <summary>Explicit LAN-debug opt-out that sends plaintext frames.</summary>
    LanDebugPlaintext = 1,
}

/// <summary>
/// Parameters shared by the control channel and datagram transport encryption layers.
/// </summary>
public sealed record NetplaySecurityContext
{
    /// <summary>Gets the selected security mode.</summary>
    public NetplaySecurityMode Mode { get; init; } = NetplaySecurityMode.Encrypted;

    /// <summary>Gets the local player slot, or the encoded spectator slot.</summary>
    public byte LocalSlot { get; init; }

    /// <summary>Gets the default remote player slot used by a single-link peer.</summary>
    public byte DefaultRemoteSlot { get; init; }

    /// <summary>Gets the number of players in the session.</summary>
    public int PlayerCount { get; init; } = 2;

    /// <summary>Gets whether the local peer is a read-only spectator.</summary>
    public bool IsSpectator { get; init; }

    /// <summary>Gets the optional 256-bit pre-shared secret from the TLS lobby response.</summary>
    public byte[]? PreSharedKey { get; init; }

    /// <summary>Gets the session identifier bound into the key schedule.</summary>
    public ulong SessionId { get; init; }

    /// <summary>Gets the content fingerprint bound into the key schedule.</summary>
    public ulong ContentHash { get; init; }
}

/// <summary>Wraps a netplay transport with authenticated ECDH and AES-256-GCM datagrams.</summary>
/// <remarks>
/// Every logical peer performs a P-256 ECDH handshake with an optional HMAC proof derived
/// from the TLS-delivered room secret. Input, hash, chat, and state datagrams are encrypted
/// with per-direction AES-GCM keys and a sliding replay window. The encrypted transport is
/// mandatory unless <see cref="NetplaySecurityMode.LanDebugPlaintext"/> is selected
/// explicitly on both peers.
/// </remarks>
public sealed class EncryptedNetplayTransport : IMultiPeerNetplayTransport
{
    private const byte ProtocolVersion = 1;
    private const byte KindHello = 1;
    private const byte KindData = 2;
    private const byte FlagPreSharedKey = 0x01;
    private const int HelloSessionOffset = 9;
    private const int HelloContentHashOffset = 17;
    private const int HelloNonceOffset = 25;
    private const int HelloNonceSize = 16;
    private const int HelloKeyLengthOffset = 41;
    private const int HelloKeyOffset = 43;
    private const int TagSize = 16;
    private const int MaximumPendingPackets = 1024;

    private static ReadOnlySpan<byte> HelloMagic => "5DNH"u8;
    private static ReadOnlySpan<byte> DataMagic => "5DNE"u8;
    private static ReadOnlySpan<byte> HelloContext => "5do-netplay-hello-v2"u8;

    private readonly INetplayTransport _inner;
    private readonly NetplaySecurityContext _context;
    private readonly bool _multi;
    private readonly byte[]? _preSharedKey;
    private readonly Dictionary<byte, PeerSession> _peers = [];
    private readonly byte[] _raw = new byte[1024];
    private readonly byte[] _sendBuffer = new byte[1024];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _disposed;

    /// <summary>Initializes an encrypted transport wrapper.</summary>
    /// <param name="inner">Underlying direct or lobby datagram transport.</param>
    /// <param name="context">Session and security context.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public EncryptedNetplayTransport(INetplayTransport inner, NetplaySecurityContext context)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(context);
        if (context.PreSharedKey is { Length: < 16 })
        {
            throw new ArgumentException("The pre-shared key must be at least 16 bytes.", nameof(context));
        }

        if (context.PlayerCount is < 2 or > NetplayOptions.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(context),
                context.PlayerCount,
                $"The netplay security context supports {2}-{NetplayOptions.MaximumPlayerCount} players.");
        }

        bool validLocalSlot = context.IsSpectator
            ? LobbyProtocol.IsSpectatorSlot(context.LocalSlot)
            : LobbyProtocol.IsPlayerSlot(context.LocalSlot, context.PlayerCount);
        if (!validLocalSlot)
        {
            throw new ArgumentException(
                context.IsSpectator
                    ? "A spectator must use an encoded spectator slot."
                    : "A player must use a slot inside the session player count.",
                nameof(context));
        }

        if (!LobbyProtocol.IsPlayerSlot(context.DefaultRemoteSlot, context.PlayerCount)
            || (!context.IsSpectator && context.DefaultRemoteSlot == context.LocalSlot)
            || (context.IsSpectator && context.DefaultRemoteSlot != 0))
        {
            throw new ArgumentException(
                "The default remote slot is not valid for the local slot and role.",
                nameof(context));
        }

        _inner = inner;
        _context = context with
        {
            PreSharedKey = context.PreSharedKey is null ? null : [.. context.PreSharedKey],
        };
        _multi = inner is IMultiPeerNetplayTransport;
        _preSharedKey = _context.PreSharedKey;
        if (inner is UdpNetplayTransport udp && !udp.HasRemote)
        {
            udp.SetNewRemoteValidator(IsValidNewRemoteHello);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<byte> Peers
    {
        get
        {
            var peers = new List<byte>();
            if (_inner is IMultiPeerNetplayTransport multi)
            {
                foreach (byte slot in multi.Peers)
                {
                    if (!peers.Contains(slot))
                    {
                        peers.Add(slot);
                    }
                }
            }

            foreach (byte slot in _peers.Keys)
            {
                if (!peers.Contains(slot))
                {
                    peers.Add(slot);
                }
            }

            if (peers.Count == 0 && _inner.HasRemote)
            {
                peers.Add(_context.DefaultRemoteSlot);
            }

            return peers;
        }
    }

    /// <inheritdoc />
    public bool HasRemote => _inner.HasRemote || _peers.Count > 0;

    /// <summary>Gets the security context.</summary>
    public NetplaySecurityContext Context => _context;

    /// <inheritdoc />
    public void Send(ReadOnlySpan<byte> packet)
    {
        SendTo(_context.DefaultRemoteSlot, packet);
    }

    /// <inheritdoc />
    public void SendTo(byte playerSlot, ReadOnlySpan<byte> packet)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (packet.Length > NetplayCodec.MaxPacketSize + 32)
        {
            throw new ArgumentOutOfRangeException(nameof(packet), "The netplay payload is too large.");
        }

        PeerSession peer = GetOrCreatePeer(playerSlot);
        EnsureHelloSent(peer, force: true);
        if (!peer.HandshakeComplete)
        {
            if (peer.Pending.Count < MaximumPendingPackets)
            {
                peer.Pending.Enqueue(packet.ToArray());
            }

            return;
        }

        EncryptAndSend(peer, packet);
    }

    /// <inheritdoc />
    public bool TryReceive(Span<byte> destination, out int length)
    {
        return TryReceiveFrom(destination, out length, out _);
    }

    /// <inheritdoc />
    public bool TryReceiveFrom(Span<byte> destination, out int length, out byte sourceSlot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        length = 0;
        sourceSlot = 0;
        for (var processed = 0; processed < 64; processed++)
        {
            int received;
            byte source;
            try
            {
                if (_inner is IMultiPeerNetplayTransport multi)
                {
                    if (!multi.TryReceiveFrom(_raw, out received, out source))
                    {
                        PumpHellos();
                        return false;
                    }
                }
                else
                {
                    if (!_inner.TryReceive(_raw, out received))
                    {
                        PumpHellos();
                        return false;
                    }

                    source = _context.DefaultRemoteSlot;
                }
            }
            catch (Exception exception) when (exception is SocketException
                or ObjectDisposedException
                or System.IO.IOException)
            {
                return false;
            }

            if (received <= 0 || received > _raw.Length)
            {
                continue;
            }

            ReadOnlySpan<byte> packet = _raw.AsSpan(0, received);
            if (packet.Length >= 6 && packet[..4].SequenceEqual(HelloMagic))
            {
                HandleHello(packet, source);
                continue;
            }

            if (packet.Length >= 16 && packet[..4].SequenceEqual(DataMagic))
            {
                if (TryDecryptData(packet, source, destination, out int plainLength))
                {
                    length = plainLength;
                    sourceSlot = source;
                    return true;
                }
            }

            // A plaintext 5DO netplay packet is ignored while encryption is required.
            // Both peers must opt into LanDebugPlaintext explicitly to use plaintext mode.
        }

        PumpHellos();
        return false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (PeerSession peer in _peers.Values)
        {
            peer.Dispose();
        }

        _peers.Clear();
        _inner.Dispose();
    }

    private PeerSession GetOrCreatePeer(byte remoteSlot)
    {
        if (_peers.TryGetValue(remoteSlot, out PeerSession? existing))
        {
            return existing;
        }

        var peer = new PeerSession(remoteSlot);
        _peers.Add(remoteSlot, peer);
        return peer;
    }

    private void EnsureHelloSent(PeerSession peer, bool force)
    {
        if (peer.HandshakeComplete)
        {
            return;
        }

        TimeSpan now = _clock.Elapsed;
        if (!force && peer.LastHelloSent != TimeSpan.MinValue && now - peer.LastHelloSent < TimeSpan.FromMilliseconds(100))
        {
            return;
        }

        peer.LastHelloSent = now;
        if (peer.Hello is null)
        {
            peer.Hello = BuildHello(peer);
        }

        SendRawTo(peer.RemoteSlot, peer.Hello);
    }

    private void PumpHellos()
    {
        TimeSpan now = _clock.Elapsed;
        foreach (PeerSession peer in _peers.Values)
        {
            if (!peer.HandshakeComplete
                && (peer.LastHelloSent == TimeSpan.MinValue
                    || now - peer.LastHelloSent >= TimeSpan.FromMilliseconds(100)))
            {
                EnsureHelloSent(peer, force: true);
            }
        }

        if (_multi && _inner is IMultiPeerNetplayTransport multi)
        {
            foreach (byte remoteSlot in multi.Peers)
            {
                if (!_peers.ContainsKey(remoteSlot))
                {
                    PeerSession peer = GetOrCreatePeer(remoteSlot);
                    EnsureHelloSent(peer, force: true);
                }
            }
        }
    }

    private byte[] BuildHello(PeerSession peer)
    {
        peer.LocalEcdh?.Dispose();
        peer.LocalEcdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] publicKey = peer.LocalEcdh.ExportSubjectPublicKeyInfo();
        byte[] nonce = RandomNumberGenerator.GetBytes(HelloNonceSize);
        int total = HelloKeyOffset + publicKey.Length + (_preSharedKey is null ? 0 : 32);
        var packet = new byte[total];
        HelloMagic.CopyTo(packet);
        packet[4] = ProtocolVersion;
        packet[5] = KindHello;
        packet[6] = _context.LocalSlot;
        packet[7] = (byte)(_preSharedKey is null ? 0 : FlagPreSharedKey);
        packet[8] = peer.RemoteSlot;
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(HelloSessionOffset), _context.SessionId);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(HelloContentHashOffset), _context.ContentHash);
        nonce.CopyTo(packet.AsSpan(HelloNonceOffset));
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(HelloKeyLengthOffset), (ushort)publicKey.Length);
        publicKey.CopyTo(packet.AsSpan(HelloKeyOffset));
        if (_preSharedKey is not null)
        {
            byte[] tagBytes = ComputeHelloTag(packet.AsSpan(0, total - 32));
            tagBytes.CopyTo(packet.AsSpan(total - 32));
        }

        return packet;
    }

    private byte[] ComputeHelloTag(ReadOnlySpan<byte> helloWithoutTag)
    {
        var message = new byte[HelloContext.Length + helloWithoutTag.Length];
        HelloContext.CopyTo(message);
        helloWithoutTag.CopyTo(message.AsSpan(HelloContext.Length));
        using var hmac = new HMACSHA256(_preSharedKey!);
        return hmac.ComputeHash(message);
    }

    private bool IsValidNewRemoteHello(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < HelloKeyOffset
            || !packet[..4].SequenceEqual(HelloMagic)
            || packet[4] != ProtocolVersion
            || packet[5] != KindHello
            || packet[6] != _context.DefaultRemoteSlot
            || (packet[7] & ~FlagPreSharedKey) != 0
            || packet[8] != _context.LocalSlot
            || BinaryPrimitives.ReadUInt64LittleEndian(packet[HelloSessionOffset..]) != _context.SessionId
            || BinaryPrimitives.ReadUInt64LittleEndian(packet[HelloContentHashOffset..]) != _context.ContentHash)
        {
            return false;
        }

        bool hasPsk = (packet[7] & FlagPreSharedKey) != 0;
        if (hasPsk != (_preSharedKey is not null))
        {
            return false;
        }

        if (_preSharedKey is not null)
        {
            if (packet.Length < HelloKeyOffset + 32)
            {
                return false;
            }

            byte[] expected = ComputeHelloTag(packet[..^32]);
            if (!CryptographicOperations.FixedTimeEquals(expected, packet[^32..]))
            {
                return false;
            }
        }

        int keyLength = BinaryPrimitives.ReadUInt16LittleEndian(packet[HelloKeyLengthOffset..]);
        int expectedLength = HelloKeyOffset + keyLength + (_preSharedKey is null ? 0 : 32);
        if (keyLength == 0 || keyLength > 256 || packet.Length != expectedLength)
        {
            return false;
        }

        try
        {
            using ECDiffieHellman peer = ECDiffieHellman.Create();
            peer.ImportSubjectPublicKeyInfo(packet.Slice(HelloKeyOffset, keyLength), out _);
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException
            or ArgumentException
            or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private void HandleHello(ReadOnlySpan<byte> packet, byte sourceSlot)
    {
        if (packet.Length < HelloKeyOffset
            || packet[4] != ProtocolVersion
            || packet[5] != KindHello
            || (packet[7] & ~FlagPreSharedKey) != 0
            || packet[6] != sourceSlot
            || packet[6] == _context.LocalSlot
            || packet[8] != _context.LocalSlot
            || BinaryPrimitives.ReadUInt64LittleEndian(packet[HelloSessionOffset..]) != _context.SessionId
            || BinaryPrimitives.ReadUInt64LittleEndian(packet[HelloContentHashOffset..]) != _context.ContentHash)
        {
            return;
        }

        bool hasPsk = (packet[7] & FlagPreSharedKey) != 0;
        if (hasPsk != (_preSharedKey is not null))
        {
            return;
        }

        if (_preSharedKey is not null)
        {
            if (packet.Length < HelloKeyOffset + 32)
            {
                return;
            }

            byte[] expected = ComputeHelloTag(packet[..^32]);
            if (!CryptographicOperations.FixedTimeEquals(expected, packet[^32..]))
            {
                return;
            }
        }

        int keyLength = BinaryPrimitives.ReadUInt16LittleEndian(packet[HelloKeyLengthOffset..]);
        int expectedLength = HelloKeyOffset + keyLength + (_preSharedKey is null ? 0 : 32);
        if (keyLength == 0 || keyLength > 256 || packet.Length != expectedLength)
        {
            return;
        }

        PeerSession peer = GetOrCreatePeer(sourceSlot);
        if (peer.HandshakeComplete)
        {
            return;
        }

        if (peer.Hello is null)
        {
            peer.Hello = BuildHello(peer);
        }

        if (peer.PeerHello is null)
        {
            byte[] peerHello = packet.ToArray();
            byte[] peerPublicKey = packet.Slice(HelloKeyOffset, keyLength).ToArray();
            try
            {
                peer.PeerHello = peerHello;
                peer.PeerPublicKey = peerPublicKey;
                DeriveKeys(peer);
            }
            catch (Exception exception) when (exception is CryptographicException
                or ArgumentException
                or PlatformNotSupportedException)
            {
                // Ignore malformed or unusable peer public keys so a bad hello cannot
                // fault the transport or permanently poison the handshake state.
                peer.PeerHello = null;
                peer.PeerPublicKey = null;
                peer.SendCipher?.Dispose();
                peer.SendCipher = null;
                peer.ReceiveCipher?.Dispose();
                peer.ReceiveCipher = null;
                return;
            }

            peer.LastHelloSent = _clock.Elapsed;
            SendRawTo(sourceSlot, peer.Hello);
            peer.HandshakeComplete = true;
            FlushPending(peer);
        }
    }

    private void DeriveKeys(PeerSession peer)
    {
        if (peer.LocalEcdh is null || peer.PeerPublicKey is null || peer.Hello is null || peer.PeerHello is null)
        {
            throw new InvalidOperationException("The handshake state is incomplete.");
        }

        using ECDiffieHellman peerEcdh = ECDiffieHellman.Create();
        peerEcdh.ImportSubjectPublicKeyInfo(peer.PeerPublicKey, out _);
        byte[] shared = peer.LocalEcdh.DeriveKeyMaterial(peerEcdh.PublicKey);
        byte[] first = _context.LocalSlot < peer.RemoteSlot ? peer.Hello : peer.PeerHello;
        byte[] second = _context.LocalSlot < peer.RemoteSlot ? peer.PeerHello : peer.Hello;
        var transcript = new byte[first.Length + second.Length];
        first.CopyTo(transcript, 0);
        second.CopyTo(transcript, first.Length);
        byte[] salt = SHA256.HashData(transcript);
        byte[] sendInfo = Encoding.UTF8.GetBytes(
            $"5do-netplay-v2 data {_context.LocalSlot}->{peer.RemoteSlot}");
        byte[] receiveInfo = Encoding.UTF8.GetBytes(
            $"5do-netplay-v2 data {peer.RemoteSlot}->{_context.LocalSlot}");
        byte[] sendKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, salt, sendInfo);
        byte[] receiveKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, salt, receiveInfo);
        peer.SendCipher = new AesGcm(sendKey, TagSize);
        peer.ReceiveCipher = new AesGcm(receiveKey, TagSize);
        CryptographicOperations.ZeroMemory(shared);
        CryptographicOperations.ZeroMemory(sendKey);
        CryptographicOperations.ZeroMemory(receiveKey);
    }

    private void FlushPending(PeerSession peer)
    {
        while (peer.Pending.Count > 0)
        {
            byte[] packet = peer.Pending.Dequeue();
            EncryptAndSend(peer, packet);
        }
    }

    private void EncryptAndSend(PeerSession peer, ReadOnlySpan<byte> plaintext)
    {
        if (peer.SendCipher is null)
        {
            return;
        }

        int length = 16 + plaintext.Length + TagSize;
        if (length > _sendBuffer.Length)
        {
            return;
        }

        ulong sequence = peer.SendSequence++;
        Span<byte> output = _sendBuffer.AsSpan(0, length);
        DataMagic.CopyTo(output);
        output[4] = ProtocolVersion;
        output[5] = KindData;
        output[6] = _context.LocalSlot;
        output[7] = 0;
        BinaryPrimitives.WriteUInt64LittleEndian(output[8..], sequence);
        Span<byte> ciphertext = output.Slice(16, plaintext.Length);
        Span<byte> tag = output.Slice(16 + plaintext.Length, TagSize);
        Span<byte> nonce = stackalloc byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce[4..], sequence);
        peer.SendCipher.Encrypt(nonce, plaintext, ciphertext, tag, output[..16]);
        SendRawTo(peer.RemoteSlot, output);
    }

    private bool TryDecryptData(
        ReadOnlySpan<byte> packet,
        byte sourceSlot,
        Span<byte> destination,
        out int length)
    {
        length = 0;
        if (packet[4] != ProtocolVersion
            || packet[5] != KindData
            || packet[6] != sourceSlot
            || packet[7] != 0
            || !_peers.TryGetValue(sourceSlot, out PeerSession? peer)
            || !peer.HandshakeComplete
            || peer.ReceiveCipher is null)
        {
            return false;
        }

        int cipherLength = packet.Length - 16 - TagSize;
        if (cipherLength <= 0 || cipherLength > destination.Length)
        {
            return false;
        }

        ulong sequence = BinaryPrimitives.ReadUInt64LittleEndian(packet[8..]);
        Span<byte> nonce = stackalloc byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce[4..], sequence);
        try
        {
            peer.ReceiveCipher.Decrypt(
                nonce,
                packet.Slice(16, cipherLength),
                packet.Slice(16 + cipherLength, TagSize),
                destination[..cipherLength],
                packet[..16]);
        }
        catch (CryptographicException)
        {
            return false;
        }

        if (!peer.Replay.Accept(sequence))
        {
            return false;
        }

        length = cipherLength;
        return true;
    }

    private void SendRawTo(byte playerSlot, ReadOnlySpan<byte> packet)
    {
        try
        {
            if (_inner is IMultiPeerNetplayTransport multi)
            {
                multi.SendTo(playerSlot, packet);
            }
            else
            {
                _inner.Send(packet);
            }
        }
        catch (Exception exception) when (exception is SocketException
            or ObjectDisposedException
            or InvalidOperationException
            or System.IO.IOException)
        {
            // Datagram loss is recovered by redundancy and the lockstep resend loop.
        }
    }

    private sealed class PeerSession : IDisposable
    {
        public PeerSession(byte remoteSlot)
        {
            RemoteSlot = remoteSlot;
        }

        public byte RemoteSlot { get; }

        public ECDiffieHellman? LocalEcdh { get; set; }

        public byte[]? Hello { get; set; }

        public byte[]? PeerHello { get; set; }

        public byte[]? PeerPublicKey { get; set; }

        public TimeSpan LastHelloSent { get; set; } = TimeSpan.MinValue;

        public bool HandshakeComplete { get; set; }

        public AesGcm? SendCipher { get; set; }

        public AesGcm? ReceiveCipher { get; set; }

        public ulong SendSequence { get; set; }

        public ReplayWindow Replay { get; } = new();

        public Queue<byte[]> Pending { get; } = new();

        public void Dispose()
        {
            LocalEcdh?.Dispose();
            SendCipher?.Dispose();
            ReceiveCipher?.Dispose();
        }
    }

    private sealed class ReplayWindow
    {
        private bool _initialized;
        private ulong _highest;
        private ulong _bitmap;

        public bool Accept(ulong sequence)
        {
            if (!_initialized)
            {
                _initialized = true;
                _highest = sequence;
                _bitmap = 1;
                return true;
            }

            if (sequence > _highest)
            {
                ulong shift = sequence - _highest;
                _bitmap = shift >= 64 ? 1UL : (_bitmap << (int)shift) | 1UL;
                _highest = sequence;
                return true;
            }

            ulong difference = _highest - sequence;
            if (difference >= 64)
            {
                return false;
            }

            ulong mask = 1UL << (int)difference;
            if ((_bitmap & mask) != 0)
            {
                return false;
            }

            _bitmap |= mask;
            return true;
        }
    }
}

/// <summary>Creates the transport security wrapper selected by the security context.</summary>
public static class NetplayTransportSecurity
{
    /// <summary>Wraps a transport unless explicit LAN-debug plaintext mode is selected.</summary>
    /// <param name="inner">Underlying transport.</param>
    /// <param name="context">Security context.</param>
    /// <returns>The encrypted wrapper or the original transport for explicit plaintext mode.</returns>
    public static INetplayTransport Wrap(INetplayTransport inner, NetplaySecurityContext context)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(context);
        return context.Mode == NetplaySecurityMode.LanDebugPlaintext
            ? inner
            : new EncryptedNetplayTransport(inner, context);
    }
}

/// <summary>Shared ECDH/HKDF helpers for the control channel and datagram transports.</summary>
internal static class NetplayCrypto
{
    public static byte[] ExportPublicKey(ECDiffieHellman keyPair)
    {
        ArgumentNullException.ThrowIfNull(keyPair);
        return keyPair.ExportSubjectPublicKeyInfo();
    }

    public static byte[] DeriveSharedSecret(ECDiffieHellman local, ReadOnlySpan<byte> remotePublicKey)
    {
        ArgumentNullException.ThrowIfNull(local);
        using ECDiffieHellman peer = ECDiffieHellman.Create();
        peer.ImportSubjectPublicKeyInfo(remotePublicKey, out _);
        return local.DeriveKeyMaterial(peer.PublicKey);
    }

    public static byte[] DeriveKey(byte[] sharedSecret, byte[] salt, string label)
    {
        byte[] info = Encoding.UTF8.GetBytes(label);
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, salt, info);
    }

    public static byte[] ComputeHmac(byte[] key, ReadOnlySpan<byte> data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(data.ToArray());
    }
}
