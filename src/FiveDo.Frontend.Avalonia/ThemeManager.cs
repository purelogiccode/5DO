using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia;

/// <summary>Swaps the desktop palette resource dictionary at runtime.</summary>
internal static class ThemeManager
{
    internal const string DarkMarker = "ThemeMarkerDark";
    internal const string LightMarker = "ThemeMarkerLight";
    internal const string HighContrastMarker = "ThemeMarkerHighContrast";

    private const string DarkPalette = "avares://FiveDo/Styles/Palette.axaml";
    private const string LightPalette = "avares://FiveDo/Styles/ThemeLight.axaml";
    private const string HighContrastPalette = "avares://FiveDo/Styles/ThemeHighContrast.axaml";

    private static IResourceProvider? _dark;
    private static IResourceProvider? _light;
    private static IResourceProvider? _highContrast;

    /// <summary>Gets the palette URI for a theme.</summary>
    /// <param name="theme">Theme to resolve.</param>
    /// <returns>The Avalonia resource URI.</returns>
    internal static string GetPaletteUri(UiTheme theme)
    {
        return theme switch
        {
            UiTheme.Light => LightPalette,
            UiTheme.HighContrast => HighContrastPalette,
            _ => DarkPalette,
        };
    }

    /// <summary>Gets the Fluent theme variant used by the control templates.</summary>
    /// <param name="theme">Application theme.</param>
    /// <returns>
    /// <see cref="ThemeVariant.Light"/> for the light palette; the dark variant for dark
    /// and high contrast (the palette supplies the high-contrast colors).
    /// </returns>
    internal static ThemeVariant ResolveThemeVariant(UiTheme theme)
    {
        return theme == UiTheme.Light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    /// <summary>
    /// Resolves the three palette dictionaries that App.axaml merged at startup.
    /// </summary>
    /// <param name="merged">Application merged dictionaries.</param>
    /// <returns>The dictionaries found by their unique marker key.</returns>
    /// <remarks>
    /// Avalonia materializes <c>ResourceInclude</c> elements into loaded
    /// <see cref="ResourceDictionary"/> instances, so the XAML source URI is no longer
    /// available here. Each palette carries a private marker key that is not present in
    /// the shared base palette, which identifies the outer dictionary even when its
    /// nested Palette include is merged underneath it.
    /// </remarks>
    internal static ThemePalettes ResolvePalettes(IEnumerable<IResourceProvider> merged)
    {
        ArgumentNullException.ThrowIfNull(merged);
        IResourceProvider? dark = null;
        IResourceProvider? light = null;
        IResourceProvider? highContrast = null;
        foreach (IResourceProvider provider in merged)
        {
            if (provider is ResourceDictionary dictionary)
            {
                if (dictionary.ContainsKey(DarkMarker))
                {
                    dark = dictionary;
                }
                else if (dictionary.ContainsKey(LightMarker))
                {
                    light = dictionary;
                }
                else if (dictionary.ContainsKey(HighContrastMarker))
                {
                    highContrast = dictionary;
                }

                continue;
            }

            // Older/alternative loaders may leave the include unexpanded. Keep the
            // source-URI path as a fallback so a theme build still resolves.
            if (provider is ResourceInclude { Source: { } source })
            {
                var uri = source.AbsoluteUri;
                if (string.Equals(uri, DarkPalette, StringComparison.OrdinalIgnoreCase))
                {
                    dark = provider;
                }
                else if (string.Equals(uri, LightPalette, StringComparison.OrdinalIgnoreCase))
                {
                    light = provider;
                }
                else if (string.Equals(uri, HighContrastPalette, StringComparison.OrdinalIgnoreCase))
                {
                    highContrast = provider;
                }
            }
        }

        return new ThemePalettes(dark, light, highContrast);
    }

    /// <summary>Applies a theme to the current application resources.</summary>
    /// <param name="theme">Theme to apply; unknown values fall back to dark.</param>
    internal static void Apply(UiTheme theme)
    {
        if (!Enum.IsDefined(theme))
        {
            theme = UiTheme.Dark;
        }

        Application? application = Application.Current;
        if (application is null)
        {
            return;
        }

        // The custom palette controls application-owned surfaces; the Fluent variant
        // controls template colors (combo boxes, scroll bars, tooltips). High contrast
        // uses the dark Fluent templates because the palette supplies the contrast.
        IList<IResourceProvider> merged = application.Resources.MergedDictionaries;
        ThemePalettes found = ResolvePalettes(merged);
        _dark ??= found.Dark;
        _light ??= found.Light;
        _highContrast ??= found.HighContrast;
        IResourceProvider? selected = theme switch
        {
            UiTheme.Light => _light,
            UiTheme.HighContrast => _highContrast,
            _ => _dark,
        };
        if (selected is null)
        {
            // The statically referenced dictionaries are expected to come from
            // App.axaml. Creating a ResourceInclude here fails in trimmed builds.
            return;
        }

        application.RequestedThemeVariant = ResolveThemeVariant(theme);
        RemoveIfPresent(merged, _dark);
        RemoveIfPresent(merged, _light);
        RemoveIfPresent(merged, _highContrast);
        merged.Insert(0, selected);
    }

    private static void RemoveIfPresent(IList<IResourceProvider> merged, IResourceProvider? provider)
    {
        if (provider is not null)
        {
            _ = merged.Remove(provider);
        }
    }

    /// <summary>The three palette dictionaries discovered in the application resources.</summary>
    internal readonly record struct ThemePalettes(
        IResourceProvider? Dark,
        IResourceProvider? Light,
        IResourceProvider? HighContrast);
}
