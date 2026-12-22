using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Video;
using FiveDo.Video.OpenGL;
using Silk.NET.OpenGL;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Avalonia OpenGL host for the required 3DO presenter.
/// </summary>
/// <remarks>
/// <para>
/// On Windows the control hosts a native Win32 child window with its own WGL context and
/// presentation path (DXGI flip model through <c>WGL_NV_DX_interop</c> when available,
/// otherwise WGL <c>SwapBuffers</c>), so the emulated picture has its own swapchain and
/// never shares Avalonia's library window image. Other platforms keep using Avalonia's
/// <see cref="OpenGlControlBase"/>.
/// </para>
/// <para>
/// The emulation thread calls <see cref="SubmitFrame"/>; this control reads the latest snapshot
/// on the UI thread. A GL 3.3 context uses <see cref="OpenGlRenderer"/>; when the context or an
/// integer-texture feature is unavailable the host should swap in <see cref="CpuVideoRenderer"/>
/// (the control exposes <see cref="IsOpenGlAvailable"/> for that decision).
/// </para>
/// </remarks>
public sealed class VideoSurface : OpenGlControlBase, IDisposable
{
    private readonly IAppLogger _logger;
    private readonly VdlFrameMailbox _mailbox = new();
    private readonly VdlFrame _presentFrame = new();
    private readonly FrameInterpolator _interpolator = new();
    private readonly Action _requestRender;
    private readonly Action _requestRenderFromCore;
    private readonly Action _nativePresentAction;
    private int _renderRequestPending;
    private GL? _gl;
    private string? _glVendor;
    private string? _glRenderer;
    private GlContextAdapter? _adapter;
    private OpenGlRenderer? _renderer;
    private OffscreenRenderTarget? _offscreen;
    private OffscreenRenderTarget? _outputTarget;
    private Action<VdlFrame>? _present;
    private RendererSettings _settings = new();
    private long _renderedSequence = -1;
    private long _interpolationSequence = -1;
    private long _submittedTimestamp;
    private long _lastSubmitTimestamp;
    private long _submitIntervalTicks;
    private bool _interpolationFrameLogged;
    private int _renderedWidth;
    private int _renderedHeight;
    private int _renderedWindowWidth;
    private int _renderedWindowHeight;
    private bool _captureRequested;
    private double _presentMilliseconds;
    private long _rendererAllocatedBytes;
    private long _rendererOnlyAllocatedBytes;
    private readonly List<Visual> _nativeVisibilityParents = [];
    private WindowsOpenGlPresenter? _nativePresenter;
    private int _nativePresentPending;
    private bool _disposed;

    internal static bool UsesNativeWindowsSurface =>
        OperatingSystem.IsWindows()
        && Program.RequestedGlBackend is GlBackend.Auto or GlBackend.Wgl
        && WindowsOpenGlPresenter.IsNativeSurfaceSupported;

