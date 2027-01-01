using System;
using System.Numerics;
using System.Runtime.InteropServices;
using FiveDo.Core;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace FiveDo.Video.Direct3D;

/// <summary>
/// Optional Direct3D 11 presentation backend for Windows.
/// </summary>
/// <remarks>
/// <para>
/// The renderer mirrors the OpenGL and Vulkan two-stage pipelines: indexed pixels and
/// per-line palette/control data are expanded at native resolution, then a second pass
/// scales and filters the native image into the output. HLSL sources are compiled with
/// the platform D3DCompiler at runtime.
/// </para>
/// <para>
/// OpenGL remains the default presenter on every platform. This backend is opt-in and
/// Windows-only for window presentation; headless readback works wherever Direct3D 11 is
/// available.
/// </para>
/// </remarks>
public sealed unsafe partial class Direct3D11Renderer : ICpuFrameRenderer, IRendererTiming
{
    private const int MaxTextureSize = 16384;
    private const int ClutEntries = VdlFrameUploader.ClutEntries;

    private readonly IAppLogger _logger;
    private readonly VdlFrameUploader _uploader = new();
    private readonly uint[] _clutRgba = new uint[ClutEntries * VdlFrameUploader.MaxHeight];
    private FrameBuffer _frame = new(1, 1);

    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private IDXGIFactory2? _factory;
    private ID3D11VertexShader? _vertexShader;
    private ID3D11PixelShader? _paletteShader;
    private ID3D11PixelShader? _scaleShader;
    private ID3D11PixelShader? _voidPatternShader;
    private ID3D11PixelShader? _hqxShader;
    private ID3D11PixelShader? _mmpxShader;
    private ID3D11PixelShader? _xbrShader;
    private ID3D11PixelShader? _fsrEasuShader;
    private ID3D11PixelShader? _fsrRcasShader;
    private ID3D11Buffer? _constantBuffer;
    private ID3D11SamplerState? _linearSampler;
    private ID3D11RasterizerState? _rasterizerState;
    private ID3D11Query? _disjointQuery;
    private ID3D11Query? _startTimestamp;
    private ID3D11Query? _endTimestamp;

    private ID3D11Texture2D? _pixelTexture;
    private ID3D11ShaderResourceView? _pixelView;
    private ID3D11Texture2D? _clutTexture;
    private ID3D11ShaderResourceView? _clutView;
    private ID3D11Texture2D? _paramTexture;
    private ID3D11ShaderResourceView? _paramView;
    private ColorTarget? _expanded;
    private ColorTarget? _output;
    private ColorTarget? _xbr;
    private ColorTarget? _fsr;
    private ColorTarget? _hqx;
    private ColorTarget? _mmpx;
    private ID3D11Texture2D? _hqxRulesTexture;
    private ID3D11ShaderResourceView? _hqxRulesView;
    private ID3D11Texture2D? _readback;

    private RendererSettings _settings = new();
    private RendererCapabilities _capabilities;
    private string _deviceName = "Direct3D 11";
    private FeatureLevel _featureLevel = FeatureLevel.Level_11_0;
    private int _outputWidth;
    private int _outputHeight;
    private int _sourceWidth;
    private int _sourceHeight;
    private double _sourcePixelAspect = 1.0;
    private bool _initialized;
    private bool _disposed;
    private bool _filterFallback;
    private bool _hasPresentedFrame;
    private bool _timingQueriesPending;
    private double? _gpuMilliseconds;
    private readonly string _outputFormat = Format.B8G8R8A8_UNorm.ToString();
    private Constants _constants;

    /// <summary>Initializes a new Direct3D 11 renderer.</summary>
    /// <param name="logger">Optional logger; defaults to a no-op logger.</param>
    public Direct3D11Renderer(IAppLogger? logger = null)
    {
        _logger = logger ?? NullAppLogger.Instance;
    }

    /// <summary>Gets a value indicating whether the last present fell back to sharp-bilinear.</summary>
    public bool FilterFallback => _filterFallback;

    /// <summary>Gets the Direct3D adapter name.</summary>
    public string DeviceName => _deviceName;

    /// <summary>Gets the created feature level.</summary>
    public string FeatureLevelName => _featureLevel.ToString();

    /// <summary>Gets or sets a value indicating whether each present copies the output into <see cref="Frame"/>.</summary>
    public bool CaptureToFrame { get; set; }

    /// <summary>Gets the CPU-side frame used by <see cref="CaptureToFrame"/> and callers.</summary>
    public FrameBuffer Frame => _frame;

