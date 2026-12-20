using System;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Input;

namespace FiveDo.Tests.Host;

/// <summary>Covers the UX-40 compatibility catalog and recommendation application.</summary>
public sealed class CompatibilityCatalogTests
{
    [Fact]
    public void EmbeddedCatalog_FindsByTitleAndDiscName()
    {
        CompatibilityInfo? byTitle = CompatibilityCatalog.Default.Find("Crash 'n Burn", null);
        Assert.NotNull(byTitle);
        Assert.Equal("Good", byTitle.Grade);
        Assert.Contains("USA/Korea", byTitle.Notes, StringComparison.Ordinal);
        Assert.True(byTitle.RecommendedRegion is VideoRegion.Ntsc or VideoRegion.Pal1);

        CompatibilityInfo? byDisc = CompatibilityCatalog.Default.Find(
            null,
            @"C:\games\Crash 'n Burn (USA) (Not for Resale).chd");
        Assert.NotNull(byDisc);
        Assert.Equal(byTitle.Id, byDisc.Id);
    }

    [Fact]
    public void EmbeddedCatalog_ReturnsNullForUnknownTitles()
    {
        Assert.Null(CompatibilityCatalog.Default.Find("Definitely Not A 3DO Game", null));
        Assert.Null(CompatibilityCatalog.Default.Find(null, @"C:\games\unknown.bin"));
    }

