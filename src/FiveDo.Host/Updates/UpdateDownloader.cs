using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Platform;

namespace FiveDo.Host.Updates;

/// <summary>Progress reported while an update package is downloaded and verified.</summary>
/// <param name="BytesReceived">Bytes downloaded so far.</param>
/// <param name="TotalBytes">Expected size, when the server supplied one.</param>
/// <param name="Stage">Current operation.</param>
public sealed record UpdateDownloadProgress(long BytesReceived, long? TotalBytes, string Stage)
{
    /// <summary>Gets the completion fraction from zero to one, or <see langword="null"/> when unknown.</summary>
    public double? Fraction => TotalBytes is > 0
        ? Math.Clamp(BytesReceived / (double)TotalBytes.Value, 0, 1)
        : null;
}

/// <summary>Options for one update download.</summary>
public sealed record UpdateDownloadOptions
{
    /// <summary>Gets the directory that receives the verified package.</summary>
    public string Directory { get; init; } = UpdateDownloader.DefaultDirectory;

    /// <summary>Gets the overall download timeout.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Gets the largest accepted package size.</summary>
    public long MaxBytes { get; init; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Gets a value indicating whether loopback HTTP is accepted, for tests only.</summary>
    public bool AllowLoopbackHttp { get; init; }

    /// <summary>Gets an optional logger; defaults to the process host logger.</summary>
    public IAppLogger? Logger { get; init; }
}

/// <summary>A downloaded and checksum-verified update package.</summary>
/// <param name="Version">Release version.</param>
/// <param name="AssetName">Release asset file name.</param>
/// <param name="PackagePath">Verified local path.</param>
/// <param name="Sha256">Verified lowercase SHA-256.</param>
/// <param name="ReleasePageUrl">GitHub release page.</param>
public sealed record UpdatePackage(
    string Version,
    string AssetName,
    string PackagePath,
    string Sha256,
    string ReleasePageUrl);

/// <summary>
/// Downloads the platform bundle and verifies it against the release
/// <c>SHA256SUMS.txt</c> before any file is staged for installation.
/// </summary>
/// <remarks>
/// The manifest and the package are fetched over HTTPS. HTTP is accepted only for
/// loopback test servers. A downloaded package is reused when its SHA-256 still matches,
/// so retrying a failed install does not download the bundle again.
/// </remarks>
public static class UpdateDownloader
{
    private const int ChecksumLimitBytes = 1024 * 1024;
    private const int BufferSize = 81_920;
    private const long ProgressIntervalBytes = 256 * 1024;

    private static readonly HttpClient Http = CreateHttpClient();

    /// <summary>Gets the private per-user update download directory.</summary>
    public static string DefaultDirectory =>
        Path.Combine(PortablePaths.DataDirectory, "updates");

    /// <summary>Downloads and verifies the package for a release.</summary>
    /// <param name="info">Release information with an asset and checksum manifest.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The verified package.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the release has no auto-update asset.</exception>
    /// <exception cref="InvalidDataException">Thrown when the manifest or package is invalid.</exception>
    /// <exception cref="HttpRequestException">Thrown when a download fails.</exception>
    public static Task<UpdatePackage> DownloadAsync(
        UpdateInfo info,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return DownloadAsync(info, new UpdateDownloadOptions(), Http, progress, cancellationToken);
    }

    /// <summary>Downloads and verifies the package using an injected logger.</summary>
    /// <param name="info">Release information with an asset and checksum manifest.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="logger">Logger for download diagnostics.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The verified package.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> or <paramref name="logger"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the release has no auto-update asset.</exception>
    /// <exception cref="InvalidDataException">Thrown when the manifest or package is invalid.</exception>
    /// <exception cref="HttpRequestException">Thrown when a download fails.</exception>
    public static Task<UpdatePackage> DownloadAsync(
        UpdateInfo info,
        IProgress<UpdateDownloadProgress>? progress,
        IAppLogger? logger,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(logger);
        return DownloadAsync(
            info,
            new UpdateDownloadOptions { Logger = logger },
            Http,
            progress,
            cancellationToken);
    }

    /// <summary>Downloads and verifies a package using explicit options. Intended for tests.</summary>
    /// <param name="info">Release information.</param>
    /// <param name="options">Download options.</param>
    /// <param name="httpClient">HTTP client used for the manifest and package.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The verified package.</returns>
    internal static async Task<UpdatePackage> DownloadAsync(
        UpdateInfo info,
        UpdateDownloadOptions options,
        HttpClient httpClient,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClient);
        IAppLogger log = options.Logger ?? SerilogAppLogger.Create(LogCategory.Host);
        if (!info.UpdateAvailable)
        {
            throw new InvalidOperationException("There is no newer release to download.");
        }

        if (string.IsNullOrWhiteSpace(info.AssetName)
            || string.IsNullOrWhiteSpace(info.DownloadUrl)
            || string.IsNullOrWhiteSpace(info.ChecksumsUrl))
        {
            throw new InvalidOperationException(
                "The release does not publish a bundle and SHA256SUMS.txt for this platform.");
        }

        var assetName = info.AssetName;
        if (!IsPlainFileName(assetName))
        {
            throw new InvalidDataException($"The release asset name '{assetName}' is not a plain file name.");
        }

