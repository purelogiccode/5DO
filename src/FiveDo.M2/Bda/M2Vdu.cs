using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA Video Display Unit registers at physical address <c>0x00030000</c>.
/// </summary>
/// <remarks>
/// Models MAME's <c>m2_vdu_device</c> register file, line-interrupt timers and
/// <c>VLOC</c> beam position. Display-list scanout (the M3 video milestone) is not
/// part of this class yet; <see cref="FrameBuffer0Address"/> and the display-list
/// control registers are stored so the boot path can be validated.
/// </remarks>
public sealed class M2Vdu : IM2BusDevice, IM2Stateful
{
    private const uint RegVloc = 0x00;
    private const uint RegVint = 0x04;
    private const uint RegFv0a = 0x10;
    private const uint RegFv1a = 0x14;
    private const uint RegVcfg = 0x24;
    private const uint RegVrst = 0x34;

    private const uint VlocVCountMask = 0x0000_3FF8;
    private const int VlocVCountShift = 3;

    private const uint VintVint0 = 0x8000_0000;
    private const uint VintVline0Mask = 0x7FF0_0000;
    private const int VintVline0Shift = 20;
    private const uint VintVint1 = 0x0000_8000;
    private const uint VintVline1Mask = 0x0000_7FF0;
    private const int VintVline1Shift = 4;

    private const uint VdcHint = 0x0200_0000;
    private const uint VdcVint = 0x0100_0000;
    private const uint VdcDither = 0x0040_0000;
    private const uint VdcMtxbyp = 0x0020_0000;

    private const uint AvdiHstartMask = 0xFFE0_0000;
    private const uint AvdiHwidthMask = 0x0003_FF80;
    private const uint AvdiHdouble = 0x0000_0008;
    private const uint AvdiVdouble = 0x0000_0004;
    private const int AvdiHstartShift = 21;
    private const int AvdiHwidthShift = 7;

    private const uint VdliBypasstype = 0x1000_0000;
    private const uint VdliFbformat = 0x0400_0000;
    private const uint VdliOnevintdis = 0x0040_0000;
    private const uint VdliRandomdither = 0x0020_0000;

    private const uint VrstDvereset = 0x0000_0002;
    private const uint VrstVidreset = 0x0000_0001;

    private const uint VdlDc1 = 0x1000_0000;
    private const uint VdlDcHintctlMask = 0x0006_0000;
    private const int VdlDcHintctlShift = 17;
    private const uint VdlDcVintctlMask = 0x0001_8000;
    private const int VdlDcVintctlShift = 15;
    private const uint VdlDcDitherctlMask = 0x0000_1800;
    private const int VdlDcDitherctlShift = 11;
    private const uint VdlDcMtxbypctlMask = 0x0000_0600;
    private const int VdlDcMtxbypctlShift = 9;
    private const uint VdlCtlDisable = 0;
    private const uint VdlCtlEnable = 1;

    private const uint VdlAvHstartMask = 0x1FFC_0000;
    private const int VdlAvHstartShift = 18;
    private const uint VdlAvLdHstart = 0x0002_0000;
    private const uint VdlAvHwidthMask = 0x0001_FFC0;
    private const int VdlAvHwidthShift = 6;
    private const uint VdlAvLdHwidth = 0x0000_0020;
    private const uint VdlAvHdouble = 0x0000_0010;
    private const uint VdlAvVdouble = 0x0000_0008;
    private const uint VdlAvLdHdouble = 0x0000_0004;
    private const uint VdlAvLdVdouble = 0x0000_0002;

    private const uint VdlLcFbformat = 0x0080_0000;
    private const uint VdlLcOnevintdis = 0x0008_0000;
    private const uint VdlLcRandomdither = 0x0004_0000;
    private const uint VdlLcLdBypasstype = 0x0000_2000;
    private const uint VdlLcLdFbformat = 0x0000_1000;

    private readonly M2Scheduler _scheduler;
    private readonly M2Timer _vint0Timer;
    private readonly M2Timer _vint1Timer;
    private readonly int _vstart;
    private readonly int _vtotal;

    private uint _vint;
    private uint _vdc0;
    private uint _vdc1;
    private uint _fv0a;
    private uint _fv1a;
    private uint _avdi;
    private uint _vdli;
    private uint _vcfg;
    private uint _dmt0;
    private uint _dmt1;
    private uint _lfsr;
    private uint _vrst;

