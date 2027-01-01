using System;
using System.Threading.Tasks;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Actions and inputs for starting or resuming an emulation session.</summary>
internal sealed class GameSessionStartContext
{
    /// <summary>Gets whether a valid BIOS image is loaded.</summary>
    public required bool BiosLoaded { get; init; }

    /// <summary>Gets whether movie playback can supply the BIOS-less boot path.</summary>
    public required bool MoviePlaybackActive { get; init; }

    /// <summary>Gets whether a machine is loaded.</summary>
    public required bool HasMachine { get; init; }

    /// <summary>Gets whether a core runner is available.</summary>
    public required bool HasRunner { get; init; }

    /// <summary>Gets whether the core runner is already running.</summary>
    public required bool RunnerIsRunning { get; init; }

    /// <summary>Gets whether the emulation view should be shown.</summary>
    public required bool ShowGameView { get; init; }

    /// <summary>Gets whether a disc path is configured for playtime tracking.</summary>
    public required bool HasDiscPath { get; init; }

    /// <summary>Gets the action clearing focus-pause and escape-quit state.</summary>
    public required Action ClearFocusAndEscape { get; init; }

    /// <summary>Gets the action syncing input assists for hardcore mode.</summary>
    public required Action SyncInputAssists { get; init; }

    /// <summary>Gets the action resetting the gamepad hotkey state.</summary>
    public required Action ResetGamepadHotkeys { get; init; }

    /// <summary>Gets the action clearing the previous IPC fault flag.</summary>
    public required Action ResetIpcFault { get; init; }

    /// <summary>Gets the action showing the loading overlay.</summary>
    public required Action ShowLoadingOverlay { get; init; }

    /// <summary>Gets the action resetting the autosave interval timer.</summary>
    public required Action MarkAutoSaveIntervalStart { get; init; }

    /// <summary>Gets the action applying GDB-stub settings before the runner starts.</summary>
    public required Action ApplyGdbStubSettings { get; init; }

    /// <summary>Gets the action resuming an already-running core runner.</summary>
    public required Action ResumeRunner { get; init; }

    /// <summary>Gets the action starting a stopped core runner.</summary>
    public required Action StartRunner { get; init; }

    /// <summary>Gets the action logging that emulation started.</summary>
    public required Action LogEmulationStarted { get; init; }

    /// <summary>Gets the action resetting cadence and overlay counters.</summary>
    public required Action ResetRuntimeCounters { get; init; }

    /// <summary>Gets the action starting playtime tracking.</summary>
    public required Action StartPlaytime { get; init; }

    /// <summary>Gets the action updating the play/pause presentation state.</summary>
    public required Action<bool> SetPlayState { get; init; }

    /// <summary>Gets the action applying the configured display refresh rate.</summary>
    public required Action ApplyDisplayRefreshRate { get; init; }

    /// <summary>Gets the action showing the emulation view.</summary>
    public required Action ShowEmulationView { get; init; }

    /// <summary>Gets the action requesting a redraw from the active presenter.</summary>
    public required Action RequestRedraw { get; init; }
}

/// <summary>Actions and inputs for pausing a running emulation session.</summary>
internal sealed class GameSessionPauseContext
{
    /// <summary>Gets whether the library should be shown after pausing.</summary>
    public required bool ShowLibrary { get; init; }

    /// <summary>Gets the action stopping the GDB stub.</summary>
    public required Action StopGdbStub { get; init; }

    /// <summary>Gets the action cancelling fast-forward.</summary>
    public required Action CancelFastForward { get; init; }

    /// <summary>Gets the action stopping the display refresh loop.</summary>
    public required Action StopDisplayRefresh { get; init; }

    /// <summary>Gets the action pausing the core runner.</summary>
    public required Action PauseRunner { get; init; }

    /// <summary>Gets the action resetting renderer frame interpolation.</summary>
    public required Action ResetFrameInterpolation { get; init; }

    /// <summary>Gets the action stopping playtime tracking.</summary>
    public required Action StopPlaytime { get; init; }

    /// <summary>Gets the action refreshing library decorations.</summary>
    public required Action RefreshLibraryDecorations { get; init; }

    /// <summary>Gets the action flushing NVRAM before the pause write.</summary>
    public required Action FlushNvram { get; init; }

    /// <summary>Gets the action writing the pause autosave.</summary>
    public required Action WriteAutoSavePause { get; init; }

    /// <summary>Gets the action logging the pause.</summary>
    public required Action LogEmulationPaused { get; init; }

    /// <summary>Gets the action updating the play/pause presentation state.</summary>
    public required Action<bool> SetPlayState { get; init; }

