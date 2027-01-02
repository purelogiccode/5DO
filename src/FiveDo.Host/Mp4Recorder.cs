using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Video;
using FiveDo.Video.Direct3D;

namespace FiveDo.Host;

/// <summary>
/// Records presented frames and DSP audio to an H.264/AAC MP4 using an external FFmpeg.
/// </summary>
/// <remarks>
/// <para>
/// The recorder is an <see cref="IFrameSink"/> for video and exposes a
/// <see cref="WavAudioSink"/> through <see cref="AudioSink"/> for the host's audio tee.
/// Video is streamed to an FFmpeg encoder as raw BGRA frames; audio is written to a
/// temporary 44.1 kHz stereo WAV. On <see cref="Complete"/> the encoded video and WAV are
/// muxed into the requested MP4 with <c>-c:v copy</c> and AAC audio.
/// </para>
/// <para>
/// FFmpeg is not bundled. The recorder looks for <c>FIVEDO_FFMPEG</c>, then an
/// <c>ffmpeg</c>/<c>ffmpeg.exe</c> beside the apphost, then <c>PATH</c>. Encoder
/// selection reads the FFmpeg <c>-encoders</c> list: an explicit
/// <see cref="VideoRecordingSettings.Codec"/> must be available or the start throws
/// <see cref="RecordingCodecUnavailableException"/>, while <see cref="VideoRecordingCodec.Auto"/>
/// prefers <c>libx264</c>, then a platform H.264 encoder, then FFmpeg's native
/// <c>mpeg4</c>. The host owns the live audio sink; this class only records the samples
/// it receives.
/// </para>
/// </remarks>
public sealed class Mp4Recorder : IFrameSink, IDisposable
{
    private const int AudioBitrate = 192_000;
    private const int ProcessTimeoutMilliseconds = 120_000;
    private static readonly string[] EncoderPreference =
    [
        "libx264",
        "h264_nvenc",
        "h264_qsv",
        "h264_amf",
        "h264_videotoolbox",
    ];

    private readonly string _outputPath;
    private readonly string _ffmpegPath;
    private readonly string _tempDirectory;
    private readonly string _videoPath;
    private readonly string _audioPath;
    private readonly int _frameRateNumerator;
    private readonly int _frameRateDenominator;
    private readonly int _maxFrames;
    private readonly VideoRecordingSettings _settings;
    private readonly RendererSettings? _rendererSettings;
    private readonly double _sourceFramesPerSecond;
    private readonly bool _decimateFrames;
    private readonly WavAudioSink _audio;
    private readonly IAppLogger _logger;
    private bool _useGpu;
    private string? _fallbackReason;
    private string _encoder;
    private string? _gpuEncoderName;
    private Direct3D11GpuMp4Encoder? _gpuEncoder;
    private double _frameAccumulator;
    private readonly ConcurrentQueue<string> _videoErrors = new();
    private readonly ConcurrentQueue<string> _muxErrors = new();
    private Process? _videoProcess;
    private Stream? _videoInput;
    private FrameBuffer? _frameBuffer;
    private FrameBuffer? _scalingBuffer;
    private long _ffmpegFrameTicks;
    private long _maxFfmpegFrameTicks;
    private int _width;
    private int _height;
    private int _capturedFrames;
    private bool _completed;
    private bool _failed;

