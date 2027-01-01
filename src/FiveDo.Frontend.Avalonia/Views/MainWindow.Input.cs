using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Host.Osd;
using FiveDo.Host.Presentation;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Keyboard, pointer, gamepad navigation, hotkeys, and runtime input controls.
/// </summary>
public partial class MainWindow
{
    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnVideoPointerMoved(object? sender, PointerEventArgs e)
    {
        _ = sender;
        if (_quickMenuOpen)
        {
            return;
        }

        if (IsM2Active)
        {
            Point m2Position = e.GetPosition(VideoSurfaceHost);
            HandleM2PointerMoved(e, m2Position.X, m2Position.Y);
            return;
        }

        UpdatePointerState(e.GetPosition(VideoSurfaceHost));
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnVideoPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _ = sender;
        if (_quickMenuOpen)
        {
            return;
        }

        if (IsM2Active)
        {
            Point m2Position = e.GetPosition(VideoSurfaceHost);
            HandleM2PointerPressed(e, m2Position.X, m2Position.Y);
            e.Handled = true;
            return;
        }

        // Clicking the game view restores keyboard focus after using the library or
        // another window, so hotkeys and pad bindings keep working alongside the mouse.
        FocusManager.Focus(this);
        PointerPointProperties properties = e.GetCurrentPoint(VideoSurfaceHost).Properties;
        _inputController.SetPointerButtons(
            properties.IsLeftButtonPressed,
            properties.IsMiddleButtonPressed,
            properties.IsRightButtonPressed);
        UpdatePointerState(e.GetPosition(VideoSurfaceHost));
        e.Handled = true;
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnVideoPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _ = sender;
        if (_quickMenuOpen)
        {
            return;
        }

        if (IsM2Active)
        {
            HandleM2PointerReleased();
            e.Handled = true;
            return;
        }

        PointerPointProperties properties = e.GetCurrentPoint(VideoSurfaceHost).Properties;
        _inputController.SetPointerButtons(
            properties.IsLeftButtonPressed,
            properties.IsMiddleButtonPressed,
            properties.IsRightButtonPressed);
        UpdatePointerState(e.GetPosition(VideoSurfaceHost));
        e.Handled = true;
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnVideoPointerExited(object? sender, PointerEventArgs e)
    {
        _ = e;
        _ = sender;
        if (IsM2Active)
        {
            HandleM2PointerExited();
            return;
        }

        _inputController.ClearPointerState();
        for (var port = 0; port < PbusEncoder.MaxPorts; port++)
        {
            if (_input.Devices.GetDevice(port) == InputDeviceType.Lightgun)
            {
                _input.Devices.SetLightgun(
                    port,
                    _input.Devices.GetLightgun(port) with { Trigger = false, Reload = false, OffScreen = true });
            }
            else if (_input.Devices.GetDevice(port) == InputDeviceType.ArcadeLightgun)
            {
                _input.Devices.SetArcadeLightgun(
                    port,
                    _input.Devices.GetArcadeLightgun(port) with { Trigger = false, Holster = false, OffScreen = true });
            }
            else if (_input.Devices.GetDevice(port) == InputDeviceType.Mouse)
            {
                _input.Devices.SetMouse(port, _input.Devices.GetMouse(port) with { DeltaX = 0, DeltaY = 0 });
            }
        }

        LightgunOverlay.IsVisible = false;
    }

    private void UpdatePointerState(Point position)
    {
        double width = VideoSurfaceHost.Bounds.Width;
        double height = VideoSurfaceHost.Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        PresentationFrameInfo presentation = _presentation.Frames.CurrentInfo;
        bool usePresentation = presentation.IsCropped
            && presentation.SourceWidth > 0
            && presentation.SourceHeight > 0;
        int frameWidth = (usePresentation ? presentation.SourceWidth : _machine?.Frame.SourceWidth)
            ?? (presentation.SourceWidth > 0 ? presentation.SourceWidth : EmulatorConstants.VideoWidth);
        int frameHeight = (usePresentation ? presentation.SourceHeight : _machine?.Frame.SourceHeight)
            ?? (presentation.SourceHeight > 0 ? presentation.SourceHeight : EmulatorConstants.VideoHeight);
        if (frameWidth <= 0)
        {
            frameWidth = EmulatorConstants.VideoWidth;
        }

        if (frameHeight <= 0)
        {
            frameHeight = EmulatorConstants.VideoHeight;
        }

        RendererSettings rendererSettings = _settings.ToRendererSettings(_gameId);
        double pixelAspect = usePresentation
            ? presentation.PixelAspect
            : _machine?.Frame.PixelAspect
                ?? (presentation.SourceWidth > 0 ? presentation.PixelAspect : 1.0);
        ViewportRect viewport = ViewportCalculator.Compute(
            frameWidth,
            frameHeight,
            Math.Max(1, (int)Math.Round(width)),
            Math.Max(1, (int)Math.Round(height)),
            rendererSettings,
            pixelAspect);
        double normalizedX = viewport.Width > 0
            ? Math.Clamp((position.X - viewport.X) / viewport.Width, 0.0, 1.0)
            : 0.0;
        double normalizedY = viewport.Height > 0
            ? Math.Clamp((position.Y - viewport.Y) / viewport.Height, 0.0, 1.0)
            : 0.0;
        (int screenX, int screenY) = _settings.MapPointer(
            normalizedX,
            normalizedY,
            frameWidth,
            frameHeight);
        var deltaX = 0;
        var deltaY = 0;
        if (_inputController.LastPointerPosition is { } last)
        {
            double scaleX = viewport.Width > 0 ? (double)frameWidth / viewport.Width : 1.0;
            double scaleY = viewport.Height > 0 ? (double)frameHeight / viewport.Height : 1.0;
            deltaX = (int)Math.Round((position.X - last.X) * scaleX * _settings.PointerScale);
            deltaY = (int)Math.Round((position.Y - last.Y) * scaleY * _settings.PointerScale);
        }

        _inputController.SetLastPointerPosition(position);
        bool pointerLeft = _inputController.PointerLeftDown;
        bool pointerMiddle = _inputController.PointerMiddleDown;
        bool pointerRight = _inputController.PointerRightDown;
        var lightgunVisible = false;
        for (var port = 0; port < PbusEncoder.MaxPorts; port++)
        {
            if (!_settings.RoutesPointerTo(port + 1))
            {
                continue;
            }

            switch (_input.Devices.GetDevice(port))
            {
                case InputDeviceType.Mouse:
                    MouseState mouse = _input.Devices.GetMouse(port);
                    _input.Devices.SetMouse(
                        port,
                        new MouseState(
                            mouse.DeltaX + deltaX,
                            mouse.DeltaY + deltaY,
                            pointerLeft,
                            pointerMiddle,
                            pointerRight,
                            false));
                    break;
                case InputDeviceType.Lightgun:
                    _input.Devices.SetLightgun(
                        port,
                        new LightgunState(
                            screenX,
                            screenY,
                            pointerLeft,
                            pointerRight,
                            pointerMiddle,
                            OffScreen: false));
                    lightgunVisible = true;
                    break;
                case InputDeviceType.ArcadeLightgun:
                    _input.Devices.SetArcadeLightgun(
                        port,
                        new ArcadeLightgunState(
                            screenX,
                            screenY,
                            Trigger: pointerLeft,
                            Service: false,
                            Coins: pointerRight,
                            Start: pointerMiddle,
                            Holster: false,
                            OffScreen: false));
                    lightgunVisible = true;
                    break;
                case InputDeviceType.OrbatakTrackball:
                    OrbatakTrackballState trackball = _input.Devices.GetTrackball(port);
                    _input.Devices.SetTrackball(
                        port,
                        new OrbatakTrackballState(
                            trackball.DeltaX + Math.Clamp(deltaX, -24, 24),
                            trackball.DeltaY + Math.Clamp(deltaY, -24, 24)));
                    break;
            }
        }

        if (lightgunVisible && !_settings.HideLightgunCrosshair)
        {
            LightgunOverlay.IsVisible = true;
            Canvas.SetLeft(LightgunDot, position.X - 3);
            Canvas.SetTop(LightgunDot, position.Y - 3);
            LightgunHorizontal.StartPoint = new Point(position.X - 8, position.Y);
            LightgunHorizontal.EndPoint = new Point(position.X + 8, position.Y);
            LightgunVertical.StartPoint = new Point(position.X, position.Y - 8);
            LightgunVertical.EndPoint = new Point(position.X, position.Y + 8);
        }
        else
        {
            LightgunOverlay.IsVisible = false;
        }

    }

    private void OnPreviewKeyDownForFullscreen(object? sender, KeyEventArgs e)
    {
        // Tunnel Alt+Enter before the menu bar or a focused control can consume Alt.
        if (IsFullscreenShortcut(e.Key, e.KeyModifiers))
        {
            ToggleFullscreen();
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Alt+Enter is the standard windowed/fullscreen toggle and works from the
        // library, the game view, and the quick menu. Handle it before the quick-menu
        // Enter routing or the emulated pad bindings.
        if (IsFullscreenShortcut(e.Key, e.KeyModifiers))
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }

        ResolvedHotkey resolvedKey = InputController.ResolveKey(_inputProfile, e.Key);
        var keyName = resolvedKey.KeyName;
        HotkeyAction hotkey = resolvedKey.Action;

        if (_quickMenuOpen)
        {
            if (hotkey == HotkeyAction.QuickMenu || e.Key == Key.Escape)
            {
                CloseQuickMenu();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Up)
            {
                MoveQuickMenuFocus(-1);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Down)
            {
                MoveQuickMenuFocus(1);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Home)
            {
                _quickMenuButtons[0].Focus();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.End)
            {
                _quickMenuButtons[^1].Focus();
                e.Handled = true;
                return;
            }

            // Let the focused button handle Enter, Space, and Tab. Never feed a
            // quick-menu keystroke to the emulated pad.
            base.OnKeyDown(e);
            return;
        }

        // Fullscreen works from the library and game views. F11 toggles it, while
        // Escape leaves fullscreen and pauses a running game on the same press.
        if (hotkey == HotkeyAction.Fullscreen)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }

        bool leavingFullscreen = e.Key == Key.Escape && WindowState == WindowState.FullScreen;
        if (leavingFullscreen)
        {
            ToggleFullscreen();
        }

        // Escape pauses on the first press, stops the game and opens the library on the
        // second, and closes 5DO on the third. This runs before the configurable Pause
        // hotkey so Escape cannot resume the game.
        if (e.Key == Key.Escape && HandleEscape())
        {
            e.Handled = true;
            return;
        }

        if (leavingFullscreen)
        {
            e.Handled = true;
            return;
        }

        // Do not feed browser keystrokes to the emulated pad.
        if (LibraryView.IsVisible || FocusManager.GetFocusedElement() is TextBox)
        {
            base.OnKeyDown(e);
            return;
        }

        if (IsM2Active)
        {
            _ = HandleM2KeyDown(e);
            e.Handled = true;
            return;
        }

        // Shift+F9 is a frame-by-frame rewind companion to F9 frame advance.
        if (e.Key == Key.F9 && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            RewindFrames(1);
            e.Handled = true;
            return;
        }

        if (!_inputController.AcceptToggleHotkey(hotkey, e.Key))
        {
            // Ignore auto-repeat while the key is held; these actions toggle state.
            e.Handled = true;
            return;
        }

        if (hotkey != HotkeyAction.None)
        {
            HandleHotkey(hotkey);
            e.Handled = true;
            return;
        }

        if (_input.Keyboard.SetKey(keyName, pressed: true))
        {
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void PumpGamepadHotkeys()
    {
        if (_gamepad is null || _shuttingDown)
        {
            return;
        }

        if (!_gameSession.IsRunning)
        {
            // The core thread owns polling while a session is running. When paused or
            // stopped, the UI timer keeps the raw gamepad state and hotkey edges fresh.
            _gamepad.Poll();
        }

        if (IsM2Active)
        {
            UpdateM2Input();
            return;
        }

        if (!ShouldUseDesktopGamepadNavigation())
        {
            ProcessGamepadHotkeys();
            return;
        }

        // Desktop focus must not trigger save/load/fast-forward hotkeys. Drain the
        // edges published by the core thread while a dialog or the library is active.
        DrainGamepadHotkeyEdges();
        ProcessDesktopGamepadNavigation();
    }

    private bool ShouldUseDesktopGamepadNavigation()
    {
        Window? active = _machine is not null && !_quickMenuOpen && !LibraryView.IsVisible
            ? GetActiveDesktopWindow()
            : null;
        return InputController.ShouldUseDesktopGamepadNavigation(
            _machine is not null,
            _quickMenuOpen,
            LibraryView.IsVisible,
            active is not null && !ReferenceEquals(active, this));
    }

    private static Window? GetActiveDesktopWindow()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return null;
        }

        foreach (Window window in desktop.Windows)
        {
            if (window.IsActive)
            {
                return window;
            }
        }

        return null;
    }

