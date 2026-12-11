using System.Runtime.InteropServices;
using FiveDo.Input;

namespace FiveDo.Host;


/// <summary>Status snapshot published by <see cref="CoreRunner"/> at a low rate.</summary>
/// <param name="Frames">Number of frames executed since the runner started.</param>
/// <param name="ProgramCounter">Current ARM program counter.</param>
/// <param name="Cycles">ARM cycles consumed by the most recent frame.</param>
/// <param name="FramesPerSecond">Measured emulated frame rate over the status interval.</param>
/// <param name="TargetFramesPerSecond">Audio-derived target frame rate, or 0 before measurement.</param>
[StructLayout(LayoutKind.Sequential)]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "Presentation DTO read by the Avalonia shell.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "Presentation DTO read by the Avalonia shell.")]
public readonly record struct CoreStatus(
    long Frames,
    uint ProgramCounter,
    int Cycles,
    double FramesPerSecond,
    double TargetFramesPerSecond)
{
    /// <summary>Gets the measured presented frame rate over the status interval.</summary>
    public double PresentedFramesPerSecond { get; init; }

    /// <summary>Gets the active frame-skip policy.</summary>
    public FrameSkipMode FrameSkipMode { get; init; }

    /// <summary>Gets the effective auto frame-skip cadence (1 = every frame).</summary>
    public int FrameSkipCadence { get; init; } = 1;

    /// <summary>Gets the selected controller state from the most recent frame.</summary>
    public ControllerState Player1 { get; init; }

    /// <summary>Gets the one-based controller port shown by the input display.</summary>
    public int InputPlayer { get; init; } = 1;

    /// <summary>Gets the number of frames whose presentation was skipped.</summary>
    public long SkippedFrames { get; init; }

    /// <summary>Gets a value indicating whether the virtual disc tray is open.</summary>
    public bool TrayOpen { get; init; }

    /// <summary>Gets a value indicating whether the drive reports a disc.</summary>
    public bool DiscPresent { get; init; }

    /// <summary>Gets the number of frames without a guest controller poll.</summary>
    public long LagFrames { get; init; }

    /// <summary>Gets a value indicating whether the most recent frame was a lag frame.</summary>
    public bool IsLagFrame { get; init; }

    /// <summary>Gets the active run-ahead depth in frames.</summary>
    public int RunAheadFrames { get; init; }

    /// <summary>Gets a value indicating whether run-ahead disabled itself because frames overran the budget.</summary>
    public bool RunAheadAutoDisabled { get; init; }

    /// <summary>Gets the active presentation frame delay in frames.</summary>
    public int FrameDelayFrames { get; init; }

    /// <summary>Gets the mean software input-poll-to-frame-submit latency in milliseconds.</summary>
    public double InputLatencyMilliseconds { get; init; }

    /// <summary>Gets the maximum software input-poll-to-frame-submit latency in milliseconds.</summary>
    public double InputLatencyMaxMilliseconds { get; init; }

    /// <summary>Gets the number of retained latency samples.</summary>
    public int LatencySamples { get; init; }

    /// <summary>
    /// Gets the mean core-loop work per pacer tick in milliseconds, excluding the
    /// pacer wait. This is host work (emulation and frame submission), not emulated time.
    /// </summary>
    public double CoreMilliseconds { get; init; }
}
