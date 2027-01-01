using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Video;
using FiveDo.Video.Vulkan;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Hosts a native Win32, X11, or macOS Metal Vulkan swapchain inside the Avalonia window.
/// </summary>
/// <remarks>
/// <para>
/// The control owns a native child surface positioned over the control's arranged
/// rectangle. The existing <see cref="VulkanOffscreenRenderer"/> renders into its
/// offscreen output image and blits that image into the child surface's swapchain, so the
/// steady-state path has no GPU-to-CPU readback and no <c>WriteableBitmap</c> upload.
/// </para>
/// <para>
/// A native child surface is used because Avalonia 12 does not expose a Vulkan control
/// base. On Windows the child HWND is click-through (<c>HTTRANSPARENT</c>) and
/// non-activating; on Linux the X11 child uses an empty <c>ShapeInput</c> region; on macOS
/// the <c>NSView</c> subclass returns <see langword="nil"/> from <c>hitTest:</c>. All three
/// keep keyboard and mouse focus in Avalonia. Other platforms fall back to the
/// offscreen/readback presenter.
/// </para>
/// </remarks>
public sealed class VulkanVideoSurface : Control, IDisposable
{
    private const uint WsChild = 0x40000000;
    private const uint WsVisible = 0x10000000;
    private const uint WsClipSiblings = 0x04000000;
    private const uint WsClipChildren = 0x02000000;
    private const uint WsExNoActivate = 0x08000000;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const int WmEraseBkgnd = 0x0014;
    private const int WmNcHitTest = 0x0084;
    private const int WmMouseActivate = 0x0021;
    private const int HtTransparent = -1;
    private const int MaNoActivate = 3;
    private const int BlackBrush = 4;
    private const int ErrorClassAlreadyExists = 1410;
    private const string WindowClassName = "FiveDoVulkanVideoSurface";

    private static readonly WndProc WindowProcedure = ChildWindowProcedure;
    private static bool _classRegistered;

    private readonly IAppLogger _logger;
    private readonly VdlFrameMailbox _mailbox = new();
    private readonly VdlFrame _presentFrame = new();
    private readonly FrameInterpolator _interpolator = new();
    private readonly Action _presentAction;
    private int _presentRequestPending;
    private VulkanOffscreenRenderer? _renderer;
    private RendererSettings _settings = new();
    private nint _parentHandle;
    private nint _childHandle;
    private X11ChildSurface? _x11Child;
    private MacMetalSurface? _macSurface;
    private bool _startPending;
    private volatile bool _started;
    private volatile bool _presentationVisible;
    private long _renderedSequence = -1;
    private long _interpolationSequence = -1;
    private long _submittedTimestamp;
    private long _lastSubmitTimestamp;
    private long _submitIntervalTicks;
    private bool _interpolationFrameLogged;
    private int _childX = int.MinValue;
    private int _childY;
    private int _childWidth;
    private int _childHeight;
    private int _outputWidth;
    private int _outputHeight;
    private double _childLogicalX = double.NaN;
    private double _childLogicalY;
    private double _childLogicalWidth;
    private double _childLogicalHeight;
    private double _childScale = 1;
    private bool _firstFrameLogged;
    private int _loggedSwapchainWidth;
    private int _loggedSwapchainHeight;
    private double _presentMilliseconds;

    /// <summary>Initializes a new instance of the <see cref="VulkanVideoSurface"/> class.</summary>
    public VulkanVideoSurface()
        : this(null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VulkanVideoSurface"/> class.</summary>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public VulkanVideoSurface(IAppLogger? logger)
    {
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        _presentAction = PresentLatestFrame;
        ClipToBounds = true;
        IsVisible = false;
    }

    /// <summary>Raised on the UI thread when the Vulkan surface fails.</summary>
    public event EventHandler<VulkanFailedEventArgs>? Failed;

    /// <summary>Raised on the UI thread when the Vulkan device and swapchain are ready.</summary>
    public event EventHandler? Started;

    /// <summary>Raised on the UI thread after a frame is presented.</summary>
    public event EventHandler<FramePresentedEventArgs>? FramePresented;

    /// <summary>Gets or sets the renderer settings.</summary>
    public RendererSettings Settings
    {
        get => _settings;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _settings = value;
            if (_renderer is not null)
            {
                _renderer.Settings = value;
                _renderer.SetVsync(value.Vsync);
                RequestRedraw();
                TryUpdateChildBounds();
            }
        }
    }

