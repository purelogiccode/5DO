using System;
using System.Buffers.Text;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Platform;

namespace FiveDo.Host.Ipc;

/// <summary>
/// Creates and reads the local bearer token that authenticates IPC control clients.
/// </summary>
/// <remarks>
/// <para>
/// The token is 256 bits of cryptographic randomness, stored next to the endpoint in the
/// active data directory. Clients running as the same user read the file and present the
/// token; a client without the file cannot authenticate even though it can see the pipe
/// or socket name.
/// </para>
/// <para>
/// On Unix-like systems the file is created with owner-only permissions
/// (<c>0600</c> inside a <c>0700</c> directory). On Windows the file lives under
/// <c>%LOCALAPPDATA%\5DO</c>, which is already scoped to the current user, and the named
/// pipe itself is created with <c>PipeOptions.CurrentUserOnly</c>.
/// </para>
/// </remarks>
public static class IpcTokenStore
{
    /// <summary>The token file name.</summary>
    public const string TokenFileName = "control.token";

    /// <summary>Gets the IPC directory for a data directory.</summary>
    /// <param name="dataDirectory">Data directory; defaults to <see cref="PortablePaths.DataDirectory"/>.</param>
    /// <returns>The absolute IPC directory.</returns>
    public static string GetDirectory(string? dataDirectory = null)
    {
        return Path.Combine(Path.GetFullPath(dataDirectory ?? PortablePaths.DataDirectory), "ipc");
    }

    /// <summary>Gets the token file path for a data directory.</summary>
    /// <param name="dataDirectory">Data directory; defaults to <see cref="PortablePaths.DataDirectory"/>.</param>
    /// <returns>The absolute token file path.</returns>
    public static string GetTokenPath(string? dataDirectory = null)
    {
        return Path.Combine(GetDirectory(dataDirectory), TokenFileName);
    }

    /// <summary>Creates a new random token.</summary>
    /// <returns>A 43-character URL-safe token.</returns>
    public static string CreateToken()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>Reads the stored token, or <see langword="null"/> when no token exists.</summary>
    /// <param name="dataDirectory">Data directory; defaults to <see cref="PortablePaths.DataDirectory"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The trimmed token, or <see langword="null"/>.</returns>
    public static string? TryReadToken(string? dataDirectory = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        try
        {
            var path = GetTokenPath(dataDirectory);
            if (!File.Exists(path))
            {
                return null;
            }

            var token = File.ReadAllText(path, Encoding.UTF8).Trim();
            return token.Length == 0 ? null : token;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Debug("The IPC control token could not be read.", exception);
            return null;
        }
    }

    /// <summary>Reads the stored token or creates one when none exists.</summary>
    /// <param name="dataDirectory">Data directory; defaults to <see cref="PortablePaths.DataDirectory"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The existing or newly created token.</returns>
    public static string EnsureToken(string? dataDirectory = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        return TryReadToken(dataDirectory, log) ?? RotateToken(dataDirectory, log);
    }

    /// <summary>Replaces the stored token with a new random value.</summary>
    /// <param name="dataDirectory">Data directory; defaults to <see cref="PortablePaths.DataDirectory"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The new token.</returns>
    public static string RotateToken(string? dataDirectory = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var directory = GetDirectory(dataDirectory);
        Directory.CreateDirectory(directory);
        HardenDirectory(directory);

        var token = CreateToken();
        var path = Path.Combine(directory, TokenFileName);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, token, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            HardenFile(temporary);
            File.Move(temporary, path, overwrite: true);
            HardenFile(path);
            return token;
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                log.Debug("The temporary IPC control token file could not be deleted.", exception);
            }
        }
    }

    /// <summary>Deletes the stored token, if any.</summary>
    /// <param name="dataDirectory">Data directory; defaults to <see cref="PortablePaths.DataDirectory"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public static void Delete(string? dataDirectory = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        try
        {
            var path = GetTokenPath(dataDirectory);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Debug("The IPC control token could not be deleted.", exception);
        }
    }

    /// <summary>Compares a presented token with the stored token in constant time.</summary>
    /// <param name="expected">The stored token.</param>
    /// <param name="presented">The token presented by the client.</param>
    /// <returns><see langword="true"/> when the tokens match.</returns>
    public static bool Matches(string? expected, string? presented)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(presented))
        {
            return false;
        }

        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
        byte[] presentedBytes = Encoding.UTF8.GetBytes(presented);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, presentedBytes);
    }

    /// <summary>Applies owner-only permissions to a directory on Unix-like systems.</summary>
    /// <param name="path">Directory path.</param>
    internal static void HardenDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(
            path,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Applies owner-only permissions to a file on Unix-like systems.</summary>
    /// <param name="path">File path.</param>
    internal static void HardenFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
