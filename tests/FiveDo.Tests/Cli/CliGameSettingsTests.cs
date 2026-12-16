using System;
using System.IO;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliGameSettingsTests
{
    [Fact]
    public void GameSettings_SetShowAndClear()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            CliResult set = Invoke(
                "settings", "game", "set",
                "--game", "ABC123",
                "--renderer", "Vulkan",
                "--output", "Hd720",
                "--overscan", "4,0,4,4",
                "--volume", "0.40",
                "--path", path,
                "--json");
            Assert.Equal(0, set.Code);
            Assert.Contains("\"override\": \"Vulkan\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"4,0,4,4\"", set.Output, StringComparison.Ordinal);

            CliResult show = Invoke(
                "settings", "game", "show",
                "--game", "ABC123",
                "--path", path,
                "--json");
            Assert.Equal(0, show.Code);
            Assert.Contains("\"override\": \"Hd720\"", show.Output, StringComparison.Ordinal);

            CliResult clear = Invoke(
                "settings", "game", "clear",
                "--game", "ABC123",
                "--all",
                "--path", path,
                "--json");
            Assert.Equal(0, clear.Code);

            CliResult after = Invoke(
                "settings", "game", "show",
                "--game", "ABC123",
                "--path", path,
                "--json");
            Assert.Equal(0, after.Code);
            Assert.DoesNotContain("\"override\": \"Vulkan\"", after.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
            int code = global::FiveDo.Cli.Program.Main(args);
            return new CliResult(code, output.GetStringBuilder().Append(error.GetStringBuilder()).ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    private sealed record CliResult(int Code, string Output);
}
