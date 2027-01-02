using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace FiveDo.M2;

/// <summary>
/// Host-only performance counters for one PowerPC 602 core.
/// </summary>
/// <remarks>
/// Counters are diagnostic telemetry only: they are never serialized into save states
/// and do not change emulation behavior or timing.
/// </remarks>
public sealed class M2CpuPerformanceCounters
{
    private readonly Dictionary<string, long> _unsupportedBlockOpcodes = new(StringComparer.Ordinal);

    /// <summary>Gets the number of block-cache lookups through <c>GetBlock</c>.</summary>
    public long BlockCacheLookups { get; internal set; }

    /// <summary>Gets the number of block-cache lookups resolved from an existing block.</summary>
    public long BlockCacheHits { get; internal set; }

    /// <summary>Gets the number of block-cache lookups that had to compile a window.</summary>
    public long BlockCacheMisses { get; internal set; }

    /// <summary>Gets the number of local-chain block dispatches that skipped <c>GetBlock</c>.</summary>
    public long LocalBlockDispatches { get; internal set; }

    /// <summary>Gets the number of decoded-window compilations.</summary>
    public long BlockCompilations { get; internal set; }

    /// <summary>Gets the number of explicit block recompile requests.</summary>
    public long BlockRecompileRequests { get; internal set; }

    /// <summary>Gets the number of blocks compiled to managed IL.</summary>
    public long JitBlocksCompiled { get; internal set; }

    /// <summary>Gets the number of block JIT compilation attempts that failed.</summary>
    public long JitCompileFailures { get; internal set; }

    /// <summary>Gets the total Stopwatch ticks spent compiling JIT blocks.</summary>
    public long JitCompileTicks { get; internal set; }

    /// <summary>Gets the total wall-clock milliseconds spent compiling JIT blocks.</summary>
    public double JitCompileMs => JitCompileTicks * 1000.0 / Stopwatch.Frequency;

    /// <summary>Gets the number of JIT block entries.</summary>
    public long JitBlockEntries { get; internal set; }

    /// <summary>Gets the number of JIT self-loop block entries.</summary>
    public long JitSelfLoopEntries { get; internal set; }

    /// <summary>Gets the number of local-next resolution attempts.</summary>
    public long LocalChainAttempts { get; internal set; }

    /// <summary>Gets the number of local-next attempts rejected by validity or mode checks.</summary>
    public long LocalChainRejectedState { get; internal set; }

    /// <summary>Gets the number of local-next attempts rejected because the branch does not allow chaining.</summary>
    public long LocalChainRejectedModeChange { get; internal set; }

    /// <summary>Gets the number of local-next attempts that resolved to no compatible block.</summary>
    public long LocalChainRejectedNext { get; internal set; }

    /// <summary>Gets the number of local-next attempts that resolved successfully.</summary>
    public long LocalChainSuccesses { get; internal set; }

    /// <summary>Gets the total number of interpreter block entries.</summary>
    public long InterpreterBlockEntries { get; internal set; }

    /// <summary>Gets the number of interpreter block entries for blocks still compiling below threshold.</summary>
    public long InterpreterNotCompiledBlockEntries { get; internal set; }

    /// <summary>Gets the number of interpreter block entries for blocks the JIT does not support.</summary>
    public long InterpreterUnsupportedBlockEntries { get; internal set; }

    /// <summary>Gets the number of interpreter block entries for blocks whose JIT compile failed.</summary>
    public long InterpreterCompileFailedBlockEntries { get; internal set; }

    /// <summary>Gets the number of delivered interrupts.</summary>
    public long InterruptDeliveries { get; internal set; }

    /// <summary>Gets the number of data translation requests with translation enabled.</summary>
    public long DataTranslationRequests { get; internal set; }

    /// <summary>Gets the number of protection-only cache hits.</summary>
    public long PoCacheFastHits { get; internal set; }

    /// <summary>Gets the number of protection-only cache hits with key=1 (LRU updates).</summary>
    public long PoCacheKeyHits { get; internal set; }

    /// <summary>Gets the number of protection-only cache hits with key=0 (identity bypass).</summary>
    public long PoCacheKeylessHits { get; internal set; }

    /// <summary>Gets the number of JIT blocks emitted with identity inline memory paths.</summary>
    public long JitInlineIdentityBlocks { get; internal set; }

    /// <summary>Gets the number of JIT blocks emitted with protection-only inline memory paths.</summary>
    public long JitInlinePoBlocks { get; internal set; }

    /// <summary>Gets the number of virtual-TLB fast-path data hits.</summary>
    public long VtlbFastHits { get; internal set; }

