using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FiveDo.Host;
using FiveDo.Host.M2;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Dialog that lists 3DO M2 save-state slots and persisted NVRAM files for one set,
/// with save/load/delete and NVRAM reset operations.
/// </summary>
internal sealed class M2ManagerWindow : Window
{
    private readonly AppSettings _settings;
    private readonly string? _activeSetName;
    private readonly Func<int, bool>? _saveCurrent;
    private readonly Func<int, bool>? _loadCurrent;
    private readonly Action? _resetLiveNvram;
    private readonly ComboBox _setCombo;
    private readonly ListBox _slotList;
    private readonly TextBlock _slotDirectoryText;
    private readonly TextBlock _nvramDirectoryText;
    private readonly TextBlock _nvramFilesText;
    private readonly TextBlock _statusText;
    private readonly TextBlock _errorText;
    private readonly Button _saveButton;
    private readonly Button _loadButton;
    private readonly Button _deleteButton;
    private readonly Button _resetNvramButton;
    private List<SlotEntry> _slots = [];
    private string _selectedSet = string.Empty;
    private int _pendingDeleteSlot = -1;
    private bool _pendingNvramReset;

    /// <summary>Creates the 3DO M2 manager dialog.</summary>
    /// <param name="settings">Application settings supplying save and NVRAM roots.</param>
    /// <param name="activeSetName">Set name of the running M2 session, or null when none is running.</param>
    /// <param name="saveCurrent">Callback that saves the running session to a slot.</param>
    /// <param name="loadCurrent">Callback that loads a slot into the running session.</param>
    /// <param name="resetLiveNvram">Callback that resets the running session's NVRAM to board defaults.</param>
    public M2ManagerWindow(
        AppSettings settings,
        string? activeSetName,
        Func<int, bool>? saveCurrent,
        Func<int, bool>? loadCurrent,
        Action? resetLiveNvram)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _activeSetName = activeSetName;
        _saveCurrent = saveCurrent;
        _loadCurrent = loadCurrent;
        _resetLiveNvram = resetLiveNvram;

        Title = "3DO M2 Manager";
        Width = 780;
        Height = 560;
        MinWidth = 680;
        MinHeight = 480;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var title = new TextBlock
        {
            Text = "3DO M2 save slots and NVRAM",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
        };
        var hint = new TextBlock
        {
            Text = "Manage the ten per-set M2 save slots and the persisted EEPROM, timekeeper, "
                + "and home battery files. Save/Load apply to the running session when its set is selected.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
        };

        _setCombo = new ComboBox
        {
            ItemsSource = M2BoardCatalog.Boards,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        int activeIndex = 0;
        if (!string.IsNullOrWhiteSpace(activeSetName))
        {
            for (int i = 0; i < M2BoardCatalog.Boards.Count; i++)
            {
                if (string.Equals(
                    M2BoardCatalog.Boards[i].SetName,
                    activeSetName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    activeIndex = i;
                    break;
                }
            }
        }

        _setCombo.SelectedIndex = activeIndex;
        _setCombo.SelectionChanged += (_, _) => OnSetChanged();

        _slotDirectoryText = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
        _slotList = new ListBox { Height = 230 };
        _slotList.SelectionChanged += (_, _) =>
        {
            _pendingDeleteSlot = -1;
            UpdateButtonStates();
        };

        _saveButton = new Button { Content = "Save Current Here" };
        _saveButton.Click += (_, _) => SaveSelectedSlot();
        _loadButton = new Button { Content = "Load Selected" };
        _loadButton.Click += (_, _) => LoadSelectedSlot();
        _deleteButton = new Button { Content = "Delete Selected" };
        _deleteButton.Click += (_, _) => DeleteSelectedSlot();
        _resetNvramButton = new Button { Content = "Reset NVRAM" };
        _resetNvramButton.Click += (_, _) => ResetNvram();
        var refreshButton = new Button { Content = "Refresh" };
        refreshButton.Click += (_, _) =>
        {
            _pendingDeleteSlot = -1;
            _pendingNvramReset = false;
            _resetNvramButton.Content = "Reset NVRAM";
            RefreshAll();
        };
        var slotButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { _saveButton, _loadButton, _deleteButton, refreshButton },
        };

        _nvramDirectoryText = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
        _nvramFilesText = new TextBlock { TextWrapping = TextWrapping.Wrap };

        _statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
        _errorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.IndianRed,
            MinHeight = 20,
        };

