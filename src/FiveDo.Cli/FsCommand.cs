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

internal static class FsCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 3)
        {
            throw new ArgumentException(
                "fs needs a subcommand and a disc path: fs list <disc> | fs extract <disc> --out <dir> [--filter <prefix>]", nameof(args));
        }

        var subcommand = args[1];
        var discPath = args[2];
        ParsedOptions options = Parse(args, startIndex: 3);
        using IDiscSource disc = DiscImageFactory.Open(discPath);
        OperaFileSystem fileSystem;
        try
        {
            fileSystem = OperaFileSystem.Mount(disc);
        }
        catch (InvalidDataException exception)
        {
            Logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The 3DO file system in {discPath} could not be parsed."),
                exception);
            throw new InvalidDataException(
                $"Cannot parse the 3DO file system in '{discPath}': {exception.Message}",
                exception);
        }

        if (string.Equals(subcommand, "list", StringComparison.OrdinalIgnoreCase))
        {
            if (options.Json)
            {
                var entries = new List<CliFsListEntry>(fileSystem.Entries.Count);
                foreach (OperaFileEntry entry in fileSystem.Entries)
                {
                    entries.Add(new CliFsListEntry(
                        Path: entry.Path,
                        Directory: entry.IsDirectory,
                        Size: entry.Size,
                        Lba: entry.Lba));
                }

                Console.WriteLine(JsonSerializer.Serialize(
                    new CliFsListResult(true, entries),
                    CliJsonContext.Default.CliFsListResult));
                return 0;
            }

            Console.WriteLine($"volume={fileSystem.Label} entries={fileSystem.Entries.Count}");
            foreach (OperaFileEntry entry in fileSystem.Entries)
            {
                var indent = new string(' ', entry.Path.Count(c => c is '\\' or '/') * 2);
                var kind = entry.IsDirectory ? "[D]" : "[F]";
                Console.WriteLine($"{indent}{kind} {entry.Name} {entry.Size} lba={entry.Lba}");
            }

            return 0;
        }

        if (!string.Equals(subcommand, "extract", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("fs needs the 'list' or 'extract' subcommand.", nameof(args));
        }

        var outputDirectory = options.Get("--out")
            ?? throw new ArgumentException("fs extract needs --out <directory>.", nameof(args));
        var filter = options.Get("--filter");
        outputDirectory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outputDirectory);
        var buffer = new byte[1 << 20];
        var extracted = 0;
        foreach (OperaFileEntry entry in fileSystem.Entries)
        {
            if (entry.IsDirectory)
            {
                continue;
            }

            var relative = entry.Path.TrimStart('\\', '/').Replace('\\', '/');
            if (filter is not null
                && !relative.StartsWith(filter.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var destination = Path.GetFullPath(Path.Combine(outputDirectory, relative));
            string normalizedOutput = outputDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            StringComparison pathComparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!destination.StartsWith(normalizedOutput + Path.DirectorySeparatorChar, pathComparison)
                && !string.Equals(destination, normalizedOutput, pathComparison))
            {
                throw new InvalidDataException($"The file entry '{entry.Path}' escapes the output directory.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using (FileStream output = File.Create(destination))
            {
                long offset = 0;
                int read;
                while ((read = fileSystem.ReadFile(entry, offset, buffer)) > 0)
                {
                    output.Write(buffer, 0, read);
                    offset += read;
                }
            }

            extracted++;
            if (!options.Json)
            {
                Console.WriteLine($"{relative} {entry.Size} bytes");
            }
        }

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliFsExtractResult(true, extracted, outputDirectory),
                CliJsonContext.Default.CliFsExtractResult));
        }

        return 0;
    }
}