    /// <summary>
    /// Gets or sets the physical pixels per logical pixel used to tile the void pattern.
    /// </summary>
    public float PatternScale { get; set; } = 1f;

    /// <inheritdoc />
    public string Name => "Direct3D 11";

    /// <inheritdoc />
    public RendererSettings Settings
    {
        get => _settings;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _settings = value;
        }
    }

    /// <inheritdoc />
    public RendererCapabilities Capabilities => _capabilities;

    /// <inheritdoc />
    public double? GpuMilliseconds => _gpuMilliseconds;

    /// <summary>Gets the output format used by the renderer.</summary>
    public string OutputFormat => _outputFormat;

    internal ID3D11Device Device => _device
        ?? throw new InvalidOperationException("The Direct3D 11 device is not initialized.");

    internal ID3D11DeviceContext DeviceContext => _context
        ?? throw new InvalidOperationException("The Direct3D 11 context is not initialized.");

    internal ID3D11Texture2D OutputTexture => _output?.Texture
        ?? throw new InvalidOperationException("The Direct3D 11 output texture is not initialized.");

    /// <inheritdoc />
    public void Initialize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ObjectDisposedException.ThrowIf(_disposed, this);
        DestroyDeviceResources();
        _outputWidth = width;
        _outputHeight = height;
        _sourceWidth = 0;
        _sourceHeight = 0;
        _frame = new FrameBuffer(width, height);
        _filterFallback = false;
        _gpuMilliseconds = null;
        _hasPresentedFrame = false;
        CreateDevice();
        CreatePipelineState();
        CreateOutputTarget();
        CreateExpandedTarget();
        CreateSwapchainResources();
        _initialized = true;
    }

    /// <inheritdoc />
    public void Resize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_outputWidth == width && _outputHeight == height)
        {
            return;
        }

        _outputWidth = width;
        _outputHeight = height;
        _frame = new FrameBuffer(width, height);
        _hasPresentedFrame = false;
        if (!_initialized)
        {
            return;
        }

        if (_context is not null)
        {
            _context.UnsetRenderTargets();
            _context.Flush();
        }

        DestroyOutputTarget();
        CreateOutputTarget();
        ResizeSwapchain(width, height);
    }

    /// <inheritdoc />
    public void Present(VdlFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_initialized)
        {
            Initialize(
                _outputWidth > 0 ? _outputWidth : EmulatorConstants.VideoWidth,
                _outputHeight > 0 ? _outputHeight : EmulatorConstants.VideoHeight);
        }

        // Read the previous frame's timestamp queries before issuing a new pair.
        // This keeps presentation non-blocking; the first frame reports no GPU time.
        ReadGpuTiming();

        _uploader.Update(frame);
        var width = _uploader.Width;
        var height = _uploader.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (width != _sourceWidth || height != _sourceHeight)
        {
            _sourceWidth = width;
            _sourceHeight = height;
            CreateSourceTextures();
            RecreateExpandedTarget();
        }

        _sourcePixelAspect = double.IsFinite(frame.PixelAspect) && frame.PixelAspect > 0
            ? frame.PixelAspect
            : 1.0;

        UpdateSourceTextures();
        RenderFrame();
        _hasPresentedFrame = true;
        if (CaptureToFrame)
        {
            ReadPixels(_frame.PixelSpan, out _, out _);
        }

        PresentSwapchain();
    }

    /// <inheritdoc />
    public void ReadPixels(Span<byte> destination, out int width, out int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        width = _outputWidth;
        height = _outputHeight;
        var required = checked(width * height * 4);
        if (destination.Length < required)
        {
            throw new ArgumentException($"The destination needs {required} bytes.", nameof(destination));
        }

        if (!_initialized || _context is null || _readback is null || _output is null || !_hasPresentedFrame)
        {
            destination[..required].Clear();
            return;
        }

        _context.CopyResource(_readback, _output.Texture);
        MappedSubresource mapped = _context.Map(_readback, 0);
        try
        {
            var sourceRowPitch = (int)mapped.RowPitch;
            fixed (byte* destinationPointer = destination)
            {
                var source = (byte*)mapped.DataPointer;
                for (var y = 0; y < height; y++)
                {
                    var destinationRow = destinationPointer + (y * width * 4);
                    Buffer.MemoryCopy(
                        source + (y * sourceRowPitch),
                        destinationRow,
                        width * 4,
                        width * 4);
                }
            }
        }
        finally
        {
            _context.Unmap(_readback, 0);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DestroySwapchainResources();
        DestroyDeviceResources();
    }

    private void CreateDevice()
    {
        // VideoSupport is required for Media Foundation hardware encoder interop on the
        // shared device; older or virtual adapters fall back to the plain hardware flags
        // or WARP, where the GPU recording backend simply reports unavailable.
        Result result = D3D11.D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
            [FeatureLevel.Level_11_0],
            out ID3D11Device? device,
            out FeatureLevel featureLevel,
            out ID3D11DeviceContext? context);
        if (result.Failure)
        {
            _logger.Debug("Hardware Direct3D 11 device with video support unavailable; retrying with basic flags.");
            result = D3D11.D3D11CreateDevice(
                null,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0],
                out device,
                out featureLevel,
                out context);
        }

        if (result.Failure)
        {
            _logger.Debug("Hardware Direct3D 11 device unavailable; trying WARP.");
            result = D3D11.D3D11CreateDevice(
                null,
                DriverType.Warp,
                DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0],
                out device,
                out featureLevel,
                out context);
        }

        result.CheckError();
        _device = device ?? throw new InvalidOperationException("Direct3D 11 did not return a device.");
        _context = context ?? throw new InvalidOperationException("Direct3D 11 did not return an immediate context.");
        _featureLevel = featureLevel;
        try
        {
            using ID3D11Multithread multithread = _device.QueryInterface<ID3D11Multithread>();
            multithread.SetMultithreadProtected(true);
        }
        catch (SharpGenException exception)
        {
            _logger.Debug("Direct3D 11 multithread protection is unavailable.", exception);
        }

        using IDXGIDevice dxgiDevice = _device.QueryInterface<IDXGIDevice>();
        using IDXGIAdapter adapter = dxgiDevice.GetAdapter();
        _deviceName = adapter.Description.Description.TrimEnd('\0');
        _factory = adapter.GetParent<IDXGIFactory2>();
        _capabilities = new RendererCapabilities(
            "Direct3D 11",
            11,
            0,
            MaxTextureSize,
            SupportsIntegerTextures: true,
            SupportsVsync: true,
            RendererApi.Direct3D11);
    }

    private void CreatePipelineState()
    {
        _vertexShader = _device!.CreateVertexShader(Compile("Frame.vert", "VSMain", "vs_5_0").ToArray());
        _paletteShader = _device.CreatePixelShader(Compile("Palette.frag", "PSMain", "ps_5_0").ToArray());
        _scaleShader = _device.CreatePixelShader(Compile("Scale.frag", "PSMain", "ps_5_0").ToArray());
        _voidPatternShader = _device.CreatePixelShader(Compile("VoidPattern.frag", "PSMain", "ps_5_0").ToArray());
        _hqxShader = _device.CreatePixelShader(Compile("Hqx.frag", "PSMain", "ps_5_0").ToArray());
        _mmpxShader = _device.CreatePixelShader(Compile("Mmpx.frag", "PSMain", "ps_5_0").ToArray());
        _xbrShader = _device.CreatePixelShader(Compile("Xbr.frag", "PSMain", "ps_5_0").ToArray());
        _fsrEasuShader = _device.CreatePixelShader(Compile("FsrEasu.frag", "PSMain", "ps_5_0").ToArray());
        _fsrRcasShader = _device.CreatePixelShader(Compile("FsrRcas.frag", "PSMain", "ps_5_0").ToArray());
        _hqxRulesTexture = _device.CreateTexture2D(CreateDescription(
            HqxRuleTable.PatternCount,
            HqxRuleTable.RowCount,
            Format.R32G32_UInt,
            BindFlags.ShaderResource));
        _hqxRulesView = _device.CreateShaderResourceView(_hqxRulesTexture);
        _context!.UpdateSubresource(
            HqxRuleTable.Rules,
            _hqxRulesTexture,
            rowPitch: HqxRuleTable.PatternCount * sizeof(uint) * 2,
            depthPitch: HqxRuleTable.PatternCount * HqxRuleTable.RowCount * sizeof(uint) * 2);
        _constantBuffer = _device.CreateBuffer(
            new BufferDescription(
                (uint)sizeof(Constants),
                BindFlags.ConstantBuffer));
        _linearSampler = _device.CreateSamplerState(new SamplerDescription(
            Filter.MinMagMipLinear,
            TextureAddressMode.Clamp,
            TextureAddressMode.Clamp,
            TextureAddressMode.Clamp,
            0f,
            1,
            ComparisonFunction.Never,
            0f));
        _rasterizerState = _device.CreateRasterizerState(
            new RasterizerDescription(CullMode.None, FillMode.Solid)
            {
                ScissorEnable = false,
                DepthClipEnable = false,
                MultisampleEnable = false,
            });
        _disjointQuery = _device.CreateQuery(QueryType.TimestampDisjoint);
        _startTimestamp = _device.CreateQuery(QueryType.Timestamp);
        _endTimestamp = _device.CreateQuery(QueryType.Timestamp);
    }

    private static ReadOnlyMemory<byte> Compile(string name, string entryPoint, string profile)
    {
        var source = name switch
        {
            "Frame.vert" => Direct3D11Shaders.Vertex,
            "Palette.frag" => Direct3D11Shaders.Palette,
            "Scale.frag" => Direct3D11Shaders.Scale,
            "Hqx.frag" => Direct3D11Shaders.Hqx,
            "Mmpx.frag" => Direct3D11Shaders.Mmpx,
            "Xbr.frag" => Direct3D11Shaders.Xbr,
            "FsrEasu.frag" => Direct3D11Shaders.FsrEasu,
            "FsrRcas.frag" => Direct3D11Shaders.FsrRcas,
            "VoidPattern.frag" => Direct3D11Shaders.VoidPattern,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown shader."),
        };

        try
        {
            return Compiler.Compile(source, entryPoint, name, profile, ShaderFlags.OptimizationLevel3);
        }
        catch (SharpGenException exception)
        {
            throw new InvalidOperationException($"The Direct3D shader {name} did not compile: {exception.Message}", exception);
        }
    }

    /// <summary>Compiles every HLSL source and returns the module names.</summary>
    /// <returns>Names of the compiled modules.</returns>
    internal static string[] CompileAllShaders()
    {
        var names = new string[Direct3D11Shaders.All.Length];
        for (var i = 0; i < Direct3D11Shaders.All.Length; i++)
        {
            (var name, var profile, _) = Direct3D11Shaders.All[i];
            ReadOnlyMemory<byte> bytecode = Compile(
                name,
                profile.StartsWith("vs", StringComparison.Ordinal) ? "VSMain" : "PSMain",
                profile);
            if (bytecode.Length == 0)
            {
                throw new InvalidOperationException($"The Direct3D shader {name} produced no bytecode.");
            }

            names[i] = name;
        }

        return names;
    }

    private void CreateSourceTextures()
    {
        DestroySourceTextures();
        _pixelTexture = _device!.CreateTexture2D(CreateDescription(
            _sourceWidth,
            _sourceHeight,
            Format.R16_UInt,
            BindFlags.ShaderResource));
        _pixelView = _device.CreateShaderResourceView(_pixelTexture);
        _clutTexture = _device.CreateTexture2D(CreateDescription(
            ClutEntries,
            _sourceHeight,
            Format.R8G8B8A8_UNorm,
            BindFlags.ShaderResource));
        _clutView = _device.CreateShaderResourceView(_clutTexture);
        _paramTexture = _device.CreateTexture2D(CreateDescription(
            1,
            _sourceHeight,
            Format.R32G32_UInt,
            BindFlags.ShaderResource));
        _paramView = _device.CreateShaderResourceView(_paramTexture);
    }

    private void UpdateSourceTextures()
    {
        _context!.UpdateSubresource(
            _uploader.Pixels,
            _pixelTexture!,
            rowPitch: (uint)(_sourceWidth * sizeof(ushort)),
            depthPitch: (uint)(_sourceWidth * _sourceHeight * sizeof(ushort)));

        var clutSource = _uploader.Clut;
        for (var y = 0; y < _sourceHeight; y++)
        {
            var sourceRow = y * ClutEntries * 3;
            var destinationRow = y * ClutEntries;
            for (var i = 0; i < ClutEntries; i++)
            {
                var source = sourceRow + (i * 3);
                var red = clutSource[source];
                var green = clutSource[source + 1];
                var blue = clutSource[source + 2];
                _clutRgba[destinationRow + i] = 0xff000000u
                    | ((uint)blue << 16)
                    | ((uint)green << 8)
                    | red;
            }
        }

        _context.UpdateSubresource(
            _clutRgba.AsSpan(0, _sourceHeight * ClutEntries),
            _clutTexture!,
            rowPitch: ClutEntries * sizeof(uint),
            depthPitch: (uint)(_sourceHeight * ClutEntries * sizeof(uint)));
        _context.UpdateSubresource(
            _uploader.LineParams,
            _paramTexture!,
            rowPitch: 2 * sizeof(uint),
            depthPitch: (uint)(_sourceHeight * 2 * sizeof(uint)));
    }

    private bool IsHqxFilter
        => _settings.Filter is VideoFilter.Hqx or VideoFilter.Hqx3x or VideoFilter.Hqx4x;

    private bool IsMmpxFilter
        => _settings.Filter == VideoFilter.Mmpx;

    private void EnsureHqxTarget(int width, int height)
    {
        if (_hqx is not null && _hqx.Width == width && _hqx.Height == height)
        {
            return;
        }

        DestroyHqxTarget();
        _hqx = CreateColorTarget(width, height);
    }

    private void EnsureMmpxTarget(int width, int height)
    {
        if (_mmpx is not null && _mmpx.Width == width && _mmpx.Height == height)
        {
            return;
        }

        DestroyMmpxTarget();
        _mmpx = CreateColorTarget(width, height);
    }

    private void RenderFrame()
    {
        _filterFallback = false;
        var recordTiming = !_timingQueriesPending;
        if (recordTiming)
        {
            _context!.Begin(_disjointQuery);
            _context.End(_startTimestamp);
        }

        RecordPalettePass();
        RecordFilterPass();
        if (recordTiming)
        {
            _context!.End(_endTimestamp);
            _context.End(_disjointQuery);
            _context.Flush();
            _timingQueriesPending = true;
        }
    }

    private void RecordPalettePass()
    {
        SetPipeline(_paletteShader!, _sourceWidth, _sourceHeight);
        UpdateConstants(
            new Vector4(0f, 0f, _sourceWidth, _sourceHeight),
            new Vector2(_sourceWidth, _sourceHeight),
            _sourceWidth,
            _sourceHeight,
            filterMode: 0);
        _context!.OMSetRenderTargets(_expanded!.RenderTargetView);
        _context.ClearRenderTargetView(_expanded.RenderTargetView, new Color4(0f, 0f, 0f));
        _context.PSSetShaderResource(0, _pixelView!);
        _context.PSSetShaderResource(1, _clutView!);
        _context.PSSetShaderResource(2, _paramView!);
        _context.Draw(3, 0);
    }

    private void RecordFilterPass()
    {
        var filter = _settings.Filter;
        if (filter == VideoFilter.Xbr)
        {
            var xbrWidth = _sourceWidth * 4;
            var xbrHeight = _sourceHeight * 4;
            if (xbrWidth <= MaxTextureSize && xbrHeight <= MaxTextureSize)
            {
                EnsureXbrTarget(xbrWidth, xbrHeight);
                RecordXbrPass(xbrWidth, xbrHeight);
                RecordScalePass(xbrWidth, xbrHeight, filterMode: 1, _xbr!.View);
                return;
            }

            _filterFallback = true;
        }
        else if (filter == VideoFilter.Fsr)
        {
            ViewportRect viewport = ViewportCalculator.Compute(
                _sourceWidth,
                _sourceHeight,
                _outputWidth,
                _outputHeight,
                _settings,
                _sourcePixelAspect);
            if (viewport.Width <= MaxTextureSize && viewport.Height <= MaxTextureSize)
            {
                EnsureFsrTarget(Math.Max(1, viewport.Width), Math.Max(1, viewport.Height));
                RecordFsrEasuPass(viewport);
                RecordFsrRcasPass(viewport);
                return;
            }

            _filterFallback = true;
        }
        else if (IsHqxFilter)
        {
            var scale = HqxFilter.ScaleFor(filter);
            var hqxWidth = _sourceWidth * scale;
            var hqxHeight = _sourceHeight * scale;
            if (hqxWidth <= MaxTextureSize && hqxHeight <= MaxTextureSize)
            {
                EnsureHqxTarget(hqxWidth, hqxHeight);
                RecordHqxPass(hqxWidth, hqxHeight, scale);
                RecordScalePass(hqxWidth, hqxHeight, filterMode: 1, _hqx!.View);
                return;
            }

            _filterFallback = true;
        }
        else if (IsMmpxFilter)
        {
            var mmpxWidth = _sourceWidth * MmpxFilter.Scale;
            var mmpxHeight = _sourceHeight * MmpxFilter.Scale;
            if (mmpxWidth <= MaxTextureSize && mmpxHeight <= MaxTextureSize)
            {
                EnsureMmpxTarget(mmpxWidth, mmpxHeight);
                RecordMmpxPass(mmpxWidth, mmpxHeight);
                RecordScalePass(mmpxWidth, mmpxHeight, filterMode: 1, _mmpx!.View);
                return;
            }

            _filterFallback = true;
        }

        RecordScalePass(
            _sourceWidth,
            _sourceHeight,
            FilterValue(filter),
            _expanded!.View);
    }

    private void RecordHqxPass(int width, int height, int scale)
    {
        SetPipeline(_hqxShader!, width, height);
        UpdateConstants(
            new Vector4(0f, 0f, width, height),
            new Vector2(width, height),
            _sourceWidth,
            _sourceHeight,
            filterMode: scale);
        _context!.OMSetRenderTargets(_hqx!.RenderTargetView);
        _context.ClearRenderTargetView(_hqx.RenderTargetView, new Color4(0f, 0f, 0f));
        _context.PSSetShaderResource(0, _expanded!.View);
        _context.PSSetShaderResource(1, _hqxRulesView!);
        _context.Draw(3, 0);
    }

    private void RecordMmpxPass(int width, int height)
    {
        SetPipeline(_mmpxShader!, width, height);
        UpdateConstants(
            new Vector4(0f, 0f, width, height),
            new Vector2(width, height),
            _sourceWidth,
            _sourceHeight,
            filterMode: MmpxFilter.Scale);
        _context!.OMSetRenderTargets(_mmpx!.RenderTargetView);
        _context.ClearRenderTargetView(_mmpx.RenderTargetView, new Color4(0f, 0f, 0f));
        _context.PSSetShaderResource(0, _expanded!.View);
        _context.Draw(3, 0);
    }

    private void RecordXbrPass(int width, int height)
    {
        SetPipeline(_xbrShader!, width, height);
        UpdateConstants(
            new Vector4(0f, 0f, width, height),
            new Vector2(width, height),
            _sourceWidth,
            _sourceHeight,
            filterMode: 1);
        _context!.OMSetRenderTargets(_xbr!.RenderTargetView);
        _context.ClearRenderTargetView(_xbr.RenderTargetView, new Color4(0f, 0f, 0f));
        _context.PSSetShaderResource(0, _expanded!.View);
        _context.Draw(3, 0);
    }

    private void RecordFsrEasuPass(ViewportRect viewport)
    {
        var width = Math.Max(1, viewport.Width);
        var height = Math.Max(1, viewport.Height);
        SetPipeline(_fsrEasuShader!, width, height);
        UpdateConstants(
            new Vector4(0f, 0f, width, height),
            new Vector2(width, height),
            _sourceWidth,
            _sourceHeight,
            filterMode: 1);
        _context!.OMSetRenderTargets(_fsr!.RenderTargetView);
        _context.ClearRenderTargetView(_fsr.RenderTargetView, new Color4(0f, 0f, 0f));
        _context.PSSetShaderResource(0, _expanded!.View);
        _context.Draw(3, 0);
    }

    private void RecordFsrRcasPass(ViewportRect viewport)
    {
        RecordVoidPatternPass();
        SetPipeline(_fsrRcasShader!, _outputWidth, _outputHeight);
        UpdateConstants(
            new Vector4(
                viewport.X,
                viewport.Y,
                Math.Max(1, viewport.Width),
                Math.Max(1, viewport.Height)),
            new Vector2(_outputWidth, _outputHeight),
            Math.Max(1, viewport.Width),
            Math.Max(1, viewport.Height),
            filterMode: 1,
            sharpness: (1f - _settings.FsrSharpness) * 2f);
        _context!.OMSetRenderTargets(_output!.RenderTargetView);
        _context.PSSetShaderResource(0, _fsr!.View);
        _context.Draw(3, 0);
    }

    private void RecordVoidPatternPass()
    {
        SetPipeline(_voidPatternShader!, _outputWidth, _outputHeight);
        UpdateConstants(
            new Vector4(0f, 0f, _outputWidth, _outputHeight),
            new Vector2(_outputWidth, _outputHeight),
            _sourceWidth,
            _sourceHeight,
            filterMode: 0);
        _context!.OMSetRenderTargets(_output!.RenderTargetView);
        _context.Draw(3, 0);
    }

    private void RecordScalePass(int sourceWidth, int sourceHeight, int filterMode, ID3D11ShaderResourceView source)
    {
        ViewportRect viewport = ViewportCalculator.Compute(
            _sourceWidth,
            _sourceHeight,
            _outputWidth,
            _outputHeight,
            _settings,
            _sourcePixelAspect);
        RecordVoidPatternPass();
        SetPipeline(_scaleShader!, _outputWidth, _outputHeight);
        UpdateConstants(
            new Vector4(
                viewport.X,
                viewport.Y,
                Math.Max(1, viewport.Width),
                Math.Max(1, viewport.Height)),
            new Vector2(_outputWidth, _outputHeight),
            sourceWidth,
            sourceHeight,
            filterMode,
            bloom: _settings.Filter is VideoFilter.Crt or VideoFilter.ArcadeCrt ? _settings.Bloom : 0f);
        _context!.OMSetRenderTargets(_output!.RenderTargetView);
        _context.PSSetShaderResource(0, source);
        _context.Draw(3, 0);
    }

    private void SetPipeline(ID3D11PixelShader shader, int viewportWidth, int viewportHeight)
    {
        _context!.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.RSSetState(_rasterizerState);
        _context.VSSetShader(_vertexShader);
        _context.PSSetShader(shader);
        _context.VSSetConstantBuffer(0, _constantBuffer);
        _context.PSSetConstantBuffer(0, _constantBuffer);
        _context.RSSetViewport(new Viewport(0f, 0f, viewportWidth, viewportHeight));
        _context.PSSetSampler(0, _linearSampler);
    }

    private void UpdateConstants(
        Vector4 rect,
        Vector2 outputSize,
        int sourceWidth,
        int sourceHeight,
        int filterMode,
        float bloom = 0f,
        float? sharpness = null)
    {
        _constants = new Constants
        {
            Rect = rect,
            Params = new Vector4(
                _settings.ScanlineStrength,
                bloom,
                _settings.BloomThreshold,
                sharpness ?? _settings.FsrSharpness),
            OutputSize = outputSize,
            SourceWidth = sourceWidth,
            SourceHeight = sourceHeight,
            FilterMode = filterMode,
            VoidColor = new Vector4(
                _settings.VoidAreaColorRgb.Red,
                _settings.VoidAreaColorRgb.Green,
                _settings.VoidAreaColorRgb.Blue,
                1f),
            VoidAccent = new Vector4(
                Math.Min(1f, _settings.VoidAreaColorRgb.Red + (28f / 255f)),
                Math.Min(1f, _settings.VoidAreaColorRgb.Green + (28f / 255f)),
                Math.Min(1f, _settings.VoidAreaColorRgb.Blue + (28f / 255f)),
                1f),
            Pattern = (int)_settings.VoidPattern,
            PatternScale = float.IsFinite(PatternScale) && PatternScale > 0f ? PatternScale : 1f,
            PatternTile = _settings.VoidPattern == VoidPattern.FourDO ? 32f : 16f,
        };
        _context!.UpdateSubresource(in _constants, _constantBuffer!);
    }

    private static int FilterValue(VideoFilter filter)
    {
        return filter switch
        {
            VideoFilter.Accurate or VideoFilter.Nearest => 0,
            VideoFilter.Crt => 2,
            VideoFilter.Bicubic => 3,
            VideoFilter.ArcadeCrt => 4,
            _ => 1,
        };
    }

    private void ReadGpuTiming()
    {
        if (!_timingQueriesPending)
        {
            return;
        }

        try
        {
            if (_context!.GetData(_disjointQuery!, out QueryDataTimestampDisjoint disjoint))
            {
                _timingQueriesPending = false;
                if (!disjoint.Disjoint
                    && disjoint.Frequency > 0
                    && _context.GetData(_startTimestamp!, out ulong start)
                    && _context.GetData(_endTimestamp!, out ulong end)
                    && end > start)
                {
                    _gpuMilliseconds = (end - start) * 1000.0 / disjoint.Frequency;
                }
            }
        }
        catch (Exception exception) when (exception is SharpGenException or InvalidOperationException)
        {
            _timingQueriesPending = false;
            _logger.Debug("Direct3D GPU timing query failed.", exception);
        }
    }

    private void EnsureXbrTarget(int width, int height)
    {
        if (_xbr is not null && _xbr.Width == width && _xbr.Height == height)
        {
            return;
        }

        _xbr?.Dispose();
        _xbr = CreateColorTarget(width, height);
    }

    private void EnsureFsrTarget(int width, int height)
    {
        if (_fsr is not null && _fsr.Width == width && _fsr.Height == height)
        {
            return;
        }

        _fsr?.Dispose();
        _fsr = CreateColorTarget(width, height);
    }

    private void CreateExpandedTarget()
    {
        _expanded?.Dispose();
        _expanded = CreateColorTarget(Math.Max(1, _sourceWidth), Math.Max(1, _sourceHeight));
    }

    private void RecreateExpandedTarget()
    {
        _xbr?.Dispose();
        _xbr = null;
        _fsr?.Dispose();
        _fsr = null;
        CreateExpandedTarget();
    }

    private void CreateOutputTarget()
    {
        _output?.Dispose();
        _output = CreateColorTarget(_outputWidth, _outputHeight);
        _readback?.Dispose();
        _readback = _device!.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)_outputWidth,
            Height = (uint)_outputHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None,
        });
    }

    private ColorTarget CreateColorTarget(int width, int height)
    {
        ID3D11Texture2D texture = _device!.CreateTexture2D(CreateDescription(
            width,
            height,
            Format.B8G8R8A8_UNorm,
            BindFlags.RenderTarget | BindFlags.ShaderResource));
        return new ColorTarget(
            width,
            height,
            texture,
            _device.CreateRenderTargetView(texture),
            _device.CreateShaderResourceView(texture));
    }

    private static Texture2DDescription CreateDescription(
        int width,
        int height,
        Format format,
        BindFlags bindFlags)
    {
        return new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = format,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = bindFlags,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.None,
        };
    }

    private void DestroySourceTextures()
    {
        _pixelView?.Dispose();
        _pixelView = null;
        _pixelTexture?.Dispose();
        _pixelTexture = null;
        _clutView?.Dispose();
        _clutView = null;
        _clutTexture?.Dispose();
        _clutTexture = null;
        _paramView?.Dispose();
        _paramView = null;
        _paramTexture?.Dispose();
        _paramTexture = null;
    }

    private void DestroyHqxTarget()
    {
        _hqx?.Dispose();
        _hqx = null;
    }

    private void DestroyMmpxTarget()
    {
        _mmpx?.Dispose();
        _mmpx = null;
    }

    private void DestroyOutputTarget()
    {
        _readback?.Dispose();
        _readback = null;
        _output?.Dispose();
        _output = null;
    }

    private void DestroyDeviceResources()
    {
        DestroySwapchainResources();
        DestroySourceTextures();
        DestroyHqxTarget();
        DestroyMmpxTarget();
        DestroyOutputTarget();
        _xbr?.Dispose();
        _xbr = null;
        _fsr?.Dispose();
        _fsr = null;
        _expanded?.Dispose();
        _expanded = null;
        _disjointQuery?.Dispose();
        _disjointQuery = null;
        _startTimestamp?.Dispose();
        _startTimestamp = null;
        _endTimestamp?.Dispose();
        _endTimestamp = null;
        _rasterizerState?.Dispose();
        _rasterizerState = null;
        _linearSampler?.Dispose();
        _linearSampler = null;
        _constantBuffer?.Dispose();
        _constantBuffer = null;
        _vertexShader?.Dispose();
        _vertexShader = null;
        _paletteShader?.Dispose();
        _paletteShader = null;
        _scaleShader?.Dispose();
        _scaleShader = null;
        _voidPatternShader?.Dispose();
        _voidPatternShader = null;
        _hqxShader?.Dispose();
        _hqxShader = null;
        _mmpxShader?.Dispose();
        _mmpxShader = null;
        _xbrShader?.Dispose();
        _xbrShader = null;
        _fsrEasuShader?.Dispose();
        _fsrEasuShader = null;
        _fsrRcasShader?.Dispose();
        _fsrRcasShader = null;
        _hqxRulesView?.Dispose();
        _hqxRulesView = null;
        _hqxRulesTexture?.Dispose();
        _hqxRulesTexture = null;
        _factory?.Dispose();
        _factory = null;
        _context?.Dispose();
        _context = null;
        _device?.Dispose();
        _device = null;
        _timingQueriesPending = false;
        _hasPresentedFrame = false;
        _initialized = false;
    }

    private sealed class ColorTarget : IDisposable
    {
        public ColorTarget(
            int width,
            int height,
            ID3D11Texture2D texture,
            ID3D11RenderTargetView renderTargetView,
            ID3D11ShaderResourceView view)
        {
            Width = width;
            Height = height;
            Texture = texture;
            RenderTargetView = renderTargetView;
            View = view;
        }

        public int Width { get; }

        public int Height { get; }

        public ID3D11Texture2D Texture { get; }

        public ID3D11RenderTargetView RenderTargetView { get; }

        public ID3D11ShaderResourceView View { get; }

        public void Dispose()
        {
            View.Dispose();
            RenderTargetView.Dispose();
            Texture.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Constants
    {
        public Vector4 Rect;
        public Vector4 Params;
        public Vector2 OutputSize;
        public int SourceWidth;
        public int SourceHeight;
        public int FilterMode;
        public int Pad0;
        public Vector2 Pad1;
        public Vector4 VoidColor;
        public Vector4 VoidAccent;
        public int Pattern;
        public float PatternScale;
        public float PatternTile;
        public float Pad2;
    }
}
