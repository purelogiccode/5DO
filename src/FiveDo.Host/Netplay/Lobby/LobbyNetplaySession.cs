using System;
using System.Globalization;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Host.Netplay.Lobby;

/// <summary>
/// Describes a lobby room and the local slot used by a netplay session. The record keeps
/// the control-relay token, the room transport secret, the UDP rendezvous/relay endpoint
/// data, and the host token needed to close the room when the session ends.
/// </summary>
public sealed record LobbyNetplaySession
{
    /// <summary>Gets the lobby base URI.</summary>
    public required Uri LobbyUri { get; init; }

    /// <summary>Gets the human join code.</summary>
    public required string JoinCode { get; init; }

    /// <summary>Gets the room connection information returned by the lobby.</summary>
    public required RoomConnectionInfo Room { get; init; }

    /// <summary>Gets the opaque UDP room identifier.</summary>
    public required ulong RoomId { get; init; }

    /// <summary>Gets the control-relay and UDP registration token for the local slot.</summary>
    public required Guid Token { get; init; }

    /// <summary>Gets the local slot (host is zero; spectators use encoded slots).</summary>
    public required byte Slot { get; init; }

    /// <summary>Gets a value indicating whether the local peer hosts the room.</summary>
    public required bool IsHost { get; init; }

    /// <summary>Gets whether the local slot is a read-only spectator.</summary>
    public bool IsSpectator { get; init; }

    /// <summary>Gets whether plain HTTP was explicitly allowed for LAN debugging.</summary>
    public bool AllowInsecureLan { get; init; }

    /// <summary>Gets the parsed 256-bit room transport secret.</summary>
    public required byte[] SecretKey { get; init; }

    /// <summary>Gets the host bearer token, or <see langword="null"/> for the joining peer.</summary>
    public string? HostToken { get; init; }

    /// <summary>Gets the requested UDP transport mode.</summary>
    public LobbyTransportMode Mode { get; init; } = LobbyTransportMode.Auto;

    /// <summary>Gets how long direct punching is attempted before relay fallback.</summary>
    public TimeSpan DirectTimeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Gets the room player count.</summary>
    public int PlayerCount => Room.MaxPlayers;

    /// <summary>Creates the session descriptor for a room created by this peer.</summary>
    /// <param name="lobbyUri">Lobby base URI.</param>
    /// <param name="response">Room creation response.</param>
    /// <param name="mode">Requested UDP transport mode.</param>
    /// <param name="directTimeout">Direct-punch timeout before relay fallback.</param>
    /// <param name="allowInsecureLan">Whether plain HTTP was explicitly allowed for LAN debugging.</param>
    /// <returns>The session descriptor.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="FormatException">Thrown when the room id, token, or secret is malformed.</exception>
    /// <exception cref="ArgumentException">Thrown when the lobby URI violates the TLS policy.</exception>
    public static LobbyNetplaySession ForHost(
        Uri lobbyUri,
        CreateRoomResponse response,
        LobbyTransportMode mode,
        TimeSpan directTimeout,
        bool allowInsecureLan = false)
    {
        ArgumentNullException.ThrowIfNull(lobbyUri);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(response.Room, nameof(response));
        LobbyTlsPolicy.ValidateBaseUri(lobbyUri, allowInsecureLan, nameof(lobbyUri));
        ValidateRoom(response.Room);
        return new LobbyNetplaySession
        {
            LobbyUri = lobbyUri,
            JoinCode = response.Room.JoinCode,
            Room = response.Room,
            RoomId = ParseRoomId(response.Room.UdpRoomId),
            Token = ParseToken(response.HostToken, "host token"),
            Slot = 0,
            IsHost = true,
            SecretKey = ParseSecret(response.RoomSecret),
            HostToken = response.HostToken,
            Mode = mode,
            DirectTimeout = directTimeout,
            AllowInsecureLan = allowInsecureLan,
        };
    }

