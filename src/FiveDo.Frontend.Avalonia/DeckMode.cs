using System;

namespace FiveDo.Frontend.Avalonia;

/// <summary>Dialog dimensions and text sizes used by the first-run welcome guide.</summary>
/// <param name="Width">Window width.</param>
/// <param name="Height">Window height.</param>
/// <param name="HeaderFontSize">Welcome heading size.</param>
/// <param name="BodyFontSize">Body and action label size.</param>
/// <param name="ButtonHeight">Minimum action-button height.</param>
/// <param name="ButtonFontSize">Action-button label size.</param>
internal sealed record WelcomeLayout(
    double Width,
    double Height,
    double HeaderFontSize,
    double BodyFontSize,
    double ButtonHeight,
    double ButtonFontSize);

/// <summary>Desktop layout values used by the main window.</summary>
/// <param name="MenuFontSize">Top-level menu label size.</param>
/// <param name="ToolbarCaptionFontSize">Toolbar caption size.</param>
/// <param name="SectionTitleFontSize">Library section heading size.</param>
/// <param name="StatusFontSize">Status bar text size.</param>
/// <param name="LibraryCardSize">Default library card size.</param>
internal sealed record DeckMainLayout(
    double MenuFontSize,
    double ToolbarCaptionFontSize,
    double SectionTitleFontSize,
    double StatusFontSize,
    double LibraryCardSize);

/// <summary>
/// Detects a Steam Deck-style session so the first-run BIOS offer can use a larger,
/// touch- and controller-friendly layout.
/// </summary>
internal static class DeckMode
{
    /// <summary>
    /// Returns whether the current process looks like a Steam Deck or gamescope session.
    /// </summary>
    /// <param name="readEnvironment">
    /// Optional environment reader for tests. Defaults to
    /// <see cref="Environment.GetEnvironmentVariable(string)"/>.
    /// </param>
    internal static bool IsDeckSession(Func<string, string?>? readEnvironment = null)
    {
        readEnvironment ??= Environment.GetEnvironmentVariable;
        return IsEnabled(readEnvironment("SteamDeck"))
            || IsEnabled(readEnvironment("SteamOS"))
            || IsEnabled(readEnvironment("SteamGamepadUI"))
            || (readEnvironment("XDG_CURRENT_DESKTOP")?.Contains("gamescope", StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>Returns the welcome-dialog layout for the current session.</summary>
    /// <param name="deck">Whether the Deck layout should be used.</param>
    internal static WelcomeLayout Welcome(bool deck) =>
        deck
            ? new WelcomeLayout(
                Width: 960,
                Height: 680,
                HeaderFontSize: 30,
                BodyFontSize: 18,
                ButtonHeight: 54,
                ButtonFontSize: 18)
            : new WelcomeLayout(
                Width: 560,
                Height: 500,
                HeaderFontSize: 22,
                BodyFontSize: 13,
                ButtonHeight: 32,
                ButtonFontSize: 13);

    /// <summary>Returns the main-window layout for the current session.</summary>
    /// <param name="deck">Whether the Deck layout should be used.</param>
    internal static DeckMainLayout MainLayout(bool deck) =>
        deck
            ? new DeckMainLayout(
                MenuFontSize: 14,
                ToolbarCaptionFontSize: 12,
                SectionTitleFontSize: 18,
                StatusFontSize: 13,
                LibraryCardSize: 220)
            : new DeckMainLayout(
                MenuFontSize: 12,
                ToolbarCaptionFontSize: 10.5,
                SectionTitleFontSize: 15,
                StatusFontSize: 11,
                LibraryCardSize: 176);

    private static bool IsEnabled(string? value)
    {
        return value is not null
            && (string.Equals(value, "1", StringComparison.Ordinal)
                || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase));
    }
}
