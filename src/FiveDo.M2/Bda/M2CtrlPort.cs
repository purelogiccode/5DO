using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA control port at physical address <c>0x00070000</c>.
/// </summary>
/// <remarks>
/// MAME's <c>m2_ctrlport_device</c> returns <c>machine().rand()</c> on reads and
/// ignores writes. The core uses a deterministic xorshift generator so save states
/// and replay remain reproducible without host randomness.
/// </remarks>
public sealed class M2CtrlPort : IM2BusDevice, IM2Stateful
{
    private const uint DefaultSeed = 0x6D2B_79F5;

    private uint _state;

    /// <summary>Initializes a new instance of the <see cref="M2CtrlPort"/> class.</summary>
    public M2CtrlPort()
    {
        Reset();
    }

    /// <summary>Gets the number of 32-bit reads performed.</summary>
    public ulong ReadCount { get; private set; }

    /// <summary>Resets the pseudo-random generator to its deterministic power-on seed.</summary>
    public void Reset()
    {
        _state = DefaultSeed;
        ReadCount = 0;
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(Next(), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(Next(), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return Next();
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)Next() << 32) | Next();
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_state);
        writer.WriteUInt64(ReadCount);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _state = reader.ReadUInt32();
        if (_state == 0)
        {
            _state = DefaultSeed;
        }

        ReadCount = reader.ReadUInt64();
    }

    private uint Next()
    {
        uint value = _state;
        value ^= value << 13;
        value ^= value >> 17;
        value ^= value << 5;
        _state = value;
        ReadCount++;
        return value;
    }
}
