using System;
using System.Linq;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Why an autosave opportunity was accepted or skipped.</summary>
internal enum AutoSaveSkipReason
{
    /// <summary>The autosave should be written.</summary>
    None,

    /// <summary>Autosave is disabled in settings.</summary>
    Disabled,

    /// <summary>The interval trigger requires a running session.</summary>
    NotRunning,

    /// <summary>No machine is loaded.</summary>
    NoMachine,

    /// <summary>No disc image is loaded.</summary>
    NoDisc,

    /// <summary>No game session is active.</summary>
    SessionInactive,

    /// <summary>No core runner is available to invoke the save.</summary>
    NoRunner,

    /// <summary>RetroAchievements hardcore mode blocks save states.</summary>
    Hardcore,

    /// <summary>Movie recording or playback blocks autosave.</summary>
    MovieActive,

    /// <summary>The ODE session marks save states blocked.</summary>
    OdeSaveStateBlocked,

    /// <summary>The configured autosave interval has not elapsed.</summary>
    IntervalNotElapsed,

    /// <summary>The machine frame and existing autosave match the last write.</summary>
    Unchanged,
}

/// <summary>Identifies when an autosave opportunity is evaluated.</summary>
internal enum AutoSaveTrigger
{
    /// <summary>Periodic timer tick.</summary>
    Interval,

    /// <summary>Emulation pause.</summary>
    Pause,

    /// <summary>Application exit.</summary>
    Exit,
}

/// <summary>Inputs for one autosave scheduling decision.</summary>
internal readonly record struct AutoSaveContext(
    AutoSaveTrigger Trigger,
    AppSettings Settings,
    DateTimeOffset Now,
    bool Running,
    bool GameSessionActive,
    bool HasMachine,
    bool HasDisc,
    bool HasRunner,
    bool HardcoreBlocked,
    bool MovieActive,
    bool OdeSaveStateBlocked,
    long MachineFrame);

/// <summary>Result of evaluating an autosave opportunity.</summary>
internal sealed record AutoSaveDecision(bool ShouldWrite, AutoSaveSkipReason SkipReason)
{
    /// <summary>Gets the decision to write the autosave.</summary>
    public static AutoSaveDecision Write { get; } = new(true, AutoSaveSkipReason.None);

    /// <summary>Creates a decision to skip the autosave.</summary>
    /// <param name="reason">Why the autosave should be skipped.</param>
    /// <returns>A skip decision.</returns>
    public static AutoSaveDecision Skip(AutoSaveSkipReason reason)
    {
        return new AutoSaveDecision(false, reason);
    }
}

/// <summary>Result of checking whether a manual save can be written.</summary>
internal sealed record SaveStateSavePlan(bool Allowed, string Message)
{
    /// <summary>Gets the plan allowing the save.</summary>
    public static SaveStateSavePlan Allow { get; } = new(true, string.Empty);

    /// <summary>Creates a refusal plan.</summary>
    /// <param name="message">User-facing refusal message.</param>
    /// <returns>A refusal plan.</returns>
    public static SaveStateSavePlan Refuse(string message)
    {
        return new SaveStateSavePlan(false, message);
    }
}

/// <summary>Why a save-state load was refused.</summary>
internal enum SaveStateLoadRefusal
{
    /// <summary>The load may proceed.</summary>
    None,

    /// <summary>Netplay is active.</summary>
    NetplayActive,

    /// <summary>RetroAchievements hardcore mode blocks save states.</summary>
    Hardcore,

    /// <summary>No machine or slot state is available.</summary>
    EmptySlot,
}

/// <summary>Result of checking whether a save slot may be loaded.</summary>
internal sealed record SaveStateLoadPlan(
    bool Allowed,
    SaveStateSlotManager? Source,
    SaveStateLoadRefusal Refusal,
    string Message)
{
    /// <summary>Gets a value indicating whether the refusal also updates the status line.</summary>
    public bool ReportStatus => Refusal is SaveStateLoadRefusal.Hardcore or SaveStateLoadRefusal.EmptySlot;
}

/// <summary>Why an autosave restore was refused.</summary>
internal enum AutoSaveResumeRefusal
{
    /// <summary>The restore may proceed.</summary>
    None,