    [Fact]
    public void Recommendation_AppliesPerGameOverrides()
    {
        CompatibilityInfo info = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("Crash 'n Burn", null));
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "F3AF1B13");
        var settings = new AppSettings();

        CompatibilityApplyResult result = recommendation.Apply(settings, "F3AF1B13");

        Assert.True(result.AnyApplied);
        Assert.Equal(info.RecommendedRegion, settings.GetRegionOverride("F3AF1B13"));
        Assert.Equal(FixMode.BitTiming1, settings.GetFixModeOverride("F3AF1B13"));
        Assert.Contains("region", result.Applied, StringComparer.Ordinal);
        Assert.Contains("fix mode", result.Applied, StringComparer.Ordinal);
    }

    [Fact]
    public void Recommendation_PreservesExplicitUserOverrides()
    {
        CompatibilityInfo info = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("Crash 'n Burn", null));
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "F3AF1B13");
        var settings = new AppSettings
        {
            Region = VideoRegion.Ntsc,
        };
        settings.SetRegionOverride("F3AF1B13", VideoRegion.Pal2);
        settings.SetBiosOverride("F3AF1B13", new string('a', 32));
        settings.SetFixModeOverride("F3AF1B13", FixMode.None);
        settings.SetInputDeviceOverride(
            "F3AF1B13",
            [nameof(InputDeviceType.Mouse), nameof(InputDeviceType.Joypad)]);

        CompatibilityApplyResult result = recommendation.Apply(settings, "F3AF1B13");

        Assert.Equal(VideoRegion.Pal2, settings.GetRegionOverride("F3AF1B13"));
        Assert.Equal(new string('a', 32), settings.GetBiosOverride("F3AF1B13"));
        Assert.Equal(FixMode.None, settings.GetFixModeOverride("F3AF1B13"));
        Assert.Equal(
            [
                nameof(InputDeviceType.Mouse),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
            ],
            settings.GetInputDeviceOverride("F3AF1B13"));
        Assert.Contains("region", result.Skipped, StringComparer.Ordinal);
        Assert.Contains("fix mode", result.Skipped, StringComparer.Ordinal);
    }

    [Fact]
    public void Recommendation_PreservesPerGameProfileExplicitFields()
    {
        var info = new CompatibilityInfo(
            "test",
            "Test",
            "Good",
            "rendered",
            "Notes.",
            "None.",
            "panafz10.bin",
            "51f2f43ae2f3508a14d9f56597e2d3ce",
            VideoRegion.Ntsc,
            [nameof(InputDeviceType.Mouse)],
            null,
            "2026-12-10");
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "F3AF1B13");
        var settings = new AppSettings();
        var profile = new GameProfile
        {
            BiosMd5 = new string('b', 32),
            FixMode = FixMode.None,
            InputDevices = [nameof(InputDeviceType.Mouse)],
        };
        settings.SetGameProfile("F3AF1B13", profile);

        CompatibilityApplyResult result = recommendation.Apply(settings, "F3AF1B13");

        GameProfile updated = Assert.IsType<GameProfile>(settings.GetGameProfile("F3AF1B13"));
        Assert.Equal(new string('b', 32), updated.BiosMd5);
        Assert.Equal(FixMode.None, updated.FixMode);
        Assert.Equal([nameof(InputDeviceType.Mouse)], updated.InputDevices);
        Assert.Contains("BIOS", result.Skipped, StringComparer.Ordinal);
        Assert.Contains("fix mode", result.Skipped, StringComparer.Ordinal);
        Assert.Contains("input devices", result.Skipped, StringComparer.Ordinal);
    }

    [Fact]
    public void JurassicPark_RecommendsOperaCelTiming()
    {
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find("Jurassic Park Interactive", null);
        Assert.NotNull(info);
        Assert.Equal(CelTimingMode.OperaBusy, info.RecommendedCelTiming);

        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(info, "12345678");
        var settings = new AppSettings();
        CompatibilityApplyResult result = recommendation.Apply(settings, "12345678");

        Assert.Contains("CEL timing", result.Applied, StringComparer.Ordinal);
        GameProfile? profile = settings.GetGameProfile("12345678");
        Assert.NotNull(profile);
        Assert.Equal(CelTimingMode.OperaBusy, profile.CelTiming);
    }

    [Fact]
    public void AutoBahn_RecommendsArm60AndOperaCelTiming()
    {
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find("AutoBahn Tokio", null);
        Assert.NotNull(info);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, info.RecommendedArmTiming);
        Assert.Equal(CelTimingMode.OperaBusy, info.RecommendedCelTiming);

        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "7DF1AD3E");
        Assert.Equal(ArmTimingMode.Arm60Datasheet, recommendation.RecommendedArmTiming);
        Assert.Equal(CelTimingMode.OperaBusy, recommendation.RecommendedCelTiming);

        var settings = new AppSettings();
        CompatibilityApplyResult result = recommendation.Apply(settings, "7DF1AD3E");

        Assert.Contains("ARM timing", result.Applied, StringComparer.Ordinal);
        Assert.Contains("CEL timing", result.Applied, StringComparer.Ordinal);
        GameProfile? profile = settings.GetGameProfile("7DF1AD3E");
        Assert.NotNull(profile);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, profile.ArmTiming);
        Assert.Equal(CelTimingMode.OperaBusy, profile.CelTiming);
        Assert.Equal(ClioTimerMode.FreeDoCompatible, profile.ClioTimers);
        Assert.Equal(CdromTimingMode.FreeDoCompatible, profile.CdromTiming);
        Assert.Equal(CdSpeed.X2, profile.CdSpeed);
    }

    [Fact]
    public void Recommendation_UpdatesAnExistingDefaultProfileAndPreservesOtherFields()
    {
        CompatibilityInfo info = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("AutoBahn Tokio", null));
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "7DF1AD3E");
        var settings = new AppSettings();
        settings.SetGameProfile(
            "7DF1AD3E",
            new GameProfile { ClioTimers = ClioTimerMode.OperaScheduler });

        CompatibilityApplyResult result = recommendation.Apply(settings, "7DF1AD3E");

        GameProfile profile = Assert.IsType<GameProfile>(settings.GetGameProfile("7DF1AD3E"));
        Assert.Equal(ArmTimingMode.Arm60Datasheet, profile.ArmTiming);
        Assert.Equal(CelTimingMode.OperaBusy, profile.CelTiming);
        Assert.Equal(ClioTimerMode.OperaScheduler, profile.ClioTimers);
        Assert.Equal(EmulationProfile.Custom, profile.Profile);
        Assert.Contains("ARM timing", result.Applied, StringComparer.Ordinal);
        Assert.Contains("CEL timing", result.Applied, StringComparer.Ordinal);

        CompatibilityApplyResult repeated = recommendation.Apply(settings, "7DF1AD3E");
        Assert.False(repeated.AnyApplied);
        Assert.Contains("ARM timing", repeated.Skipped, StringComparer.Ordinal);
        Assert.Contains("CEL timing", repeated.Skipped, StringComparer.Ordinal);
    }

    [Fact]
    public void AutoGameFixes_AppliesAutoBahnTimingWithoutMutatingLiveSettings()
    {
        var settings = new AppSettings();
        AppSettings effective = settings.CreateEffectiveForGame(
            "7df1ad3e67c1a66c92899ef2d1da3161");

        Assert.Equal(ArmTimingMode.Arm60Datasheet, effective.ArmTiming);
        Assert.Equal(CelTimingMode.OperaBusy, effective.CelTiming);
        Assert.Equal(ClioTimerMode.FreeDoCompatible, effective.ClioTimers);
        Assert.Equal(CdromTimingMode.FreeDoCompatible, effective.CdromTiming);
        Assert.Equal(EmulationProfile.Custom, effective.Profile);
        Assert.Equal(ArmTimingMode.FreeDoCompatible, settings.ArmTiming);
        Assert.Equal(CelTimingMode.FreeDoCompatible, settings.CelTiming);

        settings.AutoGameFixes = false;
        AppSettings disabled = settings.CreateEffectiveForGame("7DF1AD3E");
        Assert.Equal(ArmTimingMode.FreeDoCompatible, disabled.ArmTiming);
        Assert.Equal(CelTimingMode.FreeDoCompatible, disabled.CelTiming);

        settings.AutoGameFixes = true;
        settings.SetGameProfile(
            "7DF1AD3E",
            new GameProfile
            {
                ArmTiming = ArmTimingMode.FreeDoCompatible,
                CelTiming = CelTimingMode.FreeDoCompatible,
            });
        AppSettings explicitProfile = settings.CreateEffectiveForGame("7DF1AD3E");
        Assert.Equal(ArmTimingMode.FreeDoCompatible, explicitProfile.ArmTiming);
        Assert.Equal(CelTimingMode.FreeDoCompatible, explicitProfile.CelTiming);
    }

    [Fact]
    public void EyeOfTyphoon_RecommendsLeftRightAndBottomOverscanCrop()
    {
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find("Eye of Typhoon, The", null);
        Assert.NotNull(info);
        Assert.Equal(new CropInsets(4, 0, 9, 4), info.RecommendedOverscan);
        foreach (var gameId in new[] { "F172CAB6", "52B81082", "11E49BBD" })
        {
            Assert.Equal(
                new CropInsets(4, 0, 9, 4),
                GameTuningRecommendations.ForGameId(gameId)!.Overscan);
        }

        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "F172CAB6");
        Assert.Equal(new CropInsets(4, 0, 9, 4), recommendation.RecommendedOverscan);

        var settings = new AppSettings();
        CompatibilityApplyResult result = recommendation.Apply(settings, "F172CAB6");

        Assert.Contains("overscan", result.Applied, StringComparer.Ordinal);
        GameProfile? profile = settings.GetGameProfile("F172CAB6");
        Assert.NotNull(profile);
        Assert.Equal(new CropInsets(4, 0, 9, 4), profile.Overscan);
        Assert.Equal(ArmTimingMode.FreeDoCompatible, profile.ArmTiming);
        Assert.Equal(CelTimingMode.FreeDoCompatible, profile.CelTiming);

        var preserved = new AppSettings();
        preserved.SetGameProfile("F172CAB6", new GameProfile { Overscan = CropInsets.None });
        CompatibilityApplyResult preservedResult = recommendation.Apply(preserved, "F172CAB6");
        Assert.Contains("overscan", preservedResult.Skipped, StringComparer.Ordinal);
        Assert.Equal(CropInsets.None, preserved.GetGameProfile("F172CAB6")!.Overscan);

        var withGlobalCrop = new AppSettings();
        withGlobalCrop.SetOverscan(new CropInsets(1, 1, 1, 1));
        CompatibilityApplyResult withGlobalResult = recommendation.Apply(withGlobalCrop, "F172CAB6");
        Assert.Contains("overscan", withGlobalResult.Applied, StringComparer.Ordinal);
        Assert.Equal(new CropInsets(4, 0, 9, 4), withGlobalCrop.GetGameProfile("F172CAB6")!.Overscan);
    }

    [Fact]
    public void AutoGameFixes_AppliesEyeOfTyphoonCropUnlessAProfileOverridesIt()
    {
        var settings = new AppSettings();
        Assert.True(settings.TryResolveManualCrop(
            "f172cab6b85ea1d46cb89ca4b629baba",
            out CropInsets recommended));
        Assert.Equal(new CropInsets(4, 0, 9, 4), recommended);
        Assert.Equal(
            new CropInsets(4, 0, 9, 4),
            settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());

        settings.AutoGameFixes = false;
        Assert.False(settings.TryResolveManualCrop("F172CAB6", out _));

        settings.AutoGameFixes = true;
        settings.SetGameProfile("F172CAB6", new GameProfile { Overscan = CropInsets.None });
        Assert.True(settings.TryResolveManualCrop("F172CAB6", out CropInsets none));
        Assert.Equal(CropInsets.None, none);
        Assert.Equal(CropInsets.None, settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());

        settings.SetGameProfile(
            "F172CAB6",
            new GameProfile { Overscan = new CropInsets(1, 2, 3, 4) });
        Assert.True(settings.TryResolveManualCrop("F172CAB6", out CropInsets custom));
        Assert.Equal(new CropInsets(1, 2, 3, 4), custom);

        settings.SetGameProfile("F172CAB6", new GameProfile { Overscan = null });
        Assert.False(settings.TryResolveManualCrop("F172CAB6", out _));
    }

    [Fact]
    public void Recommendation_AppliesArmTimingAndOverscanCarriedByCompatibilityInfo()
    {
        var info = new CompatibilityInfo(
            "test",
            "Test",
            "Good",
            "rendered",
            "Notes.",
            "None.",
            "panafz10.bin",
            null,
            VideoRegion.Ntsc,
            [],
            null,
            "2026-12-15",
            ArmTimingMode.Arm60Datasheet,
            new CropInsets(4, 0, 0, 4));
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "12345678");
        var settings = new AppSettings();

        CompatibilityApplyResult result = recommendation.Apply(settings, "12345678");

        GameProfile profile = Assert.IsType<GameProfile>(settings.GetGameProfile("12345678"));
        Assert.Equal(ArmTimingMode.Arm60Datasheet, profile.ArmTiming);
        Assert.Equal(new CropInsets(4, 0, 0, 4), profile.Overscan);
        Assert.Contains("ARM timing", result.Applied, StringComparer.Ordinal);
        Assert.Contains("overscan", result.Applied, StringComparer.Ordinal);
    }

    [Fact]
    public void StreetFighterII_RecommendsFreeDoCelTimingForIntroSync()
    {
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find(
            "Super Street Fighter II Turbo",
            null);
        Assert.NotNull(info);
        Assert.Equal(CelTimingMode.FreeDoCompatible, info.RecommendedCelTiming);
        Assert.Equal(new CropInsets(16, 8, 16, 8), info.RecommendedOverscan);

        var settings = new AppSettings
        {
            Profile = EmulationProfile.Accuracy,
            ArmTiming = ArmTimingMode.Arm60Datasheet,
            ClioTimers = ClioTimerMode.OperaScheduler,
            CelTiming = CelTimingMode.OperaBusy,
            CdromTiming = CdromTimingMode.OperaCycleBased,
        };
        AppSettings effective = settings.CreateEffectiveForGame("5282889F");
        Assert.Equal(CelTimingMode.FreeDoCompatible, effective.CelTiming);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, effective.ArmTiming);
        Assert.Equal(ClioTimerMode.OperaScheduler, effective.ClioTimers);
        Assert.Equal(CdromTimingMode.OperaCycleBased, effective.CdromTiming);
        Assert.Equal(new CropInsets(16, 8, 16, 8), effective.ResolveOverscan());
        Assert.Equal(CelTimingMode.OperaBusy, settings.CelTiming);

        settings.AutoGameFixes = false;
        AppSettings disabled = settings.CreateEffectiveForGame("5282889F");
        Assert.Equal(CelTimingMode.OperaBusy, disabled.CelTiming);
        Assert.Equal(CropInsets.None, disabled.ResolveOverscan());

        settings.AutoGameFixes = true;
        settings.SetGameProfile(
            "5282889F",
            new GameProfile { CelTiming = CelTimingMode.OperaBusy });
        Assert.Equal(
            CelTimingMode.OperaBusy,
            settings.CreateEffectiveForGame("5282889F").CelTiming);
    }

    [Fact]
    public void StreetFighterII_AppliesOverscanCropForEveryRelease()
    {
        var expected = new CropInsets(16, 8, 16, 8);
        string[] gameIds =
        [
            "07C32F10",
            "5282889F",
            "CE57F905",
            "DBB419FA",
            "7340307E",
        ];

        foreach (var gameId in gameIds)
        {
            GameTuningRecommendation? recommendation = GameTuningRecommendations.ForGameId(gameId);
            Assert.NotNull(recommendation);
            Assert.Equal(CelTimingMode.FreeDoCompatible, recommendation.CelTiming);
            Assert.Equal(expected, recommendation.Overscan);

            var settings = new AppSettings();
            Assert.True(settings.TryResolveManualCrop(gameId, out CropInsets crop));
            Assert.Equal(expected, crop);
            Assert.Equal(expected, settings.CreateEffectiveForGame(gameId).ResolveOverscan());
            Assert.Equal(CropInsets.None, settings.ResolveOverscan());

            settings.AutoGameFixes = false;
            Assert.False(settings.TryResolveManualCrop(gameId, out _));
            Assert.Equal(CropInsets.None, settings.CreateEffectiveForGame(gameId).ResolveOverscan());

            settings.AutoGameFixes = true;
            GameSettingsOverrides.Set(settings, gameId, "overscan", "0,0,0,0");
            Assert.True(settings.TryResolveManualCrop(gameId, out CropInsets disabled));
            Assert.Equal(CropInsets.None, disabled);
            Assert.Equal(CropInsets.None, settings.CreateEffectiveForGame(gameId).ResolveOverscan());
        }
    }

    [Fact]
    public void StreetFighterIIConfig_MatchesTurboAndXCatalogTitles()
    {
        var expected = new CropInsets(16, 8, 16, 8);
        CompatibilityInfo? turbo = CompatibilityCatalog.Default.Find(
            "Super Street Fighter II Turbo",
            null);
        CompatibilityInfo? x = CompatibilityCatalog.Default.Find(
            "Super Street Fighter II X - Grand Master Challenge",
            null);
        Assert.NotNull(turbo);
        Assert.NotNull(x);
        Assert.Equal(expected, turbo.RecommendedOverscan);
        Assert.Equal(expected, x.RecommendedOverscan);
        Assert.Equal(
            expected,
            GameTuningRecommendations
                .ForTitle("Super Street Fighter II X - Grand Master Challenge")?
                .Overscan);
    }

    [Fact]
    public void BundledGameConfigFiles_LoadEveryCuratedGameWithoutEmbedding()
    {
        var files = GameTuningRecommendations.BundledFilePaths();
        Assert.Equal(10, files.Count);
        Assert.Contains(files, path => path.EndsWith("7DF1AD3E.json", StringComparison.Ordinal));
        Assert.Contains(files, path => path.EndsWith("634269C2.json", StringComparison.Ordinal));
        Assert.Contains(files, path => path.EndsWith("F172CAB6.json", StringComparison.Ordinal));
        Assert.Contains(files, path => path.EndsWith("5282889F.json", StringComparison.Ordinal));
        Assert.Contains(files, path => path.EndsWith("7340307E.json", StringComparison.Ordinal));
        Assert.DoesNotContain(
            typeof(GameTuningRecommendations).Assembly.GetManifestResourceNames(),
            name => name.StartsWith("FiveDo.Host.GameConfigs.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("7DF1AD3E")]
    [InlineData("7df1ad3e67c1a66c92899ef2d1da3161")]
    [InlineData("F172CAB6")]
    [InlineData("11E49BBD828306056AD018DF74A3752A")]
    [InlineData("52B81082D27AD5C313A5E7D963034273")]
    [InlineData("07C32F10")]
    [InlineData("5282889F1A84CDD0D4656B83605BFB3E")]
    [InlineData("CE57F905")]
    [InlineData("DBB419FA")]
    [InlineData("7340307E")]
    public void GameTuningRecommendations_MatchesFullAndShortIds(string gameId)
    {
        Assert.NotNull(GameTuningRecommendations.ForGameId(gameId));
        Assert.Null(GameTuningRecommendations.ForGameId("00000000"));
    }

    [Fact]
    public void CompatibilityPanel_UsesConfiguredRecommendationInsteadOfBundledDefault()
    {
        CompatibilityInfo info = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("Super Street Fighter II Turbo", null));
        var settings = new AppSettings();
        settings.SetGameConfigRecommendation(
            "5282889F",
            new GameTuningRecommendation(
                CelTiming: CelTimingMode.OperaBusy,
                Overscan: new CropInsets(1, 2, 3, 4)));

        CompatibilityRecommendation configured = CompatibilityRecommendation.Create(
            info,
            "5282889F",
            settings);
        Assert.Equal(CelTimingMode.OperaBusy, configured.RecommendedCelTiming);
        Assert.Equal(new CropInsets(1, 2, 3, 4), configured.RecommendedOverscan);

        settings.SetGameConfigRecommendation("5282889F", null);
        CompatibilityRecommendation removed = CompatibilityRecommendation.Create(
            info,
            "5282889F",
            settings);
        Assert.Null(removed.RecommendedCelTiming);
        Assert.Null(removed.RecommendedOverscan);
    }

    [Fact]
    public void Recommendation_SkipsExplicitOverscanOverrideAndStoredProfileRegion()
    {
        CompatibilityInfo info = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("Eye of Typhoon, The", null));
        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            "F172CAB6");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "F172CAB6", "overscan", "0,0,0,0");

        CompatibilityApplyResult result = recommendation.Apply(settings, "F172CAB6");

        Assert.Contains("overscan", result.Skipped, StringComparer.Ordinal);
        Assert.Null(settings.GetGameProfile("F172CAB6")?.Overscan);

        CompatibilityInfo crashInfo = Assert.IsType<CompatibilityInfo>(
            CompatibilityCatalog.Default.Find("Crash 'n Burn", null));
        CompatibilityRecommendation crashRecommendation = CompatibilityRecommendation.Create(
            crashInfo,
            "F3AF1B13");
        var withProfile = new AppSettings();
        withProfile.SetGameProfile("F3AF1B13", new GameProfile { Region = VideoRegion.Pal1 });

        CompatibilityApplyResult profileResult = crashRecommendation.Apply(withProfile, "F3AF1B13");

        Assert.Contains("region", profileResult.Skipped, StringComparer.Ordinal);
        Assert.Null(withProfile.GetRegionOverride("F3AF1B13"));
        Assert.Equal(VideoRegion.Pal1, withProfile.GetGameProfile("F3AF1B13")!.Region);
        Assert.Equal(
            VideoRegion.Pal1,
            withProfile.CreateEffectiveForGame("F3AF1B13").Region);
    }

    [Fact]
    public void ArcadeNotes_RecommendArcadeLightgun()
    {
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find("Crime Patrol", null);
        Assert.NotNull(info);
        Assert.NotEmpty(info.RecommendedInputDevices);
        Assert.Equal(nameof(InputDeviceType.ArcadeLightgun), info.RecommendedInputDevices[0]);
    }

    [Fact]
    public void AllCatalogEntriesHaveTitleAndGrade()
    {
        Assert.NotEmpty(CompatibilityCatalog.Default.Games);
        foreach (CompatibilityInfo info in CompatibilityCatalog.Default.Games)
        {
            Assert.False(string.IsNullOrWhiteSpace(info.Id));
            Assert.False(string.IsNullOrWhiteSpace(info.Title));
            Assert.False(string.IsNullOrWhiteSpace(info.Grade));
        }
    }
}
