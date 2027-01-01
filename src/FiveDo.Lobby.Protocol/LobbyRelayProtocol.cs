using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace FiveDo.Lobby.Protocol;

/// <summary>
/// Challenge-response pre-handshake for the TCP control relay.
/// </summary>
/// <remarks>
/// The relay sends a fresh 24-byte challenge when a connection is accepted. The client
/// proves knowledge of its slot token with HMAC-SHA-256 over the challenge, room id, and
/// slot; the bearer token itself never crosses the relay. After pairing, both sides
/// receive a 16-byte preamble carrying their local slot and the paired peer slot.
/// </remarks>
public static class LobbyRelayProtocol
{
    /// <summary>The size of the relay-to-client challenge packet.</summary>
    public const int ChallengeSize = 24;

    /// <summary>The size of the client-to-relay proof packet.</summary>
    public const int ConnectSize = 48;

    /// <summary>The size of the relay-to-client paired preamble.</summary>
    public const int PairedSize = 16;

    /// <summary>The length of the challenge nonce.</summary>
    public const int ChallengeNonceSize = 16;

    private const byte KindChallenge = 1;
    private const byte KindProof = 2;
    private const byte KindPaired = 3;
    private static ReadOnlySpan<byte> ProofContext => "5DO-relay-proof-v2"u8;

    /// <summary>Encodes a relay challenge packet.</summary>
    /// <param name="destination">Destination span of at least <see cref="ChallengeSize"/> bytes.</param>
    /// <param name="nonce">Fresh 16-byte challenge nonce.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">Thrown when the buffer is too small or the nonce has the wrong size.</exception>
    public static int EncodeChallenge(Span<byte> destination, ReadOnlySpan<byte> nonce)
    {
        if (destination.Length < ChallengeSize)
        {
            throw new ArgumentException(
                $"The destination needs at least {ChallengeSize} bytes.",
                nameof(destination));
        }

        if (nonce.Length != ChallengeNonceSize)
        {
            throw new ArgumentException(
                $"The challenge nonce must be {ChallengeNonceSize} bytes.",
                nameof(nonce));
        }

        destination[..ChallengeSize].Clear();
        LobbyProtocol.RelayConnectMagic.CopyTo(destination);
        destination[4] = LobbyProtocol.Version;
        destination[5] = KindChallenge;
        nonce.CopyTo(destination[8..24]);
        return ChallengeSize;
    }

    /// <summary>Decodes a relay challenge packet.</summary>
    /// <param name="packet">Candidate packet.</param>
    /// <param name="nonce">Decoded 16-byte challenge nonce.</param>
    /// <returns><see langword="true"/> when the challenge is valid.</returns>
    public static bool TryDecodeChallenge(ReadOnlySpan<byte> packet, out ReadOnlyMemory<byte> nonce)
    {
        nonce = default;
        if (packet.Length != ChallengeSize
            || !packet[..4].SequenceEqual(LobbyProtocol.RelayConnectMagic)
            || packet[4] != LobbyProtocol.Version
            || packet[5] != KindChallenge
            || packet[6] != 0
            || packet[7] != 0)
        {
            return false;
        }

        nonce = packet.Slice(8, ChallengeNonceSize).ToArray();
        return true;
    }

