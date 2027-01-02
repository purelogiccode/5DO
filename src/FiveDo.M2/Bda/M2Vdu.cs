using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA Video Display Unit registers at physical address <c>0x00030000</c>.
/// </summary>
/// <remarks>
/// Models MAME's <c>m2_vdu_device</c> register file, line-interrupt timers,
/// <c>VLOC</c> beam position, display-list parser and scanout, and extends it for
/// the home two-field 480i timing with <c>VLOC</c> video-field readback, alternating
/// <c>FV0A</c>/<c>FV1A</c> field display lists, and combined interlaced frames.
/// Rendering reads frame-buffer and display-list words through the physical main-RAM
/// window and produces <see cref="M2RawFrame"/> snapshots in BGRA8888 layout.
/// </remarks>
public sealed class M2Vdu : IM2BusDevice, IM2Stateful
{
    private const uint RegVloc = 0x00;
    private const uint RegVint = 0x04;
    private const uint RegVdc0 = 0x08;
    private const uint RegVdc1 = 0x0C;
    private const uint RegFv0a = 0x10;
    private const uint RegFv1a = 0x14;
    private const uint RegAvdi = 0x1C;
    private const uint RegVdli = 0x20;
    private const uint RegVcfg = 0x24;
    private const uint RegDmt0 = 0x28;
    private const uint RegDmt1 = 0x2C;
    private const uint RegLfsr = 0x30;
    private const uint RegVrst = 0x34;

    private const uint VlocVCountMask = 0x0000_3FF8;
    private const int VlocVCountShift = 3;
    private const uint VlocVideoField = 0x0000_4000;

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

    private const uint VdlDmaModMask = 0xFF00_0000;
    private const int VdlDmaModShift = 24;
    private const uint VdlDmaEnable = 0x0020_0000;
    private const uint VdlDmaNwordsMask = 0x0000_7E00;
    private const int VdlDmaNwordsShift = 9;
    private const uint VdlDmaNlinesMask = 0x0000_01FF;
    private const uint VdlCommandTypeMask = 0xE000_0000;
    private const uint VdlDcType = 0x8000_0000;
    private const uint VdlAvType = 0xA000_0000;
    private const uint VdlLcType = 0xC000_0000;
    private const uint VdlNop = 0xE100_0000;
    private const uint OpaqueBlack = 0xFF00_0000;

    private readonly M2Scheduler _scheduler;
    private bool _vlocCacheValid;
    private bool _vlocCacheVideoField;
    private ulong _vlocCacheStart;
    private ulong _vlocCacheEnd;
    private readonly M2Memory? _videoMemory;
    private readonly M2Timer _vint0Timer;
    private readonly M2Timer _vint1Timer;
    private readonly M2Timer _frameTimer;
    private readonly int _htotal;
    private readonly int _vstart;
    private readonly int _vtotal;

    private IM2FrameSink? _frameSink;
    private long _frameSequence;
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
        : this(scheduler, timing, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="M2Vdu"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="timing">Raster timing for the board.</param>
    /// <param name="videoMemory">Shared main RAM used for display-list and frame-buffer reads.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public M2Vdu(M2Scheduler scheduler, M2ScreenTiming timing, M2Memory? videoMemory)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(timing);
        _scheduler = scheduler;
        _videoMemory = videoMemory;
        Timing = timing;
        _htotal = timing.VisibleX + timing.VisibleWidth;
        _vstart = timing.VisibleY;
        _vtotal = timing.VisibleY + timing.VisibleHeight;
        _vint0Timer = scheduler.CreateTimer("vdu-vint0", OnVint0Timer);
        _vint1Timer = scheduler.CreateTimer("vdu-vint1", OnVint1Timer);
        _frameTimer = scheduler.CreateTimer("vdu-frame", OnFrameTimer);
        Reset();
    }

    /// <summary>Gets the raster timing used by this VDU.</summary>
    public M2ScreenTiming Timing { get; }

    /// <summary>
    /// Gets or sets optional host-only phase timings for VDU frame rendering.
    /// </summary>
    /// <remarks>Timings are never serialized into save states and do not affect rendering.</remarks>
    public M2PerformanceTimings? PerformanceTimings { get; set; }

