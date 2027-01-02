using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Cpu;

namespace FiveDo.Tests.M2;

public sealed class M2DeviceTests
{
    [Fact]
    public void Scheduler_FiresTimersInOrderAndRoundTripsState()
    {
        var scheduler = new M2Scheduler();
        var fired = new List<string>();
        M2Timer first = scheduler.CreateTimer("first", param => fired.Add($"first:{param}"));
        M2Timer second = scheduler.CreateTimer("second", param => fired.Add($"second:{param}"));
        M2Timer cancelled = scheduler.CreateTimer("cancelled", _ => fired.Add("cancelled"));
        first.Schedule(10, 1);
        second.Schedule(10, 2);
        cancelled.Schedule(5);
        cancelled.Cancel();

        scheduler.Advance(10);
        Assert.Equal("first:1|second:2", string.Join('|', fired));
        Assert.Equal(10ul, scheduler.Time);
        Assert.Equal(3, scheduler.TimerCount);
        Assert.False(cancelled.IsScheduled);

        var writer = new StateWriter();
        scheduler.Save(writer);
        fired.Clear();

        var restoredScheduler = new M2Scheduler();
        var restoredFired = new List<string>();
        restoredScheduler.CreateTimer("first", param => restoredFired.Add($"first:{param}")).Schedule(1);
        restoredScheduler.CreateTimer("second", param => restoredFired.Add($"second:{param}")).Schedule(1);
        restoredScheduler.CreateTimer("cancelled", _ => restoredFired.Add("cancelled")).Schedule(1);
        restoredScheduler.Load(new StateReader(writer.ToArray()));
        restoredScheduler.Advance(4);
        Assert.Empty(restoredFired);
    }

    [Fact]
    public void Scheduler_AdvanceOneTickFiresDueTimersAndRestoresFromState()
    {
        var scheduler = new M2Scheduler();
        var fired = new List<string>();
        M2Timer first = scheduler.CreateTimer("first", _ => fired.Add($"first@{scheduler.Time}"));
        M2Timer second = scheduler.CreateTimer("second", _ => fired.Add($"second@{scheduler.Time}"));
        M2Timer cancelled = scheduler.CreateTimer("cancelled", _ => fired.Add("cancelled"));
        first.Schedule(2);
        second.Schedule(4);
        cancelled.Schedule(3);
        cancelled.Cancel();

        for (int i = 0; i < 4; i++)
        {
            scheduler.AdvanceOneTick();
        }

        Assert.Equal(4ul, scheduler.Time);
        Assert.Equal("first@2|second@4", string.Join('|', fired));
        first.Schedule(2);
        var writer = new StateWriter();
        scheduler.Save(writer);
        fired.Clear();

        var restored = new M2Scheduler();
        var restoredFired = new List<string>();
        restored.CreateTimer("first", _ => restoredFired.Add($"first@{restored.Time}"));
        restored.CreateTimer("second", _ => restoredFired.Add("second"));
        restored.CreateTimer("cancelled", _ => restoredFired.Add("cancelled"));
        restored.Load(new StateReader(writer.ToArray()));
        for (int i = 0; i < 2; i++)
        {
            restored.AdvanceOneTick();
        }

        Assert.Equal(6ul, restored.Time);
        Assert.Equal("first@6", string.Join('|', restoredFired));
    }

    [Fact]
    public void Scheduler_SavedArmedTimersRestoreAndFire()
    {
        var original = new M2Scheduler();
        original.CreateTimer("a", _ => { }).Schedule(5, 1);
        var writer = new StateWriter();
        original.Save(writer);

        var restored = new M2Scheduler();
        var firedRestored = new List<string>();
        restored.CreateTimer("a", p => firedRestored.Add($"a:{p}")).Schedule(1, 9);
        restored.Load(new StateReader(writer.ToArray()));
        restored.Advance(5);
        Assert.Single(firedRestored);
        Assert.Equal("a:1", firedRestored[0]);
    }

    [Fact]
    public void Scheduler_ScheduleAtAbortsWhenTimerBecomesFirst()
    {
        var scheduler = new M2Scheduler();
        M2Timer first = scheduler.CreateTimer("first", _ => { });
        M2Timer second = scheduler.CreateTimer("second", _ => { });
        first.ScheduleAt(100);
        second.ScheduleAt(200);
        scheduler.BeginCpuExecution(0);
        Assert.False(scheduler.ConsumeAbortRequest());

        // Rescheduling the current head later still leaves it as first_timer().
        first.ScheduleAt(150);
        Assert.True(scheduler.ConsumeAbortRequest());
        Assert.False(scheduler.ConsumeAbortRequest());

        // A different timer inserted ahead of the head aborts as well.
        second.ScheduleAt(50);
        Assert.True(scheduler.ConsumeAbortRequest());

        // Moving the head behind another timer no longer makes it first.
        second.ScheduleAt(300);
        Assert.False(scheduler.ConsumeAbortRequest());

        // Equal expiry keeps the already-armed timer first because it has lower order.
        second.ScheduleAt(150);
        Assert.False(scheduler.ConsumeAbortRequest());
        scheduler.EndCpuExecution();
    }

    [Fact]
    public void Timing_ConvertsWallClockUnitsAndSampleTicks()
    {
        Assert.Equal((ulong)M2Constants.CpuClockHz, M2Timing.FromMilliseconds(1000));
        Assert.Equal((ulong)M2Constants.CpuClockHz, M2Timing.FromMicroseconds(1_000_000));
        Assert.Equal((ulong)M2Constants.CpuClockHz, M2Timing.FromNanoseconds(1_000_000_000));
        Assert.Equal(1ul, M2Timing.FromNanoseconds(1));
        Assert.Equal(1512ul, M2Timing.PeriodForHertz(44_100));
        Assert.Equal(0ul, M2Timing.TickForSample(0, 44_100));
        Assert.Equal(1511ul, M2Timing.TickForSample(1, 44_100));
        Assert.Throws<ArgumentOutOfRangeException>(() => M2Timing.PeriodForHertz(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => M2Timing.TickForSample(1, 0));
    }

    [Fact]
    public void Bus_ZeroFilledUnmappedAccessesAndObservers()
    {
        var bus = new M2Bus { ZeroFillUnmapped = true };
        int unmapped = 0;
        bus.UnmappedAccessHandler = (_, _) => unmapped++;
        var observed = new List<(uint Address, int Width, bool Write)>();
        bus.AccessObserver = (address, width, write) => observed.Add((address, width, write));

        bus.WriteUInt32(0x100, 0x1234_5678);
        Assert.Equal(0u, bus.ReadUInt32(0x100));
        Assert.Equal(2, unmapped);
        Assert.Equal(0x100u, observed[0].Address);
        Assert.Equal(4, observed[0].Width);
        Assert.True(observed[0].Write);
        Assert.False(observed[1].Write);

        bus.Map(0x1000, 0x10, new M2Memory(0x10), "dev");
        bus.WriteUInt16(0x1002, 0xABCD);
        Assert.Equal(0xABCDu, bus.ReadUInt16(0x1002));
        Assert.Throws<ArgumentOutOfRangeException>(() => bus.Map(0x2000, 0, new M2Memory(4), "zero"));
        Assert.Throws<InvalidOperationException>(() => bus.Map(0x1008, 0x10, new M2Memory(0x10), "overlap"));
        Assert.Throws<ArgumentOutOfRangeException>(() => bus.Map(0xFFFF_FF00, 0x200, new M2Memory(0x200), "wrap"));
    }

    [Fact]
    public void Bus_HandlesSharedPageRegionsAndRegionsCrossingPageBoundaries()
    {
        var bus = new M2Bus { ZeroFillUnmapped = true };
        bus.Map(0x1000, 8, new M2Memory(8), "first");
        bus.Map(0x2000, 8, new M2Memory(8), "second");
        bus.Map(0x3FFF0, 0x20, new M2Memory(0x20), "cross-page");

        bus.WriteUInt16(0x1000, 0x1234);
        bus.WriteUInt16(0x2000, 0x5678);
        bus.WriteUInt32(0x3FFFE, 0xDEAD_BEEF);

        Assert.Equal(0x1234, bus.ReadUInt16(0x1000));
        Assert.Equal(0x5678, bus.ReadUInt16(0x2000));
        Assert.Equal(0u, bus.ReadUInt32(0x1800));
        Assert.Equal(0xDEAD_BEEF, bus.ReadUInt32(0x3FFFE));
        Assert.Equal(0u, bus.ReadUInt32(0x4F000));
        Assert.Throws<M2BusAccessException>(() => bus.ReadUInt64(0x4000E));
    }

    [Fact]
    public void Cpu_ExceptionVectorsFollowIbrAndIp()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[0x3DA] = 0x4000_0000;
        cpu.Pc = 0;
        Execute(cpu, memory, 0x4400_0002u);
        Assert.Equal(0x4000_0C00u, cpu.Pc);
        Assert.Equal(4u, cpu.Srr0);
        Assert.Equal(0u, cpu.Srr1);

        PowerPc602 high = CreateCpu(out M2Memory highMemory);
        high.Spr[0x3DA] = 0x4000_0000;
        high.Msr = 0x40;
        high.Pc = 0;
        Execute(high, highMemory, 0x4400_0002u);
        Assert.Equal(0xFFF0_0C00u, high.Pc);
        Assert.Equal(0x40u, high.Srr1);
    }

    [Fact]
    public void Cpu_PowSleepWakesOnExternalInterrupt()
    {
        PowerPc602 cpu = CreateCpu(out _);
        cpu.Pc = 0x4000_0000;
        cpu.Msr = 0x0004_8000; // POW + EE
        cpu.Step();
        Assert.Equal(0x4000_0000u, cpu.Pc);
        Assert.Equal(1ul, cpu.CpuCycles);

        cpu.SetExternalInterrupt(true);
        cpu.Step();
        Assert.Equal(0x0000_0500u, cpu.Pc);
        Assert.Equal(0x4000_0000u, cpu.Srr0);
        Assert.Equal(0x0000_8000u, cpu.Srr1);
        Assert.Equal(0u, cpu.Msr & 0x0004_8000u);
        Assert.Equal(1u, cpu.PendingInterrupts & 0x01u);
        cpu.SetExternalInterrupt(false);
        Assert.Equal(0u, cpu.PendingInterrupts & 0x01u);
    }

