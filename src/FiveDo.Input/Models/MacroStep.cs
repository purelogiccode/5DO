namespace FiveDo.Input;

/// <summary>
/// One button state change inside a macro, measured from the macro's first frame.
/// </summary>
/// <remarks>
/// The state applies from <see cref="Frame"/> until the next step. Steps are stored in
/// ascending frame order and are coalesced per frame by <see cref="MacroBinding.Normalize"/>.
/// </remarks>
public sealed class MacroStep
{
    /// <summary>Gets or sets the zero-based frame offset from the macro start.</summary>
    public int Frame { get; set; }

    /// <summary>Gets or sets the buttons held from this frame onward.</summary>
    public ControllerButton Buttons { get; set; }

    /// <summary>Creates a deep copy of this step.</summary>
    /// <returns>An independent step with the same values.</returns>
    public MacroStep Clone()
    {
        return (MacroStep)MemberwiseClone();
    }
}
