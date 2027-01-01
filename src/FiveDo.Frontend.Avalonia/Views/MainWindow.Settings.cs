using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Input;
using FiveDo.Storage;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Audio output coordination, high-resolution recreation, OSD settings, RetroAchievements wiring, and the quick menu.
/// </summary>
public partial class MainWindow
{
    private void ApplyAudioSettings()
    {
        AppSettings effective = _settings.CreateEffectiveForGame(_gameId);
        if (_machine is not null)
        {
            _machine.CdAudioVolume = effective.CdAudioVolume;
            _machine.CdAudioMuted = effective.CdAudioMuted;
        }

        _audioController.ApplySettings(effective, _machine is not null, UpdateAudioSink);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnHighResChanged(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        var enabled = HighResMenuItem.IsChecked;
        var changed = false;
        GameProfile? gameProfile = _settings.GetGameProfile(_gameId);
        if (gameProfile?.HighResolution is not null && !string.IsNullOrWhiteSpace(_gameId))
        {
            GameProfile updated = gameProfile.Clone();
            updated.HighResolution = enabled;
            if (!enabled)
            {
                updated.TrueHighResolution = false;
            }

            _settings.SetGameProfile(_gameId, updated);
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(_gameId)
            && _settings.GetGameSettingsOverride(_gameId) is { } gameOverride
            && (gameOverride.HighResolution is not null || gameOverride.TrueHighResolution is not null))
        {
            GameSettingsOverride updatedOverride = gameOverride.Clone();
            if (updatedOverride.HighResolution is not null)
            {
                updatedOverride.HighResolution = enabled;
            }

            if (!enabled && updatedOverride.TrueHighResolution is true)
            {
                updatedOverride.TrueHighResolution = false;
            }

            _settings.SetGameSettingsOverride(_gameId, updatedOverride);
            changed = true;
        }

        if (_settings.HighResolution != enabled
            || (!enabled && _settings.TrueHighResolution))
        {
            _settings.HighResolution = enabled;
            if (!enabled)
            {
                _settings.TrueHighResolution = false;
            }

            changed = true;
        }

        if (!changed)
        {
            return;
        }

        SettingsPersistence.Save(_settings);
        if (enabled)
        {
            _logger.ForCategory(LogCategory.Video).Information("High-resolution mode enabled.");
        }
        else
        {
            _logger.ForCategory(LogCategory.Video).Information("High-resolution mode disabled.");
        }
        if (_machine is null)
        {
            StatusText.Text = enabled
                ? "High-resolution mode enabled for the next game."
                : "High-resolution mode disabled.";
            return;
        }

        RecreateMachine();
    }

    private void RecreateMachine(bool flushNvram = true)
    {
        StopInputRecording(save: true);
        StopAudioRecording();
        StopGifRecording();
        StopMp4Recording();
        StopMovie(save: true);
        if (flushNvram)
        {
            FlushNvram();
        }
        var discPath = _settings.DiscPath;
        GameRecord? record = _gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(_gameId);
        ResolvedBios resolved = BiosResolver.Resolve(_settings.CreateEffectiveForGame(_gameId), _gameId, record, discPath);
        if (!resolved.HasPrimary || !File.Exists(resolved.PrimaryPath))
        {
            StatusText.Text = $"Reload the BIOS to apply the emulation mode: {resolved.Reason}";
            return;
        }

        _gameSession.MarkRebuilding();
        SetPlayState(running: false);
        if (_runner is not null)
        {
            // Do not dispose the machine or disc while the old core thread can still
            // be using them. StopAndWait keeps the UI warning and leaves everything
            // intact so the operator can retry the setting change.
            if (!_runner.StopAndWait())
            {
                StatusText.Text =
                    "The core thread did not stop; the machine was not restarted.";
                _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                    "Emulation option change could not stop the core thread; the machine was not restarted.");
                return;
            }

            StopGdbStub();
            _runner.Dispose();
            _runner = null;
        }

        _achievements?.Dispose();
        _achievements = null;
        _machine = null;
        _disc?.Dispose();
        _disc = null;
        _biosLoaded = false;
        _biosMd5 = string.Empty;
        _bios2Md5 = string.Empty;
        _biosSelectionReason = string.Empty;
        OpenBiosPath(resolved.PrimaryPath!, resolved.SecondaryPath, persist: false, resolved.Reason);
        if (!string.IsNullOrWhiteSpace(discPath) && File.Exists(discPath))
        {
            OpenDiscPath(discPath);
        }

        ShowLibraryView();
        StatusText.Text = "Emulation options changed; machine restarted.";
    }

