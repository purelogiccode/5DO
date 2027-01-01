using System;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.Video.OpenGL;
using SharpGen.Runtime;
using Silk.NET.OpenGL;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Owns the native Win32 child window, WGL context, and optional DXGI flip-model
/// presentation bridge for the Windows OpenGL presenter.
/// </summary>
/// <remarks>
/// <para>
/// The child window is click-through (<c>HTTRANSPARENT</c>) and non-activating, matching
/// the native Vulkan and Direct3D surfaces, so Avalonia keeps keyboard and pointer
/// routing. The WGL context is separate from Avalonia's own WGL/ANGLE context, giving the
/// emulated picture its own swapchain instead of sharing the library window's image.
/// </para>
/// <para>
/// When <c>WGL_NV_DX_interop</c> is available, frames are copied from the WGL drawable
/// into a shared Direct3D 11 texture and presented through a
/// <c>DXGI_SWAP_EFFECT_FLIP_DISCARD</c> swapchain on the child window. This gives the
/// OpenGL path the same flip-model presentation mode as the Direct3D 11 and Vulkan
/// presenters. If interop is unavailable or fails, the surface falls back to WGL
/// <c>SwapBuffers</c> on the child window. A locally loaded <c>opengl32.dll</c> proxy
/// (for example ReShade) is kept in the loop by rendering through WGL
/// <c>SwapBuffers</c> on a child drawable behind the present window before copying the
/// front buffer into the flip-model swapchain.
/// </para>
/// </remarks>
internal sealed class WindowsOpenGlPresenter : IDisposable
{
    private const uint WsChild = 0x40000000;
    private const uint WsPopup = 0x80000000;
    private const uint WsClipSiblings = 0x04000000;
    private const uint WsClipChildren = 0x02000000;
    private const uint WsExNoActivate = 0x08000000;
    private const uint WsExToolWindow = 0x00000080;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const int CsOwnDc = 0x0020;
    private const int WmEraseBkgnd = 0x0014;
    private const int WmNcHitTest = 0x0084;
    private const int WmMouseActivate = 0x0021;
    private const int HtTransparent = -1;
    private const int MaNoActivate = 3;
    private const int BlackBrush = 4;
    private const int ErrorClassAlreadyExists = 1410;
    private const uint GlVersion = 0x1F02;
    private const string WindowClassName = "FiveDoOpenGlVideoSurface";
    private const uint GlTexture2D = 0x0DE1;
    private const uint WglAccessReadWriteNv = 0x0001;
    private const int ContextMajorVersionArb = 0x2091;
    private const int ContextMinorVersionArb = 0x2092;
    private const int ContextProfileMaskArb = 0x9126;
    private const int ContextCoreProfileBitArb = 0x00000001;
    private const string FlipBlitShaderSource = """
        Texture2D<float4> Source : register(t0);
        SamplerState SourceSampler : register(s0);

        struct BlitInput
        {
            float4 Position : SV_POSITION;
            float2 Uv : TEXCOORD0;
        };

        BlitInput VSMain(uint id : SV_VertexID)
        {
            float2 corner = float2((id << 1) & 2, id & 2);
            BlitInput output;
            output.Position = float4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0, 1.0);
            output.Uv = corner;
            return output;
        }

        float4 PSMain(BlitInput input) : SV_TARGET
        {
            return Source.SampleLevel(SourceSampler, float2(input.Uv.x, 1.0 - input.Uv.y), 0.0);
        }
        """;

    private static readonly WndProc WindowProcedure = ChildWindowProcedure;
    private static readonly Lazy<bool> NativeSurfaceSupport = new(ProbeNativeSurfaceSupport);
    private static bool _classRegistered;

    /// <summary>
    /// Gets a value indicating whether this Windows host has a desktop OpenGL 3.3
    /// context suitable for the native WGL child surface.
    /// </summary>
    internal static bool IsNativeSurfaceSupported =>
        OperatingSystem.IsWindows() && NativeSurfaceSupport.Value;

    private readonly IAppLogger _logger;
    private nint _parentHandle;
    private nint _presentHandle;
    private nint _offscreenHandle;
    private nint _wglHandle;
    private nint _hdc;
    private nint _glContext;
    private GL? _gl;
    private string _vendor = string.Empty;
    private string _renderer = string.Empty;
    private ISwapIntervalBackend? _swapInterval;

    private WglDxOpenDevice? _dxOpenDevice;
    private WglDxCloseDevice? _dxCloseDevice;
    private WglDxRegisterObject? _dxRegisterObject;
    private WglDxUnregisterObject? _dxUnregisterObject;
    private WglDxLockObjects? _dxLockObjects;
    private WglDxUnlockObjects? _dxUnlockObjects;

    private ID3D11Device? _device;
    private ID3D11DeviceContext? _deviceContext;
    private IDXGIFactory2? _factory;
    private IDXGISwapChain1? _swapChain;
    private ID3D11Texture2D? _sharedTexture;
    private ID3D11ShaderResourceView? _sharedTextureView;
    private ID3D11RenderTargetView? _backBufferView;
    private ID3D11VertexShader? _blitVertexShader;
    private ID3D11PixelShader? _blitPixelShader;
    private ID3D11SamplerState? _blitSampler;
    private ID3D11RasterizerState? _blitRasterizer;
    private nint _dxInteropDevice;
    private nint _interopObject;
    private uint _interopTextureName;
    private SwapChainFlags _swapChainFlags;
    private bool _dxgiFlip;
    private bool _injectorSwap;
    private bool _tearingSupported;
    private bool _vsync = true;
    private bool _visible;
    private bool _disposed;