    /// <summary>Gets the action showing the library view.</summary>
    public required Action ShowLibraryView { get; init; }
}

/// <summary>Actions and inputs for stopping an emulation session.</summary>
internal sealed class GameSessionStopContext
{
    /// <summary>Gets whether a netplay session must be stopped first.</summary>
    public required bool HasNetplay { get; init; }

    /// <summary>Gets the action stopping the GDB stub.</summary>
    public required Action StopGdbStub { get; init; }

    /// <summary>Gets the asynchronous action stopping netplay.</summary>
    public required Func<Task> StopNetplayAsync { get; init; }

    /// <summary>Gets the action clearing focus-pause and escape-quit state.</summary>
    public required Action ClearFocusAndEscape { get; init; }

    /// <summary>Gets the action resetting the gamepad hotkey state.</summary>
    public required Action ResetGamepadHotkeys { get; init; }

    /// <summary>Gets the action hiding the loading overlay.</summary>
    public required Action HideLoadingOverlay { get; init; }

    /// <summary>Gets the action stopping audio recording.</summary>
    public required Action StopAudioRecording { get; init; }

    /// <summary>Gets the action stopping GIF recording.</summary>
    public required Action StopGifRecording { get; init; }

    /// <summary>Gets the action stopping MP4 recording.</summary>
    public required Action StopMp4Recording { get; init; }

    /// <summary>Gets the action stopping movie recording while saving.</summary>
    public required Action StopMovie { get; init; }

    /// <summary>Gets the action stopping input recording while saving.</summary>
    public required Action StopInputRecording { get; init; }

    /// <summary>Gets the action cancelling fast-forward.</summary>
    public required Action CancelFastForward { get; init; }

    /// <summary>Gets the action stopping and waiting for the core runner; returns false on timeout.</summary>
    public required Func<bool> StopRunner { get; init; }

    /// <summary>Gets the action clearing the cached IPC status.</summary>
    public required Action ClearIpcLastStatus { get; init; }

    /// <summary>Gets the action stopping playtime tracking.</summary>
    public required Action StopPlaytime { get; init; }

    /// <summary>Gets the action refreshing library decorations.</summary>
    public required Action RefreshLibraryDecorations { get; init; }

    /// <summary>Gets the action flushing NVRAM.</summary>
    public required Action FlushNvram { get; init; }

    /// <summary>Gets the action clearing RAM and resetting the machine and achievements.</summary>
    public required Action ResetMachineAndAchievements { get; init; }

    /// <summary>Gets the action stopping the display refresh loop.</summary>
    public required Action StopDisplayRefresh { get; init; }

    /// <summary>Gets the action resetting cadence, overlay, and viewer snapshot state.</summary>
    public required Action ResetRuntimeState { get; init; }

    /// <summary>Gets the action updating the play/pause presentation state.</summary>
    public required Action<bool> SetPlayState { get; init; }

    /// <summary>Gets the action showing the library view.</summary>
    public required Action ShowLibraryView { get; init; }

    /// <summary>Gets the action updating the status line.</summary>
    public required Action SetStoppedStatus { get; init; }

    /// <summary>Gets the action logging the stop.</summary>
    public required Action LogEmulationStopped { get; init; }
}

/// <summary>Actions for a console reset while keeping the current run state.</summary>
internal sealed class GameSessionResetContext
{
    /// <summary>Gets the action cancelling fast-forward.</summary>
    public required Action CancelFastForward { get; init; }

    /// <summary>Gets the action invoking the machine and achievement reset.</summary>
    public required Action ResetMachineAndAchievements { get; init; }

    /// <summary>Gets the action updating the status line.</summary>
    public required Action SetResetStatus { get; init; }

    /// <summary>Gets the action showing the reset OSD message.</summary>
    public required Action ShowResetOsd { get; init; }

    /// <summary>Gets the action logging the reset.</summary>
    public required Action LogMachineReset { get; init; }
}

/// <summary>
/// Owns the desktop shell's running/session-active flags and orders start, pause, stop,
/// and reset transitions around the core runner and machine.
/// </summary>
/// <remarks>
/// UI controls, dialogs, recording hooks, and concrete runner/machine calls stay in
/// <c>MainWindow</c> and are supplied through transition contexts. The controller owns the
/// state flags and guarantees the lifecycle ordering around each transition.
/// </remarks>
internal sealed class GameSessionController
{
    private bool _running;
    private bool _gameSessionActive;

    /// <summary>Gets a value indicating whether the emulation loop is running.</summary>
    public bool IsRunning => _running;

    /// <summary>Gets a value indicating whether an emulation session is active.</summary>
    public bool IsSessionActive => _gameSessionActive;

