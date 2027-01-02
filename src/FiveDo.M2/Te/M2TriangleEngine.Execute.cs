using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace FiveDo.M2;

public sealed partial class M2TriangleEngine
{
    private SpanContext _spanContext;

    private struct SpanContext
    {
        public bool TextureEnabled;
        public bool ShadingEnabled;
        public bool ZEnabled;
        public bool PerspectiveOff;
        public bool UpdateW;
        public int TextureShift;
        public int DepthShiftValue;
        public uint Wrange;
        public int StepR;
        public int StepG;
        public int StepB;
        public int StepA;
        public uint StepUw;
        public uint StepVw;
        public uint StepW;
        public uint StepX;
        public bool PointSimple;
        public bool BilinearSimple;
        public byte BlendMode;
        public byte FastDest;
        public byte Kind;
    }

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
        EnsureRenderPipelines();
        InitializeSpanContext(wrange);
        switch (_spanContext.FastDest)
        {
            case 0:
                WalkEdgesCore<DestinationBlendWriter0>();
                break;
            case 1:
                WalkEdgesCore<DestinationBlendWriter1>();
                break;
            case 3:
                WalkEdgesCore<DestinationBlendWriter3>();
                break;
            case 4:
                WalkEdgesCore<DestinationBlendWriter4>();
                break;
            case 5:
                WalkEdgesCore<DestinationBlendWriter5>();
                break;
            default:
                WalkEdgesCore<DestinationBlendWriterGeneral>();
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkEdgesCore<TWriter>()
        where TWriter : struct, IDestinationBlendWriter
    {
        uint[] es = _es;
        uint[] gc = _gc;
        uint esCntl = es[EsCntl];
        bool dspOff = (esCntl & EsCntlDspOff) != 0;
        bool duScan = (esCntl & EsCntlDuscan) != 0;
        bool omitRight = true;
        bool scanLr = es[EsR2L] == 0;
        bool shadeOn = (gc[GcMasterMode] & MasterModeDshade) == 0;
        bool textOn = (gc[GcMasterMode] & MasterModeDtext) == 0;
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

        byte kind = _spanContext.Kind;
        uint yStep = duScan ? 0xFFFF_FFFFu : 1u;
        int altR = unchecked((scanLr ? slopeRPlusDdx : slopeRMinusDdx) - slopeRStep);
        int altG = unchecked((scanLr ? slopeGPlusDdx : slopeGMinusDdx) - slopeGStep);
        int altB = unchecked((scanLr ? slopeBPlusDdx : slopeBMinusDdx) - slopeBStep);
        int altA = unchecked((scanLr ? slopeAPlusDdx : slopeAMinusDdx) - slopeAStep);
        int altUw = unchecked((scanLr ? slopeUwPlusDdx : slopeUwMinusDdx) - slopeUwStep);
        int altVw = unchecked((scanLr ? slopeVwPlusDdx : slopeVwMinusDdx) - slopeVwStep);
        int altW = unchecked((scanLr ? slopeWPlusDdx : slopeWMinusDdx) - slopeWStep);

        do
        {
            uint spanXs = xs;
            uint spanXe = scanLr ? unchecked(xe + 1u) : unchecked(xe - 1u);
            int spanR = r;
            int spanG = g;
            int spanB = b;
            int spanA = a;
            uint spanUw = unchecked((uint)uw);
            uint spanVw = unchecked((uint)vw);
            uint spanW = unchecked((uint)w);
            if (omitRight)
            {
                if (scanLr)
                {
                    spanXe = unchecked(spanXe - 1u);
                }
                else
                {
                    spanXs = unchecked(spanXs - 1u);
                    spanR = unchecked(spanR - unchecked((int)ddxR));
                    spanG = unchecked(spanG - unchecked((int)ddxG));
                    spanB = unchecked(spanB - unchecked((int)ddxB));
                    spanA = unchecked(spanA - unchecked((int)ddxA));
                    spanUw = unchecked(spanUw - ddxUw);
                    spanVw = unchecked(spanVw - ddxVw);
                    spanW = unchecked(spanW - ddxW);
                }
            }

            if (spanXs != spanXe)
            {
                switch (kind)
                {
                    case 1:
                        WalkSpanShadedTexturedAffinePointMode4Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanUw,
                            spanVw,
                            in _textureSampler);
                        break;
                    case 2:
                        WalkSpanShadedTexturedAffinePointMode5Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            in _textureSampler);
                        break;
                    case 3:
                        WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanUw,
                            spanVw,
                            in _textureSampler);
                        break;
                    case 4:
                        WalkSpanShadedTexturedAffineBilinearMode3(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanUw,
                            spanVw,
                            in _textureSampler);
                        break;
                    case 5:
                        WalkSpanShadedTexturedAffineBilinearMode6(
                            y,
                            spanXs,
                            spanXe,
                            spanA,
                            spanUw,
                            spanVw,
                            in _textureSampler);
                        break;
                    case 6:
                        WalkSpanShadedTexturedAffine(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw);
                        break;
                    case 7:
                        WalkSpanShadedTexturedAffineZ(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 8:
                        WalkSpanShadedTexturedPerspectiveZCore<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 9:
                        WalkSpanShadedTexturedPerspective(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 10:
                        WalkSpanShadedSolidMode2Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA);
                        break;
                    case 11:
                        WalkSpanShadedSolid(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA);
                        break;
                    case 12:
                        WalkSpanShadedSolidZCore<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanW);
                        break;
                    case 13:
                        WalkSpanShadedTexturedPerspectiveZMode7PointCore<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 14:
                        WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 15:
                        WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 16:
                        WalkSpanShadedTexturedPerspectiveZPointBlend3Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    case 17:
                        WalkSpanShadedTexturedPerspectiveZPointBlend1Core<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                    default:
                        WalkSpanGeneralCore<TWriter>(
                            y,
                            spanXs,
                            spanXe,
                            spanR,
                            spanG,
                            spanB,
                            spanA,
                            spanUw,
                            spanVw,
                            spanW);
                        break;
                }

            }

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

