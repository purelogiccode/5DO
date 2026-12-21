using System;

namespace FiveDo.M2;

/// <summary>
/// One completed M2 video frame in a raw pixel layout.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "Public raw-frame API consumed by the frontend and tests.")]
public sealed class M2RawFrame
{
    /// <summary>Initializes a new instance of the <see cref="M2RawFrame"/> class.</summary>
    /// <param name="width">Frame width in pixels.</param>
    /// <param name="height">Frame height in pixels.</param>
    /// <param name="stride">Bytes per row.</param>
    /// <param name="pixelFormat">Pixel layout of <paramref name="pixels"/>.</param>
    /// <param name="sequence">Monotonic frame sequence number.</param>
    /// <param name="pixels">Frame pixel storage.</param>
    /// <param name="crop">Optional visible rectangle; null means the full frame.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a dimension is not positive or the crop is invalid.</exception>
    /// <exception cref="ArgumentException">Thrown when the stride or pixel buffer is too small.</exception>
    public M2RawFrame(
        int width,
        int height,
        int stride,
        M2PixelFormat pixelFormat,
        long sequence,
        Memory<byte> pixels,
        M2FrameCrop? crop = null)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Frame width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Frame height must be positive.");
        }

        int bytesPerPixel = GetBytesPerPixel(pixelFormat);
        int minimumStride = checked(width * bytesPerPixel);
        if (stride < minimumStride)
        {
            throw new ArgumentException(
                FormattableString.Invariant(
                    $"Frame stride {stride} is smaller than the {minimumStride} bytes required for a {width}-pixel {pixelFormat} row."),
                nameof(stride));
        }

        int requiredBytes = checked(stride * height);
        if (pixels.Length < requiredBytes)
        {
            throw new ArgumentException(
                FormattableString.Invariant(
                    $"Frame pixel buffer has {pixels.Length} bytes; {requiredBytes} bytes are required for a {width}x{height} frame with stride {stride}."),
                nameof(pixels));
        }

        if (crop is { } cropValue)
        {
            ValidateCrop(cropValue, width, height);
        }

        Width = width;
        Height = height;
        Stride = stride;
        PixelFormat = pixelFormat;
        Sequence = sequence;
        Pixels = pixels;
        Crop = crop;
    }

    /// <summary>Gets the frame width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the frame height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the number of bytes per row.</summary>
    public int Stride { get; }

    /// <summary>Gets the pixel layout.</summary>
    public M2PixelFormat PixelFormat { get; }

    /// <summary>Gets the monotonic frame sequence number.</summary>
    public long Sequence { get; }

    /// <summary>Gets the frame pixel storage.</summary>
    public Memory<byte> Pixels { get; }

    /// <summary>Gets the optional visible rectangle, or null for the full frame.</summary>
    public M2FrameCrop? Crop { get; }

    /// <summary>Returns the number of bytes occupied by one pixel.</summary>
    /// <param name="pixelFormat">Pixel layout.</param>
    /// <returns>Bytes per pixel.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="pixelFormat"/> is not defined.</exception>
    public static int GetBytesPerPixel(M2PixelFormat pixelFormat) => pixelFormat switch
    {
        M2PixelFormat.Rgb555 => 2,
        M2PixelFormat.Rgb888 => 3,
        M2PixelFormat.Bgra8888 => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(pixelFormat), pixelFormat, "Unknown M2 pixel format."),
    };

    private static void ValidateCrop(M2FrameCrop crop, int width, int height)
    {
        long right = (long)crop.X + crop.Width;
        long bottom = (long)crop.Y + crop.Height;
        if (crop.X < 0 || crop.Y < 0 || crop.Width <= 0 || crop.Height <= 0 || right > width || bottom > height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(crop),
                crop,
                FormattableString.Invariant(
                    $"Crop ({crop.X},{crop.Y},{crop.Width},{crop.Height}) does not fit inside a {width}x{height} frame."));
        }
    }
}
