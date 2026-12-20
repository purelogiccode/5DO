using System;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Holds a macOS <c>NSProcessInfo</c> activity assertion while the desktop shell is open.
/// </summary>
/// <remarks>
/// App Nap can suspend background threads and coalesce timers when a window is covered or
/// the app is in the background. On the emulator core thread that shows up as a stop or
/// reset timeout and as stalled frame pacing. The assertion uses
/// <c>NSActivityUserInitiatedAllowingIdleSystemSleep | NSActivityLatencyCritical</c>, so the
/// user can still put the machine to sleep.
/// </remarks>
internal sealed class MacProcessActivity : IDisposable
{
    private readonly IAppLogger _logger;
    private nint _activity;
    private bool _disposed;

    private MacProcessActivity(nint activity, IAppLogger logger)
    {
        _activity = activity;
        _logger = logger;
    }

    /// <summary>Starts the activity assertion, or returns <see langword="null"/> when unavailable.</summary>
    /// <param name="reason">Reason shown in macOS power diagnostics.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The assertion, or <see langword="null"/> on other platforms or on failure.</returns>
    internal static MacProcessActivity? Begin(string reason, IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            nint activity = MacObjC.BeginProcessActivity(reason);
            return activity == 0 ? null : new MacProcessActivity(activity, logger ?? SerilogAppLogger.Create(LogCategory.Host));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            (logger ?? SerilogAppLogger.Create(LogCategory.Host)).Debug("The macOS process activity could not be started.", exception);
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        nint activity = _activity;
        _activity = 0;
        if (activity == 0 || !OperatingSystem.IsMacOS())
        {
            return;
        }

        try
        {
            MacObjC.EndProcessActivity(activity);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.Debug("The macOS process activity could not be ended.", exception);
        }
    }
}
