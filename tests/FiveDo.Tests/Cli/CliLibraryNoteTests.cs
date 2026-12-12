using System;
using System.IO;
using System.Text.Json;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliLibraryNoteTests
{
    [Fact]
    public void Note_SetsShowsSearchesAndClearsThroughTheStore()
    {
        using var folder = new TempFolder();
        string iso = CreateIso(folder.Path, "Test Game.iso");
        string state = Path.Combine(folder.Path, "library-state.json");
        string cache = Path.Combine(folder.Path, "library-cache.json");
        const string Note = "Remember the hidden east exit.";

        CliResult set = Invoke(
            "library", "note", "--game", iso, "--set", Note, "--state", state, "--json");

        Assert.Equal(0, set.Code);
        Assert.Equal(string.Empty, set.Error);
        using (JsonDocument json = JsonDocument.Parse(set.Output))
        {
            Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(1, json.RootElement.GetProperty("withNotes").GetInt32());
            Assert.Equal(iso, json.RootElement.GetProperty("updated").GetString());
            JsonElement entry = Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
            Assert.Equal(Note, entry.GetProperty("notes").GetString());
        }

        Assert.True(File.Exists(state));
        Assert.Contains(Note, File.ReadAllText(state), StringComparison.Ordinal);

        CliResult show = Invoke("library", "note", "--game", iso, "--state", state, "--json");
        Assert.Equal(0, show.Code);
        using (JsonDocument json = JsonDocument.Parse(show.Output))
        {
            JsonElement entry = Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
            Assert.Equal(Note, entry.GetProperty("notes").GetString());
        }

        CliResult list = Invoke(
            "library", "note", "--folder", folder.Path, "--state", state, "--scan-cache", cache, "--json");
        Assert.Equal(0, list.Code);
        using (JsonDocument json = JsonDocument.Parse(list.Output))
        {
            Assert.Equal(1, json.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(1, json.RootElement.GetProperty("withNotes").GetInt32());
            JsonElement entry = Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
            Assert.Equal("Test Game", entry.GetProperty("gameName").GetString());
            Assert.Equal(Note, entry.GetProperty("notes").GetString());
        }

        CliResult query = Invoke(
            "library", "note", "--folder", folder.Path, "--query", "hidden east",
            "--state", state, "--scan-cache", cache, "--json");
        Assert.Equal(0, query.Code);
        using (JsonDocument json = JsonDocument.Parse(query.Output))
        {
            Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
        }

        CliResult noMatch = Invoke(
            "library", "note", "--folder", folder.Path, "--query", "missing text",
            "--state", state, "--scan-cache", cache, "--json");
        Assert.Equal(0, noMatch.Code);
        using (JsonDocument json = JsonDocument.Parse(noMatch.Output))
        {
            Assert.Empty(json.RootElement.GetProperty("games").EnumerateArray());
        }

        CliResult clear = Invoke(
            "library", "note", "--game", iso, "--clear", "--state", state, "--json");
        Assert.Equal(0, clear.Code);
        using (JsonDocument json = JsonDocument.Parse(clear.Output))
        {
            Assert.Equal(0, json.RootElement.GetProperty("withNotes").GetInt32());
            JsonElement entry = Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
            Assert.Equal(string.Empty, entry.GetProperty("notes").GetString());
        }

        Assert.DoesNotContain(Note, File.ReadAllText(state), StringComparison.Ordinal);

        CliResult clearedList = Invoke(
            "library", "note", "--folder", folder.Path, "--state", state, "--scan-cache", cache, "--json");
        Assert.Equal(0, clearedList.Code);
        using (JsonDocument json = JsonDocument.Parse(clearedList.Output))
        {
            Assert.Equal(1, json.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(0, json.RootElement.GetProperty("withNotes").GetInt32());
            Assert.Empty(json.RootElement.GetProperty("games").EnumerateArray());
        }

        CliResult includeAll = Invoke(
            "library", "note", "--folder", folder.Path, "--all",
            "--state", state, "--scan-cache", cache, "--json");
        Assert.Equal(0, includeAll.Code);
        using (JsonDocument json = JsonDocument.Parse(includeAll.Output))
        {
            JsonElement entry = Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
            Assert.Equal(string.Empty, entry.GetProperty("notes").GetString());
        }
    }

    [Fact]
    public void Note_RequiresAGameForEditsAndRejectsConflictingFlags()
    {
        using var folder = new TempFolder();
        string iso = CreateIso(folder.Path, "Test Game.iso");
        string state = Path.Combine(folder.Path, "library-state.json");

        CliResult missingGame = Invoke("library", "note", "--set", "A note", "--state", state, "--json");
        Assert.NotEqual(0, missingGame.Code);
        Assert.Contains("--game", missingGame.Output, StringComparison.Ordinal);

        CliResult badPath = Invoke(
            "library", "note", "--game", Path.Combine(folder.Path, "missing.iso"),
            "--clear", "--state", state, "--json");
        Assert.NotEqual(0, badPath.Code);
        Assert.Contains("was not found", badPath.Output, StringComparison.Ordinal);

        CliResult conflict = Invoke(
            "library", "note", "--game", iso, "--set", "A note", "--clear",
            "--state", state, "--json");
        Assert.NotEqual(0, conflict.Code);
        Assert.Contains("not both", conflict.Output, StringComparison.Ordinal);

        CliResult missingValue = Invoke(
            "library", "note", "--game", iso, "--set", "--state", state, "--json");
        Assert.NotEqual(0, missingValue.Code);
        Assert.Contains("needs a note value", missingValue.Output, StringComparison.Ordinal);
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
                "5do-notes-" + Guid.NewGuid().ToString("N"));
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
                // A failed cleanup must not hide the test result.
            }
        }
    }
}
