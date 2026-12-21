using System;
using System.Buffers.Binary;
using System.IO;
using CHDSharp.Encoder;
using FiveDo.Core;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

public sealed class DiscImageTests
{
    [Fact]
    public void IsoImage_ReadsEverySector()
    {
        using var fixture = new DiscFixture(sectorCount: 64);
        using var image = new IsoImage(fixture.IsoPath);

        Assert.Equal(64, image.SectorCount);
        Assert.Equal(2048, image.SectorSize);
        for (var lba = 0; lba < image.SectorCount; lba++)
        {
            var sector = new byte[2048];
            image.ReadSector(lba, sector);
            Assert.Equal(DiscFixture.Expected(lba), sector);
        }
    }

    [Fact]
    public void BinImage_StripsSyncAndHeader()
    {
        using var fixture = new DiscFixture(sectorCount: 32);
        using var image = new BinImage(fixture.BinPath);

        Assert.Equal(32, image.SectorCount);
        for (var lba = 0; lba < image.SectorCount; lba++)
        {
            var sector = new byte[2048];
            image.ReadSector(lba, sector);
            Assert.Equal(DiscFixture.Expected(lba), sector);
        }
    }

    [Fact]
    public void CueSheet_OpensMode1BinTrack()
    {
        using var fixture = new DiscFixture(sectorCount: 16);
        using IDiscSource image = CueSheet.Open(fixture.CuePath);

        Assert.Equal(16, image.SectorCount);
        var sector = new byte[2048];
        image.ReadSector(5, sector);
        Assert.Equal(DiscFixture.Expected(5), sector);
    }

