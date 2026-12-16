using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>One safe per-game setting shown by the CLI and the per-game settings page.</summary>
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
        "overscan" => "Overscan crop",
        "vsync" => "VSync",
        "audio-device" => "Audio device",
        "volume" => "Volume",
        "input-devices" => "Input devices",
        _ => Key,
    };
}

/// <summary>Reads and writes the safe per-game presentation and audio overrides.</summary>
public static class GameSettingsOverrides
{
    /// <summary>The supported override keys in display order.</summary>
    public static readonly IReadOnlyList<string> Keys =
    [
        "renderer",
        "output",
        "filter",
        "aspect",
        "overscan",
        "vsync",
        "audio-device",
        "volume",
        "input-devices",
    ];

    /// <summary>Returns the global, override, and effective value of every safe setting.</summary>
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
            State("overscan", FormatCrop(settings.ResolveOverscan()), profile?.Overscan is { } crop ? FormatCrop(crop) : null, FormatCrop(effective.ResolveOverscan())),
            State("vsync", settings.Vsync.ToString(), profile?.Vsync?.ToString(), effective.Vsync.ToString()),
            State("audio-device", DisplayDevice(settings.AudioDevice), profile?.AudioDevice is null ? null : DisplayDevice(profile.AudioDevice), DisplayDevice(effective.AudioDevice)),
            State("volume", FormatVolume(settings.Volume), profile?.AudioVolume is null ? null : FormatVolume(profile.AudioVolume.Value), FormatVolume(effective.Volume)),
            State("input-devices", string.Join(",", settings.InputDevices), inputOverride is { Count: > 0 } ? string.Join(",", inputOverride) : profile is { InputDevices.Count: > 0 } ? string.Join(",", profile.InputDevices) : null, string.Join(",", effective.ResolveInputDevices(id))),
        ];
    }

    /// <summary>Sets one safe per-game override.</summary>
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
            case "overscan":
                profile.Overscan = ParseCrop(value);
                break;
            case "custom-aspect":
                profile.CustomAspect = ParseDouble(value, 0.1, 10);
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
            default:
                throw new ArgumentException($"Unknown per-game setting '{key}'.", nameof(key));
        }

        settings.SetGameSettingsOverride(id, profile);
    }

    /// <summary>Clears one safe override, or all of them when <paramref name="key"/> is null.</summary>
    public static void Clear(AppSettings settings, string gameId, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string id = NormalizeGameId(gameId);
        GameSettingsOverride profile = settings.GetGameSettingsOverride(id)?.Clone() ?? new GameSettingsOverride();
        var all = string.IsNullOrWhiteSpace(key) || string.Equals(key, "all", StringComparison.OrdinalIgnoreCase);
        var target = all ? string.Empty : key!.Trim().ToLowerInvariant();
        if (!all && !Keys.Contains(target, StringComparer.Ordinal) && !string.Equals(target, "custom-aspect", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Unknown per-game setting '{key}'.", nameof(key));
        }
        if (all || string.Equals(target, "renderer", StringComparison.Ordinal))
        {
            profile.Renderer = null;
        }

        if (all || string.Equals(target, "output", StringComparison.Ordinal))
        {
            profile.OutputResolution = null;
        }

        if (all || string.Equals(target, "filter", StringComparison.Ordinal))
        {
            profile.Filter = null;
            settings.SetFilterOverride(id, null);
        }

        if (all || string.Equals(target, "aspect", StringComparison.Ordinal))
        {
            profile.Aspect = null;
            profile.CustomAspect = null;
        }

        if (all || string.Equals(target, "overscan", StringComparison.Ordinal))
        {
            profile.Overscan = null;
        }

        if (all || string.Equals(target, "custom-aspect", StringComparison.Ordinal))
        {
            profile.CustomAspect = null;
        }

        if (all || string.Equals(target, "vsync", StringComparison.Ordinal))
        {
            profile.Vsync = null;
        }

        if (all || string.Equals(target, "audio-device", StringComparison.Ordinal))
        {
            profile.AudioDevice = null;
        }

        if (all || string.Equals(target, "volume", StringComparison.Ordinal))
        {
            profile.AudioVolume = null;
        }

        if (all || string.Equals(target, "input-devices", StringComparison.Ordinal))
        {
            profile.InputDevices.Clear();
            settings.SetInputDeviceOverride(id, null);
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

    private static string FormatCrop(CropInsets crop) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{crop.Left},{crop.Top},{crop.Right},{crop.Bottom}");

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

        throw new ArgumentException($"'{value}' is not true or false.", nameof(value));
    }

    private static double ParseDouble(string value, double minimum, double maximum)
    {
        if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            || parsed < minimum
            || parsed > maximum)
        {
            throw new ArgumentException(
                $"'{value}' must be a number between {minimum.ToString(CultureInfo.InvariantCulture)} and {maximum.ToString(CultureInfo.InvariantCulture)}.",
                nameof(value));
        }

        return parsed;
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
        var normalized = gameId.Trim().ToUpperInvariant();
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }
}
