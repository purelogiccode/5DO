using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FiveDo.Core;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>One per-game setting shown by the CLI and the per-game settings page.</summary>
/// <param name="Key">Stable CLI key.</param>
/// <param name="GlobalValue">Current global value.</param>
/// <param name="OverrideValue">Per-game override, or <see langword="null"/> when the game uses the global value.</param>
/// <param name="EffectiveValue">Value applied to the game.</param>
public sealed record GameSettingState(
    string Key,
    string GlobalValue,
    string? OverrideValue,
    string EffectiveValue)
{
    /// <summary>Gets the human-readable setting label.</summary>
    public string Label => Key switch
    {
        "renderer" => "Renderer",
        "output" => "Output resolution",
        "filter" => "Filter",
        "aspect" => "Aspect",
        "custom-aspect" => "Custom aspect",
        "overscan" => "Overscan crop",
        "vsync" => "VSync",
        "audio-device" => "Audio device",
        "volume" => "Volume",
        "input-devices" => "Input devices",
        "region" => "Video region",
        "arm-timing" => "ARM timing",
        "clio-timers" => "CLIO timers",
        "cel-timing" => "CEL timing",
        "cd-timing" => "CD timing",
        "cd-speed" => "CD speed",
        "cpu-clock" => "CPU clock",
        "memory" => "Memory",
        "cpu-backend" => "CPU backend",
        "random-seed" => "Random seed",
        "fix-mode" => "Fix mode",
        "high-res" => "High resolution",
        "true-2x" => "True 2x CEL",
        "deinterlace" => "Deinterlace",
        "opera-dipir" => "Opera DIPIR",
        "opera-soft-reset" => "Opera soft reset",
        "swi-hle" => "SWI HLE",
        "cd-volume" => "CD volume",
        "cd-mute" => "Mute CD audio",
        "run-ahead" => "Run-ahead frames",
        "frame-delay" => "Frame delay frames",
        "vrr" => "Adaptive sync (VRR)",
        "audio-sync" => "Audio playback sync",
        "nvram-storage" => "NVRAM storage",
        "nvram-version" => "NVRAM version",
        "active-input-devices" => "Active input devices",
        "bios" => "BIOS override",
        _ => Key,
    };
}

/// <summary>Reads and writes per-game presentation, input, and emulation overrides.</summary>
public static class GameSettingsOverrides
{
    private static readonly uint KnownFixModeMask = ComputeKnownFixModeMask();

    /// <summary>The supported override keys in display order.</summary>
    public static readonly IReadOnlyList<string> Keys =
    [
        "renderer",
        "output",
        "filter",
        "aspect",
        "custom-aspect",
        "overscan",
        "vsync",
        "audio-device",
        "volume",
        "input-devices",
        "region",
        "arm-timing",
        "clio-timers",
        "cel-timing",
        "cd-timing",
        "cd-speed",
        "cpu-clock",
        "memory",
        "cpu-backend",
        "random-seed",
        "fix-mode",
        "high-res",
        "true-2x",
        "deinterlace",
        "opera-dipir",
        "opera-soft-reset",
        "swi-hle",
        "cd-volume",
        "cd-mute",
        "run-ahead",
        "frame-delay",
        "vrr",
        "audio-sync",
        "nvram-storage",
        "nvram-version",
        "active-input-devices",
        "bios",
    ];

