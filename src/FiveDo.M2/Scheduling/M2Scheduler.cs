using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Deterministic single-threaded event scheduler for the M2 core.
/// </summary>
/// <remarks>
/// Time is measured in PowerPC 602 clock ticks (<see cref="M2Constants.CpuClockHz"/>).
/// Events expire in <c>(expiry, order)</c> sequence, so a given machine script always
/// produces the same callback order. Callback delegates are host code and are never
/// serialized; only the timer schedule is part of the save state.
/// </remarks>
public sealed class M2Scheduler : IM2Stateful
{
    private readonly List<M2Timer> _timers = [];
    private readonly PriorityQueue<M2TimerEvent, M2TimerEvent> _queue = new(M2TimerEventComparer.Instance);
    private ulong _time;
    private ulong _sequence;
    private ulong _nextExpiry = ulong.MaxValue;
    private ulong _executionOffset;
    private bool _cpuExecuting;
    private bool _abortPending;

    /// <summary>Gets the current scheduler time in CPU clock ticks.</summary>
    public ulong Time => _time + _executionOffset;

    /// <summary>Gets the base scheduler time without a temporary execution offset.</summary>
    internal ulong BaseTime => _time;

    /// <summary>Sets a temporary per-batch execution time offset used by batched CPU reads.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetExecutionOffset(ulong offset)
    {
        _executionOffset = offset;
    }

    /// <summary>Reports the executing CPU's absolute local time while it runs a timeslice.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetExecutionTime(ulong absoluteTime)
    {
        _executionOffset = absoluteTime > _time ? absoluteTime - _time : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BeginCpuExecution(ulong absoluteTime)
    {
        _cpuExecuting = true;
        _abortPending = false;
        SetExecutionTime(absoluteTime);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool EndCpuExecution()
    {
        bool aborted = _abortPending;
        _cpuExecuting = false;
        _abortPending = false;
        _executionOffset = 0;
        return aborted;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ConsumeAbortRequest()
    {
        if (!_abortPending)
        {
            return false;
        }

        _abortPending = false;
        return true;
    }

    /// <summary>Gets the number of registered timers.</summary>
    public int TimerCount => _timers.Count;

    /// <summary>
    /// Gets or sets optional host-only performance counters for profiling.
    /// </summary>
    /// <remarks>Counters are never serialized into save states and do not affect scheduling.</remarks>
    public M2PerformanceCounters? PerformanceCounters { get; set; }

    /// <summary>
    /// Gets or sets optional host-only phase timings for profiling timer callbacks.
    /// </summary>
    /// <remarks>Timings are never serialized into save states and do not affect scheduling.</remarks>
    public M2PerformanceTimings? PerformanceTimings { get; set; }

    /// <summary>Gets the number of CPU ticks until the next scheduled timer expiry, or <see cref="ulong.MaxValue"/> when idle.</summary>
    internal ulong TicksUntilNextTimer
    {
        get
        {
            if (_nextExpiry == ulong.MaxValue)
            {
                return ulong.MaxValue;
            }

            return _nextExpiry > _time ? _nextExpiry - _time : 0;
        }
    }

    /// <summary>Creates and registers a timer.</summary>
    /// <param name="name">Diagnostic timer name.</param>
    /// <param name="callback">Callback invoked with the timer parameter when the timer fires.</param>
    /// <returns>The registered timer.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="callback"/> is null.</exception>
    public M2Timer CreateTimer(string name, Action<ulong> callback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(callback);
        var timer = new M2Timer(this, _timers.Count, name, callback);
        _timers.Add(timer);
        return timer;
    }

    /// <summary>Advances time by <paramref name="ticks"/> CPU clock ticks.</summary>
    /// <param name="ticks">Number of ticks to advance.</param>
    /// <exception cref="OverflowException">Thrown when the new time exceeds the scheduler range.</exception>
    public void Advance(ulong ticks)
    {
        AdvanceTo(checked(_time + ticks));
    }

    /// <summary>Advances time to <paramref name="targetTime"/>, firing due timers in order.</summary>
    /// <param name="targetTime">Absolute scheduler time in CPU clock ticks.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="targetTime"/> is in the past.</exception>
    public void AdvanceTo(ulong targetTime)
    {
        M2PerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.SchedulerAdvanceCalls++;
        }

        M2PerformanceTimings? timings = PerformanceTimings;
        _executionOffset = 0;
        if (targetTime < _time)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetTime),
                targetTime,
                FormattableString.Invariant(
                    $"Scheduler time cannot move backwards from 0x{_time:X} to 0x{targetTime:X}."));
        }

