using System;

namespace FiveDo.Core;

/// <summary>Severity levels for host service diagnostics.</summary>
public enum AppLogLevel
{
    /// <summary>Verbose diagnostic detail.</summary>
    Debug,

    /// <summary>Normal lifecycle information.</summary>
    Information,

    /// <summary>Recoverable or unexpected condition.</summary>
    Warning,

    /// <summary>Operation failed.</summary>
    Error,
}

/// <summary>
/// Logging contract injected into application services so they do not call a global
/// logging facade directly.
/// </summary>
public interface IAppLogger
{
    /// <summary>Gets a value indicating whether a level is enabled for this logger.</summary>
    /// <param name="level">Level to test.</param>
    /// <returns><see langword="true"/> when events at the level are emitted.</returns>
    bool IsEnabled(AppLogLevel level);

    /// <summary>Writes a message at the requested level.</summary>
    /// <param name="level">Event level.</param>
    /// <param name="message">Already formatted message text.</param>
    /// <param name="exception">Optional exception.</param>
    void Write(AppLogLevel level, string message, Exception? exception = null);

    /// <summary>Returns a logger scoped to an emulator subsystem category.</summary>
    /// <param name="category">Subsystem category.</param>
    /// <returns>A logger carrying the category.</returns>
    IAppLogger ForCategory(LogCategory category);

    /// <summary>Returns a logger that marks handled conditions as non-defect diagnostics.</summary>
    /// <returns>A logger whose warnings do not reach the bug-report sink.</returns>
    IAppLogger WithoutBugReport();
}

/// <summary>A logger that drops every event; useful for tests and headless defaults.</summary>
public sealed class NullAppLogger : IAppLogger
{
    /// <summary>Gets the shared no-op logger.</summary>
    public static NullAppLogger Instance { get; } = new();

    private NullAppLogger()
    {
    }

    /// <inheritdoc />
    public bool IsEnabled(AppLogLevel level) => false;

    /// <inheritdoc />
    public void Write(AppLogLevel level, string message, Exception? exception = null)
    {
    }

    /// <inheritdoc />
    public IAppLogger ForCategory(LogCategory category) => this;

    /// <inheritdoc />
    public IAppLogger WithoutBugReport() => this;
}

/// <summary>Convenience methods for <see cref="IAppLogger"/>.</summary>
public static class AppLoggerExtensions
{
    /// <summary>Writes a debug event.</summary>
    /// <param name="logger">Target logger.</param>
    /// <param name="message">Formatted message.</param>
    /// <param name="exception">Optional exception.</param>
    public static void Debug(this IAppLogger logger, string message, Exception? exception = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        logger.Write(AppLogLevel.Debug, message, exception);
    }

    /// <summary>Writes an informational event.</summary>
    /// <param name="logger">Target logger.</param>
    /// <param name="message">Formatted message.</param>
    /// <param name="exception">Optional exception.</param>
    public static void Information(this IAppLogger logger, string message, Exception? exception = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        logger.Write(AppLogLevel.Information, message, exception);
    }

    /// <summary>Writes a warning event.</summary>
    /// <param name="logger">Target logger.</param>
    /// <param name="message">Formatted message.</param>
    /// <param name="exception">Optional exception.</param>
    public static void Warning(this IAppLogger logger, string message, Exception? exception = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        logger.Write(AppLogLevel.Warning, message, exception);
    }

    /// <summary>Writes an error event.</summary>
    /// <param name="logger">Target logger.</param>
    /// <param name="message">Formatted message.</param>
    /// <param name="exception">Optional exception.</param>
    public static void Error(this IAppLogger logger, string message, Exception? exception = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        logger.Write(AppLogLevel.Error, message, exception);
    }
}
