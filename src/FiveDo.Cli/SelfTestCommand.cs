using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Host.M2;
using FiveDo.Input;
using FiveDo.M2;
using FiveDo.Machine;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class SelfTestCommand
{
    public static int Run(string[] args)
    {
        ParsedOptions options = Parse(args);
        var checks = new List<CliSelfTestCheck>();
        foreach (EmulationProfile profile in new[]
                 {
                     EmulationProfile.Compatible,
                     EmulationProfile.Accuracy,
                     EmulationProfile.Performance,
                 })
        {
            checks.AddRange(RunProfileSelfTest(profile));
        }

        checks.AddRange(RunM2SelfTest());
        var ok = checks.TrueForAll(check => check.Ok);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliSelfTestResult(ok, checks),
                CliJsonContext.Default.CliSelfTestResult));
        }
        else
        {
            foreach (CliSelfTestCheck check in checks)
            {
                Console.WriteLine($"{(check.Ok ? "PASS" : "FAIL")}  {check.Name}");
            }
        }

        return ok ? 0 : 1;
    }

    private static IReadOnlyList<CliSelfTestCheck> RunProfileSelfTest(EmulationProfile profile)
    {
        var label = profile.ToString().ToLowerInvariant();
        EmulatorTuning tuning = EmulationProfiles.Apply(profile);
        FiveDoMachine first = CreateSyntheticMachine(tuning);
        first.RunFrames(30);
        var hash1 = FrameHash(first);

        FiveDoMachine second = CreateSyntheticMachine(tuning);
        second.RunFrames(30);
        var hash2 = FrameHash(second);

        using var state = new MemoryStream();
        first.SaveState(state);
        FiveDoMachine loaded = CreateSyntheticMachine(tuning);
        state.Position = 0;
        loaded.LoadState(state);
        loaded.RunFrames(30);

        return
        [
            new($"{label} profile detected", EmulationProfiles.Detect(tuning) == profile),
            new($"{label} deterministic frame", hash1 == hash2),
            new($"{label} frame non-empty", hash1 != 0),
            new($"{label} state roundtrip", FrameHash(loaded) == FrameHash(RunThirtyMore(first))),
            new($"{label} state warnings empty", loaded.StateWarnings.Count == 0),
        ];
    }

    private static FiveDoMachine RunThirtyMore(FiveDoMachine machine)
    {
        machine.RunFrames(30);
        return machine;
    }

    private static IReadOnlyList<CliSelfTestCheck> RunM2SelfTest()
    {
        bool catalog = M2BoardCatalog.TryResolve("polystar", out M2BoardDescriptor board)
            && string.Equals(board.SetName, "polystar", StringComparison.Ordinal)
            && M2BoardCatalog.Boards.Count >= 7;
        M2BoardConfig config = M2BoardConfig.CreatePolystar();
        byte[] bootRom = [0x60, 0x00, 0x00, 0x00];
        var first = new M2Machine(config, bootRom);
        var writer = new StateWriter(18 * 1024 * 1024);
        first.SaveState(writer);
        byte[] firstState = writer.WrittenSpan.ToArray();
        var second = new M2Machine(config, bootRom);
        second.LoadState(new StateReader(firstState));
        var secondWriter = new StateWriter(18 * 1024 * 1024);
        second.SaveState(secondWriter);
        bool stateRoundTrip = firstState.AsSpan().SequenceEqual(secondWriter.WrittenSpan);

        bool containerRoundTrip = false;
        string tempPath = Path.Combine(Path.GetTempPath(), $"fivedo-m2-selftest-{Guid.NewGuid():N}.m2state");
        try
        {
            M2StateFile.Save(tempPath, first);
            M2StateInfo info = M2StateFile.ReadInfo(tempPath);
            var third = new M2Machine(config, bootRom);
            M2StateFile.Load(tempPath, third);
            var thirdWriter = new StateWriter(18 * 1024 * 1024);
            third.SaveState(thirdWriter);
            containerRoundTrip = string.Equals(info.SetName, "polystar", StringComparison.Ordinal)
                && firstState.AsSpan().SequenceEqual(thirdWriter.WrittenSpan);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        M2InputConfig profile = M2InputConfig.CreateDefault();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Z" };
        M2InputState mapped = M2InputMapper.Map(
            profile,
            keys,
            GamepadState.Empty,
            gunX: 320,
            gunY: 120,
            pointerTrigger: false,
            boardDefaultDipSwitches: 0xFE);
        bool inputMapping = mapped.Player1.Buttons == 1
            && mapped.DipSwitches == 0xFE
            && mapped.Player1.GunX == 320;

        IReadOnlyList<M2InputScriptEntry> entries = M2InputScript.Parse("0 A\n1 None");
        M2InputState scripted = M2InputScript.Evaluate(entries, 0, 0xFF);
        M2InputState released = M2InputScript.Evaluate(entries, 1, 0xFF);
        bool script = entries.Count == 2
            && scripted.Player1.Buttons == 1
            && released.Player1.Buttons == 0;

        bool storage = M2StoragePaths.ResolveAutoSaveFile(Path.GetTempPath(), "polystar")
            .EndsWith(Path.Combine("M2_POLYSTAR", "autosave.m2state"), StringComparison.Ordinal);

        return
        [
            new("m2 board catalog resolves", catalog),
            new("m2 state roundtrip", stateRoundTrip),
            new("m2 container roundtrip", containerRoundTrip),
            new("m2 input profile mapping", inputMapping),
            new("m2 input script parse", script),
            new("m2 storage paths", storage),
        ];
    }
}
