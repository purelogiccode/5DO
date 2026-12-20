using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;
using FiveDo.Audio;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Donations;
using FiveDo.Diagnostics.Logging;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Frontend.Avalonia.Localization;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Host.Rewind;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Machine;
using FiveDo.Storage;
using FiveDo.Tas;
using FiveDo.Video;
using FiveDo.Video.Vulkan;
using AvaloniaPixelFormat = Avalonia.Platform.PixelFormat;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// The desktop shell: an RPCS3-style game library with a menu bar, icon toolbar, searchable
/// grid, list, and coverless-list views, log dock, and status bar. Booting a disc switches
/// the central area to the video surface, where the machine runs on
/// <see cref="CoreRunner"/>'s dedicated 60 Hz thread and the presenter renders the latest
/// mailbox frame on the UI thread.
/// </summary>
public partial class MainWindow : Window, IDisposable
{
    private const int LibraryInitialPageSize = 30;
    private const int LibraryPageSize = 100;

    private NvramStore _nvramStore;
    private readonly AppSettings _settings;
    private readonly InMemorySerilogSink _logSink;
    private readonly Serilog.ILogger _logger;
    private readonly PlatformGamepadBackend? _gamepad;
    private readonly ObservableCollection<LibraryItem> _visibleGames = [];
    private readonly List<LibraryItem> _allGames = [];
    private List<LibraryItem> _filteredGames = [];
    private LibraryItem? _pendingLibrarySelection;
    private LibraryFacets _libraryFacets = LibraryFacets.Empty;
    private long _libraryPageLoadMilliseconds;
    private readonly LibraryState _libraryState;
    private LibraryMetadataCatalog _libraryMetadata;
    private DiscHealthCache _discHealth;
    private readonly LibraryPlaytimeTracker _playtime;
    private readonly DispatcherTimer _logTimer;
    private readonly DesktopGamepadNavigator _desktopGamepad = new();
    private DispatcherTimer? _gamepadHotkeyTimer;
    private InputManager _input;
    private InputProfile _inputProfile;
    private SaveStateSlotManager _slots;
    private AutoSaveManager _autoSave;
    private DateTimeOffset _lastAutoSaveUtc;
    private long _lastAutoSaveFrame = -1;
    private bool _gameSessionActive;
    private bool _lastOpenLoadedManualSlot;
    private InputRecorder? _inputRecorder;
    private string? _inputRecordingPath;
    private MovieRecorder? _movieRecorder;
    private MovieRecordingPbusSource? _movieRecordingSource;
    private MoviePbusSource? _moviePlaybackSource;
    private Movie? _moviePlayback;
    private string? _movieRecordingPath;
    private byte[]? _movieStartState;
    private long _movieStartFrame;
    private long _moviePlaybackStartFrame;
    private int _moviePlaybackFrameSpan;
    private int _moviePlaybackCompletionPosted;
    private DispatcherTimer? _movieTimer;
    private readonly OsdNotifications _osdNotifications = new();
    private readonly ObservableCollection<OsdEntry> _osdEntries = [];
    private readonly Button[] _quickMenuButtons;
    private DispatcherTimer? _osdTimer;
    private DispatcherTimer? _achievementUnlockTimer;
    private bool _quickMenuOpen;
    private bool _quickMenuResumeAfterClose;
    private bool _fastForwardHeld;
    private Point? _lastPointerPosition;
    private bool _pointerLeftDown;
    private bool _pointerMiddleDown;
    private bool _pointerRightDown;
    private readonly HashSet<Key> _heldToggleKeys = [];
    private OpenAlAudioOutput? _audio;
    private long _lastAudioNoticeSequence;
    private string _audioDevice;
    private int _audioBufferMilliseconds;
    private int _audioSyncMilliseconds;
    private bool _audioChannelSwap;
    private bool _audioTimeStretchEnabled;
    private int _audioTimeStretchMaxSpeed = 4;
    private TimeStretchAudioSink? _audioTimeStretchSink;
    private GifRecorder? _gifRecorder;
    private FileStream? _gifStream;
    private string? _gifPath;
    private FrameSkipMode _gifPreviousFrameSkip;
    private Mp4Recorder? _mp4Recorder;
    private string? _mp4Path;
    private FrameSkipMode _mp4PreviousFrameSkip;
    private VdlFrame? _overscanFrame;
    private readonly AutoCropTracker _autoCrop = new();
    private CropInsets _manualOverscan;
    private bool _manualOverscanSet;
    private WavAudioSink? _audioRecorder;
    private string? _audioRecordingPath;
    private float _meterPeak;
    private FiveDoMachine? _machine;
    private CoreRunner? _runner;
    private RetroAchievementsService? _achievements;
    private bool _retroAchievementsGameNotified;
    private CheatSet? _cheats;
    private string _cheatPath = string.Empty;
    private IDiscSource? _disc;
    private DiscPlaylist? _playlist;
    private string? _playlistPath;
    private string _gameId = string.Empty;
    private string _patchSetHash = string.Empty;
    private IReadOnlyList<string> _pendingRamPatchCodes = [];
    private bool _hardcoreSuspendedForPatches;
    private int _gamegunPort = 1;
    private InputDeviceType _gamegunDevice = InputDeviceType.Lightgun;
    private string _gameName = string.Empty;
    private string _nvramGameId = string.Empty;
    private NvramStorageMode _nvramMode;
    private int _nvramVersion;
    private string _nvramDirectory;
    private ICpuFrameRenderer? _cpuVideo;
    private VideoRendererKind _rendererKind;
    private OutputResolution _effectiveOutputResolution;
    private string _rendererLabel = string.Empty;
    private volatile bool _vulkanPresenter;
    private volatile bool _direct3DPresenter;
    private bool _openGlDisabled;
    private WriteableBitmap? _cpuBitmap;
    private DispatcherTimer? _cpuTimer;
    private DispatcherTimer? _openGlRecoveryTimer;
    private byte[]? _cpuPixels;
    private bool _running;
    private readonly EscapeQuitPolicy _escapeQuit = new();
    private readonly Stopwatch _startupClock = Stopwatch.StartNew();
    private readonly DispatcherTimer _loadingOverlayTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private volatile bool _waitingForFirstFrame;
    private volatile bool _firstVisibleFrameSubmitted;
    private bool _shuttingDown;
    private bool _disposed;
    private bool _biosLoaded;
    private byte[]? _biosBytes;
    private byte[]? _biosBytes2;
    private string _biosMd5 = string.Empty;
    private string _bios2Md5 = string.Empty;
    private string _biosSelectionReason = string.Empty;
    private LibraryViewMode _libraryViewMode = LibraryViewMode.Grid;
    private bool _syncingSelection;
    private bool _logDockVisible;
    private int _lastLogEntryCount = -1;
    private DateTime _lastPlaytimeFlushUtc = DateTime.UtcNow;
    private int _scanGeneration;
    private bool _libraryReady;
    private bool _loadingLibraryPage;
    private int _libraryImageCount;
    private CancellationTokenSource? _libraryScanCts;
    private CoverService _coverService;
    private CancellationTokenSource? _coverCts;
    private bool _coverCacheClearPending;
    private bool _suppressAutoDownloadOnce;
    private DateTime _lastDonationCheckUtc;
    private string? _donationBannerMessage;
    private bool _donationCheckInProgress;
    private bool _donationBannerDismissed;
    private DispatcherTimer? _displayTimer;
    private bool _displayFrameLoop;
    private int _displayFrameGeneration;
    private bool _frameInterpolationActive;
    private bool _frameInterpolationWasActive;
    private bool _vrrActive;
    private int _configuredDisplayRefreshRate = AppSettings.DefaultDisplayRefreshRate;
    private long _displayPresents;
    private long _presentRateStartTicks = Stopwatch.GetTimestamp();
    private readonly PresentCadenceMonitor _presentCadence = new();
    private readonly double[] _overlaySamples = new double[PresentCadenceMonitor.WindowCapacity];
    private long _cadenceLogTimestamp;
    private bool _runAheadAutoDisabledShown;
    private readonly Lock _memorySnapshotGate = new();
    private MemoryViewerSnapshot? _memorySnapshot;
    private long _memorySnapshotVersion;
    private int _memorySnapshotRequested;
    private MemoryViewerWindow? _memoryViewerWindow;
    private readonly Lock _hardwareSnapshotGate = new();
    private HardwareInspectorSnapshot? _hardwareSnapshot;
    private long _hardwareSnapshotVersion;
    private int _hardwareSnapshotRequested;
    private HardwareInspectorWindow? _hardwareInspectorWindow;
    private bool _overlayDragging;
    private Point _overlayDragStart;
    private double _overlayDragOffsetX;
    private double _overlayDragOffsetY;
    private readonly FocusPausePolicy _focusPause = new();
    private readonly DisplaySleepPolicy _displaySleep = new(DisplaySleepBackend.Create());
    private MacProcessActivity? _macActivity;

    /// <summary>
    /// Gets the first top-level menu header after localization. Smoke-test evidence uses
    /// this to prove the selected locale reached the realized logical tree.
    /// </summary>
    internal string? LocalizedFirstMenuHeader =>
        MainMenu.Items.Count > 0 && MainMenu.Items[0] is MenuItem item
            ? item.Header as string
            : null;

    /// <summary>
    /// Creates the main emulator window and wires drag-and-drop, activation, and
    /// configuration-reload handlers.
    /// </summary>
    public MainWindow()
    {
        // The locale must be selected before XAML is realized so the first loaded pass
        // sees the same catalog as every later dialog. --locale wins for this launch.
        _settings = AppSettingsStore.Load();
        _effectiveOutputResolution = _settings.OutputResolution;
        UiScaleManager.Initialize(_settings.UiScale);
        Serilog.Log.Information("Startup timing: settings loaded at {ElapsedMs} ms.", _startupClock.ElapsedMilliseconds);
        if (Program.LocaleOverride is null
            && !Localizer.TryUse(_settings.Language))
        {
            _ = Localizer.TryUse(Localizer.DefaultLocale);
        }

        ThemeManager.Apply(_settings.UiTheme);
        InitializeComponent();
        AutomationProperties.SetName(GridLibraryList, Localizer.Translate("ui.game_library"));
        AutomationProperties.SetName(ListLibraryList, Localizer.Translate("ui.game_library"));
        AutomationProperties.SetName(CoverlessListLibraryList, Localizer.Translate("ui.game_library"));
        AutomationProperties.SetName(VideoSurfaceHost, Localizer.Translate("ui.video"));
        AutomationProperties.SetLiveSetting(StatusText, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(OsdList, AutomationLiveSetting.Polite);
        RestoreWindowSize();
        UiScaleManager.ApplyWindowSize(this);
        UiScaleManager.ApplyTo(MenuScale, ToolbarScale, LibraryScale, LogScale, StatusScale, QuickMenuScale);
        AddHandler(KeyDownEvent, OnPreviewKeyDownForFullscreen, RoutingStrategies.Tunnel);
        Serilog.Log.Information("Startup timing: XAML initialized at {ElapsedMs} ms.", _startupClock.ElapsedMilliseconds);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOver);
        AddHandler(DragDrop.DropEvent, OnWindowDrop);
        Deactivated += (_, _) => OnWindowDeactivated();
        Activated += (_, _) => OnWindowActivated();
        Video.FramePresented += OnFramePresented;
        Direct3DVideo.FramePresented += OnFramePresented;
        VulkanVideo.FramePresented += OnFramePresented;
        _loadingOverlayTimer.Tick += (_, _) => HideLoadingOverlay();
        _coverService = new CoverService(CoverServiceOptions.FromSettings(_settings));
        bool deckSession = DeckMode.IsDeckSession();
        if (deckSession)
        {
            Classes.Add("deck");
        }

        double defaultCardSize = deckSession
            && Math.Abs(_settings.LibraryCardSize - AppSettings.DefaultLibraryCardSize) < 0.001
                ? DeckMode.MainLayout(deck: true).LibraryCardSize
                : _settings.LibraryCardSize;
        IconSizeSlider.Value = Math.Clamp(
            defaultCardSize,
            AppSettings.MinLibraryCardSize,
            AppSettings.MaxLibraryCardSize);
        ApplyLibraryCardSize(IconSizeSlider.Value);
        IconSizeSlider.ValueChanged += OnIconSizeChanged;
        _libraryState = LibraryStateStore.Load();
        _libraryMetadata = LibraryMetadataCatalog.Empty;
        _discHealth = new DiscHealthCache();
        _playtime = new LibraryPlaytimeTracker(
            _libraryState,
            () => LibraryStateStore.Save(_libraryState));
        _lastDonationCheckUtc = _settings.DonationLastCheckedUtc ?? DateTime.MinValue;
        _rendererKind = ResolveRendererKind();
        _logSink = AppLogging.InMemorySink ?? new InMemorySerilogSink(4000);
        _logger = Serilog.Log.ForContext<MainWindow>();
        _logger.ForCategory(LogCategory.Host).Information(
            "Desktop shell starting ({Version}).",
            FiveDoVersion.Version);

        _osdNotifications.Lifetime = TimeSpan.FromMilliseconds(Math.Clamp(
            _settings.OsdDurationMilliseconds,
            OsdOptions.MinDurationMilliseconds,
            OsdOptions.MaxDurationMilliseconds));
        OsdList.ItemsSource = _osdEntries;
        _quickMenuButtons =
        [
            QuickMenuResumeButton,
            QuickMenuSaveButton,
            QuickMenuLoadButton,
            QuickMenuRewindButton,
            QuickMenuFastForwardButton,
            QuickMenuSlowMotionButton,
            QuickMenuGamegunButton,
            QuickMenuScreenshotButton,
            QuickMenuResetButton,
            QuickMenuCheatsButton,
            QuickMenuSettingsButton,
            QuickMenuStopButton,
            QuickMenuCloseButton,
        ];
        ApplyOsdSettings();
        ApplyVideoPresentationSettings();
        _settings.SaveDirectory = _settings.ResolveSaveDirectory();
        _settings.SaveSlotCount = Math.Clamp(_settings.SaveSlotCount, 1, 100);
        SaveStateLayout.MigrateLegacyLayout(_settings.SaveDirectory);
        _slots = new SaveStateSlotManager(_settings.SaveDirectory, _settings.SaveSlotCount);
        _slots.Select(Math.Clamp(_settings.SaveSlot, 0, _slots.SlotCount - 1));
        _autoSave = new AutoSaveManager(_settings.SaveDirectory);
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        _inputProfile = _settings.Input;
        _gamepad = PlatformGamepadBackend.TryCreate(_inputProfile);
        _input = CreateInputManager();
        _settings.ApplyInputDevices(_input);
        _audioDevice = _settings.AudioDevice;
        _audioBufferMilliseconds = _settings.AudioBufferMilliseconds;
        _audioSyncMilliseconds = _settings.AudioSyncMilliseconds;
        _audioChannelSwap = _settings.AudioChannelSwap;
        _audioTimeStretchEnabled = _settings.AudioTimeStretchEnabled;
        _audioTimeStretchMaxSpeed = _settings.AudioTimeStretchMaxSpeed;
        _nvramMode = _settings.NvramStorageMode;
        _nvramVersion = _settings.NvramVersion;
        _nvramDirectory = _settings.NvramDirectory;
        _nvramStore = CreateNvramStore(null);
        HighResMenuItem.IsChecked = _settings.HighResolution;
        OverlayPanel.IsVisible = _settings.ShowOverlay;
        OverlayMenuItem.IsChecked = _settings.ShowOverlay;
        ApplyOverlaySettings();
        InputDisplayPanel.IsVisible = _settings.ShowInputDisplay;
        InputDisplayMenuItem.IsChecked = _settings.ShowInputDisplay;
        Video.Settings = _settings.ToRendererSettings(_gameId);
        if (_rendererKind != VideoRendererKind.OpenGl
            && (!Program.SmokeTest || Program.RequestedGlBackend != GlBackend.Auto))
        {
            // Software uses the CPU bitmap and Vulkan uses its native child surface.
            // Hide the OpenGL control so it never creates a WGL/ANGLE context.
            _openGlDisabled = true;
            Video.IsVisible = false;
            StartCpuFallback(new NotSupportedException(
                _rendererKind == VideoRendererKind.Vulkan
                    ? "Vulkan renderer selected."
                    : _rendererKind == VideoRendererKind.Direct3D11
                        ? "Direct3D 11 renderer selected."
                        : "Software renderer selected."));
        }

        if (Program.SmokeTest)
        {
            // CI runners may not expose a desktop GL context. The smoke test
            // validates XAML, trimming, settings, and window startup; GPU
            // presentation is covered by the renderer tests and manual runs.
            Video.IsVisible = false;

            // Construct the settings and cheat dialogs so their XAML and named controls
            // are also validated by the trimmed smoke test. Do not close them: closing a
            // window before the main loop starts can shut down the dispatcher.
            _ = new SettingsWindow(_settings, _gameId, _gameName);
            _ = new RetroAchievementsWindow();
            _ = new CheatsWindow();
            _ = new GamePatchesWindow();
            _ = new GamePatchEditorWindow();
            _ = new GameSettingsWindow(_settings, _gameId, _gameName);
            _ = new UpdateAvailableWindow();
            _ = new InputBindingsWindow(_settings.Input);
            _ = new InputTimelineWindow();
            _ = new CompatibilityWindow();
            _ = new GameDetailsWindow();
            _ = new GameMetadataWindow();
            _ = new GameDataWindow();
            _ = new GameCollectionsWindow();
            _ = new LibraryFiltersWindow();
            _ = new RamSearchWindow();
            _ = new MemoryViewerWindow();
            _ = new HardwareInspectorWindow();
            _ = new SaveSlotsWindow();
            _ = new DiscBrowserWindow();
            _ = new DiscInfoWindow();
            _ = new BiosNvramManagerWindow();
            _ = new ScreenshotGalleryWindow(Path.Combine(Path.GetTempPath(), "5do-smoke-shots"));
            _ = new ScreenshotCompareWindow();
        }

        GridLibraryList.ItemsSource = _visibleGames;
        ListLibraryList.ItemsSource = _visibleGames;
        CoverlessListLibraryList.ItemsSource = _visibleGames;
        GridLibraryList.AddHandler(ScrollViewer.ScrollChangedEvent, OnLibraryScrollChanged);
        ListLibraryList.AddHandler(ScrollViewer.ScrollChangedEvent, OnLibraryScrollChanged);
        CoverlessListLibraryList.AddHandler(ScrollViewer.ScrollChangedEvent, OnLibraryScrollChanged);
        _logTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _logTimer.Tick += (_, _) =>
        {
            if (LogPanel.IsVisible)
            {
                RefreshLogDock(force: false);
            }

            if (_playtime.IsTracking
                && (DateTime.UtcNow - _lastPlaytimeFlushUtc).TotalSeconds >= 60)
            {
                _playtime.Flush();
                _lastPlaytimeFlushUtc = DateTime.UtcNow;
            }

            TryWriteIntervalAutoSave();
            UpdateNetplayStatus();
        };
        _logTimer.Start();
        if (_gamepad is not null)
        {
            // Poll and dispatch gamepad hotkeys even while emulation is paused; the core
            // status event only fires while the core thread is running.
            _gamepadHotkeyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _gamepadHotkeyTimer.Tick += (_, _) => PumpGamepadHotkeys();
            _gamepadHotkeyTimer.Start();
        }

        _movieTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _movieTimer.Tick += (_, _) => UpdateMovieStatus();
        _movieTimer.Start();
        SetLogDockVisible(false);
        SetLibraryMode(_settings.LibraryViewMode);
        LibraryFilterBox.SelectedIndex = 0;
        LibrarySortBox.SelectedIndex = 0;
        _libraryReady = true;
        ApplyLibraryFilter();
        RefreshContinueShelf();
        UpdateRecentMenu();
        UpdateDonationBanner();
        Activated += OnDonationCheckActivated;

        Video.OpenGlReady += OnOpenGlReady;
        Video.OpenGlLost += OnOpenGlLost;
        Video.OpenGlFailed += OnOpenGlFailed;
        VulkanVideo.Failed += OnVulkanFailed;
        VulkanVideo.Started += OnVulkanStarted;
        Direct3DVideo.Failed += OnDirect3DFailed;
        Direct3DVideo.Started += OnDirect3DStarted;
        Deactivated += (_, _) => _input.Keyboard.Reset();
        Closing += (_, _) =>
        {
            try
            {
                SaveWindowGeometry();
                if (!AppSettingsStore.Save(_settings))
                {
                    _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                        "Window geometry could not be saved; check the data folder permissions.");
                }

                Shutdown();
            }
            catch (Exception exception)
            {
                _logger.ForCategory(LogCategory.Host).Error(exception, "Desktop shell shutdown failed.");
            }
        };
        Opened += OnOpened;
        UpdateSlotText();
        UpdateAutoSaveMenu();
        ApplyIpcControlSettings();
        Serilog.Log.Information("Startup timing: MainWindow constructor completed at {ElapsedMs} ms.", _startupClock.ElapsedMilliseconds);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        Serilog.Log.Information(
            "Startup timing: MainWindow opened at {ElapsedMs} ms (process start).",
            Program.StartupClock.ElapsedMilliseconds);
        if (!Program.SmokeTest)
        {
            RestoreWindowPosition();
        }

        if (Program.SmokeTest)
        {
            // The packaged smoke test validates XAML/window construction and exits;
            // it must not touch the user's configured BIOS/disc or first-run state.
            // Apply the launch mode first so --smoke-test --fullscreen exercises it.
            EnterFullscreenIfRequested();
            return;
        }

        ReportWaylandSession();
        // Keep macOS App Nap and timer coalescing from starving the core thread while the
        // shell is open. This is a no-op on other platforms.
        _macActivity = MacProcessActivity.Begin("5DO emulation");

        if (!_settings.FirstRunCompleted
            && string.IsNullOrWhiteSpace(_settings.BiosPath)
            && Program.StartupBiosPath is null)
        {
            ShowWelcome(firstRun: true);
            return;
        }

        LoadConfiguredPathsDeferred();
        EnterFullscreenIfRequested();
        AsyncEvent.Run(RefreshLibraryAsync, "refreshing the game library");
        StartUpdateCheck();
    }

    private void LoadConfiguredPathsDeferred()
    {
        // Let the shell paint before opening the remembered BIOS/disc. CHD open and
        // BIOS validation can take a noticeable amount of time on cold storage.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (!_shuttingDown)
                {
                    LoadConfiguredPaths();
                }
            },
            DispatcherPriority.Normal);
    }

    /// <summary>
    /// Runs the startup GitHub release check off the UI thread and offers the download
    /// page when a newer release exists. The check is best-effort and never blocks startup.
    /// </summary>
    private void StartUpdateCheck()
    {
        if (Program.SmokeTest
            || Program.SkipUpdateCheck
            || !_settings.CheckForUpdates
            || !UpdateChecker.IsEnabled)
        {
            return;
        }

        AsyncEvent.Run(() => CheckForUpdatesAsync(), "checking for a newer 5DO release");
    }

    private void OnCheckForUpdates(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(
            () => CheckForUpdatesAsync(force: true, manual: true),
            "checking for a newer 5DO release");
    }

    private async Task CheckForUpdatesAsync(bool force = false, bool manual = false)
    {
        try
        {
            UpdateCheckResult result = await Task.Run(() => UpdateChecker.CheckAsync(force)).ConfigureAwait(true);
            if (_shuttingDown)
            {
                return;
            }

            if (result.Info is not { UpdateAvailable: true } info)
            {
                if (result.Error is not null)
                {
                    _logger.ForCategory(LogCategory.Host).Debug(
                        "Update check did not complete: {Error}",
                        result.Error);
                    if (manual)
                    {
                        StatusText.Text = $"Update check failed: {result.Error}";
                    }
                }
                else if (manual)
                {
                    StatusText.Text = result.Info?.Summary ?? "5DO is up to date.";
                }

                return;
            }

            _logger.ForCategory(LogCategory.Host).Information(
                "Update available: {Latest} (running {Current}).",
                info.LatestVersion,
                info.CurrentVersion);
            if (await UpdateAvailableWindow.ShowAsync(this, info).ConfigureAwait(true))
            {
                Close();
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Update checks must never interrupt emulation or startup.
            _logger.ForCategory(LogCategory.Host).Debug(exception, "Update check failed.");
            if (manual)
            {
                StatusText.Text = $"Update check failed: {exception.Message}";
            }
        }
    }

    private void ShowWelcome(bool firstRun)
    {
        try
        {
            var welcome = new WelcomeWindow(
                DiscoverBiosForWelcome(),
                DeckMode.IsDeckSession(),
                DiscoverBiosForWelcome);
            welcome.Closed += (_, _) =>
            {
                IsEnabled = true;
                if (firstRun)
                {
                    _settings.FirstRunCompleted = true;
                    AppSettingsStore.Save(_settings);
                }

                switch (welcome.Action)
                {
                    case WelcomeAction.OpenBios:
                        AsyncEvent.Run(async () =>
                        {
                            await OpenBiosAsync().ConfigureAwait(true);
                            if (Program.StartupDiscPath is not null && _disc is null)
                            {
                                LoadConfiguredPaths();
                            }
                        }, "opening a BIOS");
                        break;
                    case WelcomeAction.UseDiscoveredBios:
                        if (!string.IsNullOrWhiteSpace(welcome.DiscoveredBiosPath))
                        {
                            OpenBiosPath(welcome.DiscoveredBiosPath);
                            if (Program.StartupDiscPath is not null && _disc is null)
                            {
                                LoadConfiguredPaths();
                            }
                        }

                        break;
                    case WelcomeAction.OpenDisc:
                        OnOpenDiscAsync(null, new RoutedEventArgs());
                        break;
                    default:
                        if (Program.StartupDiscPath is not null && _disc is null)
                        {
                            LoadConfiguredPaths();
                        }

                        break;
                }

                EnterFullscreenIfRequested();
                AsyncEvent.Run(RefreshLibraryAsync, "refreshing the game library");
                StartUpdateCheck();
            };
            IsEnabled = false;
            welcome.Show(this);
        }
        catch (Exception exception)
        {
            IsEnabled = true;
            StatusText.Text = $"Welcome error: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).Error(exception, "Welcome dialog failed.");
        }
    }

    /// <summary>
    /// Finds a BIOS in the standard folders so the first-run dialog can offer it
    /// instead of sending a new user into a file picker. Never throws: discovery is a
    /// convenience, and a failure must not block the guide.
    /// </summary>
    private static BiosDiscoveryResult? DiscoverBiosForWelcome()
    {
        try
        {
            return BiosDiscovery.DiscoverDefault();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException)
        {
            Serilog.Log.Debug(exception, "BIOS discovery for the welcome guide failed.");
            return null;
        }
    }

    /// <summary>
    /// Surfaces the one Linux display case that silently degrades presentation: a
    /// Wayland session without an X11 display. The Vulkan child window needs X11, so
    /// 5DO falls back to the offscreen presenter.
    /// </summary>
    private void ReportWaylandSession()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        var display = Environment.GetEnvironmentVariable("DISPLAY");
        if (string.IsNullOrWhiteSpace(wayland) || !string.IsNullOrWhiteSpace(display))
        {
            return;
        }

        _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
            "Wayland-only session detected: the Vulkan child window needs X11, so 5DO uses the offscreen presenter. Install XWayland or run '5do doctor' for details.");
        StatusText.Text = "Wayland-only session: install XWayland for GPU presentation (see '5do doctor').";
    }

    private void OnWelcome(object? sender, RoutedEventArgs e)
    {
        ShowWelcome(firstRun: false);
    }

    private void LoadConfiguredPaths()
    {
        try
        {
            TryLoadConfiguredBios();

            var startupDisc = Program.StartupDiscPath;
            var discPath = startupDisc ?? _settings.DiscPath;
            if (File.Exists(discPath))
            {
                if (!_biosLoaded)
                {
                    // A disc cannot boot without a BIOS. Keep the message actionable and do
                    // not treat this expected first-run state as a bug report.
                    StatusText.Text = "Open a 3DO BIOS before loading a disc.";
                    _logger.ForCategory(LogCategory.Storage).Information(
                        "Skipped opening disc '{Disc}' because no BIOS is loaded.",
                        discPath);
                    return;
                }

                if (!OpenDiscPath(discPath, autoStart: false, loadManualSlot: true))
                {
                    return;
                }

                var resumed = !_lastOpenLoadedManualSlot
                    && _settings.AutoResumeEnabled
                    && _autoSave.Exists
                    && TryResumeAutoSave(announce: true);
                if (resumed || _lastOpenLoadedManualSlot || startupDisc is not null)
                {
                    StartEmulation(showGameView: true);
                    TryStartAutomatedNetplay();
                }
                else if (!_settings.AutoResumeEnabled && _autoSave.Exists)
                {
                    StatusText.Text = "Autosave available: Emulation > Resume Autosave.";
                    ShowOsd("Autosave available: Emulation > Resume Autosave.");
                }
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or DiscImageException
            or ArgumentException)
        {
            // A configured path, BIOS, disc, or settings file can be unreadable or locked.
            // That is an environmental problem; keep the shell running and explain it.
            StatusText.Text = $"Startup media error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                exception,
                "Configured paths could not be loaded.");
        }
    }

    /// <summary>
    /// Loads the configured or startup BIOS when one is available. Returns whether a
    /// BIOS is now loaded so callers can ask the user to choose one before using a disc.
    /// </summary>
    private bool TryLoadConfiguredBios()
    {
        if (_biosLoaded)
        {
            return true;
        }

        try
        {
            var startupBios = Program.StartupBiosPath;
            ResolvedBios resolved = startupBios is not null
                ? new ResolvedBios(startupBios, string.Empty, "startup", "Using the --bios startup path.", [])
                : BiosResolver.Resolve(_settings, null, null);
            foreach (var warning in resolved.Warnings)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "BIOS selection: {Warning}",
                    warning);
            }

            if (resolved.HasPrimary && File.Exists(resolved.PrimaryPath))
            {
                OpenBiosPath(resolved.PrimaryPath!, resolved.SecondaryPath, persist: false, resolved.Reason);
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                exception,
                "The configured BIOS could not be loaded.");
        }

        return _biosLoaded;
    }

    private void OnOpenBiosAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(() => OpenBiosAsync(), "opening a BIOS");
    }

    private async Task OpenBiosAsync(string title = "Open 3DO BIOS")
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("BIOS ROM") { Patterns = ["*.bin", "*.rom"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            OpenBiosPath(path);
        }
    }

    private void OnAssignBiosToGameAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(AssignBiosToGameAsync, "assigning a BIOS to the current game");
    }

    private async Task AssignBiosToGameAsync()
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            StatusText.Text = "Load a game before assigning a BIOS.";
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Assign a BIOS to the current game",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("BIOS ROM") { Patterns = ["*.bin", "*.rom"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is null)
        {
            return;
        }

        try
        {
            var bios = BiosImage.Load(path);
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrWhiteSpace(directory)
                && !string.Equals(
                    directory,
                    _settings.BiosFolder,
                    StringComparison.OrdinalIgnoreCase))
            {
                // The override is resolved by MD5 from the BIOS folder, so keep the
                // assigned image discoverable even when it lives outside the old folder.
                _settings.BiosFolder = directory;
            }

            _settings.SetBiosOverride(_gameId, bios.Md5);
            var settingsSaved = AppSettingsStore.Save(_settings);
            StatusText.Text =
                $"BIOS {bios.Md5[..8]} assigned to {_gameName}; restart the game to apply it.";
            if (!settingsSaved)
            {
                StatusText.Text += " Settings could not be saved; check the data folder permissions.";
            }

            _logger.ForCategory(LogCategory.Storage).Information(
                "BIOS {Md5} assigned to game {GameId} ({Game}).",
                bios.Md5,
                _gameId,
                _gameName);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            StatusText.Text = $"BIOS assignment error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "BIOS assignment failed.");
            ShowError("BIOS assignment error", exception.Message);
        }
    }

    private void OnClearBiosAssignment(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            StatusText.Text = "Load a game before clearing a BIOS assignment.";
            return;
        }

        _settings.SetBiosOverride(_gameId, null);
        var settingsSaved = AppSettingsStore.Save(_settings);
        StatusText.Text = $"Automatic BIOS selection restored for {_gameName}; restart the game to apply it.";
        if (!settingsSaved)
        {
            StatusText.Text += " Settings could not be saved; check the data folder permissions.";
        }

        _logger.ForCategory(LogCategory.Storage).Information(
            "BIOS override cleared for game {GameId} ({Game}).",
            _gameId,
            _gameName);
    }

    private void OnExportNvramAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ExportNvramAsync, "exporting NVRAM");
    }

    private async Task ExportNvramAsync()
    {
        if (_machine is null)
        {
            StatusText.Text = "Start a game before exporting NVRAM.";
            return;
        }

        var suffix = _gameId.Length > 0
            ? _gameId[..Math.Min(8, _gameId.Length)]
            : "shared";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export NVRAM",
            SuggestedFileName = $"nvram-{suffix}.ram",
            DefaultExtension = "ram",
            FileTypeChoices = [new FilePickerFileType("NVRAM image") { Patterns = ["*.ram"] }],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        try
        {
            var buffer = new byte[EmulatorConstants.NvramSize];
            if (_runner is not null)
            {
                _runner.Invoke(() => _machine.CopyNvram(buffer));
            }
            else
            {
                _machine.CopyNvram(buffer);
            }

            File.WriteAllBytes(path, buffer);
            StatusText.Text = $"NVRAM exported to {path}.";
            _logger.ForCategory(LogCategory.Storage).Information(
                "NVRAM exported for {Game} ({GameId}) to {Path}.",
                _gameName,
                _gameId,
                path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(exception, "NVRAM export failed for {Path}.", path);
            StatusText.Text = $"NVRAM export failed: {exception.Message}";
            ShowError("NVRAM export failed", exception.Message);
        }
    }

    private void OnImportNvramAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ImportNvramAsync, "importing NVRAM");
    }

    private async Task ImportNvramAsync()
    {
        if (_machine is null)
        {
            StatusText.Text = "Start a game before importing NVRAM.";
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import NVRAM",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("NVRAM image") { Patterns = ["*.ram"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is null)
        {
            return;
        }

        try
        {
            NvramImage image = NvramImage.Load(path);
            byte[] data = image.Data.ToArray();
            if (_runner is not null)
            {
                _runner.Invoke(() =>
                {
                    _machine.LoadNvram(data);
                    PersistNvram(_machine);
                });
            }
            else
            {
                _machine.LoadNvram(data);
                PersistNvram(_machine);
            }

            StatusText.Text = $"NVRAM imported from {path}.";
            _logger.ForCategory(LogCategory.Storage).Information(
                "NVRAM imported for {Game} ({GameId}) from {Path}.",
                _gameName,
                _gameId,
                path);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(exception, "NVRAM import failed for {Path}.", path);
            StatusText.Text = $"NVRAM import failed: {exception.Message}";
            ShowError("NVRAM import failed", exception.Message);
        }
    }

    private void OnResetNvram(object? sender, RoutedEventArgs e)
    {
        if (_machine is null)
        {
            StatusText.Text = "Start a game before resetting NVRAM.";
            return;
        }

        byte[] fresh = NvramImage.CreateFresh().Data.ToArray();
        if (_runner is not null)
        {
            _runner.Invoke(() =>
            {
                _machine.LoadNvram(fresh);
                PersistNvram(_machine);
            });
        }
        else
        {
            _machine.LoadNvram(fresh);
            PersistNvram(_machine);
        }

        StatusText.Text = $"NVRAM reset for {(_gameName.Length > 0 ? _gameName : "the current machine")}.";
        _logger.ForCategory(LogCategory.Storage).Information(
            "NVRAM reset for {Game} ({GameId}).",
            _gameName,
            _gameId);
    }

    private void OnOpenDiscAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(OpenDiscAsync, "opening a disc");
    }

    private void OnOpenOpticalDriveAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(OpenOpticalDriveAsync, "opening an optical drive");
    }

    private async Task OpenOpticalDriveAsync()
    {
        if (!TryLoadConfiguredBios())
        {
            StatusText.Text = "A 3DO BIOS is required before a disc can be loaded. Choose a BIOS first.";
            await OpenBiosAsync("Open 3DO BIOS (required for discs)").ConfigureAwait(true);
            if (!_biosLoaded)
            {
                StatusText.Text = "No BIOS loaded; the disc was not opened.";
                return;
            }
        }

        IReadOnlyList<string> drives = PhysicalDiscSource.GetOpticalDriveNames();
        if (drives.Count == 0)
        {
            StatusText.Text = "No optical drive with media was found.";
            ShowOsd("No optical drive with media was found.", OsdSeverity.Warning);
            return;
        }

        var picker = new OpticalDriveWindow(drives);
        string? selected = await picker.ShowDialog<string?>(this).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(selected))
        {
            OpenDiscPath(selected, autoStart: true, loadManualSlot: true);
        }
    }

    private async Task OpenDiscAsync()
    {
        if (!TryLoadConfiguredBios())
        {
            StatusText.Text = "A 3DO BIOS is required before a disc can be loaded. Choose a BIOS first.";
            await OpenBiosAsync("Open 3DO BIOS (required for discs)").ConfigureAwait(true);
            if (!_biosLoaded)
            {
                StatusText.Text = "No BIOS loaded; the disc was not opened.";
                return;
            }
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open 3DO disc",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("3DO disc")
                {
                    Patterns = ["*.iso", "*.bin", "*.cue", "*.chd", "*.cdi", "*.nrg", "*.mds", "*.mdx", "*.ccd", "*.zip", "*.7z", "*.m3u", "*.m3u8"],
                },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            OpenDiscPath(path, autoStart: true, loadManualSlot: true);
        }
    }

    private void OnDiscBrowserAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowDiscBrowserAsync, "opening the disc browser");
    }

    private async Task ShowDiscBrowserAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusText.Text = "Boot a disc first to browse its files.";
            return;
        }

        var window = new DiscBrowserWindow(path);
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void OnDiscInfoAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowDiscInfoAsync, "reading disc information");
    }

    private async Task ShowDiscInfoAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusText.Text = "Boot a disc first to show its information.";
            return;
        }

        DiscInfo? info;
        try
        {
            info = await Task.Run(() =>
            {
                using DiscBrowser browser = DiscBrowser.Open(path);
                return browser.Info;
            }).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or DiscImageException
            or ArgumentException)
        {
            StatusText.Text = $"Disc information could not be read: {exception.Message}";
            // The image is supplied by the user. A non-3DO disc (for example a Mega CD
            // ISO) or a malformed image is an expected condition, not an emulator fault,
            // so keep the details in the local log without filing a bug report.
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "Disc information failed for {Path}.",
                path);
            return;
        }

        var window = new DiscInfoWindow(info);
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void OnApplyDiscPatchAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ApplyDiscPatchAsync, "applying a disc patch");
    }

    private void OnGamePatchesAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowGamePatchesAsync, "managing game patches");
    }

    private async Task ShowGamePatchesAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        if (_gameId.Length == 0 || string.IsNullOrWhiteSpace(path))
        {
            ShowError("Game Patches", "Open a game before managing its patches.");
            return;
        }

        var window = new GamePatchesWindow(
            _gameId,
            _gameName,
            _settings.ResolvePatchesDirectory(),
            changed: null,
            discPath: path);
        bool changed = await window.ShowDialog<bool>(this).ConfigureAwait(true);
        if (!changed)
        {
            return;
        }

        RefreshLibraryDecorations();
        if (_disc is not null)
        {
            StatusText.Text = "Game patches changed. Restart the disc to apply them.";
            ShowOsd(
                "Game patches changed. Restart the disc to apply them.",
                OsdSeverity.Warning);
        }
    }

    private async Task ApplyDiscPatchAsync()
    {
        var sourcePath = _playlist?.Current.Path ?? _settings.DiscPath;
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            StatusText.Text = "Boot an ISO, BIN, IMG, or CHD disc before applying a patch.";
            return;
        }

        try
        {
            DiscPatch.ValidateImagePath(sourcePath);
        }
        catch (DiscPatchException exception)
        {
            StatusText.Text = exception.Message;
            ShowOsd(exception.Message, OsdSeverity.Warning);
            return;
        }

        DiscPatchProfile? profile = _settings.GetDiscPatchProfile(_gameId);
        var patchFiles = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select an IPS, BPS, or xdelta3 patch",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("IPS, BPS, or xdelta3 patch")
                {
                    Patterns = ["*.ips", "*.bps", "*.xdelta", "*.xdelta3"],
                },
                new FilePickerFileType("All files") { Patterns = ["*"] },
            ],
        }).ConfigureAwait(true);
        var patchPath = patchFiles.Count > 0 ? patchFiles[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(patchPath))
        {
            return;
        }

        var extension = Path.GetExtension(sourcePath);
        var suggestedName = Path.GetFileNameWithoutExtension(sourcePath) + "-patched" + extension;
        var outputFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save patched disc",
            SuggestedFileName = suggestedName,
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices =
            [
                new FilePickerFileType("Disc image") { Patterns = ["*" + extension] },
            ],
        }).ConfigureAwait(true);
        var outputPath = outputFile?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return;
        }

        bool samePatch = profile is not null
            && string.Equals(profile.PatchPath, patchPath, StringComparison.OrdinalIgnoreCase);
        try
        {
            DiscPatchResult result = await Task.Run(() => DiscPatch.Apply(
                sourcePath,
                patchPath,
                outputPath,
                samePatch ? profile!.SourceSha256 : null,
                samePatch ? profile!.TargetSha256 : null)).ConfigureAwait(true);
            if (!string.IsNullOrWhiteSpace(_gameId))
            {
                _settings.SetDiscPatchProfile(
                    _gameId,
                    new DiscPatchProfile
                    {
                        GameName = _gameName,
                        PatchPath = patchPath,
                        OutputPath = outputPath,
                        SourceSha256 = result.SourceSha256,
                        TargetSha256 = result.TargetSha256,
                        LastUsedUtc = DateTime.UtcNow,
                    });
                try
                {
                    AppSettingsStore.Save(_settings);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                        exception,
                        "The disc-patch profile could not be saved.");
                }
            }

            long outputBytes = result.OutputBytes ?? result.TargetBytes;
            StatusText.Text =
                $"Patched image saved: {outputPath} ({result.Format}, {outputBytes} bytes).";
            ShowOsd($"Patched image saved: {Path.GetFileName(outputPath)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Storage).Information(
                "Disc patch applied: {Source} + {Patch} -> {Output} ({Format}, {Bytes} bytes).",
                sourcePath,
                patchPath,
                outputPath,
                result.Format,
                outputBytes);
        }
        catch (Exception exception) when (exception is DiscPatchException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            StatusText.Text = $"Disc patch failed: {exception.Message}";
            ShowOsd("The disc patch could not be applied.", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "Disc patch failed for {Source} with {Patch}.",
                sourcePath,
                patchPath);
        }
    }

    private void OnCompatibilityAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowCompatibilityAsync, "showing compatibility data");
    }

    private async Task ShowCompatibilityAsync()
    {
        var path = _playlist?.Current.Path ?? _settings.DiscPath;
        CompatibilityInfo? info = CompatibilityCatalog.Default.Find(_gameName, path);
        if (info is null)
        {
            StatusText.Text = "No compatibility data is available for this game.";
            ShowOsd("No compatibility data is available for this game.", OsdSeverity.Warning);
            return;
        }

        CompatibilityRecommendation recommendation = CompatibilityRecommendation.Create(
            info,
            _gameId,
            _settings);
        var window = new CompatibilityWindow(info, recommendation, _settings, _gameId);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            if (!AppSettingsStore.Save(_settings))
            {
                StatusText.Text = "Recommended settings could not be saved.";
                return;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Recommended settings could not be saved: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Compatibility settings could not be saved.");
            return;
        }

        StatusText.Text = "Recommended settings saved. Restart the game to use them.";
        ShowOsd("Recommended settings saved. Restart the game to use them.", OsdSeverity.Success);
    }

    private void OpenBiosPath(string path, string? bios2Path = null, bool persist = true, string? reason = null)
    {
        StopMovie(save: true);
        StopInputRecording(save: true);
        if (_running)
        {
            PauseEmulation(showLibrary: false);
        }

        try
        {
            var bios = BiosImage.Load(
                path,
                string.IsNullOrWhiteSpace(bios2Path) ? null : bios2Path,
                _settings.AllowUnsignedDiscs);
            var machine = CreateMachine(_gameId);
            VideoRegion region = ResolveRegionForBios(
                path,
                _gameId,
                _settings.CreateEffectiveForGame(_gameId));
            _runner!.Invoke(() =>
            {
                _achievements?.EndGame();
                machine.SetVideoRegion(region);
                machine.LoadBios(bios.Bios1.Span, bios.Bios2.Span);
                // Switching BIOS is a cold start: the previous game's RAM can leave
                // the new BIOS waiting at PC 0x1658 before it ever reaches the disc.
                machine.Memory.ClearRam();
                machine.Reset();
                var nvram = _nvramStore.LoadOrCreate();
                machine.LoadNvram(nvram.Data.Span);
            });
            _biosLoaded = true;
            _biosBytes = bios.Bios1.ToArray();
            _biosBytes2 = bios.Bios2.ToArray();
            _biosMd5 = bios.Md5;
            _bios2Md5 = bios.Md5Bios2;
            _biosSelectionReason = reason ?? string.Empty;
            var settingsSaved = true;
            if (persist)
            {
                _settings.BiosPath = path;
                _settings.Bios2Path = string.IsNullOrWhiteSpace(bios2Path) ? string.Empty : bios2Path;
                settingsSaved = AppSettingsStore.Save(_settings);
            }

            var secondary = string.IsNullOrWhiteSpace(bios2Path)
                ? string.Empty
                : $" + BIOS2 {bios.Md5Bios2[..Math.Min(8, bios.Md5Bios2.Length)]}";
            var rsaPatch = bios.RsaPatched ? " + unsigned-disc RSA patch" : string.Empty;
            StatusText.Text =
                $"BIOS {bios.Md5[..8]}{secondary} loaded{(bios.IsAnvil ? " (Anvil)" : string.Empty)}{rsaPatch}.";
            if (!settingsSaved)
            {
                StatusText.Text += " Settings could not be saved; check the data folder permissions.";
            }
            _logger.ForCategory(LogCategory.Storage).Information(
                "BIOS loaded: {Path} ({Md5}, {Kind}){Rsa}{Reason}.",
                path,
                bios.Md5,
                bios.IsAnvil ? "Anvil" : "retail",
                bios.RsaPatched ? " [unsigned-disc RSA patch]" : string.Empty,
                string.IsNullOrWhiteSpace(reason) ? string.Empty : $" [{reason}]");
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            StatusText.Text = $"BIOS error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                exception,
                "BIOS load failed.");
            ShowError("BIOS error", exception.Message);
        }
    }

    private static bool IsPlaylistPath(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".m3u", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    private void OnSwapDiscAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(SwapDiscAsync, "swapping discs");
    }

    private void OnPlaylistEditorAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowPlaylistEditorAsync, "editing the disc playlist");
    }

    private async Task ShowPlaylistEditorAsync()
    {
        List<DiscPlaylistEntry> entries = _playlist is not null ? [.. _playlist.Entries] : [];
        if (entries.Count == 0
            && !string.IsNullOrWhiteSpace(_settings.DiscPath)
            && File.Exists(_settings.DiscPath)
            && !IsPlaylistPath(_settings.DiscPath))
        {
            entries.Add(new DiscPlaylistEntry(Path.GetFullPath(_settings.DiscPath), _gameName));
        }

        string? currentPath = _playlist?.Current.Path;
        var window = new DiscPlaylistWindow(entries, _playlistPath);
        string? savedPath = await window.ShowDialog<string?>(this).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(savedPath))
        {
            return;
        }

        DiscPlaylist saved = DiscPlaylist.Load(savedPath);
        var selected = 0;
        if (!string.IsNullOrWhiteSpace(currentPath))
        {
            for (var i = 0; i < saved.Count; i++)
            {
                if (string.Equals(saved.Entries[i].Path, currentPath, StringComparison.OrdinalIgnoreCase))
                {
                    selected = i;
                    break;
                }
            }
        }

        saved.Select(selected);
        _playlist = saved;
        _playlistPath = savedPath;
        _settings.DiscPath = savedPath;
        AppSettingsStore.Save(_settings);
        ShowOsd(
            $"Playlist saved: {Path.GetFileName(savedPath)} ({saved.Count} discs).",
            OsdSeverity.Success);
    }

    private void OnWindowDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        e.DragEffects =
            files is not null && files.Any(file => IsSupportedDroppedPath(file.TryGetLocalPath()))
                ? DragDropEffects.Copy
                : DragDropEffects.None;
    }

    private void OnWindowDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is null)
        {
            return;
        }

        string[] paths = files
            .Select(file => file.TryGetLocalPath())
            .Where(IsSupportedDroppedPath)
            .Cast<string>()
            .ToArray();
        if (paths.Length == 0)
        {
            return;
        }

        e.Handled = true;
        AsyncEvent.Run(() => ImportDroppedPathsAsync(paths), "importing dropped files");
    }

    private Task ImportDroppedPathsAsync(string[] paths)
    {
        ImportDroppedPaths(paths);
        return Task.CompletedTask;
    }

    private void ImportDroppedPaths(string[] paths)
    {
        if (paths.Length == 1 && IsPlaylistPath(paths[0]))
        {
            if (!_running)
            {
                OpenDiscPath(paths[0], autoStart: true, loadManualSlot: true);
                ShowOsd(
                    $"Opened playlist: {Path.GetFileName(paths[0])}.",
                    OsdSeverity.Success);
                return;
            }

            DiscPlaylist loaded = DiscPlaylist.Load(paths[0]);
            _playlist = loaded;
            _playlistPath = paths[0];
            _settings.DiscPath = paths[0];
            AppSettingsStore.Save(_settings);
            ShowOsd(
                $"Loaded playlist: {loaded.Count} discs. Press F3 to swap.",
                OsdSeverity.Success);
            return;
        }

        var entries = new List<DiscPlaylistEntry>();
        foreach (var path in paths)
        {
            if (!IsPlaylistPath(path))
            {
                entries.Add(new DiscPlaylistEntry(Path.GetFullPath(path), null));
                continue;
            }

            try
            {
                entries.AddRange(DiscPlaylist.Load(path).Entries);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _logger.ForCategory(LogCategory.Storage).Debug(
                    exception,
                    "Dropped playlist import failed for {Path}.",
                    path);
                ShowOsd(
                    $"Could not import {Path.GetFileName(path)}: {exception.Message}",
                    OsdSeverity.Warning);
            }
        }

        if (entries.Count == 0)
        {
            return;
        }

        DiscPlaylist dropped = DiscPlaylist.Create(entries);
        if (_running)
        {
            _playlist = dropped;
            _playlistPath = null;
            ShowOsd(
                $"Imported {dropped.Count} discs. Press F3 to swap.",
                OsdSeverity.Success);
            return;
        }

        if (OpenDiscPath(entries[0].Path, autoStart: true, preservePlaylist: true, loadManualSlot: true))
        {
            _playlist = dropped;
            _playlistPath = null;
            ShowOsd(
                $"Imported {dropped.Count} discs and booted {entries[0].DisplayName}.",
                OsdSeverity.Success);
        }
    }

    private static bool IsSupportedDroppedPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return extension.Equals(".iso", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bin", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cue", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".chd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cdi", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".nrg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".mds", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".mdx", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".ccd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".7z", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".m3u", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    private async Task SwapDiscAsync()
    {
        if (_disc is null)
        {
            StatusText.Text = "Boot a disc before swapping.";
            return;
        }

        if (_playlist is { Count: > 1 })
        {
            int nextIndex = (_playlist.CurrentIndex + 1) % _playlist.Count;
            DiscPlaylistEntry entry = _playlist.Entries[nextIndex];
            if (OpenDiscPath(entry.Path, autoStart: false, preservePlaylist: true))
            {
                _playlist.Select(nextIndex);
                ShowOsd($"Disc {_playlist.FormatPosition()}: {entry.DisplayName}", OsdSeverity.Success);
            }

            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Swap 3DO disc",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("3DO disc or playlist")
                {
                    Patterns = ["*.iso", "*.bin", "*.cue", "*.chd", "*.cdi", "*.nrg", "*.mds", "*.mdx", "*.ccd", "*.zip", "*.7z", "*.m3u", "*.m3u8"],
                },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            if (OpenDiscPath(path, autoStart: false))
            {
                ShowOsd($"Disc swapped: {Path.GetFileName(path)}", OsdSeverity.Success);
            }
        }
    }

    private void HandleGuestDiscEjection()
    {
        if (!_settings.AutoSwapOnEject || _playlist is not { Count: > 1 } || _disc is null)
        {
            ShowOsd(
                "The game ejected the disc. Press F3 to insert the next disc.",
                OsdSeverity.Warning);
            return;
        }

        int nextIndex = _playlist.CurrentIndex + 1;
        if (nextIndex >= _playlist.Count)
        {
            ShowOsd(
                "The game ejected the last disc in the playlist. Press F3 to choose a disc.",
                OsdSeverity.Warning);
            return;
        }

        DiscPlaylistEntry entry = _playlist.Entries[nextIndex];
        if (OpenDiscPath(entry.Path, autoStart: false, preservePlaylist: true))
        {
            _playlist.Select(nextIndex);
            ShowOsd(
                $"ODE inserted disc {_playlist.FormatPosition()}: {entry.DisplayName}",
                OsdSeverity.Success);
        }
    }

    /// <summary>
    /// Handles a disc image selected by an ODE-aware guest. The core runner consumes the
    /// pending launch on the emulation thread and this callback owns the media swap:
    /// pause, open the image as a fresh session, and let the normal open path reset the
    /// machine and restore the library, achievements, and NVRAM state.
    /// </summary>
    /// <param name="path">Absolute host path selected through the ODE playlist.</param>
    private void HandleOdeDiscLaunch(string path)
    {
        if (!_running || _machine is null)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "Ignored an ODE disc launch while emulation was not running: {Path}.",
                path);
            return;
        }

        if (_netplay is not null)
        {
            ShowOsd("ODE disc launch is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        PauseEmulation(showLibrary: false);
        _logger.ForCategory(LogCategory.Storage).Information(
            "ODE guest launched disc: {Path}.",
            path);
        ShowOsd($"ODE launched disc: {Path.GetFileName(path)}", OsdSeverity.Success);
        OpenDiscPath(path, autoStart: true);
    }

    private bool OpenDiscPath(
        string path,
        bool autoStart = false,
        bool preservePlaylist = false,
        bool loadManualSlot = false)
    {
        _lastOpenLoadedManualSlot = false;
        _pendingRamPatchCodes = [];
        StopMovie(save: true);
        StopInputRecording(save: true);
        if (autoStart && _running)
        {
            PauseEmulation(showLibrary: false);
        }

        try
        {
            // Replacing a disc ends the previous session. The new disc only becomes
            // autosave-eligible when it starts or restores a state.
            _gameSessionActive = false;
            if (!preservePlaylist)
            {
                _playlist = null;
                _playlistPath = null;
                if (IsPlaylistPath(path))
                {
                    _playlist = DiscPlaylist.Load(path);
                    _playlistPath = path;
                    path = _playlist.Current.Path;
                }
            }
            // The host-side read-ahead cache keeps CHD decompression and slow storage
            // off the emulation thread. It does not change the emulated CD model: a
            // cache miss performs the same read that a direct open would perform.
            var disc = DiscImageFactory.Open(path, prefetch: true);
            var gameId = disc.SectorCount >= 2 ? GameId.Compute(disc) : string.Empty;
            var record = gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(gameId);
            GamePatchApplyResult? patches;
            try
            {
                patches = ApplyGamePatchesForDisc(disc, gameId);
            }
            catch
            {
                disc.Dispose();
                throw;
            }

            if (patches is not null)
            {
                disc = patches.Disc;
                _patchSetHash = patches.PatchSetHash;
            }
            else
            {
                _patchSetHash = string.Empty;
            }
            var autoDevices = gameId.Length > 0
                && _settings.EnsureAutoInputDeviceOverride(
                    gameId,
                    record?.Name ?? Path.GetFileNameWithoutExtension(path));
            AppSettings effective = _settings.CreateEffectiveForGame(gameId);
            _inputProfile = _settings.ResolveInputProfile(gameId);
            _gamepad?.UpdateProfile(_inputProfile);
            _input = CreateInputManager();
            if (_machine is not null)
            {
                _machine.PbusSource = _input;
            }

            var machine = _machine ?? CreateMachine(gameId);
            if (gameId.Length > 0)
            {
                effective.ApplyInputDevices(_input, gameId);
            }

            IReadOnlyList<string> resolvedDevices = effective.ResolveInputDevices(gameId);
            _gamegunPort = 1;
            _gamegunDevice = InputDeviceType.Lightgun;
            for (var port = 0; port < PbusEncoder.MaxPorts; port++)
            {
                InputDeviceType device = _input.Devices.GetDevice(port);
                if (device is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun)
                {
                    _gamegunPort = port;
                    _gamegunDevice = device;
                    break;
                }
            }

            // Demolition Man ignores the pad while a Gamegun is attached during boot.
            // Keep the gun disconnected until the game is running, then let F1 (or the
            // Quick Menu) connect it for the lightgun sections.
            bool demolitionMan = string.Equals(
                record?.Name,
                "Demolition Man",
                StringComparison.OrdinalIgnoreCase);
            if (demolitionMan)
            {
                for (var port = 0; port < PbusEncoder.MaxPorts; port++)
                {
                    InputDeviceType device = _input.Devices.GetDevice(port);
                    if (device is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun)
                    {
                        _input.Devices.SetDevice(port, InputDeviceType.Joypad);
                    }
                }
            }

            string appliedDevices = string.Join(
                ",",
                Enumerable.Range(0, PbusEncoder.MaxPorts)
                    .Select(port => _input.Devices.GetDevice(port)));
            _logger.ForCategory(LogCategory.Input).Information(
                "Input devices for {Game}: {Devices}; pointer port {PointerPort}.",
                record?.Name ?? Path.GetFileNameWithoutExtension(path),
                appliedDevices,
                _settings.PointerPort);

            if (autoDevices)
            {
                ShowOsd(
                    $"Auto input: {Path.GetFileNameWithoutExtension(path)} uses {string.Join(", ", resolvedDevices)}.");
            }

            if (demolitionMan)
            {
                ShowOsd(
                    "Demolition Man: press Enter at the 3DO START screen. Press F1 after starting to connect the Gamegun.");
            }
            else if (resolvedDevices.Contains(InputDeviceType.Lightgun.ToString(), StringComparer.OrdinalIgnoreCase))
            {
                ShowOsd(
                    "Mouse aims the 3DO Gamegun. Left click fires; right click is the Gamegun option.");
            }

            var fixMode = effective.ResolveFixMode(gameId);
            ResolvedBios resolved;
            try
            {
                resolved = BiosResolver.Resolve(effective, gameId, record, path);
            }
            catch
            {
                disc.Dispose();
                throw;
            }

            foreach (var warning in resolved.Warnings)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "BIOS selection: {Warning}",
                    warning);
            }

            BiosImage? selectedBios = null;
            var biosChanged = false;
            if (resolved.HasPrimary && File.Exists(resolved.PrimaryPath))
            {
                try
                {
                    selectedBios = BiosImage.Load(
                        resolved.PrimaryPath!,
                        string.IsNullOrWhiteSpace(resolved.SecondaryPath) ? null : resolved.SecondaryPath,
                        effective.AllowUnsignedDiscs);
                }
                catch (Exception exception) when (exception is IOException
                    or InvalidDataException
                    or ArgumentException)
                {
                    // An invalid BIOS file is a user-configuration problem, not an
                    // emulator fault; report it in the UI without filing a bug.
                    disc.Dispose();
                    StatusText.Text = $"BIOS error: {exception.Message}";
                    _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                        exception,
                        "The selected BIOS could not be loaded.");
                    ShowError("BIOS error", exception.Message);
                    return false;
                }

                biosChanged = !_biosLoaded
                    || !string.Equals(_biosMd5, selectedBios.Md5, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(_bios2Md5, selectedBios.Md5Bios2, StringComparison.OrdinalIgnoreCase);
            }
            else if (!_biosLoaded)
            {
                // Missing BIOS is an expected user-configuration state, not an emulator
                // fault. Show the actionable guidance without submitting a bug report.
                disc.Dispose();
                StatusText.Text = resolved.Reason;
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "Disc open requires a BIOS: {Reason}",
                    resolved.Reason);
                ShowError("BIOS required", resolved.Reason);
                return false;
            }

            VideoRegion region = ResolveRegionForBios(resolved.PrimaryPath, gameId, effective);
            if (_mp4Recorder is not null
                && _machine is not null
                && _machine.RegionProfile.Region != region)
            {
                StopMp4Recording();
                ShowOsd("MP4 recording stopped for a region change.", OsdSeverity.Warning);
            }

            bool coldStart = _disc is null
                || (autoStart
                    && !string.Equals(_gameId, gameId, StringComparison.OrdinalIgnoreCase));
            if (coldStart
                && _machine is not null
                && !MachineTuningMatches(_machine, effective, gameId))
            {
                // The configured BIOS is loaded before the disc, so the first machine was
                // created without a game ID; a fresh game launch can also differ from the
                // previous title. Retune now that the disc's per-game profile/recommendation
                // is known, before the disc is inserted.
                if (_runner is not null && !_runner.StopAndWait())
                {
                    disc.Dispose();
                    StatusText.Text = "The running game did not stop; the disc was not opened.";
                    return false;
                }

                StopGdbStub();
                _runner?.Dispose();
                _runner = null;
                _machine = null;
                machine = CreateMachine(gameId);
                _runner!.Invoke(() =>
                {
                    machine.SetVideoRegion(region);
                    if (selectedBios is not null)
                    {
                        machine.LoadBios(selectedBios.Bios1.Span, selectedBios.Bios2.Span);
                    }
                    else if (_biosBytes is not null)
                    {
                        machine.LoadBios(_biosBytes, _biosBytes2 ?? []);
                    }

                    machine.Memory.ClearRam();
                    machine.Reset();
                    var nvram = _nvramStore.LoadOrCreate();
                    machine.LoadNvram(nvram.Data.Span);
                });
            }

            var nvramChanged =
                effective.NvramStorageMode != _nvramMode
                || effective.NvramVersion != _nvramVersion
                || !string.Equals(effective.NvramDirectory, _nvramDirectory, StringComparison.OrdinalIgnoreCase)
                || (effective.NvramStorageMode == NvramStorageMode.PerGame
                    && !string.Equals(_nvramGameId, gameId, StringComparison.OrdinalIgnoreCase));
            NvramStore? nextNvramStore = null;
            _runner!.Invoke(() =>
            {
                machine.SetVideoRegion(region);
                if (nvramChanged)
                {
                    // Save the outgoing game's NVRAM before switching images, then load
                    // the incoming game's image (or the shared fallback on first use).
                    if (!string.IsNullOrEmpty(_nvramGameId))
                    {
                        PersistNvram(machine);
                    }

                    nextNvramStore = CreateNvramStore(gameId);
                    NvramImage nvram = nextNvramStore.LoadOrCreate();
                    machine.LoadNvram(nvram.Data.Span);
                }

                if (selectedBios is not null && biosChanged)
                {
                    machine.LoadBios(selectedBios.Bios1.Span, selectedBios.Bios2.Span);
                    machine.Memory.ClearRam();
                }

                // Stop evaluating the old disc before the new one is inserted. Otherwise
                // the core thread could award old achievements against new-game memory.
                _achievements?.EndGame();
                _disc?.Dispose();
                _disc = disc;
                machine.Compatibility.FixMode = fixMode;
                machine.InsertDisc(disc);
                if (autoStart || biosChanged)
                {
                    // A different game must boot from a cold RAM image; the previous
                    // game's leftovers can leave the BIOS waiting at PC 0x1658.
                    machine.Memory.ClearRam();
                    machine.Reset();
                }
            });
            ApplyPendingRamPatches(machine);
            ResetFrameInterpolation();
            if (nextNvramStore is not null)
            {
                NvramStore previous = _nvramStore;
                _nvramStore = nextNvramStore;
                _nvramGameId = gameId;
                _nvramMode = effective.NvramStorageMode;
                _nvramVersion = effective.NvramVersion;
                _nvramDirectory = effective.NvramDirectory;
                previous.Dispose();
            }

            if (selectedBios is not null && biosChanged)
            {
                _biosLoaded = true;
                _biosMd5 = selectedBios.Md5;
                _bios2Md5 = selectedBios.Md5Bios2;
                _biosSelectionReason = resolved.Reason;
            }

            _gameId = gameId;
            _effectiveOutputResolution = effective.OutputResolution;
            HighResMenuItem.IsChecked = effective.HighResolution;

            var displayName = Path.GetFileNameWithoutExtension(
                path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _gameName = record?.Name ?? (displayName.Length > 0 ? displayName : path);
            RefreshSaveStateManagers();
            _retroAchievementsGameNotified = false;
            UpdatePatchSessionRetroAchievementsMode();
            _achievements?.BeginGame(disc, _gameName);
            RefreshOverscanSettings();
            _autoCrop.Reset();
            ApplyFieldHandling(effective.Deinterlace);
            _libraryState.RecordLaunch(gameId, path);
            LibraryStateStore.Save(_libraryState);
            RefreshLibraryDecorations();
            ReloadCheats();
            RendererSettings presentationSettings = effective.ToRendererSettings(_gameId);
            Video.Settings = presentationSettings;
            Direct3DVideo.Settings = presentationSettings;
            VulkanVideo.Settings = presentationSettings;
            if (_cpuVideo is not null)
            {
                _cpuVideo.Settings = presentationSettings;
            }

            if (ResolveRendererKind() != _rendererKind)
            {
                ApplyRendererSelection();
            }
            else
            {
                RequestActiveRendererRedraw();
            }

            UpdateRendererText();

            // Per-game latency and audio profiles take effect when the disc opens,
            // not only after the settings dialog is accepted.
            ApplyLatencySettings(effective);
            ApplyAudioSettings();
            ApplyDisplayRefreshRate();

            _settings.DiscPath = _playlistPath ?? path;
            var recentPath = _playlistPath ?? path;
            for (var i = _settings.RecentDiscs.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_settings.RecentDiscs[i], recentPath, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.RecentDiscs.RemoveAt(i);
                }
            }

            _settings.RecentDiscs.Insert(0, recentPath);
            while (_settings.RecentDiscs.Count > 10)
            {
                _settings.RecentDiscs.RemoveAt(_settings.RecentDiscs.Count - 1);
            }

            var settingsSaved = AppSettingsStore.Save(_settings);
            UpdateRecentMenu();
            _lastAutoSaveFrame = -1;
            _lastAutoSaveUtc = DateTimeOffset.UtcNow;
            UpdateAutoSaveMenu();
            UpdateEmulationHeader();
            var biosText = string.IsNullOrWhiteSpace(_biosMd5)
                ? "no BIOS"
                : $"BIOS {_biosMd5[..Math.Min(8, _biosMd5.Length)]}";
            StatusText.Text = $"{_gameName}: {disc.SectorCount} sectors, fixes 0x{(uint)fixMode:x8}, {biosText}.";
            if (_playlist is not null)
            {
                StatusText.Text += $" ({_playlist.FormatPosition()})";
            }

            if (!settingsSaved)
            {
                StatusText.Text += " Settings could not be saved; check the data folder permissions.";
            }
            _logger.ForCategory(LogCategory.Storage).Information(
                "Disc opened: {Game} ({GameId}), {Sectors} sectors, fixes 0x{FixMode:x8}, {Bios}.",
                _gameName,
                gameId[..Math.Min(8, gameId.Length)],
                disc.SectorCount,
                (uint)fixMode,
                biosText);

            if (loadManualSlot
                && _settings.AutoLoadLastManualSlot
                && !IsRetroAchievementsHardcore
                && _netplay is null
                && _moviePlayback is null
                && !Program.SmokeTest)
            {
                _lastOpenLoadedManualSlot = TryLoadLastManualSlot();
            }

            if (autoStart)
            {
                StartEmulation(showGameView: true);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or DiscImageException
            or ArgumentException)
        {
            StatusText.Text = $"Disc error: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Error(
                exception,
                "Disc open failed.");
            ShowError("Disc error", exception.Message);
            return false;
        }
    }

    private GamePatchApplyResult? ApplyGamePatchesForDisc(IDiscSource disc, string gameId)
    {
        if (gameId.Length == 0)
        {
            _pendingRamPatchCodes = [];
            return null;
        }

        string patchDirectory = _settings.ResolvePatchesDirectory();
        GamePatchResolution resolution = GamePatchStore.Resolve(
            patchDirectory,
            gameId,
            verifyFiles: true);
        foreach (var warning in resolution.Warnings)
        {
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "Game patch: {Warning}",
                warning);
        }

        if (!resolution.IsValid)
        {
            _pendingRamPatchCodes = [];
            var message = "Game patches were skipped: " + string.Join(" ", resolution.Errors);
            _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                "Game patch set rejected for {Game}: {Errors}",
                gameId,
                string.Join(" ", resolution.Errors));
            ShowOsd(message, OsdSeverity.Warning);
            return null;
        }

        if (resolution.EnabledEntries.Count == 0)
        {
            _pendingRamPatchCodes = [];
            return null;
        }

        _pendingRamPatchCodes = [.. resolution.EnabledEntries
            .Where(entry => entry.Kind == GamePatchKind.Ram)
            .Select(entry => entry.Code)];

        if (!resolution.EnabledEntries.Any(entry => entry.Kind == GamePatchKind.Disc))
        {
            return null;
        }

        if (!DiscPatch.SupportsInMemoryPatch(disc))
        {
            ShowOsd(
                "Game patches need a 2048-byte ISO/IMG source; this container was opened unpatched.",
                OsdSeverity.Warning);
            return null;
        }

        GamePatchApplyResult? applied = GamePatchSet.Apply(
            disc,
            patchDirectory,
            resolution.Entries,
            verifyFiles: true);
        if (applied is not null)
        {
            _logger.ForCategory(LogCategory.Storage).Information(
                "Game patches applied to {Game}: {Count} patch(es), set {PatchSet}.",
                gameId,
                applied.Applied.Count,
                applied.PatchSetHash);
            ShowOsd(
                $"Game patches: {applied.Applied.Count} applied, set {ShortPatchSet(applied.PatchSetHash)}.");
        }

        return applied;
    }

    private void ApplyPendingRamPatches(FiveDoMachine machine)
    {
        if (_pendingRamPatchCodes.Count == 0)
        {
            return;
        }

        var written = 0;
        foreach (var code in _pendingRamPatchCodes)
        {
            try
            {
                written += MemoryPatch.Apply(machine, code);
            }
            catch (FormatException exception)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    exception,
                    "A RAM patch could not be applied.");
            }
        }

        _pendingRamPatchCodes = [];
        if (written > 0)
        {
            _logger.ForCategory(LogCategory.Storage).Information(
                "Applied {Bytes} RAM patch byte(s).",
                written);
            ShowOsd($"RAM patches: {written} byte(s) written.");
        }
    }

    private static string ShortPatchSet(string hash)
    {
        return hash.Length <= 12 ? hash : hash[..12];
    }

    private void UpdatePatchSessionRetroAchievementsMode()
    {
        if (_achievements is null)
        {
            return;
        }

        if (_patchSetHash.Length > 0
            && !_hardcoreSuspendedForPatches
            && _achievements.State is { Enabled: true, Hardcore: true })
        {
            _hardcoreSuspendedForPatches = true;
            RetroAchievementsSettings settings = _settings.CreateRetroAchievementsSettings();
            settings.Hardcore = false;
            _achievements.ApplySettings(settings, restartGame: false);
            ShowOsd(
                "Game patches are active: RetroAchievements hardcore is disabled for this session.",
                OsdSeverity.Warning);
            StatusText.Text = "Game patches are active; RetroAchievements hardcore is disabled.";
        }
        else if (_patchSetHash.Length == 0 && _hardcoreSuspendedForPatches)
        {
            _hardcoreSuspendedForPatches = false;
            _achievements.ApplySettings(_settings.CreateRetroAchievementsSettings(), restartGame: false);
        }
    }

    private void OnPlayPause(object? sender, RoutedEventArgs e)
    {
        TogglePlayPause();
    }

    private void TogglePlayPause()
    {
        _focusPause.Clear();
        if (_netplay is not null)
        {
            ShowOsd("Stop the netplay session before pausing.", OsdSeverity.Warning);
            return;
        }

        if (_running)
        {
            PauseEmulation(showLibrary: false);
        }
        else
        {
            StartEmulation(showGameView: true);
        }
    }

    /// <summary>
    /// Handles the two-step Escape shortcut: when a game is running, the first press
    /// exits fullscreen (when active) and pauses emulation, and the next press closes
    /// the application. The quick menu, the library, and text-entry focus keep priority
    /// over this shortcut.
    /// </summary>
    /// <returns><see langword="true"/> when the key was consumed.</returns>
    private bool HandleEscape()
    {
        if (LibraryView.IsVisible || FocusManager.GetFocusedElement() is TextBox)
        {
            return false;
        }

        if (!EmulationView.IsVisible || _machine is null)
        {
            return false;
        }

        if (_escapeQuit.ShouldQuit(_running))
        {
            Close();
            return true;
        }

        if (_running)
        {
            PauseEmulation(showLibrary: false);
        }

        StatusText.Text = "Paused. Press Escape again to quit.";
        ShowOsd("Paused. Press Escape again to quit.");
        return true;
    }

    private void ShowLoadingOverlay()
    {
        LoadingOverlay.IsVisible = true;
        _waitingForFirstFrame = true;
        _firstVisibleFrameSubmitted = false;
        _loadingOverlayTimer.Stop();
        _loadingOverlayTimer.Start();
        Serilog.Log.Debug("Loading overlay shown.");
    }

    private void HideLoadingOverlay()
    {
        var wasVisible = LoadingOverlay.IsVisible;
        _waitingForFirstFrame = false;
        _firstVisibleFrameSubmitted = false;
        _loadingOverlayTimer.Stop();
        LoadingOverlay.IsVisible = false;
        if (wasVisible)
        {
            Serilog.Log.Debug("Loading overlay hidden.");
        }
    }

    private void StartEmulation(bool showGameView)
    {
        _focusPause.Clear();
        _escapeQuit.Disarm();
        if ((!_biosLoaded && _moviePlayback is null) || _machine is null || _runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before starting emulation.";
            return;
        }

        SyncInputAssists(showNotice: true);
        _gameSessionActive = true;
        _ipcFaulted = false;
        _gamepad?.ResetHotkeyState();
        if (!_running)
        {
            if (showGameView && !_runner.IsRunning)
            {
                ShowLoadingOverlay();
            }

            _running = true;
            _lastAutoSaveUtc = DateTimeOffset.UtcNow;
            ApplyGdbStubSettings();
            if (_runner.IsRunning)
            {
                _runner.Resume();
            }
            else
            {
                _runner.Start();
            }

            _logger.ForCategory(LogCategory.Host).Information("Emulation started.");
            _presentCadence.Reset();
            ResetOverlayStatistics();
            _cadenceLogTimestamp = 0;
        }

        if (!string.IsNullOrWhiteSpace(_settings.DiscPath))
        {
            _playtime.Start(_gameId, _settings.DiscPath);
        }

        SetPlayState(running: true);
        ApplyDisplayRefreshRate();
        if (showGameView)
        {
            ShowEmulationView();
        }

        if (_rendererKind == VideoRendererKind.OpenGl)
        {
            Video.RequestRedraw();
        }
        else if (_direct3DPresenter)
        {
            Direct3DVideo.RequestRedraw();
        }
        else if (_vulkanPresenter)
        {
            VulkanVideo.RequestRedraw();
        }

        StatusText.Text = string.IsNullOrWhiteSpace(_gameName)
            ? "Emulation running."
            : $"Running {_gameName}.";
    }

    private void PauseEmulation(bool showLibrary)
    {
        if (_running)
        {
            _running = false;
            StopGdbStub();
            CancelFastForward();
            StopDisplayRefresh();
            _runner?.Pause();
            ResetFrameInterpolation();
            _playtime.Stop();
            RefreshLibraryDecorations();
            FlushNvram();
            WriteAutoSave("pause");
            _logger.ForCategory(LogCategory.Host).Information("Emulation paused.");
        }

        SetPlayState(running: false);
        if (showLibrary)
        {
            ShowLibraryView();
            StatusText.Text = "Emulation stopped.";
        }
        else
        {
            StatusText.Text = "Emulation paused.";
        }
    }

    private void OnStop(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(StopEmulationAsync, "stopping emulation");
    }

    private async Task StopEmulationAsync()
    {
        StopGdbStub();
        if (_netplay is not null)
        {
            await StopNetplayAsync().ConfigureAwait(true);
        }

        _focusPause.Clear();
        _escapeQuit.Disarm();
        _gamepad?.ResetHotkeyState();
        HideLoadingOverlay();
        StopAudioRecording();
        StopGifRecording();
        StopMp4Recording();
        StopMovie(save: true);
        StopInputRecording(save: true);
        CancelFastForward();

        // Stop, not pause: join the core thread and reset the machine so a later
        // Start (or a new game selection) begins from a known state.
        if (_runner?.StopAndWait() == false)
        {
            StatusText.Text = "The core thread did not stop; try again before resetting the machine.";
            // A slow stop is a handled environmental condition (blocking disc read or
            // audio-driver callback), not an emulator fault.
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                "Emulation stop timed out; the machine was not reset.");
            return;
        }

        _gameSessionActive = false;
        _ipcLastStatus = null;

        _playtime.Stop();
        RefreshLibraryDecorations();
        FlushNvram();
        _machine?.Memory.ClearRam();
        _machine?.Reset();
        _achievements?.EndGame();
        _running = false;
        StopDisplayRefresh();
        _presentCadence.Reset();
        ResetOverlayStatistics();
        InvalidateMemorySnapshot();
        InvalidateHardwareSnapshot();
        _cadenceLogTimestamp = 0;
        SetPlayState(running: false);
        ShowLibraryView();
        StatusText.Text = "Emulation stopped.";
        _logger.ForCategory(LogCategory.Host).Information("Emulation stopped.");
    }

    private void SetPlayState(bool running)
    {
        _displaySleep.SetRunning(running);
        var label = Localizer.Translate(running ? "ui.pause" : "ui.start");
        PlayPauseText.Text = label;
        PlayPauseMenuItem.Header = label;
        HeaderPlayPauseText.Text = label;
        if (this.FindResource(running ? "IconPause" : "IconPlay") is Geometry icon)
        {
            PlayPauseIcon.Data = icon;
            HeaderPlayPauseIcon.Data = icon;
        }
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop the netplay session before resetting.", OsdSeverity.Warning);
            return;
        }

        ResetMachine();
    }

    private void OnResetOdeSession(object? sender, RoutedEventArgs e)
    {
        if (_machine is null || !_machine.Cdrom.OdeEnabled)
        {
            ShowOsd("ODE is not configured.", OsdSeverity.Warning);
            return;
        }

        FiveDoMachine machine = _machine;
        string? root = machine.Cdrom.OdeRoot;
        if (_runner is not null)
        {
            _runner.Invoke(() => machine.Cdrom.OdeRoot = root);
        }
        else
        {
            machine.Cdrom.OdeRoot = root;
        }

        UpdateOdeMenu();
        StatusText.Text = "ODE session reset.";
        ShowOsd("ODE session reset; save states are available.", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.Storage).Information(
            "ODE session reset at {Root}.",
            root);
    }

    private void UpdateOdeMenu()
    {
        ResetOdeSessionMenuItem.IsEnabled = _machine?.Cdrom.OdeEnabled == true;
    }

    private void OnRewind(object? sender, RoutedEventArgs e)
    {
        if (_netplay is not null)
        {
            ShowOsd("Rewind is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        RewindSeconds(1);
    }

    private void OnRewindFrame(object? sender, RoutedEventArgs e)
    {
        if (_netplay is not null)
        {
            ShowOsd("Rewind is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        RewindFrames(1);
    }

    private void OnFastForward(object? sender, RoutedEventArgs e)
    {
        if (_netplay is not null)
        {
            FastForwardMenuItem.IsChecked = false;
            ShowOsd("Fast-forward is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        if (FastForwardMenuItem.IsChecked)
        {
            StartFastForward();
            if (!_fastForwardHeld)
            {
                FastForwardMenuItem.IsChecked = false;
            }
        }
        else
        {
            StopFastForward();
        }
    }

    private void OnSlowMotionHalf(object? sender, RoutedEventArgs e)
    {
        SetSlowMotion(SlowMotionHalfMenuItem.IsChecked ? 2 : 1);
    }

    private void OnSlowMotionQuarter(object? sender, RoutedEventArgs e)
    {
        SetSlowMotion(SlowMotionQuarterMenuItem.IsChecked ? 4 : 1);
    }

    private void SetSlowMotion(int factor)
    {
        if (factor is not (1 or 2 or 4))
        {
            throw new ArgumentOutOfRangeException(
                nameof(factor),
                factor,
                "The slow-motion factor must be 1 (off), 2 (half speed), or 4 (quarter speed).");
        }

        if (_netplay is not null)
        {
            UpdateSlowMotionUi();
            ShowOsd("Slow motion is disabled during netplay.", OsdSeverity.Warning);
            return;
        }

        if (_runner is null || _machine is null)
        {
            UpdateSlowMotionUi();
            StatusText.Text = "Open a 3DO BIOS before using slow motion.";
            ShowOsd("Open a 3DO BIOS before using slow motion.", OsdSeverity.Warning);
            return;
        }

        if (factor > 1)
        {
            if (IsHardcoreBlocked("Slow motion"))
            {
                UpdateSlowMotionUi();
                return;
            }

            CancelFastForward();
            if (_mp4Recorder is not null)
            {
                StopMp4Recording();
                ShowOsd("MP4 recording stopped for slow motion.", OsdSeverity.Warning);
            }
        }

        _runner.SlowMotionFactor = factor;
        UpdateSlowMotionUi();
        bool stretchedAudio = factor == 2
            && _audioTimeStretchEnabled
            && _audio is not null;
        switch (factor)
        {
            case 2:
                StatusText.Text = "Slow motion 0.5x.";
                ShowOsd(stretchedAudio
                    ? "Slow motion 0.5x. Audio is time-stretched."
                    : "Slow motion 0.5x. Audio is muted.");
                break;
            case 4:
                StatusText.Text = "Slow motion 0.25x.";
                ShowOsd("Slow motion 0.25x. Audio is muted.");
                break;
            default:
                StatusText.Text = "Slow motion off.";
                ShowOsd("Slow motion off.");
                break;
        }
    }

    private void CycleSlowMotion()
    {
        int current = _runner?.SlowMotionFactor ?? 1;
        SetSlowMotion(current switch
        {
            2 => 4,
            4 => 1,
            _ => 2,
        });
    }

    private void UpdateSlowMotionUi()
    {
        int factor = _runner?.SlowMotionFactor ?? 1;
        if (SlowMotionHalfMenuItem is not null)
        {
            SlowMotionHalfMenuItem.IsChecked = factor == 2;
        }

        if (SlowMotionQuarterMenuItem is not null)
        {
            SlowMotionQuarterMenuItem.IsChecked = factor == 4;
        }

        if (QuickMenuSlowMotionButton is not null)
        {
            QuickMenuSlowMotionButton.Content = factor switch
            {
                2 => "Slow Motion (0.5x)",
                4 => "Slow Motion (0.25x)",
                _ => "Slow Motion",
            };
        }
    }

    private void ResetMachine()
    {
        CancelFastForward();
        _runner?.Invoke(() =>
        {
            _machine?.Reset();
            _achievements?.ResetRuntime();
        });
        StatusText.Text = "Reset.";
        ShowOsd("Console reset.");
        _logger.ForCategory(LogCategory.Machine).Information("Machine reset.");
    }

    private void OnSaveState(object? sender, RoutedEventArgs e)
    {
        SaveStateToCurrentSlot();
    }

    private bool IsRetroAchievementsHardcore =>
        string.IsNullOrEmpty(_patchSetHash)
        && _achievements is { } service
        && service.State.Enabled
        && service.State.Hardcore;

    private void SyncInputAssists(bool showNotice)
    {
        bool disabled = IsRetroAchievementsHardcore;
        if (_input.AssistsDisabled == disabled)
        {
            return;
        }

        if (disabled && showNotice && _input.HasAssistBindings)
        {
            ShowOsd(
                "Turbo and macros are disabled in RetroAchievements hardcore mode.",
                OsdSeverity.Warning);
        }

        _input.AssistsDisabled = disabled;
    }

    private bool IsHardcoreBlocked(string feature)
    {
        if (!IsRetroAchievementsHardcore)
        {
            return false;
        }

        string message = $"{feature} is disabled in RetroAchievements hardcore mode.";
        StatusText.Text = message;
        ShowOsd(message, OsdSeverity.Warning);
        return true;
    }

    private void SaveStateToCurrentSlot()
    {
        if (_machine is null)
        {
            StatusText.Text = "Nothing to save.";
            ShowOsd("Nothing to save.", OsdSeverity.Warning);
            return;
        }

        var slot = _slots.CurrentSlot;
        try
        {
            _runner!.Invoke(() =>
            {
                var discHash = _gameId;
                _slots.Save(
                    _machine,
                    discHash,
                    _gameName,
                    slot,
                    retroAchievementsState: _achievements?.ExportProgress(),
                    patchSetHash: _patchSetHash);
            });
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            StatusText.Text = $"State could not be saved: {exception.Message}";
            ShowOsd($"State save failed: {exception.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "State save to slot {Slot} failed.",
                slot + 1);
            return;
        }

        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"State saved: slot {slot + 1} ({_gameName}).";
        ShowOsd($"State saved: slot {slot + 1}", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.State).Information(
            "State saved to slot {Slot} ({Game}).",
            slot + 1,
            _gameName);
        RefreshContinueShelf();
    }

    private void OnLoadState(object? sender, RoutedEventArgs e)
    {
        LoadStateFromCurrentSlot();
    }

    private void LoadStateFromCurrentSlot()
    {
        LoadSaveSlot(_slots.CurrentSlot);
    }

    private void LoadSaveSlot(int slot, SaveStateSlotManager? manager = null)
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop the netplay session before loading a state.", OsdSeverity.Warning);
            return;
        }

        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Save states are disabled in RetroAchievements hardcore mode.";
            ShowOsd("Save states are disabled in RetroAchievements hardcore mode.", OsdSeverity.Warning);
            return;
        }

        SaveStateSlotManager source = manager ?? _slots;
        if (_machine is null || !source.Exists(slot))
        {
            StatusText.Text = $"Slot {slot + 1} is empty.";
            ShowOsd($"Slot {slot + 1} is empty.", OsdSeverity.Warning);
            return;
        }

        Exception? loadError = null;
        _runner!.Invoke(() =>
        {
            try
            {
                source.LoadWithProgress(
                    _machine,
                    slot,
                    _gameId,
                    out byte[]? achievementsProgress,
                    _patchSetHash);
                _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
                _input.Reset();
                if (achievementsProgress is null
                    || _achievements?.ImportProgress(achievementsProgress) != true)
                {
                    _achievements?.ResetRuntime();
                }
            }
            catch (Exception exception) when (exception is InvalidStateException
                or IOException
                or InvalidDataException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                loadError = exception;
            }
        });
        if (loadError is not null)
        {
            StatusText.Text = $"State could not be loaded: {loadError.Message}";
            ShowOsd($"State load failed: {loadError.Message}", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                loadError,
                "State load from slot {Slot} failed.",
                slot + 1);
            return;
        }

        ResetFrameInterpolation();
        if (_machine.StateWarnings.Count > 0)
        {
            StatusText.Text = $"State loaded with warnings: {string.Join(" ", _machine.StateWarnings)}";
            ShowOsd($"State loaded with warnings: {string.Join(" ", _machine.StateWarnings)}", OsdSeverity.Warning);
            // A state saved with a different BIOS, disc, option set, or clock loads
            // successfully with warnings; that is a user condition, not a defect.
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "State loaded from slot {Slot} with warnings: {Warnings}",
                slot + 1,
                string.Join(" ", _machine.StateWarnings));
        }
        else if (_machine.StateNotes.Count > 0)
        {
            // Version drift is informational: the state loaded completely.
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.State).Information(
                "State loaded from slot {Slot} with notes: {Notes}",
                slot + 1,
                string.Join(" ", _machine.StateNotes));
        }
        else
        {
            StatusText.Text = $"State loaded: slot {slot + 1}.";
            ShowOsd($"State loaded: slot {slot + 1}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.State).Information("State loaded from slot {Slot}.", slot + 1);
        }

        // The slot manager now points at the loaded slot, so the quick-save shortcut and
        // the slot badge stay in sync with the state the user just resumed.
        if (!ReferenceEquals(source, _slots))
        {
            _slots.Select(slot);
        }

        UpdateSlotText();
        PersistSlot();
    }

    private void OnResumeAutoSave(object? sender, RoutedEventArgs e)
    {
        if (TryResumeAutoSave(announce: true) && !_running)
        {
            StartEmulation(showGameView: true);
        }
    }

    private void OnDeleteAutoSave(object? sender, RoutedEventArgs e)
    {
        try
        {
            var removed = _autoSave.Delete();
            _lastAutoSaveFrame = -1;
            StatusText.Text = removed ? "Autosave deleted." : "There is no autosave to delete.";
            ShowOsd(StatusText.Text, removed ? OsdSeverity.Success : OsdSeverity.Warning);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"The autosave could not be deleted: {exception.Message}";
            ShowOsd(StatusText.Text, OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "The autosave could not be deleted.");
        }

        UpdateAutoSaveMenu();
        RefreshContinueShelf();
    }

    /// <summary>
    /// Loads the rolling autosave when its disc and BIOS hashes match the current machine.
    /// </summary>
    /// <param name="announce">Whether to report success or refusal in the status line and OSD.</param>
    /// <param name="source">Optional autosave manager to read instead of the current game's autosave.</param>
    /// <returns><see langword="true"/> when a state was loaded.</returns>
    private bool TryResumeAutoSave(bool announce, AutoSaveManager? source = null)
    {
        AutoSaveManager autoSave = source ?? _autoSave;
        if (_machine is null || _runner is null)
        {
            if (announce)
            {
                StatusText.Text = "Open a disc before resuming an autosave.";
            }

            return false;
        }

        if (IsRetroAchievementsHardcore)
        {
            if (announce)
            {
                StatusText.Text = "Autosave restore is disabled in RetroAchievements hardcore mode.";
                ShowOsd(StatusText.Text, OsdSeverity.Warning);
            }

            return false;
        }

        if (!autoSave.Exists)
        {
            if (announce)
            {
                StatusText.Text = "No autosave is available.";
            }

            return false;
        }

        var result = new AutoSaveLoadResult(false, "The autosave could not be restored.");
        try
        {
            _runner.Invoke(() =>
            {
                result = autoSave.TryLoad(
                    _machine,
                    _gameId,
                    _biosMd5,
                    out byte[]? progress,
                    _patchSetHash);
                if (result.Loaded)
                {
                    _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
                    if (progress is null || _achievements?.ImportProgress(progress) != true)
                    {
                        _achievements?.ResetRuntime();
                    }
                }
            });
        }
        catch (InvalidOperationException exception)
        {
            if (announce)
            {
                StatusText.Text = $"The autosave could not be restored: {exception.Message}";
                ShowOsd(StatusText.Text, OsdSeverity.Warning);
            }

            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "The autosave could not be restored because the core is stopping.");
            return false;
        }

        if (!result.Loaded)
        {
            if (announce)
            {
                StatusText.Text = result.Message;
                ShowOsd(StatusText.Text, OsdSeverity.Warning);
            }

            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                "Autosave restore refused: {Reason}",
                result.Message);
            return false;
        }

        _lastAutoSaveFrame = _machine.FramesExecuted;
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        RefreshOverscanSettings();
        _autoCrop.Reset();
        UpdateAutoSaveMenu();
        if (announce)
        {
            StatusText.Text = result.Message;
            ShowOsd(
                result.Message,
                _machine.StateWarnings.Count == 0 ? OsdSeverity.Success : OsdSeverity.Warning);
        }

        _logger.ForCategory(LogCategory.State).Information(
            "Autosave restored at frame {Frame} for {Game}.",
            _machine.FramesExecuted,
            _gameName);
        return true;
    }

    private bool TryLoadLastManualSlot()
    {
        if (_machine is null || string.IsNullOrWhiteSpace(_gameId))
        {
            return false;
        }

        SaveStateSlotInfo? newest = _slots.List()
            .Where(slot => slot.Exists
                && slot.SavedAtUtc is not null
                && string.Equals(slot.GameId, _gameId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(slot => slot.SavedAtUtc)
            .FirstOrDefault();
        if (newest is null)
        {
            return false;
        }

        SaveStateSlotInfo? loaded = null;
        try
        {
            _runner!.Invoke(() =>
            {
                loaded = _slots.LoadWithProgress(
                    _machine,
                    newest.Slot,
                    _gameId,
                    out byte[]? progress,
                    _patchSetHash);
                _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
                _input.Reset();
                if (progress is null || _achievements?.ImportProgress(progress) != true)
                {
                    _achievements?.ResetRuntime();
                }
            });
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidStateException
            or ArgumentException
            or InvalidOperationException)
        {
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Debug(
                exception,
                "The newest manual save slot could not be loaded when the disc opened.");
            return false;
        }

        if (loaded is null)
        {
            return false;
        }

        _lastAutoSaveFrame = _machine.FramesExecuted;
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        _logger.ForCategory(LogCategory.State).Information(
            "Loaded manual save slot {Slot} ({Name}) at frame {Frame} when {Game} opened.",
            loaded.Slot,
            loaded.DisplayName,
            _machine.FramesExecuted,
            _gameName);
        ShowOsd($"Loaded slot {loaded.DisplaySlot} ({loaded.DisplayName}).");
        return true;
    }

    private void TryWriteIntervalAutoSave()
    {
        if (!_settings.AutoSaveEnabled
            || !_running
            || _machine is null
            || _disc is null
            || IsRetroAchievementsHardcore
            || _movieRecorder is not null
            || _moviePlaybackSource is not null)
        {
            return;
        }

        if (DateTimeOffset.UtcNow - _lastAutoSaveUtc
            < TimeSpan.FromSeconds(_settings.ResolveAutoSaveIntervalSeconds()))
        {
            return;
        }

        WriteAutoSave("interval");
    }

    /// <summary>
    /// Writes the rolling autosave when the feature is enabled and a disc is loaded.
    /// </summary>
    /// <param name="reason">Short reason used in the log: pause, exit, or interval.</param>
    private void WriteAutoSave(string reason)
    {
        if (!_settings.AutoSaveEnabled
            || !_gameSessionActive
            || _machine is null
            || _disc is null
            || _runner is null
            || _machine.Cdrom.OdeSaveStateBlocked
            || IsRetroAchievementsHardcore
            || _movieRecorder is not null
            || _moviePlaybackSource is not null)
        {
            return;
        }

        if (_machine.FramesExecuted == _lastAutoSaveFrame && _autoSave.Exists)
        {
            return;
        }

        try
        {
            byte[]? progress = _achievements?.ExportProgress();
            _runner.Invoke(() => _autoSave.Save(
                _machine,
                _gameId,
                _gameName,
                progress,
                _patchSetHash));
            _lastAutoSaveFrame = _machine.FramesExecuted;
            _lastAutoSaveUtc = DateTimeOffset.UtcNow;
            UpdateAutoSaveMenu();
            RefreshContinueShelf();
            _logger.ForCategory(LogCategory.State).Information(
                "Autosave written on {Reason} at frame {Frame} for {Game}.",
                reason,
                _lastAutoSaveFrame,
                _gameName);
        }
        catch (Exception exception) when (exception is InvalidStateException
            or IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            // The autosave is a convenience copy. A failed write must never block a pause or exit.
            _lastAutoSaveUtc = DateTimeOffset.UtcNow;
            _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                exception,
                "Autosave failed on {Reason}.",
                reason);
        }
    }

    private void UpdateAutoSaveMenu()
    {
        var available = _autoSave.Exists;
        ResumeAutoSaveMenuItem.IsEnabled = available
            && _machine is not null
            && !IsRetroAchievementsHardcore;
        DeleteAutoSaveMenuItem.IsEnabled = available;
    }

    private void OnPreviousSlot(object? sender, RoutedEventArgs e)
    {
        SelectPreviousSlot();
    }

    private void SelectPreviousSlot()
    {
        _slots.Previous();
        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"Selected slot {_slots.CurrentSlot + 1}.";
        ShowOsd($"Selected slot {_slots.CurrentSlot + 1}");
    }

    private void OnNextSlot(object? sender, RoutedEventArgs e)
    {
        SelectNextSlot();
    }

    private void SelectNextSlot()
    {
        _slots.Next();
        PersistSlot();
        UpdateSlotText();
        StatusText.Text = $"Selected slot {_slots.CurrentSlot + 1}.";
        ShowOsd($"Selected slot {_slots.CurrentSlot + 1}");
    }

    private void PersistSlot()
    {
        _settings.SaveSlot = _slots.CurrentSlot;
        AppSettingsStore.Save(_settings);
    }

    private void UpdateSlotText()
    {
        SlotText.Text = $"Slot {_slots.CurrentSlot + 1}/{_slots.SlotCount}";
    }

    /// <summary>
    /// Recreates the slot and autosave managers for the current game after a disc open, a
    /// save-directory change, or a slot-count change.
    /// </summary>
    private void RefreshSaveStateManagers()
    {
        _settings.SaveDirectory = _settings.ResolveSaveDirectory();
        _settings.SaveSlotCount = Math.Clamp(_settings.SaveSlotCount, 1, 100);
        SaveStateLayout.MigrateLegacyLayout(_settings.SaveDirectory);
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            _slots = new SaveStateSlotManager(_settings.SaveDirectory, _settings.SaveSlotCount);
            _autoSave = new AutoSaveManager(_settings.SaveDirectory);
        }
        else
        {
            _slots = SaveStateSlotManager.ForGame(
                _settings.SaveDirectory,
                _gameId,
                _settings.SaveSlotCount);
            _autoSave = AutoSaveManager.ForGame(_settings.SaveDirectory, _gameId);
        }

        _slots.Select(Math.Clamp(_settings.SaveSlot, 0, _slots.SlotCount - 1));
        _lastAutoSaveFrame = -1;
        _lastAutoSaveUtc = DateTimeOffset.UtcNow;
        UpdateSlotText();
        UpdateAutoSaveMenu();
    }

    private void OnDiagnosticsBundleAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(SaveDiagnosticsBundleAsync, "saving a diagnostics bundle");
    }

    private async Task SaveDiagnosticsBundleAsync()
    {
        var files = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save 5DO diagnostics bundle",
            SuggestedFileName = $"5do-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
            DefaultExtension = "zip",
            FileTypeChoices =
            [
                new FilePickerFileType("Zip archive") { Patterns = ["*.zip"] },
            ],
        }).ConfigureAwait(true);
        var path = files?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string? statePath = null;
        string? framePath = null;
        string? hardwarePath = null;
        try
        {
            if (_machine is not null)
            {
                var prefix = Path.Combine(Path.GetTempPath(), $"5do-diagnostics-{Guid.NewGuid():N}");
                statePath = prefix + ".state";
                framePath = prefix + ".png";
                hardwarePath = prefix + ".hardware.json";
                FiveDoMachine machine = _machine;
                _runner?.Invoke(() =>
                {
                    machine.SaveStateToFile(
                        statePath,
                        _gameId,
                        patchSetHash: _patchSetHash);
                    File.WriteAllText(
                        hardwarePath,
                        HardwareInspectorSnapshot.Capture(machine).ToJson(),
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                });
                SaveNativeScreenshot(framePath, ScreenshotFormat.Png);
            }

            DiagnosticsBundleResult result = DiagnosticsBundle.Create(
                path,
                new DiagnosticsBundleOptions
                {
                    SettingsPath = AppSettingsStore.DefaultPath,
                    LogDirectory = LogPaths.GetLogDirectory(),
                    StatePath = statePath,
                    FramePath = framePath,
                    HardwareSnapshotPath = hardwarePath,
                    Notes = $"game={_gameName}; id={_gameId}; running={_running}; "
                        + $"frames={_machine?.FramesExecuted}; version={FiveDoVersion.Version}",
                });
            StatusText.Text =
                $"Diagnostics bundle: {result.Path} ({result.Entries.Count} entries, {result.ScrubHits} scrubbed).";
            ShowOsd(
                $"Diagnostics bundle saved: {Path.GetFileName(result.Path)}",
                OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Host).Information(
                "Diagnostics bundle written: {Path} ({Entries} entries, {Scrubs} scrubs).",
                result.Path,
                result.Entries.Count,
                result.ScrubHits);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            StatusText.Text = $"Diagnostics bundle failed: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Error(
                exception,
                "Diagnostics bundle failed.");
            ShowError("Diagnostics bundle", exception.Message);
        }
        finally
        {
            foreach (var temporary in new[] { statePath, framePath, hardwarePath })
            {
                if (string.IsNullOrWhiteSpace(temporary))
                {
                    continue;
                }

                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Temporary evidence cleanup is best-effort.
                    _logger.ForCategory(LogCategory.Host).Debug(
                        exception,
                        "Temporary diagnostics file {Path} could not be removed.",
                        temporary);
                }
            }
        }
    }

    private void OnMovieEditorAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowMovieEditorAsync, "showing the movie editor");
    }

    private async Task ShowMovieEditorAsync()
    {
        if (IsHardcoreBlocked("The movie editor"))
        {
            return;
        }

        var window = new MovieEditorWindow();
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void OnInputTimelineAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowInputTimelineAsync, "showing the input timeline");
    }

    private async Task ShowInputTimelineAsync()
    {
        if (IsHardcoreBlocked("The input timeline"))
        {
            return;
        }

        var window = new InputTimelineWindow();
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void OnRecordAudioAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ToggleAudioRecordingAsync, "recording audio");
    }

    private async Task ToggleAudioRecordingAsync()
    {
        if (_audioRecorder is not null)
        {
            StopAudioRecording();
            return;
        }

        if (_machine is null)
        {
            ShowOsd("Boot a disc before recording audio.", OsdSeverity.Warning);
            return;
        }

        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : SanitizeFileName(_gameName);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record audio",
            SuggestedFileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.wav",
            DefaultExtension = "wav",
            FileTypeChoices =
            [
                new FilePickerFileType("WAV audio") { Patterns = ["*.wav"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        WavAudioSink? recorder = null;
        try
        {
            recorder = new WavAudioSink(path);
            _audioRecorder = recorder;
            _audioRecordingPath = path;
            UpdateAudioSink();
            RecordAudioMenuItem.Header = "Stop Audio Recording";
            StatusText.Text = $"Recording audio: {path}.";
            ShowOsd($"Recording audio: {Path.GetFileName(path)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Audio).Information("Audio recording started: {Path}.", path);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException)
        {
            _audioRecorder = null;
            _audioRecordingPath = null;
            recorder?.Dispose();
            RecordAudioMenuItem.Header = "Record Audio...";
            ShowError("Audio recording", exception.Message);
            _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Error(
                exception,
                "Audio recording failed to start.");
        }
    }

    private void StopAudioRecording()
    {
        WavAudioSink? recorder = _audioRecorder;
        var path = _audioRecordingPath;
        _audioRecorder = null;
        _audioRecordingPath = null;
        if (recorder is null)
        {
            return;
        }

        try
        {
            UpdateAudioSink();
        }
        catch (InvalidOperationException exception)
        {
            // The core thread is stopping; keep the sink attached until it is safe to
            // detach rather than disposing a recorder that may still be in use.
            _audioRecorder = recorder;
            _audioRecordingPath = path;
            _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Warning(
                exception,
                "Audio recording could not be detached from the stopping core thread.");
            return;
        }

        long frames = recorder.SampleCount;
        recorder.Dispose();
        RecordAudioMenuItem.Header = "Record Audio...";
        if (path is not null)
        {
            var seconds = frames / (double)EmulatorConstants.SoundClock;
            StatusText.Text =
                $"Audio saved: {path} ({frames} samples, {seconds:F2} s).";
            ShowOsd($"Audio saved: {Path.GetFileName(path)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Audio).Information(
                "Audio recording saved: {Path} ({Frames} samples).",
                path,
                frames);
        }
    }

    private void UpdateAudioSink()
    {
        if (_runner is not null && _machine is not null && _runner.IsRunning)
        {
            _runner.Invoke(UpdateAudioSinkCore);
            return;
        }

        UpdateAudioSinkCore();
    }

    private void UpdateAudioSinkCore()
    {
        if (_machine is null)
        {
            return;
        }

        _machine.AudioSink = BuildAudioOutputSink();
    }

    private IAudioSink? BuildAudioOutputSink()
    {
        IAudioSink? live = _audio;
        if (live is not null && _audioChannelSwap)
        {
            live = new ChannelSwapAudioSink(live);
        }

        _audioTimeStretchSink = null;
        if (live is not null && _audioTimeStretchEnabled)
        {
            _audioTimeStretchSink = new TimeStretchAudioSink(
                live,
                Math.Clamp(_audioTimeStretchMaxSpeed, 1, 4));
            live = _audioTimeStretchSink;
        }

        IAudioSink? capture = _audioRecorder;
        if (_mp4Recorder is not null)
        {
            capture = capture is null
                ? _mp4Recorder.AudioSink
                : new TeeAudioSink(capture, _mp4Recorder.AudioSink);
        }

        return capture is null
            ? live
            : new LiveCaptureAudioSink(live, capture);
    }

    private void OnRecordGifAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ToggleGifRecordingAsync, "recording a GIF");
    }

    private async Task ToggleGifRecordingAsync()
    {
        if (_gifRecorder is not null)
        {
            StopGifRecording();
            return;
        }

        if (_mp4Recorder is not null)
        {
            ShowOsd("Stop MP4 recording first.", OsdSeverity.Warning);
            return;
        }

        if (_machine is null)
        {
            ShowOsd("Boot a disc before recording.", OsdSeverity.Warning);
            return;
        }

        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : SanitizeFileName(_gameName);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record GIF",
            SuggestedFileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.gif",
            DefaultExtension = "gif",
            FileTypeChoices =
            [
                new FilePickerFileType("Animated GIF") { Patterns = ["*.gif"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            _gifStream = new FileStream(path, FileMode.Create, FileAccess.Write);
            _gifRecorder = new GifRecorder(
                _gifStream,
                _machine.FramesPerSecond,
                targetFramesPerSecond: _settings.ResolveGifFrameRate());
            _gifPath = path;
            _gifPreviousFrameSkip = _settings.FrameSkip;
            if (_runner is not null)
            {
                _runner.FrameSkip = FrameSkipMode.Off;
                _runner.Invoke(() => _machine.FrameSink = _gifRecorder);
            }
            else
            {
                _machine.FrameSink = _gifRecorder;
            }

            RecordGifMenuItem.Header = "Stop GIF Recording";
            ShowOsd($"Recording GIF: {Path.GetFileName(path)}", OsdSeverity.Success);
            StatusText.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"Recording GIF: {path} ({_gifRecorder.CaptureFramesPerSecond:0.##} fps).");
            _logger.ForCategory(LogCategory.Video).Information(
                "GIF recording started: {Path} ({FramesPerSecond} fps).",
                path,
                _gifRecorder.CaptureFramesPerSecond);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _gifRecorder = null;
            _gifStream?.Dispose();
            _gifStream = null;
            _gifPath = null;
            RecordGifMenuItem.Header = "Record GIF...";
            ShowError("GIF recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "GIF recording failed to start.");
        }
    }

    private void StopGifRecording()
    {
        GifRecorder? recorder = _gifRecorder;
        FileStream? stream = _gifStream;
        var path = _gifPath;
        _gifRecorder = null;
        _gifStream = null;
        _gifPath = null;
        if (recorder is null)
        {
            return;
        }

        if (_machine is not null)
        {
            if (_runner is not null)
            {
                _runner.Invoke(() =>
                {
                    if (ReferenceEquals(_machine.FrameSink, recorder))
                    {
                        _machine.FrameSink = null;
                    }
                });
            }
            else if (ReferenceEquals(_machine.FrameSink, recorder))
            {
                _machine.FrameSink = null;
            }
        }

        recorder.Complete();
        stream?.Dispose();
        if (_runner is not null)
        {
            _runner.FrameSkip = _gifPreviousFrameSkip;
        }

        RecordGifMenuItem.Header = "Record GIF...";
        if (path is not null)
        {
            StatusText.Text = $"GIF saved: {path} ({recorder.CapturedFrames} frames, {recorder.Width}x{recorder.Height}).";
            ShowOsd($"GIF saved: {Path.GetFileName(path)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Video).Information(
                "GIF recording saved: {Path} ({Frames} frames).",
                path,
                recorder.CapturedFrames);
        }
    }

    private void OnRecordMp4Async(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ToggleMp4RecordingAsync, "recording an MP4");
    }

    private async Task ToggleMp4RecordingAsync()
    {
        if (_mp4Recorder is not null)
        {
            StopMp4Recording();
            return;
        }

        if (_gifRecorder is not null)
        {
            ShowOsd("Stop GIF recording first.", OsdSeverity.Warning);
            return;
        }

        if (_machine is null)
        {
            ShowOsd("Boot a disc before recording.", OsdSeverity.Warning);
            return;
        }

        if (Mp4Recorder.FindFfmpeg() is null)
        {
            string? installed = await FfmpegInstallWindow.ShowAsync(this).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(installed))
            {
                return;
            }
        }

        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : SanitizeFileName(_gameName);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record MP4",
            SuggestedFileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.mp4",
            DefaultExtension = "mp4",
            FileTypeChoices =
            [
                new FilePickerFileType("MP4 video") { Patterns = ["*.mp4"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Mp4Recorder? recorder = null;
        var previousFrameSkip = _runner?.FrameSkip ?? _settings.FrameSkip;
        try
        {
            RendererSettings presented = _settings.ToRendererSettings(_gameId);
            RendererSettings recordingRenderer = presented with
            {
                Aspect = AspectMode.Stretch,
                IntegerScale = false,
                FrameInterpolation = false,
                Vsync = false,
            };
            recorder = Mp4Recorder.Start(
                path,
                _machine.FramesPerSecond,
                _machine.RegionProfile.FieldRateNumerator,
                _machine.RegionProfile.FieldRateDenominator,
                0,
                new VideoRecordingSettings
                {
                    Backend = _settings.ResolveMp4Backend(),
                    Quality = _settings.ResolveMp4Quality(),
                    Codec = _settings.ResolveMp4Codec(),
                    BitrateKbps = _settings.ResolveMp4BitrateKbps(),
                    Resolution = _settings.ResolveMp4Resolution(),
                    FrameRate = _settings.ResolveMp4FrameRate(),
                },
                rendererSettings: recordingRenderer);
            _mp4Recorder = recorder;
            _mp4Path = path;
            _mp4PreviousFrameSkip = previousFrameSkip;
            if (_runner is not null)
            {
                _runner.FrameSkip = FrameSkipMode.Off;
                _runner.Invoke(() =>
                {
                    _machine.FrameSink = _mp4Recorder;
                    UpdateAudioSinkCore();
                });
            }
            else
            {
                _machine.FrameSink = recorder;
                UpdateAudioSinkCore();
            }

            RecordMp4MenuItem.Header = "Stop MP4 Recording";
            if (recorder.FallbackReason is { } fallbackReason)
            {
                ShowOsd("GPU recording unavailable; using FFmpeg.", OsdSeverity.Warning);
                _logger.ForCategory(LogCategory.Video).Information(
                    "MP4 recording backend fell back to FFmpeg: {Reason}",
                    fallbackReason);
            }

            ShowOsd($"Recording MP4: {Path.GetFileName(path)}", OsdSeverity.Success);
            StatusText.Text = $"Recording MP4: {path} ({recorder.DescribeSettings()}).";
            _logger.ForCategory(LogCategory.Video).Information(
                "MP4 recording started: {Path} ({Settings}, backend {Backend}).",
                path,
                recorder.DescribeSettings(),
                recorder.Backend);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            _mp4Recorder = null;
            _mp4Path = null;
            if (_machine is not null)
            {
                if (_runner is not null)
                {
                    _runner.Invoke(() =>
                    {
                        if (_machine.FrameSink is Mp4Recorder)
                        {
                            _machine.FrameSink = null;
                        }
                    });
                    _runner.FrameSkip = previousFrameSkip;
                }
                else if (_machine.FrameSink is Mp4Recorder)
                {
                    _machine.FrameSink = null;
                }
            }

            recorder?.Dispose();
            RecordMp4MenuItem.Header = "Record MP4...";
            ShowError("MP4 recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "MP4 recording failed to start.");
        }
    }

    private void StopMp4Recording()
    {
        Mp4Recorder? recorder = _mp4Recorder;
        var path = _mp4Path;
        if (recorder is null)
        {
            return;
        }

        if (_machine is not null)
        {
            try
            {
                if (_runner is not null && _runner.IsRunning)
                {
                    _runner.Invoke(() =>
                    {
                        if (_machine.FrameSink is Mp4Recorder)
                        {
                            _machine.FrameSink = null;
                        }
                    });
                }
                else if (_machine.FrameSink is Mp4Recorder)
                {
                    _machine.FrameSink = null;
                }
            }
            catch (InvalidOperationException exception)
            {
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    exception,
                    "MP4 recording could not be detached from the stopping core thread.");
                return;
            }
        }

        _mp4Recorder = null;
        _mp4Path = null;
        if (_runner is not null && _runner.IsRunning)
        {
            _runner.FrameSkip = _mp4PreviousFrameSkip;
        }

        try
        {
            UpdateAudioSink();
        }
        catch (InvalidOperationException exception)
        {
            _mp4Recorder = recorder;
            _mp4Path = path;
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "MP4 recording could not be detached from the stopping core thread.");
            return;
        }

        RecordMp4MenuItem.Header = "Record MP4...";
        if (recorder.CapturedFrames == 0)
        {
            recorder.Dispose();
            StatusText.Text = "MP4 recording canceled; no frames were captured.";
            ShowOsd("MP4 recording canceled; no frames were captured.", OsdSeverity.Warning);
            return;
        }

        try
        {
            recorder.Complete();
            if (path is not null)
            {
                VideoRecordingStats stats = recorder.Stats;
                StatusText.Text =
                    $"MP4 saved: {path} ({recorder.CapturedFrames} frames, {recorder.Width}x{recorder.Height}, {recorder.Backend}, {stats.DroppedFrames} dropped).";
                ShowOsd($"MP4 saved: {Path.GetFileName(path)}", OsdSeverity.Success);
                _logger.ForCategory(LogCategory.Video).Information(
                    "MP4 recording saved: {Path} ({Frames} frames, {Width}x{Height}, backend {Backend}, encoder {Encoder}, dropped {Dropped}, max queue {MaxQueue}, submit avg {AverageSubmit:F3} ms max {MaxSubmit:F3} ms, encode avg {AverageEncode:F3} ms max {MaxEncode:F3} ms).",
                    path,
                    recorder.CapturedFrames,
                    recorder.Width,
                    recorder.Height,
                    recorder.Backend,
                    recorder.Encoder,
                    stats.DroppedFrames,
                    stats.MaxQueueDepth,
                    stats.AverageSubmitMilliseconds,
                    stats.MaxSubmitMilliseconds,
                    stats.AverageEncodeMilliseconds,
                    stats.MaxEncodeMilliseconds);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ShowError("MP4 recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "MP4 recording failed to finish.");
        }
        finally
        {
            recorder.Dispose();
        }
    }

    private void OnGameMetadataAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(EditGameMetadataAsync, "editing game metadata");
    }

    private void OnGameSettingsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowGameSettingsAsync, "editing per-game settings");
    }

    private async Task ShowGameSettingsAsync()
    {
        LibraryItem? selected = LibraryView.IsVisible ? SelectedLibraryItem() : null;
        string gameId;
        string gameName;
        if (selected is not null)
        {
            if (string.IsNullOrWhiteSpace(selected.Entry.GameId))
            {
                ShowError(
                    "Per-Game Settings",
                    "This game has no 3DO game ID yet; boot it once so the library can identify it.");
                return;
            }

            gameId = selected.Entry.GameId;
            gameName = selected.Name;
        }
        else if (!string.IsNullOrWhiteSpace(_gameId))
        {
            gameId = _gameId;
            gameName = _gameName;
        }
        else
        {
            ShowError("Per-Game Settings", "Select a game in the library or open one before editing its settings.");
            return;
        }

        var window = new GameSettingsWindow(_settings, gameId, gameName);
        if (await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            StatusText.Text = selected is not null
                ? $"Per-game settings saved for {gameName}. Restart the disc to apply them."
                : "Per-game settings saved. Restart the disc to apply them.";
            ShowOsd("Per-game settings saved.", OsdSeverity.Success);
        }
    }

    private void OnManageLibraryDataAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ManageLibraryDataAsync, "managing game data");
    }

    private async Task ManageLibraryDataAsync()
    {
        LibraryItem? item = SelectedLibraryItem();
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        GameLibraryEntry entry = _libraryMetadata.Apply(_libraryState.Apply(item.Entry));
        var service = new GameDataService(GameDataOptions.FromSettings(_settings));
        var window = new GameDataWindow(
            service,
            GameDataGame.FromEntry(entry),
            _allGames.Select(candidate => GameDataGame.FromEntry(candidate.Entry)));
        await window.ShowDialog(this).ConfigureAwait(true);
        if (service.ConsumeSettingsChanged())
        {
            AppSettingsStore.Save(_settings);
        }

        if (window.ConsumeChanged())
        {
            LibraryState fresh = LibraryStateStore.Load();
            _libraryState.Games = fresh.Games;
            _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
            RefreshLibraryDecorations();
        }
    }

    private void OnLibraryFiltersAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowLibraryFiltersAsync, "editing library filters");
    }

    private async Task ShowLibraryFiltersAsync()
    {
        LibraryFacetOptions options = LibraryFacetOptions.Create(
            _allGames.Select(item => item.Entry),
            _libraryState.AllCollections());
        var window = new LibraryFiltersWindow(options, _libraryFacets);
        LibraryFacets? result = await window.ShowDialog<LibraryFacets?>(this).ConfigureAwait(true);
        if (result is null)
        {
            return;
        }

        _libraryFacets = result;
        var filters = Localizer.Translate("ui.filters");
        LibraryFiltersButton.Content = result.IsEmpty ? filters : $"{filters} ({result.Count})";
        ApplyLibraryFilter();
    }

    private void OnLibraryDetailsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowLibraryDetailsAsync, "showing game details");
    }

    private async Task ShowLibraryDetailsAsync()
    {
        LibraryItem? item = SelectedLibraryItem();
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        await ShowLibraryDetailsForAsync(item).ConfigureAwait(true);
    }

    private async Task ShowLibraryDetailsForAsync(LibraryItem item)
    {
        var window = new GameDetailsWindow(
            item,
            _libraryState,
            _settings.ResolveLibraryMetadataPath(),
            _settings.SaveDirectory,
            _settings.ResolveScreenshotDirectory(),
            _settings.SaveSlotCount,
            _allGames.Select(candidate => candidate.Entry),
            _settings.CreateRetroAchievementsSettings(),
            _settings);
        bool boot = await window.ShowDialog<bool>(this).ConfigureAwait(true);
        bool organizationChanged = window.ConsumeOrganizationChanged();
        bool metadataChanged = window.ConsumeMetadataChanged();
        if (organizationChanged)
        {
            LibraryStateStore.Save(_libraryState);
        }

        if (metadataChanged)
        {
            _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
        }

        if (organizationChanged || metadataChanged)
        {
            RefreshLibraryDecorations();
        }

        if (boot)
        {
            (string? playPath, IReadOnlyList<string>? playlistPaths) = window.ConsumePlayback();
            string bootPath = playPath ?? item.Path;
            if (playlistPaths is { Count: > 1 })
            {
                string[] paths = playlistPaths.ToArray();
                var entries = paths
                    .Select(path => new DiscPlaylistEntry(
                        path,
                        Path.GetFileNameWithoutExtension(path)))
                    .ToArray();
                DiscPlaylist playlist = DiscPlaylist.Create(entries);
                int selected = Array.FindIndex(
                    paths,
                    path => string.Equals(path, bootPath, StringComparison.OrdinalIgnoreCase));
                playlist.Select(Math.Max(0, selected));
                if (OpenDiscPath(
                        bootPath,
                        autoStart: true,
                        preservePlaylist: true,
                        loadManualSlot: true))
                {
                    _playlist = playlist;
                    _playlistPath = null;
                    ShowOsd(
                        $"Loaded {playlist.Count}-disc set: {Path.GetFileNameWithoutExtension(bootPath)}.",
                        OsdSeverity.Success);
                }
            }
            else
            {
                OpenDiscPath(bootPath, autoStart: true, loadManualSlot: true);
            }
        }
    }

    private void OnRandomGame(object? sender, RoutedEventArgs e)
    {
        if (_filteredGames.Count == 0)
        {
            StatusText.Text = "No games are available to choose from.";
            return;
        }

        LibraryItem item = _filteredGames[Random.Shared.Next(_filteredGames.Count)];
        AsyncEvent.Run(() => ShowLibraryDetailsForAsync(item), "showing a random game");
    }

    private async Task EditGameMetadataAsync()
    {
        if (string.IsNullOrWhiteSpace(_gameId) && string.IsNullOrWhiteSpace(_settings.DiscPath))
        {
            ShowOsd("Open a disc before editing metadata.", OsdSeverity.Warning);
            return;
        }

        var window = new GameMetadataWindow(
            _gameId,
            _settings.DiscPath,
            _settings.ResolveLibraryMetadataPath(),
            _gameName,
            _libraryState);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        if (window.ConsumeNotesChanged())
        {
            LibraryStateStore.Save(_libraryState);
        }

        _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
        RefreshLibraryDecorations();
        if (_settings.LibraryFolders.Count > 0)
        {
            await RefreshLibraryAsync().ConfigureAwait(true);
        }

        ShowOsd("Game metadata saved.", OsdSeverity.Success);
    }

    private void OnScreenshotGalleryAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowScreenshotGalleryAsync, "showing the screenshot gallery");
    }

    private async Task ShowScreenshotGalleryAsync()
    {
        var window = new ScreenshotGalleryWindow(_settings.ResolveScreenshotDirectory());
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void OnScreenshot(object? sender, RoutedEventArgs e)
    {
        CaptureScreenshot();
    }

    private void CaptureScreenshot()
    {
        CaptureScreenshot(label: null, quiet: false);
    }

    /// <summary>
    /// Captures a screenshot through the active presenter.
    /// </summary>
    /// <param name="label">Optional file-name label.</param>
    /// <param name="quiet">Suppresses the OSD and status line.</param>
    /// <param name="captured">Receives the written path; the OpenGL path calls it asynchronously.</param>
    /// <returns><see langword="true"/> when a capture was started or written.</returns>
    private bool CaptureScreenshot(string? label, bool quiet, Action<string>? captured = null)
    {
        if (_machine is null)
        {
            if (!quiet)
            {
                ShowOsd("Boot a disc before taking a screenshot.", OsdSeverity.Warning);
            }

            return false;
        }

        var directory = _settings.ResolveScreenshotDirectory();
        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : SanitizeFileName(_gameName);
        var labelPart = string.IsNullOrWhiteSpace(label) ? string.Empty : $"-{SanitizeFileName(label)}";
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        ScreenshotFormat format = _settings.ScreenshotFormat;
        var extension = format switch
        {
            ScreenshotFormat.Jpeg => ".jpg",
            ScreenshotFormat.Webp => ".webp",
            _ => ".png",
        };
        var baseName = $"{name}-{stamp}{labelPart}-f{_machine.FramesExecuted:D6}";
        var path = ResolveUniquePath(directory, baseName, extension);
        var nativePath = Path.Combine(
            directory,
            Path.GetFileNameWithoutExtension(path) + "-native" + extension);
        if (_direct3DPresenter && Direct3DVideo.TryCapture(out byte[]? direct3DPixels, out int direct3DWidth, out int direct3DHeight))
        {
            if (!TryWriteScreenshot(path, () => ScreenshotEncoder.WriteBgra(direct3DPixels, direct3DWidth, direct3DHeight, path, format)))
            {
                return false;
            }

            if (_settings.SaveNativeScreenshot)
            {
                SaveNativeScreenshot(nativePath, format);
            }

            ReportScreenshot(path, quiet: quiet);
            captured?.Invoke(path);
            return true;
        }

        if (_rendererKind == VideoRendererKind.OpenGl && Video.IsOpenGlAvailable && !_openGlDisabled)
        {
            Video.CaptureCompleted += OnCaptured;
            Video.RequestCapture();
            if (!quiet)
            {
                StatusText.Text = "Capturing screenshot...";
            }

            return true;

            void OnCaptured(object? sender, CaptureCompletedEventArgs e)
            {
                Video.CaptureCompleted -= OnCaptured;
                if (!TryWriteScreenshot(path, () => ScreenshotEncoder.WriteBgra(e.Pixels, e.Width, e.Height, path, format)))
                {
                    return;
                }

                if (_settings.SaveNativeScreenshot)
                {
                    SaveNativeScreenshot(nativePath, format);
                }

                ReportScreenshot(path, quiet: quiet);
                captured?.Invoke(path);
            }
        }

        if (SaveNativeScreenshot(path, format))
        {
            ReportScreenshot(path, fromCpuFrame: true, quiet: quiet);
            captured?.Invoke(path);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Writes a screenshot and its metadata, converting filesystem failures into an OSD
    /// warning instead of an unhandled UI-thread exception.
    /// </summary>
    private bool TryWriteScreenshot(string path, Action write)
    {
        try
        {
            write();
            WriteScreenshotMetadata(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            ReportScreenshotFailure(path, exception);
            return false;
        }
    }

    private void ReportScreenshot(string path, bool fromCpuFrame = false, bool quiet = false)
    {
        if (!quiet)
        {
            StatusText.Text = $"Screenshot: {path}";
            ShowOsd($"Screenshot: {Path.GetFileName(path)}", OsdSeverity.Success);
        }

        if (fromCpuFrame)
        {
            _logger.ForCategory(LogCategory.Host).Information(
                "Screenshot written from the CPU frame: {Path}.",
                path);
        }
        else
        {
            _logger.ForCategory(LogCategory.Host).Information("Screenshot written: {Path}.", path);
        }
    }

    private void ReportScreenshotFailure(string path, Exception exception)
    {
        StatusText.Text = $"Screenshot failed: {exception.Message}";
        ShowOsd("Screenshot could not be saved.", OsdSeverity.Warning);
        _logger.ForCategory(LogCategory.Host).WithoutBugReport().Error(
            exception,
            "Screenshot could not be written to {Path}.",
            path);
    }

    private void OnRecordInput(object? sender, RoutedEventArgs e)
    {
        if (RecordInputMenuItem.IsChecked)
        {
            StartInputRecording();
        }
        else
        {
            StopInputRecording(save: true);
        }
    }

    private void StartInputRecording()
    {
        if (IsHardcoreBlocked("Input recording"))
        {
            RecordInputMenuItem.IsChecked = false;
            return;
        }

        if (_machine is null || _runner is null)
        {
            RecordInputMenuItem.IsChecked = false;
            StatusText.Text = "Open a 3DO BIOS before recording input.";
            return;
        }

        var directory = string.IsNullOrWhiteSpace(_settings.SaveDirectory)
            ? AppSettingsStore.DefaultDirectory
            : _settings.SaveDirectory;
        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : SanitizeFileName(_gameName);
        var stamp = DateTime.Now.ToString(
            "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture);
        _inputRecordingPath = Path.Combine(directory, $"{name}-{stamp}-input.txt");
        _inputRecorder = new InputRecorder();
        _input.FrameProvider = () => _machine?.FramesExecuted ?? 0;
        _input.Recorder = _inputRecorder;
        StatusText.Text = $"Recording input to {_inputRecordingPath}.";
        _logger.ForCategory(LogCategory.Input).Information(
            "Input recording started: {Path}.",
            _inputRecordingPath);
    }

    private void StopInputRecording(bool save)
    {
        _input.Recorder = null;
        _input.FrameProvider = null;
        InputRecorder? recorder = _inputRecorder;
        var path = _inputRecordingPath;
        _inputRecorder = null;
        _inputRecordingPath = null;
        RecordInputMenuItem.IsChecked = false;
        if (!save || recorder is null || path is null)
        {
            return;
        }

        try
        {
            recorder.Save(path);
            StatusText.Text = $"Input recorded: {path} ({recorder.Frames} frames, {recorder.EntryCount} entries).";
            _logger.ForCategory(LogCategory.Input).Information(
                "Input recording saved: {Path} ({Frames} frames, {Entries} entries).",
                path,
                recorder.Frames,
                recorder.EntryCount);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText.Text = $"Input recording could not be saved: {exception.Message}";
            _logger.ForCategory(LogCategory.Input).WithoutBugReport().Warning(
                exception,
                "Input recording save failed: {Path}.",
                path);
        }
    }

    private void OnRecordMovieAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(StartMovieRecordingAsync, "starting movie recording");
    }

    private void OnPlayMovieAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(PlayMovieAsync, "playing a movie");
    }

    private void OnStopMovie(object? sender, RoutedEventArgs e)
    {
        StopMovie(save: true);
    }

    private async Task StartMovieRecordingAsync()
    {
        if (IsHardcoreBlocked("Movie recording"))
        {
            return;
        }

        if (_machine is null || _runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before recording a movie.";
            return;
        }

        if (_runner.RunAhead > 0)
        {
            StatusText.Text = "Disable run-ahead before recording a deterministic movie.";
            ShowOsd("Disable run-ahead before recording a movie.", OsdSeverity.Warning);
            return;
        }

        StopMovie(save: true);
        var suffix = _gameId.Length > 0
            ? _gameId[..Math.Min(8, _gameId.Length)]
            : "5do";
        var stamp = DateTime.Now.ToString(
            "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record 5DO Movie",
            SuggestedFileName = $"{SanitizeFileName(_gameName.Length > 0 ? _gameName : "5do")}-{suffix}-{stamp}.5domovie",
            DefaultExtension = "5domovie",
            FileTypeChoices = [new FilePickerFileType("5DO movie") { Patterns = ["*.5domovie"] }],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        _movieRecorder = new MovieRecorder();
        _movieRecordingPath = path;
        MovieRecorder recorder = _movieRecorder;
        _runner.Invoke(() =>
        {
            _movieStartFrame = _machine.FramesExecuted;
            using var state = new MemoryStream();
            _machine.SaveState(state, _gameId, patchSetHash: _patchSetHash);
            _movieStartState = state.ToArray();
            _movieRecordingSource = new MovieRecordingPbusSource(_input, recorder);
            _machine.PbusSource = _movieRecordingSource;
        });

        StopMovieMenuItem.IsEnabled = true;
        StatusText.Text = _running
            ? $"Recording movie to {path}."
            : $"Movie armed for {path}; start emulation to record.";
        _logger.ForCategory(LogCategory.Host).Information("Movie recording started: {Path}.", path);
    }

    private async Task PlayMovieAsync()
    {
        if (IsHardcoreBlocked("Movie playback"))
        {
            return;
        }

        if (_machine is null || _runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before playing a movie.";
            return;
        }

        if (_runner.RunAhead > 0)
        {
            StatusText.Text = "Disable run-ahead before playing a deterministic movie.";
            ShowOsd("Disable run-ahead before playing a movie.", OsdSeverity.Warning);
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Play 5DO Movie",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("5DO movie") { Patterns = ["*.5domovie"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is null)
        {
            return;
        }

        Movie movie;
        try
        {
            movie = MovieFile.Load(path);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or NotSupportedException
            or ArgumentException)
        {
            StatusText.Text = $"Movie could not be loaded: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Movie load failed: {Path}.",
                path);
            return;
        }

        StopMovie(save: true);
        if (!string.Equals(
                movie.Header.PatchSetHash ?? string.Empty,
                _patchSetHash,
                StringComparison.OrdinalIgnoreCase))
        {
            ShowOsd(
                "This movie was recorded with a different game patch set.",
                OsdSeverity.Warning);
        }

        if (!string.IsNullOrEmpty(movie.Header.GameId)
            && !string.IsNullOrEmpty(_gameId)
            && !string.Equals(movie.Header.GameId, _gameId, StringComparison.OrdinalIgnoreCase))
        {
            ShowOsd("This movie was recorded for a different disc.", OsdSeverity.Warning);
        }

        if (!string.IsNullOrEmpty(movie.Header.BiosMd5)
            && !string.IsNullOrEmpty(_biosMd5)
            && !string.Equals(movie.Header.BiosMd5, _biosMd5, StringComparison.OrdinalIgnoreCase))
        {
            ShowOsd("This movie was recorded with a different BIOS.", OsdSeverity.Warning);
        }

        Exception? movieStateError = null;
        _runner.Invoke(() =>
        {
            if (movie.State is not null)
            {
                try
                {
                    using var state = new MemoryStream(movie.State);
                    _machine.LoadState(state, _gameId, _patchSetHash);
                    _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
                    _input.Reset();
                    _achievements?.ResetRuntime();
                }
                catch (Exception exception) when (exception is InvalidStateException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or ArgumentException
                    or NotSupportedException)
                {
                    movieStateError = exception;
                    return;
                }
            }

            _moviePlaybackStartFrame = _machine.FramesExecuted;
            _moviePlaybackFrameSpan = movie.Header.EmulatedFrames ?? movie.FrameCount;
            Interlocked.Exchange(ref _moviePlaybackCompletionPosted, 0);
            _moviePlayback = movie;
            _moviePlaybackSource = new MoviePbusSource(movie);
            _machine.PbusSource = _moviePlaybackSource;
        });
        if (movieStateError is not null)
        {
            StatusText.Text = $"Movie state could not be loaded: {movieStateError.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                movieStateError,
                "Movie state load failed: {Path}.",
                path);
            return;
        }

        StopMovieMenuItem.IsEnabled = true;
        if (!_running)
        {
            StartEmulation(showGameView: true);
        }

        StatusText.Text = $"Playing movie {Path.GetFileName(path)} ({movie.FrameCount} frames).";
        _logger.ForCategory(LogCategory.Host).Information(
            "Movie playback started: {Path} ({Frames} frames).",
            path,
            movie.FrameCount);
    }

    private void StopMovie(bool save)
    {
        MovieRecorder? recorder = _movieRecorder;
        MoviePbusSource? playback = _moviePlaybackSource;
        MovieRecordingPbusSource? recording = _movieRecordingSource;
        var recordingPath = _movieRecordingPath;
        byte[]? startState = _movieStartState;
        var startFrame = _movieStartFrame;
        _movieRecorder = null;
        _movieRecordingSource = null;
        _moviePlaybackSource = null;
        _moviePlayback = null;
        _movieRecordingPath = null;
        _movieStartState = null;
        _moviePlaybackStartFrame = 0;
        _moviePlaybackFrameSpan = 0;
        Interlocked.Exchange(ref _moviePlaybackCompletionPosted, 0);
        StopMovieMenuItem.IsEnabled = false;

        void Detach()
        {
            if (_machine is not null
                && (ReferenceEquals(_machine.PbusSource, recording)
                    || ReferenceEquals(_machine.PbusSource, playback)))
            {
                _machine.PbusSource = _input;
            }
        }

        bool shouldSave = save && recorder is not null && recordingPath is not null && _machine is not null;
        if (shouldSave && recorder!.FrameCount == 0)
        {
            if (_runner is not null)
            {
                _runner.Invoke(Detach);
            }
            else
            {
                Detach();
            }

            StatusText.Text = "Movie canceled; no frames were recorded.";
            _logger.ForCategory(LogCategory.Host).Information(
                "Movie recording canceled without frames: {Path}.",
                recordingPath!);
            return;
        }

        MovieHeader? header = null;
        void Capture()
        {
            Detach();
            if (!shouldSave)
            {
                return;
            }

            header = new MovieHeader
            {
                GameName = _gameName.Length > 0 ? _gameName : null,
                GameId = _gameId.Length > 0 ? _gameId : null,
                DiscHash = _gameId.Length > 0 ? _gameId : null,
                DiscFile = string.IsNullOrWhiteSpace(_settings.DiscPath)
                    ? null
                    : Path.GetFileName(_settings.DiscPath),
                PatchSetHash = _patchSetHash.Length > 0 ? _patchSetHash : null,
                BiosMd5 = _biosMd5.Length > 0 ? _biosMd5 : null,
                BiosName = string.IsNullOrWhiteSpace(_settings.BiosPath)
                    ? null
                    : Path.GetFileNameWithoutExtension(_settings.BiosPath),
                StartFrame = startFrame,
                FrameCount = recorder!.FrameCount,
                EmulatedFrames = checked((int)(_machine!.FramesExecuted - startFrame)),
                FinalFrameHash = FrameHasher.Hash(_machine.Frame),
                FinalProgramCounter = _machine.Cpu.ProgramCounter,
                FinalStateHash = HashMachineState(_machine),
                HasState = startState is not null,
                Options = BuildMovieOptions(_machine),
            };
        }

        if (_machine is not null && _runner is not null && (recording is not null || playback is not null))
        {
            _runner.Invoke(Capture);
        }
        else if (shouldSave)
        {
            Capture();
        }

        if (!save || recorder is null || recordingPath is null || header is null)
        {
            return;
        }

        try
        {
            MovieFile.Save(recordingPath, recorder.Build(header, startState));
            StatusText.Text = $"Movie recorded: {recordingPath} ({recorder.FrameCount} frames).";
            _logger.ForCategory(LogCategory.Host).Information(
                "Movie recording saved: {Path} ({Frames} frames).",
                recordingPath,
                recorder.FrameCount);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            StatusText.Text = $"Movie could not be saved: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Movie save failed: {Path}.",
                recordingPath);
        }
    }

    private void UpdateMovieStatus()
    {
        MoviePbusSource? playback = _moviePlaybackSource;
        if (playback is null)
        {
            return;
        }

        if (_machine is null || _runner is null)
        {
            StopMovie(save: false);
            return;
        }

        if (Volatile.Read(ref _moviePlaybackCompletionPosted) != 0)
        {
            return;
        }

        int span = _moviePlaybackFrameSpan > 0 ? _moviePlaybackFrameSpan : playback.FrameCount;
        long played = _machine.FramesExecuted - _moviePlaybackStartFrame;
        if (played >= span && playback.IsFinished)
        {
            return;
        }

        ControllerState player1 = playback.CurrentControllers.Length > 0
            ? playback.CurrentControllers[0]
            : ControllerState.Empty;
        StatusText.Text =
            $"Movie {played}/{span}: "
            + $"{PbusDecoder.FormatButtons(player1)}";
    }

    private void CheckMoviePlaybackBoundaryOnCoreThread()
    {
        MoviePbusSource? playback = _moviePlaybackSource;
        Movie? movie = _moviePlayback;
        if (playback is null
            || movie is null
            || _machine is null
            || _runner is null
            || Volatile.Read(ref _moviePlaybackCompletionPosted) != 0)
        {
            return;
        }

        int span = _moviePlaybackFrameSpan > 0 ? _moviePlaybackFrameSpan : playback.FrameCount;
        long played = _machine.FramesExecuted - _moviePlaybackStartFrame;
        if (!playback.IsFinished || played < span)
        {
            return;
        }

        if (Interlocked.Exchange(ref _moviePlaybackCompletionPosted, 1) != 0)
        {
            return;
        }

        MovieVerification? verification = null;
        if (HasMovieCompletionEvidence(movie.Header))
        {
            try
            {
                MovieHeader header = movie.Header;
                uint? finalStateHash = header.FinalStateHash is null
                    ? null
                    : HashMachineState(_machine);
                verification = MovieVerifier.Verify(
                    header,
                    (int)Math.Clamp(played, 0, int.MaxValue),
                    FrameHasher.Hash(_machine.Frame),
                    _machine.Cpu.ProgramCounter,
                    finalStateHash,
                    _patchSetHash);
            }
            catch (Exception exception) when (exception is InvalidOperationException
                or ObjectDisposedException
                or IOException
                or ArgumentException)
            {
                _logger.ForCategory(LogCategory.Host).Debug(
                    exception,
                    "Movie playback verification could not run.");
            }
        }

        _runner.RequestPause();
        int capturedSpan = span;
        Dispatcher.UIThread.Post(() => CompleteMoviePlayback(
            movie,
            capturedSpan,
            verification));
    }

    private void CompleteMoviePlayback(
        Movie movie,
        int span,
        MovieVerification? verification)
    {
        if (!ReferenceEquals(_moviePlayback, movie) || _moviePlaybackSource is null)
        {
            return;
        }

        StopMovie(save: false);
        PauseEmulation(showLibrary: false);
        if (verification is null)
        {
            StatusText.Text = $"Movie finished ({span} frames; no completion evidence to verify).";
        }
        else if (verification.Ok)
        {
            StatusText.Text = $"Movie finished and verified ({span} frames).";
            _logger.ForCategory(LogCategory.Host).Information(
                "Movie playback verified: {Frames} frames.",
                span);
        }
        else
        {
            StatusText.Text = $"Movie finished with a mismatch: {verification.Summary}.";
            ShowOsd("Movie playback did not match its recorded evidence.", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                "Movie playback verification failed: {Summary}.",
                verification.Summary);
        }
    }

    private static bool HasMovieCompletionEvidence(MovieHeader header)
    {
        return header.FinalFrameHash is not null
            || header.FinalProgramCounter is not null
            || header.FinalStateHash is not null;
    }

    private static uint HashMachineState(FiveDoMachine machine)
    {
        using var stream = new MemoryStream();
        machine.SaveState(stream);
        return MovieHash.Fnv1a(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }

    private static Dictionary<string, string> BuildMovieOptions(FiveDoMachine machine)
    {
        EmulatorTuning tuning = machine.Tuning;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["profile"] = EmulationProfiles.Detect(tuning).ToString(),
            ["armTiming"] = tuning.ArmTiming.ToString(),
            ["clioTimers"] = tuning.ClioTimers.ToString(),
            ["celTiming"] = tuning.CelTiming.ToString(),
            ["cdromTiming"] = tuning.CdromTiming.ToString(),
            ["cdSpeed"] = tuning.CdSpeed.ToString(),
            ["memory"] = MemoryLayout.FormatCode(tuning.MemoryConfiguration),
            ["cpuClock"] = tuning.ArmClock.ToString(CultureInfo.InvariantCulture),
            ["randomSeed"] = tuning.RandomSeed?.ToString(CultureInfo.InvariantCulture) ?? "default",
            ["fixMode"] = $"0x{(uint)tuning.FixMode:x8}",
            ["highResolution"] = tuning.HighResolution.ToString(),
            ["trueHighResolution"] = tuning.TrueHighResolution.ToString(),
            ["operaDipir"] = tuning.OperaDipir.ToString(),
            ["operaSoftReset"] = tuning.OperaSoftReset.ToString(),
            ["swiHle"] = tuning.SwiHle.ToString(),
        };
    }

    private bool SaveNativeScreenshot(string path, ScreenshotFormat format)
    {
        if (_machine is null)
        {
            return false;
        }

        Exception? failure = null;
        _runner!.Invoke(() =>
        {
            try
            {
                VdlFrame source = _machine.Frame;
                if (TryResolvePresentationCrop(
                        source,
                        out var left,
                        out var top,
                        out var width,
                        out var height))
                {
                    var cropped = new VdlFrame();
                    cropped.CopyCroppedFrom(source, left, top, width, height);
                    source = cropped;
                }

                var frame = new FrameBuffer(source.SourceWidth, source.SourceHeight);
                FrameAssembler.Assemble(source, frame, frame.Width, frame.Height);
                ScreenshotEncoder.Write(frame, path, format);
                WriteScreenshotMetadata(path);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                failure = exception;
            }
        });

        if (failure is null)
        {
            return true;
        }

        ReportScreenshotFailure(path, failure);
        return false;
    }

    private void WriteScreenshotMetadata(string path)
    {
        try
        {
            var frame = _machine?.FramesExecuted ?? -1;
            DeinterlaceMode? mode = _machine?.Deinterlace;
            var woven = _machine?.IsWovenFrame ?? false;
            if (_runner is not null && _machine is not null)
            {
                _runner.Invoke(() =>
                {
                    frame = _machine.FramesExecuted;
                    mode = _machine.Deinterlace;
                    woven = _machine.IsWovenFrame;
                });
            }

            ScreenshotMetadata.Capture(
                    _settings.CreateEffectiveForGame(_gameId),
                    _gameName,
                    _gameId,
                    frame,
                    mode,
                    woven)
                .Save(path);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Screenshot metadata could not be written for {Path}.",
                path);
        }
    }

    internal static string ResolveUniquePath(string directory, string baseName, string extension)
    {
        var path = Path.Combine(directory, baseName + extension);
        for (var suffix = 2; File.Exists(path) || File.Exists(GetNativeSibling(path)); suffix++)
        {
            path = Path.Combine(directory, $"{baseName}-{suffix}{extension}");
        }

        return path;
    }

    private static string GetNativeSibling(string path)
    {
        return Path.Combine(
            Path.GetDirectoryName(path) ?? string.Empty,
            Path.GetFileNameWithoutExtension(path) + "-native" + Path.GetExtension(path));
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var buffer = value.ToCharArray();
        for (var i = 0; i < buffer.Length; i++)
        {
            if (Array.IndexOf(invalid, buffer[i]) >= 0)
            {
                buffer[i] = '-';
            }
        }

        return new string(buffer).Trim();
    }

    private void ShowError(string title, string message)
    {
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
        };
        ToolTip.SetTip(text, "Error details.");
        var close = new Button
        {
            Content = "Close",
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right,
        };
        ToolTip.SetTip(close, "Close this dialog.");
        var panel = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
        };
        panel.Children.Add(text);
        panel.Children.Add(close);
        var window = new Window
        {
            Title = title,
            Width = 480,
            Height = 220,
            Content = panel,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        close.Click += (_, _) => window.Close();
        _ = window.ShowDialog(this);
    }

    private void OnFullscreen(object? sender, RoutedEventArgs e)
    {
        ToggleFullscreen();
    }

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = WindowState.Normal;
            Cursor = null;
            SetChromeVisible(visible: true);
            return;
        }

        if (!EmulationView.IsVisible)
        {
            if (_machine is null || !_biosLoaded)
            {
                StatusText.Text = "Start a game to use fullscreen.";
                return;
            }

            ShowEmulationView();
        }

        EnterFullscreen();
    }

    private void RestoreWindowSize()
    {
        if (!_settings.RememberWindowGeometry)
        {
            return;
        }

        Width = Math.Max(MinWidth, _settings.WindowWidth);
        Height = Math.Max(MinHeight, _settings.WindowHeight);
        if (_settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void RestoreWindowPosition()
    {
        if (!_settings.RememberWindowGeometry
            || _settings.WindowX is not { } x
            || _settings.WindowY is not { } y)
        {
            return;
        }

        var position = new PixelPoint(x, y);
        foreach (Screen screen in Screens.All)
        {
            if (Contains(screen.Bounds, position))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = position;
                return;
            }
        }
    }

    private static bool Contains(PixelRect rectangle, PixelPoint point)
    {
        return point.X >= rectangle.X
            && point.Y >= rectangle.Y
            && point.X < rectangle.X + rectangle.Width
            && point.Y < rectangle.Y + rectangle.Height;
    }

    private void SaveWindowGeometry()
    {
        if (!_settings.RememberWindowGeometry)
        {
            return;
        }

        if (WindowState == WindowState.Normal)
        {
            double scale = UiScaleManager.Scale;
            _settings.WindowWidth = (int)Math.Max(MinWidth / scale, Math.Round(Width / scale));
            _settings.WindowHeight = (int)Math.Max(MinHeight / scale, Math.Round(Height / scale));
            _settings.WindowX = Position.X;
            _settings.WindowY = Position.Y;
            _settings.WindowMaximized = false;
        }
        else if (WindowState == WindowState.Maximized)
        {
            _settings.WindowMaximized = true;
        }
    }

    private void EnterFullscreenIfRequested()
    {
        if (Program.StartFullscreen || _settings.StartFullscreen)
        {
            EnterFullscreen();
        }
    }

    private void EnterFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            return;
        }

        if (_settings.FullscreenMonitor >= 0 && _settings.FullscreenMonitor < Screens.All.Count)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = Screens.All[_settings.FullscreenMonitor].Bounds.Position;
        }

        WindowState = WindowState.FullScreen;
        Cursor = new Cursor(StandardCursorType.None);
        SetChromeVisible(visible: false);
    }

    private void SetChromeVisible(bool visible)
    {
        MainMenu.IsVisible = visible;
        ToolbarBorder.IsVisible = visible;
        StatusBarBorder.IsVisible = visible;
        EmulationHeader.IsVisible = visible;
        LogPanel.IsVisible = visible && _logDockVisible;
    }

    private void OnShowLibrary(object? sender, RoutedEventArgs e)
    {
        ShowLibraryView();
    }

    private void ShowLibraryView()
    {
        _escapeQuit.Disarm();
        HideLoadingOverlay();
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = WindowState.Normal;
            Cursor = null;
            SetChromeVisible(visible: true);
        }

        Title = "5DO";
        EmulationView.IsVisible = false;
        VulkanVideo.SetPresentationVisible(false);
        Direct3DVideo.SetPresentationVisible(false);
        LibraryView.IsVisible = true;
        _input.Keyboard.Reset();
        ApplyLibraryFilter(resetPage: false);
    }

    private void ShowEmulationView()
    {
        if (_machine is null)
        {
            StatusText.Text = "Boot a disc first.";
            return;
        }

        Title = string.IsNullOrWhiteSpace(_gameName) ? "5DO" : $"{_gameName} — 5DO";
        UpdateEmulationHeader();
        LibraryView.IsVisible = false;
        EmulationView.IsVisible = true;
        if (_direct3DPresenter)
        {
            if (!Direct3DVideo.IsRunning)
            {
                try
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Direct3D surface was stopped; restarting it for the game view.");
                    Direct3DVideo.Start();
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _logger.ForCategory(LogCategory.Video).Debug(
                        exception,
                        "Direct3D surface restart failed for the game view.");
                    OnDirect3DFailed(this, new Direct3D11FailedEventArgs(exception));
                }
            }

            Direct3DVideo.SetPresentationVisible(true);
            Direct3DVideo.RequestRedraw();
        }
        else if (_vulkanPresenter)
        {
            // Hiding the emulation view can stop the embedded surface. Bring it back
            // before presenting the first frame of the restarted game.
            if (!VulkanVideo.IsRunning)
            {
                try
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Vulkan surface was stopped; restarting it for the game view.");
                    VulkanVideo.Start();
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _logger.ForCategory(LogCategory.Video).Debug(
                        exception,
                        "Vulkan surface restart failed for the game view.");
                    OnVulkanFailed(this, new VulkanFailedEventArgs(exception));
                }
            }

            VulkanVideo.SetPresentationVisible(true);
            VulkanVideo.RequestRedraw();
        }
        else if (_rendererKind == VideoRendererKind.OpenGl && !_openGlDisabled && Video.Capabilities is null)
        {
            // A stopped OpenGL surface is reattached to create a fresh context.
            ReattachOpenGlSurface();
        }

        // Returning from the library can leave its search box focused. The key
        // handlers intentionally ignore TextBox input, so move focus back to the
        // window before the game starts receiving pad input.
        FocusManager.Focus(this);
    }

    private void UpdateEmulationHeader()
    {
        EmulationTitleText.Text = string.IsNullOrWhiteSpace(_gameName) ? "No disc loaded" : _gameName;
        var id = _gameId.Length >= 8 ? _gameId[..8].ToUpperInvariant() : _gameId.ToUpperInvariant();
        EmulationSubtitleText.Text = id.Length == 0
            ? "Open a disc to begin"
            : $"{id} - fixes 0x{(uint)_settings.CreateEffectiveForGame(_gameId).ResolveFixMode(_gameId):x8}";
    }

    private void OnLogs(object? sender, RoutedEventArgs e)
    {
        _ = new LogsWindow(_logSink).ShowDialog(this);
    }

    private void OnAbout(object? sender, RoutedEventArgs e)
    {
        var text = new StringBuilder();
        text.AppendLine($"{FiveDoVersion.ProductName} {FiveDoVersion.Version}");
        text.AppendLine();
        text.AppendLine("A pure C# / .NET 3DO emulator with an Avalonia frontend and OpenGL, Vulkan, or software presentation.");
        RendererCapabilities? renderer = Video.Capabilities ?? _cpuVideo?.Capabilities;
        if (renderer is { } capabilities)
        {
            text.AppendLine(
                CultureInfo.InvariantCulture,
                $"Renderer: {capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion} "
                + $"({capabilities.Api}), max texture {capabilities.MaxTextureSize}.");
        }
        else
        {
            text.AppendLine("Renderer: CPU fallback (OpenGL unavailable).");
        }

        text.AppendLine($"Output resolution: {_effectiveOutputResolution}.");

        if (_machine is not null)
        {
            long frames = 0;
            uint pc = 0;
            uint dspPc = 0;
            void ReadMachine()
            {
                frames = _machine.FramesExecuted;
                pc = _machine.Cpu.ProgramCounter;
                dspPc = _machine.Dsp.ProgramCounter;
            }

            if (_runner is not null)
            {
                _runner.Invoke(ReadMachine);
            }
            else
            {
                ReadMachine();
            }

            text.AppendLine(
                CultureInfo.InvariantCulture,
                $"Machine: frame {frames}, PC 0x{pc:x8}, DSP 0x{dspPc:x4}.");
        }

        _ = ReadGamepadPreview();

        if (!string.IsNullOrWhiteSpace(_gameName))
        {
            var id = _gameId.Length > 8 ? _gameId[..8] : _gameId;
            text.AppendLine(
                $"Disc: {_gameName} ({id}), fixes 0x{(uint)_settings.CreateEffectiveForGame(_gameId).ResolveFixMode(_gameId):x8}.");
        }

        text.AppendLine($"BIOS: {(_settings.BiosPath.Length > 0 ? _settings.BiosPath : "(not set)")}");
        if (!string.IsNullOrWhiteSpace(_bios2Md5))
        {
            text.AppendLine($"BIOS2: {_settings.Bios2Path} ({_bios2Md5[..Math.Min(8, _bios2Md5.Length)]})");
        }

        if (!string.IsNullOrWhiteSpace(_biosSelectionReason))
        {
            text.AppendLine($"BIOS selection: {_biosSelectionReason}");
        }

        text.AppendLine($"Save states: {_settings.SaveDirectory}");
        text.AppendLine($"Screenshots: {_settings.ScreenshotDirectory}");
        text.AppendLine(
            _gamepad is null
                ? "Gamepads: backend unavailable."
                : $"Gamepads: {_gamepad.ConnectedControllers} connected ({_gamepad.SourceName}).");
        text.AppendLine();
        text.AppendLine("5DO is distributed under the FreeDO modified GNU LGPL. See LICENSE, "
            + "THIRD-PARTY-NOTICES.md, and docs/Licensing.md before distributing builds.");
        text.AppendLine();
        text.AppendLine("This project does not include BIOS ROMs or game images.");

        var textBlock = new TextBlock
        {
            Text = text.ToString(),
            TextWrapping = TextWrapping.Wrap,
        };
        ToolTip.SetTip(textBlock, "Version, renderer, audio, input, and license information.");
        var scroll = new ScrollViewer
        {
            Content = textBlock,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var close = new Button
        {
            Content = "Close",
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right,
        };
        ToolTip.SetTip(close, "Close this dialog.");
        var panel = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
        };
        panel.Children.Add(scroll);
        panel.Children.Add(close);
        var window = new Window
        {
            Title = "About 5DO",
            Width = 460,
            MaxHeight = 720,
            SizeToContent = SizeToContent.Height,
            Content = panel,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        close.Click += (_, _) => window.Close();
        _ = window.ShowDialog(this);
    }

    private void OnDonationStatus(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowDonationStatusAsync, "checking donation status");
    }

    private void OnDonate(object? sender, RoutedEventArgs e)
    {
        OpenDonationPage();
    }

    private void OnDismissDonationBanner(object? sender, RoutedEventArgs e)
    {
        _donationBannerDismissed = true;
        UpdateDonationBanner();
    }

    private async Task ShowDonationStatusAsync()
    {
        if (_donationCheckInProgress)
        {
            return;
        }

        var email = await DonationEmailWindow
            .ShowAsync(this, _settings.DonationEmail)
            .ConfigureAwait(true);
        if (email is null)
        {
            return;
        }

        _donationBannerDismissed = false;
        SaveDonationEmail(email);
        await RefreshDonationStatusAsync(showMessages: true).ConfigureAwait(true);
    }

    private void SaveDonationEmail(string email)
    {
        var trimmed = email.Trim();
        if (string.Equals(_settings.DonationEmail, trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _settings.DonationEmail = trimmed;
        _settings.HasDonated = false;
        _settings.DonationLastCheckedUtc = null;
        _donationBannerMessage = null;
        AppSettingsStore.Save(_settings);
        UpdateDonationBanner();
    }

    private void OnWindowDeactivated()
    {
        _escapeQuit.Disarm();
        _heldToggleKeys.Clear();
        CancelFastForward();

        // Release held keyboard bindings so a focus switch cannot leave a
        // direction or action latched in the guest; the next PBUS poll rebuilds
        // pad state from the live gamepad. Turbo toggles and macros are host
        // state and intentionally survive a focus switch.
        _input.Keyboard.Reset();

        if (_netplay is null && _focusPause.OnDeactivated(_settings.PauseOnFocusLoss, _running))
        {
            PauseEmulation(showLibrary: false);
        }
    }

    private void OnWindowActivated()
    {
        if (_focusPause.OnActivated(_running))
        {
            StartEmulation(showGameView: false);
            ShowOsd("Resumed after focus returned.");
        }

        if (_displayFrameLoop)
        {
            // Restart the chain with a fresh generation so a stale callback that
            // stalled while the window was minimized cannot duplicate it.
            int generation = ++_displayFrameGeneration;
            RequestDisplayFrame(generation);
        }
    }

    private void OnDonationCheckActivated(object? sender, EventArgs e)
    {
        if (Program.SmokeTest ||
            _donationCheckInProgress ||
            _settings.HasDonated ||
            string.IsNullOrWhiteSpace(_settings.DonationEmail) ||
            DateTime.UtcNow - _lastDonationCheckUtc < TimeSpan.FromMinutes(2))
        {
            return;
        }

        AsyncEvent.Run(
            () => RefreshDonationStatusAsync(showMessages: false),
            "checking donation status");
    }

    private async Task RefreshDonationStatusAsync(bool showMessages)
    {
        if (_donationCheckInProgress)
        {
            return;
        }

        var email = _settings.DonationEmail;
        if (string.IsNullOrWhiteSpace(email))
        {
            return;
        }

        _donationCheckInProgress = true;
        _lastDonationCheckUtc = DateTime.UtcNow;
        if (showMessages)
        {
            _donationBannerMessage = "Checking donation status...";
        }

        UpdateDonationBanner();
        try
        {
            DonationVerificationResult result = await DonationVerificationClient
                .VerifyAsync(email)
                .ConfigureAwait(true);
            switch (result.Status)
            {
                case DonationVerificationStatus.Donated:
                    _settings.HasDonated = true;
                    _settings.DonationLastCheckedUtc = DateTime.UtcNow;
                    AppSettingsStore.Save(_settings);
                    _donationBannerMessage = null;
                    _logger.ForCategory(LogCategory.Host).Information(
                        "Donation confirmed for the saved email.");
                    if (showMessages)
                    {
                        StatusText.Text = "Thank you for supporting 5DO!";
                    }

                    break;

                case DonationVerificationStatus.NotDonated:
                    _settings.HasDonated = false;
                    _settings.DonationLastCheckedUtc = DateTime.UtcNow;
                    AppSettingsStore.Save(_settings);
                    if (showMessages)
                    {
                        _donationBannerMessage =
                            "No donation was found for that email yet. If you just donated, try again in a moment.";
                    }

                    break;

                default:
                    if (showMessages)
                    {
                        _donationBannerMessage =
                            "Could not check donation status. Please try again later.";
                    }

                    break;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.ForCategory(LogCategory.Host).Warning(
                exception,
                "Unexpected donation verification failure.");
            if (showMessages)
            {
                _donationBannerMessage =
                    "Could not check donation status. Please try again later.";
            }
        }
        finally
        {
            _donationCheckInProgress = false;
            UpdateDonationBanner();
        }
    }

    private void UpdateDonationBanner()
    {
        DonationBanner.IsVisible = !_settings.HasDonated && !_donationBannerDismissed;
        if (!DonationBanner.IsVisible)
        {
            return;
        }

        DonationBannerText.Text = string.IsNullOrWhiteSpace(_donationBannerMessage)
            ? "5DO is free donationware. If it helps you, please consider supporting development."
            : _donationBannerMessage;
        DonationStatusButton.IsEnabled = !_donationCheckInProgress;
        DonateButton.IsEnabled = !_donationCheckInProgress;
    }

    private void OpenDonationPage()
    {
        try
        {
            Uri uri = DonationVerificationClient.CreateDonationPageUri(_settings.DonationEmail);
            var launcher = GetTopLevel(this)?.Launcher;
            if (launcher is null)
            {
                StatusText.Text = "Could not open the donation page.";
                return;
            }

            AsyncEvent.Run(
                () => LaunchDonationPageAsync(launcher, uri),
                "opening the donation page");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Could not open the donation page.");
            StatusText.Text = "Could not open the donation page.";
        }
    }

    private async Task LaunchDonationPageAsync(ILauncher launcher, Uri uri)
    {
        if (!await launcher.LaunchUriAsync(uri).ConfigureAwait(true))
        {
            StatusText.Text = "Could not open the donation page.";
            return;
        }

        _lastDonationCheckUtc = DateTime.MinValue;
        if (_settings.HasDonated)
        {
            return;
        }

        _donationBannerDismissed = false;
        _donationBannerMessage = "After donating, click 'I already donated' to check your support.";
        UpdateDonationBanner();
    }

    private void OnAddFolderAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(AddFolderAsync, "adding a game folder");
    }

    private async Task AddFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Add a game folder",
            AllowMultiple = true,
        }).ConfigureAwait(true);

        var added = false;
        foreach (var folder in folders)
        {
            var path = folder.TryGetLocalPath();
            if (path is null || _settings.LibraryFolders.Any(existing =>
                    string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            _settings.LibraryFolders.Add(path);
            added = true;
        }

        if (added)
        {
            AppSettingsStore.Save(_settings);
            await RefreshLibraryAsync().ConfigureAwait(true);
        }
        else if (folders.Count > 0)
        {
            StatusText.Text = "That folder is already in the game library.";
        }
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(RefreshLibraryAsync, "refreshing the game library");
    }

    private void OnVerifyLibraryHealthAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(VerifyLibraryHealthAsync, "verifying library disc health");
    }

    private async Task VerifyLibraryHealthAsync()
    {
        List<GameLibraryEntry> entries = _allGames
            .Select(item => item.Entry)
            .Where(entry => !entry.Pending)
            .ToList();
        if (entries.Count == 0)
        {
            StatusText.Text = "Add a game folder before verifying discs.";
            return;
        }

        RedumpDat? dat = null;
        var datPath = _settings.ResolveDiscDatPath();
        if (datPath.Length == 0)
        {
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a Redump/No-Intro DAT (cancel to check readability only)",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("DAT or XML") { Patterns = ["*.dat", "*.xml"] },
                ],
            }).ConfigureAwait(true);
            var chosen = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (!string.IsNullOrWhiteSpace(chosen))
            {
                _settings.DiscDatPath = chosen;
                AppSettingsStore.Save(_settings);
                datPath = chosen;
            }
        }

        if (datPath.Length > 0)
        {
            try
            {
                dat = await Task.Run(() => RedumpDat.Load(datPath)).ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or InvalidDataException
                or ArgumentException
                or NotSupportedException)
            {
                _logger.ForCategory(LogCategory.Host).Debug(
                    exception,
                    "The disc DAT could not be read for library health verification.");
                StatusText.Text = $"The DAT could not be read: {exception.Message}";
                return;
            }
        }

        var progress = new Progress<LibraryHealthProgress>(value =>
        {
            StatusText.Text = $"Verifying discs... {value.Completed} of {value.Total}: {Path.GetFileName(value.Path)}";
        });
        try
        {
            IReadOnlyList<DiscHealthRecord> records = await Task.Run(
                () => LibraryHealthVerifier.VerifyAll(entries, dat, progress),
                CancellationToken.None).ConfigureAwait(true);
            foreach (DiscHealthRecord record in records)
            {
                _discHealth.Set(record);
            }

            _discHealth.RemoveMissingFiles();
            DiscHealthCacheStore.Save(_discHealth);
            RefreshLibraryDecorations();
            var summary = _discHealth.Summarize(entries);
            StatusText.Text = dat is null
                ? $"Health check complete without a DAT: {summary.Text}."
                : $"Health check complete: {summary.Text}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidDataException)
        {
            Serilog.Log.Debug(exception, "Disc health verification failed.");
            StatusText.Text = $"Disc health verification failed: {exception.Message}";
        }
    }

    private void OnExit(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        ApplyLibraryFilter();
    }

    private void OnIconSizeChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        ApplyLibraryCardSize(e.NewValue);
        _settings.LibraryCardSize = Math.Round(e.NewValue);
    }

    private void ApplyLibraryCardSize(double value)
    {
        var width = Math.Round(value);
        Resources["LibraryCardWidth"] = width;
        Resources["LibraryCardImageHeight"] = Math.Max(80, width - 14);
    }

    private void OnGridView(object? sender, RoutedEventArgs e)
    {
        SetLibraryMode(LibraryViewMode.Grid);
        PersistLibraryViewMode();
    }

    private void OnListView(object? sender, RoutedEventArgs e)
    {
        SetLibraryMode(LibraryViewMode.List);
        PersistLibraryViewMode();
    }

    private void OnCoverlessListView(object? sender, RoutedEventArgs e)
    {
        SetLibraryMode(LibraryViewMode.CoverlessList);
        PersistLibraryViewMode();
    }

    private void PersistLibraryViewMode()
    {
        if (_settings.LibraryViewMode == _libraryViewMode)
        {
            return;
        }

        _settings.LibraryViewMode = _libraryViewMode;
        if (!AppSettingsStore.Save(_settings))
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                "Library view preference could not be saved; check the data folder permissions.");
        }
    }

    private void SetLibraryMode(LibraryViewMode mode)
    {
        _libraryViewMode = mode;
        var grid = mode == LibraryViewMode.Grid;
        var list = mode == LibraryViewMode.List;
        var coverless = mode == LibraryViewMode.CoverlessList;
        GridLibraryList.IsVisible = grid;
        ListLibraryList.IsVisible = list;
        CoverlessListLibraryList.IsVisible = coverless;
        GridModeMenuItem.IsChecked = grid;
        ListModeMenuItem.IsChecked = list;
        CoverlessListModeMenuItem.IsChecked = coverless;
        GridViewButton.Classes.Set("active", grid);
        ListViewButton.Classes.Set("active", list);
        CoverlessListViewButton.Classes.Set("active", coverless);
        if (SelectedLibraryItem() is { } selected)
        {
            SelectLibraryItem(selected);
        }
    }

    private void OnLibrarySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || sender is not ListBox source)
        {
            return;
        }

        if (source.SelectedItem is not LibraryItem item)
        {
            LibraryDetailsButton.IsEnabled = false;
            return;
        }

        if (!ReferenceEquals(_pendingLibrarySelection, item))
        {
            _pendingLibrarySelection = null;
        }

        _syncingSelection = true;
        if (!ReferenceEquals(source, GridLibraryList))
        {
            GridLibraryList.SelectedItem = item;
        }

        if (!ReferenceEquals(source, ListLibraryList))
        {
            ListLibraryList.SelectedItem = item;
        }

        if (!ReferenceEquals(source, CoverlessListLibraryList))
        {
            CoverlessListLibraryList.SelectedItem = item;
        }

        _syncingSelection = false;
        UpdateSelectedStatus(item);
    }

    private void OnLibraryDoubleTapped(object? sender, TappedEventArgs e)
    {
        BootLibrarySelection((sender as ListBox)?.SelectedItem as LibraryItem);
    }

    private void OnLibraryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var item = (sender as ListBox)?.SelectedItem as LibraryItem;
            BootLibrarySelection(item);
            e.Handled = true;
        }
    }

    private void BootLibrarySelection(LibraryItem? item)
    {
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        OpenDiscPath(item.Path, autoStart: true, loadManualSlot: true);
    }

    private LibraryItem? SelectedLibraryItem()
    {
        LibraryItem? item = _libraryViewMode switch
        {
            LibraryViewMode.Grid => GridLibraryList.SelectedItem as LibraryItem,
            LibraryViewMode.List => ListLibraryList.SelectedItem as LibraryItem,
            LibraryViewMode.CoverlessList => CoverlessListLibraryList.SelectedItem as LibraryItem,
            _ => null,
        };
        return item
            ?? GridLibraryList.SelectedItem as LibraryItem
            ?? ListLibraryList.SelectedItem as LibraryItem
            ?? CoverlessListLibraryList.SelectedItem as LibraryItem;
    }

    private void SelectLibraryItem(LibraryItem item)
    {
        _syncingSelection = true;
        GridLibraryList.SelectedItem = item;
        ListLibraryList.SelectedItem = item;
        CoverlessListLibraryList.SelectedItem = item;
        _syncingSelection = false;
        UpdateSelectedStatus(item);
    }

    private void UpdateSelectedStatus(LibraryItem item)
    {
        LibraryDetailsButton.IsEnabled = true;
        StatusText.Text = string.IsNullOrWhiteSpace(item.Entry.Error)
            ? $"{item.Name} · {item.Format} · {item.SectorText}"
            : $"{item.Name} · {item.Entry.Error}";
    }

    private void OnLibraryViewChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_libraryReady)
        {
            ApplyLibraryFilter();
        }
    }

    private void OnToggleFavorite(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path })
        {
            return;
        }

        LibraryItem? item = _allGames.FirstOrDefault(candidate =>
            string.Equals(candidate.Path, path, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            return;
        }

        var favorite = _libraryState.ToggleFavorite(item.Entry.GameId, item.Path);
        LibraryStateStore.Save(_libraryState);
        item.Update(DecorateEntry(item.Entry));
        ApplyLibraryFilter(resetPage: false);
        StatusText.Text = favorite
            ? $"{item.Name} added to favorites."
            : $"{item.Name} removed from favorites.";
        e.Handled = true;
    }

    private void ApplyLibraryFilter(bool resetPage = true)
    {
        if (!_libraryReady)
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var query = SearchBox.Text?.Trim() ?? string.Empty;
        LibraryFilter filter = CurrentLibraryFilter();
        LibrarySort sort = CurrentLibrarySort();
        var selected = SelectedLibraryItem();
        int previousPageCount = _visibleGames.Count;
        var visible = _allGames
            .Where(item => LibraryQuery.Matches(item.Entry, query, filter, _libraryFacets))
            .ToList();
        visible.Sort((left, right) => LibraryQuery.Compare(left.Entry, right.Entry, sort));
        _filteredGames = visible;

        _visibleGames.Clear();
        int pageCount = resetPage
            ? Math.Min(LibraryInitialPageSize, visible.Count)
            : Math.Clamp(Math.Max(previousPageCount, LibraryInitialPageSize), 0, visible.Count);
        for (var index = 0; index < pageCount; index++)
        {
            _visibleGames.Add(visible[index]);
        }

        _pendingLibrarySelection = null;
        _syncingSelection = true;
        if (selected is not null && _visibleGames.Contains(selected))
        {
            GridLibraryList.SelectedItem = selected;
            ListLibraryList.SelectedItem = selected;
            CoverlessListLibraryList.SelectedItem = selected;
        }
        else
        {
            GridLibraryList.SelectedItem = null;
            ListLibraryList.SelectedItem = null;
            CoverlessListLibraryList.SelectedItem = null;
            if (selected is not null && visible.Contains(selected))
            {
                _pendingLibrarySelection = selected;
            }
        }

        _syncingSelection = false;

        if (resetPage)
        {
            _libraryPageLoadMilliseconds = stopwatch.ElapsedMilliseconds;
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library first page: {Page} of {Visible} items in {ElapsedMs} ms.",
                pageCount,
                visible.Count,
                stopwatch.ElapsedMilliseconds);
        }

        var hasGames = _allGames.Count > 0;
        var hasVisible = visible.Count > 0;
        EmptyLibraryPanel.IsVisible = !hasVisible;
        if (!hasGames)
        {
            EmptyLibraryTitle.Text = "No games found";
            EmptyLibraryText.Text = _settings.LibraryFolders.Count == 0
                ? "Add a folder that contains ISO, BIN, CUE, CHD, CDI, NRG, MDS, CCD, ZIP, or 7z images."
                : "No supported disc images were found in the configured folders.";
        }
        else if (!hasVisible)
        {
            EmptyLibraryTitle.Text = "No matching games";
            EmptyLibraryText.Text = query.Length > 0
                ? $"No game matches \"{query}\"."
                : !_libraryFacets.IsEmpty
                    ? "No game matches the selected filters."
                    : filter == LibraryFilter.Hidden
                        ? "No hidden games."
                        : filter == LibraryFilter.Favorites
                            ? "No favorites yet. Select a game and click the star."
                            : filter == LibraryFilter.CompatibilityPlayable
                                ? "No game carries a playable compatibility grade."
                                : filter == LibraryFilter.CompatibilityUnplayable
                                    ? "No game carries an unplayable compatibility grade."
                                    : filter == LibraryFilter.CompatibilityUnknown
                                        ? "Every game has a compatibility grade."
                                        : "No game matches the selected collection.";
        }

        UpdateLibraryCountText(query, filter);
        if (stopwatch.ElapsedMilliseconds >= 25)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(
                "Library filter: {Visible} visible of {Total} items in {ElapsedMs} ms.",
                _visibleGames.Count,
                _allGames.Count,
                stopwatch.ElapsedMilliseconds);
        }
    }

    private void UpdateLibraryCountText()
    {
        UpdateLibraryCountText(
            SearchBox.Text?.Trim() ?? string.Empty,
            CurrentLibraryFilter());
    }

    private void UpdateLibraryCountText(string query, LibraryFilter filter)
    {
        var narrowed = query.Length > 0 || filter != LibraryFilter.All || !_libraryFacets.IsEmpty;
        LibraryCountText.Text = _allGames.Count == 0
            ? "0 games"
            : narrowed
                ? $"{CountLabel(_filteredGames.Count)} of {CountLabel(_allGames.Count)}"
                : _libraryImageCount > _allGames.Count
                    ? $"{CountLabel(_allGames.Count)} \u00b7 {_libraryImageCount:N0} images"
                    : CountLabel(_allGames.Count);
    }

    private bool HasMoreLibraryItems => _visibleGames.Count < _filteredGames.Count;

    private void OnLibraryScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (!_libraryReady || !HasMoreLibraryItems)
        {
            return;
        }

        ScrollViewer? scrollViewer = e.Source as ScrollViewer;
        if (scrollViewer is null && sender is Control control)
        {
            scrollViewer = control.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        }

        if (scrollViewer is null || scrollViewer.Viewport.Height <= 0 || scrollViewer.Extent.Height <= 0)
        {
            return;
        }

        double remaining = scrollViewer.Extent.Height
            - (scrollViewer.Offset.Y + scrollViewer.Viewport.Height);
        double threshold = Math.Max(160, scrollViewer.Viewport.Height * 0.5);
        if (remaining <= threshold)
        {
            LoadMoreLibraryItems();
        }
    }

    private void LoadMoreLibraryItems()
    {
        if (!_libraryReady || _loadingLibraryPage || !HasMoreLibraryItems)
        {
            return;
        }

        _loadingLibraryPage = true;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            int start = _visibleGames.Count;
            int end = Math.Min(start + LibraryPageSize, _filteredGames.Count);
            for (var index = start; index < end; index++)
            {
                LibraryItem item = _filteredGames[index];
                _visibleGames.Add(item);
                if (ReferenceEquals(item, _pendingLibrarySelection))
                {
                    SelectLibraryItem(item);
                    _pendingLibrarySelection = null;
                }
            }

            UpdateLibraryCountText();
            _libraryPageLoadMilliseconds += stopwatch.ElapsedMilliseconds;
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library page loaded: {Added} new items, {Visible} of {Filtered} visible in {ElapsedMs} ms.",
                end - start,
                _visibleGames.Count,
                _filteredGames.Count,
                stopwatch.ElapsedMilliseconds);
            if (!HasMoreLibraryItems)
            {
                _logger.ForCategory(LogCategory.Storage).Information(
                    "Library staged load completed: {Visible} visible items in {ElapsedMs} ms of page work.",
                    _visibleGames.Count,
                    _libraryPageLoadMilliseconds);
            }
        }
        finally
        {
            _loadingLibraryPage = false;
        }
    }

    private LibraryFilter CurrentLibraryFilter()
    {
        return ParseLibraryTag(LibraryFilterBox.SelectedItem, LibraryFilter.All);
    }

    private LibrarySort CurrentLibrarySort()
    {
        return ParseLibraryTag(LibrarySortBox.SelectedItem, LibrarySort.Title);
    }

    private static T ParseLibraryTag<T>(object? selectedItem, T fallback)
        where T : struct, Enum
    {
        return selectedItem is ComboBoxItem { Tag: string tag }
               && Enum.TryParse(tag, ignoreCase: true, out T value)
               && Enum.IsDefined(value)
            ? value
            : fallback;
    }

    private GameLibraryEntry DecorateEntry(GameLibraryEntry entry)
    {
        return LibraryPatches.Apply(
            LibraryCompatibility.Apply(
                _discHealth.Apply(_libraryMetadata.Apply(_libraryState.Apply(entry)))),
            _settings);
    }

    private void RefreshLibraryDecorations()
    {
        foreach (LibraryItem item in _allGames)
        {
            item.Update(DecorateEntry(item.Entry));
        }

        if (_libraryReady)
        {
            ApplyLibraryFilter(resetPage: false);
        }

        RefreshContinueShelf();
    }

    /// <summary>
    /// Rebuilds the Continue shelf from the decorated library entries and the current save
    /// directory. The first button resumes the most recently played game from its newest
    /// manual slot or the rolling autosave.
    /// </summary>
    private void RefreshContinueShelf()
    {
        ContinueShelfPanel.Children.Clear();
        IReadOnlyList<ContinueEntry> entries = _libraryReady
            ? ContinueShelf.Build(
                _allGames.Select(item => item.Entry),
                _settings.SaveDirectory,
                _settings.SaveSlotCount)
            : [];
        ContinueShelfBorder.IsVisible = entries.Count > 0;
        foreach (ContinueEntry entry in entries)
        {
            var button = new Button
            {
                Content = entry.Entry.Name,
                Tag = entry,
                Padding = new Thickness(10, 5),
                MaxWidth = 240,
            };
            ToolTip.SetTip(button, entry.ContinueTip);
            button.Click += OnContinueGame;
            button.ContextFlyout = BuildLibraryContextFlyout(entry.Entry);
            ContinueShelfPanel.Children.Add(button);
        }
    }

    private void OnLibraryItemContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control { DataContext: LibraryItem item } control)
        {
            return;
        }

        SelectLibraryItem(item);
        MenuFlyout flyout = BuildLibraryContextFlyout(item.Entry);
        flyout.ShowAt(control, showAtPointer: true);
        e.Handled = true;
    }

    private MenuFlyout BuildLibraryContextFlyout(GameLibraryEntry entry)
    {
        var flyout = new MenuFlyout();
        var settings = new MenuItem
        {
            Header = Localizer.Translate("ui.per_game_settings"),
        };
        ToolTip.SetTip(settings, Localizer.Translate("ui.tip.per_game_settings"));
        settings.Click += (_, _) => AsyncEvent.Run(
            () => ShowGameSettingsForEntryAsync(entry),
            "editing per-game settings");
        flyout.Items.Add(settings);

        var details = new MenuItem
        {
            Header = Localizer.Translate("ui.game_details") + "...",
        };
        ToolTip.SetTip(details, Localizer.Translate("ui.tip.library_game_details"));
        details.Click += (_, _) => AsyncEvent.Run(
            () => ShowLibraryDetailsForEntryAsync(entry),
            "showing game details");
        flyout.Items.Add(details);
        return flyout;
    }

    private LibraryItem? FindLibraryItemByPath(string path)
    {
        return _allGames.FirstOrDefault(item =>
            string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
    }

    private async Task ShowLibraryDetailsForEntryAsync(GameLibraryEntry entry)
    {
        LibraryItem? item = FindLibraryItemByPath(entry.Path);
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        await ShowLibraryDetailsForAsync(item).ConfigureAwait(true);
    }

    private async Task ShowGameSettingsForEntryAsync(GameLibraryEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.GameId))
        {
            ShowError(
                "Per-Game Settings",
                "This game has no 3DO game ID yet; boot it once so the library can identify it.");
            return;
        }

        var window = new GameSettingsWindow(_settings, entry.GameId, entry.Name);
        if (await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            StatusText.Text = $"Per-game settings saved for {entry.Name}. Restart the disc to apply them.";
            ShowOsd("Per-game settings saved.", OsdSeverity.Success);
        }
    }

    private void OnContinueGame(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ContinueEntry entry })
        {
            return;
        }

        if (!File.Exists(entry.Entry.Path))
        {
            StatusText.Text = $"{entry.Entry.Name}: the disc image is missing.";
            ShowOsd(StatusText.Text, OsdSeverity.Warning);
            return;
        }

        // Boot the disc first, then load the exact state the shelf advertised. Booting
        // with the manual-slot auto-load disabled keeps one state from being replaced by
        // another between the check and the load.
        if (!OpenDiscPath(entry.Entry.Path, autoStart: true, loadManualSlot: false))
        {
            return;
        }

        if (entry.IsAutoSave)
        {
            AutoSaveManager? source = null;
            string? autoDirectory = Path.GetDirectoryName(entry.StatePath);
            if (!string.IsNullOrWhiteSpace(autoDirectory)
                && !PathsEqual(autoDirectory, _autoSave.Directory))
            {
                string legacyRoot = Path.GetFullPath(_settings.SaveDirectory);
                if (PathsEqual(autoDirectory, Path.Combine(legacyRoot, "autosave")))
                {
                    source = new AutoSaveManager(legacyRoot);
                }
            }

            TryResumeAutoSave(announce: true, source: source);
        }
        else
        {
            SaveStateSlotManager? source = null;
            string? stateDirectory = Path.GetDirectoryName(entry.StatePath);
            if (!string.IsNullOrWhiteSpace(stateDirectory)
                && !PathsEqual(stateDirectory, _slots.Directory))
            {
                source = new SaveStateSlotManager(stateDirectory, _settings.SaveSlotCount);
            }

            LoadSaveSlot(entry.Slot, source);
        }

        RefreshContinueShelf();
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string CountLabel(int count)
    {
        return count == 1 ? "1 game" : $"{count} games";
    }

    private async Task RefreshLibraryAsync()
    {
        if (Program.SmokeTest)
        {
            return;
        }

        var generation = ++_scanGeneration;
        _libraryScanCts?.Cancel();
        _libraryScanCts?.Dispose();
        var scanCts = new CancellationTokenSource();
        _libraryScanCts = scanCts;
        var folders = _settings.LibraryFolders.Count > 0
            ? _settings.LibraryFolders.ToList()
            : RecentFolders();
        var coverDirectory = _settings.CoverDirectory;
        var deduplicate = !_settings.ShowDuplicateLibraryEntries;
        var metadataPath = _settings.ResolveLibraryMetadataPath();
        _libraryImageCount = 0;
        StatusText.Text = folders.Count == 0
            ? "No game folders configured. Use File > Add Game Folder or Settings > Paths > Game folders."
            : "Scanning game folders...";

        var scanToken = scanCts.Token;
        if (_allGames.Count == 0 && folders.Count > 0)
        {
            // Paint the last known library before walking folders. Network libraries and
            // large collections can take several seconds just to enumerate; the cached
            // first page keeps the window responsive while the authoritative scan runs.
            var cacheStopwatch = Stopwatch.StartNew();
            try
            {
                IReadOnlyList<GameLibraryEntry> cachedEntries = await Task.Run(
                    () => GameLibraryScanner.LoadCachedEntries(
                        folders,
                        GameLibraryScanner.DefaultCachePath,
                        coverDirectory,
                        deduplicate),
                    scanToken).ConfigureAwait(true);
                if (!_shuttingDown && generation == _scanGeneration && cachedEntries.Count > 0)
                {
                    _libraryImageCount = cachedEntries.Count;
                    ReplaceLibraryEntries(cachedEntries);
                    _logger.ForCategory(LogCategory.Storage).Information(
                        "Library cache shown: {Count} entries, {Page} rendered in {ElapsedMs} ms.",
                        cachedEntries.Count,
                        _visibleGames.Count,
                        cacheStopwatch.ElapsedMilliseconds);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.ForCategory(LogCategory.Storage).Debug(
                    exception,
                    "Library cache could not be shown before the scan.");
            }
        }

        var stopwatch = Stopwatch.StartNew();
        IReadOnlyList<GameLibraryEntry> finalEntries;
        try
        {
            (LibraryMetadataCatalog Metadata, DiscHealthCache Health, GameLibraryScanResult Scan) scanData =
                await Task.Run(
                    () =>
                    {
                        LibraryMetadataCatalog metadata = LibraryMetadataCatalog.Load(metadataPath);
                        DiscHealthCache health = DiscHealthCacheStore.Load();
                        GameLibraryScanResult scan = folders.Count == 0
                            ? new GameLibraryScanResult([], [])
                            : GameLibraryScanner.BeginScan(
                                folders,
                                cachePath: GameLibraryScanner.DefaultCachePath,
                                cancellationToken: scanToken,
                                coverDirectory: coverDirectory,
                                deduplicate: deduplicate);
                        return (metadata, health, scan);
                    },
                    scanToken).ConfigureAwait(true);
            if (_shuttingDown || generation != _scanGeneration)
            {
                return;
            }

            _libraryMetadata = scanData.Metadata;
            _discHealth = scanData.Health;
            GameLibraryScanResult initial = scanData.Scan;
            _libraryImageCount = initial.ImageCount;
            ReplaceLibraryEntries(initial.Entries);
            finalEntries = initial.Entries;
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library listed: {Count} entries from {Images} images in {ElapsedMs} ms ({Pending} pending metadata).",
                initial.Entries.Count,
                initial.ImageCount,
                stopwatch.ElapsedMilliseconds,
                initial.PendingPaths.Count);
            if (initial.PendingPaths.Count > 0)
            {
                var pendingCount = initial.PendingPaths.Count;
                var metadataProgress = new Progress<int>(count =>
                {
                    if (!_shuttingDown && generation == _scanGeneration && _libraryScanCts is not null)
                    {
                        StatusText.Text = $"Scanning metadata... {count} of {pendingCount} games";
                    }
                });
                IReadOnlyList<GameLibraryEntry> enriched = await Task.Run(
                    () => GameLibraryScanner.InspectPending(
                        initial.PendingPaths,
                        cachePath: GameLibraryScanner.DefaultCachePath,
                        progress: metadataProgress,
                        coverDirectory: coverDirectory,
                        cancellationToken: scanToken,
                        deduplicate: deduplicate),
                    scanToken).ConfigureAwait(true);
                if (_shuttingDown || generation != _scanGeneration)
                {
                    return;
                }

                var combined = initial.Entries
                    .Where(entry => !entry.Pending)
                    .Concat(enriched)
                    .ToList();
                finalEntries = deduplicate
                    ? GameLibraryScanner.Deduplicate(combined)
                    : combined;
                ReplaceLibraryEntries(finalEntries);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            StatusText.Text = $"Library scan failed: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).Error(exception, "Library scan failed.");
            return;
        }
        finally
        {
            if (ReferenceEquals(_libraryScanCts, scanCts))
            {
                _libraryScanCts = null;
            }

            scanCts.Dispose();
        }

        stopwatch.Stop();
        _logger.ForCategory(LogCategory.Storage).Information(
            "Library metadata completed: {Count} entries in {ElapsedMs} ms.",
            finalEntries.Count,
            stopwatch.ElapsedMilliseconds);

        if (finalEntries.Count > 0 && !_shuttingDown && generation == _scanGeneration)
        {
            _ = ApplyCoverResolutionsAsync(finalEntries, generation);
        }

        StatusText.Text = finalEntries.Count == 0
            ? "No discs found. Add a game folder from the File menu."
            : _libraryImageCount > finalEntries.Count
                ? $"{CountLabel(finalEntries.Count)} in the library "
                  + $"({_libraryImageCount:N0} images; {_libraryImageCount - finalEntries.Count:N0} duplicate copies hidden)."
                : $"{CountLabel(finalEntries.Count)} in the library.";
    }

    private async Task ApplyCoverResolutionsAsync(
        IReadOnlyList<GameLibraryEntry> entries,
        int generation)
    {
        _coverCts?.Cancel();
        _coverCts?.Dispose();
        var cts = new CancellationTokenSource();
        _coverCts = cts;
        IReadOnlyList<CoverResolution> resolutions;
        try
        {
            resolutions = await Task.Run(
                    () => _coverService.ResolveAllAsync(entries, cts.Token),
                    cts.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(
                exception,
                "Cover resolution failed; local covers remain available.");
            return;
        }
        catch (Exception exception)
        {
            _logger.ForCategory(LogCategory.Storage).Error(
                exception,
                "Cover resolution failed unexpectedly.");
            return;
        }

        if (_shuttingDown || generation != _scanGeneration)
        {
            return;
        }

        var byPath = new Dictionary<string, CoverResolution>(StringComparer.OrdinalIgnoreCase);
        foreach (CoverResolution resolution in resolutions)
        {
            byPath[resolution.EntryPath] = resolution;
        }

        var decorated = new List<GameLibraryEntry>(entries.Count);
        foreach (GameLibraryEntry entry in entries)
        {
            if (!byPath.TryGetValue(entry.Path, out CoverResolution? resolution)
                || !resolution.HasCover)
            {
                decorated.Add(entry with
                {
                    CoverSource = resolution?.CoverSource ?? "none",
                    CoverConfidence = resolution?.Score ?? 0.0,
                    CoverMatchName = resolution?.MatchedName ?? string.Empty,
                });
                continue;
            }

            if (resolution.NeedsDownload)
            {
                decorated.Add(entry with
                {
                    CoverSource = resolution.CoverSource,
                    CoverConfidence = resolution.Score,
                    CoverMatchName = resolution.MatchedName,
                });
            }
            else
            {
                decorated.Add(entry with
                {
                    CoverPath = resolution.CoverPath!,
                    CoverSource = resolution.CoverSource,
                    CoverConfidence = resolution.Score,
                    CoverMatchName = resolution.MatchedName,
                });
            }
        }

        var updated = 0;
        if (_allGames.Count == decorated.Count)
        {
            var itemsByPath = new Dictionary<string, LibraryItem>(
                _allGames.Count,
                StringComparer.OrdinalIgnoreCase);
            foreach (LibraryItem item in _allGames)
            {
                itemsByPath[item.Path] = item;
            }

            foreach (GameLibraryEntry entry in decorated)
            {
                if (itemsByPath.TryGetValue(entry.Path, out LibraryItem? item))
                {
                    // Cover resolution works on raw scanner entries, so the user state,
                    // metadata, and disc health must be reapplied before the item updates.
                    // Without this, a cover refresh would drop favorites, play time,
                    // collections, and completion badges from the visible cards.
                    item.Update(DecorateEntry(entry));
                    updated++;
                }
            }
        }

        if (updated == decorated.Count)
        {
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library cover decorations updated in place: {Count} items.",
                updated);
        }
        else
        {
            ReplaceLibraryEntries(decorated);
        }

        var autoDownload = _settings.AutoDownloadCovers && !_suppressAutoDownloadOnce;
        _suppressAutoDownloadOnce = false;
        if (autoDownload)
        {
            List<CoverResolution> pending = resolutions
                .Where(resolution => resolution.NeedsDownload)
                .ToList();
            if (pending.Count > 0)
            {
                _ = DownloadCoversAsync(pending, generation, cts.Token);
            }
        }
    }

    private async Task DownloadCoversAsync(
        IReadOnlyList<CoverResolution> resolutions,
        int generation,
        CancellationToken cancellationToken)
    {
        try
        {
            var progress = new Progress<CoverDownloadProgress>(value =>
            {
                if (!_shuttingDown && generation == _scanGeneration)
                {
                    StatusText.Text = $"Downloading cover art... {value.Completed}/{value.Total}";
                }
            });
            CoverDownloadResult result = await _coverService
                .DownloadMissingAsync(resolutions, progress, cancellationToken)
                .ConfigureAwait(true);
            if (_shuttingDown || generation != _scanGeneration)
            {
                return;
            }

            foreach (KeyValuePair<string, string> pair in result.CoverPaths)
            {
                LibraryItem? item = _allGames.FirstOrDefault(candidate =>
                    string.Equals(candidate.Path, pair.Key, StringComparison.OrdinalIgnoreCase));
                item?.SetCoverPath(pair.Value);
            }

            foreach (CoverDownloadFailure failure in result.Failures)
            {
                _logger.ForCategory(LogCategory.Storage).Debug(
                    "Cover download failed for {CoverId}: {Message}",
                    failure.CoverId,
                    failure.Message);
            }

            StatusText.Text = result.Failed == 0
                ? $"Cover art: {result.Downloaded} downloaded, {result.Skipped} cached."
                : $"Cover art: {result.Downloaded} downloaded, {result.Failed} failed (see log).";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(exception, "Cover download failed.");
        }
        catch (Exception exception)
        {
            _logger.ForCategory(LogCategory.Storage).Error(exception, "Cover download failed unexpectedly.");
        }
    }

    private void OnRefreshCoverCatalogAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(RefreshCoverCatalogAsync, "refreshing the cover catalog");
    }

    private async Task RefreshCoverCatalogAsync()
    {
        CoverCatalogRefreshResult result = await _coverService
            .RefreshCatalogAsync(force: true)
            .ConfigureAwait(true);
        if (_shuttingDown)
        {
            return;
        }

        StatusText.Text = result.Success
            ? $"Cover catalog {result.PackVersion}: {result.CoverCount} covers."
            : $"Cover catalog unavailable: {result.Error}";
        if (result.Success)
        {
            await RefreshLibraryAsync().ConfigureAwait(true);
        }
    }

    private void OnDownloadMissingCoversAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(DownloadMissingCoversAsync, "downloading missing cover art");
    }

    private async Task DownloadMissingCoversAsync()
    {
        if (_allGames.Count == 0)
        {
            StatusText.Text = "Scan a library before downloading covers.";
            return;
        }

        var entries = _allGames.Select(item => item.Entry).ToList();
        IReadOnlyList<CoverResolution> resolutions;
        try
        {
            resolutions = await Task.Run(() => _coverService.ResolveAllAsync(entries))
                .ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Host).Debug(exception, "Cover resolution failed.");
            StatusText.Text = $"Cover resolution failed: {exception.Message}";
            return;
        }

        List<CoverResolution> pending = resolutions
            .Where(resolution => resolution.NeedsDownload)
            .ToList();
        if (pending.Count == 0)
        {
            StatusText.Text = "All resolved covers are already cached.";
            return;
        }

        await DownloadCoversAsync(pending, _scanGeneration, CancellationToken.None)
            .ConfigureAwait(true);
    }

    private void OnDownloadAllCoversAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(DownloadAllCoversAsync, "downloading all cover art");
    }

    private async Task DownloadAllCoversAsync()
    {
        try
        {
            var progress = new Progress<CoverDownloadProgress>(value =>
            {
                if (!_shuttingDown)
                {
                    StatusText.Text = value.Total == 0
                        ? $"Downloading cover pack... {value.Bytes:N0} bytes"
                        : $"Downloading cover art... {value.Completed}/{value.Total}";
                }
            });
            CoverDownloadResult result = await _coverService
                .DownloadAllAsync(progress)
                .ConfigureAwait(true);
            if (_shuttingDown)
            {
                return;
            }

            if (_coverService.Index is null)
            {
                StatusText.Text = "Cover catalog unavailable; no covers were downloaded.";
                return;
            }

            StatusText.Text = result.Failed == 0
                ? $"Cover art: {result.Downloaded} downloaded, {result.Skipped} cached."
                : $"Cover art: {result.Downloaded} downloaded, {result.Failed} failed (see log).";
            await RefreshLibraryAsync().ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Host).Debug(exception, "Cover download failed.");
            StatusText.Text = $"Cover download failed: {exception.Message}";
        }
    }

    private void OnClearCoverCacheAsync(object? sender, RoutedEventArgs e)
    {
        if (!_coverCacheClearPending)
        {
            _coverCacheClearPending = true;
            StatusText.Text = "Click Clear Cover Cache again to delete the online catalog and downloaded covers.";
            return;
        }

        _coverCacheClearPending = false;
        _coverService.ClearCache();
        _suppressAutoDownloadOnce = true;
        StatusText.Text = "Online cover cache cleared.";
        AsyncEvent.Run(RefreshLibraryAsync, "refreshing game covers");
    }

    private void ReplaceLibraryEntries(IReadOnlyList<GameLibraryEntry> entries)
    {
        var stopwatch = Stopwatch.StartNew();
        var selectedPath = SelectedLibraryItem()?.Path;
        ClearLibraryItems();
        foreach (var entry in entries
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            _allGames.Add(new LibraryItem(DecorateEntry(entry)));
        }

        long createdMs = stopwatch.ElapsedMilliseconds;
        ApplyLibraryFilter();
        RefreshContinueShelf();
        _logger.ForCategory(LogCategory.Storage).Information(
            "Library UI replace: {Count} items created in {CreatedMs} ms, first page applied in {TotalMs} ms.",
            _allGames.Count,
            createdMs,
            stopwatch.ElapsedMilliseconds);
        if (string.IsNullOrWhiteSpace(selectedPath))
        {
            return;
        }

        var reselect = _allGames.FirstOrDefault(item =>
            string.Equals(item.Path, selectedPath, StringComparison.OrdinalIgnoreCase));
        if (reselect is null)
        {
            return;
        }

        if (_visibleGames.Contains(reselect))
        {
            SelectLibraryItem(reselect);
        }
        else
        {
            _pendingLibrarySelection = reselect;
        }
    }

    private void ClearLibraryItems()
    {
        _pendingLibrarySelection = null;
        _filteredGames = [];
        _libraryPageLoadMilliseconds = 0;
        _syncingSelection = true;
        GridLibraryList.SelectedItem = null;
        ListLibraryList.SelectedItem = null;
        CoverlessListLibraryList.SelectedItem = null;
        _syncingSelection = false;
        _visibleGames.Clear();
        LibraryDetailsButton.IsEnabled = false;
        foreach (var item in _allGames)
        {
            item.Dispose();
        }

        _allGames.Clear();
        CoverCache.Clear();
    }

    private List<string> RecentFolders()
    {
        var folders = new List<string>();
        foreach (var disc in _settings.RecentDiscs)
        {
            var folder = Path.GetDirectoryName(disc);
            if (folder is not null && !folders.Exists(existing =>
                    string.Equals(existing, folder, StringComparison.OrdinalIgnoreCase)))
            {
                folders.Add(folder);
            }
        }

        return folders;
    }

    private void UpdateRecentMenu()
    {
        RecentMenu.Items.Clear();
        if (_settings.RecentDiscs.Count == 0)
        {
            var empty = new MenuItem { Header = "No recent discs", IsEnabled = false };
            ToolTip.SetTip(empty, "No discs have been opened recently.");
            RecentMenu.Items.Add(empty);
            return;
        }

        foreach (var path in _settings.RecentDiscs.Take(10))
        {
            var item = new MenuItem { Header = Path.GetFileName(path) };
            ToolTip.SetTip(item, path);
            item.Click += (_, _) => OpenDiscPath(path, autoStart: true, loadManualSlot: true);
            RecentMenu.Items.Add(item);
        }

        RecentMenu.Items.Add(new Separator());
        var clear = new MenuItem { Header = "Clear Recent" };
        ToolTip.SetTip(clear, "Clear the recent-discs list.");
        clear.Click += (_, _) =>
        {
            _settings.RecentDiscs.Clear();
            AppSettingsStore.Save(_settings);
            UpdateRecentMenu();
        };
        RecentMenu.Items.Add(clear);
    }

    private void OnToggleLog(object? sender, RoutedEventArgs e)
    {
        SetLogDockVisible(!_logDockVisible);
    }

    private void SetLogDockVisible(bool visible)
    {
        _logDockVisible = visible;
        LogPanel.IsVisible = visible && WindowState != WindowState.FullScreen;
        ShowLogMenuItem.IsChecked = visible;
        LogsButton.Classes.Set("active", visible);
        if (visible)
        {
            RefreshLogDock(force: true);
        }
    }

    private void OnClearLog(object? sender, RoutedEventArgs e)
    {
        _logSink.Clear();
        RefreshLogDock(force: true);
    }

    private void RefreshLogDock(bool force)
    {
        var entries = _logSink.Entries;
        if (!force && entries.Count == _lastLogEntryCount)
        {
            return;
        }

        _lastLogEntryCount = entries.Count;
        var start = Math.Max(0, entries.Count - 250);
        var lines = new List<string>(entries.Count - start);
        for (var i = start; i < entries.Count; i++)
        {
            var entry = entries[i];
            var time = entry.TimestampUtc == default
                ? string.Empty
                : entry.TimestampUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " ";
            lines.Add($"{time}[{entry.Level,-11}] {entry.Category,-12} {entry.Message}");
        }

        LogList.ItemsSource = lines;
        LogSummaryText.Text = entries.Count == 1 ? "1 entry" : $"{entries.Count} entries";
        if (lines.Count > 0)
        {
            LogList.ScrollIntoView(lines[^1]);
        }
    }

    private void OnSettingsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowSettingsAsync, "showing settings");
    }

    private void OnOpenSettingsFolder(object? sender, RoutedEventArgs e)
    {
        string directory = AppSettingsStore.DefaultDirectory;
        if (!FolderLauncher.TryOpen(directory, out string? error))
        {
            StatusText.Text = $"Could not open settings folder: {error}";
            ShowError("Settings folder", $"Could not open '{directory}': {error}");
            return;
        }

        StatusText.Text = $"Opened settings folder: {directory}";
    }

    private void OnInstallFfmpegAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(InstallFfmpegAsync, "installing FFmpeg");
    }

    private async Task InstallFfmpegAsync()
    {
        if (FfmpegProvisioner.FindUsable() is { } installed)
        {
            StatusText.Text = $"FFmpeg is ready: {installed}";
            ShowOsd("FFmpeg is ready.", OsdSeverity.Success);
            return;
        }

        string? path = await FfmpegInstallWindow.ShowAsync(this).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            StatusText.Text = $"FFmpeg installed: {path}";
            ShowOsd("FFmpeg installed. MP4 recording is ready.", OsdSeverity.Success);
        }
    }

    private async Task ShowSettingsAsync()
    {
        var previousCoverDirectory = _settings.CoverDirectory;
        var previousUseOnlineCovers = _settings.UseOnlineCovers;
        var previousAutoDownloadCovers = _settings.AutoDownloadCovers;
        var previousCoverCatalogUrl = _settings.CoverCatalogUrl;
        var previousCoverFuzzyMatching = _settings.CoverFuzzyMatching;
        var previousCoverAnnotationStripping = _settings.CoverAnnotationStripping;
        var previousCoverFuzzyThreshold = _settings.CoverFuzzyThreshold;
        var previousLibraryMetadataPath = _settings.ResolveLibraryMetadataPath();
        var previousLibraryFolders = _settings.LibraryFolders.ToArray();
        var previousShowDuplicateLibraryEntries = _settings.ShowDuplicateLibraryEntries;
        var previousBiosPath = _settings.BiosPath;
        var previousBios2Path = _settings.Bios2Path;
        var previousBiosFolder = _settings.BiosFolder;
        var previousCheatsDirectory = _settings.ResolveCheatsDirectory();
        var previousSaveDirectory = _settings.SaveDirectory;
        var previousAutoBios = _settings.AutoBios;
        var previousAllowUnsignedDiscs = _settings.AllowUnsignedDiscs;
        var previousOdeRoot = _settings.OdeRoot;
        var previousLocale = Localizer.Locale;
        AppSettings previousEffective = _settings.CreateEffectiveForGame(_gameId);
        var previousInputDevices = string.Join(",", previousEffective.ResolveInputDevices(_gameId));
        var window = new SettingsWindow(_settings, _gameId, _gameName);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            window.ApplyTo(_settings);
            ThemeManager.Apply(_settings.UiTheme);
        }
        catch (FormatException exception)
        {
            StatusText.Text = $"Settings error: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Settings dialog returned invalid values.");
            return;
        }

        if (!AppSettingsStore.Save(_settings))
        {
            StatusText.Text = "Settings could not be saved; check the data folder permissions.";
        }

        ApplyIpcControlSettings();
        ApplyGdbStubSettings();

        if (!string.Equals(
                previousSaveDirectory,
                _settings.SaveDirectory,
                StringComparison.OrdinalIgnoreCase))
        {
            // The slot manager and autosave own the configured directory for the whole
            // session. Recreate both when the path changes so quick save/load, the
            // Continue shelf, and Game Details all read the same per-game states.
            RefreshSaveStateManagers();
            RefreshContinueShelf();
        }

        ApplyRetroAchievementsSettings(_settings.CreateRetroAchievementsSettings(), save: false);
        UpdateAutoSaveMenu();

        if (!Localizer.TryUse(_settings.Language))
        {
            _ = Localizer.TryUse(Localizer.DefaultLocale);
        }

        if (!string.Equals(previousLocale, Localizer.Locale, StringComparison.Ordinal))
        {
            // Menus, labels, and tooltips are static presentation; dynamic status text
            // updates from the running game stay in the language they were produced in.
            UiLocalizer.Apply(this);
        }

        var coverSettingsChanged =
            !string.Equals(previousCoverDirectory, _settings.CoverDirectory, StringComparison.OrdinalIgnoreCase)
            || previousUseOnlineCovers != _settings.UseOnlineCovers
            || previousAutoDownloadCovers != _settings.AutoDownloadCovers
            || !string.Equals(previousCoverCatalogUrl, _settings.CoverCatalogUrl, StringComparison.OrdinalIgnoreCase)
            || previousCoverFuzzyMatching != _settings.CoverFuzzyMatching
            || previousCoverAnnotationStripping != _settings.CoverAnnotationStripping
            || Math.Abs(previousCoverFuzzyThreshold - _settings.CoverFuzzyThreshold) > 0.0001;
        if (coverSettingsChanged || window.CoversChanged)
        {
            // The dialog may have refreshed or cleared the active cover cache without
            // changing a setting. Recreate the service so its in-memory catalog
            // and index cannot stay stale.
            _coverCts?.Cancel();
            _coverService.Dispose();
            _coverService = new CoverService(CoverServiceOptions.FromSettings(_settings));
        }

        if (!previousLibraryFolders.SequenceEqual(
                _settings.LibraryFolders,
                StringComparer.OrdinalIgnoreCase)
            || previousShowDuplicateLibraryEntries != _settings.ShowDuplicateLibraryEntries
            || coverSettingsChanged
            || window.CoversChanged)
        {
            AsyncEvent.Run(RefreshLibraryAsync, "refreshing the game library");
        }

        AppSettings effective = _settings.CreateEffectiveForGame(_gameId);
        _effectiveOutputResolution = effective.OutputResolution;
        var odeRootChanged = !string.Equals(
            previousOdeRoot,
            _settings.OdeRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (_machine is not null && odeRootChanged)
        {
            FiveDoMachine machineForOde = _machine;
            string? odeRoot = _settings.TryResolveOdeRoot(out string resolvedOdeRoot)
                ? resolvedOdeRoot
                : null;
            _runner?.Invoke(() => machineForOde.Cdrom.OdeRoot = odeRoot);
            if (odeRoot is null && !string.IsNullOrWhiteSpace(_settings.OdeRoot))
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "The configured ODE virtual disc root is not available: {Root}.",
                    _settings.OdeRoot);
                ShowOsd("ODE root is unavailable; ODE is disabled.", OsdSeverity.Warning);
            }
            else
            {
                ShowOsd(
                    odeRoot is null ? "ODE virtual disc root disabled." : "ODE virtual disc root updated.",
                    OsdSeverity.Success);
            }
        }

        UpdateOdeMenu();
        if (_runner is not null)
        {
            _runner.InputPlayer = _settings.InputDisplayPlayer;
        }

        if (!string.Equals(
                previousLibraryMetadataPath,
                _settings.ResolveLibraryMetadataPath(),
                StringComparison.OrdinalIgnoreCase))
        {
            _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
            RefreshLibraryDecorations();
        }

        if (string.IsNullOrWhiteSpace(_gameId))
        {
            _settings.ApplyInputDevices(_input);
        }
        else
        {
            effective.ApplyInputDevices(_input, _gameId);
        }

        if (_settings.HideLightgunCrosshair)
        {
            LightgunOverlay.IsVisible = false;
        }

        if (!string.Equals(
                previousInputDevices,
                string.Join(",", effective.ResolveInputDevices(_gameId)),
                StringComparison.Ordinal))
        {
            _runner?.ResetRewind();
        }

        RendererSettings presentationSettings = effective.ToRendererSettings(_gameId);
        Video.Settings = presentationSettings;
        Direct3DVideo.Settings = presentationSettings;
        VulkanVideo.Settings = presentationSettings;
        if (_cpuVideo is not null)
        {
            _cpuVideo.Settings = presentationSettings;
        }

        ApplyFieldHandling(effective.Deinterlace);

        if (_runner is not null)
        {
            _runner.FrameSkip = _gifRecorder is not null || _mp4Recorder is not null
                ? FrameSkipMode.Off
                : _settings.FrameSkip;
            ApplyLatencySettings(effective);
        }

        ApplyDisplayRefreshRate();

        OverlayPanel.IsVisible = _settings.ShowOverlay;
        OverlayMenuItem.IsChecked = _settings.ShowOverlay;
        ApplyOverlaySettings();
        InputDisplayPanel.IsVisible = _settings.ShowInputDisplay;
        InputDisplayMenuItem.IsChecked = _settings.ShowInputDisplay;
        ApplyOsdSettings();
        ApplyVideoPresentationSettings();
        UpdateRendererText();

        ApplyAudioSettings();
        if (ResolveRendererKind() != _rendererKind)
        {
            ApplyRendererSelection();
        }
        else
        {
            RequestActiveRendererRedraw();
        }

        HighResMenuItem.IsChecked = effective.HighResolution;
        UpdateEmulationHeader();

        var biosSettingsChanged =
            !string.Equals(previousBiosPath, effective.BiosPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBios2Path, effective.Bios2Path, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBiosFolder, effective.BiosFolder, StringComparison.OrdinalIgnoreCase)
            || previousAutoBios != effective.AutoBios
            || previousAllowUnsignedDiscs != effective.AllowUnsignedDiscs
            || !string.Equals(previousEffective.GetBiosOverride(_gameId), effective.GetBiosOverride(_gameId), StringComparison.OrdinalIgnoreCase);
        var nvramSettingsChanged =
            effective.NvramStorageMode != _nvramMode
            || effective.NvramVersion != _nvramVersion
            || !string.Equals(effective.NvramDirectory, _nvramDirectory, StringComparison.OrdinalIgnoreCase);
        if (_machine is not null
            && (biosSettingsChanged
                || nvramSettingsChanged
                || effective.ResolveFixMode(_gameId) != _machine.Compatibility.FixMode
                || effective.HighResolution != _machine.Tuning.HighResolution
                || effective.TrueHighResolution != _machine.Tuning.TrueHighResolution
                || effective.ArmTiming != _machine.Tuning.ArmTiming
                || effective.ClioTimers != _machine.Tuning.ClioTimers
                || effective.CelTiming != _machine.Tuning.CelTiming
                || effective.CdromTiming != _machine.Tuning.CdromTiming
                || effective.CdSpeed != _machine.Tuning.CdSpeed
                || effective.MemoryConfiguration != _machine.Tuning.MemoryConfiguration
                || effective.RandomSeed != _machine.Tuning.RandomSeed
                || effective.OperaDipir != _machine.Tuning.OperaDipir
                || effective.OperaSoftReset != _machine.Tuning.OperaSoftReset
                || effective.SwiHle != _machine.Tuning.SwiHle
                || effective.CpuBackend != _machine.Tuning.CpuBackend))
        {
            RecreateMachine();
            ShowOsd("Settings saved; machine restarted.", OsdSeverity.Success);
            return;
        }

        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            int clock = effective.ResolveArmClock();
            if (clock != machine.Tuning.ArmClock)
            {
                if (_runner is not null)
                {
                    _runner.Invoke(() => machine.SetArmClock(clock));
                }
                else
                {
                    machine.SetArmClock(clock);
                }

                _runner?.ResetRewind();
                _logger.ForCategory(LogCategory.Host).Information(
                    "CPU clock changed live to {Clock} Hz ({Multiplier:0.###}x); no machine restart.",
                    clock,
                    effective.CpuClockMultiplier);
            }
        }

        if (_machine is null && nvramSettingsChanged)
        {
            ReplaceNvramStore(_gameId.Length > 0 ? _gameId : null);
        }

        if (!string.Equals(
                previousCheatsDirectory,
                _settings.ResolveCheatsDirectory(),
                StringComparison.OrdinalIgnoreCase))
        {
            ReloadCheats();
        }

        StatusText.Text = "Settings saved.";
        ShowOsd("Settings saved.", OsdSeverity.Success);
        _logger.ForCategory(LogCategory.Host).Information("Settings saved.");
    }

    private void OnBiosNvramManagerAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowBiosNvramManagerAsync, "showing the BIOS/NVRAM manager");
    }

    private async Task ShowBiosNvramManagerAsync()
    {
        var wasRunning = _running;
        if (wasRunning)
        {
            // NVRAM reset/delete must not race the running store's next flush.
            PauseEmulation(showLibrary: false);
        }

        var previousBiosPath = _settings.BiosPath;
        var previousBios2Path = _settings.Bios2Path;
        var previousBiosFolder = _settings.BiosFolder;
        var previousBiosOverride = _settings.GetBiosOverride(_gameId);
        var previousNvramMode = _settings.NvramStorageMode;
        var previousNvramVersion = _settings.NvramVersion;
        var previousNvramDirectory = _settings.NvramDirectory;

        var window = new BiosNvramManagerWindow(_settings, _gameId, _gameName);
        await window.ShowDialog<bool>(this).ConfigureAwait(true);
        var settingsChanged = window.SettingsChanged;
        var nvramFilesChanged = window.NvramFilesChanged;
        if (!settingsChanged && !nvramFilesChanged)
        {
            if (wasRunning)
            {
                StartEmulation(showGameView: false);
            }

            return;
        }

        if (settingsChanged)
        {
            AppSettingsStore.Save(_settings);
        }

        var biosChanged =
            !string.Equals(previousBiosPath, _settings.BiosPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBios2Path, _settings.Bios2Path, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBiosFolder, _settings.BiosFolder, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(previousBiosOverride, _settings.GetBiosOverride(_gameId), StringComparison.OrdinalIgnoreCase);
        var nvramChanged =
            previousNvramMode != _settings.NvramStorageMode
            || previousNvramVersion != _settings.NvramVersion
            || !string.Equals(previousNvramDirectory, _settings.NvramDirectory, StringComparison.OrdinalIgnoreCase);

        if (_machine is not null && (biosChanged || nvramChanged || nvramFilesChanged))
        {
            // A reset/delete/import must not be overwritten by the machine's old
            // in-memory NVRAM, so skip the pre-recreate flush in that case.
            RecreateMachine(flushNvram: !nvramFilesChanged);
            return;
        }

        if (_machine is null && (nvramChanged || nvramFilesChanged))
        {
            ReplaceNvramStore(_gameId.Length > 0 ? _gameId : null);
        }

        StatusText.Text = nvramFilesChanged
            ? "NVRAM image changed; the next game start uses the new data."
            : "BIOS and NVRAM settings saved.";
        _logger.ForCategory(LogCategory.Host).Information(
            "BIOS/NVRAM manager closed (settings={Settings}, nvramFiles={NvramFiles}).",
            settingsChanged,
            nvramFilesChanged);
        if (wasRunning)
        {
            StartEmulation(showGameView: false);
        }
    }

    private void OnSaveSlotsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowSaveSlotsAsync, "showing save slots");
    }

    private async Task ShowSaveSlotsAsync()
    {
        bool allSlots = string.IsNullOrWhiteSpace(_gameId);
        bool allowLoad = !allSlots && !IsRetroAchievementsHardcore;
        var window = new SaveSlotsWindow(
            _slots,
            slot =>
            {
                if (_machine is null)
                {
                    return null;
                }

                try
                {
                    SaveStateSlotInfo? result = null;
                    _runner!.Invoke(() => result = _slots.Save(
                        _machine,
                        _gameId,
                        _gameName,
                        slot,
                        retroAchievementsState: _achievements?.ExportProgress(),
                        patchSetHash: _patchSetHash));
                    return result;
                }
                catch (Exception exception) when (exception is InvalidStateException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or ArgumentException
                    or NotSupportedException)
                {
                    StatusText.Text = $"State could not be saved: {exception.Message}";
                    ShowOsd($"State save failed: {exception.Message}", OsdSeverity.Warning);
                    _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                        exception,
                        "Save-slots dialog save to slot {Slot} failed.",
                        slot + 1);
                    return null;
                }
            },
            slot =>
            {
                if (_machine is not null && allowLoad)
                {
                    try
                    {
                        _runner!.Invoke(() =>
                        {
                            _slots.LoadWithProgress(
                                _machine,
                                slot,
                                _gameId,
                                out byte[]? achievementsProgress,
                                _patchSetHash);
                            _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
                            _input.Reset();
                            if (achievementsProgress is null
                                || _achievements?.ImportProgress(achievementsProgress) != true)
                            {
                                _achievements?.ResetRuntime();
                            }
                        });
                    }
                    catch (Exception exception) when (exception is InvalidStateException
                        or IOException
                        or InvalidDataException
                        or UnauthorizedAccessException
                        or ArgumentException
                        or NotSupportedException)
                    {
                        StatusText.Text = $"State could not be loaded: {exception.Message}";
                        ShowOsd($"State load failed: {exception.Message}", OsdSeverity.Warning);
                        _logger.ForCategory(LogCategory.State).WithoutBugReport().Warning(
                            exception,
                            "Save-slots dialog load from slot {Slot} failed.",
                            slot + 1);
                    }
                }
            },
            slot => _slots.Delete(slot),
            allowLoad,
            _gameId,
            allSlots
                ? () => SaveStateLayout
                    .ListAllSlots(_settings.SaveDirectory, _settings.SaveSlotCount)
                    .Where(slot => slot.Exists)
                    .ToArray()
                : null,
            allSlots ? UpdateSaveSlotDetails : null,
            allSlots ? DeleteSaveSlot : null);
        await window.ShowDialog(this).ConfigureAwait(true);
        PersistSlot();
        UpdateSlotText();
    }

    private SaveStateSlotInfo UpdateSaveSlotDetails(
        SaveStateSlotInfo info,
        string? name,
        string? notes)
    {
        string directory = Path.GetDirectoryName(info.StatePath)
            ?? throw new IOException("The save-state path has no directory.");
        var manager = new SaveStateSlotManager(directory, _settings.SaveSlotCount);
        return manager.UpdateMetadata(info.Slot, name, notes);
    }

    private void DeleteSaveSlot(SaveStateSlotInfo info)
    {
        string directory = Path.GetDirectoryName(info.StatePath)
            ?? throw new IOException("The save-state path has no directory.");
        var manager = new SaveStateSlotManager(directory, _settings.SaveSlotCount);
        _ = manager.Delete(info.Slot);
    }

    private void OnInputBindingsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowInputBindingsAsync, "showing input bindings");
    }

    private async Task ShowInputBindingsAsync()
    {
        InputProfile current = _settings.ResolveInputProfile(_gameId);
        var window = new InputBindingsWindow(
            current,
            ReadGamepadPreview,
            _gameId,
            _gameName,
            useForGame: _settings.GetInputProfile(_gameId) is not null,
            gamepadDevices: ReadGamepadDevices);
        var profile = await window.ShowDialog<InputProfile?>(this).ConfigureAwait(true);
        if (profile is null)
        {
            return;
        }

        if (window.UseForGame && !string.IsNullOrWhiteSpace(_gameId))
        {
            _settings.SetInputProfile(_gameId, profile);
        }
        else
        {
            _settings.Input = profile;
            if (!string.IsNullOrWhiteSpace(_gameId))
            {
                _settings.SetInputProfile(_gameId, null);
            }
        }

        AppSettingsStore.Save(_settings);
        StopMovie(save: true);
        _inputProfile = _settings.ResolveInputProfile(_gameId);
        _gamepad?.UpdateProfile(_inputProfile);
        _input = CreateInputManager();
        _settings.CreateEffectiveForGame(_gameId).ApplyInputDevices(_input, _gameId);
        if (_machine is not null)
        {
            _machine.PbusSource = _input;
        }

        ApplyLatencySettings(_settings.CreateEffectiveForGame(_gameId));
        var conflicts = _inputProfile.FindConflicts();
        StatusText.Text = conflicts.Count == 0
            ? window.UseForGame
                ? "Per-game input bindings saved."
                : "Input bindings saved."
            : $"Input bindings saved with {conflicts.Count} conflict(s).";
        _logger.ForCategory(LogCategory.Input).Information(
            "Input bindings saved ({Conflicts} conflict(s), per-game={PerGame}); {Gamepads} gamepad(s).",
            conflicts.Count,
            window.UseForGame,
            _gamepad?.ConnectedControllers ?? 0);
    }

    private byte[] SnapshotRam()
    {
        FiveDoMachine? machine = _machine;
        if (machine is null)
        {
            return [];
        }

        byte[]? snapshot = null;
        void Capture()
        {
            snapshot = RamSearch.Snapshot(machine.Memory.Ram, machine.Memory.RamSize);
        }

        if (_runner is not null && _running)
        {
            _runner.Invoke(Capture);
        }
        else
        {
            Capture();
        }

        return snapshot ?? [];
    }

    private void OnMemoryViewerAsync(object? sender, RoutedEventArgs e)
    {
        if (_machine is null)
        {
            StatusText.Text = "Open a game before opening the memory viewer.";
            return;
        }

        if (_memoryViewerWindow is { } existing)
        {
            existing.Activate();
            return;
        }

        var window = new MemoryViewerWindow(
            GetMemorySnapshot,
            RequestMemorySnapshot,
            AddCheatFromMemoryViewer);
        _memoryViewerWindow = window;
        window.Closed += (_, _) => _memoryViewerWindow = null;
        window.Show(this);
    }

    private void RequestMemorySnapshot()
    {
        FiveDoMachine? machine = _machine;
        if (machine is null)
        {
            return;
        }

        if (!_running || _runner is null)
        {
            lock (_memorySnapshotGate)
            {
                if (_memorySnapshot is not null
                    && _memorySnapshot.Frame == machine.FramesExecuted)
                {
                    return;
                }
            }

            if (_runner is not null)
            {
                try
                {
                    _runner.Invoke(() => CaptureMemorySnapshot(machine));
                }
                catch (InvalidOperationException)
                {
                    // The core is stopping or faulted; the next tick can try again.
                }
            }
            else
            {
                CaptureMemorySnapshot(machine);
            }

            return;
        }

        Interlocked.Exchange(ref _memorySnapshotRequested, 1);
    }

    private (MemoryViewerSnapshot? Snapshot, long Version) GetMemorySnapshot()
    {
        lock (_memorySnapshotGate)
        {
            return (_memorySnapshot, _memorySnapshotVersion);
        }
    }

    private void CaptureMemorySnapshot(FiveDoMachine machine)
    {
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(
            machine.Memory.Ram,
            machine.Memory.Layout,
            machine.FramesExecuted,
            machine.Cpu.ProgramCounter);
        lock (_memorySnapshotGate)
        {
            _memorySnapshot = snapshot;
            _memorySnapshotVersion++;
        }
    }

    private void CaptureRequestedMemorySnapshot()
    {
        if (Interlocked.Exchange(ref _memorySnapshotRequested, 0) == 0)
        {
            return;
        }

        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            CaptureMemorySnapshot(machine);
        }
    }

    private void InvalidateMemorySnapshot()
    {
        Interlocked.Exchange(ref _memorySnapshotRequested, 0);
        lock (_memorySnapshotGate)
        {
            _memorySnapshot = null;
            _memorySnapshotVersion++;
        }
    }

    private void OnHardwareInspector(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_machine is null)
        {
            StatusText.Text = "Open a game before opening the hardware inspector.";
            return;
        }

        if (_hardwareInspectorWindow is { } existing)
        {
            existing.Activate();
            return;
        }

        var callbacks = new HardwareInspectorCallbacks(
            GetHardwareSnapshot,
            RequestHardwareSnapshot,
            () => _machine is null || !_running,
            ToggleHardwarePause,
            AdvanceFrame,
            path => SaveNativeScreenshot(path, ScreenshotFormat.Png),
            () => AsyncEvent.Run(SaveDiagnosticsBundleAsync, "saving a diagnostics bundle"));
        var window = new HardwareInspectorWindow(callbacks);
        _hardwareInspectorWindow = window;
        window.Closed += (_, _) => _hardwareInspectorWindow = null;
        window.Show(this);
    }

    private void ToggleHardwarePause()
    {
        if (_machine is null)
        {
            return;
        }

        if (_running)
        {
            PauseEmulation(showLibrary: false);
        }
        else
        {
            StartEmulation(showGameView: true);
        }
    }

    private void RequestHardwareSnapshot()
    {
        FiveDoMachine? machine = _machine;
        if (machine is null)
        {
            return;
        }

        if (!_running || _runner is null)
        {
            if (_runner is not null)
            {
                try
                {
                    _runner.Invoke(() => CaptureHardwareSnapshot(machine));
                }
                catch (InvalidOperationException)
                {
                    // The core is stopping or faulted; the next tick can try again.
                }
            }
            else
            {
                CaptureHardwareSnapshot(machine);
            }

            return;
        }

        Interlocked.Exchange(ref _hardwareSnapshotRequested, 1);
    }

    private (HardwareInspectorSnapshot? Snapshot, long Version) GetHardwareSnapshot()
    {
        lock (_hardwareSnapshotGate)
        {
            return (_hardwareSnapshot, _hardwareSnapshotVersion);
        }
    }

    private void CaptureHardwareSnapshot(FiveDoMachine machine)
    {
        HardwareInspectorSnapshot snapshot = HardwareInspectorSnapshot.Capture(machine);
        lock (_hardwareSnapshotGate)
        {
            _hardwareSnapshot = snapshot;
            _hardwareSnapshotVersion++;
        }
    }

    private void CaptureRequestedHardwareSnapshot()
    {
        if (Interlocked.Exchange(ref _hardwareSnapshotRequested, 0) == 0)
        {
            return;
        }

        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            CaptureHardwareSnapshot(machine);
        }
    }

    private void InvalidateHardwareSnapshot()
    {
        Interlocked.Exchange(ref _hardwareSnapshotRequested, 0);
        lock (_hardwareSnapshotGate)
        {
            _hardwareSnapshot = null;
            _hardwareSnapshotVersion++;
        }
    }

    private bool AddCheatFromMemoryViewer(CheatEntry entry)
    {
        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Cheats are disabled in RetroAchievements hardcore mode.";
            return false;
        }

        try
        {
            ReloadCheats();
            if (_cheats is null)
            {
                return false;
            }

            var name = entry.Name;
            for (var suffix = 2; _cheats.Find(name) is not null && suffix < 1000; suffix++)
            {
                name = $"{entry.Name} ({suffix})";
            }

            entry.Name = name;
            CheatEntry added = _cheats.Add(entry);
            CheatStore.Save(_cheatPath, CheatDocument.FromSet(_gameId, _cheats));
            ReloadCheats();
            _runner?.ResetRewind();
            StatusText.Text = $"Cheat added: {added.Name} ({added.Code}).";
            ShowOsd($"Cheat added: {added.Name}.", OsdSeverity.Success);
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or FormatException
            or NotSupportedException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Memory-viewer cheat add failed.");
            StatusText.Text = "The cheat could not be added: " + exception.Message;
            return false;
        }
    }

    private GamepadState ReadGamepadPreview()
    {
        // The emulation thread polls the shared backend while a game is running. Outside
        // a session (or before the first frame) the UI owns the poll so the binding
        // editor still shows live controller state.
        if (_gamepad is null)
        {
            return GamepadState.Empty;
        }

        if (!_running)
        {
            _gamepad.Poll();
        }

        return _gamepad.GetRawState(0);
    }

    private IReadOnlyList<GamepadDeviceSnapshot> ReadGamepadDevices()
    {
        if (_gamepad is null)
        {
            return [];
        }

        if (!_running)
        {
            _gamepad.Poll();
        }

        return _gamepad.GetDevices();
    }

    private void ApplyAudioSettings()
    {
        AppSettings effective = _settings.CreateEffectiveForGame(_gameId);
        bool channelSwapChanged = _audioChannelSwap != effective.AudioChannelSwap;
        bool timeStretchChanged =
            _audioTimeStretchEnabled != effective.AudioTimeStretchEnabled
            || _audioTimeStretchMaxSpeed != effective.AudioTimeStretchMaxSpeed;
        _audioChannelSwap = effective.AudioChannelSwap;
        _audioTimeStretchEnabled = effective.AudioTimeStretchEnabled;
        _audioTimeStretchMaxSpeed = effective.AudioTimeStretchMaxSpeed;
        if (_machine is not null)
        {
            _machine.CdAudioVolume = effective.CdAudioVolume;
            _machine.CdAudioMuted = effective.CdAudioMuted;
        }

        EnsureAudioInitialized(effective);
        if ((channelSwapChanged || timeStretchChanged) && _machine is not null)
        {
            UpdateAudioSink();
        }
    }

    private void EnsureAudioInitialized(AppSettings effective)
    {
        if (!effective.AudioEnabled)
        {
            OpenAlAudioOutput? disabledOutput = _audio;
            _audio = null;
            if (_machine is not null)
            {
                // Detach the sink while the old output is still alive so the core thread
                // cannot push samples into a disposed object.
                UpdateAudioSink();
            }

            RetireAudioOutput(disabledOutput);
            return;
        }

        bool configurationChanged =
            !string.Equals(_audioDevice, effective.AudioDevice, StringComparison.Ordinal)
            || _audioBufferMilliseconds != effective.AudioBufferMilliseconds
            || _audioSyncMilliseconds != effective.AudioSyncMilliseconds;
        if (_audio is not null && !configurationChanged)
        {
            _audio.Volume = effective.Volume;
            return;
        }

        OpenAlAudioOutput? previous = _audio;
        OpenAlAudioOutput? replacement = OpenAlAudioOutput.TryCreateLive(
            effective.AudioBufferMilliseconds,
            effective.AudioDevice,
            effective.AudioSyncMilliseconds,
            out var audioError);
        if (replacement is not null)
        {
            replacement.Volume = effective.Volume;
            _audio = replacement;
            _lastAudioNoticeSequence = 0;
            replacement.DeviceNotice += OnAudioDeviceNotice;
            if (replacement.LastNotice is { } initialNotice)
            {
                HandleAudioDeviceNotice(replacement, initialNotice);
            }

            _audioDevice = effective.AudioDevice;
            _audioBufferMilliseconds = effective.AudioBufferMilliseconds;
            _audioSyncMilliseconds = effective.AudioSyncMilliseconds;
            if (_machine is not null)
            {
                UpdateAudioSink();
            }

            RetireAudioOutput(previous);
            _logger.ForCategory(LogCategory.Audio).Information(
                "OpenAL audio ready ({SampleRate} Hz stereo, {BufferMs} ms, sync {SyncMs} ms, device {Device}).",
                OpenAlAudioOutput.OutputSampleRate,
                _audioBufferMilliseconds,
                _audioSyncMilliseconds,
                string.IsNullOrWhiteSpace(_audioDevice) ? "default" : _audioDevice);
        }
        else
        {
            _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Warning(
                "OpenAL audio is unavailable; emulation continues silently ({Error}).",
                audioError ?? "unknown error");
            if (previous is not null)
            {
                _audio = previous;
            }
        }
    }

    private void RetireAudioOutput(OpenAlAudioOutput? output)
    {
        if (output is null)
        {
            return;
        }

        output.DeviceNotice -= OnAudioDeviceNotice;
        output.Dispose();
    }

    private void OnAudioDeviceNotice(object? sender, AudioDeviceNoticeEventArgs e)
    {
        if (sender is not OpenAlAudioOutput output)
        {
            return;
        }

        Dispatcher.UIThread.Post(() => HandleAudioDeviceNotice(output, e.Notice));
    }

    private void HandleAudioDeviceNotice(OpenAlAudioOutput output, AudioDeviceNotice notice)
    {
        if (!ReferenceEquals(output, _audio) || notice.Sequence <= _lastAudioNoticeSequence)
        {
            return;
        }

        _lastAudioNoticeSequence = notice.Sequence;
        switch (notice.Kind)
        {
            case AudioDeviceNoticeKind.DeviceFallback:
            case AudioDeviceNoticeKind.DeviceLost:
            case AudioDeviceNoticeKind.DeviceWaiting:
                _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Warning(
                    "{Message}",
                    notice.Message);
                ShowOsd(notice.Message, OsdSeverity.Warning);
                break;
            default:
                _logger.ForCategory(LogCategory.Audio).Information("{Message}", notice.Message);
                ShowOsd(notice.Message, OsdSeverity.Success);
                break;
        }
    }

    private void OnHighResChanged(object? sender, RoutedEventArgs e)
    {
        var enabled = HighResMenuItem.IsChecked;
        var changed = false;
        GameProfile? gameProfile = _settings.GetGameProfile(_gameId);
        if (gameProfile?.HighResolution is not null && !string.IsNullOrWhiteSpace(_gameId))
        {
            GameProfile updated = gameProfile.Clone();
            updated.HighResolution = enabled;
            if (!enabled)
            {
                updated.TrueHighResolution = false;
            }

            _settings.SetGameProfile(_gameId, updated);
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(_gameId)
            && _settings.GetGameSettingsOverride(_gameId) is { } gameOverride
            && (gameOverride.HighResolution is not null || gameOverride.TrueHighResolution is not null))
        {
            GameSettingsOverride updatedOverride = gameOverride.Clone();
            if (updatedOverride.HighResolution is not null)
            {
                updatedOverride.HighResolution = enabled;
            }

            if (!enabled && updatedOverride.TrueHighResolution is true)
            {
                updatedOverride.TrueHighResolution = false;
            }

            _settings.SetGameSettingsOverride(_gameId, updatedOverride);
            changed = true;
        }

        if (_settings.HighResolution != enabled
            || (!enabled && _settings.TrueHighResolution))
        {
            _settings.HighResolution = enabled;
            if (!enabled)
            {
                _settings.TrueHighResolution = false;
            }

            changed = true;
        }

        if (!changed)
        {
            return;
        }

        AppSettingsStore.Save(_settings);
        if (enabled)
        {
            _logger.ForCategory(LogCategory.Video).Information("High-resolution mode enabled.");
        }
        else
        {
            _logger.ForCategory(LogCategory.Video).Information("High-resolution mode disabled.");
        }
        if (_machine is null)
        {
            StatusText.Text = enabled
                ? "High-resolution mode enabled for the next game."
                : "High-resolution mode disabled.";
            return;
        }

        RecreateMachine();
    }

    private void RecreateMachine(bool flushNvram = true)
    {
        StopInputRecording(save: true);
        StopAudioRecording();
        StopGifRecording();
        StopMp4Recording();
        StopMovie(save: true);
        if (flushNvram)
        {
            FlushNvram();
        }
        var discPath = _settings.DiscPath;
        GameRecord? record = _gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(_gameId);
        ResolvedBios resolved = BiosResolver.Resolve(_settings.CreateEffectiveForGame(_gameId), _gameId, record, discPath);
        if (!resolved.HasPrimary || !File.Exists(resolved.PrimaryPath))
        {
            StatusText.Text = $"Reload the BIOS to apply the emulation mode: {resolved.Reason}";
            return;
        }

        _running = false;
        SetPlayState(running: false);
        if (_runner is not null)
        {
            // Do not dispose the machine or disc while the old core thread can still
            // be using them. StopAndWait keeps the UI warning and leaves everything
            // intact so the operator can retry the setting change.
            if (!_runner.StopAndWait())
            {
                StatusText.Text =
                    "The core thread did not stop; the machine was not restarted.";
                _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                    "Emulation option change could not stop the core thread; the machine was not restarted.");
                return;
            }

            StopGdbStub();
            _runner.Dispose();
            _runner = null;
        }

        _achievements?.Dispose();
        _achievements = null;
        _machine = null;
        _disc?.Dispose();
        _disc = null;
        _biosLoaded = false;
        _biosMd5 = string.Empty;
        _bios2Md5 = string.Empty;
        _biosSelectionReason = string.Empty;
        OpenBiosPath(resolved.PrimaryPath!, resolved.SecondaryPath, persist: false, resolved.Reason);
        if (!string.IsNullOrWhiteSpace(discPath) && File.Exists(discPath))
        {
            OpenDiscPath(discPath);
        }

        ShowLibraryView();
        StatusText.Text = "Emulation options changed; machine restarted.";
    }

    private void ApplyOsdSettings()
    {
        OsdOptions options;
        try
        {
            options = _settings.ToOsdOptions();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Invalid OSD settings; using defaults.");
            options = new OsdOptions();
        }

        OsdList.IsVisible = options.Enabled;
        OsdList.Opacity = options.Opacity;
        OsdList.HorizontalAlignment = options.Position switch
        {
            OsdPosition.TopLeft or OsdPosition.BottomLeft => global::Avalonia.Layout.HorizontalAlignment.Left,
            OsdPosition.TopCenter or OsdPosition.BottomCenter => global::Avalonia.Layout.HorizontalAlignment.Center,
            _ => global::Avalonia.Layout.HorizontalAlignment.Right,
        };
        OsdList.VerticalAlignment = options.Position is OsdPosition.TopLeft
            or OsdPosition.TopCenter
            or OsdPosition.TopRight
            ? global::Avalonia.Layout.VerticalAlignment.Top
            : global::Avalonia.Layout.VerticalAlignment.Bottom;
        _osdNotifications.Lifetime = TimeSpan.FromMilliseconds(options.DurationMilliseconds);
        if (!options.Enabled)
        {
            _osdNotifications.Clear();
            SyncOsdEntries();
            _osdTimer?.Stop();
        }
    }

    private RetroAchievementsService CreateAchievementsService(IAchievementMemory memory) =>
        new(
            memory,
            _settings.CreateRetroAchievementsSettings(),
            pendingUnlockPath: Path.Combine(
                AppSettingsStore.DefaultDirectory,
                "retroachievements-pending.json"),
            pendingLeaderboardPath: Path.Combine(
                AppSettingsStore.DefaultDirectory,
                "retroachievements-leaderboard-pending.json"));

    private void OnRetroAchievementsLogin()
    {
        if (_achievements is null)
        {
            return;
        }

        _settings.ApplyRetroAchievementsSettings(_achievements.Settings);
        _ = AppSettingsStore.Save(_settings);
        _logger.ForCategory(LogCategory.Host).Information(
            "RetroAchievements login succeeded.");

        if (_settings.RetroAchievementsEnabled
            && _settings.RetroAchievementsHardcore
            && _disc is not null
            && _machine is not null
            && _runner is not null)
        {
            RetroAchievementsService achievements = _achievements;
            _runner.Invoke(() =>
            {
                _machine.Reset();
                achievements.ResetRuntime();
            });

            // Login may have opened a session before the reset. Restart it now so the
            // hardcore session begins from the reset game state.
            RetroAchievementsState state = achievements.State;
            if (!string.IsNullOrWhiteSpace(state.GameHash))
            {
                achievements.BeginGame(state.GameHash, state.GameTitle);
            }

            StatusText.Text = "RetroAchievements hardcore session started: game reset.";
            ShowOsd("Hardcore session started. The game was reset.", OsdSeverity.Warning);
        }
    }

    private void OnRetroAchievementsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowRetroAchievementsAsync, "showing RetroAchievements");
    }

    private async Task ShowRetroAchievementsAsync()
    {
        if (_achievements is null)
        {
            _achievements = CreateAchievementsService(new ZeroAchievementMemory());
        }

        var window = new RetroAchievementsWindow(
            _achievements,
            _settings.CreateRetroAchievementsSettings(),
            settings => ApplyRetroAchievementsSettings(settings),
            SaveRetroAchievementsWebApiKey);

        await window.ShowDialog(this).ConfigureAwait(true);
    }

    private void SaveRetroAchievementsWebApiKey(string webApiKey)
    {
        _settings.RetroAchievementsWebApiKey = webApiKey;
        if (!AppSettingsStore.Save(_settings))
        {
            StatusText.Text = "The RetroAchievements web API key could not be saved securely.";
        }
    }

    private void ApplyRetroAchievementsSettings(RetroAchievementsSettings settings, bool save = true)
    {
        bool wasEffectiveHardcore = _achievements is { } service
            && service.State.Enabled
            && service.State.Hardcore;
        bool enteringHardcore = !wasEffectiveHardcore && settings.Enabled && settings.Hardcore;
        if (enteringHardcore && !string.IsNullOrEmpty(_patchSetHash))
        {
            settings.Hardcore = false;
            enteringHardcore = false;
            ShowOsd(
                "Hardcore is unavailable while game patches are active; staying casual.",
                OsdSeverity.Warning);
        }

        // Switching casual -> hardcore must reset the game before the hardcore
        // session starts. Doing it after ApplySettings would briefly evaluate the
        // pre-reset game as hardcore.
        if (enteringHardcore)
        {
            EnterRetroAchievementsHardcore();
        }

        _settings.ApplyRetroAchievementsSettings(settings);
        _achievements?.ApplySettings(settings);
        SyncInputAssists(showNotice: true);
        UpdateAutoSaveMenu();

        if (save && !AppSettingsStore.Save(_settings))
        {
            StatusText.Text = "RetroAchievements settings could not be saved; check the data folder permissions.";
        }
    }

    private void EnterRetroAchievementsHardcore()
    {
        // Hardcore compliance forbids TAS/recorded-input playback and requires a full
        // game reset when switching from casual to hardcore mid-session.
        StopInputRecording(save: true);
        StopMovie(save: true);
        CancelFastForward();
        if (_runner is not null)
        {
            _runner.SlowMotionFactor = 1;
        }

        UpdateSlowMotionUi();

        if (_disc is not null && _machine is not null && _runner is not null)
        {
            _runner.Invoke(() =>
            {
                _machine.Reset();
                _achievements?.ResetRuntime();
            });
            StatusText.Text = "RetroAchievements hardcore enabled: game reset.";
            ShowOsd("Hardcore enabled. The game was reset.", OsdSeverity.Warning);
            return;
        }

        StatusText.Text = "RetroAchievements hardcore enabled.";
        ShowOsd("Hardcore mode enabled.", OsdSeverity.Warning);
    }

    private void OnRetroAchievementsNotification(AchievementNotification notification)
    {
        if (!_settings.RetroAchievementsEnabled)
        {
            return;
        }

        bool show = notification.Kind switch
        {
            AchievementNotificationKind.AchievementUnlocked => _settings.RetroAchievementsShowNotifications,
            AchievementNotificationKind.AchievementProgress => _settings.RetroAchievementsShowProgressNotifications,
            AchievementNotificationKind.GameIdentified => _settings.RetroAchievementsShowNotifications && !_retroAchievementsGameNotified,
            AchievementNotificationKind.GameNotIdentified => _settings.RetroAchievementsShowNotifications,
            AchievementNotificationKind.LeaderboardStarted or
                AchievementNotificationKind.LeaderboardCanceled or
                AchievementNotificationKind.LeaderboardSubmitted => _settings.RetroAchievementsShowLeaderboardNotifications,
            AchievementNotificationKind.Error => true,
            _ => false,
        };

        if (notification.Kind == AchievementNotificationKind.GameIdentified)
        {
            _retroAchievementsGameNotified = true;
        }

        if (ShouldCaptureAchievementScreenshot(
                notification,
                _settings.RetroAchievementsScreenshotOnUnlock)
            && _machine is not null)
        {
            CaptureScreenshot($"achievement-{notification.AchievementId}", quiet: true);
        }

        if (ShouldShowAchievementOverlay(
                notification,
                _settings.RetroAchievementsShowNotifications))
        {
            ShowAchievementUnlock(notification);
            return;
        }

        if (!show)
        {
            return;
        }

        string text = notification.Kind switch
        {
            AchievementNotificationKind.AchievementUnlocked =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Achievement unlocked: {notification.Title} ({notification.Points} pts)"),
            AchievementNotificationKind.AchievementProgress =>
                $"{notification.Title}: {notification.Message}",
            AchievementNotificationKind.LeaderboardStarted =>
                $"Leaderboard: {notification.Title} started.",
            AchievementNotificationKind.LeaderboardCanceled =>
                $"Leaderboard: {notification.Title} canceled.",
            AchievementNotificationKind.LeaderboardSubmitted =>
                $"Leaderboard: {notification.Message}",
            AchievementNotificationKind.GameIdentified when notification.Hardcore =>
                $"{notification.Message} Hardcore mode active.",
            _ => notification.Message,
        };

        OsdSeverity severity = notification.Kind switch
        {
            AchievementNotificationKind.AchievementUnlocked => OsdSeverity.Success,
            AchievementNotificationKind.GameIdentified => OsdSeverity.Success,
            AchievementNotificationKind.Error => OsdSeverity.Warning,
            AchievementNotificationKind.GameNotIdentified => OsdSeverity.Warning,
            _ => OsdSeverity.Info,
        };

        ShowOsd(text, severity, notification.BadgeUrl);
    }

    /// <summary>Returns whether an unlock should write a tagged screenshot.</summary>
    /// <param name="notification">Achievement notification.</param>
    /// <param name="enabled">Whether the persisted option is enabled.</param>
    /// <returns><see langword="true"/> for an enabled achievement unlock.</returns>
    internal static bool ShouldCaptureAchievementScreenshot(
        AchievementNotification notification,
        bool enabled)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return enabled && notification.Kind == AchievementNotificationKind.AchievementUnlocked;
    }

    /// <summary>Returns whether an unlock should show the in-game badge overlay.</summary>
    /// <param name="notification">Achievement notification.</param>
    /// <param name="notificationsEnabled">Whether unlock notifications are enabled.</param>
    /// <returns><see langword="true"/> for an enabled achievement unlock.</returns>
    internal static bool ShouldShowAchievementOverlay(
        AchievementNotification notification,
        bool notificationsEnabled)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return notificationsEnabled
            && notification.Kind == AchievementNotificationKind.AchievementUnlocked;
    }

    private void ShowAchievementUnlock(AchievementNotification notification)
    {
        AchievementUnlockBadge.Url = notification.BadgeUrl;
        AchievementUnlockTitle.Text = notification.Title;
        AchievementUnlockPoints.Text = notification.Points > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{notification.Points} points")
            : "Unofficial";
        AchievementUnlockPanel.IsVisible = true;
        if (_achievementUnlockTimer is null)
        {
            _achievementUnlockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _achievementUnlockTimer.Tick += (_, _) =>
            {
                _achievementUnlockTimer?.Stop();
                AchievementUnlockPanel.IsVisible = false;
                AchievementUnlockBadge.Url = null;
            };
        }

        _achievementUnlockTimer.Stop();
        _achievementUnlockTimer.Start();
    }

    private void OnRetroAchievementsStateChanged(RetroAchievementsState state)
    {
        SyncInputAssists(showNotice: true);
        if (RetroAchievementsText is null)
        {
            return;
        }

        if (!state.Enabled)
        {
            RetroAchievementsText.Text = string.Empty;
            ToolTip.SetTip(RetroAchievementsText, "RetroAchievements is disabled.");
            return;
        }

        if (!state.LoggedIn)
        {
            RetroAchievementsText.Text = "RA: signed out";
            ToolTip.SetTip(RetroAchievementsText, "Sign in from Configuration > RetroAchievements.");
            return;
        }

        if (state.GameLoaded)
        {
            string mode = state.Hardcore
                ? RetroAchievementsCompliance.HardcoreApproved ? " hardcore" : " hardcore (pending)"
                : " softcore";
            string pending = state.PendingUnlocks + state.PendingLeaderboardScores > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $" · {state.PendingUnlocks + state.PendingLeaderboardScores} pending")
                : string.Empty;
            RetroAchievementsText.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"RA{mode}: {state.UnlockedAchievements}/{state.TotalAchievements} · {state.UnlockedPoints}/{state.TotalPoints} pts{pending}");
        }
        else
        {
            string mode = state.Hardcore
                ? RetroAchievementsCompliance.HardcoreApproved ? " hardcore" : " hardcore (pending)"
                : string.Empty;
            string pending = state.PendingUnlocks + state.PendingLeaderboardScores > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $" · {state.PendingUnlocks + state.PendingLeaderboardScores} pending")
                : string.Empty;
            RetroAchievementsText.Text = $"RA{mode}: {state.Username}{pending}";
        }

        ToolTip.SetTip(RetroAchievementsText, string.IsNullOrWhiteSpace(state.RichPresence)
            ? state.Status
            : $"{state.Status}\n{state.RichPresence}");
    }

    private void ShowOsd(
        string text,
        OsdSeverity severity = OsdSeverity.Info,
        string? badgeUrl = null)
    {
        if (!_settings.OsdEnabled)
        {
            return;
        }

        if (_osdNotifications.Enqueue(text, severity, DateTimeOffset.UtcNow, badgeUrl) is null)
        {
            return;
        }

        SyncOsdEntries();
        if (_osdTimer is null)
        {
            _osdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _osdTimer.Tick += (_, _) =>
            {
                if (_osdNotifications.RemoveExpired(DateTimeOffset.UtcNow) > 0)
                {
                    SyncOsdEntries();
                }

                if (_osdNotifications.Count == 0)
                {
                    _osdTimer?.Stop();
                }
            };
        }

        _osdTimer.Start();
    }

    private void SyncOsdEntries()
    {
        _osdEntries.Clear();
        foreach (OsdMessage message in _osdNotifications.Messages)
        {
            _osdEntries.Add(new OsdEntry(message.Text, message.Severity, message.BadgeUrl));
        }
    }

    private void ToggleQuickMenu()
    {
        if (_quickMenuOpen)
        {
            CloseQuickMenu();
            return;
        }

        if (!_settings.QuickMenuEnabled)
        {
            StatusText.Text = "The quick menu is disabled in Settings.";
            ShowOsd("The quick menu is disabled in Settings.", OsdSeverity.Warning);
            return;
        }

        if (!EmulationView.IsVisible || _machine is null)
        {
            StatusText.Text = "Boot a disc before opening the quick menu.";
            ShowOsd("Boot a disc before opening the quick menu.", OsdSeverity.Warning);
            return;
        }

        _quickMenuOpen = true;
        _escapeQuit.Disarm();
        _quickMenuResumeAfterClose = _running;
        if (_running)
        {
            PauseEmulation(showLibrary: false);
        }

        UpdateQuickMenuState();
        QuickMenuPanel.IsVisible = true;
        _input.Keyboard.Reset();
        QuickMenuResumeButton.Focus();
    }

    private void CloseQuickMenu(bool resume = true)
    {
        if (!_quickMenuOpen)
        {
            return;
        }

        _quickMenuOpen = false;
        QuickMenuPanel.IsVisible = false;
        var shouldResume = resume
            && _quickMenuResumeAfterClose
            && _machine is not null
            && (_biosLoaded || _moviePlayback is not null);
        _quickMenuResumeAfterClose = false;
        if (shouldResume)
        {
            StartEmulation(showGameView: false);
        }
    }

    private void UpdateQuickMenuState()
    {
        var multiplier = 4;
        try
        {
            multiplier = _settings.ResolveFastForwardMultiplier();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            // A hand-edited settings file can carry an invalid multiplier; the quick
            // menu still opens and StartFastForward falls back to the same value.
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "Fast-forward multiplier in settings is invalid; using the default.");
        }

        QuickMenuResumeButton.Content = _running ? "Pause" : "Resume";
        QuickMenuFastForwardButton.Content = _fastForwardHeld
            ? "Stop Fast-Forward"
            : $"Fast-Forward ({multiplier}x)";
        UpdateSlowMotionUi();
        InputDeviceType gamegun = _input.Devices.GetDevice(
            Math.Clamp(_gamegunPort, 0, PbusEncoder.MaxPorts - 1));
        QuickMenuGamegunButton.Content =
            gamegun is InputDeviceType.Lightgun or InputDeviceType.ArcadeLightgun
                ? "Disconnect Gamegun"
                : "Connect Gamegun";
        QuickMenuSubtitleText.Text = _machine is null
            ? "No machine loaded."
            : $"{_gameName} · frame {_machine.FramesExecuted} · slot {_slots.CurrentSlot + 1}";
    }

    private void MoveQuickMenuFocus(int delta)
    {
        var focused = FocusManager.GetFocusedElement() as Button;
        var index = focused is null ? -1 : Array.IndexOf(_quickMenuButtons, focused);
        if (index < 0)
        {
            index = 0;
        }
        else
        {
            index = (index + delta + _quickMenuButtons.Length) % _quickMenuButtons.Length;
        }

        _quickMenuButtons[index].Focus();
    }

    private void OnQuickMenuResume(object? sender, RoutedEventArgs e)
    {
        if (_running)
        {
            PauseEmulation(showLibrary: false);
            CloseQuickMenu(resume: false);
            ShowOsd("Emulation paused.");
            return;
        }

        CloseQuickMenu(resume: false);
        StartEmulation(showGameView: false);
        ShowOsd("Emulation resumed.");
    }

    private void OnQuickMenuSave(object? sender, RoutedEventArgs e)
    {
        SaveStateToCurrentSlot();
        CloseQuickMenu();
    }

    private void OnQuickMenuLoad(object? sender, RoutedEventArgs e)
    {
        LoadStateFromCurrentSlot();
        CloseQuickMenu();
    }

    private void OnQuickMenuRewind(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu();
        RewindSeconds(1);
    }

    private void OnQuickMenuFastForward(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu();
        if (!_running)
        {
            StartEmulation(showGameView: false);
        }

        StartFastForward();
    }

    private void OnQuickMenuSlowMotion(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu();
        if (!_running)
        {
            StartEmulation(showGameView: false);
        }

        CycleSlowMotion();
    }

    private void OnQuickMenuGamegun(object? sender, RoutedEventArgs e)
    {
        ToggleGamegun();
        CloseQuickMenu();
    }

    private void OnQuickMenuScreenshot(object? sender, RoutedEventArgs e)
    {
        CaptureScreenshot();
        CloseQuickMenu();
    }

    private void OnQuickMenuReset(object? sender, RoutedEventArgs e)
    {
        ResetMachine();
        CloseQuickMenu();
    }

    private void OnQuickMenuCheats(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu(resume: false);
        AsyncEvent.Run(ShowCheatsAsync, "showing cheats");
    }

    private void OnQuickMenuSettings(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu(resume: false);
        AsyncEvent.Run(ShowSettingsAsync, "showing settings");
    }

    private void OnQuickMenuStop(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu(resume: false);
        AsyncEvent.Run(StopEmulationAsync, "stopping emulation");
    }

    private void OnQuickMenuClose(object? sender, RoutedEventArgs e)
    {
        CloseQuickMenu();
    }

    private void ResetFrameInterpolation()
    {
        Video.ResetInterpolation();
        Direct3DVideo.ResetInterpolation();
        VulkanVideo.ResetInterpolation();
    }

    private void OnCoreStatus(CoreStatus status)
    {
        _ipcLastStatus = status;
        if (_gamepad?.ConsumeQuickMenuToggle() == true && _settings.QuickMenuEnabled)
        {
            ToggleQuickMenu();
        }

        ProcessGamepadHotkeys();

        if (_quickMenuOpen)
        {
            UpdateQuickMenuState();
        }

        if (status.RunAheadAutoDisabled && !_runAheadAutoDisabledShown)
        {
            _runAheadAutoDisabledShown = true;
            ShowOsd(
                "Run-ahead disabled automatically (frame budget or incompatible state).",
                OsdSeverity.Warning);
        }

        long presents = _displayPresents;
        _displayPresents = 0;
        long presentNow = Stopwatch.GetTimestamp();
        double presentSeconds = (presentNow - _presentRateStartTicks) / (double)Stopwatch.Frequency;
        _presentRateStartTicks = presentNow;
        var display = _configuredDisplayRefreshRate == AppSettings.DefaultDisplayRefreshRate && !_vrrActive
            ? string.Empty
            : $"  display {(presentSeconds > 0 ? presents / presentSeconds : 0):F0} Hz"
                + (_frameInterpolationActive ? " interp" : _vrrActive ? " vrr" : string.Empty);
        var skip = status.FrameSkipMode == FrameSkipMode.Off && status.FrameSkipCadence <= 1
            ? string.Empty
            : $" ({FrameSkipPolicy.Describe(status.FrameSkipMode, status.FrameSkipCadence)})";
        FpsText.Text = $"{status.FramesPerSecond,5:F1} fps{display}{skip}";
        if (OverlayPanel.IsVisible)
        {
            var gpu = _direct3DPresenter
                ? Direct3DVideo.GpuMilliseconds
                : _vulkanPresenter ? VulkanVideo.GpuMilliseconds : Video.GpuMilliseconds;
            var present = _direct3DPresenter
                ? Direct3DVideo.PresentMilliseconds
                : _vulkanPresenter ? VulkanVideo.PresentMilliseconds : Video.PresentMilliseconds;
            var timing = gpu is null
                ? $"present {present:F2} ms"
                : $"gpu {gpu.Value:F2} ms  present {present:F2} ms";
            var audio = _audio is null
                ? string.Empty
                : $"  audio {_audio.LatencyMilliseconds:F0}ms {_audio.BufferedFrames}f q{_audio.QueuedBuffers} u{_audio.UnderrunBuffers} "
                    + $"d{_audio.SamplesDropped} {FormatAudioMeter(_audio.TakePeakLevel())}"
                    + (_audioTimeStretchSink is { StageLatencyMilliseconds: > 0 } stretch
                        ? $" st{stretch.StageLatencyMilliseconds:F0}ms"
                        : string.Empty);
            var shown = status.PresentedFramesPerSecond > 0 && status.PresentedFramesPerSecond < status.FramesPerSecond - 0.5
                ? $"  shown {status.PresentedFramesPerSecond:F1}"
                : string.Empty;
            var latency = status.LatencySamples > 0
                ? $"  in {status.InputLatencyMilliseconds:F1}/{status.InputLatencyMaxMilliseconds:F1}ms"
                : string.Empty;
            var latencyMode = status.RunAheadFrames > 0
                ? $"  ra{status.RunAheadFrames}"
                : status.RunAheadAutoDisabled ? "  ra-off" : string.Empty;
            if (status.FrameDelayFrames > 0)
            {
                latencyMode += $" fd{status.FrameDelayFrames}";
            }

            OverlayText.Text =
                $"{status.FramesPerSecond,5:F1}/{status.TargetFramesPerSecond:F2} fps{display}{shown}{skip}  "
                + $"{status.Cycles,6} cyc  PC 0x{status.ProgramCounter:x8}  {timing}{audio}{latency}{latencyMode}";

            double targetMilliseconds = status.TargetFramesPerSecond > 0
                ? 1000.0 / status.TargetFramesPerSecond
                : 1000.0 / 60.0;
            if (_presentCadence.TryGetSnapshot(targetMilliseconds, out PresentCadenceSnapshot cadence))
            {
                OverlayStatsText.Text =
                    $"p50 {cadence.P50Milliseconds,5:F2}  p95 {cadence.P95Milliseconds,5:F2}  "
                    + $"p99 {cadence.P99Milliseconds,5:F2}  max {cadence.Timing.MaxMs,5:F2} ms  "
                    + $"drop {cadence.DroppedFrames,2}  {cadence.Hertz:F1} Hz";
                if (_settings.ShowOverlayGraph)
                {
                    int sampleCount = _presentCadence.CopySamples(_overlaySamples);
                    OverlayGraph.SetSamples(
                        _overlaySamples.AsSpan(0, sampleCount),
                        targetMilliseconds);
                }

                if (_settings.ShowOverlayStages)
                {
                    var stageGpu = gpu is null ? string.Empty : $"gpu {gpu.Value,4:F2} ms  ";
                    var stageAudio = _audio is null
                        ? string.Empty
                        : $"  audio {_audio.LatencyMilliseconds,3:F0} ms q{_audio.QueuedBuffers} "
                            + $"u{_audio.UnderrunBuffers} d{_audio.SamplesDropped}";
                    OverlayStagesText.Text =
                        $"core {status.CoreMilliseconds,4:F2} ms  {stageGpu}present {present,4:F2} ms{stageAudio}";
                }
            }
            else
            {
                OverlayStatsText.Text = "collecting frame times...";
                OverlayStagesText.Text = string.Empty;
            }
        }

        if (InputDisplayPanel.IsVisible)
        {
            var disc = status.DiscPresent
                ? "disc"
                : status.TrayOpen ? "tray open" : "no disc";
            InputFrameText.Text =
                $"frame {status.Frames} · lag {status.LagFrames}"
                + (status.IsLagFrame ? " LAG" : string.Empty)
                + $" · skip {status.SkippedFrames} · {disc}";
            InputButtonsText.Text =
                $"P{status.InputPlayer} {PbusDecoder.FormatButtons(status.Player1)}";
        }

        LogPresentCadence(status);
    }

    private void LogPresentCadence(CoreStatus status)
    {
        long now = Stopwatch.GetTimestamp();
        if (_cadenceLogTimestamp == 0)
        {
            _cadenceLogTimestamp = now;
            return;
        }

        // Keep the diagnostic low-rate: one entry per ten seconds is enough to see
        // the cadence and input latency without flooding the log during gameplay.
        if (now - _cadenceLogTimestamp < Stopwatch.Frequency * 10)
        {
            return;
        }

        if (!_presentCadence.TryGetSnapshot(out PresentCadenceSnapshot cadence))
        {
            return;
        }

        _cadenceLogTimestamp = now;
        string input = status.LatencySamples > 0
            ? $"{status.InputLatencyMilliseconds:F1}/{status.InputLatencyMaxMilliseconds:F1} ms "
                + $"({status.LatencySamples} samples)"
            : "not sampled";
        _logger.ForCategory(LogCategory.Video).Information(
            "Display cadence: {Hertz:F2} Hz ({Mean:F2} ms mean, p50 {P50:F2}, p95 {P95:F2}, p99 {P99:F2}; {Samples} presents); configured {Configured} Hz; VRR {Vrr}; {Renderer}; input-to-submit {Input}.",
            cadence.Hertz,
            cadence.MeanMilliseconds,
            cadence.P50Milliseconds,
            cadence.P95Milliseconds,
            cadence.P99Milliseconds,
            cadence.Samples,
            _configuredDisplayRefreshRate,
            _vrrActive,
            ActiveRendererName(),
            input);
        _presentCadence.Reset();
    }

    private string ActiveRendererName()
    {
        if (_direct3DPresenter)
        {
            return "Direct3D 11";
        }

        if (_vulkanPresenter)
        {
            return "Vulkan";
        }

        if (_cpuTimer is not null)
        {
            return _cpuVideo is VulkanOffscreenRenderer ? "Vulkan (Metal)" : "CPU";
        }

        return "OpenGL";
    }

    private void OnInputDisplayChanged(object? sender, RoutedEventArgs e)
    {
        SetInputDisplay(InputDisplayMenuItem.IsChecked);
    }

    private void ToggleInputDisplay()
    {
        SetInputDisplay(!_settings.ShowInputDisplay);
    }

    private void SetInputDisplay(bool enabled)
    {
        if (_settings.ShowInputDisplay == enabled)
        {
            InputDisplayMenuItem.IsChecked = enabled;
            InputDisplayPanel.IsVisible = enabled;
            return;
        }

        _settings.ShowInputDisplay = enabled;
        InputDisplayMenuItem.IsChecked = enabled;
        InputDisplayPanel.IsVisible = enabled;
        AppSettingsStore.Save(_settings);
        ShowOsd(enabled ? "Input display on." : "Input display off.");
    }

    private void OnOverlayChanged(object? sender, RoutedEventArgs e)
    {
        SetOverlayVisible(OverlayMenuItem.IsChecked);
    }

    private void SetOverlayVisible(bool enabled)
    {
        _settings.ShowOverlay = enabled;
        OverlayPanel.IsVisible = enabled;
        OverlayMenuItem.IsChecked = enabled;
        AppSettingsStore.Save(_settings);
        ShowOsd(enabled ? "Performance overlay on." : "Performance overlay off.");
    }

    private void ResetOverlayStatistics()
    {
        OverlayStatsText.Text = string.Empty;
        OverlayStagesText.Text = string.Empty;
        OverlayGraph.Clear();
    }

    private void ApplyOverlaySettings()
    {
        double opacity = double.IsFinite(_settings.OverlayOpacity)
            ? Math.Clamp(_settings.OverlayOpacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity)
            : 0.85;
        double scale = double.IsFinite(_settings.OverlayScale)
            ? Math.Clamp(_settings.OverlayScale, AppSettings.MinOverlayScale, AppSettings.MaxOverlayScale)
            : 1.0;
        OverlayPanel.Opacity = opacity;
        OverlayPanel.Margin = new Thickness(
            8 + _settings.OverlayOffsetX,
            8 + _settings.OverlayOffsetY,
            0,
            0);
        OverlayText.FontSize = 12 * scale;
        OverlayStatsText.FontSize = 11 * scale;
        OverlayStagesText.FontSize = 11 * scale;
        OverlayPanel.MaxWidth = 900 * scale;
        OverlayGraph.Width = 300 * scale;
        OverlayGraph.Height = 52 * scale;
        OverlayGraph.IsVisible = _settings.ShowOverlayGraph;
        OverlayStagesText.IsVisible = _settings.ShowOverlayStages;
    }

    private void OnOverlayPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(OverlayPanel).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _overlayDragging = true;
        _overlayDragStart = e.GetPosition(this);
        _overlayDragOffsetX = _settings.OverlayOffsetX;
        _overlayDragOffsetY = _settings.OverlayOffsetY;
        e.Pointer.Capture(OverlayPanel);
        e.Handled = true;
    }

    private void OnOverlayPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_overlayDragging)
        {
            return;
        }

        Point position = e.GetPosition(this);
        SetOverlayOffset(
            _overlayDragOffsetX + position.X - _overlayDragStart.X,
            _overlayDragOffsetY + position.Y - _overlayDragStart.Y);
        e.Handled = true;
    }

    private void OnOverlayPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_overlayDragging)
        {
            return;
        }

        _overlayDragging = false;
        e.Pointer.Capture(null);
        AppSettingsStore.Save(_settings);
        e.Handled = true;
    }

    private void OnOverlayPointerWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _settings.OverlayScale = Math.Clamp(
                _settings.OverlayScale + (e.Delta.Y * 0.05),
                AppSettings.MinOverlayScale,
                AppSettings.MaxOverlayScale);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _settings.OverlayOpacity = Math.Clamp(
                _settings.OverlayOpacity + (e.Delta.Y * 0.05),
                AppSettings.MinOverlayOpacity,
                AppSettings.MaxOverlayOpacity);
        }
        else
        {
            return;
        }

        ApplyOverlaySettings();
        AppSettingsStore.Save(_settings);
        e.Handled = true;
    }

    private void SetOverlayOffset(double x, double y)
    {
        double maxX = Math.Max(
            -8,
            VideoSurfaceHost.Bounds.Width - OverlayPanel.Bounds.Width - 8);
        double maxY = Math.Max(
            -8,
            VideoSurfaceHost.Bounds.Height - OverlayPanel.Bounds.Height - 8);
        _settings.OverlayOffsetX = Math.Clamp(x, -8, maxX);
        _settings.OverlayOffsetY = Math.Clamp(y, -8, maxY);
        OverlayPanel.Margin = new Thickness(
            8 + _settings.OverlayOffsetX,
            8 + _settings.OverlayOffsetY,
            0,
            0);
    }

    private string FormatAudioMeter(float level)
    {
        // Decay the displayed peak so the bar follows the music instead of flickering
        // with the buffer boundaries.
        _meterPeak = Math.Max(level, _meterPeak * 0.85f);
        var filled = Math.Clamp((int)MathF.Round(_meterPeak * 10f), 0, 10);
        return $"{new string('█', filled)}{new string('░', 10 - filled)} {_meterPeak:F2}";
    }

    private void SetRendererLabel(string label)
    {
        _rendererLabel = label;
        UpdateRendererText();
    }

    private void UpdateRendererText()
    {
        if (_rendererLabel.Length == 0)
        {
            return;
        }

        var filter = _settings.CreateEffectiveForGame(_gameId).ResolveFilter(_gameId);
        var filterText = _cpuVideo switch
        {
            null => FormatVideoFilter(filter),
            VulkanOffscreenRenderer => $"{FormatVideoFilter(filter)} (GPU)",
            _ => filter switch
            {
                VideoFilter.Accurate or VideoFilter.Nearest => "Nearest (CPU)",
                VideoFilter.Bicubic => "Bicubic (CPU)",
                VideoFilter.Crt => "CRT (CPU)",
                VideoFilter.ArcadeCrt => "Arcade CRT (CPU)",
                VideoFilter.Mmpx => "MMPX (CPU)",
                _ => "Bilinear (CPU)",
            },
        };
        RendererText.Text = $"{_rendererLabel} · {filterText}";
    }

    private static string FormatVideoFilter(VideoFilter filter)
    {
        return filter switch
        {
            VideoFilter.Accurate => "Accurate",
            VideoFilter.Nearest => "Nearest",
            VideoFilter.SharpBilinear => "SharpBilinear",
            VideoFilter.Bicubic => "Bicubic",
            VideoFilter.Crt => "CRT",
            VideoFilter.ArcadeCrt => "Arcade CRT",
            VideoFilter.Xbr => "xBR",
            VideoFilter.Hqx => "HQx 2x",
            VideoFilter.Hqx3x => "HQx 3x",
            VideoFilter.Hqx4x => "HQx 4x",
            VideoFilter.Mmpx => "MMPX",
            VideoFilter.Fsr => "FSR 1.0",
            _ => filter.ToString(),
        };
    }

    private void OnOpenGlReady(object? sender, OpenGlReadyEventArgs e)
    {
        StopOpenGlRecoveryWatchdog();
        if (_rendererKind != VideoRendererKind.OpenGl || _vulkanPresenter || _direct3DPresenter || _openGlDisabled)
        {
            return;
        }

        var capabilities = e.Capabilities;
        StopCpuFallback();
        SetRendererLabel($"{capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion}");
        StatusText.Text =
            $"{capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion} renderer ready.";
        _logger.ForCategory(LogCategory.Video).Information(
            "OpenGL renderer ready: {Name} {Major}.{Minor} ({Api}), max texture {MaxTextureSize}.",
            capabilities.Name,
            capabilities.MajorVersion,
            capabilities.MinorVersion,
            capabilities.Api,
            capabilities.MaxTextureSize);
    }

    private void OnVulkanStarted(object? sender, EventArgs e)
    {
        if (_rendererKind != VideoRendererKind.Vulkan || !_vulkanPresenter)
        {
            return;
        }

        _logger.ForCategory(LogCategory.Video).Information(
            "Vulkan renderer ready: {Device}.",
            VulkanVideo.DeviceName);
        if (!_running)
        {
            StatusText.Text = "Vulkan renderer ready.";
        }
    }

    private void OnVulkanFailed(object? sender, VulkanFailedEventArgs e)
    {
        if (_rendererKind != VideoRendererKind.Vulkan || !_vulkanPresenter)
        {
            return;
        }

        var exception = e.Exception;
        _vulkanPresenter = false;
        VulkanVideo.Stop();
        VulkanVideo.IsVisible = false;
        if (OperatingSystem.IsMacOS())
        {
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The native Metal surface failed; falling back to the MoltenVK offscreen presenter.");
            StartCpuFallback(exception, allowGpuPresenters: true, allowNativeVulkan: false);
            return;
        }

        _logger.ForCategory(LogCategory.Video).Information(
            exception,
            "Vulkan surface failed; switching to OpenGL.");
        _rendererKind = VideoRendererKind.OpenGl;
        _openGlDisabled = false;
        Video.IsVisible = true;
        ReattachOpenGlSurface();
        SetRendererLabel("OpenGL");
        StatusText.Text = $"Vulkan unavailable ({exception.Message}); using OpenGL.";
    }

    private void OnDirect3DStarted(object? sender, EventArgs e)
    {
        if (_rendererKind != VideoRendererKind.Direct3D11 || !_direct3DPresenter)
        {
            return;
        }

        _logger.ForCategory(LogCategory.Video).Information(
            "Direct3D 11 renderer ready: {Device}.",
            Direct3DVideo.DeviceName);
        if (!_running)
        {
            StatusText.Text = "Direct3D 11 renderer ready.";
        }
    }

    private void OnDirect3DFailed(object? sender, Direct3D11FailedEventArgs e)
    {
        if (_rendererKind != VideoRendererKind.Direct3D11 || !_direct3DPresenter)
        {
            return;
        }

        var exception = e.Exception;
        // OpenGL is the fallback presenter, so this is a handled condition rather than
        // a defect report. The log still records the driver/shader error.
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
            exception,
            "Direct3D 11 surface failed; trying the OpenGL presenter.");
        _direct3DPresenter = false;
        Direct3DVideo.Stop();
        Direct3DVideo.IsVisible = false;

        // OpenGL remains the default and the first fallback. If it also fails,
        // OnOpenGlFailed switches to the CPU presenter.
        _rendererKind = VideoRendererKind.OpenGl;
        _openGlDisabled = false;
        Video.IsVisible = true;
        ReattachOpenGlSurface();
        SetRendererLabel("OpenGL");
        StatusText.Text = $"Direct3D 11 unavailable ({exception.Message}); trying OpenGL.";
    }

    /// <summary>
    /// Stops using Avalonia's OpenGL surface after the compositor reports that it cannot
    /// allocate the control's framebuffer, and falls back to the CPU presenter.
    /// </summary>
    /// <param name="exception">Compositor failure to report.</param>
    internal void DisableOpenGlPresenter(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        StopOpenGlRecoveryWatchdog();
        if (Video.Parent is Panel parent)
        {
            // Removing the control tears down its GL context and stops the compositor
            // from retrying the framebuffer allocation that keeps failing. Detaching is
            // also what makes this safe to call when the control was only hidden (for
            // example after the software or Vulkan renderer was selected).
            parent.Children.Remove(Video);
            if (_rendererKind == VideoRendererKind.OpenGl)
            {
                // The fallback is handled, so it must not create a bug report on every
                // affected driver; the log still records the driver error.
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    exception,
                    "The OpenGL surface could not allocate a framebuffer; switching to the CPU presenter.");
            }
        }

        _openGlDisabled = true;
        Video.IsVisible = false;
        if (_rendererKind == VideoRendererKind.OpenGl)
        {
            StartCpuFallback(exception);
        }
    }

    /// <summary>
    /// Handles a transient OpenGL context loss. Avalonia recreates the context for the
    /// next render pass, so the presenter is kept attached and a short watchdog checks
    /// that the renderer really comes back before falling back to the CPU presenter.
    /// </summary>
    /// <param name="sender">Video surface that lost its context.</param>
    /// <param name="e">Event arguments.</param>
    private void OnOpenGlLost(object? sender, EventArgs e)
    {
        if (_rendererKind != VideoRendererKind.OpenGl
            || _vulkanPresenter
            || _direct3DPresenter
            || _openGlDisabled
            || _shuttingDown)
        {
            return;
        }

        // A context loss is an expected driver/compositor event (display mode change,
        // driver reset, remote session, hybrid-GPU switch) and Avalonia recovers from
        // it, so it must not create a bug report.
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Information(
            "The OpenGL context was lost; waiting for the compositor to recreate it.");
        SetRendererLabel("OpenGL");
        StatusText.Text = "OpenGL context lost; recreating the renderer...";
        StartOpenGlRecoveryWatchdog();
    }

    private void StartOpenGlRecoveryWatchdog()
    {
        StopOpenGlRecoveryWatchdog();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            StopOpenGlRecoveryWatchdog();
            if (_shuttingDown || Video.IsOpenGlAvailable)
            {
                return;
            }

            var exception = new InvalidOperationException("The OpenGL context was not recreated by the compositor.");
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The OpenGL context was not recreated; falling back to the CPU presenter.");
            StartCpuFallback(exception);
        };
        _openGlRecoveryTimer = timer;
        timer.Start();
    }

    private void StopOpenGlRecoveryWatchdog()
    {
        _openGlRecoveryTimer?.Stop();
        _openGlRecoveryTimer = null;
    }

    private void OnOpenGlFailed(object? sender, OpenGlFailedEventArgs e)
    {
        StopOpenGlRecoveryWatchdog();
        if (_rendererKind != VideoRendererKind.OpenGl || _openGlDisabled)
        {
            return;
        }

        var exception = e.Exception;

        // The CPU presenter keeps emulation running, so this is a handled fallback,
        // not a bug. The log still records the driver error for diagnostics, but an
        // affected machine must not file a report on every launch.
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
            exception,
            "OpenGL unavailable; falling back to the CPU presenter.");
        StartCpuFallback(exception);
    }

    private VideoRendererKind ResolveRendererKind()
    {
        VideoRendererKind kind = Program.RequestedGlBackend switch
        {
            GlBackend.Vulkan => VideoRendererKind.Vulkan,
            GlBackend.Direct3D11 => OperatingSystem.IsWindows()
                ? VideoRendererKind.Direct3D11
                : VideoRendererKind.OpenGl,
            GlBackend.Software => VideoRendererKind.Software,
            GlBackend.Wgl or GlBackend.Angle => VideoRendererKind.OpenGl,
            _ => _settings.CreateEffectiveForGame(_gameId).Renderer,
        };
        return NormalizeRendererKind(kind);
    }

    /// <summary>
    /// Maps renderer kinds that cannot present on the current platform.
    /// </summary>
    /// <remarks>
    /// Avalonia's macOS backend has no OpenGL control, so macOS uses the native Metal
    /// surface (MoltenVK) through the same Vulkan video control Windows and Linux use.
    /// </remarks>
    private static VideoRendererKind NormalizeRendererKind(VideoRendererKind kind)
    {
        VideoRendererKind normalized = NormalizeRendererKind(kind, OperatingSystem.IsMacOS());
        if (normalized != kind)
        {
            Serilog.Log.Information(
                "macOS has no Avalonia OpenGL presenter; using the native Vulkan/MoltenVK surface.");
        }

        return normalized;
    }

    /// <summary>Returns whether a key event is the Alt+Enter fullscreen toggle.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Active key modifiers.</param>
    /// <returns><see langword="true"/> for Alt+Enter.</returns>
    internal static bool IsFullscreenShortcut(Key key, KeyModifiers modifiers)
    {
        return key == Key.Enter && modifiers.HasFlag(KeyModifiers.Alt);
    }

    /// <summary>
    /// Returns whether VRR should present each emulated field directly instead of
    /// re-presenting the latest frame from the compositor.
    /// </summary>
    /// <param name="vrr">Whether adaptive-sync presentation is requested.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    /// <returns><see langword="true"/> when source-paced VRR presentation is active.</returns>
    internal static bool UsesSourcePacedVrr(bool vrr, bool cpuFallback)
    {
        return vrr && !cpuFallback;
    }

    /// <summary>
    /// Returns whether presentation should follow the compositor animation-frame loop.
    /// </summary>
    /// <param name="rate">Configured display refresh rate; zero means match the compositor.</param>
    /// <param name="vrr">Whether adaptive-sync presentation is requested.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    /// <returns><see langword="true"/> when the compositor loop should be started.</returns>
    internal static bool UsesCompositorDisplayLoop(int rate, bool vrr, bool cpuFallback)
    {
        return !cpuFallback && !vrr && rate == 0;
    }

    /// <summary>Applies platform renderer constraints for a known operating system.</summary>
    /// <param name="kind">Requested renderer.</param>
    /// <param name="isMacOs">Whether the host is macOS.</param>
    /// <returns>The renderer to use.</returns>
    internal static VideoRendererKind NormalizeRendererKind(VideoRendererKind kind, bool isMacOs)
    {
        if (!isMacOs)
        {
            return kind;
        }

        return kind switch
        {
            VideoRendererKind.OpenGl => VideoRendererKind.Vulkan,
            VideoRendererKind.Direct3D11 => VideoRendererKind.Vulkan,
            _ => kind,
        };
    }

    private void ApplyRendererSelection()
    {
        var previousRenderer = _rendererKind;
        _rendererKind = ResolveRendererKind();
        RendererSettings presentationSettings = _settings.ToRendererSettings(_gameId);
        Video.Settings = presentationSettings;
        Direct3DVideo.Settings = presentationSettings;
        VulkanVideo.Settings = presentationSettings;
        if (_cpuVideo is not null)
        {
            _cpuVideo.Settings = presentationSettings;
        }

        if (_rendererKind == VideoRendererKind.OpenGl)
        {
            var hadCpuPresenter = _cpuVideo is not null || _vulkanPresenter || _direct3DPresenter;
            if (hadCpuPresenter)
            {
                StopCpuFallback();
            }

            _openGlDisabled = false;
            _vulkanPresenter = false;
            _direct3DPresenter = false;
            VulkanVideo.IsVisible = false;
            Direct3DVideo.IsVisible = false;
            Video.IsVisible = true;
            if (previousRenderer != VideoRendererKind.OpenGl || hadCpuPresenter)
            {
                ReattachOpenGlSurface();
            }

            SetRendererLabel("OpenGL");
            StatusText.Text = "OpenGL renderer enabled.";
            _logger.ForCategory(LogCategory.Video).Information("OpenGL renderer enabled by settings.");
            return;
        }

        _openGlDisabled = true;
        Video.IsVisible = false;
        VulkanVideo.IsVisible = false;
        Direct3DVideo.IsVisible = false;
        if (_cpuVideo is not null || _vulkanPresenter || _direct3DPresenter)
        {
            StopCpuFallback(showVideo: false);
        }

        StartCpuFallback(new NotSupportedException(
            _rendererKind == VideoRendererKind.Vulkan
                ? "Vulkan renderer selected in settings."
                : _rendererKind == VideoRendererKind.Direct3D11
                    ? "Direct3D 11 renderer selected in settings."
                    : "Software renderer selected in settings."));
    }

    private void ReattachOpenGlSurface()
    {
        // OpenGlControlBase only creates its context when it is attached to the visual
        // tree. Reattach it when returning from the software/Vulkan presenter so a
        // previously hidden or failed surface is initialized again. A surface detached
        // by DisableOpenGlPresenter has no Parent, so reinsert into the known host grid.
        if (Video.Parent is Panel parent)
        {
            parent.Children.Remove(Video);
        }

        if (!VideoSurfaceHost.Children.Contains(Video))
        {
            VideoSurfaceHost.Children.Insert(0, Video);
        }

        _logger.ForCategory(LogCategory.Video).Information("OpenGL surface reattached.");
    }

    /// <summary>
    /// Creates the macOS fallback GPU presenter. The native Metal surface is preferred;
    /// when it cannot start, MoltenVK still renders offscreen and the shell copies the
    /// readback into the bitmap presenter.
    /// </summary>
    private ICpuFrameRenderer CreateMacVulkanPresenter(RendererSettings settings, int width, int height)
    {
        VulkanOffscreenRenderer? vulkan = null;
        try
        {
            vulkan = new VulkanOffscreenRenderer
            {
                CaptureToFrame = true,
                Settings = settings,
            };
            vulkan.Initialize(width, height);
            return vulkan;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            vulkan?.Dispose();
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The Vulkan/MoltenVK presenter is unavailable; using the CPU presenter.");
            return new CpuVideoRenderer { Settings = settings };
        }
    }

    private void StartCpuFallback(
        Exception exception,
        bool allowGpuPresenters = true,
        bool allowNativeVulkan = true)
    {
        StopOpenGlRecoveryWatchdog();
        if (_cpuVideo is not null || _vulkanPresenter || _direct3DPresenter || _shuttingDown)
        {
            return;
        }

        var sourceWidth = _machine?.Frame.SourceWidth > 0
            ? _machine.Frame.SourceWidth
            : EmulatorConstants.VideoWidth;
        var sourceHeight = _machine?.Frame.SourceHeight > 0
            ? _machine.Frame.SourceHeight
            : EmulatorConstants.VideoHeight;
        var (width, height) = ResolveOutputSize(sourceWidth, sourceHeight);
        RendererSettings rendererSettings = _settings.ToRendererSettings(_gameId);

        if (allowGpuPresenters && _rendererKind == VideoRendererKind.Direct3D11)
        {
            try
            {
                Direct3DVideo.Settings = rendererSettings;
                if (!Direct3DVideo.Start())
                {
                    throw new InvalidOperationException("The embedded Direct3D 11 surface is unavailable.");
                }

                _direct3DPresenter = true;
                _vulkanPresenter = false;
                _cpuVideo = null;
                _cpuBitmap = null;
                _cpuPixels = null;
                CpuVideo.IsVisible = false;
                Video.IsVisible = false;
                VulkanVideo.IsVisible = false;
                Direct3DVideo.IsVisible = true;
                Direct3DVideo.SetPresentationVisible(EmulationView.IsVisible);
                SetRendererLabel("Direct3D 11");
                StatusText.Text = "Direct3D 11 renderer active.";
                if (Direct3DVideo.DeviceName is { } deviceName)
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Direct3D 11 renderer ready: {Device}.",
                        deviceName);
                }
                else
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Direct3D surface initializing; waiting for the control to attach.");
                }

                return;
            }
            catch (Exception direct3DException) when (direct3DException is not OutOfMemoryException)
            {
                Direct3DVideo.Stop();
                Direct3DVideo.IsVisible = false;
                // OpenGL is the fallback presenter, so this is a handled condition rather
                // than a defect report. The log still records the driver/shader error.
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    direct3DException,
                    "Direct3D 11 is unavailable; trying OpenGL.");
                _rendererKind = VideoRendererKind.OpenGl;
                _openGlDisabled = false;
                Video.IsVisible = true;
                ReattachOpenGlSurface();
                SetRendererLabel("OpenGL");
                StatusText.Text = $"Direct3D 11 unavailable ({direct3DException.Message}); trying OpenGL.";
                return;
            }
        }

        if (allowGpuPresenters
            && _rendererKind == VideoRendererKind.Vulkan
            && (allowNativeVulkan || !OperatingSystem.IsMacOS()))
        {
            try
            {
                VulkanVideo.Settings = rendererSettings;
                if (!VulkanVideo.Start())
                {
                    throw new InvalidOperationException("The embedded Vulkan surface is unavailable.");
                }

                _vulkanPresenter = true;
                _direct3DPresenter = false;
                _cpuVideo = null;
                _cpuBitmap = null;
                _cpuPixels = null;
                CpuVideo.IsVisible = false;
                Video.IsVisible = false;
                VulkanVideo.IsVisible = true;
                Direct3DVideo.IsVisible = false;
                VulkanVideo.SetPresentationVisible(EmulationView.IsVisible);
                SetRendererLabel("Vulkan");
                StatusText.Text = "Vulkan renderer active.";
                if (VulkanVideo.DeviceName is { } deviceName)
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Vulkan renderer ready: {Device}.",
                        deviceName);
                }
                else
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Vulkan surface initializing; waiting for the control to attach.");
                }

                return;
            }
            catch (Exception vulkanException) when (vulkanException is not OutOfMemoryException)
            {
                VulkanVideo.Stop();
                VulkanVideo.IsVisible = false;
                if (OperatingSystem.IsMacOS())
                {
                    // macOS has no Avalonia OpenGL presenter; keep MoltenVK, but fall
                    // back to its offscreen readback presenter instead of the CPU path.
                    _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                        vulkanException,
                        "The native Metal surface is unavailable; using the MoltenVK offscreen presenter.");
                    StartCpuFallback(vulkanException, allowGpuPresenters, allowNativeVulkan: false);
                    return;
                }

                _logger.ForCategory(LogCategory.Video).Information(
                    vulkanException,
                    "Vulkan is unavailable; switching to OpenGL.");
                _rendererKind = VideoRendererKind.OpenGl;
                _openGlDisabled = false;
                Video.IsVisible = true;
                ReattachOpenGlSurface();
                SetRendererLabel("OpenGL");
                StatusText.Text = $"Vulkan unavailable ({vulkanException.Message}); trying OpenGL.";
                return;
            }
        }

        ICpuFrameRenderer renderer;
        if (allowGpuPresenters
            && OperatingSystem.IsMacOS()
            && _rendererKind == VideoRendererKind.Vulkan)
        {
            renderer = CreateMacVulkanPresenter(rendererSettings, width, height);
        }
        else
        {
            renderer = new CpuVideoRenderer { Settings = rendererSettings };
        }

        renderer.Initialize(width, height);
        _cpuVideo = renderer;
        var vulkanOffscreen = renderer is VulkanOffscreenRenderer;
        _cpuPixels = new byte[width * height * 4];
        _cpuBitmap = CreateBitmap(width, height);
        CpuVideo.Source = _cpuBitmap;
        CpuVideo.IsVisible = true;
        Video.IsVisible = false;
        VulkanVideo.IsVisible = false;
        Direct3DVideo.IsVisible = false;
        _cpuTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _cpuTimer.Tick += (_, _) => RenderCpuFrame();
        _cpuTimer.Start();
        ApplyDisplayRefreshRate();
        if (vulkanOffscreen)
        {
            _logger.ForCategory(LogCategory.Video).Information(
                "Vulkan presenter active through MoltenVK ({Renderer}).",
                renderer.Capabilities.Name);
        }
        else
        {
            _logger.ForCategory(LogCategory.Video).Information(
                "CPU presenter active ({Reason}).",
                _rendererKind == VideoRendererKind.Software
                    ? "software renderer selected"
                    : exception.Message);
        }

        var softwareSelected = _rendererKind == VideoRendererKind.Software;
        var vulkanSelected = _rendererKind == VideoRendererKind.Vulkan;
        var direct3DSelected = _rendererKind == VideoRendererKind.Direct3D11;
        SetRendererLabel(
            vulkanOffscreen
                ? "Vulkan (Metal)"
                : softwareSelected
                    ? "Software (CPU)"
                    : "CPU fallback");
        StatusText.Text = vulkanOffscreen
            ? "Vulkan renderer active through MoltenVK (Metal)."
            : softwareSelected
                ? "Software renderer active (CPU)."
                : direct3DSelected
                    ? $"Direct3D 11 unavailable ({exception.Message}); using the CPU renderer."
                    : vulkanSelected
                        ? $"Vulkan unavailable ({exception.Message}); using the CPU renderer."
                        : $"OpenGL unavailable ({exception.Message}); using the CPU renderer.";
    }

    private void StopCpuFallback(bool showVideo = true)
    {
        var hadPresenter = _cpuVideo is not null || _vulkanPresenter || _direct3DPresenter;
        _cpuTimer?.Stop();
        _cpuTimer = null;
        CpuVideo.IsVisible = false;
        VulkanVideo.SetPresentationVisible(false);
        VulkanVideo.IsVisible = false;
        VulkanVideo.Stop();
        Direct3DVideo.SetPresentationVisible(false);
        Direct3DVideo.IsVisible = false;
        Direct3DVideo.Stop();
        Video.IsVisible = showVideo;
        _cpuVideo?.Dispose();
        _cpuVideo = null;
        _vulkanPresenter = false;
        _direct3DPresenter = false;
        _cpuBitmap = null;
        _cpuPixels = null;
        if (hadPresenter && showVideo)
        {
            _logger.ForCategory(LogCategory.Video).Information("OpenGL presenter restored.");
            ApplyDisplayRefreshRate();
        }
    }

    private void RenderCpuFrame()
    {
        if (_cpuVideo is null || _cpuBitmap is null || _cpuPixels is null)
        {
            return;
        }

        var sourceWidth = _overscanFrame?.SourceWidth ?? _machine?.Frame.SourceWidth ?? 0;
        var sourceHeight = _overscanFrame?.SourceHeight ?? _machine?.Frame.SourceHeight ?? 0;
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            sourceWidth = EmulatorConstants.VideoWidth;
            sourceHeight = EmulatorConstants.VideoHeight;
        }

        var (width, height) = ResolveOutputSize(sourceWidth, sourceHeight);
        if (_cpuVideo.Frame.Width != width || _cpuVideo.Frame.Height != height)
        {
            _cpuVideo.Resize(width, height);
            _cpuPixels = new byte[width * height * 4];
            _cpuBitmap = CreateBitmap(width, height);
            CpuVideo.Source = _cpuBitmap;
        }

        Video.RenderSnapshot(_cpuVideo, width, height);
        var pixels = _cpuVideo.Frame.PixelSpan;
        if (pixels.Length != _cpuPixels.Length)
        {
            _cpuPixels = new byte[pixels.Length];
        }

        pixels.CopyTo(_cpuPixels);
        using (var locked = _cpuBitmap.Lock())
        {
            var rowBytes = width * 4;
            if (locked.RowBytes == rowBytes)
            {
                Marshal.Copy(_cpuPixels, 0, locked.Address, _cpuPixels.Length);
            }
            else
            {
                for (var y = 0; y < height; y++)
                {
                    Marshal.Copy(
                        _cpuPixels,
                        y * rowBytes,
                        IntPtr.Add(locked.Address, y * locked.RowBytes),
                        rowBytes);
                }
            }
        }

        RecordPresentedFrame();
    }

    private (int Width, int Height) ResolveOutputSize(int fallbackWidth, int fallbackHeight)
    {
        return OutputResolutionSizes.TryGetSize(
                _effectiveOutputResolution,
                out var width,
                out var height)
            ? (width, height)
            : (fallbackWidth, fallbackHeight);
    }

    private static WriteableBitmap CreateBitmap(int width, int height)
    {
        return new WriteableBitmap(
            new global::Avalonia.PixelSize(width, height),
            new Vector(96, 96),
            AvaloniaPixelFormat.Bgra8888,
            AlphaFormat.Premul);
    }

    private RewindOptions CreateRewindOptions()
    {
        try
        {
            return _settings.ToRewindOptions();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Invalid rewind settings; using the defaults.");
            return RewindOptions.Default;
        }
    }

    private void ApplyCheats()
    {
        if (_machine is not null && !IsRetroAchievementsHardcore)
        {
            _cheats?.Apply(_machine);
        }
    }

    private void ReloadCheats()
    {
        try
        {
            _cheatPath = CheatStore.ResolvePath(_settings.ResolveCheatsDirectory(), _gameId);
            CheatDocument document = CheatStore.Load(_cheatPath, _gameId);
            _cheats = CheatSet.FromDocument(document);
            CheatEntry? invalid = _cheats.Entries.FirstOrDefault(
                entry => entry.Enabled && entry.HasError);
            if (invalid is not null)
            {
                _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                    "Cheat {Name} in {Path} is invalid and will not run: {Error}",
                    invalid.Name,
                    _cheatPath,
                    invalid.Error);
            }

            _logger.ForCategory(LogCategory.Host).Information(
                "Loaded {Count} cheat(s) from {Path}.",
                _cheats.ActiveCount,
                _cheatPath);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            _cheats = new CheatSet();
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Cheat file {Path} could not be loaded.",
                _cheatPath);
        }
    }

    private void OnCheatsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowCheatsAsync, "showing cheats");
    }

    private async Task ShowCheatsAsync()
    {
        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Cheats are disabled in RetroAchievements hardcore mode.";
            ShowOsd("Cheats are disabled in RetroAchievements hardcore mode.", OsdSeverity.Warning);
            return;
        }

        if (_machine is null || _cheats is null)
        {
            StatusText.Text = "Open a BIOS and disc before editing cheats.";
            return;
        }

        ReloadCheats();
        var window = new CheatsWindow(
            _gameId,
            _gameName,
            _cheatPath,
            CheatDocument.FromSet(_gameId, _cheats),
            () =>
            {
                ReloadCheats();
                _runner?.ResetRewind();
            },
            SnapshotRam);
        await window.ShowDialog(this).ConfigureAwait(true);
        ReloadCheats();
        StatusText.Text = $"Cheats: {_cheats.ActiveCount} enabled ({_cheatPath}).";
    }

    private VideoRegion ResolveRegionForBios(
        string? path,
        string? gameId,
        AppSettings? effectiveSettings = null)
    {
        AppSettings settings = effectiveSettings ?? _settings;
        VideoRegion detected = settings.Region;
        if (settings.AutoRegion && !string.IsNullOrWhiteSpace(path))
        {
            try
            {
                BiosProfile profile = BiosLibrary.Describe(path);
                detected = profile.VideoStandard switch
                {
                    BiosVideoStandard.Pal => VideoRegion.Pal1,
                    BiosVideoStandard.Ntsc => VideoRegion.Ntsc,
                    _ => settings.Region,
                };
            }
            catch (Exception exception) when (exception is IOException
                or InvalidDataException
                or UnauthorizedAccessException
                or ArgumentException)
            {
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    exception,
                    "Could not classify BIOS {Path} for region selection.",
                    path);
            }
        }

        return settings.ResolveRegionForGame(gameId, detected);
    }

    private InputManager CreateInputManager()
    {
        // Turbo and macro pulses are computed from the machine frame, so every rebuilt
        // input manager shares the same provider and hardcore policy.
        return new InputManager(_inputProfile, _gamepad)
        {
            FrameProvider = () => _machine?.FramesExecuted ?? 0,
            AssistsDisabled = IsRetroAchievementsHardcore,
        };
    }

    private static bool MachineTuningMatches(
        FiveDoMachine machine,
        AppSettings effective,
        string? gameId)
    {
        EmulatorTuning desired = effective.CreateEmulatorTuning() with
        {
            FixMode = effective.ResolveFixMode(gameId),
        };
        EmulatorTuning current = machine.Tuning;
        return current.ArmClock == desired.ArmClock
            && current.Region == desired.Region
            && current.ArmTiming == desired.ArmTiming
            && current.ClioTimers == desired.ClioTimers
            && current.CelTiming == desired.CelTiming
            && current.CdromTiming == desired.CdromTiming
            && current.CdSpeed == desired.CdSpeed
            && current.MemoryConfiguration == desired.MemoryConfiguration
            && current.RandomSeed == desired.RandomSeed
            && current.CpuBackend == desired.CpuBackend
            && current.HighResolution == desired.HighResolution
            && current.TrueHighResolution == desired.TrueHighResolution
            && current.OperaDipir == desired.OperaDipir
            && current.OperaSoftReset == desired.OperaSoftReset
            && current.SwiHle == desired.SwiHle
            && machine.Compatibility.FixMode == desired.FixMode;
    }

    private FiveDoMachine CreateMachine(string? gameId = null)
    {
        if (_machine is null)
        {
            AppSettings effective = _settings.CreateEffectiveForGame(gameId);
            EnsureAudioInitialized(effective);
            EmulatorTuning tuning = effective.CreateEmulatorTuning() with
            {
                FixMode = effective.ResolveFixMode(gameId),
            };
            if (tuning.TrueHighResolution && !TrueHighResolutionCompatibility.IsValidated(gameId))
            {
                // The user explicitly opted into the experimental renderer; the notice
                // is expected for every unvalidated title and is not a bug report.
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    "True 2x CEL mode is experimental for this title; "
                    + "bitmap/SPORT content and framebuffer reads may render incorrectly.");
            }

            _machine = new FiveDoMachine(tuning)
            {
                PbusSource = _input,
                BeforeFrame = ApplyCheats,
                CdAudioVolume = effective.CdAudioVolume,
                CdAudioMuted = effective.CdAudioMuted,
                Deinterlace = effective.Deinterlace,
            };
            UpdateAudioSinkCore();
            if (effective.TryResolveOdeRoot(out string odeRoot))
            {
                _machine.Cdrom.OdeRoot = odeRoot;
                _logger.ForCategory(LogCategory.Storage).Information(
                    "ODE virtual disc root: {Root}.",
                    odeRoot);
            }
            else if (!string.IsNullOrWhiteSpace(effective.OdeRoot))
            {
                // The saved folder can disappear (removable media, a renamed library).
                // The next settings change or disc open retries the same path.
                _logger.ForCategory(LogCategory.Storage).WithoutBugReport().Warning(
                    "The configured ODE virtual disc root is not available: {Root}.",
                    effective.OdeRoot);
            }

            UpdateOdeMenu();
            _runner = new CoreRunner(
                _machine,
                frame => SubmitFrameToActiveRenderer(frame),
                status => Dispatcher.UIThread.Post(() => OnCoreStatus(status)),
                CreateRewindOptions())
            {
                FrameSkip = _settings.FrameSkip,
                InputPlayer = _settings.InputDisplayPlayer,
                RunAhead = effective.RunAheadFrames,
                FrameDelay = effective.FrameDelayFrames,
            };
            _runner.Faulted += (_, args) => Dispatcher.UIThread.Post(() =>
            {
                var exception = args.Exception;
                _running = false;
                StopGdbStub();
                _ipcFaulted = true;
                SetPlayState(running: false);
                StatusText.Text = $"Emulation error: {exception.Message}";
                _logger.ForCategory(LogCategory.Machine).Error(exception, "Emulation fault.");
                StopMp4Recording();
                StopGifRecording();
                StopAudioRecording();
                ShowLibraryView();
                ShowError("Emulation error", exception.Message);
            });
            _runner.GuestDiscEjected += (_, _) => Dispatcher.UIThread.Post(HandleGuestDiscEjection);
            _runner.OdeDiscLaunchRequested += (_, args) => Dispatcher.UIThread.Post(
                () => HandleOdeDiscLaunch(args.Path));
            _runner.FrameCompleted += OnFrameCompleted;

            _achievements?.Dispose();
            _achievements = CreateAchievementsService(new MachineAchievementMemory(_machine.Memory));
            _achievements.Notification += (_, args) =>
                Dispatcher.UIThread.Post(() => OnRetroAchievementsNotification(args.Notification));
            _achievements.StateChanged += (_, args) =>
                Dispatcher.UIThread.Post(() => OnRetroAchievementsStateChanged(args.State));
            _achievements.LoginCompleted += (_, _) =>
                Dispatcher.UIThread.Post(() => OnRetroAchievementsLogin());

            _logger.ForCategory(LogCategory.Host).Information(
                "Latency options: run-ahead {RunAhead} frame(s), frame delay {FrameDelay}, adaptive sync {Vrr}, audio sync {AudioSync} ms.",
                effective.RunAheadFrames,
                effective.FrameDelayFrames,
                effective.Vrr,
                effective.AudioSyncMilliseconds);
            _runAheadAutoDisabledShown = false;
            ReloadCheats();
        }

        return _machine;
    }

    private void ApplyLatencySettings(AppSettings effective)
    {
        if (_runner is null)
        {
            return;
        }

        int runAhead = effective.RunAheadFrames;
        if (runAhead > 0 && (_movieRecorder is not null || _moviePlaybackSource is not null))
        {
            runAhead = 0;
            ShowOsd("Run-ahead is disabled while a movie is recording or playing.", OsdSeverity.Warning);
        }
        else if (runAhead > 0 && _input.HasAssistBindings)
        {
            // Speculative frames restore the machine but not the host pulse/toggle/macro
            // state, so run-ahead would change which frame an assist fires on.
            runAhead = 0;
            ShowOsd(
                "Run-ahead is disabled while turbo or macros are configured.",
                OsdSeverity.Warning);
        }

        bool runAheadChanged = _runner.RunAhead != runAhead;
        _runner.RunAhead = runAhead;
        _runner.FrameDelay = effective.FrameDelayFrames;
        if (runAhead > 0)
        {
            if (runAheadChanged)
            {
                // Run-ahead cannot retain a stable input timeline for rewind.
                _runner.ResetRewind();
            }

            _runAheadAutoDisabledShown = false;
        }

        _logger.ForCategory(LogCategory.Host).Information(
            "Latency options updated: run-ahead {RunAhead}, frame delay {FrameDelay}, adaptive sync {Vrr}, audio sync {AudioSync} ms.",
            runAhead,
            effective.FrameDelayFrames,
            effective.Vrr,
            effective.AudioSyncMilliseconds);
    }

    private void ApplyFieldHandling(DeinterlaceMode mode)
    {
        if (_machine is null)
        {
            return;
        }

        if (_runner is null)
        {
            _machine.Deinterlace = mode;
            return;
        }

        // The mode setter discards the retained field, so run it on the core thread.
        _runner.Invoke(() => _machine.Deinterlace = mode);
    }

    private void SubmitFrameToActiveRenderer(VdlFrame frame)
    {
        VdlFrame presented = ApplyOverscan(frame);
        if (_waitingForFirstFrame
            && !_firstVisibleFrameSubmitted
            && HasVisibleContent(presented))
        {
            _firstVisibleFrameSubmitted = true;
            Serilog.Log.Debug("First visible frame submitted while loading.");
        }

        if (_direct3DPresenter)
        {
            Direct3DVideo.SubmitFrame(presented);
        }
        else if (_vulkanPresenter)
        {
            VulkanVideo.SubmitFrame(presented);
        }
        else
        {
            Video.SubmitFrame(presented);
        }
    }

    private VdlFrame ApplyOverscan(VdlFrame frame)
    {
        if (!_manualOverscanSet && _settings.AutoCrop)
        {
            _autoCrop.Consider(AutoCropDetector.Detect(frame), Environment.TickCount64);
        }

        if (!TryResolvePresentationCrop(
                frame,
                out var left,
                out var top,
                out var width,
                out var height))
        {
            // Drop the cached cropped frame so pointer mapping, CPU presentation,
            // and screenshot metadata fall back to the live source dimensions when
            // auto-crop stops cropping or a manual crop is cleared.
            _overscanFrame = null;
            return frame;
        }

        _overscanFrame ??= new VdlFrame();
        _overscanFrame.CopyCroppedFrom(frame, left, top, width, height);
        return _overscanFrame;
    }

    private bool TryResolvePresentationCrop(
        VdlFrame frame,
        out int left,
        out int top,
        out int width,
        out int height)
    {
        left = 0;
        top = 0;
        width = frame.SourceWidth;
        height = frame.SourceHeight;

        if (_manualOverscanSet)
        {
            // Overscan is stored in native pixels. High-resolution presentation doubles
            // both dimensions, so scale the manual crop to keep the same visible region.
            CropInsets manualCrop = ScaleManualOverscan(
                _manualOverscan,
                _machine?.Compatibility.HighResolution == true);
            if (manualCrop.IsEmpty || !manualCrop.Fits(width, height))
            {
                return false;
            }

            left = manualCrop.Left;
            top = manualCrop.Top;
            width -= manualCrop.Horizontal;
            height -= manualCrop.Vertical;
            return true;
        }

        if (!_settings.AutoCrop)
        {
            return false;
        }

        AutoCropInsets crop = _autoCrop.Current;
        if (crop.IsEmpty || !crop.Fits(width, height))
        {
            return false;
        }

        left = crop.Left;
        top = crop.Top;
        width -= crop.Horizontal;
        height -= crop.Vertical;
        return true;
    }

    private void RefreshOverscanSettings()
    {
        // A per-game profile (including an explicit zero crop) is the manual override;
        // without one, a curated per-game recommendation applies while AutoGameFixes is on.
        _manualOverscanSet = _settings.TryResolveManualCrop(_gameId, out _manualOverscan);
    }

    internal static CropInsets ScaleManualOverscan(CropInsets crop, bool highResolution)
    {
        return highResolution
            ? new CropInsets(crop.Left * 2, crop.Top * 2, crop.Right * 2, crop.Bottom * 2)
            : crop;
    }

    private void ApplyVideoPresentationSettings()
    {
        RefreshOverscanSettings();
        _autoCrop.Reset();
        int border = Math.Clamp(_settings.VideoBorderPixels, 0, 64);
        Color color;
        try
        {
            color = Color.Parse(_settings.ResolveVoidAreaColor());
        }
        catch (FormatException exception)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "The configured void-area color could not be parsed; using the default.");
            color = Color.Parse(AppSettings.DefaultVoidAreaColor);
        }

        IBrush brush = CreateVoidBrush(color, _settings.ResolveVoidAreaPattern());
        VideoFrameBorder.Padding = new Thickness(border);
        VideoFrameBorder.Background = brush;
        VideoHost.Background = brush;
    }

    internal static IBrush CreateVoidBrush(Color color, VoidPattern pattern)
    {
        if (pattern == VoidPattern.Solid)
        {
            return new SolidColorBrush(color);
        }

        Color accent = Color.FromArgb(
            color.A,
            (byte)Math.Min(255, color.R + 28),
            (byte)Math.Min(255, color.G + 28),
            (byte)Math.Min(255, color.B + 28));
        var tileSize = pattern == VoidPattern.FourDO ? 32 : 16;
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing
        {
            Brush = new SolidColorBrush(color),
            Geometry = new RectangleGeometry(new Rect(0, 0, tileSize, tileSize)),
        });

        switch (pattern)
        {
            case VoidPattern.Checker:
                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new SolidColorBrush(accent),
                    Geometry = new GeometryGroup
                    {
                        Children =
                        {
                            new RectangleGeometry(new Rect(0, 0, 8, 8)),
                            new RectangleGeometry(new Rect(8, 8, 8, 8)),
                        },
                    },
                });
                break;

            case VoidPattern.Grid:
                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new SolidColorBrush(accent),
                    Geometry = new GeometryGroup
                    {
                        Children =
                        {
                            new RectangleGeometry(new Rect(0, 0, 16, 1)),
                            new RectangleGeometry(new Rect(0, 0, 1, 16)),
                        },
                    },
                });
                break;

            case VoidPattern.Scanline:
                var lines = new GeometryGroup();
                for (var y = 0; y < 16; y += 4)
                {
                    lines.Children.Add(new RectangleGeometry(new Rect(0, y, 16, 1)));
                }

                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new SolidColorBrush(accent),
                    Geometry = lines,
                });
                break;

            case VoidPattern.FourDO:
                // 4DO's backdrop is a diagonal blue gradient; derive it from the void color
                // so a custom background still tints the pattern.
                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 0),
                            new GradientStop(Color.FromArgb(96, 0x3A, 0x6E, 0xA5), 0.55),
                            new GradientStop(Color.FromArgb(160, 0x1B, 0x3A, 0x5C), 1),
                        },
                    },
                    Geometry = new RectangleGeometry(new Rect(0, 0, 32, 32)),
                });
                break;

            case VoidPattern.Bumps:
                var bumps = new GeometryGroup();
                foreach (var (x, y) in new[] { (4, 4), (12, 4), (4, 12), (12, 12) })
                {
                    bumps.Children.Add(new EllipseGeometry(new Rect(x - 3, y - 3, 6, 6)));
                }

                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(90, 255, 255, 255), 0),
                            new GradientStop(Color.FromArgb(24, 255, 255, 255), 0.5),
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                        },
                    },
                    Geometry = bumps,
                });
                break;

            case VoidPattern.Metal:
                var streaks = new GeometryGroup();
                for (var y = 0; y < 16; y += 2)
                {
                    streaks.Children.Add(new RectangleGeometry(new Rect(0, y, 16, 1)));
                }

                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(70, 255, 255, 255), 0),
                            new GradientStop(Color.FromArgb(12, 255, 255, 255), 0.35),
                            new GradientStop(Color.FromArgb(40, 0, 0, 0), 0.7),
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                        },
                    },
                    Geometry = streaks,
                });
                break;
        }

        return new DrawingBrush
        {
            Drawing = drawing,
            TileMode = TileMode.Tile,
            DestinationRect = new RelativeRect(0, 0, tileSize, tileSize, RelativeUnit.Absolute),
            Stretch = Stretch.None,
        };
    }

    private void OnFramePresented(object? sender, FramePresentedEventArgs e)
    {
        RecordPresentedFrame();
    }

    private void RecordPresentedFrame()
    {
        if (_waitingForFirstFrame && _firstVisibleFrameSubmitted)
        {
            HideLoadingOverlay();
        }

        _displayPresents++;
        _presentCadence.Add(Stopwatch.GetTimestamp());
    }

    private static bool HasVisibleContent(VdlFrame frame)
    {
        int width = Math.Clamp(frame.SourceWidth, 0, VdlLine.MaxPixels);
        int height = Math.Clamp(frame.SourceHeight, 0, VdlFrame.MaxLines);
        for (var line = 0; line < height; line += 2)
        {
            VdlLine sourceLine = frame[line];
            Span<ushort> pixels = sourceLine.PixelBuffer;
            for (var x = 0; x < width; x += 2)
            {
                FrameAssembler.ExpandPixel(sourceLine, pixels[x], out byte red, out byte green, out byte blue);
                if (red > 0x08 || green > 0x08 || blue > 0x08)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Applies the configured presentation refresh rate.
    /// </summary>
    /// <remarks>
    /// The default 60 Hz leaves the render-on-demand path untouched. Higher rates
    /// re-present the latest mailbox frame on a timer so the swap chain runs at the
    /// requested rate even though the 3DO only produces 60 fields per second. Zero
    /// follows the compositor's animation frames instead of a fixed interval. VRR takes
    /// precedence over both: it presents each new emulated field and does not start a
    /// re-presentation loop.
    /// </remarks>
    private void ApplyDisplayRefreshRate()
    {
        StopDisplayRefresh();
        _frameInterpolationActive = false;

        AppSettings effective = _settings.CreateEffectiveForGame(_gameId);
        int rate;
        try
        {
            rate = effective.ResolveDisplayRefreshRate();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "The configured display refresh rate is out of range; using the default.");
            rate = AppSettings.DefaultDisplayRefreshRate;
        }

        _vrrActive = UsesSourcePacedVrr(effective.Vrr, _cpuTimer is not null);
        _configuredDisplayRefreshRate = rate;
        if (_cpuTimer is not null)
        {
            // The CPU fallback owns its render loop; retime it instead of stacking a
            // second timer on top. It stays at the 60 Hz cadence by default.
            _cpuTimer.Interval = rate > AppSettings.DefaultDisplayRefreshRate && !effective.Vrr
                ? TimeSpan.FromSeconds(1.0 / rate)
                : TimeSpan.FromMilliseconds(16);
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (!_running)
        {
            return;
        }

        if (effective.Vrr)
        {
            // The emulated field rate owns the cadence. Re-presenting the latest
            // frame from the compositor would keep a VRR display at its maximum
            // refresh instead of letting it follow the 3DO's ~59.94 Hz output.
            _logger.ForCategory(LogCategory.Video).Information(
                "Adaptive sync (VRR) presentation requested; swap interval is disabled and each new emulated field is presented without a compositor re-presentation loop.");
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (UsesCompositorDisplayLoop(rate, effective.Vrr, cpuFallback: _cpuTimer is not null))
        {
            _displayFrameLoop = true;
            int generation = ++_displayFrameGeneration;
            RequestDisplayFrame(generation);
            _logger.ForCategory(LogCategory.Video).Information(
                "Presentation refresh rate follows the compositor.");
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (rate <= AppSettings.DefaultDisplayRefreshRate)
        {
            SetFrameInterpolationState(effective, rate);
            return;
        }

        _displayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / rate) };
        _displayTimer.Tick += (_, _) => PresentLatestFrame();
        _displayTimer.Start();
        _logger.ForCategory(LogCategory.Video).Information(
            "Presentation refresh rate set to {Rate} Hz.",
            rate);
        SetFrameInterpolationState(effective, rate);
    }

    private void SetFrameInterpolationState(AppSettings effective, int rate)
    {
        var active = rate > AppSettings.DefaultDisplayRefreshRate
            && effective.ResolveFrameInterpolation();
        if (active != _frameInterpolationWasActive)
        {
            if (active)
            {
                _logger.ForCategory(LogCategory.Video).Information(
                    "Frame interpolation enabled: blending the last two completed frames at {Rate} Hz. Emulation, audio, and frame hashes stay at the native rate; the visible output lags the newest field by up to one field.",
                    rate);
            }
            else
            {
                _logger.ForCategory(LogCategory.Video).Information(
                    "Frame interpolation disabled; presenting the latest completed frame.");
            }

            _frameInterpolationWasActive = active;
        }
        else if (!active && effective.FrameInterpolation)
        {
            _logger.ForCategory(LogCategory.Video).Debug(
                "Frame interpolation was requested but needs a fixed display rate above 60 Hz and VRR off.");
        }

        _frameInterpolationActive = active;
    }

    private void RequestDisplayFrame(int generation)
    {
        if (!_displayFrameLoop || generation != _displayFrameGeneration)
        {
            return;
        }

        PresentLatestFrame();
        GetTopLevel(this)?.RequestAnimationFrame(_ => RequestDisplayFrame(generation));
    }

    private void PresentLatestFrame()
    {
        if (!_running)
        {
            return;
        }

        if (_direct3DPresenter)
        {
            Direct3DVideo.RequestRedraw();
        }
        else if (_vulkanPresenter)
        {
            VulkanVideo.RequestRedraw();
        }
        else if (Video.IsVisible)
        {
            Video.RequestRedraw();
        }
    }

    private void RequestActiveRendererRedraw()
    {
        if (_cpuVideo is not null)
        {
            RenderCpuFrame();
        }
        else if (_direct3DPresenter)
        {
            Direct3DVideo.RequestRedraw();
        }
        else if (_vulkanPresenter)
        {
            VulkanVideo.RequestRedraw();
        }
        else if (Video.IsVisible)
        {
            Video.RequestRedraw();
        }
    }

    private void StopDisplayRefresh()
    {
        _displayTimer?.Stop();
        _displayTimer = null;
        _displayFrameLoop = false;
        _displayFrameGeneration++;
    }

    private NvramStore CreateNvramStore(string? gameId)
    {
        return CreateNvramStore(_settings.CreateEffectiveForGame(gameId), gameId);
    }

    private NvramStore CreateNvramStore(AppSettings effective, string? gameId)
    {
        try
        {
            return effective.CreateNvramStore(gameId);
        }
        catch (ArgumentException exception)
        {
            // Per-game mode without a selected game: keep the shared image as the
            // placeholder until a disc supplies a game ID.
            _logger.ForCategory(LogCategory.Storage).Debug(
                exception,
                "Per-game NVRAM store requested without a game ID; using the shared image.");
            return new NvramStore(
                Path.Combine(effective.ResolveNvramDirectory(), NvramLayout.LegacyFileName));
        }
    }

    private void FlushNvram()
    {
        if (_machine is not null)
        {
            PersistNvram(_machine);
        }
    }

    private void PersistNvram(FiveDoMachine machine)
    {
        var buffer = new byte[EmulatorConstants.NvramSize];
        machine.CopyNvram(buffer);
        _nvramStore.MarkChanged(buffer);
        _nvramStore.Flush();
    }

    private void ReplaceNvramStore(string? gameId)
    {
        AppSettings effective = _settings.CreateEffectiveForGame(gameId);
        NvramStore previous = _nvramStore;
        _nvramStore = CreateNvramStore(effective, gameId);
        _nvramGameId = gameId ?? string.Empty;
        _nvramMode = effective.NvramStorageMode;
        _nvramVersion = effective.NvramVersion;
        _nvramDirectory = effective.NvramDirectory;
        previous.Dispose();
    }

    private void Shutdown()
    {
        if (_shuttingDown)
        {
            return;
        }

        _shuttingDown = true;
        StopGdbStub();
        _ipcServer?.Stop();
        _ipcServer = null;
        _displaySleep.Release();
        StopDisplayRefresh();
        StopOpenGlRecoveryWatchdog();
        _libraryScanCts?.Cancel();
        _playtime.Stop();
        StopInputRecording(save: true);
        _logTimer.Stop();
        _achievementUnlockTimer?.Stop();
        _achievementUnlockTimer = null;
        _gamepadHotkeyTimer?.Stop();
        _gamepadHotkeyTimer = null;
        _movieTimer?.Stop();
        _movieTimer = null;
        StopAudioRecording();
        StopGifRecording();
        StopMp4Recording();
        StopMovie(save: true);
        _coverCts?.Cancel();
        _coverCts?.Dispose();
        _coverCts = null;
        _coverService.Dispose();
        WriteAutoSave("exit");
        _netplay?.Session.RequestStop();
        _runner?.Dispose();
        _netplay?.Session.Dispose();
        _netplay = null;
        _netplayListener?.Dispose();
        _netplayListener = null;
        _runner = null;
        _achievements?.Dispose();
        _achievements = null;
        FlushNvram();
        AppSettingsStore.Save(_settings);
        if (_audio is not null)
        {
            _logger.ForCategory(LogCategory.Audio).Information(
                "OpenAL statistics: pushed {Pushed}, dropped {Dropped}, underruns {Underruns}, "
                + "buffered {Buffered} frames, queued {Queued} frames, OpenAL errors {Errors} ({LastError}), "
                + "tap {Tap} ({TapError}).",
                _audio.SamplesPushed,
                _audio.SamplesDropped,
                _audio.UnderrunBuffers,
                _audio.BufferedFrames,
                _audio.QueuedFrames,
                _audio.AlErrors,
                _audio.LastAlError ?? "none",
                _audio.TapEnabled ? _audio.TapPath : "off",
                _audio.TapError ?? "none");
        }

        _disc?.Dispose();
        _cpuTimer?.Stop();
        _cpuTimer = null;
        _cpuVideo?.Dispose();
        _cpuVideo = null;
        VulkanVideo.Dispose();
        Direct3DVideo.Dispose();
        // VideoSurface owns GL resources until Avalonia detaches it. Disposing it from
        // Closing runs before the GL context is current and crashes in Silk.NET.
        _nvramStore.Dispose();
        RetireAudioOutput(_audio);
        _audio = null;
        _gamepad?.Dispose();
        _libraryScanCts?.Dispose();
        _libraryScanCts = null;
        ClearLibraryItems();
        _macActivity?.Dispose();
        _macActivity = null;
        _logger.ForCategory(LogCategory.Host).Information("Desktop shell shut down.");
    }

    private void OnVideoPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_quickMenuOpen)
        {
            return;
        }

        UpdatePointerState(e.GetPosition(VideoSurfaceHost));
    }

    private void OnVideoPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_quickMenuOpen)
        {
            return;
        }

        // Clicking the game view restores keyboard focus after using the library or
        // another window, so hotkeys and pad bindings keep working alongside the mouse.
        FocusManager.Focus(this);
        PointerPointProperties properties = e.GetCurrentPoint(VideoSurfaceHost).Properties;
        _pointerLeftDown = properties.IsLeftButtonPressed;
        _pointerMiddleDown = properties.IsMiddleButtonPressed;
        _pointerRightDown = properties.IsRightButtonPressed;
        UpdatePointerState(e.GetPosition(VideoSurfaceHost));
        e.Handled = true;
    }

    private void OnVideoPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_quickMenuOpen)
        {
            return;
        }

        PointerPointProperties properties = e.GetCurrentPoint(VideoSurfaceHost).Properties;
        _pointerLeftDown = properties.IsLeftButtonPressed;
        _pointerMiddleDown = properties.IsMiddleButtonPressed;
        _pointerRightDown = properties.IsRightButtonPressed;
        UpdatePointerState(e.GetPosition(VideoSurfaceHost));
        e.Handled = true;
    }

    private void OnVideoPointerExited(object? sender, PointerEventArgs e)
    {
        _lastPointerPosition = null;
        _pointerLeftDown = false;
        _pointerMiddleDown = false;
        _pointerRightDown = false;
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

        int frameWidth = _overscanFrame?.SourceWidth
            ?? (_machine?.Frame.SourceWidth ?? EmulatorConstants.VideoWidth);
        int frameHeight = _overscanFrame?.SourceHeight
            ?? (_machine?.Frame.SourceHeight ?? EmulatorConstants.VideoHeight);
        if (frameWidth <= 0)
        {
            frameWidth = EmulatorConstants.VideoWidth;
        }

        if (frameHeight <= 0)
        {
            frameHeight = EmulatorConstants.VideoHeight;
        }

        RendererSettings rendererSettings = _settings.ToRendererSettings(_gameId);
        double pixelAspect = _overscanFrame?.PixelAspect ?? _machine?.Frame.PixelAspect ?? 1.0;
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
        if (_lastPointerPosition is { } last)
        {
            double scaleX = viewport.Width > 0 ? (double)frameWidth / viewport.Width : 1.0;
            double scaleY = viewport.Height > 0 ? (double)frameHeight / viewport.Height : 1.0;
            deltaX = (int)Math.Round((position.X - last.X) * scaleX * _settings.PointerScale);
            deltaY = (int)Math.Round((position.Y - last.Y) * scaleY * _settings.PointerScale);
        }

        _lastPointerPosition = position;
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
                            _pointerLeftDown,
                            _pointerMiddleDown,
                            _pointerRightDown,
                            false));
                    break;
                case InputDeviceType.Lightgun:
                    _input.Devices.SetLightgun(
                        port,
                        new LightgunState(
                            screenX,
                            screenY,
                            _pointerLeftDown,
                            _pointerRightDown,
                            _pointerMiddleDown,
                            OffScreen: false));
                    lightgunVisible = true;
                    break;
                case InputDeviceType.ArcadeLightgun:
                    _input.Devices.SetArcadeLightgun(
                        port,
                        new ArcadeLightgunState(
                            screenX,
                            screenY,
                            Trigger: _pointerLeftDown,
                            Service: false,
                            Coins: _pointerRightDown,
                            Start: _pointerMiddleDown,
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

        var keyName = KeyNames.Normalize(e.Key.ToString());
        HotkeyAction hotkey = HotkeyRouter.Resolve(_inputProfile, keyName);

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

        // Escape pauses on the first press and closes 5DO on the second. This runs
        // before the configurable Pause hotkey so Escape cannot resume the game.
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

        // Shift+F9 is a frame-by-frame rewind companion to F9 frame advance.
        if (e.Key == Key.F9 && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            RewindFrames(1);
            e.Handled = true;
            return;
        }

        if ((hotkey is HotkeyAction.Pause
                or HotkeyAction.ToggleFastForward
                or HotkeyAction.SlowMotion
                or HotkeyAction.ToggleGamegun)
            && !_heldToggleKeys.Add(e.Key))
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

        if (!_running)
        {
            // The core thread owns polling while a session is running. When paused or
            // stopped, the UI timer keeps the raw gamepad state and hotkey edges fresh.
            _gamepad.Poll();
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
        if (_machine is null || _quickMenuOpen || LibraryView.IsVisible)
        {
            return true;
        }

        Window? active = GetActiveDesktopWindow();
        return active is not null && !ReferenceEquals(active, this);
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
        DesktopGamepadAction action = _desktopGamepad.Update(
            _gamepad.GetRawState(0),
            Environment.TickCount64);
        if (action == DesktopGamepadAction.None)
        {
            return;
        }

        if (_quickMenuOpen && ReferenceEquals(active, this))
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
        Control target = GridLibraryList.IsVisible
            ? GridLibraryList
            : ListLibraryList.IsVisible
                ? ListLibraryList
                : CoverlessListLibraryList.IsVisible
                    ? CoverlessListLibraryList
                    : SearchBox;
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

        if (_running)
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

        if (_mp4Recorder is not null)
        {
            StopMp4Recording();
            ShowOsd("MP4 recording stopped for rewind.", OsdSeverity.Warning);
        }

        if (_runner.Rewind(frames))
        {
            _inputRecorder?.ResetTimeline(_machine.FramesExecuted);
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
        if (_fastForwardHeld)
        {
            return;
        }

        if (_runner is null)
        {
            StatusText.Text = "Open a 3DO BIOS before fast-forwarding.";
            return;
        }

        _fastForwardHeld = true;
        if (_mp4Recorder is not null)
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
        bool stretchedAudio = _audioTimeStretchEnabled
            && _audio is not null
            && _runner.SpeedMultiplier <= _audioTimeStretchMaxSpeed;
        ShowOsd(stretchedAudio
            ? $"Fast-forward {_runner.SpeedMultiplier}x · audio time-stretched"
            : $"Fast-forward {_runner.SpeedMultiplier}x · audio muted");
    }

    private void ToggleFastForward()
    {
        if (_fastForwardHeld)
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
        if (_running)
        {
            StatusText.Text = "Emulation running.";
            ShowOsd("Fast-forward off.");
        }
    }

    private void CancelFastForward()
    {
        _fastForwardHeld = false;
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
        _heldToggleKeys.Remove(e.Key);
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

        var keyName = KeyNames.Normalize(e.Key.ToString());
        HotkeyAction hotkey = HotkeyRouter.Resolve(_inputProfile, keyName);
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

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            Shutdown();
        }
        catch (Exception exception)
        {
            _logger.ForCategory(LogCategory.Host).Error(exception, "Desktop shell dispose failed.");
        }
        finally
        {
            GC.SuppressFinalize(this);
        }
    }
}
