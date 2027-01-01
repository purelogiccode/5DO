using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host.M2;
using FiveDo.Host.Osd;
using FiveDo.Host.Rewind;
using FiveDo.Input;
using FiveDo.Platform;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>Describes the on-disk state of a settings file.</summary>
/// <param name="Exists">Whether the file exists.</param>
/// <param name="Valid">Whether the file is valid JSON with a readable schema version.</param>
/// <param name="Version">The schema version in the file, or 0 when missing or invalid.</param>
/// <param name="Error">The parse error when <paramref name="Valid"/> is false.</param>
public sealed record SettingsFileInfo(bool Exists, bool Valid, int Version, string? Error);

/// <summary>
/// Loads and saves <see cref="AppSettings"/> as JSON, preferring an atomic replace.
/// </summary>
public static class AppSettingsStore
{
    /// <summary>Gets the default settings directory under the user's local application data.</summary>
    /// <remarks>
    /// Portable mode and <c>FIVEDO_DATA_DIR</c> are resolved by
    /// <see cref="PortablePaths.DataDirectory"/>.
    /// </remarks>
    public static string DefaultDirectory => PortablePaths.DataDirectory;

    /// <summary>Gets the default settings file path.</summary>
    public static string DefaultPath => Path.Combine(DefaultDirectory, "settings.json");

    /// <summary>Gets the active profile's per-game configuration directory.</summary>
    public static string GameConfigsDirectory =>
        Path.Combine(DefaultDirectory, GameConfigStore.DirectoryName);

    /// <summary>Gets the per-game configuration folder or a game's JSON file path.</summary>
    /// <param name="gameId">Game ID, or null/empty to return the folder.</param>
    /// <returns>The configuration folder or the game's editable JSON path.</returns>
    public static string GetGameConfigPath(string? gameId)
    {
        return GetGameConfigPath(gameId, settingsPath: null);
    }

    /// <summary>Gets a game's JSON configuration path beside a settings file.</summary>
    /// <param name="gameId">Game ID.</param>
    /// <param name="settingsPath">Settings file path, or null for the active default settings file.</param>
    /// <returns>The game's editable JSON configuration path.</returns>
    public static string GetGameConfigPath(string? gameId, string? settingsPath)
    {
        string directory = string.IsNullOrWhiteSpace(settingsPath)
            ? GameConfigsDirectory
            : GameConfigStore.GetDirectoryForSettingsPath(settingsPath);
        return string.IsNullOrWhiteSpace(gameId)
            ? directory
            : GameConfigStore.GetConfigPath(directory, gameId);
    }

