using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Tests.Host;

/// <summary>Covers UX-57 safe per-game overrides and their precedence.</summary>
public sealed class GameSettingsOverridesTests
{
    [Fact]
    public void Set_AppliesOnlyTheSelectedOverridesToTheGameSnapshot()
    {
        var settings = new AppSettings
        {
            Renderer = VideoRendererKind.OpenGl,
            OutputResolution = OutputResolution.Window,
            Filter = VideoFilter.SharpBilinear,
            Aspect = AspectMode.FourThree,
            Vsync = true,
            AudioDevice = "Speakers",
            Volume = 0.8f,
            InputDevices =
            [
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
                nameof(InputDeviceType.Joypad),
            ],
        };

        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        GameSettingsOverrides.Set(settings, "ABC123", "output", "Hd720");
        GameSettingsOverrides.Set(settings, "ABC123", "filter", "Crt");
        GameSettingsOverrides.Set(settings, "ABC123", "aspect", "SixteenNine");
        GameSettingsOverrides.Set(settings, "ABC123", "vsync", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "audio-device", "Headphones");
        GameSettingsOverrides.Set(settings, "ABC123", "volume", "0.35");
        GameSettingsOverrides.Set(
            settings,
            "ABC123",
            "input-devices",
            "Joypad,Mouse,Joypad,Joypad,Joypad,Joypad,Joypad,Joypad");

        AppSettings effective = settings.CreateEffectiveForGame("ABC123");
        Assert.Equal(VideoRendererKind.Vulkan, effective.Renderer);
        Assert.Equal(OutputResolution.Hd720, effective.OutputResolution);
        Assert.Equal(VideoFilter.Crt, effective.Filter);
        Assert.Equal(AspectMode.SixteenNine, effective.Aspect);
        Assert.False(effective.Vsync);
        Assert.Equal("Headphones", effective.AudioDevice);
        Assert.Equal(0.35f, effective.Volume, 2);
        Assert.Equal(InputDeviceType.Mouse, effective.GetInputDevice(1));

        Assert.Equal(VideoRendererKind.OpenGl, settings.Renderer);
        Assert.Equal(OutputResolution.Window, settings.OutputResolution);
        Assert.Equal(VideoFilter.SharpBilinear, settings.Filter);
        Assert.Equal(AspectMode.FourThree, settings.Aspect);
        Assert.True(settings.Vsync);

        GameSettingState renderer = Assert.Single(
            GameSettingsOverrides.Show(settings, "ABC123"),
            state => string.Equals(state.Key, "renderer", StringComparison.Ordinal));
        Assert.Equal("OpenGl", renderer.GlobalValue);
        Assert.Equal("Vulkan", renderer.OverrideValue, StringComparer.Ordinal);
        Assert.Equal("Vulkan", renderer.EffectiveValue);
    }

    [Fact]
    public void Clear_RestoresGlobalValues()
    {
        var settings = new AppSettings
        {
            Renderer = VideoRendererKind.OpenGl,
            OutputResolution = OutputResolution.Window,
        };
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
        GameSettingsOverrides.Set(settings, "ABC123", "output", "Hd720");

        GameSettingsOverrides.Clear(settings, "ABC123", "renderer");
        AppSettings afterOne = settings.CreateEffectiveForGame("ABC123");
        Assert.Equal(VideoRendererKind.OpenGl, afterOne.Renderer);
        Assert.Equal(OutputResolution.Hd720, afterOne.OutputResolution);

        GameSettingsOverrides.Clear(settings, "ABC123");
        AppSettings afterAll = settings.CreateEffectiveForGame("ABC123");
        Assert.Equal(VideoRendererKind.OpenGl, afterAll.Renderer);
        Assert.Equal(OutputResolution.Window, afterAll.OutputResolution);
        Assert.Null(settings.GetGameSettingsOverride("ABC123"));
    }

    [Fact]
    public void SaveAndLoad_PreservePerGameOverrides()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            var settings = new AppSettings
            {
                SettingsVersion = AppSettings.CurrentVersion,
                Renderer = VideoRendererKind.OpenGl,
            };
            GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");
            GameSettingsOverrides.Set(settings, "ABC123", "volume", "0.40");
            GameSettingsOverrides.Set(settings, "ABC123", "overscan", "4,0,4,4");
            Assert.True(AppSettingsStore.Save(settings, path));

