using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using FiveDo.Core;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class Mp4RecorderTests
{
    [Fact]
    public void Mp4Recorder_WritesVideoAndAudio()
    {
        if (Mp4Recorder.FindFfmpeg() is null)
        {
            return;
        }

        var path = Path.Combine(
            Path.GetTempPath(),
            "5do-mp4-test-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            using var recorder = Mp4Recorder.Start(path, 59.94, 60_000, 1_001);
            VdlFrame frame = MakeFrame();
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
            Assert.Equal(10, recorder.CapturedFrames);
            Assert.Equal(320, recorder.Width);
            Assert.Equal(240, recorder.Height);
            Assert.Null(recorder.Failure);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Mp4Recorder_ReportsMissingFrames()
    {
        if (Mp4Recorder.FindFfmpeg() is null)
        {
            return;
        }

        using var recorder = Mp4Recorder.Start(
            Path.Combine(Path.GetTempPath(), "5do-mp4-empty.mp4"),
            59.94,
            60_000,
            1_001);

        Assert.Throws<InvalidOperationException>(() => recorder.Complete());
    }

    [Fact]
    public void AdvanceDecimation_KeepsTheFirstFrameAndAlternatesAtHalfRate()
    {
        double accumulator = 60.0 - 30;
        int captured = 0;
        for (var i = 0; i < 20; i++)
        {
            bool keep = Mp4Recorder.AdvanceDecimation(ref accumulator, 60.0, 30);
            if (i == 0)
            {
                Assert.True(keep);
            }

            if (keep)
            {
                captured++;
            }
        }

        Assert.Equal(10, captured);
    }

    [Fact]
    public void SelectEncoder_PrefersAutoAndRejectsMissingRequestedCodec()
    {
        const string Encoders = """
            Encoders:
             V..... = Video
             ------
             V....D libx264              libx264 H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10
             V....D h264_nvenc           NVIDIA NVENC H.264 encoder
             V....D mpeg4                MPEG-4 part 2
            """;

        Assert.Equal("libx264", Mp4Recorder.SelectEncoder(Encoders, VideoRecordingCodec.Auto));
        Assert.Equal("libx264", Mp4Recorder.SelectEncoder(Encoders, VideoRecordingCodec.LibX264));
        Assert.Equal("h264_nvenc", Mp4Recorder.SelectEncoder(Encoders, VideoRecordingCodec.H264Nvenc));
        Assert.Equal("mpeg4", Mp4Recorder.SelectEncoder(Encoders, VideoRecordingCodec.Mpeg4));

        var exception = Assert.Throws<RecordingCodecUnavailableException>(
            () => Mp4Recorder.SelectEncoder(Encoders, VideoRecordingCodec.H264Amf));
        Assert.Equal(VideoRecordingCodec.H264Amf, exception.Codec);
        Assert.Contains("h264_amf", exception.Message, StringComparison.Ordinal);

        var videoToolbox = Assert.Throws<RecordingCodecUnavailableException>(
            () => Mp4Recorder.SelectEncoder(Encoders, VideoRecordingCodec.H264Videotoolbox));
        Assert.Equal(VideoRecordingCodec.H264Videotoolbox, videoToolbox.Codec);
        Assert.Contains("h264_videotoolbox", videoToolbox.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddQualityArguments_UsesTheRequestedBitrate()
    {
        var startInfo = new ProcessStartInfo();
        Mp4Recorder.AddQualityArguments(
            startInfo,
            new VideoRecordingSettings { BitrateKbps = 8_000 },
            "libx264");

        Assert.Contains(startInfo.ArgumentList, argument => string.Equals(argument, "-b:v", StringComparison.Ordinal));
        Assert.Contains(startInfo.ArgumentList, argument => string.Equals(argument, "8000k", StringComparison.Ordinal));
        Assert.Contains(startInfo.ArgumentList, argument => string.Equals(argument, "-maxrate", StringComparison.Ordinal));
        Assert.DoesNotContain(startInfo.ArgumentList, argument => string.Equals(argument, "-crf", StringComparison.Ordinal));
    }

    [Fact]
    public void AddQualityArguments_UsesThePresetWhenTheBitrateIsAutomatic()
    {
        var startInfo = new ProcessStartInfo();
        Mp4Recorder.AddQualityArguments(
            startInfo,
            new VideoRecordingSettings
            {
                Quality = VideoRecordingQuality.High,
                BitrateKbps = 0,
            },
            "libx264");

        Assert.Contains(startInfo.ArgumentList, argument => string.Equals(argument, "-crf", StringComparison.Ordinal));
        Assert.Contains(startInfo.ArgumentList, argument => string.Equals(argument, "18", StringComparison.Ordinal));
        Assert.DoesNotContain(startInfo.ArgumentList, argument => string.Equals(argument, "-b:v", StringComparison.Ordinal));
    }

    [Fact]
    public void Mp4Recorder_HonoursResolutionAndFrameRate()
    {
        if (Mp4Recorder.FindFfmpeg() is null)
        {
            return;
        }

        var path = Path.Combine(
            Path.GetTempPath(),
            "5do-mp4-settings-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            using var recorder = Mp4Recorder.Start(
                path,
                60,
                60,
                1,
                0,
                new VideoRecordingSettings
                {
                    Resolution = VideoRecordingResolution.Hd720,
                    FrameRate = 30,
                });

            VdlFrame frame = MakeFrame();
            for (var i = 0; i < 20; i++)
            {
                recorder.OnFrame(frame);
            }

            Assert.Equal(10, recorder.CapturedFrames);
            Assert.Equal(960, recorder.Width);
            Assert.Equal(720, recorder.Height);
            Assert.Equal(30, recorder.EffectiveFramesPerSecond);
            recorder.Complete();

            Assert.True(File.Exists(path));
            Assert.Null(recorder.Failure);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static VdlFrame MakeFrame()
    {
        var frame = new VdlFrame { SourceWidth = 320, SourceHeight = 240 };
        for (var y = 0; y < 240; y++)
        {
            VdlLine line = frame[y];
            line.Width = 320;
            for (var i = 0; i < VdlLine.ClutSize; i++)
            {
                line.ClutR[i] = (byte)(i * 7);
                line.ClutG[i] = (byte)(i * 5);
                line.ClutB[i] = (byte)(i * 3);
            }

            for (var x = 0; x < 320; x++)
            {
                line.PixelBuffer[x] = (ushort)(((x * 3) & 0x1f) << 10
                    | ((y * 5) & 0x1f) << 5
                    | ((x + y) & 0x1f));
            }
        }

        return frame;
    }
}
