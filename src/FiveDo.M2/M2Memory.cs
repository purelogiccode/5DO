using System;
using System.Buffers.Binary;

namespace FiveDo.M2;

/// <summary>
/// Byte-addressable memory with big-endian 16/32/64-bit access helpers.
/// </summary>
public sealed class M2Memory : IM2BusDevice
{
    private readonly byte[] _data;

    /// <summary>Initializes a new instance of the <see cref="M2Memory"/> class.</summary>
    /// <param name="size">Memory size in bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="size"/> is not positive.</exception>
    public M2Memory(int size)
    {
        if (size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Memory size must be positive.");
        }

        _data = new byte[size];
    }

    /// <summary>Gets the memory size in bytes.</summary>
    public int Size => _data.Length;

    /// <summary>Gets a read-only view of the memory contents.</summary>
    public ReadOnlySpan<byte> Span => _data;

    /// <summary>Gets a writable view of the memory contents for same-assembly fast paths.</summary>
    internal Span<byte> WritableSpan => _data;

    /// <summary>Gets the backing byte array for same-assembly fast paths.</summary>
    internal byte[] Data => _data;

    /// <summary>Copies bytes into the start of the memory.</summary>
    /// <param name="source">Bytes to load.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="source"/> is larger than the memory.</exception>
    public void Load(ReadOnlySpan<byte> source)
    {
        if (source.Length > _data.Length)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"Cannot load {source.Length} bytes into a {_data.Length}-byte memory."),
                nameof(source));
        }

        source.CopyTo(_data);
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return GetSpan(offset, sizeof(byte))[0];
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(GetSpan(offset, sizeof(ushort)));
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(GetSpan(offset, sizeof(uint)));
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return BinaryPrimitives.ReadUInt64BigEndian(GetSpan(offset, sizeof(ulong)));
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        GetSpan(offset, sizeof(byte))[0] = value;
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(GetSpan(offset, sizeof(ushort)), value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(GetSpan(offset, sizeof(uint)), value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        BinaryPrimitives.WriteUInt64BigEndian(GetSpan(offset, sizeof(ulong)), value);
    }

    private Span<byte> GetSpan(uint offset, int width)
    {
        ulong end = offset + (ulong)width;
        if (end > (ulong)_data.Length)
        {
            throw new M2BusAccessException(
                offset,
                width,
                FormattableString.Invariant(
                    $"M2 memory access of {width} byte(s) at offset 0x{offset:X8} exceeds the {_data.Length}-byte memory."));
        }

        return _data.AsSpan(checked((int)offset), width);
    }
}
