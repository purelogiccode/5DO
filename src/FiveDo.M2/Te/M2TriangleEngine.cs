using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA Triangle Engine registers, texture/palette RAM, and command-list rasterizer at
/// physical addresses <c>0x00040000</c> and <c>0x000c0000</c>.
/// </summary>
/// <remarks>
/// Ported from MAME's BSD-3-Clause <c>m2_te_device</c>. Register file layout, write
/// modes, TRAM/PIP storage, command-list execution, setup/edge/span walking, texture
/// sampling, and destination blending reproduce the MAME behavior documented in
/// <c>docs/Create3doM2Core.md</c>.
/// </remarks>
public sealed partial class M2TriangleEngine : IM2BusDevice, IM2Stateful
{
    private const int GcWords = 11;
    private const int SeWords = 68;
    private const int EsWords = 39;
    private const int TmWords = 21;
    private const int DbWords = 34;
    private const int PipWords = 256;
    private const int TramBytes = 0x4000;
    private const int TramWords = 4096;

    private const int GcMasterMode = 0;
    private const int GcTeiCntlData = 2;
    private const int GcTeiCntl = 3;
    private const int GcTedCntlData = 4;
    private const int GcTedCntl = 5;
    private const int GcIwp = 6;
    private const int GcIrp = 7;
    private const int GcIntEnable = 8;
    private const int GcIntStatus = 9;

    private const int SeVertexState = 67;

    private const int EsCntl = 0;
    private const int EsX1 = 3;
    private const int EsY1 = 4;
    private const int EsR1 = 5;
    private const int EsG1 = 6;
    private const int EsB1 = 7;
    private const int EsA1 = 8;
    private const int EsW1 = 9;
    private const int EsUw1 = 10;
    private const int EsVw1 = 11;
    private const int EsX2 = 12;
    private const int EsY2 = 13;
    private const int EsY3 = 14;
    private const int EsXstep0 = 15;
    private const int EsXstep1 = 16;
    private const int EsXstepLong = 17;
    private const int EsXystep0 = 18;
    private const int EsXystep1 = 19;
    private const int EsXystepLong = 20;
    private const int EsDy0 = 21;
    private const int EsDy1 = 22;
    private const int EsDyLong = 23;
    private const int EsDdxR = 24;
    private const int EsDdxG = 25;
    private const int EsDdxB = 26;
    private const int EsDdxA = 27;
    private const int EsDdxW = 28;
    private const int EsDdxUw = 29;
    private const int EsDdxVw = 30;
    private const int EsSlopeR = 31;
    private const int EsSlopeG = 32;
    private const int EsSlopeB = 33;
    private const int EsSlopeA = 34;
    private const int EsSlopeUw = 35;
    private const int EsSlopeVw = 36;
    private const int EsSlopeW = 37;
    private const int EsR2L = 38;

    private const int TmTexCntl = 0;
    private const int TmTexLdCntl = 1;
    private const int TmTexAddrCntl = 2;
    private const int TmTexPipCntl = 3;
    private const int TmTexTabCntl = 4;
    private const int TmTexLdDstBase = 5;
    private const int TmTexLodBase0 = 5;
    private const int TmTexLdSrcBase = 9;
    private const int TmTexByteCnt = 10;
    private const int TmUvMax = 11;
    private const int TmUvMask = 12;
    private const int TmTexSrcType01 = 13;
    private const int TmTexSrcType23 = 14;
    private const int TmTexExpType = 15;
    private const int TmTexSrcConst0 = 16;
    private const int TmTexSrcConst1 = 17;
    private const int TmTexSrcConst2 = 18;
    private const int TmTexSrcConst3 = 19;

    private const int DbSuperGenCtrl = 1;
    private const int DbUserGenCtrl = 2;
    private const int DbDiscardCtrl = 3;
    private const int DbStatus = 4;
    private const int DbFbClip = 6;
    private const int DbXWinClip = 7;
    private const int DbYWinClip = 8;
    private const int DbDstCtrl = 9;
    private const int DbDstBaseAddr = 10;
    private const int DbDstXStride = 11;
    private const int DbSrcCtrl = 12;
    private const int DbSrcBaseAddr = 13;
    private const int DbSrcXStride = 14;
    private const int DbSrcOffset = 15;
    private const int DbZCtrl = 16;
    private const int DbZBaseAddr = 17;
    private const int DbZOffset = 18;
    private const int DbZClip = 19;
    private const int DbSsbDsbCtrl = 20;
    private const int DbConstIn = 21;
    private const int DbTxtMultCntl = 22;
    private const int DbTxtCoefConst0 = 23;
    private const int DbTxtCoefConst1 = 24;
    private const int DbSrcMultCntl = 25;
    private const int DbSrcCoefConst0 = 26;
    private const int DbSrcCoefConst1 = 27;
    private const int DbAluCtrl = 28;
    private const int DbSrcAlphaCtrl = 29;
    private const int DbDstAlphaCtrl = 30;
    private const int DbDstAlphaConst = 31;
    private const int DbDitherMatA = 32;
    private const int DbDitherMatB = 33;