    [Fact]
    public void Cpu_DecrementerCrossingTakesDecrementerVector()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        FillNops(memory, 0, 32);
        cpu.Msr = 0x8000;
        cpu.Dec = 0;
        for (int i = 0; i < 8; i++)
        {
            cpu.Step();
        }

        Assert.Equal(8ul, cpu.CpuCycles);
        Assert.Equal(32u, cpu.Pc);
        cpu.Step();
        Assert.Equal(0x0000_0900u, cpu.Pc);
        Assert.Equal(32u, cpu.Srr0);
        Assert.Equal(0x8000u, cpu.Srr1);
        Assert.Equal(0u, cpu.PendingInterrupts & 0x02u);
    }

    [Fact]
    public void Cpu_TimeBaseAdvancesEveryEightCycles()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        FillNops(memory, 0, 32);
        cpu.Msr = 0;
        for (int i = 0; i < 16; i++)
        {
            cpu.Step();
        }

        Assert.Equal(16ul, cpu.CpuCycles);
        Assert.Equal(2ul, cpu.TimeBase);
    }

    [Fact]
    public void Cpu_EsaAndDsaSaveRestoreMSRAndRequireSA()
    {
        PowerPc602 esa = CreateCpu(out M2Memory esaMemory);
        esa.Msr = 0x0000_8000 | 0x0000_4000 | 0x0080_0000; // EE + PR + AP, SA clear
        esa.Pc = 0;
        Execute(esa, esaMemory, 0x7C00_04A8u); // ESA enters supervisor access
        Assert.Equal(0x0040_0000u, esa.Msr);
        Assert.Equal(0xDu, esa.Spr[0x3DB] & 0xFu);

        esa.Pc = 0;
        Execute(esa, esaMemory, 0x7C00_04E8u); // DSA restores EE + PR + AP
        Assert.Equal(0x0080_C000u, esa.Msr);

        esa.Msr = 0x0040_0000; // already in supervisor access
        esa.Pc = 0;
        Execute(esa, esaMemory, 0x7C00_04A8u); // ESA requires SA clear
        Assert.Equal(0x0000_0700u, esa.Pc);
        Assert.Equal(0x0002_0000u, esa.Srr1 & 0x0007_0000u);

        PowerPc602 dsa = CreateCpu(out M2Memory dsaMemory);
        dsa.Msr = 0;
        dsa.Pc = 0;
        Execute(dsa, dsaMemory, 0x7C00_04E8u); // DSA requires SA set
        Assert.Equal(0x0000_0700u, dsa.Pc);
    }

    [Fact]
    public void Eeprom93C46_ReadsBigEndianWordsAndUnlocks()
    {
        byte[] image = new byte[128];
        image[0] = 0x47;
        image[1] = 0x58;
        image[2] = 0x36;
        image[3] = 0x32;
        var scheduler = new M2Scheduler();
        var eeprom = new M2Eeprom93C46(scheduler, image);
        Assert.Equal(0x4758, eeprom.PeekWord(0));
        Assert.Equal(0x3632, eeprom.PeekWord(1));
        var exported = new byte[128];
        eeprom.ExportImage(exported);
        Assert.Equal(image.AsSpan(0, 4).ToArray(), exported.AsSpan(0, 4).ToArray());

        Assert.Equal(0x4758, ReadEepromWord(eeprom, scheduler, 0));
        Assert.Equal(0x3632, ReadEepromWord(eeprom, scheduler, 1));

        Assert.True(eeprom.IsLocked);
        SendEepromCommand(eeprom, scheduler, 0x30); // WRDS disable -> unlock (address bits 11xxxx)
        Assert.False(eeprom.IsLocked);
    }

    [Fact]
    public void KonamiIo_ExposesInputsAtaLineAndSioEcho()
    {
        var scheduler = new M2Scheduler();
        var eeprom = new M2Eeprom93C46(scheduler);
        var state = new M2InputState
        {
            DipSwitches = 0x5A,
            Service = true,
            CoinMask = 0b0001,
            StartMask = 0b0010,
            Player1 = new M2PlayerInput { StickX = -1, StickY = 1, Buttons = 0x01 },
        };
        var ata = new TestSignal(true);
        var io1 = new M2KonamiIo(M2KonamiIoWindow.Io1, () => state, eeprom, () => ata.Value);
        Assert.Equal(0xFFFF, io1.PeekRegister(0));
        Assert.Equal(0x5A, io1.PeekRegister(2));
        ushort port3 = io1.PeekRegister(3);
        Assert.Equal(0, port3 & 0x0001);
        Assert.Equal(0, port3 & 0x0010);
        Assert.NotEqual(0, port3 & 0x0100);
        Assert.NotEqual(0, port3 & 0x2000);
        Assert.Equal(0x1C00, port3 & 0x1C00);
        Assert.Equal(0, io1.PeekRegister(6) & 0x0004); // service active low
        ata.Value = false;
        Assert.Equal(0, io1.PeekRegister(3) & 0x2000);

        var gunState = new M2InputState
        {
            Service2 = true,
            Service3 = true,
            CoinMask = 0b0100,
            StartMask = 0b0111,
        };
        var gunIo1 = new M2KonamiIo(M2KonamiIoWindow.Io1, () => gunState, eeprom, () => false, M2InputProfile.LightGun);
        ushort p4 = gunIo1.PeekRegister(4);
        Assert.Equal(0, p4 & 0x0001);
        Assert.Equal(0, p4 & 0x0002);
        Assert.Equal(0, p4 & 0x0004);
        Assert.Equal(0, p4 & 0x0008);
        Assert.Equal(0, p4 & 0x0080);
        Assert.Equal(0, p4 & 0x8000);

        var sio = new M2KonamiIo(M2KonamiIoWindow.Sio, () => state, eeprom, () => ata.Value);
        sio.WriteUInt16(0x0E, 0xAB00);
        Assert.Equal(0xAB00, sio.ReadUInt16(0x0E));
        Assert.Equal(0xAB, sio.ReadByte(0x0E));
        Assert.Equal(0, sio.ReadByte(0x0F));
        Assert.Equal(0, sio.ReadUInt16(0x0C));
    }

    [Fact]
    public void KonamiIo_LightGunAndCpuIdRegisters()
    {
        var scheduler = new M2Scheduler();
        var eeprom = new M2Eeprom93C46(scheduler);
        var input = new M2InputState
        {
            Player1 = new M2PlayerInput { GunX = 320, GunY = 120, Trigger = true, AimUp = true },
        };
        var io0 = new M2KonamiIo(M2KonamiIoWindow.Io0, () => input, eeprom, () => false, M2InputProfile.LightGun);
        Assert.Equal(0x4001, io0.PeekRegister(0)); // Swap16(320)
        Assert.Equal(0x7800, io0.PeekRegister(4)); // Swap16(120)
        Assert.Equal(0, io0.PeekRegister(8) & 0x0100);

        var low = new TestSignal(true);
        var cpu1 = new M2CpuId(false, () => low.Value);
        var cpu2 = new M2CpuId(true, () => low.Value);
        Assert.Equal(0x4000_0000u, cpu1.ReadUInt32(0));
        Assert.Equal(0xC000_0000u, cpu2.ReadUInt32(0));
        low.Value = false;
        Assert.Equal(0u, cpu1.Value);
        Assert.Equal(0x8000_0000u, cpu2.Value);
    }

    [Fact]
    public void Cde_ReportsIdsAndPerforms16BitDma()
    {
        var bus = new M2Bus();
        var source = new M2Memory(0x20);
        source.WriteUInt32(0, 0x1234_5678);
        source.WriteUInt32(4, 0x9ABC_DEF0);
        bus.Map(0x2000_0000, 0x20, source, "bio-slot0");
        var dest = new M2Memory(0x20);
        bus.Map(0x4000_0000, 0x20, dest, "ram");
        var scheduler = new M2Scheduler();
        var cde = new M2Cde(scheduler, bus);
        bool? lastIrq = null;
        cde.InterruptHandler = state => lastIrq = state;

        Assert.Equal(0x0001_0000u, cde.ReadUInt32(0));
        Assert.Equal(M2Cde.ArcadeSystemConfig, cde.ReadUInt32(0x280));
        cde.WriteUInt32(0x1C, 0x80);
        cde.WriteUInt32(0x240, 0x800);
        cde.WriteUInt32(0x1004, 0x2000_0000);
        cde.WriteUInt32(0x1008, 0x4000_0000);
        cde.WriteUInt32(0x100C, 8);
        cde.WriteUInt32(0x1000, 0x80);
        Assert.Equal(4ul, cde.DmaTransferCount);
        Assert.Equal(0x1234_5678u, dest.ReadUInt32(0));
        Assert.Equal(0x9ABC_DEF0u, dest.ReadUInt32(4));

        scheduler.Advance(2);
        Assert.NotEqual(0u, cde.InterruptStatus & 0x80u);
        Assert.True(lastIrq);
        cde.WriteUInt32(0x418, 0x80);
        Assert.Equal(0u, cde.InterruptStatus & 0x80u);
        Assert.False(lastIrq);
    }

    [Fact]
    public void Cde_Performs8BitDma()
    {
        var bus = new M2Bus();
        var source = new M2Memory(0x20);
        source.WriteUInt32(0, 0x1234_5678);
        bus.Map(0x2000_0000, 0x20, source, "bio-slot0");
        var dest = new M2Memory(0x20);
        bus.Map(0x4000_0000, 0x20, dest, "ram");
        var cde = new M2Cde(new M2Scheduler(), bus);
        cde.WriteUInt32(0x240, 0);
        cde.WriteUInt32(0x1004, 0x2000_0000);
        cde.WriteUInt32(0x1008, 0x4000_0000);
        cde.WriteUInt32(0x100C, 4);
        cde.WriteUInt32(0x1000, 0x80);
        Assert.Equal(4ul, cde.DmaTransferCount);
        Assert.Equal(0x12, dest.ReadByte(0));
        Assert.Equal(0x34, dest.ReadByte(1));
        Assert.Equal(0x56, dest.ReadByte(2));
        Assert.Equal(0x78, dest.ReadByte(3));
    }

    [Fact]
    public void Cde_PerformsPowerBusToBioBusDmaIn8And16BitModes()
    {
        var bus = new M2Bus();
        var source = new M2Memory(0x40);
        source.WriteUInt32(0, 0x1234_5678);
        source.WriteUInt32(4, 0x9ABC_DEF0);
        source.WriteUInt32(0x10, 0xCAFE_BABE);
        bus.Map(0x4000_0000, 0x40, source, "powerbus");
        var dest = new M2Memory(0x40);
        bus.Map(0x2000_0000, 0x40, dest, "bio-slot0");
        var scheduler = new M2Scheduler();
        var cde = new M2Cde(scheduler, bus);

        cde.WriteUInt32(0x240, 0x800);
        cde.WriteUInt32(0x1004, 0x2000_0000);
        cde.WriteUInt32(0x1008, 0x4000_0000);
        cde.WriteUInt32(0x100C, 8);
        cde.WriteUInt32(0x1000, 0x480);
        Assert.Equal(4ul, cde.DmaTransferCount);
        Assert.Equal(0x1234_5678u, dest.ReadUInt32(0));
        Assert.Equal(0x9ABC_DEF0u, dest.ReadUInt32(4));
        Assert.Equal(0x2000_0008u, cde.ReadUInt32(0x1004));
        Assert.Equal(0x4000_0008u, cde.ReadUInt32(0x1008));
        Assert.Equal(0u, cde.ReadUInt32(0x100C));
        scheduler.Advance(2);
        Assert.NotEqual(0u, cde.InterruptStatus & 0x80u);
        cde.WriteUInt32(0x418, 0x80);

        cde.WriteUInt32(0x240, 0);
        cde.WriteUInt32(0x1024, 0x2000_0010);
        cde.WriteUInt32(0x1028, 0x4000_0010);
        cde.WriteUInt32(0x102C, 4);
        cde.WriteUInt32(0x1020, 0x480);
        Assert.Equal(8ul, cde.DmaTransferCount);
        Assert.Equal(0xCAFE_BABEu, dest.ReadUInt32(0x10));
        scheduler.Advance(2);
        Assert.NotEqual(0u, cde.InterruptStatus & 0x100u);
    }

    [Fact]
    public void Cde_PowerBusToBioBusDmaChainsNextDescriptors()
    {
        var bus = new M2Bus();
        var source = new M2Memory(0x80);
        source.WriteUInt32(0, 0x1122_3344);
        source.WriteUInt32(4, 0x5566_7788);
        source.WriteUInt32(0x40, 0xAABB_CCDD);
        source.WriteUInt32(0x44, 0x0102_0304);
        bus.Map(0x4000_0000, 0x80, source, "powerbus");
        var dest = new M2Memory(0x80);
        bus.Map(0x2000_0000, 0x80, dest, "bio-slot0");
        var scheduler = new M2Scheduler();
        var cde = new M2Cde(scheduler, bus);

        cde.WriteUInt32(0x1004, 0x2000_0000);
        cde.WriteUInt32(0x1008, 0x4000_0000);
        cde.WriteUInt32(0x100C, 8);
        cde.WriteUInt32(0x1014, 0x2000_0020);
        cde.WriteUInt32(0x1018, 0x4000_0040);
        cde.WriteUInt32(0x101C, 8);
        cde.WriteUInt32(0x1000, 0x4C0);
        Assert.Equal(8ul, cde.DmaTransferCount);
        Assert.Equal(0x1122_3344u, dest.ReadUInt32(0));
        Assert.Equal(0x5566_7788u, dest.ReadUInt32(4));
        Assert.Equal(0u, dest.ReadUInt32(0x20));
        scheduler.Advance(2);
        Assert.Equal(0xAABB_CCDDu, dest.ReadUInt32(0x20));
        Assert.Equal(0x0102_0304u, dest.ReadUInt32(0x24));
        Assert.Equal(16ul, cde.DmaTransferCount);
        Assert.Equal(0u, cde.ReadUInt32(0x1000) & 0xC0u);
        Assert.NotEqual(0u, cde.InterruptStatus & 0x80u);
    }

    [Fact]
    public void Cde_GpioRegistersReflectOutputAndInputPins()
    {
        var cde = new M2Cde(new M2Scheduler(), new M2Bus());
        Assert.Equal(0u, cde.ReadUInt32(0x30));
        Assert.Equal(0u, cde.ReadUInt32(0x34));

        cde.WriteUInt32(0x34, 0x02);
        Assert.Equal(0x02u, cde.ReadUInt32(0x34));
        cde.WriteUInt32(0x34, 0x01);
        Assert.Equal(0x23u, cde.ReadUInt32(0x34));
        cde.WriteUInt32(0x400 + 0x34, 0x01);
        Assert.Equal(0x02u, cde.ReadUInt32(0x34));

        cde.WriteUInt32(0x30, 0x10);
        cde.SetGpioInput(1, true);
        Assert.Equal(0x30u, cde.ReadUInt32(0x30));
        cde.SetGpioInput(1, false);
        Assert.Equal(0x10u, cde.ReadUInt32(0x30));
        Assert.Throws<ArgumentOutOfRangeException>(() => cde.SetGpioInput(0, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => cde.SetGpioInput(3, true));
    }

    [Fact]
    public void Cde_GpioInterruptEdgesRespectPolarityAndEnable()
    {
        var cde = new M2Cde(new M2Scheduler(), new M2Bus());
        bool? interruptLine = null;
        cde.InterruptHandler = state => interruptLine = state;
        cde.WriteUInt32(0x30, 0x10);
        cde.WriteUInt32(0x34, 0x08);

        cde.SetGpioInput(1, true);
        Assert.NotEqual(0u, cde.ReadUInt32(0x18) & 0x04u);
        Assert.Equal(false, interruptLine);
        cde.WriteUInt32(0x1C, 0x04);
        Assert.Equal(true, interruptLine);
        cde.WriteUInt32(0x418, 0x04);
        Assert.Equal(0u, cde.ReadUInt32(0x18) & 0x04u);
        Assert.Equal(false, interruptLine);

        cde.SetGpioInput(2, true);
        Assert.Equal(0u, cde.ReadUInt32(0x18) & 0x02u);
        cde.SetGpioInput(2, false);
        Assert.NotEqual(0u, cde.ReadUInt32(0x18) & 0x02u);
        cde.WriteUInt32(0x418, 0x02);

        cde.WriteUInt32(0x30, 0x02);
        cde.SetGpioInput(1, false);
        cde.SetGpioInput(1, true);
        Assert.Equal(0u, cde.ReadUInt32(0x18) & 0x04u);
    }

    [Fact]
    public void Cde_GpioMachineStateRoundTripsRegistersAndInputs()
    {
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200]);
        machine.Cde.WriteUInt32(0x30, 0x10);
        machine.Cde.WriteUInt32(0x34, 0x03);
        machine.Cde.SetGpioInput(1, true);
        Assert.NotEqual(0u, machine.Cde.ReadUInt32(0x18) & 0x04u);

        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(0x30u, restored.Cde.ReadUInt32(0x30));
        Assert.Equal(0x23u, restored.Cde.ReadUInt32(0x34));
        Assert.NotEqual(0u, restored.Cde.ReadUInt32(0x18) & 0x04u);

        restored.Cde.WriteUInt32(0x418, 0x04);
        restored.Cde.SetGpioInput(1, false);
        Assert.Equal(0u, restored.Cde.ReadUInt32(0x18) & 0x04u);
        Assert.Equal(0x10u, restored.Cde.ReadUInt32(0x30));
    }

    [Fact]
    public void Cde_ByteAndHalfwordWritesPreserveAdjacentRegisterLanes()
    {
        var cde = new M2Cde(new M2Scheduler(), new M2Bus());
        cde.WriteUInt32(0x00C, 0x1234_5678);
        cde.WriteUInt16(0x00C, 0xABCD);
        Assert.Equal(0xABCD_5678u, cde.ReadUInt32(0x00C));
        cde.WriteByte(0x00F, 0x9A);
        Assert.Equal(0xABCD_569Au, cde.ReadUInt32(0x00C));

        var home = new M2Machine(M2BoardConfig.CreateHomeFz35s(), new byte[0x200]);
        home.Cde.WriteUInt32(0x204, 0x0000_0080);
        home.Cde.WriteByte(0x205, 0x01);
        Assert.Equal(0x0001_0080u, home.Cde.ReadUInt32(0x204));
        home.Cde.WriteUInt32(0x30, 0x11);
        home.Cde.WriteByte(0x33, 0x15);
        Assert.Equal(0x15u, home.Cde.ReadUInt32(0x30));
    }

    [Fact]
    public void Cde_RejectsUnsupportedDmaModes()
    {
        var bus = new M2Bus();
        bus.Map(0x2000_0000, 0x20, new M2Memory(0x20), "bio-slot0");
        bus.Map(0x4000_0000, 0x20, new M2Memory(0x20), "ram");

        M2Cde CreateConfigured(ushort setup, uint count, uint destination)
        {
            var cde = new M2Cde(new M2Scheduler(), bus);
            cde.WriteUInt32(0x240, setup);
            cde.WriteUInt32(0x1004, 0x2000_0000);
            cde.WriteUInt32(0x1008, destination);
            cde.WriteUInt32(0x100C, count);
            return cde;
        }

        Assert.Throws<NotSupportedException>(() => CreateConfigured(0x800, 3, 0x4000_0000).WriteUInt32(0x1000, 0x480));
        Assert.Throws<NotSupportedException>(() => CreateConfigured(0x800, 3, 0x4000_0000).WriteUInt32(0x1000, 0x80));
        Assert.Throws<NotSupportedException>(() => CreateConfigured(0x800, 4, 0x4000_0001).WriteUInt32(0x1000, 0x80));
        M2Cde invalidAddress = CreateConfigured(0x800, 4, 0x4000_0000);
        invalidAddress.WriteUInt32(0x1004, 0x1000_0000);
        Assert.Throws<NotSupportedException>(() => invalidAddress.WriteUInt32(0x1000, 0x80));
    }

    [Fact]
    public void Cde_DmaValidationFailureAndResetDoNotArmCompletion()
    {
        var bus = new M2Bus();
        bus.Map(0x2000_0000, 0x20, new M2Memory(0x20), "bio-slot0");
        bus.Map(0x4000_0000, 0x20, new M2Memory(0x20), "ram");
        var scheduler = new M2Scheduler();
        var cde = new M2Cde(scheduler, bus);
        cde.WriteUInt32(0x240, 0x800);
        cde.WriteUInt32(0x1004, 0x2000_0000);
        cde.WriteUInt32(0x1008, 0x4000_0000);
        cde.WriteUInt32(0x100C, 3);

        Assert.Throws<NotSupportedException>(() => cde.WriteUInt32(0x1000, 0x80));
        Assert.Equal(0u, cde.ReadUInt32(0x1000));
        Assert.Equal(0ul, cde.DmaTransferCount);
        scheduler.Advance(2);
        Assert.Equal(0u, cde.InterruptStatus & 0x80u);

        cde.WriteUInt32(0x100C, 4);
        cde.WriteUInt32(0x1000, 0x280); // Reset | CurrentValid.
        Assert.Equal(0u, cde.ReadUInt32(0x1000));
        Assert.Equal(0ul, cde.DmaTransferCount);
        scheduler.Advance(2);
        Assert.Equal(0u, cde.InterruptStatus & 0x80u);
    }

    [Fact]
    public void Vdu_BeamPositionTimersAndVdlParsers()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.Ntsc);
        var vdu = new M2Vdu(scheduler, timing);
        int vint0Count = 0;
        bool vint0State = false;
        int vint1Count = 0;
        vdu.Vint0Handler = state =>
        {
            vint0State = state;
            if (state)
            {
                vint0Count++;
            }
        };
        vdu.Vint1Handler = state =>
        {
            if (state)
            {
                vint1Count++;
            }
        };

        Assert.Equal(21u << 3, vdu.ReadVloc());
        vdu.WriteUInt32(0x04, 100u << 20); // VLINE0 = 100
        ulong frameTicks = (timing.FrameNumerator / timing.FrameDenominator) + 2;
        scheduler.Advance(frameTicks);
        Assert.True(vint0Count > 0);
        Assert.True(vint0State);
        Assert.NotEqual(0u, vdu.Vint & 0x8000_0000u);
        Assert.Equal(0, vint1Count);
        vdu.WriteUInt32(0x404, 0x8000_0000u);
        Assert.Equal(0u, vdu.Vint & 0x8000_0000u);
        Assert.False(vint0State);

        uint dcWord = 0x8000_0000u | 0x0002_0000u | 0x0000_8000u | 0x0000_0800u | 0x0000_0200u;
        vdu.ParseDisplayControlWord(dcWord);
        Assert.Equal(0x0360_0000u, vdu.Vdc0);
        vdu.ParseDisplayControlWord(0x8000_0000u);
        Assert.Equal(0u, vdu.Vdc0);
        vdu.ParseDisplayControlWord(0x9000_0000u | 0x0002_0000u);
        Assert.Equal(0x0200_0000u, vdu.Vdc1);

        uint avWord = 0xA000_0000u | (0x123u << 18) | 0x0002_0000u | (0x155u << 6) | 0x20u | 0x10u | 0x08u | 0x04u | 0x02u;
        vdu.ParseAvWord(avWord);
        Assert.Equal((0x123u << 21) | (0x155u << 7) | 0x0Cu, vdu.Avdi);

        uint lcWord = 0xD000_0000u | 0x0080_0000u | 0x0004_0000u | 0x0008_0000u | 0x0000_2000u | 0x0000_1000u;
        vdu.ParseListControlWord(lcWord);
        Assert.Equal(0x1460_0000u, vdu.Vdli);
        vdu.ParseListControlWord(0xC000_0000u | 0x0000_2000u | 0x0000_1000u);
        Assert.Equal(0u, vdu.Vdli);
    }

    [Fact]
    public void Vdu_RegisterReadbackAndLaneWrites()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.Ntsc);
        var vdu = new M2Vdu(scheduler, timing);
        var registers = new (uint Offset, uint Value)[]
        {
            (0x08, 0x0360_0000),
            (0x0C, 0x0020_0000),
            (0x10, 0x4001_2340),
            (0x14, 0x4001_6780),
            (0x1C, 0xFFE3_FF8C),
            (0x20, 0x1460_0000),
            (0x24, 0x4000_0000),
            (0x28, 0x1122_3344),
            (0x2C, 0x5566_7788),
            (0x30, 0x9ABC_DEF0),
            (0x34, 0x0000_0002),
        };
        foreach ((uint offset, uint value) in registers)
        {
            vdu.WriteUInt32(offset, value);
            Assert.Equal(value, vdu.ReadUInt32(offset));
        }

        Assert.Equal(0x1122, vdu.ReadUInt16(0x28));
        Assert.Equal(0x3344, vdu.ReadUInt16(0x2A));
        Assert.Equal(0x11, vdu.ReadByte(0x28));
        Assert.Equal(0x44, vdu.ReadByte(0x2B));

        vdu.WriteUInt16(0x2C, 0xAABB);
        vdu.WriteUInt16(0x2E, 0xCCDD);
        vdu.WriteByte(0x2D, 0xEE);
        Assert.Equal(0xAAEE_CCDDu, vdu.ReadUInt32(0x2C));
        Assert.Equal(0xEE, vdu.ReadByte(0x2D));

        vdu.ParseDisplayControlWord(0x8000_0000u | 0x0002_0000u);
        Assert.Equal(0x0200_0000u, vdu.ReadUInt32(0x08));
        vdu.ParseDisplayControlWord(0x9000_0000u | 0x0000_8000u);
        Assert.Equal(0x0100_0000u, vdu.ReadUInt32(0x0C));
        vdu.ParseAvWord(0xA000_0000u | (0x123u << 18) | 0x0002_0000u | (0x155u << 6) | 0x20u | 0x10u | 0x04u | 0x02u);
        Assert.Equal((0x123u << 21) | (0x155u << 7) | 0x08u, vdu.ReadUInt32(0x1C));
        vdu.ParseListControlWord(0xC000_0000u | 0x0080_0000u | 0x0000_2000u | 0x0000_1000u);
        Assert.Equal(0x0400_0000u, vdu.ReadUInt32(0x20));
    }

    [Fact]
    public void Vdu_Renders16BppDisplayListWithPixelDoubling()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.Ntsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        const uint listAddress = 0x4000_0100;
        const uint frameBufferAddress = 0x4001_0000;
        const uint dmaControl = 0x0120_1000u; // mod=1 (32-byte stride), enable, 8 words, all lines
        uint dcWord = 0x8000_0000u | 0x0002_0000u | 0x0000_8000u | 0x0000_0800u | 0x0000_0200u;
        uint avWord = 0xA000_0000u | (126u << 18) | 0x0002_0000u | (16u << 6) | 0x20u | 0x10u | 0x04u;
        uint lcWord = 0xC000_3000u;
        WriteDisplayList(ram, listAddress, dmaControl, frameBufferAddress, frameBufferAddress, 0, dcWord, avWord, lcWord, 0xE100_0000u);
        vdu.WriteUInt32(0x10, listAddress);

        ushort[] sourcePixels =
        [
            0x7FFF, 0x03FF, 0x7C00, 0x03E0, 0x001F, 0x7FE0, 0x0010, 0x7C1F,
            0x03E0, 0x001F, 0x7FFF, 0x7FE0, 0x7C00, 0x03FF, 0x0010, 0x03FF,
        ];
        uint rowOffset = (frameBufferAddress - M2Constants.MainRamBaseAddress) + (20u * 32u);
        for (int i = 0; i < sourcePixels.Length; i++)
        {
            ram.WriteUInt16(rowOffset + ((uint)i * 2), sourcePixels[i]);
        }

        M2RawFrame frame = vdu.RenderFrame(7);

        Assert.Equal(768, frame.Width);
        Assert.Equal(262, frame.Height);
        Assert.Equal(3072, frame.Stride);
        Assert.Equal(M2PixelFormat.Bgra8888, frame.PixelFormat);
        Assert.Equal(7, frame.Sequence);
        Assert.Equal(new M2FrameCrop(126, 20, 640, 240), frame.Crop!.Value);
        Assert.Equal(0x0360_0000u, vdu.Vdc0);
        Assert.Equal(0u, vdu.Vdli);
        Assert.Equal((126u << 21) | (16u << 7) | 0x08u, vdu.Avdi);

        Assert.Equal(0xFFFF_FFFFu, ReadPixel(frame, 126, 20));
        Assert.Equal(0xFFFF_FFFFu, ReadPixel(frame, 127, 20));
        Assert.Equal(0xFF00_FFFFu, ReadPixel(frame, 128, 20));
        Assert.Equal(0xFF00_FFFFu, ReadPixel(frame, 129, 20));
        Assert.Equal(0xFFFF_0000u, ReadPixel(frame, 130, 20));
        Assert.Equal(0xFF00_FF00u, ReadPixel(frame, 132, 20));
        Assert.Equal(0xFF00_00FFu, ReadPixel(frame, 134, 20));
        Assert.Equal(0xFFFF_FF00u, ReadPixel(frame, 136, 20));
        Assert.Equal(0xFF00_FFFFu, ReadPixel(frame, 156, 20));
        Assert.Equal(0xFF00_FFFFu, ReadPixel(frame, 157, 20));
        Assert.Equal(0xFF00_0000u, ReadPixel(frame, 158, 20));
        Assert.Equal(0xFF00_0000u, ReadPixel(frame, 125, 20));
    }

    [Fact]
    public void Vdu_Renders32BppDisplayListOnHighResolutionRaster()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.ArcRes);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        const uint listAddress = 0x4000_0080;
        const uint frameBufferAddress = 0x4010_0000;
        const uint dmaControl = 0x0120_1000u;
        uint avWord = 0xA000_0000u | (104u << 18) | 0x0002_0000u | (4u << 6) | 0x20u;
        uint lcWord = 0xC080_1000u;
        uint dcWord = 0x9000_0000u | 0x0002_0000u;
        WriteDisplayList(ram, listAddress, dmaControl, frameBufferAddress, frameBufferAddress, 0, avWord, lcWord, dcWord, 0xE100_0000u);
        vdu.WriteUInt32(0x10, listAddress);

        uint rowOffset = (frameBufferAddress - M2Constants.MainRamBaseAddress) + (26u * 32u);
        ram.WriteUInt32(rowOffset, 0x8011_2233u);
        ram.WriteUInt32(rowOffset + 4, 0xFFAA_BBCCu);
        ram.WriteUInt32(rowOffset + 8, 0x0000_0000u);
        ram.WriteUInt32(rowOffset + 12, 0x7FFF_FFFFu);

        M2RawFrame frame = vdu.RenderFrame(3);

        Assert.Equal(684, frame.Width);
        Assert.Equal(416, frame.Height);
        Assert.Equal(2736, frame.Stride);
        Assert.Equal(3, frame.Sequence);
        Assert.Equal(new M2FrameCrop(104, 26, 512, 384), frame.Crop!.Value);
        Assert.Equal(0u, vdu.Vdc0);
        Assert.Equal(0x0200_0000u, vdu.Vdc1);
        Assert.Equal(0x0400_0000u, vdu.Vdli);
        Assert.Equal((104u << 21) | (4u << 7), vdu.Avdi);

        Assert.Equal(0x8011_2233u, ReadPixel(frame, 104, 26));
        Assert.Equal(0xFFAA_BBCCu, ReadPixel(frame, 105, 26));
        Assert.Equal(0x0000_0000u, ReadPixel(frame, 106, 26));
        Assert.Equal(0x7FFF_FFFFu, ReadPixel(frame, 107, 26));
        Assert.Equal(0xFF00_0000u, ReadPixel(frame, 103, 26));
        Assert.Equal(0xFF00_0000u, ReadPixel(frame, 108, 26));
    }

    [Fact]
    public void Vdu_RendersTotalViceDoubleHeightRasterShape()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.Ntsc2);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        const uint listAddress = 0x4000_0080;
        const uint frameBufferAddress = 0x4010_0000;
        const uint dmaControl = 0x0120_1000u;
        uint avWord = 0xA000_0000u | 0x0002_0000u | (1u << 6) | 0x20u;
        WriteDisplayList(ram, listAddress, dmaControl, frameBufferAddress, frameBufferAddress, 0, avWord, 0xE100_0000u, 0xE100_0000u, 0xE100_0000u);
        vdu.WriteUInt32(0x10, listAddress);

        uint firstRow = frameBufferAddress - M2Constants.MainRamBaseAddress;
        ram.WriteUInt16(firstRow + (20u * 32u), 0x7FFF);
        ram.WriteUInt16(firstRow + (259u * 32u), 0x001F);
        ram.WriteUInt16(firstRow + (260u * 32u), 0x7FFF);

        M2RawFrame frame = vdu.RenderFrame(5);

        Assert.Equal(768, frame.Width);
        Assert.Equal(524, frame.Height);
        Assert.Equal(3072, frame.Stride);
        Assert.Equal(5, frame.Sequence);
        Assert.Equal(new M2FrameCrop(126, 20, 640, 240), frame.Crop!.Value);
        Assert.Equal(0xFFFF_FFFFu, ReadPixel(frame, 0, 20));
        Assert.Equal(0xFF00_0000u, ReadPixel(frame, 1, 20));
        Assert.Equal(0xFF00_00FFu, ReadPixel(frame, 0, 259));
        Assert.Equal(0xFF00_0000u, ReadPixel(frame, 0, 260));
    }

    [Fact]
    public void Vdu_HomeInterlaceAlternatesFieldsAndCombines480Frame()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        Assert.Equal(2, timing.FieldsPerFrame);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        const uint frameBuffer = 0x4010_0000;
        const uint field0Vdl = 0x4000_0100;
        const uint field1Vdl = 0x4000_0140;
        const uint rowBytes = 640u * 2u;
        uint frameOffset = frameBuffer - M2Constants.MainRamBaseAddress;
        for (uint y = 0; y < 480; y++)
        {
            ushort color = (y & 1) == 0 ? (ushort)0x001F : (ushort)0x7C00;
            uint rowOffset = frameOffset + (y * rowBytes);
            for (uint x = 0; x < 640; x++)
            {
                ram.WriteUInt16(rowOffset + (x * 2), color);
            }
        }

        uint avWord = 0xA000_0000u | (112u << 18) | 0x0002_0000u | (640u << 6) | 0x20u;
        const uint lcWord = 0xC000_1000u;
        WriteHomeFieldVdl(ram, field0Vdl, frameBuffer + rowBytes, 0x50u, avWord, lcWord, 0x8000_0000u, 0x9000_0000u);
        WriteHomeFieldVdl(ram, field1Vdl, frameBuffer, 0x50u, avWord, lcWord, 0x8000_0000u, 0x9000_0000u);
        vdu.WriteUInt32(0x10, field0Vdl);
        vdu.WriteUInt32(0x14, field1Vdl);

        Assert.Equal(0u, vdu.ReadVloc() & 0x0000_4000u);
        M2RawFrame oddField = vdu.RenderFrame(0);
        Assert.Equal(0xFFFF_0000u, ReadPixel(oddField, 112, 18));
        Assert.Equal(0xFFFF_0000u, ReadPixel(oddField, 751, 257));
        Assert.Equal(0xFF00_0000u, ReadPixel(oddField, 111, 18));

        scheduler.AdvanceTo(timing.FrameStartTick(1));
        Assert.NotEqual(0u, vdu.ReadVloc() & 0x0000_4000u);
        M2RawFrame evenField = vdu.RenderFrame(1);
        Assert.Equal(0xFF00_00FFu, ReadPixel(evenField, 112, 18));
        Assert.Equal(0xFF00_00FFu, ReadPixel(evenField, 751, 257));

        scheduler.AdvanceTo(timing.FrameStartTick(2));
        Assert.Equal(0u, vdu.ReadVloc() & 0x0000_4000u);

        M2RawFrame interlaced = vdu.RenderInterlacedFrame(9);
        Assert.Equal(768, interlaced.Width);
        Assert.Equal(524, interlaced.Height);
        Assert.Equal(3072, interlaced.Stride);
        Assert.Equal(9, interlaced.Sequence);
        Assert.Equal(new M2FrameCrop(112, 36, 640, 480), interlaced.Crop!.Value);
        for (int row = 0; row < 480; row++)
        {
            uint expected = (row & 1) == 0 ? 0xFF00_00FFu : 0xFFFF_0000u;
            Assert.Equal(expected, ReadPixel(interlaced, 112, 36 + row));
            Assert.Equal(expected, ReadPixel(interlaced, 751, 36 + row));
        }

        Assert.Equal(0xFF00_0000u, ReadPixel(interlaced, 112, 35));
        Assert.Equal(0xFF00_0000u, ReadPixel(interlaced, 112, 516));

        var ntsc = new M2Vdu(new M2Scheduler(), M2ScreenTiming.Create(M2RasterPreset.Ntsc), ram);
        Assert.Throws<InvalidOperationException>(() => ntsc.RenderInterlacedFrame(0));
    }

    [Fact]
    public void Vdu_HomeInterlaceTreatsVerticalDoubleAsInterpolationFlag()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        const uint frameBuffer = 0x4010_0000;
        const uint listAddress = 0x4000_0100;
        const uint rowBytes = 640u * 2u;
        uint frameOffset = frameBuffer - M2Constants.MainRamBaseAddress;
        for (uint y = 0; y < 240; y++)
        {
            uint rowOffset = frameOffset + (y * rowBytes);
            for (uint x = 0; x < 640; x++)
            {
                ram.WriteUInt16(rowOffset + (x * 2), 0x001F);
            }
        }

        uint avWord = 0xA000_0000u | (112u << 18) | 0x0002_0000u | (640u << 6) | 0x20u | 0x08u | 0x02u;
        WriteHomeFieldVdl(ram, listAddress, frameBuffer, 0x28u, avWord, 0xC000_1000u, 0x8000_8000u, 0x9000_8000u);
        vdu.WriteUInt32(0x14, listAddress);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        M2RawFrame frame = vdu.RenderFrame(0);
        Assert.Equal(0xFF00_00FFu, ReadPixel(frame, 112, 18));
        Assert.Equal(0xFF00_00FFu, ReadPixel(frame, 751, 257));
        Assert.NotEqual(0u, vdu.Vdc0 & 0x0100_0000u);
        Assert.NotEqual(0u, vdu.Avdi & 0x0000_0004u);

        var ntscRam = new M2Memory(4 * 1024 * 1024);
        var ntsc = new M2Vdu(new M2Scheduler(), M2ScreenTiming.Create(M2RasterPreset.Ntsc), ntscRam);
        const uint ntscBuffer = 0x4010_0000;
        const uint ntscList = 0x4000_0100;
        uint ntscOffset = ntscBuffer - M2Constants.MainRamBaseAddress;
        for (uint x = 0; x < 4; x++)
        {
            ntscRam.WriteUInt16(ntscOffset + (x * 2), 0x7C00);
            ntscRam.WriteUInt16(ntscOffset + rowBytes + (x * 2), 0x001F);
        }

        uint ntscAvWord = 0xA000_0000u | (126u << 18) | 0x0002_0000u | (2u << 6) | 0x20u | 0x08u | 0x02u;
        const uint ntscBlock = ntscList + 0x30;
        WriteDisplayList(
            ntscRam,
            ntscList,
            0x2821_1002u,
            ntscBuffer,
            ntscBuffer,
            ntscBlock,
            0x8000_0000u,
            0x9000_0000u,
            ntscAvWord,
            0xC000_1000u);
        WriteDisplayList(ntscRam, ntscBlock, 0x0000_0800u, ntscBuffer, ntscBuffer, 0);
        ntsc.WriteUInt32(0x10, ntscList);

        M2RawFrame ntscFrame = ntsc.RenderFrame(0);
        Assert.Equal(0xFFFF_0000u, ReadPixel(ntscFrame, 126, 0));
        Assert.Equal(0xFFFF_0000u, ReadPixel(ntscFrame, 126, 1));
        Assert.Equal(0xFF00_00FFu, ReadPixel(ntscFrame, 126, 2));
        Assert.Equal(0xFF00_00FFu, ReadPixel(ntscFrame, 126, 3));
    }

    [Fact]
    public void Vdu_HomeInterlacedFrameSinkPublishesFieldPairs()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        var sink = new RecordingFrameSink();
        vdu.FrameSink = sink;

        scheduler.AdvanceTo(timing.FrameStartTick(1));
        Assert.Empty(sink.Frames);
        scheduler.AdvanceTo(timing.FrameStartTick(2));
        Assert.Single(sink.Frames);
        M2RawFrame first = sink.Frames[0];
        Assert.Equal(0, first.Sequence);
        Assert.Equal(768, first.Width);
        Assert.Equal(524, first.Height);
        Assert.Equal(new M2FrameCrop(112, 36, 640, 480), first.Crop!.Value);
        AssertFrameIsOpaqueBlack(first);

        scheduler.AdvanceTo(timing.FrameStartTick(3));
        Assert.Single(sink.Frames);
        scheduler.AdvanceTo(timing.FrameStartTick(4));
        Assert.Equal(2, sink.Frames.Count);
        Assert.Equal(1, sink.Frames[1].Sequence);
        Assert.Equal(2, vdu.FrameSequence);

        var writer = new StateWriter();
        vdu.Save(writer);
        var restored = new M2Vdu(new M2Scheduler(), timing, ram);
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(2, restored.FrameSequence);
    }

    [Fact]
    public void Vdu_RendersOpaqueBlackWhenDisabledOrFramebufferIsZero()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.Ntsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        vdu.WriteUInt32(0x34, 1); // VRST_VIDRESET
        vdu.WriteUInt32(0x10, 0x4001_0000u);

        M2RawFrame resetFrame = vdu.RenderFrame(1);
        AssertFrameIsOpaqueBlack(resetFrame);
        Assert.Equal(0u, vdu.Avdi);
        Assert.Equal(0u, vdu.Vdli);

        vdu.WriteUInt32(0x34, 0);
        vdu.WriteUInt32(0x10, 0);
        M2RawFrame emptyFrame = vdu.RenderFrame(2);
        AssertFrameIsOpaqueBlack(emptyFrame);
        Assert.Equal(2, emptyFrame.Sequence);
    }

    [Fact]
    public void Vdu_FrameTimerPresentsFramesAndRoundTripsSequence()
    {
        var scheduler = new M2Scheduler();
        var timing = M2ScreenTiming.Create(M2RasterPreset.Ntsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var vdu = new M2Vdu(scheduler, timing, ram);
        var sink = new RecordingFrameSink();
        vdu.FrameSink = sink;

        scheduler.AdvanceTo(timing.FrameStartTick(3));

        Assert.Equal(3, sink.Frames.Count);
        Assert.Equal(3, vdu.FrameSequence);
        for (int i = 0; i < 3; i++)
        {
            M2RawFrame frame = sink.Frames[i];
            Assert.Equal(i, frame.Sequence);
            Assert.Equal(768, frame.Width);
            Assert.Equal(262, frame.Height);
            Assert.Equal(new M2FrameCrop(126, 20, 640, 240), frame.Crop!.Value);
            AssertFrameIsOpaqueBlack(frame);
        }

        scheduler.AdvanceTo(timing.FrameStartTick(4));
        Assert.Equal(4, sink.Frames.Count);
        Assert.Equal(3, sink.Frames[3].Sequence);

        var writer = new StateWriter();
        vdu.Save(writer);
        var restored = new M2Vdu(new M2Scheduler(), timing, ram);
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(4, restored.FrameSequence);

        vdu.FrameSink = null;
        scheduler.AdvanceTo(timing.FrameStartTick(10));
        Assert.Equal(4, sink.Frames.Count);

        vdu.FrameSink = sink;
        scheduler.AdvanceTo(timing.FrameStartTick(11));
        Assert.Equal(5, sink.Frames.Count);
        Assert.Equal(4, sink.Frames[4].Sequence);
        Assert.Equal(5, vdu.FrameSequence);
    }

    [Fact]
    public void M48T58_ClockRollsOverBcdRegisters()
    {
        var scheduler = new M2Scheduler();
        var timekeeper = new M2M48T58(scheduler, new byte[0x2000]);
        timekeeper.WriteByteAt(0x1FF8, 0x80);
        timekeeper.WriteByteAt(0x1FF9, 0x59);
        timekeeper.WriteByteAt(0x1FFA, 0x59);
        timekeeper.WriteByteAt(0x1FFB, 0x23);
        timekeeper.WriteByteAt(0x1FFC, 0x07);
        timekeeper.WriteByteAt(0x1FFD, 0x28);
        timekeeper.WriteByteAt(0x1FFE, 0x02);
        timekeeper.WriteByteAt(0x1FFF, 0x23);
        timekeeper.WriteByteAt(0x1FF8, 0x00);
        scheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FF9));
        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FFA));
        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FFB));
        Assert.Equal(0x01, timekeeper.ReadByteAt(0x1FFC));
        Assert.Equal(0x01, timekeeper.ReadByteAt(0x1FFD));
        Assert.Equal(0x03, timekeeper.ReadByteAt(0x1FFE));
        Assert.Equal(0x23, timekeeper.ReadByteAt(0x1FFF));
    }

    [Fact]
    public void M48T58_UsesMameBusLaneMaskAndDeterministicClock()
    {
        var scheduler = new M2Scheduler();
        var timekeeper = new M2M48T58(scheduler, new byte[0x2000]);

        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FF8));
        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FF9));
        Assert.Equal(0x07, timekeeper.ReadByteAt(0x1FFC));
        Assert.Equal(0x01, timekeeper.ReadByteAt(0x1FFD));
        Assert.Equal(0x01, timekeeper.ReadByteAt(0x1FFE));
        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FFF));
        scheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal(0x01, timekeeper.ReadByteAt(0x1FF9));

        timekeeper.WriteUInt16(0x0000, 0x4700);
        timekeeper.WriteUInt16(0x0002, 0x4E00);
        timekeeper.WriteByte(0x0001, 0xAA);
        Assert.Equal(0x47, timekeeper.ReadByte(0x0000));
        Assert.Equal(0x00, timekeeper.ReadByte(0x0001));
        Assert.Equal(0x4E, timekeeper.ReadByte(0x0002));
        Assert.Equal(0x4700, timekeeper.ReadUInt16(0x0000));

        timekeeper.WriteUInt16(0x3FF2, 0x4100);
        Assert.Equal(0x41, timekeeper.ReadByte(0x3FF2));
        Assert.Equal(0x41, timekeeper.ReadByteAt(0x1FF9));
        Assert.Equal(0x00, timekeeper.ReadByteAt(0x1FFA));
    }

    [Fact]
    public void DiscAdapter_ReportsTracksAndReadsUserData()
    {
        using var source = new FakeDisc();
        var disc = new M2Disc(source);
        Assert.True(disc.Exists);
        Assert.Equal(2, disc.LastTrack);
        Assert.Equal(4u, disc.TotalSectors);
        Assert.Equal(0u, disc.GetTrack(0));
        Assert.Equal(1u, disc.GetTrack(3));
        Assert.Equal(M2TrackType.Mode1, disc.GetTrackType(0));
        Assert.Equal(M2TrackType.Audio, disc.GetTrackType(1));
        Assert.False(disc.IsAudio(0));
        Assert.True(disc.IsAudio(3));
        Assert.Equal(0x14u, disc.GetAdrControl(0));
        Assert.Equal(0x10u, disc.GetAdrControl(1));
        var destination = new byte[2048];
        Assert.True(disc.ReadUserData(1, destination));
        Assert.Equal(FakeDisc.DataByte(1, 0), destination[0]);
        Assert.False(disc.ReadUserData(3, destination));
        Assert.False(disc.ReadUserData(4, destination));
        var raw = new byte[2352];
        Assert.True(disc.ReadRawSector(3, raw));
        Assert.Equal(2352, source.LastTrackSectorBytes);

        var scheduler = new M2Scheduler();
        var cr589 = new M2Cr589(scheduler, source);
        Assert.True(cr589.MediaPresent);
        Assert.Equal(2, cr589.TrackCount);
        Assert.Equal(0x80, cr589.Status & 0x80);
        scheduler.Advance(M2Timing.FromMilliseconds(10));
        Assert.Equal(0, cr589.Status & 0x80);
        var empty = new M2Cr589(new M2Scheduler(), disc: null);
        Assert.False(empty.MediaPresent);
        Assert.Equal(0, empty.TrackCount);
    }

    [Fact]
    public void Cr589_CddaPlaybackStreamsLittleEndianStereoAcrossSectors()
    {
        using var source = new FakeDisc();
        var cr589 = new M2Cr589(new M2Scheduler(), source);
        cr589.StartAudio(2, 2);
        Assert.True(cr589.AudioActive);
        Assert.Equal(2u, cr589.AudioLba);

        cr589.ReadCddaFrame(out short left, out short right);
        Assert.Equal(unchecked((short)0x1E1D), left);
        Assert.Equal(unchecked((short)0x201F), right);
        Assert.Equal(AudioSample(2, 0), left);
        Assert.Equal(AudioSample(2, 2), right);

        for (int i = 0; i < 587; i++)
        {
            cr589.ReadCddaFrame(out _, out _);
        }

        Assert.True(cr589.AudioActive);
        Assert.Equal(3u, cr589.AudioLba);
        cr589.ReadCddaFrame(out left, out right);
        Assert.Equal(AudioSample(3, 0), left);
        Assert.Equal(AudioSample(3, 2), right);

        for (int i = 0; i < 587; i++)
        {
            cr589.ReadCddaFrame(out _, out _);
        }

        Assert.False(cr589.AudioActive);
        cr589.ReadCddaFrame(out left, out right);
        Assert.Equal(0, left);
        Assert.Equal(0, right);
    }

    [Fact]
    public void Cr589_ReadTocFullFormatReportsLeadInLeadOutAndTrackRecords()
    {
        using var source = new FakeDisc();
        var scheduler = new M2Scheduler();
        var cr589 = new M2Cr589(scheduler, source);
        scheduler.Advance(M2Timing.FromMilliseconds(10));

        SendAtapiPacket(cr589, [0x43, 0x00, 0x02, 0, 0, 0, 0, 0x00, 0x3C, 0, 0, 0]);
        Assert.Equal(1, cr589.TransferLength);

        var dataScheduler = new M2Scheduler();
        var dataCr589 = new M2Cr589(dataScheduler, source);
        dataScheduler.Advance(M2Timing.FromMilliseconds(10));
        SendAtapiPacket(dataCr589, [0x43, 0x00, 0x02, 0, 0, 0, 0, 0x00, 0x38, 0, 0, 0]);
        byte[] toc = ReadAtapiData(dataCr589, 56);
        byte[] expected =
        [
            0x00, 0x39, 0x01, 0x01,
            0x01, 0x14, 0x00, 0xA0, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00,
            0x01, 0x10, 0x00, 0xA1, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00,
            0x01, 0x10, 0x00, 0xA2, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x04,
            0x01, 0x14, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00,
            0x01, 0x10, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00,
        ];
        Assert.Equal(expected, toc);
    }

    [Fact]
    public void Cr589_ModeSelectAudioPageSetsChannelGainsAndState()
    {
        using var source = new FakeDisc();
        var scheduler = new M2Scheduler();
        var cr589 = new M2Cr589(scheduler, source);
        scheduler.Advance(M2Timing.FromMilliseconds(10));
        Assert.Equal(1.0f, cr589.AudioGainLeft);
        Assert.Equal(1.0f, cr589.AudioGainRight);

        SendAtapiPacket(cr589, [0x55, 0x10, 0, 0, 0, 0, 0, 0, 0x18, 0, 0, 0]);
        SendAtapiDataOut(cr589, AudioModeSelectPage(0x80, 0x40));
        Assert.Equal(0x80 / 255.0f, cr589.AudioGainLeft);
        Assert.Equal(0x40 / 255.0f, cr589.AudioGainRight);

        var writer = new StateWriter();
        cr589.Save(writer);
        var restored = new M2Cr589(new M2Scheduler(), source);
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(cr589.AudioGainLeft, restored.AudioGainLeft);
        Assert.Equal(cr589.AudioGainRight, restored.AudioGainRight);
    }

    [Fact]
    public void Machine_AudioSinkMixesCr589CddaAtHalfGain()
    {
        using var source = new FakeDisc();
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), new byte[0x200], default, default, source);
        var sink = new RecordingAudioSink();
        machine.AudioSink = sink;
        machine.Cr589.StartAudio(3, 1);
        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(60));

        Assert.True(sink.Samples.Count >= 2);
        Assert.Equal((int)(AudioSample(3, 0) * 0.5f), sink.Samples[0]);
        Assert.Equal((int)(AudioSample(3, 2) * 0.5f), sink.Samples[1]);
    }

    [Fact]
    public void MemCtl_GpioOutputModesAndInputSampling()
    {
        var memCtl = new M2MemCtl(4, 4);
        Assert.False(memCtl.TryGetGpioOutput(0, out bool level));
        Assert.False(level);
        memCtl.WriteUInt32(4, 0x7000);
        Assert.True(memCtl.TryGetGpioOutput(0, out level));
        Assert.True(level);
        memCtl.WriteUInt32(4, 0x6000);
        Assert.True(memCtl.TryGetGpioOutput(0, out level));
        Assert.False(level);
        Assert.Throws<ArgumentOutOfRangeException>(() => memCtl.TryGetGpioOutput(4, out _));

        memCtl.GpioInputHandler = line => line == 0;
        memCtl.WriteUInt32(4, 0x4000);
        Assert.Equal(0x5000u, memCtl.ReadUInt32(4));
        Assert.False(memCtl.TryGetGpioOutput(0, out _));
    }

    [Fact]
    public void Machine_AudioSinkHonorsBdaGpioMute()
    {
        using var source = new FakeDisc();
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), new byte[0x200], default, default, source);
        var sink = new RecordingAudioSink();
        machine.AudioSink = sink;
        machine.MemCtl.WriteUInt32(4, 0x6000);
        Assert.True(machine.IsAudioMuted);
        machine.Cr589.StartAudio(3, 1);
        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(100));
        Assert.NotEmpty(sink.Samples);
        for (int i = 0; i < sink.Samples.Count; i++)
        {
            Assert.Equal(0, sink.Samples[i]);
        }

        int beforeUnmute = sink.Samples.Count;
        machine.MemCtl.WriteUInt32(4, 0x7000);
        Assert.False(machine.IsAudioMuted);
        machine.Cr589.StartAudio(3, 1);
        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(200));
        Assert.True(sink.Samples.Count > beforeUnmute);
        bool anyUnmuted = false;
        for (int i = beforeUnmute; i < sink.Samples.Count; i++)
        {
            anyUnmuted |= sink.Samples[i] != 0;
        }

        Assert.True(anyUnmuted);
    }

    [Fact]
    public void Machine_AudioSinkAppliesCr589ModeSelectVolume()
    {
        using var source = new FakeDisc();
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), new byte[0x200], default, default, source);
        var sink = new RecordingAudioSink();
        machine.AudioSink = sink;
        machine.Scheduler.Advance(M2Timing.FromMilliseconds(10));
        SendAtapiPacket(machine.Cr589, [0x55, 0x10, 0, 0, 0, 0, 0, 0, 0x18, 0, 0, 0]);
        SendAtapiDataOut(machine.Cr589, AudioModeSelectPage(0xCC, 0x66));
        machine.Cr589.StartAudio(3, 1);
        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(60));

        Assert.True(sink.Samples.Count >= 2);
        Assert.Equal((int)(AudioSample(3, 0) * (0xCC / 255.0f * 0.5f)), sink.Samples[0]);
        Assert.Equal((int)(AudioSample(3, 2) * (0x66 / 255.0f * 0.5f)), sink.Samples[1]);
    }

    private static byte[] ReadAtapiData(M2Cr589 cr589, int length)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < length; i += 2)
        {
            ushort word = cr589.ReadUInt16(0);
            data[i] = (byte)(word >> 8);
            if (i + 1 < length)
            {
                data[i + 1] = (byte)word;
            }
        }

        return data;
    }

    private static byte[] AudioModeSelectPage(byte leftVolume, byte rightVolume)
    {
        return
        [
            0x00, 0x16, 0, 0, 0, 0, 0, 0,
            0x8E, 0x0E, 0x04, 0, 0, 0, 0, 0,
            0x03, leftVolume, 0x03, rightVolume,
            0x04, 0xFF, 0x08, 0xFF,
        ];
    }

    private static void SendAtapiPacket(M2Cr589 cr589, byte[] command)
    {
        cr589.WriteByte(14, 0xA0);
        SendAtapiDataOut(cr589, command);
    }

    private static void SendAtapiDataOut(M2Cr589 cr589, byte[] data)
    {
        for (int i = 0; i < data.Length; i += 2)
        {
            cr589.WriteUInt16(0, (ushort)((data[i] << 8) | data[i + 1]));
        }
    }

    private static short AudioSample(int lba, int byteOffset)
    {
        byte low = unchecked((byte)((lba * 13) + byteOffset + 3));
        byte high = unchecked((byte)((lba * 13) + byteOffset + 4));
        return unchecked((short)(low | (high << 8)));
    }

    [Fact]
    public void Machine_DacTimerRunsAtRational44100HzCadenceAndRoundTrips()
    {
        var config = M2BoardConfig.CreatePolystar();
        var machine = new M2Machine(config, new byte[0x200]);
        var sink = new TimedAudioSink(machine);
        machine.AudioSink = sink;
        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(60));

        Assert.NotEmpty(sink.Times);
        ulong first = sink.Times[0];
        int before = sink.Times.Count;
        machine.AudioSink = null;

        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        var restoredSink = new TimedAudioSink(restored);
        restored.AudioSink = restoredSink;
        restored.Scheduler.AdvanceTo(first + M2Timing.TicksPerSecond);

        Assert.Equal((44_101 - before), restoredSink.Times.Count);
        Assert.Equal(first + M2Timing.TicksPerSecond, restoredSink.Times[^1]);
    }

    [Fact]
    public void Machine_AudioSinkReceivesDspSamplesFromDacTimer()
    {
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), new byte[0x200]);
        var sink = new RecordingAudioSink();
        machine.AudioSink = sink;
        machine.BusCpu1.WriteUInt32(0x60000 + (0x6E0 * 4), 0x1234);
        machine.BusCpu1.WriteUInt32(0x60000 + (0x6E1 * 4), 0x5678);
        machine.BusCpu1.WriteUInt32(0x60000 + (0x7D7 * 4), 1);
        machine.Scheduler.AdvanceTo(M2Timing.TicksPerSecond / 10);

        int[] expected =
        [
            0, 0, -113, -541, 729, 3463, 2563, 12177, 1650, 7840, -146, -695,
        ];
        Assert.True(sink.Samples.Count >= expected.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], sink.Samples[i]);
        }

        Assert.Equal(0, sink.Samples.Count % 2);
    }

    [Fact]
    public void Machine_StateRoundTripsCpuRamInputAndDevices()
    {
        byte[] bootRom = new byte[0x200];
        bootRom[0x100] = 0x60; // nop at reset vector 0xFFF00100
        byte[] eepromImage = new byte[128];
        eepromImage[0] = 0x47;
        eepromImage[1] = 0x58;
        M2BoardConfig config = M2BoardConfig.CreatePolystar();
        var original = new M2Machine(config, bootRom, eepromImage);
        original.RunCycles(100);
        original.BusCpu1.WriteUInt32(0x4000_0000 + 0x200, 0xCAFE_BABE);
        original.Input = new M2InputState
        {
            DipSwitches = 0x42,
            Service = true,
            Service2 = true,
            Service3 = true,
            CoinMask = 0x03,
            StartMask = 0x01,
            Player1 = new M2PlayerInput
            {
                StickX = -1,
                StickY = 2,
                Buttons = 0x0101,
                GunX = 12,
                GunY = 34,
                Trigger = true,
                Reload = true,
                AimUp = true,
            },
            Mouse = new M2MouseInput
            {
                Buttons = M2MouseInput.ButtonLeft | M2MouseInput.ButtonMiddle,
                DeltaX = -123,
                DeltaY = 456,
            },
        };
        original.Cpu1.Gpr[7] = 0xDEAD_BEEF;
        original.Cpu1.Pc = 0x4000_1234;
        original.Cpu1.Msr = 0x0000_D030;
        original.Scheduler.Advance(17);

        var writer = new StateWriter();
        original.SaveState(writer);
        var restored = new M2Machine(config, bootRom, new byte[128]);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(original.Scheduler.Time, restored.Scheduler.Time);
        Assert.Equal(original.Cpu1.Pc, restored.Cpu1.Pc);
        Assert.Equal(original.Cpu1.Msr, restored.Cpu1.Msr);
        Assert.Equal(0xDEAD_BEEFu, restored.Cpu1.Gpr[7]);
        Assert.Equal(0xCAFE_BABEu, restored.BusCpu1.ReadUInt32(0x4000_0200));
        Assert.Equal(0x4758, restored.Eeprom.PeekWord(0));
        Assert.Equal(0x60, restored.BusCpu1.ReadByte(0xFFF0_0100));
        Assert.Equal(0x42, restored.Input.DipSwitches);
        Assert.True(restored.Input.Service);
        Assert.True(restored.Input.Service2);
        Assert.True(restored.Input.Service3);
        Assert.Equal(0x03, restored.Input.CoinMask);
        Assert.Equal(0x01, restored.Input.StartMask);
        Assert.Equal(-1, restored.Input.Player1.StickX);
        Assert.Equal(2, restored.Input.Player1.StickY);
        Assert.Equal(0x0101, restored.Input.Player1.Buttons);
        Assert.Equal(12, restored.Input.Player1.GunX);
        Assert.Equal(34, restored.Input.Player1.GunY);
        Assert.True(restored.Input.Player1.Trigger);
        Assert.True(restored.Input.Player1.Reload);
        Assert.True(restored.Input.Player1.AimUp);
        Assert.Equal(M2MouseInput.ButtonLeft | M2MouseInput.ButtonMiddle, restored.Input.Mouse.Buttons);
        Assert.Equal(-123, restored.Input.Mouse.DeltaX);
        Assert.Equal(456, restored.Input.Mouse.DeltaY);
    }

    private static void WriteHomeFieldVdl(
        M2Memory ram,
        uint listAddress,
        uint lower,
        uint modField,
        uint avWord,
        uint lcWord,
        uint dc0Word,
        uint dc1Word)
    {
        uint topBlank = listAddress;
        uint active = listAddress + 0x10;
        uint bottom = listAddress + 0x30;
        uint dmaControl = (modField << 24) | 0x0021_90F0u;
        WriteDisplayList(ram, topBlank, 0x0000_0812u, lower, lower, active);
        WriteDisplayList(
            ram,
            active,
            dmaControl,
            lower,
            lower,
            bottom,
            dc0Word,
            dc1Word,
            avWord,
            lcWord);
        WriteDisplayList(ram, bottom, 0x0000_0800u, lower, lower, topBlank);
    }

    private static void WriteDisplayList(
        M2Memory ram,
        uint listAddress,
        uint dmaControl,
        uint lower,
        uint upper,
        uint next,
        params uint[] commands)
    {
        uint offset = listAddress - M2Constants.MainRamBaseAddress;
        ram.WriteUInt32(offset, dmaControl);
        ram.WriteUInt32(offset + 4, lower);
        ram.WriteUInt32(offset + 8, upper);
        ram.WriteUInt32(offset + 12, next);
        for (int i = 0; i < commands.Length; i++)
        {
            ram.WriteUInt32(offset + 16 + ((uint)i * 4), commands[i]);
        }
    }

    private static uint ReadPixel(M2RawFrame frame, int x, int y)
    {
        int offset = (y * frame.Stride) + (x * 4);
        return BinaryPrimitives.ReadUInt32LittleEndian(frame.Pixels.Span[offset..(offset + 4)]);
    }

    private static void AssertFrameIsOpaqueBlack(M2RawFrame frame)
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        int nonBlack = 0;
        foreach (uint pixel in pixels)
        {
            if (pixel != 0xFF00_0000u)
            {
                nonBlack++;
            }
        }

        Assert.Equal(0, nonBlack);
    }

    private sealed class RecordingFrameSink : IM2FrameSink
    {
        public List<M2RawFrame> Frames { get; } = [];

        public void Submit(M2RawFrame frame)
        {
            Frames.Add(frame);
        }
    }

    private sealed class RecordingAudioSink : IM2AudioSink
    {
        public List<short> Samples { get; } = [];

        public void Submit(ReadOnlySpan<short> samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                Samples.Add(samples[i]);
            }
        }
    }

    private sealed class TimedAudioSink : IM2AudioSink
    {
        private readonly M2Machine _machine;

        public TimedAudioSink(M2Machine machine)
        {
            _machine = machine;
        }

        public List<ulong> Times { get; } = [];

        public void Submit(ReadOnlySpan<short> samples)
        {
            Times.Add(_machine.Scheduler.Time);
        }
    }

    private static PowerPc602 CreateCpu(out M2Memory memory)
    {
        var bus = new M2Bus();
        memory = new M2Memory(0x10000);
        bus.Map(0, 0x10000, memory, "test");
        return new PowerPc602(bus)
        {
            Pc = 0,
            Msr = 0,
        };
    }

    private static void Execute(PowerPc602 cpu, M2Memory memory, uint instruction)
    {
        memory.WriteUInt32(cpu.Pc, instruction);
        cpu.Step();
    }

    private static void FillNops(M2Memory memory, uint address, int count)
    {
        for (int i = 0; i < count; i++)
        {
            memory.WriteUInt32(address + ((uint)i * 4), 0x6000_0000);
        }
    }

    private static void StartEepromTransaction(M2Eeprom93C46 eeprom, M2Scheduler scheduler)
    {
        eeprom.CsWrite(0);
        eeprom.ClkWrite(0);
        eeprom.DiWrite(0);
        eeprom.CsWrite(1);
        scheduler.Advance(1);
        eeprom.DiWrite(1);
        eeprom.ClkWrite(1);
        eeprom.ClkWrite(0);
        scheduler.Advance(1);
    }

    private static void SendEepromCommand(M2Eeprom93C46 eeprom, M2Scheduler scheduler, int command)
    {
        StartEepromTransaction(eeprom, scheduler);
        for (int bit = 7; bit >= 0; bit--)
        {
            eeprom.DiWrite((command >> bit) & 1);
            eeprom.ClkWrite(1);
            eeprom.ClkWrite(0);
            scheduler.Advance(1);
        }
    }

    private static ushort ReadEepromWord(M2Eeprom93C46 eeprom, M2Scheduler scheduler, int address)
    {
        int command = 0x80 | (address & 0x3F); // READ (10) + address
        SendEepromCommand(eeprom, scheduler, command);
        ushort value = 0;
        for (int bit = 0; bit < 16; bit++)
        {
            eeprom.ClkWrite(1);
            value = (ushort)((value << 1) | (eeprom.DoRead() & 1));
            eeprom.ClkWrite(0);
            scheduler.Advance(1);
        }

        eeprom.CsWrite(0);
        scheduler.Advance(1);
        return value;
    }

    private sealed class FakeDisc : ITrackedDiscSource
    {
        private const int DataSectors = 2;
        private const int AudioSectors = 2;
        private readonly DiscTrack[] _tracks =
        [
            new DiscTrack(1, DiscTrackKind.Data, 0, DataSectors, 2048),
            new DiscTrack(2, DiscTrackKind.Audio, DataSectors, AudioSectors, 2352),
        ];

        public IReadOnlyList<DiscTrack> Tracks => _tracks;

        public int TotalSectorCount => DataSectors + AudioSectors;

        public int SectorCount => DataSectors + AudioSectors;

        public int SectorSize => 2048;

        public int LastTrackSectorBytes { get; private set; }

        public static byte DataByte(int lba, int offset) => (byte)((lba * 31) + offset + 7);

        public void ReadSector(int lba, Span<byte> destination)
        {
            if ((uint)lba >= DataSectors)
            {
                throw new ArgumentOutOfRangeException(nameof(lba));
            }

            for (int i = 0; i < destination.Length && i < 2048; i++)
            {
                destination[i] = DataByte(lba, i);
            }
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            DiscTrack? track = null;
            foreach (DiscTrack candidate in _tracks)
            {
                if (candidate.Contains(lba))
                {
                    track = candidate;
                    break;
                }
            }

            if (track is null)
            {
                throw new ArgumentOutOfRangeException(nameof(lba));
            }

            int count = Math.Min(destination.Length, track.SectorSize);
            for (int i = 0; i < count; i++)
            {
                destination[i] = (byte)((lba * 13) + i + 3);
            }

            LastTrackSectorBytes = count;
            return count;
        }

        public void Dispose()
        {
        }
    }

    private sealed class TestSignal(bool initial)
    {
        public bool Value { get; set; } = initial;
    }
}
