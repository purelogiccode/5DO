using System;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-39 library metadata facets.</summary>
public sealed class LibraryFacetsTests
{
    [Fact]
    public void Matches_RequiresEveryActiveFacet()
    {
        GameLibraryEntry entry = CreateEntry("game.iso") with
        {
            Genre = "Action",
            Publisher = "Electronic Arts",
            ReleaseYear = "1994",
            Regions = "US, EU",
            Players = 2,
            Collections = ["RPG", "Favorites"],
        };
        var facets = new LibraryFacets
        {
            Genre = "action",
            Publisher = "ELECTRONIC ARTS",
            ReleaseYear = "1994",
            Region = "eu",
            Players = 2,
            Collection = "rpg",
        };

        Assert.True(facets.Matches(entry));
        Assert.Equal(6, facets.Count);
        Assert.False((facets with { Genre = "Racing" }).Matches(entry));
        Assert.False((facets with { Region = "JP" }).Matches(entry));
        Assert.False((facets with { Players = 1 }).Matches(entry));
        Assert.False((facets with { Collection = "Action" }).Matches(entry));
        Assert.True(LibraryFacets.Empty.Matches(entry));
        Assert.True(LibraryFacets.Empty.IsEmpty);
        Assert.Equal(0, LibraryFacets.Empty.Count);
    }

    [Fact]
    public void MatchesRegion_UsesTokensInsteadOfSubstrings()
    {
        GameLibraryEntry entry = CreateEntry("game.iso") with { Regions = "US,EU" };

        Assert.True((LibraryFacets.Empty with { Region = "US" }).Matches(entry));
        Assert.True((LibraryFacets.Empty with { Region = "EU" }).Matches(entry));
        Assert.False((LibraryFacets.Empty with { Region = "E" }).Matches(entry));
        Assert.False((LibraryFacets.Empty with { Region = "USA" }).Matches(entry));
    }

    [Fact]
    public void CreateOptions_DeduplicatesAndSortsValues()
    {
        GameLibraryEntry[] entries =
        [
            CreateEntry("a.iso") with
            {
                Genre = "Action",
                Publisher = "EA",
                ReleaseYear = "1994",
                Regions = "US,EU",
                Players = 2,
                Collections = ["RPG", "Favorites"],
            },
            CreateEntry("b.iso") with
            {
                Genre = "action",
                Publisher = "Crystal Dynamics",
                ReleaseYear = "1995",
                Regions = "JP",
                Players = 1,
                Collections = ["rpg"],
            },
            CreateEntry("c.iso") with
            {
                Genre = string.Empty,
                Publisher = "EA",
                ReleaseYear = "1994",
                Regions = "EU",
                Players = 0,
            },
        ];

        LibraryFacetOptions options = LibraryFacetOptions.Create(entries);

        Assert.Equal(["Action"], options.Genres);
        Assert.Equal(["Crystal Dynamics", "EA"], options.Publishers);
        Assert.Equal(["1994", "1995"], options.ReleaseYears);
        Assert.Equal(["EU", "JP", "US"], options.Regions);
        Assert.Equal([1, 2], options.Players);
        Assert.Equal(["Favorites", "RPG"], options.Collections);
    }

    [Fact]
    public void Apply_CombinesFacetsWithSearchAndCollectionFilter()
    {
        GameLibraryEntry action = CreateEntry("a.iso") with
        {
            Genre = "Action",
            Publisher = "EA",
            ReleaseYear = "1994",
            Favorite = true,
            Collections = ["Backlog"],
        };
        GameLibraryEntry racing = CreateEntry("b.iso") with
        {
            Genre = "Racing",
            Publisher = "EA",
            ReleaseYear = "1995",
        };
        GameLibraryEntry[] entries = [action, racing];

        Assert.Single(LibraryQuery.Apply(
            entries,
            string.Empty,
            LibraryFilter.All,
            LibrarySort.Title,
            new LibraryFacets { Genre = "Action" }));
        Assert.Single(LibraryQuery.Apply(
            entries,
            string.Empty,
            LibraryFilter.Favorites,
            LibrarySort.Title,
            new LibraryFacets { Publisher = "EA" }));
        Assert.Empty(LibraryQuery.Apply(
            entries,
            string.Empty,
            LibraryFilter.All,
            LibrarySort.Title,
            new LibraryFacets { Publisher = "EA", ReleaseYear = "1994", Genre = "Racing" }));
        Assert.Single(LibraryQuery.Apply(
            entries,
            string.Empty,
            LibraryFilter.All,
            LibrarySort.Title,
            new LibraryFacets { Collection = "Backlog" }));
    }

    [Fact]
    public void CreateOptions_AcceptsExplicitCollectionNames()
    {
        LibraryFacetOptions options = LibraryFacetOptions.Create(
            [CreateEntry("a.iso")],
            ["Zeta", "alpha", "Alpha", " "]);

        Assert.Equal(["alpha", "Zeta"], options.Collections);
    }

    [Fact]
    public void CreateOptions_RejectsNullEntries()
    {
        Assert.Throws<ArgumentNullException>(() => LibraryFacetOptions.Create(null!));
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
