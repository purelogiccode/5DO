using System;
using System.Collections.Generic;
using System.Linq;
using FiveDo.Core;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>
/// A per-game snapshot of the machine and presentation options that can differ by title.
/// </summary>
/// <remarks>
/// The profile is stored in <see cref="AppSettings.GameProfiles"/> keyed by 4DO game ID.
/// Scalar timing/CD-DA fields apply to a copied settings object at machine creation; the
/// BIOS/fix/filter/input/NVRAM fields update the corresponding per-game overrides. The
/// live settings are never mutated by <see cref="AppSettings.CreateEffectiveForGame"/>.
/// </remarks>
public sealed class GameProfile
{
    /// <summary>Gets or sets the timing profile label recorded with the snapshot.</summary>
    public EmulationProfile Profile { get; set; } = EmulationProfile.Custom;

    /// <summary>Gets or sets the video region.</summary>
    public VideoRegion Region { get; set; } = VideoRegion.Ntsc;

    /// <summary>Gets or sets the ARM instruction timing mode.</summary>
    public ArmTimingMode ArmTiming { get; set; } = ArmTimingMode.FreeDoCompatible;

    /// <summary>Gets or sets the CLIO timer scheduler mode.</summary>
    public ClioTimerMode ClioTimers { get; set; } = ClioTimerMode.FreeDoCompatible;

    /// <summary>Gets or sets the CEL busy timing mode.</summary>
    public CelTimingMode CelTiming { get; set; } = CelTimingMode.FreeDoCompatible;

    /// <summary>Gets or sets the CD-ROM timing mode.</summary>
    public CdromTimingMode CdromTiming { get; set; } = CdromTimingMode.FreeDoCompatible;

    /// <summary>Gets or sets the CD-ROM speed.</summary>
    public CdSpeed CdSpeed { get; set; } = CdSpeed.X2;

    /// <summary>Gets or sets the DRAM/VRAM capacity layout.</summary>
    public MemoryConfiguration MemoryConfiguration { get; set; } = MemoryConfiguration.Dram2MbVram1Mb;

    /// <summary>Gets or sets the CPU clock multiplier (0.5-4).</summary>
    public double CpuClockMultiplier { get; set; } = 1.0;

    /// <summary>Gets or sets the optional initial DSP PRNG seed, or <see langword="null"/> for the FreeDO default.</summary>
    public uint? RandomSeed { get; set; }

    /// <summary>Gets or sets a value indicating whether CLIO DIPIR semantics are enabled.</summary>
    public bool OperaDipir { get; set; }

    /// <summary>Gets or sets a value indicating whether Opera's soft-reset path is enabled.</summary>
    public bool OperaSoftReset { get; set; }

    /// <summary>Gets or sets a value indicating whether Portfolio OS SWI HLE is enabled.</summary>
    public bool SwiHle { get; set; }

    /// <summary>Gets or sets the guest CPU backend.</summary>
    public CpuBackendKind CpuBackend { get; set; } = CpuBackendKind.Interpreter;

    /// <summary>Gets or sets the CD-DA mix level (0-1).</summary>
    public float CdAudioVolume { get; set; } = 0.8f;

    /// <summary>Gets or sets a value indicating whether CD-DA mixing is muted.</summary>
    public bool CdAudioMuted { get; set; }

    /// <summary>Gets or sets the per-game run-ahead depth, or <see langword="null"/> for the global value.</summary>
    public int? RunAheadFrames { get; set; }

    /// <summary>Gets or sets the per-game presentation frame delay, or <see langword="null"/> for the global value.</summary>
    public int? FrameDelayFrames { get; set; }

    /// <summary>Gets or sets the per-game adaptive-sync request, or <see langword="null"/> for the global value.</summary>
    public bool? Vrr { get; set; }

    /// <summary>Gets or sets the per-game audio sync offset, or <see langword="null"/> for the global value.</summary>
    public int? AudioSyncMilliseconds { get; set; }

    /// <summary>Gets or sets the pinned BIOS MD5, or an empty string for automatic selection.</summary>
    public string BiosMd5 { get; set; } = string.Empty;

    /// <summary>Gets or sets the per-game fix mask, or <see langword="null"/> for automatic fixes.</summary>
    public FixMode? FixMode { get; set; }

    /// <summary>Gets or sets the per-game presentation renderer, or <see langword="null"/> for the global renderer.</summary>
    public VideoRendererKind? Renderer { get; set; }

