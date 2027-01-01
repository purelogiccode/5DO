using System;
using FiveDo.Audio;

namespace FiveDo.Tests.Audio;

/// <summary>Covers the UX-64 WSOLA time-stretch processor.</summary>
[Collection("Allocation")]
public sealed class TimeStretchProcessorTests
{
    private const int SampleRate = 44_100;

    [Fact]
    public void RatioOne_IsBypassAndKeepsSamples()
    {
        var processor = new TimeStretchProcessor();
        processor.SetPlaybackRatio(1);
        float[] input = GenerateSine(1_000, 440);

        var output = new float[processor.MaximumOutputFrames(1_000) * 2];
        int frames = processor.Process(input, output);

        Assert.Equal(1_000, frames);
        Assert.Equal(input, output[..2_000]);
    }

    [Fact]
    public void RatioTwo_CompressesDurationAndKeepsPitch()
    {
        float[] input = GenerateSine(SampleRate, 440);
        float[] output = Process(input, 2, out int frames);

        Assert.InRange(frames, 20_000, 22_500);
        AssertPitch(output, frames, expected: 440, rejected: 880);
    }

    [Fact]
    public void RatioHalf_StretchesDurationAndKeepsPitch()
    {
        float[] input = GenerateSine(SampleRate, 440);
        float[] output = Process(input, 0.5, out int frames);

        Assert.InRange(frames, 84_000, 89_000);
        AssertPitch(output, frames, expected: 440, rejected: 880);
    }

    [Fact]
    public void RatioFour_CompressesDurationAndKeepsPitch()
    {
        float[] input = GenerateSine(SampleRate, 440);
        float[] output = Process(input, 4, out int frames);

        Assert.InRange(frames, 9_500, 11_500);
        AssertPitch(output, frames, expected: 440, rejected: 880);
    }

    [Fact]
    public void RatioTwo_PreservesStereoChannels()
    {
        float[] input = GenerateSine(SampleRate, 440, rightFrequency: 660);
        float[] output = Process(input, 2, out int frames);

        double left440 = Goertzel(output, channel: 0, frames, 440);
        double left660 = Goertzel(output, channel: 0, frames, 660);
        double right440 = Goertzel(output, channel: 1, frames, 440);
        double right660 = Goertzel(output, channel: 1, frames, 660);

        Assert.True(left440 > left660 * 4, $"left 440={left440}, 660={left660}");
        Assert.True(right660 > right440 * 4, $"right 660={right660}, 440={right440}");
    }

    [Fact]
    public void Reset_DiscardsBufferedInputAndOverlap()
    {
        var processor = new TimeStretchProcessor();
        processor.SetPlaybackRatio(0.5);
        var output = new float[processor.MaximumOutputFrames(1_024) * 2];

        Assert.Equal(0, processor.Process(GenerateSine(1_023, 440), output));

        processor.Reset();
        Assert.Equal(0, processor.Process(GenerateSine(512, 440), output));
    }

    [Fact]
    public void Process_RejectsMalformedBuffers()
    {
        var processor = new TimeStretchProcessor();
        processor.SetPlaybackRatio(2);
        float[] input = GenerateSine(1_000, 440);
        var output = new float[processor.MaximumOutputFrames(1_000) * 2];

        Assert.Throws<ArgumentException>(() =>
            processor.Process(input.AsSpan(0, 999), output));
        Assert.Throws<ArgumentException>(() =>
            processor.Process(input, output.AsSpan(0, 100)));
    }

    [Fact]
    public void SetPlaybackRatio_RejectsInvalidRatios()
    {
        var processor = new TimeStretchProcessor();

        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(1e-6));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(1e7));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(TimeStretchProcessor.MinimumPlaybackRatio - 0.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => processor.SetPlaybackRatio(TimeStretchProcessor.MaximumPlaybackRatio + 0.01));
    }

    [Fact]
    public void SetPlaybackRatio_AcceptsTheSupportedRangeBoundaries()
    {
        var processor = new TimeStretchProcessor();

        processor.SetPlaybackRatio(TimeStretchProcessor.MinimumPlaybackRatio);
        Assert.Equal(0.5, processor.PlaybackRatio);
        Assert.True(processor.MaximumOutputFrames(65_536) > 0);

        processor.SetPlaybackRatio(TimeStretchProcessor.MaximumPlaybackRatio);
        Assert.Equal(4.0, processor.PlaybackRatio);
        Assert.True(processor.MaximumOutputFrames(65_536) > 0);
    }

    [Fact]
    public void MaximumOutputFrames_SaturatesInsteadOfOverflowing()
    {
        var processor = new TimeStretchProcessor();
        processor.SetPlaybackRatio(0.5);

        Assert.True(processor.MaximumOutputFrames(int.MaxValue - 1) > 0);
    }

    [Fact]
    public void Process_DoesNotAllocateInSteadyState()
    {
        var processor = new TimeStretchProcessor();
        processor.SetPlaybackRatio(2);
        float[] input = GenerateSine(256, 440);
        var output = new float[8_192 * 2];
        for (var i = 0; i < 60; i++)
        {
            _ = processor.Process(input, output);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            _ = processor.Process(input, output);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static float[] Process(float[] input, double ratio, out int outputFrames)
    {
        var processor = new TimeStretchProcessor();
        processor.SetPlaybackRatio(ratio);
        var output = new float[processor.MaximumOutputFrames(input.Length / 2) * 2];
        outputFrames = processor.Process(input, output);
        return output;
    }

    private static float[] GenerateSine(
        int frames,
        double leftFrequency,
        double rightFrequency = double.NaN)
    {
        if (double.IsNaN(rightFrequency))
        {
            rightFrequency = leftFrequency;
        }

        var samples = new float[frames * 2];
        for (var frame = 0; frame < frames; frame++)
        {
            double time = frame / (double)SampleRate;
            samples[frame * 2] = (float)(0.45 * Math.Sin(2 * Math.PI * leftFrequency * time));
            samples[(frame * 2) + 1] = (float)(0.45 * Math.Sin(2 * Math.PI * rightFrequency * time));
        }

        return samples;
    }

    private static void AssertPitch(
        float[] output,
        int frames,
        double expected,
        double rejected)
    {
        int start = Math.Min(4_096, frames / 4);
        int count = Math.Max(1_024, frames - (start * 2));
        double expectedEnergy = Goertzel(output, 0, start, count, expected);
        double rejectedEnergy = Goertzel(output, 0, start, count, rejected);
        Assert.True(
            expectedEnergy > rejectedEnergy * 8,
            $"expected {expected} Hz energy={expectedEnergy}, rejected {rejected} Hz energy={rejectedEnergy}");
    }

    private static double Goertzel(
        float[] interleaved,
        int channel,
        int frames,
        double frequency)
    {
        return Goertzel(interleaved, channel, startFrame: 0, frames, frequency);
    }

    private static double Goertzel(
        float[] interleaved,
        int channel,
        int startFrame,
        int frames,
        double frequency)
    {
        double coefficient = 2 * Math.Cos(2 * Math.PI * frequency / SampleRate);
        double first = 0;
        double second = 0;
        for (var frame = 0; frame < frames; frame++)
        {
            int index = ((startFrame + frame) * 2) + channel;
            double current = interleaved[index] + (coefficient * first) - second;
            second = first;
            first = current;
        }

        return (first * first) + (second * second) - (coefficient * first * second);
    }
}