    private const uint MasterModeReset = 0x0000_0001;
    private const uint MasterModeDtext = 0x0000_0002;
    private const uint MasterModeDshade = 0x0000_0004;
    private const uint MasterModeDblend = 0x0000_0008;
    private const uint MasterModeDzbuf = 0x0000_0010;

    private const uint TeiCntlInt = 0x0000_0001;
    private const uint TeiCntlStep = 0x0000_0002;
    private const uint TeiCntlStpl = 0x0000_0004;
    private const uint TeiCntlStpi = 0x0000_0008;
    private const uint TeiCntlRestart = 0x0000_0010;
    private const uint TeiCntlStart = 0x0000_0020;

    private const uint TedCntlLoadTexture = 0x0000_0001;
    private const uint TedCntlJumpAbsolute = 0x0000_0002;
    private const uint TedCntlJumpRelative = 0x0000_0004;
    private const uint TedCntlInterrupt = 0x0000_0008;
    private const uint TedCntlPause = 0x0000_0010;
    private const uint TedCntlSync = 0x0000_0020;

    private const uint IntStatDeferredInstr = 0x0000_0100;
    private const uint IntStatImmediateInstr = 0x0000_0200;
    private const uint IntStatListEnd = 0x0000_0400;
    private const uint IntStatWindowClip = 0x0000_0800;
    private const uint IntStatUnimplementedInstr = 0x0000_2000;
    private const uint IntStatImmediate = 0x0008_0000;

    private const uint InstWriteReg = 0x1000_0000;
    private const uint InstVtxShort = 0x2000_0000;
    private const uint InstVtxLong = 0x3000_0000;
    private const uint InstVtxPoint = 0x4000_0000;
    private const uint InstMask = 0xF000_0000;

    private const uint VtxFlagShad = 0x0001_0000;
    private const uint VtxFlagText = 0x0002_0000;
    private const uint VtxFlagPrsp = 0x0004_0000;
    private const uint VtxFlagNew = 0x0008_0000;
    private const uint VtxFlagRm = 0x0010_0000;

    private const uint VtxStateTsortMask = 0x0000_0007;
    private const uint VtxStateTsortOmn = 1;
    private const uint VtxStateTsortMno = 2;
    private const uint VtxStateTsortOnm = 3;
    private const uint VtxStateTsortNom = 4;
    private const uint VtxStateTsortMon = 5;
    private const uint VtxStateTsortNmo = 6;
    private const int VtxStateVcntShift = 3;
    private const uint VtxStateVcntMask = 0x0000_0018;

    private const uint EsCntlDspOff = 0x0000_0001;
    private const uint EsCntlDuscan = 0x0000_0002;
    private const uint EsCntlPerspectiveOff = 0x0000_0004;

    private const uint TxtCntlMmdmaTramOn = 0x0000_0004;
    private const uint TxtCntlMmdmaPipOn = 0x0000_0008;

    private const uint TxtLdCntlSrcBitOffs = 0x0000_0007;
    private const uint TxtLdCntlLdModeMask = 0x0000_0300;
    private const uint TxtLdCntlLdModeTexLoad = 0x0000_0000;
    private const uint TxtLdCntlLdModeMmdma = 0x0000_0100;
    private const uint TxtLdCntlLdModePipLoad = 0x0000_0200;
    private const uint TxtLdCntlCompressed = 0x0000_0400;

    private const uint TxtAddrCntlLodMaxMask = 0x0000_000F;
    private const uint TxtAddrCntlFilterSelMask = 0x0000_0003;
    private const uint TxtAddrCntlFilterSelPoint = 0;
    private const uint TxtAddrCntlFilterSelLinear = 1;
    private const uint TxtAddrCntlFilterSelBilinear = 2;
    private const uint TxtAddrCntlFilterSelQuasiTri = 3;
    private const int TxtAddrCntlR12FilterSelShift = 4;
    private const uint TxtAddrCntlLookupEn = 0x0000_2000;

    private const uint TxtPipCntlIndexOffset = 0x0000_00FF;
    private const uint TxtPipCntlColorSelMask = 0x0000_0700;
    private const int TxtPipCntlColorSelShift = 8;
    private const uint TxtPipCntlAlphaSelMask = 0x0000_3800;
    private const int TxtPipCntlAlphaSelShift = 11;
    private const uint TxtPipCntlSsbSelMask = 0x0001_C000;
    private const int TxtPipCntlSsbSelShift = 14;
    private const uint TxtPipCntlSelConstant = 0;
    private const uint TxtPipCntlSelTram = 1;
    private const uint TxtPipCntlSelPip = 2;

