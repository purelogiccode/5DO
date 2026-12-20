using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Opens a folder in the platform file manager without treating the folder itself as
/// an executable.
/// </summary>
/// <remarks>
/// Shell-executing a directory works on most Windows installations but can fail with
/// <see cref="Win32Exception"/> when the path is restricted or the shell association is
/// unavailable. Starting Explorer/open/xdg-open explicitly gives a predictable command and
/// lets callers report an error instead of faulting the UI thread.
/// </remarks>
internal static class FolderLauncher
{
    /// <summary>Creates the folder when needed and opens it in the platform file manager.</summary>
    /// <param name="folder">Folder to open.</param>
    /// <param name="error">An error message when the folder could not be opened.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the file manager was started.</returns>
    public static bool TryOpen(string? folder, out string? error, IAppLogger? logger = null)
    {
        error = null;
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        if (string.IsNullOrWhiteSpace(folder))
        {
            error = "No folder was selected.";
            return false;
        }

        try
        {
            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            error = exception.Message;
            log.Debug(
                string.Create(CultureInfo.InvariantCulture, $"The folder {folder} could not be created."),
                exception);
            return false;
        }

        try
        {
            using Process? process = Process.Start(CreateStartInfo(
                folder,
                OperatingSystem.IsWindows(),
                OperatingSystem.IsMacOS()));
            if (process is null)
            {
                error = "The file manager did not start.";
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is Win32Exception
            or IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            error = exception.Message;
            log.Debug(
                string.Create(CultureInfo.InvariantCulture, $"The folder {folder} could not be opened."),
                exception);
            return false;
        }
    }

    /// <summary>Builds the platform-specific file-manager command.</summary>
    /// <param name="folder">Folder to open.</param>
    /// <param name="isWindows">Whether the target is Windows.</param>
    /// <param name="isMacOs">Whether the target is macOS.</param>
    /// <returns>The process start information.</returns>
    internal static ProcessStartInfo CreateStartInfo(string folder, bool isWindows, bool isMacOs)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = isWindows ? "explorer.exe" : isMacOs ? "open" : "xdg-open",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(folder);
        return startInfo;
    }
}
