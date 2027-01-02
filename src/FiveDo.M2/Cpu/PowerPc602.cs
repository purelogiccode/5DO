using System;
using System.Runtime.CompilerServices;
using FiveDo.Core;

namespace FiveDo.M2.Cpu;

/// <summary>Kind of memory access performed by the PowerPC 602.</summary>
public enum M2CpuAccessType
{
    /// <summary>Instruction fetch.</summary>
    Fetch,

    /// <summary>Data read.</summary>
    Read,

    /// <summary>Data write.</summary>
    Write,
}

/// <summary>
/// Interpreted PowerPC 602 core used by the 3DO M2 machine.
/// </summary>
/// <remarks>
/// The implementation follows MAME's PowerPC 602 compatible semantics: single-precision
/// arithmetic rounds through double precision, division by zero and signed overflow return
/// zero, and BAT translation follows the 603-style MMU used by the M2 driver.
/// </remarks>
public sealed partial class PowerPc602 : IM2Stateful
{
    private const uint MsrDr = 0x0000_0010;
    private const uint MsrIr = 0x0000_0020;
    private const uint MsrIp = 0x0000_0040;
    private const uint MsrPr = 0x0000_4000;
    private const uint MsrEe = 0x0000_8000;
    private const uint MsrTgpr = 0x0002_0000;
    private const uint MsrPow = 0x0004_0000;
    private const uint MsrSa602 = 0x0040_0000;
    private const uint MsrAp602 = 0x0080_0000;
    private const uint MsrMask = 0x87C0_FFFF;

    private const uint Xerso = 0x8000_0000;
    private const uint XerOv = 0x4000_0000;
    private const uint XerCa = 0x2000_0000;

    private const uint SprXer = 0x001;
    private const uint SprLr = 0x008;
    private const uint SprCtr = 0x009;
    private const uint SprDsisr = 0x012;
    private const uint SprDar = 0x013;
    private const uint SprDec = 0x016;
    private const uint SprSdr1 = 0x019;
    private const uint SprSrr0 = 0x01A;
    private const uint SprSrr1 = 0x01B;
    private const uint SprTblRead = 0x10C;
    private const uint SprTbuRead = 0x10D;
    private const uint SprTblWrite = 0x11C;
    private const uint SprTbuWrite = 0x11D;
    private const uint SprPvr = 0x11F;
    private const uint SprSprg0 = 0x110;
    private const uint SprSprg1 = 0x111;
    private const uint SprSprg2 = 0x112;
    private const uint SprSprg3 = 0x113;
    private const uint SprIbat0U = 0x210;
    private const uint SprDbat0U = 0x218;
    private const uint SprTcr602 = 0x3D8;
    private const uint SprIbr602 = 0x3DA;
    private const uint SprEsasrr602 = 0x3DB;
    private const uint SprSebr602 = 0x3DE;
    private const uint SprSer602 = 0x3DF;
    private const uint SprSp602 = 0x3FD;
    private const uint SprLt602 = 0x3FE;
    private const uint SprDmiss603 = 0x3D0;
    private const uint SprDcmp603 = 0x3D1;
    private const uint SprHash1 = 0x3D2;
    private const uint SprHash2 = 0x3D3;
    private const uint SprImiss603 = 0x3D4;
    private const uint SprIcmp603 = 0x3D5;
    private const uint SprRpa603 = 0x3D6;
    private const uint SprHid0 = 0x3F0;
    private const uint SprHid1 = 0x3F1;
    private const uint SprIabr = 0x3F2;
    private const uint SprHid2 = 0x3F3;
    private const uint SprDabr = 0x3F5;

    private const int TimeBaseDivisor = 8;

    private const uint Pvr602 = 0x0005_0200;

