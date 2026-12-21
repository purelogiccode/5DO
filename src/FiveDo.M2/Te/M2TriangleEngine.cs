using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA Triangle Engine register file, texture RAM, and palette RAM at
/// physical addresses <c>0x00040000</c> and <c>0x000c0000</c>.
/// </summary>
/// <remarks>
/// This is the M2-phase register/TMEM shell ported from MAME's
/// <c>m2_te_device</c>. Register write modes, interrupt status/enable wiring,
/// TEICntl/TEDCntl control state, 16 KB TRAM, and 256-word PIP RAM are
/// implemented. Command-list execution (list parser, setup engine, edge/span
/// walker, texture mapper, destination blender) is milestone M5.
/// </remarks>
public sealed class M2TriangleEngine : IM2BusDevice, IM2Stateful
{
    private const uint GcMasterMode = 0;
    private const uint GcTeiCntlData = 2;
    private const uint GcTeiCntl = 3;
    private const uint GcTedCntlData = 4;
    private const uint GcTedCntl = 5;
    private const uint GcIntStatus = 9;

    private const uint TeMasterModeReset = 0x0000_0001;
    private const uint TeiCntlRestart = 0x0000_0010;
    private const uint TeiCntlStart = 0x0000_0020;
    private const uint TedCntlLoadTexture = 0x0000_0001;
    private const uint TedCntlJumpAbsolute = 0x0000_0002;
    private const uint TedCntlJumpRelative = 0x0000_0004;
    private const uint TedCntlInterrupt = 0x0000_0008;
    private const uint TedCntlPause = 0x0000_0010;
    private const uint TedCntlSync = 0x0000_0020;
    private const uint IntStatDeferredInstr = 0x0000_0100;
    private const uint IntStatImmediateInstr = 0x0000_0200;
    private const uint IntStatListEnd = 0x0000_0400;
    private const uint IntStatWindowClip = 0x0000_0800;
    private const uint IntStatImmediate = 0x0008_0000;

    private readonly uint[] _gc = new uint[11];
    private readonly uint[] _se = new uint[65];
    private readonly uint[] _es = new uint[39];
    private readonly uint[] _tm = new uint[21];
    private readonly uint[] _db = new uint[34];
    private readonly uint[] _pip = new uint[256];

    /// <summary>Initializes a new instance of the <see cref="M2TriangleEngine"/> class.</summary>
    public M2TriangleEngine()
    {
        Tram = new M2Memory(0x4000);
        Reset();
    }

    /// <summary>Gets the 16 KB texture RAM window mapped at <c>0x000c0000</c>.</summary>
    public M2Memory Tram { get; }

    /// <summary>Gets or sets the callback invoked with the general TE interrupt line.</summary>
    public Action<bool>? GeneralInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the deferred-instruction interrupt line.</summary>
    public Action<bool>? DeferredInstructionInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the immediate-instruction interrupt line.</summary>
    public Action<bool>? ImmediateInstructionInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the list-end interrupt line.</summary>
    public Action<bool>? ListEndInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the window-clip interrupt line.</summary>
    public Action<bool>? WindowClipInterruptHandler { get; set; }

    /// <summary>Gets a value indicating whether the engine state machine is running.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Gets the number of register writes observed for diagnostics.</summary>
    public ulong RegisterWriteCount { get; private set; }

    /// <summary>Resets the register file, TRAM, and PIP RAM to zero.</summary>
    public void Reset()
    {
        Array.Clear(_gc);
        Array.Clear(_se);
        Array.Clear(_es);
        Array.Clear(_tm);
        Array.Clear(_db);
        Array.Clear(_pip);
        IsRunning = false;
        RegisterWriteCount = 0;
        UpdateInterrupts();
    }

    /// <summary>Reads a PIP palette word.</summary>
    /// <param name="index">Word index 0-255.</param>
    /// <returns>The palette word.</returns>
    public uint GetPipWord(int index) => _pip[index & 0xFF];