    private void DrainGamepadHotkeyEdges()
    {
        _ = _gamepad?.ConsumeGamepadHotkeyPresses();
        _ = _gamepad?.ConsumeGamepadHotkeyReleases();
        _ = _gamepad?.ConsumeQuickMenuToggle();
    }

    private void ProcessDesktopGamepadNavigation()
    {
        if (_gamepad is null)
        {
            return;
        }

        Window active = GetActiveDesktopWindow() ?? this;
        DesktopGamepadAction action = _inputController.UpdateDesktopGamepad(
            _gamepad.GetRawState(0),
            Environment.TickCount64);
        if (action == DesktopGamepadAction.None)
        {
            return;
        }

        if (InputController.ShouldHandleQuickMenuGamepadAction(
                _quickMenuOpen,
                ReferenceEquals(active, this)))
        {
            HandleQuickMenuGamepadAction(action);
            return;
        }

        switch (action)
        {
            case DesktopGamepadAction.Up:
                MoveDesktopFocus(active, Key.Up, NavigationDirection.Up);
                break;
            case DesktopGamepadAction.Down:
                MoveDesktopFocus(active, Key.Down, NavigationDirection.Down);
                break;
            case DesktopGamepadAction.Left:
                MoveDesktopFocus(active, Key.Left, NavigationDirection.Left);
                break;
            case DesktopGamepadAction.Right:
                MoveDesktopFocus(active, Key.Right, NavigationDirection.Right);
                break;
            case DesktopGamepadAction.Accept:
                AcceptDesktopFocus(active);
                break;
            case DesktopGamepadAction.Cancel:
                CancelDesktopSurface(active);
                break;
            case DesktopGamepadAction.Menu:
                OpenDesktopMenu(active);
                break;
        }
    }

