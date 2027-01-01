using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Host;
using FiveDo.Host.M2;
using FiveDo.Host.Osd;
using FiveDo.Input;
using FiveDo.M2;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// 3DO M2 sibling-core session lifecycle, input, save-state, and presentation inside
/// the unified main window.
/// </summary>
public partial class MainWindow
{
    private const int M2SlotCount = 10;

    private readonly HashSet<Key> _m2Keys = [];
    private M2Session? _m2Session;
    private M2SessionRunner? _m2Runner;
    private M2FramePresenter? _m2Presenter;
    private DispatcherTimer? _m2StatusTimer;
    private Stopwatch? _m2Clock;
    private string _m2SetName = string.Empty;
    private string _m2DisplayName = string.Empty;
    private string _m2NvramDirectory = string.Empty;
    private int _m2Slot;
    private int _m2GunX;
    private int _m2GunY;
    private int _m2GunXMax = 639;
    private int _m2GunYMax = 239;
    private bool _m2PointerTrigger;
    private bool _m2Paused;
    private byte _m2DefaultDip = 0xFF;
    private long _m2LastFrames;
    private double _m2LastSeconds;

    private bool IsM2Active => _m2Session is not null;

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnOpenM2Async(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(OpenM2Async, "opening a 3DO M2 set", _logger);
    }

    private async Task OpenM2Async()
    {
        if (IsM2Active)
        {
            ShowOsd("A 3DO M2 session is already running.", OsdSeverity.Success);
            return;
        }

        if (_gameSession.IsRunning || _runner?.IsRunning == true)
        {
            await StopEmulationAsync().ConfigureAwait(true);
            if (_gameSession.IsRunning || _runner?.IsRunning == true)
            {
                StatusText.Text = "Stop the current 3DO game before starting 3DO M2.";
                return;
            }
        }

        M2LoadedMedia? media = await M2LaunchWindow.ShowAsync(this).ConfigureAwait(true);
        if (media is null)
        {
            return;
        }

        try
        {
            StartM2Session(media);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            media.Dispose();
            StatusText.Text = $"3DO M2 launch failed: {exception.Message}";
            ShowError("3DO M2 launch failed", exception.Message);
        }
    }

    private async Task OpenM2FromLibraryAsync(GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (IsM2Active)
        {
            ShowOsd("A 3DO M2 session is already running.", OsdSeverity.Success);
            return;
        }

        if (_gameSession.IsRunning || _runner?.IsRunning == true)
        {
            await StopEmulationAsync().ConfigureAwait(true);
            if (_gameSession.IsRunning || _runner?.IsRunning == true)
            {
                StatusText.Text = "Stop the current 3DO game before starting 3DO M2.";
                return;
            }
        }

        try
        {
            M2LoadedMedia media = M2MediaLoader.Load(entry.M2RomZipPath, entry.Path, entry.M2SetName);
            StartM2Session(media);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            StatusText.Text = $"3DO M2 launch failed: {exception.Message}";
            ShowError("3DO M2 launch failed", exception.Message);
        }
    }

