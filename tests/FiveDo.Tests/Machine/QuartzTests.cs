using System;
using System.Collections.Generic;
using System.Linq;
using FiveDo.Core;
using FiveDo.Machine;

namespace FiveDo.Tests.Machine;

public sealed class QuartzTests
{
    [Fact]
    public void Constructor_InitializesReferenceConstants()
    {
        var quartz = new Quartz();

        Assert.Equal(EmulatorConstants.ArmClock, quartz.ArmClock);
        Assert.Equal(526, Quartz.VdlFrameLines);
        Assert.Equal(263, Quartz.VdlHalfFrameLines);
        Assert.Equal(15780, Quartz.VdlClock);
        Assert.Equal(0, quartz.VdCurrOverline);
        Assert.Equal(0, quartz.VdCurrLine);
        Assert.Equal(0, quartz.VdHalfFrame);
    }

    [Theory]
    [InlineData(1u, 2u, 8_222_784u, 44_100u, 21_158u)]
    [InlineData(15u, 21u, 10_841_760u, 661_500u, 317_375u)]
    [InlineData(16u, 22u, 6_564_544u, 705_600u, 338_534u)]
    [InlineData(17u, 23u, 2_287_328u, 749_700u, 359_692u)]
    [InlineData(255u, 343u, 9_309_920u, 11_245_500u, 5_395_391u)]
    public void PushArmCycles_UsesTheFreeDoArmClockAndExactDspSampleClock(
        uint cycles,
        uint expectedArm,
        uint expectedArmAccumulator,
        uint expectedDspAccumulator,
        uint expectedVdlAccumulator)
    {
        var quartz = new Quartz();

        quartz.PushArmCycles(cycles);

        Assert.Equal(expectedArmAccumulator, quartz.ArmAccumulator);
        Assert.Equal(expectedDspAccumulator, quartz.DspAccumulator);
        Assert.Equal(expectedVdlAccumulator, quartz.VdlAccumulator);

        // The DSP sample clock accumulates ARM cycles directly instead of the FreeDO 8.24
        // rounding value, so it is exactly 44100 samples per emulated second.
        Assert.Equal(cycles * EmulatorConstants.SoundClock, expectedDspAccumulator);
        Assert.InRange(expectedArm, 1u, 1_000u);
    }

    [Fact]
    public void PushArmCycles_WithTimerDelay_AccumulatesTimerEvents()
    {
        var quartz = new Quartz(timerDelayProvider: () => 1000);

        quartz.PushArmCycles(1);

        Assert.Equal(2u * (EmulatorConstants.TimerClock / 1000u), quartz.TimerAccumulator);
    }

    [Fact]
    public void PushArmCycles_WithZeroTimerDelay_DoesNotAccumulateTimerEvents()
    {
        var quartz = new Quartz(timerDelayProvider: () => 0);

        quartz.PushArmCycles(255);

        Assert.Equal(0u, quartz.TimerAccumulator);
    }

    [Fact]
    public void PushArmCycles_SixtyFieldsProduceExactly15780VdlLines()
    {
        var quartz = new Quartz();
        var frameCycles = VideoRegionProfile.Ntsc.GetFrameCycles(EmulatorConstants.ArmClock);
        var lines = 0;

        // Mirror the machine's 16-cycle frame budget for 60 fields.
        for (var field = 0; field < 60; field++)
        {
            var total = 0;
            while (total < frameCycles)
            {
                quartz.PushArmCycles(16);
                total += 16;
                while (quartz.QueueVdl())
                {
                    lines++;
                }
            }
        }

        // 60 fields are 60 * 263 = 15,780 scanlines, exactly 30 full two-field cycles.
        // Before the rational accumulator, per-batch 8.24 rounding produced ~15,794
        // lines per emulated second and slipped the VDLP phase by lines per capture.
        Assert.Equal(15_780, lines);
        Assert.Equal(0, quartz.VdHalfFrame);
        Assert.Equal(0, quartz.VdCurrLine);
    }

    [Fact]
    public void PushArmCycles_OneSecond_ProducesTheNtscFieldRate()
    {
        var quartz = new Quartz();
        var halfFrames = 0;
        var previousHalf = quartz.VdHalfFrame;
        var total = 0u;

        while (total < EmulatorConstants.ArmClock)
        {
            var chunk = Math.Min(255u, EmulatorConstants.ArmClock - total);
            quartz.PushArmCycles(chunk);
            total += chunk;

            while (quartz.QueueVdl())
            {
                var currentHalf = quartz.VdHalfFrame;
                if (currentHalf != previousHalf)
                {
                    halfFrames++;
                    previousHalf = currentHalf;
                }
            }
        }

        // NTSC is 60000/1001 fields per second, so one ARM second contains 59.94
        // fields: 59 completed half-frame transitions, not 60.
        Assert.Equal(59, halfFrames);
        Assert.InRange(quartz.VdCurrOverline, 0, EmulatorConstants.VdlFrameLines - 1);
    }

