using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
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
}
