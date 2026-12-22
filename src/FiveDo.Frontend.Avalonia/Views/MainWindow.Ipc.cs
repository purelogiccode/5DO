using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Ipc;
using FiveDo.Host.Osd;
using FiveDo.Storage;
using SkiaSharp;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Hosts the opt-in local IPC control socket and implements the session surface it drives.
/// </summary>
/// <remarks>
/// The socket is created with <see cref="IpcEndpoint.Resolve"/> and authenticated with the
/// token in <c>ipc/control.token</c>. Every command runs on the Avalonia UI thread because
/// it touches window state, the slot manager, and the machine, which is not thread-safe.
/// </remarks>
public partial class MainWindow
{
    private IpcControlServer? _ipcServer;
    private string? _ipcToken;
    private CoreStatus? _ipcLastStatus;
    private bool _ipcFaulted;

    private void ApplyIpcControlSettings()
    {
        bool enabled = Program.IpcControlOverride ?? _settings.IpcControlEnabled;
        if (!enabled)
        {
            StopIpcServer();
            return;
        }

        string token = IpcTokenStore.EnsureToken();
        if (_ipcServer is not null && !IpcTokenStore.Matches(_ipcToken, token))
        {
            // The token was rotated while the session was running; restart so clients
            // read the same token the server enforces.
            StopIpcServer();
        }

        if (_ipcServer is not null)
        {
            return;
        }

        try
        {
            IpcEndpoint endpoint = IpcEndpoint.Resolve();
            var server = new IpcControlServer(new MainWindowIpcSession(this), endpoint, token);
            server.Start();
            _ipcServer = server;
            _ipcToken = token;
            _logger.ForCategory(LogCategory.Host).Information(
                "IPC control socket is listening on {Endpoint}; token file {TokenPath}.",
                endpoint.DisplayPath,
                IpcTokenStore.GetTokenPath());
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or IpcEndpointUnavailableException
            or InvalidOperationException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "The IPC control socket could not start.");
            StatusText.Text = $"IPC control could not start: {exception.Message}";
            ShowOsd($"IPC control could not start: {exception.Message}", OsdSeverity.Warning);
        }
    }

    private void StopIpcServer()
    {
        if (_ipcServer is null)
        {
            return;
        }

        _ipcServer.Stop();
        _ipcServer = null;
        _ipcToken = null;
        _logger.ForCategory(LogCategory.Host).Information("IPC control socket stopped.");
    }

    internal ValueTask<IpcStatusResult> GetIpcStatusAsync(CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(BuildIpcStatus, cancellationToken);
    }

    internal ValueTask<IpcGameResult> GetIpcGameAsync(CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(BuildIpcGame, cancellationToken);
    }

    internal ValueTask<IpcActionResult> StartFromIpcAsync(
        string? discPath,
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(() => StartForIpc(discPath), cancellationToken);
    }

    internal ValueTask<IpcActionResult> StopFromIpcAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        return Dispatcher.UIThread.CheckAccess()
            ? new ValueTask<IpcActionResult>(StopForIpcAsync())
            : new ValueTask<IpcActionResult>(Dispatcher.UIThread.InvokeAsync(StopForIpcAsync));
    }

    internal ValueTask<IpcActionResult> PauseFromIpcAsync(CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(PauseForIpc, cancellationToken);
    }

    internal ValueTask<IpcActionResult> ResumeFromIpcAsync(CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(ResumeForIpc, cancellationToken);
    }

    internal ValueTask<IpcSlotResult> SaveFromIpcAsync(
        int? slot,
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(() => SaveForIpc(slot), cancellationToken);
    }

    internal ValueTask<IpcSlotResult> LoadFromIpcAsync(
        int? slot,
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(() => LoadForIpc(slot), cancellationToken);
    }

    internal ValueTask<IpcScreenshotResult> CaptureIpcScreenshotAsync(
        CancellationToken cancellationToken)
    {
        return CaptureScreenshotForIpcAsync(cancellationToken);
    }

    internal ValueTask<IpcCheatResult[]> ListIpcCheatsAsync(
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(ListCheatsForIpc, cancellationToken);
    }

    internal ValueTask<IpcCheatResult> SetIpcCheatAsync(
        string id,
        bool enabled,
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(() => SetCheatForIpc(id, enabled), cancellationToken);
    }

    internal ValueTask<IpcPatchResult[]> ListIpcPatchesAsync(
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(ListPatchesForIpc, cancellationToken);
    }

    internal ValueTask<IpcPatchResult> SetIpcPatchAsync(
        string id,
        bool enabled,
        CancellationToken cancellationToken)
    {
        return InvokeIpcAsync(() => SetPatchForIpc(id, enabled), cancellationToken);
    }

    private async ValueTask<T> InvokeIpcAsync<T>(
        Func<T> action,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return await Dispatcher.UIThread.InvokeAsync(action);
    }

    private IpcStatusResult BuildIpcStatus()
    {
        CoreStatus? core = _ipcLastStatus;
        long frames = _machine?.FramesExecuted ?? 0;
        return new IpcStatusResult(
            Running: _gameSession.IsRunning,
            Paused: _machine is not null && !_gameSession.IsRunning,
            Faulted: _ipcFaulted,
            Game: string.IsNullOrWhiteSpace(_gameName) ? null : _gameName,
            Disc: string.IsNullOrWhiteSpace(_settings.DiscPath) ? null : _settings.DiscPath,
            Frame: frames,
            PresentedFrames: _runner?.PresentedFrames ?? 0,
            Fps: core?.FramesPerSecond ?? 0,
            TargetFps: core?.TargetFramesPerSecond ?? 0,
            PresentedFps: core?.PresentedFramesPerSecond ?? 0,
            Speed: _runner?.SpeedMultiplier ?? 1,
            SaveSlot: _saveState.Slots.CurrentSlot,
            SaveSlotCount: _saveState.Slots.SlotCount);
    }

    private IpcGameResult BuildIpcGame()
    {
        return new IpcGameResult(
            Title: string.IsNullOrWhiteSpace(_gameName) ? null : _gameName,
            DiscPath: string.IsNullOrWhiteSpace(_settings.DiscPath) ? null : _settings.DiscPath,
            GameId: string.IsNullOrWhiteSpace(_gameId) ? null : _gameId,
            Region: null,
            Running: _gameSession.IsRunning,
            Paused: _machine is not null && !_gameSession.IsRunning,
            Frame: _machine?.FramesExecuted ?? 0);
    }

    private IpcActionResult StartForIpc(string? discPath)
    {
        if (!string.IsNullOrWhiteSpace(discPath))
        {
            var path = discPath.Trim();
            if (!Path.IsPathFullyQualified(path))
            {
                throw new IpcCommandException(
                    IpcErrorCodes.InvalidArgument,
                    "The disc path must be absolute.");
            }

            if (!File.Exists(path))
            {
                throw new IpcCommandException(
                    IpcErrorCodes.InvalidArgument,
                    "The disc path does not exist.");
            }

            if (!OpenDiscPath(path, autoStart: true, loadManualSlot: true))
            {
                throw new IpcCommandException(
                    IpcErrorCodes.InternalError,
                    "The disc could not be opened. See the 5DO log for details.");
            }
        }
        else if (_machine is null)
        {
            throw new IpcCommandException(
                IpcErrorCodes.SessionNotRunning,
                "No game is loaded. Pass 'disc' to open one.");
        }
        else if (!_gameSession.IsRunning)
        {
            ResumeForIpc();
        }

        return new IpcActionResult(Running: _gameSession.IsRunning, Paused: _machine is not null && !_gameSession.IsRunning);
    }

    private async Task<IpcActionResult> StopForIpcAsync()
    {
        if (_machine is not null)
        {
            await StopEmulationAsync().ConfigureAwait(true);
        }

        return new IpcActionResult(Running: _gameSession.IsRunning, Paused: _machine is not null && !_gameSession.IsRunning);
    }

    private IpcActionResult PauseForIpc()
    {
        if (_machine is null)
        {
            throw new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded.");
        }

        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
        }

        return new IpcActionResult(Running: _gameSession.IsRunning, Paused: true);
    }

    private IpcActionResult ResumeForIpc()
    {
        if (_machine is null)
        {
            throw new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded.");
        }

        if (!_biosLoaded)
        {
            throw new IpcCommandException(
                IpcErrorCodes.SessionNotRunning,
                "Open a 3DO BIOS before starting emulation.");
        }

        if (!_gameSession.IsRunning)
        {
            StartEmulation(showGameView: true);
        }

        return new IpcActionResult(Running: _gameSession.IsRunning, Paused: false);
    }

    private IpcSlotResult SaveForIpc(int? requestedSlot)
    {
        if (_machine is null || _runner is null)
        {
            throw new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded.");
        }

        int slot = requestedSlot ?? _saveState.Slots.CurrentSlot;
        if (slot < 0 || slot >= _saveState.Slots.SlotCount)
        {
            throw new IpcCommandException(
                IpcErrorCodes.InvalidArgument,
                $"The slot must be between 0 and {_saveState.Slots.SlotCount - 1}.");
        }

        _saveState.SelectSlot(slot);
        try
        {
            _runner.Invoke(() =>
            {
                var discHash = _disc is null ? string.Empty : GameId.Compute(_disc);
                _saveState.Slots.Save(
                    _machine,
                    discHash,
                    _gameName,
                    slot,
                    retroAchievementsState: _achievements?.ExportProgress(),
                    patchSetHash: _patchSetHash);
            });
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
                "IPC state save to slot {Slot} failed.",
                slot + 1);
            throw new IpcCommandException(
                IpcErrorCodes.InternalError,
                $"The state could not be saved: {exception.Message}",
                exception);
        }

        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"State saved: slot {slot + 1} ({_gameName}).";
        ShowOsd($"State saved: slot {slot + 1}", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.State).Information(
            "IPC state saved to slot {Slot} ({Game}).",
            slot + 1,
            _gameName);
        RefreshContinueShelf();
        return new IpcSlotResult(slot, _saveState.Slots.GetStatePath(slot), _machine.FramesExecuted);
    }

    private IpcSlotResult LoadForIpc(int? requestedSlot)
    {
        if (_netplay is not null)
        {
            throw new IpcCommandException(
                IpcErrorCodes.NetplayActive,
                "Stop the netplay session before loading a state.");
        }

        if (IsRetroAchievementsHardcore)
        {
            throw new IpcCommandException(
                IpcErrorCodes.HardcoreActive,
                "Save states are disabled in RetroAchievements hardcore mode.");
        }

        if (_machine is null || _runner is null)
        {
            throw new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded.");
        }

        int slot = requestedSlot ?? _saveState.Slots.CurrentSlot;
        if (slot < 0 || slot >= _saveState.Slots.SlotCount)
        {
            throw new IpcCommandException(
                IpcErrorCodes.InvalidArgument,
                $"The slot must be between 0 and {_saveState.Slots.SlotCount - 1}.");
        }

        if (!_saveState.Slots.Exists(slot))
        {
            throw new IpcCommandException(
                IpcErrorCodes.SlotUnavailable,
                $"Slot {slot + 1} is empty.");
        }

        Exception? loadError = null;
        SaveStateSlotInfo? info = null;
        try
        {
            _runner.Invoke(() =>
            {
                try
                {
                    info = _saveState.Slots.LoadWithProgress(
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
                }
                catch (Exception exception) when (exception is InvalidStateException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or ArgumentException
                    or NotSupportedException)
                {
                    loadError = exception;
                }
            });
        }
        catch (InvalidOperationException exception)
        {
            loadError = exception;
        }

        if (loadError is not null)
        {
            StatusText.Text = $"State could not be loaded: {loadError.Message}";
            ShowOsd($"State load failed: {loadError.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                loadError,
                "IPC state load from slot {Slot} failed.",
                slot + 1);
            throw new IpcCommandException(
                IpcErrorCodes.InternalError,
                $"The state could not be loaded: {loadError.Message}",
                loadError);
        }

        ResetFrameInterpolation();
        RefreshOverscanSettings();
        _presentation.Frames.ResetAutoCrop();
        _presentation.Frames.InvalidateGeometry();
        if (_machine.StateWarnings.Count > 0)
        {
            StatusText.Text = $"State loaded with warnings: {string.Join(" ", _machine.StateWarnings)}";
            ShowOsd(
                $"State loaded with warnings: {string.Join(" ", _machine.StateWarnings)}",
                OsdSeverity.Warning);
        }
        else
        {
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
        }

        _logger.ForCategory(LogCategory.State).Information(
            "IPC state loaded from slot {Slot}.",
            slot + 1);
        UpdateSlotText();
        PersistSlot();
        return new IpcSlotResult(slot, _saveState.Slots.GetStatePath(slot), info?.FramesExecuted ?? 0);
    }

    private async ValueTask<IpcScreenshotResult> CaptureScreenshotForIpcAsync(
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var completion = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_machine is null)
            {
                completion.TrySetException(
                    new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded."));
                return;
            }

            if (!CaptureScreenshot(
                    "ipc",
                    quiet: true,
                    captured: path => completion.TrySetResult(path)))
            {
                completion.TrySetException(
                    new IpcCommandException(
                        IpcErrorCodes.InternalError,
                        "The screenshot could not be captured."));
            }
        });

        string path;
        try
        {
            path = await completion.Task
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)
                .ConfigureAwait(false)
                ?? throw new IpcCommandException(
                    IpcErrorCodes.InternalError,
                    "The screenshot could not be captured.");
        }
        catch (TimeoutException exception)
        {
            throw new IpcCommandException(
                IpcErrorCodes.InternalError,
                "The screenshot capture timed out.",
                exception);
        }

        int width = 0;
        int height = 0;
        try
        {
            using SKCodec? codec = SKCodec.Create(path);
            if (codec is not null)
            {
                width = codec.Info.Width;
                height = codec.Info.Height;
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "The IPC screenshot dimensions could not be read.");
        }

        _logger.ForCategory(LogCategory.Host).Information("IPC screenshot written to {Path}.", path);
        return new IpcScreenshotResult(path, width, height);
    }

    private IpcCheatResult[] ListCheatsForIpc()
    {
        if (_machine is null)
        {
            throw new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded.");
        }

        if (_cheats is null)
        {
            ReloadCheats();
        }

        return _cheats is null
            ? []
            : [.. _cheats.Entries.Select(entry => new IpcCheatResult(
                entry.Name,
                entry.Name,
                string.IsNullOrWhiteSpace(entry.Description) ? null : entry.Description,
                entry.Enabled))];
    }

    private IpcCheatResult SetCheatForIpc(string id, bool enabled)
    {
        if (_machine is null)
        {
            throw new IpcCommandException(IpcErrorCodes.SessionNotRunning, "No game is loaded.");
        }

        if (string.IsNullOrWhiteSpace(_cheatPath))
        {
            throw new IpcCommandException(
                IpcErrorCodes.SessionNotRunning,
                "No cheat file is loaded for this game.");
        }

        if (_cheats is null)
        {
            ReloadCheats();
        }

        CheatEntry? entry = _cheats?.Find(id);
        if (entry is null)
        {
            throw new IpcCommandException(
                IpcErrorCodes.TargetNotFound,
                $"The cheat '{id}' was not found.");
        }

        if (!_cheats!.SetEnabled(id, enabled))
        {
            throw new IpcCommandException(
                IpcErrorCodes.TargetNotFound,
                $"The cheat '{id}' could not be updated.");
        }

        try
        {
            CheatStore.Save(_cheatPath, CheatDocument.FromSet(_gameId, _cheats));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "The cheat file could not be saved after an IPC toggle.");
            throw new IpcCommandException(
                IpcErrorCodes.InternalError,
                $"The cheat file could not be saved: {exception.Message}",
                exception);
        }

        ReloadCheats();
        _runner?.ResetRewind();
        StatusText.Text = $"Cheat '{entry.Name}' {(enabled ? "enabled" : "disabled")}.";
        ShowOsd($"Cheat '{entry.Name}' {(enabled ? "enabled" : "disabled")}", OsdSeverity.Success);
        return new IpcCheatResult(
            entry.Name,
            entry.Name,
            string.IsNullOrWhiteSpace(entry.Description) ? null : entry.Description,
            enabled);
    }

    private IpcPatchResult[] ListPatchesForIpc()
    {
        return IpcPatchController.List(
            _settings.ResolvePatchesDirectory(),
            _gameId);
    }

    private IpcPatchResult SetPatchForIpc(string id, bool enabled)
    {
        IpcPatchResult result = IpcPatchController.Set(
            _settings.ResolvePatchesDirectory(),
            _gameId,
            id,
            enabled);
        RefreshLibraryDecorations();
        string message = $"Patch '{result.Name}' {(enabled ? "enabled" : "disabled")}. "
            + "Restart the disc to apply it.";
        StatusText.Text = message;
        ShowOsd(message, OsdSeverity.Success);
        _logger.ForCategory(LogCategory.Storage).Information(
            "IPC patch {Action} for {Game}: {Patch}.",
            enabled ? "enabled" : "disabled",
            _gameId,
            result.Id);
        return result;
    }
}