        if (targetTime == _time && _nextExpiry > targetTime)
        {
            return;
        }

        bool fired = false;
        while (_queue.TryPeek(out M2TimerEvent pending, out _) && pending.Expiry <= targetTime)
        {
            _queue.Dequeue();
            M2Timer timer = _timers[pending.TimerId];
            if (!timer.IsScheduled || timer.Generation != pending.Generation || timer.Expiry != pending.Expiry)
            {
                continue;
            }

            _time = pending.Expiry;
            fired = true;
            if (counters is not null)
            {
                counters.SchedulerTimerEvents++;
            }

            if (timings is not null)
            {
                long start = Stopwatch.GetTimestamp();
                timer.Fire(_time);
                timings.AddTimer(timer.Name, Stopwatch.GetTimestamp() - start);
            }
            else
            {
                timer.Fire(_time);
            }
        }

        _time = targetTime;
        if (fired)
        {
            _nextExpiry = EarliestTimerExpiry();
        }
    }

    private ulong EarliestTimerExpiry()
    {
        ulong earliest = ulong.MaxValue;
        foreach (M2Timer timer in _timers)
        {
            if (timer.IsScheduled && timer.Expiry < earliest)
            {
                earliest = timer.Expiry;
            }
        }

        return earliest;
    }

    /// <summary>Advances time by one CPU clock tick, taking the common no-timer path.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AdvanceOneTick()
    {
        ulong target = _time + 1;
        if (target >= _nextExpiry)
        {
            AdvanceTo(target);
            return;
        }

        _time = target;
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(_time);
        writer.WriteUInt64(_sequence);
        writer.WriteInt32(_timers.Count);
        foreach (M2Timer timer in _timers)
        {
            writer.WriteBoolean(timer.IsScheduled);
            writer.WriteUInt64(timer.Expiry);
            writer.WriteUInt64(timer.Order);
            writer.WriteUInt64(timer.Param);
            writer.WriteUInt64(unchecked((ulong)timer.Generation));
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ulong savedTime = reader.ReadUInt64();
        ulong savedSequence = reader.ReadUInt64();
        int count = reader.ReadInt32();
        if (count != _timers.Count)
        {
            throw new InvalidOperationException(
                FormattableString.Invariant(
                    $"Scheduler state contains {count} timers, but the machine has {_timers.Count}."));
        }

        _queue.Clear();
        for (int i = 0; i < count; i++)
        {
            M2Timer timer = _timers[i];
            bool scheduled = reader.ReadBoolean();
            ulong expiry = reader.ReadUInt64();
            ulong order = reader.ReadUInt64();
            ulong param = reader.ReadUInt64();
            long generation = unchecked((long)reader.ReadUInt64());
            timer.Generation = generation;
            timer.Expiry = expiry;
            timer.Order = order;
            timer.Param = param;
            timer.IsScheduled = scheduled;
            if (scheduled)
            {
                _queue.Enqueue(
                    new M2TimerEvent(expiry, order, i, generation),
                    new M2TimerEvent(expiry, order, i, generation));
            }
        }

        _time = savedTime;
        _sequence = savedSequence;
        _executionOffset = 0;
        _nextExpiry = EarliestTimerExpiry();
    }

    internal void ScheduleAt(M2Timer timer, ulong expiry)
    {
        ulong earliestOther = ulong.MaxValue;
        foreach (M2Timer other in _timers)
        {
            if (!ReferenceEquals(other, timer) && other.IsScheduled && other.Expiry < earliestOther)
            {
                earliestOther = other.Expiry;
            }
        }

        timer.Generation++;
        timer.Expiry = expiry;
        timer.Order = _sequence++;
        timer.IsScheduled = true;
        var item = new M2TimerEvent(expiry, timer.Order, timer.Id, timer.Generation);
        _queue.Enqueue(item, item);
        _nextExpiry = expiry < earliestOther ? expiry : earliestOther;

        if (_cpuExecuting && expiry < earliestOther)
        {
            // MAME aborts the current CPU timeslice whenever the armed timer becomes
            // first_timer(), including when the previous first timer is moved later.
            _abortPending = true;
            if (PerformanceCounters is { } counters)
            {
                counters.SchedulerAbortRequests++;
            }
        }
    }

    internal void CancelTimer(M2Timer timer)
    {
        timer.Generation++;
        timer.IsScheduled = false;
        _nextExpiry = EarliestTimerExpiry();
    }
}

