using System;
using System.Collections.Generic;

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

    /// <summary>Gets or sets the analog stick dead zone, 0-1.</summary>
    public float GamepadDeadZone { get; set; } = GamepadMapper.DefaultDeadZone;

    /// <summary>Gets or sets the analog trigger press threshold, 0-1.</summary>
    public float GamepadTriggerThreshold { get; set; } = GamepadMapper.DefaultTriggerThreshold;

    /// <summary>Gets or sets the analog stick response exponent, 0.5-2.</summary>
    public float GamepadStickCurve { get; set; } = GamepadMapper.DefaultStickCurve;

    /// <summary>Gets or sets a value indicating whether gamepad hotkeys pulse host rumble.</summary>
    /// <remarks>Opt-in; 3DO games have no rumble protocol, so this is host feedback only.</remarks>
    public bool GamepadRumbleEnabled { get; set; }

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

        AddMissingDefaultHotkeys();
        MigrateLegacyPauseKey();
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
