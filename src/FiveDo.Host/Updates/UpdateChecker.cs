using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Platform;

namespace FiveDo.Host.Updates;

/// <summary>
/// Checks the GitHub releases feed for a newer 5DO build.
/// </summary>
/// <remarks>
/// <para>
/// The check is best-effort and never throws. Successful responses are cached under the
/// 5DO data directory so a launch does not query GitHub more than once every few hours.
/// Set <c>FIVEDO_UPDATE_CHECK=0</c> (or pass <c>--no-update-check</c>) to opt out. CI
/// environments skip the check automatically.
/// </para>
/// <para>
/// Only the public release feed is requested. The request contains no user, machine,
/// game, or settings data; GitHub receives the usual HTTP metadata (IP address, client
/// user agent, and the requested URL).
/// </para>
/// </remarks>
public static class UpdateChecker
{
    /// <summary>Current cache format written by this build.</summary>
    internal const int CurrentCacheVersion = 2;

    /// <summary>GitHub repository that publishes 5DO releases.</summary>
    public const string Repository = "purelogiccode/5DO";

    /// <summary>Human-readable releases page.</summary>
    public const string ReleasesUrl = "https://github.com/purelogiccode/5DO/releases";

    /// <summary>Latest stable release page.</summary>
    public const string LatestReleaseUrl = "https://github.com/purelogiccode/5DO/releases/latest";

    /// <summary>GitHub REST endpoint for the latest stable release.</summary>
    public const string ReleaseApiUrl = "https://api.github.com/repos/purelogiccode/5DO/releases/latest";

    /// <summary>Default time between successful checks.</summary>
    public static readonly TimeSpan DefaultCacheDuration = TimeSpan.FromHours(6);

    /// <summary>Default network timeout for a check.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private static readonly HttpClient Http = CreateHttpClient();

