using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Frontend.Avalonia.Audio;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Host;
using FiveDo.Host.M2;
using FiveDo.M2;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Modeless 3DO M2 game window: presents raw M2 frames, routes keyboard/light-gun input,
/// and runs the M2 sibling core on its own real-time thread.
/// </summary>
internal sealed class M2Window : Window
{
    private readonly M2LoadedMedia _media;
    private readonly IAppLogger _logger;
    private readonly M2Session _session;
    private readonly M2SessionRunner _runner;
    private readonly AudioOutputController _audioController;
    private readonly M2FramePresenter _presenter;
    private readonly Image _image;
    private readonly TextBlock _stats;
    private readonly Button _pauseButton;
    private readonly DispatcherTimer _statusTimer;
    private readonly Stopwatch _statsClock = Stopwatch.StartNew();
    private readonly HashSet<Key> _keys = [];
    private readonly string _nvramDirectory;
    private readonly string _statePath;
    private string? _notice;
    private long _noticeUntil;
    private readonly byte _defaultDip;
    private readonly int _gunXMax;
    private readonly int _gunYMax;
    private int _gunX;
    private int _gunY;
    private bool _pointerTrigger;
    private bool _paused;
    private bool _closing;
    private long _lastFrames;
    private long _lastFields;
    private double _lastStatsSeconds;

    /// <summary>Creates an M2 game window for loaded media.</summary>
    /// <param name="media">Loaded M2 media (ownership transfers to the window).</param>
    /// <param name="settings">Application settings used for audio output.</param>
    /// <param name="logger">Optional logger.</param>
    public M2Window(M2LoadedMedia media, AppSettings settings, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(media);
        ArgumentNullException.ThrowIfNull(settings);
        _media = media;
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        M2BoardConfig config = media.Board.CreateBoardConfig();
        _defaultDip = config.DefaultDipSwitches;
        _gunXMax = config.GunXMax;
        _gunYMax = config.GunYMax;
        _gunX = config.GunXMax / 2;
        _gunY = config.GunYMax / 2;

        Title = $"5DO 3DO M2 — {media.Board.DisplayName}";
        Width = 900;
        Height = 620;
        MinWidth = 640;
        MinHeight = 480;
        Background = Brushes.Black;

        _image = new Image
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _image.PointerMoved += OnImagePointerMoved;
        _image.PointerPressed += OnImagePointerPressed;
        _image.PointerReleased += OnImagePointerReleased;
        _image.PointerExited += OnImagePointerExited;

        string mediaLabel = media.DiscPath is null
            ? Path.GetFileName(media.RomZipPath)
            : $"{Path.GetFileName(media.RomZipPath)} + {Path.GetFileName(media.DiscPath)}";
        ToolTip.SetTip(this, $"{media.RomZipPath}{Environment.NewLine}{media.DiscPath ?? "(no disc image)"}");
        _stats = new TextBlock
        {
            Text = $"Starting 3DO M2 core ({mediaLabel})...",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            Opacity = 0.85,
        };
        _pauseButton = new Button { Content = "Pause" };
        _pauseButton.Click += (_, _) => TogglePause();
        var resetButton = new Button { Content = "Reset" };
        resetButton.Click += (_, _) => ResetMachine();
        var saveStateButton = new Button { Content = "Save State" };
        saveStateButton.Click += (_, _) => SaveState();
        var loadStateButton = new Button { Content = "Load State" };
        loadStateButton.Click += (_, _) => LoadState();
        var closeButton = new Button { Content = "Close" };
        closeButton.Click += (_, _) => Close();
        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(8),
        };
        toolbar.Children.Add(_pauseButton);
        toolbar.Children.Add(resetButton);
        toolbar.Children.Add(saveStateButton);
        toolbar.Children.Add(loadStateButton);
        toolbar.Children.Add(closeButton);
        toolbar.Children.Add(_stats);

        var help = new TextBlock
        {
            Text = "Arrows: move  |  Z/X/C/A/S/D: A-F buttons  |  5: coin  |  1/Enter: start  |  "
                + "6/7/8: service 1-3  |  F/Space/click: fire  |  Q: AimUp  |  E: Reload  |  Mouse: light gun  |  Esc: close",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(10, 6),
            Opacity = 0.75,
            FontSize = 12,
        };

