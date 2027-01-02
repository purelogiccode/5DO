using System;
using System.Runtime.CompilerServices;

namespace FiveDo.M2;

public sealed partial class M2TriangleEngine
{
    private void Execute()
    {
        ResetStatistics();
        while (_state == TeState.Running)
        {
            uint inst = IrpFetch();
            switch (inst & InstMask)
            {
                case InstWriteReg:
                    ExecuteWriteReg(inst);
                    break;
                case InstVtxShort:
                    ExecuteVertexShort(inst);
                    break;
                case InstVtxLong:
                    if (((inst >> 24) & 0xF) != 0)
                    {
                        IllegalInstruction();
                    }
                    else
                    {
                        throw new NotSupportedException("M2 Triangle Engine long vertex format is unimplemented in MAME.");
                    }

                    break;
                case InstVtxPoint:
                    if (((inst >> 24) & 0xF) != 0)
                    {
                        IllegalInstruction();
                    }
                    else
                    {
                        throw new NotSupportedException("M2 Triangle Engine point vertex format is unimplemented in MAME.");
                    }

                    break;
                default:
                    IllegalInstruction();
                    break;
            }

            if (_gc[GcIrp] == _gc[GcIwp])
            {
                _state = (_gc[GcMasterMode] & TeiCntlStpl) != 0 ? TeState.Stopped : TeState.Paused;
                SetInterrupt(IntStatListEnd);
            }
            else if ((_gc[GcMasterMode] & (TeiCntlStpi | TeiCntlStep)) != 0)
            {
                _state = TeState.Stopped;
            }
        }

        uint totalCycles = unchecked(
            (_statTrianglesProcessed * 100u)
            + _statTexelReads
            + _statPixelLoads
            + _statPixelStores
            + (_statTexelBytes / 4u)
            + _statZBufferLoads
            + _statZBufferStores);
        _doneTimer.Schedule(totalCycles);
    }

    private void ExecuteWriteReg(uint inst)
    {
        uint offs = inst & 0xFFFF;
        int count = (int)((inst >> 16) & 0xFF);
        while (count-- >= 0)
        {
            WriteRegisterWord(offs >> 2, IrpFetch());
            offs += 4;
            if (_state != TeState.Running)
            {
                break;
            }
        }
    }

    private void ExecuteVertexShort(uint inst)
    {
        int count = (int)(inst & 0xFFFF);
        uint flags = inst & 0x001F_0000;
        uint version = (inst >> 24) & 0xF;
        if (version != 0)
        {
            IllegalInstruction();
            return;
        }

        while (count-- >= 0)
        {
            SeVertex vertex = default;
            vertex.X = IrpFetchFloat();
            vertex.Y = IrpFetchFloat();
            if ((flags & VtxFlagShad) != 0)
            {
                vertex.R = IrpFetchFloat();
                vertex.G = IrpFetchFloat();
                vertex.B = IrpFetchFloat();
                vertex.A = IrpFetchFloat();
            }

            if ((flags & VtxFlagPrsp) != 0)
            {
                vertex.W = IrpFetchFloat();
            }

            if ((flags & VtxFlagText) != 0)
            {
                vertex.Uw = IrpFetchFloat();
                vertex.Vw = IrpFetchFloat();
            }

            AddVertex(vertex, flags);
            flags &= ~VtxFlagNew;
        }
    }

    private void IllegalInstruction()
    {
        SetInterrupt(IntStatUnimplementedInstr);
        _state = TeState.Stopped;
    }

    private uint IrpFetch()
    {
        uint data = ReadBus32(_gc[GcIrp]);
        _gc[GcIrp] = unchecked(_gc[GcIrp] + 4u);
        return data;
    }

    private float IrpFetchFloat()
    {
        uint data = ReadBus32(_gc[GcIrp]);
        _gc[GcIrp] = unchecked(_gc[GcIrp] + 4u);
        return BitConverter.UInt32BitsToSingle(data);
    }

    private void AddVertex(SeVertex vertex, uint flags)
    {
        uint tsort;
        uint vcnt;
        if ((flags & VtxFlagNew) != 0)
        {
            tsort = 0;
            vcnt = 0;
        }
        else
        {
            tsort = _se[SeVertexState] & VtxStateTsortMask;
            vcnt = (_se[SeVertexState] & VtxStateVcntMask) >> VtxStateVcntShift;
        }

        if (vcnt < 3)
        {
            WriteSeVertex((int)vcnt, vertex);
            vcnt++;
            if (vcnt == 3)
            {
                tsort = VtxStateTsortOmn;
            }
        }
        else if ((flags & VtxFlagRm) != 0)
        {
            switch (tsort)
            {
                case VtxStateTsortOmn:
                    WriteSeVertex(1, vertex);
                    tsort = VtxStateTsortOnm;
                    break;
                case VtxStateTsortMno:
                    WriteSeVertex(0, vertex);
                    tsort = VtxStateTsortNmo;
                    break;
                case VtxStateTsortOnm:
                    WriteSeVertex(2, vertex);
                    tsort = VtxStateTsortOmn;
                    break;
                case VtxStateTsortNom:
                    WriteSeVertex(2, vertex);
                    tsort = VtxStateTsortMon;
                    break;
                case VtxStateTsortMon:
                    WriteSeVertex(0, vertex);
                    tsort = VtxStateTsortNom;
                    break;
                case VtxStateTsortNmo:
                    WriteSeVertex(1, vertex);
                    tsort = VtxStateTsortMno;
                    break;
            }
        }
        else
        {
            switch (tsort)
            {
                case VtxStateTsortOmn:
                    WriteSeVertex(0, vertex);
                    tsort = VtxStateTsortNom;
                    break;
                case VtxStateTsortMno:
                    WriteSeVertex(2, vertex);
                    tsort = VtxStateTsortOmn;
                    break;
                case VtxStateTsortOnm:
                    WriteSeVertex(0, vertex);
                    tsort = VtxStateTsortNmo;
                    break;
                case VtxStateTsortNom:
                    WriteSeVertex(1, vertex);
                    tsort = VtxStateTsortMno;
                    break;
                case VtxStateTsortMon:
                    WriteSeVertex(1, vertex);
                    tsort = VtxStateTsortOnm;
                    break;
                case VtxStateTsortNmo:
                    WriteSeVertex(2, vertex);
                    tsort = VtxStateTsortMon;
                    break;
            }
        }

        _se[SeVertexState] = (vcnt << VtxStateVcntShift) | tsort;
        if (vcnt == 3)
        {
            SetupTriangle(flags);
        }
    }

