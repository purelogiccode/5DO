using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HomePrototypeTests
{
    private const string HomeBiosZip = @"J:\3DO_M2\3do_m2.zip";
    private const string FallbackBiosZip = @"G:\MAME\MAME Roms\3do_m2.zip";
    private const string PonPonLandIso = @"J:\3DO_M2\ponponland.iso";
    private const string MultiMegaIso = @"J:\3DO_M2\multimega.iso";
    private const string PolyWip4Zip = @"J:\3DO_M2\poly-wip4.iso.zip";
    private const string OldsmobileDisc2Chd = @"G:\MAME\MAME Software List CHDs\3do_m2\olds\oldsmobile (disc 2).chd";
    private const string Shooter2DChd = @"G:\MAME\MAME Software List CHDs\3do_m2\shootr2d\shootr2d.chd";
    private const uint PleaseWaitHash = 0x66C6_DB61u;
    private const uint BlackFrameHash = 0x858E_7DC5u;

    [Fact]
    public void PonPonLand_NoInputAttractSequenceAndSaveStateResume()
    {
        if (!File.Exists(PonPonLandIso))
        {
            return;
        }

        byte[]? bootRom = LoadHomeBios();
        if (bootRom is null)
        {
            return;
        }

        using IDiscSource rawDisc = DiscImageFactory.Open(PonPonLandIso, chdReadAheadHunks: 2);
        using var disc = new SingleDataTrackDisc(rawDisc);
        var machine = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: disc);
        var checkpoints = new Dictionary<ulong, uint>();
        var audioAfterSave = new HashingAudioSink();
        ulong[] checkpointTimes = [10_000, 12_000, 15_000, 20_000, 25_000, 30_000, 35_000];
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 30_000;
        const ulong endMs = 35_000;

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

            if (Array.IndexOf(checkpointTimes, now) >= 0)
            {
                checkpoints[now] = ComputeFrameHash(machine);
            }

            if (now == 10_000)
            {
                M2RawFrame interlaced = machine.Vdu.RenderInterlacedFrame(1);
                Assert.Equal(768, interlaced.Width);
                Assert.Equal(524, interlaced.Height);
                Assert.Equal(new M2FrameCrop(112, 36, 640, 480), interlaced.Crop!.Value);
                Assert.True(CountNonBlack(interlaced) > 250_000);
            }
        }

        Assert.NotNull(savedState);
        Assert.Equal(0x2E17_5A95u, checkpoints[10_000]);
        Assert.Equal(0x0410_3EB5u, checkpoints[12_000]);
        Assert.Equal(0x2080_3ACFu, checkpoints[15_000]);
        Assert.Equal(0x3062_8539u, checkpoints[20_000]);
        Assert.Equal(0xDA00_9519u, checkpoints[25_000]);
        Assert.Equal(0x6804_6615u, checkpoints[30_000]);
        Assert.Equal(0xF885_95EDu, checkpoints[35_000]);
        Assert.Equal(savedFrameHash, checkpoints[saveMs]);
        Assert.True(machine.CtrlPort.DmaTransferCount > 1000);

        using IDiscSource restoredRawDisc = DiscImageFactory.Open(PonPonLandIso, chdReadAheadHunks: 2);
        using var restoredDisc = new SingleDataTrackDisc(restoredRawDisc);
        var restored = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < endMs; ms++)
        {
            restored.RunMilliseconds(1);
        }

        Assert.Equal(checkpoints[endMs], ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    [Fact]
    public void PonPonLand_ScriptedStartPlusAProgressionAndSaveStateResume()
    {
        if (!File.Exists(PonPonLandIso))
        {
            return;
        }

        byte[]? bootRom = LoadHomeBios();
        if (bootRom is null)
        {
            return;
        }

        using IDiscSource rawDisc = DiscImageFactory.Open(PonPonLandIso, chdReadAheadHunks: 2);
        using var disc = new SingleDataTrackDisc(rawDisc);
        var machine = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: disc);
        var checkpoints = new Dictionary<ulong, uint>();
        ulong[] checkpointTimes = [12_000, 16_000, 18_000, 20_000, 22_000];
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 20_000;
        const ulong endMs = 22_000;
        var audioAfterSave = new HashingAudioSink();
        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.Input = StartPlusAInput(ms);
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
        Assert.Equal(0x5160_BA62u, checkpoints[12_000]);
        Assert.Equal(0xCE22_2ED3u, checkpoints[16_000]);
        Assert.Equal(0x1268_820Au, checkpoints[18_000]);
        Assert.Equal(0xDA82_4575u, checkpoints[20_000]);
        Assert.Equal(0x635A_B03Bu, checkpoints[22_000]);
        Assert.Equal(savedFrameHash, checkpoints[saveMs]);

        using IDiscSource restoredRawDisc = DiscImageFactory.Open(PonPonLandIso, chdReadAheadHunks: 2);
        using var restoredDisc = new SingleDataTrackDisc(restoredRawDisc);
        var restored = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        var restoredAudio = new HashingAudioSink();
        restored.AudioSink = restoredAudio;
        for (ulong ms = saveMs; ms < endMs; ms++)
        {
            restored.Input = StartPlusAInput(ms);
            restored.RunMilliseconds(1);
        }

        Assert.Equal(checkpoints[endMs], ComputeFrameHash(restored));
        Assert.Equal(audioAfterSave.SampleCount, restoredAudio.SampleCount);
        Assert.Equal(audioAfterSave.Hash, restoredAudio.Hash);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    [Fact]
    public void HomeCompanionDiscAndUnsignedPrototypes_ValidateBootBoundaries()
    {
        byte[]? bootRom = LoadHomeBios();
        if (bootRom is null)
        {
            return;
        }

        if (File.Exists(OldsmobileDisc2Chd))
        {
            VerifyOldsmobileDisc2(bootRom);
        }

        if (File.Exists(MultiMegaIso))
        {
            VerifyRejectedDisc(bootRom, MultiMegaIso);
        }

        if (File.Exists(Shooter2DChd))
        {
            VerifyRejectedDisc(bootRom, Shooter2DChd);
        }

        if (File.Exists(PolyWip4Zip))
        {
            VerifyRejectedZipDisc(bootRom, PolyWip4Zip);
        }
    }

    private static M2InputState StartPlusAInput(ulong ms)
    {
        bool press = ms >= 10_000 && ((ms - 10_000) % 1_000) < 250;
        return press
            ? new M2InputState
            {
                StartMask = 1,
                Player1 = new M2PlayerInput { Buttons = 0x0001 },
            }
            : default;
    }

    private static void VerifyOldsmobileDisc2(byte[] bootRom)
    {
        using IDiscSource rawDisc = DiscImageFactory.Open(OldsmobileDisc2Chd, chdReadAheadHunks: 2);
        using var disc = new SingleDataTrackDisc(rawDisc);
        var machine = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: disc);
        var checkpoints = new Dictionary<ulong, uint>();
        ulong[] checkpointTimes = [1_000, 2_000, 5_000, 10_000];
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 5_000;
        for (ulong ms = 0; ms < 10_000; ms++)
        {
            machine.RunMilliseconds(1);
            ulong now = ms + 1;
            if (now == saveMs)
            {
                savedState = SaveStateBytes(machine);
                savedFrameHash = ComputeFrameHash(machine);
            }

            if (Array.IndexOf(checkpointTimes, now) >= 0)
            {
                checkpoints[now] = ComputeFrameHash(machine);
            }
        }

        Assert.NotNull(savedState);
        Assert.Equal(PleaseWaitHash, checkpoints[1_000]);
        Assert.Equal(0x1676_B56Fu, checkpoints[2_000]);
        Assert.Equal(0x69CA_5E55u, checkpoints[5_000]);
        Assert.Equal(BlackFrameHash, checkpoints[10_000]);
        Assert.True(machine.CtrlPort.DmaTransferCount > 0);

        using IDiscSource restoredRawDisc = DiscImageFactory.Open(OldsmobileDisc2Chd, chdReadAheadHunks: 2);
        using var restoredDisc = new SingleDataTrackDisc(restoredRawDisc);
        var restored = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedFrameHash, ComputeFrameHash(restored));
        for (ulong ms = saveMs; ms < 10_000; ms++)
        {
            restored.RunMilliseconds(1);
        }

        Assert.Equal(BlackFrameHash, ComputeFrameHash(restored));
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
    }

    private static void VerifyRejectedZipDisc(byte[] bootRom, string zipPath)
    {
        string extractedPath = Path.Combine(
            Path.GetTempPath(),
            FormattableString.Invariant($"fivedo-m2-poly-wip4-{Guid.NewGuid():N}.iso"));
        try
        {
            bool extracted = false;
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry? entry = archive.GetEntry("poly-wip4.iso");
                if (entry is not null)
                {
                    using Stream input = entry.Open();
                    using FileStream output = File.Create(extractedPath);
                    input.CopyTo(output);
                    extracted = true;
                }
            }

            if (extracted)
            {
                VerifyRejectedDisc(bootRom, extractedPath);
            }
        }
        finally
        {
            if (File.Exists(extractedPath))
            {
                File.Delete(extractedPath);
            }
        }
    }

    private static void VerifyRejectedDisc(byte[] bootRom, string path)
    {
        using IDiscSource rawDisc = DiscImageFactory.Open(path, chdReadAheadHunks: 2);
        using var disc = new SingleDataTrackDisc(rawDisc);
        var machine = new M2Machine(M2BoardConfig.CreateHomeFz35s(), bootRom, disc: disc);
        machine.RunMilliseconds(5_000);
        Assert.Equal(PleaseWaitHash, ComputeFrameHash(machine));
        Assert.Equal(0ul, machine.CtrlPort.DmaTransferCount);
    }

    private static byte[]? LoadHomeBios()
    {
        string? biosPath = File.Exists(HomeBiosZip)
            ? HomeBiosZip
            : File.Exists(FallbackBiosZip) ? FallbackBiosZip : null;
        return biosPath is null ? null : TryReadZipEntry(biosPath, "fz35_jpn.bin");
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

    private static int CountNonBlack(M2RawFrame frame)
    {
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        int nonBlack = 0;
        for (int y = 0; y < crop.Height; y++)
        {
            int row = (crop.Y + y) * frame.Width + crop.X;
            for (int x = 0; x < crop.Width; x++)
            {
                if (pixels[row + x] != 0xFF00_0000u)
                {
                    nonBlack++;
                }
            }
        }

        return nonBlack;
    }

    private static byte[] SaveStateBytes(M2Machine machine)
    {
        var writer = new StateWriter(16 * 1024 * 1024);
        machine.SaveState(writer);
        return writer.WrittenSpan.ToArray();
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

    private sealed class SingleDataTrackDisc : ITrackedDiscSource
    {
        private readonly IDiscSource _inner;

        public SingleDataTrackDisc(IDiscSource inner)
        {
            _inner = inner;
            Tracks = [new DiscTrack(1, DiscTrackKind.Data, 0, inner.SectorCount, inner.SectorSize)];
        }

        public IReadOnlyList<DiscTrack> Tracks { get; }

        public int TotalSectorCount => _inner.SectorCount;

        public int SectorCount => _inner.SectorCount;

        public int SectorSize => _inner.SectorSize;

        public void ReadSector(int lba, Span<byte> destination)
        {
            _inner.ReadSector(lba, destination);
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            _inner.ReadSector(lba, destination[..2048]);
            return 2048;
        }

        public void Dispose()
        {
            _inner.Dispose();
        }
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
