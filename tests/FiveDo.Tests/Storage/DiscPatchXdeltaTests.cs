using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

/// <summary>Covers SYS-32 xdelta3/VCDIFF application and inspection.</summary>
public sealed class DiscPatchXdeltaTests
{
    [Fact]
    public void Xdelta3_RealXdelta3Fixtures_RoundTripAndInspect()
    {
        string? xdelta = Environment.GetEnvironmentVariable("FIVEDO_XDELTA");
        if (string.IsNullOrWhiteSpace(xdelta) || !File.Exists(xdelta))
        {
            return;
        }

        string directory = Environment.GetEnvironmentVariable("FIVEDO_XDELTA_FIXTURES")
            ?? Path.Combine(Path.GetTempPath(), "fivedo-xdelta-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sourcePath = Path.Combine(directory, "source.bin");
            string targetPath = Path.Combine(directory, "target.bin");
            File.WriteAllBytes(sourcePath, XdeltaFixtureData.Source);
            File.WriteAllBytes(targetPath, XdeltaFixtureData.Target);

            foreach (string mode in new[] { "none", "lzma", "djw" })
            {
                string patchPath = Path.Combine(directory, $"xdelta-{mode}.patch");
                File.Delete(patchPath);
                RunXdelta(xdelta, "-e", "-S", mode, "-s", sourcePath, targetPath, patchPath);
                byte[] patch = File.ReadAllBytes(patchPath);
                byte[] actual = DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, patch);
                Assert.Equal(XdeltaFixtureData.Target, actual);

                DiscPatchInfo info = DiscPatch.Inspect(patchPath, sourcePath);
                Assert.Equal(DiscPatchFormat.Xdelta3, info.Format);
                Assert.Equal(mode, info.SecondaryCompressor);
                Assert.Equal(XdeltaFixtureData.Target.Length, info.TargetBytes);
                Assert.Equal(XdeltaFixtureData.Source.Length, info.SourceBytes);
                Assert.True(info.SourceSizeMatches);
                Assert.Equal(1, info.WindowCount);
                Assert.NotNull(info.SourceName);
                Assert.NotNull(info.TargetName);
            }

            string fgkPath = Path.Combine(directory, "xdelta-fgk.patch");
            File.Delete(fgkPath);
            RunXdelta(xdelta, "-e", "-S", "fgk", "-s", sourcePath, targetPath, fgkPath);
            DiscPatchInfo fgkInfo = DiscPatch.Inspect(fgkPath, sourcePath);
            Assert.Equal("fgk", fgkInfo.SecondaryCompressor);
            DiscPatchException exception = Assert.Throws<DiscPatchException>(
                () => DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, File.ReadAllBytes(fgkPath)));
            Assert.Contains("FGK", exception.Message, StringComparison.Ordinal);

