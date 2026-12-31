using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2AttractCheckpointTests
{
    private const string EvilZip = @"G:\MAME\MAME Roms\evilngt.zip";
    private const string EvilChd = @"G:\MAME\MAME CHDs\evilngt\810uba02.chd";
    private const string HellZip = @"G:\MAME\MAME Roms\hellngt.zip";
    private const string HellChd = @"G:\MAME\MAME CHDs\evilngt\810eaa02.chd";
    private const string HeatZip = @"G:\MAME\MAME Roms\heatof11.zip";
    private const string HeatChd = @"G:\MAME\MAME CHDs\heatof11\703eaa02.chd";
    private const string WorldSoccerCue = @"J:\3DO_M2\World Soccer Championship JAA.cue";
    private const string WorldSoccerBin = @"J:\3DO_M2\World Soccer Championship JAA.bin";

    [Fact]
    public void EvilNight_AttractCheckpointsAndSaveStateResumeMatch()
    {
        if (!File.Exists(EvilZip) || !File.Exists(EvilChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(EvilZip, "636a01.8q");
        byte[]? eepromImage = TryReadZipEntry(EvilZip, "93c46.7k");
        byte[]? timekeeperImage = TryReadZipEntry(EvilZip, "m48t58y.9n");
        byte[]? ymzRom = TryReadZipEntry(EvilZip, "810a03.16h");
        if (bootRom is null || eepromImage is null || timekeeperImage is null || ymzRom is null)
        {
            return;
        }

        VerifyAttractRun(
            EvilChd,
            disc => new M2Machine(
                M2BoardConfig.CreateEvilNight(),
                bootRom,
                eepromImage,
                timekeeperImage,
                disc,
                ymzRom),
            saveMs: 25_000,
            endMs: 30_000,
            new Dictionary<ulong, uint>
            {
                [5_000] = 0x226F_8483u,
                [10_000] = 0xDBCD_365Fu,
                [15_000] = 0x1A4F_2FD3u,
                [20_000] = 0xBA1A_6061u,
                [25_000] = 0x0940_2BF3u,
                [30_000] = 0x5A3A_2BF3u,
            });
    }

    [Fact]
    public void HeatOfEleven_AttractCheckpointsAndSaveStateResumeMatch()
    {
        if (!File.Exists(HeatZip) || !File.Exists(HeatChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(HeatZip, "636a01.8q");
        byte[]? eepromImage = TryReadZipEntry(HeatZip, "93c46.7k");
        byte[]? timekeeperImage = TryReadZipEntry(HeatZip, "dallas.5e");
        if (bootRom is null || eepromImage is null || timekeeperImage is null)
        {
            return;
        }

        VerifyAttractRun(
            HeatChd,
            disc => new M2Machine(
                M2BoardConfig.CreateHeatOfEleven(),
                bootRom,
                eepromImage,
                timekeeperImage,
                disc),
            saveMs: 25_000,
            endMs: 30_000,
            new Dictionary<ulong, uint>
            {
                [5_000] = 0x48FA_221Du,
                [10_000] = 0xCC38_BC00u,
                [15_000] = 0x1BAE_E99Eu,
                [20_000] = 0x54A4_5D93u,
                [25_000] = 0x72A2_7C98u,
                [30_000] = 0xAB85_EE46u,
            });
    }

    [Fact]
    public void HellNight_AttractCheckpointsAndSaveStateResumeMatch()
    {
        if (!File.Exists(EvilZip) || !File.Exists(HellZip) || !File.Exists(HellChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(EvilZip, "636a01.8q");
        byte[]? ymzRom = TryReadZipEntry(EvilZip, "810a03.16h");
        byte[]? eepromImage = TryReadZipEntry(HellZip, "93c46.7k");
        byte[]? timekeeperImage = TryReadZipEntry(HellZip, "m48t58y.9n");
        if (bootRom is null || ymzRom is null || eepromImage is null || timekeeperImage is null)
        {
            return;
        }

        VerifyAttractRun(
            HellChd,
            disc => new M2Machine(
                M2BoardConfig.CreateHellNight(),
                bootRom,
                eepromImage,
                timekeeperImage,
                disc,
                ymzRom),
            saveMs: 20_000,
            endMs: 25_000,
            new Dictionary<ulong, uint>
            {
                [5_000] = 0x43EB_B096u,
                [10_000] = 0xA396_7176u,
                [15_000] = 0x8CB9_1AE9u,
                [20_000] = 0x537E_C8DBu,
                [25_000] = 0x3972_0BCDu,
            });
    }

    [Fact]
    public void WorldSoccer_AttractCheckpointAndSaveStateResumeMatch()
    {
        if (!File.Exists(HeatZip)
            || !File.Exists(WorldSoccerCue)
            || !File.Exists(WorldSoccerBin))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(HeatZip, "636a01.8q");
        byte[]? eepromImage = TryReadZipEntry(HeatZip, "93c46.7k");
        byte[]? timekeeperImage = TryReadZipEntry(HeatZip, "dallas.5e");
        if (bootRom is null || eepromImage is null || timekeeperImage is null)
        {
            return;
        }

        VerifyAttractRun(
            WorldSoccerCue,
            disc => new M2Machine(
                M2BoardConfig.CreateHeatOfEleven(),
                bootRom,
                eepromImage,
                timekeeperImage,
                disc),
            saveMs: 10_000,
            endMs: 12_000,
            new Dictionary<ulong, uint>
            {
                [5_000] = 0xB043_97E5u,
                [10_000] = 0xE6B8_9DC5u,
                [12_000] = 0xE6B8_9DC5u,
            });
    }

    private static void VerifyAttractRun(
        string discPath,
        Func<ITrackedDiscSource, M2Machine> createMachine,
        ulong saveMs,
        ulong endMs,
        Dictionary<ulong, uint> expected)
    {
        using ITrackedDiscSource disc = OpenDisc(discPath);
        M2Machine machine = createMachine(disc);
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;

        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.RunMilliseconds(1);
            ulong now = ms + 1;
            if (now == saveMs)
            {
                savedState = SaveStateBytes(machine);
                savedFrameHash = ComputeFrameHash(machine);
                machine.AudioSink = audioAfterSave;
            }

            if (expected.ContainsKey(now))
            {
                checkpoints[now] = ComputeFrameHash(machine);
            }
        }

        Assert.NotNull(savedState);
        uint finalFrameHash = ComputeFrameHash(machine);
        foreach (KeyValuePair<ulong, uint> pair in expected)
        {
            Assert.Equal(pair.Value, checkpoints[pair.Key]);
        }

        Assert.Equal(expected[endMs], finalFrameHash);

        using ITrackedDiscSource restoredDisc = OpenDisc(discPath);
        M2Machine restored = createMachine(restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < endMs; ms++)
        {
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static ITrackedDiscSource OpenDisc(string path)
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(path, chdReadAheadHunks: 2);
    }

    private static byte[] SaveStateBytes(M2Machine machine)
    {
        var writer = new StateWriter(18 * 1024 * 1024);
        machine.SaveState(writer);
        return writer.WrittenSpan.ToArray();
    }

    private static uint ComputeFrameHash(M2Machine machine)
    {
        M2RawFrame frame = machine.Vdu.RenderFrame(0);
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        uint hash = 2_166_136_261u;
        for (int y = 0; y < crop.Height; y++)
        {
            int row = (crop.Y + y) * frame.Width + crop.X;
            for (int x = 0; x < crop.Width; x++)
            {
                hash = unchecked((hash ^ pixels[row + x]) * 16_777_619u);
            }
        }

        return hash;
    }

    private static byte[]? TryReadZipEntry(string zipPath, string entryName)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? entry = archive.GetEntry(entryName);
        if (entry is null)
        {
            return null;
        }

        using Stream stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private sealed class HashingAudioSink : IM2AudioSink
    {
        private ulong _hash = 14_695_981_039_346_656_037ul;

        public long SampleCount { get; private set; }

        public ulong Hash => _hash;

        public void Submit(ReadOnlySpan<short> samples)
        {
            foreach (short sample in samples)
            {
                _hash = (_hash ^ (ushort)sample) * 1_099_511_628_211ul;
                SampleCount++;
            }
        }
    }
}
