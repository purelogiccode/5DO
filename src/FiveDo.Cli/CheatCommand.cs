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

internal static class CheatCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "cheat needs list, add, enable, disable, remove, import, or export.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        if (string.Equals(subcommand, "search", StringComparison.Ordinal))
        {
            return MemoryCommand.CheatSearch(args);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var directory = CheatStore.ResolveDirectory(options.Get("--dir"));
        var gameId = options.Get("--game");
        if (string.IsNullOrWhiteSpace(gameId) && options.Positional is not null)
        {
            using IDiscSource disc = DiscImageFactory.Open(options.Positional);
            gameId = GameId.Compute(disc);
        }

        if (string.IsNullOrWhiteSpace(gameId))
        {
            throw new ArgumentException("cheat needs --game <id> or a disc path.", nameof(args));
        }

        var path = CheatStore.ResolvePath(directory, gameId);
        switch (subcommand)
        {
            case "list":
                {
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    var entries = set.Entries
                        .Select(entry => new CliCheatEntry(
                            entry.Name,
                            entry.Description,
                            entry.Code,
                            entry.Enabled,
                            entry.Error.Length == 0 ? null : entry.Error))
                        .ToArray();
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(
                            new CliCheatListResult(true, path, CheatStore.NormalizeGameId(gameId), entries),
                            CliJsonContext.Default.CliCheatListResult));
                    }
                    else
                    {
                        Console.WriteLine($"path:  {path}");
                        Console.WriteLine($"game:  {CheatStore.NormalizeGameId(gameId)}");
                        if (entries.Length == 0)
                        {
                            Console.WriteLine("(no cheats)");
                        }

                        foreach (CliCheatEntry entry in entries)
                        {
                            var state = entry.Enabled ? "on " : "off";
                            Console.WriteLine(
                                $"{state}  {entry.Name}  {entry.Code}"
                                + (entry.Error is null ? string.Empty : $"  error={entry.Error}"));
                        }
                    }

                    return 0;
                }

            case "add":
                {
                    var name = options.Get("--name")
                        ?? throw new ArgumentException("cheat add needs --name <name>.", nameof(args));
                    var code = options.Get("--code")
                        ?? throw new ArgumentException("cheat add needs --code <code>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    CheatEntry entry = set.Add(
                        name,
                        options.Get("--description") ?? string.Empty,
                        code,
                        enabled: !HasFlag(args, "--disabled"));
                    CheatStore.Save(path, CheatDocument.FromSet(gameId, set));
                    WriteCheatActionResult(options, "add", path, gameId, entry.Name, set.Count);
                    return 0;
                }

            case "enable":
            case "disable":
                {
                    var name = options.Get("--name")
                        ?? throw new ArgumentException($"cheat {subcommand} needs --name <name>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    if (!set.SetEnabled(name, string.Equals(subcommand, "enable", StringComparison.Ordinal)))
                    {
                        throw new ArgumentException($"No cheat named '{name}' exists.", nameof(args));
                    }

                    CheatStore.Save(path, CheatDocument.FromSet(gameId, set));
                    WriteCheatActionResult(options, subcommand, path, gameId, name, set.Count);
                    return 0;
                }

            case "remove":
                {
                    var name = options.Get("--name")
                        ?? throw new ArgumentException("cheat remove needs --name <name>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    if (!set.Remove(name))
                    {
                        throw new ArgumentException($"No cheat named '{name}' exists.", nameof(args));
                    }

                    CheatStore.Save(path, CheatDocument.FromSet(gameId, set));
                    WriteCheatActionResult(options, "remove", path, gameId, name, set.Count);
                    return 0;
                }

            case "import":
                {
                    var input = options.Get("--in")
                        ?? throw new ArgumentException("cheat import needs --in <path>.", nameof(args));
                    var inputPath = Path.GetFullPath(input);
                    if (!File.Exists(inputPath))
                    {
                        throw new FileNotFoundException("The cheat import file was not found.", inputPath);
                    }

                    CheatDocument source = CheatStore.Load(inputPath, gameId);
                    CheatDocument target = CheatStore.Load(path, gameId);
                    MergeCheats(target, source);
                    CheatStore.Save(path, target);
                    WriteCheatActionResult(options, "import", path, gameId, null, target.Cheats.Count);
                    return 0;
                }

            case "export":
                {
                    var output = options.Get("--out")
                        ?? throw new ArgumentException("cheat export needs --out <path>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatStore.Save(Path.GetFullPath(output), document);
                    WriteCheatActionResult(options, "export", path, gameId, null, document.Cheats.Count);
                    return 0;
                }

            default:
                throw new ArgumentException(
                    $"Unknown cheat subcommand '{subcommand}'. Use list, add, enable, disable, remove, import, or export.",
                    nameof(args));
        }
    }

    private static void MergeCheats(CheatDocument target, CheatDocument source)
    {
        foreach (CheatEntry entry in source.Cheats)
        {
            CheatEntry? existing = target.Cheats.FirstOrDefault(
                item => string.Equals(item.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                target.Cheats.Add(entry.Clone());
            }
            else
            {
                existing.Description = entry.Description;
                existing.Code = entry.Code;
                existing.Enabled = entry.Enabled;
            }
        }
    }

    private static void WriteCheatActionResult(
        ParsedOptions options,
        string action,
        string path,
        string? gameId,
        string? name,
        int count)
    {
        var result = new CliCheatActionResult(
            true,
            action,
            path,
            CheatStore.NormalizeGameId(gameId),
            name,
            count);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliCheatActionResult));
        }
        else
        {
            Console.WriteLine($"{action}: {path}");
            Console.WriteLine($"game:  {result.GameId}");
            if (name is not null)
            {
                Console.WriteLine($"name:  {name}");
            }

            Console.WriteLine($"count: {count}");
        }
    }
}
