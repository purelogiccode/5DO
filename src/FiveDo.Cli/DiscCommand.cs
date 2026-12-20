using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
using static FiveDo.Cli.PatchCommand;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class DiscCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException("disc needs the 'patch', 'convert', 'dump', 'tracks', 'verify', or 'playlist' subcommand.", nameof(args));
        }

        if (string.Equals(args[1], "patch", StringComparison.OrdinalIgnoreCase))
        {
            return DiscPatchCommand.Run(args);
        }

        if (string.Equals(args[1], "playlist", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var playlistPath = options.Positional
                ?? throw new ArgumentException("disc playlist needs an M3U path.", nameof(args));
            DiscPlaylist playlist = DiscPlaylist.Load(playlistPath);
            var entries = new List<CliDiscPlaylistEntry>(playlist.Count);
            for (var i = 0; i < playlist.Count; i++)
            {
                DiscPlaylistEntry entry = playlist.Entries[i];
                entries.Add(new CliDiscPlaylistEntry(i, entry.Path, entry.Title, entry.DisplayName));
            }

            var result = new CliDiscPlaylistResult(
                true,
                playlist.SourcePath,
                playlist.CurrentIndex,
                playlist.Count,
                entries);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliDiscPlaylistResult));
            }
            else
            {
                Console.WriteLine($"path:    {playlist.SourcePath}");
                Console.WriteLine($"entries: {playlist.Count}");
                foreach (CliDiscPlaylistEntry entry in entries)
                {
                    var marker = entry.Index == playlist.CurrentIndex ? "*" : " ";
                    Console.WriteLine($"{marker} {entry.Index}: {entry.DisplayName} -> {entry.Path}");
                }
            }

            return 0;
        }

        if (string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var verifyPath = options.Positional ?? throw new ArgumentException("disc verify needs a disc path.", nameof(args));
            if (!options.Json)
            {
                Console.Error.WriteLine($"Opening {verifyPath}...");
            }

            using IDiscSource source = DiscImageFactory.Open(verifyPath);
            int totalSectors = source is ITrackedDiscSource trackedSource
                ? trackedSource.TotalSectorCount
                : source.SectorCount;
            if (!options.Json)
            {
                Console.Error.WriteLine(
                    $"Verifying {totalSectors} sectors (data and audio). This can take several minutes on a physical disc.");
            }

            var progressClock = Stopwatch.StartNew();
            long lastProgressMs = -1000;
            Action<DiscVerificationProgress>? progress = options.Json
                ? null
                : value =>
                {
                    long now = progressClock.ElapsedMilliseconds;
                    if (value.SectorsVerified != 0
                        && value.SectorsVerified != value.TotalSectors
                        && now - lastProgressMs < 1000)
                    {
                        return;
                    }

                    lastProgressMs = now;
                    int percent = value.TotalSectors > 0
                        ? (int)Math.Min(100, ((long)value.SectorsVerified * 100) / value.TotalSectors)
                        : 0;
                    string track = value.TrackNumber > 0
                        ? $", track {value.TrackNumber}/{value.TrackCount}"
                        : string.Empty;
                    Console.Error.WriteLine(
                        $"verified {value.SectorsVerified}/{value.TotalSectors} sectors "
                        + $"({percent}%{track}, {value.BytesVerified / (1024d * 1024d):0.0} MiB)");
                };
            DiscVerificationResult verification = DiscVerifier.Verify(
                source,
                options.GetInt("--max-errors", 32),
                progress);
            var datPath = options.Get("--dat");
            CliDiscDatResult? datResult = null;
            if (datPath is not null)
            {
                RedumpDat dat = RedumpDat.Load(datPath);
                DiscDatResult match = DiscHealth.Verify(source, dat);
                datResult = new CliDiscDatResult(
                    Path.GetFullPath(datPath),
                    match.KnownDump,
                    match.GameName,
                    match.MatchedTracks,
                    match.Tracks
                        .Select(track => new CliDatTrackResult(
                            track.Track,
                            track.Size,
                            track.Crc32,
                            track.Md5,
                            track.Sha1,
                            track.Matched,
                            track.Game,
                            track.Rom))
                        .ToArray());
            }

            var result = new CliDiscVerifyResult(
                verification.Ok,
                verifyPath,
                verification.Sectors,
                verification.SectorsVerified,
                verification.Tracks,
                verification.BytesVerified,
                $"0x{verification.Hash:x16}",
                verification.Errors,
                datResult);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliDiscVerifyResult));
            }
            else
            {
                Console.WriteLine($"path:        {result.Path}");
                Console.WriteLine($"ok:          {result.Ok}");
                Console.WriteLine($"sectors:     {result.SectorsVerified}/{result.Sectors}");
                Console.WriteLine($"tracks:      {result.Tracks}");
                Console.WriteLine($"bytes:       {result.BytesVerified}");
                Console.WriteLine($"hash:        {result.Hash}");
                foreach (var error in result.Errors)
                {
                    Console.WriteLine($"error:       {error}");
                }

                if (result.Dat is not null)
                {
                    Console.WriteLine(
                        $"dat:         {(result.Dat.KnownDump ? "match" : "no match")}"
                        + (result.Dat.GameName.Length == 0 ? string.Empty : $" {result.Dat.GameName}"));
                    Console.WriteLine($"dat tracks:  {result.Dat.MatchedTracks}/{result.Dat.Tracks.Count}");
                    foreach (CliDatTrackResult track in result.Dat.Tracks)
                    {
                        Console.WriteLine(
                            $"  track {track.Track}: {(track.Matched ? "match" : "no match")} "
                            + $"{track.Size} bytes crc={track.Crc32} md5={track.Md5} sha1={track.Sha1}");
                    }
                }
            }

            return result.Ok && (result.Dat is null || result.Dat.KnownDump) ? 0 : 1;
        }

        if (string.Equals(args[1], "convert", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var convertSourcePath = options.Positional
                ?? throw new ArgumentException("disc convert needs a source disc path.", nameof(args));
            var convertOutputPath = options.Get("--out")
                ?? throw new ArgumentException("disc convert needs --out <path>.", nameof(args));
            DiscImageFormat format;
            var formatOption = options.Get("--format");
            if (formatOption is not null)
            {
                if (!DiscImageWriter.TryParseFormat(formatOption, out format))
                {
                    throw new ArgumentException(
                        $"Unknown disc format '{formatOption}'. Supported: iso, bin, cue, chd.",
                        nameof(args));
                }
            }
            else if (!DiscImageWriter.TryInferFormat(convertOutputPath, out format))
            {
                throw new ArgumentException(
                    "disc convert needs --format iso|bin|cue|chd or a .iso/.bin/.cue/.chd output path.",
                    nameof(args));
            }

            if (format == DiscImageFormat.Cue)
            {
                string companionBin = Path.ChangeExtension(convertOutputPath, ".bin");
                if (string.Equals(
                        Path.GetFullPath(companionBin),
                        Path.GetFullPath(convertSourcePath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        "A CUE conversion would overwrite the source image with its companion BIN; choose a different output name.",
                        nameof(args));
                }
            }

            using IDiscSource convertSource = DiscImageFactory.Open(convertSourcePath);
            var sourceHash = GameId.Compute(convertSource);
            int sectors = DiscImageWriter.Write(convertSource, convertOutputPath, format);
            using IDiscSource converted = DiscImageFactory.Open(convertOutputPath);
            var outputHash = GameId.Compute(converted);
            var convertResult = new CliDiscConvertResult(
                string.Equals(sourceHash, outputHash, StringComparison.OrdinalIgnoreCase),
                convertSourcePath,
                convertOutputPath,
                format.ToString().ToLowerInvariant(),
                sectors,
                (long)sectors * IsoImage.SectorBytes,
                sourceHash,
                outputHash);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    convertResult,
                    CliJsonContext.Default.CliDiscConvertResult));
            }
            else
            {
                Console.WriteLine($"source:      {convertResult.Source}");
                Console.WriteLine($"output:      {convertResult.Output}");
                Console.WriteLine($"format:      {convertResult.Format}");
                Console.WriteLine($"sectors:     {convertResult.Sectors}");
                Console.WriteLine($"bytes:       {convertResult.Bytes}");
                Console.WriteLine($"source hash: {convertResult.SourceHash}");
                Console.WriteLine($"output hash: {convertResult.OutputHash}");
                Console.WriteLine($"ok:          {convertResult.Ok}");
            }

            return convertResult.Ok ? 0 : 1;
        }

        if (string.Equals(args[1], "tracks", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var trackPath = options.Positional ?? throw new ArgumentException("disc tracks needs a disc path.", nameof(args));
            using IDiscSource source = DiscImageFactory.Open(trackPath);
            var format = Path.GetExtension(trackPath).TrimStart('.').ToLowerInvariant();
            var tracks = new List<CliDiscTrackResult>();
            if (source is ITrackedDiscSource tracked)
            {
                foreach (DiscTrack track in tracked.Tracks)
                {
                    tracks.Add(new CliDiscTrackResult(
                        track.Number,
                        track.IsAudio ? "audio" : "data",
                        (long)track.SectorSize * track.SectorCount,
                        track.SectorCount,
                        track.StartLba,
                        track.PayloadOffset));
                }
            }
            else
            {
                tracks.Add(new CliDiscTrackResult(
                    1,
                    "data",
                    (long)source.SectorSize * source.SectorCount,
                    source.SectorCount,
                    0,
                    0));
            }

            if (options.Json)
            {
                var result = new CliDiscTracksResult(
                    true,
                    trackPath,
                    tracks);
                Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliDiscTracksResult));
                return 0;
            }

            foreach (CliDiscTrackResult track in tracks)
            {
                Console.WriteLine(
                    $"track {track.Number}: type={track.Type} format={(format.Length == 0 ? "raw" : format)} "
                    + $"dataSize={track.DataSize} frames={track.Frames} start={track.Start} payload={track.PayloadOffset}");
            }

            return 0;
        }

        if (string.Equals(args[1], "audio", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var audioPath = options.Positional
                ?? throw new ArgumentException("disc audio needs a disc path.", nameof(args));
            string? trackOption = options.Get("--track");
            int? requestedTrack = string.IsNullOrWhiteSpace(trackOption)
                ? null
                : options.GetInt("--track", 1);
            var wavPath = options.Get("--out")
                ?? throw new ArgumentException("disc audio needs --out <path.wav>.", nameof(args));
            using IDiscSource source = DiscImageFactory.Open(audioPath);
            if (source is not ITrackedDiscSource tracked)
            {
                throw new ArgumentException("The disc has no native track table.", nameof(args));
            }

            DiscTrack? track = requestedTrack is { } number
                ? tracked.Tracks.FirstOrDefault(candidate => candidate.Number == number)
                : tracked.Tracks.FirstOrDefault(candidate => candidate.IsAudio);
            if (track is null && requestedTrack is { } missing)
            {
                throw new ArgumentException($"Track {missing} was not found.", nameof(args));
            }

            if (track is null)
            {
                throw new ArgumentException(
                    "The disc has no CD-DA tracks. This is a data-only disc; "
                    + "use `disc tracks` to list its tracks, or insert an audio CD or mixed-mode disc.",
                    nameof(args));
            }

            if (!track.IsAudio)
            {
                string audioTracks = string.Join(
                    ", ",
                    tracked.Tracks.Where(candidate => candidate.IsAudio).Select(candidate => candidate.Number));
                throw new ArgumentException(
                    $"Track {track.Number} is a data track, not CD-DA."
                    + (audioTracks.Length == 0
                        ? " This disc has no audio tracks."
                        : $" Audio tracks: {audioTracks}."),
                    nameof(args));
            }

            if (!options.Json)
            {
                Console.Error.WriteLine(
                    $"Extracting track {track.Number}: {track.SectorCount} sectors "
                    + $"({track.SectorCount / 75d:0.0}s) to {wavPath}...");
            }

            var audioBuffer = new byte[track.SectorSize];
            long bytes = 0;
            using (var writer = new Pcm16WavWriter(wavPath, EmulatorConstants.SoundClock))
            {
                for (var index = 0; index < track.SectorCount; index++)
                {
                    int read = tracked.ReadTrackSector(track.StartLba + index, audioBuffer);
                    if (read <= 0)
                    {
                        throw new DiscImageException(
                            $"Track {track.Number} sector {index} returned no audio data.");
                    }

                    writer.Write(MemoryMarshal.Cast<byte, short>(audioBuffer.AsSpan(0, read)));
                    bytes += read;
                }
            }

            var result = new CliDiscAudioResult(
                true,
                audioPath,
                track.Number,
                track.SectorCount,
                bytes,
                wavPath);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliDiscAudioResult));
            }
            else
            {
                Console.WriteLine(
                    $"wrote track {track.Number}: {track.SectorCount} sectors, "
                    + $"{bytes} bytes, {track.SectorCount / 75d:0.0}s to {wavPath}");
            }

            return 0;
        }

        if (!string.Equals(args[1], "dump", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("disc needs the 'audio', 'convert', 'dump', 'tracks', 'verify', or 'playlist' subcommand.", nameof(args));
        }

        ParsedOptions dumpOptions = Parse(args, startIndex: 2);
        var path = dumpOptions.Positional ?? throw new ArgumentException("disc dump needs a disc path.", nameof(args));
        var sector = dumpOptions.GetInt("--sector", 0);
        var count = dumpOptions.GetInt("--count", 1);
        var output = dumpOptions.Get("--out") ?? throw new ArgumentException("disc dump needs --out <path>.", nameof(args));
        using IDiscSource disc = DiscImageFactory.Open(path);
        var buffer = new byte[2048 * count];
        for (var i = 0; i < count; i++)
        {
            disc.ReadSector(sector + i, buffer.AsSpan(i * 2048, 2048));
        }

        File.WriteAllBytes(output, buffer);
        Console.WriteLine($"wrote {count} sector(s) from LBA {sector} to {output}");
        return 0;
    }
}