    private Mp4Recorder(
        string outputPath,
        string ffmpegPath,
        string tempDirectory,
        double sourceFramesPerSecond,
        int frameRateNumerator,
        int frameRateDenominator,
        int maxFrames,
        VideoRecordingSettings settings,
        string encoder,
        bool useGpu,
        string? fallbackReason,
        string? gpuEncoderName,
        RendererSettings? rendererSettings,
        IAppLogger? logger)
    {
        _outputPath = outputPath;
        _ffmpegPath = ffmpegPath;
        _tempDirectory = tempDirectory;
        _videoPath = Path.Combine(tempDirectory, "video.mp4");
        _audioPath = Path.Combine(tempDirectory, "audio.wav");
        _sourceFramesPerSecond = sourceFramesPerSecond;
        _useGpu = useGpu;
        _fallbackReason = fallbackReason;
        _gpuEncoderName = gpuEncoderName;
        _rendererSettings = rendererSettings;
        _logger = logger ?? NullAppLogger.Instance;
        _decimateFrames = settings.FrameRate > VideoRecordingSettings.SourceFrameRate
            && settings.FrameRate < sourceFramesPerSecond;
        if (_decimateFrames)
        {
            _frameRateNumerator = settings.FrameRate;
            _frameRateDenominator = 1;
            // Phase the accumulator so the first source frame is kept and subsequent
            // frames are decimated at the requested output rate.
            _frameAccumulator = sourceFramesPerSecond - settings.FrameRate;
        }
        else
        {
            _frameRateNumerator = frameRateNumerator;
            _frameRateDenominator = frameRateDenominator;
        }

        _maxFrames = maxFrames;
        _settings = settings;
        _encoder = encoder;
        long maxSamples = maxFrames > 0
            ? (long)Math.Ceiling(
                maxFrames
                * (double)EmulatorConstants.SoundClock
                * _frameRateDenominator
                / _frameRateNumerator)
            : 0;
        _audio = new WavAudioSink(_audioPath, maxSamples);
    }

    /// <summary>Gets the audio sink that the host must tee into the machine's audio path.</summary>
    public IAudioSink AudioSink => _audio;

    /// <summary>Gets the requested output path.</summary>
    public string OutputPath => _outputPath;

    /// <summary>Gets the effective recording backend after any fallback.</summary>
    public VideoRecordingBackend Backend => _useGpu && _fallbackReason is null
        ? VideoRecordingBackend.Gpu
        : VideoRecordingBackend.Ffmpeg;

    /// <summary>Gets why the requested GPU backend fell back to FFmpeg, or <see langword="null"/>.</summary>
    public string? FallbackReason => _fallbackReason;

    /// <summary>Gets the per-recording performance and drop measurements.</summary>
    public VideoRecordingStats Stats
    {
        get
        {
            if (_gpuEncoder is { } gpu)
            {
                GpuVideoEncoderStats stats = gpu.Stats;
                return new VideoRecordingStats(
                    stats.SubmittedFrames,
                    stats.EncodedFrames,
                    stats.DroppedFrames,
                    stats.MaxQueueDepth,
                    stats.AverageSubmitMilliseconds,
                    stats.MaxSubmitMilliseconds,
                    stats.AverageEncodeMilliseconds,
                    stats.MaxEncodeMilliseconds);
            }

            double average = _capturedFrames > 0
                ? _ffmpegFrameTicks * 1000.0 / Stopwatch.Frequency / _capturedFrames
                : 0;
            double max = _maxFfmpegFrameTicks * 1000.0 / Stopwatch.Frequency;
            return new VideoRecordingStats(
                _capturedFrames,
                _capturedFrames,
                0,
                0,
                average,
                max,
                0,
                0);
        }
    }

    /// <summary>Gets the number of video frames written.</summary>
    public int CapturedFrames => _gpuEncoder is null
        ? _capturedFrames
        : (_completed ? _gpuEncoder.EncodedFrames : _gpuEncoder.SubmittedFrames);

    /// <summary>Gets the video width, or zero before the first frame.</summary>
    public int Width => _gpuEncoder?.Width ?? _width;

    /// <summary>Gets the video height, or zero before the first frame.</summary>
    public int Height => _gpuEncoder?.Height ?? _height;

    /// <summary>Gets the first recorder failure, or <see langword="null"/> when none occurred.</summary>
    public string? Failure { get; private set; }

    /// <summary>Gets the effective recording settings.</summary>
    public VideoRecordingSettings Settings => _settings;

    /// <summary>
    /// Gets the effective video encoder name: the Media Foundation hardware encoder on the
    /// GPU backend, or the FFmpeg encoder on the CPU backend.
    /// </summary>
    public string Encoder => _gpuEncoder?.EncoderName ?? _gpuEncoderName ?? _encoder;

    /// <summary>Gets the effective video frame rate.</summary>
    public double EffectiveFramesPerSecond => _frameRateNumerator / (double)_frameRateDenominator;

