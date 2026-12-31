using System;
using System.IO;
using System.IO.Compression;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2HeatOfElevenAudioTests
{
    private const string HeatZip = @"G:\MAME\MAME Roms\heatof11.zip";
    private const string HeatChd = @"G:\MAME\MAME CHDs\heatof11\703eaa02.chd";

    [Fact]
    public void HeatOfEleven_GameplayAudio40To65MatchesPinnedMixAndLevels()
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

        using ITrackedDiscSource disc =
            (ITrackedDiscSource)DiscImageFactory.Open(HeatChd, chdReadAheadHunks: 2);
        var machine = new M2Machine(
            M2BoardConfig.CreateHeatOfEleven(),
            bootRom,
            eepromImage,
            timekeeperImage,
            disc);
        M2InputState baseInput = machine.Input;
        var capture = new AudioCaptureSink();
        for (ulong ms = 0; ms < 65_000; ms++)
        {
            bool coin = ms is >= 24_000 and < 24_200;
            bool start = ms is >= 25_000 and < 25_200;
            bool buttonA = ms is >= 27_000 and < 27_200;
            machine.Input = baseInput with
            {
                CoinMask = coin ? (byte)1 : (byte)0,
                StartMask = start ? (byte)1 : (byte)0,
                Player1 = baseInput.Player1 with
                {
                    Buttons = buttonA ? (ushort)1 : (ushort)0,
                },
            };
            if (ms == 40_000)
            {
                machine.AudioSink = capture;
            }

            machine.RunMilliseconds(1);
        }

        Assert.Equal(1_102_505, capture.FrameCount);
        Assert.Equal(0x2D8A_8FE5_3CE3_B866ul, capture.Hash);
        Assert.Equal(1_476_153_030_971L, capture.SumSquareLeft);
        Assert.Equal(1_102_708_383_920L, capture.SumSquareRight);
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
