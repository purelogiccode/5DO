using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia;

/// <summary>Swaps the desktop palette resource dictionary at runtime.</summary>
internal static class ThemeManager
{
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

        IList<IResourceProvider> merged = application.Resources.MergedDictionaries;
        FindStatics(merged);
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

        RemoveIfPresent(merged, _dark);
        RemoveIfPresent(merged, _light);
        RemoveIfPresent(merged, _highContrast);
        merged.Insert(0, selected);
    }

    private static void FindStatics(IList<IResourceProvider> merged)
    {
        foreach (IResourceProvider provider in merged)
        {
            if (provider is not ResourceInclude include
                || include.Source is not { } source)
            {
                continue;
            }

            var uri = source.AbsoluteUri;
            if (string.Equals(uri, DarkPalette, StringComparison.OrdinalIgnoreCase))
            {
                _dark = include;
            }
            else if (string.Equals(uri, LightPalette, StringComparison.OrdinalIgnoreCase))
            {
                _light = include;
            }
            else if (string.Equals(uri, HighContrastPalette, StringComparison.OrdinalIgnoreCase))
            {
                _highContrast = include;
            }
        }
    }

    private static void RemoveIfPresent(IList<IResourceProvider> merged, IResourceProvider? provider)
    {
        if (provider is not null)
        {
            _ = merged.Remove(provider);
        }
    }
}