    /// <summary>No machine or core runner is available.</summary>
    NoMachineOrRunner,

    /// <summary>RetroAchievements hardcore mode blocks autosave restore.</summary>
    Hardcore,

    /// <summary>No autosave file exists.</summary>
    Missing,
}

/// <summary>Result of checking whether the rolling autosave may be restored.</summary>
internal sealed record AutoSaveResumePlan(
    bool Allowed,
    AutoSaveManager AutoSave,
    AutoSaveResumeRefusal Refusal,
    string Message,
    bool ShowOsdWhenAnnounced);

/// <summary>
/// Owns the desktop shell's save-slot and autosave managers, slot selection, autosave
/// timing state, and scheduling/refusal decisions.
/// </summary>
/// <remarks>
/// Machine access, runner invocation, dialogs, settings persistence, and OSD/status
/// presentation stay in <c>MainWindow</c>; this controller owns manager lifecycle and
/// produces structured plans/results for the window to execute.
/// </remarks>
internal sealed class SaveStateController
{
    private SaveStateSlotManager _slots;
    private AutoSaveManager _autoSave;
    private long _lastAutoSaveFrame = -1;
    private DateTimeOffset _lastAutoSaveUtc;

    /// <summary>Initializes the manager lifecycle for the initial settings.</summary>
    /// <param name="settings">Settings providing the initial save directory and slot count.</param>
    /// <param name="now">Current time used for autosave interval tracking.</param>
    public SaveStateController(AppSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _slots = null!;
        _autoSave = null!;
        RefreshManagers(settings, gameId: null, now);
    }

    /// <summary>Gets the current numbered save-slot manager.</summary>
    public SaveStateSlotManager Slots => _slots;

    /// <summary>Gets the current rolling autosave manager.</summary>
    public AutoSaveManager AutoSave => _autoSave;

    /// <summary>Gets the selected slot index.</summary>
    public int CurrentSlot => _slots.CurrentSlot;

    /// <summary>Gets the number of available save slots.</summary>
    public int SlotCount => _slots.SlotCount;

    /// <summary>Gets the machine frame of the last autosave write or restore.</summary>
    public long LastAutoSaveFrame => _lastAutoSaveFrame;

    /// <summary>Gets the timestamp of the last autosave attempt or write.</summary>
    public DateTimeOffset LastAutoSaveUtc => _lastAutoSaveUtc;

    /// <summary>
    /// Resolves the save directory, clamps the slot count, migrates legacy layouts, and
    /// recreates the slot and autosave managers for the current game.
    /// </summary>
    /// <param name="settings">Settings providing the save directory, slot count, and saved slot.</param>
    /// <param name="gameId">Current game ID, or empty/null for the unscoped root manager.</param>
    /// <param name="now">Timestamp used for the reset autosave schedule.</param>
    public void RefreshManagers(AppSettings settings, string? gameId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.SaveDirectory = settings.ResolveSaveDirectory();
        settings.SaveSlotCount = Math.Clamp(settings.SaveSlotCount, 1, 100);
        SaveStateLayout.MigrateLegacyLayout(settings.SaveDirectory);
        if (string.IsNullOrWhiteSpace(gameId))
        {
            _slots = new SaveStateSlotManager(settings.SaveDirectory, settings.SaveSlotCount);
            _autoSave = new AutoSaveManager(settings.SaveDirectory);
        }
        else
        {
            _slots = SaveStateSlotManager.ForGame(
                settings.SaveDirectory,
                gameId,
                settings.SaveSlotCount);
            _autoSave = AutoSaveManager.ForGame(settings.SaveDirectory, gameId);
        }

        _slots.Select(Math.Clamp(settings.SaveSlot, 0, _slots.SlotCount - 1));
        _lastAutoSaveFrame = -1;
        _lastAutoSaveUtc = now;
    }

    /// <summary>Selects a slot index.</summary>
    /// <param name="slot">Zero-based slot index.</param>
    /// <returns>The selected slot.</returns>
    public int SelectSlot(int slot)
    {
        return _slots.Select(slot);
    }

