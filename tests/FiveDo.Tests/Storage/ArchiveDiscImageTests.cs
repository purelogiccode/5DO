using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using FiveDo.Core;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

public sealed class ArchiveDiscImageTests
{
    [Fact]
    public void ZipIso_ReadsEverySectorAndComputesTheSameGameId()
    {
        using var temp = new TempDirectory();
        byte[] iso = BuildIso(8);
        var zipPath = Path.Combine(temp.Path, "disc.zip");
        CreateZip(zipPath, ("disc.iso", iso));

        using IDiscSource source = DiscImageFactory.Open(zipPath);
        Assert.Equal(8, source.SectorCount);
        Assert.Equal(IsoImage.SectorBytes, source.SectorSize);

        var sector = new byte[IsoImage.SectorBytes];
        for (var lba = 0; lba < 8; lba++)
        {
            source.ReadSector(lba, sector);
            Assert.Equal(iso.AsSpan(lba * IsoImage.SectorBytes, IsoImage.SectorBytes).ToArray(), sector);
        }

        var extractedPath = Path.Combine(temp.Path, "extracted.iso");
        File.WriteAllBytes(extractedPath, iso);
        using IDiscSource extracted = DiscImageFactory.Open(extractedPath);
        Assert.Equal(GameId.Compute(extracted), GameId.Compute(source));
    }

    [Fact]
    public void ZipIso_ProbeMatchesTheOpenedImage()
    {
        using var temp = new TempDirectory();
        byte[] iso = BuildIso(8);
        var zipPath = Path.Combine(temp.Path, "disc.zip");
        CreateZip(zipPath, ("disc.iso", iso));

        using IDiscSource source = DiscImageFactory.Open(zipPath);
        DiscProbeInfo probe = ArchiveDiscImage.Probe(zipPath);

        Assert.Equal(source.SectorCount, probe.SectorCount);
        Assert.Equal(GameId.Compute(source), probe.GameId);
        Assert.True(DiscImageFactory.TryProbe(zipPath, out DiscProbeInfo factoryProbe));
        Assert.Equal(probe, factoryProbe);
    }

