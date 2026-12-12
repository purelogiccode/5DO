using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FiveDo.Host.Ipc;

/// <summary>Protocol constants shared by the IPC server and client.</summary>
public static class IpcProtocol
{
    /// <summary>The wire protocol version.</summary>
    public const int Version = 1;

    /// <summary>The product name reported by <c>hello</c>.</summary>
    public const string ApplicationName = "5DO";

    /// <summary>The maximum accepted request line, in UTF-8 bytes.</summary>
    public const int MaxRequestBytes = 64 * 1024;

    /// <summary>The maximum response line produced by the server, in UTF-8 bytes.</summary>
    public const int MaxResponseBytes = 1024 * 1024;

    /// <summary>The idle time after which an inactive connection is closed.</summary>
    public static TimeSpan IdleTimeout => TimeSpan.FromSeconds(60);

    /// <summary>The time a client waits for a response by default.</summary>
    public static TimeSpan DefaultRequestTimeout => TimeSpan.FromSeconds(30);

    /// <summary>The number of failed token attempts before a connection is closed.</summary>
    public const int MaxAuthenticationFailures = 3;
}

/// <summary>Stable, typed error codes returned by the IPC server.</summary>
public static class IpcErrorCodes
{
    /// <summary>The presented token is missing or wrong.</summary>
    public const string Unauthorized = "unauthorized";

    /// <summary>The request line is not valid JSON or not an object.</summary>
    public const string InvalidJson = "protocol.invalid_json";

    /// <summary>The request does not carry a supported protocol version.</summary>
    public const string UnsupportedVersion = "protocol.unsupported_version";

    /// <summary>The request line exceeds <see cref="IpcProtocol.MaxRequestBytes"/>.</summary>
    public const string FrameTooLarge = "protocol.frame_too_large";

    /// <summary>The command name is not supported.</summary>
    public const string UnknownCommand = "protocol.unknown_command";

    /// <summary>A command argument is missing or out of range.</summary>
    public const string InvalidArgument = "protocol.invalid_argument";

    /// <summary>No game is loaded, so the command cannot run.</summary>
    public const string SessionNotRunning = "session.not_running";

    /// <summary>The emulation core reported a fault and cannot accept the command.</summary>
    public const string SessionFaulted = "session.faulted";

    /// <summary>A netplay session prevents the command.</summary>
    public const string NetplayActive = "session.netplay";

    /// <summary>RetroAchievements hardcore mode prevents the command.</summary>
    public const string HardcoreActive = "session.hardcore";

    /// <summary>The requested save slot does not exist or cannot be read.</summary>
    public const string SlotUnavailable = "slot.unavailable";

    /// <summary>The requested cheat or patch does not exist.</summary>
    public const string TargetNotFound = "target.not_found";

    /// <summary>The command is known but the running build cannot service it yet.</summary>
    public const string Unsupported = "command.unsupported";

    /// <summary>The server hit an unexpected exception.</summary>
    public const string InternalError = "internal.error";
}

/// <summary>A client request line.</summary>
public sealed record IpcRequest
{
    /// <summary>Gets or sets the client correlation identifier echoed in the response.</summary>
    public long Id { get; init; }

    /// <summary>Gets or sets the bearer token. Required until the connection authenticates.</summary>
    public string? Token { get; init; }

    /// <summary>Gets or sets the wire protocol version. Defaults to <see cref="IpcProtocol.Version"/>.</summary>
    public int? Protocol { get; init; }

    /// <summary>Gets or sets the command name.</summary>
    public string Command { get; init; } = string.Empty;

    /// <summary>Gets or sets the zero-based save slot for <c>save</c> and <c>load</c>.</summary>
    public int? Slot { get; init; }

    /// <summary>Gets or sets the cheat or patch identifier for toggle commands.</summary>
    public string? Target { get; init; }

    /// <summary>Gets or sets the requested enabled state for toggle commands.</summary>
    public bool? Enabled { get; init; }

    /// <summary>Gets or sets the disc image to open for <c>start</c>.</summary>
    public string? Disc { get; init; }
}

/// <summary>A server response line.</summary>
public sealed record IpcResponse
{
    /// <summary>Gets or sets the echoed request identifier.</summary>
    public long Id { get; init; }

    /// <summary>Gets or sets a value indicating whether the command succeeded.</summary>
    public bool Ok { get; init; }

    /// <summary>Gets or sets the wire protocol version.</summary>
    public int Protocol { get; init; } = IpcProtocol.Version;

    /// <summary>Gets or sets the command-specific result payload.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Result { get; init; }

    /// <summary>Gets or sets the typed error when <see cref="Ok"/> is <see langword="false"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IpcError? Error { get; init; }
}

/// <summary>A typed IPC error.</summary>
/// <param name="Code">One of the <see cref="IpcErrorCodes"/> constants.</param>
/// <param name="Message">A human-readable explanation safe to show to a user.</param>
public sealed record IpcError(string Code, string Message);

/// <summary>The result of the <c>hello</c> command.</summary>
/// <param name="Application">The application name.</param>
/// <param name="Version">The 5DO product version.</param>
/// <param name="Protocol">The wire protocol version.</param>
/// <param name="Endpoint">The endpoint path or pipe name.</param>
/// <param name="Running">Whether a session is currently running.</param>
/// <param name="Game">The current game title, or <see langword="null"/>.</param>
public sealed record IpcHelloResult(
    string Application,
    string Version,
    int Protocol,
    string Endpoint,
    bool Running,
    string? Game);

