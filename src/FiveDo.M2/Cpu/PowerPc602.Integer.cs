using System;
using System.Runtime.CompilerServices;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private void ExecuteInstruction(uint op, uint pc)
    {
        _instructionsExecuted++;
        uint opcode = op >> 26;
        switch (opcode)
        {
            case 0x02: // TDI - 64-bit only
            case 0x1E: // 64-bit group
            case 0x3A: // 64-bit group
            case 0x3E: // 64-bit group
                throw ProgramException(0);
            case 0x03: // TWI
                ExecuteTrapWordImmediate(op);
                return;
            case 0x07: // MULLI
                Gpr[Rd(op)] = unchecked((uint)((int)Gpr[Ra(op)] * SignExtend16(op)));
                return;
            case 0x08: // SUBFIC
                ExecuteSubfic(op);
                return;
            case 0x0A: // CMPLI
                SetCrFieldCompare(Crfd(op), false, Gpr[Ra(op)], Uimm(op));
                return;
            case 0x0B: // CMPI
                SetCrFieldCompare(Crfd(op), true, Gpr[Ra(op)], unchecked((uint)SignExtend16(op)));
                return;
            case 0x0C: // ADDIC
                ExecuteAddic(op, updateCr0: false);
                return;
            case 0x0D: // ADDIC.
                ExecuteAddic(op, updateCr0: true);
                return;
            case 0x0E: // ADDI
                Gpr[Rd(op)] = unchecked(GprRa(op) + (uint)SignExtend16(op));
                return;
            case 0x0F: // ADDIS
                Gpr[Rd(op)] = unchecked(GprRa(op) + ((uint)SignExtend16(op) << 16));
                return;
            case 0x10: // BCx
                ExecuteBranchConditional(op, pc, toLr: false, toCtr: false);
                return;
            case 0x11: // SC
                _spr[SprSrr0] = pc + 4;
                _spr[SprSrr1] = _msr & MsrMask;
                SetMsr(_msr & ~(MsrIr | MsrDr | MsrPr | MsrEe | MsrPow | MsrTgpr));
                _pc = ExceptionVectorBase() | ExceptionVector(ExceptionSyscall);
                return;
            case 0x12: // Bx
                ExecuteBranch(op, pc);
                return;
            case 0x13: // Group 13
                ExecuteGroup13(op, pc);
                return;
            case 0x14: // RLWIMI
                ExecuteRlwimi(op);
                return;
            case 0x15: // RLWINM
                ExecuteRlwinm(op);
                return;
            case 0x17: // RLWNM
                ExecuteRlwnm(op);
                return;
            case 0x18: // ORI
                Gpr[Ra(op)] = Gpr[Rs(op)] | Uimm(op);
                return;
            case 0x19: // ORIS
                Gpr[Ra(op)] = Gpr[Rs(op)] | (Uimm(op) << 16);
                return;
            case 0x1A: // XORI
                Gpr[Ra(op)] = Gpr[Rs(op)] ^ Uimm(op);
                return;
            case 0x1B: // XORIS
                Gpr[Ra(op)] = Gpr[Rs(op)] ^ (Uimm(op) << 16);
                return;
            case 0x1C: // ANDI.
                Gpr[Ra(op)] = Gpr[Rs(op)] & Uimm(op);
                SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x1D: // ANDIS.
                Gpr[Ra(op)] = Gpr[Rs(op)] & (Uimm(op) << 16);
                SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x1F: // Group 31
                ExecuteGroup1F(op);
                return;
            case 0x20: // LWZ
                ExecuteLoadWord(op, update: false);
                return;
            case 0x21: // LWZU
                ExecuteLoadWord(op, update: true);
                return;
            case 0x22: // LBZ
                ExecuteLoadByte(op, update: false);
                return;
            case 0x23: // LBZU
                ExecuteLoadByte(op, update: true);
                return;
            case 0x24: // STW
                ExecuteStoreWord(op, update: false);
                return;
            case 0x25: // STWU
                ExecuteStoreWord(op, update: true);
                return;
            case 0x26: // STB
                ExecuteStoreByte(op, update: false);
                return;
            case 0x27: // STBU
                ExecuteStoreByte(op, update: true);
                return;
            case 0x28: // LHZ
                ExecuteLoadHalf(op, update: false, signed: false);
                return;
            case 0x29: // LHZU
                ExecuteLoadHalf(op, update: true, signed: false);
                return;
            case 0x2A: // LHA
                ExecuteLoadHalf(op, update: false, signed: true);
                return;
            case 0x2B: // LHAU
                ExecuteLoadHalf(op, update: true, signed: true);
                return;
            case 0x2C: // STH
                ExecuteStoreHalf(op, update: false);
                return;
            case 0x2D: // STHU
                ExecuteStoreHalf(op, update: true);
                return;
            case 0x2E: // LMW
                ExecuteLoadMultiple(op);
                return;
            case 0x2F: // STMW
                ExecuteStoreMultiple(op);
                return;
            case 0x30: // LFS
                ExecuteLoadFloatSingle(op, update: false, indexed: false);
                return;
            case 0x31: // LFSU
                ExecuteLoadFloatSingle(op, update: true, indexed: false);
                return;
            case 0x32: // LFD
                ExecuteLoadFloatDouble(op, update: false, indexed: false);
                return;
            case 0x33: // LFDU
                ExecuteLoadFloatDouble(op, update: true, indexed: false);
                return;
            case 0x34: // STFS
                ExecuteStoreFloatSingle(op, update: false, indexed: false);
                return;
            case 0x35: // STFSU
                ExecuteStoreFloatSingle(op, update: true, indexed: false);
                return;
            case 0x36: // STFD
                ExecuteStoreFloatDouble(op, update: false, indexed: false);
                return;
            case 0x37: // STFDU
                ExecuteStoreFloatDouble(op, update: true, indexed: false);
                return;
            case 0x3B: // Single-precision floating point
                ExecuteGroup3B(op);
                return;
            case 0x3F: // Double-precision floating point / FPSCR
                ExecuteGroup3F(op);
                return;
            default:
                throw ProgramException(0);
        }
    }

    private void ExecuteGroup13(uint op, uint pc)
    {
        uint xo = (op >> 1) & 0x3FF;
        switch (xo)
        {
            case 0x010: // BCLRx
                ExecuteBranchConditional(op, pc, toLr: true, toCtr: false);
                return;
            case 0x210: // BCCTRx
                ExecuteBranchConditional(op, pc, toLr: false, toCtr: true);
                return;
            case 0x000: // MCRF
                SetCrField(Crfd(op), GetCrField(Crfs(op)));
                return;
            case 0x101: // CRAND
                SetCrBit(Crbd(op), CrBit(Crba(op)) & CrBit(Crbb(op)));
                return;
            case 0x081: // CRANDC
                SetCrBit(Crbd(op), CrBit(Crba(op)) & ~CrBit(Crbb(op)));
                return;
            case 0x0E1: // CRNAND
                SetCrBit(Crbd(op), ~(CrBit(Crba(op)) & CrBit(Crbb(op))));
                return;
            case 0x1C1: // CROR
                SetCrBit(Crbd(op), CrBit(Crba(op)) | CrBit(Crbb(op)));
                return;
            case 0x1A1: // CRORC
                SetCrBit(Crbd(op), CrBit(Crba(op)) | ~CrBit(Crbb(op)));
                return;
            case 0x021: // CRNOR
                SetCrBit(Crbd(op), ~(CrBit(Crba(op)) | CrBit(Crbb(op))));
                return;
            case 0x0C1: // CRXOR
                SetCrBit(Crbd(op), CrBit(Crba(op)) ^ CrBit(Crbb(op)));
                return;
            case 0x121: // CREQV
                SetCrBit(Crbd(op), ~(CrBit(Crba(op)) ^ CrBit(Crbb(op))));
                return;
            case 0x032: // RFI
                {
                    uint nextMsr = (_msr & ~MsrMask) | (_spr[SprSrr1] & MsrMask);
                    nextMsr &= ~MsrTgpr;
                    SetMsr(nextMsr);
                    _pc = _spr[SprSrr0] & ~3u;
                    return;
                }
            case 0x096: // ISYNC
                return;
            default:
                throw ProgramException(0);
        }
    }

    private void ExecuteGroup1F(uint op)
    {
        uint xo = (op >> 1) & 0x3FF;
        bool rc = (op & 1) != 0;
        bool oe = (op & 0x400) != 0;
        switch (xo)
        {
            case 0x004: // TW
                ExecuteTrapWord(op);
                return;
            case 0x000: // CMP
                SetCrFieldCompare(Crfd(op), true, Gpr[Ra(op)], Gpr[Rb(op)]);
                return;
            case 0x020: // CMPL
                SetCrFieldCompare(Crfd(op), false, Gpr[Ra(op)], Gpr[Rb(op)]);
                return;
            case 0x00A: // ADDC
            case 0x20A: // ADDCO
                ExecuteAddc(op, oe, rc);
                return;
            case 0x08A: // ADDE
            case 0x28A: // ADDEO
                ExecuteAdde(op, oe, rc);
                return;
            case 0x0CA: // ADDZE
            case 0x2CA: // ADDZEO
                ExecuteAddze(op, oe, rc);
                return;
            case 0x0EA: // ADDME
            case 0x2EA: // ADDMEO
                ExecuteAddme(op, oe, rc);
                return;
            case 0x10A: // ADD
            case 0x30A: // ADDO
                ExecuteAdd(op, oe, rc);
                return;
            case 0x008: // SUBFC
            case 0x208: // SUBFCO
                ExecuteSubfc(op, oe, rc);
                return;
            case 0x028: // SUBF
            case 0x228: // SUBFO
                ExecuteSubf(op, oe, rc);
                return;
            case 0x088: // SUBFE
            case 0x288: // SUBFEO
                ExecuteSubfe(op, oe, rc);
                return;
            case 0x0C8: // SUBFZE
            case 0x2C8: // SUBFZEO
                ExecuteSubfze(op, oe, rc);
                return;
            case 0x0E8: // SUBFME
            case 0x2E8: // SUBFMEO
                ExecuteSubfme(op, oe, rc);
                return;
            case 0x068: // NEG
            case 0x268: // NEGO
                ExecuteNeg(op, oe, rc);
                return;
            case 0x00B: // MULHWU
                ExecuteMulhwu(op, rc);
                return;
            case 0x04B: // MULHW
                ExecuteMulhw(op, rc);
                return;
            case 0x0EB: // MULLW
            case 0x2EB: // MULLWO
                ExecuteMullw(op, oe, rc);
                return;
            case 0x1CB: // DIVWU
            case 0x3CB: // DIVWUO
                ExecuteDivwu(op, oe, rc);
                return;
            case 0x1EB: // DIVW
            case 0x3EB: // DIVWO
                ExecuteDivw(op, oe, rc);
                return;
            case 0x01C: // AND
                Gpr[Ra(op)] = Gpr[Rs(op)] & Gpr[Rb(op)];
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x03C: // ANDC
                Gpr[Ra(op)] = Gpr[Rs(op)] & ~Gpr[Rb(op)];
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x1DC: // NAND
                Gpr[Ra(op)] = ~(Gpr[Rs(op)] & Gpr[Rb(op)]);
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x1BC: // OR
                Gpr[Ra(op)] = Gpr[Rs(op)] | Gpr[Rb(op)];
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x19C: // ORC
                Gpr[Ra(op)] = Gpr[Rs(op)] | ~Gpr[Rb(op)];
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x07C: // NOR
                Gpr[Ra(op)] = ~(Gpr[Rs(op)] | Gpr[Rb(op)]);
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x13C: // XOR
                Gpr[Ra(op)] = Gpr[Rs(op)] ^ Gpr[Rb(op)];
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x11C: // EQV
                Gpr[Ra(op)] = ~(Gpr[Rs(op)] ^ Gpr[Rb(op)]);
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x018: // SLW
                ExecuteSlw(op, rc);
                return;
            case 0x218: // SRW
                ExecuteSrw(op, rc);
                return;
            case 0x318: // SRAW
                ExecuteSraw(op, rc);
                return;
            case 0x338: // SRAWI
                ExecuteSrawi(op, rc);
                return;
            case 0x01A: // CNTLZW
                Gpr[Ra(op)] = CountLeadingZeros(Gpr[Rs(op)]);
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x3BA: // EXTSB
                Gpr[Ra(op)] = unchecked((uint)(sbyte)Gpr[Rs(op)]);
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x39A: // EXTSH
                Gpr[Ra(op)] = unchecked((uint)(short)Gpr[Rs(op)]);
                if (rc) SetCr0FromResult(Gpr[Ra(op)]);
                return;
            case 0x013: // MFCR
                Gpr[Rd(op)] = _cr;
                return;
            case 0x053: // MFMSR
                Gpr[Rd(op)] = _msr;
                return;
            case 0x153: // MFSPR
                ExecuteMfspr(op);
                return;
            case 0x173: // MFTB
                ExecuteMftb(op);
                return;
            case 0x253: // MFSR
                Gpr[Rd(op)] = _sr[(op >> 16) & 0xF];
                return;
            case 0x293: // MFSRIN
                Gpr[Rd(op)] = _sr[Gpr[Rb(op)] >> 28];
                return;
            case 0x090: // MTCRF
                ExecuteMtcrf(op);
                return;
            case 0x092: // MTMSR
                SetMsr(Gpr[Rs(op)]);
                return;
            case 0x1D3: // MTSPR
                ExecuteMtspr(op);
                return;
            case 0x0D2: // MTSR
                ExecuteMtsr((int)((op >> 16) & 0xF), Gpr[Rs(op)]);
                return;
            case 0x0F2: // MTSRIN
                ExecuteMtsr((int)(Gpr[Rb(op)] >> 28), Gpr[Rs(op)]);
                return;
            case 0x200: // MCRXR
                SetCrField(Crfd(op), ((_xer >> 28) & 0xF) | ((_xer >> 31) & 1));
                _xer &= 0x0FFF_FFFF;
                return;
            case 0x036: // DCBST
                return;
            case 0x056: // DCBF
            case 0x0F6: // DCBTST
            case 0x116: // DCBT
            case 0x256: // SYNC
            case 0x356: // EIEIO
            case 0x1D6: // DCBI
            case 0x236: // TLBSYNC
                return;
            case 0x3D6: // ICBI
                ExecuteIcbi(op);
                return;
            case 0x3F6: // DCBZ
                ExecuteDcbz(op);
                return;
            case 0x132: // TLBIE
                InvalidateArchitecturalTlb(Gpr[Rb(op)]);
                return;
            case 0x172: // TLBIA
                throw ProgramException(0x0008_0000);
            case 0x3D2: // TLBLD
                ExecuteTlbLoad(Gpr[Rb(op)], instruction: false);
                return;
            case 0x3F2: // TLBLI
                ExecuteTlbLoad(Gpr[Rb(op)], instruction: true);
                return;
            case 0x254: // ESA (PowerPC 602 enter supervisor access)
                ExecuteEsa(unchecked(_pc - 4));
                return;
            case 0x274: // DSA (PowerPC 602 data supervisor access)
                ExecuteDsa();
                return;
            case 0x057: // LBZX
                ExecuteLoadByteIndexed(op, update: false);
                return;
            case 0x077: // LBZUX
                ExecuteLoadByteIndexed(op, update: true);
                return;
            case 0x117: // LHZX
                ExecuteLoadHalfIndexed(op, update: false, signed: false);
                return;
            case 0x137: // LHZUX
                ExecuteLoadHalfIndexed(op, update: true, signed: false);
                return;
            case 0x157: // LHAX
                ExecuteLoadHalfIndexed(op, update: false, signed: true);
                return;
            case 0x177: // LHAUX
                ExecuteLoadHalfIndexed(op, update: true, signed: true);
                return;
            case 0x017: // LWZX
                ExecuteLoadWordIndexed(op, update: false);
                return;
            case 0x037: // LWZUX
                ExecuteLoadWordIndexed(op, update: true);
                return;
            case 0x217: // LFSX
                ExecuteLoadFloatSingle(op, update: false, indexed: true);
                return;
            case 0x237: // LFSUX
                ExecuteLoadFloatSingle(op, update: true, indexed: true);
                return;
            case 0x257: // LFDX
                ExecuteLoadFloatDouble(op, update: false, indexed: true);
                return;
            case 0x277: // LFDUX
                ExecuteLoadFloatDouble(op, update: true, indexed: true);
                return;
            case 0x0D7: // STBX
                ExecuteStoreByteIndexed(op, update: false);
                return;
            case 0x0F7: // STBUX
                ExecuteStoreByteIndexed(op, update: true);
                return;
            case 0x197: // STHX
                ExecuteStoreHalfIndexed(op, update: false);
                return;
            case 0x1B7: // STHUX
                ExecuteStoreHalfIndexed(op, update: true);
                return;
            case 0x097: // STWX
                ExecuteStoreWordIndexed(op, update: false);
                return;
            case 0x0B7: // STWUX
                ExecuteStoreWordIndexed(op, update: true);
                return;
            case 0x297: // STFSX
                ExecuteStoreFloatSingle(op, update: false, indexed: true);
                return;
            case 0x2B7: // STFSUX
                ExecuteStoreFloatSingle(op, update: true, indexed: true);
                return;
            case 0x2D7: // STFDX
                ExecuteStoreFloatDouble(op, update: false, indexed: true);
                return;
            case 0x2F7: // STFDUX
                ExecuteStoreFloatDouble(op, update: true, indexed: true);
                return;
            case 0x3D7: // STFIWX
                ExecuteStoreFloatIntegerIndexed(op);
                return;
            case 0x014: // LWARX
                ExecuteLwarx(op);
                return;
            case 0x096: // STWCX.
                ExecuteStwcx(op);
                return;
            case 0x316: // LHBRX
                Gpr[Rd(op)] = ByteSwap16(ReadUInt16Data(unchecked(GprRa(op) + Gpr[Rb(op)])));
                return;
            case 0x216: // LWBRX
                Gpr[Rd(op)] = ByteSwap32(ReadUInt32Data(unchecked(GprRa(op) + Gpr[Rb(op)])));
                return;
            case 0x396: // STHBRX
                WriteUInt16Data(unchecked(GprRa(op) + Gpr[Rb(op)]), (ushort)ByteSwap16((ushort)Gpr[Rs(op)]));
                return;
            case 0x296: // STWBRX
                WriteUInt32Data(unchecked(GprRa(op) + Gpr[Rb(op)]), ByteSwap32(Gpr[Rs(op)]));
                return;
            case 0x255: // LSWI
                ExecuteLoadStringWordImmediate(op);
                return;
            case 0x215: // LSWX
                ExecuteLoadStringWordIndexed(op);
                return;
            case 0x2D5: // STSWI
                ExecuteStoreStringWordImmediate(op);
                return;
            case 0x295: // STSWX
                ExecuteStoreStringWordIndexed(op);
                return;
            default:
                throw ProgramException(0);
        }
    }

    private static int Rd(uint op) => (int)((op >> 21) & 0x1F);

    private static int Rs(uint op) => (int)((op >> 21) & 0x1F);

    private static int Ra(uint op) => (int)((op >> 16) & 0x1F);

    private uint GprRa(uint op) => Ra(op) == 0 ? 0u : Gpr[Ra(op)];

    private static int Rb(uint op) => (int)((op >> 11) & 0x1F);

    private static int Rc(uint op) => (int)((op >> 6) & 0x1F);

    private static int Crfd(uint op) => (int)((op >> 23) & 7);

    private static int Crfs(uint op) => (int)((op >> 18) & 7);

    private static int Crba(uint op) => (int)((op >> 16) & 0x1F);

    private static int Crbb(uint op) => (int)((op >> 11) & 0x1F);

    private static int Crbd(uint op) => (int)((op >> 21) & 0x1F);

    private static int SprField(uint op)
    {
        uint gspr = (op >> 11) & 0x3FF;
        return (int)(((gspr >> 5) | (gspr << 5)) & 0x3FF);
    }

    private static int SignExtend16(uint op) => (short)(op & 0xFFFF);

    private static uint Uimm(uint op) => op & 0xFFFF;

    private static int SignExtend24(uint value)
    {
        int v = (int)(value & 0x03FF_FFFC);
        return (v & 0x0200_0000) != 0 ? v | unchecked((int)0xFC00_0000) : v;
    }

    private static int SignExtend14(uint value)
    {
        int v = (int)(value & 0xFFFC);
        return (v & 0x8000) != 0 ? v | unchecked((int)0xFFFF_0000) : v;
    }

    private static uint ByteSwap16(ushort value) => (uint)((value >> 8) | (value << 8));

    private static uint ByteSwap32(uint value) => (value >> 24) | ((value >> 8) & 0xFF00) | ((value << 8) & 0xFF0000) | (value << 24);

    private static uint CountLeadingZeros(uint value)
    {
        if (value == 0)
        {
            return 32;
        }

        uint count = 0;
        uint mask = 0x8000_0000;
        while ((value & mask) == 0)
        {
            count++;
            mask >>= 1;
        }

        return count;
    }

    private uint GetCrField(int field) => (_cr >> (28 - (4 * field))) & 0xF;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetCrField(int field, uint value)
    {
        int shift = 28 - (4 * field);
        _cr = (_cr & ~(0xFu << shift)) | ((value & 0xFu) << shift);
    }

    private uint CrBit(int bit) => (_cr & (0x8000_0000u >> bit)) != 0 ? 1u : 0u;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetCrBit(int bit, uint value)
    {
        uint mask = 0x8000_0000u >> bit;
        if ((value & 1) != 0)
        {
            _cr |= mask;
        }
        else
        {
            _cr &= ~mask;
        }
    }

    private uint SoBit => (_xer & Xerso) != 0 ? 1u : 0u;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetCr0FromResult(uint result)
    {
        uint field = unchecked((int)result) < 0 ? 8u : result != 0 ? 4u : 2u;
        field |= SoBit;
        SetCrField(0, field);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetCrFieldCompare(int field, bool signed, uint a, uint b)
    {
        uint result;
        if (signed)
        {
            int sa = unchecked((int)a);
            int sb = unchecked((int)b);
            result = sa < sb ? 8u : sa > sb ? 4u : 2u;
        }
        else
        {
            result = a < b ? 8u : a > b ? 4u : 2u;
        }

        result |= SoBit;
        SetCrField(field, result);
    }

    private void ApplyArithmeticFlags(uint result, bool updateCr0, bool updateCa, bool carry, bool updateOv, bool overflow)
    {
        if (updateOv)
        {
            if (overflow)
            {
                _xer |= XerOv | Xerso;
            }
            else
            {
                _xer &= ~XerOv;
            }
        }

        if (updateCa)
        {
            if (carry)
            {
                _xer |= XerCa;
            }
            else
            {
                _xer &= ~XerCa;
            }
        }

        if (updateCr0)
        {
            SetCr0FromResult(result);
        }
    }

    private bool Carry => (_xer & XerCa) != 0;

    private void ExecuteTrapWordImmediate(uint op)
    {
        int a = unchecked((int)Gpr[Ra(op)]);
        int b = SignExtend16(op);
        CheckTrap((int)((op >> 21) & 0x1F), a, b);
    }

    private void ExecuteTrapWord(uint op)
    {
        int a = unchecked((int)Gpr[Ra(op)]);
        int b = unchecked((int)Gpr[Rb(op)]);
        CheckTrap((int)((op >> 21) & 0x1F), a, b);
    }

    private void CheckTrap(int to, int a, int b)
    {
        bool trap = ((to & 0x10) != 0 && a < b)
            || ((to & 0x08) != 0 && a > b)
            || ((to & 0x04) != 0 && a == b)
            || ((to & 0x02) != 0 && (uint)a < (uint)b)
            || ((to & 0x01) != 0 && (uint)a > (uint)b);
        if (trap)
        {
            throw ProgramException(0x20000);
        }
    }

    private CpuException ProgramException(uint srr1Bits) => new(ExceptionProgram, srr1Bits, 0);

    private void ExecuteEsa(uint pc)
    {
        if ((_msr & MsrSa602) != 0)
        {
            throw ProgramException(0x20000);
        }

        if (((_msr & (MsrIr | MsrDr)) != 0) && !IsEsaEnabledAt(pc))
        {
            throw ProgramException(0x0008_0000);
        }

        uint saved = _spr[SprEsasrr602] & ~0xFu;
        saved |= ((_msr >> 15) & 1) << 0;
        saved |= ((_msr >> 22) & 1) << 1;
        saved |= ((_msr >> 23) & 1) << 2;
        saved |= ((_msr >> 14) & 1) << 3;
        _spr[SprEsasrr602] = saved;
        uint nextMsr = _msr & ~(MsrAp602 | MsrEe | MsrPr);
        nextMsr |= MsrSa602;
        SetMsr(nextMsr);
    }

    private void ExecuteDsa()
    {
        if ((_msr & MsrSa602) == 0)
        {
            throw ProgramException(0x20000);
        }

        uint saved = _spr[SprEsasrr602];
        uint nextMsr = _msr & ~(MsrEe | MsrSa602 | MsrAp602 | MsrPr);
        if ((saved & 0x1) != 0)
        {
            nextMsr |= MsrEe;
        }

        if ((saved & 0x2) != 0)
        {
            nextMsr |= MsrSa602;
        }

        if ((saved & 0x4) != 0)
        {
            nextMsr |= MsrAp602;
        }

        if ((saved & 0x8) != 0)
        {
            nextMsr |= MsrPr;
        }

        SetMsr(nextMsr);
    }

    private void ExecuteSubfic(uint op)
    {
        uint a = Gpr[Ra(op)];
        uint simm = unchecked((uint)SignExtend16(op));
        uint result = unchecked(simm - a);
        bool carry = simm >= a;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, updateCr0: false, updateCa: true, carry, updateOv: false, overflow: false);
    }

    private void ExecuteAddic(uint op, bool updateCr0)
    {
        uint a = Gpr[Ra(op)];
        uint b = unchecked((uint)SignExtend16(op));
        ulong sum = (ulong)a + b;
        uint result = (uint)sum;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, updateCr0, updateCa: true, sum > 0xFFFF_FFFFu, updateOv: false, overflow: false);
    }

    private void ExecuteAdd(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        uint result = unchecked(a + b);
        long signed = (long)(int)a + (int)b;
        bool overflow = signed < int.MinValue || signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: false, carry: false, oe, overflow);
    }

    private void ExecuteAddc(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        ulong sum = (ulong)a + b;
        uint result = (uint)sum;
        long signed = (long)(int)a + (int)b;
        bool overflow = signed < int.MinValue || signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteAdde(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        uint carryIn = Carry ? 1u : 0u;
        ulong sum = (ulong)a + b + carryIn;
        uint result = (uint)sum;
        long signed = (long)(int)a + (int)b + carryIn;
        bool overflow = signed < int.MinValue || signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteAddze(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint carryIn = Carry ? 1u : 0u;
        ulong sum = (ulong)a + carryIn;
        uint result = (uint)sum;
        long signed = (int)a + carryIn;
        bool overflow = signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteAddme(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint carryIn = Carry ? 1u : 0u;
        ulong sum = (ulong)a + 0xFFFF_FFFFu + carryIn;
        uint result = (uint)sum;
        long signed = (int)a - 1L + carryIn;
        bool overflow = signed < int.MinValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteSubf(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        uint result = unchecked(b - a);
        long signed = (long)(int)b - (int)a;
        bool overflow = signed < int.MinValue || signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: false, carry: false, oe, overflow);
    }

    private void ExecuteSubfc(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        ulong diff = b + (ulong)~a + 1u;
        uint result = (uint)diff;
        long signed = (long)(int)b + unchecked((int)~a) + 1L;
        bool overflow = signed < int.MinValue || signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, b >= a, oe, overflow);
    }

    private void ExecuteSubfe(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        uint carryIn = Carry ? 1u : 0u;
        ulong sum = b + (ulong)~a + carryIn;
        uint result = (uint)sum;
        long signed = (long)(int)b + unchecked((int)~a) + carryIn;
        bool overflow = signed < int.MinValue || signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteSubfze(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint carryIn = Carry ? 1u : 0u;
        ulong sum = (ulong)~a + carryIn;
        uint result = (uint)sum;
        long signed = (int)~a + carryIn;
        bool overflow = signed > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteSubfme(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint carryIn = Carry ? 1u : 0u;
        ulong sum = ~a + (ulong)0xFFFF_FFFFu + carryIn;
        uint result = (uint)sum;
        long signed = (int)~a - 1L + carryIn;
        bool overflow = signed < int.MinValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: true, sum > 0xFFFF_FFFFu, oe, overflow);
    }

    private void ExecuteNeg(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint result = unchecked(0u - a);
        bool overflow = a == 0x8000_0000u;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: false, carry: false, oe, overflow);
    }

    private void ExecuteMulhw(uint op, bool rc)
    {
        long product = (long)(int)Gpr[Ra(op)] * (int)Gpr[Rb(op)];
        Gpr[Rd(op)] = unchecked((uint)(product >> 32));
        if (rc) SetCr0FromResult(Gpr[Rd(op)]);
    }

    private void ExecuteMulhwu(uint op, bool rc)
    {
        ulong product = (ulong)Gpr[Ra(op)] * Gpr[Rb(op)];
        Gpr[Rd(op)] = unchecked((uint)(product >> 32));
        if (rc) SetCr0FromResult(Gpr[Rd(op)]);
    }

    private void ExecuteMullw(uint op, bool oe, bool rc)
    {
        long product = (long)(int)Gpr[Ra(op)] * (int)Gpr[Rb(op)];
        uint result = unchecked((uint)product);
        bool overflow = product < int.MinValue || product > int.MaxValue;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: false, carry: false, oe, overflow);
    }

    private void ExecuteDivwu(uint op, bool oe, bool rc)
    {
        uint a = Gpr[Ra(op)];
        uint b = Gpr[Rb(op)];
        if (b == 0)
        {
            Gpr[Rd(op)] = 0;
            if (oe)
            {
                _xer |= XerOv | Xerso;
            }

            if (rc)
            {
                SetCrField(0, 2u | SoBit);
            }

            return;
        }

        uint result = a / b;
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: false, carry: false, oe, overflow: false);
    }

    private void ExecuteDivw(uint op, bool oe, bool rc)
    {
        int a = unchecked((int)Gpr[Ra(op)]);
        int b = unchecked((int)Gpr[Rb(op)]);
        if (b == 0 || (a == int.MinValue && b == -1))
        {
            Gpr[Rd(op)] = 0;
            if (oe)
            {
                _xer |= XerOv | Xerso;
            }

            if (rc)
            {
                SetCrField(0, 2u | SoBit);
            }

            return;
        }

        uint result = unchecked((uint)(a / b));
        Gpr[Rd(op)] = result;
        ApplyArithmeticFlags(result, rc, updateCa: false, carry: false, oe, overflow: false);
    }

    private static uint RlwMask(uint mb, uint me)
    {
        return mb <= me
            ? (0xFFFF_FFFFu >> (int)mb) & (0xFFFF_FFFFu << (int)(31 - me))
            : (0xFFFF_FFFFu >> (int)mb) | (0xFFFF_FFFFu << (int)(31 - me));
    }

    private static uint RotateLeft32(uint value, int shift)
    {
        shift &= 31;
        return shift == 0 ? value : (value << shift) | (value >> (32 - shift));
    }

    private void ExecuteRlwimi(uint op)
    {
        int sh = (int)((op >> 11) & 0x1F);
        uint mb = (op >> 6) & 0x1F;
        uint me = (op >> 1) & 0x1F;
        uint mask = RlwMask(mb, me);
        uint rotated = RotateLeft32(Gpr[Rs(op)], sh);
        uint result = (Gpr[Ra(op)] & ~mask) | (rotated & mask);
        Gpr[Ra(op)] = result;
        if ((op & 1) != 0) SetCr0FromResult(result);
    }

    private void ExecuteRlwinm(uint op)
    {
        int sh = (int)((op >> 11) & 0x1F);
        uint mb = (op >> 6) & 0x1F;
        uint me = (op >> 1) & 0x1F;
        uint result = RotateLeft32(Gpr[Rs(op)], sh) & RlwMask(mb, me);
        Gpr[Ra(op)] = result;
        if ((op & 1) != 0) SetCr0FromResult(result);
    }

    private void ExecuteRlwnm(uint op)
    {
        int sh = (int)(Gpr[Rb(op)] & 0x1F);
        uint mb = (op >> 6) & 0x1F;
        uint me = (op >> 1) & 0x1F;
        uint result = RotateLeft32(Gpr[Rs(op)], sh) & RlwMask(mb, me);
        Gpr[Ra(op)] = result;
        if ((op & 1) != 0) SetCr0FromResult(result);
    }

    private void ExecuteSlw(uint op, bool rc)
    {
        uint count = Gpr[Rb(op)] & 0x3F;
        uint result = count > 31 ? 0 : Gpr[Rs(op)] << (int)count;
        Gpr[Ra(op)] = result;
        if (rc) SetCr0FromResult(result);
    }

    private void ExecuteSrw(uint op, bool rc)
    {
        uint count = Gpr[Rb(op)] & 0x3F;
        uint result = count > 31 ? 0 : Gpr[Rs(op)] >> (int)count;
        Gpr[Ra(op)] = result;
        if (rc) SetCr0FromResult(result);
    }

    private void ExecuteSraw(uint op, bool rc)
    {
        uint value = Gpr[Rs(op)];
        uint count = Gpr[Rb(op)] & 0x3F;
        bool negative = (value & 0x8000_0000) != 0;
        if (count > 31)
        {
            SetCarry(negative);
            Gpr[Ra(op)] = negative ? 0xFFFF_FFFFu : 0;
        }
        else if (count == 0)
        {
            SetCarry(false);
            Gpr[Ra(op)] = value;
        }
        else
        {
            uint mask = (1u << (int)count) - 1;
            SetCarry(negative && (value & mask) != 0);
            Gpr[Ra(op)] = unchecked((uint)((int)value >> (int)count));
        }

        if (rc) SetCr0FromResult(Gpr[Ra(op)]);
    }

    private void ExecuteSrawi(uint op, bool rc)
    {
        uint value = Gpr[Rs(op)];
        int count = (int)((op >> 11) & 0x1F);
        bool negative = (value & 0x8000_0000) != 0;
        if (count == 0)
        {
            SetCarry(false);
            Gpr[Ra(op)] = value;
        }
        else
        {
            uint mask = (1u << count) - 1;
            SetCarry(negative && (value & mask) != 0);
            Gpr[Ra(op)] = unchecked((uint)((int)value >> count));
        }

        if (rc) SetCr0FromResult(Gpr[Ra(op)]);
    }

    private void SetCarry(bool value)
    {
        if (value)
        {
            _xer |= XerCa;
        }
        else
        {
            _xer &= ~XerCa;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteBranch(uint op, uint pc)
    {
        bool absolute = (op & 2) != 0;
        bool link = (op & 1) != 0;
        int offset = SignExtend24(op);
        uint target = absolute ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
        if (link) Lr = pc + 4;
        _lastBranchTaken = true;
        _pc = target;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteBranchConditional(uint op, uint pc, bool toLr, bool toCtr)
    {
        int bo = (int)((op >> 21) & 0x1F);
        int bi = (int)((op >> 16) & 0x1F);
        bool link = (op & 1) != 0;
        bool branch = true;

        if ((bo & 0x04) == 0)
        {
            Ctr--;
            if ((bo & 0x02) != 0)
            {
                if (Ctr != 0) branch = false;
            }
            else
            {
                if (Ctr == 0) branch = false;
            }
        }

        if ((bo & 0x10) == 0)
        {
            bool bit = (Cr & (0x8000_0000u >> bi)) != 0;
            bool wantTrue = (bo & 0x08) != 0;
            if (bit != wantTrue) branch = false;
        }

        uint oldLr = Lr;
        if (link) Lr = pc + 4;
        _lastBranchTaken = branch;
        if (branch)
        {
            if (toLr)
            {
                _pc = oldLr & ~3u;
            }
            else if (toCtr)
            {
                _pc = Ctr & ~3u;
            }
            else
            {
                bool absolute = (op & 2) != 0;
                int offset = SignExtend14(op);
                _pc = absolute ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
            }
        }
    }

    private void ExecuteMfspr(uint op)
    {
        int spr = SprField(op);
        uint value;
        switch ((uint)spr)
        {
            case SprXer:
                value = _xer;
                break;
            case SprLr:
            case SprCtr:
            case SprSprg0:
            case SprSprg1:
            case SprSprg2:
            case SprSprg3:
            case SprSrr0:
            case SprSrr1:
            case SprDsisr:
            case SprDar:
            case SprSdr1:
            case SprTcr602:
            case SprIbr602:
            case SprEsasrr602:
            case SprSebr602:
            case SprSer602:
            case SprSp602:
            case SprLt602:
            case SprDmiss603:
            case SprDcmp603:
            case SprHash1:
            case SprHash2:
            case SprImiss603:
            case SprIcmp603:
            case SprRpa603:
            case SprHid0:
            case SprHid1:
            case SprIabr:
            case SprHid2:
            case SprDabr:
                value = _spr[spr];
                break;
            case SprPvr:
                value = Pvr602;
                break;
            case SprDec:
                value = Dec;
                break;
            case SprTblRead:
                value = (uint)TimeBase;
                break;
            case SprTbuRead:
                value = (uint)(TimeBase >> 32) & 0x00FF_FFFF;
                break;
            default:
                value = _spr[spr];
                break;
        }

        Gpr[Rd(op)] = value;
    }

    private void ExecuteMftb(uint op)
    {
        int spr = SprField(op);
        Gpr[Rd(op)] = spr == SprTbuRead
            ? (uint)(TimeBase >> 32) & 0x00FF_FFFF
            : (uint)TimeBase;
    }

    private void ExecuteMtspr(uint op)
    {
        int spr = SprField(op);
        uint value = Gpr[Rs(op)];
        uint oldValue = _spr[spr];
        uint uspr = unchecked((uint)spr);
        bool tlbFlush = uspr is SprSdr1 or SprHid0 || (uspr >= SprIbat0U && uspr <= SprDbat0U + 7);
        bool translationChanged = uspr is SprSdr1 or SprHid0 || (uspr >= SprIbat0U && uspr <= SprDbat0U + 7);

        switch ((uint)spr)
        {
            case SprXer:
                _xer = value;
                break;
            case SprPvr:
                return;
            case SprHid1:
            case SprDmiss603:
            case SprDcmp603:
            case SprHash1:
            case SprHash2:
            case SprImiss603:
            case SprIcmp603:
                return;
            case SprTblWrite:
                TimeBase = (TimeBase & 0xFFFF_FFFF_0000_0000ul) | value;
                break;
            case SprTbuWrite:
                TimeBase = (TimeBase & 0x0000_0000_FFFF_FFFFul) | ((ulong)value << 32);
                break;
            case SprDec:
                Dec = value;
                break;
            default:
                _spr[spr] = value;
                break;
        }

        if (tlbFlush && oldValue != value)
        {
            FlushVtlbDynamic();
        }

        if (translationChanged)
        {
            UpdateTranslationSignature();
        }
    }

    private void ExecuteMtcrf(uint op)
    {
        uint crm = (op >> 12) & 0xFF;
        uint value = Gpr[Rs(op)];
        for (int field = 0; field < 8; field++)
        {
            if ((crm & (0x80u >> field)) != 0)
            {
                SetCrField(field, (value >> (28 - (4 * field))) & 0xF);
            }
        }
    }

    private void ExecuteMtsr(int segment, uint value)
    {
        int index = segment & 0xF;
        uint oldValue = _sr[index];
        if (oldValue != value)
        {
            _sr[index] = value;
            FlushVtlbDynamic();
            if (((oldValue ^ value) & 0x80FF_FFFFu) != 0)
            {
                BumpTranslationGeneration();
            }
            else
            {
                UpdateTranslationSignature();
            }
        }
    }

    private void ExecuteDcbz(uint op)
    {
        uint address = unchecked(GprRa(op) + Gpr[Rb(op)]) & ~31u;
        for (int offset = 0; offset < 32; offset += 8)
        {
            WriteUInt64Data(address + (uint)offset, 0);
        }
    }

    private void ExecuteLoadByte(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        uint value = ReadByteData(address);
        if (update) Gpr[Ra(op)] = address;
        Gpr[Rd(op)] = value;
    }

    private void ExecuteLoadByteIndexed(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)]);
        uint value = ReadByteData(address);
        if (update) Gpr[Ra(op)] = address;
        Gpr[Rd(op)] = value;
    }

    private void ExecuteLoadHalf(uint op, bool update, bool signed)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        uint value = ReadUInt16Data(address);
        if (signed) value = unchecked((uint)(short)value);
        if (update) Gpr[Ra(op)] = address;
        Gpr[Rd(op)] = value;
    }

    private void ExecuteLoadHalfIndexed(uint op, bool update, bool signed)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)]);
        uint value = ReadUInt16Data(address);
        if (signed) value = unchecked((uint)(short)value);
        if (update) Gpr[Ra(op)] = address;
        Gpr[Rd(op)] = value;
    }

    private void ExecuteLoadWord(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        uint value = ReadUInt32Data(address);
        if (update) Gpr[Ra(op)] = address;
        Gpr[Rd(op)] = value;
    }

    private void ExecuteLoadWordIndexed(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)]);
        uint value = ReadUInt32Data(address);
        if (update) Gpr[Ra(op)] = address;
        Gpr[Rd(op)] = value;
    }

    private void ExecuteStoreByte(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        WriteByteData(address, (byte)Gpr[Rs(op)]);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreByteIndexed(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)]);
        WriteByteData(address, (byte)Gpr[Rs(op)]);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreHalf(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        WriteUInt16Data(address, (ushort)Gpr[Rs(op)]);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreHalfIndexed(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)]);
        WriteUInt16Data(address, (ushort)Gpr[Rs(op)]);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreWord(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        WriteUInt32Data(address, Gpr[Rs(op)]);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreWordIndexed(uint op, bool update)
    {
        uint address = unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)]);
        WriteUInt32Data(address, Gpr[Rs(op)]);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteLoadMultiple(uint op)
    {
        uint address = unchecked(GprRa(op) + (uint)SignExtend16(op));
        for (int register = Rd(op); register < 32; register++)
        {
            uint value = ReadUInt32Data(address);
            address += 4;
            if (register != Ra(op))
            {
                Gpr[register] = value;
            }
        }
    }

    private void ExecuteStoreMultiple(uint op)
    {
        uint address = unchecked(GprRa(op) + (uint)SignExtend16(op));
        for (int register = Rs(op); register < 32; register++)
        {
            WriteUInt32Data(address, Gpr[register]);
            address += 4;
        }
    }

    private void ExecuteLwarx(uint op)
    {
        uint address = unchecked(GprRa(op) + Gpr[Rb(op)]);
        Gpr[Rd(op)] = ReadUInt32Data(address);
        _reservationAddress = address;
        _reservationValid = true;
    }

    private void ExecuteStwcx(uint op)
    {
        uint address = unchecked(GprRa(op) + Gpr[Rb(op)]);
        bool store = _reservationValid && _reservationAddress == address;
        if (store)
        {
            WriteUInt32Data(address, Gpr[Rs(op)]);
        }

        _reservationValid = false;
        SetCrField(0, (store ? 2u : 0u) | SoBit);
    }

    private void ExecuteLoadStringWordImmediate(uint op)
    {
        uint address = GprRa(op);
        int count = (int)(((op >> 11) & 0x1F) - 1 & 0x1F) + 1;
        LoadString(address, count, Rd(op));
    }

    private void ExecuteLoadStringWordIndexed(uint op)
    {
        uint address = unchecked(GprRa(op) + Gpr[Rb(op)]);
        int count = (int)(_xer & 0x7F);
        if (count > 0) LoadString(address, count, Rd(op));
    }

    private void LoadString(uint address, int byteCount, int firstRegister)
    {
        int register = firstRegister;
        int remaining = byteCount;
        uint value = 0;
        int shift = 24;
        while (remaining > 0)
        {
            value |= (uint)ReadByteData(address++) << shift;
            shift -= 8;
            remaining--;
            if (shift < 0)
            {
                Gpr[register] = value;
                register = (register + 1) & 31;
                value = 0;
                shift = 24;
            }
        }

        if (shift != 24)
        {
            Gpr[register] = value;
        }
    }

    private void ExecuteStoreStringWordImmediate(uint op)
    {
        uint address = GprRa(op);
        int count = (int)(((op >> 11) & 0x1F) - 1 & 0x1F) + 1;
        StoreString(address, count, Rs(op));
    }

    private void ExecuteStoreStringWordIndexed(uint op)
    {
        uint address = unchecked(GprRa(op) + Gpr[Rb(op)]);
        int count = (int)(_xer & 0x7F);
        if (count > 0) StoreString(address, count, Rs(op));
    }

    private void StoreString(uint address, int byteCount, int firstRegister)
    {
        int register = firstRegister;
        int remaining = byteCount;
        uint value = Gpr[register];
        int shift = 24;
        while (remaining > 0)
        {
            WriteByteData(address++, (byte)(value >> shift));
            shift -= 8;
            remaining--;
            if (shift < 0)
            {
                register = (register + 1) & 31;
                value = Gpr[register];
                shift = 24;
            }
        }
    }

    private void UpdateSchedulerOffsetForBusAccess()
    {
        _scheduler?.SetExecutionTime(_cycles);
    }

    private byte ReadByteData(uint effectiveAddress)
    {
        uint physical = TranslateDataAddress(effectiveAddress, isWrite: false);
        if (TryGetMainRamSpan(physical, sizeof(byte), out ReadOnlySpan<byte> span))
        {
            return span[0];
        }

        UpdateSchedulerOffsetForBusAccess();
        return _bus.ReadByte(physical);
    }

    private ushort ReadUInt16Data(uint effectiveAddress)
    {
        if ((effectiveAddress & 1) == 0)
        {
            uint physical = TranslateDataAddress(effectiveAddress, isWrite: false);
            if (TryGetMainRamSpan(physical, sizeof(ushort), out ReadOnlySpan<byte> span))
            {
                return System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(span);
            }

            UpdateSchedulerOffsetForBusAccess();
            return _bus.ReadUInt16(physical);
        }

        return (ushort)((ReadByteData(effectiveAddress) << 8) | ReadByteData(effectiveAddress + 1));
    }

    private uint ReadUInt32Data(uint effectiveAddress)
    {
        if ((effectiveAddress & 3) == 0)
        {
            uint physical = TranslateDataAddress(effectiveAddress, isWrite: false);
            if (TryGetMainRamSpan(physical, sizeof(uint), out ReadOnlySpan<byte> span))
            {
                return System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(span);
            }

            UpdateSchedulerOffsetForBusAccess();
            return _bus.ReadUInt32(physical);
        }

        return ((uint)ReadByteData(effectiveAddress) << 24)
            | ((uint)ReadByteData(effectiveAddress + 1) << 16)
            | ((uint)ReadByteData(effectiveAddress + 2) << 8)
            | ReadByteData(effectiveAddress + 3);
    }

    private ulong ReadUInt64Data(uint effectiveAddress)
    {
        if ((effectiveAddress & 7) == 0)
        {
            uint physical = TranslateDataAddress(effectiveAddress, isWrite: false);
            if (TryGetMainRamSpan(physical, sizeof(ulong), out ReadOnlySpan<byte> span))
            {
                return System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(span);
            }

            UpdateSchedulerOffsetForBusAccess();
            return _bus.ReadUInt64(physical);
        }

        return ((ulong)ReadByteData(effectiveAddress) << 56)
            | ((ulong)ReadByteData(effectiveAddress + 1) << 48)
            | ((ulong)ReadByteData(effectiveAddress + 2) << 40)
            | ((ulong)ReadByteData(effectiveAddress + 3) << 32)
            | ((ulong)ReadByteData(effectiveAddress + 4) << 24)
            | ((ulong)ReadByteData(effectiveAddress + 5) << 16)
            | ((ulong)ReadByteData(effectiveAddress + 6) << 8)
            | ReadByteData(effectiveAddress + 7);
    }

    private void WriteByteData(uint effectiveAddress, byte value)
    {
        uint physical = TranslateDataAddress(effectiveAddress, isWrite: true);
        if (_bus is M2Bus fastBus
            && !fastBus.HasAccessObserver
            && TryGetMainRamSpanWritable(physical, sizeof(byte), out Span<byte> span))
        {
            fastBus.NotifyCodeWrite(physical, sizeof(byte));
            span[0] = value;
            return;
        }

        UpdateSchedulerOffsetForBusAccess();
        _bus.WriteByte(physical, value);
    }

    private void WriteUInt16Data(uint effectiveAddress, ushort value)
    {
        if ((effectiveAddress & 1) == 0)
        {
            uint physical = TranslateDataAddress(effectiveAddress, isWrite: true);
            if (_bus is M2Bus fastBus
                && !fastBus.HasAccessObserver
                && TryGetMainRamSpanWritable(physical, sizeof(ushort), out Span<byte> span))
            {
                fastBus.NotifyCodeWrite(physical, sizeof(ushort));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(span, value);
                return;
            }

            UpdateSchedulerOffsetForBusAccess();
            _bus.WriteUInt16(physical, value);
            return;
        }

        WriteByteData(effectiveAddress, (byte)(value >> 8));
        WriteByteData(effectiveAddress + 1, (byte)value);
    }

    private void WriteUInt32Data(uint effectiveAddress, uint value)
    {
        if ((effectiveAddress & 3) == 0)
        {
            uint physical = TranslateDataAddress(effectiveAddress, isWrite: true);
            if (_bus is M2Bus fastBus
                && !fastBus.HasAccessObserver
                && TryGetMainRamSpanWritable(physical, sizeof(uint), out Span<byte> span))
            {
                fastBus.NotifyCodeWrite(physical, sizeof(uint));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(span, value);
                return;
            }

            UpdateSchedulerOffsetForBusAccess();
            _bus.WriteUInt32(physical, value);
            return;
        }

        WriteByteData(effectiveAddress, (byte)(value >> 24));
        WriteByteData(effectiveAddress + 1, (byte)(value >> 16));
        WriteByteData(effectiveAddress + 2, (byte)(value >> 8));
        WriteByteData(effectiveAddress + 3, (byte)value);
    }

    private void WriteUInt64Data(uint effectiveAddress, ulong value)
    {
        if ((effectiveAddress & 7) == 0)
        {
            uint physical = TranslateDataAddress(effectiveAddress, isWrite: true);
            if (_bus is M2Bus fastBus
                && !fastBus.HasAccessObserver
                && TryGetMainRamSpanWritable(physical, sizeof(ulong), out Span<byte> span))
            {
                fastBus.NotifyCodeWrite(physical, sizeof(ulong));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(span, value);
                return;
            }

            UpdateSchedulerOffsetForBusAccess();
            _bus.WriteUInt64(physical, value);
            return;
        }

        for (int i = 0; i < 8; i++)
        {
            WriteByteData(effectiveAddress + (uint)i, (byte)(value >> (56 - (8 * i))));
        }
    }
}
