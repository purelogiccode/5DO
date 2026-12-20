using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Input;
using FiveDo.Tas;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class MovieCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "movie needs a subcommand: info <movie> | record <disc> --out <movie> | "
                + "play <movie> | verify <movie> | branch <movie> --frame N --out <movie> | "
                + "timeline export|set|apply ...",
                nameof(args));
        }

        return args[1].ToLowerInvariant() switch
        {
            "info" => MovieInfo(args),
            "record" => MovieRecord(args),
            "play" => MoviePlay(args, verify: false),
            "verify" => MoviePlay(args, verify: true),
            "branch" or "trim" => MovieBranch(args),
            "timeline" => MovieTimeline(args),
            _ => throw new ArgumentException(
                $"Unknown movie subcommand '{args[1]}'. Supported: info, record, play, verify, branch, trim, timeline.",
                nameof(args)),
        };
    }

    private static int MovieInfo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional
            ?? throw new ArgumentException("movie info needs a movie path.", nameof(args));
        Movie movie = MovieFile.Load(path);
        var info = new CliMovieInfoResult(
            Ok: true,
            Path: Path.GetFullPath(path),
            FormatVersion: movie.Header.FormatVersion,
            EmulatorVersion: movie.Header.EmulatorVersion,
            CreatedUtc: movie.Header.CreatedUtc,
            GameName: movie.Header.GameName,
            GameId: movie.Header.GameId,
            DiscHash: movie.Header.DiscHash,
            DiscFile: movie.Header.DiscFile,
            PatchSetHash: movie.Header.PatchSetHash,
            BiosMd5: movie.Header.BiosMd5,
            BiosName: movie.Header.BiosName,
            StartFrame: movie.Header.StartFrame,
            FrameCount: movie.FrameCount,
            EmulatedFrames: movie.Header.EmulatedFrames,
            EndFrame: movie.Header.EndFrame,
            FinalFrameHash: movie.Header.FinalFrameHash,
            FinalProgramCounter: movie.Header.FinalProgramCounter,
            FinalStateHash: movie.Header.FinalStateHash,
            HasState: movie.HasState,
            StateBytes: movie.State?.Length ?? 0,
            FileBytes: new FileInfo(path).Length,
            Options: movie.Header.Options,
            Notes: movie.Header.Notes);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(info, CliJsonContext.Default.CliMovieInfoResult));
            return 0;
        }

        Console.WriteLine($"movie:       {info.Path}");
        Console.WriteLine($"format:      {info.FormatVersion} ({info.EmulatorVersion})");
        Console.WriteLine($"created:     {info.CreatedUtc}");
        Console.WriteLine($"game:        {info.GameName ?? "(unknown)"}");
        Console.WriteLine($"game id:     {info.GameId ?? "(unknown)"}");
        Console.WriteLine($"disc:        {info.DiscFile ?? "(none)"} {info.DiscHash}");
        if (!string.IsNullOrEmpty(info.PatchSetHash))
        {
            Console.WriteLine($"patch set:   {info.PatchSetHash}");
        }
        Console.WriteLine($"bios:        {info.BiosName ?? "(none)"} {info.BiosMd5}");
        Console.WriteLine($"frames:      {info.FrameCount} input{(info.EmulatedFrames is { } emulated && emulated != info.FrameCount ? $", {emulated} emulated" : string.Empty)} (start {info.StartFrame}, end {info.EndFrame})");
        Console.WriteLine($"state:       {(info.HasState ? $"{info.StateBytes} bytes" : "none")}");
        Console.WriteLine($"file:        {info.FileBytes} bytes");
        if (info.FinalFrameHash is { } frameHash)
        {
            Console.WriteLine($"frame hash:  0x{frameHash:x8}");
            Console.WriteLine($"final pc:    0x{info.FinalProgramCounter.GetValueOrDefault():x8}");
            if (info.FinalStateHash is { } stateHash)
            {
                Console.WriteLine($"state hash:  0x{stateHash:x8}");
            }
        }

        if (info.Options is not null)
        {
            Console.WriteLine("options:");
            foreach ((var key, var value) in info.Options)
            {
                Console.WriteLine($"  {key}: {value}");
            }
        }

        if (!string.IsNullOrWhiteSpace(info.Notes))
        {
            Console.WriteLine($"notes:       {info.Notes}");
        }

        return 0;
    }

    private static int MovieRecord(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var output = options.Get("--out")
            ?? throw new ArgumentException("movie record needs --out <movie>.", nameof(args));
        var forwarded = new List<string> { "run" };
        var disc = options.Get("--disc");
        if (!string.IsNullOrWhiteSpace(disc))
        {
            if (options.Positional is not null)
            {
                throw new ArgumentException(
                    "Use either a positional disc or --disc, not both.",
                    nameof(args));
            }

            forwarded.Add(disc);
        }

        for (var i = 2; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--out", StringComparison.OrdinalIgnoreCase)
                || string.Equals(args[i], "--disc", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            forwarded.Add(args[i]);
        }

        forwarded.Add("--movie-record");
        forwarded.Add(output);
        return RunCommand.Run([.. forwarded]);
    }

    private static int MoviePlay(string[] args, bool verify)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var moviePath = options.Positional
            ?? throw new ArgumentException(
                verify ? "movie verify needs a movie path." : "movie play needs a movie path.",
                nameof(args));
        var forwarded = new List<string> { "run" };
        var disc = options.Get("--disc");
        if (!string.IsNullOrWhiteSpace(disc))
        {
            forwarded.Add(disc);
        }

        var skippedMovie = false;
        for (var i = 2; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--disc", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (string.Equals(args[i], "--movie-play", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (!skippedMovie && string.Equals(args[i], moviePath, StringComparison.Ordinal))
            {
                skippedMovie = true;
                continue;
            }

            forwarded.Add(args[i]);
        }

        forwarded.Add("--movie-play");
        forwarded.Add(moviePath);
        if (verify)
        {
            forwarded.Add("--movie-verify");
        }

        return RunCommand.Run([.. forwarded]);
    }

    private static int MovieBranch(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional
            ?? throw new ArgumentException("movie branch needs a movie path.", nameof(args));
        var output = options.Get("--out")
            ?? throw new ArgumentException("movie branch needs --out <movie>.", nameof(args));
        var frame = options.GetInt("--frame", -1);
        if (frame < 0)
        {
            throw new ArgumentException("movie branch needs --frame N.", nameof(args));
        }

        Movie movie = MovieFile.Load(path);
        Movie branch = MovieEditor.Branch(movie, frame);
        MovieFile.Save(output, branch);
        var result = new CliMovieActionResult(
            Ok: true,
            Path: Path.GetFullPath(output),
            FrameCount: branch.FrameCount,
            Message: $"branched at frame {frame}");
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliMovieActionResult));
            return 0;
        }

        Console.WriteLine(
            $"movie: branched {Path.GetFullPath(path)} at frame {frame} -> "
            + $"{Path.GetFullPath(output)} ({branch.FrameCount} frames)");
        return 0;
    }

    private static int MovieTimeline(string[] args)
    {
        if (args.Length < 3)
        {
            throw new ArgumentException(
                "movie timeline needs a subcommand: export <movie> --out <script> [--player 1-6] | "
                + "apply <script> <movie> --out <movie> | set <script> --frame N --buttons A "
                + "[--player 1-6] [--out <script>].",
                nameof(args));
        }

        return args[2].ToLowerInvariant() switch
        {
            "export" => MovieTimelineExport(args),
            "apply" => MovieTimelineApply(args),
            "set" => MovieTimelineSet(args),
            _ => throw new ArgumentException(
                $"Unknown movie timeline subcommand '{args[2]}'. Supported: export, apply, set.",
                nameof(args)),
        };
    }

    private static int MovieTimelineExport(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("movie timeline export needs a movie path.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 4);
        Movie movie = MovieFile.Load(args[3]);
        InputTimeline timeline = InputTimeline.FromMovie(movie);
        var output = options.Get("--out") ?? Path.ChangeExtension(args[3], ".timeline.txt");
        var player = options.GetInt("--player", 0);
        if ((options.Get("--player") is not null && player <= 0)
            || player > PbusEncoder.MaxControllers)
        {
            throw new ArgumentException(
                $"--player must be 1-{PbusEncoder.MaxControllers}, or omit it to export every player.",
                nameof(args));
        }

        var playerIndex = player - 1;
        if (player > 0)
        {
            timeline.Save(output, playerIndex);
        }
        else
        {
            timeline.Save(output);
        }

        var exported = player > 0
            ? timeline.Entries.Count(entry => entry.Player == playerIndex)
            : timeline.Entries.Count;
        var playerLabel = player > 0 ? $" for player {player}" : " across every player";
        return WriteTimelineResult(
            new CliMovieActionResult(
                Ok: true,
                Path: Path.GetFullPath(output),
                FrameCount: exported,
                Message: $"exported {exported} entries{playerLabel} from {movie.FrameCount} frames"),
            options.Json);
    }

    private static int MovieTimelineApply(string[] args)
    {
        if (args.Length < 5)
        {
            throw new ArgumentException(
                "movie timeline apply needs a timeline path and a movie path.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 5);
        Movie movie = MovieFile.Load(args[4]);
        InputTimeline timeline = InputTimeline.Load(args[3], movie.FrameCount);
        Movie updated = timeline.ApplyTo(movie);
        var output = options.Get("--out")
            ?? throw new ArgumentException("movie timeline apply needs --out <movie>.", nameof(args));
        MovieFile.Save(output, updated);
        return WriteTimelineResult(
            new CliMovieActionResult(
                Ok: true,
                Path: Path.GetFullPath(output),
                FrameCount: updated.FrameCount,
                Message: $"applied {timeline.Entries.Count} timeline entries"),
            options.Json);
    }

    private static int MovieTimelineSet(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("movie timeline set needs a timeline path.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 4);
        var frame = options.GetInt("--frame", -1);
        if (frame < 0)
        {
            throw new ArgumentException("movie timeline set needs --frame N.", nameof(args));
        }

        var buttons = options.Get("--buttons") ?? "None";
        ControllerState state = InputScript.ParseButtons(buttons);
        var player = options.GetInt("--player", 1);
        if (player is < 1 or > PbusEncoder.MaxControllers)
        {
            throw new ArgumentException(
                $"--player must be 1-{PbusEncoder.MaxControllers}.",
                nameof(args));
        }

        var frameCount = options.GetInt("--frames", int.MaxValue);
        InputTimeline timeline = InputTimeline.Load(args[3], frameCount);
        InputTimeline updated = timeline.WithFrame(frame, player - 1, state);
        var output = options.Get("--out") ?? args[3];
        updated.Save(output);
        return WriteTimelineResult(
            new CliMovieActionResult(
                Ok: true,
                Path: Path.GetFullPath(output),
                FrameCount: updated.Entries.Count,
                Message: $"player {player} frame {frame} = {InputRecorder.FormatButtons(state.Buttons)}"),
            options.Json);
    }

    private static int WriteTimelineResult(CliMovieActionResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliMovieActionResult));
            return 0;
        }

        Console.WriteLine($"timeline: {result.Message}");
        Console.WriteLine($"path:     {result.Path}");
        return 0;
    }
}
