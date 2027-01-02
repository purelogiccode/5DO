using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Lists numbered save slots and lets the user save, load, or delete the selected slot.
/// </summary>
public partial class SaveSlotsWindow : Window, IDisposable
{
    private readonly IAppLogger _logger = SerilogAppLogger.Create(LogCategory.Host);
    private readonly SaveStateSlotManager _manager;
    private readonly Func<int, SaveStateSlotInfo?> _saveCurrent;
    private readonly Func<int, string?> _load;
    private readonly Action<int> _delete;
    private readonly Func<IReadOnlyList<SaveStateSlotInfo>>? _listSlots;
    private readonly Func<SaveStateSlotInfo, string?, string?, SaveStateSlotInfo>? _updateSlotDetails;
    private readonly Action<SaveStateSlotInfo>? _deleteSlot;
    private readonly bool _allowLoad;
    private readonly string? _currentGameId;
    private Bitmap? _thumbnail;
    private bool _initialized;

    /// <summary>Creates the dialog with the default slot directory.</summary>
    public SaveSlotsWindow()
        : this(
            new SaveStateSlotManager(Path.Combine(AppSettingsStore.DefaultDirectory, "states")),
            _ => null,
            _ => null,
            _ => { })
    {
    }

    /// <summary>Creates the dialog.</summary>
    /// <param name="manager">Slot manager.</param>
    /// <param name="saveCurrent">Saves the running machine to a slot and returns its info, or null when unavailable.</param>
    /// <param name="load">Loads a slot into the running machine and returns an error, or null on success.</param>
    /// <param name="delete">Deletes a slot.</param>
    /// <param name="allowLoad">
    /// Whether load operations are permitted. Hardcore mode still allows creating and
    /// deleting states but blocks loading them.
    /// </param>
    /// <param name="currentGameId">Current game ID for the per-game filter, or null.</param>
    /// <param name="listSlots">Optional provider for all-games slot listing when no disc is open.</param>
    /// <param name="updateSlotDetails">Optional metadata updater used with <paramref name="listSlots"/>.</param>
    /// <param name="deleteSlot">Optional deletion callback used with <paramref name="listSlots"/>.</param>
    public SaveSlotsWindow(
        SaveStateSlotManager manager,
        Func<int, SaveStateSlotInfo?> saveCurrent,
        Func<int, string?> load,
        Action<int> delete,
        bool allowLoad = true,
        string? currentGameId = null,
        Func<IReadOnlyList<SaveStateSlotInfo>>? listSlots = null,
        Func<SaveStateSlotInfo, string?, string?, SaveStateSlotInfo>? updateSlotDetails = null,
        Action<SaveStateSlotInfo>? deleteSlot = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(saveCurrent);
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(delete);
        InitializeComponent();
        _manager = manager;
        _saveCurrent = saveCurrent;
        _load = load;
        _delete = delete;
        _listSlots = listSlots;
        _updateSlotDetails = updateSlotDetails;
        _deleteSlot = deleteSlot;
        _allowLoad = allowLoad;
        _currentGameId = currentGameId;
        if (manager.IsPerGame)
        {
            // A per-game manager only exposes this game's slots; keep the selector disabled
            // instead of offering an "All games" view that would show the same list.
            FilterCombo.SelectedIndex = 1;
        }
        else if (listSlots is not null)
        {
            FilterCombo.SelectedIndex = 0;
        }

        FilterCombo.IsEnabled = listSlots is null && !manager.IsPerGame && !string.IsNullOrWhiteSpace(currentGameId);
        LoadButton.IsEnabled = allowLoad;
        ToolTip.SetTip(
            LoadButton,
            allowLoad
                ? "Load the selected save slot into the running game."
                : "Loading save states is disabled in RetroAchievements hardcore mode.");
        ToolTip.SetTip(
            SlotList,
            allowLoad
                ? "Select a save slot. Double-click to load it."
                : "Select a save slot. Loading is disabled in hardcore mode; saving and deleting remain available.");
        _initialized = true;
        Refresh();
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
    {
        Refresh();
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateThumbnail();
    }

    private void UpdateThumbnail()
    {
        if (!_initialized)
        {
            return;
        }

        _thumbnail?.Dispose();
        _thumbnail = null;
        ThumbnailImage.Source = null;
        UpdateDetails();

        if (SlotList.SelectedItem is not SaveStateSlotInfo { HasThumbnail: true } info)
        {
            NoThumbnailText.IsVisible = true;
            return;
        }

        try
        {
            _thumbnail = new Bitmap(info.ThumbnailPath);
            ThumbnailImage.Source = _thumbnail;
            NoThumbnailText.IsVisible = false;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _logger.Debug(exception, "Save-slot thumbnail could not be loaded for {Path}.", info.ThumbnailPath);
            NoThumbnailText.IsVisible = true;
        }
    }

    private void UpdateDetails()
    {
        if (SlotList.SelectedItem is SaveStateSlotInfo info)
        {
            NameBox.Text = info.Name;
            NotesBox.Text = info.Notes;
            bool enabled = info.Exists;
            NameBox.IsEnabled = enabled;
            NotesBox.IsEnabled = enabled;
            SaveDetailsButton.IsEnabled = enabled;
            return;
        }

        NameBox.Text = string.Empty;
        NotesBox.Text = string.Empty;
        NameBox.IsEnabled = false;
        NotesBox.IsEnabled = false;
        SaveDetailsButton.IsEnabled = false;
    }

    private void OnSaveDetails(object? sender, RoutedEventArgs e)
    {
        if (SlotList.SelectedItem is not SaveStateSlotInfo info)
        {
            StatusText.Text = "Select a save slot first.";
            return;
        }

        if (!info.Exists)
        {
            StatusText.Text = $"Slot {info.DisplaySlot} is empty.";
            return;
        }

        try
        {
            SaveStateSlotInfo updated = _updateSlotDetails is not null
                ? _updateSlotDetails(info, NameBox.Text, NotesBox.Text)
                : _manager.UpdateMetadata(info.Slot, NameBox.Text, NotesBox.Text);
            StatusText.Text = $"Saved details for slot {updated.DisplaySlot}.";
            Refresh();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or JsonException
            or NotSupportedException)
        {
            StatusText.Text = $"Could not save the slot details: {exception.Message}";
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        Dispose();
        base.OnClosed(e);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _thumbnail?.Dispose();
        _thumbnail = null;
        GC.SuppressFinalize(this);
    }

    private void OnSaveCurrent(object? sender, RoutedEventArgs e)
    {
        var slot = SelectedSlot();
        SaveStateSlotInfo? info;
        try
        {
            info = _saveCurrent(slot);
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            StatusText.Text = $"State could not be saved: {exception.Message}";
            return;
        }

        if (info is null)
        {
            StatusText.Text = "Load a BIOS and disc before saving.";
            return;
        }

        _manager.Select(slot);
        StatusText.Text = $"Saved slot {info.DisplaySlot}.";
        Refresh();
    }

    private void OnLoad(object? sender, RoutedEventArgs e)
    {
        LoadSelected();
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        LoadSelected();
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        var slot = SelectedSlot();
        if (SlotList.SelectedItem is not SaveStateSlotInfo info || !info.Exists)
        {
            StatusText.Text = $"Slot {slot + 1} is empty.";
            return;
        }

        if (_deleteSlot is not null)
        {
            _deleteSlot(info);
        }
        else
        {
            _delete(slot);
        }

        _manager.Select(slot);
        StatusText.Text = $"Deleted slot {slot + 1}.";
        Refresh();
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void LoadSelected()
    {
        if (!_allowLoad)
        {
            StatusText.Text = "Loading save states is disabled in RetroAchievements hardcore mode.";
            return;
        }

        var slot = SelectedSlot();
        if (SlotList.SelectedItem is not SaveStateSlotInfo info || !info.Exists)
        {
            StatusText.Text = $"Slot {slot + 1} is empty.";
            return;
        }

        string? error = _load(slot);
        if (error is not null)
        {
            StatusText.Text = $"State could not be loaded: {error}";
            return;
        }

        _manager.Select(slot);
        StatusText.Text = $"Loaded slot {slot + 1}.";
        Refresh();
    }

    private int SelectedSlot()
    {
        return SlotList.SelectedItem is SaveStateSlotInfo info
            ? info.Slot
            : _manager.CurrentSlot;
    }

    private void OnFilterChanged(object? sender, SelectionChangedEventArgs e)
    {
        Refresh();
    }

    private void OnSortChanged(object? sender, SelectionChangedEventArgs e)
    {
        Refresh();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        Refresh();
    }

    private SaveSlotFilter CurrentFilter()
    {
        if (_manager.IsPerGame || _listSlots is not null)
        {
            return SaveSlotFilter.All;
        }

        return FilterCombo.SelectedItem is ComboBoxItem { Tag: "Current" }
            ? SaveSlotFilter.CurrentGame
            : SaveSlotFilter.All;
    }

    private SaveSlotSort CurrentSort()
    {
        return SortCombo.SelectedItem is ComboBoxItem { Tag: string tag }
            ? tag switch
            {
                "Name" => SaveSlotSort.Name,
                "Newest" => SaveSlotSort.Newest,
                "Frames" => SaveSlotSort.Frames,
                _ => SaveSlotSort.Slot,
            }
            : SaveSlotSort.Slot;
    }

    private void Refresh()
    {
        if (!_initialized)
        {
            return;
        }

        int selectedSlot = SlotList.SelectedItem is SaveStateSlotInfo selected
            ? selected.Slot
            : _manager.CurrentSlot;
        IReadOnlyList<SaveStateSlotInfo> source = _listSlots is not null
            ? _listSlots()
            : _manager.List();
        IReadOnlyList<SaveStateSlotInfo> slots = SaveSlotQuery.Apply(
            source,
            _currentGameId,
            SearchBox.Text,
            CurrentFilter(),
            CurrentSort());
        SlotList.ItemsSource = slots;
        if (slots.Count == 0)
        {
            SlotList.SelectedItem = null;
            StatusText.Text = "No save states match the filter.";
            UpdateThumbnail();
            return;
        }

        SlotList.SelectedItem = slots.FirstOrDefault(slot => slot.Slot == selectedSlot)
            ?? slots.FirstOrDefault(slot => slot.Slot == _manager.CurrentSlot)
            ?? slots[0];
        if (slots.All(slot => !slot.Exists))
        {
            StatusText.Text = "No save states in this directory.";
        }

        UpdateThumbnail();
    }
}
