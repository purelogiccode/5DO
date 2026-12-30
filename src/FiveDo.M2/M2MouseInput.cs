using System.Runtime.InteropServices;

namespace FiveDo.M2;

/// <summary>
/// Input state for one 3DO/M2 control-port mouse.
/// </summary>
/// <remarks>
/// The mouse report is the four-byte <c>0x49</c> stream decoded by Portfolio's
/// <c>MouseDriver</c>: a button nibble in byte 1 followed by packed ten-bit
/// two's-complement X and Y deltas. <see cref="Buttons"/> uses the protocol's
/// bit positions in the upper nibble (<see cref="ButtonLeft"/> etc.), and
/// <see cref="DeltaX"/>/<see cref="DeltaY"/> are clamped to -512..511 when encoded.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct M2MouseInput
{
    /// <summary>Gets the button bit for the left mouse button.</summary>
    public const byte ButtonLeft = 0x80;

    /// <summary>Gets the button bit for the middle mouse button.</summary>
    public const byte ButtonMiddle = 0x40;

    /// <summary>Gets the button bit for the right mouse button.</summary>
    public const byte ButtonRight = 0x20;

    /// <summary>Gets the button bit for the shift/modifier button.</summary>
    public const byte ButtonShift = 0x10;

    /// <summary>Gets the horizontal movement delta in the mouse's ten-bit signed range.</summary>
    public short DeltaX { get; init; }

    /// <summary>Gets the vertical movement delta in the mouse's ten-bit signed range.</summary>
    public short DeltaY { get; init; }

    /// <summary>Gets the mouse button bit mask in the protocol's upper-nibble positions.</summary>
    public byte Buttons { get; init; }
}
