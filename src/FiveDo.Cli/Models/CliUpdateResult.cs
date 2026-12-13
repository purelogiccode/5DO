using System;

namespace FiveDo.Cli;

/// <summary>Result of the <c>update</c> command.</summary>
/// <param name="Ok">Whether the release feed was read successfully.</param>
/// <param name="Error">Failure message, or <see langword="null"/>.</param>
/// <param name="CurrentVersion">Running build version.</param>
/// <param name="LatestVersion">Latest published version, or <see langword="null"/> on failure.</param>
/// <param name="UpdateAvailable">Whether a newer build exists.</param>
/// <param name="ReleaseName">Release title, or <see langword="null"/>.</param>
/// <param name="ReleasePageUrl">GitHub release page, or <see langword="null"/>.</param>
/// <param name="DownloadUrl">Download asset or release page, or <see langword="null"/>.</param>
/// <param name="PublishedAtUtc">Publication timestamp, when supplied by GitHub.</param>
/// <param name="FromCache">Whether the answer came from the local cache.</param>
/// <param name="AssetName">Selected release asset, when one matched.</param>
/// <param name="ChecksumsUrl">Release checksum manifest URL, when published.</param>
/// <param name="CanAutoUpdate">Whether the bundle can be downloaded and verified automatically.</param>
internal sealed record CliUpdateResult(
    bool Ok,
    string? Error,
    string CurrentVersion,
    string? LatestVersion,
    bool UpdateAvailable,
    string? ReleaseName,
    string? ReleasePageUrl,
    string? DownloadUrl,
    DateTimeOffset? PublishedAtUtc,
    bool FromCache,
    string? AssetName = null,
    string? ChecksumsUrl = null,
    bool CanAutoUpdate = false);

/// <summary>Result of downloading or staging an update package.</summary>
/// <param name="Ok">Whether the operation succeeded.</param>
/// <param name="Error">Failure message, or <see langword="null"/>.</param>
/// <param name="Version">Target version.</param>
/// <param name="AssetName">Release asset.</param>
/// <param name="PackagePath">Verified local package, if downloaded.</param>
/// <param name="Sha256">Verified SHA-256, if downloaded.</param>
/// <param name="InstallKind">Automatic install strategy, if staged.</param>
/// <param name="InstallTarget">Path that the helper will replace, if staged.</param>
/// <param name="InstallScheduled">Whether the helper was started.</param>
/// <param name="ReleasePageUrl">Release page for manual installation.</param>
internal sealed record CliUpdatePackageResult(
    bool Ok,
    string? Error,
    string Version,
    string AssetName,
    string? PackagePath,
    string? Sha256,
    string? InstallKind,
    string? InstallTarget,
    bool InstallScheduled,
    string? ReleasePageUrl);