    /// <summary>Gets the number of data translation requests that took a slow path.</summary>
    public long DataTranslationSlowPaths { get; internal set; }

    /// <summary>Gets the number of <c>TranslateAddress</c> calls that took a slow path.</summary>
    public long TranslationSlowPathCalls { get; internal set; }

    /// <summary>Gets the number of protection-only translation slow paths.</summary>
    public long PoSlowPathCalls { get; internal set; }

    /// <summary>Gets the number of normal-page translation slow paths.</summary>
    public long NormalPageSlowPathCalls { get; internal set; }

    /// <summary>Gets the number of architectural TLB lookups.</summary>
    public long TlbLookups { get; internal set; }

    /// <summary>Gets the number of architectural TLB lookup hits.</summary>
    public long TlbHits { get; internal set; }

    /// <summary>Gets the number of architectural TLB lookup misses.</summary>
    public long TlbMisses { get; internal set; }

    /// <summary>Gets the number of generated TLB-miss exceptions.</summary>
    public long TlbMissExceptions { get; internal set; }

    /// <summary>Gets the number of software TLB reloads through <c>tlbli</c>/<c>tlbld</c>.</summary>
    public long SoftwareTlbRefills { get; internal set; }

    /// <summary>Gets the number of virtual-TLB fills.</summary>
    public long VtlbRefills { get; internal set; }

    /// <summary>Gets the number of guest stores observed by the code-write tracker.</summary>
    public long CodeWriteNotifications { get; internal set; }

    /// <summary>Gets the number of guest writes that bumped the code-write generation.</summary>
    public long CodeWriteInvalidations { get; internal set; }

    /// <summary>Gets the number of explicit decoded-code cache flushes.</summary>
    public long CodeCacheFlushes { get; internal set; }

    /// <summary>
    /// Gets the histogram of first unsupported opcodes in blocks that cannot be JIT-compiled.
    /// </summary>
    public IReadOnlyDictionary<string, long> UnsupportedBlockOpcodes => _unsupportedBlockOpcodes;

    internal void RecordUnsupportedOpcode(uint raw)
    {
        uint opcode = raw >> 26;
        string key = opcode is 0x13 or 0x1F
            ? FormattableString.Invariant($"0x{opcode:X2}/xo=0x{(raw >> 1) & 0x3FFu:X3}")
            : FormattableString.Invariant($"0x{opcode:X2}");
        _unsupportedBlockOpcodes.TryGetValue(key, out long count);
        _unsupportedBlockOpcodes[key] = count + 1;
    }
}

/// <summary>
/// Host-only performance counters for an M2 machine, its CPUs, buses, and scheduler.
/// </summary>
/// <remarks>
/// Counters are diagnostic telemetry only: they are never serialized into save states
/// and do not change emulation behavior or timing.
/// </remarks>
public sealed class M2PerformanceCounters
{
    /// <summary>Gets the host-only counters for CPU 1.</summary>
    public M2CpuPerformanceCounters Cpu1 { get; } = new();

    /// <summary>Gets the host-only counters for CPU 2.</summary>
    public M2CpuPerformanceCounters Cpu2 { get; } = new();

    /// <summary>Gets the number of machine scheduler slices executed by <c>RunUntilTime</c>.</summary>
    public long MachineRunSlices { get; internal set; }

    /// <summary>Gets the number of scheduler <c>AdvanceTo</c> calls.</summary>
    public long SchedulerAdvanceCalls { get; internal set; }

    /// <summary>Gets the number of scheduler timer callbacks fired.</summary>
    public long SchedulerTimerEvents { get; internal set; }

    /// <summary>Gets the number of CPU timeslice abort requests raised when arming earlier timers.</summary>
    public long SchedulerAbortRequests { get; internal set; }

    /// <summary>Gets the number of physical bus accesses handled by <c>M2Bus</c>.</summary>
    public long BusAccesses { get; internal set; }

    /// <summary>Gets the number of bus accesses routed to a mapped device region.</summary>
    public long BusDeviceAccesses { get; internal set; }

    /// <summary>Gets the number of bus accesses to unmapped addresses.</summary>
    public long BusUnmappedAccesses { get; internal set; }
}

/// <summary>
/// Host-only optional phase timings for an M2 machine.
/// </summary>
/// <remarks>
/// Timings are collected with <see cref="Stopwatch"/> only when attached through
/// <c>M2Machine.EnablePerformanceTimings</c> or the corresponding device properties.
/// Categories may nest: for example TE execution runs inside CPU time and scheduler
/// timers run inside <see cref="SchedulerMs"/>. Never serialized into save states.
/// </remarks>
public sealed class M2PerformanceTimings
{
    private readonly Dictionary<string, double> _timerMs = new(StringComparer.Ordinal);

