using System;
using FiveDo.Core;
using FiveDo.Host.Rewind;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Video;

namespace FiveDo.Host.Session;

/// <summary>Optional presentation and host hooks applied while creating a machine.</summary>
/// <param name="PbusSource">Input source polled at the V1 line.</param>
/// <param name="BeforeFrame">Callback invoked before each emulated frame.</param>
/// <param name="Deinterlace">Presentation-side interlace handling mode.</param>
/// <param name="CdAudioVolume">CD-DA mix volume.</param>
/// <param name="CdAudioMuted">Whether CD-DA playback is muted.</param>
/// <param name="OdeRoot">Optional ODE virtual-disc root.</param>
public sealed record GameSessionOptions(
    IPbusSource? PbusSource = null,
    Action? BeforeFrame = null,
    DeinterlaceMode Deinterlace = DeinterlaceMode.Bob,
    float CdAudioVolume = 0.8f,
    bool CdAudioMuted = false,
    string? OdeRoot = null);

/// <summary>
/// A bootstrapped emulated machine together with the effective settings and ODE root
/// selected for the session.
/// </summary>
/// <remarks>
/// Both the desktop shell and CLI boot paths create machines through
/// <see cref="GameSessionBootstrapper"/> so tuning, ODE-root resolution, CD-DA volume,
/// interlace mode, and input hooks are applied consistently.
/// </remarks>
public sealed class EmulationSession
{
    internal EmulationSession(
        FiveDoMachine machine,
        EmulatorTuning tuning,
        AppSettings effectiveSettings,
        string? gameId,
        string? odeRoot,
        bool odeRootConfigured)
    {
        Machine = machine;
        Tuning = tuning;
        EffectiveSettings = effectiveSettings;
        GameId = gameId;
        OdeRoot = odeRoot;
        OdeRootConfigured = odeRootConfigured;
    }

    /// <summary>Gets the emulated machine.</summary>
    public FiveDoMachine Machine { get; }

    /// <summary>Gets the tuning used to construct the machine.</summary>
    public EmulatorTuning Tuning { get; }

    /// <summary>Gets the effective per-game settings snapshot.</summary>
    public AppSettings EffectiveSettings { get; }

    /// <summary>Gets the 4DO game ID associated with the session, when known.</summary>
    public string? GameId { get; }

    /// <summary>Gets the resolved ODE virtual-disc root, or null when unavailable or unset.</summary>
    public string? OdeRoot { get; }

    /// <summary>Gets a value indicating whether an ODE root was configured but unavailable.</summary>
    public bool OdeRootConfigured { get; }

    /// <summary>Resets the machine and creates a fresh session timeline.</summary>
    public void Reset()
    {
        Machine.Reset();
    }
}

/// <summary>Shared machine and session bootstrapping for the desktop and CLI hosts.</summary>
public static class GameSessionBootstrapper
{
    /// <summary>Gets the default CD-DA volume used when no setting is supplied.</summary>
    public const float DefaultCdAudioVolume = 0.8f;

    /// <summary>Resolves the effective tuning for a game.</summary>
    /// <param name="settings">Global settings.</param>
    /// <param name="gameId">Optional 4DO game ID.</param>
    /// <returns>The validated tuning including the resolved per-game fix mode.</returns>
    public static EmulatorTuning ResolveTuning(AppSettings settings, string? gameId = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AppSettings effective = settings.CreateEffectiveForGame(gameId);
        return ResolveTuningFromEffective(effective, gameId);
    }

    /// <summary>Resolves tuning from an already effective settings snapshot.</summary>
    /// <param name="effectiveSettings">Per-game effective settings.</param>
    /// <param name="gameId">Optional 4DO game ID.</param>
    /// <returns>The validated tuning including the resolved per-game fix mode.</returns>
    private static EmulatorTuning ResolveTuningFromEffective(AppSettings effectiveSettings, string? gameId)
    {
        ArgumentNullException.ThrowIfNull(effectiveSettings);
        return effectiveSettings.CreateEmulatorTuning() with
        {
            FixMode = effectiveSettings.ResolveFixMode(gameId),
        };
    }

