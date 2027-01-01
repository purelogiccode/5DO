using System;
using System.IO;
using System.Linq;
using FiveDo.Host;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

/// <summary>Covers UX-59 RAM-code entries and validation.</summary>
public sealed class GamePatchRamTests
{
    [Fact]
    public void SaveEntry_PersistsRamCodeWithoutAFile()
    {
        string directory = CreateDirectory();
        try
        {
            var entry = new GamePatchEntry
            {
                Kind = GamePatchKind.Ram,
                Name = "Unlocked camera",
                Group = "Camera",
                Author = "Test",
                Notes = "Writes a flag once at boot.",
                Code = "0x00100000=11223344;0x00100010=AABBCCDD",
                Enabled = true,
                Order = 10,
            };

            GamePatchEntry saved = GamePatchStore.SaveEntry(
                directory,
                "ABC123",
                entry);

            Assert.Equal(GamePatchKind.Ram, saved.Kind);
            Assert.Equal(entry.Code, saved.Code);
            Assert.Empty(saved.File);
            Assert.Empty(saved.Sha256);
            Assert.Equal(12, saved.Id.Length);

            GamePatchEntry loaded = Assert.Single(
                GamePatchStore.Load(directory, "ABC123").Patches);
            Assert.Equal(GamePatchKind.Ram, loaded.Kind);
            Assert.Equal(entry.Code, loaded.Code);
            Assert.Empty(loaded.File);
            Assert.Equal(entry.Notes, loaded.Notes);

            GamePatchResolution resolution = GamePatchStore.Resolve(
                directory,
                "ABC123",
                verifyFiles: true);
            Assert.True(resolution.IsValid);
            Assert.Single(resolution.EnabledEntries);
            Assert.NotEmpty(GamePatchStore.ComputeSetHash(resolution.Entries));
            GamePatchVerification verification = GamePatchStore.Verify(directory, loaded);
            Assert.True(verification.Exists);
            Assert.True(verification.HashMatches);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SaveEntry_PreservesZeroOrderWhenEditingAnExistingEntry()
    {
        string directory = CreateDirectory();
        try
        {
            GamePatchEntry first = GamePatchStore.SaveEntry(
                directory,
                "ABC123",
                new GamePatchEntry
                {
                    Kind = GamePatchKind.Ram,
                    Name = "First",
                    Code = "0x00100000=11223344",
                    Enabled = true,
                    Order = 0,
                });
            _ = GamePatchStore.SaveEntry(
                directory,
                "ABC123",
                new GamePatchEntry
                {
                    Kind = GamePatchKind.Ram,
                    Name = "Second",
                    Code = "0x00100010=55667788",
                    Enabled = true,
                    Order = 10,
                });

            GamePatchEntry edited = first.Clone();
            edited.Name = "First edited";
            _ = GamePatchStore.SaveEntry(directory, "ABC123", edited);

            GamePatchEntry loaded = Assert.Single(
                GamePatchStore.Load(directory, "ABC123").Patches,
                entry => string.Equals(entry.Id, first.Id, StringComparison.Ordinal));
            Assert.Equal(0, loaded.Order);
            Assert.Equal("First edited", loaded.Name);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_RemovesNullEntriesAndRepairsNullGameLists()
    {
        string directory = CreateDirectory();
        try
        {
            File.WriteAllText(
                Path.Combine(directory, "ABC123.json"),
                """
                {
                  "Version": 1,
                  "GameId": "ABC123",
                  "Patches": [
                    null,
                    {
                      "Id": "entry1",
                      "Name": "Patch",
                      "Kind": "Disc",
                      "Format": "Ips",
                      "File": "files/patch.ips",
                      "Sha256": "0000000000000000000000000000000000000000000000000000000000000000",
                      "Enabled": true,
                      "Order": 0,
                      "Games": null
                    }
                  ]
                }
                """);

            GamePatchDocument document = GamePatchStore.Load(directory, "ABC123");

            GamePatchEntry entry = Assert.Single(document.Patches);
            Assert.Equal("entry1", entry.Id);
            Assert.NotNull(entry.Games);
            Assert.Empty(entry.Games);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ImportDocument_RepairsNullEntries()
    {
        string directory = CreateDirectory();
        try
        {
            string path = Path.Combine(directory, "exported.json");
            File.WriteAllText(
                path,
                """
                {
                  "Version": 1,
                  "GameId": "ABC123",
                  "Patches": null
                }
                """);

            GamePatchDocument document = GamePatchStore.ImportDocument(path);

            Assert.NotNull(document.Patches);
            Assert.Empty(document.Patches);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Apply_IgnoresRamEntriesWhenThereIsNoDiscPatch()
    {
        string directory = CreateDirectory();
        string image = Path.Combine(directory, "clean.iso");
        try
        {
            File.WriteAllBytes(image, new byte[24 * 2048]);
            GamePatchEntry ram = GamePatchStore.SaveEntry(
                directory,
                "ABC123",
                new GamePatchEntry
                {
                    Kind = GamePatchKind.Ram,
                    Name = "RAM only",
                    Code = "0x00100000=11223344",
                    Enabled = true,
                    Order = 10,
                });

            using var source = new IsoImage(image);
            GamePatchApplyResult? result = GamePatchSet.Apply(
                source,
                directory,
                [ram]);
            Assert.Null(result);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Validate_AcceptsAValidRamCodeAndRejectsMalformedCode()
    {
        string directory = CreateDirectory();
        try
        {
            GamePatchValidationResult valid = GamePatchValidation.Validate(
                directory,
                new GamePatchEntry
                {
                    Kind = GamePatchKind.Ram,
                    Code = "0x00100000=11223344",
                });
            Assert.True(valid.Ok);

            GamePatchValidationResult missing = GamePatchValidation.Validate(
                directory,
                new GamePatchEntry { Kind = GamePatchKind.Ram });
            Assert.False(missing.Ok);

            GamePatchValidationResult malformed = GamePatchValidation.Validate(
                directory,
                new GamePatchEntry
                {
                    Kind = GamePatchKind.Ram,
                    Code = "not-an-address=XYZ",
                });
            Assert.False(malformed.Ok);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ComputeSetHash_ChangesWhenTheRamCodeChanges()
    {
        var before = new GamePatchEntry
        {
            Kind = GamePatchKind.Ram,
            Code = "0x00100000=11",
            Enabled = true,
            Order = 10,
        };
        var after = new GamePatchEntry
        {
            Kind = GamePatchKind.Ram,
            Code = "0x00100000=22",
            Enabled = true,
            Order = 10,
        };

        Assert.NotEqual(
            GamePatchStore.ComputeSetHash([before]),
            GamePatchStore.ComputeSetHash([after]),
            StringComparer.Ordinal);
        Assert.NotEqual(
            GamePatchStore.ComputeSetHash([before]),
            GamePatchStore.ComputeSetHash([]),
            StringComparer.Ordinal);
    }

    [Fact]
    public void ApplySetHash_IncludesEnabledRamEntries()
    {
        string directory = CreateDirectory();
        try
        {
            string patchRoot = Path.Combine(directory, "patches");
            string sourcePath = Path.Combine(directory, "clean.iso");
            File.WriteAllBytes(sourcePath, new byte[24 * 2048]);
            string patchPath = Path.Combine(directory, "fix.ips");
            var patch = new System.Collections.Generic.List<byte>();
            patch.AddRange("PATCH"u8.ToArray());
            patch.AddRange("EOF"u8.ToArray());
            File.WriteAllBytes(patchPath, patch.ToArray());
            _ = GamePatchStore.Import(
                patchRoot,
                patchPath,
                "ABC123",
                new GamePatchImportOptions { Enabled = true });
            _ = GamePatchStore.SaveEntry(
                patchRoot,
                "ABC123",
                new GamePatchEntry
                {
                    Kind = GamePatchKind.Ram,
                    Name = "Memory fix",
                    Code = "0x00100000=11223344",
                    Enabled = true,
                    Order = 10,
                });
            GamePatchResolution resolution = GamePatchStore.Resolve(patchRoot, "ABC123", verifyFiles: true);

            using var source = new IsoImage(sourcePath);
            GamePatchApplyResult? applied = GamePatchSet.Apply(source, patchRoot, resolution.Entries);

            Assert.NotNull(applied);
            using (applied.Disc)
            {
                Assert.Equal(
                    GamePatchStore.ComputeSetHash(resolution.Entries),
                    applied.PatchSetHash,
                    StringComparer.Ordinal);
            }

            var changedRam = new GamePatchEntry
            {
                Kind = GamePatchKind.Ram,
                Name = "Memory fix",
                Code = "0x00100000=55667788",
                Enabled = true,
                Order = 10,
            };
            Assert.NotEqual(
                GamePatchStore.ComputeSetHash(resolution.Entries),
                GamePatchStore.ComputeSetHash([.. resolution.EnabledEntries.Where(entry => entry.Kind == GamePatchKind.Disc), changedRam]),
                StringComparer.Ordinal);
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
            "fivedo-game-patch-ram-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
