using System.Runtime.InteropServices;

namespace FiveDo.M2;

/// <summary>
/// One snapshot of M2 board inputs and DIP switches.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct M2InputState
{
    /// <summary>Gets the board DIP switch byte.</summary>
    public byte DipSwitches { get; init; }

    /// <summary>Gets a value indicating whether the service button is pressed.</summary>
    public bool Service { get; init; }

    /// <summary>Gets a value indicating whether the second service button (light-gun sets) is pressed.</summary>
    public bool Service2 { get; init; }

    /// <summary>Gets a value indicating whether the third service button (light-gun sets) is pressed.</summary>
    public bool Service3 { get; init; }

    /// <summary>Gets the coin-slot bit mask.</summary>
    public byte CoinMask { get; init; }

    /// <summary>
    /// Gets the start-button bit mask. For daisy-chained home M2 pads, bit N-1 maps
    /// to the Start button on pad N.
    /// </summary>
    public byte StartMask { get; init; }

    /// <summary>Gets player 1 input.</summary>
    public M2PlayerInput Player1 { get; init; }

    /// <summary>Gets player 2 input.</summary>
    public M2PlayerInput Player2 { get; init; }

    /// <summary>Gets player 3 input.</summary>
    public M2PlayerInput Player3 { get; init; }

    /// <summary>Gets player 4 input.</summary>
    public M2PlayerInput Player4 { get; init; }

    /// <summary>Gets control-port mouse input.</summary>
    public M2MouseInput Mouse { get; init; }

    /// <summary>Gets control-port analog joystick input when the extended 0x01 pod is enabled.</summary>
    public M2StickInput AnalogStick { get; init; }

    /// <summary>Gets control-port steering wheel input when the extended 0x06 pod is enabled.</summary>
    public M2StickInput SteeringWheel { get; init; }

    /// <summary>Gets control-port light-gun input when the 0x4D pod is enabled.</summary>
    public M2LightGunInput LightGun { get; init; }

    /// <summary>Gets a neutral input state with every button released.</summary>
    public static M2InputState Empty => default;
}
