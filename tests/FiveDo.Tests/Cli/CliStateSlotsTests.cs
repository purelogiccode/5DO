using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Host;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliStateSlotsTests
{
    [Fact]
    public void StateSlots_ListsPerGameDirectoriesAndSupportsGameFilter()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-state-slots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            WriteSlot(directory, "9F7D72BC", 0, "Alone in the Dark");
            WriteSlot(directory, "D7672550", 1, "Road Rash");

            CliResult all = Invoke("state", "slots", directory, "--count", "2", "--json");
            Assert.Equal(0, all.Code);
            using (JsonDocument json = JsonDocument.Parse(all.Output))
            {
                JsonElement[] existing = json.RootElement
                    .EnumerateArray()
                    .Where(slot => slot.GetProperty("Exists").GetBoolean())
                    .ToArray();
                Assert.Equal(2, existing.Length);
                Assert.Contains(
                    existing,
                    slot => string.Equals(
                        slot.GetProperty("GameId").GetString(),
                        "9F7D72BC",
                        StringComparison.Ordinal));
                Assert.Contains(
                    existing,
                    slot => string.Equals(
                        slot.GetProperty("GameId").GetString(),
                        "D7672550",
                        StringComparison.Ordinal));
            }

            CliResult filtered = Invoke(
                "state",
                "slots",
                directory,
                "--game",
                "9f7d72bc",
                "--count",
                "2",
                "--json");
            Assert.Equal(0, filtered.Code);
            using (JsonDocument json = JsonDocument.Parse(filtered.Output))
            {
                JsonElement[] slots = json.RootElement.EnumerateArray().ToArray();
                Assert.Equal(2, slots.Length);
                JsonElement existing = Assert.Single(
                    slots,
                    slot => slot.GetProperty("Exists").GetBoolean());
                Assert.Equal("9F7D72BC", existing.GetProperty("GameId").GetString());
                Assert.Contains(
                    Path.Combine("9F7D72BC", "slot-00.tdos"),
                    existing.GetProperty("StatePath").GetString()!,
                    StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void WriteSlot(string root, string gameId, int slot, string gameName)
    {
        string directory = SaveStateLayout.GetGameDirectory(root, gameId);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, $"slot-{slot:D2}.tdos"), [1, 2, 3, 4]);
        File.WriteAllText(
            Path.Combine(directory, $"slot-{slot:D2}.json"),
            JsonSerializer.Serialize(
                new SaveStateSlotMetadata(
                    slot,
                    gameId,
                    gameName,
                    DateTimeOffset.UtcNow,
                    10),
                SaveStateSlotJsonContext.Default.SaveStateSlotMetadata));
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
