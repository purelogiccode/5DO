using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Captures keyboard bindings for the eight player profiles and returns the edited profile.
/// </summary>
public partial class InputBindingsWindow : Window
{
    private static readonly string[] GamepadHotkeyChoices =
        new[] { "(none)" }.Concat(GamepadMapper.BindingNames).ToArray();

    private static readonly ControllerButton[] GamepadChoices =
    [
        ControllerButton.None,
        ControllerButton.A,
        ControllerButton.B,
        ControllerButton.C,
        ControllerButton.P,
        ControllerButton.X,
        ControllerButton.L,
        ControllerButton.R,
        ControllerButton.Up,
        ControllerButton.Down,
        ControllerButton.Left,
        ControllerButton.Right,
    ];

    private InputProfile _profile;
    private readonly Func<GamepadState>? _gamepadState;
    private readonly string? _gameId;
    private bool _useForGame;
    private bool _settingAll;
    private KeyboardBindingEditor _editor;
    private HotkeyBindingEditor _hotkeyEditor;
    private DispatcherTimer? _gamepadTimer;
    private int _playerIndex;
    private List<TurboBinding> _turboView = [];
    private List<MacroBinding> _macroView = [];
    private bool _refreshingAssists;
    private ControllerButton? _pendingButton;
    private HotkeyAction? _pendingHotkey;
    private ControllerButton _selectedButton;
    private ControllerButton _keyboardPressed;
    private ControllerButton _gamepadPressed;
    private readonly bool _initializing;
    private bool _refreshingGamepad;
    private bool _refreshingHotkeys;
    private bool _refreshingProfiles;
    private bool _applyingProfile;
    private string? _pendingDeleteName;

    /// <summary>Gets a value indicating whether the result should be saved for the current game.</summary>
    public bool UseForGame => _useForGame;

    /// <summary>Creates the dialog with the default input profile.</summary>
    public InputBindingsWindow()
        : this(InputProfile.CreateDefault())
    {
    }

    /// <summary>Creates the dialog for an input profile. The profile is copied.</summary>
    /// <param name="profile">Profile to edit.</param>
    public InputBindingsWindow(InputProfile profile)
        : this(profile, gamepadState: null)
    {
    }

    /// <summary>
    /// Creates the dialog for an input profile with a live gamepad sample provider for the
    /// controller preview. The provider is sampled on the UI thread; it must not poll a
    /// backend that the emulation thread is also polling.
    /// </summary>
    /// <param name="profile">Profile to edit. The profile is copied.</param>
    /// <param name="gamepadState">
    /// Optional callback returning the latest raw sample from the first connected
    /// controller, or <see langword="null"/> to disable live gamepad highlighting.
    /// </param>
    /// <param name="gameId">Current 4DO game ID, or <see langword="null"/> when no game is loaded.</param>
    /// <param name="gameName">Current game name shown by the per-game scope option.</param>
    /// <param name="useForGame">Whether the per-game scope starts selected.</param>
    public InputBindingsWindow(
        InputProfile profile,
        Func<GamepadState>? gamepadState = null,
        string? gameId = null,
        string? gameName = null,
        bool useForGame = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _initializing = true;
        InitializeComponent();
        _profile = profile.Clone();
        _gamepadState = gamepadState;
        _gameId = gameId;
        UseForGameCheck.IsEnabled = !string.IsNullOrWhiteSpace(gameId);
        UseForGameCheck.IsChecked = useForGame && UseForGameCheck.IsEnabled;
        UseForGameCheck.Content = string.IsNullOrWhiteSpace(gameName)
            ? "Use for this game"
            : $"Use for {gameName}";
        _editor = new KeyboardBindingEditor(_profile.Players[0]);
        _hotkeyEditor = new HotkeyBindingEditor(_profile);
        DeadZoneSlider.Value = Math.Clamp(_profile.GamepadDeadZone, 0f, 1f);
        TriggerThresholdSlider.Value = Math.Clamp(_profile.GamepadTriggerThreshold, 0f, 1f);
        StickCurveSlider.Value = Math.Clamp(
            _profile.GamepadStickCurve,
            GamepadMapper.MinStickCurve,
            GamepadMapper.MaxStickCurve);
        RumbleCheck.IsChecked = _profile.GamepadRumbleEnabled;
        UpdateThresholdText();
        PlayerCombo.ItemsSource = Enumerable.Range(1, _profile.Players.Length).ToArray();
        PlayerCombo.SelectedIndex = 0;
        ControllerButton[] assistButtons = GamepadChoices
            .Where(button => button != ControllerButton.None)
            .ToArray();
        TurboButtonCombo.ItemsSource = assistButtons;
        TurboButtonCombo.SelectedIndex = 0;
        TurboModeCombo.SelectedIndex = 0;
        TurboRateBox.Text = TurboBinding.DefaultRateHz.ToString(CultureInfo.InvariantCulture);
        MacroTriggerCombo.ItemsSource = assistButtons;
        MacroTriggerCombo.SelectedIndex = 0;
        PopulateNamedProfiles(null);
        _initializing = false;
        RefreshRows();

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) =>
        {
            _keyboardPressed = ControllerButton.None;
            UpdatePreview();
        };

