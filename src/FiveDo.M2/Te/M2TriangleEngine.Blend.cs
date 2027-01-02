using System.Runtime.CompilerServices;

namespace FiveDo.M2;

public sealed partial class M2TriangleEngine
{
    private readonly struct DestinationPipeline
    {
        public bool BlendEnabled { get; init; }
        public uint DestOutMask { get; init; }
        public bool DestOutEn { get; init; }
        public uint FbClipX { get; init; }
        public uint FbClipY { get; init; }
        public uint WinClipEn { get; init; }
        public uint XMin { get; init; }
        public uint XMax { get; init; }
        public uint YMin { get; init; }
        public uint YMax { get; init; }
        public bool DitherEnabled { get; init; }
        public bool ZEnabled { get; init; }
        public bool ZOutEn { get; init; }
        public int ZOffX { get; init; }
        public int ZOffY { get; init; }
        public uint ZClipX { get; init; }
        public uint ZClipY { get; init; }
        public uint ZBaseAddr { get; init; }
        public uint DstStride { get; init; }
        public uint ZCtrl { get; init; }
        public uint DiscardCtrl { get; init; }
        public bool Dst32 { get; init; }
        public uint DstBase { get; init; }
        public uint AlphaCtrl { get; init; }
        public byte FastMode { get; init; }
        public bool SrcRead { get; init; }
        public bool Src32 { get; init; }
        public bool SrcMsbRep { get; init; }
        public bool SrcConstantPath { get; init; }
        public uint SrcBaseAddr { get; init; }
        public uint SrcStride { get; init; }
        public int SrcOffX { get; init; }
        public int SrcOffY { get; init; }
        public uint ConstIn { get; init; }
        public uint SrcCoefConst0 { get; init; }
        public uint SrcCoefConst1 { get; init; }
        public byte SrcMultKind { get; init; }
        public bool WinClipIn { get; init; }
        public bool WinClipOut { get; init; }
        public bool DiscardZClip { get; init; }
        public bool DiscardSsb { get; init; }
        public bool DiscardA { get; init; }
        public bool DiscardRgb { get; init; }
        public uint SrcInSel { get; init; }
        public bool SrcRJust { get; init; }
        public uint TxtInSel { get; init; }
        public bool TxtRJust { get; init; }
        public uint SrcCoefSel { get; init; }
        public bool SrcCoefCmp { get; init; }
        public uint SrcConstCntl { get; init; }
        public uint TxtCoefSel { get; init; }
        public bool TxtCoefCmp { get; init; }
        public uint TxtConstCntl { get; init; }
        public uint DstAdestSel { get; init; }
        public uint DstAdestConstCntl { get; init; }
        public byte DstAlphaConst0 { get; init; }
        public byte DstAlphaConst1 { get; init; }
        public uint DsbSel { get; init; }
        public byte DsbConst { get; init; }
        public byte AluOp { get; init; }
        public sbyte AluShift { get; init; }
        public byte TxtCoefB0 { get; init; }
        public byte TxtCoefB1 { get; init; }
        public byte TxtCoefG0 { get; init; }
        public byte TxtCoefG1 { get; init; }
        public byte TxtCoefR0 { get; init; }
        public byte TxtCoefR1 { get; init; }
        public byte SrcCoefB0 { get; init; }
        public byte SrcCoefB1 { get; init; }
        public byte SrcCoefG0 { get; init; }
        public byte SrcCoefG1 { get; init; }
        public byte SrcCoefR0 { get; init; }
        public byte SrcCoefR1 { get; init; }
        public ulong DitherBits { get; init; }
    }

