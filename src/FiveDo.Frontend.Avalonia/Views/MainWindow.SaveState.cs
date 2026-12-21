using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;
using FiveDo.Audio;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Donations;
using FiveDo.Diagnostics.Logging;
using FiveDo.Frontend.Avalonia.Audio;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Frontend.Avalonia.Localization;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Host.Presentation;
using FiveDo.Host.Rewind;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Machine;
using FiveDo.Storage;
using FiveDo.Tas;
using FiveDo.Video;
using FiveDo.Video.Vulkan;
using AvaloniaPixelFormat = Avalonia.Platform.PixelFormat;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Manual save slots, rolling autosave, resume flow, and slot selection.
/// </summary>
public partial class MainWindow
{
    private void OnSaveState(object? sender, RoutedEventArgs e)
    {
        SaveStateToCurrentSlot();
    }

    private bool IsRetroAchievementsHardcore =>
        string.IsNullOrEmpty(_patchSetHash)
        && _achievements is { } service
        && service.State.Enabled
        && service.State.Hardcore;

    private void SyncInputAssists(bool showNotice)
    {
        bool disabled = IsRetroAchievementsHardcore;
        if (_input.AssistsDisabled == disabled)
        {
            return;
        }

        if (disabled && showNotice && _input.HasAssistBindings)
        {
            ShowOsd(
                "Turbo and macros are disabled in RetroAchievements hardcore mode.",
                OsdSeverity.Warning);
        }

        _input.AssistsDisabled = disabled;
    }

    private bool IsHardcoreBlocked(string feature)
    {
        if (!IsRetroAchievementsHardcore)
        {
            return false;
        }

        string message = $"{feature} is disabled in RetroAchievements hardcore mode.";
        StatusText.Text = message;
        ShowOsd(message, OsdSeverity.Warning);
        return true;
    }

