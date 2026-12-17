using System;

namespace FiveDo.Lobby.Protocol;

/// <summary>
/// Shared constants for the emulator-agnostic lobby control plane.
/// </summary>
/// <remarks>
/// The lobby never interprets emulator state, frame data, or input packets. It only
/// registers rooms, exchanges public UDP endpoints, punches NAT mappings, and relays
/// opaque datagrams between host and leaf slots. Protocol version 2 adds four player
/// slots, read-only spectators, authenticated rendezvous/relay messages, and
/// challenge-response relay authentication.
/// </remarks>
public static class LobbyProtocol
{
    /// <summary>The control-plane protocol version written by this build.</summary>
    public const byte Version = 2;

    /// <summary>The default emulator tag used by 5DO sessions.</summary>
    public const string Emulator5Do = "5do";

    /// <summary>The default emulator tag used by XGrid sessions.</summary>
    public const string EmulatorXGrid = "xgrid";

    /// <summary>The HTTP path for WebSocket signaling.</summary>
    public const string SignalPath = "/v1/signal";

    /// <summary>The minimum number of player slots in a room.</summary>
    public const int MinimumPlayerSlots = 2;

    /// <summary>The maximum number of player slots supported by this build.</summary>
    public const int MaximumPlayerSlots = 4;

    /// <summary>The maximum number of read-only spectator slots per room.</summary>
    public const int MaximumSpectatorSlots = 2;

    /// <summary>The encoded slot value of the first spectator.</summary>
    public const byte SpectatorSlotBase = 0x80;

    /// <summary>The legacy name for the maximum player slots, kept for source clarity.</summary>
    public const int PlayerSlots = MaximumPlayerSlots;

    /// <summary>The largest datagram accepted by the lobby UDP endpoint.</summary>
    public const int MaxDatagramSize = 64 * 1024;

    /// <summary>The magic value at the start of every lobby UDP datagram.</summary>
    public static ReadOnlySpan<byte> DatagramMagic => "5DOL"u8;

    /// <summary>The magic value at the start of every TCP relay challenge header.</summary>
    public static ReadOnlySpan<byte> RelayConnectMagic => "5DLC"u8;

    /// <summary>The magic value at the start of every TCP relay paired preamble.</summary>
    public static ReadOnlySpan<byte> RelayPairedMagic => "5DLP"u8;

    /// <summary>The magic value at the start of every relayed game datagram wrapper.</summary>
    public static ReadOnlySpan<byte> RelayDataMagic => "5DOR"u8;

    /// <summary>Checks whether a slot index is a player slot.</summary>
    /// <param name="slot">Zero-based slot value.</param>
    /// <param name="maxPlayers">Room player limit.</param>
    /// <returns><see langword="true"/> for a player slot.</returns>
    public static bool IsPlayerSlot(int slot, int maxPlayers = MaximumPlayerSlots)
    {
        return slot >= 0 && slot < maxPlayers && maxPlayers <= MaximumPlayerSlots;
    }

    /// <summary>Checks whether a slot value encodes a spectator slot.</summary>
    /// <param name="slot">Candidate slot value.</param>
    /// <returns><see langword="true"/> for a spectator slot.</returns>
    public static bool IsSpectatorSlot(int slot)
    {
        return slot >= SpectatorSlotBase && slot < SpectatorSlotBase + MaximumSpectatorSlots;
    }

    /// <summary>Gets the zero-based spectator index for an encoded slot.</summary>
    /// <param name="slot">Encoded spectator slot.</param>
    /// <returns>The spectator index, or -1 when the slot is not a spectator.</returns>
    public static int SpectatorIndex(int slot)
    {
        return IsSpectatorSlot(slot) ? slot - SpectatorSlotBase : -1;
    }

    /// <summary>Gets the encoded slot value for a spectator index.</summary>
    /// <param name="index">Zero-based spectator index.</param>
    /// <returns>The encoded slot value.</returns>
    public static byte SpectatorSlot(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, MaximumSpectatorSlots);
        return (byte)(SpectatorSlotBase + index);
    }

    /// <summary>Checks whether a slot value is valid for a room.</summary>
    /// <param name="slot">Candidate slot value.</param>
    /// <param name="maxPlayers">Room player limit.</param>
    /// <param name="maxSpectators">Room spectator limit.</param>
    /// <returns><see langword="true"/> when the slot exists in the room.</returns>
    public static bool IsValidSlot(int slot, int maxPlayers, int maxSpectators)
    {
        if (IsPlayerSlot(slot, maxPlayers))
        {
            return true;
        }

        int spectator = SpectatorIndex(slot);
        return spectator >= 0 && spectator < maxSpectators;
    }

    /// <summary>Gets the display label for a slot.</summary>
    /// <param name="slot">Zero-based player slot or encoded spectator slot.</param>
    /// <returns>A stable label.</returns>
    public static string SlotName(int slot)
    {
        if (IsSpectatorSlot(slot))
        {
            return $"spectator{SpectatorIndex(slot) + 1}";
        }

        return slot switch
        {
            0 => "host",
            1 => "join",
            _ => $"slot{slot}",
        };
    }
}
