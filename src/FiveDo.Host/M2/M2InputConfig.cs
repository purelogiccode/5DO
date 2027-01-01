using System;
using System.Collections.Generic;
using System.Linq;
using FiveDo.Input;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Remappable 3DO M2 input profile: keyboard and gamepad bindings plus home control-port
/// pod configuration.
/// </summary>
/// <remarks>
/// Keyboard keys map physical key names to actions, and gamepad controls map
/// <see cref="GamepadMapper"/> binding names to actions, so several physical inputs can
/// trigger one action. Pod settings are applied to the M2 control port when a session
/// starts and are part of the serialized machine state.
/// </remarks>
public sealed class M2InputConfig
{
    private const int MinimumPadCount = 1;
    private const int MaximumPadCount = 4;

    /// <summary>Gets or sets the profile display name.</summary>
    public string Name { get; set; } = "Default";

    /// <summary>Gets keyboard bindings as normalized key name to action.</summary>
    public IDictionary<string, M2InputAction> Keyboard { get; set; } =
        new Dictionary<string, M2InputAction>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets gamepad bindings as physical control name to action.</summary>
    public IDictionary<string, M2InputAction> Gamepad { get; set; } =
        new Dictionary<string, M2InputAction>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets the number of daisy-chained virtual M2 pads (1-4).</summary>
    public int PadCount { get; set; } = MinimumPadCount;

    /// <summary>Gets or sets a value indicating whether a home mouse pod is appended.</summary>
    public bool MouseEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a home stereo-glasses pod is appended.</summary>
    public bool StereoGlassesEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a home analog-stick pod is appended.</summary>
    public bool AnalogStickEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a home steering-wheel pod is appended.</summary>
    public bool SteeringWheelEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a home light-gun pod is appended.</summary>
    public bool LightGunEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a home keyboard pod is appended.</summary>
    public bool KeyboardEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a home control-port splitter pod is appended.</summary>
    public bool SplitterEnabled { get; set; }

    /// <summary>Gets or sets an optional board DIP switch override, or null to use the board default.</summary>
    public byte? DipSwitches { get; set; }

    /// <summary>Creates the default arcade/light-gun profile.</summary>
    /// <returns>A profile with the default keyboard and first-controller gamepad bindings.</returns>
    public static M2InputConfig CreateDefault()
    {
        return CreateArcade();
    }

