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

internal static class LibraryCommand
{
    public static int Run(string[] args)
    {
        if (args.Length >= 2 && string.Equals(args[1], "completion", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryCompletionCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryListCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "note", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryNoteCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "data", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryDataCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "clean", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryCleanCommand(args);
        }

        if (args.Length < 2 || !string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "library needs the 'list', 'verify', 'completion', 'note', 'data', or 'clean' subcommand.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(path => !string.IsNullOrWhiteSpace(path)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library verify needs --folder or at least one configured library folder.",
                nameof(args));
        }

        var datPath = options.Get("--dat") ?? settings.ResolveDiscDatPath();
        RedumpDat? dat = null;
        if (!string.IsNullOrWhiteSpace(datPath))
        {
            dat = RedumpDat.Load(datPath);
            datPath = Path.GetFullPath(datPath);
        }

        GameLibraryScanResult scan = GameLibraryScanner.BeginScan(folders, deduplicate: false);
        List<GameLibraryEntry> entries = scan.Entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path))
            .ToList();
        if (entries.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        if (!options.Json)
        {
            Console.WriteLine($"library:     {string.Join(", ", folders)}");
            Console.WriteLine($"dat:         {(datPath.Length > 0 ? datPath : "(none)")}");
            Console.WriteLine($"discs:       {entries.Count}");
        }

        var verified = 0;
        var mismatch = 0;
        var readErrors = 0;
        var noDat = 0;
        var progress = new InlineProgress<LibraryHealthProgress>(value =>
        {
            if (!options.Json)
            {
                Console.Error.WriteLine($"[{value.Completed}/{value.Total}] {Path.GetFileName(value.Path)}");
            }
        });
        IReadOnlyList<DiscHealthRecord> records = LibraryHealthVerifier.VerifyAll(entries, dat, progress);

        var cachePath = options.Get("--cache");
        DiscHealthCache cache = DiscHealthCacheStore.Load(cachePath);
        var results = new List<CliLibraryVerifyEntry>(records.Count);
        foreach (DiscHealthRecord record in records)
        {
            cache.Set(record);
            switch (record.Status)
            {
                case DiscHealthStatus.Verified:
                    verified++;
                    break;
                case DiscHealthStatus.Mismatch:
                    mismatch++;
                    break;
                case DiscHealthStatus.ReadError:
                    readErrors++;
                    break;
                case DiscHealthStatus.NoDat:
                    noDat++;
                    break;
            }

            results.Add(new CliLibraryVerifyEntry(
                record.Path,
                record.Status.ToString(),
                record.GameName,
                record.RomName,
                record.TrackCount,
                record.MatchedTracks,
                record.Crc32,
                record.Md5,
                record.Sha1,
                record.Detail));
        }

        cache.RemoveMissingFiles();
        DiscHealthCacheStore.Save(cache, cachePath);

        var result = new CliLibraryVerifyResult(
            readErrors == 0,
            datPath,
            records.Count,
            verified,
            mismatch,
            readErrors,
            noDat,
            results);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryVerifyResult));
        }
        else
        {
            foreach (CliLibraryVerifyEntry entry in results)
            {
                Console.WriteLine($"[{entry.Status}] {entry.Path}");
                if (entry.Detail.Length > 0)
                {
                    Console.WriteLine($"    {entry.Detail}");
                }
            }

            Console.WriteLine($"known dumps: {verified}");
            Console.WriteLine($"not in DAT:  {mismatch}");
            Console.WriteLine($"read errors: {readErrors}");
            Console.WriteLine($"no DAT:      {noDat}");
        }

        return result.Ok ? 0 : 1;
    }

    private static int LibraryListCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(path => !string.IsNullOrWhiteSpace(path)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library list needs --folder or at least one configured library folder.",
                nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        var showCompatibility = HasFlag(args, "--compat");
        var playable = 0;
        var unplayable = 0;
        var ungraded = 0;
        var games = new List<CliLibraryListEntry>(scanned.Count);
        foreach (GameLibraryEntry source in scanned
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            GameLibraryEntry entry = LibraryCompatibility.Apply(source);
            switch (entry.Compatibility)
            {
                case CompatibilityGrade.Playable:
                    playable++;
                    break;
                case CompatibilityGrade.Unplayable:
                    unplayable++;
                    break;
                default:
                    ungraded++;
                    break;
            }

            games.Add(new CliLibraryListEntry(
                entry.Path,
                entry.GameId,
                entry.Name,
                entry.Format,
                LibraryCompatibility.Label(entry.Compatibility),
                entry.CompatibilityGradeText));
        }

        var result = new CliLibraryListResult(
            Ok: true,
            folders.ToArray(),
            games.Count,
            playable,
            unplayable,
            ungraded,
            showCompatibility,
            games);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryListResult));
            return 0;
        }

        Console.WriteLine($"library:     {string.Join(", ", folders)}");
        Console.WriteLine($"games:       {result.Total}");
        if (showCompatibility)
        {
            Console.WriteLine($"{"compat",-10} {"grade",-13} {"name",-40} format  game id");
        }

        foreach (CliLibraryListEntry entry in result.Games)
        {
            if (showCompatibility)
            {
                Console.WriteLine(
                    $"{entry.Compatibility,-10} {entry.Grade,-13} {entry.GameName,-40} {entry.Format,-7} {entry.GameId}");
            }
            else
            {
                Console.WriteLine($"{entry.GameName,-40} {entry.Format,-7} {entry.GameId}");
            }
        }

        if (showCompatibility)
        {
            Console.WriteLine($"playable:    {result.Playable}");
            Console.WriteLine($"unplayable:  {result.Unplayable}");
            Console.WriteLine($"ungraded:    {result.Ungraded}");
        }

        return 0;
    }

    private static int LibraryCompletionCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state") ?? LibraryStateStore.DefaultPath;
        LibraryState state = LibraryStateStore.Load(statePath);
        var setText = options.Get("--set");
        var game = options.Get("--game");
        if (setText is not null)
        {
            if (string.IsNullOrWhiteSpace(game))
            {
                throw new ArgumentException(
                    "library completion --set needs --game <disc path>.",
                    nameof(args));
            }

            LibraryCompletionStatus status = ParseCompletionStatus(setText)
                ?? throw new ArgumentException(
                    $"Unknown completion status '{setText}'. Use unset, playing, completed, or abandoned.",
                    nameof(args));
            string path;
            try
            {
                path = Path.GetFullPath(game);
            }
            catch (Exception exception) when (exception is ArgumentException
                or NotSupportedException
                or PathTooLongException)
            {
                throw new ArgumentException(
                    $"library completion --game: '{game}' is not a valid path.",
                    nameof(args),
                    exception);
            }

            if (!File.Exists(path))
            {
                throw new ArgumentException($"library completion --game: '{game}' was not found.", nameof(args));
            }

            GameLibraryEntry? entry = GameLibraryScanner.Inspect(path);
            if (entry is null)
            {
                throw new ArgumentException(
                    "library completion --game needs a supported disc image.",
                    nameof(args));
            }

            LibraryCompletionStatus stored = state.SetCompletion(entry.GameId, entry.Path, status);
            LibraryStateStore.Save(state, statePath);
            GameLibraryEntry decorated = state.Apply(entry);
            var updated = new CliLibraryCompletionResult(
                Ok: true,
                statePath,
                Total: 1,
                Unset: stored == LibraryCompletionStatus.Unset ? 1 : 0,
                Playing: stored == LibraryCompletionStatus.Playing ? 1 : 0,
                Completed: stored == LibraryCompletionStatus.Completed ? 1 : 0,
                Abandoned: stored == LibraryCompletionStatus.Abandoned ? 1 : 0,
                Updated: entry.Path,
                Games: [ToCliCompletionEntry(decorated)]);
            WriteLibraryCompletionOutput(options, updated);
            return 0;
        }

        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(candidate => !string.IsNullOrWhiteSpace(candidate)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library completion needs --folder or at least one configured library folder.",
                nameof(args));
        }

        LibraryCompletionStatus? filter = null;
        var statusText = options.Get("--status");
        if (!string.IsNullOrWhiteSpace(statusText)
            && !string.Equals(statusText, "all", StringComparison.OrdinalIgnoreCase))
        {
            filter = ParseCompletionStatus(statusText)
                ?? throw new ArgumentException(
                    $"Unknown completion status '{statusText}'. Use all, unset, playing, completed, or abandoned.",
                    nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        var games = new List<CliLibraryCompletionEntry>(scanned.Count);
        var unset = 0;
        var playing = 0;
        var completed = 0;
        var abandoned = 0;
        foreach (GameLibraryEntry source in scanned
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            GameLibraryEntry entry = state.Apply(source);
            switch (entry.CompletionStatus)
            {
                case LibraryCompletionStatus.Playing:
                    playing++;
                    break;
                case LibraryCompletionStatus.Completed:
                    completed++;
                    break;
                case LibraryCompletionStatus.Abandoned:
                    abandoned++;
                    break;
                default:
                    unset++;
                    break;
            }

            if (filter is null || entry.CompletionStatus == filter)
            {
                games.Add(ToCliCompletionEntry(entry));
            }
        }

        var result = new CliLibraryCompletionResult(
            Ok: true,
            statePath,
            scanned.Count,
            unset,
            playing,
            completed,
            abandoned,
            Updated: null,
            games);
        WriteLibraryCompletionOutput(options, result, folders);
        return 0;
    }

    private static int LibraryNoteCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state") ?? LibraryStateStore.DefaultPath;
        LibraryState state = LibraryStateStore.Load(statePath);
        var setText = options.Get("--set");
        var clear = HasFlag(args, "--clear");
        var game = options.Get("--game");
        if (setText is not null && clear)
        {
            throw new ArgumentException(
                "library note accepts either --set or --clear, not both.",
                nameof(args));
        }

        if (setText is not null)
        {
            int setIndex = Array.FindIndex(
                args,
                arg => string.Equals(arg, "--set", StringComparison.OrdinalIgnoreCase));
            if (setIndex < 0
                || setIndex + 1 >= args.Length
                || args[setIndex + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "library note --set needs a note value. Use --clear to remove a note.",
                    nameof(args));
            }
        }

        if (setText is not null || clear)
        {
            if (string.IsNullOrWhiteSpace(game))
            {
                throw new ArgumentException(
                    "library note --set/--clear needs --game <disc path>.",
                    nameof(args));
            }

            string path = ResolveExistingLibraryPath(game, "library note");
            GameLibraryEntry? inspected = GameLibraryScanner.Inspect(path);
            if (inspected is null)
            {
                throw new ArgumentException(
                    "library note --game needs a supported disc image.",
                    nameof(args));
            }

            string stored = state.SetNotes(
                inspected.GameId,
                inspected.Path,
                clear ? string.Empty : setText);
            LibraryStateStore.Save(state, statePath);
            GameLibraryEntry decorated = state.Apply(inspected);
            var updated = new CliLibraryNoteResult(
                Ok: true,
                statePath,
                Total: 1,
                WithNotes: stored.Length == 0 ? 0 : 1,
                Updated: inspected.Path,
                Games: [ToCliNoteEntry(decorated)]);
            WriteLibraryNoteOutput(options, updated);
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(game))
        {
            string path = ResolveExistingLibraryPath(game, "library note");
            GameLibraryEntry? inspected = GameLibraryScanner.Inspect(path);
            if (inspected is null)
            {
                throw new ArgumentException(
                    "library note --game needs a supported disc image.",
                    nameof(args));
            }

            GameLibraryEntry decorated = state.Apply(inspected);
            var result = new CliLibraryNoteResult(
                Ok: true,
                statePath,
                Total: 1,
                WithNotes: decorated.HasNotes ? 1 : 0,
                Updated: null,
                Games: [ToCliNoteEntry(decorated)]);
            WriteLibraryNoteOutput(options, result);
            return 0;
        }

        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(candidate => !string.IsNullOrWhiteSpace(candidate)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library note needs --game, --folder, or at least one configured library folder.",
                nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        var query = options.Get("--query")?.Trim() ?? string.Empty;
        var includeAll = HasFlag(args, "--all");
        var withNotes = 0;
        var games = new List<CliLibraryNoteEntry>(scanned.Count);
        foreach (GameLibraryEntry source in scanned
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            GameLibraryEntry entry = state.Apply(source);
            if (entry.HasNotes)
            {
                withNotes++;
            }

            if ((!includeAll && !entry.HasNotes)
                || (query.Length > 0 && !entry.Notes.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            games.Add(ToCliNoteEntry(entry));
        }

        var listed = new CliLibraryNoteResult(
            Ok: true,
            statePath,
            scanned.Count,
            withNotes,
            Updated: null,
            games);
        WriteLibraryNoteOutput(options, listed, folders);
        return 0;
    }

    private static string ResolveExistingLibraryPath(string game, string command)
    {
        string path;
        try
        {
            path = Path.GetFullPath(game);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            throw new ArgumentException(
                $"{command} --game: '{game}' is not a valid path.",
                nameof(command),
                exception);
        }

        if (!File.Exists(path))
        {
            throw new ArgumentException($"{command} --game: '{game}' was not found.", nameof(command));
        }

        return path;
    }

    private static CliLibraryNoteEntry ToCliNoteEntry(GameLibraryEntry entry)
    {
        return new CliLibraryNoteEntry(
            entry.Path,
            entry.GameId,
            entry.Name,
            entry.Notes);
    }

    private static void WriteLibraryNoteOutput(
        ParsedOptions options,
        CliLibraryNoteResult result,
        IReadOnlyList<string>? folders = null)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryNoteResult));
            return;
        }

        if (folders is not null)
        {
            Console.WriteLine($"library:     {string.Join(", ", folders)}");
        }

        Console.WriteLine($"state:       {result.StatePath}");
        Console.WriteLine($"games:       {result.Total}");
        Console.WriteLine($"notes:       {result.WithNotes}");
        if (result.Updated is not null)
        {
            Console.WriteLine($"updated:     {result.Updated}");
        }

        foreach (CliLibraryNoteEntry entry in result.Games)
        {
            Console.WriteLine(entry.Notes.Length == 0
                ? $"{entry.GameName}: (no note) {entry.Path}"
                : $"{entry.GameName}: {entry.Notes}");
        }
    }

    private static int LibraryDataCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var game = options.Get("--game");
        if (string.IsNullOrWhiteSpace(game))
        {
            throw new ArgumentException(
                "library data needs --game <disc path>.",
                nameof(args));
        }

        string path;
        try
        {
            path = Path.GetFullPath(game);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            throw new ArgumentException(
                $"library data --game: '{game}' is not a valid path.",
                nameof(args),
                exception);
        }

        if (!File.Exists(path))
        {
            throw new ArgumentException(
                $"library data --game: '{game}' was not found.",
                nameof(args));
        }

        AppSettings settings = AppSettingsStore.Load();
        GameLibraryEntry? entry = GameLibraryScanner.Inspect(
            path,
            coverDirectory: options.Get("--covers") ?? settings.CoverDirectory);
        if (entry is null)
        {
            throw new ArgumentException(
                "library data --game needs a supported disc image.",
                nameof(args));
        }

        GameDataService service = CreateGameDataService(settings, options);
        GameDataUsage usage = service.Inspect(GameDataGame.FromEntry(entry));
        CliLibraryDataResult result = ToCliLibraryDataResult(usage);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryDataResult));
            return 0;
        }

        Console.WriteLine($"game:        {usage.Game.GameName} ({usage.Game.GameId})");
        Console.WriteLine($"disc:        {usage.Game.DiscPath}");
        Console.WriteLine($"total:       {result.TotalSize}");
        foreach (GameDataCategoryUsage category in usage.Categories)
        {
            Console.WriteLine(
                $"{category.DisplayName,-14} {category.FileCount,3} item(s) {GameDataUsage.FormatBytes(category.TotalBytes),10}");
        }

        return 0;
    }

    private static int LibraryCleanCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        bool dryRun = options.Get("--dry-run") is not null;
        bool confirm = options.Get("--confirm") is not null;
        if (!dryRun && !confirm)
        {
            throw new ArgumentException(
                "library clean needs --dry-run for a preview or --confirm to delete.",
                nameof(args));
        }

        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(candidate => !string.IsNullOrWhiteSpace(candidate)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library clean needs --folder or at least one configured library folder.",
                nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException(
                "No supported disc images were found; refusing to clean data without a library baseline.",
                nameof(args));
        }

        GameDataService service = CreateGameDataService(settings, options);
        GameDataOrphanScan scan = service.ScanOrphans(scanned.Select(GameDataGame.FromEntry));
        GameDataDeleteResult deletion = dryRun
            ? new GameDataDeleteResult(0, 0, [], [])
            : service.CleanOrphans(scan);
        if (service.ConsumeSettingsChanged())
        {
            SettingsPersistence.Save(settings);
        }

        CliLibraryCleanResult result = ToCliLibraryCleanResult(dryRun, scan, deletion);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryCleanResult));
            return result.Ok ? 0 : 1;
        }

        Console.WriteLine($"library:     {string.Join(", ", folders)}");
        Console.WriteLine($"orphans:     {result.Orphans} item(s) {result.Size}");
        foreach (CliLibraryCleanEntry entry in result.Entries)
        {
            var refusal = entry.CanDelete ? string.Empty : $" (refused: {entry.RefusalReason})";
            Console.WriteLine(
                $"[{entry.Category}] {entry.Path} {entry.Size} {entry.Description}{refusal}");
        }

        if (dryRun)
        {
            Console.WriteLine("dry run:     nothing was deleted.");
        }
        else
        {
            Console.WriteLine($"deleted:     {result.Deleted} item(s) {result.FreedSize}");
        }

        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine($"error: {error}");
        }

        return result.Ok ? 0 : 1;
    }

    private static GameDataService CreateGameDataService(AppSettings settings, ParsedOptions options)
    {
        GameDataOptions dataOptions = GameDataOptions.FromSettings(settings);
        dataOptions.SaveDirectory = options.Get("--save") ?? dataOptions.SaveDirectory;
        dataOptions.ScreenshotDirectory = options.Get("--screenshots") ?? dataOptions.ScreenshotDirectory;
        dataOptions.CheatsDirectory = options.Get("--cheats") ?? dataOptions.CheatsDirectory;
        dataOptions.CoverDirectory = options.Get("--covers") ?? dataOptions.CoverDirectory;
        dataOptions.CoverCacheDirectory = options.Get("--cover-cache") ?? dataOptions.CoverCacheDirectory;
        dataOptions.MetadataPath = options.Get("--metadata") ?? dataOptions.MetadataPath;
        dataOptions.LibraryStatePath = options.Get("--state") ?? dataOptions.LibraryStatePath;
        return new GameDataService(dataOptions);
    }

    private static CliLibraryDataResult ToCliLibraryDataResult(GameDataUsage usage)
    {
        var categories = usage.Categories
            .Select(category => new CliGameDataCategory(
                category.Category.ToString(),
                category.DisplayName,
                category.FileCount,
                category.TotalBytes,
                GameDataUsage.FormatBytes(category.TotalBytes),
                category.Items.Select(ToCliGameDataEntry).ToArray()))
            .ToArray();
        return new CliLibraryDataResult(
            Ok: true,
            usage.Game.GameId,
            usage.Game.GameName,
            usage.Game.DiscPath,
            usage.TotalBytes,
            usage.TotalSizeText,
            categories);
    }

    private static CliGameDataEntry ToCliGameDataEntry(GameDataItem item)
    {
        return new CliGameDataEntry(
            item.Kind.ToString(),
            item.Path,
            item.Key,
            item.Size,
            GameDataUsage.FormatBytes(item.Size),
            item.Description,
            item.CanDelete,
            item.RefusalReason);
    }

    private static CliLibraryCleanResult ToCliLibraryCleanResult(
        bool dryRun,
        GameDataOrphanScan scan,
        GameDataDeleteResult deletion)
    {
        var entries = scan.Items
            .Select(item => new CliLibraryCleanEntry(
                item.Category.ToString(),
                item.Kind.ToString(),
                item.Path,
                item.Key,
                item.Size,
                GameDataUsage.FormatBytes(item.Size),
                item.Description,
                item.CanDelete,
                item.RefusalReason))
            .ToArray();
        string[] refused = dryRun
            ? scan.Items
                .Where(item => !item.CanDelete)
                .Select(item => $"{item.Path}: {item.RefusalReason}")
                .ToArray()
            : deletion.Refused.ToArray();
        return new CliLibraryCleanResult(
            deletion.Ok,
            dryRun,
            scan.Count,
            scan.TotalBytes,
            scan.TotalSizeText,
            deletion.Deleted,
            deletion.BytesFreed,
            GameDataUsage.FormatBytes(deletion.BytesFreed),
            entries,
            refused,
            deletion.Errors.ToArray());
    }

    private static CliLibraryCompletionEntry ToCliCompletionEntry(GameLibraryEntry entry)
    {
        return new CliLibraryCompletionEntry(
            entry.Path,
            entry.GameId,
            entry.Name,
            entry.CompletionStatus.ToString(),
            entry.CompletedAtUtc?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty);
    }

    private static void WriteLibraryCompletionOutput(
        ParsedOptions options,
        CliLibraryCompletionResult result,
        IReadOnlyList<string>? folders = null)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryCompletionResult));
            return;
        }

        if (folders is not null)
        {
            Console.WriteLine($"library:     {string.Join(", ", folders)}");
        }

        Console.WriteLine($"state:       {result.StatePath}");
        Console.WriteLine($"games:       {result.Total}");
        Console.WriteLine($"unset:       {result.Unset}");
        Console.WriteLine($"playing:     {result.Playing}");
        Console.WriteLine($"completed:   {result.Completed}");
        Console.WriteLine($"abandoned:   {result.Abandoned}");
        if (result.Updated is not null)
        {
            Console.WriteLine($"updated:     {result.Updated}");
        }

        foreach (CliLibraryCompletionEntry entry in result.Games)
        {
            var completedAt = entry.CompletedAtUtc.Length == 0 ? string.Empty : $" completedAt={entry.CompletedAtUtc}";
            Console.WriteLine($"[{entry.Status}] {entry.GameName}{completedAt} {entry.Path}");
        }
    }

    private static LibraryCompletionStatus? ParseCompletionStatus(string? value)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return null;
        }

        return Enum.TryParse(normalized, ignoreCase: true, out LibraryCompletionStatus status)
               && Enum.IsDefined(status)
            ? status
            : null;
    }
}
