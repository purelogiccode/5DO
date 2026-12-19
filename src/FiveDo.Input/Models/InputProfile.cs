using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveDo.Input;


/// <summary>
/// Complete input configuration: up to eight player profiles plus console hotkeys.
/// </summary>
public sealed class InputProfile
{
    /// <summary>Gets player profiles. The array always has eight entries.</summary>
    public PlayerProfile[] Players { get; set; } = CreateDefaultPlayers();

    /// <summary>Gets console hotkeys bound to a physical gamepad control (action name to control name).</summary>
    /// <remarks>
    /// The dictionary is empty by default. Gamepad hotkeys are opt-in because a physical
    /// control that is also mapped to a 3DO button would otherwise fire both the console
    /// action and the emulated pad input.
    /// </remarks>
    public IDictionary<string, string> GamepadHotkeys { get; set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the per-button autofire bindings for all players.</summary>
    public IList<TurboBinding> TurboBindings { get; set; } = new List<TurboBinding>();

    /// <summary>Gets the recorded input macros for all players.</summary>
    public IList<MacroBinding> Macros { get; set; } = new List<MacroBinding>();

    /// <summary>Gets or sets the analog stick dead zone, 0-1.</summary>
    public float GamepadDeadZone { get; set; } = GamepadMapper.DefaultDeadZone;

    /// <summary>Gets or sets the analog trigger press threshold, 0-1.</summary>
    public float GamepadTriggerThreshold { get; set; } = GamepadMapper.DefaultTriggerThreshold;

    /// <summary>Gets or sets the analog stick response exponent, 0.5-2.</summary>
    public float GamepadStickCurve { get; set; } = GamepadMapper.DefaultStickCurve;

    /// <summary>Gets or sets a value indicating whether gamepad hotkeys pulse host rumble.</summary>
    /// <remarks>Opt-in; 3DO games have no rumble protocol, so this is host feedback only.</remarks>
    public bool GamepadRumbleEnabled { get; set; }

    /// <summary>
    /// Gets per-device gamepad mapping profiles keyed by stable backend-scoped device ID.
    /// </summary>
    /// <remarks>
    /// Devices without an entry keep the global <see cref="Players"/> gamepad mapping for
    /// their compact index. The map round-trips through settings, named profiles, and
    /// per-game input profiles.
    /// </remarks>
    public IDictionary<string, GamepadDeviceProfile> DeviceProfiles { get; set; } =
        new Dictionary<string, GamepadDeviceProfile>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets console hotkeys (action name to key name).</summary>
    public IDictionary<string, string> Hotkeys { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["SaveState"] = "F5",
        ["LoadState"] = "F8",
        ["Screenshot"] = "F12",
        ["Fullscreen"] = "F11",
        ["Pause"] = "P",
        ["Reset"] = "F10",
        ["SlotPrevious"] = "F6",
        ["SlotNext"] = "F7",
        ["FrameAdvance"] = "F9",
        ["Rewind"] = "R",
        ["FastForward"] = "Tab",
        ["ToggleFastForward"] = "Space",
        ["SlowMotion"] = "T",
        ["ToggleGamegun"] = "F1",
        ["QuickMenu"] = "F4",
        ["SwapDisc"] = "F3",
        ["ToggleInputDisplay"] = "F2",
    };

    /// <summary>Creates the default input profile.</summary>
    /// <returns>A profile with eight players and default hotkeys.</returns>
    public static InputProfile CreateDefault()
    {
        return new InputProfile();
    }

    /// <summary>Repairs missing players, null profiles, and null binding dictionaries.</summary>
    /// <remarks>
    /// JSON and hand-edited profiles can contain a null or short player array. The
    /// emulator always needs <see cref="PbusEncoder.MaxPorts"/> non-null profiles, so
    /// missing entries are filled with defaults instead of failing input initialization.
    /// </remarks>
    public void Normalize()
    {
        PlayerProfile[]? source = Players;
        var players = new PlayerProfile[PbusEncoder.MaxPorts];
        for (var i = 0; i < players.Length; i++)
        {
            PlayerProfile? profile = source is not null && i < source.Length ? source[i] : null;
            profile ??= PlayerProfile.CreateDefault(i + 1);
            profile.Normalize();
            if (string.IsNullOrEmpty(profile.Name))
            {
                profile.Name = $"Player {i + 1}";
            }

            players[i] = profile;
        }

        Players = players;
        GamepadDeadZone = NormalizeThreshold(
            GamepadDeadZone,
            GamepadMapper.DefaultDeadZone);
        GamepadTriggerThreshold = NormalizeThreshold(
            GamepadTriggerThreshold,
            GamepadMapper.DefaultTriggerThreshold);
        GamepadStickCurve = float.IsFinite(GamepadStickCurve)
            ? Math.Clamp(GamepadStickCurve, GamepadMapper.MinStickCurve, GamepadMapper.MaxStickCurve)
            : GamepadMapper.DefaultStickCurve;

        // Older profiles predate gamepad hotkeys; an empty map keeps them opt-in.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (GamepadHotkeys is null)
        {
            GamepadHotkeys = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        NormalizeDeviceProfiles();
        NormalizeAssists();
        AddMissingDefaultHotkeys();
        NormalizeHotkeyKeys();
        MigrateLegacyPauseKey();
    }

    private void NormalizeHotkeyKeys()
    {
        foreach (var action in new List<string>(Hotkeys.Keys))
        {
            var key = Hotkeys[action];
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            Hotkeys[action] = KeyNames.Normalize(key);
        }
    }

    private void NormalizeDeviceProfiles()
    {
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (DeviceProfiles is null)
        {
            DeviceProfiles = new Dictionary<string, GamepadDeviceProfile>(StringComparer.OrdinalIgnoreCase);
            return;
        }

        var normalized = new Dictionary<string, GamepadDeviceProfile>(StringComparer.OrdinalIgnoreCase);
        foreach ((var key, GamepadDeviceProfile? profile) in DeviceProfiles)
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (profile is null)
            {
                continue;
            }

            profile.Normalize();
            var id = string.IsNullOrWhiteSpace(profile.DeviceId) ? key?.Trim() ?? string.Empty : profile.DeviceId;
            if (id.Length == 0)
            {
                continue;
            }

            profile.DeviceId = id;
            normalized[id] = profile;
        }

        DeviceProfiles = normalized;
    }

    /// <summary>Finds the saved mapping profile for a stable device ID.</summary>
    /// <param name="deviceId">Stable backend-scoped device ID.</param>
    /// <returns>The device profile, or <see langword="null"/> when the device uses global bindings.</returns>
    public GamepadDeviceProfile? GetDeviceProfile(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        var trimmed = deviceId.Trim();
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (DeviceProfiles is null)
        {
            return null;
        }

        if (DeviceProfiles.TryGetValue(trimmed, out GamepadDeviceProfile? exact))
        {
            return exact;
        }

        foreach ((var key, GamepadDeviceProfile profile) in DeviceProfiles)
        {
            if (string.Equals(key?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(profile.DeviceId, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return profile;
            }
        }

        return null;
    }

    /// <summary>Saves or replaces a per-device gamepad profile.</summary>
    /// <param name="profile">Device profile to store; its <see cref="GamepadDeviceProfile.DeviceId"/> is the key.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the profile has no device ID.</exception>
    public void SetDeviceProfile(GamepadDeviceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (string.IsNullOrWhiteSpace(profile.DeviceId))
        {
            throw new ArgumentException("A device profile requires a stable device ID.", nameof(profile));
        }

        profile.Normalize();
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (DeviceProfiles is null)
        {
            DeviceProfiles = new Dictionary<string, GamepadDeviceProfile>(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var key in DeviceProfiles.Keys.ToArray())
        {
            if (string.Equals(key.Trim(), profile.DeviceId, StringComparison.OrdinalIgnoreCase))
            {
                DeviceProfiles.Remove(key);
            }
        }

        DeviceProfiles[profile.DeviceId] = profile;
    }

    /// <summary>Removes a saved per-device gamepad profile.</summary>
    /// <param name="deviceId">Stable backend-scoped device ID.</param>
    /// <returns><see langword="true"/> when a profile was removed.</returns>
    public bool RemoveDeviceProfile(string? deviceId)
    {
        GamepadDeviceProfile? profile = GetDeviceProfile(deviceId);
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (profile is null || DeviceProfiles is null)
        {
            return false;
        }

        foreach (var key in DeviceProfiles.Keys.ToArray())
        {
            if (string.Equals(key.Trim(), profile.DeviceId, StringComparison.OrdinalIgnoreCase))
            {
                DeviceProfiles.Remove(key);
            }
        }

        return true;
    }

    private void NormalizeAssists()
    {
        // JSON can deserialize null lists despite the non-nullable annotations.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (TurboBindings is null)
        {
            TurboBindings = new List<TurboBinding>();
        }

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (Macros is null)
        {
            Macros = new List<MacroBinding>();
        }

        var turbo = new List<TurboBinding>(TurboBindings.Count);
        var turboKeys = new HashSet<(int Player, ControllerButton Button)>();
        foreach (TurboBinding? binding in TurboBindings)
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (binding is null)
            {
                continue;
            }

            binding.Normalize();
            if (binding.Button == ControllerButton.None
                || !turboKeys.Add((binding.Player, binding.Button)))
            {
                continue;
            }

            turbo.Add(binding);
        }

        turbo.Sort(static (left, right) =>
        {
            var playerOrder = left.Player.CompareTo(right.Player);
            return playerOrder != 0 ? playerOrder : left.Button.CompareTo(right.Button);
        });
        TurboBindings = turbo;

        var macros = new List<MacroBinding>(Macros.Count);
        var macroKeys = new HashSet<(int Player, ControllerButton Trigger)>();
        foreach (MacroBinding? macro in Macros)
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (macro is null)
            {
                continue;
            }

            macro.Normalize();
            if (macro.Trigger == ControllerButton.None
                || macro.Steps.Count == 0
                || !macroKeys.Add((macro.Player, macro.Trigger)))
            {
                continue;
            }

            macros.Add(macro);
        }

        macros.Sort(static (left, right) =>
        {
            var playerOrder = left.Player.CompareTo(right.Player);
            return playerOrder != 0
                ? playerOrder
                : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });
        Macros = macros;
    }

    private void MigrateLegacyPauseKey()
    {
        // P is the dedicated pause key now. Escape remains a system-level pause/quit
        // shortcut in the desktop shell, so upgrading the old default loses nothing.
        if (Hotkeys.TryGetValue("Pause", out string? pause)
            && string.Equals(pause, "Escape", StringComparison.OrdinalIgnoreCase))
        {
            Hotkeys["Pause"] = "P";
        }
    }

    /// <summary>Adds hotkeys introduced after an older profile was saved.</summary>
    /// <remarks>
    /// Existing assignments are preserved, so a user's custom key map is never
    /// overwritten. This keeps profiles created before F6/F7/F9 were added working
    /// without requiring a reset-to-defaults action.
    /// </remarks>
    public void AddMissingDefaultHotkeys()
    {
        // Older profiles can deserialize a null Hotkeys dictionary.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (Hotkeys is null)
        {
            Hotkeys = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        InputProfile defaults = CreateDefault();
        foreach ((var action, var key) in defaults.Hotkeys)
        {
            Hotkeys.TryAdd(action, key);
        }
    }

    /// <summary>Creates a deep copy of this profile.</summary>
    /// <returns>A copy that can be edited without changing the original.</returns>
    public InputProfile Clone()
    {
        var players = new PlayerProfile[Players.Length];
        for (var i = 0; i < players.Length; i++)
        {
            players[i] = Players[i].Clone();
        }

        return new InputProfile
        {
            Players = players,
            GamepadDeadZone = GamepadDeadZone,
            GamepadTriggerThreshold = GamepadTriggerThreshold,
            GamepadStickCurve = GamepadStickCurve,
            GamepadRumbleEnabled = GamepadRumbleEnabled,
            Hotkeys = new Dictionary<string, string>(Hotkeys, StringComparer.OrdinalIgnoreCase),
            GamepadHotkeys = new Dictionary<string, string>(
                GamepadHotkeys,
                StringComparer.OrdinalIgnoreCase),
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            DeviceProfiles = DeviceProfiles is null
                ? new Dictionary<string, GamepadDeviceProfile>(StringComparer.OrdinalIgnoreCase)
                : DeviceProfiles.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.Clone(),
                    StringComparer.OrdinalIgnoreCase),
            TurboBindings = TurboBindings.Select(binding => binding.Clone()).ToList(),
            Macros = Macros.Select(macro => macro.Clone()).ToList(),
        };
    }

    /// <summary>Gets all binding conflicts across players and hotkeys.</summary>
    /// <returns>Conflict descriptions; empty when the profile is consistent.</returns>
    public IReadOnlyList<string> FindConflicts()
    {
        var conflicts = new List<string>();
        for (var i = 0; i < Players.Length; i++)
        {
            foreach (var conflict in Players[i].FindConflicts())
            {
                conflicts.Add($"Player {i + 1}: {conflict}");
            }
        }

        var hotkeyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (action, key) in Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                // Cleared hotkeys are stored as empty strings so a default is not re-added.
                continue;
            }

            if (hotkeyNames.TryGetValue(key, out var existing))
            {
                conflicts.Add($"Hotkey '{key}' is bound to both {existing} and {action}.");
            }
            else
            {
                hotkeyNames[key] = action;
            }
        }

        var gamepadControls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (action, control) in GamepadHotkeys)
        {
            if (string.IsNullOrWhiteSpace(control))
            {
                continue;
            }

            if (gamepadControls.TryGetValue(control, out var existing))
            {
                conflicts.Add($"Gamepad hotkey '{control}' is bound to both {existing} and {action}.");
            }
            else
            {
                gamepadControls[control] = action;
            }
        }

