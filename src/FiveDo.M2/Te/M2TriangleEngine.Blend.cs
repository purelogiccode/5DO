using System.Runtime.CompilerServices;

namespace FiveDo.M2;

public sealed partial class M2TriangleEngine
{
    private readonly struct DestinationPipeline
    {
        public bool BlendEnabled { get; init; }
        public uint UserGenCtrl { get; init; }
        public uint MasterMode { get; init; }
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
        public uint DitherMatA { get; init; }
        public uint DitherMatB { get; init; }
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
        return new DestinationPipeline
        {
            BlendEnabled = (userGenCtrl & DbUserGenCtrlBlendEn) != 0
                && (masterMode & MasterModeDblend) == 0,
            UserGenCtrl = userGenCtrl,
            MasterMode = masterMode,
            DestOutMask = userGenCtrl & DbUserGenCtrlDestOutMask,
            DestOutEn = (db[DbSuperGenCtrl] & DbSuperGenCtrlDestOutEn) != 0,
            FbClipX = (fbClip & DbFbClipXMask) >> DbFbClipXShift,
            FbClipY = fbClip & DbFbClipYMask,
            WinClipEn = userGenCtrl & (DbUserGenCtrlWClipInEn | DbUserGenCtrlWClipOutEn),
            XMin = (xWinClip & DbXWinClipXMinMask) >> DbXWinClipXMinShift,
            XMax = xWinClip & DbXWinClipXMaxMask,
            YMin = (yWinClip & DbYWinClipYMinMask) >> DbYWinClipYMinShift,
            YMax = yWinClip & DbYWinClipYMaxMask,
            DitherEnabled = (userGenCtrl & DbUserGenCtrlDitherEn) != 0,
            DitherMatA = db[DbDitherMatA],
            DitherMatB = db[DbDitherMatB],
            ZEnabled = (masterMode & MasterModeDzbuf) == 0
                && (userGenCtrl & DbUserGenCtrlZBufEn) != 0,
            ZOutEn = (userGenCtrl & DbUserGenCtrlZOutEn) != 0,
            ZOffX = SignExtend12((zOffset & DbZOffsXMask) >> DbZOffsXShift),
            ZOffY = SignExtend12(zOffset & DbZOffsYMask),
            ZClipX = (zClip & DbZClipXMask) >> DbZClipXShift,
            ZClipY = zClip & DbZClipYMask,
            ZBaseAddr = db[DbZBaseAddr],
            DstStride = db[DbDstXStride],
            ZCtrl = db[DbZCtrl],
            DiscardCtrl = db[DbDiscardCtrl],
            Dst32 = (db[DbDstCtrl] & DbDestCntl32Bpp) != 0,
            DstBase = db[DbDstBaseAddr],
            AlphaCtrl = db[DbSrcAlphaCtrl],
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DestinationBlend(in DestinationPipeline cfg, uint x, uint y, uint w, Rgba tiColor, byte ssb)
    {
        if (!cfg.BlendEnabled
            && !cfg.DitherEnabled
            && !cfg.ZEnabled
            && cfg.WinClipEn == 0
            && cfg.DiscardCtrl == 0
            && !cfg.Dst32
            && cfg.DestOutEn)
        {
            if (x >= cfg.FbClipX || y >= cfg.FbClipY)
            {
                _db[DbStatus] |= DbStatusFbClip;
                return;
            }

            uint alphaCtrl = cfg.AlphaCtrl;
            uint alphaSelect = tiColor.A == 0
                ? (alphaCtrl >> 4) & 3u
                : tiColor.A == 255 ? alphaCtrl & 3u : (alphaCtrl >> 2) & 3u;
            switch (alphaSelect)
            {
                case 0:
                    _dbStateTexPath.A = tiColor.A;
                    break;
                case 1:
                    _dbStateTexPath.A = 255;
                    break;
                case 2:
                    _dbStateTexPath.A = 0;
                    break;
            }

            uint mask = cfg.DestOutMask;
            uint dstAddr = unchecked(cfg.DstBase + (((y * cfg.DstStride) + x) * 2u));
            ushort old = mask == 0xFu ? (ushort)0 : ReadBus16(dstAddr);
            byte sdsbA = (byte)((old >> 15) & 1u);
            byte sr = (byte)((old >> 10) & 0x1Fu);
            byte sg = (byte)((old >> 5) & 0x1Fu);
            byte sb = (byte)(old & 0x1Fu);
            ushort output = 0;
            output |= (ushort)(((mask & 8u) != 0 ? ssb : sdsbA) << 15);
            output |= (ushort)(((mask & 4u) != 0 ? tiColor.R >> 3 : sr) << 10);
            output |= (ushort)(((mask & 2u) != 0 ? tiColor.G >> 3 : sg) << 5);
            output |= (ushort)((mask & 1u) != 0 ? tiColor.B >> 3 : sb);
            WriteBus16(dstAddr, output);
            _statPixelStores++;
            return;
        }

        uint[] db = _db;
        _dbStateX = x;
        _dbStateY = y;
        _dbStateTi = tiColor;
        _dbStateSsb = ssb;
        uint status = db[DbStatus];

        bool fbclipdis = (x >= cfg.FbClipX) || (y >= cfg.FbClipY);
        if (fbclipdis)
        {
            status |= DbStatusFbClip;
        }

        bool winclipdis = false;
        if (cfg.WinClipEn != 0)
        {
            bool inside = (x >= cfg.XMin) && (x < cfg.XMax) && (y >= cfg.YMin) && (y < cfg.YMax);
            winclipdis = (((cfg.UserGenCtrl & DbUserGenCtrlWClipInEn) != 0) && inside)
                || (((cfg.UserGenCtrl & DbUserGenCtrlWClipOutEn) != 0) && !inside);
            if (winclipdis)
            {
                status |= DbStatusWinClip;
            }
        }

        if (cfg.BlendEnabled)
        {
            SelectSrcPixel(cfg.UserGenCtrl, cfg.MasterMode);
            SelectTexPixel();
            SelectAlphaDsb(cfg.UserGenCtrl, cfg.MasterMode);
            uint txtcnst0 = db[DbTxtCoefConst0];
            uint txtcnst1 = db[DbTxtCoefConst1];
            uint srccnst0 = db[DbSrcCoefConst0];
            uint srccnst1 = db[DbSrcCoefConst1];
            uint dm10 = txtcnst0 & 0xFFu;
            txtcnst0 >>= 8;
            uint dm11 = txtcnst1 & 0xFFu;
            txtcnst1 >>= 8;
            uint dm20 = srccnst0 & 0xFFu;
            srccnst0 >>= 8;
            uint dm21 = srccnst1 & 0xFFu;
            srccnst1 >>= 8;
            _dbStateBlend.B = ColorBlend(
                _dbStateTexPath.B,
                _dbStateTi.B,
                _dbStateSrcPath.B,
                _dbStateSrc.B,
                (byte)dm10,
                (byte)dm11,
                (byte)dm20,
                (byte)dm21);

            dm10 = txtcnst0 & 0xFFu;
            txtcnst0 >>= 8;
            dm11 = txtcnst1 & 0xFFu;
            txtcnst1 >>= 8;
            dm20 = srccnst0 & 0xFFu;
            srccnst0 >>= 8;
            dm21 = srccnst1 & 0xFFu;
            srccnst1 >>= 8;
            _dbStateBlend.G = ColorBlend(
                _dbStateTexPath.G,
                _dbStateTi.G,
                _dbStateSrcPath.G,
                _dbStateSrc.G,
                (byte)dm10,
                (byte)dm11,
                (byte)dm20,
                (byte)dm21);

            dm10 = txtcnst0 & 0xFFu;
            dm11 = txtcnst1 & 0xFFu;
            dm20 = srccnst0 & 0xFFu;
            dm21 = srccnst1 & 0xFFu;
            _dbStateBlend.R = ColorBlend(
                _dbStateTexPath.R,
                _dbStateTi.R,
                _dbStateSrcPath.R,
                _dbStateSrc.R,
                (byte)dm10,
                (byte)dm11,
                (byte)dm20,
                (byte)dm21);
        }
        else
        {
            uint alphaCtrl = cfg.AlphaCtrl;
            uint alphaSelect = tiColor.A == 0
                ? (alphaCtrl >> 4) & 3u
                : tiColor.A == 255 ? alphaCtrl & 3u : (alphaCtrl >> 2) & 3u;
            switch (alphaSelect)
            {
                case 0:
                    _dbStateTexPath.A = tiColor.A;
                    break;
                case 1:
                    _dbStateTexPath.A = 255;
                    break;
                case 2:
                    _dbStateTexPath.A = 0;
                    break;
            }

            _dbStateDst.A = _dbStateTexPath.A;
            _dbStateDsb = ssb;
            _dbStateBlend.R = tiColor.R;
            _dbStateBlend.G = tiColor.G;
            _dbStateBlend.B = tiColor.B;
        }

        if (cfg.DitherEnabled)
        {
            uint dithX = x & 3u;
            uint dithY = y & 3u;
            uint dithMtx = (dithY & 2u) != 0 ? cfg.DitherMatB : cfg.DitherMatA;
            uint idx = 7u ^ (((dithY & 1u) << 2) | dithX);
            byte val = (byte)((dithMtx >> (int)(idx * 4u)) & 0xFu);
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

        bool zclipdis = zclip && ((cfg.DiscardCtrl & DbDiscardCtrlZClipDisEn) != 0);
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

        db[DbStatus] = status;
    }

    private void SelectSrcPixel(uint userGenCtrl, uint masterMode)
    {
        uint[] db = _db;
        if ((userGenCtrl & DbUserGenCtrlSrcInEn) != 0
            && (userGenCtrl & DbUserGenCtrlBlendEn) != 0
            && (masterMode & MasterModeDblend) == 0)
        {
            int xOffs = SignExtend12((db[DbSrcOffset] & DbSrcOffsXMask) >> DbSrcOffsXShift);
            int yOffs = SignExtend12(db[DbSrcOffset] & DbSrcOffsYMask);
            xOffs = unchecked(xOffs + (int)_dbStateX);
            yOffs = unchecked(yOffs + (int)_dbStateY);
            uint addr = unchecked((unchecked((uint)yOffs) * db[DbSrcXStride]) + unchecked((uint)xOffs));
            if ((db[DbSrcCtrl] & DbSrcCntl32Bpp) != 0)
            {
                uint srcAddr = unchecked(db[DbSrcBaseAddr] + (addr * 4u));
                uint srcVal = ReadBus32(srcAddr);
                byte alpha = (byte)(((srcVal >> 24) & 0x7Fu) << 1);
                if ((db[DbSrcCtrl] & DbSrcCntlMsbRep) != 0)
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
                uint srcAddr = unchecked(db[DbSrcBaseAddr] + (addr * 2u));
                uint srcVal = ReadBus16(srcAddr);
                byte red = (byte)((srcVal >> 10) & 0x1Fu);
                byte green = (byte)((srcVal >> 5) & 0x1Fu);
                byte blue = (byte)(srcVal & 0x1Fu);
                byte alpha = 0;
                byte dsb = unchecked((byte)(srcVal & 0x8000u));
                red = (byte)(red << 3);
                green = (byte)(green << 3);
                blue = (byte)(blue << 3);
                if ((db[DbSrcCtrl] & DbSrcCntlMsbRep) != 0)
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

        switch ((db[DbSrcMultCntl] & DbSrcMultCntlInSelMask) >> DbSrcMultCntlInSelShift)
        {
            case DbSrcMultCntlInSelSrc:
                _dbStateSrcPath.R = _dbStateSrc.R;
                _dbStateSrcPath.G = _dbStateSrc.G;
                _dbStateSrcPath.B = _dbStateSrc.B;
                break;
            case DbSrcMultCntlInSelConstant:
                {
                    uint cnst = db[DbConstIn];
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

        if ((db[DbSrcMultCntl] & DbSrcMultCntlSrcRJust) != 0)
        {
            _dbStateSrcPath.R = (byte)(_dbStateSrcPath.R >> 3);
            _dbStateSrcPath.G = (byte)(_dbStateSrcPath.G >> 3);
            _dbStateSrcPath.B = (byte)(_dbStateSrcPath.B >> 3);
        }

        _dbStateSrcPath.A = _dbStateSrc.A;
    }

    private void SelectTexPixel()
    {
        uint[] db = _db;
        uint cntl;
        if (_dbStateTi.A == 0)
        {
            cntl = (db[DbSrcAlphaCtrl] >> 4) & 3u;
        }
        else if (_dbStateTi.A == 255)
        {
            cntl = db[DbSrcAlphaCtrl] & 3u;
        }
        else
        {
            cntl = (db[DbSrcAlphaCtrl] >> 2) & 3u;
        }

        switch (cntl)
        {
            case 0:
                _dbStateTexPath.A = _dbStateTi.A;
                break;
            case 1:
                _dbStateTexPath.A = 255;
                break;
            case 2:
                _dbStateTexPath.A = 0;
                break;
        }

        switch ((db[DbTxtMultCntl] & DbTxtMultCntlInSelMask) >> DbTxtMultCntlInSelShift)
        {
            case DbTxtMultCntlInSelCti:
                _dbStateTexPath.R = _dbStateTi.R;
                _dbStateTexPath.G = _dbStateTi.G;
                _dbStateTexPath.B = _dbStateTi.B;
                break;
            case DbTxtMultCntlInSelConstant:
                {
                    uint cnst = db[DbConstIn];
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

        if ((db[DbTxtMultCntl] & DbTxtMultCntlTxtRJust) != 0)
        {
            _dbStateTexPath.R = (byte)(_dbStateTexPath.R >> 3);
            _dbStateTexPath.G = (byte)(_dbStateTexPath.G >> 3);
            _dbStateTexPath.B = (byte)(_dbStateTexPath.B >> 3);
        }
    }

    private void SelectAlphaDsb(uint userGenCtrl, uint masterMode)
    {
        uint[] db = _db;
        if ((userGenCtrl & DbUserGenCtrlBlendEn) != 0
            && (masterMode & MasterModeDblend) == 0)
        {
            uint sel = 0;
            switch ((db[DbDstAlphaCtrl] & DbDstAlphaCtrlAdestConstCntlMask) >> DbDstAlphaCtrlAdestConstCntlShift)
            {
                case 0:
                    sel = _dbStateSsb;
                    break;
                case 1:
                    sel = _dbStateDsb;
                    break;
            }

            byte aconst = sel != 0
                ? (byte)(db[DbDstAlphaConst] & DbDstAlphaConstConst1Mask)
                : (byte)((db[DbDstAlphaConst] & DbDstAlphaConstConst0Mask) >> DbDstAlphaConstConst0Shift);
            switch (db[DbDstAlphaCtrl] & DbDstAlphaCtrlAdestSelMask)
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

            switch (db[DbSsbDsbCtrl] & DbSsbDsbCtrlDsbSelMask)
            {
                case DbSsbDsbCtrlDsbSelSsb:
                    _dbStateDsb = _dbStateSsb;
                    break;
                case DbSsbDsbCtrlDsbSelConstant:
                    _dbStateDsb = (byte)((db[DbSsbDsbCtrl] & DbSsbDsbCtrlDsbConst) >> 2);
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

    private byte ColorBlend(
        byte ct,
        byte cti,
        byte cs,
        byte csrc,
        byte dm10,
        byte dm11,
        byte dm20,
        byte dm21)
    {
        byte tcoef = GetTexCoef(csrc, dm10, dm11);
        byte scoef = GetSrcCoef(cti, dm20, dm21);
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

        return AluCalc((ushort)tm, (ushort)sm);
    }

    private byte GetSrcCoef(byte cti, byte dm2const0, byte dm2const1)
    {
        uint sel = 0;
        switch ((_db[DbSrcMultCntl] & DbSrcMultCntlSrcConstCntlMask) >> DbSrcMultCntlSrcConstCntlShift)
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
        switch ((_db[DbSrcMultCntl] & DbSrcMultCntlCoefSelMask) >> DbSrcMultCntlCoefSelShift)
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

        return ((_db[DbSrcMultCntl] & DbSrcMultCntlSrcCoefCmp) != 0)
            ? unchecked((byte)~coef)
            : coef;
    }

    private byte GetTexCoef(byte cs, byte dm1const0, byte dm1const1)
    {
        uint sel = 0;
        uint cntl = (_db[DbTxtMultCntl] & DbTxtMultCntlTxtConstCntlMask) >> DbTxtMultCntlTxtConstCntlShift;
        if (cntl == DbTxtMultCntlTxtConstCntlTexSsb)
        {
            sel = _dbStateSsb;
        }
        else if (cntl == DbTxtMultCntlTxtConstCntlSrcDsb)
        {
            sel = _dbStateDsb;
        }

        byte cnst = sel != 0 ? dm1const1 : dm1const0;
        byte coef = 0;
        switch ((_db[DbTxtMultCntl] & DbTxtMultCntlCoefSelMask) >> DbTxtMultCntlCoefSelShift)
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

        return ((_db[DbTxtMultCntl] & DbTxtMultCntlTxtCoefCmp) != 0)
            ? unchecked((byte)~coef)
            : coef;
    }

    private static byte Dither(byte input, byte ditherValue)
    {
        int signValue = (ditherValue & 8) != 0 ? -8 + (ditherValue & 7) : ditherValue;
        int result = input + signValue;
        if (result > 255)
        {
            result = 255;
        }
        else if (result < 0)
        {
            result = 0;
        }

        return (byte)result;
    }

    private byte AluCalc(ushort a, ushort b)
    {
        int result = 0;
        uint carry = 0;
        uint borrow = 0;
        uint cntl = (_db[DbAluCtrl] & DbAluCntlAluOpMask) >> DbAluCntlAluOpShift;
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
        uint blendout;
        switch ((_db[DbAluCtrl] & DbAluCntlFinalDivideMask) >> 0)
        {
            case 1:
                blendout = unchecked((uint)result << 1);
                break;
            case 2:
                blendout = unchecked((uint)result << 2);
                break;
            case 3:
                blendout = unchecked((uint)result << 3);
                break;
            case 7:
                blendout = unchecked((uint)result >> 1);
                break;
            case 6:
                blendout = unchecked((uint)result >> 2);
                break;
            case 5:
                blendout = unchecked((uint)result >> 3);
                break;
            default:
                blendout = unchecked((uint)result);
                break;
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
        else
        {
            uint dstAddr = unchecked(
                cfg.DstBase
                + (((y * cfg.DstStride) + x) * 2u));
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

        _statPixelStores++;
    }

    private static int SignExtend12(uint value)
    {
        value &= 0xFFFu;
        return (value & 0x800u) != 0 ? (int)value - 0x1000 : (int)value;
    }
}
