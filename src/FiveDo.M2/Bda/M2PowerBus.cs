using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA PowerBus interrupt controller at physical address <c>0x00010000</c>.
/// </summary>
/// <remarks>
/// Models MAME's <c>m2_powerbus_device</c>: interrupt enable set/clear at offset
/// <c>0x40</c>, interrupt status at <c>0x50</c> and error status at <c>0x60</c>.
/// Bit 10 of the register offset selects set (0) or clear (1) mode for writes.
/// </remarks>
public sealed class M2PowerBus : IM2BusDevice, IM2Stateful
{
    private const uint RegIntEnableSet = 0x40;
    private const uint RegIntStatus = 0x50;
    private const uint RegErrorStatus = 0x60;
    private const uint ClearModeBit = 0x400;

    private uint _control;
    private uint _intEnable;
    private uint _intStatus;
    private uint _errStatus;
    private uint _errAddress;

    /// <summary>Gets or sets the callback invoked with the aggregate interrupt line state.</summary>
    public Action<bool>? InterruptHandler { get; set; }

    /// <summary>Gets the interrupt enable register.</summary>
    public uint InterruptEnable => _intEnable;

    /// <summary>Gets the interrupt status register.</summary>
    public uint InterruptStatus => _intStatus;

    /// <summary>Gets the error status register.</summary>
    public uint ErrorStatus => _errStatus;

    /// <summary>Gets the error address register.</summary>
    public uint ErrorAddress => _errAddress;

    /// <summary>Sets or clears an interrupt status line.</summary>
    /// <param name="line">Interrupt line number (0-31).</param>
    /// <param name="asserted"><see langword="true"/> to assert the line; <see langword="false"/> to clear it.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="line"/> is outside 0-31.</exception>
    public void SetInterruptLine(int line, bool asserted)
    {
        if ((uint)line >= 32)
        {
            throw new ArgumentOutOfRangeException(nameof(line), line, "PowerBus interrupt line must be in the range 0-31.");
        }

        uint mask = 1u << line;
        if (asserted)
        {
            _intStatus |= mask;
        }
        else
        {
            _intStatus &= ~mask;
        }

        UpdateInterrupts();
    }

    /// <summary>Resets the controller registers.</summary>
    public void Reset()
    {
        _control = 0;
        _intEnable = 0;
        _intStatus = 0;
        _errStatus = 0;
        _errAddress = 0;
        UpdateInterrupts();
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(ReadRegister(offset), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(ReadRegister(offset), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ReadRegister(offset);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadRegister(offset) << 32) | ReadRegister(offset + 4);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertByte(ReadRegister(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertUInt16(ReadRegister(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteRegister(offset, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteRegister(offset, (uint)(value >> 32));
        WriteRegister(offset + 4, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_control);
        writer.WriteUInt32(_intEnable);
        writer.WriteUInt32(_intStatus);
        writer.WriteUInt32(_errStatus);
        writer.WriteUInt32(_errAddress);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _control = reader.ReadUInt32();
        _intEnable = reader.ReadUInt32();
        _intStatus = reader.ReadUInt32();
        _errStatus = reader.ReadUInt32();
        _errAddress = reader.ReadUInt32();
    }

    private uint ReadRegister(uint offset)
    {
        uint byteOffset = offset & ~3u;
        return byteOffset switch
        {
            RegIntEnableSet => _intEnable,
            RegIntStatus => _intStatus,
            _ => 0u,
        };
    }

    private void WriteRegister(uint offset, uint data)
    {
        uint raw = offset & ~3u;
        bool clear = (raw & ClearModeBit) != 0;
        uint byteOffset = raw & ~ClearModeBit;
        switch (byteOffset)
        {
            case RegIntEnableSet:
                if (clear)
                {
                    _intEnable &= ~data;
                }
                else
                {
                    _intEnable |= data;
                }

                UpdateInterrupts();
                break;
            case RegErrorStatus:
                if (clear)
                {
                    _intStatus &= ~data;
                }
                else if (data == 1)
                {
                    _intStatus |= 1;
                }

                UpdateInterrupts();
                break;
        }
    }

    private void UpdateInterrupts()
    {
        InterruptHandler?.Invoke((_intStatus & _intEnable) != 0);
    }
}
