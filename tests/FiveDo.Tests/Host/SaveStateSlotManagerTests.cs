using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Machine;
using FiveDo.Tests.TestUtilities;

namespace FiveDo.Tests.Host;

public sealed class SaveStateSlotManagerTests
{
    [Fact]
    public void SaveAndLoad_RoundtripThroughASlot()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 4);
        FiveDoMachine machine = CreateMachine();
        machine.RunFrames(3);

        SaveStateSlotInfo saved = manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 2);

        Assert.Equal(2, saved.Slot);
        Assert.True(saved.Exists);
        Assert.Equal(3, saved.FramesExecuted);
        Assert.Equal("9F7D72BC", saved.GameId);
        Assert.Equal("Alone in the Dark", saved.GameName);
        Assert.NotNull(saved.SavedAtUtc);
        Assert.True(File.Exists(manager.GetStatePath(2)));
        Assert.True(File.Exists(manager.GetMetadataPath(2)));
        Assert.True(File.Exists(manager.GetThumbnailPath(2)));
        Assert.True(saved.HasThumbnail);
        Assert.False(File.Exists(manager.GetStatePath(2) + ".tmp"));
        Assert.False(File.Exists(manager.GetMetadataPath(2) + ".tmp"));
        Assert.Equal(2, manager.CurrentSlot);

        var expectedPc = machine.Cpu.ProgramCounter;
        machine.RunFrames(10);

        SaveStateSlotInfo loaded = manager.Load(machine, slot: 2, expectedGameId: "9F7D72BC");
        Assert.Equal(3, loaded.FramesExecuted);
        Assert.Equal(expectedPc, machine.Cpu.ProgramCounter);
        Assert.Equal(3, machine.FramesExecuted);
        Assert.Empty(machine.StateWarnings);
    }

    [Fact]
    public void ForGame_ScopesSlotsByNormalizedGameId()
    {
        using var directory = new TempDirectory();
        SaveStateSlotManager first = SaveStateSlotManager.ForGame(
            directory.Path,
            "9f7d72bc0123456789abcdef01234567",
            slotCount: 2);
        SaveStateSlotManager second = SaveStateSlotManager.ForGame(
            directory.Path,
            "d7672550",
            slotCount: 2);
        FiveDoMachine firstMachine = CreateMachine();
        FiveDoMachine secondMachine = CreateMachine();
        firstMachine.RunFrames(3);
        secondMachine.RunFrames(5);

        first.Save(firstMachine, "9F7D72BC", "Alone in the Dark", slot: 0);
        second.Save(secondMachine, "D7672550", "Road Rash", slot: 0);

        Assert.True(first.IsPerGame);
        Assert.Equal("9F7D72BC", first.GameId);
        Assert.Equal(Path.Combine(directory.Path, "9F7D72BC"), first.Directory);
        Assert.Equal(Path.Combine(directory.Path, "D7672550"), second.Directory);
        Assert.True(File.Exists(Path.Combine(directory.Path, "9F7D72BC", "slot-00.tdos")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "D7672550", "slot-00.tdos")));

        FiveDoMachine loadedFirst = CreateMachine();
        FiveDoMachine loadedSecond = CreateMachine();
        first.Load(loadedFirst, slot: 0, expectedGameId: "9F7D72BC");
        second.Load(loadedSecond, slot: 0, expectedGameId: "D7672550");

        Assert.Equal(3, loadedFirst.FramesExecuted);
        Assert.Equal(5, loadedSecond.FramesExecuted);
        Assert.Empty(loadedFirst.StateWarnings);
        Assert.Empty(loadedSecond.StateWarnings);
    }

    [Fact]
    public void ForGame_RefusesAStateFromAnotherGameInItsDirectory()
    {
        using var directory = new TempDirectory();
        SaveStateSlotManager first = SaveStateSlotManager.ForGame(directory.Path, "9F7D72BC");
        SaveStateSlotManager second = SaveStateSlotManager.ForGame(directory.Path, "D7672550");
        FiveDoMachine machine = CreateMachine();
        first.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);
        Directory.CreateDirectory(second.Directory);
        File.Copy(first.GetStatePath(0), second.GetStatePath(0));

        Assert.Throws<InvalidDataException>(
            () => second.Load(CreateMachine(), slot: 0, expectedGameId: "D7672550"));
        Assert.False(second.Exists(1));
    }

    [Fact]
    public void ForGame_RejectsSavingAStateForAnotherGameId()
    {
        using var directory = new TempDirectory();
        SaveStateSlotManager manager = SaveStateSlotManager.ForGame(directory.Path, "9F7D72BC");

        Assert.Throws<ArgumentException>(() => manager.Save(CreateMachine(), "D7672550", slot: 0));
        Assert.False(manager.Exists(0));
    }

    [Fact]
    public void ForGame_RejectsAnEmptyOrInvalidGameId()
    {
        using var directory = new TempDirectory();

        Assert.Throws<ArgumentException>(() => SaveStateSlotManager.ForGame(directory.Path, null));
        Assert.Throws<ArgumentException>(() => SaveStateSlotManager.ForGame(directory.Path, "../game"));
    }

    [Fact]
    public void SaveAndLoad_RoundtripsSlotNameAndNotes()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();

        SaveStateSlotInfo saved = manager.Save(
            machine,
            "9F7D72BC",
            "Alone in the Dark",
            slot: 0,
            name: "Attic save",
            notes: "Before the monster encounter.");

        Assert.Equal("Attic save", saved.Name);
        Assert.Equal("Before the monster encounter.", saved.Notes);
        Assert.Equal("Attic save", saved.DisplayName);
        Assert.Equal("Attic save", manager.List()[0].Name);
        Assert.Equal("Before the monster encounter.", manager.List()[0].Notes);
    }

    [Fact]
    public void UpdateMetadata_ChangesTheSlotDetails()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);

        SaveStateSlotInfo updated = manager.UpdateMetadata(0, "Boss door", "Keep the shotgun.");

        Assert.Equal("Boss door", updated.Name);
        Assert.Equal("Keep the shotgun.", updated.Notes);
        Assert.Equal("Boss door", manager.List()[0].DisplayName);
    }

    [Fact]
    public void Save_PreservesCustomDetailsWhenOverwrittenWithoutNewDetails()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0, name: "Keep", notes: "Keep these notes.");

        SaveStateSlotInfo saved = manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);

        Assert.Equal("Keep", saved.Name);
        Assert.Equal("Keep these notes.", saved.Notes);
    }

    [Fact]
    public void List_ReadsAnOlderSidecarWithoutNameOrNotes()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 1);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);
        File.WriteAllText(
            manager.GetMetadataPath(0),
            """
            {
              "Slot": 0,
              "GameId": "9F7D72BC",
              "GameName": "Alone in the Dark",
              "SavedAtUtc": "2026-10-28T01:23:45.678+00:00",
              "FramesExecuted": 3
            }
            """);

        SaveStateSlotInfo info = manager.List()[0];

        Assert.Equal("Alone in the Dark", info.GameName);
        Assert.Equal(string.Empty, info.Name);
        Assert.Equal(string.Empty, info.Notes);
        Assert.Equal("Alone in the Dark", info.DisplayName);
    }

    [Fact]
    public void UpdateMetadata_RejectsAnEmptySlot()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);

        Assert.Throws<FileNotFoundException>(() => manager.UpdateMetadata(1, "Name", "Notes"));
    }

    [Fact]
    public void Save_WritesCompressedState()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();
        machine.RunFrames(3);

        manager.Save(machine, gameId: "9F7D72BC", slot: 0);

        StateInfo info = StateInspector.Read(manager.GetStatePath(0));
        Assert.True(info.Compressed);
        Assert.Contains(info.Sections, section => section.Compressed);
    }

    [Fact]
    public void Load_ReportsADifferentExpectedGameIdAsAWarning()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0);

        manager.Load(machine, slot: 0, expectedGameId: "D7672550");

        Assert.Contains(machine.StateWarnings, warning => warning.Contains("disc", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void List_ReportsEmptyAndCorruptSlotsWithoutThrowing()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 3);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, "d7672550", "Road Rash", slot: 1);
        File.WriteAllBytes(manager.GetStatePath(0), [1, 2, 3, 4]);

        IReadOnlyList<SaveStateSlotInfo> slots = manager.List();

        Assert.Equal(3, slots.Count);
        Assert.False(slots[2].Exists);
        Assert.Equal(-1, slots[2].FramesExecuted);
        Assert.True(slots[1].Exists);
        Assert.Equal("Road Rash", slots[1].GameName);
        Assert.True(slots[0].Exists);
        Assert.Equal(-1, slots[0].FramesExecuted);
        Assert.NotEmpty(slots[0].Error);
    }

    [Fact]
    public void SaveAndLoad_RetroAchievementsProgressRoundtrips()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();
        machine.RunFrames(3);
        byte[] progress = [1, 2, 3, 4, 5];

        manager.Save(machine, "9F7D72BC", "Alone in the Dark", slot: 0, progress);

        machine.RunFrames(10);
        manager.LoadWithProgress(machine, slot: 0, expectedGameId: "9F7D72BC", out byte[]? loaded);

        Assert.Equal(progress, loaded);
        Assert.Empty(machine.StateWarnings);
    }

    [Fact]
    public void Save_WithoutRetroAchievementsProgressHasNoSection()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();

        manager.Save(machine, "9F7D72BC", slot: 0);
        manager.LoadWithProgress(machine, slot: 0, expectedGameId: "9F7D72BC", out byte[]? loaded);

        Assert.Null(loaded);
    }

    [Fact]
    public void NextAndPrevious_WrapAndCanSkipEmptySlots()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 4);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, gameId: "a", gameName: "A", slot: 1);
        manager.Save(machine, gameId: "b", gameName: "B", slot: 3);

        manager.Select(0);
        Assert.Equal(1, manager.Next());
        Assert.Equal(2, manager.Next());
        Assert.Equal(3, manager.Next());
        Assert.Equal(0, manager.Next());
        Assert.Equal(3, manager.Previous());

        manager.Select(0);
        Assert.Equal(1, manager.Next(existingOnly: true));
        Assert.Equal(3, manager.Next(existingOnly: true));
        Assert.Equal(1, manager.Next(existingOnly: true));
        Assert.Equal(3, manager.Previous(existingOnly: true));
    }

    [Fact]
    public void Delete_RemovesStateAndMetadata()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();
        manager.Save(machine, slot: 0);

        Assert.True(manager.Delete(0));
        Assert.False(manager.Exists(0));
        Assert.False(File.Exists(manager.GetMetadataPath(0)));
        Assert.False(File.Exists(manager.GetThumbnailPath(0)));
        Assert.False(manager.Delete(0));
    }

    [Fact]
    public void Load_EmptySlotThrowsFileNotFound()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);
        FiveDoMachine machine = CreateMachine();

        Assert.Throws<FileNotFoundException>(() => manager.Load(machine, slot: 1));
    }

    [Fact]
    public void Slots_AreNumberedAndValidateTheirRange()
    {
        using var directory = new TempDirectory();
        var manager = new SaveStateSlotManager(directory.Path, slotCount: 2);

        Assert.EndsWith("slot-00.tdos", manager.GetStatePath(0), StringComparison.Ordinal);
        Assert.EndsWith("slot-01.json", manager.GetMetadataPath(1), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => manager.Select(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => manager.Select(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => manager.GetStatePath(2));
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
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"fivedo-slots-{Guid.NewGuid():N}");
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