    private const uint DsisrNotFound = 0x4000_0000;
    private const uint DsisrProtected = 0x0800_0000;
    private const uint DsisrDirectStore = 0x0400_0000;
    private const uint DsisrStore = 0x0200_0000;
    private const uint DsisrNoExecute = 0x1000_0000;
    private const uint Srr1Key = 0x0008_0000;
    private const uint Srr1Instruction = 0x0004_0000;
    private const uint Srr1Way = 0x0002_0000;
    private const uint Srr1Load = 0x0001_0000;

    private const int ExceptionDsi = 3;
    private const int ExceptionIsi = 4;
    private const int ExceptionExternal = 5;
    private const int ExceptionAlignment = 6;
    private const int ExceptionProgram = 7;
    private const int ExceptionFpUnavailable = 8;
    private const int ExceptionDecrementer = 9;
    private const int ExceptionSyscall = 12;
    private const int ExceptionTrace = 13;
    private const int ExceptionFpAssist = 14;
    private const int ExceptionItlbMiss = 16;
    private const int ExceptionDtlbMissLoad = 17;
    private const int ExceptionDtlbMissStore = 18;
    private const int ExceptionSmi = 20;

    private readonly IM2MemoryBus _bus;
    private readonly M2Scheduler? _scheduler;
    private readonly M2Memory? _fastRam;
    private readonly M2Memory? _fastBootRom;
    private readonly M2Timer? _decrementerTimer;
    private readonly uint[] _gpr = new uint[32];
    private readonly double[] _fpr = new double[32];
    private readonly uint[] _spr = new uint[1024];
    private readonly uint[] _sr = new uint[16];

    private uint _cr;
    private uint _pc;
    private uint _msr;
    private uint _currentMode;
    private uint _xer;
    private uint _fpscr;
    private uint _irqPending;
    private ulong _cycles;
    private long _timeBaseZeroCycles;
    private long _decrementerZeroCycles;
    private uint _reservationAddress;
    private bool _reservationValid;
    private long _instructionsExecuted;

    /// <summary>Initializes a new PowerPC 602 interpreter.</summary>
    /// <param name="bus">Physical memory bus.</param>
    /// <param name="mainRam">Optional main RAM used for fast non-side-effecting reads and instruction fetches.</param>
    /// <param name="bootRom">Optional boot ROM used for fast instruction fetches.</param>
    /// <param name="ramCodePageFlags">Optional shared main-RAM code-page bitmap for JIT stores.</param>
    /// <param name="scheduler">Optional scheduler used to report per-cycle time during batched execution.</param>
    public PowerPc602(IM2MemoryBus bus, M2Memory? mainRam = null, M2Memory? bootRom = null, byte[]? ramCodePageFlags = null, M2Scheduler? scheduler = null)
    {
        ArgumentNullException.ThrowIfNull(bus);
        _bus = bus;
        _scheduler = scheduler;
        _fastRam = mainRam;
        _fastBootRom = bootRom;
        _ramCodePageFlags = ramCodePageFlags ?? new byte[0x1000];
        if (bus is M2Bus m2Bus)
        {
            if (_fastRam is null)
            {
                _fastRam = m2Bus.FindMemoryRegion(M2Constants.MainRamBaseAddress, M2Constants.MainRamMaxSize);
            }

            m2Bus.RamCodePageFlags = _ramCodePageFlags;
            m2Bus.CodeWriteObserver += NotifyCodeWrite;
            m2Bus.AccessObserverChanged += OnBusAccessObserverChanged;
        }

        if (_scheduler is not null)
        {
            _decrementerTimer = _scheduler.CreateTimer("ppc-dec", OnDecrementerTimer);
        }

        Reset();
    }

    /// <summary>Gets the 32 general-purpose registers.</summary>
    public uint[] Gpr => _gpr;

    /// <summary>Gets the 32 floating-point registers.</summary>
    public double[] Fpr => _fpr;

    /// <summary>Gets the 1,024 architectural SPR slots.</summary>
    public uint[] Spr => _spr;

