using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FiveDo.Host.M2;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Dialog that edits the 3DO M2 input profile: keyboard bindings, gamepad bindings,
/// home control-port pods, and an optional DIP switch override.
/// </summary>
internal sealed class M2InputWindow : Window
{
    private static readonly string[] GamepadControlChoices =
        new[] { "(none)" }.Concat(GamepadMapper.BindingNames).ToArray();
    private static readonly string[] PadCountChoices = ["1", "2", "3", "4"];

    private readonly List<M2InputConfig> _presets;
    private readonly TextBox _nameBox;
    private readonly ComboBox _profileCombo;
    private readonly ComboBox _presetCombo;
    private readonly ComboBox _keyboardActionCombo;
    private readonly ComboBox _gamepadActionCombo;
    private readonly ComboBox _gamepadControlCombo;
    private readonly ComboBox _padCountCombo;
    private readonly ListBox _keyboardList;
    private readonly ListBox _gamepadList;
    private readonly CheckBox _mouseCheck;
    private readonly CheckBox _glassesCheck;
    private readonly CheckBox _stickCheck;
    private readonly CheckBox _wheelCheck;
    private readonly CheckBox _lightGunCheck;
    private readonly CheckBox _keyboardPodCheck;
    private readonly CheckBox _splitterCheck;
    private readonly TextBox _dipBox;
    private readonly TextBlock _statusText;
    private readonly TextBlock _errorText;
    private M2InputConfig _profile;
    private IReadOnlyList<string> _namedProfiles = [];
    private M2InputAction? _pendingCaptureAction;
    private string? _pendingDeleteName;

