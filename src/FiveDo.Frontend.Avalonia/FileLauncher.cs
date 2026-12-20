using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace FiveDo.Frontend.Avalonia;

/// <summary>Opens a file with the platform's default application.</summary>
internal static class FileLauncher
{
    /// <summary>Opens a file path in the registered desktop application.</summary>
    /// <param name="path">File path to open.</param>
    /// <param name="error">An error message when the file could not be opened.</param>
    /// <returns><see langword="true"/> when the viewer was started.</returns>
    public static bool TryOpen(string? path, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "No file was selected.";
            return false;
        }

        try
        {
            string fullPath = Path.GetFullPath(path);
            using Process? process = Process.Start(new ProcessStartInfo(fullPath)
            {
                UseShellExecute = true,
            });
            if (process is null)
            {
                error = "The file viewer did not start.";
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
            Serilog.Log.Debug(exception, "The file {Path} could not be opened.", path);
            return false;
        }
    }
}