    /// <summary>Initializes a new instance of the <see cref="M2Vdu"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="timing">Raster timing for the board.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public M2Vdu(M2Scheduler scheduler, M2ScreenTiming timing)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(timing);
        _scheduler = scheduler;
        Timing = timing;
        _vstart = timing.VisibleY;
        _vtotal = timing.VisibleY + timing.VisibleHeight;
        _vint0Timer = scheduler.CreateTimer("vdu-vint0", OnVint0Timer);
        _vint1Timer = scheduler.CreateTimer("vdu-vint1", OnVint1Timer);
        Reset();
    }

    /// <summary>Gets the raster timing used by this VDU.</summary>
    public M2ScreenTiming Timing { get; }

    /// <summary>Gets or sets the callback invoked with the VINT0 line state.</summary>
    public Action<bool>? Vint0Handler { get; set; }

    /// <summary>Gets or sets the callback invoked with the VINT1 line state.</summary>
    public Action<bool>? Vint1Handler { get; set; }

    /// <summary>Gets the VINT register.</summary>
    public uint Vint => _vint;

    /// <summary>Gets the VDC0 register.</summary>
    public uint Vdc0 => _vdc0;

    /// <summary>Gets the VDC1 register.</summary>
    public uint Vdc1 => _vdc1;

    /// <summary>Gets the primary frame buffer address register (FV0A).</summary>
    public uint FrameBuffer0Address => _fv0a;

    /// <summary>Gets the secondary frame buffer address register (FV1A).</summary>
    public uint FrameBuffer1Address => _fv1a;

    /// <summary>Gets the AVDI register.</summary>
    public uint Avdi => _avdi;

    /// <summary>Gets the VDLI register.</summary>
    public uint Vdli => _vdli;

    /// <summary>Gets the VCFG register.</summary>
    public uint Vcfg => _vcfg;

    /// <summary>Gets the DMT0 register.</summary>
    public uint Dmt0 => _dmt0;

    /// <summary>Gets the DMT1 register.</summary>
    public uint Dmt1 => _dmt1;

    /// <summary>Gets the LFSR register.</summary>
    public uint Lfsr => _lfsr;

    /// <summary>Gets the VRST register.</summary>
    public uint Vrst => _vrst;

    /// <summary>Resets the VDU registers and cancels line-interrupt timers.</summary>
    public void Reset()
    {
        _vint = 0;
        _vdc0 = 0;
        _vdc1 = 0;
        _fv0a = 0;
        _fv1a = 0;
        _avdi = 0;
        _vdli = 0;
        _vcfg = 0;
        _dmt0 = 0;
        _dmt1 = 0;
        _lfsr = 0;
        _vrst = 0;
        _vint0Timer.Cancel();
        _vint1Timer.Cancel();
    }

    /// <summary>Returns the VLOC register value (beam position) at the current scheduler time.</summary>
    /// <returns>The VLOC register value.</returns>
    public uint ReadVloc()
    {
        uint screenPos = (uint)Timing.Vpos(_scheduler.Time);
        uint vpos = ((screenPos + (uint)_vstart) % (uint)_vtotal) + 1;
        return (vpos << VlocVCountShift) & VlocVCountMask;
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
        WriteRegister(offset, M2RegisterLane.InsertByte(ReadWritableLaneValue(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertUInt16(ReadWritableLaneValue(aligned), offset, value));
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
        writer.WriteUInt32(_vint);
        writer.WriteUInt32(_vdc0);
        writer.WriteUInt32(_vdc1);
        writer.WriteUInt32(_fv0a);
        writer.WriteUInt32(_fv1a);
        writer.WriteUInt32(_avdi);
        writer.WriteUInt32(_vdli);
        writer.WriteUInt32(_vcfg);
        writer.WriteUInt32(_dmt0);
        writer.WriteUInt32(_dmt1);
        writer.WriteUInt32(_lfsr);
        writer.WriteUInt32(_vrst);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _vint = reader.ReadUInt32();
        _vdc0 = reader.ReadUInt32();
        _vdc1 = reader.ReadUInt32();
        _fv0a = reader.ReadUInt32();
        _fv1a = reader.ReadUInt32();
        _avdi = reader.ReadUInt32();
        _vdli = reader.ReadUInt32();
        _vcfg = reader.ReadUInt32();
        _dmt0 = reader.ReadUInt32();
        _dmt1 = reader.ReadUInt32();
        _lfsr = reader.ReadUInt32();
        _vrst = reader.ReadUInt32();
    }

    private uint ReadWritableLaneValue(uint alignedOffset)
    {
        return alignedOffset switch
        {
            RegVint => _vint,
            RegFv0a => _fv0a,
            RegFv1a => _fv1a,
            RegVcfg => _vcfg,
            RegVrst => _vrst,
            _ => 0u,
        };
    }

    private uint ReadRegister(uint offset)
    {
        uint byteOffset = offset & ~3u;
        return byteOffset switch
        {
            RegVloc => ReadVloc(),
            RegVint => _vint,
            _ => 0u,
        };
    }

    private void WriteRegister(uint offset, uint data)
    {
        uint raw = offset & ~3u;
        bool clear = (raw & 0x400) != 0;
        uint byteOffset = raw & ~0x400u;
        switch (byteOffset)
        {
            case RegVint:
                WriteVint(data, clear);
                break;
            case RegFv0a:
                _fv0a = data;
                break;
            case RegFv1a:
                _fv1a = data;
                break;
            case RegVcfg:
                _vcfg = data;
                break;
            case RegVrst:
                _vrst = data;
                break;
        }
    }

    private void WriteVint(uint data, bool clear)
    {
        uint old = _vint;
        if (clear)
        {
            _vint &= ~data;
        }
        else
        {
            _vint = data;
        }

        if ((_vint & VintVline0Mask) != (old & VintVline0Mask))
        {
            SetVintTimer(0);
        }

        if ((_vint & VintVline1Mask) != (old & VintVline1Mask))
        {
            SetVintTimer(1);
        }

        if ((old & VintVint0) != 0 && (_vint & VintVint0) == 0)
        {
            Vint0Handler?.Invoke(false);
        }

        if ((old & VintVint1) != 0 && (_vint & VintVint1) == 0)
        {
            Vint1Handler?.Invoke(false);
        }
    }

    private void OnVint0Timer(ulong param)
    {
        _vint |= VintVint0;
        Vint0Handler?.Invoke(true);
        SetVintTimer(0);
    }

    private void OnVint1Timer(ulong param)
    {
        _vint |= VintVint1;
        Vint1Handler?.Invoke(true);
        SetVintTimer(1);
    }

    private void SetVintTimer(int id)
    {
        uint v = id == 0 ? (_vint & VintVline0Mask) >> VintVline0Shift : (_vint & VintVline1Mask) >> VintVline1Shift;
        M2Timer timer = id == 0 ? _vint0Timer : _vint1Timer;
        if (v == 0)
        {
            timer.Cancel();
            return;
        }

        uint vadj = (v - 1 + (uint)(_vtotal - _vstart)) % (uint)_vtotal;
        ulong delay = Timing.TicksUntilPos(_scheduler.Time, (int)vadj);
        timer.Schedule(delay);
    }

    /// <summary>Applies a VDL display-control word to VDC0/VDC1, matching MAME's parser.</summary>
    /// <param name="command">Display-control command word.</param>
    public void ParseDisplayControlWord(uint command)
    {
        ref uint vdc = ref ((command & VdlDc1) != 0 ? ref _vdc1 : ref _vdc0);
        ApplyVdcField(ref vdc, VdcHint, (command & VdlDcHintctlMask) >> VdlDcHintctlShift);
        ApplyVdcField(ref vdc, VdcVint, (command & VdlDcVintctlMask) >> VdlDcVintctlShift);
        ApplyVdcField(ref vdc, VdcDither, (command & VdlDcDitherctlMask) >> VdlDcDitherctlShift);
        ApplyVdcField(ref vdc, VdcMtxbyp, (command & VdlDcMtxbypctlMask) >> VdlDcMtxbypctlShift);
    }

    /// <summary>Applies a VDL audio/video word to AVDI, matching MAME's parser.</summary>
    /// <param name="command">Audio/video command word.</param>
    public void ParseAvWord(uint command)
    {
        if ((command & VdlAvLdHstart) != 0)
        {
            uint hstart = (command & VdlAvHstartMask) >> VdlAvHstartShift;
            _avdi &= ~AvdiHstartMask;
            _avdi |= hstart << AvdiHstartShift;
        }

        if ((command & VdlAvLdHwidth) != 0)
        {
            uint hwidth = (command & VdlAvHwidthMask) >> VdlAvHwidthShift;
            _avdi &= ~AvdiHwidthMask;
            _avdi |= hwidth << AvdiHwidthShift;
        }

        if ((command & VdlAvLdHdouble) != 0)
        {
            if ((command & VdlAvHdouble) != 0)
            {
                _avdi |= AvdiHdouble;
            }
            else
            {
                _avdi &= ~AvdiHdouble;
            }
        }

        if ((command & VdlAvLdVdouble) != 0)
        {
            if ((command & VdlAvVdouble) != 0)
            {
                _avdi |= AvdiVdouble;
            }
            else
            {
                _avdi &= ~AvdiVdouble;
            }
        }
    }

    /// <summary>Applies a VDL list-control word to VDLI, matching MAME's parser.</summary>
    /// <param name="command">List-control command word.</param>
    public void ParseListControlWord(uint command)
    {
        if ((command & VdlLcLdBypasstype) != 0)
        {
            _vdli &= ~VdliBypasstype;
            _vdli |= (command & VdliBypasstype) == VdliBypasstype ? VdliBypasstype : 0u;
        }

        if ((command & VdlLcLdFbformat) != 0)
        {
            _vdli &= ~VdliFbformat;
            _vdli |= (command & VdlLcFbformat) == VdlLcFbformat ? VdliFbformat : 0u;
        }

        if ((command & VdlLcRandomdither) != 0)
        {
            _vdli |= VdliRandomdither;
        }
        else
        {
            _vdli &= ~VdliRandomdither;
        }

        if ((command & VdlLcOnevintdis) != 0)
        {
            _vdli |= VdliOnevintdis;
        }
        else
        {
            _vdli &= ~VdliOnevintdis;
        }
    }

    /// <summary>Gets a value indicating whether the video display is reset.</summary>
    public bool IsDisplayReset => (_vrst & (VrstVidreset | VrstDvereset)) != 0;

    private static void ApplyVdcField(ref uint vdc, uint field, uint value)
    {
        if (value == VdlCtlEnable)
        {
            vdc |= field;
        }
        else if (value == VdlCtlDisable)
        {
            vdc &= ~field;
        }
    }
}
