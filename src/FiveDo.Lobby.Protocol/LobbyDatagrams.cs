using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace FiveDo.Lobby.Protocol;

/// <summary>Kinds of datagrams exchanged with the lobby UDP endpoints.</summary>
public enum LobbyDatagramType : byte
{
    /// <summary>A client registers or refreshes its public UDP endpoint.</summary>
    Register = 1,

    /// <summary>The lobby acknowledges a registration.</summary>
    RegisterAck = 2,

    /// <summary>The lobby tells a client about a peer's public UDP endpoint.</summary>
    Peer = 3,

    /// <summary>A client punches a NAT mapping toward its peer.</summary>
    Punch = 4,

    /// <summary>A client registers with the UDP relay port.</summary>
    RelayHello = 5,

    /// <summary>The relay acknowledges a relay registration.</summary>
    RelayAck = 6,

    /// <summary>A client leaves the room.</summary>
    Bye = 7,

    /// <summary>A client refreshes a rendezvous registration.</summary>
    Keepalive = 8,
}

/// <summary>The requested transport path for a session.</summary>
public enum LobbyTransportMode : byte
{
    /// <summary>Try direct punching first and fall back to the relay.</summary>
    Auto = 0,

    /// <summary>Require a direct punched path.</summary>
    Direct = 1,

    /// <summary>Use the lobby UDP relay immediately.</summary>
    Relay = 2,
}

/// <summary>
/// A fixed-size authenticated lobby UDP message. Game traffic is never wrapped in this
/// type; only rendezvous, punch, relay-registration, and relay-data framing use lobby
/// control messages.
/// </summary>
/// <param name="Type">Datagram kind.</param>
/// <param name="Slot">Sending or receiving slot, including encoded spectator slots.</param>
/// <param name="RoomId">Opaque 64-bit room identifier.</param>
/// <param name="AuthTag">16-byte HMAC tag authenticating the datagram with the slot token.</param>
/// <param name="Nonce">Client replay nonce or relay punch nonce.</param>
/// <param name="PeerEndPoint">Peer public IPv4 endpoint, when known.</param>
/// <param name="RelayPort">UDP relay port, or zero when not applicable.</param>
/// <param name="Mode">Requested or negotiated transport path.</param>
/// <param name="PeerSlot">Slot owning <paramref name="PeerEndPoint"/>, when known.</param>
public readonly record struct LobbyDatagram(
    LobbyDatagramType Type,
    byte Slot,
    ulong RoomId,
    Guid AuthTag,
    ulong Nonce,
    IPEndPoint? PeerEndPoint,
    int RelayPort,
    LobbyTransportMode Mode,
    byte PeerSlot = 0);

/// <summary>
/// Encodes, authenticates, and validates the fixed lobby UDP datagram format.
/// </summary>
/// <remarks>
/// The version 2 format is 56 bytes and IPv4-only:
/// <code>
/// 0  magic "5DOL"
/// 4  version
/// 5  type
/// 6  slot
/// 7  mode
/// 8  room id (little-endian)
/// 16 client nonce (little-endian)
/// 24 hmac-sha256 tag (16 bytes, truncated)
/// 40 peer IPv4 address (network order)
/// 44 peer port (little-endian)
/// 46 relay port (little-endian)
/// 48 peer slot
/// 49 reserved (zero)
/// 50 reserved (zero)
/// 52 reserved (zero)
/// 56 end
/// </code>
/// The HMAC covers the complete 56-byte datagram with bytes 24-39 set to zero.
/// </remarks>
public static class LobbyDatagramCodec
{
    /// <summary>The encoded datagram size in bytes.</summary>
    public const int Size = 56;

    private const int TagOffset = 24;
    private const int TagLength = 16;

    /// <summary>Encodes an unsigned lobby datagram. The tag is preserved when supplied.</summary>
    /// <param name="destination">Destination span of at least <see cref="Size"/> bytes.</param>
    /// <param name="datagram">Datagram to encode.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">Thrown when the destination is too small or the endpoint is IPv6.</exception>
    public static int Encode(Span<byte> destination, in LobbyDatagram datagram)
    {
        if (destination.Length < Size)
        {
            throw new ArgumentException($"The destination needs at least {Size} bytes.", nameof(destination));
        }

        byte typeValue = (byte)datagram.Type;
        if (typeValue is < (byte)LobbyDatagramType.Register or > (byte)LobbyDatagramType.Keepalive)
        {
            throw new ArgumentException("The lobby datagram type is not recognized.", nameof(datagram));
        }

        byte modeValue = (byte)datagram.Mode;
        if (modeValue > (byte)LobbyTransportMode.Relay)
        {
            throw new ArgumentException("The lobby transport mode is not recognized.", nameof(datagram));
        }

        if (datagram.RelayPort is < 0 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(datagram), "The relay port is out of range.");
        }

