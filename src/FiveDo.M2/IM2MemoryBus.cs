namespace FiveDo.M2;

/// <summary>
/// Big-endian physical address space shared by the two PowerPC 602 CPUs and the M2 DMA engines.
/// </summary>
public interface IM2MemoryBus
{
    /// <summary>Reads one byte.</summary>
    /// <param name="address">Physical address.</param>
    /// <returns>The byte at <paramref name="address"/>.</returns>
    byte ReadByte(uint address);

    /// <summary>Reads a big-endian 16-bit value.</summary>
    /// <param name="address">Physical address.</param>
    /// <returns>The 16-bit value at <paramref name="address"/>.</returns>
    ushort ReadUInt16(uint address);

    /// <summary>Reads a big-endian 32-bit value.</summary>
    /// <param name="address">Physical address.</param>
    /// <returns>The 32-bit value at <paramref name="address"/>.</returns>
    uint ReadUInt32(uint address);

    /// <summary>Reads a big-endian 64-bit value.</summary>
    /// <param name="address">Physical address.</param>
    /// <returns>The 64-bit value at <paramref name="address"/>.</returns>
    ulong ReadUInt64(uint address);

    /// <summary>Writes one byte.</summary>
    /// <param name="address">Physical address.</param>
    /// <param name="value">Value to write.</param>
    void WriteByte(uint address, byte value);

    /// <summary>Writes a big-endian 16-bit value.</summary>
    /// <param name="address">Physical address.</param>
    /// <param name="value">Value to write.</param>
    void WriteUInt16(uint address, ushort value);

    /// <summary>Writes a big-endian 32-bit value.</summary>
    /// <param name="address">Physical address.</param>
    /// <param name="value">Value to write.</param>
    void WriteUInt32(uint address, uint value);

    /// <summary>Writes a big-endian 64-bit value.</summary>
    /// <param name="address">Physical address.</param>
    /// <param name="value">Value to write.</param>
    void WriteUInt64(uint address, ulong value);
}
