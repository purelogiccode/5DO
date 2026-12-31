using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.Storage;

namespace FiveDo.Tests.M2;

public sealed class M2TotalViceRegionalTests
{
    private const string ParentZip = @"G:\MAME\MAME Roms\totlvice.zip";
    private const string AabZip = @"G:\MAME\MAME Roms\totlvica.zip";
    private const string JadZip = @"G:\MAME\MAME Roms\totlvicj.zip";
    private const string UacZip = @"G:\MAME\MAME Roms\totlvicu.zip";
    private const string AabChd = @"G:\MAME\MAME CHDs\totlvice\639aab01.chd";
    private const string JadChd = @"G:\MAME\MAME CHDs\totlvice\639jad01.chd";
    private const string UacChd = @"G:\MAME\MAME CHDs\totlvice\639uac01.chd";
    private const string AacCue = @"J:\3DO_M2\Total Vice AAC.cue";
    private const string AacBin = @"J:\3DO_M2\Total Vice AAC.bin";
    private const string EacCue = @"J:\3DO_M2\Total Vice EAC.cue";
    private const string EacBin = @"J:\3DO_M2\Total Vice EAC.bin";

    [Fact]
    public void TotalViceRegionalSetsStopAtSharedGreenCheckpointAndSaveStateResumes()
    {
        if (!File.Exists(ParentZip))
        {
            return;
        }

        byte[]? parentEeprom = TryReadZipEntry(ParentZip, "93c46.7k");
        if (parentEeprom is null)
        {
            return;
        }

        VerifyRegion("AAB", AabZip, AabChd, parentEeprom);
        VerifyRegion("JAD", JadZip, JadChd, parentEeprom);
        VerifyRegion("UAC", UacZip, UacChd, parentEeprom);
        VerifyRegion("AAC", ParentZip, AacCue, parentEeprom, AacBin);
        VerifyRegion("EAC", ParentZip, EacCue, parentEeprom, EacBin);
    }

    private static void VerifyRegion(
        string name,
        string romZip,
        string discPath,
        byte[] eepromImage,
        string? requiredImagePath = null)
    {
        if (!File.Exists(romZip)
            || !File.Exists(discPath)
            || (requiredImagePath is not null && !File.Exists(requiredImagePath)))
        {
            return;
        }

        byte[]? bootRom = TryReadZipEntry(romZip, "623b01.8q");
        byte[]? ymzRom = TryReadZipEntry(romZip, "639jaa02.bin");
        if (bootRom is null || ymzRom is null)
        {
            return;
        }

        using ITrackedDiscSource disc = OpenDisc(discPath);
        var machine = new M2Machine(
            M2BoardConfig.CreateTotalVice(),
            bootRom,
            eepromImage,
            default,
            disc,
            ymzRom);
        var checkpoints = new Dictionary<ulong, uint>();
        byte[]? savedState = null;
        uint savedFrameHash = 0;
        const ulong saveMs = 5_000;
        const ulong endMs = 10_000;
        for (ulong ms = 0; ms < endMs; ms++)
        {
            machine.RunMilliseconds(1);
            ulong now = ms + 1;
            if (now == saveMs)
            {
                savedState = SaveStateBytes(machine);
                savedFrameHash = ComputeFrameHash(machine);
            }

            if (now == 1_000 || now == saveMs || now == endMs)
            {
                checkpoints[now] = ComputeFrameHash(machine);
            }
        }

        Assert.NotNull(savedState);
        uint finalFrameHash = ComputeFrameHash(machine);
        Assert.True(checkpoints[1_000] == 0x3B7A_7641u, $"{name} 1 s frame hash mismatch.");
        Assert.True(checkpoints[saveMs] == 0xF14A_B995u, $"{name} 5 s frame hash mismatch.");
        Assert.True(checkpoints[endMs] == 0xF14A_B995u, $"{name} 10 s frame hash mismatch.");
        Assert.True(finalFrameHash == checkpoints[endMs], $"{name} final frame hash mismatch.");

        using ITrackedDiscSource restoredDisc = OpenDisc(discPath);
        var restored = new M2Machine(
            M2BoardConfig.CreateTotalVice(),
            bootRom,
            eepromImage,
            default,
            restoredDisc,
            ymzRom);
        restored.LoadState(new StateReader(savedState));
        Assert.True(ComputeFrameHash(restored) == savedFrameHash, $"{name} saved frame hash mismatch.");
        for (ulong ms = saveMs; ms < endMs; ms++)
        {
            restored.RunMilliseconds(1);
        }

        Assert.True(ComputeFrameHash(restored) == finalFrameHash, $"{name} restored frame hash mismatch.");
        Assert.True(SaveStateBytes(restored).AsSpan().SequenceEqual(SaveStateBytes(machine)),
            $"{name} restored state mismatch.");
    }

    private static ITrackedDiscSource OpenDisc(string path)
    {
        return (ITrackedDiscSource)DiscImageFactory.Open(path, chdReadAheadHunks: 2);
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
}