    private DestinationPipeline CreateDestinationPipeline()
    {
        uint[] db = _db;
        uint userGenCtrl = db[DbUserGenCtrl];
        uint masterMode = _gc[GcMasterMode];
        uint fbClip = db[DbFbClip];
        uint xWinClip = db[DbXWinClip];
        uint yWinClip = db[DbYWinClip];
        uint zOffset = db[DbZOffset];
        uint zClip = db[DbZClip];
        bool blendEnabled = (userGenCtrl & DbUserGenCtrlBlendEn) != 0
            && (masterMode & MasterModeDblend) == 0;
        bool destOutEn = (db[DbSuperGenCtrl] & DbSuperGenCtrlDestOutEn) != 0;
        uint winClipEn = userGenCtrl & (DbUserGenCtrlWClipInEn | DbUserGenCtrlWClipOutEn);
        bool ditherEnabled = (userGenCtrl & DbUserGenCtrlDitherEn) != 0;
        bool zEnabled = (masterMode & MasterModeDzbuf) == 0
            && (userGenCtrl & DbUserGenCtrlZBufEn) != 0;
        uint discardCtrl = db[DbDiscardCtrl];
        bool dst32 = (db[DbDstCtrl] & DbDestCntl32Bpp) != 0;
        uint destOutMask = userGenCtrl & DbUserGenCtrlDestOutMask;
        uint srcCtrl = db[DbSrcCtrl];
        uint srcMultCntl = db[DbSrcMultCntl];
        uint txtMultCntl = db[DbTxtMultCntl];
        uint aluCtrl = db[DbAluCtrl];
        uint dstAlphaCtrl = db[DbDstAlphaCtrl];
        uint srcAlphaCtrl = db[DbSrcAlphaCtrl];
        bool srcRead = (userGenCtrl & DbUserGenCtrlSrcInEn) != 0;
        bool fastBlend = blendEnabled
            && !ditherEnabled
            && destOutEn
            && destOutMask == 0xFu
            && txtMultCntl == 0
            && srcAlphaCtrl == 0
            && dstAlphaCtrl == 0
            && aluCtrl == 0
            && db[DbSsbDsbCtrl] == 5
            && (srcMultCntl == 0x2u || srcMultCntl == 0x20u || srcMultCntl == 0x42u)
            && (srcMultCntl != 0x42u || !srcRead);
        byte fastMode = 2;
        if (blendEnabled)
        {
            if (fastBlend)
            {
                fastMode = 3;
            }
        }
        else if (destOutEn)
        {
            bool simple = !ditherEnabled && !zEnabled && winClipEn == 0 && discardCtrl == 0;
            fastMode = dst32
                ? (simple ? (byte)4 : (byte)5)
                : (simple ? (byte)0 : (byte)1);
        }

        uint ditherMatA = db[DbDitherMatA];
        uint ditherMatB = db[DbDitherMatB];
        uint txtCoef0 = db[DbTxtCoefConst0];
        uint txtCoef1 = db[DbTxtCoefConst1];
        uint srcCoef0 = db[DbSrcCoefConst0];
        uint srcCoef1 = db[DbSrcCoefConst1];
        uint dstAlphaConst = db[DbDstAlphaConst];
        uint ssbDsbCtrl = db[DbSsbDsbCtrl];
        uint aluFinal = aluCtrl & DbAluCntlFinalDivideMask;
        return new DestinationPipeline
        {
            BlendEnabled = blendEnabled,
            DestOutMask = destOutMask,
            DestOutEn = destOutEn,
            FbClipX = (fbClip & DbFbClipXMask) >> DbFbClipXShift,
            FbClipY = fbClip & DbFbClipYMask,
            WinClipEn = winClipEn,
            XMin = (xWinClip & DbXWinClipXMinMask) >> DbXWinClipXMinShift,
            XMax = xWinClip & DbXWinClipXMaxMask,
            YMin = (yWinClip & DbYWinClipYMinMask) >> DbYWinClipYMinShift,
            YMax = yWinClip & DbYWinClipYMaxMask,
            DitherEnabled = ditherEnabled,
            DitherBits = PackDitherBits(ditherMatA, ditherMatB),
            ZEnabled = zEnabled,
            ZOutEn = (userGenCtrl & DbUserGenCtrlZOutEn) != 0,
            ZOffX = SignExtend12((zOffset & DbZOffsXMask) >> DbZOffsXShift),
            ZOffY = SignExtend12(zOffset & DbZOffsYMask),
            ZClipX = (zClip & DbZClipXMask) >> DbZClipXShift,
            ZClipY = zClip & DbZClipYMask,
            ZBaseAddr = db[DbZBaseAddr],
            DstStride = db[DbDstXStride],
            ZCtrl = db[DbZCtrl],
            DiscardCtrl = discardCtrl,
            Dst32 = dst32,
            DstBase = db[DbDstBaseAddr],
            AlphaCtrl = srcAlphaCtrl,
            FastMode = fastMode,
            SrcRead = srcRead,
            Src32 = (srcCtrl & DbSrcCntl32Bpp) != 0,
            SrcMsbRep = (srcCtrl & DbSrcCntlMsbRep) != 0,
            SrcConstantPath = srcMultCntl == 0x42u,
            SrcBaseAddr = db[DbSrcBaseAddr],
            SrcStride = db[DbSrcXStride],
            SrcOffX = SignExtend12((db[DbSrcOffset] & DbSrcOffsXMask) >> DbSrcOffsXShift),
            SrcOffY = SignExtend12(db[DbSrcOffset] & DbSrcOffsYMask),
            ConstIn = db[DbConstIn],
            SrcCoefConst0 = srcCoef0,
            SrcCoefConst1 = srcCoef1,
            SrcMultKind = srcMultCntl == 0x20u ? (byte)2 : (byte)1,
            WinClipIn = (userGenCtrl & DbUserGenCtrlWClipInEn) != 0,
            WinClipOut = (userGenCtrl & DbUserGenCtrlWClipOutEn) != 0,
            DiscardZClip = (discardCtrl & DbDiscardCtrlZClipDisEn) != 0,
            DiscardSsb = (discardCtrl & DbDiscardCtrlSsbDisEn) != 0,
            DiscardA = (discardCtrl & DbDiscardCtrlAdisEn) != 0,
            DiscardRgb = (discardCtrl & DbDiscardCtrlRgbDisEn) != 0,
            SrcInSel = (srcMultCntl & DbSrcMultCntlInSelMask) >> DbSrcMultCntlInSelShift,
            SrcRJust = (srcMultCntl & DbSrcMultCntlSrcRJust) != 0,
            TxtInSel = (txtMultCntl & DbTxtMultCntlInSelMask) >> DbTxtMultCntlInSelShift,
            TxtRJust = (txtMultCntl & DbTxtMultCntlTxtRJust) != 0,
            SrcCoefSel = (srcMultCntl & DbSrcMultCntlCoefSelMask) >> DbSrcMultCntlCoefSelShift,
            SrcCoefCmp = (srcMultCntl & DbSrcMultCntlSrcCoefCmp) != 0,
            SrcConstCntl = (srcMultCntl & DbSrcMultCntlSrcConstCntlMask) >> DbSrcMultCntlSrcConstCntlShift,
            TxtCoefSel = (txtMultCntl & DbTxtMultCntlCoefSelMask) >> DbTxtMultCntlCoefSelShift,
            TxtCoefCmp = (txtMultCntl & DbTxtMultCntlTxtCoefCmp) != 0,
            TxtConstCntl = (txtMultCntl & DbTxtMultCntlTxtConstCntlMask) >> DbTxtMultCntlTxtConstCntlShift,
            DstAdestSel = dstAlphaCtrl & DbDstAlphaCtrlAdestSelMask,
            DstAdestConstCntl = (dstAlphaCtrl & DbDstAlphaCtrlAdestConstCntlMask) >> DbDstAlphaCtrlAdestConstCntlShift,
            DstAlphaConst0 = (byte)((dstAlphaConst & DbDstAlphaConstConst0Mask) >> DbDstAlphaConstConst0Shift),
            DstAlphaConst1 = (byte)(dstAlphaConst & DbDstAlphaConstConst1Mask),
            DsbSel = ssbDsbCtrl & DbSsbDsbCtrlDsbSelMask,
            DsbConst = (byte)((ssbDsbCtrl & DbSsbDsbCtrlDsbConst) >> 2),
            AluOp = (byte)((aluCtrl & DbAluCntlAluOpMask) >> DbAluCntlAluOpShift),
            AluShift = aluFinal switch
            {
                1 => 1,
                2 => 2,
                3 => 3,
                7 => -1,
                6 => -2,
                5 => -3,
                _ => 0,
            },
            TxtCoefB0 = (byte)(txtCoef0 & 0xFFu),
            TxtCoefB1 = (byte)(txtCoef1 & 0xFFu),
            TxtCoefG0 = (byte)((txtCoef0 >> 8) & 0xFFu),
            TxtCoefG1 = (byte)((txtCoef1 >> 8) & 0xFFu),
            TxtCoefR0 = (byte)((txtCoef0 >> 16) & 0xFFu),
            TxtCoefR1 = (byte)((txtCoef1 >> 16) & 0xFFu),
            SrcCoefB0 = (byte)(srcCoef0 & 0xFFu),
            SrcCoefB1 = (byte)(srcCoef1 & 0xFFu),
            SrcCoefG0 = (byte)((srcCoef0 >> 8) & 0xFFu),
            SrcCoefG1 = (byte)((srcCoef1 >> 8) & 0xFFu),
            SrcCoefR0 = (byte)((srcCoef0 >> 16) & 0xFFu),
            SrcCoefR1 = (byte)((srcCoef1 >> 16) & 0xFFu),
        };
    }