/// <summary>A snapshot of the running session.</summary>
/// <param name="Running">Whether frames are currently executing.</param>
/// <param name="Paused">Whether a game is loaded but paused.</param>
/// <param name="Faulted">Whether the core stopped because of a fault.</param>
/// <param name="Game">The game title, or <see langword="null"/> when no disc is loaded.</param>
/// <param name="Disc">The disc image path, or <see langword="null"/>.</param>
/// <param name="Frame">The number of executed frames.</param>
/// <param name="PresentedFrames">The number of presented frames.</param>
/// <param name="Fps">The measured emulated frame rate.</param>
/// <param name="TargetFps">The audio-derived target frame rate, or zero before measurement.</param>
/// <param name="PresentedFps">The measured presented frame rate, or zero when unknown.</param>
/// <param name="Speed">The active speed multiplier.</param>
/// <param name="SaveSlot">The selected zero-based save slot.</param>
/// <param name="SaveSlotCount">The number of save slots.</param>
public sealed record IpcStatusResult(
    bool Running,
    bool Paused,
    bool Faulted,
    string? Game,
    string? Disc,
    long Frame,
    long PresentedFrames,
    double Fps,
    double TargetFps,
    double PresentedFps,
    int Speed,
    int SaveSlot,
    int SaveSlotCount);

/// <summary>The result of the <c>game</c> command.</summary>
/// <param name="Title">The game title, or <see langword="null"/> when no disc is loaded.</param>
/// <param name="DiscPath">The disc image path, or <see langword="null"/>.</param>
/// <param name="GameId">The disc identity used for saves and cheats, or <see langword="null"/>.</param>
/// <param name="Region">The detected region name, or <see langword="null"/>.</param>
/// <param name="Running">Whether frames are currently executing.</param>
/// <param name="Paused">Whether a game is loaded but paused.</param>
/// <param name="Frame">The number of executed frames.</param>
public sealed record IpcGameResult(
    string? Title,
    string? DiscPath,
    string? GameId,
    string? Region,
    bool Running,
    bool Paused,
    long Frame);

/// <summary>The result of the <c>frame</c> command.</summary>
/// <param name="Frame">The number of executed frames.</param>
/// <param name="PresentedFrames">The number of presented frames.</param>
public sealed record IpcFrameResult(long Frame, long PresentedFrames);

/// <summary>The result of the <c>fps</c> command.</summary>
/// <param name="Fps">The measured emulated frame rate.</param>
/// <param name="TargetFps">The audio-derived target frame rate, or zero before measurement.</param>
/// <param name="PresentedFps">The measured presented frame rate, or zero when unknown.</param>
public sealed record IpcFpsResult(double Fps, double TargetFps, double PresentedFps);

/// <summary>The result of the <c>paused</c> command.</summary>
/// <param name="Paused">Whether a game is loaded but paused.</param>
public sealed record IpcPausedResult(bool Paused);

/// <summary>The result of a lifecycle command such as <c>start</c> or <c>pause</c>.</summary>
/// <param name="Running">Whether frames are currently executing.</param>
/// <param name="Paused">Whether a game is loaded but paused.</param>
public sealed record IpcActionResult(bool Running, bool Paused);

/// <summary>The result of <c>save</c> or <c>load</c>.</summary>
/// <param name="Slot">The zero-based save slot.</param>
/// <param name="Path">The absolute state file path.</param>
/// <param name="Frame">The frame count recorded in the slot.</param>
public sealed record IpcSlotResult(int Slot, string Path, long Frame);

/// <summary>The result of the <c>screenshot</c> command.</summary>
/// <param name="Path">The absolute screenshot path.</param>
/// <param name="Width">The image width in pixels.</param>
/// <param name="Height">The image height in pixels.</param>
public sealed record IpcScreenshotResult(string Path, int Width, int Height);

/// <summary>A cheat entry exposed over IPC.</summary>
/// <param name="Id">The stable cheat name used as the identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Description">The author text or description, if any.</param>
/// <param name="Enabled">Whether the cheat is currently applied.</param>
public sealed record IpcCheatResult(string Id, string Name, string? Description, bool Enabled);

/// <summary>A runtime game patch exposed over IPC.</summary>
/// <param name="Id">The stable patch identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Description">The author text or description, if any.</param>
/// <param name="Group">The optional patch group.</param>
/// <param name="Enabled">Whether the patch is currently applied.</param>
public sealed record IpcPatchResult(
    string Id,
    string Name,
    string? Description,
    string? Group,
    bool Enabled);

/// <summary>The result of the <c>ping</c> command.</summary>
/// <param name="Protocol">The wire protocol version.</param>
public sealed record IpcPingResult(int Protocol);

/// <summary>Source-generated JSON metadata for the IPC protocol.</summary>
/// <remarks>
/// The context is public because the CLI client and external sample clients serialize the
/// same contract. Keep reflection-based <see cref="JsonSerializer"/> overloads out of the
/// IPC path so trimming and AOT stay predictable.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(IpcRequest))]
[JsonSerializable(typeof(IpcResponse))]
[JsonSerializable(typeof(IpcError))]
[JsonSerializable(typeof(IpcHelloResult))]
[JsonSerializable(typeof(IpcStatusResult))]
[JsonSerializable(typeof(IpcGameResult))]
[JsonSerializable(typeof(IpcFrameResult))]
[JsonSerializable(typeof(IpcFpsResult))]
[JsonSerializable(typeof(IpcPausedResult))]
[JsonSerializable(typeof(IpcActionResult))]
[JsonSerializable(typeof(IpcSlotResult))]
[JsonSerializable(typeof(IpcScreenshotResult))]
[JsonSerializable(typeof(IpcCheatResult))]
[JsonSerializable(typeof(IpcCheatResult[]))]
[JsonSerializable(typeof(IpcPatchResult))]
[JsonSerializable(typeof(IpcPatchResult[]))]
[JsonSerializable(typeof(IpcPingResult))]
public sealed partial class IpcJsonContext : JsonSerializerContext;