        if (gamepadState is not null)
        {
            _gamepadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _gamepadTimer.Tick += (_, _) => PollGamepadPreview();
            _gamepadTimer.Start();
        }

        Closed += (_, _) =>
        {
            _gamepadTimer?.Stop();
            _gamepadTimer = null;
        };
    }

    private void PopulateNamedProfiles(string? selected)
    {
        string[] names = NamedInputProfileStore.List().ToArray();
        _refreshingProfiles = true;
        try
        {
            ProfileCombo.ItemsSource = names;
            ProfileCombo.SelectedItem = selected is null
                ? null
                : names.FirstOrDefault(
                    name => string.Equals(name, selected, StringComparison.OrdinalIgnoreCase));
            if (ProfileCombo.SelectedItem is null)
            {
                ProfileCombo.SelectedIndex = -1;
            }
        }
        finally
        {
            _refreshingProfiles = false;
        }
    }

    private void OnProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _refreshingProfiles || ProfileCombo.SelectedItem is not string name)
        {
            return;
        }

        _pendingDeleteName = null;
        try
        {
            InputProfile loaded = NamedInputProfileStore.Load(name);
            LoadProfileIntoEditor(loaded);
            ProfileNameBox.Text = name;
            StatusText.Text = $"Loaded input profile {name}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Input profile {Name} could not be loaded.", name);
            StatusText.Text = $"Could not load input profile {name}: {exception.Message}";
            PopulateNamedProfiles(null);
        }
    }

    private void LoadProfileIntoEditor(InputProfile profile)
    {
        _applyingProfile = true;
        try
        {
            _profile = profile.Clone();
            _playerIndex = 0;
            PlayerCombo.SelectedIndex = 0;
            _editor = new KeyboardBindingEditor(_profile.Players[0]);
            _hotkeyEditor = new HotkeyBindingEditor(_profile);
            DeadZoneSlider.Value = Math.Clamp(_profile.GamepadDeadZone, 0f, 1f);
            TriggerThresholdSlider.Value = Math.Clamp(_profile.GamepadTriggerThreshold, 0f, 1f);
            StickCurveSlider.Value = Math.Clamp(
                _profile.GamepadStickCurve,
                GamepadMapper.MinStickCurve,
                GamepadMapper.MaxStickCurve);
            RumbleCheck.IsChecked = _profile.GamepadRumbleEnabled;
            _pendingButton = null;
            _pendingHotkey = null;
            _settingAll = false;
            _selectedButton = ControllerButton.None;
            _keyboardPressed = ControllerButton.None;
            _gamepadPressed = ControllerButton.None;
        }
        finally
        {
            _applyingProfile = false;
        }

        UpdateThresholdText();
        RefreshRows();
    }

    private void ApplyEditorsToProfile()
    {
        _editor.ApplyTo(_profile.Players[_playerIndex]);
        _hotkeyEditor.ApplyTo(_profile);
        _profile.GamepadDeadZone = CurrentDeadZone();
        _profile.GamepadTriggerThreshold = CurrentTriggerThreshold();
        _profile.GamepadStickCurve = CurrentStickCurve();
        _profile.GamepadRumbleEnabled = RumbleCheck.IsChecked == true;
    }

    private void OnSaveProfile(object? sender, RoutedEventArgs e)
    {
        var name = ProfileNameBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusText.Text = "Type a profile name before choosing Save As.";
            return;
        }

        try
        {
            ApplyEditorsToProfile();
            var saved = NamedInputProfileStore.Save(name, _profile);
            _pendingDeleteName = null;
            PopulateNamedProfiles(saved);
            ProfileNameBox.Text = saved;
            StatusText.Text = $"Saved input profile {saved}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Input profile {Name} could not be saved.", name);
            StatusText.Text = $"Could not save input profile: {exception.Message}";
        }
    }

    private void OnDeleteProfile(object? sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not string name)
        {
            StatusText.Text = "Select a named profile before choosing Delete.";
            return;
        }

        if (!string.Equals(_pendingDeleteName, name, StringComparison.OrdinalIgnoreCase))
        {
            _pendingDeleteName = name;
            StatusText.Text = $"Click Delete again to remove input profile {name}.";
            return;
        }

        _pendingDeleteName = null;
        try
        {
            bool deleted = NamedInputProfileStore.Delete(name);
            PopulateNamedProfiles(null);
            ProfileNameBox.Text = string.Empty;
            StatusText.Text = deleted
                ? $"Deleted input profile {name}."
                : $"Input profile {name} was already absent.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Serilog.Log.Debug(exception, "Input profile {Name} could not be deleted.", name);
            StatusText.Text = $"Could not delete input profile {name}: {exception.Message}";
        }
    }

    private async void OnImportProfileAsync(object? sender, RoutedEventArgs e)
    {
        try
        {
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Import input profile",
                    AllowMultiple = false,
                    FileTypeFilter =
                    [
                        new FilePickerFileType("Input profile") { Patterns = ["*.json"] },
                    ],
                }).ConfigureAwait(true);
            var path = (files.Count > 0 ? files[0] : null)?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            var name = NamedInputProfileStore.Import(path);
            _pendingDeleteName = null;
            PopulateNamedProfiles(name);
            ProfileNameBox.Text = name;
            StatusText.Text = $"Imported input profile {name}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Input profile import failed.");
            StatusText.Text = $"Could not import the input profile: {exception.Message}";
        }
    }

    private async void OnExportProfileAsync(object? sender, RoutedEventArgs e)
    {
        try
        {
            ApplyEditorsToProfile();
            var selected = ProfileCombo.SelectedItem as string;
            IStorageFile? file = await StorageProvider.SaveFilePickerAsync(
                new FilePickerSaveOptions
                {
                    Title = "Export input profile",
                    SuggestedFileName = string.IsNullOrWhiteSpace(selected)
                        ? "input-profile.json"
                        : selected + NamedInputProfileStore.Extension,
                    DefaultExtension = "json",
                    FileTypeChoices =
                    [
                        new FilePickerFileType("Input profile") { Patterns = ["*.json"] },
                    ],
                }).ConfigureAwait(true);
            var path = file?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            InputProfileStore.Save(path, _profile);
            _pendingDeleteName = null;
            StatusText.Text = $"Exported input profile to {path}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Input profile export failed.");
            StatusText.Text = $"Could not export the input profile: {exception.Message}";
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_pendingHotkey is { } hotkey)
        {
            if (e.Key == Key.Escape)
            {
                _pendingHotkey = null;
                StatusText.Text = "Hotkey rebind cancelled.";
                RefreshHotkeyRows();
                e.Handled = true;
                return;
            }

            if (IsModifierKey(e.Key))
            {
                return;
            }

            var key = e.Key.ToString();
            _hotkeyEditor.Rebind(hotkey, key);
            _pendingHotkey = null;
            StatusText.Text = ReportHotkeyStatus(
                $"Bound {HotkeyBindingEditor.GetDisplayName(hotkey)} to {key}.");
            RefreshHotkeyRows();
            e.Handled = true;
            return;
        }

        if (_pendingButton is null)
        {
            base.OnKeyDown(e);
            return;
        }

        if (e.Key == Key.Escape)
        {
            _pendingButton = null;
            _settingAll = false;
            StatusText.Text = "Rebind cancelled.";
            RefreshRows();
            e.Handled = true;
            return;
        }

        if (IsModifierKey(e.Key))
        {
            return;
        }

        ControllerButton button = _pendingButton.Value;
        var keyName = e.Key.ToString();
        _editor.Rebind(button, keyName);
        _pendingButton = null;
        _selectedButton = button;
        StatusText.Text = $"Bound player {_playerIndex + 1} {button} to {keyName}.";
        if (_settingAll)
        {
            StartNextSetAll();
        }
        else
        {
            RefreshRows();
        }

        e.Handled = true;
    }

    private static bool IsModifierKey(Key key)
    {
        return key is Key.None or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt;
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_pendingButton is not null || _pendingHotkey is not null)
        {
            return;
        }

        ControllerButton button = ControllerPreview.FindKeyboardButton(
            _profile.Players[_playerIndex],
            e.Key.ToString());
        if (button == ControllerButton.None)
        {
            return;
        }

        _keyboardPressed |= button;
        UpdatePreview();
    }

    private void OnPreviewKeyUp(object? sender, KeyEventArgs e)
    {
        ControllerButton button = ControllerPreview.FindKeyboardButton(
            _profile.Players[_playerIndex],
            e.Key.ToString());
        if (button == ControllerButton.None)
        {
            return;
        }

        _keyboardPressed &= ~button;
        UpdatePreview();
    }

    private void PollGamepadPreview()
    {
        if (_gamepadState is null)
        {
            return;
        }

        ControllerState state = GamepadMapper.Map(
            _profile.Players[_playerIndex],
            _gamepadState(),
            CurrentDeadZone(),
            CurrentTriggerThreshold(),
            CurrentStickCurve());
        if (state.Buttons == _gamepadPressed)
        {
            return;
        }

        _gamepadPressed = state.Buttons;
        UpdatePreview();
    }

    private void OnPlayerChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _applyingProfile || PlayerCombo.SelectedIndex < 0)
        {
            return;
        }

        _editor.ApplyTo(_profile.Players[_playerIndex]);
        _playerIndex = PlayerCombo.SelectedIndex;
        _editor = new KeyboardBindingEditor(_profile.Players[_playerIndex]);
        _pendingButton = null;
        _pendingHotkey = null;
        _settingAll = false;
        _selectedButton = ControllerButton.None;
        _keyboardPressed = ControllerButton.None;
        _gamepadPressed = ControllerButton.None;
        StatusText.Text = $"Editing player {_playerIndex + 1}.";
        RefreshRows();
    }

    private void RefreshRows()
    {
        RowsPanel.Children.Clear();
        foreach (ControllerButton button in KeyboardBindingEditor.ControllerButtons)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("110,*,Auto"),
                Margin = new global::Avalonia.Thickness(0, 2),
            };

            var label = new TextBlock
            {
                Text = button.ToString(),
                VerticalAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(label, $"The 3DO {button} button.");
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            var key = new TextBox
            {
                Text = _editor.GetKey(button) ?? "(unbound)",
                IsReadOnly = true,
                Margin = new global::Avalonia.Thickness(0, 0, 6, 0),
            };
            ToolTip.SetTip(key, $"Current keyboard binding for {button}. Select Rebind to change it.");
            Grid.SetColumn(key, 1);
            row.Children.Add(key);

            var rebind = new Button
            {
                Content = _pendingButton == button ? "Press a key..." : "Rebind",
                Tag = button,
            };
            ToolTip.SetTip(
                rebind,
                _pendingButton == button
                    ? $"Press the new key for {button}, or Escape to cancel."
                    : $"Bind {button} to a new keyboard key.");
            rebind.Click += OnRebind;
            Grid.SetColumn(rebind, 2);
            row.Children.Add(rebind);

            row.PointerEntered += (_, _) => SelectPreview(button);
            key.GotFocus += (_, _) => SelectPreview(button);
            RowsPanel.Children.Add(row);
        }

        RefreshGamepadRows();
        RefreshHotkeyRows();
        RefreshTurboMacroRows();
        UpdatePreview();
    }

    private void RefreshTurboMacroRows()
    {
        _refreshingAssists = true;
        try
        {
            int turboSelection = TurboList.SelectedIndex;
            _turboView = _profile.TurboBindings
                .Where(binding => binding.Player == _playerIndex)
                .OrderBy(binding => binding.Button)
                .ToList();
            TurboList.ItemsSource = _turboView.Select(FormatTurbo).ToArray();
            TurboList.SelectedIndex = turboSelection >= 0 && turboSelection < _turboView.Count
                ? turboSelection
                : -1;

            int macroSelection = MacroList.SelectedIndex;
            _macroView = _profile.Macros
                .Where(macro => macro.Player == _playerIndex)
                .OrderBy(macro => macro.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            MacroList.ItemsSource = _macroView.Select(FormatMacro).ToArray();
            MacroList.SelectedIndex = macroSelection >= 0 && macroSelection < _macroView.Count
                ? macroSelection
                : -1;
            MacroBinding? selectedMacro = MacroList.SelectedIndex >= 0
                ? _macroView[MacroList.SelectedIndex]
                : null;
            MacroNameBox.Text = selectedMacro?.Name ?? string.Empty;
            if (selectedMacro is not null)
            {
                MacroTriggerCombo.SelectedItem = selectedMacro.Trigger;
            }

            MacroDurationText.Text = selectedMacro is null
                ? string.Empty
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"{selectedMacro.DurationFrames} frames");
        }
        finally
        {
            _refreshingAssists = false;
        }
    }

    private string FormatTurbo(TurboBinding binding)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{binding.Button} · {binding.RateHz} Hz · {binding.Mode}");
    }

    private static string FormatMacro(MacroBinding macro)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{macro.Name} · {macro.Trigger} · {macro.DurationFrames} frames · {macro.Steps.Count} steps");
    }

    private void RefreshHotkeyRows()
    {
        _refreshingHotkeys = true;
        try
        {
            HotkeyRowsPanel.Children.Clear();
            foreach (HotkeyAction action in HotkeyBindingEditor.Actions)
            {
                var row = new Grid
                {
                    RowDefinitions = new RowDefinitions("Auto,Auto"),
                    ColumnDefinitions = new ColumnDefinitions("170,*,Auto,Auto"),
                    Margin = new global::Avalonia.Thickness(0, 4),
                };

                var label = new TextBlock
                {
                    Text = HotkeyBindingEditor.GetDisplayName(action),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                ToolTip.SetTip(label, $"Console hotkey: {HotkeyBindingEditor.GetDisplayName(action)}.");
                Grid.SetColumn(label, 0);
                row.Children.Add(label);

                var key = new TextBox
                {
                    Text = _hotkeyEditor.GetKey(action) ?? "(unbound)",
                    IsReadOnly = true,
                    Margin = new global::Avalonia.Thickness(0, 0, 6, 0),
                };
                ToolTip.SetTip(key, $"Current key for {HotkeyBindingEditor.GetDisplayName(action)}.");
                Grid.SetColumn(key, 1);
                row.Children.Add(key);

                var rebind = new Button
                {
                    Content = _pendingHotkey == action ? "Press a key..." : "Rebind",
                    Tag = action,
                    Margin = new global::Avalonia.Thickness(0, 0, 6, 0),
                };
                ToolTip.SetTip(
                    rebind,
                    _pendingHotkey == action
                        ? "Press the new key, or Escape to cancel."
                        : $"Bind {HotkeyBindingEditor.GetDisplayName(action)} to a new key.");
                rebind.Click += OnHotkeyRebind;
                Grid.SetColumn(rebind, 2);
                row.Children.Add(rebind);

                var clear = new Button
                {
                    Content = "Clear",
                    Tag = action,
                };
                ToolTip.SetTip(clear, $"Leave {HotkeyBindingEditor.GetDisplayName(action)} unbound.");
                clear.Click += OnHotkeyClear;
                Grid.SetColumn(clear, 3);
                row.Children.Add(clear);

                var padLabel = new TextBlock
                {
                    Text = "Gamepad",
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0.75,
                    Margin = new global::Avalonia.Thickness(0, 2, 0, 0),
                };
                ToolTip.SetTip(padLabel, "Optional gamepad control for this console hotkey.");
                Grid.SetRow(padLabel, 1);
                Grid.SetColumn(padLabel, 0);
                row.Children.Add(padLabel);

                var padCombo = new ComboBox
                {
                    ItemsSource = GamepadHotkeyChoices,
                    SelectedItem = _hotkeyEditor.GetGamepadControl(action) ?? "(none)",
                    Tag = action,
                    Margin = new global::Avalonia.Thickness(0, 2, 6, 0),
                };
                ToolTip.SetTip(
                    padCombo,
                    $"Choose the physical gamepad control that triggers {HotkeyBindingEditor.GetDisplayName(action)}.");
                padCombo.SelectionChanged += OnGamepadHotkeyChanged;
                Grid.SetRow(padCombo, 1);
                Grid.SetColumn(padCombo, 1);
                Grid.SetColumnSpan(padCombo, 3);
                row.Children.Add(padCombo);

                HotkeyRowsPanel.Children.Add(row);
            }
        }
        finally
        {
            _refreshingHotkeys = false;
        }
    }

    private void OnGamepadHotkeyChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingHotkeys || sender is not ComboBox { Tag: HotkeyAction action } combo)
        {
            return;
        }

        var control = combo.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(control) || string.Equals(control, "(none)", StringComparison.Ordinal))
        {
            _hotkeyEditor.ClearGamepad(action);
            StatusText.Text = ReportHotkeyStatus(
                $"Cleared the gamepad control for {HotkeyBindingEditor.GetDisplayName(action)}.");
        }
        else
        {
            _hotkeyEditor.RebindGamepad(action, control);
            StatusText.Text = ReportHotkeyStatus(
                $"Bound {HotkeyBindingEditor.GetDisplayName(action)} to gamepad {control}.");
        }

        RefreshHotkeyRows();
    }

    private string ReportHotkeyStatus(string message)
    {
        IReadOnlyList<string> conflicts = _hotkeyEditor.FindConflicts(_profile);
        return conflicts.Count == 0 ? message : $"{message} {conflicts[0]}";
    }

    private void OnHotkeyRebind(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HotkeyAction action })
        {
            return;
        }

        _pendingHotkey = action;
        _pendingButton = null;
        _keyboardPressed = ControllerButton.None;
        StatusText.Text =
            $"Press a key for {HotkeyBindingEditor.GetDisplayName(action)} (Escape cancels).";
        RefreshHotkeyRows();
        Focus();
        e.Handled = true;
    }

    private void OnHotkeyClear(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HotkeyAction action })
        {
            return;
        }

        _hotkeyEditor.Clear(action);
        _pendingHotkey = null;
        StatusText.Text = ReportHotkeyStatus(
            $"Cleared {HotkeyBindingEditor.GetDisplayName(action)}.");
        RefreshHotkeyRows();
        e.Handled = true;
    }

    private void OnResetHotkeys(object? sender, RoutedEventArgs e)
    {
        _hotkeyEditor.ResetDefaults();
        _pendingHotkey = null;
        StatusText.Text = "Restored the default console hotkeys.";
        RefreshHotkeyRows();
        e.Handled = true;
    }

    private void RefreshGamepadRows()
    {
        _refreshingGamepad = true;
        try
        {
            GamepadRowsPanel.Children.Clear();
            PlayerProfile profile = _profile.Players[_playerIndex];
            foreach (var name in GamepadMapper.BindingNames)
            {
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("150,*"),
                    Margin = new global::Avalonia.Thickness(0, 2),
                };

                var label = new TextBlock
                {
                    Text = name,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                ToolTip.SetTip(label, $"Physical gamepad control: {name}.");
                Grid.SetColumn(label, 0);
                row.Children.Add(label);

                var combo = new ComboBox
                {
                    ItemsSource = GamepadChoices,
                    SelectedItem = profile.Gamepad.TryGetValue(name, out ControllerButton button)
                        ? button
                        : ControllerButton.None,
                    Tag = name,
                };
                ToolTip.SetTip(combo, $"Choose the 3DO button mapped to {name}.");
                combo.SelectionChanged += OnGamepadBindingChanged;
                combo.GotFocus += (_, _) => SelectPreview(CurrentGamepadButton(name));
                Grid.SetColumn(combo, 1);
                row.Children.Add(combo);
                row.PointerEntered += (_, _) => SelectPreview(CurrentGamepadButton(name));
                GamepadRowsPanel.Children.Add(row);
            }
        }
        finally
        {
            _refreshingGamepad = false;
        }
    }

    private void OnDeadZoneChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateThresholdText();
        UpdatePreview();
    }

    private void OnTriggerThresholdChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateThresholdText();
        UpdatePreview();
    }

    private void OnStickCurveChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateThresholdText();
        UpdatePreview();
    }

    private void UpdateThresholdText()
    {
        if (DeadZoneText is null || TriggerThresholdText is null || StickCurveText is null)
        {
            return;
        }

        DeadZoneText.Text = CurrentDeadZone().ToString("0.00", CultureInfo.InvariantCulture);
        TriggerThresholdText.Text = CurrentTriggerThreshold().ToString("0.00", CultureInfo.InvariantCulture);
        StickCurveText.Text = CurrentStickCurve().ToString("0.00", CultureInfo.InvariantCulture);
    }

    private float CurrentDeadZone()
    {
        return (float)Math.Clamp(DeadZoneSlider.Value, 0, 1);
    }

    private float CurrentTriggerThreshold()
    {
        return (float)Math.Clamp(TriggerThresholdSlider.Value, 0, 1);
    }

    private float CurrentStickCurve()
    {
        return (float)Math.Clamp(
            StickCurveSlider.Value,
            GamepadMapper.MinStickCurve,
            GamepadMapper.MaxStickCurve);
    }

    private void OnGamepadBindingChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingGamepad || sender is not ComboBox { Tag: string name } combo)
        {
            return;
        }

        PlayerProfile profile = _profile.Players[_playerIndex];
        if (combo.SelectedItem is ControllerButton button && button != ControllerButton.None)
        {
            profile.Gamepad[name] = button;
            StatusText.Text = $"Bound player {_playerIndex + 1} {name} to {button}.";
            SelectPreview(button);
        }
        else
        {
            profile.Gamepad.Remove(name);
            StatusText.Text = $"Unbound player {_playerIndex + 1} {name}.";
            SelectPreview(ControllerButton.None);
        }
    }

    private ControllerButton CurrentGamepadButton(string name)
    {
        return _profile.Players[_playerIndex].Gamepad.TryGetValue(name, out ControllerButton button)
            ? button
            : ControllerButton.None;
    }

    private void SelectPreview(ControllerButton button)
    {
        _selectedButton = button;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_initializing)
        {
            return;
        }

        PlayerProfile profile = _profile.Players[_playerIndex];
        PadPreview.MappedButtons = ControllerPreview.GetMappedButtons(profile);
        PadPreview.SelectedButton = _selectedButton;
        PadPreview.PressedButtons = _keyboardPressed | _gamepadPressed;
        UpdatePreviewText(profile);
    }

    private void UpdatePreviewText(PlayerProfile profile)
    {
        ControllerButton pressed = _keyboardPressed | _gamepadPressed;
        if (_selectedButton == ControllerButton.None)
        {
            PreviewText.Text = pressed == ControllerButton.None
                ? "Point at a binding row or press a mapped key to light the pad."
                : $"Pressed: {FormatButtons(pressed)}.";
            return;
        }

        var parts = new List<string>(2);
        string? key = ControllerPreview.FindKeyboardKey(profile, _selectedButton);
        if (key is not null)
        {
            parts.Add($"key {key}");
        }

        IReadOnlyList<string> gamepad = ControllerPreview.FindGamepadNames(profile, _selectedButton);
        if (gamepad.Count > 0)
        {
            parts.Add("gamepad " + string.Join(" / ", gamepad));
        }

        var binding = parts.Count == 0 ? "unbound" : string.Join(", ", parts);
        PreviewText.Text = (_selectedButton & pressed) != ControllerButton.None
            ? $"{_selectedButton} pressed ({binding})."
            : $"{_selectedButton} — {binding}.";
    }

    private static string FormatButtons(ControllerButton buttons)
    {
        var names = new List<string>();
        foreach (ControllerButton button in KeyboardBindingEditor.ControllerButtons)
        {
            if ((buttons & button) != ControllerButton.None)
            {
                names.Add(button.ToString());
            }
        }

        return names.Count == 0 ? "none" : string.Join(", ", names);
    }

    private void OnRebind(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ControllerButton button })
        {
            return;
        }

        _settingAll = false;
        BeginRebind(button);
        e.Handled = true;
    }

    private void OnSetAll(object? sender, RoutedEventArgs e)
    {
        _settingAll = true;
        StartNextSetAll();
        e.Handled = true;
    }

    private void StartNextSetAll()
    {
        ControllerButton? next = _editor.FirstUnbound();
        if (next is not { } button)
        {
            _settingAll = false;
            StatusText.Text = "Every keyboard button already has a binding. Use Clear All first.";
            RefreshRows();
            return;
        }

        BeginRebind(button);
    }

    private void BeginRebind(ControllerButton button)
    {
        _pendingButton = button;
        _keyboardPressed = ControllerButton.None;
        _selectedButton = button;
        StatusText.Text = _settingAll
            ? $"Set All: press a key for player {_playerIndex + 1} {button} (Escape cancels)."
            : $"Press a key for player {_playerIndex + 1} {button} (Escape cancels).";
        RefreshRows();
        Focus();
    }

    private void OnClearAll(object? sender, RoutedEventArgs e)
    {
        _settingAll = false;
        _pendingButton = null;
        _editor.ClearAll();
        _selectedButton = ControllerButton.None;
        StatusText.Text = $"Cleared every keyboard binding for player {_playerIndex + 1}.";
        RefreshRows();
        e.Handled = true;
    }

    private void OnClearGamepad(object? sender, RoutedEventArgs e)
    {
        _profile.Players[_playerIndex].Gamepad.Clear();
        _gamepadPressed = ControllerButton.None;
        StatusText.Text = $"Cleared every gamepad mapping for player {_playerIndex + 1}.";
        RefreshGamepadRows();
        UpdatePreview();
        e.Handled = true;
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        _editor.ResetDefaults();
        var defaults = PlayerProfile.CreateDefault(_playerIndex + 1);
        _profile.Players[_playerIndex].Gamepad = new Dictionary<string, ControllerButton>(
            defaults.Gamepad,
            StringComparer.OrdinalIgnoreCase);
        _pendingButton = null;
        _pendingHotkey = null;
        _keyboardPressed = ControllerButton.None;
        _gamepadPressed = ControllerButton.None;
        StatusText.Text = $"Restored the default keyboard and gamepad bindings for player {_playerIndex + 1}.";
        RefreshRows();
    }

    private void OnTurboSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingAssists
            || TurboList.SelectedIndex < 0
            || TurboList.SelectedIndex >= _turboView.Count)
        {
            return;
        }

        TurboBinding binding = _turboView[TurboList.SelectedIndex];
        TurboButtonCombo.SelectedItem = binding.Button;
        TurboRateBox.Text = binding.RateHz.ToString(CultureInfo.InvariantCulture);
        TurboModeCombo.SelectedIndex = binding.Mode == TurboMode.Toggle ? 1 : 0;
    }

    private void OnAddTurbo(object? sender, RoutedEventArgs e)
    {
        if (TurboButtonCombo.SelectedItem is not ControllerButton button
            || button == ControllerButton.None)
        {
            StatusText.Text = "Choose a 3DO button for the turbo binding.";
            return;
        }

        if (!int.TryParse(
                TurboRateBox.Text?.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var rate)
            || rate is < TurboBinding.MinRateHz or > TurboBinding.MaxRateHz)
        {
            StatusText.Text = $"The turbo rate must be {TurboBinding.MinRateHz}-{TurboBinding.MaxRateHz} Hz.";
            return;
        }

        TurboMode mode = TurboModeCombo.SelectedIndex == 1
            ? TurboMode.Toggle
            : TurboMode.Hold;
        TurboBinding? existing = _profile.TurboBindings.FirstOrDefault(
            binding => binding.Player == _playerIndex && binding.Button == button);
        if (existing is null)
        {
            _profile.TurboBindings.Add(new TurboBinding
            {
                Player = _playerIndex,
                Button = button,
                RateHz = rate,
                Mode = mode,
            });
            StatusText.Text = $"Added turbo for player {_playerIndex + 1} {button}.";
        }
        else
        {
            existing.RateHz = rate;
            existing.Mode = mode;
            StatusText.Text = $"Updated turbo for player {_playerIndex + 1} {button}.";
        }

        RefreshTurboMacroRows();
        TurboList.SelectedIndex = _turboView.FindIndex(
            binding => binding.Player == _playerIndex && binding.Button == button);
    }

    private void OnRemoveTurbo(object? sender, RoutedEventArgs e)
    {
        if (TurboList.SelectedIndex < 0 || TurboList.SelectedIndex >= _turboView.Count)
        {
            StatusText.Text = "Select a turbo binding to remove.";
            return;
        }

        TurboBinding binding = _turboView[TurboList.SelectedIndex];
        _profile.TurboBindings.Remove(binding);
        RefreshTurboMacroRows();
        StatusText.Text = $"Removed turbo for {binding.Button}.";
    }

    private void OnMacroSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingAssists
            || MacroList.SelectedIndex < 0
            || MacroList.SelectedIndex >= _macroView.Count)
        {
            return;
        }

        MacroBinding macro = _macroView[MacroList.SelectedIndex];
        MacroNameBox.Text = macro.Name;
        MacroTriggerCombo.SelectedItem = macro.Trigger;
        MacroDurationText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"{macro.DurationFrames} frames");
    }

    private async void OnImportMacroAsync(object? sender, RoutedEventArgs e)
    {
        try
        {
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Import input macro",
                    AllowMultiple = false,
                    FileTypeFilter =
                    [
                        new FilePickerFileType("Input script") { Patterns = ["*.txt"] },
                    ],
                }).ConfigureAwait(true);
            var path = (files.Count > 0 ? files[0] : null)?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            IReadOnlyList<InputScriptEntry> entries = InputScript.Load(path);
            if (MacroTriggerCombo.SelectedItem is not ControllerButton trigger
                || trigger == ControllerButton.None)
            {
                StatusText.Text = "Choose a trigger button for the macro.";
                return;
            }

            var name = MacroNameBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = Path.GetFileNameWithoutExtension(path);
            }

            MacroBinding macro = MacroCompiler.CreateFromScript(
                name,
                _playerIndex,
                trigger,
                entries);

            for (var i = _profile.Macros.Count - 1; i >= 0; i--)
            {
                MacroBinding existing = _profile.Macros[i];
                if (existing.Player == _playerIndex && existing.Trigger == trigger)
                {
                    _profile.Macros.RemoveAt(i);
                }
            }

            _profile.Macros.Add(macro);
            RefreshTurboMacroRows();
            MacroList.SelectedIndex = _macroView.FindIndex(item => ReferenceEquals(item, macro));
            StatusText.Text = $"Imported macro '{macro.Name}' ({macro.DurationFrames} frames) "
                + $"for player {_playerIndex + 1} {trigger}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or FormatException
            or ArgumentException
            or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Input macro import failed.");
            StatusText.Text = $"Could not import the input macro: {exception.Message}";
        }
    }

    private async void OnExportMacroAsync(object? sender, RoutedEventArgs e)
    {
        if (MacroList.SelectedIndex < 0 || MacroList.SelectedIndex >= _macroView.Count)
        {
            StatusText.Text = "Select a macro to export.";
            return;
        }

        MacroBinding macro = _macroView[MacroList.SelectedIndex];
        try
        {
            var suggested = string.IsNullOrWhiteSpace(macro.Name)
                ? "macro"
                : string.Join(
                    '_',
                    macro.Name.Split(
                        Path.GetInvalidFileNameChars(),
                        StringSplitOptions.RemoveEmptyEntries));
            IStorageFile? file = await StorageProvider.SaveFilePickerAsync(
                new FilePickerSaveOptions
                {
                    Title = "Export input macro",
                    SuggestedFileName = $"{suggested}-macro.txt",
                    DefaultExtension = "txt",
                    FileTypeChoices =
                    [
                        new FilePickerFileType("Input script") { Patterns = ["*.txt"] },
                    ],
                }).ConfigureAwait(true);
            var path = file?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            var text = new StringBuilder();
            text.AppendLine("# 5DO input macro");
            text.AppendLine("# frame buttons");
            foreach (MacroStep step in macro.Steps)
            {
                text.Append(step.Frame.ToString(CultureInfo.InvariantCulture));
                text.Append(' ');
                text.AppendLine(InputRecorder.FormatButtons(step.Buttons));
            }

            File.WriteAllText(path, text.ToString());
            StatusText.Text = $"Exported macro '{macro.Name}' to {path}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            Serilog.Log.Debug(exception, "Input macro export failed.");
            StatusText.Text = $"Could not export the input macro: {exception.Message}";
        }
    }

    private void OnRemoveMacro(object? sender, RoutedEventArgs e)
    {
        if (MacroList.SelectedIndex < 0 || MacroList.SelectedIndex >= _macroView.Count)
        {
            StatusText.Text = "Select a macro to remove.";
            return;
        }

        MacroBinding macro = _macroView[MacroList.SelectedIndex];
        _profile.Macros.Remove(macro);
        MacroNameBox.Text = string.Empty;
        MacroDurationText.Text = string.Empty;
        RefreshTurboMacroRows();
        StatusText.Text = $"Removed macro '{macro.Name}'.";
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        ApplyEditorsToProfile();
        _useForGame = UseForGameCheck.IsChecked == true
            && !string.IsNullOrWhiteSpace(_gameId);
        Close(_profile);
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }
}