    /// <summary>Gets the 16 segment registers.</summary>
    public uint[] Sr => _sr;

    /// <summary>Gets or sets the program counter.</summary>
    public uint Pc
    {
        get => _pc;
        set => _pc = value;
    }

    /// <summary>Gets or sets the machine state register.</summary>
    public uint Msr
    {
        get => _msr;
        set => SetMsr(value);
    }

    /// <summary>Gets or sets the packed 32-bit condition register.</summary>
    public uint Cr
    {
        get => _cr;
        set => _cr = value;
    }

    /// <summary>Gets or sets the fixed-point exception register.</summary>
    public uint Xer
    {
        get => _xer;
        set => _xer = value;
    }

    /// <summary>Gets or sets the floating-point status and control register.</summary>
    public uint Fpscr
    {
        get => _fpscr;
        set => _fpscr = value;
    }

    /// <summary>Gets or sets the link register.</summary>
    public uint Lr
    {
        get => _spr[SprLr];
        set => _spr[SprLr] = value;
    }

    /// <summary>Gets or sets the count register.</summary>
    public uint Ctr
    {
        get => _spr[SprCtr];
        set => _spr[SprCtr] = value;
    }

    /// <summary>Gets or sets the save/restore register 0.</summary>
    public uint Srr0
    {
        get => _spr[SprSrr0];
        set => _spr[SprSrr0] = value;
    }

    /// <summary>Gets or sets the save/restore register 1.</summary>
    public uint Srr1
    {
        get => _spr[SprSrr1];
        set => _spr[SprSrr1] = value;
    }

    /// <summary>Gets or sets the decrementer register value.</summary>
    public uint Dec
    {
        get
        {
            long cyclesUntilZero = _decrementerZeroCycles - unchecked((long)_cycles);
            if (cyclesUntilZero < 0)
            {
                cyclesUntilZero = 0;
            }

            return (uint)((ulong)cyclesUntilZero / TimeBaseDivisor);
        }
        set
        {
            uint current = Dec;
            ulong cyclesUntilDone = ((ulong)value + 1) * TimeBaseDivisor;
            _decrementerZeroCycles = unchecked((long)_cycles + (long)cyclesUntilDone);
            ScheduleDecrementerTimer();
            if ((int)current >= 0 && (int)value < 0)
            {
                _irqPending |= 0x02;
            }
        }
    }

    /// <summary>Gets or sets the 56-bit time base value.</summary>
    /// <remarks>The time base advances once per 8 CPU clock cycles, matching MAME's bus-clock / 4 rate.</remarks>
    public ulong TimeBase
    {
        get => unchecked((ulong)(unchecked((long)_cycles) - _timeBaseZeroCycles)) / TimeBaseDivisor;
        set => _timeBaseZeroCycles = unchecked((long)_cycles - unchecked((long)(value * TimeBaseDivisor)));
    }

    /// <summary>Gets the number of CPU clock cycles elapsed since reset.</summary>
    public ulong CpuCycles => _cycles;

    /// <summary>Gets the number of fetched instructions executed since the last reset (telemetry only).</summary>
    public long InstructionsExecuted => _instructionsExecuted;

    /// <summary>
    /// Gets or sets optional host-only performance counters for profiling.
    /// </summary>
    /// <remarks>Counters are never serialized into save states and do not affect emulation.</remarks>
    public M2CpuPerformanceCounters? PerformanceCounters { get; set; }

    /// <summary>Gets the pending interrupt bits: bit 0 external, bit 1 decrementer, bit 2 system management.</summary>
    public uint PendingInterrupts => _irqPending;

    /// <summary>Gets whether external interrupts are enabled in MSR (<c>EE</c>).</summary>
    public bool ExternalInterruptsEnabled => (_msr & MsrEe) != 0;

