using System;
using System.Diagnostics;
using FiveDo.Core;
using FiveDo.M2.Cpu;

namespace FiveDo.M2;

/// <summary>
/// Complete M2 machine wiring for the Konami arcade boot path.
/// </summary>
/// <remarks>
/// Includes both PowerPC 602 CPUs, shared RAM and boot ROM, the BDA register
/// blocks (PowerBus, memory controller, display-list VDU, Triangle Engine shell,
/// DSPP Bulldog core, control port, MPEG unit and decoder), the CDE ASIC (including
/// the home MicroSlot and PCMCIA storage controllers), CR589 ATAPI drive, 93C46
/// EEPROM, Konami I/O windows, an optional M48T58 timekeeper, and the optional home
/// SplitterJr battery-backed RTC/NVRAM.
/// </remarks>
public sealed class M2Machine
{
    private const uint StateVersion = 31;

    private readonly M2EepromWritePort _eepromPort;
    private readonly M2Timer _dacTimer;
    private readonly short[] _audioSample = new short[2];
    private readonly M2DspDacStream _dspDacStream;
    private readonly M2Ymz280Stream? _ymzStream;
    private ulong _dacSampleIndex;
    private ulong _dacTimelineOriginTicks;
    private bool _ataIrq;
    private bool _videoResolutionLow;
    private M2InputState _input;
    private M2PerformanceCounters? _performanceCounters;
    private M2PerformanceTimings? _performanceTimings;