        for (var i = 0; i < Players.Length; i++)
        {
            foreach ((var control, ControllerButton button) in Players[i].Gamepad)
            {
                if (button == ControllerButton.None
                    || !gamepadControls.TryGetValue(control, out var action))
                {
                    continue;
                }

                conflicts.Add(
                    $"Gamepad hotkey '{control}' ({action}) is also bound to Player {i + 1} {button}.");
            }
        }

        foreach (GamepadDeviceProfile deviceProfile in DeviceProfiles.Values)
        {
            if (deviceProfile.Gamepad is not { } deviceBindings)
            {
                continue;
            }

            string deviceName = string.IsNullOrWhiteSpace(deviceProfile.Name)
                ? deviceProfile.DeviceId
                : deviceProfile.Name;
            foreach ((var control, ControllerButton button) in deviceBindings)
            {
                if (button == ControllerButton.None
                    || !gamepadControls.TryGetValue(control, out var action))
                {
                    continue;
                }

                conflicts.Add(
                    $"Gamepad hotkey '{control}' ({action}) is also bound to device {deviceName} {button}.");
            }
        }

        var turboKeys = new HashSet<(int Player, ControllerButton Button)>();
        foreach (TurboBinding binding in TurboBindings)
        {
            if (!TurboBinding.IsSingleButton(binding.Button))
            {
                conflicts.Add($"Player {binding.Player + 1} has a turbo binding without a button.");
                continue;
            }

            if (!turboKeys.Add((binding.Player, binding.Button)))
            {
                conflicts.Add(
                    $"Player {binding.Player + 1} has more than one turbo binding for {binding.Button}.");
            }
        }

        var macroKeys = new HashSet<(int Player, ControllerButton Trigger)>();
        foreach (MacroBinding macro in Macros)
        {
            if (!TurboBinding.IsSingleButton(macro.Trigger))
            {
                conflicts.Add($"Macro '{macro.Name}' has no trigger button.");
                continue;
            }

            if (!macroKeys.Add((macro.Player, macro.Trigger)))
            {
                conflicts.Add(
                    $"Player {macro.Player + 1} has more than one macro on {macro.Trigger}.");
            }

            if (turboKeys.Contains((macro.Player, macro.Trigger)))
            {
                conflicts.Add(
                    $"Player {macro.Player + 1} {macro.Trigger} is both a turbo button and a macro trigger.");
            }
        }

        return conflicts;
    }

    private static float NormalizeThreshold(float value, float fallback)
    {
        return float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : fallback;
    }

    private static PlayerProfile[] CreateDefaultPlayers()
    {
        var players = new PlayerProfile[PbusEncoder.MaxPorts];
        for (var i = 0; i < players.Length; i++)
        {
            players[i] = PlayerProfile.CreateDefault(i + 1);
        }

        return players;
    }
}
