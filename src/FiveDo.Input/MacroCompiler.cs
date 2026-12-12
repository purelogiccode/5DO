using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FiveDo.Input;

/// <summary>
/// Converts a frame-stamped input script (as written by <see cref="InputRecorder"/>)
/// into a one-shot <see cref="MacroBinding"/>.
/// </summary>
public static class MacroCompiler
{
    /// <summary>Builds a macro from the selected player's script entries.</summary>
    /// <param name="name">Macro display name; an empty value is replaced by Normalize.</param>
    /// <param name="player">Zero-based player index to keep.</param>
    /// <param name="trigger">Single 3DO button that starts the macro.</param>
    /// <param name="entries">Parsed input-script entries for every player.</param>
    /// <returns>A normalized macro whose first step is at frame zero.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the player index is outside 0-7.</exception>
    /// <exception cref="ArgumentException">Thrown when the trigger is not one button.</exception>
    /// <exception cref="InvalidDataException">
    /// Thrown when the script has no entries for the player or no button presses.
    /// </exception>
    public static MacroBinding CreateFromScript(
        string? name,
        int player,
        ControllerButton trigger,
        IReadOnlyList<InputScriptEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, PbusEncoder.MaxPorts);
        if (!TurboBinding.IsSingleButton(trigger))
        {
            throw new ArgumentException("The macro trigger must be one 3DO button.", nameof(trigger));
        }

        List<InputScriptEntry> playerEntries = entries
            .Where(entry => entry.Player == player)
            .OrderBy(entry => entry.Frame)
            .ToList();
        if (playerEntries.Count == 0)
        {
            throw new InvalidDataException(
                $"The input script has no entries for player {player + 1}.");
        }

        int baseFrame = playerEntries[0].Frame;
        var steps = playerEntries
            .Select(entry => new MacroStep
            {
                Frame = entry.Frame - baseFrame,
                Buttons = entry.State.Buttons,
            })
            .ToList();
        if (steps[^1].Buttons != ControllerButton.None)
        {
            steps.Add(new MacroStep { Frame = steps[^1].Frame + 1 });
        }

        var macro = new MacroBinding
        {
            Name = name?.Trim() ?? string.Empty,
            Player = player,
            Trigger = trigger,
            DurationFrames = steps[^1].Frame + 1,
            Steps = steps,
        };
        macro.Normalize();
        if (macro.GetButtonMask() == ControllerButton.None)
        {
            throw new InvalidDataException(
                "The input script contains no button presses for this player.");
        }

        return macro;
    }
}
