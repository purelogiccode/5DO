using System;
using System.Collections.Generic;

namespace FiveDo.Input;

/// <summary>
/// Edits the console hotkeys in an <see cref="InputProfile"/> while keeping at most one
/// key per action.
/// </summary>
/// <remarks>
/// The editor works on a copy of the hotkey map; call <see cref="ApplyTo"/> after the user
/// accepts the changes. Clearing an action stores an empty key instead of removing the
/// entry so the profile does not re-add the default binding on the next load.
/// </remarks>
public sealed class HotkeyBindingEditor
{
    private static readonly HotkeyAction[] HotkeyActions =
    [
        HotkeyAction.SaveState,
        HotkeyAction.LoadState,
        HotkeyAction.SlotPrevious,
        HotkeyAction.SlotNext,
        HotkeyAction.FrameAdvance,
        HotkeyAction.Rewind,
        HotkeyAction.FastForward,
        HotkeyAction.ToggleFastForward,
        HotkeyAction.SlowMotion,
        HotkeyAction.Pause,
        HotkeyAction.Reset,
        HotkeyAction.Fullscreen,
        HotkeyAction.Screenshot,
        HotkeyAction.QuickMenu,
        HotkeyAction.SwapDisc,
        HotkeyAction.ToggleGamegun,
        HotkeyAction.ToggleInputDisplay,
    ];

    private readonly Dictionary<HotkeyAction, string> _bindings = [];
    private readonly Dictionary<HotkeyAction, string> _gamepadBindings = [];