    /// <summary>Gets a short description of the effective encoder, bitrate, size, and rate.</summary>
    /// <returns>A human-readable settings summary.</returns>
    public string DescribeSettings()
    {
        string bitrate = _settings.BitrateKbps > 0
            ? _settings.BitrateKbps.ToString(CultureInfo.InvariantCulture) + " kb/s"
            : _settings.Quality + " preset";
        string size = "native size";
        if (_settings.Resolution != VideoRecordingResolution.Native)
        {
            (int width, int height) = VideoRecordingSettings.GetOutputSize(_settings.Resolution);
            size = string.Create(CultureInfo.InvariantCulture, $"{width}x{height}");
        }

        string encoder = Backend == VideoRecordingBackend.Gpu
            ? "GPU " + Encoder
            : Encoder;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{encoder}, {bitrate}, {size}, {EffectiveFramesPerSecond:0.##} fps");
    }

    /// <summary>Gets a short description of the per-frame performance and drop counters.</summary>
    /// <returns>A human-readable statistics summary.</returns>
    public string DescribeStats()
    {
        VideoRecordingStats stats = Stats;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"dropped {stats.DroppedFrames}, max queue {stats.MaxQueueDepth}, "
            + $"submit avg {stats.AverageSubmitMilliseconds:0.###} ms max {stats.MaxSubmitMilliseconds:0.###} ms, "
            + $"encode avg {stats.AverageEncodeMilliseconds:0.###} ms max {stats.MaxEncodeMilliseconds:0.###} ms");
    }

    /// <summary>
    /// Finds an FFmpeg executable without starting a process.
    /// </summary>
    /// <returns>The full path, or <see langword="null"/> when FFmpeg is not available.</returns>
    public static string? FindFfmpeg()
    {
        return FfmpegProvisioner.FindUsable();
    }

    /// <summary>
    /// Starts an MP4 recording with a quality preset and the default encoder, bitrate,
    /// resolution, and frame rate.
    /// </summary>
    /// <param name="outputPath">Destination <c>.mp4</c> path.</param>
    /// <param name="sourceFramesPerSecond">Emulated frame rate, used for validation.</param>
    /// <param name="frameRateNumerator">Exact frame-rate numerator (for example 60000).</param>
    /// <param name="frameRateDenominator">Exact frame-rate denominator (for example 1001).</param>
    /// <param name="maxFrames">Maximum frames to capture, or zero for unlimited.</param>
    /// <param name="quality">Encoder quality preset.</param>
    /// <param name="ffmpegPath">Optional explicit FFmpeg path; otherwise auto-detected.</param>
    /// <param name="logger">Optional logger for GPU encoder diagnostics.</param>
    /// <returns>A recorder ready to receive frames and audio.</returns>
    /// <exception cref="ArgumentException">The output path is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A frame rate or frame limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">FFmpeg is not available.</exception>
    public static Mp4Recorder Start(
        string outputPath,
        double sourceFramesPerSecond,
        int frameRateNumerator,
        int frameRateDenominator,
        int maxFrames = 0,
        VideoRecordingQuality quality = VideoRecordingQuality.Medium,
        string? ffmpegPath = null,
        IAppLogger? logger = null)
    {
        return Start(
            outputPath,
            sourceFramesPerSecond,
            frameRateNumerator,
            frameRateDenominator,
            maxFrames,
            new VideoRecordingSettings { Quality = quality },
            ffmpegPath,
            logger: logger);
    }

