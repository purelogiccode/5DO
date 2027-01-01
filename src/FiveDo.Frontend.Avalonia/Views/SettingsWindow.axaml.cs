using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Diagnostics.Statistics;
using FiveDo.Host;
using FiveDo.Host.Ipc;
using FiveDo.Host.Osd;
using FiveDo.Host.Rewind;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Platform;
using FiveDo.Storage;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Edits presentation, audio, emulation, and path settings. Changes are applied by the caller
/// only after the dialog returns <see langword="true"/>.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "Read by the Avalonia main window after the settings dialog closes.")]
public partial class SettingsWindow : Window
{
    private static readonly RendererOption[] _rendererOptions = CreateRendererOptions();

    private bool _coverBusy;
    private bool _coverCacheClearPending;
    private bool _clearRetroAchievementsToken;
    private bool _rotateIpcToken;

    /// <summary>Gets or sets a value indicating whether a cover action changed the active cover cache.</summary>
    internal bool CoversChanged { get; private set; }

    private static RendererOption[] CreateRendererOptions()
    {
        return OperatingSystem.IsWindows()
            ?
            [
                new(VideoRendererKind.OpenGl, "OpenGL (recommended)"),
                new(VideoRendererKind.Direct3D11, "DirectX 11 (Windows)"),
                new(VideoRendererKind.Vulkan, "Vulkan"),
                new(VideoRendererKind.Software, "Software (CPU)"),
            ]
            :
            [
                new(VideoRendererKind.OpenGl, "OpenGL (recommended)"),
                new(VideoRendererKind.Vulkan, "Vulkan"),
                new(VideoRendererKind.Software, "Software (CPU)"),
            ];
    }

    private static ThemeOption[] CreateThemeOptions()
    {
        return
        [
            new(UiTheme.Dark, Localizer.Translate("ui.theme_dark")),
            new(UiTheme.Light, Localizer.Translate("ui.theme_light")),
            new(UiTheme.HighContrast, Localizer.Translate("ui.theme_high_contrast")),
        ];
    }

    private static readonly UiScaleOption[] _uiScaleOptions =
    [
        new(AppSettings.MinUiScale),
        new(125),
        new(150),
        new(175),
        new(AppSettings.MaxUiScale),
    ];

    private static readonly LanguageOption[] _languageOptions = CreateLanguageOptions();

    private static LanguageOption[] CreateLanguageOptions()
    {
        var options = new List<LanguageOption>
        {
            new(Localizer.SystemLocale, $"System default ({Localizer.ResolveSystemLocale()})"),
        };
        foreach (LocalizationCatalog catalog in Localizer.Available)
        {
            options.Add(new LanguageOption(catalog.Locale, $"{catalog.DisplayName} ({catalog.Locale})"));
        }

        return [.. options];
    }

    private static readonly FrameSkipOption[] _frameSkipOptions =
    [
        new(FrameSkipMode.Auto, "Auto (recommended)"),
        new(FrameSkipMode.Off, "Off - present every frame"),
        new(FrameSkipMode.OneInTwo, "Skip 1 of 2 (30 fps)"),
        new(FrameSkipMode.OneInThree, "Skip 2 of 3 (20 fps)"),
        new(FrameSkipMode.OneInFour, "Skip 3 of 4 (15 fps)"),
        new(FrameSkipMode.OneInFive, "Skip 4 of 5 (12 fps)"),
    ];

    private static readonly DeinterlaceOption[] _deinterlaceOptions =
    [
        new(DeinterlaceMode.Auto, "Auto (detect 480i)"),
        new(DeinterlaceMode.Bob, "Bob - show each field"),
        new(DeinterlaceMode.Weave, "Weave - combine fields"),
        new(DeinterlaceMode.Blend, "Blend - average fields"),
    ];

    private static readonly DisplayRefreshRateOption[] _displayRefreshRateOptions =
    [
        new(AppSettings.MinDisplayRefreshRate, "30 Hz"),
        new(AppSettings.DefaultDisplayRefreshRate, "60 Hz (default)"),
        new(75, "75 Hz"),
        new(90, "90 Hz"),
        new(120, "120 Hz"),
        new(144, "144 Hz"),
        new(165, "165 Hz"),
        new(240, "240 Hz"),
        new(0, "Match display (unlimited)"),
    ];

    private static readonly RecordingBackendOption[] _recordingBackendOptions =
    [
        new(VideoRecordingBackend.Ffmpeg, "FFmpeg (CPU frames, universal)"),
        new(VideoRecordingBackend.Gpu, "GPU (Direct3D 11 + Media Foundation)"),
    ];

    private static readonly RecordingQualityOption[] _recordingQualityOptions =
    [
        new(VideoRecordingQuality.Low, "Low"),
        new(VideoRecordingQuality.Medium, "Medium"),
        new(VideoRecordingQuality.High, "High"),
    ];

    private static readonly RecordingCodecOption[] _recordingCodecOptions =
    [
        new(VideoRecordingCodec.Auto, "Auto (recommended)"),
        new(VideoRecordingCodec.LibX264, "libx264 (software H.264)"),
        new(VideoRecordingCodec.H264Nvenc, "NVIDIA NVENC (h264_nvenc)"),
        new(VideoRecordingCodec.H264Qsv, "Intel Quick Sync (h264_qsv)"),
        new(VideoRecordingCodec.H264Amf, "AMD AMF (h264_amf)"),
        new(VideoRecordingCodec.H264Videotoolbox, "Apple VideoToolbox (h264_videotoolbox)"),
        new(VideoRecordingCodec.Mpeg4, "MPEG-4 (compatibility fallback)"),
    ];

    private static readonly RecordingBitrateOption[] _recordingBitrateOptions =
    [
        new(0, "Automatic (quality preset)"),
        new(2000, "2 Mb/s"),
        new(4000, "4 Mb/s"),
        new(6000, "6 Mb/s"),
        new(8000, "8 Mb/s"),
        new(12000, "12 Mb/s"),
        new(16000, "16 Mb/s"),
        new(24000, "24 Mb/s"),
        new(32000, "32 Mb/s"),
        new(50000, "50 Mb/s"),
    ];

    private static readonly RecordingResolutionOption[] _recordingResolutionOptions =
    [
        new(VideoRecordingResolution.Native, "Native (emulated size)"),
        new(VideoRecordingResolution.Sd480, "640 x 480 (480p)"),
        new(VideoRecordingResolution.Hd720, "960 x 720 (720p)"),
        new(VideoRecordingResolution.Hd1080, "1440 x 1080 (1080p)"),
    ];

    private static readonly RecordingFrameRateOption[] _recordingFrameRateOptions =
    [
        new(0, "Source (emulated rate)"),
        new(60, "60 fps"),
        new(50, "50 fps"),
        new(30, "30 fps"),
        new(25, "25 fps"),
        new(20, "20 fps"),
        new(15, "15 fps"),
        new(10, "10 fps"),
    ];

    private static readonly RecordingFrameRateOption[] _gifFrameRateOptions =
    [
        new(50, "50 fps"),
        new(40, "40 fps"),
        new(30, "30 fps (default)"),
        new(25, "25 fps"),
        new(20, "20 fps"),
        new(15, "15 fps"),
        new(10, "10 fps"),
    ];

    private static readonly PointerPortOption[] _pointerPortOptions =
    [
        new(0, "All pointer devices"),
        new(1, "Port 1"),
        new(2, "Port 2"),
        new(3, "Port 3"),
        new(4, "Port 4"),
        new(5, "Port 5"),
        new(6, "Port 6"),
        new(7, "Port 7"),
        new(8, "Port 8"),
    ];

    private static readonly RegionOverrideOption[] _regionOverrideOptions =
    [
        new(null, "Automatic (follow BIOS)"),
        new(VideoRegion.Ntsc, "NTSC (320 x 240, 60 Hz)"),
        new(VideoRegion.Pal1, "PAL1 (320 x 288, 50 Hz)"),
        new(VideoRegion.Pal2, "PAL2 (384 x 288, 50 Hz)"),
    ];

    private static readonly RegionOption[] _regionOptions =
    [
        new(VideoRegion.Ntsc, "NTSC (320 x 240, 60 Hz)"),
        new(VideoRegion.Pal1, "PAL1 (320 x 288, 50 Hz)"),
        new(VideoRegion.Pal2, "PAL2 (384 x 288, 50 Hz)"),
    ];

    private static readonly ProfileOption[] _profileOptions =
    [
        new(EmulationProfile.Compatible, "Compatible (FreeDO timing, default)"),
        new(EmulationProfile.Accuracy, "Accuracy (ARM60 + Opera timing)"),
        new(EmulationProfile.Performance, "Performance (1.5x CPU)"),
        new(EmulationProfile.Custom, "Custom (keep current options)"),
    ];

    private static readonly ArmTimingOption[] _armTimingOptions =
    [
        new(ArmTimingMode.FreeDoCompatible, "FreeDO-compatible (N=4, default)"),
        new(ArmTimingMode.Arm60Datasheet, "ARM60 datasheet (N=2, accuracy)"),
    ];

    private static readonly ClioTimerOption[] _clioTimerOptions =
    [
        new(ClioTimerMode.FreeDoCompatible, "FreeDO-compatible (all timers, default)"),
        new(ClioTimerMode.OperaScheduler, "Opera per-slot scheduler (accuracy)"),
    ];

    private static readonly CelTimingOption[] _celTimingOptions =
    [
        new(CelTimingMode.FreeDoCompatible, "FreeDO-compatible (synchronous, default)"),
        new(CelTimingMode.OperaBusy, "Opera busy timing (accuracy)"),
    ];

    private static readonly CdromTimingOption[] _cdromTimingOptions =
    [
        new(CdromTimingMode.FreeDoCompatible, "FreeDO-compatible (immediate, default)"),
        new(CdromTimingMode.OperaCycleBased, "Opera cycle-based (2x, accuracy)"),
    ];

    private static readonly CdSpeedOption[] _cdSpeedOptions =
    [
        new(CdSpeed.Unbounded, "Unbounded (no host limit)"),
        new(CdSpeed.X1, "1x (~150 KB/s)"),
        new(CdSpeed.X2, "2x (~300 KB/s, stock)"),
        new(CdSpeed.X4, "4x (~600 KB/s)"),
        new(CdSpeed.X8, "8x (~1200 KB/s)"),
        new(CdSpeed.X16, "16x (~2400 KB/s)"),
        new(CdSpeed.X24, "24x (~3600 KB/s)"),
        new(CdSpeed.X32, "32x (~4800 KB/s)"),
    ];

    private static readonly MemoryOption[] _memoryOptions =
    [
        new(MemoryConfiguration.Dram2MbVram1Mb, "2 MB DRAM / 1 MB VRAM (stock, 21)"),
        new(MemoryConfiguration.Dram2MbVram2Mb, "2 MB DRAM / 2 MB VRAM (22)"),
        new(MemoryConfiguration.Dram4MbVram1Mb, "4 MB DRAM / 1 MB VRAM (41)"),
        new(MemoryConfiguration.Dram4MbVram2Mb, "4 MB DRAM / 2 MB VRAM (42)"),
        new(MemoryConfiguration.Dram8MbVram1Mb, "8 MB DRAM / 1 MB VRAM (81)"),
        new(MemoryConfiguration.Dram8MbVram2Mb, "8 MB DRAM / 2 MB VRAM (82)"),
        new(MemoryConfiguration.Dram14MbVram2Mb, "14 MB DRAM / 2 MB VRAM (E2)"),
        new(MemoryConfiguration.Dram15MbVram1Mb, "15 MB DRAM / 1 MB VRAM (F1)"),
    ];

    private static readonly ActiveDevicesOption[] _activeDeviceOptions =
    [
        new(null, "Automatic (configured ports)"),
        new(0, "0 (no devices)"),
        new(1, "1"),
        new(2, "2"),
        new(3, "3"),
        new(4, "4"),
        new(5, "5"),
        new(6, "6"),
        new(7, "7"),
        new(8, "8 (all ports)"),
    ];

    private static readonly InputDeviceOption[] _inputDeviceOptions =
    [
        new(InputDeviceType.Joypad, "Joypad"),
        new(InputDeviceType.Flightstick, "Flightstick"),
        new(InputDeviceType.Mouse, "Mouse"),
        new(InputDeviceType.Lightgun, "Lightgun"),
        new(InputDeviceType.ArcadeLightgun, "Arcade lightgun"),
        new(InputDeviceType.OrbatakTrackball, "Orbatak trackball"),
        new(InputDeviceType.None, "None"),
    ];

    private static readonly NvramStorageOption[] _nvramStorageOptions =
    [
        new(NvramStorageMode.Global, "Shared (one image, default)"),
        new(NvramStorageMode.PerGame, "Per game (isolated saves)"),
    ];

    private static readonly OsdPositionOption[] _osdPositionOptions =
    [
        new(OsdPosition.TopLeft, "Top left"),
        new(OsdPosition.TopCenter, "Top center"),
        new(OsdPosition.TopRight, "Top right (default)"),
        new(OsdPosition.BottomLeft, "Bottom left"),
        new(OsdPosition.BottomCenter, "Bottom center"),
        new(OsdPosition.BottomRight, "Bottom right"),
    ];

    private static readonly ScreenshotFormatOption[] _screenshotFormatOptions =
    [
        new(ScreenshotFormat.Png, "PNG (lossless)"),
        new(ScreenshotFormat.Jpeg, "JPEG (smaller)"),
        new(ScreenshotFormat.Webp, "WebP (smaller)"),
    ];

