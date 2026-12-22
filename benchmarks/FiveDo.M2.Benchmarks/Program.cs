using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using FiveDo.Core;
using FiveDo.M2.Cpu;
using FiveDo.Storage;

namespace FiveDo.M2.Benchmarks;

/// <summary>
/// Deterministic benchmarks for the pure C# 3DO M2 core.
/// </summary>
/// <remarks>
/// Synthetic workloads run without copyrighted media and cover the PowerPC 602
/// interpreter, Triangle Engine rasterization, and the complete machine tick loop.
/// Optional local-media modes measure a real Konami arcade boot/attract path when
/// the corresponding ROM ZIP and CHD are available locally.
/// </remarks>
internal static class Program
{
    private const uint TeRamBase = 0x4000_0000;
    private const uint TeFramebufferAddress = 0x4060_0000;
    private const uint TeListAddress = 0x4070_0000;
    private const uint TeWidth = 640;
    private const uint TeHeight = 240;
    private const uint VertexNew = 0x0008_0000;
    private const uint VertexShaded = 0x0001_0000;
    private const uint VertexTextured = 0x0002_0000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static int Main(string[] args)
    {
        string mode = "all";
        int frames = -1;
        ulong cycles = 10_000_000;
        int warmupFrames = -1;
        bool json = false;
        bool render = false;
        string? baselinePath = null;
        double threshold = 0.25;
        string? romZip = null;
        string? chdPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--mode" when i + 1 < args.Length:
                    mode = args[++i].ToLowerInvariant();
                    break;
                case "--frames" when i + 1 < args.Length:
                    frames = ParseNonNegativeInt(args[++i], "--frames");
                    break;
                case "--cycles" when i + 1 < args.Length:
                    cycles = ParsePositiveUlong(args[++i], "--cycles");
                    break;
                case "--warmup" when i + 1 < args.Length:
                    warmupFrames = ParseNonNegativeInt(args[++i], "--warmup");
                    break;
                case "--json":
                    json = true;
                    break;
                case "--render":
                    render = true;
                    break;
                case "--baseline" when i + 1 < args.Length:
                    baselinePath = args[++i];
                    break;
                case "--threshold" when i + 1 < args.Length:
                    threshold = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    if (threshold <= 0)
                    {
                        Console.Error.WriteLine("--threshold must be positive.");
                        return 2;
                    }

                    break;
                case "--rom-zip" when i + 1 < args.Length:
                    romZip = args[++i];
                    break;
                case "--chd" when i + 1 < args.Length:
                    chdPath = args[++i];
                    break;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    return 2;
            }
        }

        var results = new List<M2BenchmarkResult>();
        try
        {
            switch (mode)
            {
                case "cpu":
                    results.Add(RunCpuBenchmark(cycles, Math.Max(1, warmupFrames)));
                    break;
                case "te":
                    results.Add(RunSolidTeBenchmark(frames > 0 ? frames : 60, warmupFrames >= 0 ? warmupFrames : 2));
                    results.Add(RunTexturedTeBenchmark(frames > 0 ? frames : 30, warmupFrames >= 0 ? warmupFrames : 1));
                    break;
                case "machine":
                    results.Add(RunMachineBenchmark(frames > 0 ? frames : 180, warmupFrames, render));
                    break;
                case "all":
                    results.Add(RunCpuBenchmark(cycles, Math.Max(1, warmupFrames)));
                    results.Add(RunSolidTeBenchmark(frames > 0 ? frames : 60, warmupFrames >= 0 ? warmupFrames : 2));
                    results.Add(RunTexturedTeBenchmark(frames > 0 ? frames : 30, warmupFrames >= 0 ? warmupFrames : 1));
                    results.Add(RunMachineBenchmark(frames > 0 ? frames : 180, warmupFrames, render));
                    break;
                case "polystar":
                case "polystars":
                    results.Add(RunLocalBenchmark("polystar", frames > 0 ? frames : 960, warmupFrames >= 0 ? warmupFrames : 0, render, romZip, chdPath));
                    break;
                case "totlvice":
                    results.Add(RunLocalBenchmark("totlvice", frames > 0 ? frames : 960, warmupFrames >= 0 ? warmupFrames : 0, render, romZip, chdPath));
                    break;
                default:
                    Console.Error.WriteLine($"Unknown mode: {mode}");
                    return 2;
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or InvalidDataException)
        {
            Console.Error.WriteLine($"benchmark error: {exception.Message}");
            return 2;
        }

        var report = new M2BenchmarkReport { Ok = true, Results = results };
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
        }
        else
        {
            foreach (M2BenchmarkResult result in results)
            {
                PrintResult(result);
            }
        }

        if (baselinePath is not null)
        {
            int compare = CompareWithBaseline(baselinePath, results, threshold);
            if (compare != 0)
            {
                return compare;
            }
        }

        return 0;
    }

    private static M2BenchmarkResult RunCpuBenchmark(ulong cycles, int warmupMillions)
    {
        var ram = new M2Memory(1 << 20);
        var bus = new M2Bus();
        bus.Map(0x4000_0000, (uint)ram.Size, ram, "benchmark-ram");
        uint[] program = BuildSyntheticProgram();
        for (int i = 0; i < program.Length; i++)
        {
            ram.WriteUInt32(0x1000 + ((uint)i * 4), program[i]);
        }

        var cpu = new PowerPc602(bus)
        {
            Pc = 0x4000_1000,
            Msr = 0,
        };
        ulong warmupCycles = (ulong)warmupMillions * 1_000_000ul;
        for (ulong i = 0; i < warmupCycles; i++)
        {
            cpu.StepCycle();
        }

        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long instructionsStart = cpu.InstructionsExecuted;
        ulong cyclesStart = cpu.CpuCycles;
        long startTimestamp = Stopwatch.GetTimestamp();
        for (ulong i = 0; i < cycles; i++)
        {
            cpu.StepCycle();
        }

        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
        long instructions = cpu.InstructionsExecuted - instructionsStart;
        double seconds = elapsedMs / 1000.0;
        return new M2BenchmarkResult
        {
            Mode = "cpu",
            Workload = "synthetic-ppc602-mix",
            ElapsedMs = Round(elapsedMs, 3),
            Units = (long)cycles,
            Unit = "cycle",
            MsPerUnit = Round(elapsedMs / cycles, 9),
            UnitsPerSecond = Round(cycles / seconds, 1),
            AllocatedBytes = allocatedBytes,
            Instructions = instructions,
            Cycles = (long)(cpu.CpuCycles - cyclesStart),
            Mips = Round(instructions / seconds / 1_000_000.0, 3),
            Checksum = FormattableString.Invariant($"{cpu.Pc:X8}:{cpu.Gpr[3]:X8}"),
        };
    }

    private static M2BenchmarkResult RunSolidTeBenchmark(int frames, int warmupFrames)
    {
        const int repeats = 60;
        const int triangles = 512;
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(8 * 1024 * 1024);
        var engine = new M2TriangleEngine(scheduler, ram);
        SetupSolidTe(engine);
        uint[] list = BuildTeGrid(triangles, shaded: true, textured: false);
        LoadTeList(ram, list);
        for (int i = 0; i < warmupFrames; i++)
        {
            RunTeFrame(engine, list.Length, repeats);
        }

        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long startTimestamp = Stopwatch.GetTimestamp();
        for (int i = 0; i < frames; i++)
        {
            RunTeFrame(engine, list.Length, repeats);
        }

        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
        double seconds = elapsedMs / 1000.0;
        return new M2BenchmarkResult
        {
            Mode = "te",
            Workload = "solid-shaded-30720tri-640x240",
            ElapsedMs = Round(elapsedMs, 3),
            Units = frames,
            Unit = "frame",
            MsPerUnit = Round(elapsedMs / frames, 4),
            UnitsPerSecond = Round(frames / seconds, 2),
            AllocatedBytes = allocatedBytes,
            Operations = (long)frames * repeats * triangles,
            Checksum = FormattableString.Invariant($"{HashFramebuffer(ram, 4):X16}"),
        };
    }

    private static M2BenchmarkResult RunTexturedTeBenchmark(int frames, int warmupFrames)
    {
        const int repeats = 8;
        const int triangles = 128;
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(8 * 1024 * 1024);
        var engine = new M2TriangleEngine(scheduler, ram);
        SetupTextureTe(engine, ram);
        uint[] list = BuildTeGrid(triangles, shaded: true, textured: true);
        LoadTeList(ram, list);
        for (int i = 0; i < warmupFrames; i++)
        {
            RunTeFrame(engine, list.Length, repeats);
        }

        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long startTimestamp = Stopwatch.GetTimestamp();
        for (int i = 0; i < frames; i++)
        {
            RunTeFrame(engine, list.Length, repeats);
        }

        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
        double seconds = elapsedMs / 1000.0;
        return new M2BenchmarkResult
        {
            Mode = "te",
            Workload = "textured-point-1024tri-640x240",
            ElapsedMs = Round(elapsedMs, 3),
            Units = frames,
            Unit = "frame",
            MsPerUnit = Round(elapsedMs / frames, 4),
            UnitsPerSecond = Round(frames / seconds, 2),
            AllocatedBytes = allocatedBytes,
            Operations = (long)frames * repeats * triangles,
            Checksum = FormattableString.Invariant($"{HashFramebuffer(ram, 4):X16}"),
        };
    }

    private static M2BenchmarkResult RunMachineBenchmark(int frames, int warmupFrames, bool render)
    {
        warmupFrames = Math.Max(0, warmupFrames);
        var bootRom = new byte[M2Constants.BootRomSize];
        uint[] program = BuildSyntheticProgram();
        WriteWords(bootRom.AsSpan(0x100), program);
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), bootRom);
        var sink = new CountingFrameSink();
        if (render)
        {
            machine.Vdu.FrameSink = sink;
        }

        ulong warmupTarget = machine.Timing.FrameStartTick((ulong)warmupFrames);
        if (warmupTarget > 0)
        {
            machine.RunUntilTime(warmupTarget);
        }

        ulong startTick = machine.Scheduler.Time;
        ulong endTick = machine.Timing.FrameStartTick((ulong)(warmupFrames + frames));
        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long instructions1Start = machine.Cpu1.InstructionsExecuted;
        long instructions2Start = machine.Cpu2.InstructionsExecuted;
        long startTimestamp = Stopwatch.GetTimestamp();
        machine.RunUntilTime(endTick);
        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
        double seconds = elapsedMs / 1000.0;
        double emulatedMs = (endTick - startTick) * 1000.0 / M2Timing.TicksPerSecond;
        return new M2BenchmarkResult
        {
            Mode = "machine",
            Workload = "synthetic-busy-loop",
            ElapsedMs = Round(elapsedMs, 3),
            Units = frames,
            Unit = "frame",
            MsPerUnit = Round(elapsedMs / frames, 4),
            UnitsPerSecond = Round(frames / seconds, 2),
            AllocatedBytes = allocatedBytes,
            Instructions = (machine.Cpu1.InstructionsExecuted - instructions1Start) + (machine.Cpu2.InstructionsExecuted - instructions2Start),
            Cycles = (long)(endTick - startTick),
            RealtimeRatio = Round((emulatedMs / 1000.0) / seconds, 4),
            RenderedFrames = sink.Count,
            Checksum = FormattableString.Invariant($"{machine.Cpu1.Pc:X8}:{machine.Cpu2.Pc:X8}:{machine.Scheduler.Time:X}"),
        };
    }

    private static M2BenchmarkResult RunLocalBenchmark(
        string set,
        int frames,
        int warmupFrames,
        bool render,
        string? romZipOverride,
        string? chdOverride)
    {
        string zipPath = romZipOverride ?? FormattableString.Invariant($@"G:\MAME\MAME Roms\{set}.zip");
        string chdPath = chdOverride ?? (set == "polystar"
            ? @"G:\MAME\MAME CHDs\polystar\623jaa02.chd"
            : @"G:\MAME\MAME CHDs\totlvice\639eba01.chd");
        if (!File.Exists(zipPath))
        {
            throw new FileNotFoundException($"Local ROM ZIP not found: {zipPath}");
        }

        if (!File.Exists(chdPath))
        {
            throw new FileNotFoundException($"Local CHD not found: {chdPath}");
        }

        byte[] bootRom = ReadZipEntry(zipPath, "623b01.8q");
        byte[] eeprom = ReadZipEntry(zipPath, "93c46.7k");
        byte[]? ymz = set == "totlvice" ? ReadZipEntry(zipPath, "639jaa02.bin") : null;
        using ITrackedDiscSource disc = (ITrackedDiscSource)DiscImageFactory.Open(chdPath, chdReadAheadHunks: 2);
        M2BoardConfig config = set == "polystar" ? M2BoardConfig.CreatePolystar() : M2BoardConfig.CreateTotalVice();
        var machine = new M2Machine(config, bootRom, eeprom, default, disc, ymz ?? []);
        var sink = new CountingFrameSink();
        if (render)
        {
            machine.Vdu.FrameSink = sink;
        }

        ulong warmupTarget = machine.Timing.FrameStartTick((ulong)warmupFrames);
        if (warmupTarget > 0)
        {
            machine.RunUntilTime(warmupTarget);
        }

        ulong startTick = machine.Scheduler.Time;
        ulong endTick = machine.Timing.FrameStartTick((ulong)(warmupFrames + frames));
        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long instructions1Start = machine.Cpu1.InstructionsExecuted;
        long instructions2Start = machine.Cpu2.InstructionsExecuted;
        long startTimestamp = Stopwatch.GetTimestamp();
        machine.RunUntilTime(endTick);
        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
        double seconds = elapsedMs / 1000.0;
        double emulatedMs = (endTick - startTick) * 1000.0 / M2Timing.TicksPerSecond;
        uint frameHash = render ? 0u : ComputeFrameHash(machine);
        return new M2BenchmarkResult
        {
            Mode = set,
            Workload = FormattableString.Invariant($"local-boot-attract-{frames}f-{(render ? "render" : "headless")}"),
            ElapsedMs = Round(elapsedMs, 3),
            Units = frames,
            Unit = "frame",
            MsPerUnit = Round(elapsedMs / frames, 4),
            UnitsPerSecond = Round(frames / seconds, 2),
            AllocatedBytes = allocatedBytes,
            Instructions = (machine.Cpu1.InstructionsExecuted - instructions1Start) + (machine.Cpu2.InstructionsExecuted - instructions2Start),
            Cycles = (long)(endTick - startTick),
            RealtimeRatio = Round((emulatedMs / 1000.0) / seconds, 4),
            RenderedFrames = render ? sink.Count : null,
            Checksum = FormattableString.Invariant($"{machine.Cpu1.Pc:X8}:{machine.Cpu2.Pc:X8}:{frameHash:X8}"),
        };
    }

    private static int CompareWithBaseline(string path, List<M2BenchmarkResult> current, double threshold)
    {
        var baseline = new Dictionary<string, double>(StringComparer.Ordinal);
        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(path)))
        {
            if (!document.RootElement.TryGetProperty("results", out JsonElement results) || results.ValueKind != JsonValueKind.Array)
            {
                Console.Error.WriteLine($"benchmark baseline: '{path}' has no results array.");
                return 2;
            }

            foreach (JsonElement element in results.EnumerateArray())
            {
                string key = GetString(element, "mode") + "/" + GetString(element, "workload");
                double msPerUnit = GetNumber(element, "msPerUnit");
                if (msPerUnit > 0)
                {
                    baseline[key] = msPerUnit;
                }
            }
        }

        bool failed = false;
        foreach (M2BenchmarkResult result in current)
        {
            string key = result.Mode + "/" + result.Workload;
            if (!baseline.TryGetValue(key, out double expected))
            {
                Console.Error.WriteLine($"benchmark baseline: missing entry '{key}' in '{path}'.");
                failed = true;
                continue;
            }

            double ratio = result.MsPerUnit / expected;
            if (ratio > 1.0 + threshold)
            {
                Console.Error.WriteLine(FormattableString.Invariant($"benchmark baseline: '{key}' regressed to {result.MsPerUnit:F4} ms/unit vs {expected:F4} ms/unit (ratio {ratio:F2})."));
                failed = true;
            }
        }

        if (!failed)
        {
            Console.Error.WriteLine(FormattableString.Invariant($"benchmark baseline: pass (threshold {threshold * 100.0:F0}%)."));
        }

        return failed ? 3 : 0;
    }

    private static string GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static double GetNumber(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : 0;
    }

    private static void PrintResult(M2BenchmarkResult result)
    {
        Console.WriteLine(FormattableString.Invariant($"benchmark:   {result.Mode} / {result.Workload}"));
        Console.WriteLine(FormattableString.Invariant($"elapsed:     {result.ElapsedMs:F3} ms ({result.Units} {result.Unit}, {result.MsPerUnit:F4} ms/{result.Unit}, {result.UnitsPerSecond:F1} {result.Unit}/s)"));
        if (result.Mips > 0)
        {
            Console.WriteLine(FormattableString.Invariant($"instructions: {result.Instructions} ({result.Mips:F2} MIPS)"));
        }
        else if (result.Instructions > 0)
        {
            Console.WriteLine(FormattableString.Invariant($"instructions: {result.Instructions}"));
        }

        if (result.RealtimeRatio is { } ratio)
        {
            Console.WriteLine(FormattableString.Invariant($"real-time:   {ratio:F3}x"));
        }

        if (result.Operations > 0)
        {
            Console.WriteLine(FormattableString.Invariant($"operations:  {result.Operations}"));
        }

        Console.WriteLine(FormattableString.Invariant($"allocated:   {result.AllocatedBytes} bytes"));
        Console.WriteLine(FormattableString.Invariant($"checksum:    {result.Checksum}"));
    }

    private static void SetupSolidTe(M2TriangleEngine engine)
    {
        engine.WriteUInt32(0x0000, 0x0000_003A);
        engine.WriteUInt32(0x8004, 1);
        engine.WriteUInt32(0x8008, 0x0F);
        engine.WriteUInt32(0x8018, 0x07FF_07FF);
        engine.WriteUInt32(0x8024, 1);
        engine.WriteUInt32(0x8028, TeFramebufferAddress);
        engine.WriteUInt32(0x802C, TeWidth);
    }

    private static void SetupTextureTe(M2TriangleEngine engine, M2Memory ram)
    {
        for (int i = 0; i < 16; i++)
        {
            uint b = (uint)((i * 17) & 0xFF);
            uint g = (uint)(((i * 37) + 40) & 0xFF);
            uint r = (uint)(((i * 53) + 90) & 0xFF);
            uint a = (uint)(0x40 + (i & 0x3F));
            uint word = ((uint)(i & 1) << 31) | (a << 24) | (r << 16) | (g << 8) | b;
            ram.WriteUInt32(0x701000 + ((uint)i * 4), word);
        }

        engine.WriteUInt32(0x6404, 0x200);
        engine.WriteUInt32(0x6424, 0x4070_1000);
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x6428, 64);
        engine.WriteUInt32(0x0014, 1);
        for (int i = 0; i < 64; i++)
        {
            byte value = (byte)((((i * 29) + (i * i * 7)) ^ 0x5A) & 0xFF);
            ram.WriteByte(0x702000 + (uint)i, value);
        }

        engine.WriteUInt32(0x6400, 4);
        engine.WriteUInt32(0x6404, 0x100);
        engine.WriteUInt32(0x6424, 0x4070_2000);
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x6428, 64);
        engine.WriteUInt32(0x0014, 1);
        SetupSolidTe(engine);
        engine.WriteUInt32(0x6400, 0);
        engine.WriteUInt32(0x6408, 0x2000);
        engine.WriteUInt32(0x640C, 0x0200);
        engine.WriteUInt32(0x6410, 0x8200);
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x642C, 0x0003_0003);
        engine.WriteUInt32(0x6430, 0x0003_0003);
        engine.WriteUInt32(0x643C, 0x0404);
        engine.WriteUInt32(0x6440, 0x7F00_0000);
        engine.WriteUInt32(0x6444, 0);
        engine.WriteUInt32(0x4000, 4);
        engine.WriteUInt32(0x0000, 0x38);
    }

    private static uint[] BuildTeGrid(int triangles, bool shaded, bool textured)
    {
        var words = new List<uint>();
        const int columns = 16;
        int rows = triangles / columns / 2;
        float cellWidth = TeWidth / (float)columns;
        float cellHeight = TeHeight / (float)rows;
        for (int cy = 0; cy < rows; cy++)
        {
            for (int cx = 0; cx < columns; cx++)
            {
                float x0 = cx * cellWidth + 1;
                float y0 = cy * cellHeight + 1;
                float x1 = (cx + 1) * cellWidth - 1;
                float y1 = (cy + 1) * cellHeight - 1;
                uint flags = VertexNew | (shaded ? VertexShaded : 0) | (textured ? VertexTextured : 0);
                AddTeTriangle(words, flags, [
                    (x0, y0, 0, 0), (x1, y0, 2, 0), (x0, y1, 0, 2),
                ], cx, cy);
                AddTeTriangle(words, flags | VertexNew, [
                    (x1, y0, 2, 0), (x1, y1, 2, 2), (x0, y1, 0, 2),
                ], cx + 7, cy + 3);
            }
        }

        return words.ToArray();
    }

    private static void AddTeTriangle(
        List<uint> words,
        uint flags,
        (float X, float Y, float U, float V)[] vertices,
        int colorSeedX,
        int colorSeedY)
    {
        words.Add(0x2000_0000u | flags | (uint)(vertices.Length - 1));
        for (int i = 0; i < vertices.Length; i++)
        {
            (float x, float y, float u, float v) = vertices[i];
            words.Add(BitConverter.SingleToUInt32Bits(x));
            words.Add(BitConverter.SingleToUInt32Bits(y));
            if ((flags & VertexShaded) != 0)
            {
                words.Add(BitConverter.SingleToUInt32Bits(((colorSeedX + i * 3) & 7) / 7.0f));
                words.Add(BitConverter.SingleToUInt32Bits(((colorSeedY + i * 5) & 7) / 7.0f));
                words.Add(BitConverter.SingleToUInt32Bits(((colorSeedX + colorSeedY + i) & 7) / 7.0f));
                words.Add(BitConverter.SingleToUInt32Bits(1.0f));
            }

            if ((flags & VertexTextured) != 0)
            {
                words.Add(BitConverter.SingleToUInt32Bits(u));
                words.Add(BitConverter.SingleToUInt32Bits(v));
            }
        }
    }

    private static void LoadTeList(M2Memory ram, uint[] list)
    {
        uint offset = TeListAddress - TeRamBase;
        for (int i = 0; i < list.Length; i++)
        {
            ram.WriteUInt32(offset + ((uint)i * 4), list[i]);
        }
    }

    private static void StartTeList(M2TriangleEngine engine, int wordCount)
    {
        engine.WriteUInt32(0x0008, TeListAddress);
        engine.WriteUInt32(0x0018, TeListAddress + ((uint)wordCount * 4));
        engine.WriteUInt32(0x100C, 0x0000_0020);
    }

    private static void RunTeFrame(M2TriangleEngine engine, int wordCount, int repeats)
    {
        for (int i = 0; i < repeats; i++)
        {
            StartTeList(engine, wordCount);
        }
    }

    private static ulong HashFramebuffer(M2Memory ram, int bytesPerPixel)
    {
        int length = (int)(TeWidth * TeHeight * (uint)bytesPerPixel);
        ReadOnlySpan<byte> framebuffer = ram.Span.Slice((int)(TeFramebufferAddress - TeRamBase), length);
        ulong hash = 14_695_981_039_346_656_037ul;
        foreach (byte value in framebuffer)
        {
            hash ^= value;
            hash *= 1_099_511_628_211ul;
        }

        return hash;
    }

    private static uint ComputeFrameHash(M2Machine machine)
    {
        M2RawFrame frame = machine.Vdu.RenderFrame(0);
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        uint hash = 2_166_136_261u;
        for (int y = 0; y < crop.Height; y++)
        {
            int row = ((crop.Y + y) * frame.Width) + crop.X;
            for (int x = 0; x < crop.Width; x++)
            {
                hash = unchecked((hash ^ pixels[row + x]) * 16_777_619u);
            }
        }

        return hash;
    }

    private static uint[] BuildSyntheticProgram()
    {
        var code = new List<uint>();
        code.Add(AddiUpper(1, 0, 0x4000)); // lis r1, 0x4000
        code.Add(Ori(1, 1, 0x2000)); // ori r1, r1, 0x2000
        code.Add(Addi(2, 0, 1)); // li r2, 1
        code.Add(Addi(3, 0, 0)); // li r3, 0
        int loopStart = code.Count;
        code.Add(XForm(0x1F, 0x10A, 3, 3, 2, false)); // add r3, r3, r2
        code.Add(StoreWord(3, 1, 0)); // stw r3, 0(r1)
        code.Add(LoadWord(4, 1, 0)); // lwz r4, 0(r1)
        code.Add(XForm(0x1F, 0x13C, 4, 4, 3, false)); // xor r4, r4, r3
        code.Add(RotateLeftWordImmediate(4, 4, 3, 0, 31, false)); // rlwinm r4, r4, 3, 0, 31
        code.Add(Compare(0, 4, 3)); // cmpw cr0, r4, r3
        code.Add(XForm(0x1F, 0x0EB, 5, 4, 2, false)); // mullw r5, r4, r2
        code.Add(Addi(2, 2, 1)); // addi r2, r2, 1
        code.Add(CompareImmediate(0, 2, 0)); // cmpwi cr0, r2, 0
        int branchIndex = code.Count;
        code.Add(BranchConditional(4, 2, (loopStart - branchIndex) * 4)); // bne loop
        int backIndex = code.Count;
        code.Add(Branch((loopStart - backIndex) * 4)); // b loop
        return code.ToArray();
    }

    private static void WriteWords(Span<byte> destination, uint[] words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(i * 4, 4), words[i]);
        }
    }

    private static uint Addi(int rd, int ra, short simm)
    {
        return (0x0Eu << 26) | ((uint)rd << 21) | ((uint)ra << 16) | unchecked((ushort)simm);
    }

    private static uint AddiUpper(int rd, int ra, ushort imm)
    {
        return (0x0Fu << 26) | ((uint)rd << 21) | ((uint)ra << 16) | imm;
    }

    private static uint Ori(int ra, int rs, ushort imm)
    {
        return (0x18u << 26) | ((uint)rs << 21) | ((uint)ra << 16) | imm;
    }

    private static uint LoadWord(int rd, int ra, short offset)
    {
        return (0x20u << 26) | ((uint)rd << 21) | ((uint)ra << 16) | unchecked((ushort)offset);
    }

    private static uint StoreWord(int rs, int ra, short offset)
    {
        return (0x24u << 26) | ((uint)rs << 21) | ((uint)ra << 16) | unchecked((ushort)offset);
    }

    private static uint XForm(uint opcode, uint xo, int rt, int ra, int rb, bool rc)
    {
        return (opcode << 26) | ((uint)rt << 21) | ((uint)ra << 16) | ((uint)rb << 11) | (xo << 1) | (rc ? 1u : 0u);
    }

    private static uint RotateLeftWordImmediate(int ra, int rs, int shift, int mb, int me, bool rc)
    {
        return (0x15u << 26) | ((uint)rs << 21) | ((uint)ra << 16) | ((uint)shift << 11) | ((uint)mb << 6) | ((uint)me << 1) | (rc ? 1u : 0u);
    }

    private static uint Compare(int crfd, int ra, int rb)
    {
        return (0x1Fu << 26) | ((uint)crfd << 23) | ((uint)ra << 16) | ((uint)rb << 11);
    }

    private static uint CompareImmediate(int crfd, int ra, short simm)
    {
        return (0x0Bu << 26) | ((uint)crfd << 23) | ((uint)ra << 16) | unchecked((ushort)simm);
    }

    private static uint BranchConditional(int bo, int bi, int offset)
    {
        return (0x10u << 26) | ((uint)bo << 21) | ((uint)bi << 16) | ((uint)offset & 0xFFFCu);
    }

    private static uint Branch(int offset)
    {
        return (0x12u << 26) | ((uint)offset & 0x03FF_FFFCu);
    }

    private static byte[] ReadZipEntry(string zipPath, string entryName)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry entry = archive.GetEntry(entryName) ?? throw new InvalidDataException($"Missing ZIP entry '{entryName}' in {zipPath}.");
        using Stream stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static int ParseNonNegativeInt(string text, string name)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < 0)
        {
            throw new ArgumentException($"{name} must be a non-negative integer.");
        }

        return value;
    }

    private static ulong ParsePositiveUlong(string text, string name)
    {
        if (!ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong value) || value == 0)
        {
            throw new ArgumentException($"{name} must be a positive integer.");
        }

        return value;
    }

    private static double Round(double value, int digits)
    {
        return Math.Round(value, digits, MidpointRounding.AwayFromZero);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Local", Justification = "Serialized by System.Text.Json.")]
    private sealed class M2BenchmarkReport
    {
        public bool Ok { get; init; }

        public List<M2BenchmarkResult> Results { get; init; } = [];
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Local", Justification = "Serialized by System.Text.Json.")]
    private sealed class M2BenchmarkResult
    {
        public string Mode { get; init; } = string.Empty;

        public string Workload { get; init; } = string.Empty;

        public double ElapsedMs { get; init; }

        public long Units { get; init; }

        public string Unit { get; init; } = string.Empty;

        public double MsPerUnit { get; init; }

        public double UnitsPerSecond { get; init; }

        public long AllocatedBytes { get; init; }

        public long Instructions { get; init; }

        public long Operations { get; init; }

        public long Cycles { get; init; }

        public double Mips { get; init; }

        public double? RealtimeRatio { get; init; }

        public int? RenderedFrames { get; init; }

        public string? Checksum { get; init; }
    }

    private sealed class CountingFrameSink : IM2FrameSink
    {
        public int Count { get; private set; }

        public void Submit(M2RawFrame frame)
        {
            Count++;
        }
    }
}
