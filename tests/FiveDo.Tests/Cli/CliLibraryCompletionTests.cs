using System;
using System.IO;
using System.Text.Json;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliLibraryCompletionTests
{
    [Fact]
    public void Completion_SetsAndListsTheStoredState()
    {
        using var folder = new TempFolder();
        string iso = CreateIso(folder.Path, "Test Game.iso");
        string state = Path.Combine(folder.Path, "library-state.json");
        string cache = Path.Combine(folder.Path, "library-cache.json");

        CliResult set = Invoke(
            "library", "completion", "--game", iso, "--set", "completed", "--state", state, "--json");

        Assert.Equal(0, set.Code);
        Assert.Equal(string.Empty, set.Error);
        using (JsonDocument json = JsonDocument.Parse(set.Output))
        {
            Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(1, json.RootElement.GetProperty("completed").GetInt32());
            Assert.Equal(iso, json.RootElement.GetProperty("updated").GetString());
            JsonElement entry = Assert.Single(json.RootElement.GetProperty("games").EnumerateArray());
            Assert.Equal("Completed", entry.GetProperty("status").GetString());
            Assert.Equal("Test Game", entry.GetProperty("gameName").GetString());
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("completedAtUtc").GetString()));
        }

        Assert.True(File.Exists(state));
        Assert.Contains("\"CompletionStatus\": \"Completed\"", File.ReadAllText(state), StringComparison.Ordinal);

        CliResult list = Invoke(
            "library", "completion", "--folder", folder.Path, "--state", state, "--scan-cache", cache, "--json");

        Assert.Equal(0, list.Code);
        using JsonDocument listed = JsonDocument.Parse(list.Output);
        Assert.Equal(1, listed.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(0, listed.RootElement.GetProperty("unset").GetInt32());
        Assert.Equal(1, listed.RootElement.GetProperty("completed").GetInt32());
        JsonElement listedEntry = Assert.Single(listed.RootElement.GetProperty("games").EnumerateArray());
        Assert.Equal("Completed", listedEntry.GetProperty("status").GetString());
    }

    [Fact]
    public void Completion_FiltersByStatusAndRejectsUnknownValues()
    {
        using var folder = new TempFolder();
        string first = CreateIso(folder.Path, "First Game.iso");
        CreateIso(folder.Path, "Second Game.iso");
        string state = Path.Combine(folder.Path, "library-state.json");
        string cache = Path.Combine(folder.Path, "library-cache.json");

        Assert.Equal(0, Invoke(
            "library", "completion", "--game", first, "--set", "abandoned", "--state", state, "--json").Code);

        CliResult completed = Invoke(
            "library", "completion", "--folder", folder.Path, "--status", "completed",
            "--state", state, "--scan-cache", cache, "--json");
        Assert.Equal(0, completed.Code);
        using (JsonDocument json = JsonDocument.Parse(completed.Output))
        {
            Assert.Equal(2, json.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(1, json.RootElement.GetProperty("abandoned").GetInt32());
            Assert.Empty(json.RootElement.GetProperty("games").EnumerateArray());
        }

        CliResult badStatus = Invoke(
            "library", "completion", "--folder", folder.Path, "--status", "nonsense",
            "--state", state, "--scan-cache", cache, "--json");
        Assert.NotEqual(0, badStatus.Code);
        Assert.Contains("Unknown completion status", badStatus.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Completion_RequiresAGameForSetAndAPathThatExists()
    {
        using var folder = new TempFolder();
        string state = Path.Combine(folder.Path, "library-state.json");

        CliResult missingGame = Invoke("library", "completion", "--set", "completed", "--state", state, "--json");
        Assert.NotEqual(0, missingGame.Code);
        Assert.Contains("--game", missingGame.Output, StringComparison.Ordinal);

        CliResult badPath = Invoke(
            "library", "completion", "--game", Path.Combine(folder.Path, "missing.iso"),
            "--set", "completed", "--state", state, "--json");
        Assert.NotEqual(0, badPath.Code);
        Assert.Contains("was not found", badPath.Output, StringComparison.Ordinal);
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
                "5do-completion-" + Guid.NewGuid().ToString("N"));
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
