using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Storage;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class NvramCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "nvram needs path, list, export, import, or reset.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        var directory = options.Get("--dir") ?? AppSettingsStore.DefaultDirectory;
        var mode = ParseNvramStorageMode(options.Get("--mode"));
        var version = ParseNvramVersion(options.Get("--version"));
        var discPath = options.Positional;
        string? gameId = null;
        if (discPath is not null)
        {
            using IDiscSource disc = DiscImageFactory.Open(discPath, logger: Logger);
            gameId = GameId.Compute(disc);
        }

        switch (subcommand)
        {
            case "path":
                {
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    var exists = File.Exists(path);
                    var length = exists ? new FileInfo(path).Length : 0;
                    var result = new CliNvramPathResult(
                        Ok: true,
                        Path: path,
                        Mode: mode == NvramStorageMode.PerGame ? "per-game" : "global",
                        Version: version,
                        GameId: gameId,
                        Exists: exists,
                        Length: length);
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliNvramPathResult));
                    }
                    else
                    {
                        Console.WriteLine($"path:     {result.Path}");
                        Console.WriteLine($"mode:     {result.Mode}");
                        Console.WriteLine($"version:  {result.Version}");
                        Console.WriteLine($"game:     {result.GameId ?? "(shared)"}");
                        Console.WriteLine($"exists:   {(result.Exists ? "yes" : "no")}");
                        Console.WriteLine($"size:     {result.Length} bytes");
                    }

                    return 0;
                }

            case "list":
                {
                    IReadOnlyList<NvramFile> files = NvramLayout.Enumerate(directory);
                    var entries = files
                        .Select(file => new CliNvramEntry(
                            Path: file.Path,
                            Mode: file.Mode == NvramStorageMode.PerGame ? "per-game" : "global",
                            Version: file.Version,
                            GameId: file.GameId,
                            Length: file.Length,
                            LastWriteTimeUtc: file.LastWriteTimeUtc))
                        .ToArray();
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(
                            new CliNvramListResult(true, Path.GetFullPath(directory), entries),
                            CliJsonContext.Default.CliNvramListResult));
                    }
                    else
                    {
                        Console.WriteLine($"directory: {Path.GetFullPath(directory)}");
                        if (entries.Length == 0)
                        {
                            Console.WriteLine("(no NVRAM images)");
                        }

                        foreach (CliNvramEntry entry in entries)
                        {
                            var saved = entry.LastWriteTimeUtc?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "unknown";
                            var game = string.IsNullOrEmpty(entry.GameId) ? "shared" : entry.GameId;
                            Console.WriteLine(
                                $"{entry.Mode,-8} v{entry.Version} {game,-32} {entry.Length,8} bytes  {saved}  {entry.Path}");
                        }
                    }

                    return 0;
                }

            case "export":
                {
                    var output = options.Get("--out")
                        ?? throw new ArgumentException("nvram export needs --out <path>.", nameof(args));
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    NvramImage image = LoadNvramImage(
                        path,
                        NvramLayout.GetFallbackPaths(directory, mode, version, gameId));
                    var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(output));
                    if (!string.IsNullOrEmpty(outputDirectory))
                    {
                        Directory.CreateDirectory(outputDirectory);
                    }

                    image.Save(output);
                    WriteNvramActionResult(options, "export", output, path, image.Data.Length);
                    return 0;
                }

            case "import":
                {
                    var input = options.Get("--in")
                        ?? throw new ArgumentException("nvram import needs --in <path>.", nameof(args));
                    NvramImage image = NvramImage.Load(input);
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    using (var store = new NvramStore(path))
                    {
                        store.Save(image.Data.Span);
                    }

                    WriteNvramActionResult(options, "import", path, input, image.Data.Length);
                    return 0;
                }

            case "reset":
                {
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    using (var store = new NvramStore(path))
                    {
                        store.Reset();
                    }

                    WriteNvramActionResult(options, "reset", path, null, EmulatorConstants.NvramSize);
                    return 0;
                }

            default:
                throw new ArgumentException(
                    $"Unknown nvram subcommand '{subcommand}'. Use path, list, export, import, or reset.",
                    nameof(args));
        }
    }

    private static void WriteNvramActionResult(
        ParsedOptions options,
        string action,
        string path,
        string? source,
        long length)
    {
        var result = new CliNvramActionResult(true, action, path, source, length);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliNvramActionResult));
        }
        else
        {
            Console.WriteLine($"{action}: {path}");
            if (!string.IsNullOrEmpty(source))
            {
                Console.WriteLine($"source: {source}");
            }

            Console.WriteLine($"size:   {length} bytes");
        }
    }
}