    private int _windowWidth;
    private int _windowHeight;
    private int _childX = int.MinValue;
    private int _childY;
    private int _childWidth;
    private int _childHeight;

    private WindowsOpenGlPresenter(IAppLogger logger)
    {
        _logger = logger;
    }

    /// <summary>Gets the current context's selected OpenGL API, or <see langword="null"/> before start.</summary>
    internal GL Gl => _gl ?? throw new InvalidOperationException("The Windows OpenGL surface is not started.");

    /// <summary>Gets the GL vendor string captured at context creation.</summary>
    internal string Vendor => _vendor;

    /// <summary>Gets the GL renderer string captured at context creation.</summary>
    internal string Renderer => _renderer;

    /// <summary>Gets the swap-interval backend used by the renderer.</summary>
    internal ISwapIntervalBackend? SwapIntervalBackend => _swapInterval;

    /// <summary>Gets a value indicating whether the DXGI flip-model bridge is active.</summary>
    internal bool UsesDxgiFlip => _dxgiFlip;

    /// <summary>Gets a value indicating whether a local OpenGL proxy is kept on the WGL swap path.</summary>
    internal bool UsesInjectorSwap => _injectorSwap;

    /// <summary>Gets a short description of the active presentation path.</summary>
    internal string PresentPath => _dxgiFlip
        ? _injectorSwap ? "DXGI flip-model + WGL swap hook" : "DXGI flip-model"
        : "WGL SwapBuffers";

    /// <summary>
    /// Creates the native child window and initializes its WGL context and presentation.
    /// </summary>
    /// <param name="logger">Logger for video diagnostics.</param>
    /// <param name="parentHandle">Avalonia top-level Win32 HWND.</param>
    /// <param name="windowWidth">Initial client width in physical pixels.</param>
    /// <param name="windowHeight">Initial client height in physical pixels.</param>
    /// <param name="vsync">Whether vertical sync is requested initially.</param>
    /// <returns>The started presenter.</returns>
    /// <exception cref="PlatformNotSupportedException">The host is not Windows.</exception>
    /// <exception cref="InvalidOperationException">Window, context, or swapchain creation failed.</exception>
    internal static WindowsOpenGlPresenter Start(
        IAppLogger logger,
        nint parentHandle,
        int windowWidth,
        int windowHeight,
        bool vsync)
    {
        ArgumentNullException.ThrowIfNull(logger);
        var presenter = new WindowsOpenGlPresenter(logger);
        try
        {
            presenter.Initialize(parentHandle, windowWidth, windowHeight, vsync);
            return presenter;
        }
        catch
        {
            presenter.Dispose();
            throw;
        }
    }

    /// <summary>Gets the current WGL context and device context.</summary>
    /// <param name="dc">Current device context.</param>
    /// <param name="context">Current OpenGL context.</param>
    internal static void GetCurrentContext(out nint dc, out nint context)
    {
        dc = wglGetCurrentDC();
        context = wglGetCurrentContext();
    }

    /// <summary>Restores a previously current WGL context.</summary>
    /// <param name="dc">Device context to restore.</param>
    /// <param name="context">OpenGL context to restore, or zero to release.</param>
    internal static void RestoreCurrentContext(nint dc, nint context)
    {
        if (context == 0)
        {
            _ = wglMakeCurrent(0, 0);
            return;
        }

        if (wglMakeCurrent(dc, context) == 0)
        {
            _ = wglMakeCurrent(0, 0);
            _ = wglMakeCurrent(dc, context);
        }
    }

    /// <summary>Makes this presenter's WGL context current on the calling thread.</summary>
    internal void MakeCurrent()
    {
        if (_hdc == 0 || _glContext == 0)
        {
            throw new InvalidOperationException("The native OpenGL context is not initialized.");
        }

        if (wglMakeCurrent(_hdc, _glContext) != 0)
        {
            return;
        }

        int firstError = Marshal.GetLastWin32Error();
        // NVIDIA drivers can intermittently reject a context switch with a stale
        // Win32 error; releasing and retrying once recovers without rebuilding.
        _ = wglMakeCurrent(0, 0);
        if (wglMakeCurrent(_hdc, _glContext) != 0)
        {
            return;
        }

        int error = Marshal.GetLastWin32Error();
        nint currentContext = wglGetCurrentContext();
        nint currentDc = wglGetCurrentDC();
        throw new InvalidOperationException(
            $"wglMakeCurrent failed with Win32 error {error} (first {firstError}, "
            + $"window valid={IsWindow(_wglHandle)}, hdc=0x{_hdc:X}, context=0x{_glContext:X}, "
            + $"currentContext=0x{currentContext:X}, currentDc=0x{currentDc:X}).");
    }

