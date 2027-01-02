using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// MAME-compatible BDA DSPP DAC placement and lofi stream resampling.
/// </summary>
/// <remarks>
/// On Konami M2 MAME routes the DSPP FIFO samples through two 16-bit R2R
/// two's-complement DAC devices clocked at <c>48000 * 32 = 1,536,000</c> Hz, then
/// resamples each mono DAC stream to the 44.1 kHz speaker using
/// <c>audio_resampler_lofi</c>. Each BDA 44.1 kHz timer pull updates the DAC streams
/// through the current machine time with the previous value before latching the new
/// FIFO sample. This class reproduces that held-value timeline and the lofi
/// source-divide/lookback/phase alignment for the first BDA pull at 16.9345 Hz.
/// </remarks>
internal sealed class M2DspDacStream : IM2Stateful
{
    private const int NativeSampleRate = 1_536_000;
    private const int DestinationSampleRate = M2Constants.AudioSampleRateHz;
    private const int MaxSerializedEvents = 1024;

    private readonly M2LofiResampler _resampler;
    private readonly long _initialDestinationSample;
    private readonly long _initialSourceSample;
    private DacEvent[] _events = new DacEvent[MaxSerializedEvents];
    private int _eventHead;
    private int _eventCount;
    private long _nextSourceSample;
    private ulong _timelineOriginTicks;
    private ulong _sourceIndexAnchorElapsed;
    private ulong _sourceIndexAnchorValue;
    private ulong _sourceIndexRemainder;
    private bool _sourceIndexIncrementalValid;

    /// <summary>Initializes the DSPP DAC/lofi stream timeline.</summary>
    /// <param name="initialDacDelayTicks">Absolute tick of the first BDA DAC timer pull.</param>
    public M2DspDacStream(ulong initialDacDelayTicks)
    {
        _initialDestinationSample = (long)(((UInt128)initialDacDelayTicks * DestinationSampleRate) / M2Timing.TicksPerSecond);
        (_initialSourceSample, _) = M2LofiResampler.ComputeStart(
            NativeSampleRate,
            DestinationSampleRate,
            _initialDestinationSample);
        _nextSourceSample = _initialSourceSample;
        AddEvent(new DacEvent(0, 0f, 0f));
        _resampler = new M2LofiResampler(
            NativeSampleRate,
            DestinationSampleRate,
            _initialDestinationSample,
            ReadSourceSamples);
    }

    /// <summary>Resets the DAC timeline and lofi resampler to the initial BDA pull state.</summary>
    /// <param name="timelineOriginTicks">Absolute machine tick of the reset origin.</param>
    public void Reset(ulong timelineOriginTicks = 0)
    {
        _timelineOriginTicks = timelineOriginTicks;
        _sourceIndexIncrementalValid = false;
        _eventHead = 0;
        _eventCount = 0;
        AddEvent(new DacEvent(0, 0f, 0f));
        _nextSourceSample = _initialSourceSample;
        _resampler.ResetToDestination(_initialDestinationSample);
    }

