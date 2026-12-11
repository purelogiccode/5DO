using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FiveDo.Host;
using FiveDo.Localization;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Chooses metadata facets for the library search, collection filter, and sort pipeline.
/// </summary>
public partial class LibraryFiltersWindow : Window
{
    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public LibraryFiltersWindow()
        : this(new LibraryFacetOptions([], [], [], [], [], []), LibraryFacets.Empty)
    {
    }

    /// <summary>Creates the filter dialog.</summary>
    /// <param name="options">Facet values present in the current library.</param>
    /// <param name="current">Currently active facets.</param>
    public LibraryFiltersWindow(LibraryFacetOptions options, LibraryFacets current)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(current);
        InitializeComponent();
        Fill(GenreBox, options.Genres, current.Genre);
        Fill(PublisherBox, options.Publishers, current.Publisher);
        Fill(YearBox, options.ReleaseYears, current.ReleaseYear);
        Fill(RegionBox, options.Regions, current.Region);
        FillPlayers(PlayersBox, options.Players, current.Players);
        Fill(CollectionBox, options.Collections, current.Collection);
        StatusText.Text = current.IsEmpty
            ? "No metadata filters are active."
            : $"{current.Count} metadata filter(s) active.";
    }

    private void OnApply(object? sender, RoutedEventArgs e)
    {
        Close(new LibraryFacets
        {
            Genre = SelectedValue(GenreBox),
            Publisher = SelectedValue(PublisherBox),
            ReleaseYear = SelectedValue(YearBox),
            Region = SelectedValue(RegionBox),
            Players = SelectedPlayers(PlayersBox),
            Collection = SelectedValue(CollectionBox),
        });
    }

    private void OnClear(object? sender, RoutedEventArgs e) => Close(LibraryFacets.Empty);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    private static void Fill(ComboBox combo, IReadOnlyList<string> values, string selected)
    {
        var items = new List<string> { Localizer.Translate("ui.any") };
        items.AddRange(values);
        combo.ItemsSource = items;
        var index = 0;
        for (var valueIndex = 0; valueIndex < values.Count; valueIndex++)
        {
            if (string.Equals(values[valueIndex], selected, StringComparison.OrdinalIgnoreCase))
            {
                index = valueIndex + 1;
                break;
            }
        }

        combo.SelectedIndex = index;
    }

    private static void FillPlayers(ComboBox combo, IReadOnlyList<int> values, int selected)
    {
        var items = new List<string> { Localizer.Translate("ui.any") };
        foreach (var value in values)
        {
            items.Add(value.ToString(CultureInfo.InvariantCulture));
        }

        combo.ItemsSource = items;
        var index = 0;
        for (var valueIndex = 0; valueIndex < values.Count; valueIndex++)
        {
            if (values[valueIndex] == selected)
            {
                index = valueIndex + 1;
                break;
            }
        }

        combo.SelectedIndex = index;
    }

    private static string SelectedValue(ComboBox combo)
    {
        return combo.SelectedIndex <= 0 ? string.Empty : combo.SelectedItem as string ?? string.Empty;
    }

    private static int SelectedPlayers(ComboBox combo)
    {
        return combo.SelectedIndex <= 0
            || !int.TryParse(
                combo.SelectedItem as string,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var players)
            ? 0
            : players;
    }
}