    /// <summary>Returns the global, override, and effective value of every per-game setting.</summary>
    public static IReadOnlyList<GameSettingState> Show(AppSettings settings, string gameId)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string id = NormalizeGameId(gameId);
        GameSettingsOverride? profile = settings.GetGameSettingsOverride(id);
        IReadOnlyList<string>? inputOverride = settings.GetInputDeviceOverride(id);
        AppSettings effective = settings.CreateEffectiveForGame(id);
        return
        [
            State("renderer", settings.Renderer.ToString(), profile?.Renderer?.ToString(), effective.Renderer.ToString()),
            State("output", settings.OutputResolution.ToString(), profile?.OutputResolution?.ToString(), effective.OutputResolution.ToString()),
            State("filter", settings.Filter.ToString(), (settings.GetFilterOverride(id) ?? profile?.Filter)?.ToString(), effective.ResolveFilter(id).ToString()),
            State("aspect", settings.Aspect.ToString(), profile?.Aspect?.ToString(), effective.Aspect.ToString()),
            State(
                "custom-aspect",
                FormatAspect(settings.CustomAspect),
                profile?.CustomAspect is { } customAspect ? FormatAspect(customAspect) : null,
                FormatAspect(effective.CustomAspect)),
            State("overscan", FormatCrop(settings.ResolveOverscan()), profile?.Overscan is { } crop ? FormatCrop(crop) : null, FormatCrop(effective.ResolveOverscan())),
            State("vsync", settings.Vsync.ToString(), profile?.Vsync?.ToString(), effective.Vsync.ToString()),
            State("audio-device", DisplayDevice(settings.AudioDevice), profile?.AudioDevice is null ? null : DisplayDevice(profile.AudioDevice), DisplayDevice(effective.AudioDevice)),
            State("volume", FormatVolume(settings.Volume), profile?.AudioVolume is null ? null : FormatVolume(profile.AudioVolume.Value), FormatVolume(effective.Volume)),
            State("input-devices", string.Join(",", settings.InputDevices), inputOverride is { Count: > 0 } ? string.Join(",", inputOverride) : profile is { InputDevices.Count: > 0 } ? string.Join(",", profile.InputDevices) : null, string.Join(",", effective.ResolveInputDevices(id))),
            State(
                "region",
                settings.Region.ToString(),
                profile?.Region?.ToString() ?? settings.GetRegionOverride(id)?.ToString(),
                effective.GetRegionOverride(id)?.ToString() ?? effective.Region.ToString()),
            State("arm-timing", settings.ArmTiming.ToString(), profile?.ArmTiming?.ToString(), effective.ArmTiming.ToString()),
            State("clio-timers", settings.ClioTimers.ToString(), profile?.ClioTimers?.ToString(), effective.ClioTimers.ToString()),
            State("cel-timing", settings.CelTiming.ToString(), profile?.CelTiming?.ToString(), effective.CelTiming.ToString()),
            State("cd-timing", settings.CdromTiming.ToString(), profile?.CdromTiming?.ToString(), effective.CdromTiming.ToString()),
            State("cd-speed", settings.CdSpeed.ToString(), profile?.CdSpeed?.ToString(), effective.CdSpeed.ToString()),
            State(
                "cpu-clock",
                FormatClock(settings.CpuClockMultiplier),
                profile?.CpuClockMultiplier is { } clock ? FormatClock(clock) : null,
                FormatClock(effective.CpuClockMultiplier)),
            State("memory", settings.MemoryConfiguration.ToString(), profile?.MemoryConfiguration?.ToString(), effective.MemoryConfiguration.ToString()),
            State("cpu-backend", settings.CpuBackend.ToString(), profile?.CpuBackend?.ToString(), effective.CpuBackend.ToString()),
            State(
                "random-seed",
                FormatSeed(settings.RandomSeed),
                profile is { RandomSeedOverride: true } ? FormatSeed(profile.RandomSeed) : null,
                FormatSeed(effective.RandomSeed)),
            State(
                "fix-mode",
                "Automatic",
                (profile?.FixMode ?? settings.GetFixModeOverride(id)) is { } fixMode
                    ? FormatFixMode(fixMode)
                    : null,
                FormatFixMode(effective.ResolveFixMode(id))),
            State("high-res", FormatBool(settings.HighResolution), profile?.HighResolution is null ? null : FormatBool(profile.HighResolution.Value), FormatBool(effective.HighResolution)),
            State(
                "true-2x",
                FormatBool(settings.TrueHighResolution),
                profile?.TrueHighResolution is null ? null : FormatBool(profile.TrueHighResolution.Value),
                FormatBool(effective.TrueHighResolution)),
            State("deinterlace", settings.Deinterlace.ToString(), profile?.Deinterlace?.ToString(), effective.Deinterlace.ToString()),
            State("opera-dipir", FormatBool(settings.OperaDipir), profile?.OperaDipir is null ? null : FormatBool(profile.OperaDipir.Value), FormatBool(effective.OperaDipir)),
            State("opera-soft-reset", FormatBool(settings.OperaSoftReset), profile?.OperaSoftReset is null ? null : FormatBool(profile.OperaSoftReset.Value), FormatBool(effective.OperaSoftReset)),
            State("swi-hle", FormatBool(settings.SwiHle), profile?.SwiHle is null ? null : FormatBool(profile.SwiHle.Value), FormatBool(effective.SwiHle)),
            State(
                "cd-volume",
                FormatVolume(settings.CdAudioVolume),
                profile?.CdAudioVolume is { } cdVolume ? FormatVolume(cdVolume) : null,
                FormatVolume(effective.CdAudioVolume)),
            State("cd-mute", FormatBool(settings.CdAudioMuted), profile?.CdAudioMuted is null ? null : FormatBool(profile.CdAudioMuted.Value), FormatBool(effective.CdAudioMuted)),
            State(
                "run-ahead",
                settings.RunAheadFrames.ToString(CultureInfo.InvariantCulture),
                profile?.RunAheadFrames?.ToString(CultureInfo.InvariantCulture),
                effective.RunAheadFrames.ToString(CultureInfo.InvariantCulture)),
            State(
                "frame-delay",
                settings.FrameDelayFrames.ToString(CultureInfo.InvariantCulture),
                profile?.FrameDelayFrames?.ToString(CultureInfo.InvariantCulture),
                effective.FrameDelayFrames.ToString(CultureInfo.InvariantCulture)),
            State("vrr", FormatBool(settings.Vrr), profile?.Vrr is null ? null : FormatBool(profile.Vrr.Value), FormatBool(effective.Vrr)),
            State(
                "audio-sync",
                settings.AudioSyncMilliseconds.ToString(CultureInfo.InvariantCulture),
                profile?.AudioSyncMilliseconds?.ToString(CultureInfo.InvariantCulture),
                effective.AudioSyncMilliseconds.ToString(CultureInfo.InvariantCulture)),
            State("nvram-storage", settings.NvramStorageMode.ToString(), profile?.NvramStorageMode?.ToString(), effective.NvramStorageMode.ToString()),
            State(
                "nvram-version",
                settings.NvramVersion.ToString(CultureInfo.InvariantCulture),
                profile?.NvramVersion?.ToString(CultureInfo.InvariantCulture),
                effective.NvramVersion.ToString(CultureInfo.InvariantCulture)),
            State(
                "active-input-devices",
                FormatActiveDevices(settings.ActiveInputDevices),
                profile?.ActiveInputDevices is null ? null : FormatActiveDevices(profile.ActiveInputDevices),
                FormatActiveDevices(effective.ActiveInputDevices)),
            State(
                "bios",
                "Automatic",
                (profile?.BiosMd5 ?? settings.GetBiosOverride(id)) is { Length: > 0 } biosMd5
                    ? FormatBios(biosMd5)
                    : null,
                FormatBios(effective.GetBiosOverride(id))),
        ];
    }

    /// <summary>Sets one per-game override.</summary>
    public static void Set(AppSettings settings, string gameId, string key, string value)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string id = NormalizeGameId(gameId);
        GameSettingsOverride profile = settings.GetGameSettingsOverride(id)?.Clone() ?? new GameSettingsOverride();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The override value is empty.", nameof(value));
        }

        switch (key.Trim().ToLowerInvariant())
        {
            case "renderer":
                profile.Renderer = ParseEnum<VideoRendererKind>(value);
                break;
            case "output":
                profile.OutputResolution = ParseEnum<OutputResolution>(value);
                break;
            case "filter":
                profile.Filter = ParseEnum<VideoFilter>(value);
                settings.SetFilterOverride(id, profile.Filter);
                break;
            case "aspect":
                profile.Aspect = ParseEnum<AspectMode>(value);
                break;
            case "custom-aspect":
                profile.CustomAspect = ParseDouble(value, 0.1, 10);
                break;
            case "overscan":
                profile.Overscan = ParseCrop(value);
                break;
            case "vsync":
                profile.Vsync = ParseBool(value);
                break;
            case "audio-device":
                profile.AudioDevice = IsDefaultDevice(value) ? string.Empty : value.Trim();
                break;
            case "volume":
                profile.AudioVolume = (float)ParseDouble(value, 0, 1);
                break;
            case "input-devices":
                IReadOnlyList<string> devices = ParseDevices(value);
                profile.InputDevices = devices.ToList();
                settings.SetInputDeviceOverride(id, devices);
                break;
            case "region":
                VideoRegion region = ParseEnum<VideoRegion>(value);
                profile.Region = region;
                settings.SetRegionOverride(id, region);
                break;
            case "arm-timing":
                profile.ArmTiming = ParseEnum<ArmTimingMode>(value);
                break;
            case "clio-timers":
                profile.ClioTimers = ParseEnum<ClioTimerMode>(value);
                break;
            case "cel-timing":
                profile.CelTiming = ParseEnum<CelTimingMode>(value);
                break;
            case "cd-timing":
                profile.CdromTiming = ParseEnum<CdromTimingMode>(value);
                break;
            case "cd-speed":
                profile.CdSpeed = ParseEnum<CdSpeed>(value);
                break;
            case "cpu-clock":
                profile.CpuClockMultiplier = ParseDouble(value, 0.5, 4.0);
                break;
            case "memory":
                profile.MemoryConfiguration = ParseEnum<MemoryConfiguration>(value);
                break;
            case "cpu-backend":
                profile.CpuBackend = ParseEnum<CpuBackendKind>(value);
                break;
            case "random-seed":
                profile.RandomSeedOverride = true;
                profile.RandomSeed = ParseSeed(value);
                break;
            case "fix-mode":
                if (IsFixModeAutomatic(value))
                {
                    profile.FixMode = null;
                    settings.SetFixModeOverride(id, null);
                }
                else
                {
                    FixMode fixMode = ParseFixMode(value);
                    profile.FixMode = fixMode;
                    settings.SetFixModeOverride(id, fixMode);
                }

                break;
            case "high-res":
                profile.HighResolution = ParseBool(value);
                break;
            case "true-2x":
                profile.TrueHighResolution = ParseBool(value);
                break;
            case "deinterlace":
                profile.Deinterlace = ParseEnum<DeinterlaceMode>(value);
                break;
            case "opera-dipir":
                profile.OperaDipir = ParseBool(value);
                break;
            case "opera-soft-reset":
                profile.OperaSoftReset = ParseBool(value);
                break;
            case "swi-hle":
                profile.SwiHle = ParseBool(value);
                break;
            case "cd-volume":
                profile.CdAudioVolume = (float)ParseDouble(value, 0, 1);
                break;
            case "cd-mute":
                profile.CdAudioMuted = ParseBool(value);
                break;
            case "run-ahead":
                profile.RunAheadFrames = ParseInt(value, 0, AppSettings.MaxRunAheadFrames);
                break;
            case "frame-delay":
                profile.FrameDelayFrames = ParseInt(value, 0, AppSettings.MaxFrameDelayFrames);
                break;
            case "vrr":
                profile.Vrr = ParseBool(value);
                break;
            case "audio-sync":
                profile.AudioSyncMilliseconds = ParseInt(
                    value,
                    AppSettings.MinAudioSyncMilliseconds,
                    AppSettings.MaxAudioSyncMilliseconds);
                break;
            case "nvram-storage":
                profile.NvramStorageMode = ParseEnum<NvramStorageMode>(value);
                break;
            case "nvram-version":
                profile.NvramVersion = ParseInt(
                    value,
                    NvramLayout.MinVersion,
                    NvramLayout.MaxVersion);
                break;
            case "active-input-devices":
                if (IsAutomaticValue(value))
                {
                    profile.ActiveInputDevices = null;
                }
                else
                {
                    profile.ActiveInputDevices = ParseInt(value, 0, PbusEncoder.MaxPorts);
                }

                break;
            case "bios":
                if (IsAutomaticValue(value))
                {
                    profile.BiosMd5 = null;
                    settings.SetBiosOverride(id, null);
                }
                else
                {
                    string md5 = ParseMd5(value);
                    profile.BiosMd5 = md5;
                    settings.SetBiosOverride(id, md5);
                }

                break;
            default:
                throw new ArgumentException($"Unknown per-game setting '{key}'.", nameof(key));
        }

        settings.RemoveGameConfigClearedOverride(id, key);
        settings.SetGameSettingsOverride(id, profile);
    }

    /// <summary>Clears one override, or all of them when <paramref name="key"/> is null.</summary>
    public static void Clear(AppSettings settings, string gameId, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string id = NormalizeGameId(gameId);
        GameSettingsOverride profile = settings.GetGameSettingsOverride(id)?.Clone() ?? new GameSettingsOverride();
        var all = string.IsNullOrWhiteSpace(key)
            || string.Equals(key, "all", StringComparison.OrdinalIgnoreCase);
        var target = all ? string.Empty : key!.Trim().ToLowerInvariant();
        if (!all && !Keys.Contains(target, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Unknown per-game setting '{key}'.", nameof(key));
        }

        bool Is(string name) => all || string.Equals(target, name, StringComparison.Ordinal);
        if (all)
        {
            foreach (string name in Keys)
            {
                settings.AddGameConfigClearedOverride(id, name);
            }
        }
        else
        {
            settings.AddGameConfigClearedOverride(id, target);
            if (string.Equals(target, "aspect", StringComparison.Ordinal))
            {
                settings.AddGameConfigClearedOverride(id, "custom-aspect");
            }
        }

        if (Is("renderer"))
        {
            profile.Renderer = null;
        }

        if (Is("output"))
        {
            profile.OutputResolution = null;
        }

        if (Is("filter"))
        {
            profile.Filter = null;
            settings.SetFilterOverride(id, null);
        }

        if (Is("aspect"))
        {
            profile.Aspect = null;
            profile.CustomAspect = null;
        }

        if (Is("custom-aspect"))
        {
            profile.CustomAspect = null;
        }

        if (Is("overscan"))
        {
            profile.Overscan = null;
        }

        if (Is("vsync"))
        {
            profile.Vsync = null;
        }

        if (Is("audio-device"))
        {
            profile.AudioDevice = null;
        }

        if (Is("volume"))
        {
            profile.AudioVolume = null;
        }

        if (Is("input-devices"))
        {
            profile.InputDevices.Clear();
            settings.SetInputDeviceOverride(id, null);
        }

        if (Is("region"))
        {
            profile.Region = null;
            settings.SetRegionOverride(id, null);
        }

        if (Is("arm-timing"))
        {
            profile.ArmTiming = null;
        }

        if (Is("clio-timers"))
        {
            profile.ClioTimers = null;
        }

        if (Is("cel-timing"))
        {
            profile.CelTiming = null;
        }

        if (Is("cd-timing"))
        {
            profile.CdromTiming = null;
        }

        if (Is("cd-speed"))
        {
            profile.CdSpeed = null;
        }

        if (Is("cpu-clock"))
        {
            profile.CpuClockMultiplier = null;
        }

        if (Is("memory"))
        {
            profile.MemoryConfiguration = null;
        }

        if (Is("cpu-backend"))
        {
            profile.CpuBackend = null;
        }

        if (Is("random-seed"))
        {
            profile.RandomSeedOverride = false;
            profile.RandomSeed = null;
        }

        if (Is("fix-mode"))
        {
            profile.FixMode = null;
            settings.SetFixModeOverride(id, null);
        }

        if (Is("high-res"))
        {
            profile.HighResolution = null;
        }

        if (Is("true-2x"))
        {
            profile.TrueHighResolution = null;
        }

        if (Is("deinterlace"))
        {
            profile.Deinterlace = null;
        }

        if (Is("opera-dipir"))
        {
            profile.OperaDipir = null;
        }

        if (Is("opera-soft-reset"))
        {
            profile.OperaSoftReset = null;
        }

        if (Is("swi-hle"))
        {
            profile.SwiHle = null;
        }

        if (Is("cd-volume"))
        {
            profile.CdAudioVolume = null;
        }

        if (Is("cd-mute"))
        {
            profile.CdAudioMuted = null;
        }

        if (Is("run-ahead"))
        {
            profile.RunAheadFrames = null;
        }

        if (Is("frame-delay"))
        {
            profile.FrameDelayFrames = null;
        }

        if (Is("vrr"))
        {
            profile.Vrr = null;
        }

        if (Is("audio-sync"))
        {
            profile.AudioSyncMilliseconds = null;
        }

        if (Is("nvram-storage"))
        {
            profile.NvramStorageMode = null;
        }

        if (Is("nvram-version"))
        {
            profile.NvramVersion = null;
        }

        if (Is("active-input-devices"))
        {
            profile.ActiveInputDevices = null;
        }

        if (Is("bios"))
        {
            profile.BiosMd5 = null;
            settings.SetBiosOverride(id, null);
        }

        settings.SetGameSettingsOverride(id, profile.HasAny ? profile : null);
    }

    private static GameSettingState State(
        string key,
        string global,
        string? overrideValue,
        string effective)
    {
        return new GameSettingState(key, global, overrideValue, effective);
    }

    private static string DisplayDevice(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Default" : value;

    private static string FormatVolume(float value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string FormatAspect(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string FormatClock(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string FormatCrop(CropInsets crop) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{crop.Left},{crop.Top},{crop.Right},{crop.Bottom}");

    private static string FormatBool(bool value) => value ? "true" : "false";

    private static string FormatSeed(uint? seed) =>
        seed is { } value ? $"0x{value:x8}" : "default";

    private static string FormatFixMode(FixMode mode) =>
        $"0x{(uint)mode:x8}";

    private static string FormatActiveDevices(int? value) =>
        value is { } count ? count.ToString(CultureInfo.InvariantCulture) : "Automatic";

    private static uint ComputeKnownFixModeMask()
    {
        uint mask = 0;
        foreach (FixMode mode in Enum.GetValues<FixMode>())
        {
            mask |= (uint)mode;
        }

        return mask;
    }

    private static bool IsValidFixMode(FixMode mode) =>
        ((uint)mode & ~KnownFixModeMask) == 0;

    private static string FormatBios(string? md5) =>
        string.IsNullOrWhiteSpace(md5) ? "Automatic" : md5.Trim().ToUpperInvariant();

    private static CropInsets ParseCrop(string value)
    {
        string[] parts = value.Split(
            [',', ';', ' '],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 4)
        {
            throw new ArgumentException(
                "Overscan crop must be four comma-separated native pixel values: left,top,right,bottom.",
                nameof(value));
        }

        var edges = new int[4];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(
                    parts[index],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out edges[index])
                || edges[index] < 0
                || edges[index] > CropInsets.MaxPixels)
            {
                throw new ArgumentException(
                    $"Overscan crop values must be integers between 0 and {CropInsets.MaxPixels}.",
                    nameof(value));
            }
        }

        return new CropInsets(edges[0], edges[1], edges[2], edges[3]);
    }

    private static bool IsDefaultDevice(string value) =>
        string.Equals(value.Trim(), "default", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value.Trim(), "system", StringComparison.OrdinalIgnoreCase);

    private static bool IsAutomaticValue(string value) =>
        string.Equals(value.Trim(), "automatic", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value.Trim(), "none", StringComparison.OrdinalIgnoreCase);

    private static bool IsFixModeAutomatic(string value) =>
        string.Equals(value.Trim(), "automatic", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase);

    private static T ParseEnum<T>(string value)
        where T : struct, Enum
    {
        if (!Enum.TryParse(value.Trim(), ignoreCase: true, out T parsed)
            || !Enum.IsDefined(parsed))
        {
            throw new ArgumentException(
                $"'{value}' is not a valid {typeof(T).Name}. Supported values: "
                + string.Join(", ", Enum.GetNames<T>()) + ".",
                nameof(value));
        }

        return parsed;
    }

    private static bool ParseBool(string value)
    {
        if (bool.TryParse(value.Trim(), out bool parsed))
        {
            return parsed;
        }

        if (string.Equals(value.Trim(), "on", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value.Trim(), "enabled", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value.Trim(), "off", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value.Trim(), "disabled", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new ArgumentException($"'{value}' is not true or false.", nameof(value));
    }

    private static double ParseDouble(string value, double minimum, double maximum)
    {
        if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            || !double.IsFinite(parsed)
            || parsed < minimum
            || parsed > maximum)
        {
            throw new ArgumentException(
                $"'{value}' must be a number between {minimum.ToString(CultureInfo.InvariantCulture)} and {maximum.ToString(CultureInfo.InvariantCulture)}.",
                nameof(value));
        }

        return parsed;
    }

    private static int ParseInt(string value, int minimum, int maximum)
    {
        if (!int.TryParse(
                value.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int parsed)
            || parsed < minimum
            || parsed > maximum)
        {
            throw new ArgumentException(
                $"'{value}' must be an integer between {minimum.ToString(CultureInfo.InvariantCulture)} and {maximum.ToString(CultureInfo.InvariantCulture)}.",
                nameof(value));
        }

        return parsed;
    }

    private static uint? ParseSeed(string value)
    {
        if (IsAutomaticValue(value)
            || string.Equals(value.Trim(), "default", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        if (!uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint seed))
        {
            throw new ArgumentException(
                $"'{value}' is not a 32-bit hexadecimal seed (for example 0x1234), default, or automatic.",
                nameof(value));
        }

        return seed;
    }

    private static FixMode ParseFixMode(string value)
    {
        var text = value.Trim();
        var hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        if (uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint bits))
        {
            var mask = (FixMode)bits;
            if (IsValidFixMode(mask))
            {
                return mask;
            }
        }

        if (Enum.TryParse(text, ignoreCase: true, out FixMode parsed) && IsValidFixMode(parsed))
        {
            return parsed;
        }

        throw new ArgumentException(
            $"'{value}' is not a fix mask. Use a hexadecimal mask such as 0x2 or a FixMode name.",
            nameof(value));
    }

    private static string ParseMd5(string value)
    {
        var text = value.Trim().ToUpperInvariant();
        if (text.Length != 32 || !text.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException(
                "'" + value + "' is not a 32-character hexadecimal BIOS MD5, or automatic.",
                nameof(value));
        }

        return text;
    }

    private static List<string> ParseDevices(string value)
    {
        string[] parts = value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > PbusEncoder.MaxPorts)
        {
            throw new ArgumentException($"Enter 1 to {PbusEncoder.MaxPorts} comma-separated device names.", nameof(value));
        }

        var devices = new List<string>(PbusEncoder.MaxPorts);
        foreach (var part in parts)
        {
            if (!Enum.TryParse(part, ignoreCase: true, out InputDeviceType device)
                || !Enum.IsDefined(device))
            {
                throw new ArgumentException(
                    $"'{part}' is not a valid input device. Supported values: "
                    + string.Join(", ", Enum.GetNames<InputDeviceType>()) + ".",
                    nameof(value));
            }

            devices.Add(device.ToString());
        }

        while (devices.Count < PbusEncoder.MaxPorts)
        {
            devices.Add(nameof(InputDeviceType.Joypad));
        }

        return devices;
    }

    private static string NormalizeGameId(string gameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        return AppSettings.NormalizeGameId(gameId);
    }
}