    /// <summary>Advances to the next save slot, wrapping at the end.</summary>
    /// <returns>The selected slot.</returns>
    public int SelectNextSlot()
    {
        return _slots.Next();
    }

    /// <summary>Moves to the previous save slot, wrapping at the start.</summary>
    /// <returns>The selected slot.</returns>
    public int SelectPreviousSlot()
    {
        return _slots.Previous();
    }

    /// <summary>Checks whether a manual save can be written.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <returns>The save plan with refusal guidance when unavailable.</returns>
    public SaveStateSavePlan PlanSaveState(bool hasMachine)
    {
        return hasMachine
            ? SaveStateSavePlan.Allow
            : SaveStateSavePlan.Refuse("Nothing to save.");
    }

    /// <summary>Checks whether a slot may be loaded.</summary>
    /// <param name="slot">Zero-based slot index.</param>
    /// <param name="manager">Optional manager override, such as a Continue-shelf slot.</param>
    /// <param name="netplayActive">Whether netplay is active.</param>
    /// <param name="hardcore">Whether RetroAchievements hardcore mode is active.</param>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <returns>The load plan with refusal details.</returns>
    public SaveStateLoadPlan PlanLoadSlot(
        int slot,
        SaveStateSlotManager? manager,
        bool netplayActive,
        bool hardcore,
        bool hasMachine)
    {
        SaveStateSlotManager source = manager ?? _slots;
        if (netplayActive)
        {
            return new SaveStateLoadPlan(
                false,
                source,
                SaveStateLoadRefusal.NetplayActive,
                "Stop the netplay session before loading a state.");
        }

        if (hardcore)
        {
            return new SaveStateLoadPlan(
                false,
                source,
                SaveStateLoadRefusal.Hardcore,
                "Save states are disabled in RetroAchievements hardcore mode.");
        }

        if (!hasMachine || !source.Exists(slot))
        {
            return new SaveStateLoadPlan(
                false,
                source,
                SaveStateLoadRefusal.EmptySlot,
                $"Slot {slot + 1} is empty.");
        }

        return new SaveStateLoadPlan(true, source, SaveStateLoadRefusal.None, string.Empty);
    }