            string multiPath = Path.Combine(directory, "xdelta-multiwindow.patch");
            File.Delete(multiPath);
            RunXdelta(
                xdelta,
                "-e",
                "-S",
                "lzma",
                "-W",
                "16384",
                "-s",
                sourcePath,
                targetPath,
                multiPath);
            byte[] multiPatch = File.ReadAllBytes(multiPath);
            Assert.Equal(XdeltaFixtureData.Target, DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, multiPatch));
            DiscPatchInfo multiInfo = DiscPatch.Inspect(multiPath, sourcePath);
            Assert.True(multiInfo.WindowCount > 1);
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("FIVEDO_XDELTA_FIXTURES") is null)
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("none")]
    [InlineData("lzma")]
    [InlineData("djw")]
    public void Xdelta3_CommittedFixtures_RoundTrip(string mode)
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            $"xdelta-{mode}.patch");
        Assert.True(File.Exists(path), $"Missing xdelta3 fixture: {path}");
        byte[] patch = File.ReadAllBytes(path);
        byte[] actual = DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, patch);
        Assert.Equal(XdeltaFixtureData.Target, actual);

        DiscPatchInfo info = DiscPatch.Inspect(path);
        Assert.Equal(DiscPatchFormat.Xdelta3, info.Format);
        Assert.Equal(mode, info.SecondaryCompressor);
        Assert.Equal(XdeltaFixtureData.Target.Length, info.TargetBytes);
        Assert.Equal(XdeltaFixtureData.Source.Length, info.SourceBytes);
        Assert.Equal(1, info.WindowCount);
    }

    [Fact]
    public void Xdelta3_FgkIsReportedButRejected()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-fgk.patch");
        Assert.True(File.Exists(path), $"Missing xdelta3 fixture: {path}");
        DiscPatchInfo info = DiscPatch.Inspect(path);
        Assert.Equal("fgk", info.SecondaryCompressor);
        Assert.Contains("FGK", info.Note, StringComparison.Ordinal);
        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, File.ReadAllBytes(path)));
        Assert.Contains("FGK", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Xdelta3_RejectsTruncatedOrUnsupportedHeaders()
    {
        byte[] source = XdeltaFixtureData.Source;
        Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(source, [0xD6, 0xC3, 0xC4, 0x00, 0x00]));
        Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(source, [0xD6, 0xC3, 0xC4, 0x00, 0x01, 0x7F]));
        DiscPatchException codeTable = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(source, [0xD6, 0xC3, 0xC4, 0x00, 0x02]));
        Assert.Contains("code table", codeTable.Message, StringComparison.OrdinalIgnoreCase);

        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-none.patch");
        byte[] patch = File.ReadAllBytes(path);
        Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(source, patch.AsSpan(0, 20)));
    }

    [Fact]
    public void Xdelta3_RejectsASourceThatIsTooShort()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-none.patch");
        Assert.True(File.Exists(path), $"Missing xdelta3 fixture: {path}");
        byte[] patch = File.ReadAllBytes(path);
        byte[] shortSource = XdeltaFixtureData.Source
            .AsSpan(0, XdeltaFixtureData.Source.Length - 1)
            .ToArray();
        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(shortSource, patch));
        Assert.Contains("source", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Xdelta3_CommittedMultiWindow_RoundTrip()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-multiwindow.patch");
        Assert.True(File.Exists(path), $"Missing xdelta3 fixture: {path}");
        byte[] patch = File.ReadAllBytes(path);
        DiscPatchInfo info = DiscPatch.Inspect(path);
        Assert.True(info.WindowCount > 1);
        Assert.Equal("lzma", info.SecondaryCompressor);
        Assert.Equal(XdeltaFixtureData.Target, DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, patch));
    }

    [Fact]
    public void Xdelta3_AppHeaderHashesAreValidated()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-appheader.patch");
        Assert.True(File.Exists(path), $"Missing xdelta3 fixture: {path}");
        byte[] patch = File.ReadAllBytes(path);
        DiscPatchInfo info = DiscPatch.Inspect(path);
        Assert.Equal(
            Convert.ToHexString(SHA256.HashData(XdeltaFixtureData.Source)).ToLowerInvariant(),
            info.SourceSha256);
        Assert.Equal(
            Convert.ToHexString(SHA256.HashData(XdeltaFixtureData.Target)).ToLowerInvariant(),
            info.TargetSha256);
        Assert.Equal(XdeltaFixtureData.Target, DiscPatch.ApplyToBytes(XdeltaFixtureData.Source, patch));

        byte[] wrongSource = (byte[])XdeltaFixtureData.Source.Clone();
        wrongSource[0] ^= 0xFF;
        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(wrongSource, patch));
        Assert.Contains("source SHA-256", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Xdelta3_InspectReportsSourceMismatch()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-none.patch");
        Assert.True(File.Exists(path), $"Missing xdelta3 fixture: {path}");
        DiscPatchInfo matches = DiscPatch.Inspect(path);
        Assert.Null(matches.SourceSizeMatches);

        string wrongPath = Path.Combine(Path.GetTempPath(), $"fivedo-xdelta-wrong-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(wrongPath, new byte[XdeltaFixtureData.Source.Length - 1]);
            DiscPatchInfo mismatch = DiscPatch.Inspect(path, wrongPath);
            Assert.False(mismatch.SourceSizeMatches);
        }
        finally
        {
            File.Delete(wrongPath);
        }
    }

    private static void RunXdelta(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)
            ?? throw new InvalidOperationException("xdelta3 could not be started.");
        process.WaitForExit();
        string error = process.StandardError.ReadToEnd();
        string output = process.StandardOutput.ReadToEnd();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"xdelta3 exited with {process.ExitCode}: {error}{output}");
        }
    }
}

/// <summary>Deterministic source/target pair shared by the xdelta3 tests.</summary>
internal static class XdeltaFixtureData
{
    private const int SourceSize = 256 * 1024;

    public static byte[] Source { get; } = BuildSource();

    public static byte[] Target { get; } = BuildTarget(Source);

    private static byte[] BuildSource()
    {
        var data = new byte[SourceSize];
        uint state = 0x12345678;
        for (var i = 0; i < data.Length; i++)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            data[i] = (byte)(state >> 24);
        }

        return data;
    }

    private static byte[] BuildTarget(byte[] source)
    {
        var target = new List<byte>(source);
        uint state = 0x9E3779B9;
        for (var i = 0; i < 128; i++)
        {
            state = unchecked(state * 1103515245u + 12345u);
            var position = (int)(state % (uint)target.Count);
            target[position] ^= 0x5A;
        }

        var insert = new byte[1024];
        for (var i = 0; i < insert.Length; i++)
        {
            state = unchecked(state * 1103515245u + 12345u);
            insert[i] = (byte)(state >> 16);
        }

        target.InsertRange(70000, insert);
        return target.ToArray();
    }
}