            AppSettings loaded = AppSettingsStore.Load(path);
            GameSettingState renderer = Assert.Single(
                GameSettingsOverrides.Show(loaded, "ABC123"),
                state => string.Equals(state.Key, "renderer", StringComparison.Ordinal));
            Assert.Equal("Vulkan", renderer.OverrideValue, StringComparer.Ordinal);
            Assert.Equal(VideoRendererKind.Vulkan, loaded.CreateEffectiveForGame("ABC123").Renderer);
            Assert.Equal(0.40f, loaded.CreateEffectiveForGame("ABC123").Volume, 2);
            Assert.Equal(
                new CropInsets(4, 0, 4, 4),
                loaded.CreateEffectiveForGame("ABC123").ResolveOverscan());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ToRendererSettings_AppliesPerGamePresentationOverrides()
    {
        var settings = new AppSettings
        {
            Renderer = VideoRendererKind.OpenGl,
            OutputResolution = OutputResolution.Window,
            Filter = VideoFilter.SharpBilinear,
            Aspect = AspectMode.FourThree,
            Vsync = true,
        };
        GameSettingsOverrides.Set(settings, "ABC123", "output", "Hd720");
        GameSettingsOverrides.Set(settings, "ABC123", "filter", "Crt");
        GameSettingsOverrides.Set(settings, "ABC123", "aspect", "Custom");
        GameSettingsOverrides.Set(settings, "ABC123", "custom-aspect", "1.85");
        GameSettingsOverrides.Set(settings, "ABC123", "vsync", "false");

        RendererSettings renderer = settings.ToRendererSettings("ABC123");

        Assert.Equal(OutputResolution.Hd720, renderer.OutputResolution);
        Assert.Equal(VideoFilter.Crt, renderer.Filter);
        Assert.Equal(AspectMode.Custom, renderer.Aspect);
        Assert.Equal(1.85, renderer.CustomAspect, 2);
        Assert.False(renderer.Vsync);
        Assert.Equal(AspectMode.FourThree, settings.Aspect);
        Assert.Equal(OutputResolution.Window, settings.OutputResolution);
    }

    [Fact]
    public void Load_NormalizesMissingAndInvalidGameOverrides()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            File.WriteAllText(
                path,
                """
                {
                  "SettingsVersion": 15,
                  "GameOverrides": {
                    "ABC123": {
                      "Renderer": 999,
                      "OutputResolution": 999,
                      "Filter": 999,
                      "Aspect": 999,
                      "CustomAspect": 99.0,
                      "AudioVolume": 2.0,
                      "InputDevices": null
                    },
                    "DEF456": null,
                    "VALID1": {
                      "Renderer": "Vulkan",
                      "InputDevices": [ "Mouse" ]
                    }
                  }
                }
                """);

            AppSettings loaded = AppSettingsStore.Load(path);

