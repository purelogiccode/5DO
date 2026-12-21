using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// DSPP Bulldog host port at physical address <c>0x00060000</c>.
/// </summary>
/// <remarks>
/// This is the M2-phase storage stub: host writes to DSPP code memory, data
/// memory, DMA registers, and extended control registers are retained so the
/// boot path does not fault, and reads return the last written values. The real
/// DSPP interpreter, FIFOs, and audio mixer land in milestone M4.
/// </remarks>
public sealed class M2Dspp : IM2BusDevice, IM2Stateful
{
    private const int WordCount = 0x4000;

    private readonly ushort[] _code = new ushort[1024];
    private readonly ushort[] _data = new ushort[1024];
    private readonly uint[] _control = new uint[WordCount];

    /// <summary>Gets the number of host writes observed.</summary>
    public ulong WriteCount { get; private set; }

    /// <summary>Gets the word offset of the last host write.</summary>
    public uint LastWriteWordOffset { get; private set; }

    /// <summary>Gets the value of the last host write.</summary>
    public uint LastWriteValue { get; private set; }

    /// <summary>Resets the host write counters and scratch storage.</summary>
    public void Reset()
    {
        Array.Clear(_code);
        Array.Clear(_data);
        Array.Clear(_control);
        WriteCount = 0;
        LastWriteWordOffset = 0;
        LastWriteValue = 0;
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(ReadUInt32(offset & ~3u), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        uint wordOffset = offset >> 2;
        if (wordOffset < 0x400)
        {
            return _code[wordOffset];
        }

        if (wordOffset < 0x800)
        {
            return _data[wordOffset - 0x400];
        }

        return M2RegisterLane.ReadUInt16(ReadUInt32(offset & ~3u), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        uint wordOffset = offset >> 2;
        if (wordOffset < WordCount)
        {
            return _control[wordOffset];
        }

        return 0;
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadUInt32(offset) << 32) | ReadUInt32(offset + 4);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint wordOffset = offset >> 2;
        if (wordOffset >= WordCount)
        {
            return;
        }

        _control[wordOffset] = M2RegisterLane.InsertByte(ReadUInt32(wordOffset << 2), offset, value);
        WriteCount++;
        LastWriteWordOffset = wordOffset;
        LastWriteValue = _control[wordOffset];
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint wordOffset = offset >> 2;
        if (wordOffset < 0x400)
        {
            _code[wordOffset] = value;
        }
        else if (wordOffset < 0x800)
        {
            _data[wordOffset - 0x400] = value;
        }
        else if (wordOffset < WordCount)
        {
            _control[wordOffset] = M2RegisterLane.InsertUInt16(ReadUInt32(wordOffset << 2), offset, value);
        }
        else
        {
            return;
        }

        WriteCount++;
        LastWriteWordOffset = wordOffset;
        LastWriteValue = wordOffset < 0x400 ? _code[wordOffset] : wordOffset < 0x800 ? _data[wordOffset - 0x400] : _control[wordOffset];
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        uint wordOffset = offset >> 2;
        if (wordOffset >= WordCount)
        {
            return;
        }

        if (wordOffset < 0x400)
        {
            _code[wordOffset] = (ushort)value;
        }
        else if (wordOffset < 0x800)
        {
            _data[wordOffset - 0x400] = (ushort)value;
        }
        else
        {
            _control[wordOffset] = value;
        }

        WriteCount++;
        LastWriteWordOffset = wordOffset;
        LastWriteValue = value;
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteUInt32(offset, (uint)(value >> 32));
        WriteUInt32(offset + 4, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(WriteCount);
        writer.WriteUInt32(LastWriteWordOffset);
        writer.WriteUInt32(LastWriteValue);
        for (int i = 0; i < _code.Length; i++)
        {
            writer.WriteUInt16(_code[i]);
            writer.WriteUInt16(_data[i]);
        }

        for (int i = 0; i < _control.Length; i++)
        {
            writer.WriteUInt32(_control[i]);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        WriteCount = reader.ReadUInt64();
        LastWriteWordOffset = reader.ReadUInt32();
        LastWriteValue = reader.ReadUInt32();
        for (int i = 0; i < _code.Length; i++)
        {
            _code[i] = reader.ReadUInt16();
            _data[i] = reader.ReadUInt16();
        }

        for (int i = 0; i < _control.Length; i++)
        {
            _control[i] = reader.ReadUInt32();
        }
    }
}