    private void StartM2Session(M2LoadedMedia media)
    {
        M2BoardConfig config = media.Board.CreateBoardConfig();
        _m2SetName = media.Board.SetName;
        _m2DisplayName = media.Board.DisplayName;
        _m2DefaultDip = config.DefaultDipSwitches;
        _m2GunXMax = config.GunXMax;
        _m2GunYMax = config.GunYMax;
        _m2GunX = config.GunXMax / 2;
        _m2GunY = config.GunYMax / 2;
        _m2Slot = 0;
        _m2NvramDirectory = M2StoragePaths.ResolveNvramDirectory(_settings, _m2SetName);
        M2NvramImages nvram = M2NvramStore.Load(_m2NvramDirectory);
        _audioController.EnsureInitialized(_settings);
        IAudioSink? live = _audioController.BuildLiveSink();
        IM2AudioSink? m2Audio = live is null ? null : new M2CoreAudioSink(live);
        _m2Presenter = new M2FramePresenter(M2Video);
        _m2Session = new M2Session(media, nvram);
        _m2Runner = new M2SessionRunner(_m2Session, _m2Presenter.Submit, m2Audio, _logger);
        _m2Runner.Faulted += OnM2RunnerFaulted;
        _m2Clock = Stopwatch.StartNew();
        _m2LastFrames = 0;
        _m2LastSeconds = 0;
        _m2Paused = false;
        _m2Keys.Clear();
        _m2PointerTrigger = false;
        ShowM2EmulationView();
        UpdateM2Input();
        _m2Presenter.Start();
        _m2Runner.Start();
        _m2StatusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _m2StatusTimer.Tick += (_, _) => UpdateM2Status();
        _m2StatusTimer.Start();
        SetPlayState(true);
        StatusText.Text = $"3DO M2 running: {_m2DisplayName}.";
        _logger.ForCategory(LogCategory.Host).Information(
            "3DO M2 session started: {Set} ({RomZip}, disc {Disc}).",
            _m2SetName,
            media.RomZipPath,
            media.DiscPath ?? "(none)");
    }

    private void ShowM2EmulationView()
    {
        Title = $"{_m2DisplayName} - 5DO";
        EmulationTitleText.Text = _m2DisplayName;
        EmulationSubtitleText.Text = $"{_m2SetName} (3DO M2)";
        LibraryView.IsVisible = false;
        EmulationView.IsVisible = true;
        Video.IsVisible = false;
        CpuVideo.IsVisible = false;
        VulkanVideo.SetPresentationVisible(false);
        Direct3DVideo.SetPresentationVisible(false);
        VulkanVideo.IsVisible = false;
        Direct3DVideo.IsVisible = false;
        M2Video.IsVisible = true;
        LightgunOverlay.IsVisible = false;
        UpdateSlotText();
        FocusManager.Focus(this);
    }

    private void ToggleM2PlayPause()
    {
        if (!IsM2Active || _m2Runner is null)
        {
            return;
        }

        if (_m2Paused)
        {
            _m2Runner.Resume();
            _m2Paused = false;
            SetPlayState(true);
            StatusText.Text = "3DO M2 resumed.";
        }
        else
        {
            _m2Runner.Pause();
            _m2Paused = true;
            PersistM2Nvram();
            SetPlayState(false);
            StatusText.Text = "3DO M2 paused.";
        }
    }

    private void ResetM2Machine()
    {
        if (_m2Runner is null)
        {
            return;
        }

        _m2Runner.Invoke(static machine => machine.Reset());
        UpdateM2Input();
        StatusText.Text = "3DO M2 reset.";
        ShowOsd("3DO M2 reset.");
    }

    private void SaveM2State()
    {
        if (_m2Runner is null)
        {
            return;
        }

        string path = M2StoragePaths.ResolveStateFile(_settings, _m2SetName, _m2Slot);
        try
        {
            _m2Runner.Invoke(machine => M2StateFile.Save(path, machine, _logger));
            StatusText.Text = $"3DO M2 state saved: slot {_m2Slot + 1}.";
            ShowOsd($"3DO M2 state saved: slot {_m2Slot + 1}", OsdSeverity.Success);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException)
        {
            StatusText.Text = $"3DO M2 state save failed: {exception.Message}";
            ShowOsd($"3DO M2 state save failed: {exception.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "3DO M2 state save failed.",
                exception);
        }
    }

    private void LoadM2State()
    {
        if (_m2Runner is null)
        {
            return;
        }

        string path = M2StoragePaths.ResolveStateFile(_settings, _m2SetName, _m2Slot);
        if (!File.Exists(path))
        {
            StatusText.Text = $"No 3DO M2 state in slot {_m2Slot + 1}.";
            ShowOsd($"No 3DO M2 state in slot {_m2Slot + 1}.", OsdSeverity.Warning);
            return;
        }

        try
        {
            _m2Runner.Invoke(machine => M2StateFile.Load(path, machine));
            UpdateM2Input();
            StatusText.Text = $"3DO M2 state loaded: slot {_m2Slot + 1}.";
            ShowOsd($"3DO M2 state loaded: slot {_m2Slot + 1}", OsdSeverity.Success);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException)
        {
            StatusText.Text = $"3DO M2 state load failed: {exception.Message}";
            ShowOsd($"3DO M2 state load failed: {exception.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "3DO M2 state load failed.",
                exception);
        }
    }