    /// <summary>Writes a PIP palette word.</summary>
    /// <param name="index">Word index 0-255.</param>
    /// <param name="value">Value to store.</param>
    public void SetPipWord(int index, uint value) => _pip[index & 0xFF] = value;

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
        WriteRegister(offset, M2RegisterLane.InsertByte(ReadWritableValue(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertUInt16(ReadWritableValue(aligned), offset, value));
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
        writer.WriteBoolean(IsRunning);
        writer.WriteUInt64(RegisterWriteCount);
        WriteArray(writer, _gc);
        WriteArray(writer, _se);
        WriteArray(writer, _es);
        WriteArray(writer, _tm);
        WriteArray(writer, _db);
        WriteArray(writer, _pip);
        writer.WriteBytes(Tram.Span);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        IsRunning = reader.ReadBoolean();
        RegisterWriteCount = reader.ReadUInt64();
        ReadArray(reader, _gc);
        ReadArray(reader, _se);
        ReadArray(reader, _es);
        ReadArray(reader, _tm);
        ReadArray(reader, _db);
        ReadArray(reader, _pip);
        byte[] tram = new byte[Tram.Size];
        reader.ReadBytes(tram);
        for (int i = 0; i < tram.Length; i++)
        {
            Tram.WriteByte((uint)i, tram[i]);
        }
    }

    private static void WriteArray(IStateWriter writer, uint[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            writer.WriteUInt32(values[i]);
        }
    }

    private static void ReadArray(IStateReader reader, uint[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadUInt32();
        }
    }

    private uint ReadWritableValue(uint alignedOffset)
    {
        uint wordOffset = alignedOffset >> 2;
        uint unit = (wordOffset >> 11) & 7;
        uint reg = wordOffset & 0x1FF;
        return unit switch
        {
            0 when reg < _gc.Length => _gc[reg],
            1 when reg < _se.Length => _se[reg],
            2 when reg < _es.Length => _es[reg],
            3 when reg < 0x100 => _pip[reg],
            3 when reg - 0x100 < _tm.Length => _tm[reg - 0x100],
            4 when reg < _db.Length => _db[reg],
            _ => 0u,
        };
    }

    private uint ReadRegister(uint offset)
    {
        uint wordOffset = offset >> 2;
        uint unit = (wordOffset >> 11) & 7;
        uint reg = wordOffset & 0x1FF;
        return unit switch
        {
            0 when reg < _gc.Length => _gc[reg],
            1 when reg < _se.Length => _se[reg],
            2 when reg < _es.Length => _es[reg],
            3 when reg < 0x100 => _pip[reg],
            3 when reg - 0x100 < _tm.Length => _tm[reg - 0x100],
            4 when reg < _db.Length => _db[reg],
            _ => 0u,
        };
    }

    private void WriteRegister(uint offset, uint data)
    {
        uint wordOffset = offset >> 2;
        uint unit = (wordOffset >> 11) & 7;
        uint reg = wordOffset & 0x1FF;
        uint mode = (wordOffset >> 9) & 3;
        RegisterWriteCount++;
        switch (unit)
        {
            case 0:
                WriteGcRegister(reg, data, mode);
                break;
            case 1:
                if (reg < _se.Length)
                {
                    _se[reg] = ApplyWriteMode(_se[reg], data, mode);
                }

                break;
            case 2:
                if (reg < _es.Length)
                {
                    _es[reg] = ApplyWriteMode(_es[reg], data, mode);
                }

                break;
            case 3:
                if (reg < 0x100)
                {
                    _pip[reg] = data;
                }
                else if (reg - 0x100 < _tm.Length)
                {
                    _tm[reg - 0x100] = ApplyWriteMode(_tm[reg - 0x100], data, mode);
                }

                break;
            case 4:
                if (reg < _db.Length)
                {
                    _db[reg] = ApplyWriteMode(_db[reg], data, mode);
                }

                break;
        }
    }

    private void WriteGcRegister(uint reg, uint data, uint mode)
    {
        switch (reg)
        {
            case GcMasterMode:
                _gc[GcMasterMode] = ApplyWriteMode(_gc[GcMasterMode], data, mode);
                if ((_gc[GcMasterMode] & TeMasterModeReset) != 0)
                {
                    IsRunning = false;
                }

                break;
            case GcTeiCntl:
                WriteTeiCntl(data, mode);
                break;
            case GcTedCntl:
                WriteTedCntl(data, mode);
                break;
            case GcIntStatus:
                _gc[GcIntStatus] = ApplyWriteMode(_gc[GcIntStatus], data, mode);
                UpdateInterrupts();
                break;
            default:
                if (reg < _gc.Length)
                {
                    _gc[reg] = ApplyWriteMode(_gc[reg], data, mode);
                }

                break;
        }
    }

    private void WriteTeiCntl(uint data, uint mode)
    {
        uint newReg = ApplyWriteMode(0, data, mode);
        _gc[GcMasterMode] = ApplyWriteMode(_gc[GcMasterMode], data, mode);
        if ((newReg & TeiCntlStart) != 0)
        {
            _gc[7] = _gc[GcTeiCntlData];
            IsRunning = true;
            ExecuteStub();
        }
        else if ((newReg & TeiCntlRestart) != 0)
        {
            IsRunning = true;
            ExecuteStub();
        }
    }

    private void WriteTedCntl(uint data, uint mode)
    {
        _gc[GcTedCntl] = ApplyWriteMode(_gc[GcTedCntl], data, mode);
        uint ted = _gc[GcTedCntl];
        if ((ted & TedCntlSync) != 0)
        {
            return;
        }

        if ((ted & TedCntlPause) != 0)
        {
            IsRunning = false;
        }
        else if ((ted & TedCntlInterrupt) != 0)
        {
            _gc[GcIntStatus] |= IntStatImmediate;
            UpdateInterrupts();
        }
        else if ((ted & TedCntlJumpRelative) != 0)
        {
            _gc[7] = unchecked(_gc[7] + _gc[GcTedCntlData]);
        }
        else if ((ted & TedCntlJumpAbsolute) != 0)
        {
            _gc[7] = _gc[GcTedCntlData];
        }
        else if ((ted & TedCntlLoadTexture) != 0)
        {
            // Texture loading is implemented with the Triangle Engine in milestone M5.
        }
    }

    private void ExecuteStub()
    {
        _gc[6] = _gc[7];
        _gc[GcIntStatus] |= IntStatListEnd;
        IsRunning = false;
        UpdateInterrupts();
    }

    private static uint ApplyWriteMode(uint current, uint data, uint mode)
    {
        return mode switch
        {
            0 => data,
            2 => current | data,
            3 => current & ~data,
            1 => throw new NotSupportedException("TE register write mode 1 is invalid."),
            _ => current,
        };
    }

    private void UpdateInterrupts()
    {
        uint status = _gc[9];
        uint enable = _gc[8];
        GeneralInterruptHandler?.Invoke(((status & enable) & 0x0000_FF00) != 0);
        DeferredInstructionInterruptHandler?.Invoke((status & IntStatDeferredInstr) != 0);
        ImmediateInstructionInterruptHandler?.Invoke((status & IntStatImmediateInstr) != 0);
        ListEndInterruptHandler?.Invoke((status & IntStatListEnd) != 0);
        WindowClipInterruptHandler?.Invoke((status & IntStatWindowClip) != 0);
    }
}
