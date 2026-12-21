using System.Runtime.InteropServices;

namespace FiveDo.M2;

/// <summary>
/// Input state for one M2 player.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct M2PlayerInput
{
    /// <summary>Gets the horizontal stick axis, normally -128 to 127.</summary>
    public sbyte StickX { get; init; }

    /// <summary>Gets the vertical stick axis, normally -128 to 127.</summary>
    public sbyte StickY { get; init; }

    /// <summary>Gets the player button bit mask.</summary>
    public ushort Buttons { get; init; }

    /// <summary>Gets the light-gun X coordinate in screen pixels.</summary>
    public ushort GunX { get; init; }

    /// <summary>Gets the light-gun Y coordinate in screen pixels.</summary>
    public ushort GunY { get; init; }

    /// <summary>Gets a value indicating whether the light-gun trigger is pressed.</summary>
    public bool Trigger { get; init; }

    /// <summary>Gets a value indicating whether the light-gun reload is pressed.</summary>
    public bool Reload { get; init; }

    /// <summary>Gets a value indicating whether the light-gun aim-up input is pressed.</summary>
    public bool AimUp { get; init; }
}