    private void ApplyOsdSettings()
    {
        OsdOptions options;
        try
        {
            options = _settings.ToOsdOptions();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Invalid OSD settings; using defaults.");
            options = new OsdOptions();
        }

        OsdList.IsVisible = options.Enabled;
        OsdList.Opacity = options.Opacity;
        OsdList.HorizontalAlignment = options.Position switch
        {
            OsdPosition.TopLeft or OsdPosition.BottomLeft => global::Avalonia.Layout.HorizontalAlignment.Left,
            OsdPosition.TopCenter or OsdPosition.BottomCenter => global::Avalonia.Layout.HorizontalAlignment.Center,
            _ => global::Avalonia.Layout.HorizontalAlignment.Right,
        };
        OsdList.VerticalAlignment = options.Position is OsdPosition.TopLeft
            or OsdPosition.TopCenter
            or OsdPosition.TopRight
            ? global::Avalonia.Layout.VerticalAlignment.Top
            : global::Avalonia.Layout.VerticalAlignment.Bottom;
        _osdOverlay.ApplySettings(
            TimeSpan.FromMilliseconds(options.DurationMilliseconds),
            options.Enabled);
    }

    private RetroAchievementsService CreateAchievementsService(IAchievementMemory memory) =>
        new(
            memory,
            _settings.CreateRetroAchievementsSettings(),
            pendingUnlockPath: Path.Combine(
                AppSettingsStore.DefaultDirectory,
                "retroachievements-pending.json"),
            pendingLeaderboardPath: Path.Combine(
                AppSettingsStore.DefaultDirectory,
                "retroachievements-leaderboard-pending.json"),
            logger: _logger);

    private void OnRetroAchievementsLogin()
    {
        if (_achievements is null)
        {
            return;
        }

        _settings.ApplyRetroAchievementsSettings(_achievements.Settings);
        _ = SettingsPersistence.Save(_settings);
        _logger.ForCategory(LogCategory.Host).Information(
            "RetroAchievements login succeeded.");

        if (_settings.RetroAchievementsEnabled
            && _settings.RetroAchievementsHardcore
            && _disc is not null
            && _machine is not null
            && _runner is not null)
        {
            RetroAchievementsService achievements = _achievements;
            _runner.Invoke(() =>
            {
                _machine.Reset();
                achievements.ResetRuntime();
            });

            // Login may have opened a session before the reset. Restart it now so the
            // hardcore session begins from the reset game state.
            RetroAchievementsState state = achievements.State;
            if (!string.IsNullOrWhiteSpace(state.GameHash))
            {
                achievements.BeginGame(state.GameHash, state.GameTitle);
            }

            StatusText.Text = "RetroAchievements hardcore session started: game reset.";
            ShowOsd("Hardcore session started. The game was reset.", OsdSeverity.Warning);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRetroAchievementsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowRetroAchievementsAsync, "showing RetroAchievements");
    }

