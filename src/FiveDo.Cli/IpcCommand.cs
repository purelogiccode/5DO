using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host;
using FiveDo.Host.Ipc;

namespace FiveDo.Cli;

/// <summary>
/// Implements <c>5do ipc</c>, the command-line client for the desktop control socket.
/// </summary>
internal static class IpcCommand
{
    private static readonly HashSet<string> Commands = new(StringComparer.OrdinalIgnoreCase)
    {
        "hello",
        "ping",
        "status",
        "game",
        "frame",
        "paused",
        "fps",
        "start",
        "stop",
        "pause",
        "resume",
        "save",
        "load",
        "screenshot",
        "cheats",
        "cheat",
        "patches",
        "patch",
        "call",
        "info",
        "token",
    };

    public static int Run(string[] args)
    {
        return RunAsync(args).GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync(string[] args)
    {
        bool json = HasJsonFlag(args);
        if (!IpcOptions.TryParse(args, out IpcOptions options, out string? error))
        {
            return ClientError(error ?? "invalid options.", json, includeHelp: true);
        }

        json = options.Json;
        if (!Commands.Contains(options.Command))
        {
            return ClientError($"unknown command '{options.Command}'.", json, 2);
        }

        if (string.Equals(options.Command, "info", StringComparison.OrdinalIgnoreCase))
        {
            return PrintInfo(options);
        }

        if (string.Equals(options.Command, "token", StringComparison.OrdinalIgnoreCase))
        {
            return PrintToken(options);
        }

        if (!TryBuildRequest(options, out IpcRequest? request, out string? requestError))
        {
            return ClientError(requestError ?? "invalid request.", json);
        }

        IpcEndpoint endpoint = IpcEndpoint.Resolve();
        string? token = options.Token ?? IpcTokenStore.TryReadToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            return ClientError(
                "no control token was found. Enable the control socket in 5DO settings first.",
                json);
        }

        using var cancellation = new CancellationTokenSource(
            TimeSpan.FromSeconds(Math.Max(5, options.TimeoutSeconds + 10)));
        try
        {
            IpcControlClient client = await IpcControlClient
                .ConnectAsync(endpoint, token, cancellation.Token)
                .ConfigureAwait(false);
            try
            {
                IpcResponse response = await client
                    .SendAsync(
                        request!,
                        TimeSpan.FromSeconds(options.TimeoutSeconds),
                        cancellation.Token)
                    .ConfigureAwait(false);
                return PrintResponse(options.Command, response, options.Json);
            }
            finally
            {
                await client.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (IpcClientException exception)
        {
            return ClientError(exception.Message, json);
        }
        catch (OperationCanceledException)
        {
            return ClientError("the request timed out.", json);
        }
    }

    private static bool HasJsonFlag(string[] args)
    {
        for (var i = 1; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--json", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int ClientError(
        string message,
        bool json,
        int code = 1,
        bool includeHelp = false)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliErrorResult(false, message),
                CliJsonContext.Default.CliErrorResult));
            return code;
        }

        Console.Error.WriteLine($"ipc: {message}");
        if (includeHelp)
        {
            Console.Error.WriteLine("Run '5do help' for the ipc command list.");
        }

