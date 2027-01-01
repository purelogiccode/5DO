using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Storage;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class PatchCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "patch needs a subcommand: list, enable, disable, import, inspect, scan, or verify.",
                nameof(args));
        }

        if (string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
        {
            var rewritten = new string[args.Length + 1];
            rewritten[0] = "disc";
            rewritten[1] = "patch";
            rewritten[2] = "inspect";
            Array.Copy(args, 2, rewritten, 3, args.Length - 2);
            return DiscPatchCommand.Inspect(rewritten);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        string patchDirectory = GamePatchStore.ResolveDirectory(options.Get("--patch-dir"));
        var json = options.Json;
        if (string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
        {
            return PatchListCommand(args, options, patchDirectory, json);
        }

        if (string.Equals(args[1], "enable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(args[1], "disable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(args[1], "remove", StringComparison.OrdinalIgnoreCase))
        {
            return PatchToggleCommand(args, options, patchDirectory, json, args[1]);
        }

        if (string.Equals(args[1], "import", StringComparison.OrdinalIgnoreCase))
        {
            return PatchImportCommand(args, options, patchDirectory, json);
        }

        if (string.Equals(args[1], "scan", StringComparison.OrdinalIgnoreCase))
        {
            return PatchScanCommand(args, options, patchDirectory, json);
        }

        if (string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase))
        {
            return PatchVerifyCommand(args, options, patchDirectory, json);
        }

        throw new ArgumentException($"Unknown patch subcommand '{args[1]}'.", nameof(args));
    }

    private static int PatchListCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        var entries = new List<CliGamePatchEntry>();
        var warnings = new List<string>();
        var errors = new List<string>();
        var setHash = string.Empty;
        if (gameId is not null)
        {
            GamePatchResolution resolution = GamePatchStore.Resolve(
                patchDirectory,
                gameId,
                verifyFiles: HasFlag(args, "--verify"));
            warnings.AddRange(resolution.Warnings);
            errors.AddRange(resolution.Errors);
            setHash = GamePatchStore.ComputeSetHash(resolution.Entries);
            entries.AddRange(resolution.Entries.Select(ToCliGamePatchEntry));
        }
        else
        {
            IEnumerable<string> documents = Directory.Exists(patchDirectory)
                ? Directory
                    .EnumerateFiles(patchDirectory, "*.json", SearchOption.TopDirectoryOnly)
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                : [];
            foreach (string documentPath in documents)
            {
                var documentGame = Path.GetFileNameWithoutExtension(documentPath);
                GamePatchDocument document = GamePatchStore.Load(patchDirectory, documentGame);
                foreach (GamePatchEntry entry in document.Patches)
                {
                    GamePatchEntry copy = entry.Clone();
                    copy.Origin = string.Equals(
                        GamePatchStore.NormalizeGameId(documentGame),
                        "global",
                        StringComparison.Ordinal)
                        ? "global"
                        : "game";
                    entries.Add(ToCliGamePatchEntry(copy));
                }
            }
        }

        var result = new CliGamePatchListResult(
            Ok: errors.Count == 0,
            GameId: gameId,
            PatchDirectory: patchDirectory,
            PatchSetHash: setHash,
            Patches: entries,
            Warnings: warnings,
            Errors: errors);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchListResult));
            return result.Ok ? 0 : 1;
        }

        Console.WriteLine($"patch directory: {patchDirectory}");
        if (gameId is not null)
        {
            Console.WriteLine($"game:            {gameId}");
            Console.WriteLine($"patch set:       {(setHash.Length == 0 ? "(none)" : setHash)}");
        }

        if (entries.Count == 0)
        {
            Console.WriteLine("No patch entries.");
        }
        else
        {
            Console.WriteLine($"{"enabled",-7} {"order",5} {"format",-8} {"origin",-6} id           name");
            foreach (CliGamePatchEntry entry in entries)
            {
                Console.WriteLine(
                    $"{(entry.Enabled ? "yes" : "no"),-7} {entry.Order,5} "
                    + $"{entry.Format,-8} {entry.Origin,-6} {entry.Id,-12} {entry.Name}");
            }
        }

        foreach (var warning in warnings)
        {
            Console.WriteLine($"warning: {warning}");
        }

        foreach (var error in errors)
        {
            Console.WriteLine($"error: {error}");
        }

        return result.Ok ? 0 : 1;
    }

    private static int PatchToggleCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json,
        string subcommand)
    {
        var entryId = options.Positional
            ?? throw new ArgumentException($"patch {subcommand} needs an entry ID.", nameof(args));
        var global = HasFlag(args, "--global");
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        if (!global && gameId is null)
        {
            throw new ArgumentException(
                $"patch {subcommand} needs --game <gameId|disc> or --global.",
                nameof(args));
        }

        var removed = string.Equals(subcommand, "remove", StringComparison.OrdinalIgnoreCase);
        var enabled = string.Equals(subcommand, "enable", StringComparison.OrdinalIgnoreCase);
        bool updated;
        if (removed)
        {
            updated = GamePatchStore.Remove(
                patchDirectory,
                global ? string.Empty : gameId!,
                entryId,
                global);
        }
        else
        {
            updated = GamePatchStore.SetEnabled(
                patchDirectory,
                global ? string.Empty : gameId!,
                entryId,
                enabled,
                global);
        }

        if (!updated)
        {
            throw new InvalidDataException($"Patch entry '{entryId}' was not found.");
        }

        var documentGame = global ? string.Empty : gameId!;
        string setHash = global
            ? GamePatchStore.ComputeSetHash([.. GamePatchStore.Load(patchDirectory, null).Patches])
            : GamePatchStore.ComputeSetHash(
                GamePatchStore.Resolve(patchDirectory, documentGame).Entries);
        var result = new CliGamePatchActionResult(
            Ok: true,
            GameId: global ? "global" : documentGame,
            EntryId: entryId,
            Enabled: enabled && !removed,
            Removed: removed,
            PatchSetHash: setHash);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchActionResult));
            return 0;
        }

        var action = removed ? "removed" : enabled ? "enabled" : "disabled";
        Console.WriteLine($"patch {entryId} {action} for {result.GameId}.");
        if (setHash.Length > 0)
        {
            Console.WriteLine($"patch set: {setHash}");
        }

        return 0;
    }

    private static int PatchImportCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        var patchPath = options.Positional
            ?? throw new ArgumentException("patch import needs a patch file path.", nameof(args));
        var global = HasFlag(args, "--global");
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        if (!global && gameId is null)
        {
            throw new ArgumentException(
                "patch import needs --game <gameId|disc> or --global.",
                nameof(options));
        }

        var games = new List<string>();
        var gamesOption = options.Get("--games");
        if (!string.IsNullOrWhiteSpace(gamesOption))
        {
            foreach (var value in gamesOption.Split(
                         [',', ';'],
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                games.Add(value);
            }
        }

        int? order = options.Get("--order") is null ? null : options.GetInt("--order", 0);
        GamePatchEntry entry = GamePatchStore.Import(
            patchDirectory,
            patchPath,
            global ? null : gameId,
            new GamePatchImportOptions
            {
                Name = options.Get("--name"),
                Group = options.Get("--group"),
                Author = options.Get("--author"),
                Notes = options.Get("--notes"),
                Enabled = HasFlag(args, "--enable"),
                Order = order,
                Games = games,
                ExpectedSha256 = options.Get("--sha256"),
            });
        entry.Origin = global ? "global" : "game";
        var detail = ToCliGamePatchEntry(entry);
        var result = new CliGamePatchImportResult(
            Ok: true,
            GameId: global ? "global" : gameId!,
            Entry: detail,
            Document: GamePatchStore.ResolveDocumentPath(patchDirectory, global ? null : gameId),
            PatchDirectory: patchDirectory);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchImportResult));
            return 0;
        }

        Console.WriteLine($"imported {detail.Name} as {detail.Id}.");
        Console.WriteLine($"file:     {detail.File}");
        Console.WriteLine($"sha256:   {detail.Sha256}");
        Console.WriteLine($"document: {result.Document}");
        Console.WriteLine(detail.Enabled ? "The patch is enabled." : "The patch is disabled.");
        return 0;
    }

    private static int PatchScanCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        string directory = options.Positional is null
            ? patchDirectory
            : GamePatchStore.ResolveDirectory(options.Positional);
        IReadOnlyList<GamePatchScanItem> items = GamePatchStore.Scan(
            directory,
            recursive: !HasFlag(args, "--no-recursive"));
        if (HasFlag(args, "--import"))
        {
            var global = HasFlag(args, "--global");
            string? gameId = ResolveGameIdValue(options.Get("--game"));
            if (!global && gameId is null)
            {
                throw new ArgumentException(
                    "patch scan --import needs --game <gameId|disc> or --global.",
                    nameof(args));
            }

            foreach (GamePatchScanItem item in items)
            {
                _ = GamePatchStore.Import(
                    patchDirectory,
                    item.Path,
                    global ? null : gameId,
                    new GamePatchImportOptions
                    {
                        Enabled = HasFlag(args, "--enable"),
                    });
            }

            if (!json)
            {
                Console.WriteLine($"Imported {items.Count} patch file(s).");
            }
        }

        var result = new CliGamePatchScanResult(
            Ok: true,
            Directory: Path.GetFullPath(directory),
            Patches: items
                .Select(item => new CliGamePatchScanItem(
                    item.Path,
                    item.Format.ToString().ToLowerInvariant(),
                    item.Bytes,
                    item.Sha256))
                .ToArray());
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchScanResult));
            return 0;
        }

        Console.WriteLine($"directory: {result.Directory}");
        Console.WriteLine($"patches:   {result.Patches.Count}");
        foreach (CliGamePatchScanItem item in result.Patches)
        {
            Console.WriteLine(
                $"{item.Format,-8} {item.Bytes,12} {item.Sha256} {item.Path}");
        }

        return 0;
    }

    private static int PatchVerifyCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        if (gameId is null)
        {
            throw new ArgumentException(
                "patch verify needs --game <gameId|disc>.",
                nameof(args));
        }

        var verifyFiles = !HasFlag(args, "--no-files");
        GamePatchResolution resolution = GamePatchStore.Resolve(patchDirectory, gameId, verifyFiles);
        var errors = new List<string>(resolution.Errors);
        var warnings = new List<string>(resolution.Warnings);
        var sourcePath = options.Get("--source");
        string? sourceSha = null;
        string? targetSha = null;
        long? sourceBytes = null;
        long? targetBytes = null;
        var setHash = GamePatchStore.ComputeSetHash(resolution.Entries);
        if (!string.IsNullOrWhiteSpace(sourcePath))
        {
            using IDiscSource disc = DiscImageFactory.Open(sourcePath, logger: Logger);
            sourceSha = DiscContentHash.Compute(disc);
            sourceBytes = (long)disc.SectorCount * disc.SectorSize;
            if (errors.Count == 0)
            {
                try
                {
                    GamePatchApplyResult? applied = GamePatchSet.Apply(
                        disc,
                        patchDirectory,
                        resolution.Entries,
                        verifyFiles);
                    if (applied is null)
                    {
                        targetSha = sourceSha;
                        targetBytes = sourceBytes;
                    }
                    else
                    {
                        setHash = applied.PatchSetHash;
                        targetSha = DiscContentHash.Compute(applied.Disc);
                        targetBytes = (long)applied.Disc.SectorCount * applied.Disc.SectorSize;
                        applied.Disc.Dispose();
                    }
                }
                catch (DiscPatchException exception)
                {
                    errors.Add(exception.Message);
                }
            }
        }

        var entryResults = resolution.Entries
            .Select(entry =>
            {
                GamePatchVerification verification = GamePatchStore.Verify(patchDirectory, entry);
                return new CliGamePatchVerificationItem(
                    verification.Entry.Id,
                    verification.Entry.Name,
                    verification.Exists,
                    verification.HashMatches,
                    verification.Path,
                    verification.Message);
            })
            .ToArray();
        var result = new CliGamePatchVerifyResult(
            Ok: errors.Count == 0,
            GameId: gameId,
            PatchDirectory: patchDirectory,
            PatchSetHash: setHash,
            Source: string.IsNullOrWhiteSpace(sourcePath) ? null : Path.GetFullPath(sourcePath),
            SourceBytes: sourceBytes,
            TargetBytes: targetBytes,
            SourceSha256: sourceSha,
            TargetSha256: targetSha,
            Entries: entryResults,
            Warnings: warnings,
            Errors: errors);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchVerifyResult));
            return result.Ok ? 0 : 1;
        }

        Console.WriteLine($"game:      {gameId}");
        Console.WriteLine($"patches:   {resolution.EnabledEntries.Count} enabled / {resolution.Entries.Count} total");
        Console.WriteLine($"patch set: {(setHash.Length == 0 ? "(none)" : setHash)}");
        foreach (CliGamePatchVerificationItem entry in entryResults)
        {
            Console.WriteLine(
                $"{(entry.HashMatches ? "ok" : "FAIL"),-4} {entry.Id,-12} {entry.Name}");
        }

        if (sourceSha is not null)
        {
            Console.WriteLine($"source:    {sourceSha}");
        }

        if (targetSha is not null)
        {
            Console.WriteLine($"target:    {targetSha}");
        }

        foreach (var warning in warnings)
        {
            Console.WriteLine($"warning: {warning}");
        }

        foreach (var error in errors)
        {
            Console.WriteLine($"error: {error}");
        }

        return result.Ok ? 0 : 1;
    }

    internal static GamePatchApplyResult? ApplyGamePatchesForRun(
        IDiscSource disc,
        string gameId,
        string patchDirectory,
        bool gamePatchesDisabled,
        List<string> adHocPatches,
        out string patchSetHash)
    {
        patchSetHash = string.Empty;
        if (gamePatchesDisabled)
        {
            if (adHocPatches.Count == 0)
            {
                return null;
            }

            if (!DiscPatch.SupportsInMemoryPatch(disc))
            {
                Console.Error.WriteLine(
                    "warning: runtime game patches need a single-track ISO/IMG source; "
                    + "this container was opened unpatched.");
                return null;
            }

            GamePatchApplyResult? adHocApplied = GamePatchSet.Apply(
                disc,
                patchDirectory,
                [],
                verifyFiles: false,
                adHocPatches);
            patchSetHash = adHocApplied?.PatchSetHash ?? string.Empty;
            return adHocApplied;
        }

        GamePatchResolution resolution = GamePatchStore.Resolve(
            patchDirectory,
            gameId,
            verifyFiles: true);
        foreach (var warning in resolution.Warnings)
        {
            Console.Error.WriteLine($"warning: {warning}");
        }

        if (!resolution.IsValid)
        {
            Console.Error.WriteLine(
                "warning: game patches were skipped: " + string.Join(" ", resolution.Errors));
            return null;
        }

        if (resolution.EnabledEntries.Count == 0 && adHocPatches.Count == 0)
        {
            return null;
        }

        if (!DiscPatch.SupportsInMemoryPatch(disc))
        {
            Console.Error.WriteLine(
                "warning: runtime game patches need a single-track ISO/IMG source; "
                + "this container was opened unpatched.");
            return null;
        }

        GamePatchApplyResult? applied = GamePatchSet.Apply(
            disc,
            patchDirectory,
            resolution.Entries,
            verifyFiles: true,
            adHocPatches);
        patchSetHash = applied?.PatchSetHash ?? GamePatchStore.ComputeSetHash(resolution.Entries);
        return applied;
    }

    internal static string DescribePatchSet(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(none)" : value;
    }

    internal static string? ResolveGameIdValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (File.Exists(text))
        {
            using IDiscSource disc = DiscImageFactory.Open(text, logger: Logger);
            if (disc.SectorCount < 2)
            {
                throw new ArgumentException(
                    $"The disc '{text}' is too small for a game ID.",
                    nameof(value));
            }

            return GameId.Compute(disc);
        }

        return GamePatchStore.NormalizeGameId(text);
    }

    internal static string NormalizePerGameId(string gameId)
    {
        var normalized = gameId.Trim().ToUpperInvariant();
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    internal static string DescribeSlotScope(string root, SaveStateSlotInfo slot)
    {
        string? slotDirectory = Path.GetDirectoryName(Path.GetFullPath(slot.StatePath));
        if (string.IsNullOrWhiteSpace(slotDirectory))
        {
            return "root";
        }

        string relative = Path.GetRelativePath(Path.GetFullPath(root), slotDirectory);
        return string.IsNullOrWhiteSpace(relative) || string.Equals(relative, ".", StringComparison.Ordinal)
            ? "root"
            : relative.Replace('\\', '/');
    }

    private static CliGamePatchEntry ToCliGamePatchEntry(GamePatchEntry entry)
    {
        return new CliGamePatchEntry(
            Id: entry.Id,
            Name: entry.Name,
            Group: entry.Group,
            Author: entry.Author,
            Notes: entry.Notes,
            File: entry.File,
            Format: entry.Format.ToString().ToLowerInvariant(),
            Sha256: entry.Sha256,
            SourceSha256: string.IsNullOrEmpty(entry.SourceSha256) ? null : entry.SourceSha256,
            TargetSha256: string.IsNullOrEmpty(entry.TargetSha256) ? null : entry.TargetSha256,
            Enabled: entry.Enabled,
            Order: entry.Order,
            Games: [.. entry.Games],
            Origin: entry.Origin);
    }
}
