using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Host;
using SkiaSharp;

namespace FiveDo.Frontend.Avalonia;

/// <summary>Encodes captured frames as PNG, JPEG, or WebP screenshots.</summary>
internal static class ScreenshotEncoder
{
    private const int LossyQuality = 90;

    /// <summary>Writes a tightly packed 32-bit BGRA image.</summary>
    /// <param name="bgra">Pixels in BGRA order with no row padding.</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <param name="path">Destination path.</param>
    /// <param name="format">Image format.</param>
    public static void WriteBgra(
        ReadOnlySpan<byte> bgra,
        int width,
        int height,
        string path,
        ScreenshotFormat format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (bgra.Length < checked(width * height * 4))
        {
            throw new ArgumentException("The pixel buffer is smaller than the frame.", nameof(bgra));
        }

        if (format == ScreenshotFormat.Png)
        {
            PngDumper.WriteBgra(bgra, width, height, path);
            return;
        }

        Encode(bgra, width, height, checked(width * 4), bgraFirst: true, path, format);
    }

    /// <summary>Writes a frame buffer in the requested format.</summary>
    /// <param name="frame">Source frame.</param>
    /// <param name="path">Destination path.</param>
    /// <param name="format">Image format.</param>
    public static void Write(FrameBuffer frame, string path, ScreenshotFormat format)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (format == ScreenshotFormat.Png)
        {
            PngDumper.Write(frame, path);
            return;
        }

        Encode(
            frame.PixelSpan,
            frame.Width,
            frame.Height,
            frame.Stride,
            frame.Format == PixelFormat.Bgra8888,
            path,
            format);
    }

    private static void Encode(
        ReadOnlySpan<byte> pixels,
        int width,
        int height,
        int stride,
        bool bgraFirst,
        string path,
        ScreenshotFormat format)
    {
        if (stride < checked(width * 4))
        {
            throw new ArgumentException("The frame stride is smaller than its width.", nameof(stride));
        }

        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var bitmap = new SKBitmap(info);
        Span<byte> destination = bitmap.GetPixelSpan();
        for (var y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> sourceRow = pixels.Slice(y * stride, width * 4);
            Span<byte> targetRow = destination.Slice(y * width * 4, width * 4);
            sourceRow.CopyTo(targetRow);
            if (!bgraFirst)
            {
                for (var x = 0; x < targetRow.Length; x += 4)
                {
                    (targetRow[x], targetRow[x + 2]) = (targetRow[x + 2], targetRow[x]);
                }
            }

            // JPEG and WebP captures should stay opaque even if a readback left alpha at 0.
            for (var x = 3; x < targetRow.Length; x += 4)
            {
                targetRow[x] = 255;
            }
        }

        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData? data = image.Encode(
            format == ScreenshotFormat.Jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Webp,
            LossyQuality);
        if (data is null)
        {
            throw new InvalidOperationException($"The {format} screenshot could not be encoded.");
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using FileStream output = File.Create(path);
        data.SaveTo(output);
    }
}
