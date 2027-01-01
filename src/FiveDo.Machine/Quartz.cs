using System;
using System.Diagnostics;
using FiveDo.Core;

namespace FiveDo.Machine;

/// <summary>
/// The 8.24 fixed-point clock scheduler ported from FreeDOCore's <c>quarz.cpp</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each accumulator counts events in 8.24 fixed point. A queue operation consumes one
/// whole event (<c>0x1000000</c>) and returns true at most once per call, matching the
/// reference's event semantics.
/// </para>
/// <para>
/// <see cref="PushArmCycles"/> is called with small cycle batches (normally under 256
/// cycles). The reference computes <c>clks &lt;&lt; 24</c> in 32 bits, so larger batches
/// would overflow; a debug assertion documents that contract.
/// </para>
/// </remarks>
public sealed class Quartz : IStateSection
{
    private const uint TimerSlotCount = 16;
    private const uint TimerSlotTicks = 4;

    private readonly ClioTimerMode _timerMode;
    private VideoRegionProfile _region;
    private int _armClock;
    private uint _accArm;
    private ulong _vdlAccumulator;
    private ulong _vdlLineIncrement;
    private ulong _vdlThreshold;
    private uint _tCount;
    private uint _vdlLine;

    // Opera's timer scheduler walks one slot per 4 M25M ticks and inserts a slack gap
    // after slot 15. The accumulator is 16.16 ARM cycles so a 12.5 MHz CPU produces
    // exact two-cycle slots instead of rounding every scan.
    private ulong _timerAccumulator1616;
    private uint _timerSlot;
    private bool _timerInGap;

    // The DSP sample accumulator counts ARM cycles toward the next 44.1 kHz sample. The
    // FreeDO 8.24 scheme quantizes every batch to 1/2^24 second and over-produced samples by
    // up to ~0.7% for the 16-32 cycle batches this emulator uses (audibly sharp pitch and a
    // constantly overfilled audio ring). The sample clock is independent of the VDL and timer
    // accumulators so this correction cannot move video or timer events.
    private uint _dspCycleRemainder;

    /// <summary>Initializes a new instance of the <see cref="Quartz"/> class.</summary>
    /// <param name="tuning">Machine tuning. Defaults to <see cref="EmulatorTuning.Default"/>.</param>
    /// <param name="timerDelayProvider">Supplies the CLIO timer delay. May be null before CLIO is initialized.</param>
    public Quartz(EmulatorTuning? tuning = null, Func<uint>? timerDelayProvider = null)
    {
        EmulatorTuning effectiveTuning = tuning ?? EmulatorTuning.Default;
        effectiveTuning.Validate();
        _armClock = effectiveTuning.ArmClock;
        _region = VideoRegionProfile.For(effectiveTuning.Region);
        _timerMode = effectiveTuning.ClioTimers;
        TimerDelayProvider = timerDelayProvider;
        UpdateVdlClock();
    }

    /// <summary>Gets the VDL events per second. FreeDO: <c>VDL_CLOCK</c>.</summary>
    public static int VdlClock => EmulatorConstants.VdlClock;

    /// <summary>Gets the VDL lines in one half-frame. FreeDO: <c>VDL_HS</c>.</summary>
    public static int VdlHalfFrameLines => EmulatorConstants.VdlLinesPerHalfFrame;

    /// <summary>Gets the VDL lines in one full cycle. FreeDO: <c>VDL_FS</c>.</summary>
    public static int VdlFrameLines => EmulatorConstants.VdlFrameLines;

    /// <summary>Gets the active region profile.</summary>
    public VideoRegionProfile RegionProfile => _region;

    /// <summary>Switches the region and resets the VDL phase at the next frame boundary.</summary>
    /// <param name="region">New video region.</param>
    public void SetRegion(VideoRegion region)
    {
        _region = VideoRegionProfile.For(region);
        _vdlAccumulator = 0;
        _vdlLine = 0;
        UpdateVdlClock();
    }

    /// <summary>Switches the region without resetting the current VDL phase.</summary>
    /// <param name="region">New video region.</param>
    /// <remarks>Used when loading a state whose Options section follows the Quartz section.</remarks>
    public void SetRegionPreservingPhase(VideoRegion region)
    {
        _region = VideoRegionProfile.For(region);
        UpdateVdlClock();
    }