    /// <summary>Lists named configuration profiles under the data directory.</summary>
    /// <param name="profilesDirectory">Optional explicit profiles directory for tests and tools.</param>
    /// <returns>Profile names sorted case-insensitively; only profiles with a settings file are returned.</returns>
    public static IReadOnlyList<string> ListProfiles(string? profilesDirectory = null)
    {
        var directory = profilesDirectory ?? PortablePaths.ProfilesDirectory;
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory.GetDirectories(directory)
            .Where(profile => File.Exists(Path.Combine(profile, "settings.json")))
            .Select(Path.GetFileName)
            .OfType<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Gets the settings path for a named configuration profile.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="profilesDirectory">Optional explicit profiles directory for tests and tools.</param>
    /// <returns>The absolute settings path; the directory is not created.</returns>
    public static string GetProfilePath(string name, string? profilesDirectory = null)
    {
        var normalized = PortablePaths.NormalizeProfileName(name);
        return Path.Combine(profilesDirectory ?? PortablePaths.ProfilesDirectory, normalized, "settings.json");
    }

    /// <summary>Describes a settings file without applying migrations.</summary>
    /// <param name="path">Settings path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <returns>Existence, JSON validity, schema version, and the parse error when invalid.</returns>
    public static SettingsFileInfo Inspect(string? path = null)
    {
        var resolved = path ?? DefaultPath;
        if (!File.Exists(resolved))
        {
            return new SettingsFileInfo(false, false, 0, "Settings file not found.");
        }

        try
        {
            var json = File.ReadAllText(resolved);
            AppSettings settings = JsonSerializer.Deserialize(
                json,
                AppSettingsJsonContext.Default.AppSettings)
                ?? throw new JsonException("The settings file root must be a JSON object.");
            return new SettingsFileInfo(true, true, settings.SettingsVersion, null);
        }
        catch (JsonException exception)
        {
            return new SettingsFileInfo(true, false, 0, exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new SettingsFileInfo(true, false, 0, exception.Message);
        }
    }

    /// <summary>Loads, normalizes, and rewrites a settings file at the current schema version.</summary>
    /// <param name="path">Settings path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The schema version read before migration.</returns>
    /// <exception cref="FileNotFoundException">The settings file does not exist.</exception>
    /// <exception cref="InvalidDataException">The settings file is not valid JSON.</exception>
    /// <exception cref="IOException">The migrated settings file could not be written.</exception>
    public static int Migrate(string? path = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? DefaultPath;
        SettingsFileInfo info = Inspect(resolved);
        if (!info.Exists)
        {
            throw new FileNotFoundException("Settings file not found.", resolved);
        }

        if (!info.Valid)
        {
            throw new InvalidDataException($"Settings file is not valid JSON: {info.Error}");
        }

        AppSettings settings = Load(resolved, log);
        if (!Save(settings, resolved, log))
        {
            throw new IOException($"Settings file '{resolved}' could not be written.");
        }

        return info.Version;
    }

    /// <summary>Loads settings, creating defaults when the file does not exist or is invalid.</summary>
    /// <param name="path">Settings path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The loaded or default settings.</returns>
    public static AppSettings Load(string? path = null, IAppLogger? logger = null)
    {
        return Load(path, includeGameConfigs: true, logger);
    }

    /// <summary>Loads settings and optionally the sibling per-game configuration directory.</summary>
    /// <param name="path">Settings path, or null for the default settings file.</param>
    /// <param name="includeGameConfigs">
    /// Whether to load, migrate, or seed <c>game-configs</c> beside <paramref name="path"/>.
    /// Profile import passes <see langword="false"/> so an arbitrary JSON file cannot read
    /// or write a sibling config folder.
    /// </param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The loaded or default settings.</returns>
    public static AppSettings Load(string? path, bool includeGameConfigs, IAppLogger? logger = null)
    {
        return Load(
            path,
            SecureTokenStore.Default,
            SecureTokenStore.DefaultWebApiKey,
            includeGameConfigs,
            logger);
    }

    /// <summary>Attempts to load a settings file, rejecting malformed or non-settings JSON.</summary>
    /// <param name="path">Settings path, or null for the default settings file.</param>
    /// <param name="settings">Loaded settings when successful.</param>
    /// <param name="includeGameConfigs">Whether to load sibling per-game config files.</param>
    /// <param name="logger">Optional logger.</param>
    /// <returns><see langword="true"/> when the file is a readable 5DO settings document.</returns>
    public static bool TryLoad(
        string? path,
        out AppSettings settings,
        bool includeGameConfigs = true,
        IAppLogger? logger = null)
    {
        settings = new AppSettings();
        var resolved = path ?? DefaultPath;
        if (!File.Exists(resolved))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(resolved);
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !HasSettingsShape(document.RootElement))
            {
                return false;
            }

            settings = Load(path, includeGameConfigs, logger);
            return true;
        }
        catch (Exception exception) when (exception is JsonException
            or IOException
            or UnauthorizedAccessException
            or InvalidDataException)
        {
            return false;
        }
    }

