using System;
using System.IO;
using System.Text.Json;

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
                "--active-input-devices", "3",
                "--arm-timing", "Arm60Datasheet",
                "--clio-timers", "OperaScheduler",
                "--cel-timing", "OperaBusy",
                "--cd-timing", "OperaCycleBased",
                "--cd-speed", "X8",
                "--cpu-clock", "1.5",
                "--memory", "Dram4MbVram2Mb",
                "--cpu-backend", "Jit",
                "--random-seed", "0xCAFEBABE",
                "--fix-mode", "0x3",
                "--high-res", "false",
                "--true-2x", "false",
                "--deinterlace", "Bob",
                "--opera-dipir", "true",
                "--opera-soft-reset", "true",
                "--swi-hle", "true",
                "--cd-volume", "0.25",
                "--cd-mute", "true",
                "--run-ahead", "1",
                "--frame-delay", "2",
                "--vrr", "true",
                "--audio-sync", "-20",
                "--nvram-storage", "PerGame",
                "--nvram-version", "2",
                "--bios-md5", "0123456789abcdef0123456789abcdef",
                "--path", path,
                "--json");
            Assert.Equal(0, set.Code);
            Assert.Contains("\"override\": \"Vulkan\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"4,0,4,4\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"Arm60Datasheet\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"OperaScheduler\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"OperaBusy\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"OperaCycleBased\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"X8\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"1.5\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"0x00000003\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"0xcafebabe\"", set.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"PerGame\"", set.Output, StringComparison.Ordinal);
            Assert.Contains(
                "\"override\": \"0123456789ABCDEF0123456789ABCDEF\"",
                set.Output,
                StringComparison.Ordinal);
            Assert.Equal("Arm60Datasheet", GetOverride(set.Output, "arm-timing"));
            Assert.Equal("false", GetOverride(set.Output, "high-res"));
            Assert.Equal("false", GetOverride(set.Output, "true-2x"));
            Assert.Equal("true", GetOverride(set.Output, "opera-dipir"));
            Assert.Equal("0xcafebabe", GetOverride(set.Output, "random-seed"));
            Assert.Equal("0123456789ABCDEF0123456789ABCDEF", GetOverride(set.Output, "bios"));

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
            Assert.DoesNotContain("\"override\": \"Arm60Datasheet\"", after.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameSettings_ClearNamedEmulationOverrideKeepsOthers()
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
                "--arm-timing", "Arm60Datasheet",
                "--cel-timing", "OperaBusy",
                "--high-res", "false",
                "--path", path,
                "--json");
            Assert.Equal(0, set.Code);
            Assert.Equal("false", GetOverride(set.Output, "high-res"));

            CliResult clear = Invoke(
                "settings", "game", "clear",
                "--game", "ABC123",
                "--cel-timing",
                "--high-res",
                "--path", path,
                "--json");
            Assert.Equal(0, clear.Code);
            Assert.DoesNotContain("\"override\": \"OperaBusy\"", clear.Output, StringComparison.Ordinal);
            Assert.Contains("\"override\": \"Arm60Datasheet\"", clear.Output, StringComparison.Ordinal);
            Assert.Null(GetOverride(clear.Output, "cel-timing"));
            Assert.Null(GetOverride(clear.Output, "high-res"));
            Assert.Equal("Arm60Datasheet", GetOverride(clear.Output, "arm-timing"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameSettings_InvalidEmulationValueFailsWithoutSaving()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            CliResult result = Invoke(
                "settings", "game", "set",
                "--game", "ABC123",
                "--run-ahead", "5",
                "--path", path,
                "--json");
            Assert.NotEqual(0, result.Code);
            Assert.False(File.Exists(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameSettings_ClearRejectsUnknownAndMissingOptionsWithoutClearing()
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
                "--path", path,
                "--json");
            Assert.Equal(0, set.Code);

            CliResult unknown = Invoke(
                "settings", "game", "clear",
                "--game", "ABC123",
                "--rendrer",
                "--path", path,
                "--json");
            Assert.NotEqual(0, unknown.Code);

            CliResult missing = Invoke(
                "settings", "game", "clear",
                "--game", "ABC123",
                "--path", path,
                "--json");
            Assert.NotEqual(0, missing.Code);

            CliResult show = Invoke(
                "settings", "game", "show",
                "--game", "ABC123",
                "--path", path,
                "--json");
            Assert.Equal(0, show.Code);
            Assert.Equal("Vulkan", GetOverride(show.Output, "renderer"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameSettings_SetRejectsUnknownOptionsWithoutSaving()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            CliResult result = Invoke(
                "settings", "game", "set",
                "--game", "ABC123",
                "--rendrer", "Vulkan",
                "--path", path,
                "--json");
            Assert.NotEqual(0, result.Code);
            Assert.False(File.Exists(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameSettings_FullGameIdIsNormalizedInJsonOutput()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            CliResult result = Invoke(
                "settings", "game", "show",
                "--game", "5282889f1a84cdd0d4656b83605bfb3e",
                "--path", path,
                "--json");
            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            Assert.Equal("5282889F", document.RootElement.GetProperty("gameId").GetString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string? GetOverride(string json, string key)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        foreach (JsonElement setting in document.RootElement.GetProperty("settings").EnumerateArray())
        {
            if (string.Equals(setting.GetProperty("key").GetString(), key, StringComparison.Ordinal))
            {
                JsonElement value = setting.GetProperty("override");
                return value.ValueKind == JsonValueKind.Null ? null : value.GetString();
            }
        }

        throw new InvalidOperationException($"Setting '{key}' was not present in the CLI output.");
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