    private void WriteSeVertex(int slot, SeVertex vertex)
    {
        int baseIndex = slot * 17;
        _se[baseIndex + 0] = BitConverter.SingleToUInt32Bits(vertex.X);
        _se[baseIndex + 1] = BitConverter.SingleToUInt32Bits(vertex.Y);
        _se[baseIndex + 2] = BitConverter.SingleToUInt32Bits(vertex.R);
        _se[baseIndex + 3] = BitConverter.SingleToUInt32Bits(vertex.G);
        _se[baseIndex + 4] = BitConverter.SingleToUInt32Bits(vertex.B);
        _se[baseIndex + 5] = BitConverter.SingleToUInt32Bits(vertex.A);
        _se[baseIndex + 6] = BitConverter.SingleToUInt32Bits(vertex.W);
        _se[baseIndex + 7] = BitConverter.SingleToUInt32Bits(vertex.Uw);
        _se[baseIndex + 8] = BitConverter.SingleToUInt32Bits(vertex.Vw);
        for (int i = 9; i < 17; i++)
        {
            _se[baseIndex + i] = 0;
        }
    }

    private SeVertex ReadSeVertex(int slot)
    {
        int baseIndex = slot * 17;
        return new SeVertex
        {
            X = BitConverter.UInt32BitsToSingle(_se[baseIndex + 0]),
            Y = BitConverter.UInt32BitsToSingle(_se[baseIndex + 1]),
            R = BitConverter.UInt32BitsToSingle(_se[baseIndex + 2]),
            G = BitConverter.UInt32BitsToSingle(_se[baseIndex + 3]),
            B = BitConverter.UInt32BitsToSingle(_se[baseIndex + 4]),
            A = BitConverter.UInt32BitsToSingle(_se[baseIndex + 5]),
            W = BitConverter.UInt32BitsToSingle(_se[baseIndex + 6]),
            Uw = BitConverter.UInt32BitsToSingle(_se[baseIndex + 7]),
            Vw = BitConverter.UInt32BitsToSingle(_se[baseIndex + 8]),
        };
    }