    /// <summary>Gets or sets the sink that receives rendered frames.</summary>
    /// <remarks>
    /// Progressive timings submit one field-sized frame per timing period. Two-field
    /// timings submit one combined interlaced frame after each field pair. Attaching a
    /// sink arms the frame timer; clearing it cancels the timer. The sink is host state
    /// and is not serialized.
    /// </remarks>
    public IM2FrameSink? FrameSink
    {
        get => _frameSink;
        set
        {
            if (ReferenceEquals(_frameSink, value))
            {
                return;
            }

            _frameSink = value;
            if (value is null)
            {
                _frameTimer.Cancel();
            }
            else
            {
                ScheduleNextFrameTimer();
            }
        }
    }

    /// <summary>Gets the sequence number assigned to the next frame delivered to <see cref="FrameSink"/>.</summary>
    public long FrameSequence => _frameSequence;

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

    /// <summary>Resets the VDU registers and cancels line-interrupt and frame timers.</summary>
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
        _frameSequence = 0;
        _vlocCacheValid = false;
        _vlocCacheVideoField = false;
        _vint0Timer.Cancel();
        _vint1Timer.Cancel();
        _frameTimer.Cancel();
        if (_frameSink is not null)
        {
            ScheduleNextFrameTimer();
        }
    }

    /// <summary>Returns the VLOC register value (beam position) at the current scheduler time.</summary>
    /// <returns>The VLOC register value.</returns>
    public uint ReadVloc()
    {
        ulong tick = _scheduler.Time;
        if (!_vlocCacheValid || tick < _vlocCacheStart || tick >= _vlocCacheEnd)
        {
            ulong frame = Timing.FrameAt(tick);
            _vlocCacheStart = Timing.FrameStartTick(frame);
            _vlocCacheEnd = frame == ulong.MaxValue ? ulong.MaxValue : Timing.FrameStartTick(frame + 1);
            _vlocCacheVideoField = Timing.FieldsPerFrame == 2 && (frame & 1) != 0;
            _vlocCacheValid = true;
        }

        uint screenPos = (uint)Timing.VposFromFrameStart(tick, _vlocCacheStart);
        uint vpos = ((screenPos + (uint)_vstart) % (uint)_vtotal) + 1;
        uint value = (vpos << VlocVCountShift) & VlocVCountMask;
        return _vlocCacheVideoField ? value | VlocVideoField : value;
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
        writer.WriteInt64(_frameSequence);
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
        _frameSequence = reader.ReadInt64();
        _vlocCacheValid = false;
        _vlocCacheVideoField = false;
    }

    /// <summary>Renders one field-sized raw frame from the current VDU registers and main RAM.</summary>
    /// <param name="sequence">Sequence number to attach to the resulting frame.</param>
    /// <returns>A full-raster BGRA8888 field frame with the visible area recorded as its crop.</returns>
    /// <remarks>
    /// On interlaced timings this renders the current field's VDL: FV0A while
    /// <c>VLOC</c>'s video-field bit is clear and FV1A while it is set. The
    /// result is the coherent field preview; use <see cref="RenderInterlacedFrame"/>
    /// to interleave both fields into a full-height 480i frame.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Thrown when the VDU was created without video memory.</exception>
    /// <exception cref="InvalidDataException">Thrown when a display list is malformed or cannot cover the raster.</exception>
    public M2RawFrame RenderFrame(long sequence)
    {
        if (PerformanceTimings is not { } timings)
        {
            return RenderFrameCore(sequence);
        }

        long start = Stopwatch.GetTimestamp();
        try
        {
            return RenderFrameCore(sequence);
        }
        finally
        {
            timings.AddVduRender(Stopwatch.GetTimestamp() - start);
        }
    }

    private M2RawFrame RenderFrameCore(long sequence)
    {
        int width = Timing.Width;
        int height = Timing.Height;
        byte[] bytes = new byte[checked(width * height * 4)];
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bytes);
        pixels.Fill(OpaqueBlack);

        uint vdlAddress = CurrentVideoField() == 0 ? _fv0a : _fv1a;
        if ((_vrst & (VrstVidreset | VrstDvereset)) == 0 && vdlAddress != 0)
        {
            RenderDisplayLists(pixels, vdlAddress, 0, 1);
        }

        var crop = new M2FrameCrop(Timing.VisibleX, Timing.VisibleY, Timing.VisibleWidth, Timing.VisibleHeight);
        return new M2RawFrame(width, height, width * 4, M2PixelFormat.Bgra8888, sequence, bytes, crop);
    }

    /// <summary>Renders a complete interlaced frame from both field display lists.</summary>
    /// <param name="sequence">Sequence number to attach to the resulting frame.</param>
    /// <returns>A full-raster BGRA8888 frame with the 480-line visible area recorded as its crop.</returns>
    /// <remarks>
    /// Hardware field 0 scans FV0A into odd frame lines and hardware field 1 scans
    /// FV1A into even frame lines; this matches the field phase used by the
    /// Portfolio graphics folio and the retail FZ-35S boot VDLs. The two field
    /// display lists are parsed and rasterized in field order.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown for a non-interlaced timing preset or when the VDU was created
    /// without video memory.
    /// </exception>
    /// <exception cref="InvalidDataException">Thrown when a display list is malformed or cannot cover the raster.</exception>
    public M2RawFrame RenderInterlacedFrame(long sequence)
    {
        if (PerformanceTimings is not { } timings)
        {
            return RenderInterlacedFrameCore(sequence);
        }

        long start = Stopwatch.GetTimestamp();
        try
        {
            return RenderInterlacedFrameCore(sequence);
        }
        finally
        {
            timings.AddVduRender(Stopwatch.GetTimestamp() - start);
        }
    }

    private M2RawFrame RenderInterlacedFrameCore(long sequence)
    {
        if (Timing.FieldsPerFrame != 2)
        {
            throw new InvalidOperationException("Interlaced frame rendering requires a two-field timing preset.");
        }

        int width = Timing.Width;
        int height = checked(Timing.Height * 2);
        byte[] bytes = new byte[checked(width * height * 4)];
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bytes);
        pixels.Fill(OpaqueBlack);

        if ((_vrst & (VrstVidreset | VrstDvereset)) == 0)
        {
            if (_fv0a != 0)
            {
                RenderDisplayLists(pixels, _fv0a, 1, 2);
            }

            if (_fv1a != 0)
            {
                RenderDisplayLists(pixels, _fv1a, 0, 2);
            }
        }

        var crop = new M2FrameCrop(
            Timing.VisibleX,
            Timing.VisibleY * 2,
            Timing.VisibleWidth,
            Timing.VisibleHeight * 2);
        return new M2RawFrame(width, height, width * 4, M2PixelFormat.Bgra8888, sequence, bytes, crop);
    }

    /// <summary>Schedules the frame timer after a state load when video output is attached.</summary>
    internal void OnStateLoaded()
    {
        if (_frameSink is not null && !_frameTimer.IsScheduled)
        {
            ScheduleNextFrameTimer();
        }
    }

    private uint ReadWritableLaneValue(uint alignedOffset)
    {
        return alignedOffset switch
        {
            RegVint => _vint,
            RegVdc0 => _vdc0,
            RegVdc1 => _vdc1,
            RegFv0a => _fv0a,
            RegFv1a => _fv1a,
            RegAvdi => _avdi,
            RegVdli => _vdli,
            RegVcfg => _vcfg,
            RegDmt0 => _dmt0,
            RegDmt1 => _dmt1,
            RegLfsr => _lfsr,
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
            RegVdc0 => _vdc0,
            RegVdc1 => _vdc1,
            RegFv0a => _fv0a,
            RegFv1a => _fv1a,
            RegAvdi => _avdi,
            RegVdli => _vdli,
            RegVcfg => _vcfg,
            RegDmt0 => _dmt0,
            RegDmt1 => _dmt1,
            RegLfsr => _lfsr,
            RegVrst => _vrst,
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
            case RegVdc0:
            case RegVdc1:
            case RegFv0a:
            case RegFv1a:
            case RegAvdi:
            case RegVdli:
            case RegVcfg:
            case RegDmt0:
            case RegDmt1:
            case RegLfsr:
            case RegVrst:
                SetRegisterValue(byteOffset, data);
                break;
        }
    }

    private void SetRegisterValue(uint byteOffset, uint data)
    {
        switch (byteOffset)
        {
            case RegVdc0:
                _vdc0 = data;
                break;
            case RegVdc1:
                _vdc1 = data;
                break;
            case RegFv0a:
                _fv0a = data;
                break;
            case RegFv1a:
                _fv1a = data;
                break;
            case RegAvdi:
                _avdi = data;
                break;
            case RegVdli:
                _vdli = data;
                break;
            case RegVcfg:
                _vcfg = data;
                break;
            case RegDmt0:
                _dmt0 = data;
                break;
            case RegDmt1:
                _dmt1 = data;
                break;
            case RegLfsr:
                _lfsr = data;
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

    private void ScheduleNextFrameTimer()
    {
        ulong nextFrame = Timing.FrameAt(_scheduler.Time) + 1;
        _frameTimer.ScheduleAt(Timing.FrameStartTick(nextFrame));
    }

    private int CurrentVideoField()
    {
        return Timing.FieldsPerFrame == 2 ? (int)(Timing.FrameAt(_scheduler.Time) & 1) : 0;
    }

    private void OnFrameTimer(ulong param)
    {
        if (_frameSink is null)
        {
            return;
        }

        if (Timing.FieldsPerFrame == 2)
        {
            // Emit one combined 480i frame after each completed field pair.
            ulong frame = Timing.FrameAt(_scheduler.Time);
            if (frame > 0 && (frame & 1) == 0)
            {
                M2RawFrame interlaced = RenderInterlacedFrame(_frameSequence);
                _frameSequence++;
                _frameSink.Submit(interlaced);
            }
        }
        else
        {
            M2RawFrame frame = RenderFrame(_frameSequence);
            _frameSequence++;
            _frameSink.Submit(frame);
        }

        if (_frameSink is not null)
        {
            ScheduleNextFrameTimer();
        }
    }

    private void RenderDisplayLists(Span<uint> pixels, uint vdlAddress, int rowBase, int rowStep)
    {
        uint address = vdlAddress;
        int v = 0;
        while (v < _vtotal)
        {
            uint dmaControl = ReadBus32(address);
            uint lower = ReadBus32(address + 4);
            _ = ReadBus32(address + 8);
            uint next = ReadBus32(address + 12);
            address += 16;

            uint wordCount = (dmaControl & VdlDmaNwordsMask) >> VdlDmaNwordsShift;
            if (wordCount < 4)
            {
                throw new InvalidDataException(
                    FormattableString.Invariant($"VDU display list at 0x{address - 16:X8} has invalid word count {wordCount}."));
            }

            int words = (int)(wordCount - 4);
            int lines = (int)(dmaControl & VdlDmaNlinesMask);
            if (lines > 0)
            {
                int end = v + lines;
                if (end > _vtotal)
                {
                    // Matches MAME m2_vdu_device::screen_update, which uses the overflow
                    // count here; changing it alters real-title frame hashes.
                    lines = end - _vtotal;
                }
            }
            else
            {
                lines = _vtotal - v;
            }

            for (int i = 0; i < words; i++)
            {
                uint command = ReadBus32(address);
                address += 4;
                switch (command & VdlCommandTypeMask)
                {
                    case VdlDcType:
                        ParseDisplayControlWord(command);
                        break;
                    case VdlAvType:
                        ParseAvWord(command);
                        break;
                    case VdlLcType:
                        ParseListControlWord(command);
                        break;
                    default:
                        if (command != VdlNop)
                        {
                            throw new InvalidDataException(
                                FormattableString.Invariant($"VDU display list at 0x{address - 4:X8} contains unknown command 0x{command:X8}."));
                        }

                        break;
                }
            }

            if ((dmaControl & VdlDmaEnable) != 0)
            {
                bool hdouble = (_avdi & AvdiHdouble) != 0;
                // On the two-field home timing the graphics folio uses VDOUBLE
                // as a vertical-averaging marker alongside VDC VINT; vertical
                // doubling there comes from interleaving FV0A/FV1A fields, not
                // from repeating a scanline inside one 240-line field.
                bool vdouble = Timing.FieldsPerFrame == 1 && (_avdi & AvdiVdouble) != 0;
                uint source = lower;
                uint mod = ((dmaControl & VdlDmaModMask) >> VdlDmaModShift) << 5;
                for (int line = 0; line < lines; line++)
                {
                    int repeats = vdouble ? 2 : 1;
                    for (int y = 0; y < repeats; y++)
                    {
                        if (v >= Timing.Height)
                        {
                            throw new InvalidDataException(
                                FormattableString.Invariant($"VDU display list at 0x{address - 16:X8} draws past raster row {Timing.Height}."));
                        }

                        if (hdouble)
                        {
                            DrawScanlineDouble(pixels, v, source, rowBase, rowStep);
                        }
                        else
                        {
                            DrawScanline(pixels, v, source, rowBase, rowStep);
                        }

                        v++;
                    }

                    source += mod;
                }
            }
            else
            {
                int end = v + lines;
                if (end > Timing.Height)
                {
                    throw new InvalidDataException(
                        FormattableString.Invariant($"VDU display list at 0x{address - 16:X8} blanks past raster row {Timing.Height}."));
                }

                // Rows are pre-filled with opaque black; the blank block only consumes raster lines.
                v = end;
            }

            address = next;
        }
    }

    private void DrawScanline(Span<uint> pixels, int y, uint source, int rowBase, int rowStep)
    {
        Span<uint> row = pixels.Slice((rowBase + (y * rowStep)) * Timing.Width, Timing.Width);
        int hs = (int)((_avdi & AvdiHstartMask) >> AvdiHstartShift);
        int hw = (int)((_avdi & AvdiHwidthMask) >> AvdiHwidthShift);
        bool is32bpp = (_vdli & VdliFbformat) != 0;
        int h = 0;
        int x = 0;
        while (h < hs)
        {
            if (x < row.Length)
            {
                row[x] = OpaqueBlack;
            }

            x++;
            h++;
        }

        int vismax = Math.Min(h + hw, _htotal);
        if (is32bpp)
        {
            while (h < vismax)
            {
                uint srcdata = ReadBus32(source);
                source += 4;
                if (x < row.Length)
                {
                    row[x] = srcdata;
                }

                x++;
                h++;
            }
        }
        else
        {
            while (h < vismax)
            {
                ushort srcdata = ReadBus16(source);
                source += 2;
                if (x < row.Length)
                {
                    row[x] = Pal555(srcdata);
                }

                x++;
                h++;
            }
        }

        while (h < _htotal)
        {
            if (x < row.Length)
            {
                row[x] = OpaqueBlack;
            }

            x++;
            h++;
        }
    }

    private void DrawScanlineDouble(Span<uint> pixels, int y, uint source, int rowBase, int rowStep)
    {
        Span<uint> row = pixels.Slice((rowBase + (y * rowStep)) * Timing.Width, Timing.Width);
        int hs = (int)((_avdi & AvdiHstartMask) >> AvdiHstartShift);
        int hw = (int)((_avdi & AvdiHwidthMask) >> AvdiHwidthShift);
        bool is32bpp = (_vdli & VdliFbformat) != 0;
        int h = 0;
        int x = 0;
        while (h < hs)
        {
            if (x < row.Length)
            {
                row[x] = OpaqueBlack;
            }

            x++;
            h++;
        }

        int vismax = Math.Min(h + hw, _htotal);
        if (is32bpp)
        {
            while (h < vismax)
            {
                uint srcdata = ReadBus32(source);
                source += 4;
                if (x < row.Length)
                {
                    row[x] = srcdata;
                }

                x++;
                if (x < row.Length)
                {
                    row[x] = srcdata;
                }

                x++;
                h++;
            }
        }
        else
        {
            while (h < vismax)
            {
                uint srcdata = Pal555(ReadBus16(source));
                source += 2;
                if (x < row.Length)
                {
                    row[x] = srcdata;
                }

                x++;
                if (x < row.Length)
                {
                    row[x] = srcdata;
                }

                x++;
                h++;
            }
        }

        while (h < _htotal)
        {
            if (x < row.Length)
            {
                row[x] = OpaqueBlack;
            }

            x++;
            h++;
        }
    }

    private uint ReadBus32(uint address)
    {
        M2Memory memory = GetVideoMemory();
        return memory.ReadUInt32(GetVideoOffset(memory, address, sizeof(uint)));
    }

    private ushort ReadBus16(uint address)
    {
        M2Memory memory = GetVideoMemory();
        return memory.ReadUInt16(GetVideoOffset(memory, address, sizeof(ushort)));
    }

    private M2Memory GetVideoMemory()
    {
        return _videoMemory
            ?? throw new InvalidOperationException("M2 VDU rendering requires main RAM to be supplied at construction.");
    }

    private static uint GetVideoOffset(M2Memory memory, uint address, int width)
    {
        uint baseAddress = M2Constants.MainRamBaseAddress;
        uint size = (uint)memory.Size;
        if (address < baseAddress || address - baseAddress >= size)
        {
            throw new M2BusAccessException(
                address,
                width,
                FormattableString.Invariant(
                    $"M2 VDU access of {width} byte(s) at 0x{address:X8} is outside the {size}-byte main RAM."));
        }

        return address - baseAddress;
    }

    private static uint Pal555(ushort data)
    {
        uint value = data;
        uint red = Expand5((value >> 10) & 0x1Fu);
        uint green = Expand5((value >> 5) & 0x1Fu);
        uint blue = Expand5(value & 0x1Fu);
        return OpaqueBlack | (red << 16) | (green << 8) | blue;
    }

    private static uint Expand5(uint value)
    {
        return (value << 3) | (value >> 2);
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
