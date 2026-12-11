using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

/// <summary>Covers SYS-30 IPS/BPS application and source immutability.</summary>
public sealed class DiscPatchTests
{
    [Fact]
    public void Ips_AppliesLiteralAndRunRecords()
    {
        byte[] source = new byte[16];
        var patch = new List<byte>();
        patch.AddRange("PATCH"u8.ToArray());
        AddIpsRecord(patch, offset: 2, [1, 2, 3]);
        AddIpsRun(patch, offset: 8, length: 4, value: 0xAA);
        AddIpsEnd(patch);

        byte[] target = DiscPatch.ApplyToBytes(source, patch.ToArray());

        Assert.Equal(16, target.Length);
        Assert.Equal(0, target[0]);
        Assert.Equal(1, target[2]);
        Assert.Equal(2, target[3]);
        Assert.Equal(3, target[4]);
        Assert.Equal(0xAA, target[8]);
        Assert.Equal(0xAA, target[11]);
        Assert.Equal(0, target[12]);
    }

    [Fact]
    public void Ips_ExtendsTheImageAndLeavesAGapZeroed()
    {
        byte[] source = [1, 2, 3, 4];
        var patch = new List<byte>();
        patch.AddRange("PATCH"u8.ToArray());
        AddIpsRecord(patch, offset: 6, [9, 10]);
        AddIpsEnd(patch);

        byte[] target = DiscPatch.ApplyToBytes(source, patch.ToArray());

        Assert.Equal(8, target.Length);
        Assert.Equal([1, 2, 3, 4, 0, 0, 9, 10], target);
    }