        if (!IsAllowedUrl(info.DownloadUrl, options.AllowLoopbackHttp)
            || !IsAllowedUrl(info.ChecksumsUrl, options.AllowLoopbackHttp))
        {
            throw new InvalidOperationException("Update downloads must use HTTPS.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        CancellationToken token = timeout.Token;

        progress?.Report(new UpdateDownloadProgress(0, null, "Reading checksums"));
        var checksumText = await DownloadStringAsync(
            info.ChecksumsUrl!,
            ChecksumLimitBytes,
            httpClient,
            token).ConfigureAwait(false);
        UpdateChecksums checksums = UpdateChecksums.Parse(checksumText);
        var expected = checksums.GetSha256(assetName)
            ?? throw new InvalidDataException(
                $"The release checksum manifest has no entry for '{assetName}'.");

        EnsurePrivateDirectory(options.Directory);
        var targetPath = Path.Combine(options.Directory, assetName);
        if (File.Exists(targetPath)
            && await Sha256MatchesAsync(targetPath, expected, log, token).ConfigureAwait(false))
        {
            var cachedLength = new FileInfo(targetPath).Length;
            progress?.Report(new UpdateDownloadProgress(
                cachedLength,
                cachedLength,
                "Already downloaded"));
            return new UpdatePackage(
                info.LatestVersion,
                assetName,
                targetPath,
                expected,
                info.ReleasePageUrl);
        }

        var partPath = targetPath + ".part";
        try
        {
            await DownloadPackageAsync(
                info.DownloadUrl,
                partPath,
                expected,
                options.MaxBytes,
                httpClient,
                progress,
                token).ConfigureAwait(false);
            File.Move(partPath, targetPath, overwrite: true);
        }
        catch
        {
            TryDelete(partPath, log);
            throw;
        }

        var length = new FileInfo(targetPath).Length;
        progress?.Report(new UpdateDownloadProgress(length, length, "Ready"));
        return new UpdatePackage(
            info.LatestVersion,
            assetName,
            targetPath,
            expected,
            info.ReleasePageUrl);
    }

    private static void EnsurePrivateDirectory(string directory)
    {
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (new DirectoryInfo(fullPath).LinkTarget is not null)
        {
            throw new InvalidOperationException(
                "The update download directory must not be a symbolic link or reparse point.");
        }

        Directory.CreateDirectory(fullPath);
        var info = new DirectoryInfo(fullPath);
        if (info.LinkTarget is not null
            || (info.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
        {
            throw new InvalidOperationException(
                "The update download directory must not be a symbolic link or reparse point.");
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                fullPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Gets a value indicating whether a URL may be used for an update download.</summary>
    /// <param name="value">Candidate URL.</param>
    /// <param name="allowLoopbackHttp">Whether loopback HTTP is accepted for tests.</param>
    /// <returns><see langword="true"/> when the URL is allowed.</returns>
    internal static bool IsAllowedUrl(string? value, bool allowLoopbackHttp = false)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
        {
            return true;
        }

        return allowLoopbackHttp
            && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
            && uri.IsLoopback;
    }

    /// <summary>Gets a value indicating whether a value is a simple file name.</summary>
    /// <param name="value">Candidate file name.</param>
    /// <returns><see langword="true"/> when the value has no directory component.</returns>
    internal static bool IsPlainFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, ".", StringComparison.Ordinal)
            || string.Equals(value, "..", StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(Path.GetFileName(value), value, StringComparison.Ordinal)
            && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    private static async Task DownloadPackageAsync(
        string url,
        string partPath,
        string expected,
        long maxBytes,
        HttpClient httpClient,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;
        if (total > maxBytes)
        {
            throw new InvalidDataException(
                $"The update package is larger than the {maxBytes.ToString(CultureInfo.InvariantCulture)}-byte limit.");
        }

        using Stream source = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        string actual;
        using (var destination = new FileStream(
                         partPath,
                         FileMode.Create,
                         FileAccess.Write,
                         FileShare.None,
                         BufferSize,
                         FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[BufferSize];
            long received = 0;
            long lastReport = 0;
            var clock = Stopwatch.StartNew();
            while (true)
            {
                int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                received += read;
                if (received > maxBytes)
                {
                    throw new InvalidDataException(
                        $"The update package is larger than the {maxBytes.ToString(CultureInfo.InvariantCulture)}-byte limit.");
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                hasher.AppendData(buffer, 0, read);
                if (progress is not null
                    && (received - lastReport >= ProgressIntervalBytes || clock.ElapsedMilliseconds >= 100))
                {
                    progress.Report(new UpdateDownloadProgress(received, total, "Downloading"));
                    lastReport = received;
                    clock.Restart();
                }
            }

            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            actual = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
        }

        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"The downloaded update package failed SHA-256 verification (expected {expected}, got {actual}).");
        }
    }

    private static async Task<string> DownloadStringAsync(
        string url,
        int maxBytes,
        HttpClient httpClient,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            throw new InvalidDataException("The checksum manifest is unexpectedly large.");
        }

        using Stream stream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (memory.Length + read > maxBytes)
            {
                throw new InvalidDataException("The checksum manifest is unexpectedly large.");
            }

            memory.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(memory.ToArray());
    }

    private static async Task<bool> Sha256MatchesAsync(
        string path,
        string expected,
        IAppLogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return string.Equals(
                Convert.ToHexString(hash).ToLowerInvariant(),
                expected,
                StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug("The cached update package could not be verified.", exception);
            return false;
        }
    }

    private static void TryDelete(string path, IAppLogger logger)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug("The partial update package could not be removed.", exception);
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"5DO-Updater/{FiveDoVersion.Version}");
        return client;
    }
}
