using System;
using System.Collections.Generic;

namespace FiveDo.Input;

/// <summary>
/// Resolves the console hotkeys bound to physical gamepad controls in an
/// <see cref="InputProfile"/>.
/// </summary>
/// <remarks>
/// The resolved value is a bit mask because several console hotkeys can be bound to
/// different physical controls at once. A caller that needs edge-triggered actions should
/// compare the current mask with the previous one.
/// </remarks>
public static class GamepadHotkeyRouter
{
    /// <summary>Resolves the currently pressed gamepad hotkeys into an action bit mask.</summary>
    /// <param name="profile">Input profile that owns the gamepad hotkey map.</param>
    /// <param name="state">Raw platform sample.</param>
    /// <param name="deadZone">Stick dead zone in the range 0-1.</param>
    /// <param name="triggerThreshold">Trigger press threshold in the range 0-1.</param>
    /// <param name="stickCurve">Analog stick response exponent in the range 0.5-2.</param>
    /// <returns>A bit mask where bit <c>(int)action</c> is set when that action is pressed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a threshold is outside its supported range.</exception>
    public static int ResolveMask(
        InputProfile profile,
        GamepadState state,
        float deadZone = GamepadMapper.DefaultDeadZone,
        float triggerThreshold = GamepadMapper.DefaultTriggerThreshold,
        float stickCurve = GamepadMapper.DefaultStickCurve)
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

        if (!float.IsFinite(stickCurve)
            || stickCurve is < GamepadMapper.MinStickCurve or > GamepadMapper.MaxStickCurve)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stickCurve),
                stickCurve,
                "The stick curve must be between 0.5 and 2.");
        }

        var mask = 0;
        foreach ((var actionName, var controlName) in profile.GamepadHotkeys)
        {
            if (HotkeyRouter.TryParseActionName(actionName, out HotkeyAction action)
                && action != HotkeyAction.None
                && GamepadMapper.IsControlPressed(
                    controlName,
                    state,
                    deadZone,
                    triggerThreshold,
                    stickCurve))
            {
                mask |= 1 << (int)action;
            }
        }

        return mask;
    }

    /// <summary>Gets the actions set in a mask in enum order.</summary>
    /// <param name="mask">Action bit mask returned by <see cref="ResolveMask"/>.</param>
    /// <returns>The set actions.</returns>
    public static IReadOnlyList<HotkeyAction> Decode(int mask)
    {
        var actions = new List<HotkeyAction>();
        foreach (HotkeyAction action in HotkeyBindingEditor.Actions)
        {
            if ((mask & (1 << (int)action)) != 0)
            {
                actions.Add(action);
            }
        }

        return actions;
    }
}
