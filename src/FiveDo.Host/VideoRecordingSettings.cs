using System;

namespace FiveDo.Host;

/// <summary>Capture and encoding backend used for MP4 video recording.</summary>
public enum VideoRecordingBackend
{
    /// <summary>
    /// The universal CPU frame path: <c>FrameAssembler</c> BGRA frames streamed to an
    /// external FFmpeg.
    /// </summary>
    Ffmpeg,

    /// <summary>
    /// Windows Direct3D 11 offscreen output submitted directly to a Media Foundation
    /// hardware H.264 encoder (NVENC/QSV/AMF), with automatic fallback to
    /// <see cref="Ffmpeg"/> when unavailable.
    /// </summary>
    Gpu,
}

/// <summary>Encoder used for MP4 video recording.</summary>
public enum VideoRecordingCodec
{
    /// <summary>Prefer the best available H.264 encoder, then MPEG-4.</summary>
    Auto,

    /// <summary>The bundled software H.264 encoder (<c>libx264</c>).</summary>
    LibX264,

    /// <summary>NVIDIA NVENC H.264 encoder (<c>h264_nvenc</c>).</summary>
    H264Nvenc,

    /// <summary>Intel Quick Sync H.264 encoder (<c>h264_qsv</c>).</summary>
    H264Qsv,

    /// <summary>AMD AMF H.264 encoder (<c>h264_amf</c>).</summary>
    H264Amf,

    /// <summary>Apple VideoToolbox H.264 encoder (<c>h264_videotoolbox</c>).</summary>
    H264Videotoolbox,

    /// <summary>FFmpeg's native MPEG-4 Part 2 encoder (<c>mpeg4</c>).</summary>
    Mpeg4,
}

/// <summary>Output size for MP4 video recording.</summary>
public enum VideoRecordingResolution
{
    /// <summary>Keep the source frame size.</summary>
    Native,

    /// <summary>Scale to 640 x 480 (4:3).</summary>
    Sd480,

    /// <summary>Scale to 960 x 720 (4:3).</summary>
    Hd720,

    /// <summary>Scale to 1440 x 1080 (4:3).</summary>
    Hd1080,
}

/// <summary>
/// Describes one MP4 recording request: quality preset, encoder, bitrate, output
/// resolution, and capture frame rate.
/// </summary>
/// <remarks>
/// A zero bitrate keeps the quality preset (constant quality for software encoders).
/// A zero frame rate records every presented frame at the emulated field rate. When a
/// lower frame rate is requested, frames are decimated after presentation; emulation,
/// audio, and save states keep their normal speed.
/// </remarks>
public sealed record VideoRecordingSettings
{
    /// <summary>The smallest supported MP4 bitrate; zero selects the quality preset.</summary>
    public const int MinBitrateKbps = 0;

    /// <summary>The largest supported MP4 bitrate in kilobits per second.</summary>
    public const int MaxBitrateKbps = 100_000;

    /// <summary>The value that records at the emulated field rate.</summary>
    public const int SourceFrameRate = 0;

    /// <summary>The largest supported capture frame rate.</summary>
    public const int MaxFrameRate = 60;

    /// <summary>Gets the encoder quality preset used when no bitrate is set.</summary>
    public VideoRecordingQuality Quality { get; init; } = VideoRecordingQuality.Medium;

    /// <summary>Gets the requested recording backend.</summary>
    public VideoRecordingBackend Backend { get; init; } = VideoRecordingBackend.Ffmpeg;

    /// <summary>Gets the requested encoder.</summary>
    public VideoRecordingCodec Codec { get; init; } = VideoRecordingCodec.Auto;

    /// <summary>Gets the average video bitrate in kb/s, or zero to use the quality preset.</summary>
    public int BitrateKbps { get; init; }

    /// <summary>Gets the requested output size.</summary>
    public VideoRecordingResolution Resolution { get; init; } = VideoRecordingResolution.Native;

    /// <summary>Gets the requested capture frame rate, or zero for the emulated field rate.</summary>
    public int FrameRate { get; init; }

    /// <summary>Gets the default recording settings (Medium, Auto, native size, source rate).</summary>
    public static VideoRecordingSettings Default { get; } = new();

    /// <summary>Gets the FFmpeg encoder name for a codec choice.</summary>
    /// <param name="codec">The codec choice.</param>
    /// <returns>The FFmpeg encoder name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The codec is not defined.</exception>
    public static string GetEncoderName(VideoRecordingCodec codec)
    {
        return codec switch
        {
            VideoRecordingCodec.LibX264 => "libx264",
            VideoRecordingCodec.H264Nvenc => "h264_nvenc",
            VideoRecordingCodec.H264Qsv => "h264_qsv",
            VideoRecordingCodec.H264Amf => "h264_amf",
            VideoRecordingCodec.H264Videotoolbox => "h264_videotoolbox",
            VideoRecordingCodec.Mpeg4 => "mpeg4",
            _ => throw new ArgumentOutOfRangeException(
                nameof(codec),
                codec,
                "The auto codec does not name a single encoder."),
        };
    }

    /// <summary>Gets the fixed output size for a non-native resolution.</summary>
    /// <param name="resolution">The requested resolution.</param>
    /// <returns>The width and height.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is not defined.</exception>
    public static (int Width, int Height) GetOutputSize(VideoRecordingResolution resolution)
    {
        return resolution switch
        {
            VideoRecordingResolution.Sd480 => (640, 480),
            VideoRecordingResolution.Hd720 => (960, 720),
            VideoRecordingResolution.Hd1080 => (1440, 1080),
            _ => throw new ArgumentOutOfRangeException(
                nameof(resolution),
                resolution,
                "The native resolution keeps the source frame size."),
        };
    }

    /// <summary>Gets the output frame rate after applying the capture limit.</summary>
    /// <param name="sourceFramesPerSecond">Emulated field rate.</param>
    /// <returns>The effective output rate.</returns>
    public double GetEffectiveFrameRate(double sourceFramesPerSecond)
    {
        if (FrameRate <= SourceFrameRate || FrameRate >= sourceFramesPerSecond)
        {
            return sourceFramesPerSecond;
        }

        return FrameRate;
    }

    /// <summary>Validates the settings before a recorder starts.</summary>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its supported range.</exception>
    public VideoRecordingSettings Validate()
    {
        if (BitrateKbps is < MinBitrateKbps or > MaxBitrateKbps)
        {
            throw new ArgumentOutOfRangeException(
                $"The bitrate must be between {MinBitrateKbps} and {MaxBitrateKbps} kb/s.");
        }

        if (FrameRate is < SourceFrameRate or > MaxFrameRate)
        {
            throw new ArgumentOutOfRangeException(
                $"The frame rate must be between {SourceFrameRate} (source) and {MaxFrameRate}.");
        }

        if (!Enum.IsDefined(Quality))
        {
            throw new InvalidOperationException("The quality preset is not defined.");
        }

        if (!Enum.IsDefined(Backend))
        {
            throw new InvalidOperationException("The recording backend is not defined.");
        }

        if (!Enum.IsDefined(Codec))
        {
            throw new InvalidOperationException("The codec is not defined.");
        }

        if (!Enum.IsDefined(Resolution))
        {
            throw new InvalidOperationException("The resolution is not defined.");
        }

        return this;
    }
}