    private const uint TxtTabCntlCAselMask = 0x0000_0007;
    private const int TxtTabCntlCAselShift = 0;
    private const uint TxtTabCntlCBselMask = 0x0000_0038;
    private const int TxtTabCntlCBselShift = 3;
    private const uint TxtTabCntlCTselMask = 0x0000_01C0;
    private const int TxtTabCntlCTselShift = 6;
    private const uint TxtTabCntlAbtselAiter = 0;
    private const uint TxtTabCntlAbtselCiter = 1;
    private const uint TxtTabCntlAbtselAt = 2;
    private const uint TxtTabCntlAbtselCt = 3;
    private const uint TxtTabCntlAbtselAconst = 4;
    private const uint TxtTabCntlAbtselCconst = 5;
    private const uint TxtTabCntlCOselMask = 0x0000_0600;
    private const int TxtTabCntlCOselShift = 9;
    private const uint TxtTabCntlCOSelCiter = 0;
    private const uint TxtTabCntlCOSelCt = 1;
    private const uint TxtTabCntlCOSelBlend = 2;
    private const uint TxtTabCntlAAselMask = 0x0000_1800;
    private const int TxtTabCntlAAselShift = 11;
    private const uint TxtTabCntlABselMask = 0x0000_6000;
    private const int TxtTabCntlABselShift = 13;
    private const uint TxtTabCntlAAbselAiter = 0;
    private const uint TxtTabCntlAAbselAt = 1;
    private const uint TxtTabCntlAAbselAconst = 2;
    private const uint TxtTabCntlAOselMask = 0x0001_8000;
    private const int TxtTabCntlAOselShift = 15;
    private const uint TxtTabCntlAOSelAiter = 0;
    private const uint TxtTabCntlAOSelAt = 1;
    private const uint TxtTabCntlAOSelBlend = 2;
    private const uint TxtTabCntlBlendOpMask = 0x0002_0000;
    private const int TxtTabCntlBlendOpShift = 17;
    private const uint TxtTabCntlBlendOpLerp = 0;

    private const uint TxtExpFormCdepthMask = 0x0000_000F;
    private const int TxtExpFormCdepthShift = 0;
    private const uint TxtExpFormAdepthMask = 0x0000_00F0;
    private const int TxtExpFormAdepthShift = 4;
    private const uint TxtExpFormTransparent = 0x0000_0100;
    private const uint TxtExpFormSsbOn = 0x0000_0200;
    private const uint TxtExpFormColorOn = 0x0000_0400;
    private const uint TxtExpFormIndexOn = 0x0000_0400;
    private const uint TxtExpFormAlphaOn = 0x0000_0800;
    private const uint TxtExpFormLiteral = 0x0000_1000;

    private const uint TxtUvMaxVMaxMask = 0x0000_03FF;
    private const uint TxtUvMaxUMaxMask = 0x03FF_0000;
    private const int TxtUvMaxUMaxShift = 16;
    private const uint TxtUvMaskVMaskMask = 0x0000_03FF;
    private const uint TxtUvMaskUMaskMask = 0x03FF_0000;
    private const int TxtUvMaskUMaskShift = 16;

