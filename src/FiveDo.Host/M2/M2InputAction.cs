using System;
using System.Collections.Generic;

namespace FiveDo.Host.M2;

/// <summary>
/// Logical 3DO M2 player action that can be bound to keyboard keys and gamepad controls.
/// </summary>
public enum M2InputAction
{
    /// <summary>Stick up / up direction.</summary>
    StickUp,

    /// <summary>Stick down / down direction.</summary>
    StickDown,

    /// <summary>Stick left / left direction.</summary>
    StickLeft,

    /// <summary>Stick right / right direction.</summary>
    StickRight,

    /// <summary>Primary button A.</summary>
    A,

    /// <summary>Button B.</summary>
    B,

    /// <summary>Button C.</summary>
    C,

    /// <summary>Button D.</summary>
    D,

    /// <summary>Button E.</summary>
    E,

    /// <summary>Button F.</summary>
    F,

    /// <summary>Trigger / fire input (arcade trigger or light-gun trigger).</summary>
    Trigger,

    /// <summary>Start button.</summary>
    Start,

    /// <summary>Coin / select input.</summary>
    Coin,

    /// <summary>Service button.</summary>
    Service,

    /// <summary>Second service button (light-gun sets).</summary>
    Service2,

    /// <summary>Third service button (light-gun sets).</summary>
    Service3,

    /// <summary>Light-gun aim-up input.</summary>
    AimUp,

    /// <summary>Light-gun reload input.</summary>
    Reload,
}

/// <summary>
/// Presentation names and ordered action list for <see cref="M2InputAction"/>.
/// </summary>
public static class M2InputActions
{
    /// <summary>Gets all bindable actions in binding-editor order.</summary>
    public static IReadOnlyList<M2InputAction> All { get; } = Enum.GetValues<M2InputAction>();

    /// <summary>Gets a short human-readable label for an action.</summary>
    /// <param name="action">Action to describe.</param>
    /// <returns>The display label.</returns>
    public static string GetDisplayName(M2InputAction action)
    {
        return action switch
        {
            M2InputAction.StickUp => "Stick Up",
            M2InputAction.StickDown => "Stick Down",
            M2InputAction.StickLeft => "Stick Left",
            M2InputAction.StickRight => "Stick Right",
            M2InputAction.A => "A",
            M2InputAction.B => "B",
            M2InputAction.C => "C",
            M2InputAction.D => "D",
            M2InputAction.E => "E",
            M2InputAction.F => "F",
            M2InputAction.Trigger => "Trigger / Fire",
            M2InputAction.Start => "Start",
            M2InputAction.Coin => "Coin / Select",
            M2InputAction.Service => "Service",
            M2InputAction.Service2 => "Service 2",
            M2InputAction.Service3 => "Service 3",
            M2InputAction.AimUp => "Aim Up",
            M2InputAction.Reload => "Reload",
            _ => action.ToString(),
        };
    }
}
