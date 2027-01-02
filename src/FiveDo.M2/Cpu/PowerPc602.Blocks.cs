using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using FiveDo.Core;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private const int BlockCacheSize = 32768;
    private const int BlockCacheMask = BlockCacheSize - 1;
    private const int MaxBlockInstructions = CompileMaxSequence;
    private const int JitCompileThreshold = 16384;
    private const int JitMinInstructions = 1;

    private const uint ModeLittleEndian = 0x01;
    private const uint ModeDataTranslation = 0x02;
    private const uint ModeUser = 0x04;

    private readonly DecodedBlock?[] _blockCache = new DecodedBlock?[BlockCacheSize];
    private readonly Dictionary<ulong, DecodedBlock> _blocksByPc = [];
    private readonly Dictionary<uint, List<DecodedBlock>> _blocksByPhysicalPage = [];
    private readonly HashSet<uint> _effectiveCodePages = [];
    private uint _codeWriteGeneration;
    private long _jitBlocksCompiled;
    private long _jitCompileTicks;
    private JitMemoryInlineKind _memoryInlineKind;
    private uint _memoryInlineKindGeneration;
    private bool _memoryInlineKindValid;
    private uint _translationGeneration;
    private uint _translationSignature;
    private IdleLoopInfo? _idleLoopInfo;
    private readonly byte[] _ramCodePageFlags;
    private readonly uint[] _ramCodePageWriteGeneration = new uint[RamCodePageCount];
    private const uint RamCodePageBase = M2Constants.MainRamBaseAddress >> 12;
    private const int RamCodePageCount = (int)(M2Constants.MainRamMaxSize >> 12);

    private struct DecodedInstruction
    {
        public uint Raw;
        public uint Pc;
        public uint Physical;
        public int Cycles;
        public PpcTimingOp TimingOp;
        public bool EndsBlock;
        public bool BlockEnd;
        public bool UnconditionalBranch;
        public bool EndsSequence;
        public bool IntraBlockBranch;
        public bool CanChangeModes;
        public bool ValidateTlb;
        public bool ReturnToStart;
    }

    private sealed class CompiledWindow
    {
        public CompiledWindow(uint anchorPc, uint mode)
        {
            AnchorPc = anchorPc;
            Mode = mode;
        }

        public uint AnchorPc { get; }

        public uint Mode { get; }

        public Dictionary<uint, DecodedBlock> BlocksByPc { get; } = [];

        public bool Invalid { get; set; }
    }

    private sealed class CompiledSequence
    {
        public List<DecodedBlock> Blocks { get; } = [];

        public List<(uint Physical, uint Raw)> ValidationWords { get; } = [];

        public List<uint> ValidationPages { get; } = [];

        public uint[]? ValidationPageGenerations { get; set; }

        public bool ChecksumValidationPending { get; set; }

        public bool ValidateChecksum { get; set; }

        public uint ChecksumGeneration { get; set; }
    }

    private sealed class CodeCacheWindowData
    {
        public CodeCacheWindowData(CompiledWindow window)
        {
            Window = window;
        }

        public CompiledWindow Window { get; }

        public List<CompiledSequence> Sequences { get; } = [];

        public Dictionary<CompiledSequence, int> SequenceIds { get; } = [];

        public List<DecodedBlock> Blocks { get; } = [];

        public Dictionary<DecodedBlock, int> BlockIds { get; } = [];

        public void AddSequence(CompiledSequence sequence)
        {
            if (SequenceIds.ContainsKey(sequence))
            {
                return;
            }

            SequenceIds.Add(sequence, Sequences.Count);
            Sequences.Add(sequence);
            foreach (DecodedBlock block in sequence.Blocks)
            {
                if (BlockIds.TryAdd(block, Blocks.Count))
                {
                    Blocks.Add(block);
                }
            }
        }
    }

    private sealed class IdleLoopInfo
    {
        public uint Mode;
        public uint StartPc;
        public uint IsyncPc;
        public uint BranchPc;
        public int SysReg;
        public DecodedBlock StartBlock = null!;
        public DecodedBlock IsyncBlock = null!;
        public DecodedBlock BranchBlock = null!;
        public bool HasFetchTlb;
        public uint FetchLruBit;
        public bool FetchLruSet;
    }

    private sealed class DecodedBlock
    {
        public DecodedBlock(
            CompiledWindow window,
            CompiledSequence sequence,
            uint startPc,
            uint physicalStart,
            DecodedInstruction[] instructions)
        {
            Window = window;
            Sequence = sequence;
            StartPc = startPc;
            PhysicalStart = physicalStart;
            Instructions = instructions;
            Mode = window.Mode;
        }

        public CompiledWindow Window { get; }

        public uint Mode { get; }

        public CompiledSequence Sequence { get; }

        public bool IsSequenceStart { get; set; }

        public PpcTimingOp LastTimingOp { get; set; }

        public bool LastCanChangeModes { get; set; }

        public uint StartPc { get; }

        public uint PhysicalStart { get; }

        public DecodedInstruction[] Instructions { get; }

        public JitBlockDelegate? Jit { get; set; }

        public int JitLimit { get; set; }

        public int HitCount { get; set; }

        public bool JitCompileFailed { get; set; }

        public uint TranslationSignature { get; set; }

        public bool DataMappingSensitive { get; set; }

        public bool TlbCheck { get; set; }

        public uint CachedTlbEntry { get; set; }

        public bool FetchGuardValid { get; set; }

        public uint FetchGuardSignature { get; set; }

        public uint PoFetchGeneration { get; set; }

        public uint PoFetchLruBit { get; set; }

        public bool PoFetchLruSet { get; set; }

        public bool Invalid { get; set; }

        public DecodedBlock? LinearNextBlock { get; set; }

        public DecodedBlock? BranchTargetBlock { get; set; }

        public bool JitSelfLoop { get; set; }

        public JitMemoryInlineKind JitInlineKind { get; set; }

        public uint JitInlineGeneration { get; set; }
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
        hash = unchecked((hash ^ _sr[0]) * 16_777_619u);
        hash = unchecked((hash ^ _translationGeneration) * 16_777_619u);
        return hash;
    }

    private void UpdateTranslationSignature()
    {
        _translationSignature = ComputeTranslationSignature();
    }

    private void BumpTranslationGeneration()
    {
        _translationGeneration++;
        UpdateTranslationSignature();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint CurrentMode()
    {
        return _currentMode;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateCurrentMode()
    {
        uint msr = _msr;
        _currentMode = (msr & ModeLittleEndian)
            | ((msr >> 3) & ModeDataTranslation)
            | ((msr >> 12) & ModeUser);
    }

    private static ulong HashKey(uint mode, uint pc) => ((ulong)mode << 32) | pc;

    private static int CacheSlot(uint mode, uint pc) => (int)(((pc >> 2) ^ (mode * 0x2001u)) & BlockCacheMask);

    /// <summary>Invalidates all cached decoded instruction blocks.</summary>
    public void InvalidateCodeCache()
    {
        if (PerformanceCounters is { } counters)
        {
            counters.CodeCacheFlushes++;
        }

        ClearDecodedBlocks();
        _codeWriteGeneration++;
        UpdateTranslationSignature();
    }

    private void ClearDecodedBlocks()
    {
        foreach (List<DecodedBlock> blocks in _blocksByPhysicalPage.Values)
        {
            foreach (DecodedBlock block in blocks)
            {
                block.Invalid = true;
                block.Window.Invalid = true;
            }
        }

        foreach (uint page in _blocksByPhysicalPage.Keys)
        {
            RemoveRamCodePageFlag(page);
        }

        _blocksByPhysicalPage.Clear();
        _blocksByPc.Clear();
        _effectiveCodePages.Clear();
        Array.Clear(_blockCache);
    }

    internal void NotifyCodeWrite(uint physicalAddress, int width)
    {
        if (_blocksByPhysicalPage.Count == 0 || width <= 0)
        {
            return;
        }

        M2CpuPerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.CodeWriteNotifications++;
        }

        // MAME's 602 has separate I/D caches: stores do not invalidate compiled
        // code until ICBI or a block-entry checksum validation notices the change.
        uint firstPage = physicalAddress >> 12;
        uint lastAddress = unchecked(physicalAddress + (uint)(width - 1));
        uint lastPage = lastAddress >> 12;
        if (firstPage >= RamCodePageBase && lastPage < RamCodePageBase + RamCodePageCount)
        {
            var anyCodePage = false;
            for (uint page = firstPage; page <= lastPage; page++)
            {
                int index = (int)(page - RamCodePageBase);
                if (_ramCodePageFlags[index] != 0)
                {
                    _ramCodePageWriteGeneration[index]++;
                    anyCodePage = true;
                }
            }

            if (anyCodePage)
            {
                _codeWriteGeneration++;
                if (counters is not null)
                {
                    counters.CodeWriteInvalidations++;
                }
            }

            return;
        }

        _codeWriteGeneration++;
        if (counters is not null)
        {
            counters.CodeWriteInvalidations++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint GetRamCodePageWriteGeneration(uint physicalPage)
    {
        if (physicalPage < RamCodePageBase || physicalPage >= RamCodePageBase + RamCodePageCount)
        {
            return 0;
        }

        return _ramCodePageWriteGeneration[physicalPage - RamCodePageBase];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private DecodedBlock GetBlock(uint pc)
    {
        M2CpuPerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.BlockCacheLookups++;
        }

        uint mode = CurrentMode();
        int slot = CacheSlot(mode, pc);
        DecodedBlock? cached = _blockCache[slot];
        if (cached is not null
            && !cached.Invalid
            && cached.StartPc == pc
            && cached.Mode == mode
            && !cached.Window.Invalid
            && ValidateHashBlock(cached))
        {
            if (counters is not null)
            {
                counters.BlockCacheHits++;
            }

            return cached;
        }

        return GetBlockSlow(pc, mode, slot);
    }

    private DecodedBlock GetBlockSlow(uint pc, uint mode, int slot)
    {
        M2CpuPerformanceCounters? counters = PerformanceCounters;
        ulong key = HashKey(mode, pc);
        DecodedBlock? cached = _blockCache[slot];
        if (cached is not null && !cached.Invalid && cached.StartPc == pc && cached.Mode == mode && !cached.Window.Invalid)
        {
            if (ValidateHashBlock(cached))
            {
                if (counters is not null)
                {
                    counters.BlockCacheHits++;
                }

                return cached;
            }

            if (counters is not null)
            {
                counters.BlockCacheMisses++;
                counters.BlockRecompileRequests++;
            }

            CompileWindow(pc, mode);
            if (_blocksByPc.TryGetValue(key, out DecodedBlock? recompiled) && !recompiled.Invalid && !recompiled.Window.Invalid)
            {
                _blockCache[slot] = recompiled;
                return recompiled;
            }

            return ThrowFetchFault(pc);
        }

        if (_blocksByPc.TryGetValue(key, out DecodedBlock? existing) && !existing.Invalid && !existing.Window.Invalid)
        {
            if (ValidateHashBlock(existing))
            {
                if (counters is not null)
                {
                    counters.BlockCacheHits++;
                }

                _blockCache[slot] = existing;
                return existing;
            }
        }
        else
        {
            _blocksByPc.Remove(key);
        }

        if (counters is not null)
        {
            counters.BlockCacheMisses++;
        }

        CompileWindow(pc, mode);
        if (_blocksByPc.TryGetValue(key, out DecodedBlock? compiled) && !compiled.Invalid && !compiled.Window.Invalid)
        {
            _blockCache[slot] = compiled;
            return compiled;
        }

        return ThrowFetchFault(pc);
    }

    private DecodedBlock ThrowFetchFault(uint pc)
    {
        // A fetch fault at the block entry propagates as a normal CPU exception.
        uint faultingPhysical = TranslateAddress(pc, M2CpuAccessType.Fetch);
        _ = ReadInstructionWord(faultingPhysical);
        throw new CpuException(ExceptionProgram, 0, 0);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ValidateHashBlock(DecodedBlock block)
    {
        CompiledSequence sequence = block.Sequence;
        if (block.TranslationSignature == _translationSignature
            && (!sequence.ValidateChecksum
                || (!sequence.ChecksumValidationPending && sequence.ChecksumGeneration == _codeWriteGeneration)))
        {
            return true;
        }

        return ValidateHashBlockSlow(block);
    }

    private bool ValidateHashBlockSlow(DecodedBlock block)
    {
        CompiledSequence sequence = block.Sequence;
        if (block.TranslationSignature != _translationSignature)
        {
            uint physical;
            try
            {
                physical = TranslateAddress(block.StartPc, M2CpuAccessType.Fetch);
            }
            catch (CpuException)
            {
                return false;
            }

            if (physical != block.PhysicalStart
                || (block.DataMappingSensitive && !CanInlineRamMemory()))
            {
                return false;
            }

            foreach (DecodedBlock sequenceBlock in sequence.Blocks)
            {
                sequenceBlock.TranslationSignature = _translationSignature;
            }
        }

        if (sequence.ValidateChecksum
            && (sequence.ChecksumGeneration != _codeWriteGeneration || sequence.ChecksumValidationPending))
        {
            bool validateWords = sequence.ChecksumValidationPending;
            uint[]? snapshots = sequence.ValidationPageGenerations;
            if (!validateWords)
            {
                if (snapshots is not null && snapshots.Length == sequence.ValidationPages.Count)
                {
                    for (int i = 0; i < snapshots.Length; i++)
                    {
                        if (snapshots[i] != GetRamCodePageWriteGeneration(sequence.ValidationPages[i]))
                        {
                            validateWords = true;
                            break;
                        }
                    }
                }
                else
                {
                    validateWords = true;
                }
            }

            if (validateWords)
            {
                foreach ((uint physical, uint raw) in sequence.ValidationWords)
                {
                    if (!TryReadMainRamWord(physical, out uint current) || current != raw)
                    {
                        return false;
                    }
                }

                if (snapshots is null || snapshots.Length != sequence.ValidationPages.Count)
                {
                    snapshots = new uint[sequence.ValidationPages.Count];
                    sequence.ValidationPageGenerations = snapshots;
                }

                for (int i = 0; i < snapshots.Length; i++)
                {
                    snapshots[i] = GetRamCodePageWriteGeneration(sequence.ValidationPages[i]);
                }
            }

            sequence.ChecksumGeneration = _codeWriteGeneration;
            sequence.ChecksumValidationPending = false;
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryReadMainRamWord(uint physical, out uint value)
    {
        if (TryGetMainRamSpan(physical, sizeof(uint), out ReadOnlySpan<byte> span))
        {
            value = BinaryPrimitives.ReadUInt32BigEndian(span);
            return true;
        }

        value = 0;
        return false;
    }

    private void CompileWindow(uint startpc, uint mode)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.BlockCompilations++;
        }

        ulong anchorKey = HashKey(mode, startpc);
        var window = new CompiledWindow(startpc, mode);
        List<PpcSequence> sequences = DescribeWindow(startpc);
        bool overrideAll = _blocksByPc.ContainsKey(anchorKey);
        foreach (PpcSequence sequence in sequences)
        {
            // MAME marks every page covered by a described sequence as holding
            // compiled code before checking whether its hash entry is reused.
            uint firstPage = sequence.Instructions[0].Pc >> VtlbPageShift;
            uint lastPage = sequence.Instructions[^1].Pc >> VtlbPageShift;
            for (uint page = firstPage; page <= lastPage; page++)
            {
                _effectiveCodePages.Add(page);
            }

            if (!overrideAll && _blocksByPc.ContainsKey(HashKey(mode, sequence.StartPc)))
            {
                // MAME emits a local label that hash-jumps to the existing entry.
                // Leaving the sequence out of this window's local map routes through
                // GetBlock, which runs the target's entry validation.
                continue;
            }

            DecodedBlock? head = CompileSequence(window, sequence);
            if (head is not null)
            {
                RegisterHashEntry(sequence.StartPc, head);
            }
        }

        LinkLocalBlocks(window);
    }

    private void LinkLocalBlocks(CompiledWindow window)
    {
        foreach (DecodedBlock block in window.BlocksByPc.Values)
        {
            DecodedInstruction last = block.Instructions[^1];
            block.LastTimingOp = last.TimingOp;
            block.LastCanChangeModes = last.CanChangeModes;
            uint linearPc = unchecked(last.Pc + 4);
            if (TryFindLocalNextBlock(window, linearPc, out DecodedBlock? next))
            {
                bool sameSequenceContinuation = !next.IsSequenceStart
                    && ReferenceEquals(next.Sequence, block.Sequence);
                bool inlineSequenceFallthrough = last.EndsSequence
                    && !last.ReturnToStart
                    && next.IsSequenceStart;
                if (sameSequenceContinuation || inlineSequenceFallthrough)
                {
                    block.LinearNextBlock = next;
                }
            }

            if ((last.TimingOp is PpcTimingOp.Branch or PpcTimingOp.BranchConditional)
                && last.IntraBlockBranch)
            {
                uint targetPc = BranchTargetPc(last.Raw, last.Pc);
                if (TryFindLocalNextBlock(window, targetPc, out DecodedBlock? target)
                    && target.IsSequenceStart)
                {
                    block.BranchTargetBlock = target;
                }
            }
        }
    }

    private static bool TryFindLocalNextBlock(
        CompiledWindow window,
        uint pc,
        [NotNullWhen(true)] out DecodedBlock? block)
    {
        if (window.BlocksByPc.TryGetValue(pc, out DecodedBlock? local)
            && !local.Invalid
            && !local.Window.Invalid)
        {
            block = local;
            return true;
        }

        block = null;
        return false;
    }

    private static uint BranchTargetPc(uint raw, uint pc)
    {
        if ((raw >> 26) == 0x10)
        {
            int offset = SignExtend14(raw);
            return (raw & 2) != 0 ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
        }

        int branchOffset = SignExtend24(raw);
        return (raw & 2) != 0 ? unchecked((uint)branchOffset) : unchecked(pc + (uint)branchOffset);
    }

    private void RegisterHashEntry(uint startPc, DecodedBlock head)
    {
        _blocksByPc[HashKey(head.Mode, startPc)] = head;
        _blockCache[CacheSlot(head.Mode, startPc)] = head;
    }

    private DecodedBlock? CompileSequence(CompiledWindow window, PpcSequence sequence)
    {
        var compiled = new CompiledSequence();
        var pending = new List<DecodedInstruction>(Math.Min(sequence.Instructions.Count, MaxBlockInstructions));
        uint blockStartPc = sequence.Instructions[0].Pc;
        uint blockPhysicalStart = 0;
        bool havePhysical = false;
        bool allTranslated = true;
        bool firstDescriptor = true;
        DecodedBlock? head = null;
        foreach (PpcDescriptor descriptor in sequence.Instructions)
        {
            uint physical;
            try
            {
                physical = TranslateAddress(descriptor.Pc, M2CpuAccessType.Fetch);
            }
            catch (CpuException)
            {
                allTranslated = false;
                break;
            }

            bool validateTlb = firstDescriptor || (descriptor.Pc & 0xFFFu) == 0;
            firstDescriptor = false;
            if (!havePhysical)
            {
                blockPhysicalStart = physical;
                blockStartPc = descriptor.Pc;
                havePhysical = true;
            }
            else if (descriptor.Pc != pending[^1].Pc + 4
                     || (physical >> 12) != (blockPhysicalStart >> 12)
                     || ((descriptor.Pc & 0xFFFu) == 0 && pending.Count > 0)
                     || pending.Count >= MaxBlockInstructions)
            {
                DecodedBlock block = RegisterBlock(window, compiled, blockStartPc, blockPhysicalStart, pending);
                head ??= block;
                pending.Clear();
                blockPhysicalStart = physical;
                blockStartPc = descriptor.Pc;
            }

            DecodedInstruction instruction = DecodeInstruction(descriptor.Raw, descriptor.Pc);
            instruction.Physical = physical;
            instruction.Cycles = descriptor.Cycles;
            instruction.TimingOp = ClassifyTimingOp(descriptor.Raw);
            instruction.UnconditionalBranch = descriptor.UnconditionalBranch;
            instruction.EndsSequence = descriptor.EndSequence;
            instruction.IntraBlockBranch = descriptor.IntrablockBranch;
            instruction.CanChangeModes = descriptor.CanChangeModes;
            instruction.ValidateTlb = validateTlb;
            instruction.ReturnToStart = descriptor.ReturnToStart;
            instruction.BlockEnd = instruction.BlockEnd
                || descriptor.EndSequence
                || instruction.TimingOp is PpcTimingOp.BranchConditional or PpcTimingOp.Branch or PpcTimingOp.RegisterBranch
                    or PpcTimingOp.Sc or PpcTimingOp.Rfi or PpcTimingOp.Mtmsr;
            pending.Add(instruction);
            if (instruction.BlockEnd || instruction.EndsBlock)
            {
                DecodedBlock block = RegisterBlock(window, compiled, blockStartPc, blockPhysicalStart, pending);
                head ??= block;
                pending.Clear();
                havePhysical = false;
            }
        }

        if (pending.Count > 0 && havePhysical)
        {
            DecodedBlock block = RegisterBlock(window, compiled, blockStartPc, blockPhysicalStart, pending);
            head ??= block;
        }

        if (head is not null)
        {
            compiled.ValidateChecksum = allTranslated && TryGetMainRamSpan(head.PhysicalStart, sizeof(uint), out _);
            if (compiled.ValidateChecksum)
            {
                foreach (DecodedBlock block in compiled.Blocks)
                {
                    foreach (DecodedInstruction instruction in block.Instructions)
                    {
                        if (!TryGetMainRamSpan(instruction.Physical, sizeof(uint), out _))
                        {
                            compiled.ValidateChecksum = false;
                            break;
                        }

                        compiled.ValidationWords.Add((instruction.Physical, instruction.Raw));
                    }

                    if (!compiled.ValidateChecksum)
                    {
                        break;
                    }
                }

                if (compiled.ValidateChecksum)
                {
                    BuildValidationPages(compiled);
                    compiled.ValidationPageGenerations = new uint[compiled.ValidationPages.Count];
                    for (int i = 0; i < compiled.ValidationPages.Count; i++)
                    {
                        compiled.ValidationPageGenerations[i] =
                            GetRamCodePageWriteGeneration(compiled.ValidationPages[i]);
                    }
                }
            }

            compiled.ChecksumGeneration = _codeWriteGeneration;
        }

        return head;
    }

    private static void BuildValidationPages(CompiledSequence sequence)
    {
        sequence.ValidationPages.Clear();
        var seen = new HashSet<uint>();
        foreach ((uint physical, _) in sequence.ValidationWords)
        {
            uint page = physical >> 12;
            if (seen.Add(page))
            {
                sequence.ValidationPages.Add(page);
            }
        }
    }

    private DecodedBlock RegisterBlock(
        CompiledWindow window,
        CompiledSequence sequence,
        uint startPc,
        uint physicalStart,
        List<DecodedInstruction> instructions)
    {
        DecodedInstruction[] decoded = instructions.ToArray();
        bool allJit = true;
        for (int i = 0; i < decoded.Length; i++)
        {
            if (!IsJitSupported(decoded[i].Raw))
            {
                allJit = false;
                break;
            }
        }

        if (!allJit && PerformanceCounters is { } counters)
        {
            for (int i = 0; i < decoded.Length; i++)
            {
                if (!IsJitSupported(decoded[i].Raw))
                {
                    counters.RecordUnsupportedOpcode(decoded[i].Raw);
                    break;
                }
            }
        }

        var block = new DecodedBlock(window, sequence, startPc, physicalStart, decoded)
        {
            TranslationSignature = _translationSignature,
            JitLimit = allJit ? decoded.Length : 0,
            TlbCheck = decoded.Length > 0
                && decoded[0].ValidateTlb
                && (window.Mode & ModeDataTranslation) != 0,
            CachedTlbEntry = decoded.Length > 0 ? VtlbGetEntry(decoded[0].Pc >> VtlbPageShift) : 0,
            IsSequenceStart = sequence.Blocks.Count == 0,
            LastTimingOp = decoded[^1].TimingOp,
            LastCanChangeModes = decoded[^1].CanChangeModes,
        };

        sequence.Blocks.Add(block);
        window.BlocksByPc[startPc] = block;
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryGetMainRamSpanWritable(uint physical, int width, out Span<byte> span)
    {
        if (_fastRam is { } ram)
        {
            uint offset = unchecked(physical - M2Constants.MainRamBaseAddress);
            if (offset <= (uint)(ram.Size - width))
            {
                span = ram.WritableSpan.Slice((int)offset, width);
                return true;
            }
        }

        span = default;
        return false;
    }

    private bool TryGetIdleLoop(uint pc, out IdleLoopInfo loop, out int state)
    {
        uint mode = CurrentMode();
        IdleLoopInfo? cached = _idleLoopInfo;
        if (cached is not null
            && cached.Mode == mode
            && (pc == cached.StartPc || pc == cached.IsyncPc || pc == cached.BranchPc))
        {
            if (ValidateIdleLoop(cached))
            {
                loop = cached;
                state = pc == cached.StartPc ? 0 : pc == cached.IsyncPc ? 1 : 2;
                return true;
            }

            _idleLoopInfo = null;
        }

        if (!TryDetectIdleLoop(mode, pc, out IdleLoopInfo? detected)
            || !ValidateIdleLoop(detected))
        {
            loop = null!;
            state = 0;
            return false;
        }

        _idleLoopInfo = detected;
        loop = detected;
        state = pc == detected.StartPc ? 0 : pc == detected.IsyncPc ? 1 : 2;
        return true;
    }

    private bool TryDetectIdleLoop(uint mode, uint pc, [NotNullWhen(true)] out IdleLoopInfo? loop)
    {
        loop = null;
        uint[] candidates = [pc, unchecked(pc - 16), unchecked(pc - 20)];
        for (int i = 0; i < candidates.Length; i++)
        {
            uint startPc = candidates[i];
            if (i > 0 && startPc == pc)
            {
                continue;
            }

            if (!TryValidateIdleLoopBlocks(mode, startPc, out IdleLoopInfo? candidate))
            {
                continue;
            }

            if (pc != candidate.StartPc && pc != candidate.IsyncPc && pc != candidate.BranchPc)
            {
                continue;
            }

            loop = candidate;
            return true;
        }

        return false;
    }

    private bool TryValidateIdleLoopBlocks(uint mode, uint startPc, [NotNullWhen(true)] out IdleLoopInfo? loop)
    {
        loop = null;
        if (!_blocksByPc.TryGetValue(HashKey(mode, startPc), out DecodedBlock? startBlock)
            || !_blocksByPc.TryGetValue(HashKey(mode, unchecked(startPc + 16)), out DecodedBlock? isyncBlock)
            || !_blocksByPc.TryGetValue(HashKey(mode, unchecked(startPc + 20)), out DecodedBlock? branchBlock))
        {
            return false;
        }

        if (startBlock.Mode != mode
            || isyncBlock.Mode != mode
            || branchBlock.Mode != mode
            || !startBlock.IsSequenceStart
            || !isyncBlock.IsSequenceStart
            || !branchBlock.IsSequenceStart
            || startBlock.StartPc != startPc
            || isyncBlock.StartPc != unchecked(startPc + 16)
            || branchBlock.StartPc != unchecked(startPc + 20))
        {
            return false;
        }

        DecodedInstruction[] startInstructions = startBlock.Instructions;
        if (startInstructions.Length != 4)
        {
            return false;
        }

        if (startInstructions[0].Pc != startPc
            || startInstructions[0].Raw != 0x7C00_04ACu
            || startInstructions[0].Cycles != 1
            || startInstructions[0].TimingOp != PpcTimingOp.Normal)
        {
            return false;
        }

        uint mfmsrRaw = startInstructions[1].Raw;
        if ((mfmsrRaw >> 26) != 0x1F
            || ((mfmsrRaw >> 1) & 0x3FF) != 0x053)
        {
            return false;
        }

        int sysReg = (int)((mfmsrRaw >> 21) & 0x1F);
        if (mfmsrRaw != (0x7C00_00A6u | ((uint)sysReg << 21))
            || startInstructions[1].Pc != unchecked(startPc + 4)
            || startInstructions[1].Cycles != 1
            || startInstructions[1].TimingOp != PpcTimingOp.Normal)
        {
            return false;
        }

        uint orisExpected = 0x6400_0000u | ((uint)sysReg << 21) | ((uint)sysReg << 16) | 4u;
        if (startInstructions[2].Raw != orisExpected
            || startInstructions[2].Pc != unchecked(startPc + 8)
            || startInstructions[2].Cycles != 1
            || startInstructions[2].TimingOp != PpcTimingOp.Normal)
        {
            return false;
        }

        uint mtmsrExpected = 0x7C00_0124u | ((uint)sysReg << 21);
        if (startInstructions[3].Raw != mtmsrExpected
            || startInstructions[3].Pc != unchecked(startPc + 12)
            || startInstructions[3].Cycles != 1
            || startInstructions[3].TimingOp != PpcTimingOp.Mtmsr
            || !startInstructions[3].BlockEnd)
        {
            return false;
        }

        DecodedInstruction[] isyncInstructions = isyncBlock.Instructions;
        if (isyncInstructions.Length != 1
            || isyncInstructions[0].Pc != unchecked(startPc + 16)
            || isyncInstructions[0].Raw != 0x4C00_012Cu
            || isyncInstructions[0].Cycles != 1
            || isyncInstructions[0].TimingOp != PpcTimingOp.Normal
            || !isyncInstructions[0].EndsSequence
            || !isyncInstructions[0].BlockEnd)
        {
            return false;
        }

        DecodedInstruction[] branchInstructions = branchBlock.Instructions;
        if (branchInstructions.Length != 1)
        {
            return false;
        }

        DecodedInstruction branch = branchInstructions[0];
        if (branch.Pc != unchecked(startPc + 20)
            || (branch.Raw >> 26) != 0x12
            || (branch.Raw & 3u) != 0
            || BranchTargetPc(branch.Raw, branch.Pc) != startPc
            || branch.Cycles != 0
            || branch.TimingOp != PpcTimingOp.Branch
            || !branch.UnconditionalBranch
            || !branch.EndsSequence
            || !branch.BlockEnd)
        {
            return false;
        }

        loop = new IdleLoopInfo
        {
            Mode = mode,
            StartPc = startPc,
            IsyncPc = unchecked(startPc + 16),
            BranchPc = unchecked(startPc + 20),
            SysReg = sysReg,
            StartBlock = startBlock,
            IsyncBlock = isyncBlock,
            BranchBlock = branchBlock,
        };
        return true;
    }

    private bool ValidateIdleLoop(IdleLoopInfo loop)
    {
        if (loop.StartBlock.Invalid
            || loop.StartBlock.Window.Invalid
            || loop.IsyncBlock.Invalid
            || loop.IsyncBlock.Window.Invalid
            || loop.BranchBlock.Invalid
            || loop.BranchBlock.Window.Invalid
            || loop.StartBlock.Mode != loop.Mode
            || loop.IsyncBlock.Mode != loop.Mode
            || loop.BranchBlock.Mode != loop.Mode
            || !_blocksByPc.TryGetValue(HashKey(loop.Mode, loop.StartPc), out DecodedBlock? currentStart)
            || !ReferenceEquals(currentStart, loop.StartBlock)
            || !_blocksByPc.TryGetValue(HashKey(loop.Mode, loop.IsyncPc), out DecodedBlock? currentIsync)
            || !ReferenceEquals(currentIsync, loop.IsyncBlock)
            || !_blocksByPc.TryGetValue(HashKey(loop.Mode, loop.BranchPc), out DecodedBlock? currentBranch)
            || !ReferenceEquals(currentBranch, loop.BranchBlock))
        {
            return false;
        }

        if (!ValidateHashBlock(loop.StartBlock)
            || !ValidateHashBlock(loop.IsyncBlock)
            || !ValidateHashBlock(loop.BranchBlock))
        {
            return false;
        }

        bool startTlb = loop.StartBlock.TlbCheck;
        bool isyncTlb = loop.IsyncBlock.TlbCheck;
        bool branchTlb = loop.BranchBlock.TlbCheck;
        if (startTlb != isyncTlb || startTlb != branchTlb)
        {
            return false;
        }

        if (!startTlb)
        {
            loop.HasFetchTlb = false;
            loop.FetchLruBit = 0;
            loop.FetchLruSet = false;
            return true;
        }

        if (!IsProtectionOnlyMode()
            || !loop.StartBlock.FetchGuardValid
            || !loop.IsyncBlock.FetchGuardValid
            || !loop.BranchBlock.FetchGuardValid
            || loop.StartBlock.FetchGuardSignature != _translationSignature
            || loop.IsyncBlock.FetchGuardSignature != _translationSignature
            || loop.BranchBlock.FetchGuardSignature != _translationSignature
            || loop.StartBlock.PoFetchGeneration != _poCacheGeneration
            || loop.IsyncBlock.PoFetchGeneration != _poCacheGeneration
            || loop.BranchBlock.PoFetchGeneration != _poCacheGeneration)
        {
            return false;
        }

        uint lruBit = loop.StartBlock.PoFetchLruBit;
        bool lruSet = loop.StartBlock.PoFetchLruSet;
        if (loop.IsyncBlock.PoFetchLruBit != lruBit
            || loop.IsyncBlock.PoFetchLruSet != lruSet
            || loop.BranchBlock.PoFetchLruBit != lruBit
            || loop.BranchBlock.PoFetchLruSet != lruSet)
        {
            return false;
        }

        loop.HasFetchTlb = true;
        loop.FetchLruBit = lruBit;
        loop.FetchLruSet = lruSet;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private DecodedBlock? TryResolveLocalNextFast(DecodedBlock block, uint nextPc)
    {
        CompiledWindow window = block.Window;
        if (window.Invalid
            || block.Invalid
            || block.TranslationSignature != _translationSignature
            || window.Mode != CurrentMode())
        {
            return null;
        }

        PpcTimingOp timingOp = block.LastTimingOp;
        if (block.LastCanChangeModes && timingOp != PpcTimingOp.Mtmsr)
        {
            return null;
        }

        DecodedBlock? next;
        if (timingOp is PpcTimingOp.Branch or PpcTimingOp.BranchConditional)
        {
            next = _lastBranchTaken ? block.BranchTargetBlock : block.LinearNextBlock;
        }
        else if (timingOp == PpcTimingOp.RegisterBranch)
        {
            if (_lastBranchTaken)
            {
                return null;
            }

            next = block.LinearNextBlock;
        }
        else
        {
            next = block.LinearNextBlock;
        }

        if (next is null
            || next.Invalid
            || next.Window.Invalid
            || next.StartPc != nextPc)
        {
            return null;
        }

        return next;
    }

    private DecodedBlock? ResolveLocalNext(DecodedBlock block, uint nextPc)
    {
        M2CpuPerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.LocalChainAttempts++;
        }

        CompiledWindow window = block.Window;
        if (window.Invalid || block.Invalid || block.TranslationSignature != _translationSignature
            || window.Mode != CurrentMode())
        {
            if (counters is not null)
            {
                counters.LocalChainRejectedState++;
            }

            return null;
        }

        PpcTimingOp timingOp = block.LastTimingOp;
        if (block.LastCanChangeModes && timingOp != PpcTimingOp.Mtmsr)
        {
            if (counters is not null)
            {
                counters.LocalChainRejectedModeChange++;
            }

            return null;
        }

        if (timingOp == PpcTimingOp.RegisterBranch && _lastBranchTaken)
        {
            return null;
        }

        bool branchTaken = timingOp is PpcTimingOp.Branch or PpcTimingOp.BranchConditional && _lastBranchTaken;
        DecodedBlock? next = timingOp switch
        {
            PpcTimingOp.Branch or PpcTimingOp.BranchConditional
                => _lastBranchTaken ? block.BranchTargetBlock : block.LinearNextBlock,
            _ => block.LinearNextBlock,
        };
        if (next is null
            || next.Invalid
            || next.Window.Invalid
            || next.StartPc != nextPc)
        {
            if (counters is not null)
            {
                counters.LocalChainRejectedNext++;
            }

            if (_blocksByPc.TryGetValue(HashKey(block.Mode, nextPc), out DecodedBlock? globalNext)
                && !globalNext.Invalid
                && !globalNext.Window.Invalid
                && globalNext.StartPc == nextPc
                && globalNext.Mode == block.Mode)
            {
                if (branchTaken)
                {
                    block.BranchTargetBlock = globalNext;
                }
                else
                {
                    block.LinearNextBlock = globalNext;
                }

                if (counters is not null)
                {
                    counters.LocalChainSuccesses++;
                }

                return globalNext;
            }

            return null;
        }

        if (counters is not null)
        {
            counters.LocalChainSuccesses++;
        }

        return next;
    }

    private bool TryReadCodeCacheWord(uint physical, out uint raw)
    {
        if (TryGetMainRamSpan(physical, sizeof(uint), out ReadOnlySpan<byte> ramSpan))
        {
            raw = BinaryPrimitives.ReadUInt32BigEndian(ramSpan);
            return true;
        }

        if (_fastBootRom is { } bootRom)
        {
            if (physical >= M2Constants.BootRomMirrorBaseAddress)
            {
                uint offset = physical - M2Constants.BootRomMirrorBaseAddress;
                if (offset <= M2Constants.BootRomMirrorSize - sizeof(uint))
                {
                    raw = BinaryPrimitives.ReadUInt32BigEndian(bootRom.Span.Slice((int)offset, sizeof(uint)));
                    return true;
                }
            }
            else if (physical >= M2Constants.BootRomBaseAddress)
            {
                uint offset = physical - M2Constants.BootRomBaseAddress;
                if (offset <= M2Constants.BootRomSize - sizeof(uint))
                {
                    raw = BinaryPrimitives.ReadUInt32BigEndian(bootRom.Span.Slice((int)offset, sizeof(uint)));
                    return true;
                }
            }
        }

        try
        {
            raw = _bus.ReadUInt32(physical);
            return true;
        }
        catch (Exception)
        {
            raw = 0;
            return false;
        }
    }

    private void SaveCodeCache(IStateWriter writer)
    {
        NormalizeGlobalLinks();
        writer.WriteUInt32(_codeWriteGeneration);
        writer.WriteUInt32(_translationGeneration);
        writer.WriteUInt32(_translationSignature);

        var pages = new List<uint>(_effectiveCodePages);
        pages.Sort();
        writer.WriteInt32(pages.Count);
        foreach (uint page in pages)
        {
            writer.WriteUInt32(page);
        }

        var physicalPages = new List<uint>(_blocksByPhysicalPage.Keys);
        physicalPages.Sort();
        writer.WriteInt32(physicalPages.Count);
        foreach (uint page in physicalPages)
        {
            writer.WriteUInt32(page);
        }

        var keys = new List<ulong>(_blocksByPc.Keys);
        keys.Sort();
        var windows = new List<CompiledWindow>();
        var windowIds = new Dictionary<CompiledWindow, int>();
        void AddWindow(CompiledWindow window)
        {
            if (!windowIds.ContainsKey(window))
            {
                windowIds.Add(window, windows.Count);
                windows.Add(window);
            }
        }

        foreach (ulong key in keys)
        {
            AddWindow(_blocksByPc[key].Window);
        }

        for (int slot = 0; slot < _blockCache.Length; slot++)
        {
            if (_blockCache[slot] is { } cached)
            {
                AddWindow(cached.Window);
            }
        }

        var windowData = new CodeCacheWindowData[windows.Count];
        for (int windowId = 0; windowId < windows.Count; windowId++)
        {
            windowData[windowId] = new CodeCacheWindowData(windows[windowId]);
        }

        foreach (ulong key in keys)
        {
            DecodedBlock head = _blocksByPc[key];
            windowData[windowIds[head.Window]].AddSequence(head.Sequence);
        }

        for (int slot = 0; slot < _blockCache.Length; slot++)
        {
            if (_blockCache[slot] is { } cached)
            {
                windowData[windowIds[cached.Window]].AddSequence(cached.Sequence);
            }
        }

        foreach (CodeCacheWindowData data in windowData)
        {
            var mapBlocks = new List<DecodedBlock>(data.Window.BlocksByPc.Values);
            mapBlocks.Sort((a, b) => a.StartPc.CompareTo(b.StartPc));
            foreach (DecodedBlock block in mapBlocks)
            {
                data.AddSequence(block.Sequence);
            }
        }

        writer.WriteInt32(windows.Count);
        foreach (CodeCacheWindowData data in windowData)
        {
            CompiledWindow window = data.Window;
            writer.WriteUInt32(window.AnchorPc);
            writer.WriteUInt32(window.Mode);
            writer.WriteBoolean(window.Invalid);
            writer.WriteInt32(data.Sequences.Count);
            foreach (CompiledSequence sequence in data.Sequences)
            {
                WriteCodeCacheSequence(writer, sequence);
            }

            var mapKeys = new List<uint>(window.BlocksByPc.Keys);
            mapKeys.Sort();
            writer.WriteInt32(mapKeys.Count);
            foreach (uint pc in mapKeys)
            {
                writer.WriteUInt32(pc);
                writer.WriteInt32(data.BlockIds[window.BlocksByPc[pc]]);
            }
        }

        writer.WriteInt32(keys.Count);
        foreach (ulong key in keys)
        {
            DecodedBlock head = _blocksByPc[key];
            int windowId = windowIds[head.Window];
            writer.WriteUInt64(key);
            writer.WriteInt32(windowId);
            writer.WriteInt32(windowData[windowId].BlockIds[head]);
        }

        var cacheSlots = new List<int>();
        for (int slot = 0; slot < _blockCache.Length; slot++)
        {
            if (_blockCache[slot] is not null)
            {
                cacheSlots.Add(slot);
            }
        }

        writer.WriteInt32(cacheSlots.Count);
        foreach (int slot in cacheSlots)
        {
            DecodedBlock block = _blockCache[slot]!;
            int windowId = windowIds[block.Window];
            writer.WriteInt32(slot);
            writer.WriteInt32(windowId);
            writer.WriteInt32(windowData[windowId].BlockIds[block]);
        }
    }

    private void WriteCodeCacheSequence(IStateWriter writer, CompiledSequence sequence)
    {
        if (sequence.Blocks.Count is <= 0 or > byte.MaxValue)
        {
            throw new InvalidOperationException("Decoded sequence block count is not serializable.");
        }

        bool rawStored = false;
        for (int blockIndex = 0; blockIndex < sequence.Blocks.Count && !rawStored; blockIndex++)
        {
            DecodedBlock block = sequence.Blocks[blockIndex];
            if (block.Instructions.Length is <= 0 or > byte.MaxValue)
            {
                throw new InvalidOperationException("Decoded block instruction count is not serializable.");
            }

            for (int i = 0; i < block.Instructions.Length; i++)
            {
                DecodedInstruction instruction = block.Instructions[i];
                if (instruction.Pc != unchecked(block.StartPc + (uint)(i * 4))
                    || instruction.Physical != unchecked(block.PhysicalStart + (uint)(i * 4))
                    || instruction.Cycles < 0
                    || instruction.Cycles > byte.MaxValue)
                {
                    throw new InvalidOperationException("Decoded instruction block is not serializable.");
                }

                if (!TryReadCodeCacheWord(instruction.Physical, out uint currentRaw) || currentRaw != instruction.Raw)
                {
                    rawStored = true;
                    break;
                }
            }
        }

        DecodedBlock firstBlock = sequence.Blocks[0];
        byte seqFlags = 0;
        if (sequence.ValidateChecksum) seqFlags |= 0x01;
        if (rawStored) seqFlags |= 0x04;
        writer.WriteUInt32(firstBlock.StartPc);
        writer.WriteByte(seqFlags);
        writer.WriteByte((byte)firstBlock.Instructions[0].Cycles);
        writer.WriteUInt32(sequence.ChecksumGeneration);
        writer.WriteByte((byte)sequence.Blocks.Count);

        uint expectedPc = firstBlock.StartPc;
        foreach (DecodedBlock block in sequence.Blocks)
        {
            if (block.StartPc != expectedPc)
            {
                throw new InvalidOperationException("Decoded sequence blocks are not contiguous.");
            }

            byte blockFlags = 0;
            if (block.Invalid) blockFlags |= 0x01;
            if (block.DataMappingSensitive) blockFlags |= 0x02;
            writer.WriteUInt32(block.PhysicalStart);
            writer.WriteUInt32(block.CachedTlbEntry);
            writer.WriteUInt32(block.TranslationSignature);
            writer.WriteByte(blockFlags);
            writer.WriteByte((byte)block.Instructions.Length);
            expectedPc = unchecked(expectedPc + (uint)(block.Instructions.Length * 4));
        }

        foreach (DecodedBlock block in sequence.Blocks)
        {
            foreach (DecodedInstruction instruction in block.Instructions)
            {
                byte flags = 0;
                if (instruction.EndsBlock) flags |= 0x01;
                if (instruction.BlockEnd) flags |= 0x02;
                if (instruction.UnconditionalBranch) flags |= 0x04;
                if (instruction.EndsSequence) flags |= 0x08;
                if (instruction.IntraBlockBranch) flags |= 0x10;
                if (instruction.CanChangeModes) flags |= 0x20;
                if (instruction.ValidateTlb) flags |= 0x40;
                if (instruction.ReturnToStart) flags |= 0x80;
                writer.WriteByte(flags);
            }
        }

        if (rawStored)
        {
            foreach (DecodedBlock block in sequence.Blocks)
            {
                foreach (DecodedInstruction instruction in block.Instructions)
                {
                    writer.WriteUInt32(instruction.Raw);
                }
            }
        }
    }

    private void LoadCodeCache(IStateReader reader)
    {
        ClearDecodedBlocks();
        Array.Clear(_ramCodePageWriteGeneration);
        uint codeWriteGeneration = reader.ReadUInt32();
        uint translationGeneration = reader.ReadUInt32();
        uint translationSignature = reader.ReadUInt32();
        int pageCount = reader.ReadInt32();
        if (pageCount < 0 || pageCount > VtlbEntryCount)
        {
            throw new InvalidOperationException("Invalid effective code page count in CPU state.");
        }

        for (int i = 0; i < pageCount; i++)
        {
            _effectiveCodePages.Add(reader.ReadUInt32());
        }

        int physicalPageCount = reader.ReadInt32();
        if (physicalPageCount < 0 || physicalPageCount > RamCodePageCount)
        {
            throw new InvalidOperationException("Invalid physical code page count in CPU state.");
        }

        for (int i = 0; i < physicalPageCount; i++)
        {
            uint page = reader.ReadUInt32();
            _blocksByPhysicalPage.Add(page, []);
            AddRamCodePageFlag(page);
        }

        int windowCount = reader.ReadInt32();
        if (windowCount < 0 || windowCount > 1_000_000)
        {
            throw new InvalidOperationException("Invalid code cache window count in CPU state.");
        }

        var windowBlockLists = new List<List<DecodedBlock>>(windowCount);
        var loadedWindows = new List<CompiledWindow>(windowCount);
        int totalSequences = 0;
        for (int windowIndex = 0; windowIndex < windowCount; windowIndex++)
        {
            uint anchorPc = reader.ReadUInt32();
            uint mode = reader.ReadUInt32();
            bool windowInvalid = reader.ReadBoolean();
            int sequenceCount = reader.ReadInt32();
            if (sequenceCount < 0 || sequenceCount > 1_000_000 - totalSequences)
            {
                throw new InvalidOperationException("Invalid code cache sequence count in CPU state.");
            }

            totalSequences += sequenceCount;
            var window = new CompiledWindow(anchorPc, mode) { Invalid = windowInvalid };
            var blocks = new List<DecodedBlock>();
            for (int sequence = 0; sequence < sequenceCount; sequence++)
            {
                ReadCodeCacheSequence(reader, window, blocks, codeWriteGeneration);
            }

            int mapCount = reader.ReadInt32();
            if (mapCount < 0 || mapCount > blocks.Count)
            {
                throw new InvalidOperationException("Invalid code cache window map count in CPU state.");
            }

            for (int mapIndex = 0; mapIndex < mapCount; mapIndex++)
            {
                uint pc = reader.ReadUInt32();
                int blockId = reader.ReadInt32();
                if (blockId < 0 || blockId >= blocks.Count || blocks[blockId].StartPc != pc)
                {
                    throw new InvalidOperationException("Invalid code cache window map block in CPU state.");
                }

                window.BlocksByPc[pc] = blocks[blockId];
            }

            loadedWindows.Add(window);
            windowBlockLists.Add(blocks);
        }

        int rootCount = reader.ReadInt32();
        if (rootCount < 0 || rootCount > 1_000_000)
        {
            throw new InvalidOperationException("Invalid code cache root count in CPU state.");
        }

        for (int i = 0; i < rootCount; i++)
        {
            ulong key = reader.ReadUInt64();
            int windowId = reader.ReadInt32();
            int blockId = reader.ReadInt32();
            if (windowId < 0 || windowId >= windowBlockLists.Count
                || blockId < 0 || blockId >= windowBlockLists[windowId].Count)
            {
                throw new InvalidOperationException("Invalid code cache root block in CPU state.");
            }

            DecodedBlock head = windowBlockLists[windowId][blockId];
            if ((uint)(key >> 32) != head.Window.Mode || (uint)key != head.StartPc)
            {
                throw new InvalidOperationException("Code cache root does not match its block in CPU state.");
            }

            _blocksByPc[key] = head;
        }

        int cacheSlotCount = reader.ReadInt32();
        if (cacheSlotCount < 0 || cacheSlotCount > BlockCacheSize)
        {
            throw new InvalidOperationException("Invalid code cache slot count in CPU state.");
        }

        for (int i = 0; i < cacheSlotCount; i++)
        {
            int slot = reader.ReadInt32();
            int windowId = reader.ReadInt32();
            int blockId = reader.ReadInt32();
            if (slot < 0 || slot >= BlockCacheSize
                || windowId < 0 || windowId >= windowBlockLists.Count
                || blockId < 0 || blockId >= windowBlockLists[windowId].Count)
            {
                throw new InvalidOperationException("Invalid code cache slot in CPU state.");
            }

            _blockCache[slot] = windowBlockLists[windowId][blockId];
        }

        _codeWriteGeneration = codeWriteGeneration;
        _translationGeneration = translationGeneration;
        _translationSignature = translationSignature;
        foreach (CompiledWindow window in loadedWindows)
        {
            LinkLocalBlocks(window);
        }

        NormalizeGlobalLinks();
    }

    private void NormalizeGlobalLinks()
    {
        var seen = new HashSet<DecodedBlock>();
        var pending = new Stack<DecodedBlock>();
        foreach (DecodedBlock block in _blocksByPc.Values)
        {
            if (seen.Add(block))
            {
                pending.Push(block);
            }
        }

        for (int slot = 0; slot < _blockCache.Length; slot++)
        {
            DecodedBlock? block = _blockCache[slot];
            if (block is not null && seen.Add(block))
            {
                pending.Push(block);
            }
        }

        while (pending.Count > 0)
        {
            DecodedBlock block = pending.Pop();
            foreach (DecodedBlock windowBlock in block.Window.BlocksByPc.Values)
            {
                if (seen.Add(windowBlock))
                {
                    pending.Push(windowBlock);
                }
            }
        }

        foreach (DecodedBlock block in seen)
        {
            DecodedInstruction last = block.Instructions[^1];
            block.LastTimingOp = last.TimingOp;
            block.LastCanChangeModes = last.CanChangeModes;
            uint mode = block.Mode;
            uint linearPc = unchecked(last.Pc + 4);
            block.LinearNextBlock = FindLinkTarget(block, mode, linearPc);
            block.BranchTargetBlock = last.TimingOp is PpcTimingOp.Branch or PpcTimingOp.BranchConditional
                ? FindLinkTarget(block, mode, BranchTargetPc(last.Raw, last.Pc))
                : null;
        }
    }

    private DecodedBlock? FindLinkTarget(DecodedBlock block, uint mode, uint targetPc)
    {
        if (block.Window.BlocksByPc.TryGetValue(targetPc, out DecodedBlock? local)
            && !local.Invalid
            && !local.Window.Invalid
            && local.StartPc == targetPc)
        {
            return local;
        }

        if (_blocksByPc.TryGetValue(HashKey(mode, targetPc), out DecodedBlock? root)
            && !root.Invalid
            && !root.Window.Invalid
            && root.StartPc == targetPc
            && root.Mode == mode)
        {
            return root;
        }

        return null;
    }

    private void ReadCodeCacheSequence(
        IStateReader reader,
        CompiledWindow window,
        List<DecodedBlock> blocks,
        uint savedCodeWriteGeneration)
    {
        uint pc = reader.ReadUInt32();
        byte seqFlags = reader.ReadByte();
        bool validateChecksum = (seqFlags & 0x01) != 0;
        bool rawStored = (seqFlags & 0x04) != 0;
        int firstCycles = reader.ReadByte();
        uint checksumGeneration = reader.ReadUInt32();
        int blockCount = reader.ReadByte();
        if (blockCount <= 0)
        {
            throw new InvalidOperationException("Invalid code cache sequence block count in CPU state.");
        }

        uint[] physicalStarts = new uint[blockCount];
        uint[] cachedTlbEntries = new uint[blockCount];
        uint[] translationSignatures = new uint[blockCount];
        byte[] blockFlags = new byte[blockCount];
        int[] instructionCounts = new int[blockCount];
        int totalInstructions = 0;
        for (int blockIndex = 0; blockIndex < blockCount; blockIndex++)
        {
            physicalStarts[blockIndex] = reader.ReadUInt32();
            cachedTlbEntries[blockIndex] = reader.ReadUInt32();
            translationSignatures[blockIndex] = reader.ReadUInt32();
            blockFlags[blockIndex] = reader.ReadByte();
            int instructionCount = reader.ReadByte();
            if (instructionCount <= 0 || instructionCount > MaxBlockInstructions)
            {
                throw new InvalidOperationException("Invalid code cache block instruction count in CPU state.");
            }

            instructionCounts[blockIndex] = instructionCount;
            totalInstructions += instructionCount;
        }

        byte[] instructionFlags = new byte[totalInstructions];
        for (int i = 0; i < totalInstructions; i++)
        {
            instructionFlags[i] = reader.ReadByte();
        }

        uint[]? storedRaw = null;
        if (rawStored)
        {
            storedRaw = new uint[totalInstructions];
            for (int i = 0; i < totalInstructions; i++)
            {
                storedRaw[i] = reader.ReadUInt32();
            }
        }

        var sequence = new CompiledSequence
        {
            ValidateChecksum = validateChecksum,
            ChecksumGeneration = checksumGeneration,
            ChecksumValidationPending = validateChecksum && checksumGeneration != savedCodeWriteGeneration,
        };

        uint nextPc = pc;
        int flagIndex = 0;
        bool prevWritesCr = false;
        for (int blockIndex = 0; blockIndex < blockCount; blockIndex++)
        {
            uint blockStartPc = nextPc;
            uint physicalStart = physicalStarts[blockIndex];
            int instructionCount = instructionCounts[blockIndex];
            DecodedInstruction[] instructions = new DecodedInstruction[instructionCount];
            bool allJit = true;
            for (int i = 0; i < instructionCount; i++)
            {
                uint physical = unchecked(physicalStart + (uint)(i * 4));
                uint raw;
                if (storedRaw is not null)
                {
                    raw = storedRaw[flagIndex];
                }
                else if (!TryReadCodeCacheWord(physical, out raw))
                {
                    throw new InvalidOperationException("Could not reconstruct cached code from CPU state.");
                }

                int cycles;
                if (blockIndex == 0 && i == 0)
                {
                    cycles = firstCycles;
                }
                else
                {
                    PpcDescriptor descriptor = DescribeInstruction(raw, nextPc, prevWritesCr);
                    cycles = descriptor.Cycles;
                }

                prevWritesCr = InstructionWritesCr(raw);
                if (!IsJitSupported(raw))
                {
                    allJit = false;
                }

                byte flags = instructionFlags[flagIndex++];
                instructions[i] = new DecodedInstruction
                {
                    Raw = raw,
                    Pc = nextPc,
                    Physical = physical,
                    Cycles = cycles,
                    TimingOp = ClassifyTimingOp(raw),
                    EndsBlock = (flags & 0x01) != 0,
                    BlockEnd = (flags & 0x02) != 0,
                    UnconditionalBranch = (flags & 0x04) != 0,
                    EndsSequence = (flags & 0x08) != 0,
                    IntraBlockBranch = (flags & 0x10) != 0,
                    CanChangeModes = (flags & 0x20) != 0,
                    ValidateTlb = (flags & 0x40) != 0,
                    ReturnToStart = (flags & 0x80) != 0,
                };
                if (validateChecksum)
                {
                    sequence.ValidationWords.Add((physical, raw));
                }

                nextPc = unchecked(nextPc + 4);
            }

            var block = new DecodedBlock(window, sequence, blockStartPc, physicalStart, instructions)
            {
                CachedTlbEntry = cachedTlbEntries[blockIndex],
                TranslationSignature = translationSignatures[blockIndex],
                Invalid = (blockFlags[blockIndex] & 0x01) != 0,
                DataMappingSensitive = (blockFlags[blockIndex] & 0x02) != 0,
                TlbCheck = instructions[0].ValidateTlb && (window.Mode & ModeDataTranslation) != 0,
                JitLimit = allJit ? instructions.Length : 0,
                IsSequenceStart = blockIndex == 0,
                LastTimingOp = instructions[^1].TimingOp,
                LastCanChangeModes = instructions[^1].CanChangeModes,
            };
            sequence.Blocks.Add(block);
            blocks.Add(block);
            uint page = physicalStart >> 12;
            if (!_blocksByPhysicalPage.TryGetValue(page, out List<DecodedBlock>? pageBlocks))
            {
                pageBlocks = [];
                _blocksByPhysicalPage.Add(page, pageBlocks);
                AddRamCodePageFlag(page);
            }

            pageBlocks.Add(block);
        }

        if (validateChecksum)
        {
            BuildValidationPages(sequence);
            sequence.ValidationPageGenerations = new uint[sequence.ValidationPages.Count];
            for (int i = 0; i < sequence.ValidationPages.Count; i++)
            {
                sequence.ValidationPageGenerations[i] =
                    GetRamCodePageWriteGeneration(sequence.ValidationPages[i]);
            }
        }
    }

    private void ExecuteIcbi(uint raw)
    {
        uint ra = (raw >> 16) & 0x1F;
        uint rb = (raw >> 11) & 0x1F;
        uint address = unchecked((ra == 0 ? 0u : _gpr[ra]) + _gpr[rb]);
        uint page = address & 0xFFFF_F000u;
        if (!_effectiveCodePages.Contains(page >> VtlbPageShift))
        {
            return;
        }

        InvalidateEffectiveCodeRange(page, page | 0xFFFu);
        uint pcPage = unchecked(_pc - 4) & 0xFFFF_F000u;
        uint pageDelta = page > pcPage ? page - pcPage : pcPage - page;
        if (pageDelta <= 0x1000)
        {
            _externalControlTransfer = true;
        }
    }

    private void InvalidateEffectiveCodeRange(uint start, uint end)
    {
        uint rangeStart = start - Math.Min(start, CompileForwardsBytes);
        var invalidated = new List<ulong>();
        foreach (ulong key in _blocksByPc.Keys)
        {
            uint pc = unchecked((uint)key);
            if (pc >= rangeStart && pc <= end)
            {
                invalidated.Add(key);
            }
        }

        foreach (ulong key in invalidated)
        {
            if (_blocksByPc.Remove(key, out DecodedBlock? block))
            {
                block.Window.Invalid = true;
            }
        }
    }

    private static DecodedInstruction DecodeInstruction(uint raw, uint pc)
    {
        uint opcode = raw >> 26;
        var instruction = new DecodedInstruction
        {
            Raw = raw,
            Pc = pc,
            Cycles = 1,
            TimingOp = PpcTimingOp.Normal,
        };

        switch (opcode)
        {
            case 0x10:
                instruction.UnconditionalBranch = ((raw >> 21) & 0x14) == 0x14;
                instruction.EndsBlock = instruction.UnconditionalBranch;
                instruction.BlockEnd = true;
                break;
            case 0x11:
                instruction.EndsBlock = true;
                instruction.BlockEnd = true;
                break;
            case 0x12:
                instruction.UnconditionalBranch = true;
                instruction.EndsBlock = true;
                instruction.BlockEnd = true;
                break;
            case 0x13:
                {
                    uint xo13 = (raw >> 1) & 0x3FF;
                    if (xo13 is 0x010 or 0x210)
                    {
                        instruction.UnconditionalBranch = ((raw >> 21) & 0x14) == 0x14;
                        instruction.EndsBlock = instruction.UnconditionalBranch;
                        instruction.BlockEnd = true;
                    }
                    else if (xo13 == 0x032 || xo13 == 0x096)
                    {
                        instruction.EndsBlock = true;
                        instruction.BlockEnd = true;
                    }

                    break;
                }

            case 0x1F:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    if (xo is 0x092 or 0x096 or 0x254 or 0x274 or 0x3D2 or 0x3D6 or 0x3F2)
                    {
                        instruction.EndsBlock = true;
                        instruction.BlockEnd = true;
                    }
                    else if (xo == 0x1D3 && SprAffectsTranslation(raw))
                    {
                        instruction.BlockEnd = true;
                    }

                    break;
                }
        }

        return instruction;
    }

    private static bool IsCrLogicalXo(uint xo)
    {
        return xo is 0x021 or 0x081 or 0x0C1 or 0x0E1 or 0x101 or 0x121 or 0x1A1 or 0x1C1;
    }

    private static bool SprAffectsTranslation(uint raw)
    {
        uint spr = unchecked((uint)SprField(raw));
        return spr is SprSdr1 or SprHid0 || (spr >= SprIbat0U && spr <= SprDbat0U + 7);
    }
}
