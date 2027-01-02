using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

/// <summary>Covers UX-51 in-memory game patch documents and the sparse overlay.</summary>
public sealed class GamePatchTests
{
    private const int SectorBytes = 2048;
    private const int SectorCount = 24;

    [Fact]
    public void PrefetchedIso_SupportsAndAppliesInMemoryPatch()
    {
        string directory = CreateDirectory();
        try
        {
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            var source = new PrefetchingDiscSource(new IsoImage(sourcePath), ahead: 2, capacity: 4);
            Assert.True(DiscPatch.SupportsInMemoryPatch(source));
            byte[] patch = BuildIps((17, new byte[] { 0xDE, 0xAD }));

            DiscPatchOverlayResult result = DiscPatch.ApplyOverlay(source, patch);

            using (result.Disc)
            {
                byte[] actual = ReadAllSectors(result.Disc);
                Assert.Equal(0xDE, actual[17]);
                Assert.Equal(0xAD, actual[18]);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Resolve_PerGameEntryOverridesGlobalDuplicateAndGlobalTargetLoadsOnce()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            string patchPath = Path.Combine(directory, "shared.ips");
            File.WriteAllBytes(patchPath, BuildIps((10, new byte[] { 1 })));
            GamePatchEntry global = GamePatchStore.Import(
                patchRoot,
                patchPath,
                gameId: null,
                new GamePatchImportOptions { Enabled = true });
            GamePatchDocument perGame = GamePatchDocument.Create("ABC123");
            perGame.Patches.Add(global.Clone());
            GamePatchStore.Save(patchRoot, perGame);

            GamePatchResolution resolved = GamePatchStore.Resolve(patchRoot, "ABC123", verifyFiles: true);
            GamePatchEntry entry = Assert.Single(resolved.Entries);
            Assert.Equal("game", entry.Origin);
            Assert.True(resolved.IsValid);

            GamePatchResolution globalResolved = GamePatchStore.Resolve(patchRoot, "global", verifyFiles: true);
            Assert.Single(globalResolved.Entries);
            Assert.True(globalResolved.IsValid);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Verify_ReturnsAnErrorForAnEntryWithNoFile()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            var entry = new GamePatchEntry
            {
                Id = "missing-file",
                Name = "Missing file",
                File = string.Empty,
                Format = DiscPatchFormat.Ips,
                Sha256 = new string('a', 64),
                Enabled = true,
            };
            GamePatchVerification verification = GamePatchStore.Verify(patchRoot, entry);
            Assert.False(verification.Exists);
            Assert.False(verification.HashMatches);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void IpsOverlay_AppliesOnlyChangedBytesAndLeavesTheSourceUntouched()
    {
        string directory = CreateDirectory();
        try
        {
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            string before = HashFile(sourcePath);
            byte[] patch = BuildIps(
                (offset: 17, data: new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }),
                (offset: 4100, data: new byte[] { 1, 2, 3 }));
            string patchPath = Path.Combine(directory, "translation.ips");
            File.WriteAllBytes(patchPath, patch);

            GamePatchEntry entry = GamePatchStore.Import(
                Path.Combine(directory, "patches"),
                patchPath,
                "ABC123",
                new GamePatchImportOptions
                {
                    Name = "Translation",
                    Enabled = true,
                });
            GamePatchResolution resolution = GamePatchStore.Resolve(
                Path.Combine(directory, "patches"),
                "ABC123",
                verifyFiles: true);
            Assert.True(resolution.IsValid);
            Assert.Single(resolution.EnabledEntries);

            using var clean = new IsoImage(sourcePath);
            GamePatchApplyResult applied = GamePatchSet.Apply(
                clean,
                Path.Combine(directory, "patches"),
                resolution.Entries)
                ?? throw new InvalidOperationException("The patch was not applied.");
            using (applied.Disc)
            {
                Assert.Equal(SectorCount, applied.Disc.SectorCount);
                Assert.Equal(entry.Sha256, applied.Applied[0].Entry.Sha256);
                Assert.NotEmpty(applied.PatchSetHash);
                byte[] actual = ReadAllSectors(applied.Disc);
                byte[] expected = (byte[])sourceBytes.Clone();
                new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }.CopyTo(expected, 17);
                new byte[] { 1, 2, 3 }.CopyTo(expected, 4100);
                Assert.Equal(expected, actual);
            }

            Assert.Equal(before, HashFile(sourcePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BpsOverlay_SupportsSourceCopiesLiteralsAndTargetGrowth()
    {
        string directory = CreateDirectory();
        try
        {
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            var targetBytes = new byte[sourceBytes.Length + SectorBytes];
            sourceBytes.CopyTo(targetBytes, 0);
            targetBytes[100] ^= 0x55;
            targetBytes[9000] ^= 0xAA;
            for (var i = 0; i < SectorBytes; i++)
            {
                targetBytes[sourceBytes.Length + i] = (byte)(i * 7);
            }

            byte[] patch = BuildBps(sourceBytes, targetBytes);
            string patchPath = Path.Combine(directory, "fix.bps");
            File.WriteAllBytes(patchPath, patch);
            string patchRoot = Path.Combine(directory, "patches");
            _ = GamePatchStore.Import(
                patchRoot,
                patchPath,
                "ABC123",
                new GamePatchImportOptions { Enabled = true });
            GamePatchResolution resolution = GamePatchStore.Resolve(patchRoot, "ABC123", verifyFiles: true);

            using var clean = new IsoImage(sourcePath);
            GamePatchApplyResult applied = GamePatchSet.Apply(clean, patchRoot, resolution.Entries)
                ?? throw new InvalidOperationException("The patch was not applied.");
            using (applied.Disc)
            {
                Assert.Equal(SectorCount + 1, applied.Disc.SectorCount);
                Assert.Equal(targetBytes, ReadAllSectors(applied.Disc));
                Assert.Equal(
                    Convert.ToHexStringLower(SHA256.HashData(targetBytes)),
                    applied.Applied[0].Result.TargetSha256);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void VcdiffOverlay_AppliesLiteralWindowsWithoutWritingAnImage()
    {
        string directory = CreateDirectory();
        try
        {
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            var targetBytes = new byte[sourceBytes.Length];
            for (var i = 0; i < targetBytes.Length; i++)
            {
                targetBytes[i] = (byte)(sourceBytes[i] ^ 0xA5);
            }

            string patchPath = Path.Combine(directory, "fix.xdelta3");
            File.WriteAllBytes(patchPath, BuildVcdiff(targetBytes));
            string patchRoot = Path.Combine(directory, "patches");
            _ = GamePatchStore.Import(
                patchRoot,
                patchPath,
                "ABC123",
                new GamePatchImportOptions { Enabled = true });
            GamePatchResolution resolution = GamePatchStore.Resolve(patchRoot, "ABC123", verifyFiles: true);

            using var clean = new IsoImage(sourcePath);
            GamePatchApplyResult? applied = GamePatchSet.Apply(clean, patchRoot, resolution.Entries);
            Assert.NotNull(applied);
            using (applied.Disc)
            {
                Assert.Equal(targetBytes, ReadAllSectors(applied.Disc));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void VcdiffOverlay_TruncatesWhenTheTargetIsSmallerThanTheSource()
    {
        string directory = CreateDirectory();
        try
        {
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            var targetBytes = new byte[SectorBytes * 2];
            for (var i = 0; i < targetBytes.Length; i++)
            {
                targetBytes[i] = (byte)(i * 13);
            }

            string patchPath = Path.Combine(directory, "shrink.xdelta3");
            File.WriteAllBytes(patchPath, BuildVcdiff(targetBytes));
            string patchRoot = Path.Combine(directory, "patches");
            _ = GamePatchStore.Import(
                patchRoot,
                patchPath,
                "ABC123",
                new GamePatchImportOptions { Enabled = true });
            GamePatchResolution resolution = GamePatchStore.Resolve(patchRoot, "ABC123", verifyFiles: true);

            using var clean = new IsoImage(sourcePath);
            GamePatchApplyResult? applied = GamePatchSet.Apply(clean, patchRoot, resolution.Entries);

            Assert.NotNull(applied);
            using (applied.Disc)
            {
                Assert.Equal(2, applied.Disc.SectorCount);
                Assert.Equal(targetBytes, ReadAllSectors(applied.Disc));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void AdHocPatchFiles_ApplyInOrderAndProduceASetHash()
    {
        string directory = CreateDirectory();
        try
        {
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            string first = Path.Combine(directory, "first.ips");
            string second = Path.Combine(directory, "second.ips");
            File.WriteAllBytes(first, BuildIps((30, new byte[] { 1, 2 })));
            File.WriteAllBytes(second, BuildIps((31, new byte[] { 3, 4 })));
            string before = HashFile(sourcePath);

            using var clean = new IsoImage(sourcePath);
            GamePatchApplyResult applied = GamePatchSet.ApplyFiles(clean, [first, second]);
            using (applied.Disc)
            {
                byte[] actual = ReadAllSectors(applied.Disc);
                Assert.Equal([1, 3, 4], actual[30..33]);
                Assert.Equal(2, applied.Applied.Count);
                Assert.NotEmpty(applied.PatchSetHash);
            }

            Assert.Equal(before, HashFile(sourcePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DisabledEntries_DoNotApplyAndAreExcludedFromTheSetHash()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            byte[] sourceBytes = BuildSource();
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, sourceBytes);
            string patchPath = Path.Combine(directory, "fix.ips");
            File.WriteAllBytes(patchPath, BuildIps((100, new byte[] { 9, 9, 9, 9 })));
            GamePatchEntry entry = GamePatchStore.Import(patchRoot, patchPath, "ABC123");
            Assert.False(entry.Enabled);
            Assert.Empty(GamePatchStore.ComputeSetHash([entry]));

            Assert.True(GamePatchStore.SetEnabled(patchRoot, "ABC123", entry.Id, enabled: true));
            GamePatchResolution enabled = GamePatchStore.Resolve(patchRoot, "ABC123");
            Assert.Single(enabled.EnabledEntries);
            Assert.NotEmpty(GamePatchStore.ComputeSetHash(enabled.Entries));

            Assert.True(GamePatchStore.SetEnabled(patchRoot, "ABC123", entry.Id, enabled: false));
            using var clean = new IsoImage(sourcePath);
            Assert.Null(GamePatchSet.Apply(clean, patchRoot, GamePatchStore.Resolve(patchRoot, "ABC123").Entries));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Resolve_OrdersByOrderThenIdAndReportsHashChainsAndDuplicates()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            Directory.CreateDirectory(patchRoot);
            string first = Path.Combine(directory, "first.ips");
            string second = Path.Combine(directory, "second.ips");
            File.WriteAllBytes(first, BuildIps((10, new byte[] { 1 })));
            File.WriteAllBytes(second, BuildIps((20, new byte[] { 2 })));
            var document = GamePatchDocument.Create("ABC123");
            document.Patches.Add(new GamePatchEntry
            {
                Id = "second",
                Name = "Second",
                File = "first.ips",
                Format = DiscPatchFormat.Ips,
                Sha256 = HashFile(first),
                Enabled = true,
                Order = 20,
                SourceSha256 = new string('b', 64),
            });
            document.Patches.Add(new GamePatchEntry
            {
                Id = "first",
                Name = "First",
                File = "second.ips",
                Format = DiscPatchFormat.Ips,
                Sha256 = HashFile(second),
                Enabled = true,
                Order = 10,
                TargetSha256 = new string('a', 64),
            });
            document.Patches.Add(new GamePatchEntry
            {
                Id = "duplicate",
                Name = "Duplicate",
                File = "second.ips",
                Format = DiscPatchFormat.Ips,
                Sha256 = HashFile(second),
                Enabled = true,
                Order = 30,
            });
            GamePatchStore.Save(patchRoot, document);

            GamePatchResolution resolution = GamePatchStore.Resolve(patchRoot, "ABC123", verifyFiles: true);
            Assert.Equal(
                ["first", "second", "duplicate"],
                resolution.Entries.Select(entry => entry.Id).ToArray(),
                StringComparer.Ordinal);
            Assert.False(resolution.IsValid);
            Assert.Contains(resolution.Errors, error => error.Contains("source", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(resolution.Errors, error => error.Contains("twice", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(resolution.Warnings, warning => warning.Contains("order", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_ForcesDocumentGameIdToTheRequestedFileId()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            GamePatchDocument other = GamePatchDocument.Create("XYZ999");
            GamePatchStore.Save(patchRoot, other);
            File.Copy(
                GamePatchStore.ResolveDocumentPath(patchRoot, "XYZ999"),
                GamePatchStore.ResolveDocumentPath(patchRoot, "ABC123"));

            GamePatchDocument loaded = GamePatchStore.Load(patchRoot, "abc123");
            Assert.Equal("ABC123", loaded.GameId);

            GamePatchStore.Save(patchRoot, loaded);
            Assert.True(File.Exists(GamePatchStore.ResolveDocumentPath(patchRoot, "ABC123")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void UpdateEntry_PerGameOperationsDoNotMutateAGlobalEntry()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            string patchPath = Path.Combine(directory, "shared.ips");
            File.WriteAllBytes(patchPath, BuildIps((10, new byte[] { 1 })));
            GamePatchEntry global = GamePatchStore.Import(
                patchRoot,
                patchPath,
                gameId: null,
                new GamePatchImportOptions { Enabled = true });

            Assert.False(GamePatchStore.SetEnabled(patchRoot, "ABC123", global.Id, enabled: false));
            Assert.False(GamePatchStore.Remove(patchRoot, "ABC123", global.Id));
            GamePatchEntry stored = Assert.Single(GamePatchStore.Load(patchRoot, null).Patches);
            Assert.True(stored.Enabled);

            Assert.True(GamePatchStore.SetEnabled(patchRoot, string.Empty, global.Id, enabled: false, global: true));
            Assert.False(GamePatchStore.Load(patchRoot, null).Patches[0].Enabled);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Verify_DetectsAMissingOrModifiedPatchFile()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            string patchPath = Path.Combine(directory, "fix.ips");
            File.WriteAllBytes(patchPath, BuildIps((10, new byte[] { 1 })));
            GamePatchEntry entry = GamePatchStore.Import(patchRoot, patchPath, "ABC123");
            Assert.True(GamePatchStore.Verify(patchRoot, entry).HashMatches);

            string managed = GamePatchStore.ResolvePatchPath(patchRoot, entry);
            File.AppendAllText(managed, "x");
            GamePatchVerification modified = GamePatchStore.Verify(patchRoot, entry);
            Assert.True(modified.Exists);
            Assert.False(modified.HashMatches);

            File.Delete(managed);
            Assert.False(GamePatchStore.Verify(patchRoot, entry).Exists);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Scan_FindsPatchFilesByHeaderAndSkipsJson()
    {
        string directory = CreateDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "one.ips"), BuildIps((10, new byte[] { 1 })));
            File.WriteAllBytes(
                Path.Combine(directory, "renamed.bin"),
                BuildIps((20, new byte[] { 2 })));
            File.WriteAllText(Path.Combine(directory, "notes.json"), "{}");
            File.WriteAllText(Path.Combine(directory, "not-a-patch.txt"), "hello");

            IReadOnlyList<GamePatchScanItem> items = GamePatchStore.Scan(directory);
            Assert.Equal(2, items.Count);
            Assert.All(items, item => Assert.Equal(DiscPatchFormat.Ips, item.Format));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GlobalEntry_AppliesOnlyToTheNamedGames()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            string patchPath = Path.Combine(directory, "shared.ips");
            File.WriteAllBytes(patchPath, BuildIps((10, new byte[] { 1 })));
            GamePatchEntry entry = GamePatchStore.Import(
                patchRoot,
                patchPath,
                gameId: null,
                new GamePatchImportOptions
                {
                    Enabled = true,
                    Games = ["ABC123"],
                });
            Assert.EndsWith(
                "global.json",
                GamePatchStore.ResolveDocumentPath(patchRoot, null),
                StringComparison.Ordinal);
            Assert.True(entry.Enabled);
            Assert.Single(GamePatchStore.Resolve(patchRoot, "ABC123").EnabledEntries);
            Assert.Empty(GamePatchStore.Resolve(patchRoot, "DEF456").EnabledEntries);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Import_RejectsMalformedExpectedSha256()
    {
        string directory = CreateDirectory();
        try
        {
            string patchPath = Path.Combine(directory, "fix.ips");
            File.WriteAllBytes(patchPath, BuildIps((100, new byte[] { 1, 2 })));

            Assert.Throws<DiscPatchException>(() => GamePatchStore.Import(
                Path.Combine(directory, "patches"),
                patchPath,
                "ABC123",
                new GamePatchImportOptions { ExpectedSha256 = "not-a-sha" }));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Apply_FailureAfterFirstPatchLeavesTheSourceAlive()
    {
        string directory = CreateDirectory();
        try
        {
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, BuildSource());
            string patchRoot = Path.Combine(directory, "patches");
            string firstPath = Path.Combine(directory, "first.ips");
            string secondPath = Path.Combine(directory, "second.ips");
            File.WriteAllBytes(firstPath, BuildIps((30, new byte[] { 1 })));
            File.WriteAllBytes(secondPath, BuildIps((31, new byte[] { 2 })));
            GamePatchEntry first = GamePatchStore.Import(
                patchRoot,
                firstPath,
                "ABC123",
                new GamePatchImportOptions { Enabled = true, Order = 10 });
            GamePatchEntry second = GamePatchStore.Import(
                patchRoot,
                secondPath,
                "ABC123",
                new GamePatchImportOptions { Enabled = true, Order = 20 });
            second = second.Clone();
            second.SourceSha256 = new string('0', 64);

            using var source = new IsoImage(sourcePath);
            Assert.Throws<DiscPatchException>(() =>
                GamePatchSet.Apply(source, patchRoot, [first, second], verifyFiles: true));
            var sector = new byte[SectorBytes];
            source.ReadSector(0, sector);
            Assert.Equal(BuildSource().AsSpan(0, SectorBytes).ToArray(), sector);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-game-patches-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static byte[] BuildSource()
    {
        var data = new byte[SectorCount * SectorBytes];
        uint state = 0xC0FFEE01;
        for (var i = 0; i < data.Length; i++)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            data[i] = (byte)(state >> 24);
        }

        return data;
    }

    private static byte[] ReadAllSectors(PatchedDiscSource disc)
    {
        var data = new byte[disc.SectorCount * disc.SectorSize];
        for (var lba = 0; lba < disc.SectorCount; lba++)
        {
            disc.ReadSector(lba, data.AsSpan(lba * disc.SectorSize, disc.SectorSize));
        }

        return data;
    }

    private static string HashFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static byte[] BuildIps(params (int offset, byte[] data)[] records)
    {
        using var stream = new MemoryStream();
        stream.Write("PATCH"u8);
        foreach ((int offset, byte[] data) in records)
        {
            stream.WriteByte((byte)(offset >> 16));
            stream.WriteByte((byte)(offset >> 8));
            stream.WriteByte((byte)offset);
            stream.WriteByte((byte)(data.Length >> 8));
            stream.WriteByte((byte)data.Length);
            stream.Write(data);
        }

        stream.Write("EOF"u8);
        return stream.ToArray();
    }

    private static byte[] BuildVcdiff(byte[] target)
    {
        using var stream = new MemoryStream();
        stream.Write([0xD6, 0xC3, 0xC4, 0x00, 0x00]);
        var instruction = new List<byte> { 0x01 };
        WriteVarint(instruction, target.Length);
        var delta = new List<byte>();
        WriteVarint(delta, target.Length);
        delta.Add(0);
        WriteVarint(delta, target.Length);
        WriteVarint(delta, instruction.Count);
        WriteVarint(delta, 0);
        stream.WriteByte(0);
        WriteVarint(stream, delta.Count + target.Length + instruction.Count);
        stream.Write(delta.ToArray());
        stream.Write(target);
        stream.Write(instruction.ToArray());
        return stream.ToArray();
    }

    private static void WriteVarint(List<byte> destination, long value)
    {
        destination.AddRange(EncodeVarint((ulong)value));
    }

    private static void WriteVarint(Stream destination, long value)
    {
        destination.Write(EncodeVarint((ulong)value));
    }

    private static byte[] EncodeVarint(ulong value)
    {
        var bytes = new List<byte>();
        do
        {
            bytes.Insert(0, (byte)(value & 0x7F));
            value >>= 7;
        }
        while (value > 0);

        for (var i = 0; i < bytes.Count - 1; i++)
        {
            bytes[i] |= 0x80;
        }

        return bytes.ToArray();
    }

    private static byte[] BuildBps(byte[] source, byte[] target)
    {
        var patch = new List<byte>("BPS1"u8.ToArray());
        WriteBpsNumber(patch, source.Length);
        WriteBpsNumber(patch, target.Length);
        WriteBpsNumber(patch, 0);

        var offset = 0;
        while (offset < target.Length)
        {
            bool sameAsSource = offset < source.Length && target[offset] == source[offset];
            var length = 1;
            while (offset + length < target.Length
                && length < 0x3FFF
                && (offset + length < source.Length && target[offset + length] == source[offset + length])
                    == sameAsSource)
            {
                length++;
            }

            if (sameAsSource)
            {
                WriteBpsAction(patch, command: 0, length);
            }
            else
            {
                WriteBpsAction(patch, command: 1, length);
                patch.AddRange(target.AsSpan(offset, length));
            }

            offset += length;
        }

        uint sourceCrc = Crc32(source);
        uint targetCrc = Crc32(target);
        AppendUInt32(patch, sourceCrc);
        AppendUInt32(patch, targetCrc);
        uint patchCrc = Crc32(patch.ToArray());
        AppendUInt32(patch, patchCrc);
        return patch.ToArray();
    }

    private static void WriteBpsAction(List<byte> patch, int command, int length)
    {
        WriteBpsNumber(patch, ((long)(length - 1) << 2) | (uint)command);
    }

    private static void WriteBpsNumber(List<byte> patch, long value)
    {
        while (true)
        {
            long x = value & 0x7F;
            value >>= 7;
            if (value == 0)
            {
                patch.Add((byte)(x | 0x80));
                return;
            }

            patch.Add((byte)x);
            value--;
        }
    }

    private static void AppendUInt32(List<byte> data, uint value)
    {
        data.Add((byte)value);
        data.Add((byte)(value >> 8));
        data.Add((byte)(value >> 16));
        data.Add((byte)(value >> 24));
    }

    private static uint Crc32(byte[] data)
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
