using System;

namespace FiveDo.Input;

/// <summary>
/// Canonical keyboard key names used by the desktop frontend and aliases for older profiles.
/// </summary>
/// <remarks>
/// Avalonia reports the main Enter and Backspace keys as <c>Return</c> and <c>Back</c>.
/// Older 5DO profiles stored them as <c>Enter</c> and <c>Backspace</c>, so those names
/// never matched a physical key event. Normalize legacy names at load time and in every
/// key lookup so existing settings keep working.
/// </remarks>
public static class KeyNames
{
    /// <summary>Canonical name for the main Enter/Return key.</summary>
    public const string ReturnKey = "Return";

    /// <summary>Canonical name for the Backspace key.</summary>
    public const string BackKey = "Back";

    /// <summary>Normalizes a key name to its canonical desktop key name.</summary>
    /// <param name="key">Key name from a profile or input event.</param>
    /// <returns>The canonical key name, or an empty string when the input is blank.</returns>
    public static string Normalize(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        var trimmed = key.Trim();
        if (string.Equals(trimmed, "Enter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, ReturnKey, StringComparison.OrdinalIgnoreCase))
        {
            return ReturnKey;
        }

        if (string.Equals(trimmed, "Backspace", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, BackKey, StringComparison.OrdinalIgnoreCase))
        {
            return BackKey;
        }

        return trimmed;
    }

    /// <summary>Gets the friendly display name for a key.</summary>
    /// <param name="key">Key name from a profile or input event.</param>
    /// <returns>The display name, or an empty string when the input is blank.</returns>
    public static string DisplayName(string? key)
    {
        var normalized = Normalize(key);
        return normalized switch
        {
            ReturnKey => "Enter",
            BackKey => "Backspace",
            _ => normalized,
        };
    }
}
