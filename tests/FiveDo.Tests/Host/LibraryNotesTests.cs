using System;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-55 private per-game notes.</summary>
public sealed class LibraryNotesTests
{
    [Fact]
    public void SetNotes_PersistsSearchesAndClearsThroughTheStore()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        string statePath = Path.Combine(directory.Path, "library-state.json");
        var state = new LibraryState();
        var entry = CreateEntry(path, "F3AF1B13");
        state.ToggleFavorite("F3AF1B13", path);
        state.SetCompletion("F3AF1B13", path, LibraryCompletionStatus.Completed);

        string stored = state.SetNotes("F3AF1B13", path, "  Remember the hidden east exit.  ");

        Assert.Equal("Remember the hidden east exit.", stored);
        Assert.Equal(stored, state.Find("F3AF1B13", path)?.Notes);
        LibraryStateStore.Save(state, statePath);

        LibraryState loaded = LibraryStateStore.Load(statePath);
        GameLibraryEntry decorated = loaded.Apply(entry);
        Assert.Equal(stored, decorated.Notes);
        Assert.True(decorated.HasNotes);
        Assert.Contains(stored, decorated.DetailText, StringComparison.Ordinal);
        Assert.Single(LibraryQuery.Apply([decorated], "hidden east", LibraryFilter.All, LibrarySort.Title));

        Assert.Equal(string.Empty, loaded.SetNotes("F3AF1B13", path, "   "));
        LibraryStateStore.Save(loaded, statePath);
        LibraryState cleared = LibraryStateStore.Load(statePath);
        GameLibraryEntry clearedEntry = cleared.Apply(entry);

        Assert.False(clearedEntry.HasNotes);
        Assert.Empty(clearedEntry.Notes);
        Assert.True(clearedEntry.Favorite);
        Assert.Equal(LibraryCompletionStatus.Completed, clearedEntry.CompletionStatus);
        Assert.Empty(LibraryQuery.Apply([clearedEntry], "hidden east", LibraryFilter.All, LibrarySort.Title));
        Assert.DoesNotContain("hidden east", File.ReadAllText(statePath), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SetNotes_ClearingAGameWithNoStateDoesNotCreateARecord()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        var state = new LibraryState();

        Assert.Equal(string.Empty, state.SetNotes("F3AF1B13", path, null));

        Assert.Empty(state.Games);
    }

    [Fact]
    public void Load_MigratesAVersionTwoFileAndNormalizesVersionThreeNotes()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        string statePath = Path.Combine(directory.Path, "library-state.json");
        File.WriteAllText(
            statePath,
            """
            {
              "Version": 2,
              "Games": {
                "id:F3AF1B13": {
                  "Favorite": true,
                  "CompletionStatus": "Completed",
                  "CompletedAtUtc": "2026-12-01T18:30:00Z"
                }
              }
            }
            """);

        LibraryState migrated = LibraryStateStore.Load(statePath);

        Assert.Equal(LibraryState.CurrentVersion, migrated.Version);
        LibraryGameState state = Assert.IsType<LibraryGameState>(migrated.Find("F3AF1B13", path));
        Assert.True(state.Favorite);
        Assert.Equal(LibraryCompletionStatus.Completed, state.CompletionStatus);
        Assert.Equal(string.Empty, state.Notes);

        File.WriteAllText(
            statePath,
            """
            {
              "Version": 3,
              "Games": {
                "id:F3AF1B13": {
                  "Notes": "  First line.\nSecond line.  "
                },
                "id:DDDDDDDD": {
                  "Notes": null
                }
              }
            }
            """);

        LibraryState loaded = LibraryStateStore.Load(statePath);

        LibraryGameState noted = Assert.IsType<LibraryGameState>(loaded.Find("F3AF1B13", path));
        Assert.Equal("First line.\nSecond line.", noted.Notes);
        LibraryGameState nullNote = Assert.IsType<LibraryGameState>(
            loaded.Find("DDDDDDDD", Path.Combine(directory.Path, "other.iso")));
        Assert.Equal(string.Empty, nullNote.Notes);
    }

    [Fact]
    public void Notes_StaySeparateFromTheMetadataOverlay()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        string metadataPath = Path.Combine(directory.Path, "library-metadata.json");
        LibraryMetadataStore.Save(
            new LibraryMetadata
            {
                Records =
                [
                    new LibraryMetadataRecord
                    {
                        GameId = "F3AF1B13",
                        Description = "Provider description",
                    },
                ],
            },
            metadataPath);
        GameLibraryEntry entry = CreateEntry(path, "F3AF1B13") with
        {
            Notes = "Private note",
        };

        GameLibraryEntry applied = LibraryMetadataCatalog.Load(metadataPath).Apply(entry);

        Assert.Equal("Provider description", applied.Description);
        Assert.Equal("Private note", applied.Notes);
    }

    [Fact]
    public void SetNotes_TrimsToTheMaximumLength()
    {
        using var directory = new TempDirectory();
        string path = Path.Combine(directory.Path, "game.iso");
        var state = new LibraryState();

        string stored = state.SetNotes("F3AF1B13", path, new string('n', LibraryState.MaxNotesLength + 50));

        Assert.Equal(LibraryState.MaxNotesLength, stored.Length);
        Assert.Equal(stored, state.Find("F3AF1B13", path)?.Notes);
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
                $"fivedo-notes-{Guid.NewGuid():N}");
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
