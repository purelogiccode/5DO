using System;
using System.Diagnostics;
using System.IO;
using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the platform folder launcher used by the desktop shell.</summary>
public sealed class FolderLauncherTests
{
    [Fact]
    public void CreateStartInfo_UsesExplorerOnWindows()
    {
        ProcessStartInfo info = FolderLauncher.CreateStartInfo(
            @"C:\Users\Test\BIOS",
            isWindows: true,
            isMacOs: false);

        Assert.Equal("explorer.exe", info.FileName);
        Assert.False(info.UseShellExecute);
        Assert.Equal([@"C:\Users\Test\BIOS"], info.ArgumentList);
    }

    [Fact]
    public void CreateStartInfo_UsesOpenOnMacOs()
    {
        ProcessStartInfo info = FolderLauncher.CreateStartInfo(
            "/Users/test/BIOS",
            isWindows: false,
            isMacOs: true);

        Assert.Equal("open", info.FileName);
        Assert.Equal(["/Users/test/BIOS"], info.ArgumentList);
    }

    [Fact]
    public void CreateStartInfo_UsesXdgOpenOnLinux()
    {
        ProcessStartInfo info = FolderLauncher.CreateStartInfo(
            "/home/test/BIOS",
            isWindows: false,
            isMacOs: false);

        Assert.Equal("xdg-open", info.FileName);
        Assert.Equal(["/home/test/BIOS"], info.ArgumentList);
    }

    [Fact]
    public void TryOpen_RejectsAnEmptyFolder()
    {
        Assert.False(FolderLauncher.TryOpen(null, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void TryOpen_RejectsAFilePathWithoutThrowing()
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "fivedo-folder-launcher-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "not a folder");
        try
        {
            Assert.False(FolderLauncher.TryOpen(path, out var error));
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
