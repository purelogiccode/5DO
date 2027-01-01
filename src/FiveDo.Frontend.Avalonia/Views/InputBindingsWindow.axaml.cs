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
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Captures keyboard bindings for the eight player profiles and returns the edited profile.
/// </summary>
public partial class InputBindingsWindow : Window
{
    private readonly IAppLogger _logger = SerilogAppLogger.Create(LogCategory.Host);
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
    private readonly Func<IReadOnlyList<GamepadDeviceSnapshot>>? _gamepadDevices;
    private readonly string? _gameId;
    private bool _useForGame;
    private readonly List<DeviceChoice> _deviceChoices = [];
    private readonly List<GamepadDeviceInfo> _liveDeviceInfos = [];
    private ComboBox? _deviceCombo;
    private ComboBox? _devicePlayerCombo;
    private Button? _detectButton;
    private Button? _skipWizardButton;
    private Button? _removeDeviceButton;
    private TextBlock? _deviceStatusText;
    private bool _refreshingDevices;
    private string? _selectedDeviceId;
    private GamepadDeviceMappingWizard? _wizard;
    private string? _wizardDeviceId;
    private GamepadState _wizardPrevious;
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
    /// <param name="gamepadDevices">
    /// Optional callback returning connected device identities and raw samples for the per-device
    /// mapping selector and the Detect and map wizard.
    /// </param>
    public InputBindingsWindow(
        InputProfile profile,
        Func<GamepadState>? gamepadState = null,
        string? gameId = null,
        string? gameName = null,
        bool useForGame = false,
        Func<IReadOnlyList<GamepadDeviceSnapshot>>? gamepadDevices = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _initializing = true;
        InitializeComponent();
        _profile = profile.Clone();
        _gamepadState = gamepadState;
        _gamepadDevices = gamepadDevices;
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
        BuildGamepadDevicePanel();
        PopulateNamedProfiles(null);
        _initializing = false;
        RefreshDevicePanel();
        RefreshRows();

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) =>
        {
            _keyboardPressed = ControllerButton.None;
            UpdatePreview();
        };

        if (gamepadState is not null || gamepadDevices is not null)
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

    private void BuildGamepadDevicePanel()
    {
        GamepadDevicePanel.Children.Clear();
        _deviceCombo = new ComboBox { Width = 250 };
        ToolTip.SetTip(
            _deviceCombo,
            "Pick Global for the existing eight-player bindings, or pick a connected gamepad to assign and map it by stable device ID.");
        _deviceCombo.SelectionChanged += OnDeviceSelectionChanged;

        _detectButton = new Button { Content = "Detect and map..." };
        ToolTip.SetTip(
            _detectButton,
            "Detect which physical control is pressed for each 3DO button on the selected gamepad.");
        _detectButton.Click += OnDetectAndMap;

        _skipWizardButton = new Button { Content = "Skip", IsVisible = false };
        ToolTip.SetTip(_skipWizardButton, "Skip the current 3DO button during detection.");
        _skipWizardButton.Click += OnWizardSkip;

        _removeDeviceButton = new Button { Content = "Remove profile" };
        ToolTip.SetTip(_removeDeviceButton, "Remove the saved mapping profile for the selected device.");
        _removeDeviceButton.Click += OnRemoveDeviceProfile;

        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        topRow.Children.Add(new TextBlock
        {
            Text = "Device",
            VerticalAlignment = VerticalAlignment.Center,
        });
        topRow.Children.Add(_deviceCombo);
        topRow.Children.Add(_detectButton);
        topRow.Children.Add(_skipWizardButton);
        topRow.Children.Add(_removeDeviceButton);
        GamepadDevicePanel.Children.Add(topRow);

        _devicePlayerCombo = new ComboBox
        {
            Width = 70,
            ItemsSource = Enumerable.Range(1, _profile.Players.Length).ToArray(),
        };
        ToolTip.SetTip(
            _devicePlayerCombo,
            "3DO player port assigned to the selected device. The assignment follows the device ID across hot-plug order changes.");
        _devicePlayerCombo.SelectionChanged += OnDevicePlayerChanged;
        var playerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        playerRow.Children.Add(new TextBlock
        {
            Text = "Assigned player",
            VerticalAlignment = VerticalAlignment.Center,
        });
        playerRow.Children.Add(_devicePlayerCombo);
        GamepadDevicePanel.Children.Add(playerRow);

        _deviceStatusText = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
        GamepadDevicePanel.Children.Add(_deviceStatusText);
    }

