using System;
using System.Collections.Generic;
using FiveDo.Audio;
using FiveDo.Core;

namespace FiveDo.Tests.Audio;

/// <summary>Covers the UX-64 live time-stretch sink and its capture split.</summary>
public sealed class TimeStretchAudioSinkTests
{
    [Fact]
    public void TrySetTimeStretch_AcceptsSupportedRatiosAndRejectsEdges()
    {
        var live = new CountingSink();
        var sink = new TimeStretchAudioSink(live, maximumPlaybackRatio: 4);

        Assert.True(sink.TrySetTimeStretch(2));
        Assert.Equal(2, sink.PlaybackRatio);
        Assert.True(sink.TrySetTimeStretch(0.5));
        Assert.Equal(0.5, sink.PlaybackRatio);
        Assert.True(sink.TrySetTimeStretch(4));
        Assert.Equal(4, sink.PlaybackRatio);
        Assert.False(sink.TrySetTimeStretch(4.5));
        Assert.Equal(1, sink.PlaybackRatio);
        Assert.False(sink.TrySetTimeStretch(0.25));
        Assert.Equal(1, sink.PlaybackRatio);
        Assert.True(sink.TrySetTimeStretch(1));
    }

    [Fact]
    public void RatioOne_ForwardsEverySampleUnchanged()
    {
        var live = new CountingSink();
        var sink = new TimeStretchAudioSink(live);
        sink.TrySetTimeStretch(1);
        uint[] samples = PackedSamples(1_000);

        foreach (uint sample in samples)
        {
            sink.PushSample(sample);
        }

        Assert.Equal(samples, live.Samples.ToArray());
    }

    [Fact]
    public void RatioTwo_ReducesDuration()
    {
        var live = new CountingSink();
        var sink = new TimeStretchAudioSink(live);
        sink.TrySetTimeStretch(2);

        foreach (uint sample in PackedSamples(44_100))
        {
            sink.PushSample(sample);
        }

        Assert.InRange(live.Samples.Count, 20_000, 22_500);
    }

    [Fact]
    public void RatioHalf_StretchesDuration()
    {
        var live = new CountingSink();
        var sink = new TimeStretchAudioSink(live);
        sink.TrySetTimeStretch(0.5);

        foreach (uint sample in PackedSamples(44_100))
        {
            sink.PushSample(sample);
        }

        Assert.InRange(live.Samples.Count, 84_000, 89_000);
    }

    [Fact]
    public void LiveCaptureSink_SuppressesCaptureDuringStretchAndResumesAtNormalSpeed()
    {
        var liveInner = new CountingSink();
        var live = new TimeStretchAudioSink(liveInner);
        var capture = new CountingSink();
        var split = new LiveCaptureAudioSink(live, capture);

        Assert.True(split.TrySetTimeStretch(2));
        Assert.True(split.CaptureSuppressed);
        foreach (uint sample in PackedSamples(4_096))
        {
            split.PushSample(sample);
        }

        Assert.NotEmpty(liveInner.Samples);
        Assert.Empty(capture.Samples);

        Assert.True(split.TrySetTimeStretch(1));
        Assert.False(split.CaptureSuppressed);
        foreach (uint sample in PackedSamples(100))
        {
            split.PushSample(sample);
        }

        Assert.Equal(100, capture.Samples.Count);
    }

    [Fact]
    public void HashingOutsideTheStretchStage_SeesRawSamples()
    {
        var live = new TimeStretchAudioSink(new CountingSink());
        var capture = new CountingSink();
        var split = new LiveCaptureAudioSink(live, capture);
        var hashed = new HashingAudioSink(split);
        var raw = new HashingAudioSink();
        Assert.True(split.TrySetTimeStretch(2));
        uint[] samples = PackedSamples(4_096);

        foreach (uint sample in samples)
        {
            hashed.PushSample(sample);
            raw.PushSample(sample);
        }

        Assert.Equal(samples.Length, hashed.SampleCount);
        Assert.Equal(raw.Hash, hashed.Hash);
    }

    [Fact]
    public void TeeAudioSink_ForwardsTimeStretchToBothBranches()
    {
        var first = new StretchProbeSink { Accept = true };
        var second = new StretchProbeSink { Accept = false };
        var tee = new TeeAudioSink(first, second);

        Assert.True(tee.TrySetTimeStretch(2));
        Assert.Equal(2, first.Ratio);
        Assert.Equal(2, second.Ratio);
    }

    [Fact]
    public void ChannelSwapAudioSink_ForwardsTimeStretch()
    {
        var inner = new StretchProbeSink { Accept = true };
        var sink = new ChannelSwapAudioSink(inner);

        Assert.True(sink.TrySetTimeStretch(0.5));
        Assert.Equal(0.5, inner.Ratio);
    }

    private static uint[] PackedSamples(int frames)
    {
        var samples = new uint[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            short value = (short)(Math.Sin(frame * 0.05) * 8_000);
            samples[frame] = new AudioSample(value, value).Packed;
        }

        return samples;
    }

    private sealed class CountingSink : IAudioSink
    {
        public List<uint> Samples { get; } = [];

        public void PushSample(uint packedSample) => Samples.Add(packedSample);
    }

    private sealed class StretchProbeSink : IAudioSink
    {
        public bool Accept { get; init; }

        public double Ratio { get; private set; } = 1;

        public void PushSample(uint packedSample)
        {
        }

        public bool TrySetTimeStretch(double playbackRatio)
        {
            Ratio = playbackRatio;
            return Accept;
        }
    }
}
