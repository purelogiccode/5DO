using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Storage;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class GameDbCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "gamedb needs the 'stats', 'scan', 'export', or 'merge' subcommand.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var subcommand = args[1].ToLowerInvariant();
        return subcommand switch
        {
            "stats" => GameDbStats(args, options),
            "scan" => GameDbScan(args, options),
            "export" => GameDbExport(options),
            "merge" or "import" => GameDbMerge(args, options, subcommand),
            _ => throw new ArgumentException($"Unknown gamedb subcommand '{args[1]}'.", nameof(args)),
        };
    }

    private static int GameDbStats(string[] args, ParsedOptions options)
    {
        var folder = options.Positional ?? options.Get("--folder");
        GameDatabase database = GameDatabase.Default;
        var result = new CliGameDbResult(
            Ok: true,
            Command: "stats",
            DatabaseRecords: database.Count,
            Path: folder ?? string.Empty);

        if (folder is not null)
        {
            bool recursive = !HasFlag(args, "--no-recursive");
            int maxParallelism = options.GetInt("--max-parallel", 0);
            IReadOnlyList<string> paths = GameDatabaseScanner.FindDiscs(folder, recursive);
            GameDatabaseScanResult scan = GameDatabaseScanner.Scan(paths, database, maxParallelism, logger: Logger);
            int unique = scan.UniqueCount;
            int known = scan.KnownCount;
            result = result with
            {
                Found = paths.Count,
                FoundUnique = paths.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                Scanned = scan.DiscCount,
                ScannedUnique = scan.UniqueEntryPaths,
                Unique = unique,
                Known = known,
                Matched = scan.KnownImageCount,
                Missing = scan.MissingCount,
                Coverage = scan.DiscCount == 0 ? 0 : (double)scan.KnownImageCount / scan.DiscCount,
                Duplicates = scan.DuplicatePaths,
                Errors = scan.Failures,
            };
        }

        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static int GameDbScan(string[] args, ParsedOptions options)
    {
        var folder = options.Positional ?? options.Get("--folder")
            ?? throw new ArgumentException("gamedb scan needs a folder.", nameof(args));
        var outPath = options.Get("--out") ?? "gamedb-scan.xml";
        int maxParallelism = options.GetInt("--max-parallel", 0);
        bool includeKnown = HasFlag(args, "--include-known");

        GameDatabase database = GameDatabase.Default;
        bool recursive = !HasFlag(args, "--no-recursive");
        IReadOnlyList<string> paths = GameDatabaseScanner.FindDiscs(folder, recursive);
        GameDatabaseScanResult scan = GameDatabaseScanner.Scan(paths, database, maxParallelism, logger: Logger);
        List<GameRecord> records = scan.Entries
            .Where(entry => includeKnown || !entry.Known)
            .Select(entry => entry.Record)
            .ToList();
        GameDatabase output = GameDatabase.FromRecords(records);
        output.Save(outPath);

        var result = new CliGameDbResult(
            Ok: true,
            Command: "scan",
            Path: folder,
            OutPath: Path.GetFullPath(outPath),
            DatabaseRecords: database.Count,
            Found: paths.Count,
            FoundUnique: paths.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Scanned: scan.DiscCount,
            Unique: scan.UniqueCount,
            Known: scan.KnownCount,
            Matched: scan.KnownImageCount,
            Missing: scan.MissingCount,
            Coverage: scan.DiscCount == 0 ? 0 : (double)scan.KnownImageCount / scan.DiscCount,
            Written: output.Count,
            Errors: scan.Failures);
        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static int GameDbExport(ParsedOptions options)
    {
        var outPath = options.Get("--out") ?? "GameDatabase.xml";
        GameDatabase.Default.Save(outPath);
        var result = new CliGameDbResult(
            Ok: true,
            Command: "export",
            OutPath: Path.GetFullPath(outPath),
            DatabaseRecords: GameDatabase.Default.Count,
            Written: GameDatabase.Default.Count);
        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static int GameDbMerge(string[] args, ParsedOptions options, string command)
    {
        var inPath = options.Positional ?? options.Get("--in")
            ?? throw new ArgumentException("gamedb merge needs an input XML file.", nameof(args));
        var outPath = options.Get("--out") ?? "GameDatabase.xml";
        bool overwrite = HasFlag(args, "--overwrite");

        GameDatabase fragment;
        using (FileStream stream = File.OpenRead(inPath))
        {
            fragment = GameDatabase.Load(stream);
        }

        GameDatabase database = GameDatabase.Default;
        int added = 0;
        int updated = 0;
        var seenChecksums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameRecord record in fragment.Records)
        {
            if (record.Id.Length == 0
                || record.CheckSum.Length == 0
                || !seenChecksums.Add(record.CheckSum))
            {
                continue;
            }

            if (database.FindByChecksum(record.CheckSum) is null)
            {
                added++;
            }
            else if (overwrite)
            {
                updated++;
            }
        }

        GameDatabase merged = database.Merge(fragment.Records, overwrite);
        merged.Save(outPath);

        var result = new CliGameDbResult(
            Ok: true,
            Command: command,
            Path: Path.GetFullPath(inPath),
            OutPath: Path.GetFullPath(outPath),
            DatabaseRecords: database.Count,
            Added: added,
            Updated: updated,
            Written: merged.Count);
        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static void WriteGameDbResult(CliGameDbResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliGameDbResult));
            return;
        }

        if (string.Equals(result.Command, "stats", StringComparison.Ordinal))
        {
            Console.WriteLine($"database records: {result.DatabaseRecords}");
            if (result.Path.Length > 0)
            {
                Console.WriteLine($"discovered:       {result.Found}");
                Console.WriteLine($"scanned discs:    {result.Scanned}");
                Console.WriteLine($"unique checksums: {result.Unique}");
                Console.WriteLine($"known unique:     {result.Known}");
                Console.WriteLine($"matched images:   {result.Matched}");
                Console.WriteLine($"missing unique:   {result.Missing}");
                Console.WriteLine($"coverage:         {result.Coverage:P1}");
            }
        }
        else
        {
            Console.WriteLine($"database records: {result.DatabaseRecords}");
            if (result.Scanned > 0)
            {
                Console.WriteLine($"discovered:       {result.Found}");
                Console.WriteLine($"scanned discs:    {result.Scanned}");
                Console.WriteLine($"unique checksums: {result.Unique}");
                Console.WriteLine($"known unique:     {result.Known}");
                Console.WriteLine($"matched images:   {result.Matched}");
                Console.WriteLine($"missing unique:   {result.Missing}");
                Console.WriteLine($"coverage:         {result.Coverage:P1}");
            }

            if (string.Equals(result.Command, "merge", StringComparison.Ordinal)
                || string.Equals(result.Command, "import", StringComparison.Ordinal))
            {
                Console.WriteLine($"added:            {result.Added}");
                Console.WriteLine($"updated:          {result.Updated}");
            }

            if (result.OutPath.Length > 0)
            {
                Console.WriteLine($"written:          {result.Written} records to {result.OutPath}");
            }
        }

        if (result.Errors is { Count: > 0 } errors)
        {
            Console.WriteLine($"errors:           {errors.Count}");
            foreach (string error in errors.Take(20))
            {
                Console.WriteLine($"  {error}");
            }
        }
    }
}
