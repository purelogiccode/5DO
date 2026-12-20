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

internal static class MetadataCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "metadata needs 'lookup' or 'media'.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        return subcommand switch
        {
            "lookup" => MetadataLookup(options),
            "media" => MetadataMedia(options),
            _ => throw new ArgumentException(
                $"Unknown metadata subcommand '{args[1]}'.",
                nameof(args)),
        };
    }

    private static int MetadataLookup(ParsedOptions options)
    {
        var title = options.Positional ?? options.Get("--title");
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("metadata lookup needs a title.", nameof(options));
        }

        var gameId = options.Get("--game-id");
        var url = options.Get("--url");
        var cachePath = options.Get("--cache");
        using var client = new MetadataCatalogClient();
        MetadataLookupResult result = client
            .LookupAsync(title, gameId, url, cachePath)
            .GetAwaiter()
            .GetResult();
        var output = new CliMetadataLookupResult(
            result.Record is not null,
            title,
            gameId,
            result.FromCache,
            result.Warning,
            result.Record is null ? null : ToCliMetadata(result.Record),
            result.Matches.Select(ToCliMetadata).ToArray());
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliMetadataLookupResult));
        }
        else
        {
            if (result.Warning is not null)
            {
                Console.Error.WriteLine($"warning: {result.Warning}");
            }

            Console.WriteLine($"query:       {title}");
            Console.WriteLine($"from cache:  {result.FromCache}");
            Console.WriteLine($"matches:     {output.Matches.Count}");
            if (output.Record is { } record)
            {
                Console.WriteLine($"game id:     {record.GameId}");
                Console.WriteLine($"title:       {record.Title}");
                Console.WriteLine($"developer:   {record.Developer}");
                Console.WriteLine($"publisher:   {record.Publisher}");
                Console.WriteLine($"year:        {record.ReleaseYear}");
                Console.WriteLine($"genre:       {record.Genre}");
                Console.WriteLine($"regions:     {record.Regions}");
                Console.WriteLine($"players:     {record.Players}");
                if (record.Media.Count > 0)
                {
                    Console.WriteLine("media:");
                    foreach (var media in record.Media)
                    {
                        Console.WriteLine($"  {media}");
                    }
                }
            }
        }

        var write = options.Get("--write");
        if (write is not null && result.Record is not null)
        {
            var target = string.Equals(write, "true", StringComparison.OrdinalIgnoreCase) ? null : write;
            LibraryMetadataRecord? local = LibraryMetadataCatalog
                .Load(target)
                .Find(result.Record.GameId, result.Record.Path);
            if (local is not null)
            {
                // The external catalog does not own user attachments or the local disc
                // path; keep them when refreshing the record.
                result.Record.Media = [.. local.Media];
                if (string.IsNullOrWhiteSpace(result.Record.Path))
                {
                    result.Record.Path = local.Path;
                }
            }

            LibraryMetadataStore.Upsert(result.Record, target);
            if (!options.Json)
            {
                Console.WriteLine($"wrote:       {target ?? LibraryMetadataStore.DefaultPath}");
            }
        }

        return result.Record is not null ? 0 : 1;
    }

    private static int MetadataMedia(ParsedOptions options)
    {
        var discPath = options.Positional ?? options.Get("--disc");
        var gameId = options.Get("--game-id") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(discPath) && gameId.Length == 0)
        {
            throw new ArgumentException(
                "metadata media needs a disc path or --game-id.",
                nameof(options));
        }

        if (gameId.Length == 0)
        {
            using IDiscSource disc = DiscImageFactory.Open(discPath!);
            gameId = GameId.Compute(disc);
        }

        var metadataPath = options.Get("--metadata");
        var add = options.Get("--add");
        var remove = options.Get("--remove");
        LibraryMetadataRecord? record;
        if (add is not null || remove is not null)
        {
            LibraryMetadata metadata = LibraryMetadataStore.Load(metadataPath);
            record = metadata.Records.FirstOrDefault(item => string.Equals(
                item.GameId.Trim(),
                gameId.Trim(),
                StringComparison.OrdinalIgnoreCase));
            if (record is null && add is not null)
            {
                record = new LibraryMetadataRecord
                {
                    GameId = gameId,
                    Path = discPath ?? string.Empty,
                };
                LibraryMetadataStore.Upsert(record, metadataPath);
            }

            if (add is not null)
            {
                record = MetadataCatalogClient.AttachMedia(
                    gameId,
                    discPath,
                    [add],
                    metadataPath);
            }

            if (remove is not null)
            {
                record = MetadataCatalogClient.DetachMedia(
                    gameId,
                    discPath,
                    [remove],
                    metadataPath);
            }
        }
        else
        {
            LibraryMetadata metadata = LibraryMetadataStore.Load(metadataPath);
            record = metadata.Records.FirstOrDefault(item => string.Equals(
                item.GameId.Trim(),
                gameId.Trim(),
                StringComparison.OrdinalIgnoreCase));
        }

        IReadOnlyList<string> media = record is null ? [] : [.. record.Media];
        var output = new CliMetadataMediaResult(
            record is not null,
            discPath ?? string.Empty,
            gameId,
            media,
            record is null ? "No metadata record exists for this game." : null);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliMetadataMediaResult));
        }
        else
        {
            Console.WriteLine($"game id: {gameId}");
            Console.WriteLine($"metadata:{metadataPath ?? LibraryMetadataStore.DefaultPath}");
            foreach (var item in media)
            {
                Console.WriteLine($"media:   {item}");
            }
        }

        return record is not null ? 0 : 1;
    }

    private static CliMetadataRecord ToCliMetadata(LibraryMetadataRecord record)
    {
        return new CliMetadataRecord(
            record.GameId,
            record.Path,
            record.Title,
            record.Developer,
            record.Publisher,
            record.ReleaseYear,
            record.Genre,
            record.Regions,
            record.Players,
            record.Description,
            [.. record.Media]);
    }
}
