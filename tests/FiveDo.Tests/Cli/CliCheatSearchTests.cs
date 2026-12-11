using System;
using System.IO;
using System.Text.Json;
using FiveDo.Machine;

namespace FiveDo.Tests.Cli;

/// <summary>Covers the UX-48 <c>cheat search</c> CLI command.</summary>
[Collection("Console")]
public sealed class CliCheatSearchTests
{
    [Fact]
    public void Search_FirstAndFollowUpScanRoundTripThroughJson()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-ramsearch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var machine = new FiveDoMachine();
            machine.LoadBios(new byte[1_048_576]);
            machine.Reset();
            machine.Memory.Ram.Write32(0x1000, 0x12345678);
            machine.Memory.Ram.Write32(0x2000, 0x12345678);
            machine.Memory.Ram.Write32(0x3000, 0x99999999);
            string firstState = Path.Combine(directory, "first.state");
            SaveState(machine, firstState);
            string scanPath = Path.Combine(directory, "scan.json");

            CliResult first = Invoke(
                "cheat",
                "search",
                "--state",
                firstState,
                "--value",
                "0x12345678",
                "--size",
                "32",
                "--out",
                scanPath,
                "--json");

            Assert.Equal(0, first.Code);
            using (JsonDocument document = JsonDocument.Parse(first.Output))
            {
                JsonElement root = document.RootElement;
                Assert.True(root.GetProperty("ok").GetBoolean());
                Assert.Equal("dword", root.GetProperty("size").GetString());
                Assert.Equal(4, root.GetProperty("alignment").GetInt32());
                Assert.Equal(2, root.GetProperty("count").GetInt32());
                Assert.False(root.GetProperty("truncated").GetBoolean());
                JsonElement results = root.GetProperty("results");
                Assert.Equal(2, results.GetArrayLength());
                Assert.Equal(0x1000u, results[0].GetProperty("address").GetUInt32());
                Assert.Equal(
                    "write32 0x00001000 = 0x12345678",
                    results[0].GetProperty("writeCode").GetString());
                Assert.Equal(0x2000u, results[1].GetProperty("address").GetUInt32());
            }

            Assert.True(File.Exists(scanPath));

            CliResult lessOrEqual = Invoke(
                "cheat",
                "search",
                "--state",
                firstState,
                "--scan",
                scanPath,
                "--compare",
                "less-or-equal",
                "--value",
                "0x12345678",
                "--json");
            Assert.Equal(0, lessOrEqual.Code);
            using (JsonDocument lessDocument = JsonDocument.Parse(lessOrEqual.Output))
            {
                Assert.Equal(2, lessDocument.RootElement.GetProperty("count").GetInt32());
                Assert.Equal(
                    "lessorequal",
                    lessDocument.RootElement.GetProperty("comparison").GetString());
            }

            CliResult notEqual = Invoke(
                "cheat",
                "search",
                "--state",
                firstState,
                "--scan",
                scanPath,
                "--compare",
                "not-equal",
                "--value",
                "0x12345678",
                "--json");
            Assert.Equal(0, notEqual.Code);
            using (JsonDocument notEqualDocument = JsonDocument.Parse(notEqual.Output))
            {
                Assert.Equal(0, notEqualDocument.RootElement.GetProperty("count").GetInt32());
            }

            machine.Memory.Ram.Write32(0x1000, 0x11111111);
            string secondState = Path.Combine(directory, "second.state");
            SaveState(machine, secondState);

            CliResult second = Invoke(
                "cheat",
                "search",
                "--state",
                secondState,
                "--scan",
                scanPath,
                "--compare",
                "changed",
                "--value",
                "0",
                "--json");

            Assert.Equal(0, second.Code);
            using JsonDocument secondDocument = JsonDocument.Parse(second.Output);
            JsonElement secondRoot = secondDocument.RootElement;
            Assert.True(secondRoot.GetProperty("ok").GetBoolean());
            Assert.Equal("changed", secondRoot.GetProperty("comparison").GetString());
            Assert.Equal(1, secondRoot.GetProperty("count").GetInt32());
            JsonElement kept = secondRoot.GetProperty("results")[0];
            Assert.Equal(0x1000u, kept.GetProperty("address").GetUInt32());
            Assert.Equal(0x11111111u, kept.GetProperty("value").GetUInt32());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Search_FirstScanWithoutValueFails()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-ramsearch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var machine = new FiveDoMachine();
            machine.RunFrames(1);
            string statePath = Path.Combine(directory, "run.state");
            SaveState(machine, statePath);

            CliResult result = Invoke(
                "cheat",
                "search",
                "--state",
                statePath,
                "--json");

            Assert.Equal(1, result.Code);
            Assert.Contains("--value", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void SaveState(FiveDoMachine machine, string path)
    {
        using var stream = File.Create(path);
        machine.SaveState(stream);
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
            return new CliResult(code, output.ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    private readonly record struct CliResult(int Code, string Output);
}
