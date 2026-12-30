using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2BattleTrystMpegTests
{
    private const string BattleTrystRomZip = @"G:\MAME\MAME Roms\btltryst.zip";
    private const string BattleTrystChd = @"G:\MAME\MAME CHDs\btltryst\636jac02.chd";
    private const ulong SaveMs = 15_600;
    private const ulong EndMs = 16_500;

    [Fact]
    public void BattleTryst_DecodesMpegFmvAndSaveStateResumesPictures()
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
        for (ulong ms = 0; ms < SaveMs; ms++)
        {
            machine.RunMilliseconds(1);
        }

        Assert.Null(machine.Mpeg.LastDecodeError);
        ulong savedPictureCount = machine.Mpeg.PictureCount;
        Assert.True(savedPictureCount > 0);
        (uint savedFrameHash, int savedNonBlack) = AnalyzeVisibleFrame(machine);
        Assert.Equal(0x6758_F90Eu, savedFrameHash);
        Assert.Equal(106_450, savedNonBlack);
        byte[] savedState = SaveStateBytes(machine);
        for (ulong ms = SaveMs; ms < EndMs; ms++)
        {
            machine.RunMilliseconds(1);
        }

        Assert.Null(machine.Mpeg.LastDecodeError);
        ulong finalPictureCount = machine.Mpeg.PictureCount;
        Assert.True(finalPictureCount > savedPictureCount);
        (uint finalFrameHash, int finalNonBlack) = AnalyzeVisibleFrame(machine);
        Assert.Equal(0xC0AA_F000u, finalFrameHash);
        Assert.Equal(106_258, finalNonBlack);
        Assert.NotEqual(savedFrameHash, finalFrameHash);
        byte[] finalState = SaveStateBytes(machine);

        using ITrackedDiscSource restoredDisc = OpenDisc(BattleTrystChd);
        var restored = new M2Machine(
            M2BoardConfig.CreateBattleTryst(),
            bootRom,
            eepromImage,
            timekeeperImage,
            restoredDisc);
        restored.LoadState(new StateReader(savedState));
        Assert.Equal(savedPictureCount, restored.Mpeg.PictureCount);
        (uint restoredSavedHash, int restoredSavedNonBlack) = AnalyzeVisibleFrame(restored);
        Assert.Equal(savedFrameHash, restoredSavedHash);
        Assert.Equal(savedNonBlack, restoredSavedNonBlack);
        for (ulong ms = SaveMs; ms < EndMs; ms++)
        {
            restored.RunMilliseconds(1);
        }

        Assert.Null(restored.Mpeg.LastDecodeError);
        Assert.Equal(finalPictureCount, restored.Mpeg.PictureCount);
        (uint restoredFinalHash, int restoredFinalNonBlack) = AnalyzeVisibleFrame(restored);
        Assert.Equal(finalFrameHash, restoredFinalHash);
        Assert.Equal(finalNonBlack, restoredFinalNonBlack);
        Assert.Equal(finalState, SaveStateBytes(restored));
    }

    private static (uint Hash, int NonBlack) AnalyzeVisibleFrame(M2Machine machine)
    {
        M2RawFrame frame = machine.Vdu.RenderFrame(0);
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.Pixels.Span);
        uint hash = 2_166_136_261u;
        int nonBlack = 0;
        for (int y = 0; y < crop.Height; y++)
        {
            int row = (crop.Y + y) * frame.Width + crop.X;
            for (int x = 0; x < crop.Width; x++)
            {
                uint pixel = pixels[row + x];
                if (pixel != 0xFF00_0000u)
                {
                    nonBlack++;
                }

                hash = unchecked((hash ^ pixel) * 16_777_619u);
            }
        }

        return (hash, nonBlack);
    }

    private static ITrackedDiscSource OpenDisc(string path)
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(path, chdReadAheadHunks: 2);
    }

    private static byte[] SaveStateBytes(M2Machine machine)
    {
        var writer = new StateWriter(32 * 1024 * 1024);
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
}
