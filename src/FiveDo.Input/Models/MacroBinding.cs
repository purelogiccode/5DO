using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveDo.Input;

/// <summary>
/// A recorded button sequence triggered by one 3DO button on one player.
/// </summary>
/// <remarks>
/// <para>
/// A macro starts on the rising edge of <see cref="Trigger"/> and replays its steps at
/// emulated frame boundaries. While it runs, the buttons named by its steps are taken
/// from the macro instead of the live pad; every other button still passes through. The
/// trigger button is suppressed for the duration unless a step explicitly includes it,
/// so a dedicated combo button does not also perform its normal action.
/// </para>
/// <para>
/// <see cref="DurationFrames"/> is the number of frames the macro owns the masked
/// buttons. The last step's state holds until the duration ends.
/// </para>
/// </remarks>
public sealed class MacroBinding
{
    /// <summary>The smallest supported macro duration in frames.</summary>
    public const int MinDurationFrames = 1;

    /// <summary>The largest supported macro duration in frames (100 seconds at 60 Hz).</summary>
    public const int MaxDurationFrames = 6000;

    /// <summary>Gets or sets the display name shown in the bindings list.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the zero-based player index (0-7).</summary>
    public int Player { get; set; }

    /// <summary>Gets or sets the single 3DO button that starts the macro.</summary>
    public ControllerButton Trigger { get; set; }

    /// <summary>Gets or sets the number of frames the macro owns its buttons.</summary>
    public int DurationFrames { get; set; } = MinDurationFrames;

    /// <summary>Gets the frame-ordered button steps.</summary>
    public IList<MacroStep> Steps { get; set; } = new List<MacroStep>();

    /// <summary>Creates a deep copy of this macro.</summary>
    /// <returns>An independent macro with copied steps.</returns>
    public MacroBinding Clone()
    {
        return new MacroBinding
        {
            Name = Name,
            Player = Player,
            Trigger = Trigger,
            DurationFrames = DurationFrames,
            Steps = Steps.Select(step => step.Clone()).ToList(),
        };
    }

    /// <summary>Repairs a macro loaded from JSON or edited by hand.</summary>
    public void Normalize()
    {
        Player = Math.Clamp(Player, 0, PbusEncoder.MaxPorts - 1);
        Trigger = TurboBinding.IsSingleButton(Trigger) ? Trigger : ControllerButton.None;
        // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
        Name = Name?.Trim() ?? string.Empty;
        if (Name.Length == 0)
        {
            Name = $"Macro {Trigger}";
        }

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (Steps is null)
        {
            Steps = new List<MacroStep>();
        }

        Steps = Steps
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            .Where(step => step is not null && step.Frame >= 0)
            .OrderBy(step => step.Frame)
            .ToList();
        var coalesced = new List<MacroStep>(Steps.Count);
        foreach (MacroStep step in Steps)
        {
            if (coalesced.Count > 0 && coalesced[^1].Frame == step.Frame)
            {
                coalesced[^1] = step;
            }
            else
            {
                coalesced.Add(step);
            }
        }

        Steps = coalesced;
        int lastFrame = Steps.Count == 0 ? 0 : Steps[^1].Frame;
        DurationFrames = Math.Clamp(DurationFrames, MinDurationFrames, MaxDurationFrames);
        if (DurationFrames <= lastFrame)
        {
            DurationFrames = Math.Min(MaxDurationFrames, lastFrame + 1);
        }
    }

    /// <summary>Gets the buttons that this macro controls while it runs.</summary>
    /// <returns>The union of every step's buttons.</returns>
    public ControllerButton GetButtonMask()
    {
        ControllerButton mask = ControllerButton.None;
        foreach (MacroStep step in Steps)
        {
            mask |= step.Buttons;
        }

        return mask;
    }
}
