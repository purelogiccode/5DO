using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// DSPP Bulldog host port at physical address <c>0x00060000</c>.
/// </summary>
/// <remarks>
/// Wraps <see cref="DsppCore"/>, MAME's <c>dspp_bulldog_device</c> core. Host word
/// offsets map as follows: <c>0x0000-0x03FF</c> code RAM, <c>0x0400-0x07FF</c>
/// data memory and data-map registers, <c>0x1400-0x17FF</c> DMA stack, and the
/// remaining offsets to the external control register block.
/// </remarks>
public sealed class M2Dspp : IM2BusDevice, IM2Stateful
{
    private readonly DsppCore _core = new();

    /// <summary>Gets or sets the callback invoked with the DSPP host interrupt line state.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<bool>? InterruptHandler
    {
        get => _core.InterruptHandler;
        set => _core.InterruptHandler = value;
    }

    /// <summary>Gets or sets the DSPP DMA byte-read callback into main RAM.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Func<uint, byte>? DmaReadHandler
    {
        get => _core.DmaReadHandler;
        set => _core.DmaReadHandler = value;
    }

    /// <summary>Gets or sets the DSPP DMA byte-write callback into main RAM.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<uint, byte>? DmaWriteHandler
    {
        get => _core.DmaWriteHandler;
        set => _core.DmaWriteHandler = value;
    }

    /// <summary>Gets or sets the callback invoked when a DMA channel rolls to its next buffer.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<int>? DmaRolloverHandler
    {
        get => _core.DmaRolloverHandler;
        set => _core.DmaRolloverHandler = value;
    }

    /// <summary>Gets the DSPP program counter.</summary>
    public ushort Pc => _core.Pc;

    /// <summary>Gets the DSPP 20-bit accumulator register.</summary>
    public uint Acc => _core.Acc;

    /// <summary>Gets the DSPP external control register (<c>DSPX_CONTROL</c>).</summary>
    public uint DspxControl => _core.DspxControl;

    /// <summary>Gets the DSPP host interrupt enable mask.</summary>
    public uint DspxIntEnable => _core.DspxIntEnable;

    /// <summary>Gets the DSPP DMA channel enable mask.</summary>
    public uint ChannelEnable => _core.ChannelEnable;

    /// <summary>Gets the DSPP DMA channel complete mask.</summary>
    public uint ChannelComplete => _core.ChannelComplete;

    /// <summary>Gets the number of unread 16-bit entries in the output FIFO.</summary>
    public int OutputFifoCount => _core.OutputFifoCount;

    /// <summary>Resets the DSPP core registers and FIFOs, retaining internal memories.</summary>
    public void Reset()
    {
        _core.Reset();
    }

    /// <summary>Advances the DSPP core by a number of master clock cycles.</summary>
    /// <param name="cycles">Number of 66.6667 MHz cycles to execute.</param>
    public void RunCycles(int cycles)
    {
        _core.RunCycles(cycles);
    }

    /// <summary>Pops one 16-bit sample from the output FIFO for the DAC timer.</summary>
    /// <returns>The next output sample, or the stale head value on underflow.</returns>
    public ushort ReadOutputFifo()
    {
        return _core.ReadOutputFifo();
    }

    /// <summary>Reads one host word at a DSPP word offset.</summary>
    /// <param name="wordOffset">Host word offset (byte offset divided by four).</param>
    /// <returns>The word read from code, data, DMA or control space.</returns>
    public uint ReadHostWord(uint wordOffset)
    {
        return _core.HostRead(wordOffset);
    }

    /// <summary>Writes one host word at a DSPP word offset.</summary>
    /// <param name="wordOffset">Host word offset (byte offset divided by four).</param>
    /// <param name="value">Value to write.</param>
    public void WriteHostWord(uint wordOffset, uint value)
    {
        _core.HostWrite(wordOffset, value);
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        uint value = _core.HostRead(offset >> 2);
        return M2RegisterLane.ReadByte(value, offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        uint value = _core.HostRead(offset >> 2);
        return M2RegisterLane.ReadUInt16(value, offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return _core.HostRead(offset >> 2);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)_core.HostRead(offset >> 2) << 32) | _core.HostRead((offset + 4) >> 2);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint wordOffset = offset >> 2;
        uint current = _core.HostRead(wordOffset);
        _core.HostWrite(wordOffset, M2RegisterLane.InsertByte(current, offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint wordOffset = offset >> 2;
        uint current = _core.HostRead(wordOffset);
        _core.HostWrite(wordOffset, M2RegisterLane.InsertUInt16(current, offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        _core.HostWrite(offset >> 2, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        _core.HostWrite(offset >> 2, (uint)(value >> 32));
        _core.HostWrite((offset + 4) >> 2, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        _core.Save(writer);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        _core.Load(reader);
    }
}
