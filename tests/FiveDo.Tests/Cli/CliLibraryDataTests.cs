using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Host;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliLibraryDataTests
{
    [Fact]
    public void Data_ReportsPerGameUsageAsJson()
    {
        using var folder = new TempFolder();
        string iso = CreateIso(folder.Path, "Test Game.iso");
        GameLibraryEntry? inspected = GameLibraryScanner.Inspect(iso);
        Assert.NotNull(inspected);
        GameLibraryEntry entry = inspected;
        string save = Path.Combine(folder.Path, "states");
        string screens = Path.Combine(folder.Path, "screenshots");
        string cheats = Path.Combine(folder.Path, "cheats");
        string metadata = Path.Combine(folder.Path, "library-metadata.json");
        string state = Path.Combine(folder.Path, "library-state.json");
        Directory.CreateDirectory(save);
        Directory.CreateDirectory(screens);
        Directory.CreateDirectory(cheats);
        WriteState(save, 0, entry.GameId, entry.Name);
        string screenshot = Path.Combine(screens, "Test Game-20261212-120000-f000123.png");
        File.WriteAllBytes(screenshot, new byte[80]);
        string cheat = Path.Combine(cheats, entry.GameId + ".json");
        File.WriteAllText(cheat, "{}");

        CliResult result = Invoke(
            "library", "data", "--game", iso,
            "--save", save, "--screenshots", screens, "--cheats", cheats,
            "--metadata", metadata, "--state", state, "--json");

        Assert.Equal(0, result.Code);
        Assert.Equal(string.Empty, result.Error);
        using JsonDocument json = JsonDocument.Parse(result.Output);
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(entry.GameId, json.RootElement.GetProperty("gameId").GetString());
        JsonElement categories = json.RootElement.GetProperty("categories");
        Assert.Equal(7, categories.GetArrayLength());
        JsonElement saveCategory = categories
            .EnumerateArray()
            .Single(category => string.Equals(
                category.GetProperty("category").GetString(),
                "SaveStates",
                StringComparison.Ordinal));
        Assert.Equal(2, saveCategory.GetProperty("items").GetInt32());
        Assert.Equal(2, saveCategory.GetProperty("entries").GetArrayLength());
        long total = categories
            .EnumerateArray()
            .Sum(category => category.GetProperty("bytes").GetInt64());
        Assert.Equal(total, json.RootElement.GetProperty("totalBytes").GetInt64());
        Assert.True(total > 0);
    }

    [Fact]
    public void Clean_DryRunDoesNotDeleteAndConfirmRemovesOrphans()
    {
        using var folder = new TempFolder();
        CreateIso(folder.Path, "Test Game.iso");
        string save = Path.Combine(folder.Path, "states");
        string screens = Path.Combine(folder.Path, "screenshots");
        string cheats = Path.Combine(folder.Path, "cheats");
        string metadata = Path.Combine(folder.Path, "library-metadata.json");
        string state = Path.Combine(folder.Path, "library-state.json");
        string cache = Path.Combine(folder.Path, "library-cache.json");
        Directory.CreateDirectory(save);
        Directory.CreateDirectory(screens);
        Directory.CreateDirectory(cheats);
        WriteState(save, 0, "DEADBEEF", "Removed Game");
        string orphanScreenshot = Path.Combine(
            screens,
            "Removed Game-20261212-130000-f000002.png");
        File.WriteAllBytes(orphanScreenshot, new byte[48]);
        string orphanCheat = Path.Combine(cheats, "DEADBEEF.json");
        File.WriteAllText(orphanCheat, "{}");
        LibraryMetadataStore.Upsert(
            new LibraryMetadataRecord
            {
                GameId = "DEADBEEF",
                Title = "Removed Game",
            },
            metadata);
        LibraryState libraryState = LibraryStateStore.Load(state);
        libraryState.Games["id:DEADBEEF"] = new LibraryGameState { PlaytimeSeconds = 5 };
        LibraryStateStore.Save(libraryState, state);

        CliResult dryRun = Invoke(
            "library", "clean", "--folder", folder.Path, "--scan-cache", cache,
            "--save", save, "--screenshots", screens, "--cheats", cheats,
            "--metadata", metadata, "--state", state, "--dry-run", "--json");

        Assert.Equal(0, dryRun.Code);
        using (JsonDocument json = JsonDocument.Parse(dryRun.Output))
        {
            Assert.True(json.RootElement.GetProperty("dryRun").GetBoolean());
            Assert.True(json.RootElement.GetProperty("orphans").GetInt32() >= 3);
            Assert.Equal(0, json.RootElement.GetProperty("deleted").GetInt32());
        }

        string orphanState = Path.Combine(
            SaveStateLayout.GetGameDirectory(save, "DEADBEEF"),
            "slot-00.tdos");
        Assert.True(File.Exists(orphanState));
        Assert.True(File.Exists(orphanScreenshot));
        Assert.True(File.Exists(orphanCheat));

        CliResult confirmed = Invoke(
            "library", "clean", "--folder", folder.Path, "--scan-cache", cache,
            "--save", save, "--screenshots", screens, "--cheats", cheats,
            "--metadata", metadata, "--state", state, "--confirm", "--json");

        Assert.Equal(0, confirmed.Code);
        using (JsonDocument json = JsonDocument.Parse(confirmed.Output))
        {
            Assert.False(json.RootElement.GetProperty("dryRun").GetBoolean());
            Assert.True(json.RootElement.GetProperty("deleted").GetInt32() >= 3);
        }

        Assert.False(File.Exists(orphanState));
        Assert.False(File.Exists(orphanScreenshot));
        Assert.False(File.Exists(orphanCheat));
        Assert.Null(LibraryMetadataCatalog.Load(metadata).Find("DEADBEEF", string.Empty));
        Assert.False(LibraryStateStore.Load(state).Games.ContainsKey("id:DEADBEEF"));
    }

    [Fact]
    public void Clean_RequiresAPreviewOrConfirmation()
    {
        using var folder = new TempFolder();
        CreateIso(folder.Path, "Test Game.iso");

        CliResult result = Invoke(
            "library", "clean", "--folder", folder.Path, "--json");

        Assert.NotEqual(0, result.Code);
        Assert.Contains("--dry-run", result.Output, StringComparison.Ordinal);
    }

    private static void WriteState(string save, int slot, string gameId, string gameName)
    {
        string gameDirectory = SaveStateLayout.GetGameDirectory(save, gameId);
        Directory.CreateDirectory(gameDirectory);
        File.WriteAllBytes(Path.Combine(gameDirectory, $"slot-{slot:D2}.tdos"), new byte[32]);
        File.WriteAllText(
            Path.Combine(gameDirectory, $"slot-{slot:D2}.json"),
            JsonSerializer.Serialize(
                new SaveStateSlotMetadata(
                    slot,
                    gameId,
                    gameName,
                    DateTimeOffset.UtcNow,
                    10),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
    }

    private static string CreateIso(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        var data = new byte[2048 * 3];
        var seed = name.Length;
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i + seed) % 251);
        }

        File.WriteAllBytes(path, data);
        return path;
    }

    private static CliResult Invoke(params string[] args)
    {
        TextWriter previousOut = Console.Out;
        TextWriter previousError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
        try
        {
            Console.SetOut(output);
            Console.SetError(error);
            var code = global::FiveDo.Cli.Program.Main(args);
            return new CliResult(code, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    private readonly record struct CliResult(int Code, string Output, string Error);

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-library-data-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup for a temporary test folder.
            }
        }
    }
}
