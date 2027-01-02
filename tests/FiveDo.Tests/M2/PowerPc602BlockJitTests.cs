using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Cpu;

namespace FiveDo.Tests.M2;

public sealed class PowerPc602BlockJitTests
{
    private const uint RamBase = M2Constants.MainRamBaseAddress;
    private const uint ProgramAddress = RamBase + 0x1000;

    [Fact]
    public void RunCycles_MatchesStepCycle_ForIntegerMemoryAndFoldedBranchLoop()
    {
        uint[] program =
        [
            Addi(3, 0, 0),
            Addis(1, 0, 0x4000),
            Ori(1, 1, 0x2000),
            Addi(10, 0, 50_000),
            XForm(0x10A, 3, 3, 10), // loop: add r3,r3,r10
            Xori(4, 3, 0x5A5A),
            Rlwinm(5, 4, 5, 0, 31),
            XForm(0x0EB, 6, 5, 10), // mullw r6,r5,r10
            StoreWord(6, 1, 0),
            LoadWord(7, 1, 0),
            StoreHalf(6, 1, 8),
            LoadHalf(11, 1, 8),
            LoadHalfAlgebraic(12, 1, 8),
            StoreByte(6, 1, 12),
            LoadByteZero(13, 1, 12),
            AndiDot(14, 3, 0x1C),
            XForm(0x097, 6, 1, 14), // stwx r6,r1,r14
            XForm(0x017, 15, 1, 14), // lwzx r15,r1,r14
            Addi(16, 0, 4),
            MtCtr(16),
            Addi(17, 17, 1), // inner: addi r17,r17,1
            BranchConditional(16, 0, -4), // bdnz inner
            Addi(10, 10, -1),
            CompareImmediate(0x0A, 0, 10, 0),
            BranchConditional(4, 2, -80), // bne loop
            Branch(0),
        ];

        var reference = CreateFastCpu(program, out M2Memory referenceRam);
        var tested = CreateFastCpu(program, out M2Memory testedRam);
        const int cycles = 800_000;
        for (int i = 0; i < cycles; i++)
        {
            reference.StepCycle();
        }

        tested.RunCycles(cycles);

        Assert.True(tested.JitBlocksCompiled > 0);
        Assert.Equal(SaveCpu(reference), SaveCpu(tested));
        Assert.Equal(reference.InstructionsExecuted, tested.InstructionsExecuted);
        Assert.Equal(referenceRam.ReadUInt32(0x2000), testedRam.ReadUInt32(0x2000));
        Assert.Equal(referenceRam.Span.ToArray(), testedRam.Span.ToArray());
    }

    [Fact]
    public void RunCycles_MatchesStepCycle_WhenJitStorePatchingCodeInvalidatesBlock()
    {
        uint[] program = new uint[0x60 / 4];
        WriteProgramWords(
            program,
            0,
            Addi(3, 0, 0),
            Addi(4, 0, 25_000),
            Addis(2, 0, 0x4000),
            Ori(2, 2, 0x1040),
            Addis(7, 0, 0x3863),
            Ori(7, 7, 2), // patch addi r3,r3,1 -> addi r3,r3,2
            Branch(0x28));
        WriteProgramWords(
            program,
            0x40 / 4,
            Addi(3, 3, 1),
            Addi(4, 4, -1),
            CompareImmediate(0x0A, 0, 4, 0),
            BranchConditional(4, 2, -12),
            StoreWord(7, 2, 0),
            Addi(4, 0, 100),
            Branch(-24));

        var reference = CreateFastCpu(program, out M2Memory referenceRam);
        var tested = CreateFastCpu(program, out M2Memory testedRam);
        const int cycles = 10_000_000;
        for (int i = 0; i < cycles; i++)
        {
            reference.StepCycle();
        }

        tested.RunCycles(cycles);

        Assert.True(tested.JitBlocksCompiled > 0);
        Assert.Equal(SaveCpu(reference), SaveCpu(tested));
        Assert.Equal(reference.InstructionsExecuted, tested.InstructionsExecuted);
        Assert.Equal(referenceRam.Span.ToArray(), testedRam.Span.ToArray());
        Assert.Equal(Addi(3, 3, 2), testedRam.ReadUInt32(0x1040));
    }

