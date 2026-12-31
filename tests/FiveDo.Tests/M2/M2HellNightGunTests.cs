using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HellNightGunTests
{
    private const string EvilZip = @"G:\MAME\MAME Roms\evilngt.zip";
    private const string HellZip = @"G:\MAME\MAME Roms\hellngt.zip";
    private const string HellChd = @"G:\MAME\MAME CHDs\evilngt\810eaa02.chd";

    [Fact]
    public void HellNight_GunTriggerInputReachesReloadAndSkeletonGameplaySaveStateResumes()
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

        using ITrackedDiscSource disc = OpenDisc();
        var machine = new M2Machine(
            M2BoardConfig.CreateHellNight(),
            bootRom,
            eepromImage,
            timekeeperImage,
            disc,
            ymzRom);
        M2InputState baseInput = machine.Input;
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 55_000;
        const ulong endMs = 65_000;
        ulong[] checkpointTimes =
        [
            44_000, 46_000, 48_000, 50_000, 52_000, 55_000, 58_000, 60_000, 63_000, 65_000,
        ];

        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.Input = GunInput(baseInput, ms);
            machine.RunMilliseconds(1);
            ulong now = ms + 1;
            if (now == saveMs)
            {
                savedState = SaveStateBytes(machine);
                savedFrameHash = ComputeFrameHash(machine);
                machine.AudioSink = audioAfterSave;
            }

            if (Array.IndexOf(checkpointTimes, now) >= 0)
            {
                checkpoints[now] = ComputeFrameHash(machine);
            }
        }

        Assert.NotNull(savedState);
        uint finalFrameHash = ComputeFrameHash(machine);
        Assert.Equal(0xA0C0_8FB5u, checkpoints[44_000]);
        Assert.Equal(0xE156_FC5Du, checkpoints[46_000]);
        Assert.Equal(0x16E6_2EF4u, checkpoints[48_000]);
        Assert.Equal(0x4E6E_EB14u, checkpoints[50_000]);
        Assert.Equal(0xF9ED_835Cu, checkpoints[52_000]);
        Assert.Equal(0xFEF1_B193u, checkpoints[55_000]);
        Assert.Equal(0xBF71_FBEAu, checkpoints[58_000]);
        Assert.Equal(0x2875_BE20u, checkpoints[60_000]);
        Assert.Equal(0x4F95_9D75u, checkpoints[63_000]);
        Assert.Equal(0xC586_889Eu, checkpoints[65_000]);
        Assert.Equal(finalFrameHash, checkpoints[65_000]);
        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc();
        var restored = new M2Machine(
            M2BoardConfig.CreateHellNight(),
            bootRom,
            eepromImage,
            timekeeperImage,
            restoredDisc,
            ymzRom);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < endMs; ms++)
        {
            restored.Input = GunInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static M2InputState GunInput(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        bool trigger = ms >= 44_000 && ((ms - 44_000) % 500) < 100;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                GunX = 256,
                GunY = 192,
                Trigger = trigger,
            },
        };
    }

    private static ITrackedDiscSource OpenDisc()
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(HellChd, chdReadAheadHunks: 2);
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