    private static readonly ResolutionOption[] _resolutionOptions =
    [
        new(OutputResolution.Window, "Match window"),
        new(OutputResolution.Native, "Native 320 x 240"),
        new(OutputResolution.Scale2X, "2x 640 x 480"),
        new(OutputResolution.Scale3X, "3x 960 x 720"),
        new(OutputResolution.Scale4X, "4x 1280 x 960"),
        new(OutputResolution.Hd720, "HD 1280 x 720"),
        new(OutputResolution.FullHd1080, "Full HD 1920 x 1080"),
        new(OutputResolution.Qhd1440, "QHD 2560 x 1440"),
        new(OutputResolution.Uhd2160, "4K UHD 3840 x 2160"),
    ];

    private static readonly AspectOption[] _aspectOptions =
    [
        new(AspectMode.Integer, "Integer"),
        new(AspectMode.FourThree, "4:3"),
        new(AspectMode.FiveFour, "5:4"),
        new(AspectMode.SixteenNine, "16:9"),
        new(AspectMode.SixteenTen, "16:10"),
        new(AspectMode.TwentyOneNine, "21:9"),
        new(AspectMode.Stretch, "Stretch"),
        new(AspectMode.Custom, "Custom"),
    ];

    private readonly IAppLogger _logger;
    private readonly string? _gameId;
    private readonly AppSettings _settings;
    private GameProfile? _gameProfile;
    private readonly List<string> _libraryFolders = [];
    private bool _initializing = true;
    private bool _syncingAudioSync;
    private bool _overlayPositionReset;

    /// <summary>Creates the dialog with the persisted settings.</summary>
    public SettingsWindow()
        : this(AppSettingsStore.Load(), null, null)
    {
    }

    /// <summary>Creates the dialog.</summary>
    /// <param name="settings">Current settings used to initialize the controls.</param>
    /// <param name="gameId">Current disc game ID, or <see langword="null"/>.</param>
    /// <param name="gameName">Current disc display name, or <see langword="null"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public SettingsWindow(AppSettings settings, string? gameId, string? gameName, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        InitializeComponent();
        _gameId = gameId;
        _settings = settings;
        _gameProfile = settings.GetGameProfile(gameId);
        PrivacyStatusText.Text = SecureTokenStore.Default.IsAvailable
            ? $"RetroAchievements token storage: {SecureTokenStore.Default.BackendName}."
            : "No secure token store is available; the token will not persist after this session.";
        _libraryFolders.AddRange(settings.LibraryFolders);

        LanguageCombo.ItemsSource = _languageOptions;
        LanguageCombo.SelectedItem = _languageOptions.FirstOrDefault(
                option => string.Equals(option.Code, settings.Language, StringComparison.OrdinalIgnoreCase))
            ?? _languageOptions[0];
        ThemeOption[] themeOptions = CreateThemeOptions();
        ThemeCombo.ItemsSource = themeOptions;
        ThemeCombo.SelectedItem = themeOptions.FirstOrDefault(option => option.Value == settings.UiTheme)
            ?? themeOptions[0];
        UiScaleCombo.ItemsSource = _uiScaleOptions;
        UiScaleCombo.SelectedItem = _uiScaleOptions.FirstOrDefault(
                option => option.Percent == Math.Clamp(
                    settings.UiScale,
                    AppSettings.MinUiScale,
                    AppSettings.MaxUiScale))
            ?? _uiScaleOptions[0];
        RendererCombo.ItemsSource = _rendererOptions;
        RendererCombo.SelectedItem = _rendererOptions.FirstOrDefault(option => option.Value == settings.Renderer)
            ?? _rendererOptions[0];
        ResolutionCombo.ItemsSource = _resolutionOptions;
        ResolutionCombo.SelectedItem = _resolutionOptions.FirstOrDefault(option => option.Value == settings.OutputResolution)
            ?? _resolutionOptions[0];
        FilterCombo.ItemsSource = Enum.GetValues<VideoFilter>();
        VoidPatternCombo.ItemsSource = Enum.GetValues<VoidPattern>();
        FilterCombo.SelectedItem = settings.Filter;
        DeinterlaceCombo.ItemsSource = _deinterlaceOptions;
        DeinterlaceCombo.SelectedItem = _deinterlaceOptions.FirstOrDefault(
                option => option.Value == settings.Deinterlace)
            ?? _deinterlaceOptions[0];
        FilterOverrideCombo.ItemsSource = new object[] { "Automatic" }
            .Concat(Enum.GetValues<VideoFilter>().Cast<object>())
            .ToArray();
        FilterOverrideCombo.SelectedItem = settings.GetFilterOverride(gameId) is { } gameFilter
            ? gameFilter
            : "Automatic";
        AspectCombo.ItemsSource = _aspectOptions;
        AspectCombo.SelectedItem = _aspectOptions.FirstOrDefault(option => option.Value == settings.Aspect)
            ?? _aspectOptions.First(option => option.Value == AspectMode.FourThree);
        CustomAspectBox.Text = settings.CustomAspect.ToString("0.###", CultureInfo.InvariantCulture);
        IntegerCheck.IsChecked = settings.IntegerScale;
        VsyncCheck.IsChecked = settings.Vsync;
        FrameSkipCombo.ItemsSource = _frameSkipOptions;
        FrameSkipCombo.SelectedItem = _frameSkipOptions.FirstOrDefault(option => option.Value == settings.FrameSkip)
            ?? _frameSkipOptions[0];
        DisplayRefreshRateCombo.ItemsSource = _displayRefreshRateOptions;
        DisplayRefreshRateCombo.SelectedItem = _displayRefreshRateOptions.FirstOrDefault(
                option => option.Value == settings.DisplayRefreshRate)
            ?? _displayRefreshRateOptions.First(
                option => option.Value == AppSettings.DefaultDisplayRefreshRate);
        FrameInterpolationCheck.IsChecked = settings.FrameInterpolation;
        DisplayRefreshRateCombo.SelectionChanged += (_, _) => UpdateFrameInterpolationAvailability();
        VrrCheck.IsCheckedChanged += (_, _) => UpdateFrameInterpolationAvailability();
        UpdateFrameInterpolationAvailability();
        RecordingBackendCombo.ItemsSource = _recordingBackendOptions;
        RecordingBackendCombo.SelectedItem = _recordingBackendOptions.FirstOrDefault(
                option => option.Value == settings.ResolveMp4Backend())
            ?? _recordingBackendOptions[0];
        RecordingQualityCombo.ItemsSource = _recordingQualityOptions;
        RecordingQualityCombo.SelectedItem = _recordingQualityOptions.FirstOrDefault(
                option => option.Value == settings.ResolveMp4Quality())
            ?? _recordingQualityOptions[1];
        RecordingCodecCombo.ItemsSource = _recordingCodecOptions;
        RecordingCodecCombo.SelectedItem = _recordingCodecOptions.FirstOrDefault(
                option => option.Value == settings.ResolveMp4Codec())
            ?? _recordingCodecOptions[0];
        int bitrate = settings.ResolveMp4BitrateKbps();
        RecordingBitrateOption[] bitrateOptions = AddCustomOption(
            _recordingBitrateOptions,
            option => option.Value == bitrate,
            () => new RecordingBitrateOption(bitrate, FormatBitrate(bitrate)));
        RecordingBitrateCombo.ItemsSource = bitrateOptions;
        RecordingBitrateCombo.SelectedItem = bitrateOptions.First(
            option => option.Value == bitrate);
        RecordingResolutionCombo.ItemsSource = _recordingResolutionOptions;
        RecordingResolutionCombo.SelectedItem = _recordingResolutionOptions.FirstOrDefault(
                option => option.Value == settings.ResolveMp4Resolution())
            ?? _recordingResolutionOptions[0];
        int mp4FrameRate = settings.ResolveMp4FrameRate();
        RecordingFrameRateOption[] mp4FrameRateOptions = AddCustomOption(
            _recordingFrameRateOptions,
            option => option.Value == mp4FrameRate,
            () => new RecordingFrameRateOption(mp4FrameRate, FormatFrameRate(mp4FrameRate)));
        RecordingFrameRateCombo.ItemsSource = mp4FrameRateOptions;
        RecordingFrameRateCombo.SelectedItem = mp4FrameRateOptions.First(
            option => option.Value == mp4FrameRate);
        int gifFrameRate = settings.ResolveGifFrameRate();
        RecordingFrameRateOption[] gifFrameRateOptions = AddCustomOption(
            _gifFrameRateOptions,
            option => option.Value == gifFrameRate,
            () => new RecordingFrameRateOption(gifFrameRate, FormatFrameRate(gifFrameRate)));
        GifFrameRateCombo.ItemsSource = gifFrameRateOptions;
        GifFrameRateCombo.SelectedItem = gifFrameRateOptions.First(
            option => option.Value == gifFrameRate);
        CropInsets overscan = settings.ResolveOverscan();
        OverscanLeftBox.Text = overscan.Left.ToString(CultureInfo.InvariantCulture);
        OverscanTopBox.Text = overscan.Top.ToString(CultureInfo.InvariantCulture);
        OverscanRightBox.Text = overscan.Right.ToString(CultureInfo.InvariantCulture);
        OverscanBottomBox.Text = overscan.Bottom.ToString(CultureInfo.InvariantCulture);
        AutoCropCheck.IsChecked = settings.AutoCrop;
        VideoBorderBox.Text = settings.VideoBorderPixels.ToString(CultureInfo.InvariantCulture);
        VoidAreaColorBox.Text = settings.ResolveVoidAreaColor();
        VoidPatternCombo.SelectedItem = settings.ResolveVoidAreaPattern();
        OverlayCheck.IsChecked = settings.ShowOverlay;
        OverlayGraphCheck.IsChecked = settings.ShowOverlayGraph;
        OverlayStagesCheck.IsChecked = settings.ShowOverlayStages;
        OverlayOpacitySlider.Value = Math.Clamp(
            settings.OverlayOpacity,
            AppSettings.MinOverlayOpacity,
            AppSettings.MaxOverlayOpacity);
        OverlayScaleSlider.Value = Math.Clamp(
            settings.OverlayScale,
            AppSettings.MinOverlayScale,
            AppSettings.MaxOverlayScale);
        InputPlayerCombo.ItemsSource = new[] { 1, 2, 3, 4, 5, 6 };
        InputPlayerCombo.SelectedItem = Math.Clamp(settings.InputDisplayPlayer, 1, 6);
        OsdCheck.IsChecked = settings.OsdEnabled;
        OsdPositionCombo.ItemsSource = _osdPositionOptions;
        OsdPositionCombo.SelectedItem = _osdPositionOptions.FirstOrDefault(option => option.Value == settings.OsdPosition)
            ?? _osdPositionOptions[2];
        OsdOpacitySlider.Value = Math.Clamp(settings.OsdOpacity, 0.1, 1);
        OsdDurationBox.Text = settings.OsdDurationMilliseconds.ToString(CultureInfo.InvariantCulture);
        QuickMenuCheck.IsChecked = settings.QuickMenuEnabled;
        NativeScreenshotCheck.IsChecked = settings.SaveNativeScreenshot;
        ScreenshotFormatCombo.ItemsSource = _screenshotFormatOptions;
        ScreenshotFormatCombo.SelectedItem = _screenshotFormatOptions
            .FirstOrDefault(option => option.Value == settings.ScreenshotFormat)
            ?? _screenshotFormatOptions[0];
        CheckUpdatesCheck.IsChecked = settings.CheckForUpdates;
        BloomSlider.Value = settings.Bloom;
        FsrSharpnessSlider.Value = settings.FsrSharpness;
        RunAheadSlider.Value = Math.Clamp(settings.RunAheadFrames, 0, AppSettings.MaxRunAheadFrames);
        FrameDelaySlider.Value = Math.Clamp(settings.FrameDelayFrames, 0, AppSettings.MaxFrameDelayFrames);
        VrrCheck.IsChecked = settings.Vrr;
        RunAheadValueText.Text = settings.RunAheadFrames.ToString(CultureInfo.InvariantCulture);
        FrameDelayValueText.Text = settings.FrameDelayFrames.ToString(CultureInfo.InvariantCulture);
        RunAheadSlider.ValueChanged += (_, args) =>
            RunAheadValueText.Text = ((int)Math.Round(args.NewValue)).ToString(CultureInfo.InvariantCulture);
        FrameDelaySlider.ValueChanged += (_, args) =>
            FrameDelayValueText.Text = ((int)Math.Round(args.NewValue)).ToString(CultureInfo.InvariantCulture);
        AudioSyncSlider.ValueChanged += OnAudioSyncSliderChanged;
        EmulationAudioSyncSlider.ValueChanged += OnAudioSyncSliderChanged;
        AudioTimeStretchMaxSlider.ValueChanged += (_, args) =>
            AudioTimeStretchMaxValueText.Text =
                $"{(int)Math.Round(args.NewValue)}x";
        AudioCheck.IsChecked = settings.AudioEnabled;
        AudioSwapCheck.IsChecked = settings.AudioChannelSwap;
        AudioTimeStretchCheck.IsChecked = settings.AudioTimeStretchEnabled;
        AudioTimeStretchMaxSlider.Value = Math.Clamp(
            settings.AudioTimeStretchMaxSpeed,
            AppSettings.MinAudioTimeStretchMaxSpeed,
            AppSettings.MaxAudioTimeStretchMaxSpeed);
        AudioTimeStretchMaxValueText.Text = $"{settings.AudioTimeStretchMaxSpeed}x";
        PopulateAudioDevices(settings.AudioDevice);
        AudioBufferBox.Text = settings.AudioBufferMilliseconds.ToString(CultureInfo.InvariantCulture);
        SetAudioSyncControls(settings.AudioSyncMilliseconds);
        VolumeSlider.Value = settings.Volume;
        CdVolumeSlider.Value = Math.Clamp(settings.CdAudioVolume, 0, 1);
        CdMuteCheck.IsChecked = settings.CdAudioMuted;
        AutoSwapCheck.IsChecked = settings.AutoSwapOnEject;
        AutoFixesCheck.IsChecked = settings.AutoGameFixes;
        HighResCheck.IsChecked = settings.HighResolution || settings.TrueHighResolution;
        TrueHighResCheck.IsChecked = settings.TrueHighResolution;
        RegionCombo.ItemsSource = _regionOptions;
        RegionCombo.SelectedItem = _regionOptions.FirstOrDefault(option => option.Value == settings.Region)
            ?? _regionOptions[0];
        AutoRegionCheck.IsChecked = settings.AutoRegion;
        PointerPortCombo.ItemsSource = _pointerPortOptions;
        PointerPortCombo.SelectedItem = _pointerPortOptions.FirstOrDefault(
                option => option.Value == settings.PointerPort)
            ?? _pointerPortOptions[0];
        HideLightgunCrosshairCheck.IsChecked = settings.HideLightgunCrosshair;
        PointerScaleBox.Text = settings.PointerScale.ToString("0.00", CultureInfo.InvariantCulture);
        PointerOffsetXBox.Text = settings.PointerOffsetX.ToString(CultureInfo.InvariantCulture);
        PointerOffsetYBox.Text = settings.PointerOffsetY.ToString(CultureInfo.InvariantCulture);
        RegionOverrideCombo.ItemsSource = _regionOverrideOptions;
        RegionOverrideCombo.SelectedItem = _regionOverrideOptions.FirstOrDefault(
                option => option.Value == settings.GetRegionOverride(gameId))
            ?? _regionOverrideOptions[0];
        RegionOverrideCombo.IsEnabled = !string.IsNullOrWhiteSpace(gameId);
        ProfileCombo.ItemsSource = _profileOptions;
        ProfileCombo.SelectedItem = _profileOptions.FirstOrDefault(option => option.Value == settings.Profile)
            ?? _profileOptions[0];
        ArmTimingCombo.ItemsSource = _armTimingOptions;
        ArmTimingCombo.SelectedItem = _armTimingOptions.FirstOrDefault(option => option.Value == settings.ArmTiming)
            ?? _armTimingOptions[0];
        ClioTimersCombo.ItemsSource = _clioTimerOptions;
        ClioTimersCombo.SelectedItem = _clioTimerOptions.FirstOrDefault(option => option.Value == settings.ClioTimers)
            ?? _clioTimerOptions[0];
        CelTimingCombo.ItemsSource = _celTimingOptions;
        CelTimingCombo.SelectedItem = _celTimingOptions.FirstOrDefault(option => option.Value == settings.CelTiming)
            ?? _celTimingOptions[0];
        CdromTimingCombo.ItemsSource = _cdromTimingOptions;
        CdromTimingCombo.SelectedItem = _cdromTimingOptions.FirstOrDefault(option => option.Value == settings.CdromTiming)
            ?? _cdromTimingOptions[0];
        CdSpeedCombo.ItemsSource = _cdSpeedOptions;
        CdSpeedCombo.SelectedItem = _cdSpeedOptions.FirstOrDefault(option => option.Value == settings.CdSpeed)
            ?? _cdSpeedOptions[2];
        MemoryCombo.ItemsSource = _memoryOptions;
        MemoryCombo.SelectedItem = _memoryOptions.FirstOrDefault(
                option => option.Value == settings.MemoryConfiguration)
            ?? _memoryOptions[0];
        NvramStorageCombo.ItemsSource = _nvramStorageOptions;
        NvramStorageCombo.SelectedItem = _nvramStorageOptions.FirstOrDefault(option => option.Value == settings.NvramStorageMode)
            ?? _nvramStorageOptions[0];
        NvramVersionBox.Text = settings.NvramVersion.ToString(CultureInfo.InvariantCulture);
        CpuClockBox.Text = settings.CpuClockMultiplier.ToString("0.###", CultureInfo.InvariantCulture);
        RandomSeedBox.Text = settings.RandomSeed is { } seed ? $"0x{seed:x8}" : string.Empty;
        OperaDipirCheck.IsChecked = settings.OperaDipir;
        OperaSoftResetCheck.IsChecked = settings.OperaSoftReset;
        SwiHleCheck.IsChecked = settings.SwiHle;
        PauseOnFocusLossCheck.IsChecked = settings.PauseOnFocusLoss;
        AutoSaveCheck.IsChecked = settings.AutoSaveEnabled;
        AutoSaveIntervalBox.Text = Math.Round(settings.ResolveAutoSaveIntervalSeconds() / 60.0)
            .ToString(CultureInfo.InvariantCulture);
        AutoResumeCheck.IsChecked = settings.AutoResumeEnabled;
        AutoLoadLastSlotCheck.IsChecked = settings.AutoLoadLastManualSlot;
        StartFullscreenCheck.IsChecked = settings.StartFullscreen;
        RememberWindowCheck.IsChecked = settings.RememberWindowGeometry;
        PopulateFullscreenMonitors(settings.FullscreenMonitor);
        EnableBugReportsCheck.IsChecked = settings.EnableBugReports;
        EnableLaunchStatisticsCheck.IsChecked = settings.EnableLaunchStatistics;
        IpcControlCheck.IsChecked = settings.IpcControlEnabled;
        IpcEndpointBox.Text = IpcEndpoint.Resolve().DisplayPath;
        IpcTokenFileBox.Text = IpcTokenStore.GetTokenPath();
        UpdateIpcStatus(settings.IpcControlEnabled);
        GdbStubCheck.IsChecked = settings.GdbStubEnabled;
        GdbPortBox.Text = settings.GdbStubPort.ToString(CultureInfo.InvariantCulture);
        RewindCheck.IsChecked = settings.RewindEnabled;
        RewindSecondsBox.Text = settings.RewindSeconds.ToString(CultureInfo.InvariantCulture);
        FastForwardBox.Text = settings.FastForwardMultiplier.ToString(CultureInfo.InvariantCulture);
        PopulateInputDevices(settings, gameId);
        SaveDirectoryBox.Text = settings.SaveDirectory;
        ScreenshotDirectoryBox.Text = settings.ScreenshotDirectory;
        CoverDirectoryBox.Text = settings.CoverDirectory;
        UseOnlineCoversCheck.IsChecked = settings.UseOnlineCovers;
        AutoDownloadCoversCheck.IsChecked = settings.AutoDownloadCovers;
        CoverCatalogUrlBox.Text = settings.CoverCatalogUrl;
        CoverFuzzyMatchingCheck.IsChecked = settings.CoverFuzzyMatching;
        CoverAnnotationStrippingCheck.IsChecked = settings.CoverAnnotationStripping;
        CoverFuzzyThresholdSlider.Value = CoverDefaults.ClampFuzzyThreshold(settings.CoverFuzzyThreshold);
        UpdateCoverFuzzyThresholdText();
        UpdateCoverCacheStatus();
        CheatsDirectoryBox.Text = settings.CheatsDirectory;
        LibraryMetadataPathBox.Text = settings.LibraryMetadataPath;
        DiscDatPathBox.Text = settings.DiscDatPath;
        OdeRootBox.Text = settings.OdeRoot;
        ShowDuplicateLibraryEntriesCheck.IsChecked = settings.ShowDuplicateLibraryEntries;
        RefreshLibraryFoldersList();
        PopulateConfigProfiles(PortablePaths.ProfileName);
        BiosFolderBox.Text = settings.BiosFolder;
        BiosPathBox.Text = settings.BiosPath;
        Bios2PathBox.Text = settings.Bios2Path;
        AutoBiosCheck.IsChecked = settings.AutoBios;
        AllowUnsignedDiscsCheck.IsChecked = settings.AllowUnsignedDiscs;
        BiosOverrideCombo.IsEnabled = !string.IsNullOrWhiteSpace(gameId);
        var biosFolder = settings.BiosFolder;
        if (string.IsNullOrWhiteSpace(biosFolder) && !string.IsNullOrWhiteSpace(settings.BiosPath))
        {
            try
            {
                biosFolder = Path.GetDirectoryName(Path.GetFullPath(settings.BiosPath));
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                _logger.Debug(exception, "Configured BIOS path could not be resolved in the settings dialog.");
            }
        }