    private static ulong PackDitherBits(uint matA, uint matB)
    {
        ulong bits = 0;
        for (uint y = 0; y < 4; y++)
        {
            for (uint x = 0; x < 4; x++)
            {
                uint mat = (y & 2u) != 0 ? matB : matA;
                uint idx = 7u ^ (((y & 1u) << 2) | x);
                byte val = (byte)((mat >> (int)(idx * 4u)) & 0xFu);
                bits |= (ulong)val << (int)(((y << 4) | (x << 2)));
            }
        }

        return bits;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte DitherAt(in DestinationPipeline cfg, uint x, uint y)
    {
        uint shift = ((y & 3u) << 4) | ((x & 3u) << 2);
        return (byte)((cfg.DitherBits >> (int)shift) & 0xFu);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte SelectAlphaValue(uint alphaCtrl, byte tiAlpha, byte previous)
    {
        if (alphaCtrl == 0)
        {
            return tiAlpha;
        }

        uint alphaSelect = tiAlpha == 0
            ? (alphaCtrl >> 4) & 3u
            : tiAlpha == 255 ? alphaCtrl & 3u : (alphaCtrl >> 2) & 3u;
        return alphaSelect switch
        {
            0 => tiAlpha,
            1 => 255,
            2 => 0,
            _ => previous,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlend(in DestinationPipeline cfg, uint x, uint y, uint w, Rgba tiColor, byte ssb, ref uint status)
    {
        _dbStateX = x;
        _dbStateY = y;
        _dbStateTi = tiColor;
        _dbStateSsb = ssb;

        bool fbclipdis = (x >= cfg.FbClipX) || (y >= cfg.FbClipY);
        if (fbclipdis)
        {
            status |= DbStatusFbClip;
        }

        bool winclipdis = false;
        if (cfg.WinClipEn != 0)
        {
            bool inside = (x >= cfg.XMin) && (x < cfg.XMax) && (y >= cfg.YMin) && (y < cfg.YMax);
            winclipdis = (cfg.WinClipIn && inside) || (cfg.WinClipOut && !inside);
            if (winclipdis)
            {
                status |= DbStatusWinClip;
            }
        }

        if (cfg.BlendEnabled)
        {
            SelectSrcPixel(in cfg);
            SelectTexPixel(in cfg);
            SelectAlphaDsb(in cfg);
            _dbStateBlend.B = ColorBlend(
                in cfg,
                _dbStateTexPath.B,
                _dbStateTi.B,
                _dbStateSrcPath.B,
                _dbStateSrc.B,
                cfg.TxtCoefB0,
                cfg.TxtCoefB1,
                cfg.SrcCoefB0,
                cfg.SrcCoefB1);
            _dbStateBlend.G = ColorBlend(
                in cfg,
                _dbStateTexPath.G,
                _dbStateTi.G,
                _dbStateSrcPath.G,
                _dbStateSrc.G,
                cfg.TxtCoefG0,
                cfg.TxtCoefG1,
                cfg.SrcCoefG0,
                cfg.SrcCoefG1);
            _dbStateBlend.R = ColorBlend(
                in cfg,
                _dbStateTexPath.R,
                _dbStateTi.R,
                _dbStateSrcPath.R,
                _dbStateSrc.R,
                cfg.TxtCoefR0,
                cfg.TxtCoefR1,
                cfg.SrcCoefR0,
                cfg.SrcCoefR1);
        }
        else
        {
            _dbStateTexPath.A = SelectAlphaValue(cfg.AlphaCtrl, tiColor.A, _dbStateTexPath.A);
            _dbStateDst.A = _dbStateTexPath.A;
            _dbStateDsb = ssb;
            _dbStateBlend.R = tiColor.R;
            _dbStateBlend.G = tiColor.G;
            _dbStateBlend.B = tiColor.B;
        }

        if (cfg.DitherEnabled)
        {
            byte val = DitherAt(in cfg, x, y);
            _dbStateDst.R = Dither(_dbStateBlend.R, val);
            _dbStateDst.G = Dither(_dbStateBlend.G, val);
            _dbStateDst.B = Dither(_dbStateBlend.B, val);
        }
        else
        {
            _dbStateDst.R = _dbStateBlend.R;
            _dbStateDst.G = _dbStateBlend.G;
            _dbStateDst.B = _dbStateBlend.B;
        }

        bool zclip = false;
        uint zaddr = 0;
        if (cfg.ZEnabled)
        {
            int xOffs = unchecked(cfg.ZOffX + (int)x);
            int yOffs = unchecked(cfg.ZOffY + (int)y);
            zclip = (xOffs < 0)
                || (yOffs < 0)
                || (unchecked((uint)xOffs) >= cfg.ZClipX)
                || (unchecked((uint)yOffs) >= cfg.ZClipY);
            zaddr = unchecked(
                cfg.ZBaseAddr
                + ((unchecked((uint)xOffs) + (unchecked((uint)yOffs) * cfg.DstStride)) * 2u));
        }

        bool zclipdis = zclip && cfg.DiscardZClip;
        if (zclipdis)
        {
            status |= DbStatusZClip;
        }

        bool zpixout;
        bool zbufout;
        if (cfg.ZEnabled && !zclip)
        {
            _statZBufferLoads++;
            int zdiff = unchecked((int)(w - ReadBus16(zaddr)));
            if (zdiff > 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZFuncOutGt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutGt) != 0;
                status |= DbStatusZFuncGt;
            }
            else if (zdiff == 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutEq) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutEq) != 0;
                status |= DbStatusZFuncEq;
            }
            else
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutLt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutLt) != 0;
                status |= DbStatusZFuncLt;
            }
        }
        else
        {
            zpixout = true;
            zbufout = false;
        }

        bool ssbdis = ((cfg.DiscardCtrl & DbDiscardCtrlSsbDisEn) != 0) && (_dbStateSsb == 0);
        bool adis = ((cfg.DiscardCtrl & DbDiscardCtrlAdisEn) != 0) && (_dbStateDst.A == 0);
        bool rgbdis = ((cfg.DiscardCtrl & DbDiscardCtrlRgbDisEn) != 0)
            && (_dbStateDst.R == 0)
            && (_dbStateDst.G == 0)
            && (_dbStateDst.B == 0);
        bool dis = fbclipdis || winclipdis || zclipdis || ssbdis || adis || rgbdis;

