using System;
using System.Diagnostics;
using Avalonia;
using FiveDo.Host;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Owns presented-frame cadence tracking, overlay rate/log windows, drag/offset state,
/// and deterministic overlay/status formatting for the desktop shell.
/// </summary>
internal sealed class OverlayController
{
    private readonly PresentCadenceMonitor _presentCadence = new();
    private readonly double[] _overlaySamples = new double[PresentCadenceMonitor.WindowCapacity];
    private long _cadenceLogTimestamp;
    private long _displayPresents;
    private long _presentRateStartTicks = Stopwatch.GetTimestamp();
    private bool _overlayDragging;
    private Point _overlayDragStart;
    private double _overlayDragOffsetX;
    private double _overlayDragOffsetY;
    private float _meterPeak;

    /// <summary>Gets a value indicating whether an overlay drag is in progress.</summary>
    public bool IsOverlayDragging => _overlayDragging;

    /// <summary>Gets the number of presented frames since the last rate window closed.</summary>
    public long PresentedFrameCount => _displayPresents;

    /// <summary>Records one presented frame timestamp for cadence tracking.</summary>
    /// <param name="timestamp">Stopwatch timestamp of the presented frame.</param>
    public void RecordPresentedFrame(long timestamp)
    {
        _displayPresents++;
        _presentCadence.Add(timestamp);
    }

    /// <summary>Resets the rolling cadence monitor and the low-rate log timer.</summary>
    public void ResetCadence()
    {
        _presentCadence.Reset();
        _cadenceLogTimestamp = 0;
    }

    /// <summary>Resets only the rolling cadence monitor.</summary>
    public void ResetCadenceMonitor()
    {
        _presentCadence.Reset();
    }

    /// <summary>Gets a cadence snapshot with dropped-frame counting.</summary>
    /// <param name="targetMilliseconds">Expected frame interval in milliseconds.</param>
    /// <param name="snapshot">Computed snapshot.</param>
    /// <returns><see langword="true"/> when at least two intervals were recorded.</returns>
    public bool TryGetCadenceSnapshot(
        double targetMilliseconds,
        out PresentCadenceSnapshot snapshot)
    {
        return _presentCadence.TryGetSnapshot(targetMilliseconds, out snapshot);
    }

    /// <summary>Gets a cadence snapshot without dropped-frame counting.</summary>
    /// <param name="snapshot">Computed snapshot.</param>
    /// <returns><see langword="true"/> when at least two intervals were recorded.</returns>
    public bool TryGetCadenceSnapshot(out PresentCadenceSnapshot snapshot)
    {
        return _presentCadence.TryGetSnapshot(out snapshot);
    }

    /// <summary>Copies chronological cadence samples into the reusable overlay buffer.</summary>
    /// <param name="samples">Receives the internal sample buffer.</param>
    /// <returns>Number of valid samples.</returns>
    public int CopyCadenceSamples(out double[] samples)
    {
        samples = _overlaySamples;
        return _presentCadence.CopySamples(samples);
    }

    /// <summary>
    /// Closes the current presented-frame rate window and formats the optional display
    /// refresh status suffix.
    /// </summary>
    /// <param name="configuredRefreshRate">Configured display refresh rate.</param>
    /// <param name="frameInterpolationActive">Whether interpolation is active.</param>
    /// <param name="vrrActive">Whether source-paced VRR is active.</param>
    /// <param name="nowTimestamp">Current stopwatch timestamp.</param>
    /// <returns>The display status suffix, or an empty string for default 60 Hz non-VRR.</returns>
    public string BuildDisplayStatus(
        int configuredRefreshRate,
        bool frameInterpolationActive,
        bool vrrActive,
        long nowTimestamp)
    {
        long presents = _displayPresents;
        _displayPresents = 0;
        double presentSeconds = (nowTimestamp - _presentRateStartTicks)
            / (double)Stopwatch.Frequency;
        _presentRateStartTicks = nowTimestamp;
        if (configuredRefreshRate == AppSettings.DefaultDisplayRefreshRate && !vrrActive)
        {
            return string.Empty;
        }

        return $"  display {(presentSeconds > 0 ? presents / presentSeconds : 0):F0} Hz"
            + (frameInterpolationActive ? " interp" : vrrActive ? " vrr" : string.Empty);
    }

    /// <summary>
    /// Checks the low-rate cadence log window and returns a snapshot when it is time to
    /// log; the first call only starts the window timer.
    /// </summary>
    /// <param name="nowTimestamp">Current stopwatch timestamp.</param>
    /// <param name="cadence">Computed cadence snapshot when this call should log.</param>
    /// <returns><see langword="true"/> when a cadence line should be logged.</returns>
    public bool TryBeginCadenceLog(long nowTimestamp, out PresentCadenceSnapshot cadence)
    {
        cadence = default;
        if (_cadenceLogTimestamp == 0)
        {
            _cadenceLogTimestamp = nowTimestamp;
            return false;
        }

        // Keep the diagnostic low-rate: one entry per ten seconds is enough to see
        // the cadence and input latency without flooding the log during gameplay.
        if (nowTimestamp - _cadenceLogTimestamp < Stopwatch.Frequency * 10)
        {
            return false;
        }

        if (!_presentCadence.TryGetSnapshot(out cadence))
        {
            return false;
        }

        _cadenceLogTimestamp = nowTimestamp;
        return true;
    }

