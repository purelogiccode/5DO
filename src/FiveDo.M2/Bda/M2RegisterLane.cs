namespace FiveDo.M2;

/// <summary>
/// Byte-lane helpers for 32-bit memory-mapped registers accessed by the big-endian PowerPC bus.
/// </summary>
internal static class M2RegisterLane
{
    public static byte ReadByte(uint value, uint offset)
    {
        int lane = (int)(offset & 3);
        return (byte)(value >> (24 - (8 * lane)));
    }

    public static ushort ReadUInt16(uint value, uint offset)
    {
        return (offset & 2) == 0 ? (ushort)(value >> 16) : (ushort)value;
    }

    public static uint InsertByte(uint current, uint offset, byte value)
    {
        int shift = 24 - (8 * (int)(offset & 3));
        uint mask = 0xFFu << shift;
        return (current & ~mask) | ((uint)value << shift);
    }

    public static uint InsertUInt16(uint current, uint offset, ushort value)
    {
        if ((offset & 2) == 0)
        {
            return (current & 0x0000_FFFFu) | ((uint)value << 16);
        }

        return (current & 0xFFFF_0000u) | value;
    }
}
