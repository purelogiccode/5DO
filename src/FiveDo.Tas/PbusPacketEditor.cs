using System;
using System.Collections.Generic;
using FiveDo.Input;

namespace FiveDo.Tas;

/// <summary>
/// Edits controller button bytes inside raw PBUS packets while preserving the packet
/// layout, device records, and peripheral state.
/// </summary>
/// <remarks>
/// Movies store the raw PBUS bytes sampled at V1. A legacy 16-byte packet carries six
/// fixed joypad slots; an Opera chain packet carries self-identifying records for joypads,
/// mice, lightguns, flightsticks, and Orbatak devices. Editing only the two button bytes of
/// an existing controller record keeps every other record and the packet format intact,
/// so a movie with peripherals can still be edited for its joypads instead of being
/// silently rewritten into a legacy all-joypad packet.
/// </remarks>
internal static class PbusPacketEditor
{
    private const int LegacySlotStride = 2;

    /// <summary>Replaces all six controller states in a frame packet.</summary>
    /// <param name="source">Original raw PBUS packet.</param>
    /// <param name="controllers">Six controller states, player 1 first.</param>
    /// <returns>A new packet with edited controller button bytes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="NotSupportedException">
    /// A controller state is non-empty for a slot that has no controller record in a chain
    /// packet.
    /// </exception>
    public static byte[] SetControllers(byte[] source, IReadOnlyList<ControllerState> controllers)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(controllers);
        return Patch(source, controllers, tracked: null);
    }

    /// <summary>Replaces one controller slot in a frame packet.</summary>
    /// <param name="source">Original raw PBUS packet.</param>
    /// <param name="player">Zero-based controller slot, 0-5.</param>
    /// <param name="state">Replacement controller state.</param>
    /// <returns>A new packet with the edited controller slot.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the player is outside 0-5.</exception>
    /// <exception cref="NotSupportedException">
    /// The state is non-empty for a slot that has no controller record in a chain packet.
    /// </exception>
    public static byte[] SetController(byte[] source, int player, ControllerState state)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, PbusEncoder.MaxControllers);
        if (IsLegacy(source))
        {
            byte[] result = CloneLegacyPacket(source);
            WriteLegacySlot(result, player, state);
            return result;
        }

        byte[] chain = [.. source];
        Span<int> offsets = stackalloc int[PbusEncoder.MaxPorts];
        int count = FindChainControllerOffsets(chain, offsets);
        if (player >= count)
        {
            if (state == ControllerState.Empty)
            {
                return chain;
            }

            throw new NotSupportedException(
                $"Player {player + 1} has no joypad record in this frame; only controller records can be edited.");
        }

        WriteChainSlot(chain, offsets[player], state);
        return chain;
    }

    /// <summary>Replaces the tracked controller slots in a frame packet.</summary>
    /// <param name="source">Original raw PBUS packet.</param>
    /// <param name="controllers">Controller states for every slot, player 1 first.</param>
    /// <param name="tracked">Per-slot edit flags; untracked controllers are preserved.</param>
    /// <returns>A new packet with edited controller button bytes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">The tracked span is not six entries long.</exception>
    /// <exception cref="NotSupportedException">
    /// A tracked controller state is non-empty for a slot that has no controller record in
    /// a chain packet.
    /// </exception>
    public static byte[] SetTrackedControllers(
        byte[] source,
        IReadOnlyList<ControllerState> controllers,
        IReadOnlyList<bool> tracked)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(controllers);
        ArgumentNullException.ThrowIfNull(tracked);
        if (tracked.Count < PbusEncoder.MaxControllers)
        {
            throw new ArgumentException(
                $"The tracked controller list needs {PbusEncoder.MaxControllers} entries.",
                nameof(tracked));
        }

        return Patch(source, controllers, tracked);
    }

    private static byte[] Patch(
        byte[] source,
        IReadOnlyList<ControllerState> controllers,
        IReadOnlyList<bool>? tracked)
    {
        if (IsLegacy(source))
        {
            byte[] result = CloneLegacyPacket(source);
            for (var player = 0; player < PbusEncoder.MaxControllers; player++)
            {
                if (tracked is not null && !tracked[player])
                {
                    continue;
                }

                ControllerState state = player < controllers.Count
                    ? controllers[player]
                    : ControllerState.Empty;
                WriteLegacySlot(result, player, state);
            }

            return result;
        }

        byte[] chain = [.. source];
        Span<int> offsets = stackalloc int[PbusEncoder.MaxPorts];
        int count = FindChainControllerOffsets(chain, offsets);
        for (var player = 0; player < PbusEncoder.MaxControllers; player++)
        {
            if (tracked is not null && !tracked[player])
            {
                continue;
            }

            ControllerState state = player < controllers.Count
                ? controllers[player]
                : ControllerState.Empty;
            if (player < count)
            {
                WriteChainSlot(chain, offsets[player], state);
            }
            else if (state != ControllerState.Empty)
            {
                throw new NotSupportedException(
                    $"Player {player + 1} has no joypad record in this frame; only controller records can be edited.");
            }
        }

        return chain;
    }

    private static bool IsLegacy(ReadOnlySpan<byte> packet)
    {
        return packet.Length >= 2 && packet[0] == 0x00 && packet[1] == 0x48;
    }

    private static byte[] CloneLegacyPacket(byte[] source)
    {
        int length = Math.Max(PbusEncoder.PacketSize, source.Length);
        var result = new byte[length];
        source.CopyTo(result, 0);
        if (source.Length <= 12)
        {
            result[12] = 0x00;
        }

        if (source.Length <= 13)
        {
            result[13] = 0x80;
        }

        return result;
    }

    private static void WriteLegacySlot(Span<byte> packet, int player, ControllerState state)
    {
        int offset = player switch
        {
            0 => 2,
            1 => 4,
            2 => 6,
            3 => 8,
            4 => 10,
            _ => 14,
        };
        if (packet.Length < offset + LegacySlotStride)
        {
            throw new InvalidOperationException("The legacy PBUS packet is too short for six slots.");
        }

        packet[offset] = LegacyLowByte(state);
        packet[offset + 1] = LegacyHighByte(state);
    }

    private static byte LegacyLowByte(ControllerState state)
    {
        var value = 0;
        value |= state.IsDown(ControllerButton.L) ? 0x04 : 0;
        value |= state.IsDown(ControllerButton.R) ? 0x08 : 0;
        value |= state.IsDown(ControllerButton.X) ? 0x10 : 0;
        value |= state.IsDown(ControllerButton.P) ? 0x20 : 0;
        value |= state.IsDown(ControllerButton.C) ? 0x40 : 0;
        value |= state.IsDown(ControllerButton.B) ? 0x80 : 0;
        return (byte)value;
    }

    private static byte LegacyHighByte(ControllerState state)
    {
        var value = 0;
        value |= state.IsDown(ControllerButton.A) ? 0x01 : 0;
        value |= state.IsDown(ControllerButton.Left) ? 0x02 : 0;
        value |= state.IsDown(ControllerButton.Right) ? 0x04 : 0;
        value |= state.IsDown(ControllerButton.Up) ? 0x08 : 0;
        value |= state.IsDown(ControllerButton.Down) ? 0x10 : 0;
        value |= 0x80;
        return (byte)value;
    }

    private static int FindChainControllerOffsets(ReadOnlySpan<byte> packet, Span<int> offsets)
    {
        var count = 0;
        var offset = 0;
        while (offset < packet.Length && count < offsets.Length)
        {
            byte id = packet[offset];
            if (id == 0xFF)
            {
                break;
            }

            if (id == 0x01
                && offset + 2 < packet.Length
                && packet[offset + 1] == 0x7B
                && packet[offset + 2] == 0x08)
            {
                if (offset + 9 > packet.Length)
                {
                    break;
                }

                offset += 9;
                continue;
            }

            if (id == 0x49)
            {
                if (offset + 4 > packet.Length)
                {
                    break;
                }

                offset += 4;
                continue;
            }

            if (id == 0x4D)
            {
                if (offset + 5 > packet.Length)
                {
                    break;
                }

                offset += 5;
                continue;
            }

            if (id == 0xC0)
            {
                if (offset + 3 > packet.Length)
                {
                    break;
                }

                offset += 3;
                continue;
            }

            if ((id & 0xC0) == 0 || offset + 1 >= packet.Length)
            {
                break;
            }

            offsets[count++] = offset;
            offset += 2;
        }

        return count;
    }

    private static void WriteChainSlot(Span<byte> packet, int offset, ControllerState state)
    {
        byte originalFirst = packet[offset];
        packet[offset] = (byte)(
            (originalFirst & 0xE0)
            | (state.IsDown(ControllerButton.A) ? 0x01 : 0)
            | (state.IsDown(ControllerButton.Left) ? 0x02 : 0)
            | (state.IsDown(ControllerButton.Right) ? 0x04 : 0)
            | (state.IsDown(ControllerButton.Up) ? 0x08 : 0)
            | (state.IsDown(ControllerButton.Down) ? 0x10 : 0));
        byte originalSecond = packet[offset + 1];
        packet[offset + 1] = (byte)(
            (originalSecond & 0x03)
            | (state.IsDown(ControllerButton.B) ? 0x80 : 0)
            | (state.IsDown(ControllerButton.C) ? 0x40 : 0)
            | (state.IsDown(ControllerButton.P) ? 0x20 : 0)
            | (state.IsDown(ControllerButton.X) ? 0x10 : 0)
            | (state.IsDown(ControllerButton.R) ? 0x08 : 0)
            | (state.IsDown(ControllerButton.L) ? 0x04 : 0));
    }
}
