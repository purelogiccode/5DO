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
using FiveDo.Frontend.Avalonia.Audio;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Frontend.Avalonia.Localization;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Host.Presentation;
using FiveDo.Host.Rewind;
using FiveDo.Host.Session;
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
    private readonly IAppLogger _logger;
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
    private readonly OsdOverlayPresenter _osdOverlay;
    private readonly Button[] _quickMenuButtons;
    private DispatcherTimer? _achievementUnlockTimer;
    private bool _quickMenuOpen;
    private bool _quickMenuResumeAfterClose;
    private bool _fastForwardHeld;
    private Point? _lastPointerPosition;
    private bool _pointerLeftDown;
    private bool _pointerMiddleDown;
    private bool _pointerRightDown;
    private readonly HashSet<Key> _heldToggleKeys = [];
    private readonly AudioOutputController _audioController;
    private GifRecorder? _gifRecorder;
    private FileStream? _gifStream;
    private string? _gifPath;
    private FrameSkipMode _gifPreviousFrameSkip;
    private Mp4Recorder? _mp4Recorder;
    private string? _mp4Path;
    private FrameSkipMode _mp4PreviousFrameSkip;
    private readonly PresentationController _presentation = new();
    private WavAudioSink? _audioRecorder;
    private string? _audioRecordingPath;
    private float _meterPeak;
    private FiveDoMachine? _machine;
    private CoreRunner? _runner;
    private volatile RetroAchievementsService? _achievements;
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
    private OutputResolution _effectiveOutputResolution;
    private readonly CpuFrameSurface _cpuSurface;
    private DispatcherTimer? _openGlRecoveryTimer;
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
    private readonly ViewerSnapshotBroker<MemoryViewerSnapshot> _memorySnapshots = new();
    private MemoryViewerWindow? _memoryViewerWindow;
    private readonly ViewerSnapshotBroker<HardwareInspectorSnapshot> _hardwareSnapshots = new();
    private HardwareInspectorWindow? _hardwareInspectorWindow;
    private bool _overlayDragging;
    private Point _overlayDragStart;
    private double _overlayDragOffsetX;
    private double _overlayDragOffsetY;
    private readonly FocusPausePolicy _focusPause = new();
    private readonly DisplaySleepPolicy _displaySleep;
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
        : this(null)
    {
    }

    /// <summary>
    /// Creates the main emulator window with an optional injected logger.
    /// </summary>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public MainWindow(IAppLogger? logger)
    {
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        _displaySleep = new DisplaySleepPolicy(DisplaySleepBackend.Create(_logger));
        // The locale must be selected before XAML is realized so the first loaded pass
        // sees the same catalog as every later dialog. --locale wins for this launch.
        _settings = AppSettingsStore.Load();
        _effectiveOutputResolution = _settings.OutputResolution;
        UiScaleManager.Initialize(_settings.UiScale);
        _logger.Information("Startup timing: settings loaded at {ElapsedMs} ms.", _startupClock.ElapsedMilliseconds);
        if (Program.LocaleOverride is null
            && !Localizer.TryUse(_settings.Language))
        {
            _ = Localizer.TryUse(Localizer.DefaultLocale);
        }

        ThemeManager.Apply(_settings.UiTheme);
        InitializeComponent();
        _cpuSurface = new CpuFrameSurface(
            CpuVideo,
            () => _presentation.CpuRenderer,
            () => _presentation.Frames.CurrentInfo,
            () => (_machine?.Frame.SourceWidth ?? 0, _machine?.Frame.SourceHeight ?? 0),
            ResolveOutputSize,
            (renderer, width, height) => Video.RenderSnapshot(renderer, width, height),
            RecordPresentedFrame);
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
        _logger.Information("Startup timing: XAML initialized at {ElapsedMs} ms.", _startupClock.ElapsedMilliseconds);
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
        _presentation.RendererKind = ResolveRendererKind();
        _logSink = AppLogging.InMemorySink ?? new InMemorySerilogSink(4000);
        _logger.ForCategory(LogCategory.Host).Information(
            "Desktop shell starting ({Version}).",
            FiveDoVersion.Version);

        _osdOverlay = new OsdOverlayPresenter(
            OsdList,
            () => _settings.OsdEnabled,
            TimeSpan.FromMilliseconds(Math.Clamp(
                _settings.OsdDurationMilliseconds,
                OsdOptions.MinDurationMilliseconds,
                OsdOptions.MaxDurationMilliseconds)));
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
        _gamepad = PlatformGamepadBackend.TryCreate(_inputProfile, _logger);
        _input = CreateInputManager();
        _settings.ApplyInputDevices(_input);
        _audioController = new AudioOutputController(
            _logger,
            _settings,
            action => Dispatcher.UIThread.Post(action),
            (text, severity) => ShowOsd(text, severity));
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
        if (_presentation.RendererKind != VideoRendererKind.OpenGl
            && (!Program.SmokeTest || Program.RequestedGlBackend != GlBackend.Auto))
        {
            // Software uses the CPU bitmap and Vulkan uses its native child surface.
            // Hide the OpenGL control so it never creates a WGL/ANGLE context.
            _presentation.OpenGlDisabled = true;
            Video.IsVisible = false;
            StartCpuFallback(new NotSupportedException(
                _presentation.RendererKind == VideoRendererKind.Vulkan
                    ? "Vulkan renderer selected."
                    : _presentation.RendererKind == VideoRendererKind.Direct3D11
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
                if (!SettingsPersistence.Save(_settings))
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
        _logger.Information("Startup timing: MainWindow constructor completed at {ElapsedMs} ms.", _startupClock.ElapsedMilliseconds);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        _logger.Information(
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
                    SettingsPersistence.Save(_settings);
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
            Program.Logger.Debug(exception, "BIOS discovery for the welcome guide failed.");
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
        _logger.Debug("Loading overlay shown.");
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
            _logger.Debug("Loading overlay hidden.");
        }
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
        if (_presentation.Direct3DPresenter)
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
        else if (_presentation.VulkanPresenter)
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
        else if (_presentation.RendererKind == VideoRendererKind.OpenGl && !_presentation.OpenGlDisabled && Video.Capabilities is null)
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
        RendererCapabilities? renderer = Video.Capabilities ?? _presentation.CpuRenderer?.Capabilities;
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
        SettingsPersistence.Save(_settings);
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
                    SettingsPersistence.Save(_settings);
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
                    SettingsPersistence.Save(_settings);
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

    private void ResetFrameInterpolation()
    {
        Video.ResetInterpolation();
        Direct3DVideo.ResetInterpolation();
        VulkanVideo.ResetInterpolation();
    }

    private NvramStore CreateNvramStore(string? gameId)
    {
        return CreateNvramStore(_settings.CreateEffectiveForGame(gameId), gameId);
    }

    private NvramStore CreateNvramStore(AppSettings effective, string? gameId)
    {
        try
        {
            return effective.CreateNvramStore(gameId, _logger);
        }
        catch (ArgumentException exception)
        {
            // Per-game mode without a selected game: keep the shared image as the
            // placeholder until a disc supplies a game ID.
            _logger.ForCategory(LogCategory.Storage).Debug(
                exception,
                "Per-game NVRAM store requested without a game ID; using the shared image.");
            return new NvramStore(
                Path.Combine(effective.ResolveNvramDirectory(), NvramLayout.LegacyFileName),
                logger: _logger);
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
        SettingsPersistence.Save(_settings);
        if (_audioController.Output is { } audioOutput)
        {
            _logger.ForCategory(LogCategory.Audio).Information(
                "OpenAL statistics: pushed {Pushed}, dropped {Dropped}, underruns {Underruns}, "
                + "buffered {Buffered} frames, queued {Queued} frames, OpenAL errors {Errors} ({LastError}), "
                + "tap {Tap} ({TapError}).",
                audioOutput.SamplesPushed,
                audioOutput.SamplesDropped,
                audioOutput.UnderrunBuffers,
                audioOutput.BufferedFrames,
                audioOutput.QueuedFrames,
                audioOutput.AlErrors,
                audioOutput.LastAlError ?? "none",
                audioOutput.TapEnabled ? audioOutput.TapPath : "off",
                audioOutput.TapError ?? "none");
        }

        _disc?.Dispose();
        _cpuSurface.Dispose();
        _presentation.CpuRenderer?.Dispose();
        _presentation.CpuRenderer = null;
        VulkanVideo.Dispose();
        Direct3DVideo.Dispose();
        // VideoSurface owns GL resources until Avalonia detaches it. Disposing it from
        // Closing runs before the GL context is current and crashes in Silk.NET.
        _nvramStore.Dispose();
        _audioController.Dispose();
        _gamepad?.Dispose();
        _libraryScanCts?.Dispose();
        _libraryScanCts = null;
        ClearLibraryItems();
        _macActivity?.Dispose();
        _macActivity = null;
        _logger.ForCategory(LogCategory.Host).Information("Desktop shell shut down.");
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
