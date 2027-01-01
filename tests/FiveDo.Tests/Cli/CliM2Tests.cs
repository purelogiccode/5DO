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

            string nvramDirectory = Path.Combine(directory, "nvram");
            CliResult nvramPath = Invoke("m2", "nvram", "path", zip, "--nvram-dir", nvramDirectory, "--json");
            Assert.Equal(0, nvramPath.Code);
            using JsonDocument nvramJson = JsonDocument.Parse(nvramPath.Output);
            Assert.EndsWith(
                Path.Combine("M2", "M2_POLYSTAR"),
                nvramJson.RootElement.GetProperty("directory").GetString(),
                StringComparison.Ordinal);
            Assert.False(nvramJson.RootElement.GetProperty("eepromExists").GetBoolean());

            CliResult slots = Invoke("m2", "slots", zip, "--save-dir", directory, "--json");
            Assert.Equal(0, slots.Code);
            using JsonDocument slotsJson = JsonDocument.Parse(slots.Output);
            Assert.Equal("polystar", slotsJson.RootElement.GetProperty("setName").GetString());
            Assert.Equal(10, slotsJson.RootElement.GetProperty("slots").GetArrayLength());

            CliResult autoSavePath = Invoke("m2", "autosave", "path", zip, "--save-dir", directory, "--json");
            Assert.Equal(0, autoSavePath.Code);
            using JsonDocument autoSaveJson = JsonDocument.Parse(autoSavePath.Output);
            JsonElement autoSaveRoot = autoSaveJson.RootElement;
            Assert.False(autoSaveRoot.GetProperty("exists").GetBoolean());
            Assert.EndsWith(
                Path.Combine("M2_POLYSTAR", "autosave.m2state"),
                autoSaveRoot.GetProperty("path").GetString(),
                StringComparison.Ordinal);

            CliResult autoSaveResetWithoutYes = Invoke("m2", "autosave", "reset", zip, "--save-dir", directory);
            Assert.Equal(1, autoSaveResetWithoutYes.Code);

            string reportPath = Path.Combine(directory, "m2-report.json");
            CliResult diagnostics = Invoke(
                "m2",
                "diagnostics",
                zip,
                "--save-dir",
                directory,
                "--nvram-dir",
                Path.Combine(directory, "nvram"),
                "--out",
                reportPath,
                "--json");
            Assert.Equal(0, diagnostics.Code);
            using JsonDocument diagnosticsJson = JsonDocument.Parse(diagnostics.Output);
            JsonElement reportRoot = diagnosticsJson.RootElement;
            Assert.True(reportRoot.GetProperty("ok").GetBoolean());
            JsonElement report = reportRoot.GetProperty("report");
            Assert.Equal("polystar", report.GetProperty("setName").GetString());
            Assert.Equal(0, report.GetProperty("existingSlots").GetInt32());
            Assert.False(report.GetProperty("autoSaveExists").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(report.GetProperty("inputConfigName").GetString()));
            Assert.True(File.Exists(reportPath));
            using JsonDocument reportFileJson = JsonDocument.Parse(File.ReadAllText(reportPath));
            Assert.Equal("polystar", reportFileJson.RootElement.GetProperty("setName").GetString());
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
            string runSaveRoot = Path.Combine(directory, "run-states");
            string scriptPath = Path.Combine(directory, "input.txt");
            File.WriteAllText(scriptPath, "0 None\n1 Start,A\n3 None\n");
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
                "--save-dir",
                runSaveRoot,
                "--input-script",
                scriptPath,
                "--autosave-out",
                "--json");
            Assert.Equal(0, result.Code);
            using JsonDocument json = JsonDocument.Parse(result.Output);
            JsonElement root = json.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("polystar", root.GetProperty("setName").GetString());
            Assert.Equal(5, root.GetProperty("frames").GetInt32());
            Assert.Equal(scriptPath, root.GetProperty("inputScript").GetString());
            string autoSavePath = root.GetProperty("autoSaveOut").GetString() ?? string.Empty;
            Assert.EndsWith(
                Path.Combine("M2_POLYSTAR", "autosave.m2state"),
                autoSavePath,
                StringComparison.Ordinal);
            Assert.True(File.Exists(autoSavePath));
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

            string saveRoot = Path.Combine(directory, "states");
            string setDirectory = Path.Combine(saveRoot, "M2_POLYSTAR");
            Directory.CreateDirectory(setDirectory);
            File.Copy(statePath, Path.Combine(setDirectory, "slot-00.m2state"), overwrite: true);
            CliResult slots = Invoke("m2", "slots", zip, "--save-dir", saveRoot, "--json");
            Assert.Equal(0, slots.Code);
            using JsonDocument slotsJson = JsonDocument.Parse(slots.Output);
            JsonElement firstSlot = slotsJson.RootElement.GetProperty("slots")[0];
            Assert.True(firstSlot.GetProperty("exists").GetBoolean());
            Assert.Equal(1, firstSlot.GetProperty("formatVersion").GetInt32());

            string nvramTarget = Path.Combine(nvramDirectory, "M2", "M2_POLYSTAR", "eeprom.bin");
            Assert.True(File.Exists(nvramTarget));
            CliResult nvramReset = Invoke("m2", "nvram", "reset", zip, "--nvram-dir", nvramDirectory, "--yes", "--json");
            Assert.Equal(0, nvramReset.Code);
            using JsonDocument resetJson = JsonDocument.Parse(nvramReset.Output);
            Assert.False(resetJson.RootElement.GetProperty("eepromExists").GetBoolean());
            Assert.False(File.Exists(nvramTarget));

            CliResult autoSaveInfo = Invoke("m2", "autosave", "path", zip, "--save-dir", runSaveRoot, "--json");
            Assert.Equal(0, autoSaveInfo.Code);
            using JsonDocument autoSaveInfoJson = JsonDocument.Parse(autoSaveInfo.Output);
            JsonElement autoSaveInfoRoot = autoSaveInfoJson.RootElement;
            Assert.True(autoSaveInfoRoot.GetProperty("exists").GetBoolean());
            Assert.True(autoSaveInfoRoot.GetProperty("payloadBytes").GetInt32() > 0);
            Assert.Equal("polystar", autoSaveInfoRoot.GetProperty("stateSetName").GetString());

            CliResult autoResume = Invoke(
                "m2",
                "run",
                zip,
                "--disc",
                chd,
                "--frames",
                "1",
                "--save-dir",
                runSaveRoot,
                "--autosave-in",
                "--nvram-dir",
                nvramDirectory,
                "--json");
            Assert.Equal(0, autoResume.Code);
            using JsonDocument autoResumeJson = JsonDocument.Parse(autoResume.Output);
            Assert.Equal(autoSavePath, autoResumeJson.RootElement.GetProperty("autoSaveIn").GetString());

            CliResult autoSaveReset = Invoke(
                "m2",
                "autosave",
                "reset",
                zip,
                "--save-dir",
                runSaveRoot,
                "--yes",
                "--json");
            Assert.Equal(0, autoSaveReset.Code);
            using JsonDocument autoSaveResetJson = JsonDocument.Parse(autoSaveReset.Output);
            Assert.False(autoSaveResetJson.RootElement.GetProperty("exists").GetBoolean());
            Assert.False(File.Exists(autoSavePath));

            CliResult smoke = Invoke(
                "m2",
                "smoke",
                zip,
                "--disc",
                chd,
                "--frames",
                "2",
                "--input-script",
                scriptPath,
                "--json");
            Assert.Equal(0, smoke.Code);
            using JsonDocument smokeJson = JsonDocument.Parse(smoke.Output);
            JsonElement smokeRoot = smokeJson.RootElement;
            Assert.True(smokeRoot.GetProperty("ok").GetBoolean());
            Assert.True(smokeRoot.GetProperty("verified").GetBoolean());
            Assert.True(smokeRoot.GetProperty("match").GetBoolean());
            Assert.Equal(scriptPath, smokeRoot.GetProperty("inputScript").GetString());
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
