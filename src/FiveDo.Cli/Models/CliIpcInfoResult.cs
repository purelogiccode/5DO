namespace FiveDo.Cli;

/// <summary>Local IPC socket information reported by <c>5do ipc info</c>.</summary>
/// <param name="Endpoint">The named-pipe name or Unix socket path.</param>
/// <param name="Transport">The transport family (<c>named-pipe</c> or <c>unix-socket</c>).</param>
/// <param name="TokenPath">The absolute token file path.</param>
/// <param name="TokenPresent">Whether a token file exists.</param>
/// <param name="EnabledInSettings">Whether the saved desktop setting enables the socket.</param>
public sealed record CliIpcInfoResult(
    string Endpoint,
    string Transport,
    string TokenPath,
    bool TokenPresent,
    bool EnabledInSettings);

/// <summary>The token returned by <c>5do ipc token</c>.</summary>
/// <param name="Token">The bearer token clients must present.</param>
public sealed record CliIpcTokenResult(string Token);
