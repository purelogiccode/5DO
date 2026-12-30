using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Cpu;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2BootTraceTests
{
    [Fact]
    public void Machine_PolystarBootsToIdleWithLocalMedia()
    {
        const string romZipPath = @"G:\MAME\MAME Roms\polystar.zip";
        const string chdPath = @"G:\MAME\MAME CHDs\polystar\623jaa02.chd";
        if (!File.Exists(romZipPath) || !File.Exists(chdPath))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(romZipPath, "623b01.8q");
        byte[]? eepromImage = TryReadZipEntry(romZipPath, "93c46.7k");
        if (bootRom is null || eepromImage is null)
        {
            return;
        }

        using ITrackedDiscSource disc = (ITrackedDiscSource)DiscImageFactory.Open(chdPath, null, false, chdReadAheadHunks: 2);
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), bootRom, eepromImage, default, disc);
        machine.RunMilliseconds(9000);

        Assert.InRange(machine.Cpu1.Pc, 0x40011590u, 0x400115A4u);
        Assert.NotEqual(0u, machine.Cpu1.Msr & 0x0004_0000u); // POW idle loop
        Assert.NotEqual(0u, machine.Cpu2.Msr & 0x0004_0000u);
        Assert.Equal(0x4758, machine.Eeprom.PeekWord(0));
        Assert.Equal("InReset", machine.Eeprom.StateName);
        Assert.True(machine.Cde.DmaTransferCount > 100_000ul);
        Assert.True(machine.Cr589.PacketCommandCount > 300ul);
        Assert.NotEqual(0u, machine.Dspp.DspxControl & 1u);
        Assert.InRange(machine.Dspp.OutputFifoCount, 0, 8);
        Assert.Equal(0x101u, machine.Dspp.DspxIntEnable);
        Assert.NotEqual(0u, machine.Dspp.ReadHostWord(0));
    }

    [Fact]
    public void Machine_HomeFz35sBiosBootsToWaitScreenWithLocalBios()
    {
        string? biosPath = null;
        if (File.Exists(@"J:\3DO_M2\3do_m2.zip"))
        {
            biosPath = @"J:\3DO_M2\3do_m2.zip";
        }
        else if (File.Exists(@"G:\MAME\MAME Roms\3do_m2.zip"))
        {
            biosPath = @"G:\MAME\MAME Roms\3do_m2.zip";
        }

        if (biosPath is null)
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(biosPath, "fz35_jpn.bin");
        if (bootRom is null)
        {
            return;
        }

        var machine = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom);
        machine.RunMilliseconds(2000);
        Assert.Equal(M2RasterPreset.HomeNtsc, machine.Timing.Preset);
        Assert.Equal(33_333_333u, machine.Ram.ReadUInt32(0x2010));
        Assert.Equal(66_666_667u, machine.Ram.ReadUInt32(0x2014));
        Assert.Equal(8_333_333u, machine.Ram.ReadUInt32(0x2018));
        Assert.Equal(8u * 1024 * 1024, machine.Ram.ReadUInt32(0x2020));
        Assert.InRange(machine.Cpu1.Pc, 0x2000_0000u, 0x200F_FFFFu);

        M2RawFrame frame = machine.Vdu.RenderFrame(0);
        Assert.Equal(768, frame.Width);
        Assert.Equal(262, frame.Height);
        Assert.Equal(M2PixelFormat.Bgra8888, frame.PixelFormat);
        Assert.Equal(new M2FrameCrop(112, 18, 640, 240), frame.Crop!.Value);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        int nonBlack = 0;
        for (int y = 18; y < 258; y++)
        {
            int row = y * 768;
            for (int x = 112; x < 752; x++)
            {
                if (pixels[row + x] != 0xFF00_0000u)
                {
                    nonBlack++;
                }
            }
        }

        Assert.InRange(nonBlack, 700, 900);

        M2RawFrame interlaced = machine.Vdu.RenderInterlacedFrame(1);
        Assert.Equal(768, interlaced.Width);
        Assert.Equal(524, interlaced.Height);
        Assert.Equal(new M2FrameCrop(112, 36, 640, 480), interlaced.Crop!.Value);
        Span<uint> interlacedPixels = MemoryMarshal.Cast<byte, uint>(interlaced.Pixels.Span);
        int interlacedNonBlack = 0;
        int differingPairs = 0;
        for (int y = 36; y < 516; y += 2)
        {
            int row = y * 768;
            int nextRow = (y + 1) * 768;
            for (int x = 112; x < 752; x++)
            {
                if (interlacedPixels[row + x] != 0xFF00_0000u)
                {
                    interlacedNonBlack++;
                }

                if (interlacedPixels[nextRow + x] != 0xFF00_0000u)
                {
                    interlacedNonBlack++;
                }

                if (interlacedPixels[row + x] != interlacedPixels[nextRow + x])
                {
                    differingPairs++;
                }
            }
        }

        Assert.InRange(interlacedNonBlack, 1200, 2000);
        Assert.True(differingPairs > 0);
    }

    [Fact]
    public void Machine_HomeFz35sBiosBootsSignedPrototypeDiscToBannerWithLocalMedia()
    {
        const string isoPath = @"J:\3DO_M2\ponponland.iso";
        if (!File.Exists(isoPath))
        {
            return;
        }

        string? biosPath = File.Exists(@"J:\3DO_M2\3do_m2.zip")
            ? @"J:\3DO_M2\3do_m2.zip"
            : File.Exists(@"G:\MAME\MAME Roms\3do_m2.zip") ? @"G:\MAME\MAME Roms\3do_m2.zip" : null;
        if (biosPath is null)
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(biosPath, "fz35_jpn.bin");
        if (bootRom is null)
        {
            return;
        }

        using IDiscSource rawDisc = DiscImageFactory.Open(isoPath, chdReadAheadHunks: 2);
        using var disc = new SingleDataTrackDisc(rawDisc);
        var machine = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: disc);
        machine.RunMilliseconds(10000);

        M2RawFrame frame = machine.Vdu.RenderFrame(0);
        Assert.Equal(768, frame.Width);
        Assert.Equal(262, frame.Height);
        Assert.Equal(new M2FrameCrop(112, 18, 640, 240), frame.Crop!.Value);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        int nonBlack = 0;
        for (int y = 18; y < 258; y++)
        {
            int row = y * 768;
            for (int x = 112; x < 752; x++)
            {
                if (pixels[row + x] != 0xFF00_0000u)
                {
                    nonBlack++;
                }
            }
        }

        Assert.InRange(nonBlack, 100_000, 640 * 240);

        M2RawFrame interlaced = machine.Vdu.RenderInterlacedFrame(1);
        Assert.Equal(768, interlaced.Width);
        Assert.Equal(524, interlaced.Height);
        Assert.Equal(new M2FrameCrop(112, 36, 640, 480), interlaced.Crop!.Value);
        Span<uint> interlacedPixels = MemoryMarshal.Cast<byte, uint>(interlaced.Pixels.Span);
        int interlacedNonBlack = 0;
        for (int y = 36; y < 516; y++)
        {
            int row = y * 768;
            for (int x = 112; x < 752; x++)
            {
                if (interlacedPixels[row + x] != 0xFF00_0000u)
                {
                    interlacedNonBlack++;
                }
            }
        }

        Assert.InRange(interlacedNonBlack, 250_000, 640 * 480);
        Assert.True(machine.CtrlPort.DmaTransferCount > 100);

        machine.Input = new M2InputState
        {
            StartMask = 1,
            Player1 = new M2PlayerInput { Buttons = 0x0005, StickX = 1 },
        };
        machine.RunMilliseconds(500);
        machine.Input = new M2InputState();
        machine.RunMilliseconds(1500);
        M2RawFrame nextScene = machine.Vdu.RenderFrame(0);
        Span<uint> nextPixels = MemoryMarshal.Cast<byte, uint>(nextScene.Pixels.Span);
        int nextNonBlack = 0;
        for (int y = 18; y < 258; y++)
        {
            int row = y * 768;
            for (int x = 112; x < 752; x++)
            {
                if (nextPixels[row + x] != 0xFF00_0000u)
                {
                    nextNonBlack++;
                }
            }
        }

        Assert.InRange(nextNonBlack, 140_000, 640 * 240);
    }

    [Fact]
    public void HomePrototypeIsos_MountWithOperaFileSystem()
    {
        const string multimegaPath = @"J:\3DO_M2\multimega.iso";
        const string ponponlandPath = @"J:\3DO_M2\ponponland.iso";
        if (!File.Exists(multimegaPath) || !File.Exists(ponponlandPath))
        {
            return;
        }

        using IDiscSource multimega = DiscImageFactory.Open(multimegaPath);
        OperaFileSystem multimegaFs = OperaFileSystem.Mount(multimega);
        Assert.Equal("CD-ROM", multimegaFs.Label);
        Assert.True(multimegaFs.Entries.Count >= 300);
        Assert.Contains(multimegaFs.Entries, e => string.Equals(e.Path, @"\LaunchMe.m2", StringComparison.Ordinal) && !e.IsDirectory && e.Size == 32305);
        Assert.Contains(multimegaFs.Entries, e => string.Equals(e.Path, @"\System\Audio\aiff\sinewave.aiff", StringComparison.Ordinal) && !e.IsDirectory);

        using IDiscSource ponponland = DiscImageFactory.Open(ponponlandPath);
        OperaFileSystem ponponlandFs = OperaFileSystem.Mount(ponponland);
        Assert.Equal("CD-ROM", ponponlandFs.Label);
        Assert.True(ponponlandFs.Entries.Count >= 1000);
        Assert.Contains(ponponlandFs.Entries, e => string.Equals(e.Path, @"\LaunchMe.m2", StringComparison.Ordinal) && !e.IsDirectory && e.Size == 2_093_955);
        Assert.Contains(ponponlandFs.Entries, e => string.Equals(e.Path, @"\System.m2\Audio\dsp\add.dsp", StringComparison.Ordinal) && !e.IsDirectory);
    }

    [Fact]
    public void Machine_PolystarRendersBootPatternWithLocalMedia()
    {
        const string romZipPath = @"G:\MAME\MAME Roms\polystar.zip";
        const string chdPath = @"G:\MAME\MAME CHDs\polystar\623jaa02.chd";
        if (!File.Exists(romZipPath) || !File.Exists(chdPath))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(romZipPath, "623b01.8q");
        byte[]? eepromImage = TryReadZipEntry(romZipPath, "93c46.7k");
        if (bootRom is null || eepromImage is null)
        {
            return;
        }

        using ITrackedDiscSource disc = (ITrackedDiscSource)DiscImageFactory.Open(chdPath, null, false, chdReadAheadHunks: 2);
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), bootRom, eepromImage, default, disc);
        machine.RunMilliseconds(500);
        M2RawFrame frame = machine.Vdu.RenderFrame(0);

        Assert.Equal(768, frame.Width);
        Assert.Equal(262, frame.Height);
        Assert.Equal(M2PixelFormat.Bgra8888, frame.PixelFormat);
        Assert.Equal(new M2FrameCrop(126, 20, 640, 240), frame.Crop!.Value);
        Assert.Equal(0x0FC1_4000u, machine.Vdu.Avdi);
        Assert.Equal(0u, machine.Vdu.Vdli);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        int nonBlack = 0;
        for (int y = 20; y < 260; y++)
        {
            int row = y * 768;
            for (int x = 126; x < 766; x++)
            {
                if (pixels[row + x] != 0xFF00_0000u)
                {
                    nonBlack++;
                }
            }
        }

        Assert.True(nonBlack > 100_000);
    }

    [Fact]
    public void PowerPc602_ReplaysPolystarCpu1BootTrace()
    {
        string? repoRoot = FindRepoRoot();
        if (repoRoot is null)
        {
            return;
        }

        string tracePath = Path.Combine(repoRoot, "artifacts", "m2-oracle", "regs", "ppc1_10ms.tr");
        if (!File.Exists(tracePath))
        {
            return;
        }

        byte[]? bootRom = TryReadBootRom();
        if (bootRom is null)
        {
            return;
        }

        var bus = CreatePolystarBus(bootRom, cpuId: 0x4000_0000, out M2Memory ram);
        var cpu = new PowerPc602(bus);
        cpu.Step();
        Assert.Equal(0xFFF0_0104u, cpu.Pc);

        int index = 0;
        foreach (TraceState expected in ReadTrace(tracePath))
        {
            if (index >= 700_000)
            {
                break;
            }

            AssertStateMatches(cpu, expected, index);
            if ((cpu.Msr & 0x0004_0000u) != 0)
            {
                // MAME 0.289 (the local oracle) executes the MSR[POW] idle loop while
                // the pinned reference tree sleeps until an interrupt; stop at the
                // first sleep state so the replay validates everything before it.
                break;
            }

            cpu.Step();
            index++;
        }

        Assert.True(index > 0);
        string ramDumpPath = Path.Combine(repoRoot, "artifacts", "m2-oracle", "regs", "polystar_ram_10ms.bin");
        if (File.Exists(ramDumpPath))
        {
            byte[] expectedRam = File.ReadAllBytes(ramDumpPath);
            ReadOnlySpan<byte> actualRam = ram.Span;
            for (int offset = 0; offset < expectedRam.Length; offset++)
            {
                if (expectedRam[offset] != actualRam[offset])
                {
                    Assert.Fail(FormattableString.Invariant(
                        $"RAM mismatch at offset 0x{offset:X8}: expected 0x{expectedRam[offset]:X2}, actual 0x{actualRam[offset]:X2}."));
                }
            }
        }
    }

    [Fact]
    public void PowerPc602_ReplaysPolystarCpu2BootTrace()
    {
        string? repoRoot = FindRepoRoot();
        if (repoRoot is null)
        {
            return;
        }

        string tracePath = Path.Combine(repoRoot, "artifacts", "m2-oracle", "regs", "ppc2_10ms.tr");
        if (!File.Exists(tracePath))
        {
            return;
        }

        byte[]? bootRom = TryReadBootRom();
        if (bootRom is null)
        {
            return;
        }

        var bus = CreatePolystarBus(bootRom, cpuId: 0xC000_0000, out _);
        var cpu = new PowerPc602(bus);
        cpu.Step();
        Assert.Equal(0xFFF0_0104u, cpu.Pc);

        int index = 0;
        foreach (TraceState expected in ReadTrace(tracePath))
        {
            if (index >= 700_000)
            {
                break;
            }

            AssertStateMatches(cpu, expected, index);
            if ((cpu.Msr & 0x0004_0000u) != 0)
            {
                // Local MAME 0.289 runs through the POW idle loop; our core follows the
                // pinned reference and sleeps until an interrupt.
                break;
            }

            cpu.Step();
            index++;
        }

        Assert.True(index > 0);
    }

    private static void AssertStateMatches(PowerPc602 cpu, TraceState expected, int index)
    {
        Assert.Equal(expected.Pc, cpu.Pc);
        Assert.True(expected.Msr == cpu.Msr, FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: MSR expected 0x{expected.Msr:X8}, actual 0x{cpu.Msr:X8}."));
        Assert.True((expected.Cr & 0xEEEE_EEEEu) == (cpu.Cr & 0xEEEE_EEEEu), FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: CR expected 0x{expected.Cr:X8}, actual 0x{cpu.Cr:X8}."));
        // MAME's DRC omits dead XER[CA]/XER[OV]/XER[SO] updates; compare the count field
        // and let observable PC/GPR/CR behavior catch live flag dependencies.
        Assert.True((expected.Xer & 0x1FFF_FFFFu) == (cpu.Xer & 0x1FFF_FFFFu), FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: XER expected 0x{expected.Xer:X8}, actual 0x{cpu.Xer:X8}."));
        Assert.True(expected.Fpscr == cpu.Fpscr, FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: FPSCR expected 0x{expected.Fpscr:X8}, actual 0x{cpu.Fpscr:X8}."));
        Assert.True(expected.Lr == cpu.Lr, FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: LR expected 0x{expected.Lr:X8}, actual 0x{cpu.Lr:X8}."));
        Assert.True(expected.Ctr == cpu.Ctr, FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: CTR expected 0x{expected.Ctr:X8}, actual 0x{cpu.Ctr:X8}."));
        Assert.True(expected.Srr0 == cpu.Srr0, FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: SRR0 expected 0x{expected.Srr0:X8}, actual 0x{cpu.Srr0:X8}."));
        Assert.True(expected.Srr1 == cpu.Srr1, FormattableString.Invariant($"Trace entry {index} at PC 0x{expected.Pc:X8}: SRR1 expected 0x{expected.Srr1:X8}, actual 0x{cpu.Srr1:X8}."));
        Assert.Equal(expected.Sprg0, cpu.Spr[0x110]);
        Assert.Equal(expected.Sprg1, cpu.Spr[0x111]);
        Assert.Equal(expected.Sprg2, cpu.Spr[0x112]);
        Assert.Equal(expected.Sprg3, cpu.Spr[0x113]);
        for (int register = 0; register < 32; register++)
        {
            Assert.True(
                expected.Gpr[register] == cpu.Gpr[register],
                FormattableString.Invariant(
                    $"Trace entry {index} at PC 0x{expected.Pc:X8}: R{register} expected 0x{expected.Gpr[register]:X8}, actual 0x{cpu.Gpr[register]:X8}."));
        }
    }

    private static M2Bus CreatePolystarBus(byte[] bootRom, uint cpuId, out M2Memory ram)
    {
        var bus = new M2Bus();
        var rom = new M2Memory(bootRom.Length);
        rom.Load(bootRom);
        bus.Map(0x2000_0000, 0x0020_0000, rom, "boot-rom");
        bus.Map(0xFFF0_0000, 0x0010_0000, rom, "boot-rom-mirror");
        ram = new M2Memory(0x0080_0000);
        bus.Map(0x4000_0000, 0x0080_0000, ram, "main-ram");
        var bda = new M2Memory(0x0009_0000);
        bda.WriteUInt32(0x0001_0000, 0x0000_4800);
        bus.Map(0x0001_0000, 0x0009_0000, bda, "bda-stub");
        bus.Map(0x1000_0000, 0x0001_0000, new ConstantDevice(cpuId), "cpuid");
        bus.Map(0x0400_0000, 0x0100_0000, new CdeStub(), "cde-stub");
        return bus;
    }

    private static byte[]? TryReadBootRom()
    {
        return TryReadZipEntry(@"G:\MAME\MAME Roms\polystar.zip", "623b01.8q");
    }

    private sealed class SingleDataTrackDisc : ITrackedDiscSource
    {
        private readonly IDiscSource _inner;

        public SingleDataTrackDisc(IDiscSource inner)
        {
            _inner = inner;
            Tracks = [new DiscTrack(1, DiscTrackKind.Data, 0, inner.SectorCount, inner.SectorSize)];
        }

        public IReadOnlyList<DiscTrack> Tracks { get; }

        public int TotalSectorCount => _inner.SectorCount;

        public int SectorCount => _inner.SectorCount;

        public int SectorSize => _inner.SectorSize;

        public void ReadSector(int lba, Span<byte> destination)
        {
            _inner.ReadSector(lba, destination);
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            _inner.ReadSector(lba, destination[..2048]);
            return 2048;
        }

        public void Dispose()
        {
            _inner.Dispose();
        }
    }

    private static byte[]? TryReadZipEntry(string zipPath, string entryName)
    {
        if (!File.Exists(zipPath))
        {
            return null;
        }

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? entry = archive.GetEntry(entryName);
        if (entry is null)
        {
            return null;
        }

        using Stream stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static IEnumerable<TraceState> ReadTrace(string path)
    {
        using var reader = new StreamReader(path);
        string? line;
        TraceState? previous = null;
        while ((line = reader.ReadLine()) is not null)
        {
            if (!line.StartsWith("PC=", StringComparison.Ordinal))
            {
                continue;
            }

            TraceState state = ParseTraceLine(line);
            if (previous is null || !StatesEqual(previous, state))
            {
                previous = state;
                yield return state;
            }
        }
    }

    private static bool StatesEqual(TraceState a, TraceState b)
    {
        if (a.Pc != b.Pc || a.Cr != b.Cr || a.Lr != b.Lr || a.Ctr != b.Ctr || a.Xer != b.Xer
            || a.Msr != b.Msr || a.Srr0 != b.Srr0 || a.Srr1 != b.Srr1
            || a.Sprg0 != b.Sprg0 || a.Sprg1 != b.Sprg1 || a.Sprg2 != b.Sprg2 || a.Sprg3 != b.Sprg3
            || a.Fpscr != b.Fpscr)
        {
            return false;
        }

        for (int i = 0; i < 32; i++)
        {
            if (a.Gpr[i] != b.Gpr[i])
            {
                return false;
            }
        }

        return true;
    }

    private static TraceState ParseTraceLine(string line)
    {
        var values = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (string token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = token.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            values[token[..equals]] = uint.Parse(
                token[(equals + 1)..],
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture);
        }

        uint[] gpr = new uint[32];
        for (int i = 0; i < 32; i++)
        {
            gpr[i] = values[FormattableString.Invariant($"R{i}")];
        }

        return new TraceState(
            values["PC"],
            gpr,
            values["CR"],
            values["LR"],
            values["CTR"],
            values["XER"],
            values["MSR"],
            values["SRR0"],
            values["SRR1"],
            values["SPRG0"],
            values["SPRG1"],
            values["SPRG2"],
            values["SPRG3"],
            values["FPSCR"]);
    }

    private static string? FindRepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "5DO.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private sealed class ConstantDevice : IM2BusDevice
    {
        private readonly uint _value;

        public ConstantDevice(uint value)
        {
            _value = value;
        }

        public byte ReadByte(uint offset) => (byte)(_value >> 24);

        public ushort ReadUInt16(uint offset) => (ushort)(_value >> 16);

        public uint ReadUInt32(uint offset) => _value;

        public ulong ReadUInt64(uint offset) => _value;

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

    private sealed class CdeStub : IM2BusDevice
    {
        private readonly byte[] _data = new byte[0x0100_0000];

        public CdeStub()
        {
            // CDE_BBLOCK_EN reads as 0x10000000 on reset in the Polystars boot path.
            WriteUInt32(0x18, 0x1000_0000);
            WriteUInt32(0x208, 1);
        }

        public byte ReadByte(uint offset) => _data[checked((int)offset)];

        public ushort ReadUInt16(uint offset) => (ushort)((ReadByte(offset) << 8) | ReadByte(offset + 1));

        public uint ReadUInt32(uint offset)
        {
            return ((uint)ReadByte(offset) << 24)
                | ((uint)ReadByte(offset + 1) << 16)
                | ((uint)ReadByte(offset + 2) << 8)
                | ReadByte(offset + 3);
        }

        public ulong ReadUInt64(uint offset)
        {
            return ((ulong)ReadUInt32(offset) << 32) | ReadUInt32(offset + 4);
        }

        public void WriteByte(uint offset, byte value) => _data[checked((int)offset)] = value;

        public void WriteUInt16(uint offset, ushort value)
        {
            WriteByte(offset, (byte)(value >> 8));
            WriteByte(offset + 1, (byte)value);
        }

        public void WriteUInt32(uint offset, uint value)
        {
            WriteByte(offset, (byte)(value >> 24));
            WriteByte(offset + 1, (byte)(value >> 16));
            WriteByte(offset + 2, (byte)(value >> 8));
            WriteByte(offset + 3, (byte)value);
        }

        public void WriteUInt64(uint offset, ulong value)
        {
            WriteUInt32(offset, (uint)(value >> 32));
            WriteUInt32(offset + 4, (uint)value);
        }
    }

    private sealed record TraceState(
        uint Pc,
        uint[] Gpr,
        uint Cr,
        uint Lr,
        uint Ctr,
        uint Xer,
        uint Msr,
        uint Srr0,
        uint Srr1,
        uint Sprg0,
        uint Sprg1,
        uint Sprg2,
        uint Sprg3,
        uint Fpscr);
}
