using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Presentation;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Tests.Host;

public sealed class ReviewRegressionTests
{
    [Fact]
    public void LoadInto_LegacyOverrideWinsOverSeedDefaultOverride()
    {
        using var temp = new TempDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(userDirectory);
        Directory.CreateDirectory(seedDirectory);
        File.WriteAllText(
            Path.Combine(seedDirectory, "5282889F.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "5282889F",
              "recommended": { "celTiming": "FreeDoCompatible" },
              "overrides": { "audioSyncMilliseconds": 250 }
            }
            """);
        var settings = new AppSettings();
        settings.GameOverrides["5282889F"] = new GameSettingsOverride { AudioSyncMilliseconds = -40 };

        GameConfigStore.LoadInto(settings, userDirectory, seedDirectory);

        Assert.Equal(-40, settings.CreateEffectiveForGame("5282889F").AudioSyncMilliseconds);
    }

    [Fact]
    public void LoadInto_LegacyProfileWinsOverSeedDefaultOverride()
    {
        using var temp = new TempDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(userDirectory);
        Directory.CreateDirectory(seedDirectory);
        File.WriteAllText(
            Path.Combine(seedDirectory, "5282889F.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "5282889F",
              "recommended": { "celTiming": "FreeDoCompatible" },
              "overrides": { "audioSyncMilliseconds": 250 }
            }
            """);
        var settings = new AppSettings();
        settings.GameProfiles["5282889F"] = new GameProfile { AudioSyncMilliseconds = -40 };

        GameConfigStore.LoadInto(settings, userDirectory, seedDirectory);

        Assert.Equal(-40, settings.CreateEffectiveForGame("5282889F").AudioSyncMilliseconds);
    }

    [Fact]
    public void EnsureSeeded_ClearedOverrideIsNotRestoredByLaterSeedRevision()
    {
        using var temp = new TempDirectory();
        string userDirectory = Path.Combine(temp.Path, "user");
        string seedDirectory = Path.Combine(temp.Path, "seed");
        Directory.CreateDirectory(userDirectory);
        Directory.CreateDirectory(seedDirectory);
        string seedPath = Path.Combine(seedDirectory, "5282889F.json");
        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 1,
              "gameId": "5282889F",
              "recommended": { "celTiming": "FreeDoCompatible" }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);
        var settings = new AppSettings();
        GameConfigStore.LoadInto(settings, userDirectory);
        GameSettingsOverrides.Clear(settings, "5282889F", "audio-sync");
        Assert.True(GameConfigStore.SaveFromSettings(settings, userDirectory));

