using System;
using System.IO;
using System.Text.Json;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Platform;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class DiagnosticsCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2 || !string.Equals(args[1], "bundle", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("diagnostics needs the 'bundle' subcommand.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var outputPath = options.Get("--out")
            ?? Path.Combine(
                PortablePaths.DataDirectory,
                "diagnostics",
                $"5do-diagnostics-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.zip");
        var result = DiagnosticsBundle.Create(
            outputPath,
            new DiagnosticsBundleOptions
            {
                SettingsPath = options.Get("--settings") ?? AppSettingsStore.DefaultPath,
                LogDirectory = options.Get("--logs") ?? LogPaths.GetLogDirectory(),
                StatePath = options.Get("--state"),
                HardwareSnapshotPath = options.Get("--hardware"),
                M2ReportPath = options.Get("--m2-report"),
                M2StatePath = options.Get("--m2-state"),
                FramePath = options.Get("--frame"),
                MoviePath = options.Get("--movie"),
                Notes = options.Get("--notes"),
            });
        var cliResult = new CliDiagnosticsBundleResult(
            Ok: true,
            Path: result.Path,
            Entries: result.Entries,
            ScrubHits: result.ScrubHits);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                cliResult,
                CliJsonContext.Default.CliDiagnosticsBundleResult));
        }
        else
        {
            Console.WriteLine($"bundle:      {cliResult.Path}");
            Console.WriteLine($"entries:     {cliResult.Entries.Count}");
            Console.WriteLine($"scrubbed:    {cliResult.ScrubHits}");
            foreach (var entry in cliResult.Entries)
            {
                Console.WriteLine($"  {entry}");
            }
        }

        return 0;
    }
}
