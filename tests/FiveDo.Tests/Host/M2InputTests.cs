using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FiveDo.Host;
using FiveDo.Host.M2;
using FiveDo.Input;
using FiveDo.M2;

namespace FiveDo.Tests.Host;

public sealed class M2InputTests
{
    [Fact]
    public void DefaultProfile_MapsKeyboardAndPointerToExpectedInputState()
    {
        M2InputConfig profile = M2InputConfig.CreateDefault();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Right",
            "Down",
            "Z",
            "X",
            "C",
            "A",
            "S",
            "D",
            "F",
            "Return",
            "D5",
            "D6",
            "D7",
            "D8",
            "Q",
            "E",
        };

        M2InputState state = M2InputMapper.Map(
            profile,
            keys,
            GamepadState.Empty,
            gunX: 320,
            gunY: 120,
            pointerTrigger: false,
            boardDefaultDipSwitches: 0xFE);

        Assert.Equal(0xFE, state.DipSwitches);
        Assert.Equal(1, state.Player1.StickX);
        Assert.Equal(1, state.Player1.StickY);
        Assert.Equal(0x7F, state.Player1.Buttons);
        Assert.True(state.Player1.Trigger);
        Assert.True(state.Player1.AimUp);
        Assert.True(state.Player1.Reload);
        Assert.Equal(320, state.Player1.GunX);
        Assert.Equal(120, state.Player1.GunY);
        Assert.Equal((byte)0x01, state.StartMask);
        Assert.Equal((byte)0x01, state.CoinMask);
        Assert.True(state.Service);
        Assert.True(state.Service2);
        Assert.True(state.Service3);
    }

    [Fact]
    public void Mapper_MapsGamepadControlsAndPointerTrigger()
    {
        M2InputConfig profile = M2InputConfig.CreateDefault();
        var pad = new GamepadState(
            GamepadButtons.South | GamepadButtons.DpadUp | GamepadButtons.Start | GamepadButtons.Select,
            LeftStickX: 1f);

        M2InputState state = M2InputMapper.Map(
            profile,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            pad,
            gunX: 100,
            gunY: 50,
            pointerTrigger: true,
            boardDefaultDipSwitches: 0xFF);

        Assert.Equal(1, state.Player1.StickX);
        Assert.Equal(-1, state.Player1.StickY);
        Assert.Equal(0x41, state.Player1.Buttons);
        Assert.True(state.Player1.Trigger);
        Assert.Equal((byte)0x01, state.StartMask);
        Assert.Equal((byte)0x01, state.CoinMask);

        var triggerPad = new GamepadState(GamepadButtons.None, RightTrigger: 1f);
        M2InputState triggerState = M2InputMapper.Map(
            profile,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            triggerPad,
            gunX: 0,
            gunY: 0,
            pointerTrigger: false,
            boardDefaultDipSwitches: 0xFF);
        Assert.True(triggerState.Player1.Trigger);
        Assert.Equal(0x40, triggerState.Player1.Buttons);
    }

    [Fact]
    public void Mapper_MapsPodAnalogSteeringAndLightGunInputs()
    {
        M2InputConfig profile = M2InputConfig.CreateDefault();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Z",
            "C",
            "Up",
            "Right",
            "F",
        };
        var pad = new GamepadState(
            GamepadButtons.None,
            LeftStickX: 0.5f,
            LeftStickY: -0.25f,
            LeftTrigger: -0.1f,
            RightTrigger: 0.4f);

        M2InputState state = M2InputMapper.Map(
            profile,
            keys,
            pad,
            gunX: 300,
            gunY: 180,
            pointerTrigger: false,
            boardDefaultDipSwitches: 0xFF);

        uint expectedButtons = M2StickInput.ButtonFire
            | M2StickInput.ButtonA
            | M2StickInput.ButtonC
            | M2StickInput.ButtonUp
            | M2StickInput.ButtonRight;
        Assert.Equal(
            new M2StickInput { X = 768, Y = 640, Z = 768, Buttons = expectedButtons },
            state.AnalogStick);
        Assert.Equal(
            new M2StickInput { X = 768, Y = 512, Z = 768, Buttons = expectedButtons },
            state.SteeringWheel);
        Assert.Equal(M2LightGunInput.ButtonTrigger, state.LightGun.Buttons);
        Assert.Equal(PbusChainEncoder.LightgunCounter(300, 180) & 0x000F_FFFFu, state.LightGun.Counter);
        Assert.Equal((byte)1, state.LightGun.LinePulseCount);

        var unbound = new M2InputConfig { Name = "No Bindings" };
        var clampPad = new GamepadState(
            GamepadButtons.None,
            LeftStickX: float.NaN,
            LeftStickY: 2f,
            LeftTrigger: -2f,
            RightTrigger: 2f);
        M2InputState clampState = M2InputMapper.Map(
            unbound,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            clampPad,
            gunX: 100,
            gunY: 60,
            pointerTrigger: false,
            boardDefaultDipSwitches: 0xFF);

        Assert.Equal(
            new M2StickInput { X = 512, Y = 1, Z = 1023 },
            clampState.AnalogStick);
        Assert.Equal(
            new M2StickInput { X = 512, Y = 512, Z = 1023 },
            clampState.SteeringWheel);
        Assert.Equal(0u, clampState.LightGun.Buttons);
        Assert.Equal((byte)0, clampState.LightGun.LinePulseCount);
        Assert.Equal(PbusChainEncoder.LightgunCounter(100, 60) & 0x000F_FFFFu, clampState.LightGun.Counter);
    }

    [Fact]
    public void Mapper_RespectsRemappedBindingsAndDipOverride()
    {
        var profile = new M2InputConfig
        {
            Name = "Remap",
            DipSwitches = 0xFC,
        };
        profile.Keyboard["P"] = M2InputAction.Start;
        profile.Keyboard["K"] = M2InputAction.A;
        profile.Gamepad["North"] = M2InputAction.Trigger;
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "P", "K" };
        var pad = new GamepadState(GamepadButtons.North);

        M2InputState state = M2InputMapper.Map(
            profile,
            keys,
            pad,
            gunX: -5,
            gunY: 70000,
            pointerTrigger: false,
            boardDefaultDipSwitches: 0xFF);

        Assert.Equal(0xFC, state.DipSwitches);
        Assert.Equal((byte)0x01, state.StartMask);
        Assert.Equal(0x41, state.Player1.Buttons);
        Assert.True(state.Player1.Trigger);
        Assert.Equal(0, state.Player1.GunX);
        Assert.Equal(ushort.MaxValue, state.Player1.GunY);
    }

    [Fact]
    public void Profile_NormalizeRepairsBindingsAndClampsPods()
    {
        var profile = new M2InputConfig
        {
            Name = "  ",
            PadCount = 9,
            Keyboard = new Dictionary<string, M2InputAction>(StringComparer.Ordinal)
            {
                ["Enter"] = M2InputAction.Start,
                [" "] = M2InputAction.A,
                ["Bogus"] = (M2InputAction)999,
            },
            Gamepad = new Dictionary<string, M2InputAction>(StringComparer.Ordinal)
            {
                ["south"] = M2InputAction.A,
                ["NotAControl"] = M2InputAction.B,
            },
        };

        profile.Normalize();

        Assert.Equal("Default", profile.Name);
        Assert.Equal(4, profile.PadCount);
        Assert.Equal(M2InputAction.Start, profile.Keyboard["Return"]);
        Assert.Single(profile.Keyboard);
        Assert.Equal(M2InputAction.A, profile.Gamepad["South"]);
        Assert.Single(profile.Gamepad);
    }

    [Fact]
    public void Profile_ApplyToMachineConfiguresHomePodsAndSession()
    {
        string directory = CreateTempDirectory();
        try
        {
            string zip = Path.Combine(directory, "polystar.zip");
            WriteZip(zip, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["623b01.8q"] = [1, 2, 3, 4],
                ["93c46.7k"] = new byte[128],
            });
            M2InputConfig profile = M2InputConfig.CreateHomeFourPad();
            profile.MouseEnabled = true;
            profile.StereoGlassesEnabled = true;
            profile.AnalogStickEnabled = true;
            profile.SteeringWheelEnabled = true;
            profile.LightGunEnabled = true;
            profile.KeyboardEnabled = true;
            profile.SplitterEnabled = true;
            profile.DipSwitches = 0xFA;

            using M2LoadedMedia media = M2MediaLoader.Load(zip, discPath: null);
            using var session = new M2Session(media, nvram: null, inputProfile: profile);

            Assert.Equal(4, session.Machine.CtrlPort.PadCount);
            Assert.True(session.Machine.CtrlPort.MouseEnabled);
            Assert.True(session.Machine.CtrlPort.StereoGlassesEnabled);
            Assert.True(session.Machine.CtrlPort.AnalogStickEnabled);
            Assert.True(session.Machine.CtrlPort.SteeringWheelEnabled);
            Assert.True(session.Machine.CtrlPort.LightGunEnabled);
            Assert.True(session.Machine.CtrlPort.KeyboardEnabled);
            Assert.True(session.Machine.CtrlPort.SplitterEnabled);
            Assert.Equal((byte)0xFA, profile.ResolveDipSwitches(0xFF));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Presets_AreDistinctAndIncludeHomePodVariants()
    {
        IReadOnlyList<M2InputConfig> presets = M2InputConfig.CreatePresets();

        Assert.True(presets.Count >= 8);
        Assert.Equal(presets.Count, presets.Select(static preset => preset.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(presets, static preset => preset.AnalogStickEnabled);
        Assert.Contains(presets, static preset => preset.SteeringWheelEnabled);
        Assert.Contains(presets, static preset => preset.LightGunEnabled);
        Assert.Contains(presets, static preset => preset.MouseEnabled && preset.StereoGlassesEnabled);
        Assert.Contains(presets, static preset => preset.KeyboardEnabled && preset.SplitterEnabled);
        Assert.Contains(presets, static preset => preset.PadCount == 4);
    }

    [Fact]
    public void NamedConfigStore_SavesLoadsExportsImportsAndDeletes()
    {
        string directory = CreateTempDirectory();
        try
        {
            M2InputConfig profile = M2InputConfig.CreateHomeSteeringWheel();
            profile.Name = "Home Wheel";
            profile.Keyboard["R"] = M2InputAction.Reload;
            profile.DipSwitches = 0xFD;

            string saved = M2InputConfigStore.Save("Home Wheel", profile, directory);
            Assert.Equal("Home_Wheel", saved);
            Assert.Equal(["Home_Wheel"], M2InputConfigStore.List(directory));

            M2InputConfig loaded = M2InputConfigStore.Load("Home_Wheel", directory);
            Assert.Equal("Home Wheel", loaded.Name);
            Assert.True(loaded.SteeringWheelEnabled);
            Assert.Equal(M2InputAction.Reload, loaded.Keyboard["R"]);
            Assert.Equal((byte?)0xFD, loaded.DipSwitches);

            string exportPath = Path.Combine(directory, "exports", "exported.json");
            M2InputConfigStore.Export("Home_Wheel", exportPath, directory);
            Assert.True(File.Exists(exportPath));
            M2InputConfig exported = M2InputConfigStore.LoadProfile(exportPath);
            Assert.True(exported.SteeringWheelEnabled);

            string importDirectory = Path.Combine(directory, "imported");
            string imported = M2InputConfigStore.Import(exportPath, "Imported Wheel", importDirectory);
            Assert.Equal("Imported_Wheel", imported);
            M2InputConfig importedProfile = M2InputConfigStore.Load("Imported_Wheel", importDirectory);
            Assert.Equal(M2InputAction.Reload, importedProfile.Keyboard["R"]);

            Assert.True(M2InputConfigStore.Delete("Home_Wheel", directory));
            Assert.False(M2InputConfigStore.Delete("Home_Wheel", directory));
            Assert.Empty(M2InputConfigStore.List(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SettingsLoad_NormalizesM2InputAndRoundTrips()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            File.WriteAllText(
                path,
                """
                {
                  "SettingsVersion": 19,
                  "M2Input": {
                    "Name": "  Custom  ",
                    "PadCount": 9,
                    "MouseEnabled": true,
                    "DipSwitches": 253,
                    "Keyboard": { "Enter": "Start", "K": "A" },
                    "Gamepad": { "south": "A" }
                  }
                }
                """);

            AppSettings settings = AppSettingsStore.Load(path);
            Assert.Equal("Custom", settings.M2Input.Name);
            Assert.Equal(4, settings.M2Input.PadCount);
            Assert.True(settings.M2Input.MouseEnabled);
            Assert.Equal((byte?)253, settings.M2Input.DipSwitches);
            Assert.Equal(M2InputAction.Start, settings.M2Input.Keyboard["Return"]);
            Assert.Equal(M2InputAction.A, settings.M2Input.Gamepad["South"]);

            settings.M2Input.Keyboard["P"] = M2InputAction.Trigger;
            settings.M2Input.SteeringWheelEnabled = true;
            Assert.True(AppSettingsStore.Save(settings, path));

            AppSettings reloaded = AppSettingsStore.Load(path);
            Assert.Equal("Custom", reloaded.M2Input.Name);
            Assert.Equal(M2InputAction.Trigger, reloaded.M2Input.Keyboard["P"]);
            Assert.True(reloaded.M2Input.SteeringWheelEnabled);
            Assert.Equal((byte?)253, reloaded.M2Input.DipSwitches);

            string legacyPath = Path.Combine(directory, "legacy.json");
            File.WriteAllText(legacyPath, """{"SettingsVersion":19}""");
            AppSettings legacy = AppSettingsStore.Load(legacyPath);
            Assert.Equal("Arcade Stick", legacy.M2Input.Name);
            Assert.Equal(M2InputAction.A, legacy.M2Input.Keyboard["Z"]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void NvramStore_ResetDeletesPersistedFiles()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, M2NvramStore.EepromFileName), new byte[128]);
            File.WriteAllBytes(Path.Combine(directory, M2NvramStore.TimekeeperFileName), new byte[8192]);
            File.WriteAllBytes(Path.Combine(directory, M2NvramStore.BatteryFileName), new byte[15]);

            Assert.True(M2NvramStore.Reset(directory));
            Assert.False(File.Exists(Path.Combine(directory, M2NvramStore.EepromFileName)));
            Assert.False(File.Exists(Path.Combine(directory, M2NvramStore.TimekeeperFileName)));
            Assert.False(File.Exists(Path.Combine(directory, M2NvramStore.BatteryFileName)));
            Assert.False(M2NvramStore.Reset(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-m2-input-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void WriteZip(string path, IReadOnlyDictionary<string, byte[]> entries)
    {
        using FileStream stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (KeyValuePair<string, byte[]> entry in entries)
        {
            ZipArchiveEntry zipEntry = archive.CreateEntry(entry.Key);
            using Stream entryStream = zipEntry.Open();
            entryStream.Write(entry.Value);
        }
    }
}