    private void HandleQuickMenuGamepadAction(DesktopGamepadAction action)
    {
        switch (action)
        {
            case DesktopGamepadAction.Up:
                MoveQuickMenuFocus(-1);
                break;
            case DesktopGamepadAction.Down:
                MoveQuickMenuFocus(1);
                break;
            case DesktopGamepadAction.Accept:
                AcceptDesktopFocus(this);
                break;
            case DesktopGamepadAction.Cancel:
            case DesktopGamepadAction.Menu:
                CloseQuickMenu();
                break;
        }
    }

    private static void MoveDesktopFocus(Window window, Key key, NavigationDirection direction)
    {
        IFocusManager focus = window.FocusManager;
        IInputElement? focused = focus.GetFocusedElement();
        if (focused is InputElement input && SendDesktopKey(input, key))
        {
            return;
        }

        if (!focus.TryMoveFocus(direction))
        {
            FocusFirstDesktopControl(window);
        }
    }

    private static void AcceptDesktopFocus(Window window)
    {
        IFocusManager focus = window.FocusManager;
        IInputElement? focused = focus.GetFocusedElement();
        if (focused is InputElement input && SendDesktopKey(input, Key.Enter))
        {
            return;
        }

        if (focused is Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
            return;
        }

        FocusFirstDesktopControl(window);
    }

