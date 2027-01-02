using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FiveDo.Platform;

namespace FiveDo.Host.Ipc;

/// <summary>Identifies the local transport used by the IPC control socket.</summary>
public enum IpcTransportKind
{
    /// <summary>A Windows named pipe. Never reachable over TCP/IP.</summary>
    NamedPipe,

    /// <summary>A Unix domain socket file. Never reachable over TCP/IP.</summary>
    UnixDomainSocket,
}

/// <summary>
/// Describes the local-only endpoint of the IPC control socket.
/// </summary>
/// <remarks>
/// <para>
/// Windows uses a named pipe created with <c>PipeOptions.CurrentUserOnly</c>, so only the
/// current user can open it, including from a remote SMB client. Unix-like systems use a
/// Unix domain socket file inside the data directory with owner-only file modes.
/// </para>
/// <para>
/// The endpoint is derived from the active data directory, so portable mode and named
/// configuration profiles get independent sockets. The server never opens a TCP listener;
/// there is no port to forward and no network-addressable surface.
/// </para>
/// </remarks>
public sealed class IpcEndpoint
{
    /// <summary>The prefix shared by all 5DO named pipes.</summary>
    public const string PipeNamePrefix = "5do-control-";

    /// <summary>The maximum Unix socket path length that is portable across platforms.</summary>
    public const int MaxSocketPathBytes = 100;

    private IpcEndpoint(IpcTransportKind transport, string name, string displayPath)
    {
        Transport = transport;
        Name = name;
        DisplayPath = displayPath;
    }

    /// <summary>Gets the transport family.</summary>
    public IpcTransportKind Transport { get; }

    /// <summary>Gets the named-pipe name or the Unix socket path.</summary>
    public string Name { get; }

    /// <summary>Gets the user-facing endpoint string, including the Windows pipe prefix.</summary>
    public string DisplayPath { get; }

    /// <summary>
    /// Gets a value indicating whether the endpoint can be reached over a network protocol.
    /// </summary>
    /// <remarks>
    /// This is always <see langword="false"/>: the control socket is a local IPC primitive.
    /// The property exists so callers and tests can assert the security boundary.
    /// </remarks>
    public bool IsNetworkTransport => false;

    /// <summary>Resolves the endpoint for the active data directory.</summary>
    /// <param name="dataDirectory">
    /// Data directory to scope the endpoint to. Defaults to <see cref="PortablePaths.DataDirectory"/>.
    /// </param>
    /// <returns>The local endpoint for that data directory.</returns>
    public static IpcEndpoint Resolve(string? dataDirectory = null)
    {
        var directory = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(dataDirectory ?? PortablePaths.DataDirectory));
        var scope = ComputeScope(directory);
        if (OperatingSystem.IsWindows())
        {
            var pipeName = PipeNamePrefix + scope;
            return new IpcEndpoint(
                IpcTransportKind.NamedPipe,
                pipeName,
                @"\\.\pipe\" + pipeName);
        }

        var socketPath = ResolveSocketPath(directory, scope);
        return new IpcEndpoint(IpcTransportKind.UnixDomainSocket, socketPath, socketPath);
    }

    /// <summary>Computes the stable eight-byte scope hash used in endpoint names.</summary>
    /// <param name="dataDirectory">Absolute data directory.</param>
    /// <returns>Sixteen lowercase hexadecimal characters.</returns>
    internal static string ComputeScope(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        string normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        if (OperatingSystem.IsWindows())
        {
            normalized = normalized.ToUpperInvariant();
        }

        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexStringLower(digest.AsSpan(0, 8));
    }

    /// <summary>Resolves the Unix domain socket path for a data directory.</summary>
    /// <param name="dataDirectory">Absolute data directory.</param>
    /// <param name="scope">Endpoint scope hash.</param>
    /// <returns>A path that fits the platform socket length limit when possible.</returns>
    internal static string ResolveSocketPath(string dataDirectory, string scope)
    {
        var preferred = Path.Combine(dataDirectory, "ipc", "control.sock");
        if (Encoding.UTF8.GetByteCount(preferred) <= MaxSocketPathBytes)
        {
            return preferred;
        }

        // Fall back to a dedicated owner-only directory under the temporary folder. Never
        // place the socket directly in the shared temp root: PreparePath hardens the socket
        // directory, which would otherwise change permissions on the shared temp directory.
        var tempDirectory = Path.Combine(Path.GetTempPath(), "5do-" + scope);
        foreach (var socketName in new[] { "control.sock", "c.sock" })
        {
            var fallback = Path.Combine(tempDirectory, socketName);
            if (Encoding.UTF8.GetByteCount(fallback) <= MaxSocketPathBytes)
            {
                return fallback;
            }
        }

        throw new InvalidOperationException(
            $"The IPC socket path under '{tempDirectory}' exceeds the {MaxSocketPathBytes}-byte portable limit. "
            + "Set TMPDIR to a shorter directory.");
    }
}