        var imageBorder = new Border
        {
            Background = Brushes.Black,
            Child = _image,
        };
        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
        };
        Grid.SetRow(toolbar, 0);
        Grid.SetRow(imageBorder, 1);
        Grid.SetRow(help, 2);
        grid.Children.Add(toolbar);
        grid.Children.Add(imageBorder);
        grid.Children.Add(help);
        Content = grid;

        _presenter = new M2FramePresenter(_image);
        _audioController = new AudioOutputController(
            _logger,
            settings,
            action => Dispatcher.UIThread.Post(action),
            (_, _) => { });
        _audioController.EnsureInitialized(settings);
        IAudioSink? live = _audioController.BuildLiveSink();
        IM2AudioSink? m2Audio = live is null ? null : new M2CoreAudioSink(live);
        _nvramDirectory = M2StoragePaths.ResolveNvramDirectory(settings, media.Board.SetName);
        _statePath = M2StoragePaths.ResolveStateFile(settings, media.Board.SetName);
        M2NvramImages nvram = M2NvramStore.Load(_nvramDirectory);
        _session = new M2Session(media, nvram);
        _runner = new M2SessionRunner(_session, _presenter.Submit, m2Audio, _logger);
        _runner.Faulted += OnRunnerFaulted;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _statusTimer.Tick += (_, _) => UpdateStats();

        KeyDown += OnM2KeyDown;
        KeyUp += OnM2KeyUp;
        Opened += OnOpened;
        Closed += (_, _) => Cleanup();
        UpdateInput();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        Focus();
        _presenter.Start();
        _statusTimer.Start();
        _runner.Start();
    }

    private void TogglePause()
    {
        if (_closing || !_runner.IsRunning && !_runner.IsPaused)
        {
            return;
        }

        _paused = !_paused;
        if (_paused)
        {
            _runner.Pause();
            PersistNvram();
            _pauseButton.Content = "Resume";
        }
        else
        {
            _runner.Resume();
            _pauseButton.Content = "Pause";
        }
    }

    private void SaveState()
    {
        if (_closing)
        {
            return;
        }

        try
        {
            _runner.Invoke(machine => M2StateFile.Save(_statePath, machine, _logger));
            ShowNotice($"State saved: {Path.GetFileName(_statePath)}");
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException)
        {
            ShowNotice($"State save failed: {exception.Message}");
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "3DO M2 state save failed.",
                exception);
        }
    }

    private void LoadState()
    {
        if (_closing)
        {
            return;
        }

        if (!File.Exists(_statePath))
        {
            ShowNotice("No M2 save state exists for this set yet.");
            return;
        }

        try
        {
            _runner.Invoke(machine => M2StateFile.Load(_statePath, machine));
            UpdateInput();
            ShowNotice($"State loaded: {Path.GetFileName(_statePath)}");
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException)
        {
            ShowNotice($"State load failed: {exception.Message}");
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "3DO M2 state load failed.",
                exception);
        }
    }

    private void PersistNvram()
    {
        try
        {
            _runner.Invoke(machine => M2NvramStore.Save(_nvramDirectory, machine, _logger));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "3DO M2 NVRAM save failed.",
                exception);
        }
    }

    private void ShowNotice(string message)
    {
        _notice = message;
        _noticeUntil = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 3);
        _stats.Text = message;
    }

    private void ResetMachine()
    {
        if (_closing)
        {
            return;
        }

        _runner.Invoke(static machine => machine.Reset());
        UpdateInput();
    }

    private void OnRunnerFaulted(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        Exception? fault = _runner.Fault;
        string message = fault is null ? "3DO M2 core stopped unexpectedly." : $"3DO M2 core faulted: {fault.Message}";
        _logger.ForCategory(LogCategory.Host).Error("{Message}", message);
        Dispatcher.UIThread.Post(() =>
        {
            if (_closing)
            {
                return;
            }

            _pauseButton.IsEnabled = false;
            _stats.Text = message;
        });
    }

    private void OnM2KeyDown(object? sender, KeyEventArgs e)
    {
        _ = sender;
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }

        if (_keys.Add(e.Key))
        {
            UpdateInput();
        }

        e.Handled = true;
    }

    private void OnM2KeyUp(object? sender, KeyEventArgs e)
    {
        _ = sender;
        if (_keys.Remove(e.Key))
        {
            UpdateInput();
        }

        e.Handled = true;
    }

    private void OnImagePointerMoved(object? sender, PointerEventArgs e)
    {
        _ = sender;
        UpdateGunPosition(e.GetPosition(_image));
    }

    private void OnImagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _ = sender;
        if (e.GetCurrentPoint(_image).Properties.IsLeftButtonPressed)
        {
            _pointerTrigger = true;
            UpdateGunPosition(e.GetPosition(_image));
            UpdateInput();
        }
    }

    private void OnImagePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_pointerTrigger)
        {
            _pointerTrigger = false;
            UpdateInput();
        }
    }

    private void OnImagePointerExited(object? sender, PointerEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_pointerTrigger)
        {
            _pointerTrigger = false;
            UpdateInput();
        }
    }

    private void UpdateGunPosition(Point position)
    {
        double width = Math.Max(1.0, _image.Bounds.Width);
        double height = Math.Max(1.0, _image.Bounds.Height);
        double nx = Math.Clamp(position.X / width, 0.0, 1.0);
        double ny = Math.Clamp(position.Y / height, 0.0, 1.0);
        _gunX = Math.Clamp((int)Math.Round(nx * _gunXMax), 1, Math.Max(1, _gunXMax - 1));
        _gunY = Math.Clamp((int)Math.Round(ny * _gunYMax), 1, Math.Max(1, _gunYMax - 1));
        UpdateInput();
    }

    private void UpdateInput()
    {
        if (_closing)
        {
            return;
        }

        int stickX = (IsDown(Key.Right) ? 1 : 0) - (IsDown(Key.Left) ? 1 : 0);
        int stickY = (IsDown(Key.Down) ? 1 : 0) - (IsDown(Key.Up) ? 1 : 0);
        ushort buttons = 0;
        if (IsDown(Key.Z))
        {
            buttons |= 1 << 0;
        }

        if (IsDown(Key.X))
        {
            buttons |= 1 << 1;
        }

        if (IsDown(Key.C))
        {
            buttons |= 1 << 2;
        }

        if (IsDown(Key.A))
        {
            buttons |= 1 << 3;
        }

        if (IsDown(Key.S))
        {
            buttons |= 1 << 4;
        }

        if (IsDown(Key.D))
        {
            buttons |= 1 << 5;
        }

        bool fire = IsDown(Key.F) || IsDown(Key.Space) || _pointerTrigger;
        if (fire)
        {
            buttons |= 1 << 6;
        }

        var input = new M2InputState
        {
            DipSwitches = _defaultDip,
            Service = IsDown(Key.D6),
            Service2 = IsDown(Key.D7),
            Service3 = IsDown(Key.D8),
            CoinMask = (byte)(IsDown(Key.D5) ? 0x01 : 0x00),
            StartMask = (byte)(IsDown(Key.D1) || IsDown(Key.Enter) || IsDown(Key.NumPad1) ? 0x01 : 0x00),
            Player1 = new M2PlayerInput
            {
                StickX = (sbyte)stickX,
                StickY = (sbyte)stickY,
                Buttons = buttons,
                GunX = (ushort)_gunX,
                GunY = (ushort)_gunY,
                Trigger = fire,
                Reload = IsDown(Key.E),
                AimUp = IsDown(Key.Q),
            },
        };
        _runner.SetInput(input);
    }

    private bool IsDown(Key key) => _keys.Contains(key);

    private void UpdateStats()
    {
        if (_closing)
        {
            return;
        }

        if (_notice is not null && Stopwatch.GetTimestamp() < _noticeUntil)
        {
            _stats.Text = _notice;
            return;
        }

        _notice = null;
        long frames = _runner.Frames;
        long fields = _runner.Fields;
        double elapsed = _statsClock.Elapsed.TotalSeconds;
        double deltaSeconds = elapsed - _lastStatsSeconds;
        double fps = deltaSeconds > 0.05 ? (frames - _lastFrames) / deltaSeconds : 0;
        double fieldFps = deltaSeconds > 0.05 ? (fields - _lastFields) / deltaSeconds : 0;
        _lastFrames = frames;
        _lastFields = fields;
        _lastStatsSeconds = elapsed;
        _stats.Text = $"{_media.Board.DisplayName} — {frames} frames ({fps:F1} fps, {fieldFps:F1} fields/s)";
    }

    private void Cleanup()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        _statusTimer.Stop();
        _runner.Faulted -= OnRunnerFaulted;
        _ = _runner.StopAndWait();
        try
        {
            M2NvramStore.Save(_nvramDirectory, _session.Machine, _logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "3DO M2 NVRAM save on close failed.",
                exception);
        }

        _runner.Dispose();
        _presenter.Dispose();
        _session.Dispose();
        _audioController.Dispose();
    }
}
