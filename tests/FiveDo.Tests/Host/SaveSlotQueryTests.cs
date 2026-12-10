using System;
using System.Collections.Generic;
using System.Linq;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class SaveSlotQueryTests
{
    private static readonly int[] ExpectedOrder = [1, 2, 0];

    [Fact]
    public void CurrentGameFilter_UsesTheGameIdCaseInsensitively()
    {
        var slots = new[]
        {
            Slot(0, "9F7D72BC", "Alone in the Dark"),
            Slot(1, "D7672550", "Road Rash"),
            Slot(2, "9f7d72bc", "Alone in the Dark (copy)"),
        };

        IReadOnlyList<SaveStateSlotInfo> result = SaveSlotQuery.Apply(
            slots,
            "9F7D72BC",
            query: null,
            SaveSlotFilter.CurrentGame,
            SaveSlotSort.Slot);

        Assert.Equal(2, result.Count);
        Assert.All(result, slot => Assert.Equal("9F7D72BC", slot.GameId, ignoreCase: true));
    }

    [Fact]
    public void Search_MatchesNameGameNameNotesIdAndSlotNumber()
    {
        var slots = new[]
        {
            Slot(0, "9F7D72BC", "Alone in the Dark", name: "Attic", notes: "Shotgun"),
            Slot(1, "D7672550", "Road Rash", name: "Race"),
        };

        Assert.Single(SaveSlotQuery.Apply(slots, null, "attic", SaveSlotFilter.All, SaveSlotSort.Slot));
        Assert.Single(SaveSlotQuery.Apply(slots, null, "alone", SaveSlotFilter.All, SaveSlotSort.Slot));
        Assert.Single(SaveSlotQuery.Apply(slots, null, "shotgun", SaveSlotFilter.All, SaveSlotSort.Slot));
        Assert.Single(SaveSlotQuery.Apply(slots, null, "d767", SaveSlotFilter.All, SaveSlotSort.Slot));
        Assert.Contains(
            SaveSlotQuery.Apply(slots, null, "2", SaveSlotFilter.All, SaveSlotSort.Slot),
            slot => slot.Slot == 1);
    }

    [Fact]
    public void EmptyCurrentGameId_DoesNotHideSlots()
    {
        var slots = new[]
        {
            Slot(0, "9F7D72BC", "Alone in the Dark"),
            Slot(1, "D7672550", "Road Rash"),
        };

        IReadOnlyList<SaveStateSlotInfo> result = SaveSlotQuery.Apply(
            slots,
            gameId: null,
            query: null,
            SaveSlotFilter.CurrentGame,
            SaveSlotSort.Slot);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void SortsByNameNewestAndFrames()
    {
        var slots = new[]
        {
            Slot(0, "A", "Zulu", name: "Zulu", savedAt: DateTimeOffset.UnixEpoch, frames: 10),
            Slot(1, "B", "Alpha", name: "Alpha", savedAt: DateTimeOffset.UnixEpoch.AddMinutes(2), frames: 30),
            Slot(2, "C", "Mike", name: "Mike", savedAt: DateTimeOffset.UnixEpoch.AddMinutes(1), frames: 20),
        };

        Assert.Equal(ExpectedOrder, SaveSlotQuery.Apply(slots, null, null, SaveSlotFilter.All, SaveSlotSort.Name).Select(slot => slot.Slot));
        Assert.Equal(ExpectedOrder, SaveSlotQuery.Apply(slots, null, null, SaveSlotFilter.All, SaveSlotSort.Newest).Select(slot => slot.Slot));
        Assert.Equal(ExpectedOrder, SaveSlotQuery.Apply(slots, null, null, SaveSlotFilter.All, SaveSlotSort.Frames).Select(slot => slot.Slot));
    }

    [Fact]
    public void Compare_OrdersMissingSaveTimesLastForNewest()
    {
        var newer = Slot(1, "A", "Game", savedAt: DateTimeOffset.UnixEpoch.AddMinutes(1));
        var missing = Slot(0, "A", "Game", savedAt: null);

        Assert.True(SaveSlotQuery.Compare(newer, missing, SaveSlotSort.Newest) < 0);
    }

    private static SaveStateSlotInfo Slot(
        int slot,
        string gameId,
        string gameName,
        string name = "",
        string notes = "",
        DateTimeOffset? savedAt = null,
        long frames = 0)
    {
        return new SaveStateSlotInfo(
            slot,
            $"slot-{slot:D2}.tdos",
            true,
            gameId,
            gameName,
            savedAt,
            frames,
            0,
            string.Empty,
            Name: name,
            Notes: notes);
    }
}
