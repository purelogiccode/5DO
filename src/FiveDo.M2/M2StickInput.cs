using System.Runtime.InteropServices;

namespace FiveDo.M2;

/// <summary>
/// Input state for a 3DO/M2 control-port analog joystick or steering wheel.
/// </summary>
/// <remarks>
/// Portfolio's <c>StickDriver</c> and <c>SteeringWheelDriver</c> decode the nine-byte
/// extended-ID pod input as three packed ten-bit axes and upper button bits.
/// <see cref="X"/>, <see cref="Y"/>, and <see cref="Z"/> are clamped to 0..1023 when
/// encoded; <see cref="Buttons"/> uses the left-justified <c>StickEventData</c> bit
/// positions (bits 31-18, with <see cref="ButtonFire"/> and the other constants below).
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct M2StickInput
{
    /// <summary>Gets the fire button bit.</summary>
    public const uint ButtonFire = 0x8000_0000u;

    /// <summary>Gets the A button bit.</summary>
    public const uint ButtonA = 0x4000_0000u;

    /// <summary>Gets the B button bit.</summary>
    public const uint ButtonB = 0x2000_0000u;

    /// <summary>Gets the C button bit.</summary>
    public const uint ButtonC = 0x1000_0000u;

    /// <summary>Gets the up direction bit.</summary>
    public const uint ButtonUp = 0x0800_0000u;

    /// <summary>Gets the down direction bit.</summary>
    public const uint ButtonDown = 0x0400_0000u;

    /// <summary>Gets the right direction bit.</summary>
    public const uint ButtonRight = 0x0200_0000u;

    /// <summary>Gets the left direction bit.</summary>
    public const uint ButtonLeft = 0x0100_0000u;

    /// <summary>Gets the play button bit.</summary>
    public const uint ButtonPlay = 0x0080_0000u;

    /// <summary>Gets the stop button bit.</summary>
    public const uint ButtonStop = 0x0040_0000u;

    /// <summary>Gets the left-shift button bit.</summary>
    public const uint ButtonLeftShift = 0x0020_0000u;

    /// <summary>Gets the right-shift button bit.</summary>
    public const uint ButtonRightShift = 0x0010_0000u;

    /// <summary>Gets the hardware capability field bits.</summary>
    public const uint CapabilityMask = 0x000C_0000u;

    /// <summary>Gets the four-way hardware capability bit.</summary>
    public const uint CapabilityFourWay = 0x0008_0000u;

    /// <summary>Gets the turbulence hardware capability bit.</summary>
    public const uint CapabilityTurbulence = 0x0004_0000u;

    /// <summary>Gets the horizontal axis position in the ten-bit range 0..1023 (center 512).</summary>
    public ushort X { get; init; }

    /// <summary>Gets the vertical axis position in the ten-bit range 0..1023 (center 512).</summary>
    public ushort Y { get; init; }

    /// <summary>Gets the depth/throttle axis position in the ten-bit range 0..1023.</summary>
    public ushort Z { get; init; }

    /// <summary>Gets the left-justified button bits (hardware-representable bits 31-18).</summary>
    public uint Buttons { get; init; }
}
