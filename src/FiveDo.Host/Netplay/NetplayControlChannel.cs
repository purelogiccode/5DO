using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace FiveDo.Host.Netplay;

/// <summary>Options for the encrypted TCP control channel handshake.</summary>
public sealed record NetplayChannelOptions
{
    /// <summary>Gets the selected encryption mode.</summary>
    public NetplaySecurityMode Mode { get; init; } = NetplaySecurityMode.Encrypted;

    /// <summary>Gets the optional pre-shared secret from the TLS lobby response.</summary>
    public byte[]? PreSharedKey { get; init; }

    /// <summary>Gets whether the endpoint acts as the session host.</summary>
    public bool IsHost { get; init; }
}

/// <summary>
/// A reliable TCP listener for netplay control messages and state transfer.
/// </summary>
/// <remarks>
/// The listener stays open across reconnects. Each accepted connection performs an ECDH
/// handshake (optionally authenticated with a pre-shared room secret) before accepting
/// framed control payloads. The framing header carries a four-byte magic, version 2,
/// one reserved byte, and a little-endian payload length.
/// </remarks>
public sealed class NetplayControlListener : IDisposable
{
    private readonly TcpListener _listener;
    private bool _disposed;

    /// <summary>Starts a listener on the requested IPv4 port.</summary>
    /// <param name="port">Port to bind, or zero for an ephemeral port.</param>
    /// <param name="bindAddress">Bind address. Defaults to all IPv4 interfaces.</param>
    public NetplayControlListener(int port, IPAddress? bindAddress = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        bindAddress ??= IPAddress.Any;
        _listener = new TcpListener(bindAddress, port);
        _listener.Start();
    }

    /// <summary>Gets the bound local endpoint.</summary>
    public IPEndPoint LocalEndPoint => (IPEndPoint)_listener.LocalEndpoint;