            Assert.NotNull(loaded.GameOverrides);
            Assert.Null(loaded.GetGameSettingsOverride("ABC123"));
            Assert.Null(loaded.GetGameSettingsOverride("DEF456"));
            GameSettingsOverride? valid = loaded.GetGameSettingsOverride("VALID1");
            Assert.NotNull(valid);
            Assert.Equal(VideoRendererKind.Vulkan, valid.Renderer);
            Assert.Equal(8, valid.InputDevices.Count);
            Assert.Equal(InputDeviceType.Mouse.ToString(), valid.InputDevices[0]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_NormalizesANullGameOverrideDictionary()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            File.WriteAllText(
                path,
                """
                {
                  "SettingsVersion": 15,
                  "GameOverrides": null
                }
                """);

            AppSettings loaded = AppSettingsStore.Load(path);

            Assert.NotNull(loaded.GameOverrides);
            Assert.Empty(loaded.GameOverrides);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void OverscanOverride_PrecedenceAndExplicitZeroCrop()
    {
        var settings = new AppSettings
        {
            OverscanLeft = 1,
            OverscanTop = 1,
            OverscanRight = 1,
            OverscanBottom = 1,
        };
        GameSettingsOverrides.Set(settings, "F172CAB6", "overscan", "1,2,3,4");

        Assert.True(settings.TryResolveManualCrop("F172CAB6", out CropInsets manual));
        Assert.Equal(new CropInsets(1, 2, 3, 4), manual);
        Assert.Equal(
            new CropInsets(1, 2, 3, 4),
            settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());
        Assert.Equal(new CropInsets(1, 1, 1, 1), settings.ResolveOverscan());
        GameSettingState state = Assert.Single(
            GameSettingsOverrides.Show(settings, "F172CAB6"),
            item => string.Equals(item.Key, "overscan", StringComparison.Ordinal));
        Assert.Equal("1,1,1,1", state.GlobalValue);
        Assert.Equal("1,2,3,4", state.OverrideValue);
        Assert.Equal("1,2,3,4", state.EffectiveValue);

        GameSettingsOverrides.Set(settings, "F172CAB6", "overscan", "0,0,0,0");
        Assert.True(settings.TryResolveManualCrop("F172CAB6", out CropInsets none));
        Assert.Equal(CropInsets.None, none);
        Assert.Equal(CropInsets.None, settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());

        GameSettingsOverrides.Clear(settings, "F172CAB6", "overscan");
        Assert.Equal(
            new CropInsets(4, 0, 4, 4),
            settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());
        Assert.Equal(new CropInsets(1, 1, 1, 1), settings.ResolveOverscan());
    }

    [Fact]
    public void OverscanOverride_WinsOverStoredGameProfile()
    {
        var settings = new AppSettings();
        settings.SetGameProfile(
            "F172CAB6",
            new GameProfile { Overscan = new CropInsets(2, 2, 2, 2) });
        Assert.Equal(
            new CropInsets(2, 2, 2, 2),
            settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());

        GameSettingsOverrides.Set(settings, "F172CAB6", "overscan", "5,6,7,8");
        Assert.Equal(
            new CropInsets(5, 6, 7, 8),
            settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());
        Assert.True(settings.TryResolveManualCrop("F172CAB6", out CropInsets manual));
        Assert.Equal(new CropInsets(5, 6, 7, 8), manual);

        GameSettingsOverrides.Clear(settings, "F172CAB6", "overscan");
        Assert.Equal(
            new CropInsets(2, 2, 2, 2),
            settings.CreateEffectiveForGame("F172CAB6").ResolveOverscan());
    }

    [Fact]
    public void Clear_RemovesLegacyFilterAndInputOverridesWithoutAProfile()
    {
        var settings = new AppSettings();
        settings.SetFilterOverride("ABC123", VideoFilter.Crt);
        settings.SetInputDeviceOverride("ABC123", ["Mouse"]);

        GameSettingsOverrides.Clear(settings, "ABC123");

        Assert.Null(settings.GetFilterOverride("ABC123"));
        Assert.Null(settings.GetInputDeviceOverride("ABC123"));
    }

    [Fact]
    public void GameProfile_DoesNotClearNewerExplicitOverrides()
    {
        var settings = new AppSettings();
        settings.SetFixModeOverride("ABC123", FixMode.BitTiming5);
        settings.SetFilterOverride("ABC123", VideoFilter.Crt);
        settings.SetInputDeviceOverride("ABC123", ["Mouse"]);
        settings.SetGameProfile("ABC123", new GameProfile());

        AppSettings effective = settings.CreateEffectiveForGame("ABC123");

        Assert.Equal(FixMode.BitTiming5, effective.ResolveFixMode("ABC123"));
        Assert.Equal(VideoFilter.Crt, effective.ResolveFilter("ABC123"));
        Assert.Equal(InputDeviceType.Mouse.ToString(), effective.ResolveInputDevices("ABC123")[0]);
    }

    [Fact]
    public void Set_AppliesEmulationOverridesAndKeepsGlobalSettingsUntouched()
    {
        var settings = new AppSettings
        {
            ArmTiming = ArmTimingMode.Arm60Datasheet,
            ClioTimers = ClioTimerMode.OperaScheduler,
            CelTiming = CelTimingMode.OperaBusy,
            CdromTiming = CdromTimingMode.OperaCycleBased,
            CdSpeed = CdSpeed.X16,
            CpuClockMultiplier = 2.0,
            MemoryConfiguration = MemoryConfiguration.Dram8MbVram2Mb,
            CpuBackend = CpuBackendKind.Jit,
            RandomSeed = 0x11111111,
            Region = VideoRegion.Pal2,
            HighResolution = true,
            TrueHighResolution = true,
            Deinterlace = DeinterlaceMode.Blend,
            OperaDipir = true,
            OperaSoftReset = true,
            SwiHle = true,
            CdAudioVolume = 0.9f,
            CdAudioMuted = true,
            RunAheadFrames = 2,
            FrameDelayFrames = 6,
            Vrr = true,
            AudioSyncMilliseconds = 100,
            NvramStorageMode = NvramStorageMode.PerGame,
            NvramVersion = 7,
            ActiveInputDevices = 8,
        };

        GameSettingsOverrides.Set(settings, "ABC123", "arm-timing", "FreeDoCompatible");
        GameSettingsOverrides.Set(settings, "ABC123", "clio-timers", "FreeDoCompatible");
        GameSettingsOverrides.Set(settings, "ABC123", "cel-timing", "FreeDoCompatible");
        GameSettingsOverrides.Set(settings, "ABC123", "cd-timing", "FreeDoCompatible");
        GameSettingsOverrides.Set(settings, "ABC123", "cd-speed", "X4");
        GameSettingsOverrides.Set(settings, "ABC123", "cpu-clock", "0.75");
        GameSettingsOverrides.Set(settings, "ABC123", "memory", "Dram4MbVram2Mb");
        GameSettingsOverrides.Set(settings, "ABC123", "cpu-backend", "Interpreter");
        GameSettingsOverrides.Set(settings, "ABC123", "random-seed", "0x1234abcd");
        GameSettingsOverrides.Set(settings, "ABC123", "region", "Ntsc");
        GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "0x3");
        GameSettingsOverrides.Set(settings, "ABC123", "high-res", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "true-2x", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "deinterlace", "Weave");
        GameSettingsOverrides.Set(settings, "ABC123", "opera-dipir", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "opera-soft-reset", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "swi-hle", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "cd-volume", "0.25");
        GameSettingsOverrides.Set(settings, "ABC123", "cd-mute", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "run-ahead", "0");
        GameSettingsOverrides.Set(settings, "ABC123", "frame-delay", "2");
        GameSettingsOverrides.Set(settings, "ABC123", "vrr", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "audio-sync", "-25");
        GameSettingsOverrides.Set(settings, "ABC123", "nvram-storage", "Global");
        GameSettingsOverrides.Set(settings, "ABC123", "nvram-version", "3");
        GameSettingsOverrides.Set(settings, "ABC123", "active-input-devices", "4");
        GameSettingsOverrides.Set(
            settings,
            "ABC123",
            "bios",
            "0123456789abcdef0123456789abcdef");

        AppSettings effective = settings.CreateEffectiveForGame("ABC123");
        Assert.Equal(ArmTimingMode.FreeDoCompatible, effective.ArmTiming);
        Assert.Equal(ClioTimerMode.FreeDoCompatible, effective.ClioTimers);
        Assert.Equal(CelTimingMode.FreeDoCompatible, effective.CelTiming);
        Assert.Equal(CdromTimingMode.FreeDoCompatible, effective.CdromTiming);
        Assert.Equal(CdSpeed.X4, effective.CdSpeed);
        Assert.Equal(0.75, effective.CpuClockMultiplier, 3);
        Assert.Equal(MemoryConfiguration.Dram4MbVram2Mb, effective.MemoryConfiguration);
        Assert.Equal(CpuBackendKind.Interpreter, effective.CpuBackend);
        Assert.Equal(0x1234abcdu, effective.RandomSeed);
        Assert.Equal(VideoRegion.Ntsc, effective.Region);
        Assert.Equal(FixMode.BitTiming1 | FixMode.BitTiming2, effective.ResolveFixMode("ABC123"));
        Assert.False(effective.HighResolution);
        Assert.False(effective.TrueHighResolution);
        Assert.Equal(DeinterlaceMode.Weave, effective.Deinterlace);
        Assert.False(effective.OperaDipir);
        Assert.False(effective.OperaSoftReset);
        Assert.False(effective.SwiHle);
        Assert.Equal(0.25f, effective.CdAudioVolume, 2);
        Assert.False(effective.CdAudioMuted);
        Assert.Equal(0, effective.RunAheadFrames);
        Assert.Equal(2, effective.FrameDelayFrames);
        Assert.False(effective.Vrr);
        Assert.Equal(-25, effective.AudioSyncMilliseconds);
        Assert.Equal(NvramStorageMode.Global, effective.NvramStorageMode);
        Assert.Equal(3, effective.NvramVersion);
        Assert.Equal(4, effective.ActiveInputDevices);
        Assert.Equal(
            "0123456789ABCDEF0123456789ABCDEF",
            effective.GetBiosOverride("ABC123"),
            StringComparer.OrdinalIgnoreCase);

        Assert.Equal(ArmTimingMode.Arm60Datasheet, settings.ArmTiming);
        Assert.Equal(ClioTimerMode.OperaScheduler, settings.ClioTimers);
        Assert.Equal(CelTimingMode.OperaBusy, settings.CelTiming);
        Assert.Equal(CdromTimingMode.OperaCycleBased, settings.CdromTiming);
        Assert.Equal(2.0, settings.CpuClockMultiplier, 3);
        Assert.Equal(0x11111111u, settings.RandomSeed);
        Assert.True(settings.HighResolution);
        Assert.True(settings.TrueHighResolution);
        Assert.Equal(7, settings.NvramVersion);
        Assert.Equal(8, settings.ActiveInputDevices);

        AppSettings other = settings.CreateEffectiveForGame("OTHER1");
        Assert.Equal(ArmTimingMode.Arm60Datasheet, other.ArmTiming);
        Assert.Equal(2.0, other.CpuClockMultiplier, 3);
        Assert.Equal(0x11111111u, other.RandomSeed);
        Assert.Null(other.GetBiosOverride("OTHER1"));

        IReadOnlyList<GameSettingState> states = GameSettingsOverrides.Show(settings, "abc123");
        Assert.Equal(
            GameSettingsOverrides.Keys,
            states.Select(state => state.Key).ToArray());
        GameSettingState armTiming = Assert.Single(
            states,
            state => string.Equals(state.Key, "arm-timing", StringComparison.Ordinal));
        Assert.Equal("Arm60Datasheet", armTiming.GlobalValue);
        Assert.Equal("FreeDoCompatible", armTiming.OverrideValue);
        Assert.Equal("FreeDoCompatible", armTiming.EffectiveValue);
        GameSettingState randomSeed = Assert.Single(
            states,
            state => string.Equals(state.Key, "random-seed", StringComparison.Ordinal));
        Assert.Equal("0x11111111", randomSeed.GlobalValue);
        Assert.Equal("0x1234abcd", randomSeed.OverrideValue);
        Assert.Equal("0x1234abcd", randomSeed.EffectiveValue);
        GameSettingState fixMode = Assert.Single(
            states,
            state => string.Equals(state.Key, "fix-mode", StringComparison.Ordinal));
        Assert.Equal("Automatic", fixMode.GlobalValue);
        Assert.Equal("0x00000003", fixMode.OverrideValue);
        Assert.Equal("0x00000003", fixMode.EffectiveValue);
    }

