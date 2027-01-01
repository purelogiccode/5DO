using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Localization;
using FiveDo.Machine;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Emulation start, pause, stop, reset, rewind, slow motion, and fast-forward controls.
/// </summary>
public partial class MainWindow
{
    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnPlayPause(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        TogglePlayPause();
    }

    private void TogglePlayPause()
    {
        _focusPause.Clear();
        if (IsM2Active)
        {
            ToggleM2PlayPause();
            return;
        }

        if (_netplay is not null)
        {
            ShowOsd("Stop the netplay session before pausing.", OsdSeverity.Warning);
            return;
        }

        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
        }
        else
        {
            StartEmulation(showGameView: true);
        }
    }

    private void StartEmulation(bool showGameView)
    {
        bool started = _gameSession.Start(new GameSessionStartContext
        {
            BiosLoaded = _biosLoaded,
            MoviePlaybackActive = _capture.IsMoviePlayback,
            HasMachine = _machine is not null,
            HasRunner = _runner is not null,
            RunnerIsRunning = _runner?.IsRunning == true,
            ShowGameView = showGameView,
            HasDiscPath = !string.IsNullOrWhiteSpace(_settings.DiscPath),
            ClearFocusAndEscape = () =>
            {
                _focusPause.Clear();
                _escapeQuit.Disarm();
            },
            SyncInputAssists = () => SyncInputAssists(showNotice: true),
            ResetGamepadHotkeys = () => _gamepad?.ResetHotkeyState(),
            ResetIpcFault = () => _ipcFaulted = false,
            ShowLoadingOverlay = ShowLoadingOverlay,
            MarkAutoSaveIntervalStart = () => _saveState.MarkAutoSaveIntervalStart(DateTimeOffset.UtcNow),
            ApplyGdbStubSettings = ApplyGdbStubSettings,
            ResumeRunner = () => _runner!.Resume(),
            StartRunner = () => _runner!.Start(),
            LogEmulationStarted = () => _logger.ForCategory(LogCategory.Host).Information("Emulation started."),
            ResetRuntimeCounters = () =>
            {
                _overlayController.ResetCadence();
                ResetOverlayStatistics();
            },
            StartPlaytime = () => _playtime.Start(_gameId, _settings.DiscPath),
            SetPlayState = SetPlayState,
            ApplyDisplayRefreshRate = ApplyDisplayRefreshRate,
            ShowEmulationView = ShowEmulationView,
            RequestRedraw = () =>
            {
                if (_presentation.RendererKind == VideoRendererKind.OpenGl)
                {
                    Video.RequestRedraw();
                }
                else if (_presentation.Direct3DPresenter)
                {
                    Direct3DVideo.RequestRedraw();
                }
                else if (_presentation.VulkanPresenter)
                {
                    VulkanVideo.RequestRedraw();
                }
            },
        });
        if (!started)
        {
            StatusText.Text = "Open a 3DO BIOS before starting emulation.";
            return;
        }

        StatusText.Text = string.IsNullOrWhiteSpace(_gameName)
            ? "Emulation running."
            : $"Running {_gameName}.";
    }

    private void PauseEmulation(bool showLibrary)
    {
        _gameSession.Pause(new GameSessionPauseContext
        {
            ShowLibrary = showLibrary,
            StopGdbStub = StopGdbStub,
            CancelFastForward = CancelFastForward,
            StopDisplayRefresh = StopDisplayRefresh,
            PauseRunner = () => _runner?.Pause(),
            ResetFrameInterpolation = ResetFrameInterpolation,
            StopPlaytime = () => _playtime.Stop(),
            RefreshLibraryDecorations = RefreshLibraryDecorations,
            FlushNvram = FlushNvram,
            WriteAutoSavePause = () => WriteAutoSave("pause"),
            LogEmulationPaused = () => _logger.ForCategory(LogCategory.Host).Information("Emulation paused."),
            SetPlayState = SetPlayState,
            ShowLibraryView = () => ShowLibraryView(),
        });
        StatusText.Text = showLibrary ? "Emulation stopped." : "Emulation paused.";
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnStop(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (IsM2Active)
        {
            StopM2AndShowLibrary();
            return;
        }

        AsyncEvent.Run(() => StopEmulationAsync(), "stopping emulation");
    }

    private async Task StopEmulationAsync(bool preserveEscapeSequence = false)
    {
        bool stopped = await _gameSession.StopAsync(new GameSessionStopContext
        {
            HasNetplay = _netplay is not null,
            StopGdbStub = StopGdbStub,
            StopNetplayAsync = () => StopNetplayAsync(),
            ClearFocusAndEscape = () =>
            {
                _focusPause.Clear();
                if (!preserveEscapeSequence)
                {
                    _escapeQuit.Disarm();
                }
            },
            ResetGamepadHotkeys = () => _gamepad?.ResetHotkeyState(),
            HideLoadingOverlay = HideLoadingOverlay,
            StopAudioRecording = StopAudioRecording,
            StopGifRecording = StopGifRecording,
            StopMp4Recording = StopMp4Recording,
            StopMovie = () => StopMovie(save: true),
            StopInputRecording = () => StopInputRecording(save: true),
            CancelFastForward = CancelFastForward,
            StopRunner = () => _runner?.StopAndWait() != false,
            ClearIpcLastStatus = () => _ipcLastStatus = null,
            StopPlaytime = () => _playtime.Stop(),
            RefreshLibraryDecorations = RefreshLibraryDecorations,
            FlushNvram = FlushNvram,
            ResetMachineAndAchievements = () =>
            {
                _machine?.Memory.ClearRam();
                _machine?.Reset();
                _achievements?.EndGame();
            },
            StopDisplayRefresh = StopDisplayRefresh,
            ResetRuntimeState = () =>
            {
                _overlayController.ResetCadence();
                ResetOverlayStatistics();
                InvalidateMemorySnapshot();
                InvalidateHardwareSnapshot();
            },
            SetPlayState = SetPlayState,
            ShowLibraryView = () => ShowLibraryView(disarmEscape: !preserveEscapeSequence),
            SetStoppedStatus = () => StatusText.Text = preserveEscapeSequence
                ? "Emulation stopped. Press Escape again to close 5DO."
                : "Emulation stopped.",
            LogEmulationStopped = () => _logger.ForCategory(LogCategory.Host).Information("Emulation stopped."),
        }).ConfigureAwait(true);
        if (!stopped)
        {
            _escapeQuit.Disarm();
            StatusText.Text = "The core thread did not stop; try again before resetting the machine.";
            // A slow stop is a handled environmental condition (blocking disc read or
            // audio-driver callback), not an emulator fault.
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                "Emulation stop timed out; the machine was not reset.");
            return;
        }

        if (preserveEscapeSequence)
        {
            ShowOsd("Game stopped. Press Escape again to close 5DO.");
        }
    }

    private void SetPlayState(bool running)
    {
        _displaySleep.SetRunning(running);
        var label = Localizer.Translate(running ? "ui.pause" : "ui.start");
        PlayPauseText.Text = label;
        PlayPauseMenuItem.Header = label;
        HeaderPlayPauseText.Text = label;
        if (this.FindResource(running ? "IconPause" : "IconPlay") is Geometry icon)
        {
            PlayPauseIcon.Data = icon;
            HeaderPlayPauseIcon.Data = icon;
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnReset(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_netplay is not null)
        {
            ShowOsd("Stop the netplay session before resetting.", OsdSeverity.Warning);
            return;
        }

        ResetMachine();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnResetOdeSession(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_machine is null || !_machine.Cdrom.OdeEnabled)
        {
            ShowOsd("ODE is not configured.", OsdSeverity.Warning);
            return;
        }

        FiveDoMachine machine = _machine;
        string? root = machine.Cdrom.OdeRoot;
        if (_runner is not null)
        {
            _runner.Invoke(() => machine.Cdrom.OdeRoot = root);
        }
        else
        {
            machine.Cdrom.OdeRoot = root;
        }

        UpdateOdeMenu();
        StatusText.Text = "ODE session reset.";
        ShowOsd("ODE session reset; save states are available.", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.Storage).Information(
            "ODE session reset at {Root}.",
            root);
    }

    private void UpdateOdeMenu()
    {
        ResetOdeSessionMenuItem.IsEnabled = _machine?.Cdrom.OdeEnabled == true;
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRewind(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_netplay is not null)
        {
            ShowOsd("Rewind is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        RewindSeconds(1);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRewindFrame(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_netplay is not null)
        {
            ShowOsd("Rewind is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        RewindFrames(1);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnFastForward(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_netplay is not null)
        {
            FastForwardMenuItem.IsChecked = false;
            ShowOsd("Fast-forward is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        if (FastForwardMenuItem.IsChecked)
        {
            StartFastForward();
            if (!_inputController.IsFastForwardHeld)
            {
                FastForwardMenuItem.IsChecked = false;
            }
        }
        else
        {
            StopFastForward();
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnSlowMotionHalf(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        SetSlowMotion(SlowMotionHalfMenuItem.IsChecked ? 2 : 1);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnSlowMotionQuarter(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        SetSlowMotion(SlowMotionQuarterMenuItem.IsChecked ? 4 : 1);
    }

    private void SetSlowMotion(int factor)
    {
        if (factor is not (1 or 2 or 4))
        {
            throw new ArgumentOutOfRangeException(
                nameof(factor),
                factor,
                "The slow-motion factor must be 1 (off), 2 (half speed), or 4 (quarter speed).");
        }

        if (_netplay is not null)
        {
            UpdateSlowMotionUi();
            ShowOsd("Slow motion is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        if (_runner is null || _machine is null)
        {
            UpdateSlowMotionUi();
            StatusText.Text = "Open a 3DO BIOS before using slow motion.";
            ShowOsd("Open a 3DO BIOS before using slow motion.", OsdSeverity.Warning);
            return;
        }

        if (factor > 1)
        {
            if (IsHardcoreBlocked("Slow motion"))
            {
                UpdateSlowMotionUi();
                return;
            }

            CancelFastForward();
            if (_capture.IsMp4Recording)
            {
                StopMp4Recording();
                ShowOsd("MP4 recording stopped for slow motion.", OsdSeverity.Warning);
            }
        }

        _runner.SlowMotionFactor = factor;
        UpdateSlowMotionUi();
        bool stretchedAudio = factor == 2
            && _audioController.IsTimeStretchActive;
        switch (factor)
        {
            case 2:
                StatusText.Text = "Slow motion 0.5x.";
                ShowOsd(stretchedAudio
                    ? "Slow motion 0.5x. Audio is time-stretched."
                    : "Slow motion 0.5x. Audio is muted.");
                break;
            case 4:
                StatusText.Text = "Slow motion 0.25x.";
                ShowOsd("Slow motion 0.25x. Audio is muted.");
                break;
            default:
                StatusText.Text = "Slow motion off.";
                ShowOsd("Slow motion off.");
                break;
        }
    }

    private void CycleSlowMotion()
    {
        int current = _runner?.SlowMotionFactor ?? 1;
        SetSlowMotion(current switch
        {
            2 => 4,
            4 => 1,
            _ => 2,
        });
    }

    private void UpdateSlowMotionUi()
    {
        int factor = _runner?.SlowMotionFactor ?? 1;
        if (SlowMotionHalfMenuItem is not null)
        {
            SlowMotionHalfMenuItem.IsChecked = factor == 2;
        }

        if (SlowMotionQuarterMenuItem is not null)
        {
            SlowMotionQuarterMenuItem.IsChecked = factor == 4;
        }

        if (QuickMenuSlowMotionButton is not null)
        {
            QuickMenuSlowMotionButton.Content = factor switch
            {
                2 => "Slow Motion (0.5x)",
                4 => "Slow Motion (0.25x)",
                _ => "Slow Motion",
            };
        }
    }

    private void ResetMachine()
    {
        if (IsM2Active)
        {
            ResetM2Machine();
            return;
        }

        _gameSession.Reset(new GameSessionResetContext
        {
            CancelFastForward = CancelFastForward,
            ResetMachineAndAchievements = () =>
            {
                _runner?.Invoke(() =>
                {
                    _machine?.Reset();
                    _achievements?.ResetRuntime();
                });
            },
            SetResetStatus = () => StatusText.Text = "Reset.",
            ShowResetOsd = () => ShowOsd("Console reset."),
            LogMachineReset = () => _logger.ForCategory(LogCategory.Machine).Information("Machine reset."),
        });
    }
}