    [Fact]
    public void RunCycles_MatchesStepCycle_WhenJitMemoryAccessRaisesDataException()
    {
        uint[] program =
        [
            Addi(4, 0, 25_000),
            Addis(5, 0, 0x4000),
            Ori(5, 5, 0x2000),
            LoadWord(3, 5, 0),
            Addi(4, 4, -1),
            CompareImmediate(0x0A, 0, 4, 0),
            BranchConditional(4, 2, -12),
            Addis(5, 0, 0x5000),
            Branch(-20),
        ];

        var reference = CreateFastCpu(program, out M2Memory referenceRam, mapExceptionVector: true);
        var tested = CreateFastCpu(program, out M2Memory testedRam, mapExceptionVector: true);
        ConfigureDataBat(reference);
        ConfigureDataBat(tested);
        const int cycles = 115_000;
        for (int i = 0; i < cycles; i++)
        {
            reference.StepCycle();
        }

        tested.RunCycles(cycles);

        Assert.True(tested.JitBlocksCompiled > 0);
        Assert.Equal(0x1100u, tested.Pc);
        Assert.Equal(SaveCpu(reference), SaveCpu(tested));
        Assert.Equal(reference.InstructionsExecuted, tested.InstructionsExecuted);
        Assert.Equal(referenceRam.Span.ToArray(), testedRam.Span.ToArray());
    }

    [Fact]
    public void RunCycles_MatchesStepCycle_AndReportsExactTime_ForDeviceJitSlowPath()
    {
        uint[] program =
        [
            Addis(5, 0, 0x0030),
            Addi(3, 0, 0),
            Addi(3, 3, 1), // loop:
            Addi(3, 3, 1),
            LoadWord(4, 5, 0),
            Branch(-12),
        ];

        const uint deviceAddress = 0x0030_0000;
        const int cycles = 200_000;
        var schedulerReference = new M2Scheduler();
        var deviceReference = new RecordingDevice(schedulerReference);
        var busReference = new M2Bus { ZeroFillUnmapped = true };
        var ramReference = new M2Memory(0x10000);
        WriteProgram(ramReference, program);
        busReference.Map(RamBase, (uint)ramReference.Size, ramReference, "program");
        busReference.Map(deviceAddress, 0x1000, deviceReference, "recorder");
        var reference = new PowerPc602(busReference, ramReference, null, null, schedulerReference)
        {
            Pc = ProgramAddress,
            Msr = 0,
        };
        for (int i = 0; i < cycles; i++)
        {
            reference.StepCycle();
            schedulerReference.AdvanceOneTick();
        }

        var schedulerTested = new M2Scheduler();
        var deviceTested = new RecordingDevice(schedulerTested);
        var busTested = new M2Bus { ZeroFillUnmapped = true };
        var ramTested = new M2Memory(0x10000);
        WriteProgram(ramTested, program);
        busTested.Map(RamBase, (uint)ramTested.Size, ramTested, "program");
        busTested.Map(deviceAddress, 0x1000, deviceTested, "recorder");
        var tested = new PowerPc602(busTested, ramTested, null, null, schedulerTested)
        {
            Pc = ProgramAddress,
            Msr = 0,
        };
        ulong remaining = cycles;
        while (remaining > 0)
        {
            uint batch = (uint)Math.Min(16UL, remaining);
            tested.RunCycles(batch);
            schedulerTested.Advance(batch);
            remaining -= batch;
        }

        Assert.True(tested.JitBlocksCompiled > 0);
        Assert.Equal(SaveCpu(reference), SaveCpu(tested));
        Assert.Equal(schedulerReference.Time, schedulerTested.Time);
        Assert.Equal(deviceReference.ReadTimes, deviceTested.ReadTimes);
        Assert.NotEmpty(deviceTested.ReadTimes);
    }

    [Fact]
    public void RunCycles_MatchesStepCycle_ForTightSelfLoopJit()
    {
        uint[] program = [Branch(0)];
        var reference = CreateFastCpu(program, out M2Memory referenceRam);
        var tested = CreateFastCpu(program, out M2Memory testedRam);
        const int cycles = 100_000;
        for (int i = 0; i < cycles; i++)
        {
            reference.StepCycle();
        }

        tested.RunCycles(cycles);

        Assert.True(tested.JitBlocksCompiled > 0);
        Assert.Equal(SaveCpu(reference), SaveCpu(tested));
        Assert.Equal(reference.InstructionsExecuted, tested.InstructionsExecuted);
        Assert.Equal(referenceRam.Span.ToArray(), testedRam.Span.ToArray());
    }

