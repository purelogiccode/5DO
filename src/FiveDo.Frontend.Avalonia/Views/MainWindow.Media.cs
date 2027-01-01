using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FiveDo.Achievements.Models;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Storage;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// BIOS loading, NVRAM import/export, disc and optical-drive opening, game patches, compatibility, playlists, and ODE launches.
/// </summary>
public partial class MainWindow
{
    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnOpenBiosAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(() => OpenBiosAsync(), "opening a BIOS");
    }

    private async Task OpenBiosAsync(string title = "Open 3DO BIOS")
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("BIOS ROM") { Patterns = ["*.bin", "*.rom"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            OpenBiosPath(path);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnAssignBiosToGameAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(AssignBiosToGameAsync, "assigning a BIOS to the current game");
    }

    private async Task AssignBiosToGameAsync()
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            StatusText.Text = "Load a game before assigning a BIOS.";
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Assign a BIOS to the current game",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("BIOS ROM") { Patterns = ["*.bin", "*.rom"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is null)
        {
            return;
        }

        try
        {
            var bios = BiosImage.Load(path);
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrWhiteSpace(directory)
                && !string.Equals(
                    directory,
                    _settings.BiosFolder,
                    StringComparison.OrdinalIgnoreCase))
            {
                // The override is resolved by MD5 from the BIOS folder, so keep the
                // assigned image discoverable even when it lives outside the old folder.
                _settings.BiosFolder = directory;
            }

            _settings.SetBiosOverride(_gameId, bios.Md5);
            var settingsSaved = SettingsPersistence.Save(_settings);
            StatusText.Text =
                $"BIOS {bios.Md5[..8]} assigned to {_gameName}; restart the game to apply it.";
            if (!settingsSaved)
            {
                StatusText.Text += " Settings could not be saved; check the data folder permissions.";
            }

            _logger.ForCategory(LogCategory.Storage).Information(
                "BIOS {Md5} assigned to game {GameId} ({Game}).",
                bios.Md5,
                _gameId,
                _gameName);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            StatusText.Text = $"BIOS assignment error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "BIOS assignment failed.");
            ShowError("BIOS assignment error", exception.Message);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnClearBiosAssignment(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            StatusText.Text = "Load a game before clearing a BIOS assignment.";
            return;
        }

        _settings.SetBiosOverride(_gameId, null);
        var settingsSaved = SettingsPersistence.Save(_settings);
        StatusText.Text = $"Automatic BIOS selection restored for {_gameName}; restart the game to apply it.";
        if (!settingsSaved)
        {
            StatusText.Text += " Settings could not be saved; check the data folder permissions.";
        }

        _logger.ForCategory(LogCategory.Storage).Information(
            "BIOS override cleared for game {GameId} ({Game}).",
            _gameId,
            _gameName);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnExportNvramAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ExportNvramAsync, "exporting NVRAM");
    }

    private async Task ExportNvramAsync()
    {
        if (_machine is null)
        {
            StatusText.Text = "Start a game before exporting NVRAM.";
            return;
        }

        var suffix = _gameId.Length > 0
            ? _gameId[..Math.Min(8, _gameId.Length)]
            : "shared";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export NVRAM",
            SuggestedFileName = $"nvram-{suffix}.ram",
            DefaultExtension = "ram",
            FileTypeChoices = [new FilePickerFileType("NVRAM image") { Patterns = ["*.ram"] }],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        try
        {
            var buffer = new byte[EmulatorConstants.NvramSize];
            if (_runner is not null)
            {
                _runner.Invoke(() => _machine.CopyNvram(buffer));
            }
            else
            {
                _machine.CopyNvram(buffer);
            }

            File.WriteAllBytes(path, buffer);
            StatusText.Text = $"NVRAM exported to {path}.";
            _logger.ForCategory(LogCategory.Storage).Information(
                "NVRAM exported for {Game} ({GameId}) to {Path}.",
                _gameName,
                _gameId,
                path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(exception, "NVRAM export failed for {Path}.", path);
            StatusText.Text = $"NVRAM export failed: {exception.Message}";
            ShowError("NVRAM export failed", exception.Message);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnImportNvramAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ImportNvramAsync, "importing NVRAM");
    }

    private async Task ImportNvramAsync()
    {
        if (_machine is null)
        {
            StatusText.Text = "Start a game before importing NVRAM.";
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import NVRAM",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("NVRAM image") { Patterns = ["*.ram"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is null)
        {
            return;
        }

        try
        {
            NvramImage image = NvramImage.Load(path);
            byte[] data = image.Data.ToArray();
            if (_runner is not null)
            {
                _runner.Invoke(() =>
                {
                    _machine.LoadNvram(data);
                    PersistNvram(_machine);
                });
            }
            else
            {
                _machine.LoadNvram(data);
                PersistNvram(_machine);
            }

            StatusText.Text = $"NVRAM imported from {path}.";
            _logger.ForCategory(LogCategory.Storage).Information(
                "NVRAM imported for {Game} ({GameId}) from {Path}.",
                _gameName,
                _gameId,
                path);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(exception, "NVRAM import failed for {Path}.", path);
            StatusText.Text = $"NVRAM import failed: {exception.Message}";
            ShowError("NVRAM import failed", exception.Message);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnResetNvram(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_machine is null)
        {
            StatusText.Text = "Start a game before resetting NVRAM.";
            return;
        }

        byte[] fresh = NvramImage.CreateFresh().Data.ToArray();
        if (_runner is not null)
        {
            _runner.Invoke(() =>
            {
                _machine.LoadNvram(fresh);
                PersistNvram(_machine);
            });
        }
        else
        {
            _machine.LoadNvram(fresh);
            PersistNvram(_machine);
        }

        StatusText.Text = $"NVRAM reset for {(_gameName.Length > 0 ? _gameName : "the current machine")}.";
        _logger.ForCategory(LogCategory.Storage).Information(
            "NVRAM reset for {Game} ({GameId}).",
            _gameName,
            _gameId);
    }

    private void OnOpenDiscAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(OpenDiscAsync, "opening a disc");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnOpenOpticalDriveAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(OpenOpticalDriveAsync, "opening an optical drive");
    }

    private async Task OpenOpticalDriveAsync()
    {
        if (!TryLoadConfiguredBios())
        {
            StatusText.Text = "A 3DO BIOS is required before a disc can be loaded. Choose a BIOS first.";
            await OpenBiosAsync("Open 3DO BIOS (required for discs)").ConfigureAwait(true);
            if (!_biosLoaded)
            {
                StatusText.Text = "No BIOS loaded; the disc was not opened.";
                return;
            }
        }

        IReadOnlyList<string> drives = PhysicalDiscSource.GetOpticalDriveNames(_logger);
        if (drives.Count == 0)
        {
            StatusText.Text = "No optical drive with media was found.";
            ShowOsd("No optical drive with media was found.", OsdSeverity.Warning);
            return;
        }

        var picker = new OpticalDriveWindow(drives);
        string? selected = await picker.ShowDialog<string?>(this).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(selected))
        {
            OpenDiscPath(selected, autoStart: true, loadManualSlot: true);
        }
    }

    private async Task OpenDiscAsync()
    {
        if (!TryLoadConfiguredBios())
        {
            StatusText.Text = "A 3DO BIOS is required before a disc can be loaded. Choose a BIOS first.";
            await OpenBiosAsync("Open 3DO BIOS (required for discs)").ConfigureAwait(true);
            if (!_biosLoaded)
            {
                StatusText.Text = "No BIOS loaded; the disc was not opened.";
                return;
            }
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open 3DO disc",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("3DO disc")
                {
                    Patterns = ["*.iso", "*.bin", "*.cue", "*.chd", "*.cdi", "*.nrg", "*.mds", "*.mdx", "*.ccd", "*.zip", "*.7z", "*.m3u", "*.m3u8"],
                },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            OpenDiscPath(path, autoStart: true, loadManualSlot: true);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnDiscBrowserAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowDiscBrowserAsync, "opening the disc browser");
    }

    private async Task ShowDiscBrowserAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusText.Text = "Boot a disc first to browse its files.";
            return;
        }

        var window = new DiscBrowserWindow(path);
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnDiscInfoAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowDiscInfoAsync, "reading disc information");
    }

    private async Task ShowDiscInfoAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusText.Text = "Boot a disc first to show its information.";
            return;
        }

        DiscInfo? info;
        try
        {
            info = await Task.Run(() =>
            {
                using DiscBrowser browser = DiscBrowser.Open(path, _logger);
                return browser.Info;
            }).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or DiscImageException
            or ArgumentException)
        {
            StatusText.Text = $"Disc information could not be read: {exception.Message}";
            // The image is supplied by the user. A non-3DO disc (for example a Mega CD
            // ISO) or a malformed image is an expected condition, not an emulator fault,
            // so keep the details in the local log without filing a bug report.
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "Disc information failed for {Path}.",
                path);
            return;
        }

        var window = new DiscInfoWindow(info);
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnApplyDiscPatchAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ApplyDiscPatchAsync, "applying a disc patch");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnGamePatchesAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowGamePatchesAsync, "managing game patches");
    }

    private async Task ShowGamePatchesAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        if (_gameId.Length == 0 || string.IsNullOrWhiteSpace(path))
        {
            ShowError("Game Patches", "Open a game before managing its patches.");
            return;
        }

        var window = new GamePatchesWindow(
            _gameId,
            _gameName,
            _settings.ResolvePatchesDirectory(),
            changed: null,
            discPath: path);
        bool changed = await window.ShowDialog<bool>(this).ConfigureAwait(true);
        if (!changed)
        {
            return;
        }

        RefreshLibraryDecorations();
        if (_disc is not null)
        {
            StatusText.Text = "Game patches changed. Restart the disc to apply them.";
            ShowOsd(
                "Game patches changed. Restart the disc to apply them.",
                OsdSeverity.Warning);
        }
    }

    private async Task ApplyDiscPatchAsync()
    {
        var sourcePath = _playlist?.Current.Path ?? _settings.DiscPath;
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            StatusText.Text = "Boot an ISO, BIN, IMG, or CHD disc before applying a patch.";
            return;
        }

        try
        {
            DiscPatch.ValidateImagePath(sourcePath);
        }
        catch (DiscPatchException exception)
        {
            StatusText.Text = exception.Message;
            ShowOsd(exception.Message, OsdSeverity.Warning);
            return;
        }

        DiscPatchProfile? profile = _settings.GetDiscPatchProfile(_gameId);
        var patchFiles = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select an IPS, BPS, or xdelta3 patch",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("IPS, BPS, or xdelta3 patch")
                {
                    Patterns = ["*.ips", "*.bps", "*.xdelta", "*.xdelta3"],
                },
                new FilePickerFileType("All files") { Patterns = ["*"] },
            ],
        }).ConfigureAwait(true);
        var patchPath = patchFiles.Count > 0 ? patchFiles[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(patchPath))
        {
            return;
        }

        var extension = Path.GetExtension(sourcePath);
        var suggestedName = Path.GetFileNameWithoutExtension(sourcePath) + "-patched" + extension;
        var outputFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save patched disc",
            SuggestedFileName = suggestedName,
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices =
            [
                new FilePickerFileType("Disc image") { Patterns = ["*" + extension] },
            ],
        }).ConfigureAwait(true);
        var outputPath = outputFile?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return;
        }

        bool samePatch = profile is not null
            && string.Equals(profile.PatchPath, patchPath, StringComparison.OrdinalIgnoreCase);
        try
        {
            DiscPatchResult result = await Task.Run(() => DiscPatch.Apply(
                sourcePath,
                patchPath,
                outputPath,
                samePatch ? profile!.SourceSha256 : null,
                samePatch ? profile!.TargetSha256 : null)).ConfigureAwait(true);
            if (!string.IsNullOrWhiteSpace(_gameId))
            {
                _settings.SetDiscPatchProfile(
                    _gameId,
                    new DiscPatchProfile
                    {
                        GameName = _gameName,
                        PatchPath = patchPath,
                        OutputPath = outputPath,
                        SourceSha256 = result.SourceSha256,
                        TargetSha256 = result.TargetSha256,
                        LastUsedUtc = DateTime.UtcNow,
                    });
                try
                {
                    SettingsPersistence.Save(_settings);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                        exception,
                        "The disc-patch profile could not be saved.");
                }
            }

            long outputBytes = result.OutputBytes ?? result.TargetBytes;
            StatusText.Text =
                $"Patched image saved: {outputPath} ({result.Format}, {outputBytes} bytes).";
            ShowOsd($"Patched image saved: {Path.GetFileName(outputPath)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Storage).Information(
                "Disc patch applied: {Source} + {Patch} -> {Output} ({Format}, {Bytes} bytes).",
                sourcePath,
                patchPath,
                outputPath,
                result.Format,
                outputBytes);
        }
        catch (Exception exception) when (exception is DiscPatchException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            StatusText.Text = $"Disc patch failed: {exception.Message}";
            ShowOsd("The disc patch could not be applied.", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "Disc patch failed for {Source} with {Patch}.",
                sourcePath,
                patchPath);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnCompatibilityAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowCompatibilityAsync, "showing compatibility data");
    }

    private async Task ShowCompatibilityAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find(_gameName, path);
        if (info is null)
        {
            StatusText.Text = "No compatibility data is available for this game.";
            ShowOsd("No compatibility data is available for this game.", OsdSeverity.Warning);
            return;
        }

        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            _gameId,
            _settings);
        var window = new CompatibilityWindow(info, recommendation, _settings, _gameId);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            if (!SettingsPersistence.Save(_settings))
            {
                StatusText.Text = "Recommended settings could not be saved.";
                return;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Recommended settings could not be saved: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Compatibility settings could not be saved.");
            return;
        }

        StatusText.Text = "Recommended settings saved. Restart the game to use them.";
        ShowOsd("Recommended settings saved. Restart the game to use them.", OsdSeverity.Success);
    }

    private void OpenBiosPath(string path, string? bios2Path = null, bool persist = true, string? reason = null)
    {
        StopMovie(save: true);
        StopInputRecording(save: true);
        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
        }

        try
        {
            var bios = BiosImage.Load(
                path,
                string.IsNullOrWhiteSpace(bios2Path) ? null : bios2Path,
                _settings.AllowUnsignedDiscs);
            var machine = CreateMachine(_gameId);
            VideoRegion region = ResolveRegionForBios(
                path,
                _gameId,
                _settings.CreateEffectiveForGame(_gameId));
            _runner!.Invoke(() =>
            {
                _achievements?.EndGame();
                machine.SetVideoRegion(region);
                machine.LoadBios(bios.Bios1.Span, bios.Bios2.Span);
                // Switching BIOS is a cold start: the previous game's RAM can leave
                // the new BIOS waiting at PC 0x1658 before it ever reaches the disc.
                machine.Memory.ClearRam();
                machine.Reset();
                var nvram = _nvramStore.LoadOrCreate();
                machine.LoadNvram(nvram.Data.Span);
            });
            _biosLoaded = true;
            _biosBytes = bios.Bios1.ToArray();
            _biosBytes2 = bios.Bios2.ToArray();
            _biosMd5 = bios.Md5;
            _bios2Md5 = bios.Md5Bios2;
            _biosSelectionReason = reason ?? string.Empty;
            var settingsSaved = true;
            if (persist)
            {
                _settings.BiosPath = path;
                _settings.Bios2Path = string.IsNullOrWhiteSpace(bios2Path) ? string.Empty : bios2Path;
                settingsSaved = SettingsPersistence.Save(_settings);
            }

            var secondary = string.IsNullOrWhiteSpace(bios2Path)
                ? string.Empty
                : $" + BIOS2 {bios.Md5Bios2[..Math.Min(8, bios.Md5Bios2.Length)]}";
            var rsaPatch = bios.RsaPatched ? " + unsigned-disc RSA patch" : string.Empty;
            StatusText.Text =
                $"BIOS {bios.Md5[..8]}{secondary} loaded{(bios.IsAnvil ? " (Anvil)" : string.Empty)}{rsaPatch}.";
            if (!settingsSaved)
            {
                StatusText.Text += " Settings could not be saved; check the data folder permissions.";
            }
            _logger.ForCategory(LogCategory.Storage).Information(
                "BIOS loaded: {Path} ({Md5}, {Kind}){Rsa}{Reason}.",
                path,
                bios.Md5,
                bios.IsAnvil ? "Anvil" : "retail",
                bios.RsaPatched ? " [unsigned-disc RSA patch]" : string.Empty,
                string.IsNullOrWhiteSpace(reason) ? string.Empty : $" [{reason}]");
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            StatusText.Text = $"BIOS error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                exception,
                "BIOS load failed.");
            ShowError("BIOS error", exception.Message);
        }
    }

    private static bool IsPlaylistPath(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".m3u", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnSwapDiscAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(SwapDiscAsync, "swapping discs");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnPlaylistEditorAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowPlaylistEditorAsync, "editing the disc playlist");
    }

    private async Task ShowPlaylistEditorAsync()
    {
        List<DiscPlaylistEntry> entries = _playlist is not null ? [.. _playlist.Entries] : [];
        if (entries.Count == 0
            && !string.IsNullOrWhiteSpace(_settings.DiscPath)
            && File.Exists(_settings.DiscPath)
            && !IsPlaylistPath(_settings.DiscPath))
        {
            entries.Add(new DiscPlaylistEntry(Path.GetFullPath(_settings.DiscPath), _gameName));
        }

        string? currentPath = _playlist?.Current.Path;
        var window = new DiscPlaylistWindow(entries, _playlistPath);
        string? savedPath = await window.ShowDialog<string?>(this).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(savedPath))
        {
            return;
        }

        DiscPlaylist saved = DiscPlaylist.Load(savedPath);
        var selected = 0;
        if (!string.IsNullOrWhiteSpace(currentPath))
        {
            for (var i = 0; i < saved.Count; i++)
            {
                if (string.Equals(saved.Entries[i].Path, currentPath, StringComparison.OrdinalIgnoreCase))
                {
                    selected = i;
                    break;
                }
            }
        }

        saved.Select(selected);
        _playlist = saved;
        _playlistPath = savedPath;
        _settings.DiscPath = savedPath;
        SettingsPersistence.Save(_settings);
        ShowOsd(
            $"Playlist saved: {Path.GetFileName(savedPath)} ({saved.Count} discs).",
            OsdSeverity.Success);
    }

    private void OnWindowDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        e.DragEffects =
            files is not null && files.Any(file => IsSupportedDroppedPath(file.TryGetLocalPath()))
                ? DragDropEffects.Copy
                : DragDropEffects.None;
    }

    private void OnWindowDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is null)
        {
            return;
        }

        string[] paths = files
            .Select(file => file.TryGetLocalPath())
            .Where(IsSupportedDroppedPath)
            .Cast<string>()
            .ToArray();
        if (paths.Length == 0)
        {
            return;
        }

        e.Handled = true;
        AsyncEvent.Run(() => ImportDroppedPathsAsync(paths), "importing dropped files");
    }

    private Task ImportDroppedPathsAsync(string[] paths)
    {
        ImportDroppedPaths(paths);
        return Task.CompletedTask;
    }

    private void ImportDroppedPaths(string[] paths)
    {
        if (paths.Length == 1 && IsPlaylistPath(paths[0]))
        {
            if (!_gameSession.IsRunning)
            {
                OpenDiscPath(paths[0], autoStart: true, loadManualSlot: true);
                ShowOsd(
                    $"Opened playlist: {Path.GetFileName(paths[0])}.",
                    OsdSeverity.Success);
                return;
            }

            DiscPlaylist loaded = DiscPlaylist.Load(paths[0]);
            _playlist = loaded;
            _playlistPath = paths[0];
            _settings.DiscPath = paths[0];
            SettingsPersistence.Save(_settings);
            ShowOsd(
                $"Loaded playlist: {loaded.Count} discs. Press F3 to swap.",
                OsdSeverity.Success);
            return;
        }

        var entries = new List<DiscPlaylistEntry>();
        foreach (var path in paths)
        {
            if (!IsPlaylistPath(path))
            {
                entries.Add(new DiscPlaylistEntry(Path.GetFullPath(path), null));
                continue;
            }

            try
            {
                entries.AddRange(DiscPlaylist.Load(path).Entries);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _logger.ForCategory(LogCategory.Storage).Debug(
                    exception,
                    "Dropped playlist import failed for {Path}.",
                    path);
                ShowOsd(
                    $"Could not import {Path.GetFileName(path)}: {exception.Message}",
                    OsdSeverity.Warning);
            }
        }

        if (entries.Count == 0)
        {
            return;
        }

        DiscPlaylist dropped = DiscPlaylist.Create(entries);
        if (_gameSession.IsRunning)
        {
            _playlist = dropped;
            _playlistPath = null;
            ShowOsd(
                $"Imported {dropped.Count} discs. Press F3 to swap.",
                OsdSeverity.Success);
            return;
        }

        if (OpenDiscPath(entries[0].Path, autoStart: true, preservePlaylist: true, loadManualSlot: true))
        {
            _playlist = dropped;
            _playlistPath = null;
            ShowOsd(
                $"Imported {dropped.Count} discs and booted {entries[0].DisplayName}.",
                OsdSeverity.Success);
        }
    }

    private static bool IsSupportedDroppedPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return extension.Equals(".iso", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bin", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cue", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".chd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cdi", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".nrg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".mds", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".mdx", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".ccd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".7z", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".m3u", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    private async Task SwapDiscAsync()
    {
        if (_disc is null)
        {
            StatusText.Text = "Boot a disc before swapping.";
            return;
        }

        if (_playlist is { Count: > 1 })
        {
            int nextIndex = (_playlist.CurrentIndex + 1) % _playlist.Count;
            DiscPlaylistEntry entry = _playlist.Entries[nextIndex];
            if (OpenDiscPath(entry.Path, autoStart: false, preservePlaylist: true))
            {
                _playlist.Select(nextIndex);
                ShowOsd($"Disc {_playlist.FormatPosition()}: {entry.DisplayName}", OsdSeverity.Success);
            }

            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Swap 3DO disc",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("3DO disc or playlist")
                {
                    Patterns = ["*.iso", "*.bin", "*.cue", "*.chd", "*.cdi", "*.nrg", "*.mds", "*.mdx", "*.ccd", "*.zip", "*.7z", "*.m3u", "*.m3u8"],
                },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            if (OpenDiscPath(path, autoStart: false))
            {
                ShowOsd($"Disc swapped: {Path.GetFileName(path)}", OsdSeverity.Success);
            }
        }
    }

    private void HandleGuestDiscEjection()
    {
        if (!_settings.AutoSwapOnEject || _playlist is not { Count: > 1 } || _disc is null)
        {
            ShowOsd(
                "The game ejected the disc. Press F3 to insert the next disc.",
                OsdSeverity.Warning);
            return;
        }

        int nextIndex = _playlist.CurrentIndex + 1;
        if (nextIndex >= _playlist.Count)
        {
            ShowOsd(
                "The game ejected the last disc in the playlist. Press F3 to choose a disc.",
                OsdSeverity.Warning);
            return;
        }

        DiscPlaylistEntry entry = _playlist.Entries[nextIndex];
        if (OpenDiscPath(entry.Path, autoStart: false, preservePlaylist: true))
        {
            _playlist.Select(nextIndex);
            ShowOsd(
                $"ODE inserted disc {_playlist.FormatPosition()}: {entry.DisplayName}",
                OsdSeverity.Success);
        }
    }

    /// <summary>
    /// Handles a disc image selected by an ODE-aware guest. The core runner consumes the
    /// pending launch on the emulation thread and this callback owns the media swap:
    /// pause, open the image as a fresh session, and let the normal open path reset the
    /// machine and restore the library, achievements, and NVRAM state.
    /// </summary>
    /// <param name="path">Absolute host path selected through the ODE playlist.</param>
    private void HandleOdeDiscLaunch(string path)
    {
        if (!_gameSession.IsRunning || _machine is null)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "Ignored an ODE disc launch while emulation was not running: {Path}.",
                path);
            return;
        }

        if (_netplay is not null)
        {
            ShowOsd("ODE disc launch is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        PauseEmulation(showLibrary: false);
        _logger.ForCategory(LogCategory.Storage).Information(
            "ODE guest launched disc: {Path}.",
            path);
        ShowOsd($"ODE launched disc: {Path.GetFileName(path)}", OsdSeverity.Success);
        OpenDiscPath(path, autoStart: true);
    }

    private bool OpenDiscPath(
        string path,
        bool autoStart = false,
        bool preservePlaylist = false,
        bool loadManualSlot = false)
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop netplay before opening or swapping a disc.", OsdSeverity.Warning);
            return false;
        }

        _lastOpenLoadedManualSlot = false;
        _pendingRamPatchCodes = [];
        bool wasRunning = _gameSession.IsRunning;
        StopMovie(save: true);
        StopInputRecording(save: true);
        if (autoStart && wasRunning)
        {
            PauseEmulation(showLibrary: false);
        }

        try
        {
            // Replacing a disc ends the previous session. The new disc only becomes
            // autosave-eligible when it starts or restores a state.
            _gameSession.MarkDiscReplacing();
            if (!preservePlaylist)
            {
                _playlist = null;
                _playlistPath = null;
                if (IsPlaylistPath(path))
                {
                    _playlist = DiscPlaylist.Load(path);
                    _playlistPath = path;
                    path = _playlist.Current.Path;
                }
            }
            // The host-side read-ahead cache keeps CHD decompression and slow storage
            // off the emulation thread. It does not change the emulated CD model: a
            // cache miss performs the same read that a direct open would perform.
            var disc = DiscImageFactory.Open(path, prefetch: true, logger: _logger);
            var gameId = disc.SectorCount >= 2 ? GameId.Compute(disc) : string.Empty;
            var record = gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(gameId);
            GamePatchApplyResult? patches;
            string resolvedPatchSetHash;
            try
            {
                patches = ApplyGamePatchesForDisc(disc, gameId, out resolvedPatchSetHash);
            }
            catch
            {
                disc.Dispose();
                throw;
            }

            if (patches is not null)
            {
                disc = patches.Disc;
                _patchSetHash = patches.PatchSetHash;
            }
            else
            {
                _patchSetHash = resolvedPatchSetHash;
            }
            var autoDevices = gameId.Length > 0
                && _settings.EnsureAutoInputDeviceOverride(
                    gameId,
                    record?.Name ?? Path.GetFileNameWithoutExtension(path));
            AppSettings effective = _settings.CreateEffectiveForGame(gameId);
            _inputProfile = _settings.ResolveInputProfile(gameId);
            _gamepad?.UpdateProfile(_inputProfile);
            _input = CreateInputManager();
            if (_machine is not null)
            {
                SetPbusSource(_input);
            }

            var machine = _machine ?? CreateMachine(gameId);
            if (gameId.Length > 0)
            {
                effective.ApplyInputDevices(_input, gameId);
            }

            IReadOnlyList<string> resolvedDevices = effective.ResolveInputDevices(gameId);
            _gamegunPort = 1;
            _gamegunDevice = InputDeviceType.Lightgun;
            for (var port = 0; port < PbusEncoder.MaxPorts; port++)
            {
                InputDeviceType device = _input.Devices.GetDevice(port);
                if (device is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun)
                {
                    _gamegunPort = port;
                    _gamegunDevice = device;
                    break;
                }
            }

            // Demolition Man ignores the pad while a Gamegun is attached during boot.
            // Keep the gun disconnected until the game is running, then let F1 (or the
            // Quick Menu) connect it for the lightgun sections.
            bool demolitionMan = string.Equals(
                record?.Name,
                "Demolition Man",
                StringComparison.OrdinalIgnoreCase);
            if (demolitionMan)
            {
                for (var port = 0; port < PbusEncoder.MaxPorts; port++)
                {
                    InputDeviceType device = _input.Devices.GetDevice(port);
                    if (device is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun)
                    {
                        _input.Devices.SetDevice(port, InputDeviceType.Joypad);
                    }
                }
            }

            string appliedDevices = string.Join(
                ",",
                Enumerable.Range(0, PbusEncoder.MaxPorts)
                    .Select(port => _input.Devices.GetDevice(port)));
            _logger.ForCategory(LogCategory.Input).Information(
                "Input devices for {Game}: {Devices}; pointer port {PointerPort}.",
                record?.Name ?? Path.GetFileNameWithoutExtension(path),
                appliedDevices,
                _settings.PointerPort);

            if (autoDevices)
            {
                ShowOsd(
                    $"Auto input: {Path.GetFileNameWithoutExtension(path)} uses {string.Join(", ", resolvedDevices)}.");
            }

            if (demolitionMan)
            {
                ShowOsd(
                    "Demolition Man: press Enter at the 3DO START screen. Press F1 after starting to connect the Gamegun.");
            }
            else if (resolvedDevices.Contains(InputDeviceType.Lightgun.ToString(), StringComparer.OrdinalIgnoreCase))
            {
                ShowOsd(
                    "Mouse aims the 3DO Gamegun. Left click fires; right click is the Gamegun option.");
            }

            var fixMode = effective.ResolveFixMode(gameId);
            ResolvedBios resolved;
            try
            {
                resolved = BiosResolver.Resolve(effective, gameId, record, path);
            }
            catch
            {
                disc.Dispose();
                throw;
            }

            foreach (var warning in resolved.Warnings)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "BIOS selection: {Warning}",
                    warning);
            }

            BiosImage? selectedBios = null;
            var biosChanged = false;
            if (resolved.HasPrimary && File.Exists(resolved.PrimaryPath))
            {
                try
                {
                    selectedBios = BiosImage.Load(
                        resolved.PrimaryPath!,
                        string.IsNullOrWhiteSpace(resolved.SecondaryPath) ? null : resolved.SecondaryPath,
                        effective.AllowUnsignedDiscs);
                }
                catch (Exception exception) when (exception is IOException
                    or InvalidDataException
                    or ArgumentException)
                {
                    // An invalid BIOS file is a user-configuration problem, not an
                    // emulator fault; report it in the UI without filing a bug.
                    disc.Dispose();
                    StatusText.Text = $"BIOS error: {exception.Message}";
                    _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                        exception,
                        "The selected BIOS could not be loaded.");
                    ShowError("BIOS error", exception.Message);
                    return false;
                }

                biosChanged = !_biosLoaded
                    || !string.Equals(_biosMd5, selectedBios.Md5, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(_bios2Md5, selectedBios.Md5Bios2, StringComparison.OrdinalIgnoreCase);
            }
            else if (!_biosLoaded)
            {
                // Missing BIOS is an expected user-configuration state, not an emulator
                // fault. Show the actionable guidance without submitting a bug report.
                disc.Dispose();
                StatusText.Text = resolved.Reason;
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "Disc open requires a BIOS: {Reason}",
                    resolved.Reason);
                ShowError("BIOS required", resolved.Reason);
                return false;
            }

            VideoRegion region = ResolveRegionForBios(resolved.PrimaryPath, gameId, effective);
            if (_capture.IsMp4Recording
                && _machine is not null
                && _machine.RegionProfile.Region != region)
            {
                StopMp4Recording();
                ShowOsd("MP4 recording stopped for a region change.", OsdSeverity.Warning);
            }

            if (_machine is not null
                && !MachineTuningMatches(_machine, effective, gameId))
            {
                // The configured BIOS is loaded before the disc, so the first machine was
                // created without a game ID; a fresh game launch can also differ from the
                // previous title. Retune now that the disc's per-game profile/recommendation
                // is known, before the disc is inserted.
                if (_runner is not null && !_runner.StopAndWait())
                {
                    disc.Dispose();
                    StatusText.Text = "The running game did not stop; the disc was not opened.";
                    return false;
                }

                _gameSession.MarkRebuilding();
                StopGdbStub();
                _runner?.Dispose();
                _runner = null;
                _machine = null;
                machine = CreateMachine(gameId);
                _runner!.Invoke(() =>
                {
                    machine.SetVideoRegion(region);
                    if (selectedBios is not null)
                    {
                        machine.LoadBios(selectedBios.Bios1.Span, selectedBios.Bios2.Span);
                    }
                    else if (_biosBytes is not null)
                    {
                        machine.LoadBios(_biosBytes, _biosBytes2 ?? []);
                    }

                    machine.Memory.ClearRam();
                    machine.Reset();
                    var nvram = _nvramStore.LoadOrCreate();
                    machine.LoadNvram(nvram.Data.Span);
                });
            }

            var nvramChanged =
                effective.NvramStorageMode != _nvramMode
                || effective.NvramVersion != _nvramVersion
                || !string.Equals(effective.NvramDirectory, _nvramDirectory, StringComparison.OrdinalIgnoreCase)
                || (effective.NvramStorageMode == NvramStorageMode.PerGame
                    && !string.Equals(_nvramGameId, gameId, StringComparison.OrdinalIgnoreCase));
            NvramStore? nextNvramStore = null;
            _runner!.Invoke(() =>
            {
                machine.SetVideoRegion(region);
                if (nvramChanged)
                {
                    // Save the outgoing game's NVRAM before switching images, then load
                    // the incoming game's image (or the shared fallback on first use).
                    if (!string.IsNullOrEmpty(_nvramGameId))
                    {
                        PersistNvram(machine);
                    }

                    nextNvramStore = CreateNvramStore(gameId);
                    NvramImage nvram = nextNvramStore.LoadOrCreate();
                    machine.LoadNvram(nvram.Data.Span);
                }

                if (selectedBios is not null && biosChanged)
                {
                    machine.LoadBios(selectedBios.Bios1.Span, selectedBios.Bios2.Span);
                    machine.Memory.ClearRam();
                }

                // Stop evaluating the old disc before the new one is inserted. Otherwise
                // the core thread could award old achievements against new-game memory.
                _achievements?.EndGame();
                _disc?.Dispose();
                _disc = disc;
                machine.Compatibility.FixMode = fixMode;
                machine.InsertDisc(disc);
                if (autoStart || biosChanged)
                {
                    // A different game must boot from a cold RAM image; the previous
                    // game's leftovers can leave the BIOS waiting at PC 0x1658.
                    machine.Memory.ClearRam();
                    machine.Reset();
                }
            });
            ApplyPendingRamPatches(machine);
            ResetFrameInterpolation();
            if (nextNvramStore is not null)
            {
                NvramStore previous = _nvramStore;
                _nvramStore = nextNvramStore;
                _nvramGameId = gameId;
                _nvramMode = effective.NvramStorageMode;
                _nvramVersion = effective.NvramVersion;
                _nvramDirectory = effective.NvramDirectory;
                previous.Dispose();
            }

            if (selectedBios is not null && biosChanged)
            {
                _biosLoaded = true;
                _biosMd5 = selectedBios.Md5;
                _bios2Md5 = selectedBios.Md5Bios2;
                _biosSelectionReason = resolved.Reason;
            }

            _gameId = gameId;
            _effectiveOutputResolution = effective.OutputResolution;
            HighResMenuItem.IsChecked = effective.HighResolution;

            var displayName = Path.GetFileNameWithoutExtension(
                path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _gameName = record?.Name ?? (displayName.Length > 0 ? displayName : path);
            RefreshSaveStateManagers();
            _retroAchievementsGameNotified = false;
            UpdatePatchSessionRetroAchievementsMode();
            _achievements?.BeginGame(disc, _gameName);
            RefreshOverscanSettings();
            _presentation.Frames.ResetAutoCrop();
            _presentation.Frames.InvalidateGeometry();
            ApplyFieldHandling(effective.Deinterlace);
            _libraryState.RecordLaunch(gameId, path);
            LibraryStateStore.Save(_libraryState);
            RefreshLibraryDecorations();
            ReloadCheats();
            RendererSettings presentationSettings = effective.ToRendererSettings(_gameId);
            Video.Settings = presentationSettings;
            Direct3DVideo.Settings = presentationSettings;
            VulkanVideo.Settings = presentationSettings;
            if (_presentation.CpuRenderer is not null)
            {
                _presentation.CpuRenderer.Settings = presentationSettings;
            }

            if (ResolveRendererKind() != _presentation.RendererKind)
            {
                ApplyRendererSelection();
            }
            else
            {
                RequestActiveRendererRedraw();
            }

            UpdateRendererText();

            // Per-game latency and audio profiles take effect when the disc opens,
            // not only after the settings dialog is accepted.
            ApplyLatencySettings(effective);
            ApplyAudioSettings();
            ApplyDisplayRefreshRate();

            _settings.DiscPath = _playlistPath ?? path;
            var recentPath = _playlistPath ?? path;
            for (var i = _settings.RecentDiscs.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_settings.RecentDiscs[i], recentPath, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.RecentDiscs.RemoveAt(i);
                }
            }

            _settings.RecentDiscs.Insert(0, recentPath);
            while (_settings.RecentDiscs.Count > 10)
            {
                _settings.RecentDiscs.RemoveAt(_settings.RecentDiscs.Count - 1);
            }

            var settingsSaved = SettingsPersistence.Save(_settings);
            UpdateRecentMenu();
            _saveState.ResetAutoSaveTracking(DateTimeOffset.UtcNow);
            UpdateAutoSaveMenu();
            UpdateEmulationHeader();
            var biosText = string.IsNullOrWhiteSpace(_biosMd5)
                ? "no BIOS"
                : $"BIOS {_biosMd5[..Math.Min(8, _biosMd5.Length)]}";
            StatusText.Text = $"{_gameName}: {disc.SectorCount} sectors, fixes 0x{(uint)fixMode:x8}, {biosText}.";
            if (_playlist is not null)
            {
                StatusText.Text += $" ({_playlist.FormatPosition()})";
            }

            if (!settingsSaved)
            {
                StatusText.Text += " Settings could not be saved; check the data folder permissions.";
            }
            _logger.ForCategory(LogCategory.Storage).Information(
                "Disc opened: {Game} ({GameId}), {Sectors} sectors, fixes 0x{FixMode:x8}, {Bios}.",
                _gameName,
                gameId[..Math.Min(8, gameId.Length)],
                disc.SectorCount,
                (uint)fixMode,
                biosText);

            if (loadManualSlot
                && _settings.AutoLoadLastManualSlot
                && !IsRetroAchievementsHardcore
                && _netplay is null
                && !_capture.IsMoviePlayback
                && !Program.SmokeTest)
            {
                _lastOpenLoadedManualSlot = TryLoadLastManualSlot();
            }

            if (autoStart)
            {
                StartEmulation(showGameView: true);
            }
            else if (wasRunning && _runner is not null)
            {
                // A live disc swap keeps the session running. If the machine had to be
                // rebuilt for a different tuning, start the fresh runner; otherwise just
                // restore autosave eligibility for the replaced disc.
                if (_gameSession.IsRunning && _runner.IsRunning)
                {
                    _gameSession.MarkSessionActive();
                }
                else
                {
                    StartEmulation(showGameView: false);
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or DiscImageException
            or ArgumentException)
        {
            StatusText.Text = $"Disc error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "Disc open failed.");
            ShowError("Disc error", exception.Message);
            return false;
        }
    }

    private GamePatchApplyResult? ApplyGamePatchesForDisc(
        IDiscSource disc,
        string gameId,
        out string patchSetHash)
    {
        patchSetHash = string.Empty;
        if (gameId.Length == 0)
        {
            _pendingRamPatchCodes = [];
            return null;
        }

        string patchDirectory = _settings.ResolvePatchesDirectory();
        GamePatchResolution resolution = GamePatchStore.Resolve(
            patchDirectory,
            gameId,
            verifyFiles: true);
        foreach (var warning in resolution.Warnings)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "Game patch: {Warning}",
                warning);
        }

        if (!resolution.IsValid)
        {
            _pendingRamPatchCodes = [];
            var message = "Game patches were skipped: " + string.Join(" ", resolution.Errors);
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "Game patch set rejected for {Game}: {Errors}",
                gameId,
                string.Join(" ", resolution.Errors));
            ShowOsd(message, OsdSeverity.Warning);
            return null;
        }

        if (resolution.EnabledEntries.Count == 0)
        {
            _pendingRamPatchCodes = [];
            return null;
        }

        _pendingRamPatchCodes = [.. resolution.EnabledEntries
            .Where(entry => entry.Kind == GamePatchKind.Ram)
            .Select(entry => entry.Code)];

        if (!resolution.EnabledEntries.Any(entry => entry.Kind == GamePatchKind.Disc))
        {
            patchSetHash = GamePatchStore.ComputeSetHash(resolution.Entries);
            return null;
        }

        if (!DiscPatch.SupportsInMemoryPatch(disc))
        {
            ShowOsd(
                "Game patches need a 2048-byte ISO/IMG source; this container was opened unpatched.",
                OsdSeverity.Warning);
            return null;
        }

        GamePatchApplyResult? applied = GamePatchSet.Apply(
            disc,
            patchDirectory,
            resolution.Entries,
            verifyFiles: true);
        patchSetHash = applied?.PatchSetHash ?? GamePatchStore.ComputeSetHash(resolution.Entries);
        if (applied is not null)
        {
            _logger.ForCategory(LogCategory.Storage).Information(
                "Game patches applied to {Game}: {Count} patch(es), set {PatchSet}.",
                gameId,
                applied.Applied.Count,
                applied.PatchSetHash);
            ShowOsd(
                $"Game patches: {applied.Applied.Count} applied, set {ShortPatchSet(applied.PatchSetHash)}.");
        }

        return applied;
    }

    private void ApplyPendingRamPatches(FiveDoMachine machine)
    {
        if (_pendingRamPatchCodes.Count == 0)
        {
            return;
        }

        var written = 0;
        foreach (var code in _pendingRamPatchCodes)
        {
            try
            {
                written += MemoryPatch.Apply(machine, code);
            }
            catch (FormatException exception)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    exception,
                    "A RAM patch could not be applied.");
            }
        }

        _pendingRamPatchCodes = [];
        if (written > 0)
        {
            _logger.ForCategory(LogCategory.Storage).Information(
                "Applied {Bytes} RAM patch byte(s).",
                written);
            ShowOsd($"RAM patches: {written} byte(s) written.");
        }
    }

    private static string ShortPatchSet(string hash)
    {
        return hash.Length <= 12 ? hash : hash[..12];
    }

    private void UpdatePatchSessionRetroAchievementsMode()
    {
        if (_achievements is null)
        {
            return;
        }

        if (_patchSetHash.Length > 0
            && !_hardcoreSuspendedForPatches
            && _achievements.State is { Enabled: true, Hardcore: true })
        {
            _hardcoreSuspendedForPatches = true;
            RetroAchievementsSettings settings = _settings.CreateRetroAchievementsSettings();
            settings.Hardcore = false;
            _achievements.ApplySettings(settings, restartGame: false);
            ShowOsd(
                "Game patches are active: RetroAchievements hardcore is disabled for this session.",
                OsdSeverity.Warning);
            StatusText.Text = "Game patches are active; RetroAchievements hardcore is disabled.";
        }
        else if (_patchSetHash.Length == 0 && _hardcoreSuspendedForPatches)
        {
            _hardcoreSuspendedForPatches = false;
            _achievements.ApplySettings(_settings.CreateRetroAchievementsSettings(), restartGame: false);
        }
    }
}