    /// <summary>Creates the session descriptor for a room joined by this peer.</summary>
    /// <param name="lobbyUri">Lobby base URI.</param>
    /// <param name="response">Room join response.</param>
    /// <param name="mode">Requested UDP transport mode.</param>
    /// <param name="directTimeout">Direct-punch timeout before relay fallback.</param>
    /// <param name="allowInsecureLan">Whether plain HTTP was explicitly allowed for LAN debugging.</param>
    /// <returns>The session descriptor.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="FormatException">Thrown when the room id, token, or secret is malformed.</exception>
    /// <exception cref="ArgumentException">Thrown when the lobby URI violates the TLS policy.</exception>
    public static LobbyNetplaySession ForJoin(
        Uri lobbyUri,
        JoinRoomResponse response,
        LobbyTransportMode mode,
        TimeSpan directTimeout,
        bool allowInsecureLan = false)
    {
        ArgumentNullException.ThrowIfNull(lobbyUri);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(response.Room, nameof(response));
        LobbyTlsPolicy.ValidateBaseUri(lobbyUri, allowInsecureLan, nameof(lobbyUri));
        ValidateRoom(response.Room);
        byte slot = ParseSlot(response.Slot);
        bool spectator = LobbyProtocol.IsSpectatorSlot(slot);
        if (response.IsSpectator != spectator)
        {
            throw new FormatException("The lobby slot role does not match the assigned slot.");
        }

        if (!LobbyProtocol.IsValidSlot(slot, response.Room.MaxPlayers, response.Room.MaxSpectators))
        {
            throw new FormatException("The lobby slot is not enabled in the room.");
        }

        return new LobbyNetplaySession
        {
            LobbyUri = lobbyUri,
            JoinCode = response.Room.JoinCode,
            Room = response.Room,
            RoomId = ParseRoomId(response.Room.UdpRoomId),
            Token = ParseToken(response.SlotToken, "slot token"),
            Slot = slot,
            IsHost = false,
            IsSpectator = spectator,
            SecretKey = ParseSecret(response.RoomSecret),
            Mode = mode,
            DirectTimeout = directTimeout,
            AllowInsecureLan = allowInsecureLan,
        };
    }

    /// <summary>Parses the room transport secret from its 64-digit hexadecimal form.</summary>
    /// <param name="value">Secret text.</param>
    /// <returns>The 32-byte secret.</returns>
    /// <exception cref="FormatException">Thrown when the secret is malformed.</exception>
    public static byte[] ParseSecret(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 64)
        {
            throw new FormatException("The lobby room secret must be 64 hexadecimal digits.");
        }

        try
        {
            return Convert.FromHexString(value);
        }
        catch (FormatException exception)
        {
            throw new FormatException("The lobby room secret is not valid hexadecimal.", exception);
        }
    }

    private static ulong ParseRoomId(string value)
    {
        if (!ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong roomId))
        {
            throw new FormatException("The lobby room id is not a valid hexadecimal value.");
        }

        return roomId;
    }

    private static void ValidateRoom(RoomConnectionInfo room)
    {
        if (room.MaxPlayers is < LobbyProtocol.MinimumPlayerSlots or > LobbyProtocol.MaximumPlayerSlots)
        {
            throw new FormatException("The lobby room player count is outside the supported range.");
        }

        if (room.MaxSpectators is < 0 or > LobbyProtocol.MaximumSpectatorSlots)
        {
            throw new FormatException("The lobby room spectator count is outside the supported range.");
        }
    }

    private static byte ParseSlot(int slot)
    {
        if (slot == 0
            || (!LobbyProtocol.IsPlayerSlot(slot) && !LobbyProtocol.IsSpectatorSlot(slot)))
        {
            throw new FormatException("The lobby slot is outside the supported range.");
        }

        return (byte)slot;
    }

    private static Guid ParseToken(string value, string name)
    {
        if (!Guid.TryParseExact(value, "N", out Guid token))
        {
            throw new FormatException($"The lobby {name} is not a valid GUID.");
        }

        return token;
    }
}
