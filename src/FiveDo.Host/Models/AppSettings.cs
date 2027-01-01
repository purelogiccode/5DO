using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using FiveDo.Achievements.Models;
using FiveDo.Audio;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Host.M2;
using FiveDo.Host.Osd;
using FiveDo.Host.Rewind;
using FiveDo.Input;
using FiveDo.Storage;
using FiveDo.Video;

namespace FiveDo.Host;


/// <summary>
/// Persistent desktop settings: paths, presentation options, audio, and input bindings.
/// </summary>
/// <remarks>
/// Fresh settings use the optimized video/output defaults: OpenGL, match-window output,
/// sharp-bilinear filtering, vsync, integer scaling, and Auto presentation frame skip.
/// </remarks>
public sealed class AppSettings
{
    /// <summary>The settings schema version written by this build.</summary>
    /// <remarks>
    /// Version 2 adds the CD-DA mix volume and mute flag. Version 3 adds the presentation
    /// refresh rate. Version 4 adds the game-library card size. Version 5 adds the
    /// unsigned-disc/RSA-patch option. Version 6 adds the latency options (run-ahead,
    /// frame delay, adaptive sync, and audio sync). Version 7 adds the online cover
    /// catalog options. Version 8 adds the UI locale. Version 9 adds the audio channel
    /// swap. Version 10 runs the one-shot legacy input-device override migration and
    /// records the new default hotkeys. Version 11 adds the rolling autosave and startup
    /// resume options. Version 12 adds the performance-overlay graph, stage, position,
    /// opacity, and scale options, plus live pitch-preserving time stretching for
    /// fast-forward and slow motion. Version 13 adds the ODE virtual-disc root. Version 14
    /// adds the runtime game-patch directory, the MP4 encoder, bitrate, resolution, and
    /// frame-rate options, the GIF frame rate, and the opt-in local IPC control socket.
    /// Version 15 adds the safe per-game presentation and audio overrides. Version 16 adds
    /// per-device gamepad mapping profiles inside <c>Input.DeviceProfiles</c>. Version 17
    /// adds the opt-in loopback GDB stub switch and port. Version 18 adds the MP4 recording
    /// backend (<see cref="Mp4Backend"/>). Version 19 adds the persisted library view mode
    /// (<see cref="LibraryViewMode"/>). Older files load with the documented defaults for
    /// new properties.
    /// </remarks>
    public const int CurrentVersion = 19;

    /// <summary>The smallest supported desktop interface scale, in percent.</summary>
    public const int MinUiScale = 100;

    /// <summary>The largest supported desktop interface scale, in percent.</summary>
    public const int MaxUiScale = 200;

    /// <summary>The smallest supported performance-overlay opacity.</summary>
    public const double MinOverlayOpacity = 0.2;

    /// <summary>The largest supported performance-overlay opacity.</summary>
    public const double MaxOverlayOpacity = 1.0;

    /// <summary>The smallest supported performance-overlay scale.</summary>
    public const double MinOverlayScale = 0.75;

    /// <summary>The largest supported performance-overlay scale.</summary>
    public const double MaxOverlayScale = 2.0;

    /// <summary>The largest absolute performance-overlay drag offset in device-independent pixels.</summary>
    public const double MaxOverlayOffset = 4000;

    /// <summary>
    /// Gets or sets the settings schema version. Zero or missing means a pre-versioned file
    /// that is migrated by <see cref="AppSettingsStore"/> on load.
    /// </summary>
    public int SettingsVersion { get; set; }

    /// <summary>Gets or sets a value indicating whether the first-run guide has been shown.</summary>
    public bool FirstRunCompleted { get; set; }

    /// <summary>
    /// Gets or sets the UI locale code, or <c>system</c> to use the host locale.
    /// </summary>
    /// <remarks>
    /// The locale only changes presentation strings. It never affects emulation, input,
    /// audio, save states, or frame hashes. <c>--locale</c> overrides this value for one
    /// desktop launch.
    /// </remarks>
    public string Language { get; set; } = "system";

    /// <summary>
    /// Gets or sets the desktop color theme. The theme only changes presentation colors;
    /// it never affects emulation, input, audio, save states, or frame hashes.
    /// </summary>
    public UiTheme UiTheme { get; set; } = UiTheme.Dark;

    /// <summary>
    /// Gets or sets the desktop interface scale in percent (100 through 200). The scale
    /// applies to the next launch and never affects emulation, input, audio, save states,
    /// or frame hashes.
    /// </summary>
    public int UiScale { get; set; } = MinUiScale;

