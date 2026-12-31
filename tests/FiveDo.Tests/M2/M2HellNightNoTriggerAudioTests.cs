using System;
using System.IO;
using System.IO.Compression;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HellNightNoTriggerAudioTests
{
    private const string EvilZip = @"G:\MAME\MAME Roms\evilngt.zip";
    private const string HellZip = @"G:\MAME\MAME Roms\hellngt.zip";
    private const string HellChd = @"G:\MAME\MAME CHDs\evilngt\810eaa02.chd";

    [Fact]
    public void HellNight_NoTriggerAudio40To58MatchesPinnedMixAndLevels()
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

        using ITrackedDiscSource disc =
            (ITrackedDiscSource)DiscImageFactory.Open(HellChd, chdReadAheadHunks: 2);
        var machine = new M2Machine(
            M2BoardConfig.CreateHellNight(),
            bootRom,
            eepromImage,
            timekeeperImage,
            disc,
            ymzRom);
        M2InputState baseInput = machine.Input;
        var capture = new AudioCaptureSink();
        for (ulong ms = 0; ms < 58_000; ms++)
        {
            bool coin = ms is >= 24_000 and < 24_200;
            bool start = ms is >= 25_000 and < 25_200;
            machine.Input = baseInput with
            {
                CoinMask = coin ? (byte)1 : (byte)0,
                StartMask = start ? (byte)1 : (byte)0,
                Player1 = baseInput.Player1 with
                {
                    GunX = 256,
                    GunY = 192,
                },
            };
            if (ms == 40_000)
            {
                machine.AudioSink = capture;
            }

            machine.RunMilliseconds(1);
        }

        Assert.Equal(793_804, capture.FrameCount);
        Assert.Equal(0xD4BC_FFDB_5841_52F3ul, capture.Hash);
        Assert.Equal(323_257_655_118L, capture.SumSquareLeft);
        Assert.Equal(329_855_249_266L, capture.SumSquareRight);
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

    private sealed class AudioCaptureSink : IM2AudioSink
    {
        private ulong _hash = 14_695_981_039_346_656_037ul;
        private long _sampleCount;
        private long _sumSquareLeft;
        private long _sumSquareRight;

        public long FrameCount => _sampleCount / 2;

        public ulong Hash => _hash;

        public long SumSquareLeft => _sumSquareLeft;

        public long SumSquareRight => _sumSquareRight;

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
}