    [Fact]
    public void PushArmCycles_OneSecond_ProducesExactDspAndReferenceVideoTimerCounts()
    {
        var quartz = new Quartz(timerDelayProvider: () => 1000u);
        var dspEvents = 0;
        var vdlEvents = 0;
        var timerEvents = 0;
        var total = 0u;

        while (total < EmulatorConstants.ArmClock)
        {
            var chunk = Math.Min(255u, EmulatorConstants.ArmClock - total);
            quartz.PushArmCycles(chunk);
            total += chunk;

            while (quartz.QueueDsp())
            {
                dspEvents++;
            }

            while (quartz.QueueVdl())
            {
                vdlEvents++;
            }

            while (quartz.QueueTimer())
            {
                timerEvents++;
            }
        }

        // The DSP sample clock is an exact rational accumulator and must produce 44,100
        // samples in one ARM second regardless of batching. The VDL clock is also an exact
        // rational accumulator now: 12.5 MHz / (208,541.67 cycles per field) = 15,764.24
        // lines per ARM second. The timer count follows FreeDO quarz.cpp's default 25 MHz
        // timer clock.
        Assert.Equal(44_100, dspEvents);
        Assert.Equal(15_764, vdlEvents);
        Assert.Equal(25_022, timerEvents);
    }

    [Fact]
    public void OperaTimerMode_WalksSlotsInOrderAndInsertsTheSlackGap()
    {
        var quartz = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 64);
        var slots = new List<int>();

        quartz.PushArmCycles(200);
        while (quartz.QueueTimer(out var timer))
        {
            slots.Add(timer);
        }

