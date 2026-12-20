using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Audio;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Host.Debugging;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Madam;
using FiveDo.Platform;
using FiveDo.Storage;
using FiveDo.Video;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class BenchCommand
{
    public static int Run(string[] args)
    {
        ParsedOptions options = Parse(args);
        var frames = options.GetInt("--frames", 600);
        EmulationProfile profile = ParseEmulationProfile(options.Get("--profile"));
        EmulatorTuning profileTuning = EmulationProfiles.Apply(profile);
        EmulatorTuning tuning = profileTuning with
        {
            ArmClock = ParseCpuClock(options.Get("--cpu-clock"), profileTuning.ArmClock),
            MemoryConfiguration = ParseMemoryConfiguration(
                options.Get("--memory"),
                profileTuning.MemoryConfiguration),
            SwiHle = HasFlag(args, "--swi-hle") || profileTuning.SwiHle,
        };
        FiveDoMachine machine = CreateSyntheticMachine(tuning);
        machine.RunFrames(10);

        var stopwatch = Stopwatch.StartNew();
        machine.RunFrames(frames);
        stopwatch.Stop();

        double? snapshotCaptureMilliseconds = null;
        double? snapshotRestoreMilliseconds = null;
        int? snapshotBytes = null;
        if (HasFlag(args, "--latency"))
        {
            const int iterations = 120;
            var snapshot = new MachineStateSnapshot();
            snapshot.Capture(machine);
            var snapshotClock = Stopwatch.StartNew();
            for (var i = 0; i < iterations; i++)
            {
                snapshot.Capture(machine);
            }

            snapshotCaptureMilliseconds = snapshotClock.Elapsed.TotalMilliseconds / iterations;
            snapshotClock.Restart();
            for (var i = 0; i < iterations; i++)
            {
                snapshot.Restore(machine);
            }

            snapshotRestoreMilliseconds = snapshotClock.Elapsed.TotalMilliseconds / iterations;
            snapshotBytes = snapshot.Length;
        }

        var seconds = stopwatch.Elapsed.TotalSeconds;
        var result = new CliBenchResult(
            Ok: true,
            Frames: frames,
            Seconds: seconds,
            FramesPerSecond: seconds > 0 ? frames / seconds : 0,
            CyclesPerFrame: machine.LastFrameCycles,
            Instructions: machine.Cpu.InstructionsExecuted,
            FrameHash: FrameHash(machine),
            Profile: EmulationProfiles.Detect(machine.Tuning).ToString(),
            ArmTiming: machine.Tuning.ArmTiming.ToString(),
            ClioTimers: machine.Tuning.ClioTimers.ToString(),
            CelTiming: machine.Tuning.CelTiming.ToString(),
            CdromTiming: machine.Tuning.CdromTiming.ToString(),
            CpuClock: machine.Tuning.ArmClock,
            Memory: MemoryLayout.FormatCode(machine.Memory.Layout.Configuration),
            SwiHle: machine.Tuning.SwiHle,
            SwiHleInstructions: machine.Cpu.SwiHleInstructions,
            SnapshotCaptureMilliseconds: snapshotCaptureMilliseconds,
            SnapshotRestoreMilliseconds: snapshotRestoreMilliseconds,
            SnapshotBytes: snapshotBytes);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBenchResult));
        }
        else
        {
            Console.WriteLine($"profile:     {result.Profile}");
            Console.WriteLine($"arm timing:  {result.ArmTiming}");
            Console.WriteLine($"clio timers: {result.ClioTimers}");
            Console.WriteLine($"cel timing:  {result.CelTiming}");
            Console.WriteLine($"cd timing:   {result.CdromTiming}");
            Console.WriteLine($"cpu clock:   {result.CpuClock / 1_000_000.0:0.###} MHz");
            Console.WriteLine($"memory:      {result.Memory}");
            Console.WriteLine($"swi hle:     {(result.SwiHle ? "enabled" : "disabled")} ({result.SwiHleInstructions} calls)");
            Console.WriteLine($"frames:      {result.Frames}");
            Console.WriteLine($"time:        {result.Seconds:F3}s");
            Console.WriteLine($"fps:         {result.FramesPerSecond:F1}");
            Console.WriteLine($"cycles/frm:  {result.CyclesPerFrame}");
            Console.WriteLine($"frame hash:  {result.FrameHash:x8}");
            if (result.SnapshotCaptureMilliseconds is { } captureMs)
            {
                Console.WriteLine($"snapshot:    {result.SnapshotBytes} bytes");
                Console.WriteLine($"capture:     {captureMs:F3} ms/frame");
                Console.WriteLine($"restore:     {result.SnapshotRestoreMilliseconds:F3} ms/frame");
            }
        }

        return 0;
    }
}
