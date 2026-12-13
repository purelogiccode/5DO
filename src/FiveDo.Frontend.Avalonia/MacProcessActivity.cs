using System;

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
    private nint _activity;
    private bool _disposed;

    private MacProcessActivity(nint activity)
    {
        _activity = activity;
    }

    /// <summary>Starts the activity assertion, or returns <see langword="null"/> when unavailable.</summary>
    /// <param name="reason">Reason shown in macOS power diagnostics.</param>
    /// <returns>The assertion, or <see langword="null"/> on other platforms or on failure.</returns>
    internal static MacProcessActivity? Begin(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            nint activity = MacObjC.BeginProcessActivity(reason);
            return activity == 0 ? null : new MacProcessActivity(activity);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Serilog.Log.Debug(exception, "The macOS process activity could not be started.");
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
            Serilog.Log.Debug(exception, "The macOS process activity could not be ended.");
        }
    }
}
