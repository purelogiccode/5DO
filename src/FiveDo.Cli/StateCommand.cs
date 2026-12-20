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
using static FiveDo.Cli.PatchCommand;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class StateCommand
{
    public static int Run(string[] args)
    {
        if (args.Length >= 2 && string.Equals(args[1], "slots", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions slotOptions = Parse(args, startIndex: 2);
            var directory = slotOptions.Positional ?? throw new ArgumentException("state slots needs a directory.", nameof(args));
            var slotCount = slotOptions.GetInt("--count", 10);
            SaveStateLayout.MigrateLegacyLayout(directory);
            IReadOnlyList<SaveStateSlotInfo> slots;
            if (!string.IsNullOrWhiteSpace(slotOptions.Get("--game")))
            {
                string? gameId = ResolveGameIdValue(slotOptions.Get("--game"));
                if (gameId is null)
                {
                    throw new ArgumentException(
                        "--game must be a 3DO game ID or disc path.",
                        nameof(args));
                }

                slots = SaveStateSlotManager.ForGame(directory, gameId, slotCount).List();
            }
            else
            {
                IReadOnlyList<SaveStateSlotManager> managers = SaveStateLayout.EnumerateAllSlotManagers(
                    directory,
                    slotCount);
                slots = managers.Count == 0
                    ? new SaveStateSlotManager(directory, slotCount).List()
                    : managers.SelectMany(manager => manager.List()).ToArray();
            }

            if (slotOptions.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    slots,
                    typeof(IReadOnlyList<SaveStateSlotInfo>),
                    CliHostJsonContext.Default));
            }
            else
            {
                bool filterByGame = !string.IsNullOrWhiteSpace(slotOptions.Get("--game"));
                foreach (SaveStateSlotInfo slot in slots)
                {
                    string scope = filterByGame ? string.Empty : $"[{DescribeSlotScope(directory, slot)}] ";
                    if (!slot.Exists)
                    {
                        Console.WriteLine($"{scope}slot {slot.Slot:D2}: empty");
                        continue;
                    }

                    var savedAt = slot.SavedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "unknown";
                    var name = string.IsNullOrWhiteSpace(slot.GameName) ? "(unnamed)" : slot.GameName;
                    Console.WriteLine(
                        $"{scope}slot {slot.Slot:D2}: {name}  frames={slot.FramesExecuted}  saved={savedAt}  "
                        + $"size={slot.FileSize}{(slot.Error.Length > 0 ? $"  error={slot.Error}" : string.Empty)}");
                }
            }

            return 0;
        }

        if (args.Length >= 2 && string.Equals(args[1], "diff", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions diffOptions = Parse(args, startIndex: 2);
            string[] paths = args.Skip(2)
                .Where(arg => !arg.StartsWith('-'))
                .Take(2)
                .ToArray();
            if (paths.Length != 2)
            {
                throw new ArgumentException("state diff needs two state paths.", nameof(args));
            }

            StateDiffResult diff = StateDiff.Compare(paths[0], paths[1]);
            if (diffOptions.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    diff,
                    CliHostJsonContext.Default.StateDiffResult));
            }
            else
            {
                Console.WriteLine($"a: v{diff.VersionA} frames={diff.FramesA} disc={diff.DiscHashA}");
                Console.WriteLine($"b: v{diff.VersionB} frames={diff.FramesB} disc={diff.DiscHashB}");
                Console.WriteLine($"changed: {diff.ChangedSections} of {diff.Sections.Count}");
                foreach (StateSectionDiff section in diff.Sections)
                {
                    if (section.IsSame)
                    {
                        Console.WriteLine(
                            $"  {section.Id:D2} {section.Name,-8} same  {section.LengthA} bytes  hash=0x{section.HashA:x8}");
                        continue;
                    }

                    var location = section.VersionA == 0
                        ? "only in b"
                        : section.VersionB == 0
                            ? "only in a"
                            : $"first={section.FirstDifference} differing={section.DifferingBytes}";
                    Console.WriteLine(
                        $"  {section.Id:D2} {section.Name,-8} DIFF  {section.LengthA}/{section.LengthB} bytes  "
                        + $"hash=0x{section.HashA:x8}/0x{section.HashB:x8}  {location}");
                }
            }

            return 0;
        }

        if (args.Length >= 2 && string.Equals(args[1], "import-4do", StringComparison.OrdinalIgnoreCase))
        {
            return StateImportFourDo(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "export-4do", StringComparison.OrdinalIgnoreCase))
        {
            return StateExportFourDo(args);
        }

        if (args.Length < 2 || !string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "state needs 'inspect <path>', 'diff <a> <b>', 'slots <dir>', "
                + "'import-4do <file> --bios <path>', or 'export-4do <state>'.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional ?? throw new ArgumentException("state inspect needs a path.", nameof(args));
        StateInfo info = StateInspector.Read(path);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(info, CliHostJsonContext.Default.StateInfo));
        }
        else
        {
            Console.WriteLine($"version:     {info.Version}");
            Console.WriteLine($"emulator:    {info.EmulatorVersion}");
            Console.WriteLine($"arm clock:   {info.ArmClock}");
            Console.WriteLine($"fix mode:    0x{info.FixMode:x8}");
            Console.WriteLine($"bios md5:    {info.BiosHash}");
            Console.WriteLine($"disc hash:   {info.DiscHash}");
            Console.WriteLine($"frames:      {info.FramesExecuted}");
            Console.WriteLine($"stored:      {info.StoredLength} bytes{(info.Compressed ? " (compressed sections)" : string.Empty)}");
            foreach (StateSectionInfo section in info.Sections)
            {
                Console.WriteLine(
                    $"section {section.Id}: v{section.Version}, {section.PayloadLength} bytes"
                    + (section.Compressed ? $" (stored {section.StoredLength}, compressed)" : string.Empty));
            }
        }

        return 0;
    }

    private static int StateImportFourDo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var input = options.Positional
            ?? throw new ArgumentException("state import-4do needs a .4dosav path.", nameof(args));
        BiosLoadResult bios = LoadBios(
            options.Get("--bios"),
            options.Get("--bios2"),
            options.Get("--bios-auto"),
            game: null,
            discPath: null,
            allowUnsignedDiscs: options.Get("--allow-unsigned-discs") is not null);
        if (bios.Image is null)
        {
            throw new ArgumentException(
                "state import-4do needs --bios <path> or --bios-auto <folder> to build the base state.",
                nameof(args));
        }

        var machine = GameSessionBootstrapper.CreateMachine(EmulatorTuning.Default);
        machine.LoadBios(bios.Image.Bios1.Span, bios.Image.Bios2.Span);
        machine.Reset();
        using var baseState = new MemoryStream();
        machine.SaveState(baseState, compress: false);

        byte[] imported = FourDoStateConverter.Import(
            File.ReadAllBytes(input),
            baseState.ToArray(),
            out IReadOnlyList<string> warnings);
        var output = options.Get("--out") ?? Path.ChangeExtension(input, ".tdos");
        EnsureParentDirectory(output);
        File.WriteAllBytes(output, imported);
        WriteFourDoStateResult(
            new CliFourDoStateResult(true, input, output, imported.LongLength, warnings),
            options.Json);
        return 0;
    }

    private static int StateExportFourDo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var input = options.Positional
            ?? throw new ArgumentException("state export-4do needs a 5DO state path.", nameof(args));
        byte[] exported = FourDoStateConverter.Export(
            File.ReadAllBytes(input),
            out IReadOnlyList<string> warnings);
        var output = options.Get("--out") ?? Path.ChangeExtension(input, ".4dosav");
        EnsureParentDirectory(output);
        File.WriteAllBytes(output, exported);
        WriteFourDoStateResult(
            new CliFourDoStateResult(true, input, output, exported.LongLength, warnings),
            options.Json);
        return 0;
    }

    private static void WriteFourDoStateResult(CliFourDoStateResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliFourDoStateResult));
            return;
        }

        Console.WriteLine($"{result.InputPath} -> {result.OutputPath} ({result.Bytes} bytes)");
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"note: {warning}");
        }
    }
}