    /// <summary>
    /// Starts an MP4 recording with explicit encoder, bitrate, resolution, and frame-rate
    /// settings.
    /// </summary>
    /// <param name="outputPath">Destination <c>.mp4</c> path.</param>
    /// <param name="sourceFramesPerSecond">Emulated frame rate.</param>
    /// <param name="frameRateNumerator">Exact frame-rate numerator (for example 60000).</param>
    /// <param name="frameRateDenominator">Exact frame-rate denominator (for example 1001).</param>
    /// <param name="maxFrames">Maximum frames to capture, or zero for unlimited.</param>
    /// <param name="settings">Encoder, bitrate, resolution, and frame-rate settings.</param>
    /// <param name="ffmpegPath">Optional explicit FFmpeg path; otherwise auto-detected.</param>
    /// <param name="rendererSettings">
    /// Optional presentation settings for the GPU backend's offscreen Direct3D 11 renderer;
    /// the default is the accurate full-frame nearest output.
    /// </param>
    /// <param name="logger">Optional logger for GPU encoder diagnostics.</param>
    /// <returns>A recorder ready to receive frames and audio.</returns>
    /// <exception cref="ArgumentException">The output path is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A setting is invalid.</exception>
    /// <exception cref="RecordingCodecUnavailableException">
    /// The installed FFmpeg does not provide the requested encoder.
    /// </exception>
    /// <exception cref="InvalidOperationException">FFmpeg is not available.</exception>
    public static Mp4Recorder Start(
        string outputPath,
        double sourceFramesPerSecond,
        int frameRateNumerator,
        int frameRateDenominator,
        int maxFrames,
        VideoRecordingSettings settings,
        string? ffmpegPath = null,
        RendererSettings? rendererSettings = null,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sourceFramesPerSecond, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(frameRateNumerator, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(frameRateDenominator, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(maxFrames);
        settings.Validate();

        var ffmpeg = ffmpegPath ?? FindFfmpeg();
        if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
        {
            throw new InvalidOperationException(
                "FFmpeg was not found. Install it from Configuration > Install FFmpeg, "
                + "run '5do ffmpeg install', place ffmpeg beside 5DO, or set FIVEDO_FFMPEG to its executable path.");
        }

        bool useGpu = false;
        string? fallbackReason = null;
        string? gpuEncoderName = null;
        if (settings.Backend == VideoRecordingBackend.Gpu)
        {
            GpuEncoderVendor? preferredVendor = ToGpuVendor(settings.Codec);
            if (preferredVendor is null)
            {
                fallbackReason =
                    $"The GPU recorder uses hardware H.264 (NVENC/QSV/AMF) only; {settings.Codec} requires the FFmpeg backend.";
            }
            else
            {
                GpuVideoEncoderInfo? probe = Direct3D11GpuMp4Encoder.Probe(preferredVendor.Value, out string? probeError, logger);
                if (probe is null)
                {
                    fallbackReason = probeError
                        ?? "No Media Foundation hardware H.264 encoder is available.";
                }
                else
                {
                    useGpu = true;
                    gpuEncoderName = probe.DisplayName;
                }
            }
        }

        string encoder = useGpu
            ? "Media Foundation"
            : SelectEncoder(
                RunFfmpegCapture(ffmpeg, ["-hide_banner", "-encoders"]),
                settings.Codec);
        var fullOutput = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "5do-mp4-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            return new Mp4Recorder(
                fullOutput,
                Path.GetFullPath(ffmpeg),
                tempDirectory,
                sourceFramesPerSecond,
                frameRateNumerator,
                frameRateDenominator,
                maxFrames,
                settings,
                encoder,
                useGpu,
                fallbackReason,
                gpuEncoderName,
                rendererSettings,
                logger);
        }
        catch
        {
            try
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }

            throw;
        }
    }

    /// <inheritdoc />
    public void OnFrameTrigger()
    {
    }

    /// <inheritdoc />
    public void OnFrame(VdlFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_completed || _failed || (_maxFrames > 0 && CapturedFrames >= _maxFrames))
        {
            return;
        }

        if (_decimateFrames
            && !AdvanceDecimation(ref _frameAccumulator, _sourceFramesPerSecond, _settings.FrameRate))
        {
            return;
        }

        if (_useGpu && _gpuEncoder is null && !TryStartGpuEncoder(frame))
        {
            if (_failed)
            {
                return;
            }
        }

        if (_gpuEncoder is { } gpuEncoder)
        {
            try
            {
                gpuEncoder.Present(frame);
                if (gpuEncoder.Failure is { } gpuFailure)
                {
                    _failed = true;
                    Failure = "The Media Foundation hardware encoder failed: " + gpuFailure;
                }
            }
            catch (Exception exception) when (exception is IOException
                or InvalidOperationException
                or ArgumentException)
            {
                _failed = true;
                Failure = "The GPU recorder failed: " + exception.Message;
            }

            return;
        }

        long frameStart = Stopwatch.GetTimestamp();
        if (_videoProcess is null && !StartVideo(frame))
        {
            return;
        }

        var width = Math.Max(1, frame.SourceWidth);
        var height = Math.Max(1, frame.SourceHeight);
        FrameBuffer destination = _frameBuffer!;
        if (width == _width && height == _height)
        {
            FrameAssembler.Assemble(frame, destination, width, height);
        }
        else
        {
            if (_scalingBuffer is null
                || _scalingBuffer.Width != width
                || _scalingBuffer.Height != height)
            {
                _scalingBuffer = new FrameBuffer(width, height);
            }

            FrameAssembler.Assemble(frame, _scalingBuffer, width, height);
            ScaleNearest(_scalingBuffer, destination);
        }

        try
        {
            _videoInput!.Write(destination.PixelSpan);
            _capturedFrames++;
            long elapsed = Stopwatch.GetTimestamp() - frameStart;
            _ffmpegFrameTicks += elapsed;
            if (elapsed > _maxFfmpegFrameTicks)
            {
                _maxFfmpegFrameTicks = elapsed;
            }
        }
        catch (IOException exception)
        {
            _failed = true;
            Failure = "The FFmpeg video encoder stopped accepting frames: " + exception.Message;
        }
    }

    /// <summary>Advances the frame-rate decimation accumulator and reports whether to keep a frame.</summary>
    internal static bool AdvanceDecimation(ref double accumulator, double sourceFramesPerSecond, int targetFramesPerSecond)
    {
        accumulator += targetFramesPerSecond;
        if (accumulator + 1e-9 < sourceFramesPerSecond)
        {
            return false;
        }

        accumulator -= sourceFramesPerSecond;
        return true;
    }

    private bool TryStartGpuEncoder(VdlFrame frame)
    {
        int width;
        int height;
        if (_settings.Resolution == VideoRecordingResolution.Native)
        {
            width = Math.Max(2, frame.SourceWidth & ~1);
            height = Math.Max(2, frame.SourceHeight & ~1);
        }
        else
        {
            (width, height) = VideoRecordingSettings.GetOutputSize(_settings.Resolution);
        }

        GpuEncoderVendor vendor = ToGpuVendor(_settings.Codec) ?? GpuEncoderVendor.Auto;
        int bitrate = _settings.BitrateKbps > 0
            ? checked(_settings.BitrateKbps * 1000)
            : _settings.Quality switch
            {
                VideoRecordingQuality.Low => 2_000_000,
                VideoRecordingQuality.High => 8_000_000,
                _ => 4_000_000,
            };
        try
        {
            _gpuEncoder = new Direct3D11GpuMp4Encoder(
                _videoPath,
                width,
                height,
                _frameRateNumerator,
                _frameRateDenominator,
                bitrate,
                vendor,
                _rendererSettings,
                _logger);
            _width = width;
            _height = height;
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException
            or PlatformNotSupportedException)
        {
            _useGpu = false;
            _gpuEncoderName = null;
            _fallbackReason = "The GPU recorder could not start: " + exception.Message;
            try
            {
                _encoder = SelectEncoder(
                    RunFfmpegCapture(_ffmpegPath, ["-hide_banner", "-encoders"]),
                    _settings.Codec);
            }
            catch (Exception encoderException) when (encoderException is InvalidOperationException)
            {
                _failed = true;
                Failure = encoderException.Message;
            }

            return false;
        }
    }

    internal static GpuEncoderVendor? ToGpuVendor(VideoRecordingCodec codec)
    {
        return codec switch
        {
            VideoRecordingCodec.Auto => GpuEncoderVendor.Auto,
            VideoRecordingCodec.H264Nvenc => GpuEncoderVendor.Nvenc,
            VideoRecordingCodec.H264Qsv => GpuEncoderVendor.Qsv,
            VideoRecordingCodec.H264Amf => GpuEncoderVendor.Amf,
            _ => null,
        };
    }

    /// <summary>Finalizes the video, audio, and MP4 mux. Safe to call twice.</summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no frames were captured or FFmpeg fails.
    /// </exception>
    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        try
        {
            CompleteCore();
        }
        catch (InvalidOperationException exception)
        {
            Failure ??= exception.Message;
            throw;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception
            or ArgumentException
            or NotSupportedException)
        {
            Failure ??= exception.Message;
            throw new InvalidOperationException(
                "The MP4 recording could not be finalized: " + exception.Message,
                exception);
        }
        finally
        {
            try
            {
                _audio.Dispose();
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ObjectDisposedException)
            {
                Failure ??= exception.Message;
            }

            Cleanup();
        }
    }

    private void CompleteCore()
    {
        if (_gpuEncoder is not null)
        {
            try
            {
                _gpuEncoder.Complete();
                if (_gpuEncoder.EncodedFrames == 0)
                {
                    throw new InvalidOperationException(
                        Failure ?? "No video frames were captured.");
                }

                _audio.Dispose();
                Mux();
            }
            finally
            {
                _gpuEncoder.Dispose();
            }

            return;
        }

        if (_videoProcess is null || _capturedFrames == 0)
        {
            throw new InvalidOperationException(
                Failure ?? "No video frames were captured.");
        }

        CloseVideoEncoder();
        _audio.Dispose();
        Mux();
    }

    /// <summary>Finalizes the recording on a worker thread.</summary>
    /// <param name="cancellationToken">Cancels the wait for the final mux.</param>
    /// <returns>A task that completes when the MP4 is written.</returns>
    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        Task completion = Task.Run(Complete, CancellationToken.None);
        try
        {
            await completion.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _ = completion.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_completed)
        {
            try
            {
                Complete();
            }
            catch (Exception exception) when (exception is IOException
                or InvalidOperationException
                or System.ComponentModel.Win32Exception)
            {
                Failure ??= exception.Message;
                KillVideoProcess();
                _gpuEncoder?.Dispose();
                _audio.Dispose();
                Cleanup();
            }
        }

        _audio.Dispose();
    }

    private bool StartVideo(VdlFrame frame)
    {
        if (_settings.Resolution == VideoRecordingResolution.Native)
        {
            _width = Math.Max(2, frame.SourceWidth & ~1);
            _height = Math.Max(2, frame.SourceHeight & ~1);
        }
        else
        {
            (_width, _height) = VideoRecordingSettings.GetOutputSize(_settings.Resolution);
        }

        _frameBuffer = new FrameBuffer(_width, _height);
        var startInfo = new ProcessStartInfo
        {
            FileName = _ffmpegPath,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        try
        {
            AddArguments(startInfo, "-hide_banner", "-loglevel", "error", "-y");
            AddArguments(
                startInfo,
                "-f", "rawvideo",
                "-pixel_format", "bgra",
                "-video_size", string.Create(CultureInfo.InvariantCulture, $"{_width}x{_height}"),
                "-framerate", string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_frameRateNumerator}/{_frameRateDenominator}"),
                "-i", "pipe:0",
                "-an",
                "-c:v", _encoder);
            AddQualityArguments(startInfo, _settings, _encoder);
            AddArguments(startInfo, "-pix_fmt", "yuv420p", _videoPath);

            var process = new Process { StartInfo = startInfo };
            process.ErrorDataReceived += (sender, args) =>
            {
                if (!string.IsNullOrEmpty(args.Data))
                {
                    _videoErrors.Enqueue(args.Data);
                    while (_videoErrors.Count > 32)
                    {
                        _videoErrors.TryDequeue(out _);
                    }
                }
            };
            if (!process.Start())
            {
                throw new InvalidOperationException("FFmpeg did not start.");
            }

            process.BeginErrorReadLine();
            _videoProcess = process;
            _videoInput = process.StandardInput.BaseStream;
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            _failed = true;
            Failure = "Could not start the FFmpeg video encoder: " + exception.Message;
            return false;
        }
    }

    private void CloseVideoEncoder()
    {
        try
        {
            _videoInput?.Dispose();
        }
        catch (IOException)
        {
            // FFmpeg may have already closed the pipe after a failure.
        }

        var process = _videoProcess;
        if (process is null)
        {
            return;
        }

        if (!process.WaitForExit(ProcessTimeoutMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(10_000);
            throw new InvalidOperationException("The FFmpeg video encoder did not finish in time.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                "The FFmpeg video encoder failed: " + LastError(_videoErrors));
        }
    }

    private void Mux()
    {
        var audioBytes = _audio.DataBytes;
        string directory = Path.GetDirectoryName(_outputPath) ?? string.Empty;
        string tempOutput = Path.Combine(
            directory,
            Path.GetFileNameWithoutExtension(_outputPath)
            + "." + Guid.NewGuid().ToString("N") + ".mp4");
        var startInfo = new ProcessStartInfo
        {
            FileName = _ffmpegPath,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        AddArguments(startInfo, "-hide_banner", "-loglevel", "error", "-y", "-nostdin", "-i", _videoPath);
        if (audioBytes > 0)
        {
            AddArguments(startInfo, "-i", _audioPath, "-map", "0:v:0", "-map", "1:a:0");
        }
        else
        {
            AddArguments(startInfo, "-map", "0:v:0");
        }

        AddArguments(startInfo, "-c:v", "copy", "-aspect", "4:3");
        if (audioBytes > 0)
        {
            AddArguments(
                startInfo,
                "-c:a", "aac",
                "-b:a", AudioBitrate.ToString(CultureInfo.InvariantCulture),
                "-shortest");
        }

        AddArguments(startInfo, "-movflags", "+faststart", tempOutput);
        try
        {
            RunMux(startInfo);
            File.Move(tempOutput, _outputPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempOutput))
                {
                    File.Delete(tempOutput);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            throw;
        }
    }

    private void RunMux(ProcessStartInfo startInfo)
    {
        using var process = new Process();
        process.StartInfo = startInfo;
        process.ErrorDataReceived += (sender, args) =>
        {
            if (!string.IsNullOrEmpty(args.Data))
            {
                _muxErrors.Enqueue(args.Data);
                while (_muxErrors.Count > 32)
                {
                    _muxErrors.TryDequeue(out _);
                }
            }
        };
        if (!process.Start())
        {
            throw new InvalidOperationException("FFmpeg did not start for the MP4 mux.");
        }

        process.BeginErrorReadLine();
        if (!process.WaitForExit(ProcessTimeoutMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(10_000);
            throw new InvalidOperationException("The FFmpeg MP4 mux did not finish in time.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                "The FFmpeg MP4 mux failed: " + LastError(_muxErrors));
        }
    }

    internal static string SelectEncoder(string encoderList, VideoRecordingCodec codec)
    {
        if (codec == VideoRecordingCodec.Auto)
        {
            foreach (var encoder in EncoderPreference)
            {
                if (HasEncoder(encoderList, encoder))
                {
                    return encoder;
                }
            }

            return "mpeg4";
        }

        string requested = VideoRecordingSettings.GetEncoderName(codec);
        if (!HasEncoder(encoderList, requested))
        {
            throw new RecordingCodecUnavailableException(
                codec,
                $"The installed FFmpeg does not provide the '{requested}' encoder. "
                + "Choose Auto, install an FFmpeg build with that encoder, or select another codec.");
        }

        return requested;
    }

    private static bool HasEncoder(string encoderList, string encoder)
    {
        foreach (string line in encoderList.Split('\n'))
        {
            string trimmed = line.Trim();
            int flagsEnd = trimmed.IndexOf(' ', StringComparison.Ordinal);
            if (flagsEnd < 0)
            {
                continue;
            }

            string remainder = trimmed[(flagsEnd + 1)..].TrimStart();
            int nameEnd = remainder.IndexOf(' ', StringComparison.Ordinal);
            string name = nameEnd < 0 ? remainder : remainder[..nameEnd];
            if (string.Equals(name, encoder, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string RunFfmpegCapture(string ffmpeg, IReadOnlyList<string> arguments)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = ffmpeg,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        process.StartInfo.ArgumentList.Add("-nostdin");
        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        if (!process.Start())
        {
            return string.Empty;
        }

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(10_000))
        {
            try
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5_000);
            }
            catch (Exception exception) when (exception is InvalidOperationException
                or System.ComponentModel.Win32Exception)
            {
            }

            return string.Empty;
        }

        Task.WaitAll(outputTask, errorTask);
        return outputTask.Result + errorTask.Result;
    }

    internal static void AddQualityArguments(
        ProcessStartInfo startInfo,
        VideoRecordingSettings settings,
        string encoder)
    {
        if (settings.BitrateKbps > 0)
        {
            string bitrate = settings.BitrateKbps.ToString(CultureInfo.InvariantCulture) + "k";
            switch (encoder)
            {
                case "libx264":
                    AddArguments(
                        startInfo,
                        "-preset", "veryfast",
                        "-b:v", bitrate,
                        "-maxrate", bitrate,
                        "-bufsize", (settings.BitrateKbps * 2).ToString(CultureInfo.InvariantCulture) + "k");
                    break;
                case "h264_nvenc":
                    AddArguments(startInfo, "-preset", "p4", "-b:v", bitrate);
                    break;
                case "h264_amf":
                    AddArguments(startInfo, "-quality", "balanced", "-b:v", bitrate);
                    break;
                default:
                    AddArguments(startInfo, "-b:v", bitrate);
                    break;
            }

            return;
        }

        var crf = settings.Quality switch
        {
            VideoRecordingQuality.Low => 30,
            VideoRecordingQuality.High => 18,
            _ => 23,
        };
        var value = crf.ToString(CultureInfo.InvariantCulture);
        switch (encoder)
        {
            case "libx264":
                AddArguments(startInfo, "-preset", "veryfast", "-crf", value);
                break;
            case "h264_nvenc":
                AddArguments(startInfo, "-preset", "p4", "-cq", value, "-b:v", "0");
                break;
            case "h264_qsv":
                AddArguments(startInfo, "-global_quality", value);
                break;
            case "h264_amf":
                AddArguments(startInfo, "-quality", "balanced", "-qp_i", value, "-qp_p", value);
                break;
            case "h264_videotoolbox":
                AddArguments(
                    startInfo,
                    "-b:v",
                    settings.Quality switch
                    {
                        VideoRecordingQuality.Low => "4M",
                        VideoRecordingQuality.High => "16M",
                        _ => "8M",
                    });
                break;
            default:
                AddArguments(
                    startInfo,
                    "-q:v",
                    settings.Quality switch
                    {
                        VideoRecordingQuality.Low => "6",
                        VideoRecordingQuality.High => "2",
                        _ => "3",
                    });
                break;
        }
    }

    private static void AddArguments(ProcessStartInfo startInfo, params string[] arguments)
    {
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
    }

    private static string LastError(ConcurrentQueue<string> errors)
    {
        var lines = errors.ToArray();
        var text = string.Join(Environment.NewLine, lines).Trim();
        if (text.Length <= 800)
        {
            return text.Length == 0 ? "unknown error" : text;
        }

        return text[^800..];
    }

    private void KillVideoProcess()
    {
        var process = _videoProcess;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(10_000);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
        finally
        {
            process.Dispose();
            _videoProcess = null;
            _videoInput = null;
        }
    }

    private void Cleanup()
    {
        _audio.Dispose();
        _videoInput?.Dispose();
        _videoInput = null;
        _videoProcess?.Dispose();
        _videoProcess = null;
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void ScaleNearest(FrameBuffer source, FrameBuffer destination)
    {
        ReadOnlySpan<byte> sourcePixels = source.PixelSpan;
        Span<byte> destinationPixels = destination.PixelSpan;
        for (var y = 0; y < destination.Height; y++)
        {
            var sourceY = Math.Min(source.Height - 1, y * source.Height / destination.Height);
            var sourceRow = sourceY * source.Stride;
            var destinationRow = y * destination.Stride;
            for (var x = 0; x < destination.Width; x++)
            {
                var sourceX = Math.Min(source.Width - 1, x * source.Width / destination.Width);
                sourcePixels.Slice(sourceRow + (sourceX * 4), 4)
                    .CopyTo(destinationPixels[(destinationRow + (x * 4))..]);
            }
        }
    }
}