        var closeButton = new Button
        {
            Content = "Close",
            IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        closeButton.Click += (_, _) => Close();

        var panel = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 10,
            Children =
            {
                title,
                hint,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "Set:",
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                        _setCombo,
                    },
                },
                MakeSectionLabel("Save slots"),
                _slotDirectoryText,
                _slotList,
                slotButtons,
                MakeSectionLabel("NVRAM"),
                _nvramDirectoryText,
                _nvramFilesText,
                _resetNvramButton,
                _statusText,
                _errorText,
                closeButton,
            },
        };
        Content = panel;

        RefreshAll();
    }

    private static TextBlock MakeSectionLabel(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 6, 0, 0),
        };
    }

    private bool ActiveSetMatches()
    {
        return !string.IsNullOrWhiteSpace(_activeSetName)
            && string.Equals(_activeSetName, _selectedSet, StringComparison.OrdinalIgnoreCase);
    }

    private void OnSetChanged()
    {
        _pendingDeleteSlot = -1;
        _pendingNvramReset = false;
        _resetNvramButton.Content = "Reset NVRAM";
        _statusText.Text = string.Empty;
        _errorText.Text = string.Empty;
        RefreshAll();
    }

    private void RefreshAll()
    {
        if (_setCombo.SelectedItem is M2BoardDescriptor board)
        {
            _selectedSet = board.SetName;
        }
        else if (M2BoardCatalog.Boards.Count > 0)
        {
            _selectedSet = M2BoardCatalog.Boards[0].SetName;
        }
        else
        {
            _selectedSet = string.Empty;
        }

        RefreshSlots();
        RefreshNvram();
    }

    private void RefreshSlots()
    {
        int previous = _slotList.SelectedIndex;
        string saveRoot = _settings.ResolveSaveDirectory();
        string directory = M2StoragePaths.ResolveStateDirectory(saveRoot, _selectedSet);
        _slotDirectoryText.Text = $"{directory} (set {_selectedSet})";
        var entries = new List<SlotEntry>(10);
        var lines = new List<string>(10);
        for (int slot = 0; slot < 10; slot++)
        {
            string path = M2StoragePaths.ResolveStateFile(saveRoot, _selectedSet, slot);
            bool exists = File.Exists(path);
            string summary;
            if (!exists)
            {
                summary = "empty";
            }
            else
            {
                try
                {
                    M2StateInfo info = M2StateFile.ReadInfo(path);
                    long fileBytes = new FileInfo(path).Length;
                    DateTime saved = File.GetLastWriteTime(path);
                    summary = string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fileBytes:N0} bytes, payload {info.PayloadBytes:N0}, saved {saved:yyyy-MM-dd HH:mm}");
                    if (!string.Equals(info.SetName, _selectedSet, StringComparison.OrdinalIgnoreCase))
                    {
                        summary += $" (set: {info.SetName})";
                    }
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException
                    or InvalidDataException)
                {
                    summary = $"unreadable ({exception.Message})";
                }
            }

            entries.Add(new SlotEntry(slot, path, exists));
            lines.Add($"Slot {slot + 1:00}: {summary}");
        }

        _slots = entries;
        _slotList.ItemsSource = lines;
        if (previous >= 0 && previous < lines.Count)
        {
            _slotList.SelectedIndex = previous;
        }
        else if (lines.Count > 0)
        {
            _slotList.SelectedIndex = 0;
        }

        UpdateButtonStates();
    }

    private void RefreshNvram()
    {
        string nvramDirectory = M2StoragePaths.ResolveNvramDirectory(_settings.ResolveNvramDirectory(), _selectedSet);
        _nvramDirectoryText.Text = nvramDirectory;
        var lines = new List<string>(3);
        string[] names =
        [
            M2NvramStore.EepromFileName,
            M2NvramStore.TimekeeperFileName,
            M2NvramStore.BatteryFileName,
        ];
        foreach (string name in names)
        {
            string path = Path.Combine(nvramDirectory, name);
            if (File.Exists(path))
            {
                long length = new FileInfo(path).Length;
                lines.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{name}: present ({length:N0} bytes, modified {File.GetLastWriteTime(path):yyyy-MM-dd HH:mm})"));
            }
            else
            {
                lines.Add($"{name}: absent");
            }
        }

        _nvramFilesText.Text = string.Join(Environment.NewLine, lines);
    }

    private void UpdateButtonStates()
    {
        bool activeMatches = ActiveSetMatches();
        int index = _slotList.SelectedIndex;
        bool hasSelection = index >= 0 && index < _slots.Count;
        bool slotExists = hasSelection && _slots[index].Exists;
        _saveButton.IsEnabled = activeMatches && _saveCurrent is not null;
        _loadButton.IsEnabled = activeMatches && _loadCurrent is not null && slotExists;
        _deleteButton.IsEnabled = slotExists;
        _resetNvramButton.IsEnabled = !string.IsNullOrWhiteSpace(_selectedSet);
    }

    private void SaveSelectedSlot()
    {
        if (_saveCurrent is null || !ActiveSetMatches())
        {
            _errorText.Text = "Start a 3DO M2 session for this set before saving a slot.";
            return;
        }

        int index = _slotList.SelectedIndex;
        if (index < 0 || index >= _slots.Count)
        {
            _errorText.Text = "Select a save slot first.";
            return;
        }

        bool saved = _saveCurrent(_slots[index].Slot);
        _statusText.Text = saved
            ? $"Saved the running session to slot {_slots[index].Slot + 1:00}."
            : $"Could not save slot {_slots[index].Slot + 1:00}; see the status bar for details.";
        _errorText.Text = string.Empty;
        _pendingDeleteSlot = -1;
        RefreshSlots();
    }

    private void LoadSelectedSlot()
    {
        if (_loadCurrent is null || !ActiveSetMatches())
        {
            _errorText.Text = "Start a 3DO M2 session for this set before loading a slot.";
            return;
        }

        int index = _slotList.SelectedIndex;
        if (index < 0 || index >= _slots.Count || !_slots[index].Exists)
        {
            _errorText.Text = "Select an existing save slot first.";
            return;
        }

        bool loaded = _loadCurrent(_slots[index].Slot);
        _statusText.Text = loaded
            ? $"Loaded slot {_slots[index].Slot + 1:00} into the running session."
            : $"Could not load slot {_slots[index].Slot + 1:00}; see the status bar for details.";
        _errorText.Text = string.Empty;
        _pendingDeleteSlot = -1;
        RefreshSlots();
    }

    private void DeleteSelectedSlot()
    {
        int index = _slotList.SelectedIndex;
        if (index < 0 || index >= _slots.Count || !_slots[index].Exists)
        {
            _errorText.Text = "Select an existing save slot first.";
            return;
        }

        SlotEntry entry = _slots[index];
        if (_pendingDeleteSlot != entry.Slot)
        {
            _pendingDeleteSlot = entry.Slot;
            _statusText.Text = $"Click Delete Selected again to remove slot {entry.Slot + 1:00}.";
            return;
        }

        try
        {
            _pendingDeleteSlot = -1;
            if (File.Exists(entry.Path))
            {
                File.Delete(entry.Path);
            }

            _statusText.Text = $"Deleted M2 save slot {entry.Slot + 1:00}.";
            _errorText.Text = string.Empty;
            RefreshSlots();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private void ResetNvram()
    {
        if (string.IsNullOrWhiteSpace(_selectedSet))
        {
            return;
        }

        if (!_pendingNvramReset)
        {
            _pendingNvramReset = true;
            _resetNvramButton.Content = "Confirm Reset NVRAM";
            _statusText.Text = $"Click again to reset NVRAM files for set {_selectedSet} to defaults.";
            return;
        }

        _pendingNvramReset = false;
        _resetNvramButton.Content = "Reset NVRAM";
        try
        {
            string nvramDirectory = M2StoragePaths.ResolveNvramDirectory(
                _settings.ResolveNvramDirectory(),
                _selectedSet);
            M2NvramStore.Reset(nvramDirectory);
            if (ActiveSetMatches())
            {
                _resetLiveNvram?.Invoke();
            }

            _statusText.Text = ActiveSetMatches()
                ? $"Reset M2 NVRAM for set {_selectedSet} to board defaults."
                : $"Deleted persisted M2 NVRAM files for set {_selectedSet}.";
            _errorText.Text = string.Empty;
            RefreshNvram();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private sealed record SlotEntry(int Slot, string Path, bool Exists);
}