    private const uint DbSuperGenCtrlDestOutEn = 0x0000_0001;
    private const uint DbUserGenCtrlDestOutMask = 0x0000_000F;
    private const uint DbUserGenCtrlDitherEn = 0x0000_0010;
    private const uint DbUserGenCtrlSrcInEn = 0x0000_0020;
    private const uint DbUserGenCtrlBlendEn = 0x0000_0040;
    private const uint DbUserGenCtrlWClipOutEn = 0x0000_0080;
    private const uint DbUserGenCtrlWClipInEn = 0x0000_0100;
    private const uint DbUserGenCtrlZOutEn = 0x0000_0200;
    private const uint DbUserGenCtrlZBufEn = 0x0000_0400;
    private const uint DbDiscardCtrlAdisEn = 0x0000_0001;
    private const uint DbDiscardCtrlRgbDisEn = 0x0000_0002;
    private const uint DbDiscardCtrlSsbDisEn = 0x0000_0004;
    private const uint DbDiscardCtrlZClipDisEn = 0x0000_0008;
    private const uint DbStatusZFuncGt = 0x0000_0002;
    private const uint DbStatusZFuncEq = 0x0000_0004;
    private const uint DbStatusZFuncLt = 0x0000_0008;
    private const uint DbStatusZClip = 0x0000_2000;
    private const uint DbStatusWinClip = 0x0000_4000;
    private const uint DbStatusFbClip = 0x0000_8000;
    private const uint DbFbClipYMask = 0x0000_07FF;
    private const uint DbFbClipXMask = 0x07FF_0000;
    private const int DbFbClipXShift = 16;
    private const uint DbXWinClipXMaxMask = 0x0000_07FF;
    private const uint DbXWinClipXMinMask = 0x07FF_0000;
    private const int DbXWinClipXMinShift = 16;
    private const uint DbYWinClipYMaxMask = 0x0000_07FF;
    private const uint DbYWinClipYMinMask = 0x07FF_0000;
    private const int DbYWinClipYMinShift = 16;
    private const uint DbDestCntl32Bpp = 0x0000_0001;
    private const uint DbSrcCntl32Bpp = 0x0000_0001;
    private const uint DbSrcCntlMsbRep = 0x0000_0002;
    private const uint DbSrcOffsYMask = 0x0000_0FFF;
    private const uint DbSrcOffsXMask = 0x0FFF_0000;
    private const int DbSrcOffsXShift = 16;
    private const uint DbZCtrlZPixOutEq = 0x0000_0004;
    private const uint DbZCtrlZBufOutEq = 0x0000_0008;
    private const uint DbZCtrlZFuncOutGt = 0x0000_0001;
    private const uint DbZCtrlZBufOutGt = 0x0000_0002;
    private const uint DbZCtrlZPixOutLt = 0x0000_0010;
    private const uint DbZCtrlZBufOutLt = 0x0000_0020;
    private const uint DbZOffsYMask = 0x0000_0FFF;
    private const uint DbZOffsXMask = 0x0FFF_0000;
    private const int DbZOffsXShift = 16;
    private const uint DbZClipYMask = 0x0000_07FF;
    private const uint DbZClipXMask = 0x07FF_0000;
    private const int DbZClipXShift = 16;
    private const uint DbSsbDsbCtrlDsbSelMask = 0x0000_0003;
    private const uint DbSsbDsbCtrlDsbSelSsb = 0;
    private const uint DbSsbDsbCtrlDsbSelConstant = 1;
    private const uint DbSsbDsbCtrlDsbSelSrc = 2;
    private const uint DbSsbDsbCtrlDsbConst = 0x0000_0004;
    private const uint DbTxtMultCntlTxtRJust = 0x0000_0001;
    private const uint DbTxtMultCntlTxtCoefCmp = 0x0000_0002;
    private const uint DbTxtMultCntlTxtConstCntlMask = 0x0000_000C;
    private const int DbTxtMultCntlTxtConstCntlShift = 2;
    private const uint DbTxtMultCntlTxtConstCntlTexSsb = 0;
    private const uint DbTxtMultCntlTxtConstCntlSrcDsb = 1;
    private const uint DbTxtMultCntlCoefSelMask = 0x0000_0030;
    private const int DbTxtMultCntlCoefSelShift = 4;
    private const uint DbTxtMultCntlCoefSelAti = 0;
    private const uint DbTxtMultCntlCoefSelAsrc = 1;
    private const uint DbTxtMultCntlCoefSelConstant = 2;
    private const uint DbTxtMultCntlCoefSelCsrc = 3;
    private const uint DbTxtMultCntlInSelMask = 0x0000_00C0;
    private const int DbTxtMultCntlInSelShift = 6;
    private const uint DbTxtMultCntlInSelCti = 0;
    private const uint DbTxtMultCntlInSelConstant = 1;
    private const uint DbTxtMultCntlInSelCompSrc = 2;
    private const uint DbTxtMultCntlInSelAti = 3;
    private const uint DbSrcMultCntlSrcRJust = 0x0000_0001;
    private const uint DbSrcMultCntlSrcCoefCmp = 0x0000_0002;
    private const uint DbSrcMultCntlSrcConstCntlMask = 0x0000_000C;
    private const int DbSrcMultCntlSrcConstCntlShift = 2;
    private const uint DbSrcMultCntlSrcConstCntlTexSsb = 0;
    private const uint DbSrcMultCntlSrcConstCntlSrcDsb = 1;
    private const uint DbSrcMultCntlCoefSelMask = 0x0000_0030;
    private const int DbSrcMultCntlCoefSelShift = 4;
    private const uint DbSrcMultCntlCoefSelAti = 0;
    private const uint DbSrcMultCntlCoefSelAsrc = 1;
    private const uint DbSrcMultCntlCoefSelConstant = 2;
    private const uint DbSrcMultCntlCoefSelCti = 3;
    private const uint DbSrcMultCntlInSelMask = 0x0000_00C0;
    private const int DbSrcMultCntlInSelShift = 6;
    private const uint DbSrcMultCntlInSelSrc = 0;
    private const uint DbSrcMultCntlInSelConstant = 1;
    private const uint DbSrcMultCntlInSelCompCti = 2;
    private const uint DbSrcMultCntlInSelTexAlpha = 3;
    private const uint DbAluCntlFinalDivideMask = 0x0000_0007;
    private const uint DbAluCntlAluOpMask = 0x0000_00F8;
    private const int DbAluCntlAluOpShift = 5;
    private const uint DbDstAlphaCtrlAdestSelMask = 0x0000_0003;
    private const uint DbDstAlphaCtrlAdestConstCntlMask = 0x0000_000C;
    private const int DbDstAlphaCtrlAdestConstCntlShift = 2;
    private const uint DbDstAlphaConstConst1Mask = 0x0000_00FF;
    private const uint DbDstAlphaConstConst0Mask = 0x00FF_0000;
    private const int DbDstAlphaConstConst0Shift = 16;