    /// <summary>Accepts one joining peer and completes the encrypted channel handshake.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="options">Optional channel security options.</param>
    /// <returns>The accepted secured control channel.</returns>
    public async Task<NetplayControlChannel> AcceptAsync(
        CancellationToken cancellationToken,
        NetplayChannelOptions? options = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
        client.NoDelay = true;
        try
        {
            NetplayChannelOptions effective = (options ?? new NetplayChannelOptions()) with { IsHost = true };
            return await NetplayControlChannel
                .CreateSecuredAsync(client, effective, localSlot: 0, peerSlot: 1, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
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
        _listener.Stop();
    }
}

/// <summary>
/// A framed TCP connection used for netplay control and compressed state transfer.
/// </summary>
/// <remarks>
/// Version 2 performs an authenticated ECDH handshake and then wraps every control payload
/// in AES-256-GCM with a monotonic sequence number. A handshake mode mismatch refuses to
/// downgrade. Explicit <see cref="NetplaySecurityMode.LanDebugPlaintext"/> frames are
/// accepted only when both peers negotiated that opt-out.
/// </remarks>
public sealed class NetplayControlChannel : IDisposable
{
    private const uint Magic = 0x434E4435; // "5DNC" in little-endian byte order.
    private const byte Version = 2;
    private const int HeaderSize = 10;
    private const int MaximumWirePayload = NetplayControlCodec.MaxMessageSize + 64;
    private const byte HandshakeHello = 0xF0;
    private const byte EncryptedPayload = 0xF1;
    private const byte PlaintextPayload = 0xF2;
    private const byte FlagEncrypted = 0x01;
    private const byte FlagPreSharedKey = 0x02;
    private const int HandshakeFixedSize = 22;
    private const int TagSize = 16;
    private static ReadOnlySpan<byte> HandshakeContext => "5do-control-hello-v2"u8;

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly NetplaySecurityMode _mode;
    private readonly AesGcm? _sendCipher;
    private readonly AesGcm? _receiveCipher;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private ulong _sendSequence;
    private ulong _receiveSequence;
    private bool _disposed;

    private NetplayControlChannel(
        TcpClient client,
        NetworkStream stream,
        NetplaySecurityMode mode,
        AesGcm? sendCipher,
        AesGcm? receiveCipher,
        byte localSlot,
        byte peerSlot)
    {
        _client = client;
        _stream = stream;
        _mode = mode;
        _sendCipher = sendCipher;
        _receiveCipher = receiveCipher;
        LocalSlot = localSlot;
        PeerSlot = peerSlot;
    }

    /// <summary>Gets the local logical slot assigned to this channel.</summary>
    [SuppressMessage(
        "ReSharper",
        "UnusedAutoPropertyAccessor.Global",
        Justification = "Part of the public control-channel descriptor for callers and diagnostics.")]
    public byte LocalSlot { get; }

    /// <summary>Gets the paired remote logical slot.</summary>
    public byte PeerSlot { get; }

    /// <summary>Gets whether the underlying TCP connection is still usable.</summary>
    public bool Connected => !_disposed && _client.Connected;

    /// <summary>Gets the negotiated channel security mode.</summary>
    public NetplaySecurityMode Mode => _mode;

    /// <summary>Connects to a hosting peer and completes the encrypted channel handshake.</summary>
    /// <param name="host">Host name or address.</param>
    /// <param name="port">Host control port.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="options">Optional channel security options.</param>
    /// <returns>The connected and secured control channel.</returns>
    public static async Task<NetplayControlChannel> ConnectAsync(
        string host,
        int port,
        CancellationToken cancellationToken,
        NetplayChannelOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        var client = new TcpClient
        {
            NoDelay = true,
        };
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            NetplayChannelOptions effective = (options ?? new NetplayChannelOptions()) with { IsHost = false };
            return await CreateSecuredAsync(client, effective, localSlot: 1, peerSlot: 0, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal static async Task<NetplayControlChannel> CreateSecuredAsync(
        TcpClient client,
        NetplayChannelOptions options,
        byte localSlot,
        byte peerSlot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        if (options.PreSharedKey is { Length: < 16 })
        {
            throw new ArgumentException("The pre-shared key must be at least 16 bytes.", nameof(options));
        }

        NetworkStream stream = client.GetStream();
        using ECDiffieHellman localKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] localPublic = localKey.ExportSubjectPublicKeyInfo();
        byte[] localNonce = RandomNumberGenerator.GetBytes(16);
        byte[] localHello = BuildHello(options, localPublic, localNonce);
        await WriteFrameAsync(stream, localHello, cancellationToken).ConfigureAwait(false);
        byte[]? peerHello = await ReadFrameAsync(stream, cancellationToken).ConfigureAwait(false);
        if (peerHello is null)
        {
            throw new EndOfStreamException("The peer closed during the control-channel handshake.");
        }

        ParsedHello parsed = ParseAndVerifyHello(peerHello, options);
        byte[] sharedSecret;
        try
        {
            sharedSecret = NetplayCrypto.DeriveSharedSecret(localKey, parsed.PublicKey);
        }
        catch (Exception exception) when (exception is CryptographicException
            or ArgumentException
            or PlatformNotSupportedException)
        {
            throw new InvalidDataException(
                "The peer control-channel handshake public key is not usable.",
                exception);
        }

        byte[] hostHello = options.IsHost ? localHello : peerHello;
        byte[] joinHello = options.IsHost ? peerHello : localHello;
        var transcript = new byte[hostHello.Length + joinHello.Length];
        hostHello.CopyTo(transcript, 0);
        joinHello.CopyTo(transcript, hostHello.Length);
        byte[] salt = SHA256.HashData(transcript);
        byte[] hostToJoinKey = NetplayCrypto.DeriveKey(sharedSecret, salt, "5do-control-v2 host->join");
        byte[] joinToHostKey = NetplayCrypto.DeriveKey(sharedSecret, salt, "5do-control-v2 join->host");
        CryptographicOperations.ZeroMemory(sharedSecret);
        byte[] sendKey = options.IsHost ? hostToJoinKey : joinToHostKey;
        byte[] receiveKey = options.IsHost ? joinToHostKey : hostToJoinKey;
        AesGcm? sendCipher = null;
        AesGcm? receiveCipher = null;
        if (options.Mode == NetplaySecurityMode.Encrypted)
        {
            sendCipher = new AesGcm(sendKey, TagSize);
            receiveCipher = new AesGcm(receiveKey, TagSize);
        }

        CryptographicOperations.ZeroMemory(hostToJoinKey);
        CryptographicOperations.ZeroMemory(joinToHostKey);
        return new NetplayControlChannel(
            client,
            stream,
            options.Mode,
            sendCipher,
            receiveCipher,
            localSlot,
            peerSlot);
    }

    /// <summary>Sends one encrypted control payload.</summary>
    /// <param name="payload">Payload bytes, starting with a message-type byte.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the payload is written.</returns>
    public async Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (payload.Length is <= 0 or > NetplayControlCodec.MaxMessageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(payload),
                $"A control payload must be 1-{NetplayControlCodec.MaxMessageSize} bytes.");
        }

        await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            byte[] wire;
            if (_mode == NetplaySecurityMode.Encrypted)
            {
                wire = new byte[1 + 8 + payload.Length + TagSize];
                wire[0] = EncryptedPayload;
                ulong sequence = _sendSequence++;
                BinaryPrimitives.WriteUInt64LittleEndian(wire.AsSpan(1), sequence);
                Span<byte> nonce = stackalloc byte[12];
                BinaryPrimitives.WriteUInt64LittleEndian(nonce[4..], sequence);
                _sendCipher!.Encrypt(
                    nonce,
                    payload.Span,
                    wire.AsSpan(9, payload.Length),
                    wire.AsSpan(9 + payload.Length, TagSize),
                    wire.AsSpan(0, 9));
            }
            else
            {
                wire = new byte[1 + payload.Length];
                wire[0] = PlaintextPayload;
                payload.Span.CopyTo(wire.AsSpan(1));
            }

            await WriteFrameAsync(_stream, wire, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _sendGate.Release();
        }
    }

    /// <summary>Receives one decrypted control payload.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The payload, or <see langword="null"/> on a clean end of stream.</returns>
    public async Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        byte[]? wire = await ReadFrameAsync(_stream, cancellationToken).ConfigureAwait(false);
        if (wire is null)
        {
            return null;
        }

        if (wire.Length == 0)
        {
            throw new InvalidDataException("The netplay control frame is empty.");
        }

        if (wire[0] == EncryptedPayload)
        {
            if (_mode != NetplaySecurityMode.Encrypted || _receiveCipher is null)
            {
                throw new InvalidDataException(
                    "The peer sent an encrypted control frame after a plaintext LAN-debug handshake.");
            }

            if (wire.Length < 1 + 8 + TagSize)
            {
                throw new InvalidDataException("The encrypted netplay control frame is truncated.");
            }

            ulong sequence = BinaryPrimitives.ReadUInt64LittleEndian(wire.AsSpan(1));
            if (sequence != _receiveSequence)
            {
                throw new InvalidDataException("The netplay control frame sequence is out of order.");
            }

            int cipherLength = wire.Length - 9 - TagSize;
            if (cipherLength is <= 0 or > NetplayControlCodec.MaxMessageSize)
            {
                throw new InvalidDataException($"Invalid netplay control payload length {cipherLength}.");
            }

            var plaintext = new byte[cipherLength];
            Span<byte> nonce = stackalloc byte[12];
            BinaryPrimitives.WriteUInt64LittleEndian(nonce[4..], sequence);
            try
            {
                _receiveCipher.Decrypt(
                    nonce,
                    wire.AsSpan(9, cipherLength),
                    wire.AsSpan(9 + cipherLength, TagSize),
                    plaintext,
                    wire.AsSpan(0, 9));
            }
            catch (CryptographicException exception)
            {
                throw new InvalidDataException("The netplay control frame failed authentication.", exception);
            }

            _receiveSequence++;
            return plaintext;
        }

        if (wire[0] == PlaintextPayload)
        {
            if (_mode != NetplaySecurityMode.LanDebugPlaintext)
            {
                throw new InvalidDataException(
                    "The peer attempted a plaintext downgrade of the encrypted control channel.");
            }

            if (wire.Length - 1 is <= 0 or > NetplayControlCodec.MaxMessageSize)
            {
                throw new InvalidDataException("Invalid plaintext netplay control payload length.");
            }

            return wire.AsSpan(1).ToArray();
        }

        throw new InvalidDataException("The netplay control payload is not encrypted or negotiated as plaintext.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sendCipher?.Dispose();
        _receiveCipher?.Dispose();
        _sendGate.Dispose();
        _stream.Dispose();
        _client.Dispose();
    }

    private static byte[] BuildHello(
        NetplayChannelOptions options,
        byte[] publicKey,
        byte[] nonce)
    {
        int tagLength = options.PreSharedKey is null ? 0 : 32;
        var payload = new byte[HandshakeFixedSize + publicKey.Length + tagLength];
        payload[0] = HandshakeHello;
        payload[1] = (byte)(options.IsHost ? 1 : 0);
        payload[2] = (byte)((options.Mode == NetplaySecurityMode.Encrypted ? FlagEncrypted : 0)
            | (options.PreSharedKey is null ? 0 : FlagPreSharedKey));
        payload[3] = 0;
        nonce.CopyTo(payload.AsSpan(4, 16));
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20, 2), (ushort)publicKey.Length);
        publicKey.CopyTo(payload.AsSpan(HandshakeFixedSize));
        if (options.PreSharedKey is not null)
        {
            byte[] tag = ComputeHandshakeTag(options.PreSharedKey, payload.AsSpan(0, payload.Length - 32));
            tag.CopyTo(payload.AsSpan(payload.Length - 32));
        }