    /// <summary>Gets or sets the per-game output resolution, or <see langword="null"/> for the global resolution.</summary>
    public OutputResolution? OutputResolution { get; set; }

    /// <summary>Gets or sets the per-game aspect policy, or <see langword="null"/> for the global policy.</summary>
    public AspectMode? Aspect { get; set; }

    /// <summary>Gets or sets the per-game custom aspect ratio, or <see langword="null"/> for the global value.</summary>
    public double? CustomAspect { get; set; }

    /// <summary>Gets or sets the per-game vsync request, or <see langword="null"/> for the global value.</summary>
    public bool? Vsync { get; set; }

    /// <summary>Gets or sets the per-game OpenAL output device. <see langword="null"/> uses the global device.</summary>
    public string? AudioDevice { get; set; }

    /// <summary>Gets or sets the per-game master volume (0-1), or <see langword="null"/> for the global volume.</summary>
    public float? AudioVolume { get; set; }

    /// <summary>Gets or sets the per-game video filter, or <see langword="null"/> for the global filter.</summary>
    public VideoFilter? Filter { get; set; }

    /// <summary>Gets or sets the per-game 480i/240p field handling mode, or <see langword="null"/> for the global mode.</summary>
    public DeinterlaceMode? Deinterlace { get; set; }

    /// <summary>Gets or sets the per-game high-resolution mode, or <see langword="null"/> for the global mode.</summary>
    public bool? HighResolution { get; set; }

    /// <summary>
    /// Gets or sets the per-game true 2x CEL mode, or <see langword="null"/> for the global mode.
    /// It is available for every title; only Jurassic Park Interactive and Family Feud
    /// are visually validated.
    /// </summary>
    public bool? TrueHighResolution { get; set; }

    /// <summary>Gets or sets the per-game presentation crop, or <see langword="null"/> for the global crop.</summary>
    public CropInsets? Overscan { get; set; }

    /// <summary>Gets or sets the six per-game PBUS devices, or an empty list for the global list.</summary>
    public IList<string> InputDevices { get; set; } = new List<string>();

    /// <summary>Gets or sets the per-game NVRAM storage mode, or <see langword="null"/> for the global mode.</summary>
    public NvramStorageMode? NvramStorageMode { get; set; }

    /// <summary>Gets or sets the per-game NVRAM version (0-9), or <see langword="null"/> for the global version.</summary>
    public int? NvramVersion { get; set; }

    /// <summary>Gets or sets the named cheat bundle for the game, or an empty string.</summary>
    public string CheatBundle { get; set; } = string.Empty;

    /// <summary>Gets a value indicating whether any safe per-game override is set.</summary>
    public bool HasSafeOverrides =>
        Renderer is not null
        || OutputResolution is not null
        || Aspect is not null
        || CustomAspect is not null
        || Vsync is not null
        || AudioDevice is not null
        || AudioVolume is not null
        || Filter is not null
        || InputDevices.Count > 0;

    /// <summary>Creates an independent copy of the profile.</summary>
    /// <returns>A profile with its own device list.</returns>
    public GameProfile Clone()
    {
        var clone = (GameProfile)MemberwiseClone();
        clone.InputDevices = new List<string>(InputDevices);
        return clone;
    }

    /// <summary>Captures the current global timing, CD-DA, and presentation options.</summary>
    /// <param name="settings">Source settings.</param>
    /// <param name="gameId">Optional game ID used to snapshot per-game overrides.</param>
    /// <returns>A profile snapshot.</returns>
    public static GameProfile FromSettings(AppSettings settings, string? gameId = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var profile = new GameProfile
        {
            Profile = settings.Profile,
            Region = settings.Region,
            ArmTiming = settings.ArmTiming,
            ClioTimers = settings.ClioTimers,
            CelTiming = settings.CelTiming,
            CdromTiming = settings.CdromTiming,
            CdSpeed = settings.CdSpeed,
            MemoryConfiguration = settings.MemoryConfiguration,
            CpuClockMultiplier = settings.CpuClockMultiplier,
            RandomSeed = settings.RandomSeed,
            OperaDipir = settings.OperaDipir,
            OperaSoftReset = settings.OperaSoftReset,
            SwiHle = settings.SwiHle,
            CpuBackend = settings.CpuBackend,
            CdAudioVolume = settings.CdAudioVolume,
            CdAudioMuted = settings.CdAudioMuted,
            RunAheadFrames = settings.RunAheadFrames,
            FrameDelayFrames = settings.FrameDelayFrames,
            Vrr = settings.Vrr,
            AudioSyncMilliseconds = settings.AudioSyncMilliseconds,
            Renderer = settings.Renderer,
            OutputResolution = settings.OutputResolution,
            Aspect = settings.Aspect,
            CustomAspect = settings.CustomAspect,
            Vsync = settings.Vsync,
            AudioDevice = settings.AudioDevice,
            AudioVolume = settings.Volume,
            HighResolution = settings.HighResolution,
            TrueHighResolution = settings.TrueHighResolution,
            Deinterlace = settings.Deinterlace,
            Overscan = settings.ResolveOverscan(),
            NvramStorageMode = settings.NvramStorageMode,
            NvramVersion = settings.NvramVersion,
        };

        if (!string.IsNullOrWhiteSpace(gameId))
        {
            profile.BiosMd5 = settings.GetBiosOverride(gameId) ?? string.Empty;
            profile.FixMode = settings.GetFixModeOverride(gameId);
            profile.Filter = settings.GetFilterOverride(gameId);
            profile.InputDevices = settings.GetInputDeviceOverride(gameId)?.ToList() ?? [];
        }

        return profile;
    }