        byte[] peerAddress = new byte[4];
        var peerPort = 0;
        if (datagram.PeerEndPoint is { } peer)
        {
            if (peer.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new ArgumentException("The lobby datagram supports IPv4 endpoints only.", nameof(datagram));
            }

            peer.Address.GetAddressBytes().CopyTo(peerAddress, 0);
            peerPort = peer.Port;
        }

        destination[..Size].Clear();
        LobbyProtocol.DatagramMagic.CopyTo(destination);
        destination[4] = LobbyProtocol.Version;
        destination[5] = (byte)datagram.Type;
        destination[6] = datagram.Slot;
        destination[7] = (byte)datagram.Mode;
        BinaryPrimitives.WriteUInt64LittleEndian(destination[8..], datagram.RoomId);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[16..], datagram.Nonce);
        _ = datagram.AuthTag.TryWriteBytes(destination.Slice(TagOffset, TagLength));
        peerAddress.CopyTo(destination[40..44]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[44..], (ushort)peerPort);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[46..], (ushort)datagram.RelayPort);
        destination[48] = datagram.PeerSlot;
        return Size;
    }

    /// <summary>Attempts to decode an unsigned lobby datagram.</summary>
    /// <param name="packet">Candidate datagram.</param>
    /// <param name="datagram">Decoded datagram.</param>
    /// <returns><see langword="true"/> when the packet is a valid lobby datagram.</returns>
    public static bool TryDecode(ReadOnlySpan<byte> packet, out LobbyDatagram datagram)
    {
        datagram = default;
        if (!IsLobbyDatagram(packet) || packet.Length != Size)
        {
            return false;
        }

        if (packet[5] is < (byte)LobbyDatagramType.Register or > (byte)LobbyDatagramType.Keepalive
            || packet[7] is > (byte)LobbyTransportMode.Relay
            || packet[49] != 0
            || packet[50] != 0
            || packet[51] != 0
            || packet[52] != 0
            || packet[53] != 0
            || packet[54] != 0
            || packet[55] != 0)
        {
            return false;
        }

        var type = (LobbyDatagramType)packet[5];
        var mode = (LobbyTransportMode)packet[7];
        var roomId = BinaryPrimitives.ReadUInt64LittleEndian(packet[8..]);
        var nonce = BinaryPrimitives.ReadUInt64LittleEndian(packet[16..]);
        var tag = new Guid(packet.Slice(TagOffset, TagLength));
        var peerAddress = packet.Slice(40, 4);
        var peerPort = BinaryPrimitives.ReadUInt16LittleEndian(packet[44..]);
        var relayPort = BinaryPrimitives.ReadUInt16LittleEndian(packet[46..]);
        IPEndPoint? peerEndPoint = null;
        if (peerPort != 0)
        {
            peerEndPoint = new IPEndPoint(new IPAddress(peerAddress), peerPort);
        }

        datagram = new LobbyDatagram(
            type,
            packet[6],
            roomId,
            tag,
            nonce,
            peerEndPoint,
            relayPort,
            mode,
            packet[48]);
        return true;
    }

    /// <summary>Signs an encoded datagram in place with the slot token.</summary>
    /// <param name="packet">Encoded 56-byte datagram.</param>
    /// <param name="token">Room slot token.</param>
    /// <returns><see langword="true"/> when the packet was signed.</returns>
    public static bool TrySign(Span<byte> packet, Guid token)
    {
        if (packet.Length != Size || token == Guid.Empty)
        {
            return false;
        }

        packet.Slice(TagOffset, TagLength).Clear();
        Guid tag = ComputeTag(packet[..Size], token);
        _ = tag.TryWriteBytes(packet.Slice(TagOffset, TagLength));
        return true;
    }

    /// <summary>Verifies the HMAC tag of an encoded datagram.</summary>
    /// <param name="packet">Encoded 56-byte datagram.</param>
    /// <param name="token">Room slot token.</param>
    /// <returns><see langword="true"/> when the tag is valid.</returns>
    public static bool VerifyTag(ReadOnlySpan<byte> packet, Guid token)
    {
        if (packet.Length != Size || token == Guid.Empty)
        {
            return false;
        }

        Span<byte> expected = stackalloc byte[TagLength];
        _ = ComputeTag(packet, token).TryWriteBytes(expected);
        return CryptographicOperations.FixedTimeEquals(expected, packet.Slice(TagOffset, TagLength));
    }

    /// <summary>Checks whether a packet starts with the lobby magic and version.</summary>
    /// <param name="packet">Candidate datagram.</param>
    /// <returns><see langword="true"/> when the header is a lobby header.</returns>
    public static bool IsLobbyDatagram(ReadOnlySpan<byte> packet)
    {
        return packet.Length >= 6
            && packet[..4].SequenceEqual(LobbyProtocol.DatagramMagic)
            && packet[4] == LobbyProtocol.Version;
    }

    private static Guid ComputeTag(ReadOnlySpan<byte> packet, Guid token)
    {
        Span<byte> key = stackalloc byte[16];
        _ = token.TryWriteBytes(key);
        Span<byte> copy = stackalloc byte[Size];
        packet[..Size].CopyTo(copy);
        copy.Slice(TagOffset, TagLength).Clear();
        using var hmac = new HMACSHA256(key.ToArray());
        Span<byte> hash = stackalloc byte[32];
        _ = hmac.TryComputeHash(copy, hash, out _);
        return new Guid(hash[..TagLength]);
    }
}

