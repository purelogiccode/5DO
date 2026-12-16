using System;
using System.Collections.Generic;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>
/// Safe per-game presentation and audio overrides. A <see langword="null"/> value means
/// "use the global setting"; the input list is empty for the global device list.
/// </summary>
public sealed class GameSettingsOverride
{
    /// <summary>Gets or sets the per-game renderer.</summary>
    public VideoRendererKind? Renderer { get; set; }

    /// <summary>Gets or sets the per-game output resolution.</summary>
    public OutputResolution? OutputResolution { get; set; }

    /// <summary>Gets or sets the per-game video filter.</summary>
    public VideoFilter? Filter { get; set; }

    /// <summary>Gets or sets the per-game aspect policy.</summary>
    public AspectMode? Aspect { get; set; }

    /// <summary>Gets or sets the custom aspect ratio when <see cref="Aspect"/> is <see cref="AspectMode.Custom"/>.</summary>
    public double? CustomAspect { get; set; }

    /// <summary>Gets or sets the per-game overscan crop, or <see langword="null"/> for the global/recommended crop.</summary>
    public CropInsets? Overscan { get; set; }

    /// <summary>Gets or sets the per-game vsync request.</summary>
    public bool? Vsync { get; set; }

    /// <summary>Gets or sets the per-game OpenAL output device. An empty string selects the default.</summary>
    public string? AudioDevice { get; set; }

    /// <summary>Gets or sets the per-game master volume (0-1).</summary>
    public float? AudioVolume { get; set; }

    /// <summary>Gets the per-game PBUS device list, or an empty list for the global list.</summary>
    public IList<string> InputDevices { get; set; } = new List<string>();

    /// <summary>Gets a value indicating whether any override is set.</summary>
    public bool HasAny =>
        Renderer is not null
        || OutputResolution is not null
        || Filter is not null
        || Aspect is not null
        || CustomAspect is not null
        || Overscan is not null
        || Vsync is not null
        || AudioDevice is not null
        || AudioVolume is not null
        || InputDevices.Count > 0;

    /// <summary>Creates an independent copy.</summary>
    public GameSettingsOverride Clone()
    {
        var clone = (GameSettingsOverride)MemberwiseClone();
        clone.InputDevices = new List<string>(InputDevices);
        return clone;
    }

    /// <summary>Applies the overrides to a settings snapshot.</summary>
    public void ApplyTo(AppSettings settings, string gameId)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (Renderer is { } renderer)
        {
            settings.Renderer = renderer;
        }

        if (OutputResolution is { } output)
        {
            settings.OutputResolution = output;
        }

        if (Filter is { } filter)
        {
            settings.Filter = filter;
            settings.SetFilterOverride(gameId, filter);
        }

        if (Aspect is { } aspect)
        {
            settings.Aspect = aspect;
        }

        if (CustomAspect is { } customAspect)
        {
            settings.CustomAspect = customAspect;
        }

        if (Overscan is { } overscan)
        {
            settings.SetOverscan(overscan);
        }

        if (Vsync is { } vsync)
        {
            settings.Vsync = vsync;
        }

        if (AudioDevice is not null)
        {
            settings.AudioDevice = AudioDevice;
        }

        if (AudioVolume is { } volume)
        {
            settings.Volume = volume;
        }

        if (InputDevices.Count > 0)
        {
            settings.InputDevices = new List<string>(InputDevices);
            settings.SetInputDeviceOverride(gameId, new List<string>(InputDevices));
        }
    }
}