    /// <summary>Creates the 3DO M2 input editor for a copied profile.</summary>
    /// <param name="profile">Profile to edit; the dialog works on a copy.</param>
    public M2InputWindow(M2InputConfig profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile.Clone();
        _profile.Normalize();
        _presets = M2InputConfig.CreatePresets().ToList();
        Title = "3DO M2 Input";
        Width = 820;
        Height = 640;
        MinWidth = 720;
        MinHeight = 520;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var title = new TextBlock
        {
            Text = "3DO M2 input profile and home control-port pods",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
        };
        var hint = new TextBlock
        {
            Text = "Bind keyboard keys and first-controller gamepad controls to M2 actions. "
                + "Home pod settings configure the M2 control port when the session starts.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
        };

        _profileCombo = new ComboBox { MinWidth = 150 };
        var loadProfile = new Button { Content = "Load" };
        loadProfile.Click += (_, _) => LoadNamedProfile();
        _nameBox = new TextBox { PlaceholderText = "Profile name", MinWidth = 150 };
        var saveProfile = new Button { Content = "Save As" };
        saveProfile.Click += (_, _) => SaveNamedProfile();
        var deleteProfile = new Button { Content = "Delete" };
        deleteProfile.Click += (_, _) => DeleteNamedProfile();
        var importProfile = new Button { Content = "Import..." };
        importProfile.Click += (_, _) => AsyncEvent.Run(ImportProfileAsync, "importing an M2 input profile");
        var exportProfile = new Button { Content = "Export..." };
        exportProfile.Click += (_, _) => AsyncEvent.Run(ExportProfileAsync, "exporting an M2 input profile");
        var profileRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                MakeLabel("Named profile:"),
                _profileCombo,
                loadProfile,
                MakeLabel("Name:"),
                _nameBox,
                saveProfile,
                deleteProfile,
                importProfile,
                exportProfile,
            },
        };

        _presetCombo = new ComboBox
        {
            ItemsSource = _presets.Select(static preset => preset.Name).ToArray(),
            SelectedIndex = 0,
            MinWidth = 220,
        };
        var applyPreset = new Button { Content = "Apply Preset" };
        applyPreset.Click += (_, _) => ApplyPreset();
        var presetRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                MakeLabel("Preset:"),
                _presetCombo,
                applyPreset,
                new TextBlock
                {
                    Text = "Presets replace bindings and pod settings.",
                    Opacity = 0.7,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };

        M2InputAction[] actions = M2InputActions.All.ToArray();
        string[] actionLabels = actions.Select(M2InputActions.GetDisplayName).ToArray();
        _keyboardActionCombo = new ComboBox
        {
            ItemsSource = actionLabels,
            SelectedIndex = 0,
            MinWidth = 170,
        };
        var bindKeyButton = new Button { Content = "Bind Key..." };
        bindKeyButton.Click += (_, _) => BeginKeyCapture();
        var clearActionButton = new Button { Content = "Clear Action" };
        clearActionButton.Click += (_, _) => ClearKeyboardAction();
        var clearAllKeys = new Button { Content = "Clear All" };
        clearAllKeys.Click += (_, _) =>
        {
            _profile.Keyboard.Clear();
            RefreshBindings();
        };
        _keyboardList = new ListBox { Height = 320 };
        var keyboardTab = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(4),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        MakeLabel("Action:"),
                        _keyboardActionCombo,
                        bindKeyButton,
                        clearActionButton,
                        clearAllKeys,
                    },
                },
                new TextBlock
                {
                    Text = "Select an action, choose Bind Key, then press the new key. Escape cancels capture. "
                        + "Several keys can stay bound to one action.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.75,
                },
                _keyboardList,
            },
        };

        _gamepadActionCombo = new ComboBox
        {
            ItemsSource = actionLabels,
            SelectedIndex = 0,
            MinWidth = 170,
        };
        _gamepadControlCombo = new ComboBox
        {
            ItemsSource = GamepadControlChoices,
            SelectedIndex = 0,
            MinWidth = 170,
        };
        var bindGamepadButton = new Button { Content = "Bind" };
        bindGamepadButton.Click += (_, _) => BindGamepadControl();
        var clearGamepadAction = new Button { Content = "Clear Action" };
        clearGamepadAction.Click += (_, _) => ClearGamepadAction();
        var clearAllGamepad = new Button { Content = "Clear All" };
        clearAllGamepad.Click += (_, _) =>
        {
            _profile.Gamepad.Clear();
            RefreshBindings();
        };
        _gamepadList = new ListBox { Height = 320 };
        var gamepadTab = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(4),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        MakeLabel("Action:"),
                        _gamepadActionCombo,
                        MakeLabel("Control:"),
                        _gamepadControlCombo,
                        bindGamepadButton,
                        clearGamepadAction,
                        clearAllGamepad,
                    },
                },
                new TextBlock
                {
                    Text = "Choose a physical gamepad control and an action, then Bind. "
                        + "Stick directions fall back to the D-pad only through the individual bindings shown below.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.75,
                },
                _gamepadList,
            },
        };

        _padCountCombo = new ComboBox
        {
            ItemsSource = PadCountChoices,
            SelectedIndex = 0,
            MinWidth = 80,
        };
        _mouseCheck = MakePodCheck("Mouse pod (0x49)");
        _glassesCheck = MakePodCheck("Stereo-glasses pod (0x41)");
        _stickCheck = MakePodCheck("Analog stick pod (0x01)");
        _wheelCheck = MakePodCheck("Steering-wheel pod (0x06)");
        _lightGunCheck = MakePodCheck("Light-gun pod (0x4D)");
        _keyboardPodCheck = MakePodCheck("Keyboard pod (0x4B)");
        _splitterCheck = MakePodCheck("Control-port splitter pod (0x56)");
        _dipBox = new TextBox
        {
            PlaceholderText = "Board default (for example 0xFF)",
            Width = 220,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var podsTab = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(4),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        MakeLabel("Control pads:"),
                        _padCountCombo,
                        new TextBlock
                        {
                            Text = "1-4 daisy-chained M2 pads (player 1 bindings drive pad 1)",
                            Opacity = 0.75,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                    },
                },
                _mouseCheck,
                _glassesCheck,
                _stickCheck,
                _wheelCheck,
                _lightGunCheck,
                _keyboardPodCheck,
                _splitterCheck,
                new TextBlock
                {
                    Text = "Pod chain order: pads, mouse, stereo glasses, analog stick, steering wheel, "
                        + "light gun, keyboard, with the splitter before the peripheral pods.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.7,
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        MakeLabel("DIP switches:"),
                        _dipBox,
                    },
                },
                new TextBlock
                {
                    Text = "Leave DIP switches blank to use each board's default DIP byte. "
                        + "Enter a hex byte such as 0xFE or a decimal byte 0-255 to override it.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.7,
                },
            },
        };

        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "Keyboard", Content = keyboardTab },
                new TabItem { Header = "Gamepad", Content = gamepadTab },
                new TabItem { Header = "Home Pods & DIP", Content = podsTab },
            },
        };

        _statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
        _errorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.IndianRed,
            MinHeight = 20,
        };

        var okButton = new Button { Content = "OK", IsDefault = true };
        okButton.Classes.Add("accent");
        okButton.Click += (_, _) => Confirm();
        var cancelButton = new Button { Content = "Cancel", IsCancel = true };
        cancelButton.Click += (_, _) => Close(null);
        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { cancelButton, okButton },
        };

        var panel = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 10,
            Children =
            {
                title,
                hint,
                profileRow,
                presetRow,
                tabs,
                _statusText,
                _errorText,
                buttonRow,
            },
        };
        Content = panel;

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => CancelKeyCapture();
        RefreshNamedProfiles(null);
        RefreshAll();
    }

    /// <summary>Shows the dialog and returns the edited profile, or null when canceled.</summary>
    /// <param name="owner">Owner window.</param>
    /// <param name="profile">Profile to edit.</param>
    /// <returns>The edited normalized profile, or <see langword="null"/>.</returns>
    public static async Task<M2InputConfig?> ShowAsync(Window owner, M2InputConfig profile)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(profile);
        var dialog = new M2InputWindow(profile);
        return await dialog.ShowDialog<M2InputConfig?>(owner).ConfigureAwait(true);
    }

    private void RefreshAll()
    {
        _nameBox.Text = _profile.Name;
        RefreshBindings();
        RefreshPods();
    }

    private void RefreshNamedProfiles(string? select)
    {
        _namedProfiles = M2InputConfigStore.List();
        _profileCombo.ItemsSource = _namedProfiles;
        if (_namedProfiles.Count == 0)
        {
            _profileCombo.SelectedIndex = -1;
            return;
        }

        int index = 0;
        if (!string.IsNullOrWhiteSpace(select))
        {
            for (int i = 0; i < _namedProfiles.Count; i++)
            {
                if (string.Equals(_namedProfiles[i], select, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
        }

        _profileCombo.SelectedIndex = index;
    }

    private void RefreshBindings()
    {
        _keyboardList.ItemsSource = BuildBindingLines(_profile.Keyboard, isKeyboard: true);
        _gamepadList.ItemsSource = BuildBindingLines(_profile.Gamepad, isKeyboard: false);
    }

    private void RefreshPods()
    {
        _padCountCombo.SelectedIndex = Math.Clamp(_profile.PadCount, 1, 4) - 1;
        _mouseCheck.IsChecked = _profile.MouseEnabled;
        _glassesCheck.IsChecked = _profile.StereoGlassesEnabled;
        _stickCheck.IsChecked = _profile.AnalogStickEnabled;
        _wheelCheck.IsChecked = _profile.SteeringWheelEnabled;
        _lightGunCheck.IsChecked = _profile.LightGunEnabled;
        _keyboardPodCheck.IsChecked = _profile.KeyboardEnabled;
        _splitterCheck.IsChecked = _profile.SplitterEnabled;
        byte? dip = _profile.DipSwitches;
        _dipBox.Text = dip is not null
            ? "0x" + dip.Value.ToString("X2", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    private static List<string> BuildBindingLines(
        IDictionary<string, M2InputAction> bindings,
        bool isKeyboard)
    {
        var lines = new List<string>();
        foreach (M2InputAction action in M2InputActions.All)
        {
            string[] inputs = bindings
                .Where(pair => pair.Value == action)
                .Select(pair => (isKeyboard ? KeyNames.DisplayName(pair.Key) : pair.Key) ?? string.Empty)
                .Where(static input => input.Length > 0)
                .OrderBy(static input => input, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (inputs.Length > 0)
            {
                lines.Add($"{M2InputActions.GetDisplayName(action)}: {string.Join(", ", inputs)}");
            }
        }

        if (lines.Count == 0)
        {
            lines.Add("(no bindings)");
        }

        return lines;
    }

    private M2InputAction SelectedKeyboardAction()
    {
        int index = _keyboardActionCombo.SelectedIndex;
        return index >= 0 && index < M2InputActions.All.Count
            ? M2InputActions.All[index]
            : M2InputAction.A;
    }

    private M2InputAction SelectedGamepadAction()
    {
        int index = _gamepadActionCombo.SelectedIndex;
        return index >= 0 && index < M2InputActions.All.Count
            ? M2InputActions.All[index]
            : M2InputAction.A;
    }

    private void BeginKeyCapture()
    {
        _pendingCaptureAction = SelectedKeyboardAction();
        _pendingDeleteName = null;
        _errorText.Text = string.Empty;
        _statusText.Text = $"Press a key for {M2InputActions.GetDisplayName(_pendingCaptureAction.Value)} (Escape cancels).";
        FocusManager.Focus(this);
    }

    private void CancelKeyCapture()
    {
        if (_pendingCaptureAction is null)
        {
            return;
        }

        _pendingCaptureAction = null;
        _statusText.Text = "Key capture canceled.";
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        _ = sender;
        if (_pendingCaptureAction is null)
        {
            return;
        }

        M2InputAction action = _pendingCaptureAction.Value;
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            CancelKeyCapture();
            return;
        }

        string keyName = KeyNames.Normalize(e.Key.ToString());
        if (keyName.Length == 0 || string.Equals(keyName, "None", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _profile.Keyboard[keyName] = action;
        _pendingCaptureAction = null;
        _statusText.Text = $"Bound {KeyNames.DisplayName(keyName)} to {M2InputActions.GetDisplayName(action)}.";
        _errorText.Text = string.Empty;
        RefreshBindings();
    }

    private void ClearKeyboardAction()
    {
        M2InputAction action = SelectedKeyboardAction();
        foreach (string key in _profile.Keyboard
            .Where(pair => pair.Value == action)
            .Select(pair => pair.Key)
            .ToArray())
        {
            _profile.Keyboard.Remove(key);
        }

        RefreshBindings();
    }

    private void BindGamepadControl()
    {
        int controlIndex = _gamepadControlCombo.SelectedIndex;
        if (controlIndex <= 0 || controlIndex > GamepadMapper.BindingNames.Count)
        {
            _errorText.Text = "Choose a physical gamepad control to bind.";
            return;
        }

        string control = GamepadMapper.BindingNames[controlIndex - 1];
        M2InputAction action = SelectedGamepadAction();
        _profile.Gamepad[control] = action;
        _errorText.Text = string.Empty;
        _statusText.Text = $"Bound {control} to {M2InputActions.GetDisplayName(action)}.";
        RefreshBindings();
    }

    private void ClearGamepadAction()
    {
        M2InputAction action = SelectedGamepadAction();
        foreach (string control in _profile.Gamepad
            .Where(pair => pair.Value == action)
            .Select(pair => pair.Key)
            .ToArray())
        {
            _profile.Gamepad.Remove(control);
        }

        RefreshBindings();
    }

    private void ApplyPreset()
    {
        int index = _presetCombo.SelectedIndex;
        if (index < 0 || index >= _presets.Count)
        {
            return;
        }

        _profile = _presets[index].Clone();
        _pendingDeleteName = null;
        _statusText.Text = $"Loaded preset '{_profile.Name}'.";
        _errorText.Text = string.Empty;
        RefreshAll();
    }

    private void LoadNamedProfile()
    {
        if (_profileCombo.SelectedItem is not string name)
        {
            _errorText.Text = "Select a named profile to load.";
            return;
        }

        try
        {
            _profile = M2InputConfigStore.Load(name);
            _statusText.Text = $"Loaded M2 input profile '{name}'.";
            _errorText.Text = string.Empty;
            _pendingDeleteName = null;
            RefreshAll();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private void SaveNamedProfile()
    {
        string name = _nameBox.Text?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            _errorText.Text = "Enter a profile name first.";
            return;
        }

        try
        {
            _profile.Name = name;
            string saved = M2InputConfigStore.Save(name, _profile);
            _profile.Name = saved;
            _nameBox.Text = saved;
            _pendingDeleteName = null;
            _errorText.Text = string.Empty;
            _statusText.Text = $"Saved M2 input profile '{saved}'.";
            RefreshNamedProfiles(saved);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private void DeleteNamedProfile()
    {
        if (_profileCombo.SelectedItem is not string name)
        {
            _errorText.Text = "Select a named profile to delete.";
            return;
        }

        if (!string.Equals(_pendingDeleteName, name, StringComparison.Ordinal))
        {
            _pendingDeleteName = name;
            _statusText.Text = $"Click Delete again to remove M2 input profile '{name}'.";
            return;
        }

        try
        {
            _pendingDeleteName = null;
            bool deleted = M2InputConfigStore.Delete(name);
            _statusText.Text = deleted
                ? $"Deleted M2 input profile '{name}'."
                : $"M2 input profile '{name}' was already absent.";
            _errorText.Text = string.Empty;
            RefreshNamedProfiles(null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private async Task ImportProfileAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import 3DO M2 Input Profile",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("3DO M2 input profile") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        if (files.Count == 0)
        {
            return;
        }

        string? path = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            string name = M2InputConfigStore.Import(path);
            _profile = M2InputConfigStore.Load(name);
            _statusText.Text = $"Imported M2 input profile '{name}'.";
            _errorText.Text = string.Empty;
            _pendingDeleteName = null;
            RefreshNamedProfiles(name);
            RefreshAll();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private async Task ExportProfileAsync()
    {
        string suggested = string.IsNullOrWhiteSpace(_profile.Name) ? "m2-input" : _profile.Name;
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export 3DO M2 Input Profile",
            SuggestedFileName = suggested + M2InputConfigStore.Extension,
            DefaultExtension = "json",
            FileTypeChoices =
            [
                new FilePickerFileType("3DO M2 input profile") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        if (file is null)
        {
            return;
        }

        string? path = file.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            M2InputConfigStore.SaveProfile(path, _profile);
            _statusText.Text = $"Exported M2 input profile to {path}.";
            _errorText.Text = string.Empty;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            _errorText.Text = exception.Message;
        }
    }

    private void Confirm()
    {
        if (!TryReadDipSwitch(out byte? dip))
        {
            return;
        }

        _profile.Name = string.IsNullOrWhiteSpace(_nameBox.Text) ? _profile.Name : _nameBox.Text.Trim();
        _profile.PadCount = _padCountCombo.SelectedIndex + 1;
        _profile.MouseEnabled = _mouseCheck.IsChecked == true;
        _profile.StereoGlassesEnabled = _glassesCheck.IsChecked == true;
        _profile.AnalogStickEnabled = _stickCheck.IsChecked == true;
        _profile.SteeringWheelEnabled = _wheelCheck.IsChecked == true;
        _profile.LightGunEnabled = _lightGunCheck.IsChecked == true;
        _profile.KeyboardEnabled = _keyboardPodCheck.IsChecked == true;
        _profile.SplitterEnabled = _splitterCheck.IsChecked == true;
        _profile.DipSwitches = dip;
        _profile.Normalize();
        Close(_profile.Clone());
    }

    private bool TryReadDipSwitch(out byte? dip)
    {
        string text = _dipBox.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            dip = null;
            return true;
        }

        bool parsed;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            parsed = byte.TryParse(
                text[2..],
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out byte hex);
            dip = parsed ? hex : null;
        }
        else
        {
            parsed = byte.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte value);
            dip = parsed ? value : null;
        }

        if (!parsed)
        {
            dip = null;
            _errorText.Text = "DIP switches must be blank, a hex byte like 0xFE, or a decimal byte 0-255.";
            return false;
        }

        return true;
    }

    private static CheckBox MakePodCheck(string label)
    {
        return new CheckBox { Content = label };
    }

    private static TextBlock MakeLabel(string text)
    {
        return new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
