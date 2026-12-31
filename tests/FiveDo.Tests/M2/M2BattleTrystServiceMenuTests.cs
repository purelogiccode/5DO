using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2BattleTrystServiceMenuTests
{
    private const string BattleZip = @"G:\MAME\MAME Roms\btltryst.zip";
    private const string BattleChd = @"G:\MAME\MAME CHDs\btltryst\636jac02.chd";

    [Fact]
    public void BattleTryst_ServiceMenuBookkeepingClockAndSaveStateResume()
    {
        if (!File.Exists(BattleZip) || !File.Exists(BattleChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(BattleZip, "636a01.8q");
        byte[]? eepromImage = TryReadZipEntry(BattleZip, "93c46.7k");
        byte[]? timekeeperImage = TryReadZipEntry(BattleZip, "m48t58");
        if (bootRom is null || eepromImage is null || timekeeperImage is null)
        {
            return;
        }

        using ITrackedDiscSource disc = OpenDisc();
        var machine = new M2Machine(
            M2BoardConfig.CreateBattleTryst(),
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
        ulong[] checkpointTimes = [23_500, 24_500, 25_500, 26_500, 28_000, 30_000];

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
        Assert.Equal(0xB945_E623u, checkpoints[23_500]);
        Assert.Equal(0x1342_6627u, checkpoints[24_500]);
        Assert.Equal(0x1342_6627u, checkpoints[25_500]);
        Assert.Equal(0xFC58_9083u, checkpoints[26_500]);
        Assert.Equal(0xCE4E_3783u, checkpoints[28_000]);
        Assert.Equal(0x3E2A_DD53u, checkpoints[30_000]);
        Assert.Equal(finalFrameHash, checkpoints[30_000]);

        using ITrackedDiscSource restoredDisc = OpenDisc();
        var restored = new M2Machine(
            M2BoardConfig.CreateBattleTryst(),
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
        bool up = ms is >= 24_000 and < 24_200;
        bool buttonA = ms is >= 26_000 and < 26_200;
        return baseInput with
        {
            Service = service,
            Player1 = baseInput.Player1 with
            {
                StickY = up ? (sbyte)-1 : (sbyte)0,
                Buttons = buttonA ? (ushort)1 : (ushort)0,
            },
        };
    }

    private static ITrackedDiscSource OpenDisc()
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(BattleChd, chdReadAheadHunks: 2);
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
