using System;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Input;

namespace FiveDo.Tests.Host;

/// <summary>Covers user-editable per-game JSON configuration files.</summary>
public sealed class GameConfigStoreTests
{
    [Fact]
    public void Save_WritesPerGameJsonAndOmitsLegacyMapsFromSettingsJson()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        GameSettingsOverrides.Set(settings, "ABC123", "overscan", "4,0,4,4");
        settings.SetGameProfile(
            "ABC123",
            new GameProfile { CelTiming = CelTimingMode.OperaBusy });

        Assert.True(AppSettingsStore.Save(settings, path));

        string configPath = Path.Combine(temp.Path, "game-configs", "ABC123.json");
        Assert.True(File.Exists(configPath));
        string configJson = File.ReadAllText(configPath);
        Assert.DoesNotContain("\"isEmpty\"", configJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"horizontal\"", configJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"hasAny\"", configJson, StringComparison.Ordinal);
        using (JsonDocument document = JsonDocument.Parse(configJson))
        {
            JsonElement root = document.RootElement;
            Assert.Equal("ABC123", root.GetProperty("gameId").GetString());
            Assert.Equal(
                "Vulkan",
                root.GetProperty("overrides").GetProperty("renderer").GetString());
            Assert.Equal(
                "OperaBusy",
                root.GetProperty("profile").GetProperty("celTiming").GetString());
        }