    /// <summary>
    /// Gets or sets a value indicating whether the desktop shell checks GitHub for a newer
    /// release when it starts. The check sends only the public release request.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether warning-or-higher events may be
    /// submitted to the bug-report service.</summary>
    /// <remarks>
    /// The setting is read at startup. Automated smoke/probe runs always disable reports,
    /// and <c>FIVEDO_BUG_REPORTS=0</c> still overrides it.
    /// </remarks>
    public bool EnableBugReports { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the app sends the application
    /// id and version to the launch-statistics service.</summary>
    /// <remarks>
    /// The setting is read at startup. CI and automated probe runs always disable it, and
    /// <c>FIVEDO_STATS=0</c> still overrides it.
    /// </remarks>
    public bool EnableLaunchStatistics { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the desktop hosts the local IPC control
    /// socket that scripts, Stream Deck, and OBS can drive.
    /// </summary>
    /// <remarks>
    /// The socket is a Windows named pipe or a Unix domain socket scoped to the current
    /// data directory, and every request must present the token stored in
    /// <c>ipc/control.token</c>. It never opens a TCP port. The setting defaults to off.
    /// </remarks>
    public bool IpcControlEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the desktop hosts the opt-in local ARM60
    /// GDB remote stub while emulation is running.
    /// </summary>
    /// <remarks>
    /// The stub binds only to <c>127.0.0.1</c> and is meant for homebrew development with
    /// <c>gdb-multiarch</c>. It defaults to off. Enabling it makes the frame loop use the
    /// interpreter path so breakpoints cannot be skipped by JIT blocks.
    /// </remarks>
    public bool GdbStubEnabled { get; set; }

    /// <summary>Gets or sets the loopback TCP port used by the ARM60 GDB stub.</summary>
    public int GdbStubPort { get; set; } = DefaultGdbStubPort;

    /// <summary>Gets the default loopback TCP port for the ARM60 GDB stub.</summary>
    public const int DefaultGdbStubPort = 1234;

    /// <summary>Gets the smallest valid loopback TCP port for the GDB stub.</summary>
    public const int MinGdbStubPort = 1;

    /// <summary>Gets the largest valid loopback TCP port for the GDB stub.</summary>
    public const int MaxGdbStubPort = 65535;

    /// <summary>Gets or sets the last primary BIOS path.</summary>
    public string BiosPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional BIOS2/Kanji font path.</summary>
    public string Bios2Path { get; set; } = string.Empty;

    /// <summary>Gets or sets the folder scanned for automatic BIOS selection.</summary>
    public string BiosFolder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the shell chooses a region-appropriate BIOS
    /// from <see cref="BiosFolder"/> for each disc. The configured BIOS remains the fallback.
    /// </summary>
    public bool AutoBios { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the media RSA signature check is patched in
    /// memory so unsigned, homebrew, and arcade discs can boot. The BIOS file is never modified.
    /// </summary>
    /// <remarks>
    /// This is an explicit opt-in. A recognized No-RSA BIOS is preferred when available;
    /// otherwise a compatible retail image is patched with the documented two-site bypass.
    /// Save states record the effective BIOS MD5, so loading a state with a different
    /// patched/unpatched BIOS reports the usual BIOS-hash mismatch warning.
    /// </remarks>
    public bool AllowUnsignedDiscs { get; set; }

    /// <summary>Gets per-game BIOS overrides keyed by 4DO game ID. Values are BIOS MD5 hashes.</summary>
    [JsonIgnore]
    public IDictionary<string, string> BiosOverrides { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets or sets the optional email used to recognize a donation.</summary>
    public string DonationEmail { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether a donation was confirmed for <see cref="DonationEmail"/>.</summary>
    public bool HasDonated { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the last successful donation check.</summary>
    public DateTime? DonationLastCheckedUtc { get; set; }

    /// <summary>Gets or sets the last disc path.</summary>
    public string DiscPath { get; set; } = string.Empty;

    /// <summary>Gets recent disc paths, newest first.</summary>
    public IList<string> RecentDiscs { get; set; } = new List<string>();

    /// <summary>Gets or sets the save-state root directory. Each game uses a subdirectory named by its game ID.</summary>
    public string SaveDirectory { get; set; } = string.Empty;

    /// <summary>Gets or sets the screenshot directory.</summary>
    public string ScreenshotDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the directory containing cover art named after the disc files.
    /// Sibling images next to a disc still take precedence.
    /// </summary>
    public string CoverDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the online cover catalog may be used.
    /// </summary>
    public bool UseOnlineCovers { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether missing covers are downloaded automatically
    /// when a library is scanned.
    /// </summary>
    public bool AutoDownloadCovers { get; set; } = true;

    /// <summary>
    /// Gets or sets the online cover catalog URL. A base URL is accepted and normalized
    /// to <c>/catalog.json</c>.
    /// </summary>
    public string CoverCatalogUrl { get; set; } = CoverDefaults.CatalogUrl;

    /// <summary>
    /// Gets or sets a value indicating whether cover names use Jaro-Winkler fuzzy matching.
    /// </summary>
    public bool CoverFuzzyMatching { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether region, language, and version annotations
    /// are stripped before cover-name matching.
    /// </summary>
    public bool CoverAnnotationStripping { get; set; } = true;

    /// <summary>Gets or sets the Jaro-Winkler fuzzy-match threshold (0.70-0.95).</summary>
    public double CoverFuzzyThreshold { get; set; } = CoverDefaults.DefaultFuzzyThreshold;

    /// <summary>
    /// Gets or sets the directory containing per-game cheat files. An empty value uses
    /// <see cref="CheatStore.DefaultDirectory"/>.
    /// </summary>
    public string CheatsDirectory { get; set; } = string.Empty;

    /// <summary>Resolves the absolute directory that owns per-game cheat files.</summary>
    /// <returns>The configured directory, or the default cheat directory.</returns>
    public string ResolveCheatsDirectory()
    {
        return CheatStore.ResolveDirectory(CheatsDirectory);
    }

    /// <summary>
    /// Gets or sets the directory containing per-game patch documents. An empty value uses
    /// <see cref="GamePatchStore.DefaultDirectory"/>.
    /// </summary>
    public string PatchesDirectory { get; set; } = string.Empty;

    /// <summary>Resolves the absolute directory that owns per-game patch documents.</summary>
    /// <returns>The configured directory, or the default patch directory.</returns>
    public string ResolvePatchesDirectory()
    {
        return GamePatchStore.ResolveDirectory(PatchesDirectory);
    }

    /// <summary>Gets or sets the currently selected save slot number for the active game.</summary>
    public int SaveSlot { get; set; }

    /// <summary>Gets or sets the number of save slots exposed per game.</summary>
    public int SaveSlotCount { get; set; } = 10;

    /// <summary>
    /// Gets or sets a value indicating whether the desktop writes a rolling autosave on
    /// pause, on clean exit, and at <see cref="AutoSaveIntervalSeconds"/>.
    /// </summary>
    /// <remarks>
    /// Each game stores the autosave in its own directory and it never overwrites a
    /// numbered manual slot. Writing is suppressed in RetroAchievements hardcore mode.
    /// </remarks>
    public bool AutoSaveEnabled { get; set; } = true;

    /// <summary>Gets or sets the autosave interval in seconds (60-3600).</summary>
    public int AutoSaveIntervalSeconds { get; set; } = DefaultAutoSaveIntervalSeconds;

    /// <summary>Gets or sets a value indicating whether the desktop restores the newest
    /// valid autosave when it reopens the last disc at startup.</summary>
    /// <remarks>
    /// The current game's per-game autosave is restored; the restore is refused when it
    /// records a different disc or BIOS hash. Disabling this option leaves the autosave
    /// available through <c>Emulation &gt; Resume Autosave</c>.
    /// </remarks>
    public bool AutoResumeEnabled { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether opening a disc loads the newest
    /// manual save slot from the current game's per-game directory.</summary>
    /// <remarks>
    /// Opt-in and separate from <see cref="AutoResumeEnabled"/>. The load happens once
    /// when the disc opens, never while a session is already running, and never replaces
    /// a slot the user selects during play.
    /// </remarks>
    public bool AutoLoadLastManualSlot { get; set; }

    /// <summary>Gets the default autosave interval in seconds.</summary>
    public const int DefaultAutoSaveIntervalSeconds = 300;

    /// <summary>Gets the smallest configurable autosave interval in seconds.</summary>
    public const int MinAutoSaveIntervalSeconds = 60;

    /// <summary>Gets the largest configurable autosave interval in seconds.</summary>
    public const int MaxAutoSaveIntervalSeconds = 3600;

    /// <summary>Gets the autosave interval clamped to the supported range.</summary>
    /// <returns>The interval in seconds.</returns>
    public int ResolveAutoSaveIntervalSeconds()
    {
        return Math.Clamp(
            AutoSaveIntervalSeconds,
            MinAutoSaveIntervalSeconds,
            MaxAutoSaveIntervalSeconds);
    }

    /// <summary>Gets folders scanned by the game library.</summary>
    public IList<string> LibraryFolders { get; set; } = new List<string>();

    /// <summary>
    /// Gets or sets a value indicating whether the library lists every disc image instead of
    /// collapsing copies that share a 3DO game ID.
    /// </summary>
    public bool ShowDuplicateLibraryEntries { get; set; }

    /// <summary>Gets or sets the width in device-independent pixels of a game card in the grid library.</summary>
    public double LibraryCardSize { get; set; } = DefaultLibraryCardSize;

    /// <summary>Gets or sets the persisted layout for the desktop game library.</summary>
    public LibraryViewMode LibraryViewMode { get; set; } = LibraryViewMode.Grid;

    /// <summary>Gets the default width of a game card in the grid library.</summary>
    public const double DefaultLibraryCardSize = 176;

    /// <summary>Gets the smallest selectable width of a game card in the grid library.</summary>
    public const double MinLibraryCardSize = 128;

    /// <summary>Gets the largest selectable width of a game card in the grid library.</summary>
    public const double MaxLibraryCardSize = 384;

    /// <summary>
    /// Gets or sets the optional offline library metadata file. An empty value uses
    /// <see cref="LibraryMetadataStore.DefaultPath"/>.
    /// </summary>
    public string LibraryMetadataPath { get; set; } = string.Empty;

    /// <summary>Resolves the absolute library metadata path.</summary>
    /// <returns>The configured path, or the default metadata path.</returns>
    public string ResolveLibraryMetadataPath()
    {
        if (string.IsNullOrWhiteSpace(LibraryMetadataPath))
        {
            return LibraryMetadataStore.DefaultPath;
        }

        try
        {
            return Path.GetFullPath(LibraryMetadataPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return LibraryMetadataStore.DefaultPath;
        }
    }

    /// <summary>
    /// Gets or sets the optional Redump/No-Intro DAT used by the library disc-health
    /// check. An empty value disables the known-dump match.
    /// </summary>
    public string DiscDatPath { get; set; } = string.Empty;

    /// <summary>Resolves the absolute DAT path, or an empty string when none is configured.</summary>
    /// <returns>The configured path, or an empty string.</returns>
    public string ResolveDiscDatPath()
    {
        if (string.IsNullOrWhiteSpace(DiscDatPath))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFullPath(DiscDatPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Gets or sets the host folder exposed to ODE-aware homebrew as the virtual disc
    /// root. An empty value disables the ODE CD command set.
    /// </summary>
    /// <remarks>
    /// The guest never learns host paths: the ODE TOC lists file and directory names
    /// below this folder, and every guest file command is resolved and checked against
    /// it before the host file system is touched. Images are opened read-only; only
    /// guest-created files are written, and only inside the same tree.
    /// </remarks>
    public string OdeRoot { get; set; } = string.Empty;

    /// <summary>
    /// Resolves and validates the configured ODE virtual disc root.
    /// </summary>
    /// <param name="path">The absolute root path when one is configured and exists.</param>
    /// <returns>
    /// <see langword="true"/> when a usable root is configured; otherwise
    /// <see langword="false"/>.
    /// </returns>
    public bool TryResolveOdeRoot(out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(OdeRoot))
        {
            return false;
        }

        try
        {
            var resolved = Path.GetFullPath(OdeRoot.Trim());
            if (!Directory.Exists(resolved))
            {
                return false;
            }

            path = resolved;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException
            or IOException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Gets or sets a value indicating whether database fixes are applied automatically.</summary>
    public bool AutoGameFixes { get; set; } = true;

    /// <summary>Gets per-game fix-mode overrides keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, FixMode> FixModeOverrides { get; set; } = new Dictionary<string, FixMode>(StringComparer.Ordinal);

    /// <summary>Gets per-game filter overrides keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, VideoFilter> FilterOverrides { get; set; } = new Dictionary<string, VideoFilter>(StringComparer.Ordinal);

    /// <summary>Gets per-game video-region overrides keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, VideoRegion> RegionOverrides { get; set; } = new Dictionary<string, VideoRegion>(StringComparer.Ordinal);

    /// <summary>Gets per-game PBUS device overrides keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, IList<string>> InputDeviceOverrides { get; set; } =
        new Dictionary<string, IList<string>>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a value indicating whether known lightgun/trackball titles seed a
    /// per-game input-device override automatically.
    /// </summary>
    public bool AutoInputDevices { get; set; } = true;

    /// <summary>Gets per-game timing and CD-DA profiles keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, GameProfile> GameProfiles { get; set; } = new Dictionary<string, GameProfile>(StringComparer.Ordinal);

    /// <summary>Gets safe per-game presentation and audio overrides keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, GameSettingsOverride> GameOverrides { get; set; } = new Dictionary<string, GameSettingsOverride>(StringComparer.Ordinal);

    /// <summary>Gets per-game config-file recommendations keyed by normalized game ID.</summary>
    [JsonIgnore]
    internal IDictionary<string, GameTuningRecommendation?> GameConfigRecommendations { get; } =
        new Dictionary<string, GameTuningRecommendation?>(StringComparer.Ordinal);

    /// <summary>Gets per-game display titles loaded from config files, keyed by normalized game ID.</summary>
    [JsonIgnore]
    internal IDictionary<string, string> GameConfigTitles { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets game IDs that have a loaded or saved per-game config file.</summary>
    [JsonIgnore]
    internal HashSet<string> GameConfigFileIds { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets bundled seed markers loaded from per-game config files.</summary>
    [JsonIgnore]
    internal IDictionary<string, GameConfigSeedMarker> GameConfigSeedMarkers { get; } =
        new Dictionary<string, GameConfigSeedMarker>(StringComparer.Ordinal);

    /// <summary>Gets override keys explicitly cleared per game so seed updates do not restore them.</summary>
    [JsonIgnore]
    internal IDictionary<string, HashSet<string>> GameConfigClearedOverrides { get; } =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

    /// <summary>Gets the per-game config files last loaded or written by this settings instance.</summary>
    [JsonIgnore]
    internal IDictionary<string, GameConfigDocument> GameConfigBaselines { get; set; } =
        new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);

    /// <summary>Gets the directory that owns <see cref="GameConfigBaselines"/>.</summary>
    [JsonIgnore]
    internal string? GameConfigLoadedDirectory { get; set; }

    /// <summary>Gets per-game disc-patch profiles keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, DiscPatchProfile> DiscPatchProfiles { get; set; } =
        new Dictionary<string, DiscPatchProfile>(StringComparer.Ordinal);

    /// <summary>Gets or sets the presentation filter.</summary>
    public VideoFilter Filter { get; set; } = VideoFilter.SharpBilinear;

    /// <summary>Gets or sets the 480i/240p field handling mode.</summary>
    /// <remarks>
    /// Auto detects complementary fields and weaves them, Bob presents every field
    /// unchanged, Weave always combines two fields, and Blend averages them. This is a
    /// presentation option: emulated state, input, audio, and save states are unchanged.
    /// </remarks>
    public DeinterlaceMode Deinterlace { get; set; } = DeinterlaceMode.Auto;

    /// <summary>
    /// Gets or sets the presentation frame-skip policy. The default <see cref="FrameSkipMode.Auto"/>
    /// only skips presentation when the core loop cannot hold its deadline; emulation and
    /// audio keep running at full speed.
    /// </summary>
    public FrameSkipMode FrameSkip { get; set; } = FrameSkipMode.Auto;

    /// <summary>
    /// Gets or sets the number of pixels cropped from every edge before presentation and
    /// native screenshots. Zero shows the full frame.
    /// </summary>
    /// <remarks>
    /// Overscan is a presentation option: it hides the outer pixels but does not change
    /// emulated state, input, frame hashes, or save states.
    /// </remarks>
    public int OverscanPixels { get; set; }

    /// <summary>Gets or sets the left-edge crop in native pixels (0-32).</summary>
    /// <remarks>
    /// The four per-edge values take precedence over <see cref="OverscanPixels"/> when any
    /// of them is nonzero. <see cref="SetOverscan"/> clears the legacy uniform value.
    /// </remarks>
    public int OverscanLeft { get; set; }

    /// <summary>Gets or sets the top-edge crop in native pixels (0-32).</summary>
    public int OverscanTop { get; set; }

    /// <summary>Gets or sets the right-edge crop in native pixels (0-32).</summary>
    public int OverscanRight { get; set; }

    /// <summary>Gets or sets the bottom-edge crop in native pixels (0-32).</summary>
    public int OverscanBottom { get; set; }

    /// <summary>Gets or sets a value indicating whether blank borders are cropped automatically.</summary>
    /// <remarks>
    /// Auto-crop is presentation-only and limited to 25% per edge, matching 4DO. A manual
    /// crop (global or per-game) overrides it. The accepted crop uses a one-second
    /// hysteresis so a scene change does not resize the image immediately.
    /// </remarks>
    public bool AutoCrop { get; set; }

    /// <summary>Gets or sets the gray/void border drawn around the presented image (0-64 pixels).</summary>
    /// <remarks>
    /// The border is presentation-only. It is drawn outside the filtered image and does not
    /// change the emulated frame or native screenshots.
    /// </remarks>
    public int VideoBorderPixels { get; set; }

    /// <summary>Gets or sets the color of the void area and border.</summary>
    /// <remarks>
    /// Accepts <c>#RRGGBB</c> or <c>#AARRGGBB</c>. Invalid values fall back to
    /// <see cref="DefaultVoidAreaColor"/>.
    /// </remarks>
    public string VoidAreaColor { get; set; } = DefaultVoidAreaColor;

    /// <summary>
    /// Gets or sets the void-area pattern: <c>Solid</c>, <c>Checker</c>, <c>Grid</c>,
    /// <c>Scanline</c>, <c>FourDO</c>, <c>Bumps</c>, or <c>Metal</c>.
    /// </summary>
    public string VoidAreaPattern { get; set; } = DefaultVoidAreaPattern;

    /// <summary>Gets the default void-area color.</summary>
    public const string DefaultVoidAreaColor = "#FF101010";

    /// <summary>Gets the default void-area pattern.</summary>
    public const string DefaultVoidAreaPattern = nameof(VoidPattern.Solid);

    /// <summary>Gets the validated void-area pattern.</summary>
    /// <returns>The parsed pattern, or <see cref="VoidPattern.Solid"/> when the value is invalid.</returns>
    public VoidPattern ResolveVoidAreaPattern()
    {
        return Enum.TryParse(VoidAreaPattern, ignoreCase: true, out VoidPattern pattern)
            && Enum.IsDefined(pattern)
            ? pattern
            : VoidPattern.Solid;
    }

    /// <summary>
    /// Gets or sets the MP4 recording backend: <c>Ffmpeg</c> (CPU frames and external
    /// FFmpeg) or <c>Gpu</c> (Windows Direct3D 11 and a Media Foundation hardware H.264
    /// encoder, with fallback to FFmpeg).
    /// </summary>
    public string Mp4Backend { get; set; } = DefaultMp4Backend;

    /// <summary>Gets the default MP4 recording backend.</summary>
    public const string DefaultMp4Backend = nameof(VideoRecordingBackend.Ffmpeg);

    /// <summary>Gets the validated MP4 recording backend.</summary>
    /// <returns>The parsed backend, or <see cref="VideoRecordingBackend.Ffmpeg"/> when invalid.</returns>
    public VideoRecordingBackend ResolveMp4Backend()
    {
        return Enum.TryParse(Mp4Backend, ignoreCase: true, out VideoRecordingBackend backend)
            && Enum.IsDefined(backend)
            ? backend
            : VideoRecordingBackend.Ffmpeg;
    }

    /// <summary>Gets or sets the MP4 recording quality: <c>Low</c>, <c>Medium</c>, or <c>High</c>.</summary>
    public string Mp4Quality { get; set; } = DefaultMp4Quality;

    /// <summary>Gets the default MP4 recording quality.</summary>
    public const string DefaultMp4Quality = nameof(VideoRecordingQuality.Medium);

    /// <summary>Gets the validated MP4 recording quality.</summary>
    /// <returns>The parsed preset, or <see cref="VideoRecordingQuality.Medium"/> when invalid.</returns>
    public VideoRecordingQuality ResolveMp4Quality()
    {
        return Enum.TryParse(Mp4Quality, ignoreCase: true, out VideoRecordingQuality quality)
            && Enum.IsDefined(quality)
            ? quality
            : VideoRecordingQuality.Medium;
    }

    /// <summary>
    /// Gets or sets the MP4 encoder: <c>Auto</c>, <c>LibX264</c>, <c>H264Nvenc</c>,
    /// <c>H264Qsv</c>, <c>H264Amf</c>, <c>H264Videotoolbox</c>, or <c>Mpeg4</c>.
    /// </summary>
    public string Mp4Codec { get; set; } = DefaultMp4Codec;

    /// <summary>Gets the default MP4 encoder choice.</summary>
    public const string DefaultMp4Codec = nameof(VideoRecordingCodec.Auto);

    /// <summary>Gets the validated MP4 encoder choice.</summary>
    /// <returns>The parsed codec, or <see cref="VideoRecordingCodec.Auto"/> when invalid.</returns>
    public VideoRecordingCodec ResolveMp4Codec()
    {
        return Enum.TryParse(Mp4Codec, ignoreCase: true, out VideoRecordingCodec codec)
            && Enum.IsDefined(codec)
            ? codec
            : VideoRecordingCodec.Auto;
    }

    /// <summary>
    /// Gets or sets the MP4 average bitrate in kb/s. Zero keeps the quality preset.
    /// </summary>
    public int Mp4BitrateKbps { get; set; } = DefaultMp4BitrateKbps;

    /// <summary>Gets the default MP4 bitrate; zero uses the quality preset.</summary>
    public const int DefaultMp4BitrateKbps = 0;

    /// <summary>Gets the validated MP4 bitrate.</summary>
    /// <returns>The bitrate clamped to the supported range.</returns>
    public int ResolveMp4BitrateKbps()
    {
        return Math.Clamp(
            Mp4BitrateKbps,
            VideoRecordingSettings.MinBitrateKbps,
            VideoRecordingSettings.MaxBitrateKbps);
    }

    /// <summary>
    /// Gets or sets the MP4 output size: <c>Native</c>, <c>Sd480</c>, <c>Hd720</c>, or
    /// <c>Hd1080</c>.
    /// </summary>
    public string Mp4Resolution { get; set; } = DefaultMp4Resolution;

    /// <summary>Gets the default MP4 output size.</summary>
    public const string DefaultMp4Resolution = nameof(VideoRecordingResolution.Native);

    /// <summary>Gets the validated MP4 output size.</summary>
    /// <returns>The parsed resolution, or <see cref="VideoRecordingResolution.Native"/> when invalid.</returns>
    public VideoRecordingResolution ResolveMp4Resolution()
    {
        return Enum.TryParse(Mp4Resolution, ignoreCase: true, out VideoRecordingResolution resolution)
            && Enum.IsDefined(resolution)
            ? resolution
            : VideoRecordingResolution.Native;
    }

    /// <summary>
    /// Gets or sets the MP4 capture frame rate. Zero records every presented frame at the
    /// emulated field rate.
    /// </summary>
    public int Mp4FrameRate { get; set; } = DefaultMp4FrameRate;

    /// <summary>Gets the default MP4 capture rate; zero follows the emulated field rate.</summary>
    public const int DefaultMp4FrameRate = VideoRecordingSettings.SourceFrameRate;

    /// <summary>Gets the validated MP4 capture rate.</summary>
    /// <returns>The requested rate, or zero to follow the emulated field rate.</returns>
    public int ResolveMp4FrameRate()
    {
        return Mp4FrameRate is > VideoRecordingSettings.SourceFrameRate
            and <= VideoRecordingSettings.MaxFrameRate
            ? Mp4FrameRate
            : VideoRecordingSettings.SourceFrameRate;
    }

    /// <summary>Gets or sets the GIF capture frame rate.</summary>
    public int GifFrameRate { get; set; } = DefaultGifFrameRate;

    /// <summary>Gets the default GIF capture frame rate.</summary>
    public const int DefaultGifFrameRate = 30;

    /// <summary>Gets the smallest supported GIF capture frame rate.</summary>
    public const int MinGifFrameRate = 1;

    /// <summary>Gets the largest supported GIF capture frame rate.</summary>
    public const int MaxGifFrameRate = 50;

    /// <summary>Gets the validated GIF capture frame rate.</summary>
    /// <returns>The parsed rate, or <see cref="DefaultGifFrameRate"/> when invalid.</returns>
    public int ResolveGifFrameRate()
    {
        return GifFrameRate is >= MinGifFrameRate and <= MaxGifFrameRate
            ? GifFrameRate
            : DefaultGifFrameRate;
    }

    /// <summary>Gets the effective per-edge crop, honoring the legacy uniform value.</summary>
    /// <returns>A clamped crop.</returns>
    public CropInsets ResolveOverscan()
    {
        var crop = new CropInsets(OverscanLeft, OverscanTop, OverscanRight, OverscanBottom);
        return crop.IsEmpty ? CropInsets.Uniform(OverscanPixels) : crop.Clamp();
    }

    /// <summary>Resolves the manual presentation crop that overrides auto-crop.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="crop">The effective manual crop.</param>
    /// <returns>
    /// <see langword="true"/> when a manual crop is configured. A per-game profile wins
    /// even when it stores an all-zero crop, so a game can opt out of auto-crop.
    /// </returns>
    public bool TryResolveManualCrop(string? gameId, out CropInsets crop)
    {
        if (GetGameSettingsOverride(gameId)?.Overscan is { } gameOverride)
        {
            crop = gameOverride.Clamp();
            return true;
        }

        GameProfile? profile = GetGameProfile(gameId);
        if (profile?.Overscan is { } perGame)
        {
            crop = perGame.Clamp();
            return true;
        }

        if (profile is null
            && AutoGameFixes
            && !string.IsNullOrWhiteSpace(gameId)
            && ResolveGameConfigRecommendation(gameId)?.Overscan is { } recommended)
        {
            crop = recommended.Clamp();
            return true;
        }

        crop = ResolveOverscan();
        return !crop.IsEmpty;
    }

    /// <summary>Stores a per-edge crop and clears the legacy uniform value.</summary>
    /// <param name="crop">Crop to store.</param>
    public void SetOverscan(CropInsets crop)
    {
        CropInsets normalized = crop.Clamp();
        OverscanLeft = normalized.Left;
        OverscanTop = normalized.Top;
        OverscanRight = normalized.Right;
        OverscanBottom = normalized.Bottom;
        OverscanPixels = 0;
    }

    /// <summary>Gets a validated void-area color string.</summary>
    /// <returns>A <c>#RRGGBB</c> or <c>#AARRGGBB</c> string.</returns>
    public string ResolveVoidAreaColor()
    {
        return IsValidColor(VoidAreaColor) ? VoidAreaColor : DefaultVoidAreaColor;
    }

    /// <summary>Gets whether a string is a supported hex color.</summary>
    /// <param name="value">Candidate color.</param>
    /// <returns><see langword="true"/> for <c>#RRGGBB</c> or <c>#AARRGGBB</c>.</returns>
    public static bool IsValidColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value[0] != '#')
        {
            return false;
        }

        if (value.Length is not 7 and not 9)
        {
            return false;
        }

        for (var index = 1; index < value.Length; index++)
        {
            if (!Uri.IsHexDigit(value[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Parses a supported hex color into <c>0xAARRGGBB</c>.</summary>
    /// <param name="value">Candidate color (<c>#RRGGBB</c> or <c>#AARRGGBB</c>).</param>
    /// <returns>The parsed color, or the default void color when the value is invalid.</returns>
    public static uint ParseColorArgb(string? value)
    {
        if (!IsValidColor(value))
        {
            value = DefaultVoidAreaColor;
        }

        string hex = value![1..];
        if (hex.Length == 6)
        {
            hex = "FF" + hex;
        }

        return uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    /// <summary>Gets or sets the aspect policy.</summary>
    public AspectMode Aspect { get; set; } = AspectMode.FourThree;

    /// <summary>Gets or sets the custom aspect ratio (width / height) used by <see cref="AspectMode.Custom"/>.</summary>
    public double CustomAspect { get; set; } = 4.0 / 3.0;

    /// <summary>Gets or sets a value indicating whether vsync is requested.</summary>
    public bool Vsync { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether presentation should avoid blocking on vsync
    /// and present each new emulated field without a compositor re-presentation loop.
    /// </summary>
    /// <remarks>
    /// VRR is a display/driver feature; 5DO cannot enable it. This option only disables the
    /// swap interval and lets the emulated field rate drive presentation so a VRR/adaptive-sync
    /// display can follow it. Actual adaptive-sync activation depends on the host GPU, driver,
    /// monitor, and desktop configuration.
    /// </remarks>
    public bool Vrr { get; set; }

    /// <summary>Gets or sets the number of speculative frames run ahead of presentation (0-2).</summary>
    /// <remarks>
    /// Run-ahead trades CPU time for lower input latency. It saves and restores machine state
    /// every displayed frame, so rewind history and deterministic movie recording are disabled
    /// while it is active. Zero is the safe default.
    /// </remarks>
    public int RunAheadFrames { get; set; }

    /// <summary>Gets or sets the number of frames the presenter holds behind the core (0-8).</summary>
    /// <remarks>
    /// Positive values add a fixed video delay. This is useful for aligning video with a
    /// high-latency audio path or for frame-by-frame inspection; zero is the lowest-latency
    /// default.
    /// </remarks>
    public int FrameDelayFrames { get; set; }

    /// <summary>Gets the largest supported run-ahead depth.</summary>
    public const int MaxRunAheadFrames = 2;

    /// <summary>Gets the largest supported presentation frame delay.</summary>
    public const int MaxFrameDelayFrames = 8;

    /// <summary>Gets or sets a value indicating whether integer scaling is used.</summary>
    public bool IntegerScale { get; set; } = true;

    /// <summary>
    /// Gets or sets the presentation refresh rate in hertz. 60 keeps render-on-demand,
    /// values above 60 re-present the latest frame at that rate, and 0 matches the display.
    /// </summary>
    /// <remarks>
    /// The 3DO outputs 60 fields per second (50 for PAL). A rate above 60 does not create
    /// new emulated frames; it presents the latest frame more often so the compositor and
    /// swap chain run at the requested rate. Presentation is always bounded by the host.
    /// </remarks>
    public int DisplayRefreshRate { get; set; } = DefaultDisplayRefreshRate;

    /// <summary>
    /// Gets or sets a value indicating whether presentation blends the two most recent
    /// completed frames.
    /// </summary>
    /// <remarks>
    /// This is a presentation-only option. It needs a fixed <see cref="DisplayRefreshRate"/>
    /// above 60 Hz and VRR off; see <see cref="ResolveFrameInterpolation"/>. The emulated
    /// machine, input sampling, audio clock, save states, and frame hashes are unchanged,
    /// but the blended output intentionally lags the newest field by up to one field.
    /// </remarks>
    public bool FrameInterpolation { get; set; }

    /// <summary>Gets the refresh rate used when the setting is absent.</summary>
    public const int DefaultDisplayRefreshRate = 60;

    /// <summary>Gets the lowest refresh rate that can be configured explicitly.</summary>
    public const int MinDisplayRefreshRate = 30;

    /// <summary>Gets the highest refresh rate that can be configured explicitly.</summary>
    public const int MaxDisplayRefreshRate = 480;

    /// <summary>Gets or sets a value indicating whether the shell restores the last normal
    /// window size and position.</summary>
    public bool RememberWindowGeometry { get; set; } = true;

    /// <summary>Gets or sets the last normal window width in device-independent pixels.</summary>
    public int WindowWidth { get; set; } = 1060;

    /// <summary>Gets or sets the last normal window height in device-independent pixels.</summary>
    public int WindowHeight { get; set; } = 620;

    /// <summary>Gets or sets the last normal window X position, or null to center.</summary>
    public int? WindowX { get; set; }

    /// <summary>Gets or sets the last normal window Y position, or null to center.</summary>
    public int? WindowY { get; set; }

    /// <summary>Gets or sets a value indicating whether the window was maximized.</summary>
    public bool WindowMaximized { get; set; }

    /// <summary>Gets or sets a value indicating whether the shell starts in fullscreen.</summary>
    public bool StartFullscreen { get; set; }

    /// <summary>Gets or sets the fullscreen monitor index, or -1 for the current monitor.</summary>
    public int FullscreenMonitor { get; set; } = -1;

    /// <summary>Gets or sets the desktop presentation renderer.</summary>
    public VideoRendererKind Renderer { get; set; } = VideoRendererKind.OpenGl;

    /// <summary>
    /// Gets or sets the legacy OpenGL preference. New settings use <see cref="Renderer"/>;
    /// this property keeps older settings files working.
    /// </summary>
    [JsonIgnore]
    public bool PreferOpenGl
    {
        get => Renderer == VideoRendererKind.OpenGl;
        init
        {
            if (!value && Renderer == VideoRendererKind.OpenGl)
            {
                Renderer = VideoRendererKind.Software;
            }
        }
    }

    /// <summary>Gets or sets the output resolution used for presentation.</summary>
    public OutputResolution OutputResolution { get; set; } = OutputResolution.Window;

    /// <summary>Gets or sets a value indicating whether the FPS/status overlay is shown over the video.</summary>
    public bool ShowOverlay { get; set; }

    /// <summary>Gets or sets a value indicating whether the overlay draws the rolling frame-time graph.</summary>
    public bool ShowOverlayGraph { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the overlay shows per-stage CPU/GPU/audio lines.</summary>
    public bool ShowOverlayStages { get; set; } = true;

    /// <summary>Gets or sets the overlay's horizontal drag offset in device-independent pixels.</summary>
    public double OverlayOffsetX { get; set; }

    /// <summary>Gets or sets the overlay's vertical drag offset in device-independent pixels.</summary>
    public double OverlayOffsetY { get; set; }

    /// <summary>Gets or sets the performance-overlay opacity (0.2 through 1).</summary>
    public double OverlayOpacity { get; set; } = 0.85;

    /// <summary>Gets or sets the performance-overlay scale (0.75 through 2).</summary>
    public double OverlayScale { get; set; } = 1.0;

    /// <summary>Gets or sets a value indicating whether the frame/input display is shown.</summary>
    public bool ShowInputDisplay { get; set; }

    /// <summary>Gets or sets the controller port (1-6) shown by the input display.</summary>
    public int InputDisplayPlayer { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether RetroAchievements is enabled.</summary>
    public bool RetroAchievementsEnabled { get; set; }

    /// <summary>Gets or sets the RetroAchievements username.</summary>
    public string RetroAchievementsUsername { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the RetroAchievements API token returned by the login endpoint.
    /// </summary>
    /// <remarks>
    /// The token is stored through <see cref="SecureTokenStore"/> in Windows DPAPI, the
    /// macOS Keychain, or libsecret. It is never serialized to <c>settings.json</c>; legacy
    /// plaintext values are migrated on load. It grants API access to the account, so do
    /// not copy it into logs or support bundles.
    /// </remarks>
    [JsonIgnore]
    public string RetroAchievementsToken { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the RetroAchievements web API key used for official metadata and
    /// leaderboard-entry endpoints.
    /// </summary>
    /// <remarks>
    /// The key is stored through <see cref="SecureTokenStore"/> in Windows DPAPI, the
    /// macOS Keychain, or libsecret. It is never serialized to <c>settings.json</c>.
    /// </remarks>
    [JsonIgnore]
    public string RetroAchievementsWebApiKey { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether hardcore mode is active.</summary>
    public bool RetroAchievementsHardcore { get; set; }

    /// <summary>Gets or sets a value indicating whether unlock notifications are shown on the OSD.</summary>
    public bool RetroAchievementsShowNotifications { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether measured progress updates are shown on the OSD.</summary>
    public bool RetroAchievementsShowProgressNotifications { get; set; }

    /// <summary>Gets or sets a value indicating whether the rich-presence string is shown in the shell.</summary>
    public bool RetroAchievementsShowRichPresence { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether leaderboard events are shown on the OSD.</summary>
    public bool RetroAchievementsShowLeaderboardNotifications { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether an achievement unlock writes a tagged
    /// screenshot. The capture is presentation-only and is suppressed while no disc is booted.
    /// </summary>
    public bool RetroAchievementsScreenshotOnUnlock { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether unofficial achievement definitions are
    /// activated locally. Unofficial unlocks are excluded from official totals and awards.
    /// </summary>
    public bool RetroAchievementsIncludeUnofficial { get; set; }

    /// <summary>Gets or sets the RetroAchievements web host.</summary>
    public string RetroAchievementsHost { get; set; } = "https://retroachievements.org";

    /// <summary>Creates the achievement service configuration from these settings.</summary>
    /// <returns>A detached settings record.</returns>
    public RetroAchievementsSettings CreateRetroAchievementsSettings() => new()
    {
        Enabled = RetroAchievementsEnabled,
        Username = RetroAchievementsUsername,
        ApiToken = RetroAchievementsToken,
        WebApiKey = RetroAchievementsWebApiKey,
        Hardcore = RetroAchievementsHardcore,
        ShowNotifications = RetroAchievementsShowNotifications,
        ShowProgressNotifications = RetroAchievementsShowProgressNotifications,
        ShowRichPresence = RetroAchievementsShowRichPresence,
        ShowLeaderboardNotifications = RetroAchievementsShowLeaderboardNotifications,
        ScreenshotOnUnlock = RetroAchievementsScreenshotOnUnlock,
        IncludeUnofficialAchievements = RetroAchievementsIncludeUnofficial,
        Host = RetroAchievementsHost,
    };

    /// <summary>Copies achievement-service settings back into the host configuration.</summary>
    /// <param name="settings">Service settings to persist.</param>
    public void ApplyRetroAchievementsSettings(RetroAchievementsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RetroAchievementsEnabled = settings.Enabled;
        RetroAchievementsUsername = settings.Username;
        RetroAchievementsToken = settings.ApiToken;
        RetroAchievementsWebApiKey = settings.WebApiKey;
        RetroAchievementsHardcore = settings.Hardcore;
        RetroAchievementsShowNotifications = settings.ShowNotifications;
        RetroAchievementsShowProgressNotifications = settings.ShowProgressNotifications;
        RetroAchievementsShowRichPresence = settings.ShowRichPresence;
        RetroAchievementsShowLeaderboardNotifications = settings.ShowLeaderboardNotifications;
        RetroAchievementsScreenshotOnUnlock = settings.ScreenshotOnUnlock;
        RetroAchievementsIncludeUnofficial = settings.IncludeUnofficialAchievements;
        RetroAchievementsHost = settings.Host;
    }

    /// <summary>Gets or sets a value indicating whether on-screen notifications are shown.</summary>
    public bool OsdEnabled { get; set; } = true;

    /// <summary>Gets or sets the anchor position for on-screen notifications.</summary>
    public OsdPosition OsdPosition { get; set; } = OsdPosition.TopRight;

    /// <summary>Gets or sets the notification overlay opacity (0.1-1).</summary>
    public double OsdOpacity { get; set; } = 0.9;

    /// <summary>Gets or sets how long a notification stays visible, in milliseconds.</summary>
    public int OsdDurationMilliseconds { get; set; } = 2200;

    /// <summary>Gets or sets a value indicating whether the in-game quick menu is available.</summary>
    public bool QuickMenuEnabled { get; set; } = true;

    /// <summary>Creates validated OSD options from the current settings.</summary>
    /// <returns>The OSD configuration.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when an OSD setting is outside its supported range.</exception>
    public OsdOptions ToOsdOptions()
    {
        var options = new OsdOptions
        {
            Enabled = OsdEnabled,
            Position = OsdPosition,
            Opacity = OsdOpacity,
            DurationMilliseconds = OsdDurationMilliseconds,
        };
        options.Validate();
        return options;
    }

    /// <summary>Gets or sets a value indicating whether a screenshot also saves the native CPU frame.</summary>
    public bool SaveNativeScreenshot { get; set; }

    /// <summary>Gets or sets the image format used for new screenshots.</summary>
    public ScreenshotFormat ScreenshotFormat { get; set; } = ScreenshotFormat.Png;

    /// <summary>Gets or sets the CRT bloom strength (0-1).</summary>
    public float Bloom { get; set; } = 0.35f;

    /// <summary>Gets or sets the FSR 1.0 RCAS sharpness (0 = soft, 1 = maximum).</summary>
    public float FsrSharpness { get; set; } = 0.8f;

    /// <summary>Gets or sets a value indicating whether the 640x480 high-resolution mode is used. New settings enable it by default.</summary>
    public bool HighResolution { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the experimental true 2x CEL path is used.
    /// It is available for every title; only Jurassic Park Interactive and Family Feud
    /// are visually validated.
    /// </summary>
    public bool TrueHighResolution { get; set; }

    /// <summary>
    /// Gets or sets the last selected timing profile. The individual timing options below
    /// remain authoritative; the profile is a convenience label and becomes
    /// <see cref="EmulationProfile.Custom"/> when the options no longer match it.
    /// </summary>
    public EmulationProfile Profile { get; set; } = EmulationProfile.Compatible;

    /// <summary>
    /// Gets or sets the video region. PAL changes the field rate, visible height, and VDL
    /// timing and needs a PAL BIOS for European titles.
    /// </summary>
    public VideoRegion Region { get; set; } = VideoRegion.Ntsc;

    /// <summary>
    /// Gets or sets a value indicating whether the video region follows the resolved BIOS
    /// (PAL for a PAL BIOS, NTSC otherwise) instead of <see cref="Region"/>.
    /// </summary>
    public bool AutoRegion { get; set; } = true;

    /// <summary>
    /// Gets or sets the ARM60 N-cycle timing mode. The default is the FreeDO-compatible
    /// baseline; <see cref="ArmTimingMode.Arm60Datasheet"/> is the accuracy option.
    /// </summary>
    public ArmTimingMode ArmTiming { get; set; } = ArmTimingMode.FreeDoCompatible;

    /// <summary>
    /// Gets or sets the CLIO timer scan model. The default is the FreeDO-compatible
    /// all-timer scan; <see cref="ClioTimerMode.OperaScheduler"/> uses Opera's per-slot
    /// walk and explicit cascade carry.
    /// </summary>
    public ClioTimerMode ClioTimers { get; set; } = ClioTimerMode.FreeDoCompatible;

    /// <summary>
    /// Gets or sets the MADAM CEL timing model. The default is the synchronous
    /// FreeDO-compatible draw; <see cref="CelTimingMode.OperaBusy"/> keeps the CEL status
    /// busy until the estimated pixel/texel deadline.
    /// </summary>
    public CelTimingMode CelTiming { get; set; } = CelTimingMode.FreeDoCompatible;

    /// <summary>
    /// Gets or sets the CD-ROM data-sector timing model. The default transfers sectors
    /// immediately like FreeDO; <see cref="CdromTimingMode.OperaCycleBased"/> schedules each
    /// sector at the stock 2x drive speed.
    /// </summary>
    public CdromTimingMode CdromTiming { get; set; } = CdromTimingMode.FreeDoCompatible;

    /// <summary>
    /// Gets or sets the effective CD-ROM read speed for the cycle-based timing model. The
    /// stock 3DO drive is 2x; <see cref="CdSpeed.Unbounded"/> removes the host-side delay.
    /// </summary>
    public CdSpeed CdSpeed { get; set; } = CdSpeed.X2;

    /// <summary>
    /// Gets or sets the DRAM/VRAM capacity layout. The default is the stock 2 MB DRAM /
    /// 1 MB VRAM machine. Changing it restarts the machine.
    /// </summary>
    public MemoryConfiguration MemoryConfiguration { get; set; } = MemoryConfiguration.Dram2MbVram1Mb;

    /// <summary>
    /// Gets or sets the ARM clock multiplier. 1.0 is the stock 12.5 MHz clock; the
    /// supported range is 0.5x to 4x (6.25-50 MHz).
    /// </summary>
    public double CpuClockMultiplier { get; set; } = 1.0;

    /// <summary>
    /// Gets or sets the optional initial DSP PRNG seed. <see langword="null"/> uses
    /// FreeDO's default seed.
    /// </summary>
    public uint? RandomSeed { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether CLIO DIPIR latches and XBUS access aborts
    /// are enabled. This is an opt-in accuracy option and restarts the machine.
    /// </summary>
    public bool OperaDipir { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether CLIO CSTAT soft resets use Opera's
    /// ARM/MADAM/DSP reset path. This is an opt-in accuracy option and restarts the
    /// machine.
    /// </summary>
    public bool OperaSoftReset { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Portfolio OS fixed-point math SWIs are
    /// handled on the host. This is an opt-in performance option and restarts the machine.
    /// </summary>
    public bool SwiHle { get; set; }

    /// <summary>
    /// Gets or sets the guest CPU backend. The interpreter is the reference and the only
    /// implemented backend.
    /// </summary>
    public CpuBackendKind CpuBackend { get; set; } = CpuBackendKind.Interpreter;

    /// <summary>
    /// Gets the PBUS device type for each of the six ports. Values are the
    /// <see cref="InputDeviceType"/> names; missing or invalid entries use a joypad.
    /// </summary>
    public IList<string> InputDevices { get; set; } = new List<string>
    {
        "Joypad",
        "Joypad",
        "Joypad",
        "Joypad",
        "Joypad",
        "Joypad",
        "Joypad",
        "Joypad",
    };

    /// <summary>
    /// Gets or sets the maximum number of active input devices, 0-8, or <see langword="null"/>
    /// for automatic selection.
    /// </summary>
    /// <remarks>
    /// This is Opera's <c>opera_active_devices</c> cap. Zero reports an empty PBUS chain;
    /// eight allows every daisy-chain port. Automatic keeps 5DO's historical behavior:
    /// one joypad, growing to the highest configured non-joypad port.
    /// </remarks>
    public int? ActiveInputDevices { get; set; }

    /// <summary>Resolves the configured device for a zero-based port.</summary>
    /// <param name="port">Zero-based port index.</param>
    /// <returns>The configured device, or <see cref="InputDeviceType.Joypad"/>.</returns>
    public InputDeviceType GetInputDevice(int port)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(port, PbusEncoder.MaxPorts);
        // JSON can deserialize null despite the non-nullable annotation.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (InputDevices is null || port >= InputDevices.Count)
        {
            return InputDeviceType.Joypad;
        }

        return Enum.TryParse(InputDevices[port], ignoreCase: true, out InputDeviceType device)
            && Enum.IsDefined(device)
            ? device
            : InputDeviceType.Joypad;
    }

    /// <summary>Sets the configured device for a zero-based port.</summary>
    /// <param name="port">Zero-based port index.</param>
    /// <param name="device">Device type.</param>
    public void SetInputDevice(int port, InputDeviceType device)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(port, PbusEncoder.MaxPorts);
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        InputDevices ??= new List<string>();
        while (InputDevices.Count <= port)
        {
            InputDevices.Add(nameof(InputDeviceType.Joypad));
        }

        InputDevices[port] = device.ToString();
    }

    /// <summary>Applies the configured devices to an input manager.</summary>
    /// <param name="input">Input manager to configure.</param>
    /// <remarks>
    /// The connected count only grows to the highest non-joypad port, and in automatic
    /// mode the input manager also grows to the highest gamepad port assigned by per-device
    /// profiles, so the default single-pad packet is unchanged for existing configurations.
    /// </remarks>
    public void ApplyInputDevices(InputManager input) => ApplyInputDevices(input, gameId: null);

    /// <summary>Applies the resolved devices for a game to an input manager.</summary>
    /// <param name="input">Input manager to configure.</param>
    /// <param name="gameId">4DO game ID, or <see langword="null"/> for the global devices.</param>
    public void ApplyInputDevices(InputManager input, string? gameId)
    {
        ArgumentNullException.ThrowIfNull(input);
        IReadOnlyList<string> devices = ResolveInputDevices(gameId);
        var count = 1;
        for (var port = 0; port < PbusEncoder.MaxPorts; port++)
        {
            InputDeviceType device = ParseDevice(devices[port]);
            input.Devices.SetDevice(port, device);
            if (device is not (InputDeviceType.Joypad or InputDeviceType.None))
            {
                // None is a disabled slot, not a peripheral. Automatic mode must not
                // grow the chain for a trailing None port.
                count = port + 1;
            }
        }

        input.AutoGrowControllerCount = ActiveInputDevices is null;
        input.ControllerCount = ActiveInputDevices is { } active
            ? Math.Clamp(active, 0, PbusEncoder.MaxPorts)
            : count;
    }

    /// <summary>Gets the per-game input-device override, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>Six normalized device names, or <see langword="null"/> when the game uses the global list.</returns>
    public IReadOnlyList<string>? GetInputDeviceOverride(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, IList<string> devices) in InputDeviceOverrides)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return NormalizeInputDevices(devices);
            }
        }

        return null;
    }

    /// <summary>
    /// Removes old automatic gun-only overrides when the database now curates a
    /// joypad-plus-Gamegun layout for the title.
    /// </summary>
    /// <remarks>
    /// Earlier builds seeded <c>1=lightgun</c> for known American Laser Games titles.
    /// That shadowed the improved database layout and left the keyboard and gamepad
    /// with no joypad port. Only the exact legacy auto-seed is removed; a user's other
    /// explicit override is preserved.
    /// </remarks>
    public void MigrateLegacyInputDeviceOverrides()
    {
        foreach (var gameId in InputDeviceOverrides.Keys.ToArray())
        {
            GameRecord? record = GameDatabase.Default.FindByChecksum(gameId)
                ?? GameDatabase.Default.FindById(gameId);
            IReadOnlyList<string>? curated = GameControlDefaults.ParseDeviceSpec(record?.InputDevices);
            if (curated is null
                || !string.Equals(
                    curated[0],
                    InputDeviceType.Joypad.ToString(),
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            IReadOnlyList<string> current = NormalizeInputDevices(InputDeviceOverrides[gameId]);
            if (string.Equals(
                    current[0],
                    InputDeviceType.Lightgun.ToString(),
                    StringComparison.OrdinalIgnoreCase)
                && current.Skip(1).All(
                    name => string.Equals(
                        name,
                        InputDeviceType.Joypad.ToString(),
                        StringComparison.OrdinalIgnoreCase)))
            {
                InputDeviceOverrides.Remove(gameId);
            }
        }
    }

    /// <summary>Sets or removes a per-game input-device override.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="devices">Six device names, or <see langword="null"/> to use the global list.</param>
    public void SetInputDeviceOverride(string gameId, IReadOnlyList<string>? devices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in InputDeviceOverrides.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                InputDeviceOverrides.Remove(id);
            }
        }

        List<string>? normalizedDevices = devices is null
            ? null
            : NormalizeInputDevices(devices).ToList();
        if (normalizedDevices is not null)
        {
            InputDeviceOverrides[normalized] = normalizedDevices;
        }

        UpdateExistingGameOverride(
            normalized,
            value => value.InputDevices = normalizedDevices is null
                ? []
                : new List<string>(normalizedDevices));
    }

    /// <summary>Resolves the devices for a game, honoring per-game overrides and the database.</summary>
    /// <param name="gameId">4DO game ID, or <see langword="null"/> for the global list.</param>
    /// <returns>The resolved device names.</returns>
    public IReadOnlyList<string> ResolveInputDevices(string? gameId)
    {
        // The desktop shell passes the full 32-character disc checksum, while
        // per-game overrides and the CLI may pass the eight-character 4DO ID.
        // Accept either form so database defaults apply in every host.
        GameRecord? record = string.IsNullOrWhiteSpace(gameId)
            ? null
            : GameDatabase.Default.FindByChecksum(gameId)
                ?? GameDatabase.Default.FindById(gameId);
        IReadOnlyList<string>? devices = GetInputDeviceOverride(gameId)
            ?? GameControlDefaults.ParseDeviceSpec(record?.InputDevices);
        return devices ?? NormalizeInputDevices(InputDevices);
    }

    /// <summary>Creates the known-title input override when none exists.</summary>
    /// <param name="gameId">4DO game ID.</param>
    /// <param name="title">Game title from the database or file name.</param>
    /// <returns><see langword="true"/> when an automatic override was added.</returns>
    public bool EnsureAutoInputDeviceOverride(string gameId, string? title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        if (!AutoInputDevices || GetInputDeviceOverride(gameId) is not null)
        {
            return false;
        }

        // The game database already drives ResolveInputDevices; do not persist a copy
        // that would shadow future database updates. Accept both the full checksum
        // and the eight-character 4DO ID.
        GameRecord? record = GameDatabase.Default.FindByChecksum(gameId)
            ?? GameDatabase.Default.FindById(gameId);
        if (GameControlDefaults.ParseDeviceSpec(record?.InputDevices) is not null)
        {
            return false;
        }

        IReadOnlyList<string>? devices = GameControlDefaults.TryGetInputDevices(title);
        if (devices is null)
        {
            return false;
        }

        SetInputDeviceOverride(gameId, devices);
        return true;
    }

    /// <summary>Normalizes a device list to six valid names.</summary>
    /// <param name="devices">Source names; missing or invalid entries become joypads.</param>
    /// <returns>Six device names.</returns>
    public static IReadOnlyList<string> NormalizeInputDevices(IEnumerable<string>? devices)
    {
        var source = devices as IList<string> ?? (devices is null ? null : new List<string>(devices));
        var normalized = new string[PbusEncoder.MaxPorts];
        for (var port = 0; port < normalized.Length; port++)
        {
            string? name = source is not null && port < source.Count ? source[port] : null;
            normalized[port] = ParseDevice(name).ToString();
        }

        return normalized;
    }

    private static InputDeviceType ParseDevice(string? name)
    {
        return Enum.TryParse(name, ignoreCase: true, out InputDeviceType device)
            && Enum.IsDefined(device)
            ? device
            : InputDeviceType.Joypad;
    }

    /// <summary>
    /// Gets or sets the NVRAM storage mode. <see cref="NvramStorageMode.Global"/> keeps
    /// the historical single image; <see cref="NvramStorageMode.PerGame"/> gives every
    /// game its own save data.
    /// </summary>
    public NvramStorageMode NvramStorageMode { get; set; } = NvramStorageMode.Global;

    /// <summary>
    /// Gets or sets the NVRAM version slot (0-9). Versions are independent images, so
    /// changing the version never overwrites another version's data.
    /// </summary>
    public int NvramVersion { get; set; }

    /// <summary>
    /// Gets or sets the directory that owns the NVRAM layout. An empty value uses
    /// <see cref="AppSettingsStore.DefaultDirectory"/>.
    /// </summary>
    public string NvramDirectory { get; set; } = string.Empty;

    /// <summary>Gets the absolute directory that owns the NVRAM layout.</summary>
    /// <returns>The configured directory, or the default settings directory.</returns>
    public string ResolveNvramDirectory()
    {
        var directory = string.IsNullOrWhiteSpace(NvramDirectory)
            ? AppSettingsStore.DefaultDirectory
            : NvramDirectory;
        return Path.GetFullPath(directory);
    }

    /// <summary>Resolves the primary NVRAM image path for a game.</summary>
    /// <param name="gameId">4DO game ID. Required in per-game mode.</param>
    /// <returns>The absolute NVRAM path.</returns>
    public string ResolveNvramPath(string? gameId)
    {
        return NvramLayout.Resolve(
            ResolveNvramDirectory(),
            NvramStorageMode,
            NvramVersion,
            gameId);
    }

    /// <summary>Creates a debounced store for the configured NVRAM image.</summary>
    /// <param name="gameId">4DO game ID. Required in per-game mode.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>A store over the resolved primary and migration fallback paths.</returns>
    public NvramStore CreateNvramStore(string? gameId, IAppLogger? logger = null)
    {
        var directory = ResolveNvramDirectory();
        return new NvramStore(
            NvramLayout.Resolve(directory, NvramStorageMode, NvramVersion, gameId),
            NvramLayout.GetFallbackPaths(directory, NvramStorageMode, NvramVersion, gameId),
            logger: logger);
    }

    /// <summary>Gets or sets the audio volume (0-1).</summary>
    public float Volume { get; set; } = 1f;

    /// <summary>Gets or sets a value indicating whether audio output is enabled.</summary>
    public bool AudioEnabled { get; set; } = true;

    /// <summary>Gets or sets the OpenAL output device name, or an empty string for the default.</summary>
    public string AudioDevice { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether left and right output are swapped.</summary>
    /// <remarks>
    /// The swap is applied to live output only, after the DSP produced the sample. WAV
    /// recordings, the audio hash, frame hashes, and save states keep the emulated channel
    /// order, and the setting can be toggled while a game is running.
    /// </remarks>
    public bool AudioChannelSwap { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether fast-forward and slow-motion audio is
    /// pitch-corrected instead of muted.
    /// </summary>
    /// <remarks>
    /// Time stretching is a live-output-only stage. Emulated PCM, WAV/MP4 recordings,
    /// the audio hash, frame hashes, and save states keep the original samples.
    /// </remarks>
    public bool AudioTimeStretchEnabled { get; set; }

    /// <summary>
    /// Gets or sets the highest fast-forward speed that is time-stretched. Slower speeds
    /// are muted instead. Slow motion is stretched at 0.5x; 0.25x stays muted.
    /// </summary>
    public int AudioTimeStretchMaxSpeed { get; set; } = MaxAudioTimeStretchMaxSpeed;

    /// <summary>Gets the smallest supported time-stretch speed threshold.</summary>
    public const int MinAudioTimeStretchMaxSpeed = 1;

    /// <summary>Gets the largest supported time-stretch speed threshold.</summary>
    public const int MaxAudioTimeStretchMaxSpeed = 4;

    /// <summary>Gets or sets the target OpenAL buffer latency in milliseconds (20-500).</summary>
    public int AudioBufferMilliseconds { get; set; } = 100;

    /// <summary>
    /// Gets or sets the audio/video sync offset in milliseconds (-512 to 512).
    /// </summary>
    /// <remarks>
    /// Positive values delay audio by inserting silence at the head of the stream; negative
    /// values advance it by dropping the first samples. The offset is applied when OpenAL
    /// output is created or reset, so changing it recreates the output without resetting the
    /// machine.
    /// </remarks>
    public int AudioSyncMilliseconds { get; set; }

    /// <summary>Gets the smallest supported audio sync offset.</summary>
    public const int MinAudioSyncMilliseconds = OpenAlAudioOutput.MinSyncMilliseconds;

    /// <summary>Gets the largest supported audio sync offset.</summary>
    public const int MaxAudioSyncMilliseconds = OpenAlAudioOutput.MaxSyncMilliseconds;

    /// <summary>
    /// Gets or sets the controller port that receives host pointer input, or zero to
    /// send it to every mouse/lightgun/arcade-lightgun/trackball port.
    /// </summary>
    /// <remarks>
    /// Multiplayer lightgun sessions set this to the active player so one host pointer
    /// cannot aim two guns at the same place.
    /// </remarks>
    public int PointerPort { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the desktop lightgun crosshair is hidden.
    /// </summary>
    /// <remarks>
    /// This is a presentation-only option. The pointer still drives the emulated lightgun;
    /// hiding the crosshair is useful when the game draws its own reticle or for recording.
    /// </remarks>
    public bool HideLightgunCrosshair { get; set; }

    /// <summary>Gets or sets the pointer calibration scale (0.5-2.0).</summary>
    public double PointerScale { get; set; } = 1.0;

    /// <summary>Gets or sets the horizontal pointer offset in native pixels.</summary>
    public int PointerOffsetX { get; set; }

    /// <summary>Gets or sets the vertical pointer offset in native pixels.</summary>
    public int PointerOffsetY { get; set; }

    /// <summary>Gets or sets the CD-DA mix level (0-1).</summary>
    public float CdAudioVolume { get; set; } = 0.8f;

    /// <summary>Gets or sets a value indicating whether CD-DA mixing is muted.</summary>
    public bool CdAudioMuted { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a guest eject automatically advances to the
    /// next entry in the loaded playlist.
    /// </summary>
    /// <remarks>
    /// This is the ODE-style behavior expected by multi-disc titles. When no playlist is
    /// loaded, or the option is off, the frontend asks the user to insert a disc instead.
    /// </remarks>
    public bool AutoSwapOnEject { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether emulation pauses when the window loses focus.</summary>
    public bool PauseOnFocusLoss { get; set; }

    /// <summary>Gets or sets a value indicating whether rewind history is recorded.</summary>
    public bool RewindEnabled { get; set; } = true;

    /// <summary>Gets or sets the rewind history length in seconds (30-300).</summary>
    public int RewindSeconds { get; set; } = 60;

    /// <summary>Gets or sets the fast-forward multiplier (2-10).</summary>
    public int FastForwardMultiplier { get; set; } = 4;

    /// <summary>Creates validated rewind options from the current settings.</summary>
    /// <returns>The rewind configuration.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a rewind setting is outside its supported range.</exception>
    public RewindOptions ToRewindOptions()
    {
        var options = new RewindOptions
        {
            Enabled = RewindEnabled,
            Seconds = RewindSeconds,
        };
        options.Validate();
        return options;
    }

    /// <summary>Validates and returns the fast-forward multiplier.</summary>
    /// <returns>The configured multiplier.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the multiplier is outside 2-10.</exception>
    public int ResolveFastForwardMultiplier()
    {
        if (FastForwardMultiplier is < 2 or > 10)
        {
            throw new ArgumentOutOfRangeException(
                paramName: null,
                actualValue: FastForwardMultiplier,
                message: "The fast-forward multiplier must be between 2 and 10.");
        }

        return FastForwardMultiplier;
    }

    /// <summary>Validates and returns the presentation refresh rate.</summary>
    /// <returns>The configured rate in hertz, where 0 means "match the display".</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the rate is nonzero and outside
    /// <see cref="MinDisplayRefreshRate"/>-<see cref="MaxDisplayRefreshRate"/>.
    /// </exception>
    public int ResolveDisplayRefreshRate()
    {
        if (DisplayRefreshRate != 0
            && DisplayRefreshRate is < MinDisplayRefreshRate or > MaxDisplayRefreshRate)
        {
            throw new ArgumentOutOfRangeException(
                paramName: null,
                actualValue: DisplayRefreshRate,
                message: $"The display refresh rate must be 0 (match display) or between "
                    + $"{MinDisplayRefreshRate} and {MaxDisplayRefreshRate} Hz.");
        }

        return DisplayRefreshRate;
    }

    /// <summary>
    /// Gets a value indicating whether high-refresh frame interpolation should run.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when <see cref="FrameInterpolation"/> is enabled, VRR is off,
    /// and a fixed display refresh above <see cref="DefaultDisplayRefreshRate"/> is
    /// configured. Match-display presentation and VRR have no fixed presentation tick, so
    /// they keep the latest-frame path.
    /// </returns>
    public bool ResolveFrameInterpolation()
    {
        return FrameInterpolation
            && !Vrr
            && DisplayRefreshRate is > DefaultDisplayRefreshRate and <= MaxDisplayRefreshRate;
    }

    /// <summary>Validates and returns the run-ahead depth.</summary>
    /// <returns>The configured depth, 0-2.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the depth is outside 0-2.</exception>
    public int ResolveRunAheadFrames()
    {
        if (RunAheadFrames is < 0 or > MaxRunAheadFrames)
        {
            throw new ArgumentOutOfRangeException(
                paramName: null,
                actualValue: RunAheadFrames,
                message: $"The run-ahead depth must be between 0 and {MaxRunAheadFrames} frames.");
        }

        return RunAheadFrames;
    }

    /// <summary>Validates and returns the presentation frame delay.</summary>
    /// <returns>The configured delay, 0-8.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the delay is outside 0-8.</exception>
    public int ResolveFrameDelayFrames()
    {
        if (FrameDelayFrames is < 0 or > MaxFrameDelayFrames)
        {
            throw new ArgumentOutOfRangeException(
                paramName: null,
                actualValue: FrameDelayFrames,
                message: $"The presentation frame delay must be between 0 and {MaxFrameDelayFrames} frames.");
        }

        return FrameDelayFrames;
    }

    /// <summary>Validates and returns the audio sync offset.</summary>
    /// <returns>The configured offset in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the offset is outside -512 to 512 ms.</exception>
    public int ResolveAudioSyncMilliseconds()
    {
        if (AudioSyncMilliseconds is < MinAudioSyncMilliseconds or > MaxAudioSyncMilliseconds)
        {
            throw new ArgumentOutOfRangeException(
                paramName: null,
                actualValue: AudioSyncMilliseconds,
                message: $"The audio sync offset must be between {MinAudioSyncMilliseconds} "
                    + $"and {MaxAudioSyncMilliseconds} milliseconds.");
        }

        return AudioSyncMilliseconds;
    }

    /// <summary>Gets or sets player input bindings.</summary>
    public InputProfile Input { get; set; } = InputProfile.CreateDefault();

    /// <summary>Gets per-game input profiles keyed by 4DO game ID.</summary>
    [JsonIgnore]
    public IDictionary<string, InputProfile> InputProfiles { get; set; } =
        new Dictionary<string, InputProfile>(StringComparer.Ordinal);

    /// <summary>Gets or sets the 3DO M2 input profile, bindings, and home pod configuration.</summary>
    public M2InputConfig M2Input { get; set; } = M2InputConfig.CreateDefault();

    /// <summary>Gets the per-game BIOS override MD5, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The override MD5, or <see langword="null"/> when the game uses automatic selection.</returns>
    public string? GetBiosOverride(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, var md5) in BiosOverrides)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return md5.Trim();
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game BIOS override.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="md5">BIOS MD5, or <see langword="null"/> to restore automatic selection.</param>
    public void SetBiosOverride(string gameId, string? md5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in BiosOverrides.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                BiosOverrides.Remove(id);
            }
        }

        string? trimmed = string.IsNullOrWhiteSpace(md5) ? null : md5.Trim();
        if (trimmed is not null)
        {
            BiosOverrides[normalized] = trimmed.ToLowerInvariant();
        }

        UpdateExistingGameOverride(normalized, value => value.BiosMd5 = trimmed);
    }

    /// <summary>Gets the per-game fix-mode override, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The override, or <see langword="null"/> when the game uses automatic fixes.</returns>
    public FixMode? GetFixModeOverride(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, FixMode mode) in FixModeOverrides)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return mode;
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game fix-mode override.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="mode">Fix-mode bits, or <see langword="null"/> to restore automatic fixes.</param>
    public void SetFixModeOverride(string gameId, FixMode? mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in FixModeOverrides.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                FixModeOverrides.Remove(id);
            }
        }

        if (mode is not null)
        {
            FixModeOverrides[normalized] = mode.Value;
        }

        UpdateExistingGameOverride(normalized, value => value.FixMode = mode);
    }

    internal static string NormalizeGameId(string gameId)
    {
        var normalized = gameId.Trim().ToUpperInvariant();
        if (normalized.Length > 8)
        {
            normalized = normalized[..8];
        }

        if (normalized.Length == 0)
        {
            return normalized;
        }

        var safe = new char[normalized.Length];
        for (var index = 0; index < normalized.Length; index++)
        {
            char character = normalized[index];
            safe[index] = char.IsLetterOrDigit(character) || character is '-' or '_'
                ? character
                : '_';
        }

        return new string(safe);
    }

    internal void AddGameConfigClearedOverride(string gameId, string key)
    {
        var normalized = NormalizeGameId(gameId);
        if (normalized.Length == 0 || string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        if (!GameConfigClearedOverrides.TryGetValue(normalized, out HashSet<string>? keys))
        {
            keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            GameConfigClearedOverrides[normalized] = keys;
        }

        keys.Add(key.Trim().ToLowerInvariant());
    }

    internal void RemoveGameConfigClearedOverride(string gameId, string key)
    {
        var normalized = NormalizeGameId(gameId);
        if (normalized.Length == 0 || string.IsNullOrWhiteSpace(key)
            || !GameConfigClearedOverrides.TryGetValue(normalized, out HashSet<string>? keys))
        {
            return;
        }

        keys.Remove(key.Trim().ToLowerInvariant());
        if (keys.Count == 0)
        {
            GameConfigClearedOverrides.Remove(normalized);
        }
    }

    /// <summary>Gets the override keys explicitly cleared for a game.</summary>
    /// <param name="gameId">Game ID.</param>
    /// <returns>Cleared override keys.</returns>
    public IReadOnlyList<string> GetClearedOverrideKeys(string gameId)
    {
        var normalized = NormalizeGameId(gameId);
        return normalized.Length > 0
            && GameConfigClearedOverrides.TryGetValue(normalized, out HashSet<string>? keys)
            ? keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
    }

    /// <summary>Replaces the override keys explicitly cleared for a game.</summary>
    /// <param name="gameId">Game ID.</param>
    /// <param name="keys">Cleared override keys.</param>
    public void RestoreClearedOverrideKeys(string gameId, IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var normalized = NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            return;
        }

        var set = new HashSet<string>(
            keys.Where(key => !string.IsNullOrWhiteSpace(key)).Select(key => key.Trim().ToLowerInvariant()),
            StringComparer.OrdinalIgnoreCase);
        if (set.Count == 0)
        {
            GameConfigClearedOverrides.Remove(normalized);
        }
        else
        {
            GameConfigClearedOverrides[normalized] = set;
        }
    }

    private void UpdateExistingGameOverride(string normalizedGameId, Action<GameSettingsOverride> update)
    {
        foreach ((var key, GameSettingsOverride value) in GameOverrides.ToArray())
        {
            if (!string.Equals(NormalizeGameId(key), normalizedGameId, StringComparison.Ordinal))
            {
                continue;
            }

            update(value);
            if (!value.HasAny)
            {
                GameOverrides.Remove(key);
            }

            return;
        }
    }

    internal void SetGameConfigRecommendation(string? gameId, GameTuningRecommendation? recommendation)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return;
        }

        var normalized = NormalizeGameId(gameId);
        foreach (var id in GameConfigRecommendations.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                GameConfigRecommendations.Remove(id);
            }
        }

        GameConfigRecommendations[normalized] = recommendation;
    }

    internal bool TryGetGameConfigRecommendation(
        string? gameId,
        out GameTuningRecommendation? recommendation)
    {
        recommendation = null;
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return false;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, GameTuningRecommendation? value) in GameConfigRecommendations)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                recommendation = value;
                return true;
            }
        }

        return false;
    }

    internal GameTuningRecommendation? ResolveGameConfigRecommendation(string? gameId)
    {
        return TryGetGameConfigRecommendation(gameId, out GameTuningRecommendation? stored)
            ? stored
            : GameTuningRecommendations.ForGameId(gameId);
    }

    internal void SetGameConfigTitle(string? gameId, string? title)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return;
        }

        var normalized = NormalizeGameId(gameId);
        foreach (var id in GameConfigTitles.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                GameConfigTitles.Remove(id);
            }
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            GameConfigTitles[normalized] = title.Trim();
        }
    }

    internal string? GetGameConfigTitle(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, var title) in GameConfigTitles)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return title;
            }
        }

        return null;
    }

    internal HashSet<string> EnumerateGameConfigIds()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        AddKeys(GameProfiles.Keys);
        AddKeys(GameOverrides.Keys);
        AddKeys(GameConfigRecommendations.Keys);
        AddKeys(GameConfigFileIds);
        AddKeys(BiosOverrides.Keys);
        AddKeys(FixModeOverrides.Keys);
        AddKeys(FilterOverrides.Keys);
        AddKeys(RegionOverrides.Keys);
        AddKeys(InputDeviceOverrides.Keys);
        AddKeys(InputProfiles.Keys);
        AddKeys(DiscPatchProfiles.Keys);
        return ids;

        void AddKeys(IEnumerable<string> keys)
        {
            foreach (var key in keys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    ids.Add(NormalizeGameId(key));
                }
            }
        }
    }

    internal HashSet<string> EnumerateLegacyGameConfigIds()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        AddKeys(GameProfiles.Keys);
        AddKeys(GameOverrides.Keys);
        AddKeys(BiosOverrides.Keys);
        AddKeys(FixModeOverrides.Keys);
        AddKeys(FilterOverrides.Keys);
        AddKeys(RegionOverrides.Keys);
        AddKeys(InputDeviceOverrides.Keys);
        AddKeys(InputProfiles.Keys);
        AddKeys(DiscPatchProfiles.Keys);
        return ids;

        void AddKeys(IEnumerable<string> keys)
        {
            foreach (var key in keys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    ids.Add(NormalizeGameId(key));
                }
            }
        }
    }

    /// <summary>Gets the per-game filter override, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The override, or <see langword="null"/> when the game uses the global filter.</returns>
    public VideoFilter? GetFilterOverride(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, VideoFilter filter) in FilterOverrides)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return filter;
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game filter override.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="filter">Filter, or <see langword="null"/> to restore the global filter.</param>
    public void SetFilterOverride(string gameId, VideoFilter? filter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in FilterOverrides.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                FilterOverrides.Remove(id);
            }
        }

        if (filter is not null)
        {
            FilterOverrides[normalized] = filter.Value;
        }

        UpdateExistingGameOverride(normalized, value => value.Filter = filter);
    }

    /// <summary>Resolves the presentation filter for a game, honoring per-game overrides.</summary>
    /// <param name="gameId">4DO game ID, or <see langword="null"/> when no disc is loaded.</param>
    /// <returns>The override when present, otherwise the global filter.</returns>
    public VideoFilter ResolveFilter(string? gameId)
    {
        return GetFilterOverride(gameId) ?? Filter;
    }

    /// <summary>Returns whether host pointer input should drive a one-based controller port.</summary>
    /// <param name="port">One-based controller port.</param>
    /// <returns><see langword="true"/> when <see cref="PointerPort"/> is zero or matches the port.</returns>
    public bool RoutesPointerTo(int port) => PointerPort == 0 || PointerPort == port;

    /// <summary>Maps a normalized host pointer position into native frame coordinates.</summary>
    /// <param name="normalizedX">Horizontal position in 0..1 across the video area.</param>
    /// <param name="normalizedY">Vertical position in 0..1 across the video area.</param>
    /// <param name="width">Native frame width in pixels.</param>
    /// <param name="height">Native frame height in lines.</param>
    /// <returns>The clamped pixel coordinate.</returns>
    public (int X, int Y) MapPointer(double normalizedX, double normalizedY, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        double x = (((normalizedX - 0.5) * PointerScale) + 0.5) * width + PointerOffsetX;
        double y = (((normalizedY - 0.5) * PointerScale) + 0.5) * height + PointerOffsetY;
        return (
            Math.Clamp((int)Math.Round(x), 0, width - 1),
            Math.Clamp((int)Math.Round(y), 0, height - 1));
    }

    /// <summary>Resolves the save-state directory, defaulting to the data folder's states directory.</summary>
    /// <returns>The absolute save-state directory.</returns>
    public string ResolveSaveDirectory()
    {
        if (string.IsNullOrWhiteSpace(SaveDirectory))
        {
            return Path.Combine(AppSettingsStore.DefaultDirectory, "states");
        }

        return Path.GetFullPath(SaveDirectory);
    }

    /// <summary>Resolves the screenshot directory, defaulting to the user's Pictures folder.</summary>
    /// <returns>The absolute screenshot directory.</returns>
    public string ResolveScreenshotDirectory()
    {
        if (string.IsNullOrWhiteSpace(ScreenshotDirectory))
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        return Path.GetFullPath(ScreenshotDirectory);
    }

    /// <summary>Resolves the effective video region.</summary>
    /// <param name="detected">Region inferred from the BIOS or disc.</param>
    /// <returns>The detected region when <see cref="AutoRegion"/> is enabled; otherwise <see cref="Region"/>.</returns>
    public VideoRegion ResolveRegion(VideoRegion detected) => AutoRegion ? detected : Region;

    /// <summary>Resolves the effective video region for a game, honoring per-game overrides.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="detected">Region inferred from the BIOS or disc.</param>
    /// <returns>The per-game override, otherwise the automatic or global region.</returns>
    public VideoRegion ResolveRegionForGame(string? gameId, VideoRegion detected) =>
        GetRegionOverride(gameId) ?? ResolveRegion(detected);

    /// <summary>Gets the per-game region override, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The override, or <see langword="null"/> when the game follows the global region.</returns>
    public VideoRegion? GetRegionOverride(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, VideoRegion region) in RegionOverrides)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return region;
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game region override.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="region">Region, or <see langword="null"/> to follow the global/automatic choice.</param>
    public void SetRegionOverride(string gameId, VideoRegion? region)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in RegionOverrides.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                RegionOverrides.Remove(id);
            }
        }

        if (region is not null)
        {
            RegionOverrides[normalized] = region.Value;
        }

        UpdateExistingGameOverride(normalized, value => value.Region = region);
    }