    private void SetupTriangle(uint flags)
    {
        SeVertex va = ReadSeVertex(0);
        SeVertex vb = ReadSeVertex(1);
        SeVertex vc = ReadSeVertex(2);

        va.X = IntTrunc(va.X);
        vb.X = IntTrunc(vb.X);
        vc.X = IntTrunc(vc.X);
        va.Y = IntTrunc(va.Y);
        vb.Y = IntTrunc(vb.Y);
        vc.Y = IntTrunc(vc.Y);

        if ((flags & VtxFlagShad) != 0)
        {
            va.R = IntTrunc(va.R * 255.0f);
            va.G = IntTrunc(va.G * 255.0f);
            va.B = IntTrunc(va.B * 255.0f);
            va.A = IntTrunc(va.A * 255.0f);
            vb.R = IntTrunc(vb.R * 255.0f);
            vb.G = IntTrunc(vb.G * 255.0f);
            vb.B = IntTrunc(vb.B * 255.0f);
            vb.A = IntTrunc(vb.A * 255.0f);
            vc.R = IntTrunc(vc.R * 255.0f);
            vc.G = IntTrunc(vc.G * 255.0f);
            vc.B = IntTrunc(vc.B * 255.0f);
            vc.A = IntTrunc(vc.A * 255.0f);
        }

        uint sortCode = 0;
        if ((va.Y - vb.Y) < 0.0f)
        {
            sortCode |= 4;
        }

        if ((vb.Y - vc.Y) < 0.0f)
        {
            sortCode |= 2;
        }

        if ((vc.Y - va.Y) < 0.0f)
        {
            sortCode |= 1;
        }

        SeVertex v1;
        SeVertex v2;
        SeVertex v3;
        switch (sortCode)
        {
            case 1:
                v1 = vc;
                v2 = vb;
                v3 = va;
                break;
            case 2:
                v1 = vb;
                v2 = va;
                v3 = vc;
                break;
            case 3:
                v1 = vb;
                v2 = vc;
                v3 = va;
                break;
            case 4:
                v1 = va;
                v2 = vc;
                v3 = vb;
                break;
            case 5:
                v1 = vc;
                v2 = va;
                v3 = vb;
                break;
            case 6:
                v1 = va;
                v2 = vb;
                v3 = vc;
                break;
            default:
                return;
        }

        uint wrange = 0;
        if ((flags & VtxFlagPrsp) != 0)
        {
            const byte Wexp0 = 0x7F - 3;
            const byte Wexp1 = 0x7F - 6;
            const byte Wexp2 = 0x7F - 9;
            byte w1exp = ExtractExp(v1.W);
            byte w2exp = ExtractExp(v2.W);
            byte w3exp = ExtractExp(v3.W);
            if (w1exp >= Wexp0 || w2exp >= Wexp0 || w3exp >= Wexp0)
            {
                wrange = 0;
            }
            else if (w1exp >= Wexp1 || w2exp >= Wexp1 || w3exp >= Wexp1)
            {
                wrange = 1;
            }
            else if (w1exp >= Wexp2 || w2exp >= Wexp2 || w3exp >= Wexp2)
            {
                wrange = 2;
            }
            else
            {
                wrange = 3;
            }
        }

        float x12 = v1.X - v2.X;
        float x23 = v2.X - v3.X;
        float x31 = v3.X - v1.X;
        float y12 = v1.Y - v2.Y;
        float y23 = v2.Y - v3.Y;
        float y31 = v3.Y - v1.Y;
        float aria = (v1.X * y23) + (v2.X * y31) + (v3.X * y12);
        if (aria == 0.0f)
        {
            return;
        }

        float iaria = 1.0f / aria;
        bool scanLr = aria > 0.0f;
        float absY12 = MathF.Abs(y12);
        float absY23 = MathF.Abs(y23);
        float absY31 = MathF.Abs(y31);
        float xslope0 = absY12 > 0.0f ? -x12 / absY12 : 0.0f;
        float xslope1 = absY23 > 0.0f ? -x23 / absY23 : 0.0f;
        float xslopeLong = absY31 > 0.0f ? x31 / absY31 : 0.0f;

        float xstepLong;
        float xstep0;
        float xstep1;
        if (scanLr)
        {
            xstepLong = MathF.Floor(xslopeLong);
            xstep0 = MathF.Ceiling(xslope0);
            xstep1 = MathF.Ceiling(xslope1);
        }
        else
        {
            xstepLong = MathF.Ceiling(xslopeLong);
            xstep0 = MathF.Floor(xslope0);
            xstep1 = MathF.Floor(xslope1);
        }

        float xystep0 = x12 - (xstep0 * y12);
        float xystep1 = x23 - (xstep1 * y23);
        float xystepLong = x31 - (xstepLong * y31);
        float dy0 = -y12;
        float dy1 = -y23;
        float dyLong = -y31;

        var sparams = new SlopeParams
        {
            Y23 = y23,
            Y31 = y31,
            Y12 = y12,
            X23 = x23,
            X31 = x31,
            X12 = x12,
            XStepLong = xstepLong,
            IAria = iaria,
        };

        float rSlope = 0.0f;
        float rDdx = 0.0f;
        float gSlope = 0.0f;
        float gDdx = 0.0f;
        float bSlope = 0.0f;
        float bDdx = 0.0f;
        float aSlope = 0.0f;
        float aDdx = 0.0f;
        float wSlope = 0.0f;
        float wDdx = 0.0f;
        float uwSlope = 0.0f;
        float uwDdx = 0.0f;
        float vwSlope = 0.0f;
        float vwDdx = 0.0f;

        if ((flags & VtxFlagShad) != 0)
        {
            CalculateSlope(sparams, v1.R, v2.R, v3.R, out rSlope, out rDdx);
            CalculateSlope(sparams, v1.G, v2.G, v3.G, out gSlope, out gDdx);
            CalculateSlope(sparams, v1.B, v2.B, v3.B, out bSlope, out bDdx);
            CalculateSlope(sparams, v1.A, v2.A, v3.A, out aSlope, out aDdx);
        }

        if ((flags & VtxFlagText) != 0)
        {
            CalculateSlope(sparams, v1.Uw, v2.Uw, v3.Uw, out uwSlope, out uwDdx);
            CalculateSlope(sparams, v1.Vw, v2.Vw, v3.Vw, out vwSlope, out vwDdx);
        }

        if ((flags & VtxFlagPrsp) != 0)
        {
            CalculateSlope(sparams, v1.W, v2.W, v3.W, out wSlope, out wDdx);
        }

        uint textbits = (uint)TextBits[wrange];
        uint depthbits = unchecked((uint)DepthBits[wrange]);

        _es[EsX1] = FixShift(v1.X, XyBits, XyRshift);
        _es[EsY1] = FixShift(v1.Y, XyBits, XyRshift);
        _es[EsX2] = FixShift(v2.X, XyBits, XyRshift);
        _es[EsY2] = FixShift(v2.Y, XyBits, XyRshift);
        _es[EsY3] = FixShift(v3.Y, XyBits, XyRshift);

        _es[EsXstep0] = FixShift(xstep0, XyBits, XyRshift);
        _es[EsXstep1] = FixShift(xstep1, XyBits, XyRshift);
        _es[EsXstepLong] = FixShift(xstepLong, XyBits, XyRshift);
        _es[EsXystep0] = FixShift(xystep0, XyBits, XyRshift);
        _es[EsXystep1] = FixShift(xystep1, XyBits, XyRshift);
        _es[EsXystepLong] = FixShift(xystepLong, XyBits, XyRshift);
        _es[EsDy0] = FixShift(dy0, XyBits, XyRshift);
        _es[EsDy1] = FixShift(dy1, XyBits, XyRshift);
        _es[EsDyLong] = FixShift(dyLong, XyBits, XyRshift);

        _es[EsR1] = FixShift(v1.R, ColorBits, ColorRshift);
        _es[EsG1] = FixShift(v1.G, ColorBits, ColorRshift);
        _es[EsB1] = FixShift(v1.B, ColorBits, ColorRshift);
        _es[EsA1] = FixShift(v1.A, ColorBits, ColorRshift);
        _es[EsDdxR] = FixShift(rDdx, ColorBits, ColorRshift);
        _es[EsDdxG] = FixShift(gDdx, ColorBits, ColorRshift);
        _es[EsDdxB] = FixShift(bDdx, ColorBits, ColorRshift);
        _es[EsDdxA] = FixShift(aDdx, ColorBits, ColorRshift);
        _es[EsSlopeR] = FixShift(rSlope, ColorBits, ColorRshift);
        _es[EsSlopeG] = FixShift(gSlope, ColorBits, ColorRshift);
        _es[EsSlopeB] = FixShift(bSlope, ColorBits, ColorRshift);
        _es[EsSlopeA] = FixShift(aSlope, ColorBits, ColorRshift);

        _es[EsUw1] = unchecked((uint)ToTeFix(v1.Uw, (int)textbits));
        _es[EsVw1] = unchecked((uint)ToTeFix(v1.Vw, (int)textbits));
        _es[EsW1] = unchecked((uint)ToTeFix(v1.W, (int)depthbits));
        _es[EsDdxUw] = unchecked((uint)ToTeFix(uwDdx, (int)textbits));
        _es[EsDdxVw] = unchecked((uint)ToTeFix(vwDdx, (int)textbits));
        _es[EsDdxW] = unchecked((uint)ToTeFix(wDdx, (int)depthbits));
        _es[EsSlopeUw] = unchecked((uint)ToTeFix(uwSlope, (int)textbits));
        _es[EsSlopeVw] = unchecked((uint)ToTeFix(vwSlope, (int)textbits));
        _es[EsSlopeW] = unchecked((uint)ToTeFix(wSlope, (int)depthbits));
        _es[EsR2L] = !scanLr ? 1u : 0u;

        _statTrianglesProcessed++;
        WalkEdges(wrange);
    }

