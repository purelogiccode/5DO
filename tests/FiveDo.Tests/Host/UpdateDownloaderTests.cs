using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class UpdateDownloaderTests
{
    private const string AssetName = "5do-1.2.0-win-x64.zip";
    private const string AssetUrl = "https://example.test/5do-1.2.0-win-x64.zip";
    private const string ChecksumsUrl = "https://example.test/SHA256SUMS.txt";
    private static readonly byte[] PackageBytes = Encoding.UTF8.GetBytes("verified update package");
    private static readonly string PackageHash =
        Convert.ToHexString(SHA256.HashData(PackageBytes)).ToLowerInvariant();

    [Fact]
    public async Task DownloadAsync_DownloadsAndVerifiesThePackage()
    {
        using var directory = new TempDirectory();
        using var handler = new UpdateHandler()
            .Add(ChecksumsUrl, $"{PackageHash}  {AssetName}\n")
            .Add(AssetUrl, PackageBytes);
        var progress = new InlineProgress<UpdateDownloadProgress>();

        UpdatePackage package = await UpdateDownloader.DownloadAsync(
            CreateInfo(),
            new UpdateDownloadOptions { Directory = directory.Path, Timeout = TimeSpan.FromSeconds(10) },
            new HttpClient(handler),
            progress,
            CancellationToken.None);

        Assert.Equal(AssetName, package.AssetName);
        Assert.Equal(PackageHash, package.Sha256);
        Assert.True(File.Exists(package.PackagePath));
        Assert.Equal(PackageBytes, await File.ReadAllBytesAsync(package.PackagePath));
        Assert.NotNull(progress.Value);
        Assert.Equal("Ready", progress.Value.Stage);
        Assert.False(File.Exists(package.PackagePath + ".part"));
    }

    [Fact]
    public async Task DownloadAsync_RejectsAChecksumMismatch()
    {
        using var directory = new TempDirectory();
        using var handler = new UpdateHandler()
            .Add(ChecksumsUrl, $"{new string('0', 64)}  {AssetName}\n")
            .Add(AssetUrl, PackageBytes);

        await Assert.ThrowsAsync<InvalidDataException>(() => UpdateDownloader.DownloadAsync(
            CreateInfo(),
            new UpdateDownloadOptions { Directory = directory.Path, Timeout = TimeSpan.FromSeconds(10) },
            new HttpClient(handler),
            progress: null,
            CancellationToken.None));

        Assert.False(File.Exists(Path.Combine(directory.Path, AssetName)));
        Assert.False(File.Exists(Path.Combine(directory.Path, AssetName + ".part")));
    }

    [Fact]
    public async Task DownloadAsync_RejectsAManifestWithoutTheAsset()
    {
        using var directory = new TempDirectory();
        using var handler = new UpdateHandler()
            .Add(ChecksumsUrl, $"{PackageHash}  other.zip\n")
            .Add(AssetUrl, PackageBytes);

        await Assert.ThrowsAsync<InvalidDataException>(() => UpdateDownloader.DownloadAsync(
            CreateInfo(),
            new UpdateDownloadOptions { Directory = directory.Path, Timeout = TimeSpan.FromSeconds(10) },
            new HttpClient(handler),
            progress: null,
            CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_RejectsPlainHttpOutsideLoopback()
    {
        using var directory = new TempDirectory();
        using var handler = new UpdateHandler();

        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateDownloader.DownloadAsync(
            CreateInfo(downloadUrl: "http://example.test/update.zip"),
            new UpdateDownloadOptions { Directory = directory.Path },
            new HttpClient(handler),
            progress: null,
            CancellationToken.None));
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task DownloadAsync_ReusesAMatchingCachedPackage()
    {
        using var directory = new TempDirectory();
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, AssetName), PackageBytes);
        using var handler = new UpdateHandler()
            .Add(ChecksumsUrl, $"{PackageHash}  {AssetName}\n");

        UpdatePackage package = await UpdateDownloader.DownloadAsync(
            CreateInfo(),
            new UpdateDownloadOptions { Directory = directory.Path, Timeout = TimeSpan.FromSeconds(10) },
            new HttpClient(handler),
            progress: null,
            CancellationToken.None);

        Assert.True(File.Exists(package.PackagePath));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task DownloadAsync_AcceptsLoopbackHttpForTests()
    {
        using var directory = new TempDirectory();
        const string httpAsset = "http://127.0.0.1:5000/update.zip";
        const string httpChecksums = "http://127.0.0.1:5000/SHA256SUMS.txt";
        using var handler = new UpdateHandler()
            .Add(httpChecksums, $"{PackageHash}  {AssetName}\n")
            .Add(httpAsset, PackageBytes);

        UpdatePackage package = await UpdateDownloader.DownloadAsync(
            CreateInfo(httpAsset, httpChecksums),
            new UpdateDownloadOptions
            {
                Directory = directory.Path,
                Timeout = TimeSpan.FromSeconds(10),
                AllowLoopbackHttp = true,
            },
            new HttpClient(handler),
            progress: null,
            CancellationToken.None);

        Assert.True(File.Exists(package.PackagePath));
        Assert.Equal(PackageHash, package.Sha256);
    }

    private static UpdateInfo CreateInfo(
        string? downloadUrl = null,
        string? checksumsUrl = null)
    {
        return new UpdateInfo(
            UpdateAvailable: true,
            CurrentVersion: "1.1.0",
            LatestVersion: "1.2.0",
            ReleaseName: "5DO 1.2.0",
            ReleasePageUrl: "https://example.test/releases/tag/v1.2.0",
            DownloadUrl: downloadUrl ?? AssetUrl,
            PublishedAtUtc: DateTimeOffset.UnixEpoch,
            AssetName: AssetName,
            ChecksumsUrl: checksumsUrl ?? ChecksumsUrl);
    }

    private sealed class UpdateHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _responses = new(StringComparer.Ordinal);

        internal int Requests { get; private set; }

        internal UpdateHandler Add(string url, string text)
        {
            _responses[url] = Encoding.UTF8.GetBytes(text);
            return this;
        }

        internal UpdateHandler Add(string url, byte[] bytes)
        {
            _responses[url] = bytes;
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;
            if (request.RequestUri is null
                || !_responses.TryGetValue(request.RequestUri.AbsoluteUri, out byte[]? bytes))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes),
            };
            response.Content.Headers.ContentLength = bytes.Length;
            return Task.FromResult(response);
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        internal T? Value { get; private set; }

        public void Report(T value)
        {
            Value = value;
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-update-download-tests-" + Guid.NewGuid().ToString("N"));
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
