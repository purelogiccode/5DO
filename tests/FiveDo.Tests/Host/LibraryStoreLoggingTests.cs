using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class LibraryStoreLoggingTests
{
    [Fact]
    public void GameLibraryScanner_Deduplicate_UsesTheInjectedLogger()
    {
        var logger = new CapturingLogger();
        var entries = new[]
        {
            new GameLibraryEntry("first.iso", "ISO", 3, "F3AF1B13", "First", true, string.Empty),
            new GameLibraryEntry("second.iso", "ISO", 3, "F3AF1B13", "Second", true, string.Empty),
        };

        IReadOnlyList<GameLibraryEntry> result = GameLibraryScanner.Deduplicate(entries, logger);

        Assert.Single(result);
        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Debug
                && item.Message.Contains("deduplicated 1 disc", StringComparison.Ordinal));
    }

    [Fact]
    public void GameLibraryScanner_BeginScan_InvalidCoverDirectory_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            var logger = new CapturingLogger();

            GameLibraryScanner.Scan([directory], coverDirectory: "\0", logger: logger);

            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("Cover directory", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LibraryStateStore_LoadCorruptFile_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "library-state.json");
            File.WriteAllText(path, "{ not json");
            var logger = new CapturingLogger();

            LibraryState state = LibraryStateStore.Load(path, logger);

            Assert.Empty(state.Games);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("is unreadable", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LibraryMetadataStore_LoadCorruptFile_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "library-metadata.json");
            File.WriteAllText(path, "{ not json");
            var logger = new CapturingLogger();

            LibraryMetadata metadata = LibraryMetadataStore.Load(path, logger);

            Assert.Empty(metadata.Records);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("is unreadable", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LibraryMetadataCatalog_LoadUnsupportedVersion_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "library-metadata.json");
            File.WriteAllText(path, """{"version":99,"records":[]}""");
            var logger = new CapturingLogger();

            LibraryMetadataCatalog catalog = LibraryMetadataCatalog.Load(path, logger);

            Assert.Empty(catalog.Apply(
                new GameLibraryEntry("game.iso", "ISO", 3, "F3AF1B13", "Game", true, string.Empty)).Publisher);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("unsupported version 99", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LibraryMetadataStore_SaveFailure_UsesInjectedLoggerWithoutBugReport()
    {
        string directory = CreateTempDirectory();
        try
        {
            string blocker = Path.Combine(directory, "blocker");
            File.WriteAllText(blocker, "file");
            string invalidPath = Path.Combine(blocker, "library-metadata.json");
            var logger = new CapturingLogger();

            LibraryMetadataStore.Save(new LibraryMetadata(), invalidPath, logger);

            Assert.True(logger.WithoutBugReportRequested);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Warning
                    && item.Message.Contains("could not be written", StringComparison.Ordinal)
                    && item.Exception is not null);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("could not be written", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LibraryState_ResolveKeyInvalidPath_UsesTheInjectedLogger()
    {
        var logger = new CapturingLogger();

        string key = LibraryState.ResolveKey(string.Empty, "\0", logger);

        Assert.StartsWith("path:", key, StringComparison.Ordinal);
        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Debug
                && item.Message.Contains("unnormalized library state path", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MetadataCatalogClient_LookupFailure_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string missing = Path.Combine(directory, "missing.json");
            var logger = new CapturingLogger();
            using var client = new MetadataCatalogClient(logger: logger);

            MetadataLookupResult result = await client.LookupAsync(
                "Game",
                null,
                new Uri(missing).AbsoluteUri,
                Path.Combine(directory, "cache.json"),
                CancellationToken.None);

            Assert.NotNull(result.Warning);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("External metadata lookup failed", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-library-logging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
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
}