    internal static AppSettings Load(
        string? path,
        SecureTokenStore tokenStore,
        SecureTokenStore? webApiKeyStore = null,
        bool includeGameConfigs = true,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(tokenStore);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        webApiKeyStore ??= SecureTokenStore.DefaultWebApiKey;
        var resolved = path ?? DefaultPath;
        if (!File.Exists(resolved))
        {
            AppSettings defaults = CreateDefaultsWithSecrets(tokenStore, webApiKeyStore);
            if (includeGameConfigs)
            {
                LoadGameConfigs(defaults, resolved, log);
            }

            return defaults;
        }

        try
        {
            var json = File.ReadAllText(resolved);
            bool selfContainedExport = HasExportedGameConfigs(json);
            bool loadSiblingGameConfigs = includeGameConfigs && !selfContainedExport;
            AppSettings settings = JsonSerializer.Deserialize(
                json,
                AppSettingsJsonContext.Default.AppSettings)
                ?? throw new JsonException("The settings file root must be a JSON object.");
            ApplyLegacyPerGameSettings(json, settings);
            int loadedVersion = settings.SettingsVersion;
            if (settings.SettingsVersion > AppSettings.CurrentVersion)
            {
                int fileVersion = settings.SettingsVersion;
                if (TryBackupNewerSchemaFile(resolved, fileVersion, log))
                {
                    log.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Settings file {resolved} uses schema version {fileVersion}; this build supports version {AppSettings.CurrentVersion}. The original was preserved as {GetNewerSchemaBackupPath(resolved, fileVersion)}."));
                }
                else
                {
                    log.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Settings file {resolved} uses schema version {fileVersion}; this build supports version {AppSettings.CurrentVersion}. The original could not be backed up."));
                }
            }

            ApplyLegacyRendererPreference(json, settings);
            ApplyLegacyLibraryViewMode(json, settings);
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.Language = string.IsNullOrWhiteSpace(settings.Language)
                ? "system"
                : settings.Language.Trim();
            settings.OdeRoot = NormalizeText(settings.OdeRoot);
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.Input ??= InputProfile.CreateDefault();
            settings.Input.Normalize();
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.InputProfiles ??= new Dictionary<string, InputProfile>(StringComparer.Ordinal);
            foreach ((var id, InputProfile profile) in settings.InputProfiles.ToArray())
            {
                if (string.IsNullOrWhiteSpace(id) || profile is null)
                {
                    settings.InputProfiles.Remove(id);
                    continue;
                }

                profile.Normalize();
            }

            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.M2Input ??= M2InputConfig.CreateDefault();
            settings.M2Input.Normalize();
            settings.InputDevices = AppSettings.NormalizeInputDevices(settings.InputDevices).ToList();
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.BiosOverrides ??= new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in settings.BiosOverrides.Keys.ToArray())
            {
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(settings.BiosOverrides[key]))
                {
                    settings.BiosOverrides.Remove(key);
                }
            }

