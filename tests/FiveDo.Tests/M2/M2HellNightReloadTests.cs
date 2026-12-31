using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HellNightReloadTests
{
    private const string EvilZip = @"G:\MAME\MAME Roms\evilngt.zip";
    private const string HellZip = @"G:\MAME\MAME Roms\hellngt.zip";
    private const string HellChd = @"G:\MAME\MAME CHDs\evilngt\810eaa02.chd";

    [Fact]
    public void HellNight_AimUpReloadExtendsSkeletonGameplayThroughGameOverAndSaveStateResumes()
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
        const ulong saveMs = 90_000;
        const ulong endMs = 104_000;
        ulong[] checkpointTimes = [65_000, 66_000, 67_000, 68_000, 70_000, 72_000, 74_000, 76_000, 78_000, 80_000, 82_000, 84_000, 86_000, 88_000, 90_000, 92_000, 94_000, 96_000, 98_000, 100_000, 102_000, 104_000];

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
        Assert.Equal(0xC586_889Eu, checkpoints[65_000]);
        Assert.Equal(0x1D77_73A1u, checkpoints[66_000]);
        Assert.Equal(0xD930_5314u, checkpoints[67_000]);
        Assert.Equal(0xDD32_8118u, checkpoints[68_000]);
        Assert.Equal(0xB4A5_5954u, checkpoints[70_000]);
        Assert.Equal(0x36A2_B6A0u, checkpoints[72_000]);
        Assert.Equal(0xED38_6BDAu, checkpoints[74_000]);
        Assert.Equal(0xC5B5_7D95u, checkpoints[76_000]);
        Assert.Equal(0x0F55_7D80u, checkpoints[78_000]);
        Assert.Equal(0x2B8D_3076u, checkpoints[80_000]);
        Assert.Equal(0x0102_2965u, checkpoints[82_000]);
        Assert.Equal(0xBF5A_12BCu, checkpoints[84_000]);
        Assert.Equal(0x1F78_D434u, checkpoints[86_000]);
        Assert.Equal(0x4C0F_3C73u, checkpoints[88_000]);
        Assert.Equal(0x4C4B_264Eu, checkpoints[90_000]);
        Assert.Equal(0xA0DB_EED2u, checkpoints[92_000]);
        Assert.Equal(0x151C_C779u, checkpoints[94_000]);
        Assert.Equal(0x0B77_350Bu, checkpoints[96_000]);
        Assert.Equal(0x948B_7AF5u, checkpoints[98_000]);
        Assert.Equal(0xA736_FBC6u, checkpoints[100_000]);
        Assert.Equal(0xA736_FBC6u, checkpoints[102_000]);
        Assert.Equal(0xA736_FBC6u, checkpoints[104_000]);
        Assert.Equal(finalFrameHash, checkpoints[104_000]);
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
        bool aimUp = ms >= 65_300 && ((ms - 65_300) % 1_000) < 100;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                GunX = 256,
                GunY = 192,
                Trigger = trigger,
                AimUp = aimUp,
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
