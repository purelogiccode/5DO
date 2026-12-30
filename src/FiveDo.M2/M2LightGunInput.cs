using System.Runtime.InteropServices;

namespace FiveDo.M2;

/// <summary>
/// Input state for a 3DO/M2 control-port light gun.
/// </summary>
/// <remarks>
/// Portfolio's <c>LightGunDriver</c> decodes the five-byte 0x4D report as five
/// left-justified button bits (only <see cref="ButtonTrigger"/> is defined), a 20-bit
/// internal-clock counter measured from vertical blanking to beam detection, and a
/// five-bit count of successive scanlines hit by the light pulse (zero means no hit).
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct M2LightGunInput
{
    /// <summary>Gets the main light-gun trigger bit.</summary>
    public const uint ButtonTrigger = 0x8000_0000u;

    /// <summary>Gets the left-justified button bits (hardware-representable bits 31-27).</summary>
    public uint Buttons { get; init; }

    /// <summary>Gets the twenty-bit light-gun timing counter (masked to 0..0xFFFFF).</summary>
    public uint Counter { get; init; }

    /// <summary>Gets the five-bit line pulse/hit count (masked to 0..31; zero means no hit).</summary>
    public byte LinePulseCount { get; init; }
}