    /// <summary>Applies this profile to the supplied settings.</summary>
    /// <param name="settings">Destination settings.</param>
    /// <param name="gameId">Optional game ID used to apply per-game overrides.</param>
    public void ApplyTo(AppSettings settings, string? gameId = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Profile = Profile;
        settings.Region = Region;
        settings.ArmTiming = ArmTiming;
        settings.ClioTimers = ClioTimers;
        settings.CelTiming = CelTiming;
        settings.CdromTiming = CdromTiming;
        settings.CdSpeed = CdSpeed;
        settings.MemoryConfiguration = MemoryConfiguration;
        settings.CpuClockMultiplier = CpuClockMultiplier;
        settings.RandomSeed = RandomSeed;
        settings.OperaDipir = OperaDipir;
        settings.OperaSoftReset = OperaSoftReset;
        settings.SwiHle = SwiHle;
        settings.CpuBackend = CpuBackend;
        settings.CdAudioVolume = CdAudioVolume;
        settings.CdAudioMuted = CdAudioMuted;
        if (RunAheadFrames is { } runAheadFrames)
        {
            settings.RunAheadFrames = runAheadFrames;
        }

        if (FrameDelayFrames is { } frameDelayFrames)
        {
            settings.FrameDelayFrames = frameDelayFrames;
        }

        if (Vrr is { } vrr)
        {
            settings.Vrr = vrr;
        }

        if (Renderer is { } renderer)
        {
            settings.Renderer = renderer;
        }

        if (OutputResolution is { } outputResolution)
        {
            settings.OutputResolution = outputResolution;
        }

        if (Aspect is { } aspect)
        {
            settings.Aspect = aspect;
        }

        if (CustomAspect is { } customAspect)
        {
            settings.CustomAspect = customAspect;
        }

        if (Vsync is { } vsync)
        {
            settings.Vsync = vsync;
        }

        if (AudioDevice is not null)
        {
            settings.AudioDevice = AudioDevice;
        }

        if (AudioVolume is { } audioVolume)
        {
            settings.Volume = audioVolume;
        }

        if (AudioSyncMilliseconds is { } audioSyncMilliseconds)
        {
            settings.AudioSyncMilliseconds = audioSyncMilliseconds;
        }

        if (Deinterlace is { } deinterlace)
        {
            settings.Deinterlace = deinterlace;
        }

        if (string.IsNullOrWhiteSpace(gameId))
        {
            return;
        }

        settings.SetBiosOverride(gameId, string.IsNullOrWhiteSpace(BiosMd5) ? null : BiosMd5);
        settings.SetFixModeOverride(gameId, FixMode);
        settings.SetFilterOverride(gameId, Filter);
        if (HighResolution is { } highResolution)
        {
            settings.HighResolution = highResolution;
        }

        if (TrueHighResolution is { } trueHighResolution)
        {
            settings.TrueHighResolution = trueHighResolution;
        }

        if (Overscan is { } overscan)
        {
            settings.SetOverscan(overscan);
        }

        settings.SetInputDeviceOverride(
            gameId,
            InputDevices is null or { Count: 0 } ? null : new List<string>(InputDevices));
        if (NvramStorageMode is { } nvramStorageMode)
        {
            settings.NvramStorageMode = nvramStorageMode;
        }

        if (NvramVersion is { } nvramVersion)
        {
            settings.NvramVersion = nvramVersion;
        }
    }
}
