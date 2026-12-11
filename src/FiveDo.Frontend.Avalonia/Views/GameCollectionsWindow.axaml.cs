using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Collections and hidden-state result returned by <see cref="GameCollectionsWindow"/>.</summary>
/// <param name="Collections">Selected collection names.</param>
/// <param name="Hidden">Whether the game should be hidden from the main library.</param>
public sealed record GameCollectionsResult(IReadOnlyList<string> Collections, bool Hidden);

/// <summary>One collection checkbox in the organizer.</summary>
public sealed class CollectionChoice
{
    /// <summary>Creates a collection choice.</summary>
    /// <param name="name">Collection name.</param>
    /// <param name="isSelected">Initial membership state.</param>
    public CollectionChoice(string name, bool isSelected)
    {
        Name = name;
        IsSelected = isSelected;
    }

    /// <summary>Gets the collection name.</summary>
    public string Name { get; }

    /// <summary>Gets or sets a value indicating whether the game belongs to the collection.</summary>
    public bool IsSelected { get; set; }
}

/// <summary>Chooses custom collections and the hidden state for one library game.</summary>
public partial class GameCollectionsWindow : Window
{
    private readonly ObservableCollection<CollectionChoice> _choices = [];

    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public GameCollectionsWindow()
        : this(
            new LibraryState(),
            new GameLibraryEntry(
                string.Empty,
                "ISO",
                0,
                string.Empty,
                "No game",
                Known: false,
                Error: string.Empty))
    {
    }

    /// <summary>Creates the organizer.</summary>
    /// <param name="state">Library organization state.</param>
    /// <param name="entry">Game entry being organized.</param>
    public GameCollectionsWindow(LibraryState state, GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(entry);
        InitializeComponent();
        string[] current = entry.Collections.ToArray();
        string[] all = state.AllCollections()
            .Concat(current)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        foreach (var name in all)
        {
            _choices.Add(new CollectionChoice(
                name,
                current.Contains(name, StringComparer.OrdinalIgnoreCase)));
        }

        CollectionList.ItemsSource = _choices;
        HiddenCheck.IsChecked = entry.Hidden;
        UpdateStatus();
    }

    private void OnAddCollection(object? sender, RoutedEventArgs e)
    {
        var name = LibraryState.NormalizeCollectionName(NewCollectionBox.Text);
        if (name.Length == 0)
        {
            StatusText.Text = "Enter a collection name first.";
            return;
        }

        CollectionChoice? existing = _choices.FirstOrDefault(choice =>
            string.Equals(choice.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.IsSelected = true;
            CollectionList.ItemsSource = null;
            CollectionList.ItemsSource = _choices;
            StatusText.Text = $"{existing.Name} is selected.";
            NewCollectionBox.Text = string.Empty;
            return;
        }

        var choice = new CollectionChoice(name, isSelected: true);
        _choices.Add(choice);
        CollectionList.ItemsSource = null;
        CollectionList.ItemsSource = _choices;
        NewCollectionBox.Text = string.Empty;
        StatusText.Text = $"Created and selected {choice.Name}.";
    }

    private void OnApply(object? sender, RoutedEventArgs e)
    {
        string[] selected = _choices
            .Where(choice => choice.IsSelected)
            .Select(choice => choice.Name)
            .ToArray();
        Close(new GameCollectionsResult(selected, HiddenCheck.IsChecked == true));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    private void UpdateStatus()
    {
        StatusText.Text = _choices.Count == 0
            ? "No collections yet. Type a name and choose Add."
            : $"{_choices.Count} collection(s) available.";
    }
}