    private void SaveStateToCurrentSlot()
    {
        SaveStateSavePlan plan = _saveState.PlanSaveState(_machine is not null);
        if (!plan.Allowed)
        {
            StatusText.Text = plan.Message;
            ShowOsd(plan.Message, OsdSeverity.Warning);
            return;
        }

        FiveDoMachine machine = _machine!;
        var slot = _saveState.CurrentSlot;
        try
        {
            _runner!.Invoke(() =>
            {
                var discHash = _gameId;
                _saveState.Slots.Save(
                    machine,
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
            or NotSupportedException)
        {
            StatusText.Text = $"State could not be saved: {exception.Message}";
            ShowOsd($"State save failed: {exception.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "State save to slot {Slot} failed.",
                slot + 1);
            return;
        }

        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"State saved: slot {slot + 1} ({_gameName}).";
        ShowOsd($"State saved: slot {slot + 1}", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.State).Information(
            "State saved to slot {Slot} ({Game}).",
            slot + 1,
            _gameName);
        RefreshContinueShelf();
    }

    private void OnLoadState(object? sender, RoutedEventArgs e)
    {
        LoadStateFromCurrentSlot();
    }

    private void LoadStateFromCurrentSlot()
    {
        LoadSaveSlot(_saveState.CurrentSlot);
    }

    private void LoadSaveSlot(int slot, SaveStateSlotManager? manager = null)
    {
        SaveStateLoadPlan plan = _saveState.PlanLoadSlot(
            slot,
            manager,
            _netplay is not null,
            IsRetroAchievementsHardcore,
            _machine is not null);
        if (!plan.Allowed)
        {
            if (plan.ReportStatus)
            {
                StatusText.Text = plan.Message;
            }

            ShowOsd(plan.Message, OsdSeverity.Warning);
            return;
        }

        SaveStateSlotManager source = plan.Source!;
        FiveDoMachine machine = _machine!;
        Exception? loadError = null;
        _runner!.Invoke(() =>
        {
            try
            {
                source.LoadWithProgress(
                    machine,
                    slot,
                    _gameId,
                    out byte[]? achievementsProgress,
                    _patchSetHash);
                _inputRecorder?.ResetTimeline(machine.FramesExecuted);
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
        if (loadError is not null)
        {
            StatusText.Text = $"State could not be loaded: {loadError.Message}";
            ShowOsd($"State load failed: {loadError.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                loadError,
                "State load from slot {Slot} failed.",
                slot + 1);
            return;
        }

        ResetFrameInterpolation();
        if (machine.StateWarnings.Count > 0)
        {
            StatusText.Text = $"State loaded with warnings: {string.Join(" ", machine.StateWarnings)}";
            ShowOsd($"State loaded with warnings: {string.Join(" ", machine.StateWarnings)}", OsdSeverity.Warning);
            // A state saved with a different BIOS, disc, option set, or clock loads
            // successfully with warnings; that is a user condition, not a defect.
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "State loaded from slot {Slot} with warnings: {Warnings}",
                slot + 1,
                string.Join(" ", machine.StateWarnings));
        }
        else if (machine.StateNotes.Count > 0)
        {
            // Version drift is informational: the state loaded completely.
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.State).Information(
                "State loaded from slot {Slot} with notes: {Notes}",
                slot + 1,
                string.Join(" ", machine.StateNotes));
        }
        else
        {
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.State).Information("State loaded from slot {Slot}.", slot + 1);
        }

        // The slot manager now points at the loaded slot, so the quick-save shortcut and
        // the slot badge stay in sync with the state the user just resumed.
        if (!ReferenceEquals(source, _saveState.Slots))
        {
            _saveState.SelectSlot(slot);
        }

        UpdateSlotText();
        PersistSlot();
    }

    private void OnResumeAutoSave(object? sender, RoutedEventArgs e)
    {
        if (TryResumeAutoSave(announce: true) && !_gameSession.IsRunning)
        {
            StartEmulation(showGameView: true);
        }
    }

    private void OnDeleteAutoSave(object? sender, RoutedEventArgs e)
    {
        try
        {
            var removed = _saveState.AutoSave.Delete();
            _saveState.ClearAutoSaveFrame();
            StatusText.Text = removed ? "Autosave deleted." : "There is no autosave to delete.";
            ShowOsd(StatusText.Text, removed ? OsdSeverity.Success : OsdSeverity.Warning);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"The autosave could not be deleted: {exception.Message}";
            ShowOsd(StatusText.Text, OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "The autosave could not be deleted.");
        }

        UpdateAutoSaveMenu();
        RefreshContinueShelf();
    }

    /// <summary>
    /// Loads the rolling autosave when its disc and BIOS hashes match the current machine.
    /// </summary>
    /// <param name="announce">Whether to report success or refusal in the status line and OSD.</param>
    /// <param name="source">Optional autosave manager to read instead of the current game's autosave.</param>
    /// <returns><see langword="true"/> when a state was loaded.</returns>
    private bool TryResumeAutoSave(bool announce, AutoSaveManager? source = null)
    {
        AutoSaveResumePlan plan = _saveState.PlanResumeAutoSave(
            source,
            IsRetroAchievementsHardcore,
            _machine is not null,
            _runner is not null);
        if (!plan.Allowed)
        {
            if (announce)
            {
                StatusText.Text = plan.Message;
                if (plan.ShowOsdWhenAnnounced)
                {
                    ShowOsd(plan.Message, OsdSeverity.Warning);
                }
            }

            return false;
        }

        AutoSaveManager autoSave = plan.AutoSave;
        FiveDoMachine machine = _machine!;
        CoreRunner runner = _runner!;
        var result = new AutoSaveLoadResult(false, "The autosave could not be restored.");
        try
        {
            runner.Invoke(() =>
            {
                result = autoSave.TryLoad(
                    machine,
                    _gameId,
                    _biosMd5,
                    out byte[]? progress,
                    _patchSetHash);
                if (result.Loaded)
                {
                    _inputRecorder?.ResetTimeline(machine.FramesExecuted);
                    if (progress is null || _achievements?.ImportProgress(progress) != true)
                    {
                        _achievements?.ResetRuntime();
                    }
                }
            });
        }
        catch (InvalidOperationException exception)
        {
            if (announce)
            {
                StatusText.Text = $"The autosave could not be restored: {exception.Message}";
                ShowOsd(StatusText.Text, OsdSeverity.Warning);
            }

            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "The autosave could not be restored because the core is stopping.");
            return false;
        }

        if (!result.Loaded)
        {
            if (announce)
            {
                StatusText.Text = result.Message;
                ShowOsd(StatusText.Text, OsdSeverity.Warning);
            }

            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "Autosave restore refused: {Reason}",
                result.Message);
            return false;
        }

        _saveState.MarkAutoSaveLoaded(machine.FramesExecuted, DateTimeOffset.UtcNow);
        RefreshOverscanSettings();
        _presentation.Frames.ResetAutoCrop();
        UpdateAutoSaveMenu();
        if (announce)
        {
            StatusText.Text = result.Message;
            ShowOsd(
                result.Message,
                machine.StateWarnings.Count == 0 ? OsdSeverity.Success : OsdSeverity.Warning);
        }

        _logger.ForCategory(LogCategory.State).Information(
            "Autosave restored at frame {Frame} for {Game}.",
            machine.FramesExecuted,
            _gameName);
        return true;
    }

    private bool TryLoadLastManualSlot()
    {
        if (_machine is null)
        {
            return false;
        }

        SaveStateSlotInfo? newest = _saveState.FindNewestManualSlot(_gameId);
        if (newest is null)
        {
            return false;
        }

        FiveDoMachine machine = _machine;
        SaveStateSlotInfo? loaded = null;
        try
        {
            _runner!.Invoke(() =>
            {
                loaded = _saveState.Slots.LoadWithProgress(
                    machine,
                    newest.Slot,
                    _gameId,
                    out byte[]? progress,
                    _patchSetHash);
                _inputRecorder?.ResetTimeline(machine.FramesExecuted);
                _input.Reset();
                if (progress is null || _achievements?.ImportProgress(progress) != true)
                {
                    _achievements?.ResetRuntime();
                }
            });
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidStateException
            or ArgumentException
            or InvalidOperationException)
        {
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Debug(
                exception,
                "The newest manual save slot could not be loaded when the disc opened.");
            return false;
        }

        if (loaded is null)
        {
            return false;
        }

        _saveState.MarkAutoSaveLoaded(machine.FramesExecuted, DateTimeOffset.UtcNow);
        _logger.ForCategory(LogCategory.State).Information(
            "Loaded manual save slot {Slot} ({Name}) at frame {Frame} when {Game} opened.",
            loaded.Slot,
            loaded.DisplayName,
            machine.FramesExecuted,
            _gameName);
        ShowOsd($"Loaded slot {loaded.DisplaySlot} ({loaded.DisplayName}).");
        return true;
    }

    private void TryWriteIntervalAutoSave()
    {
        WriteAutoSave("interval");
    }

    /// <summary>
    /// Writes the rolling autosave when the feature is enabled and a disc is loaded.
    /// </summary>
    /// <param name="reason">Short reason used in the log: pause, exit, or interval.</param>
    private void WriteAutoSave(string reason)
    {
        AutoSaveTrigger trigger = reason switch
        {
            "interval" => AutoSaveTrigger.Interval,
            "exit" => AutoSaveTrigger.Exit,
            _ => AutoSaveTrigger.Pause,
        };
        AutoSaveDecision decision = _saveState.EvaluateAutoSave(new AutoSaveContext(
            trigger,
            _settings,
            DateTimeOffset.UtcNow,
            _gameSession.IsRunning,
            _gameSession.IsSessionActive,
            _machine is not null,
            _disc is not null,
            _runner is not null,
            IsRetroAchievementsHardcore,
            _movieRecorder is not null || _moviePlaybackSource is not null,
            _machine?.Cdrom.OdeSaveStateBlocked == true,
            _machine?.FramesExecuted ?? 0));
        if (!decision.ShouldWrite)
        {
            return;
        }

        try
        {
            byte[]? progress = _achievements?.ExportProgress();
            FiveDoMachine machine = _machine!;
            _runner!.Invoke(() => _saveState.AutoSave.Save(
                machine,
                _gameId,
                _gameName,
                progress,
                _patchSetHash));
            _saveState.RecordAutoSaveWritten(machine.FramesExecuted, DateTimeOffset.UtcNow);
            UpdateAutoSaveMenu();
            RefreshContinueShelf();
            _logger.ForCategory(LogCategory.State).Information(
                "Autosave written on {Reason} at frame {Frame} for {Game}.",
                reason,
                _saveState.LastAutoSaveFrame,
                _gameName);
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            // The autosave is a convenience copy. A failed write must never block a pause or exit.
            _saveState.RecordAutoSaveFailure(DateTimeOffset.UtcNow);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "Autosave failed on {Reason}.",
                reason);
        }
    }

