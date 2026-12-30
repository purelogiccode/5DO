using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private const int BlockCacheSize = 32768;
    private const int BlockCacheMask = BlockCacheSize - 1;
    private const int MaxBlockInstructions = 32;
    private const int JitCompileThreshold = 16384;
    private const int JitMinInstructions = 1;

    private readonly DecodedBlock?[] _blockCache = new DecodedBlock?[BlockCacheSize];
    private readonly Dictionary<uint, DecodedBlock> _blocksByPc = [];
    private readonly Dictionary<uint, List<DecodedBlock>> _blocksByPhysicalPage = [];
    private readonly bool _blockCacheEnabled;
    private uint _codeWriteGeneration;
    private long _jitBlocksCompiled;
    private long _jitCompileTicks;
    private int _jitTicksBeforeInstruction;
    private int _jitCyclesBeforeInstruction;
    private ulong _runCycleBase;
    private uint _translationSignature;
    private readonly byte[] _ramCodePageFlags;
    private const uint RamCodePageBase = M2Constants.MainRamBaseAddress >> 12;
    private const int RamCodePageCount = (int)(M2Constants.MainRamMaxSize >> 12);

    private enum InstructionTimingKind : byte
    {
        Normal,
        ConditionalBranch,
        Branch,
        RegisterBranch,
        CrLogical,
    }

    private struct DecodedInstruction
    {
        public uint Raw;
        public uint Pc;
        public byte Cycles;
        public InstructionTimingKind Kind;
        public bool EndsBlock;
        public bool Flush;
        public bool BlockEnd;
        public bool UnconditionalBranch;
        public bool TestsCr;
    }

    private sealed class DecodedBlock
    {
        public DecodedBlock(uint startPc, uint physicalStart, DecodedInstruction[] instructions)
        {
            StartPc = startPc;
            PhysicalStart = physicalStart;
            Instructions = instructions;
        }

        public uint StartPc { get; }

        public uint PhysicalStart { get; }

        public DecodedInstruction[] Instructions { get; }

        public JitBlockDelegate? Jit { get; set; }

        public int JitInstructionCount { get; set; }

        public int JitLimit { get; set; }

        public int HitCount { get; set; }

        public bool JitCompileFailed { get; set; }

        public uint TranslationSignature { get; set; }

        public bool DataMappingSensitive { get; set; }

        public bool Invalid { get; set; }
    }

    /// <summary>Gets the number of instruction blocks compiled to managed IL since construction.</summary>
    public long JitBlocksCompiled => _jitBlocksCompiled;

    /// <summary>Gets the number of code-cache invalidations caused by guest code writes since reset.</summary>
    public uint CodeWriteGeneration => _codeWriteGeneration;

    /// <summary>Gets the wall-clock time spent compiling instruction blocks since construction.</summary>
    public TimeSpan JitCompileTime => Stopwatch.GetElapsedTime(0, _jitCompileTicks);

    private void AddRamCodePageFlag(uint physicalPage)
    {
        if (physicalPage >= RamCodePageBase && physicalPage < RamCodePageBase + RamCodePageCount)
        {
            _ramCodePageFlags[physicalPage - RamCodePageBase]++;
        }
    }

    private void RemoveRamCodePageFlag(uint physicalPage)
    {
        if (physicalPage >= RamCodePageBase && physicalPage < RamCodePageBase + RamCodePageCount)
        {
            int index = (int)(physicalPage - RamCodePageBase);
            if (_ramCodePageFlags[index] != 0)
            {
                _ramCodePageFlags[index]--;
            }
        }
    }

    private uint ComputeTranslationSignature()
    {
        uint hash = 2_166_136_261u;
        hash = unchecked((hash ^ (_msr & (MsrIr | MsrDr | MsrPr))) * 16_777_619u);
        for (uint spr = SprIbat0U; spr <= SprDbat0U + 7; spr++)
        {
            hash = unchecked((hash ^ _spr[spr]) * 16_777_619u);
        }

        hash = unchecked((hash ^ _spr[SprSdr1]) * 16_777_619u);
        hash = unchecked((hash ^ _spr[SprHid0]) * 16_777_619u);
        return hash;
    }

    private void UpdateTranslationSignature()
    {
        _translationSignature = ComputeTranslationSignature();
    }

    /// <summary>Invalidates all cached decoded instruction blocks.</summary>
    public void InvalidateCodeCache()
    {
        foreach (List<DecodedBlock> blocks in _blocksByPhysicalPage.Values)
        {
            foreach (DecodedBlock block in blocks)
            {
                block.Invalid = true;
            }
        }

        foreach (uint page in _blocksByPhysicalPage.Keys)
        {
            RemoveRamCodePageFlag(page);
        }

        _blocksByPhysicalPage.Clear();
        _blocksByPc.Clear();
        Array.Clear(_blockCache);
        _codeWriteGeneration++;
        UpdateTranslationSignature();
    }

    internal void NotifyCodeWrite(uint physicalAddress, int width)
    {
        if (_blocksByPhysicalPage.Count == 0 || width <= 0)
        {
            return;
        }

        uint firstPage = physicalAddress >> 12;
        uint lastAddress = unchecked(physicalAddress + (uint)(width - 1));
        uint lastPage = lastAddress >> 12;
        if (firstPage >= RamCodePageBase && lastPage < RamCodePageBase + RamCodePageCount
            && _ramCodePageFlags[firstPage - RamCodePageBase] == 0
            && (firstPage == lastPage || _ramCodePageFlags[lastPage - RamCodePageBase] == 0))
        {
            return;
        }

        uint writeEnd = unchecked(physicalAddress + (uint)width);
        bool invalidated = false;
        uint page = firstPage;
        while (true)
        {
            if (_blocksByPhysicalPage.TryGetValue(page, out List<DecodedBlock>? blocks))
            {
                for (int i = blocks.Count - 1; i >= 0; i--)
                {
                    DecodedBlock block = blocks[i];
                    uint blockStart = block.PhysicalStart;
                    uint blockEnd = unchecked(blockStart + (uint)(block.Instructions.Length * 4));
                    if (physicalAddress < blockEnd && writeEnd > blockStart)
                    {
                        block.Invalid = true;
                        invalidated = true;
                        blocks.RemoveAt(i);
                        _blocksByPc.Remove(block.StartPc);
                        int slot = (int)((block.StartPc >> 2) & BlockCacheMask);
                        if (ReferenceEquals(_blockCache[slot], block))
                        {
                            _blockCache[slot] = null;
                        }
                    }
                }

                if (blocks.Count == 0)
                {
                    _blocksByPhysicalPage.Remove(page);
                    RemoveRamCodePageFlag(page);
                }
            }

            if (page == lastPage)
            {
                break;
            }

            page++;
        }

        if (invalidated)
        {
            _codeWriteGeneration++;
        }
    }

    /// <summary>
    /// Advances the CPU by <paramref name="cycles"/> master clock ticks using cached
    /// decoded instruction blocks. The result is identical to calling
    /// <see cref="StepCycle"/> that many times.
    /// </summary>
    /// <param name="cycles">Number of master clock ticks to execute.</param>
    public void RunCycles(ulong cycles)
    {
        if (cycles == 0)
        {
            return;
        }

        if (!_blockCacheEnabled)
        {
            for (ulong i = 0; i < cycles; i++)
            {
                StepCycle();
            }

            return;
        }

        ulong remaining = cycles;
        _runCycleBase = _cycles;
        _scheduler?.SetExecutionOffset(0);
        bool tickOpen = false;
        while (remaining > 0)
        {
            if (!tickOpen)
            {
                UpdateDecrementer();
                if ((_irqPending & 0x07u) != 0 && (_msr & MsrEe) != 0)
                {
                    TakeInterrupt(_pc);
                    ResetInstructionTimingState();
                    _cycles++;
                    remaining--;
                    continue;
                }

                if ((_msr & MsrPow) != 0)
                {
                    ulong skip = remaining;
                    long untilZeroSkip = _decrementerZeroCycles - unchecked((long)_cycles);
                    if (untilZeroSkip <= 0)
                    {
                        skip = 1;
                    }
                    else if ((ulong)untilZeroSkip < skip)
                    {
                        skip = (ulong)untilZeroSkip;
                    }

                    _cycles += skip;
                    remaining -= skip;
                    continue;
                }

                if (_pendingCycles > 0)
                {
                    ulong skip = (ulong)_pendingCycles;
                    if (skip > remaining)
                    {
                        skip = remaining;
                    }

                    long untilZeroSkip = _decrementerZeroCycles - unchecked((long)_cycles);
                    if (untilZeroSkip <= 0)
                    {
                        skip = 1;
                    }
                    else if ((ulong)untilZeroSkip < skip)
                    {
                        skip = (ulong)untilZeroSkip;
                    }

                    if (skip == 0)
                    {
                        skip = 1;
                    }

                    if (skip > remaining)
                    {
                        skip = remaining;
                    }

                    _pendingCycles -= (int)skip;
                    _cycles += skip;
                    remaining -= skip;
                    continue;
                }
            }

            DecodedBlock? block;
            try
            {
                block = GetBlock(_pc);
            }
            catch (CpuException exception)
            {
                TakeException(exception, _pc);
                ResetInstructionTimingState();
                _cycles++;
                remaining--;
                tickOpen = false;
                continue;
            }

            if (block.Jit is null)
            {
                block.HitCount++;
            }

            if (block.Jit is null && !block.JitCompileFailed && block.JitLimit >= JitMinInstructions && block.HitCount >= JitCompileThreshold)
            {
                long compileStart = Stopwatch.GetTimestamp();
                JitBlockDelegate? compiled = CompileJitBlock(block);
                _jitCompileTicks += Stopwatch.GetTimestamp() - compileStart;
                if (compiled is not null)
                {
                    block.Jit = compiled;
                    block.JitInstructionCount = block.JitLimit;
                    _jitBlocksCompiled++;
                }
                else
                {
                    block.JitCompileFailed = true;
                }
            }

            long untilZero = _decrementerZeroCycles - unchecked((long)_cycles);
            if (block.Jit is not null
                && block.JitInstructionCount > 0
                && untilZero > 0
                && (ulong)block.JitInstructionCount <= remaining
                && (ulong)block.JitInstructionCount <= (ulong)untilZero)
            {
                int packed;
                try
                {
                    packed = block.Jit(this);
                }
                catch (CpuException exception)
                {
                    int priorTicks = _jitTicksBeforeInstruction;
                    int priorCycles = _jitCyclesBeforeInstruction;
                    _jitCyclesBeforeInstruction = 0;
                    int priorInstructions = ((int)(_pc - block.StartPc) >> 2) - 1;
                    _instructionsExecuted += priorInstructions + 1;
                    TakeException(exception, unchecked(_pc - 4));
                    ResetInstructionTimingState();
                    _cycles += unchecked((ulong)priorCycles + 1);
                    remaining -= (ulong)priorTicks + 1;
                    tickOpen = false;
                    continue;
                }

                _jitCyclesBeforeInstruction = 0;
                int ticks = packed >> 1;
                bool open = (packed & 1) != 0;
                if (ticks > 0 || open)
                {
                    remaining -= (ulong)ticks;
                    tickOpen = open;
                    continue;
                }
            }

            int blockIndex = 0;
            int consumed = 0;
            int zeroCycleInstructions = 0;
            while (consumed == 0)
            {
                if (block is null || block.Invalid || blockIndex >= block.Instructions.Length)
                {
                    try
                    {
                        block = GetBlock(_pc);
                    }
                    catch (CpuException exception)
                    {
                        TakeException(exception, _pc);
                        ResetInstructionTimingState();
                        _cycles++;
                        remaining--;
                        tickOpen = false;
                        break;
                    }

                    blockIndex = 0;
                }

                DecodedInstruction instruction = block.Instructions[blockIndex];
                if (instruction.Pc != _pc)
                {
                    block = null;
                    continue;
                }

                blockIndex++;
                uint pc = instruction.Pc;
                _pc = pc + 4;
                _instructionModifiedCr = false;
                try
                {
                    ExecuteInstruction(instruction.Raw, pc);
                }
                catch (CpuException exception)
                {
                    TakeException(exception, pc);
                    ResetInstructionTimingState();
                    _cycles++;
                    remaining--;
                    tickOpen = false;
                    break;
                }

                int instructionCycles = ApplyDecodedTiming(instruction, pc);
                consumed += instructionCycles;
                zeroCycleInstructions++;
                if (zeroCycleInstructions >= 64)
                {
                    consumed = Math.Max(consumed, 1);
                    _unflushedCycles = 0;
                    _previousModifiedCr = false;
                }

                if (block.Invalid)
                {
                    block = null;
                }

                if (consumed > 0)
                {
                    _cycles++;
                    remaining--;
                    _pendingCycles = consumed - 1;
                    tickOpen = false;
                }
            }
        }

        _scheduler?.SetExecutionOffset(0);
    }

    private int ApplyDecodedTiming(DecodedInstruction instruction, uint pc)
    {
        switch (instruction.Kind)
        {
            case InstructionTimingKind.CrLogical:
                {
                    int cycles = _previousModifiedCr ? 1 : 0;
                    _unflushedCycles += cycles;
                    _previousModifiedCr = _instructionModifiedCr;
                    return cycles;
                }

            case InstructionTimingKind.ConditionalBranch:
                return ApplyConditionalBranchTiming(instruction, pc);
            case InstructionTimingKind.Branch:
                {
                    int cycles = _pc != pc ? 0 : 1;
                    if (cycles == 0 && _unflushedCycles == 0)
                    {
                        cycles = 1;
                    }

                    _unflushedCycles = 0;
                    _previousModifiedCr = false;
                    return cycles;
                }

            case InstructionTimingKind.RegisterBranch:
                {
                    bool taken = _pc != pc + 4;
                    if (taken || instruction.UnconditionalBranch)
                    {
                        _unflushedCycles = 0;
                        _previousModifiedCr = false;
                    }
                    else
                    {
                        _unflushedCycles += 1;
                        _previousModifiedCr = _instructionModifiedCr;
                    }

                    return 1;
                }

            default:
                {
                    int cycles = instruction.Cycles;
                    if (instruction.EndsBlock)
                    {
                        _unflushedCycles = 0;
                        _previousModifiedCr = false;
                    }
                    else if (instruction.Flush)
                    {
                        _unflushedCycles = 0;
                        _previousModifiedCr = _instructionModifiedCr;
                    }
                    else
                    {
                        _unflushedCycles += cycles;
                        _previousModifiedCr = _instructionModifiedCr;
                    }

                    return cycles;
                }
        }
    }

    private int ApplyConditionalBranchTiming(DecodedInstruction instruction, uint pc)
    {
        bool taken = _pc != pc + 4;
        int cycles = instruction.TestsCr && !_previousModifiedCr ? 0 : 1;
        if (cycles == 0)
        {
            int offset = SignExtend14(instruction.Raw);
            uint target = (instruction.Raw & 2) != 0 ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
            if (target == pc)
            {
                cycles = 1;
            }
        }

        bool endsBlock = taken || instruction.UnconditionalBranch;
        if (cycles == 0 && endsBlock && _unflushedCycles == 0)
        {
            cycles = 1;
        }

        if (endsBlock)
        {
            _unflushedCycles = 0;
            _previousModifiedCr = false;
        }
        else
        {
            _unflushedCycles += cycles;
            _previousModifiedCr = _instructionModifiedCr;
        }

        return cycles;
    }

    private DecodedBlock GetBlock(uint pc)
    {
        int slot = (int)((pc >> 2) & BlockCacheMask);
        DecodedBlock? cached = _blockCache[slot];
        if (cached is not null && !cached.Invalid && cached.StartPc == pc)
        {
            if (cached.TranslationSignature == _translationSignature)
            {
                return cached;
            }

            uint physical = TranslateAddress(pc, M2CpuAccessType.Fetch);
            if (physical == cached.PhysicalStart && (!cached.DataMappingSensitive || CanInlineRamMemory()))
            {
                cached.TranslationSignature = _translationSignature;
                return cached;
            }
        }

        if (_blocksByPc.TryGetValue(pc, out DecodedBlock? existing) && !existing.Invalid)
        {
            if (existing.TranslationSignature == _translationSignature)
            {
                _blockCache[slot] = existing;
                return existing;
            }

            uint physical = TranslateAddress(pc, M2CpuAccessType.Fetch);
            if (physical == existing.PhysicalStart && (!existing.DataMappingSensitive || CanInlineRamMemory()))
            {
                existing.TranslationSignature = _translationSignature;
                _blockCache[slot] = existing;
                return existing;
            }
        }

        return BuildBlock(pc, slot);
    }

    private DecodedBlock BuildBlock(uint pc, int slot)
    {
        uint physicalStart = TranslateAddress(pc, M2CpuAccessType.Fetch);
        var instructions = new List<DecodedInstruction>(MaxBlockInstructions);
        uint currentPc = pc;
        uint currentPhysical = physicalStart;
        for (int i = 0; i < MaxBlockInstructions; i++)
        {
            if (i > 0)
            {
                uint nextPhysical;
                try
                {
                    nextPhysical = TranslateAddress(currentPc, M2CpuAccessType.Fetch);
                }
                catch (CpuException)
                {
                    break;
                }

                if (nextPhysical != currentPhysical || (nextPhysical >> 12) != (physicalStart >> 12))
                {
                    break;
                }
            }

            uint raw = ReadInstructionWord(currentPhysical);
            DecodedInstruction instruction = DecodeInstruction(raw, currentPc);
            instructions.Add(instruction);
            if (instruction.BlockEnd)
            {
                break;
            }

            currentPc += 4;
            currentPhysical += 4;
        }

        DecodedInstruction[] decoded = instructions.ToArray();
        var block = new DecodedBlock(pc, physicalStart, decoded)
        {
            TranslationSignature = _translationSignature,
        };
        int jitCount = 0;
        while (jitCount < decoded.Length)
        {
            DecodedInstruction candidate = decoded[jitCount];
            if (candidate.Kind is not (InstructionTimingKind.Normal
                or InstructionTimingKind.CrLogical
                or InstructionTimingKind.ConditionalBranch
                or InstructionTimingKind.Branch
                or InstructionTimingKind.RegisterBranch))
            {
                break;
            }

            if (!IsJitSupported(candidate.Raw))
            {
                break;
            }

            jitCount++;
            if (candidate.Cycles > 1 || candidate.BlockEnd || candidate.EndsBlock)
            {
                break;
            }
        }

        block.JitLimit = jitCount;

        if (_blocksByPc.TryGetValue(pc, out DecodedBlock? old))
        {
            old.Invalid = true;
            if (_blocksByPhysicalPage.TryGetValue(old.PhysicalStart >> 12, out List<DecodedBlock>? oldPage))
            {
                oldPage.Remove(old);
                if (oldPage.Count == 0)
                {
                    _blocksByPhysicalPage.Remove(old.PhysicalStart >> 12);
                    RemoveRamCodePageFlag(old.PhysicalStart >> 12);
                }
            }
        }

        _blocksByPc[pc] = block;
        _blockCache[slot] = block;
        uint page = physicalStart >> 12;
        if (!_blocksByPhysicalPage.TryGetValue(page, out List<DecodedBlock>? pageBlocks))
        {
            pageBlocks = [];
            _blocksByPhysicalPage.Add(page, pageBlocks);
            AddRamCodePageFlag(page);
        }

        pageBlocks.Add(block);
        return block;
    }

    private uint ReadInstructionWord(uint physical)
    {
        if (TryGetMainRamSpan(physical, sizeof(uint), out ReadOnlySpan<byte> ramSpan))
        {
            return BinaryPrimitives.ReadUInt32BigEndian(ramSpan);
        }

        if (_fastBootRom is { } bootRom)
        {
            if (physical >= M2Constants.BootRomMirrorBaseAddress)
            {
                uint offset = physical - M2Constants.BootRomMirrorBaseAddress;
                if (offset <= M2Constants.BootRomMirrorSize - sizeof(uint))
                {
                    return BinaryPrimitives.ReadUInt32BigEndian(bootRom.Span.Slice((int)offset, sizeof(uint)));
                }
            }
            else if (physical >= M2Constants.BootRomBaseAddress)
            {
                uint offset = physical - M2Constants.BootRomBaseAddress;
                if (offset <= M2Constants.BootRomSize - sizeof(uint))
                {
                    return BinaryPrimitives.ReadUInt32BigEndian(bootRom.Span.Slice((int)offset, sizeof(uint)));
                }
            }
        }

        return _bus.ReadUInt32(physical);
    }

    private bool TryGetMainRamSpan(uint physical, int width, out ReadOnlySpan<byte> span)
    {
        if (_fastRam is { } ram)
        {
            uint offset = unchecked(physical - M2Constants.MainRamBaseAddress);
            if (offset <= (uint)(ram.Size - width))
            {
                span = ram.Span.Slice((int)offset, width);
                return true;
            }
        }

        span = default;
        return false;
    }

    private static DecodedInstruction DecodeInstruction(uint raw, uint pc)
    {
        uint opcode = raw >> 26;
        var instruction = new DecodedInstruction
        {
            Raw = raw,
            Pc = pc,
            Cycles = 1,
            Kind = InstructionTimingKind.Normal,
        };

        switch (opcode)
        {
            case 0x07:
                instruction.Cycles = 2;
                break;
            case 0x10:
                instruction.Kind = InstructionTimingKind.ConditionalBranch;
                instruction.Cycles = 0;
                instruction.TestsCr = ((raw >> 21) & 0x10) == 0;
                instruction.UnconditionalBranch = ((raw >> 21) & 0x14) == 0x14;
                instruction.BlockEnd = true;
                break;
            case 0x11:
                instruction.Cycles = 3;
                instruction.EndsBlock = true;
                instruction.BlockEnd = true;
                break;
            case 0x12:
                instruction.Kind = InstructionTimingKind.Branch;
                instruction.Cycles = 0;
                instruction.BlockEnd = true;
                break;
            case 0x13:
                {
                    uint xo13 = (raw >> 1) & 0x3FF;
                    if (xo13 == 0x000 || IsCrLogicalXo(xo13))
                    {
                        instruction.Kind = InstructionTimingKind.CrLogical;
                        instruction.Cycles = 0;
                    }
                    else if (xo13 == 0x032)
                    {
                        instruction.Cycles = 3;
                        instruction.EndsBlock = true;
                        instruction.BlockEnd = true;
                    }
                    else if (xo13 is 0x010 or 0x210)
                    {
                        instruction.Kind = InstructionTimingKind.RegisterBranch;
                        instruction.Cycles = 0;
                        instruction.UnconditionalBranch = ((raw >> 21) & 0x14) == 0x14;
                        instruction.BlockEnd = true;
                    }
                    else
                    {
                        instruction.BlockEnd = true;
                    }

                    break;
                }

            case 0x1F:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    switch (xo)
                    {
                        case 0x00B:
                        case 0x04B:
                        case 0x0EB:
                        case 0x2EB:
                            instruction.Cycles = 2;
                            break;
                        case 0x1CB:
                        case 0x1EB:
                        case 0x3CB:
                        case 0x3EB:
                            instruction.Cycles = 33;
                            break;
                        case 0x255:
                        case 0x2D5:
                            instruction.Cycles = (byte)(((((int)((raw >> 11) & 0x1F) - 1) & 0x1F) + 4) / 4);
                            break;
                        case 0x153:
                            {
                                uint spr = unchecked((uint)SprField(raw));
                                if (spr == SprTblRead || spr == SprDec)
                                {
                                    instruction.Cycles = 100;
                                }
                            }

                            break;
                        case 0x173:
                            if (unchecked((uint)SprField(raw)) == SprTblRead)
                            {
                                instruction.Cycles = 100;
                            }

                            break;
                        case 0x092:
                        case 0x096:
                        case 0x254:
                        case 0x274:
                        case 0x3D6:
                            instruction.EndsBlock = true;
                            instruction.BlockEnd = true;
                            break;
                        case 0x1D3:
                            if (SprAffectsTranslation(raw))
                            {
                                instruction.BlockEnd = true;
                            }

                            break;
                    }

                    break;
                }

            case 0x2E:
            case 0x2F:
                instruction.Cycles = (byte)(32 - (int)((raw >> 21) & 0x1F));
                break;
            case 0x3B:
                if (((raw >> 1) & 0x1F) == 0x12)
                {
                    instruction.Cycles = 17;
                }

                break;
            case 0x3F:
                {
                    uint xo3f = (raw >> 1) & 0x3FF;
                    if ((xo3f & 0x10) != 0)
                    {
                        switch (xo3f & 0x1F)
                        {
                            case 0x12:
                                instruction.Cycles = 31;
                                break;
                            case 0x17:
                            case 0x19:
                            case 0x1C:
                            case 0x1D:
                            case 0x1E:
                            case 0x1F:
                                instruction.Cycles = 2;
                                break;
                        }
                    }

                    break;
                }
        }

        if (instruction.Kind == InstructionTimingKind.Normal)
        {
            instruction.Flush = IsFlushInstruction(raw);
        }

        return instruction;
    }

    private static bool SprAffectsTranslation(uint raw)
    {
        uint spr = unchecked((uint)SprField(raw));
        return spr is SprSdr1 or SprHid0 || (spr >= SprIbat0U && spr <= SprDbat0U + 7);
    }
}
