using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2EvilNightServiceMenuTests
{
    private const string EvilZip = @"G:\MAME\MAME Roms\evilngt.zip";
    private const string EvilChd = @"G:\MAME\MAME CHDs\evilngt\810uba02.chd";

    [Fact]
    public void EvilNight_ServiceMenuSystemClockAndSaveStateResume()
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

        using ITrackedDiscSource disc = OpenDisc();
        var machine = new M2Machine(
            M2BoardConfig.CreateEvilNight(),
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
        const ulong saveMs = 29_000;
        const ulong endMs = 31_000;
        ulong[] checkpointTimes = [23_500, 24_500, 25_500, 27_000, 29_000, 31_000];

        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.Input = ServiceMenuInput(baseInput, ms);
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
        Assert.Equal(0x58F2_F239u, checkpoints[23_500]);
        Assert.Equal(0xFB9B_10F3u, checkpoints[24_500]);
        Assert.Equal(0x2D48_2F8Fu, checkpoints[25_500]);
        Assert.Equal(0x8863_93B5u, checkpoints[27_000]);
        Assert.Equal(0x304A_FCFBu, checkpoints[29_000]);
        Assert.Equal(0x48EC_5A39u, checkpoints[31_000]);
        Assert.Equal(finalFrameHash, checkpoints[31_000]);
        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc();
        var restored = new M2Machine(
            M2BoardConfig.CreateEvilNight(),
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
            restored.Input = ServiceMenuInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static M2InputState ServiceMenuInput(M2InputState baseInput, ulong ms)
    {
        bool service = ms is >= 22_000 and < 22_200;
        bool start = ms >= 23_000
            && ms < 24_300
            && ((ms - 23_000) % 200) < 100;
        bool trigger = ms is >= 24_800 and < 24_900;
        return baseInput with
        {
            Service = service,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                Trigger = trigger,
            },
        };
    }

    private static ITrackedDiscSource OpenDisc()
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(EvilChd, chdReadAheadHunks: 2);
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
