using System;
using System.Globalization;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Runs asynchronous UI event handlers without letting an unhandled exception escape
/// the dispatcher loop and terminate the process.
/// </summary>
internal static class AsyncEvent
{
    /// <summary>Starts an asynchronous operation and logs any exception it raises.</summary>
    /// <param name="operation">Operation to run.</param>
    /// <param name="description">Description used in the log message.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    internal static void Run(Func<Task> operation, string description, IAppLogger? logger = null)
    {
        _ = RunCoreAsync(operation, description, logger);
    }

    private static async Task RunCoreAsync(
        Func<Task> operation,
        string description,
        IAppLogger? logger)
    {
        try
        {
            await operation().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            (logger ?? SerilogAppLogger.Create(LogCategory.Host)).Error(
                string.Create(CultureInfo.InvariantCulture, $"Unhandled exception while {description}."),
                exception);
        }
    }
}
