using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Localization;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Message box shown when the startup update check finds a newer GitHub release.
/// </summary>
public partial class UpdateAvailableWindow : Window
{
    private readonly IAppLogger _logger = SerilogAppLogger.Create(LogCategory.Host);
    private readonly UpdateInfo? _info;
    private CancellationTokenSource? _downloadCts;
    private bool _busy;
    private bool _closed;

    /// <summary>Creates the dialog.</summary>
    public UpdateAvailableWindow()
        : this(null)
    {
    }

    /// <summary>Creates the dialog for one release.</summary>
    /// <param name="info">Release information, or <see langword="null"/> for XAML tooling.</param>
    public UpdateAvailableWindow(UpdateInfo? info)
    {
        InitializeComponent();
        _info = info;
        Closed += (_, _) =>
        {
            _closed = true;
            _downloadCts?.Cancel();
        };
        if (info is not null)
        {
            HeadingText.Text = $"{FiveDoVersion.ProductName} {info.LatestVersion} is available.";
            VersionText.Text = $"You have {info.CurrentVersion}. The newer release is {info.LatestVersion}.";
            ReleaseText.Text = info.ReleaseName;
            UrlText.Text = info.CanAutoUpdate
                ? $"{info.AssetName} ({info.LatestVersion})"
                : info.DownloadUrl;
            if (info.CanAutoUpdate)
            {
                ExplanationText.Text =
                    "5DO will download the platform bundle over HTTPS, verify it against the "
                    + "release SHA256SUMS.txt, then close and restart to install it. Settings, "
                    + "save data, and game files are kept.";
            }
            else
            {
                ExplanationText.Text =
                    "This release does not publish a verifiable bundle for this platform. "
                    + "Open the release page to download it manually.";
                InstallButton.IsEnabled = false;
            }
        }
    }

    /// <summary>Gets a value indicating whether the helper was started and the app should exit.</summary>
    public bool RestartRequested { get; private set; }

    /// <summary>Shows the update dialog for a release.</summary>
    /// <param name="owner">Owner window.</param>
    /// <param name="info">Release information.</param>
    /// <returns>A task that completes when the dialog closes; the result indicates a restart request.</returns>
    public static async Task<bool> ShowAsync(Window owner, UpdateInfo info)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(info);
        try
        {
            var dialog = new UpdateAvailableWindow(info);
            await dialog.ShowDialog(owner).ConfigureAwait(true);
            return dialog.RestartRequested;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Program.Logger.Error(exception, "The update-available dialog failed.");
            throw;
        }
    }

    private void OnDownload(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (!UpdateLauncher.TryOpen(_info?.ReleasePageUrl ?? _info?.DownloadUrl))
        {
            SetStatus("Could not open a browser; copy the release URL manually.", error: true);
            return;
        }

        Close(false);
    }

    private void OnLater(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_busy)
        {
            _downloadCts?.Cancel();
            return;
        }

        Close(false);
    }

    private async void OnInstall(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_info is null || _busy)
        {
            return;
        }

        if (!_info.CanAutoUpdate)
        {
            SetStatus("Automatic installation is not available for this release.", error: true);
            return;
        }

        _busy = true;
        InstallButton.IsEnabled = false;
        ReleasePageButton.IsEnabled = false;
        LaterButton.Content = Localizer.Translate("ui.cancel");
        DownloadProgress.IsVisible = true;
        DownloadProgress.Value = 0;
        StatusText.IsVisible = true;
        SetStatus("Starting update...", error: false);
        _downloadCts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<UpdateDownloadProgress>(value =>
            {
                if (_closed)
                {
                    return;
                }

                DownloadProgress.Value = value.Fraction ?? 0;
                SetStatus(
                    value.TotalBytes is > 0
                        ? $"{value.Stage} ({value.BytesReceived:N0} / {value.TotalBytes:N0} bytes)"
                        : value.Stage,
                    error: false);
            });
            UpdatePackage package = await UpdateDownloader
                .DownloadAsync(_info, progress, cancellationToken: _downloadCts.Token)
                .ConfigureAwait(true);
            if (_closed)
            {
                return;
            }

            SetStatus("Verified. Staging the update...", error: false);
            UpdateInstallPlan plan = await Task.Run(
                () => UpdateInstaller.Prepare(package),
                _downloadCts.Token).ConfigureAwait(true);
            if (_closed)
            {
                return;
            }

            if (!plan.CanInstall)
            {
                SetStatus($"{plan.Message} Use Release Page to download it manually.", error: true);
                return;
            }

            SetStatus(plan.Message, error: false);
            if (!UpdateInstaller.Launch(plan))
            {
                throw new InvalidOperationException("The update helper could not be started.");
            }

            RestartRequested = true;
            Close(true);
        }
        catch (OperationCanceledException)
        {
            if (!_closed)
            {
                SetStatus("Update canceled.", error: true);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.Debug(exception, "The update download or staging failed.");
            if (!_closed)
            {
                SetStatus(exception.Message, error: true);
            }
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            _busy = false;
            if (!_closed && !RestartRequested)
            {
                InstallButton.IsEnabled = _info.CanAutoUpdate;
                ReleasePageButton.IsEnabled = true;
                LaterButton.Content = Localizer.Translate("ui.later");
                DownloadProgress.IsVisible = false;
            }
        }
    }

    private void SetStatus(string message, bool error)
    {
        StatusText.IsVisible = true;
        StatusText.Text = error ? $"Error: {message}" : message;
        StatusText.Opacity = error ? 1 : 0.8;
    }
}
