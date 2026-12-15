using System;
using System.Collections.Generic;

namespace FiveDo.Input;

/// <summary>
/// Guided "Detect and map" capture state for one gamepad device.
/// </summary>
/// <remarks>
/// The wizard prompts for each 3DO button in order, watches raw samples for the next
/// newly pressed physical control, and stores that control in the device profile.
/// Capture is edge-triggered, so holding a control does not advance several steps.
/// </remarks>
public sealed class GamepadDeviceMappingWizard
{
    /// <summary>Gets the default 3DO buttons prompted by the wizard, in capture order.</summary>
    public static IReadOnlyList<ControllerButton> DefaultTargets { get; } =
    [
        ControllerButton.A,
        ControllerButton.B,
        ControllerButton.C,
        ControllerButton.P,
        ControllerButton.X,
        ControllerButton.L,
        ControllerButton.R,
        ControllerButton.Up,
        ControllerButton.Down,
        ControllerButton.Left,
        ControllerButton.Right,
    ];

    private readonly List<ControllerButton> _targets;

    /// <summary>Initializes a new mapping wizard for a device.</summary>
    /// <param name="device">Connected device identity.</param>
    /// <param name="player">One-based target 3DO player port, 1-8.</param>
    /// <param name="initialBindings">
    /// Optional starting bindings copied into the profile. <see langword="null"/> starts with
    /// an empty mapping override.
    /// </param>
    /// <param name="targets">Optional target button order; defaults to <see cref="DefaultTargets"/>.</param>
    public GamepadDeviceMappingWizard(
        GamepadDeviceInfo device,
        int player,
        IDictionary<string, ControllerButton>? initialBindings = null,
        IEnumerable<ControllerButton>? targets = null)
    {
        var targetList = new List<ControllerButton>();
        foreach (ControllerButton target in targets ?? DefaultTargets)
        {
            if (target != ControllerButton.None && (target & (target - 1)) == ControllerButton.None)
            {
                targetList.Add(target);
            }
        }

        _targets = targetList;
        Profile = GamepadDeviceProfile.Create(
            device,
            player,
            initialBindings is null
                ? new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, ControllerButton>(initialBindings, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Gets the device profile being edited.</summary>
    public GamepadDeviceProfile Profile { get; }

    /// <summary>Gets the prompted 3DO buttons in capture order.</summary>
    public IReadOnlyList<ControllerButton> Targets => _targets;

    /// <summary>Gets the current zero-based step.</summary>
    public int Step { get; private set; }

    /// <summary>Gets a value indicating whether every target button has been processed.</summary>
    public bool IsComplete => Step >= _targets.Count;

    /// <summary>Gets the 3DO button currently awaiting a physical control.</summary>
    public ControllerButton CurrentTarget => IsComplete ? ControllerButton.None : _targets[Step];

    /// <summary>Detects a newly pressed physical control between two raw samples.</summary>
    /// <param name="previous">Previous raw sample.</param>
    /// <param name="current">Current raw sample.</param>
    /// <param name="deadZone">Stick dead zone, 0-1.</param>
    /// <param name="triggerThreshold">Trigger threshold, 0-1.</param>
    /// <param name="stickCurve">Stick response curve, 0.5-2.</param>
    /// <returns>The first newly pressed control name, or <see langword="null"/> when nothing new is pressed.</returns>
    public static string? DetectNewControl(
        GamepadState previous,
        GamepadState current,
        float deadZone = GamepadMapper.DefaultDeadZone,
        float triggerThreshold = GamepadMapper.DefaultTriggerThreshold,
        float stickCurve = GamepadMapper.DefaultStickCurve)
    {
        foreach (var name in GamepadMapper.BindingNames)
        {
            if (GamepadMapper.IsControlPressed(name, current, deadZone, triggerThreshold, stickCurve)
                && !GamepadMapper.IsControlPressed(name, previous, deadZone, triggerThreshold, stickCurve))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Captures a newly pressed control and maps it to the current target button.</summary>
    /// <param name="previous">Previous raw sample.</param>
    /// <param name="current">Current raw sample.</param>
    /// <param name="deadZone">Stick dead zone, 0-1.</param>
    /// <param name="triggerThreshold">Trigger threshold, 0-1.</param>
    /// <param name="stickCurve">Stick response curve, 0.5-2.</param>
    /// <returns>The captured control name, or <see langword="null"/> when no new control was pressed or the wizard is complete.</returns>
    public string? Capture(
        GamepadState previous,
        GamepadState current,
        float deadZone = GamepadMapper.DefaultDeadZone,
        float triggerThreshold = GamepadMapper.DefaultTriggerThreshold,
        float stickCurve = GamepadMapper.DefaultStickCurve)
    {
        if (IsComplete)
        {
            return null;
        }

        string? control = DetectNewControl(previous, current, deadZone, triggerThreshold, stickCurve);
        if (control is null)
        {
            return null;
        }

        MapControl(control);
        return control;
    }

    /// <summary>Maps a named physical control to the current target button and advances.</summary>
    /// <param name="controlName">Physical control name from <see cref="GamepadMapper.BindingNames"/>.</param>
    /// <returns><see langword="true"/> when the control was applied.</returns>
    public bool MapControl(string controlName)
    {
        if (IsComplete || string.IsNullOrWhiteSpace(controlName) || !IsKnownControl(controlName))
        {
            return false;
        }

        Profile.Gamepad ??= new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase);
        Profile.Gamepad[controlName.Trim()] = CurrentTarget;
        Step++;
        return true;
    }

    /// <summary>Skips the current target button without changing its mapping.</summary>
    /// <returns><see langword="true"/> when a step was skipped.</returns>
    public bool Skip()
    {
        if (IsComplete)
        {
            return false;
        }

        Step++;
        return true;
    }

    private static bool IsKnownControl(string name)
    {
        foreach (var candidate in GamepadMapper.BindingNames)
        {
            if (string.Equals(candidate, name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