        string settingsJson = File.ReadAllText(path);
        Assert.DoesNotContain("\"GameOverrides\"", settingsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"GameProfiles\"", settingsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"FixModeOverrides\"", settingsJson, StringComparison.Ordinal);

        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.Equal("Vulkan", loaded.GetGameSettingsOverride("ABC123")?.Renderer?.ToString());
        Assert.Equal(
            new CropInsets(4, 0, 4, 4),
            loaded.CreateEffectiveForGame("ABC123").ResolveOverscan());
        Assert.Equal(
            CelTimingMode.OperaBusy,
            loaded.GetGameProfile("ABC123")?.CelTiming);
    }

    [Fact]
    public void Load_UsesEditedRecommendedSectionAndUserOverrides()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        File.WriteAllText(
            Path.Combine(configDirectory, "5282889F.json"),
            """
            {
              "schemaVersion": 1,
              "gameId": "5282889F",
              "title": "Super Street Fighter II Turbo",
              "recommended": {
                "celTiming": "OperaBusy",
                "overscan": {
                  "left": 1,
                  "top": 2,
                  "right": 3,
                  "bottom": 4
                }
              },
              "overrides": {
                "overscan": {
                  "left": 5,
                  "top": 6,
                  "right": 7,
                  "bottom": 8
                }
              }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(settingsPath);
        AppSettings effective = loaded.CreateEffectiveForGame("5282889F");

        Assert.Equal(CelTimingMode.OperaBusy, effective.CelTiming);
        Assert.Equal(new CropInsets(5, 6, 7, 8), effective.ResolveOverscan());
        Assert.True(loaded.TryResolveManualCrop("5282889F", out CropInsets crop));
        Assert.Equal(new CropInsets(5, 6, 7, 8), crop);

        loaded.AutoGameFixes = false;
        AppSettings withoutAutoFixes = loaded.CreateEffectiveForGame("5282889F");
        Assert.Equal(CelTimingMode.FreeDoCompatible, withoutAutoFixes.CelTiming);
        Assert.Equal(new CropInsets(5, 6, 7, 8), withoutAutoFixes.ResolveOverscan());
    }

    [Fact]
    public void GameConfigPath_ResolvesActiveFolderAndNormalizedGameFile()
    {
        string expectedDirectory = Path.Combine(AppSettingsStore.DefaultDirectory, "game-configs");
        Assert.Equal(expectedDirectory, AppSettingsStore.GameConfigsDirectory);
        Assert.Equal(
            Path.Combine(expectedDirectory, "5282889F.json"),
            AppSettingsStore.GetGameConfigPath("5282889f1a84cdd0d4656b83605bfb3e"));
        Assert.Equal(expectedDirectory, AppSettingsStore.GetGameConfigPath(null));
    }

    [Fact]
    public void Save_WritesPerGameInputAndDiscPatchProfiles()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        InputProfile inputProfile = InputProfile.CreateDefault();
        inputProfile.Players[0].Keyboard.Clear();
        inputProfile.Players[0].Keyboard["Q"] = ControllerButton.A;
        settings.SetInputProfile("ABC123", inputProfile);
        settings.SetDiscPatchProfile(
            "ABC123",
            new DiscPatchProfile
            {
                GameName = "Test Game",
                PatchPath = @"C:\patches\translation.bps",
                OutputPath = @"C:\games\test-patched.iso",
            });

        Assert.True(AppSettingsStore.Save(settings, path));

        string configJson = File.ReadAllText(
            Path.Combine(temp.Path, "game-configs", "ABC123.json"));
        Assert.Contains("\"inputProfile\"", configJson, StringComparison.Ordinal);
        Assert.Contains("\"discPatchProfile\"", configJson, StringComparison.Ordinal);
        string settingsJson = File.ReadAllText(path);
        Assert.DoesNotContain("\"InputProfiles\"", settingsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"DiscPatchProfiles\"", settingsJson, StringComparison.Ordinal);

        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.Equal(
            ControllerButton.A,
            loaded.GetInputProfile("ABC123")!.Players[0].Keyboard["Q"]);
        DiscPatchProfile? discPatch = loaded.GetDiscPatchProfile("ABC123");
        Assert.NotNull(discPatch);
        Assert.Equal("Test Game", discPatch.GameName);
        Assert.Equal(@"C:\patches\translation.bps", discPatch.PatchPath);
    }

    [Fact]
    public void SaveAfterClearingOverride_UpdatesPerGameFile()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        Assert.True(AppSettingsStore.Save(settings, path));
        string configPath = Path.Combine(temp.Path, "game-configs", "ABC123.json");
        Assert.Contains("\"Vulkan\"", File.ReadAllText(configPath), StringComparison.Ordinal);

        GameSettingsOverrides.Clear(settings, "ABC123");
        Assert.True(AppSettingsStore.Save(settings, path));
        Assert.DoesNotContain(
            "\"Vulkan\"",
            File.ReadAllText(configPath),
            StringComparison.Ordinal);

        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.Null(loaded.GetGameSettingsOverride("ABC123"));
        Assert.Equal(VideoRendererKind.OpenGl, loaded.CreateEffectiveForGame("ABC123").Renderer);
    }

    [Fact]
    public void Load_RemovingRecommendedDisablesBundledSf2Defaults()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        File.WriteAllText(
            Path.Combine(configDirectory, "5282889F.json"),
            """
            {
              "schemaVersion": 1,
              "gameId": "5282889F",
              "title": "Super Street Fighter II Turbo"
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(settingsPath);

        Assert.Equal(
            CelTimingMode.FreeDoCompatible,
            loaded.CreateEffectiveForGame("5282889F").CelTiming);
        Assert.Equal(
            CropInsets.None,
            loaded.CreateEffectiveForGame("5282889F").ResolveOverscan());
        Assert.False(loaded.TryResolveManualCrop("5282889F", out _));
    }

    [Fact]
    public void EnsureSeeded_CopiesBundledConfigsAndPreservesUserEdits()
    {
        using var temp = new TemporaryDirectory();
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        string editedPath = Path.Combine(configDirectory, "5282889F.json");
        const string editedJson = """
            {
              "schemaVersion": 1,
              "gameId": "5282889F",
              "title": "My Street Fighter II",
              "recommended": {
                "overscan": {
                  "left": 2,
                  "top": 2,
                  "right": 2,
                  "bottom": 2
                }
              }
            }
            """;
        File.WriteAllText(editedPath, editedJson);

        GameConfigStore.EnsureSeeded(configDirectory, GameTuningRecommendations.BundledDirectoryPath);

        Assert.Equal(10, Directory.GetFiles(configDirectory, "*.json").Length);
        Assert.Equal(editedJson, File.ReadAllText(editedPath), StringComparer.Ordinal);
        string seededPath = Path.Combine(configDirectory, "7DF1AD3E.json");
        Assert.True(File.Exists(seededPath));
        GameConfigDocument seeded = GameConfigStore.DeserializeDocument(
            File.ReadAllText(seededPath),
            "7DF1AD3E");
        Assert.Equal("7DF1AD3E", seeded.GameId);
        Assert.NotNull(seeded.Recommended);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, seeded.Recommended.ArmTiming);
        Assert.Equal(CelTimingMode.OperaBusy, seeded.Recommended.CelTiming);

        var settings = new AppSettings();
        GameConfigStore.LoadInto(settings, configDirectory);
        Assert.Equal(
            new CropInsets(2, 2, 2, 2),
            settings.CreateEffectiveForGame("5282889F").ResolveOverscan());
    }

    [Fact]
    public void EnsureSeeded_UpdatesUntouchedRecommendationWhenSeedRevisionIncreases()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(seedDirectory);
        string seedPath = Path.Combine(seedDirectory, "ABC123.json");
        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": {
                  "left": 4,
                  "top": 0,
                  "right": 4,
                  "bottom": 0
                }
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        string userPath = Path.Combine(userDirectory, "ABC123.json");
        GameConfigDocument first = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        Assert.Equal(1, first.SeedRevision);
        Assert.False(string.IsNullOrWhiteSpace(first.SeedRecommendationHash));

        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": {
                  "left": 8,
                  "top": 2,
                  "right": 8,
                  "bottom": 2
                }
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        GameConfigDocument updated = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        Assert.Equal(2, updated.SeedRevision);
        Assert.Equal(new CropInsets(8, 2, 8, 2), updated.Recommended!.Overscan);
        Assert.NotEqual(first.SeedRecommendationHash, updated.SeedRecommendationHash, StringComparer.Ordinal);
    }

    [Fact]
    public void EnsureSeeded_PreservesEditedRecommendationWhenSeedRevisionIncreases()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(seedDirectory);
        string seedPath = Path.Combine(seedDirectory, "ABC123.json");
        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": {
                  "left": 4,
                  "top": 0,
                  "right": 4,
                  "bottom": 0
                }
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        string userPath = Path.Combine(userDirectory, "ABC123.json");
        GameConfigDocument edited = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        edited.Recommended = new GameTuningRecommendation(
            Overscan: new CropInsets(6, 0, 6, 0));
        File.WriteAllText(userPath, GameConfigStore.SerializeDocument(edited));

        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": {
                  "left": 8,
                  "top": 2,
                  "right": 8,
                  "bottom": 2
                }
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        GameConfigDocument after = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        Assert.Equal(2, after.SeedRevision);
        Assert.Equal(new CropInsets(6, 0, 6, 0), after.Recommended!.Overscan);
        Assert.Equal(
            GameConfigStore.ComputeRecommendationHash(new GameTuningRecommendation(
                Overscan: new CropInsets(8, 2, 8, 2))),
            after.SeedRecommendationHash,
            StringComparer.Ordinal);
    }

    [Fact]
    public void EnsureSeeded_MigratesUnmarkedLegacyEyeOfTyphoonSeed()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(userDirectory);
        Directory.CreateDirectory(seedDirectory);
        string userPath = Path.Combine(userDirectory, "F172CAB6.json");
        File.WriteAllText(
            userPath,
            """
            {
              "schemaVersion": 1,
              "gameId": "F172CAB6",
              "title": "The Eye of Typhoon",
              "recommended": {
                "overscan": {
                  "left": 4,
                  "top": 0,
                  "right": 4,
                  "bottom": 4
                }
              },
              "notes": "Keep this user note."
            }
            """);
        File.WriteAllText(
            Path.Combine(seedDirectory, "F172CAB6.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 3,
              "gameId": "F172CAB6",
              "title": "The Eye of Typhoon",
              "recommended": {
                "overscan": {
                  "left": 4,
                  "top": 0,
                  "right": 9,
                  "bottom": 6
                }
              }
            }
            """);

        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument migrated = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "F172CAB6");
        Assert.Equal(3, migrated.SeedRevision);
        Assert.False(string.IsNullOrWhiteSpace(migrated.SeedRecommendationHash));
        Assert.Equal(new CropInsets(4, 0, 9, 6), migrated.Recommended!.Overscan);
        Assert.Contains("Keep this user note.", File.ReadAllText(userPath), StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureSeeded_LeavesEditedUnmarkedRecommendationUntouched()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(userDirectory);
        Directory.CreateDirectory(seedDirectory);
        string userPath = Path.Combine(userDirectory, "F172CAB6.json");
        File.WriteAllText(
            userPath,
            """
            {
              "schemaVersion": 1,
              "gameId": "F172CAB6",
              "title": "The Eye of Typhoon",
              "recommended": {
                "overscan": {
                  "left": 4,
                  "top": 0,
                  "right": 5,
                  "bottom": 4
                }
              }
            }
            """);
        File.WriteAllText(
            Path.Combine(seedDirectory, "F172CAB6.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 3,
              "gameId": "F172CAB6",
              "title": "The Eye of Typhoon",
              "recommended": {
                "overscan": {
                  "left": 4,
                  "top": 0,
                  "right": 9,
                  "bottom": 6
                }
              }
            }
            """);

        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument untouched = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "F172CAB6");
        Assert.Null(untouched.SeedRevision);
        Assert.Null(untouched.SeedRecommendationHash);
        Assert.Equal(new CropInsets(4, 0, 5, 4), untouched.Recommended!.Overscan);
    }

    [Fact]
    public void EnsureSeeded_CopiesSeedOverridesToFreshUserFile()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(seedDirectory);
        File.WriteAllText(
            Path.Combine(seedDirectory, "5282889F.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "5282889F",
              "title": "Super Street Fighter II Turbo",
              "recommended": {
                "celTiming": "FreeDoCompatible",
                "overscan": { "left": 16, "top": 8, "right": 16, "bottom": 8 }
              },
              "overrides": {
                "audioSyncMilliseconds": 250
              }
            }
            """);

        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument seeded = GameConfigStore.DeserializeDocument(
            File.ReadAllText(Path.Combine(userDirectory, "5282889F.json")),
            "5282889F");
        Assert.Equal(2, seeded.SeedRevision);
        Assert.Equal(250, seeded.Overrides?.AudioSyncMilliseconds);
    }

    [Fact]
    public void EnsureSeeded_MergesNewSeedOverridesOnceWhenSeedRevisionIncreases()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(seedDirectory);
        string seedPath = Path.Combine(seedDirectory, "ABC123.json");
        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": { "left": 4, "top": 0, "right": 4, "bottom": 0 }
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        string userPath = Path.Combine(userDirectory, "ABC123.json");
        GameConfigDocument existing = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        existing.Overrides = new GameSettingsOverride { AudioVolume = 0.5f };
        File.WriteAllText(userPath, GameConfigStore.SerializeDocument(existing));

        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": { "left": 4, "top": 0, "right": 4, "bottom": 0 }
              },
              "overrides": {
                "audioSyncMilliseconds": 250
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument updated = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        Assert.Equal(2, updated.SeedRevision);
        Assert.Equal(250, updated.Overrides?.AudioSyncMilliseconds);
        Assert.Equal(0.5f, updated.Overrides?.AudioVolume);

        updated.Overrides!.AudioSyncMilliseconds = null;
        File.WriteAllText(userPath, GameConfigStore.SerializeDocument(updated));
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument afterClear = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        Assert.Null(afterClear.Overrides?.AudioSyncMilliseconds);
        Assert.Equal(0.5f, afterClear.Overrides?.AudioVolume);
    }

    [Fact]
    public void EnsureSeeded_PreservesExistingUserOverrideWhenSeedAddsSameField()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(seedDirectory);
        string seedPath = Path.Combine(seedDirectory, "ABC123.json");
        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "celTiming": "FreeDoCompatible",
                "overscan": { "left": 16, "top": 8, "right": 16, "bottom": 8 }
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        string userPath = Path.Combine(userDirectory, "ABC123.json");
        GameConfigDocument existing = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        existing.Overrides = new GameSettingsOverride { AudioSyncMilliseconds = -40 };
        File.WriteAllText(userPath, GameConfigStore.SerializeDocument(existing));

        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "celTiming": "FreeDoCompatible",
                "overscan": { "left": 16, "top": 8, "right": 16, "bottom": 8 }
              },
              "overrides": {
                "audioSyncMilliseconds": 250
              }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument updated = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "ABC123");
        Assert.Equal(2, updated.SeedRevision);
        Assert.Equal(-40, updated.Overrides?.AudioSyncMilliseconds);
    }

    [Fact]
    public void EnsureSeeded_AppliesSeedOverridesToUnmarkedMatchingConfig()
    {
        using var temp = new TemporaryDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(userDirectory);
        Directory.CreateDirectory(seedDirectory);
        string userPath = Path.Combine(userDirectory, "5282889F.json");
        File.WriteAllText(
            userPath,
            """
            {
              "schemaVersion": 1,
              "gameId": "5282889F",
              "title": "Super Street Fighter II Turbo",
              "recommended": {
                "celTiming": "FreeDoCompatible",
                "overscan": { "left": 16, "top": 8, "right": 16, "bottom": 8 }
              },
              "overrides": {
                "audioVolume": 0.5
              },
              "notes": "Keep user note."
            }
            """);
        File.WriteAllText(
            Path.Combine(seedDirectory, "5282889F.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "5282889F",
              "title": "Super Street Fighter II Turbo",
              "recommended": {
                "celTiming": "FreeDoCompatible",
                "overscan": { "left": 16, "top": 8, "right": 16, "bottom": 8 }
              },
              "overrides": {
                "audioSyncMilliseconds": 250
              }
            }
            """);

        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument migrated = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "5282889F");
        Assert.Equal(2, migrated.SeedRevision);
        Assert.Equal(250, migrated.Overrides?.AudioSyncMilliseconds);
        Assert.Equal(0.5f, migrated.Overrides?.AudioVolume);
        Assert.Contains("Keep user note.", File.ReadAllText(userPath), StringComparison.Ordinal);
    }

    [Fact]
    public void LegacySettings_MigrateIntoPerGameJsonFiles()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 18,
              "GameProfiles": {
                "A1B2C3D4": {
                  "ArmTiming": "Arm60Datasheet"
                }
              },
              "GameOverrides": {
                "A1B2C3D4": {
                  "Overscan": {
                    "Left": 4,
                    "Top": 0,
                    "Right": 4,
                    "Bottom": 4
                  }
                }
              }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(path);
        string configPath = Path.Combine(temp.Path, "game-configs", "A1B2C3D4.json");
        Assert.True(File.Exists(configPath));
        Assert.Equal(ArmTimingMode.Arm60Datasheet, loaded.GetGameProfile("A1B2C3D4")?.ArmTiming);

        Assert.True(AppSettingsStore.Save(loaded, path));
        string settingsJson = File.ReadAllText(path);
        Assert.DoesNotContain("\"GameProfiles\"", settingsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"GameOverrides\"", settingsJson, StringComparison.Ordinal);

        AppSettings reloaded = AppSettingsStore.Load(path);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, reloaded.GetGameProfile("A1B2C3D4")?.ArmTiming);
        Assert.Equal(
            new CropInsets(4, 0, 4, 4),
            reloaded.CreateEffectiveForGame("A1B2C3D4").ResolveOverscan());
    }

    [Fact]
    public void EnsureSeeded_PreservesNotesAndTitleMatchesFromBundledSeeds()
    {
        using var temp = new TemporaryDirectory();
        string seedDirectory = Path.Combine(temp.Path, "seed");
        string userDirectory = Path.Combine(temp.Path, "user");
        Directory.CreateDirectory(seedDirectory);
        File.WriteAllText(
            Path.Combine(seedDirectory, "ABC123.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "titleMatches": [ "Test Game" ],
              "recommended": {
                "overscan": { "left": 4, "top": 0, "right": 4, "bottom": 4 }
              },
              "notes": "Keep this note."
            }
            """);

        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        string seededJson = File.ReadAllText(Path.Combine(userDirectory, "ABC123.json"));
        Assert.Contains("\"notes\": \"Keep this note.\"", seededJson, StringComparison.Ordinal);
        Assert.Contains("\"titleMatches\"", seededJson, StringComparison.Ordinal);
        Assert.Contains("\"seedRecommendationHash\"", seededJson, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureSeeded_SameSourceAndUserDirectory_StampsMarkersWithoutLosingFields()
    {
        using var temp = new TemporaryDirectory();
        string configPath = Path.Combine(temp.Path, "ABC123.json");
        File.WriteAllText(
            configPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "recommended": {
                "overscan": { "left": 4, "top": 0, "right": 4, "bottom": 4 }
              },
              "notes": "Portable note."
            }
            """);

        GameConfigStore.EnsureSeeded(temp.Path, temp.Path);

        GameConfigDocument stamped = GameConfigStore.DeserializeDocument(
            File.ReadAllText(configPath),
            "ABC123");
        Assert.Equal(1, stamped.SeedRevision);
        Assert.False(string.IsNullOrWhiteSpace(stamped.SeedRecommendationHash));
        Assert.Contains("Portable note.", File.ReadAllText(configPath), StringComparison.Ordinal);

        var settings = new AppSettings();
        GameConfigStore.LoadInto(settings, temp.Path);
        Assert.True(GameConfigStore.SaveFromSettings(settings, temp.Path));
        GameConfigDocument afterSave = GameConfigStore.DeserializeDocument(
            File.ReadAllText(configPath),
            "ABC123");
        Assert.Equal(1, afterSave.SeedRevision);
        Assert.Equal(stamped.SeedRecommendationHash, afterSave.SeedRecommendationHash, StringComparer.Ordinal);
    }

    [Fact]
    public void Save_LeavesExternallyEditedConfigAloneUntilThatGameChanges()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configPath = Path.Combine(temp.Path, "game-configs", "ABC123.json");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        Assert.True(AppSettingsStore.Save(settings, settingsPath));
        Assert.True(File.Exists(configPath));

        string external = File.ReadAllText(configPath).Replace(
            "\"Vulkan\"",
            "\"Software\"",
            StringComparison.Ordinal);
        File.WriteAllText(configPath, external);
        settings.BiosPath = "changed.bin";
        Assert.True(AppSettingsStore.Save(settings, settingsPath));

        Assert.Equal(external, File.ReadAllText(configPath), StringComparer.Ordinal);

        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "OpenGl");
        Assert.True(AppSettingsStore.Save(settings, settingsPath));
        string updated = File.ReadAllText(configPath);
        Assert.Contains("\"OpenGl\"", updated, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Software\"", updated, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_PreservesUnknownConfigFieldsWhenPerGameSettingsChange()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        string configPath = Path.Combine(configDirectory, "ABC123.json");
        File.WriteAllText(
            configPath,
            """
            {
              "schemaVersion": 1,
              "gameId": "ABC123",
              "title": "Test Game",
              "notes": "User documentation.",
              "overrides": {
                "renderer": "Vulkan"
              }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(settingsPath);
        GameSettingsOverrides.Set(loaded, "ABC123", "volume", "0.5");
        Assert.True(AppSettingsStore.Save(loaded, settingsPath));

        string saved = File.ReadAllText(configPath);
        Assert.Contains("\"notes\": \"User documentation.\"", saved, StringComparison.Ordinal);
        Assert.Contains("\"audioVolume\": 0.5", saved, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureGameConfigFile_CreatesDocumentForUnseededGameAndKeepsExistingFile()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();

        string configPath = AppSettingsStore.EnsureGameConfigFile(
            settings,
            "ABC123",
            settingsPath,
            title: "Test Game");

        Assert.True(File.Exists(configPath));
        GameConfigDocument document = GameConfigStore.DeserializeDocument(
            File.ReadAllText(configPath),
            "ABC123");
        Assert.Equal("ABC123", document.GameId);
        Assert.Equal("Test Game", document.Title);
        Assert.Null(document.Recommended);
        Assert.Null(document.Overrides);

        File.WriteAllText(configPath, "{\"schemaVersion\":1,\"gameId\":\"ABC123\",\"notes\":\"manual\"}");
        AppSettingsStore.EnsureGameConfigFile(settings, "ABC123", settingsPath);
        Assert.Contains("\"manual\"", File.ReadAllText(configPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_DuplicateGameIdPrefersCanonicalFileName()
    {
        using var temp = new TemporaryDirectory();
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        File.WriteAllText(
            Path.Combine(configDirectory, "000-backup.json"),
            """
            {
              "schemaVersion": 1,
              "gameId": "ABC123",
              "overrides": { "renderer": "Software" }
            }
            """);
        File.WriteAllText(
            Path.Combine(configDirectory, "ABC123.json"),
            """
            {
              "schemaVersion": 1,
              "gameId": "ABC123",
              "overrides": { "renderer": "Vulkan" }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(Path.Combine(temp.Path, "settings.json"));

        Assert.Equal(VideoRendererKind.Vulkan, loaded.CreateEffectiveForGame("ABC123").Renderer);
    }

    [Fact]
    public void Load_NewerSchemaConfigIsBackedUpAndNotRewritten()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        string configPath = Path.Combine(configDirectory, "ABC123.json");
        const string original = """
            {
              "schemaVersion": 2,
              "gameId": "ABC123",
              "title": "Future Game",
              "recommended": {
                "overscan": { "left": 1, "top": 2, "right": 3, "bottom": 4 }
              },
              "overrides": {
                "renderer": "Vulkan"
              },
              "futureField": "keep"
            }
            """;
        File.WriteAllText(configPath, original);

        AppSettings loaded = AppSettingsStore.Load(settingsPath);
        Assert.Equal(VideoRendererKind.Vulkan, loaded.CreateEffectiveForGame("ABC123").Renderer);
        Assert.Equal(
            new CropInsets(1, 2, 3, 4),
            loaded.CreateEffectiveForGame("ABC123").ResolveOverscan());
        string backupPath = configPath + ".v2.bak";
        Assert.True(File.Exists(backupPath));
        Assert.Equal(original, File.ReadAllText(backupPath));

        loaded.BiosPath = "changed.bin";
        Assert.True(AppSettingsStore.Save(loaded, settingsPath));
        Assert.Equal(original, File.ReadAllText(configPath));
    }

    [Fact]
    public void LegacySettings_MergeIntoExistingPartialOverrides()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        File.WriteAllText(
            Path.Combine(configDirectory, "ABC123.json"),
            """
            {
              "schemaVersion": 1,
              "gameId": "ABC123",
              "overrides": { "renderer": "Vulkan" }
            }
            """);
        File.WriteAllText(
            settingsPath,
            """
            {
              "SettingsVersion": 18,
              "FixModeOverrides": { "ABC123": "BitTiming2" },
              "BiosOverrides": { "ABC123": "0123456789abcdef0123456789abcdef" }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(settingsPath);
        AppSettings effective = loaded.CreateEffectiveForGame("ABC123");

        Assert.Equal(VideoRendererKind.Vulkan, effective.Renderer);
        Assert.Equal(FixMode.BitTiming2, loaded.GetFixModeOverride("ABC123"));
        Assert.Equal(
            "0123456789abcdef0123456789abcdef",
            effective.GetBiosOverride("ABC123"));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "fivedo-game-configs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
