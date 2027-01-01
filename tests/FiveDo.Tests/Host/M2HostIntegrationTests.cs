using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.M2;
using FiveDo.M2;

namespace FiveDo.Tests.Host;

public sealed class M2HostIntegrationTests
{
    [Theory]
    [InlineData("polystar", "polystar")]
    [InlineData("polystar.zip", "polystar")]
    [InlineData(@"G:\MAME\MAME Roms\polystar.zip", "polystar")]
    [InlineData("totlvice", "totlvice")]
    [InlineData("hellngt", "hellngt")]
    [InlineData("hell night", "hellngt")]
    [InlineData("3do_m2", "3do_m2")]
    [InlineData("fz-35s", "3do_m2")]
    public void BoardCatalog_ResolvesKnownSetsAndAliases(string input, string expectedSet)
    {
        Assert.True(M2BoardCatalog.TryResolve(input, out M2BoardDescriptor descriptor));
        Assert.Equal(expectedSet, descriptor.SetName);
    }

    [Fact]
    public void BoardCatalog_UnknownNameDoesNotResolve()
    {
        Assert.False(M2BoardCatalog.TryResolve("not-a-real-set", out _));
    }

    [Fact]
    public void MediaLoader_LoadsRomZipEntriesAndInfersBoard()
    {
        string directory = CreateTempDirectory();
        try
        {
            string zip = Path.Combine(directory, "polystar.zip");
            WriteZip(zip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["623b01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
            });

            using M2LoadedMedia media = M2MediaLoader.Load(zip, discPath: null);

            Assert.Equal("polystar", media.Board.SetName);
            Assert.Equal(M2RasterPreset.Ntsc, media.Board.CreateBoardConfig().Raster);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, media.BootRom.ToArray());
            Assert.Equal(128, media.EepromImage.Length);
            Assert.True(media.TimekeeperImage.IsEmpty);
            Assert.True(media.Ymz280bRom.IsEmpty);
            Assert.Null(media.Disc);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MediaLoader_UsesParentSetEntriesForClones()
    {
        string directory = CreateTempDirectory();
        try
        {
            string parentZip = Path.Combine(directory, "evilngt.zip");
            WriteZip(parentZip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["636a01.8q"] = [9, 8, 7],
                ["93c46.7k"] = new byte[128],
                ["m48t58y.9n"] = new byte[8192],
                ["810a03.16h"] = [5, 6],
            });
            string cloneZip = Path.Combine(directory, "hellngt.zip");
            WriteZip(cloneZip, new Dictionary<string, byte[]>(StringComparer.Ordinal));

            using M2LoadedMedia media = M2MediaLoader.Load(cloneZip, discPath: null);

            Assert.Equal("hellngt", media.Board.SetName);
            Assert.Equal("evilngt", media.Board.ParentSetName);
            Assert.Equal(new byte[] { 9, 8, 7 }, media.BootRom.ToArray());
            Assert.Equal(8192, media.TimekeeperImage.Length);
            Assert.Equal(new byte[] { 5, 6 }, media.Ymz280bRom.ToArray());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MediaLoader_RejectsMissingBootRomAndUnknownBoards()
    {
        string directory = CreateTempDirectory();
        try
        {
            string zip = Path.Combine(directory, "polystar.zip");
            WriteZip(zip, new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["93c46.7k"] = new byte[128] });
            Assert.Throws<InvalidDataException>(() => M2MediaLoader.Load(zip, discPath: null));

            Assert.Throws<ArgumentException>(() => M2MediaLoader.Load(zip, discPath: null, boardName: "unknown-set"));
            Assert.Throws<FileNotFoundException>(() => M2MediaLoader.Load(Path.Combine(directory, "missing.zip")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CoreAudioSink_PacksInterleavedStereoPairs()
    {
        var sink = new RecordingAudioSink();
        var bridge = new M2CoreAudioSink(sink);

        bridge.Submit([0x1234, -2, 0x0100, 0x0200, 0x7FFF]);

        Assert.Equal(2, sink.Samples.Count);
        Assert.Equal(0x1234, AudioSample.FromPacked(sink.Samples[0]).Left);
        Assert.Equal(-2, AudioSample.FromPacked(sink.Samples[0]).Right);
        Assert.Equal(0x0100, AudioSample.FromPacked(sink.Samples[1]).Left);
        Assert.Equal(0x0200, AudioSample.FromPacked(sink.Samples[1]).Right);
    }

    [Fact]
    public void BoardDescriptor_CreatesBoardConfigForEachSet()
    {
        var descriptorNames = new HashSet<string>(StringComparer.Ordinal);
        var configNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (M2BoardDescriptor descriptor in M2BoardCatalog.Boards)
        {
            M2BoardConfig config = descriptor.CreateBoardConfig();
            Assert.True(descriptorNames.Add(descriptor.SetName), $"Duplicate board descriptor {descriptor.SetName}.");
            Assert.False(string.IsNullOrWhiteSpace(config.SetName));
            configNames.Add(config.SetName);
        }

        Assert.Contains("polystar", configNames);
        Assert.Contains("totlvice", configNames);
        Assert.Contains("btltryst", configNames);
        Assert.Contains("heatof11", configNames);
        Assert.Contains("evilngt", configNames);
        Assert.Contains("hellngt", configNames);
        Assert.Contains("3do_m2", configNames);
    }

    [Fact]
    public void StateFile_RoundTripsMachineStateAndRejectsMismatchedSet()
    {
        string directory = CreateTempDirectory();
        try
        {
            string polystarZip = Path.Combine(directory, "polystar.zip");
            WriteZip(polystarZip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["623b01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
            });
            string statePath = Path.Combine(directory, "slot-00.m2state");
            using M2LoadedMedia media = M2MediaLoader.Load(polystarZip, discPath: null);
            using (var session = new M2Session(media))
            {
                session.Machine.BusCpu1.WriteUInt32(0x4000_0000, 0xDEAD_BEEF);
                M2StateFile.Save(statePath, session.Machine);
            }

            using M2LoadedMedia reloadMedia = M2MediaLoader.Load(polystarZip, discPath: null);
            using (var restored = new M2Session(reloadMedia))
            {
                M2StateFile.Load(statePath, restored.Machine);
                Assert.Equal(0xDEAD_BEEF, restored.Machine.BusCpu1.ReadUInt32(0x4000_0000));
            }

            string totalViceZip = Path.Combine(directory, "totlvice.zip");
            WriteZip(totalViceZip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["623b01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
                ["639jaa02.bin"] = new byte[16],
            });
            using M2LoadedMedia otherMedia = M2MediaLoader.Load(totalViceZip, discPath: null);
            using var other = new M2Session(otherMedia);
            Assert.Throws<InvalidDataException>(() => M2StateFile.Load(statePath, other.Machine));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void NvramStore_RoundTripsEepromAndTimekeeper()
    {
        string directory = CreateTempDirectory();
        try
        {
            string zip = Path.Combine(directory, "btltryst.zip");
            WriteZip(zip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["636a01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
                ["m48t58"] = new byte[8192],
            });
            string nvramDirectory = Path.Combine(directory, "nvram");
            using M2LoadedMedia media = M2MediaLoader.Load(zip, discPath: null);
            using (var session = new M2Session(media))
            {
                session.Machine.Eeprom.PokeWord(0, 0x1234);
                session.Machine.Timekeeper!.WriteByteAt(0x10, 0xAB);
                M2NvramStore.Save(nvramDirectory, session.Machine);
            }

            M2NvramImages images = M2NvramStore.Load(nvramDirectory);
            Assert.Equal(128, images.EepromImage.Length);
            Assert.Equal(8192, images.TimekeeperImage.Length);
            using M2LoadedMedia reloadMedia = M2MediaLoader.Load(zip, discPath: null);
            using var restored = new M2Session(reloadMedia, images);
            Assert.Equal((ushort)0x1234, restored.Machine.Eeprom.PeekWord(0));
            Assert.Equal((byte)0xAB, restored.Machine.Timekeeper!.ReadByteAt(0x10));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void StoragePaths_UseSaveAndNvramRoots()
    {
        string directory = CreateTempDirectory();
        try
        {
            var settings = new AppSettings
            {
                SaveDirectory = Path.Combine(directory, "states"),
                NvramDirectory = Path.Combine(directory, "data"),
            };
            string stateFile = M2StoragePaths.ResolveStateFile(settings, "polystar");
            Assert.EndsWith(Path.Combine("M2_POLYSTAR", "slot-00.m2state"), stateFile, StringComparison.Ordinal);
            string nvramDirectory = M2StoragePaths.ResolveNvramDirectory(settings, "polystar");
            Assert.EndsWith(Path.Combine("M2", "M2_POLYSTAR"), nvramDirectory, StringComparison.Ordinal);
            string autoSaveFile = M2StoragePaths.ResolveAutoSaveFile(settings, "polystar");
            Assert.EndsWith(Path.Combine("M2_POLYSTAR", "autosave.m2state"), autoSaveFile, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiagnosticsReport_ReportsStorageInputAndMachineCounters()
    {
        string directory = CreateTempDirectory();
        try
        {
            string zip = Path.Combine(directory, "polystar.zip");
            WriteZip(zip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["623b01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
            });
            string saveRoot = Path.Combine(directory, "states");
            string nvramDirectory = M2StoragePaths.ResolveNvramDirectory(Path.Combine(directory, "nvram"), "polystar");
            M2InputConfig profile = M2InputConfig.CreateHomeAnalogStick();
            profile.Name = "Home Test";
            using M2LoadedMedia media = M2MediaLoader.Load(zip, discPath: null);
            using var session = new M2Session(media, nvram: null, inputProfile: profile);
            M2StateFile.Save(M2StoragePaths.ResolveStateFile(saveRoot, "polystar"), session.Machine);
            M2StateFile.Save(M2StoragePaths.ResolveAutoSaveFile(saveRoot, "polystar"), session.Machine);
            M2NvramStore.Save(nvramDirectory, session.Machine);

            M2DiagnosticsReport report = M2Diagnostics.Create(media, saveRoot, nvramDirectory, profile, session.Machine);

            Assert.Equal("polystar", report.SetName);
            Assert.Equal(1, report.ExistingSlots);
            Assert.True(report.AutoSaveExists);
            Assert.True(report.EepromPresent);
            Assert.False(report.TimekeeperPresent);
            Assert.False(report.BatteryPresent);
            Assert.Equal("Home Test", report.InputConfigName);
            Assert.Equal(1, report.PadCount);
            Assert.True(report.AnalogStickEnabled);
            Assert.False(report.MouseEnabled);
            Assert.NotNull(report.Cpu1Pc);
            Assert.NotNull(report.SchedulerTime);
            Assert.NotNull(report.CtrlPortDmaTransfers);

            using JsonDocument json = JsonDocument.Parse(M2Diagnostics.ToJson(report));
            Assert.Equal("polystar", json.RootElement.GetProperty("setName").GetString());
            Assert.True(json.RootElement.GetProperty("autoSaveExists").GetBoolean());
            Assert.Equal("Home Test", json.RootElement.GetProperty("inputConfigName").GetString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SessionRunner_StartsPausesResumesAndStopsWithLocalPolystarMedia()
    {
        const string zipPath = @"G:\MAME\MAME Roms\polystar.zip";
        const string chdPath = @"G:\MAME\MAME CHDs\polystar\623jaa02.chd";
        if (!File.Exists(zipPath) || !File.Exists(chdPath))
        {
            return;
        }

        using M2LoadedMedia media = M2MediaLoader.Load(zipPath, chdPath, "polystar");
        using var session = new M2Session(media);
        var frames = new FrameCounter();
        using var runner = new M2SessionRunner(
            session,
            _ => Interlocked.Increment(ref frames.Value));

        runner.Start();
        var clock = Stopwatch.StartNew();
        while (Interlocked.Read(ref frames.Value) < 1
            && clock.Elapsed < TimeSpan.FromSeconds(10)
            && runner.IsRunning)
        {
            Thread.Sleep(10);
        }

        Assert.True(runner.IsRunning, runner.Fault?.ToString());
        Assert.True(Interlocked.Read(ref frames.Value) >= 1);
        Assert.Null(runner.Fault);

        runner.Pause();
        Assert.True(runner.IsPaused);
        long pausedFields = runner.Fields;
        Thread.Sleep(50);
        Assert.Equal(pausedFields, runner.Fields);

        runner.Resume();
        clock.Restart();
        while (runner.Fields <= pausedFields && clock.Elapsed < TimeSpan.FromSeconds(5) && runner.IsRunning)
        {
            Thread.Sleep(10);
        }

        Assert.True(runner.Fields > pausedFields);
        Assert.True(runner.StopAndWait());
        Assert.False(runner.IsRunning);
    }

    private sealed class FrameCounter
    {
        public long Value;
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-m2-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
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

    private sealed class RecordingAudioSink : IAudioSink
    {
        public List<uint> Samples { get; } = [];

        public void PushSample(uint packedSample) => Samples.Add(packedSample);
    }
}
