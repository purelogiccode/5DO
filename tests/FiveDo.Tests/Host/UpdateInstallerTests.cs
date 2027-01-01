using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace FiveDo.Tests.Host;

public sealed class UpdateInstallerTests
{
    [Fact]
    public void Prepare_StagesAWindowsZipAndWritesTheRollbackHelper()
    {
        using var root = new TempDirectory();
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "app")).FullName;
        File.WriteAllText(Path.Combine(target, "FiveDo.exe"), "old");
        File.WriteAllText(Path.Combine(target, "FiveDo.Cli.exe"), "old");
        File.WriteAllText(Path.Combine(target, "old.txt"), "old");
        File.WriteAllText(Path.Combine(target, "settings.json"), "user settings");
        Directory.CreateDirectory(Path.Combine(target, "saves"));
        File.WriteAllText(Path.Combine(target, "saves", "slot.sav"), "user save");
        var packagePath = Path.Combine(root.Path, "5do-1.2.0-win-x64.zip");
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "FiveDo.exe", "new");
            WriteEntry(archive, "FiveDo.Cli.exe", "new");
            WriteEntry(archive, "README.md", "docs");
        }

        UpdateInstallPlan plan = UpdateInstaller.Prepare(
            CreatePackage(packagePath),
            target,
            UpdateInstallKind.WindowsZip);

        Assert.Equal(UpdateInstallKind.WindowsZip, plan.Kind);
        Assert.True(plan.CanInstall);
        Assert.Equal(target, plan.TargetPath);
        Assert.True(Directory.Exists(plan.StagingPath));
        Assert.Equal("new", File.ReadAllText(Path.Combine(plan.StagingPath, "FiveDo.exe")));
        Assert.True(File.Exists(plan.HelperPath));
        var helper = File.ReadAllText(plan.HelperPath);
        Assert.Contains("Copy-Item", helper, StringComparison.Ordinal);
        Assert.Contains("rolling back", helper, StringComparison.Ordinal);
        Assert.Contains("Start-Process", helper, StringComparison.Ordinal);

        Assert.True(Directory.Exists(plan.BackupPath));
        Assert.Equal("old", File.ReadAllText(Path.Combine(plan.BackupPath, "FiveDo.exe")));
        Assert.False(File.Exists(Path.Combine(plan.BackupPath, "old.txt")));
        Assert.False(File.Exists(Path.Combine(plan.BackupPath, "settings.json")));
        Assert.False(Directory.Exists(Path.Combine(plan.BackupPath, "saves")));
    }

    [Fact]
    public void Prepare_StagesALinuxTarballAndKeepsUserFilesOutOfTheBackup()
    {
        using var root = new TempDirectory();
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "app")).FullName;
        File.WriteAllText(Path.Combine(target, "FiveDo"), "old");
        File.WriteAllText(Path.Combine(target, "FiveDo.Cli"), "old");
        File.WriteAllText(Path.Combine(target, "old.txt"), "old");
        File.WriteAllText(Path.Combine(target, "settings.json"), "user settings");
        Directory.CreateDirectory(Path.Combine(target, "saves"));
        File.WriteAllText(Path.Combine(target, "saves", "slot.sav"), "user save");
        var packagePath = Path.Combine(root.Path, "5do-1.2.0-linux-x64.tar.gz");
        CreateTarGz(packagePath, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FiveDo"] = "new",
            ["FiveDo.Cli"] = "new",
            ["README.md"] = "docs",
        });

        UpdateInstallPlan plan = UpdateInstaller.Prepare(
            CreatePackage(packagePath),
            target,
            UpdateInstallKind.LinuxTarGz);

        Assert.Equal(UpdateInstallKind.LinuxTarGz, plan.Kind);
        Assert.True(plan.CanInstall);
        Assert.Equal(target, plan.TargetPath);
        Assert.True(Directory.Exists(plan.StagingPath));
        Assert.Equal("new", File.ReadAllText(Path.Combine(plan.StagingPath, "FiveDo")));
        Assert.True(File.Exists(plan.HelperPath));
        var helper = File.ReadAllText(plan.HelperPath);
        Assert.StartsWith("#!/usr/bin/env bash", helper, StringComparison.Ordinal);
        Assert.Contains("restore_backup", helper, StringComparison.Ordinal);
        Assert.Contains("rolling back", helper, StringComparison.Ordinal);

        Assert.True(Directory.Exists(plan.BackupPath));
        Assert.Equal("old", File.ReadAllText(Path.Combine(plan.BackupPath, "FiveDo")));
        Assert.False(File.Exists(Path.Combine(plan.BackupPath, "old.txt")));
        Assert.False(File.Exists(Path.Combine(plan.BackupPath, "settings.json")));
        Assert.False(Directory.Exists(Path.Combine(plan.BackupPath, "saves")));
    }

    [Fact]
    public void Prepare_FallsBackToManualWhenTheTargetIsNotAPortableBuild()
    {
        using var root = new TempDirectory();
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "app")).FullName;
        File.WriteAllText(Path.Combine(target, "unrelated.txt"), "not 5DO");
        var packagePath = Path.Combine(root.Path, "5do-1.2.0-win-x64.zip");
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "FiveDo.exe", "new");
            WriteEntry(archive, "FiveDo.Cli.exe", "new");
        }

        UpdateInstallPlan plan = UpdateInstaller.Prepare(
            CreatePackage(packagePath),
            target,
            UpdateInstallKind.WindowsZip);

        Assert.Equal(UpdateInstallKind.Manual, plan.Kind);
        Assert.False(plan.CanInstall);
        Assert.Contains("portable", plan.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(UpdateInstaller.Launch(plan));
    }

    [Fact]
    public void Prepare_MacOsWithoutAnAppBundleFallsBackToManualInsteadOfThrowing()
    {
        using var root = new TempDirectory();
        string packagePath = Path.Combine(root.Path, "5do-1.2.0-osx-arm64.dmg");
        File.WriteAllBytes(packagePath, [1, 2, 3]);
        UpdatePackage package = CreatePackage(packagePath);

        UpdateInstallPlan plan = UpdateInstaller.Prepare(
            package,
            targetPath: "   ",
            UpdateInstallKind.MacOsDmg);

        Assert.Equal(UpdateInstallKind.Manual, plan.Kind);
        Assert.False(plan.CanInstall);
    }

    [Fact]
    public void Prepare_FallsBackToManualForWindowsSetupInstalls()
    {
        using var root = new TempDirectory();
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "app")).FullName;
        File.WriteAllText(Path.Combine(target, "FiveDo.exe"), "old");
        File.WriteAllText(Path.Combine(target, "FiveDo.Cli.exe"), "old");
        File.WriteAllText(Path.Combine(target, ".5do-install"), "installed");
        var packagePath = Path.Combine(root.Path, "5do-1.2.0-win-x64.zip");
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "FiveDo.exe", "new");
            WriteEntry(archive, "FiveDo.Cli.exe", "new");
        }

        UpdateInstallPlan plan = UpdateInstaller.Prepare(
            CreatePackage(packagePath),
            target,
            UpdateInstallKind.WindowsZip);

        Assert.Equal(UpdateInstallKind.Manual, plan.Kind);
        Assert.False(plan.CanInstall);
        Assert.Contains("setup installer", plan.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(UpdateInstaller.Launch(plan));
    }

    [Fact]
    public void Prepare_RejectsAPackageThatNoLongerMatchesItsHash()
    {
        using var root = new TempDirectory();
        var packagePath = Path.Combine(root.Path, "5do-1.2.0-win-x64.zip");
        File.WriteAllText(packagePath, "tampered");
        var package = new UpdatePackage(
            "1.2.0",
            "5do-1.2.0-win-x64.zip",
            packagePath,
            new string('0', 64),
            "https://example.test/releases/tag/v1.2.0");

        Assert.Throws<InvalidDataException>(() => UpdateInstaller.Prepare(package, root.Path));
    }

    [Fact]
    public void WindowsHelper_RollsBackWhenTheNewVersionExitsWithAnError()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var where = Path.Combine(Environment.SystemDirectory, "where.exe");
        if (!File.Exists(where))
        {
            return;
        }

        using var root = new TempDirectory();
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "app")).FullName;
        File.Copy(where, Path.Combine(target, "FiveDo.exe"));
        File.Copy(where, Path.Combine(target, "FiveDo.Cli.exe"));
        File.WriteAllText(Path.Combine(target, "old.txt"), "old");
        File.WriteAllText(Path.Combine(target, "settings.json"), "user settings");
        Directory.CreateDirectory(Path.Combine(target, "saves"));
        File.WriteAllText(Path.Combine(target, "saves", "slot.sav"), "user save");
        var packagePath = Path.Combine(root.Path, "5do-1.2.0-win-x64.zip");
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "FiveDo.exe", File.ReadAllBytes(where));
            WriteEntry(archive, "FiveDo.Cli.exe", File.ReadAllBytes(where));
            WriteEntry(archive, "new.txt", "new");
        }

        UpdateInstallPlan plan = UpdateInstaller.Prepare(CreatePackage(packagePath), target);

        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(plan.HelperPath);
        startInfo.ArgumentList.Add(int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add(plan.TargetPath);
        startInfo.ArgumentList.Add(plan.StagingPath);
        startInfo.ArgumentList.Add(plan.BackupPath);
        startInfo.ArgumentList.Add(plan.RestartPath);
        startInfo.ArgumentList.Add(plan.LogPath);
        using (Process? helper = Process.Start(startInfo))
        {
            Assert.NotNull(helper);
            Assert.True(helper.WaitForExit(30_000));
            Assert.Equal(1, helper.ExitCode);
        }

        Assert.True(File.Exists(Path.Combine(target, "old.txt")));
        Assert.False(File.Exists(Path.Combine(target, "new.txt")));
        Assert.Equal("user settings", File.ReadAllText(Path.Combine(target, "settings.json")));
        Assert.Equal("user save", File.ReadAllText(Path.Combine(target, "saves", "slot.sav")));
        Assert.Equal(File.ReadAllBytes(where), File.ReadAllBytes(Path.Combine(target, "FiveDo.exe")));
        Assert.True(Directory.Exists(plan.BackupPath));
    }

    private static UpdatePackage CreatePackage(string packagePath)
    {
        var hash = Convert.ToHexString(
            SHA256.HashData(File.ReadAllBytes(packagePath))).ToLowerInvariant();
        return new UpdatePackage(
            "1.2.0",
            "5do-1.2.0-win-x64.zip",
            packagePath,
            hash,
            "https://example.test/releases/tag/v1.2.0");
    }

    private static void WriteEntry(ZipArchive archive, string name, string contents)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using Stream stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(contents);
    }

    private static void CreateTarGz(string path, IReadOnlyDictionary<string, string> entries)
    {
        using var file = File.Create(path);
        using var gzip = new GZipStream(file, CompressionMode.Compress);
        using var writer = new TarWriter(gzip, TarEntryFormat.Pax);
        foreach (var (name, contents) in entries)
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, name)
            {
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(contents)),
            };
            writer.WriteEntry(entry);
        }
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] contents)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using Stream stream = entry.Open();
        stream.Write(contents);
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-update-installer-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort test cleanup.
            }
        }
    }
}
