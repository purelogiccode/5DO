using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Platform;

namespace FiveDo.Host;

/// <summary>
/// Stores the RetroAchievements API token in the platform's secure store instead of
/// plaintext <c>settings.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// Windows uses DPAPI (<c>CryptProtectData</c>) in a per-user file. macOS uses the login
/// Keychain through <c>security</c>. Linux uses libsecret through <c>secret-tool</c>.
/// </para>
/// <para>
/// If no secure backend is available the token remains in memory for the session but is
/// never written to disk. The settings UI reports the active backend.
/// </para>
/// </remarks>
public sealed class SecureTokenStore
{
    private const string Service = "5DO RetroAchievements";
    private const string Account = "5do";
    private const int CryptProtectUiForbidden = 0x1;

    private readonly string _service;
    private readonly string _account;
    private readonly IAppLogger _logger;

    private static readonly Lazy<bool> LinuxSecretToolAvailable = new(ProbeSecretTool);
    private static readonly Lazy<bool> MacSecurityAvailable = new(ProbeMacSecurity);

    /// <summary>Gets the default token store under the 5DO data directory.</summary>
    public static SecureTokenStore Default { get; } = new(
        Path.Combine(PortablePaths.DataDirectory, "ra-token.dat"));

    /// <summary>Gets the default web API key store under the 5DO data directory.</summary>
    public static SecureTokenStore DefaultWebApiKey { get; } = new(
        Path.Combine(PortablePaths.DataDirectory, "ra-web-api-key.dat"),
        "5DO RetroAchievements Web API",
        "web-api-key");

    /// <summary>Initializes a token store at an explicit file path.</summary>
    /// <param name="filePath">DPAPI ciphertext path used on Windows.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public SecureTokenStore(string filePath, IAppLogger? logger = null)
        : this(filePath, Service, Account, logger)
    {
    }

