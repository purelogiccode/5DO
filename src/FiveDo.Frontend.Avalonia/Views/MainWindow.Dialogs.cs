using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.Localization;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Machine;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Settings, game settings, BIOS/NVRAM manager, save slots, input bindings, and gamepad preview dialogs.
/// </summary>
public partial class MainWindow
{
    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnGameMetadataAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(EditGameMetadataAsync, "editing game metadata");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnGameSettingsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowGameSettingsAsync, "editing per-game settings");
    }

    private async Task ShowGameSettingsAsync()
    {
        LibraryItem? selected = LibraryView.IsVisible ? SelectedLibraryItem() : null;
        string gameId;
        string gameName;
        if (selected is not null)
        {
            if (string.IsNullOrWhiteSpace(selected.Entry.GameId))
            {
                ShowError(
                    "Per-Game Settings",
                    "This game has no 3DO game ID yet; boot it once so the library can identify it.");
                return;
            }

            gameId = selected.Entry.GameId;
            gameName = selected.Name;
        }
        else if (!string.IsNullOrWhiteSpace(_gameId))
        {
            gameId = _gameId;
            gameName = _gameName;
        }
        else
        {
            ShowError("Per-Game Settings", "Select a game in the library or open one before editing its settings.");
            return;
        }

        var window = new GameSettingsWindow(_settings, gameId, gameName);
        if (await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            StatusText.Text = selected is not null
                ? $"Per-game settings saved for {gameName}. Restart the disc to apply them."
                : "Per-game settings saved. Restart the disc to apply them.";
            ShowOsd("Per-game settings saved.", OsdSeverity.Success);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnSettingsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowSettingsAsync, "showing settings");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnOpenSettingsFolder(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        string directory = AppSettingsStore.DefaultDirectory;
        if (!FolderLauncher.TryOpen(directory, out string? error))
        {
            StatusText.Text = $"Could not open settings folder: {error}";
            ShowError("Settings folder", $"Could not open '{directory}': {error}");
            return;
        }

        StatusText.Text = $"Opened settings folder: {directory}";
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnInstallFfmpegAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(InstallFfmpegAsync, "installing FFmpeg");
    }

    private async Task InstallFfmpegAsync()
    {
        if (FfmpegProvisioner.FindUsable() is { } installed)
        {
            StatusText.Text = $"FFmpeg is ready: {installed}";
            ShowOsd("FFmpeg is ready.", OsdSeverity.Success);
            return;
        }

        string? path = await FfmpegInstallWindow.ShowAsync(this).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            StatusText.Text = $"FFmpeg installed: {path}";
            ShowOsd("FFmpeg installed. MP4 recording is ready.", OsdSeverity.Success);
        }
    }

    private async Task ShowSettingsAsync()
    {
        var previousCoverDirectory = _settings.CoverDirectory;
        var previousUseOnlineCovers = _settings.UseOnlineCovers;
        var previousAutoDownloadCovers = _settings.AutoDownloadCovers;
        var previousCoverCatalogUrl = _settings.CoverCatalogUrl;
        var previousCoverFuzzyMatching = _settings.CoverFuzzyMatching;
        var previousCoverAnnotationStripping = _settings.CoverAnnotationStripping;
        var previousCoverFuzzyThreshold = _settings.CoverFuzzyThreshold;
        var previousLibraryMetadataPath = _settings.ResolveLibraryMetadataPath();
        var previousLibraryFolders = _settings.LibraryFolders.ToArray();
        var previousShowDuplicateLibraryEntries = _settings.ShowDuplicateLibraryEntries;
        var previousBiosPath = _settings.BiosPath;
        var previousBios2Path = _settings.Bios2Path;
        var previousBiosFolder = _settings.BiosFolder;
        var previousCheatsDirectory = _settings.ResolveCheatsDirectory();
        var previousSaveDirectory = _settings.SaveDirectory;
        var previousAutoBios = _settings.AutoBios;
        var previousAllowUnsignedDiscs = _settings.AllowUnsignedDiscs;
        var previousOdeRoot = _settings.OdeRoot;
        var previousLocale = Localizer.Locale;
        AppSettings previousEffective = _settings.CreateEffectiveForGame(_gameId);
        var previousInputDevices = string.Join(",", previousEffective.ResolveInputDevices(_gameId));
        var window = new SettingsWindow(_settings, _gameId, _gameName);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            window.ApplyTo(_settings);
            ThemeManager.Apply(_settings.UiTheme);
        }
        catch (FormatException exception)
        {
            StatusText.Text = $"Settings error: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Settings dialog returned invalid values.");
            return;
        }

        if (!SettingsPersistence.Save(_settings))
        {
            StatusText.Text = "Settings could not be saved; check the data folder permissions.";
        }

        ApplyIpcControlSettings();
        ApplyGdbStubSettings();

        if (!string.Equals(
                previousSaveDirectory,
                _settings.SaveDirectory,
                StringComparison.OrdinalIgnoreCase))
        {
            // The slot manager and autosave own the configured directory for the whole
            // session. Recreate both when the path changes so quick save/load, the
            // Continue shelf, and Game Details all read the same per-game states.
            RefreshSaveStateManagers();
            RefreshContinueShelf();
        }

        ApplyRetroAchievementsSettings(_settings.CreateRetroAchievementsSettings(), save: false);
        UpdateAutoSaveMenu();

        if (!Localizer.TryUse(_settings.Language))
        {
            _ = Localizer.TryUse(Localizer.DefaultLocale);
        }

        if (!string.Equals(previousLocale, Localizer.Locale, StringComparison.Ordinal))
        {
            // Menus, labels, and tooltips are static presentation; dynamic status text
            // updates from the running game stay in the language they were produced in.
            UiLocalizer.Apply(this);
        }

        var coverSettingsChanged =
            !string.Equals(previousCoverDirectory, _settings.CoverDirectory, StringComparison.OrdinalIgnoreCase)
            || previousUseOnlineCovers != _settings.UseOnlineCovers
            || previousAutoDownloadCovers != _settings.AutoDownloadCovers
            || !string.Equals(previousCoverCatalogUrl, _settings.CoverCatalogUrl, StringComparison.OrdinalIgnoreCase)
            || previousCoverFuzzyMatching != _settings.CoverFuzzyMatching
            || previousCoverAnnotationStripping != _settings.CoverAnnotationStripping
            || Math.Abs(previousCoverFuzzyThreshold - _settings.CoverFuzzyThreshold) > 0.0001;
        if (coverSettingsChanged || window.CoversChanged)
        {
            // The dialog may have refreshed or cleared the active cover cache without
            // changing a setting. Recreate the service so its in-memory catalog
            // and index cannot stay stale.
            _coverCts?.Cancel();
            _coverService.Dispose();
            _coverService = new CoverService(CoverServiceOptions.FromSettings(_settings));
        }

        if (!previousLibraryFolders.SequenceEqual(
                _settings.LibraryFolders,
                StringComparer.OrdinalIgnoreCase)
            || previousShowDuplicateLibraryEntries != _settings.ShowDuplicateLibraryEntries
            || coverSettingsChanged
            || window.CoversChanged)
        {
            AsyncEvent.Run(RefreshLibraryAsync, "refreshing the game library");
        }

        AppSettings effective = _settings.CreateEffectiveForGame(_gameId);
        _effectiveOutputResolution = effective.OutputResolution;
        var odeRootChanged = !string.Equals(
            previousOdeRoot,
            _settings.OdeRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (_machine is not null && odeRootChanged)
        {
            FiveDoMachine machineForOde = _machine;
            string? odeRoot = _settings.TryResolveOdeRoot(out string resolvedOdeRoot)
                ? resolvedOdeRoot
                : null;
            _runner?.Invoke(() => machineForOde.Cdrom.OdeRoot = odeRoot);
            if (odeRoot is null && !string.IsNullOrWhiteSpace(_settings.OdeRoot))
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "The configured ODE virtual disc root is not available: {Root}.",
                    _settings.OdeRoot);
                ShowOsd("ODE root is unavailable; ODE is disabled.", OsdSeverity.Warning);
            }
            else
            {
                ShowOsd(
                    odeRoot is null ? "ODE virtual disc root disabled." : "ODE virtual disc root updated.",
                    OsdSeverity.Success);
            }
        }

        UpdateOdeMenu();
        if (_runner is not null)
        {
            _runner.InputPlayer = _settings.InputDisplayPlayer;
        }

        if (!string.Equals(
                previousLibraryMetadataPath,
                _settings.ResolveLibraryMetadataPath(),
                StringComparison.OrdinalIgnoreCase))
        {
            _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
            RefreshLibraryDecorations();
        }

        if (string.IsNullOrWhiteSpace(_gameId))
        {
            _settings.ApplyInputDevices(_input);
        }
        else
        {
            effective.ApplyInputDevices(_input, _gameId);
        }

        if (_settings.HideLightgunCrosshair)
        {
            LightgunOverlay.IsVisible = false;
        }

        if (!string.Equals(
                previousInputDevices,
                string.Join(",", effective.ResolveInputDevices(_gameId)),
                StringComparison.Ordinal))
        {
            _runner?.ResetRewind();
        }

        RendererSettings presentationSettings = effective.ToRendererSettings(_gameId);
        Video.Settings = presentationSettings;
        Direct3DVideo.Settings = presentationSettings;
        VulkanVideo.Settings = presentationSettings;
        if (_presentation.CpuRenderer is not null)
        {
            _presentation.CpuRenderer.Settings = presentationSettings;
        }

        ApplyFieldHandling(effective.Deinterlace);

        if (_runner is not null)
        {
            _runner.FrameSkip = _capture.IsGifRecording || _capture.IsMp4Recording
                ? FrameSkipMode.Off
                : _settings.FrameSkip;
            ApplyLatencySettings(effective);
        }

        ApplyDisplayRefreshRate();

        OverlayPanel.IsVisible = _settings.ShowOverlay;
        OverlayMenuItem.IsChecked = _settings.ShowOverlay;
        ApplyOverlaySettings();
        InputDisplayPanel.IsVisible = _settings.ShowInputDisplay;
        InputDisplayMenuItem.IsChecked = _settings.ShowInputDisplay;
        ApplyOsdSettings();
        ApplyVideoPresentationSettings();
        UpdateRendererText();

        ApplyAudioSettings();
        if (ResolveRendererKind() != _presentation.RendererKind)
        {
            ApplyRendererSelection();
        }
        else
        {
            RequestActiveRendererRedraw();
        }

        HighResMenuItem.IsChecked = effective.HighResolution;
        UpdateEmulationHeader();

        var biosSettingsChanged =
            !string.Equals(previousBiosPath, effective.BiosPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBios2Path, effective.Bios2Path, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBiosFolder, effective.BiosFolder, StringComparison.OrdinalIgnoreCase)
            || previousAutoBios != effective.AutoBios
            || previousAllowUnsignedDiscs != effective.AllowUnsignedDiscs
            || !string.Equals(previousEffective.GetBiosOverride(_gameId), effective.GetBiosOverride(_gameId), StringComparison.OrdinalIgnoreCase);
        var nvramSettingsChanged =
            effective.NvramStorageMode != _nvramMode
            || effective.NvramVersion != _nvramVersion
            || !string.Equals(effective.NvramDirectory, _nvramDirectory, StringComparison.OrdinalIgnoreCase);
        if (_machine is not null
            && (biosSettingsChanged
                || nvramSettingsChanged
                || effective.ResolveFixMode(_gameId) != _machine.Compatibility.FixMode
                || effective.HighResolution != _machine.Tuning.HighResolution
                || effective.TrueHighResolution != _machine.Tuning.TrueHighResolution
                || effective.ArmTiming != _machine.Tuning.ArmTiming
                || effective.ClioTimers != _machine.Tuning.ClioTimers
                || effective.CelTiming != _machine.Tuning.CelTiming
                || effective.CdromTiming != _machine.Tuning.CdromTiming
                || effective.CdSpeed != _machine.Tuning.CdSpeed
                || effective.MemoryConfiguration != _machine.Tuning.MemoryConfiguration
                || effective.RandomSeed != _machine.Tuning.RandomSeed
                || effective.OperaDipir != _machine.Tuning.OperaDipir
                || effective.OperaSoftReset != _machine.Tuning.OperaSoftReset
                || effective.SwiHle != _machine.Tuning.SwiHle
                || effective.CpuBackend != _machine.Tuning.CpuBackend))
        {
            RecreateMachine();
            ShowOsd("Settings saved; machine restarted.", OsdSeverity.Success);
            return;
        }

        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            int clock = effective.ResolveArmClock();
            if (clock != machine.Tuning.ArmClock)
            {
                if (_runner is not null)
                {
                    _runner.Invoke(() => machine.SetArmClock(clock));
                }
                else
                {
                    machine.SetArmClock(clock);
                }

                _runner?.ResetRewind();
                _logger.ForCategory(LogCategory.Host).Information(
                    "CPU clock changed live to {Clock} Hz ({Multiplier:0.###}x); no machine restart.",
                    clock,
                    effective.CpuClockMultiplier);
            }
        }

        if (_machine is null && nvramSettingsChanged)
        {
            ReplaceNvramStore(_gameId.Length > 0 ? _gameId : null);
        }

        if (!string.Equals(
                previousCheatsDirectory,
                _settings.ResolveCheatsDirectory(),
                StringComparison.OrdinalIgnoreCase))
        {
            ReloadCheats();
        }

        StatusText.Text = "Settings saved.";
        ShowOsd("Settings saved.", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.Host).Information("Settings saved.");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnBiosNvramManagerAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowBiosNvramManagerAsync, "showing the BIOS/NVRAM manager");
    }

    private async Task ShowBiosNvramManagerAsync()
    {
        var wasRunning = _gameSession.IsRunning;
        if (wasRunning)
        {
            // NVRAM reset/delete must not race the running store's next flush.
            PauseEmulation(showLibrary: false);
        }

        var previousBiosPath = _settings.BiosPath;
        var previousBios2Path = _settings.Bios2Path;
        var previousBiosFolder = _settings.BiosFolder;
        var previousBiosOverride = _settings.GetBiosOverride(_gameId);
        var previousNvramMode = _settings.NvramStorageMode;
        var previousNvramVersion = _settings.NvramVersion;
        var previousNvramDirectory = _settings.NvramDirectory;

        var window = new BiosNvramManagerWindow(_settings, _gameId, _gameName);
        await window.ShowDialog<bool>(this).ConfigureAwait(true);
        var settingsChanged = window.SettingsChanged;
        var nvramFilesChanged = window.NvramFilesChanged;
        if (!settingsChanged && !nvramFilesChanged)
        {
            if (wasRunning)
            {
                StartEmulation(showGameView: false);
            }

            return;
        }

        if (settingsChanged)
        {
            SettingsPersistence.Save(_settings);
        }

        var biosChanged =
            !string.Equals(previousBiosPath, _settings.BiosPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBios2Path, _settings.Bios2Path, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBiosFolder, _settings.BiosFolder, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBiosOverride, _settings.GetBiosOverride(_gameId), StringComparison.OrdinalIgnoreCase);
        var nvramChanged =
            previousNvramMode != _settings.NvramStorageMode
            || previousNvramVersion != _settings.NvramVersion
            || !string.Equals(previousNvramDirectory, _settings.NvramDirectory, StringComparison.OrdinalIgnoreCase);

        if (_machine is not null && (biosChanged || nvramChanged || nvramFilesChanged))
        {
            // A reset/delete/import must not be overwritten by the machine's old
            // in-memory NVRAM, so skip the pre-recreate flush in that case.
            RecreateMachine(flushNvram: !nvramFilesChanged);
            return;
        }

        if (_machine is null && (nvramChanged || nvramFilesChanged))
        {
            ReplaceNvramStore(_gameId.Length > 0 ? _gameId : null);
        }

        StatusText.Text = nvramFilesChanged
            ? "NVRAM image changed; the next game start uses the new data."
            : "BIOS and NVRAM settings saved.";
        _logger.ForCategory(LogCategory.Host).Information(
            "BIOS/NVRAM manager closed (settings={Settings}, nvramFiles={NvramFiles}).",
            settingsChanged,
            nvramFilesChanged);
        if (wasRunning)
        {
            StartEmulation(showGameView: false);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnSaveSlotsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowSaveSlotsAsync, "showing save slots");
    }

    private async Task ShowSaveSlotsAsync()
    {
        bool allSlots = string.IsNullOrWhiteSpace(_gameId);
        bool allowLoad = !allSlots && !IsRetroAchievementsHardcore;
        var window = new SaveSlotsWindow(
            _saveState.Slots,
            slot =>
            {
                if (_machine is null)
                {
                    return null;
                }

                try
                {
                    SaveStateSlotInfo? result = null;
                    _runner!.Invoke(() => result = _saveState.Slots.Save(
                        _machine,
                        _gameId,
                        _gameName,
                        slot,
                        retroAchievementsState: _achievements?.ExportProgress(),
                        patchSetHash: _patchSetHash));
                    return result;
                }
                catch (Exception exception) when (exception is InvalidStateException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or ArgumentException
                    or NotSupportedException
                    or InvalidOperationException)
                {
                    StatusText.Text = $"State could not be saved: {exception.Message}";
                    ShowOsd($"State save failed: {exception.Message}", OsdSeverity.Warning);
                    _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                        exception,
                        "Save-slots dialog save to slot {Slot} failed.",
                        slot + 1);
                    throw;
                }
            },
            slot =>
            {
                if (_machine is null)
                {
                    return "Load a BIOS and disc before loading.";
                }

                if (!allowLoad)
                {
                    return "Loading save states is disabled in RetroAchievements hardcore mode.";
                }

                try
                {
                    _runner!.Invoke(() =>
                    {
                        _saveState.Slots.LoadWithProgress(
                            _machine,
                            slot,
                            _gameId,
                            out byte[]? achievementsProgress,
                            _patchSetHash);
                        _capture.InputRecorder?.ResetTimeline(_machine.FramesExecuted);
                        _input.Reset();
                        if (achievementsProgress is null
                            || _achievements?.ImportProgress(achievementsProgress) != true)
                        {
                            _achievements?.ResetRuntime();
                        }
                    });
                    ResetFrameInterpolation();
                    RefreshOverscanSettings();
                    _presentation.Frames.ResetAutoCrop();
                    _presentation.Frames.InvalidateGeometry();
                    return null;
                }
                catch (Exception exception) when (exception is InvalidStateException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or ArgumentException
                    or NotSupportedException
                    or InvalidOperationException)
                {
                    StatusText.Text = $"State could not be loaded: {exception.Message}";
                    ShowOsd($"State load failed: {exception.Message}", OsdSeverity.Warning);
                    _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                        exception,
                        "Save-slots dialog load from slot {Slot} failed.",
                        slot + 1);
                    return exception.Message;
                }
            },
            slot => _saveState.Slots.Delete(slot),
            allowLoad,
            _gameId,
            allSlots
                ? () => SaveStateLayout
                    .ListAllSlots(_settings.SaveDirectory, _settings.SaveSlotCount)
                    .Where(slot => slot.Exists)
                    .ToArray()
                : null,
            allSlots ? UpdateSaveSlotDetails : null,
            allSlots ? DeleteSaveSlot : null);
        await window.ShowDialog(this).ConfigureAwait(true);
        PersistSlot();
        UpdateSlotText();
    }

    private SaveStateSlotInfo UpdateSaveSlotDetails(
        SaveStateSlotInfo info,
        string? name,
        string? notes)
    {
        string directory = Path.GetDirectoryName(info.StatePath)
            ?? throw new IOException("The save-state path has no directory.");
        var manager = new SaveStateSlotManager(directory, _settings.SaveSlotCount);
        return manager.UpdateMetadata(info.Slot, name, notes);
    }

    private void DeleteSaveSlot(SaveStateSlotInfo info)
    {
        string directory = Path.GetDirectoryName(info.StatePath)
            ?? throw new IOException("The save-state path has no directory.");
        var manager = new SaveStateSlotManager(directory, _settings.SaveSlotCount);
        _ = manager.Delete(info.Slot);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnInputBindingsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowInputBindingsAsync, "showing input bindings");
    }

    private async Task ShowInputBindingsAsync()
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop netplay before changing input bindings.", OsdSeverity.Warning);
            return;
        }

        InputProfile current = _settings.ResolveInputProfile(_gameId);
        var window = new InputBindingsWindow(
            current,
            ReadGamepadPreview,
            _gameId,
            _gameName,
            useForGame: _settings.GetInputProfile(_gameId) is not null,
            gamepadDevices: ReadGamepadDevices);
        var profile = await window.ShowDialog<InputProfile?>(this).ConfigureAwait(true);
        if (profile is null)
        {
            return;
        }

        if (window.UseForGame && !string.IsNullOrWhiteSpace(_gameId))
        {
            _settings.SetInputProfile(_gameId, profile);
        }
        else
        {
            _settings.Input = profile;
            if (!string.IsNullOrWhiteSpace(_gameId))
            {
                _settings.SetInputProfile(_gameId, null);
            }
        }

        SettingsPersistence.Save(_settings);
        StopMovie(save: true);
        _inputProfile = _settings.ResolveInputProfile(_gameId);
        _gamepad?.UpdateProfile(_inputProfile);
        _input = CreateInputManager();
        _settings.CreateEffectiveForGame(_gameId).ApplyInputDevices(_input, _gameId);
        if (_machine is not null)
        {
            SetPbusSource(_input);
        }

        ApplyLatencySettings(_settings.CreateEffectiveForGame(_gameId));
        var conflicts = _inputProfile.FindConflicts();
        StatusText.Text = conflicts.Count == 0
            ? window.UseForGame
                ? "Per-game input bindings saved."
                : "Input bindings saved."
            : $"Input bindings saved with {conflicts.Count} conflict(s).";
        _logger.ForCategory(LogCategory.Input).Information(
            "Input bindings saved ({Conflicts} conflict(s), per-game={PerGame}); {Gamepads} gamepad(s).",
            conflicts.Count,
            window.UseForGame,
            _gamepad?.ConnectedControllers ?? 0);
    }

    private GamepadState ReadGamepadPreview()
    {
        // The emulation thread polls the shared backend while a game is running. Outside
        // a session (or before the first frame) the UI owns the poll so the binding
        // editor still shows live controller state.
        if (_gamepad is null)
        {
            return GamepadState.Empty;
        }

        if (!_gameSession.IsRunning)
        {
            _gamepad.Poll();
        }

        return _gamepad.GetRawState(0);
    }

    private IReadOnlyList<GamepadDeviceSnapshot> ReadGamepadDevices()
    {
        if (_gamepad is null)
        {
            return [];
        }

        if (!_gameSession.IsRunning)
        {
            _gamepad.Poll();
        }

        return _gamepad.GetDevices();
    }
}