    /// <summary>Gets the VDL lines in one field for the active region.</summary>
    public int VdlFieldLines => _region.FieldLines;

    /// <summary>Gets the VDL lines in one full two-field cycle for the active region.</summary>
    public int VdlFrameLineCount => _region.FrameLines;

    /// <summary>Gets the VDL events per second for the active region.</summary>
    public int VdlEventClock => _region.VdlClock;

    /// <summary>Gets or sets the ARM clock in hertz. FreeDO: <c>ARM_CLOCK</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not positive.</exception>
    public int ArmClock
    {
        get => _armClock;
        set
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The ARM clock must be positive.");
            }

            if (value != _armClock)
            {
                // Preserve the phase of the cycle-based accumulators. Without this, a
                // lower clock can leave an accumulator above the new threshold and emit
                // a short catch-up burst at the switch boundary.
                double ratio = value / (double)_armClock;
                _dspCycleRemainder = (uint)Math.Min(
                    uint.MaxValue,
                    Math.Round(_dspCycleRemainder * ratio));
                _vdlAccumulator = (ulong)Math.Min(
                    ulong.MaxValue,
                    Math.Round(_vdlAccumulator * ratio));
                _timerAccumulator1616 = (ulong)Math.Min(
                    ulong.MaxValue,
                    Math.Round(_timerAccumulator1616 * ratio));
            }

