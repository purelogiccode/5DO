using System;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Minimal timer surface used by <see cref="DisplayRefreshController"/>.</summary>
internal interface IDisplayRefreshTimer
{
    /// <summary>Starts the re-presentation loop.</summary>
    void Start();

    /// <summary>Stops the re-presentation loop.</summary>
    void Stop();
}

/// <summary>Wraps a <see cref="DispatcherTimer"/> for the high-refresh presentation loop.</summary>
internal sealed class DispatcherDisplayRefreshTimer : IDisplayRefreshTimer
{
    private readonly DispatcherTimer _timer;

    /// <summary>Initializes the timer with a fixed interval and tick callback.</summary>
    /// <param name="interval">Re-presentation interval.</param>
    /// <param name="tick">Action invoked on each tick.</param>
    public DispatcherDisplayRefreshTimer(TimeSpan interval, Action tick)
    {
        _timer = new DispatcherTimer { Interval = interval };
        _timer.Tick += (_, _) => tick();
    }

    /// <inheritdoc />
    public void Start() => _timer.Start();

    /// <inheritdoc />
    public void Stop() => _timer.Stop();
}

/// <summary>
/// Owns the desktop shell's display refresh loop, VRR/frame-interpolation state, and
/// compositor animation-frame generation.
/// </summary>
/// <remarks>
/// The controller decides whether presentation follows the compositor, re-presents the
/// latest frame on a fixed timer above 60 Hz, or stays render-on-demand. Callbacks let the
/// window provide the current CPU-fallback state, redraw entry point, and animation-frame
/// scheduler without exposing its UI controls to the controller.
/// </remarks>
internal sealed class DisplayRefreshController
{
    private readonly IAppLogger _logger;
    private readonly Func<bool> _cpuSurfaceActive;
    private readonly Action<TimeSpan> _setCpuFrameInterval;
    private readonly Action _presentLatestFrame;
    private readonly Action<Action> _requestAnimationFrame;
    private readonly Func<TimeSpan, Action, IDisplayRefreshTimer> _createTimer;
    private IDisplayRefreshTimer? _displayTimer;
    private bool _displayFrameLoop;
    private int _displayFrameGeneration;
    private bool _frameInterpolationActive;
    private bool _frameInterpolationWasActive;
    private bool _vrrActive;
    private int _configuredDisplayRefreshRate = AppSettings.DefaultDisplayRefreshRate;

    /// <summary>Initializes the display-refresh controller.</summary>
    /// <param name="logger">Logger for display and presentation diagnostics.</param>
    /// <param name="cpuSurfaceActive">Returns whether the CPU fallback owns its render loop.</param>
    /// <param name="setCpuFrameInterval">Updates the CPU surface render-timer interval.</param>
    /// <param name="presentLatestFrame">Requests the active presenter to re-present the latest frame.</param>
    /// <param name="requestAnimationFrame">Schedules a compositor animation-frame callback.</param>
    /// <param name="createTimer">Optional timer factory for tests.</param>
    public DisplayRefreshController(
        IAppLogger logger,
        Func<bool> cpuSurfaceActive,
        Action<TimeSpan> setCpuFrameInterval,
        Action presentLatestFrame,
        Action<Action> requestAnimationFrame,
        Func<TimeSpan, Action, IDisplayRefreshTimer>? createTimer = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(cpuSurfaceActive);
        ArgumentNullException.ThrowIfNull(setCpuFrameInterval);
        ArgumentNullException.ThrowIfNull(presentLatestFrame);
        ArgumentNullException.ThrowIfNull(requestAnimationFrame);
        _logger = logger;
        _cpuSurfaceActive = cpuSurfaceActive;
        _setCpuFrameInterval = setCpuFrameInterval;
        _presentLatestFrame = presentLatestFrame;
        _requestAnimationFrame = requestAnimationFrame;
        _createTimer = createTimer ?? ((interval, tick) => new DispatcherDisplayRefreshTimer(interval, tick));
    }

    /// <summary>Gets the effective configured display refresh rate.</summary>
    public int ConfiguredRefreshRate => _configuredDisplayRefreshRate;

    /// <summary>Gets a value indicating whether source-paced VRR presentation is active.</summary>
    public bool VrrActive => _vrrActive;

    /// <summary>Gets a value indicating whether high-refresh frame interpolation is active.</summary>
    public bool FrameInterpolationActive => _frameInterpolationActive;

    /// <summary>Gets a value indicating whether the compositor animation-frame loop is active.</summary>
    public bool FrameLoopActive => _displayFrameLoop;

    /// <summary>
    /// Applies the configured presentation refresh rate for the effective settings.
    /// </summary>
    /// <param name="effective">Effective per-game settings.</param>
    /// <param name="running">Whether emulation is currently running.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    public void Apply(AppSettings effective, bool running, bool cpuFallback)
    {
        ArgumentNullException.ThrowIfNull(effective);
        Stop();
        _frameInterpolationActive = false;

        int rate;
        try
        {
            rate = effective.ResolveDisplayRefreshRate();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "The configured display refresh rate is out of range; using the default.");
            rate = AppSettings.DefaultDisplayRefreshRate;
        }