    /// <summary>Gets the wall-clock milliseconds spent executing CPU 1 slices.</summary>
    public double Cpu1Ms { get; private set; }

    /// <summary>Gets the wall-clock milliseconds spent executing CPU 2 slices.</summary>
    public double Cpu2Ms { get; private set; }

    /// <summary>Gets the wall-clock milliseconds spent executing DSPP cycles.</summary>
    public double DsppMs { get; private set; }

    /// <summary>Gets the wall-clock milliseconds spent in scheduler <c>AdvanceTo</c> calls.</summary>
    public double SchedulerMs { get; private set; }

    /// <summary>Gets the wall-clock milliseconds spent in Triangle Engine command execution.</summary>
    public double TeExecuteMs { get; private set; }

    /// <summary>Gets the wall-clock milliseconds spent rendering VDU frames.</summary>
    public double VduRenderMs { get; private set; }

    /// <summary>Gets scheduler timer callback milliseconds grouped by timer name.</summary>
    public IReadOnlyDictionary<string, double> TimerMs => _timerMs;

    /// <summary>Gets audio timer callback milliseconds (<c>bda-dac</c>, <c>ymz-sound-update</c>).</summary>
    public double AudioMs { get; private set; }

    /// <summary>Gets VDU interrupt and frame timer callback milliseconds.</summary>
    public double VduMs { get; private set; }

    /// <summary>Gets Triangle Engine command-done timer callback milliseconds.</summary>
    public double TeTimerMs { get; private set; }

    /// <summary>Gets MPEG parser timer callback milliseconds.</summary>
    public double MpegMs { get; private set; }

    /// <summary>Gets CDE/CR589 and LCCD timer callback milliseconds.</summary>
    public double CdMs { get; private set; }

    /// <summary>Gets CDE and control-port DMA timer callback milliseconds.</summary>
    public double DmaMs { get; private set; }

    /// <summary>Gets RTC/timekeeper timer callback milliseconds.</summary>
    public double RtcMs { get; private set; }

    /// <summary>Gets PowerPC decrementer timer callback milliseconds.</summary>
    public double PpcDecrementerMs { get; private set; }

    /// <summary>Gets timer callback milliseconds for timers not in the named categories.</summary>
    public double OtherTimerMs { get; private set; }

    internal void AddCpu1(long stopwatchTicks) => Cpu1Ms += ToMilliseconds(stopwatchTicks);

    internal void AddCpu2(long stopwatchTicks) => Cpu2Ms += ToMilliseconds(stopwatchTicks);

    internal void AddDspp(long stopwatchTicks) => DsppMs += ToMilliseconds(stopwatchTicks);

    internal void AddScheduler(long stopwatchTicks) => SchedulerMs += ToMilliseconds(stopwatchTicks);

    internal void AddTeExecute(long stopwatchTicks) => TeExecuteMs += ToMilliseconds(stopwatchTicks);

    internal void AddVduRender(long stopwatchTicks) => VduRenderMs += ToMilliseconds(stopwatchTicks);

    internal void AddTimer(string name, long stopwatchTicks)
    {
        double milliseconds = ToMilliseconds(stopwatchTicks);
        _timerMs.TryGetValue(name, out double current);
        _timerMs[name] = current + milliseconds;
        switch (name)
        {
            case "bda-dac":
            case "ymz-sound-update":
                AudioMs += milliseconds;
                break;
            case "vdu-vint0":
            case "vdu-vint1":
            case "vdu-frame":
                VduMs += milliseconds;
                break;
            case "te-done":
                TeTimerMs += milliseconds;
                break;
            case "mpeg-parse":
                MpegMs += milliseconds;
                break;
            case "cr589-busy":
            case "cde-cd-ready":
            case "cde-cd-command":
            case "cde-cd-status":
            case "cde-lccd-play":
            case "cde-lccd-wdata":
                CdMs += milliseconds;
                break;
            case "cde-dma1":
            case "cde-dma2":
            case "ctrlport-dma":
                DmaMs += milliseconds;
                break;
            case "m48t58-tick":
            case "splitterjr-tick":
                RtcMs += milliseconds;
                break;
            case "ppc-dec":
                PpcDecrementerMs += milliseconds;
                break;
            default:
                OtherTimerMs += milliseconds;
                break;
        }
    }

    private static double ToMilliseconds(long stopwatchTicks)
    {
        return stopwatchTicks * 1000.0 / Stopwatch.Frequency;
    }
}
