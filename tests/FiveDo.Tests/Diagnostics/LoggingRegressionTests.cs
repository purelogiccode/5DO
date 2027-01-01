using System;
using System.Collections.Generic;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace FiveDo.Tests.Diagnostics;

public sealed class LoggingRegressionTests
{
    [Fact]
    public void SerilogAppLogger_CreatedBeforeInitialization_ResolvesLaterGlobalLogger()
    {
        var sink = new CapturingSink();
        IAppLogger adapter = SerilogAppLogger.Create(LogCategory.Video).WithoutBugReport();
        ILogger previous = Log.Logger;
        using Logger configured = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Sink(sink)
            .CreateLogger();
        try
        {
            Log.Logger = configured;
            adapter.Warning("late warning");
            adapter.Fatal("fatal crash", new InvalidOperationException("boom"));

            LogEvent warning = Assert.Single(
                sink.Events,
                item => string.Equals(item.RenderMessage(), "late warning", StringComparison.Ordinal));
            Assert.Equal(LogEventLevel.Warning, warning.Level);
            Assert.Equal(LogCategory.Video, Assert.IsType<ScalarValue>(warning.Properties["Category"]).Value);
            Assert.True(BugReportSink.IsSuppressed(warning));
            LogEvent fatal = Assert.Single(
                sink.Events,
                item => string.Equals(item.RenderMessage(), "fatal crash", StringComparison.Ordinal));
            Assert.Equal(LogEventLevel.Fatal, fatal.Level);
            Assert.NotNull(fatal.Exception);
        }
        finally
        {
            Log.Logger = previous;
        }
    }

    [Fact]
    public void BugReportFormatter_FallsBackToCategoryWhenSourceContextMissing()
    {
        var logEvent = new LogEvent(
            DateTimeOffset.UtcNow,
            LogEventLevel.Warning,
            exception: null,
            new MessageTemplateParser().Parse("warning without source context"),
            [new LogEventProperty("Category", new ScalarValue(LogCategory.Storage))]);

        BugReportPayload payload = BugReportFormatter.Create(logEvent, "Desktop");

        Assert.Contains("Source: FiveDo.Storage", payload.Message, StringComparison.Ordinal);
    }

    private sealed class CapturingSink : ILogEventSink
    {
        private readonly Lock _gate = new();
        private readonly List<LogEvent> _events = [];

        internal IReadOnlyList<LogEvent> Events
        {
            get
            {
                lock (_gate)
                {
                    return [.. _events];
                }
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (_gate)
            {
                _events.Add(logEvent);
            }
        }
    }
}
