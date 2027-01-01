using System;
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
            _ => throw new ArgumentException(
                $"Unknown m2 subcommand '{subcommand}'. Use info, verify, run, or state inspect.",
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
        var nvramRoot = options.Get("--nvram-dir") ?? AppSettingsStore.DefaultDirectory;
        using M2LoadedMedia media = M2MediaLoader.Load(romZip, discPath, boardName);
        var nvramDirectory = M2StoragePaths.ResolveNvramDirectory(nvramRoot, media.Board.SetName);
        M2NvramImages nvram = M2NvramStore.Load(nvramDirectory);
        using var session = new M2Session(media, nvram);
        using M2WavAudioSink? wavSink = string.IsNullOrWhiteSpace(wavOut) ? null : new M2WavAudioSink(wavOut);
        if (wavSink is not null)
        {
            session.Machine.AudioSink = wavSink;
        }

        if (!string.IsNullOrWhiteSpace(stateIn))
        {
            M2StateFile.Load(stateIn, session.Machine);
        }

        M2RawFrame? lastFrame = null;
        int rendered = 0;
        session.Machine.Vdu.FrameSink = new CallbackFrameSink(frame =>
        {
            lastFrame = frame;
            rendered++;
        });
        var clock = Stopwatch.StartNew();
        long fields = 0;
        while (rendered < frames)
        {
            ulong target = session.Machine.Timing.FrameStartTick(
                session.Machine.Timing.FrameAt(session.Machine.Scheduler.Time) + 1);
            session.Machine.RunUntilTime(target);
            fields++;
        }

        clock.Stop();
        session.Machine.AudioSink = null;
        wavSink?.Dispose();
        if (!string.IsNullOrWhiteSpace(stateOut))
        {
            M2StateFile.Save(stateOut, session.Machine, Logger);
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
            NvramDirectory: nvramDirectory);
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
