using System;
using System.IO;
using System.Text;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

public sealed class ScreenshotEncoderTests
{
    [Theory]
    [InlineData(ScreenshotFormat.Png, ".png")]
    [InlineData(ScreenshotFormat.Jpeg, ".jpg")]
    [InlineData(ScreenshotFormat.Webp, ".webp")]
    public void WriteBgra_WritesTheRequestedImageFormat(ScreenshotFormat format, string extension)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-encode-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "capture" + extension);
            var pixels = new byte[4];
            pixels[0] = 0x20;
            pixels[1] = 0x40;
            pixels[2] = 0x80;
            pixels[3] = 0xFF;

            ScreenshotEncoder.WriteBgra(pixels, 1, 1, path, format);

            Assert.True(File.Exists(path));
            byte[] bytes = File.ReadAllBytes(path);
            switch (format)
            {
                case ScreenshotFormat.Png:
                    Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);
                    break;
                case ScreenshotFormat.Jpeg:
                    Assert.Equal(new byte[] { 0xFF, 0xD8 }, bytes[..2]);
                    break;
                case ScreenshotFormat.Webp:
                    Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
                    Assert.Equal("WEBP", Encoding.ASCII.GetString(bytes, 8, 4));
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected format {format}.");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Write_WritesAFrameBuffer()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-encode-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "frame.png");
            var frame = new FrameBuffer(2, 2);
            frame.PixelSpan.Fill(0x7F);

            ScreenshotEncoder.Write(frame, path, ScreenshotFormat.Png);

            Assert.True(File.Exists(path));
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, File.ReadAllBytes(path)[..4]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void WriteBgra_RejectsAShortPixelBuffer()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-encode-{Guid.NewGuid():N}.png");

        Assert.Throws<ArgumentException>(
            () => ScreenshotEncoder.WriteBgra(new byte[4], 2, 2, path, ScreenshotFormat.Png));
        Assert.False(File.Exists(path));
    }
}
