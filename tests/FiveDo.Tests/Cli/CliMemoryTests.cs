using System;
using System.IO;
using System.Text.Json;
using FiveDo.Machine;
using Xunit;

namespace FiveDo.Tests.Cli;

/// <summary>Covers the UX-52 <c>memory</c> CLI viewer and search commands.</summary>
[Collection("Console")]
public sealed class CliMemoryTests
{
    [Fact]
    public void Read_ShowsARegionRelativeDumpFromASaveState()
    {
        string directory = CreateDirectory();
        try
        {
            string statePath = CreateState(directory);
            CliResult result = Invoke(
                "memory",
                "read",
                "--state",
                statePath,
                "--region",
                "dram",
                "--address",
                "0x100",
                "--length",
                "32",
                "--json");

            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            JsonElement root = document.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("dram", root.GetProperty("region").GetString());
            Assert.Equal(0x100u, root.GetProperty("address").GetUInt32());
            Assert.Equal(32, root.GetProperty("length").GetInt32());
            Assert.Equal(16, root.GetProperty("bytesPerRow").GetInt32());
            Assert.Equal("2 MB DRAM / 1 MB VRAM", root.GetProperty("memoryLayout").GetString());
            var dump = root.GetProperty("dump").GetString();
            Assert.NotNull(dump);
            Assert.StartsWith("0x00000100  00 00 00 00 48 65 6C 6C 6F", dump, StringComparison.Ordinal);
            Assert.Contains("|....Hello", dump, StringComparison.Ordinal);
            Assert.Equal(2, dump.Split('\n').Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Search_FindsTextAndDwordValuesWithRegionLabels()
    {
        string directory = CreateDirectory();
        try
        {
            string statePath = CreateState(directory);
            CliResult text = Invoke(
                "memory",
                "search",
                "--state",
                statePath,
                "--region",
                "all",
                "--type",
                "string",
                "--value",
                "hello",
                "--ignore-case",
                "--json");

            Assert.Equal(0, text.Code);
            using (JsonDocument document = JsonDocument.Parse(text.Output))
            {
                JsonElement root = document.RootElement;
                Assert.Equal("string", root.GetProperty("type").GetString());
                Assert.True(root.GetProperty("ignoreCase").GetBoolean());
                Assert.Equal(1, root.GetProperty("count").GetInt32());
                JsonElement match = root.GetProperty("results")[0];
                Assert.Equal("dram", match.GetProperty("region").GetString());
                Assert.Equal(0x104u, match.GetProperty("address").GetUInt32());
                Assert.Equal(0x104u, match.GetProperty("absoluteAddress").GetUInt32());
            }

            CliResult dword = Invoke(
                "memory",
                "search",
                "--state",
                statePath,
                "--region",
                "vram",
                "--type",
                "32",
                "--value",
                "0xCAFEBABE",
                "--json");

            Assert.Equal(0, dword.Code);
            using JsonDocument dwordDocument = JsonDocument.Parse(dword.Output);
            JsonElement dwordRoot = dwordDocument.RootElement;
            Assert.Equal("dword", dwordRoot.GetProperty("type").GetString());
            Assert.Equal(1, dwordRoot.GetProperty("count").GetInt32());
            JsonElement vram = dwordRoot.GetProperty("results")[0];
            Assert.Equal("vram", vram.GetProperty("region").GetString());
            Assert.Equal(0x40u, vram.GetProperty("address").GetUInt32());
            Assert.Equal(0x00200040u, vram.GetProperty("absoluteAddress").GetUInt32());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Read_WritesTheDumpToAFile()
    {
        string directory = CreateDirectory();
        try
        {
            string statePath = CreateState(directory);
            string outputPath = Path.Combine(directory, "dump.txt");
            CliResult result = Invoke(
                "memory",
                "read",
                "--state",
                statePath,
                "--region",
                "dram",
                "--address",
                "0x100",
                "--length",
                "16",
                "--out",
                outputPath,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.True(File.Exists(outputPath));
            Assert.Contains("Hello", File.ReadAllText(outputPath), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BadRegionOrTypeFailsWithAUserError()
    {
        string directory = CreateDirectory();
        try
        {
            string statePath = CreateState(directory);
            CliResult region = Invoke(
                "memory",
                "read",
                "--state",
                statePath,
                "--region",
                "sram",
                "--json");
            Assert.Equal(1, region.Code);
            Assert.Contains("dram, vram, or all", region.Output, StringComparison.Ordinal);

            CliResult type = Invoke(
                "memory",
                "search",
                "--state",
                statePath,
                "--type",
                "float",
                "--value",
                "1",
                "--json");
            Assert.Equal(1, type.Code);
            Assert.Contains("string, hex, byte, word, or dword", type.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-memory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string CreateState(string directory)
    {
        var machine = new FiveDoMachine();
        machine.LoadBios(new byte[1_048_576]);
        machine.Reset();
        machine.Memory.Ram.Write8(0x104, (byte)'H');
        machine.Memory.Ram.Write8(0x105, (byte)'e');
        machine.Memory.Ram.Write8(0x106, (byte)'l');
        machine.Memory.Ram.Write8(0x107, (byte)'l');
        machine.Memory.Ram.Write8(0x108, (byte)'o');
        machine.Memory.Ram.Write32(0x200, 0xDEADBEEF);
        machine.Memory.Ram.Write32(
            (uint)machine.Memory.Layout.VramBase + 0x40,
            0xCAFEBABE);
        string path = Path.Combine(directory, "state.bin");
        using var stream = File.Create(path);
        machine.SaveState(stream);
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
