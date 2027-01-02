using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Cpu;

namespace FiveDo.Tests.M2;

public sealed class PowerPc602ProtectionOnlyTests
{
    private const uint SprDmiss = 0x3D0;
    private const uint SprDcmp = 0x3D1;
    private const uint SprHash1 = 0x3D2;
    private const uint SprHash2 = 0x3D3;
    private const uint SprImiss = 0x3D4;
    private const uint SprIcmp = 0x3D5;
    private const uint SprRpa = 0x3D6;
    private const uint SprHid0 = 0x3F0;
    private const uint SprSebr = 0x3DE;
    private const uint SprSer = 0x3DF;

    [Fact]
    public void ProtectionOnly_KeyZeroIsIdentityAndAllowsAllAccess()
    {
        PowerPc602 cpu = CreateCpu(out _);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Msr = 0x30; // IR + DR
        cpu.Sr[0] = 0;

        Assert.Equal(0x4000_1234u, cpu.TranslateAddress(0x4000_1234, M2CpuAccessType.Fetch));
        Assert.Equal(0x4000_1234u, cpu.TranslateAddress(0x4000_1234, M2CpuAccessType.Read));
        Assert.Equal(0x4000_1234u, cpu.TranslateAddress(0x4000_1234, M2CpuAccessType.Write));

        cpu.Msr = 0x30 | 0x0000_4000; // user mode, Kp=0
        Assert.Equal(0x4000_1234u, cpu.TranslateAddress(0x4000_1234, M2CpuAccessType.Write));

        cpu.Msr = 0x30 | 0x0080_0000; // supervisor with AP=1, Kp=0
        Assert.Equal(0x4000_1234u, cpu.TranslateAddress(0x4000_1234, M2CpuAccessType.Read));
    }

    [Fact]
    public void ProtectionOnly_TlbMissesPopulateRegistersAndSrr1()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000; // Ks=1, VSID=0
        cpu.Msr = 0x10; // DR, supervisor
        cpu.Gpr[3] = 0x1000;
        Execute(cpu, memory, DForm(0x20, 4, 3, 0)); // lwz r4,0(r3)

        Assert.Equal(0x0000_1100u, cpu.Pc);
        Assert.Equal(0u, cpu.Srr0);
        Assert.Equal(0x0009_0010u, cpu.Srr1);
        Assert.Equal(0x0002_0000u, cpu.Msr);
        Assert.Equal(0x1000u, cpu.Spr[SprDmiss]);
        Assert.Equal(0x8000_0000u, cpu.Spr[SprDcmp]);
        Assert.Equal(0x0000_0040u, cpu.Spr[SprHash1]);
        Assert.Equal(0x0000_FF80u, cpu.Spr[SprHash2]);
        Assert.Equal(0u, cpu.Spr[SprImiss]);
        Assert.Equal(0u, cpu.Spr[SprIcmp]);
        Assert.Equal(0u, cpu.Gpr[3]); // GPR0-3 are remapped to zeroed TGPRs.

        PowerPc602 fetch = CreateCpu(out _);
        fetch.Spr[SprHid0] = 0x81;
        fetch.Sr[0] = 0x4000_0000;
        fetch.Msr = 0x20; // IR, supervisor
        fetch.Cr = 0xA000_0000;
        fetch.Pc = 0x1000;
        fetch.Step();