    [Fact]
    public void EmulationOverrides_WinOverStoredGameProfileAndClearRestoresIt()
    {
        var settings = new AppSettings();
        settings.SetGameProfile(
            "ABC123",
            new GameProfile
            {
                ArmTiming = ArmTimingMode.Arm60Datasheet,
                ClioTimers = ClioTimerMode.OperaScheduler,
                CelTiming = CelTimingMode.OperaBusy,
                CdromTiming = CdromTimingMode.OperaCycleBased,
                CdSpeed = CdSpeed.X8,
                CpuClockMultiplier = 2.0,
                MemoryConfiguration = MemoryConfiguration.Dram8MbVram2Mb,
                CpuBackend = CpuBackendKind.Jit,
                RandomSeed = 0xCAFEBABE,
                Region = VideoRegion.Pal1,
                FixMode = FixMode.BitTiming1,
                HighResolution = true,
                TrueHighResolution = true,
                Deinterlace = DeinterlaceMode.Weave,
                OperaDipir = true,
                OperaSoftReset = true,
                SwiHle = true,
                CdAudioVolume = 0.5f,
                CdAudioMuted = true,
                RunAheadFrames = 2,
                FrameDelayFrames = 4,
                Vrr = true,
                AudioSyncMilliseconds = 40,
                NvramStorageMode = NvramStorageMode.PerGame,
                NvramVersion = 5,
            });

        GameSettingsOverrides.Set(settings, "ABC123", "arm-timing", "FreeDoCompatible");
        GameSettingsOverrides.Set(settings, "ABC123", "cel-timing", "FreeDoCompatible");
        GameSettingsOverrides.Set(settings, "ABC123", "cpu-clock", "0.75");
        GameSettingsOverrides.Set(settings, "ABC123", "cd-speed", "X4");
        GameSettingsOverrides.Set(settings, "ABC123", "memory", "Dram2MbVram1Mb");
        GameSettingsOverrides.Set(settings, "ABC123", "cpu-backend", "Interpreter");
        GameSettingsOverrides.Set(settings, "ABC123", "random-seed", "default");
        GameSettingsOverrides.Set(settings, "ABC123", "region", "Ntsc");
        GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "0x0");
        GameSettingsOverrides.Set(settings, "ABC123", "high-res", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "true-2x", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "deinterlace", "Auto");
        GameSettingsOverrides.Set(settings, "ABC123", "opera-dipir", "false");
        GameSettingsOverrides.Set(settings, "ABC123", "cd-volume", "0.25");
        GameSettingsOverrides.Set(settings, "ABC123", "run-ahead", "0");
        GameSettingsOverrides.Set(settings, "ABC123", "nvram-storage", "Global");
        GameSettingsOverrides.Set(settings, "ABC123", "nvram-version", "2");