/// <summary>
/// A deterministic event timer owned by an <see cref="M2Scheduler"/>.
/// </summary>
public sealed class M2Timer
{
    private readonly M2Scheduler _scheduler;
    private readonly int _id;
    private readonly Action<ulong> _callback;

    internal M2Timer(M2Scheduler scheduler, int id, string name, Action<ulong> callback)
    {
        _scheduler = scheduler;
        _id = id;
        Name = name;
        _callback = callback;
    }

    /// <summary>Gets the diagnostic timer name.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public string Name { get; }

    /// <summary>Gets a value indicating whether the timer is armed.</summary>
    public bool IsScheduled { get; internal set; }

    /// <summary>Gets the absolute expiry time when armed.</summary>
    public ulong Expiry { get; internal set; }

    /// <summary>Gets the scheduling order within the expiry tick.</summary>
    public ulong Order { get; internal set; }

    /// <summary>Gets the parameter passed to the most recent callback.</summary>
    public ulong Param { get; internal set; }

    internal int Id => _id;

    internal long Generation { get; set; }

    /// <summary>Arms the timer for <paramref name="delay"/> ticks from now.</summary>
    /// <param name="delay">Delay in CPU clock ticks. Zero fires on the next scheduler advance.</param>
    /// <param name="param">Callback parameter.</param>
    public void Schedule(ulong delay, ulong param = 0)
    {
        Param = param;
        _scheduler.ScheduleAt(this, checked(_scheduler.Time + delay));
    }

    /// <summary>Arms the timer for an absolute scheduler time.</summary>
    /// <param name="absoluteTime">Absolute expiry time in CPU clock ticks.</param>
    /// <param name="param">Callback parameter.</param>
    public void ScheduleAt(ulong absoluteTime, ulong param = 0)
    {
        Param = param;
        _scheduler.ScheduleAt(this, absoluteTime < _scheduler.Time ? _scheduler.Time : absoluteTime);
    }

    /// <summary>Disarms the timer.</summary>
    public void Cancel()
    {
        _scheduler.CancelTimer(this);
    }

    internal void Fire(ulong time)
    {
        IsScheduled = false;
        _callback(Param);
    }
}

[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
internal readonly record struct M2TimerEvent(ulong Expiry, ulong Order, int TimerId, long Generation);

internal sealed class M2TimerEventComparer : IComparer<M2TimerEvent>
{
    public static M2TimerEventComparer Instance { get; } = new();

    public int Compare(M2TimerEvent x, M2TimerEvent y)
    {
        int result = x.Expiry.CompareTo(y.Expiry);
        if (result != 0)
        {
            return result;
        }

        result = x.Order.CompareTo(y.Order);
        return result != 0 ? result : x.TimerId.CompareTo(y.TimerId);
    }
}
