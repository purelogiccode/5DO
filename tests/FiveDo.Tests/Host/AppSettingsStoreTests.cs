using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Achievements.Models;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Tests.Host;

public sealed class AppSettingsStoreTests
{
    [Fact]
    public void Load_MigratesAnUnversionedFileAndStampsTheCurrentVersion()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"PreferOpenGl":false,"CpuClockMultiplier":9.0}""");

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
        Assert.Equal(VideoRendererKind.Software, settings.Renderer);
        Assert.Equal(1.0, settings.CpuClockMultiplier);
    }

    [Fact]
    public void Load_JsonNullRootUsesDefaultsWithoutThrowing()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, "null");

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
        Assert.False(AppSettingsStore.Inspect(path).Valid);
    }

    [Fact]
    public void Load_DefaultsAnOlderFileToTheSystemLocale()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"SettingsVersion":7,"BiosPath":"old.bin"}""");

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal("system", settings.Language);
        Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
    }

    [Fact]
    public void Load_ClampsPerformanceOverlayOptionsAndRoundtripsThem()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 12,
              "ShowOverlay": true,
              "ShowOverlayGraph": false,
              "ShowOverlayStages": false,
              "OverlayOffsetX": 99999,
              "OverlayOffsetY": -99999,
              "OverlayOpacity": 5,
              "OverlayScale": 0.1
            }
            """);

        AppSettings clamped = AppSettingsStore.Load(path);

        Assert.True(clamped.ShowOverlay);
        Assert.False(clamped.ShowOverlayGraph);
        Assert.False(clamped.ShowOverlayStages);
        Assert.Equal(AppSettings.MaxOverlayOffset, clamped.OverlayOffsetX);
        Assert.Equal(-AppSettings.MaxOverlayOffset, clamped.OverlayOffsetY);
        Assert.Equal(AppSettings.MaxOverlayOpacity, clamped.OverlayOpacity);
        Assert.Equal(AppSettings.MinOverlayScale, clamped.OverlayScale);

        clamped.OverlayOffsetX = -12.5;
        clamped.OverlayOffsetY = 34.5;
        clamped.OverlayOpacity = 0.65;
        clamped.OverlayScale = 1.5;
        clamped.ShowOverlayGraph = true;
        clamped.ShowOverlayStages = true;
        AppSettingsStore.Save(clamped, path);

        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal(-12.5, loaded.OverlayOffsetX);
        Assert.Equal(34.5, loaded.OverlayOffsetY);
        Assert.Equal(0.65, loaded.OverlayOpacity);
        Assert.Equal(1.5, loaded.OverlayScale);
        Assert.True(loaded.ShowOverlayGraph);
        Assert.True(loaded.ShowOverlayStages);
    }

    [Fact]
    public void Load_NormalizesNullCollectionsAndInvalidPresentationValues()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 10,
              "RecentDiscs": null,
              "LibraryFolders": null,
              "FixModeOverrides": null,
              "FilterOverrides": null,
              "RegionOverrides": null,
              "InputDevices": null,
              "BiosOverrides": { "ABCD1234": "", "EFGH5678": null },
              "Bloom": 2.0,
              "FsrSharpness": -1.0,
              "CustomAspect": 0.0,
              "Filter": 99,
              "Aspect": 99,
              "Deinterlace": 99,
              "FrameSkip": 99
            }
            """);

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.NotNull(settings.RecentDiscs);
        Assert.NotNull(settings.LibraryFolders);
        Assert.NotNull(settings.FixModeOverrides);
        Assert.NotNull(settings.FilterOverrides);
        Assert.NotNull(settings.RegionOverrides);
        Assert.Equal(8, settings.InputDevices.Count);
        Assert.Empty(settings.BiosOverrides);
        Assert.Equal(0.35f, settings.Bloom);
        Assert.Equal(0.8f, settings.FsrSharpness);
        Assert.Equal(4.0 / 3.0, settings.CustomAspect);
        Assert.Equal(VideoFilter.SharpBilinear, settings.Filter);
        Assert.Equal(AspectMode.FourThree, settings.Aspect);
        Assert.Equal(DeinterlaceMode.Auto, settings.Deinterlace);
        Assert.Equal(FrameSkipMode.Auto, settings.FrameSkip);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsTheUiLocale()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings { Language = "de" };

        Assert.True(AppSettingsStore.Save(settings, path));
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal("de", loaded.Language);
        Assert.Equal(AppSettings.CurrentVersion, loaded.SettingsVersion);
    }

    [Fact]
    public void Load_BacksUpAMalformedFileAndUsesDefaults()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string invalid = "{ this is not json";
        File.WriteAllText(path, invalid);

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
        string backup = Assert.Single(Directory.GetFiles(temp.Path, "settings.json.invalid-*.bak"));
        Assert.Equal(invalid, File.ReadAllText(backup));
    }

    [Fact]
    public void Load_BacksUpANewerSchemaFileAndUsesTheSupportedDefaults()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string newer = """{"SettingsVersion":99,"BiosPath":"future.bin"}""";
        File.WriteAllText(path, newer);

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
        Assert.Equal("future.bin", settings.BiosPath);
        string backup = path + ".v99.bak";
        Assert.True(File.Exists(backup));
        Assert.Equal(newer, File.ReadAllText(backup));
        Assert.Equal(newer, File.ReadAllText(path));
    }

    [Fact]
    public void Load_UsesDefaultsWhenTheFileCannotBeRead()
    {
        if (!OperatingSystem.IsWindows())
        {
            // FileShare.None is enforced for managed readers on Windows only.
            return;
        }

        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string json = """{"SettingsVersion":7,"BiosPath":"locked.bin"}""";
        File.WriteAllText(path, json);

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            AppSettings settings = AppSettingsStore.Load(path);

            Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
            Assert.NotEqual("locked.bin", settings.BiosPath, StringComparer.Ordinal);
        }

        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void Load_BacksUpTheMalformedPlayersFixtureAndUsesDefaults()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string malformed = """
            {
              "SettingsVersion": 7,
              "Input": {
                "Players": [
                  "@{Name=Player 1; Keyboard=; Gamepad=}"
                ]
              }
            }
            """;
        File.WriteAllText(path, malformed);

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(AppSettings.CurrentVersion, settings.SettingsVersion);
        Assert.NotNull(settings.Input);
        Assert.Equal(PbusEncoder.MaxPorts, settings.Input.Players.Length);
        Assert.All(settings.Input.Players, player => Assert.NotNull(player));
        Assert.Single(Directory.GetFiles(temp.Path, "settings.json.invalid-*.bak"));
    }

    [Fact]
    public void Load_NormalizesNullAndShortPlayerArrays()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string json = """
            {
              "SettingsVersion": 7,
              "Input": {
                "Players": [
                  { "Name": null, "Keyboard": null, "Gamepad": null }
                ]
              }
            }
            """;
        File.WriteAllText(path, json);

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(PbusEncoder.MaxPorts, settings.Input.Players.Length);
        Assert.Equal("Player 1", settings.Input.Players[0].Name);
        Assert.NotNull(settings.Input.Players[0].Keyboard);
        Assert.NotNull(settings.Input.Players[0].Gamepad);
        Assert.Equal("Player 2", settings.Input.Players[1].Name);
        Assert.NotNull(settings.Input.Players[1].Keyboard);
        Assert.NotNull(settings.Input.Players[1].Gamepad);
    }

    [Fact]
    public void Save_WritesTheCurrentVersionAndRoundtrips()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            Renderer = VideoRendererKind.Vulkan,
            CpuClockMultiplier = 1.5,
            CdAudioVolume = 0.35f,
            CdAudioMuted = true,
            CheckForUpdates = false,
            LibraryCardSize = 256,
            LibraryViewMode = LibraryViewMode.CoverlessList,
            HideLightgunCrosshair = true,
            AllowUnsignedDiscs = true,
            RunAheadFrames = 2,
            FrameDelayFrames = 3,
            Vrr = true,
            AudioSyncMilliseconds = -40,
            AudioChannelSwap = true,
            AudioTimeStretchEnabled = true,
            AudioTimeStretchMaxSpeed = 3,
            AutoCrop = true,
            IpcControlEnabled = true,
        };

        AppSettingsStore.Save(settings, path);
        string json = File.ReadAllText(path);
        Assert.Contains($"\"SettingsVersion\": {AppSettings.CurrentVersion}", json, StringComparison.Ordinal);

        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.Equal(AppSettings.CurrentVersion, loaded.SettingsVersion);
        Assert.Equal(VideoRendererKind.Vulkan, loaded.Renderer);
        Assert.Equal(1.5, loaded.CpuClockMultiplier);
        Assert.Equal(0.35, loaded.CdAudioVolume, 3);
        Assert.True(loaded.CdAudioMuted);
        Assert.False(loaded.CheckForUpdates);
        Assert.Equal(256, loaded.LibraryCardSize);
        Assert.Equal(LibraryViewMode.CoverlessList, loaded.LibraryViewMode);
        Assert.True(loaded.HideLightgunCrosshair);
        Assert.True(loaded.AllowUnsignedDiscs);
        Assert.Equal(2, loaded.RunAheadFrames);
        Assert.Equal(3, loaded.FrameDelayFrames);
        Assert.True(loaded.Vrr);
        Assert.Equal(-40, loaded.AudioSyncMilliseconds);
        Assert.True(loaded.AudioChannelSwap);
        Assert.True(loaded.AudioTimeStretchEnabled);
        Assert.Equal(3, loaded.AudioTimeStretchMaxSpeed);
        Assert.True(loaded.AutoCrop);
        Assert.True(loaded.IpcControlEnabled);
    }

    [Fact]
    public void LibraryViewMode_DefaultsToGridForOlderFilesAndRoundtripsAllModes()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"SettingsVersion":18,"LibraryCardSize":200}""");

        Assert.Equal(LibraryViewMode.Grid, AppSettingsStore.Load(path).LibraryViewMode);

        foreach (LibraryViewMode mode in Enum.GetValues<LibraryViewMode>())
        {
            var settings = new AppSettings { LibraryViewMode = mode };
            Assert.True(AppSettingsStore.Save(settings, path));
            string json = File.ReadAllText(path);
            Assert.Contains($"\"LibraryViewMode\": \"{mode}\"", json, StringComparison.Ordinal);
            Assert.DoesNotContain("LibraryGridView", json, StringComparison.Ordinal);
            Assert.Equal(mode, AppSettingsStore.Load(path).LibraryViewMode);
        }
    }

    [Fact]
    public void LibraryViewMode_MigratesLegacyGridBoolAndNormalizesInvalidValues()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"SettingsVersion":19,"LibraryGridView":false}""");
        Assert.Equal(LibraryViewMode.List, AppSettingsStore.Load(path).LibraryViewMode);

        File.WriteAllText(path, """{"SettingsVersion":19,"LibraryGridView":true}""");
        Assert.Equal(LibraryViewMode.Grid, AppSettingsStore.Load(path).LibraryViewMode);

        File.WriteAllText(
            path,
            """{"SettingsVersion":19,"LibraryGridView":false,"LibraryViewMode":"CoverlessList"}""");
        Assert.Equal(LibraryViewMode.CoverlessList, AppSettingsStore.Load(path).LibraryViewMode);

        File.WriteAllText(path, """{"SettingsVersion":19,"LibraryViewMode":99}""");
        Assert.Equal(LibraryViewMode.Grid, AppSettingsStore.Load(path).LibraryViewMode);
    }

    [Fact]
    public void AutoGameFixes_DefaultsToEnabledAndRoundtripsDisabled()
    {
        Assert.True(new AppSettings().AutoGameFixes);

        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"SettingsVersion":19}""");
        Assert.True(AppSettingsStore.Load(path).AutoGameFixes);

        File.WriteAllText(path, """{"SettingsVersion":19,"AutoGameFixes":false}""");
        Assert.False(AppSettingsStore.Load(path).AutoGameFixes);

        var settings = new AppSettings();
        Assert.True(AppSettingsStore.Save(settings, path));
        Assert.True(AppSettingsStore.Load(path).AutoGameFixes);
    }

    [Fact]
    public void AutoCrop_DefaultsToDisabledAndPreservesExplicitValues()
    {
        Assert.False(new AppSettings().AutoCrop);

        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"SettingsVersion":19,"AutoCrop":true}""");
        Assert.True(AppSettingsStore.Load(path).AutoCrop);

        var settings = new AppSettings();
        Assert.True(AppSettingsStore.Save(settings, path));
        Assert.False(AppSettingsStore.Load(path).AutoCrop);
    }

    [Fact]
    public void IpcControlEnabled_DefaultsToOff()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");

        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.False(loaded.IpcControlEnabled);
    }

    [Fact]
    public void OdeRoot_RoundtripsAndResolvesOnlyExistingFolders()
    {
        using var temp = new TemporaryDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var odeRoot = Path.Combine(temp.Path, "ode");
        Directory.CreateDirectory(odeRoot);
        var settings = new AppSettings { OdeRoot = odeRoot };

        Assert.True(settings.TryResolveOdeRoot(out string resolved));
        Assert.Equal(Path.GetFullPath(odeRoot), resolved);
        Assert.True(AppSettingsStore.Save(settings, settingsPath));
        Assert.Equal(odeRoot, AppSettingsStore.Load(settingsPath).OdeRoot);

        settings.OdeRoot = Path.Combine(temp.Path, "missing");
        Assert.False(settings.TryResolveOdeRoot(out _));
        settings.OdeRoot = "   ";
        Assert.False(settings.TryResolveOdeRoot(out _));
        Assert.Equal(string.Empty, new AppSettings().OdeRoot);
    }

    [Fact]
    public void Load_DefaultsTheOdeRootWhenAnOlderFileDoesNotHaveIt()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"SettingsVersion":12,"BiosPath":"old.bin"}""");

        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal(string.Empty, loaded.OdeRoot);
    }

    [Fact]
    public void Load_ClampsAudioTimeStretchThreshold()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 12,
              "AudioTimeStretchEnabled": true,
              "AudioTimeStretchMaxSpeed": 99
            }
            """);

        AppSettings high = AppSettingsStore.Load(path);

        Assert.True(high.AudioTimeStretchEnabled);
        Assert.Equal(AppSettings.MaxAudioTimeStretchMaxSpeed, high.AudioTimeStretchMaxSpeed);

        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 12,
              "AudioTimeStretchMaxSpeed": 0
            }
            """);

        AppSettings low = AppSettingsStore.Load(path);

        Assert.Equal(AppSettings.MinAudioTimeStretchMaxSpeed, low.AudioTimeStretchMaxSpeed);
    }

    [Fact]
    public void Save_ReturnsFalseWhenTheDestinationCannotBeWritten()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        Directory.CreateDirectory(path);

        Assert.False(AppSettingsStore.Save(new AppSettings(), path));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }

    [Fact]
    public void Save_CopiesOverADeleteLockedDestination()
    {
        if (!OperatingSystem.IsWindows())
        {
            // The file-share semantics that block File.Move while allowing File.Copy
            // are only enforced on Windows.
            return;
        }

        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        Assert.True(AppSettingsStore.Save(new AppSettings { BiosPath = "old.bin" }, path));

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.True(AppSettingsStore.Save(new AppSettings { BiosPath = "new.bin" }, path));
        }

        Assert.Equal("new.bin", AppSettingsStore.Load(path).BiosPath);
    }

    [Fact]
    public void Load_ValidatesEnumerationsAndNumericRanges()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """{"SettingsVersion":1,"Renderer":9999,"CpuClockMultiplier":-1,"OsdOpacity":5.0,"OsdDurationMilliseconds":1,"CdAudioVolume":5.0,"LibraryCardSize":999,"RunAheadFrames":9,"FrameDelayFrames":99,"AudioSyncMilliseconds":9000,"SaveSlotCount":0,"RewindSeconds":1,"FastForwardMultiplier":99,"Volume":5.0}""");

        AppSettings settings = AppSettingsStore.Load(path);

        Assert.Equal(VideoRendererKind.OpenGl, settings.Renderer);
        Assert.Equal(1.0, settings.CpuClockMultiplier);
        Assert.InRange(settings.OsdOpacity, 0.1, 1.0);
        Assert.InRange(settings.OsdDurationMilliseconds, 250, 30_000);
        Assert.Equal(0.8, settings.CdAudioVolume, 3);
        Assert.Equal(AppSettings.DefaultLibraryCardSize, settings.LibraryCardSize);
        Assert.Equal(AppSettings.MaxRunAheadFrames, settings.RunAheadFrames);
        Assert.Equal(AppSettings.MaxFrameDelayFrames, settings.FrameDelayFrames);
        Assert.Equal(AppSettings.MaxAudioSyncMilliseconds, settings.AudioSyncMilliseconds);
        Assert.Equal(1, settings.SaveSlotCount);
        Assert.Equal(30, settings.RewindSeconds);
        Assert.Equal(10, settings.FastForwardMultiplier);
        Assert.Equal(1f, settings.Volume);
    }

    [Fact]
    public void ResolveAudioSyncMilliseconds_AllowsExpandedRangeAndRejectsOutsideValues()
    {
        var settings = new AppSettings { AudioSyncMilliseconds = AppSettings.MinAudioSyncMilliseconds };
        Assert.Equal(-512, settings.ResolveAudioSyncMilliseconds());

        settings.AudioSyncMilliseconds = AppSettings.MaxAudioSyncMilliseconds;
        Assert.Equal(512, settings.ResolveAudioSyncMilliseconds());

        settings.AudioSyncMilliseconds = AppSettings.MaxAudioSyncMilliseconds + 1;
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.ResolveAudioSyncMilliseconds());

        settings.AudioSyncMilliseconds = AppSettings.MinAudioSyncMilliseconds - 1;
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.ResolveAudioSyncMilliseconds());
    }

    [Fact]
    public void GameProfiles_RoundtripAndApplyByGameId()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            AutoGameFixes = true,
        };
        settings.SetGameProfile(
            "a1b2c3d4",
            new GameProfile
            {
                Profile = EmulationProfile.Accuracy,
                Region = VideoRegion.Pal1,
                ArmTiming = ArmTimingMode.Arm60Datasheet,
                ClioTimers = ClioTimerMode.OperaScheduler,
                CelTiming = CelTimingMode.OperaBusy,
                CdromTiming = CdromTimingMode.OperaCycleBased,
                CdSpeed = CdSpeed.X4,
                CpuClockMultiplier = 1.25,
                CdAudioVolume = 0.4f,
                CdAudioMuted = true,
                CheatBundle = "starter",
                Deinterlace = DeinterlaceMode.Weave,
                RunAheadFrames = 1,
                FrameDelayFrames = 2,
                Vrr = true,
                AudioSyncMilliseconds = 35,
            });

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);
        GameProfile? profile = loaded.GetGameProfile("A1B2C3D4");
        Assert.NotNull(profile);
        Assert.Equal(EmulationProfile.Accuracy, profile.Profile);
        Assert.Equal(VideoRegion.Pal1, profile.Region);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, profile.ArmTiming);
        Assert.Equal(CdSpeed.X4, profile.CdSpeed);
        Assert.True(profile.CdAudioMuted);
        Assert.Equal("starter", profile.CheatBundle);
        Assert.Equal(DeinterlaceMode.Weave, profile.Deinterlace);
        Assert.Equal(1, profile.RunAheadFrames);
        Assert.Equal(2, profile.FrameDelayFrames);
        Assert.True(profile.Vrr);
        Assert.Equal(35, profile.AudioSyncMilliseconds);

        Assert.True(loaded.ApplyGameProfile("a1b2c3d4"));
        Assert.Equal(VideoRegion.Pal1, loaded.Region);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, loaded.ArmTiming);
        Assert.Equal(ClioTimerMode.OperaScheduler, loaded.ClioTimers);
        Assert.Equal(1.25, loaded.CpuClockMultiplier);
        Assert.Equal(0.4, loaded.CdAudioVolume, 3);
        Assert.Equal(DeinterlaceMode.Weave, loaded.Deinterlace);
        Assert.Equal(1, loaded.RunAheadFrames);
        Assert.Equal(2, loaded.FrameDelayFrames);
        Assert.True(loaded.Vrr);
        Assert.Equal(35, loaded.AudioSyncMilliseconds);

        loaded.SetGameProfile("A1B2C3D4", null);
        Assert.Null(loaded.GetGameProfile("a1b2c3d4"));
    }

    [Fact]
    public void InputProfiles_RoundtripResolveAndRemoveByGameId()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        InputProfile gameProfile = InputProfile.CreateDefault();
        gameProfile.Players[0].Keyboard.Clear();
        gameProfile.Players[0].Keyboard["Q"] = ControllerButton.A;
        settings.SetInputProfile("a1b2c3d4", gameProfile);

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);
        InputProfile? profile = loaded.GetInputProfile("A1B2C3D4");
        Assert.NotNull(profile);
        Assert.Equal(ControllerButton.A, profile.Players[0].Keyboard["Q"]);
        Assert.Equal(profile, loaded.ResolveInputProfile("a1b2c3d4"));
        Assert.Equal(loaded.Input, loaded.ResolveInputProfile("ffffffff"));

        loaded.SetInputProfile("A1B2C3D4", null);
        Assert.Null(loaded.GetInputProfile("a1b2c3d4"));
        Assert.Equal(loaded.Input, loaded.ResolveInputProfile("a1b2c3d4"));
    }

    [Fact]
    public void DeviceProfiles_RoundtripInPerGameInputProfilesAndMigrateSchema15()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var device = new GamepadDeviceInfo(
            "evdev:0003:054c:0ce6:0100:serial-1",
            GamepadBackendKind.Evdev,
            "DualSense");
        var settings = new AppSettings();
        InputProfile gameProfile = InputProfile.CreateDefault();
        gameProfile.SetDeviceProfile(GamepadDeviceProfile.Create(
            device,
            player: 3,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.C }));
        settings.SetInputProfile("A1B2C3D4", gameProfile);

        AppSettingsStore.Save(settings, path);
        Assert.Contains(
            $"\"SettingsVersion\": {AppSettings.CurrentVersion}",
            File.ReadAllText(path),
            StringComparison.Ordinal);
        AppSettings loaded = AppSettingsStore.Load(path);
        InputProfile? restoredGame = loaded.GetInputProfile("a1b2c3d4");
        Assert.NotNull(restoredGame);
        GamepadDeviceProfile? restored = restoredGame.GetDeviceProfile(device.DeviceId);
        Assert.NotNull(restored);
        Assert.Equal(3, restored.Player);
        Assert.Equal(ControllerButton.C, restored.Gamepad!["South"]);

        // A schema-15 file has no DeviceProfiles map; loading it keeps the existing
        // bindings, adds the empty map, and stamps the current schema.
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 15,
              "Input": {
                "Players": [
                  { "Name": "Player 1", "Keyboard": { "Z": "A" }, "Gamepad": { "South": "B" } }
                ]
              }
            }
            """);
        AppSettings migrated = AppSettingsStore.Load(path);
        Assert.Equal(AppSettings.CurrentVersion, migrated.SettingsVersion);
        Assert.Empty(migrated.Input.DeviceProfiles);
        Assert.Equal(ControllerButton.B, migrated.Input.Players[0].Gamepad["South"]);
    }

    [Fact]
    public void DiscPatchProfiles_RoundtripAndApplyByGameId()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        settings.SetDiscPatchProfile(
            "a1b2c3d4",
            new DiscPatchProfile
            {
                GameName = "Test Game",
                PatchPath = @"C:\patches\translation.bps",
                OutputPath = @"C:\games\test-patched.iso",
                SourceSha256 = new string('a', 64),
                TargetSha256 = new string('b', 64),
                LastUsedUtc = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc),
            });

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);
        DiscPatchProfile? profile = loaded.GetDiscPatchProfile("A1B2C3D4");
        Assert.NotNull(profile);
        Assert.Equal("Test Game", profile.GameName);
        Assert.Equal(@"C:\patches\translation.bps", profile.PatchPath);
        Assert.Equal(new string('a', 64), profile.SourceSha256);
        Assert.Equal(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc), profile.LastUsedUtc);

        loaded.SetDiscPatchProfile("A1B2C3D4", null);
        Assert.Null(loaded.GetDiscPatchProfile("a1b2c3d4"));
    }

    [Fact]
    public void ResolveInputDevices_UsesDatabaseDefaults()
    {
        var settings = new AppSettings();

        Assert.Equal("Joypad", settings.ResolveInputDevices("E8FBE61C")[0]);
        Assert.Equal("Lightgun", settings.ResolveInputDevices("E8FBE61C")[1]);
        Assert.Equal(
            "Joypad",
            settings.ResolveInputDevices("E8FBE61CA2232EC73B71D3524CE00567")[0]);
        Assert.Equal(
            "Lightgun",
            settings.ResolveInputDevices("E8FBE61CA2232EC73B71D3524CE00567")[1]);
        Assert.Equal("Joypad", settings.ResolveInputDevices("CF43E695")[0]);
        Assert.Equal("Joypad", settings.ResolveInputDevices("CF43E695")[1]);
        Assert.Equal("Joypad", settings.ResolveInputDevices("CF43E6953AC0F5012D8E674D5BACF15D")[0]);
        Assert.Equal("Joypad", settings.ResolveInputDevices("CF43E6953AC0F5012D8E674D5BACF15D")[1]);
        Assert.Equal("OrbatakTrackball", settings.ResolveInputDevices("B6B3F5B2")[0]);
        Assert.False(settings.EnsureAutoInputDeviceOverride("E8FBE61C", "Crime Patrol"));
        Assert.False(settings.EnsureAutoInputDeviceOverride(
            "E8FBE61CA2232EC73B71D3524CE00567",
            "Crime Patrol"));
        Assert.Null(settings.GetInputDeviceOverride("E8FBE61C"));
    }

    [Fact]
    public void MigrateLegacyInputDeviceOverrides_RemovesTheOldGunOnlySeed()
    {
        var settings = new AppSettings();
        settings.SetInputDeviceOverride(
            "E8FBE61C",
            ["Lightgun", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad"]);

        settings.MigrateLegacyInputDeviceOverrides();

        Assert.Null(settings.GetInputDeviceOverride("E8FBE61C"));
        Assert.Equal("Joypad", settings.ResolveInputDevices("E8FBE61C")[0]);
        Assert.Equal("Lightgun", settings.ResolveInputDevices("E8FBE61C")[1]);

        settings.SetInputDeviceOverride(
            "CF43E695",
            ["Lightgun", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad"]);
        settings.MigrateLegacyInputDeviceOverrides();
        Assert.Null(settings.GetInputDeviceOverride("CF43E695"));
        Assert.Equal("Joypad", settings.ResolveInputDevices("CF43E695")[0]);
        Assert.Equal("Joypad", settings.ResolveInputDevices("CF43E695")[1]);

        settings.SetInputDeviceOverride(
            "11111111",
            ["Mouse", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad"]);
        settings.MigrateLegacyInputDeviceOverrides();
        Assert.NotNull(settings.GetInputDeviceOverride("11111111"));
    }

    [Fact]
    public void Load_MigratesLegacyInputDeviceOverridesOnlyOnce()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string legacyJson = """
            {
              "SettingsVersion": 9,
              "InputDeviceOverrides": {
                "E8FBE61C": ["Lightgun", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad"]
              }
            }
            """;
        File.WriteAllText(path, legacyJson);

        AppSettings migrated = AppSettingsStore.Load(path);
        Assert.Equal(AppSettings.CurrentVersion, migrated.SettingsVersion);
        Assert.Null(migrated.GetInputDeviceOverride("E8FBE61C"));

        // A new explicit override must survive the next load; the legacy migration
        // ran once for the pre-schema-10 file and must not keep deleting it.
        migrated.SetInputDeviceOverride(
            "E8FBE61C",
            ["Lightgun", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad"]);
        Assert.True(AppSettingsStore.Save(migrated, path));

        AppSettings reloaded = AppSettingsStore.Load(path);
        Assert.Equal("Lightgun", reloaded.GetInputDeviceOverride("E8FBE61C")![0]);
    }

    [Fact]
    public void GameProfileClone_IsIndependent()
    {
        var profile = new GameProfile
        {
            InputDevices = ["Lightgun", "Joypad"],
            CheatBundle = "starter",
        };

        GameProfile clone = profile.Clone();
        clone.InputDevices[0] = "Mouse";
        clone.CheatBundle = "other";

        Assert.Equal("Lightgun", profile.InputDevices[0]);
        Assert.Equal("starter", profile.CheatBundle);
    }

    [Fact]
    public void GameProfileChanges_ApplyToEffectiveSettingsImmediately()
    {
        var settings = new AppSettings();
        settings.SetGameProfile(
            "a1b2c3d4",
            new GameProfile
            {
                Filter = VideoFilter.Crt,
                InputDevices = ["Mouse", "Joypad"],
                FixMode = FixMode.BitTiming1,
                BiosMd5 = "0123456789abcdef0123456789abcdef",
                RunAheadFrames = 2,
                FrameDelayFrames = 1,
                Vrr = true,
                AudioSyncMilliseconds = -25,
            });

        AppSettings first = settings.CreateEffectiveForGame("A1B2C3D4");
        Assert.Equal(2, first.RunAheadFrames);
        Assert.Equal(1, first.FrameDelayFrames);
        Assert.True(first.Vrr);
        Assert.Equal(-25, first.AudioSyncMilliseconds);
        Assert.Equal(VideoFilter.Crt, first.ResolveFilter("A1B2C3D4"));
        Assert.Equal("Mouse", first.ResolveInputDevices("A1B2C3D4")[0]);
        Assert.Equal(FixMode.BitTiming1, first.ResolveFixMode("A1B2C3D4"));
        Assert.Equal("0123456789abcdef0123456789abcdef", first.GetBiosOverride("A1B2C3D4"));

        settings.SetGameProfile(
            "A1B2C3D4",
            new GameProfile
            {
                Filter = VideoFilter.Accurate,
                InputDevices = ["Lightgun", "Joypad"],
            });

        AppSettings second = settings.CreateEffectiveForGame("A1B2C3D4");
        Assert.Equal(VideoFilter.Accurate, second.ResolveFilter("A1B2C3D4"));
        Assert.Equal("Lightgun", second.ResolveInputDevices("A1B2C3D4")[0]);
        Assert.Null(second.GetBiosOverride("A1B2C3D4"));
    }

    [Fact]
    public void Profiles_ListOnlyDirectoriesWithSettings()
    {
        using var temp = new TemporaryDirectory();
        var profiles = Path.Combine(temp.Path, "profiles");
        Directory.CreateDirectory(Path.Combine(profiles, "work"));
        Directory.CreateDirectory(Path.Combine(profiles, "empty"));
        File.WriteAllText(Path.Combine(profiles, "work", "settings.json"), "{}");

        Assert.Equal(["work"], AppSettingsStore.ListProfiles(profiles));
        Assert.Equal(
            Path.Combine(profiles, "work", "settings.json"),
            AppSettingsStore.GetProfilePath("work", profiles));
    }

    [Fact]
    public void InputDeviceOverrides_WinOverGlobalAndSurviveRoundtrip()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        settings.SetInputDevice(0, InputDeviceType.Flightstick);
        Assert.Equal("Flightstick", settings.GetInputDevice(0).ToString());
        Assert.Equal("Flightstick", settings.ResolveInputDevices("A1B2C3D4")[0]);

        settings.SetInputDeviceOverride(
            "a1b2c3d4",
            ["Mouse", "Lightgun", "bogus", "Joypad", "Joypad", "Joypad"]);
        Assert.Equal("Mouse", settings.ResolveInputDevices("A1B2C3D4")[0]);
        Assert.Equal("Lightgun", settings.ResolveInputDevices("A1B2C3D4")[1]);
        Assert.Equal("Joypad", settings.ResolveInputDevices("A1B2C3D4")[2]);

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal("Mouse", loaded.ResolveInputDevices("a1b2c3d4")[0]);
        Assert.Equal("Flightstick", loaded.ResolveInputDevices("other")[0]);

        loaded.SetInputDeviceOverride("A1B2C3D4", null);
        Assert.Null(loaded.GetInputDeviceOverride("a1b2c3d4"));
        Assert.Equal("Flightstick", loaded.ResolveInputDevices("A1B2C3D4")[0]);
    }

    [Fact]
    public void AutoInputDevices_SeedKnownLightgunAndTrackballTitles()
    {
        var settings = new AppSettings();

        Assert.True(settings.EnsureAutoInputDeviceOverride("11111111", "Crime Patrol (USA)"));
        Assert.Equal("Joypad", settings.GetInputDeviceOverride("11111111")![0]);
        Assert.Equal("Lightgun", settings.GetInputDeviceOverride("11111111")![1]);
        Assert.False(settings.EnsureAutoInputDeviceOverride("11111111", "Crime Patrol (USA)"));

        Assert.True(settings.EnsureAutoInputDeviceOverride("22222222", "Orbatak (USA)"));
        Assert.Equal("OrbatakTrackball", settings.GetInputDeviceOverride("22222222")![0]);

        Assert.False(settings.EnsureAutoInputDeviceOverride("33333333", "Gex (USA, Europe)"));
        Assert.Null(settings.GetInputDeviceOverride("33333333"));

        settings.AutoInputDevices = false;
        Assert.False(settings.EnsureAutoInputDeviceOverride("44444444", "Mad Dog II (USA)"));
    }

    [Fact]
    public void Overscan_RoundtripsAndClamps()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings { OverscanPixels = 8 };

        AppSettingsStore.Save(settings, path);
        Assert.Equal(8, AppSettingsStore.Load(path).OverscanPixels);

        settings.OverscanPixels = 99;
        AppSettingsStore.Save(settings, path);
        Assert.Equal(32, AppSettingsStore.Load(path).OverscanPixels);

        settings.OverscanPixels = -5;
        AppSettingsStore.Save(settings, path);
        Assert.Equal(0, AppSettingsStore.Load(path).OverscanPixels);
    }

    [Fact]
    public void PerEdgeOverscanAndVoidBorder_RoundtripAndClamp()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            OverscanLeft = 2,
            OverscanTop = 4,
            OverscanRight = 6,
            OverscanBottom = 8,
            VideoBorderPixels = 12,
            VoidAreaColor = "#ff202020",
            VoidAreaPattern = "Checker",
        };

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal(new CropInsets(2, 4, 6, 8), loaded.ResolveOverscan());
        Assert.Equal(12, loaded.VideoBorderPixels);
        Assert.Equal("#ff202020", loaded.VoidAreaColor);
        Assert.Equal(VoidPattern.Checker, loaded.ResolveVoidAreaPattern());

        settings.OverscanLeft = 99;
        settings.OverscanTop = -4;
        settings.VideoBorderPixels = 500;
        settings.VoidAreaColor = "bad";
        settings.VoidAreaPattern = "spiral";
        AppSettingsStore.Save(settings, path);
        loaded = AppSettingsStore.Load(path);

        Assert.Equal(new CropInsets(32, 0, 6, 8), loaded.ResolveOverscan());
        Assert.Equal(64, loaded.VideoBorderPixels);
        Assert.Equal(AppSettings.DefaultVoidAreaColor, loaded.VoidAreaColor);
        Assert.Equal(VoidPattern.Solid, loaded.ResolveVoidAreaPattern());
    }

    [Fact]
    public void RendererSettings_CarryTheConfiguredVoidAreaColor()
    {
        var settings = new AppSettings { VoidAreaColor = "#FF2040" };

        RendererSettings renderer = settings.ToRendererSettings();

        Assert.Equal(0xFFFF2040u, renderer.VoidAreaColor);
        Assert.Equal(0xFF / 255f, renderer.VoidAreaColorRgb.Red);
        Assert.Equal(0x20 / 255f, renderer.VoidAreaColorRgb.Green);
        Assert.Equal(0x40 / 255f, renderer.VoidAreaColorRgb.Blue);

        settings.VoidAreaColor = "not-a-color";
        Assert.Equal(
            RendererSettings.DefaultVoidAreaColor,
            settings.ToRendererSettings().VoidAreaColor);
    }

    [Theory]
    [InlineData("#101010", 0xFF101010u)]
    [InlineData("#FF101010", 0xFF101010u)]
    [InlineData("#ff2040", 0xFFFF2040u)]
    [InlineData("bad", 0xFF101010u)]
    public void ParseColorArgb_AcceptsBothSupportedForms(string value, uint expected)
    {
        Assert.Equal(expected, AppSettings.ParseColorArgb(value));
    }

    [Fact]
    public void AudioDeviceAndBuffer_RoundtripAndClamp()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            AudioDevice = "  OpenAL Soft on Speakers  ",
            AudioBufferMilliseconds = 120,
        };

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal("OpenAL Soft on Speakers", loaded.AudioDevice);
        Assert.Equal(120, loaded.AudioBufferMilliseconds);

        loaded.AudioBufferMilliseconds = 900;
        AppSettingsStore.Save(loaded, path);
        Assert.Equal(500, AppSettingsStore.Load(path).AudioBufferMilliseconds);

        loaded.AudioBufferMilliseconds = 1;
        AppSettingsStore.Save(loaded, path);
        Assert.Equal(20, AppSettingsStore.Load(path).AudioBufferMilliseconds);
    }

    [Fact]
    public void PointerSettings_RoutePortsAndMapCoordinates()
    {
        var settings = new AppSettings();
        Assert.True(settings.RoutesPointerTo(1));
        Assert.True(settings.RoutesPointerTo(6));
        settings.PointerPort = 2;
        Assert.False(settings.RoutesPointerTo(1));
        Assert.True(settings.RoutesPointerTo(2));
        Assert.False(settings.RoutesPointerTo(6));

        Assert.Equal((160, 120), settings.MapPointer(0.5, 0.5, 320, 240));
        Assert.Equal((0, 0), settings.MapPointer(0.0, 0.0, 320, 240));
        Assert.Equal((319, 239), settings.MapPointer(1.0, 1.0, 320, 240));

        settings.PointerOffsetX = 20;
        settings.PointerOffsetY = -10;
        Assert.Equal((180, 110), settings.MapPointer(0.5, 0.5, 320, 240));

        settings.PointerScale = 2.0;
        settings.PointerOffsetX = 0;
        settings.PointerOffsetY = 0;
        Assert.Equal((0, 0), settings.MapPointer(0.0, 0.0, 320, 240));
        Assert.Equal((320 - 1, 240 - 1), settings.MapPointer(1.0, 1.0, 320, 240));
    }

    [Fact]
    public void PointerSettings_AreClampedWhenTheFileLoads()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            PointerPort = 9,
            PointerScale = 9.0,
            PointerOffsetX = 999,
            PointerOffsetY = -999,
        };

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal(PbusEncoder.MaxPorts, loaded.PointerPort);
        Assert.Equal(2.0, loaded.PointerScale);
        Assert.Equal(160, loaded.PointerOffsetX);
        Assert.Equal(-120, loaded.PointerOffsetY);
    }

    [Fact]
    public void GameProfileJson_RoundtripsAndNormalizes()
    {
        var profile = new GameProfile
        {
            Profile = EmulationProfile.Accuracy,
            Region = VideoRegion.Pal2,
            ArmTiming = ArmTimingMode.Arm60Datasheet,
            ClioTimers = ClioTimerMode.OperaScheduler,
            CelTiming = CelTimingMode.OperaBusy,
            CdromTiming = CdromTimingMode.OperaCycleBased,
            CdSpeed = CdSpeed.X8,
            CpuClockMultiplier = 1.5,
            RandomSeed = 0x1234_5678,
            OperaDipir = true,
            OperaSoftReset = true,
            CpuBackend = CpuBackendKind.Interpreter,
            CdAudioVolume = 0.4f,
            CdAudioMuted = true,
            BiosMd5 = "0123456789ABCDEF0123456789ABCDEF",
            FixMode = FixMode.BitTiming5,
            Filter = VideoFilter.Crt,
            HighResolution = true,
            Overscan = new CropInsets(2, 3, 4, 5),
            InputDevices = ["Mouse", "Lightgun", "Joypad", "Joypad", "Joypad", "Joypad"],
            NvramStorageMode = NvramStorageMode.PerGame,
            NvramVersion = 3,
        };

        var json = GameProfileJson.Serialize(profile);
        GameProfile loaded = GameProfileJson.Deserialize(json);

        Assert.Equal(EmulationProfile.Accuracy, loaded.Profile);
        Assert.Equal(VideoRegion.Pal2, loaded.Region);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, loaded.ArmTiming);
        Assert.Equal(CdSpeed.X8, loaded.CdSpeed);
        Assert.Equal(1.5, loaded.CpuClockMultiplier);
        Assert.Equal(0x1234_5678u, loaded.RandomSeed);
        Assert.True(loaded.OperaDipir);
        Assert.True(loaded.OperaSoftReset);
        Assert.Equal(CpuBackendKind.Interpreter, loaded.CpuBackend);
        Assert.Equal(0.4f, loaded.CdAudioVolume);
        Assert.True(loaded.CdAudioMuted);
        Assert.Equal(new CropInsets(2, 3, 4, 5), loaded.Overscan);
        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", loaded.BiosMd5);
        Assert.Equal(FixMode.BitTiming5, loaded.FixMode);
        Assert.Equal(VideoFilter.Crt, loaded.Filter);
        Assert.True(loaded.HighResolution);
        Assert.Equal("Mouse", loaded.InputDevices[0]);
        Assert.Equal(NvramStorageMode.PerGame, loaded.NvramStorageMode);
        Assert.Equal(3, loaded.NvramVersion);

        var invalidProfile = new GameProfile
        {
            CpuClockMultiplier = 99,
            CdAudioVolume = 9,
            BiosMd5 = "not-an-md5",
            FixMode = (FixMode)999,
            CpuBackend = (CpuBackendKind)99,
            Filter = (VideoFilter)999,
            Deinterlace = (DeinterlaceMode)99,
            InputDevices = ["Mouse", "bogus", "Joypad"],
            NvramStorageMode = (NvramStorageMode)99,
            NvramVersion = 99,
        };
        GameProfile normalized = GameProfileJson.Deserialize(
            GameProfileJson.Serialize(invalidProfile));
        Assert.Equal(1.0, normalized.CpuClockMultiplier);
        Assert.Equal(0.8f, normalized.CdAudioVolume);
        Assert.Equal(string.Empty, normalized.BiosMd5);
        Assert.Null(normalized.FixMode);
        Assert.Equal(CpuBackendKind.Interpreter, normalized.CpuBackend);
        Assert.Null(normalized.Filter);
        Assert.Null(normalized.Deinterlace);
        Assert.Equal(PbusEncoder.MaxPorts, normalized.InputDevices.Count);
        Assert.Equal("Mouse", normalized.InputDevices[0]);
        Assert.Equal("Joypad", normalized.InputDevices[1]);
        Assert.Null(normalized.NvramStorageMode);
        Assert.Null(normalized.NvramVersion);
    }

    [Fact]
    public void GdbStubSettings_RoundtripAndInvalidPortFallsBackToDefault()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        AppSettingsStore.Save(
            new AppSettings
            {
                GdbStubEnabled = true,
                GdbStubPort = 2345,
            },
            path);

        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.True(loaded.GdbStubEnabled);
        Assert.Equal(2345, loaded.GdbStubPort);

        File.WriteAllText(
            path,
            """{"SettingsVersion":17,"GdbStubEnabled":true,"GdbStubPort":70000}""");
        AppSettings normalized = AppSettingsStore.Load(path);
        Assert.True(normalized.GdbStubEnabled);
        Assert.Equal(AppSettings.DefaultGdbStubPort, normalized.GdbStubPort);
    }

    [Fact]
    public void Load_NormalizesInvalidGameProfiles()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 16,
              "GameProfiles": {
                "A1B2C3D4": {
                  "Profile": 999,
                  "Region": 999,
                  "ArmTiming": 999,
                  "ClioTimers": 999,
                  "CelTiming": 999,
                  "CdromTiming": 999,
                  "CdSpeed": 999,
                  "MemoryConfiguration": 999,
                  "CpuBackend": 999,
                  "CpuClockMultiplier": 99.0,
                  "CdAudioVolume": 9.0,
                  "RunAheadFrames": 99,
                  "FrameDelayFrames": 99,
                  "AudioSyncMilliseconds": 9999,
                  "BiosMd5": "not-an-md5",
                  "FixMode": 999,
                  "Renderer": 999,
                  "OutputResolution": 999,
                  "Aspect": 999,
                  "CustomAspect": 99.0,
                  "AudioVolume": 9.0,
                  "Filter": 999,
                  "Deinterlace": 999,
                  "NvramStorageMode": 999,
                  "NvramVersion": 99,
                  "Overscan": {
                    "Left": -5,
                    "Top": 99,
                    "Right": 4,
                    "Bottom": -2
                  },
                  "InputDevices": [ "Mouse", "bogus", "Joypad" ]
                }
              }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(path);
        GameProfile? profile = loaded.GetGameProfile("A1B2C3D4");

        Assert.NotNull(profile);
        Assert.Equal(EmulationProfile.Custom, profile.Profile);
        Assert.Equal(VideoRegion.Ntsc, profile.Region);
        Assert.Equal(ArmTimingMode.FreeDoCompatible, profile.ArmTiming);
        Assert.Equal(ClioTimerMode.FreeDoCompatible, profile.ClioTimers);
        Assert.Equal(CelTimingMode.FreeDoCompatible, profile.CelTiming);
        Assert.Equal(CdromTimingMode.FreeDoCompatible, profile.CdromTiming);
        Assert.Equal(CdSpeed.X2, profile.CdSpeed);
        Assert.Equal(MemoryConfiguration.Dram2MbVram1Mb, profile.MemoryConfiguration);
        Assert.Equal(CpuBackendKind.Interpreter, profile.CpuBackend);
        Assert.Equal(1.0, profile.CpuClockMultiplier);
        Assert.Equal(0.8f, profile.CdAudioVolume);
        Assert.Null(profile.RunAheadFrames);
        Assert.Null(profile.FrameDelayFrames);
        Assert.Null(profile.AudioSyncMilliseconds);
        Assert.Equal(string.Empty, profile.BiosMd5);
        Assert.Null(profile.FixMode);
        Assert.Null(profile.Renderer);
        Assert.Null(profile.OutputResolution);
        Assert.Null(profile.Aspect);
        Assert.Null(profile.CustomAspect);
        Assert.Null(profile.AudioVolume);
        Assert.Null(profile.Filter);
        Assert.Null(profile.Deinterlace);
        Assert.Null(profile.NvramStorageMode);
        Assert.Null(profile.NvramVersion);
        Assert.Equal(new CropInsets(0, 32, 4, 0), profile.Overscan);
        Assert.Equal(PbusEncoder.MaxPorts, profile.InputDevices.Count);
        Assert.Equal("Mouse", profile.InputDevices[0]);
        Assert.Equal("Joypad", profile.InputDevices[1]);
    }

    [Fact]
    public void GameProfile_FromSettingsCapturesPerGameOverrides()
    {
        var settings = new AppSettings
        {
            HighResolution = true,
            RandomSeed = 0xCAFE_F00D,
            OperaDipir = true,
            OperaSoftReset = true,
            CpuBackend = CpuBackendKind.Interpreter,
            NvramStorageMode = NvramStorageMode.PerGame,
            NvramVersion = 4,
            OverscanLeft = 1,
            OverscanTop = 2,
            OverscanRight = 3,
            OverscanBottom = 4,
            Deinterlace = DeinterlaceMode.Weave,
        };
        settings.SetBiosOverride("A1B2C3D4", "0123456789ABCDEF0123456789ABCDEF");
        settings.SetFixModeOverride("A1B2C3D4", FixMode.BitTiming5);
        settings.SetFilterOverride("A1B2C3D4", VideoFilter.Crt);
        settings.SetInputDeviceOverride(
            "A1B2C3D4",
            ["Mouse", "Lightgun", "Joypad", "Joypad", "Joypad", "Joypad"]);

        GameProfile profile = GameProfile.FromSettings(settings, "a1b2c3d4");

        Assert.Equal("0123456789abcdef0123456789abcdef", profile.BiosMd5);
        Assert.Equal(FixMode.BitTiming5, profile.FixMode);
        Assert.Equal(VideoFilter.Crt, profile.Filter);
        Assert.True(profile.HighResolution);
        Assert.Equal(0xCAFE_F00Du, profile.RandomSeed);
        Assert.True(profile.OperaDipir);
        Assert.True(profile.OperaSoftReset);
        Assert.Equal(CpuBackendKind.Interpreter, profile.CpuBackend);
        Assert.Equal("Mouse", profile.InputDevices[0]);
        Assert.Equal(NvramStorageMode.PerGame, profile.NvramStorageMode);
        Assert.Equal(4, profile.NvramVersion);
        Assert.Equal(new CropInsets(1, 2, 3, 4), profile.Overscan);
        Assert.Equal(DeinterlaceMode.Weave, profile.Deinterlace);
    }

    [Fact]
    public void CreateEffectiveForGame_AppliesProfileWithoutChangingLiveSettings()
    {
        var settings = new AppSettings
        {
            Region = VideoRegion.Ntsc,
            CdSpeed = CdSpeed.X2,
            ArmTiming = ArmTimingMode.FreeDoCompatible,
            CdAudioVolume = 1f,
            HighResolution = false,
        };
        settings.SetGameProfile(
            "A1B2C3D4",
            new GameProfile
            {
                Profile = EmulationProfile.Accuracy,
                Region = VideoRegion.Pal1,
                ArmTiming = ArmTimingMode.Arm60Datasheet,
                CdSpeed = CdSpeed.X4,
                RandomSeed = 0x0BAD_F00D,
                OperaDipir = true,
                OperaSoftReset = true,
                CpuBackend = CpuBackendKind.Interpreter,
                CdAudioVolume = 0.25f,
                CdAudioMuted = true,
                BiosMd5 = "0123456789ABCDEF0123456789ABCDEF",
                FixMode = FixMode.BitTiming5,
                Filter = VideoFilter.Crt,
                Deinterlace = DeinterlaceMode.Blend,
                HighResolution = true,
                InputDevices = ["Mouse", "Lightgun", "Joypad", "Joypad", "Joypad", "Joypad"],
                NvramStorageMode = NvramStorageMode.PerGame,
                NvramVersion = 2,
                Overscan = new CropInsets(3, 5, 7, 9),
            });

        AppSettings effective = settings.CreateEffectiveForGame("a1b2c3d4");

        Assert.Equal(VideoRegion.Pal1, effective.Region);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, effective.ArmTiming);
        Assert.Equal(CdSpeed.X4, effective.CdSpeed);
        Assert.Equal(0x0BAD_F00Du, effective.RandomSeed);
        Assert.True(effective.OperaDipir);
        Assert.True(effective.OperaSoftReset);
        Assert.Equal(CpuBackendKind.Interpreter, effective.CpuBackend);
        Assert.Equal(0.25f, effective.CdAudioVolume);
        Assert.True(effective.CdAudioMuted);
        Assert.Equal(new CropInsets(3, 5, 7, 9), effective.ResolveOverscan());
        Assert.Equal(CropInsets.None, settings.ResolveOverscan());
        Assert.Equal(
            "0123456789abcdef0123456789abcdef",
            effective.GetBiosOverride("a1b2c3d4"));
        Assert.Equal(FixMode.BitTiming5, effective.GetFixModeOverride("a1b2c3d4"));
        Assert.Equal(VideoFilter.Crt, effective.GetFilterOverride("a1b2c3d4"));
        Assert.Equal(DeinterlaceMode.Blend, effective.Deinterlace);
        Assert.True(effective.HighResolution);
        Assert.Equal("Mouse", effective.ResolveInputDevices("a1b2c3d4")[0]);
        Assert.Equal(NvramStorageMode.PerGame, effective.NvramStorageMode);
        Assert.Equal(2, effective.NvramVersion);

        Assert.Equal(VideoRegion.Ntsc, settings.Region);
        Assert.Equal(ArmTimingMode.FreeDoCompatible, settings.ArmTiming);
        Assert.Equal(CdSpeed.X2, settings.CdSpeed);
        Assert.Equal(1f, settings.CdAudioVolume);
        Assert.False(settings.CdAudioMuted);
        Assert.Null(settings.GetBiosOverride("a1b2c3d4"));
        Assert.Null(settings.GetFixModeOverride("a1b2c3d4"));
        Assert.Null(settings.GetFilterOverride("a1b2c3d4"));
        Assert.Equal(DeinterlaceMode.Auto, settings.Deinterlace);
        Assert.False(settings.HighResolution);
        Assert.Equal(NvramStorageMode.Global, settings.NvramStorageMode);
        Assert.Equal(0, settings.NvramVersion);

        AppSettings noProfile = settings.CreateEffectiveForGame("other");
        Assert.Equal(VideoRegion.Ntsc, noProfile.Region);
        Assert.False(noProfile.CdAudioMuted);
    }

    [Fact]
    public void RegionOverrides_WinOverAutomaticAndGlobalChoices()
    {
        var settings = new AppSettings
        {
            AutoRegion = true,
            Region = VideoRegion.Ntsc,
        };
        Assert.Equal(VideoRegion.Pal1, settings.ResolveRegionForGame("ABCD1234", VideoRegion.Pal1));
        Assert.Null(settings.GetRegionOverride("ABCD1234"));

        settings.SetRegionOverride("abcd1234", VideoRegion.Pal2);
        Assert.Equal(VideoRegion.Pal2, settings.GetRegionOverride("ABCD1234"));
        Assert.Equal(VideoRegion.Pal2, settings.ResolveRegionForGame("abcd1234", VideoRegion.Pal1));
        Assert.Equal(VideoRegion.Ntsc, settings.ResolveRegionForGame("other", VideoRegion.Ntsc));

        settings.AutoRegion = false;
        Assert.Equal(VideoRegion.Pal2, settings.ResolveRegionForGame("ABCD1234", VideoRegion.Pal1));
        Assert.Equal(VideoRegion.Ntsc, settings.ResolveRegionForGame("other", VideoRegion.Pal1));

        settings.SetRegionOverride("ABCD1234", null);
        Assert.Null(settings.GetRegionOverride("ABCD1234"));
    }

    [Fact]
    public void RegionOverrides_RoundtripThroughTheSettingsFile()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        settings.SetRegionOverride("A1B2C3D4", VideoRegion.Pal1);

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.Equal(VideoRegion.Pal1, loaded.GetRegionOverride("a1b2c3d4"));
    }

    [Fact]
    public void ResolveRegion_HonorsAutomaticAndManualModes()
    {
        var automatic = new AppSettings { AutoRegion = true, Region = VideoRegion.Ntsc };
        Assert.Equal(VideoRegion.Pal1, automatic.ResolveRegion(VideoRegion.Pal1));

        var manual = new AppSettings { AutoRegion = false, Region = VideoRegion.Ntsc };
        Assert.Equal(VideoRegion.Ntsc, manual.ResolveRegion(VideoRegion.Pal1));
    }

    [Fact]
    public void Load_ClampsTheInputDisplayPlayer()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        AppSettingsStore.Save(new AppSettings { InputDisplayPlayer = 12 }, path);
        Assert.Equal(6, AppSettingsStore.Load(path).InputDisplayPlayer);

        AppSettingsStore.Save(new AppSettings { InputDisplayPlayer = -3 }, path);
        Assert.Equal(1, AppSettingsStore.Load(path).InputDisplayPlayer);
    }

    [Fact]
    public void DisplayRefreshRate_RoundtripsAndFallsBackWhenOutOfRange()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings { DisplayRefreshRate = 144 };

        AppSettingsStore.Save(settings, path);
        Assert.Equal(144, AppSettingsStore.Load(path).DisplayRefreshRate);

        settings.DisplayRefreshRate = 0;
        AppSettingsStore.Save(settings, path);
        Assert.Equal(0, AppSettingsStore.Load(path).DisplayRefreshRate);

        settings.DisplayRefreshRate = 9000;
        AppSettingsStore.Save(settings, path);
        Assert.Equal(AppSettings.DefaultDisplayRefreshRate, AppSettingsStore.Load(path).DisplayRefreshRate);

        settings.DisplayRefreshRate = 5;
        AppSettingsStore.Save(settings, path);
        Assert.Equal(AppSettings.DefaultDisplayRefreshRate, AppSettingsStore.Load(path).DisplayRefreshRate);
    }

    [Fact]
    public void DisplayRefreshRate_ValidationAcceptsZeroAndTheSupportedRange()
    {
        var settings = new AppSettings();
        Assert.Equal(AppSettings.DefaultDisplayRefreshRate, settings.ResolveDisplayRefreshRate());

        settings.DisplayRefreshRate = 0;
        Assert.Equal(0, settings.ResolveDisplayRefreshRate());

        settings.DisplayRefreshRate = AppSettings.MinDisplayRefreshRate;
        Assert.Equal(AppSettings.MinDisplayRefreshRate, settings.ResolveDisplayRefreshRate());

        settings.DisplayRefreshRate = AppSettings.MaxDisplayRefreshRate;
        Assert.Equal(AppSettings.MaxDisplayRefreshRate, settings.ResolveDisplayRefreshRate());

        settings.DisplayRefreshRate = 1;
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.ResolveDisplayRefreshRate());

        settings.DisplayRefreshRate = AppSettings.MaxDisplayRefreshRate + 1;
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.ResolveDisplayRefreshRate());
    }

    [Fact]
    public void Mp4Quality_RoundtripsAndFallsBackToMedium()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings { Mp4Quality = "High" };

        AppSettingsStore.Save(settings, path);
        Assert.Equal(VideoRecordingQuality.High, AppSettingsStore.Load(path).ResolveMp4Quality());

        settings.Mp4Quality = "bogus";
        Assert.Equal(VideoRecordingQuality.Medium, settings.ResolveMp4Quality());
    }

    [Fact]
    public void RecordingSettings_RoundtripAndFallBackToDefaults()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            Mp4Backend = nameof(VideoRecordingBackend.Gpu),
            Mp4Quality = "High",
            Mp4Codec = nameof(VideoRecordingCodec.H264Nvenc),
            Mp4BitrateKbps = 12_000,
            Mp4Resolution = nameof(VideoRecordingResolution.Hd720),
            Mp4FrameRate = 30,
            GifFrameRate = 20,
        };

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.Equal(VideoRecordingBackend.Gpu, loaded.ResolveMp4Backend());
        Assert.Equal(VideoRecordingQuality.High, loaded.ResolveMp4Quality());
        Assert.Equal(VideoRecordingCodec.H264Nvenc, loaded.ResolveMp4Codec());
        Assert.Equal(12_000, loaded.ResolveMp4BitrateKbps());
        Assert.Equal(VideoRecordingResolution.Hd720, loaded.ResolveMp4Resolution());
        Assert.Equal(30, loaded.ResolveMp4FrameRate());
        Assert.Equal(20, loaded.ResolveGifFrameRate());

        settings.Mp4Backend = "bogus";
        settings.Mp4Codec = "bogus";
        settings.Mp4BitrateKbps = -1;
        settings.Mp4Resolution = "bogus";
        settings.Mp4FrameRate = 999;
        settings.GifFrameRate = 999;
        AppSettingsStore.Save(settings, path);
        loaded = AppSettingsStore.Load(path);
        Assert.Equal(VideoRecordingBackend.Ffmpeg, loaded.ResolveMp4Backend());
        Assert.Equal(VideoRecordingCodec.Auto, loaded.ResolveMp4Codec());
        Assert.Equal(VideoRecordingSettings.MinBitrateKbps, loaded.ResolveMp4BitrateKbps());
        Assert.Equal(VideoRecordingResolution.Native, loaded.ResolveMp4Resolution());
        Assert.Equal(VideoRecordingSettings.SourceFrameRate, loaded.ResolveMp4FrameRate());
        Assert.Equal(AppSettings.DefaultGifFrameRate, loaded.ResolveGifFrameRate());
    }

    [Fact]
    public void RecordingSettings_ClampTheBitrateAndFrameRate()
    {
        var settings = new AppSettings
        {
            Mp4BitrateKbps = VideoRecordingSettings.MaxBitrateKbps + 1,
            Mp4FrameRate = VideoRecordingSettings.MaxFrameRate + 1,
            GifFrameRate = 0,
        };

        Assert.Equal(VideoRecordingSettings.MaxBitrateKbps, settings.ResolveMp4BitrateKbps());
        Assert.Equal(VideoRecordingSettings.SourceFrameRate, settings.ResolveMp4FrameRate());
        Assert.Equal(AppSettings.DefaultGifFrameRate, settings.ResolveGifFrameRate());
    }

    [Fact]
    public void VideoRecordingSettings_ResolvesOutputSizesAndFrameRates()
    {
        Assert.Equal((640, 480), VideoRecordingSettings.GetOutputSize(VideoRecordingResolution.Sd480));
        Assert.Equal((960, 720), VideoRecordingSettings.GetOutputSize(VideoRecordingResolution.Hd720));
        Assert.Equal((1440, 1080), VideoRecordingSettings.GetOutputSize(VideoRecordingResolution.Hd1080));

        Assert.Equal(59.94, VideoRecordingSettings.Default.GetEffectiveFrameRate(59.94));
        Assert.Equal(
            30,
            new VideoRecordingSettings { FrameRate = 30 }.GetEffectiveFrameRate(59.94));
        Assert.Equal(
            59.94,
            new VideoRecordingSettings { FrameRate = 60 }.GetEffectiveFrameRate(59.94));
    }

    [Fact]
    public void VoidPattern_FlowsToRendererSettings()
    {
        var settings = new AppSettings { VoidAreaPattern = "Checker" };

        Assert.Equal(VoidPattern.Checker, settings.ResolveVoidAreaPattern());
        Assert.Equal(VoidPattern.Checker, settings.ToRendererSettings().VoidPattern);
    }

    [Fact]
    public void FrameInterpolation_RequiresAFixedRateAboveSixtyAndNoVrr()
    {
        var settings = new AppSettings
        {
            FrameInterpolation = true,
            DisplayRefreshRate = 144,
        };

        Assert.True(settings.ResolveFrameInterpolation());
        Assert.True(settings.ToRendererSettings().FrameInterpolation);

        settings.DisplayRefreshRate = AppSettings.DefaultDisplayRefreshRate;
        Assert.False(settings.ResolveFrameInterpolation());
        Assert.False(settings.ToRendererSettings().FrameInterpolation);

        settings.DisplayRefreshRate = 0;
        Assert.False(settings.ResolveFrameInterpolation());

        settings.DisplayRefreshRate = 144;
        settings.Vrr = true;
        Assert.False(settings.ResolveFrameInterpolation());

        settings.Vrr = false;
        settings.FrameInterpolation = false;
        Assert.False(settings.ResolveFrameInterpolation());
    }

    [Fact]
    public void FrameInterpolation_Roundtrips()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            FrameInterpolation = true,
            DisplayRefreshRate = 144,
        };

        AppSettingsStore.Save(settings, path);
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.True(loaded.FrameInterpolation);
        Assert.Equal(144, loaded.DisplayRefreshRate);
    }

    [Fact]
    public void AutoSaveSettings_RoundtripAndClampTheInterval()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            AutoSaveEnabled = false,
            AutoResumeEnabled = false,
            AutoLoadLastManualSlot = true,
            AutoSaveIntervalSeconds = 60,
        };

        Assert.True(AppSettingsStore.Save(settings, path));
        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.False(loaded.AutoSaveEnabled);
        Assert.False(loaded.AutoResumeEnabled);
        Assert.True(loaded.AutoLoadLastManualSlot);
        Assert.Equal(AppSettings.MinAutoSaveIntervalSeconds, loaded.AutoSaveIntervalSeconds);

        File.WriteAllText(path, """{"SettingsVersion":11,"AutoSaveIntervalSeconds":5}""");
        Assert.Equal(
            AppSettings.MinAutoSaveIntervalSeconds,
            AppSettingsStore.Load(path).AutoSaveIntervalSeconds);

        File.WriteAllText(path, """{"SettingsVersion":11,"AutoSaveIntervalSeconds":99999}""");
        Assert.Equal(
            AppSettings.MaxAutoSaveIntervalSeconds,
            AppSettingsStore.Load(path).AutoSaveIntervalSeconds);

        File.WriteAllText(path, """{"SettingsVersion":11,"AutoSaveIntervalSeconds":0}""");
        Assert.Equal(
            AppSettings.DefaultAutoSaveIntervalSeconds,
            AppSettingsStore.Load(path).AutoSaveIntervalSeconds);
    }

    [Fact]
    public void InspectAndMigrate_ReportAndRewriteTheSchemaVersion()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """{"PreferOpenGl":false,"CpuClockMultiplier":1.5}""");

        SettingsFileInfo before = AppSettingsStore.Inspect(path);
        Assert.True(before.Exists);
        Assert.True(before.Valid);
        Assert.Equal(0, before.Version);

        Assert.Equal(0, AppSettingsStore.Migrate(path));
        SettingsFileInfo after = AppSettingsStore.Inspect(path);
        Assert.Equal(AppSettings.CurrentVersion, after.Version);
        Assert.Contains(
            $"\"SettingsVersion\": {AppSettings.CurrentVersion}",
            File.ReadAllText(path),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Migrate_BacksUpANewerSchemaFileBeforeRewriting()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string newer = """{"SettingsVersion":99,"BiosPath":"future.bin"}""";
        File.WriteAllText(path, newer);

        Assert.Equal(99, AppSettingsStore.Migrate(path));

        Assert.True(File.Exists(path + ".v99.bak"));
        Assert.Equal(newer, File.ReadAllText(path + ".v99.bak"));
        Assert.Equal(AppSettings.CurrentVersion, AppSettingsStore.Inspect(path).Version);
    }

    [Fact]
    public void PrivacySettings_Roundtrip()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            EnableBugReports = false,
            EnableLaunchStatistics = false,
        };

        Assert.True(AppSettingsStore.Save(settings, path));
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.False(loaded.EnableBugReports);
        Assert.False(loaded.EnableLaunchStatistics);
    }

    [Fact]
    public void WindowGeometrySettings_RoundtripAndClamp()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings
        {
            RememberWindowGeometry = false,
            WindowWidth = 100,
            WindowHeight = 100,
            WindowX = 25,
            WindowY = 40,
            WindowMaximized = true,
            StartFullscreen = true,
            FullscreenMonitor = -5,
        };

        Assert.True(AppSettingsStore.Save(settings, path));
        AppSettings loaded = AppSettingsStore.Load(path);

        Assert.False(loaded.RememberWindowGeometry);
        Assert.Equal(640, loaded.WindowWidth);
        Assert.Equal(480, loaded.WindowHeight);
        Assert.Equal(25, loaded.WindowX);
        Assert.Equal(40, loaded.WindowY);
        Assert.True(loaded.WindowMaximized);
        Assert.True(loaded.StartFullscreen);
        Assert.Equal(-1, loaded.FullscreenMonitor);
    }

    [Fact]
    public void SaveAndLoad_RoundtripTheScreenshotFormat()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");

        Assert.True(AppSettingsStore.Save(
            new AppSettings { ScreenshotFormat = ScreenshotFormat.Webp },
            path));
        Assert.Equal(ScreenshotFormat.Webp, AppSettingsStore.Load(path).ScreenshotFormat);

        File.WriteAllText(path, """{"SettingsVersion":1,"ScreenshotFormat":99}""");
        Assert.Equal(ScreenshotFormat.Png, AppSettingsStore.Load(path).ScreenshotFormat);
    }

    [Fact]
    public void SaveAndLoad_RoundtripTheUiTheme()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");

        Assert.True(AppSettingsStore.Save(
            new AppSettings { UiTheme = UiTheme.HighContrast },
            path));
        Assert.Equal(UiTheme.HighContrast, AppSettingsStore.Load(path).UiTheme);

        File.WriteAllText(path, """{"SettingsVersion":11,"UiTheme":99}""");
        Assert.Equal(UiTheme.Dark, AppSettingsStore.Load(path).UiTheme);
    }

    [Fact]
    public void SaveAndLoad_RoundtripTheUiScale()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");

        Assert.True(AppSettingsStore.Save(
            new AppSettings { UiScale = 150 },
            path));
        Assert.Equal(150, AppSettingsStore.Load(path).UiScale);

        File.WriteAllText(path, """{"SettingsVersion":11,"UiScale":999}""");
        Assert.Equal(AppSettings.MaxUiScale, AppSettingsStore.Load(path).UiScale);

        File.WriteAllText(path, """{"SettingsVersion":11,"UiScale":50}""");
        Assert.Equal(AppSettings.MinUiScale, AppSettingsStore.Load(path).UiScale);
    }

    [Fact]
    public void SaveAndLoad_RoundtripTheRetroAchievementsScreenshotOption()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");

        Assert.True(AppSettingsStore.Save(
            new AppSettings
            {
                RetroAchievementsScreenshotOnUnlock = true,
                RetroAchievementsIncludeUnofficial = true,
            },
            path));
        AppSettings loaded = AppSettingsStore.Load(path);
        Assert.True(loaded.RetroAchievementsScreenshotOnUnlock);
        Assert.True(loaded.RetroAchievementsIncludeUnofficial);
        RetroAchievementsSettings raSettings = loaded.CreateRetroAchievementsSettings();
        Assert.True(raSettings.ScreenshotOnUnlock);
        Assert.True(raSettings.IncludeUnofficialAchievements);

        raSettings.ScreenshotOnUnlock = false;
        raSettings.IncludeUnofficialAchievements = false;
        loaded.ApplyRetroAchievementsSettings(raSettings);
        Assert.False(loaded.RetroAchievementsScreenshotOnUnlock);
        Assert.False(loaded.RetroAchievementsIncludeUnofficial);
    }

    [Fact]
    public void RetroAchievementsWebApiKey_MapsToAndFromServiceSettings()
    {
        var settings = new AppSettings { RetroAchievementsWebApiKey = "web-key" };

        RetroAchievementsSettings serviceSettings = settings.CreateRetroAchievementsSettings();
        Assert.Equal("web-key", serviceSettings.WebApiKey);

        serviceSettings.WebApiKey = "updated";
        settings.ApplyRetroAchievementsSettings(serviceSettings);
        Assert.Equal("updated", settings.RetroAchievementsWebApiKey);
    }

    [Fact]
    public void Migrate_RejectsMalformedJsonWithoutRewritingIt()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        const string invalid = "{ not json";
        File.WriteAllText(path, invalid);

        SettingsFileInfo info = AppSettingsStore.Inspect(path);
        Assert.True(info.Exists);
        Assert.False(info.Valid);
        Assert.NotNull(info.Error);
        Assert.Throws<InvalidDataException>(() => AppSettingsStore.Migrate(path));
        Assert.Equal(invalid, File.ReadAllText(path));
    }

    [Fact]
    public void Save_GameConfigWriteFailureRollsBackConfigsButStillWritesSettingsJson()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        Directory.CreateDirectory(Path.Combine(temp.Path, "game-configs", "ABC123.json"));
        var settings = new AppSettings { BiosPath = "changed.bin" };
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");

        Assert.False(AppSettingsStore.Save(settings, path));

        Assert.True(File.Exists(path));
        Assert.Equal("changed.bin", AppSettingsStore.Load(path).BiosPath);
        Assert.True(Directory.Exists(Path.Combine(temp.Path, "game-configs", "ABC123.json")));
    }

    [Fact]
    public void ExportSettings_IsSelfContainedAndDoesNotWriteSiblingGameConfigs()
    {
        using var temp = new TemporaryDirectory();
        string exportPath = Path.Combine(temp.Path, "exported-settings.json");
        string profilePath = Path.Combine(temp.Path, "profiles", "work", "settings.json");
        var settings = new AppSettings { BiosPath = "bios.bin" };
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        settings.SetGameConfigRecommendation(
            "ABC123",
            new GameTuningRecommendation(Overscan: new CropInsets(1, 2, 3, 4)));
        settings.SetGameProfile("ABC123", new GameProfile { ArmTiming = ArmTimingMode.Arm60Datasheet });
        InputProfile inputProfile = InputProfile.CreateDefault();
        inputProfile.Players[0].Keyboard["Q"] = ControllerButton.A;
        settings.SetInputProfile("ABC123", inputProfile);
        settings.SetDiscPatchProfile(
            "ABC123",
            new DiscPatchProfile { GameName = "Test Game", PatchPath = @"C:\patches\test.bps" });

        Assert.True(AppSettingsStore.ExportSettings(settings, exportPath));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "game-configs")));

        AppSettings imported = AppSettingsStore.Load(exportPath, includeGameConfigs: false);
        Assert.Equal("bios.bin", imported.BiosPath);
        Assert.Equal(VideoRendererKind.Vulkan, imported.GetGameSettingsOverride("ABC123")?.Renderer);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, imported.GetGameProfile("ABC123")?.ArmTiming);
        Assert.True(imported.TryGetGameConfigRecommendation("ABC123", out GameTuningRecommendation? recommendation));
        Assert.Equal(new CropInsets(1, 2, 3, 4), recommendation!.Overscan);
        Assert.Equal(ControllerButton.A, imported.GetInputProfile("ABC123")?.Players[0].Keyboard["Q"]);
        Assert.Equal(@"C:\patches\test.bps", imported.GetDiscPatchProfile("ABC123")?.PatchPath);

        Assert.True(AppSettingsStore.Save(imported, profilePath));
        string profileConfig = Path.Combine(
            temp.Path,
            "profiles",
            "work",
            "game-configs",
            "ABC123.json");
        Assert.True(File.Exists(profileConfig));
        Assert.Contains("\"recommended\"", File.ReadAllText(profileConfig), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_WithIncludeGameConfigsFalse_DoesNotCreateSiblingConfigFolder()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(
            path,
            """
            {
              "SettingsVersion": 18,
              "GameOverrides": {
                "ABC123": { "Renderer": "Vulkan" }
              }
            }
            """);

        AppSettings loaded = AppSettingsStore.Load(path, includeGameConfigs: false);

        Assert.Equal(VideoRendererKind.Vulkan, loaded.GetGameSettingsOverride("ABC123")?.Renderer);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "game-configs")));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"fivedo-settings-{Guid.NewGuid():N}");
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