    /// <summary>Formats the primary overlay status line.</summary>
    public static string FormatOverlayStatus(
        CoreStatus status,
        string display,
        string timing,
        string audio,
        string shown,
        string skip,
        string latency,
        string latencyMode)
    {
        return $"{status.FramesPerSecond,5:F1}/{status.TargetFramesPerSecond:F2} fps{display}{shown}{skip}  "
            + $"{status.Cycles,6} cyc  PC 0x{status.ProgramCounter:x8}  {timing}{audio}{latency}{latencyMode}";
    }

    /// <summary>Formats the overlay cadence statistics line.</summary>
    public static string FormatCadenceStats(PresentCadenceSnapshot cadence)
    {
        return $"p50 {cadence.P50Milliseconds,5:F2}  p95 {cadence.P95Milliseconds,5:F2}  "
            + $"p99 {cadence.P99Milliseconds,5:F2}  max {cadence.Timing.MaxMs,5:F2} ms  "
            + $"drop {cadence.DroppedFrames,2}  {cadence.Hertz:F1} Hz";
    }

    /// <summary>Formats the overlay frame-stage timing line.</summary>
    public static string FormatCadenceStages(
        CoreStatus status,
        double? gpuMilliseconds,
        double presentMilliseconds,
        string stageAudio)
    {
        var stageGpu = gpuMilliseconds is null
            ? string.Empty
            : $"gpu {gpuMilliseconds.Value,4:F2} ms  ";
        return $"core {status.CoreMilliseconds,4:F2} ms  {stageGpu}present {presentMilliseconds,4:F2} ms{stageAudio}";
    }

    /// <summary>Formats the input-display frame/lag line.</summary>
    public static string FormatInputFrameText(CoreStatus status)
    {
        var disc = status.DiscPresent
            ? "disc"
            : status.TrayOpen ? "tray open" : "no disc";
        return $"frame {status.Frames} \u00b7 lag {status.LagFrames}"
            + (status.IsLagFrame ? " LAG" : string.Empty)
            + $" \u00b7 skip {status.SkippedFrames} \u00b7 {disc}";
    }

    /// <summary>Formats the input-display controller button line.</summary>
    public static string FormatInputButtonsText(CoreStatus status)
    {
        return $"P{status.InputPlayer} {PbusDecoder.FormatButtons(status.Player1)}";
    }

    /// <summary>
    /// Formats the decaying audio meter used in the overlay status line and stage view.
    /// </summary>
    /// <param name="level">Current peak level.</param>
    /// <returns>Ten-segment meter and numeric peak.</returns>
    public string FormatAudioMeter(float level)
    {
        // Decay the displayed peak so the bar follows the music instead of flickering
        // with the buffer boundaries.
        _meterPeak = Math.Max(level, _meterPeak * 0.85f);
        var filled = Math.Clamp((int)MathF.Round(_meterPeak * 10f), 0, 10);
        return $"{new string('\u2588', filled)}{new string('\u2591', 10 - filled)} {_meterPeak:F2}";
    }

    /// <summary>Starts an overlay drag from the current pointer and settings offsets.</summary>
    /// <param name="pointer">Pointer position in window coordinates.</param>
    /// <param name="offsetX">Current configured overlay X offset.</param>
    /// <param name="offsetY">Current configured overlay Y offset.</param>
    public void BeginOverlayDrag(Point pointer, double offsetX, double offsetY)
    {
        _overlayDragging = true;
        _overlayDragStart = pointer;
        _overlayDragOffsetX = offsetX;
        _overlayDragOffsetY = offsetY;
    }

    /// <summary>Computes the dragged overlay offset from the pointer position.</summary>
    /// <param name="pointer">Current pointer position in window coordinates.</param>
    /// <param name="offsetX">Unclamped candidate X offset.</param>
    /// <param name="offsetY">Unclamped candidate Y offset.</param>
    /// <returns><see langword="true"/> when a drag is active.</returns>
    public bool TryDragOverlay(Point pointer, out double offsetX, out double offsetY)
    {
        if (!_overlayDragging)
        {
            offsetX = 0;
            offsetY = 0;
            return false;
        }

        offsetX = _overlayDragOffsetX + pointer.X - _overlayDragStart.X;
        offsetY = _overlayDragOffsetY + pointer.Y - _overlayDragStart.Y;
        return true;
    }

    /// <summary>Ends an overlay drag.</summary>
    /// <returns><see langword="true"/> when a drag was active.</returns>
    public bool EndOverlayDrag()
    {
        if (!_overlayDragging)
        {
            return false;
        }

        _overlayDragging = false;
        return true;
    }

    /// <summary>Clamps an overlay offset so the panel remains reachable inside the surface.</summary>
    /// <param name="x">Candidate X offset.</param>
    /// <param name="y">Candidate Y offset.</param>
    /// <param name="surfaceWidth">Host surface width.</param>
    /// <param name="surfaceHeight">Host surface height.</param>
    /// <param name="panelWidth">Overlay panel width.</param>
    /// <param name="panelHeight">Overlay panel height.</param>
    /// <returns>Clamped X and Y offsets.</returns>
    public static (double X, double Y) ClampOverlayOffset(
        double x,
        double y,
        double surfaceWidth,
        double surfaceHeight,
        double panelWidth,
        double panelHeight)
    {
        double maxX = Math.Max(-8, surfaceWidth - panelWidth - 8);
        double maxY = Math.Max(-8, surfaceHeight - panelHeight - 8);
        return (Math.Clamp(x, -8, maxX), Math.Clamp(y, -8, maxY));
    }
}
