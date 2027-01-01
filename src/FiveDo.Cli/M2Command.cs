using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Host;
using FiveDo.Host.M2;
using FiveDo.M2;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class M2Command
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException("m2 needs info, verify, or run.", nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        if (string.Equals(subcommand, "state", StringComparison.Ordinal))
        {
            if (args.Length < 3 || !string.Equals(args[2], "inspect", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("m2 state needs 'inspect <path>'.", nameof(args));
            }

            ParsedOptions stateOptions = Parse(args, startIndex: 3);
            return InspectState(stateOptions);
        }

        if (string.Equals(subcommand, "nvram", StringComparison.Ordinal))
        {
            if (args.Length < 3)
            {
                throw new ArgumentException("m2 nvram needs path or reset plus a ROM ZIP path.", nameof(args));
            }

            var nvramAction = args[2].ToLowerInvariant();
            ParsedOptions nvramOptions = Parse(args, startIndex: 3);
            var nvramRomZip = nvramOptions.Positional
                ?? throw new ArgumentException($"m2 nvram {nvramAction} needs a 3DO M2 ROM ZIP path.", nameof(args));
            return Nvram(nvramAction, nvramOptions, nvramRomZip);
        }

        if (string.Equals(subcommand, "autosave", StringComparison.Ordinal))
        {
            if (args.Length < 3)
            {
                throw new ArgumentException("m2 autosave needs path or reset plus a ROM ZIP path.", nameof(args));
            }

            var autoSaveAction = args[2].ToLowerInvariant();
            ParsedOptions autoSaveOptions = Parse(args, startIndex: 3);
            var autoSaveRomZip = autoSaveOptions.Positional
                ?? throw new ArgumentException($"m2 autosave {autoSaveAction} needs a 3DO M2 ROM ZIP path.", nameof(args));
            return AutoSave(autoSaveAction, autoSaveOptions, autoSaveRomZip);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var romZip = options.Positional
            ?? throw new ArgumentException($"m2 {subcommand} needs a 3DO M2 ROM ZIP path.", nameof(args));
        var discPath = options.Get("--disc");
        var boardName = options.Get("--set");

        return subcommand switch
        {
            "info" => Info(options, romZip, discPath, boardName),
            "verify" => Verify(options, romZip, discPath, boardName),
            "run" => RunFrames(options, romZip, discPath, boardName),
            "slots" => Slots(options, romZip, discPath, boardName),
            "smoke" => Smoke(options, romZip, discPath, boardName),
            "diagnostics" => Diagnostics(options, romZip, discPath, boardName),
            _ => throw new ArgumentException(
                $"Unknown m2 subcommand '{subcommand}'. Use info, verify, run, smoke, slots, nvram, autosave, diagnostics, or state inspect.",
                nameof(args)),
        };
    }

    private static int InspectState(ParsedOptions options)
    {
        var path = options.Positional
            ?? throw new ArgumentException("m2 state inspect needs a state file path.", nameof(options));
        M2StateInfo info = M2StateFile.ReadInfo(path);
        var result = new CliM2StateInfoResult(
            Ok: true,
            Path: Path.GetFullPath(path),
            FormatVersion: info.FormatVersion,
            SetName: info.SetName,
            PayloadBytes: info.PayloadBytes,
            FileBytes: new FileInfo(path).Length);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2StateInfoResult));
        }
        else
        {
            Console.WriteLine($"path:         {result.Path}");
            Console.WriteLine($"format:       {result.FormatVersion}");
            Console.WriteLine($"set:          {result.SetName}");
            Console.WriteLine($"payload:      {result.PayloadBytes} bytes");
            Console.WriteLine($"file size:    {result.FileBytes} bytes");
        }

        return 0;
    }

    private static int Info(ParsedOptions options, string romZip, string? discPath, string? boardName)
    {
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, discPath, boardName);
        var result = BuildInfo(media);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2InfoResult));
        }
        else
        {
            Console.WriteLine($"set:         {result.SetName} — {result.DisplayName}");
            Console.WriteLine($"ram:         {result.RamMegabytes} MB (two banks)");
            Console.WriteLine($"raster:      {result.Raster}");
            Console.WriteLine($"input:       {result.InputProfile}");
            Console.WriteLine($"boot rom:    {result.BootRomBytes} bytes");
            Console.WriteLine($"eeprom:      {result.EepromBytes} bytes");
            Console.WriteLine($"timekeeper:  {result.TimekeeperBytes} bytes");
            Console.WriteLine($"ymz280b:     {result.Ymz280bBytes} bytes");
            Console.WriteLine($"rom zip:     {result.RomZipPath}");
            Console.WriteLine($"disc:        {result.DiscPath ?? "(none)"}");
            if (result.DiscPath is not null)
            {
                Console.WriteLine($"disc tracks: {result.TrackCount} ({result.SectorCount} sectors)");
            }
        }

        return 0;
    }

    private static int Verify(ParsedOptions options, string romZip, string? discPath, string? boardName)
    {
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, discPath, boardName);
        var info = BuildInfo(media);
        var result = new CliM2VerifyResult(
            Ok: true,
            Verified: info.BootRomBytes > 0,
            SetName: info.SetName,
            DisplayName: info.DisplayName,
            BootRomBytes: info.BootRomBytes,
            HasEeprom: info.EepromBytes > 0,
            HasTimekeeper: info.TimekeeperBytes > 0,
            HasYmz280b: info.Ymz280bBytes > 0,
            DiscPath: info.DiscPath,
            TrackCount: info.TrackCount,
            SectorCount: info.SectorCount);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2VerifyResult));
        }
        else
        {
            Console.WriteLine($"ok:          {(result.Verified ? "yes" : "no")}");
            Console.WriteLine($"set:         {result.SetName} — {result.DisplayName}");
            Console.WriteLine($"boot rom:    {result.BootRomBytes} bytes");
            Console.WriteLine($"eeprom:      {(result.HasEeprom ? "present" : "absent")}");
            Console.WriteLine($"timekeeper:  {(result.HasTimekeeper ? "present" : "absent")}");
            Console.WriteLine($"ymz280b:     {(result.HasYmz280b ? "present" : "absent")}");
            Console.WriteLine($"disc:        {result.DiscPath ?? "(none)"}");
            if (result.DiscPath is not null)
            {
                Console.WriteLine($"disc tracks: {result.TrackCount} ({result.SectorCount} sectors)");
            }
        }

        return 0;
    }

    private static int RunFrames(ParsedOptions options, string romZip, string? discPath, string? boardName)
    {
        var frames = options.GetInt("--frames", 300);
        if (frames <= 0)
        {
            throw new ArgumentException("--frames must be positive.", nameof(options));
        }

        var stateIn = options.Get("--state-in");
        var stateOut = options.Get("--state-out");
        var frameOut = options.Get("--frame-out");
        var wavOut = options.Get("--wav-out");
        var inputScriptPath = options.Get("--input-script");
        IReadOnlyList<M2InputScriptEntry>? script = string.IsNullOrWhiteSpace(inputScriptPath)
            ? null
            : M2InputScript.Load(inputScriptPath);
        var autoSaveInFlag = IsTrue(options.Get("--autosave-in"));
        var autoSaveOutFlag = IsTrue(options.Get("--autosave-out"));
        if (autoSaveInFlag && !string.IsNullOrWhiteSpace(stateIn))
        {
            throw new ArgumentException("--state-in and --autosave-in cannot be combined.", nameof(options));
        }

        var nvramRoot = options.Get("--nvram-dir") ?? AppSettingsStore.DefaultDirectory;
        AppSettings settings = LoadCliSettings();
        var saveRoot = options.Get("--save-dir") ?? settings.ResolveSaveDirectory();
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, discPath, boardName);
        var nvramDirectory = M2StoragePaths.ResolveNvramDirectory(nvramRoot, media.Board.SetName);
        M2NvramImages nvram = M2NvramStore.Load(nvramDirectory);
        using var session = new M2Session(media, nvram);
        using M2WavAudioSink? wavSink = string.IsNullOrWhiteSpace(wavOut) ? null : new M2WavAudioSink(wavOut);
        if (wavSink is not null)
        {
            session.Machine.AudioSink = wavSink;
        }

        string? autoSaveInPath = null;
        if (autoSaveInFlag)
        {
            autoSaveInPath = M2StoragePaths.ResolveAutoSaveFile(saveRoot, media.Board.SetName);
            if (!File.Exists(autoSaveInPath))
            {
                throw new FileNotFoundException($"3DO M2 autosave was not found: {autoSaveInPath}", autoSaveInPath);
            }

            M2StateFile.Load(autoSaveInPath, session.Machine);
        }
        else if (!string.IsNullOrWhiteSpace(stateIn))
        {
            M2StateFile.Load(stateIn, session.Machine);
        }

        var clock = Stopwatch.StartNew();
        M2RawFrame? lastFrame = RunPresentedFramesSync(
            session.Machine,
            frames,
            script,
            session.Machine.Config.DefaultDipSwitches,
            out long fields,
            out int rendered);

        clock.Stop();
        session.Machine.AudioSink = null;
        wavSink?.Dispose();
        if (!string.IsNullOrWhiteSpace(stateOut))
        {
            M2StateFile.Save(stateOut, session.Machine, Logger);
        }

        string? autoSaveOutPath = null;
        if (autoSaveOutFlag)
        {
            autoSaveOutPath = M2StoragePaths.ResolveAutoSaveFile(saveRoot, media.Board.SetName);
            M2StateFile.Save(autoSaveOutPath, session.Machine, Logger);
        }

        M2NvramStore.Save(nvramDirectory, session.Machine, Logger);
        uint hash = lastFrame is null ? 0u : HashFrame(lastFrame);
        if (!string.IsNullOrWhiteSpace(frameOut) && lastFrame is not null)
        {
            WriteFramePng(lastFrame, frameOut);
        }

        double seconds = clock.Elapsed.TotalSeconds;
        var result = new CliM2RunResult(
            Ok: true,
            SetName: media.Board.SetName,
            DisplayName: media.Board.DisplayName,
            Frames: rendered,
            Seconds: seconds,
            FramesPerSecond: seconds > 0 ? rendered / seconds : 0,
            Fields: fields,
            FrameHash: hash,
            StateIn: stateIn,
            StateOut: stateOut,
            FrameOut: frameOut,
            WavOut: wavOut,
            NvramDirectory: nvramDirectory,
            InputScript: inputScriptPath,
            AutoSaveIn: autoSaveInPath,
            AutoSaveOut: autoSaveOutPath);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2RunResult));
        }
        else
        {
            Console.WriteLine($"set:         {result.SetName} — {result.DisplayName}");
            Console.WriteLine($"frames:      {result.Frames} ({result.Fields} field periods)");
            Console.WriteLine($"time:        {result.Seconds:F3}s ({result.FramesPerSecond:F1} fps)");
            Console.WriteLine($"frame hash:  0x{result.FrameHash:X8}");
            if (result.StateIn is not null)
            {
                Console.WriteLine($"state in:    {result.StateIn}");
            }

            if (result.StateOut is not null)
            {
                Console.WriteLine($"state out:   {result.StateOut}");
            }

            if (result.AutoSaveIn is not null)
            {
                Console.WriteLine($"autosave in: {result.AutoSaveIn}");
            }

            if (result.AutoSaveOut is not null)
            {
                Console.WriteLine($"autosave out:{result.AutoSaveOut}");
            }

            if (result.InputScript is not null)
            {
                Console.WriteLine($"input script:{result.InputScript}");
            }

            if (result.FrameOut is not null)
            {
                Console.WriteLine($"frame out:   {result.FrameOut}");
            }

            if (result.WavOut is not null)
            {
                Console.WriteLine($"wav out:     {result.WavOut}");
            }

            Console.WriteLine($"nvram dir:   {result.NvramDirectory}");
        }

        return 0;
    }

    private static int Nvram(string action, ParsedOptions options, string romZip)
    {
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, options.Get("--disc"), options.Get("--set"));
        var root = options.Get("--nvram-dir") ?? AppSettingsStore.DefaultDirectory;
        var directory = M2StoragePaths.ResolveNvramDirectory(root, media.Board.SetName);
        var eepromPath = Path.Combine(directory, M2NvramStore.EepromFileName);
        var timekeeperPath = Path.Combine(directory, M2NvramStore.TimekeeperFileName);
        var batteryPath = Path.Combine(directory, M2NvramStore.BatteryFileName);
        if (string.Equals(action, "reset", StringComparison.Ordinal))
        {
            if (!string.Equals(options.Get("--yes"), "true", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("m2 nvram reset requires --yes.", nameof(options));
            }

            M2NvramStore.Reset(directory);
        }
        else if (!string.Equals(action, "path", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Unknown m2 nvram subcommand '{action}'. Use path or reset.", nameof(action));
        }

        var result = new CliM2NvramResult(
            Ok: true,
            Action: action,
            SetName: media.Board.SetName,
            Directory: directory,
            EepromPath: eepromPath,
            EepromExists: File.Exists(eepromPath),
            TimekeeperPath: timekeeperPath,
            TimekeeperExists: File.Exists(timekeeperPath),
            BatteryPath: batteryPath,
            BatteryExists: File.Exists(batteryPath));
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2NvramResult));
        }
        else
        {
            Console.WriteLine($"action:       {result.Action}");
            Console.WriteLine($"set:          {result.SetName}");
            Console.WriteLine($"directory:    {result.Directory}");
            Console.WriteLine($"eeprom:       {result.EepromPath} ({(result.EepromExists ? "present" : "absent")})");
            Console.WriteLine($"timekeeper:   {result.TimekeeperPath} ({(result.TimekeeperExists ? "present" : "absent")})");
            Console.WriteLine($"battery:      {result.BatteryPath} ({(result.BatteryExists ? "present" : "absent")})");
        }

        return 0;
    }

    private static int AutoSave(string action, ParsedOptions options, string romZip)
    {
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, options.Get("--disc"), options.Get("--set"));
        var saveRoot = options.Get("--save-dir") ?? LoadCliSettings().ResolveSaveDirectory();
        var directory = M2StoragePaths.ResolveStateDirectory(saveRoot, media.Board.SetName);
        var path = M2StoragePaths.ResolveAutoSaveFile(saveRoot, media.Board.SetName);
        if (string.Equals(action, "reset", StringComparison.Ordinal))
        {
            if (!IsTrue(options.Get("--yes")))
            {
                throw new ArgumentException("m2 autosave reset requires --yes.", nameof(options));
            }

            DeleteIfExists(path);
        }
        else if (!string.Equals(action, "path", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Unknown m2 autosave subcommand '{action}'. Use path or reset.", nameof(action));
        }

        bool exists = File.Exists(path);
        M2StateInfo? info = exists ? M2StateFile.ReadInfo(path) : null;
        var result = new CliM2AutoSaveResult(
            Ok: true,
            Action: action,
            SetName: media.Board.SetName,
            Path: path,
            Directory: directory,
            Exists: exists,
            FormatVersion: info?.FormatVersion ?? 0,
            StateSetName: info?.SetName ?? string.Empty,
            PayloadBytes: info?.PayloadBytes ?? 0,
            FileBytes: exists ? new FileInfo(path).Length : 0);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2AutoSaveResult));
        }
        else
        {
            Console.WriteLine($"action:       {result.Action}");
            Console.WriteLine($"set:          {result.SetName}");
            Console.WriteLine($"directory:    {result.Directory}");
            Console.WriteLine($"autosave:     {result.Path} ({(result.Exists ? "present" : "absent")})");
            if (result.Exists)
            {
                Console.WriteLine($"details:      {result.FileBytes} bytes, payload {result.PayloadBytes}, set {result.StateSetName}");
            }
        }

        return 0;
    }

    private static int Diagnostics(ParsedOptions options, string romZip, string? discPath, string? boardName)
    {
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, discPath, boardName);
        AppSettings settings = LoadCliSettings();
        var saveRoot = options.Get("--save-dir") ?? settings.ResolveSaveDirectory();
        var nvramRoot = options.Get("--nvram-dir") ?? AppSettingsStore.DefaultDirectory;
        var nvramDirectory = M2StoragePaths.ResolveNvramDirectory(nvramRoot, media.Board.SetName);
        M2DiagnosticsReport report = M2Diagnostics.Create(media, saveRoot, nvramDirectory, settings.M2Input);
        var outPath = options.Get("--out");
        if (!string.IsNullOrWhiteSpace(outPath))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(outPath, M2Diagnostics.ToJson(report));
        }

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliM2DiagnosticsResult(Ok: true, Report: report),
                CliJsonContext.Default.CliM2DiagnosticsResult));
        }
        else
        {
            Console.WriteLine($"set:          {report.SetName} — {report.DisplayName}");
            Console.WriteLine($"ram:          {report.RamMegabytes} MB ({report.Raster}, {report.InputProfile})");
            Console.WriteLine($"rom zip:      {report.RomZipPath}");
            Console.WriteLine($"disc:         {report.DiscPath ?? "(none)"} ({report.TrackCount} tracks, {report.SectorCount} sectors)");
            Console.WriteLine($"nvram:        {report.NvramDirectory}");
            Console.WriteLine(
                $"nvram files:  eeprom={(report.EepromPresent ? "present" : "absent")}, "
                + $"timekeeper={(report.TimekeeperPresent ? "present" : "absent")}, "
                + $"battery={(report.BatteryPresent ? "present" : "absent")}");
            Console.WriteLine($"save dir:     {report.SaveDirectory} ({report.ExistingSlots} slot(s))");
            Console.WriteLine($"autosave:     {report.AutoSavePath} ({(report.AutoSaveExists ? "present" : "absent")})");
            Console.WriteLine(
                $"input:        {report.InputConfigName} (pads={report.PadCount}, "
                + $"mouse={report.MouseEnabled}, glasses={report.StereoGlassesEnabled}, "
                + $"stick={report.AnalogStickEnabled}, wheel={report.SteeringWheelEnabled}, "
                + $"lightgun={report.LightGunEnabled}, keyboard={report.KeyboardEnabled}, "
                + $"splitter={report.SplitterEnabled}, dip={report.DipOverride?.ToString("X2") ?? "board"})");
            if (outPath is not null)
            {
                Console.WriteLine($"report out:   {outPath}");
            }
        }

        return 0;
    }

    private static int Slots(ParsedOptions options, string romZip, string? discPath, string? boardName)
    {
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, discPath, boardName);
        var saveRoot = options.Get("--save-dir") ?? LoadCliSettings().ResolveSaveDirectory();
        var directory = M2StoragePaths.ResolveStateDirectory(saveRoot, media.Board.SetName);
        var entries = new List<CliM2SlotEntry>(10);
        for (var slot = 0; slot < 10; slot++)
        {
            var path = M2StoragePaths.ResolveStateFile(saveRoot, media.Board.SetName, slot);
            if (File.Exists(path))
            {
                M2StateInfo info = M2StateFile.ReadInfo(path);
                entries.Add(new CliM2SlotEntry(
                    Slot: slot,
                    Path: path,
                    Exists: true,
                    FormatVersion: info.FormatVersion,
                    SetName: info.SetName,
                    PayloadBytes: info.PayloadBytes,
                    FileBytes: new FileInfo(path).Length));
            }
            else
            {
                entries.Add(new CliM2SlotEntry(slot, path, false, 0, string.Empty, 0, 0));
            }
        }

        var result = new CliM2SlotsResult(true, media.Board.SetName, directory, entries);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2SlotsResult));
        }
        else
        {
            Console.WriteLine($"set:        {result.SetName}");
            Console.WriteLine($"directory:  {result.Directory}");
            var any = false;
            foreach (CliM2SlotEntry entry in result.Slots)
            {
                if (!entry.Exists)
                {
                    continue;
                }

                any = true;
                Console.WriteLine(
                    $"slot {entry.Slot + 1:00}:    {entry.Path} ({entry.FileBytes} bytes, payload {entry.PayloadBytes})");
            }

            if (!any)
            {
                Console.WriteLine("slots:      (none)");
            }
        }

        return 0;
    }

    private static int Smoke(ParsedOptions options, string romZip, string? discPath, string? boardName)
    {
        var frames = options.GetInt("--frames", 30);
        if (frames <= 0)
        {
            throw new ArgumentException("--frames must be positive.", nameof(options));
        }

        var inputScriptPath = options.Get("--input-script");
        IReadOnlyList<M2InputScriptEntry>? script = string.IsNullOrWhiteSpace(inputScriptPath)
            ? null
            : M2InputScript.Load(inputScriptPath);
        var clock = Stopwatch.StartNew();
        uint hash1;
        byte[] stateBytes;
        long fields1;
        string setName;
        string displayName;
        using (M2LoadedMedia media1 = M2MediaLoader.Load(romZip, discPath, boardName))
        using (var session1 = new M2Session(media1))
        {
            setName = media1.Board.SetName;
            displayName = media1.Board.DisplayName;
            M2RawFrame? frame1 = RunPresentedFramesSync(
                session1.Machine,
                frames,
                script,
                session1.Machine.Config.DefaultDipSwitches,
                out fields1,
                out _);
            hash1 = frame1 is null ? 0u : HashFrame(frame1);
            stateBytes = M2StateFile.Serialize(session1.Machine);
        }

        var statePath = Path.Combine(Path.GetTempPath(), $"fivedo-m2-smoke-{Guid.NewGuid():N}.m2state");
        uint hash2;
        long fields2;
        bool match;
        try
        {
            File.WriteAllBytes(statePath, stateBytes);
            using M2LoadedMedia media2 = M2MediaLoader.Load(romZip, discPath, boardName);
            using var session2 = new M2Session(media2);
            M2StateFile.Load(statePath, session2.Machine);
            M2RawFrame? frame2 = RunPresentedFramesSync(
                session2.Machine,
                frames,
                script,
                session2.Machine.Config.DefaultDipSwitches,
                out fields2,
                out _);
            hash2 = frame2 is null ? 0u : HashFrame(frame2);
            match = hash1 == hash2 && fields1 == fields2;
        }
        finally
        {
            DeleteIfExists(statePath);
        }

        clock.Stop();
        var result = new CliM2SmokeResult(
            Ok: match,
            Verified: match,
            SetName: setName,
            DisplayName: displayName,
            Frames: frames,
            Match: match,
            FrameHash: hash2,
            Seconds: clock.Elapsed.TotalSeconds,
            InputScript: inputScriptPath);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliM2SmokeResult));
        }
        else
        {
            Console.WriteLine($"ok:          {(result.Ok ? "yes" : "no")}");
            Console.WriteLine($"set:         {result.SetName} — {result.DisplayName}");
            Console.WriteLine($"frames:      {result.Frames} x2");
            Console.WriteLine($"match:       {(result.Match ? "yes" : "no")}");
            Console.WriteLine($"frame hash:  0x{result.FrameHash:X8}");
            if (result.InputScript is not null)
            {
                Console.WriteLine($"input script:{result.InputScript}");
            }

            Console.WriteLine($"time:        {result.Seconds:F3}s");
        }

        return match ? 0 : 1;
    }

    private static M2RawFrame? RunPresentedFramesSync(
        M2Machine machine,
        int frames,
        IReadOnlyList<M2InputScriptEntry>? script,
        byte dipSwitches,
        out long fields,
        out int rendered)
    {
        M2RawFrame? lastFrame = null;
        int frameCount = 0;
        machine.Vdu.FrameSink = new CallbackFrameSink(frame =>
        {
            lastFrame = frame;
            frameCount++;
        });
        fields = 0;
        while (frameCount < frames)
        {
            if (script is not null)
            {
                machine.Input = M2InputScript.Evaluate(script, frameCount, dipSwitches);
            }

            ulong target = machine.Timing.FrameStartTick(machine.Timing.FrameAt(machine.Scheduler.Time) + 1);
            machine.RunUntilTime(target);
            fields++;
        }

        rendered = frameCount;
        return lastFrame;
    }

    private static bool IsTrue(string? value)
    {
        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static AppSettings LoadCliSettings()
    {
        try
        {
            return AppSettingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException)
        {
            _ = exception;
            return new AppSettings();
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static CliM2InfoResult BuildInfo(M2LoadedMedia media)
    {
        M2BoardConfig config = media.Board.CreateBoardConfig();
        return new CliM2InfoResult(
            Ok: true,
            SetName: media.Board.SetName,
            DisplayName: media.Board.DisplayName,
            RamMegabytes: config.RamBank1Megabytes + config.RamBank2Megabytes,
            Raster: config.Raster.ToString(),
            InputProfile: config.InputProfile.ToString(),
            BootRomBytes: media.BootRom.Length,
            EepromBytes: media.EepromImage.Length,
            TimekeeperBytes: media.TimekeeperImage.Length,
            Ymz280bBytes: media.Ymz280bRom.Length,
            RomZipPath: media.RomZipPath,
            DiscPath: media.DiscPath,
            TrackCount: media.Disc?.Tracks.Count ?? 0,
            SectorCount: media.Disc?.SectorCount ?? 0);
    }

    private static uint HashFrame(M2RawFrame frame)
    {
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        ReadOnlySpan<byte> pixels = frame.Pixels.Span;
        uint hash = 2_166_136_261u;
        for (int y = 0; y < crop.Height; y++)
        {
            int row = ((crop.Y + y) * frame.Stride) + (crop.X * 4);
            for (int x = 0; x < crop.Width; x++)
            {
                int offset = row + (x * 4);
                uint pixel = (uint)(pixels[offset] | (pixels[offset + 1] << 8) | (pixels[offset + 2] << 16) | (pixels[offset + 3] << 24));
                hash = unchecked((hash ^ pixel) * 16_777_619u);
            }
        }

        return hash;
    }

    private static void WriteFramePng(M2RawFrame frame, string path)
    {
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        byte[] output = new byte[checked(crop.Width * crop.Height * 4)];
        ReadOnlySpan<byte> pixels = frame.Pixels.Span;
        for (int y = 0; y < crop.Height; y++)
        {
            int source = ((crop.Y + y) * frame.Stride) + (crop.X * 4);
            pixels.Slice(source, crop.Width * 4).CopyTo(output.AsSpan(y * crop.Width * 4, crop.Width * 4));
        }

        PngDumper.WriteBgra(output, crop.Width, crop.Height, path);
    }

    private sealed class CallbackFrameSink(Action<M2RawFrame> submit) : IM2FrameSink
    {
        public void Submit(M2RawFrame frame) => submit(frame);
    }
}
