using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Host.Rewind;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Storage;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Machine creation, shared bootstrapping, cheats, rewind options, and latency/region setup.
/// </summary>
public partial class MainWindow
{
    private (int Width, int Height) ResolveOutputSize(int fallbackWidth, int fallbackHeight)
    {
        return OutputResolutionSizes.TryGetSize(
                _effectiveOutputResolution,
                out var width,
                out var height)
            ? (width, height)
            : (fallbackWidth, fallbackHeight);
    }

    private RewindOptions CreateRewindOptions()
    {
        try
        {
            return _settings.ToRewindOptions();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Invalid rewind settings; using the defaults.");
            return RewindOptions.Default;
        }
    }

    private void ApplyCheats()
    {
        if (_machine is not null && !IsRetroAchievementsHardcore)
        {
            _cheats?.Apply(_machine);
        }
    }

    private void ReloadCheats()
    {
        try
        {
            _cheatPath = CheatStore.ResolvePath(_settings.ResolveCheatsDirectory(), _gameId);
            CheatDocument document = CheatStore.Load(_cheatPath, _gameId);
            _cheats = CheatSet.FromDocument(document);
            CheatEntry? invalid = _cheats.Entries.FirstOrDefault(
                entry => entry.Enabled && entry.HasError);
            if (invalid is not null)
            {
                _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                    "Cheat {Name} in {Path} is invalid and will not run: {Error}",
                    invalid.Name,
                    _cheatPath,
                    invalid.Error);
            }

            _logger.ForCategory(LogCategory.Host).Information(
                "Loaded {Count} cheat(s) from {Path}.",
                _cheats.ActiveCount,
                _cheatPath);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            _cheats = new CheatSet();
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Cheat file {Path} could not be loaded.",
                _cheatPath);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnCheatsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowCheatsAsync, "showing cheats");
    }

    private async Task ShowCheatsAsync()
    {
        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Cheats are disabled in RetroAchievements hardcore mode.";
            ShowOsd("Cheats are disabled in RetroAchievements hardcore mode.", OsdSeverity.Warning);
            return;
        }

        if (_machine is null || _cheats is null)
        {
            StatusText.Text = "Open a BIOS and disc before editing cheats.";
            return;
        }

        ReloadCheats();
        var window = new CheatsWindow(
            _gameId,
            _gameName,
            _cheatPath,
            CheatDocument.FromSet(_gameId, _cheats),
            () =>
            {
                ReloadCheats();
                _runner?.ResetRewind();
            },
            SnapshotRam);
        await window.ShowDialog(this).ConfigureAwait(true);
        ReloadCheats();
        StatusText.Text = $"Cheats: {_cheats.ActiveCount} enabled ({_cheatPath}).";
    }

    private VideoRegion ResolveRegionForBios(
        string? path,
        string? gameId,
        AppSettings? effectiveSettings = null)
    {
        AppSettings settings = effectiveSettings ?? _settings;
        VideoRegion detected = settings.Region;
        if (settings.AutoRegion && !string.IsNullOrWhiteSpace(path))
        {
            try
            {
                BiosProfile profile = BiosLibrary.Describe(path);
                detected = profile.VideoStandard switch
                {
                    BiosVideoStandard.Pal => VideoRegion.Pal1,
                    BiosVideoStandard.Ntsc => VideoRegion.Ntsc,
                    _ => settings.Region,
                };
            }
            catch (Exception exception) when (exception is IOException
                or InvalidDataException
                or UnauthorizedAccessException
                or ArgumentException)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    exception,
                    "Could not classify BIOS {Path} for region selection.",
                    path);
            }
        }

        return settings.ResolveRegionForGame(gameId, detected);
    }

    private InputManager CreateInputManager()
    {
        // Turbo and macro pulses are computed from the machine frame, so every rebuilt
        // input manager shares the same provider and hardcore policy.
        return new InputManager(_inputProfile, _gamepad)
        {
            FrameProvider = () => _machine?.FramesExecuted ?? 0,
            AssistsDisabled = IsRetroAchievementsHardcore,
        };
    }

    /// <summary>
    /// Runs an action on the core runner, returning false instead of throwing when the
    /// runner is stopping or faulted and cannot safely pause for the action.
    /// </summary>
    private bool TryInvokeCore(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_runner is null)
        {
            action();
            return true;
        }

        var ran = false;
        try
        {
            _runner.Invoke(() =>
            {
                ran = true;
                action();
            });
            return true;
        }
        catch (InvalidOperationException exception) when (!ran)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "The core thread is still stopping; the action was skipped.");
            return false;
        }
    }

    /// <summary>
    /// Replaces the machine input source through the runner so its latency wrapper and
    /// netplay routing are preserved, falling back inline when the core is not running.
    /// </summary>
    private void SetPbusSource(IPbusSource? source)
    {
        if (_runner is not null)
        {
            try
            {
                _runner.ReplacePbusSource(source);
                return;
            }
            catch (InvalidOperationException exception)
            {
                _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                    exception,
                    "The input source could not be swapped through the stopping core thread.");
            }
        }

        if (_machine is not null)
        {
            _machine.PbusSource = source;
        }
    }

    private static bool MachineTuningMatches(
        FiveDoMachine machine,
        AppSettings effective,
        string? gameId)
    {
        return GameSessionBootstrapper.MatchesTuning(machine, effective, gameId);
    }

    private FiveDoMachine CreateMachine(string? gameId = null)
    {
        if (_machine is null)
        {
            AppSettings effective = _settings.CreateEffectiveForGame(gameId);
            _audioController.EnsureInitialized(effective);
            EmulationSession session = GameSessionBootstrapper.CreateFromEffective(
                effective,
                gameId,
                _input,
                ApplyCheats);
            if (session.Tuning.TrueHighResolution && !TrueHighResolutionCompatibility.IsValidated(gameId))
            {
                // The user explicitly opted into the experimental renderer; the notice
                // is expected for every unvalidated title and is not a bug report.
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    "True 2x CEL mode is experimental for this title; "
                    + "bitmap/SPORT content and framebuffer reads may render incorrectly.");
            }

            _machine = session.Machine;
            UpdateAudioSinkCore();
            if (session.OdeRoot is not null)
            {
                _logger.ForCategory(LogCategory.Storage).Information(
                    "ODE virtual disc root: {Root}.",
                    session.OdeRoot);
            }
            else if (session.OdeRootConfigured)
            {
                // The saved folder can disappear (removable media, a renamed library).
                // The next settings change or disc open retries the same path.
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "The configured ODE virtual disc root is not available: {Root}.",
                    effective.OdeRoot);
            }

            UpdateOdeMenu();
            _runner = GameSessionBootstrapper.CreateRunner(
                _machine,
                frame => SubmitFrameToActiveRenderer(frame),
                status => Dispatcher.UIThread.Post(() => OnCoreStatus(status)),
                CreateRewindOptions());
            _runner.FrameSkip = _settings.FrameSkip;
            _runner.InputPlayer = _settings.InputDisplayPlayer;
            _runner.RunAhead = effective.RunAheadFrames;
            _runner.FrameDelay = effective.FrameDelayFrames;
            _runner.Faulted += (_, args) => Dispatcher.UIThread.Post(() =>
            {
                var exception = args.Exception;
                _gameSession.MarkCoreFaulted();
                StopGdbStub();
                _ipcFaulted = true;
                SetPlayState(running: false);
                StatusText.Text = $"Emulation error: {exception.Message}";
                _logger.ForCategory(LogCategory.Machine).Error(exception, "Emulation fault.");
                if (_netplay is not null)
                {
                    AsyncEvent.Run(() => StopNetplayAsync(), "stopping netplay after an emulation fault");
                }

                StopMp4Recording();
                StopGifRecording();
                StopAudioRecording();
                ShowLibraryView();
                ShowError("Emulation error", exception.Message);
            });
            _runner.GuestDiscEjected += (_, _) => Dispatcher.UIThread.Post(HandleGuestDiscEjection);
            _runner.OdeDiscLaunchRequested += (_, args) => Dispatcher.UIThread.Post(
                () => HandleOdeDiscLaunch(args.Path));
            _runner.FrameCompleted += OnFrameCompleted;

            _achievements?.Dispose();
            _achievements = CreateAchievementsService(new MachineAchievementMemory(_machine.Memory));
            _achievements.Notification += (_, args) =>
                Dispatcher.UIThread.Post(() => OnRetroAchievementsNotification(args.Notification));
            _achievements.StateChanged += (_, args) =>
                Dispatcher.UIThread.Post(() => OnRetroAchievementsStateChanged(args.State));
            _achievements.LoginCompleted += (_, _) =>
                Dispatcher.UIThread.Post(() => OnRetroAchievementsLogin());

            _logger.ForCategory(LogCategory.Host).Information(
                "Latency options: run-ahead {RunAhead} frame(s), frame delay {FrameDelay}, adaptive sync {Vrr}, audio sync {AudioSync} ms.",
                effective.RunAheadFrames,
                effective.FrameDelayFrames,
                effective.Vrr,
                effective.AudioSyncMilliseconds);
            _runAheadAutoDisabledShown = false;
            ReloadCheats();
        }

        return _machine;
    }

    private void ApplyLatencySettings(AppSettings effective)
    {
        if (_runner is null)
        {
            return;
        }

        int runAhead = effective.RunAheadFrames;
        if (runAhead > 0 && _capture.HasMovieRecordingOrPlayback)
        {
            runAhead = 0;
            ShowOsd("Run-ahead is disabled while a movie is recording or playing.", OsdSeverity.Warning);
        }
        else if (runAhead > 0 && _input.HasAssistBindings)
        {
            // Speculative frames restore the machine but not the host pulse/toggle/macro
            // state, so run-ahead would change which frame an assist fires on.
            runAhead = 0;
            ShowOsd(
                "Run-ahead is disabled while turbo or macros are configured.",
                OsdSeverity.Warning);
        }

        bool runAheadChanged = _runner.RunAhead != runAhead;
        _runner.RunAhead = runAhead;
        _runner.FrameDelay = effective.FrameDelayFrames;
        if (runAhead > 0)
        {
            if (runAheadChanged)
            {
                // Run-ahead cannot retain a stable input timeline for rewind.
                _runner.ResetRewind();
            }

            _runAheadAutoDisabledShown = false;
        }

        _logger.ForCategory(LogCategory.Host).Information(
            "Latency options updated: run-ahead {RunAhead}, frame delay {FrameDelay}, adaptive sync {Vrr}, audio sync {AudioSync} ms.",
            runAhead,
            effective.FrameDelayFrames,
            effective.Vrr,
            effective.AudioSyncMilliseconds);
    }
}