    /// <summary>Initializes a new instance of the <see cref="VideoSurface"/> class.</summary>
    public VideoSurface()
        : this(null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VideoSurface"/> class.</summary>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public VideoSurface(IAppLogger? logger)
    {
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        // Cache the method-group delegates: SubmitFrame is called once per emulated
        // frame, and allocating a new delegate on every frame violates the presenter's
        // zero-allocation steady-state contract.
        _requestRender = RequestFrameRender;
        _requestRenderFromCore = RequestRenderFromCore;
        _nativePresentAction = PresentNativeLatest;
    }

    /// <summary>Gets the CPU time spent presenting the most recent GL frame, in milliseconds.</summary>
    public double PresentMilliseconds => _presentMilliseconds;

    /// <summary>
    /// Gets or sets a value indicating whether the control measures managed allocations
    /// made by the renderer/mailbox present call. Intended for the GPU probe.
    /// </summary>
    public bool MeasureAllocations { get; set; }

    /// <summary>Gets the managed bytes allocated by the renderer/mailbox present call.</summary>
    public long RendererAllocatedBytes => _rendererAllocatedBytes;

    /// <summary>Gets the managed bytes allocated by the renderer present call alone.</summary>
    public long RendererOnlyAllocatedBytes => _rendererOnlyAllocatedBytes;

    /// <summary>Gets a value indicating whether the renderer stage counters are active.</summary>
    public bool RendererMeasureAllocations => _renderer?.MeasureAllocations ?? false;

    /// <summary>Gets managed bytes allocated by the renderer's entire last present call.</summary>
    public long LastRendererPresentAllocatedBytes => _renderer?.LastPresentAllocatedBytes ?? 0;

    /// <summary>Resets the cumulative allocation counters used by the GPU probe.</summary>
    public void ResetAllocationCounters()
    {
        _rendererAllocatedBytes = 0;
        _rendererOnlyAllocatedBytes = 0;
    }

    /// <summary>Gets managed bytes allocated by the renderer's last upload stage.</summary>
    public long LastRendererUploadAllocatedBytes => _renderer?.LastUploadAllocatedBytes ?? 0;

    /// <summary>Gets managed bytes allocated by the renderer's last palette stage.</summary>
    public long LastRendererPaletteAllocatedBytes => _renderer?.LastPaletteAllocatedBytes ?? 0;

    /// <summary>Gets managed bytes allocated by the renderer's last scale/filter stage.</summary>
    public long LastRendererScaleAllocatedBytes => _renderer?.LastScaleAllocatedBytes ?? 0;

    /// <summary>Gets the most recent GPU frame time, or <see langword="null"/> when unavailable.</summary>
    public double? GpuMilliseconds => _renderer?.GpuMilliseconds;

    /// <summary>Gets a value indicating whether the platform accepted the requested vsync state.</summary>
    public bool VsyncActive => _renderer?.VsyncActive ?? false;

    /// <summary>Gets the selected platform swap-interval extension, if any.</summary>
    public string? VsyncBackend => _renderer?.VsyncBackend;

    /// <summary>Gets the GL vendor string captured when the context was created.</summary>
    public string? GlVendor => _glVendor;

    /// <summary>Gets the GL renderer string captured when the context was created.</summary>
    public string? GlRenderer => _glRenderer;

    /// <summary>Gets the physical width of the most recently rendered output.</summary>
    public int RenderedWidth => _renderedWidth;

    /// <summary>Gets the physical height of the most recently rendered output.</summary>
    public int RenderedHeight => _renderedHeight;

    /// <summary>
    /// Raised on the UI thread after a frame is presented. The first value is the CPU
    /// present time in milliseconds; the second is the latest GPU time when available.
    /// </summary>
    public event EventHandler<FramePresentedEventArgs>? FramePresented;

    /// <summary>
    /// Gets or sets a value indicating whether rendering goes to an offscreen target
    /// instead of the window framebuffer. Used by the GPU probe to measure a true 4K
    /// pass on a smaller desktop.
    /// </summary>
    public bool UseOffscreenProbe { get; set; }

    /// <summary>Gets or sets the offscreen probe width in pixels.</summary>
    public int OffscreenProbeWidth { get; set; } = 3840;

    /// <summary>Gets or sets the offscreen probe height in pixels.</summary>
    public int OffscreenProbeHeight { get; set; } = 2160;

    /// <summary>Gets or sets the renderer settings.</summary>
    public RendererSettings Settings
    {
        get => _settings;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _settings = value;
            _renderedSequence = -1;
            RequestFrameRender();
        }
    }

    /// <summary>Raised on the UI thread when the GL renderer is ready.</summary>
    public event EventHandler<OpenGlReadyEventArgs>? OpenGlReady;

    /// <summary>
    /// Raised on the UI thread when the compositor reports that the GL context was
    /// lost. Avalonia recreates the context for the next render pass, so the host
    /// should wait for <see cref="OpenGlReady"/> instead of switching presenters.
    /// </summary>
    public event EventHandler? OpenGlLost;

    /// <summary>Raised on the UI thread when GL initialization or shader setup fails.</summary>
    public event EventHandler<OpenGlFailedEventArgs>? OpenGlFailed;

    /// <summary>Raised on the UI thread after a requested GL frame capture completes.</summary>
    public event EventHandler<CaptureCompletedEventArgs>? CaptureCompleted;

    /// <summary>Gets a value indicating whether an OpenGL renderer is active.</summary>
    public bool IsOpenGlAvailable => _renderer is not null;

