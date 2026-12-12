using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Styling;
using FiveDo.Frontend.Avalonia;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the UX-44 runtime theme switch resources.</summary>
public sealed class ThemeManagerTests
{
    private static readonly string[] RequiredBrushes =
    [
        "AppBackgroundBrush",
        "MenuBarBrush",
        "ToolbarBrush",
        "SurfaceBrush",
        "SurfaceAltBrush",
        "StatusBarBrush",
        "FieldBrush",
        "CardBrush",
        "HoverBrush",
        "PressedBrush",
        "BorderBrush",
        "BorderStrongBrush",
        "TextBrush",
        "TextMutedBrush",
        "TextDimBrush",
        "AccentBrush",
        "AccentHoverBrush",
        "AccentPressedBrush",
        "AccentTextBrush",
        "SelectionBrush",
        "SelectionBorderBrush",
        "SuccessBrush",
        "WarningBrush",
        "ErrorBrush",
    ];

    [Fact]
    public void GetPaletteUri_MapsEveryThemeAndFallsBackToDark()
    {
        Assert.EndsWith("Palette.axaml", ThemeManager.GetPaletteUri(UiTheme.Dark), StringComparison.Ordinal);
        Assert.EndsWith("ThemeLight.axaml", ThemeManager.GetPaletteUri(UiTheme.Light), StringComparison.Ordinal);
        Assert.EndsWith(
            "ThemeHighContrast.axaml",
            ThemeManager.GetPaletteUri(UiTheme.HighContrast),
            StringComparison.Ordinal);
        Assert.Equal(
            ThemeManager.GetPaletteUri(UiTheme.Dark),
            ThemeManager.GetPaletteUri((UiTheme)99));
    }

    [Theory]
    [InlineData("ThemeLight.axaml")]
    [InlineData("ThemeHighContrast.axaml")]
    public void ThemePalette_OverridesEveryRequiredBrush(string fileName)
    {
        DirectoryInfo? root = FindRepositoryRoot();
        Assert.NotNull(root);
        XDocument document = XDocument.Load(
            Path.Combine(root.FullName, "src", "FiveDo.Frontend.Avalonia", "Styles", fileName));
        var keys = document
            .Descendants()
            .Where(element => string.Equals(
                element.Name.LocalName,
                "SolidColorBrush",
                StringComparison.Ordinal))
            .Select(element => element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value)
            .Where(key => key is not null)
            .ToHashSet(StringComparer.Ordinal);
        var missing = RequiredBrushes.Where(brush => !keys.Contains(brush)).ToArray();

        Assert.True(
            missing.Length == 0,
            $"{fileName} is missing brush overrides: {string.Join(", ", missing)}");
    }

    [Theory]
    [InlineData("Palette.axaml", ThemeManager.DarkMarker)]
    [InlineData("ThemeLight.axaml", ThemeManager.LightMarker)]
    [InlineData("ThemeHighContrast.axaml", ThemeManager.HighContrastMarker)]
    public void ThemePalette_HasItsMarkerKey(string fileName, string marker)
    {
        DirectoryInfo? root = FindRepositoryRoot();
        Assert.NotNull(root);
        XDocument document = XDocument.Load(
            Path.Combine(root.FullName, "src", "FiveDo.Frontend.Avalonia", "Styles", fileName));
        var keys = document
            .Descendants()
            .Select(element => element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value)
            .Where(key => key is not null)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains(marker, keys);
    }

    [Fact]
    public void ResolveThemeVariant_UsesLightTemplatesOnlyForTheLightPalette()
    {
        Assert.Equal(ThemeVariant.Light, ThemeManager.ResolveThemeVariant(UiTheme.Light));
        Assert.Equal(ThemeVariant.Dark, ThemeManager.ResolveThemeVariant(UiTheme.Dark));
        Assert.Equal(ThemeVariant.Dark, ThemeManager.ResolveThemeVariant(UiTheme.HighContrast));
        Assert.Equal(ThemeVariant.Dark, ThemeManager.ResolveThemeVariant((UiTheme)99));
    }

    [Fact]
    public void ResolvePalettes_IdentifiesLoadedDictionariesByMarker()
    {
        var dark = new ResourceDictionary { [ThemeManager.DarkMarker] = "Dark" };
        var light = new ResourceDictionary { [ThemeManager.LightMarker] = "Light" };
        var highContrast = new ResourceDictionary
        {
            [ThemeManager.HighContrastMarker] = "HighContrast",
        };
        var merged = new List<IResourceProvider>
        {
            dark,
            new ResourceDictionary(),
            light,
            highContrast,
        };

        ThemeManager.ThemePalettes found = ThemeManager.ResolvePalettes(merged);

        Assert.Same(dark, found.Dark);
        Assert.Same(light, found.Light);
        Assert.Same(highContrast, found.HighContrast);
    }

    private static DirectoryInfo? FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "5DO.sln")))
        {
            directory = directory.Parent;
        }

        return directory;
    }
}