    private static void CancelDesktopSurface(Window window)
    {
        IFocusManager focus = window.FocusManager;
        IInputElement? focused = focus.GetFocusedElement();
        if (focused is TextBox && window is MainWindow { LibraryView.IsVisible: true } main)
        {
            main.FocusLibraryForController();
            return;
        }

        if (focused is InputElement input && SendDesktopKey(input, Key.Escape))
        {
            return;
        }

        if (SendDesktopKey(window, Key.Escape))
        {
            return;
        }

        Button? cancel = window
            .GetVisualDescendants()
            .OfType<Button>()
            .FirstOrDefault(button => button.IsCancel);
        cancel?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, cancel));
    }

    private void FocusLibraryForController()
    {
        Control target = InputController.ResolveLibraryFocusTarget(
            GridLibraryList.IsVisible,
            ListLibraryList.IsVisible,
            CoverlessListLibraryList.IsVisible) switch
        {
            LibraryFocusTarget.Grid => GridLibraryList,
            LibraryFocusTarget.List => ListLibraryList,
            LibraryFocusTarget.CoverlessList => CoverlessListLibraryList,
            _ => SearchBox,
        };
        _ = FocusManager.Focus(target, NavigationMethod.Directional);
    }

    private static void OpenDesktopMenu(Window window)
    {
        if (window is MainWindow main)
        {
            _ = main.FocusManager.Focus(main.MainMenu, NavigationMethod.Directional);
            main.MainMenu.Open();
            return;
        }

        FocusFirstDesktopControl(window);
    }

    private static void FocusFirstDesktopControl(Window window)
    {
        if (window is MainWindow { LibraryView.IsVisible: true } main)
        {
            main.FocusLibraryForController();
            return;
        }

        IFocusManager focus = window.FocusManager;
        IInputElement? first = focus.FindFirstFocusableElement();
        if (first is not null)
        {
            _ = focus.Focus(first, NavigationMethod.Directional);
        }
    }

    private static bool SendDesktopKey(InputElement target, Key key)
    {
        var args = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            Source = target,
        };
        target.RaiseEvent(args);
        return args.Handled;
    }

    private void ProcessGamepadHotkeys()
    {
        if (_gamepad is null || _machine is null || _shuttingDown)
        {
            return;
        }

        int presses = _gamepad.ConsumeGamepadHotkeyPresses();
        if (presses != 0 && _inputProfile.GamepadRumbleEnabled && _gamepad.IsRumbleSupported)
        {
            _gamepad.PulseRumble(0.35f, 120);
        }

        for (var value = 1; value < 32; value++)
        {
            if ((presses & (1 << value)) != 0)
            {
                HandleHotkey((HotkeyAction)value);
            }
        }

        int releases = _gamepad.ConsumeGamepadHotkeyReleases();
        if ((releases & (1 << (int)HotkeyAction.FastForward)) != 0)
        {
            StopFastForward();
        }
    }

    private void HandleHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.SaveState:
                SaveStateToCurrentSlot();
                break;
            case HotkeyAction.LoadState:
                LoadStateFromCurrentSlot();
                break;
            case HotkeyAction.Screenshot:
                CaptureScreenshot();
                break;
            case HotkeyAction.Fullscreen:
                ToggleFullscreen();
                break;
            case HotkeyAction.Pause:
                TogglePlayPause();
                break;
            case HotkeyAction.Reset:
                ResetMachine();
                break;
            case HotkeyAction.SlotPrevious:
                SelectPreviousSlot();
                break;
            case HotkeyAction.SlotNext:
                SelectNextSlot();
                break;
            case HotkeyAction.FrameAdvance:
                AdvanceFrame();
                break;
            case HotkeyAction.Rewind:
                RewindSeconds(1);
                break;
            case HotkeyAction.FastForward:
                StartFastForward();
                break;
            case HotkeyAction.ToggleFastForward:
                ToggleFastForward();
                break;
            case HotkeyAction.SlowMotion:
                CycleSlowMotion();
                break;
            case HotkeyAction.ToggleGamegun:
                ToggleGamegun();
                break;
            case HotkeyAction.QuickMenu:
                ToggleQuickMenu();
                break;
            case HotkeyAction.SwapDisc:
                AsyncEvent.Run(SwapDiscAsync, "swapping discs");
                break;
            case HotkeyAction.ToggleInputDisplay:
                ToggleInputDisplay();
                break;
        }
    }

    private void AdvanceFrame()
    {
        if (IsHardcoreBlocked("Frame advance"))
        {
            return;
        }

        if (_machine is null || _runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before advancing a frame.";
            return;
        }

        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
        }

        _runner.StepFrame();
        ResetFrameInterpolation();
        StatusText.Text = $"Advanced to frame {_machine.FramesExecuted}.";
    }

    private void RewindSeconds(int seconds)
    {
        RewindFrames(seconds * 60);
    }

    private void RewindFrames(int frames)
    {
        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Rewind is disabled in RetroAchievements hardcore mode.";
            ShowOsd("Rewind is disabled in RetroAchievements hardcore mode.", OsdSeverity.Warning);
            return;
        }

        if (_machine is null || _runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before rewinding.";
            ShowOsd("Boot a disc before rewinding.", OsdSeverity.Warning);
            return;
        }

        CancelFastForward();
        if (_runner.RunAhead > 0)
        {
            StatusText.Text = "Rewind is unavailable while run-ahead is active.";
            ShowOsd("Rewind is unavailable while run-ahead is active.", OsdSeverity.Warning);
            return;
        }

        if (_capture.IsMp4Recording)
        {
            StopMp4Recording();
            ShowOsd("MP4 recording stopped for rewind.", OsdSeverity.Warning);
        }

        if (_runner.Rewind(frames))
        {
            _capture.InputRecorder?.ResetTimeline(_machine.FramesExecuted);
            _runner.Invoke(() => _achievements?.ResetRuntime());
            ResetFrameInterpolation();
            StatusText.Text = $"Rewound to frame {_machine.FramesExecuted}.";
            ShowOsd($"Rewound to frame {_machine.FramesExecuted}");
        }
        else
        {
            StatusText.Text = "No rewind history is available yet.";
            ShowOsd("No rewind history is available yet.", OsdSeverity.Warning);
        }
    }

    private void StartFastForward()
    {
        if (_inputController.IsFastForwardHeld)
        {
            return;
        }

        if (_runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before fast-forwarding.";
            return;
        }

        _inputController.MarkFastForwardHeld();
        if (_capture.IsMp4Recording)
        {
            StopMp4Recording();
            ShowOsd("MP4 recording stopped for fast-forward.", OsdSeverity.Warning);
        }

        if (_runner.SlowMotionFactor != 1)
        {
            _runner.SlowMotionFactor = 1;
            UpdateSlowMotionUi();
        }

        try
        {
            _runner.SpeedMultiplier = _settings.ResolveFastForwardMultiplier();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "Fast-forward multiplier in settings is invalid; using 4x.");
            _runner.SpeedMultiplier = 4;
        }

        if (FastForwardMenuItem is not null)
        {
            FastForwardMenuItem.IsChecked = true;
        }

        StatusText.Text = $"Fast-forward {_runner.SpeedMultiplier}x.";
        bool stretchedAudio = _audioController.IsTimeStretchActive
            && _runner.SpeedMultiplier <= _audioController.TimeStretchMaxSpeed;
        ShowOsd(stretchedAudio
            ? $"Fast-forward {_runner.SpeedMultiplier}x · audio time-stretched"
            : $"Fast-forward {_runner.SpeedMultiplier}x · audio muted");
    }

    private void ToggleFastForward()
    {
        if (_inputController.IsFastForwardHeld)
        {
            StopFastForward();
        }
        else
        {
            StartFastForward();
        }
    }

    private void ToggleGamegun()
    {
        if (_machine is null)
        {
            StatusText.Text = "Boot a disc before connecting a Gamegun.";
            ShowOsd("Boot a disc before connecting a Gamegun.", OsdSeverity.Warning);
            return;
        }

        int port = Math.Clamp(_gamegunPort, 0, PbusEncoder.MaxPorts - 1);
        InputDeviceType current = _input.Devices.GetDevice(port);
        if (current is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun)
        {
            _gamegunDevice = current;
            _input.Devices.SetDevice(port, InputDeviceType.Joypad);
            StatusText.Text = $"Gamegun disconnected from port {port + 1}.";
            _logger.ForCategory(LogCategory.Input).Information(
                "Gamegun disconnected from port {Port}.",
                port + 1);
            ShowOsd(
                $"Gamegun disconnected from port {port + 1}. Keyboard and gamepad remain active.");
        }
        else
        {
            _input.SetDevice(port, _gamegunDevice);
            StatusText.Text = $"Gamegun connected on port {port + 1}.";
            _logger.ForCategory(LogCategory.Input).Information(
                "Gamegun connected on port {Port}.",
                port + 1);
            ShowOsd(
                $"Gamegun connected on port {port + 1}. Move the mouse to aim; left click fires, right click is the option button.");
        }

        UpdateQuickMenuState();
    }

    private void StopFastForward()
    {
        CancelFastForward();
        if (_gameSession.IsRunning)
        {
            StatusText.Text = "Emulation running.";
            ShowOsd("Fast-forward off.");
        }
    }

    private void CancelFastForward()
    {
        _inputController.ClearFastForwardHeld();
        if (FastForwardMenuItem is not null)
        {
            FastForwardMenuItem.IsChecked = false;
        }

        if (_runner is not null)
        {
            _runner.SpeedMultiplier = 1;
        }
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        _inputController.ReleaseToggleKey(e.Key);
        if (_quickMenuOpen)
        {
            base.OnKeyUp(e);
            return;
        }

        if (LibraryView.IsVisible || FocusManager.GetFocusedElement() is TextBox)
        {
            CancelFastForward();
            base.OnKeyUp(e);
            return;
        }

        if (IsM2Active)
        {
            _ = HandleM2KeyUp(e);
            e.Handled = true;
            return;
        }

        ResolvedHotkey resolvedKey = InputController.ResolveKey(_inputProfile, e.Key);
        var keyName = resolvedKey.KeyName;
        HotkeyAction hotkey = resolvedKey.Action;
        if (hotkey == HotkeyAction.FastForward)
        {
            StopFastForward();
            e.Handled = true;
            return;
        }

        if (_input.Keyboard.SetKey(keyName, pressed: false))
        {
            e.Handled = true;
        }

        base.OnKeyUp(e);
    }
}
