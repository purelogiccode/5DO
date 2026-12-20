using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Donations;
using FiveDo.Diagnostics.Statistics;

namespace FiveDo.Tests.Diagnostics;

public sealed class DiagnosticsLoggingInjectionTests
{
    [Fact]
    public async Task DonationVerificationClient_ApiFailure_UsesOptionsLoggerWithoutBugReport()
    {
        using var http = new HttpClient(new StatusHandler(HttpStatusCode.Unauthorized));
        var logger = new CapturingLogger();
        var options = new DonationVerificationOptions
        {
            Endpoint = "https://example.test/api/donations/verify",
            ApiKey = "test-key",
            ApplicationSlug = "5do",
            Logger = logger,
        };

        DonationVerificationResult result = await DonationVerificationClient.VerifyAsync(
            "donor@example.com",
            options,
            http,
            CancellationToken.None);

        Assert.Equal(DonationVerificationStatus.Unavailable, result.Status);
        Assert.True(logger.WithoutBugReportRequested);
        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Warning
                && item.Message.Contains("rejected the configured API key", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApplicationStatsClient_TrackLaunchAsync_UsesTheInjectedLogger()
    {
        using var http = new HttpClient(new StatusHandler(HttpStatusCode.OK, "{}"));
        var logger = new CapturingLogger();
        var options = new ApplicationStatsOptions
        {
            Endpoint = "https://example.test/ApplicationStats/stats",
            ApiKey = "test-key",
        };

        await ApplicationStatsClient.TrackLaunchAsync(options, http, logger);

        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Debug
                && item.Message.Contains("Application stats recorded", StringComparison.Ordinal));
    }

    private sealed record CapturedEvent(AppLogLevel Level, string Message, Exception? Exception);

    private sealed class CapturingLogger : IAppLogger
    {
        private readonly Lock _gate = new();
        private readonly List<CapturedEvent> _events = [];

        internal IReadOnlyList<CapturedEvent> Events
        {
            get
            {
                lock (_gate)
                {
                    return [.. _events];
                }
            }
        }

        internal bool WithoutBugReportRequested { get; private set; }

        public bool IsEnabled(AppLogLevel level) => true;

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

    private sealed class StatusHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        internal StatusHandler(HttpStatusCode status, string body = "")
        {
            _status = status;
            _body = body;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body),
            });
        }
    }
}
