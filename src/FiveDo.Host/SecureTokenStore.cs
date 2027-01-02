using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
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
    private const int ErrSecSuccess = 0;
    private const int ErrSecItemNotFound = -25300;
    private const string CoreFoundationFramework =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string SecurityFramework =
        "/System/Library/Frameworks/Security.framework/Security";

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

    /// <summary>
    /// Gets a value indicating whether the most recent <see cref="Load"/> failed to read
    /// an existing secret instead of finding no secret.
    /// </summary>
    public bool LastLoadFailed { get; private set; }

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
        LastLoadFailed = false;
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
            LastLoadFailed = true;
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
            bool saved = Backend switch
            {
                TokenBackend.WindowsDpapi => SaveDpapi(token),
                TokenBackend.MacKeychain => SaveMacKeychain(token),
                TokenBackend.LinuxSecret => SaveSecretTool(token),
                _ => false,
            };
            if (saved)
            {
                LastLoadFailed = false;
            }

            return saved;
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
            LastLoadFailed = false;
            return true;
        }

        try
        {
            bool cleared = Backend switch
            {
                TokenBackend.WindowsDpapi => ClearDpapi(),
                TokenBackend.MacKeychain => ClearMacKeychain(),
                TokenBackend.LinuxSecret => RunSecretTool(
                    ["clear", "service", _service, "account", _account],
                    stdin: null).ExitCode == 0,
                _ => true,
            };
            if (cleared)
            {
                LastLoadFailed = false;
            }

            return cleared;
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
            LastLoadFailed = true;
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
                LastLoadFailed = true;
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
                return AtomicFile.WriteAllBytes(
                    FilePath,
                    protectedBytes,
                    "secure RetroAchievements token",
                    _logger);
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
        if (TryLoadMacKeychainNative(_service, _account, out string? token, out bool nativeUnavailable))
        {
            return token;
        }

        if (!nativeUnavailable)
        {
            LastLoadFailed = true;
            return null;
        }

        CommandResult result = RunMacSecurity(
            ["find-generic-password", "-a", _account, "-s", _service, "-w"],
            stdin: null);
        if (result.ExitCode == 0)
        {
            return Trim(result.Output);
        }

        if (result.ExitCode != 44)
        {
            LastLoadFailed = true;
        }

        return null;
    }

    private bool SaveMacKeychain(string token)
    {
        if (TrySaveMacKeychainNative(_service, _account, token, out bool nativeUnavailable))
        {
            return true;
        }

        if (!nativeUnavailable)
        {
            return false;
        }

        // Fallback only for hosts where the Security framework binding is unavailable.
        // The native path above keeps the token out of process arguments.
        CommandResult result = RunMacSecurity(
            ["add-generic-password", "-U", "-a", _account, "-s", _service, "-w", token],
            stdin: null);
        return result.ExitCode == 0;
    }

    private bool ClearMacKeychain()
    {
        if (TryClearMacKeychainNative(_service, _account, out bool nativeUnavailable))
        {
            return true;
        }

        if (!nativeUnavailable)
        {
            return false;
        }

        return RunMacSecurity(
            ["delete-generic-password", "-a", _account, "-s", _service],
            stdin: null).ExitCode == 0;
    }

    private string? LoadSecretTool()
    {
        CommandResult result = RunSecretTool(
            ["lookup", "service", _service, "account", _account],
            stdin: null);
        if (result.ExitCode == 0)
        {
            return Trim(result.Output);
        }

        LastLoadFailed = true;
        return null;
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

    internal static CommandResult Run(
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

        // Read both pipes concurrently so a child that fills stderr cannot deadlock the
        // parent while it blocks in stdout ReadToEnd, and keep the timeout effective
        // even when the child never closes stdout.
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(10000))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process already exited between the timeout and the kill.
            }

            process.WaitForExit(1000);
            string partial = outputTask.IsCompletedSuccessfully ? outputTask.Result : string.Empty;
            return new CommandResult(-1, partial);
        }

        if (!Task.WaitAll([outputTask, errorTask], 2000))
        {
            // The process exited but a descendant may still hold the pipe handles.
            return new CommandResult(
                process.ExitCode,
                outputTask.IsCompletedSuccessfully ? outputTask.Result : string.Empty);
        }

        return new CommandResult(process.ExitCode, outputTask.Result);
    }

    private static bool TryLoadMacKeychainNative(
        string service,
        string account,
        out string? token,
        out bool nativeUnavailable)
    {
        token = null;
        nativeUnavailable = false;
        IntPtr query = IntPtr.Zero;
        IntPtr result = IntPtr.Zero;
        IntPtr serviceString = IntPtr.Zero;
        IntPtr accountString = IntPtr.Zero;
        try
        {
            IntPtr security = NativeLibrary.Load(SecurityFramework);
            IntPtr coreFoundation = NativeLibrary.Load(CoreFoundationFramework);
            IntPtr kSecClass = ReadSymbolPointer(security, "kSecClass");
            IntPtr kSecClassGenericPassword = ReadSymbolPointer(security, "kSecClassGenericPassword");
            IntPtr kSecAttrService = ReadSymbolPointer(security, "kSecAttrService");
            IntPtr kSecAttrAccount = ReadSymbolPointer(security, "kSecAttrAccount");
            IntPtr kSecReturnData = ReadSymbolPointer(security, "kSecReturnData");
            IntPtr kSecMatchLimit = ReadSymbolPointer(security, "kSecMatchLimit");
            IntPtr kSecMatchLimitOne = ReadSymbolPointer(security, "kSecMatchLimitOne");
            IntPtr kCFBooleanTrue = ReadSymbolPointer(coreFoundation, "kCFBooleanTrue");

            serviceString = CreateCfString(service);
            accountString = CreateCfString(account);
            if (serviceString == IntPtr.Zero || accountString == IntPtr.Zero)
            {
                return false;
            }

            query = CreateCfDictionary(
                coreFoundation,
                [kSecClass, kSecAttrService, kSecAttrAccount, kSecReturnData, kSecMatchLimit],
                [
                    kSecClassGenericPassword,
                    serviceString,
                    accountString,
                    kCFBooleanTrue,
                    kSecMatchLimitOne,
                ]);
            if (query == IntPtr.Zero)
            {
                return false;
            }

            int status = SecItemCopyMatching(query, out result);
            if (status == ErrSecItemNotFound)
            {
                return true;
            }

            if (status != ErrSecSuccess || result == IntPtr.Zero)
            {
                return false;
            }

            nint length = CFDataGetLength(result);
            if (length <= 0)
            {
                return true;
            }

            IntPtr bytes = CFDataGetBytePtr(result);
            if (bytes == IntPtr.Zero)
            {
                return false;
            }

            var buffer = new byte[checked((int)length)];
            Marshal.Copy(bytes, buffer, 0, buffer.Length);
            token = Encoding.UTF8.GetString(buffer);
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or InvalidOperationException
            or OverflowException)
        {
            _ = exception;
            nativeUnavailable = true;
            return false;
        }
        finally
        {
            if (result != IntPtr.Zero)
            {
                CFRelease(result);
            }

            if (query != IntPtr.Zero)
            {
                CFRelease(query);
            }

            if (serviceString != IntPtr.Zero)
            {
                CFRelease(serviceString);
            }

            if (accountString != IntPtr.Zero)
            {
                CFRelease(accountString);
            }
        }
    }

    private static bool TrySaveMacKeychainNative(
        string service,
        string account,
        string token,
        out bool nativeUnavailable)
    {
        nativeUnavailable = false;
        IntPtr query = IntPtr.Zero;
        IntPtr update = IntPtr.Zero;
        IntPtr add = IntPtr.Zero;
        IntPtr serviceString = IntPtr.Zero;
        IntPtr accountString = IntPtr.Zero;
        IntPtr data = IntPtr.Zero;
        try
        {
            IntPtr security = NativeLibrary.Load(SecurityFramework);
            IntPtr coreFoundation = NativeLibrary.Load(CoreFoundationFramework);
            IntPtr kSecClass = ReadSymbolPointer(security, "kSecClass");
            IntPtr kSecClassGenericPassword = ReadSymbolPointer(security, "kSecClassGenericPassword");
            IntPtr kSecAttrService = ReadSymbolPointer(security, "kSecAttrService");
            IntPtr kSecAttrAccount = ReadSymbolPointer(security, "kSecAttrAccount");
            IntPtr kSecValueData = ReadSymbolPointer(security, "kSecValueData");

            serviceString = CreateCfString(service);
            accountString = CreateCfString(account);
            byte[] bytes = Encoding.UTF8.GetBytes(token);
            data = CFDataCreate(IntPtr.Zero, bytes, bytes.Length);
            if (serviceString == IntPtr.Zero || accountString == IntPtr.Zero || data == IntPtr.Zero)
            {
                return false;
            }

            query = CreateCfDictionary(
                coreFoundation,
                [kSecClass, kSecAttrService, kSecAttrAccount],
                [kSecClassGenericPassword, serviceString, accountString]);
            update = CreateCfDictionary(coreFoundation, [kSecValueData], [data]);
            if (query == IntPtr.Zero || update == IntPtr.Zero)
            {
                return false;
            }

            int status = SecItemUpdate(query, update);
            if (status == ErrSecItemNotFound)
            {
                add = CreateCfDictionary(
                    coreFoundation,
                    [kSecClass, kSecAttrService, kSecAttrAccount, kSecValueData],
                    [kSecClassGenericPassword, serviceString, accountString, data]);
                if (add == IntPtr.Zero)
                {
                    return false;
                }

                IntPtr result;
                status = SecItemAdd(add, out result);
                if (result != IntPtr.Zero)
                {
                    CFRelease(result);
                }
            }

            return status == ErrSecSuccess;
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or InvalidOperationException)
        {
            _ = exception;
            nativeUnavailable = true;
            return false;
        }
        finally
        {
            if (add != IntPtr.Zero)
            {
                CFRelease(add);
            }

            if (update != IntPtr.Zero)
            {
                CFRelease(update);
            }

            if (query != IntPtr.Zero)
            {
                CFRelease(query);
            }

            if (data != IntPtr.Zero)
            {
                CFRelease(data);
            }

            if (serviceString != IntPtr.Zero)
            {
                CFRelease(serviceString);
            }

            if (accountString != IntPtr.Zero)
            {
                CFRelease(accountString);
            }
        }
    }

    private static bool TryClearMacKeychainNative(
        string service,
        string account,
        out bool nativeUnavailable)
    {
        nativeUnavailable = false;
        IntPtr query = IntPtr.Zero;
        IntPtr serviceString = IntPtr.Zero;
        IntPtr accountString = IntPtr.Zero;
        try
        {
            IntPtr security = NativeLibrary.Load(SecurityFramework);
            IntPtr coreFoundation = NativeLibrary.Load(CoreFoundationFramework);
            IntPtr kSecClass = ReadSymbolPointer(security, "kSecClass");
            IntPtr kSecClassGenericPassword = ReadSymbolPointer(security, "kSecClassGenericPassword");
            IntPtr kSecAttrService = ReadSymbolPointer(security, "kSecAttrService");
            IntPtr kSecAttrAccount = ReadSymbolPointer(security, "kSecAttrAccount");

            serviceString = CreateCfString(service);
            accountString = CreateCfString(account);
            if (serviceString == IntPtr.Zero || accountString == IntPtr.Zero)
            {
                return false;
            }

            query = CreateCfDictionary(
                coreFoundation,
                [kSecClass, kSecAttrService, kSecAttrAccount],
                [kSecClassGenericPassword, serviceString, accountString]);
            if (query == IntPtr.Zero)
            {
                return false;
            }

            int status = SecItemDelete(query);
            return status is ErrSecSuccess or ErrSecItemNotFound;
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or InvalidOperationException)
        {
            _ = exception;
            nativeUnavailable = true;
            return false;
        }
        finally
        {
            if (query != IntPtr.Zero)
            {
                CFRelease(query);
            }

            if (serviceString != IntPtr.Zero)
            {
                CFRelease(serviceString);
            }

            if (accountString != IntPtr.Zero)
            {
                CFRelease(accountString);
            }
        }
    }

    private static IntPtr CreateCfString(string value)
    {
        return CFStringCreateWithCString(IntPtr.Zero, value, 0x08000100);
    }

    private static IntPtr CreateCfDictionary(IntPtr coreFoundation, IntPtr[] keys, IntPtr[] values)
    {
        IntPtr keyCallbacks = NativeLibrary.GetExport(coreFoundation, "kCFTypeDictionaryKeyCallBacks");
        IntPtr valueCallbacks = NativeLibrary.GetExport(coreFoundation, "kCFTypeDictionaryValueCallBacks");
        return CFDictionaryCreate(
            IntPtr.Zero,
            keys,
            values,
            keys.Length,
            keyCallbacks,
            valueCallbacks);
    }

    private static IntPtr ReadSymbolPointer(IntPtr library, string name)
    {
        return Marshal.ReadIntPtr(NativeLibrary.GetExport(library, name));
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

    [DllImport(CoreFoundationFramework, EntryPoint = "CFStringCreateWithCString")]
    private static extern IntPtr CFStringCreateWithCString(
        IntPtr allocator,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string value,
        uint encoding);

    [DllImport(CoreFoundationFramework, EntryPoint = "CFDataCreate")]
    private static extern IntPtr CFDataCreate(IntPtr allocator, byte[] bytes, nint length);

    [DllImport(CoreFoundationFramework, EntryPoint = "CFDataGetLength")]
    private static extern nint CFDataGetLength(IntPtr data);

    [DllImport(CoreFoundationFramework, EntryPoint = "CFDataGetBytePtr")]
    private static extern IntPtr CFDataGetBytePtr(IntPtr data);

    [DllImport(CoreFoundationFramework, EntryPoint = "CFDictionaryCreate")]
    private static extern IntPtr CFDictionaryCreate(
        IntPtr allocator,
        IntPtr[] keys,
        IntPtr[] values,
        nint count,
        IntPtr keyCallbacks,
        IntPtr valueCallbacks);

    [DllImport(CoreFoundationFramework, EntryPoint = "CFRelease")]
    private static extern void CFRelease(IntPtr value);

    [DllImport(SecurityFramework, EntryPoint = "SecItemCopyMatching")]
    private static extern int SecItemCopyMatching(IntPtr query, out IntPtr result);

    [DllImport(SecurityFramework, EntryPoint = "SecItemAdd")]
    private static extern int SecItemAdd(IntPtr attributes, out IntPtr result);

    [DllImport(SecurityFramework, EntryPoint = "SecItemUpdate")]
    private static extern int SecItemUpdate(IntPtr query, IntPtr attributesToUpdate);

    [DllImport(SecurityFramework, EntryPoint = "SecItemDelete")]
    private static extern int SecItemDelete(IntPtr query);

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    internal readonly record struct CommandResult(int ExitCode, string Output);

    private enum TokenBackend
    {
        MemoryOnly,
        WindowsDpapi,
        MacKeychain,
        LinuxSecret,
    }
}