    /// <summary>Encodes a client challenge response proving the slot token.</summary>
    /// <param name="destination">Destination span of at least <see cref="ConnectSize"/> bytes.</param>
    /// <param name="roomId">Opaque room identifier.</param>
    /// <param name="slot">Authenticated slot.</param>
    /// <param name="token">Slot token.</param>
    /// <param name="nonce">Challenge nonce received from the relay.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">Thrown when the buffer is too small or the nonce has the wrong size.</exception>
    public static int EncodeConnectProof(
        Span<byte> destination,
        ulong roomId,
        byte slot,
        Guid token,
        ReadOnlySpan<byte> nonce)
    {
        if (destination.Length < ConnectSize)
        {
            throw new ArgumentException(
                $"The destination needs at least {ConnectSize} bytes.",
                nameof(destination));
        }

        if (nonce.Length != ChallengeNonceSize)
        {
            throw new ArgumentException(
                $"The challenge nonce must be {ChallengeNonceSize} bytes.",
                nameof(nonce));
        }

        if (token == Guid.Empty)
        {
            throw new ArgumentException("The slot token must not be empty.", nameof(token));
        }

        if (!LobbyProtocol.IsValidSlot(
                slot,
                LobbyProtocol.MaximumPlayerSlots,
                LobbyProtocol.MaximumSpectatorSlots))
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "The slot is not valid for a room.");
        }

        destination[..ConnectSize].Clear();
        LobbyProtocol.RelayConnectMagic.CopyTo(destination);
        destination[4] = LobbyProtocol.Version;
        destination[5] = KindProof;
        destination[6] = slot;
        destination[7] = 0;
        BinaryPrimitives.WriteUInt64LittleEndian(destination[8..16], roomId);
        Span<byte> tag = destination.Slice(16, 32);
        ComputeProof(token, nonce, roomId, slot, tag);
        return ConnectSize;
    }

    /// <summary>Decodes a client proof packet and verifies it against the slot token.</summary>
    /// <param name="packet">Candidate proof packet.</param>
    /// <param name="token">Expected slot token.</param>
    /// <param name="nonce">Challenge nonce the relay sent.</param>
    /// <param name="roomId">Decoded room identifier.</param>
    /// <param name="slot">Decoded slot value.</param>
    /// <returns><see langword="true"/> when the proof is valid.</returns>
    public static bool TryVerifyConnectProof(
        ReadOnlySpan<byte> packet,
        Guid token,
        ReadOnlySpan<byte> nonce,
        out ulong roomId,
        out byte slot)
    {
        roomId = 0;
        slot = 0;
        if (packet.Length != ConnectSize
            || nonce.Length != ChallengeNonceSize
            || token == Guid.Empty
            || !packet[..4].SequenceEqual(LobbyProtocol.RelayConnectMagic)
            || packet[4] != LobbyProtocol.Version
            || packet[5] != KindProof
            || packet[7] != 0
            || !LobbyProtocol.IsValidSlot(
                packet[6],
                LobbyProtocol.MaximumPlayerSlots,
                LobbyProtocol.MaximumSpectatorSlots))
        {
            return false;
        }

        slot = packet[6];
        roomId = BinaryPrimitives.ReadUInt64LittleEndian(packet[8..16]);
        if (roomId == 0)
        {
            return false;
        }

        Span<byte> expected = stackalloc byte[32];
        ComputeProof(token, nonce, roomId, slot, expected);
        return CryptographicOperations.FixedTimeEquals(expected, packet.Slice(16, 32));
    }

    /// <summary>Encodes the paired preamble sent to each peer.</summary>
    /// <param name="destination">Destination span of at least <see cref="PairedSize"/> bytes.</param>
    /// <param name="localSlot">The receiving connection's slot.</param>
    /// <param name="peerSlot">The paired peer's slot.</param>
    /// <returns>The number of bytes written.</returns>
    public static int EncodePaired(Span<byte> destination, byte localSlot, byte peerSlot)
    {
        if (destination.Length < PairedSize)
        {
            throw new ArgumentException(
                $"The destination needs at least {PairedSize} bytes.",
                nameof(destination));
        }

        destination[..PairedSize].Clear();
        LobbyProtocol.RelayPairedMagic.CopyTo(destination);
        destination[4] = LobbyProtocol.Version;
        destination[5] = KindPaired;
        destination[6] = localSlot;
        destination[7] = peerSlot;
        return PairedSize;
    }

    /// <summary>Decodes the paired preamble.</summary>
    /// <param name="packet">Candidate preamble.</param>
    /// <param name="localSlot">The local slot assigned by the preamble.</param>
    /// <param name="peerSlot">The paired peer's slot.</param>
    /// <returns><see langword="true"/> when the preamble is valid.</returns>
    public static bool TryDecodePaired(ReadOnlySpan<byte> packet, out byte localSlot, out byte peerSlot)
    {
        localSlot = 0;
        peerSlot = 0;
        if (!IsPairedPreamble(packet))
        {
            return false;
        }

        localSlot = packet[6];
        peerSlot = packet[7];
        return true;
    }

    /// <summary>Checks whether a packet is a paired preamble.</summary>
    /// <param name="packet">Candidate preamble.</param>
    /// <returns><see langword="true"/> when the preamble matches.</returns>
    public static bool IsPairedPreamble(ReadOnlySpan<byte> packet)
    {
        return packet.Length == PairedSize
            && packet[..4].SequenceEqual(LobbyProtocol.RelayPairedMagic)
            && packet[4] == LobbyProtocol.Version
            && packet[5] == KindPaired;
    }

    private static void ComputeProof(
        Guid token,
        ReadOnlySpan<byte> nonce,
        ulong roomId,
        byte slot,
        Span<byte> destination)
    {
        Span<byte> key = stackalloc byte[16];
        _ = token.TryWriteBytes(key);
        var message = new byte[ProofContext.Length + ChallengeNonceSize + 8 + 1];
        ProofContext.CopyTo(message);
        nonce.CopyTo(message.AsSpan(ProofContext.Length));
        BinaryPrimitives.WriteUInt64LittleEndian(message.AsSpan(ProofContext.Length + ChallengeNonceSize), roomId);
        message[^1] = slot;
        using var hmac = new HMACSHA256(key.ToArray());
        Span<byte> hash = stackalloc byte[32];
        _ = hmac.TryComputeHash(message, hash, out _);
        hash.CopyTo(destination);
    }
}
