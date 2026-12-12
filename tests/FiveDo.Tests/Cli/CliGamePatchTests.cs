using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliGamePatchTests
{
    [Fact]
    public void PatchCommands_ImportListVerifyDisableAndScan()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-patches-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string isoPath = Path.Combine(directory, "clean.iso");
            string patchPath = Path.Combine(directory, "fix.ips");
            string patchRoot = Path.Combine(directory, "patches");
            File.WriteAllBytes(isoPath, BuildIso());
            File.WriteAllBytes(patchPath, BuildIps());
            string previousData = Environment.GetEnvironmentVariable("FIVEDO_DATA_DIR") ?? string.Empty;
            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", Path.Combine(directory, "data"));
            try
            {
                CliResult imported = Invoke(
                    "patch",
                    "import",
                    patchPath,
                    "--game",
                    "TESTGAME",
                    "--enable",
                    "--name",
                    "Test fix",
                    "--patch-dir",
                    patchRoot,
                    "--json");
                Assert.Equal(0, imported.Code);
                using JsonDocument importJson = JsonDocument.Parse(imported.Output);
                JsonElement importRoot = importJson.RootElement;
                Assert.True(importRoot.GetProperty("ok").GetBoolean());
                var entryId = importRoot.GetProperty("entry").GetProperty("id").GetString();
                Assert.False(string.IsNullOrEmpty(entryId));
                Assert.True(importRoot.GetProperty("entry").GetProperty("enabled").GetBoolean());

                CliResult listed = Invoke(
                    "patch",
                    "list",
                    "--game",
                    "TESTGAME",
                    "--patch-dir",
                    patchRoot,
                    "--json");
                Assert.Equal(0, listed.Code);
                using JsonDocument listJson = JsonDocument.Parse(listed.Output);
                JsonElement listRoot = listJson.RootElement;
                Assert.True(listRoot.GetProperty("ok").GetBoolean());
                Assert.Single(listRoot.GetProperty("patches").EnumerateArray());
                Assert.False(string.IsNullOrEmpty(
                    listRoot.GetProperty("patchSetHash").GetString()));

                CliResult verified = Invoke(
                    "patch",
                    "verify",
                    "--game",
                    "TESTGAME",
                    "--source",
                    isoPath,
                    "--patch-dir",
                    patchRoot,
                    "--json");
                Assert.Equal(0, verified.Code);
                using JsonDocument verifyJson = JsonDocument.Parse(verified.Output);
                JsonElement verifyRoot = verifyJson.RootElement;
                Assert.True(verifyRoot.GetProperty("ok").GetBoolean());
                Assert.False(string.Equals(
                    verifyRoot.GetProperty("sourceSha256").GetString(),
                    verifyRoot.GetProperty("targetSha256").GetString(),
                    StringComparison.Ordinal));

                CliResult disabled = Invoke(
                    "patch",
                    "disable",
                    entryId!,
                    "--game",
                    "TESTGAME",
                    "--patch-dir",
                    patchRoot,
                    "--json");
                Assert.Equal(0, disabled.Code);
                using JsonDocument disableJson = JsonDocument.Parse(disabled.Output);
                Assert.False(disableJson.RootElement.GetProperty("enabled").GetBoolean());

                CliResult scanned = Invoke(
                    "patch",
                    "scan",
                    patchRoot,
                    "--patch-dir",
                    patchRoot,
                    "--json");
                Assert.Equal(0, scanned.Code);
                using JsonDocument scanJson = JsonDocument.Parse(scanned.Output);
                Assert.Single(scanJson.RootElement.GetProperty("patches").EnumerateArray());
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    "FIVEDO_DATA_DIR",
                    previousData.Length == 0 ? null : previousData);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void PatchImport_RejectsAnExpectedHashMismatch()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-patches-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string patchPath = Path.Combine(directory, "fix.ips");
            File.WriteAllBytes(patchPath, BuildIps());
            CliResult result = Invoke(
                "patch",
                "import",
                patchPath,
                "--game",
                "TESTGAME",
                "--patch-dir",
                Path.Combine(directory, "patches"),
                "--sha256",
                new string('0', 64),
                "--json");
            Assert.Equal(1, result.Code);
            using JsonDocument json = JsonDocument.Parse(result.Output);
            Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static byte[] BuildIso()
    {
        var data = new byte[24 * 2048];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 7);
        }

        return data;
    }

    private static byte[] BuildIps()
    {
        using var stream = new MemoryStream();
        stream.Write("PATCH"u8);
        stream.Write([0, 0, 0x11, 0, 4, 0xDE, 0xAD, 0xBE, 0xEF]);
        stream.Write([0, 0x10, 4, 0, 3, 1, 2, 3]);
        stream.Write("EOF"u8);
        return stream.ToArray();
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
}
