using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using FiveDo.Core;
using FiveDo.Input;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>
/// Per-game presentation, input, and emulation overrides. A <see langword="null"/> value
/// means "use the global setting"; the input list is empty for the global device list.
/// </summary>
public sealed class GameSettingsOverride
{
    private static readonly uint KnownFixModeMask = ComputeKnownFixModeMask();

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

    /// <summary>Gets or sets the per-game ARM instruction timing mode.</summary>
    public ArmTimingMode? ArmTiming { get; set; }

    /// <summary>Gets or sets the per-game CLIO timer scheduler mode.</summary>
    public ClioTimerMode? ClioTimers { get; set; }

    /// <summary>Gets or sets the per-game MADAM CEL timing mode.</summary>
    public CelTimingMode? CelTiming { get; set; }

    /// <summary>Gets or sets the per-game CD-ROM timing mode.</summary>
    public CdromTimingMode? CdromTiming { get; set; }

    /// <summary>Gets or sets the per-game CD-ROM read speed.</summary>
    public CdSpeed? CdSpeed { get; set; }

    /// <summary>Gets or sets the per-game ARM clock multiplier (0.5-4.0).</summary>
    public double? CpuClockMultiplier { get; set; }

    /// <summary>Gets or sets the per-game DRAM/VRAM capacity layout.</summary>
    public MemoryConfiguration? MemoryConfiguration { get; set; }

    /// <summary>Gets or sets the per-game guest CPU backend.</summary>
    public CpuBackendKind? CpuBackend { get; set; }

    /// <summary>Gets or sets a value indicating whether the per-game DSP PRNG seed is overridden.</summary>
    public bool RandomSeedOverride { get; set; }

    /// <summary>Gets or sets the per-game DSP PRNG seed; <see langword="null"/> means the default seed when <see cref="RandomSeedOverride"/> is true.</summary>
    public uint? RandomSeed { get; set; }

    /// <summary>Gets or sets the per-game video region.</summary>
    public VideoRegion? Region { get; set; }

    /// <summary>Gets or sets the per-game compatibility fix mask.</summary>
    public FixMode? FixMode { get; set; }

    /// <summary>Gets or sets the per-game high-resolution presentation mode.</summary>
    public bool? HighResolution { get; set; }

    /// <summary>Gets or sets the per-game true 2x CEL mode.</summary>
    public bool? TrueHighResolution { get; set; }

    /// <summary>Gets or sets the per-game 480i/240p field handling mode.</summary>
    public DeinterlaceMode? Deinterlace { get; set; }

    /// <summary>Gets or sets the per-game Opera DIPIR setting.</summary>
    public bool? OperaDipir { get; set; }

    /// <summary>Gets or sets the per-game Opera soft-reset setting.</summary>
    public bool? OperaSoftReset { get; set; }

    /// <summary>Gets or sets the per-game Portfolio OS SWI HLE setting.</summary>
    public bool? SwiHle { get; set; }

    /// <summary>Gets or sets the per-game CD-DA mix volume (0-1).</summary>
    public float? CdAudioVolume { get; set; }

    /// <summary>Gets or sets whether CD-DA is muted for this game.</summary>
    public bool? CdAudioMuted { get; set; }

    /// <summary>Gets or sets the per-game run-ahead depth.</summary>
    public int? RunAheadFrames { get; set; }

    /// <summary>Gets or sets the per-game presentation frame delay.</summary>
    public int? FrameDelayFrames { get; set; }

    /// <summary>Gets or sets the per-game adaptive-sync presentation request.</summary>
    public bool? Vrr { get; set; }

    /// <summary>Gets or sets the per-game audio/video sync offset in milliseconds.</summary>
    public int? AudioSyncMilliseconds { get; set; }

    /// <summary>Gets or sets the per-game NVRAM storage mode.</summary>
    public NvramStorageMode? NvramStorageMode { get; set; }

    /// <summary>Gets or sets the per-game NVRAM version slot (0-9).</summary>
    public int? NvramVersion { get; set; }

    /// <summary>Gets or sets the per-game active PBUS device count cap (0-8).</summary>
    public int? ActiveInputDevices { get; set; }

    /// <summary>Gets or sets the per-game pinned BIOS MD5, or <see langword="null"/> for automatic selection.</summary>
    public string? BiosMd5 { get; set; }

