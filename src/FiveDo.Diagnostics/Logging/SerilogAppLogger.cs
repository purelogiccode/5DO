using System;
using System.Threading;
using FiveDo.Core;
using Serilog.Events;

namespace FiveDo.Diagnostics.Logging;

/// <summary>
/// Adapts a Serilog logger to <see cref="IAppLogger"/>. Service code depends on the
/// abstraction; only the composition and diagnostics edge references Serilog.
/// </summary>
/// <remarks>
/// Adapters created through <see cref="Create"/> resolve the process logger lazily on
/// each call. This keeps loggers created before host initialization (for example static
/// service defaults loaded while reading privacy settings) attached to the configured
/// pipeline once logging starts, and lets them follow reinitialization after shutdown.
/// </remarks>
public sealed class SerilogAppLogger : IAppLogger
{
    private readonly Serilog.ILogger? _logger;
    private readonly LogCategory? _category;
    private readonly bool _withoutBugReport;
    private Serilog.ILogger? _cachedSource;
    private Serilog.ILogger? _cachedLogger;

    /// <summary>Initializes a new adapter around a Serilog logger.</summary>
    /// <param name="logger">Serilog logger, or <see langword="null"/> to use the process logger.</param>
    public SerilogAppLogger(Serilog.ILogger? logger = null)
    {
        _logger = logger;
    }

    private SerilogAppLogger(
        Serilog.ILogger? logger,
        LogCategory? category,
        bool withoutBugReport)
    {
        _logger = logger;
        _category = category;
        _withoutBugReport = withoutBugReport;
    }

    /// <summary>Creates an adapter for a subsystem category.</summary>
    /// <param name="category">Subsystem category.</param>
    /// <returns>A category-scoped adapter.</returns>
    public static IAppLogger Create(LogCategory category)
    {
        return new SerilogAppLogger(logger: null, category, withoutBugReport: false);
    }

    /// <inheritdoc />
    public bool IsEnabled(AppLogLevel level) => Resolve().IsEnabled(Map(level));

    /// <inheritdoc />
    public void Write(AppLogLevel level, string message, Exception? exception = null)
    {
        Resolve().Write(Map(level), exception, "{Message:l}", message);
    }

    /// <inheritdoc />
    public IAppLogger ForCategory(LogCategory category)
    {
        return new SerilogAppLogger(_logger, category, _withoutBugReport);
    }

    /// <inheritdoc />
    public IAppLogger WithoutBugReport()
    {
        return new SerilogAppLogger(_logger, _category, withoutBugReport: true);
    }

    private Serilog.ILogger Resolve()
    {
        Serilog.ILogger source = _logger ?? Serilog.Log.Logger;
        if (ReferenceEquals(source, Volatile.Read(ref _cachedSource)))
        {
            Serilog.ILogger? cached = Volatile.Read(ref _cachedLogger);
            if (cached is not null)
            {
                return cached;
            }
        }

        Serilog.ILogger resolved = source;
        if (_category is { } category)
        {
            resolved = resolved.ForCategory(category);
        }

        if (_withoutBugReport)
        {
            resolved = resolved.WithoutBugReport();
        }

        Volatile.Write(ref _cachedSource, source);
        Volatile.Write(ref _cachedLogger, resolved);
        return resolved;
    }

    private static LogEventLevel Map(AppLogLevel level) => level switch
    {
        AppLogLevel.Debug => LogEventLevel.Debug,
        AppLogLevel.Information => LogEventLevel.Information,
        AppLogLevel.Warning => LogEventLevel.Warning,
        AppLogLevel.Error => LogEventLevel.Error,
        AppLogLevel.Fatal => LogEventLevel.Fatal,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown log level."),
    };
}
