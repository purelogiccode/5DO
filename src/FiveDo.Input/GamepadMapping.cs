using System;
using System.Collections.Generic;

namespace FiveDo.Input;

/// <summary>
/// Maps a raw gamepad sample to a 3DO controller state using a player's gamepad bindings.
/// </summary>
/// <remarks>
/// <para>
/// Binding names are the same keys persisted in <see cref="PlayerProfile.Gamepad"/>:
/// <c>South</c>, <c>East</c>, <c>West</c>, <c>North</c>, <c>LeftShoulder</c>,
/// <c>RightShoulder</c>, <c>LeftTrigger</c>, <c>RightTrigger</c>, <c>DpadUp</c>,
/// <c>DpadDown</c>, <c>DpadLeft</c>, <c>DpadRight</c>, <c>Start</c>, <c>Select</c>,
/// <c>LeftStick</c>, <c>RightStick</c>, <c>LeftStickUp</c>, <c>LeftStickDown</c>,
/// <c>LeftStickLeft</c>, <c>LeftStickRight</c>, <c>RightStickUp</c>,
/// <c>RightStickDown</c>, <c>RightStickLeft</c>, and <c>RightStickRight</c>.
/// </para>
/// <para>
/// Profiles written before stick and trigger bindings existed still work: the left stick
/// falls back to the D-pad bindings, and an analog trigger falls back to the matching
/// shoulder binding. Explicit bindings always win.
/// </para>
/// </remarks>
public static class GamepadMapper
{
    /// <summary>Gets the default radial dead zone for the analog sticks.</summary>
    public const float DefaultDeadZone = 0.5f;

    /// <summary>Gets the default threshold for treating an analog trigger as pressed.</summary>
    public const float DefaultTriggerThreshold = 0.5f;

    /// <summary>Gets the default analog stick response exponent (linear).</summary>
    public const float DefaultStickCurve = 1f;

    /// <summary>Gets the minimum analog stick response exponent.</summary>
    public const float MinStickCurve = 0.5f;

    /// <summary>Gets the maximum analog stick response exponent.</summary>
    public const float MaxStickCurve = 2f;

    /// <summary>
    /// Gets the raw input names understood by the mapper, in a stable order suitable for a
    /// binding editor.
    /// </summary>
    public static IReadOnlyList<string> BindingNames { get; } =
    [
        "South",
        "East",
        "West",
        "North",
        "LeftShoulder",
        "RightShoulder",
        "LeftTrigger",
        "RightTrigger",
        "DpadUp",
        "DpadDown",
        "DpadLeft",
        "DpadRight",
        "LeftStickUp",
        "LeftStickDown",
        "LeftStickLeft",
        "LeftStickRight",
        "RightStickUp",
        "RightStickDown",
        "RightStickLeft",
        "RightStickRight",
        "LeftStick",
        "RightStick",
        "Start",
        "Select",
    ];