    private const int XyBits = 11;
    private const int ColorBits = 8;
    private const int XyRshift = 12;
    private const int ColorRshift = 4;
    private const uint XyOneU = 1u;

    private static readonly int[] TextBits = [10, 7, 4, 1];
    private static readonly int[] DepthBits = [0, -3, -6, -9];
    private static readonly int[] DepthShift = [0, 3, 6, 9];

    private static readonly uint[] NrRom =
    [
        127, 125, 123, 121, 119, 118,
        116, 114, 112, 110, 109, 107,
        105, 104, 102, 100, 99, 97,
        96, 94, 93, 91, 90, 88,
        87, 86, 84, 83, 81, 80,
        79, 78, 76, 75, 74, 73,
        71, 70, 69, 68, 67, 65,
        64, 63, 62, 61, 60, 59,
        58, 57, 56, 55, 54, 53,
        52, 51, 50, 49, 48, 47,
        46, 45, 44, 43, 42, 41,
        40, 40, 39, 38, 37, 36,
        35, 35, 34, 33, 32, 31,
        31, 30, 29, 28, 28, 27,
        26, 25, 25, 24, 23, 23,
        22, 21, 21, 20, 19, 19,
        18, 17, 17, 16, 15, 15,
        14, 13, 13, 12, 12, 11,
        11, 10, 9, 9, 8, 8,
        7, 7, 6, 5, 5, 4,
        4, 3, 3, 2, 2, 1,
        1, 0,
    ];

    private readonly M2Memory? _mainRam;
    private readonly byte[]? _mainRamData;
    private readonly uint _ramMask;
    private readonly byte[] _tramData;
    private readonly M2Timer _doneTimer;
    private readonly uint[] _gc = new uint[GcWords];
    private readonly uint[] _se = new uint[SeWords];
    private readonly uint[] _es = new uint[EsWords];
    private readonly uint[] _tm = new uint[TmWords];
    private readonly uint[] _db = new uint[DbWords];
    private readonly uint[] _pip = new uint[PipWords];

    private TeState _state;
    private ulong _registerWriteCount;

    // Destination blender state (MAME m_dbstate; host state, not part of save states).
    private uint _dbStateX;
    private uint _dbStateY;
    private Rgba _dbStateTi;
    private byte _dbStateSsb;
    private Rgba _dbStateSrc;
    private byte _dbStateDsb;
    private Rgba _dbStateSrcPath;
    private Rgba _dbStateTexPath;
    private Rgba _dbStateBlend;
    private Rgba _dbStateDst;

    private bool _renderPipelinesValid;
    private DestinationPipeline _destinationPipeline;
    private TextureSampler _textureSampler;
    private TextureBlendPipeline _textureBlendPipeline;

    // Per-list statistics used by MAME's TEST_TIMING command-done delay.
    private uint _statTrianglesProcessed;
    private uint _statTexelReads;
    private uint _statPixelLoads;
    private uint _statPixelStores;
    private uint _statTexelBytes;
    private uint _statZBufferLoads;
    private uint _statZBufferStores;

