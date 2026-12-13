using System;
using System.IO;
using System.Linq;
using FiveDo.Host.Ipc;
using FiveDo.Storage;

namespace FiveDo.Tests.Ipc;

/// <summary>Covers the IPC runtime game-patch mapping and toggles.</summary>
public sealed class IpcPatchControllerTests
{
    [Fact]
    public void List_ReturnsResolvedEntriesWithMetadata()
    {
        using var directory = new TempDirectory();
        GamePatchDocument document = GamePatchDocument.Create("ABC123");
        document.Patches.Add(Entry("first", "First", author: "Alice", group: "Video"));
        document.Patches.Add(Entry("second", "Second", notes: "Widescreen fix", enabled: false));
        GamePatchStore.Save(directory.Path, document);

        IpcPatchResult[] results = IpcPatchController.List(directory.Path, "ABC123");

        Assert.Equal(
            ["first", "second"],
            results.Select(result => result.Id),
            StringComparer.Ordinal);
        Assert.Equal("Alice", results[0].Description);
        Assert.Equal("Video", results[0].Group);
        Assert.True(results[0].Enabled);
        Assert.Equal("Widescreen fix", results[1].Description);
        Assert.Null(results[1].Group);
        Assert.False(results[1].Enabled);
    }

    [Fact]
    public void Set_TogglesThePerGameDocumentAndPersists()
    {
        using var directory = new TempDirectory();
        GamePatchDocument document = GamePatchDocument.Create("ABC123");
        document.Patches.Add(Entry("fix", "Fix", enabled: false));
        GamePatchStore.Save(directory.Path, document);

        IpcPatchResult updated = IpcPatchController.Set(
            directory.Path,
            "ABC123",
            "fix",
            enabled: true);

        Assert.True(updated.Enabled);
        GamePatchDocument reloaded = GamePatchStore.Load(directory.Path, "ABC123");
        Assert.True(Assert.Single(reloaded.Patches).Enabled);
    }

    [Fact]
    public void Set_TogglesTheSharedGlobalDocument()
    {
        using var directory = new TempDirectory();
        GamePatchDocument document = GamePatchDocument.Create(null);
        GamePatchEntry entry = Entry("global-fix", "Global Fix", enabled: false);
        entry.Games.Add("ABC123");
        document.Patches.Add(entry);
        GamePatchStore.Save(directory.Path, document);

        IpcPatchResult updated = IpcPatchController.Set(
            directory.Path,
            "ABC123",
            "global-fix",
            enabled: true);

        Assert.True(updated.Enabled);
        GamePatchDocument reloaded = GamePatchStore.Load(directory.Path, null);
        Assert.True(Assert.Single(reloaded.Patches).Enabled);
    }

    [Fact]
    public void Set_PrefersThePerGameEntryWhenIdsCollide()
    {
        using var directory = new TempDirectory();
        GamePatchDocument global = GamePatchDocument.Create(null);
        global.Patches.Add(Entry("same", "Global", enabled: false));
        GamePatchStore.Save(directory.Path, global);
        GamePatchDocument game = GamePatchDocument.Create("ABC123");
        game.Patches.Add(Entry("same", "Per-game", enabled: false));
        GamePatchStore.Save(directory.Path, game);

        IpcPatchResult updated = IpcPatchController.Set(
            directory.Path,
            "ABC123",
            "same",
            enabled: true);

        Assert.Equal("Per-game", updated.Name);
        Assert.True(GamePatchStore.Load(directory.Path, "ABC123").Patches[0].Enabled);
        Assert.False(GamePatchStore.Load(directory.Path, null).Patches[0].Enabled);
    }

    [Fact]
    public void List_RequiresALoadedGame()
    {
        using var directory = new TempDirectory();

        IpcCommandException exception = Assert.Throws<IpcCommandException>(
            () => IpcPatchController.List(directory.Path, string.Empty));

        Assert.Equal(IpcErrorCodes.SessionNotRunning, exception.Code);
    }

    [Fact]
    public void Set_ReturnsTargetNotFoundForAnUnknownPatch()
    {
        using var directory = new TempDirectory();
        GamePatchStore.Save(
            directory.Path,
            GamePatchDocument.Create("ABC123"));

        IpcCommandException exception = Assert.Throws<IpcCommandException>(
            () => IpcPatchController.Set(directory.Path, "ABC123", "missing", enabled: true));

        Assert.Equal(IpcErrorCodes.TargetNotFound, exception.Code);
    }

    private static GamePatchEntry Entry(
        string id,
        string name,
        string author = "",
        string notes = "",
        string group = "",
        bool enabled = true)
    {
        return new GamePatchEntry
        {
            Id = id,
            Name = name,
            Author = author,
            Notes = notes,
            Group = group,
            File = $"files/{id}.ips",
            Format = DiscPatchFormat.Ips,
            Sha256 = new string('a', 64),
            Enabled = enabled,
            Order = 10,
        };
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "fivedo-ipc-patches-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