    private void SelectM2Slot(int delta)
    {
        _m2Slot = ((_m2Slot + delta) % M2SlotCount + M2SlotCount) % M2SlotCount;
        UpdateSlotText();
        StatusText.Text = $"Selected 3DO M2 slot {_m2Slot + 1}.";
        ShowOsd($"Selected M2 slot {_m2Slot + 1}");
    }

    private bool CaptureM2Screenshot()
    {
        if (_m2Presenter is null || !_m2Presenter.TryCopyFrame(out byte[] pixels, out int width, out int height))
        {
            StatusText.Text = "No 3DO M2 frame is available yet.";
            return false;
        }

        try
        {
            string path = Path.Combine(
                _settings.ResolveScreenshotDirectory(),
                $"m2-{_m2SetName}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            PngDumper.WriteBgra(pixels, width, height, path);
            StatusText.Text = $"Screenshot saved: {path}";
            ShowOsd($"Screenshot saved: {Path.GetFileName(path)}", OsdSeverity.Success);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Screenshot failed: {exception.Message}";
            ShowOsd($"Screenshot failed: {exception.Message}", OsdSeverity.Warning);
            return false;
        }
    }

    private void PersistM2Nvram()
    {
        if (_m2Runner is null)
        {
            return;
        }

        try
        {
            _m2Runner.Invoke(machine => M2NvramStore.Save(_m2NvramDirectory, machine, _logger));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "3DO M2 NVRAM save failed.",
                exception);
        }
    }

    private void StopM2Core()
    {
        _m2StatusTimer?.Stop();
        _m2StatusTimer = null;
        M2SessionRunner? runner = _m2Runner;
        if (runner is not null)
        {
            runner.Faulted -= OnM2RunnerFaulted;
            _ = runner.StopAndWait();
            if (_m2Session is not null)
            {
                try
                {
                    M2NvramStore.Save(_m2NvramDirectory, _m2Session.Machine, _logger);
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException
                    or InvalidDataException)
                {
                    _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                        "3DO M2 NVRAM save on stop failed.",
                        exception);
                }
            }

            runner.Dispose();
            _m2Runner = null;
        }

