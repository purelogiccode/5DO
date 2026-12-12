using System;
using System.IO;
using System.Text.Json;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliLibraryListTests
{
    [Fact]
    public void List_ReportsCompatibilityWhenRequested()
    {
        using var folder = new TempFolder();
        CreateIso(folder.Path, "Crash 'n Burn.iso");
        CreateIso(folder.Path, "Unmatched Game.iso");
        string cache = Path.Combine(folder.Path, "library-cache.json");

        CliResult result = Invoke(
            "library", "list", "--folder", folder.Path, "--compat", "--scan-cache", cache, "--json");

        Assert.Equal(0, result.Code);
        Assert.Equal(string.Empty, result.Error);
        using JsonDocument json = JsonDocument.Parse(result.Output);
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(2, json.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("playable").GetInt32());
        Assert.Equal(0, json.RootElement.GetProperty("unplayable").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("ungraded").GetInt32());
        Assert.True(json.RootElement.GetProperty("showCompatibility").GetBoolean());

        JsonElement graded = default;
        JsonElement ungraded = default;
        foreach (JsonElement entry in json.RootElement.GetProperty("games").EnumerateArray())
        {
            if (string.Equals(
                    entry.GetProperty("gameName").GetString(),
                    "Crash 'n Burn",
                    StringComparison.Ordinal))
            {
                graded = entry;
            }
            else
            {
                ungraded = entry;
            }
        }

        Assert.Equal("Playable", graded.GetProperty("compatibility").GetString());
        Assert.Equal("Good", graded.GetProperty("grade").GetString());
        Assert.Equal("Unknown", ungraded.GetProperty("compatibility").GetString());
        Assert.Equal(string.Empty, ungraded.GetProperty("grade").GetString());
    }

    [Fact]
    public void List_PrintsTheCompatibilityColumnsInTextMode()
    {
        using var folder = new TempFolder();
        CreateIso(folder.Path, "Crash 'n Burn.iso");
        string cache = Path.Combine(folder.Path, "library-cache.json");

        CliResult result = Invoke(
            "library", "list", "--folder", folder.Path, "--compat", "--scan-cache", cache);

        Assert.Equal(0, result.Code);
        Assert.Contains("compat", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Playable", result.Output, StringComparison.Ordinal);
        Assert.Contains("Good", result.Output, StringComparison.Ordinal);
        Assert.Contains("Crash 'n Burn", result.Output, StringComparison.Ordinal);
        Assert.Contains("playable:    1", result.Output, StringComparison.Ordinal);
        Assert.Contains("ungraded:    0", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Library_RejectsAnUnknownSubcommand()
    {
        CliResult result = Invoke("library", "nonsense");

        Assert.NotEqual(0, result.Code);
        Assert.Contains("'list'", result.Error, StringComparison.Ordinal);
        Assert.Contains("'verify'", result.Error, StringComparison.Ordinal);
        Assert.Contains("'completion'", result.Error, StringComparison.Ordinal);
    }

    private static void CreateIso(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        var data = new byte[2048 * 3];
        var seed = 0;
        foreach (var character in name)
        {
            seed += character;
        }

        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i + seed) % 251);
        }

        File.WriteAllBytes(path, data);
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
                "5do-library-list-" + Guid.NewGuid().ToString("N"));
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
