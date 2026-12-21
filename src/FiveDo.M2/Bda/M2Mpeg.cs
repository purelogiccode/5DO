using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA MPEG unit register stub at physical address <c>0x00080000</c>.
/// </summary>
/// <remarks>
/// MAME's <c>m2_mpeg_device</c> is a register stub that returns zero and logs
/// writes. This class mirrors that observable behavior and records counters for
/// diagnostics until the MPEG workstream implements the real unit.
/// </remarks>
public sealed class M2Mpeg : IM2BusDevice, IM2Stateful
{
    /// <summary>Gets the number of 32-bit writes observed.</summary>
    public ulong WriteCount { get; private set; }

    /// <summary>Gets the byte offset of the last write.</summary>
    public uint LastWriteOffset { get; private set; }

    /// <summary>Gets the data of the last write.</summary>
    public uint LastWriteValue { get; private set; }

    /// <summary>Resets the diagnostic counters.</summary>
    public void Reset()
    {
        WriteCount = 0;
        LastWriteOffset = 0;
        LastWriteValue = 0;
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset) => 0;

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset) => 0;

    /// <inheritdoc />
    public uint ReadUInt32(uint offset) => 0;

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset) => 0;

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        RecordWrite(offset & ~3u, (uint)value << (24 - (8 * (int)(offset & 3))));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        RecordWrite(offset & ~3u, (offset & 2) == 0 ? (uint)value << 16 : value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        RecordWrite(offset, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        RecordWrite(offset, (uint)(value >> 32));
        RecordWrite(offset + 4, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(WriteCount);
        writer.WriteUInt32(LastWriteOffset);
        writer.WriteUInt32(LastWriteValue);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        WriteCount = reader.ReadUInt64();
        LastWriteOffset = reader.ReadUInt32();
        LastWriteValue = reader.ReadUInt32();
    }

    private void RecordWrite(uint offset, uint value)
    {
        WriteCount++;
        LastWriteOffset = offset;
        LastWriteValue = value;
    }
}
