using System;
using System.IO;
using System.Text.Json;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliMetadataMediaTests
{
    [Fact]
    public void MetadataMedia_List_PrintsAttachedMedia()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-metadata-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string metadata = Path.Combine(directory, "metadata.json");
            File.WriteAllText(
                metadata,
                """
                {
                  "Version": 1,
                  "Records": [
                    {
                      "GameId": "TEST0001",
                      "Title": "Test Game",
                      "Media": ["manual.pdf", "cover.png"]
                    }
                  ]
                }
                """);

            CliResult result = Invoke(
                "metadata",
                "media",
                "--game-id",
                "TEST0001",
                "--list",
                "--metadata",
                metadata,
                "--json");

            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(2, document.RootElement.GetProperty("media").GetArrayLength());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MetadataMedia_List_RejectsCombiningAddAndRemove()
    {
        CliResult result = Invoke(
            "metadata",
            "media",
            "--game-id",
            "TEST0001",
            "--list",
            "--add",
            "manual.pdf",
            "--json");

        Assert.Equal(1, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        Assert.False(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains("only one of", document.RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);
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

    private sealed record CliResult(int Code, string Output);
}
