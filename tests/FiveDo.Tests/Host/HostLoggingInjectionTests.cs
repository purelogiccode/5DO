using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Storage;

namespace FiveDo.Tests.Host;

public sealed class HostLoggingInjectionTests
{
    [Fact]
    public void AppSettingsStore_InvalidJson_UsesTheInjectedLoggerWithoutBugReport()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "{ not json");
            var logger = new CapturingLogger();

            AppSettings settings = AppSettingsStore.Load(path, logger);

            Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
            Assert.True(logger.WithoutBugReportRequested);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Warning
                    && item.Message.Contains("is invalid; using defaults", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameConfigStore_LoadDocuments_InvalidFile_UsesTheInjectedLoggerWithoutBugReport()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "bad.json"), "{ not json");
            var logger = new CapturingLogger();

            Dictionary<string, GameConfigDocument> documents = GameConfigStore.LoadDocuments(directory, logger);

            Assert.Empty(documents);
            Assert.True(logger.WithoutBugReportRequested);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Warning
                    && item.Message.Contains("could not be loaded and was skipped", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SettingsPersistence_SaveFailure_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string blocker = Path.Combine(directory, "blocker");
            File.WriteAllText(blocker, "file");
            string settingsPath = Path.Combine(blocker, "settings.json");
            var logger = new CapturingLogger();

            bool saved = SettingsPersistence.Save(new AppSettings(), settingsPath, logger);

            Assert.False(saved);
            Assert.True(logger.WithoutBugReportRequested);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Warning
                    && item.Message.Contains("settings file", StringComparison.Ordinal)
                    && item.Message.Contains("could not be written", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BiosDiscovery_InvalidPath_UsesTheInjectedLogger()
    {
        var logger = new CapturingLogger();

        BiosDiscoveryResult result = BiosDiscovery.Discover(
            [new BiosDiscoveryLocation("\0", "test")],
            logger: logger);

        Assert.Empty(result.Folders);
        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Debug
                && item.Message.Contains("invalid BIOS discovery path", StringComparison.Ordinal)
                && item.Exception is not null);
    }

    [Fact]
    public void NvramStore_InvalidImage_UsesTheInjectedLoggerWithoutBugReport()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "nvram.ram");
            File.WriteAllBytes(path, [1, 2, 3]);
            var logger = new CapturingLogger();
            using var store = new NvramStore(path, logger: logger);

            NvramImage image = store.LoadOrCreate();

            Assert.Equal(EmulatorConstants.NvramSize, image.Data.Length);
            Assert.True(logger.WithoutBugReportRequested);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Warning
                    && item.Message.Contains("is invalid; starting a fresh volume", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscHealthCacheStore_LoadCorruptFile_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "library-health.json");
            File.WriteAllText(path, "{ not json");
            var logger = new CapturingLogger();

            DiscHealthCache cache = DiscHealthCacheStore.Load(path, logger);

            Assert.Empty(cache.Entries);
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
    public void ScreenshotMetadata_LoadCorruptFile_UsesTheInjectedLogger()
    {
        string directory = CreateTempDirectory();
        try
        {
            string screenshotPath = Path.Combine(directory, "shot.png");
            File.WriteAllText(ScreenshotMetadata.GetSidecarPath(screenshotPath), "{ not json");
            var logger = new CapturingLogger();

            ScreenshotMetadata? metadata = ScreenshotMetadata.Load(screenshotPath, logger);

            Assert.Null(metadata);
            Assert.Contains(
                logger.Events,
                item => item.Level == AppLogLevel.Debug
                    && item.Message.Contains("could not be read", StringComparison.Ordinal)
                    && item.Exception is not null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ContinueShelf_InvalidSaveDirectory_UsesTheInjectedLogger()
    {
        var logger = new CapturingLogger();

        IReadOnlyList<ContinueEntry> entries = ContinueShelf.Build([], "\0", logger: logger);

        Assert.Empty(entries);
        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Debug
                && item.Message.Contains("could not inspect", StringComparison.Ordinal)
                && item.Exception is not null);
    }

    [Fact]
    public void GameDetailsInfo_InvalidImagePath_UsesTheInjectedLogger()
    {
        var logger = new CapturingLogger();
        var entry = new GameLibraryEntry(
            "\0",
            "ISO",
            3,
            "F3AF1B13",
            "Game",
            true,
            string.Empty);

        GameDetailsInfo details = GameDetailsInfo.Create(
            entry,
            metadata: null,
            saveSlots: [],
            screenshotCount: 0,
            compatibility: null,
            logger: logger);

        Assert.Equal(0, details.FileSize);
        Assert.Contains(
            logger.Events,
            item => item.Level == AppLogLevel.Debug
                && item.Message.Contains("could not read the image size", StringComparison.Ordinal)
                && item.Exception is not null);
    }

    [Fact]
    public void GameTuningRecommendations_StillLoadsWithoutDirectGlobalLogging()
    {
        Assert.NotNull(GameTuningRecommendations.BundledFilePaths());
        Assert.Null(GameTuningRecommendations.ForGameId("00000000"));
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-host-logging-" + Guid.NewGuid().ToString("N"));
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
