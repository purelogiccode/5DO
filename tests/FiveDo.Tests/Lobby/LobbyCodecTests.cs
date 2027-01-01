using System;
using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Tests.Lobby;

public sealed class LobbyCodecTests
{
    [Fact]
    public void Datagram_RoundTripsPeerEndpointAndAuthTag()
    {
        var expected = new LobbyDatagram(
            LobbyDatagramType.Peer,
            1,
            0x0123456789ABCDEF,
            Guid.Parse("00112233445566778899aabbccddeeff"),
            0xFEDCBA9876543210,
            new IPEndPoint(IPAddress.Parse("203.0.113.9"), 61000),
            41000,
            LobbyTransportMode.Relay,
            2);
        var packet = new byte[LobbyDatagramCodec.Size];
        int length = LobbyDatagramCodec.Encode(packet, expected);

        Assert.Equal(LobbyDatagramCodec.Size, length);
        Assert.True(LobbyDatagramCodec.TryDecode(packet, out LobbyDatagram actual));
        Assert.Equal(expected.Type, actual.Type);
        Assert.Equal(expected.Slot, actual.Slot);
        Assert.Equal(expected.RoomId, actual.RoomId);
        Assert.Equal(expected.AuthTag, actual.AuthTag);
        Assert.Equal(expected.Nonce, actual.Nonce);
        Assert.Equal(expected.PeerEndPoint, actual.PeerEndPoint);
        Assert.Equal(expected.RelayPort, actual.RelayPort);
        Assert.Equal(expected.Mode, actual.Mode);
        Assert.Equal(expected.PeerSlot, actual.PeerSlot);
    }

    [Fact]
    public void Datagram_RejectsBadMagicAndLength()
    {
        var packet = new byte[LobbyDatagramCodec.Size];
        _ = LobbyDatagramCodec.Encode(
            packet,
            new LobbyDatagram(
                LobbyDatagramType.Register,
                0,
                1,
                Guid.Empty,
                0,
                null,
                0,
                LobbyTransportMode.Auto));

        Assert.True(LobbyDatagramCodec.TryDecode(packet, out _));
        packet[0] = (byte)'X';
        Assert.False(LobbyDatagramCodec.TryDecode(packet, out _));
        Assert.False(LobbyDatagramCodec.TryDecode(packet.AsSpan(0, packet.Length - 1), out _));
    }

    [Fact]
    public void Datagram_AuthTagDetectsTamperingAndRejectsMissingToken()
    {
        Guid token = Guid.Parse("00112233445566778899aabbccddeeff");
        var packet = new byte[LobbyDatagramCodec.Size];
        _ = LobbyDatagramCodec.Encode(
            packet,
            new LobbyDatagram(
                LobbyDatagramType.Register,
                1,
                0x1122334455667788,
                Guid.Empty,
                7,
                new IPEndPoint(IPAddress.Parse("203.0.113.4"), 6000),
                41000,
                LobbyTransportMode.Auto));

        Assert.True(LobbyDatagramCodec.TrySign(packet, token));
        Assert.True(LobbyDatagramCodec.VerifyTag(packet, token));
        Assert.False(LobbyDatagramCodec.VerifyTag(packet, Guid.NewGuid()));

        byte[] tampered = [.. packet];
        tampered[6] = 2;
        Assert.False(LobbyDatagramCodec.VerifyTag(tampered, token));
    }

    [Fact]
    public void RelayData_WrapsAndUnwrapsPayload()
    {
        byte[] payload = [1, 2, 3, 4, 5];
        var wrapped = new byte[LobbyRelayData.HeaderSize + payload.Length];
        int length = LobbyRelayData.Wrap(wrapped, 130, payload);
        Assert.Equal(wrapped.Length, length);
        Assert.True(LobbyRelayData.IsWrapped(wrapped));
        Assert.True(LobbyRelayData.TryUnwrap(wrapped, out byte sender, out ReadOnlySpan<byte> actual));
        Assert.Equal((byte)130, sender);
        Assert.Equal(payload, actual.ToArray());
        wrapped[6] = 1;
        Assert.False(LobbyRelayData.TryUnwrap(wrapped, out _, out _));
    }

