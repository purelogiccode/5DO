using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using FiveDo.Core;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

namespace FiveDo.Video.Direct3D;

/// <summary>Vendor of a Media Foundation hardware H.264 encoder.</summary>
public enum GpuEncoderVendor
{
    /// <summary>Pick the hardware encoder matching the active adapter.</summary>
    Auto,

    /// <summary>NVIDIA NVENC through the NVIDIA Media Foundation encoder MFT.</summary>
    Nvenc,

    /// <summary>Intel Quick Sync through the Intel Media Foundation encoder MFT.</summary>
    Qsv,

    /// <summary>AMD AMF through the AMD Media Foundation encoder MFT.</summary>
    Amf,

    /// <summary>Another registered hardware H.264 encoder MFT.</summary>
    Other,
}

/// <summary>Describes one registered Media Foundation hardware H.264 encoder.</summary>
/// <param name="FriendlyName">The Media Foundation transform friendly name.</param>
/// <param name="DisplayName">A short display name including the vendor backend.</param>
/// <param name="Vendor">The classified encoder vendor.</param>
public sealed record GpuVideoEncoderInfo(
    string FriendlyName,
    string DisplayName,
    GpuEncoderVendor Vendor);

/// <summary>Per-recording GPU encoder performance and drop counters.</summary>
/// <param name="SubmittedFrames">Frames offered to the encoder before the queue limit.</param>
/// <param name="EncodedFrames">Frames accepted by the hardware encoder.</param>
/// <param name="DroppedFrames">Frames dropped because the bounded queue was full.</param>
/// <param name="MaxQueueDepth">Largest number of frames queued or encoding at once.</param>
/// <param name="AverageSubmitMilliseconds">Mean caller-side render and queue time.</param>
/// <param name="MaxSubmitMilliseconds">Maximum caller-side render and queue time.</param>
/// <param name="AverageEncodeMilliseconds">Mean worker-side encode submission time.</param>
/// <param name="MaxEncodeMilliseconds">Maximum worker-side encode submission time.</param>
public sealed record GpuVideoEncoderStats(
    int SubmittedFrames,
    int EncodedFrames,
    int DroppedFrames,
    int MaxQueueDepth,
    double AverageSubmitMilliseconds,
    double MaxSubmitMilliseconds,
    double AverageEncodeMilliseconds,
    double MaxEncodeMilliseconds);

/// <summary>
/// Encodes rendered Direct3D 11 output textures through a Media Foundation hardware H.264
/// encoder into a video-only MP4.
/// </summary>
/// <remarks>
/// <para>
/// The class owns an offscreen <see cref="Direct3D11Renderer"/> and a Media Foundation
/// <c>IMFSinkWriter</c> configured with hardware transforms and the renderer's D3D11 device
/// manager. Frames are rendered on the GPU, copied into a bounded ring of GPU textures, and
/// submitted to the hardware encoder as DXGI surface samples; no per-frame CPU BGRA
/// readback or raw-video pipe is involved.
/// </para>
/// <para>
/// A single worker thread drains the ring with a bounded queue. When every ring slot is in
/// flight, the newest frame is dropped and counted so emulation never blocks. The caller
/// selects an available NVENC, QSV, or AMF encoder; when none is available the constructor
/// throws and the host falls back to its FFmpeg path.
/// </para>
/// </remarks>
public sealed class Direct3D11GpuMp4Encoder : IDisposable
{
    private const int RingTextureCount = 6;
    private const int ProcessTimeoutMilliseconds = 120_000;
    private const uint MftEnumHardwareFlags = (uint)(EnumFlag.EnumFlagHardware | EnumFlag.EnumFlagSortandfilter);
    private const int MftVendorNvidia = 0x10DE;
    private const int MftVendorAmd = 0x1002;
    private const int MftVendorIntel = 0x8086;
    private const uint ProgressiveInterlaceMode = 2;
    private static readonly Guid Nv12Format = new("3231564E-0000-0010-8000-00AA00389B71");
    private static readonly Lock MediaFoundationLock = new();
    private static int _mediaFoundationReferences;