    /// <summary>Asserts or clears the external interrupt input line.</summary>
    /// <param name="asserted"><see langword="true"/> to assert the interrupt line.</param>
    public void SetExternalInterrupt(bool asserted)
    {
        if (asserted)
        {
            _irqPending |= 0x01;
        }
        else
        {
            _irqPending &= ~0x01u;
        }
    }

    /// <summary>Raises a system management interrupt.</summary>
    /// <param name="asserted"><see langword="true"/> to assert the interrupt line.</param>
    public void SetSystemManagementInterrupt(bool asserted)
    {
        if (asserted)
        {
            _irqPending |= 0x04;
        }
        else
        {
            _irqPending &= ~0x04u;
        }
    }

    /// <summary>Resets the CPU to its power-on state.</summary>
    public void Reset()
    {
        Array.Clear(_gpr);
        Array.Clear(_fpr);
        Array.Clear(_spr);
        Array.Clear(_sr);
        _cr = 0;
        _pc = 0xFFF0_0100;
        _msr = MsrIp;
        UpdateCurrentMode();
        _xer = 0;
        _fpscr = 0;
        _irqPending = 0;
        _cycles = 0;
        _instructionsExecuted = 0;
        _timeBaseZeroCycles = 0;
        _decrementerZeroCycles = (long)TimeBaseDivisor << 32;
        _reservationAddress = 0;
        _reservationValid = false;
        _standaloneTime = 0;
        _softResetPending = false;
        ResetMmuState();
        FlushVtlbDynamic();
        ResetInstructionTimingState();
        _spr[SprHid0] = 1;
        ScheduleDecrementerTimer();
        InvalidateCodeCache();
        RefreshMemoryInlineKind();
    }

    internal void RequestSoftReset()
    {
        _softResetPending = true;
    }

    /// <summary>
    /// Resets the CPU core for a CDE-triggered soft reset while preserving the
    /// general/segment register state saved by the boot ROM's soft-reset path.
    /// </summary>
    /// <remarks>
    /// Mirrors MAME's PowerPC device reset behavior: PC/MSR/HID0/SRR0/SRR1/ESASRR
    /// return to their reset values, the time base and decrementer are re-zeroed,
    /// and pending interrupts/JIT state are cleared, while GPRs/FPRs/SPRs/SRs are
    /// preserved so the ROM's Dipir return path can restore its context via SR15.
    /// </remarks>
    public void SoftReset()
    {
        if ((_msr & MsrTgpr) != 0)
        {
            SwapTgpr();
        }

        _pc = 0xFFF0_0100;
        _msr = MsrIp;
        UpdateCurrentMode();
        _spr[SprSrr0] = 0;
        _spr[SprSrr1] = 0;
        _spr[SprHid0] = 1;
        _spr[SprEsasrr602] = 0;
        _irqPending = 0;
        _reservationAddress = 0;
        _reservationValid = false;
        _timeBaseZeroCycles = unchecked((long)_cycles);
        _decrementerZeroCycles = unchecked((long)_cycles + ((long)TimeBaseDivisor << 32));
        FlushVtlbDynamic();
        ResetInstructionTimingState();
        ScheduleDecrementerTimer();
        InvalidateCodeCache();
        RefreshMemoryInlineKind();
    }

    /// <summary>Executes one instruction or delivers a pending interrupt.</summary>
    public void Step()
    {
        UpdateDecrementer();
        if ((_irqPending & 0x07) != 0 && (_msr & MsrEe) != 0)
        {
            TakeInterrupt(_pc);
            ResetInstructionTimingState();
            _cycles++;
            _standaloneTime = _cycles;
            return;
        }

        if ((_msr & MsrPow) != 0)
        {
            // MSR[POW] sleeps until an enabled interrupt is delivered; MAME saves
            // the instruction after MTMSR as the resume PC.
            ResetInstructionTimingState();
            _cycles++;
            _standaloneTime = _cycles;
            return;
        }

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
            _standaloneTime = _cycles;
            return;
        }

