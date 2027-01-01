using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveDo.Host;

/// <summary>Cohesive groups of persistent <see cref="AppSettings"/> properties.</summary>
public enum AppSettingsSection
{
    /// <summary>Shell, window, overlay, OSD, update, and IPC options.</summary>
    Application,

    /// <summary>Disc, BIOS, save, screenshot, NVRAM, and library paths.</summary>
    PathsAndStorage,

    /// <summary>Cover-catalog and RetroAchievements network options.</summary>
    Online,

    /// <summary>Timing, renderer, audio, controller, and per-game overrides.</summary>
    EmulationAndPresentation,

    /// <summary>Global and per-game controller bindings.</summary>
    Input,

    /// <summary>MP4 and GIF recording options.</summary>
    Recording,
}

/// <summary>Maps every persistent settings property to one cohesive schema section.</summary>
/// <remarks>
/// The flat JSON schema remains version 19 for compatibility; the
/// <see cref="AppSettings.PreferOpenGl"/> legacy initializer is included as a
/// presentation alias. The section map makes the
/// schema independently testable by section and guards future properties from being added
/// without an explicit owner section.
/// </remarks>
public static class AppSettingsSchema
{
    private static readonly Dictionary<string, AppSettingsSection> Sections = new(StringComparer.Ordinal)
    {
        ["SettingsVersion"] = AppSettingsSection.Application,
        ["FirstRunCompleted"] = AppSettingsSection.Application,
        ["Language"] = AppSettingsSection.Application,
        ["UiTheme"] = AppSettingsSection.Application,
        ["UiScale"] = AppSettingsSection.Application,
        ["CheckForUpdates"] = AppSettingsSection.Application,
        ["EnableBugReports"] = AppSettingsSection.Application,
        ["EnableLaunchStatistics"] = AppSettingsSection.Application,
        ["IpcControlEnabled"] = AppSettingsSection.Application,
        ["GdbStubEnabled"] = AppSettingsSection.Application,
        ["GdbStubPort"] = AppSettingsSection.Application,
        ["DonationEmail"] = AppSettingsSection.Application,
        ["HasDonated"] = AppSettingsSection.Application,
        ["DonationLastCheckedUtc"] = AppSettingsSection.Application,
        ["RememberWindowGeometry"] = AppSettingsSection.Application,
        ["WindowWidth"] = AppSettingsSection.Application,
        ["WindowHeight"] = AppSettingsSection.Application,
        ["WindowX"] = AppSettingsSection.Application,
        ["WindowY"] = AppSettingsSection.Application,
        ["WindowMaximized"] = AppSettingsSection.Application,
        ["StartFullscreen"] = AppSettingsSection.Application,
        ["FullscreenMonitor"] = AppSettingsSection.Application,
        ["ShowOverlay"] = AppSettingsSection.Application,
        ["ShowOverlayGraph"] = AppSettingsSection.Application,
        ["ShowOverlayStages"] = AppSettingsSection.Application,
        ["OverlayOffsetX"] = AppSettingsSection.Application,
        ["OverlayOffsetY"] = AppSettingsSection.Application,
        ["OverlayOpacity"] = AppSettingsSection.Application,
        ["OverlayScale"] = AppSettingsSection.Application,
        ["ShowInputDisplay"] = AppSettingsSection.Application,
        ["InputDisplayPlayer"] = AppSettingsSection.Application,
        ["OsdEnabled"] = AppSettingsSection.Application,
        ["OsdPosition"] = AppSettingsSection.Application,
        ["OsdOpacity"] = AppSettingsSection.Application,
        ["OsdDurationMilliseconds"] = AppSettingsSection.Application,
        ["QuickMenuEnabled"] = AppSettingsSection.Application,
        ["PauseOnFocusLoss"] = AppSettingsSection.Application,
        ["RewindEnabled"] = AppSettingsSection.Application,
        ["RewindSeconds"] = AppSettingsSection.Application,
        ["FastForwardMultiplier"] = AppSettingsSection.Application,
        ["BiosPath"] = AppSettingsSection.PathsAndStorage,
        ["Bios2Path"] = AppSettingsSection.PathsAndStorage,
        ["BiosFolder"] = AppSettingsSection.PathsAndStorage,
        ["AutoBios"] = AppSettingsSection.PathsAndStorage,
        ["AllowUnsignedDiscs"] = AppSettingsSection.PathsAndStorage,
        ["BiosOverrides"] = AppSettingsSection.PathsAndStorage,
        ["DiscPath"] = AppSettingsSection.PathsAndStorage,
        ["RecentDiscs"] = AppSettingsSection.PathsAndStorage,
        ["SaveDirectory"] = AppSettingsSection.PathsAndStorage,
        ["ScreenshotDirectory"] = AppSettingsSection.PathsAndStorage,
        ["CoverDirectory"] = AppSettingsSection.PathsAndStorage,
        ["CheatsDirectory"] = AppSettingsSection.PathsAndStorage,
        ["PatchesDirectory"] = AppSettingsSection.PathsAndStorage,
        ["SaveSlot"] = AppSettingsSection.PathsAndStorage,
        ["SaveSlotCount"] = AppSettingsSection.PathsAndStorage,
        ["AutoSaveEnabled"] = AppSettingsSection.PathsAndStorage,
        ["AutoSaveIntervalSeconds"] = AppSettingsSection.PathsAndStorage,
        ["AutoResumeEnabled"] = AppSettingsSection.PathsAndStorage,
        ["AutoLoadLastManualSlot"] = AppSettingsSection.PathsAndStorage,
        ["LibraryFolders"] = AppSettingsSection.PathsAndStorage,
        ["ShowDuplicateLibraryEntries"] = AppSettingsSection.PathsAndStorage,
        ["LibraryCardSize"] = AppSettingsSection.PathsAndStorage,
        ["LibraryViewMode"] = AppSettingsSection.PathsAndStorage,
        ["LibraryMetadataPath"] = AppSettingsSection.PathsAndStorage,
        ["DiscDatPath"] = AppSettingsSection.PathsAndStorage,
        ["OdeRoot"] = AppSettingsSection.PathsAndStorage,
        ["NvramStorageMode"] = AppSettingsSection.PathsAndStorage,
        ["NvramVersion"] = AppSettingsSection.PathsAndStorage,
        ["NvramDirectory"] = AppSettingsSection.PathsAndStorage,
        ["AutoSwapOnEject"] = AppSettingsSection.PathsAndStorage,
        ["SaveNativeScreenshot"] = AppSettingsSection.PathsAndStorage,
        ["ScreenshotFormat"] = AppSettingsSection.PathsAndStorage,
        ["UseOnlineCovers"] = AppSettingsSection.Online,
        ["AutoDownloadCovers"] = AppSettingsSection.Online,
        ["CoverCatalogUrl"] = AppSettingsSection.Online,
        ["CoverFuzzyMatching"] = AppSettingsSection.Online,
        ["CoverAnnotationStripping"] = AppSettingsSection.Online,
        ["CoverFuzzyThreshold"] = AppSettingsSection.Online,
        ["RetroAchievementsEnabled"] = AppSettingsSection.Online,
        ["RetroAchievementsUsername"] = AppSettingsSection.Online,
        ["RetroAchievementsToken"] = AppSettingsSection.Online,
        ["RetroAchievementsWebApiKey"] = AppSettingsSection.Online,
        ["RetroAchievementsHardcore"] = AppSettingsSection.Online,
        ["RetroAchievementsShowNotifications"] = AppSettingsSection.Online,
        ["RetroAchievementsShowProgressNotifications"] = AppSettingsSection.Online,
        ["RetroAchievementsShowRichPresence"] = AppSettingsSection.Online,
        ["RetroAchievementsShowLeaderboardNotifications"] = AppSettingsSection.Online,
        ["RetroAchievementsScreenshotOnUnlock"] = AppSettingsSection.Online,
        ["RetroAchievementsIncludeUnofficial"] = AppSettingsSection.Online,
        ["RetroAchievementsHost"] = AppSettingsSection.Online,
        ["AutoGameFixes"] = AppSettingsSection.EmulationAndPresentation,
        ["FixModeOverrides"] = AppSettingsSection.EmulationAndPresentation,
        ["FilterOverrides"] = AppSettingsSection.EmulationAndPresentation,
        ["RegionOverrides"] = AppSettingsSection.EmulationAndPresentation,
        ["InputDeviceOverrides"] = AppSettingsSection.EmulationAndPresentation,
        ["AutoInputDevices"] = AppSettingsSection.EmulationAndPresentation,
        ["GameProfiles"] = AppSettingsSection.EmulationAndPresentation,
        ["GameOverrides"] = AppSettingsSection.EmulationAndPresentation,
        ["DiscPatchProfiles"] = AppSettingsSection.EmulationAndPresentation,
        ["Filter"] = AppSettingsSection.EmulationAndPresentation,
        ["Deinterlace"] = AppSettingsSection.EmulationAndPresentation,
        ["FrameSkip"] = AppSettingsSection.EmulationAndPresentation,
        ["OverscanPixels"] = AppSettingsSection.EmulationAndPresentation,
        ["OverscanLeft"] = AppSettingsSection.EmulationAndPresentation,
        ["OverscanTop"] = AppSettingsSection.EmulationAndPresentation,
        ["OverscanRight"] = AppSettingsSection.EmulationAndPresentation,
        ["OverscanBottom"] = AppSettingsSection.EmulationAndPresentation,
        ["AutoCrop"] = AppSettingsSection.EmulationAndPresentation,
        ["VideoBorderPixels"] = AppSettingsSection.EmulationAndPresentation,
        ["VoidAreaColor"] = AppSettingsSection.EmulationAndPresentation,
        ["VoidAreaPattern"] = AppSettingsSection.EmulationAndPresentation,
        ["Aspect"] = AppSettingsSection.EmulationAndPresentation,
        ["CustomAspect"] = AppSettingsSection.EmulationAndPresentation,
        ["Vsync"] = AppSettingsSection.EmulationAndPresentation,
        ["Vrr"] = AppSettingsSection.EmulationAndPresentation,
        ["RunAheadFrames"] = AppSettingsSection.EmulationAndPresentation,
        ["FrameDelayFrames"] = AppSettingsSection.EmulationAndPresentation,
        ["IntegerScale"] = AppSettingsSection.EmulationAndPresentation,
        ["DisplayRefreshRate"] = AppSettingsSection.EmulationAndPresentation,
        ["FrameInterpolation"] = AppSettingsSection.EmulationAndPresentation,
        ["Renderer"] = AppSettingsSection.EmulationAndPresentation,
        ["OutputResolution"] = AppSettingsSection.EmulationAndPresentation,
        ["Bloom"] = AppSettingsSection.EmulationAndPresentation,
        ["FsrSharpness"] = AppSettingsSection.EmulationAndPresentation,
        ["HighResolution"] = AppSettingsSection.EmulationAndPresentation,
        ["TrueHighResolution"] = AppSettingsSection.EmulationAndPresentation,
        ["PreferOpenGl"] = AppSettingsSection.EmulationAndPresentation,
        ["Profile"] = AppSettingsSection.EmulationAndPresentation,
        ["Region"] = AppSettingsSection.EmulationAndPresentation,
        ["AutoRegion"] = AppSettingsSection.EmulationAndPresentation,
        ["ArmTiming"] = AppSettingsSection.EmulationAndPresentation,
        ["ClioTimers"] = AppSettingsSection.EmulationAndPresentation,
        ["CelTiming"] = AppSettingsSection.EmulationAndPresentation,
        ["CdromTiming"] = AppSettingsSection.EmulationAndPresentation,
        ["CdSpeed"] = AppSettingsSection.EmulationAndPresentation,
        ["MemoryConfiguration"] = AppSettingsSection.EmulationAndPresentation,
        ["CpuClockMultiplier"] = AppSettingsSection.EmulationAndPresentation,
        ["RandomSeed"] = AppSettingsSection.EmulationAndPresentation,
        ["OperaDipir"] = AppSettingsSection.EmulationAndPresentation,
        ["OperaSoftReset"] = AppSettingsSection.EmulationAndPresentation,
        ["SwiHle"] = AppSettingsSection.EmulationAndPresentation,
        ["CpuBackend"] = AppSettingsSection.EmulationAndPresentation,
        ["InputDevices"] = AppSettingsSection.EmulationAndPresentation,
        ["ActiveInputDevices"] = AppSettingsSection.EmulationAndPresentation,
        ["Volume"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioEnabled"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioDevice"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioChannelSwap"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioTimeStretchEnabled"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioTimeStretchMaxSpeed"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioBufferMilliseconds"] = AppSettingsSection.EmulationAndPresentation,
        ["AudioSyncMilliseconds"] = AppSettingsSection.EmulationAndPresentation,
        ["PointerPort"] = AppSettingsSection.EmulationAndPresentation,
        ["HideLightgunCrosshair"] = AppSettingsSection.EmulationAndPresentation,
        ["PointerScale"] = AppSettingsSection.EmulationAndPresentation,
        ["PointerOffsetX"] = AppSettingsSection.EmulationAndPresentation,
        ["PointerOffsetY"] = AppSettingsSection.EmulationAndPresentation,
        ["CdAudioVolume"] = AppSettingsSection.EmulationAndPresentation,
        ["CdAudioMuted"] = AppSettingsSection.EmulationAndPresentation,
        ["Input"] = AppSettingsSection.Input,
        ["InputProfiles"] = AppSettingsSection.Input,
        ["M2Input"] = AppSettingsSection.Input,
        ["Mp4Backend"] = AppSettingsSection.Recording,
        ["Mp4Quality"] = AppSettingsSection.Recording,
        ["Mp4Codec"] = AppSettingsSection.Recording,
        ["Mp4BitrateKbps"] = AppSettingsSection.Recording,
        ["Mp4Resolution"] = AppSettingsSection.Recording,
        ["Mp4FrameRate"] = AppSettingsSection.Recording,
        ["GifFrameRate"] = AppSettingsSection.Recording,
    };

    /// <summary>Gets all property-to-section assignments.</summary>
    public static IReadOnlyDictionary<string, AppSettingsSection> PropertySections => Sections;

    /// <summary>Gets the section that owns a persistent settings property.</summary>
    /// <param name="propertyName">CLR property name on <see cref="AppSettings"/>.</param>
    /// <returns>The owning section.</returns>
    /// <exception cref="KeyNotFoundException">Thrown when the property is not mapped.</exception>
    public static AppSettingsSection GetSection(string propertyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        return Sections[propertyName];
    }

    /// <summary>Gets property names belonging to a section, ordered by name.</summary>
    /// <param name="section">Target section.</param>
    /// <returns>Property names sorted with ordinal comparison.</returns>
    public static IReadOnlyList<string> GetPropertyNames(AppSettingsSection section)
    {
        return Sections
            .Where(pair => pair.Value == section)
            .Select(pair => pair.Key)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }
}
