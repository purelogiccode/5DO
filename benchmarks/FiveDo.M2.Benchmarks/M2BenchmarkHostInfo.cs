using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace FiveDo.M2.Benchmarks;

[System.Diagnostics.CodeAnalysis.SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global", Justification = "Serialized by System.Text.Json.")]
internal sealed class M2BenchmarkHostInfo
{
    public string RuntimeVersion { get; init; } = string.Empty;

    public string OsDescription { get; init; } = string.Empty;

    public string OsArchitecture { get; init; } = string.Empty;

    public string ProcessArchitecture { get; init; } = string.Empty;

    public int ProcessorCount { get; init; }

    public string? CpuModel { get; init; }

    public static M2BenchmarkHostInfo Capture()
    {
        return new M2BenchmarkHostInfo
        {
            RuntimeVersion = RuntimeInformation.FrameworkDescription,
            OsDescription = RuntimeInformation.OSDescription,
            OsArchitecture = RuntimeInformation.OSArchitecture.ToString(),
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            ProcessorCount = Environment.ProcessorCount,
            CpuModel = TryGetCpuModel(),
        };
    }

    private static string? TryGetCpuModel()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                string? registryName = TryGetWindowsCpuModel();
                if (!string.IsNullOrWhiteSpace(registryName))
                {
                    return registryName.Trim();
                }

                return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
            }

            if (OperatingSystem.IsLinux() && File.Exists("/proc/cpuinfo"))
            {
                foreach (string line in File.ReadLines("/proc/cpuinfo"))
                {
                    if (line.StartsWith("model name", StringComparison.OrdinalIgnoreCase))
                    {
                        int colon = line.IndexOf(':', StringComparison.Ordinal);
                        if (colon >= 0)
                        {
                            return line[(colon + 1)..].Trim();
                        }
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or PlatformNotSupportedException)
        {
            return null;
        }

        return null;
    }

    [SupportedOSPlatform("windows")]
    private static string? TryGetWindowsCpuModel()
    {
        return Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
            "ProcessorNameString",
            null) as string;
    }
}