        AppSettings overridden = settings.CreateEffectiveForGame("ABC123");
        Assert.Equal(ArmTimingMode.FreeDoCompatible, overridden.ArmTiming);
        Assert.Equal(CelTimingMode.FreeDoCompatible, overridden.CelTiming);
        Assert.Equal(0.75, overridden.CpuClockMultiplier, 3);
        Assert.Equal(CdSpeed.X4, overridden.CdSpeed);
        Assert.Equal(MemoryConfiguration.Dram2MbVram1Mb, overridden.MemoryConfiguration);
        Assert.Equal(CpuBackendKind.Interpreter, overridden.CpuBackend);
        Assert.Null(overridden.RandomSeed);
        Assert.Equal(VideoRegion.Ntsc, overridden.Region);
        Assert.Equal(FixMode.None, overridden.ResolveFixMode("ABC123"));
        Assert.False(overridden.HighResolution);
        Assert.False(overridden.TrueHighResolution);
        Assert.Equal(DeinterlaceMode.Auto, overridden.Deinterlace);
        Assert.False(overridden.OperaDipir);
        Assert.Equal(0.25f, overridden.CdAudioVolume, 2);
        Assert.Equal(0, overridden.RunAheadFrames);
        Assert.Equal(NvramStorageMode.Global, overridden.NvramStorageMode);
        Assert.Equal(2, overridden.NvramVersion);

        GameSettingsOverrides.Clear(settings, "ABC123", "arm-timing");
        Assert.Equal(
            ArmTimingMode.Arm60Datasheet,
            settings.CreateEffectiveForGame("ABC123").ArmTiming);
        Assert.Equal(
            CelTimingMode.FreeDoCompatible,
            settings.CreateEffectiveForGame("ABC123").CelTiming);

