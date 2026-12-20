using System;
using System.Diagnostics.CodeAnalysis;
using FiveDo.Core;

namespace FiveDo.Host.Updates;

/// <summary>
/// Describes the newest release reported by the GitHub releases API.
/// </summary>
/// <param name="UpdateAvailable">Whether <paramref name="LatestVersion"/> is newer than the running build.</param>
/// <param name="CurrentVersion">Version of the running build.</param>
/// <param name="LatestVersion">Newest published release tag, without the leading <c>v</c>.</param>
/// <param name="ReleaseName">Human-readable release title.</param>
/// <param name="ReleasePageUrl">GitHub release page.</param>
/// <param name="DownloadUrl">Best matching downloadable asset, or the release page when no asset matches.</param>
/// <param name="PublishedAtUtc">Publication timestamp, when GitHub supplied one.</param>
/// <param name="AssetName">Selected asset file name, when one matched this platform.</param>
/// <param name="ChecksumsUrl">Release <c>SHA256SUMS.txt</c> URL, when published.</param>
[SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "Public update DTO consumed outside this assembly by the CLI and desktop.")]
public sealed record UpdateInfo(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseName,
    string ReleasePageUrl,
    string DownloadUrl,
    DateTimeOffset? PublishedAtUtc,
    string? AssetName,
    string? ChecksumsUrl = null)
{
    /// <summary>Gets a value indicating whether the release can be downloaded and verified automatically.</summary>
    public bool CanAutoUpdate => UpdateAvailable
        && !string.IsNullOrWhiteSpace(AssetName)
        && !string.IsNullOrWhiteSpace(DownloadUrl)
        && !string.IsNullOrWhiteSpace(ChecksumsUrl);

    /// <summary>Gets a one-line notice suitable for a console or log message.</summary>
    public string Summary => UpdateAvailable
        ? $"{FiveDoVersion.ProductName} {LatestVersion} is available (you have {CurrentVersion})."
        : $"{FiveDoVersion.ProductName} {CurrentVersion} is up to date.";
}
