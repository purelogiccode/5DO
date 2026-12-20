using System;
using System.Collections.Generic;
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

internal static class InfoCommand
{
    public static int Run(string[] args)
    {
        ParsedOptions options = Parse(args);
        var path = options.Positional ?? throw new ArgumentException("info needs a disc path.", nameof(args));
        using IDiscSource disc = DiscImageFactory.Open(path);
        bool audioCd = disc is ITrackedDiscSource { Tracks.Count: > 0 } tracked
                       && tracked.Tracks.All(static track => track.IsAudio);
        VolumeHeader? header = audioCd ? null : VolumeHeader.TryRead(disc);
        var gameId = GameId.Compute(disc);
        GameRecord? record = GameDatabase.Default.FindByChecksum(gameId);
        FixMode fixMode = GameCompatibility.ForGameId(gameId).FixMode;

        var result = new CliInfoResult(
            Ok: true,
            Path: path,
            SectorCount: disc.SectorCount,
            VolumeLabel: header?.Label ?? string.Empty,
            VolumeBlockCount: header?.BlockCount ?? 0,
            BlockSize: header?.BlockSize ?? 0,
            GameId: gameId,
            FixMode: (uint)fixMode,
            Known: record is not null,
            Name: record?.Name ?? string.Empty,
            Publisher: record?.Publisher ?? string.Empty,
            ReleaseYear: record?.ReleaseYear ?? string.Empty,
            Regions: record?.Regions ?? string.Empty,
            Revision: record?.Revision ?? string.Empty,
            DiscNumber: record?.DiscNumber,
            DiscTotal: record?.DiscTotal,
            Bios: record?.Bios ?? string.Empty,
            Bios2: record?.Bios2 ?? string.Empty,
            InputDevices: record?.InputDevices ?? string.Empty,
            Nvram: record?.Nvram ?? string.Empty,
            Cheats: record?.Cheats ?? string.Empty,
            AudioCd: audioCd,
            TrackCount: disc is ITrackedDiscSource trackedDisc ? trackedDisc.Tracks.Count : 0);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliInfoResult));
        }
        else
        {
            Console.WriteLine($"path:        {result.Path}");
            Console.WriteLine($"sectors:     {result.SectorCount}");
            Console.WriteLine($"label:       {result.VolumeLabel}");
            Console.WriteLine($"blocks:      {result.VolumeBlockCount} x {result.BlockSize}");
            if (result.AudioCd)
            {
                Console.WriteLine($"audio CD:    {result.TrackCount} track(s), no data track");
            }
            Console.WriteLine($"game id:     {result.GameId}");
            Console.WriteLine($"fix mode:    0x{result.FixMode:x8}");
            Console.WriteLine($"game:        {(result.Known ? $"{result.Name} ({result.ReleaseYear}, {result.Publisher}, {result.Regions})" : "unknown")}");
            if (result.Revision.Length > 0)
            {
                Console.WriteLine($"revision:    {result.Revision}");
            }

            if (result.DiscNumber is { } discNumber)
            {
                Console.WriteLine(result.DiscTotal is { } discTotal
                    ? $"disc:        {discNumber} of {discTotal}"
                    : $"disc:        {discNumber}");
            }

            if (result.Bios.Length > 0)
            {
                Console.WriteLine($"bios:        {result.Bios}");
            }

            if (result.Bios2.Length > 0)
            {
                Console.WriteLine($"bios2:       {result.Bios2}");
            }

            if (result.InputDevices.Length > 0)
            {
                Console.WriteLine($"inputs:      {result.InputDevices}");
            }

            if (result.Nvram.Length > 0)
            {
                Console.WriteLine($"nvram:       {result.Nvram}");
            }

            if (result.Cheats.Length > 0)
            {
                Console.WriteLine($"cheats:      {result.Cheats}");
            }
        }

        return 0;
    }
}