    /// <summary>Initializes a token store at an explicit file path and backend identity.</summary>
    /// <param name="filePath">DPAPI ciphertext path used on Windows.</param>
    /// <param name="service">macOS keychain service or libsecret service label.</param>
    /// <param name="account">macOS keychain account or libsecret account.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public SecureTokenStore(
        string filePath,
        string service,
        string account,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        FilePath = Path.GetFullPath(filePath);
        _service = service;
        _account = account;
    }

    /// <summary>Gets the DPAPI ciphertext path used on Windows.</summary>
    public string FilePath { get; }

    /// <summary>Gets a value indicating whether a secure persistence backend exists.</summary>
    public bool IsAvailable => Backend switch
    {
        TokenBackend.WindowsDpapi => true,
        TokenBackend.MacKeychain => MacSecurityAvailable.Value,
        TokenBackend.LinuxSecret => LinuxSecretToolAvailable.Value,
        _ => false,
    };

    /// <summary>Gets the human-readable backend name.</summary>
    public string BackendName => Backend switch
    {
        TokenBackend.WindowsDpapi => "Windows DPAPI",
        TokenBackend.MacKeychain => "macOS Keychain",
        TokenBackend.LinuxSecret => "libsecret",
        _ => "memory only",
    };

    private static TokenBackend Backend =>
        OperatingSystem.IsWindows()
            ? TokenBackend.WindowsDpapi
            : OperatingSystem.IsMacOS()
                ? TokenBackend.MacKeychain
                : OperatingSystem.IsLinux()
                    ? TokenBackend.LinuxSecret
                    : TokenBackend.MemoryOnly;

    /// <summary>Loads the stored token, or <see langword="null"/> when none exists.</summary>
    /// <returns>The token, or <see langword="null"/>.</returns>
    public string? Load()
    {
        if (!IsAvailable)
        {
            return null;
        }

        try
        {
            return Backend switch
            {
                TokenBackend.WindowsDpapi => LoadDpapi(),
                TokenBackend.MacKeychain => LoadMacKeychain(),
                TokenBackend.LinuxSecret => LoadSecretTool(),
                _ => null,
            };
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception
            or InvalidOperationException)
        {
            _logger.Debug("The secure RetroAchievements token could not be read.", exception);
            return null;
        }
    }

    /// <summary>Saves a token, replacing the previous value.</summary>
    /// <param name="token">Token to persist. Empty clears the store.</param>
    /// <returns><see langword="true"/> when the token was stored securely.</returns>
    public bool Save(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Clear();
        }

        if (!IsAvailable)
        {
            return false;
        }

        try
        {
            return Backend switch
            {
                TokenBackend.WindowsDpapi => SaveDpapi(token),
                TokenBackend.MacKeychain => SaveMacKeychain(token),
                TokenBackend.LinuxSecret => SaveSecretTool(token),
                _ => false,
            };
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception
            or InvalidOperationException)
        {
            _logger.WithoutBugReport().Warning(
                "The secure RetroAchievements token could not be written.",
                exception);
            return false;
        }
    }

    /// <summary>Removes the stored token from the active backend.</summary>
    /// <returns><see langword="true"/> when the backend reported success.</returns>
    public bool Clear()
    {
        if (!IsAvailable)
        {
            return true;
        }

        try
        {
            return Backend switch
            {
                TokenBackend.WindowsDpapi => ClearDpapi(),
                TokenBackend.MacKeychain => RunMacSecurity(
                    ["delete-generic-password", "-a", _account, "-s", _service],
                    stdin: null).ExitCode == 0,
                TokenBackend.LinuxSecret => RunSecretTool(
                    ["clear", "service", _service, "account", _account],
                    stdin: null).ExitCode == 0,
                _ => true,
            };
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception
            or InvalidOperationException)
        {
            _logger.Debug("The secure RetroAchievements token could not be cleared.", exception);
            return false;
        }
    }

    private string? LoadDpapi()
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        byte[] protectedBytes = File.ReadAllBytes(FilePath);
        if (protectedBytes.Length == 0)
        {
            return null;
        }

        var input = new DataBlob { cbData = protectedBytes.Length, pbData = Marshal.AllocHGlobal(protectedBytes.Length) };
        try
        {
            Marshal.Copy(protectedBytes, 0, input.pbData, protectedBytes.Length);
            if (!CryptUnprotectData(
                    ref input,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out DataBlob output))
            {
                _logger.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"CryptUnprotectData failed with Win32 error {Marshal.GetLastWin32Error()}."));
                return null;
            }

            try
            {
                var bytes = new byte[output.cbData];
                Marshal.Copy(output.pbData, bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally
            {
                LocalFree(output.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.pbData);
        }
    }

    private bool SaveDpapi(string token)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(token);
        var input = new DataBlob { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
        try
        {
            Marshal.Copy(bytes, 0, input.pbData, bytes.Length);
            if (!CryptProtectData(
                    ref input,
                    _service,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out DataBlob output))
            {
                _logger.WithoutBugReport().Warning(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"CryptProtectData failed with Win32 error {Marshal.GetLastWin32Error()}."));
                return false;
            }

            try
            {
                var protectedBytes = new byte[output.cbData];
                Marshal.Copy(output.pbData, protectedBytes, 0, protectedBytes.Length);
                var directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(FilePath, protectedBytes);
                return true;
            }
            finally
            {
                LocalFree(output.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.pbData);
        }
    }

    private bool ClearDpapi()
    {
        if (File.Exists(FilePath))
        {
            File.Delete(FilePath);
        }

        return true;
    }

    private string? LoadMacKeychain()
    {
        CommandResult result = RunMacSecurity(
            ["find-generic-password", "-a", _account, "-s", _service, "-w"],
            stdin: null);
        return result.ExitCode == 0 ? Trim(result.Output) : null;
    }

    private bool SaveMacKeychain(string token)
    {
        CommandResult result = RunMacSecurity(
            ["add-generic-password", "-U", "-a", _account, "-s", _service, "-w", token],
            stdin: null);
        return result.ExitCode == 0;
    }

    private string? LoadSecretTool()
    {
        CommandResult result = RunSecretTool(
            ["lookup", "service", _service, "account", _account],
            stdin: null);
        return result.ExitCode == 0 ? Trim(result.Output) : null;
    }

    private bool SaveSecretTool(string token)
    {
        CommandResult result = RunSecretTool(
            ["store", $"--label={_service}", "service", _service, "account", _account],
            token);
        return result.ExitCode == 0;
    }

    private static bool ProbeSecretTool()
    {
        try
        {
            return RunSecretTool(["--version"], stdin: null).ExitCode == 0;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool ProbeMacSecurity()
    {
        return OperatingSystem.IsMacOS() && File.Exists("/usr/bin/security");
    }

    private static string? Trim(string value)
    {
        var trimmed = value.Trim('\r', '\n', ' ');
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static CommandResult RunMacSecurity(IReadOnlyList<string> arguments, string? stdin)
    {
        return Run("/usr/bin/security", arguments, stdin);
    }

    private static CommandResult RunSecretTool(IReadOnlyList<string> arguments, string? stdin)
    {
        return Run("secret-tool", arguments, stdin);
    }

    private static CommandResult Run(
        string fileName,
        IReadOnlyList<string> arguments,
        string? stdin)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin is not null,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start {fileName}.");
        if (stdin is not null)
        {
            process.StandardInput.Write(stdin);
            process.StandardInput.Close();
        }

        string output = process.StandardOutput.ReadToEnd();
        _ = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(5000))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process already exited between the timeout and the kill.
            }

            return new CommandResult(-1, output);
        }

        return new CommandResult(process.ExitCode, output);
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    private readonly record struct CommandResult(int ExitCode, string Output);

    private enum TokenBackend
    {
        MemoryOnly,
        WindowsDpapi,
        MacKeychain,
        LinuxSecret,
    }
}
