using System;
using System.IO;
using System.Reflection;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Machine;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace FiveDo.Tests.Host;

[CollectionDefinition("Logging", DisableParallelization = true)]
public sealed class LoggingTestsGroup
{
}

[Collection("Logging")]
public sealed class DiscReadErrorLoggingTests
{
    [Fact]
    public void CoreRunner_DiscReadFailure_IsLoggedWithoutFilingABugReport()
    {
        var machine = new FiveDoMachine();
        machine.LoadBios(new byte[EmulatorConstants.RomBankSize]);
        machine.Reset();
        using var runner = new CoreRunner(machine);

        var sink = new CapturingSink();
        using Logger logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Sink(sink)
            .CreateLogger();
        ILogger previous = Serilog.Log.Logger;
        Serilog.Log.Logger = logger;
        try
        {
            MethodInfo onDiscReadError = typeof(CoreRunner).GetMethod(
                "OnDiscReadError",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("OnDiscReadError was not found.");
            onDiscReadError.Invoke(
                runner,
                [3714, new IOException("CRC error while reading the disc image.")]);
        }
        finally
        {
            Serilog.Log.Logger = previous;
        }

        LogEvent logEvent = Assert.IsType<LogEvent>(sink.Last);
        Assert.Equal(LogEventLevel.Warning, logEvent.Level);
        Assert.Contains("sector 3714", logEvent.RenderMessage(), StringComparison.Ordinal);
        Assert.True(BugReportSink.IsSuppressed(logEvent));
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public LogEvent? Last { get; private set; }

        public void Emit(LogEvent logEvent)
        {
            Last = logEvent;
        }
    }
}
