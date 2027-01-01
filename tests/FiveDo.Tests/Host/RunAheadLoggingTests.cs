using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Machine;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace FiveDo.Tests.Host;

[Collection("Logging")]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "AccessToDisposedClosure",
    Justification = "The runner is stopped before the test exits the using scope.")]
public sealed class RunAheadLoggingTests
{
    [Fact]
    public void CoreRunner_RunAheadOverrunAutoDisable_IsLoggedWithoutFilingABugReport()
    {
        var sink = new CapturingSink();
        using Logger logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Sink(sink)
            .CreateLogger();
        var machine = new FiveDoMachine();
        machine.LoadBios(new byte[EmulatorConstants.RomBankSize]);
        machine.Reset();
        using var runner = new CoreRunner(
            machine,
            frameSink: _ => Thread.Sleep(30),
            logger: new SerilogAppLogger(logger));
        runner.RunAhead = 1;
        runner.Start();
        Assert.True(
            SpinWait.SpinUntil(() => runner.RunAheadAutoDisabled, TimeSpan.FromSeconds(10)),
            $"frames={runner.Frames} presented={runner.PresentedFrames}");
        runner.Stop();

        LogEvent? warning = sink.Events.Find(logEvent =>
            logEvent.Level == LogEventLevel.Warning
            && logEvent.RenderMessage().Contains(
                "Run-ahead disabled automatically",
                StringComparison.Ordinal));
        Assert.NotNull(warning);
        Assert.True(BugReportSink.IsSuppressed(warning));
    }

    [Fact]
    public void CoreRunner_RunAheadSnapshotRejection_IsLoggedWithoutFilingABugReport()
    {
        var sink = new CapturingSink();
        using Logger logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Sink(sink)
            .CreateLogger();
        var machine = new FiveDoMachine();
        machine.LoadBios(new byte[EmulatorConstants.RomBankSize]);
        machine.Reset();
        using var runner = new CoreRunner(machine, logger: new SerilogAppLogger(logger));
        MethodInfo logRejection = typeof(CoreRunner).GetMethod(
            "LogRunAheadSnapshotRejected",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("LogRunAheadSnapshotRejected was not found.");
        logRejection.Invoke(runner, [new InvalidStateException("incompatible section")]);

        LogEvent? warning = sink.Events.Find(logEvent =>
            logEvent.Level == LogEventLevel.Warning
            && logEvent.RenderMessage().Contains(
                "Run-ahead state snapshot was rejected",
                StringComparison.Ordinal));
        Assert.NotNull(warning);
        Assert.True(BugReportSink.IsSuppressed(warning));
    }

    private sealed class CapturingSink : ILogEventSink
    {
        private readonly Lock _gate = new();

        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent)
        {
            lock (_gate)
            {
                Events.Add(logEvent);
            }
        }
    }
}