        Assert.Equal(0x0000_1000u, fetch.Pc);
        Assert.Equal(0x1000u, fetch.Srr0);
        Assert.Equal(0xA00C_0020u, fetch.Srr1);
        Assert.Equal(0x1000u, fetch.Spr[SprImiss]);
        Assert.Equal(0x8000_0000u, fetch.Spr[SprIcmp]);
        Assert.Equal(0x0000_0040u, fetch.Spr[SprHash1]);
        Assert.Equal(0x0000_FF80u, fetch.Spr[SprHash2]);
        Assert.Equal(0u, fetch.Spr[SprDmiss]);
        Assert.Equal(0u, fetch.Spr[SprDcmp]);
    }

    [Fact]
    public void ProtectionOnly_DataTlbEnforcesWriteEnableAndTwoWays()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000; // Ks=1

        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: 0xFFFF_FFFF, way1: false);
        LoadTlb(cpu, memory, 0x0020_3000, instruction: false, rpa: 0xEFFF_FFFF, way1: true);

        cpu.Msr = 0x10; // DR, supervisor
        Assert.Equal(0x3000u, cpu.TranslateAddress(0x3000, M2CpuAccessType.Read));
        Assert.Equal(0x3000u, cpu.TranslateAddress(0x3000, M2CpuAccessType.Write));
        Assert.Equal(0x0020_3000u, cpu.TranslateAddress(0x0020_3000, M2CpuAccessType.Read));

        cpu.Pc = 0x800;
        cpu.Gpr[4] = 0x3000;
        cpu.Gpr[5] = 0xCAFE_BABE;
        Execute(cpu, memory, DForm(0x24, 5, 4, 0)); // stw r5,0(r4)
        Assert.Equal(0x0000_0804u, cpu.Pc);
        Assert.Equal(0xCAFE_BABEu, memory.ReadUInt32(0x3000));

        cpu.Msr = 0x10;
        cpu.Pc = 0x900;
        cpu.Gpr[4] = 0x0020_3000;
        cpu.Gpr[5] = 0xDEAD_BEEF;
        Execute(cpu, memory, DForm(0x24, 5, 4, 0)); // stw r5,0(r4)

        Assert.Equal(0x0000_0300u, cpu.Pc);
        Assert.Equal(0x900u, cpu.Srr0);
        Assert.Equal(0x0020_3000u, cpu.Spr[0x13]); // DAR
        Assert.Equal(0x0A00_0000u, cpu.Spr[0x12]); // DSISR: protected + store

        PowerPc602 bypass = CreateCpu(out M2Memory bypassMemory);
        bypass.Spr[SprHid0] = 0x81;
        bypass.Sr[0] = 0;
        LoadTlb(bypass, bypassMemory, 0x3000, instruction: false, rpa: 0, way1: false);
        bypass.Msr = 0x10;
        bypass.Pc = 0;
        bypass.Gpr[4] = 0x3000;
        bypass.Gpr[5] = 0x1234_5678;
        Execute(bypass, bypassMemory, DForm(0x24, 5, 4, 0)); // key=0 bypasses WE fence
        Assert.Equal(0x0000_0004u, bypass.Pc);
        Assert.Equal(0x1234_5678u, bypassMemory.ReadUInt32(0x3000));
    }

    [Fact]
    public void ProtectionOnly_InstructionTlbEnforcesNoExecuteAndTlbie()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000; // Ks=1
        memory.WriteUInt32(0x3000, DForm(0x0E, 5, 0, 1)); // addi r5,r0,1

        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xEFFF_FFFF, way1: false);
        cpu.Msr = 0x20; // IR, supervisor
        cpu.Pc = 0x3000;
        cpu.Step();
        Assert.Equal(0x3004u, cpu.Pc);
        Assert.Equal(1u, cpu.Gpr[5]);

        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xFFFF_FFFF, way1: false);
        cpu.Msr = 0x20;
        cpu.Pc = 0x3000;
        cpu.Step();
        Assert.Equal(0x0000_0400u, cpu.Pc);
        Assert.Equal(0x3000u, cpu.Srr0);
        Assert.Equal(0x1000_0020u, cpu.Srr1);

        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xEFFF_FFFF, way1: false);
        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: 0xFFFF_FFFF, way1: false);
        cpu.Msr = 0x10;
        Assert.Equal(0x3000u, cpu.TranslateAddress(0x3000, M2CpuAccessType.Read));

        cpu.Msr = 0;
        cpu.Pc = 0;
        cpu.Gpr[3] = 0x3000;
        Execute(cpu, memory, XForm(0x132, 0, 0, 3)); // tlbie r3

        cpu.Msr = 0x10;
        cpu.Pc = 0;
        cpu.Gpr[4] = 0x3000;
        Execute(cpu, memory, DForm(0x20, 5, 4, 0)); // lwz r5,0(r4)
        Assert.Equal(0x0000_1100u, cpu.Pc);

        cpu.Msr = 0x20;
        cpu.Pc = 0x3000;
        cpu.Step();
        Assert.Equal(0x0000_1000u, cpu.Pc);
    }

    [Fact]
    public void ProtectionOnly_TlbieUsesProtectionOnlySetIndex()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000;
        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: 0xFFFF_FFFF, way1: false);
        LoadTlb(cpu, memory, 0x0002_3000, instruction: false, rpa: 0xFFFF_FFFF, way1: true);
        cpu.Msr = 0x10;
        Assert.Equal(0x0002_3000u, cpu.TranslateAddress(0x0002_3000, M2CpuAccessType.Read));
        cpu.Msr = 0;
        cpu.Pc = 0;
        cpu.Gpr[3] = 0x0002_3000; // set index 1 at EA[11:14]
        Execute(cpu, memory, XForm(0x132, 0, 0, 3));

        cpu.Msr = 0x10;
        cpu.Pc = 0;
        cpu.Gpr[4] = 0x0002_3000;
        Execute(cpu, memory, DForm(0x20, 5, 4, 0)); // lwz r5,0(r4) must miss before bus access
        Assert.Equal(0x0000_1100u, cpu.Pc);

        cpu.Msr = 0x10;
        cpu.Pc = 0x100;
        cpu.Gpr[4] = 0x3000; // set index 0 must remain intact
        memory.WriteUInt32(0x3000, 0x1122_3344);
        Execute(cpu, memory, DForm(0x20, 5, 4, 0));
        Assert.Equal(0x0000_0104u, cpu.Pc);
        Assert.Equal(0x1122_3344u, cpu.Gpr[5]);
    }

    [Fact]
    public void ProtectionOnly_KeySelectionHonorsPr()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000; // Ks=1, Kp=0
        cpu.Msr = 0x10 | 0x0000_4000; // DR + PR (user), Kp=0 bypasses TLB
        cpu.Gpr[4] = 0x3000;
        cpu.Gpr[5] = 0x55AA_1234;
        Execute(cpu, memory, DForm(0x24, 5, 4, 0));
        Assert.Equal(0x0000_0004u, cpu.Pc);
        Assert.Equal(0x55AA_1234u, memory.ReadUInt32(0x3000));

        cpu.Sr[0] = 0x4000_0000;
        cpu.Msr = 0x10; // supervisor Ks=1 requires a DTLB entry
        cpu.Pc = 0x200;
        cpu.Gpr[4] = 0x3000;
        Execute(cpu, memory, DForm(0x20, 5, 4, 0)); // lwz r5,0(r4)
        Assert.Equal(0x0000_1100u, cpu.Pc);
    }

    [Fact]
    public void ProtectionOnly_EsaEnableRegistersGateEsaInstruction()
    {
        const uint Esa = 0x7C00_04A8u;
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Spr[SprSebr] = 0;
        cpu.Spr[SprSer] = 0;
        cpu.Sr[0] = 0; // key=0 identity fetch
        cpu.Msr = 0x20; // IR
        cpu.Pc = 0;
        Execute(cpu, memory, Esa);
        Assert.Equal(0x0000_0700u, cpu.Pc);
        Assert.Equal(0x0008_0000u, cpu.Srr1 & 0x001F_0000u);

        cpu.Srr0 = 0;
        cpu.Srr1 = 0;
        cpu.Msr = 0x20;
        cpu.Spr[SprSer] = 0x8000_0000; // SE0, page 0 of region 0
        cpu.Pc = 0;
        Execute(cpu, memory, Esa);
        Assert.Equal(0x0000_0004u, cpu.Pc);
        Assert.Equal(0x0040_0020u, cpu.Msr); // SA set, IR preserved.

        cpu.Srr0 = 0;
        cpu.Srr1 = 0;
        cpu.Msr = 0x20;
        cpu.Spr[SprSebr] = 0x0002_0000; // different 128K region
        cpu.Pc = 0;
        Execute(cpu, memory, Esa);
        Assert.Equal(0x0000_0700u, cpu.Pc);

        PowerPc602 page1 = CreateCpu(out M2Memory page1Memory);
        page1.Spr[SprHid0] = 0x81;
        page1.Spr[SprSebr] = 0;
        page1.Spr[SprSer] = 0x4000_0000; // SE1, page 1 (EA[15:19] = 1)
        page1.Sr[0] = 0;
        page1.Msr = 0x20;
        page1.Pc = 0x1000;
        Execute(page1, page1Memory, Esa);
        Assert.Equal(0x0000_1004u, page1.Pc);
        Assert.Equal(0x0040_0020u, page1.Msr);
    }

    [Fact]
    public void ProtectionOnly_TlbiaIsIllegalInstruction()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        Execute(cpu, memory, XForm(0x172, 0, 0, 0));
        Assert.Equal(0x0000_0700u, cpu.Pc);
        Assert.Equal(0x0008_0000u, cpu.Srr1 & 0x001F_0000u);
    }

    [Fact]
    public void PageMode_TlbLoadTranslatesAndChangedBitRaisesStoreMiss()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Msr = 0x10; // DR, normal page translation
        cpu.Pc = 0;
        cpu.Gpr[3] = 0x3000;
        Execute(cpu, memory, DForm(0x20, 4, 3, 0)); // lwz r4,0(r3)
        Assert.Equal(0x0000_1100u, cpu.Pc);
        Assert.Equal(0x3000u, cpu.Spr[SprDmiss]);
        Assert.Equal(0x8000_0000u, cpu.Spr[SprDcmp]);
        Assert.Equal(0x0000_00C0u, cpu.Spr[SprHash1]);
        Assert.Equal(0x0000_FF00u, cpu.Spr[SprHash2]);
        Assert.Equal(0x0001_0010u, cpu.Srr1);

        uint rpa = 0x0000_4082u; // RPN 0x4000, C=1, PP=2 (read/write)
        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: rpa, way1: false);
        memory.WriteUInt32(0x4000, 0x1122_3344);

        cpu.Msr = 0x10;
        cpu.Pc = 0;
        cpu.Gpr[4] = 0x3000;
        Execute(cpu, memory, DForm(0x20, 5, 4, 0)); // lwz r5,0(r4)
        Assert.Equal(0x0000_0004u, cpu.Pc);
        Assert.Equal(0x1122_3344u, cpu.Gpr[5]);

        cpu.Msr = 0x10;
        cpu.Pc = 0x100;
        cpu.Gpr[4] = 0x3000;
        cpu.Gpr[5] = 0xA5A5_5A5A;
        Execute(cpu, memory, DForm(0x24, 5, 4, 0)); // stw r5,0(r4)
        Assert.Equal(0x0000_0104u, cpu.Pc);
        Assert.Equal(0xA5A5_5A5Au, memory.ReadUInt32(0x4000));

        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: 0x0000_4002u, way1: false);
        cpu.Msr = 0x10;
        cpu.Pc = 0x180;
        cpu.Gpr[4] = 0x3000;
        cpu.Gpr[5] = 0x0102_0304;
        Execute(cpu, memory, DForm(0x24, 5, 4, 0)); // C=0 store raises DTLB miss store
        Assert.Equal(0x0000_1200u, cpu.Pc);
        Assert.Equal(0x180u, cpu.Srr0);
        Assert.Equal(0x0000_0010u, cpu.Srr1);
        Assert.Equal(0x3000u, cpu.Spr[SprDmiss]);
        Assert.Equal(0x8000_0000u, cpu.Spr[SprDcmp]);
    }

    [Fact]
    public void PageMode_InstructionTlbHitAndNoExecute()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Pc = 0x3000;
        cpu.Msr = 0x20; // IR, normal page translation
        cpu.Step();
        Assert.Equal(0x0000_1000u, cpu.Pc);
        Assert.Equal(0x3000u, cpu.Spr[SprImiss]);
        Assert.Equal(0x8000_0000u, cpu.Spr[SprIcmp]);
        Assert.Equal(0x0000_00C0u, cpu.Spr[SprHash1]);
        Assert.Equal(0x0000_FF00u, cpu.Spr[SprHash2]);
        Assert.Equal(0x0004_0020u, cpu.Srr1);

        memory.WriteUInt32(0x4000, DForm(0x0E, 5, 0, 1)); // addi r5,r0,1
        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0x0000_4002, way1: false);
        cpu.Msr = 0x20;
        cpu.Pc = 0x3000;
        cpu.Step();
        Assert.Equal(0x3004u, cpu.Pc);
        Assert.Equal(1u, cpu.Gpr[5]);

        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0x0000_4402, way1: false); // NE set
        cpu.Msr = 0x20;
        cpu.Pc = 0x3000;
        cpu.Step();
        Assert.Equal(0x0000_0400u, cpu.Pc);
        Assert.Equal(0x1000_0020u, cpu.Srr1);
    }

    [Fact]
    public void ProtectionOnly_LruWayBitSelectsReplacementSet()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000;
        cpu.Msr = 0x20;
        cpu.Pc = 0x3000;
        cpu.Step(); // miss in set 0, way 0 selected
        Assert.Equal(0x0000_1000u, cpu.Pc);
        Assert.Equal(0u, cpu.Srr1 & 0x0002_0000u);

        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xEFFF_FFFF, way1: false);
        cpu.Msr = 0x20;
        cpu.Pc = 0x0020_3000; // same set 0, different tag
        cpu.Step(); // next miss in set 0 selects way 1
        Assert.Equal(0x0000_1000u, cpu.Pc);
        Assert.Equal(0x0002_0000u, cpu.Srr1 & 0x0002_0000u);

        LoadTlb(cpu, memory, 0x0020_3000, instruction: true, rpa: 0xEFFF_FFFF, way1: true);
        cpu.Msr = 0x20;
        Assert.Equal(0x0020_3000u, cpu.TranslateAddress(0x0020_3000, M2CpuAccessType.Fetch));
    }

    [Fact]
    public void ProtectionOnly_TlbMissUsesTgprAndRfiRestoresGprs()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000;
        cpu.Gpr[0] = 0xAA00_0000;
        cpu.Gpr[1] = 0xBB00_0000;
        cpu.Gpr[2] = 0xCC00_0000;
        cpu.Gpr[3] = 0xDD00_0000;
        cpu.Msr = 0x10;
        cpu.Pc = 0;
        Execute(cpu, memory, DForm(0x20, 4, 3, 0)); // lwz r4,0(r3) misses

        Assert.Equal(0x0002_0000u, cpu.Msr & 0x0002_0000u);
        Assert.Equal(0u, cpu.Gpr[0]);
        Assert.Equal(0u, cpu.Gpr[1]);
        Assert.Equal(0u, cpu.Gpr[2]);
        Assert.Equal(0u, cpu.Gpr[3]);

        cpu.Pc = 0x0000_1100u;
        Execute(cpu, memory, DForm(0x0E, 3, 0, 0x123)); // addi r3,r0,0x123 in TGPR
        Assert.Equal(0x123u, cpu.Gpr[3]);
        cpu.Srr0 = 0x200;
        cpu.Srr1 = 0x10;
        cpu.Pc = 0x1400;
        Execute(cpu, memory, 0x4C00_0064u); // rfi

        Assert.Equal(0x200u, cpu.Pc);
        Assert.Equal(0x10u, cpu.Msr);
        Assert.Equal(0xAA00_0000u, cpu.Gpr[0]);
        Assert.Equal(0xBB00_0000u, cpu.Gpr[1]);
        Assert.Equal(0xCC00_0000u, cpu.Gpr[2]);
        Assert.Equal(0xDD00_0000u, cpu.Gpr[3]);
    }

    [Fact]
    public void ProtectionOnly_CacheHitsUpdateLruAndRevalidateOnTlbLoad()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000; // Ks=1
        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: 0xFFFF_FFFF, way1: false);
        LoadTlb(cpu, memory, 0x0020_3000, instruction: false, rpa: 0xFFFF_FFFF, way1: true);
        cpu.Msr = 0x10;

        Assert.Equal(0x3000u, cpu.TranslateAddress(0x3000, M2CpuAccessType.Read));
        Assert.Equal(0x0020_3000u, cpu.TranslateAddress(0x0020_3000, M2CpuAccessType.Read));
        // A cached hit on way 0 sets the LRU bit to prefer way 1 for replacement.
        Assert.Equal(0x3000u, cpu.TranslateAddress(0x3000, M2CpuAccessType.Read));

        cpu.Pc = 0;
        memory.WriteUInt32(0, DForm(0x20, 5, 4, 0)); // lwz r5,0(r4)
        cpu.Gpr[4] = 0x0040_3000; // same set 0, different tag -> miss selects way 1
        cpu.Step();
        Assert.Equal(0x0000_1100u, cpu.Pc);
        Assert.Equal(0x0002_0000u, cpu.Srr1 & 0x0002_0000u);

        LoadTlb(cpu, memory, 0x0040_3000, instruction: false, rpa: 0xEFFF_FFFF, way1: true);
        cpu.Msr = 0x10;
        System.Exception firstFault = Assert.ThrowsAny<System.Exception>(
            () => cpu.TranslateAddress(0x0040_3000, M2CpuAccessType.Write));
        System.Exception cachedFault = Assert.ThrowsAny<System.Exception>(
            () => cpu.TranslateAddress(0x0040_3000, M2CpuAccessType.Write));
        uint firstDsisr = (uint)firstFault.GetType().GetProperty("Dsisr")!.GetValue(firstFault)!;
        uint cachedDsisr = (uint)cachedFault.GetType().GetProperty("Dsisr")!.GetValue(cachedFault)!;
        Assert.Equal(0x0A00_0000u, firstDsisr);
        Assert.Equal(firstDsisr, cachedDsisr);
        Assert.Equal(0x0040_3000u, cpu.TranslateAddress(0x0040_3000, M2CpuAccessType.Read));

        LoadTlb(cpu, memory, 0x0040_3000, instruction: false, rpa: 0xFFFF_FFFF, way1: true);
        cpu.Msr = 0x10;
        Assert.Equal(0x0040_3000u, cpu.TranslateAddress(0x0040_3000, M2CpuAccessType.Write));
    }

    [Fact]
    public void ProtectionOnly_StateRestoreContinuesTlbHandlerIdentically()
    {
        static PowerPc602 CreateHandlerCpu(out M2Memory memory)
        {
            PowerPc602 cpu = CreateCpu(out memory);
            cpu.Spr[SprHid0] = 0x81;
            cpu.Sr[0] = 0x2000_0000; // Kp=1
            cpu.Spr[SprRpa] = 0xFFFF_FFFF;
            cpu.Msr = 0x10 | 0x0000_4000; // DR + PR
            cpu.Gpr[4] = 0x3000;
            memory.WriteUInt32(0x0000, DForm(0x20, 5, 4, 0)); // lwz r5,0(r4)
            memory.WriteUInt32(0x0004, DForm(0x20, 6, 4, 4)); // lwz r6,4(r4)
            memory.WriteUInt32(0x0008, 0x4800_0000); // b .
            memory.WriteUInt32(0x1100, XForm(0x153, 3, 0, 0) | SprBits(SprDmiss));
            memory.WriteUInt32(0x1104, XForm(0x3D2, 0, 0, 3)); // tlbld r3
            memory.WriteUInt32(0x1108, 0x4C00_0064); // rfi
            return cpu;
        }

        PowerPc602 original = CreateHandlerCpu(out M2Memory originalMemory);
        for (int i = 0; i < 8; i++)
        {
            original.Step();
        }

        var writer = new StateWriter();
        original.Save(writer);
        byte[] saved = writer.ToArray();
        PowerPc602 restored = CreateHandlerCpu(out M2Memory restoredMemory);
        restoredMemory.Load(originalMemory.Span);
        restored.Load(new StateReader(saved));
        for (int i = 0; i < 40; i++)
        {
            original.Step();
            restored.Step();
            var a = new StateWriter();
            var b = new StateWriter();
            original.Save(a);
            restored.Save(b);
            Assert.Equal(a.ToArray(), b.ToArray());
        }
    }

    [Fact]
    public void ProtectionOnly_BlockFetchGuardRevalidatesAfterTlbProtectionChange()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000; // Ks=1
        memory.WriteUInt32(0x3000, DForm(0x0E, 5, 5, 1)); // addi r5,r5,1
        memory.WriteUInt32(0x3004, 0x4BFF_FFFC); // b 0x3000
        memory.WriteUInt32(0x0400, 0x4800_0000); // b . (ISI vector)
        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xEFFF_FFFF, way1: false);
        cpu.Msr = 0x30; // IR + DR
        cpu.Pc = 0x3000;
        cpu.Gpr[5] = 0;

        cpu.RunCycles(60_000);
        Assert.True(cpu.Gpr[5] > 10_000);

        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xFFFF_FFFF, way1: false);
        cpu.Msr = 0x30;
        cpu.Pc = 0x3000;
        cpu.Gpr[5] = 0;
        cpu.RunCycles(8);

        Assert.Equal(0u, cpu.Gpr[5]);
        Assert.Equal(0x3000u, cpu.Srr0);
        Assert.Equal(0x0400u, cpu.Pc);
    }

    [Fact]
    public void ProtectionOnly_StateRoundTripsArchitecturalTlbAndTgpr()
    {
        PowerPc602 cpu = CreateCpu(out M2Memory memory);
        cpu.Spr[SprHid0] = 0x81;
        cpu.Sr[0] = 0x4000_0000;
        LoadTlb(cpu, memory, 0x3000, instruction: true, rpa: 0xEFFF_FFFF, way1: false);
        LoadTlb(cpu, memory, 0x3000, instruction: false, rpa: 0xFFFF_FFFF, way1: false);
        cpu.Msr = 0x10;
        cpu.Pc = 0;
        cpu.Gpr[3] = 0x1000;
        Execute(cpu, memory, DForm(0x20, 4, 3, 0)); // miss, activating TGPR

        var writer = new StateWriter();
        cpu.Save(writer);
        byte[] saved = writer.ToArray();

        PowerPc602 restored = CreateCpu(out M2Memory restoredMemory);
        restoredMemory.WriteUInt32(0, DForm(0x20, 4, 3, 0));
        restored.Load(new StateReader(saved));
        var second = new StateWriter();
        restored.Save(second);
        Assert.Equal(saved, second.ToArray());
        Assert.Equal(cpu.Gpr[3], restored.Gpr[3]);
        Assert.Equal(cpu.Msr, restored.Msr);

        restored.Msr = 0x10;
        restored.Sr[0] = 0x4000_0000;
        Assert.Equal(0x3000u, restored.TranslateAddress(0x3000, M2CpuAccessType.Read));
        restored.Pc = 0x3000;
        restoredMemory.WriteUInt32(0x3000, DForm(0x0E, 5, 0, 1));
        restored.Msr = 0x20;
        restored.Step();
        Assert.Equal(0x3004u, restored.Pc);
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

    private static void LoadTlb(
        PowerPc602 cpu,
        M2Memory memory,
        uint effectiveAddress,
        bool instruction,
        uint rpa,
        bool way1)
    {
        cpu.Msr = 0;
        cpu.Pc = 0;
        cpu.Gpr[3] = effectiveAddress;
        cpu.Spr[SprRpa] = rpa;
        cpu.Srr1 = way1 ? 0x0002_0000u : 0u;
        Execute(cpu, memory, XForm(instruction ? 0x3F2u : 0x3D2u, 0, 0, 3));
    }

    private static uint DForm(uint opcode, int rd, int ra, int simm)
    {
        return (opcode << 26) | ((uint)rd << 21) | ((uint)ra << 16) | ((uint)simm & 0xFFFFu);
    }

    private static uint XForm(uint xo, int rd, int ra, int rb)
    {
        return 0x7C00_0000u | ((uint)rd << 21) | ((uint)ra << 16) | ((uint)rb << 11) | ((xo << 1) & 0x7FEu);
    }

    private static uint SprBits(uint spr)
    {
        uint swapped = ((spr >> 5) | (spr << 5)) & 0x3FFu;
        return swapped << 11;
    }
}
