namespace FiveDo.M2;

/// <summary>
/// A device mapped into the M2 physical address space.
/// </summary>
/// <remarks>
/// Offsets are relative to the mapped region base address. Devices can override
/// the wider helpers where MAME's bus lane masks or byte swaps differ from plain
/// big-endian composition.
/// </remarks>
public interface IM2BusDevice
{
    /// <summary>Reads one byte at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <returns>The byte at <paramref name="offset"/>.</returns>
    byte ReadByte(uint offset);

    /// <summary>Reads a 16-bit value at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <returns>The 16-bit value at <paramref name="offset"/>.</returns>
    ushort ReadUInt16(uint offset);

    /// <summary>Reads a 32-bit value at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <returns>The 32-bit value at <paramref name="offset"/>.</returns>
    uint ReadUInt32(uint offset);

    /// <summary>Reads a 64-bit value at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <returns>The 64-bit value at <paramref name="offset"/>.</returns>
    ulong ReadUInt64(uint offset);

    /// <summary>Writes one byte at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <param name="value">Value to write.</param>
    void WriteByte(uint offset, byte value);

    /// <summary>Writes a 16-bit value at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <param name="value">Value to write.</param>
    void WriteUInt16(uint offset, ushort value);

    /// <summary>Writes a 32-bit value at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <param name="value">Value to write.</param>
    void WriteUInt32(uint offset, uint value);

    /// <summary>Writes a 64-bit value at a region-relative offset.</summary>
    /// <param name="offset">Region-relative offset.</param>
    /// <param name="value">Value to write.</param>
    void WriteUInt64(uint offset, ulong value);
}