            int backMask = unchecked(-(int)(stepBack ? 1u : 0u));
            if (shadeOn)
            {
                r = ClampColor(unchecked(r + slopeRStep + (altR & backMask)));
                g = ClampColor(unchecked(g + slopeGStep + (altG & backMask)));
                b = ClampColor(unchecked(b + slopeBStep + (altB & backMask)));
                a = ClampColor(unchecked(a + slopeAStep + (altA & backMask)));
            }

            if (textOn)
            {
                uw = ClampTexCoord(unchecked(uw + slopeUwStep + (altUw & backMask)));
                vw = ClampTexCoord(unchecked(vw + slopeVwStep + (altVw & backMask)));
            }

            if (perspectiveOn)
            {
                w = ClampTexCoord(unchecked(w + slopeWStep + (altW & backMask)));
            }

            uint nextY = unchecked(y + yStep);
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

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void InitializeSpanContext(uint wrange)
    {
        ref SpanContext s = ref _spanContext;
        bool scanLr = _es[EsR2L] == 0;
        s.TextureEnabled = _textureSampler.Enabled;
        s.ShadingEnabled = (_gc[GcMasterMode] & MasterModeDshade) == 0;
        s.ZEnabled = _destinationPipeline.ZEnabled;
        s.PerspectiveOff = (_es[EsCntl] & EsCntlPerspectiveOff) != 0;
        s.UpdateW = s.ZEnabled || (s.TextureEnabled && !s.PerspectiveOff);
        s.TextureShift = 9 + (10 - TextBits[wrange]);
        s.DepthShiftValue = DepthShift[wrange];
        s.Wrange = wrange;
        uint ddxR = _es[EsDdxR];
        uint ddxG = _es[EsDdxG];
        uint ddxB = _es[EsDdxB];
        uint ddxA = _es[EsDdxA];
        uint ddxUw = _es[EsDdxUw];
        uint ddxVw = _es[EsDdxVw];
        uint ddxW = _es[EsDdxW];
        int ddxRi = unchecked((int)ddxR);
        int ddxGi = unchecked((int)ddxG);
        int ddxBi = unchecked((int)ddxB);
        int ddxAi = unchecked((int)ddxA);
        s.StepR = scanLr ? ddxRi : unchecked(-ddxRi);
        s.StepG = scanLr ? ddxGi : unchecked(-ddxGi);
        s.StepB = scanLr ? ddxBi : unchecked(-ddxBi);
        s.StepA = scanLr ? ddxAi : unchecked(-ddxAi);
        s.StepUw = scanLr ? ddxUw : unchecked(0u - ddxUw);
        s.StepVw = scanLr ? ddxVw : unchecked(0u - ddxVw);
        s.StepW = scanLr ? ddxW : unchecked(0u - ddxW);
        s.StepX = scanLr ? 1u : 0xFFFF_FFFFu;
        s.PointSimple = _textureSampler.SimpleIndexPip
            && _textureSampler.Filter <= TxtAddrCntlFilterSelLinear;
        s.BilinearSimple = _textureSampler.SimpleIndexPip
            && _textureSampler.Filter >= TxtAddrCntlFilterSelBilinear
            && _textureSampler.Filter <= TxtAddrCntlFilterSelQuasiTri;
        s.BlendMode = _textureBlendPipeline.Mode;
        s.FastDest = _destinationPipeline.FastMode;
        byte kind;
        if (s.TextureEnabled && s.ShadingEnabled)
        {
            if (!s.ZEnabled)
            {
                if (s.PerspectiveOff)
                {
                    if (s.PointSimple && s.BlendMode == 4)
                    {
                        kind = 1;
                    }
                    else if (s.PointSimple && s.BlendMode == 5)
                    {
                        kind = 2;
                    }
                    else if (s.BilinearSimple && s.BlendMode == 1)
                    {
                        kind = 3;
                    }
                    else if (s.BilinearSimple && s.BlendMode == 3)
                    {
                        kind = 4;
                    }
                    else if (s.BilinearSimple && s.BlendMode == 6)
                    {
                        kind = 5;
                    }
                    else
                    {
                        kind = 6;
                    }
                }
                else
                {
                    kind = 9;
                }
            }
            else if (s.PerspectiveOff)
            {
                kind = 7;
            }
            else if (s.PointSimple && s.BlendMode == 7)
            {
                kind = 13;
            }
            else if (s.PointSimple && s.BlendMode == 3)
            {
                kind = 16;
            }
            else if (s.PointSimple && s.BlendMode == 1)
            {
                kind = 17;
            }
            else if (s.BilinearSimple && s.BlendMode == 7)
            {
                kind = 14;
            }
            else if (s.BilinearSimple && s.BlendMode == 3)
            {
                kind = 15;
            }
            else
            {
                kind = 8;
            }
        }
        else if (!s.TextureEnabled && s.ShadingEnabled)
        {
            if (!s.ZEnabled)
            {
                kind = s.BlendMode == 2 ? (byte)10 : (byte)11;
            }
            else
            {
                kind = s.BlendMode == 2 ? (byte)12 : (byte)0;
            }
        }
        else
        {
            kind = 0;
        }

        s.Kind = kind;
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
    private void WalkSpanShadedTexturedPerspectiveZMode7PointCore<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        uint flatW16 = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
            flatW16 = ((w >> depthShift) >> 7) & 0xFFFF;
        }

        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint w16;
            uint u;
            uint v;
            if (flatW)
            {
                w16 = flatW16;
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            GetTextureColorPointSimplePipRef(ref tramRef, ref pipRef, u, v, in textureSampler, out uint rt, out uint gt, out uint bt, out _, out uint ssbt);
            var texout = new Rgba
            {
                R = Multiply((byte)(r >> 11), (byte)rt),
                G = Multiply((byte)(g >> 11), (byte)gt),
                B = Multiply((byte)(b >> 11), (byte)bt),
                A = unchecked((byte)(a >> 11)),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZPointBlend3Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        uint flatW16 = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
            flatW16 = ((w >> depthShift) >> 7) & 0xFFFF;
        }

        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint w16;
            uint u;
            uint v;
            if (flatW)
            {
                w16 = flatW16;
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            GetTextureColorPointSimplePipRef(ref tramRef, ref pipRef, u, v, in textureSampler, out uint rt, out uint gt, out uint bt, out uint at, out uint ssbt);
            var texout = new Rgba
            {
                R = Multiply((byte)(r >> 11), (byte)rt),
                G = Multiply((byte)(g >> 11), (byte)gt),
                B = Multiply((byte)(b >> 11), (byte)bt),
                A = unchecked((byte)at),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZPointBlend1Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        uint flatW16 = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
            flatW16 = ((w >> depthShift) >> 7) & 0xFFFF;
        }

        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint w16;
            uint u;
            uint v;
            if (flatW)
            {
                w16 = flatW16;
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            GetTextureColorPointSimplePipRef(ref tramRef, ref pipRef, u, v, in textureSampler, out uint rt, out uint gt, out uint bt, out uint at, out uint ssbt);
            var texout = new Rgba
            {
                R = unchecked((byte)rt),
                G = unchecked((byte)gt),
                B = unchecked((byte)bt),
                A = unchecked((byte)at),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedSolidZCore<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipWClamp = RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint w16 = ((w >> depthShift) >> 7) & 0xFFFF;
            var texout = new Rgba
            {
                R = unchecked((byte)(r >> 11)),
                G = unchecked((byte)(g >> 11)),
                B = unchecked((byte)(b >> 11)),
                A = unchecked((byte)(a >> 11)),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, 0, ref destStatus);
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            a = unchecked(a + stepA);
            w = unchecked(w + stepW);
            xs = unchecked(xs + stepX);
            if (!skipShadeClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
                a = ClampColor(a);
            }

            if (!skipWClamp)
            {
                w = ClampUnsignedAsSigned(w, 0x007F_FFFF);
            }
        }
        _db[DbStatus] = destStatus;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanGeneralCore<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        bool textureEnabled = s.TextureEnabled;
        bool shadingEnabled = s.ShadingEnabled;
        bool zEnabled = s.ZEnabled;
        bool perspectiveOff = s.PerspectiveOff;
        bool updateW = s.UpdateW;
        int textureShift = s.TextureShift;
        int depthShift = s.DepthShiftValue;
        uint wrange = s.Wrange;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        TextureSampler textureSampler = _textureSampler;
        ref readonly TextureBlendPipeline textureBlendPipeline = ref _textureBlendPipeline;

        uint destStatus = _db[DbStatus];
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
            TWriter.Write(this, in destinationPipeline, sx, sy, w16, texout, unchecked((byte)ssbo), ref destStatus);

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
        _db[DbStatus] = destStatus;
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
        uint vw)
    {
        ref readonly SpanContext s = ref _spanContext;
        byte fastDest = s.FastDest;
        TextureSampler textureSampler = _textureSampler;
        TextureBlendPipeline textureBlendPipeline = _textureBlendPipeline;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        int blendMode = textureBlendPipeline.Mode;
        bool skipShadeClampAll = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        uint destStatus = _db[DbStatus];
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
            if (blendMode == 3)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = at;
            }
            else if (blendMode == 4)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = 0;
            }
            else if (blendMode == 5)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = Multiply((byte)ai, (byte)at);
            }
            else if (blendMode == 6)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = Multiply((byte)ai, (byte)at);
            }
            else if (blendMode == 2)
            {
                ro = ri;
                go = gi;
                bo = bi;
                ao = ai;
            }
            else if (blendMode == 7)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = ai;
            }
            else if (blendMode == 9)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = ai;
            }
            else if (blendMode == 1)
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
            DestinationBlendFastDispatch(in destinationPipeline, fastDest, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            a = unchecked(a + stepA);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            xs = unchecked(xs + stepX);
            if (!skipShadeClampAll)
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
        _db[DbStatus] = destStatus;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffinePointMode4Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
        where TWriter : struct, IDestinationBlendWriter
    {
        uint depth = textureSampler.Depth;
        if (depth == 6u)
        {
            WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, PointDepth6Reader>(y, xs, xe, r, g, b, uw, vw, in textureSampler);
        }
        else if (depth == 8u)
        {
            WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, PointDepth8Reader>(y, xs, xe, r, g, b, uw, vw, in textureSampler);
        }
        else if (depth == 2u)
        {
            WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, PointDepth2Reader>(y, xs, xe, r, g, b, uw, vw, in textureSampler);
        }
        else if (depth == 4u)
        {
            WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, PointDepth4Reader>(y, xs, xe, r, g, b, uw, vw, in textureSampler);
        }
        else if (depth == 1u)
        {
            WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, PointDepth1Reader>(y, xs, xe, r, g, b, uw, vw, in textureSampler);
        }
        else
        {
            WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, PointGeneralReader>(y, xs, xe, r, g, b, uw, vw, in textureSampler);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffinePointMode4Sampler<TWriter, TReader>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
        where TWriter : struct, IDestinationBlendWriter
        where TReader : struct, ISimplePointTexelReader
    {
        TextureSampler ts = textureSampler;
        ref readonly SpanContext s = ref _spanContext;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipRgbClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            GetTextureColorPointSimplePipDepthRef<TReader>(
                ref tramRef,
                ref pipRef,
                u,
                v,
                in ts,
                out uint rt,
                out uint gt,
                out uint bt,
                out _,
                out uint ssbt);
            var texout = new Rgba
            {
                R = Multiply((byte)(r >> 11), (byte)rt),
                G = Multiply((byte)(g >> 11), (byte)gt),
                B = Multiply((byte)(b >> 11), (byte)bt),
                A = 0,
            };
            TWriter.Write(this, in destinationPipeline, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            xs = unchecked(xs + stepX);
            if (!skipRgbClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
            }

            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
            }
        }
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffinePointMode5Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
        where TWriter : struct, IDestinationBlendWriter
    {
        uint depth = textureSampler.Depth;
        if (depth == 6u)
        {
            WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, PointDepth6Reader>(y, xs, xe, r, g, b, a, uw, vw, in textureSampler);
        }
        else if (depth == 8u)
        {
            WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, PointDepth8Reader>(y, xs, xe, r, g, b, a, uw, vw, in textureSampler);
        }
        else if (depth == 2u)
        {
            WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, PointDepth2Reader>(y, xs, xe, r, g, b, a, uw, vw, in textureSampler);
        }
        else if (depth == 4u)
        {
            WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, PointDepth4Reader>(y, xs, xe, r, g, b, a, uw, vw, in textureSampler);
        }
        else if (depth == 1u)
        {
            WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, PointDepth1Reader>(y, xs, xe, r, g, b, a, uw, vw, in textureSampler);
        }
        else
        {
            WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, PointGeneralReader>(y, xs, xe, r, g, b, a, uw, vw, in textureSampler);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffinePointMode5Sampler<TWriter, TReader>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
        where TWriter : struct, IDestinationBlendWriter
        where TReader : struct, ISimplePointTexelReader
    {
        TextureSampler ts = textureSampler;
        ref readonly SpanContext s = ref _spanContext;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            GetTextureColorPointSimplePipDepthRef<TReader>(
                ref tramRef,
                ref pipRef,
                u,
                v,
                in ts,
                out uint rt,
                out uint gt,
                out uint bt,
                out uint at,
                out uint ssbt);
            var texout = new Rgba
            {
                R = Multiply((byte)(r >> 11), (byte)rt),
                G = Multiply((byte)(g >> 11), (byte)gt),
                B = Multiply((byte)(b >> 11), (byte)bt),
                A = Multiply((byte)(a >> 11), (byte)at),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
        where TWriter : struct, IDestinationBlendWriter
    {
        uint depth = textureSampler.Depth;
        if (depth == 8u)
        {
            WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter, BilinearDepth8Reader>(y, xs, xe, uw, vw, in textureSampler);
        }
        else if (depth == 6u)
        {
            WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter, BilinearDepth6Reader>(y, xs, xe, uw, vw, in textureSampler);
        }
        else if (depth == 2u)
        {
            WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter, BilinearDepth2Reader>(y, xs, xe, uw, vw, in textureSampler);
        }
        else
        {
            WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter, BilinearGeneralReader>(y, xs, xe, uw, vw, in textureSampler);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffineBilinearMode1Core<TWriter, TReader>(
        uint y,
        uint xs,
        uint xe,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
        where TWriter : struct, IDestinationBlendWriter
        where TReader : struct, ISimpleBilinearTexelReader
    {
        TextureSampler ts = textureSampler;
        ref readonly SpanContext s = ref _spanContext;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        uint uMask = ts.UMask;
        uint vMask = ts.VMask;
        uint uMax = ts.UMax;
        uint vMax = ts.VMax;
        uint vStep = ts.VStep;
        int lodShift = (int)ts.LodShift;
        uint depth = TReader.ResolveDepth(ts.Depth);
        uint depthMask = ts.DepthMask;
        uint baseAddressBits = ts.BaseAddressBits;
        uint pipOffset = ts.PipIndexOffset;
        uint cMask = ts.CMask;
        bool fullRange = ts.FullRange;
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            uint uRaw = u >> 4;
            uint vRaw = v >> 4;
            uint u0 = uRaw & uMask;
            uint u1 = (uRaw + 1u) & uMask;
            uint v0 = vRaw & vMask;
            uint v1 = (vRaw + 1u) & vMask;
            if (!fullRange)
            {
                if (u0 > uMax)
                {
                    u0 = uMax;
                }

                if (u1 > uMax)
                {
                    u1 = uMax;
                }

                if (v0 > vMax)
                {
                    v0 = vMax;
                }

                if (v1 > vMax)
                {
                    v1 = vMax;
                }
            }

            uint row0 = unchecked(v0 * vStep);
            uint row1 = unchecked(v1 * vStep);
            FetchFourSimplePipValues<TReader>(
                ref tramRef,
                ref pipRef,
                unchecked(baseAddressBits + (((unchecked(row0 + u0)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row0 + u1)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row1 + u0)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row1 + u1)) >> lodShift) * depth)),
                depth,
                depthMask,
                pipOffset,
                cMask,
                out uint p0,
                out uint p1,
                out uint p2,
                out uint p3);
            uint rg0 = ((p0 & 0xFF00u) << 8) | ((p0 >> 16) & 0xFFu);
            uint ba0 = (p0 & 0xFFu) | ((p0 & 0x7F00_0000u) >> 7) | ((p0 >> 14) & 0x1_0000u);
            uint rg1 = ((p1 & 0xFF00u) << 8) | ((p1 >> 16) & 0xFFu);
            uint ba1 = (p1 & 0xFFu) | ((p1 & 0x7F00_0000u) >> 7) | ((p1 >> 14) & 0x1_0000u);
            uint rg2 = ((p2 & 0xFF00u) << 8) | ((p2 >> 16) & 0xFFu);
            uint ba2 = (p2 & 0xFFu) | ((p2 & 0x7F00_0000u) >> 7) | ((p2 >> 14) & 0x1_0000u);
            uint rg3 = ((p3 & 0xFF00u) << 8) | ((p3 >> 16) & 0xFFu);
            uint ba3 = (p3 & 0xFFu) | ((p3 & 0x7F00_0000u) >> 7) | ((p3 >> 14) & 0x1_0000u);
            uint ufrac = u & 0xFu;
            uint vfrac = v & 0xFu;
            uint omUfrac = 0x10u - ufrac;
            uint omVfrac = 0x10u - vfrac;
            uint rgTop = rg0 * omUfrac + rg1 * ufrac;
            uint rgBottom = rg2 * omUfrac + rg3 * ufrac;
            uint rgSum = rgTop * omVfrac + rgBottom * vfrac;
            uint rt = (rgSum >> 8) & 0xFFu;
            uint gt = rgSum >> 24;
            uint baTop = ba0 * omUfrac + ba1 * ufrac;
            uint baBottom = ba2 * omUfrac + ba3 * ufrac;
            uint baSum = baTop * omVfrac + baBottom * vfrac;
            uint bt = (baSum >> 8) & 0xFFu;
            uint at = baSum >> 24;
            uint ssMask = (p0 >> 31)
                | ((p1 >> 30) & 2u)
                | ((p2 >> 29) & 4u)
                | ((p3 >> 28) & 8u);
            uint ssbt = BilinearSsbTable[(ufrac << 8) | (vfrac << 4) | ssMask];
            var texout = new Rgba
            {
                R = unchecked((byte)rt),
                G = unchecked((byte)gt),
                B = unchecked((byte)bt),
                A = unchecked((byte)at),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            xs = unchecked(xs + stepX);
            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
            }
        }
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count * 4u);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffineBilinearMode3(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
    {
        TextureSampler ts = textureSampler;
        ref readonly SpanContext s = ref _spanContext;
        byte fastDest = s.FastDest;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipRgbClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            GetTextureColorBilinearSimplePip(
                u,
                v,
                in ts,
                out uint rt,
                out uint gt,
                out uint bt,
                out uint at,
                out uint ssbt);
            var texout = new Rgba
            {
                R = Multiply((byte)(r >> 11), (byte)rt),
                G = Multiply((byte)(g >> 11), (byte)gt),
                B = Multiply((byte)(b >> 11), (byte)bt),
                A = unchecked((byte)at),
            };
            DestinationBlendFastDispatch(in destinationPipeline, fastDest, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
            r = unchecked(r + stepR);
            g = unchecked(g + stepG);
            b = unchecked(b + stepB);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            xs = unchecked(xs + stepX);
            if (!skipRgbClamp)
            {
                r = ClampColor(r);
                g = ClampColor(g);
                b = ClampColor(b);
            }

            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
            }
        }
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count * 4u);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedAffineBilinearMode6(
        uint y,
        uint xs,
        uint xe,
        int a,
        uint uw,
        uint vw,
        in TextureSampler textureSampler)
    {
        TextureSampler ts = textureSampler;
        ref readonly SpanContext s = ref _spanContext;
        byte fastDest = s.FastDest;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipAClamp = RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint u = uw >> textureShift;
            uint v = vw >> textureShift;
            GetTextureColorBilinearSimplePip(
                u,
                v,
                in ts,
                out uint rt,
                out uint gt,
                out uint bt,
                out uint at,
                out uint ssbt);
            var texout = new Rgba
            {
                R = unchecked((byte)rt),
                G = unchecked((byte)gt),
                B = unchecked((byte)bt),
                A = Multiply((byte)(a >> 11), (byte)at),
            };
            DestinationBlendFastDispatch(in destinationPipeline, fastDest, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
            a = unchecked(a + stepA);
            uw = unchecked(uw + stepUw);
            vw = unchecked(vw + stepVw);
            xs = unchecked(xs + stepX);
            if (!skipAClamp)
            {
                a = ClampColor(a);
            }

            if (!skipTexClamp)
            {
                uw = ClampUnsignedAsSigned(uw, 0x007F_FFFF);
                vw = ClampUnsignedAsSigned(vw, 0x007F_FFFF);
            }
        }
        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count * 4u);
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
        uint w)
    {
        ref readonly SpanContext s = ref _spanContext;
        byte fastDest = s.FastDest;
        TextureSampler textureSampler = _textureSampler;
        ref readonly TextureBlendPipeline textureBlendPipeline = ref _textureBlendPipeline;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        int textureShift = s.TextureShift;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        uint destStatus = _db[DbStatus];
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
            else if (textureBlendPipeline.Mode == 4)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = 0;
            }
            else if (textureBlendPipeline.Mode == 5)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = Multiply((byte)ai, (byte)at);
            }
            else if (textureBlendPipeline.Mode == 6)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = Multiply((byte)ai, (byte)at);
            }
            else if (textureBlendPipeline.Mode == 2)
            {
                ro = ri;
                go = gi;
                bo = bi;
                ao = ai;
            }
            else if (textureBlendPipeline.Mode == 7)
            {
                ro = Multiply((byte)ri, (byte)rt);
                go = Multiply((byte)gi, (byte)gt);
                bo = Multiply((byte)bi, (byte)bt);
                ao = ai;
            }
            else if (textureBlendPipeline.Mode == 9)
            {
                ro = rt;
                go = gt;
                bo = bt;
                ao = ai;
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
            DestinationBlendFastDispatch(in destinationPipeline, fastDest, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedSolid(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a)
    {
        ref readonly SpanContext s = ref _spanContext;
        byte fastDest = s.FastDest;
        ref readonly TextureBlendPipeline textureBlendPipeline = ref _textureBlendPipeline;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepX = s.StepX;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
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
            DestinationBlendFastDispatch(in destinationPipeline, fastDest, xs, y, 0, texout, 0, ref destStatus);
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
        _db[DbStatus] = destStatus;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedSolidMode2Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepX = s.StepX;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            var texout = new Rgba
            {
                R = unchecked((byte)(r >> 11)),
                G = unchecked((byte)(g >> 11)),
                B = unchecked((byte)(b >> 11)),
                A = unchecked((byte)(a >> 11)),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, 0, texout, 0, ref destStatus);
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
        _db[DbStatus] = destStatus;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspective(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly TextureBlendPipeline textureBlendPipeline = ref _textureBlendPipeline;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int blendMode = textureBlendPipeline.Mode;
        byte fastDest = s.FastDest;
        bool simplePoint = textureSampler.SimpleIndexPip
            && textureSampler.Filter <= TxtAddrCntlFilterSelLinear;
        bool simpleBilinear = textureSampler.SimpleIndexPip
            && textureSampler.Filter >= TxtAddrCntlFilterSelBilinear
            && textureSampler.Filter <= TxtAddrCntlFilterSelQuasiTri;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
        }

        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint u;
            uint v;
            if (flatW)
            {
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            uint rt;
            uint gt;
            uint bt;
            uint at;
            uint ssbt;
            if (simplePoint)
            {
                GetTextureColorPointSimplePipRef(ref tramRef, ref pipRef, u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }
            else if (simpleBilinear)
            {
                GetTextureColorBilinearSimplePip(u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }
            else
            {
                GetTextureColor(u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }

            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            uint ro;
            uint go;
            uint bo;
            uint ao;
            switch (blendMode)
            {
                case 3:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = at;
                    break;
                case 4:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = 0;
                    break;
                case 5:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = Multiply((byte)ai, (byte)at);
                    break;
                case 6:
                    ro = rt;
                    go = gt;
                    bo = bt;
                    ao = Multiply((byte)ai, (byte)at);
                    break;
                case 2:
                    ro = ri;
                    go = gi;
                    bo = bi;
                    ao = ai;
                    break;
                case 7:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = ai;
                    break;
                case 9:
                    ro = rt;
                    go = gt;
                    bo = bt;
                    ao = ai;
                    break;
                case 1:
                    ro = rt;
                    go = gt;
                    bo = bt;
                    ao = at;
                    break;
                default:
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
                    break;
            }

            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            DestinationBlendFastDispatch(in destinationPipeline, fastDest, xs, y, 0, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
        if (simplePoint)
        {
            _statTexelReads += unchecked((uint)count);
        }
        else if (simpleBilinear)
        {
            _statTexelReads += unchecked((uint)count * 4u);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        uint depth = _textureSampler.Depth;
        if (depth == 8u)
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter, BilinearDepth8Reader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
        else if (depth == 6u)
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter, BilinearDepth6Reader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
        else if (depth == 2u)
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter, BilinearDepth2Reader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
        else
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter, BilinearGeneralReader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZBilinearBlend7Core<TWriter, TReader>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
        where TReader : struct, ISimpleBilinearTexelReader
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        uint flatW16 = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
            flatW16 = ((w >> depthShift) >> 7) & 0xFFFF;
        }

        uint uMask = textureSampler.UMask;
        uint vMask = textureSampler.VMask;
        uint uMax = textureSampler.UMax;
        uint vMax = textureSampler.VMax;
        uint vStep = textureSampler.VStep;
        int lodShift = (int)textureSampler.LodShift;
        uint depth = TReader.ResolveDepth(textureSampler.Depth);
        uint depthMask = textureSampler.DepthMask;
        uint baseAddressBits = textureSampler.BaseAddressBits;
        uint pipOffset = textureSampler.PipIndexOffset;
        uint cMask = textureSampler.CMask;
        bool fullRange = textureSampler.FullRange;
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint w16;
            uint u;
            uint v;
            if (flatW)
            {
                w16 = flatW16;
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            uint uRaw = u >> 4;
            uint vRaw = v >> 4;
            uint u0 = uRaw & uMask;
            uint u1 = (uRaw + 1u) & uMask;
            uint v0 = vRaw & vMask;
            uint v1 = (vRaw + 1u) & vMask;
            if (!fullRange)
            {
                if (u0 > uMax)
                {
                    u0 = uMax;
                }

                if (u1 > uMax)
                {
                    u1 = uMax;
                }

                if (v0 > vMax)
                {
                    v0 = vMax;
                }

                if (v1 > vMax)
                {
                    v1 = vMax;
                }
            }

            uint row0 = unchecked(v0 * vStep);
            uint row1 = unchecked(v1 * vStep);
            FetchFourSimplePipValues<TReader>(
                ref tramRef,
                ref pipRef,
                unchecked(baseAddressBits + (((unchecked(row0 + u0)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row0 + u1)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row1 + u0)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row1 + u1)) >> lodShift) * depth)),
                depth,
                depthMask,
                pipOffset,
                cMask,
                out uint p0,
                out uint p1,
                out uint p2,
                out uint p3);
            uint rg0 = ((p0 & 0xFF00u) << 8) | ((p0 >> 16) & 0xFFu);
            uint ba0 = (p0 & 0xFFu) | ((p0 & 0x7F00_0000u) >> 7) | ((p0 >> 14) & 0x1_0000u);
            uint rg1 = ((p1 & 0xFF00u) << 8) | ((p1 >> 16) & 0xFFu);
            uint ba1 = (p1 & 0xFFu) | ((p1 & 0x7F00_0000u) >> 7) | ((p1 >> 14) & 0x1_0000u);
            uint rg2 = ((p2 & 0xFF00u) << 8) | ((p2 >> 16) & 0xFFu);
            uint ba2 = (p2 & 0xFFu) | ((p2 & 0x7F00_0000u) >> 7) | ((p2 >> 14) & 0x1_0000u);
            uint rg3 = ((p3 & 0xFF00u) << 8) | ((p3 >> 16) & 0xFFu);
            uint ba3 = (p3 & 0xFFu) | ((p3 & 0x7F00_0000u) >> 7) | ((p3 >> 14) & 0x1_0000u);
            uint ufrac = u & 0xFu;
            uint vfrac = v & 0xFu;
            uint omUfrac = 0x10u - ufrac;
            uint omVfrac = 0x10u - vfrac;
            uint rgTop = rg0 * omUfrac + rg1 * ufrac;
            uint rgBottom = rg2 * omUfrac + rg3 * ufrac;
            uint rgSum = rgTop * omVfrac + rgBottom * vfrac;
            uint rt = (rgSum >> 8) & 0xFFu;
            uint gt = rgSum >> 24;
            uint baTop = ba0 * omUfrac + ba1 * ufrac;
            uint baBottom = ba2 * omUfrac + ba3 * ufrac;
            uint baSum = baTop * omVfrac + baBottom * vfrac;
            uint bt = (baSum >> 8) & 0xFFu;
            uint ssMask = (p0 >> 31)
                | ((p1 >> 30) & 2u)
                | ((p2 >> 29) & 4u)
                | ((p3 >> 28) & 8u);
            uint ssbt = BilinearSsbTable[(ufrac << 8) | (vfrac << 4) | ssMask];
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            var texout = new Rgba
            {
                R = Multiply((byte)ri, (byte)rt),
                G = Multiply((byte)gi, (byte)gt),
                B = Multiply((byte)bi, (byte)bt),
                A = unchecked((byte)ai),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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

        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count * 4u);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        uint depth = _textureSampler.Depth;
        if (depth == 8u)
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter, BilinearDepth8Reader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
        else if (depth == 6u)
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter, BilinearDepth6Reader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
        else if (depth == 2u)
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter, BilinearDepth2Reader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
        else
        {
            WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter, BilinearGeneralReader>(y, xs, xe, r, g, b, a, uw, vw, w);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZBilinearBlend3Core<TWriter, TReader>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
        where TReader : struct, ISimpleBilinearTexelReader
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int depthShift = s.DepthShiftValue;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        uint flatW16 = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
            flatW16 = ((w >> depthShift) >> 7) & 0xFFFF;
        }

        uint uMask = textureSampler.UMask;
        uint vMask = textureSampler.VMask;
        uint uMax = textureSampler.UMax;
        uint vMax = textureSampler.VMax;
        uint vStep = textureSampler.VStep;
        int lodShift = (int)textureSampler.LodShift;
        uint depth = TReader.ResolveDepth(textureSampler.Depth);
        uint depthMask = textureSampler.DepthMask;
        uint baseAddressBits = textureSampler.BaseAddressBits;
        uint pipOffset = textureSampler.PipIndexOffset;
        uint cMask = textureSampler.CMask;
        bool fullRange = textureSampler.FullRange;
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        uint destStatus = _db[DbStatus];
        while (xs != xe)
        {
            uint w16;
            uint u;
            uint v;
            if (flatW)
            {
                w16 = flatW16;
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            uint uRaw = u >> 4;
            uint vRaw = v >> 4;
            uint u0 = uRaw & uMask;
            uint u1 = (uRaw + 1u) & uMask;
            uint v0 = vRaw & vMask;
            uint v1 = (vRaw + 1u) & vMask;
            if (!fullRange)
            {
                if (u0 > uMax)
                {
                    u0 = uMax;
                }

                if (u1 > uMax)
                {
                    u1 = uMax;
                }

                if (v0 > vMax)
                {
                    v0 = vMax;
                }

                if (v1 > vMax)
                {
                    v1 = vMax;
                }
            }

            uint row0 = unchecked(v0 * vStep);
            uint row1 = unchecked(v1 * vStep);
            FetchFourSimplePipValues<TReader>(
                ref tramRef,
                ref pipRef,
                unchecked(baseAddressBits + (((unchecked(row0 + u0)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row0 + u1)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row1 + u0)) >> lodShift) * depth)),
                unchecked(baseAddressBits + (((unchecked(row1 + u1)) >> lodShift) * depth)),
                depth,
                depthMask,
                pipOffset,
                cMask,
                out uint p0,
                out uint p1,
                out uint p2,
                out uint p3);
            uint rg0 = ((p0 & 0xFF00u) << 8) | ((p0 >> 16) & 0xFFu);
            uint ba0 = (p0 & 0xFFu) | ((p0 & 0x7F00_0000u) >> 7) | ((p0 >> 14) & 0x1_0000u);
            uint rg1 = ((p1 & 0xFF00u) << 8) | ((p1 >> 16) & 0xFFu);
            uint ba1 = (p1 & 0xFFu) | ((p1 & 0x7F00_0000u) >> 7) | ((p1 >> 14) & 0x1_0000u);
            uint rg2 = ((p2 & 0xFF00u) << 8) | ((p2 >> 16) & 0xFFu);
            uint ba2 = (p2 & 0xFFu) | ((p2 & 0x7F00_0000u) >> 7) | ((p2 >> 14) & 0x1_0000u);
            uint rg3 = ((p3 & 0xFF00u) << 8) | ((p3 >> 16) & 0xFFu);
            uint ba3 = (p3 & 0xFFu) | ((p3 & 0x7F00_0000u) >> 7) | ((p3 >> 14) & 0x1_0000u);
            uint ufrac = u & 0xFu;
            uint vfrac = v & 0xFu;
            uint omUfrac = 0x10u - ufrac;
            uint omVfrac = 0x10u - vfrac;
            uint rgTop = rg0 * omUfrac + rg1 * ufrac;
            uint rgBottom = rg2 * omUfrac + rg3 * ufrac;
            uint rgSum = rgTop * omVfrac + rgBottom * vfrac;
            uint rt = (rgSum >> 8) & 0xFFu;
            uint gt = rgSum >> 24;
            uint baTop = ba0 * omUfrac + ba1 * ufrac;
            uint baBottom = ba2 * omUfrac + ba3 * ufrac;
            uint baSum = baTop * omVfrac + baBottom * vfrac;
            uint bt = (baSum >> 8) & 0xFFu;
            uint at = baSum >> 24;
            uint ssMask = (p0 >> 31)
                | ((p1 >> 30) & 2u)
                | ((p2 >> 29) & 4u)
                | ((p3 >> 28) & 8u);
            uint ssbt = BilinearSsbTable[(ufrac << 8) | (vfrac << 4) | ssMask];
            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            var texout = new Rgba
            {
                R = Multiply((byte)ri, (byte)rt),
                G = Multiply((byte)gi, (byte)gt),
                B = Multiply((byte)bi, (byte)bt),
                A = unchecked((byte)at),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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

        _db[DbStatus] = destStatus;
        _statTexelReads += unchecked((uint)count * 4u);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WalkSpanShadedTexturedPerspectiveZCore<TWriter>(
        uint y,
        uint xs,
        uint xe,
        int r,
        int g,
        int b,
        int a,
        uint uw,
        uint vw,
        uint w)
        where TWriter : struct, IDestinationBlendWriter
    {
        ref readonly SpanContext s = ref _spanContext;
        TextureSampler textureSampler = _textureSampler;
        ref readonly TextureBlendPipeline textureBlendPipeline = ref _textureBlendPipeline;
        ref readonly DestinationPipeline destinationPipeline = ref _destinationPipeline;
        int stepR = s.StepR;
        int stepG = s.StepG;
        int stepB = s.StepB;
        int stepA = s.StepA;
        uint stepUw = s.StepUw;
        uint stepVw = s.StepVw;
        uint stepW = s.StepW;
        uint stepX = s.StepX;
        uint wrange = s.Wrange;
        int depthShift = s.DepthShiftValue;
        int blendMode = textureBlendPipeline.Mode;
        bool simplePoint = textureSampler.SimpleIndexPip
            && textureSampler.Filter <= TxtAddrCntlFilterSelLinear;
        bool simpleBilinear = textureSampler.SimpleIndexPip
            && textureSampler.Filter >= TxtAddrCntlFilterSelBilinear
            && textureSampler.Filter <= TxtAddrCntlFilterSelQuasiTri;
        int count = stepX == 1u ? (int)(xe - xs) : (int)(xs - xe);
        bool skipShadeClamp = RangeWithin(r, stepR, count, 0x0007_FFFF)
            && RangeWithin(g, stepG, count, 0x0007_FFFF)
            && RangeWithin(b, stepB, count, 0x0007_FFFF)
            && RangeWithin(a, stepA, count, 0x0007_FFFF);
        bool skipTexClamp = RangeWithin(unchecked((int)uw), unchecked((int)stepUw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)vw), unchecked((int)stepVw), count, 0x007F_FFFF)
            && RangeWithin(unchecked((int)w), unchecked((int)stepW), count, 0x007F_FFFF);
        bool flatW = stepW == 0 && w <= 0x007F_FFFFu;
        uint flatWinv = 0;
        uint flatWshift = 0;
        uint flatW16 = 0;
        if (flatW)
        {
            flatWinv = NrInvert(w, out flatWshift);
            flatW16 = ((w >> depthShift) >> 7) & 0xFFFF;
        }

        uint destStatus = _db[DbStatus];
        ref byte tramRef = ref MemoryMarshal.GetArrayDataReference(_tramData);
        ref uint pipRef = ref MemoryMarshal.GetArrayDataReference(_pip);
        while (xs != xe)
        {
            uint w16;
            uint u;
            uint v;
            if (flatW)
            {
                w16 = flatW16;
                TexCoordGenPerspective(uw, vw, flatWinv, flatWshift, out u, out v);
            }
            else
            {
                uint normalizedW = w >> depthShift;
                w16 = (normalizedW >> 7) & 0xFFFF;
                TexCoordGen(wrange, uw, vw, w, out u, out v);
            }

            uint rt;
            uint gt;
            uint bt;
            uint at;
            uint ssbt;
            if (simplePoint)
            {
                GetTextureColorPointSimplePipRef(ref tramRef, ref pipRef, u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }
            else if (simpleBilinear)
            {
                GetTextureColorBilinearSimplePip(u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }
            else
            {
                GetTextureColor(u, v, in textureSampler, out rt, out gt, out bt, out at, out ssbt);
            }

            uint ri = unchecked((uint)(r >> 11));
            uint gi = unchecked((uint)(g >> 11));
            uint bi = unchecked((uint)(b >> 11));
            uint ai = unchecked((uint)(a >> 11));
            uint ro;
            uint go;
            uint bo;
            uint ao;
            switch (blendMode)
            {
                case 3:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = at;
                    break;
                case 4:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = 0;
                    break;
                case 5:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = Multiply((byte)ai, (byte)at);
                    break;
                case 6:
                    ro = rt;
                    go = gt;
                    bo = bt;
                    ao = Multiply((byte)ai, (byte)at);
                    break;
                case 2:
                    ro = ri;
                    go = gi;
                    bo = bi;
                    ao = ai;
                    break;
                case 7:
                    ro = Multiply((byte)ri, (byte)rt);
                    go = Multiply((byte)gi, (byte)gt);
                    bo = Multiply((byte)bi, (byte)bt);
                    ao = ai;
                    break;
                case 9:
                    ro = rt;
                    go = gt;
                    bo = bt;
                    ao = ai;
                    break;
                case 1:
                    ro = rt;
                    go = gt;
                    bo = bt;
                    ao = at;
                    break;
                default:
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
                    break;
            }

            var texout = new Rgba
            {
                R = unchecked((byte)ro),
                G = unchecked((byte)go),
                B = unchecked((byte)bo),
                A = unchecked((byte)ao),
            };
            TWriter.Write(this, in destinationPipeline, xs, y, w16, texout, unchecked((byte)ssbt), ref destStatus);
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
        _db[DbStatus] = destStatus;
        if (simplePoint)
        {
            _statTexelReads += unchecked((uint)count);
        }
        else if (simpleBilinear)
        {
            _statTexelReads += unchecked((uint)count * 4u);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool RangeWithin(int start, int step, int count, int max)
    {
        if (count <= 0)
        {
            return false;
        }

        long end = start + ((long)step * (count - 1));
        return (uint)start <= (ulong)max && (ulong)end <= (ulong)max;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampColor(int value)
    {
        return (uint)value > 0x0007_FFFFu
            ? (value < 0 ? 0 : 0x0007_FFFF)
            : value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampTexCoord(int value)
    {
        return (uint)value > 0x007F_FFFFu
            ? (value < 0 ? 0 : 0x007F_FFFF)
            : value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ClampUnsignedAsSigned(uint value, int max)
    {
        if (value > unchecked((uint)max))
        {
            return unchecked((int)value) < 0 ? 0u : unchecked((uint)max);
        }

        return value;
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