    /// <summary>Gets a value indicating whether automatic update checks are enabled.</summary>
    public static bool IsEnabled
    {
        get
        {
            if (string.Equals(
                    Environment.GetEnvironmentVariable("FIVEDO_UPDATE_CHECK"),
                    "0",
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return !IsTruthy("CI") && !IsTruthy("GITHUB_ACTIONS") && !IsTruthy("TF_BUILD");
        }
    }

    /// <summary>Gets the default cache path under the active data directory.</summary>
    public static string DefaultCachePath =>
        Path.Combine(PortablePaths.DataDirectory, "update-check.json");

    /// <summary>Checks GitHub for the latest release.</summary>
    /// <param name="force">Ignore a fresh cache and query GitHub again.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The check result; failures are reported through <see cref="UpdateCheckResult.Error"/>.</returns>
    public static Task<UpdateCheckResult> CheckAsync(
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        return CheckAsync(
            new UpdateCheckOptions { Force = force },
            Http,
            FiveDoVersion.Version,
            DateTimeOffset.UtcNow,
            cancellationToken);
    }

    /// <summary>Checks GitHub using explicit options. Intended for tests.</summary>
    /// <param name="options">Check options.</param>
    /// <param name="httpClient">HTTP client used to request the release feed.</param>
    /// <param name="currentVersion">Running version.</param>
    /// <param name="now">Current timestamp used for cache freshness.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The check result.</returns>
    internal static async Task<UpdateCheckResult> CheckAsync(
        UpdateCheckOptions options,
        HttpClient httpClient,
        string currentVersion,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(currentVersion);
        IAppLogger logger = options.Logger ?? SerilogAppLogger.Create(LogCategory.Host);

        UpdateCacheEntry? cached = TryReadCache(options.CachePath, logger);
        if (!options.Force
            && cached is { CacheVersion: >= CurrentCacheVersion }
            && IsFresh(cached, now, options.CacheDuration))
        {
            return new UpdateCheckResult(CreateInfo(cached, currentVersion), null, FromCache: true);
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.Timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, ReleaseApiUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            using HttpResponseMessage response = await httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                logger.Debug(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Update check returned HTTP {(int)response.StatusCode}; using the cached result when available."));
                return Fallback(cached, currentVersion, $"GitHub returned HTTP {(int)response.StatusCode}.");
            }

            var json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            UpdateCacheEntry entry = ParseRelease(
                json,
                now,
                options.PlatformAssetToken ?? PlatformAssetToken,
                options.AssetExtension ?? PreferredAssetExtension);
            TryWriteCache(options.CachePath, entry, logger);
            return new UpdateCheckResult(CreateInfo(entry, currentVersion), null, FromCache: false);
        }
        catch (Exception exception) when (exception is HttpRequestException
            or TaskCanceledException
            or JsonException
            or InvalidOperationException
            or NotSupportedException
            or FormatException)
        {
            logger.Debug("Update check failed.", exception);
            return Fallback(cached, currentVersion, exception.Message);
        }
        catch (IOException exception)
        {
            logger.Debug("Update check cache read/write failed.", exception);
            return Fallback(cached, currentVersion, exception.Message);
        }
    }

    private static UpdateCheckResult Fallback(
        UpdateCacheEntry? cached,
        string currentVersion,
        string error)
    {
        return cached is null
            ? new UpdateCheckResult(null, error, FromCache: false)
            : new UpdateCheckResult(CreateInfo(cached, currentVersion), null, FromCache: true);
    }

    private static UpdateInfo CreateInfo(UpdateCacheEntry entry, string currentVersion)
    {
        var updateAvailable = ReleaseVersion.TryParse(entry.LatestVersion, out var latest)
                              && ReleaseVersion.TryParse(currentVersion, out var current)
                              && latest > current;
        return new UpdateInfo(
            updateAvailable,
            currentVersion,
            entry.LatestVersion,
            entry.ReleaseName,
            entry.ReleasePageUrl,
            entry.DownloadUrl,
            entry.PublishedAtUtc,
            entry.AssetName,
            entry.ChecksumsUrl);
    }

    private static bool IsFresh(UpdateCacheEntry? entry, DateTimeOffset now, TimeSpan duration)
    {
        if (entry is null)
        {
            return false;
        }

        var age = now - entry.CheckedAtUtc;
        return age >= TimeSpan.Zero && age <= duration;
    }

    private static UpdateCacheEntry ParseRelease(
        string json,
        DateTimeOffset now,
        string? assetToken,
        string assetExtension)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        var tag = GetString(root, "tag_name");
        if (!ReleaseVersion.TryParse(tag, out ReleaseVersion latest))
        {
            throw new FormatException($"The release tag '{tag}' is not a recognized version.");
        }

        var releaseName = GetString(root, "name");
        if (string.IsNullOrWhiteSpace(releaseName))
        {
            releaseName = $"5DO {latest}";
        }

        var releasePage = GetString(root, "html_url");
        if (!IsHttpUrl(releasePage))
        {
            releasePage = LatestReleaseUrl;
        }

        var (assetName, downloadUrl, checksumsUrl) = SelectAssets(root, assetToken, assetExtension);
        DateTimeOffset? publishedAt = null;
        if (DateTimeOffset.TryParse(
                GetString(root, "published_at"),
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal,
                out var published))
        {
            publishedAt = published.ToUniversalTime();
        }

        return new UpdateCacheEntry
        {
            CacheVersion = CurrentCacheVersion,
            CheckedAtUtc = now,
            LatestVersion = latest.ToString(),
            ReleaseName = releaseName,
            ReleasePageUrl = releasePage,
            DownloadUrl = string.IsNullOrWhiteSpace(downloadUrl) ? releasePage : downloadUrl,
            PublishedAtUtc = publishedAt,
            AssetName = assetName,
            ChecksumsUrl = checksumsUrl,
        };
    }

    /// <summary>Selects the release bundle and checksum manifest for a platform token.</summary>
    /// <param name="root">GitHub release JSON.</param>
    /// <param name="token">Platform asset token, such as <c>win-x64</c>.</param>
    /// <param name="extension">Preferred package extension, such as <c>.zip</c>.</param>
    /// <returns>The selected asset name, URL, and checksum manifest URL.</returns>
    internal static (string? Name, string? Url, string? ChecksumsUrl) SelectAssets(
        JsonElement root,
        string? token,
        string extension)
    {
        if (token is null || !root.TryGetProperty("assets", out JsonElement assets)
            || assets.ValueKind != JsonValueKind.Array)
        {
            return (null, null, null);
        }

        string? assetName = null;
        string? assetUrl = null;
        string? exactChecksumsUrl = null;
        string? fallbackChecksumsUrl = null;
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            var name = GetString(asset, "name");
            var url = GetString(asset, "browser_download_url");
            if (string.IsNullOrWhiteSpace(name) || !IsHttpUrl(url))
            {
                continue;
            }

            if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                exactChecksumsUrl = url;
                continue;
            }

            if (fallbackChecksumsUrl is null
                && name.Contains("SHA256SUMS", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                fallbackChecksumsUrl = url;
                continue;
            }

            if (assetName is null
                && name.Contains(token, StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                assetName = name;
                assetUrl = url;
            }
        }

        return (assetName, assetUrl, exactChecksumsUrl ?? fallbackChecksumsUrl);
    }

    /// <summary>Gets the preferred archive extension for the running platform.</summary>
    internal static string PreferredAssetExtension => GetPreferredAssetExtension(
        OperatingSystem.IsWindows(),
        OperatingSystem.IsLinux(),
        OperatingSystem.IsMacOS(),
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("APPIMAGE")));

