using System;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-58 library compatibility grade, badges, filters, and sort.</summary>
public sealed class LibraryCompatibilityTests
{
    [Theory]
    [InlineData("Playable", CompatibilityGrade.Playable)]
    [InlineData("playable", CompatibilityGrade.Playable)]
    [InlineData("Good", CompatibilityGrade.Playable)]
    [InlineData("Great", CompatibilityGrade.Playable)]
    [InlineData("Perfect", CompatibilityGrade.Playable)]
    [InlineData("Unplayable", CompatibilityGrade.Unplayable)]
    [InlineData("not loadable", CompatibilityGrade.Unplayable)]
    [InlineData("No data", CompatibilityGrade.Unknown)]
    [InlineData("Untested", CompatibilityGrade.Unknown)]
    [InlineData("", CompatibilityGrade.Unknown)]
    [InlineData("   ", CompatibilityGrade.Unknown)]
    [InlineData(null, CompatibilityGrade.Unknown)]
    public void Classify_MapsEveryCatalogGrade(string? grade, CompatibilityGrade expected)
    {
        Assert.Equal(expected, LibraryCompatibility.Classify(grade));
    }

    [Fact]
    public void Label_MatchesTheBadgeVocabulary()
    {
        Assert.Equal("Playable", LibraryCompatibility.Label(CompatibilityGrade.Playable));
        Assert.Equal("Unplayable", LibraryCompatibility.Label(CompatibilityGrade.Unplayable));
        Assert.Equal("Unknown", LibraryCompatibility.Label(CompatibilityGrade.Unknown));
    }

    [Fact]
    public void Apply_UsesTheEmbeddedCatalogByTitleAndDiscName()
    {
        GameLibraryEntry byTitle = LibraryCompatibility.Apply(CreateEntry("Crash 'n Burn", "cb8ee795.iso"));
        Assert.Equal(CompatibilityGrade.Playable, byTitle.Compatibility);
        Assert.Equal("Good", byTitle.CompatibilityGradeText);
        Assert.True(byTitle.HasCompatibilityBadge);
        Assert.True(byTitle.IsCompatibilityPlayable);
        Assert.False(byTitle.IsCompatibilityUnplayable);
        Assert.Equal("Playable", byTitle.CompatibilityBadge);
        Assert.Contains("compatibility: playable", byTitle.CompatibilityTip, StringComparison.OrdinalIgnoreCase);

        GameLibraryEntry byDisc = LibraryCompatibility.Apply(
            CreateEntry("Unmatched Local Name", "Crime Patrol (Arcade CD-ROM).chd"));
        Assert.Equal(CompatibilityGrade.Playable, byDisc.Compatibility);
        Assert.Equal("Playable", byDisc.CompatibilityGradeText);
    }

    [Fact]
    public void Apply_KeepsNoDataAndMissingEntriesUnknownAndBadgeFree()
    {
        GameLibraryEntry noData = LibraryCompatibility.Apply(
            CreateEntry("20th Century Video Almanac", "almanac.iso"));
        Assert.Equal(CompatibilityGrade.Unknown, noData.Compatibility);
        Assert.Equal("No data", noData.CompatibilityGradeText);
        Assert.False(noData.HasCompatibilityBadge);
        Assert.Empty(noData.CompatibilityBadge);
        Assert.Empty(noData.CompatibilityTip);

        GameLibraryEntry missing = LibraryCompatibility.Apply(
            CreateEntry("Definitely Not A 3DO Game", "unknown.iso"));
        Assert.Equal(CompatibilityGrade.Unknown, missing.Compatibility);
        Assert.Empty(missing.CompatibilityGradeText);
        Assert.False(missing.HasCompatibilityBadge);
    }

    [Fact]
    public void LibraryQuery_FiltersByCompatibilityGrade()
    {
        GameLibraryEntry playable = CreateEntry("Playable Game", "playable.iso") with
        {
            Compatibility = CompatibilityGrade.Playable,
            CompatibilityGradeText = "Good",
        };
        GameLibraryEntry unplayable = CreateEntry("Unplayable Game", "unplayable.iso") with
        {
            Compatibility = CompatibilityGrade.Unplayable,
            CompatibilityGradeText = "Unplayable",
        };
        GameLibraryEntry ungraded = CreateEntry("Ungraded Game", "ungraded.iso");
        GameLibraryEntry hiddenPlayable = CreateEntry("Hidden Game", "hidden.iso") with
        {
            Hidden = true,
            Compatibility = CompatibilityGrade.Playable,
        };
        GameLibraryEntry[] entries = [playable, unplayable, ungraded, hiddenPlayable];

        Assert.Equal(
            playable,
            Assert.Single(LibraryQuery.Apply(
                entries, string.Empty, LibraryFilter.CompatibilityPlayable, LibrarySort.Title)));
        Assert.Equal(
            unplayable,
            Assert.Single(LibraryQuery.Apply(
                entries, string.Empty, LibraryFilter.CompatibilityUnplayable, LibrarySort.Title)));
        Assert.Equal(
            ungraded,
            Assert.Single(LibraryQuery.Apply(
                entries, string.Empty, LibraryFilter.CompatibilityUnknown, LibrarySort.Title)));
        Assert.Contains(
            playable,
            LibraryQuery.Apply(entries, "playable", LibraryFilter.All, LibrarySort.Title));
        Assert.Contains(
            playable,
            LibraryQuery.Apply(entries, "good", LibraryFilter.All, LibrarySort.Title));
    }

    [Fact]
    public void LibraryQuery_SortsPlayableThenUnknownThenUnplayable()
    {
        GameLibraryEntry unplayable = CreateEntry("Able", "a.iso") with
        {
            Compatibility = CompatibilityGrade.Unplayable,
        };
        GameLibraryEntry ungraded = CreateEntry("Baker", "b.iso");
        GameLibraryEntry playableB = CreateEntry("Charlie", "c.iso") with
        {
            Compatibility = CompatibilityGrade.Playable,
        };
        GameLibraryEntry playableA = CreateEntry("Alpha", "d.iso") with
        {
            Compatibility = CompatibilityGrade.Playable,
        };
        GameLibraryEntry[] entries = [unplayable, ungraded, playableB, playableA];

        var sorted = LibraryQuery.Apply(entries, string.Empty, LibraryFilter.All, LibrarySort.Compatibility);

        Assert.Equal([playableA, playableB, ungraded, unplayable], sorted);
    }

    private static GameLibraryEntry CreateEntry(string name, string path)
    {
        return new GameLibraryEntry(
            path,
            "ISO",
            3,
            "F3AF1B13",
            name,
            Known: true,
            Error: string.Empty);
    }
}
