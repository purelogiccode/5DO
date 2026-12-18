using System;
using System.IO;
using System.Text;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Video.Direct3D;

namespace FiveDo.Tests.Host;

public sealed class GpuMp4RecorderTests
{
    [Fact]
    public void SelectHardwareEncoder_PrefersAdapterVendorAndRejectsMismatches()
    {
        GpuVideoEncoderInfo[] encoders =
        [
            new("NVIDIA H.264 Encoder MFT", "NVIDIA H.264 Encoder MFT (NVENC)", GpuEncoderVendor.Nvenc),
            new("AMDh264Encoder", "AMDh264Encoder (AMF)", GpuEncoderVendor.Amf),
        ];

        Assert.Equal(
            GpuEncoderVendor.Nvenc,
            Direct3D11GpuMp4Encoder.SelectHardwareEncoder(0x10DE, GpuEncoderVendor.Auto, encoders).Vendor);
        Assert.Equal(
            GpuEncoderVendor.Amf,
            Direct3D11GpuMp4Encoder.SelectHardwareEncoder(0x1002, GpuEncoderVendor.Auto, encoders).Vendor);
        Assert.Equal(
            GpuEncoderVendor.Amf,
            Direct3D11GpuMp4Encoder.SelectHardwareEncoder(0x1002, GpuEncoderVendor.Amf, encoders).Vendor);
        Assert.Equal("NVIDIA H.264 Encoder MFT", encoders[0].FriendlyName);

        Assert.Throws<InvalidOperationException>(
            () => Direct3D11GpuMp4Encoder.SelectHardwareEncoder(0x10DE, GpuEncoderVendor.Amf, encoders));
        Assert.Throws<InvalidOperationException>(
            () => Direct3D11GpuMp4Encoder.SelectHardwareEncoder(0x10DE, GpuEncoderVendor.Qsv, encoders));
        Assert.Throws<InvalidOperationException>(
            () => Direct3D11GpuMp4Encoder.SelectHardwareEncoder(0x10DE, GpuEncoderVendor.Auto, []));
    }

    [Fact]
    public void VideoRecordingSettings_ValidatesTheBackend()
    {
        var settings = new VideoRecordingSettings { Backend = VideoRecordingBackend.Gpu };
        Assert.Same(settings, settings.Validate());

        Assert.Throws<InvalidOperationException>(
            () => new VideoRecordingSettings { Backend = (VideoRecordingBackend)999 }.Validate());
    }

    [Fact]
    public void GpuEncoder_RecordsVideoOnlyMp4FromD3D11Textures()
    {
        if (!OperatingSystem.IsWindows()
            || Direct3D11GpuMp4Encoder.EnumerateHardwareH264Encoders().Count == 0)
        {
            return;
        }

        var path = Path.Combine(
            Path.GetTempPath(),
            "5do-gpu-encoder-test-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            using var encoder = new Direct3D11GpuMp4Encoder(path, 320, 240, 60, 1, 4_000_000);
            Assert.True(encoder.Vendor is GpuEncoderVendor.Nvenc
                or GpuEncoderVendor.Qsv
                or GpuEncoderVendor.Amf
                or GpuEncoderVendor.Other);
            Assert.False(string.IsNullOrWhiteSpace(encoder.EncoderName));
            VdlFrame frame = MakeFrame(320, 240);
            for (var i = 0; i < 12; i++)
            {
                encoder.Present(frame);
            }

            encoder.Complete();
            Assert.True(File.Exists(path));
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 1_000);
            Assert.Equal("ftyp", Encoding.ASCII.GetString(bytes, 4, 4));
            GpuVideoEncoderStats stats = encoder.Stats;
            Assert.Equal(12, stats.SubmittedFrames);
            Assert.Equal(12, stats.EncodedFrames + stats.DroppedFrames);
            Assert.True(stats.EncodedFrames > 0);
            Assert.True(stats.MaxQueueDepth > 0);
            Assert.True(stats.AverageSubmitMilliseconds >= 0);
            Assert.True(stats.AverageEncodeMilliseconds >= 0);
            Assert.Null(encoder.Failure);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void GpuMp4Recorder_RecordsVideoAndAudioWithHardwareBackend()
    {
        if (!OperatingSystem.IsWindows()
            || Direct3D11GpuMp4Encoder.EnumerateHardwareH264Encoders().Count == 0
            || Mp4Recorder.FindFfmpeg() is null)
        {
            return;
        }

        var path = Path.Combine(
            Path.GetTempPath(),
            "5do-gpu-mp4-test-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            using var recorder = Mp4Recorder.Start(
                path,
                59.94,
                60_000,
                1_001,
                0,
                new VideoRecordingSettings { Backend = VideoRecordingBackend.Gpu });
            Assert.Equal(VideoRecordingBackend.Gpu, recorder.Backend);
            Assert.Null(recorder.FallbackReason);
            Assert.False(string.IsNullOrWhiteSpace(recorder.Encoder));

            VdlFrame frame = MakeFrame(320, 240);
            for (var i = 0; i < 10; i++)
            {
                recorder.OnFrame(frame);
            }

            for (var i = 0; i < 8_000; i++)
            {
                recorder.AudioSink.PushSample(0);
            }

            recorder.Complete();
            Assert.True(File.Exists(path));
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 2_000);
            Assert.Equal("ftyp", Encoding.ASCII.GetString(bytes, 4, 4));
            Assert.True(recorder.CapturedFrames > 0);
            Assert.Equal(320, recorder.Width);
            Assert.Equal(240, recorder.Height);
            Assert.Null(recorder.Failure);
            VideoRecordingStats stats = recorder.Stats;
            Assert.Equal(10, stats.SubmittedFrames);
            Assert.Equal(10, stats.EncodedFrames + stats.DroppedFrames);
            Assert.True(stats.EncodedFrames > 0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void GpuMp4Recorder_FallsBackToFfmpegForSoftwareCodec()
    {
        if (Mp4Recorder.FindFfmpeg() is null)
        {
            return;
        }

        var path = Path.Combine(
            Path.GetTempPath(),
            "5do-gpu-fallback-test-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            using var recorder = Mp4Recorder.Start(
                path,
                59.94,
                60_000,
                1_001,
                0,
                new VideoRecordingSettings
                {
                    Backend = VideoRecordingBackend.Gpu,
                    Codec = VideoRecordingCodec.LibX264,
                });
            Assert.Equal(VideoRecordingBackend.Ffmpeg, recorder.Backend);
            Assert.NotNull(recorder.FallbackReason);
            Assert.Contains("LibX264", recorder.FallbackReason, StringComparison.Ordinal);
            Assert.Equal("libx264", recorder.Encoder);

            recorder.OnFrame(MakeFrame(320, 240));
            recorder.Complete();
            Assert.True(File.Exists(path));
            Assert.Equal(1, recorder.CapturedFrames);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static VdlFrame MakeFrame(int width, int height)
    {
        var frame = new VdlFrame { SourceWidth = width, SourceHeight = height };
        for (var y = 0; y < height; y++)
        {
            VdlLine line = frame[y];
            line.Width = width;
            for (var i = 0; i < VdlLine.ClutSize; i++)
            {
                line.ClutR[i] = (byte)(i * 7);
                line.ClutG[i] = (byte)(i * 5);
                line.ClutB[i] = (byte)(i * 3);
            }

            for (var x = 0; x < width; x++)
            {
                line.PixelBuffer[x] = (ushort)(((x * 3) & 0x1f) << 10
                    | ((y * 5) & 0x1f) << 5
                    | ((x + y) & 0x1f));
            }
        }

        return frame;
    }
}
