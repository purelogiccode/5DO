using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using FiveDo.Host.M2;
using FiveDo.M2.Cpu;

namespace FiveDo.M2.Benchmarks;

/// <summary>
/// Deterministic benchmarks for the pure C# 3DO M2 core.
/// </summary>
/// <remarks>
/// Synthetic workloads run without copyrighted media and cover the PowerPC 602
/// interpreter, Triangle Engine rasterization, and the complete machine tick loop.
/// Optional local-media modes measure Konami arcade boot/attract and scripted gameplay
/// timelines when the corresponding ROM ZIP/CHD and optional local save states are
/// available; missing default media skips cleanly. Media and states are never committed.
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
        bool timingsRequested = false;
        bool countersRequested = false;
        string? baselinePath = null;
        double threshold = 0.25;
        string? romZip = null;
        string? chdPath = null;
        string? mediaRoot = null;
        string? stateIn = null;
        string? stateOut = null;
        string? inputProfileName = null;
        ulong? durationMs = null;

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
                case "--timings":
                    timingsRequested = true;
                    break;
                case "--counters":
                    countersRequested = true;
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
                case "--media-root" when i + 1 < args.Length:
                    mediaRoot = args[++i];
                    break;
                case "--state-in" when i + 1 < args.Length:
                    stateIn = args[++i];
                    break;
                case "--state-out" when i + 1 < args.Length:
                    stateOut = args[++i];
                    break;
                case "--input-profile" when i + 1 < args.Length:
                    inputProfileName = args[++i];
                    break;
                case "--duration-ms" when i + 1 < args.Length:
                    durationMs = ParsePositiveUlong(args[++i], "--duration-ms");
                    break;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    return 2;
            }
        }

        if (string.Equals(mode, "polystars", StringComparison.OrdinalIgnoreCase))
        {
            mode = "polystar";
        }

        var hostInfo = M2BenchmarkHostInfo.Capture();
        var results = new List<M2BenchmarkResult>();
        try
        {
            bool localMode = IsLocalMode(mode);
            if (!localMode && (stateIn is not null || stateOut is not null || inputProfileName is not null || durationMs is not null))
            {
                throw new ArgumentException(
                    "--state-in, --state-out, --input-profile, and --duration-ms are only valid with local set modes (polystar, totlvice, btltryst, heatof11, evilngt, hellngt).");
            }

            if (durationMs is not null && frames > 0)
            {
                throw new ArgumentException("--frames and --duration-ms cannot be combined.");
            }

            if (localMode && stateIn is not null && warmupFrames > 0)
            {
                throw new ArgumentException("--warmup cannot be combined with --state-in.");
            }

            switch (mode)
            {
                case "cpu":
                    results.Add(RunCpuBenchmark(cycles, Math.Max(1, warmupFrames), countersRequested));
                    break;
                case "te":
                    results.Add(RunSolidTeBenchmark(frames > 0 ? frames : 60, warmupFrames >= 0 ? warmupFrames : 2));
                    results.Add(RunTexturedTeBenchmark(frames > 0 ? frames : 30, warmupFrames >= 0 ? warmupFrames : 1));
                    break;
                case "machine":
                    results.Add(RunMachineBenchmark(frames > 0 ? frames : 180, warmupFrames, render, timingsRequested, countersRequested));
                    break;
                case "all":
                    results.Add(RunCpuBenchmark(cycles, Math.Max(1, warmupFrames), countersRequested));
                    results.Add(RunSolidTeBenchmark(frames > 0 ? frames : 60, warmupFrames >= 0 ? warmupFrames : 2));
                    results.Add(RunTexturedTeBenchmark(frames > 0 ? frames : 30, warmupFrames >= 0 ? warmupFrames : 1));
                    results.Add(RunMachineBenchmark(frames > 0 ? frames : 180, warmupFrames, render, timingsRequested, countersRequested));
                    break;
                case "polystar":
                case "totlvice":
                case "btltryst":
                case "heatof11":
                case "evilngt":
                case "hellngt":
                    {
                        M2BenchmarkInputProfile? profile = M2BenchmarkInputProfile.Resolve(inputProfileName);
                        if (profile is not null && !string.Equals(profile.SetName, mode, StringComparison.Ordinal))
                        {
                            throw new ArgumentException(
                                $"Input profile '{profile.Name}' applies to set '{profile.SetName}', not '{mode}'.");
                        }

                        results.Add(RunLocalBenchmark(new LocalBenchmarkOptions
                        {
                            Set = mode,
                            Frames = frames,
                            DurationMs = durationMs,
                            WarmupFrames = warmupFrames,
                            Render = render,
                            RomZip = romZip,
                            Chd = chdPath,
                            MediaRoot = mediaRoot,
                            StateIn = stateIn,
                            StateOut = stateOut,
                            InputProfile = profile,
                            Timings = timingsRequested,
                            Counters = countersRequested,
                        }));
                        break;
                    }

                default:
                    Console.Error.WriteLine($"Unknown mode: {mode}");
                    return 2;
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or InvalidDataException or NotSupportedException)
        {
            Console.Error.WriteLine($"benchmark error: {exception.Message}");
            return 2;
        }

        var report = new M2BenchmarkReport { Ok = true, Host = hostInfo, Results = results };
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

    private static bool IsLocalMode(string mode)
    {
        return mode is "polystar" or "totlvice" or "btltryst" or "heatof11" or "evilngt" or "hellngt";
    }

    private static (string RomZip, string Chd) GetDefaultMedia(string set, string? mediaRoot)
    {
        string root = string.IsNullOrWhiteSpace(mediaRoot) ? @"G:\MAME" : mediaRoot;
        return set switch
        {
            "polystar" => (
                Path.Combine(root, "MAME Roms", "polystar.zip"),
                Path.Combine(root, "MAME CHDs", "polystar", "623jaa02.chd")),
            "totlvice" => (
                Path.Combine(root, "MAME Roms", "totlvice.zip"),
                Path.Combine(root, "MAME CHDs", "totlvice", "639eba01.chd")),
            "btltryst" => (
                Path.Combine(root, "MAME Roms", "btltryst.zip"),
                Path.Combine(root, "MAME CHDs", "btltryst", "636jac02.chd")),
            "heatof11" => (
                Path.Combine(root, "MAME Roms", "heatof11.zip"),
                Path.Combine(root, "MAME CHDs", "heatof11", "703eaa02.chd")),
            "evilngt" => (
                Path.Combine(root, "MAME Roms", "evilngt.zip"),
                Path.Combine(root, "MAME CHDs", "evilngt", "810uba02.chd")),
            "hellngt" => (
                Path.Combine(root, "MAME Roms", "hellngt.zip"),
                Path.Combine(root, "MAME CHDs", "evilngt", "810eaa02.chd")),
            _ => throw new ArgumentException(
                $"Unknown 3DO M2 set '{set}'. Known sets: polystar, totlvice, btltryst, heatof11, evilngt, hellngt.",
                nameof(set)),
        };
    }

    private static M2BenchmarkResult RunCpuBenchmark(ulong cycles, int warmupMillions, bool countersRequested)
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

        M2PerformanceCounters? counters = null;
        if (countersRequested)
        {
            counters = new M2PerformanceCounters();
            cpu.PerformanceCounters = counters.Cpu1;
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
        long instructions = cpu.InstructionsExecuted - instructionsStart;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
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
            Counters = counters,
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

    private static M2BenchmarkResult RunMachineBenchmark(int frames, int warmupFrames, bool render, bool timingsRequested, bool countersRequested)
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
        M2PerformanceCounters? counters = countersRequested ? machine.EnablePerformanceCounters() : null;
        M2PerformanceTimings? timings = timingsRequested ? machine.EnablePerformanceTimings() : null;
        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long instructions1Start = machine.Cpu1.InstructionsExecuted;
        long instructions2Start = machine.Cpu2.InstructionsExecuted;
        long startTimestamp = Stopwatch.GetTimestamp();
        machine.RunUntilTime(endTick);
        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        if (timings is not null)
        {
            machine.PerformanceTimings = null;
        }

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
            EmulatedMs = Round(emulatedMs, 3),
            Counters = counters,
            Timings = timings,
        };
    }

    private static M2BenchmarkResult RunLocalBenchmark(LocalBenchmarkOptions options)
    {
        (string defaultRomZip, string defaultChd) = GetDefaultMedia(options.Set, options.MediaRoot);
        string romZip = options.RomZip ?? defaultRomZip;
        string chd = options.Chd ?? defaultChd;
        string? missing = null;
        if (!File.Exists(romZip))
        {
            if (options.RomZip is not null)
            {
                throw new FileNotFoundException($"3DO M2 ROM ZIP was not found: {romZip}", romZip);
            }

            missing = romZip;
        }

        if (missing is null && !File.Exists(chd))
        {
            if (options.Chd is not null)
            {
                throw new FileNotFoundException($"3DO M2 disc image was not found: {chd}", chd);
            }

            missing = chd;
        }

        if (missing is not null)
        {
            return CreateSkippedResult(options, $"local media not found: {missing}");
        }

        if (options.StateIn is not null && !File.Exists(options.StateIn))
        {
            return CreateSkippedResult(options, $"local state not found: {options.StateIn}");
        }

        M2LoadedMedia media = M2MediaLoader.Load(romZip, chd, boardName: options.Set);
        using var session = new M2Session(media);
        M2Machine machine = session.Machine;
        M2InputState baseInput = machine.Input;
        if (options.StateIn is not null)
        {
            M2StateFile.Load(options.StateIn, machine);
        }

        var sink = new CountingFrameSink();
        if (options.Render)
        {
            machine.Vdu.FrameSink = sink;
        }

        int warmupFrames = Math.Max(0, options.WarmupFrames);
        if (warmupFrames > 0)
        {
            ulong warmupTarget = machine.Timing.FrameStartTick((ulong)warmupFrames);
            if (warmupTarget > machine.Scheduler.Time)
            {
                RunMachineWithProfile(machine, options.InputProfile, baseInput, warmupTarget);
            }
        }

        ulong startTick = machine.Scheduler.Time;
        ulong endTick;
        if (options.DurationMs is { } durationMs)
        {
            endTick = checked(startTick + M2Timing.FromMilliseconds(durationMs));
        }
        else
        {
            int frames = options.Frames > 0 ? options.Frames : 960;
            ulong startFrame = machine.Timing.FrameAt(startTick);
            endTick = machine.Timing.FrameStartTick(startFrame + (ulong)frames);
        }

        IReadOnlyList<M2InputSegment>? segments = null;
        if (options.InputProfile is { } profile)
        {
            segments = M2BenchmarkInputTimeline.Build(profile, baseInput, startTick, endTick);
        }

        M2PerformanceCounters? counters = options.Counters ? machine.EnablePerformanceCounters() : null;
        M2PerformanceTimings? timings = options.Timings ? machine.EnablePerformanceTimings() : null;
        long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
        long instructions1Start = machine.Cpu1.InstructionsExecuted;
        long instructions2Start = machine.Cpu2.InstructionsExecuted;
        long startTimestamp = Stopwatch.GetTimestamp();
        if (segments is not null)
        {
            foreach (M2InputSegment segment in segments)
            {
                machine.Input = segment.State;
                machine.RunUntilTime(segment.EndTick);
            }
        }
        else
        {
            machine.RunUntilTime(endTick);
        }

        long endTimestamp = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedStart;
        if (timings is not null)
        {
            machine.PerformanceTimings = null;
        }

        ulong actualEndTick = machine.Scheduler.Time;
        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds;
        double seconds = elapsedMs / 1000.0;
        double emulatedMs = (actualEndTick - startTick) * 1000.0 / M2Timing.TicksPerSecond;
        uint frameHash = options.Render ? 0u : ComputeFrameHash(machine);
        if (options.StateOut is not null)
        {
            string fullStatePath = Path.GetFullPath(options.StateOut);
            string? stateDirectory = Path.GetDirectoryName(fullStatePath);
            if (!string.IsNullOrEmpty(stateDirectory))
            {
                Directory.CreateDirectory(stateDirectory);
            }

            M2StateFile.Save(fullStatePath, machine);
        }

        long units;
        string unit;
        double msPerUnit;
        double unitsPerSecond;
        if (options.DurationMs is { } measuredDurationMs)
        {
            units = (long)measuredDurationMs;
            unit = "ms";
            msPerUnit = elapsedMs / measuredDurationMs;
            unitsPerSecond = measuredDurationMs / seconds;
        }
        else
        {
            int frames = options.Frames > 0 ? options.Frames : 960;
            units = frames;
            unit = "frame";
            msPerUnit = elapsedMs / frames;
            unitsPerSecond = frames / seconds;
        }

        return new M2BenchmarkResult
        {
            Mode = options.Set,
            Workload = BuildWorkloadName(options),
            ElapsedMs = Round(elapsedMs, 3),
            Units = units,
            Unit = unit,
            MsPerUnit = Round(msPerUnit, options.DurationMs is null ? 4 : 6),
            UnitsPerSecond = Round(unitsPerSecond, 2),
            AllocatedBytes = allocatedBytes,
            Instructions = (machine.Cpu1.InstructionsExecuted - instructions1Start) + (machine.Cpu2.InstructionsExecuted - instructions2Start),
            Cycles = (long)(actualEndTick - startTick),
            RealtimeRatio = Round((emulatedMs / 1000.0) / seconds, 4),
            RenderedFrames = options.Render ? sink.Count : null,
            Checksum = FormattableString.Invariant($"{machine.Cpu1.Pc:X8}:{machine.Cpu2.Pc:X8}:{frameHash:X8}"),
            StateIn = options.StateIn,
            StateOut = options.StateOut,
            InputProfile = options.InputProfile?.Name,
            EmulatedMs = Round(emulatedMs, 3),
            Counters = counters,
            Timings = timings,
        };
    }

    private static void RunMachineWithProfile(
        M2Machine machine,
        M2BenchmarkInputProfile? profile,
        M2InputState baseInput,
        ulong endTick)
    {
        if (profile is null)
        {
            machine.RunUntilTime(endTick);
            return;
        }

        ulong startTick = machine.Scheduler.Time;
        IReadOnlyList<M2InputSegment> segments = M2BenchmarkInputTimeline.Build(profile, baseInput, startTick, endTick);
        foreach (M2InputSegment segment in segments)
        {
            machine.Input = segment.State;
            machine.RunUntilTime(segment.EndTick);
        }
    }

    private static M2BenchmarkResult CreateSkippedResult(LocalBenchmarkOptions options, string reason)
    {
        return new M2BenchmarkResult
        {
            Mode = options.Set,
            Workload = BuildWorkloadName(options),
            Skipped = true,
            SkipReason = reason,
            StateIn = options.StateIn,
            StateOut = options.StateOut,
            InputProfile = options.InputProfile?.Name,
        };
    }

    private static string BuildWorkloadName(LocalBenchmarkOptions options)
    {
        string render = options.Render ? "render" : "headless";
        if (options.InputProfile is null && options.StateIn is null && options.DurationMs is null)
        {
            int defaultFrames = options.Frames > 0 ? options.Frames : 960;
            return FormattableString.Invariant($"local-boot-attract-{defaultFrames}f-{render}");
        }

        string scenario = options.InputProfile?.Name ?? "boot";
        string span = options.DurationMs is { } duration
            ? FormattableString.Invariant($"{duration}ms")
            : FormattableString.Invariant($"{(options.Frames > 0 ? options.Frames : 960)}f");
        string source = options.StateIn is null ? "boot" : "state";
        return FormattableString.Invariant($"local-{scenario}-{span}-{source}-{render}");
    }

    private static int CompareWithBaseline(string path, List<M2BenchmarkResult> current, double threshold)
    {
        var baseline = new Dictionary<string, BaselineEntry>(StringComparer.Ordinal);
        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(path)))
        {
            if (!document.RootElement.TryGetProperty("results", out JsonElement results) || results.ValueKind != JsonValueKind.Array)
            {
                Console.Error.WriteLine($"benchmark baseline: '{path}' has no results array.");
                return 2;
            }

            foreach (JsonElement element in results.EnumerateArray())
            {
                if (element.TryGetProperty("skipped", out JsonElement skipped) && skipped.ValueKind == JsonValueKind.True)
                {
                    continue;
                }

                string key = GetString(element, "mode") + "/" + GetString(element, "workload");
                double msPerUnit = GetNumber(element, "msPerUnit");
                if (msPerUnit > 0)
                {
                    baseline[key] = new BaselineEntry(msPerUnit, GetNullableString(element, "checksum"));
                }
            }
        }

        bool failed = false;
        int compared = 0;
        foreach (M2BenchmarkResult result in current)
        {
            if (result.Skipped == true)
            {
                continue;
            }

            compared++;
            string key = result.Mode + "/" + result.Workload;
            if (!baseline.TryGetValue(key, out BaselineEntry? expected))
            {
                Console.Error.WriteLine($"benchmark baseline: missing entry '{key}' in '{path}'.");
                failed = true;
                continue;
            }

            if (!string.IsNullOrEmpty(expected.Checksum)
                && !string.Equals(expected.Checksum, result.Checksum, StringComparison.Ordinal))
            {
                Console.Error.WriteLine(
                    $"benchmark baseline: checksum mismatch for '{key}': expected '{expected.Checksum}', got '{result.Checksum}'.");
                failed = true;
            }

            if (expected.MsPerUnit <= 0 || result.MsPerUnit <= 0)
            {
                Console.Error.WriteLine($"benchmark baseline: invalid timing for '{key}'.");
                failed = true;
                continue;
            }

            double ratio = result.MsPerUnit / expected.MsPerUnit;
            if (ratio > 1.0 + threshold)
            {
                Console.Error.WriteLine(
                    FormattableString.Invariant(
                        $"benchmark baseline: '{key}' regressed to {result.MsPerUnit:F4} ms/unit vs {expected.MsPerUnit:F4} ms/unit (ratio {ratio:F2})."));
                failed = true;
            }
        }

        if (!failed)
        {
            Console.Error.WriteLine(
                FormattableString.Invariant($"benchmark baseline: pass ({compared} compared, threshold {threshold * 100.0:F0}%)."));
        }

        return failed ? 3 : 0;
    }

    private static string GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static string? GetNullableString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static double GetNumber(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : 0;
    }

    private static void PrintResult(M2BenchmarkResult result)
    {
        if (result.Skipped == true)
        {
            Console.WriteLine($"skipped:     {result.Mode} / {result.Workload} ({result.SkipReason})");
            return;
        }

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

        if (result.Timings is { } timings)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"timings:     cpu1={timings.Cpu1Ms:F1}ms cpu2={timings.Cpu2Ms:F1}ms dspp={timings.DsppMs:F1}ms scheduler={timings.SchedulerMs:F1}ms"));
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

    private sealed class LocalBenchmarkOptions
    {
        public string Set { get; init; } = string.Empty;

        public int Frames { get; init; } = -1;

        public ulong? DurationMs { get; init; }

        public int WarmupFrames { get; init; } = -1;

        public bool Render { get; init; }

        public string? RomZip { get; init; }

        public string? Chd { get; init; }

        public string? MediaRoot { get; init; }

        public string? StateIn { get; init; }

        public string? StateOut { get; init; }

        public M2BenchmarkInputProfile? InputProfile { get; init; }

        public bool Timings { get; init; }

        public bool Counters { get; init; }
    }

    private sealed class BaselineEntry
    {
        public BaselineEntry(double msPerUnit, string? checksum)
        {
            MsPerUnit = msPerUnit;
            Checksum = checksum;
        }

        public double MsPerUnit { get; }

        public string? Checksum { get; }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Local", Justification = "Serialized by System.Text.Json.")]
    private sealed class M2BenchmarkReport
    {
        public bool Ok { get; init; }

        public M2BenchmarkHostInfo? Host { get; init; }

        public List<M2BenchmarkResult> Results { get; init; } = [];
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Local", Justification = "Serialized by System.Text.Json.")]
    private sealed class M2BenchmarkResult
    {
        public string Mode { get; init; } = string.Empty;

        public string Workload { get; init; } = string.Empty;

        public bool? Skipped { get; init; }

        public string? SkipReason { get; init; }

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

        public double? EmulatedMs { get; init; }

        public int? RenderedFrames { get; init; }

        public string? Checksum { get; init; }

        public string? StateIn { get; init; }

        public string? StateOut { get; init; }

        public string? InputProfile { get; init; }

        public M2PerformanceCounters? Counters { get; init; }

        public M2PerformanceTimings? Timings { get; init; }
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
