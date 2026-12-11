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