    /// <summary>
    /// Creates a shallow settings snapshot with the game's stored profile applied.
    /// </summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>A copy for machine construction; the live settings are unchanged.</returns>
    /// <remarks>
    /// Collection references are shared intentionally. Machine construction only reads
    /// scalar tuning values and CD-DA volume/mute, so the copy never mutates a collection.
    /// </remarks>
    public AppSettings CreateEffectiveForGame(string? gameId)
    {
        var copy = (AppSettings)MemberwiseClone();
        // MemberwiseClone shares the override dictionaries. Applying a profile updates
        // those dictionaries, so give the copy its own maps before touching them.
        copy.BiosOverrides = new Dictionary<string, string>(BiosOverrides, StringComparer.Ordinal);
        copy.FixModeOverrides = new Dictionary<string, FixMode>(FixModeOverrides, StringComparer.Ordinal);
        copy.FilterOverrides = new Dictionary<string, VideoFilter>(FilterOverrides, StringComparer.Ordinal);
        copy.RegionOverrides = new Dictionary<string, VideoRegion>(RegionOverrides, StringComparer.Ordinal);
        copy.InputDeviceOverrides = new Dictionary<string, IList<string>>(InputDeviceOverrides, StringComparer.Ordinal);
        copy.GameOverrides = GameOverrides.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.Clone(),
            StringComparer.Ordinal);
        copy.GameConfigBaselines = new Dictionary<string, GameConfigDocument>(
            GameConfigBaselines,
            StringComparer.Ordinal);
        GameSettingsOverride? gameOverride = GetGameSettingsOverride(gameId)?.Clone();
        GameProfile? profile = GetGameProfile(gameId);
        if (profile is not null)
        {
            profile.ApplyTo(copy, gameId);
        }
        else if (AutoGameFixes
            && !string.IsNullOrWhiteSpace(gameId)
            && ResolveGameConfigRecommendation(gameId) is { } recommendation)
        {
            var timingChanged = false;
            if (recommendation.ArmTiming is { } armTiming)
            {
                copy.ArmTiming = armTiming;
                timingChanged = true;
            }

            if (recommendation.CelTiming is { } celTiming)
            {
                copy.CelTiming = celTiming;
                timingChanged = true;
            }

            if (recommendation.Overscan is { } overscan)
            {
                copy.SetOverscan(overscan);
            }

            if (timingChanged)
            {
                copy.Profile = EmulationProfiles.Detect(copy.CreateEmulatorTuning());
            }
        }