    private static void CalculateSlope(SlopeParams sp, float q1, float q2, float q3, out float slopeOut, out float ddxOut)
    {
        float detx = (q1 * sp.Y23) + (q2 * sp.Y31) + (q3 * sp.Y12);
        float dety = (q1 * sp.X23) + (q2 * sp.X31) + (q3 * sp.X12);
        float detxy = (sp.XStepLong * detx) - dety;
        slopeOut = detxy * sp.IAria;
        ddxOut = detx * sp.IAria;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkEdges(uint wrange)
    {
        uint[] es = _es;
        uint[] gc = _gc;
        uint esCntl = es[EsCntl];
        bool dspOff = (esCntl & EsCntlDspOff) != 0;
        bool duScan = (esCntl & EsCntlDuscan) != 0;
        bool omitRight = true;
        bool scanLr = es[EsR2L] == 0;
        bool shadeOn = (gc[GcMasterMode] & MasterModeDshade) == 0;
        bool textOn = (esCntl & MasterModeDtext) == 0;
        bool perspectiveOn = (esCntl & EsCntlPerspectiveOff) == 0;
        uint esXystep0 = es[EsXystep0];
        uint esXystep1 = es[EsXystep1];
        uint esXstep0 = es[EsXstep0];
        uint esXstep1 = es[EsXstep1];
        uint esDy0 = es[EsDy0];
        uint esDy1 = es[EsDy1];
        uint esXystepLong = es[EsXystepLong];
        uint esXstepLong = es[EsXstepLong];
        uint esDyLong = es[EsDyLong];
        uint esX1 = es[EsX1];
        uint esX2 = es[EsX2];
        uint esY2 = es[EsY2];
        uint esY3 = es[EsY3];
        uint slopeR = es[EsSlopeR];
        uint slopeG = es[EsSlopeG];
        uint slopeB = es[EsSlopeB];
        uint slopeA = es[EsSlopeA];
        uint slopeUw = es[EsSlopeUw];
        uint slopeVw = es[EsSlopeVw];
        uint slopeW = es[EsSlopeW];
        uint ddxR = es[EsDdxR];
        uint ddxG = es[EsDdxG];
        uint ddxB = es[EsDdxB];
        uint ddxA = es[EsDdxA];
        uint ddxUw = es[EsDdxUw];
        uint ddxVw = es[EsDdxVw];
        uint ddxW = es[EsDdxW];
        int slopeRPlusDdx = unchecked((int)(slopeR + ddxR));
        int slopeGPlusDdx = unchecked((int)(slopeG + ddxG));
        int slopeBPlusDdx = unchecked((int)(slopeB + ddxB));
        int slopeAPlusDdx = unchecked((int)(slopeA + ddxA));
        int slopeUwPlusDdx = unchecked((int)(slopeUw + ddxUw));
        int slopeVwPlusDdx = unchecked((int)(slopeVw + ddxVw));
        int slopeWPlusDdx = unchecked((int)(slopeW + ddxW));
        int slopeRMinusDdx = unchecked((int)(slopeR - ddxR));
        int slopeGMinusDdx = unchecked((int)(slopeG - ddxG));
        int slopeBMinusDdx = unchecked((int)(slopeB - ddxB));
        int slopeAMinusDdx = unchecked((int)(slopeA - ddxA));
        int slopeUwMinusDdx = unchecked((int)(slopeUw - ddxUw));
        int slopeVwMinusDdx = unchecked((int)(slopeVw - ddxVw));
        int slopeWMinusDdx = unchecked((int)(slopeW - ddxW));
        int slopeRStep = unchecked((int)slopeR);
        int slopeGStep = unchecked((int)slopeG);
        int slopeBStep = unchecked((int)slopeB);
        int slopeAStep = unchecked((int)slopeA);
        int slopeUwStep = unchecked((int)slopeUw);
        int slopeVwStep = unchecked((int)slopeVw);
        int slopeWStep = unchecked((int)slopeW);
        uint cfLong = 0;
        uint cfShort = 0;
        uint xystep;
        uint xstep;
        uint dy;
        uint xs;
        uint xe;
        int r;
        int g;
        int b;
        int a;
        int uw;
        int vw;
        int w;

        uint y = es[EsY1];
        if (es[EsY1] == es[EsY2])
        {
            xystep = esXystep1;
            xstep = esXstep1;
            dy = esDy1;
            r = unchecked((int)es[EsR1]);
            g = unchecked((int)es[EsG1]);
            b = unchecked((int)es[EsB1]);
            a = unchecked((int)es[EsA1]);
            uw = unchecked((int)es[EsUw1]);
            vw = unchecked((int)es[EsVw1]);
            w = unchecked((int)es[EsW1]);
            if (scanLr ^ (esX1 < esX2))
            {
                // MAME leaves this RL flat-top case as a commented-out fatal
                // error; the intended edge setup swaps the span endpoints.
                xs = esX2;
                xe = esX1;
            }
            else
            {
                xs = esX1;
                xe = esX2;
            }
        }
        else
        {
            xystep = esXystep0;
            xstep = esXstep0;
            dy = esDy0;
            r = unchecked((int)es[EsR1]);
            g = unchecked((int)es[EsG1]);
            b = unchecked((int)es[EsB1]);
            a = unchecked((int)es[EsA1]);
            uw = unchecked((int)es[EsUw1]);
            vw = unchecked((int)es[EsVw1]);
            w = unchecked((int)es[EsW1]);
            xs = esX1;
            xe = xs;
        }

        EnsureRenderPipelines();

        do
        {
            WalkSpan(
                wrange,
                omitRight,
                y,
                xs,
                xe,
                r,
                g,
                b,
                a,
                unchecked((uint)uw),
                unchecked((uint)vw),
                unchecked((uint)w),
                in _destinationPipeline,
                in _textureSampler,
                in _textureBlendPipeline);
            omitRight = false;
            cfShort = unchecked(cfShort + xystep);
            cfLong = unchecked(cfLong + esXystepLong);
            bool stepBack = false;
            if (scanLr)
            {
                xs = unchecked(xs + esXstepLong);
                xe = unchecked(xe + xstep);
                if (!Inside(scanLr, unchecked((int)cfLong)))
                {
                    stepBack = true;
                    cfLong = unchecked(cfLong + esDyLong);
                    xs = unchecked(xs + XyOneU);
                }

                if (dspOff ? !Inside(scanLr, unchecked((int)cfShort)) : !EdgeInside(scanLr, unchecked((int)cfShort)))
                {
                    cfShort = unchecked(cfShort - dy);
                    xe = unchecked(xe - XyOneU);
                }
            }
            else
            {
                xe = unchecked(xe + xstep);
                xs = unchecked(xs + esXstepLong);
                if (!Inside(scanLr, unchecked((int)cfShort)))
                {
                    cfShort = unchecked(cfShort + dy);
                    xe = unchecked(xe + XyOneU);
                }

                if (dspOff ? !Inside(scanLr, unchecked((int)cfLong)) : !EdgeInside(scanLr, unchecked((int)cfLong)))
                {
                    stepBack = true;
                    cfLong = unchecked(cfLong - esDyLong);
                    xs = unchecked(xs - XyOneU);
                }
            }

            if (shadeOn)
            {
                int dr;
                int dg;
                int db;
                int da;
                if (scanLr)
                {
                    dr = stepBack ? slopeRPlusDdx : slopeRStep;
                    dg = stepBack ? slopeGPlusDdx : slopeGStep;
                    db = stepBack ? slopeBPlusDdx : slopeBStep;
                    da = stepBack ? slopeAPlusDdx : slopeAStep;
                }
                else
                {
                    dr = stepBack ? slopeRMinusDdx : slopeRStep;
                    dg = stepBack ? slopeGMinusDdx : slopeGStep;
                    db = stepBack ? slopeBMinusDdx : slopeBStep;
                    da = stepBack ? slopeAMinusDdx : slopeAStep;
                }

                r = unchecked(r + dr);
                g = unchecked(g + dg);
                b = unchecked(b + db);
                a = unchecked(a + da);
                r = Math.Clamp(r, 0, 0x0007_FFFF);
                g = Math.Clamp(g, 0, 0x0007_FFFF);
                b = Math.Clamp(b, 0, 0x0007_FFFF);
                a = Math.Clamp(a, 0, 0x0007_FFFF);
            }

            if (textOn)
            {
                int duw;
                int dvw;
                if (scanLr)
                {
                    duw = stepBack ? slopeUwPlusDdx : slopeUwStep;
                    dvw = stepBack ? slopeVwPlusDdx : slopeVwStep;
                }
                else
                {
                    duw = stepBack ? slopeUwMinusDdx : slopeUwStep;
                    dvw = stepBack ? slopeVwMinusDdx : slopeVwStep;
                }

                uw = unchecked(uw + duw);
                vw = unchecked(vw + dvw);
                uw = Math.Clamp(uw, 0, 0x007F_FFFF);
                vw = Math.Clamp(vw, 0, 0x007F_FFFF);
            }

            if (perspectiveOn)
            {
                int dw = scanLr
                    ? (stepBack ? slopeWPlusDdx : slopeWStep)
                    : (stepBack ? slopeWMinusDdx : slopeWStep);
                w = unchecked(w + dw);
                w = Math.Clamp(w, 0, 0x007F_FFFF);
            }

            uint nextY = unchecked(y + (duScan ? 0xFFFF_FFFFu : 1u));
            if (nextY == esY2)
            {
                cfShort = 0;
                xystep = esXystep1;
                xstep = esXstep1;
                dy = esDy1;
                xe = esX2;
                if (scanLr)
                {
                    omitRight = true;
                }
            }

            y = nextY;
        }
        while (y != esY3);
    }

    private void EnsureRenderPipelines()
    {
        if (_renderPipelinesValid)
        {
            return;
        }

        bool textureEnabled = (_gc[GcMasterMode] & MasterModeDtext) == 0
            && (_tm[TmTexAddrCntl] & TxtAddrCntlLookupEn) != 0;
        _destinationPipeline = CreateDestinationPipeline();
        _textureSampler = CreateTextureSampler(textureEnabled);
        _textureBlendPipeline = CreateTextureBlendPipeline();
        _renderPipelinesValid = true;
    }

    private static bool Inside(bool lr, int v)
    {
        return lr ? v <= 0 : v >= 0;
    }

    private static bool EdgeInside(bool lr, int v)
    {
        return lr ? v < 0 : v > 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpan(
        uint wrange,
        bool omitRight,
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w,
        in DestinationPipeline destinationPipeline,
        in TextureSampler textureSampler,
        in TextureBlendPipeline textureBlendPipeline)
    {
        uint[] es = _es;
        uint[] gc = _gc;
        bool scanLr = es[EsR2L] == 0;
        bool textureEnabled = textureSampler.Enabled;
        bool shadingEnabled = (gc[GcMasterMode] & MasterModeDshade) == 0;
        bool zEnabled = destinationPipeline.ZEnabled;
        bool perspectiveOff = (es[EsCntl] & EsCntlPerspectiveOff) != 0;
        bool updateW = zEnabled || (textureEnabled && !perspectiveOff);
        int textureShift = 9 + (10 - TextBits[wrange]);
        int depthShift = DepthShift[wrange];
        uint ddxR = es[EsDdxR];
        uint ddxG = es[EsDdxG];
        uint ddxB = es[EsDdxB];
        uint ddxA = es[EsDdxA];
        uint ddxUw = es[EsDdxUw];
        uint ddxVw = es[EsDdxVw];
        uint ddxW = es[EsDdxW];
        int ddxRi = unchecked((int)ddxR);
        int ddxGi = unchecked((int)ddxG);
        int ddxBi = unchecked((int)ddxB);
        int ddxAi = unchecked((int)ddxA);
        int stepR = scanLr ? ddxRi : unchecked(-ddxRi);
        int stepG = scanLr ? ddxGi : unchecked(-ddxGi);
        int stepB = scanLr ? ddxBi : unchecked(-ddxBi);
        int stepA = scanLr ? ddxAi : unchecked(-ddxAi);
        uint stepUw = scanLr ? ddxUw : unchecked(0u - ddxUw);
        uint stepVw = scanLr ? ddxVw : unchecked(0u - ddxVw);
        uint stepW = scanLr ? ddxW : unchecked(0u - ddxW);
        uint stepX = scanLr ? 1u : 0xFFFF_FFFFu;
        xe = scanLr ? unchecked(xe + 1u) : unchecked(xe - 1u);
        if (omitRight)
        {
            if (scanLr)
            {
                xe = unchecked(xe - 1u);
            }
            else
            {
                xs = unchecked(xs - 1u);
                r = unchecked(r - ddxRi);
                g = unchecked(g - ddxGi);
                b = unchecked(b - ddxBi);
                a = unchecked(a - ddxAi);
                uw = unchecked(uw - ddxUw);
                vw = unchecked(vw - ddxVw);
                w = unchecked(w - ddxW);
            }
        }

        if (textureEnabled && shadingEnabled && !zEnabled && perspectiveOff)
        {
            WalkSpanShadedTexturedAffine(
                y,
                xs,
                xe,
                r,
                g,
                b,
                a,
                uw,
                vw,
                stepR,
                stepG,
                stepB,
                stepA,
                stepUw,
                stepVw,
                stepX,
                textureShift,
                in textureSampler,
                in textureBlendPipeline,
                in destinationPipeline);
            return;
        }

        if (textureEnabled && shadingEnabled && zEnabled)
        {
            if (perspectiveOff)
            {
                WalkSpanShadedTexturedAffineZ(
                    y,
                    xs,
                    xe,
                    r,
                    g,
                    b,
                    a,
                    uw,
                    vw,
                    w,
                    stepR,
                    stepG,
                    stepB,
                    stepA,
                    stepUw,
                    stepVw,
                    stepW,
                    stepX,
                    textureShift,
                    depthShift,
                    in textureSampler,
                    in textureBlendPipeline,
                    in destinationPipeline);
            }
            else
            {
                WalkSpanShadedTexturedPerspectiveZ(
                    wrange,
                    y,
                    xs,
                    xe,
                    r,
                    g,
                    b,
                    a,
                    uw,
                    vw,
                    w,
                    stepR,
                    stepG,
                    stepB,
                    stepA,
                    stepUw,
                    stepVw,
                    stepW,
                    stepX,
                    depthShift,
                    in textureSampler,
                    in textureBlendPipeline,
                    in destinationPipeline);
            }

            return;
        }

        if (!textureEnabled && shadingEnabled && !zEnabled)
        {
            WalkSpanShadedSolid(
                y,
                xs,
                xe,
                r,
                g,
                b,
                a,
                stepR,
                stepG,
                stepB,
                stepA,
                stepX,
                in textureBlendPipeline,
                in destinationPipeline);
            return;
        }

        while (xs != xe)
        {
            uint sx = xs;
            uint sy = y;
            uint rt;
            uint gt;
            uint bt;
            uint at;
            uint ssbt;
            uint w16;
            if (zEnabled)
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
            }
            else
            {
                w16 = 0;
            }

            if (textureEnabled)
            {
                uint u;
                uint v;
                if (perspectiveOff)
                {
                    u = uw >> textureShift;
                    v = vw >> textureShift;
                }
                else
                {
                    TexCoordGen(wrange, uw, vw, w, out u, out v);
                }

                GetTextureColor(u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }
            else
            {
                rt = 0;
                gt = 0;
                bt = 0;
                at = 0;
                ssbt = 0;
            }

            uint ri;
            uint gi;
            uint bi;
            uint ai;
            if (shadingEnabled)
            {
                ri = unchecked((uint)(r >> 11));
                gi = unchecked((uint)(g >> 11));
                bi = unchecked((uint)(b >> 11));
                ai = unchecked((uint)(a >> 11));
            }
            else
            {
                ri = 0xFF;
                gi = 0xFF;
                bi = 0xFF;
                ai = 0xFF;
            }

            uint ssbo = ssbt;
            TextureBlend(
                ri,
                gi,
                bi,
                ai,
                rt,
                gt,
                bt,
                at,
                ssbt,
                in textureBlendPipeline,
                out uint ro,
                out uint go,
                out uint bo,
                out uint ao);
            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            DestinationBlend(in destinationPipeline, sx, sy, w16, texout, unchecked((byte)ssbo));

            if (shadingEnabled)
            {
                r = unchecked(r + stepR);
                g = unchecked(g + stepG);
                b = unchecked(b + stepB);
                a = unchecked(a + stepA);
            }

            if (textureEnabled)
            {
                uw = unchecked(uw + stepUw);
                vw = unchecked(vw + stepVw);
            }

            if (updateW)
            {
                w = unchecked(w + stepW);
            }

            xs = unchecked(xs + stepX);

            if (shadingEnabled)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
                a = ClampColor(a);
            }

            if (textureEnabled)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
            }

            if (updateW)
            {
                w = ClampUnsignedAsSigned(w, 0x007F_FFFF);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffine(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        int stepR,
        int stepG,
        int stepB,
        int stepA,
        uint stepUw,
        uint stepVw,
        uint stepX,
        int textureShift,
        in TextureSampler textureSampler,
        in TextureBlendPipeline textureBlendPipeline,
        in DestinationPipeline destinationPipeline)
    {
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        while (xs != xe)
        {
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            GetTextureColor(u, v, in textureSampler, out uint rt, out uint gt, out uint bt, out uint at, out uint ssbt);
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            uint ro;
            uint go;
            uint bo;
            uint ao;
            if (textureBlendPipeline.Mode == 3)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = at;
            }
            else if (textureBlendPipeline.Mode == 1)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = at;
            }
            else
            {
                TextureBlend(
                    ri,
                    gi,
                    bi,
                    ai,
                    rt,
                    gt,
                    bt,
                    at,
                    ssbt,
                    in textureBlendPipeline,
                    out ro,
                    out go,
                    out bo,
                    out ao);
            }

            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            DestinationBlend(in destinationPipeline, xs, y, 0, texout, unchecked((byte)ssbt));
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            a = unchecked(a + stepA);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            xs = unchecked(xs + stepX);
            if (!skipShadeClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
                a = ClampColor(a);
            }

            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffineZ(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w,
        int stepR,
        int stepG,
        int stepB,
        int stepA,
        uint stepUw,
        uint stepVw,
        uint stepW,
        uint stepX,
        int textureShift,
        int depthShift,
        in TextureSampler textureSampler,
        in TextureBlendPipeline textureBlendPipeline,
        in DestinationPipeline destinationPipeline)
    {
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        while (xs != xe)
        {
            uint normalizedW = w >> depthShift;
            uint w16 = (normalizedW >> 7) & 0xFFFF;
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            GetTextureColor(u, v, in textureSampler, out uint rt, out uint gt, out uint bt, out uint at, out uint ssbt);
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            uint ro;
            uint go;
            uint bo;
            uint ao;
            if (textureBlendPipeline.Mode == 3)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = at;
            }
            else if (textureBlendPipeline.Mode == 1)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = at;
            }
            else
            {
                TextureBlend(
                    ri,
                    gi,
                    bi,
                    ai,
                    rt,
                    gt,
                    bt,
                    at,
                    ssbt,
                    in textureBlendPipeline,
                    out ro,
                    out go,
                    out bo,
                    out ao);
            }

            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            DestinationBlend(in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt));
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            a = unchecked(a + stepA);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            w = unchecked(w + stepW);
            xs = unchecked(xs + stepX);
            if (!skipShadeClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
                a = ClampColor(a);
            }

            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
                w = ClampUnsignedAsSigned(w, 0x007F_FFFF);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedSolid(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        int stepR,
        int stepG,
        int stepB,
        int stepA,
        uint stepX,
        in TextureBlendPipeline textureBlendPipeline,
        in DestinationPipeline destinationPipeline)
    {
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        while (xs != xe)
        {
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            uint ro;
            uint go;
            uint bo;
            uint ao;
            if (textureBlendPipeline.Mode == 2)
            {
                ro = ri;
                go = gi;
                bo = bi;
                ao = ai;
            }
            else
            {
                TextureBlend(
                    ri,
                    gi,
                    bi,
                    ai,
                    0,
                    0,
                    0,
                    0,
                    0,
                    in textureBlendPipeline,
                    out ro,
                    out go,
                    out bo,
                    out ao);
            }

            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            DestinationBlend(in destinationPipeline, xs, y, 0, texout, 0);
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            a = unchecked(a + stepA);
            xs = unchecked(xs + stepX);
            if (!skipShadeClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
                a = ClampColor(a);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZ(
        uint wrange,
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w,
        int stepR,
        int stepG,
        int stepB,
        int stepA,
        uint stepUw,
        uint stepVw,
        uint stepW,
        uint stepX,
        int depthShift,
        in TextureSampler textureSampler,
        in TextureBlendPipeline textureBlendPipeline,
        in DestinationPipeline destinationPipeline)
    {
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        while (xs != xe)
        {
            uint normalizedW = w >> depthShift;
            uint w16 = (normalizedW >> 7) & 0xFFFF;
            TexCoordGen(wrange, uw, vw, w, out uint u, out uint v);
            GetTextureColor(u, v, in textureSampler, out uint rt, out uint gt, out uint bt, out uint at, out uint ssbt);
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            uint ro;
            uint go;
            uint bo;
            uint ao;
            if (textureBlendPipeline.Mode == 3)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = at;
            }
            else if (textureBlendPipeline.Mode == 1)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = at;
            }
            else
            {
                TextureBlend(
                    ri,
                    gi,
                    bi,
                    ai,
                    rt,
                    gt,
                    bt,
                    at,
                    ssbt,
                    in textureBlendPipeline,
                    out ro,
                    out go,
                    out bo,
                    out ao);
            }

            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            DestinationBlend(in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt));
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            a = unchecked(a + stepA);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            w = unchecked(w + stepW);
            xs = unchecked(xs + stepX);
            if (!skipShadeClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
                a = ClampColor(a);
            }

            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
                w = ClampUnsignedAsSigned(w, 0x007F_FFFF);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool RangeWithin(int start, int step, int count, int max)
    {
        if (count <= 0)
        {
            return false;
        }

        if (count == 1)
        {
            return start >= 0 && start <= max;
        }

        long end = start + ((long)step * (count - 1));
        long low = Math.Min(start, end);
        long high = Math.Max(start, end);
        return low >= 0 && high <= max;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampColor(int value)
    {
        return value < 0 ? 0 : value > 0x0007_FFFF ? 0x0007_FFFF : value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ClampUnsignedAsSigned(uint value, int max)
    {
        int signed = unchecked((int)value);
        return unchecked((uint)(signed < 0 ? 0 : signed > max ? max : signed));
    }

    private static float IntTrunc(float value)
    {
        return (int)value;
    }

    private static byte ExtractExp(float value)
    {
        return (byte)((BitConverter.SingleToUInt32Bits(value) >> 23) & 0xFF);
    }

    private static int ToTeFix(float f, int bits)
    {
        float format = MathF.Pow(2.0f, bits);
        float tmp1 = format * 2.0f;
        float tmp2 = MathF.Abs(f) % tmp1;
        float tmp3 = tmp2 >= format ? tmp2 : tmp2 + format;
        uint res = BitConverter.SingleToUInt32Bits(tmp3) & 0x007F_FFFFu;
        if (tmp2 >= format || BitConverter.SingleToUInt32Bits(tmp3) == BitConverter.SingleToUInt32Bits(tmp1))
        {
            res |= 0x0080_0000u;
        }

        if (f < 0.0f)
        {
            res = unchecked(0u - res);
        }

        return unchecked((int)res);
    }

    private static uint FixShift(float value, int bits, int shift)
    {
        return unchecked((uint)(ToTeFix(value, bits) >> shift));
    }
}
