using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace FiveDo.DiffHarness;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || IsHelp(args[0]))
            {
                PrintUsage();
                return args.Length == 0 ? 2 : 0;
            }

            return args[0].ToLowerInvariant() switch
            {
                "run" => RunCommand(args),
                "validate" => ValidateCommand(args),
                "baseline" => BaselineCommand(args),
                "manifest" => ManifestCommand(args),
                "panel" => PanelCommand(args),
                "help" => HelpCommand(),
                _ => UnknownCommand(args[0]),
            };
        }
        catch (Exception exception) when (exception is ArgumentException
            or InvalidDataException
            or IOException
            or UnauthorizedAccessException
            or FileNotFoundException
            or JsonException)
        {
            Console.Error.WriteLine("error: " + exception.Message);
            return 2;
        }
    }

    private static int RunCommand(string[] args)
    {
        HarnessOptions harness = ParseRunOptions(args);
        var repoRoot = DiffManifestLoader.FindRepositoryRoot();
        var manifestPath = Path.GetFullPath(harness.ManifestPath);
        var manifestDirectory = Path.GetDirectoryName(manifestPath)
            ?? Directory.GetCurrentDirectory();
        DiffManifest manifest = DiffManifestLoader.Load(manifestPath);
        var defaults = manifest.Defaults ?? new DiffDefaults();
        var outputDirectory = Path.IsPathRooted(harness.OutputDirectory)
            ? harness.OutputDirectory
            : Path.Combine(repoRoot, harness.OutputDirectory);
        Directory.CreateDirectory(outputDirectory);

        var titles = FilterTitles(manifest, harness).ToArray();
        if (titles.Length == 0)
        {
            throw new InvalidDataException("No manifest titles matched the filter.");
        }

        CliCommand cli = HarnessCommon.ResolveCli(
            repoRoot,
            harness.CliPath ?? defaults.Cli);
        var cliVersion = HarnessCommon.RunProcess(cli.FileName, [.. cli.Prefix, "--version"], repoRoot, 30)
            .StdOut.Trim();
        var operaCorePath = harness.NoOpera
            ? null
            : Path.GetFullPath(
                harness.OperaCorePath
                ?? DiffManifestLoader.ResolvePath(
                    repoRoot,
                    manifestDirectory,
                    manifest.Defaults?.OperaCore
                    ?? "References/CPP_SimpleGui/cmake-build-release/SimpleGui/Core/OperaCore.dll"));
        var defaultBios = DiffManifestLoader.ResolveBios(
            repoRoot,
            manifestDirectory,
            manifest,
            titles[0]);

        Console.WriteLine(
            $"diff: {titles.Length} title(s), manifest {manifest.Name}, output {outputDirectory}");

        var results = new List<DiffTitleResult>(titles.Length);
        foreach (var title in titles)
        {
            var frames = harness.Frames ?? DiffManifestLoader.ResolveFrames(manifest, title);
            var titleDirectory = Path.Combine(outputDirectory, HarnessCommon.SafeName(title.Id));
            Directory.CreateDirectory(titleDirectory);
            var fiveDoPath = Path.Combine(titleDirectory, "fivedo.capture.json");
            var operaPath = Path.Combine(titleDirectory, "opera.capture.json");
            var machineOptions = DiffManifestLoader.MergeOptions(
                manifest.Defaults?.Options,
                title.Options);
            var seed = HarnessCommon.ResolveSeed(harness, machineOptions, title.Id);

            Console.Write($"[{title.Id}] 5DO ... ");
            var fiveDoDisc = DiffManifestLoader.ResolvePath(repoRoot, manifestDirectory, title.Disc);
            CaptureResult fiveDo = LoadOrCapture(
                fiveDoPath,
                harness,
                () => FiveDoCaptureRunner.Capture(
                    harness, manifest, title, repoRoot, manifestDirectory, outputDirectory, cli, seed),
                existing => existing.Ok
                    && existing.FramesRequested == frames
                    && string.Equals(existing.Disc, fiveDoDisc, StringComparison.OrdinalIgnoreCase));
            Console.WriteLine(fiveDo.Ok ? $"ok ({fiveDo.FramesRun} frames, {fiveDo.ElapsedSeconds:F1}s)" : "failed");
            SaveCapture(fiveDoPath, fiveDo);

            CaptureResult? opera;
            if (harness.NoOpera)
            {
                results.Add(new DiffTitleResult
                {
                    Id = title.Id,
                    Name = title.Name ?? title.Id,
                    Disc = fiveDo.Disc,
                    Status = fiveDo.Ok ? "FiveDoOnly" : "Error",
                    Frames = frames,
                    Error = fiveDo.Ok ? null : fiveDo.Error,
                    FiveDo = fiveDo,
                });
                continue;
            }

            if (HasPointerDevice(title.InputDevice ?? manifest.Defaults?.InputDevice))
            {
                throw new InvalidDataException(
                    $"{title.Id}: the reference OperaCore bridge is joypad-only; "
                    + "rerun pointer-device titles with --no-opera.");
            }

            Console.Write($"[{title.Id}] Opera ... ");
            opera = LoadOrCapture(
                operaPath,
                harness,
                () => OperaCoreCaptureRunner.Capture(
                    harness, manifest, title, repoRoot, manifestDirectory, outputDirectory, seed),
                existing => existing.Ok && existing.FramesRequested == frames);
            Console.WriteLine(opera.Ok ? $"ok ({opera.FramesRun} frames, {opera.ElapsedSeconds:F1}s)" : "failed");
            SaveCapture(operaPath, opera);
            if (harness.CleanupIso && opera.Ok && opera.Iso is not null)
            {
                HarnessCommon.TryDeleteFile(opera.Iso);
                HarnessCommon.TryDeleteFile(opera.Iso + ".srm");
            }

            DiffTitleResult result = DiffComparer.Compare(
                manifest,
                title,
                fiveDo,
                opera,
                frames,
                comparePc: harness.ComparePc,
                pcTolerance: harness.PcTolerance,
                compareCd: harness.CompareCd,
                compareAudio: harness.CompareAudio);
            results.Add(result);
            Console.WriteLine(
                $"[{title.Id}] {result.Status} "
                + $"({result.AllowedCount} allowed, {result.DivergedCount} diverged)");
            if (result.FirstDivergence is { } first)
            {
                Console.WriteLine(
                    $"[{title.Id}] first divergence f={first.Frame} {first.Field} "
                    + $"5do={first.FiveDo ?? "-"} opera={first.Opera ?? "-"}");
            }

            if (result.FirstBehavioralDivergence is { } behavioral
                && (result.FirstDivergence?.Frame != behavioral.Frame
                    || !string.Equals(
                        result.FirstDivergence?.Field,
                        behavioral.Field,
                        StringComparison.Ordinal)))
            {
                Console.WriteLine(
                    $"[{title.Id}] first behavioral divergence f={behavioral.Frame} "
                    + $"{behavioral.Field} 5do={behavioral.FiveDo ?? "-"} "
                    + $"opera={behavioral.Opera ?? "-"}");
            }
            else if (result.FirstBehavioralDivergence is null && result.DivergedCount > 0)
            {
                Console.WriteLine(
                    $"[{title.Id}] behavioral observations match; only PC/CPSR frame phase differs");
            }
        }

        var provenance = new DiffProvenance
        {
            GitCommit = HarnessCommon.GitCommit(repoRoot),
            CliPath = cli.Path,
            CliVersion = cliVersion,
            OperaCorePath = operaCorePath,
            OperaCoreMd5 = operaCorePath is not null && File.Exists(operaCorePath)
                ? HarnessCommon.Md5File(operaCorePath)
                : null,
            BiosPath = defaultBios,
            BiosMd5 = File.Exists(defaultBios) ? HarnessCommon.Md5File(defaultBios) : null,
            ArmTimingOverride = harness.ArmTiming,
            ClioTimersOverride = harness.ClioTimers,
            CelTimingOverride = harness.CelTiming,
            CdTimingOverride = harness.CdTiming,
            ProfileOverride = harness.Profile,
            Seed = harness.Seed ?? HarnessCommon.DefaultSeed,
            Host = RuntimeInformation.OSDescription,
            Runtime = RuntimeInformation.FrameworkDescription,
        };
        DiffReport report = DiffComparer.BuildReport(
            manifest,
            manifestPath,
            [.. results],
            provenance);
        var reportPath = DiffReportWriter.WriteAll(outputDirectory, report, harness.ReportName);

        Console.WriteLine();
        Console.WriteLine(
            $"verdict: {(report.Summary.Passed ? "PASS" : "FAIL")} "
            + $"({report.Summary.Matched} match, {report.Summary.Allowed} allowed, "
            + $"{report.Summary.Diverged} diverged ({report.Summary.PhaseOnlyTitles} phase-only), "
            + $"{report.Summary.Errors} error)");
        Console.WriteLine($"report: {reportPath}");
        if (HasFlag(args, "--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(report, DiffJsonContext.Default.DiffReport));
        }

        return report.Summary.Passed ? 0 : 1;
    }

    private static int ValidateCommand(string[] args)
    {
        string? path = null;
        var strict = false;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--strict":
                    strict = true;
                    break;
                case "--json":
                    break;
                default:
                    path ??= args[i];
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("validate needs a manifest path.", nameof(args));
        }

        var repoRoot = DiffManifestLoader.FindRepositoryRoot();
        var manifestPath = Path.GetFullPath(path);
        var manifestDirectory = Path.GetDirectoryName(manifestPath) ?? repoRoot;
        DiffManifest manifest = DiffManifestLoader.Load(manifestPath);
        var problems = new List<string>();
        foreach (var title in manifest.Titles ?? [])
        {
            var bios = DiffManifestLoader.ResolveBios(repoRoot, manifestDirectory, manifest, title);
            var disc = DiffManifestLoader.ResolvePath(repoRoot, manifestDirectory, title.Disc);
            if (strict && !File.Exists(bios))
            {
                problems.Add($"{title.Id}: BIOS not found: {bios}");
            }

            if (strict && !File.Exists(disc))
            {
                problems.Add($"{title.Id}: disc not found: {disc}");
            }

            if (strict && !string.IsNullOrWhiteSpace(title.Iso))
            {
                var iso = DiffManifestLoader.ResolvePath(repoRoot, manifestDirectory, title.Iso);
                if (!File.Exists(iso))
                {
                    problems.Add($"{title.Id}: ISO not found: {iso}");
                }
            }

            var inputScript = DiffManifestLoader.ResolveInputScript(repoRoot, manifestDirectory, manifest, title);
            if (strict && inputScript is not null && !File.Exists(inputScript))
            {
                problems.Add($"{title.Id}: input script not found: {inputScript}");
            }
        }

        if (problems.Count > 0)
        {
            foreach (var problem in problems)
            {
                Console.Error.WriteLine(problem);
            }

            return 1;
        }

        Console.WriteLine(
            $"manifest ok: {manifest.Name}, {manifest.Titles?.Length ?? 0} title(s), "
            + $"schema {manifest.SchemaVersion}, strict {strict}");
        return 0;
    }

    private static int BaselineCommand(string[] args)
    {
        string? baselinePath = null;
        string? currentPath = null;
        string? writePath = null;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--baseline":
                    baselinePath = NextValue(args, ref i);
                    break;
                case "--current":
                    currentPath = NextValue(args, ref i);
                    break;
                case "--write":
                    writePath = NextValue(args, ref i);
                    break;
                case "--json":
                    break;
                default:
                    throw new ArgumentException($"Unknown baseline option '{args[i]}'.", nameof(args));
            }
        }

        if (currentPath is null)
        {
            throw new ArgumentException(
                "baseline needs --current <report.json> and either --baseline <report.json> or --write <path>.",
                nameof(args));
        }

        DiffReport current = LoadReport(currentPath);
        if (writePath is not null)
        {
            DiffReport trimmed = TrimBaseline(current);
            var fullPath = Path.GetFullPath(writePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(
                fullPath,
                JsonSerializer.Serialize(trimmed, DiffJsonContext.Default.DiffReport),
                new UTF8Encoding(false));
            Console.WriteLine($"baseline written: {fullPath}");
            if (baselinePath is null)
            {
                return 0;
            }
        }

        if (baselinePath is null)
        {
            throw new ArgumentException("baseline needs --baseline <report.json>.", nameof(args));
        }

        DiffReport baseline = LoadReport(baselinePath);
        var changes = new List<string>();
        foreach (var previous in baseline.Titles)
        {
            DiffTitleResult? title = current.Titles.FirstOrDefault(item =>
                string.Equals(item.Id, previous.Id, StringComparison.Ordinal));
            if (title is null)
            {
                changes.Add($"{previous.Id}: title missing from current report");
                continue;
            }

            foreach (var oldCheckpoint in previous.Checkpoints)
            {
                DiffCheckpointResult? checkpoint = title.Checkpoints.FirstOrDefault(item => item.Frame == oldCheckpoint.Frame);
                if (checkpoint is null)
                {
                    changes.Add($"{previous.Id} f={oldCheckpoint.Frame}: checkpoint missing from current report");
                    continue;
                }

                foreach (var oldField in oldCheckpoint.Fields)
                {
                    DiffFieldResult? field = checkpoint.Fields.FirstOrDefault(item =>
                        string.Equals(item.Field, oldField.Field, StringComparison.Ordinal));
                    if (field is null)
                    {
                        changes.Add($"{previous.Id} f={oldCheckpoint.Frame} {oldField.Field}: field missing from current report");
                        continue;
                    }

                    if (string.Equals(oldField.FiveDo, field.FiveDo, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    changes.Add(
                        $"{previous.Id} f={oldCheckpoint.Frame} {field.Field}: "
                        + $"{oldField.FiveDo ?? "-"} -> {field.FiveDo ?? "-"}");
                }
            }
        }

        if (changes.Count == 0)
        {
            Console.WriteLine("baseline ok: no 5DO field changed.");
            return 0;
        }

        foreach (var change in changes)
        {
            Console.WriteLine(change);
        }

        Console.WriteLine($"baseline changed: {changes.Count} field(s).");
        return 1;
    }

    /// <summary>
    /// Keeps only the fields the baseline command compares, so a checked-in baseline
    /// stays small and free of local capture paths and timing noise.
    /// </summary>
    private static DiffReport TrimBaseline(DiffReport current)
    {
        return new DiffReport
        {
            ManifestName = current.ManifestName,
            ManifestPath = current.ManifestPath,
            ManifestHash = current.ManifestHash,
            GeneratedUtc = current.GeneratedUtc,
            Provenance = new DiffProvenance
            {
                Host = "baseline",
                Runtime = "baseline",
            },
            Titles = [.. current.Titles.Select(title => new DiffTitleResult
            {
                Id = title.Id,
                Name = title.Name,
                Disc = title.Disc,
                Status = title.Status,
                Frames = title.Frames,
                Checkpoints = [.. title.Checkpoints.Select(checkpoint => new DiffCheckpointResult
                {
                    Frame = checkpoint.Frame,
                    Match = checkpoint.Match,
                    Fields = [.. checkpoint.Fields.Select(field => new DiffFieldResult
                    {
                        Field = field.Field,
                        Match = field.Match,
                        FiveDo = field.FiveDo,
                        Opera = field.Opera,
                        AllowedReason = field.AllowedReason,
                        Issue = field.Issue,
                    })],
                })],
            })],
        };
    }

    private static int ManifestCommand(string[] args)
    {
        var roots = new List<RootSpec>();
        var extensions = new List<string> { ".chd" };
        var name = "5DO full collection";
        var output = "benchmarks/diff/full.json";
        var bios = "bios/panafz1.bin";
        var workDirectory = "artifacts/diff/work";
        string? operaCore = null;
        var frames = 3000;
        var checkpoints = new List<int>();
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--root":
                    roots.Add(new RootSpec("games" + (roots.Count == 0 ? string.Empty : (roots.Count + 1).ToString(CultureInfo.InvariantCulture)), NextValue(args, ref i)));
                    break;
                case "--out":
                    output = NextValue(args, ref i);
                    break;
                case "--name":
                    name = NextValue(args, ref i);
                    break;
                case "--bios":
                    bios = NextValue(args, ref i);
                    break;
                case "--core":
                    operaCore = NextValue(args, ref i);
                    break;
                case "--work":
                    workDirectory = NextValue(args, ref i);
                    break;
                case "--frames":
                    frames = int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--checkpoint":
                    checkpoints.Add(int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture));
                    break;
                case "--extension":
                    extensions.Add(NextValue(args, ref i));
                    break;
                default:
                    throw new ArgumentException($"Unknown manifest option '{args[i]}'.", nameof(args));
            }
        }

        if (roots.Count == 0)
        {
            throw new ArgumentException("manifest needs at least one --root.", nameof(args));
        }

        var repoRoot = DiffManifestLoader.FindRepositoryRoot();
        var manifest = DiffManifestBuilder.Build(
            name,
            roots,
            frames,
            [.. checkpoints],
            bios,
            operaCore,
            workDirectory,
            extensions);
        var outputPath = Path.IsPathRooted(output) ? output : Path.Combine(repoRoot, output);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllText(
            outputPath,
            JsonSerializer.Serialize(manifest, DiffJsonContext.Default.DiffManifest),
            Encoding.UTF8);
        Console.WriteLine(
            $"manifest: {manifest.Titles!.Length} title(s), {roots.Count} root(s), {outputPath}");
        return 0;
    }

    private static int PanelCommand(string[] args)
    {
        string? sourcePath = null;
        var output = "benchmarks/diff/panel50.json";
        var count = 50;
        var frames = 300;
        var checkpoints = new List<int>();
        string? operaCore = null;
        string? workDirectory = null;
        string? name = null;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--from":
                    sourcePath = NextValue(args, ref i);
                    break;
                case "--out":
                    output = NextValue(args, ref i);
                    break;
                case "--count":
                    count = int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--frames":
                    frames = int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--checkpoint":
                    checkpoints.Add(int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture));
                    break;
                case "--core":
                    operaCore = NextValue(args, ref i);
                    break;
                case "--work":
                    workDirectory = NextValue(args, ref i);
                    break;
                case "--name":
                    name = NextValue(args, ref i);
                    break;
                case "--json":
                    break;
                default:
                    throw new ArgumentException($"Unknown panel option '{args[i]}'.", nameof(args));
            }
        }

        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("panel needs --from <manifest>.", nameof(args));
        }

        if (checkpoints.Count == 0)
        {
            checkpoints.AddRange([60, 120, 300]);
        }

        var repoRoot = DiffManifestLoader.FindRepositoryRoot();
        var fromPath = Path.IsPathRooted(sourcePath)
            ? sourcePath
            : Path.Combine(repoRoot, sourcePath);
        DiffManifest source = DiffManifestLoader.LoadRaw(fromPath);
        DiffManifest panel = DiffManifestBuilder.BuildPanel(
            source,
            count,
            frames,
            [.. checkpoints],
            operaCore,
            workDirectory,
            name);
        var outputPath = Path.IsPathRooted(output) ? output : Path.Combine(repoRoot, output);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllText(
            outputPath,
            JsonSerializer.Serialize(panel, DiffJsonContext.Default.DiffManifest),
            Encoding.UTF8);
        Console.WriteLine(
            $"panel: {panel.Titles!.Length} title(s) from {source.Titles?.Length ?? 0}, {outputPath}");
        if (HasFlag(args, "--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(panel, DiffJsonContext.Default.DiffManifest));
        }

        return 0;
    }

    private static int HelpCommand()
    {
        PrintUsage();
        return 0;
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command: {command}");
        return 2;
    }

    private static HarnessOptions ParseRunOptions(string[] args)
    {
        var harness = new HarnessOptions();
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out":
                    harness.OutputDirectory = NextValue(args, ref i);
                    break;
                case "--cli":
                    harness.CliPath = NextValue(args, ref i);
                    break;
                case "--core":
                    harness.OperaCorePath = NextValue(args, ref i);
                    break;
                case "--bios":
                    harness.BiosPath = NextValue(args, ref i);
                    break;
                case "--frames":
                    harness.Frames = int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--title":
                    harness.TitleFilters = [.. harness.TitleFilters, NextValue(args, ref i)];
                    break;
                case "--limit":
                    harness.Limit = int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--resume":
                    harness.Resume = true;
                    break;
                case "--no-opera":
                    harness.NoOpera = true;
                    break;
                case "--no-images":
                    harness.NoImages = true;
                    break;
                case "--timer-trace":
                    harness.TimerTrace = true;
                    break;
                case "--cd-register-trace":
                    harness.CdRegisterTrace = true;
                    break;
                case "--cleanup-iso":
                    harness.CleanupIso = true;
                    break;
                case "--compare-pc":
                    harness.ComparePc = true;
                    break;
                case "--compare-cd":
                    harness.CompareCd = true;
                    break;
                case "--compare-audio":
                    harness.CompareAudio = true;
                    break;
                case "--seed":
                    harness.Seed = ParseSeed(NextValue(args, ref i));
                    break;
                case "--pc-tolerance":
                    harness.PcTolerance = long.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--force":
                    harness.Force = true;
                    break;
                case "--arm-timing":
                    harness.ArmTiming = NextValue(args, ref i);
                    break;
                case "--clio-timers":
                    harness.ClioTimers = NextValue(args, ref i);
                    break;
                case "--cel-timing":
                    harness.CelTiming = NextValue(args, ref i);
                    break;
                case "--cd-timing":
                    harness.CdTiming = NextValue(args, ref i);
                    break;
                case "--profile":
                    harness.Profile = NextValue(args, ref i);
                    break;
                case "--timeout":
                    harness.TimeoutSeconds = int.Parse(NextValue(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--report-name":
                    harness.ReportName = NextValue(args, ref i);
                    break;
                case "--json":
                    break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new ArgumentException($"Unknown run option '{args[i]}'.", nameof(args));
                    }

                    if (harness.ManifestPath.Length > 0)
                    {
                        throw new ArgumentException($"Unexpected argument '{args[i]}'.", nameof(args));
                    }

                    harness.ManifestPath = args[i];
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(harness.ManifestPath))
        {
            throw new ArgumentException("run needs a manifest path.", nameof(args));
        }

        return harness;
    }

    private static bool HasPointerDevice(string? inputDevice)
    {
        return !string.IsNullOrWhiteSpace(inputDevice)
            && (inputDevice.Contains("mouse", StringComparison.OrdinalIgnoreCase)
                || inputDevice.Contains("lightgun", StringComparison.OrdinalIgnoreCase)
                || inputDevice.Contains("arcadegun", StringComparison.OrdinalIgnoreCase)
                || inputDevice.Contains("trackball", StringComparison.OrdinalIgnoreCase)
                || inputDevice.Contains("orbatak", StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<DiffTitle> FilterTitles(DiffManifest manifest, HarnessOptions harness)
    {
        IEnumerable<DiffTitle> titles = manifest.Titles ?? [];
        if (harness.TitleFilters.Length > 0)
        {
            titles = titles.Where(title => harness.TitleFilters.Any(filter =>
                title.Id.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || (title.Name?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false)));
        }

        if (harness.Limit > 0)
        {
            titles = titles.Take(harness.Limit);
        }

        return titles;
    }

    private static CaptureResult LoadOrCapture(
        string path,
        HarnessOptions harness,
        Func<CaptureResult> capture,
        Func<CaptureResult, bool>? isValid = null)
    {
        if (harness.Resume && !harness.Force && File.Exists(path))
        {
            try
            {
                CaptureResult? existing = JsonSerializer.Deserialize(
                    File.ReadAllText(path),
                    DiffJsonContext.Default.CaptureResult);
                if (existing is not null && (isValid is null || isValid(existing)))
                {
                    return existing;
                }
            }
            catch (JsonException)
            {
                // A corrupt cache is re-captured.
            }
        }

        try
        {
            return capture();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // One bad disc or a transient CHD read failure must be reported as a title
            // error, not abort a 50- or 594-title panel.
            return new CaptureResult
            {
                Engine = "capture",
                Ok = false,
                Error = exception.Message,
            };
        }
    }

    private static void SaveCapture(string path, CaptureResult capture)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(capture, DiffJsonContext.Default.CaptureResult),
            Encoding.UTF8);
    }

    private static DiffReport LoadReport(string path)
    {
        DiffReport? report = JsonSerializer.Deserialize(
            File.ReadAllText(path),
            DiffJsonContext.Default.DiffReport);
        return report ?? throw new InvalidDataException($"Report '{path}' is empty.");
    }

    private static uint ParseSeed(string value)
    {
        var text = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
        if (!uint.TryParse(
                text,
                value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? NumberStyles.HexNumber
                    : NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var seed))
        {
            throw new ArgumentException(
                $"Invalid --seed value '{value}'; expected a 32-bit integer.",
                nameof(value));
        }

        return seed;
    }

    private static bool HasFlag(string[] args, string flag)
    {
        return args.Any(argument => string.Equals(argument, flag, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsHelp(string argument)
    {
        return argument is "-h" or "--help" or "help";
    }

    private static string NextValue(string[] args, ref int index)
    {
        if (++index >= args.Length)
        {
            throw new ArgumentException($"Missing value for '{args[index - 1]}'.", nameof(args));
        }

        return args[index];
    }

    private static void PrintUsage()
    {
        Console.WriteLine("FiveDo.DiffHarness - 5DO vs Opera differential harness");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  FiveDo.DiffHarness run <manifest.json> [options]");
        Console.WriteLine("  FiveDo.DiffHarness validate <manifest.json> [--strict]");
        Console.WriteLine("  FiveDo.DiffHarness baseline --current <report.json> --baseline <report.json>");
        Console.WriteLine("  FiveDo.DiffHarness baseline --current <report.json> --write <baseline.json>");
        Console.WriteLine("  FiveDo.DiffHarness manifest --root <dir> [--root <dir>] [--out <path>] [options]");
        Console.WriteLine("  FiveDo.DiffHarness panel --from <manifest> --out <path> [options]");
        Console.WriteLine();
        Console.WriteLine("manifest options:");
        Console.WriteLine("  --root <dir>       Disc root; repeated roots become ${games}, ${games2}, ...");
        Console.WriteLine("  --out <path>       Manifest path (default benchmarks/diff/full.json)");
        Console.WriteLine("  --frames <n>       Frame count per title (default 3000)");
        Console.WriteLine("  --checkpoint <n>   Checkpoint frame; repeatable (default final frame)");
        Console.WriteLine("  --extension <ext>  Disc extension; repeatable (default .chd)");
        Console.WriteLine("  --bios <path>      BIOS path written to the manifest");
        Console.WriteLine();
        Console.WriteLine("panel options:");
        Console.WriteLine("  --from <path>      Source manifest (required)");
        Console.WriteLine("  --out <path>       Panel manifest path (default benchmarks/diff/panel50.json)");
        Console.WriteLine("  --count <n>        Evenly spaced titles to select (default 50)");
        Console.WriteLine("  --frames <n>       Frame count per title (default 300)");
        Console.WriteLine("  --checkpoint <n>   Checkpoint frame; repeatable (default 60,120,300)");
        Console.WriteLine("  --core <path>      Debug OperaCore path written to the panel");
        Console.WriteLine("  --work <dir>       Work directory written to the panel");
        Console.WriteLine("  --name <name>      Panel display name");
        Console.WriteLine();
        Console.WriteLine("run options:");
        Console.WriteLine("  --out <dir>        Output directory (default artifacts/diff)");
        Console.WriteLine("  --cli <path>       Explicit 5DO CLI executable or dll");
        Console.WriteLine("  --core <path>      Explicit OperaCore.dll");
        Console.WriteLine("  --bios <path>      BIOS override for every title");
        Console.WriteLine("  --frames <n>       Frame-count override for every title");
        Console.WriteLine("  --title <filter>   Restrict to matching title ids or names (repeatable)");
        Console.WriteLine("  --limit <n>        Run at most n titles");
        Console.WriteLine("  --resume           Reuse existing capture JSON");
        Console.WriteLine("  --force            Ignore existing captures");
        Console.WriteLine("  --arm-timing <m>   Override the ARM timing mode for every 5DO capture (freedo|arm60)");
        Console.WriteLine("  --clio-timers <m>  Override the CLIO timer mode for every 5DO capture (freedo|opera)");
        Console.WriteLine("  --cel-timing <m>   Override the CEL busy mode for every 5DO capture (freedo|opera)");
        Console.WriteLine("  --cd-timing <m>    Override the CD-ROM timing mode for every 5DO capture (freedo|opera)");
        Console.WriteLine("  --profile <name>   Override the emulation profile for every 5DO capture (compatible|accuracy|performance|custom)");
        Console.WriteLine("  --no-opera         Capture 5DO only");
        Console.WriteLine("  --no-images        Skip checkpoint BMP/PNG captures");
        Console.WriteLine("  --timer-trace      Write CLIO timer traces for both engines (fivedo.timers.txt/opera.timers.txt)");
        Console.WriteLine("  --cd-register-trace  Write CD register-access traces (fivedo.cdreg.txt/opera.cdreg.txt)");
        Console.WriteLine("  --cleanup-iso      Delete the staged ISO after a successful Opera capture");
        Console.WriteLine("  --compare-pc       Include the ARM PC and CPSR in the pass/fail gate (requires the debug core)");
        Console.WriteLine("  --compare-cd       Include the CD command count/hash in the pass/fail gate (requires the debug core)");
        Console.WriteLine("  --compare-audio    Include the cumulative audio hash in the pass/fail gate (fixed seed required)");
        Console.WriteLine("  --seed <n>         Fixed PRNG seed for both engines (default 1488)");
        Console.WriteLine("  --pc-tolerance <n> Allowed absolute PC delta in bytes (default 0)");
        Console.WriteLine("  --timeout <s>      Per-engine timeout override");
        Console.WriteLine("  --report-name <n>  Report file stem (default report)");
        Console.WriteLine("  --json             Also print the report JSON to stdout");
        Console.WriteLine();
        Console.WriteLine("Exit codes: 0 pass, 1 divergence/baseline change, 2 usage/config error.");
    }
}