            _armClock = value;
            UpdateVdlClock();
        }
    }

    /// <summary>Gets or sets the timer delay provider. FreeDO: <c>_clio_GetTimerDelay()</c>.</summary>
    public Func<uint>? TimerDelayProvider { get; set; }

    /// <summary>Gets the raw ARM accumulator. Exposed for tests and diagnostics.</summary>
    public uint ArmAccumulator => _accArm;

    /// <summary>Gets the ARM cycles accumulated toward the next DSP sample. Exposed for tests and diagnostics.</summary>
    public uint DspAccumulator => _dspCycleRemainder;

    /// <summary>Gets the VDL accumulator as an 8.24 fraction of a line. Exposed for tests and diagnostics.</summary>
    /// <remarks>
    /// The internal accumulator is an exact rational count of
    /// <c>cycles * fieldLines * fieldRateNumerator</c>. This property converts it
    /// back to FreeDO's 8.24 line fraction so existing diagnostics keep their units.
    /// </remarks>
    public uint VdlAccumulator => _vdlThreshold == 0
        ? 0
        : (uint)((_vdlAccumulator << 24) / _vdlThreshold);

    /// <summary>Gets the raw timer accumulator. Exposed for tests and diagnostics.</summary>
    /// <remarks>
    /// In <see cref="ClioTimerMode.FreeDoCompatible"/> mode this is the 8.24 FreeDO
    /// accumulator. In <see cref="ClioTimerMode.OperaScheduler"/> mode it is the whole
    /// ARM-cycle part of the 16.16 per-slot accumulator.
    /// </remarks>
    public uint TimerAccumulator => _timerMode == ClioTimerMode.OperaScheduler
        ? (uint)(_timerAccumulator1616 >> 16)
        : _tCount;

    /// <summary>Gets the timer mode selected at construction.</summary>
    public ClioTimerMode TimerMode => _timerMode;

    /// <summary>Gets the next timer slot in Opera mode. Exposed for tests and diagnostics.</summary>
    public int TimerSlot => (int)_timerSlot;

    /// <summary>Gets a value indicating whether the scheduler is in the post-slot gap in Opera mode.</summary>
    public bool TimerInGap => _timerInGap;

    /// <summary>Gets the current VDL line within the half-frame. FreeDO: <c>_qrz_VDCurrLine()</c>.</summary>
    public int VdCurrLine => (int)(_vdlLine % (uint)_region.FieldLines);

    /// <summary>Gets the current half-frame index. FreeDO: <c>_qrz_VDHalfFrame()</c>.</summary>
    public int VdHalfFrame => (int)(_vdlLine / (uint)_region.FieldLines);

    /// <summary>Gets the zero-based field index (0 or 1) of the VDL line counter.</summary>
    /// <remarks>
    /// A field boundary is crossed whenever this value changes. The machine uses it as
    /// the field termination condition, matching Opera's <c>line &lt; scanlines</c> loop
    /// instead of stopping on a rounded ARM-cycle budget.
    /// </remarks>
    public int VdlFieldIndex => VdHalfFrame;

    /// <summary>Gets the absolute VDL line counter. FreeDO: <c>_qrz_VDCurrOverline()</c>.</summary>
    public int VdCurrOverline => (int)_vdlLine;

    /// <summary>Resets all accumulators and the line counter.</summary>
    public void Reset()
    {
        _accArm = 0;
        _dspCycleRemainder = 0;
        _vdlAccumulator = 0;
        _tCount = 0;
        _vdlLine = 0;
        _timerAccumulator1616 = 0;
        _timerSlot = 0;
        _timerInGap = false;
    }

    /// <summary>Adds ARM cycles to the scheduler. FreeDO: <c>_qrz_PushARMCycles</c>.</summary>
    /// <param name="cycles">ARM cycles executed since the previous push.</param>
    public void PushArmCycles(uint cycles)
    {
        Debug.Assert(cycles < 256, "Quartz expects small cycle batches; clks << 24 overflows otherwise.");

        var arm = unchecked((cycles << 24) / (uint)_armClock);
        _accArm = unchecked(_accArm + (arm * (uint)_armClock));
        if ((_accArm >> 24) != cycles)
        {
            arm++;
            _accArm = unchecked(_accArm + (uint)_armClock);
            _accArm &= 0xFFFFFF;
        }

        // Exact rational sample clock: 44100 samples per ARM second. Both factors fit in a
        // uint for the normal 16-256 cycle batches; the remainder is always below _armClock.
        _dspCycleRemainder = unchecked(_dspCycleRemainder + (cycles * EmulatorConstants.SoundClock));

        // Exact rational VDL clock. The old 8.24 accumulator added the per-batch rounded
        // 12.5 MHz fraction, which ran the scanline clock ~0.09% fast and slipped the VDLP
        // phase by multiple lines across a long capture. Accumulate raw cycles instead:
        // one line is due at _vdlThreshold; the increment is fieldLines * fieldRateNumerator.
        _vdlAccumulator += cycles * _vdlLineIncrement;

        if (_timerMode == ClioTimerMode.OperaScheduler)
        {
            // Opera accumulates the raw ARM cycle batch in 16.16 and walks one timer
            // slot per four M25M ticks, plus a slack gap after slot 15.
            _timerAccumulator1616 += (ulong)cycles << 16;
        }
        else
        {
            var timerDelay = TimerDelayProvider?.Invoke() ?? 0;
            if (timerDelay != 0)
            {
                _tCount = unchecked(_tCount + (arm * (EmulatorConstants.TimerClock / timerDelay)));
            }
        }
    }

    /// <summary>Consumes one DSP sample event. FreeDO: <c>_qrz_QueueDSP</c>.</summary>
    /// <returns><see langword="true"/> when a sample is due.</returns>
    public bool QueueDsp()
    {
        if (_dspCycleRemainder >= (uint)_armClock)
        {
            _dspCycleRemainder -= (uint)_armClock;
            return true;
        }

        return false;
    }

    /// <summary>Consumes one timer event. FreeDO: <c>_qrz_QueueTimer</c>.</summary>
    /// <returns><see langword="true"/> when a timer tick is due.</returns>
    public bool QueueTimer()
    {
        return QueueTimer(out _);
    }

    /// <summary>Consumes one timer event and reports the due timer slot.</summary>
    /// <param name="timer">
    /// Zero-based timer slot in <see cref="ClioTimerMode.OperaScheduler"/> mode. In
    /// <see cref="ClioTimerMode.FreeDoCompatible"/> mode the all-timer scan is due and
    /// the value is zero.
    /// </param>
    /// <returns><see langword="true"/> when a timer event is due.</returns>
    public bool QueueTimer(out int timer)
    {
        if (_timerMode == ClioTimerMode.OperaScheduler)
        {
            return QueueOperaTimer(out timer);
        }

        timer = 0;
        if ((_tCount >> 24) != 0)
        {
            _tCount = unchecked(_tCount - 0x1000000);
            return true;
        }

        return false;
    }

    private bool QueueOperaTimer(out int timer)
    {
        // CLIO resets 0x220 to 64, which is also Opera's default timer slack.
        var slack = TimerDelayProvider?.Invoke() ?? 64u;
        if (slack > 0x3ffu)
        {
            slack = 0x3ffu;
        }

        var ticks = _timerInGap ? TimerSlotTicks + slack : TimerSlotTicks;
        var threshold = (((ulong)(uint)_armClock * ticks) << 16) / EmulatorConstants.TimerClock;
        if (threshold == 0)
        {
            threshold = 1;
        }

        if (_timerAccumulator1616 < threshold)
        {
            timer = -1;
            return false;
        }

        _timerAccumulator1616 -= threshold;
        timer = (int)_timerSlot;

        _timerSlot++;
        if (_timerSlot >= TimerSlotCount)
        {
            _timerSlot = 0;
            _timerInGap = true;
        }
        else
        {
            _timerInGap = false;
        }

        return true;
    }

    /// <summary>Consumes one VDL line event. FreeDO: <c>_qrz_QueueVDL</c>.</summary>
    /// <returns><see langword="true"/> when a VDL line is due.</returns>
    public bool QueueVdl()
    {
        if (_vdlAccumulator >= _vdlThreshold)
        {
            _vdlAccumulator -= _vdlThreshold;
            _vdlLine++;
            _vdlLine %= (uint)_region.FrameLines;
            return true;
        }

        return false;
    }

    private void UpdateVdlClock()
    {
        _vdlLineIncrement = (ulong)_region.FieldLines * (uint)_region.FieldRateNumerator;
        _vdlThreshold = (ulong)_armClock * (uint)_region.FieldRateDenominator;
    }

    /// <summary>Gets the save-state section identifier.</summary>
    public uint Id => StateSectionIds.Quartz;

    /// <summary>Gets the save-state section version.</summary>
    /// <remarks>
    /// Version 2 stores the exact DSP cycle remainder instead of FreeDO's 8.24 sample
    /// accumulator. Version 3 adds the Opera timer slot/accumulator state. Version 4
    /// adds the exact rational VDL accumulator; version-1 to version-3 sections are
    /// still accepted and their 8.24 VDL fraction is converted on load.
    /// </remarks>
    public ushort Version => 4;

    /// <summary>Writes the scheduler section.</summary>
    /// <param name="writer">State writer.</param>
    public void Save(IStateWriter writer)
    {
        SaveState(writer);
    }

    /// <summary>Reads the scheduler section.</summary>
    /// <param name="reader">State reader.</param>
    public void Load(IStateReader reader)
    {
        LoadState(reader);
    }

    /// <summary>Writes the scheduler state.</summary>
    /// <param name="writer">State writer.</param>
    public void SaveState(IStateWriter writer)
    {
        // Keep the historical 8.24 field for older readers; the exact accumulator is
        // appended for version 4+ readers.
        var legacyVdl = _vdlThreshold == 0
            ? 0u
            : (uint)((_vdlAccumulator << 24) / _vdlThreshold);
        writer.WriteUInt32(_accArm);
        writer.WriteUInt32(_dspCycleRemainder);
        writer.WriteUInt32(legacyVdl);
        writer.WriteUInt32(_tCount);
        writer.WriteUInt32(_vdlLine);
        writer.WriteUInt64(_timerAccumulator1616);
        writer.WriteUInt32(_timerSlot);
        writer.WriteUInt32(_timerInGap ? 1u : 0u);
        writer.WriteUInt64(_vdlAccumulator);
    }

    /// <summary>Reads the scheduler state.</summary>
    /// <param name="reader">State reader.</param>
    /// <exception cref="InvalidStateException">Thrown when the line counter is out of range.</exception>
    public void LoadState(IStateReader reader)
    {
        LoadState(reader, _armClock);
    }

    /// <summary>Reads the scheduler state, translating accumulators from the saved clock.</summary>
    /// <param name="reader">State reader.</param>
    /// <param name="savedArmClock">ARM clock in hertz used by the machine that wrote the state.</param>
    /// <exception cref="InvalidStateException">Thrown when a field is out of range.</exception>
    public void LoadState(IStateReader reader, int savedArmClock)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (savedArmClock <= 0)
        {
            throw new InvalidStateException($"Invalid quartz ARM clock {savedArmClock}.");
        }

        var sectionVersion = reader is StateSectionReader section ? section.Version : Version;
        var accArm = reader.ReadUInt32();
        var dspClock = reader.ReadUInt32();
        var legacyVdl = reader.ReadUInt32();
        var tCount = reader.ReadUInt32();
        var line = reader.ReadUInt32();
        if (line >= (uint)_region.FrameLines)
        {
            throw new InvalidStateException($"Invalid quartz VDL line {line}.");
        }

        // Convert FreeDO's 8.24 line fraction to the exact rational accumulator.
        if (legacyVdl > 0xFFFFFFu)
        {
            throw new InvalidStateException($"Invalid quartz VDL fraction {legacyVdl}.");
        }

        var vdlAccumulator = (legacyVdl * _vdlThreshold) >> 24;

        uint dspCycleRemainder;
        if (sectionVersion == 1)
        {
            // FreeDO's 8.24 sample accumulator: the high byte is the completed-sample count
            // and the low 24 bits are the fractional sample position. Convert that fraction
            // to ARM cycles toward the next exact-clock sample.
            var fraction = dspClock & 0xFFFFFFu;
            dspCycleRemainder = (uint)(((ulong)fraction * (uint)_armClock) >> 24);
        }
        else
        {
            if (dspClock >= (uint)savedArmClock)
            {
                throw new InvalidStateException($"Invalid quartz DSP remainder {dspClock}.");
            }

            dspCycleRemainder = RescaleClock(dspClock, savedArmClock, _armClock);
        }

        ulong timerAccumulator1616 = 0;
        uint timerSlot = 0;
        var timerInGap = false;
        if (sectionVersion >= 3)
        {
            var rawTimerAccumulator = reader.ReadUInt64();
            timerSlot = reader.ReadUInt32();
            var gap = reader.ReadUInt32();
            if (timerSlot >= TimerSlotCount)
            {
                throw new InvalidStateException($"Invalid quartz timer slot {timerSlot}.");
            }

            if (gap > 1)
            {
                throw new InvalidStateException($"Invalid quartz timer gap flag {gap}.");
            }

            timerInGap = gap != 0;
            var savedThreshold = SavedTimerThreshold(savedArmClock);
            var maxAccumulator = savedThreshold * TimerSlotCount * 2;
            if (rawTimerAccumulator > maxAccumulator)
            {
                throw new InvalidStateException(
                    $"Invalid quartz timer accumulator {rawTimerAccumulator}.");
            }

            timerAccumulator1616 = RescaleClock(rawTimerAccumulator, savedArmClock, _armClock);
        }

        if (sectionVersion >= 4)
        {
            var exactVdl = reader.ReadUInt64();
            var savedThreshold = (ulong)(uint)savedArmClock * (uint)_region.FieldRateDenominator;
            if (exactVdl >= savedThreshold)
            {
                throw new InvalidStateException($"Invalid quartz VDL accumulator {exactVdl}.");
            }

            vdlAccumulator = RescaleClock(exactVdl, savedArmClock, _armClock);
            if (vdlAccumulator >= _vdlThreshold)
            {
                vdlAccumulator = _vdlThreshold - 1;
            }
        }

        _accArm = accArm;
        _dspCycleRemainder = dspCycleRemainder;
        _vdlAccumulator = vdlAccumulator;
        _tCount = tCount;
        _vdlLine = line;
        _timerAccumulator1616 = timerAccumulator1616;
        _timerSlot = timerSlot;
        _timerInGap = timerInGap;
    }

    private ulong SavedTimerThreshold(int savedArmClock)
    {
        var slack = TimerDelayProvider?.Invoke() ?? 64u;
        if (slack > 0x3ffu)
        {
            slack = 0x3ffu;
        }

        var threshold = (((ulong)(uint)savedArmClock * (TimerSlotTicks + slack)) << 16)
            / EmulatorConstants.TimerClock;
        return Math.Max(1UL, threshold);
    }

    private static uint RescaleClock(uint value, int savedClock, int targetClock)
    {
        if (savedClock == targetClock)
        {
            return value;
        }

        double scaled = Math.Round(value * (targetClock / (double)savedClock));
        if (scaled <= 0)
        {
            return 0;
        }

        if (scaled >= (uint)targetClock)
        {
            return (uint)(targetClock - 1);
        }

        return (uint)scaled;
    }

    private static ulong RescaleClock(ulong value, int savedClock, int targetClock)
    {
        if (savedClock == targetClock)
        {
            return value;
        }

        double scaled = Math.Round(value * (targetClock / (double)savedClock));
        if (scaled <= 0)
        {
            return 0;
        }

        if (scaled >= ulong.MaxValue)
        {
            return ulong.MaxValue;
        }

        return (ulong)scaled;
    }
}
