using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private enum PpcTimingOp : byte
    {
        Normal,
        Memory,
        BranchConditional,
        Branch,
        RegisterBranch,
        Sc,
        Rfi,
        Mtmsr,
        SlowSprRead,
        SlowSprWrite,
    }

    private enum IdleLoopOutcome : byte
    {
        SliceExited,
        Interrupt,
    }

    private int _pendingCycles;
    private bool _checkInts;
    private ulong _runTarget;
    private bool _sliceExited;
    private bool _sliceAborted;
    private bool _strictOutOfCycles;
    private bool _lastBranchTaken;
    private bool _externalControlTransfer;
    private bool _softResetPending;
    private ulong _standaloneTime;
    private uint _selfLoopExpectedGeneration;

    /// <summary>
    /// Advances the CPU through a MAME-compatible scheduler timeslice ending at
    /// <paramref name="targetTime"/> absolute CPU clock ticks.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal bool RunToTime(ulong targetTime, bool strictOutOfCycles = false)
    {
        _strictOutOfCycles = strictOutOfCycles;
        if (_softResetPending)
        {
            _softResetPending = false;
            SoftReset();
        }

        if (targetTime <= _cycles)
        {
            return false;
        }

        M2CpuPerformanceCounters? counters = PerformanceCounters;
        M2Scheduler? scheduler = _scheduler;
        _runTarget = targetTime;
        _sliceExited = false;
        _sliceAborted = false;
        scheduler?.BeginCpuExecution(_cycles);
        if (scheduler is null)
        {
            UpdateDecrementer();
        }

        try
        {
            if ((_irqPending & 0x07u) != 0 && (_msr & MsrEe) != 0)
            {
                TakeInterrupt(_pc);
                _pendingCycles = 0;
                _checkInts = false;
            }

            DecodedBlock? nextLocalBlock = null;
            bool nextLocalNeedsValidation = false;
            bool idleLoopProbeAttempted = false;
            while (!_sliceExited)
            {
                if ((_msr & MsrPow) != 0
                    && !idleLoopProbeAttempted
                    && counters is null
                    && _pendingCycles == 0
                    && !_checkInts
                    && scheduler is not null)
                {
                    idleLoopProbeAttempted = true;
                    if (TryGetIdleLoop(_pc, out IdleLoopInfo idleLoop, out int idleState))
                    {
                        IdleLoopOutcome idleOutcome = RunIdleLoopSlice(idleLoop, idleState);
                        if (idleOutcome == IdleLoopOutcome.SliceExited || _sliceExited)
                        {
                            break;
                        }

                        continue;
                    }
                }

                DecodedBlock block;
                bool validateLocalEntry = nextLocalNeedsValidation;
                nextLocalNeedsValidation = false;
                try
                {
                    if (nextLocalBlock is not null)
                    {
                        if (counters is not null)
                        {
                            counters.LocalBlockDispatches++;
                        }

                        block = nextLocalBlock;
                        nextLocalBlock = null;
                        if (validateLocalEntry && block.IsSequenceStart && !ValidateHashBlock(block))
                        {
                            block = RecompileBlockAt(block);
                        }
                    }
                    else
                    {
                        block = GetBlock(_pc);
                    }

                    if (block.TlbCheck
                        && !CheckAndRefillBlockTlb(block, out bool tlbRecompile)
                        && tlbRecompile)
                    {
                        block = RecompileBlockAt(block);
                    }
                }
                catch (CpuException exception)
                {
                    HandleCpuException(exception, _pc);
                    continue;
                }

                _externalControlTransfer = false;

                JitBlockDelegate? jit = block.Jit;
                if (jit is not null && block.JitInlineGeneration != _memoryInlineKindGeneration)
                {
                    if (block.JitInlineKind == _memoryInlineKind)
                    {
                        block.JitInlineGeneration = _memoryInlineKindGeneration;
                    }
                    else
                    {
                        block.Jit = null;
                        jit = null;
                    }
                }

                if (jit is null)
                {
                    jit = TryCompileJitBlock(block, counters);
                }

                bool blockCompleted;
                if (jit is not null)
                {
                    if (counters is not null)
                    {
                        counters.JitBlockEntries++;
                        if (block.JitSelfLoop)
                        {
                            counters.JitSelfLoopEntries++;
                        }
                    }

                    if (block.JitSelfLoop)
                    {
                        _selfLoopExpectedGeneration = _codeWriteGeneration;
                    }

                    try
                    {
                        blockCompleted = jit(this) == 0;
                    }
                    catch (CpuException exception)
                    {
                        blockCompleted = false;
                        uint faultPc = unchecked(_pc - 4);
                        int faultCycles = 0;
                        if (faultPc >= block.StartPc)
                        {
                            int faultIndex = (int)((faultPc - block.StartPc) >> 2);
                            if (faultIndex < block.Instructions.Length && block.Instructions[faultIndex].Pc == faultPc)
                            {
                                faultCycles = block.Instructions[faultIndex].Cycles;
                                _instructionsExecuted += faultIndex + 1;
                            }
                        }

                        HandleCpuException(exception, faultPc, faultCycles);
                    }

                    if (scheduler is not null && scheduler.ConsumeAbortRequest())
                    {
                        _sliceAborted = true;
                    }
                }
                else
                {
                    if (counters is not null)
                    {
                        counters.InterpreterBlockEntries++;
                        if (block.JitCompileFailed)
                        {
                            counters.InterpreterCompileFailedBlockEntries++;
                        }
                        else if (block.JitLimit < JitMinInstructions)
                        {
                            counters.InterpreterUnsupportedBlockEntries++;
                        }
                        else
                        {
                            counters.InterpreterNotCompiledBlockEntries++;
                        }
                    }

                    blockCompleted = ExecuteBlock(block);
                }

                if (_softResetPending)
                {
                    ApplyDeferredSoftReset();
                }

                if (blockCompleted
                    && !_sliceExited
                    && !_externalControlTransfer)
                {
                    nextLocalBlock = TryResolveLocalNextFast(block, _pc);
                    if (nextLocalBlock is null)
                    {
                        nextLocalBlock = ResolveLocalNext(block, _pc);
                    }

                    if (nextLocalBlock is not null && nextLocalBlock.IsSequenceStart)
                    {
                        // Always validate a sequence entry reached locally. MAME skips
                        // the preamble on an intrablock branch label, but a generated
                        // thunk can be rewritten in place without an ICBI, so keep the
                        // checksum check here to avoid executing stale instructions.
                        nextLocalNeedsValidation = true;
                    }
                }
            }
        }
        finally
        {
            scheduler?.EndCpuExecution();
        }

        return _sliceExited && _cycles < targetTime;
    }

    /// <summary>
    /// Advances the CPU by one master clock cycle using MAME's PowerPC 602 cycle
    /// model: unflushed instruction costs accumulate until a sequence or memory
    /// boundary commits them, and exception handlers discard pending cycles.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepCycle()
    {
        if (_scheduler is not null)
        {
            StepCycleScheduled();
            return;
        }

        _standaloneTime++;
        if (!_softResetPending && _standaloneTime <= _cycles)
        {
            return;
        }

        RunToTime(_standaloneTime);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StepCycleScheduled()
    {
        RunToTime(_scheduler!.BaseTime + 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsOutOfCyclesAt(ulong cycles)
    {
        return _strictOutOfCycles ? cycles > _runTarget : cycles >= _runTarget;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private JitBlockDelegate? TryCompileJitBlock(DecodedBlock block, M2CpuPerformanceCounters? counters)
    {
        block.HitCount++;
        if (block.JitCompileFailed || block.JitLimit < JitMinInstructions || block.HitCount < JitCompileThreshold)
        {
            return null;
        }

        long compileStart = Stopwatch.GetTimestamp();
        JitBlockDelegate? compiled = CompileJitBlock(block);
        long compileTicks = Stopwatch.GetTimestamp() - compileStart;
        _jitCompileTicks += compileTicks;
        if (counters is not null)
        {
            counters.JitCompileTicks += compileTicks;
        }

        if (compiled is not null)
        {
            block.Jit = compiled;
            _jitBlocksCompiled++;
            if (counters is not null)
            {
                counters.JitBlocksCompiled++;
            }

            return compiled;
        }

        block.JitCompileFailed = true;
        if (counters is not null)
        {
            counters.JitCompileFailures++;
        }

        return null;
    }

    private IdleLoopOutcome RunIdleLoopSlice(IdleLoopInfo loop, int state)
    {
        _externalControlTransfer = false;
        PollSchedulerAbort();
        if (loop.HasFetchTlb && loop.FetchLruBit != 0)
        {
            if (loop.FetchLruSet)
            {
                _itlbLruMask |= loop.FetchLruBit;
            }
            else
            {
                _itlbLruMask &= ~loop.FetchLruBit;
            }
        }

        ulong cycles = _cycles;
        long instructions = _instructionsExecuted;
        bool lastBranchTaken = _lastBranchTaken;
        if (state == 2)
        {
            instructions++;
            lastBranchTaken = true;
            state = 0;
        }
        else if (state == 1)
        {
            instructions++;
            cycles++;
            if (_sliceAborted || IsOutOfCyclesAt(cycles))
            {
                _cycles = cycles;
                _instructionsExecuted = instructions;
                _lastBranchTaken = lastBranchTaken;
                _pc = loop.BranchPc;
                _sliceExited = true;
                return IdleLoopOutcome.SliceExited;
            }

            instructions++;
            lastBranchTaken = true;
            state = 0;
        }

        if (state == 0)
        {
            bool irqWillFire = (_irqPending & 0x07u) != 0 && (_msr & MsrEe) != 0;
            if (!irqWillFire && !_sliceAborted)
            {
                ulong skipIterations = 0;
                if (_strictOutOfCycles)
                {
                    if (_runTarget >= cycles)
                    {
                        skipIterations = (_runTarget - cycles) / 5;
                    }
                }
                else if (_runTarget > cycles)
                {
                    skipIterations = (_runTarget - 1 - cycles) / 5;
                }

                if (skipIterations > 0)
                {
                    cycles += skipIterations * 5;
                    instructions += (long)skipIterations * 6;
                    _msr |= MsrPow;
                    _gpr[loop.SysReg] = _msr;
                    lastBranchTaken = true;
                }
            }

            _msr |= MsrPow;
            _gpr[loop.SysReg] = _msr;
            instructions += 4;
            cycles += 4;

            if (irqWillFire)
            {
                _cycles = cycles;
                _instructionsExecuted = instructions;
                _lastBranchTaken = false;
                TakeInterrupt(loop.IsyncPc);
                _checkInts = false;
                if (IsOutOfCycles())
                {
                    _sliceExited = true;
                }

                return IdleLoopOutcome.Interrupt;
            }

            if (_sliceAborted || IsOutOfCyclesAt(cycles))
            {
                _cycles = cycles;
                _instructionsExecuted = instructions;
                _lastBranchTaken = lastBranchTaken;
                _pc = loop.IsyncPc;
                _sliceExited = true;
                return IdleLoopOutcome.SliceExited;
            }

            cycles++;
            instructions++;
            _cycles = cycles;
            _instructionsExecuted = instructions;
            _lastBranchTaken = lastBranchTaken;
            _pc = loop.BranchPc;
            _sliceExited = true;
            return IdleLoopOutcome.SliceExited;
        }

        _cycles = cycles;
        _instructionsExecuted = instructions;
        _lastBranchTaken = lastBranchTaken;
        _pc = loop.StartPc;
        _sliceExited = true;
        return IdleLoopOutcome.SliceExited;
    }

    /// <summary>
    /// Advances the CPU by one MAME scheduler timeslice of <paramref name="cycles"/>
    /// clock ticks.
    /// </summary>
    public void RunCycles(ulong cycles)
    {
        if (cycles == 0)
        {
            return;
        }

        if (_scheduler is null)
        {
            for (ulong i = 0; i < cycles; i++)
            {
                StepCycle();
            }

            return;
        }

        ulong target = checked(_scheduler.BaseTime + cycles);
        RunToTime(target);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool ExecuteBlock(DecodedBlock block)
    {
        if (block.Invalid)
        {
            return false;
        }

        int index = 0;
        DecodedInstruction[] instructions = block.Instructions;
        int length = instructions.Length;
        M2Scheduler? scheduler = _scheduler;
        while (index < length)
        {
            ref readonly DecodedInstruction instruction = ref instructions[index++];
            uint instructionPc = instruction.Pc;
            if (instructionPc != _pc)
            {
                return false;
            }

            bool preflushed = false;
            PpcTimingOp timingOp = instruction.TimingOp;
            int cycles = instruction.Cycles;
            bool endsSequence = instruction.EndsSequence;
            if (timingOp is PpcTimingOp.SlowSprRead or PpcTimingOp.SlowSprWrite)
            {
                if (PreFlushSlowSpr(instructionPc, cycles))
                {
                    return false;
                }

                preflushed = true;
            }

            uint instructionRaw = instruction.Raw;
            _pc = unchecked(instructionPc + 4);
            try
            {
                ExecuteInstruction(instructionRaw, instructionPc);
            }
            catch (CpuException exception)
            {
                HandleCpuException(exception, instructionPc, cycles);
                return false;
            }

            if (timingOp == PpcTimingOp.Normal && !endsSequence)
            {
                if (scheduler is not null && scheduler.ConsumeAbortRequest())
                {
                    _sliceAborted = true;
                }

                _pendingCycles += cycles;
                if (_softResetPending)
                {
                    ApplyDeferredSoftReset();
                    return false;
                }

                if (_pc != unchecked(instructionPc + 4))
                {
                    return false;
                }

                continue;
            }

            bool stop = ApplyInstructionTiming(
                timingOp,
                instructionPc,
                cycles,
                instruction.UnconditionalBranch,
                endsSequence,
                preflushed);
            if (_softResetPending)
            {
                ApplyDeferredSoftReset();
                return false;
            }

            if (stop)
            {
                return index >= length;
            }
        }

        return !_sliceExited;
    }

    private void HandleCpuException(CpuException exception, uint pc, int faultingCycles = 0)
    {
        int cycles = _pendingCycles + faultingCycles;
        if (cycles > 0)
        {
            _cycles += (ulong)cycles;
            if (_scheduler is null)
            {
                UpdateDecrementer();
            }
        }

        _pendingCycles = 0;
        _checkInts = false;
        _lastBranchTaken = false;
        _externalControlTransfer = true;
        TakeException(exception, pc);
        if (IsOutOfCycles())
        {
            _sliceExited = true;
        }
    }

    private bool PreFlushSlowSpr(uint pc, int cycles)
    {
        _pendingCycles += cycles;
        if (_checkInts)
        {
            _checkInts = false;
            if ((_irqPending & 0x07u) != 0 && (_msr & MsrEe) != 0)
            {
                CommitPendingCycles();
                TakeInterrupt(pc);
                _pendingCycles = 0;
                if (IsOutOfCycles())
                {
                    _sliceExited = true;
                }

                return true;
            }
        }

        if (_pendingCycles > 0)
        {
            _cycles += (ulong)_pendingCycles;
            _pendingCycles = 0;
            if (_scheduler is null)
            {
                UpdateDecrementer();
            }
        }

        return false;
    }

    private bool ApplyInstructionTiming(
        PpcTimingOp timingOp,
        uint instructionPc,
        int cycles,
        bool unconditionalBranch,
        bool endsSequence,
        bool preflushed)
    {
        PollSchedulerAbort();
        switch (timingOp)
        {
            case PpcTimingOp.SlowSprRead:
                return false;
            case PpcTimingOp.SlowSprWrite:
                _checkInts = true;
                return FlushTiming(allowExit: true, unchecked(instructionPc + 4)) || endsSequence;
            case PpcTimingOp.Sc:
                _pendingCycles = 0;
                _checkInts = false;
                return true;
            case PpcTimingOp.Rfi:
                {
                    _pendingCycles += cycles;
                    _checkInts = true;
                    uint returnPc = _pc;
                    FlushTiming(allowExit: true, returnPc);
                    return true;
                }

            case PpcTimingOp.Mtmsr:
                _pendingCycles += cycles;
                _checkInts = true;
                FlushTiming(allowExit: true, unchecked(instructionPc + 4));
                return true;
            case PpcTimingOp.BranchConditional:
            case PpcTimingOp.Branch:
            case PpcTimingOp.RegisterBranch:
                {
                    _pendingCycles += cycles;
                    bool taken = unconditionalBranch || _lastBranchTaken;
                    if (taken)
                    {
                        FlushTiming(allowExit: true, _pc);
                    }
                    else if (endsSequence)
                    {
                        FlushTiming(allowExit: true, unchecked(instructionPc + 4));
                    }

                    return true;
                }

            case PpcTimingOp.Memory:
                _pendingCycles += cycles;
                if (FlushTiming(allowExit: true, unchecked(instructionPc + 4)))
                {
                    return true;
                }

                return endsSequence || _pc != unchecked(instructionPc + 4);
            default:
                if (preflushed)
                {
                    return endsSequence;
                }

                _pendingCycles += cycles;
                if (endsSequence)
                {
                    FlushTiming(allowExit: true, unchecked(instructionPc + 4));
                    return true;
                }

                return _pc != unchecked(instructionPc + 4);
        }
    }

    private bool FlushTiming(bool allowExit, uint param)
    {
        if (_checkInts)
        {
            _checkInts = false;
            if ((_irqPending & 0x07u) != 0 && (_msr & MsrEe) != 0)
            {
                CommitPendingCycles();
                TakeInterrupt(param);
                _pendingCycles = 0;
                _lastBranchTaken = false;
                if (IsOutOfCycles())
                {
                    _sliceExited = true;
                }

                return true;
            }
        }

        if (_pendingCycles > 0)
        {
            _cycles += (ulong)_pendingCycles;
            _pendingCycles = 0;
            if (_scheduler is null)
            {
                UpdateDecrementer();
            }

            if (allowExit && (_sliceAborted || IsOutOfCycles()))
            {
                _pc = param;
                _sliceExited = true;
                return true;
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PollSchedulerAbort()
    {
        if (_scheduler is not null && _scheduler.ConsumeAbortRequest())
        {
            _sliceAborted = true;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsOutOfCycles()
    {
        return _strictOutOfCycles ? _cycles > _runTarget : _cycles >= _runTarget;
    }

    private void CommitPendingCycles()
    {
        if (_pendingCycles <= 0)
        {
            return;
        }

        _cycles += (ulong)_pendingCycles;
        _pendingCycles = 0;
        if (_scheduler is null)
        {
            UpdateDecrementer();
        }
    }

    private DecodedBlock RecompileBlockAt(DecodedBlock block)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.BlockRecompileRequests++;
        }

        uint pc = block.StartPc;
        uint mode = block.Mode;
        CompileWindow(pc, mode);
        if (_blocksByPc.TryGetValue(HashKey(mode, pc), out DecodedBlock? replacement)
            && !replacement.Invalid
            && !replacement.Window.Invalid)
        {
            return replacement;
        }

        return ThrowFetchFault(pc);
    }

    private void ApplyDeferredSoftReset()
    {
        _softResetPending = false;
        SoftReset();
        _externalControlTransfer = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ResetInstructionTimingState()
    {
        _pendingCycles = 0;
        _checkInts = false;
        _sliceExited = false;
        _sliceAborted = false;
        _lastBranchTaken = false;
        _externalControlTransfer = false;
    }

    private static PpcTimingOp ClassifyTimingOp(uint raw)
    {
        uint opcode = raw >> 26;
        switch (opcode)
        {
            case 0x10:
                return PpcTimingOp.BranchConditional;
            case 0x11:
                return PpcTimingOp.Sc;
            case 0x12:
                return PpcTimingOp.Branch;
            case 0x13:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    if (xo is 0x010 or 0x210)
                    {
                        return PpcTimingOp.RegisterBranch;
                    }

                    return xo == 0x032 ? PpcTimingOp.Rfi : PpcTimingOp.Normal;
                }

            case 0x1F:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    if (xo == 0x092)
                    {
                        return PpcTimingOp.Mtmsr;
                    }

                    if (xo == 0x153)
                    {
                        uint spr = unchecked((uint)SprField(raw));
                        return spr is SprLr or SprCtr or SprSprg0 or SprSprg1 or SprSprg2 or SprSprg3 or SprXer or SprPvr
                            ? PpcTimingOp.Normal
                            : PpcTimingOp.SlowSprRead;
                    }

                    if (xo == 0x173)
                    {
                        return PpcTimingOp.SlowSprRead;
                    }

                    if (xo == 0x1D3)
                    {
                        uint spr = unchecked((uint)SprField(raw));
                        return spr is SprLr or SprCtr or SprSprg0 or SprSprg1 or SprSprg2 or SprSprg3 or SprXer or SprPvr
                            ? PpcTimingOp.Normal
                            : PpcTimingOp.SlowSprWrite;
                    }

                    return IsMemoryXo(xo) ? PpcTimingOp.Memory : PpcTimingOp.Normal;
                }

            case >= 0x20 and <= 0x37:
                return PpcTimingOp.Memory;
            default:
                return PpcTimingOp.Normal;
        }
    }

    private static bool IsMemoryXo(uint xo)
    {
        return xo is 0x057 or 0x077 or 0x117 or 0x137 or 0x157 or 0x177 or 0x017 or 0x037
            or 0x0D7 or 0x0F7 or 0x197 or 0x1B7 or 0x097 or 0x0B7
            or 0x217 or 0x237 or 0x257 or 0x277 or 0x297 or 0x2B7 or 0x2D7 or 0x2F7 or 0x3D7
            or 0x255 or 0x215 or 0x2D5 or 0x295
            or 0x014 or 0x096 or 0x136 or 0x296 or 0x396 or 0x216 or 0x316;
    }
}
