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

internal static class SettingsCommand
{
    public static int Run(string[] args)

    {
        if (args.Length < 2)
        {
            throw new ArgumentException("settings needs the 'validate' or 'migrate' subcommand.", nameof(args));
        }

        ParsedOptions options = string.Equals(args[1], "game", StringComparison.OrdinalIgnoreCase)
            ? ParseGameSettings(args, startIndex: 2)
            : Parse(args, startIndex: 2);
        if (string.Equals(args[1], "profiles", StringComparison.OrdinalIgnoreCase))
        {
            var profiles = AppSettingsStore.ListProfiles()
                .Select(name => new CliSettingsProfile(
                    name,
                    AppSettingsStore.GetProfilePath(name),
                    AppSettingsStore.Inspect(AppSettingsStore.GetProfilePath(name)).Version))
                .ToArray();
            var result = new CliSettingsProfilesResult(
                true,
                PortablePaths.ProfilesDirectory,
                profiles);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliSettingsProfilesResult));
            }
            else
            {
                Console.WriteLine($"directory: {result.Directory}");
                foreach (CliSettingsProfile profile in result.Profiles)
                {
                    Console.WriteLine($"  {profile.Name} (v{profile.Version})  {profile.Path}");
                }
            }

            return 0;
        }

        if (string.Equals(args[1], "options", StringComparison.OrdinalIgnoreCase))
        {
            var entries = MachineOptionRegistry.Options.Select(definition => new CliMachineOptionResult(
                definition.Key,
                definition.CliOption,
                definition.SettingsProperty,
                definition.ProfileProperty,
                definition.DefaultValue,
                definition.Range,
                definition.RecordedInState,
                definition.Description)).ToArray();
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliMachineOptionsResult(true, entries),
                    CliJsonContext.Default.CliMachineOptionsResult));
            }
            else if (string.Equals(options.Get("--format"), "text", StringComparison.OrdinalIgnoreCase))
            {
                foreach (CliMachineOptionResult entry in entries)
                {
                    Console.WriteLine(
                        $"{entry.Key,-16} {entry.Cli,-21} {entry.Default,-22} {entry.Range}");
                }
            }
            else
            {
                Console.Write(MachineOptionRegistry.ToMarkdown());
            }

            return 0;
        }

        if (string.Equals(args[1], "game", StringComparison.OrdinalIgnoreCase))
        {
            return GameSettingsCommand(options);
        }

        var path = options.Positional ?? options.Get("--path") ?? AppSettingsStore.DefaultPath;
        if (string.Equals(args[1], "validate", StringComparison.OrdinalIgnoreCase))
        {
            SettingsFileInfo info = AppSettingsStore.Inspect(path);
            var result = new CliSettingsValidationResult(
                info.Exists && info.Valid,
                path,
                info.Exists,
                info.Valid,
                info.Version,
                info.Error);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliSettingsValidationResult));
            }
            else
            {
                Console.WriteLine($"path:    {path}");
                Console.WriteLine($"exists:  {info.Exists}");
                Console.WriteLine($"valid:   {info.Valid}");
                Console.WriteLine($"version: {info.Version}");
                if (info.Error is not null)
                {
                    Console.WriteLine($"error:   {info.Error}");
                }
            }

            return result.Ok ? 0 : 1;
        }

        if (string.Equals(args[1], "migrate", StringComparison.OrdinalIgnoreCase))
        {
            int fromVersion = AppSettingsStore.Migrate(path);
            var result = new CliSettingsMigrationResult(
                true,
                path,
                fromVersion,
                AppSettings.CurrentVersion,
                fromVersion != AppSettings.CurrentVersion);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliSettingsMigrationResult));
            }
            else
            {
                Console.WriteLine($"path:        {path}");
                Console.WriteLine($"fromVersion: {fromVersion}");
                Console.WriteLine($"toVersion:   {AppSettings.CurrentVersion}");
                Console.WriteLine($"changed:     {result.Changed}");
            }

            return 0;
        }

        throw new ArgumentException($"Unknown settings subcommand '{args[1]}'.", nameof(args));
    }

    private static ParsedOptions ParseGameSettings(string[] args, int startIndex = 2)
    {
        var options = new ParsedOptions();
        string subcommand = args.Length > startIndex && !args[startIndex].StartsWith("--", StringComparison.Ordinal)
            ? args[startIndex].ToLowerInvariant()
            : "show";
        bool isClear = string.Equals(subcommand, "clear", StringComparison.OrdinalIgnoreCase);
        bool isSet = string.Equals(subcommand, "set", StringComparison.OrdinalIgnoreCase);
        for (var i = startIndex; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--json", StringComparison.OrdinalIgnoreCase))
            {
                options.Json = true;
                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (string.Equals(arg, "--game", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "--path", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        options.Values[arg] = args[++i];
                        continue;
                    }

                    throw new ArgumentException($"Option '{arg}' requires a value.", nameof(args));
                }

                bool isSettingOption = Array.Exists(
                    GameSettingOptions,
                    item => string.Equals(item.Option, arg, StringComparison.OrdinalIgnoreCase));
                if (isClear)
                {
                    if (string.Equals(arg, "--all", StringComparison.OrdinalIgnoreCase) || isSettingOption)
                    {
                        options.Values[arg] = "true";
                        continue;
                    }

                    throw new ArgumentException(
                        $"Unknown option '{arg}' for settings game clear.",
                        nameof(args));
                }

                if (isSet && isSettingOption)
                {
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        options.Values[arg] = args[++i];
                        continue;
                    }

                    throw new ArgumentException($"Option '{arg}' requires a value.", nameof(args));
                }

                throw new ArgumentException(
                    $"Unknown option '{arg}' for settings game {subcommand}.",
                    nameof(args));
            }

            options.Positional ??= arg;
        }

        return options;
    }

    private static readonly (string Option, string Key)[] GameSettingOptions =
    [
        ("--renderer", "renderer"),
        ("--output", "output"),
        ("--filter", "filter"),
        ("--aspect", "aspect"),
        ("--overscan", "overscan"),
        ("--custom-aspect", "custom-aspect"),
        ("--vsync", "vsync"),
        ("--audio-device", "audio-device"),
        ("--volume", "volume"),
        ("--input-devices", "input-devices"),
        ("--active-input-devices", "active-input-devices"),
        ("--region", "region"),
        ("--arm-timing", "arm-timing"),
        ("--clio-timers", "clio-timers"),
        ("--cel-timing", "cel-timing"),
        ("--cd-timing", "cd-timing"),
        ("--cd-speed", "cd-speed"),
        ("--cpu-clock", "cpu-clock"),
        ("--memory", "memory"),
        ("--cpu-backend", "cpu-backend"),
        ("--random-seed", "random-seed"),
        ("--fix-mode", "fix-mode"),
        ("--high-res", "high-res"),
        ("--true-2x", "true-2x"),
        ("--deinterlace", "deinterlace"),
        ("--opera-dipir", "opera-dipir"),
        ("--opera-soft-reset", "opera-soft-reset"),
        ("--swi-hle", "swi-hle"),
        ("--cd-volume", "cd-volume"),
        ("--cd-mute", "cd-mute"),
        ("--run-ahead", "run-ahead"),
        ("--frame-delay", "frame-delay"),
        ("--vrr", "vrr"),
        ("--audio-sync", "audio-sync"),
        ("--nvram-storage", "nvram-storage"),
        ("--nvram-version", "nvram-version"),
        ("--bios-md5", "bios"),
    ];

    private static int GameSettingsCommand(ParsedOptions options)
    {
        string subcommand = options.Positional?.ToLowerInvariant() ?? "show";
        var gameValue = options.Get("--game");
        if (string.IsNullOrWhiteSpace(gameValue))
        {
            throw new ArgumentException("settings game needs --game <gameId|disc>.", nameof(options));
        }

        string? resolvedGameId = ResolveGameIdValue(gameValue);
        if (resolvedGameId is null)
        {
            throw new ArgumentException($"Could not resolve a 3DO game ID from '{gameValue}'.", nameof(options));
        }

        string gameId = NormalizePerGameId(resolvedGameId);
        string path = options.Get("--path") ?? AppSettingsStore.DefaultPath;
        if (string.Equals(subcommand, "path", StringComparison.OrdinalIgnoreCase))
        {
            string configPath = AppSettingsStore.GetGameConfigPath(gameId, path);
            if (options.Json)
            {
                var result = new CliGameConfigPathResult(
                    true,
                    gameId,
                    path,
                    configPath,
                    File.Exists(configPath));
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliGameConfigPathResult));
            }
            else
            {
                Console.WriteLine(configPath);
            }

            return 0;
        }

        AppSettings settings = AppSettingsStore.Load(path);
        if (string.Equals(subcommand, "show", StringComparison.OrdinalIgnoreCase))
        {
            WriteGameSettings(settings, gameId, path, options.Json);
            return 0;
        }

        if (string.Equals(subcommand, "set", StringComparison.OrdinalIgnoreCase))
        {
            var changed = 0;
            foreach (var (option, key) in GameSettingOptions)
            {
                var value = options.Get(option);
                if (value is null)
                {
                    continue;
                }

                GameSettingsOverrides.Set(settings, gameId, key, value);
                changed++;
            }

            if (changed == 0)
            {
                throw new ArgumentException(
                    "settings game set needs at least one override option.",
                    nameof(options));
            }

            if (!SettingsPersistence.Save(settings, path))
            {
                throw new IOException($"The settings file '{path}' could not be saved.");
            }

            WriteGameSettings(settings, gameId, path, options.Json);
            return 0;
        }

        if (string.Equals(subcommand, "clear", StringComparison.OrdinalIgnoreCase))
        {
            bool all = options.Get("--all") is not null;
            var cleared = 0;
            foreach (var (option, key) in GameSettingOptions)
            {
                if (all || options.Get(option) is not null)
                {
                    GameSettingsOverrides.Clear(settings, gameId, key);
                    cleared++;
                }
            }

            if (!all && cleared == 0)
            {
                throw new ArgumentException(
                    "settings game clear needs --all or at least one override option.",
                    nameof(options));
            }

            if (!SettingsPersistence.Save(settings, path))
            {
                throw new IOException($"The settings file '{path}' could not be saved.");
            }

            WriteGameSettings(settings, gameId, path, options.Json);
            return 0;
        }

        throw new ArgumentException(
            $"Unknown settings game subcommand '{subcommand}'; expected show, set, clear, or path.",
            nameof(options));
    }

    private static void WriteGameSettings(
        AppSettings settings,
        string gameId,
        string path,
        bool json)
    {
        IReadOnlyList<GameSettingState> states = GameSettingsOverrides.Show(settings, gameId);
        var result = new CliGameSettingsResult(
            true,
            GameId: gameId,
            Path: path,
            Settings: states.Select(state => new CliGameSettingState(
                state.Key,
                state.GlobalValue,
                state.OverrideValue,
                state.EffectiveValue)).ToArray());
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGameSettingsResult));
            return;
        }

        Console.WriteLine($"game: {gameId}");
        Console.WriteLine($"path: {path}");
        foreach (CliGameSettingState state in result.Settings)
        {
            var overrideValue = state.Override ?? "-";
            Console.WriteLine(
                $"{state.Key,-22} global={state.Global,-20} override={overrideValue,-20} effective={state.Effective}");
        }
    }
}
