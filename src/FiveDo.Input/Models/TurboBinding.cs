using System;

namespace FiveDo.Input;

/// <summary>
/// Per-player autofire for one 3DO gamepad button.
/// </summary>
/// <remarks>
/// A turbo binding substitutes the bound button's normal state with a 50% duty pulse.
/// The pulse is computed from the emulated frame count, so it is deterministic and
/// recorded input, movies, and netplay peers see the same effective state.
/// </remarks>
public sealed class TurboBinding
{
    /// <summary>The smallest supported pulse rate in hertz.</summary>
    public const int MinRateHz = 2;

    /// <summary>The largest supported pulse rate in hertz.</summary>
    public const int MaxRateHz = 30;

    /// <summary>The default pulse rate in hertz.</summary>
    public const int DefaultRateHz = 10;

    /// <summary>Gets or sets the zero-based player index (0-7).</summary>
    public int Player { get; set; }

    /// <summary>Gets or sets the single 3DO button that pulses.</summary>
    public ControllerButton Button { get; set; }

    /// <summary>Gets or sets the pulse rate in hertz (2-30).</summary>
    public int RateHz { get; set; } = DefaultRateHz;

    /// <summary>Gets or sets whether autofire follows the held button or a toggle.</summary>
    public TurboMode Mode { get; set; } = TurboMode.Hold;

    /// <summary>Creates a deep copy of this binding.</summary>
    /// <returns>An independent binding with the same values.</returns>
    public TurboBinding Clone()
    {
        return (TurboBinding)MemberwiseClone();
    }

    /// <summary>Repairs a binding loaded from JSON or edited by hand.</summary>
    public void Normalize()
    {
        Player = Math.Clamp(Player, 0, PbusEncoder.MaxPorts - 1);
        Button = IsSingleButton(Button) ? Button : ControllerButton.None;
        RateHz = Math.Clamp(RateHz, MinRateHz, MaxRateHz);
        if (!Enum.IsDefined(Mode))
        {
            Mode = TurboMode.Hold;
        }
    }

    /// <summary>Gets whether a button mask names exactly one gamepad button.</summary>
    /// <param name="button">Button mask to test.</param>
    /// <returns><see langword="true"/> for one defined non-empty button flag.</returns>
    public static bool IsSingleButton(ControllerButton button)
    {
        if (button == ControllerButton.None)
        {
            return false;
        }

        var value = (int)button;
        return value > 0 && (value & (value - 1)) == 0 && Enum.IsDefined(button);
    }
}
