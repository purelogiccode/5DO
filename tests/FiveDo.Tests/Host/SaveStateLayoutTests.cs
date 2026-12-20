using System;
using System.IO;
using System.Linq;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Machine;
using FiveDo.Tests.TestUtilities;

namespace FiveDo.Tests.Host;

public sealed class SaveStateLayoutTests
{
    [Fact]
    public void MigrateLegacyLayout_MovesManualSlotsAndAutosaveIntoGameDirectories()
    {
        using var directory = new TempDirectory();
        var legacySlots = new SaveStateSlotManager(directory.Path, slotCount: 2);
        var legacyAutoSave = new AutoSaveManager(directory.Path);
        FiveDoMachine machine = CreateMachine();
        machine.RunFrames(3);
        legacySlots.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);
        legacySlots.Save(machine, "D7672550", "Road Rash", slot: 1);
        legacyAutoSave.Save(machine, "9F7D72BC", "Alone in the Dark");

        int migrated = SaveStateLayout.MigrateLegacyLayout(directory.Path);

        Assert.Equal(3, migrated);
        Assert.False(File.Exists(Path.Combine(directory.Path, "slot-00.tdos")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "slot-01.tdos")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "autosave", "slot-00.tdos")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "9F7D72BC", "slot-00.tdos")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "9F7D72BC", "slot-00.json")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "9F7D72BC", "slot-00.png")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "D7672550", "slot-01.tdos")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "9F7D72BC", "autosave", "slot-00.tdos")));

        SaveStateSlotManager alone = SaveStateSlotManager.ForGame(directory.Path, "9F7D72BC", 2);
        SaveStateSlotManager roadRash = SaveStateSlotManager.ForGame(directory.Path, "D7672550", 2);
        Assert.True(alone.Exists(0));
        Assert.False(alone.Exists(1));
        Assert.True(roadRash.Exists(1));
        Assert.False(roadRash.Exists(0));

        AutoSaveManager autoSave = AutoSaveManager.ForGame(directory.Path, "9F7D72BC");
        Assert.True(autoSave.Exists);
        Assert.EndsWith(
            Path.Combine("9F7D72BC", "autosave", "slot-00.tdos"),
            autoSave.StatePath,
            StringComparison.Ordinal);
        Assert.False(AutoSaveManager.ForGame(directory.Path, "D7672550").Exists);

        FiveDoMachine loaded = CreateMachine();
        alone.Load(loaded, slot: 0, expectedGameId: "9F7D72BC");
        Assert.Equal(3, loaded.FramesExecuted);
    }

    [Fact]
    public void MigrateLegacyLayout_DoesNotOverwriteAnExistingPerGameSlot()
    {
        using var directory = new TempDirectory();
        var legacySlots = new SaveStateSlotManager(directory.Path, slotCount: 1);
        FiveDoMachine machine = CreateMachine();
        legacySlots.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);
        string legacyState = legacySlots.GetStatePath(0);
        string existingDirectory = SaveStateLayout.GetGameDirectory(directory.Path, "9F7D72BC");
        Directory.CreateDirectory(existingDirectory);
        string existingState = Path.Combine(existingDirectory, "slot-00.tdos");
        File.WriteAllBytes(existingState, [1, 2, 3, 4]);

        int migrated = SaveStateLayout.MigrateLegacyLayout(directory.Path);

        Assert.Equal(0, migrated);
        Assert.True(File.Exists(legacyState));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(existingState));
    }

    [Fact]
    public void AutoSaveManager_ForGame_KeepsRollingAutosavesSeparate()
    {
        using var directory = new TempDirectory();
        AutoSaveManager first = AutoSaveManager.ForGame(directory.Path, "9F7D72BC");
        AutoSaveManager second = AutoSaveManager.ForGame(directory.Path, "D7672550");
        FiveDoMachine firstMachine = CreateMachine();
        FiveDoMachine secondMachine = CreateMachine();
        firstMachine.RunFrames(3);
        secondMachine.RunFrames(7);

        first.Save(firstMachine, "9F7D72BC", "Alone in the Dark");
        second.Save(secondMachine, "D7672550", "Road Rash");

        Assert.True(first.IsPerGame);
        Assert.Equal("9F7D72BC", first.GameId);
        Assert.Equal(2, Directory.GetFiles(directory.Path, "slot-00.tdos", SearchOption.AllDirectories).Length);
        Assert.Equal(3, first.Inspect().FramesExecuted);
        Assert.Equal(7, second.Inspect().FramesExecuted);
        Assert.EndsWith(
            Path.Combine("D7672550", "autosave", "slot-00.tdos"),
            second.StatePath,
            StringComparison.Ordinal);

        FiveDoMachine loadedFirst = CreateMachine();
        FiveDoMachine loadedSecond = CreateMachine();
        string firstBios = StateInspector.ReadHeader(first.StatePath).BiosHash;
        string secondBios = StateInspector.ReadHeader(second.StatePath).BiosHash;
        Assert.True(first.TryLoad(loadedFirst, "9F7D72BC", firstBios, out _).Loaded);
        Assert.True(second.TryLoad(loadedSecond, "D7672550", secondBios, out _).Loaded);
        Assert.Equal(3, loadedFirst.FramesExecuted);
        Assert.Equal(7, loadedSecond.FramesExecuted);
    }

    [Fact]
    public void AutoSaveManager_AcceptsShortExpectedGameIdForFullHashState()
    {
        using var directory = new TempDirectory();
        AutoSaveManager manager = AutoSaveManager.ForGame(directory.Path, "9F7D72BC");
        FiveDoMachine machine = CreateMachine();
        machine.RunFrames(3);
        manager.Save(
            machine,
            "9F7D72BC0123456789ABCDEF01234567",
            "Alone in the Dark");
        string biosHash = StateInspector.ReadHeader(manager.StatePath).BiosHash;

        AutoSaveLoadResult result = manager.TryLoad(
            CreateMachine(),
            "9F7D72BC",
            biosHash,
            out _);

        Assert.True(result.Loaded, result.Message);
    }

    [Fact]
    public void MigrateLegacyLayout_DoesNotOverwriteExistingCompanionFiles()
    {
        using var directory = new TempDirectory();
        var legacy = new SaveStateSlotManager(directory.Path, slotCount: 1);
        FiveDoMachine machine = CreateMachine();
        legacy.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);
        string targetDirectory = SaveStateLayout.GetGameDirectory(directory.Path, "9F7D72BC");
        Directory.CreateDirectory(targetDirectory);
        string targetThumbnail = Path.Combine(targetDirectory, "slot-00.png");
        File.WriteAllBytes(targetThumbnail, [9, 9, 9]);

        int migrated = SaveStateLayout.MigrateLegacyLayout(directory.Path);

        Assert.Equal(1, migrated);
        Assert.Equal(new byte[] { 9, 9, 9 }, File.ReadAllBytes(targetThumbnail));
        Assert.True(File.Exists(Path.Combine(directory.Path, "slot-00.png")));
    }

    [Fact]
    public void EnumerateAllSlotManagers_IncludesPerGameDirectoriesAndSkipsUnrelatedFolders()
    {
        using var directory = new TempDirectory();
        SaveStateSlotManager first = SaveStateSlotManager.ForGame(directory.Path, "9F7D72BC", 2);
        SaveStateSlotManager second = SaveStateSlotManager.ForGame(directory.Path, "D7672550", 2);
        FiveDoMachine machine = CreateMachine();
        first.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);
        second.Save(machine, "D7672550", "Road Rash", slot: 1);
        Directory.CreateDirectory(Path.Combine(directory.Path, "notes"));

        var managers = SaveStateLayout.EnumerateAllSlotManagers(directory.Path, 2);
        var slots = SaveStateLayout.ListAllSlots(directory.Path, 2);

        Assert.Equal(2, managers.Count);
        Assert.Equal(2, slots.Count(slot => slot.Exists));
        Assert.Contains(slots, slot => string.Equals(slot.GameId, "9F7D72BC", StringComparison.Ordinal) && slot.Slot == 0);
        Assert.Contains(slots, slot => string.Equals(slot.GameId, "D7672550", StringComparison.Ordinal) && slot.Slot == 1);
        Assert.DoesNotContain(slots, slot => string.Equals(slot.GameId, "0BADF00D", StringComparison.Ordinal));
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
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fivedo-state-layout-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