    /// <summary>Creates the arcade stick profile with no home pods enabled.</summary>
    /// <returns>The arcade profile.</returns>
    public static M2InputConfig CreateArcade()
    {
        var profile = new M2InputConfig { Name = "Arcade Stick" };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a profile for the arcade light-gun sets.</summary>
    /// <returns>The light-gun profile.</returns>
    public static M2InputConfig CreateLightGun()
    {
        var profile = new M2InputConfig { Name = "Light Gun" };
        PopulateDefaultBindings(profile);
        profile.LightGunEnabled = true;
        return profile;
    }

    /// <summary>Creates a home pad profile with a single control pad and no peripheral pods.</summary>
    /// <returns>The home pad profile.</returns>
    public static M2InputConfig CreateHomePad()
    {
        var profile = new M2InputConfig { Name = "Home Pad" };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a home profile with a four-pad daisy chain.</summary>
    /// <returns>The home four-pad profile.</returns>
    public static M2InputConfig CreateHomeFourPad()
    {
        var profile = new M2InputConfig { Name = "Home 4-Pad Chain", PadCount = 4 };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a home profile with an analog-stick pod.</summary>
    /// <returns>The home analog-stick profile.</returns>
    public static M2InputConfig CreateHomeAnalogStick()
    {
        var profile = new M2InputConfig { Name = "Home Analog Stick", AnalogStickEnabled = true };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a home profile with a steering-wheel pod.</summary>
    /// <returns>The home steering-wheel profile.</returns>
    public static M2InputConfig CreateHomeSteeringWheel()
    {
        var profile = new M2InputConfig { Name = "Home Steering Wheel", SteeringWheelEnabled = true };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a home profile with a mouse and stereo-glasses pod chain.</summary>
    /// <returns>The home mouse/glasses profile.</returns>
    public static M2InputConfig CreateHomeMouseGlasses()
    {
        var profile = new M2InputConfig
        {
            Name = "Home Mouse + Glasses",
            MouseEnabled = true,
            StereoGlassesEnabled = true,
        };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a home profile with a light-gun pod.</summary>
    /// <returns>The home light-gun profile.</returns>
    public static M2InputConfig CreateHomeLightGun()
    {
        var profile = new M2InputConfig { Name = "Home Light Gun", LightGunEnabled = true };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates a home profile with keyboard and splitter pods.</summary>
    /// <returns>The home keyboard/splitter profile.</returns>
    public static M2InputConfig CreateHomeKeyboard()
    {
        var profile = new M2InputConfig
        {
            Name = "Home Keyboard + Splitter",
            KeyboardEnabled = true,
            SplitterEnabled = true,
        };
        PopulateDefaultBindings(profile);
        return profile;
    }

    /// <summary>Creates fresh copies of the built-in profiles offered by the input editor.</summary>
    /// <returns>The preset profiles in display order.</returns>
    public static IReadOnlyList<M2InputConfig> CreatePresets()
    {
        return
        [
            CreateArcade(),
            CreateLightGun(),
            CreateHomePad(),
            CreateHomeFourPad(),
            CreateHomeAnalogStick(),
            CreateHomeSteeringWheel(),
            CreateHomeMouseGlasses(),
            CreateHomeLightGun(),
            CreateHomeKeyboard(),
        ];
    }

    /// <summary>Repairs null members and normalizes key names, control names, and ranges.</summary>
    public void Normalize()
    {
        Name = string.IsNullOrWhiteSpace(Name) ? "Default" : Name.Trim();
        // JSON can deserialize null despite the non-nullable annotations.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        Keyboard = NormalizeBindings(Keyboard, isKeyboard: true);
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        Gamepad = NormalizeBindings(Gamepad, isKeyboard: false);
        PadCount = Math.Clamp(PadCount, MinimumPadCount, MaximumPadCount);
    }

    /// <summary>Creates a deep copy of this profile.</summary>
    /// <returns>An editable copy.</returns>
    public M2InputConfig Clone()
    {
        return new M2InputConfig
        {
            Name = Name,
            Keyboard = new Dictionary<string, M2InputAction>(Keyboard, StringComparer.OrdinalIgnoreCase),
            Gamepad = new Dictionary<string, M2InputAction>(Gamepad, StringComparer.OrdinalIgnoreCase),
            PadCount = PadCount,
            MouseEnabled = MouseEnabled,
            StereoGlassesEnabled = StereoGlassesEnabled,
            AnalogStickEnabled = AnalogStickEnabled,
            SteeringWheelEnabled = SteeringWheelEnabled,
            LightGunEnabled = LightGunEnabled,
            KeyboardEnabled = KeyboardEnabled,
            SplitterEnabled = SplitterEnabled,
            DipSwitches = DipSwitches,
        };
    }

    /// <summary>Resolves the effective DIP switch byte for a board.</summary>
    /// <param name="boardDefault">Board-config default DIP switch byte.</param>
    /// <returns>The profile override when set, otherwise <paramref name="boardDefault"/>.</returns>
    public byte ResolveDipSwitches(byte boardDefault) => DipSwitches ?? boardDefault;

    /// <summary>Applies the profile's home control-port pod configuration to a machine.</summary>
    /// <param name="machine">M2 machine to configure.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="machine"/> is null.</exception>
    public void ApplyTo(M2Machine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        M2CtrlPort port = machine.CtrlPort;
        port.PadCount = Math.Clamp(PadCount, MinimumPadCount, MaximumPadCount);
        port.MouseEnabled = MouseEnabled;
        port.StereoGlassesEnabled = StereoGlassesEnabled;
        port.AnalogStickEnabled = AnalogStickEnabled;
        port.SteeringWheelEnabled = SteeringWheelEnabled;
        port.LightGunEnabled = LightGunEnabled;
        port.KeyboardEnabled = KeyboardEnabled;
        port.SplitterEnabled = SplitterEnabled;
    }

    private static void PopulateDefaultBindings(M2InputConfig profile)
    {
        profile.Keyboard["Up"] = M2InputAction.StickUp;
        profile.Keyboard["Down"] = M2InputAction.StickDown;
        profile.Keyboard["Left"] = M2InputAction.StickLeft;
        profile.Keyboard["Right"] = M2InputAction.StickRight;
        profile.Keyboard["Z"] = M2InputAction.A;
        profile.Keyboard["X"] = M2InputAction.B;
        profile.Keyboard["C"] = M2InputAction.C;
        profile.Keyboard["A"] = M2InputAction.D;
        profile.Keyboard["S"] = M2InputAction.E;
        profile.Keyboard["D"] = M2InputAction.F;
        profile.Keyboard["F"] = M2InputAction.Trigger;
        profile.Keyboard["Space"] = M2InputAction.Trigger;
        profile.Keyboard[KeyNames.ReturnKey] = M2InputAction.Start;
        profile.Keyboard["D1"] = M2InputAction.Start;
        profile.Keyboard["NumPad1"] = M2InputAction.Start;
        profile.Keyboard["D5"] = M2InputAction.Coin;
        profile.Keyboard["D6"] = M2InputAction.Service;
        profile.Keyboard["D7"] = M2InputAction.Service2;
        profile.Keyboard["D8"] = M2InputAction.Service3;
        profile.Keyboard["Q"] = M2InputAction.AimUp;
        profile.Keyboard["E"] = M2InputAction.Reload;

        profile.Gamepad["DpadUp"] = M2InputAction.StickUp;
        profile.Gamepad["DpadDown"] = M2InputAction.StickDown;
        profile.Gamepad["DpadLeft"] = M2InputAction.StickLeft;
        profile.Gamepad["DpadRight"] = M2InputAction.StickRight;
        profile.Gamepad["LeftStickUp"] = M2InputAction.StickUp;
        profile.Gamepad["LeftStickDown"] = M2InputAction.StickDown;
        profile.Gamepad["LeftStickLeft"] = M2InputAction.StickLeft;
        profile.Gamepad["LeftStickRight"] = M2InputAction.StickRight;
        profile.Gamepad["South"] = M2InputAction.A;
        profile.Gamepad["East"] = M2InputAction.B;
        profile.Gamepad["North"] = M2InputAction.C;
        profile.Gamepad["West"] = M2InputAction.D;
        profile.Gamepad["LeftShoulder"] = M2InputAction.E;
        profile.Gamepad["RightShoulder"] = M2InputAction.F;
        profile.Gamepad["LeftTrigger"] = M2InputAction.Trigger;
        profile.Gamepad["RightTrigger"] = M2InputAction.Trigger;
        profile.Gamepad["Start"] = M2InputAction.Start;
        profile.Gamepad["Select"] = M2InputAction.Coin;
        profile.Gamepad["LeftStick"] = M2InputAction.AimUp;
        profile.Gamepad["RightStickUp"] = M2InputAction.AimUp;
        profile.Gamepad["RightStick"] = M2InputAction.Reload;
        profile.Gamepad["RightStickDown"] = M2InputAction.Reload;
    }

    private static Dictionary<string, M2InputAction> NormalizeBindings(
        IDictionary<string, M2InputAction>? source,
        bool isKeyboard)
    {
        var normalized = new Dictionary<string, M2InputAction>(StringComparer.OrdinalIgnoreCase);
        if (source is null)
        {
            return normalized;
        }

        foreach ((string? key, M2InputAction action) in source)
        {
            if (string.IsNullOrWhiteSpace(key) || !Enum.IsDefined(action))
            {
                continue;
            }

            string name;
            if (isKeyboard)
            {
                name = KeyNames.Normalize(key);
            }
            else
            {
                name = GamepadMapper.BindingNames
                    .FirstOrDefault(candidate => string.Equals(candidate, key.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? string.Empty;
            }

            if (name.Length == 0)
            {
                continue;
            }

            normalized[name] = action;
        }

        return normalized;
    }
}