        return code;
    }

    private static bool TryBuildRequest(
        IpcOptions options,
        out IpcRequest? request,
        out string? error)
    {
        request = null;
        error = null;
        string command = options.Command.ToLowerInvariant();
        int? slot = options.Slot;
        string? target = options.Target;
        string? disc = null;
        bool? enabled = null;

        switch (command)
        {
            case "save":
            case "load":
                if (slot is < 0 or > 99)
                {
                    error = "the slot must be between 0 and 99.";
                    return false;
                }

                break;
            case "cheat":
            case "patch":
                if (string.IsNullOrWhiteSpace(target))
                {
                    error = $"{command} needs a target identifier as its first argument.";
                    return false;
                }

                if (options.Enable == options.Disable)
                {
                    error = $"{command} needs exactly one of --enable or --disable.";
                    return false;
                }

                enabled = options.Enable;
                break;
            case "start":
                if (!string.IsNullOrWhiteSpace(options.Disc))
                {
                    if (!File.Exists(options.Disc))
                    {
                        error = $"the disc image '{options.Disc}' does not exist.";
                        return false;
                    }

                    target = null;
                    disc = Path.GetFullPath(options.Disc);
                }

                break;
            case "call":
                if (string.IsNullOrWhiteSpace(options.Target))
                {
                    error = "call needs a JSON request object.";
                    return false;
                }

                try
                {
                    request = JsonSerializer.Deserialize(
                        options.Target,
                        IpcJsonContext.Default.IpcRequest);
                }
                catch (JsonException exception)
                {
                    error = $"the JSON request is invalid: {exception.Message}";
                    return false;
                }

                if (request is null)
                {
                    error = "the JSON request must be an object.";
                    return false;
                }

                return true;
        }

        request = new IpcRequest
        {
            Command = command,
            Slot = slot,
            Target = target,
            Enabled = enabled,
            Disc = disc,
        };
        return true;
    }

    private static int PrintResponse(string command, IpcResponse response, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(response, IpcJsonContext.Default.IpcResponse));
            return response.Ok ? 0 : 1;
        }

        if (!response.Ok)
        {
            IpcError? failure = response.Error;
            Console.Error.WriteLine(
                failure is null
                    ? "ipc: the command failed."
                    : $"ipc error [{failure.Code}]: {failure.Message}");
            return 1;
        }

        string normalized = command.ToLowerInvariant();
        switch (normalized)
        {
            case "status":
                PrintStatus(response);
                break;
            case "game":
                PrintGame(response);
                break;
            case "frame":
                IpcFrameResult? frame = Result(response, IpcJsonContext.Default.IpcFrameResult);
                Console.WriteLine($"frame: {frame?.Frame ?? 0} (presented {frame?.PresentedFrames ?? 0})");
                break;
            case "fps":
                IpcFpsResult? fps = Result(response, IpcJsonContext.Default.IpcFpsResult);
                Console.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"fps: {fps?.Fps ?? 0:0.00} target: {fps?.TargetFps ?? 0:0.00} presented: {fps?.PresentedFps ?? 0:0.00}"));
                break;
            case "paused":
                IpcPausedResult? paused = Result(response, IpcJsonContext.Default.IpcPausedResult);
                Console.WriteLine($"paused: {Boolean(paused?.Paused == true)}");
                break;
            case "hello":
                IpcHelloResult? hello = Result(response, IpcJsonContext.Default.IpcHelloResult);
                Console.WriteLine($"{hello?.Application ?? "5DO"} {hello?.Version}");
                Console.WriteLine($"protocol: {hello?.Protocol ?? 0}");
                Console.WriteLine($"endpoint: {hello?.Endpoint}");
                Console.WriteLine($"running: {Boolean(hello?.Running == true)}");
                if (!string.IsNullOrWhiteSpace(hello?.Game))
                {
                    Console.WriteLine($"game: {hello.Game}");
                }

                break;
            case "ping":
                IpcPingResult? ping = Result(response, IpcJsonContext.Default.IpcPingResult);
                Console.WriteLine($"ok: true (protocol {ping?.Protocol ?? 0})");
                break;
            case "start":
            case "stop":
            case "pause":
            case "resume":
                IpcActionResult? action = Result(response, IpcJsonContext.Default.IpcActionResult);
                Console.WriteLine(
                    $"running: {Boolean(action?.Running == true)} paused: {Boolean(action?.Paused == true)}");
                break;
            case "save":
            case "load":
                IpcSlotResult? slot = Result(response, IpcJsonContext.Default.IpcSlotResult);
                Console.WriteLine($"slot: {(slot?.Slot ?? 0) + 1}");
                Console.WriteLine($"path: {slot?.Path}");
                Console.WriteLine($"frame: {slot?.Frame ?? 0}");
                break;
            case "screenshot":
                IpcScreenshotResult? shot = Result(response, IpcJsonContext.Default.IpcScreenshotResult);
                Console.WriteLine($"path: {shot?.Path}");
                Console.WriteLine($"size: {shot?.Width ?? 0}x{shot?.Height ?? 0}");
                break;
            case "cheats":
                PrintCheats(response);
                break;
            case "cheat":
                IpcCheatResult? cheat = Result(response, IpcJsonContext.Default.IpcCheatResult);
                Console.WriteLine(
                    $"cheat: {cheat?.Name} enabled={Boolean(cheat?.Enabled == true)}");
                break;
            case "patches":
                PrintPatches(response);
                break;
            case "patch":
                IpcPatchResult? patch = Result(response, IpcJsonContext.Default.IpcPatchResult);
                Console.WriteLine(
                    $"patch: {patch?.Name} enabled={Boolean(patch?.Enabled == true)}");
                break;
            case "call":
                Console.WriteLine(JsonSerializer.Serialize(response, IpcJsonContext.Default.IpcResponse));
                break;
            default:
                Console.WriteLine(JsonSerializer.Serialize(response, IpcJsonContext.Default.IpcResponse));
                break;
        }

        return 0;
    }

    private static void PrintStatus(IpcResponse response)
    {
        IpcStatusResult? status = Result(response, IpcJsonContext.Default.IpcStatusResult);
        if (status is null)
        {
            return;
        }

        Console.WriteLine($"running: {Boolean(status.Running)}");
        Console.WriteLine($"paused: {Boolean(status.Paused)}");
        Console.WriteLine($"faulted: {Boolean(status.Faulted)}");
        Console.WriteLine($"game: {status.Game ?? "(none)"}");
        Console.WriteLine($"disc: {status.Disc ?? "(none)"}");
        Console.WriteLine($"frame: {status.Frame} (presented {status.PresentedFrames})");
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"fps: {status.Fps:0.00} target: {status.TargetFps:0.00} presented: {status.PresentedFps:0.00}"));
        Console.WriteLine($"speed: {status.Speed}x");
        Console.WriteLine($"slot: {status.SaveSlot + 1}/{status.SaveSlotCount}");
    }

    private static void PrintGame(IpcResponse response)
    {
        IpcGameResult? game = Result(response, IpcJsonContext.Default.IpcGameResult);
        if (game is null)
        {
            return;
        }

        Console.WriteLine($"title: {game.Title ?? "(none)"}");
        Console.WriteLine($"disc: {game.DiscPath ?? "(none)"}");
        Console.WriteLine($"game-id: {game.GameId ?? "(none)"}");
        Console.WriteLine($"region: {game.Region ?? "(unknown)"}");
        Console.WriteLine(
            $"running: {Boolean(game.Running)} paused: {Boolean(game.Paused)} frame: {game.Frame}");
    }

    private static void PrintCheats(IpcResponse response)
    {
        IpcCheatResult[]? cheats = Result(response, IpcJsonContext.Default.IpcCheatResultArray);
        if (cheats is null || cheats.Length == 0)
        {
            Console.WriteLine("no cheats");
            return;
        }

        foreach (IpcCheatResult cheat in cheats)
        {
            string marker = cheat.Enabled ? "[x]" : "[ ]";
            string description = string.IsNullOrWhiteSpace(cheat.Description)
                ? string.Empty
                : $" - {cheat.Description}";
            Console.WriteLine($"{marker} {cheat.Name}{description}");
        }
    }

    private static void PrintPatches(IpcResponse response)
    {
        IpcPatchResult[]? patches = Result(response, IpcJsonContext.Default.IpcPatchResultArray);
        if (patches is null || patches.Length == 0)
        {
            Console.WriteLine("no patches");
            return;
        }

        foreach (IpcPatchResult patch in patches)
        {
            string marker = patch.Enabled ? "[x]" : "[ ]";
            string group = string.IsNullOrWhiteSpace(patch.Group) ? string.Empty : $" ({patch.Group})";
            Console.WriteLine($"{marker} {patch.Name}{group}");
        }
    }

    private static int PrintInfo(IpcOptions options)
    {
        IpcEndpoint endpoint = IpcEndpoint.Resolve();
        string tokenPath = IpcTokenStore.GetTokenPath();
        bool tokenPresent = IpcTokenStore.TryReadToken() is not null;
        bool enabled;
        try
        {
            enabled = AppSettingsStore.Load().IpcControlEnabled;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            enabled = false;
        }

        string transport = endpoint.Transport == IpcTransportKind.NamedPipe
            ? "named-pipe"
            : "unix-socket";
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliIpcInfoResult(endpoint.DisplayPath, transport, tokenPath, tokenPresent, enabled),
                CliJsonContext.Default.CliIpcInfoResult));
            return 0;
        }

        Console.WriteLine($"endpoint: {endpoint.DisplayPath}");
        Console.WriteLine($"transport: {transport}");
        Console.WriteLine($"token-file: {tokenPath} ({(tokenPresent ? "present" : "missing")})");
        Console.WriteLine($"enabled-in-settings: {Boolean(enabled)}");
        return 0;
    }

    private static int PrintToken(IpcOptions options)
    {
        string? token;
        if (options.Rotate)
        {
            token = IpcTokenStore.RotateToken();
        }
        else
        {
            token = IpcTokenStore.TryReadToken();
            if (token is null)
            {
                return ClientError(
                    "no control token exists. Start 5DO with the control socket enabled, or pass --rotate.",
                    options.Json);
            }
        }

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliIpcTokenResult(token),
                CliJsonContext.Default.CliIpcTokenResult));
        }
        else
        {
            Console.WriteLine(token);
        }

        return 0;
    }

    private static T? Result<T>(IpcResponse response, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        return response.Result is { } element ? element.Deserialize(typeInfo) : default;
    }

    private static string Boolean(bool value)
    {
        return value ? "true" : "false";
    }

    private sealed class IpcOptions
    {
        public string Command { get; private set; } = string.Empty;

        public string? Target { get; private set; }

        public int? Slot { get; private set; }

        public string? Disc { get; private set; }

        public string? Token { get; private set; }

        public int TimeoutSeconds { get; private set; } = 30;

        public bool Json { get; private set; }

        public bool Enable { get; private set; }

        public bool Disable { get; private set; }

        public bool Rotate { get; private set; }

        public static bool TryParse(
            string[] args,
            out IpcOptions options,
            out string? error)
        {
            options = new IpcOptions();
            error = null;
            for (var i = 1; i < args.Length; i++)
            {
                string argument = args[i];
                if (string.Equals(argument, "--json", StringComparison.OrdinalIgnoreCase))
                {
                    options.Json = true;
                    continue;
                }

                if (string.Equals(argument, "--enable", StringComparison.OrdinalIgnoreCase))
                {
                    options.Enable = true;
                    continue;
                }

                if (string.Equals(argument, "--disable", StringComparison.OrdinalIgnoreCase))
                {
                    options.Disable = true;
                    continue;
                }

                if (string.Equals(argument, "--rotate", StringComparison.OrdinalIgnoreCase))
                {
                    options.Rotate = true;
                    continue;
                }

                if (string.Equals(argument, "--slot", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(argument, "--disc", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(argument, "--token", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(argument, "--timeout", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= args.Length)
                    {
                        error = $"{argument} needs a value.";
                        return false;
                    }

                    string value = args[++i];
                    if (string.Equals(argument, "--slot", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!int.TryParse(
                                value,
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out int slot))
                        {
                            error = "--slot must be an integer.";
                            return false;
                        }

                        options.Slot = slot;
                    }
                    else if (string.Equals(argument, "--disc", StringComparison.OrdinalIgnoreCase))
                    {
                        options.Disc = value;
                    }
                    else if (string.Equals(argument, "--token", StringComparison.OrdinalIgnoreCase))
                    {
                        options.Token = value;
                    }
                    else
                    {
                        if (!int.TryParse(
                                value,
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out int timeout)
                            || timeout is < 1 or > 600)
                        {
                            error = "--timeout must be between 1 and 600 seconds.";
                            return false;
                        }

                        options.TimeoutSeconds = timeout;
                    }

                    continue;
                }

                if (argument.StartsWith("--", StringComparison.Ordinal))
                {
                    error = $"unknown option '{argument}'.";
                    return false;
                }

                if (options.Command.Length == 0)
                {
                    options.Command = argument;
                }
                else if (options.Target is null)
                {
                    options.Target = argument;
                }
                else
                {
                    error = $"unexpected argument '{argument}'.";
                    return false;
                }
            }

            if (options.Command.Length == 0)
            {
                error = "a command is required.";
                return false;
            }

            return true;
        }
    }
}
