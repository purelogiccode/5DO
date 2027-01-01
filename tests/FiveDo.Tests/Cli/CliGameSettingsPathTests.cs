using System;
using System.IO;
using System.Text.Json;
using FiveDo.Host;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliGameSettingsPathTests
{
    [Fact]
    public void SettingsGamePath_ResolvesConfigPathForExplicitSettingsFile()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-game-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string settingsPath = Path.Combine(directory, "settings.json");
            CliResult result = Invoke(
                "settings",
                "game",
                "path",
                "--game",
                "5282889f",
                "--path",
                settingsPath,
                "--json");
            Assert.Equal(0, result.Code);
            using (JsonDocument json = JsonDocument.Parse(result.Output))
            {
                JsonElement root = json.RootElement;
                Assert.True(root.GetProperty("ok").GetBoolean());
                Assert.Equal("5282889F", root.GetProperty("gameId").GetString());
                Assert.Equal(settingsPath, root.GetProperty("settingsPath").GetString());
                Assert.Equal(
                    Path.Combine(directory, "game-configs", "5282889F.json"),
                    root.GetProperty("configPath").GetString());
                Assert.False(root.GetProperty("exists").GetBoolean());
            }

            string configPath = AppSettingsStore.GetGameConfigPath(
                "5282889F",
                settingsPath);
            Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
            File.WriteAllText(configPath, "{}");
            CliResult exists = Invoke(
                "settings",
                "game",
                "path",
                "--game",
                "5282889F",
                "--path",
                settingsPath,
                "--json");
            Assert.Equal(0, exists.Code);
            using (JsonDocument json = JsonDocument.Parse(exists.Output))
            {
                Assert.True(json.RootElement.GetProperty("exists").GetBoolean());
            }

            CliResult text = Invoke(
                "settings",
                "game",
                "path",
                "--game",
                "5282889F",
                "--path",
                settingsPath);
            Assert.Equal(0, text.Code);
            Assert.Equal(configPath, text.Output.Trim(), StringComparer.Ordinal);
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
            var code = global::FiveDo.Cli.Program.Main(args);
            return new CliResult(
                code,
                output.GetStringBuilder().Append(error.GetStringBuilder()).ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    private sealed record CliResult(int Code, string Output);
}