        PopulateBiosOverrides(biosFolder, settings.GetBiosOverride(gameId));
        GameText.Text = string.IsNullOrWhiteSpace(gameId)
            ? "No disc loaded."
            : $"{gameName ?? "Unknown"} ({gameId[..Math.Min(8, gameId.Length)]})";
        UpdateGameConfigPath();

        FixMode? overrideMode = settings.GetFixModeOverride(gameId);
        FixModeBox.Text = overrideMode is null ? string.Empty : $"0x{(uint)overrideMode.Value:x}";
        _initializing = false;
        UpdatePrivacyPayloadPreview();
        UpdateGameProfileStatus();
    }

    private void PopulateConfigProfiles(string? selectedName)
    {
        var options = new List<ConfigProfileOption>
        {
            new(null, "Default (shared)"),
        };
        foreach (var name in AppSettingsStore.ListProfiles())
        {
            options.Add(new ConfigProfileOption(name, name));
        }

        if (!string.IsNullOrWhiteSpace(selectedName)
            && !options.Exists(option => string.Equals(option.Name, selectedName, StringComparison.Ordinal)))
        {
            options.Add(new ConfigProfileOption(selectedName, $"{selectedName} (current)"));
        }

        ConfigProfileCombo.ItemsSource = options;
        ConfigProfileCombo.SelectedItem = options.FirstOrDefault(
                option => string.Equals(option.Name, selectedName, StringComparison.Ordinal))
            ?? options[0];
        UpdateProfileStatus();
    }

    private void UpdateProfileStatus()
    {
        var current = PortablePaths.ProfileName ?? "Default";
        var next = PortablePaths.GetDefaultProfile(PortablePaths.BaseDataDirectory) ?? "Default";
        ProfileStatusText.Text =
            $"Current: {current}. Next launch: {next}. Changing the profile requires a restart.";
    }

    private void OnSetDefaultProfileClick(object? sender, RoutedEventArgs e)
    {
        if (ConfigProfileCombo.SelectedItem is not ConfigProfileOption option)
        {
            return;
        }

        try
        {
            PortablePaths.SetDefaultProfile(option.Name);
            UpdateProfileStatus();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.Debug(exception, "Could not set the default profile {Profile}.", option.Name);
            ProfileStatusText.Text = $"Could not set the default profile: {exception.Message}";
        }
    }

    private void OnCreateProfileClick(object? sender, RoutedEventArgs e)
    {
        var name = NewProfileBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ProfileStatusText.Text = "Enter a profile name first.";
            return;
        }

        try
        {
            AppSettings target = _settings.CreateEffectiveForGame(_gameId);
            if (!SettingsPersistence.Save(
                    target,
                    AppSettingsStore.GetProfilePath(name),
                    pruneGameConfigs: false))
            {
                ProfileStatusText.Text = "Could not create the profile: the settings file could not be written.";
                return;
            }

            NewProfileBox.Text = string.Empty;
            PopulateConfigProfiles(PortablePaths.NormalizeProfileName(name));
            ProfileStatusText.Text = $"Created profile {PortablePaths.NormalizeProfileName(name)}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.Debug(exception, "Could not create profile {Profile}.", name);
            ProfileStatusText.Text = $"Could not create the profile: {exception.Message}";
        }
    }

    private void OnOpenProfilesFolderClick(object? sender, RoutedEventArgs e)
    {
        if (!FolderLauncher.TryOpen(PortablePaths.ProfilesDirectory, out var error))
        {
            ProfileStatusText.Text = $"Could not open the profiles folder: {error}";
        }
    }

    private void UpdateGameConfigPath()
    {
        GameConfigPathText.Text = AppSettingsStore.GetGameConfigPath(_gameId);
    }

    private void OnOpenGameConfigsFolderClick(object? sender, RoutedEventArgs e)
    {
        string directory = AppSettingsStore.GameConfigsDirectory;
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GameConfigPathText.Text = $"Could not create the game configs folder: {exception.Message}";
            return;
        }

        if (!FolderLauncher.TryOpen(directory, out var error))
        {
            GameConfigPathText.Text = $"Could not open the game configs folder: {error}";
            return;
        }

        UpdateGameConfigPath();
    }

    private void OnImportProfileSettingsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ImportProfileSettingsAsync, "importing profile settings");
    }

    private async Task ImportProfileSettingsAsync()
    {
        if (ConfigProfileCombo.SelectedItem is not ConfigProfileOption { Name: { } name })
        {
            ProfileStatusText.Text = "Select a named profile before importing settings.";
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import profile settings",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("5DO settings") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (!AppSettingsStore.TryLoad(path, out AppSettings imported, includeGameConfigs: false))
            {
                ProfileStatusText.Text = "Import failed: the selected file is not a valid 5DO settings file.";
                return;
            }

            if (!SettingsPersistence.Save(
                    imported,
                    AppSettingsStore.GetProfilePath(name),
                    pruneGameConfigs: false))
            {
                ProfileStatusText.Text = "Import failed: the profile settings file could not be written.";
                return;
            }

            PopulateConfigProfiles(name);
            ProfileStatusText.Text = $"Imported {Path.GetFileName(path)} into {name}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.Debug(exception, "Profile settings import failed for {Path}.", path);
            ProfileStatusText.Text = $"Import failed: {exception.Message}";
        }
    }

    private void OnExportProfileSettingsAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ExportProfileSettingsAsync, "exporting profile settings");
    }

    private async Task ExportProfileSettingsAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export settings",
            SuggestedFileName = "5do-settings.json",
            DefaultExtension = "json",
            FileTypeChoices =
            [
                new FilePickerFileType("5DO settings") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (!AppSettingsStore.ExportSettings(_settings, path))
            {
                ProfileStatusText.Text = "Export failed: the settings file could not be written.";
                return;
            }

            ProfileStatusText.Text = $"Exported settings to {Path.GetFileName(path)}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.Debug(exception, "Profile settings export failed for {Path}.", path);
            ProfileStatusText.Text = $"Export failed: {exception.Message}";
        }
    }

    private void OnSaveGameProfileClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            return;
        }

        try
        {
            GameProfile profile = CaptureProfile();
            _gameProfile = profile;
            UpdateGameProfileStatus();
            GameProfileText.Text = "Game profile staged; choose OK to save.";
        }
        catch (FormatException exception)
        {
            GameProfileText.Text = $"Profile not saved: {exception.Message}";
        }
    }

    private void OnDeleteGameProfileClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            return;
        }

        _gameProfile = null;
        UpdateGameProfileStatus();
        GameProfileText.Text = "Game profile removed; choose OK to save.";
    }

    private void OnImportGameProfileAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ImportGameProfileAsync, "importing a game profile");
    }

    private async Task ImportGameProfileAsync()
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import game profile",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("5DO game profile") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            GameProfile profile = GameProfileJson.Deserialize(await File.ReadAllTextAsync(path).ConfigureAwait(true));
            _gameProfile = profile;
            LoadProfileIntoControls(profile);
            UpdateGameProfileStatus();
            GameProfileText.Text = $"Imported {Path.GetFileName(path)}; choose OK to save.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            _logger.Debug(exception, "Game profile import failed for {Path}.", path);
            GameProfileText.Text = $"Import failed: {exception.Message}";
        }
    }

    private void OnExportGameProfileAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ExportGameProfileAsync, "exporting a game profile");
    }

    private async Task ExportGameProfileAsync()
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export game profile",
            SuggestedFileName = "5do-game-profile.json",
            DefaultExtension = "json",
            FileTypeChoices =
            [
                new FilePickerFileType("5DO game profile") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            GameProfile profile = _gameProfile ?? CaptureProfile();
            await File.WriteAllTextAsync(path, GameProfileJson.Serialize(profile)).ConfigureAwait(true);
            GameProfileText.Text = $"Exported {Path.GetFileName(path)}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.Debug(exception, "Game profile export failed for {Path}.", path);
            GameProfileText.Text = $"Export failed: {exception.Message}";
        }
    }

    private GameProfile CaptureProfile()
    {
        GameProfile profile = GameProfile.FromSettings(_settings, _gameId);
        profile.BiosMd5 = BiosOverrideCombo.SelectedItem is BiosOverrideOption { Md5: { } biosMd5 }
            ? biosMd5
            : string.Empty;
        profile.FixMode = null;
        var fixText = FixModeBox.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(fixText) && TryParseFixMode(fixText, out FixMode fixMode))
        {
            profile.FixMode = fixMode;
        }

        profile.Renderer = RendererCombo.SelectedItem is RendererOption renderer
            ? renderer.Value
            : _settings.Renderer;
        profile.OutputResolution = ResolutionCombo.SelectedItem is ResolutionOption resolution
            ? resolution.Value
            : _settings.OutputResolution;
        profile.Aspect = AspectCombo.SelectedItem is AspectOption aspect
            ? aspect.Value
            : _settings.Aspect;
        if (double.TryParse(
                CustomAspectBox.Text?.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var customAspect)
            && double.IsFinite(customAspect)
            && customAspect > 0)
        {
            profile.CustomAspect = customAspect;
        }

        profile.Vsync = VsyncCheck.IsChecked == true;
        profile.AudioDevice = AudioDeviceCombo.SelectedItem is AudioDeviceOption { Name: { } audioDevice }
            ? audioDevice
            : string.Empty;
        profile.AudioVolume = (float)Math.Clamp(VolumeSlider.Value, 0, 1);
        profile.Overscan = new CropInsets(
            ParseCrop(OverscanLeftBox, "Left overscan"),
            ParseCrop(OverscanTopBox, "Top overscan"),
            ParseCrop(OverscanRightBox, "Right overscan"),
            ParseCrop(OverscanBottomBox, "Bottom overscan"));
        profile.Filter = FilterOverrideCombo.SelectedItem is VideoFilter filter ? filter : null;
        profile.Deinterlace = DeinterlaceCombo.SelectedItem is DeinterlaceOption deinterlace
            ? deinterlace.Value
            : _settings.Deinterlace;
        profile.HighResolution = HighResCheck.IsChecked;
        profile.TrueHighResolution = TrueHighResCheck.IsChecked;
        if (profile.TrueHighResolution == true)
        {
            profile.HighResolution = true;
        }
        profile.InputDevices = PerGameInputCheck.IsChecked == true
            ? GetInputDeviceNames()
            : [];
        profile.NvramStorageMode = NvramStorageCombo.SelectedItem is NvramStorageOption nvramStorage
            ? nvramStorage.Value
            : null;
        if (int.TryParse(
                NvramVersionBox.Text?.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var nvramVersion)
            && nvramVersion is >= NvramLayout.MinVersion and <= NvramLayout.MaxVersion)
        {
            profile.NvramVersion = nvramVersion;
        }

        profile.Profile = ProfileCombo.SelectedItem is ProfileOption profileOption
            ? profileOption.Value
            : EmulationProfile.Custom;
        profile.Region = RegionCombo.SelectedItem is RegionOption region
            ? region.Value
            : VideoRegion.Ntsc;
        profile.ArmTiming = ArmTimingCombo.SelectedItem is ArmTimingOption armTiming
            ? armTiming.Value
            : ArmTimingMode.FreeDoCompatible;
        profile.ClioTimers = ClioTimersCombo.SelectedItem is ClioTimerOption clioTimers
            ? clioTimers.Value
            : ClioTimerMode.FreeDoCompatible;
        profile.CelTiming = CelTimingCombo.SelectedItem is CelTimingOption celTiming
            ? celTiming.Value
            : CelTimingMode.FreeDoCompatible;
        profile.CdromTiming = CdromTimingCombo.SelectedItem is CdromTimingOption cdromTiming
            ? cdromTiming.Value
            : CdromTimingMode.FreeDoCompatible;
        profile.CdSpeed = CdSpeedCombo.SelectedItem is CdSpeedOption cdSpeed
            ? cdSpeed.Value
            : CdSpeed.X2;
        profile.MemoryConfiguration = MemoryCombo.SelectedItem is MemoryOption memory
            ? memory.Value
            : MemoryConfiguration.Dram2MbVram1Mb;
        if (double.TryParse(
                CpuClockBox.Text?.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var clock)
            && double.IsFinite(clock)
            && clock is >= 0.5 and <= 4.0)
        {
            profile.CpuClockMultiplier = clock;
        }

        try
        {
            profile.RandomSeed = ParseRandomSeedText(RandomSeedBox.Text);
        }
        catch (FormatException exception)
        {
            // Saving a profile must not crash on an unfinished seed edit; the main
            // settings save reports the validation error.
            _logger.Debug(exception, "Random seed text could not be parsed; keeping the saved seed.");
            profile.RandomSeed = _settings.RandomSeed;
        }

        profile.OperaDipir = OperaDipirCheck.IsChecked == true;
        profile.OperaSoftReset = OperaSoftResetCheck.IsChecked == true;
        profile.SwiHle = SwiHleCheck.IsChecked == true;
        profile.CdAudioVolume = (float)Math.Clamp(CdVolumeSlider.Value, 0, 1);
        profile.CdAudioMuted = CdMuteCheck.IsChecked == true;
        profile.RunAheadFrames = Math.Clamp(
            (int)Math.Round(RunAheadSlider.Value),
            0,
            AppSettings.MaxRunAheadFrames);
        profile.FrameDelayFrames = Math.Clamp(
            (int)Math.Round(FrameDelaySlider.Value),
            0,
            AppSettings.MaxFrameDelayFrames);
        profile.Vrr = VrrCheck.IsChecked == true;
        profile.AudioSyncMilliseconds = Math.Clamp(
            (int)Math.Round(AudioSyncSlider.Value),
            AppSettings.MinAudioSyncMilliseconds,
            AppSettings.MaxAudioSyncMilliseconds);
        return profile;
    }

    private void LoadProfileIntoControls(GameProfile profile)
    {
        _initializing = true;
        try
        {
            ProfileCombo.SelectedItem = _profileOptions.FirstOrDefault(
                    option => option.Value == profile.Profile)
                ?? _profileOptions[^1];
            RegionCombo.SelectedItem = _regionOptions.FirstOrDefault(
                    option => option.Value == profile.Region)
                ?? _regionOptions[0];
            ArmTimingCombo.SelectedItem = _armTimingOptions.First(
                option => option.Value == profile.ArmTiming);
            ClioTimersCombo.SelectedItem = _clioTimerOptions.First(
                option => option.Value == profile.ClioTimers);
            CelTimingCombo.SelectedItem = _celTimingOptions.First(
                option => option.Value == profile.CelTiming);
            CdromTimingCombo.SelectedItem = _cdromTimingOptions.First(
                option => option.Value == profile.CdromTiming);
            CdSpeedCombo.SelectedItem = _cdSpeedOptions.First(
                option => option.Value == profile.CdSpeed);
            MemoryCombo.SelectedItem = _memoryOptions.First(
                option => option.Value == profile.MemoryConfiguration);
            CpuClockBox.Text = profile.CpuClockMultiplier.ToString("0.###", CultureInfo.InvariantCulture);
            RandomSeedBox.Text = profile.RandomSeed is { } seed ? $"0x{seed:x8}" : string.Empty;
            OperaDipirCheck.IsChecked = profile.OperaDipir;
            OperaSoftResetCheck.IsChecked = profile.OperaSoftReset;
            SwiHleCheck.IsChecked = profile.SwiHle;
            CdVolumeSlider.Value = Math.Clamp(profile.CdAudioVolume, 0, 1);
            CdMuteCheck.IsChecked = profile.CdAudioMuted;
            RunAheadSlider.Value = Math.Clamp(
                profile.RunAheadFrames ?? _settings.RunAheadFrames,
                0,
                AppSettings.MaxRunAheadFrames);
            FrameDelaySlider.Value = Math.Clamp(
                profile.FrameDelayFrames ?? _settings.FrameDelayFrames,
                0,
                AppSettings.MaxFrameDelayFrames);
            VrrCheck.IsChecked = profile.Vrr ?? _settings.Vrr;
            SetAudioSyncControls(profile.AudioSyncMilliseconds ?? _settings.AudioSyncMilliseconds);
            SelectBiosOverride(profile.BiosMd5);
            FixModeBox.Text = profile.FixMode is { } fix
                ? $"0x{(uint)fix:x}"
                : string.Empty;
            FilterOverrideCombo.SelectedItem = profile.Filter is { } filter
                ? filter
                : "Automatic";
            DeinterlaceCombo.SelectedItem = _deinterlaceOptions.FirstOrDefault(
                    option => option.Value == (profile.Deinterlace ?? _settings.Deinterlace))
                ?? _deinterlaceOptions[0];
            var profileTrueHighResolution = profile.TrueHighResolution ?? _settings.TrueHighResolution;
            TrueHighResCheck.IsChecked = profileTrueHighResolution;
            HighResCheck.IsChecked = (profile.HighResolution ?? _settings.HighResolution)
                || profileTrueHighResolution;
            if (profile.InputDevices.Count > 0)
            {
                SetInputDevices(profile.InputDevices.ToArray());
            }
            else
            {
                PopulateInputDevices(_settings, _gameId);
            }

            NvramStorageCombo.SelectedItem = _nvramStorageOptions.FirstOrDefault(
                    option => option.Value == (profile.NvramStorageMode ?? _settings.NvramStorageMode))
                ?? _nvramStorageOptions[0];
            NvramVersionBox.Text = (profile.NvramVersion ?? _settings.NvramVersion)
                .ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _initializing = false;
        }
    }

    private void SelectBiosOverride(string? md5)
    {
        var options = (BiosOverrideCombo.ItemsSource as IEnumerable<BiosOverrideOption>)?.ToList()
            ?? [new BiosOverrideOption(null, "Automatic (region-based)")];
        if (!string.IsNullOrWhiteSpace(md5)
            && !options.Exists(option => string.Equals(option.Md5, md5, StringComparison.OrdinalIgnoreCase)))
        {
            options.Add(new BiosOverrideOption(md5, $"Saved override ({md5[..Math.Min(8, md5.Length)]})"));
        }

        BiosOverrideCombo.ItemsSource = options;
        BiosOverrideCombo.SelectedItem = options.FirstOrDefault(
                option => string.Equals(option.Md5, md5, StringComparison.OrdinalIgnoreCase))
            ?? options[0];
    }

    private string[] GetInputDeviceNames()
    {
        ComboBox[] combos =
        [
            InputDevice1Combo,
            InputDevice2Combo,
            InputDevice3Combo,
            InputDevice4Combo,
            InputDevice5Combo,
            InputDevice6Combo,
            InputDevice7Combo,
            InputDevice8Combo,
        ];
        var devices = new string[combos.Length];
        for (var i = 0; i < combos.Length; i++)
        {
            devices[i] = (combos[i].SelectedItem is InputDeviceOption option
                    ? option.Value
                    : InputDeviceType.Joypad)
                .ToString();
        }

        return devices;
    }

    private void SetInputDevices(string[] devices)
    {
        ComboBox[] combos =
        [
            InputDevice1Combo,
            InputDevice2Combo,
            InputDevice3Combo,
            InputDevice4Combo,
            InputDevice5Combo,
            InputDevice6Combo,
            InputDevice7Combo,
            InputDevice8Combo,
        ];
        for (var i = 0; i < combos.Length; i++)
        {
            InputDeviceType device = i < devices.Length
                && Enum.TryParse(devices[i], ignoreCase: true, out InputDeviceType parsed)
                    ? parsed
                    : InputDeviceType.Joypad;
            combos[i].ItemsSource = _inputDeviceOptions;
            combos[i].SelectedItem = _inputDeviceOptions.FirstOrDefault(option => option.Value == device)
                ?? _inputDeviceOptions[0];
        }

        PerGameInputCheck.IsChecked = true;
        PerGameInputCheck.IsEnabled = !string.IsNullOrWhiteSpace(_gameId);
    }

    private void UpdateGameProfileStatus()
    {
        bool hasGame = !string.IsNullOrWhiteSpace(_gameId);
        hasGame = hasGame && _gameProfile is not null;
        SaveGameProfileButton.IsEnabled = !string.IsNullOrWhiteSpace(_gameId);
        DeleteGameProfileButton.IsEnabled = hasGame;
        ImportGameProfileButton.IsEnabled = !string.IsNullOrWhiteSpace(_gameId);
        ExportGameProfileButton.IsEnabled = !string.IsNullOrWhiteSpace(_gameId);
        GameProfileText.Text = string.IsNullOrWhiteSpace(_gameId)
            ? "Open a disc to store a per-game profile."
            : hasGame
                ? "A profile is stored for this game. Applying it requires the next machine creation."
                : "No profile stored; Save captures the current timing/CD-DA options.";
    }

    private void OnAudioDeviceRefreshClick(object? sender, RoutedEventArgs e)
    {
        PopulateAudioDevices(
            (AudioDeviceCombo.SelectedItem as AudioDeviceOption)?.Name);
    }

    private void PopulateAudioDevices(string? selectedDevice)
    {
        var options = new List<AudioDeviceOption>
        {
            new(null, "Default device"),
        };
        foreach (var device in OpenAlAudioOutput.EnumerateDevices(_logger.ForCategory(LogCategory.Audio)))
        {
            if (!options.Exists(option => string.Equals(option.Name, device, StringComparison.Ordinal)))
            {
                options.Add(new AudioDeviceOption(device, device));
            }
        }

        if (!string.IsNullOrWhiteSpace(selectedDevice)
            && !options.Exists(option => string.Equals(option.Name, selectedDevice, StringComparison.Ordinal)))
        {
            options.Add(new AudioDeviceOption(selectedDevice, $"{selectedDevice} (saved)"));
        }

        AudioDeviceCombo.ItemsSource = options;
        AudioDeviceCombo.SelectedItem = options.FirstOrDefault(
                option => string.Equals(option.Name, selectedDevice, StringComparison.Ordinal))
            ?? options[0];
    }

    private void UpdateFrameInterpolationAvailability()
    {
        var rate = DisplayRefreshRateCombo.SelectedItem is DisplayRefreshRateOption option
            ? option.Value
            : AppSettings.DefaultDisplayRefreshRate;
        var available = rate > AppSettings.DefaultDisplayRefreshRate && VrrCheck.IsChecked != true;
        FrameInterpolationCheck.IsEnabled = available;
    }

    private void SetAudioSyncControls(int milliseconds)
    {
        double clamped = Math.Clamp(
            milliseconds,
            AppSettings.MinAudioSyncMilliseconds,
            AppSettings.MaxAudioSyncMilliseconds);
        _syncingAudioSync = true;
        try
        {
            AudioSyncSlider.Value = clamped;
            EmulationAudioSyncSlider.Value = clamped;
        }
        finally
        {
            _syncingAudioSync = false;
        }

        UpdateAudioSyncValueText(clamped);
    }

    private void OnAudioSyncSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncingAudioSync)
        {
            return;
        }

        double value = Math.Clamp(
            Math.Round(e.NewValue),
            AppSettings.MinAudioSyncMilliseconds,
            AppSettings.MaxAudioSyncMilliseconds);
        _syncingAudioSync = true;
        try
        {
            if (!ReferenceEquals(sender, AudioSyncSlider))
            {
                AudioSyncSlider.Value = value;
            }

            if (!ReferenceEquals(sender, EmulationAudioSyncSlider))
            {
                EmulationAudioSyncSlider.Value = value;
            }
        }
        finally
        {
            _syncingAudioSync = false;
        }

        UpdateAudioSyncValueText(value);
    }

    private void UpdateAudioSyncValueText(double value)
    {
        var text = $"{Math.Round(value):0} ms";
        AudioSyncValueText.Text = text;
        EmulationAudioSyncValueText.Text = text;
    }

    private void OnProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_initializing
            || ProfileCombo.SelectedItem is not ProfileOption option
            || option.Value == EmulationProfile.Custom)
        {
            return;
        }

        var preview = new AppSettings();
        preview.ApplyProfile(option.Value);
        ArmTimingCombo.SelectedItem = _armTimingOptions.First(item => item.Value == preview.ArmTiming);
        ClioTimersCombo.SelectedItem = _clioTimerOptions.First(item => item.Value == preview.ClioTimers);
        CelTimingCombo.SelectedItem = _celTimingOptions.First(item => item.Value == preview.CelTiming);
        CdromTimingCombo.SelectedItem = _cdromTimingOptions.First(item => item.Value == preview.CdromTiming);
        CdSpeedCombo.SelectedItem = _cdSpeedOptions.First(item => item.Value == preview.CdSpeed);
        CpuClockBox.Text = preview.CpuClockMultiplier.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private void OnTestAudioClickAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(TestAudioAsync, "testing audio output");
    }

    private async Task TestAudioAsync()
    {
        TestAudioButton.IsEnabled = false;
        TestAudioText.Text = "Playing a 1 s 440 Hz tone...";

        // Use a large ring so the whole tone can be queued before playback starts.
        // Pacing the producer with Thread.Sleep is unreliable: Windows can round a
        // 16 ms sleep up to ~31 ms, which drains the ring and inserts silent filler
        // blocks. Those gaps are audible as crackle, not as the selected device.
        OpenAlAudioOutput? output = OpenAlAudioOutput.TryCreate(
            500,
            (AudioDeviceCombo.SelectedItem as AudioDeviceOption)?.Name,
            out var error,
            _logger);
        if (output is null)
        {
            TestAudioText.Text = $"OpenAL is unavailable: {error ?? "unknown error"}.";
            TestAudioButton.IsEnabled = true;
            return;
        }

        try
        {
            output.Volume = (float)Math.Clamp(VolumeSlider.Value, 0, 1);
            await Task.Run(() =>
            {
                const int frames = 44_100;
                for (var i = 0; i < frames; i++)
                {
                    var phase = i * 2.0 * Math.PI * 440.0 / 44_100.0;
                    var value = (short)(Math.Sin(phase) * 6000.0);
                    // The await completes before the finally disposes the output.
                    // ReSharper disable once AccessToDisposedClosure
                    output.PushSample(new AudioSample(value, value).Packed);
                }
            }).ConfigureAwait(true);

            await Task.Delay(1300).ConfigureAwait(true);
            TestAudioText.Text = "Test tone finished.";
        }
        catch (Exception exception)
        {
            _logger.WithoutBugReport().Warning("Audio test tone failed.", exception);
            TestAudioText.Text = $"Test tone failed: {exception.Message}";
        }
        finally
        {
            output.Dispose();
            TestAudioButton.IsEnabled = true;
        }
    }

    private static int ParseCrop(TextBox box, string label)
    {
        var text = box.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            || value is < 0 or > CropInsets.MaxPixels)
        {
            throw new FormatException($"{label} must be between 0 and {CropInsets.MaxPixels} pixels.");
        }

        return value;
    }

    private static int ParseBorder(TextBox box)
    {
        var text = box.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            || value is < 0 or > 64)
        {
            throw new FormatException("The void border must be between 0 and 64 pixels.");
        }

        return value;
    }

    /// <summary>Copies the edited values into a settings object.</summary>
    /// <param name="settings">Destination settings.</param>
    /// <exception cref="FormatException">Thrown when the fix-mode override is not hexadecimal.</exception>
    public void ApplyTo(AppSettings settings)
    {
        ApplyTo(settings, applySideEffects: true);
    }

    private void ApplyTo(AppSettings settings, bool applySideEffects)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Filter = FilterCombo.SelectedItem is VideoFilter filter ? filter : VideoFilter.SharpBilinear;
        settings.Deinterlace = DeinterlaceCombo.SelectedItem is DeinterlaceOption deinterlace
            ? deinterlace.Value
            : DeinterlaceMode.Auto;
        settings.Aspect = AspectCombo.SelectedItem is AspectOption aspect ? aspect.Value : AspectMode.FourThree;
        if (!double.TryParse(
                CustomAspectBox.Text?.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var customAspect)
            || !double.IsFinite(customAspect)
            || customAspect <= 0)
        {
            throw new FormatException("The custom aspect ratio must be a positive number such as 1.333 or 1.6.");
        }

        settings.CustomAspect = customAspect;
        settings.Renderer = RendererCombo.SelectedItem is RendererOption renderer
            ? renderer.Value
            : VideoRendererKind.OpenGl;
        settings.OutputResolution = ResolutionCombo.SelectedItem is ResolutionOption resolution
            ? resolution.Value
            : OutputResolution.Window;
        settings.IntegerScale = IntegerCheck.IsChecked == true;
        settings.Vsync = VsyncCheck.IsChecked == true;
        settings.FrameSkip = FrameSkipCombo.SelectedItem is FrameSkipOption frameSkip
            ? frameSkip.Value
            : FrameSkipMode.Auto;
        settings.DisplayRefreshRate = DisplayRefreshRateCombo.SelectedItem is DisplayRefreshRateOption refreshRate
            ? refreshRate.Value
            : AppSettings.DefaultDisplayRefreshRate;
        settings.FrameInterpolation = FrameInterpolationCheck.IsChecked == true;
        settings.Mp4Backend = RecordingBackendCombo.SelectedItem is RecordingBackendOption backend
            ? backend.Value.ToString()
            : AppSettings.DefaultMp4Backend;
        settings.Mp4Quality = RecordingQualityCombo.SelectedItem is RecordingQualityOption quality
            ? quality.Value.ToString()
            : AppSettings.DefaultMp4Quality;
        settings.Mp4Codec = RecordingCodecCombo.SelectedItem is RecordingCodecOption codec
            ? codec.Value.ToString()
            : AppSettings.DefaultMp4Codec;
        settings.Mp4BitrateKbps = RecordingBitrateCombo.SelectedItem is RecordingBitrateOption bitrate
            ? bitrate.Value
            : AppSettings.DefaultMp4BitrateKbps;
        settings.Mp4Resolution = RecordingResolutionCombo.SelectedItem is RecordingResolutionOption mp4Resolution
            ? mp4Resolution.Value.ToString()
            : AppSettings.DefaultMp4Resolution;
        settings.Mp4FrameRate = RecordingFrameRateCombo.SelectedItem is RecordingFrameRateOption mp4FrameRate
            ? mp4FrameRate.Value
            : AppSettings.DefaultMp4FrameRate;
        settings.GifFrameRate = GifFrameRateCombo.SelectedItem is RecordingFrameRateOption gifFrameRate
            ? gifFrameRate.Value
            : AppSettings.DefaultGifFrameRate;
        settings.SetOverscan(new CropInsets(
            ParseCrop(OverscanLeftBox, "Left overscan"),
            ParseCrop(OverscanTopBox, "Top overscan"),
            ParseCrop(OverscanRightBox, "Right overscan"),
            ParseCrop(OverscanBottomBox, "Bottom overscan")));
        settings.AutoCrop = AutoCropCheck.IsChecked == true;
        settings.VideoBorderPixels = ParseBorder(VideoBorderBox);
        var voidColor = VoidAreaColorBox.Text?.Trim();
        if (!AppSettings.IsValidColor(voidColor))
        {
            throw new FormatException("The void color must be #RRGGBB or #AARRGGBB.");
        }

        settings.VoidAreaColor = voidColor!;
        settings.VoidAreaPattern = (VoidPatternCombo.SelectedItem is VoidPattern pattern
            ? pattern
            : VoidPattern.Solid).ToString();
        settings.ShowOverlay = OverlayCheck.IsChecked == true;
        settings.ShowOverlayGraph = OverlayGraphCheck.IsChecked == true;
        settings.ShowOverlayStages = OverlayStagesCheck.IsChecked == true;
        settings.OverlayOpacity = Math.Clamp(
            OverlayOpacitySlider.Value,
            AppSettings.MinOverlayOpacity,
            AppSettings.MaxOverlayOpacity);
        settings.OverlayScale = Math.Clamp(
            OverlayScaleSlider.Value,
            AppSettings.MinOverlayScale,
            AppSettings.MaxOverlayScale);
        if (_overlayPositionReset)
        {
            settings.OverlayOffsetX = 0;
            settings.OverlayOffsetY = 0;
        }

        settings.InputDisplayPlayer = InputPlayerCombo.SelectedItem is int inputPlayer
            ? inputPlayer
            : 1;
        settings.OsdEnabled = OsdCheck.IsChecked == true;
        settings.OsdPosition = OsdPositionCombo.SelectedItem is OsdPositionOption osdPosition
            ? osdPosition.Value
            : OsdPosition.TopRight;
        settings.OsdOpacity = Math.Clamp(OsdOpacitySlider.Value, 0.1, 1);
        var osdDurationText = OsdDurationBox.Text?.Trim();
        if (string.IsNullOrEmpty(osdDurationText))
        {
            settings.OsdDurationMilliseconds = 2200;
        }
        else if (!int.TryParse(osdDurationText, NumberStyles.None, CultureInfo.InvariantCulture, out var osdDuration)
            || osdDuration is < OsdOptions.MinDurationMilliseconds or > OsdOptions.MaxDurationMilliseconds)
        {
            throw new FormatException(
                $"The OSD duration must be between {OsdOptions.MinDurationMilliseconds} and {OsdOptions.MaxDurationMilliseconds} milliseconds.");
        }
        else
        {
            settings.OsdDurationMilliseconds = osdDuration;
        }

        settings.Language = LanguageCombo.SelectedItem is LanguageOption language
            ? language.Code
            : Localizer.SystemLocale;
        settings.UiTheme = ThemeCombo.SelectedItem is ThemeOption theme
            ? theme.Value
            : UiTheme.Dark;
        settings.UiScale = UiScaleCombo.SelectedItem is UiScaleOption uiScale
            ? uiScale.Percent
            : AppSettings.MinUiScale;
        settings.QuickMenuEnabled = QuickMenuCheck.IsChecked == true;
        settings.SaveNativeScreenshot = NativeScreenshotCheck.IsChecked == true;
        settings.ScreenshotFormat = ScreenshotFormatCombo.SelectedItem is ScreenshotFormatOption screenshotFormat
            ? screenshotFormat.Value
            : ScreenshotFormat.Png;
        settings.CheckForUpdates = CheckUpdatesCheck.IsChecked == true;
        settings.Bloom = (float)BloomSlider.Value;
        settings.FsrSharpness = (float)FsrSharpnessSlider.Value;
        settings.RunAheadFrames = Math.Clamp(
            (int)Math.Round(RunAheadSlider.Value),
            0,
            AppSettings.MaxRunAheadFrames);
        settings.FrameDelayFrames = Math.Clamp(
            (int)Math.Round(FrameDelaySlider.Value),
            0,
            AppSettings.MaxFrameDelayFrames);
        settings.Vrr = VrrCheck.IsChecked == true;
        settings.AudioEnabled = AudioCheck.IsChecked == true;
        settings.AudioChannelSwap = AudioSwapCheck.IsChecked == true;
        settings.AudioTimeStretchEnabled = AudioTimeStretchCheck.IsChecked == true;
        settings.AudioTimeStretchMaxSpeed = Math.Clamp(
            (int)Math.Round(AudioTimeStretchMaxSlider.Value),
            AppSettings.MinAudioTimeStretchMaxSpeed,
            AppSettings.MaxAudioTimeStretchMaxSpeed);
        settings.AudioDevice = AudioDeviceCombo.SelectedItem is AudioDeviceOption { Name: { } device }
            ? device
            : string.Empty;
        var audioBufferText = AudioBufferBox.Text?.Trim();
        if (string.IsNullOrEmpty(audioBufferText))
        {
            settings.AudioBufferMilliseconds = 100;
        }
        else if (!int.TryParse(
                     audioBufferText,
                     NumberStyles.Integer,
                     CultureInfo.InvariantCulture,
                     out var audioBufferMilliseconds)
                 || audioBufferMilliseconds is < 20 or > 500)
        {
            throw new FormatException("The audio buffer latency must be between 20 and 500 milliseconds.");
        }
        else
        {
            settings.AudioBufferMilliseconds = audioBufferMilliseconds;
        }

        settings.AudioSyncMilliseconds = Math.Clamp(
            (int)Math.Round(AudioSyncSlider.Value),
            AppSettings.MinAudioSyncMilliseconds,
            AppSettings.MaxAudioSyncMilliseconds);
        settings.Volume = (float)VolumeSlider.Value;
        settings.CdAudioVolume = (float)Math.Clamp(CdVolumeSlider.Value, 0, 1);
        settings.CdAudioMuted = CdMuteCheck.IsChecked == true;
        settings.AutoSwapOnEject = AutoSwapCheck.IsChecked == true;
        settings.AutoGameFixes = AutoFixesCheck.IsChecked == true;
        settings.HighResolution = HighResCheck.IsChecked == true;
        settings.TrueHighResolution = TrueHighResCheck.IsChecked == true;
        if (settings.TrueHighResolution)
        {
            settings.HighResolution = true;
        }
        settings.ArmTiming = ArmTimingCombo.SelectedItem is ArmTimingOption armTiming
            ? armTiming.Value
            : ArmTimingMode.FreeDoCompatible;
        settings.ClioTimers = ClioTimersCombo.SelectedItem is ClioTimerOption clioTimers
            ? clioTimers.Value
            : ClioTimerMode.FreeDoCompatible;
        settings.CelTiming = CelTimingCombo.SelectedItem is CelTimingOption celTiming
            ? celTiming.Value
            : CelTimingMode.FreeDoCompatible;
        settings.CdromTiming = CdromTimingCombo.SelectedItem is CdromTimingOption cdromTiming
            ? cdromTiming.Value
            : CdromTimingMode.FreeDoCompatible;
        settings.CdSpeed = CdSpeedCombo.SelectedItem is CdSpeedOption cdSpeed
            ? cdSpeed.Value
            : CdSpeed.X2;
        settings.MemoryConfiguration = MemoryCombo.SelectedItem is MemoryOption memory
            ? memory.Value
            : MemoryConfiguration.Dram2MbVram1Mb;
        SaveInputDevices(settings);
        settings.NvramStorageMode = NvramStorageCombo.SelectedItem is NvramStorageOption nvramStorage
            ? nvramStorage.Value
            : NvramStorageMode.Global;
        var nvramVersionText = NvramVersionBox.Text?.Trim();
        if (string.IsNullOrEmpty(nvramVersionText))
        {
            settings.NvramVersion = NvramLayout.MinVersion;
        }
        else if (!int.TryParse(nvramVersionText, NumberStyles.None, CultureInfo.InvariantCulture, out var nvramVersion)
            || nvramVersion is < NvramLayout.MinVersion or > NvramLayout.MaxVersion)
        {
            throw new FormatException(
                $"The NVRAM version must be between {NvramLayout.MinVersion} and {NvramLayout.MaxVersion}.");
        }
        else
        {
            settings.NvramVersion = nvramVersion;
        }

        settings.RewindEnabled = RewindCheck.IsChecked == true;
        settings.PauseOnFocusLoss = PauseOnFocusLossCheck.IsChecked == true;
        settings.AutoSaveEnabled = AutoSaveCheck.IsChecked == true;
        settings.AutoResumeEnabled = AutoResumeCheck.IsChecked == true;
        settings.AutoLoadLastManualSlot = AutoLoadLastSlotCheck.IsChecked == true;
        settings.StartFullscreen = StartFullscreenCheck.IsChecked == true;
        settings.RememberWindowGeometry = RememberWindowCheck.IsChecked == true;
        if (FullscreenMonitorCombo.SelectedItem is MonitorOption monitor)
        {
            settings.FullscreenMonitor = monitor.Index;
        }

        settings.EnableBugReports = EnableBugReportsCheck.IsChecked == true;
        settings.EnableLaunchStatistics = EnableLaunchStatisticsCheck.IsChecked == true;
        settings.IpcControlEnabled = IpcControlCheck.IsChecked == true;
        var gdbPortText = GdbPortBox.Text?.Trim();
        if (!int.TryParse(
                gdbPortText,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var gdbPort)
            || gdbPort < AppSettings.MinGdbStubPort
            || gdbPort > AppSettings.MaxGdbStubPort)
        {
            throw new FormatException(
                $"The GDB stub port must be between {AppSettings.MinGdbStubPort} "
                + $"and {AppSettings.MaxGdbStubPort}.");
        }

        settings.GdbStubEnabled = GdbStubCheck.IsChecked == true;
        settings.GdbStubPort = gdbPort;
        if (applySideEffects && _rotateIpcToken)
        {
            try
            {
                _ = IpcTokenStore.RotateToken();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new FormatException(
                    $"The IPC control token could not be rotated: {exception.Message}",
                    exception);
            }
        }
        if (_clearRetroAchievementsToken)
        {
            settings.RetroAchievementsToken = string.Empty;
        }
        var autoSaveMinutesText = AutoSaveIntervalBox.Text?.Trim();
        if (string.IsNullOrEmpty(autoSaveMinutesText))
        {
            settings.AutoSaveIntervalSeconds = AppSettings.DefaultAutoSaveIntervalSeconds;
        }
        else if (!int.TryParse(
                     autoSaveMinutesText,
                     NumberStyles.Integer,
                     CultureInfo.InvariantCulture,
                     out var autoSaveMinutes)
                 || autoSaveMinutes < AppSettings.MinAutoSaveIntervalSeconds / 60
                 || autoSaveMinutes > AppSettings.MaxAutoSaveIntervalSeconds / 60)
        {
            throw new FormatException(
                $"The autosave interval must be between {AppSettings.MinAutoSaveIntervalSeconds / 60} "
                + $"and {AppSettings.MaxAutoSaveIntervalSeconds / 60} minutes.");
        }
        else
        {
            settings.AutoSaveIntervalSeconds = autoSaveMinutes * 60;
        }

        var rewindSecondsText = RewindSecondsBox.Text?.Trim();
        if (string.IsNullOrEmpty(rewindSecondsText))
        {
            settings.RewindSeconds = 60;
        }
        else if (!int.TryParse(
                     rewindSecondsText,
                     NumberStyles.Integer,
                     CultureInfo.InvariantCulture,
                     out var rewindSeconds)
                 || rewindSeconds is < RewindOptions.MinSeconds or > RewindOptions.MaxSeconds)
        {
            throw new FormatException(
                $"The rewind history must be between {RewindOptions.MinSeconds} and {RewindOptions.MaxSeconds} seconds.");
        }
        else
        {
            settings.RewindSeconds = rewindSeconds;
        }

        var fastForwardText = FastForwardBox.Text?.Trim();
        if (string.IsNullOrEmpty(fastForwardText))
        {
            settings.FastForwardMultiplier = 4;
        }
        else if (!int.TryParse(
                     fastForwardText,
                     NumberStyles.Integer,
                     CultureInfo.InvariantCulture,
                     out var fastForwardMultiplier)
                 || fastForwardMultiplier is < 2 or > 10)
        {
            throw new FormatException("The fast-forward multiplier must be between 2 and 10.");
        }
        else
        {
            settings.FastForwardMultiplier = fastForwardMultiplier;
        }

        settings.Region = RegionCombo.SelectedItem is RegionOption regionOption
            ? regionOption.Value
            : VideoRegion.Ntsc;
        settings.AutoRegion = AutoRegionCheck.IsChecked == true;
        settings.PointerPort = PointerPortCombo.SelectedItem is PointerPortOption pointerPort
            ? pointerPort.Value
            : 0;
        settings.HideLightgunCrosshair = HideLightgunCrosshairCheck.IsChecked == true;
        settings.PointerScale = ParsePointerNumber(
            PointerScaleBox.Text,
            "pointer scale",
            0.5,
            2.0);
        settings.PointerOffsetX = (int)ParsePointerNumber(
            PointerOffsetXBox.Text,
            "pointer X offset",
            -160,
            160);
        settings.PointerOffsetY = (int)ParsePointerNumber(
            PointerOffsetYBox.Text,
            "pointer Y offset",
            -120,
            120);
        if (!string.IsNullOrWhiteSpace(_gameId))
        {
            settings.SetRegionOverride(
                _gameId,
                RegionOverrideCombo.SelectedItem is RegionOverrideOption { Value: { } region }
                    ? region
                    : null);
        }
        EmulationProfile selectedProfile = ProfileCombo.SelectedItem is ProfileOption profileOption
            ? profileOption.Value
            : EmulationProfile.Custom;
        if (!double.TryParse(
                CpuClockBox.Text?.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var cpuClockMultiplier)
            || !double.IsFinite(cpuClockMultiplier)
            || cpuClockMultiplier < 0.5
            || cpuClockMultiplier > 4.0)
        {
            throw new FormatException("The CPU clock multiplier must be between 0.5 and 4.0.");
        }

        settings.CpuClockMultiplier = cpuClockMultiplier;
        settings.Profile = selectedProfile != EmulationProfile.Custom
            && settings.DetectProfile() == selectedProfile
                ? selectedProfile
                : EmulationProfile.Custom;
        settings.RandomSeed = ParseRandomSeedText(RandomSeedBox.Text);
        settings.OperaDipir = OperaDipirCheck.IsChecked == true;
        settings.OperaSoftReset = OperaSoftResetCheck.IsChecked == true;
        settings.SwiHle = SwiHleCheck.IsChecked == true;

        settings.SaveDirectory = SaveDirectoryBox.Text?.Trim() ?? string.Empty;
        settings.ScreenshotDirectory = ScreenshotDirectoryBox.Text?.Trim() ?? string.Empty;
        settings.CoverDirectory = CoverDirectoryBox.Text?.Trim() ?? string.Empty;
        settings.UseOnlineCovers = UseOnlineCoversCheck.IsChecked == true;
        settings.AutoDownloadCovers = AutoDownloadCoversCheck.IsChecked == true;
        settings.CoverCatalogUrl = CoverDefaults.NormalizeCatalogUrl(CoverCatalogUrlBox.Text);
        settings.CoverFuzzyMatching = CoverFuzzyMatchingCheck.IsChecked == true;
        settings.CoverAnnotationStripping = CoverAnnotationStrippingCheck.IsChecked == true;
        settings.CoverFuzzyThreshold = CoverDefaults.ClampFuzzyThreshold(CoverFuzzyThresholdSlider.Value);
        settings.CheatsDirectory = CheatsDirectoryBox.Text?.Trim() ?? string.Empty;
        settings.LibraryMetadataPath = LibraryMetadataPathBox.Text?.Trim() ?? string.Empty;
        settings.DiscDatPath = DiscDatPathBox.Text?.Trim() ?? string.Empty;
        var odeRoot = OdeRootBox.Text?.Trim() ?? string.Empty;
        if (odeRoot.Length > 0 && !Directory.Exists(odeRoot))
        {
            throw new FormatException("The ODE virtual disc root folder does not exist.");
        }

        settings.OdeRoot = odeRoot;
        settings.ShowDuplicateLibraryEntries = ShowDuplicateLibraryEntriesCheck.IsChecked == true;
        settings.LibraryFolders.Clear();
        foreach (var folder in _libraryFolders)
        {
            settings.LibraryFolders.Add(folder);
        }
        settings.BiosFolder = BiosFolderBox.Text?.Trim() ?? string.Empty;
        settings.BiosPath = BiosPathBox.Text?.Trim() ?? string.Empty;
        settings.Bios2Path = Bios2PathBox.Text?.Trim() ?? string.Empty;
        settings.AutoBios = AutoBiosCheck.IsChecked == true;
        settings.AllowUnsignedDiscs = AllowUnsignedDiscsCheck.IsChecked == true;

        if (!string.IsNullOrWhiteSpace(_gameId))
        {
            settings.SetBiosOverride(
                _gameId,
                BiosOverrideCombo.SelectedItem is BiosOverrideOption { Md5: { } biosMd5 } ? biosMd5 : null);
            settings.SetFilterOverride(
                _gameId,
                FilterOverrideCombo.SelectedItem is VideoFilter filterOverride ? filterOverride : null);

            var text = FixModeBox.Text?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                settings.SetFixModeOverride(_gameId, null);
            }
            else if (TryParseFixMode(text, out FixMode mode))
            {
                settings.SetFixModeOverride(_gameId, mode);
            }
            else
            {
                throw new FormatException("The fix-mode override must be a hexadecimal mask such as 0x20.");
            }

            settings.SetGameProfile(_gameId, _gameProfile?.Clone());
        }
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(LibraryFolderBox.Text))
        {
            AddLibraryFoldersFromBox();
            if (!string.IsNullOrWhiteSpace(LibraryFolderBox.Text))
            {
                return;
            }
        }

        try
        {
            ApplyTo(new AppSettings(), applySideEffects: false);
        }
        catch (FormatException exception)
        {
            _logger.Debug(exception, "Settings validation failed.");
            ValidationText.Text = exception.Message;
            return;
        }

        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private void OnClearToken(object? sender, RoutedEventArgs e)
    {
        _clearRetroAchievementsToken = true;
        ClearTokenButton.IsEnabled = false;
        PrivacyStatusText.Text = "The saved token will be cleared when you choose OK.";
    }

    private void OnIpcEnabledChanged(object? sender, RoutedEventArgs e)
    {
        UpdateIpcStatus(IpcControlCheck.IsChecked == true);
    }

    private void UpdateIpcStatus(bool enabled)
    {
        if (IpcStatusText is null)
        {
            return;
        }

        IpcStatusText.Text = enabled
            ? Localizer.Translate("ui.ipc_enabled_hint")
            : Localizer.Translate("ui.ipc_disabled_hint");
    }

    private void OnRotateIpcToken(object? sender, RoutedEventArgs e)
    {
        _rotateIpcToken = true;
        IpcStatusText.Text = Localizer.Translate("ui.ipc_rotate_pending");
    }

    private void UpdatePrivacyPayloadPreview()
    {
        if (PrivacyPayloadPreviewBox is null)
        {
            return;
        }

        try
        {
            string bugReport = BugReportFormatter.CreatePreviewJson("Desktop");
            string statistics = ApplicationStatsClient.CreatePreviewJson();
            PrivacyPayloadPreviewBox.Text =
                "// Example payloads generated from this build and machine."
                + Environment.NewLine
                + "// Real bug reports include the triggering warning/error and its exception."
                + Environment.NewLine
                + "// Bug report: POST /bugreport/api/send-bug-report"
                + Environment.NewLine
                + bugReport
                + Environment.NewLine
                + Environment.NewLine
                + "// Launch statistics: POST /ApplicationStats/stats"
                + Environment.NewLine
                + statistics;
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or NotSupportedException
            or System.Text.Json.JsonException)
        {
            // Never log this at warning level: a warning would itself become a bug report.
            _logger.Debug(exception, "The privacy payload preview could not be generated.");
            PrivacyPayloadPreviewBox.Text = "The payload preview could not be generated.";
        }
    }

    private void RefreshLibraryFoldersList()
    {
        LibraryFoldersList.ItemsSource = null;
        LibraryFoldersList.ItemsSource = _libraryFolders.ToArray();
    }

    private void OnAddLibraryFolderClick(object? sender, RoutedEventArgs e)
    {
        AddLibraryFoldersFromBox();
    }

    private void OnLibraryFolderKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        AddLibraryFoldersFromBox();
        e.Handled = true;
    }

    private void OnRemoveLibraryFolderClick(object? sender, RoutedEventArgs e)
    {
        if (LibraryFoldersList.SelectedItem is not string selected)
        {
            ValidationText.Text = "Select a game folder to remove.";
            return;
        }

        _libraryFolders.RemoveAll(folder =>
            string.Equals(folder, selected, StringComparison.OrdinalIgnoreCase));
        RefreshLibraryFoldersList();
        ValidationText.Text = "Game folder removed.";
    }

    private void OnBrowseLibraryFolderAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseLibraryFolderAsync, "selecting a game folder");
    }

    private async Task BrowseLibraryFolderAsync()
    {
        var start = _libraryFolders.Count > 0 ? _libraryFolders[0] : LibraryFolderBox.Text;
        var path = await PickFolderAsync("Add a game folder", start).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        LibraryFolderBox.Text = path;
        AddLibraryFoldersFromBox();
    }

    private void AddLibraryFoldersFromBox()
    {
        var text = LibraryFolderBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            ValidationText.Text = "Enter a folder path before adding it.";
            return;
        }

        var invalid = new List<string>();
        var added = 0;
        foreach (var candidate in text.Split(
                     [';', '\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var normalized = Path.TrimEndingDirectorySeparator(
                    Path.GetFullPath(candidate.Trim().Trim('"')));
                if (!Directory.Exists(normalized))
                {
                    invalid.Add(candidate);
                    continue;
                }

                if (_libraryFolders.Exists(folder =>
                        string.Equals(folder, normalized, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                _libraryFolders.Add(normalized);
                added++;
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                _logger.Debug(exception, "Game folder {Folder} could not be resolved.", candidate);
                invalid.Add(candidate);
            }
        }

        if (added > 0)
        {
            LibraryFolderBox.Text = string.Empty;
            RefreshLibraryFoldersList();
            ValidationText.Text = added == 1 ? "Game folder added." : $"{added} game folders added.";
        }

        if (invalid.Count > 0)
        {
            ValidationText.Text = $"Folder not found: {string.Join(", ", invalid)}";
        }
    }

    private void OnBrowseSaveDirectoryAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseSaveDirectoryAsync, "selecting the save-state directory");
    }

    private async Task BrowseSaveDirectoryAsync()
    {
        var path = await PickFolderAsync("Select the save-state directory", SaveDirectoryBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            SaveDirectoryBox.Text = path;
        }
    }

    private void OnBrowseScreenshotDirectoryAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseScreenshotDirectoryAsync, "selecting the screenshot directory");
    }

    private async Task BrowseScreenshotDirectoryAsync()
    {
        var path = await PickFolderAsync("Select the screenshot directory", ScreenshotDirectoryBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            ScreenshotDirectoryBox.Text = path;
        }
    }

    private void OnBrowseCoverDirectoryAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseCoverDirectoryAsync, "selecting the cover-art directory");
    }

    private async Task BrowseCoverDirectoryAsync()
    {
        var path = await PickFolderAsync("Select the game cover directory", CoverDirectoryBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            CoverDirectoryBox.Text = path;
        }
    }

    private void OnCoverFuzzyThresholdChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateCoverFuzzyThresholdText();
    }

    private void OnResetCoverCatalogUrl(object? sender, RoutedEventArgs e)
    {
        CoverCatalogUrlBox.Text = CoverDefaults.CatalogUrl;
        _coverCacheClearPending = false;
        ClearCoverCacheButton.Content = "Clear cache";
        UpdateCoverCacheStatus();
    }

    private void OnRefreshCoverCatalogAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(RefreshCoverCatalogAsync, "refreshing the cover catalog");
    }

    private async Task RefreshCoverCatalogAsync()
    {
        if (_coverBusy)
        {
            return;
        }

        _coverBusy = true;
        RefreshCoverCatalogButton.IsEnabled = false;
        DownloadAllCoversButton.IsEnabled = false;
        CoverDownloadProgressBar.IsVisible = false;
        try
        {
            using CoverService service = CreateCoverServiceFromControls();
            CoverCacheStatusText.Text = "Refreshing cover catalog...";
            CoverCatalogRefreshResult result = await service
                .RefreshCatalogAsync(force: true)
                .ConfigureAwait(true);
            CoverCacheStatusText.Text = result.Success
                ? $"Catalog {result.PackVersion}: {result.CoverCount} covers. {DescribeCache(service.GetCacheStats(), service.Store.RootDirectory)}"
                : $"Cover catalog unavailable: {result.Error}";
            if (result.Success)
            {
                CoversChanged = true;
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException)
        {
            _logger.Debug(exception, "Cover catalog refresh failed.");
            CoverCacheStatusText.Text = $"Cover catalog failed: {exception.Message}";
        }
        catch (Exception exception)
        {
            _logger.Debug(exception, "Cover catalog refresh failed unexpectedly.");
            CoverCacheStatusText.Text = $"Cover catalog failed unexpectedly: {exception.Message}";
        }
        finally
        {
            _coverBusy = false;
            RefreshCoverCatalogButton.IsEnabled = true;
            DownloadAllCoversButton.IsEnabled = true;
        }
    }

    private void OnDownloadAllCoversAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(DownloadAllCoversAsync, "downloading cover art");
    }

    private async Task DownloadAllCoversAsync()
    {
        if (_coverBusy)
        {
            return;
        }

        _coverBusy = true;
        RefreshCoverCatalogButton.IsEnabled = false;
        DownloadAllCoversButton.IsEnabled = false;
        ClearCoverCacheButton.IsEnabled = false;
        CoverDownloadProgressBar.IsVisible = true;
        CoverDownloadProgressBar.Value = 0;
        try
        {
            using CoverService service = CreateCoverServiceFromControls();
            var progress = new Progress<CoverDownloadProgress>(value =>
            {
                CoverDownloadProgressBar.Value = value.Total == 0
                    ? 0
                    : 100.0 * value.Completed / value.Total;
                CoverCacheStatusText.Text = value.Total == 0
                    ? $"Downloading covers... {FormatBytes(value.Bytes)}"
                    : $"Downloading covers... {value.Completed}/{value.Total} ({value.CurrentName})";
            });
            CoverDownloadResult result = await service
                .DownloadAllAsync(progress)
                .ConfigureAwait(true);
            if (service.Index is null)
            {
                CoverCacheStatusText.Text = "Cover catalog unavailable; no covers were downloaded.";
                return;
            }

            CoverCacheStatusText.Text = result.Failed == 0
                ? $"Downloaded {result.Downloaded}, cached {result.Skipped}. {DescribeCache(service.GetCacheStats(), service.Store.RootDirectory)}"
                : $"Downloaded {result.Downloaded}, cached {result.Skipped}, failed {result.Failed}. {DescribeCache(service.GetCacheStats(), service.Store.RootDirectory)}";
            CoversChanged = true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException)
        {
            _logger.Debug(exception, "Cover download failed.");
            CoverCacheStatusText.Text = $"Cover download failed: {exception.Message}";
        }
        catch (Exception exception)
        {
            _logger.Debug(exception, "Cover download failed unexpectedly.");
            CoverCacheStatusText.Text = $"Cover download failed unexpectedly: {exception.Message}";
        }
        finally
        {
            _coverBusy = false;
            RefreshCoverCatalogButton.IsEnabled = true;
            DownloadAllCoversButton.IsEnabled = true;
            ClearCoverCacheButton.IsEnabled = true;
            CoverDownloadProgressBar.IsVisible = false;
        }
    }

    private void OnClearCoverCacheAsync(object? sender, RoutedEventArgs e)
    {
        if (!_coverCacheClearPending)
        {
            _coverCacheClearPending = true;
            ClearCoverCacheButton.Content = "Confirm clear";
            CoverCacheStatusText.Text = "Click Clear cache again to delete the online catalog and downloaded covers.";
            return;
        }

        _coverCacheClearPending = false;
        ClearCoverCacheButton.Content = "Clear cache";
        var store = new CoverStore();
        store.Clear();
        CoversChanged = true;
        UpdateCoverCacheStatus();
    }

    private CoverService CreateCoverServiceFromControls()
    {
        var settings = new AppSettings
        {
            UseOnlineCovers = UseOnlineCoversCheck.IsChecked == true,
            AutoDownloadCovers = AutoDownloadCoversCheck.IsChecked == true,
            CoverCatalogUrl = CoverCatalogUrlBox.Text ?? string.Empty,
            CoverFuzzyMatching = CoverFuzzyMatchingCheck.IsChecked == true,
            CoverAnnotationStripping = CoverAnnotationStrippingCheck.IsChecked == true,
            CoverFuzzyThreshold = CoverFuzzyThresholdSlider.Value,
            CoverDirectory = CoverDirectoryBox.Text ?? string.Empty,
        };
        return new CoverService(CoverServiceOptions.FromSettings(settings));
    }

    private void UpdateCoverFuzzyThresholdText()
    {
        CoverFuzzyThresholdText.Text = CoverFuzzyThresholdSlider.Value.ToString("P0", CultureInfo.InvariantCulture);
    }

    private void UpdateCoverCacheStatus()
    {
        var store = new CoverStore();
        CoverCacheStats stats = store.GetStats();
        if (store.TryLoadCatalog(out var json, out _))
        {
            CoverCatalogLoadResult loaded = CoverCatalogLoader.LoadJson(json);
            if (loaded.Success)
            {
                CoverCacheStatusText.Text =
                    $"Catalog {loaded.Catalog!.PackVersion}: {loaded.Catalog.Covers.Count} covers. "
                    + DescribeCache(stats, store.RootDirectory);
                return;
            }
        }

        CoverCacheStatusText.Text = stats.ImageCount == 0
            ? "No cover catalog cached. Click Refresh catalog to download it."
            : $"Covers cached: {DescribeCache(stats, store.RootDirectory)}";
    }

    private static string DescribeCache(CoverCacheStats stats, string directory)
    {
        return $"Cache: {stats.ImageCount} images, {FormatBytes(stats.Bytes)}"
               + (stats.PackPresent ? ", bulk pack present." : ".")
               + $" Folder: {directory}";
    }

    private static string FormatBytes(long bytes)
    {
        return bytes >= 1024 * 1024
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.0} MB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.0} KB");
    }

    private void OnBrowseCheatsDirectoryAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseCheatsDirectoryAsync, "selecting the cheat directory");
    }

    private async Task BrowseCheatsDirectoryAsync()
    {
        var path = await PickFolderAsync("Select the cheat directory", CheatsDirectoryBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            CheatsDirectoryBox.Text = path;
        }
    }

    private void OnBrowseLibraryMetadataAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseLibraryMetadataAsync, "selecting the library metadata file");
    }

    private void OnBrowseDiscDatAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseDiscDatAsync, "selecting the disc DAT file");
    }

    private async Task BrowseDiscDatAsync()
    {
        var path = await PickFileAsync(
            "Select a Redump/No-Intro DAT",
            DiscDatPathBox.Text,
            "DAT or XML",
            ["*.dat", "*.xml"]).ConfigureAwait(true);
        if (path is not null)
        {
            DiscDatPathBox.Text = path;
        }
    }

    private void OnBrowseOdeRootAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseOdeRootAsync, "selecting the ODE virtual disc root");
    }

    private async Task BrowseOdeRootAsync()
    {
        var path = await PickFolderAsync(
            "Select the ODE virtual disc root",
            OdeRootBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            OdeRootBox.Text = path;
        }
    }

    private async Task BrowseLibraryMetadataAsync()
    {
        var path = await PickFileAsync(
            "Select the library metadata file",
            LibraryMetadataPathBox.Text,
            "Library metadata",
            ["*.json"]).ConfigureAwait(true);
        if (path is not null)
        {
            LibraryMetadataPathBox.Text = path;
        }
    }

    private async Task<string?> PickFolderAsync(string title, string? current)
    {
        var options = new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        };
        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
        {
            IStorageFolder? start = await StorageProvider.TryGetFolderFromPathAsync(current).ConfigureAwait(true);
            if (start is not null)
            {
                options.SuggestedStartLocation = start;
            }
        }

        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(options).ConfigureAwait(true);
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private void PopulateInputDevices(AppSettings settings, string? gameId)
    {
        ComboBox[] combos =
        [
            InputDevice1Combo,
            InputDevice2Combo,
            InputDevice3Combo,
            InputDevice4Combo,
            InputDevice5Combo,
            InputDevice6Combo,
            InputDevice7Combo,
            InputDevice8Combo,
        ];
        IReadOnlyList<string>? perGame = settings.GetInputDeviceOverride(gameId);
        IReadOnlyList<string> devices = perGame is { Count: > 0 } ? perGame : [.. settings.InputDevices];
        for (var i = 0; i < combos.Length; i++)
        {
            combos[i].ItemsSource = _inputDeviceOptions;
            string deviceName = i < devices.Count ? devices[i] : nameof(InputDeviceType.Joypad);
            InputDeviceType device = Enum.TryParse(deviceName, ignoreCase: true, out InputDeviceType parsed)
                ? parsed
                : InputDeviceType.Joypad;
            combos[i].SelectedItem = _inputDeviceOptions.FirstOrDefault(option => option.Value == device)
                ?? _inputDeviceOptions[0];
        }

        ActiveInputDevicesCombo.ItemsSource = _activeDeviceOptions;
        ActiveInputDevicesCombo.SelectedItem = _activeDeviceOptions.FirstOrDefault(
                option => option.Value == settings.ActiveInputDevices)
            ?? _activeDeviceOptions[0];
        PerGameInputCheck.IsChecked = perGame is not null;
        PerGameInputCheck.IsEnabled = !string.IsNullOrWhiteSpace(gameId);
    }

    private void SaveInputDevices(AppSettings settings)
    {
        ComboBox[] combos =
        [
            InputDevice1Combo,
            InputDevice2Combo,
            InputDevice3Combo,
            InputDevice4Combo,
            InputDevice5Combo,
            InputDevice6Combo,
            InputDevice7Combo,
            InputDevice8Combo,
        ];
        var devices = new string[combos.Length];
        for (var i = 0; i < combos.Length; i++)
        {
            devices[i] = (combos[i].SelectedItem is InputDeviceOption option
                    ? option.Value
                    : InputDeviceType.Joypad)
                .ToString();
        }

        settings.ActiveInputDevices = ActiveInputDevicesCombo.SelectedItem is ActiveDevicesOption active
            ? active.Value
            : null;
        if (!string.IsNullOrWhiteSpace(_gameId) && PerGameInputCheck.IsChecked == true)
        {
            settings.SetInputDeviceOverride(_gameId, devices);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(_gameId))
            {
                settings.SetInputDeviceOverride(_gameId, null);
            }

            for (var i = 0; i < devices.Length; i++)
            {
                settings.SetInputDevice(
                    i,
                    Enum.TryParse(devices[i], ignoreCase: true, out InputDeviceType device)
                        ? device
                        : InputDeviceType.Joypad);
            }
        }
    }

    private void PopulateBiosOverrides(string? folder, string? selectedMd5)
    {
        var options = new List<BiosOverrideOption>
        {
            new(null, "Automatic (region-based)"),
        };

        BiosLibrary? library = TryScanBiosFolder(folder);
        if (library is not null)
        {
            foreach (BiosProfile profile in library.Primaries)
            {
                options.Add(new BiosOverrideOption(
                    profile.Md5,
                    $"{profile.Name} [{profile.Md5[..8]}] - {profile.RegionLabel}"));
            }
        }

        if (!string.IsNullOrWhiteSpace(selectedMd5)
            && options.All(option => !string.Equals(option.Md5, selectedMd5, StringComparison.OrdinalIgnoreCase)))
        {
            options.Add(new BiosOverrideOption(
                selectedMd5,
                $"Missing BIOS {selectedMd5[..Math.Min(8, selectedMd5.Length)]}"));
        }

        BiosOverrideCombo.ItemsSource = options;
        BiosOverrideCombo.SelectedItem = options.FirstOrDefault(
            option => string.Equals(option.Md5, selectedMd5, StringComparison.OrdinalIgnoreCase))
            ?? options[0];
    }

    private static BiosLibrary? TryScanBiosFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return null;
        }

        try
        {
            return BiosLibrary.Scan(folder);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Program.Logger.Debug(exception, "BIOS folder scan failed in the settings dialog.");
            return null;
        }
    }

    private void OnBrowseBiosFolderAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseBiosFolderAsync, "selecting the BIOS folder");
    }

    private async Task BrowseBiosFolderAsync()
    {
        var path = await PickFolderAsync("Select the BIOS folder", BiosFolderBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            BiosFolderBox.Text = path;
            PopulateBiosOverrides(
                path,
                (BiosOverrideCombo.SelectedItem as BiosOverrideOption)?.Md5);
        }
    }

    private void OnBrowseBiosPathAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseBiosPathAsync, "selecting the primary BIOS");
    }

    private async Task BrowseBiosPathAsync()
    {
        var path = await PickFileAsync("Select the primary 3DO BIOS", BiosPathBox.Text).ConfigureAwait(true);
        if (path is not null)
        {
            BiosPathBox.Text = path;
        }
    }

    private void OnBrowseBios2PathAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseBios2PathAsync, "selecting the BIOS2/font ROM");
    }

    private async Task BrowseBios2PathAsync()
    {
        var path = await PickFileAsync("Select the optional BIOS2 or Kanji font ROM", Bios2PathBox.Text)
            .ConfigureAwait(true);
        if (path is not null)
        {
            Bios2PathBox.Text = path;
        }
    }

    private void OnScanBiosAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ScanBiosAsync, "scanning the BIOS folder");
    }

    private async Task ScanBiosAsync()
    {
        var folder = BiosFolderBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(folder) && !string.IsNullOrWhiteSpace(BiosPathBox.Text))
        {
            folder = Path.GetDirectoryName(Path.GetFullPath(BiosPathBox.Text));
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            BiosScanText.Text = "Set a BIOS folder or primary BIOS first.";
            return;
        }

        try
        {
            ScanBiosButton.IsEnabled = false;
            BiosLibrary library = await Task.Run(() => BiosLibrary.Scan(folder)).ConfigureAwait(true);
            var errors = library.Errors.Count == 0
                ? string.Empty
                : $" First error: {library.Errors[0]}";
            BiosScanText.Text =
                $"{library.Primaries.Count} primary, {library.Secondaries.Count} secondary, "
                + $"{library.Errors.Count} error(s).{errors}";
            PopulateBiosOverrides(
                folder,
                (BiosOverrideCombo.SelectedItem as BiosOverrideOption)?.Md5);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            _logger.Debug(exception, "BIOS scan failed in the settings dialog.");
            BiosScanText.Text = $"Scan failed: {exception.Message}";
        }
        finally
        {
            ScanBiosButton.IsEnabled = true;
        }
    }

    private async Task<string?> PickFileAsync(
        string title,
        string? current,
        string description = "BIOS ROM",
        string[]? patterns = null)
    {
        var options = new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(description) { Patterns = patterns ?? ["*.bin", "*.rom"] }],
        };
        if (!string.IsNullOrWhiteSpace(current))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(current));
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            {
                IStorageFolder? start = await StorageProvider.TryGetFolderFromPathAsync(directory).ConfigureAwait(true);
                if (start is not null)
                {
                    options.SuggestedStartLocation = start;
                }
            }
        }

        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(options).ConfigureAwait(true);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private static uint? ParseRandomSeedText(string? text)
    {
        var seedText = text?.Trim();
        if (string.IsNullOrEmpty(seedText))
        {
            return null;
        }

        var seedValue = seedText.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? seedText[2..]
            : seedText;
        if (!uint.TryParse(seedValue, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var seed))
        {
            throw new FormatException("The random seed must be a 32-bit hexadecimal value such as 0x1234, or blank.");
        }

        return seed;
    }

    private static bool TryParseFixMode(string text, out FixMode mode)
    {
        var value = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        if (uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bits))
        {
            mode = (FixMode)bits;
            return true;
        }

        mode = FixMode.None;
        return false;
    }

    private void PopulateFullscreenMonitors(int selectedIndex)
    {
        var options = new List<MonitorOption> { new(-1, "Primary monitor") };
        var index = 0;
        foreach (Screen screen in Screens.All)
        {
            options.Add(new MonitorOption(
                index,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{index + 1}: {screen.Bounds.Width}x{screen.Bounds.Height}")));
            index++;
        }

        FullscreenMonitorCombo.ItemsSource = options;
        FullscreenMonitorCombo.SelectedItem = options.FirstOrDefault(option => option.Index == selectedIndex)
            ?? options[0];
    }

    private sealed record MonitorOption(int Index, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record LanguageOption(string Code, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record ThemeOption(UiTheme Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record UiScaleOption(int Percent)
    {
        public override string ToString()
        {
            return $"{Percent}%";
        }
    }

    private sealed record RendererOption(VideoRendererKind Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record ResolutionOption(OutputResolution Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record AspectOption(AspectMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record FrameSkipOption(FrameSkipMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record ScreenshotFormatOption(ScreenshotFormat Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record DeinterlaceOption(DeinterlaceMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private static T[] AddCustomOption<T>(
        IReadOnlyList<T> options,
        Func<T, bool> exists,
        Func<T> create)
    {
        return options.Any(exists) ? [.. options] : [.. options, create()];
    }

    private static string FormatBitrate(int bitrateKbps)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{bitrateKbps} kb/s (custom)");
    }

    private static string FormatFrameRate(int framesPerSecond)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{framesPerSecond} fps (custom)");
    }

    private sealed record RecordingBackendOption(VideoRecordingBackend Value, string Label)
    {
        /// <inheritdoc />
        public override string ToString() => Label;
    }

    private sealed record RecordingQualityOption(VideoRecordingQuality Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record RecordingCodecOption(VideoRecordingCodec Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record RecordingBitrateOption(int Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record RecordingResolutionOption(VideoRecordingResolution Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record RecordingFrameRateOption(int Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record DisplayRefreshRateOption(int Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record AudioDeviceOption(string? Name, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ConfigProfileOption(string? Name, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record PointerPortOption(int Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record RegionOverrideOption(VideoRegion? Value, string Label)
    {
        public override string ToString() => Label;
    }

    private static double ParsePointerNumber(string? text, string label, double minimum, double maximum)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return label.Contains("scale", StringComparison.Ordinal) ? 1.0 : 0.0;
        }

        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value)
            || value < minimum
            || value > maximum)
        {
            throw new FormatException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The {label} must be between {minimum} and {maximum}."));
        }

        return value;
    }

    private void OnPointerResetClick(object? sender, RoutedEventArgs e)
    {
        PointerScaleBox.Text = "1.00";
        PointerOffsetXBox.Text = "0";
        PointerOffsetYBox.Text = "0";
    }

    private void OnResetOverlayPosition(object? sender, RoutedEventArgs e)
    {
        _overlayPositionReset = true;
    }

    private sealed record RegionOption(VideoRegion Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ProfileOption(EmulationProfile Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record ArmTimingOption(ArmTimingMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record ClioTimerOption(ClioTimerMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record CelTimingOption(CelTimingMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record CdromTimingOption(CdromTimingMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record MemoryOption(MemoryConfiguration Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record CdSpeedOption(CdSpeed Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record ActiveDevicesOption(int? Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record InputDeviceOption(InputDeviceType Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record NvramStorageOption(NvramStorageMode Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record OsdPositionOption(OsdPosition Value, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }

    private sealed record BiosOverrideOption(string? Md5, string Label)
    {
        public override string ToString()
        {
            return Label;
        }
    }
}
