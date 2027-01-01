using System;
using System.IO;
using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

public class FrontendStartupTests
{
    [Fact]
    public void HasFlag_IsCaseInsensitiveAndExact()
    {
        Assert.True(Program.HasFlag(["--SMOKE-TEST"], "--smoke-test"));
        Assert.True(Program.HasFlag(["--version"], "--version"));
        Assert.True(Program.HasFlag(["--fullscreen"], "--fullscreen"));
        Assert.False(Program.HasFlag(["--smoke-test=1"], "--smoke-test"));
        Assert.False(Program.HasFlag([], "--smoke-test"));
    }

    [Fact]
    public void IsFullscreenRequested_AcceptsEverySupportedSpelling()
    {
        Assert.True(Program.IsFullscreenRequested(["--fullscreen"]));
        Assert.True(Program.IsFullscreenRequested(["-fullscreen"]));
        Assert.True(Program.IsFullscreenRequested(["-f"]));
        Assert.True(Program.IsFullscreenRequested(["--FULLSCREEN"]));
        Assert.False(Program.IsFullscreenRequested([]));
        Assert.False(Program.IsFullscreenRequested(["--fullscreen=1"]));
        Assert.False(Program.IsFullscreenRequested(["--disc", "game.chd"]));
    }

    [Fact]
    public void IsLibraryRequested_AcceptsTheLibraryFlagOnly()
    {
        Assert.True(Program.IsLibraryRequested(["--library"]));
        Assert.True(Program.IsLibraryRequested(["--LIBRARY"]));
        Assert.False(Program.IsLibraryRequested([]));
        Assert.False(Program.IsLibraryRequested(["--library=1"]));
        Assert.False(Program.IsLibraryRequested(["--disc", "game.chd"]));
    }

    [Fact]
    public void IsAutomatedRun_DetectsSmokeAndProbeModes()
    {
        Assert.True(Program.IsAutomatedRun(["--smoke-test"]));
        Assert.True(Program.IsAutomatedRun(["--gl-probe", "out.json"]));
        Assert.True(Program.IsAutomatedRun(["--vk-probe", "out.json"]));
        Assert.True(Program.IsAutomatedRun(["--vk-window-probe", "out.json"]));
        Assert.False(Program.IsAutomatedRun([]));
        Assert.False(Program.IsAutomatedRun(["--disc", "game.chd"]));
    }

    [Fact]
    public void DescribeStartupFailure_ExplainsAStaleSkiaNativeLibrary()
    {
        var exception = new TypeInitializationException(
            "SkiaSharp.SKImageInfo",
            new InvalidOperationException(
                "The version of the native libSkiaSharp library (119.0) is incompatible with this version of SkiaSharp."));

        var message = Program.DescribeStartupFailure(exception);

        Assert.NotNull(message);
        Assert.Contains("libSkiaSharp", message, StringComparison.Ordinal);
        Assert.Contains("clean folder", message, StringComparison.Ordinal);
        Assert.DoesNotContain("X11", message, StringComparison.Ordinal);
    }

    [Fact]
    public void DescribeStartupFailure_ExplainsAMissingX11Display()
    {
        var message = Program.DescribeStartupFailure(new InvalidOperationException("XOpenDisplay failed"));

        Assert.NotNull(message);
        Assert.Contains("X11 display", message, StringComparison.Ordinal);
        Assert.Contains("DISPLAY", message, StringComparison.Ordinal);
    }

    [Fact]
    public void DescribeStartupFailure_LeavesRealCrashesUnclassified()
    {
        Assert.Null(Program.DescribeStartupFailure(new InvalidOperationException("boom")));
    }

    [Fact]
    public void FindOptionValue_ReturnsTheFollowingArgument()
    {
        Assert.Equal("out.txt", Program.FindOptionValue(["--smoke-output", "out.txt"], "--smoke-output"));
        Assert.Equal("a.txt", Program.FindOptionValue(["--other", "x", "--SMOKE-OUTPUT", "a.txt"], "--smoke-output"));
        Assert.Null(Program.FindOptionValue(["--smoke-output"], "--smoke-output"));
        Assert.Null(Program.FindOptionValue(["--other", "x"], "--smoke-output"));
    }

