using System;
using System.Collections.Generic;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the library card view model used by the grid and list templates.</summary>
public sealed class LibraryItemTests
{
    [Fact]
    public void CompletionBadge_IsExposedAndSurvivesAnEntryUpdate()
    {
        var completedAt = new DateTime(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc);
        GameLibraryEntry entry = CreateEntry() with
        {
            CompletionStatus = LibraryCompletionStatus.Completed,
            CompletedAtUtc = completedAt,
        };
        var item = new LibraryItem(entry);

        Assert.True(item.HasCompletionBadge);
        Assert.True(item.IsCompleted);
        Assert.Equal("Completed", item.CompletionBadge);
        Assert.Contains("Marked completed", item.CompletionTip, StringComparison.Ordinal);
        Assert.Contains("Marked completed", item.Tip, StringComparison.Ordinal);

        var notifications = new List<string?>();
        item.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        item.Update(CreateEntry() with { CompletionStatus = LibraryCompletionStatus.Playing });

        Assert.True(item.HasCompletionBadge);
        Assert.False(item.IsCompleted);
        Assert.Equal("Playing", item.CompletionBadge);
        Assert.Contains(nameof(LibraryItem.HasCompletionBadge), notifications, StringComparer.Ordinal);
        Assert.Contains(nameof(LibraryItem.CompletionBadge), notifications, StringComparer.Ordinal);
        Assert.Contains(nameof(LibraryItem.IsCompleted), notifications, StringComparer.Ordinal);

        item.Update(CreateEntry());
        Assert.False(item.HasCompletionBadge);
        Assert.Empty(item.CompletionBadge);
        Assert.Empty(item.CompletionTip);
    }

    [Fact]
    public void CompatibilityBadge_IsExposedAndNotifiedOnUpdate()
    {
        var item = new LibraryItem(CreateEntry() with
        {
            Compatibility = CompatibilityGrade.Playable,
            CompatibilityGradeText = "Good",
        });

        Assert.True(item.HasCompatibilityBadge);
        Assert.True(item.IsCompatibilityPlayable);
        Assert.False(item.IsCompatibilityUnplayable);
        Assert.Equal("Playable", item.CompatibilityBadge);
        Assert.Contains("compatibility: playable", item.CompatibilityTip, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("compatibility: playable", item.Tip, StringComparison.OrdinalIgnoreCase);

        var notifications = new List<string?>();
        item.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        item.Update(CreateEntry() with
        {
            Compatibility = CompatibilityGrade.Unplayable,
            CompatibilityGradeText = "Unplayable",
        });

        Assert.True(item.HasCompatibilityBadge);
        Assert.False(item.IsCompatibilityPlayable);
        Assert.True(item.IsCompatibilityUnplayable);
        Assert.Equal("Unplayable", item.CompatibilityBadge);
        Assert.Contains(nameof(LibraryItem.HasCompatibilityBadge), notifications, StringComparer.Ordinal);
        Assert.Contains(nameof(LibraryItem.CompatibilityBadge), notifications, StringComparer.Ordinal);
        Assert.Contains(nameof(LibraryItem.IsCompatibilityPlayable), notifications, StringComparer.Ordinal);
        Assert.Contains(nameof(LibraryItem.IsCompatibilityUnplayable), notifications, StringComparer.Ordinal);

        item.Update(CreateEntry());
        Assert.False(item.HasCompatibilityBadge);
        Assert.Empty(item.CompatibilityBadge);
        Assert.Empty(item.CompatibilityTip);
    }

    [Fact]
    public void Notes_AreExposedInTheTooltipAndNotifiedOnUpdate()
    {
        var item = new LibraryItem(CreateEntry() with { Notes = "Remember the east exit." });

        Assert.True(item.HasNotes);
        Assert.Equal("Remember the east exit.", item.Notes);
        Assert.Contains("Remember the east exit.", item.Tip, StringComparison.Ordinal);
        Assert.Contains("Remember the east exit.", item.DetailText, StringComparison.Ordinal);

        var notifications = new List<string?>();
        item.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        item.Update(CreateEntry());

        Assert.False(item.HasNotes);
        Assert.Empty(item.Notes);
        Assert.DoesNotContain("Remember the east exit.", item.Tip, StringComparison.Ordinal);
        Assert.Contains(nameof(LibraryItem.Notes), notifications, StringComparer.Ordinal);
        Assert.Contains(nameof(LibraryItem.HasNotes), notifications, StringComparer.Ordinal);
    }

    private static GameLibraryEntry CreateEntry()
    {
        return new GameLibraryEntry(
            "game.iso",
            "ISO",
            3,
            "F3AF1B13",
            "Test Game",
            Known: true,
            Error: string.Empty);
    }
}
