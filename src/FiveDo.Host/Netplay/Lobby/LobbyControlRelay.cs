using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Host.Netplay.Lobby;

/// <summary>
/// Connects to a lobby TCP control relay, proves the slot token with the relay's one-time
/// challenge, and returns an encrypted relay-paired control channel.
/// </summary>
public static class LobbyControlRelay
{
    /// <summary>Connects to a room's TCP control relay.</summary>
    /// <param name="host">Lobby host name or IPv4 address.</param>
    /// <param name="port">TCP relay port.</param>
    /// <param name="roomId">Opaque room identifier.</param>
    /// <param name="token">Slot token.</param>
    /// <param name="slot">Player or encoded spectator slot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="options">Optional channel security options; the host role is derived from the slot.</param>
    /// <returns>A paired and secured netplay control channel.</returns>
    /// <exception cref="InvalidDataException">Thrown when the relay challenge or preamble is invalid.</exception>
    public static async Task<NetplayControlChannel> ConnectAsync(
        string host,
        int port,
        ulong roomId,
        Guid token,
        byte slot,
        CancellationToken cancellationToken,
        NetplayChannelOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        var client = new TcpClient
        {
            NoDelay = true,
        };
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            NetworkStream stream = client.GetStream();
            var challenge = new byte[LobbyRelayProtocol.ChallengeSize];
            await stream.ReadExactlyAsync(challenge, cancellationToken).ConfigureAwait(false);
            if (!LobbyRelayProtocol.TryDecodeChallenge(challenge, out ReadOnlyMemory<byte> nonce))
            {
                throw new InvalidDataException("The lobby control relay challenge is not recognized.");
            }

            var proof = new byte[LobbyRelayProtocol.ConnectSize];
            _ = LobbyRelayProtocol.EncodeConnectProof(proof, roomId, slot, token, nonce.Span);
            await stream.WriteAsync(proof, cancellationToken).ConfigureAwait(false);
            var paired = new byte[LobbyRelayProtocol.PairedSize];
            await stream.ReadExactlyAsync(paired, cancellationToken).ConfigureAwait(false);
            if (!LobbyRelayProtocol.TryDecodePaired(paired, out byte localSlot, out byte peerSlot)
                || localSlot != slot
                || (slot == 0
                    ? peerSlot == 0
                        || (!LobbyProtocol.IsPlayerSlot(peerSlot)
                            && !LobbyProtocol.IsSpectatorSlot(peerSlot))
                    : peerSlot != 0))
            {
                throw new InvalidDataException("The lobby control relay preamble is not recognized.");
            }

            NetplayChannelOptions effective = (options ?? new NetplayChannelOptions()) with
            {
                IsHost = slot == 0,
            };
            return await NetplayControlChannel
                .CreateSecuredAsync(client, effective, localSlot, peerSlot, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }
}