        return payload;
    }

    private static ParsedHello ParseAndVerifyHello(byte[] payload, NetplayChannelOptions options)
    {
        if (payload.Length < HandshakeFixedSize
            || payload[0] != HandshakeHello
            || payload[3] != 0
            || (payload[2] & ~(FlagEncrypted | FlagPreSharedKey)) != 0
            || payload[1] > 1
            || payload[1] == (options.IsHost ? 1 : 0))
        {
            throw new InvalidDataException("The peer control-channel handshake is invalid or has the wrong role.");
        }

        bool encrypted = (payload[2] & FlagEncrypted) != 0;
        bool expectedEncrypted = options.Mode == NetplaySecurityMode.Encrypted;
        if (encrypted != expectedEncrypted)
        {
            throw new InvalidDataException(
                "The control-channel encryption policy does not match; refusing a downgrade.");
        }

        bool hasPsk = (payload[2] & FlagPreSharedKey) != 0;
        if (hasPsk != (options.PreSharedKey is not null))
        {
            throw new InvalidDataException("The control-channel pre-shared authentication mode does not match.");
        }

        if (options.PreSharedKey is not null)
        {
            if (payload.Length < HandshakeFixedSize + 32)
            {
                throw new InvalidDataException("The authenticated control-channel handshake is truncated.");
            }

            byte[] expected = ComputeHandshakeTag(options.PreSharedKey, payload.AsSpan(0, payload.Length - 32));
            if (!CryptographicOperations.FixedTimeEquals(expected, payload.AsSpan(payload.Length - 32)))
            {
                throw new InvalidDataException("The control-channel pre-shared authentication tag is invalid.");
            }
        }

        int keyLength = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(20, 2));
        int expectedLength = HandshakeFixedSize + keyLength + (hasPsk ? 32 : 0);
        if (keyLength is 0 or > 256 || payload.Length != expectedLength)
        {
            throw new InvalidDataException("The control-channel handshake public key is malformed.");
        }

        return new ParsedHello(payload.AsSpan(HandshakeFixedSize, keyLength).ToArray());
    }

    private static byte[] ComputeHandshakeTag(byte[] key, ReadOnlySpan<byte> helloWithoutTag)
    {
        var message = new byte[HandshakeContext.Length + helloWithoutTag.Length];
        HandshakeContext.CopyTo(message);
        helloWithoutTag.CopyTo(message.AsSpan(HandshakeContext.Length));
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(message);
    }

    private static async Task WriteFrameAsync(
        NetworkStream stream,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken)
    {
        var header = new byte[HeaderSize];
        BinaryPrimitives.WriteUInt32LittleEndian(header, Magic);
        header[4] = Version;
        header[5] = 0;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(6), payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]?> ReadFrameAsync(
        NetworkStream stream,
        CancellationToken cancellationToken)
    {
        var header = new byte[HeaderSize];
        int read = await ReadExactAsync(stream, header, allowCleanEnd: true, cancellationToken)
            .ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Magic
            || header[4] != Version
            || header[5] != 0)
        {
            throw new InvalidDataException("The netplay control header is not recognized.");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(6));
        if (length is <= 0 or > MaximumWirePayload)
        {
            throw new InvalidDataException($"Invalid netplay control payload length {length}.");
        }

        var payload = new byte[length];
        _ = await ReadExactAsync(stream, payload, allowCleanEnd: false, cancellationToken)
            .ConfigureAwait(false);
        return payload;
    }

    private static async Task<int> ReadExactAsync(
        NetworkStream stream,
        Memory<byte> destination,
        bool allowCleanEnd,
        CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < destination.Length)
        {
            var read = await stream
                .ReadAsync(destination[total..], cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                if (total == 0 && allowCleanEnd)
                {
                    return 0;
                }

                throw new EndOfStreamException("The netplay control channel closed mid-message.");
            }

            total += read;
        }

        return total;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private readonly record struct ParsedHello(byte[] PublicKey);
}
