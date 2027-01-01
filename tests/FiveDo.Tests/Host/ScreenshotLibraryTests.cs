using System;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class ScreenshotLibraryTests
{
    [Fact]
    public void Parse_ReadsGameStampFrameAndNativeSuffix()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "Gex (USA)-20261101-120000-f001234.png");
            File.WriteAllBytes(path, [1, 2, 3]);

            ScreenshotEntry entry = ScreenshotLibrary.Parse(path);

            Assert.Equal("Gex (USA)", entry.GameName);
            Assert.Equal(1234, entry.FrameNumber);
            Assert.False(entry.Native);
            Assert.Equal(new DateTime(2026, 11, 1, 12, 0, 0), entry.CapturedAt.DateTime);

            var native = Path.Combine(directory, "Gex (USA)-20261101-120000-f001234-native.png");
            File.WriteAllBytes(native, [1]);
            ScreenshotEntry nativeEntry = ScreenshotLibrary.Parse(native);
            Assert.True(nativeEntry.Native);
            Assert.Equal("Gex (USA)", nativeEntry.GameName);
            Assert.Equal(1234, nativeEntry.FrameNumber);

            var modern = Path.Combine(
                directory,
                "Gex (USA)-20261215-123456789-achievement-42-f001234-2-native.png");
            File.WriteAllBytes(modern, [1]);
            ScreenshotEntry modernEntry = ScreenshotLibrary.Parse(modern);
            Assert.True(modernEntry.Native);
            Assert.Equal("Gex (USA)", modernEntry.GameName);
            Assert.Equal(1234, modernEntry.FrameNumber);
            Assert.Equal(new DateTime(2026, 12, 15, 12, 34, 56, 789), modernEntry.CapturedAt.DateTime);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void List_SortsNewestFirstAndKeepsUnparsedNames()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string old = Path.Combine(directory, "Road Rash (USA)-20261031-090000-f000010.png");
            string recent = Path.Combine(directory, "Gex (USA)-20261101-120000-f001234.png");
            string manual = Path.Combine(directory, "Manual Screenshot.png");
            File.WriteAllBytes(old, [1]);
            File.WriteAllBytes(recent, [1]);
            File.WriteAllBytes(manual, [1]);
            File.SetLastWriteTimeUtc(old, new DateTime(2026, 10, 31, 9, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(recent, new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(manual, new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));

            var entries = ScreenshotLibrary.List(directory);

            Assert.Equal(3, entries.Count);
            Assert.Equal("Gex (USA)", entries[0].GameName);
            Assert.Equal("Road Rash (USA)", entries[1].GameName);
            Assert.Equal("Manual Screenshot", entries[2].GameName);
            Assert.Equal(-1, entries[2].FrameNumber);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void List_IncludesJpegAndWebpCaptures()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "Gex (USA)-20261101-120000-f000010.jpg"), [1]);
            File.WriteAllBytes(Path.Combine(directory, "Gex (USA)-20261101-120000-f000010.jpeg"), [1]);
            File.WriteAllBytes(Path.Combine(directory, "Road Rash (USA)-20261031-090000-f000020.webp"), [1]);
            File.WriteAllBytes(Path.Combine(directory, "notes.txt"), [1]);

            var entries = ScreenshotLibrary.List(directory);

            Assert.Equal(3, entries.Count);
            Assert.Contains(entries, entry => entry.FileName.EndsWith(".jpg", StringComparison.Ordinal));
            Assert.Contains(entries, entry => entry.FileName.EndsWith(".jpeg", StringComparison.Ordinal));
            Assert.Contains(entries, entry => entry.FileName.EndsWith(".webp", StringComparison.Ordinal));
            Assert.DoesNotContain(entries, entry => entry.FileName.EndsWith(".txt", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void List_FiltersByGameAndCaptureTime()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string gex = Path.Combine(directory, "Gex (USA)-20261101-120000-f000010.png");
            string roadRash = Path.Combine(directory, "Road Rash (USA)-20261031-090000-f000020.png");
            string gexNative = Path.Combine(directory, "Gex (USA)-20261101-120000-f000010-native.png");
            File.WriteAllBytes(gex, [1]);
            File.WriteAllBytes(roadRash, [1]);
            File.WriteAllBytes(gexNative, [1]);

            var gexOnly = ScreenshotLibrary.List(directory, "gex");
            Assert.Equal(2, gexOnly.Count);
            Assert.All(gexOnly, entry => Assert.Equal("Gex (USA)", entry.GameName));

            var from = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
            var recent = ScreenshotLibrary.List(directory, null, from);
            Assert.Equal(2, recent.Count);
            Assert.All(recent, entry => Assert.Equal("Gex (USA)", entry.GameName));

            var to = new DateTimeOffset(2026, 10, 31, 23, 59, 59, TimeSpan.Zero);
            var older = ScreenshotLibrary.List(directory, null, null, to);
            Assert.Single(older);
            Assert.Equal("Road Rash (USA)", older[0].GameName);

            Assert.Equal(
                ["Gex (USA)", "Road Rash (USA)"],
                ScreenshotLibrary.ListGames(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Export_CopiesToADestinationDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "Gex (USA)-20261101-120000-f000010.png");
            File.WriteAllBytes(path, [1, 2, 3]);
            string destination = Path.Combine(directory, "exported", "capture.png");

            string result = ScreenshotLibrary.Export(path, destination);

            Assert.Equal(Path.GetFullPath(destination), result);
            Assert.Equal([1, 2, 3], File.ReadAllBytes(destination));
            Assert.Throws<FileNotFoundException>(
                () => ScreenshotLibrary.Export(Path.Combine(directory, "missing.png"), destination));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Delete_RemovesNativeCompanionAndMetadataSidecars()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string primary = Path.Combine(directory, "Gex-20261101-120000-f000001.png");
            string native = Path.Combine(directory, "Gex-20261101-120000-f000001-native.png");
            string sidecar = ScreenshotMetadata.GetSidecarPath(primary);
            File.WriteAllBytes(primary, [1]);
            File.WriteAllBytes(native, [2]);
            File.WriteAllText(sidecar, "{}");

            Assert.True(ScreenshotLibrary.Delete(primary));
            Assert.False(File.Exists(primary));
            Assert.False(File.Exists(native));
            Assert.False(File.Exists(sidecar));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Delete_RemovesTheFileAndListHandlesMissingDirectories()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-shots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "Gex (USA)-20261101-120000-f000001.png");
            File.WriteAllBytes(path, [1, 2]);

            Assert.True(ScreenshotLibrary.Delete(path));
            Assert.False(ScreenshotLibrary.Delete(path));
            Assert.False(File.Exists(path));
            Assert.Empty(ScreenshotLibrary.List(Path.Combine(directory, "missing")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