    /// <summary>Starts or resumes emulation in the required lifecycle order.</summary>
    /// <param name="context">Machine/runner availability and lifecycle actions.</param>
    /// <returns><see langword="true"/> when emulation started; otherwise <see langword="false"/>.</returns>
    public bool Start(GameSessionStartContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.ClearFocusAndEscape();
        if ((!context.BiosLoaded && !context.MoviePlaybackActive)
            || !context.HasMachine
            || !context.HasRunner)
        {
            return false;
        }

        context.SyncInputAssists();
        _gameSessionActive = true;
        context.ResetIpcFault();
        context.ResetGamepadHotkeys();
        if (!_running)
        {
            if (context.ShowGameView && !context.RunnerIsRunning)
            {
                context.ShowLoadingOverlay();
            }

            _running = true;
            context.MarkAutoSaveIntervalStart();
            context.ApplyGdbStubSettings();
            if (context.RunnerIsRunning)
            {
                context.ResumeRunner();
            }
            else
            {
                context.StartRunner();
            }

            context.LogEmulationStarted();
            context.ResetRuntimeCounters();
        }

        if (context.HasDiscPath)
        {
            context.StartPlaytime();
        }

        context.SetPlayState(true);
        context.ApplyDisplayRefreshRate();
        if (context.ShowGameView)
        {
            context.ShowEmulationView();
        }

        context.RequestRedraw();
        return true;
    }

    /// <summary>Pauses a running session and always updates play-state presentation.</summary>
    /// <param name="context">Pause lifecycle actions and library visibility choice.</param>
    public void Pause(GameSessionPauseContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_running)
        {
            _running = false;
            context.StopGdbStub();
            context.CancelFastForward();
            context.StopDisplayRefresh();
            context.PauseRunner();
            context.ResetFrameInterpolation();
            context.StopPlaytime();
            context.RefreshLibraryDecorations();
            context.FlushNvram();
            context.WriteAutoSavePause();
            context.LogEmulationPaused();
        }

        context.SetPlayState(false);
        if (context.ShowLibrary)
        {
            context.ShowLibraryView();
        }
    }

    /// <summary>
    /// Stops recordings and the core runner, then resets the machine and clears the
    /// running/session flags only if the core thread stopped.
    /// </summary>
    /// <param name="context">Stop lifecycle actions and netplay state.</param>
    /// <returns><see langword="true"/> when the core stopped and cleanup completed.</returns>
    public async Task<bool> StopAsync(GameSessionStopContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.StopGdbStub();
        if (context.HasNetplay)
        {
            await context.StopNetplayAsync().ConfigureAwait(true);
        }

        context.ClearFocusAndEscape();
        context.ResetGamepadHotkeys();
        context.HideLoadingOverlay();
        context.StopAudioRecording();
        context.StopGifRecording();
        context.StopMp4Recording();
        context.StopMovie();
        context.StopInputRecording();
        context.CancelFastForward();
        if (!context.StopRunner())
        {
            return false;
        }

        _gameSessionActive = false;
        context.ClearIpcLastStatus();
        context.StopPlaytime();
        context.RefreshLibraryDecorations();
        context.FlushNvram();
        context.ResetMachineAndAchievements();
        _running = false;
        context.StopDisplayRefresh();
        context.ResetRuntimeState();
        context.SetPlayState(false);
        context.ShowLibraryView();
        context.SetStoppedStatus();
        context.LogEmulationStopped();
        return true;
    }

    /// <summary>Resets the machine and achievements while preserving the run state.</summary>
    /// <param name="context">Reset lifecycle actions.</param>
    public void Reset(GameSessionResetContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.CancelFastForward();
        context.ResetMachineAndAchievements();
        context.SetResetStatus();
        context.ShowResetOsd();
        context.LogMachineReset();
    }

    /// <summary>Marks a netplay attach as running without changing session activity.</summary>
    public void MarkNetplayRunning()
    {
        _running = true;
    }

    /// <summary>Marks a core-runner fault as no longer running.</summary>
    public void MarkCoreFaulted()
    {
        _running = false;
    }

    /// <summary>Marks the previous run stopped while rebuilding the machine.</summary>
    public void MarkRebuilding()
    {
        _running = false;
    }

    /// <summary>Ends autosave eligibility while replacing the loaded disc.</summary>
    public void MarkDiscReplacing()
    {
        _gameSessionActive = false;
    }

    /// <summary>Restores autosave eligibility after a live disc replacement continues the running session.</summary>
    public void MarkSessionActive()
    {
        _gameSessionActive = true;
    }
}
