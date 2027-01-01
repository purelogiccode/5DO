using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliM2Tests
{
    [Fact]
    public void M2InfoAndVerify_ReportSetAndRomEntries()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-m2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string zip = Path.Combine(directory, "polystar.zip");
            WriteZip(zip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["623b01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
            });
            CliResult info = Invoke("m2", "info", zip, "--json");
            Assert.Equal(0, info.Code);
            using JsonDocument infoJson = JsonDocument.Parse(info.Output);
            JsonElement infoRoot = infoJson.RootElement;
            Assert.True(infoRoot.GetProperty("ok").GetBoolean());
            Assert.Equal("polystar", infoRoot.GetProperty("setName").GetString());
            Assert.Equal(4, infoRoot.GetProperty("bootRomBytes").GetInt32());
            Assert.Equal(128, infoRoot.GetProperty("eepromBytes").GetInt32());

            CliResult verify = Invoke("m2", "verify", zip, "--json");
            Assert.Equal(0, verify.Code);
            using JsonDocument verifyJson = JsonDocument.Parse(verify.Output);
            JsonElement verifyRoot = verifyJson.RootElement;
            Assert.True(verifyRoot.GetProperty("ok").GetBoolean());
            Assert.True(verifyRoot.GetProperty("verified").GetBoolean());
            Assert.True(verifyRoot.GetProperty("hasEeprom").GetBoolean());
            Assert.False(verifyRoot.GetProperty("hasYmz280b").GetBoolean());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void M2Run_WithLocalPolystarMediaWritesStateAndFrame()
    {
        const string zip = @"G:\MAME\MAME Roms\polystar.zip";
        const string chd = @"G:\MAME\MAME CHDs\polystar\623jaa02.chd";
        if (!File.Exists(zip) || !File.Exists(chd))
        {
            return;
        }

        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-m2-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string statePath = Path.Combine(directory, "slot-00.m2state");
            string framePath = Path.Combine(directory, "frame.png");
            string wavPath = Path.Combine(directory, "audio.wav");
            string nvramDirectory = Path.Combine(directory, "nvram");
            CliResult result = Invoke(
                "m2",
                "run",
                zip,
                "--disc",
                chd,
                "--frames",
                "5",
                "--state-out",
                statePath,
                "--frame-out",
                framePath,
                "--wav-out",
                wavPath,
                "--nvram-dir",
                nvramDirectory,
                "--json");
            Assert.Equal(0, result.Code);
            using JsonDocument json = JsonDocument.Parse(result.Output);
            JsonElement root = json.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("polystar", root.GetProperty("setName").GetString());
            Assert.Equal(5, root.GetProperty("frames").GetInt32());
            Assert.True(File.Exists(statePath));
            Assert.True(File.Exists(framePath));
            Assert.True(File.Exists(wavPath));
            Assert.True(new FileInfo(wavPath).Length > 44);
            Assert.True(File.Exists(Path.Combine(nvramDirectory, "M2", "M2_POLYSTAR", "eeprom.bin")));

            CliResult inspect = Invoke("m2", "state", "inspect", statePath, "--json");
            Assert.Equal(0, inspect.Code);
            using JsonDocument inspectJson = JsonDocument.Parse(inspect.Output);
            JsonElement inspectRoot = inspectJson.RootElement;
            Assert.True(inspectRoot.GetProperty("ok").GetBoolean());
            Assert.Equal(1, inspectRoot.GetProperty("formatVersion").GetInt32());
            Assert.Equal("polystar", inspectRoot.GetProperty("setName").GetString());
            Assert.True(inspectRoot.GetProperty("payloadBytes").GetInt32() > 0);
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
            return new CliResult(code, output.ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    private static void WriteZip(string path, IReadOnlyDictionary<string, byte[]> entries)
    {
        using FileStream stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (KeyValuePair<string, byte[]> entry in entries)
        {
            ZipArchiveEntry zipEntry = archive.CreateEntry(entry.Key);
            using Stream entryStream = zipEntry.Open();
            entryStream.Write(entry.Value);
        }
    }

    private readonly record struct CliResult(int Code, string Output);
}