        Assert.Equal(ClioTimerMode.OperaScheduler, quartz.TimerMode);
        Assert.True(slots.Count >= 17);
        Assert.Equal(Enumerable.Range(0, 16), slots.Take(16));
        Assert.Equal(0, slots[16]);
        Assert.False(quartz.TimerInGap);
        Assert.InRange(quartz.TimerSlot, 1, 15);
    }

    [Fact]
    public void OperaTimerMode_OneSecondProducesTheExpectedSlotEvents()
    {
        var quartz = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 64);
        var events = 0;
        var total = 0u;

        while (total < EmulatorConstants.ArmClock)
        {
            var chunk = Math.Min(16u, EmulatorConstants.ArmClock - total);
            quartz.PushArmCycles(chunk);
            total += chunk;
            while (quartz.QueueTimer())
            {
                events++;
            }
        }

        // Fifteen 2-cycle slot intervals plus the 34-cycle (4+64 M25M tick) gap:
        // one scan is 64 cycles, or 195,312.5 scans and 3,125,000 slot events per
        // 12.5 MHz second.
        Assert.InRange(events, 3_124_000, 3_126_000);
    }

    [Fact]
    public void OperaTimerMode_ZeroSlackUsesTheFourTickGap()
    {
        var quartz = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 0);
        var events = 0;
        var total = 0u;

        while (total < EmulatorConstants.ArmClock)
        {
            var chunk = Math.Min(16u, EmulatorConstants.ArmClock - total);
            quartz.PushArmCycles(chunk);
            total += chunk;
            while (quartz.QueueTimer())
            {
                events++;
            }
        }

        // A zero slack still has the four-tick post-slot gap: fifteen 2-cycle slot
        // intervals plus the 2-cycle gap make a 32-cycle scan, or 6,250,000 events
        // per 12.5 MHz second.
        Assert.InRange(events, 6_249_000, 6_251_000);
    }

    [Fact]
    public void QueueDsp_DoesNotDriftAcrossSixteenCycleBatches()
    {
        var quartz = new Quartz();
        var events = 0;
        var frameCycles = VideoRegionProfile.Ntsc.GetFrameCycles(EmulatorConstants.ArmClock);

        for (var i = 0; i < 600; i++)
        {
            var total = 0u;
            while (total < frameCycles)
            {
                quartz.PushArmCycles(16);
                total += 16;
                if (quartz.QueueDsp())
                {
                    events++;
                }
            }
        }

        // Each 208,541-cycle field is rounded up to a whole 16-cycle batch, so 600 fields
        // consume 125,126,400 cycles and produce 441,445 samples.
        Assert.InRange(events, 441_440, 441_450);
    }

    [Fact]
    public void QueueDsp_ConsumesOneEventPerCall()
    {
        var quartz = new Quartz();
        quartz.PushArmCycles(255);
        quartz.PushArmCycles(255);

        var count = 0;
        while (quartz.QueueDsp())
        {
            count++;
        }

        Assert.Equal(1, count);
        Assert.Equal(0u, quartz.DspAccumulator >> 24);
    }

    [Fact]
    public void QueueVdl_WrapsAtFrameBoundary()
    {
        var quartz = new Quartz();
        var total = 0u;
        while (total < EmulatorConstants.ArmClock)
        {
            var chunk = Math.Min(255u, EmulatorConstants.ArmClock - total);
            quartz.PushArmCycles(chunk);
            total += chunk;
            while (quartz.QueueVdl())
            {
            }
        }

        Assert.InRange(quartz.VdCurrOverline, 0, EmulatorConstants.VdlFrameLines - 1);
    }

    [Fact]
    public void ArmClock_InvalidValue_Throws()
    {
        var quartz = new Quartz();

        Assert.Throws<ArgumentOutOfRangeException>(() => quartz.ArmClock = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => quartz.ArmClock = -1);
    }

    [Fact]
    public void SaveLoad_RoundtripsAccumulatorsAndLine()
    {
        var quartz = new Quartz();
        quartz.PushArmCycles(255);
        while (quartz.QueueVdl())
        {
        }

        // Exercise the real framed section path so the version-4 exact VDL accumulator
        // is read back instead of the legacy 8.24 conversion.
        var section = new TestSection(StateSectionIds.Quartz, quartz.Version, quartz.SaveState);
        var outer = new StateWriter();
        outer.WriteSection(section);
        StateSectionReader sectionReader = new StateReader(outer.ToArray()).ReadSection();

        var restored = new Quartz();
        restored.LoadState(sectionReader);

        Assert.Equal(quartz.ArmAccumulator, restored.ArmAccumulator);
        Assert.Equal(quartz.DspAccumulator, restored.DspAccumulator);
        Assert.Equal(quartz.VdlAccumulator, restored.VdlAccumulator);
        Assert.Equal(quartz.TimerAccumulator, restored.TimerAccumulator);
        Assert.Equal(quartz.VdCurrOverline, restored.VdCurrOverline);
    }

    [Fact]
    public void LoadState_Version1_ConvertsTheLegacyFreeDoDspFraction()
    {
        const uint legacyFraction = 0x40_0000;
        var section = new TestSection(
            StateSectionIds.Quartz,
            version: 1,
            writer =>
            {
                writer.WriteUInt32(0);
                writer.WriteUInt32(legacyFraction);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
            });
        var outer = new StateWriter();
        outer.WriteSection(section);
        StateSectionReader sectionReader = new StateReader(outer.ToArray()).ReadSection();

        var quartz = new Quartz();
        quartz.LoadState(sectionReader);

        var expected = (uint)(((ulong)legacyFraction * EmulatorConstants.ArmClock) >> 24);
        Assert.Equal(expected, quartz.DspAccumulator);
    }

    [Fact]
    public void LoadState_Version2_RejectsAnOutOfRangeDspRemainder()
    {
        var section = new TestSection(
            StateSectionIds.Quartz,
            version: 2,
            writer =>
            {
                writer.WriteUInt32(0);
                writer.WriteUInt32(EmulatorConstants.ArmClock);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
            });
        var outer = new StateWriter();
        outer.WriteSection(section);
        StateSectionReader sectionReader = new StateReader(outer.ToArray()).ReadSection();

        var quartz = new Quartz();
        Assert.Throws<InvalidStateException>(() => quartz.LoadState(sectionReader));
    }

    [Fact]
    public void SaveLoad_RoundtripsTheOperaTimerState()
    {
        var quartz = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 64);
        quartz.PushArmCycles(200);
        while (quartz.QueueTimer())
        {
        }

        var writer = new StateWriter();
        quartz.SaveState(writer);

        var restored = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 64);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(quartz.TimerAccumulator, restored.TimerAccumulator);
        Assert.Equal(quartz.TimerSlot, restored.TimerSlot);
        Assert.Equal(quartz.TimerInGap, restored.TimerInGap);
    }

    [Fact]
    public void LoadState_Version2_DefaultsTheOperaTimerFields()
    {
        var section = new TestSection(
            StateSectionIds.Quartz,
            version: 2,
            writer =>
            {
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
            });
        var outer = new StateWriter();
        outer.WriteSection(section);
        StateSectionReader sectionReader = new StateReader(outer.ToArray()).ReadSection();

        var quartz = new Quartz();
        quartz.LoadState(sectionReader);

        Assert.Equal(0, quartz.TimerSlot);
        Assert.False(quartz.TimerInGap);
        Assert.Equal(0u, quartz.TimerAccumulator);
    }

    [Fact]
    public void LoadState_Version3_RejectsAnInvalidTimerSlot()
    {
        var section = new TestSection(
            StateSectionIds.Quartz,
            version: 3,
            writer =>
            {
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt64(0);
                writer.WriteUInt32(16);
                writer.WriteUInt32(0);
            });
        var outer = new StateWriter();
        outer.WriteSection(section);
        StateSectionReader sectionReader = new StateReader(outer.ToArray()).ReadSection();

        var quartz = new Quartz();
        Assert.Throws<InvalidStateException>(() => quartz.LoadState(sectionReader));
    }

    [Fact]
    public void LoadState_InvalidLine_Throws()
    {
        var writer = new StateWriter();
        writer.WriteUInt32(0);
        writer.WriteUInt32(0);
        writer.WriteUInt32(0);
        writer.WriteUInt32(0);
        writer.WriteUInt32(EmulatorConstants.VdlFrameLines);

        var quartz = new Quartz();
        var reader = new StateReader(writer.ToArray());

        Assert.Throws<InvalidStateException>(() => quartz.LoadState(reader));
    }

    [Fact]
    public void LoadState_RescalesAccumulatorsFromTheSavedClock()
    {
        int savedClock = EmulatorConstants.ArmClock * 2;
        var saved = new Quartz(
            new EmulatorTuning
            {
                ArmClock = savedClock,
                ClioTimers = ClioTimerMode.OperaScheduler,
            },
            () => 64);
        saved.PushArmCycles(250);
        saved.PushArmCycles(250);
        uint savedDsp = saved.DspAccumulator;
        uint savedVdl = saved.VdlAccumulator;
        Assert.True(savedDsp >= EmulatorConstants.ArmClock);

        var writer = new StateWriter();
        saved.SaveState(writer);

        var restored = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 64);
        restored.LoadState(new StateReader(writer.ToArray()), savedClock);

        uint expectedDsp = (uint)Math.Round(savedDsp * (EmulatorConstants.ArmClock / (double)savedClock));
        Assert.Equal(expectedDsp, restored.DspAccumulator);
        Assert.InRange((long)restored.VdlAccumulator - savedVdl, -1, 1);
    }

    [Fact]
    public void LoadState_RejectsAnUnboundedOperaTimerAccumulator()
    {
        var section = new TestSection(
            StateSectionIds.Quartz,
            version: 3,
            writer =>
            {
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
                writer.WriteUInt64(ulong.MaxValue);
                writer.WriteUInt32(0);
                writer.WriteUInt32(0);
            });
        var outer = new StateWriter();
        outer.WriteSection(section);
        StateSectionReader sectionReader = new StateReader(outer.ToArray()).ReadSection();

        var quartz = new Quartz(
            new EmulatorTuning { ClioTimers = ClioTimerMode.OperaScheduler },
            () => 64);
        Assert.Throws<InvalidStateException>(() => quartz.LoadState(sectionReader));
    }

    [Fact]
    public void Reset_ClearsAllState()
    {
        var quartz = new Quartz();
        quartz.PushArmCycles(255);
        while (quartz.QueueVdl())
        {
        }

        quartz.Reset();

        Assert.Equal(0u, quartz.ArmAccumulator);
        Assert.Equal(0u, quartz.DspAccumulator);
        Assert.Equal(0u, quartz.VdlAccumulator);
        Assert.Equal(0u, quartz.TimerAccumulator);
        Assert.Equal(0, quartz.VdCurrOverline);
    }

    private sealed class TestSection : IStateSection
    {
        private readonly Action<IStateWriter> _save;

        internal TestSection(uint id, ushort version, Action<IStateWriter> save)
        {
            Id = id;
            Version = version;
            _save = save;
        }

        public uint Id { get; }

        public ushort Version { get; }

        public void Save(IStateWriter writer)
        {
            _save(writer);
        }

        public void Load(IStateReader reader)
        {
        }
    }
}
