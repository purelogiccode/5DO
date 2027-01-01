using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;
using FiveDo.Machine;
using FiveDo.Tests.TestUtilities;

namespace FiveDo.Tests.Frontend;

public sealed class SaveStateControllerTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [Fact]
    public void Constructor_ResolvesManagersAndClampsSelection()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path, slotCount: 500, saveSlot: 999);

        var controller = new SaveStateController(settings, Start);

        Assert.Equal(100, settings.SaveSlotCount);
        Assert.Equal(100, controller.SlotCount);
        Assert.Equal(99, controller.CurrentSlot);
        Assert.Equal(Path.GetFullPath(directory.Path), controller.Slots.Directory);
        Assert.False(controller.Slots.IsPerGame);
        Assert.Equal(Path.Combine(Path.GetFullPath(directory.Path), "autosave"), controller.AutoSave.Directory);
        Assert.Equal(-1, controller.LastAutoSaveFrame);
        Assert.Equal(Start, controller.LastAutoSaveUtc);
    }

    [Fact]
    public void SelectNextAndPrevious_WrapSlotSelection()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path, slotCount: 3, saveSlot: 0);
        var controller = new SaveStateController(settings, Start);

        Assert.Equal(1, controller.SelectNextSlot());
        Assert.Equal(2, controller.SelectNextSlot());
        Assert.Equal(0, controller.SelectNextSlot());
        Assert.Equal(2, controller.SelectPreviousSlot());
        Assert.Equal(1, controller.SelectSlot(1));
        Assert.Equal(1, controller.CurrentSlot);
    }

    [Fact]
    public void RefreshManagers_WithGameIdScopesDirectoryAndResetsAutoSaveTracking()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path, slotCount: 4, saveSlot: 2);
        var controller = new SaveStateController(settings, Start);
        controller.RecordAutoSaveWritten(120, Start.AddSeconds(5));

        DateTimeOffset refreshedAt = Start.AddMinutes(2);
        controller.RefreshManagers(settings, "ABCD1234EF", refreshedAt);

        Assert.True(controller.Slots.IsPerGame);
        Assert.Equal("ABCD1234", controller.Slots.GameId);
        Assert.True(controller.AutoSave.IsPerGame);
        Assert.Equal("ABCD1234", controller.AutoSave.GameId);
        Assert.Equal(4, controller.SlotCount);
        Assert.Equal(2, controller.CurrentSlot);
        Assert.Equal(-1, controller.LastAutoSaveFrame);
        Assert.Equal(refreshedAt, controller.LastAutoSaveUtc);
    }

    [Fact]
    public void PlanSaveState_RefusesWithoutMachine()
    {
        using var directory = new TempDirectory();
        var controller = new SaveStateController(CreateSettings(directory.Path), Start);

        SaveStateSavePlan refused = controller.PlanSaveState(hasMachine: false);
        SaveStateSavePlan allowed = controller.PlanSaveState(hasMachine: true);

        Assert.False(refused.Allowed);
        Assert.Equal("Nothing to save.", refused.Message);
        Assert.True(allowed.Allowed);
    }

    [Fact]
    public void PlanLoadSlot_AppliesNetplayHardcoreAndEmptyRefusals()
    {
        using var directory = new TempDirectory();
        var controller = new SaveStateController(CreateSettings(directory.Path), Start);

        SaveStateLoadPlan netplay = controller.PlanLoadSlot(
            0,
            manager: null,
            netplayActive: true,
            hardcore: false,
            hasMachine: true);
        Assert.False(netplay.Allowed);
        Assert.Equal(SaveStateLoadRefusal.NetplayActive, netplay.Refusal);
        Assert.False(netplay.ReportStatus);
        Assert.Equal("Stop the netplay session before loading a state.", netplay.Message);

        SaveStateLoadPlan hardcore = controller.PlanLoadSlot(
            0,
            manager: null,
            netplayActive: false,
            hardcore: true,
            hasMachine: true);
        Assert.False(hardcore.Allowed);
        Assert.Equal(SaveStateLoadRefusal.Hardcore, hardcore.Refusal);
        Assert.True(hardcore.ReportStatus);
        Assert.Equal("Save states are disabled in RetroAchievements hardcore mode.", hardcore.Message);

        SaveStateLoadPlan noMachine = controller.PlanLoadSlot(
            1,
            manager: null,
            netplayActive: false,
            hardcore: false,
            hasMachine: false);
        Assert.False(noMachine.Allowed);
        Assert.Equal(SaveStateLoadRefusal.EmptySlot, noMachine.Refusal);
        Assert.True(noMachine.ReportStatus);
        Assert.Equal("Slot 2 is empty.", noMachine.Message);

        Directory.CreateDirectory(controller.Slots.Directory);
        File.WriteAllBytes(controller.Slots.GetStatePath(1), [1]);
        SaveStateLoadPlan allowed = controller.PlanLoadSlot(
            1,
            manager: null,
            netplayActive: false,
            hardcore: false,
            hasMachine: true);
        Assert.True(allowed.Allowed);
        Assert.Equal(SaveStateLoadRefusal.None, allowed.Refusal);
        Assert.Same(controller.Slots, allowed.Source);
    }

    [Fact]
    public void PlanLoadSlot_UsesManagerOverrideForContinueShelfStates()
    {
        using var directory = new TempDirectory();
        using var otherDirectory = new TempDirectory();
        var controller = new SaveStateController(CreateSettings(directory.Path), Start);
        var external = new SaveStateSlotManager(otherDirectory.Path, 2);
        Directory.CreateDirectory(external.Directory);
        File.WriteAllBytes(external.GetStatePath(0), [1]);

        SaveStateLoadPlan plan = controller.PlanLoadSlot(
            0,
            external,
            netplayActive: false,
            hardcore: false,
            hasMachine: true);

        Assert.True(plan.Allowed);
        Assert.Same(external, plan.Source);
    }

    [Fact]
    public void PlanResumeAutoSave_ReportsMachineHardcoreAndMissingRefusals()
    {
        using var directory = new TempDirectory();
        var controller = new SaveStateController(CreateSettings(directory.Path), Start);

        AutoSaveResumePlan noMachine = controller.PlanResumeAutoSave(
            source: null,
            hardcore: false,
            hasMachine: false,
            hasRunner: true);
        Assert.False(noMachine.Allowed);
        Assert.Equal(AutoSaveResumeRefusal.NoMachineOrRunner, noMachine.Refusal);
        Assert.Equal("Open a disc before resuming an autosave.", noMachine.Message);
        Assert.False(noMachine.ShowOsdWhenAnnounced);

        AutoSaveResumePlan hardcore = controller.PlanResumeAutoSave(
            source: null,
            hardcore: true,
            hasMachine: true,
            hasRunner: true);
        Assert.False(hardcore.Allowed);
        Assert.Equal(AutoSaveResumeRefusal.Hardcore, hardcore.Refusal);
        Assert.Equal("Autosave restore is disabled in RetroAchievements hardcore mode.", hardcore.Message);
        Assert.True(hardcore.ShowOsdWhenAnnounced);

        AutoSaveResumePlan missing = controller.PlanResumeAutoSave(
            source: null,
            hardcore: false,
            hasMachine: true,
            hasRunner: true);
        Assert.False(missing.Allowed);
        Assert.Equal(AutoSaveResumeRefusal.Missing, missing.Refusal);
        Assert.Equal("No autosave is available.", missing.Message);
        Assert.False(missing.ShowOsdWhenAnnounced);

        Directory.CreateDirectory(controller.AutoSave.Directory);
        File.WriteAllBytes(controller.AutoSave.StatePath, [1]);
        AutoSaveResumePlan allowed = controller.PlanResumeAutoSave(
            source: null,
            hardcore: false,
            hasMachine: true,
            hasRunner: true);
        Assert.True(allowed.Allowed);
        Assert.Equal(AutoSaveResumeRefusal.None, allowed.Refusal);
        Assert.Same(controller.AutoSave, allowed.AutoSave);
    }

    [Fact]
    public void EvaluateAutoSave_GatesIntervalAndDeduplicatesUnchangedFrames()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path);
        settings.AutoSaveIntervalSeconds = AppSettings.MinAutoSaveIntervalSeconds;
        var controller = new SaveStateController(settings, Start);

        AutoSaveDecision tooEarly = controller.EvaluateAutoSave(Context(
            settings,
            Start.AddSeconds(AppSettings.MinAutoSaveIntervalSeconds - 1),
            AutoSaveTrigger.Interval,
            running: true));
        Assert.False(tooEarly.ShouldWrite);
        Assert.Equal(AutoSaveSkipReason.IntervalNotElapsed, tooEarly.SkipReason);

        DateTimeOffset due = Start.AddSeconds(AppSettings.MinAutoSaveIntervalSeconds);
        AutoSaveDecision ready = controller.EvaluateAutoSave(Context(
            settings,
            due,
            AutoSaveTrigger.Interval,
            running: true,
            machineFrame: 10));
        Assert.True(ready.ShouldWrite);
        Assert.Equal(AutoSaveSkipReason.None, ready.SkipReason);

        controller.RecordAutoSaveWritten(10, due);
        Directory.CreateDirectory(controller.AutoSave.Directory);
        File.WriteAllBytes(controller.AutoSave.StatePath, [1]);

        AutoSaveDecision duplicate = controller.EvaluateAutoSave(Context(
            settings,
            due.AddSeconds(AppSettings.MinAutoSaveIntervalSeconds),
            AutoSaveTrigger.Interval,
            running: true,
            machineFrame: 10));
        Assert.False(duplicate.ShouldWrite);
        Assert.Equal(AutoSaveSkipReason.Unchanged, duplicate.SkipReason);

        AutoSaveDecision advanced = controller.EvaluateAutoSave(Context(
            settings,
            due.AddSeconds(AppSettings.MinAutoSaveIntervalSeconds),
            AutoSaveTrigger.Interval,
            running: true,
            machineFrame: 11));
        Assert.True(advanced.ShouldWrite);
    }

    [Fact]
    public void EvaluateAutoSave_BlocksDisabledHardcoreMovieOdeAndSessionStates()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path);
        var controller = new SaveStateController(settings, Start);
        DateTimeOffset now = Start.AddSeconds(AppSettings.DefaultAutoSaveIntervalSeconds + 1);
        var disabledSettings = CreateSettings(directory.Path);
        disabledSettings.AutoSaveEnabled = false;

        Assert.Equal(
            AutoSaveSkipReason.Disabled,
            controller.EvaluateAutoSave(Context(disabledSettings, now)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.NotRunning,
            controller.EvaluateAutoSave(Context(settings, now, AutoSaveTrigger.Interval, running: false)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.Hardcore,
            controller.EvaluateAutoSave(Context(settings, now, hardcore: true)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.MovieActive,
            controller.EvaluateAutoSave(Context(settings, now, movie: true)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.OdeSaveStateBlocked,
            controller.EvaluateAutoSave(Context(settings, now, odeBlocked: true)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.SessionInactive,
            controller.EvaluateAutoSave(Context(settings, now, sessionActive: false)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.NoMachine,
            controller.EvaluateAutoSave(Context(settings, now, hasMachine: false)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.NoDisc,
            controller.EvaluateAutoSave(Context(settings, now, hasDisc: false)).SkipReason);
        Assert.Equal(
            AutoSaveSkipReason.NoRunner,
            controller.EvaluateAutoSave(Context(settings, now, hasRunner: false)).SkipReason);
    }

    [Fact]
    public void EvaluateAutoSave_PauseTriggerCanWriteAfterRunningClears()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path);
        var controller = new SaveStateController(settings, Start);

        AutoSaveDecision decision = controller.EvaluateAutoSave(Context(
            settings,
            Start,
            running: false));

        Assert.True(decision.ShouldWrite);
    }

    [Fact]
    public void RecordAutoSaveFailure_AdvancesIntervalWithoutClearingSavedFrame()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path);
        var controller = new SaveStateController(settings, Start);
        controller.RecordAutoSaveWritten(5, Start);
        DateTimeOffset failedAt = Start.AddSeconds(30);

        controller.RecordAutoSaveFailure(failedAt);

        Assert.Equal(5, controller.LastAutoSaveFrame);
        Assert.Equal(failedAt, controller.LastAutoSaveUtc);

        controller.MarkAutoSaveIntervalStart(Start.AddSeconds(40));
        Assert.Equal(5, controller.LastAutoSaveFrame);
        Assert.Equal(Start.AddSeconds(40), controller.LastAutoSaveUtc);

        controller.ClearAutoSaveFrame();
        Assert.Equal(-1, controller.LastAutoSaveFrame);

        controller.MarkAutoSaveLoaded(42, failedAt);
        Assert.Equal(42, controller.LastAutoSaveFrame);
        Assert.Equal(failedAt, controller.LastAutoSaveUtc);

        controller.ResetAutoSaveTracking(Start.AddSeconds(50));
        Assert.Equal(-1, controller.LastAutoSaveFrame);
        Assert.Equal(Start.AddSeconds(50), controller.LastAutoSaveUtc);
    }

    [Fact]
    public void FindNewestManualSlot_ReturnsNullForMissingGameOrEmptyLibrary()
    {
        using var directory = new TempDirectory();
        var controller = new SaveStateController(CreateSettings(directory.Path), Start);

        Assert.Null(controller.FindNewestManualSlot(null));
        Assert.Null(controller.FindNewestManualSlot("  "));
        Assert.Null(controller.FindNewestManualSlot("ABCD1234"));
    }

    [Fact]
    public void FindNewestManualSlot_NormalizesFullGameIdAgainstShortHeader()
    {
        using var directory = new TempDirectory();
        var settings = CreateSettings(directory.Path, slotCount: 3, saveSlot: 0);
        SaveStateSlotManager manager = SaveStateSlotManager.ForGame(directory.Path, "9F7D72BC", 3);
        FiveDoMachine machine = CreateMachine();
        machine.RunFrames(2);
        manager.Save(machine, "9F7D72BC", "Alone in the Dark");
        var controller = new SaveStateController(settings, Start);
        controller.RefreshManagers(settings, "9F7D72BC11223344556677889900AABB", Start);

        SaveStateSlotInfo? newest = controller.FindNewestManualSlot("9F7D72BC11223344556677889900AABB");

        Assert.NotNull(newest);
        Assert.Equal(0, newest.Slot);
    }

    private static FiveDoMachine CreateMachine()
    {
        var machine = new FiveDoMachine();
        machine.LoadBios(BuildSyntheticRom());
        machine.Reset();
        return machine;
    }

    private static byte[] BuildSyntheticRom()
    {
        var program = new[]
        {
            ArmTestAssembler.Mov(0, 0x03300000),
            ArmTestAssembler.Mov(1, 0xb0000),
            ArmTestAssembler.StrImmediate(1, 0, 0x580),
            ArmTestAssembler.Mov(2, 0x03200000),
            ArmTestAssembler.AddImmediate(2, 2, 0x2000),
            ArmTestAssembler.Mvn(3, 0),
            ArmTestAssembler.StrImmediate(3, 2),
            ArmTestAssembler.Branch(0x03000018, 0x03000018),
        };

        var rom = new byte[EmulatorConstants.RomBankSize];
        for (var i = 0; i < program.Length; i++)
        {
            var offset = i * 4;
            var word = program[i];
            rom[offset] = (byte)(word >> 24);
            rom[offset + 1] = (byte)(word >> 16);
            rom[offset + 2] = (byte)(word >> 8);
            rom[offset + 3] = (byte)word;
        }

        return rom;
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-save-state-controller-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static AppSettings CreateSettings(
        string saveDirectory,
        int slotCount = 5,
        int saveSlot = 2)
    {
        return new AppSettings
        {
            SaveDirectory = saveDirectory,
            SaveSlotCount = slotCount,
            SaveSlot = saveSlot,
            AutoSaveEnabled = true,
        };
    }

    private static AutoSaveContext Context(
        AppSettings settings,
        DateTimeOffset now,
        AutoSaveTrigger trigger = AutoSaveTrigger.Pause,
        bool running = false,
        bool sessionActive = true,
        bool hasMachine = true,
        bool hasDisc = true,
        bool hasRunner = true,
        bool hardcore = false,
        bool movie = false,
        bool odeBlocked = false,
        long machineFrame = 10)
    {
        return new AutoSaveContext(
            trigger,
            settings,
            now,
            running,
            sessionActive,
            hasMachine,
            hasDisc,
            hasRunner,
            hardcore,
            movie,
            odeBlocked,
            machineFrame);
    }
}