    [Fact]
    public void FindDiscPath_IgnoresTheSmokeOutputValue()
    {
        using var directory = new TempDirectory();
        var marker = Path.Combine(directory.Path, "smoke.txt");
        File.WriteAllText(marker, "ok");

        Assert.Null(Program.FindDiscPath(["--smoke-output", marker]));
        Assert.Null(Program.FindDiscPath(["--smoke-test", "--smoke-output", marker]));
    }

    [Fact]
    public void FindDiscPath_IgnoresAnExistingBiosValue()
    {
        using var directory = new TempDirectory();
        var bios = Path.Combine(directory.Path, "panafz1.bin");
        var disc = Path.Combine(directory.Path, "game.iso");
        File.WriteAllText(bios, "bios");
        File.WriteAllText(disc, "disc");

        Assert.Equal(Path.GetFullPath(disc), Program.FindDiscPath(["--bios", bios, disc]));
        Assert.Equal(Path.GetFullPath(disc), Program.FindDiscPath(["--bios", bios, "--disc", disc]));
    }

    [Fact]
    public void FindBiosPath_ReturnsTheExistingAbsolutePath()
    {
        using var directory = new TempDirectory();
        var bios = Path.Combine(directory.Path, "panafz1.bin");
        File.WriteAllText(bios, "bios");

        Assert.Equal(Path.GetFullPath(bios), Program.FindBiosPath(["--bios", bios]));
        Assert.Null(Program.FindBiosPath(["--bios", Path.Combine(directory.Path, "missing.bin")]));
        Assert.Null(Program.FindBiosPath(["--disc", "game.iso"]));
    }

    [Fact]
    public void FindDiscPath_IgnoresNetplayOptionValues()
    {
        using var directory = new TempDirectory();
        var marker = Path.Combine(directory.Path, "netplay-result.txt");
        var disc = Path.Combine(directory.Path, "game.iso");
        File.WriteAllText(marker, "result");
        File.WriteAllText(disc, "disc");

        Assert.Null(Program.FindDiscPath(["--netplay-join", marker]));
        Assert.Null(Program.FindDiscPath(["--netplay-lobby", marker]));
        Assert.Null(Program.FindDiscPath(["--netplay-code-out", marker]));
        Assert.Null(Program.FindDiscPath(["--netplay-result", marker]));
        Assert.Null(Program.FindDiscPath(["--netplay-port", marker]));
        Assert.Null(Program.FindDiscPath(["--netplay-delay", marker]));
        Assert.Equal(
            Path.GetFullPath(disc),
            Program.FindDiscPath(["--netplay-result", marker, disc]));
    }

    [Fact]
    public void FindDiscPath_IgnoresGlProbeOptionValues()
    {
        using var directory = new TempDirectory();
        var report = Path.Combine(directory.Path, "probe.json");
        File.WriteAllText(report, "{}");

        Assert.Null(Program.FindDiscPath(["--gl-probe", report]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-size", "3840x2160"]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-frames", "120"]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-warmup", "30"]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-filter", "sharp-bilinear"]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-timeout", "5"]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-capture", "frame.png"]));
        Assert.Null(Program.FindDiscPath(["--gl-backend", "angle"]));
        Assert.Null(Program.FindDiscPath(["--gl-probe", report, "--gl-probe-backend", "wgl"]));
    }

    [Fact]
    public void FindDiscPath_ReturnsTheDiscOptionAndPositionalPaths()
    {
        using var directory = new TempDirectory();
        var disc = Path.Combine(directory.Path, "game.iso");
        File.WriteAllText(disc, "disc");
        var expected = Path.GetFullPath(disc);

        Assert.Equal(expected, Program.FindDiscPath(["--disc", disc]));
        Assert.Equal(expected, Program.FindDiscPath(["--bios", "missing.bin", disc]));
        Assert.Equal(expected, Program.FindDiscPath([disc, "--frames", "60"]));
    }

    [Fact]
    public void FindDiscPath_ReturnsNullForMissingOrOptionOnlyArguments()
    {
        Assert.Null(Program.FindDiscPath([]));
        Assert.Null(Program.FindDiscPath(["--version"]));
        Assert.Null(Program.FindDiscPath(
            ["--disc", Path.Combine(Path.GetTempPath(), "missing-fivedo-disc.iso")]));
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fivedo-frontend-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