    private async Task ShowRetroAchievementsAsync()
    {
        if (_achievements is null)
        {
            _achievements = CreateAchievementsService(new ZeroAchievementMemory());
        }

        var window = new RetroAchievementsWindow(
            _achievements,
            _settings.CreateRetroAchievementsSettings(),
            settings => ApplyRetroAchievementsSettings(settings),
            SaveRetroAchievementsWebApiKey);

        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void SaveRetroAchievementsWebApiKey(string webApiKey)
    {
        _settings.RetroAchievementsWebApiKey = webApiKey;
        if (!SettingsPersistence.Save(_settings))
        {
            StatusText.Text = "The RetroAchievements web API key could not be saved securely.";
        }
    }

    private void ApplyRetroAchievementsSettings(RetroAchievementsSettings settings, bool save = true)
    {
        bool wasEffectiveHardcore = _achievements is { } service
            && service.State.Enabled
            && service.State.Hardcore;
        bool enteringHardcore = !wasEffectiveHardcore && settings.Enabled && settings.Hardcore;
        if (enteringHardcore && !string.IsNullOrEmpty(_patchSetHash))
        {
            settings.Hardcore = false;
            enteringHardcore = false;
            ShowOsd(
                "Hardcore is unavailable while game patches are active; staying casual.",
                OsdSeverity.Warning);
        }

        // Switching casual -> hardcore must reset the game before the hardcore
        // session starts. Doing it after ApplySettings would briefly evaluate the
        // pre-reset game as hardcore.
        if (enteringHardcore)
        {
            EnterRetroAchievementsHardcore();
        }

        _settings.ApplyRetroAchievementsSettings(settings);
        _achievements?.ApplySettings(settings);
        SyncInputAssists(showNotice: true);
        UpdateAutoSaveMenu();

        if (save && !SettingsPersistence.Save(_settings))
        {
            StatusText.Text = "RetroAchievements settings could not be saved; check the data folder permissions.";
        }
    }

    private void EnterRetroAchievementsHardcore()
    {
        // Hardcore compliance forbids TAS/recorded-input playback and requires a full
        // game reset when switching from casual to hardcore mid-session.
        StopInputRecording(save: true);
        StopMovie(save: true);
        CancelFastForward();
        if (_runner is not null)
        {
            _runner.SlowMotionFactor = 1;
        }

        UpdateSlowMotionUi();

        if (_disc is not null && _machine is not null && _runner is not null)
        {
            _runner.Invoke(() =>
            {
                _machine.Reset();
                _achievements?.ResetRuntime();
            });
            StatusText.Text = "RetroAchievements hardcore enabled: game reset.";
            ShowOsd("Hardcore enabled. The game was reset.", OsdSeverity.Warning);
            return;
        }

        StatusText.Text = "RetroAchievements hardcore enabled.";
        ShowOsd("Hardcore mode enabled.", OsdSeverity.Warning);
    }

    private void OnRetroAchievementsNotification(AchievementNotification notification)
    {
        if (!_settings.RetroAchievementsEnabled)
        {
            return;
        }

        bool show = notification.Kind switch
        {
            AchievementNotificationKind.AchievementUnlocked => _settings.RetroAchievementsShowNotifications,
            AchievementNotificationKind.AchievementProgress => _settings.RetroAchievementsShowProgressNotifications,
            AchievementNotificationKind.GameIdentified => _settings.RetroAchievementsShowNotifications && !_retroAchievementsGameNotified,
            AchievementNotificationKind.GameNotIdentified => _settings.RetroAchievementsShowNotifications,
            AchievementNotificationKind.LeaderboardStarted or
                AchievementNotificationKind.LeaderboardCanceled or
                AchievementNotificationKind.LeaderboardSubmitted => _settings.RetroAchievementsShowLeaderboardNotifications,
            AchievementNotificationKind.Error => true,
            _ => false,
        };

        if (notification.Kind == AchievementNotificationKind.GameIdentified)
        {
            _retroAchievementsGameNotified = true;
        }

        if (ShouldCaptureAchievementScreenshot(
                notification,
                _settings.RetroAchievementsScreenshotOnUnlock)
            && _machine is not null)
        {
            CaptureScreenshot($"achievement-{notification.AchievementId}", quiet: true);
        }

        if (ShouldShowAchievementOverlay(
                notification,
                _settings.RetroAchievementsShowNotifications))
        {
            ShowAchievementUnlock(notification);
            return;
        }

        if (!show)
        {
            return;
        }

        string text = notification.Kind switch
        {
            AchievementNotificationKind.AchievementUnlocked =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Achievement unlocked: {notification.Title} ({notification.Points} pts)"),
            AchievementNotificationKind.AchievementProgress =>
                $"{notification.Title}: {notification.Message}",
            AchievementNotificationKind.LeaderboardStarted =>
                $"Leaderboard: {notification.Title} started.",
            AchievementNotificationKind.LeaderboardCanceled =>
                $"Leaderboard: {notification.Title} canceled.",
            AchievementNotificationKind.LeaderboardSubmitted =>
                $"Leaderboard: {notification.Message}",
            AchievementNotificationKind.GameIdentified when notification.Hardcore =>
                $"{notification.Message} Hardcore mode active.",
            _ => notification.Message,
        };

        OsdSeverity severity = notification.Kind switch
        {
            AchievementNotificationKind.AchievementUnlocked => OsdSeverity.Success,
            AchievementNotificationKind.GameIdentified => OsdSeverity.Success,
            AchievementNotificationKind.Error => OsdSeverity.Warning,
            AchievementNotificationKind.GameNotIdentified => OsdSeverity.Warning,
            _ => OsdSeverity.Info,
        };

        ShowOsd(text, severity, notification.BadgeUrl);
    }

    /// <summary>Returns whether an unlock should write a tagged screenshot.</summary>
    /// <param name="notification">Achievement notification.</param>
    /// <param name="enabled">Whether the persisted option is enabled.</param>
    /// <returns><see langword="true"/> for an enabled achievement unlock.</returns>
    internal static bool ShouldCaptureAchievementScreenshot(
        AchievementNotification notification,
        bool enabled)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return enabled && notification.Kind == AchievementNotificationKind.AchievementUnlocked;
    }