    /// <summary>Initializes a new instance of the <see cref="M2TriangleEngine"/> class.</summary>
    /// <param name="scheduler">Deterministic scheduler used for the command-done timer.</param>
    /// <param name="mainRam">Optional shared main RAM used for command lists and rendering.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scheduler"/> is null.</exception>
    public M2TriangleEngine(M2Scheduler scheduler, M2Memory? mainRam = null)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _mainRam = mainRam;
        _mainRamData = mainRam?.Data;
        _ramMask = mainRam is null ? 0u : (uint)(mainRam.Size - 1);
        Tram = new M2Memory(TramBytes);
        _tramData = Tram.Data;
        _doneTimer = scheduler.CreateTimer("te-done", OnCommandDone);
        Reset();
    }

    /// <summary>Gets the 16 KB texture RAM window mapped at <c>0x000c0000</c>.</summary>
    public M2Memory Tram { get; }

    /// <summary>Gets or sets the callback invoked with the general TE interrupt line.</summary>
    public Action<bool>? GeneralInterruptHandler { get; set; }

    /// <summary>
    /// Gets or sets optional host-only phase timings for TE command-list execution.
    /// </summary>
    /// <remarks>Timings are never serialized into save states and do not affect rasterization.</remarks>
    public M2PerformanceTimings? PerformanceTimings { get; set; }

    /// <summary>Gets or sets the callback invoked with the deferred-instruction interrupt line.</summary>
    public Action<bool>? DeferredInstructionInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the immediate-instruction interrupt line.</summary>
    public Action<bool>? ImmediateInstructionInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the list-end interrupt line.</summary>
    public Action<bool>? ListEndInterruptHandler { get; set; }

    /// <summary>Gets or sets the callback invoked with the window-clip interrupt line.</summary>
    public Action<bool>? WindowClipInterruptHandler { get; set; }

    /// <summary>Gets a value indicating whether the engine state machine is running.</summary>
    public bool IsRunning => _state == TeState.Running;

    /// <summary>Gets the number of register writes observed for diagnostics.</summary>
    public ulong RegisterWriteCount => _registerWriteCount;

    /// <summary>Resets the register file, PIP RAM, interrupt lines, and engine state.</summary>
    public void Reset()
    {
        Array.Clear(_gc);
        Array.Clear(_se);
        Array.Clear(_es);
        Array.Clear(_tm);
        Array.Clear(_db);
        Array.Clear(_pip);
        _state = TeState.Stopped;
        _registerWriteCount = 0;
        _doneTimer.Cancel();
        ResetStatistics();
        ClearDuplicateBlendState();
        _renderPipelinesValid = false;
        UpdateInterrupts();
    }

    /// <summary>Reads a PIP palette word.</summary>
    /// <param name="index">Word index 0-255.</param>
    /// <returns>The palette word.</returns>
    public uint GetPipWord(int index) => _pip[index & 0xFF];

    /// <summary>Writes a PIP palette word.</summary>
    /// <param name="index">Word index 0-255.</param>
    /// <param name="value">Value to store.</param>
    public void SetPipWord(int index, uint value) => _pip[index & 0xFF] = value;

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(ReadRegisterWord(offset >> 2), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(ReadRegisterWord(offset >> 2), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ReadRegisterWord(offset >> 2);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadRegisterWord(offset >> 2) << 32) | ReadRegisterWord((offset + 4) >> 2);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~3u;
        WriteRegisterWord(aligned >> 2, M2RegisterLane.InsertByte(ReadWritableValue(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegisterWord(aligned >> 2, M2RegisterLane.InsertUInt16(ReadWritableValue(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteRegisterWord(offset >> 2, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteRegisterWord(offset >> 2, (uint)(value >> 32));
        WriteRegisterWord((offset + 4) >> 2, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)_state);
        writer.WriteUInt64(_registerWriteCount);
        WriteArray(writer, _gc);
        WriteArray(writer, _se);
        WriteArray(writer, _es);
        WriteArray(writer, _tm);
        WriteArray(writer, _db);
        WriteArray(writer, _pip);
        writer.WriteBytes(Tram.Span);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        byte state = reader.ReadByte();
        _state = state <= (byte)TeState.Running
            ? (TeState)state
            : throw new InvalidOperationException(FormattableString.Invariant($"Invalid M2 Triangle Engine state {state}."));
        _registerWriteCount = reader.ReadUInt64();
        ReadArray(reader, _gc);
        ReadArray(reader, _se);
        ReadArray(reader, _es);
        ReadArray(reader, _tm);
        ReadArray(reader, _db);
        ReadArray(reader, _pip);
        byte[] tram = new byte[Tram.Size];
        reader.ReadBytes(tram);
        Tram.Load(tram);
        _renderPipelinesValid = false;
    }

    private enum TeState : byte
    {
        Stopped = 0,
        Paused = 1,
        Running = 2,
    }

    private static void WriteArray(IStateWriter writer, uint[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            writer.WriteUInt32(values[i]);
        }
    }

    private static void ReadArray(IStateReader reader, uint[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadUInt32();
        }
    }

    private uint ReadWritableValue(uint alignedByteOffset)
    {
        return ReadRegisterWord(alignedByteOffset >> 2);
    }

    private uint ReadRegisterWord(uint wordOffset)
    {
        uint unit = (wordOffset >> 11) & 7;
        uint reg = wordOffset & 0x1FF;
        return unit switch
        {
            0 when reg < GcWords => _gc[reg],
            1 when reg < SeWords => _se[reg],
            2 when reg < EsWords => _es[reg],
            3 when reg < 0x100 => _pip[reg],
            3 when reg - 0x100 < TmWords => _tm[reg - 0x100],
            4 when reg < DbWords => _db[reg],
            _ => 0u,
        };
    }

    private void WriteRegisterWord(uint wordOffset, uint data)
    {
        uint unit = (wordOffset >> 11) & 7;
        uint reg = wordOffset & 0x1FF;
        uint mode = (wordOffset >> 9) & 3;
        _registerWriteCount++;
        if (unit is 0 or 3 or 4)
        {
            _renderPipelinesValid = false;
        }

        switch (unit)
        {
            case 0:
                WriteGcRegister(reg, data, mode);
                break;
            case 1 when reg < SeWords:
                _se[reg] = ApplyWriteMode(_se[reg], data, mode);
                break;
            case 2 when reg < EsWords:
                _es[reg] = ApplyWriteMode(_es[reg], data, mode);
                break;
            case 3 when reg < 0x100:
                _pip[reg] = data;
                break;
            case 3 when reg - 0x100 < TmWords:
                _tm[reg - 0x100] = ApplyWriteMode(_tm[reg - 0x100], data, mode);
                break;
            case 4 when reg < DbWords:
                _db[reg] = ApplyWriteMode(_db[reg], data, mode);
                break;
        }
    }

    private void WriteGcRegister(uint reg, uint data, uint mode)
    {
        switch (reg)
        {
            case GcMasterMode:
                WriteMasterMode(data, mode);
                break;
            case GcTeiCntl:
                WriteTeiCntl(data, mode);
                break;
            case GcTedCntl:
                WriteTedCntl(data, mode);
                break;
            case GcIntStatus:
                _gc[GcIntStatus] = ApplyWriteMode(_gc[GcIntStatus], data, mode);
                UpdateInterrupts();
                break;
            default:
                if (reg < GcWords)
                {
                    _gc[reg] = ApplyWriteMode(_gc[reg], data, mode);
                }

                break;
        }
    }

    private void WriteMasterMode(uint data, uint mode)
    {
        _gc[GcMasterMode] = ApplyWriteMode(_gc[GcMasterMode], data, mode);
        if ((_gc[GcMasterMode] & MasterModeReset) != 0)
        {
            _state = TeState.Stopped;
        }
    }

    private void WriteTeiCntl(uint data, uint mode)
    {
        uint newReg = ApplyWriteMode(0, data, mode);
        _gc[GcMasterMode] = ApplyWriteMode(_gc[GcMasterMode], data, mode);
        if ((newReg & TeiCntlStart) != 0)
        {
            _gc[GcIrp] = _gc[GcTeiCntlData];
            _state = TeState.Running;
            ExecuteTimed();
        }
        else if ((newReg & TeiCntlRestart) != 0)
        {
            _state = TeState.Running;
            ExecuteTimed();
        }
    }

    private void ExecuteTimed()
    {
        if (PerformanceTimings is not { } timings)
        {
            Execute();
            return;
        }

        long start = Stopwatch.GetTimestamp();
        Execute();
        timings.AddTeExecute(Stopwatch.GetTimestamp() - start);
    }

    private void WriteTedCntl(uint data, uint mode)
    {
        _gc[GcTedCntl] = ApplyWriteMode(_gc[GcTedCntl], data, mode);
        uint ted = _gc[GcTedCntl];
        if ((ted & TedCntlSync) != 0)
        {
            // Synchronization mode is not implemented in MAME.
        }
        else if ((ted & TedCntlPause) != 0)
        {
            _state = TeState.Paused;
        }
        else if ((ted & TedCntlInterrupt) != 0)
        {
            SetInterrupt(IntStatImmediate);
        }
        else if ((ted & TedCntlJumpRelative) != 0)
        {
            _gc[GcIrp] = unchecked(_gc[GcIrp] + _gc[GcTedCntlData]);
        }
        else if ((ted & TedCntlJumpAbsolute) != 0)
        {
            _gc[GcIrp] = _gc[GcTedCntlData];
        }
        else if ((ted & TedCntlLoadTexture) != 0)
        {
            LoadTexture();
        }
    }

    private static uint ApplyWriteMode(uint current, uint data, uint mode)
    {
        return mode switch
        {
            0 => data,
            2 => current | data,
            3 => current & ~data,
            1 => throw new NotSupportedException("TE register write mode 1 is invalid."),
            _ => current,
        };
    }

    private void SetInterrupt(uint mask)
    {
        _gc[GcIntStatus] |= mask;
        UpdateInterrupts();
    }

    private void UpdateInterrupts()
    {
        uint status = _gc[GcIntStatus];
        uint enable = _gc[GcIntEnable];
        GeneralInterruptHandler?.Invoke(((status & enable) & 0x0000_FF00) != 0);
        DeferredInstructionInterruptHandler?.Invoke((status & IntStatDeferredInstr) != 0);
        ImmediateInstructionInterruptHandler?.Invoke((status & IntStatImmediateInstr) != 0);
        ListEndInterruptHandler?.Invoke((status & IntStatListEnd) != 0);
        WindowClipInterruptHandler?.Invoke((status & IntStatWindowClip) != 0);
    }

    private void OnCommandDone(ulong param)
    {
        if ((_gc[GcMasterMode] & TeiCntlInt) != 0)
        {
            SetInterrupt(IntStatImmediateInstr);
        }
    }

    private void ResetStatistics()
    {
        _statTrianglesProcessed = 0;
        _statTexelReads = 0;
        _statPixelLoads = 0;
        _statPixelStores = 0;
        _statTexelBytes = 0;
        _statZBufferLoads = 0;
        _statZBufferStores = 0;
    }

    private void ClearDuplicateBlendState()
    {
        _dbStateX = 0;
        _dbStateY = 0;
        _dbStateTi = default;
        _dbStateSsb = 0;
        _dbStateSrc = default;
        _dbStateDsb = 0;
        _dbStateSrcPath = default;
        _dbStateTexPath = default;
        _dbStateBlend = default;
        _dbStateDst = default;
    }

    private byte[] GetRamData()
    {
        return _mainRamData
            ?? throw new InvalidOperationException("M2 Triangle Engine execution requires main RAM to be supplied at construction.");
    }

    private byte ReadBus8(uint address)
    {
        byte[] ram = GetRamData();
        uint offset = (address - M2Constants.MainRamBaseAddress) & _ramMask;
        return ram[offset];
    }

    private ushort ReadBus16(uint address)
    {
        byte[] ram = GetRamData();
        uint offset = (address - M2Constants.MainRamBaseAddress) & _ramMask;
        return (ushort)((ram[offset] << 8) | ram[offset + 1]);
    }

    private uint ReadBus32(uint address)
    {
        byte[] ram = GetRamData();
        uint offset = (address - M2Constants.MainRamBaseAddress) & _ramMask;
        return ((uint)ram[offset] << 24)
            | ((uint)ram[offset + 1] << 16)
            | ((uint)ram[offset + 2] << 8)
            | ram[offset + 3];
    }

    private void WriteBus16(uint address, ushort value)
    {
        byte[] ram = GetRamData();
        uint offset = (address - M2Constants.MainRamBaseAddress) & _ramMask;
        ram[offset] = (byte)(value >> 8);
        ram[offset + 1] = (byte)value;
    }

    private void WriteBus32(uint address, uint value)
    {
        byte[] ram = GetRamData();
        uint offset = (address - M2Constants.MainRamBaseAddress) & _ramMask;
        ram[offset] = (byte)(value >> 24);
        ram[offset + 1] = (byte)(value >> 16);
        ram[offset + 2] = (byte)(value >> 8);
        ram[offset + 3] = (byte)value;
    }

    private M2Memory GetRam()
    {
        return _mainRam
            ?? throw new InvalidOperationException("M2 Triangle Engine execution requires main RAM to be supplied at construction.");
    }

    private static uint GetRamOffsetFor(M2Memory ram, uint address)
    {
        uint mask = (uint)(ram.Size - 1);
        return (address - M2Constants.MainRamBaseAddress) & mask;
    }

    private uint ReadTramRawWord(uint rawIndex)
    {
        uint wordIndex = (rawIndex & (TramWords - 1)) ^ 1u;
        uint offset = wordIndex << 2;
        byte[] tram = _tramData;
        return ((uint)tram[offset] << 24)
            | ((uint)tram[offset + 1] << 16)
            | ((uint)tram[offset + 2] << 8)
            | tram[offset + 3];
    }

    private void WriteTramRawWord(uint rawIndex, uint value)
    {
        uint wordIndex = (rawIndex & (TramWords - 1)) ^ 1u;
        uint offset = wordIndex << 2;
        byte[] tram = _tramData;
        tram[offset] = (byte)(value >> 24);
        tram[offset + 1] = (byte)(value >> 16);
        tram[offset + 2] = (byte)(value >> 8);
        tram[offset + 3] = (byte)value;
    }

    private byte ReadTramRawByte(uint rawByteAddress)
    {
        uint cpuByteOffset = (rawByteAddress & (TramBytes - 1)) ^ 7u;
        return _tramData[cpuByteOffset];
    }

    private void WriteTramRawByte(uint rawByteAddress, byte value)
    {
        uint cpuByteOffset = (rawByteAddress & (TramBytes - 1)) ^ 7u;
        _tramData[cpuByteOffset] = value;
    }

    private void WritePipRam32(uint address, uint value)
    {
        uint offset = address & 0x3FF;
        for (int i = 0; i < 4; i++)
        {
            uint byteOffset = (offset + (uint)i) & 0x3FF;
            int wordIndex = (int)(byteOffset >> 2);
            int lane = (int)(byteOffset & 3);
            int shift = lane * 8;
            uint mask = 0xFFu << shift;
            uint byteValue = (value >> (i * 8)) & 0xFFu;
            _pip[wordIndex] = (_pip[wordIndex] & ~mask) | (byteValue << shift);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SeVertex
    {
        public float X;
        public float Y;
        public float R;
        public float G;
        public float B;
        public float A;
        public float W;
        public float Uw;
        public float Vw;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SlopeParams
    {
        public float Y23;
        public float Y31;
        public float Y12;
        public float X23;
        public float X31;
        public float X12;
        public float XStepLong;
        public float IAria;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rgba
    {
        public byte R;
        public byte G;
        public byte B;
        public byte A;
    }
}
