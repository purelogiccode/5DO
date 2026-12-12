using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-61 library completion tracking.</summary>
public sealed class LibraryCompletionTests
{
    [Fact]
    public void SetCompletion_PersistsStatusAndTimestampThroughTheStore()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        string statePath = Path.Combine(directory.Path, "library-state.json");
        var state = new LibraryState();
        var completedAt = new DateTime(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc);

        Assert.Equal(
            LibraryCompletionStatus.Completed,
            state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Completed, completedAt));
        LibraryStateStore.Save(state, statePath);
        LibraryState loaded = LibraryStateStore.Load(statePath);

        LibraryGameState saved = Assert.IsType<LibraryGameState>(loaded.Find("F3AF1B13", path));
        Assert.Equal(LibraryCompletionStatus.Completed, saved.CompletionStatus);
        Assert.Equal(completedAt, saved.CompletedAtUtc);
        GameLibraryEntry entry = loaded.Apply(CreateEntry(path, "F3AF1B13"));
        Assert.True(entry.IsCompleted);
        Assert.Equal("Completed", entry.CompletionBadge);
        Assert.True(entry.HasCompletionBadge);
        Assert.Contains("Marked completed", entry.CompletionTip, StringComparison.Ordinal);
    }

    [Fact]
    public void SetCompletion_KeepsTheFirstTimestampAndClearsItForOtherStatuses()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        var state = new LibraryState();
        var first = new DateTime(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc);
        var second = first.AddDays(3);

        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Completed, first);
        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Completed, second);
        Assert.Equal(first, state.Find("F3AF1B13", path)?.CompletedAtUtc);

        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Playing, second);
        Assert.Null(state.Find("F3AF1B13", path)?.CompletedAtUtc);

        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Completed, second);
        Assert.Equal(second, state.Find("F3AF1B13", path)?.CompletedAtUtc);

        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Abandoned, second);
        Assert.Null(state.Find("F3AF1B13", path)?.CompletedAtUtc);
    }

    [Fact]
    public void Load_MigratesAVersionOneFileAndKeepsExistingRecords()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        string statePath = Path.Combine(directory.Path, "library-state.json");
        File.WriteAllText(
            statePath,
            $$"""
              {
                "Version": 1,
                "Games": {
                  "id:F3AF1B13": {
                    "Favorite": true,
                    "PlaytimeSeconds": 1800,
                    "LastPlayedUtc": "2026-11-01T15:00:00Z",
                    "LaunchCount": 4,
                    "Hidden": false,
                    "Collections": [ "Backlog" ]
                  }
                }
              }
              """);

        LibraryState loaded = LibraryStateStore.Load(statePath);

        Assert.Equal(LibraryState.CurrentVersion, loaded.Version);
        LibraryGameState migrated = Assert.IsType<LibraryGameState>(loaded.Find("F3AF1B13", path));
        Assert.True(migrated.Favorite);
        Assert.Equal(1800, migrated.PlaytimeSeconds);
        Assert.Equal(4, migrated.LaunchCount);
        Assert.Equal(LibraryCompletionStatus.Unset, migrated.CompletionStatus);
        Assert.Null(migrated.CompletedAtUtc);
        Assert.Equal(["Backlog"], migrated.Collections);
    }

    [Fact]
    public void Load_TreatsNullCompletionStatusAsUnset()
    {
        using var directory = new TempDirectory();
        string statePath = Path.Combine(directory.Path, "library-state.json");
        File.WriteAllText(
            statePath,
            """
            {
              "Version": 2,
              "Games": {
                "id:DDDDDDDD": { "CompletionStatus": null, "Favorite": true }
              }
            }
            """);

        LibraryState loaded = LibraryStateStore.Load(statePath);

        LibraryGameState state = Assert.IsType<LibraryGameState>(loaded.Games["id:DDDDDDDD"]);
        Assert.Equal(LibraryCompletionStatus.Unset, state.CompletionStatus);
        Assert.True(state.Favorite);
    }

    [Fact]
    public void Load_NormalizesUnknownAndInconsistentCompletionValues()
    {
        using var directory = new TempDirectory();
        string statePath = Path.Combine(directory.Path, "library-state.json");
        File.WriteAllText(
            statePath,
            $$"""
              {
                "Version": 2,
                "Games": {
                  "id:AAAAAAAA": { "CompletionStatus": "Bogus", "Favorite": true },
                  "id:BBBBBBBB": { "CompletionStatus": "Playing", "CompletedAtUtc": "2026-12-01T00:00:00Z" },
                  "id:CCCCCCCC": { "CompletionStatus": 99 }
                }
              }
              """);

        LibraryState loaded = LibraryStateStore.Load(statePath);

        Assert.Equal(3, loaded.Games.Count);
        Assert.Equal(LibraryCompletionStatus.Unset, loaded.Games["id:AAAAAAAA"].CompletionStatus);
        Assert.True(loaded.Games["id:AAAAAAAA"].Favorite);
        Assert.Equal(LibraryCompletionStatus.Playing, loaded.Games["id:BBBBBBBB"].CompletionStatus);
        Assert.Null(loaded.Games["id:BBBBBBBB"].CompletedAtUtc);
        Assert.Equal(LibraryCompletionStatus.Unset, loaded.Games["id:CCCCCCCC"].CompletionStatus);
    }

    [Fact]
    public void Load_RebuildsAnUnsupportedVersion()
    {
        using var directory = new TempDirectory();
        string statePath = Path.Combine(directory.Path, "library-state.json");
        File.WriteAllText(statePath, """{"Version":99,"Games":{"id:F3AF1B13":{"Favorite":true}}}""");

        LibraryState loaded = LibraryStateStore.Load(statePath);

        Assert.Empty(loaded.Games);
        Assert.Equal(LibraryState.CurrentVersion, loaded.Version);
    }

    [Fact]
    public void Save_WritesTheCompletionStateAsReadableText()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        string statePath = Path.Combine(directory.Path, "library-state.json");
        var state = new LibraryState();
        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Completed);

        LibraryStateStore.Save(state, statePath);

        Assert.Contains("\"CompletionStatus\": \"Completed\"", File.ReadAllText(statePath), StringComparison.Ordinal);
    }

    [Fact]
    public void LibraryQuery_FiltersByCompletionStatus()
    {
        using var directory = new TempDirectory();
        GameLibraryEntry playing = CreateEntry(Path.Combine(directory.Path, "playing.iso"), "PLAYING1") with
        {
            CompletionStatus = LibraryCompletionStatus.Playing,
        };
        GameLibraryEntry completed = CreateEntry(Path.Combine(directory.Path, "completed.iso"), "COMPLETE") with
        {
            CompletionStatus = LibraryCompletionStatus.Completed,
            CompletedAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        GameLibraryEntry abandoned = CreateEntry(Path.Combine(directory.Path, "abandoned.iso"), "ABANDON1") with
        {
            CompletionStatus = LibraryCompletionStatus.Abandoned,
        };
        GameLibraryEntry hiddenCompleted = CreateEntry(Path.Combine(directory.Path, "hidden.iso"), "HIDDEN01") with
        {
            Hidden = true,
            CompletionStatus = LibraryCompletionStatus.Completed,
        };
        GameLibraryEntry[] entries = [playing, completed, abandoned, hiddenCompleted];

        Assert.Equal(
            playing,
            Assert.Single(LibraryQuery.Apply(entries, string.Empty, LibraryFilter.Playing, LibrarySort.Title)));
        Assert.Equal(
            completed,
            Assert.Single(LibraryQuery.Apply(entries, string.Empty, LibraryFilter.Completed, LibrarySort.Title)));
        Assert.Equal(
            abandoned,
            Assert.Single(LibraryQuery.Apply(entries, string.Empty, LibraryFilter.Abandoned, LibrarySort.Title)));
        Assert.Equal(
            completed,
            Assert.Single(LibraryQuery.Apply(entries, "completed", LibraryFilter.All, LibrarySort.Title)));
    }

    [Fact]
    public void LibraryQuery_SortsByCompletionAndNewestCompletionFirst()
    {
        using var directory = new TempDirectory();
        GameLibraryEntry abandoned = CreateEntry(Path.Combine(directory.Path, "a.iso"), "AAAAAAAA") with
        {
            CompletionStatus = LibraryCompletionStatus.Abandoned,
        };
        GameLibraryEntry unset = CreateEntry(Path.Combine(directory.Path, "b.iso"), "BBBBBBBB");
        GameLibraryEntry older = CreateEntry(Path.Combine(directory.Path, "c.iso"), "CCCCCCCC") with
        {
            CompletionStatus = LibraryCompletionStatus.Completed,
            CompletedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        GameLibraryEntry newer = CreateEntry(Path.Combine(directory.Path, "d.iso"), "DDDDDDDD") with
        {
            CompletionStatus = LibraryCompletionStatus.Completed,
            CompletedAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        GameLibraryEntry playing = CreateEntry(Path.Combine(directory.Path, "e.iso"), "EEEEEEEE") with
        {
            CompletionStatus = LibraryCompletionStatus.Playing,
        };
        GameLibraryEntry[] entries = [abandoned, newer, unset, older, playing];

        IReadOnlyList<GameLibraryEntry> sorted =
            LibraryQuery.Apply(entries, string.Empty, LibraryFilter.All, LibrarySort.Completion);

        Assert.Equal([playing, unset, newer, older, abandoned], sorted);
    }

    [Fact]
    public void GameDetails_ExposesTheCompletionState()
    {
        string path = Path.Combine(Path.GetTempPath(), "fivedo-details-" + Guid.NewGuid().ToString("N") + ".iso");
        var completedAt = new DateTime(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc);
        var entry = new GameLibraryEntry(path, "ISO", 2048, "ABCD1234", "Test Game", true, string.Empty)
        {
            CompletionStatus = LibraryCompletionStatus.Completed,
            CompletedAtUtc = completedAt,
        };

        GameDetailsInfo details = GameDetailsInfo.Create(entry, null, [], 0, null);

        Assert.Equal("Completed", details.CompletionStatusText);
        Assert.StartsWith("Completed on", details.CompletionText, StringComparison.Ordinal);
        Assert.True(details.HasCompletionDate);
        Assert.False(string.IsNullOrWhiteSpace(details.CompletedAtText));

        GameDetailsInfo unset = GameDetailsInfo.Create(
            entry with { CompletionStatus = LibraryCompletionStatus.Unset, CompletedAtUtc = null },
            null,
            [],
            0,
            null);
        Assert.Equal("Not set", unset.CompletionStatusText);
        Assert.Empty(unset.CompletionText);
        Assert.False(unset.HasCompletionDate);
        Assert.Empty(unset.CompletedAtText);
    }

    private static GameLibraryEntry CreateEntry(string path, string gameId)
    {
        return new GameLibraryEntry(
            path,
            "ISO",
            3,
            gameId,
            Path.GetFileNameWithoutExtension(path),
            gameId.Length > 0,
            string.Empty);
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fivedo-completion-{Guid.NewGuid():N}");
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