    private IReadOnlyList<GamepadDeviceSnapshot> ReadDeviceSnapshots()
    {
        return _gamepadDevices?.Invoke() ?? [];
    }

    private GamepadDeviceSnapshot? FindLiveSnapshot(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        foreach (GamepadDeviceSnapshot snapshot in ReadDeviceSnapshots())
        {
            if (string.Equals(snapshot.Info.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                return snapshot;
            }
        }

        return null;
    }

    private int LiveDeviceIndex(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return -1;
        }

        IReadOnlyList<GamepadDeviceSnapshot> snapshots = ReadDeviceSnapshots();
        for (var index = 0; index < snapshots.Count; index++)
        {
            if (string.Equals(snapshots[index].Info.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private int AssignedPlayerIndex()
    {
        if (_selectedDeviceId is not null)
        {
            GamepadDeviceProfile? profile = _profile.GetDeviceProfile(_selectedDeviceId);
            if (profile is not null)
            {
                return Math.Clamp(profile.Player - 1, 0, _profile.Players.Length - 1);
            }

            if (_devicePlayerCombo?.SelectedIndex is >= 0)
            {
                return Math.Clamp(_devicePlayerCombo.SelectedIndex, 0, _profile.Players.Length - 1);
            }

            int liveIndex = LiveDeviceIndex(_selectedDeviceId);
            if (liveIndex >= 0)
            {
                return Math.Clamp(liveIndex, 0, _profile.Players.Length - 1);
            }
        }

        return Math.Clamp(_playerIndex, 0, _profile.Players.Length - 1);
    }

    private IDictionary<string, ControllerButton> CurrentGamepadBindings()
    {
        if (_selectedDeviceId is not null)
        {
            GamepadDeviceProfile? profile = _profile.GetDeviceProfile(_selectedDeviceId);
            if (profile?.Gamepad is { } deviceBindings)
            {
                return deviceBindings;
            }

            int playerIndex = profile is not null
                ? Math.Clamp(profile.Player - 1, 0, _profile.Players.Length - 1)
                : AssignedPlayerIndex();
            return _profile.Players[playerIndex].Gamepad;
        }

        return _profile.Players[Math.Clamp(_playerIndex, 0, _profile.Players.Length - 1)].Gamepad;
    }

    private static Dictionary<string, ControllerButton> CloneBindings(IDictionary<string, ControllerButton> source)
    {
        return new Dictionary<string, ControllerButton>(source, StringComparer.OrdinalIgnoreCase);
    }

    private GamepadDeviceProfile? EnsureDeviceProfile()
    {
        if (_selectedDeviceId is null)
        {
            return null;
        }

        GamepadDeviceProfile? existing = _profile.GetDeviceProfile(_selectedDeviceId);
        if (existing is not null)
        {
            if (existing.Gamepad is null)
            {
                int fallbackPlayer = Math.Clamp(existing.Player - 1, 0, _profile.Players.Length - 1);
                existing.Gamepad = CloneBindings(_profile.Players[fallbackPlayer].Gamepad);
                _profile.SetDeviceProfile(existing);
            }

            return existing;
        }

        DeviceChoice? choice = _deviceChoices.FirstOrDefault(
            item => string.Equals(item.DeviceId, _selectedDeviceId, StringComparison.OrdinalIgnoreCase));
        if (choice is null || string.IsNullOrWhiteSpace(choice.DeviceId))
        {
            return null;
        }

        int playerIndex = AssignedPlayerIndex();
        var created = GamepadDeviceProfile.Create(
            new GamepadDeviceInfo(choice.DeviceId, choice.Backend, choice.DeviceName),
            playerIndex + 1,
            CloneBindings(_profile.Players[playerIndex].Gamepad));
        _profile.SetDeviceProfile(created);
        return created;
    }

    private void RefreshDevicePanel()
    {
        RefreshDevicePanel(ReadDeviceSnapshots());
    }

    private void RefreshDevicesIfChanged()
    {
        if (_gamepadDevices is null || _deviceCombo is null)
        {
            return;
        }

        IReadOnlyList<GamepadDeviceSnapshot> live = ReadDeviceSnapshots();
        var same = live.Count == _liveDeviceInfos.Count;
        for (var index = 0; same && index < live.Count; index++)
        {
            same = live[index].Info.Equals(_liveDeviceInfos[index]);
        }

        if (!same)
        {
            RefreshDevicePanel(live);
        }
    }

    private void RefreshDevicePanel(IReadOnlyList<GamepadDeviceSnapshot> live)
    {
        if (_deviceCombo is null)
        {
            return;
        }

        _liveDeviceInfos.Clear();
        foreach (GamepadDeviceSnapshot snapshot in live)
        {
            _liveDeviceInfos.Add(snapshot.Info);
        }

        string? previous = _selectedDeviceId;
        var choices = new List<DeviceChoice>
        {
            new(null, "Global (all other gamepads)", GamepadBackendKind.Unknown, string.Empty),
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < live.Count; index++)
        {
            GamepadDeviceInfo info = live[index].Info;
            if (!info.IsValid || !seen.Add(info.DeviceId))
            {
                continue;
            }

            GamepadDeviceProfile? profile = _profile.GetDeviceProfile(info.DeviceId);
            int player = profile is not null ? profile.Player : Math.Min(index + 1, _profile.Players.Length);
            var mode = profile?.Gamepad is null ? "global map" : "custom";
            choices.Add(new DeviceChoice(
                info.DeviceId,
                $"{info.DisplayName} [{info.BackendLabel}] · P{player} · {mode}",
                info.Backend,
                info.Name));
        }

        foreach (GamepadDeviceProfile profile in _profile.DeviceProfiles.Values)
        {
            if (string.IsNullOrWhiteSpace(profile.DeviceId) || !seen.Add(profile.DeviceId))
            {
                continue;
            }

            choices.Add(new DeviceChoice(
                profile.DeviceId,
                $"{profile.Name} [{profile.Backend}] · P{profile.Player} · disconnected",
                profile.Backend,
                profile.Name));
        }

        _deviceChoices.Clear();
        _deviceChoices.AddRange(choices);
        _refreshingDevices = true;
        try
        {
            _deviceCombo.ItemsSource = choices;
            DeviceChoice selected = previous is null
                ? choices[0]
                : choices.FirstOrDefault(
                    choice => string.Equals(choice.DeviceId, previous, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
            _deviceCombo.SelectedItem = selected;
            _selectedDeviceId = selected.DeviceId;
        }
        finally
        {
            _refreshingDevices = false;
        }

        UpdateDevicePanelState();
    }

    private void UpdateDevicePanelState()
    {
        if (_devicePlayerCombo is null)
        {
            return;
        }

        bool hasDevice = _selectedDeviceId is not null;
        bool hasProfile = hasDevice && _profile.GetDeviceProfile(_selectedDeviceId) is not null;
        _devicePlayerCombo.IsEnabled = hasDevice && _wizard is null;
        _refreshingDevices = true;
        try
        {
            int playerIndex = hasDevice
                ? _profile.GetDeviceProfile(_selectedDeviceId) is { } profile
                    ? Math.Clamp(profile.Player - 1, 0, _profile.Players.Length - 1)
                    : Math.Max(0, LiveDeviceIndex(_selectedDeviceId))
                : Math.Clamp(_playerIndex, 0, _profile.Players.Length - 1);
            _devicePlayerCombo.SelectedIndex = playerIndex;
        }
        finally
        {
            _refreshingDevices = false;
        }

        if (_removeDeviceButton is not null)
        {
            _removeDeviceButton.IsEnabled = hasProfile;
        }

        if (_deviceStatusText is null)
        {
            return;
        }

        if (_wizard is not null)
        {
            _deviceStatusText.Text = WizardPrompt();
            return;
        }

        if (!hasDevice)
        {
            _deviceStatusText.Text =
                "Select a connected gamepad to map it, or keep Global for the existing per-player bindings.";
            return;
        }

        GamepadDeviceProfile? deviceProfile = _profile.GetDeviceProfile(_selectedDeviceId);
        if (deviceProfile is null)
        {
            _deviceStatusText.Text =
                $"Using global player {AssignedPlayerIndex() + 1} bindings. Edit a mapping or choose Detect and map to create a device profile.";
        }
        else if (deviceProfile.Gamepad is null)
        {
            _deviceStatusText.Text =
                $"Inheriting global player {deviceProfile.Player} bindings. Edit a mapping to create a device override.";
        }
        else
        {
            _deviceStatusText.Text =
                $"Custom mapping assigned to player {deviceProfile.Player}.";
        }
    }

    private void OnDeviceSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingDevices || _deviceCombo?.SelectedItem is not DeviceChoice choice)
        {
            return;
        }

        if (!string.Equals(_selectedDeviceId, choice.DeviceId, StringComparison.OrdinalIgnoreCase)
            && _wizard is not null)
        {
            CancelWizard("Device detection cancelled.");
        }

        _selectedDeviceId = choice.DeviceId;
        UpdateDevicePanelState();
        RefreshGamepadRows();
        UpdatePreview();
    }

    private void OnDevicePlayerChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingDevices || _selectedDeviceId is null || _devicePlayerCombo?.SelectedIndex is not >= 0)
        {
            return;
        }

        DeviceChoice? choice = _deviceChoices.FirstOrDefault(
            item => string.Equals(item.DeviceId, _selectedDeviceId, StringComparison.OrdinalIgnoreCase));
        if (choice is null)
        {
            return;
        }

        int player = _devicePlayerCombo.SelectedIndex + 1;
        GamepadDeviceProfile? profile = _profile.GetDeviceProfile(_selectedDeviceId);
        if (profile is null)
        {
            profile = GamepadDeviceProfile.Create(
                new GamepadDeviceInfo(_selectedDeviceId, choice.Backend, choice.DeviceName),
                player);
            _profile.SetDeviceProfile(profile);
        }
        else
        {
            profile.Player = player;
            _profile.SetDeviceProfile(profile);
        }

        StatusText.Text = $"Assigned {choice.DeviceName} to player {player}.";
        RefreshDevicePanel();
        RefreshGamepadRows();
        UpdatePreview();
    }

    private void OnRemoveDeviceProfile(object? sender, RoutedEventArgs e)
    {
        if (_selectedDeviceId is null)
        {
            return;
        }

        bool removed = _profile.RemoveDeviceProfile(_selectedDeviceId);
        StatusText.Text = removed
            ? "Removed the device mapping profile. The gamepad now uses the global player bindings."
            : "The selected device has no saved mapping profile.";
        RefreshDevicePanel();
        RefreshGamepadRows();
        UpdatePreview();
    }

    private void OnDetectAndMap(object? sender, RoutedEventArgs e)
    {
        if (_wizard is not null)
        {
            CancelWizard("Device detection cancelled.");
            return;
        }

        if (_gamepadDevices is null)
        {
            StatusText.Text = "No live gamepad backend is available.";
            return;
        }

        IReadOnlyList<GamepadDeviceSnapshot> live = ReadDeviceSnapshots();
        if (_selectedDeviceId is null)
        {
            if (live.Count == 0 || !live[0].Info.IsValid)
            {
                StatusText.Text = "No gamepad detected. Connect a controller and try again.";
                return;
            }

            _selectedDeviceId = live[0].Info.DeviceId;
            RefreshDevicePanel(live);
        }

        GamepadDeviceSnapshot? target = FindLiveSnapshot(_selectedDeviceId);
        if (target is null || !target.Value.Info.IsValid)
        {
            StatusText.Text = "The selected gamepad is disconnected. Reconnect it or choose a connected gamepad.";
            return;
        }

        GamepadDeviceInfo info = target.Value.Info;
        GamepadDeviceProfile? existing = _profile.GetDeviceProfile(info.DeviceId);
        int player = existing?.Player
            ?? Math.Clamp(LiveDeviceIndex(info.DeviceId), 0, _profile.Players.Length - 1) + 1;
        IDictionary<string, ControllerButton> initial = existing?.Gamepad
            ?? _profile.Players[Math.Clamp(player - 1, 0, _profile.Players.Length - 1)].Gamepad;
        _wizard = new GamepadDeviceMappingWizard(info, player, initial);
        _wizardDeviceId = info.DeviceId;
        _wizardPrevious = target.Value.State;
        if (_detectButton is not null)
        {
            _detectButton.Content = "Cancel detection";
        }

        if (_skipWizardButton is not null)
        {
            _skipWizardButton.IsVisible = true;
        }

        StatusText.Text = $"Detected {info.DisplayName} ({info.DeviceId}).";
        RefreshDevicePanel();
        UpdateDevicePanelState();
    }

    private void OnWizardSkip(object? sender, RoutedEventArgs e)
    {
        if (_wizard is null)
        {
            return;
        }

        _wizard.Skip();
        if (_wizard.IsComplete)
        {
            CompleteWizard();
        }
        else
        {
            UpdateDevicePanelState();
            StatusText.Text = WizardPrompt();
        }
    }

    private void PollWizard()
    {
        if (_wizard is null || _wizardDeviceId is null || _gamepadDevices is null)
        {
            return;
        }

        GamepadDeviceSnapshot? snapshot = FindLiveSnapshot(_wizardDeviceId);
        if (snapshot is null)
        {
            CancelWizard("The gamepad was disconnected; detection cancelled.");
            return;
        }

        GamepadState current = snapshot.Value.State;
        ControllerButton target = _wizard.CurrentTarget;
        string? captured = _wizard.Capture(
            _wizardPrevious,
            current,
            CurrentDeadZone(),
            CurrentTriggerThreshold(),
            CurrentStickCurve());
        _wizardPrevious = current;
        if (captured is null)
        {
            return;
        }

        StatusText.Text = $"Mapped {captured} to 3DO {target}.";
        if (_wizard.IsComplete)
        {
            CompleteWizard();
        }
        else
        {
            UpdateDevicePanelState();
            StatusText.Text = WizardPrompt();
        }
    }

    private void CompleteWizard()
    {
        if (_wizard is null)
        {
            return;
        }

        GamepadDeviceProfile profile = _wizard.Profile;
        _profile.SetDeviceProfile(profile);
        _selectedDeviceId = profile.DeviceId;
        _wizard = null;
        _wizardDeviceId = null;
        if (_detectButton is not null)
        {
            _detectButton.Content = "Detect and map...";
        }

        if (_skipWizardButton is not null)
        {
            _skipWizardButton.IsVisible = false;
        }

        RefreshDevicePanel();
        RefreshGamepadRows();
        StatusText.Text = $"Saved the detected mapping for {profile.Name} on player {profile.Player}.";
    }

    private void CancelWizard(string message)
    {
        _wizard = null;
        _wizardDeviceId = null;
        if (_detectButton is not null)
        {
            _detectButton.Content = "Detect and map...";
        }

        if (_skipWizardButton is not null)
        {
            _skipWizardButton.IsVisible = false;
        }

        UpdateDevicePanelState();
        StatusText.Text = message;
    }

    private string WizardPrompt()
    {
        return _wizard is null
            ? string.Empty
            : $"Detect and map: press the physical control for 3DO {_wizard.CurrentTarget} ({_wizard.Step + 1}/{_wizard.Targets.Count}).";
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
            _logger.Debug(exception, "Input profile {Name} could not be loaded.", name);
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
            _selectedDeviceId = null;
            _wizard = null;
            _wizardDeviceId = null;
            if (_detectButton is not null)
            {
                _detectButton.Content = "Detect and map...";
            }

            if (_skipWizardButton is not null)
            {
                _skipWizardButton.IsVisible = false;
            }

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
        RefreshDevicePanel();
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
            _logger.Debug(exception, "Input profile {Name} could not be saved.", name);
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
            _logger.Debug(exception, "Input profile {Name} could not be deleted.", name);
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
            _logger.Debug(exception, "Input profile import failed.");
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
            _logger.Debug(exception, "Input profile export failed.");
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

            var key = KeyNames.Normalize(e.Key.ToString());
            _hotkeyEditor.Rebind(hotkey, key);
            _pendingHotkey = null;
            StatusText.Text = ReportHotkeyStatus(
                $"Bound {HotkeyBindingEditor.GetDisplayName(hotkey)} to {KeyNames.DisplayName(key)}.");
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
        var keyName = KeyNames.Normalize(e.Key.ToString());
        _editor.Rebind(button, keyName);
        _pendingButton = null;
        _selectedButton = button;
        StatusText.Text =
            $"Bound player {_playerIndex + 1} {button} to {KeyNames.DisplayName(keyName)}.";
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
        RefreshDevicesIfChanged();
        if (_wizard is not null)
        {
            PollWizard();
        }

        if (_gamepadState is null && _gamepadDevices is null)
        {
            return;
        }

        GamepadState raw;
        if (_selectedDeviceId is not null && _gamepadDevices is not null)
        {
            raw = FindLiveSnapshot(_selectedDeviceId)?.State ?? GamepadState.Empty;
        }
        else if (_gamepadState is not null)
        {
            raw = _gamepadState();
        }
        else
        {
            IReadOnlyList<GamepadDeviceSnapshot> devices = ReadDeviceSnapshots();
            raw = devices.Count > 0 ? devices[0].State : GamepadState.Empty;
        }

        PlayerProfile source = _profile.Players[Math.Clamp(_playerIndex, 0, _profile.Players.Length - 1)];
        var previewProfile = new PlayerProfile
        {
            Name = source.Name,
            Keyboard = source.Keyboard,
            Gamepad = CurrentGamepadBindings(),
        };
        ControllerState state = GamepadMapper.Map(
            previewProfile,
            raw,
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
        if (_selectedDeviceId is null)
        {
            UpdateDevicePanelState();
        }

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
                Text = _editor.GetKey(button) is { } boundKey
                    ? KeyNames.DisplayName(boundKey)
                    : "(unbound)",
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
                    Text = _hotkeyEditor.GetKey(action) is { } boundHotkey
                        ? KeyNames.DisplayName(boundHotkey)
                        : "(unbound)",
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
            IDictionary<string, ControllerButton> bindings = CurrentGamepadBindings();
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
                    SelectedItem = bindings.TryGetValue(name, out ControllerButton button)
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

        IDictionary<string, ControllerButton>? bindings;
        string scope;
        if (_selectedDeviceId is not null)
        {
            GamepadDeviceProfile? deviceProfile = EnsureDeviceProfile();
            if (deviceProfile?.Gamepad is null)
            {
                return;
            }

            bindings = deviceProfile.Gamepad;
            scope = $"{deviceProfile.Name} (player {deviceProfile.Player})";
        }
        else
        {
            PlayerProfile profile = _profile.Players[_playerIndex];
            bindings = profile.Gamepad;
            scope = $"player {_playerIndex + 1}";
        }

        if (combo.SelectedItem is ControllerButton button && button != ControllerButton.None)
        {
            bindings[name] = button;
            StatusText.Text = $"Bound {scope} {name} to {button}.";
            SelectPreview(button);
        }
        else
        {
            bindings.Remove(name);
            StatusText.Text = $"Unbound {scope} {name}.";
            SelectPreview(ControllerButton.None);
        }

        if (_selectedDeviceId is not null)
        {
            UpdateDevicePanelState();
        }
    }

    private ControllerButton CurrentGamepadButton(string name)
    {
        return CurrentGamepadBindings().TryGetValue(name, out ControllerButton button)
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
        if (_selectedDeviceId is not null)
        {
            profile = new PlayerProfile
            {
                Name = profile.Name,
                Keyboard = profile.Keyboard,
                Gamepad = CurrentGamepadBindings(),
            };
        }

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
            parts.Add($"key {KeyNames.DisplayName(key)}");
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
        if (_selectedDeviceId is not null)
        {
            GamepadDeviceProfile? deviceProfile = EnsureDeviceProfile();
            if (deviceProfile?.Gamepad is not null)
            {
                deviceProfile.Gamepad.Clear();
                _profile.SetDeviceProfile(deviceProfile);
                StatusText.Text = $"Cleared every gamepad mapping for {deviceProfile.Name}.";
            }
        }
        else
        {
            _profile.Players[_playerIndex].Gamepad.Clear();
            StatusText.Text = $"Cleared every gamepad mapping for player {_playerIndex + 1}.";
        }

        _gamepadPressed = ControllerButton.None;
        UpdateDevicePanelState();
        RefreshGamepadRows();
        UpdatePreview();
        e.Handled = true;
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        _editor.ResetDefaults();
        var defaults = PlayerProfile.CreateDefault(_playerIndex + 1);
        if (_selectedDeviceId is not null)
        {
            GamepadDeviceProfile? deviceProfile = EnsureDeviceProfile();
            if (deviceProfile is not null)
            {
                deviceProfile.Gamepad = new Dictionary<string, ControllerButton>(
                    defaults.Gamepad,
                    StringComparer.OrdinalIgnoreCase);
                _profile.SetDeviceProfile(deviceProfile);
            }
        }
        else
        {
            _profile.Players[_playerIndex].Gamepad = new Dictionary<string, ControllerButton>(
                defaults.Gamepad,
                StringComparer.OrdinalIgnoreCase);
        }

        _pendingButton = null;
        _pendingHotkey = null;
        _keyboardPressed = ControllerButton.None;
        _gamepadPressed = ControllerButton.None;
        StatusText.Text = _selectedDeviceId is not null
            ? "Restored the default keyboard bindings and default gamepad mapping for the selected device."
            : $"Restored the default keyboard and gamepad bindings for player {_playerIndex + 1}.";
        UpdateDevicePanelState();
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
            _logger.Debug(exception, "Input macro import failed.");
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
            _logger.Debug(exception, "Input macro export failed.");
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

    private sealed record DeviceChoice(
        string? DeviceId,
        string Label,
        GamepadBackendKind Backend,
        string DeviceName)
    {
        public override string ToString() => Label;
    }
}