        if (gameOverride is not null)
        {
            gameOverride.ApplyTo(copy, NormalizeGameId(gameId!));
        }

        if (copy.TrueHighResolution)
        {
            copy.HighResolution = true;
        }

        return copy;
    }

    /// <summary>Gets the per-game timing profile, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The profile, or <see langword="null"/> when the game uses global options.</returns>
    public GameProfile? GetGameProfile(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, GameProfile profile) in GameProfiles)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game timing profile.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="profile">Profile, or <see langword="null"/> to restore global options.</param>
    public void SetGameProfile(string gameId, GameProfile? profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in GameProfiles.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                GameProfiles.Remove(id);
            }
        }

        if (profile is not null)
        {
            GameProfiles[normalized] = profile;
        }
    }

    /// <summary>Gets the safe per-game override, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The override, or <see langword="null"/> when the game uses global settings.</returns>
    public GameSettingsOverride? GetGameSettingsOverride(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, GameSettingsOverride value) in GameOverrides)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Sets or removes the safe per-game override.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="value">Override, or <see langword="null"/> to restore global settings.</param>
    public void SetGameSettingsOverride(string gameId, GameSettingsOverride? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in GameOverrides.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                GameOverrides.Remove(id);
            }
        }

        if (value is not null && value.HasAny)
        {
            GameOverrides[normalized] = value;
        }
    }

    /// <summary>Gets the per-game input profile, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The profile, or <see langword="null"/> when the game uses global bindings.</returns>
    public InputProfile? GetInputProfile(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, InputProfile profile) in InputProfiles)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game input profile.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="profile">Profile, or <see langword="null"/> to restore global bindings.</param>
    public void SetInputProfile(string gameId, InputProfile? profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in InputProfiles.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                InputProfiles.Remove(id);
            }
        }

        if (profile is not null)
        {
            InputProfiles[normalized] = profile;
        }
    }

    /// <summary>Resolves the input profile for a game, falling back to the global profile.</summary>
    /// <param name="gameId">4DO game ID, or <see langword="null"/>.</param>
    /// <returns>The per-game profile when present, otherwise <see cref="Input"/>.</returns>
    public InputProfile ResolveInputProfile(string? gameId)
    {
        return GetInputProfile(gameId) ?? Input;
    }

    /// <summary>Gets the per-game disc-patch profile, if one is configured.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns>The profile, or <see langword="null"/> when no patch was saved for the game.</returns>
    public DiscPatchProfile? GetDiscPatchProfile(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return null;
        }

        var normalized = NormalizeGameId(gameId);
        foreach ((var id, DiscPatchProfile profile) in DiscPatchProfiles)
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        return null;
    }

    /// <summary>Sets or removes a per-game disc-patch profile.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <param name="profile">Profile, or <see langword="null"/> to remove it.</param>
    public void SetDiscPatchProfile(string gameId, DiscPatchProfile? profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var normalized = NormalizeGameId(gameId);
        foreach (var id in DiscPatchProfiles.Keys.ToArray())
        {
            if (string.Equals(NormalizeGameId(id), normalized, StringComparison.Ordinal))
            {
                DiscPatchProfiles.Remove(id);
            }
        }

        if (profile is not null)
        {
            DiscPatchProfiles[normalized] = profile;
        }
    }

    /// <summary>Applies a game's stored timing profile to the global settings.</summary>
    /// <param name="gameId">4DO game ID, case-insensitive.</param>
    /// <returns><see langword="true"/> when a profile was found and applied.</returns>
    public bool ApplyGameProfile(string? gameId)
    {
        GameProfile? profile = GetGameProfile(gameId);
        if (profile is null)
        {
            return false;
        }

        profile.ApplyTo(this, gameId);
        return true;
    }

    /// <summary>Resolves the fix-mode bits for a game, honoring per-game overrides.</summary>
    /// <param name="gameId">4DO game ID, or <see langword="null"/> when no disc is loaded.</param>
    /// <returns>The override when present, the database mapping when automatic fixes are enabled, or none.</returns>
    public FixMode ResolveFixMode(string? gameId)
    {
        FixMode? overrideMode = GetFixModeOverride(gameId);
        return overrideMode ?? (AutoGameFixes ? GameCompatibility.ForGameId(gameId).FixMode : FixMode.None);
    }

    /// <summary>Resolves and validates the configured ARM clock in hertz.</summary>
    /// <returns>The clock derived from <see cref="CpuClockMultiplier"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the multiplier is outside 0.5x-4x.</exception>
    public int ResolveArmClock()
    {
        if (!double.IsFinite(CpuClockMultiplier) || CpuClockMultiplier < 0.5 || CpuClockMultiplier > 4.0)
        {
            throw new ArgumentOutOfRangeException(
                paramName: null,
                actualValue: CpuClockMultiplier,
                message: "The CPU clock multiplier must be between 0.5 and 4.0.");
        }

        return (int)Math.Round(EmulatorConstants.ArmClock * CpuClockMultiplier);
    }

    /// <summary>Creates a machine tuning record from the configured machine options.</summary>
    /// <returns>A validated tuning record with the configured level; the caller adds per-game fixes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the CPU clock multiplier is outside 0.5x-4x.</exception>
    /// <exception cref="MachineOptionValidationException">Thrown when a machine option is unknown.</exception>
    public EmulatorTuning CreateEmulatorTuning()
    {
        var tuning = new EmulatorTuning
        {
            ArmClock = ResolveArmClock(),
            Region = Region,
            ArmTiming = ArmTiming,
            ClioTimers = ClioTimers,
            CelTiming = CelTiming,
            CdromTiming = CdromTiming,
            CdSpeed = CdSpeed,
            MemoryConfiguration = MemoryConfiguration,
            RandomSeed = RandomSeed,
            CpuBackend = CpuBackend,
            HighResolution = HighResolution,
            TrueHighResolution = TrueHighResolution,
            OperaDipir = OperaDipir,
            OperaSoftReset = OperaSoftReset,
            SwiHle = SwiHle,
        };
        tuning.Validate();
        return tuning;
    }

    /// <summary>Applies a timing profile to the individual emulation options.</summary>
    /// <param name="profile">Profile to apply.</param>
    /// <remarks>
    /// <see cref="EmulationProfile.Custom"/> leaves the current options unchanged. The
    /// profile never changes the per-game fixes, high-resolution mode, or random seed.
    /// </remarks>
    public void ApplyProfile(EmulationProfile profile)
    {
        EmulationProfiles.Validate(profile);
        if (profile == EmulationProfile.Custom)
        {
            Profile = EmulationProfile.Custom;
            return;
        }

        EmulatorTuning applied = EmulationProfiles.Apply(profile);
        ArmTiming = applied.ArmTiming;
        ClioTimers = applied.ClioTimers;
        CelTiming = applied.CelTiming;
        CdromTiming = applied.CdromTiming;
        CdSpeed = applied.CdSpeed;
        CpuClockMultiplier = applied.ArmClock / (double)EmulatorConstants.ArmClock;
        Profile = profile;
    }

    /// <summary>Detects which timing profile the current individual options match.</summary>
    /// <returns>The matching profile, or <see cref="EmulationProfile.Custom"/>.</returns>
    public EmulationProfile DetectProfile()
    {
        var tuning = new EmulatorTuning
        {
            ArmTiming = ArmTiming,
            ClioTimers = ClioTimers,
            CelTiming = CelTiming,
            CdromTiming = CdromTiming,
            CdSpeed = CdSpeed,
            ArmClock = ResolveArmClock(),
        };
        return EmulationProfiles.Detect(tuning);
    }

    /// <summary>Gets the renderer settings derived from this configuration.</summary>
    /// <param name="gameId">Current disc game ID, or <see langword="null"/> to use the global filter.</param>
    /// <returns>A validated renderer settings record.</returns>
    public RendererSettings ToRendererSettings(string? gameId = null)
    {
        AppSettings effective = CreateEffectiveForGame(gameId);
        var settings = new RendererSettings
        {
            Filter = effective.ResolveFilter(gameId),
            Aspect = effective.Aspect,
            CustomAspect = effective.CustomAspect,
            // VRR presentation deliberately avoids a blocking swap interval; the
            // compositor loop and the display/driver own the cadence.
            Vsync = effective.Vsync && !effective.Vrr,
            IntegerScale = IntegerScale,
            FrameInterpolation = effective.ResolveFrameInterpolation(),
            Bloom = Bloom,
            FsrSharpness = FsrSharpness,
            OutputResolution = effective.OutputResolution,
            VoidAreaColor = ParseColorArgb(ResolveVoidAreaColor()),
            VoidPattern = effective.ResolveVoidAreaPattern(),
        };
        settings.Validate();
        return settings;
    }
}