    [Fact]
    public void RelayChallengeProof_RoundTripsAndRejectsWrongToken()
    {
        Guid token = Guid.Parse("00112233445566778899aabbccddeeff");
        byte[] nonce = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
        var challenge = new byte[LobbyRelayProtocol.ChallengeSize];
        Assert.Equal(LobbyRelayProtocol.ChallengeSize, LobbyRelayProtocol.EncodeChallenge(challenge, nonce));
        Assert.True(LobbyRelayProtocol.TryDecodeChallenge(challenge, out ReadOnlyMemory<byte> decodedNonce));
        Assert.Equal(nonce, decodedNonce.ToArray());

        var proof = new byte[LobbyRelayProtocol.ConnectSize];
        Assert.Equal(
            LobbyRelayProtocol.ConnectSize,
            LobbyRelayProtocol.EncodeConnectProof(proof, 42, 2, token, decodedNonce.Span));
        Assert.True(LobbyRelayProtocol.TryVerifyConnectProof(
            proof,
            token,
            decodedNonce.Span,
            out ulong roomId,
            out byte slot));
        Assert.Equal(42UL, roomId);
        Assert.Equal((byte)2, slot);
        Assert.False(LobbyRelayProtocol.TryVerifyConnectProof(
            proof,
            Guid.NewGuid(),
            decodedNonce.Span,
            out _,
            out _));
        Assert.False(LobbyRelayProtocol.TryVerifyConnectProof(
            proof,
            token,
            new byte[LobbyRelayProtocol.ChallengeNonceSize],
            out _,
            out _));
    }

    [Fact]
    public void RelayChallengeProof_RejectsEmptyTokensAndInvalidSlots()
    {
        Guid token = Guid.Parse("00112233445566778899aabbccddeeff");
        byte[] nonce = new byte[LobbyRelayProtocol.ChallengeNonceSize];
        nonce[0] = 1;
        var proof = new byte[LobbyRelayProtocol.ConnectSize];

        Assert.Throws<ArgumentException>(() => LobbyRelayProtocol.EncodeConnectProof(
            proof, 42, 2, Guid.Empty, nonce));
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyRelayProtocol.EncodeConnectProof(
            proof, 42, 0x7f, token, nonce));
        Assert.False(LobbyRelayProtocol.TryVerifyConnectProof(
            proof,
            Guid.Empty,
            nonce,
            out _,
            out _));

        byte[] message = new byte["5DO-relay-proof-v2".Length + nonce.Length + 8 + 1];
        "5DO-relay-proof-v2"u8.CopyTo(message);
        nonce.CopyTo(message.AsSpan("5DO-relay-proof-v2".Length));
        BinaryPrimitives.WriteUInt64LittleEndian(message.AsSpan("5DO-relay-proof-v2".Length + nonce.Length), 42);
        message[^1] = 0x7f;
        using var hmac = new HMACSHA256(token.ToByteArray());
        byte[] tag = hmac.ComputeHash(message);
        LobbyProtocol.RelayConnectMagic.CopyTo(proof);
        proof[4] = LobbyProtocol.Version;
        proof[5] = 2;
        proof[6] = 0x7f;
        BinaryPrimitives.WriteUInt64LittleEndian(proof.AsSpan(8), 42);
        tag.CopyTo(proof.AsSpan(16));
        Assert.False(LobbyRelayProtocol.TryVerifyConnectProof(proof, token, nonce, out _, out _));
    }

    [Fact]
    public void PairedPreamble_EncodesSlots()
    {
        var packet = new byte[LobbyRelayProtocol.PairedSize];
        Assert.Equal(16, LobbyRelayProtocol.EncodePaired(packet, 0, 2));
        Assert.True(LobbyRelayProtocol.TryDecodePaired(packet, out byte local, out byte peer));
        Assert.Equal((byte)0, local);
        Assert.Equal((byte)2, peer);
        Assert.True(LobbyRelayProtocol.IsPairedPreamble(packet));
        Assert.False(LobbyRelayProtocol.IsPairedPreamble(new byte[LobbyRelayProtocol.PairedSize]));
    }

    [Fact]
    public void ProtocolV2_DefinesSlotsAndSpectators()
    {
        Assert.Equal(2, LobbyProtocol.Version);
        Assert.Equal(4, LobbyProtocol.MaximumPlayerSlots);
        Assert.True(LobbyProtocol.IsPlayerSlot(3));
        Assert.False(LobbyProtocol.IsPlayerSlot(4));
        Assert.True(LobbyProtocol.IsSpectatorSlot(LobbyProtocol.SpectatorSlot(0)));
        Assert.Equal("spectator1", LobbyProtocol.SlotName(LobbyProtocol.SpectatorSlot(0)));
        Assert.Equal("slot2", LobbyProtocol.SlotName(2));
    }
}