    /// <summary>Gets a value indicating whether any override is set.</summary>
    [JsonIgnore]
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
        || InputDevices.Count > 0
        || ArmTiming is not null
        || ClioTimers is not null
        || CelTiming is not null
        || CdromTiming is not null
        || CdSpeed is not null
        || CpuClockMultiplier is not null
        || MemoryConfiguration is not null
        || CpuBackend is not null
        || RandomSeedOverride
        || RandomSeed is not null
        || Region is not null
        || FixMode is not null
        || HighResolution is not null
        || TrueHighResolution is not null
        || Deinterlace is not null
        || OperaDipir is not null
        || OperaSoftReset is not null
        || SwiHle is not null
        || CdAudioVolume is not null
        || CdAudioMuted is not null
        || RunAheadFrames is not null
        || FrameDelayFrames is not null
        || Vrr is not null
        || AudioSyncMilliseconds is not null
        || NvramStorageMode is not null
        || NvramVersion is not null
        || ActiveInputDevices is not null
        || BiosMd5 is not null;

    /// <summary>Repairs invalid or out-of-range fields after deserialization.</summary>
    public void Normalize()
    {
        if (Renderer is { } renderer && !Enum.IsDefined(renderer))
        {
            Renderer = null;
        }

        if (OutputResolution is { } output && !Enum.IsDefined(output))
        {
            OutputResolution = null;
        }

        if (Filter is { } filter && !Enum.IsDefined(filter))
        {
            Filter = null;
        }

        if (Aspect is { } aspect && !Enum.IsDefined(aspect))
        {
            Aspect = null;
        }

        if (CustomAspect is { } customAspect
            && (!double.IsFinite(customAspect) || customAspect is < 0.1 or > 10))
        {
            CustomAspect = null;
        }

        if (AudioVolume is { } volume
            && (!float.IsFinite(volume) || volume is < 0 or > 1))
        {
            AudioVolume = null;
        }

        if (Overscan is { } overscan)
        {
            Overscan = overscan.Clamp();
        }

        if (AudioDevice is not null)
        {
            AudioDevice = AudioDevice.Trim();
        }

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (InputDevices is null)
        {
            InputDevices = new List<string>();
        }
        else if (InputDevices.Count > 0)
        {
            InputDevices = AppSettings.NormalizeInputDevices(InputDevices).ToList();
        }

        if (ArmTiming is { } armTiming && !Enum.IsDefined(armTiming))
        {
            ArmTiming = null;
        }

        if (ClioTimers is { } clioTimers && !Enum.IsDefined(clioTimers))
        {
            ClioTimers = null;
        }

        if (CelTiming is { } celTiming && !Enum.IsDefined(celTiming))
        {
            CelTiming = null;
        }

        if (CdromTiming is { } cdromTiming && !Enum.IsDefined(cdromTiming))
        {
            CdromTiming = null;
        }

        if (CdSpeed is { } cdSpeed && !Enum.IsDefined(cdSpeed))
        {
            CdSpeed = null;
        }

        if (CpuClockMultiplier is { } clock
            && (!double.IsFinite(clock) || clock is < 0.5 or > 4.0))
        {
            CpuClockMultiplier = null;
        }

        if (MemoryConfiguration is { } memory && !Enum.IsDefined(memory))
        {
            MemoryConfiguration = null;
        }

        if (CpuBackend is { } cpuBackend && !Enum.IsDefined(cpuBackend))
        {
            CpuBackend = null;
        }

        if (RandomSeed is not null)
        {
            // A concrete seed always implies an override, even if a hand-edited file
            // omitted the companion flag. A null seed keeps its meaning: the core default
            // when RandomSeedOverride is true, or "use global" when false.
            RandomSeedOverride = true;
        }

        if (!RandomSeedOverride)
        {
            RandomSeed = null;
        }

        if (Region is { } region && !Enum.IsDefined(region))
        {
            Region = null;
        }

        // FixMode is a raw compatibility mask, not a small closed enum. Combined flags
        // are valid; bits outside the known FreeDO masks are not.
        if (FixMode is { } fixMode && !IsValidFixMode(fixMode))
        {
            FixMode = null;
        }

        if (Deinterlace is { } deinterlace && !Enum.IsDefined(deinterlace))
        {
            Deinterlace = null;
        }

        if (CdAudioVolume is { } cdVolume
            && (!float.IsFinite(cdVolume) || cdVolume is < 0 or > 1))
        {
            CdAudioVolume = null;
        }

        if (RunAheadFrames is { } runAhead
            && runAhead is < 0 or > AppSettings.MaxRunAheadFrames)
        {
            RunAheadFrames = null;
        }

        if (FrameDelayFrames is { } frameDelay
            && frameDelay is < 0 or > AppSettings.MaxFrameDelayFrames)
        {
            FrameDelayFrames = null;
        }

        if (AudioSyncMilliseconds is { } audioSync
            && audioSync is < AppSettings.MinAudioSyncMilliseconds
                or > AppSettings.MaxAudioSyncMilliseconds)
        {
            AudioSyncMilliseconds = null;
        }

        if (NvramStorageMode is { } nvramMode && !Enum.IsDefined(nvramMode))
        {
            NvramStorageMode = null;
        }

        if (NvramVersion is { } nvramVersion
            && nvramVersion is < NvramLayout.MinVersion or > NvramLayout.MaxVersion)
        {
            NvramVersion = null;
        }

        if (ActiveInputDevices is { } activeDevices
            && activeDevices is < 0 or > PbusEncoder.MaxPorts)
        {
            ActiveInputDevices = null;
        }

        BiosMd5 = NormalizeMd5(BiosMd5);
    }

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