    [Fact]
    public void ZipCueBin_ProbeMatchesTheOpenedImage()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "disc.zip");
        CreateZip(
            zipPath,
            ("game.bin", BuildBin()),
            ("game.cue", Encoding.UTF8.GetBytes(CueText())));

        using IDiscSource source = DiscImageFactory.Open(zipPath);
        DiscProbeInfo probe = ArchiveDiscImage.Probe(zipPath);

        Assert.Equal(source.SectorCount, probe.SectorCount);
        Assert.Equal(GameId.Compute(source), probe.GameId);
    }

    [Fact]
    public void Probe_DoesNotReadTheWholeImageEntry()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "disc.zip");
        CreateZip(zipPath, ("game.bin", BuildBin()));

        // Declare 2,000 sectors while the entry still holds four. Probing only needs the
        // first two, but a full open must try to read the declared size and fail.
        PatchZipEntryUncompressedSize(zipPath, "game.bin", 2352L * 2000);

        DiscProbeInfo probe = ArchiveDiscImage.Probe(zipPath);
        Assert.Equal(2000, probe.SectorCount);
        Assert.NotEmpty(probe.GameId);
        Assert.Throws<DiscImageException>(() => DiscImageFactory.Open(zipPath));
    }

    [Fact]
    public void TryProbe_ReturnsFalseForANonArchiveImage()
    {
        using var temp = new TempDirectory();
        var isoPath = Path.Combine(temp.Path, "disc.iso");
        File.WriteAllBytes(isoPath, BuildIso(4));

        Assert.False(DiscImageFactory.TryProbe(isoPath, out _));
    }

    [Fact]
    public void SevenZipCueBin_ReadsDataAndAudioTracks()
    {
        var archivePath = Path.Combine(AppContext.BaseDirectory, "TestData", "archive-cue.7z");
        using IDiscSource source = DiscImageFactory.Open(archivePath);
        var tracked = Assert.IsAssignableFrom<ITrackedDiscSource>(source);
        Assert.Equal(4, tracked.SectorCount);
        Assert.Equal(2, tracked.Tracks.Count);
        Assert.Equal(DiscTrackKind.Data, tracked.Tracks[0].Kind);
        Assert.Equal(DiscTrackKind.Audio, tracked.Tracks[1].Kind);

        byte[] bin = BuildBin();
        var data = new byte[2352];
        for (var lba = 0; lba < 2; lba++)
        {
            tracked.ReadTrackSector(lba, data);
            Assert.Equal(
                bin.AsSpan(lba * 2352, 2352).ToArray(),
                data);
        }

        var audio = new byte[2352];
        for (var lba = 2; lba < 4; lba++)
        {
            tracked.ReadTrackSector(lba, audio);
            Assert.Equal(
                bin.AsSpan(lba * 2352, 2352).ToArray(),
                audio);
        }

        DiscProbeInfo probe = ArchiveDiscImage.Probe(archivePath);
        Assert.Equal(tracked.SectorCount, probe.SectorCount);
        Assert.Equal(GameId.Compute(tracked), probe.GameId);
    }

    [Fact]
    public void ZipCueInASubfolder_ResolvesTheRelativeBin()
    {
        using var temp = new TempDirectory();
        byte[] bin = BuildBin();
        var zipPath = Path.Combine(temp.Path, "nested.zip");
        CreateZip(
            zipPath,
            ("discs/game.bin", bin),
            ("discs/game.cue", Encoding.UTF8.GetBytes(CueText())));

        using IDiscSource source = DiscImageFactory.Open(zipPath);
        var tracked = Assert.IsAssignableFrom<ITrackedDiscSource>(source);
        Assert.Equal(4, tracked.SectorCount);
        var sector = new byte[2352];
        tracked.ReadTrackSector(0, sector);
        Assert.Equal(bin.AsSpan(0, 2352).ToArray(), sector);
    }

    [Fact]
    public void Archive_RejectsMultipleImages()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "multi.zip");
        CreateZip(
            zipPath,
            ("a.iso", BuildIso(2)),
            ("b.iso", BuildIso(2)));

        DiscImageException exception = Assert.Throws<DiscImageException>(
            () => DiscImageFactory.Open(zipPath));
        Assert.Contains("multiple images", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Archive_RejectsChdWithExtractionGuidance()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "chd.zip");
        CreateZip(zipPath, ("disc.chd", [1, 2, 3, 4]));

        DiscImageException exception = Assert.Throws<DiscImageException>(
            () => DiscImageFactory.Open(zipPath));
        Assert.Contains("must be extracted", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ZipCueBin_AcceptsUtf8Bom()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "bom.zip");
        byte[] cue = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(CueText())).ToArray();
        CreateZip(
            zipPath,
            ("game.bin", BuildBin()),
            ("game.cue", cue));

        using IDiscSource source = DiscImageFactory.Open(zipPath);

        Assert.Equal(4, source.SectorCount);
    }

    [Fact]
    public void ArchiveCue_ProbeRejectsAudioOnlyAndAudioAtTheGameIdSectors()
    {
        using var temp = new TempDirectory();
        string audioOnly = Path.Combine(temp.Path, "audio.zip");
        CreateZip(
            audioOnly,
            ("game.bin", BuildBin()),
            (
                "game.cue",
                Encoding.UTF8.GetBytes(
                    "FILE \"game.bin\" BINARY\n"
                    + "  TRACK 01 AUDIO\n"
                    + "    INDEX 01 00:00:00\n")
            ));
        Assert.Throws<DiscImageException>(() => ArchiveDiscImage.Probe(audioOnly));

        string mixed = Path.Combine(temp.Path, "mixed.zip");
        CreateZip(
            mixed,
            ("game.bin", BuildBin()),
            (
                "game.cue",
                Encoding.UTF8.GetBytes(
                    "FILE \"game.bin\" BINARY\n"
                    + "  TRACK 01 MODE1/2352\n"
                    + "    INDEX 01 00:00:00\n"
                    + "  TRACK 02 AUDIO\n"
                    + "    INDEX 01 00:00:01\n")
            ));
        Assert.Throws<DiscImageException>(() => ArchiveDiscImage.Probe(mixed));
    }

    [Fact]
    public void ArchiveCue_RejectsPregapWithAnActionableMessage()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "pregap.zip");
        CreateZip(
            zipPath,
            ("game.bin", BuildBin()),
            ("game.cue", Encoding.UTF8.GetBytes(CueText() + "  PREGAP 00:02:00\n")));

        DiscImageException exception = Assert.Throws<DiscImageException>(
            () => DiscImageFactory.Open(zipPath));
        Assert.Contains("PREGAP", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("extract", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EncryptedArchive_ReportsAnActionableError()
    {
        var archivePath = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "archive-encrypted.7z");

        DiscImageException exception = Assert.Throws<DiscImageException>(
            () => DiscImageFactory.Open(archivePath));
        Assert.Contains("encrypted", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CorruptArchiveDirectory_ReportsADiscImageError()
    {
        var archivePath = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "archive-corrupt-directory.zip");

        // SharpCompress 1.0.0 throws IndexOutOfRangeException while enumerating this
        // central directory (upstream issue #772). The storage layer must translate it
        // so the library scanner and shell never see a raw parser failure.
        DiscImageException exception = Assert.Throws<DiscImageException>(
            () => DiscImageFactory.Open(archivePath));
        Assert.Contains("Archive", exception.Message, StringComparison.Ordinal);
        Assert.Contains("unreadable directory", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.IsType<IndexOutOfRangeException>(exception.InnerException);
    }

    [Fact]
    public void Archive_IgnoresUnrelatedEntries()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "readme.zip");
        CreateZip(
            zipPath,
            ("readme.txt", "not a disc"u8.ToArray()),
            ("disc.iso", BuildIso(4)));

        using IDiscSource source = DiscImageFactory.Open(zipPath);
        Assert.Equal(4, source.SectorCount);
    }

    private static string CueText()
    {
        return "FILE \"game.bin\" BINARY\n"
            + "  TRACK 01 MODE1/2352\n"
            + "    INDEX 01 00:00:00\n"
            + "  TRACK 02 AUDIO\n"
            + "    INDEX 01 00:00:02\n";
    }

    private static byte[] BuildIso(int sectorCount)
    {
        var iso = new byte[sectorCount * IsoImage.SectorBytes];
        for (var lba = 0; lba < sectorCount; lba++)
        {
            for (var i = 0; i < IsoImage.SectorBytes; i++)
            {
                iso[(lba * IsoImage.SectorBytes) + i] = (byte)(((lba * 31) + i) % 251);
            }
        }

        return iso;
    }

    private static byte[] BuildBin()
    {
        var bin = new byte[2352 * 4];
        for (var sector = 0; sector < 4; sector++)
        {
            var offset = sector * 2352;
            if (sector < 2)
            {
                bin[offset] = 0x00;
                for (var i = 1; i <= 10; i++)
                {
                    bin[offset + i] = 0xFF;
                }

                bin[offset + 11] = 0x00;
                bin[offset + 15] = 1;
                for (var i = 0; i < 2048; i++)
                {
                    bin[offset + 16 + i] = (byte)(((sector * 31) + i) % 251);
                }
            }
            else
            {
                for (var i = 0; i < 2352; i++)
                {
                    bin[offset + i] = (byte)(((sector * 47) + i) % 251);
                }
            }
        }

        return bin;
    }

    private static void CreateZip(string path, params (string Name, byte[] Bytes)[] entries)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((var name, byte[] bytes) in entries)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using Stream stream = entry.Open();
            stream.Write(bytes);
        }
    }

    private static void PatchZipEntryUncompressedSize(string path, string entryName, long size)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var patched = false;
        for (var index = 0; index + 46 <= bytes.Length; index++)
        {
            bool local = bytes[index] == (byte)'P'
                && bytes[index + 1] == (byte)'K'
                && bytes[index + 2] == 3
                && bytes[index + 3] == 4;
            bool central = bytes[index] == (byte)'P'
                && bytes[index + 1] == (byte)'K'
                && bytes[index + 2] == 1
                && bytes[index + 3] == 2;
            if (!local && !central)
            {
                continue;
            }

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(
                bytes.AsSpan(index + (local ? 26 : 28), 2));
            int nameOffset = index + (local ? 30 : 46);
            if (nameOffset + nameLength > bytes.Length)
            {
                continue;
            }

            string name = Encoding.UTF8.GetString(bytes, nameOffset, nameLength);
            if (!string.Equals(name, entryName, StringComparison.Ordinal))
            {
                continue;
            }

            // Local headers store the uncompressed size at +22, central headers at +24.
            int sizeOffset = index + (local ? 22 : 24);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(sizeOffset, 4), (uint)size);
            patched = true;
        }

        if (!patched)
        {
            throw new InvalidOperationException($"ZIP entry '{entryName}' was not found.");
        }

        File.WriteAllBytes(path, bytes);
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fivedo-archive-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