    private readonly Direct3D11Renderer _renderer;
    private readonly IMFDXGIDeviceManager? _deviceManager;
    private readonly IMFSinkWriter? _writer;
    private readonly int _streamIndex;
    private readonly int _width;
    private readonly int _height;
    private readonly int _frameRateNumerator;
    private readonly int _frameRateDenominator;
    private readonly ID3D11Texture2D?[]? _ringTextures;
    private readonly Stack<int> _freeSlots = new();
    private readonly Queue<FrameJob> _queue = new();
    private readonly SemaphoreSlim _frameAvailable = new(0);
    private readonly Lock _gate = new();
    private readonly Lock _submitLock = new();
    private readonly Lock _lifecycleLock = new();
    private readonly Thread _worker;
    private readonly GpuVideoEncoderInfo _encoder;

    private long _submitTicks;
    private long _maxSubmitTicks;
    private long _encodeTicks;
    private long _maxEncodeTicks;
    private int _submittedFrames;
    private int _encodedFrames;
    private int _droppedFrames;
    private int _maxQueueDepth;
    private long _sampleIndex;
    private string? _failure;
    private bool _stopping;
    private bool _completed;
    private bool _disposed;
    private bool _resourcesDisposed;
    private bool _mediaFoundationAcquired;

    /// <summary>Initializes a GPU encoder over an offscreen Direct3D 11 renderer.</summary>
    /// <param name="outputPath">Destination video-only MP4 path.</param>
    /// <param name="width">Output width in pixels.</param>
    /// <param name="height">Output height in pixels.</param>
    /// <param name="frameRateNumerator">Frame-rate numerator.</param>
    /// <param name="frameRateDenominator">Frame-rate denominator.</param>
    /// <param name="bitrateBitsPerSecond">Target average bitrate in bits per second.</param>
    /// <param name="preferredVendor">Requested hardware encoder vendor, or Auto.</param>
    /// <param name="rendererSettings">
    /// Presentation settings applied by the offscreen renderer; the default is the accurate
    /// nearest-neighbor full-frame output matching the CPU oracle geometry.
    /// </param>
    /// <param name="logger">Optional logger; defaults to a no-op logger.</param>
    /// <exception cref="PlatformNotSupportedException">The platform is not Windows.</exception>
    /// <exception cref="ArgumentException">The path or frame rate is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or bitrate is invalid.</exception>
    /// <exception cref="InvalidOperationException">
    /// Direct3D 11 or a Media Foundation hardware H.264 encoder is unavailable.
    /// </exception>
    public Direct3D11GpuMp4Encoder(
        string outputPath,
        int width,
        int height,
        int frameRateNumerator,
        int frameRateDenominator,
        int bitrateBitsPerSecond,
        GpuEncoderVendor preferredVendor = GpuEncoderVendor.Auto,
        RendererSettings? rendererSettings = null,
        IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? NullAppLogger.Instance;
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "The GPU MP4 recorder requires Windows Direct3D 11 and Media Foundation.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 2);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(frameRateNumerator, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(frameRateDenominator, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(bitrateBitsPerSecond, 0);

        string fullOutput = Path.GetFullPath(outputPath);
        string? directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _width = width;
        _height = height;
        _frameRateNumerator = frameRateNumerator;
        _frameRateDenominator = frameRateDenominator;
        _renderer = new Direct3D11Renderer(log)
        {
            Settings = rendererSettings ?? CreateDefaultRendererSettings(),
            CaptureToFrame = false,
        };

        try
        {
            _renderer.Initialize(width, height);
            AcquireMediaFoundation();
            _mediaFoundationAcquired = true;
            int adapterVendorId = ReadAdapterVendorId(_renderer.Device);
            _encoder = SelectHardwareEncoder(
                adapterVendorId,
                preferredVendor,
                EnumerateHardwareH264Encoders(log));
            _deviceManager = MediaFactory.MFCreateDXGIDeviceManager();
            _deviceManager.ResetDevice(_renderer.Device).CheckError();

            using IMFAttributes attributes = MediaFactory.MFCreateAttributes(4);
            attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1);
            attributes.Set(SinkWriterAttributeKeys.D3DManager, _deviceManager);
            _writer = MediaFactory.MFCreateSinkWriterFromURL(fullOutput, null, attributes);

            using IMFMediaType outputType = MediaFactory.MFCreateMediaType();
            outputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            outputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264);
            outputType.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)bitrateBitsPerSecond);
            outputType.Set(MediaTypeAttributeKeys.InterlaceMode, ProgressiveInterlaceMode);
            MediaFactory.MFSetAttributeSize(outputType, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height);
            MediaFactory.MFSetAttributeRatio(
                outputType,
                MediaTypeAttributeKeys.FrameRate,
                (uint)frameRateNumerator,
                (uint)frameRateDenominator);
            MediaFactory.MFSetAttributeRatio(outputType, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1);
            _streamIndex = _writer.AddStream(outputType);

            using IMFMediaType inputType = MediaFactory.MFCreateMediaType();
            inputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            inputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
            inputType.Set(MediaTypeAttributeKeys.InterlaceMode, ProgressiveInterlaceMode);
            MediaFactory.MFSetAttributeSize(inputType, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height);
            MediaFactory.MFSetAttributeRatio(
                inputType,
                MediaTypeAttributeKeys.FrameRate,
                (uint)frameRateNumerator,
                (uint)frameRateDenominator);
            MediaFactory.MFSetAttributeRatio(inputType, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1);
            _writer.SetInputMediaType(_streamIndex, inputType, null);

            _ringTextures = new ID3D11Texture2D?[RingTextureCount];
            for (var i = 0; i < RingTextureCount; i++)
            {
                _ringTextures[i] = _renderer.Device.CreateTexture2D(new Texture2DDescription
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
                    MiscFlags = ResourceOptionFlags.None,
                });
            }

            for (var i = RingTextureCount - 1; i >= 0; i--)
            {
                _freeSlots.Push(i);
            }

            _writer.BeginWriting();
            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "5DO GPU Video Encoder",
            };
            _worker.Start();
        }
        catch (SharpGenException exception)
        {
            DisposeResources();
            throw new InvalidOperationException(
                "The Media Foundation GPU encoder could not start: " + exception.Message,
                exception);
        }
        catch
        {
            DisposeResources();
            throw;
        }
    }

    /// <summary>Gets the display name of the selected hardware encoder.</summary>
    public string EncoderName => _encoder.DisplayName;

    /// <summary>Gets the selected hardware encoder vendor.</summary>
    public GpuEncoderVendor Vendor => _encoder.Vendor;

    /// <summary>Gets the output width.</summary>
    public int Width => _width;

    /// <summary>Gets the output height.</summary>
    public int Height => _height;

    /// <summary>Gets the number of frames submitted to the encoder queue.</summary>
    public int SubmittedFrames => Volatile.Read(ref _submittedFrames);

    /// <summary>Gets the number of frames accepted by the hardware encoder.</summary>
    public int EncodedFrames => Volatile.Read(ref _encodedFrames);

    /// <summary>Gets the number of frames dropped because the queue was full.</summary>
    public int DroppedFrames => Volatile.Read(ref _droppedFrames);

    /// <summary>Gets the first encoder failure message, or <see langword="null"/>.</summary>
    public string? Failure => Volatile.Read(ref _failure);

    /// <summary>Gets a snapshot of the per-recording performance and drop counters.</summary>
    public GpuVideoEncoderStats Stats
    {
        get
        {
            int submitted = SubmittedFrames;
            int encoded = EncodedFrames;
            int dropped = DroppedFrames;
            double averageSubmit = submitted > 0
                ? Interlocked.Read(ref _submitTicks) * 1000.0 / Stopwatch.Frequency / submitted
                : 0;
            double maxSubmit = Interlocked.Read(ref _maxSubmitTicks) * 1000.0 / Stopwatch.Frequency;
            double averageEncode = encoded > 0
                ? Interlocked.Read(ref _encodeTicks) * 1000.0 / Stopwatch.Frequency / encoded
                : 0;
            double maxEncode = Interlocked.Read(ref _maxEncodeTicks) * 1000.0 / Stopwatch.Frequency;
            return new GpuVideoEncoderStats(
                submitted,
                encoded,
                dropped,
                Volatile.Read(ref _maxQueueDepth),
                averageSubmit,
                maxSubmit,
                averageEncode,
                maxEncode);
        }
    }

    /// <summary>
    /// Checks whether a hardware H.264 encoder can be selected for the active adapter.
    /// </summary>
    /// <param name="preferredVendor">The requested encoder vendor, or Auto.</param>
    /// <param name="error">A short reason when no encoder is available.</param>
    /// <param name="logger">Optional logger; defaults to a no-op logger.</param>
    /// <returns>The selected encoder information, or <see langword="null"/> when unavailable.</returns>
    public static GpuVideoEncoderInfo? Probe(
        GpuEncoderVendor preferredVendor,
        out string? error,
        IAppLogger? logger = null)
    {
        error = null;
        if (!OperatingSystem.IsWindows())
        {
            error = "The GPU recorder requires Windows Direct3D 11 and Media Foundation.";
            return null;
        }

        bool acquired = false;
        try
        {
            AcquireMediaFoundation();
            acquired = true;
            IReadOnlyList<GpuVideoEncoderInfo> encoders = EnumerateHardwareH264Encoders(logger);
            if (encoders.Count == 0)
            {
                error = "No Media Foundation hardware H.264 encoder is installed for the active Direct3D 11 adapter.";
                return null;
            }

            Result result = D3D11.D3D11CreateDevice(
                null,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
                [FeatureLevel.Level_11_0],
                out ID3D11Device device,
                out _,
                out ID3D11DeviceContext context);
            if (result.Failure)
            {
                error = "A Direct3D 11 hardware device with video support is unavailable.";
                return null;
            }

            using (device)
            using (context)
            {
                int adapterVendorId = ReadAdapterVendorId(device);
                return SelectHardwareEncoder(adapterVendorId, preferredVendor, encoders);
            }
        }
        catch (Exception exception) when (exception is SharpGenException or InvalidOperationException)
        {
            error = exception.Message;
            return null;
        }
        finally
        {
            if (acquired)
            {
                ReleaseMediaFoundation();
            }
        }
    }

    /// <summary>Enumerates registered Media Foundation hardware H.264 encoder MFTs.</summary>
    /// <param name="logger">Optional logger; defaults to a no-op logger.</param>
    /// <returns>The available encoders, in Media Foundation merit order.</returns>
    public static IReadOnlyList<GpuVideoEncoderInfo> EnumerateHardwareH264Encoders(IAppLogger? logger = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        var encoders = new List<GpuVideoEncoderInfo>();
        bool acquired = false;
        try
        {
            AcquireMediaFoundation();
            acquired = true;
            var input = new RegisterTypeInfo
            {
                GuidMajorType = MediaTypeGuids.Video,
                GuidSubtype = Nv12Format,
            };
            var output = new RegisterTypeInfo
            {
                GuidMajorType = MediaTypeGuids.Video,
                GuidSubtype = VideoFormatGuids.H264,
            };
            using IMFActivateCollection collection = MediaFactory.MFTEnumEx(
                TransformCategoryGuids.VideoEncoder,
                MftEnumHardwareFlags,
                input,
                output);
            foreach (IMFActivate activate in collection)
            {
                using (activate)
                {
                    string friendlyName;
                    try
                    {
                        friendlyName = activate.GetString(TransformAttributeKeys.MftFriendlyNameAttribute);
                    }
                    catch (SharpGenException)
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(friendlyName))
                    {
                        continue;
                    }

                    GpuEncoderVendor vendor = ClassifyVendor(friendlyName);
                    encoders.Add(new GpuVideoEncoderInfo(
                        friendlyName,
                        FormatDisplayName(friendlyName, vendor),
                        vendor));
                }
            }
        }
        catch (Exception exception) when (exception is SharpGenException or InvalidOperationException)
        {
            (logger ?? NullAppLogger.Instance).Debug("Media Foundation hardware H.264 encoder enumeration failed.", exception);
        }
        finally
        {
            if (acquired)
            {
                ReleaseMediaFoundation();
            }
        }

        return encoders;
    }

    /// <summary>Selects the hardware encoder for an adapter vendor and request.</summary>
    /// <param name="adapterVendorId">The DXGI adapter vendor ID.</param>
    /// <param name="preferredVendor">The requested encoder vendor, or Auto.</param>
    /// <param name="encoders">The available hardware H.264 encoders.</param>
    /// <returns>The selected encoder.</returns>
    /// <exception cref="InvalidOperationException">No matching hardware encoder is available.</exception>
    public static GpuVideoEncoderInfo SelectHardwareEncoder(
        int adapterVendorId,
        GpuEncoderVendor preferredVendor,
        IReadOnlyList<GpuVideoEncoderInfo> encoders)
    {
        ArgumentNullException.ThrowIfNull(encoders);
        GpuEncoderVendor adapterVendor = ClassifyAdapterVendor(adapterVendorId);
        if (preferredVendor != GpuEncoderVendor.Auto)
        {
            GpuVideoEncoderInfo? requested = null;
            foreach (GpuVideoEncoderInfo encoder in encoders)
            {
                if (encoder.Vendor == preferredVendor)
                {
                    requested = encoder;
                    break;
                }
            }

            if (requested is null)
            {
                throw new InvalidOperationException(
                    $"No Media Foundation {preferredVendor} hardware H.264 encoder is installed.");
            }

            if (adapterVendor != preferredVendor)
            {
                throw new InvalidOperationException(
                    $"The active Direct3D 11 adapter uses {FormatVendor(adapterVendor)}, "
                    + $"not the requested {FormatVendor(preferredVendor)} encoder.");
            }

            return requested;
        }

        GpuVideoEncoderInfo? preferred = null;
        foreach (GpuVideoEncoderInfo encoder in encoders)
        {
            if (encoder.Vendor == adapterVendor)
            {
                preferred = encoder;
                break;
            }
        }

        if (preferred is not null)
        {
            return preferred;
        }

        if (encoders.Count > 0)
        {
            return encoders[0];
        }

        throw new InvalidOperationException(
            "No Media Foundation hardware H.264 encoder is available for the active Direct3D 11 adapter.");
    }

    /// <summary>
    /// Renders a VDL frame on the GPU and queues the resulting output texture for encoding.
    /// </summary>
    /// <param name="frame">The presented VDL frame.</param>
    /// <exception cref="ObjectDisposedException">The encoder is disposed.</exception>
    public void Present(VdlFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_submitLock)
        {
            if (_completed)
            {
                return;
            }

            long start = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref _submittedFrames);
            if (Volatile.Read(ref _failure) is not null)
            {
                Interlocked.Increment(ref _droppedFrames);
                return;
            }

            try
            {
                _renderer.Present(frame);
            }
            catch (Exception exception) when (exception is SharpGenException
                or InvalidOperationException
                or ArgumentException)
            {
                Interlocked.Increment(ref _droppedFrames);
                Volatile.Write(ref _failure, "The GPU recording render failed: " + exception.Message);
                return;
            }

            int slot;
            lock (_gate)
            {
                if (_freeSlots.Count == 0)
                {
                    Interlocked.Increment(ref _droppedFrames);
                    return;
                }

                slot = _freeSlots.Pop();
                int depth = RingTextureCount - _freeSlots.Count;
                if (depth > _maxQueueDepth)
                {
                    Volatile.Write(ref _maxQueueDepth, depth);
                }
            }

            long sampleIndex = _sampleIndex;
            long sampleTime = ComputeSampleTime(sampleIndex);
            long sampleDuration = ComputeSampleTime(sampleIndex + 1) - sampleTime;
            try
            {
                _renderer.DeviceContext.CopyResource(_ringTextures![slot], _renderer.OutputTexture);
            }
            catch (Exception exception) when (exception is SharpGenException or InvalidOperationException)
            {
                lock (_gate)
                {
                    _freeSlots.Push(slot);
                }

                Interlocked.Increment(ref _droppedFrames);
                Volatile.Write(ref _failure, "The GPU recording copy failed: " + exception.Message);
                return;
            }

            _sampleIndex++;
            lock (_gate)
            {
                _queue.Enqueue(new FrameJob(slot, sampleTime, sampleDuration));
                _frameAvailable.Release();
            }

            long elapsed = Stopwatch.GetTimestamp() - start;
            Interlocked.Add(ref _submitTicks, elapsed);
            UpdateMaximum(ref _maxSubmitTicks, elapsed);
        }
    }

    /// <summary>Waits for the queue to drain and finalizes the video-only MP4.</summary>
    /// <exception cref="InvalidOperationException">
    /// The encoder failed or the worker did not finish in time.
    /// </exception>
    public void Complete()
    {
        lock (_lifecycleLock)
        {
            CompleteLocked();
        }
    }

    private void CompleteLocked()
    {
        lock (_submitLock)
        {
            if (_completed)
            {
                if (Volatile.Read(ref _failure) is { } repeatedFailure)
                {
                    throw new InvalidOperationException("The Media Foundation hardware encoder failed: " + repeatedFailure);
                }

                return;
            }

            // Block new Present calls before draining the worker and releasing the
            // renderer/ring resources those calls use.
            _completed = true;
        }

        lock (_gate)
        {
            _stopping = true;
            _frameAvailable.Release();
        }

        bool workerStopped = _worker.Join(ProcessTimeoutMilliseconds);
        if (!workerStopped)
        {
            Interlocked.CompareExchange(
                ref _failure,
                "The Media Foundation hardware encoder did not finish in time.",
                null);
        }

        string? failure = Volatile.Read(ref _failure);
        try
        {
            if (failure is null)
            {
                _writer!.Finalize();
            }
        }
        catch (SharpGenException exception)
        {
            failure = "The Media Foundation hardware encoder failed to finalize: " + exception.Message;
            Interlocked.CompareExchange(ref _failure, failure, null);
        }
        finally
        {
            if (workerStopped)
            {
                DisposeResources();
            }
        }

        if (failure is not null)
        {
            throw new InvalidOperationException("The Media Foundation hardware encoder failed: " + failure);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return;
            }

            if (!_completed)
            {
                try
                {
                    CompleteLocked();
                }
                catch (Exception exception) when (exception is InvalidOperationException
                    or SharpGenException
                    or IOException)
                {
                    Volatile.Write(ref _failure, exception.Message);
                    if (!_worker.IsAlive)
                    {
                        DisposeResources();
                    }
                }
            }
            else if (!_worker.IsAlive)
            {
                DisposeResources();
            }

            _disposed = true;
        }
    }

    private static RendererSettings CreateDefaultRendererSettings()
    {
        return new RendererSettings
        {
            Filter = VideoFilter.Accurate,
            Aspect = AspectMode.Stretch,
            IntegerScale = false,
            VoidAreaColor = 0xFF000000,
            VoidPattern = VoidPattern.Solid,
        };
    }

    private static int ReadAdapterVendorId(ID3D11Device device)
    {
        using IDXGIDevice dxgiDevice = device.QueryInterface<IDXGIDevice>();
        using IDXGIAdapter adapter = dxgiDevice.GetAdapter();
        return (int)adapter.Description.VendorId;
    }

    private static GpuEncoderVendor ClassifyAdapterVendor(int vendorId)
    {
        return vendorId switch
        {
            MftVendorNvidia => GpuEncoderVendor.Nvenc,
            MftVendorAmd => GpuEncoderVendor.Amf,
            MftVendorIntel => GpuEncoderVendor.Qsv,
            _ => GpuEncoderVendor.Other,
        };
    }

    private static GpuEncoderVendor ClassifyVendor(string friendlyName)
    {
        if (friendlyName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
            || friendlyName.Contains("NVENC", StringComparison.OrdinalIgnoreCase))
        {
            return GpuEncoderVendor.Nvenc;
        }

        if (friendlyName.Contains("AMD", StringComparison.OrdinalIgnoreCase)
            || friendlyName.Contains("AMF", StringComparison.OrdinalIgnoreCase))
        {
            return GpuEncoderVendor.Amf;
        }

        if (friendlyName.Contains("Intel", StringComparison.OrdinalIgnoreCase)
            || friendlyName.Contains("Quick Sync", StringComparison.OrdinalIgnoreCase)
            || friendlyName.Contains("QSV", StringComparison.OrdinalIgnoreCase))
        {
            return GpuEncoderVendor.Qsv;
        }

        return GpuEncoderVendor.Other;
    }

    private static string FormatDisplayName(string friendlyName, GpuEncoderVendor vendor)
    {
        string? vendorTag = vendor switch
        {
            GpuEncoderVendor.Nvenc => "NVENC",
            GpuEncoderVendor.Qsv => "QSV",
            GpuEncoderVendor.Amf => "AMF",
            _ => null,
        };
        return vendorTag is null ? friendlyName : $"{friendlyName} ({vendorTag})";
    }

    private static string FormatVendor(GpuEncoderVendor vendor)
    {
        return vendor switch
        {
            GpuEncoderVendor.Nvenc => "NVENC",
            GpuEncoderVendor.Qsv => "QSV",
            GpuEncoderVendor.Amf => "AMF",
            GpuEncoderVendor.Other => "an unknown hardware vendor",
            _ => "Auto",
        };
    }

    private static void AcquireMediaFoundation()
    {
        lock (MediaFoundationLock)
        {
            if (_mediaFoundationReferences == 0)
            {
                MediaFactory.MFStartup().CheckError();
            }

            _mediaFoundationReferences++;
        }
    }

    private static void ReleaseMediaFoundation()
    {
        lock (MediaFoundationLock)
        {
            if (_mediaFoundationReferences <= 0)
            {
                return;
            }

            _mediaFoundationReferences--;
            if (_mediaFoundationReferences == 0)
            {
                MediaFactory.MFShutdown().CheckError();
            }
        }
    }

    private long ComputeSampleTime(long frameIndex)
    {
        long scaled = checked(frameIndex * 10_000_000L * _frameRateDenominator);
        return scaled / _frameRateNumerator;
    }

    private void WorkerLoop()
    {
        while (true)
        {
            _frameAvailable.Wait();
            FrameJob? next = null;
            lock (_gate)
            {
                if (_queue.Count > 0)
                {
                    next = _queue.Dequeue();
                }
                else if (_stopping)
                {
                    return;
                }
            }

            if (next is null)
            {
                if (Volatile.Read(ref _stopping))
                {
                    return;
                }

                continue;
            }

            long start = Stopwatch.GetTimestamp();
            bool failed = false;
            try
            {
                WriteSample(next);
                long elapsed = Stopwatch.GetTimestamp() - start;
                Interlocked.Add(ref _encodeTicks, elapsed);
                UpdateMaximum(ref _maxEncodeTicks, elapsed);
                Interlocked.Increment(ref _encodedFrames);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Interlocked.CompareExchange(ref _failure, exception.Message, null);
                failed = true;
            }
            finally
            {
                lock (_gate)
                {
                    _freeSlots.Push(next.Slot);
                }
            }

            if (failed)
            {
                return;
            }
        }
    }

    private void WriteSample(FrameJob job)
    {
        using IMFSample sample = MediaFactory.MFCreateSample();
        using IMFMediaBuffer buffer = MediaFactory.MFCreateDXGISurfaceBuffer(
            typeof(ID3D11Texture2D).GUID,
            _ringTextures![job.Slot]!,
            0,
            false);
        buffer.CurrentLength = checked(_width * _height * 4);
        sample.AddBuffer(buffer);
        sample.SampleTime = job.SampleTime;
        sample.SampleDuration = job.SampleDuration;
        _writer!.WriteSample(_streamIndex, sample);
    }

    private static void UpdateMaximum(ref long location, long value)
    {
        long current = Interlocked.Read(ref location);
        while (value > current)
        {
            long previous = Interlocked.CompareExchange(ref location, value, current);
            if (previous == current)
            {
                return;
            }

            current = previous;
        }
    }

    private void DisposeResources()
    {
        if (_resourcesDisposed)
        {
            return;
        }

        _resourcesDisposed = true;
        lock (_gate)
        {
            _stopping = true;
            _frameAvailable.Release();
        }

        try
        {
            if (_ringTextures is not null)
            {
                foreach (ID3D11Texture2D? texture in _ringTextures)
                {
                    texture?.Dispose();
                }
            }

            _writer?.Dispose();
            _deviceManager?.Dispose();
            _renderer.Dispose();
        }
        finally
        {
            if (_mediaFoundationAcquired)
            {
                _mediaFoundationAcquired = false;
                ReleaseMediaFoundation();
            }

            _disposed = true;
        }
    }

    private sealed record FrameJob(int Slot, long SampleTime, long SampleDuration);
}
