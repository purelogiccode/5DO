using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// MAME-compatible YMZ280B stream timing, source-buffer updates, and 44.1 kHz lofi route.
/// </summary>
/// <remarks>
/// MAME updates the YMZ280B 88.2 kHz source stream in chunks ending at each YMZ data-port
/// write, status read, or 50 Hz sound-manager tick. Voice-end fade tails and IRQ/status
/// timing therefore depend on those chunk boundaries, and the 44.1 kHz lofi route restarts
/// its phase/lookback formula at every 20 ms speaker block. This wrapper keeps a source
/// sample ring, commits speculative chunks through the next 20 ms boundary, and rolls back
/// to the last committed runtime state before applying an actual update.
/// </remarks>
internal sealed class M2Ymz280Stream : IM2Stateful
{
    private const int SourceRate = 88_200;
    private const int DestinationRate = 44_100;
    private const int OutputSamplesPerUpdate = 882;
    private const int SourceSamplesPerUpdate = 1764;
    private const ulong UpdatePeriodTicks = 1_333_334;
    private const int RingCapacity = 4096;
    private const int RingMask = RingCapacity - 1;

    private readonly M2Scheduler _scheduler;
    private readonly M2Ymz280B _device;
    private readonly M2LofiResampler _lofi;
    private readonly M2Timer _updateTimer;
    private readonly float[] _ringLeft = new float[RingCapacity];
    private readonly float[] _ringRight = new float[RingCapacity];
    private readonly long _firstDestinationSample;
    private float[] _scratch = new float[(SourceSamplesPerUpdate + 2) * 2];

    private ulong _timelineOriginTicks;
    private byte[] _anchorRuntime = [];
    private long _anchorSourceSample = -1;
    private long _speculatedSourceSample = -1;
    private long _nextBoundarySourceSample = SourceSamplesPerUpdate;
    private long _ringReadCursor;
    private long _blockStart;
    private long _nextDestinationSample;
    private bool _blockInitialized;

