using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2LightGunGameplayTests
{
    private const string EvilZip = @"G:\MAME\MAME Roms\evilngt.zip";
    private const string EvilChd = @"G:\MAME\MAME CHDs\evilngt\810uba02.chd";
    private const string HellZip = @"G:\MAME\MAME Roms\hellngt.zip";
    private const string HellChd = @"G:\MAME\MAME CHDs\evilngt\810eaa02.chd";

    [Fact]
    public void EvilNight_CoinStartReachesChapterOneAndSaveStateResumesIdentically()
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

        VerifyCoinStartRun(
            EvilChd,
            disc => new M2Machine(
                M2BoardConfig.CreateEvilNight(),
                bootRom,
                eepromImage,
                timekeeperImage,
                disc,
                ymzRom),
            new Dictionary<ulong, uint>
            {
                [24_000] = 0x1F0C_3A87u,
                [25_000] = 0x9553_B453u,
                [26_000] = 0xBF9C_2F5Fu,
                [28_000] = 0xFDC7_41C7u,
                [30_000] = 0x5CF5_8FC1u,
                [32_000] = 0x9C32_D7FDu,
                [34_000] = 0x478A_4E6Fu,
                [36_000] = 0x695F_346Du,
                [40_000] = 0x4746_0BCBu,
                [42_000] = 0x1412_7137u,
                [45_000] = 0x653F_843Fu,
            });
    }

    [Fact]
    public void HellNight_CoinStartReachesChapterOneAndSaveStateResumesIdentically()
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

        VerifyCoinStartRun(
            HellChd,
            disc => new M2Machine(
                M2BoardConfig.CreateHellNight(),
                bootRom,
                eepromImage,
                timekeeperImage,
                disc,
                ymzRom),
            new Dictionary<ulong, uint>
            {
                [24_000] = 0xD75F_0BCDu,
                [25_000] = 0xF2CC_4D80u,
                [26_000] = 0xA3B5_C23Eu,
                [28_000] = 0xF8B0_C38Eu,
                [30_000] = 0xD243_C3A3u,
                [32_000] = 0x61E2_7CBFu,
                [34_000] = 0x1425_F839u,
                [36_000] = 0x1C2D_4907u,
                [40_000] = 0x67A6_7573u,
                [42_000] = 0x8C24_2D43u,
                [45_000] = 0xF3B1_191Eu,
            });
    }

    private static void VerifyCoinStartRun(
        string discPath,
        Func<ITrackedDiscSource, M2Machine> createMachine,
        Dictionary<ulong, uint> expected)
    {
        const ulong saveMs = 40_000;
        const ulong endMs = 45_000;
        using ITrackedDiscSource disc = OpenDisc(discPath);
        M2Machine machine = createMachine(disc);
        M2InputState baseInput = machine.Input;
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;

        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.Input = CoinStartInput(baseInput, ms);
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
        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc(discPath);
        M2Machine restored = createMachine(restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < endMs; ms++)
        {
            restored.Input = CoinStartInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static M2InputState CoinStartInput(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
        };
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
