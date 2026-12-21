using System;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private const uint FpscrFx = 0x8000_0000;
    private const uint FpscrFex = 0x4000_0000;
    private const uint FpscrVx = 0x2000_0000;
    private const uint FpscrXMask = 0x3E00_0000;
    private const uint FpscrEnableMask = 0x0000_00F8;
    private const uint FprfMask = 0x0001_F000;
    private const uint FprfNegDenorm = 0x0001_8000;
    private const uint FprfPosDenorm = 0x0001_4000;
    private const uint FprfNegZero = 0x0001_2000;
    private const uint FprfQuietNan = 0x0001_1000;
    private const uint FprfNegInf = 0x0000_9000;
    private const uint FprfPosInf = 0x0000_5000;
    private const uint FprfNegNormal = 0x0000_8000;
    private const uint FprfPosNormal = 0x0000_4000;
    private const uint FprfPosZero = 0x0000_2000;

    private void ExecuteLoadFloatSingle(uint op, bool update, bool indexed)
    {
        uint address = indexed
            ? unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)])
            : unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        uint bits = ReadUInt32Data(address);
        if (update) Gpr[Ra(op)] = address;
        Fpr[Rd(op)] = BitConverter.Int32BitsToSingle(unchecked((int)bits));
    }

    private void ExecuteLoadFloatDouble(uint op, bool update, bool indexed)
    {
        uint address = indexed
            ? unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)])
            : unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        ulong bits = ReadUInt64Data(address);
        if (update) Gpr[Ra(op)] = address;
        Fpr[Rd(op)] = BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }

    private void ExecuteStoreFloatSingle(uint op, bool update, bool indexed)
    {
        uint address = indexed
            ? unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)])
            : unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        float value = (float)Fpr[Rs(op)];
        WriteUInt32Data(address, unchecked((uint)BitConverter.SingleToInt32Bits(value)));
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreFloatDouble(uint op, bool update, bool indexed)
    {
        uint address = indexed
            ? unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + Gpr[Rb(op)])
            : unchecked((update ? Gpr[Ra(op)] : GprRa(op)) + (uint)SignExtend16(op));
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(Fpr[Rs(op)]));
        WriteUInt64Data(address, bits);
        if (update) Gpr[Ra(op)] = address;
    }

    private void ExecuteStoreFloatIntegerIndexed(uint op)
    {
        uint address = unchecked(GprRa(op) + Gpr[Rb(op)]);
        uint bits = unchecked((uint)BitConverter.DoubleToInt64Bits(Fpr[Rs(op)]));
        WriteUInt32Data(address, bits);
    }

    private void ExecuteGroup3B(uint op)
    {
        int frt = Rd(op);
        int fra = Ra(op);
        int frb = Rb(op);
        int frc = Rc(op);
        bool rc = (op & 1) != 0;
        uint xo = (op >> 1) & 0x1F;
        double result;
        switch (xo)
        {
            case 0x15: // FADDS
                result = (float)(Fpr[fra] + Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x14: // FSUBS
                result = (float)(Fpr[fra] - Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x19: // FMULS
                result = (float)(Fpr[fra] * Fpr[frc]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x12: // FDIVS
                result = (float)(Fpr[fra] / Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x18: // FRES
                result = 1.0f / (float)Fpr[frb];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1D: // FMADDS
                result = (float)((Fpr[fra] * Fpr[frc]) + Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1C: // FMSUBS
                result = (float)((Fpr[fra] * Fpr[frc]) - Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1F: // FNMADDS
                result = (float)(-((Fpr[fra] * Fpr[frc]) + Fpr[frb]));
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1E: // FNMSUBS
                result = (float)(Fpr[frb] - (Fpr[fra] * Fpr[frc]));
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            default:
                throw ProgramException(0);
        }
    }

    private void ExecuteGroup3F(uint op)
    {
        uint opswitch = (op >> 1) & 0x3FF;
        if ((opswitch & 0x10) != 0)
        {
            ExecuteGroup3FAForm(op, opswitch & 0x1F);
            return;
        }

        int frt = Rd(op);
        int frb = Rb(op);
        bool rc = (op & 1) != 0;
        switch (opswitch)
        {
            case 0x000: // FCMPU
                ExecuteFpCompare(op, ordered: false);
                return;
            case 0x020: // FCMPO
                ExecuteFpCompare(op, ordered: true);
                return;
            case 0x00C: // FRSP
                Fpr[frt] = (float)Fpr[frb];
                UpdateFpscrResult(Fpr[frt], rc);
                return;
            case 0x00E: // FCTIW
                ExecuteFctiw(op, truncate: false);
                return;
            case 0x00F: // FCTIWZ
                ExecuteFctiw(op, truncate: true);
                return;
            case 0x028: // FNEG
                Fpr[frt] = -Fpr[frb];
                return;
            case 0x048: // FMR
                Fpr[frt] = Fpr[frb];
                return;
            case 0x088: // FNABS
                Fpr[frt] = -Math.Abs(Fpr[frb]);
                return;
            case 0x108: // FABS
                Fpr[frt] = Math.Abs(Fpr[frb]);
                return;
            case 0x046: // MTFSB0
                _fpscr &= ~(0x8000_0000u >> Crbd(op));
                return;
            case 0x026: // MTFSB1
                _fpscr |= 0x8000_0000u >> Crbd(op);
                return;
            case 0x040: // MCRFS
                ExecuteMcrfs(op);
                return;
            case 0x247: // MFFS
                Fpr[frt] = BitConverter.Int64BitsToDouble(_fpscr);
                return;
            case 0x2C7: // MTFSF
                ExecuteMtfsf(op);
                return;
            case 0x086: // MTFSFI
                ExecuteMtfsfi(op);
                return;
            default:
                throw ProgramException(0);
        }
    }

    private void ExecuteGroup3FAForm(uint op, uint xo)
    {
        int frt = Rd(op);
        int fra = Ra(op);
        int frb = Rb(op);
        int frc = Rc(op);
        bool rc = (op & 1) != 0;
        double result;
        switch (xo)
        {
            case 0x15: // FADD
                result = Fpr[fra] + Fpr[frb];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x14: // FSUB
                result = Fpr[fra] - Fpr[frb];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x19: // FMUL
                result = Fpr[fra] * Fpr[frc];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x12: // FDIV
                result = Fpr[fra] / Fpr[frb];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1A: // FRSQRTE
                result = 1.0 / Math.Sqrt(Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x17: // FSEL
                Fpr[frt] = Fpr[fra] >= 0.0 ? Fpr[frc] : Fpr[frb];
                return;
            case 0x1D: // FMADD
                result = (Fpr[fra] * Fpr[frc]) + Fpr[frb];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1F: // FNMADD
                result = -((Fpr[fra] * Fpr[frc]) + Fpr[frb]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1C: // FMSUB
                result = (Fpr[fra] * Fpr[frc]) - Fpr[frb];
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            case 0x1E: // FNMSUB
                result = Fpr[frb] - (Fpr[fra] * Fpr[frc]);
                Fpr[frt] = result;
                UpdateFpscrResult(result, rc);
                return;
            default:
                throw ProgramException(0);
        }
    }

    private void ExecuteFpCompare(uint op, bool ordered)
    {
        double a = Fpr[Ra(op)];
        double b = Fpr[Rb(op)];
        uint field;
        if (double.IsNaN(a) || double.IsNaN(b))
        {
            field = 1;
            if (ordered)
            {
                _fpscr |= 0x0008_0000; // VXVC
            }
        }
        else if (a < b)
        {
            field = 8;
        }
        else if (a > b)
        {
            field = 4;
        }
        else
        {
            field = 2;
        }

        SetCrField(Crfd(op), field);
        _fpscr = (_fpscr & ~0x0000_F000u) | ((field & 0xFu) << 12);
        FinishFpscr();
    }

    private void ExecuteFctiw(uint op, bool truncate)
    {
        double value = Fpr[Rb(op)];
        int result;
        if (double.IsNaN(value) || double.IsInfinity(value) || value >= 2147483648.0 || value < -2147483648.0)
        {
            result = int.MinValue;
            _fpscr |= 0x0000_0100; // VXCVI
        }
        else
        {
            int mode = truncate ? 1 : (int)(_fpscr & 3);
            double rounded = mode switch
            {
                1 => Math.Truncate(value),
                2 => Math.Ceiling(value),
                3 => Math.Floor(value),
                _ => Math.Round(value, MidpointRounding.ToEven),
            };
            result = (int)rounded;
        }

        Fpr[Rd(op)] = BitConverter.Int64BitsToDouble(unchecked((uint)result));
        FinishFpscr();
    }

    private void ExecuteMcrfs(uint op)
    {
        int field = Crfs(op);
        int shift = ((field - 7) & 7) * 4;
        uint value = (_fpscr >> shift) & 0xF;
        SetCrField(Crfd(op), value);
        _fpscr &= ~(0xF000_0000u >> (field * 4));
    }

    private void ExecuteMtfsf(uint op)
    {
        uint value = unchecked((uint)BitConverter.DoubleToInt64Bits(Fpr[Rb(op)]));
        uint mask = 0;
        uint fm = (op >> 17) & 0xFF;
        for (int field = 0; field < 8; field++)
        {
            if ((fm & (0x80u >> field)) != 0)
            {
                mask |= 0xF000_0000u >> (field * 4);
            }
        }

        _fpscr = (_fpscr & ~mask) | (value & mask);
    }

    private void ExecuteMtfsfi(uint op)
    {
        int field = Crfd(op);
        uint mask = 0xF000_0000u >> (field * 4);
        uint value = ((op >> 12) & 0xFu) << (28 - (field * 4));
        _fpscr = (_fpscr & ~mask) | (value & mask);
    }

    private void UpdateFpscrResult(double result, bool rc)
    {
        uint fprf;
        if (double.IsNaN(result))
        {
            fprf = FprfQuietNan;
            _fpscr |= 0x0100_0000; // VXSNAN approximation for arithmetic NaN
        }
        else if (double.IsPositiveInfinity(result))
        {
            fprf = FprfPosInf;
        }
        else if (double.IsNegativeInfinity(result))
        {
            fprf = FprfNegInf;
        }
        else if (result == 0.0)
        {
            fprf = double.IsNegative(result) ? FprfNegZero : FprfPosZero;
        }
        else
        {
            ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(result));
            bool negative = (bits & 0x8000_0000_0000_0000ul) != 0;
            ulong magnitude = bits & 0x7FFF_FFFF_FFFF_FFFFul;
            if (magnitude < 0x0010_0000_0000_0000ul)
            {
                fprf = negative ? FprfNegDenorm : FprfPosDenorm;
            }
            else
            {
                fprf = negative ? FprfNegNormal : FprfPosNormal;
            }
        }

        _fpscr = (_fpscr & ~FprfMask) | fprf;
        FinishFpscr();
        if (rc)
        {
            SetCrField(1, (_fpscr >> 28) & 0xF);
        }
    }

    private void FinishFpscr()
    {
        uint exceptions = _fpscr & FpscrXMask;
        if (exceptions != 0)
        {
            _fpscr |= FpscrFx;
        }

        if ((_fpscr & 0x01F8_0700) != 0)
        {
            _fpscr |= FpscrVx;
        }

        if ((_fpscr & FpscrEnableMask) != 0)
        {
            uint enabled = _fpscr & FpscrEnableMask;
            enabled <<= 22;
            if ((enabled & _fpscr & FpscrXMask) != 0)
            {
                _fpscr |= FpscrFex;
            }
        }
    }
}
