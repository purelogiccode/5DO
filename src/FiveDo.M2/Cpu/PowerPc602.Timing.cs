using System;
using System.Runtime.CompilerServices;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private int _pendingCycles;
    private int _unflushedCycles;
    private bool _previousModifiedCr;
    private bool _instructionModifiedCr;

    /// <summary>
    /// Advances the CPU by one master clock cycle using MAME's PowerPC 602 cycle
    /// model: multi-cycle instructions stall for their remaining cycles and
    /// zero-cycle folded instructions share the current cycle.
    /// </summary>
    public void StepCycle()
    {
        _runCycleBase = _cycles;
        UpdateDecrementer();
        if ((_irqPending & 0x07) != 0 && (_msr & MsrEe) != 0)
        {
            TakeInterrupt(_pc);
            ResetInstructionTimingState();
            _cycles++;
            return;
        }

        if ((_msr & MsrPow) != 0)
        {
            _cycles++;
            return;
        }

        if (_pendingCycles > 0)
        {
            _pendingCycles--;
            _cycles++;
            return;
        }

        int consumed = 0;
        int zeroCycleInstructions = 0;
        while (consumed == 0)
        {
            uint pc = _pc;
            uint instruction;
            try
            {
                instruction = FetchInstruction(pc);
            }
            catch (CpuException exception)
            {
                TakeException(exception, pc);
                ResetInstructionTimingState();
                _cycles++;
                return;
            }

            _pc = pc + 4;
            _instructionModifiedCr = false;
            try
            {
                ExecuteInstruction(instruction, pc);
            }
            catch (CpuException exception)
            {
                TakeException(exception, pc);
                ResetInstructionTimingState();
                _cycles++;
                return;
            }

            int cycles = ApplyInstructionTiming(instruction, pc);
            consumed += cycles;
            zeroCycleInstructions++;
            if (zeroCycleInstructions >= 64)
            {
                // Defensive guard for pathological zero-cycle instruction chains.
                consumed = Math.Max(consumed, 1);
                _unflushedCycles = 0;
                _previousModifiedCr = false;
            }
        }

        _cycles++;
        _pendingCycles = consumed - 1;
    }

    private void ResetInstructionTimingState()
    {
        _pendingCycles = 0;
        _unflushedCycles = 0;
        _previousModifiedCr = false;
        _instructionModifiedCr = false;
    }

    private int ApplyInstructionTiming(uint instruction, uint pc)
    {
        bool crFolded = !_previousModifiedCr;
        bool taken = _pc != pc + 4;
        uint opcode = instruction >> 26;
        int cycles = 1;
        bool endsBlock = false;

        switch (opcode)
        {
            case 0x07: // MULLI
                cycles = 2;
                break;
            case 0x10: // BCx
                if (((instruction >> 21) & 0x10) == 0 && crFolded)
                {
                    cycles = 0;
                }

                if (cycles == 0)
                {
                    int offset = SignExtend14(instruction);
                    uint target = (instruction & 2) != 0 ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
                    if (target == pc)
                    {
                        cycles = 1;
                    }
                }

                if (taken || ((instruction >> 21) & 0x14) == 0x14)
                {
                    endsBlock = true;
                }

                break;
            case 0x11: // SC
                cycles = 3;
                endsBlock = true;
                break;
            case 0x12: // Bx
                if (_pc != pc)
                {
                    cycles = 0;
                }

                endsBlock = true;
                break;
            case 0x13: // Group 19 (XL/XO)
                {
                    uint xo = (instruction >> 1) & 0x3FF;
                    if (xo == 0x000 || IsCrLogicalXo(xo))
                    {
                        if (crFolded)
                        {
                            cycles = 0;
                        }
                    }
                    else if (xo == 0x032)
                    {
                        cycles = 3;
                        endsBlock = true;
                    }
                    else if (xo == 0x010 || xo == 0x210)
                    {
                        if (taken || (((instruction >> 21) & 0x14) == 0x14))
                        {
                            endsBlock = true;
                        }
                    }
                }

                break;
            case 0x1F: // Group 31 (XO)
                {
                    uint xo = (instruction >> 1) & 0x3FF;
                    switch (xo)
                    {
                        case 0x00B: // MULHWUx
                        case 0x04B: // MULHWx
                        case 0x0EB: // MULLWx
                        case 0x2EB: // MULLWOx
                            cycles = 2;
                            break;
                        case 0x1CB: // DIVWUx
                        case 0x1EB: // DIVWx
                        case 0x3CB: // DIVWUOx
                        case 0x3EB: // DIVWOx
                            cycles = 33;
                            break;
                        case 0x255: // LSWI
                        case 0x2D5: // STSWI
                            cycles = (int)((((((instruction >> 11) & 0x1F) - 1) & 0x1F) + 4) / 4);
                            break;
                        case 0x153: // MFSPR
                            {
                                uint spr = unchecked((uint)SprField(instruction));
                                if (spr == SprTblRead || spr == SprDec)
                                {
                                    cycles = 100;
                                }
                            }

                            break;
                        case 0x173: // MFTB
                            if (unchecked((uint)SprField(instruction)) == SprTblRead)
                            {
                                cycles = 100;
                            }

                            break;
                        case 0x092: // MTMSR
                        case 0x096: // ISYNC
                        case 0x254: // ESA
                        case 0x274: // DSA
                        case 0x3D6: // ICBI
                            endsBlock = true;
                            break;
                    }
                }

                break;
            case 0x2E: // LMW
            case 0x2F: // STMW
                cycles = 32 - (int)((instruction >> 21) & 0x1F);
                break;
            case 0x3B: // Single-precision floating point
                if (((instruction >> 1) & 0x1F) == 0x12)
                {
                    cycles = 17; // FDIVSx
                }

                break;
            case 0x3F: // Double-precision floating point
                {
                    uint xo = (instruction >> 1) & 0x3FF;
                    if ((xo & 0x10) != 0)
                    {
                        switch (xo & 0x1F)
                        {
                            case 0x12: // FDIVx
                                cycles = 31;
                                break;
                            case 0x17: // FSELx
                            case 0x19: // FMULx
                            case 0x1C: // FMSUBx
                            case 0x1D: // FMADDx
                            case 0x1E: // FNMSUBx
                            case 0x1F: // FNMADDx
                                cycles = 2;
                                break;
                        }
                    }
                }

                break;
        }

        bool isBranch = opcode == 0x12
            || ((opcode == 0x10 || (opcode == 0x13 && (((instruction >> 1) & 0x3FF) is 0x010 or 0x210)))
                && (taken || ((instruction >> 21) & 0x14) == 0x14));
        if (cycles == 0 && isBranch && _unflushedCycles == 0)
        {
            // MAME's DRC forces a single cycle onto a branch that would otherwise
            // form a zero-cycle compilation block.
            cycles = 1;
        }

        if (endsBlock)
        {
            _unflushedCycles = 0;
            _previousModifiedCr = false;
        }
        else if (IsFlushInstruction(instruction))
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

    private static bool IsCrLogicalXo(uint xo)
    {
        return xo is 0x021 or 0x081 or 0x0C1 or 0x0E1 or 0x101 or 0x121 or 0x1A1 or 0x1C1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFlushInstruction(uint instruction)
    {
        uint opcode = instruction >> 26;
        if (opcode >= 0x20 && opcode <= 0x37)
        {
            return true;
        }

        if (opcode != 0x1F)
        {
            return false;
        }

        uint xo = (instruction >> 1) & 0x3FF;
        switch (xo)
        {
            case 0x014:
            case 0x017:
            case 0x037:
            case 0x057:
            case 0x077:
            case 0x096:
            case 0x097:
            case 0x0B7:
            case 0x0D7:
            case 0x0F7:
            case 0x117:
            case 0x137:
            case 0x157:
            case 0x177:
            case 0x197:
            case 0x1B7:
            case 0x215:
            case 0x216:
            case 0x217:
            case 0x237:
            case 0x255:
            case 0x257:
            case 0x277:
            case 0x295:
            case 0x296:
            case 0x297:
            case 0x2B7:
            case 0x2D5:
            case 0x2D7:
            case 0x2F7:
            case 0x316:
            case 0x396:
            case 0x3D6:
            case 0x3D7:
                return true;
            case 0x153: // MFSPR (slow SPR path)
                {
                    uint spr = unchecked((uint)SprField(instruction));
                    return spr is not (0 or SprXer or SprLr or SprCtr or SprSprg0 or SprSprg1 or SprSprg2 or SprSprg3 or SprPvr);
                }

            case 0x173: // MFTB
            case 0x1D3: // MTSPR (slow SPR path)
                {
                    uint spr = unchecked((uint)SprField(instruction));
                    return spr is not (SprXer or SprLr or SprCtr or SprSprg0 or SprSprg1 or SprSprg2 or SprSprg3 or SprPvr);
                }

            default:
                return false;
        }
    }
}