    /// <summary>
    /// Compares a machine's active tuning with the tuning the settings would produce now.
    /// </summary>
    /// <param name="machine">Existing machine.</param>
    /// <param name="effectiveSettings">Per-game effective settings.</param>
    /// <param name="gameId">Optional 4DO game ID.</param>
    /// <returns><see langword="true"/> when a restart is not required for tuning changes.</returns>
    public static bool MatchesTuning(FiveDoMachine machine, AppSettings effectiveSettings, string? gameId)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(effectiveSettings);
        EmulatorTuning desired = ResolveTuningFromEffective(effectiveSettings, gameId);
        EmulatorTuning current = machine.Tuning;
        return current.ArmClock == desired.ArmClock
            && current.Region == desired.Region
            && current.ArmTiming == desired.ArmTiming
            && current.ClioTimers == desired.ClioTimers
            && current.CelTiming == desired.CelTiming
            && current.CdromTiming == desired.CdromTiming
            && current.CdSpeed == desired.CdSpeed
            && current.MemoryConfiguration == desired.MemoryConfiguration
            && current.RandomSeed == desired.RandomSeed
            && current.CpuBackend == desired.CpuBackend
            && current.HighResolution == desired.HighResolution
            && current.TrueHighResolution == desired.TrueHighResolution
            && current.OperaDipir == desired.OperaDipir
            && current.OperaSoftReset == desired.OperaSoftReset
            && current.SwiHle == desired.SwiHle
            && machine.Compatibility.FixMode == desired.FixMode;
    }

    /// <summary>
    /// Creates an emulated machine and session from settings.
    /// </summary>
    /// <param name="settings">Global settings.</param>
    /// <param name="gameId">Optional 4DO game ID.</param>
    /// <param name="pbusSource">Optional input source.</param>
    /// <param name="beforeFrame">Optional pre-frame callback.</param>
    /// <returns>The bootstrapped session.</returns>
    public static EmulationSession Create(
        AppSettings settings,
        string? gameId,
        IPbusSource? pbusSource = null,
        Action? beforeFrame = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return CreateFromEffective(
            settings.CreateEffectiveForGame(gameId),
            gameId,
            pbusSource,
            beforeFrame);
    }

    /// <summary>
    /// Creates an emulated machine and session from an effective per-game settings snapshot.
    /// </summary>
    /// <param name="effective">Effective per-game settings.</param>
    /// <param name="gameId">Optional 4DO game ID.</param>
    /// <param name="pbusSource">Optional input source.</param>
    /// <param name="beforeFrame">Optional pre-frame callback.</param>
    /// <returns>The bootstrapped session.</returns>
    public static EmulationSession CreateFromEffective(
        AppSettings effective,
        string? gameId,
        IPbusSource? pbusSource = null,
        Action? beforeFrame = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        EmulatorTuning tuning = ResolveTuningFromEffective(effective, gameId);
        bool odeRootConfigured = !string.IsNullOrWhiteSpace(effective.OdeRoot);
        bool odeRootAvailable = effective.TryResolveOdeRoot(out string odeRoot);
        var options = new GameSessionOptions(
            PbusSource: pbusSource,
            BeforeFrame: beforeFrame,
            Deinterlace: effective.Deinterlace,
            CdAudioVolume: effective.CdAudioVolume,
            CdAudioMuted: effective.CdAudioMuted,
            OdeRoot: odeRootAvailable ? odeRoot : null);
        FiveDoMachine machine = CreateMachine(tuning, options);
        return new EmulationSession(
            machine,
            tuning,
            effective,
            gameId,
            odeRootAvailable ? odeRoot : null,
            odeRootConfigured && !odeRootAvailable);
    }

    /// <summary>
    /// Creates the dedicated core runner for a bootstrapped machine.
    /// </summary>
    /// <param name="machine">Machine owned by the session.</param>
    /// <param name="frameSink">Optional per-frame sink invoked on the core thread.</param>
    /// <param name="statusSink">Optional low-rate status sink invoked on the core thread.</param>
    /// <param name="rewindOptions">Optional rewind configuration.</param>
    /// <param name="logger">Optional logger; defaults to the process host machine logger.</param>
    /// <returns>A new core runner; the caller owns and disposes it.</returns>
    public static CoreRunner CreateRunner(
        FiveDoMachine machine,
        Action<VdlFrame>? frameSink = null,
        Action<CoreStatus>? statusSink = null,
        RewindOptions? rewindOptions = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        return new CoreRunner(machine, frameSink, statusSink, rewindOptions, logger);
    }

    /// <summary>
    /// Creates an emulated machine from an explicit tuning and host options.
    /// </summary>
    /// <param name="tuning">Validated machine tuning.</param>
    /// <param name="options">Optional host hooks and presentation values.</param>
    /// <returns>The constructed machine.</returns>
    public static FiveDoMachine CreateMachine(EmulatorTuning tuning, GameSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        options ??= new GameSessionOptions();
        var machine = new FiveDoMachine(tuning)
        {
            PbusSource = options.PbusSource,
            BeforeFrame = options.BeforeFrame,
            Deinterlace = options.Deinterlace,
            CdAudioVolume = options.CdAudioVolume,
            CdAudioMuted = options.CdAudioMuted,
        };
        if (!string.IsNullOrWhiteSpace(options.OdeRoot))
        {
            machine.Cdrom.OdeRoot = options.OdeRoot;
        }

        return machine;
    }
}