/// <summary>
/// Wraps relayed game datagrams with the sender slot so host clients can identify which
/// leaf sent a packet even when all relay traffic arrives from the relay endpoint.
/// </summary>
/// <remarks>
/// The emulator payload remains opaque. The wrapper is eight bytes:
/// <c>"5DOR"</c>, version, sender slot, two reserved zero bytes.
/// </remarks>
public static class LobbyRelayData
{
    /// <summary>The wrapper size in bytes.</summary>
    public const int HeaderSize = 8;

    /// <summary>Checks whether a datagram carries the relay-data wrapper.</summary>
    /// <param name="packet">Candidate datagram.</param>
    /// <returns><see langword="true"/> when the header matches.</returns>
    public static bool IsWrapped(ReadOnlySpan<byte> packet)
    {
        return packet.Length >= HeaderSize
            && packet[..4].SequenceEqual(LobbyProtocol.RelayDataMagic)
            && packet[4] == LobbyProtocol.Version;
    }

    /// <summary>Wraps a game payload with its sender slot.</summary>
    /// <param name="destination">Destination span of at least 8 + payload length bytes.</param>
    /// <param name="senderSlot">Relay sender slot.</param>
    /// <param name="payload">Opaque game payload.</param>
    /// <returns>The number of bytes written.</returns>
    public static int Wrap(Span<byte> destination, byte senderSlot, ReadOnlySpan<byte> payload)
    {
        int length = HeaderSize + payload.Length;
        if (destination.Length < length)
        {
            throw new ArgumentException(
                $"The destination needs at least {length} bytes.",
                nameof(destination));
        }

        destination[..HeaderSize].Clear();
        LobbyProtocol.RelayDataMagic.CopyTo(destination);
        destination[4] = LobbyProtocol.Version;
        destination[5] = senderSlot;
        payload.CopyTo(destination[HeaderSize..]);
        return length;
    }

    /// <summary>Unwraps a relayed game payload.</summary>
    /// <param name="packet">Candidate wrapped datagram.</param>
    /// <param name="senderSlot">Decoded sender slot.</param>
    /// <param name="payload">Opaque payload without the header.</param>
    /// <returns><see langword="true"/> when the datagram was wrapped.</returns>
    public static bool TryUnwrap(ReadOnlySpan<byte> packet, out byte senderSlot, out ReadOnlySpan<byte> payload)
    {
        senderSlot = 0;
        payload = default;
        if (!IsWrapped(packet) || packet[6] != 0 || packet[7] != 0)
        {
            return false;
        }

        senderSlot = packet[5];
        payload = packet[HeaderSize..];
        return true;
    }
}
