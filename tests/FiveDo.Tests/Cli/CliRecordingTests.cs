using System;
using System.IO;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliRecordingTests
{
    [Theory]
    [InlineData("--record-bitrate", "100001")]
    [InlineData("--record-bitrate", "-1")]
    [InlineData("--record-mp4-fps", "61")]
    [InlineData("--record-mp4-fps", "-1")]
    [InlineData("--record-backend", "bogus")]
    [InlineData("--record-codec", "bogus")]
    [InlineData("--record-resolution", "bogus")]
    [InlineData("--record-gif-fps", "0")]
    [InlineData("--record-gif-fps", "61")]
    public void Run_InvalidRecordingOptionFailsWithClearError(string option, string value)
    {
        CliResult result = Invoke("run", option, value, "--json");

        Assert.Equal(1, result.Code);
        Assert.Contains(option, result.Output, StringComparison.Ordinal);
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

    private readonly record struct CliResult(int Code, string Output);
}