    /// <summary>Selects the archive extension for a platform.</summary>
    /// <param name="isWindows">Whether the platform is Windows.</param>
    /// <param name="isLinux">Whether the platform is Linux.</param>
    /// <param name="isMacOs">Whether the platform is macOS.</param>
    /// <param name="isAppImage">Whether a Linux build is running from an AppImage.</param>
    /// <returns>The preferred extension, or an empty string when unsupported.</returns>
    internal static string GetPreferredAssetExtension(
        bool isWindows,
        bool isLinux,
        bool isMacOs,
        bool isAppImage)
    {
        if (isWindows)
        {
            return ".zip";
        }

        if (isLinux)
        {
            return isAppImage ? ".AppImage" : ".tar.gz";
        }

        return isMacOs ? ".dmg" : string.Empty;
    }

    internal static string? PlatformAssetToken => GetPlatformAssetToken(
        OperatingSystem.IsWindows(),
        OperatingSystem.IsLinux(),
        OperatingSystem.IsMacOS(),
        RuntimeInformation.ProcessArchitecture,
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("APPIMAGE")));

    internal static string? GetPlatformAssetToken(
        bool isWindows,
        bool isLinux,
        bool isMacOs,
        Architecture architecture,
        bool isAppImage = false)
    {
        if (isLinux && isAppImage)
        {
            var appImageToken = architecture switch
            {
                Architecture.X64 => "x86_64",
                Architecture.Arm64 => "aarch64",
                _ => null,
            };
            return appImageToken is null ? null : "linux-" + appImageToken;
        }

        var architectureToken = architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => null,
        };
        if (architectureToken is null)
        {
            return null;
        }

        if (isWindows)
        {
            return "win-" + architectureToken;
        }

        if (isLinux)
        {
            return "linux-" + architectureToken;
        }

        return isMacOs ? "osx-" + architectureToken : null;
    }

    private static string GetString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value)
               && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static bool IsHttpUrl(string? value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
               && (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
                   || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal));
    }

    private static UpdateCacheEntry? TryReadCache(string? path, IAppLogger logger)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var json = File.ReadAllText(path);
            UpdateCacheEntry? entry = JsonSerializer.Deserialize(
                json,
                UpdateCacheJsonContext.Default.UpdateCacheEntry);
            return string.IsNullOrWhiteSpace(entry?.LatestVersion) ? null : entry;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or JsonException
            or NotSupportedException)
        {
            logger.Debug("Update check cache could not be read.", exception);
            return null;
        }
    }

    private static void TryWriteCache(string? path, UpdateCacheEntry entry, IAppLogger logger)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var json = JsonSerializer.Serialize(entry, UpdateCacheJsonContext.Default.UpdateCacheEntry);
            if (!AtomicFile.WriteAllText(path, json, "update check cache"))
            {
                logger.Debug(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Update check cache {path} could not be written."));
            }
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Update check cache {path} could not be serialized."),
                exception);
        }
    }

    private static bool IsTruthy(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return value is not null
               && !string.Equals(value, "0", StringComparison.Ordinal)
               && !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("5DO-UpdateChecker/1.0");
        return client;
    }
}

/// <summary>Options for one update check.</summary>
public sealed record UpdateCheckOptions
{
    /// <summary>Gets a value indicating whether a fresh cache is ignored.</summary>
    public bool Force { get; init; }

    /// <summary>Gets the cache file path, or <see langword="null"/> to disable caching.</summary>
    public string? CachePath { get; init; } = UpdateChecker.DefaultCachePath;

    /// <summary>Gets the time that a successful result remains fresh.</summary>
    public TimeSpan CacheDuration { get; init; } = UpdateChecker.DefaultCacheDuration;

    /// <summary>Gets the network timeout.</summary>
    public TimeSpan Timeout { get; init; } = UpdateChecker.DefaultTimeout;

    /// <summary>Gets the platform asset token override, or <see langword="null"/> for the running platform.</summary>
    internal string? PlatformAssetToken { get; init; }

    /// <summary>Gets the package extension override, or <see langword="null"/> for the running platform.</summary>
    internal string? AssetExtension { get; init; }

    /// <summary>Gets the logger used for update diagnostics, or <see langword="null"/> for the process default.</summary>
    public IAppLogger? Logger { get; init; }
}

/// <summary>Cached GitHub release data.</summary>
public sealed record UpdateCacheEntry
{
    /// <summary>Gets or sets the cache format version.</summary>
    public int CacheVersion { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the successful check.</summary>
    public DateTimeOffset CheckedAtUtc { get; set; }

    /// <summary>Gets or sets the latest version, without the leading <c>v</c>.</summary>
    public string LatestVersion { get; set; } = string.Empty;

    /// <summary>Gets or sets the release title.</summary>
    public string ReleaseName { get; set; } = string.Empty;

    /// <summary>Gets or sets the release page URL.</summary>
    public string ReleasePageUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the preferred download URL.</summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the publication timestamp.</summary>
    public DateTimeOffset? PublishedAtUtc { get; set; }

    /// <summary>Gets or sets the selected asset name.</summary>
    public string? AssetName { get; set; }

    /// <summary>Gets or sets the release <c>SHA256SUMS.txt</c> URL.</summary>
    public string? ChecksumsUrl { get; set; }
}