    /// <summary>Latches a BDA DAC FIFO pull and produces one 44.1 kHz stereo frame.</summary>
    /// <param name="machineTimeTicks">Absolute machine time of the DAC timer pull.</param>
    /// <param name="leftSample">Signed 16-bit DSPP left FIFO sample.</param>
    /// <param name="rightSample">Signed 16-bit DSPP right FIFO sample.</param>
    /// <param name="left">Receives the resampled left sample before speaker mixing.</param>
    /// <param name="right">Receives the resampled right sample before speaker mixing.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void ProcessSample(
        ulong machineTimeTicks,
        short leftSample,
        short rightSample,
        out float left,
        out float right)
    {
        float leftValue = leftSample / 32768.0f;
        float rightValue = rightSample / 32768.0f;
        ulong elapsed = machineTimeTicks >= _timelineOriginTicks
            ? machineTimeTicks - _timelineOriginTicks
            : 0;
        ulong sourceIndex;
        if (_sourceIndexIncrementalValid && elapsed >= _sourceIndexAnchorElapsed)
        {
            ulong delta = elapsed - _sourceIndexAnchorElapsed;
            if (delta <= (ulong.MaxValue - _sourceIndexRemainder) / NativeSampleRate)
            {
                ulong total = _sourceIndexRemainder + (delta * NativeSampleRate);
                sourceIndex = _sourceIndexAnchorValue + (total / M2Timing.TicksPerSecond);
                _sourceIndexRemainder = total % M2Timing.TicksPerSecond;
                _sourceIndexAnchorElapsed = elapsed;
                _sourceIndexAnchorValue = sourceIndex;
            }
            else
            {
                sourceIndex = RecomputeSourceIndex(elapsed, out _sourceIndexRemainder);
                _sourceIndexAnchorElapsed = elapsed;
                _sourceIndexAnchorValue = sourceIndex;
            }
        }
        else
        {
            sourceIndex = RecomputeSourceIndex(elapsed, out _sourceIndexRemainder);
            _sourceIndexAnchorElapsed = elapsed;
            _sourceIndexAnchorValue = sourceIndex;
            _sourceIndexIncrementalValid = true;
        }

        long eventStart = checked((long)sourceIndex + 1);
        int mask = _events.Length - 1;
        DacEvent last = _events[(_eventHead + _eventCount - 1) & mask];
        if (BitConverter.SingleToInt32Bits(leftValue) != BitConverter.SingleToInt32Bits(last.Left)
            || BitConverter.SingleToInt32Bits(rightValue) != BitConverter.SingleToInt32Bits(last.Right))
        {
            if (eventStart == last.StartIndex && _eventCount > 1)
            {
                _events[(_eventHead + _eventCount - 1) & mask] = new DacEvent(eventStart, leftValue, rightValue);
            }
            else if (eventStart > last.StartIndex)
            {
                AddEvent(new DacEvent(eventStart, leftValue, rightValue));
            }
        }

        _resampler.GenerateFrame(out left, out right);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _resampler.Save(writer);
        writer.WriteUInt64(_timelineOriginTicks);
        writer.WriteInt64(_nextSourceSample);
        int mask = _events.Length - 1;
        writer.WriteInt32(_eventCount);
        for (int i = 0; i < _eventCount; i++)
        {
            DacEvent dacEvent = _events[(_eventHead + i) & mask];
            writer.WriteInt64(dacEvent.StartIndex);
            writer.WriteSingle(dacEvent.Left);
            writer.WriteSingle(dacEvent.Right);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _resampler.Load(reader);
        _timelineOriginTicks = reader.ReadUInt64();
        _nextSourceSample = reader.ReadInt64();
        int count = reader.ReadInt32();
        if (count is < 1 or > MaxSerializedEvents)
        {
            throw new InvalidOperationException("M2 DSPP DAC timeline event count is out of range.");
        }

        _eventHead = 0;
        _eventCount = 0;
        _sourceIndexIncrementalValid = false;
        long lastStart = -1;
        for (int i = 0; i < count; i++)
        {
            long startIndex = reader.ReadInt64();
            float left = reader.ReadSingle();
            float right = reader.ReadSingle();
            if (startIndex < lastStart)
            {
                throw new InvalidOperationException("M2 DSPP DAC timeline events are out of order.");
            }

            AddEvent(new DacEvent(startIndex, left, right));
            lastStart = startIndex;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong RecomputeSourceIndex(ulong elapsed, out ulong remainder)
    {
        UInt128 total = (UInt128)elapsed * NativeSampleRate;
        UInt128 quotient = total / M2Timing.TicksPerSecond;
        remainder = (ulong)(total - (quotient * M2Timing.TicksPerSecond));
        return (ulong)quotient;
    }

    private void AddEvent(DacEvent value)
    {
        if (_eventCount == _events.Length)
        {
            GrowEvents();
        }

        int mask = _events.Length - 1;
        _events[(_eventHead + _eventCount) & mask] = value;
        _eventCount++;
    }

    private void GrowEvents()
    {
        DacEvent[] oldEvents = _events;
        int oldMask = oldEvents.Length - 1;
        var newEvents = new DacEvent[oldEvents.Length * 2];
        for (int i = 0; i < _eventCount; i++)
        {
            newEvents[i] = oldEvents[(_eventHead + i) & oldMask];
        }

        _events = newEvents;
        _eventHead = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ReadSourceSamples(Span<float> stereo)
    {
        int totalFrames = stereo.Length / 2;
        int framesDone = 0;
        long sampleStart = _nextSourceSample;
        while (framesDone < totalFrames)
        {
            long current = sampleStart + framesDone;
            if (current < 0)
            {
                int zeroFrames = (int)Math.Min(totalFrames - framesDone, -current);
                stereo.Slice(framesDone * 2, zeroFrames * 2).Clear();
                framesDone += zeroFrames;
                continue;
            }

            int mask = _events.Length - 1;
            while (_eventCount > 1 && _events[(_eventHead + 1) & mask].StartIndex <= current)
            {
                _eventHead = (_eventHead + 1) & mask;
                _eventCount--;
            }

            DacEvent active = _events[_eventHead];
            int remaining = totalFrames - framesDone;
            int segmentFrames = remaining;
            if (_eventCount > 1)
            {
                long nextChange = _events[(_eventHead + 1) & mask].StartIndex;
                long delta = nextChange - current;
                if (delta < segmentFrames)
                {
                    segmentFrames = (int)Math.Max(1, delta);
                }
            }

            float left = active.Left;
            float right = active.Right;
            int dest = framesDone * 2;
            int end = dest + (segmentFrames * 2);
            for (int i = dest; i < end; i += 2)
            {
                stereo[i] = left;
                stereo[i + 1] = right;
            }

            framesDone += segmentFrames;
        }

        _nextSourceSample = sampleStart + totalFrames;
        int finalMask = _events.Length - 1;
        while (_eventCount > 1 && _events[(_eventHead + 1) & finalMask].StartIndex <= _nextSourceSample)
        {
            _eventHead = (_eventHead + 1) & finalMask;
            _eventCount--;
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct DacEvent(long StartIndex, float Left, float Right);
}
