using System;
using System.Collections.Generic;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private const uint BranchTargetDynamic = uint.MaxValue;
    private const int CompileBackwardsBytes = 128;
    private const int CompileForwardsBytes = 512;
    private const int CompileMaxSequence = 64;

    private sealed class PpcDescriptor
    {
        public uint Pc;
        public uint Raw;
        public int Cycles;
        public bool WritesCr;
        public bool IsBranch;
        public bool UnconditionalBranch;
        public uint TargetPc;
        public bool BranchStaticEnd;
        public bool IsBranchTarget;
        public bool IntrablockBranch;
        public bool EndSequence;
        public bool ReturnToStart;
        public bool CanChangeModes;
    }

    private sealed class PpcSequence
    {
        public PpcSequence(List<PpcDescriptor> instructions)
        {
            Instructions = instructions;
        }

        public List<PpcDescriptor> Instructions { get; }

        public uint StartPc => Instructions[0].Pc;
    }

    private List<PpcSequence> DescribeWindow(uint startpc)
    {
        uint minpc = startpc - Math.Min(CompileBackwardsBytes, startpc);
        uint maxpc = startpc + Math.Min(CompileForwardsBytes, 0xFFFF_FFFFu - startpc);
        var descByPc = new Dictionary<uint, PpcDescriptor>();
        var stack = new Stack<(uint Target, uint Source)>();
        stack.Push((startpc, 0u));
        while (stack.Count > 0)
        {
            (uint target, uint source) = stack.Pop();
            _ = source;
            if (descByPc.TryGetValue(target, out PpcDescriptor? existing))
            {
                existing.IsBranchTarget = true;
                continue;
            }

            PpcDescriptor? prev = null;
            uint curpc = target;
            while (curpc >= minpc && curpc < maxpc && !descByPc.ContainsKey(curpc))
            {
                uint raw;
                try
                {
                    uint physical = TranslateAddress(curpc, M2CpuAccessType.Fetch);
                    raw = ReadInstructionWord(physical);
                }
                catch (CpuException)
                {
                    break;
                }

                PpcDescriptor descriptor = DescribeInstruction(raw, curpc, prev?.WritesCr ?? false);
                descByPc[curpc] = descriptor;
                prev = descriptor;
                if (curpc == target)
                {
                    descriptor.IsBranchTarget = true;
                }

                if (descriptor.IsBranch
                    && descriptor.TargetPc >= minpc
                    && descriptor.TargetPc < maxpc
                    && stack.Count < 100)
                {
                    descriptor.IntrablockBranch = true;
                    stack.Push((descriptor.TargetPc, curpc));
                }

                if (descriptor.BranchStaticEnd)
                {
                    break;
                }

                curpc += 4;
            }
        }

        var sequences = new List<PpcSequence>();
        BuildSequencesSegment(descByPc, startpc, maxpc, redispatch: true, sequences);
        BuildSequencesSegment(descByPc, minpc, startpc, redispatch: false, sequences);
        return sequences;
    }

    private static void BuildSequencesSegment(
        Dictionary<uint, PpcDescriptor> descByPc,
        uint segmentStart,
        uint segmentEnd,
        bool redispatch,
        List<PpcSequence> sequences)
    {
        if (segmentStart >= segmentEnd)
        {
            return;
        }

        var descriptors = new List<PpcDescriptor>();
        foreach (PpcDescriptor descriptor in descByPc.Values)
        {
            if (descriptor.Pc >= segmentStart && descriptor.Pc < segmentEnd)
            {
                descriptors.Add(descriptor);
            }
        }

        descriptors.Sort(static (left, right) => left.Pc.CompareTo(right.Pc));
        int consecutive = 0;
        for (int i = 0; i < descriptors.Count; i++)
        {
            PpcDescriptor current = descriptors[i];
            descByPc.TryGetValue(unchecked(current.Pc + 4), out PpcDescriptor? next);
            if (next is not null && next.Pc >= segmentEnd)
            {
                next = null;
            }

            if (next is null)
            {
                current.EndSequence = true;
                if (!redispatch && unchecked(current.Pc + 4) == segmentEnd)
                {
                    current.ReturnToStart = true;
                }
            }
            else if (next.IsBranchTarget)
            {
                current.EndSequence = true;
            }

            consecutive++;
            if (consecutive >= CompileMaxSequence)
            {
                current.EndSequence = true;
            }

            if (current.EndSequence)
            {
                consecutive = 0;
            }
        }

        List<PpcDescriptor>? currentSequence = null;
        foreach (PpcDescriptor descriptor in descriptors)
        {
            currentSequence ??= [];
            currentSequence.Add(descriptor);
            if (descriptor.EndSequence)
            {
                sequences.Add(new PpcSequence(currentSequence));
                currentSequence = null;
            }
        }

        if (currentSequence is not null)
        {
            sequences.Add(new PpcSequence(currentSequence));
        }
    }

    private static PpcDescriptor DescribeInstruction(uint raw, uint pc, bool prevWritesCr)
    {
        var descriptor = new PpcDescriptor
        {
            Pc = pc,
            Raw = raw,
            Cycles = 1,
            WritesCr = InstructionWritesCr(raw),
        };
        uint opcode = raw >> 26;
        switch (opcode)
        {
            case 0x03: // TWI
                return descriptor;
            case 0x07: // MULLI
                descriptor.Cycles = 2;
                return descriptor;
            case 0x0A: // CMPLI
            case 0x0B: // CMPI
            case 0x0D: // ADDIC.
                return descriptor;
            case 0x10: // BCx
                {
                    uint bo = (raw >> 21) & 0x1F;
                    if ((bo & 0x10) == 0 && !prevWritesCr)
                    {
                        descriptor.Cycles = 0;
                    }

                    int offset = SignExtend14(raw);
                    uint target = (raw & 2) != 0 ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
                    descriptor.TargetPc = target;
                    if (target == pc && descriptor.Cycles == 0)
                    {
                        descriptor.Cycles = 1;
                    }

                    descriptor.IsBranch = true;
                    if ((bo & 0x14) == 0x14)
                    {
                        descriptor.UnconditionalBranch = true;
                        descriptor.BranchStaticEnd = true;
                    }

                    return descriptor;
                }

            case 0x11: // SC
                descriptor.Cycles = 3;
                descriptor.BranchStaticEnd = true;
                return descriptor;
            case 0x12: // Bx
                {
                    int offset = SignExtend24(raw);
                    uint target = (raw & 2) != 0 ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
                    descriptor.TargetPc = target;
                    descriptor.Cycles = target != pc ? 0 : 1;
                    descriptor.IsBranch = true;
                    descriptor.UnconditionalBranch = true;
                    descriptor.BranchStaticEnd = true;
                    return descriptor;
                }

            case 0x13:
                return DescribeGroup13(raw, descriptor, prevWritesCr);
            case 0x1F:
                return DescribeGroup31(raw, descriptor);
            case 0x2E: // LMW
            case 0x2F: // STMW
                descriptor.Cycles = 32 - (int)((raw >> 21) & 0x1F);
                return descriptor;
            case 0x3B:
                if (((raw >> 1) & 0x1F) == 0x12)
                {
                    descriptor.Cycles = 17;
                }

                return descriptor;
            case 0x3F:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    if ((xo & 0x10) != 0)
                    {
                        switch (xo & 0x1F)
                        {
                            case 0x12:
                                descriptor.Cycles = 31;
                                break;
                            case 0x17:
                            case 0x19:
                            case 0x1C:
                            case 0x1D:
                            case 0x1E:
                            case 0x1F:
                                descriptor.Cycles = 2;
                                break;
                        }
                    }

                    return descriptor;
                }

            default:
                return descriptor;
        }
    }

    private static PpcDescriptor DescribeGroup13(uint raw, PpcDescriptor descriptor, bool prevWritesCr)
    {
        uint xo = (raw >> 1) & 0x3FF;
        switch (xo)
        {
            case 0x000: // MCRF (MAME labels this MTCRF)
                if (!prevWritesCr)
                {
                    descriptor.Cycles = 0;
                }

                return descriptor;
            case 0x010: // BCLRx
            case 0x210: // BCCTRx
                {
                    if (xo == 0x210 && ((raw >> 21) & 0x04) == 0)
                    {
                        return descriptor;
                    }

                    uint bo = (raw >> 21) & 0x1F;
                    descriptor.IsBranch = true;
                    descriptor.TargetPc = BranchTargetDynamic;
                    if ((bo & 0x14) == 0x14)
                    {
                        descriptor.UnconditionalBranch = true;
                        descriptor.BranchStaticEnd = true;
                    }

                    return descriptor;
                }

            case 0x021: // CRNOR
            case 0x081: // CRANDC
            case 0x0C1: // CRXOR
            case 0x0E1: // CRNAND
            case 0x101: // CRAND
            case 0x121: // CREQV
            case 0x1A1: // CRORC
            case 0x1C1: // CROR
                if (!prevWritesCr)
                {
                    descriptor.Cycles = 0;
                }

                return descriptor;
            case 0x032: // RFI
                descriptor.Cycles = 3;
                descriptor.IsBranch = true;
                descriptor.UnconditionalBranch = true;
                descriptor.BranchStaticEnd = true;
                descriptor.CanChangeModes = true;
                descriptor.TargetPc = BranchTargetDynamic;
                return descriptor;
            case 0x096: // ISYNC
                descriptor.BranchStaticEnd = true;
                return descriptor;
            default:
                return descriptor;
        }
    }

    private static PpcDescriptor DescribeGroup31(uint raw, PpcDescriptor descriptor)
    {
        uint xo = (raw >> 1) & 0x3FF;
        switch (xo)
        {
            case 0x00B: // MULHWU
            case 0x04B: // MULHW
            case 0x0EB: // MULLW
            case 0x2EB: // MULLWO
                descriptor.Cycles = 2;
                return descriptor;
            case 0x1CB: // DIVWU
            case 0x1EB: // DIVW
            case 0x3CB: // DIVWUO
            case 0x3EB: // DIVWO
                descriptor.Cycles = 33;
                return descriptor;
            case 0x153: // MFSPR
                {
                    uint spr = unchecked((uint)SprField(raw));
                    if (spr == SprTblRead || spr == SprDec)
                    {
                        descriptor.Cycles = 100;
                    }

                    return descriptor;
                }

            case 0x173: // MFTB
                if (unchecked((uint)SprField(raw)) == SprTblRead)
                {
                    descriptor.Cycles = 100;
                }

                return descriptor;
            case 0x255: // LSWI
            case 0x2D5: // STSWI
                descriptor.Cycles = (((((int)(raw >> 11) & 0x1F) - 1) & 0x1F) + 4) / 4;
                return descriptor;
            case 0x092: // MTMSR
                descriptor.BranchStaticEnd = true;
                descriptor.CanChangeModes = true;
                return descriptor;
            case 0x254: // ESA
            case 0x274: // DSA
                descriptor.BranchStaticEnd = true;
                descriptor.CanChangeModes = true;
                return descriptor;
            case 0x3D2: // TLBLD
            case 0x3F2: // TLBLI
            case 0x3D6: // ICBI
                descriptor.BranchStaticEnd = true;
                return descriptor;
            default:
                return descriptor;
        }
    }

    private static bool InstructionWritesCr(uint raw)
    {
        uint opcode = raw >> 26;
        bool rc = (raw & 1) != 0;
        switch (opcode)
        {
            case 0x0A:
            case 0x0B:
            case 0x0D:
            case 0x1C:
            case 0x1D:
                return true;
            case 0x13:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    return xo is 0x000 or 0x021 or 0x081 or 0x0C1 or 0x0E1
                        or 0x101 or 0x121 or 0x1A1 or 0x1C1;
                }

            case 0x14:
            case 0x15:
            case 0x17:
                return rc;
            case 0x1F:
                return Group31WritesCr(raw, (raw >> 1) & 0x3FF, rc);
            case 0x3B:
                return rc;
            case 0x3F:
                {
                    uint xo = (raw >> 1) & 0x3FF;
                    if ((xo & 0x10) != 0)
                    {
                        return rc;
                    }

                    return rc || xo is 0x000 or 0x020 or 0x040;
                }

            default:
                return false;
        }
    }

    private static bool Group31WritesCr(uint raw, uint xo, bool rc)
    {
        switch (xo)
        {
            case 0x000:
            case 0x020:
            case 0x200:
                return true;
            case 0x090:
                return ((raw >> 12) & 0xFF) != 0;
            case 0x096:
                return true;
            case 0x008:
            case 0x00A:
            case 0x028:
            case 0x088:
            case 0x08A:
            case 0x0C8:
            case 0x0CA:
            case 0x0E8:
            case 0x0EA:
            case 0x208:
            case 0x20A:
            case 0x228:
            case 0x288:
            case 0x28A:
            case 0x2C8:
            case 0x2CA:
            case 0x2E8:
            case 0x2EA:
            case 0x00B:
            case 0x04B:
            case 0x0EB:
            case 0x2EB:
            case 0x1CB:
            case 0x1EB:
            case 0x3CB:
            case 0x3EB:
            case 0x10A:
            case 0x30A:
            case 0x068:
            case 0x268:
            case 0x018:
            case 0x01C:
            case 0x03C:
            case 0x07C:
            case 0x11C:
            case 0x13C:
            case 0x19C:
            case 0x1BC:
            case 0x1DC:
            case 0x218:
            case 0x318:
            case 0x01A:
            case 0x39A:
            case 0x3BA:
            case 0x338:
                return rc;
            default:
                return false;
        }
    }
}