        _vrrActive = UsesSourcePacedVrr(effective.Vrr, cpuFallback);
        _configuredDisplayRefreshRate = rate;
        if (cpuFallback)
        {
            // The CPU fallback owns its render loop; retime it instead of stacking a
            // second timer on top. It stays at the 60 Hz cadence by default.
            _setCpuFrameInterval(rate > AppSettings.DefaultDisplayRefreshRate && !effective.Vrr
                ? TimeSpan.FromSeconds(1.0 / rate)
                : TimeSpan.FromMilliseconds(16));
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (!running)
        {
            return;
        }

        if (effective.Vrr)
        {
            // The emulated field rate owns the cadence. Re-presenting the latest
            // frame from the compositor would keep a VRR display at its maximum
            // refresh instead of letting it follow the 3DO's ~59.94 Hz output.
            _logger.ForCategory(LogCategory.Video).Information(
                "Adaptive sync (VRR) presentation requested; swap interval is disabled and each new emulated field is presented without a compositor re-presentation loop.");
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (UsesCompositorDisplayLoop(rate, effective.Vrr, cpuFallback))
        {
            _displayFrameLoop = true;
            int generation = ++_displayFrameGeneration;
            RequestDisplayFrame(generation);
            _logger.ForCategory(LogCategory.Video).Information(
                "Presentation refresh rate follows the compositor.");
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (rate <= AppSettings.DefaultDisplayRefreshRate)
        {
            SetFrameInterpolationState(effective, rate);
            return;
        }

        _displayTimer = _createTimer(TimeSpan.FromSeconds(1.0 / rate), PresentLatest);
        _displayTimer.Start();
        _logger.ForCategory(LogCategory.Video).Information(
            "Presentation refresh rate set to {Rate} Hz.",
            rate);
        SetFrameInterpolationState(effective, rate);
    }

    /// <summary>
    /// Restarts the compositor animation-frame chain with a fresh generation after the
    /// window becomes active again.
    /// </summary>
    public void RestartCompositorLoop()
    {
        if (!_displayFrameLoop)
        {
            return;
        }

        // Restart the chain with a fresh generation so a stale callback that stalled
        // while the window was minimized cannot duplicate it.
        int generation = ++_displayFrameGeneration;
        RequestDisplayFrame(generation);
    }

    /// <summary>Stops any active timer or compositor re-presentation chain.</summary>
    public void Stop()
    {
        _displayTimer?.Stop();
        _displayTimer = null;
        _displayFrameLoop = false;
        _displayFrameGeneration++;
    }

    /// <summary>
    /// Returns whether VRR should present each emulated field directly instead of
    /// re-presenting the latest frame from the compositor.
    /// </summary>
    /// <param name="vrr">Whether adaptive-sync presentation is requested.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    /// <returns><see langword="true"/> when source-paced VRR presentation is active.</returns>
    internal static bool UsesSourcePacedVrr(bool vrr, bool cpuFallback)
    {
        return vrr && !cpuFallback;
    }

    /// <summary>
    /// Returns whether presentation should follow the compositor animation-frame loop.
    /// </summary>
    /// <param name="rate">Configured display refresh rate; zero means match the compositor.</param>
    /// <param name="vrr">Whether adaptive-sync presentation is requested.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    /// <returns><see langword="true"/> when the compositor loop should be started.</returns>
    internal static bool UsesCompositorDisplayLoop(int rate, bool vrr, bool cpuFallback)
    {
        return !cpuFallback && !vrr && rate == 0;
    }

    /// <summary>
    /// Maps renderer kinds that cannot present on the current platform.
    /// </summary>
    /// <remarks>
    /// Avalonia's macOS backend has no OpenGL control, so macOS uses the native Metal
    /// surface (MoltenVK) through the same Vulkan video control Windows and Linux use.
    /// </remarks>
    internal static VideoRendererKind NormalizeRendererKind(VideoRendererKind kind)
    {
        VideoRendererKind normalized = NormalizeRendererKind(kind, OperatingSystem.IsMacOS());
        if (normalized != kind)
        {
            Program.Logger.Information(
                "macOS has no Avalonia OpenGL presenter; using the native Vulkan/MoltenVK surface.");
        }

        return normalized;
    }

    /// <summary>Applies platform renderer constraints for a known operating system.</summary>
    /// <param name="kind">Requested renderer.</param>
    /// <param name="isMacOs">Whether the host is macOS.</param>
    /// <returns>The renderer to use.</returns>
    internal static VideoRendererKind NormalizeRendererKind(VideoRendererKind kind, bool isMacOs)
    {
        if (!isMacOs)
        {
            return kind;
        }

        return kind switch
        {
            VideoRendererKind.OpenGl => VideoRendererKind.Vulkan,
            VideoRendererKind.Direct3D11 => VideoRendererKind.Vulkan,
            _ => kind,
        };
    }

    private void SetFrameInterpolationState(AppSettings effective, int rate)
    {
        var active = rate > AppSettings.DefaultDisplayRefreshRate
            && effective.ResolveFrameInterpolation();
        if (active != _frameInterpolationWasActive)
        {
            if (active)
            {
                _logger.ForCategory(LogCategory.Video).Information(
                    "Frame interpolation enabled: blending the last two completed frames at {Rate} Hz. Emulation, audio, and frame hashes stay at the native rate; the visible output lags the newest field by up to one field.",
                    rate);
            }
            else
            {
                _logger.ForCategory(LogCategory.Video).Information(
                    "Frame interpolation disabled; presenting the latest completed frame.");
            }

            _frameInterpolationWasActive = active;
        }
        else if (!active && effective.FrameInterpolation)
        {
            _logger.ForCategory(LogCategory.Video).Debug(
                "Frame interpolation was requested but needs a fixed display rate above 60 Hz and VRR off.");
        }

        _frameInterpolationActive = active;
    }

    private void RequestDisplayFrame(int generation)
    {
        if (!_displayFrameLoop || generation != _displayFrameGeneration)
        {
            return;
        }

        PresentLatest();
        _requestAnimationFrame(() => RequestDisplayFrame(generation));
    }

    private void PresentLatest()
    {
        _presentLatestFrame();
    }
}