    /// <summary>
    /// Positions the click-through child window, resizes the flip-model swapchain, and
    /// shows or hides the surface.
    /// </summary>
    /// <param name="x">Left edge in physical pixels relative to the top-level client.</param>
    /// <param name="y">Top edge in physical pixels relative to the top-level client.</param>
    /// <param name="width">Surface width in physical pixels.</param>
    /// <param name="height">Surface height in physical pixels.</param>
    /// <param name="visible">Whether the emulation picture should be visible.</param>
    /// <returns><see langword="true"/> when the surface dimensions changed and the swapchain was resized.</returns>
    internal bool SetBounds(int x, int y, int width, int height, bool visible)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var sizeChanged = width != _windowWidth || height != _windowHeight;
        _windowWidth = width;
        _windowHeight = height;
        if (_presentHandle != 0
            && (x != _childX
                || y != _childY
                || width != _childWidth
                || height != _childHeight
                || visible != _visible))
        {
            _childX = x;
            _childY = y;
            _childWidth = width;
            _childHeight = height;
            _visible = visible;
            if (visible)
            {
                _ = ShowWindow(_presentHandle, SwShow);
            }

            _ = SetWindowPos(
                _presentHandle,
                0,
                x,
                y,
                width,
                height,
                SwpNoZOrder | SwpNoActivate | (visible ? SwpShowWindow : 0));
            if (!visible)
            {
                _ = ShowWindow(_presentHandle, SwHide);
            }

            UpdateOffscreenBounds(x, y, width, height, visible);
        }
        else if (visible != _visible && _presentHandle != 0)
        {
            _visible = visible;
            _ = ShowWindow(_presentHandle, visible ? SwShow : SwHide);
        }

        if (!sizeChanged)
        {
            return false;
        }

        if (_swapChain is not null)
        {
            GetCurrentContext(out nint previousDc, out nint previousContext);
            try
            {
                MakeCurrent();
                ResizeFlipSwapchain(width, height);
            }
            finally
            {
                RestoreCurrentContext(previousDc, previousContext);
            }
        }

