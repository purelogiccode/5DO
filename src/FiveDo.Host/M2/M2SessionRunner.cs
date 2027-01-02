using System;
using System.Diagnostics;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Runs an <see cref="M2Session"/> on a dedicated real-time thread, delivering raw frames
/// and accepting input snapshots.
/// </summary>
public sealed class M2SessionRunner : IDisposable
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

    private readonly M2Session _session;
    private readonly M2Machine _machine;
    private readonly IAppLogger _logger;
    private readonly Action<M2RawFrame>? _frameSink;
    private readonly object _gate = new();
    private Thread? _thread;
    private volatile bool _stopFlag;
    private bool _stop;
    private int _pauseRequests;
    private bool _paused;
    private bool _faulted;
    private bool _disposed;
    private M2InputState _pendingInput;
    private bool _inputDirty;
    private long _fields;
    private long _frames;

    /// <summary>Initializes a new M2 runner for a session.</summary>
    /// <param name="session">Booted M2 session.</param>
    /// <param name="frameSink">Optional callback invoked on the core thread for completed frames.</param>
    /// <param name="audioSink">Optional audio sink receiving 44.1 kHz interleaved stereo samples.</param>
    /// <param name="logger">Optional logger for faults and lifecycle messages.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is null.</exception>
    public M2SessionRunner(
        M2Session session,
        Action<M2RawFrame>? frameSink = null,
        IM2AudioSink? audioSink = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _machine = session.Machine;
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Machine);
        _frameSink = frameSink;
        _pendingInput = _machine.Input;
        _machine.Vdu.FrameSink = new CallbackFrameSink(this);
        if (audioSink is not null)
        {
            _machine.AudioSink = audioSink;
        }
    }

    /// <summary>Raised on the core thread when the emulation loop faults.</summary>
    public event EventHandler? Faulted;

    /// <summary>Gets the exception that faulted the core thread, or null while healthy.</summary>
    public Exception? Fault { get; private set; }

    /// <summary>Gets a value indicating whether the core thread is running.</summary>
    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _thread is { IsAlive: true } && !_faulted;
            }
        }
    }

    /// <summary>Gets a value indicating whether the core thread is paused.</summary>
    public bool IsPaused
    {
        get
        {
            lock (_gate)
            {
                return _paused;
            }
        }
    }

    /// <summary>Gets the number of emulated field periods completed.</summary>
    public long Fields => Interlocked.Read(ref _fields);

    /// <summary>Gets the number of completed frames delivered to the frame sink.</summary>
    public long Frames => Interlocked.Read(ref _frames);

    /// <summary>Gets the session's field refresh rate in hertz.</summary>
    public double RefreshRateHz => _session.RefreshRateHz;

    /// <summary>Starts the dedicated core thread.</summary>
    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread is { IsAlive: true })
            {
                return;
            }

            _stop = false;
            _stopFlag = false;
            _pauseRequests = 0;
            _paused = false;
            _faulted = false;
            Fault = null;
            _thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "5DO M2 Core",
            };
            _thread.Start();
        }
    }

    /// <summary>Pauses the core thread and waits until the loop acknowledges the pause.</summary>
    /// <returns><see langword="true"/> when the core loop acknowledged the pause.</returns>
    public bool Pause()
    {
        lock (_gate)
        {
            if (_thread is null || !_thread.IsAlive || _faulted)
            {
                return false;
            }

            _pauseRequests++;
            Monitor.PulseAll(_gate);
            var deadline = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 2);
            while (!_paused && !_faulted && _thread.IsAlive && Stopwatch.GetTimestamp() < deadline)
            {
                Monitor.Wait(_gate, 20);
            }

            if (_paused && !_faulted && _thread.IsAlive)
            {
                return true;
            }

            _pauseRequests = Math.Max(0, _pauseRequests - 1);
            Monitor.PulseAll(_gate);
            return false;
        }
    }

    /// <summary>Releases one pause request and wakes the core thread when none remain.</summary>
    public void Resume()
    {
        lock (_gate)
        {
            if (_pauseRequests > 0)
            {
                _pauseRequests--;
            }

            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Stages a new input snapshot for the next emulated field.</summary>
    /// <param name="input">Input snapshot to apply.</param>
    public void SetInput(M2InputState input)
    {
        lock (_gate)
        {
            _pendingInput = input;
            _inputDirty = true;
        }
    }

    /// <summary>
    /// Runs an action safely against the machine, pausing the core thread when necessary.
    /// </summary>
    /// <param name="action">Action receiving the machine.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is null.</exception>
    public void Invoke(Action<M2Machine> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        bool resumeAfter = false;
        bool needsPause;
        bool faulted;
        lock (_gate)
        {
            needsPause = _thread is { IsAlive: true } && Thread.CurrentThread != _thread;
            faulted = _faulted;
        }

        if (needsPause)
        {
            if (faulted)
            {
                throw new InvalidOperationException(
                    "The 3DO M2 core thread faulted; the machine action was not applied.");
            }

            if (TryPauseForInvoke())
            {
                resumeAfter = true;
            }
            else
            {
                lock (_gate)
                {
                    if (_thread is { IsAlive: true })
                    {
                        throw new InvalidOperationException(
                            "The 3DO M2 core thread did not pause; the machine action was not applied.");
                    }
                }
            }
        }

        try
        {
            action(_machine);
        }
        finally
        {
            if (resumeAfter)
            {
                Resume();
            }
        }
    }

    private bool TryPauseForInvoke()
    {
        lock (_gate)
        {
            if (_thread is null || !_thread.IsAlive)
            {
                return false;
            }

            if (_faulted)
            {
                return false;
            }

            _pauseRequests++;
            Monitor.PulseAll(_gate);
            var deadline = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 2);
            while (!_paused && !_faulted && _thread.IsAlive && Stopwatch.GetTimestamp() < deadline)
            {
                Monitor.Wait(_gate, 20);
            }

            if (_paused && !_faulted && _thread.IsAlive)
            {
                return true;
            }

            _pauseRequests = Math.Max(0, _pauseRequests - 1);
            Monitor.PulseAll(_gate);
            return false;
        }
    }

    /// <summary>Stops the core thread and waits for it to exit.</summary>
    /// <returns><see langword="true"/> when the thread stopped within the timeout.</returns>
    public bool StopAndWait()
    {
        Thread? thread;
        _stopFlag = true;
        lock (_gate)
        {
            _stop = true;
            _pauseRequests = 0;
            Monitor.PulseAll(_gate);
            thread = _thread;
        }

        if (thread is not null && thread != Thread.CurrentThread && thread.IsAlive && !thread.Join(StopTimeout))
        {
            return false;
        }

        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread))
            {
                _thread = null;
            }

            _paused = false;
            Monitor.PulseAll(_gate);
        }

        return true;
    }

    /// <summary>Stops the core thread and detaches the frame/audio sinks.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = StopAndWait();
        _machine.Vdu.FrameSink = null;
        _machine.AudioSink = null;
    }

    private void Run()
    {
        try
        {
            double fieldRate = _machine.Timing.RefreshRateHz;
            double ticksPerField = Stopwatch.Frequency / fieldRate;
            double nextDeadline = Stopwatch.GetTimestamp();
            while (true)
            {
                bool resumed = WaitWhilePaused();
                if (_stopFlag)
                {
                    return;
                }

                if (resumed)
                {
                    nextDeadline = Stopwatch.GetTimestamp();
                }

                ApplyPendingInput();
                ulong target = _machine.Timing.FrameStartTick(_machine.Timing.FrameAt(_machine.Scheduler.Time) + 1);
                _machine.RunUntilTime(target);
                Interlocked.Increment(ref _fields);
                nextDeadline += ticksPerField;
                WaitUntil(nextDeadline);
                long now = Stopwatch.GetTimestamp();
                if (now - nextDeadline > (long)(ticksPerField * 5))
                {
                    nextDeadline = now;
                }
            }
        }
        catch (Exception exception)
        {
            Fault = exception;
            lock (_gate)
            {
                _faulted = true;
                _paused = false;
                Monitor.PulseAll(_gate);
            }

            _logger.ForCategory(LogCategory.Machine).Error("3DO M2 core thread faulted.", exception);
            Faulted?.Invoke(this, EventArgs.Empty);
            lock (_gate)
            {
                if (ReferenceEquals(_thread, Thread.CurrentThread))
                {
                    _thread = null;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _paused = false;
                Monitor.PulseAll(_gate);
            }
        }
    }

    private bool WaitWhilePaused()
    {
        bool paused = false;
        lock (_gate)
        {
            while (_pauseRequests > 0 && !_stop)
            {
                paused = true;
                _paused = true;
                Monitor.PulseAll(_gate);
                while (_pauseRequests > 0 && !_stop)
                {
                    Monitor.Wait(_gate);
                }
            }

            if (_paused)
            {
                _paused = false;
                Monitor.PulseAll(_gate);
            }
        }

        return paused;
    }

    private void ApplyPendingInput()
    {
        M2InputState input;
        lock (_gate)
        {
            if (!_inputDirty)
            {
                return;
            }

            input = _pendingInput;
            _inputDirty = false;
        }

        _machine.Input = input;
    }

    private void WaitUntil(double deadline)
    {
        while (!_stopFlag)
        {
            long remaining = (long)(deadline - Stopwatch.GetTimestamp());
            if (remaining <= 0)
            {
                return;
            }

            double milliseconds = remaining * 1000.0 / Stopwatch.Frequency;
            if (milliseconds > 2.0)
            {
                Thread.Sleep((int)milliseconds - 1);
            }
            else
            {
                Thread.SpinWait(64);
            }
        }
    }

    private void OnFrame(M2RawFrame frame)
    {
        Interlocked.Increment(ref _frames);
        _frameSink?.Invoke(frame);
    }

    private sealed class CallbackFrameSink(M2SessionRunner owner) : IM2FrameSink
    {
        public void Submit(M2RawFrame frame) => owner.OnFrame(frame);
    }
}
