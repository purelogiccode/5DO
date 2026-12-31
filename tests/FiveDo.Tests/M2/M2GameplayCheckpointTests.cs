using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2GameplayCheckpointTests
{
    private const string PolystarRomZip = @"G:\MAME\MAME Roms\polystar.zip";
    private const string PolystarChd = @"G:\MAME\MAME CHDs\polystar\623jaa02.chd";
    private const string TotalViceRomZip = @"G:\MAME\MAME Roms\totlvice.zip";
    private const string TotalViceChd = @"G:\MAME\MAME CHDs\totlvice\639eba01.chd";
    private const string BattleTrystRomZip = @"G:\MAME\MAME Roms\btltryst.zip";
    private const string BattleTrystChd = @"G:\MAME\MAME CHDs\btltryst\636jac02.chd";

    [Fact]
    public void Polystars_InputScriptReachesPlayableCheckpointsAndSaveStateResumesIdentically()
    {
        if (!File.Exists(PolystarRomZip) || !File.Exists(PolystarChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(PolystarRomZip, "623b01.8q");
        byte[]? eepromImage = TryReadZipEntry(PolystarRomZip, "93c46.7k");
        if (bootRom is null || eepromImage is null)
        {
            return;
        }

        using ITrackedDiscSource disc = OpenDisc(PolystarChd);
        var machine = new M2Machine(M2BoardConfig.CreatePolystar(), bootRom, eepromImage, default, disc);
        M2InputState baseInput = machine.Input;
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        ulong savedTime = 0;
        const ulong saveMs = 35_000;
        ulong[] checkpointTimes = [15_000, 28_000, 30_000, 40_100, 40_500, 41_000, 41_500, 42_000];

        for (ulong ms = 0; ms < 42_000; ms++)
        {
            machine.Input = PolystarInput(baseInput, ms);
            machine.RunMilliseconds(1);
            ulong now = ms + 1;
            if (now == saveMs)
            {
                savedState = SaveStateBytes(machine);
                savedFrameHash = ComputeFrameHash(machine);
                savedTime = machine.Scheduler.Time;
                machine.AudioSink = audioAfterSave;
            }

            if (Array.IndexOf(checkpointTimes, now) >= 0)
            {
                checkpoints[now] = ComputeFrameHash(machine);
            }
        }

        Assert.NotNull(savedState);
        uint finalFrameHash = ComputeFrameHash(machine);
        Assert.Equal(0x205E_BAE7u, checkpoints[15_000]);
        Assert.Equal(0x9731_611Bu, checkpoints[28_000]);
        Assert.Equal(0x79C4_16A9u, checkpoints[30_000]);
        Assert.Equal(0x2D48_FFC3u, checkpoints[40_100]);
        Assert.Equal(0xB2A4_C3D7u, checkpoints[40_500]);
        Assert.Equal(0xD34D_BF71u, checkpoints[41_000]);
        Assert.Equal(0x7347_D66Fu, checkpoints[41_500]);
        Assert.Equal(0x727B_C213u, checkpoints[42_000]);
        Assert.Equal(0x727B_C213u, finalFrameHash);

        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc(PolystarChd);
        var restored = new M2Machine(M2BoardConfig.CreatePolystar(), bootRom, eepromImage, default, restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedTime, restored.Scheduler.Time);
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < 42_000; ms++)
        {
            restored.Input = PolystarInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    [Fact]
    public void TotalVice_InputScriptReachesPlayableCheckpointsAndSaveStateResumesIdentically()
    {
        if (!File.Exists(TotalViceRomZip) || !File.Exists(TotalViceChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(TotalViceRomZip, "623b01.8q");
        byte[]? eepromImage = TryReadZipEntry(TotalViceRomZip, "93c46.7k");
        byte[]? ymzRom = TryReadZipEntry(TotalViceRomZip, "639jaa02.bin");
        if (bootRom is null || eepromImage is null || ymzRom is null)
        {
            return;
        }

        using ITrackedDiscSource disc = OpenDisc(TotalViceChd);
        var machine = new M2Machine(M2BoardConfig.CreateTotalVice(), bootRom, eepromImage, default, disc, ymzRom);
        M2InputState baseInput = machine.Input;
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 35_000;
        ulong[] checkpointTimes = [15_000, 24_000, 30_000, 35_000, 40_000];

        for (ulong ms = 0; ms < 40_100; ms++)
        {
            machine.Input = TotalViceInput(baseInput, ms);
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
        Assert.Equal(0xBDE3_6783u, checkpoints[15_000]);
        Assert.Equal(0x28E8_7203u, checkpoints[24_000]);
        Assert.Equal(0x28E8_7203u, checkpoints[30_000]);
        Assert.Equal(0x57FD_EC9Bu, checkpoints[35_000]);
        Assert.Equal(0x1A1A_395Fu, checkpoints[40_000]);

        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc(TotalViceChd);
        var restored = new M2Machine(M2BoardConfig.CreateTotalVice(), bootRom, eepromImage, default, restoredDisc, ymzRom);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < 40_100; ms++)
        {
            restored.Input = TotalViceInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    [Fact]
    public void BattleTryst_InputScriptReachesCharacterSelectAndGameplayAndSaveStateResumesIdentically()
    {
        if (!File.Exists(BattleTrystRomZip) || !File.Exists(BattleTrystChd))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(BattleTrystRomZip, "636a01.8q");
        byte[]? eepromImage = TryReadZipEntry(BattleTrystRomZip, "93c46.7k");
        byte[]? timekeeperImage = TryReadZipEntry(BattleTrystRomZip, "m48t58");
        if (bootRom is null || eepromImage is null || timekeeperImage is null)
        {
            return;
        }

        using ITrackedDiscSource disc = OpenDisc(BattleTrystChd);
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
        ulong[] checkpointTimes = [20_000, 22_000, 26_000, 28_000, 30_000];

        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.Input = BattleTrystInput(baseInput, ms);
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
        Assert.Equal(0x3A38_15AFu, checkpoints[20_000]);
        Assert.Equal(0x7AE1_E4BAu, checkpoints[22_000]);
        Assert.Equal(0x3AC2_635Eu, checkpoints[26_000]);
        Assert.Equal(0x5B52_042Au, checkpoints[28_000]);
        Assert.Equal(0xA9D9_EAAAu, checkpoints[30_000]);
        Assert.Equal(finalFrameHash, checkpoints[30_000]);
        Assert.True(audioAfterSave.SampleCount > 0);

        using ITrackedDiscSource restoredDisc = OpenDisc(BattleTrystChd);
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
            restored.Input = BattleTrystInput(baseInput, ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static M2InputState PolystarInput(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 16_000 and < 16_300;
        bool start = ms is >= 17_000 and < 17_300;
        bool button = ms is >= 24_000 and < 24_300;
        bool stick = ms is >= 40_000 and < 41_000;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                StickX = stick ? (sbyte)1 : baseInput.Player1.StickX,
                Buttons = button ? (ushort)1 : baseInput.Player1.Buttons,
            },
        };
    }

    private static M2InputState BattleTrystInput(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 17_000 and < 17_300;
        bool start = ms is (>= 18_000 and < 18_300)
            or (>= 20_000 and < 20_300)
            or (>= 21_500 and < 21_800)
            or (>= 23_000 and < 23_300);
        bool button = ms is (>= 20_500 and < 21_000) or (>= 22_000 and < 22_500);
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                Buttons = button ? (ushort)1 : (ushort)0,
            },
        };
    }

    private static M2InputState TotalViceInput(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 16_000 and < 16_300;
        bool start = ms is (>= 17_000 and < 17_300) or (>= 28_000 and < 28_300);
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
        };
    }

    private static ITrackedDiscSource OpenDisc(string path)
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(path, null, false, chdReadAheadHunks: 2);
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
