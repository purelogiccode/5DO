using System;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Input;

/// <summary>A desktop focus action produced by a raw gamepad sample.</summary>
internal enum DesktopGamepadAction
{
    /// <summary>No new action.</summary>
    None,

    /// <summary>Move focus up.</summary>
    Up,

    /// <summary>Move focus down.</summary>
    Down,

    /// <summary>Move focus left.</summary>
    Left,

    /// <summary>Move focus right.</summary>
    Right,

    /// <summary>Activate the focused control.</summary>
    Accept,

    /// <summary>Cancel or close the focused surface.</summary>
    Cancel,

    /// <summary>Open or focus the menu.</summary>
    Menu,
}

/// <summary>
/// Turns raw gamepad samples into edge-triggered desktop focus actions. The navigator is
/// independent of Avalonia so the dead zone and repeat timing can be unit tested.
/// </summary>
internal sealed class DesktopGamepadNavigator
{
    /// <summary>The left-stick magnitude needed before a direction is accepted.</summary>
    internal const double DefaultDeadZone = 0.55;

    /// <summary>Delay before a held direction starts repeating.</summary>
    internal const int InitialRepeatDelayMilliseconds = 380;

    /// <summary>Delay between repeated directions while held.</summary>
    internal const int RepeatIntervalMilliseconds = 95;

    private readonly double _deadZone;
    private GamepadButtons _lastButtons;
    private DesktopGamepadAction _heldDirection;
    private long _nextRepeatMilliseconds;

    /// <summary>Creates a navigator with the default dead zone.</summary>
    internal DesktopGamepadNavigator()
        : this(DefaultDeadZone)
    {
    }

    /// <summary>Creates a navigator with an explicit left-stick dead zone.</summary>
    /// <param name="deadZone">Magnitude in the inclusive range 0 through 1.</param>
    internal DesktopGamepadNavigator(double deadZone)
    {
        if (double.IsNaN(deadZone) || deadZone < 0 || deadZone > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(deadZone));
        }

        _deadZone = deadZone;
    }

    /// <summary>Processes one raw sample and returns at most one focus action.</summary>
    /// <param name="state">Raw platform gamepad sample.</param>
    /// <param name="timestampMilliseconds">Monotonic timestamp used for repeat timing.</param>
    /// <returns>The edge-triggered action, or <see cref="DesktopGamepadAction.None"/>.</returns>
    internal DesktopGamepadAction Update(GamepadState state, long timestampMilliseconds)
    {
        GamepadButtons pressed = state.Buttons & ~_lastButtons;
        _lastButtons = state.Buttons;

        if ((pressed & GamepadButtons.South) != GamepadButtons.None)
        {
            return DesktopGamepadAction.Accept;
        }

        if ((pressed & GamepadButtons.East) != GamepadButtons.None)
        {
            return DesktopGamepadAction.Cancel;
        }

        if ((pressed & GamepadButtons.Start) != GamepadButtons.None)
        {
            return DesktopGamepadAction.Menu;
        }

        DesktopGamepadAction direction = ResolveDirection(state);
        if (direction == DesktopGamepadAction.None)
        {
            _heldDirection = DesktopGamepadAction.None;
            return DesktopGamepadAction.None;
        }

        if (direction != _heldDirection)
        {
            _heldDirection = direction;
            _nextRepeatMilliseconds = timestampMilliseconds + InitialRepeatDelayMilliseconds;
            return direction;
        }

        if (timestampMilliseconds < _nextRepeatMilliseconds)
        {
            return DesktopGamepadAction.None;
        }

        _nextRepeatMilliseconds = timestampMilliseconds + RepeatIntervalMilliseconds;
        return direction;
    }

    /// <summary>Clears held state after a modal surface closes or input is lost.</summary>
    internal void Reset()
    {
        _lastButtons = GamepadButtons.None;
        _heldDirection = DesktopGamepadAction.None;
        _nextRepeatMilliseconds = 0;
    }

    private DesktopGamepadAction ResolveDirection(GamepadState state)
    {
        if ((state.Buttons & GamepadButtons.DpadUp) != GamepadButtons.None
            || state.LeftStickY >= _deadZone)
        {
            return DesktopGamepadAction.Up;
        }

        if ((state.Buttons & GamepadButtons.DpadDown) != GamepadButtons.None
            || state.LeftStickY <= -_deadZone)
        {
            return DesktopGamepadAction.Down;
        }

        if ((state.Buttons & GamepadButtons.DpadLeft) != GamepadButtons.None
            || state.LeftStickX <= -_deadZone)
        {
            return DesktopGamepadAction.Left;
        }

        if ((state.Buttons & GamepadButtons.DpadRight) != GamepadButtons.None
            || state.LeftStickX >= _deadZone)
        {
            return DesktopGamepadAction.Right;
        }

        return DesktopGamepadAction.None;
    }
}
