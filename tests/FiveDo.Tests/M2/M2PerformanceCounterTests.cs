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

    private static byte[] SaveState(M2Machine machine)
    {
        var writer = new StateWriter(18 * 1024 * 1024);
        machine.SaveState(writer);
        return writer.WrittenSpan.ToArray();
    }
}