    /// <summary>Initializes the YMZ280B stream wrapper and schedules the 50 Hz sound update timer.</summary>
    /// <param name="scheduler">Machine scheduler used for source and speaker updates.</param>
    /// <param name="device">YMZ280B device whose register ports are observed.</param>
    /// <param name="initialDacDelayTicks">Absolute tick of the first BDA 44.1 kHz DAC pull.</param>
    public M2Ymz280Stream(M2Scheduler scheduler, M2Ymz280B device, ulong initialDacDelayTicks)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(device);
        _scheduler = scheduler;
        _device = device;
        _firstDestinationSample = (long)(((UInt128)initialDacDelayTicks * DestinationRate) / M2Timing.TicksPerSecond);
        _nextDestinationSample = _firstDestinationSample;
        _lofi = new M2LofiResampler(SourceRate, DestinationRate, ReadRingTap);
        _device.BeforeDataWrite = OnBeforeDataWrite;
        _device.AfterDataWrite = OnAfterDataWrite;
        _device.BeforeStatusRead = OnBeforeStatusRead;
        _device.AfterStatusRead = OnAfterStatusRead;
        _updateTimer = scheduler.CreateTimer("ymz-sound-update", OnSoundUpdateTimer);
        _updateTimer.ScheduleAt(UpdatePeriodTicks);
        Reset();
    }

    /// <summary>Resets the source ring, timeline, and lofi block state to the current scheduler time.</summary>
    public void Reset()
    {
        Reset(_scheduler.Time);
    }

    /// <summary>Resets the stream timeline relative to an absolute machine time origin.</summary>
    /// <param name="timelineOriginTicks">Absolute machine tick of the reset origin.</param>
    internal void Reset(ulong timelineOriginTicks)
    {
        _timelineOriginTicks = timelineOriginTicks;
        _ringLeft.AsSpan().Clear();
        _ringRight.AsSpan().Clear();
        _anchorSourceSample = -1;
        _speculatedSourceSample = -1;
        _nextBoundarySourceSample = SourceSamplesPerUpdate;
        _nextDestinationSample = _firstDestinationSample;
        _ringReadCursor = 0;
        _blockStart = 0;
        _blockInitialized = false;
        _lofi.Reset();
        _updateTimer.Cancel();
        _updateTimer.ScheduleAt(checked(timelineOriginTicks + UpdatePeriodTicks));
        _anchorRuntime = _device.SaveStreamRuntime();
        SpeculateFromLive();
    }

    /// <summary>Generates the next 44.1 kHz YMZ stereo frame at the current speaker sample index.</summary>
    /// <param name="left">Receives the left sample before route gain.</param>
    /// <param name="right">Receives the right sample before route gain.</param>
    public void GenerateFrame(out float left, out float right)
    {
        long destination = _nextDestinationSample;
        long blockStart = BlockStartFor(destination);
        if (!_blockInitialized || blockStart != _blockStart)
        {
            (long sourceSampleIndex, _) = M2LofiResampler.ComputeStart(SourceRate, DestinationRate, blockStart);
            _ringReadCursor = sourceSampleIndex;
            _lofi.ResetToDestination(blockStart);
            for (long sample = blockStart; sample < destination; sample++)
            {
                _lofi.GenerateFrame(out _, out _);
            }

            _blockStart = blockStart;
            _blockInitialized = true;
        }

        _lofi.GenerateFrame(out left, out right);
        _nextDestinationSample = destination + 1;
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _device.Save(writer);
        writer.WriteUInt64(_timelineOriginTicks);
        writer.WriteInt32(_anchorRuntime.Length);
        writer.WriteBytes(_anchorRuntime);
        writer.WriteInt64(_anchorSourceSample);
        writer.WriteInt64(_speculatedSourceSample);
        writer.WriteInt64(_nextBoundarySourceSample);
        writer.WriteInt64(_nextDestinationSample);
        writer.WriteInt64(_blockStart);
        writer.WriteInt64(_ringReadCursor);
        writer.WriteBoolean(_blockInitialized);
        _lofi.Save(writer);
        for (int i = 0; i < RingCapacity; i++)
        {
            writer.WriteSingle(_ringLeft[i]);
            writer.WriteSingle(_ringRight[i]);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _device.Load(reader);
        _timelineOriginTicks = reader.ReadUInt64();
        int anchorLength = reader.ReadInt32();
        if (anchorLength < 0 || anchorLength > 1_048_576)
        {
            throw new InvalidOperationException("M2 YMZ stream anchor state length is out of range.");
        }

        byte[] anchor = new byte[anchorLength];
        reader.ReadBytes(anchor);
        _anchorRuntime = anchor;
        _anchorSourceSample = reader.ReadInt64();
        _speculatedSourceSample = reader.ReadInt64();
        _nextBoundarySourceSample = reader.ReadInt64();
        _nextDestinationSample = reader.ReadInt64();
        _blockStart = reader.ReadInt64();
        _ringReadCursor = reader.ReadInt64();
        _blockInitialized = reader.ReadBoolean();
        _lofi.Load(reader);
        for (int i = 0; i < RingCapacity; i++)
        {
            _ringLeft[i] = reader.ReadSingle();
            _ringRight[i] = reader.ReadSingle();
        }
    }

    private static long BlockStartFor(long destination)
    {
        if (destination <= 0)
        {
            return 0;
        }

        long block = (destination - 1) / OutputSamplesPerUpdate;
        return block == 0 ? 0 : 1 + (block * OutputSamplesPerUpdate);
    }

    private static long SourceSampleIndexAt(ulong machineTimeTicks)
    {
        return (long)(((UInt128)machineTimeTicks * SourceRate) / M2Timing.TicksPerSecond);
    }

    private void OnSoundUpdateTimer(ulong param)
    {
        if (_speculatedSourceSample != _nextBoundarySourceSample)
        {
            throw new InvalidOperationException(
                FormattableString.Invariant(
                    $"YMZ sound update expected speculative source sample {_nextBoundarySourceSample} but found {_speculatedSourceSample}."));
        }

        _device.RefreshIrqState();
        _anchorSourceSample = _nextBoundarySourceSample;
        _anchorRuntime = _device.SaveStreamRuntime();
        _nextBoundarySourceSample = checked(_anchorSourceSample + SourceSamplesPerUpdate);
        SpeculateFromLive();
        _updateTimer.ScheduleAt(checked(_scheduler.Time + UpdatePeriodTicks));
    }

    private void OnBeforeDataWrite()
    {
        FlushActualSource();
    }

    private void OnAfterDataWrite()
    {
        CommitActualStateAndSpeculate();
    }

    private void OnBeforeStatusRead()
    {
        FlushActualSource();
    }

    private void OnAfterStatusRead()
    {
        CommitActualStateAndSpeculate();
    }

    private void FlushActualSource()
    {
        _device.LoadStreamRuntime(_anchorRuntime);
        ulong elapsed = _scheduler.Time >= _timelineOriginTicks
            ? _scheduler.Time - _timelineOriginTicks
            : 0;
        long target = elapsed == 0 ? _anchorSourceSample : SourceSampleIndexAt(elapsed);
        long count = target - _anchorSourceSample;
        if (count > 0)
        {
            Span<float> buffer = GetScratch((int)count);
            _device.GenerateSamples(buffer);
            StoreSamples(_anchorSourceSample + 1, buffer);
            _anchorSourceSample = target;
        }

        _speculatedSourceSample = _anchorSourceSample;
    }

    private void CommitActualStateAndSpeculate()
    {
        _anchorRuntime = _device.SaveStreamRuntime();
        SpeculateFromLive();
    }

    private void SpeculateFromLive()
    {
        long count = _nextBoundarySourceSample - _anchorSourceSample;
        if (count <= 0)
        {
            _speculatedSourceSample = _anchorSourceSample;
            return;
        }

        Span<float> buffer = GetScratch((int)count);
        _device.GenerateSamplesDeferred(buffer);
        StoreSamples(_anchorSourceSample + 1, buffer);
        _speculatedSourceSample = _nextBoundarySourceSample;
    }

    private Span<float> GetScratch(int frames)
    {
        int needed = checked(frames * 2);
        if (_scratch.Length < needed)
        {
            _scratch = new float[Math.Max(needed, _scratch.Length * 2)];
        }

        return _scratch.AsSpan(0, needed);
    }

    private void StoreSamples(long startSourceSample, ReadOnlySpan<float> stereo)
    {
        int frames = stereo.Length / 2;
        for (int i = 0; i < frames; i++)
        {
            long sourceSample = startSourceSample + i;
            int slot = (int)(sourceSample & RingMask);
            _ringLeft[slot] = stereo[i * 2];
            _ringRight[slot] = stereo[(i * 2) + 1];
        }
    }

    private void ReadRingTap(Span<float> stereo)
    {
        int frames = stereo.Length / 2;
        for (int i = 0; i < frames; i++)
        {
            long sourceSample = _ringReadCursor++;
            if (sourceSample < 0)
            {
                stereo[i * 2] = 0f;
                stereo[(i * 2) + 1] = 0f;
                continue;
            }

            if (sourceSample > _speculatedSourceSample)
            {
                throw new InvalidOperationException(
                    FormattableString.Invariant(
                        $"YMZ lofi read source sample {sourceSample} past speculated sample {_speculatedSourceSample}."));
            }

            int slot = (int)(sourceSample & RingMask);
            stereo[i * 2] = _ringLeft[slot];
            stereo[(i * 2) + 1] = _ringRight[slot];
        }
    }
}