        _pc = pc + 4;
        try
        {
            ExecuteInstruction(instruction, pc);
        }
        catch (CpuException exception)
        {
            TakeException(exception, pc);
            ResetInstructionTimingState();
            _cycles++;
            _standaloneTime = _cycles;
            return;
        }

        int cycles = DescribeInstruction(instruction, pc, prevWritesCr: false).Cycles;
        if (cycles > 0)
        {
            _cycles += (ulong)cycles;
        }

        _pendingCycles = 0;
        _checkInts = false;
        _standaloneTime = _cycles;
        if (_softResetPending)
        {
            _softResetPending = false;
            SoftReset();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateDecrementer()
    {
        if (_scheduler is not null)
        {
            return;
        }

        if (unchecked((long)_cycles) >= _decrementerZeroCycles)
        {
            _irqPending |= 0x02;
            _decrementerZeroCycles = unchecked(_decrementerZeroCycles + ((long)TimeBaseDivisor << 32));
        }
    }

    private void ScheduleDecrementerTimer()
    {
        _decrementerTimer?.ScheduleAt(unchecked((ulong)_decrementerZeroCycles));
    }

    private void OnDecrementerTimer(ulong param)
    {
        _ = param;
        _irqPending |= 0x02;
        _decrementerZeroCycles = unchecked(_decrementerZeroCycles + ((long)TimeBaseDivisor << 32));
        ScheduleDecrementerTimer();
    }

    private void TakeInterrupt(uint pc)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.InterruptDeliveries++;
        }

        _externalControlTransfer = true;
        uint srr1 = _msr & MsrMask;
        int vector;
        if ((_irqPending & 0x04) != 0)
        {
            vector = ExceptionSmi;
            srr1 &= 0x0000_FFFF;
        }
        else if ((_irqPending & 0x01) != 0)
        {
            vector = ExceptionExternal;
        }
        else
        {
            vector = ExceptionDecrementer;
            _irqPending &= ~0x02u;
        }