    /// <summary>Finds the newest existing manual slot for a game ID.</summary>
    /// <param name="gameId">Game ID to match.</param>
    /// <returns>The newest slot, or <see langword="null"/> when none exists.</returns>
    public SaveStateSlotInfo? FindNewestManualSlot(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalizedGameId = SaveSlotQuery.NormalizeGameId(gameId);
        return _slots.List()
            .Where(slot => slot.Exists
                && slot.SavedAtUtc is not null
                && string.Equals(
                    SaveSlotQuery.NormalizeGameId(slot.GameId),
                    normalizedGameId,
                    StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(slot => slot.SavedAtUtc)
            .FirstOrDefault();
    }

    /// <summary>Checks whether the rolling autosave may be restored.</summary>
    /// <param name="source">Optional autosave manager override.</param>
    /// <param name="hardcore">Whether RetroAchievements hardcore mode is active.</param>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="hasRunner">Whether the core runner is available.</param>
    /// <returns>The restore plan with refusal details.</returns>
    public AutoSaveResumePlan PlanResumeAutoSave(
        AutoSaveManager? source,
        bool hardcore,
        bool hasMachine,
        bool hasRunner)
    {
        AutoSaveManager autoSave = source ?? _autoSave;
        if (!hasMachine || !hasRunner)
        {
            return new AutoSaveResumePlan(
                false,
                autoSave,
                AutoSaveResumeRefusal.NoMachineOrRunner,
                "Open a disc before resuming an autosave.",
                ShowOsdWhenAnnounced: false);
        }

        if (hardcore)
        {
            return new AutoSaveResumePlan(
                false,
                autoSave,
                AutoSaveResumeRefusal.Hardcore,
                "Autosave restore is disabled in RetroAchievements hardcore mode.",
                ShowOsdWhenAnnounced: true);
        }

        if (!autoSave.Exists)
        {
            return new AutoSaveResumePlan(
                false,
                autoSave,
                AutoSaveResumeRefusal.Missing,
                "No autosave is available.",
                ShowOsdWhenAnnounced: false);
        }

        return new AutoSaveResumePlan(
            true,
            autoSave,
            AutoSaveResumeRefusal.None,
            string.Empty,
            ShowOsdWhenAnnounced: false);
    }

    /// <summary>Evaluates whether an autosave trigger should write now.</summary>
    /// <param name="context">Current session, machine, and timing state.</param>
    /// <returns>The scheduling decision.</returns>
    public AutoSaveDecision EvaluateAutoSave(AutoSaveContext context)
    {
        if (context.Settings is null)
        {
            throw new ArgumentNullException(nameof(context), "The autosave context must include settings.");
        }

        if (!context.Settings.AutoSaveEnabled)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.Disabled);
        }

        if (context.Trigger == AutoSaveTrigger.Interval)
        {
            if (!context.Running)
            {
                return AutoSaveDecision.Skip(AutoSaveSkipReason.NotRunning);
            }

            if (!context.HasMachine)
            {
                return AutoSaveDecision.Skip(AutoSaveSkipReason.NoMachine);
            }

            if (!context.HasDisc)
            {
                return AutoSaveDecision.Skip(AutoSaveSkipReason.NoDisc);
            }

            if (context.HardcoreBlocked)
            {
                return AutoSaveDecision.Skip(AutoSaveSkipReason.Hardcore);
            }

            if (context.MovieActive)
            {
                return AutoSaveDecision.Skip(AutoSaveSkipReason.MovieActive);
            }

            if (context.Now - _lastAutoSaveUtc
                < TimeSpan.FromSeconds(context.Settings.ResolveAutoSaveIntervalSeconds()))
            {
                return AutoSaveDecision.Skip(AutoSaveSkipReason.IntervalNotElapsed);
            }
        }

        if (!context.GameSessionActive)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.SessionInactive);
        }

        if (!context.HasMachine)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.NoMachine);
        }

        if (!context.HasDisc)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.NoDisc);
        }

        if (!context.HasRunner)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.NoRunner);
        }

        if (context.OdeSaveStateBlocked)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.OdeSaveStateBlocked);
        }

        if (context.HardcoreBlocked)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.Hardcore);
        }

        if (context.MovieActive)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.MovieActive);
        }

        if (context.MachineFrame == _lastAutoSaveFrame && _autoSave.Exists)
        {
            return AutoSaveDecision.Skip(AutoSaveSkipReason.Unchanged);
        }

        return AutoSaveDecision.Write;
    }

    /// <summary>Records a successful autosave write.</summary>
    /// <param name="frame">Machine frame that was saved.</param>
    /// <param name="now">Write timestamp.</param>
    public void RecordAutoSaveWritten(long frame, DateTimeOffset now)
    {
        _lastAutoSaveFrame = frame;
        _lastAutoSaveUtc = now;
    }

    /// <summary>Records a failed autosave write attempt without changing the saved frame.</summary>
    /// <param name="now">Attempt timestamp.</param>
    public void RecordAutoSaveFailure(DateTimeOffset now)
    {
        _lastAutoSaveUtc = now;
    }

    /// <summary>Records a restored state (autosave or manual slot) as the new autosave baseline.</summary>
    /// <param name="frame">Machine frame after the load.</param>
    /// <param name="now">Restore timestamp.</param>
    public void MarkAutoSaveLoaded(long frame, DateTimeOffset now)
    {
        _lastAutoSaveFrame = frame;
        _lastAutoSaveUtc = now;
    }

    /// <summary>Resets the interval timer when a new emulation run starts.</summary>
    /// <param name="now">Start timestamp.</param>
    public void MarkAutoSaveIntervalStart(DateTimeOffset now)
    {
        _lastAutoSaveUtc = now;
    }

    /// <summary>Resets the saved-frame tracker and interval timer for a new disc session.</summary>
    /// <param name="now">Reset timestamp.</param>
    public void ResetAutoSaveTracking(DateTimeOffset now)
    {
        _lastAutoSaveFrame = -1;
        _lastAutoSaveUtc = now;
    }

    /// <summary>Clears the remembered autosave frame after deletion.</summary>
    public void ClearAutoSaveFrame()
    {
        _lastAutoSaveFrame = -1;
    }
}