        return true;
    }

    private void UpdateOffscreenBounds(int x, int y, int width, int height, bool visible)
    {
        if (_offscreenHandle == 0)
        {
            return;
        }

        // Keep the WGL drawable as a direct child of the Avalonia top-level at the
        // game-surface bounds and immediately behind the flip-model present window.
        // ReShade routes mouse input by finding its render HWND among the top-level
        // window's children and converting the cursor with ScreenToClient(renderHwnd),
        // so the drawable must cover the real surface instead of hiding at -32000.
        _ = SetWindowPos(
            _offscreenHandle,
            _presentHandle,
            x,
            y,
            width,
            height,
            SwpNoActivate | (visible ? SwpShowWindow : 0));
        if (!visible)
        {
            _ = ShowWindow(_offscreenHandle, SwHide);
        }
    }

    /// <summary>
    /// Presents the frame already rendered into this presenter's default framebuffer.
    /// </summary>
    /// <exception cref="InvalidOperationException">Presentation failed.</exception>
    internal void PresentFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_gl is null || _hdc == 0)
        {
            throw new InvalidOperationException("The Windows OpenGL surface is not initialized.");
        }

        MakeCurrent();
        if (!_dxgiFlip)
        {
            if (wglSwapBuffers(_hdc) == 0)
            {
                throw new InvalidOperationException(
                    $"WGL SwapBuffers failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            return;
        }

        if (_injectorSwap)
        {
            // ReShade-style proxies hook the WGL swap call and draw their effect into
            // the default back buffer before swapping. An off-screen drawable keeps that
            // swap invisible; copy the processed front buffer into the flip swapchain.
            if (wglSwapBuffers(_hdc) == 0)
            {
                throw new InvalidOperationException(
                    $"WGL SwapBuffers (injector path) failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            CopyDefaultFramebuffer(ReadBufferMode.Front);
        }
        else
        {
            CopyDefaultFramebuffer(ReadBufferMode.Back);
        }

        PresentFlipSwapchain();
    }

    /// <summary>Releases the native window, GL context, and presentation resources.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (_gl is not null && _hdc != 0 && _glContext != 0)
            {
                try
                {
                    _ = wglMakeCurrent(_hdc, _glContext);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _logger.Debug("Could not make the native OpenGL context current during teardown.", exception);
                }
            }

            DestroyFlipBridge();
            if (_gl is not null)
            {
                try
                {
                    _gl.Dispose();
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _logger.Debug("Native OpenGL API teardown failed.", exception);
                }

                _gl = null;
            }

            if (_glContext != 0)
            {
                _ = wglMakeCurrent(0, 0);
                _ = wglDeleteContext(_glContext);
                _glContext = 0;
            }

            if (_hdc != 0 && _wglHandle != 0)
            {
                _ = ReleaseDC(_wglHandle, _hdc);
                _hdc = 0;
            }

            if (_offscreenHandle != 0)
            {
                _ = DestroyWindow(_offscreenHandle);
                _offscreenHandle = 0;
            }

            if (_presentHandle != 0)
            {
                _ = DestroyWindow(_presentHandle);
                _presentHandle = 0;
            }

            _wglHandle = 0;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.Debug("Native OpenGL surface teardown failed.", exception);
        }
    }

    private void Initialize(nint parentHandle, int windowWidth, int windowHeight, bool vsync)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "The native OpenGL child surface supports Win32 windows only.");
        }

        if (parentHandle == 0)
        {
            throw new InvalidOperationException("The Avalonia top-level window handle is unavailable.");
        }

        _windowWidth = Math.Max(1, windowWidth);
        _windowHeight = Math.Max(1, windowHeight);
        _vsync = vsync;
        _parentHandle = parentHandle;
        _presentHandle = CreateChildWindow(parentHandle, _windowWidth, _windowHeight);

        string extensions = QueryWglExtensions();
        var interopAvailable = HasDxInterop(extensions);
        GlPresentationMode requested = ReadRequestedMode();
        if (requested == GlPresentationMode.DxgiFlip && !interopAvailable)
        {
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                "FIVEDO_GL_PRESENT requested the DXGI flip-model OpenGL path, but WGL_NV_DX_interop is unavailable; using WGL SwapBuffers on the child window.");
        }

        var useFlip = GlPresentationOptions.ShouldUseDxgiFlip(requested, interopAvailable);
        var proxyPath = GetModulePath("opengl32.dll");
        var proxyLoaded = GlPresentationOptions.IsLocalOpenGlProxyPath(proxyPath, Environment.SystemDirectory);
        if (useFlip)
        {
            try
            {
                InitializeWgl(offscreenDrawable: true);
                InitializeFlipBridge();
                _dxgiFlip = true;
                _injectorSwap = proxyLoaded;
                if (_injectorSwap)
                {
                    ApplyWglSwapInterval(0);
                }

                _swapInterval = new DxgiSwapIntervalBackend(this);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    exception,
                    "DXGI flip-model OpenGL presentation is unavailable; falling back to WGL SwapBuffers on the child window.");
                ResetForWglFallback();
            }
        }

        if (_gl is null)
        {
            InitializeWgl(offscreenDrawable: false);
            _dxgiFlip = false;
            _injectorSwap = false;
            _swapInterval = SwapInterval.TryCreate(BaseProc);
        }

        var headless = _dxgiFlip ? string.Empty : " (child window)";
        _logger.ForCategory(LogCategory.Video).Information(
            "Windows OpenGL surface started: {Vendor} / {Renderer}; present path {Path}{Headless}; WGL_DX_interop {Interop}; local opengl32 proxy {Proxy}.",
            _vendor,
            _renderer,
            PresentPath,
            headless,
            interopAvailable,
            proxyLoaded);
    }

    private void ResetForWglFallback()
    {
        DestroyFlipBridge();
        if (_gl is not null)
        {
            try
            {
                _gl.Dispose();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("OpenGL API teardown failed during presentation fallback.", exception);
            }

            _gl = null;
        }

        if (_glContext != 0)
        {
            _ = wglMakeCurrent(0, 0);
            _ = wglDeleteContext(_glContext);
            _glContext = 0;
        }

        if (_hdc != 0 && _wglHandle != 0)
        {
            _ = ReleaseDC(_wglHandle, _hdc);
            _hdc = 0;
        }

        if (_offscreenHandle != 0)
        {
            _ = DestroyWindow(_offscreenHandle);
            _offscreenHandle = 0;
        }

        _wglHandle = 0;
        _swapInterval = null;
    }

    private GlPresentationMode ReadRequestedMode()
    {
        var text = Environment.GetEnvironmentVariable(GlPresentationOptions.EnvironmentVariable);
        if (GlPresentationOptions.TryParse(text, out GlPresentationMode mode))
        {
            return mode;
        }

        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
            "Unrecognized {Variable} value {Value}; using the automatic OpenGL presentation path.",
            GlPresentationOptions.EnvironmentVariable,
            text);
        return GlPresentationMode.Auto;
    }

    private void InitializeWgl(bool offscreenDrawable)
    {
        nint hwnd;
        if (offscreenDrawable)
        {
            _offscreenHandle = CreateOffscreenWindow(_parentHandle, _windowWidth, _windowHeight);
            hwnd = _offscreenHandle;
        }
        else
        {
            hwnd = _presentHandle;
        }

        _wglHandle = hwnd;
        nint hdc = GetDC(hwnd);
        if (hdc == 0)
        {
            throw new InvalidOperationException(
                $"GetDC failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        nint legacy = 0;
        nint context = 0;
        var completed = false;
        try
        {
            EnsurePixelFormat(hdc);
            legacy = wglCreateContext(hdc);
            if (legacy == 0)
            {
                throw new InvalidOperationException(
                    $"wglCreateContext failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            if (wglMakeCurrent(hdc, legacy) == 0)
            {
                throw new InvalidOperationException(
                    $"wglMakeCurrent failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            context = legacy;
            nint createAttribsAddress = BaseProc("wglCreateContextAttribsARB");
            if (createAttribsAddress != 0)
            {
                var create = Marshal.GetDelegateForFunctionPointer<WglCreateContextAttribs>(
                    createAttribsAddress);
                int[] attribs =
                [
                    ContextMajorVersionArb, 3,
                    ContextMinorVersionArb, 3,
                    ContextProfileMaskArb, ContextCoreProfileBitArb,
                    0,
                ];
                nint core = create(hdc, 0, attribs);
                if (core != 0)
                {
                    _ = wglMakeCurrent(0, 0);
                    context = 0;
                    _ = wglDeleteContext(legacy);
                    legacy = 0;
                    if (wglMakeCurrent(hdc, core) == 0)
                    {
                        _ = wglMakeCurrent(0, 0);
                        _ = wglDeleteContext(core);
                        throw new InvalidOperationException(
                            $"wglMakeCurrent for the 3.3 context failed with Win32 error {Marshal.GetLastWin32Error()}.");
                    }

                    context = core;
                }
            }

            _hdc = hdc;
            _glContext = context;
            _gl = GL.GetApi(BaseProc);
            _vendor = _gl.GetStringS(StringName.Vendor) ?? "Unknown";
            _renderer = _gl.GetStringS(StringName.Renderer) ?? "Unknown";
            completed = true;
        }
        finally
        {
            if (!completed)
            {
                _ = wglMakeCurrent(0, 0);
                if (context != 0)
                {
                    _ = wglDeleteContext(context);
                }
                else if (legacy != 0)
                {
                    _ = wglDeleteContext(legacy);
                }

                _hdc = 0;
                _glContext = 0;
                _ = ReleaseDC(hwnd, hdc);
            }
        }
    }

    private void InitializeFlipBridge()
    {
        Result result = D3D11.D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_0],
            out ID3D11Device? device,
            out _,
            out ID3D11DeviceContext? context);
        if (result.Failure)
        {
            _logger.ForCategory(LogCategory.Video).Debug(
                "Hardware Direct3D 11 device for OpenGL interop is unavailable; trying WARP.");
            result = D3D11.D3D11CreateDevice(
                null,
                DriverType.Warp,
                DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0],
                out device,
                out _,
                out context);
        }

        result.CheckError();
        _device = device ?? throw new InvalidOperationException("Direct3D 11 interop did not return a device.");
        _deviceContext = context ?? throw new InvalidOperationException("Direct3D 11 interop did not return a context.");

        using (IDXGIDevice dxgiDevice = _device.QueryInterface<IDXGIDevice>())
        using (IDXGIAdapter adapter = dxgiDevice.GetAdapter())
        {
            _factory = adapter.GetParent<IDXGIFactory2>();
        }

        _blitVertexShader = _device.CreateVertexShader(CompileFlipShader("VSMain", "vs_5_0").ToArray());
        _blitPixelShader = _device.CreatePixelShader(CompileFlipShader("PSMain", "ps_5_0").ToArray());
        _blitSampler = _device.CreateSamplerState(new SamplerDescription(
            Filter.MinMagMipPoint,
            TextureAddressMode.Clamp,
            TextureAddressMode.Clamp,
            TextureAddressMode.Clamp,
            0f,
            1,
            ComparisonFunction.Never,
            0f));
        _blitRasterizer = _device.CreateRasterizerState(
            new RasterizerDescription(CullMode.None, FillMode.Solid)
            {
                ScissorEnable = false,
                DepthClipEnable = false,
                MultisampleEnable = false,
            });

        _dxOpenDevice = ResolveProc<WglDxOpenDevice>("wglDXOpenDeviceNV");
        _dxCloseDevice = ResolveProc<WglDxCloseDevice>("wglDXCloseDeviceNV");
        _dxRegisterObject = ResolveProc<WglDxRegisterObject>("wglDXRegisterObjectNV");
        _dxUnregisterObject = ResolveProc<WglDxUnregisterObject>("wglDXUnregisterObjectNV");
        _dxLockObjects = ResolveProc<WglDxLockObjects>("wglDXLockObjectsNV");
        _dxUnlockObjects = ResolveProc<WglDxUnlockObjects>("wglDXUnlockObjectsNV");
        if (_dxOpenDevice is null
            || _dxCloseDevice is null
            || _dxRegisterObject is null
            || _dxUnregisterObject is null
            || _dxLockObjects is null
            || _dxUnlockObjects is null)
        {
            throw new NotSupportedException("The WGL_NV_DX_interop entry points are incomplete.");
        }

        _dxInteropDevice = _dxOpenDevice(_device.NativePointer);
        if (_dxInteropDevice == 0)
        {
            throw new InvalidOperationException(
                $"wglDXOpenDeviceNV failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        var description = new SwapChainDescription1(
            (uint)_windowWidth,
            (uint)_windowHeight,
            stereo: false,
            bufferUsage: Usage.RenderTargetOutput,
            bufferCount: 2,
            scaling: Scaling.Stretch,
            swapEffect: SwapEffect.FlipDiscard,
            alphaMode: AlphaMode.Ignore,
            flags: SwapChainFlags.AllowTearing);
        try
        {
            _swapChain = _factory.CreateSwapChainForHwnd(_device, _presentHandle, description);
            _swapChainFlags = SwapChainFlags.AllowTearing;
            _tearingSupported = true;
        }
        catch (SharpGenException exception)
        {
            _logger.ForCategory(LogCategory.Video).Debug(
                "AllowTearing flip swapchain creation failed; retrying without tearing.",
                exception);
            description.Flags = SwapChainFlags.None;
            _swapChain = _factory.CreateSwapChainForHwnd(_device, _presentHandle, description);
            _swapChainFlags = SwapChainFlags.None;
            _tearingSupported = false;
        }

        CreateInteropTexture(_windowWidth, _windowHeight);
        CreateBackBufferView();
    }

    private static ReadOnlyMemory<byte> CompileFlipShader(string entryPoint, string profile)
    {
        try
        {
            return Compiler.Compile(
                FlipBlitShaderSource,
                entryPoint,
                "OpenGlFlipBlit",
                profile,
                ShaderFlags.OptimizationLevel3);
        }
        catch (SharpGenException exception)
        {
            throw new InvalidOperationException(
                $"The OpenGL flip-blit shader {entryPoint} did not compile: {exception.Message}",
                exception);
        }
    }

    private void CreateBackBufferView()
    {
        if (_swapChain is null || _device is null)
        {
            return;
        }

        using ID3D11Texture2D backBuffer = _swapChain.GetBuffer<ID3D11Texture2D>(0);
        _backBufferView = _device.CreateRenderTargetView(backBuffer);
    }

    private void DestroyBackBufferView()
    {
        _backBufferView?.Dispose();
        _backBufferView = null;
    }

    private void CreateInteropTexture(int width, int height)
    {
        if (_device is null || _gl is null || _dxInteropDevice == 0 || _dxRegisterObject is null)
        {
            throw new InvalidOperationException("The WGL/DXGI interop bridge is not initialized.");
        }

        var description = new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.Shared,
        };
        ID3D11Texture2D? texture = null;
        ID3D11ShaderResourceView? view = null;
        uint textureName = 0;
        try
        {
            texture = _device.CreateTexture2D(description);
            view = _device.CreateShaderResourceView(texture);
            textureName = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.Texture2D, textureName);
            nint interopObject = _dxRegisterObject(
                _dxInteropDevice,
                texture.NativePointer,
                textureName,
                GlTexture2D,
                WglAccessReadWriteNv);
            if (interopObject == 0)
            {
                throw new InvalidOperationException(
                    $"wglDXRegisterObjectNV failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            _sharedTexture = texture;
            _sharedTextureView = view;
            _interopTextureName = textureName;
            _interopObject = interopObject;
            texture = null;
            view = null;
            textureName = 0;
        }
        finally
        {
            view?.Dispose();
            texture?.Dispose();
            if (textureName != 0)
            {
                _gl.DeleteTexture(textureName);
            }
        }
    }

    private void ResizeFlipSwapchain(int width, int height)
    {
        if (_swapChain is null || _device is null || _deviceContext is null || _gl is null)
        {
            return;
        }

        _deviceContext.UnsetRenderTargets();
        _deviceContext.PSUnsetShaderResource(0);
        DestroyBackBufferView();
        DestroyInteropTexture();
        _deviceContext.Flush();
        Result result = _swapChain.ResizeBuffers(
            0,
            (uint)width,
            (uint)height,
            Format.B8G8R8A8_UNorm,
            _swapChainFlags);
        result.CheckError();
        CreateInteropTexture(width, height);
        CreateBackBufferView();
    }

    private void DestroyFlipBridge()
    {
        _deviceContext?.UnsetRenderTargets();
        _deviceContext?.PSUnsetShaderResource(0);
        DestroyBackBufferView();
        DestroyInteropTexture();
        _swapChain?.Dispose();
        _swapChain = null;
        _blitVertexShader?.Dispose();
        _blitVertexShader = null;
        _blitPixelShader?.Dispose();
        _blitPixelShader = null;
        _blitSampler?.Dispose();
        _blitSampler = null;
        _blitRasterizer?.Dispose();
        _blitRasterizer = null;
        if (_dxInteropDevice != 0 && _dxCloseDevice is not null)
        {
            try
            {
                _ = _dxCloseDevice(_dxInteropDevice);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("wglDXCloseDeviceNV failed during teardown.", exception);
            }

            _dxInteropDevice = 0;
        }

        _deviceContext?.Dispose();
        _deviceContext = null;
        _device?.Dispose();
        _device = null;
        _factory?.Dispose();
        _factory = null;
        _dxOpenDevice = null;
        _dxCloseDevice = null;
        _dxRegisterObject = null;
        _dxUnregisterObject = null;
        _dxLockObjects = null;
        _dxUnlockObjects = null;
        _tearingSupported = false;
        _dxgiFlip = false;
        _injectorSwap = false;
    }

    private void DestroyInteropTexture()
    {
        if (_interopObject != 0 && _dxInteropDevice != 0 && _dxUnregisterObject is not null)
        {
            try
            {
                _ = _dxUnregisterObject(_dxInteropDevice, _interopObject);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("wglDXUnregisterObjectNV failed during teardown.", exception);
            }

            _interopObject = 0;
        }

        if (_interopTextureName != 0 && _gl is not null)
        {
            try
            {
                _gl.DeleteTexture(_interopTextureName);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.Debug("Interop texture deletion failed during teardown.", exception);
            }

            _interopTextureName = 0;
        }

        _sharedTextureView?.Dispose();
        _sharedTextureView = null;
        _sharedTexture?.Dispose();
        _sharedTexture = null;
    }

    private void CopyDefaultFramebuffer(ReadBufferMode source)
    {
        if (_gl is null || _interopObject == 0 || _dxInteropDevice == 0
            || _dxLockObjects is null || _dxUnlockObjects is null)
        {
            throw new InvalidOperationException("The WGL/DXGI interop texture is unavailable.");
        }

        nint interopObject = _interopObject;
        if (_dxLockObjects(_dxInteropDevice, 1, ref interopObject) == 0)
        {
            throw new InvalidOperationException(
                $"wglDXLockObjectsNV failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        bool unlocked;
        try
        {
            _gl.ActiveTexture(TextureUnit.Texture0);
            _gl.BindTexture(TextureTarget.Texture2D, _interopTextureName);
            _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0);
            _gl.ReadBuffer(source);
            _gl.CopyTexSubImage2D(
                TextureTarget.Texture2D,
                0,
                0,
                0,
                0,
                0,
                (uint)Math.Max(1, _windowWidth),
                (uint)Math.Max(1, _windowHeight));
            _gl.Flush();
            _gl.ReadBuffer(ReadBufferMode.Back);
        }
        finally
        {
            unlocked = _dxUnlockObjects(_dxInteropDevice, 1, ref interopObject) != 0;
        }

        if (!unlocked)
        {
            throw new InvalidOperationException(
                $"wglDXUnlockObjectsNV failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }
    }

    private void PresentFlipSwapchain()
    {
        if (_swapChain is null
            || _deviceContext is null
            || _sharedTexture is null
            || _sharedTextureView is null
            || _backBufferView is null
            || _blitVertexShader is null
            || _blitPixelShader is null
            || _blitSampler is null
            || _blitRasterizer is null)
        {
            throw new InvalidOperationException("The DXGI flip-model swapchain is not initialized.");
        }

        // The WGL framebuffer is bottom-up while the DXGI back buffer is top-down.
        // Flip the shared interop texture through a full-screen D3D11 blit instead of
        // CopyResource so the presented picture matches the OpenGL orientation.
        _deviceContext.OMSetRenderTargets(_backBufferView);
        _deviceContext.RSSetState(_blitRasterizer);
        _deviceContext.RSSetViewport(new Viewport(0f, 0f, _windowWidth, _windowHeight));
        _deviceContext.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _deviceContext.VSSetShader(_blitVertexShader);
        _deviceContext.PSSetShader(_blitPixelShader);
        _deviceContext.PSSetShaderResource(0, _sharedTextureView);
        _deviceContext.PSSetSampler(0, _blitSampler);
        _deviceContext.Draw(3, 0);
        _deviceContext.PSUnsetShaderResource(0);

        Result result = _swapChain.Present(
            _vsync ? 1u : 0u,
            !_vsync && _tearingSupported ? PresentFlags.AllowTearing : PresentFlags.None);
        result.CheckError();
    }

    private void ApplyWglSwapInterval(int interval)
    {
        nint address = BaseProc("wglSwapIntervalEXT");
        if (address == 0)
        {
            return;
        }

        var swap = Marshal.GetDelegateForFunctionPointer<WglSwapInterval>(address);
        _ = swap(interval);
    }

    private static bool ProbeNativeSurfaceSupport()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        nint window = 0;
        nint hdc = 0;
        nint context = 0;
        try
        {
            window = CreateHiddenWindow();
            hdc = GetDC(window);
            if (hdc == 0)
            {
                return false;
            }

            EnsurePixelFormat(hdc);
            context = wglCreateContext(hdc);
            if (context == 0 || wglMakeCurrent(hdc, context) == 0)
            {
                return false;
            }

            nint versionAddress = glGetString(GlVersion);
            string version = versionAddress == 0
                ? string.Empty
                : Marshal.PtrToStringAnsi(versionAddress) ?? string.Empty;
            return OpenGlCapabilities.Detect(version, 0).SupportsOpenGl33;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
        finally
        {
            _ = wglMakeCurrent(0, 0);
            if (context != 0)
            {
                _ = wglDeleteContext(context);
            }

            if (hdc != 0)
            {
                _ = ReleaseDC(window, hdc);
            }

            if (window != 0)
            {
                _ = DestroyWindow(window);
            }
        }
    }

    private static bool HasDxInterop(string extensions)
    {
        return extensions.Contains("WGL_NV_DX_interop2", StringComparison.Ordinal)
               || extensions.Contains("WGL_NV_DX_interop", StringComparison.Ordinal);
    }

    private string QueryWglExtensions()
    {
        nint window = CreateHiddenWindow();
        nint hdc = 0;
        nint legacy = 0;
        try
        {
            hdc = GetDC(window);
            if (hdc == 0)
            {
                throw new InvalidOperationException(
                    $"GetDC for the WGL probe window failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            EnsurePixelFormat(hdc);
            legacy = wglCreateContext(hdc);
            if (legacy == 0)
            {
                throw new InvalidOperationException(
                    $"wglCreateContext for the WGL probe failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            if (wglMakeCurrent(hdc, legacy) == 0)
            {
                throw new InvalidOperationException(
                    $"wglMakeCurrent for the WGL probe failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            nint address = BaseProc("wglGetExtensionsStringARB");
            if (address != 0)
            {
                var getExtensions = Marshal.GetDelegateForFunctionPointer<WglGetExtensionsString>(
                    address);
                return Marshal.PtrToStringAnsi(getExtensions(hdc)) ?? string.Empty;
            }

            address = BaseProc("wglGetExtensionsStringEXT");
            if (address != 0)
            {
                var getExtensions = Marshal.GetDelegateForFunctionPointer<WglGetExtensionsStringNoArgs>(
                    address);
                return Marshal.PtrToStringAnsi(getExtensions()) ?? string.Empty;
            }

            return string.Empty;
        }
        finally
        {
            _ = wglMakeCurrent(0, 0);
            if (legacy != 0)
            {
                _ = wglDeleteContext(legacy);
            }

            if (hdc != 0)
            {
                _ = ReleaseDC(window, hdc);
            }

            _ = DestroyWindow(window);
        }
    }

    private static T? ResolveProc<T>(string name)
        where T : Delegate
    {
        nint address = BaseProc(name);
        return address == 0 ? null : Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    private static nint BaseProc(string name)
    {
        nint address = wglGetProcAddress(name);
        if (address is 0 or 1 or 2 or 3 or -1)
        {
            nint module = GetModuleHandle("opengl32.dll");
            address = module == 0 ? 0 : GetProcAddress(module, name);
        }

        return address;
    }

    private static string? GetModulePath(string moduleName)
    {
        nint module = GetModuleHandle(moduleName);
        if (module == 0)
        {
            return null;
        }

        var buffer = new char[1024];
        uint length = GetModuleFileName(module, buffer, (uint)buffer.Length);
        return length == 0 || length >= buffer.Length
            ? null
            : new string(buffer, 0, (int)length);
    }

    private static void EnsurePixelFormat(nint hdc)
    {
        PixelFormatDescriptor descriptor = new()
        {
            NSize = (ushort)Marshal.SizeOf<PixelFormatDescriptor>(),
            NVersion = 1,
            DwFlags = 0x4 | 0x20 | 0x1 | 0x8000,
            IPixelType = 0,
            CColorBits = 32,
            CDepthBits = 24,
            CStencilBits = 8,
            ILayerType = 0,
        };
        int format = ChoosePixelFormat(hdc, ref descriptor);
        if (format == 0)
        {
            throw new InvalidOperationException(
                $"ChoosePixelFormat failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        if (SetPixelFormat(hdc, format, ref descriptor) == 0)
        {
            throw new InvalidOperationException(
                $"SetPixelFormat failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }
    }

    private static nint CreateChildWindow(nint parent, int width, int height)
    {
        nint instance = GetModuleHandle(null);
        EnsureClassRegistered(instance);
        nint handle = CreateWindowEx(
            WsExNoActivate,
            WindowClassName,
            "5DO OpenGL video",
            WsChild | WsClipSiblings | WsClipChildren,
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
                $"CreateWindowEx for the OpenGL child surface failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        return handle;
    }

    private static nint CreateOffscreenWindow(nint parent, int width, int height)
    {
        nint instance = GetModuleHandle(null);
        EnsureClassRegistered(instance);
        nint handle = CreateWindowEx(
            WsExNoActivate | WsExToolWindow,
            WindowClassName,
            "5DO OpenGL drawable",
            WsChild | WsClipSiblings | WsClipChildren,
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
                $"CreateWindowEx for the offscreen WGL drawable failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        return handle;
    }

    private static nint CreateHiddenWindow()
    {
        nint instance = GetModuleHandle(null);
        EnsureClassRegistered(instance);
        nint handle = CreateWindowEx(
            0,
            WindowClassName,
            "5DO WGL probe",
            WsPopup,
            0,
            0,
            1,
            1,
            0,
            0,
            instance,
            0);
        if (handle == 0)
        {
            throw new InvalidOperationException(
                $"CreateWindowEx for the WGL probe failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        return handle;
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
            Style = CsOwnDc,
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
                    $"RegisterClassEx for the OpenGL surface failed with Win32 error {error}.");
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

    private sealed class DxgiSwapIntervalBackend(WindowsOpenGlPresenter owner) : ISwapIntervalBackend
    {
        public string Name => "DXGI flip-model";

        public bool Apply(int interval)
        {
            owner._vsync = interval != 0;
            return true;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WndProc(nint hwnd, uint message, nint wParam, nint lParam);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglSwapInterval(int interval);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WglCreateContextAttribs(nint hdc, nint shareContext, int[] attribs);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WglGetExtensionsString(nint hdc);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WglGetExtensionsStringNoArgs();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WglDxOpenDevice(nint dxDevice);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglDxCloseDevice(nint interopDevice);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WglDxRegisterObject(
        nint interopDevice,
        nint dxObject,
        uint glName,
        uint glType,
        uint access);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglDxUnregisterObject(nint interopDevice, nint interopObject);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglDxLockObjects(nint interopDevice, int count, ref nint interopObjects);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglDxUnlockObjects(nint interopDevice, int count, ref nint interopObjects);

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

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelFormatDescriptor
    {
        public ushort NSize;
        public ushort NVersion;
        public uint DwFlags;
        public byte IPixelType;
        public byte CColorBits;
        public byte CRedBits;
        public byte CRedShift;
        public byte CGreenBits;
        public byte CGreenShift;
        public byte CBlueBits;
        public byte CBlueShift;
        public byte CAlphaBits;
        public byte CAlphaShift;
        public byte CAccumBits;
        public byte CAccumRedBits;
        public byte CAccumGreenBits;
        public byte CAccumBlueBits;
        public byte CAccumAlphaBits;
        public byte CDepthBits;
        public byte CStencilBits;
        public byte CAuxBuffers;
        public byte ILayerType;
        public byte BReserved;
        public uint DwLayerMask;
        public uint DwVisibleMask;
        public uint DwDamageMask;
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
    private static extern bool IsWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hwnd, nint hdc);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern int FillRect(nint hdc, ref Rect rect, nint brush);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint DefWindowProc(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int ChoosePixelFormat(nint hdc, ref PixelFormatDescriptor descriptor);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int SetPixelFormat(nint hdc, int format, ref PixelFormatDescriptor descriptor);

    [DllImport("gdi32.dll")]
    private static extern nint GetStockObject(int index);

    [DllImport("opengl32.dll")]
    private static extern nint glGetString(uint name);

    [DllImport("opengl32.dll", SetLastError = true)]
    private static extern nint wglCreateContext(nint hdc);

    [DllImport("opengl32.dll", SetLastError = true)]
    private static extern int wglDeleteContext(nint context);

    [DllImport("opengl32.dll", SetLastError = true)]
    private static extern int wglMakeCurrent(nint hdc, nint context);

    [DllImport("opengl32.dll", SetLastError = true)]
    private static extern int wglSwapBuffers(nint hdc);

    [DllImport("opengl32.dll")]
    private static extern nint wglGetCurrentDC();

    [DllImport("opengl32.dll")]
    private static extern nint wglGetCurrentContext();

    [DllImport("opengl32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern nint wglGetProcAddress(string name);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern nint GetProcAddress(nint module, string name);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileName(nint module, char[] buffer, uint length);
}
