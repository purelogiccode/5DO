using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HeatOfElevenServiceMenuTests
{
    private const string HeatZip = @"G:\MAME\MAME Roms\heatof11.zip";
    private const string HeatChd = @"G:\MAME\MAME CHDs\heatof11\703eaa02.chd";

    [Fact]
    public void HeatOfEleven_ServiceMenuSystemClockAndSaveStateResume()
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

        using ITrackedDiscSource disc = OpenDisc();
        var machine = new M2Machine(
            M2BoardConfig.CreateHeatOfEleven(),
            bootRom,
            eepromImage,
            timekeeperImage,
            disc);
        M2InputState baseInput = machine.Input;
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 28_000;
        const ulong endMs = 30_000;
        ulong[] checkpointTimes = [23_500, 24_200, 25_000, 26_500, 28_000, 30_000];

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
        Assert.Equal(0x7FDC_D49Fu, checkpoints[23_500]);
        Assert.Equal(0x4DEE_C1F3u, checkpoints[24_200]);
        Assert.Equal(0xADA2_B8E8u, checkpoints[25_000]);
        Assert.Equal(0xC522_EEE8u, checkpoints[26_500]);
        Assert.Equal(0x96F5_DEE8u, checkpoints[28_000]);
        Assert.Equal(0x320B_30E8u, checkpoints[30_000]);
        Assert.Equal(finalFrameHash, checkpoints[30_000]);
        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc();
        var restored = new M2Machine(
            M2BoardConfig.CreateHeatOfEleven(),
            bootRom,
            eepromImage,
            timekeeperImage,
            restoredDisc);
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
        bool up = ms is (>= 23_500 and < 23_600)
            or (>= 23_800 and < 23_900);
        bool start = ms is >= 24_500 and < 24_700;
        return baseInput with
        {
            Service = service,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                StickY = up ? (sbyte)-1 : (sbyte)0,
            },
        };
    }

    private static ITrackedDiscSource OpenDisc()
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(HeatChd, chdReadAheadHunks: 2);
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
