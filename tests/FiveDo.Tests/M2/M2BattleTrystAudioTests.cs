using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2BattleTrystAudioTests
{
    private const string BattleZip = @"G:\MAME\MAME Roms\btltryst.zip";
    private const string BattleChd = @"G:\MAME\MAME CHDs\btltryst\636jac02.chd";
    private const ulong CaptureStartMs = 15_000;
    private const ulong SaveMs = 16_000;
    private const ulong EndMs = 18_000;

    [Fact]
    public void BattleTryst_OpeningStreamAudio15To18MatchesPinnedMixAndResume()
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
        var capture = new SegmentedAudioSink();
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        for (ulong ms = 0; ms < EndMs; ms++)
        {
            if (ms == CaptureStartMs)
            {
                machine.AudioSink = capture;
            }

            machine.RunMilliseconds(1);
            ulong now = ms + 1;
            if (now == SaveMs)
            {
                savedState = SaveStateBytes(machine);
                savedFrameHash = ComputeFrameHash(machine);
                capture.StartSegment();
            }
        }

        Assert.NotNull(savedState);
        uint finalFrameHash = ComputeFrameHash(machine);
        Assert.Equal(132_301, capture.TotalFrames);
        Assert.Equal(0x3633_0F6E_F2F5_2F51ul, capture.TotalHash);
        Assert.Equal(46_724_712_944L, capture.TotalSumLeft);
        Assert.Equal(46_724_712_944L, capture.TotalSumRight);
        Assert.Equal(88_200, capture.SegmentFrames);
        Assert.Equal(0x8E4A_12BB_1E83_30B1ul, capture.SegmentHash);
        Assert.Equal(39_093_597_152L, capture.SegmentSumLeft);
        Assert.Equal(39_093_597_152L, capture.SegmentSumRight);
        Assert.Equal(0x82AD_6289u, savedFrameHash);
        Assert.Equal(0x0E57_21BEu, finalFrameHash);
        Assert.False(machine.Cr589.AudioActive);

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
        for (ulong ms = SaveMs; ms < EndMs; ms++)
        {
            restored.RunMilliseconds(1);
        }

        Assert.Equal(finalFrameHash, ComputeFrameHash(restored));
        Assert.Equal(capture.SegmentFrames, restoredAudio.FrameCount);
        Assert.Equal(capture.SegmentHash, restoredAudio.Hash);
        Assert.Equal(capture.SegmentSumLeft, restoredAudio.SumSquareLeft);
        Assert.Equal(capture.SegmentSumRight, restoredAudio.SumSquareRight);
        Assert.Equal(SaveStateBytes(machine), SaveStateBytes(restored));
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
        private long _sampleCount;
        private long _sumSquareLeft;
        private long _sumSquareRight;

        public long FrameCount => _sampleCount / 2;

        public ulong Hash => _hash;

        public long SumSquareLeft => _sumSquareLeft;

        public long SumSquareRight => _sumSquareRight;

        public void Reset()
        {
            _hash = 14_695_981_039_346_656_037ul;
            _sampleCount = 0;
            _sumSquareLeft = 0;
            _sumSquareRight = 0;
        }

        public void Submit(ReadOnlySpan<short> samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                short sample = samples[i];
                _hash = (_hash ^ (ushort)sample) * 1_099_511_628_211ul;
                long square = (long)sample * sample;
                if ((_sampleCount & 1) == 0)
                {
                    _sumSquareLeft += square;
                }
                else
                {
                    _sumSquareRight += square;
                }

                _sampleCount++;
            }
        }
    }

    private sealed class SegmentedAudioSink : IM2AudioSink
    {
        private readonly HashingAudioSink _total = new();
        private readonly HashingAudioSink _segment = new();

        public long TotalFrames => _total.FrameCount;

        public ulong TotalHash => _total.Hash;

        public long TotalSumLeft => _total.SumSquareLeft;

        public long TotalSumRight => _total.SumSquareRight;

        public long SegmentFrames => _segment.FrameCount;

        public ulong SegmentHash => _segment.Hash;

        public long SegmentSumLeft => _segment.SumSquareLeft;

        public long SegmentSumRight => _segment.SumSquareRight;

        public void StartSegment()
        {
            _segment.Reset();
        }

        public void Submit(ReadOnlySpan<short> samples)
        {
            _total.Submit(samples);
            _segment.Submit(samples);
        }
    }
}