        GameSettingsOverrides.Clear(settings, "ABC123");
        Assert.Null(settings.GetGameSettingsOverride("ABC123"));
        AppSettings restored = settings.CreateEffectiveForGame("ABC123");
        Assert.Equal(ArmTimingMode.Arm60Datasheet, restored.ArmTiming);
        Assert.Equal(ClioTimerMode.OperaScheduler, restored.ClioTimers);
        Assert.Equal(CelTimingMode.OperaBusy, restored.CelTiming);
        Assert.Equal(CdromTimingMode.OperaCycleBased, restored.CdromTiming);
        Assert.Equal(CdSpeed.X8, restored.CdSpeed);
        Assert.Equal(2.0, restored.CpuClockMultiplier, 3);
        Assert.Equal(MemoryConfiguration.Dram8MbVram2Mb, restored.MemoryConfiguration);
        Assert.Equal(CpuBackendKind.Jit, restored.CpuBackend);
        Assert.Equal(0xCAFEBABEu, restored.RandomSeed);
        Assert.Equal(VideoRegion.Pal1, restored.Region);
        Assert.Equal(FixMode.BitTiming1, restored.ResolveFixMode("ABC123"));
        Assert.True(restored.HighResolution);
        Assert.True(restored.TrueHighResolution);
        Assert.Equal(DeinterlaceMode.Weave, restored.Deinterlace);
        Assert.True(restored.OperaDipir);
        Assert.True(restored.OperaSoftReset);
        Assert.True(restored.SwiHle);
        Assert.Equal(0.5f, restored.CdAudioVolume, 2);
        Assert.True(restored.CdAudioMuted);
        Assert.Equal(2, restored.RunAheadFrames);
        Assert.Equal(4, restored.FrameDelayFrames);
        Assert.True(restored.Vrr);
        Assert.Equal(40, restored.AudioSyncMilliseconds);
        Assert.Equal(NvramStorageMode.PerGame, restored.NvramStorageMode);
        Assert.Equal(5, restored.NvramVersion);
    }

    [Fact]
    public void RandomSeedDefaultOverride_OverridesGlobalSeedAndClearsToGlobal()
    {
        var settings = new AppSettings { RandomSeed = 0x11223344 };
        GameSettingsOverrides.Set(settings, "ABC123", "random-seed", "default");

        AppSettings effective = settings.CreateEffectiveForGame("ABC123");
        Assert.Null(effective.RandomSeed);
        GameSettingState state = Assert.Single(
            GameSettingsOverrides.Show(settings, "ABC123"),
            item => string.Equals(item.Key, "random-seed", StringComparison.Ordinal));
        Assert.Equal("0x11223344", state.GlobalValue);
        Assert.Equal("default", state.OverrideValue);
        Assert.Equal("default", state.EffectiveValue);

        GameSettingsOverrides.Clear(settings, "ABC123", "random-seed");
        Assert.Equal(0x11223344u, settings.CreateEffectiveForGame("ABC123").RandomSeed);
        Assert.False(settings.GetGameSettingsOverride("ABC123")?.RandomSeedOverride ?? false);
    }

    [Fact]
    public void AudioSyncOverride_AdvancesAndDelaysPerGameAndClearsToGlobal()
    {
        var settings = new AppSettings { AudioSyncMilliseconds = 15 };
        GameSettingsOverrides.Set(settings, "ABC123", "audio-sync", "-20");

        Assert.Equal(-20, settings.CreateEffectiveForGame("ABC123").AudioSyncMilliseconds);
        GameSettingState state = Assert.Single(
            GameSettingsOverrides.Show(settings, "ABC123"),
            item => string.Equals(item.Key, "audio-sync", StringComparison.Ordinal));
        Assert.Equal("15", state.GlobalValue);
        Assert.Equal("-20", state.OverrideValue);
        Assert.Equal("-20", state.EffectiveValue);

        GameSettingsOverrides.Set(settings, "ABC123", "audio-sync", "35");
        Assert.Equal(35, settings.CreateEffectiveForGame("ABC123").AudioSyncMilliseconds);
        Assert.Equal(15, settings.AudioSyncMilliseconds);

        GameSettingsOverrides.Clear(settings, "ABC123", "audio-sync");
        Assert.Null(settings.GetGameSettingsOverride("ABC123"));
        Assert.Equal(15, settings.CreateEffectiveForGame("ABC123").AudioSyncMilliseconds);
    }

    [Fact]
    public void AudioSyncOverride_AcceptsExpandedRangeEndpoints()
    {
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "audio-sync", "512");
        Assert.Equal(512, settings.CreateEffectiveForGame("ABC123").AudioSyncMilliseconds);

        GameSettingsOverrides.Set(settings, "ABC123", "audio-sync", "-512");
        Assert.Equal(-512, settings.CreateEffectiveForGame("ABC123").AudioSyncMilliseconds);
    }

    [Fact]
    public void FixModeAutomatic_ClearsExplicitMaskInsteadOfForcingNone()
    {
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "0x3");
        Assert.Equal(
            FixMode.BitTiming1 | FixMode.BitTiming2,
            settings.CreateEffectiveForGame("ABC123").ResolveFixMode("ABC123"));

        GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "automatic");
        Assert.Null(settings.GetFixModeOverride("ABC123"));
        Assert.Null(settings.GetGameSettingsOverride("ABC123")?.FixMode);
        Assert.Equal(FixMode.None, settings.CreateEffectiveForGame("ABC123").ResolveFixMode("ABC123"));

        GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "None");
        Assert.Equal(FixMode.None, settings.GetFixModeOverride("ABC123"));
        Assert.Equal(FixMode.None, settings.GetGameSettingsOverride("ABC123")?.FixMode);
    }

    [Fact]
    public void Clear_RemovesEveryEmulationOverrideByKey()
    {
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "arm-timing", "Arm60Datasheet");
        GameSettingsOverrides.Set(settings, "ABC123", "cpu-clock", "1.5");
        GameSettingsOverrides.Set(settings, "ABC123", "random-seed", "0xCAFE");
        GameSettingsOverrides.Set(settings, "ABC123", "bios", new string('A', 32));

        GameSettingsOverrides.Clear(settings, "ABC123", "cpu-clock");
        GameSettingsOverrides.Clear(settings, "ABC123", "random-seed");
        GameSettingsOverrides.Clear(settings, "ABC123", "bios");

        GameSettingsOverride? remaining = settings.GetGameSettingsOverride("ABC123");
        Assert.NotNull(remaining);
        Assert.Equal(ArmTimingMode.Arm60Datasheet, remaining.ArmTiming);
        Assert.Null(remaining.CpuClockMultiplier);
        Assert.False(remaining.RandomSeedOverride);
        Assert.Null(remaining.BiosMd5);
        Assert.Null(settings.GetBiosOverride("ABC123"));
        Assert.Null(settings.GetGameSettingsOverride("ABC123")?.BiosMd5);
    }

    [Theory]
    [InlineData("cpu-clock", "0.4")]
    [InlineData("cpu-clock", "4.1")]
    [InlineData("cpu-clock", "NaN")]
    [InlineData("cd-volume", "1.1")]
    [InlineData("run-ahead", "3")]
    [InlineData("frame-delay", "9")]
    [InlineData("audio-sync", "513")]
    [InlineData("audio-sync", "-513")]
    [InlineData("nvram-version", "10")]
    [InlineData("active-input-devices", "9")]
    [InlineData("random-seed", "0xZZ")]
    [InlineData("fix-mode", "not-a-mask")]
    [InlineData("bios", "0123456789abcdef")]
    [InlineData("arm-timing", "Bogus")]
    public void EmulationValues_AreValidated(string key, string value)
    {
        var settings = new AppSettings();
        Assert.Throws<ArgumentException>(() => GameSettingsOverrides.Set(settings, "ABC123", key, value));
        Assert.Null(settings.GetGameSettingsOverride("ABC123"));
    }

    [Fact]
    public void Load_NormalizesEmulationOverridesAndPreservesCombinedFixMask()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            File.WriteAllText(
                path,
                """
                {
                  "SettingsVersion": 18,
                  "GameOverrides": {
                    "BAD001": {
                      "ArmTiming": 999,
                      "ClioTimers": 999,
                      "CelTiming": 999,
                      "CdromTiming": 999,
                      "CdSpeed": 999,
                      "CpuClockMultiplier": 9.0,
                      "MemoryConfiguration": 999,
                      "CpuBackend": 999,
                      "Region": 999,
                      "Deinterlace": 999,
                      "CdAudioVolume": 2.0,
                      "RunAheadFrames": 5,
                      "FrameDelayFrames": 9,
                      "AudioSyncMilliseconds": 999,
                      "NvramStorageMode": 999,
                      "NvramVersion": 10,
                      "ActiveInputDevices": 9,
                      "BiosMd5": "not-an-md5"
                    },
                    "GOOD01": {
                      "ArmTiming": "Arm60Datasheet",
                      "ClioTimers": "OperaScheduler",
                      "CelTiming": "OperaBusy",
                      "CdromTiming": "OperaCycleBased",
                      "CdSpeed": "X8",
                      "CpuClockMultiplier": 1.5,
                      "MemoryConfiguration": "Dram4MbVram2Mb",
                      "CpuBackend": "Jit",
                      "RandomSeedOverride": true,
                      "RandomSeed": 305419896,
                      "Region": "Pal1",
                      "FixMode": 3,
                      "HighResolution": true,
                      "TrueHighResolution": true,
                      "Deinterlace": "Weave",
                      "OperaDipir": true,
                      "OperaSoftReset": true,
                      "SwiHle": true,
                      "CdAudioVolume": 0.25,
                      "CdAudioMuted": true,
                      "RunAheadFrames": 2,
                      "FrameDelayFrames": 3,
                      "Vrr": true,
                      "AudioSyncMilliseconds": -25,
                      "NvramStorageMode": "PerGame",
                      "NvramVersion": 4,
                      "ActiveInputDevices": 4,
                      "BiosMd5": "0123456789abcdef0123456789abcdef"
                    }
                  }
                }
                """);

            AppSettings loaded = AppSettingsStore.Load(path);

            Assert.Null(loaded.GetGameSettingsOverride("BAD001"));
            GameSettingsOverride? valid = loaded.GetGameSettingsOverride("GOOD01");
            Assert.NotNull(valid);
            Assert.Equal(ArmTimingMode.Arm60Datasheet, valid.ArmTiming);
            Assert.Equal(ClioTimerMode.OperaScheduler, valid.ClioTimers);
            Assert.Equal(CelTimingMode.OperaBusy, valid.CelTiming);
            Assert.Equal(CdromTimingMode.OperaCycleBased, valid.CdromTiming);
            Assert.Equal(CdSpeed.X8, valid.CdSpeed);
            Assert.Equal(1.5, valid.CpuClockMultiplier.GetValueOrDefault(double.NaN), 3);
            Assert.Equal(MemoryConfiguration.Dram4MbVram2Mb, valid.MemoryConfiguration);
            Assert.Equal(CpuBackendKind.Jit, valid.CpuBackend);
            Assert.True(valid.RandomSeedOverride);
            Assert.Equal(0x12345678u, valid.RandomSeed);
            Assert.Equal(VideoRegion.Pal1, valid.Region);
            Assert.Equal(FixMode.BitTiming1 | FixMode.BitTiming2, valid.FixMode);
            Assert.True(valid.HighResolution);
            Assert.True(valid.TrueHighResolution);
            Assert.Equal(DeinterlaceMode.Weave, valid.Deinterlace);
            Assert.True(valid.OperaDipir);
            Assert.True(valid.OperaSoftReset);
            Assert.True(valid.SwiHle);
            Assert.Equal(0.25f, valid.CdAudioVolume.GetValueOrDefault(float.NaN), 2);
            Assert.True(valid.CdAudioMuted);
            Assert.Equal(2, valid.RunAheadFrames);
            Assert.Equal(3, valid.FrameDelayFrames);
            Assert.True(valid.Vrr);
            Assert.Equal(-25, valid.AudioSyncMilliseconds);
            Assert.Equal(NvramStorageMode.PerGame, valid.NvramStorageMode);
            Assert.Equal(4, valid.NvramVersion);
            Assert.Equal(4, valid.ActiveInputDevices);
            Assert.Equal("0123456789ABCDEF0123456789ABCDEF", valid.BiosMd5);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LegacySetters_UpdateExistingGameOverrideAndPersistedConfig()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-game-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            var settings = new AppSettings();
            GameSettingsOverrides.Set(settings, "ABC123", "filter", "Crt");
            GameSettingsOverrides.Set(settings, "ABC123", "region", "Pal1");
            GameSettingsOverrides.Set(settings, "ABC123", "fix-mode", "0x3");
            GameSettingsOverrides.Set(
                settings,
                "ABC123",
                "input-devices",
                "Mouse,Joypad,Joypad,Joypad,Joypad,Joypad,Joypad,Joypad");
            GameSettingsOverrides.Set(settings, "ABC123", "bios", new string('a', 32));

            // These are the classic Settings and BIOS-manager paths.
            settings.SetFilterOverride("ABC123", VideoFilter.Accurate);
            settings.SetRegionOverride("ABC123", VideoRegion.Pal2);
            settings.SetFixModeOverride("ABC123", FixMode.BitTiming5);
            settings.SetInputDeviceOverride(
                "ABC123",
                ["Lightgun", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad", "Joypad"]);
            settings.SetBiosOverride("ABC123", new string('b', 32));

            AppSettings effective = settings.CreateEffectiveForGame("ABC123");
            Assert.Equal(VideoFilter.Accurate, effective.ResolveFilter("ABC123"));
            Assert.Equal(VideoRegion.Pal2, effective.GetRegionOverride("ABC123"));
            Assert.Equal(FixMode.BitTiming5, effective.ResolveFixMode("ABC123"));
            Assert.Equal(InputDeviceType.Lightgun.ToString(), effective.ResolveInputDevices("ABC123")[0]);
            Assert.Equal(new string('b', 32), effective.GetBiosOverride("ABC123"));

            Assert.True(AppSettingsStore.Save(settings, path));
            string configJson = File.ReadAllText(
                Path.Combine(directory, "game-configs", "ABC123.json"));
            Assert.Contains("\"filter\": \"Accurate\"", configJson, StringComparison.Ordinal);
            Assert.Contains("\"region\": \"Pal2\"", configJson, StringComparison.Ordinal);
            Assert.Contains("BitTiming5", configJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"Crt\"", configJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"Pal1\"", configJson, StringComparison.Ordinal);

            AppSettings reloaded = AppSettingsStore.Load(path);
            AppSettings reloadedEffective = reloaded.CreateEffectiveForGame("ABC123");
            Assert.Equal(VideoFilter.Accurate, reloadedEffective.ResolveFilter("ABC123"));
            Assert.Equal(VideoRegion.Pal2, reloadedEffective.GetRegionOverride("ABC123"));
            Assert.Equal(FixMode.BitTiming5, reloadedEffective.ResolveFixMode("ABC123"));
            Assert.Equal(
                InputDeviceType.Lightgun.ToString(),
                reloadedEffective.ResolveInputDevices("ABC123")[0]);
            Assert.Equal(new string('b', 32), reloadedEffective.GetBiosOverride("ABC123"));

            settings.SetFilterOverride("ABC123", null);
            Assert.Null(settings.GetGameSettingsOverride("ABC123")?.Filter);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void InvalidValues_AreRejected()
    {
        var settings = new AppSettings();
        Assert.Throws<ArgumentException>(
            () => GameSettingsOverrides.Set(settings, "ABC123", "renderer", "bogus"));
        Assert.Throws<ArgumentException>(
            () => GameSettingsOverrides.Set(settings, "ABC123", "volume", "2"));
        Assert.Throws<ArgumentException>(
            () => GameSettingsOverrides.Set(settings, "ABC123", "input-devices", "bogus"));
        Assert.Throws<ArgumentException>(
            () => GameSettingsOverrides.Set(settings, "ABC123", "overscan", "1,2,3"));
        Assert.Throws<ArgumentException>(
            () => GameSettingsOverrides.Set(settings, "ABC123", "overscan", "1,2,3,33"));
    }
}