        _m2Presenter?.Dispose();
        _m2Presenter = null;
        _m2Session?.Dispose();
        _m2Session = null;
        _m2Clock = null;
        _m2Keys.Clear();
        _m2Paused = false;
        _m2PointerTrigger = false;
        _m2SetName = string.Empty;
        _m2DisplayName = string.Empty;
        M2Video.IsVisible = false;
        LightgunOverlay.IsVisible = false;
        Restore3doVideoSurfaces();
        UpdateSlotText();
        SetPlayState(false);
    }

    private void Restore3doVideoSurfaces()
    {
        bool cpuPresenter = _presentation.CpuRenderer is not null;
        CpuVideo.IsVisible = cpuPresenter && !_presentation.VulkanPresenter && !_presentation.Direct3DPresenter;
        VulkanVideo.IsVisible = _presentation.VulkanPresenter;
        Direct3DVideo.IsVisible = _presentation.Direct3DPresenter;
        Video.IsVisible = _presentation.RendererKind == VideoRendererKind.OpenGl
            && !_presentation.OpenGlDisabled
            && !cpuPresenter;
    }

    private void StopM2AndShowLibrary(bool preserveEscapeSequence = false)
    {
        bool wasActive = IsM2Active;
        StopM2Core();
        if (!wasActive)
        {
            return;
        }

        ShowLibraryView(disarmEscape: !preserveEscapeSequence);
        StatusText.Text = preserveEscapeSequence
            ? "3DO M2 stopped. Press Escape again to close 5DO."
            : "3DO M2 stopped.";
        _logger.ForCategory(LogCategory.Host).Information("3DO M2 session stopped.");
    }

    private void StopM2ForShutdown()
    {
        if (IsM2Active)
        {
            StopM2Core();
        }
    }

    private void OnM2RunnerFaulted(object? sender, EventArgs e)
    {
        _ = sender;
        Exception? fault = _m2Runner?.Fault;
        string message = fault is null ? "3DO M2 core stopped unexpectedly." : $"3DO M2 core faulted: {fault.Message}";
        _logger.ForCategory(LogCategory.Host).Error("{Message}", message);
        Dispatcher.UIThread.Post(() =>
        {
            StatusText.Text = message;
            ShowOsd(message, OsdSeverity.Warning);
            SetPlayState(false);
        });
    }

    private void UpdateM2Status()
    {
        if (_m2Runner is null || _m2Clock is null || _m2Paused)
        {
            return;
        }

        long frames = _m2Runner.Frames;
        double seconds = _m2Clock.Elapsed.TotalSeconds;
        double deltaSeconds = seconds - _m2LastSeconds;
        double fps = deltaSeconds > 0.05 ? (frames - _m2LastFrames) / deltaSeconds : 0;
        _m2LastFrames = frames;
        _m2LastSeconds = seconds;
        StatusText.Text = $"{_m2DisplayName} — {frames} frames ({fps:F1} fps, {_m2Runner.Fields} field periods)";
    }

    private bool HandleM2KeyDown(KeyEventArgs e)
    {
        if (!IsM2Active)
        {
            return false;
        }

        if (_m2Keys.Add(e.Key))
        {
            UpdateM2Input();
        }

        return true;
    }

    private bool HandleM2KeyUp(KeyEventArgs e)
    {
        if (!IsM2Active)
        {
            return false;
        }

        if (_m2Keys.Remove(e.Key))
        {
            UpdateM2Input();
        }

        return true;
    }

    private void HandleM2PointerMoved(PointerEventArgs e, double x, double y)
    {
        _ = e;
        UpdateM2GunPosition(new Point(x, y));
    }

    private void HandleM2PointerPressed(PointerPressedEventArgs e, double x, double y)
    {
        if (!IsM2Active)
        {
            return;
        }

        FocusManager.Focus(this);
        if (e.GetCurrentPoint(VideoSurfaceHost).Properties.IsLeftButtonPressed)
        {
            _m2PointerTrigger = true;
            UpdateM2GunPosition(new Point(x, y));
            UpdateM2Input();
        }
    }

    private void HandleM2PointerReleased()
    {
        if (_m2PointerTrigger)
        {
            _m2PointerTrigger = false;
            UpdateM2Input();
        }
    }

    private void HandleM2PointerExited()
    {
        if (_m2PointerTrigger)
        {
            _m2PointerTrigger = false;
            UpdateM2Input();
        }
    }

    private void UpdateM2GunPosition(Point position)
    {
        double width = Math.Max(1.0, M2Video.Bounds.Width > 0 ? M2Video.Bounds.Width : VideoSurfaceHost.Bounds.Width);
        double height = Math.Max(1.0, M2Video.Bounds.Height > 0 ? M2Video.Bounds.Height : VideoSurfaceHost.Bounds.Height);
        double nx = Math.Clamp(position.X / width, 0.0, 1.0);
        double ny = Math.Clamp(position.Y / height, 0.0, 1.0);
        _m2GunX = Math.Clamp((int)Math.Round(nx * _m2GunXMax), 1, Math.Max(1, _m2GunXMax - 1));
        _m2GunY = Math.Clamp((int)Math.Round(ny * _m2GunYMax), 1, Math.Max(1, _m2GunYMax - 1));
        UpdateM2Input();
    }

    private void UpdateM2Input()
    {
        M2SessionRunner? runner = _m2Runner;
        if (runner is null)
        {
            return;
        }

        GamepadState pad = _gamepad?.GetRawState(0) ?? GamepadState.Empty;
        bool padLeft = pad.Buttons.HasFlag(GamepadButtons.DpadLeft) || pad.LeftStickX <= -0.45f;
        bool padRight = pad.Buttons.HasFlag(GamepadButtons.DpadRight) || pad.LeftStickX >= 0.45f;
        bool padUp = pad.Buttons.HasFlag(GamepadButtons.DpadUp) || pad.LeftStickY >= 0.45f;
        bool padDown = pad.Buttons.HasFlag(GamepadButtons.DpadDown) || pad.LeftStickY <= -0.45f;
        int stickX = IsM2KeyDown(Key.Right) || padRight
            ? 1
            : IsM2KeyDown(Key.Left) || padLeft ? -1 : 0;
        int stickY = IsM2KeyDown(Key.Down) || padDown
            ? 1
            : IsM2KeyDown(Key.Up) || padUp ? -1 : 0;
        ushort buttons = 0;
        if (IsM2KeyDown(Key.Z) || pad.Buttons.HasFlag(GamepadButtons.South))
        {
            buttons |= 1 << 0;
        }

        if (IsM2KeyDown(Key.X) || pad.Buttons.HasFlag(GamepadButtons.East))
        {
            buttons |= 1 << 1;
        }

        if (IsM2KeyDown(Key.C) || pad.Buttons.HasFlag(GamepadButtons.North))
        {
            buttons |= 1 << 2;
        }

        if (IsM2KeyDown(Key.A) || pad.Buttons.HasFlag(GamepadButtons.West))
        {
            buttons |= 1 << 3;
        }

        if (IsM2KeyDown(Key.S) || pad.Buttons.HasFlag(GamepadButtons.LeftShoulder))
        {
            buttons |= 1 << 4;
        }

        if (IsM2KeyDown(Key.D) || pad.Buttons.HasFlag(GamepadButtons.RightShoulder))
        {
            buttons |= 1 << 5;
        }

        bool padFire = pad.LeftTrigger >= 0.5f || pad.RightTrigger >= 0.5f;
        bool fire = IsM2KeyDown(Key.F) || IsM2KeyDown(Key.Space) || _m2PointerTrigger || padFire;
        if (fire)
        {
            buttons |= 1 << 6;
        }

        bool padStart = pad.Buttons.HasFlag(GamepadButtons.Start);
        bool padCoin = pad.Buttons.HasFlag(GamepadButtons.Select);
        bool padAimUp = pad.Buttons.HasFlag(GamepadButtons.LeftStick) || pad.RightStickY >= 0.5f;
        bool padReload = pad.Buttons.HasFlag(GamepadButtons.RightStick) || pad.RightStickY <= -0.5f;
        var input = new M2InputState
        {
            DipSwitches = _m2DefaultDip,
            Service = IsM2KeyDown(Key.D6),
            Service2 = IsM2KeyDown(Key.D7),
            Service3 = IsM2KeyDown(Key.D8),
            CoinMask = (byte)(IsM2KeyDown(Key.D5) || padCoin ? 0x01 : 0x00),
            StartMask = (byte)(IsM2KeyDown(Key.D1)
                || IsM2KeyDown(Key.Enter)
                || IsM2KeyDown(Key.NumPad1)
                || padStart
                    ? 0x01
                    : 0x00),
            Player1 = new M2PlayerInput
            {
                StickX = (sbyte)stickX,
                StickY = (sbyte)stickY,
                Buttons = buttons,
                GunX = (ushort)_m2GunX,
                GunY = (ushort)_m2GunY,
                Trigger = fire,
                Reload = IsM2KeyDown(Key.E) || padReload,
                AimUp = IsM2KeyDown(Key.Q) || padAimUp,
            },
        };
        runner.SetInput(input);
    }

    private bool IsM2KeyDown(Key key) => _m2Keys.Contains(key);
}
