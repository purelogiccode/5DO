using System;
using System.IO;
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