    /// <summary>Initializes a new instance of the <see cref="HotkeyBindingEditor"/> class.</summary>
    /// <param name="profile">Profile whose hotkeys are copied.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    public HotkeyBindingEditor(InputProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Load(profile);
    }

    /// <summary>Gets the console actions in display order.</summary>
    public static IReadOnlyList<HotkeyAction> Actions => HotkeyActions;

    /// <summary>Gets a short English label for an action.</summary>
    /// <param name="action">Action to label.</param>
    /// <returns>The label, or an empty string for <see cref="HotkeyAction.None"/>.</returns>
    public static string GetDisplayName(HotkeyAction action)
    {
        return action switch
        {
            HotkeyAction.SaveState => "Save state",
            HotkeyAction.LoadState => "Load state",
            HotkeyAction.SlotPrevious => "Previous slot",
            HotkeyAction.SlotNext => "Next slot",
            HotkeyAction.FrameAdvance => "Frame advance",
            HotkeyAction.Rewind => "Rewind",
            HotkeyAction.FastForward => "Fast forward (hold)",
            HotkeyAction.ToggleFastForward => "Fast forward (toggle)",
            HotkeyAction.SlowMotion => "Slow motion (toggle)",
            HotkeyAction.Pause => "Pause",
            HotkeyAction.Reset => "Reset",
            HotkeyAction.Fullscreen => "Fullscreen",
            HotkeyAction.Screenshot => "Screenshot",
            HotkeyAction.QuickMenu => "Quick menu",
            HotkeyAction.SwapDisc => "Swap disc",
            HotkeyAction.ToggleGamegun => "Toggle Gamegun",
            HotkeyAction.ToggleInputDisplay => "Toggle input display",
            _ => string.Empty,
        };
    }

    /// <summary>Gets the current key for an action, or <see langword="null"/> when unbound.</summary>
    /// <param name="action">Console action.</param>
    /// <returns>The key name, or <see langword="null"/>.</returns>
    public string? GetKey(HotkeyAction action)
    {
        return _bindings.TryGetValue(action, out string? key) && !string.IsNullOrWhiteSpace(key)
            ? key
            : null;
    }

    /// <summary>Gets the current gamepad control for an action, or <see langword="null"/> when unbound.</summary>
    /// <param name="action">Console action.</param>
    /// <returns>The physical control name, or <see langword="null"/>.</returns>
    public string? GetGamepadControl(HotkeyAction action)
    {
        return _gamepadBindings.TryGetValue(action, out string? control)
               && !string.IsNullOrWhiteSpace(control)
            ? control
            : null;
    }

    /// <summary>Binds a physical gamepad control to an action, removing it from other actions.</summary>
    /// <param name="action">Console action.</param>
    /// <param name="control">Physical control name, or empty to clear.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for <see cref="HotkeyAction.None"/>.</exception>
    public void RebindGamepad(HotkeyAction action, string? control)
    {
        if (action == HotkeyAction.None)
        {
            throw new ArgumentOutOfRangeException(nameof(action), action, "Select a console action.");
        }

        if (string.IsNullOrWhiteSpace(control))
        {
            _gamepadBindings[action] = string.Empty;
            return;
        }

        foreach (HotkeyAction existing in new List<HotkeyAction>(_gamepadBindings.Keys))
        {
            if (existing != action
                && string.Equals(_gamepadBindings[existing], control, StringComparison.OrdinalIgnoreCase))
            {
                _gamepadBindings[existing] = string.Empty;
            }
        }

        _gamepadBindings[action] = control;
    }

    /// <summary>Clears one gamepad binding while keeping the action present in the profile.</summary>
    /// <param name="action">Console action.</param>
    public void ClearGamepad(HotkeyAction action)
    {
        RebindGamepad(action, null);
    }

    /// <summary>Binds a key to an action, removing the key from any other known action.</summary>
    /// <param name="action">Console action.</param>
    /// <param name="key">Key name, or <see langword="null"/> or empty to clear the binding.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for <see cref="HotkeyAction.None"/>.</exception>
    public void Rebind(HotkeyAction action, string? key)
    {
        if (action == HotkeyAction.None)
        {
            throw new ArgumentOutOfRangeException(nameof(action), action, "Select a console action.");
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            _bindings[action] = string.Empty;
            return;
        }

        key = KeyNames.Normalize(key);
        foreach (HotkeyAction existing in new List<HotkeyAction>(_bindings.Keys))
        {
            if (existing != action
                && string.Equals(
                    KeyNames.Normalize(_bindings[existing]),
                    key,
                    StringComparison.OrdinalIgnoreCase))
            {
                _bindings[existing] = string.Empty;
            }
        }

        _bindings[action] = key;
    }

    /// <summary>Clears one binding while keeping the action present in the profile.</summary>
    /// <param name="action">Console action.</param>
    public void Clear(HotkeyAction action)
    {
        Rebind(action, null);
    }

    /// <summary>Replaces the bindings with the default hotkey map.</summary>
    public void ResetDefaults()
    {
        Load(InputProfile.CreateDefault());
    }

    /// <summary>Gets binding conflicts, including keys also used by a player binding.</summary>
    /// <param name="profile">Profile whose player keyboard bindings are checked.</param>
    /// <returns>Conflict descriptions; empty when the bindings are consistent.</returns>
    public IReadOnlyList<string> FindConflicts(InputProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var conflicts = new List<string>();
        var keys = new Dictionary<string, HotkeyAction>(StringComparer.OrdinalIgnoreCase);
        foreach ((HotkeyAction action, var rawKey) in _bindings)
        {
            string key = KeyNames.Normalize(rawKey);
            if (key.Length == 0)
            {
                continue;
            }

            if (keys.TryGetValue(key, out HotkeyAction existing))
            {
                conflicts.Add(
                    $"Hotkey '{KeyNames.DisplayName(key)}' is bound to both {GetDisplayName(existing)} and {GetDisplayName(action)}.");
            }
            else
            {
                keys[key] = action;
            }
        }

        for (var i = 0; i < profile.Players.Length; i++)
        {
            foreach ((var rawKey, ControllerButton button) in profile.Players[i].Keyboard)
            {
                string key = KeyNames.Normalize(rawKey);
                if (key.Length == 0
                    || button == ControllerButton.None
                    || !keys.TryGetValue(key, out HotkeyAction action))
                {
                    continue;
                }

                conflicts.Add(
                    $"Hotkey '{KeyNames.DisplayName(key)}' ({GetDisplayName(action)}) is also bound to Player {i + 1} {button}.");
            }
        }

        var gamepadControls = new Dictionary<string, HotkeyAction>(StringComparer.OrdinalIgnoreCase);
        foreach ((HotkeyAction action, var control) in _gamepadBindings)
        {
            if (string.IsNullOrWhiteSpace(control))
            {
                continue;
            }

            if (gamepadControls.TryGetValue(control, out HotkeyAction existing))
            {
                conflicts.Add(
                    $"Gamepad hotkey '{control}' is bound to both {GetDisplayName(existing)} and {GetDisplayName(action)}.");
            }
            else
            {
                gamepadControls[control] = action;
            }
        }

        for (var i = 0; i < profile.Players.Length; i++)
        {
            foreach ((var control, ControllerButton button) in profile.Players[i].Gamepad)
            {
                if (button == ControllerButton.None
                    || !gamepadControls.TryGetValue(control, out HotkeyAction action))
                {
                    continue;
                }

                conflicts.Add(
                    $"Gamepad hotkey '{control}' ({GetDisplayName(action)}) is also bound to Player {i + 1} {button}.");
            }
        }

        foreach (GamepadDeviceProfile deviceProfile in profile.DeviceProfiles.Values)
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
                    || !gamepadControls.TryGetValue(control, out HotkeyAction action))
                {
                    continue;
                }

                conflicts.Add(
                    $"Gamepad hotkey '{control}' ({GetDisplayName(action)}) is also bound to device {deviceName} {button}.");
            }
        }

        return conflicts;
    }

    /// <summary>Writes the edited hotkeys to a profile, preserving unknown action names.</summary>
    /// <param name="profile">Destination profile.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    public void ApplyTo(InputProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        foreach (HotkeyAction action in HotkeyActions)
        {
            profile.Hotkeys[HotkeyRouter.GetActionName(action)] =
                _bindings.TryGetValue(action, out string? key) ? key : string.Empty;
            profile.GamepadHotkeys[HotkeyRouter.GetActionName(action)] =
                _gamepadBindings.TryGetValue(action, out string? control) ? control : string.Empty;
        }
    }

    private void Load(InputProfile profile)
    {
        _bindings.Clear();
        _gamepadBindings.Clear();
        foreach (HotkeyAction action in HotkeyActions)
        {
            if (profile.Hotkeys.TryGetValue(HotkeyRouter.GetActionName(action), out string? key)
                && !string.IsNullOrWhiteSpace(key))
            {
                _bindings[action] = KeyNames.Normalize(key);
            }

            if (profile.GamepadHotkeys.TryGetValue(HotkeyRouter.GetActionName(action), out string? control)
                && !string.IsNullOrWhiteSpace(control))
            {
                _gamepadBindings[action] = control;
            }
        }
    }
}