    private void UpdateAutoSaveMenu()
    {
        var available = _saveState.AutoSave.Exists;
        ResumeAutoSaveMenuItem.IsEnabled = available
            && _machine is not null
            && !IsRetroAchievementsHardcore;
        DeleteAutoSaveMenuItem.IsEnabled = available;
    }

    private void OnPreviousSlot(object? sender, RoutedEventArgs e)
    {
        SelectPreviousSlot();
    }

    private void SelectPreviousSlot()
    {
        _saveState.SelectPreviousSlot();
        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"Selected slot {_saveState.CurrentSlot + 1}.";
        ShowOsd($"Selected slot {_saveState.CurrentSlot + 1}");
    }

    private void OnNextSlot(object? sender, RoutedEventArgs e)
    {
        SelectNextSlot();
    }

    private void SelectNextSlot()
    {
        _saveState.SelectNextSlot();
        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"Selected slot {_saveState.CurrentSlot + 1}.";
        ShowOsd($"Selected slot {_saveState.CurrentSlot + 1}");
    }

    private void PersistSlot()
    {
        _settings.SaveSlot = _saveState.CurrentSlot;
        SettingsPersistence.Save(_settings);
    }

    private void UpdateSlotText()
    {
        SlotText.Text = $"Slot {_saveState.CurrentSlot + 1}/{_saveState.SlotCount}";
    }

    /// <summary>
    /// Recreates the slot and autosave managers for the current game after a disc open, a
    /// save-directory change, or a slot-count change.
    /// </summary>
    private void RefreshSaveStateManagers()
    {
        _saveState.RefreshManagers(_settings, _gameId, DateTimeOffset.UtcNow);
        UpdateSlotText();
        UpdateAutoSaveMenu();
    }
}