    /// <summary>Gets the capabilities reported by the active GL renderer, if any.</summary>
    public RendererCapabilities? Capabilities => _renderer?.Capabilities;

    /// <summary>Gets the mailbox sequence number of the last submitted frame.</summary>
    public long FrameSequence => _mailbox.Sequence;

    /// <summary>Forces the next render pass to present the latest frame.</summary>
    public void RequestRedraw()
    {
        _renderedSequence = -1;
        RequestFrameRender();
    }

    /// <summary>Requests a GL readback of the next rendered output frame.</summary>
    public void RequestCapture()
    {
        if (_renderer is null)
        {
            return;
        }

        _captureRequested = true;
        RequestFrameRender();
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
        if (_renderer is null)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            _requestRender();
            return;
        }

        // Coalesce core-thread render requests. If the UI thread is already behind,
        // additional posts would only grow the dispatcher queue; the mailbox already
        // holds the latest frame, so one pending request is sufficient.
        if (Interlocked.Exchange(ref _renderRequestPending, 1) == 0)
        {
            Dispatcher.UIThread.Post(_requestRenderFromCore);
        }
    }

    private void RequestFrameRender()
    {
        if (UsesNativeWindowsSurface)
        {
            RequestNativePresent();
            return;
        }

        RequestNextFrameRendering();
    }

    private void RequestRenderFromCore()
    {
        Interlocked.Exchange(ref _renderRequestPending, 0);
        if (_renderer is not null)
        {
            RequestFrameRender();
        }
    }

    /// <summary>Renders the latest snapshot (used by the CPU fallback and tests).</summary>
    /// <param name="renderer">Target renderer.</param>
    /// <param name="width">Output width.</param>
    /// <param name="height">Output height.</param>
    public void RenderSnapshot(IVideoRenderer renderer, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        renderer.Resize(width, height);
        long sequence = _mailbox.ReadWithSequence(_presentFrame);
        renderer.Present(SelectPresentationFrame(sequence));
    }

    private VdlFrame SelectPresentationFrame(long sequence, bool forceCurrent = false)
    {
        if (!_settings.FrameInterpolation)
        {
            // Keep the interpolator cold so enabling the option starts from the next pair.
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

        if (forceCurrent)
        {
            return _presentFrame;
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
                    $"Frame interpolation started: presenting blended frames at an estimated {_interpolator.IntervalSeconds * 1000.0:F2} ms field interval."));
        }

        return frame ?? _presentFrame;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!UsesNativeWindowsSurface)
        {
            return;
        }

        LayoutUpdated += OnNativeLayoutUpdated;
        SubscribeNativeVisibility();
        TryStartNativeSurface();
        UpdateNativeBounds();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (UsesNativeWindowsSurface)
        {
            LayoutUpdated -= OnNativeLayoutUpdated;
            UnsubscribeNativeVisibility();
            StopNativeSurface();
        }

        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (UsesNativeWindowsSurface
            && change.Property == IsVisibleProperty
            && _nativePresenter is not null)
        {
            OnNativeVisibilityChanged();
        }
    }

    /// <inheritdoc />
    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Any GL context or driver failure must fall back to the CPU presenter instead of crashing the app.")]
    protected override void OnOpenGlInit(GlInterface gl)
    {
        if (UsesNativeWindowsSurface)
        {
            // The Windows path owns a native WGL child surface in OnAttachedToVisualTree;
            // Avalonia's compositor context is only used for the library UI.
            return;
        }

        try
        {
            _gl = GL.GetApi(gl.GetProcAddress);
            _glVendor = gl.Vendor;
            _glRenderer = gl.Renderer;
            _renderedSequence = -1;
            _interpolator.Reset();
            _interpolationSequence = -1;
            _interpolationFrameLogged = false;
            _lastSubmitTimestamp = 0;
            _submitIntervalTicks = 0;
            _adapter = new GlContextAdapter(_gl);
            ISwapIntervalBackend? swapInterval = SwapInterval.TryCreate(gl.GetProcAddress);
            _renderer = new OpenGlRenderer(_adapter, swapInterval);
            _present = _renderer.Present;
            _renderer.Settings = _settings;
            var (width, height) = ResolveOutputSize(GetPixelSize());
            _renderer.Initialize(width, height);
            RendererCapabilities capabilities = _renderer.Capabilities;
            if (!capabilities.SupportsIntegerTextures
                || (!capabilities.SupportsOpenGl33 && !capabilities.IsOpenGlEs))
            {
                throw new NotSupportedException(
                    $"The context reports {capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion}; "
                    + "desktop OpenGL 3.3 or OpenGL ES 3.0 with integer textures is required.");
            }

            OpenGlReady?.Invoke(this, new OpenGlReadyEventArgs(capabilities));
        }
        catch (Exception exception)
        {
            _logger.Debug("OpenGL initialization failed inside the video surface.", exception);
            _renderer?.Dispose();
            _renderer = null;
            _present = null;
            _gl = null;
            OpenGlFailed?.Invoke(this, new OpenGlFailedEventArgs(exception));
        }
    }

    /// <inheritdoc />
    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (UsesNativeWindowsSurface)
        {
            return;
        }

        _ = RenderCurrentFrame(fb, fireEvent: true, out _);
    }

    private bool RenderCurrentFrame(int framebuffer, bool fireEvent, out double renderMilliseconds)
    {
        renderMilliseconds = 0;
        if (_renderer is null)
        {
            return false;
        }

        (int Width, int Height) windowSize = GetPixelSize();
        var (width, height) = UseOffscreenProbe
            ? (OffscreenProbeWidth, OffscreenProbeHeight)
            : ResolveOutputSize(windowSize);
        var sequence = _mailbox.Sequence;
        if (!_captureRequested
            && sequence == _renderedSequence
            && width == _renderedWidth
            && height == _renderedHeight
            && windowSize.Width == _renderedWindowWidth
            && windowSize.Height == _renderedWindowHeight)
        {
            return false;
        }

        if (_adapter is null)
        {
            return false;
        }

        var useOutputTarget = !UseOffscreenProbe
            && (width != windowSize.Width || height != windowSize.Height);
        try
        {
            if (UseOffscreenProbe)
            {
                _outputTarget?.Dispose();
                _outputTarget = null;
                if (_offscreen is null
                    || _offscreen.Width != width
                    || _offscreen.Height != height)
                {
                    _offscreen?.Dispose();
                    _offscreen = OffscreenRenderTarget.Create(_adapter.Gl, width, height);
                }

                _adapter.Framebuffer = (int)_offscreen.Framebuffer;
            }
            else if (useOutputTarget)
            {
                if (_outputTarget is null
                    || _outputTarget.Width != width
                    || _outputTarget.Height != height)
                {
                    _outputTarget?.Dispose();
                    _outputTarget = OffscreenRenderTarget.Create(_adapter.Gl, width, height);
                }

                _adapter.Framebuffer = (int)_outputTarget.Framebuffer;
            }
            else
            {
                _outputTarget?.Dispose();
                _outputTarget = null;
                _adapter.Framebuffer = framebuffer;
            }
        }
        catch (Exception exception)
        {
            _logger.Debug("OpenGL present failed inside the video surface.", exception);
            _renderer.Dispose();
            _renderer = null;
            _present = null;
            OpenGlFailed?.Invoke(this, new OpenGlFailedEventArgs(exception));
            return false;
        }

        if (_renderer is null)
        {
            return false;
        }

        _renderedWidth = width;
        _renderedHeight = height;
        _renderedWindowWidth = windowSize.Width;
        _renderedWindowHeight = windowSize.Height;
        _renderer.MeasureAllocations = MeasureAllocations;
        _renderer.Settings = _settings;
        _renderer.PatternScale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0);
        _renderer.Resize(width, height);
        var presentStart = Stopwatch.GetTimestamp();
        var allocationStart = MeasureAllocations ? GC.GetAllocatedBytesForCurrentThread() : 0;
        sequence = _mailbox.ReadWithSequence(_presentFrame);
        _renderedSequence = sequence;
        var rendererAllocationStart = MeasureAllocations ? GC.GetAllocatedBytesForCurrentThread() : 0;
        _present?.Invoke(SelectPresentationFrame(sequence, _captureRequested));
        if (MeasureAllocations)
        {
            var after = GC.GetAllocatedBytesForCurrentThread();
            var rendererDelta = after - rendererAllocationStart;
            _rendererOnlyAllocatedBytes += rendererDelta;
            _rendererAllocatedBytes += after - allocationStart;
        }

        if (_captureRequested)
        {
            _captureRequested = false;
            var buffer = new byte[checked(width * height * 4)];
            _renderer!.ReadPixels(buffer, out var captureWidth, out var captureHeight);
            CaptureCompleted?.Invoke(this, new CaptureCompletedEventArgs(buffer, captureWidth, captureHeight));

            // A capture consumer (the GPU probe) may finish the session and dispose
            // the surface synchronously. Do not touch the adapter/renderer after
            // that callback.
            if (_adapter is null || _renderer is null)
            {
                return false;
            }
        }

        if (UseOffscreenProbe)
        {
            // Leave the default framebuffer bound for Avalonia's compositor.
            _adapter.Framebuffer = framebuffer;
        }
        else if (useOutputTarget)
        {
            BlitOutputToWindow(framebuffer, width, height, windowSize.Width, windowSize.Height);
            _adapter.Framebuffer = framebuffer;
        }

        _presentMilliseconds =
            (Stopwatch.GetTimestamp() - presentStart) * 1000.0 / Stopwatch.Frequency;
        renderMilliseconds = _presentMilliseconds;
        if (fireEvent)
        {
            FramePresented?.Invoke(this, new FramePresentedEventArgs(_presentMilliseconds, GpuMilliseconds));
        }

        return true;
    }

    private void TryStartNativeSurface()
    {
        if (!UsesNativeWindowsSurface || _disposed || _nativePresenter is not null || !IsEffectivelyVisible)
        {
            return;
        }

        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        nint parentHandle = topLevel?.TryGetPlatformHandle()?.Handle ?? 0;
        if (topLevel is null || parentHandle == 0)
        {
            return;
        }

        var bounds = TryGetNativeBounds(topLevel, out int x, out int y, out int width, out int height)
            ? (x, y, width, height)
            : (0, 0, 1, 1);
        WindowsOpenGlPresenter.GetCurrentContext(out nint previousDc, out nint previousContext);
        WindowsOpenGlPresenter? presenter = null;
        try
        {
            presenter = WindowsOpenGlPresenter.Start(
                _logger,
                parentHandle,
                bounds.Item3,
                bounds.Item4,
                _settings.Vsync);
            presenter.SetBounds(bounds.Item1, bounds.Item2, bounds.Item3, bounds.Item4, IsEffectivelyVisible);
            AttachNativePresenter(presenter);
            presenter = null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            StopNativeSurface();
            presenter?.Dispose();
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The native Windows OpenGL surface could not start; falling back to the CPU presenter.");
            OpenGlFailed?.Invoke(this, new OpenGlFailedEventArgs(exception));
        }
        finally
        {
            WindowsOpenGlPresenter.RestoreCurrentContext(previousDc, previousContext);
        }
    }

    private void AttachNativePresenter(WindowsOpenGlPresenter presenter)
    {
        GL gl = presenter.Gl;
        var adapter = new GlContextAdapter(gl);
        var renderer = new OpenGlRenderer(adapter, presenter.SwapIntervalBackend)
        {
            Settings = _settings,
        };
        try
        {
            // Validate the version before OpenGlRenderer.Initialize calls GL 3.x/GLES 3
            // entry points that do not exist on a legacy WGL 1.1 context.
            string version = gl.GetStringS(StringName.Version) ?? string.Empty;
            RendererCapabilities probeCapabilities = OpenGlCapabilities.Detect(
                version,
                0,
                supportsVsync: presenter.SwapIntervalBackend is not null);
            if (!probeCapabilities.SupportsIntegerTextures
                || (!probeCapabilities.SupportsOpenGl33 && !probeCapabilities.IsOpenGlEs))
            {
                throw new NotSupportedException(
                    $"The context reports {probeCapabilities.Name} {probeCapabilities.MajorVersion}.{probeCapabilities.MinorVersion}; "
                    + "desktop OpenGL 3.3 or OpenGL ES 3.0 with integer textures is required.");
            }

            var (windowWidth, windowHeight) = GetPixelSize();
            var (width, height) = ResolveOutputSize((windowWidth, windowHeight));
            renderer.Initialize(width, height);
            RendererCapabilities capabilities = renderer.Capabilities;
            if (!capabilities.SupportsIntegerTextures
                || (!capabilities.SupportsOpenGl33 && !capabilities.IsOpenGlEs))
            {
                throw new NotSupportedException(
                    $"The context reports {capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion}; "
                    + "desktop OpenGL 3.3 or OpenGL ES 3.0 with integer textures is required.");
            }

            _nativePresenter = presenter;
            _adapter = adapter;
            _renderer = renderer;
            _present = renderer.Present;
            _gl = gl;
            _glVendor = presenter.Vendor;
            _glRenderer = presenter.Renderer;
            _renderedSequence = -1;
            _interpolator.Reset();
            _interpolationSequence = -1;
            _interpolationFrameLogged = false;
            _lastSubmitTimestamp = 0;
            _submitIntervalTicks = 0;
            _renderedWidth = 0;
            _renderedHeight = 0;
            _renderedWindowWidth = 0;
            _renderedWindowHeight = 0;
        }
        catch
        {
            renderer.Dispose();
            throw;
        }

        OpenGlReady?.Invoke(this, new OpenGlReadyEventArgs(renderer.Capabilities));
        RequestNativePresent();
    }

    private void StopNativeSurface()
    {
        Interlocked.Exchange(ref _nativePresentPending, 0);
        WindowsOpenGlPresenter? presenter = _nativePresenter;
        _nativePresenter = null;
        if (presenter is not null)
        {
            WindowsOpenGlPresenter.GetCurrentContext(out nint previousDc, out nint previousContext);
            var current = false;
            try
            {
                presenter.MakeCurrent();
                current = true;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("Native OpenGL context was unavailable during surface teardown.", exception);
            }

            try
            {
                if (current)
                {
                    try
                    {
                        _offscreen?.Dispose();
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        _logger.Debug("Offscreen probe target teardown failed.", exception);
                    }

                    try
                    {
                        _outputTarget?.Dispose();
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        _logger.Debug("Output target teardown failed.", exception);
                    }

                    try
                    {
                        _renderer?.Dispose();
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        _logger.Debug("OpenGL renderer teardown failed.", exception);
                    }
                }
            }
            finally
            {
                presenter.Dispose();
                WindowsOpenGlPresenter.RestoreCurrentContext(previousDc, previousContext);
            }
        }

        _offscreen = null;
        _outputTarget = null;
        _renderer = null;
        _adapter = null;
        _present = null;
        _gl = null;
        _glVendor = null;
        _glRenderer = null;
        _renderedSequence = -1;
        _interpolator.Reset();
        _interpolationSequence = -1;
        _interpolationFrameLogged = false;
        _lastSubmitTimestamp = 0;
        _submitIntervalTicks = 0;
        _renderedWidth = 0;
        _renderedHeight = 0;
        _renderedWindowWidth = 0;
        _renderedWindowHeight = 0;
    }

    private void SubscribeNativeVisibility()
    {
        UnsubscribeNativeVisibility();
        for (Visual? parent = this.GetVisualParent(); parent is not null; parent = parent.GetVisualParent())
        {
            parent.PropertyChanged += OnNativeParentPropertyChanged;
            _nativeVisibilityParents.Add(parent);
        }
    }

    private void UnsubscribeNativeVisibility()
    {
        foreach (Visual parent in _nativeVisibilityParents)
        {
            parent.PropertyChanged -= OnNativeParentPropertyChanged;
        }

        _nativeVisibilityParents.Clear();
    }

    private void OnNativeParentPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            OnNativeVisibilityChanged();
        }
    }

    private void OnNativeLayoutUpdated(object? sender, EventArgs e)
    {
        if (!UsesNativeWindowsSurface)
        {
            return;
        }

        TryStartNativeSurface();
        UpdateNativeBounds();
    }

    private void OnNativeVisibilityChanged()
    {
        if (!UsesNativeWindowsSurface)
        {
            return;
        }

        if (IsEffectivelyVisible)
        {
            TryStartNativeSurface();
            if (_nativePresenter is not null)
            {
                _renderedSequence = -1;
                RequestNativePresent();
            }
        }

        UpdateNativeBounds();
    }

    private void UpdateNativeBounds(bool requestPresent = true)
    {
        if (_nativePresenter is null)
        {
            return;
        }

        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null
            || !TryGetNativeBounds(topLevel, out int x, out int y, out int width, out int height))
        {
            return;
        }

        var resized = false;
        WindowsOpenGlPresenter.GetCurrentContext(out nint previousDc, out nint previousContext);
        try
        {
            resized = _nativePresenter?.SetBounds(x, y, width, height, IsEffectivelyVisible) ?? false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            HandleNativeFailure(exception);
        }
        finally
        {
            WindowsOpenGlPresenter.RestoreCurrentContext(previousDc, previousContext);
        }

        if (resized)
        {
            _renderedSequence = -1;
            if (requestPresent)
            {
                RequestNativePresent();
            }
        }
    }

    private bool TryGetNativeBounds(
        TopLevel topLevel,
        out int x,
        out int y,
        out int width,
        out int height)
    {
        x = 0;
        y = 0;
        width = 1;
        height = 1;
        Point? point = this.TranslatePoint(new Point(0, 0), topLevel);
        if (point is null)
        {
            return false;
        }

        var scaling = topLevel.RenderScaling;
        x = (int)Math.Round(point.Value.X * scaling, MidpointRounding.AwayFromZero);
        y = (int)Math.Round(point.Value.Y * scaling, MidpointRounding.AwayFromZero);
        (width, height) = PixelSize.Compute(Bounds.Width, Bounds.Height, scaling);
        return true;
    }

    private void RequestNativePresent()
    {
        if (!UsesNativeWindowsSurface || _nativePresenter is null || _disposed)
        {
            return;
        }

        if (!IsEffectivelyVisible && !_captureRequested)
        {
            return;
        }

        if (Interlocked.Exchange(ref _nativePresentPending, 1) != 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(_nativePresentAction, DispatcherPriority.Render);
    }

    private void PresentNativeLatest()
    {
        Interlocked.Exchange(ref _nativePresentPending, 0);
        WindowsOpenGlPresenter? presenter = _nativePresenter;
        if (!UsesNativeWindowsSurface || presenter is null || _renderer is null || _disposed)
        {
            return;
        }

        var visible = IsEffectivelyVisible;
        if (!visible && !_captureRequested)
        {
            return;
        }

        WindowsOpenGlPresenter.GetCurrentContext(out nint previousDc, out nint previousContext);
        try
        {
            presenter.MakeCurrent();
            UpdateNativeBounds(requestPresent: false);
            presenter = _nativePresenter;
            if (presenter is null || _renderer is null)
            {
                return;
            }

            presenter.MakeCurrent();
            var start = Stopwatch.GetTimestamp();
            if (!RenderCurrentFrame(0, fireEvent: false, out double drawMilliseconds))
            {
                return;
            }

            if (UseOffscreenProbe)
            {
                // The offscreen probe never presents to the window; keep the timing
                // limited to the renderer pass instead of copying an unused back buffer.
                _presentMilliseconds = drawMilliseconds;
                FramePresented?.Invoke(this, new FramePresentedEventArgs(_presentMilliseconds, GpuMilliseconds));
                return;
            }

            if (!visible)
            {
                // A hidden capture still renders/reads the frame, but does not present
                // into a hidden swapchain or feed the cadence statistics.
                _presentMilliseconds = drawMilliseconds;
                return;
            }

            presenter = _nativePresenter;
            if (presenter is null)
            {
                return;
            }

            presenter.MakeCurrent();
            presenter.PresentFrame();
            _presentMilliseconds = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            FramePresented?.Invoke(this, new FramePresentedEventArgs(_presentMilliseconds, GpuMilliseconds));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            HandleNativeFailure(exception);
        }
        finally
        {
            WindowsOpenGlPresenter.RestoreCurrentContext(previousDc, previousContext);
        }
    }

    private void HandleNativeFailure(Exception exception)
    {
        var visible = IsEffectivelyVisible;
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
            exception,
            "The native Windows OpenGL surface failed; recreating it.");
        StopNativeSurface();
        if (visible)
        {
            OpenGlLost?.Invoke(this, EventArgs.Empty);
        }

        Dispatcher.UIThread.Post(
            () =>
            {
                if (_disposed || !UsesNativeWindowsSurface || _nativePresenter is not null || !IsEffectivelyVisible)
                {
                    return;
                }

                TryStartNativeSurface();
            },
            DispatcherPriority.Background);
    }

    private (int Width, int Height) GetPixelSize()
    {
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        return PixelSize.Compute(Bounds.Width, Bounds.Height, scaling);
    }

    private (int Width, int Height) ResolveOutputSize((int Width, int Height) windowSize)
    {
        return OutputResolutionSizes.TryGetSize(_settings.OutputResolution, out var width, out var height)
            ? (width, height)
            : windowSize;
    }

    private void BlitOutputToWindow(int framebuffer, int width, int height, int windowWidth, int windowHeight)
    {
        if (_adapter is null || _outputTarget is null || _renderer is null)
        {
            return;
        }

        var sourceWidth = _presentFrame.SourceWidth > 0 ? _presentFrame.SourceWidth : width;
        var sourceHeight = _presentFrame.SourceHeight > 0 ? _presentFrame.SourceHeight : height;
        var pixelAspect = double.IsFinite(_presentFrame.PixelAspect) && _presentFrame.PixelAspect > 0
            ? _presentFrame.PixelAspect
            : 1.0;
        ViewportRect sourceRect = ViewportCalculator.Compute(
            sourceWidth,
            sourceHeight,
            width,
            height,
            _settings,
            pixelAspect);
        ViewportRect destinationRect = ViewportCalculator.Compute(
            sourceWidth,
            sourceHeight,
            windowWidth,
            windowHeight,
            _settings,
            pixelAspect);

        GL gl = _adapter.Gl;
        gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _outputTarget.Framebuffer);
        gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, (uint)framebuffer);
        gl.Viewport(0, 0, (uint)windowWidth, (uint)windowHeight);
        _renderer.DrawVoidPattern(windowWidth, windowHeight);
        gl.BlitFramebuffer(
            sourceRect.X,
            sourceRect.Y,
            sourceRect.X + sourceRect.Width,
            sourceRect.Y + sourceRect.Height,
            destinationRect.X,
            destinationRect.Y,
            destinationRect.X + destinationRect.Width,
            destinationRect.Y + destinationRect.Height,
            ClearBufferMask.ColorBufferBit,
            BlitFramebufferFilter.Linear);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)framebuffer);
    }

    /// <inheritdoc />
    protected override void OnOpenGlLost()
    {
        if (UsesNativeWindowsSurface)
        {
            // The native WGL context is independent of Avalonia's compositor context.
            return;
        }

        // The context is already gone here, so calling GL deletion functions would
        // try to resolve entry points from a dead context and can crash the process.
        // Avalonia calls OnOpenGlDeinit with a current context for normal teardown;
        // after a context loss the driver owns the abandoned objects.
        _offscreen = null;
        _outputTarget = null;
        _renderer = null;
        _adapter = null;
        _present = null;
        _gl = null;
        OpenGlLost?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (UsesNativeWindowsSurface)
        {
            return;
        }

        _offscreen?.Dispose();
        _offscreen = null;
        _outputTarget?.Dispose();
        _outputTarget = null;
        _renderer?.Dispose();
        _renderer = null;
        _adapter = null;
        _present = null;
        _gl = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
        if (UsesNativeWindowsSurface)
        {
            StopNativeSurface();
        }

        // Avalonia invokes OnOpenGlDeinit with the context current during visual-tree
        // teardown; that is where the GL programs and textures are released. This method
        // must stay GL-free on non-Windows because callers (window close/probe shutdown)
        // can run after the context has already gone away.
        _offscreen = null;
        _outputTarget = null;
        _renderer = null;
        _adapter = null;
        _present = null;
        _gl = null;
    }
}