        File.WriteAllText(
            seedPath,
            """
            {
              "schemaVersion": 1,
              "seedRevision": 2,
              "gameId": "5282889F",
              "recommended": { "celTiming": "FreeDoCompatible" },
              "overrides": { "audioSyncMilliseconds": 250 }
            }
            """);
        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument document = GameConfigStore.DeserializeDocument(
            File.ReadAllText(Path.Combine(userDirectory, "5282889F.json")),
            "5282889F");
        Assert.Null(document.Overrides?.AudioSyncMilliseconds);
        Assert.Contains("audio-sync", document.ClearedOverrides ?? [], StringComparer.Ordinal);
    }

    [Fact]
    public void EnsureSeeded_LegacyUnmarkedRevisionWithoutHashReceivesUpdatedRecommendation()
    {
        using var temp = new TempDirectory();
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
              "seedRevision": 1,
              "gameId": "F172CAB6",
              "recommended": { "overscan": { "left": 4, "top": 0, "right": 4, "bottom": 4 } }
            }
            """);
        File.WriteAllText(
            Path.Combine(seedDirectory, "F172CAB6.json"),
            """
            {
              "schemaVersion": 1,
              "seedRevision": 3,
              "gameId": "F172CAB6",
              "recommended": { "overscan": { "left": 4, "top": 0, "right": 9, "bottom": 6 } }
            }
            """);

        GameConfigStore.EnsureSeeded(userDirectory, seedDirectory);

        GameConfigDocument document = GameConfigStore.DeserializeDocument(
            File.ReadAllText(userPath),
            "F172CAB6");
        Assert.Equal(3, document.SeedRevision);
        Assert.Equal(new CropInsets(4, 0, 9, 6), document.Recommended?.Overscan);
    }

    [Fact]
    public void EnsureSeeded_SameDirectoryUnmarkedCustomFileIsLeftUntouched()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "ABC123.json");
        const string original = """
            {
              "schemaVersion": 1,
              "gameId": "ABC123",
              "recommended": { "overscan": { "left": 1, "top": 2, "right": 3, "bottom": 4 } },
              "notes": "custom"
            }
            """;
        File.WriteAllText(path, original);

        GameConfigStore.EnsureSeeded(temp.Path, temp.Path);

        GameConfigDocument document = GameConfigStore.DeserializeDocument(
            File.ReadAllText(path),
            "ABC123");
        Assert.Null(document.SeedRevision);
        Assert.Null(document.SeedRecommendationHash);
        Assert.Equal(new CropInsets(1, 2, 3, 4), document.Recommended?.Overscan);
    }

    [Fact]
    public void Save_WithPruneRemovesStaleProfileConfigs()
    {
        using var temp = new TempDirectory();
        string profileSettings = Path.Combine(temp.Path, "profiles", "work", "settings.json");
        string configDirectory = Path.Combine(temp.Path, "profiles", "work", "game-configs");
        Directory.CreateDirectory(configDirectory);
        string stale = Path.Combine(configDirectory, "OLD111.json");
        File.WriteAllText(stale, "{\"schemaVersion\":1,\"gameId\":\"OLD111\"}");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "NEW222", "renderer", "Vulkan");

        Assert.True(SettingsPersistence.Save(settings, profileSettings, pruneGameConfigs: true));

        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(Path.Combine(configDirectory, "NEW222.json")));
    }

    [Fact]
    public void Save_WithPrunePreservesMalformedAndCaseVariantConfigs()
    {
        using var temp = new TempDirectory();
        string profileSettings = Path.Combine(temp.Path, "profiles", "work", "settings.json");
        string configDirectory = Path.Combine(temp.Path, "profiles", "work", "game-configs");
        Directory.CreateDirectory(configDirectory);
        string malformed = Path.Combine(configDirectory, "broken.json");
        string lowerCase = Path.Combine(configDirectory, "new222.json");
        string stale = Path.Combine(configDirectory, "OLD111.json");
        File.WriteAllText(malformed, "{ not json");
        File.WriteAllText(lowerCase, "{\"schemaVersion\":1,\"gameId\":\"NEW222\"}");
        File.WriteAllText(stale, "{\"schemaVersion\":1,\"gameId\":\"OLD111\"}");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "NEW222", "renderer", "Vulkan");

        Assert.True(SettingsPersistence.Save(settings, profileSettings, pruneGameConfigs: true));

        Assert.True(File.Exists(malformed));
        Assert.True(File.Exists(lowerCase));
        Assert.False(File.Exists(stale));
    }

    [Fact]
    public void TryLoad_RejectsMalformedAndNonSettingsDocuments()
    {
        using var temp = new TempDirectory();
        string malformed = Path.Combine(temp.Path, "malformed.json");
        string empty = Path.Combine(temp.Path, "empty.json");
        string gameConfig = Path.Combine(temp.Path, "game-config.json");
        string valid = Path.Combine(temp.Path, "valid.json");
        File.WriteAllText(malformed, "{ not json");
        File.WriteAllText(empty, "{}");
        File.WriteAllText(gameConfig, "{\"schemaVersion\":1,\"gameId\":\"ABC123\"}");
        File.WriteAllText(valid, "{\"SettingsVersion\":18,\"Renderer\":\"Vulkan\"}");

        Assert.False(AppSettingsStore.TryLoad(malformed, out _));
        Assert.False(AppSettingsStore.TryLoad(empty, out _));
        Assert.False(AppSettingsStore.TryLoad(gameConfig, out _));
        Assert.True(AppSettingsStore.TryLoad(valid, out AppSettings loaded));
        Assert.Equal(VideoRendererKind.Vulkan, loaded.Renderer);
    }

    [Fact]
    public void Load_ExportedGameConfigsNormalizesNullCollections()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "exported.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 18,
              "GameConfigs": {
                "ABC123": {
                  "schemaVersion": 1,
                  "gameId": "ABC123",
                  "inputProfile": { "players": null },
                  "overrides": { "inputDevices": null }
                }
              }
            }
            """);

        Assert.True(AppSettingsStore.TryLoad(path, out AppSettings loaded, includeGameConfigs: false));

        Assert.NotNull(loaded.GetInputProfile("ABC123")?.Players);
        Assert.NotNull(loaded.GetInputProfile("ABC123")?.Players[0]);
    }

    [Fact]
    public void Load_SelfContainedExportWithDefaultIncludeGameConfigsKeepsCustomRecommendation()
    {
        using var temp = new TempDirectory();
        string exportPath = Path.Combine(temp.Path, "exported.json");
        var settings = new AppSettings();
        settings.SetGameConfigRecommendation(
            "ABC123",
            new GameTuningRecommendation(Overscan: new CropInsets(1, 2, 3, 4)));
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        Assert.True(AppSettingsStore.ExportSettings(settings, exportPath));

        AppSettings loaded = AppSettingsStore.Load(exportPath);

        Assert.False(Directory.Exists(Path.Combine(temp.Path, "game-configs")));
        Assert.True(loaded.TryGetGameConfigRecommendation("ABC123", out GameTuningRecommendation? recommendation));
        Assert.Equal(new CropInsets(1, 2, 3, 4), recommendation!.Overscan);
    }

    [Fact]
    public void Save_PreservesExternalEditWhenConfigOmitsTitle()
    {
        using var temp = new TempDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        string configPath = Path.Combine(configDirectory, "5282889F.json");
        File.WriteAllText(
            configPath,
            """
            {
              "schemaVersion": 1,
              "gameId": "5282889F",
              "overrides": { "renderer": "Vulkan" }
            }
            """);
        AppSettings loaded = AppSettingsStore.Load(settingsPath);
        File.WriteAllText(
            configPath,
            File.ReadAllText(configPath).Replace("\"Vulkan\"", "\"Software\"", StringComparison.Ordinal));

        loaded.BiosPath = "changed.bin";
        Assert.True(AppSettingsStore.Save(loaded, settingsPath));

        Assert.Contains("\"Software\"", File.ReadAllText(configPath), StringComparison.Ordinal);
    }

    [Fact]
    public void SaveToDifferentDirectory_LeavesNewerSchemaConfigUntouched()
    {
        using var temp = new TempDirectory();
        string profileSettings = Path.Combine(temp.Path, "profiles", "work", "settings.json");
        string configDirectory = Path.Combine(temp.Path, "profiles", "work", "game-configs");
        Directory.CreateDirectory(configDirectory);
        string configPath = Path.Combine(configDirectory, "ABC123.json");
        const string original = """
            {
              "schemaVersion": 2,
              "gameId": "ABC123",
              "futureField": "keep"
            }
            """;
        File.WriteAllText(configPath, original);
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");

        Assert.True(SettingsPersistence.Save(settings, profileSettings));

        Assert.Equal(original, File.ReadAllText(configPath));
        Assert.True(File.Exists(configPath + ".v2.bak"));
    }

    [Fact]
    public void HyphenatedGameId_RoundTripsThroughSettingsAndSaveStateLayout()
    {
        using var temp = new TempDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC-1234", "renderer", "Vulkan");

        Assert.True(SettingsPersistence.Save(settings, settingsPath));
        Assert.True(File.Exists(Path.Combine(temp.Path, "game-configs", "ABC-1234.json")));

        AppSettings loaded = AppSettingsStore.Load(settingsPath);
        Assert.Equal(VideoRendererKind.Vulkan, loaded.GetGameSettingsOverride("ABC-1234")?.Renderer);
        Assert.Equal("ABC-1234", SaveStateLayout.NormalizeGameId("ABC-1234"));
    }

    [Fact]
    public void PresentationFramePipeline_DynamicHighResolutionProviderRefreshesCrop()
    {
        bool[] highResolution = [false];
        var pipeline = new PresentationFramePipeline(() => highResolution[0]);
        pipeline.Configure(
            autoCropEnabled: false,
            manualCropSet: true,
            new CropInsets(4, 2, 6, 3),
            highResolution: false);
        VdlFrame frame = CreateFrame(320, 240);

        pipeline.Submit(frame, _ => { });
        Assert.Equal(310, pipeline.CurrentInfo.SourceWidth);
        Assert.Equal(235, pipeline.CurrentInfo.SourceHeight);

        highResolution[0] = true;
        pipeline.Submit(frame, _ => { });
        Assert.Equal(300, pipeline.CurrentInfo.SourceWidth);
        Assert.Equal(230, pipeline.CurrentInfo.SourceHeight);

        pipeline.InvalidateGeometry();
        Assert.Equal(default, pipeline.CurrentInfo);
    }

    [Fact]
    public void CompatibilityApply_NewProfileAppliesFreeDoCompatibleRecommendationOverGlobalTiming()
    {
        CompatibilityInfo info = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("Super Street Fighter II Turbo", null));
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(info, "5282889F");
        var settings = new AppSettings { CelTiming = CelTimingMode.OperaBusy };

        recommendation.Apply(settings, "5282889F");

        Assert.Equal(CelTimingMode.FreeDoCompatible, settings.GetGameProfile("5282889F")?.CelTiming);
        Assert.Equal(CelTimingMode.FreeDoCompatible, settings.CreateEffectiveForGame("5282889F").CelTiming);
    }

    [Fact]
    public void CreateEffectiveForGame_OverrideWinsOverStoredProfileForLegacyFields()
    {
        var settings = new AppSettings();
        settings.SetGameProfile(
            "ABC123",
            new GameProfile
            {
                Filter = VideoFilter.Accurate,
                FixMode = FixMode.BitTiming1,
                BiosMd5 = new string('a', 32),
                InputDevices = [nameof(InputDeviceType.Mouse)],
            });
        GameSettingsOverrides.Set(settings, "ABC123", "filter", "Crt");
        GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "0x00000002");
        GameSettingsOverrides.Set(settings, "ABC123", "bios", new string('b', 32));
        GameSettingsOverrides.Set(settings, "ABC123", "input-devices", "Joypad");

        AppSettings effective = settings.CreateEffectiveForGame("ABC123");

        Assert.Equal(VideoFilter.Crt, effective.ResolveFilter("ABC123"));
        Assert.Equal(FixMode.BitTiming2, effective.ResolveFixMode("ABC123"));
        Assert.Equal(new string('b', 32), effective.GetBiosOverride("ABC123"));
        Assert.Equal(nameof(InputDeviceType.Joypad), effective.ResolveInputDevices("ABC123")[0]);
    }

    [Fact]
    public void CreateEffectiveForGame_TrueHighResolutionForcesHighResolutionOn()
    {
        var settings = new AppSettings { TrueHighResolution = true, HighResolution = true };
        GameSettingsOverrides.Set(settings, "ABC123", "high-res", "false");

        AppSettings effective = settings.CreateEffectiveForGame("ABC123");

        Assert.True(effective.TrueHighResolution);
        Assert.True(effective.HighResolution);
    }

    private static VdlFrame CreateFrame(int width, int height)
    {
        var frame = new VdlFrame
        {
            SourceWidth = width,
            SourceHeight = height,
            PixelAspect = 0.5,
        };
        for (var line = 0; line < height; line++)
        {
            frame[line].Width = width;
            frame[line].PixelBuffer[..width].Fill(1);
        }

        return frame;
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-review-" + Guid.NewGuid().ToString("N"));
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
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
