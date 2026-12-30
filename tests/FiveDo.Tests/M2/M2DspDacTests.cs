using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2DspDacTests
{
    [Fact]
    public void DspDacStream_ResamplesFirstPullWithMameLofiAlignment()
    {
        var stream = new M2DspDacStream(M2Machine.InitialDacDelayTicks());
        int[] actualLeft = new int[12];
        int[] actualRight = new int[12];
        for (int frame = 0; frame < actualLeft.Length; frame++)
        {
            ulong time = M2Machine.InitialDacDelayTicks()
                + (frame == 0 ? 0 : M2Timing.TickForSample((ulong)frame, M2Constants.AudioSampleRateHz));
            short sampleLeft = frame == 0 ? unchecked((short)0x1234) : (short)0;
            short sampleRight = frame == 0 ? unchecked((short)0x5678) : (short)0;
            stream.ProcessSample(time, sampleLeft, sampleRight, out float left, out float right);
            actualLeft[frame] = (int)(left * 32768.0f);
            actualRight[frame] = (int)(right * 32768.0f);
        }

        Assert.Equal([0, -113, 729, 2563, 1650, -146, 0, 0, 0, 0, 0, 0], actualLeft);
        Assert.Equal([0, -541, 3463, 12177, 7840, -695, 0, 0, 0, 0, 0, 0], actualRight);
    }

    [Fact]
    public void DspDacStream_StateRoundTripsMidStream()
    {
        ulong initial = M2Machine.InitialDacDelayTicks();
        var original = new M2DspDacStream(initial);
        for (int frame = 0; frame < 50; frame++)
        {
            ulong time = initial + (frame == 0 ? 0 : M2Timing.TickForSample((ulong)frame, M2Constants.AudioSampleRateHz));
            short left = unchecked((short)(((frame * 37) * 131) - 20000));
            short right = unchecked((short)(((frame * 53) * 71) - 12000));
            original.ProcessSample(time, left, right, out _, out _);
        }

        var writer = new StateWriter();
        original.Save(writer);
        var restored = new M2DspDacStream(initial);
        restored.Load(new StateReader(writer.ToArray()));

        for (int frame = 50; frame < 120; frame++)
        {
            ulong time = initial + (frame == 0 ? 0 : M2Timing.TickForSample((ulong)frame, M2Constants.AudioSampleRateHz));
            short left = unchecked((short)(((frame * 37) * 131) - 20000));
            short right = unchecked((short)(((frame * 53) * 71) - 12000));
            original.ProcessSample(time, left, right, out float expectedLeft, out float expectedRight);
            restored.ProcessSample(time, left, right, out float actualLeft, out float actualRight);
            Assert.Equal(expectedLeft, actualLeft);
            Assert.Equal(expectedRight, actualRight);
        }
    }

    [Fact]
    public void Machine_StateRoundTripsActiveDspDacStream()
    {
        var config = M2BoardConfig.CreatePolystar();
        var machine = new M2Machine(config, new byte[0x200]);
        machine.BusCpu1.WriteUInt32(0x60000 + (0x6E0 * 4), 0x1234);
        machine.BusCpu1.WriteUInt32(0x60000 + (0x6E1 * 4), 0x5678);
        machine.BusCpu1.WriteUInt32(0x60000 + (0x7D7 * 4), 1);
        ulong saveTime = M2Machine.InitialDacDelayTicks()
            + M2Timing.TickForSample(3, M2Constants.AudioSampleRateHz);
        machine.Scheduler.AdvanceTo(saveTime);

        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));

        var originalSink = new AudioSink();
        var restoredSink = new AudioSink();
        machine.AudioSink = originalSink;
        restored.AudioSink = restoredSink;
        machine.Scheduler.AdvanceTo(saveTime + M2Timing.FromMilliseconds(2));
        restored.Scheduler.AdvanceTo(saveTime + M2Timing.FromMilliseconds(2));

        Assert.NotEmpty(originalSink.Samples);
        Assert.Equal(originalSink.Samples, restoredSink.Samples);
    }

    private sealed class AudioSink : IM2AudioSink
    {
        public List<short> Samples { get; } = [];

        public void Submit(ReadOnlySpan<short> samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                Samples.Add(samples[i]);
            }
        }
    }
}
