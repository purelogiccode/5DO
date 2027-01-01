using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HeatOfElevenJapanGameplayTests
{
    private const string HeatZip = @"G:\MAME\MAME Roms\heatof11.zip";
    private const string HeatChd = @"G:\MAME\MAME CHDs\heatof11\703eaa02.chd";

    [Fact]
    public void HeatOfEleven_JapanSelectionReachesMatchKickoffAndSaveStateResumes()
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
        const ulong saveMs = 65_000;
        const ulong endMs = 70_000;
        ulong[] checkpointTimes = [56_000, 58_000, 60_000, 61_000, 62_000, 65_000, 68_000, 70_000];

        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.Input = JapanInput(baseInput, ms);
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
        Assert.Equal(0xD7D4_6CA7u, checkpoints[56_000]);
        Assert.Equal(0xDDD8_B6E6u, checkpoints[58_000]);
        Assert.Equal(0xE4E4_33A6u, checkpoints[60_000]);
        Assert.Equal(0x84F6_72E7u, checkpoints[61_000]);
        Assert.Equal(0x8B76_4B59u, checkpoints[62_000]);
        Assert.Equal(0x19D0_65F4u, checkpoints[65_000]);
        Assert.Equal(0x0E87_AC7Bu, checkpoints[68_000]);
        Assert.Equal(0xB2B8_BEECu, checkpoints[70_000]);
        Assert.Equal(finalFrameHash, checkpoints[70_000]);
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
            restored.Input = JapanInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static M2InputState JapanInput(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        bool down = ms >= 26_000 && ms < 27_400 && ((ms - 26_000) % 200) < 100;
        bool right = ms >= 27_400 && ms < 27_800 && ((ms - 27_400) % 200) < 100;
        bool buttonA = ms is >= 28_000 and < 28_200;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                StickY = down ? (sbyte)1 : (sbyte)0,
                StickX = right ? (sbyte)1 : (sbyte)0,
                Buttons = buttonA ? (ushort)1 : (ushort)0,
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
