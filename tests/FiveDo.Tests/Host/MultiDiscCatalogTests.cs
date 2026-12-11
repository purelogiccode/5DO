using System;
using System.IO;
using System.Linq;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-39 multi-disc title grouping.</summary>
public sealed class MultiDiscCatalogTests
{
    [Fact]
    public void FindSet_GroupsParenthesizedMarkersAndSelectsTheCurrentDisc()
    {
        GameLibraryEntry[] entries =
        [
            CreateEntry("Game (Disc 1).iso"),
            CreateEntry("Game (Disc 2).iso"),
            CreateEntry("Game (Disc 3).iso"),
        ];

        MultiDiscSet? set = MultiDiscCatalog.FindSet(entries[1], entries);

        Assert.NotNull(set);
        Assert.Equal("Game", set.BaseTitle);
        Assert.Equal(3, set.Discs.Count);
        Assert.Equal([1, 2, 3], set.Discs.Select(disc => disc.DiscNumber));
        Assert.Equal("Disc 1", set.Discs[0].Label);
        Assert.Equal(1, set.SelectedIndex);
    }

    [Fact]
    public void FindSet_HandlesCdMarkersAndSharedRegionSuffixes()
    {
        GameLibraryEntry[] entries =
        [
            CreateEntry("Game CD2 (USA).iso"),
            CreateEntry("Game CD1 (USA).iso"),
        ];

        MultiDiscSet? set = MultiDiscCatalog.FindSet(entries[0], entries);

        Assert.NotNull(set);
        Assert.Equal("Game (USA)", set.BaseTitle);
        Assert.Equal(2, set.Discs.Count);
        Assert.Equal("Game CD1 (USA)", set.Discs[0].Entry.Name);
        Assert.Equal("Game CD2 (USA)", set.Discs[1].Entry.Name);
    }

    [Fact]
    public void FindSet_ReturnsNullForSinglesAndUnmarkedTitles()
    {
        Assert.Null(MultiDiscCatalog.FindSet(
            CreateEntry("Solo (Disc 1).iso"),
            [CreateEntry("Solo (Disc 1).iso")]));
        Assert.Null(MultiDiscCatalog.FindSet(
            CreateEntry("Same.iso"),
            [CreateEntry("Same.iso"), CreateEntry("Same (USA).iso")]));
        Assert.Null(MultiDiscCatalog.FindSet(
            CreateEntry("Other (Disc 1).iso"),
            [CreateEntry("Game (Disc 1).iso"), CreateEntry("Game (Disc 2).iso")]));
    }

    [Fact]
    public void FindSet_RejectsNullArguments()
    {
        GameLibraryEntry entry = CreateEntry("Game (Disc 1).iso");
        Assert.Throws<ArgumentNullException>(() => MultiDiscCatalog.FindSet(null!, [entry]));
        Assert.Throws<ArgumentNullException>(() => MultiDiscCatalog.FindSet(entry, null!));
    }

    private static GameLibraryEntry CreateEntry(string fileName)
    {
        return new GameLibraryEntry(
            Path.Combine(Path.GetTempPath(), fileName),
            "ISO",
            1,
            "ABCD1234",
            Path.GetFileNameWithoutExtension(fileName),
            Known: true,
            Error: string.Empty);
    }
}