    [Fact]
    public void Ips_RejectsTruncatedRecords()
    {
        byte[] source = new byte[4];
        var patch = new List<byte>();
        patch.AddRange("PATCH"u8.ToArray());
        patch.AddRange([0, 0, 2, 0, 5, 1]);

        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(source, patch.ToArray()));
        Assert.Contains("truncated", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Bps_AppliesSourceReadLiteralAndSourceCopy()
    {
        byte[] source = "ABCDEFGH"u8.ToArray();
        var actions = new List<byte>();
        AddBpsAction(actions, command: 0, length: 4); // SourceRead: ABCD
        AddBpsAction(actions, command: 1, length: 1); // TargetRead: X
        actions.Add((byte)'X');
        AddBpsAction(actions, command: 2, length: 3); // SourceCopy from CDE
        AddBpsSigned(actions, 2);
        byte[] patch = BuildBps(source, "ABCDXCDE"u8.ToArray(), actions);

        byte[] target = DiscPatch.ApplyToBytes(source, patch);

        Assert.Equal("ABCDXCDE"u8.ToArray(), target);
    }

    [Fact]
    public void Bps_AppliesOverlappingTargetCopy()
    {
        byte[] source = "ABCD"u8.ToArray();
        var actions = new List<byte>();
        AddBpsAction(actions, command: 0, length: 4); // SourceRead: ABCD
        AddBpsAction(actions, command: 3, length: 4); // TargetCopy from the start
        AddBpsSigned(actions, 0);
        byte[] patch = BuildBps(source, "ABCDABCD"u8.ToArray(), actions);

        byte[] target = DiscPatch.ApplyToBytes(source, patch);

        Assert.Equal("ABCDABCD"u8.ToArray(), target);
    }

    [Fact]
    public void Bps_RejectsSourceSizeMismatch()
    {
        byte[] source = "ABCD"u8.ToArray();
        var actions = new List<byte>();
        AddBpsAction(actions, command: 0, length: 4);
        byte[] patch = BuildBps(source, source, actions);

        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes("ABC"u8.ToArray(), patch));
        Assert.Contains("source", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Bps_RejectsSourceCrcMismatch()
    {
        byte[] source = "ABCD"u8.ToArray();
        var actions = new List<byte>();
        AddBpsAction(actions, command: 0, length: 4);
        byte[] patch = BuildBps(source, source, actions, sourceCrc: 0x12345678);

        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ApplyToBytes(source, patch));
        Assert.Contains("CRC-32", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FileApply_WritesANewImageAndLeavesTheSourceUntouched()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-patch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "game.iso");
        var patchPath = Path.Combine(directory, "translation.ips");
        var outputPath = Path.Combine(directory, "game-patched.iso");
        try
        {
            byte[] source = [1, 2, 3, 4, 5, 6, 7, 8];
            File.WriteAllBytes(sourcePath, source);
            var patch = new List<byte>();
            patch.AddRange("PATCH"u8.ToArray());
            AddIpsRecord(patch, offset: 2, [0xAA, 0xBB]);
            AddIpsEnd(patch);
            File.WriteAllBytes(patchPath, patch.ToArray());

            DiscPatchResult result = DiscPatch.Apply(sourcePath, patchPath, outputPath);

            Assert.Equal(DiscPatchFormat.Ips, result.Format);
            Assert.Equal(8, result.SourceBytes);
            Assert.Equal(8, result.TargetBytes);
            Assert.Equal(source, File.ReadAllBytes(sourcePath));
            Assert.Equal([1, 2, 0xAA, 0xBB, 5, 6, 7, 8], File.ReadAllBytes(outputPath));
            Assert.Equal(64, result.SourceSha256.Length);
            Assert.Equal(64, result.TargetSha256.Length);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void FileApply_RejectsABadExpectedSourceHash()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-patch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "game.iso");
        var patchPath = Path.Combine(directory, "patch.ips");
        var outputPath = Path.Combine(directory, "out.iso");
        try
        {
            File.WriteAllBytes(sourcePath, new byte[16]);
            var patch = new List<byte>();
            patch.AddRange("PATCH"u8.ToArray());
            AddIpsRecord(patch, offset: 0, [1]);
            AddIpsEnd(patch);
            File.WriteAllBytes(patchPath, patch.ToArray());

            DiscPatchException exception = Assert.Throws<DiscPatchException>(
                () => DiscPatch.Apply(
                    sourcePath,
                    patchPath,
                    outputPath,
                    expectedSourceSha256: new string('0', 64)));
            Assert.Contains("source SHA-256", exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(outputPath));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void FileApply_RejectsWritingOverTheSource()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-patch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "game.iso");
        var patchPath = Path.Combine(directory, "patch.ips");
        try
        {
            File.WriteAllBytes(sourcePath, new byte[16]);
            var patch = new List<byte>();
            patch.AddRange("PATCH"u8.ToArray());
            AddIpsEnd(patch);
            File.WriteAllBytes(patchPath, patch.ToArray());

            Assert.Throws<ArgumentException>(
                () => DiscPatch.Apply(sourcePath, patchPath, sourcePath));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void ValidateImagePath_RejectsCueContainers()
    {
        DiscPatchException exception = Assert.Throws<DiscPatchException>(
            () => DiscPatch.ValidateImagePath("game.cue"));
        Assert.Contains("ISO, BIN, and IMG", exception.Message, StringComparison.Ordinal);
    }

    private static void AddIpsRecord(List<byte> patch, int offset, byte[] data)
    {
        patch.Add((byte)(offset >> 16));
        patch.Add((byte)(offset >> 8));
        patch.Add((byte)offset);
        patch.Add((byte)(data.Length >> 8));
        patch.Add((byte)data.Length);
        patch.AddRange(data);
    }

    private static void AddIpsRun(List<byte> patch, int offset, int length, byte value)
    {
        patch.Add((byte)(offset >> 16));
        patch.Add((byte)(offset >> 8));
        patch.Add((byte)offset);
        patch.Add(0);
        patch.Add(0);
        patch.Add((byte)(length >> 8));
        patch.Add((byte)length);
        patch.Add(value);
    }

    private static void AddIpsEnd(List<byte> patch)
    {
        patch.Add(0x45);
        patch.Add(0x4F);
        patch.Add(0x46);
    }

    private static byte[] BuildBps(
        byte[] source,
        byte[] target,
        List<byte> actions,
        uint? sourceCrc = null)
    {
        var patch = new List<byte>();
        patch.AddRange("BPS1"u8.ToArray());
        AddBpsNumber(patch, source.Length);
        AddBpsNumber(patch, target.Length);
        AddBpsNumber(patch, 0);
        patch.AddRange(actions);
        AddUInt32(patch, sourceCrc ?? Crc32(source));
        AddUInt32(patch, Crc32(target));
        AddUInt32(patch, Crc32(patch.ToArray()));
        return patch.ToArray();
    }

    private static void AddBpsAction(List<byte> actions, int command, int length)
    {
        if (length is >= 1 and <= 64)
        {
            actions.Add((byte)(((length - 1) << 2) | command));
            if (length == 64)
            {
                AddBpsNumber(actions, length);
            }

            return;
        }

        actions.Add((byte)(0xFC | command));
        AddBpsNumber(actions, length);
    }

    private static void AddBpsSigned(List<byte> actions, int value)
    {
        long encoded = ((long)Math.Abs(value) << 1) | (value < 0 ? 1L : 0L);
        AddBpsNumber(actions, encoded);
    }

    private static void AddBpsNumber(List<byte> data, long value)
    {
        while (true)
        {
            var current = (byte)(value & 0x7F);
            value >>= 7;
            if (value == 0)
            {
                data.Add((byte)(current | 0x80));
                return;
            }

            data.Add(current);
            value--;
        }
    }

    private static void AddUInt32(List<byte> data, uint value)
    {
        data.Add((byte)value);
        data.Add((byte)(value >> 8));
        data.Add((byte)(value >> 16));
        data.Add((byte)(value >> 24));
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }
}
