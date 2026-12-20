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
        if (_machine is null)
        {
            StatusText.Text = "Nothing to save.";
            ShowOsd("Nothing to save.", OsdSeverity.Warning);
            return;
        }

        var slot = _slots.CurrentSlot;
        try
        {
            _runner!.Invoke(() =>
            {
                var discHash = _gameId;
                _slots.Save(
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
        LoadSaveSlot(_slots.CurrentSlot);
    }

    private void LoadSaveSlot(int slot, SaveStateSlotManager? manager = null)
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop the netplay session before loading a state.", OsdSeverity.Warning);
            return;
        }

        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Save states are disabled in RetroAchievements hardcore mode.";
            ShowOsd("Save states are disabled in RetroAchievements hardcore mode.", OsdSeverity.Warning);
            return;
        }

        SaveStateSlotManager source = manager ?? _slots;
        if (_machine is null || !source.Exists(slot))
        {
            StatusText.Text = $"Slot {slot + 1} is empty.";
            ShowOsd($"Slot {slot + 1} is empty.", OsdSeverity.Warning);
            return;
        }

        Exception? loadError = null;
        _runner!.Invoke(() =>
        {
            try
            {
                source.LoadWithProgress(
                    _machine,
                    slot,
                    _gameId,
                    out byte[]? achievementsProgress,
                    _patchSetHash);
                _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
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
        if (_machine.StateWarnings.Count > 0)
        {
            StatusText.Text = $"State loaded with warnings: {string.Join(" ", _machine.StateWarnings)}";
            ShowOsd($"State loaded with warnings: {string.Join(" ", _machine.StateWarnings)}", OsdSeverity.Warning);
            // A state saved with a different BIOS, disc, option set, or clock loads
            // successfully with warnings; that is a user condition, not a defect.
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "State loaded from slot {Slot} with warnings: {Warnings}",
                slot + 1,
                string.Join(" ", _machine.StateWarnings));
        }
        else if (_machine.StateNotes.Count > 0)
        {
            // Version drift is informational: the state loaded completely.
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.State).Information(
                "State loaded from slot {Slot} with notes: {Notes}",
                slot + 1,
                string.Join(" ", _machine.StateNotes));
        }
        else
        {
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.State).Information("State loaded from slot {Slot}.", slot + 1);
        }

        // The slot manager now points at the loaded slot, so the quick-save shortcut and
        // the slot badge stay in sync with the state the user just resumed.
        if (!ReferenceEquals(source, _slots))
        {
            _slots.Select(slot);
        }

        UpdateSlotText();
        PersistSlot();
    }

    private void OnResumeAutoSave(object? sender, RoutedEventArgs e)
    {
        if (TryResumeAutoSave(announce: true) && !_running)
        {
            StartEmulation(showGameView: true);
        }
    }

    private void OnDeleteAutoSave(object? sender, RoutedEventArgs e)
    {
        try
        {
            var removed = _autoSave.Delete();
            _lastAutoSaveFrame = -1;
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
        AutoSaveManager autoSave = source ?? _autoSave;
        if (_machine is null || _runner is null)
        {
            if (announce)
            {
                StatusText.Text = "Open a disc before resuming an autosave.";
            }

            return false;
        }

        if (IsRetroAchievementsHardcore)
        {
            if (announce)
            {
                StatusText.Text = "Autosave restore is disabled in RetroAchievements hardcore mode.";
                ShowOsd(StatusText.Text, OsdSeverity.Warning);
            }

            return false;
        }

        if (!autoSave.Exists)
        {
            if (announce)
            {
                StatusText.Text = "No autosave is available.";
            }

            return false;
        }

        var result = new AutoSaveLoadResult(false, "The autosave could not be restored.");
        try
        {
            _runner.Invoke(() =>
            {
                result = autoSave.TryLoad(
                    _machine,
                    _gameId,
                    _biosMd5,
                    out byte[]? progress,
                    _patchSetHash);
                if (result.Loaded)
                {
                    _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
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

        _lastAutoSaveFrame = _machine.FramesExecuted;
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        RefreshOverscanSettings();
        _presentation.Frames.ResetAutoCrop();
        UpdateAutoSaveMenu();
        if (announce)
        {
            StatusText.Text = result.Message;
            ShowOsd(
                result.Message,
                _machine.StateWarnings.Count == 0 ? OsdSeverity.Success : OsdSeverity.Warning);
        }

        _logger.ForCategory(LogCategory.State).Information(
            "Autosave restored at frame {Frame} for {Game}.",
            _machine.FramesExecuted,
            _gameName);
        return true;
    }

    private bool TryLoadLastManualSlot()
    {
        if (_machine is null || string.IsNullOrWhiteSpace(_gameId))
        {
            return false;
        }

        SaveStateSlotInfo? newest = _slots.List()
            .Where(slot => slot.Exists
                && slot.SavedAtUtc is not null
                && string.Equals(slot.GameId, _gameId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(slot => slot.SavedAtUtc)
            .FirstOrDefault();
        if (newest is null)
        {
            return false;
        }

        SaveStateSlotInfo? loaded = null;
        try
        {
            _runner!.Invoke(() =>
            {
                loaded = _slots.LoadWithProgress(
                    _machine,
                    newest.Slot,
                    _gameId,
                    out byte[]? progress,
                    _patchSetHash);
                _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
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

        _lastAutoSaveFrame = _machine.FramesExecuted;
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        _logger.ForCategory(LogCategory.State).Information(
            "Loaded manual save slot {Slot} ({Name}) at frame {Frame} when {Game} opened.",
            loaded.Slot,
            loaded.DisplayName,
            _machine.FramesExecuted,
            _gameName);
        ShowOsd($"Loaded slot {loaded.DisplaySlot} ({loaded.DisplayName}).");
        return true;
    }

    private void TryWriteIntervalAutoSave()
    {
        if (!_settings.AutoSaveEnabled
            || !_running
            || _machine is null
            || _disc is null
            || IsRetroAchievementsHardcore
            || _movieRecorder is not null
            || _moviePlaybackSource is not null)
        {
            return;
        }

        if (DateTimeOffset.UtcNow - _lastAutoSaveUtc
            < TimeSpan.FromSeconds(_settings.ResolveAutoSaveIntervalSeconds()))
        {
            return;
        }

        WriteAutoSave("interval");
    }

    /// <summary>
    /// Writes the rolling autosave when the feature is enabled and a disc is loaded.
    /// </summary>
    /// <param name="reason">Short reason used in the log: pause, exit, or interval.</param>
    private void WriteAutoSave(string reason)
    {
        if (!_settings.AutoSaveEnabled
            || !_gameSessionActive
            || _machine is null
            || _disc is null
            || _runner is null
            || _machine.Cdrom.OdeSaveStateBlocked
            || IsRetroAchievementsHardcore
            || _movieRecorder is not null
            || _moviePlaybackSource is not null)
        {
            return;
        }

        if (_machine.FramesExecuted == _lastAutoSaveFrame && _autoSave.Exists)
        {
            return;
        }

        try
        {
            byte[]? progress = _achievements?.ExportProgress();
            _runner.Invoke(() => _autoSave.Save(
                _machine,
                _gameId,
                _gameName,
                progress,
                _patchSetHash));
            _lastAutoSaveFrame = _machine.FramesExecuted;
            _lastAutoSaveUtc = DateTimeOffset.UtcNow;
            UpdateAutoSaveMenu();
            RefreshContinueShelf();
            _logger.ForCategory(LogCategory.State).Information(
                "Autosave written on {Reason} at frame {Frame} for {Game}.",
                reason,
                _lastAutoSaveFrame,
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
            _lastAutoSaveUtc = DateTimeOffset.UtcNow;
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "Autosave failed on {Reason}.",
                reason);
        }
    }

    private void UpdateAutoSaveMenu()
    {
        var available = _autoSave.Exists;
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
        _slots.Previous();
        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"Selected slot {_slots.CurrentSlot + 1}.";
        ShowOsd($"Selected slot {_slots.CurrentSlot + 1}");
    }

    private void OnNextSlot(object? sender, RoutedEventArgs e)
    {
        SelectNextSlot();
    }

    private void SelectNextSlot()
    {
        _slots.Next();
        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"Selected slot {_slots.CurrentSlot + 1}.";
        ShowOsd($"Selected slot {_slots.CurrentSlot + 1}");
    }

    private void PersistSlot()
    {
        _settings.SaveSlot = _slots.CurrentSlot;
        SettingsPersistence.Save(_settings);
    }

    private void UpdateSlotText()
    {
        SlotText.Text = $"Slot {_slots.CurrentSlot + 1}/{_slots.SlotCount}";
    }

    /// <summary>
    /// Recreates the slot and autosave managers for the current game after a disc open, a
    /// save-directory change, or a slot-count change.
    /// </summary>
    private void RefreshSaveStateManagers()
    {
        _settings.SaveDirectory = _settings.ResolveSaveDirectory();
        _settings.SaveSlotCount = Math.Clamp(_settings.SaveSlotCount, 1, 100);
        SaveStateLayout.MigrateLegacyLayout(_settings.SaveDirectory);
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            _slots = new SaveStateSlotManager(_settings.SaveDirectory, _settings.SaveSlotCount);
            _autoSave = new AutoSaveManager(_settings.SaveDirectory);
        }
        else
        {
            _slots = SaveStateSlotManager.ForGame(
                _settings.SaveDirectory,
                _gameId,
                _settings.SaveSlotCount);
            _autoSave = AutoSaveManager.ForGame(_settings.SaveDirectory, _gameId);
        }

        _slots.Select(Math.Clamp(_settings.SaveSlot, 0, _slots.SlotCount - 1));
        _lastAutoSaveFrame = -1;
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        UpdateSlotText();
        UpdateAutoSaveMenu();
    }
}