    [Fact]
    public void RunCycles_RecompilesInlineMemoryWhenBusAccessObserverIsAttached()
    {
        uint[] program =
        [
            Addi(3, 0, 0),
            Addis(4, 0, 0x4000),
            Ori(4, 4, 0x2000),
            Addi(5, 0, 50_000),
            LoadWord(6, 4, 0),
            StoreWord(6, 4, 8),
            Addi(5, 5, -1),
            CompareImmediate(0x0A, 0, 5, 0),
            BranchConditional(4, 2, -16),
            Branch(0),
        ];

        var bus = new M2Bus { ZeroFillUnmapped = true };
        var ram = new M2Memory(0x10000);
        WriteProgram(ram, program);
        bus.Map(RamBase, (uint)ram.Size, ram, "program");
        var cpu = new PowerPc602(bus, ram)
        {
            Pc = ProgramAddress,
            Msr = 0,
        };

        cpu.RunCycles(1_000_000);
        Assert.True(cpu.JitBlocksCompiled > 0);
        Assert.Equal(0u, ram.ReadUInt32(0x2008));

        int observed = 0;
        bus.AccessObserver = (_, _, _) => observed++;
        ram.WriteUInt32(0x2000, 0x1234_5678);
        ram.WriteUInt32(0x2008, 0);
        cpu.Pc = ProgramAddress;
        cpu.Gpr[3] = 0;
        cpu.Gpr[4] = RamBase + 0x2000;
        cpu.Gpr[5] = 10_000;
        cpu.RunCycles(200_000);

        Assert.True(observed > 0);
        Assert.Equal(0x1234_5678u, ram.ReadUInt32(0x2008));
    }

    [Fact]
    public void SharedCodePageFlags_InvalidateUnchangedPeerBlocks()
    {
        var ram = new M2Memory(0x10000);
        ram.WriteUInt32(0x1000, Branch(0));
        ram.WriteUInt32(0x1040, Addi(3, 3, 1));
        ram.WriteUInt32(0x1044, Branch(-4));
        byte[] pageFlags = new byte[0x1000];
        var bus1 = new M2Bus { ZeroFillUnmapped = true };
        var bus2 = new M2Bus { ZeroFillUnmapped = true };
        bus1.Map(RamBase, (uint)ram.Size, ram, "program");
        bus2.Map(RamBase, (uint)ram.Size, ram, "program");
        var cpu1 = new PowerPc602(bus1, ram, null, pageFlags) { Pc = RamBase + 0x1000, Msr = 0 };
        var cpu2 = new PowerPc602(bus2, ram, null, pageFlags) { Pc = RamBase + 0x1040, Msr = 0 };
        bus1.CodeWriteObserver += cpu2.NotifyCodeWrite;
        bus2.CodeWriteObserver += cpu1.NotifyCodeWrite;

        cpu1.RunCycles(100_000);
        cpu2.RunCycles(100_000);
        Assert.True(cpu1.JitBlocksCompiled > 0);
        Assert.True(cpu2.JitBlocksCompiled > 0);

        // Invalidate only CPU1's block to exercise ref-counted shared page flags.
        bus1.WriteUInt32(RamBase + 0x1000, Branch(0));
        uint before = cpu2.Gpr[3];
        bus2.WriteUInt32(RamBase + 0x1040, Addi(3, 3, 2));
        cpu2.RunCycles(2000);
        uint delta = unchecked(cpu2.Gpr[3] - before);
        Assert.InRange(delta, 3900u, 4100u);
    }

    private static PowerPc602 CreateFastCpu(uint[] program, out M2Memory ram, bool mapExceptionVector = false)
    {
        var bus = new M2Bus { ZeroFillUnmapped = true };
        if (mapExceptionVector)
        {
            var vector = new M2Memory(0x100);
            vector.WriteUInt32(0, Branch(0));
            bus.Map(0x1100, (uint)vector.Size, vector, "vector");
        }

        ram = new M2Memory(0x10000);
        WriteProgram(ram, program);
        bus.Map(RamBase, (uint)ram.Size, ram, "program");
        return new PowerPc602(bus, ram)
        {
            Pc = ProgramAddress,
            Msr = 0,
        };
    }

    private static void ConfigureDataBat(PowerPc602 cpu)
    {
        cpu.Spr[0x218] = 0x4000_00FE; // DBAT0U: 8 MB block at 0x40000000
        cpu.Spr[0x219] = 0x4000_0002; // DBAT0L: identity, read/write protection
        cpu.Msr = 0x0000_0010; // MSR[DR]
    }

    private static void WriteProgram(M2Memory ram, uint[] program)
    {
        for (int i = 0; i < program.Length; i++)
        {
            ram.WriteUInt32(0x1000 + ((uint)i * 4), program[i]);
        }
    }

