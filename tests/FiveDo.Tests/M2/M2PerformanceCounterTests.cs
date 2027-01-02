using System;
using System.Buffers.Binary;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Cpu;

namespace FiveDo.Tests.M2;

public sealed class M2PerformanceCounterTests
{
    [Fact]
    public void CountersAndTimings_DoNotChangeMachineState()
    {
        M2BoardConfig config = M2BoardConfig.CreatePolystar();
        byte[] bootRom = CreateSelfLoopBootRom();

        var plain = new M2Machine(config, bootRom);
        var profiled = new M2Machine(config, bootRom);
        ulong target = M2Timing.FromMilliseconds(100);

        plain.RunUntilTime(target);

        M2PerformanceCounters counters = profiled.EnablePerformanceCounters();
        M2PerformanceTimings timings = profiled.EnablePerformanceTimings();
        profiled.RunUntilTime(target);
        profiled.PerformanceTimings = null;

        Assert.Equal(SaveState(plain), SaveState(profiled));
        Assert.True(counters.MachineRunSlices > 0);
        Assert.True(counters.SchedulerAdvanceCalls > 0);
        Assert.True(counters.SchedulerTimerEvents > 0);
        Assert.True(counters.Cpu1.BlockCacheLookups > 0);
        Assert.True(counters.Cpu1.JitBlockEntries + counters.Cpu1.InterpreterBlockEntries > 0);
        Assert.True(timings.Cpu1Ms > 0);
        Assert.True(timings.Cpu2Ms > 0);
        Assert.True(timings.SchedulerMs > 0);
        Assert.True(timings.DsppMs > 0);
        Assert.True(timings.TimerMs.ContainsKey("bda-dac"));
        Assert.True(timings.AudioMs > 0);
    }

    [Fact]
    public void IdleLoopFastPath_MatchesCounterPathIncludingInterrupts()
    {
        M2BoardConfig config = M2BoardConfig.CreatePolystar();
        byte[] bootRom = CreateIdleLoopBootRom();
        var plain = new M2Machine(config, bootRom);
        var profiled = new M2Machine(config, bootRom);
        ArmIdleLoopInterrupts(plain);
        ArmIdleLoopInterrupts(profiled);
        M2PerformanceCounters counters = profiled.EnablePerformanceCounters();
        ulong target = M2Timing.FromMilliseconds(5);

        plain.RunUntilTime(target);
        profiled.RunUntilTime(target);

        Assert.Equal(SaveState(plain), SaveState(profiled));
        Assert.NotEqual(0u, plain.Cpu1.Msr & 0x0004_0000u);
        Assert.NotEqual(0u, plain.Cpu2.Msr & 0x0004_0000u);
        Assert.True(counters.Cpu1.InterruptDeliveries > 0);
        Assert.True(counters.Cpu1.JitBlockEntries + counters.Cpu1.InterpreterBlockEntries > 0);
        Assert.Equal(0L, plain.Cpu1.JitBlocksCompiled);
        Assert.True(profiled.Cpu1.JitBlocksCompiled > 0);
    }

    [Fact]
    public void CpuCounters_TrackInterpreterAndJitPaths()
    {
        var ram = new M2Memory(1 << 20);
        var bus = new M2Bus();
        bus.Map(M2Constants.MainRamBaseAddress, (uint)ram.Size, ram, "ram");
        var cpu = new PowerPc602(bus, ram)
        {
            Pc = M2Constants.MainRamBaseAddress + 0x1000,
            Msr = 0,
        };
        uint[] program =
        [
            0x3880_0001, // li r4, 1
            0x38A0_0000, // li r5, 0
            0x7CA4_2A14, // add r5, r4, r5
            0x4800_0000, // b .
        ];
        for (int i = 0; i < program.Length; i++)
        {
            ram.WriteUInt32(0x1000 + ((uint)i * 4), program[i]);
        }

        var counters = new M2PerformanceCounters();
        cpu.PerformanceCounters = counters.Cpu1;
        cpu.RunCycles(2_000_000);

        Assert.True(counters.Cpu1.BlockCacheLookups > 0);
        Assert.True(counters.Cpu1.BlockCacheHits > 0);
        Assert.True(counters.Cpu1.JitBlockEntries > 0);
        Assert.True(counters.Cpu1.InterpreterBlockEntries > 0);
        Assert.True(counters.Cpu1.BlockCompilations > 0);
        Assert.True(counters.Cpu1.JitBlocksCompiled > 0);
        Assert.True(cpu.Gpr[5] > 0);
    }

    private static byte[] CreateSelfLoopBootRom()
    {
        var bootRom = new byte[0x200];
        // 0x4800_0000: b . (spin at the reset vector offset 0x100).
        bootRom[0x100] = 0x48;
        return bootRom;
    }

    private static byte[] CreateIdleLoopBootRom()
    {
        var bootRom = new byte[0x600];
        WriteWord(0x100, 0x6063_8040); // ori r3,r3,0x8040 (EE + IP)
        WriteWord(0x104, 0x7C60_0124); // mtmsr r3
        WriteWord(0x108, 0x4800_0018); // b 0x120
        WriteWord(0x120, 0x7C00_04AC); // sync
        WriteWord(0x124, 0x7FE0_00A6); // mfmsr r31
        WriteWord(0x128, 0x67FF_0004); // oris r31,r31,4 (POW)
        WriteWord(0x12C, 0x7FE0_0124); // mtmsr r31
        WriteWord(0x130, 0x4C00_012C); // isync
        WriteWord(0x134, 0x4BFF_FFEC); // b 0x120
        WriteWord(0x500, 0x4C00_0064); // rfi
        return bootRom;

        void WriteWord(int offset, uint value)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bootRom.AsSpan(offset, sizeof(uint)), value);
        }
    }

    private static void ArmIdleLoopInterrupts(M2Machine machine)
    {
        M2Timer assertTimer = machine.Scheduler.CreateTimer("test-irq-a", _ => machine.Cpu1.SetExternalInterrupt(true));
        M2Timer clearTimer = machine.Scheduler.CreateTimer("test-irq-b", _ => machine.Cpu1.SetExternalInterrupt(false));
        assertTimer.ScheduleAt(20_000);
        clearTimer.ScheduleAt(20_050);
    }

    private static byte[] SaveState(M2Machine machine)
    {
        var writer = new StateWriter(18 * 1024 * 1024);
        machine.SaveState(writer);
        return writer.WrittenSpan.ToArray();
    }
}