    /// <summary>Maps one raw sample through a player profile.</summary>
    /// <param name="profile">Player profile containing gamepad bindings.</param>
    /// <param name="state">Raw platform sample.</param>
    /// <param name="deadZone">Stick dead zone in the range 0-1. Defaults to <see cref="DefaultDeadZone"/>.</param>
    /// <param name="triggerThreshold">Trigger press threshold in the range 0-1.</param>
    /// <param name="stickCurve">
    /// Analog stick response exponent in the range 0.5-2. Values below 1 reach the dead
    /// zone with less travel; values above 1 require more travel.
    /// </param>
    /// <returns>The mapped 3DO controller state.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a threshold is outside its supported range.</exception>
    public static ControllerState Map(
        PlayerProfile profile,
        GamepadState state,
        float deadZone = DefaultDeadZone,
        float triggerThreshold = DefaultTriggerThreshold,
        float stickCurve = DefaultStickCurve)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!float.IsFinite(deadZone) || deadZone is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(deadZone), deadZone, "The dead zone must be between 0 and 1.");
        }

        if (!float.IsFinite(triggerThreshold) || triggerThreshold is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(triggerThreshold),
                triggerThreshold,
                "The trigger threshold must be between 0 and 1.");
        }

        if (!float.IsFinite(stickCurve) || stickCurve is < MinStickCurve or > MaxStickCurve)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stickCurve),
                stickCurve,
                "The stick curve must be between 0.5 and 2.");
        }

        ControllerState result = ControllerState.Empty;
        if (profile.Gamepad is not { Count: > 0 })
        {
            return result;
        }

        foreach ((var name, ControllerButton button) in profile.Gamepad)
        {
            if (button == ControllerButton.None)
            {
                continue;
            }

            if (IsPressed(name, state, deadZone, triggerThreshold, stickCurve))
            {
                result = result.With(button);
            }
        }

        ApplyStickFallback(profile, state, deadZone, stickCurve, ref result);
        ApplyTriggerFallback(profile, state, triggerThreshold, ref result);
        return result;
    }

    /// <summary>Returns whether one named physical control is pressed in a raw sample.</summary>
    /// <param name="name">Physical control name, for example <c>South</c> or <c>LeftTrigger</c>.</param>
    /// <param name="state">Raw platform sample.</param>
    /// <param name="deadZone">Stick dead zone in the range 0-1.</param>
    /// <param name="triggerThreshold">Trigger press threshold in the range 0-1.</param>
    /// <param name="stickCurve">Analog stick response exponent in the range 0.5-2.</param>
    /// <returns><see langword="true"/> when the named control is pressed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a threshold is outside its supported range.</exception>
    public static bool IsControlPressed(
        string? name,
        GamepadState state,
        float deadZone = DefaultDeadZone,
        float triggerThreshold = DefaultTriggerThreshold,
        float stickCurve = DefaultStickCurve)
    {
        if (!float.IsFinite(deadZone) || deadZone is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(deadZone), deadZone, "The dead zone must be between 0 and 1.");
        }

        if (!float.IsFinite(triggerThreshold) || triggerThreshold is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(triggerThreshold),
                triggerThreshold,
                "The trigger threshold must be between 0 and 1.");
        }

        if (!float.IsFinite(stickCurve) || stickCurve is < MinStickCurve or > MaxStickCurve)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stickCurve),
                stickCurve,
                "The stick curve must be between 0.5 and 2.");
        }

        return !string.IsNullOrWhiteSpace(name)
            && IsPressed(name, state, deadZone, triggerThreshold, stickCurve);
    }

    private static bool IsPressed(
        string name,
        GamepadState state,
        float deadZone,
        float triggerThreshold,
        float stickCurve)
    {
        if (string.Equals(name, "South", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.South);
        }

        if (string.Equals(name, "East", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.East);
        }

        if (string.Equals(name, "West", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.West);
        }

        if (string.Equals(name, "North", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.North);
        }

        if (string.Equals(name, "LeftShoulder", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.LeftShoulder);
        }

        if (string.Equals(name, "RightShoulder", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.RightShoulder);
        }

        if (string.Equals(name, "LeftTrigger", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.LeftTrigger) || state.LeftTrigger > triggerThreshold;
        }

        if (string.Equals(name, "RightTrigger", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.RightTrigger) || state.RightTrigger > triggerThreshold;
        }

        if (string.Equals(name, "DpadUp", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.DpadUp);
        }

        if (string.Equals(name, "DpadDown", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.DpadDown);
        }

        if (string.Equals(name, "DpadLeft", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.DpadLeft);
        }

        if (string.Equals(name, "DpadRight", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.DpadRight);
        }

        if (string.Equals(name, "Start", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.Start);
        }

        if (string.Equals(name, "Select", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.Select);
        }

        if (string.Equals(name, "LeftStick", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.LeftStick);
        }

        if (string.Equals(name, "RightStick", StringComparison.OrdinalIgnoreCase))
        {
            return Has(state.Buttons, GamepadButtons.RightStick);
        }

        if (string.Equals(name, "LeftStickUp", StringComparison.OrdinalIgnoreCase))
        {
            return state.LeftStickY > 0 && StickPastDeadZone(state.LeftStickY, deadZone, stickCurve);
        }

        if (string.Equals(name, "LeftStickDown", StringComparison.OrdinalIgnoreCase))
        {
            return state.LeftStickY < 0 && StickPastDeadZone(state.LeftStickY, deadZone, stickCurve);
        }

        if (string.Equals(name, "LeftStickLeft", StringComparison.OrdinalIgnoreCase))
        {
            return state.LeftStickX < 0 && StickPastDeadZone(state.LeftStickX, deadZone, stickCurve);
        }

        if (string.Equals(name, "LeftStickRight", StringComparison.OrdinalIgnoreCase))
        {
            return state.LeftStickX > 0 && StickPastDeadZone(state.LeftStickX, deadZone, stickCurve);
        }

        if (string.Equals(name, "RightStickUp", StringComparison.OrdinalIgnoreCase))
        {
            return state.RightStickY > 0 && StickPastDeadZone(state.RightStickY, deadZone, stickCurve);
        }

        if (string.Equals(name, "RightStickDown", StringComparison.OrdinalIgnoreCase))
        {
            return state.RightStickY < 0 && StickPastDeadZone(state.RightStickY, deadZone, stickCurve);
        }

        if (string.Equals(name, "RightStickLeft", StringComparison.OrdinalIgnoreCase))
        {
            return state.RightStickX < 0 && StickPastDeadZone(state.RightStickX, deadZone, stickCurve);
        }

        if (string.Equals(name, "RightStickRight", StringComparison.OrdinalIgnoreCase))
        {
            return state.RightStickX > 0 && StickPastDeadZone(state.RightStickX, deadZone, stickCurve);
        }

        return false;
    }

    private static bool StickPastDeadZone(float value, float deadZone, float stickCurve)
    {
        return MathF.Pow(MathF.Abs(value), stickCurve) > deadZone;
    }

    private static void ApplyStickFallback(
        PlayerProfile profile,
        GamepadState state,
        float deadZone,
        float stickCurve,
        ref ControllerState result)
    {
        if (!HasBinding(profile, "LeftStickUp")
            && state.LeftStickY > 0
            && StickPastDeadZone(state.LeftStickY, deadZone, stickCurve))
        {
            AddBinding(profile, "DpadUp", ref result);
        }

        if (!HasBinding(profile, "LeftStickDown")
            && state.LeftStickY < 0
            && StickPastDeadZone(state.LeftStickY, deadZone, stickCurve))
        {
            AddBinding(profile, "DpadDown", ref result);
        }

        if (!HasBinding(profile, "LeftStickLeft")
            && state.LeftStickX < 0
            && StickPastDeadZone(state.LeftStickX, deadZone, stickCurve))
        {
            AddBinding(profile, "DpadLeft", ref result);
        }

        if (!HasBinding(profile, "LeftStickRight")
            && state.LeftStickX > 0
            && StickPastDeadZone(state.LeftStickX, deadZone, stickCurve))
        {
            AddBinding(profile, "DpadRight", ref result);
        }
    }

    private static void ApplyTriggerFallback(
        PlayerProfile profile,
        GamepadState state,
        float triggerThreshold,
        ref ControllerState result)
    {
        var leftPressed = Has(state.Buttons, GamepadButtons.LeftTrigger) || state.LeftTrigger > triggerThreshold;
        if (!HasBinding(profile, "LeftTrigger") && leftPressed)
        {
            AddBinding(profile, "LeftShoulder", ref result);
        }

        var rightPressed = Has(state.Buttons, GamepadButtons.RightTrigger) || state.RightTrigger > triggerThreshold;
        if (!HasBinding(profile, "RightTrigger") && rightPressed)
        {
            AddBinding(profile, "RightShoulder", ref result);
        }
    }

    private static void AddBinding(PlayerProfile profile, string name, ref ControllerState result)
    {
        if (TryGetBinding(profile, name, out ControllerButton button) && button != ControllerButton.None)
        {
            result = result.With(button);
        }
    }

    private static bool HasBinding(PlayerProfile profile, string name)
    {
        return TryGetBinding(profile, name, out ControllerButton button) && button != ControllerButton.None;
    }

    private static bool TryGetBinding(PlayerProfile profile, string name, out ControllerButton button)
    {
        if (profile.Gamepad is not { Count: > 0 })
        {
            button = ControllerButton.None;
            return false;
        }

        if (profile.Gamepad.TryGetValue(name, out button))
        {
            return true;
        }

        foreach ((var candidate, ControllerButton value) in profile.Gamepad)
        {
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
            {
                button = value;
                return true;
            }
        }

        button = ControllerButton.None;
        return false;
    }

    private static bool Has(GamepadButtons value, GamepadButtons flag)
    {
        return (value & flag) != GamepadButtons.None;
    }
}
