using System;
using System.Diagnostics;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host.Updates;

/// <summary>
/// Opens a release or asset page in the user's default browser.
/// </summary>
public static class UpdateLauncher
{
    /// <summary>Opens an HTTP(S) URL with the platform shell.</summary>
    /// <param name="url">Release or download URL.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the browser was started.</returns>
    public static bool TryOpen(string? url, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            || (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
                && !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)))
        {
            return false;
        }

        try
        {
            using Process process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true,
            }) ?? throw new InvalidOperationException("The shell did not start a browser.");
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or PlatformNotSupportedException)
        {
            log.Debug("The release page could not be opened.", exception);
            return false;
        }
    }
}