            // JSON can deserialize null lists and dictionaries despite the non-nullable
            // annotations. Normalize them before any Count/Any/TryGetValue caller runs.
            settings.RecentDiscs = NormalizeStringList(settings.RecentDiscs);
            settings.LibraryFolders = NormalizeStringList(settings.LibraryFolders);
            // JSON can deserialize null dictionaries despite the non-nullable annotations.
            // ReSharper disable NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.FixModeOverrides ??= new Dictionary<string, FixMode>(StringComparer.Ordinal);
            settings.FilterOverrides ??= new Dictionary<string, VideoFilter>(StringComparer.Ordinal);
            settings.RegionOverrides ??= new Dictionary<string, VideoRegion>(StringComparer.Ordinal);
            // ReSharper restore NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            if (!double.IsFinite(settings.CpuClockMultiplier)
                || settings.CpuClockMultiplier < 0.5
                || settings.CpuClockMultiplier > 4.0)
            {
                settings.CpuClockMultiplier = 1.0;
            }

            if (!float.IsFinite(settings.CdAudioVolume) || settings.CdAudioVolume is < 0 or > 1)
            {
                settings.CdAudioVolume = 0.8f;
            }

            settings.AutoSaveIntervalSeconds = settings.AutoSaveIntervalSeconds <= 0
                ? AppSettings.DefaultAutoSaveIntervalSeconds
                : settings.ResolveAutoSaveIntervalSeconds();

            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.GameProfiles ??= new Dictionary<string, GameProfile>(StringComparer.Ordinal);
            foreach ((var id, GameProfile profile) in settings.GameProfiles.ToArray())
            {
                if (string.IsNullOrWhiteSpace(id) || profile is null)
                {
                    settings.GameProfiles.Remove(id);
                    continue;
                }

                profile.Normalize();
            }

            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.DiscPatchProfiles ??= new Dictionary<string, DiscPatchProfile>(StringComparer.Ordinal);
            foreach ((var id, DiscPatchProfile profile) in settings.DiscPatchProfiles.ToArray())
            {
                if (string.IsNullOrWhiteSpace(id) || profile is null)
                {
                    settings.DiscPatchProfiles.Remove(id);
                    continue;
                }

                profile.GameName = NormalizeText(profile.GameName);
                profile.PatchPath = NormalizeText(profile.PatchPath);
                profile.OutputPath = NormalizeText(profile.OutputPath);
                profile.SourceSha256 = NormalizeText(profile.SourceSha256);
                profile.TargetSha256 = NormalizeText(profile.TargetSha256);
            }

            if (!Enum.IsDefined(settings.Renderer))
            {
                settings.Renderer = VideoRendererKind.OpenGl;
            }

            if (!Enum.IsDefined(settings.LibraryViewMode))
            {
                settings.LibraryViewMode = LibraryViewMode.Grid;
            }

            if (!Enum.IsDefined(settings.UiTheme))
            {
                settings.UiTheme = UiTheme.Dark;
            }

            if (!Enum.IsDefined(settings.Filter))
            {
                settings.Filter = VideoFilter.SharpBilinear;
            }

            if (!Enum.IsDefined(settings.Aspect))
            {
                settings.Aspect = AspectMode.FourThree;
            }

            if (!Enum.IsDefined(settings.Deinterlace))
            {
                settings.Deinterlace = DeinterlaceMode.Auto;
            }

            if (!Enum.IsDefined(settings.FrameSkip))
            {
                settings.FrameSkip = FrameSkipMode.Auto;
            }

            if (!Enum.IsDefined(settings.ScreenshotFormat))
            {
                settings.ScreenshotFormat = ScreenshotFormat.Png;
            }

            if (!double.IsFinite(settings.CustomAspect) || settings.CustomAspect <= 0)
            {
                settings.CustomAspect = 4.0 / 3.0;
            }

            if (!float.IsFinite(settings.Bloom) || settings.Bloom is < 0 or > 1)
            {
                settings.Bloom = 0.35f;
            }

            if (!float.IsFinite(settings.FsrSharpness) || settings.FsrSharpness is < 0 or > 1)
            {
                settings.FsrSharpness = 0.8f;
            }

            if (settings.Renderer == VideoRendererKind.Direct3D11 && !OperatingSystem.IsWindows())
            {
                settings.Renderer = VideoRendererKind.OpenGl;
            }

            if (!Enum.IsDefined(settings.Profile))
            {
                settings.Profile = EmulationProfile.Compatible;
            }

            if (!Enum.IsDefined(settings.Region))
            {
                settings.Region = VideoRegion.Ntsc;
            }

            settings.WindowWidth = Math.Clamp(settings.WindowWidth, 640, 10000);
            settings.WindowHeight = Math.Clamp(settings.WindowHeight, 480, 10000);
            settings.SaveSlotCount = Math.Clamp(settings.SaveSlotCount, 1, 100);
            settings.RewindSeconds = Math.Clamp(settings.RewindSeconds, RewindOptions.MinSeconds, RewindOptions.MaxSeconds);
            settings.FastForwardMultiplier = Math.Clamp(settings.FastForwardMultiplier, 2, 10);
            settings.Volume = float.IsFinite(settings.Volume)
                ? Math.Clamp(settings.Volume, 0f, 1f)
                : 1f;
            settings.UiScale = Math.Clamp(settings.UiScale, AppSettings.MinUiScale, AppSettings.MaxUiScale);
            settings.OverlayOpacity = double.IsFinite(settings.OverlayOpacity)
                ? Math.Clamp(settings.OverlayOpacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity)
                : 0.85;
            settings.OverlayScale = double.IsFinite(settings.OverlayScale)
                ? Math.Clamp(settings.OverlayScale, AppSettings.MinOverlayScale, AppSettings.MaxOverlayScale)
                : 1.0;
            settings.OverlayOffsetX = double.IsFinite(settings.OverlayOffsetX)
                ? Math.Clamp(settings.OverlayOffsetX, -AppSettings.MaxOverlayOffset, AppSettings.MaxOverlayOffset)
                : 0;
            settings.OverlayOffsetY = double.IsFinite(settings.OverlayOffsetY)
                ? Math.Clamp(settings.OverlayOffsetY, -AppSettings.MaxOverlayOffset, AppSettings.MaxOverlayOffset)
                : 0;
            settings.FullscreenMonitor = Math.Max(settings.FullscreenMonitor, -1);
            settings.InputDisplayPlayer = Math.Clamp(settings.InputDisplayPlayer, 1, 6);
            settings.RunAheadFrames = Math.Clamp(settings.RunAheadFrames, 0, AppSettings.MaxRunAheadFrames);
            settings.FrameDelayFrames = Math.Clamp(settings.FrameDelayFrames, 0, AppSettings.MaxFrameDelayFrames);
            settings.AudioBufferMilliseconds = Math.Clamp(settings.AudioBufferMilliseconds, 20, 500);
            settings.GdbStubPort = settings.GdbStubPort is >= AppSettings.MinGdbStubPort
                and <= AppSettings.MaxGdbStubPort
                ? settings.GdbStubPort
                : AppSettings.DefaultGdbStubPort;
            settings.AudioSyncMilliseconds = Math.Clamp(
                settings.AudioSyncMilliseconds,
                AppSettings.MinAudioSyncMilliseconds,
                AppSettings.MaxAudioSyncMilliseconds);
            settings.AudioTimeStretchMaxSpeed = Math.Clamp(
                settings.AudioTimeStretchMaxSpeed,
                AppSettings.MinAudioTimeStretchMaxSpeed,
                AppSettings.MaxAudioTimeStretchMaxSpeed);
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.AudioDevice ??= string.Empty;
            settings.AudioDevice = settings.AudioDevice.Trim();
            settings.PointerPort = Math.Clamp(settings.PointerPort, 0, PbusEncoder.MaxPorts);
            if (settings.ActiveInputDevices is { } activeDevices)
            {
                settings.ActiveInputDevices = Math.Clamp(activeDevices, 0, PbusEncoder.MaxPorts);
            }
            settings.PointerScale = double.IsFinite(settings.PointerScale)
                ? Math.Clamp(settings.PointerScale, 0.5, 2.0)
                : 1.0;
            settings.PointerOffsetX = Math.Clamp(settings.PointerOffsetX, -160, 160);
            settings.PointerOffsetY = Math.Clamp(settings.PointerOffsetY, -120, 120);
            settings.OverscanPixels = Math.Clamp(settings.OverscanPixels, 0, 32);
            settings.OverscanLeft = Math.Clamp(settings.OverscanLeft, 0, CropInsets.MaxPixels);
            settings.OverscanTop = Math.Clamp(settings.OverscanTop, 0, CropInsets.MaxPixels);
            settings.OverscanRight = Math.Clamp(settings.OverscanRight, 0, CropInsets.MaxPixels);
            settings.OverscanBottom = Math.Clamp(settings.OverscanBottom, 0, CropInsets.MaxPixels);
            settings.VideoBorderPixels = Math.Clamp(settings.VideoBorderPixels, 0, 64);
            if (!double.IsFinite(settings.LibraryCardSize)
                || settings.LibraryCardSize is < AppSettings.MinLibraryCardSize
                    or > AppSettings.MaxLibraryCardSize)
            {
                settings.LibraryCardSize = AppSettings.DefaultLibraryCardSize;
            }
            if (settings.DisplayRefreshRate != 0
                && settings.DisplayRefreshRate is < AppSettings.MinDisplayRefreshRate
                    or > AppSettings.MaxDisplayRefreshRate)
            {
                settings.DisplayRefreshRate = AppSettings.DefaultDisplayRefreshRate;
            }

            settings.CoverCatalogUrl = CoverDefaults.NormalizeCatalogUrl(settings.CoverCatalogUrl);
            settings.CoverFuzzyThreshold = CoverDefaults.ClampFuzzyThreshold(settings.CoverFuzzyThreshold);
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.VoidAreaColor ??= AppSettings.DefaultVoidAreaColor;
            settings.VoidAreaColor = AppSettings.IsValidColor(settings.VoidAreaColor)
                ? settings.VoidAreaColor
                : AppSettings.DefaultVoidAreaColor;
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.VoidAreaPattern ??= AppSettings.DefaultVoidAreaPattern;
            settings.VoidAreaPattern = settings.ResolveVoidAreaPattern().ToString();
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.Mp4Quality ??= AppSettings.DefaultMp4Quality;
            settings.Mp4Quality = settings.ResolveMp4Quality().ToString();
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.Mp4Codec ??= AppSettings.DefaultMp4Codec;
            settings.Mp4Codec = settings.ResolveMp4Codec().ToString();
            settings.Mp4BitrateKbps = settings.ResolveMp4BitrateKbps();
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.Mp4Resolution ??= AppSettings.DefaultMp4Resolution;
            settings.Mp4Resolution = settings.ResolveMp4Resolution().ToString();
            settings.Mp4FrameRate = settings.ResolveMp4FrameRate();
            settings.GifFrameRate = settings.ResolveGifFrameRate();

            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.InputDeviceOverrides ??= new Dictionary<string, IList<string>>(StringComparer.Ordinal);
            foreach (var key in settings.InputDeviceOverrides.Keys.ToArray())
            {
                settings.InputDeviceOverrides[key] = AppSettings.NormalizeInputDevices(
                        settings.InputDeviceOverrides[key])
                    .ToList();
            }

            // JSON can deserialize null dictionaries and null override values. Repair
            // them here so a hand-edited or partially written file cannot crash the
            // per-game settings page.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            settings.GameOverrides ??= new Dictionary<string, GameSettingsOverride>(StringComparer.Ordinal);
            foreach (var key in settings.GameOverrides.Keys.ToArray())
            {
                GameSettingsOverride? value = settings.GameOverrides[key];
                // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                if (value is null)
                {
                    settings.GameOverrides.Remove(key);
                    continue;
                }

                value.Normalize();
                if (!value.HasAny)
                {
                    settings.GameOverrides.Remove(key);
                }
            }

            if (loadedVersion < 10)
            {
                // The old automatic gun-only seed shadowed the curated joypad-plus-gun
                // layouts. Run this only for files written before schema 10 so a later
                // explicit gun-only choice is preserved.
                settings.MigrateLegacyInputDeviceOverrides();
            }

            if (!Enum.IsDefined(settings.ArmTiming))
            {
                settings.ArmTiming = ArmTimingMode.FreeDoCompatible;
            }

            if (!Enum.IsDefined(settings.ClioTimers))
            {
                settings.ClioTimers = ClioTimerMode.FreeDoCompatible;
            }

            if (!Enum.IsDefined(settings.CelTiming))
            {
                settings.CelTiming = CelTimingMode.FreeDoCompatible;
            }

            if (!Enum.IsDefined(settings.CdromTiming))
            {
                settings.CdromTiming = CdromTimingMode.FreeDoCompatible;
            }

            if (!Enum.IsDefined(settings.CdSpeed))
            {
                settings.CdSpeed = CdSpeed.X2;
            }

            if (!Enum.IsDefined(settings.MemoryConfiguration))
            {
                settings.MemoryConfiguration = MemoryConfiguration.Dram2MbVram1Mb;
            }

            if (!Enum.IsDefined(settings.CpuBackend))
            {
                settings.CpuBackend = CpuBackendKind.Interpreter;
            }

            if (!Enum.IsDefined(settings.NvramStorageMode))
            {
                settings.NvramStorageMode = NvramStorageMode.Global;
            }

            if (settings.NvramVersion is < NvramLayout.MinVersion or > NvramLayout.MaxVersion)
            {
                settings.NvramVersion = NvramLayout.MinVersion;
            }

            if (!Enum.IsDefined(settings.OsdPosition))
            {
                settings.OsdPosition = OsdPosition.TopRight;
            }

            if (!double.IsFinite(settings.OsdOpacity) || settings.OsdOpacity is < 0.1 or > 1.0)
            {
                settings.OsdOpacity = 0.9;
            }

            if (settings.OsdDurationMilliseconds is < OsdOptions.MinDurationMilliseconds
                or > OsdOptions.MaxDurationMilliseconds)
            {
                settings.OsdDurationMilliseconds = 2200;
            }

            // The profile is a convenience label over the individual options. Keep an explicit
            // Custom selection, but correct a stale named profile so hand-edited or older
            // settings cannot report a profile they do not match.
            EmulationProfile detectedProfile = settings.DetectProfile();
            if (settings.Profile != EmulationProfile.Custom && detectedProfile != settings.Profile)
            {
                settings.Profile = detectedProfile;
            }

            settings.SettingsVersion = AppSettings.CurrentVersion;
            if (loadSiblingGameConfigs)
            {
                LoadGameConfigs(settings, resolved, log);
            }

            // The token moved out of settings.json. Prefer an existing secure value,
            // otherwise migrate a legacy plaintext value and rewrite the file without it.
            string? legacyToken = TryReadLegacyToken(json);
            string? secureToken = tokenStore.Load();
            settings.RetroAchievementsToken = !string.IsNullOrWhiteSpace(secureToken)
                ? secureToken
                : legacyToken ?? string.Empty;
            settings.RetroAchievementsWebApiKey = webApiKeyStore.Load() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(legacyToken))
            {
                bool migrated = !string.IsNullOrWhiteSpace(settings.RetroAchievementsToken)
                    && tokenStore.Save(settings.RetroAchievementsToken);
                if (!migrated)
                {
                    log.WithoutBugReport().Warning(
                        "The legacy RetroAchievements token could not be moved to a secure store; "
                        + "it will not persist after this session.");
                }

                try
                {
                    _ = Save(
                        settings,
                        resolved,
                        tokenStore,
                        webApiKeyStore,
                        persistGameConfigs: loadSiblingGameConfigs,
                        logger: log);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    log.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The settings file {resolved} could not be rewritten without the legacy token."),
                        exception);
                }
            }

            return settings;
        }
        catch (JsonException exception)
        {
            TryBackupInvalidFile(resolved, log);
            log.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Settings file {resolved} is invalid; using defaults."),
                exception);
            AppSettings defaults = CreateDefaultsWithSecrets(tokenStore, webApiKeyStore);
            if (includeGameConfigs)
            {
                LoadGameConfigs(defaults, resolved, log);
            }

            return defaults;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryBackupInvalidFile(resolved, log);
            log.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Settings file {resolved} could not be read; using defaults."),
                exception);
            AppSettings defaults = CreateDefaultsWithSecrets(tokenStore, webApiKeyStore);
            if (includeGameConfigs)
            {
                LoadGameConfigs(defaults, resolved, log);
            }

            return defaults;
        }
    }

    /// <summary>
    /// Writes a self-contained settings export JSON without touching a sibling
    /// <c>game-configs</c> directory. Per-game overrides, profiles, input profiles, and
    /// disc-patch records are included in the export document.
    /// </summary>
    /// <param name="settings">Settings to export.</param>
    /// <param name="path">Destination path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the file was written; otherwise <see langword="false"/>.</returns>
    public static bool ExportSettings(
        AppSettings settings,
        string? path = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? DefaultPath;
        string globalJson = JsonSerializer.Serialize(
            settings,
            AppSettingsJsonContext.Default.AppSettings);
        string legacyJson = JsonSerializer.Serialize(
            GameConfigStore.BuildLegacyExport(settings),
            AppSettingsJsonContext.Default.LegacyPerGameSettingsData);
        if (JsonNode.Parse(globalJson) is not JsonObject root
            || JsonNode.Parse(legacyJson) is not JsonObject legacy)
        {
            return false;
        }

        foreach ((string key, JsonNode? value) in legacy.ToArray())
        {
            legacy.Remove(key);
            root[key] = value;
        }

        string json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        return AtomicFile.WriteAllText(resolved, json, "settings export", log);
    }

    /// <summary>Creates a game's per-game configuration file when it does not exist.</summary>
    /// <param name="settings">Settings that own the game's configuration values.</param>
    /// <param name="gameId">3DO game ID.</param>
    /// <param name="path">Settings path, or null for the default settings file.</param>
    /// <param name="title">Optional display title for a newly created document.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The per-game configuration file path.</returns>
    /// <exception cref="IOException">Thrown when the file could not be written.</exception>
    public static string EnsureGameConfigFile(
        AppSettings settings,
        string gameId,
        string? path = null,
        string? title = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var resolved = path ?? DefaultPath;
        string directory = GameConfigStore.GetDirectoryForSettingsPath(resolved);
        if (!GameConfigStore.EnsureDocument(settings, directory, gameId, title, log))
        {
            throw new IOException($"The per-game configuration file for {gameId} could not be written.");
        }

        return GameConfigStore.GetConfigPath(directory, gameId);
    }

    private static bool HasSettingsShape(JsonElement root)
    {
        string[] known =
        [
            "SettingsVersion",
            "Renderer",
            "Language",
            "UiTheme",
            "BiosPath",
            "SaveDirectory",
            "LibraryRoots",
            "Input",
            "AudioVolume",
            "HighResolution",
            "WindowWidth",
            "RecentDiscs",
        ];
        foreach (string name in known)
        {
            if (root.TryGetProperty(name, out _))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasExportedGameConfigs(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("GameConfigs", out JsonElement configs)
                && configs.ValueKind == JsonValueKind.Object
                && configs.EnumerateObject().Any();
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void ApplyLegacyPerGameSettings(string json, AppSettings settings)
    {
        LegacyPerGameSettingsData? legacy = JsonSerializer.Deserialize(
            json,
            AppSettingsJsonContext.Default.LegacyPerGameSettingsData);
        if (legacy is null)
        {
            return;
        }

        if (legacy.BiosOverrides is not null)
        {
            settings.BiosOverrides = legacy.BiosOverrides;
        }

        if (legacy.FixModeOverrides is not null)
        {
            settings.FixModeOverrides = legacy.FixModeOverrides;
        }

        if (legacy.FilterOverrides is not null)
        {
            settings.FilterOverrides = legacy.FilterOverrides;
        }

        if (legacy.RegionOverrides is not null)
        {
            settings.RegionOverrides = legacy.RegionOverrides;
        }

        if (legacy.InputDeviceOverrides is not null)
        {
            settings.InputDeviceOverrides = legacy.InputDeviceOverrides;
        }

        if (legacy.GameProfiles is not null)
        {
            settings.GameProfiles = legacy.GameProfiles;
        }

        if (legacy.GameOverrides is not null)
        {
            settings.GameOverrides = legacy.GameOverrides;
        }

        if (legacy.InputProfiles is not null)
        {
            settings.InputProfiles = legacy.InputProfiles;
        }

        if (legacy.DiscPatchProfiles is not null)
        {
            settings.DiscPatchProfiles = legacy.DiscPatchProfiles;
        }

        GameConfigStore.ApplyExportedDocuments(settings, legacy.GameConfigs);
    }

    private static void LoadGameConfigs(
        AppSettings settings,
        string resolvedSettingsPath,
        IAppLogger logger)
    {
        string directory = GameConfigStore.GetDirectoryForSettingsPath(resolvedSettingsPath);
        string? seedDirectory = PathsEqual(resolvedSettingsPath, DefaultPath)
            ? GameConfigStore.GetApplicationSeedDirectory()
            : null;
        GameConfigStore.LoadInto(settings, directory, seedDirectory, logger);
    }

    private static AppSettings CreateDefaultsWithSecrets(
        SecureTokenStore tokenStore,
        SecureTokenStore webApiKeyStore)
    {
        var defaults = new AppSettings { SettingsVersion = AppSettings.CurrentVersion };
        defaults.RetroAchievementsToken = tokenStore.Load() ?? string.Empty;
        defaults.RetroAchievementsWebApiKey = webApiKeyStore.Load() ?? string.Empty;
        return defaults;
    }

    private static string NormalizeText(string? value) => value?.Trim() ?? string.Empty;

    private static List<string> NormalizeStringList(IList<string>? values)
    {
        if (values is null)
        {
            return [];
        }

        return values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void TryBackupInvalidFile(string path, IAppLogger logger)
    {
        try
        {
            var timestamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture);
            File.Copy(path, $"{path}.invalid-{timestamp}.bak", overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Could not back up the invalid settings file {path}."),
                exception);
        }
    }

    private static string GetNewerSchemaBackupPath(string path, int version)
    {
        return $"{path}.v{version}.bak";
    }

    private static bool TryBackupNewerSchemaFile(string path, int version, IAppLogger logger)
    {
        try
        {
            File.Copy(path, GetNewerSchemaBackupPath(path, version), overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Could not back up the newer settings file {path}."),
                exception);
            return false;
        }
    }

    private static void ApplyLegacyRendererPreference(string json, AppSettings settings)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object
            && !root.TryGetProperty(nameof(AppSettings.Renderer), out _)
            && root.TryGetProperty("PreferOpenGl", out JsonElement preferOpenGl)
            && preferOpenGl.ValueKind == JsonValueKind.False)
        {
            settings.Renderer = VideoRendererKind.Software;
        }
    }

    private static void ApplyLegacyLibraryViewMode(string json, AppSettings settings)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object
            && !root.TryGetProperty(nameof(AppSettings.LibraryViewMode), out _)
            && root.TryGetProperty("LibraryGridView", out JsonElement gridView)
            && gridView.ValueKind == JsonValueKind.False)
        {
            settings.LibraryViewMode = LibraryViewMode.List;
        }
    }

    /// <summary>Saves settings, preferring an atomic replace.</summary>
    /// <param name="settings">Settings to save.</param>
    /// <param name="path">Settings path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the file was written; otherwise <see langword="false"/>.</returns>
    public static bool Save(AppSettings settings, string? path = null, IAppLogger? logger = null)
    {
        return SettingsPersistence.Save(settings, path, logger);
    }

    internal static bool Save(
        AppSettings settings,
        string? path,
        SecureTokenStore tokenStore,
        SecureTokenStore? webApiKeyStore = null,
        bool persistGameConfigs = true,
        IAppLogger? logger = null)
    {
        return SettingsPersistence.SaveWithResult(
            settings,
            path,
            tokenStore,
            webApiKeyStore,
            persistGameConfigs,
            logger).Succeeded;
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string? TryReadLegacyToken(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("RetroAchievementsToken", out JsonElement value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