    [Fact]
    public void CueSheet_ReadsMixedMode2SectorDataAfterTheSubheader()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"fivedo-cue-m2-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string binPath = Path.Combine(directory, "disc.bin");
        string cuePath = Path.Combine(directory, "disc.cue");
        try
        {
            using (FileStream bin = File.Create(binPath))
            {
                for (var lba = 0; lba < 4; lba++)
                {
                    var sector = new byte[2336];
                    sector[0] = 0x00;
                    sector[1] = 0x00;
                    sector[2] = 0x08;
                    sector[3] = 0x00;
                    DiscFixture.Expected(lba).CopyTo(sector.AsSpan(8));
                    bin.Write(sector);
                }
            }

            File.WriteAllText(
                cuePath,
                $"FILE \"{Path.GetFileName(binPath)}\" BINARY\n"
                + "  TRACK 01 MODE2/2336\n"
                + "    INDEX 01 00:00:00\n");

            using var image = CueDiscImage.Open(cuePath);
            DiscTrack track = Assert.Single(image.Tracks);
            Assert.Equal(2336, track.SectorSize);
            Assert.Equal(8, track.PayloadOffset);

            var data = new byte[2048];
            image.ReadSector(2, data);
            Assert.Equal(DiscFixture.Expected(2), data);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Factory_DetectsIsoBinCue()
    {
        using var fixture = new DiscFixture(sectorCount: 8);

        using (IDiscSource iso = DiscImageFactory.Open(fixture.IsoPath))
        {
            Assert.IsType<IsoImage>(iso);
        }

        using (IDiscSource bin = DiscImageFactory.Open(fixture.BinPath))
        {
            Assert.IsType<BinImage>(bin);
        }

        using (IDiscSource cue = DiscImageFactory.Open(fixture.CuePath))
        {
            var tracked = Assert.IsAssignableFrom<ITrackedDiscSource>(cue);
            Assert.Single(tracked.Tracks);
            Assert.Equal(DiscTrackKind.Data, tracked.Tracks[0].Kind);
        }
    }

    [Fact]
    public void PrefetchedIsoStillExposesAUsableSingleDataTrack()
    {
        using var fixture = new DiscFixture(sectorCount: 8);
        using IDiscSource source = DiscImageFactory.Open(fixture.IsoPath, prefetch: true);

        var tracked = Assert.IsAssignableFrom<ITrackedDiscSource>(source);
        DiscTrack track = Assert.Single(tracked.Tracks);
        Assert.Equal(0, track.StartLba);
        Assert.Equal(8, track.SectorCount);
        Assert.Equal(2048, track.SectorSize);

        var sector = new byte[2048];
        source.ReadSector(5, sector);
        Assert.Equal(DiscFixture.Expected(5), sector);
    }

    [Fact]
    public void PrefetchedChdUsesChdReadAheadInsteadOfTheSectorCache()
    {
        using var fixture = new DiscFixture(sectorCount: 16);
        ChdEncoder.EncodeCd(fixture.CuePath, fixture.ChdPath);

        using IDiscSource source = DiscImageFactory.Open(fixture.ChdPath, prefetch: true);

        // CHDSharp already runs its own hunk read-ahead. Wrapping the reader in the
        // sector prefetcher lets its background look-ahead hold the inner-reader lock
        // and stall foreground CD reads, so the factory keeps the CHD reader direct.
        Assert.IsType<FiveDo.Storage.Chd.ChdDiscImage>(source);
        var sector = new byte[2048];
        source.ReadSector(5, sector);
        Assert.Equal(DiscFixture.Expected(5), sector);
    }

    [Fact]
    public void ChdImage_MatchesIsoAndBinSectorStream()
    {
        using var fixture = new DiscFixture(sectorCount: 48);
        ChdEncoder.EncodeCd(fixture.CuePath, fixture.ChdPath);

        using var chd = FiveDo.Storage.Chd.ChdDiscImage.Open(fixture.ChdPath);
        Assert.True(chd.SectorCount >= 48);
        for (var lba = 0; lba < 48; lba++)
        {
            var sector = new byte[2048];
            chd.ReadSector(lba, sector);
            Assert.Equal(DiscFixture.Expected(lba), sector);
        }
    }

    [Fact]
    public void CueSheet_SkipsAStoredFirstTrackPregap()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"fivedo-cue-pregap-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string binPath = Path.Combine(directory, "disc.bin");
        string cuePath = Path.Combine(directory, "disc.cue");
        try
        {
            using (FileStream bin = File.Create(binPath))
            {
                for (var lba = 0; lba < 150; lba++)
                {
                    bin.Write(new byte[2352]);
                }

                for (var lba = 0; lba < 16; lba++)
                {
                    var raw = new byte[2352];
                    raw[0] = 0x00;
                    for (var i = 1; i <= 10; i++)
                    {
                        raw[i] = 0xFF;
                    }

                    raw[11] = 0x00;
                    raw[12] = (byte)((lba / (60 * 75)) % 100);
                    raw[13] = (byte)((lba / 75) % 60);
                    raw[14] = (byte)(lba % 75);
                    raw[15] = 1;
                    DiscFixture.Expected(lba).CopyTo(raw.AsSpan(16));
                    bin.Write(raw);
                }
            }

            File.WriteAllText(
                cuePath,
                $"FILE \"{Path.GetFileName(binPath)}\" BINARY\n"
                + "  TRACK 01 MODE1/2352\n"
                + "    INDEX 00 00:00:00\n"
                + "    INDEX 01 00:02:00\n");

            using var image = CueDiscImage.Open(cuePath);
            DiscTrack track = Assert.Single(image.Tracks);
            Assert.Equal(0, track.StartLba);
            Assert.Equal(16, track.SectorCount);
            Assert.Equal(16, image.TotalSectorCount);

            var data = new byte[2048];
            image.ReadSector(0, data);
            Assert.Equal(DiscFixture.Expected(0), data);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CueSheet_ExposesMultiTrackTableOfContentsAndAudioSectors()
    {
        using var fixture = new DiscFixture(sectorCount: 16, audioSectorCount: 4);
        using var image = CueDiscImage.Open(fixture.MultiTrackCuePath);

        Assert.Equal(2, image.Tracks.Count);
        Assert.Equal(20, image.TotalSectorCount);

        DiscTrack data = image.Tracks[0];
        Assert.Equal(DiscTrackKind.Data, data.Kind);
        Assert.Equal(0, data.StartLba);
        Assert.Equal(16, data.SectorCount);
        Assert.Equal(2352, data.SectorSize);
        Assert.Equal(16, data.PayloadOffset);

        DiscTrack audio = image.Tracks[1];
        Assert.Equal(DiscTrackKind.Audio, audio.Kind);
        Assert.Equal(16, audio.StartLba);
        Assert.Equal(4, audio.SectorCount);
        Assert.Equal(2352, audio.SectorSize);

        var userData = new byte[2048];
        image.ReadSector(5, userData);
        Assert.Equal(DiscFixture.Expected(5), userData);

        var audioSector = new byte[2352];
        int read = image.ReadTrackSector(18, audioSector);
        Assert.Equal(2352, read);
        Assert.Equal(DiscFixture.ExpectedAudio(2), audioSector);
        Assert.Throws<DiscImageException>(() => image.ReadSector(18, userData));
    }

    [Fact]
    public void ChdImage_ExposesAudioTracks()
    {
        using var fixture = new DiscFixture(sectorCount: 8, audioSectorCount: 4);
        ChdEncoder.EncodeCd(fixture.MultiTrackCuePath, fixture.MultiTrackChdPath);

        using var chd = FiveDo.Storage.Chd.ChdDiscImage.Open(fixture.MultiTrackChdPath);
        Assert.Equal(2, chd.Tracks.Count);
        Assert.Equal(DiscTrackKind.Data, chd.Tracks[0].Kind);
        Assert.Equal(DiscTrackKind.Audio, chd.Tracks[1].Kind);
        Assert.True(chd.Tracks[1].StartLba >= 8);

        var audioSector = new byte[2352];
        int read = chd.ReadTrackSector(chd.Tracks[1].StartLba, audioSector);
        Assert.Equal(2352, read);
        Assert.Equal(DiscFixture.ExpectedAudio(0), audioSector);
    }

    [Fact]
    public void ChdImage_MapsTrackPregapAndAlignmentPaddingLikeMame()
    {
        using var fixture = new DiscFixture(sectorCount: 10, audioSectorCount: 4);
        string directory = Path.GetDirectoryName(fixture.MultiTrackBinPath)!;
        string cuePath = Path.Combine(directory, "pregap.cue");
        string chdPath = Path.Combine(directory, "pregap.chd");
        File.WriteAllText(
            cuePath,
            $"FILE \"{Path.GetFileName(fixture.MultiTrackBinPath)}\" BINARY\n"
            + "  TRACK 01 MODE1/2352\n"
            + "    INDEX 01 00:00:00\n"
            + "  TRACK 02 AUDIO\n"
            + "    PREGAP 00:02:00\n"
            + "    INDEX 01 00:00:10\n");
        ChdEncoder.EncodeCd(cuePath, chdPath);

        using var chd = FiveDo.Storage.Chd.ChdDiscImage.Open(chdPath);
        Assert.Equal(2, chd.Tracks.Count);
        Assert.Equal(0, chd.Tracks[0].StartLba);
        Assert.Equal(10 + 150, chd.Tracks[0].SectorCount);
        Assert.Equal(10 + 150, chd.Tracks[1].StartLba);
        Assert.Equal(4, chd.Tracks[1].SectorCount);
        Assert.Equal(10 + 150 + 4, chd.TotalSectorCount);

        // Track 1 is 10 frames, padded to 12 frames in the CHD; the audio track
        // data begins at raw frame 12 rather than frame 10.
        var audioSector = new byte[2352];
        Assert.Equal(2352, chd.ReadTrackSector(chd.Tracks[1].StartLba, audioSector));
        Assert.Equal(DiscFixture.ExpectedAudio(0), audioSector);
    }

    [Fact]
    public void ChdImage_IgnoresStoredTrackOnePregapLikeCueImage()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"fivedo-chdpregap-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string binPath = Path.Combine(directory, "disc.bin");
            string cuePath = Path.Combine(directory, "disc.cue");
            string chdPath = Path.Combine(directory, "disc.chd");
            using (FileStream bin = File.Create(binPath))
            {
                bin.Write(new byte[150 * 2352]);
                for (var lba = 0; lba < 16; lba++)
                {
                    var raw = new byte[2352];
                    DiscFixture.Expected(lba).CopyTo(raw.AsSpan(16));
                    bin.Write(raw);
                }
            }

            File.WriteAllText(
                cuePath,
                $"FILE \"{Path.GetFileName(binPath)}\" BINARY\n"
                + "  TRACK 01 MODE1/2352\n"
                + "    INDEX 00 00:00:00\n"
                + "    INDEX 01 00:02:00\n");
            ChdEncoder.EncodeCd(cuePath, chdPath);

            using var chd = FiveDo.Storage.Chd.ChdDiscImage.Open(chdPath);
            DiscTrack track = Assert.Single(chd.Tracks);
            Assert.Equal(0, track.StartLba);
            Assert.Equal(16, track.SectorCount);
            Assert.Equal(16, chd.TotalSectorCount);

            var data = new byte[2048];
            chd.ReadSector(0, data);
            Assert.Equal(DiscFixture.Expected(0), data);
            chd.ReadSector(15, data);
            Assert.Equal(DiscFixture.Expected(15), data);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ChdImage_OpensFlat2048ByteIsoChd()
    {
        using var fixture = new DiscFixture(sectorCount: 24);
        ChdEncoder.EncodeRaw(fixture.IsoPath, fixture.FlatChdPath, hunkBytes: 4096, unitBytes: 2048);

        using var chd = FiveDo.Storage.Chd.ChdDiscImage.Open(fixture.FlatChdPath);
        Assert.Equal(24, chd.SectorCount);
        DiscTrack track = Assert.Single(chd.Tracks);
        Assert.Equal(DiscTrackKind.Data, track.Kind);
        Assert.Equal(2048, track.SectorSize);
        Assert.Equal(0, track.PayloadOffset);

        for (var lba = 0; lba < chd.SectorCount; lba++)
        {
            var sector = new byte[2048];
            chd.ReadSector(lba, sector);
            Assert.Equal(DiscFixture.Expected(lba), sector);

            var native = new byte[2048];
            Assert.Equal(2048, chd.ReadTrackSector(lba, native));
            Assert.Equal(DiscFixture.Expected(lba), native);
        }
    }

    [Fact]
    public void Factory_OpensRaw2352ImageNamedIso()
    {
        using var fixture = new DiscFixture(sectorCount: 8);
        string rawIsoPath = Path.Combine(Path.GetTempPath(), $"fivedo-raw-{Guid.NewGuid():N}.iso");
        try
        {
            File.Copy(fixture.BinPath, rawIsoPath);
            using IDiscSource image = DiscImageFactory.Open(rawIsoPath);

            Assert.IsType<BinImage>(image);
            Assert.Equal(8, image.SectorCount);
            var sector = new byte[2048];
            image.ReadSector(3, sector);
            Assert.Equal(DiscFixture.Expected(3), sector);
        }
        finally
        {
            File.Delete(rawIsoPath);
        }
    }

    [Fact]
    public void Factory_PrefersRaw2352WhenLengthAlsoDividesBy2048()
    {
        // 128 raw sectors is 301,056 bytes, which is also a whole number of 2048-byte
        // sectors. The CD sync header must win so the payload offset stays correct.
        using var fixture = new DiscFixture(sectorCount: 128);
        string rawIsoPath = Path.Combine(Path.GetTempPath(), $"fivedo-raw-{Guid.NewGuid():N}.iso");
        try
        {
            File.Copy(fixture.BinPath, rawIsoPath);
            using IDiscSource image = DiscImageFactory.Open(rawIsoPath);

            Assert.IsType<BinImage>(image);
            Assert.Equal(128, image.SectorCount);
            var sector = new byte[2048];
            image.ReadSector(127, sector);
            Assert.Equal(DiscFixture.Expected(127), sector);
        }
        finally
        {
            File.Delete(rawIsoPath);
        }
    }

    [Fact]
    public void Factory_RejectsIsoWithPartialSector()
    {
        string path = Path.Combine(Path.GetTempPath(), $"fivedo-bad-{Guid.NewGuid():N}.iso");
        try
        {
            File.WriteAllBytes(path, new byte[2048 + 17]);
            DiscImageException exception = Assert.Throws<DiscImageException>(() => DiscImageFactory.Open(path));
            Assert.Contains("not a whole number", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ChdImage_RejectsNonCdImage()
    {
        using var fixture = new DiscFixture(sectorCount: 4);
        ChdEncoder.CreateBlank(fixture.HddPath, 1024 * 1024);

        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => FiveDo.Storage.Chd.ChdDiscImage.Open(fixture.HddPath));
        Assert.Contains("not a CD", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class DiscFixture : IDisposable
    {
        private readonly string _directory;

        internal DiscFixture(int sectorCount, int audioSectorCount = 0)
        {
            _directory = Path.Combine(Path.GetTempPath(), $"fivedo-disc-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_directory);
            IsoPath = Path.Combine(_directory, "disc.iso");
            BinPath = Path.Combine(_directory, "disc.bin");
            CuePath = Path.Combine(_directory, "disc.cue");
            ChdPath = Path.Combine(_directory, "disc.chd");
            FlatChdPath = Path.Combine(_directory, "flat.chd");
            HddPath = Path.Combine(_directory, "hdd.chd");
            MultiTrackBinPath = Path.Combine(_directory, "multi.bin");
            MultiTrackCuePath = Path.Combine(_directory, "multi.cue");
            MultiTrackChdPath = Path.Combine(_directory, "multi.chd");

            using (FileStream iso = File.Create(IsoPath))
            {
                for (var lba = 0; lba < sectorCount; lba++)
                {
                    iso.Write(Expected(lba));
                }
            }

            using (FileStream bin = File.Create(BinPath))
            {
                for (var lba = 0; lba < sectorCount; lba++)
                {
                    var raw = new byte[2352];
                    raw[0] = 0x00;
                    for (var i = 1; i <= 10; i++)
                    {
                        raw[i] = 0xFF;
                    }

                    raw[11] = 0x00;
                    raw[12] = (byte)((lba / (60 * 75)) % 100);
                    raw[13] = (byte)((lba / 75) % 60);
                    raw[14] = (byte)(lba % 75);
                    raw[15] = 1;
                    Expected(lba).CopyTo(raw.AsSpan(16));
                    bin.Write(raw);
                }
            }

            File.WriteAllText(
                CuePath,
                $"FILE \"{Path.GetFileName(BinPath)}\" BINARY\n"
                + "  TRACK 01 MODE1/2352\n"
                + "    INDEX 01 00:00:00\n");

            using (FileStream bin = File.Create(MultiTrackBinPath))
            {
                for (var lba = 0; lba < sectorCount; lba++)
                {
                    var raw = new byte[2352];
                    raw[0] = 0x00;
                    for (var i = 1; i <= 10; i++)
                    {
                        raw[i] = 0xFF;
                    }

                    raw[11] = 0x00;
                    raw[12] = (byte)((lba / (60 * 75)) % 100);
                    raw[13] = (byte)((lba / 75) % 60);
                    raw[14] = (byte)(lba % 75);
                    raw[15] = 1;
                    Expected(lba).CopyTo(raw.AsSpan(16));
                    bin.Write(raw);
                }

                for (var lba = 0; lba < audioSectorCount; lba++)
                {
                    bin.Write(ExpectedAudio(lba));
                }
            }

            File.WriteAllText(
                MultiTrackCuePath,
                $"FILE \"{Path.GetFileName(MultiTrackBinPath)}\" BINARY\n"
                + "  TRACK 01 MODE1/2352\n"
                + "    INDEX 01 00:00:00\n"
                + "  TRACK 02 AUDIO\n"
                + $"    INDEX 01 00:00:{sectorCount:00}\n");
        }

        internal string IsoPath { get; }

        internal string BinPath { get; }

        internal string CuePath { get; }

        internal string ChdPath { get; }

        internal string FlatChdPath { get; }

        internal string HddPath { get; }

        internal string MultiTrackBinPath { get; }

        internal string MultiTrackCuePath { get; }

        internal string MultiTrackChdPath { get; }

        internal static byte[] ExpectedAudio(int lba)
        {
            var sector = new byte[2352];
            for (var i = 0; i < sector.Length; i++)
            {
                sector[i] = (byte)((lba * 17) + i + 0x80);
            }

            return sector;
        }

        internal static byte[] Expected(int lba)
        {
            var sector = new byte[2048];
            for (var i = 0; i < sector.Length; i += 4)
            {
                BinaryPrimitives.WriteUInt32BigEndian(sector.AsSpan(i), (uint)((lba * 0x01000193) ^ i));
            }

            return sector;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
