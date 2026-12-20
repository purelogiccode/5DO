using System;
using FiveDo.Core;
using Serilog.Events;

namespace FiveDo.Diagnostics.Logging;

/// <summary>
/// Adapts a Serilog logger to <see cref="IAppLogger"/>. Service code depends on the
/// abstraction; only the composition and diagnostics edge references Serilog.
/// </summary>
public sealed class SerilogAppLogger : IAppLogger
{
    private readonly Serilog.ILogger _logger;

    /// <summary>Initializes a new adapter around a Serilog logger.</summary>
    /// <param name="logger">Serilog logger, or <see langword="null"/> to use the process logger.</param>
    public SerilogAppLogger(Serilog.ILogger? logger = null)
    {
        _logger = logger ?? Serilog.Log.Logger;
    }

    /// <summary>Creates an adapter for a subsystem category.</summary>
    /// <param name="category">Subsystem category.</param>
    /// <returns>A category-scoped adapter.</returns>
    public static IAppLogger Create(LogCategory category)
    {
        return new SerilogAppLogger(Serilog.Log.Logger.ForCategory(category));
    }

    /// <inheritdoc />
    public bool IsEnabled(AppLogLevel level) => _logger.IsEnabled(Map(level));

    /// <inheritdoc />
    public void Write(AppLogLevel level, string message, Exception? exception = null)
    {
        _logger.Write(Map(level), exception, "{Message:l}", message);
    }

    /// <inheritdoc />
    public IAppLogger ForCategory(LogCategory category)
    {
        return new SerilogAppLogger(_logger.ForCategory(category));
    }

    /// <inheritdoc />
    public IAppLogger WithoutBugReport()
    {
        return new SerilogAppLogger(_logger.WithoutBugReport());
    }

    private static LogEventLevel Map(AppLogLevel level) => level switch
    {
        AppLogLevel.Debug => LogEventLevel.Debug,
        AppLogLevel.Information => LogEventLevel.Information,
        AppLogLevel.Warning => LogEventLevel.Warning,
        AppLogLevel.Error => LogEventLevel.Error,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown log level."),
    };
}
