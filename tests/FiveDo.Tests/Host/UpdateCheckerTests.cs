using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class UpdateCheckerTests
{
    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v1.2", "1.2.0")]
    [InlineData("v1.2.3-beta.2", "1.2.3-beta.2")]
    [InlineData("v1.2.3+build.7", "1.2.3")]
    public void ReleaseVersion_ParsesTags(string text, string expected)
    {
        Assert.True(ReleaseVersion.TryParse(text, out ReleaseVersion version));
        Assert.Equal(expected, version.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("v")]
    [InlineData("v1")]
    [InlineData("v1.x.0")]
    [InlineData("v1.2.3-")]
    public void ReleaseVersion_RejectsInvalidText(string text)
    {
        Assert.False(ReleaseVersion.TryParse(text, out _));
    }

    [Fact]
    public void ReleaseVersion_OrdersStableAndPrereleaseVersions()
    {
        Assert.True(ReleaseVersion.TryParse("1.2.0", out var stable));
        Assert.True(ReleaseVersion.TryParse("1.2.0-beta.2", out var beta));
        Assert.True(ReleaseVersion.TryParse("1.2.0-beta.10", out var beta10));
        Assert.True(ReleaseVersion.TryParse("1.10.0", out var newerMinor));

        Assert.True(stable > beta);
        Assert.True(beta10 > beta);
        Assert.True(newerMinor > stable);
        Assert.Equal(0, stable.CompareTo(ReleaseVersion.TryParse("v1.2.0", out var parsed) ? parsed : default));
    }

    [Theory]
    [InlineData(true, false, false, Architecture.X64, "win-x64")]
    [InlineData(true, false, false, Architecture.Arm64, "win-arm64")]
    [InlineData(false, true, false, Architecture.X64, "linux-x64")]
    [InlineData(false, true, false, Architecture.Arm64, "linux-arm64")]
    [InlineData(false, false, true, Architecture.X64, "osx-x64")]
    [InlineData(false, false, true, Architecture.Arm64, "osx-arm64")]
    [InlineData(false, false, false, Architecture.X64, null)]
    [InlineData(true, false, false, Architecture.X86, null)]
    public void PlatformAssetToken_SelectsTheBundleForTheRunningPlatform(
        bool isWindows,
        bool isLinux,
        bool isMacOs,
        Architecture architecture,
        string? expected)
    {
        Assert.Equal(
            expected,
            UpdateChecker.GetPlatformAssetToken(isWindows, isLinux, isMacOs, architecture));
    }

    [Theory]
    [InlineData(Architecture.X64, "linux-x86_64")]
    [InlineData(Architecture.Arm64, "linux-aarch64")]
    [InlineData(Architecture.X86, null)]
    public void PlatformAssetToken_UsesAppImageArchitectureNames(
        Architecture architecture,
        string? expected)
    {
        Assert.Equal(
            expected,
            UpdateChecker.GetPlatformAssetToken(
                isWindows: false,
                isLinux: true,
                isMacOs: false,
                architecture,
                isAppImage: true));
    }

    [Fact]
    public void SelectAssets_MatchesTheLinuxAppImageName()
    {
        using JsonDocument document = JsonDocument.Parse(
            """
            {
              "assets": [
                { "name": "5do-1.2.0-linux-x64.tar.gz", "browser_download_url": "https://example.test/5do-1.2.0-linux-x64.tar.gz" },
                { "name": "5do-1.2.0-linux-x86_64.AppImage", "browser_download_url": "https://example.test/5do-1.2.0-linux-x86_64.AppImage" },
                { "name": "5do-1.2.0-linux-x86_64.AppImage.zsync", "browser_download_url": "https://example.test/5do-1.2.0-linux-x86_64.AppImage.zsync" },
                { "name": "SHA256SUMS-linux.txt", "browser_download_url": "https://example.test/SHA256SUMS-linux.txt" },
                { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.test/SHA256SUMS.txt" }
              ]
            }
            """);

        var selected = UpdateChecker.SelectAssets(
            document.RootElement,
            "linux-x86_64",
            ".AppImage");

        Assert.Equal("5do-1.2.0-linux-x86_64.AppImage", selected.Name);
        Assert.Equal("https://example.test/5do-1.2.0-linux-x86_64.AppImage", selected.Url);
        Assert.Equal("https://example.test/SHA256SUMS.txt", selected.ChecksumsUrl);
    }

    [Fact]
    public void SelectAssets_FallsBackToThePlatformChecksumManifest()
    {
        using JsonDocument document = JsonDocument.Parse(
            """
            {
              "assets": [
                { "name": "5do-1.2.0-linux-arm64.tar.gz", "browser_download_url": "https://example.test/5do-1.2.0-linux-arm64.tar.gz" },
                { "name": "SHA256SUMS-linux.txt", "browser_download_url": "https://example.test/SHA256SUMS-linux.txt" }
              ]
            }
            """);

        var selected = UpdateChecker.SelectAssets(
            document.RootElement,
            "linux-arm64",
            ".tar.gz");

        Assert.Equal("5do-1.2.0-linux-arm64.tar.gz", selected.Name);
        Assert.Equal("https://example.test/SHA256SUMS-linux.txt", selected.ChecksumsUrl);
    }

    [Fact]
    public void SelectAssets_RejectsAWrongExtensionEvenWhenTheTokenMatches()
    {
        using JsonDocument document = JsonDocument.Parse(
            """
            {
              "assets": [
                { "name": "5do-1.2.0-linux-x64.AppImage", "browser_download_url": "https://example.test/5do-1.2.0-linux-x64.AppImage" }
              ]
            }
            """);

        var selected = UpdateChecker.SelectAssets(
            document.RootElement,
            "linux-x64",
            ".tar.gz");

        Assert.Null(selected.Name);
        Assert.Null(selected.Url);
        Assert.Null(selected.ChecksumsUrl);
    }

    [Theory]
    [InlineData(true, false, false, false, ".zip")]
    [InlineData(false, true, false, false, ".tar.gz")]
    [InlineData(false, true, false, true, ".AppImage")]
    [InlineData(false, false, true, false, ".dmg")]
    [InlineData(false, false, false, false, "")]
    public void PreferredAssetExtension_MatchesThePlatform(
        bool isWindows,
        bool isLinux,
        bool isMacOs,
        bool isAppImage,
        string expected)
    {
        Assert.Equal(
            expected,
            UpdateChecker.GetPreferredAssetExtension(isWindows, isLinux, isMacOs, isAppImage));
    }

    [Fact]
    public async Task CheckAsync_PrefersTheCombinedChecksumManifest()
    {
        using var directory = new TempDirectory();
        using var client = new HttpClient(new StaticHandler(
            """
            {
              "tag_name": "v1.2.0",
              "name": "5DO 1.2.0",
              "html_url": "https://example.test/releases/tag/v1.2.0",
              "assets": [
                { "name": "5do-1.2.0-win-x64.zip", "browser_download_url": "https://example.test/5do-1.2.0-win-x64.zip" },
                { "name": "SHA256SUMS-linux.txt", "browser_download_url": "https://example.test/SHA256SUMS-linux.txt" },
                { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.test/SHA256SUMS.txt" }
              ]
            }
            """));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions
            {
                CachePath = Path.Combine(directory.Path, "cache.json"),
                PlatformAssetToken = "win-x64",
                AssetExtension = ".zip",
            },
            client,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.NotNull(result.Info);
        Assert.Equal("https://example.test/SHA256SUMS.txt", result.Info.ChecksumsUrl);
        Assert.True(result.Info.CanAutoUpdate);
    }

    [Theory]
    [InlineData("win-x64", ".zip")]
    [InlineData("linux-arm64", ".tar.gz")]
    [InlineData("osx-arm64", ".dmg")]
    public async Task CheckAsync_ReportsANewerReleaseAndSelectsThePlatformAsset(
        string assetToken,
        string assetExtension)
    {
        using var directory = new TempDirectory();
        var cachePath = Path.Combine(directory.Path, "update-check.json");
        using var client = new HttpClient(new StaticHandler(ReleaseJson(
            "v1.2.0",
            "5DO 1.2.0",
            "https://github.com/purelogiccode/5DO/releases/tag/v1.2.0",
            "win-x64",
            "win-arm64",
            "linux-x64",
            "linux-arm64",
            "osx-arm64")));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions
            {
                CachePath = cachePath,
                CacheDuration = TimeSpan.FromHours(1),
                PlatformAssetToken = assetToken,
                AssetExtension = assetExtension,
            },
            client,
            "1.1.0",
            DateTimeOffset.Parse("2026-11-02T12:00:00Z", CultureInfo.InvariantCulture),
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.False(result.FromCache);
        Assert.NotNull(result.Info);
        Assert.True(result.Info.UpdateAvailable);
        Assert.Equal("1.2.0", result.Info.LatestVersion);
        Assert.Equal("5DO 1.2.0", result.Info.ReleaseName);
        Assert.Equal($"5do-1.2.0-{assetToken}{assetExtension}", result.Info.AssetName);
        Assert.Contains($"5do-1.2.0-{assetToken}{assetExtension}", result.Info.DownloadUrl);
        Assert.NotNull(result.Info.ChecksumsUrl);
        Assert.Contains("SHA256SUMS.txt", result.Info.ChecksumsUrl, StringComparison.Ordinal);
        Assert.True(result.Info.CanAutoUpdate);
        Assert.True(File.Exists(cachePath));
    }

    [Fact]
    public async Task CheckAsync_UsesAFreshCacheWithoutMakingAnotherRequest()
    {
        using var directory = new TempDirectory();
        var cachePath = Path.Combine(directory.Path, "update-check.json");
        var now = DateTimeOffset.Parse("2026-11-02T12:00:00Z", CultureInfo.InvariantCulture);
        using (var client = new HttpClient(new StaticHandler(ReleaseJson(
                   "v1.2.0",
                   "5DO 1.2.0",
                   "https://github.com/purelogiccode/5DO/releases/tag/v1.2.0",
                   "linux-x64"))))
        {
            _ = await UpdateChecker.CheckAsync(
                new UpdateCheckOptions { CachePath = cachePath },
                client,
                "1.1.0",
                now,
                CancellationToken.None);
        }

        using var failingClient = new HttpClient(new FailingHandler());
        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = cachePath },
            failingClient,
            "1.1.0",
            now.AddMinutes(5),
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.True(result.FromCache);
        Assert.NotNull(result.Info);
        Assert.Equal("1.2.0", result.Info.LatestVersion);
    }

    [Fact]
    public async Task CheckAsync_FallsBackToAStaleCacheWhenGitHubIsUnavailable()
    {
        using var directory = new TempDirectory();
        var cachePath = Path.Combine(directory.Path, "update-check.json");
        var now = DateTimeOffset.Parse("2026-11-02T12:00:00Z", CultureInfo.InvariantCulture);
        using (var client = new HttpClient(new StaticHandler(ReleaseJson(
                   "v1.2.0",
                   "5DO 1.2.0",
                   "https://github.com/purelogiccode/5DO/releases/tag/v1.2.0",
                   "win-x64"))))
        {
            _ = await UpdateChecker.CheckAsync(
                new UpdateCheckOptions { CachePath = cachePath },
                client,
                "1.1.0",
                now,
                CancellationToken.None);
        }

        using var failingClient = new HttpClient(new FailingHandler());
        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions
            {
                CachePath = cachePath,
                CacheDuration = TimeSpan.FromDays(1),
            },
            failingClient,
            "1.1.0",
            now.AddDays(2),
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.True(result.FromCache);
        Assert.NotNull(result.Info);
        Assert.True(result.Info.UpdateAvailable);
    }

    [Fact]
    public async Task CheckAsync_ReturnsAnErrorInsteadOfThrowingForMalformedJson()
    {
        using var directory = new TempDirectory();
        using var client = new HttpClient(new StaticHandler("{\"tag_name\":\"not-a-version\"}"));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = Path.Combine(directory.Path, "cache.json") },
            client,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.False(result.Ok);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task CheckAsync_ReportsNoUpdateForTheSameVersion()
    {
        using var directory = new TempDirectory();
        using var client = new HttpClient(new StaticHandler(ReleaseJson(
            "v1.1.0",
            "5DO 1.1.0",
            "https://github.com/purelogiccode/5DO/releases/tag/v1.1.0",
            "win-x64")));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = Path.Combine(directory.Path, "cache.json") },
            client,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.NotNull(result.Info);
        Assert.False(result.Info.UpdateAvailable);
    }

    [Fact]
    public void IsEnabled_IsDisabledByTheTestEnvironment()
    {
        // TestEnvironment sets FIVEDO_UPDATE_CHECK=0 so test launches never query GitHub.
        Assert.False(UpdateChecker.IsEnabled);
    }

    [Fact]
    public async Task CheckAsync_IgnoresACorruptCacheFile()
    {
        using var directory = new TempDirectory();
        var cachePath = Path.Combine(directory.Path, "cache.json");
        File.WriteAllText(cachePath, "not json");
        using var client = new HttpClient(new StaticHandler(ReleaseJson(
            "v1.2.0",
            "5DO 1.2.0",
            "https://github.com/purelogiccode/5DO/releases/tag/v1.2.0",
            "win-x64")));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = cachePath },
            client,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.False(result.FromCache);
        Assert.NotNull(result.Info);
        Assert.True(result.Info.UpdateAvailable);
    }

    [Fact]
    public async Task CheckAsync_FallsBackToTheLatestReleasePageWhenHtmlUrlIsMissing()
    {
        using var directory = new TempDirectory();
        using var client = new HttpClient(new StaticHandler(
            """
            {
              "tag_name": "v1.2.0",
              "name": "5DO 1.2.0"
            }
            """));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = Path.Combine(directory.Path, "cache.json") },
            client,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.NotNull(result.Info);
        Assert.Equal(UpdateChecker.LatestReleaseUrl, result.Info.ReleasePageUrl);
        Assert.Equal(UpdateChecker.LatestReleaseUrl, result.Info.DownloadUrl);
        Assert.Null(result.Info.AssetName);
    }

    [Fact]
    public async Task CheckAsync_UsesTheReleasePageWhenNoPlatformAssetExists()
    {
        using var directory = new TempDirectory();
        using var client = new HttpClient(new StaticHandler(ReleaseJson(
            "v1.2.0",
            "5DO 1.2.0",
            "https://github.com/purelogiccode/5DO/releases/tag/v1.2.0")));

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = Path.Combine(directory.Path, "cache.json") },
            client,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.True(result.Ok);
        Assert.NotNull(result.Info);
        Assert.Equal(
            "https://github.com/purelogiccode/5DO/releases/tag/v1.2.0",
            result.Info.DownloadUrl);
        Assert.Null(result.Info.AssetName);
    }

    [Fact]
    public async Task CheckAsync_UsesTheInjectedLoggerForDiagnostics()
    {
        var logger = new RecordingLogger();
        using var failingClient = new HttpClient(new FailingHandler());

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new UpdateCheckOptions { CachePath = null, Logger = logger },
            failingClient,
            "1.1.0",
            DateTimeOffset.UtcNow,
            CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Contains(logger.Messages, message => message.Contains("Update check failed.", StringComparison.Ordinal));
        Assert.Equal(LogCategory.Host, logger.Category);
    }

    private static string ReleaseJson(string tag, string name, string url, params string[] assetTokens)
    {
        var version = tag.TrimStart('v');
        var assets = assetTokens
            .Select(assetToken =>
            {
                var extension = AssetExtensionForToken(assetToken);
                return $$"""{ "name": "5do-{{version}}-{{assetToken}}{{extension}}", "browser_download_url": "https://github.com/purelogiccode/5DO/releases/download/{{tag}}/5do-{{version}}-{{assetToken}}{{extension}}" }""";
            })
            .Append(
                $$"""{ "name": "SHA256SUMS.txt", "browser_download_url": "https://github.com/purelogiccode/5DO/releases/download/{{tag}}/SHA256SUMS.txt" }""");
        return $$"""
            {
              "tag_name": "{{tag}}",
              "name": "{{name}}",
              "html_url": "{{url}}",
              "published_at": "2026-11-02T10:00:00Z",
              "assets": [
                {{string.Join(", ", assets)}}
              ]
            }
            """;
    }

    private static string AssetExtensionForToken(string token)
    {
        if (token.StartsWith("linux-", StringComparison.Ordinal))
        {
            return ".tar.gz";
        }

        return token.StartsWith("osx-", StringComparison.Ordinal) ? ".dmg" : ".zip";
    }

    private sealed class StaticHandler : HttpMessageHandler
    {
        private readonly string _json;

        internal StaticHandler(string json)
        {
            _json = json;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_json, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class RecordingLogger : IAppLogger
    {
        internal List<string> Messages { get; } = [];

        internal LogCategory Category { get; private set; } = LogCategory.Host;

        public bool IsEnabled(AppLogLevel level) => true;

        public void Write(AppLogLevel level, string message, Exception? exception = null)
        {
            Messages.Add(message);
        }

        public IAppLogger ForCategory(LogCategory category)
        {
            Category = category;
            return this;
        }

        public IAppLogger WithoutBugReport() => this;
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            throw new HttpRequestException("offline");
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-update-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort test cleanup.
            }
        }
    }
}