    /// <summary>Initializes a new instance of the <see cref="M2Machine"/> class.</summary>
    /// <param name="config">Board configuration.</param>
    /// <param name="bootRom">Boot ROM contents (up to 2 MB).</param>
    /// <param name="eepromImage">Optional 128-byte default EEPROM image.</param>
    /// <param name="timekeeperImage">Optional 8 KB default timekeeper image.</param>
    /// <param name="disc">Optional tracked disc image attached to the CR589.</param>
    /// <param name="ymz280bRom">Optional YMZ280B sample ROM for boards that have the sound chip.</param>
    /// <param name="batteryImage">Optional 15-byte SplitterJr battery-backed NVRAM image for home boards.</param>
    /// <param name="microCardImage">Optional MicroCard memory/ROM image inserted in the home MicroSlot.</param>
    /// <param name="pcmciaSlot5Card">Optional PCMCIA card inserted in home slot 5.</param>
    /// <param name="pcmciaSlot6Card">Optional PCMCIA card inserted in home slot 6.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="config"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the boot ROM is empty or too large.</exception>
    public M2Machine(
        M2BoardConfig config,
        ReadOnlySpan<byte> bootRom,
        ReadOnlySpan<byte> eepromImage = default,
        ReadOnlySpan<byte> timekeeperImage = default,
        ITrackedDiscSource? disc = null,
        ReadOnlySpan<byte> ymz280bRom = default,
        ReadOnlySpan<byte> batteryImage = default,
        ReadOnlySpan<byte> microCardImage = default,
        M2PcmciaCard? pcmciaSlot5Card = null,
        M2PcmciaCard? pcmciaSlot6Card = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (bootRom.IsEmpty || bootRom.Length > M2Constants.BootRomSize)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"Boot ROM must contain 1 to {M2Constants.BootRomSize} bytes."),
                nameof(bootRom));
        }

        Config = config;
        _videoResolutionLow = config.VideoResolutionLow;
        _input = new M2InputState { DipSwitches = config.DefaultDipSwitches };
        Scheduler = new M2Scheduler();
        _dacTimer = Scheduler.CreateTimer("bda-dac", OnDacTimer);
        _dacTimer.ScheduleAt(DacExpiryTick(0));
        Ram = new M2Memory((config.RamBank1Megabytes + config.RamBank2Megabytes) * 1024 * 1024);
        BootRom = new M2Memory((int)M2Constants.BootRomSize);
        BootRom.Load(bootRom);
        BusCpu1 = new M2Bus { ZeroFillUnmapped = true };
        BusCpu2 = new M2Bus { ZeroFillUnmapped = true };
        PowerBus = new M2PowerBus();
        MemCtl = new M2MemCtl(config.RamBank1Megabytes, config.RamBank2Megabytes);
        Timing = M2ScreenTiming.Create(config.Raster);
        Vdu = new M2Vdu(Scheduler, Timing, Ram);
        CtrlPort = new M2CtrlPort(Scheduler, Timing, Ram);
        Mpeg = new M2Mpeg(Scheduler, Ram);
        Te = new M2TriangleEngine(Scheduler, Ram);
        Dspp = new M2Dspp();
        _dspDacStream = new M2DspDacStream(InitialDacDelayTicks());
        Ymz280B = config.HasYmz280b ? new M2Ymz280B(ymz280bRom) : null;
        _ymzStream = Ymz280B is not null ? new M2Ymz280Stream(Scheduler, Ymz280B, InitialDacDelayTicks()) : null;
        Eeprom = new M2Eeprom93C46(Scheduler, eepromImage);
        SplitterJr = config.HasSplitterJr ? new M2SplitterJr(Scheduler, batteryImage) : null;
        Cde = new M2Cde(
            Scheduler,
            BusCpu1,
            config.SystemConfig,
            config.HasLccd ? disc : null,
            config.HasLccd,
            config.HasMicroSlot,
            microCardImage,
            pcmciaSlot5Card: config.HasPcmcia ? pcmciaSlot5Card : null,
            pcmciaSlot6Card: config.HasPcmcia ? pcmciaSlot6Card : null,
            uniqueIdRom: config.UniqueIdRom);
        Cr589 = new M2Cr589(Scheduler, disc);
        Cr589.IrqHandler = state => _ataIrq = state;
        Timekeeper = config.HasTimekeeper ? new M2M48T58(Scheduler, timekeeperImage) : null;
        Io0 = new M2KonamiIo(M2KonamiIoWindow.Io0, () => _input, Eeprom, () => _ataIrq, config.InputProfile, config.GunXMax, config.GunYMax);
        Sio = new M2KonamiIo(M2KonamiIoWindow.Sio, () => _input, Eeprom, () => _ataIrq, config.InputProfile, config.GunXMax, config.GunYMax);
        Io1 = new M2KonamiIo(M2KonamiIoWindow.Io1, () => _input, Eeprom, () => _ataIrq, config.InputProfile, config.GunXMax, config.GunYMax);
        _eepromPort = new M2EepromWritePort(this);
        MapBus(BusCpu1, isCpu2: false);
        MapBus(BusCpu2, isCpu2: true);
        byte[] ramCodePageFlags = new byte[0x1000];
        Cpu1 = new PowerPc602(BusCpu1, Ram, BootRom, ramCodePageFlags, Scheduler);
        Cpu2 = new PowerPc602(BusCpu2, Ram, BootRom, ramCodePageFlags, Scheduler);
        BusCpu1.CodeWriteObserver += Cpu2.NotifyCodeWrite;
        BusCpu2.CodeWriteObserver += Cpu1.NotifyCodeWrite;
        WireCallbacks();
        Reset();
    }

    /// <summary>Gets the board configuration.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public M2BoardConfig Config { get; }

    /// <summary>Gets the deterministic event scheduler.</summary>
    public M2Scheduler Scheduler { get; }

    /// <summary>Gets the active host-only performance counters, or null when disabled.</summary>
    public M2PerformanceCounters? PerformanceCounters => _performanceCounters;

    /// <summary>
    /// Gets or sets optional host-only phase timings.
    /// </summary>
    /// <remarks>
    /// Setting the value propagates it to the scheduler, Triangle Engine, and VDU.
    /// Timings are never serialized into save states and do not affect emulation.
    /// </remarks>
    public M2PerformanceTimings? PerformanceTimings
    {
        get => _performanceTimings;
        set
        {
            _performanceTimings = value;
            Scheduler.PerformanceTimings = value;
            Te.PerformanceTimings = value;
            Vdu.PerformanceTimings = value;
        }
    }

    /// <summary>Gets the shared 8/16/32 MB main RAM.</summary>
    public M2Memory Ram { get; }

    /// <summary>Gets the 2 MB boot ROM memory.</summary>
    public M2Memory BootRom { get; }

    /// <summary>Gets the CPU 1 physical address space.</summary>
    public M2Bus BusCpu1 { get; }

    /// <summary>Gets the CPU 2 physical address space.</summary>
    public M2Bus BusCpu2 { get; }

    /// <summary>Gets the primary PowerPC 602.</summary>
    public PowerPc602 Cpu1 { get; }

    /// <summary>Gets the secondary PowerPC 602.</summary>
    public PowerPc602 Cpu2 { get; }

    /// <summary>Gets the BDA PowerBus controller.</summary>
    public M2PowerBus PowerBus { get; }

    /// <summary>Gets the BDA memory controller.</summary>
    public M2MemCtl MemCtl { get; }

    /// <summary>Gets the raster timing model.</summary>
    public M2ScreenTiming Timing { get; }

    /// <summary>Gets the BDA VDU register block.</summary>
    public M2Vdu Vdu { get; }

    /// <summary>Gets the BDA control port.</summary>
    public M2CtrlPort CtrlPort { get; }

    /// <summary>Gets the BDA MPEG unit, bitstream parser, video decoder, and formatter.</summary>
    public M2Mpeg Mpeg { get; }

    /// <summary>Gets the Triangle Engine register file, TRAM, and rasterizer.</summary>
    public M2TriangleEngine Te { get; }

    /// <summary>Gets the DSPP Bulldog core and host port.</summary>
    public M2Dspp Dspp { get; }

    /// <summary>Gets the DSPP DAC stream timeline and lofi resampler.</summary>
    internal M2DspDacStream DspDacStream => _dspDacStream;

    /// <summary>Gets the optional YMZ280B synthesizer when the board config includes it.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public M2Ymz280B? Ymz280B { get; }

    /// <summary>Gets the 93C46 serial EEPROM.</summary>
    public M2Eeprom93C46 Eeprom { get; }

    /// <summary>Gets the CDE ASIC.</summary>
    public M2Cde Cde { get; }

    /// <summary>Gets the Matsushita CR589 ATAPI CD drive.</summary>
    public M2Cr589 Cr589 { get; }

    /// <summary>Gets the optional home SplitterJr battery-backed RTC/NVRAM.</summary>
    public M2SplitterJr? SplitterJr { get; }

    /// <summary>Gets the optional M48T58 timekeeper.</summary>
    public M2M48T58? Timekeeper { get; }

    /// <summary>Gets the Konami I/O 0 window device.</summary>
    public M2KonamiIo Io0 { get; }

    /// <summary>Gets the Konami SIO window device.</summary>
    public M2KonamiIo Sio { get; }

    /// <summary>Gets the Konami I/O 1 window device.</summary>
    public M2KonamiIo Io1 { get; }

    /// <summary>Gets or sets the current board input snapshot.</summary>
    public M2InputState Input
    {
        get => _input;
        set => _input = value;
    }

    /// <summary>Gets or sets a value indicating whether the video-resolution DIP reads low resolution.</summary>
    public bool VideoResolutionLow
    {
        get => _videoResolutionLow;
        set => _videoResolutionLow = value;
    }

    /// <summary>Gets the current ATA interrupt request line state.</summary>
    public bool AtaInterrupt => _ataIrq;

    /// <summary>Gets or sets the sink that receives stereo samples pulled from the DSPP output FIFO.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public IM2AudioSink? AudioSink { get; set; }

    /// <summary>
    /// Gets a value indicating whether the BDA MREF GPIO0 audio-mute output is enabled
    /// (GPIO0 configured as an output with value 0).
    /// </summary>
    public bool IsAudioMuted => MemCtl.TryGetGpioOutput(0, out bool outputLevel) && !outputLevel;

    /// <summary>Enables host-only performance counters on the machine, CPUs, buses, and scheduler.</summary>
    /// <returns>The counters attached to the machine.</returns>
    public M2PerformanceCounters EnablePerformanceCounters()
    {
        var counters = new M2PerformanceCounters();
        _performanceCounters = counters;
        Cpu1.PerformanceCounters = counters.Cpu1;
        Cpu2.PerformanceCounters = counters.Cpu2;
        Scheduler.PerformanceCounters = counters;
        BusCpu1.PerformanceCounters = counters;
        BusCpu2.PerformanceCounters = counters;
        return counters;
    }

    /// <summary>Enables host-only phase timings and attaches them to the machine subsystems.</summary>
    /// <returns>The timings attached to the machine.</returns>
    public M2PerformanceTimings EnablePerformanceTimings()
    {
        var timings = new M2PerformanceTimings();
        PerformanceTimings = timings;
        return timings;
    }

    /// <summary>Resets the CPUs and devices without clearing RAM or NVRAM contents.</summary>
    public void Reset()
    {
        ulong now = Scheduler.Time;
        Cpu1.Reset();
        Cpu2.Reset();
        PowerBus.Reset();
        MemCtl.Reset();
        Vdu.Reset();
        Cde.Reset();
        Te.Reset();
        Dspp.Reset();
        _dacSampleIndex = 0;
        _dacTimelineOriginTicks = now;
        _dacTimer.Cancel();
        _dacTimer.ScheduleAt(checked(now + DacExpiryTick(0)));
        _dspDacStream.Reset(now);
        Ymz280B?.Reset();
        _ymzStream?.Reset(now);
        CtrlPort.Reset();
        Mpeg.Reset();
        Eeprom.Reset();
        SplitterJr?.Reset();
        Cr589.Reset();
        Io0.Reset();
        Sio.Reset();
        Io1.Reset();
        Timekeeper?.Reset();
        _ataIrq = false;
    }

    /// <summary>Runs both CPUs for a number of master clock ticks.</summary>
    /// <param name="cycles">Number of CPU clock ticks to execute.</param>
    public void RunCycles(ulong cycles)
    {
        RunUntilTime(checked(Scheduler.Time + cycles));
    }

    /// <summary>Runs both CPUs until the scheduler reaches an absolute time.</summary>
    /// <param name="targetTime">Absolute CPU clock tick.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="targetTime"/> is in the past.</exception>
    public void RunUntilTime(ulong targetTime)
    {
        if (targetTime < Scheduler.Time)
        {
            throw new ArgumentOutOfRangeException(nameof(targetTime), targetTime, "Machine time cannot move backwards.");
        }

        M2PerformanceCounters? counters = _performanceCounters;
        M2PerformanceTimings? timings = _performanceTimings;
        while (Scheduler.Time < targetTime)
        {
            if (counters is not null)
            {
                counters.MachineRunSlices++;
            }

            AdvanceScheduler(Scheduler.Time, timings);
            if (Scheduler.Time >= targetTime)
            {
                break;
            }

            ulong baseBefore = Scheduler.Time;
            ulong sliceTarget = targetTime;
            ulong untilTimer = Scheduler.TicksUntilNextTimer;
            if (untilTimer != ulong.MaxValue)
            {
                ulong timerTarget = checked(baseBefore + untilTimer);
                if (timerTarget < sliceTarget)
                {
                    sliceTarget = timerTarget;
                }
            }

            if (!Cpu2.ExternalInterruptsEnabled)
            {
                ulong quantumTarget = checked(baseBefore + CpuInterleaveQuantum);
                if (quantumTarget < sliceTarget)
                {
                    sliceTarget = quantumTarget;
                }
            }

            if (Cpu1.CpuCycles < sliceTarget)
            {
                RunCpu(Cpu1, sliceTarget, timings, isCpu1: true);
                if (Cpu1.CpuCycles < sliceTarget)
                {
                    sliceTarget = Math.Max(Cpu1.CpuCycles, baseBefore);
                }
            }

            if (Cpu2.CpuCycles < sliceTarget)
            {
                RunCpu(Cpu2, sliceTarget, timings, isCpu1: false);
                if (Cpu2.CpuCycles < sliceTarget)
                {
                    sliceTarget = Math.Max(Cpu2.CpuCycles, baseBefore);
                }
            }

            if (sliceTarget > baseBefore)
            {
                ulong remainingDspp = sliceTarget - baseBefore;
                if (timings is not null)
                {
                    long dsppStart = Stopwatch.GetTimestamp();
                    while (remainingDspp > 0)
                    {
                        int chunk = (int)Math.Min(remainingDspp, 65_536UL);
                        Dspp.RunCycles(chunk);
                        remainingDspp -= (ulong)chunk;
                    }

                    timings.AddDspp(Stopwatch.GetTimestamp() - dsppStart);
                }
                else
                {
                    while (remainingDspp > 0)
                    {
                        int chunk = (int)Math.Min(remainingDspp, 65_536UL);
                        Dspp.RunCycles(chunk);
                        remainingDspp -= (ulong)chunk;
                    }
                }

                AdvanceScheduler(sliceTarget, timings);
            }
            else if (Scheduler.TicksUntilNextTimer == 0)
            {
                AdvanceScheduler(baseBefore, timings);
            }
            else
            {
                AdvanceScheduler(checked(baseBefore + 1), timings);
            }
        }
    }

    private void AdvanceScheduler(ulong targetTime, M2PerformanceTimings? timings)
    {
        if (timings is null)
        {
            Scheduler.AdvanceTo(targetTime);
            return;
        }

        long start = Stopwatch.GetTimestamp();
        Scheduler.AdvanceTo(targetTime);
        timings.AddScheduler(Stopwatch.GetTimestamp() - start);
    }

    private static void RunCpu(PowerPc602 cpu, ulong sliceTarget, M2PerformanceTimings? timings, bool isCpu1)
    {
        if (timings is null)
        {
            cpu.RunToTime(sliceTarget, strictOutOfCycles: true);
            return;
        }

        long start = Stopwatch.GetTimestamp();
        cpu.RunToTime(sliceTarget, strictOutOfCycles: true);
        long elapsed = Stopwatch.GetTimestamp() - start;
        if (isCpu1)
        {
            timings.AddCpu1(elapsed);
        }
        else
        {
            timings.AddCpu2(elapsed);
        }
    }

    /// <summary>Runs the machine for a duration in microseconds.</summary>
    /// <param name="microseconds">Duration in microseconds.</param>
    public void RunMicroseconds(ulong microseconds)
    {
        RunCycles(M2Timing.FromMicroseconds(microseconds));
    }

    /// <summary>Runs the machine for a duration in milliseconds.</summary>
    /// <param name="milliseconds">Duration in milliseconds.</param>
    public void RunMilliseconds(ulong milliseconds)
    {
        RunCycles(M2Timing.FromMilliseconds(milliseconds));
    }

    /// <summary>Drives the Konami serial EEPROM write-strobe port.</summary>
    /// <param name="data">
    /// 16-bit strobe value: bit 7 chip select, bit 6 clock, bit 5 data input.
    /// </param>
    public void EepromWrite(ushort data)
    {
        Eeprom.CsWrite((data & 0x80) != 0 ? 1 : 0);
        Eeprom.DiWrite((data & 0x20) != 0 ? 1 : 0);
        Eeprom.ClkWrite((data & 0x40) != 0 ? 1 : 0);
    }

    /// <summary>
    /// Maximum CPU clock ticks either PowerPC may run ahead while the slave CPU
    /// is in an interrupt-disabled kernel section.  A 1024-tick (~15 us) interleave
    /// keeps the dual CPUs close enough for shared-RAM mailbox handshakes such as
    /// the Portfolio MP driver's master/slave completion polling to observe stores
    /// made by the other CPU before a new dispatch is issued, without perturbing
    /// normal non-kernel audio/CPU interleaving.
    /// </summary>
    private const ulong CpuInterleaveQuantum = 1024;

    /// <summary>Saves the complete machine state.</summary>
    /// <param name="writer">State writer.</param>
    public void SaveState(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(StateVersion);
        writer.WriteBoolean(_ataIrq);
        writer.WriteBoolean(_videoResolutionLow);
        writer.WriteUInt64(_dacSampleIndex);
        writer.WriteUInt64(_dacTimelineOriginTicks);
        WriteInput(writer, _input);
        writer.WriteBytes(Ram.Span);
        writer.WriteBytes(BootRom.Span);
        Scheduler.Save(writer);
        Cpu1.Save(writer);
        Cpu2.Save(writer);
        PowerBus.Save(writer);
        MemCtl.Save(writer);
        Vdu.Save(writer);
        Cde.Save(writer);
        Cr589.Save(writer);
        Eeprom.Save(writer);
        Io0.Save(writer);
        Sio.Save(writer);
        Io1.Save(writer);
        Te.Save(writer);
        Dspp.Save(writer);
        _dspDacStream.Save(writer);
        writer.WriteBoolean(_ymzStream is not null);
        _ymzStream?.Save(writer);

        CtrlPort.Save(writer);
        Mpeg.Save(writer);
        writer.WriteBoolean(SplitterJr is not null);
        SplitterJr?.Save(writer);
        writer.WriteBoolean(Timekeeper is not null);
        Timekeeper?.Save(writer);
    }

    /// <summary>Restores the complete machine state, rolling back on validation failure.</summary>
    /// <param name="reader">State reader.</param>
    /// <exception cref="InvalidOperationException">Thrown when the state version is not supported.</exception>
    public void LoadState(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var snapshot = new StateWriter(18 * 1024 * 1024);
        SaveState(snapshot);
        byte[] originalState = snapshot.WrittenSpan.ToArray();
        try
        {
            LoadStateCore(reader);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            try
            {
                LoadStateCore(new StateReader(originalState));
            }
            catch (Exception restoreException) when (restoreException is not OutOfMemoryException)
            {
                throw new InvalidOperationException(
                    "The M2 machine state could not be loaded and the previous state could not be restored.",
                    new AggregateException(exception, restoreException));
            }

            throw;
        }
    }

    private void LoadStateCore(IStateReader reader)
    {
        uint version = reader.ReadUInt32();
        if (version != StateVersion)
        {
            throw new InvalidOperationException(FormattableString.Invariant($"Unsupported M2 machine state version {version}."));
        }

        _ataIrq = reader.ReadBoolean();
        _videoResolutionLow = reader.ReadBoolean();
        _dacSampleIndex = reader.ReadUInt64();
        _dacTimelineOriginTicks = reader.ReadUInt64();
        _input = ReadInput(reader);
        byte[] ram = new byte[Ram.Size];
        reader.ReadBytes(ram);
        Ram.Load(ram);
        byte[] bootRom = new byte[BootRom.Size];
        reader.ReadBytes(bootRom);
        BootRom.Load(bootRom);
        Scheduler.Load(reader);
        Cpu1.Load(reader);
        Cpu2.Load(reader);
        PowerBus.Load(reader);
        MemCtl.Load(reader);
        Vdu.Load(reader);
        Cde.Load(reader);
        Cr589.Load(reader);
        Eeprom.Load(reader);
        Io0.Load(reader);
        Sio.Load(reader);
        Io1.Load(reader);
        Te.Load(reader);
        Dspp.Load(reader);
        _dspDacStream.Load(reader);
        bool hasYmz = reader.ReadBoolean();
        if (hasYmz)
        {
            if (_ymzStream is null)
            {
                throw new InvalidOperationException("State contains YMZ280B data but the machine was configured without the sound chip.");
            }

            _ymzStream.Load(reader);
        }

        CtrlPort.Load(reader);
        Mpeg.Load(reader);
        bool hasSplitterJr = reader.ReadBoolean();
        if (hasSplitterJr)
        {
            if (SplitterJr is null)
            {
                throw new InvalidOperationException("State contains SplitterJr data but the machine was configured without it.");
            }

            SplitterJr.Load(reader);
        }

        bool hasTimekeeper = reader.ReadBoolean();
        if (hasTimekeeper)
        {
            if (Timekeeper is null)
            {
                throw new InvalidOperationException(
                    "State contains Timekeeper data but the machine was configured without it.");
            }

            Timekeeper.Load(reader);
        }

        Vdu.OnStateLoaded();
    }

    private static void WriteInput(IStateWriter writer, M2InputState input)
    {
        writer.WriteByte(input.DipSwitches);
        writer.WriteBoolean(input.Service);
        writer.WriteBoolean(input.Service2);
        writer.WriteBoolean(input.Service3);
        writer.WriteByte(input.CoinMask);
        writer.WriteByte(input.StartMask);
        WritePlayer(writer, input.Player1);
        WritePlayer(writer, input.Player2);
        WritePlayer(writer, input.Player3);
        WritePlayer(writer, input.Player4);
        writer.WriteByte(input.Mouse.Buttons);
        writer.WriteUInt16(unchecked((ushort)input.Mouse.DeltaX));
        writer.WriteUInt16(unchecked((ushort)input.Mouse.DeltaY));
        WriteStick(writer, input.AnalogStick);
        WriteStick(writer, input.SteeringWheel);
        writer.WriteUInt32(input.LightGun.Buttons);
        writer.WriteUInt32(input.LightGun.Counter);
        writer.WriteByte(input.LightGun.LinePulseCount);
    }

    private static M2InputState ReadInput(IStateReader reader)
    {
        return new M2InputState
        {
            DipSwitches = reader.ReadByte(),
            Service = reader.ReadBoolean(),
            Service2 = reader.ReadBoolean(),
            Service3 = reader.ReadBoolean(),
            CoinMask = reader.ReadByte(),
            StartMask = reader.ReadByte(),
            Player1 = ReadPlayer(reader),
            Player2 = ReadPlayer(reader),
            Player3 = ReadPlayer(reader),
            Player4 = ReadPlayer(reader),
            Mouse = new M2MouseInput
            {
                Buttons = reader.ReadByte(),
                DeltaX = unchecked((short)reader.ReadUInt16()),
                DeltaY = unchecked((short)reader.ReadUInt16()),
            },
            AnalogStick = ReadStick(reader),
            SteeringWheel = ReadStick(reader),
            LightGun = new M2LightGunInput
            {
                Buttons = reader.ReadUInt32(),
                Counter = reader.ReadUInt32(),
                LinePulseCount = reader.ReadByte(),
            },
        };
    }

    private static void WriteStick(IStateWriter writer, M2StickInput stick)
    {
        writer.WriteUInt16(stick.X);
        writer.WriteUInt16(stick.Y);
        writer.WriteUInt16(stick.Z);
        writer.WriteUInt32(stick.Buttons);
    }

    private static M2StickInput ReadStick(IStateReader reader)
    {
        return new M2StickInput
        {
            X = reader.ReadUInt16(),
            Y = reader.ReadUInt16(),
            Z = reader.ReadUInt16(),
            Buttons = reader.ReadUInt32(),
        };
    }

    private static void WritePlayer(IStateWriter writer, M2PlayerInput player)
    {
        writer.WriteByte(unchecked((byte)player.StickX));
        writer.WriteByte(unchecked((byte)player.StickY));
        writer.WriteUInt16(player.Buttons);
        writer.WriteUInt16(player.GunX);
        writer.WriteUInt16(player.GunY);
        writer.WriteBoolean(player.Trigger);
        writer.WriteBoolean(player.Reload);
        writer.WriteBoolean(player.AimUp);
    }

    private static M2PlayerInput ReadPlayer(IStateReader reader)
    {
        return new M2PlayerInput
        {
            StickX = unchecked((sbyte)reader.ReadByte()),
            StickY = unchecked((sbyte)reader.ReadByte()),
            Buttons = reader.ReadUInt16(),
            GunX = reader.ReadUInt16(),
            GunY = reader.ReadUInt16(),
            Trigger = reader.ReadBoolean(),
            Reload = reader.ReadBoolean(),
            AimUp = reader.ReadBoolean(),
        };
    }

    private void MapBus(M2Bus bus, bool isCpu2)
    {
        bus.Map(M2Constants.BootRomBaseAddress, M2Constants.BootRomSize, BootRom, "boot-rom");
        bus.Map(M2Constants.BootRomMirrorBaseAddress, M2Constants.BootRomMirrorSize, BootRom, "boot-rom-mirror");
        bus.Map(M2Constants.MainRamBaseAddress, (uint)Ram.Size, Ram, "main-ram");
        bus.Map(0x000C_0000, 0x0000_4000, Te.Tram, "te-tram");
        bus.Map(0x0001_0000, 0x0001_0000, PowerBus, "bda-powerbus");
        bus.Map(0x0002_0000, 0x0001_0000, MemCtl, "bda-memctl");
        bus.Map(0x0003_0000, 0x0001_0000, Vdu, "bda-vdu");
        bus.Map(0x0004_0000, 0x0001_0000, Te, "bda-te");
        bus.Map(0x0006_0000, 0x0001_0000, Dspp, "bda-dspp");
        bus.Map(0x0007_0000, 0x0001_0000, CtrlPort, "bda-ctrlport");
        bus.Map(0x0008_0000, 0x0001_0000, Mpeg, "bda-mpeg");
        bus.Map(0x0400_0000, 0x0100_0000, Cde, "cde");
        bus.Map(0x1000_0000, 0x0001_0000, new M2CpuId(isCpu2, () => _videoResolutionLow), "cpuid");
        if (SplitterJr is not null)
        {
            bus.Map(0x3D00_0000, 0x0000_0010, SplitterJr, "splitter-jr");
        }
        if (Timekeeper is not null)
        {
            bus.Map(0x36C0_0000, 0x0000_4000, Timekeeper, "m48t58");
        }

        if (Ymz280B is not null)
        {
            bus.Map(0x3E80_0000, 0x0000_0010, Ymz280B, "ymz280b");
        }

        bus.Map(0x3740_0000, 0x0000_0008, _eepromPort, "konami-eeprom");
        bus.Map(0x37A0_0020, 0x0000_0020, Io0, "konami-io0");
        bus.Map(0x37C0_0010, 0x0000_0010, Sio, "konami-sio");
        bus.Map(0x37E0_0000, 0x0000_0010, Io1, "konami-io1");
        bus.Map(0x3F00_0000, 0x0100_0000, Cr589, "ata-cr589");
        if (Config.HasPcmcia)
        {
            MapPcmciaWindows(bus);
        }
    }

    private void MapPcmciaWindows(M2Bus bus)
    {
        const uint Slot5Base = 0x3400_0000;
        const uint Slot6Base = 0x3800_0000;
        const uint SlotSize = 0x0400_0000;

        MapPcmciaWindow(bus, 5, Slot5Base, Slot5Base + 0x02C0_0000, Slot5Base);
        if (Timekeeper is null)
        {
            MapPcmciaWindow(bus, 5, 0x36C0_0000, 0x3740_0000, Slot5Base);
        }
        else
        {
            MapPcmciaWindow(bus, 5, 0x36C0_4000, 0x3740_0000, Slot5Base);
        }

        MapPcmciaWindow(bus, 5, 0x3740_0008, 0x37A0_0020, Slot5Base);
        MapPcmciaWindow(bus, 5, 0x37A0_0040, 0x37C0_0010, Slot5Base);
        MapPcmciaWindow(bus, 5, 0x37C0_0020, 0x37E0_0000, Slot5Base);
        MapPcmciaWindow(bus, 5, 0x37E0_0010, Slot6Base, Slot5Base);
        MapPcmciaWindow(bus, 6, Slot6Base, Slot6Base + SlotSize, Slot6Base);
    }

    private void MapPcmciaWindow(M2Bus bus, int slot, uint rangeStart, uint rangeEnd, uint slotBase)
    {
        bus.Map(
            rangeStart,
            rangeEnd - rangeStart,
            new M2PcmciaWindow(Cde.Pcmcia, slot, rangeStart - slotBase),
            FormattableString.Invariant($"pcmcia-slot{slot}"));
    }

    private void WireCallbacks()
    {
        PowerBus.InterruptHandler = state => Cpu1.SetExternalInterrupt(state);
        MemCtl.GpioOutputHandler = (line, state) =>
        {
            if (line == 3)
            {
                Cpu2.SetExternalInterrupt(!state);
            }
        };
        Vdu.Vint0Handler = state => PowerBus.SetInterruptLine(24, state);
        Vdu.Vint1Handler = state => PowerBus.SetInterruptLine(23, state);
        Dspp.InterruptHandler = state => PowerBus.SetInterruptLine(25, state);
        Dspp.DmaReadHandler = ReadDspBusByte;
        Dspp.DmaWriteHandler = WriteDspBusByte;
        Mpeg.InterruptHandler = state => PowerBus.SetInterruptLine(26, state);
        Mpeg.VideoBitstreamDmaInterruptHandler = state => PowerBus.SetInterruptLine(20, state);
        Mpeg.CodeWriteObserver = (address, width) =>
        {
            Cpu1.NotifyCodeWrite(address, width);
            Cpu2.NotifyCodeWrite(address, width);
        };
        Cde.InterruptHandler = state => PowerBus.SetInterruptLine(3, state);
        Cde.ResetCpu1Handler = Cpu1.RequestSoftReset;
        CtrlPort.InterruptHandler = state => PowerBus.SetInterruptLine(22, state);
        CtrlPort.InputProvider = () => _input;
        CtrlPort.DmaWriteObserver = (address, width) =>
        {
            Cpu1.NotifyCodeWrite(address, width);
            Cpu2.NotifyCodeWrite(address, width);
        };
        Te.GeneralInterruptHandler = state => PowerBus.SetInterruptLine(27, state);
        Te.DeferredInstructionInterruptHandler = state => PowerBus.SetInterruptLine(28, state);
        Te.ImmediateInstructionInterruptHandler = state => PowerBus.SetInterruptLine(29, state);
        Te.ListEndInterruptHandler = state => PowerBus.SetInterruptLine(30, state);
        Te.WindowClipInterruptHandler = state => PowerBus.SetInterruptLine(31, state);
    }

    private byte ReadDspBusByte(uint address)
    {
        return Ram.ReadByte(GetMainRamRelativeOffset(address, sizeof(byte)));
    }

    private void WriteDspBusByte(uint address, byte value)
    {
        Ram.WriteByte(GetMainRamRelativeOffset(address, sizeof(byte)), value);
        Cpu1.NotifyCodeWrite(address, sizeof(byte));
        Cpu2.NotifyCodeWrite(address, sizeof(byte));
    }

    private uint GetMainRamRelativeOffset(uint address, int width)
    {
        uint baseAddress = M2Constants.MainRamBaseAddress;
        uint size = (uint)Ram.Size;
        if (address < baseAddress || address - baseAddress >= size)
        {
            throw new M2BusAccessException(
                address,
                width,
                FormattableString.Invariant(
                    $"M2 DMA access of {width} byte(s) at 0x{address:X8} is outside the {size}-byte main RAM."));
        }

        return address - baseAddress;
    }

    private void OnDacTimer(ulong param)
    {
        short leftSample = unchecked((short)Dspp.ReadOutputFifo());
        short rightSample = unchecked((short)Dspp.ReadOutputFifo());
        _dspDacStream.ProcessSample(Scheduler.Time, leftSample, rightSample, out float leftMix, out float rightMix);
        Cr589.ReadCddaFrame(out short cddaLeft, out short cddaRight);
        leftMix += cddaLeft * (Cr589.AudioGainLeft * (0.5f / 32768.0f));
        rightMix += cddaRight * (Cr589.AudioGainRight * (0.5f / 32768.0f));

        if (_ymzStream is not null)
        {
            _ymzStream.GenerateFrame(out float ymzLeft, out float ymzRight);
            leftMix += ymzLeft * 0.5f;
            rightMix += ymzRight * 0.5f;
        }

        if (IsAudioMuted)
        {
            _audioSample[0] = 0;
            _audioSample[1] = 0;
        }
        else
        {
            _audioSample[0] = ClampToInt16((int)(leftMix * 32768.0f));
            _audioSample[1] = ClampToInt16((int)(rightMix * 32768.0f));
        }

        AudioSink?.Submit(_audioSample);
        _dacSampleIndex++;
        _dacTimer.ScheduleAt(checked(_dacTimelineOriginTicks + DacExpiryTick(_dacSampleIndex)));
    }

    private const ulong MameDacInitialDelayAttoseconds = 59_051_049_632_407_216ul;
    private const ulong MameDacSampleDelayAttoseconds = 22_675_736_961_451ul;
    private const ulong MameCpuAttosecondsPerCycle = 14_999_992_500ul;

    private static ulong DacExpiryTick(ulong sampleIndex)
    {
        // MAME's BDA DAC timer: from_hz(16.9345) once, then from_hz(44100) per sample.
        // Convert the exact accumulated attosecond expiry to a CPU-cycle floor;
        // CPU timeslice exit uses a strict > check, so the effective stop cycle is
        // floor(expiry)+1, matching MAME's out_of_cycles condition.
        UInt128 attoseconds = MameDacInitialDelayAttoseconds
            + ((UInt128)sampleIndex * MameDacSampleDelayAttoseconds);
        return (ulong)(attoseconds / MameCpuAttosecondsPerCycle);
    }

    private static short ClampToInt16(int value)
    {
        if (value < short.MinValue)
        {
            return short.MinValue;
        }

        return value > short.MaxValue ? short.MaxValue : (short)value;
    }

    internal static ulong InitialDacDelayTicks()
    {
        return DacExpiryTick(0);
    }

    private sealed class M2EepromWritePort : IM2BusDevice
    {
        private readonly M2Machine _machine;

        public M2EepromWritePort(M2Machine machine)
        {
            _machine = machine;
        }

        public byte ReadByte(uint offset) => 0;

        public ushort ReadUInt16(uint offset) => 0;

        public uint ReadUInt32(uint offset) => 0;

        public ulong ReadUInt64(uint offset) => 0;

        public void WriteByte(uint offset, byte value)
        {
            if (offset == 0)
            {
                _machine.EepromWrite((ushort)(value << 8));
            }
        }

        public void WriteUInt16(uint offset, ushort value)
        {
            if (offset == 0)
            {
                _machine.EepromWrite(value);
            }
        }

        public void WriteUInt32(uint offset, uint value)
        {
            if (offset == 0)
            {
                _machine.EepromWrite((ushort)(value >> 16));
            }
        }

        public void WriteUInt64(uint offset, ulong value)
        {
            if (offset == 0)
            {
                _machine.EepromWrite((ushort)(value >> 48));
            }
        }
    }
}