        if (ArmTiming is { } armTiming)
        {
            settings.ArmTiming = armTiming;
        }

        if (ClioTimers is { } clioTimers)
        {
            settings.ClioTimers = clioTimers;
        }

        if (CelTiming is { } celTiming)
        {
            settings.CelTiming = celTiming;
        }

        if (CdromTiming is { } cdromTiming)
        {
            settings.CdromTiming = cdromTiming;
        }

        if (CdSpeed is { } cdSpeed)
        {
            settings.CdSpeed = cdSpeed;
        }

        if (CpuClockMultiplier is { } clock)
        {
            settings.CpuClockMultiplier = clock;
        }

        if (MemoryConfiguration is { } memory)
        {
            settings.MemoryConfiguration = memory;
        }

        if (CpuBackend is { } cpuBackend)
        {
            settings.CpuBackend = cpuBackend;
        }

        if (RandomSeedOverride || RandomSeed is not null)
        {
            settings.RandomSeed = RandomSeed;
        }

        if (Region is { } region)
        {
            settings.Region = region;
            settings.SetRegionOverride(gameId, region);
        }

        if (FixMode is { } fixMode)
        {
            settings.SetFixModeOverride(gameId, fixMode);
        }

        if (HighResolution is { } highResolution)
        {
            settings.HighResolution = highResolution;
        }

        if (TrueHighResolution is { } trueHighResolution)
        {
            settings.TrueHighResolution = trueHighResolution;
            if (trueHighResolution)
            {
                settings.HighResolution = true;
            }
        }

        if (Deinterlace is { } deinterlace)
        {
            settings.Deinterlace = deinterlace;
        }

        if (OperaDipir is { } operaDipir)
        {
            settings.OperaDipir = operaDipir;
        }

        if (OperaSoftReset is { } operaSoftReset)
        {
            settings.OperaSoftReset = operaSoftReset;
        }

        if (SwiHle is { } swiHle)
        {
            settings.SwiHle = swiHle;
        }

        if (CdAudioVolume is { } cdVolume)
        {
            settings.CdAudioVolume = cdVolume;
        }

        if (CdAudioMuted is { } cdMuted)
        {
            settings.CdAudioMuted = cdMuted;
        }

        if (RunAheadFrames is { } runAhead)
        {
            settings.RunAheadFrames = runAhead;
        }

        if (FrameDelayFrames is { } frameDelay)
        {
            settings.FrameDelayFrames = frameDelay;
        }

        if (Vrr is { } vrr)
        {
            settings.Vrr = vrr;
        }

        if (AudioSyncMilliseconds is { } audioSync)
        {
            settings.AudioSyncMilliseconds = audioSync;
        }

        if (NvramStorageMode is { } nvramStorageMode)
        {
            settings.NvramStorageMode = nvramStorageMode;
        }

        if (NvramVersion is { } nvramVersion)
        {
            settings.NvramVersion = nvramVersion;
        }

        if (ActiveInputDevices is { } activeInputDevices)
        {
            settings.ActiveInputDevices = activeInputDevices;
        }

        if (BiosMd5 is not null)
        {
            settings.SetBiosOverride(gameId, BiosMd5);
        }

        if (settings.TrueHighResolution)
        {
            settings.HighResolution = true;
        }
    }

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

    private static string? NormalizeMd5(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim().ToUpperInvariant();
        if (normalized.Length != 32 || !normalized.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        return normalized;
    }
}