        _spr[SprSrr0] = pc;
        _spr[SprSrr1] = srr1;
        SetMsr(_msr & ~(MsrIr | MsrDr | MsrPr | MsrEe | MsrPow | MsrTgpr));
        _pc = ExceptionVectorBase() | ExceptionVector(vector);
    }

    /// <summary>Translates an effective address to a physical address.</summary>
    /// <param name="effectiveAddress">Effective address.</param>
    /// <param name="accessType">Kind of access.</param>
    /// <returns>The physical address.</returns>
    public uint TranslateAddress(uint effectiveAddress, M2CpuAccessType accessType)
    {
        bool fetch = accessType == M2CpuAccessType.Fetch;
        uint translationBit = fetch ? MsrIr : MsrDr;
        if ((_msr & translationBit) == 0)
        {
            return effectiveAddress;
        }

        bool user = IsUserTranslationAccess();
        if (IsProtectionOnlyMode()
            && TryLookupProtectionOnlyCache(fetch, effectiveAddress, accessType))
        {
            return effectiveAddress;
        }

        if (PerformanceCounters is { } counters)
        {
            counters.TranslationSlowPathCalls++;
        }

        int transpriv = user ? 0 : 1;
        uint batBase = fetch ? SprIbat0U : SprDbat0U;
        for (int bat = 0; bat < 4; bat++)
        {
            uint upper = _spr[batBase + (uint)(2 * bat)];
            if (((upper >> transpriv) & 1) != 0)
            {
                uint mask = (~upper << 15) & 0xFFFE_0000u;
                if ((effectiveAddress & mask) == (upper & mask))
                {
                    uint lower = _spr[batBase + (uint)(2 * bat + 1)];
                    if (fetch && (lower & 0x400u) != 0)
                    {
                        throw new CpuException(ExceptionIsi, DsisrNoExecute, effectiveAddress);
                    }

                    if (!PageAccessAllowed(accessType, 1, lower & 3))
                    {
                        uint dsisr = DsisrProtected | (accessType == M2CpuAccessType.Write ? DsisrStore : 0);
                        throw new CpuException(
                            fetch ? ExceptionIsi : ExceptionDsi,
                            dsisr,
                            effectiveAddress);
                    }

                    return (lower & mask) | (effectiveAddress & ~mask);
                }
            }
        }

        if (IsProtectionOnlyMode())
        {
            return TranslateProtectionOnly(effectiveAddress, accessType, fetch);
        }

        return TranslateNormalPage(effectiveAddress, accessType, fetch, user);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_pc);
        writer.WriteUInt32(_msr);
        writer.WriteUInt32(_cr);
        writer.WriteUInt32(_xer);
        writer.WriteUInt32(_fpscr);
        writer.WriteUInt64(_cycles);
        writer.WriteUInt64(unchecked((ulong)_timeBaseZeroCycles));
        writer.WriteUInt64(unchecked((ulong)_decrementerZeroCycles));
        writer.WriteUInt32(_irqPending);
        writer.WriteUInt32(_reservationAddress);
        writer.WriteBoolean(_reservationValid);
        writer.WriteInt32(_pendingCycles);
        writer.WriteBoolean(_checkInts);
        writer.WriteBoolean(_softResetPending);
        writer.WriteUInt64(_standaloneTime);
        writer.WriteInt64(_instructionsExecuted);
        SaveVtlb(writer);
        SaveMmuState(writer);
        for (int i = 0; i < _gpr.Length; i++)
        {
            writer.WriteUInt32(_gpr[i]);
        }

        for (int i = 0; i < _fpr.Length; i++)
        {
            writer.WriteDouble(_fpr[i]);
        }

        for (int i = 0; i < _spr.Length; i++)
        {
            writer.WriteUInt32(_spr[i]);
        }

        for (int i = 0; i < _sr.Length; i++)
        {
            writer.WriteUInt32(_sr[i]);
        }

        SaveCodeCache(writer);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _pc = reader.ReadUInt32();
        _msr = reader.ReadUInt32();
        UpdateCurrentMode();
        _cr = reader.ReadUInt32();
        _xer = reader.ReadUInt32();
        _fpscr = reader.ReadUInt32();
        _cycles = reader.ReadUInt64();
        _timeBaseZeroCycles = unchecked((long)reader.ReadUInt64());
        _decrementerZeroCycles = unchecked((long)reader.ReadUInt64());
        _irqPending = reader.ReadUInt32();
        _reservationAddress = reader.ReadUInt32();
        _reservationValid = reader.ReadBoolean();
        _pendingCycles = reader.ReadInt32();
        _checkInts = reader.ReadBoolean();
        _softResetPending = reader.ReadBoolean();
        _standaloneTime = reader.ReadUInt64();
        _instructionsExecuted = reader.ReadInt64();
        LoadVtlb(reader);
        LoadMmuState(reader);
        _lastBranchTaken = false;
        _sliceExited = false;
        _sliceAborted = false;
        for (int i = 0; i < _gpr.Length; i++)
        {
            _gpr[i] = reader.ReadUInt32();
        }

        for (int i = 0; i < _fpr.Length; i++)
        {
            _fpr[i] = reader.ReadDouble();
        }

        for (int i = 0; i < _spr.Length; i++)
        {
            _spr[i] = reader.ReadUInt32();
        }

        for (int i = 0; i < _sr.Length; i++)
        {
            _sr[i] = reader.ReadUInt32();
        }

        LoadCodeCache(reader);
        RefreshMemoryInlineKind();
    }

    private static bool PageAccessAllowed(M2CpuAccessType accessType, int key, uint protbits)
    {
        if (key == 0)
        {
            return accessType == M2CpuAccessType.Write ? protbits != 3 : true;
        }

        return accessType == M2CpuAccessType.Write ? protbits == 2 : protbits != 0;
    }

    private uint FetchInstruction(uint pc)
    {
        uint physical = TranslateAddress(pc, M2CpuAccessType.Fetch);
        return ReadInstructionWord(physical);
    }

    private void TakeException(CpuException exception, uint pc)
    {
        uint srr1 = _msr & MsrMask;
        uint nextMsr = _msr & ~(MsrIr | MsrDr | MsrPr | MsrEe | MsrPow | MsrTgpr);
        bool isTlbMiss = exception.Vector is ExceptionItlbMiss or ExceptionDtlbMissLoad or ExceptionDtlbMissStore;
        if (isTlbMiss)
        {
            bool instruction = exception.Vector == ExceptionItlbMiss;
            bool load = exception.Vector == ExceptionDtlbMissLoad;
            PopulateTlbMissState(
                instruction,
                exception.Address,
                exception.TlbWay,
                out bool key,
                out int way);
            srr1 = (srr1 & ~0xF000_0000u) | (_cr & 0xF000_0000u);
            srr1 &= ~0x000F_0000u;
            if (key)
            {
                srr1 |= Srr1Key;
            }

            if (instruction)
            {
                srr1 |= Srr1Instruction;
            }

            if (way != 0)
            {
                srr1 |= Srr1Way;
            }

            if (load)
            {
                srr1 |= Srr1Load;
            }

            nextMsr &= ~(MsrSa602 | MsrAp602);
            nextMsr |= MsrTgpr;
        }
        else
        {
            switch (exception.Vector)
            {
                case ExceptionDsi:
                    _spr[SprDar] = exception.Address;
                    _spr[SprDsisr] = exception.Dsisr;
                    break;
                case ExceptionIsi:
                    srr1 |= exception.Dsisr & 0x1800_0000;
                    break;
                case ExceptionProgram:
                    srr1 |= exception.Dsisr & 0x001F_0000;
                    break;
            }
        }

        _spr[SprSrr0] = pc;
        _spr[SprSrr1] = srr1;
        SetMsr(nextMsr);
        _pc = ExceptionVectorBase() | ExceptionVector(exception.Vector);
    }

    private uint ExceptionVectorBase()
    {
        return (_msr & MsrIp) != 0 ? 0xFFF0_0000u : _spr[SprIbr602];
    }

    private static uint ExceptionVector(int vector) => vector switch
    {
        ExceptionDsi => 0x0000_0300,
        ExceptionIsi => 0x0000_0400,
        ExceptionExternal => 0x0000_0500,
        ExceptionAlignment => 0x0000_0600,
        ExceptionProgram => 0x0000_0700,
        ExceptionFpUnavailable => 0x0000_0800,
        ExceptionDecrementer => 0x0000_0900,
        ExceptionSyscall => 0x0000_0C00,
        ExceptionTrace => 0x0000_0D00,
        ExceptionFpAssist => 0x0000_0E00,
        ExceptionItlbMiss => 0x0000_1000,
        ExceptionDtlbMissLoad => 0x0000_1100,
        ExceptionDtlbMissStore => 0x0000_1200,
        ExceptionSmi => 0x0000_1400,
        _ => 0x0000_0700,
    };

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S1144:Unused private types or members should be removed",
        Justification = "Standard exception constructors are required by RCS1194.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "UnusedMember.Local",
        Justification = "Standard exception constructors are required by RCS1194.")]
    private sealed class CpuException : Exception
    {
        public CpuException()
        {
        }

        public CpuException(string message)
            : base(message)
        {
        }

        public CpuException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        public CpuException(int vector, uint dsisr, uint address)
            : base("PowerPC 602 exception.")
        {
            Vector = vector;
            Dsisr = dsisr;
            Address = address;
        }

        public int Vector { get; }

        public uint Dsisr { get; }

        public uint Address { get; }

        public int TlbWay { get; init; } = -1;
    }
}