    /// <summary>Gets a value indicating whether the native Vulkan surface is running.</summary>
    public bool IsRunning => _started;

    /// <summary>Gets the Vulkan device name, or <see langword="null"/> before initialization.</summary>
    public string? DeviceName => _renderer?.DeviceName;

    /// <summary>Gets the CPU time spent presenting the most recent frame, in milliseconds.</summary>
    public double PresentMilliseconds => _presentMilliseconds;

    /// <summary>Gets the most recent GPU frame time, or <see langword="null"/> when unavailable.</summary>
    public double? GpuMilliseconds => _renderer?.GpuMilliseconds;

    /// <summary>Gets a value indicating whether the swapchain is presenting with FIFO vsync.</summary>
    public bool VsyncActive => _renderer?.SwapchainActive == true
        && string.Equals(_renderer.PresentMode, "fifo", StringComparison.Ordinal);

    /// <summary>
    /// Creates the child window and initializes the Vulkan swapchain.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the surface is ready or will start when the control is
    /// attached; <see langword="false"/> when the platform cannot host the surface.
    /// </returns>
    /// <exception cref="PlatformNotSupportedException">The platform cannot host a native surface.</exception>
    /// <exception cref="InvalidOperationException">The window handle or Vulkan device is unavailable.</exception>
    public bool Start()
    {
        if (_started)
        {
            return true;
        }

        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException(
                "The embedded Vulkan surface supports Win32, Linux/X11, and macOS windows.");
        }

        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            // The MainWindow selects its renderer before the control is attached to the
            // visual tree. Start on attachment instead of falling back to the CPU.
            _startPending = true;
            return true;
        }

        var platformHandle = topLevel.TryGetPlatformHandle();
        if (platformHandle is null || platformHandle.Handle == 0)
        {
            // The native window may not exist yet during startup; retry on layout.
            _startPending = true;
            return true;
        }

        _parentHandle = platformHandle.Handle;

        var (windowWidth, windowHeight) = GetPixelSize(topLevel);
        var (width, height) = ResolveOutputSize(windowWidth, windowHeight);
        if (OperatingSystem.IsWindows())
        {
            _childHandle = CreateChildWindow(_parentHandle, windowWidth, windowHeight);
        }
        else if (OperatingSystem.IsMacOS())
        {
            Point logical = this.TranslatePoint(new Point(0, 0), topLevel) ?? new Point(0, 0);
            double scale = topLevel.RenderScaling;
            _macSurface = new MacMetalSurface(
                _parentHandle,
                logical.X,
                logical.Y,
                Math.Max(1, Bounds.Width),
                Math.Max(1, Bounds.Height),
                scale);
        }
        else
        {
            _x11Child = new X11ChildSurface(_parentHandle, windowWidth, windowHeight);
        }

        try
        {
            _renderer = new VulkanOffscreenRenderer(_logger)
            {
                Settings = _settings,
                CaptureToFrame = false,
            };
            VulkanSurface surface = _macSurface is not null
                ? _macSurface.Surface
                : _x11Child is not null
                    ? _x11Child.Surface
                    : VulkanSurface.ForWin32(_childHandle);
            _renderer.InitializeSurface(surface, width, height, _settings.Vsync);
        }
        catch (Exception exception)
        {
            _logger.Debug("Vulkan surface initialization failed; cleaning up the child window.", exception);
            _renderer?.Dispose();
            _renderer = null;
            DestroyChildWindow();
            _startPending = false;
            throw;
        }

        _started = true;
        _startPending = false;
        _renderedSequence = -1;
        _interpolator.Reset();
        _interpolationSequence = -1;
        _interpolationFrameLogged = false;
        _lastSubmitTimestamp = 0;
        _submitIntervalTicks = 0;
        try
        {
            UpdateChildBounds();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Let the caller fall back instead of leaving a half-started surface behind.
            _logger.Debug("Vulkan surface resize failed during startup.", exception);
            Stop();
            throw;
        }

        SetChildVisible(_presentationVisible);
        Started?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Stops presentation and releases the child window and Vulkan device.</summary>
    public void Stop()
    {
        if (!_started && _renderer is null && !HasNativeWindow)
        {
            _startPending = false;
            _presentationVisible = false;
            return;
        }

        _started = false;
        _startPending = false;
        _presentationVisible = false;
        _renderedSequence = -1;
        _interpolator.Reset();
        _interpolationSequence = -1;
        _interpolationFrameLogged = false;
        _lastSubmitTimestamp = 0;
        _submitIntervalTicks = 0;
        _firstFrameLogged = false;
        _renderer?.Dispose();
        _renderer = null;
        DestroyChildWindow();
        _childX = int.MinValue;
        _childY = 0;
        _childWidth = 0;
        _childHeight = 0;
        _childLogicalX = double.NaN;
        _childLogicalY = 0;
        _childLogicalWidth = 0;
        _childLogicalHeight = 0;
        _childScale = 1;
    }

    /// <summary>Shows or hides the native child window without destroying the device.</summary>
    /// <param name="visible">Whether the emulation video should be visible.</param>
    public void SetPresentationVisible(bool visible)
    {
        _presentationVisible = visible;
        SetChildVisible(visible);

        if (visible && _started)
        {
            TryUpdateChildBounds();
            RequestPresent();
        }
    }

    /// <summary>Drops the interpolation pair after a pause, step, rewind, state load, or disc change.</summary>
    public void ResetInterpolation()
    {
        _interpolator.Reset();
        _interpolationSequence = -1;
        _interpolationFrameLogged = false;
    }

    /// <summary>Copies one machine frame into the presentation mailbox.</summary>
    /// <param name="frame">Completed machine frame.</param>
    public void SubmitFrame(VdlFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        long now = Stopwatch.GetTimestamp();
        long previous = Interlocked.Exchange(ref _lastSubmitTimestamp, now);
        if (previous > 0 && now > previous)
        {
            Interlocked.Exchange(ref _submitIntervalTicks, now - previous);
        }

        Interlocked.Exchange(ref _submittedTimestamp, now);
        _mailbox.Write(frame);
        if (_started)
        {
            RequestPresent();
        }
    }

    /// <summary>Forces the next render pass to present the latest frame.</summary>
    public void RequestRedraw()
    {
        _renderedSequence = -1;
        if (_started)
        {
            RequestPresent();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
        if (_startPending && !_started)
        {
            try
            {
                Start();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("Vulkan surface start failed during attachment.", exception);
                Stop();
                Failed?.Invoke(this, new VulkanFailedEventArgs(exception));
            }
        }
        else if (_started)
        {
            TryUpdateChildBounds();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        LayoutUpdated -= OnLayoutUpdated;
        bool restart = _started || _startPending;
        bool visible = _presentationVisible;
        Stop();
        if (restart)
        {
            _startPending = true;
            _presentationVisible = visible;
        }

        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        LayoutUpdated -= OnLayoutUpdated;
        Stop();
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_startPending && !_started)
        {
            try
            {
                Start();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("Vulkan surface start failed during layout.", exception);
                Stop();
                Failed?.Invoke(this, new VulkanFailedEventArgs(exception));
            }

            return;
        }

        if (_started)
        {
            TryUpdateChildBounds();
        }
    }

    private void RequestPresent()
    {
        if (Interlocked.Exchange(ref _presentRequestPending, 1) != 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(_presentAction, DispatcherPriority.Render);
    }

    private void PresentLatestFrame()
    {
        Interlocked.Exchange(ref _presentRequestPending, 0);
        if (!_started || !_presentationVisible || _renderer is null)
        {
            return;
        }

        var sequence = _mailbox.Sequence;
        if (sequence == _renderedSequence)
        {
            return;
        }

        var start = Stopwatch.GetTimestamp();
        try
        {
            _x11Child?.Raise();
            _macSurface?.Raise();
            sequence = _mailbox.ReadWithSequence(_presentFrame);
            _renderedSequence = sequence;
            _renderer.PatternScale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0);
            _renderer.Present(SelectPresentationFrame(sequence));
            _presentMilliseconds =
                (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            if (!_firstFrameLogged)
            {
                _firstFrameLogged = true;
                _loggedSwapchainWidth = _renderer.SwapchainWidth;
                _loggedSwapchainHeight = _renderer.SwapchainHeight;
                _logger.Information(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Vulkan surface presented its first frame (swapchain {_renderer.SwapchainWidth}x{_renderer.SwapchainHeight}, output {_renderer.OutputWidth}x{_renderer.OutputHeight}, viewport {_renderer.ViewportX},{_renderer.ViewportY} {_renderer.ViewportWidth}x{_renderer.ViewportHeight})."));
            }
            else if (_renderer.SwapchainWidth != _loggedSwapchainWidth
                     || _renderer.SwapchainHeight != _loggedSwapchainHeight)
            {
                _loggedSwapchainWidth = _renderer.SwapchainWidth;
                _loggedSwapchainHeight = _renderer.SwapchainHeight;
                _logger.Information(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Vulkan surface resized (swapchain {_renderer.SwapchainWidth}x{_renderer.SwapchainHeight}, output {_renderer.OutputWidth}x{_renderer.OutputHeight}, viewport {_renderer.ViewportX},{_renderer.ViewportY} {_renderer.ViewportWidth}x{_renderer.ViewportHeight})."));
            }

            FramePresented?.Invoke(
                this,
                new FramePresentedEventArgs(_presentMilliseconds, _renderer.GpuMilliseconds));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.Debug("Vulkan frame presentation failed.", exception);
            Stop();
            Failed?.Invoke(this, new VulkanFailedEventArgs(exception));
        }
    }

    private VdlFrame SelectPresentationFrame(long sequence)
    {
        if (!_settings.FrameInterpolation)
        {
            _interpolator.Reset();
            _interpolationSequence = sequence;
            _interpolationFrameLogged = false;
            return _presentFrame;
        }

        if (sequence != _interpolationSequence)
        {
            long timestamp = Interlocked.Read(ref _submittedTimestamp);
            if (timestamp == 0)
            {
                timestamp = Stopwatch.GetTimestamp();
            }

            _interpolator.Advance(
                _presentFrame,
                timestamp,
                Interlocked.Read(ref _submitIntervalTicks));
            _interpolationSequence = sequence;
        }

        VdlFrame? frame = _interpolator.FrameAt(
            _interpolator.PositionAt(Stopwatch.GetTimestamp()));
        if (_interpolator.LastFrameBlended
            && !_interpolationFrameLogged
            && _interpolator.BlendedFrames >= 30)
        {
            _interpolationFrameLogged = true;
            _logger.Information(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Vulkan frame interpolation started: presenting blended frames at an estimated {_interpolator.IntervalSeconds * 1000.0:F2} ms field interval."));
        }

        return frame ?? _presentFrame;
    }

    private void TryUpdateChildBounds()
    {
        try
        {
            UpdateChildBounds();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Resizing recreates Vulkan images. A lost or removed device fails there, and
            // the exception must not escape into Avalonia's layout pass. Stop the surface
            // and let the host fall back to another presenter.
            _logger.Debug("Vulkan surface resize failed.", exception);
            Stop();
            Failed?.Invoke(this, new VulkanFailedEventArgs(exception));
        }
    }

    private void UpdateChildBounds()
    {
        if (!HasNativeWindow)
        {
            return;
        }

        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        Point? point = this.TranslatePoint(new Point(0, 0), topLevel);
        if (point is null)
        {
            return;
        }

        var scaling = topLevel.RenderScaling;
        Point logical = point.Value;
        var x = (int)Math.Round(logical.X * scaling);
        var y = (int)Math.Round(logical.Y * scaling);
        var (width, height) = GetPixelSize(topLevel);
        (int outputWidth, int outputHeight) = ResolveOutputSize(width, height);
        var logicalWidth = Math.Max(1, Bounds.Width);
        var logicalHeight = Math.Max(1, Bounds.Height);
        if (x == _childX
            && y == _childY
            && width == _childWidth
            && height == _childHeight
            && outputWidth == _outputWidth
            && outputHeight == _outputHeight
            && SameDimension(logical.X, _childLogicalX)
            && SameDimension(logical.Y, _childLogicalY)
            && SameDimension(logicalWidth, _childLogicalWidth)
            && SameDimension(logicalHeight, _childLogicalHeight)
            && SameDimension(scaling, _childScale))
        {
            return;
        }

        _childX = x;
        _childY = y;
        _childWidth = width;
        _childHeight = height;
        _outputWidth = outputWidth;
        _outputHeight = outputHeight;
        _childLogicalX = logical.X;
        _childLogicalY = logical.Y;
        _childLogicalWidth = logicalWidth;
        _childLogicalHeight = logicalHeight;
        _childScale = scaling;
        if (_macSurface is not null)
        {
            _macSurface.SetBounds(logical.X, logical.Y, logicalWidth, logicalHeight, scaling);
        }
        else if (_x11Child is not null)
        {
            _x11Child.SetBounds(x, y, width, height);
        }
        else
        {
            SetWindowPos(
                _childHandle,
                0,
                x,
                y,
                width,
                height,
                SwpNoZOrder | SwpNoActivate | (_presentationVisible ? SwpShowWindow : 0));
        }

        _renderer?.Resize(outputWidth, outputHeight);
    }

    private (int Width, int Height) ResolveOutputSize(int width, int height)
    {
        return OutputResolutionSizes.TryGetSize(_settings.OutputResolution, out int outputWidth, out int outputHeight)
            ? (outputWidth, outputHeight)
            : (width, height);
    }

    private (int Width, int Height) GetPixelSize(TopLevel topLevel)
    {
        var scaling = topLevel.RenderScaling;
        var width = Math.Max(1, (int)Math.Round(Bounds.Width * scaling));
        var height = Math.Max(1, (int)Math.Round(Bounds.Height * scaling));
        return (width, height);
    }

    private static bool SameDimension(double left, double right)
    {
        // Avalonia reports layout sizes in doubles; a 0.01-point change is not a resize.
        return Math.Abs(left - right) < 0.01;
    }

    private static nint CreateChildWindow(nint parent, int width, int height)
    {
        nint instance = GetModuleHandle(null);
        EnsureClassRegistered(instance);
        nint handle = CreateWindowEx(
            WsExNoActivate,
            WindowClassName,
            "5DO Vulkan video",
            WsChild | WsVisible | WsClipSiblings | WsClipChildren,
            0,
            0,
            width,
            height,
            parent,
            0,
            instance,
            0);
        if (handle == 0)
        {
            throw new InvalidOperationException(
                $"CreateWindowEx failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        return handle;
    }

    private bool HasNativeWindow => _childHandle != 0 || _x11Child is not null || _macSurface is not null;

    private void SetChildVisible(bool visible)
    {
        if (_macSurface is not null)
        {
            _macSurface.SetVisible(visible);
        }
        else if (_x11Child is not null)
        {
            _x11Child.SetVisible(visible);
        }
        else if (_childHandle != 0)
        {
            ShowWindow(_childHandle, visible ? SwShow : SwHide);
        }
    }

    private void DestroyChildWindow()
    {
        if (_macSurface is not null)
        {
            _macSurface.Dispose();
            _macSurface = null;
        }

        if (_x11Child is not null)
        {
            _x11Child.Dispose();
            _x11Child = null;
        }

        if (_childHandle == 0)
        {
            return;
        }

        _ = DestroyWindow(_childHandle);
        _childHandle = 0;
    }

    private static void EnsureClassRegistered(nint instance)
    {
        if (_classRegistered)
        {
            return;
        }

        WndClassEx windowClass = new()
        {
            CbSize = (uint)Marshal.SizeOf<WndClassEx>(),
            LpfnWndProc = WindowProcedure,
            HInstance = instance,
            LpszClassName = WindowClassName,
        };
        if (RegisterClassEx(ref windowClass) == 0)
        {
            var error = Marshal.GetLastWin32Error();
            if (error != ErrorClassAlreadyExists)
            {
                throw new InvalidOperationException(
                    $"RegisterClassEx failed with Win32 error {error}.");
            }
        }

        _classRegistered = true;
    }

    private static nint ChildWindowProcedure(nint hwnd, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WmNcHitTest:
                return HtTransparent;
            case WmMouseActivate:
                return MaNoActivate;
            case WmEraseBkgnd:
                if (GetClientRect(hwnd, out Rect rect))
                {
                    _ = FillRect(wParam, ref rect, GetStockObject(BlackBrush));
                }

                return 1;
            default:
                return DefWindowProc(hwnd, message, wParam, lParam);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WndProc(nint hwnd, uint message, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint CbSize;
        public uint Style;
        public WndProc LpfnWndProc;
        public int CbClsExtra;
        public int CbWndExtra;
        public nint HInstance;
        public nint HIcon;
        public nint HCursor;
        public nint HbrBackground;
        public string? LpszMenuName;
        public string LpszClassName;
        public nint HIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WndClassEx windowClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(
        uint exStyle,
        string className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        nint hwnd,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern int FillRect(nint hdc, ref Rect rect, nint brush);

    [DllImport("gdi32.dll")]
    private static extern nint GetStockObject(int index);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);
}

