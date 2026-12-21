using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Storage;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class BiosCommand
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException("bios needs the 'info', 'list', 'scan', or 'select' subcommand.", nameof(args));
        }

        return args[1].ToLowerInvariant() switch
        {
            "info" => BiosInfo(args),
            "list" => BiosList(args),
            "scan" => BiosList(args),
            "discover" => BiosDiscover(args),
            "select" => BiosSelect(args),
            _ => throw new ArgumentException(
                $"Unknown bios subcommand '{args[1]}'. Supported: info, list, scan, discover, select.",
                nameof(args)),
        };
    }

    private static int BiosInfo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional ?? throw new ArgumentException("bios info needs a path.", nameof(args));
        var bios2Path = options.Get("--bios2");
        BiosProfile profile = BiosLibrary.Describe(path);
        BiosImage? image = profile.IsPrimary ? BiosImage.Load(path, bios2Path) : null;
        var result = new CliBiosInfoResult(
            Ok: true,
            Path: path,
            Size: checked((int)profile.Size),
            Md5: profile.Md5,
            Anvil: profile.IsAnvil,
            AnvilKind: image?.AnvilKind ?? 0,
            Name: profile.Name,
            Kind: profile.Kind.ToString(),
            Territory: profile.Territory.ToString(),
            VideoStandard: profile.VideoStandard.ToString(),
            Region: profile.RegionLabel,
            Kanji: profile.IsKanji,
            Patched: profile.IsPatched,
            RsaDisabled: profile.IsRsaDisabled,
            RsaPatchSites: image?.RsaPatchSites ?? 0,
            Preference: profile.Preference,
            Notes: profile.Notes,
            Md5Bios2: image?.Md5Bios2 ?? string.Empty);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBiosInfoResult));
        }
        else
        {
            Console.WriteLine($"path:     {result.Path}");
            Console.WriteLine($"size:     {result.Size}");
            Console.WriteLine($"md5:      {result.Md5}");
            Console.WriteLine($"name:     {result.Name}");
            Console.WriteLine($"kind:     {result.Kind}");
            Console.WriteLine($"region:   {result.Region}");
            Console.WriteLine($"kanji:    {result.Kanji}");
            Console.WriteLine($"anvil:    {result.Anvil} (kind {result.AnvilKind})");
            Console.WriteLine($"patched:  {result.Patched}");
            Console.WriteLine($"no rsa:   {result.RsaDisabled} (patch sites {result.RsaPatchSites})");
            Console.WriteLine($"md5 bios2: {result.Md5Bios2}");
            Console.WriteLine($"notes:    {result.Notes}");
        }

        return 0;
    }

    private static int BiosList(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var folder = options.Positional ?? throw new ArgumentException("bios list/scan needs a folder.", nameof(args));
        var recursive = HasFlag(args, "--recursive");
        BiosLibrary library = BiosLibrary.Scan(folder, recursive: recursive);
        var profiles = library.Profiles.Select(CliBiosProfileResult.FromProfile).ToArray();
        var result = new CliBiosScanResult(
            Ok: true,
            Folder: Path.GetFullPath(folder),
            PrimaryCount: library.Primaries.Count,
            SecondaryCount: library.Secondaries.Count,
            ErrorCount: library.Errors.Count,
            Profiles: profiles,
            Errors: library.Errors);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBiosScanResult));
        }
        else
        {
            Console.WriteLine($"folder:    {result.Folder}");
            Console.WriteLine($"primary:   {result.PrimaryCount}");
            Console.WriteLine($"secondary: {result.SecondaryCount}");
            Console.WriteLine($"errors:    {result.ErrorCount}");
            foreach (CliBiosProfileResult profile in profiles)
            {
                Console.WriteLine(
                    $"{profile.Kind,-9} {profile.Md5}  {profile.Region,-18} {profile.Name}  ({profile.Path})");
                if (profile.Kanji || profile.Anvil || profile.Patched || profile.RsaDisabled)
                {
                    Console.WriteLine(
                        $"          kanji={profile.Kanji} anvil={profile.Anvil} patched={profile.Patched} noRsa={profile.RsaDisabled}");
                }
            }

            foreach (var error in library.Errors)
            {
                Console.WriteLine($"error: {error}");
            }
        }

        return 0;
    }

    private static int BiosDiscover(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var recursive = HasFlag(args, "--recursive");
        var folder = options.Get("--folder");
        BiosDiscoveryResult discovery = folder is null
            ? BiosDiscovery.DiscoverDefault(recursive)
            : BiosDiscovery.Discover(
                [new BiosDiscoveryLocation(folder, "--folder")],
                recursive);
        CliBiosDiscoveryResult result = CliBiosDiscoveryResult.From(discovery);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliBiosDiscoveryResult));
            return 0;
        }

        foreach (CliBiosDiscoveryFolder discovered in result.Folders)
        {
            if (!discovered.Exists)
            {
                Console.WriteLine($"{discovered.Path} ({discovered.Source}): missing");
                continue;
            }

            Console.WriteLine(
                $"{discovered.Path} ({discovered.Source}): {discovered.PrimaryCount} primary, {discovered.SecondaryCount} secondary");
            foreach (CliBiosProfileResult profile in discovered.Primaries)
            {
                Console.WriteLine(
                    $"  {profile.Kind,-9} {profile.Md5}  {profile.Region,-18} {profile.Name}  ({profile.Path})");
            }

            foreach (var error in discovered.Errors)
            {
                Console.WriteLine($"  error: {error}");
            }
        }

        Console.WriteLine(result.HasBios
            ? $"preferred: {result.PreferredName} ({result.PreferredRegion}) at {result.PreferredPath}"
            : "preferred: none; open File > BIOS or set FIVEDO_BIOS_DIR");
        return 0;
    }

    private static int BiosSelect(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var discPath = options.Positional ?? throw new ArgumentException("bios select needs a disc path.", nameof(args));
        var folder = options.Get("--folder")
            ?? throw new ArgumentException("bios select needs --folder <path>.", nameof(args));
        var recursive = HasFlag(args, "--recursive");
        using IDiscSource disc = DiscImageFactory.Open(discPath, logger: Logger);
        var gameId = disc.SectorCount >= 2 ? GameId.Compute(disc) : string.Empty;
        GameRecord? record = gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(gameId);
        BiosLibrary library = BiosLibrary.Scan(folder, recursive: recursive);
        BiosSelection selection = library.SelectForGame(
            record,
            new BiosSelectionOptions(
                AllowPatched: HasFlag(args, "--allow-patched"),
                RequireKanji: HasFlag(args, "--require-kanji"),
                PreferAnvil: HasFlag(args, "--prefer-anvil"),
                PreferredMd5: options.Get("--md5"),
                DiscName: discPath,
                AllowUnsignedDiscs: HasFlag(args, "--allow-unsigned-discs")));
        var result = new CliBiosSelectionResult(
            Ok: selection.HasBios,
            GameId: gameId,
            GameName: record?.Name ?? Path.GetFileNameWithoutExtension(discPath),
            Regions: record?.Regions ?? string.Empty,
            Reason: selection.Reason,
            Primary: selection.Primary is null ? null : CliBiosProfileResult.FromProfile(selection.Primary),
            Secondary: selection.Secondary is null ? null : CliBiosProfileResult.FromProfile(selection.Secondary),
            Warnings: library.Errors);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBiosSelectionResult));
        }
        else
        {
            Console.WriteLine($"game:    {result.GameName} ({result.GameId})");
            Console.WriteLine($"regions: {result.Regions}");
            Console.WriteLine($"reason:  {result.Reason}");
            if (result.Primary is not null)
            {
                Console.WriteLine($"primary: {result.Primary.Name} ({result.Primary.Md5})");
                Console.WriteLine($"         {result.Primary.Path}");
            }

            if (result.Secondary is not null)
            {
                Console.WriteLine($"bios2:   {result.Secondary.Name} ({result.Secondary.Md5})");
                Console.WriteLine($"         {result.Secondary.Path}");
            }

            foreach (var warning in result.Warnings)
            {
                Console.WriteLine($"warning: {warning}");
            }
        }

        return selection.HasBios ? 0 : 1;
    }
}