        if (!dis)
        {
            if (zbufout && cfg.ZOutEn)
            {
                _statZBufferStores++;
                WriteBus16(zaddr, (ushort)(w & 0xFFFFu));
            }

            if (zpixout && cfg.DestOutEn)
            {
                WriteDstPixel(in cfg, x, y);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlendSimpleZClip(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        uint w,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        bool fbclipdis = (x >= cfg.FbClipX) || (y >= cfg.FbClipY);
        if (fbclipdis)
        {
            status |= DbStatusFbClip;
        }

        bool winclipdis = false;
        if (cfg.WinClipEn != 0)
        {
            bool inside = (x >= cfg.XMin) && (x < cfg.XMax) && (y >= cfg.YMin) && (y < cfg.YMax);
            winclipdis = (cfg.WinClipIn && inside) || (cfg.WinClipOut && !inside);
            if (winclipdis)
            {
                status |= DbStatusWinClip;
            }
        }

        byte texA = SelectAlphaValue(cfg.AlphaCtrl, tiColor.A, _dbStateTexPath.A);
        _dbStateTexPath.A = texA;

        byte red = tiColor.R;
        byte green = tiColor.G;
        byte blue = tiColor.B;
        if (cfg.DitherEnabled)
        {
            byte val = DitherAt(in cfg, x, y);
            red = Dither(red, val);
            green = Dither(green, val);
            blue = Dither(blue, val);
        }

        bool zclip = false;
        uint zaddr = 0;
        if (cfg.ZEnabled)
        {
            int xOffs = unchecked(cfg.ZOffX + (int)x);
            int yOffs = unchecked(cfg.ZOffY + (int)y);
            zclip = (xOffs < 0)
                || (yOffs < 0)
                || (unchecked((uint)xOffs) >= cfg.ZClipX)
                || (unchecked((uint)yOffs) >= cfg.ZClipY);
            zaddr = unchecked(
                cfg.ZBaseAddr
                + ((unchecked((uint)xOffs) + (unchecked((uint)yOffs) * cfg.DstStride)) * 2u));
        }

        bool zclipdis = zclip && cfg.DiscardZClip;
        if (zclipdis)
        {
            status |= DbStatusZClip;
        }

        bool zpixout = true;
        bool zbufout = false;
        if (cfg.ZEnabled && !zclip)
        {
            _statZBufferLoads++;
            int zdiff = unchecked((int)(w - ReadBus16(zaddr)));
            if (zdiff > 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZFuncOutGt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutGt) != 0;
                status |= DbStatusZFuncGt;
            }
            else if (zdiff == 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutEq) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutEq) != 0;
                status |= DbStatusZFuncEq;
            }
            else
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutLt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutLt) != 0;
                status |= DbStatusZFuncLt;
            }
        }

        bool ssbdis = cfg.DiscardSsb && ssb == 0;
        bool adis = cfg.DiscardA && texA == 0;
        bool rgbdis = cfg.DiscardRgb
            && red == 0
            && green == 0
            && blue == 0;
        bool dis = fbclipdis || winclipdis || zclipdis || ssbdis || adis || rgbdis;

        if (!dis)
        {
            if (zbufout && cfg.ZOutEn)
            {
                _statZBufferStores++;
                WriteBus16(zaddr, (ushort)(w & 0xFFFFu));
            }

            if (zpixout && cfg.DestOutEn)
            {
                WriteDstPixel16(cfg, x, y, red, green, blue, ssb);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlendSimpleZClip32(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        uint w,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        bool fbclipdis = (x >= cfg.FbClipX) || (y >= cfg.FbClipY);
        if (fbclipdis)
        {
            status |= DbStatusFbClip;
        }

        bool winclipdis = false;
        if (cfg.WinClipEn != 0)
        {
            bool inside = (x >= cfg.XMin) && (x < cfg.XMax) && (y >= cfg.YMin) && (y < cfg.YMax);
            winclipdis = (cfg.WinClipIn && inside) || (cfg.WinClipOut && !inside);
            if (winclipdis)
            {
                status |= DbStatusWinClip;
            }
        }

        byte texA = SelectAlphaValue(cfg.AlphaCtrl, tiColor.A, _dbStateTexPath.A);
        _dbStateTexPath.A = texA;

        byte red = tiColor.R;
        byte green = tiColor.G;
        byte blue = tiColor.B;
        if (cfg.DitherEnabled)
        {
            byte val = DitherAt(in cfg, x, y);
            red = Dither(red, val);
            green = Dither(green, val);
            blue = Dither(blue, val);
        }

        bool zclip = false;
        uint zaddr = 0;
        if (cfg.ZEnabled)
        {
            int xOffs = unchecked(cfg.ZOffX + (int)x);
            int yOffs = unchecked(cfg.ZOffY + (int)y);
            zclip = (xOffs < 0)
                || (yOffs < 0)
                || (unchecked((uint)xOffs) >= cfg.ZClipX)
                || (unchecked((uint)yOffs) >= cfg.ZClipY);
            zaddr = unchecked(
                cfg.ZBaseAddr
                + ((unchecked((uint)xOffs) + (unchecked((uint)yOffs) * cfg.DstStride)) * 2u));
        }

        bool zclipdis = zclip && cfg.DiscardZClip;
        if (zclipdis)
        {
            status |= DbStatusZClip;
        }

        bool zpixout = true;
        bool zbufout = false;
        if (cfg.ZEnabled && !zclip)
        {
            _statZBufferLoads++;
            int zdiff = unchecked((int)(w - ReadBus16(zaddr)));
            if (zdiff > 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZFuncOutGt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutGt) != 0;
                status |= DbStatusZFuncGt;
            }
            else if (zdiff == 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutEq) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutEq) != 0;
                status |= DbStatusZFuncEq;
            }
            else
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutLt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutLt) != 0;
                status |= DbStatusZFuncLt;
            }
        }

        bool ssbdis = cfg.DiscardSsb && ssb == 0;
        bool adis = cfg.DiscardA && texA == 0;
        bool rgbdis = cfg.DiscardRgb
            && red == 0
            && green == 0
            && blue == 0;
        bool dis = fbclipdis || winclipdis || zclipdis || ssbdis || adis || rgbdis;

        if (!dis)
        {
            if (zbufout && cfg.ZOutEn)
            {
                _statZBufferStores++;
                WriteBus16(zaddr, (ushort)(w & 0xFFFFu));
            }

            if (zpixout && cfg.DestOutEn)
            {
                WriteDstPixel32(cfg, x, y, red, green, blue, ssb, texA);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteDstPixel16(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        byte red,
        byte green,
        byte blue,
        byte ssb)
    {
        uint mask = cfg.DestOutMask;
        uint dstAddr = unchecked(cfg.DstBase + (((y * cfg.DstStride) + x) * 2u));
        if (mask == 0xFu)
        {
            ushort full = (ushort)((ssb << 15) | ((red >> 3) << 10) | ((green >> 3) << 5) | (blue >> 3));
            WriteBus16(dstAddr, full);
            _statPixelStores++;
            return;
        }

        ushort old = ReadBus16(dstAddr);
        byte sdsbA = (byte)((old >> 15) & 1u);
        byte sr = (byte)((old >> 10) & 0x1Fu);
        byte sg = (byte)((old >> 5) & 0x1Fu);
        byte sb = (byte)(old & 0x1Fu);
        ushort output = 0;
        output |= (ushort)(((mask & 8u) != 0 ? ssb : sdsbA) << 15);
        output |= (ushort)(((mask & 4u) != 0 ? red >> 3 : sr) << 10);
        output |= (ushort)(((mask & 2u) != 0 ? green >> 3 : sg) << 5);
        output |= (ushort)((mask & 1u) != 0 ? blue >> 3 : sb);
        WriteBus16(dstAddr, output);
        _statPixelStores++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteDstPixel32(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        byte red,
        byte green,
        byte blue,
        byte ssb,
        byte alpha)
    {
        uint mask = cfg.DestOutMask;
        uint dstAddr = unchecked(cfg.DstBase + (((y * cfg.DstStride) + x) * 4u));
        if (mask == 0xFu)
        {
            uint full = ((uint)((ssb << 7) | (alpha >> 1)) << 24)
                | ((uint)red << 16)
                | ((uint)green << 8)
                | blue;
            WriteBus32(dstAddr, full);
            _statPixelStores++;
            return;
        }

        uint old = ReadBus32(dstAddr);
        byte sdsbA = (byte)((old >> 24) & 0xFFu);
        byte sr = (byte)((old >> 16) & 0xFFu);
        byte sg = (byte)((old >> 8) & 0xFFu);
        byte sb = (byte)(old & 0xFFu);
        uint output = 0;
        output |= (uint)((mask & 8u) != 0 ? ((ssb << 7) | (alpha >> 1)) : sdsbA) << 24;
        output |= (uint)((mask & 4u) != 0 ? red : sr) << 16;
        output |= (uint)((mask & 2u) != 0 ? green : sg) << 8;
        output |= (mask & 1u) != 0 ? blue : sb;
        WriteBus32(dstAddr, output);
        _statPixelStores++;
    }

    private interface IDestinationBlendWriter
    {
        static abstract void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status);
    }

    private readonly struct DestinationBlendWriter0 : IDestinationBlendWriter
    {
        public static void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status)
        {
            _ = y;
            _ = w;
            engine.DestinationBlendFast0(in cfg, x, y, tiColor, ssb, ref status);
        }
    }

    private readonly struct DestinationBlendWriter1 : IDestinationBlendWriter
    {
        public static void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status)
        {
            engine.DestinationBlendSimpleZClip(in cfg, x, y, w, tiColor, ssb, ref status);
        }
    }

    private readonly struct DestinationBlendWriter3 : IDestinationBlendWriter
    {
        public static void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status)
        {
            engine.DestinationBlendFastBlend(in cfg, x, y, w, tiColor, ssb, ref status);
        }
    }

    private readonly struct DestinationBlendWriter4 : IDestinationBlendWriter
    {
        public static void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status)
        {
            _ = w;
            engine.DestinationBlendFast0Dst32(in cfg, x, y, tiColor, ssb, ref status);
        }
    }

    private readonly struct DestinationBlendWriter5 : IDestinationBlendWriter
    {
        public static void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status)
        {
            engine.DestinationBlendSimpleZClip32(in cfg, x, y, w, tiColor, ssb, ref status);
        }
    }

    private readonly struct DestinationBlendWriterGeneral : IDestinationBlendWriter
    {
        public static void Write(
            M2TriangleEngine engine,
            in DestinationPipeline cfg,
            uint x,
            uint y,
            uint w,
            Rgba tiColor,
            byte ssb,
            ref uint status)
        {
            engine.DestinationBlend(in cfg, x, y, w, tiColor, ssb, ref status);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DestinationBlendFastDispatch(
        in DestinationPipeline cfg,
        byte fastMode,
        uint x,
        uint y,
        uint w,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        if (fastMode == 1)
        {
            DestinationBlendSimpleZClip(in cfg, x, y, w, tiColor, ssb, ref status);
        }
        else if (fastMode == 3)
        {
            DestinationBlendFastBlend(in cfg, x, y, w, tiColor, ssb, ref status);
        }
        else if (fastMode == 0)
        {
            DestinationBlendFast0(in cfg, x, y, tiColor, ssb, ref status);
        }
        else
        {
            DestinationBlendFallback(in cfg, fastMode, x, y, w, tiColor, ssb, ref status);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlendFallback(
        in DestinationPipeline cfg,
        byte fastMode,
        uint x,
        uint y,
        uint w,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        if (fastMode == 5)
        {
            DestinationBlendSimpleZClip32(in cfg, x, y, w, tiColor, ssb, ref status);
        }
        else if (fastMode == 4)
        {
            DestinationBlendFast0Dst32(in cfg, x, y, tiColor, ssb, ref status);
        }
        else
        {
            DestinationBlend(in cfg, x, y, w, tiColor, ssb, ref status);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlendFast0(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        if (x >= cfg.FbClipX || y >= cfg.FbClipY)
        {
            status |= DbStatusFbClip;
            return;
        }

        _dbStateTexPath.A = SelectAlphaValue(cfg.AlphaCtrl, tiColor.A, _dbStateTexPath.A);
        WriteDstPixel16(cfg, x, y, tiColor.R, tiColor.G, tiColor.B, ssb);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlendFast0Dst32(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        if (x >= cfg.FbClipX || y >= cfg.FbClipY)
        {
            status |= DbStatusFbClip;
            return;
        }

        byte texA = SelectAlphaValue(cfg.AlphaCtrl, tiColor.A, _dbStateTexPath.A);
        _dbStateTexPath.A = texA;
        WriteDstPixel32(cfg, x, y, tiColor.R, tiColor.G, tiColor.B, ssb, texA);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlendFastBlend(
        in DestinationPipeline cfg,
        uint x,
        uint y,
        uint w,
        Rgba tiColor,
        byte ssb,
        ref uint status)
    {
        bool fbclipdis = (x >= cfg.FbClipX) || (y >= cfg.FbClipY);
        if (fbclipdis)
        {
            status |= DbStatusFbClip;
        }

        bool winclipdis = false;
        if (cfg.WinClipEn != 0)
        {
            bool inside = (x >= cfg.XMin) && (x < cfg.XMax) && (y >= cfg.YMin) && (y < cfg.YMax);
            winclipdis = (cfg.WinClipIn && inside) || (cfg.WinClipOut && !inside);
            if (winclipdis)
            {
                status |= DbStatusWinClip;
            }
        }

        byte sr = 0;
        byte sg = 0;
        byte sb = 0;
        if (cfg.SrcConstantPath)
        {
            uint cnst = cfg.ConstIn;
            sr = (byte)((cnst >> 16) & 0xFFu);
            sg = (byte)((cnst >> 8) & 0xFFu);
            sb = (byte)(cnst & 0xFFu);
        }
        else if (cfg.SrcRead)
        {
            int xOffs = unchecked(cfg.SrcOffX + (int)x);
            int yOffs = unchecked(cfg.SrcOffY + (int)y);
            uint addr = unchecked(
                (unchecked((uint)yOffs) * cfg.SrcStride) + unchecked((uint)xOffs));
            if (cfg.Src32)
            {
                uint srcVal = ReadBus32(unchecked(cfg.SrcBaseAddr + (addr * 4u)));
                sr = (byte)((srcVal >> 16) & 0xFFu);
                sg = (byte)((srcVal >> 8) & 0xFFu);
                sb = (byte)(srcVal & 0xFFu);
            }
            else
            {
                uint srcVal = ReadBus16(unchecked(cfg.SrcBaseAddr + (addr * 2u)));
                byte r = (byte)(((srcVal >> 10) & 0x1Fu) << 3);
                byte g = (byte)(((srcVal >> 5) & 0x1Fu) << 3);
                byte b = (byte)((srcVal & 0x1Fu) << 3);
                if (cfg.SrcMsbRep)
                {
                    r = (byte)(r | (r >> 5));
                    g = (byte)(g | (g >> 5));
                    b = (byte)(b | (b >> 5));
                }

                sr = r;
                sg = g;
                sb = b;
            }

            _statPixelLoads++;
        }

        uint tcoef = tiColor.A;
        byte ro;
        byte go;
        byte bo;
        if (cfg.SrcMultKind == 2)
        {
            uint cnst0 = cfg.SrcCoefConst0;
            uint cnst1 = cfg.SrcCoefConst1;
            byte c0b = (byte)(cnst0 & 0xFFu);
            byte c0g = (byte)((cnst0 >> 8) & 0xFFu);
            byte c0r = (byte)((cnst0 >> 16) & 0xFFu);
            byte c1b = (byte)(cnst1 & 0xFFu);
            byte c1g = (byte)((cnst1 >> 8) & 0xFFu);
            byte c1r = (byte)((cnst1 >> 16) & 0xFFu);
            bool useConst1 = ssb != 0;
            ro = BlendFastChannel(tiColor.R, sr, tcoef, useConst1 ? c1r : c0r);
            go = BlendFastChannel(tiColor.G, sg, tcoef, useConst1 ? c1g : c0g);
            bo = BlendFastChannel(tiColor.B, sb, tcoef, useConst1 ? c1b : c0b);
        }
        else
        {
            byte scoef = unchecked((byte)~tiColor.A);
            ro = BlendFastChannel(tiColor.R, sr, tcoef, scoef);
            go = BlendFastChannel(tiColor.G, sg, tcoef, scoef);
            bo = BlendFastChannel(tiColor.B, sb, tcoef, scoef);
        }

        _dbStateTexPath.A = tiColor.A;

        bool zclip = false;
        uint zaddr = 0;
        if (cfg.ZEnabled)
        {
            int xOffs = unchecked(cfg.ZOffX + (int)x);
            int yOffs = unchecked(cfg.ZOffY + (int)y);
            zclip = (xOffs < 0)
                || (yOffs < 0)
                || (unchecked((uint)xOffs) >= cfg.ZClipX)
                || (unchecked((uint)yOffs) >= cfg.ZClipY);
            zaddr = unchecked(
                cfg.ZBaseAddr
                + ((unchecked((uint)xOffs) + (unchecked((uint)yOffs) * cfg.DstStride)) * 2u));
        }

        bool zclipdis = zclip && cfg.DiscardZClip;
        if (zclipdis)
        {
            status |= DbStatusZClip;
        }

        bool zpixout = true;
        bool zbufout = false;
        if (cfg.ZEnabled && !zclip)
        {
            _statZBufferLoads++;
            int zdiff = unchecked((int)(w - ReadBus16(zaddr)));
            if (zdiff > 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZFuncOutGt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutGt) != 0;
                status |= DbStatusZFuncGt;
            }
            else if (zdiff == 0)
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutEq) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutEq) != 0;
                status |= DbStatusZFuncEq;
            }
            else
            {
                zpixout = (cfg.ZCtrl & DbZCtrlZPixOutLt) != 0;
                zbufout = (cfg.ZCtrl & DbZCtrlZBufOutLt) != 0;
                status |= DbStatusZFuncLt;
            }
        }

        bool ssbdis = cfg.DiscardSsb && ssb == 0;
        bool adis = cfg.DiscardA && tiColor.A == 0;
        bool rgbdis = cfg.DiscardRgb
            && ro == 0
            && go == 0
            && bo == 0;
        bool dis = fbclipdis || winclipdis || zclipdis || ssbdis || adis || rgbdis;

        if (!dis)
        {
            if (zbufout && cfg.ZOutEn)
            {
                _statZBufferStores++;
                WriteBus16(zaddr, (ushort)(w & 0xFFFFu));
            }

            if (zpixout && cfg.DestOutEn)
            {
                if (cfg.Dst32)
                {
                    uint dstAddr = unchecked(
                        cfg.DstBase
                        + ((((y * cfg.DstStride) + x) * 4u)));
                    uint output = ((uint)(0x80u | (tiColor.A >> 1)) << 24)
                        | ((uint)ro << 16)
                        | ((uint)go << 8)
                        | bo;
                    WriteBus32(dstAddr, output);
                }
                else
                {
                    uint dstAddr = unchecked(
                        cfg.DstBase
                        + ((((y * cfg.DstStride) + x) * 2u)));
                    ushort output = (ushort)(
                        (1u << 15)
                        | ((uint)(ro >> 3) << 10)
                        | ((uint)(go >> 3) << 5)
                        | (uint)(bo >> 3));
                    WriteBus16(dstAddr, output);
                }

                _statPixelStores++;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte BlendFastChannel(byte ct, byte cs, uint tcoef, uint scoef)
    {
        uint tm;
        if (tcoef == 255)
        {
            tm = ct;
        }
        else if (ct == 255)
        {
            tm = tcoef;
        }
        else
        {
            tm = (tcoef * ct) >> 8;
        }

        uint sm;
        if (scoef == 255)
        {
            sm = cs;
        }
        else if (cs == 255)
        {
            sm = scoef;
        }
        else
        {
            sm = (scoef * cs) >> 8;
        }

        uint sum = tm + sm;
        return unchecked((byte)(sum > 255 ? 255 : sum));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SelectSrcPixel(in DestinationPipeline cfg)
    {
        if (cfg.SrcRead && cfg.BlendEnabled)
        {
            int xOffs = unchecked(cfg.SrcOffX + (int)_dbStateX);
            int yOffs = unchecked(cfg.SrcOffY + (int)_dbStateY);
            uint addr = unchecked((unchecked((uint)yOffs) * cfg.SrcStride) + unchecked((uint)xOffs));
            if (cfg.Src32)
            {
                uint srcAddr = unchecked(cfg.SrcBaseAddr + (addr * 4u));
                uint srcVal = ReadBus32(srcAddr);
                byte alpha = (byte)(((srcVal >> 24) & 0x7Fu) << 1);
                if (cfg.SrcMsbRep)
                {
                    alpha = (byte)(alpha | ((alpha >> 6) & 1));
                }

                _dbStateSrc.A = alpha;
                _dbStateSrc.R = (byte)((srcVal >> 16) & 0xFFu);
                _dbStateSrc.G = (byte)((srcVal >> 8) & 0xFFu);
                _dbStateSrc.B = (byte)(srcVal & 0xFFu);
                _dbStateDsb = (byte)((srcVal >> 31) & 1u);
            }
            else
            {
                uint srcAddr = unchecked(cfg.SrcBaseAddr + (addr * 2u));
                uint srcVal = ReadBus16(srcAddr);
                byte red = (byte)((srcVal >> 10) & 0x1Fu);
                byte green = (byte)((srcVal >> 5) & 0x1Fu);
                byte blue = (byte)(srcVal & 0x1Fu);
                byte alpha = 0;
                byte dsb = unchecked((byte)(srcVal & 0x8000u));
                red = (byte)(red << 3);
                green = (byte)(green << 3);
                blue = (byte)(blue << 3);
                if (cfg.SrcMsbRep)
                {
                    red = (byte)(red | (red >> 5));
                    green = (byte)(green | (green >> 5));
                    blue = (byte)(blue | (blue >> 5));
                }

                _dbStateSrc.R = red;
                _dbStateSrc.G = green;
                _dbStateSrc.B = blue;
                _dbStateSrc.A = alpha;
                _dbStateDsb = dsb;
            }

            _statPixelLoads++;
        }
        else
        {
            _dbStateDsb = 0;
            _dbStateSrc.R = 0;
            _dbStateSrc.G = 0;
            _dbStateSrc.B = 0;
            _dbStateSrc.A = 0;
        }

        switch (cfg.SrcInSel)
        {
            case DbSrcMultCntlInSelSrc:
                _dbStateSrcPath.R = _dbStateSrc.R;
                _dbStateSrcPath.G = _dbStateSrc.G;
                _dbStateSrcPath.B = _dbStateSrc.B;
                break;
            case DbSrcMultCntlInSelConstant:
                {
                    uint cnst = cfg.ConstIn;
                    _dbStateSrcPath.R = (byte)((cnst >> 16) & 0xFFu);
                    _dbStateSrcPath.G = (byte)((cnst >> 8) & 0xFFu);
                    _dbStateSrcPath.B = (byte)(cnst & 0xFFu);
                    break;
                }
            case DbSrcMultCntlInSelCompCti:
                _dbStateSrcPath.R = unchecked((byte)~_dbStateTi.R);
                _dbStateSrcPath.G = unchecked((byte)~_dbStateTi.G);
                _dbStateSrcPath.B = unchecked((byte)~_dbStateTi.B);
                break;
            case DbSrcMultCntlInSelTexAlpha:
                _dbStateSrcPath.R = _dbStateSrc.A;
                _dbStateSrcPath.G = _dbStateSrc.A;
                _dbStateSrcPath.B = _dbStateSrc.A;
                break;
        }

        if (cfg.SrcRJust)
        {
            _dbStateSrcPath.R = (byte)(_dbStateSrcPath.R >> 3);
            _dbStateSrcPath.G = (byte)(_dbStateSrcPath.G >> 3);
            _dbStateSrcPath.B = (byte)(_dbStateSrcPath.B >> 3);
        }

        _dbStateSrcPath.A = _dbStateSrc.A;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SelectTexPixel(in DestinationPipeline cfg)
    {
        _dbStateTexPath.A = SelectAlphaValue(cfg.AlphaCtrl, _dbStateTi.A, _dbStateTexPath.A);

        switch (cfg.TxtInSel)
        {
            case DbTxtMultCntlInSelCti:
                _dbStateTexPath.R = _dbStateTi.R;
                _dbStateTexPath.G = _dbStateTi.G;
                _dbStateTexPath.B = _dbStateTi.B;
                break;
            case DbTxtMultCntlInSelConstant:
                {
                    uint cnst = cfg.ConstIn;
                    _dbStateTexPath.R = (byte)((cnst >> 16) & 0xFFu);
                    _dbStateTexPath.G = (byte)((cnst >> 8) & 0xFFu);
                    _dbStateTexPath.B = (byte)(cnst & 0xFFu);
                    break;
                }
            case DbTxtMultCntlInSelCompSrc:
                _dbStateTexPath.R = unchecked((byte)~_dbStateSrc.R);
                _dbStateTexPath.G = unchecked((byte)~_dbStateSrc.G);
                _dbStateTexPath.B = unchecked((byte)~_dbStateSrc.B);
                break;
            case DbTxtMultCntlInSelAti:
                _dbStateTexPath.R = _dbStateTi.A;
                _dbStateTexPath.G = _dbStateTi.A;
                _dbStateTexPath.B = _dbStateTi.A;
                break;
        }

        if (cfg.TxtRJust)
        {
            _dbStateTexPath.R = (byte)(_dbStateTexPath.R >> 3);
            _dbStateTexPath.G = (byte)(_dbStateTexPath.G >> 3);
            _dbStateTexPath.B = (byte)(_dbStateTexPath.B >> 3);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SelectAlphaDsb(in DestinationPipeline cfg)
    {
        if (cfg.BlendEnabled)
        {
            uint sel = 0;
            switch (cfg.DstAdestConstCntl)
            {
                case 0:
                    sel = _dbStateSsb;
                    break;
                case 1:
                    sel = _dbStateDsb;
                    break;
            }

            byte aconst = sel != 0 ? cfg.DstAlphaConst1 : cfg.DstAlphaConst0;
            switch (cfg.DstAdestSel)
            {
                case 0:
                    _dbStateDst.A = _dbStateTexPath.A;
                    break;
                case 1:
                    _dbStateDst.A = aconst;
                    break;
                case 2:
                    _dbStateDst.A = _dbStateSrcPath.A;
                    break;
                case 3:
                    _dbStateDst.A = _dbStateBlend.R;
                    break;
            }

            switch (cfg.DsbSel)
            {
                case DbSsbDsbCtrlDsbSelSsb:
                    _dbStateDsb = _dbStateSsb;
                    break;
                case DbSsbDsbCtrlDsbSelConstant:
                    _dbStateDsb = cfg.DsbConst;
                    break;
                case DbSsbDsbCtrlDsbSelSrc:
                    break;
            }
        }
        else
        {
            _dbStateDst.A = _dbStateTexPath.A;
            _dbStateDsb = _dbStateSsb;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte ColorBlend(
        in DestinationPipeline cfg,
        byte ct,
        byte cti,
        byte cs,
        byte csrc,
        byte dm10,
        byte dm11,
        byte dm20,
        byte dm21)
    {
        byte tcoef = GetTexCoef(in cfg, csrc, dm10, dm11);
        byte scoef = GetSrcCoef(in cfg, cti, dm20, dm21);
        uint tm;
        uint sm;
        if (tcoef == 255)
        {
            tm = ct;
        }
        else if (ct == 255)
        {
            tm = tcoef;
        }
        else
        {
            tm = (uint)(tcoef * ct) >> 8;
        }

        if (scoef == 255)
        {
            sm = cs;
        }
        else if (cs == 255)
        {
            sm = scoef;
        }
        else
        {
            sm = (uint)(scoef * cs) >> 8;
        }

        return AluCalc(in cfg, (ushort)tm, (ushort)sm);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte GetSrcCoef(in DestinationPipeline cfg, byte cti, byte dm2const0, byte dm2const1)
    {
        uint sel = 0;
        switch (cfg.SrcConstCntl)
        {
            case DbSrcMultCntlSrcConstCntlTexSsb:
                sel = _dbStateSsb;
                break;
            case DbSrcMultCntlSrcConstCntlSrcDsb:
                sel = _dbStateDsb;
                break;
        }

        byte cnst = sel != 0 ? dm2const1 : dm2const0;
        byte coef = 0;
        switch (cfg.SrcCoefSel)
        {
            case DbSrcMultCntlCoefSelAti:
                coef = _dbStateTexPath.A;
                break;
            case DbSrcMultCntlCoefSelAsrc:
                coef = _dbStateSrcPath.A;
                break;
            case DbSrcMultCntlCoefSelConstant:
                coef = cnst;
                break;
            case DbSrcMultCntlCoefSelCti:
                coef = cti;
                break;
        }

        return cfg.SrcCoefCmp ? unchecked((byte)~coef) : coef;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte GetTexCoef(in DestinationPipeline cfg, byte cs, byte dm1const0, byte dm1const1)
    {
        uint sel = 0;
        switch (cfg.TxtConstCntl)
        {
            case DbTxtMultCntlTxtConstCntlTexSsb:
                sel = _dbStateSsb;
                break;
            case DbTxtMultCntlTxtConstCntlSrcDsb:
                sel = _dbStateDsb;
                break;
        }

        byte cnst = sel != 0 ? dm1const1 : dm1const0;
        byte coef = 0;
        switch (cfg.TxtCoefSel)
        {
            case DbTxtMultCntlCoefSelAti:
                coef = _dbStateTexPath.A;
                break;
            case DbTxtMultCntlCoefSelAsrc:
                coef = _dbStateSrcPath.A;
                break;
            case DbTxtMultCntlCoefSelConstant:
                coef = cnst;
                break;
            case DbTxtMultCntlCoefSelCsrc:
                coef = cs;
                break;
        }

        return cfg.TxtCoefCmp ? unchecked((byte)~coef) : coef;
    }

    private static readonly byte[] DitherTable = CreateDitherTable();

    private static byte[] CreateDitherTable()
    {
        var table = new byte[16 * 256];
        for (int d = 0; d < 16; d++)
        {
            int signValue = (d & 8) != 0 ? -8 + (d & 7) : d;
            for (int input = 0; input < 256; input++)
            {
                int result = input + signValue;
                if (result > 255)
                {
                    result = 255;
                }
                else if (result < 0)
                {
                    result = 0;
                }

                table[(d << 8) | input] = (byte)result;
            }
        }

        return table;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Dither(byte input, byte ditherValue)
    {
        return DitherTable[((ditherValue & 0xFu) << 8) | input];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte AluCalc(in DestinationPipeline cfg, ushort a, ushort b)
    {
        int result = 0;
        uint carry = 0;
        uint borrow = 0;
        uint cntl = cfg.AluOp;
        if ((cntl & 8) == 0)
        {
            if ((cntl & 4) == 0)
            {
                result = a + b;
            }
            else if ((cntl & 2) != 0)
            {
                result = b - a;
                if (result < 0)
                {
                    borrow = 1;
                }
            }
            else
            {
                result = a - b;
                if (result < 0)
                {
                    borrow = 1;
                }
            }
        }
        else
        {
            for (int i = 0; i < 8; i++)
            {
                int j = ((a & 1) * 2) + (b & 1);
                result >>= 1;
                result |= ((cntl >> j) & 1) != 0 ? 0x80 : 0;
                a >>= 1;
                b >>= 1;
            }
        }

        result &= 0x1FF;
        sbyte aluShift = cfg.AluShift;
        uint blendout;
        if (aluShift > 0)
        {
            blendout = unchecked((uint)result << aluShift);
        }
        else if (aluShift < 0)
        {
            blendout = unchecked((uint)result >> -aluShift);
        }
        else
        {
            blendout = unchecked((uint)result);
        }

        if (blendout > 255)
        {
            carry = 1;
        }

        if ((cntl & 8) == 0)
        {
            if ((cntl & 1) == 0)
            {
                blendout = carry != 0 ? 255u : blendout;
                blendout = borrow != 0 ? 0u : blendout;
            }
            else if ((cntl & 2) != 0)
            {
                blendout = carry != 0 ? 255u : blendout;
                blendout = borrow != 0 ? 0u : blendout;
            }
        }

        return (byte)(blendout & 0xFFu);
    }

    private void WriteDstPixel(in DestinationPipeline cfg, uint x, uint y)
    {
        uint mask = cfg.DestOutMask;
        if (cfg.Dst32)
        {
            uint dstAddr = unchecked(
                cfg.DstBase
                + (((y * cfg.DstStride) + x) * 4u));
            if (mask == 0xFu)
            {
                uint full = unchecked((uint)((_dbStateDsb << 7) | (_dbStateDst.A >> 1))) << 24
                    | ((uint)_dbStateDst.R << 16)
                    | ((uint)_dbStateDst.G << 8)
                    | _dbStateDst.B;
                WriteBus32(dstAddr, full);
            }
            else
            {
                uint old = ReadBus32(dstAddr);
                byte sdsbA = (byte)((old >> 24) & 0xFFu);
                byte sr = (byte)((old >> 16) & 0xFFu);
                byte sg = (byte)((old >> 8) & 0xFFu);
                byte sb = (byte)(old & 0xFFu);
                uint output = 0;
                output |= ((mask & 8u) != 0
                    ? unchecked((uint)((_dbStateDsb << 7) | (_dbStateDst.A >> 1)))
                    : sdsbA) << 24;
                output |= (uint)((mask & 4u) != 0 ? _dbStateDst.R : sr) << 16;
                output |= (uint)((mask & 2u) != 0 ? _dbStateDst.G : sg) << 8;
                output |= (mask & 1u) != 0 ? _dbStateDst.B : sb;
                WriteBus32(dstAddr, output);
            }
        }
        else
        {
            uint dstAddr = unchecked(
                cfg.DstBase
                + (((y * cfg.DstStride) + x) * 2u));
            if (mask == 0xFu)
            {
                ushort full = (ushort)((_dbStateDsb << 15)
                    | ((_dbStateDst.R >> 3) << 10)
                    | ((_dbStateDst.G >> 3) << 5)
                    | (_dbStateDst.B >> 3));
                WriteBus16(dstAddr, full);
            }
            else
            {
                ushort old = ReadBus16(dstAddr);
                byte sdsbA = (byte)((old >> 15) & 1u);
                byte sr = (byte)((old >> 10) & 0x1Fu);
                byte sg = (byte)((old >> 5) & 0x1Fu);
                byte sb = (byte)(old & 0x1Fu);
                ushort output = 0;
                output |= (ushort)(((mask & 8u) != 0 ? _dbStateDsb : sdsbA) << 15);
                output |= (ushort)(((mask & 4u) != 0 ? _dbStateDst.R >> 3 : sr) << 10);
                output |= (ushort)(((mask & 2u) != 0 ? _dbStateDst.G >> 3 : sg) << 5);
                output |= (ushort)((mask & 1u) != 0 ? _dbStateDst.B >> 3 : sb);
                WriteBus16(dstAddr, output);
            }
        }

        _statPixelStores++;
    }

    private static int SignExtend12(uint value)
    {
        value &= 0xFFFu;
        return (value & 0x800u) != 0 ? (int)value - 0x1000 : (int)value;
    }
}
