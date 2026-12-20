using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Achievements;
using FiveDo.Core;
using FiveDo.Diagnostics.Donations;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Storage;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace FiveDo.Tests.Host;

[Collection("Logging")]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "AccessToDisposedClosure",
    Justification = "The captured HTTP client is disposed after the awaited verification completes.")]
public sealed class HandledFallbackLoggingTests
{
    [Fact]
    public void NvramStore_InvalidFallbackImage_IsLoggedWithoutFilingABugReport()
    {
        string directory = CreateDirectory();
        try
        {
            string primaryPath = Path.Combine(directory, "per-game", "game.0.ram");
            string fallbackPath = Path.Combine(directory, "nvram.ram");
            File.WriteAllBytes(fallbackPath, new byte[100]);

            LogEvent warning = Capture(
                () =>
                {
                    var store = new NvramStore(primaryPath, [fallbackPath]);
                    NvramImage image = store.LoadOrCreate();
                    Assert.Equal(EmulatorConstants.NvramSize, image.Data.Length);
                },
                "Fallback NVRAM image");

            Assert.True(BugReportSink.IsSuppressed(warning));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void PendingLeaderboardQueue_InvalidFile_IsLoggedWithoutFilingABugReport()
    {
        string directory = CreateDirectory();
        try
        {
            string path = Path.Combine(directory, "leaderboards.json");
            File.WriteAllText(
                path,
                """{"payload":"eyJlbnRyaWVzIjpbXX0=","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""",
                Encoding.UTF8);

            var sink = new CapturingSink();
            using Logger logger = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .WriteTo.Sink(sink)
                .CreateLogger();
            var queue = new PendingLeaderboardQueue(path, new SerilogAppLogger(logger));

            Assert.Equal(0, queue.Count);
            LogEvent warning = FindWarning(sink, "pending-leaderboard queue");
            Assert.True(BugReportSink.IsSuppressed(warning));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task DonationVerificationClient_ApiFailureWarning_IsLoggedWithoutFilingABugReport()
    {
        using var http = new HttpClient(new StatusHandler(HttpStatusCode.Unauthorized));
        var options = new DonationVerificationOptions
        {
            Endpoint = "https://example.test/api/donations/verify",
            ApiKey = "test-key",
            ApplicationSlug = "5do",
        };

        LogEvent warning = await CaptureAsync(
            () => DonationVerificationClient.VerifyAsync(
                "donor@example.com",
                options,
                http,
                CancellationToken.None),
            "donation verification API rejected");

        Assert.True(BugReportSink.IsSuppressed(warning));
    }

    private static LogEvent Capture(Action action, string messageFragment)
    {
        var sink = new CapturingSink();
        using Logger logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Sink(sink)
            .CreateLogger();
        ILogger previous = Log.Logger;
        Log.Logger = logger;
        try
        {
            action();
        }
        finally
        {
            Log.Logger = previous;
        }

        return FindWarning(sink, messageFragment);
    }

    private static async Task<LogEvent> CaptureAsync(Func<Task> action, string messageFragment)
    {
        var sink = new CapturingSink();
        using Logger logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Sink(sink)
            .CreateLogger();
        ILogger previous = Log.Logger;
        Log.Logger = logger;
        try
        {
            await action().ConfigureAwait(false);
        }
        finally
        {
            Log.Logger = previous;
        }

        return FindWarning(sink, messageFragment);
    }

    private static LogEvent FindWarning(CapturingSink sink, string messageFragment)
    {
        LogEvent? warning = sink.Events.Find(logEvent =>
            logEvent.Level == LogEventLevel.Warning
            && logEvent.RenderMessage().Contains(messageFragment, StringComparison.Ordinal));
        Assert.NotNull(warning);
        return warning;
    }

    private static string CreateDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-logging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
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

    private sealed class StatusHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;

        public StatusHandler(HttpStatusCode status)
        {
            _status = status;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(_status));
        }
    }
}
