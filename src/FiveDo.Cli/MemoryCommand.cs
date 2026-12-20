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

internal static class MemoryCommand
{
    internal static int CheatSearch(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state")
            ?? throw new ArgumentException("cheat search needs --state <state-file>.", nameof(args));
        RamSearchSize size = ParseRamSearchSize(options.GetInt("--size", 32));
        int alignment = options.GetInt("--alignment", (int)size);
        var scanPath = options.Get("--scan");
        RamSearch search;
        if (scanPath is null)
        {
            search = new RamSearch(size, alignment);
        }
        else
        {
            RamSearchDocument document = JsonSerializer.Deserialize(
                    File.ReadAllText(scanPath),
                    CheatJsonContext.Default.RamSearchDocument)
                ?? throw new InvalidDataException("The RAM-search file is empty.");
            search = RamSearch.FromDocument(document);
        }

        var valueText = options.Get("--value");
        if (scanPath is null && valueText is null)
        {
            throw new ArgumentException("The first RAM scan needs --value <number>.", nameof(args));
        }

        uint value = valueText is null ? 0 : ParseCheatSearchValue(valueText);
        RamSearchComparison comparison = ParseRamSearchComparison(options.Get("--compare") ?? "equal");
        FiveDoMachine machine = new();
        machine.LoadStateFromFile(statePath);
        byte[] snapshot = RamSearch.Snapshot(machine.Memory.Ram, machine.Memory.RamSize);
        IReadOnlyList<RamSearchResult> results = scanPath is null
            ? search.FirstScan(snapshot, value)
            : search.NextScan(snapshot, comparison, value);
        var outputPath = options.Get("--out");
        if (outputPath is not null)
        {
            EnsureParentDirectory(outputPath);
            File.WriteAllText(
                outputPath,
                JsonSerializer.Serialize(search.ToDocument(), CheatJsonContext.Default.RamSearchDocument));
        }

        var entries = results
            .Take(1000)
            .Select(result => new CliRamSearchEntry(
                result.Address,
                result.Value,
                RamSearch.WriteCode(result, search.Size)))
            .ToArray();
        var result = new CliRamSearchResult(
            Ok: true,
            State: Path.GetFullPath(statePath),
            ScanInput: scanPath is null ? null : Path.GetFullPath(scanPath),
            ScanOutput: outputPath is null ? null : Path.GetFullPath(outputPath),
            Size: search.Size.ToString().ToLowerInvariant(),
            Alignment: search.Alignment,
            Comparison: comparison.ToString().ToLowerInvariant(),
            Count: results.Count,
            Truncated: search.Truncated,
            Results: entries);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliRamSearchResult));
        }
        else
        {
            Console.WriteLine($"state:  {result.State}");
            Console.WriteLine($"scan:   {result.Size}, alignment {result.Alignment}, {result.Count} result(s)");
            if (result.Truncated)
            {
                Console.WriteLine("note:   the first 100,000 candidates were kept; narrow the scan.");
            }

            foreach (CliRamSearchEntry entry in entries)
            {
                Console.WriteLine($"0x{entry.Address:x8} = 0x{entry.Value:x8}  {entry.WriteCode}");
            }

            if (result.ScanOutput is not null)
            {
                Console.WriteLine($"saved:  {result.ScanOutput}");
            }
        }

        return 0;
    }

    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "memory needs read or search.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state")
            ?? throw new ArgumentException("memory needs --state <state-file>.", nameof(args));
        MemoryRegion region = ParseMemoryRegion(options.Get("--region") ?? "all");
        var machine = GameSessionBootstrapper.CreateMachine(EmulatorTuning.Default);
        machine.LoadStateFromFile(statePath);
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(
            machine.Memory.Ram,
            machine.Memory.Layout,
            machine.FramesExecuted,
            machine.Cpu.ProgramCounter);

        return subcommand switch
        {
            "read" => MemoryRead(options, snapshot, statePath, region),
            "search" => MemorySearch(options, snapshot, statePath, region),
            _ => throw new ArgumentException(
                $"Unknown memory command '{subcommand}'. Use read or search.",
                nameof(args)),
        };
    }

    private static int MemoryRead(
        ParsedOptions options,
        MemoryViewerSnapshot snapshot,
        string statePath,
        MemoryRegion region)
    {
        uint address = options.Get("--address") is { } addressText
            ? ParseCheatSearchValue(addressText)
            : 0;
        uint requestedLength = options.Get("--length") is { } lengthText
            ? ParseCheatSearchValue(lengthText)
            : 256;
        int bytesPerRow = options.GetInt("--bytes-per-row", MemoryViewerSnapshot.DefaultBytesPerRow);
        if (bytesPerRow is < 1 or > 64)
        {
            throw new ArgumentException("--bytes-per-row must be between 1 and 64.", nameof(options));
        }

        MemoryRegionInfo info = snapshot.GetRegion(region);
        if (address >= (uint)info.Length)
        {
            throw new ArgumentException(
                $"Address 0x{address:x8} is outside {info.Label} (0x00000000-0x{info.Length - 1:x8}).",
                nameof(options));
        }

        int available = info.Length - (int)address;
        int length = (int)Math.Min((uint)available, Math.Max(requestedLength, 1u));
        int rows = (length + bytesPerRow - 1) / bytesPerRow;
        string dump = snapshot.FormatDump(region, address, rows, bytesPerRow);
        var outputPath = options.Get("--out");
        if (outputPath is not null)
        {
            EnsureParentDirectory(outputPath);
            File.WriteAllText(outputPath, dump + Environment.NewLine);
        }

        var result = new CliMemoryReadResult(
            Ok: true,
            State: Path.GetFullPath(statePath),
            Region: FormatMemoryRegion(region),
            Address: address,
            Length: length,
            BytesPerRow: bytesPerRow,
            ProgramCounter: snapshot.ProgramCounter,
            Frame: snapshot.Frame,
            MemoryLayout: MemoryLayout.FormatDescription(snapshot.Layout.Configuration),
            Dump: dump,
            OutputPath: outputPath is null ? null : Path.GetFullPath(outputPath));
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliMemoryReadResult));
            return 0;
        }

        Console.WriteLine($"state:  {result.State}");
        Console.WriteLine($"region: {result.Region}  {result.MemoryLayout}  PC 0x{result.ProgramCounter:x8}  frame {result.Frame}");
        Console.WriteLine(result.Dump);
        if (result.OutputPath is not null)
        {
            Console.WriteLine($"saved:  {result.OutputPath}");
        }

        return 0;
    }

    private static int MemorySearch(
        ParsedOptions options,
        MemoryViewerSnapshot snapshot,
        string statePath,
        MemoryRegion region)
    {
        var valueText = options.Get("--value")
            ?? throw new ArgumentException("memory search needs --value <text-or-number>.", nameof(options));
        MemorySearchKind kind = ParseMemorySearchKind(options.Get("--type") ?? "string");
        bool ignoreCase = options.Get("--ignore-case") is not null;
        int limit = options.GetInt("--limit", MemoryViewerSearch.DefaultLimit);
        if (limit < 1)
        {
            throw new ArgumentException("--limit must be at least 1.", nameof(options));
        }

        IReadOnlyList<MemorySearchMatch> matches = MemoryViewerSearch.Find(
            snapshot,
            region,
            kind,
            valueText,
            ignoreCase,
            limit);
        var entries = matches
            .Select(match => new CliMemoryMatch(
                FormatMemoryRegion(match.Region),
                match.Address,
                match.AbsoluteAddress,
                match.Length,
                match.Preview))
            .ToArray();
        var result = new CliMemorySearchResult(
            Ok: true,
            State: Path.GetFullPath(statePath),
            Region: FormatMemoryRegion(region),
            Type: kind switch
            {
                MemorySearchKind.Text => "string",
                MemorySearchKind.Hex => "hex",
                MemorySearchKind.Byte => "byte",
                MemorySearchKind.Word => "word",
                _ => "dword",
            },
            Query: valueText,
            IgnoreCase: ignoreCase,
            Count: entries.Length,
            Truncated: entries.Length >= limit,
            Results: entries);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliMemorySearchResult));
            return 0;
        }

        Console.WriteLine($"state:  {result.State}");
        Console.WriteLine(
            $"search: {result.Region} {result.Type} \"{result.Query}\"  {result.Count} match(es)");
        if (result.Truncated)
        {
            Console.WriteLine($"note:   stopped at the {limit:N0}-match limit; raise --limit to see more.");
        }

        foreach (CliMemoryMatch match in entries)
        {
            Console.WriteLine(
                $"{match.Region,-4}  0x{match.Address:x8} (abs 0x{match.AbsoluteAddress:x8})  {match.Preview}");
        }

        return 0;
    }

    private static MemoryRegion ParseMemoryRegion(string text)
    {
        var normalized = text.Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        return normalized switch
        {
            "dram" => MemoryRegion.Dram,
            "vram" => MemoryRegion.Vram,
            "all" or "ram" or "cpu" or "ramvram" => MemoryRegion.All,
            _ => throw new ArgumentException(
                $"Unknown memory region '{text}'. Use dram, vram, or all.",
                nameof(text)),
        };
    }

    private static string FormatMemoryRegion(MemoryRegion region)
    {
        return region switch
        {
            MemoryRegion.Dram => "dram",
            MemoryRegion.Vram => "vram",
            _ => "all",
        };
    }

    private static MemorySearchKind ParseMemorySearchKind(string text)
    {
        var normalized = text.Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        return normalized switch
        {
            "string" or "text" or "ascii" => MemorySearchKind.Text,
            "hex" or "bytes" or "bytepattern" => MemorySearchKind.Hex,
            "8" or "byte" or "u8" => MemorySearchKind.Byte,
            "16" or "word" or "u16" => MemorySearchKind.Word,
            "32" or "dword" or "u32" => MemorySearchKind.Dword,
            _ => throw new ArgumentException(
                $"Unknown memory search type '{text}'. Use string, hex, byte, word, or dword.",
                nameof(text)),
        };
    }

    private static RamSearchSize ParseRamSearchSize(int bits)
    {
        return bits switch
        {
            8 => RamSearchSize.Byte,
            16 => RamSearchSize.Word,
            32 => RamSearchSize.Dword,
            _ => throw new ArgumentException("--size must be 8, 16, or 32.", nameof(bits)),
        };
    }

    private static RamSearchComparison ParseRamSearchComparison(string text)
    {
        var normalized = text.Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        normalized = normalized switch
        {
            "eq" or "==" => nameof(RamSearchComparison.Equal).ToLowerInvariant(),
            "ne" or "!=" => nameof(RamSearchComparison.NotEqual).ToLowerInvariant(),
            "lt" or "<" => nameof(RamSearchComparison.Less).ToLowerInvariant(),
            "le" or "<=" => nameof(RamSearchComparison.LessOrEqual).ToLowerInvariant(),
            "gt" or ">" => nameof(RamSearchComparison.Greater).ToLowerInvariant(),
            "ge" or ">=" => nameof(RamSearchComparison.GreaterOrEqual).ToLowerInvariant(),
            _ => normalized,
        };
        return Enum.TryParse(normalized, ignoreCase: true, out RamSearchComparison comparison)
            && Enum.IsDefined(comparison)
            ? comparison
            : throw new ArgumentException(
                $"Unknown RAM comparison '{text}'. Use equal, not-equal, less, less-or-equal, greater, greater-or-equal, changed, unchanged, increased, or decreased.",
                nameof(text));
    }

    private static uint ParseCheatSearchValue(string text)
    {
        var value = text.Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return uint.Parse(value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        if (value.StartsWith("0d", StringComparison.OrdinalIgnoreCase))
        {
            return uint.Parse(value[2..], NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        return uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : uint.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}
