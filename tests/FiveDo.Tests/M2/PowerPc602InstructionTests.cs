using System;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Cpu;

namespace FiveDo.Tests.M2;

public sealed class PowerPc602InstructionTests
{
    [Fact]
    public void Reset_SetsResetVectorAndHid0()
    {
        var bus = new M2Bus();
        bus.Map(0, 0x1000, new M2Memory(0x1000), "test");
        var cpu = new PowerPc602(bus);

        Assert.Equal(0xFFF0_0100u, cpu.Pc);
        Assert.Equal(0x0000_0040u, cpu.Msr);
        Assert.Equal(1u, cpu.Spr[0x3F0]);
    }

    [Fact]
    public void Addic_SetsCarry()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0xFFFF_FFFF;
        Execute(cpu, memory, DForm(0x0C, 4, 3, 1));

        Assert.Equal(0u, cpu.Gpr[4]);
        Assert.NotEqual(0u, cpu.Xer & 0x2000_0000);
    }

    [Fact]
    public void AddoRecord_ReportsSignedOverflow()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0x7FFF_FFFF;
        cpu.Gpr[4] = 1;
        Execute(cpu, memory, XForm(0x10A, 5, 3, 4, oe: true, rc: true));

        Assert.Equal(0x8000_0000u, cpu.Gpr[5]);
        Assert.NotEqual(0u, cpu.Xer & 0x4000_0000);
        Assert.NotEqual(0u, cpu.Xer & 0x8000_0000);
        Assert.Equal(0x9u, cpu.Cr >> 28);
    }

    [Fact]
    public void Subfc_ReportsBorrowAndResult()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 3;
        cpu.Gpr[4] = 5;
        Execute(cpu, memory, XForm(0x008, 5, 3, 4, rc: true));
        Assert.Equal(2u, cpu.Gpr[5]);
        Assert.NotEqual(0u, cpu.Xer & 0x2000_0000);
        Assert.Equal(0x4u, cpu.Cr >> 28);

        cpu.Pc = 0;
        cpu.Gpr[3] = 5;
        cpu.Gpr[4] = 3;
        Execute(cpu, memory, XForm(0x008, 5, 3, 4, rc: true));
        Assert.Equal(0xFFFF_FFFEu, cpu.Gpr[5]);
        Assert.Equal(0u, cpu.Xer & 0x2000_0000);
        Assert.Equal(0x8u, cpu.Cr >> 28);
    }

    [Fact]
    public void Divw_ByZero_ReturnsZeroAndSetsOverflow()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 42;
        cpu.Gpr[4] = 0;
        Execute(cpu, memory, XForm(0x1EB, 5, 3, 4, oe: true, rc: true));

        Assert.Equal(0u, cpu.Gpr[5]);
        Assert.NotEqual(0u, cpu.Xer & 0x4000_0000);
        Assert.Equal(0x2u, (cpu.Cr >> 28) & 0xEu);
    }

    [Fact]
    public void Srawi_SetsCarryForShiftedOutOnes()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0x8000_0001;
        Execute(cpu, memory, XForm(0x338, 3, 4, 1, rc: true));

        Assert.Equal(0xC000_0000u, cpu.Gpr[4]);
        Assert.NotEqual(0u, cpu.Xer & 0x2000_0000);
    }

    [Fact]
    public void Rlwinm_RotatesAndMasks()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0x1234_5678;
        uint instruction = 0x5400_0000u | (3u << 21) | (4u << 16) | (8u << 11) | (15u << 1);
        Execute(cpu, memory, instruction);

        Assert.Equal(0x3456_0000u, cpu.Gpr[4]);
    }

    [Fact]
    public void CmpAndCmpl_UseSignedAndUnsignedOrdering()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0xFFFF_FFFF;
        cpu.Gpr[4] = 1;
        Execute(cpu, memory, XForm(0x000, 0, 3, 4));
        Assert.Equal(0x8u, cpu.Cr >> 28);

        cpu.Pc = 0;
        cpu.Cr = 0;
        Execute(cpu, memory, XForm(0x020, 0, 3, 4));
        Assert.Equal(0x4u, cpu.Cr >> 28);
    }

    [Fact]
    public void Branches_UpdateLinkAndCounter()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Pc = 0x100;
        Execute(cpu, memory, 0x4800_0008u | 1u); // bl +8
        Assert.Equal(0x108u, cpu.Pc);
        Assert.Equal(0x104u, cpu.Lr);

        cpu.Pc = 0x200;
        cpu.Ctr = 2;
        Execute(cpu, memory, 0x4200_0000u); // bdnz self
        Assert.Equal(0x200u, cpu.Pc);
        Assert.Equal(1u, cpu.Ctr);

        cpu.Pc = 0x200;
        Execute(cpu, memory, 0x4200_0000u); // bdnz self
        Assert.Equal(0x204u, cpu.Pc);
        Assert.Equal(0u, cpu.Ctr);
    }

    [Fact]
    public void LoadsAndStores_AreBigEndianAndUpdateAddresses()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0x1234_5678;
        cpu.Gpr[4] = 0x100;
        Execute(cpu, memory, DForm(0x24, 3, 4, 4)); // stw r3,4(r4)
        Assert.Equal(0x1234_5678u, memory.ReadUInt32(0x104));
        Assert.Equal(0x12, memory.ReadByte(0x104));

        cpu.Pc = 0;
        Execute(cpu, memory, DForm(0x20, 5, 4, 4)); // lwz r5,4(r4)
        Assert.Equal(0x1234_5678u, cpu.Gpr[5]);

        cpu.Pc = 0;
        cpu.Gpr[6] = 0xAB;
        Execute(cpu, memory, DForm(0x27, 6, 4, 1)); // stbu r6,1(r4)
        Assert.Equal(0xAB, memory.ReadByte(0x101));
        Assert.Equal(0x101u, cpu.Gpr[4]);
    }

    [Fact]
    public void SprAndSegmentInstructions_RoundTrip()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Gpr[3] = 0x1234_5678;
        Execute(cpu, memory, XForm(0x1D3, 3, 0, 0) | SprBits(0x008)); // mtspr lr,r3
        Assert.Equal(0x1234_5678u, cpu.Lr);

        cpu.Pc = 0;
        Execute(cpu, memory, XForm(0x153, 4, 0, 0) | SprBits(0x008)); // mfspr r4,lr
        Assert.Equal(0x1234_5678u, cpu.Gpr[4]);

        cpu.Pc = 0;
        cpu.Gpr[5] = 0x8000_0000;
        Execute(cpu, memory, XForm(0x0D2, 5, 14, 0)); // mtsr sr14,r5
        Assert.Equal(0x8000_0000u, cpu.Sr[14]);

        cpu.Pc = 0;
        Execute(cpu, memory, XForm(0x253, 6, 14, 0)); // mfsr r6,sr14
        Assert.Equal(0x8000_0000u, cpu.Gpr[6]);
    }

    [Fact]
    public void BatTranslation_MapsBootRomAndRam()
    {
        PowerPc602 cpu = CreateCpu(out _);
        cpu.Msr = 0x20; // IR
        cpu.Spr[0x210] = 0x2000_07FF;
        cpu.Spr[0x211] = 0x2000_0001;
        Assert.Equal(0x2000_1104u, cpu.TranslateAddress(0x2000_1104, M2CpuAccessType.Fetch));

        cpu.Msr = 0x10; // DR
        cpu.Spr[0x218] = 0x2000_07FF;
        cpu.Spr[0x219] = 0x2000_0009;
        Assert.Equal(0x2000_1104u, cpu.TranslateAddress(0x2000_1104, M2CpuAccessType.Read));
    }

    [Fact]
    public void SystemCall_TakesExceptionVector()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Msr = 0x1000;
        Execute(cpu, memory, 0x4400_0002u); // sc

        Assert.Equal(0x0000_0C00u, cpu.Pc);
        Assert.Equal(0x0000_0004u, cpu.Srr0);
        Assert.Equal(0x1000u, cpu.Srr1);
    }

    [Fact]
    public void RandomArithmetic_MatchesReference()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        var random = new Random(602);
        for (int iteration = 0; iteration < 500; iteration++)
        {
            uint a = (uint)random.NextInt64(0, 1L << 32);
            uint b = (uint)random.NextInt64(0, 1L << 32);

            cpu.Pc = 0;
            cpu.Gpr[3] = a;
            cpu.Gpr[4] = b;
            Execute(cpu, memory, XForm(0x008, 5, 3, 4, rc: true));
            Assert.Equal(unchecked(b - a), cpu.Gpr[5]);
            Assert.Equal(b >= a, (cpu.Xer & 0x2000_0000) != 0);

            cpu.Pc = 0;
            cpu.Gpr[3] = a;
            cpu.Gpr[4] = b;
            Execute(cpu, memory, XForm(0x00A, 6, 3, 4, rc: true));
            ulong sum = (ulong)a + b;
            Assert.Equal((uint)sum, cpu.Gpr[6]);
            Assert.Equal(sum > uint.MaxValue, (cpu.Xer & 0x2000_0000) != 0);
        }
    }

    [Fact]
    public void TranslationMisses_TakeExceptionVectors()
    {
        PowerPc602 cpu = CreateCpu(out _);
        cpu.Msr = 0x20;
        cpu.Pc = 0x1000_0000;
        cpu.Step();
        Assert.Equal(0x0000_1000u, cpu.Pc);
        Assert.Equal(0x1000_0000u, cpu.Srr0);
        Assert.Equal(0x0004_0020u, cpu.Srr1);
        Assert.Equal(0x0002_0000u, cpu.Msr);

        cpu = CreateCpu(out M2Memory memory);
        cpu.Msr = 0x10;
        cpu.Gpr[3] = 0x1000_0000;
        Execute(cpu, memory, DForm(0x20, 4, 3, 0));
        Assert.Equal(0x0000_1100u, cpu.Pc);
        Assert.Equal(0u, cpu.Srr0);
        Assert.Equal(0x0001_0010u, cpu.Srr1);
        Assert.Equal(0x0002_0000u, cpu.Msr);
    }

    [Fact]
    public void FloatingPoint_ArithmeticAndStatus()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Fpr[1] = 1.5;
        cpu.Fpr[2] = 2.25;
        Execute(cpu, memory, FpuAForm(0x15, 3, 1, 2, 0)); // fadd f3,f1,f2
        Assert.Equal(3.75, cpu.Fpr[3]);

        cpu.Pc = 0;
        Execute(cpu, memory, FpuAForm(0x15, 3, 1, 2, 0, single: true)); // fadds f3,f1,f2
        Assert.Equal(3.75, cpu.Fpr[3]);

        cpu.Pc = 0;
        Execute(cpu, memory, FpuXForm(0x00C, 4, 0, 3, 0)); // frsp f4,f3
        Assert.Equal(3.75, cpu.Fpr[4]);

        cpu.Pc = 0;
        cpu.Fpr[5] = double.NaN;
        Execute(cpu, memory, 0xFC00_0000u | (1u << 23) | (1u << 16) | (5u << 11)); // fcmpu cr1,f1,f5
        Assert.Equal(0x1u, (cpu.Cr >> 24) & 0xFu);
    }

    [Fact]
    public void StepCycle_ModelsMameMultiCycleInstructionStall()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x07, 3, 3, 2)); // mulli r3,r3,2 (2 cycles)
        memory.WriteUInt32(0x04, 0x4800_0008); // b +8 -> 0x0c (0 cycles, sequence end)
        memory.WriteUInt32(0x0C, DForm(0x0E, 4, 4, 1)); // addi r4,r4,1 (1 cycle)
        memory.WriteUInt32(0x10, 0x4BFF_FFFC); // b 0x0c (0 cycles, sequence end)
        cpu.Gpr[3] = 3;
        cpu.Gpr[4] = 5;

        cpu.StepCycle();
        Assert.Equal(0x0Cu, cpu.Pc);
        Assert.Equal(6u, cpu.Gpr[3]);
        Assert.Equal(2ul, cpu.CpuCycles);

        cpu.StepCycle();
        Assert.Equal(0x0Cu, cpu.Pc);
        Assert.Equal(2ul, cpu.CpuCycles);

        cpu.StepCycle();
        Assert.Equal(0x0Cu, cpu.Pc);
        Assert.Equal(6u, cpu.Gpr[4]);
        Assert.Equal(3ul, cpu.CpuCycles);
    }

    [Fact]
    public void StepCycle_FoldsUnconditionalBranchAfterArithmetic()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x0E, 3, 3, 1)); // addi r3,r3,1 (1 cycle)
        memory.WriteUInt32(0x04, 0x4800_0008); // b +8 -> 0x0c (folded, 0 cycles)
        memory.WriteUInt32(0x08, 0x6000_0000); // nop (skipped)
        memory.WriteUInt32(0x0C, DForm(0x0E, 4, 4, 1)); // addi r4,r4,1 (1 cycle)
        memory.WriteUInt32(0x10, 0x4BFF_FFFC); // b 0x0c (0 cycles)

        cpu.StepCycle();
        Assert.Equal(0x0Cu, cpu.Pc);
        Assert.Equal(1ul, cpu.CpuCycles);

        cpu.StepCycle();
        Assert.Equal(0x0Cu, cpu.Pc);
        Assert.Equal(1u, cpu.Gpr[3]);
        Assert.Equal(1u, cpu.Gpr[4]);
        Assert.Equal(2ul, cpu.CpuCycles);
    }

    [Fact]
    public void StepCycle_FoldsBranchAtBlockStart()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, 0x4800_0008); // b +8 -> 0x08 (folded, 0 cycles)
        memory.WriteUInt32(0x08, DForm(0x07, 4, 4, 2)); // mulli r4,r4,2 (2 cycles)
        memory.WriteUInt32(0x0C, 0x4BFF_FFFC); // b 0x08 (0 cycles)
        cpu.Gpr[4] = 1;

        cpu.StepCycle();
        Assert.Equal(0x08u, cpu.Pc);
        Assert.Equal(2u, cpu.Gpr[4]);
        Assert.Equal(2ul, cpu.CpuCycles);
    }

    [Fact]
    public void StepCycle_FlushesUnflushedCyclesAtMemoryAccess()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x20, 3, 0, 0)); // lwz r3,0(r0) (flush point)
        memory.WriteUInt32(0x04, DForm(0x0E, 4, 4, 1)); // addi r4,r4,1 (1 cycle)
        memory.WriteUInt32(0x08, 0x4800_0008); // b +8 -> 0x10 (0 cycles, sequence end)
        memory.WriteUInt32(0x10, 0x4800_0000); // b . (self-branch, 1 cycle)

        cpu.StepCycle();
        Assert.Equal(0x04u, cpu.Pc);
        Assert.Equal(1ul, cpu.CpuCycles);

        cpu.StepCycle();
        Assert.Equal(0x10u, cpu.Pc);
        Assert.Equal(2ul, cpu.CpuCycles);

        cpu.StepCycle();
        Assert.Equal(0x10u, cpu.Pc);
        Assert.Equal(1u, cpu.Gpr[4]);
        Assert.Equal(3ul, cpu.CpuCycles);
    }

    [Fact]
    public void StepCycle_FoldsCrLogicalUsingStaticPredecessor()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x0E, 3, 3, 1)); // addi r3,r3,1 (1 cycle, no CR write)
        memory.WriteUInt32(0x04, 0x4C00_0042); // crnor cr0,cr0,cr0 (folded: prev did not write CR)
        memory.WriteUInt32(0x08, 0x4C00_0042); // crnor cr0,cr0,cr0 (1 cycle: prev wrote CR)
        memory.WriteUInt32(0x0C, 0x4BFF_FFF4); // b 0 (0 cycles, sequence end)
        memory.WriteUInt32(0x10, 0x4800_0000); // b . (unreachable safety)

        cpu.StepCycle();
        Assert.Equal(0x00u, cpu.Pc);
        Assert.Equal(2ul, cpu.CpuCycles);
    }

    [Fact]
    public void StepCycle_ChargesMameTimeBaseReadCosts()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, XForm(0x173, 3, 0, 0) | SprBits(0x10C)); // mftb r3,tbl (100 cycles)
        memory.WriteUInt32(0x04, 0x4800_0000); // b . (self-branch, 1 cycle)

        cpu.StepCycle();
        Assert.Equal(0x04u, cpu.Pc);
        Assert.Equal(12u, cpu.Gpr[3]);
        Assert.Equal(101ul, cpu.CpuCycles);

        PowerPc602 cpuTbu = CreateCpu(out M2Memory tbuMemory);
        tbuMemory.WriteUInt32(0x00, XForm(0x173, 4, 0, 0) | SprBits(0x10D)); // mftb r4,tbu (1 cycle)
        tbuMemory.WriteUInt32(0x04, 0x4800_0000); // b . (self-branch, 1 cycle)

        cpuTbu.StepCycle();
        Assert.Equal(0x04u, cpuTbu.Pc);
        Assert.Equal(0u, cpuTbu.Gpr[4]);
        Assert.Equal(2ul, cpuTbu.CpuCycles);
    }

    [Fact]
    public void StepCycle_ChargesMameTblAndDecSprReadCosts()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, XForm(0x153, 3, 0, 0) | SprBits(0x016)); // mfspr r3,dec (100 cycles)
        memory.WriteUInt32(0x04, 0x4800_0000); // b . (self-branch, 1 cycle)

        cpu.StepCycle();
        Assert.Equal(0x04u, cpu.Pc);
        Assert.Equal(0xFFFF_FFF3u, cpu.Gpr[3]);
        Assert.Equal(101ul, cpu.CpuCycles);

        PowerPc602 cpuLr = CreateCpu(out M2Memory lrMemory);
        lrMemory.WriteUInt32(0x00, XForm(0x153, 4, 0, 0) | SprBits(0x008)); // mfspr r4,lr (1 cycle)
        lrMemory.WriteUInt32(0x04, 0x4800_0000); // b . (self-branch, 1 cycle)

        cpuLr.StepCycle();
        Assert.Equal(0x04u, cpuLr.Pc);
        Assert.Equal(1ul, cpuLr.CpuCycles);
        cpuLr.StepCycle();
        Assert.Equal(0x04u, cpuLr.Pc);
        Assert.Equal(2ul, cpuLr.CpuCycles);
    }

    [Fact]
    public void StateSection_RoundTripsDeferredCycleState()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x0E, 4, 4, 1)); // addi r4,r4,1 (1 cycle)
        memory.WriteUInt32(0x04, 0x4BFF_FFFC); // b 0x00 (0 cycles, sequence end)
        for (int i = 0; i < 5; i++)
        {
            cpu.StepCycle();
        }

        Assert.Equal(0x00u, cpu.Pc);
        Assert.Equal(5ul, cpu.CpuCycles);
        Assert.Equal(5u, cpu.Gpr[4]);

        var writer = new StateWriter();
        cpu.Save(writer);
        PowerPc602 restored = CreateCpu(out M2Memory restoredMemory);
        restoredMemory.WriteUInt32(0x00, DForm(0x0E, 4, 4, 1));
        restoredMemory.WriteUInt32(0x04, 0x4BFF_FFFC);
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(0x00u, restored.Pc);
        Assert.Equal(5ul, restored.CpuCycles);
        Assert.Equal(5u, restored.Gpr[4]);

        cpu.StepCycle();
        restored.StepCycle();
        Assert.Equal(0x00u, restored.Pc);
        Assert.Equal(6ul, restored.CpuCycles);
        Assert.Equal(6u, restored.Gpr[4]);
        Assert.Equal(cpu.Pc, restored.Pc);
        Assert.Equal(cpu.CpuCycles, restored.CpuCycles);
        Assert.Equal(cpu.Gpr[4], restored.Gpr[4]);
    }

    [Fact]
    public void StateSection_RoundTripsVtlbEntries()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x20, 3, 0, 0)); // lwz r3,0(r0)
        memory.WriteUInt32(0x04, 0x4800_0000); // b .
        cpu.Msr = 0x10; // MSR[DR]
        cpu.Spr[0x3F0] = 0x81; // HID0[NOOP] protection-only translation
        for (int i = 0; i < 8; i++)
        {
            cpu.StepCycle();
        }

        Assert.True(cpu.CpuCycles > 0);
        var writer = new StateWriter();
        cpu.Save(writer);
        byte[] saved = writer.ToArray();

        PowerPc602 restored = CreateCpu(out M2Memory restoredMemory);
        restoredMemory.WriteUInt32(0x00, DForm(0x20, 3, 0, 0)); // lwz r3,0(r0)
        restoredMemory.WriteUInt32(0x04, 0x4800_0000); // b .
        restored.Load(new StateReader(saved));

        var secondWriter = new StateWriter();
        restored.Save(secondWriter);
        Assert.Equal(saved, secondWriter.ToArray());
    }

    [Fact]
    public void StateSection_RoundTripsCodeCacheAndContinuesIdentically()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        memory.WriteUInt32(0x00, DForm(0x0E, 4, 4, 1)); // addi r4,r4,1
        memory.WriteUInt32(0x04, DForm(0x0E, 5, 5, 1)); // addi r5,r5,1
        memory.WriteUInt32(0x08, 0x4BFF_FFF8); // b 0x00
        for (int i = 0; i < 40; i++)
        {
            cpu.StepCycle();
        }

        var writer = new StateWriter();
        cpu.Save(writer);
        PowerPc602 restored = CreateCpu(out M2Memory restoredMemory);
        restoredMemory.WriteUInt32(0x00, DForm(0x0E, 4, 4, 1));
        restoredMemory.WriteUInt32(0x04, DForm(0x0E, 5, 5, 1));
        restoredMemory.WriteUInt32(0x08, 0x4BFF_FFF8);
        restored.Load(new StateReader(writer.ToArray()));

        for (int i = 0; i < 50; i++)
        {
            cpu.StepCycle();
            restored.StepCycle();
        }

        var expected = new StateWriter();
        var actual = new StateWriter();
        cpu.Save(expected);
        restored.Save(actual);
        Assert.Equal(expected.ToArray(), actual.ToArray());
        Assert.Equal(cpu.Gpr[4], restored.Gpr[4]);
        Assert.Equal(cpu.Gpr[5], restored.Gpr[5]);
    }

    [Fact]
    public void StateSection_RoundTripsFullCpuState()
    {
        PowerPc602 cpu = CreateCpu(out _);
        cpu.Pc = 0x1234_5678;
        cpu.Msr = 0x1040;
        cpu.Cr = 0x89AB_CDEF;
        cpu.Xer = 0xA000_0055;
        cpu.Fpscr = 0x0000_4000;
        cpu.Lr = 0x1111_2222;
        cpu.Ctr = 0x3333_4444;
        cpu.Srr0 = 0x5555_6666;
        cpu.Srr1 = 0x7777_8888;
        cpu.Gpr[7] = 0xDEAD_BEEF;
        cpu.Fpr[8] = -12.5;
        cpu.Spr[0x110] = 0xCAFE_BABE;
        cpu.Sr[3] = 0x0BAD_F00D;

        var writer = new StateWriter();
        writer.WriteSection(new CpuStateSection(cpu));
        var reader = new StateReader(writer.ToArray());
        Assert.True(reader.TryReadSection(out StateSectionReader? section));
        Assert.NotNull(section);

        PowerPc602 restored = CreateCpu(out _);
        StateSectionReader sectionReader = Assert.IsType<StateSectionReader>(section);
        new CpuStateSection(restored).Load(sectionReader);

        Assert.Equal(cpu.Pc, restored.Pc);
        Assert.Equal(cpu.Msr, restored.Msr);
        Assert.Equal(cpu.Cr, restored.Cr);
        Assert.Equal(cpu.Xer, restored.Xer);
        Assert.Equal(cpu.Fpscr, restored.Fpscr);
        Assert.Equal(cpu.Lr, restored.Lr);
        Assert.Equal(cpu.Ctr, restored.Ctr);
        Assert.Equal(cpu.Srr0, restored.Srr0);
        Assert.Equal(cpu.Srr1, restored.Srr1);
        Assert.Equal(cpu.Gpr[7], restored.Gpr[7]);
        Assert.Equal(cpu.Fpr[8], restored.Fpr[8]);
        Assert.Equal(cpu.Spr[0x110], restored.Spr[0x110]);
        Assert.Equal(cpu.Sr[3], restored.Sr[3]);
        Assert.Equal(0, sectionReader.Remaining);
    }

    private static PowerPc602 CreateCpu(out M2Memory memory)
    {
        var bus = new M2Bus();
        memory = new M2Memory(0x10000);
        bus.Map(0, 0x10000, memory, "test");
        var cpu = new PowerPc602(bus)
        {
            Pc = 0,
            Msr = 0,
        };
        return cpu;
    }

    private static void Execute(PowerPc602 cpu, M2Memory memory, uint instruction)
    {
        memory.WriteUInt32(cpu.Pc, instruction);
        cpu.Step();
    }

    private static uint DForm(uint opcode, int rd, int ra, int simm)
    {
        return (opcode << 26) | ((uint)rd << 21) | ((uint)ra << 16) | ((uint)simm & 0xFFFFu);
    }

    private static uint XForm(uint xo, int rd, int ra, int rb, bool oe = false, bool rc = false)
    {
        return 0x7C00_0000u | ((uint)rd << 21) | ((uint)ra << 16) | ((uint)rb << 11) | ((xo << 1) & 0x7FEu)
            | (oe ? 0x400u : 0u) | (rc ? 1u : 0u);
    }

    private static uint SprBits(uint spr)
    {
        uint swapped = ((spr >> 5) | (spr << 5)) & 0x3FFu;
        return swapped << 11;
    }

    private static uint FpuAForm(uint xo, int frt, int fra, int frb, int frc, bool single = false, bool rc = false)
    {
        uint primary = single ? 0xEC00_0000u : 0xFC00_0000u;
        return primary | ((uint)frt << 21) | ((uint)fra << 16) | ((uint)frb << 11) | ((uint)frc << 6)
            | ((xo << 1) & 0x3Eu) | (rc ? 1u : 0u);
    }

    private static uint FpuXForm(uint xo, int frt, int fra, int frb, int frc, bool rc = false)
    {
        return 0xFC00_0000u | ((uint)frt << 21) | ((uint)fra << 16) | ((uint)frb << 11) | ((uint)frc << 6)
            | ((xo << 1) & 0x7FEu) | (rc ? 1u : 0u);
    }

    private sealed class CpuStateSection : IStateSection
    {
        private readonly PowerPc602 _cpu;

        public CpuStateSection(PowerPc602 cpu)
        {
            _cpu = cpu;
        }

        public uint Id => M2StateSectionIds.Cpu1;

        public ushort Version => 1;

        public void Save(IStateWriter writer) => _cpu.Save(writer);

        public void Load(IStateReader reader) => _cpu.Load(reader);
    }
}