    /// <summary>Returns whether an unlock should show the in-game badge overlay.</summary>
    /// <param name="notification">Achievement notification.</param>
    /// <param name="notificationsEnabled">Whether unlock notifications are enabled.</param>
    /// <returns><see langword="true"/> for an enabled achievement unlock.</returns>
    internal static bool ShouldShowAchievementOverlay(
        AchievementNotification notification,
        bool notificationsEnabled)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return notificationsEnabled
            && notification.Kind == AchievementNotificationKind.AchievementUnlocked;
    }

    private void ShowAchievementUnlock(AchievementNotification notification)
    {
        AchievementUnlockBadge.Url = notification.BadgeUrl;
        AchievementUnlockTitle.Text = notification.Title;
        AchievementUnlockPoints.Text = notification.Points > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{notification.Points} points")
            : "Unofficial";
        AchievementUnlockPanel.IsVisible = true;
        if (_achievementUnlockTimer is null)
        {
            _achievementUnlockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _achievementUnlockTimer.Tick += (_, _) =>
            {
                _achievementUnlockTimer?.Stop();
                AchievementUnlockPanel.IsVisible = false;
                AchievementUnlockBadge.Url = null;
            };
        }

        _achievementUnlockTimer.Stop();
        _achievementUnlockTimer.Start();
    }

    private void OnRetroAchievementsStateChanged(RetroAchievementsState state)
    {
        SyncInputAssists(showNotice: true);
        if (RetroAchievementsText is null)
        {
            return;
        }

        if (!state.Enabled)
        {
            RetroAchievementsText.Text = string.Empty;
            ToolTip.SetTip(RetroAchievementsText, "RetroAchievements is disabled.");
            return;
        }

        if (!state.LoggedIn)
        {
            RetroAchievementsText.Text = "RA: signed out";
            ToolTip.SetTip(RetroAchievementsText, "Sign in from Configuration > RetroAchievements.");
            return;
        }

        if (state.GameLoaded)
        {
            string mode = state.Hardcore
                ? RetroAchievementsCompliance.HardcoreApproved ? " hardcore" : " hardcore (pending)"
                : " softcore";
            string pending = state.PendingUnlocks + state.PendingLeaderboardScores > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $" · {state.PendingUnlocks + state.PendingLeaderboardScores} pending")
                : string.Empty;
            RetroAchievementsText.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"RA{mode}: {state.UnlockedAchievements}/{state.TotalAchievements} · {state.UnlockedPoints}/{state.TotalPoints} pts{pending}");
        }
        else
        {
            string mode = state.Hardcore
                ? RetroAchievementsCompliance.HardcoreApproved ? " hardcore" : " hardcore (pending)"
                : string.Empty;
            string pending = state.PendingUnlocks + state.PendingLeaderboardScores > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $" · {state.PendingUnlocks + state.PendingLeaderboardScores} pending")
                : string.Empty;
            RetroAchievementsText.Text = $"RA{mode}: {state.Username}{pending}";
        }

        ToolTip.SetTip(RetroAchievementsText, string.IsNullOrWhiteSpace(state.RichPresence)
            ? state.Status
            : $"{state.Status}\n{state.RichPresence}");
    }

    private void ShowOsd(
        string text,
        OsdSeverity severity = OsdSeverity.Info,
        string? badgeUrl = null)
    {
        _ = _osdOverlay.Show(text, severity, badgeUrl);
    }

    private void ToggleQuickMenu()
    {
        if (_quickMenuOpen)
        {
            CloseQuickMenu();
            return;
        }

        if (!_settings.QuickMenuEnabled)
        {
            StatusText.Text = "The quick menu is disabled in Settings.";
            ShowOsd("The quick menu is disabled in Settings.", OsdSeverity.Warning);
            return;
        }

        if (!EmulationView.IsVisible || _machine is null)
        {
            StatusText.Text = "Boot a disc before opening the quick menu.";
            ShowOsd("Boot a disc before opening the quick menu.", OsdSeverity.Warning);
            return;
        }

        _quickMenuOpen = true;
        _escapeQuit.Disarm();
        _quickMenuResumeAfterClose = _gameSession.IsRunning;
        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
        }

        UpdateQuickMenuState();
        QuickMenuPanel.IsVisible = true;
        _input.Keyboard.Reset();
        QuickMenuResumeButton.Focus();
    }

    private void CloseQuickMenu(bool resume = true)
    {
        if (!_quickMenuOpen)
        {
            return;
        }

        _quickMenuOpen = false;
        QuickMenuPanel.IsVisible = false;
        var shouldResume = resume
            && _quickMenuResumeAfterClose
            && _machine is not null
            && (_biosLoaded || _capture.IsMoviePlayback);
        _quickMenuResumeAfterClose = false;
        if (shouldResume)
        {
            StartEmulation(showGameView: false);
        }
    }

    private void UpdateQuickMenuState()
    {
        var multiplier = 4;
        try
        {
            multiplier = _settings.ResolveFastForwardMultiplier();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            // A hand-edited settings file can carry an invalid multiplier; the quick
            // menu still opens and StartFastForward falls back to the same value.
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "Fast-forward multiplier in settings is invalid; using the default.");
        }

        QuickMenuResumeButton.Content = _gameSession.IsRunning ? "Pause" : "Resume";
        QuickMenuFastForwardButton.Content = _inputController.IsFastForwardHeld
            ? "Stop Fast-Forward"
            : $"Fast-Forward ({multiplier}x)";
        UpdateSlowMotionUi();
        InputDeviceType gamegun = _input.Devices.GetDevice(
            Math.Clamp(_gamegunPort, 0, PbusEncoder.MaxPorts - 1));
        QuickMenuGamegunButton.Content =
            gamegun is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun
                ? "Disconnect Gamegun"
                : "Connect Gamegun";
        QuickMenuSubtitleText.Text = _machine is null
            ? "No machine loaded."
            : $"{_gameName} · frame {_machine.FramesExecuted} · slot {_saveState.CurrentSlot + 1}";
    }

    private void MoveQuickMenuFocus(int delta)
    {
        var focused = FocusManager.GetFocusedElement() as Button;
        var index = focused is null ? -1 : Array.IndexOf(_quickMenuButtons, focused);
        if (index < 0)
        {
            index = 0;
        }
        else
        {
            index = (index + delta + _quickMenuButtons.Length) % _quickMenuButtons.Length;
        }

        _quickMenuButtons[index].Focus();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuResume(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
            CloseQuickMenu(resume: false);
            ShowOsd("Emulation paused.");
            return;
        }

        CloseQuickMenu(resume: false);
        StartEmulation(showGameView: false);
        ShowOsd("Emulation resumed.");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuSave(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        SaveStateToCurrentSlot();
        CloseQuickMenu();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuLoad(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        LoadStateFromCurrentSlot();
        CloseQuickMenu();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuRewind(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu();
        RewindSeconds(1);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuFastForward(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu();
        if (!_gameSession.IsRunning)
        {
            StartEmulation(showGameView: false);
        }

        StartFastForward();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuSlowMotion(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu();
        if (!_gameSession.IsRunning)
        {
            StartEmulation(showGameView: false);
        }

        CycleSlowMotion();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuGamegun(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        ToggleGamegun();
        CloseQuickMenu();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuScreenshot(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CaptureScreenshot();
        CloseQuickMenu();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuReset(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        ResetMachine();
        CloseQuickMenu();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuCheats(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu(resume: false);
        AsyncEvent.Run(ShowCheatsAsync, "showing cheats");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuSettings(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu(resume: false);
        AsyncEvent.Run(ShowSettingsAsync, "showing settings");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuStop(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu(resume: false);
        AsyncEvent.Run(() => StopEmulationAsync(), "stopping emulation");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnQuickMenuClose(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CloseQuickMenu();
    }
}
