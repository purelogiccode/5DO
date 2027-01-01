using System;
using System.Collections.Generic;
using System.Threading;
using FiveDo.Core;

namespace FiveDo.Tests.Core;

public sealed class AppLoggerTemplateTests
{
    [Fact]
    public void TemplateOverload_FormatsNamedArgumentsAndSpecifiers()
    {
        var logger = new RecordingLogger();

        logger.Information(
            "Loaded {Name} in {Elapsed:F1} ms ({Count}, {Path})",
            "Game",
            12.3,
            3,
            "/games/game.iso");

        CapturedEvent item = Assert.Single(logger.Events);
        Assert.Equal(AppLogLevel.Information, item.Level);
        Assert.Equal("Loaded Game in 12.3 ms (3, /games/game.iso)", item.Message);
        Assert.Null(item.Exception);
    }

    [Fact]
    public void TemplateOverloadWithException_AttachesTheException()
    {
        var logger = new RecordingLogger();
        var exception = new InvalidOperationException("boom");

        logger.Debug(exception, "Path {Path} failed with {Error}", "/x", exception.Message);

        CapturedEvent item = Assert.Single(logger.Events);
        Assert.Equal(AppLogLevel.Debug, item.Level);
        Assert.Equal("Path /x failed with boom", item.Message);
        Assert.Same(exception, item.Exception);
    }

    [Fact]
    public void SingleExceptionArgument_StillUsesTheExceptionOverload()
    {
        var logger = new RecordingLogger();
        var exception = new InvalidOperationException("handled");

        logger.Warning("Handled condition", exception);

        CapturedEvent item = Assert.Single(logger.Events);
        Assert.Equal("Handled condition", item.Message);
        Assert.Same(exception, item.Exception);
    }

    [Fact]
    public void WithoutBugReport_TemplateOverloadPreservesTheScope()
    {
        var logger = new RecordingLogger();

        logger.WithoutBugReport().Warning("Handled {Path}", "/games/game.iso");

        CapturedEvent item = Assert.Single(logger.Events);
        Assert.True(logger.WithoutBugReportRequested);
        Assert.Equal("Handled /games/game.iso", item.Message);
    }

    [Fact]
    public void TemplateOverload_SkipsFormattingWhenLevelIsDisabled()
    {
        var logger = new RecordingLogger { Enabled = false };

        logger.Debug("Disabled {Value}", 42);

        Assert.Empty(logger.Events);
    }

    private sealed record CapturedEvent(AppLogLevel Level, string Message, Exception? Exception);

    private sealed class RecordingLogger : IAppLogger
    {
        private readonly Lock _gate = new();
        private readonly List<CapturedEvent> _events = [];

        public bool Enabled { get; set; } = true;

        public bool WithoutBugReportRequested { get; private set; }

        public IReadOnlyList<CapturedEvent> Events
        {
            get
            {
                lock (_gate)
                {
                    return [.. _events];
                }
            }
        }

        public bool IsEnabled(AppLogLevel level) => Enabled;

        public void Write(AppLogLevel level, string message, Exception? exception = null)
        {
            lock (_gate)
            {
                _events.Add(new CapturedEvent(level, message, exception));
            }
        }

        public IAppLogger ForCategory(LogCategory category) => this;

        public IAppLogger WithoutBugReport()
        {
            WithoutBugReportRequested = true;
            return this;
        }
    }
}
