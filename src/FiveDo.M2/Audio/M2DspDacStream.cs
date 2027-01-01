using System;
using System.Collections.Generic;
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
    private readonly List<DacEvent> _events = [];
    private long _nextSourceSample;
    private ulong _timelineOriginTicks;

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
        _events.Add(new DacEvent(0, 0f, 0f));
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
        _events.Clear();
        _events.Add(new DacEvent(0, 0f, 0f));
        _nextSourceSample = _initialSourceSample;
        _resampler.ResetToDestination(_initialDestinationSample);
    }

    /// <summary>Latches a BDA DAC FIFO pull and produces one 44.1 kHz stereo frame.</summary>
    /// <param name="machineTimeTicks">Absolute machine time of the DAC timer pull.</param>
    /// <param name="leftSample">Signed 16-bit DSPP left FIFO sample.</param>
    /// <param name="rightSample">Signed 16-bit DSPP right FIFO sample.</param>
    /// <param name="left">Receives the resampled left sample before speaker mixing.</param>
    /// <param name="right">Receives the resampled right sample before speaker mixing.</param>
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
        ulong sourceIndex = (ulong)(((UInt128)elapsed * NativeSampleRate) / M2Timing.TicksPerSecond);
        long eventStart = checked((long)sourceIndex + 1);
        DacEvent last = _events[^1];
        if (BitConverter.SingleToInt32Bits(leftValue) != BitConverter.SingleToInt32Bits(last.Left)
            || BitConverter.SingleToInt32Bits(rightValue) != BitConverter.SingleToInt32Bits(last.Right))
        {
            if (eventStart == last.StartIndex && _events.Count > 1)
            {
                _events[^1] = new DacEvent(eventStart, leftValue, rightValue);
            }
            else if (eventStart > last.StartIndex)
            {
                _events.Add(new DacEvent(eventStart, leftValue, rightValue));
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
        writer.WriteInt32(_events.Count);
        foreach (DacEvent dacEvent in _events)
        {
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

        _events.Clear();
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

            _events.Add(new DacEvent(startIndex, left, right));
            lastStart = startIndex;
        }
    }

    private void ReadSourceSamples(Span<float> stereo)
    {
        int frames = stereo.Length / 2;
        long sample = _nextSourceSample;
        for (int i = 0; i < frames; i++, sample++)
        {
            if (sample < 0)
            {
                stereo[i * 2] = 0f;
                stereo[(i * 2) + 1] = 0f;
                continue;
            }

            while (_events.Count > 1 && _events[1].StartIndex <= sample)
            {
                _events.RemoveAt(0);
            }

            DacEvent active = _events[0];
            stereo[i * 2] = active.Left;
            stereo[(i * 2) + 1] = active.Right;
        }

        _nextSourceSample = sample;
        while (_events.Count > 1 && _events[1].StartIndex <= _nextSourceSample)
        {
            _events.RemoveAt(0);
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct DacEvent(long StartIndex, float Left, float Right);
}