    private static void WriteProgramWords(uint[] program, int wordOffset, params uint[] words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            program[wordOffset + i] = words[i];
        }
    }

    private static byte[] SaveCpu(PowerPc602 cpu)
    {
        var writer = new StateWriter();
        cpu.Save(writer);
        return writer.WrittenSpan.ToArray();
    }

    private static uint DForm(uint opcode, int rt, int ra, int immediate)
    {
        return (opcode << 26) | ((uint)rt << 21) | ((uint)ra << 16) | unchecked((ushort)immediate);
    }

    private static uint Addi(int rd, int ra, int immediate) => DForm(0x0E, rd, ra, immediate);

    private static uint Addis(int rd, int ra, int immediate) => DForm(0x0F, rd, ra, immediate);

    private static uint Ori(int ra, int rs, int immediate) => DForm(0x18, rs, ra, immediate);

    private static uint Xori(int ra, int rs, int immediate) => DForm(0x1A, rs, ra, immediate);

    private static uint AndiDot(int ra, int rs, int immediate) => DForm(0x1C, rs, ra, immediate);

    private static uint CompareImmediate(uint opcode, int crfd, int ra, int immediate)
    {
        return (opcode << 26) | ((uint)crfd << 23) | ((uint)ra << 16) | unchecked((ushort)immediate);
    }

    private static uint LoadWord(int rd, int ra, int offset) => DForm(0x20, rd, ra, offset);

    private static uint StoreWord(int rs, int ra, int offset) => DForm(0x24, rs, ra, offset);

    private static uint StoreByte(int rs, int ra, int offset) => DForm(0x26, rs, ra, offset);

    private static uint LoadByteZero(int rd, int ra, int offset) => DForm(0x22, rd, ra, offset);

    private static uint StoreHalf(int rs, int ra, int offset) => DForm(0x2C, rs, ra, offset);

    private static uint LoadHalf(int rd, int ra, int offset) => DForm(0x28, rd, ra, offset);

    private static uint LoadHalfAlgebraic(int rd, int ra, int offset) => DForm(0x2A, rd, ra, offset);

    private static uint XForm(uint xo, int rt, int ra, int rb)
    {
        return (0x1Fu << 26) | ((uint)rt << 21) | ((uint)ra << 16) | ((uint)rb << 11)
            | ((xo << 1) & 0x7FEu);
    }

    private static uint Rlwinm(int ra, int rs, int shift, int maskBegin, int maskEnd)
    {
        return (0x15u << 26) | ((uint)rs << 21) | ((uint)ra << 16) | ((uint)shift << 11)
            | ((uint)maskBegin << 6) | ((uint)maskEnd << 1);
    }

    private static uint MtCtr(int rs)
    {
        return XForm(0x1D3, rs, 0, 0) | SprBits(0x009);
    }

    private static uint SprBits(uint spr)
    {
        uint swapped = ((spr >> 5) | (spr << 5)) & 0x3FFu;
        return swapped << 11;
    }

    private static uint BranchConditional(int bo, int bi, int offset)
    {
        return (0x10u << 26) | ((uint)bo << 21) | ((uint)bi << 16) | ((uint)offset & 0xFFFCu);
    }

    private static uint Branch(int offset)
    {
        return (0x12u << 26) | ((uint)offset & 0x03FF_FFFCu);
    }

    private sealed class RecordingDevice : IM2BusDevice
    {
        private readonly M2Scheduler _scheduler;

        public RecordingDevice(M2Scheduler scheduler)
        {
            _scheduler = scheduler;
        }

        public List<ulong> ReadTimes { get; } = [];

        public byte ReadByte(uint offset)
        {
            ReadTimes.Add(_scheduler.Time);
            return 0;
        }

        public ushort ReadUInt16(uint offset)
        {
            ReadTimes.Add(_scheduler.Time);
            return 0;
        }

        public uint ReadUInt32(uint offset)
        {
            ReadTimes.Add(_scheduler.Time);
            return 0x1234_5678;
        }

        public ulong ReadUInt64(uint offset)
        {
            ReadTimes.Add(_scheduler.Time);
            return 0;
        }

        public void WriteByte(uint offset, byte value)
        {
        }

        public void WriteUInt16(uint offset, ushort value)
        {
        }

        public void WriteUInt32(uint offset, uint value)
        {
        }

        public void WriteUInt64(uint offset, ulong value)
        {
        }
    }
}
