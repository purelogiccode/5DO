using System;
using System.Collections.Generic;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// 3DO M2 CDE (CD Engine) ASIC mapped in slot 4 at physical address <c>0x04000000</c>.
/// </summary>
/// <remarks>
/// Models MAME's <c>m2_cde_device</c>: interrupt/status and enable registers,
/// system configuration, BioBus device setup, the BioBus DMA channels, the CD
/// serial command/status FIFO, and the two CD-to-main-RAM DMA channels backed by
/// an LCCD drive model. Unsupported PowerBus-to-BioBus DMA throws
/// <see cref="NotSupportedException"/> instead of silently corrupting memory.
/// </remarks>
public sealed class M2Cde : IM2BusDevice, IM2Stateful
{
    /// <summary>Arcade board system configuration value used by the Konami M2 sets.</summary>
    public const uint ArcadeSystemConfig = 0x6365_9000;

    /// <summary>
    /// 3DO M2 home FZ-35S active-low system configuration: player system, Japanese
    /// language, BT9103 NTSC video encoder, and Asahi DAC audio configuration.
    /// </summary>
    public const uint HomeSystemConfig = 0xFFFF_F7FB;

    private const uint RegDeviceId = 0x000;
    private const uint RegVersion = 0x004;
    private const uint RegSdbgCntl = 0x00C;
    private const uint RegSdbgRd = 0x010;
    private const uint RegSdbgWrt = 0x014;
    private const uint RegIntStatus = 0x018;
    private const uint RegIntEnable = 0x01C;
    private const uint RegResetCntl = 0x020;
    private const uint RegGpio1 = 0x030;
    private const uint RegGpio2 = 0x034;
    private const uint RegCdCmdWrt = 0x028;
    private const uint RegCdStsRd = 0x02C;
    private const uint RegDevDetect = 0x200;
    private const uint RegBblock = 0x204;
    private const uint RegBblockEn = 0x208;
    private const uint RegDev5Conf = 0x20C;
    private const uint RegDevState = 0x210;
    private const uint RegDev6Conf = 0x214;
    private const uint RegDev5VisaConf = 0x218;
    private const uint RegDev6VisaConf = 0x21C;
    private const uint RegUniqIdCmd = 0x220;
    private const uint RegUniqIdRd = 0x224;
    private const uint UniqIdOpMask = 0x0007_0000;
    private const uint UniqIdOpReset = 0x0001_0000;
    private const uint UniqIdOpRead = 0x0002_0000;
    private const uint UniqIdOpWrite = 0x0004_0000;
    private const uint UniqIdWriteOneLimit = 0x0000_2000;
    private const uint RegDevError = 0x228;
    private const uint RegDev7Conf = 0x22C;
    private const uint RegDev7VisaConf = 0x230;
    private const uint RegSystemConf = 0x280;
    private const uint RegVisaDis = 0x284;
    private const uint RegMicroRws = 0x290;
    private const uint RegMicroWi = 0x294;
    private const uint RegMicroWob = 0x298;
    private const uint RegMicroWo = 0x29C;
    private const uint RegMicroStatus = 0x2A0;
    private const uint RegDev0Setup = 0x240;
    private const uint RegDev7CycleTime = 0x27C;
    private const uint RegDma1Cntl = 0x1000;
    private const uint RegDma1Cbad = 0x1004;
    private const uint RegDma1Cpad = 0x1008;
    private const uint RegDma1Ccnt = 0x100C;
    private const uint RegDma1Nbad = 0x1014;
    private const uint RegDma1Npad = 0x1018;
    private const uint RegDma1Ncnt = 0x101C;
    private const uint RegDma2Cntl = 0x1020;
    private const uint RegDma2Cbad = 0x1024;
    private const uint RegDma2Cpad = 0x1028;
    private const uint RegDma2Ccnt = 0x102C;
    private const uint RegDma2Nbad = 0x1034;
    private const uint RegDma2Npad = 0x1038;
    private const uint RegDma2Ncnt = 0x103C;
    private const uint RegCdDma1Cntl = 0x300;
    private const uint RegCdDma1Cpad = 0x308;
    private const uint RegCdDma1Ccnt = 0x30C;
    private const uint RegCdDma1Npad = 0x318;
    private const uint RegCdDma1Ncnt = 0x31C;
    private const uint RegCdDma2Cntl = 0x320;
    private const uint RegCdDma2Cpad = 0x328;
    private const uint RegCdDma2Ccnt = 0x32C;
    private const uint RegCdDma2Npad = 0x338;
    private const uint RegCdDma2Ncnt = 0x33C;
    private const uint ClearModeBit = 0x400;

    private const uint IntSdbgWrtDone = 0x1000_0000;
    private const uint IntIdReady = 0x0010_0000;
    private const uint IntCdDma2Overflow = 0x0000_4000;
    private const uint IntCdDma1Overflow = 0x0000_2000;
    private const uint IntCdDma2Done = 0x0000_0800;
    private const uint IntCdDma1Done = 0x0000_0400;
    private const uint IntDma2Done = 0x0000_0100;
    private const uint IntDma1Done = 0x0000_0080;
    private const uint IntCdCmdWrtDone = 0x0000_0020;
    private const uint IntCdStsRdDone = 0x0000_0010;
    private const uint IntCdStsFlDone = 0x0000_0008;
    private const uint IntGpio1Int = 0x0000_0004;
    private const uint IntGpio2Int = 0x0000_0002;
    private const uint GpioOutValue = 0x0000_0001;
    private const uint GpioDirection = 0x0000_0002;
    private const uint GpioOutputSelect = 0x0000_0004;
    private const uint GpioInterruptNeg = 0x0000_0008;
    private const uint GpioInterruptPos = 0x0000_0010;
    private const uint GpioReadValue = 0x0000_0020;
    private const uint GpioWritableMask =
        GpioOutValue | GpioDirection | GpioOutputSelect | GpioInterruptNeg | GpioInterruptPos;
    private const uint MicroStatusArcadeInFull = 0x0000_0020;
    private const uint CdStatusReady = 0x0000_0100;
    private const uint CdStatusFifoEmptyHandshake = 0x0000_0180;
    private const int CdStatusFifoLength = 16;

    private const uint DmaDirection = 0x0000_0400;
    private const uint DmaReset = 0x0000_0200;
    private const uint DmaCurrentValid = 0x0000_0080;
    private const uint DmaNextValid = 0x0000_0040;
    private const uint DmaGoForever = 0x0000_0020;

    private const uint DevDataWidth16 = 0x0000_0800;
    private const uint DevReadSetupIo = 0x0000_E000;

    private readonly IM2MemoryBus _cpu1Bus;
    private readonly M2Timer _cdReadyTimer;
    private readonly M2Timer _cdCommandTimer;
    private readonly M2Timer _cdStatusTimer;
    private readonly M2Timer[] _dmaTimers = new M2Timer[2];
    private readonly bool _hasLccd;
    private readonly bool _hasMicroSlot;
    private readonly M2LccdDrive _lccd;
    private readonly M2MicroSlot _microSlot;
    private readonly M2Pcmcia _pcmcia;
    private readonly Queue<uint> _pendingCdCommands = new();
    private readonly Queue<byte[]> _pendingStatusPackets = new();
    private readonly byte[] _statusFifo = new byte[CdStatusFifoLength];
    private readonly byte[] _statusChunkBuffer = new byte[CdStatusFifoLength];
    private readonly uint[] _bioSetup = new uint[8];
    private readonly uint[] _bioCycleTime = new uint[8];
    private readonly uint[] _dmaCntl = new uint[2];
    private readonly uint[] _dmaCbad = new uint[2];
    private readonly uint[] _dmaCpad = new uint[2];
    private readonly uint[] _dmaCcnt = new uint[2];
    private readonly uint[] _dmaNbad = new uint[2];
    private readonly uint[] _dmaNpad = new uint[2];
    private readonly uint[] _dmaNcnt = new uint[2];
    private readonly uint[] _cdDmaCntl = new uint[2];
    private readonly uint[] _cdDmaCpad = new uint[2];
    private readonly uint[] _cdDmaCcnt = new uint[2];
    private readonly uint[] _cdDmaNpad = new uint[2];
    private readonly uint[] _cdDmaNcnt = new uint[2];

    private uint _sdbgCntl;
    private uint _sdbgIn;
    private uint _intStatus;
    private uint _intEnable;
    private uint _bblock;
    private uint _bblockEn;
    private uint _syscfg;
    private uint _visaDis;
    private uint _gpio1;
    private uint _gpio2;
    private bool _gpio1Input;
    private bool _gpio2Input;
    private int _statusFifoOffset;
    private int _statusFifoCount;
    private int _statusChunkCount;
    private bool _statusHandshakeArmed;
    private readonly bool _hasUniqueId;
    private readonly ulong _uniqueIdRom;
    private uint _uniqueIdReadValue;
    private int _uniqueIdBitIndex;
    private byte _uniqueIdWriteShift;
    private int _uniqueIdWriteCount;
    private bool _uniqueIdReadRomSelected;

    /// <summary>Initializes a new instance of the <see cref="M2Cde"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="cpu1Bus">CPU 1 physical address space used by BioBus and CD DMA.</param>
    /// <param name="sysConfig">Board system configuration register value.</param>
    /// <param name="disc">Optional tracked disc image attached to the LCCD drive.</param>
    /// <param name="hasLccd">Whether an internal LCCD drive is attached to the CDE.</param>
    /// <param name="hasMicroSlot">Whether the CDE MicroSlot controller is enabled.</param>
    /// <param name="microCardImage">Optional MicroCard memory/ROM image inserted in slot 0.</param>
    /// <param name="microCardId">MicroCard ID byte returned by OUTIDENTIFY.</param>
    /// <param name="microCardSlot">MicroSlot slot number containing the card (0-3).</param>
    /// <param name="pcmciaSlot5Card">Optional PCMCIA card inserted in slot 5.</param>
    /// <param name="pcmciaSlot6Card">Optional PCMCIA card inserted in slot 6.</param>
    /// <param name="uniqueIdRom">
    /// Optional 64-bit Dallas/LoneStar 1-wire ROM attached to the CDE unique-ID
    /// interface, transmitted LSB-first (family, 48-bit serial, CRC).
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="microCardSlot"/> is outside 0-3.</exception>
    public M2Cde(
        M2Scheduler scheduler,
        IM2MemoryBus cpu1Bus,
        uint sysConfig = ArcadeSystemConfig,
        ITrackedDiscSource? disc = null,
        bool hasLccd = true,
        bool hasMicroSlot = true,
        ReadOnlySpan<byte> microCardImage = default,
        byte microCardId = 0,
        int microCardSlot = 0,
        M2PcmciaCard? pcmciaSlot5Card = null,
        M2PcmciaCard? pcmciaSlot6Card = null,
        ulong? uniqueIdRom = null)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(cpu1Bus);
        _cpu1Bus = cpu1Bus;
        _syscfg = sysConfig;
        _hasUniqueId = uniqueIdRom.HasValue;
        _uniqueIdRom = uniqueIdRom ?? 0;
        _hasLccd = hasLccd;
        _hasMicroSlot = hasMicroSlot;
        _microSlot = new M2MicroSlot(hasMicroSlot ? microCardImage : default, microCardId, microCardSlot);
        _pcmcia = new M2Pcmcia(pcmciaSlot5Card, pcmciaSlot6Card);
        _cdReadyTimer = scheduler.CreateTimer("cde-cd-ready", OnCdReadyTimer);
        _cdCommandTimer = scheduler.CreateTimer("cde-cd-command", OnCdCommandTimer);
        _cdStatusTimer = scheduler.CreateTimer("cde-cd-status", OnCdStatusTimer);
        _dmaTimers[0] = scheduler.CreateTimer("cde-dma1", OnDmaTimer);
        _dmaTimers[1] = scheduler.CreateTimer("cde-dma2", OnDmaTimer);
        _lccd = new M2LccdDrive(scheduler, hasLccd ? disc : null)
        {
            Trace = line => Trace?.Invoke("lccd " + line),
            StatusPacketHandler = OnLccdStatusPacket,
            StatusBatchCompleted = FlushStatusChunkBatch,
            DataBlockHandler = OnLccdDataBlock,
            WDataHandler = OnLccdWDataChunk,
        };
        Reset();
    }

    /// <summary>Gets or sets the optional diagnostic trace callback.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<string>? Trace { get; set; }

    /// <summary>Gets or sets the CDE interrupt line callback.</summary>
    public Action<bool>? InterruptHandler { get; set; }

    /// <summary>Gets or sets the serial debug output callback.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<uint>? SdbgOutputHandler { get; set; }

    /// <summary>Gets or sets the callback used to pulse the CPU 1 reset line.</summary>
    public Action? ResetCpu1Handler { get; set; }

    /// <summary>Gets the interrupt status register.</summary>
    public uint InterruptStatus => _intStatus;

    /// <summary>Gets the interrupt enable register.</summary>
    public uint InterruptEnable => _intEnable;

    /// <summary>Gets the boot-block enable register.</summary>
    public uint BootBlockEnable => _bblockEn;

    /// <summary>Gets the system configuration register.</summary>
    public uint SystemConfig => _syscfg;

    /// <summary>Gets the MicroSlot controller and optional inserted card.</summary>
    public M2MicroSlot MicroSlot => _microSlot;

    /// <summary>Gets the home PCMCIA slot configuration and card model.</summary>
    public M2Pcmcia Pcmcia => _pcmcia;

    /// <summary>Gets the attached Dallas/LoneStar unique-ID ROM, or <see langword="null"/> when no chip is present.</summary>
    public ulong? UniqueIdRom => _hasUniqueId ? _uniqueIdRom : null;

    /// <summary>Builds a Dallas/LoneStar 64-bit ROM value from a 48-bit serial number.</summary>
    /// <param name="serial">48-bit device serial number.</param>
    /// <returns>
    /// The ROM value with family code <c>0x01</c> in byte 0, the serial in bytes 1-6,
    /// and the Dallas CRC-8 in byte 7.
    /// </returns>
    public static ulong CreateDallasUniqueId(ulong serial)
    {
        ulong rom = 0x01UL | ((serial & 0x0000_FFFF_FFFF_FFFFUL) << 8);
        byte crc = 0;
        for (int i = 0; i < 7; i++)
        {
            byte x = (byte)(crc ^ (byte)(rom >> (8 * i)));
            for (int bit = 0; bit < 8; bit++)
            {
                x = (x & 1) != 0 ? (byte)((x >> 1) ^ 0x8C) : (byte)(x >> 1);
            }

            crc = x;
        }

        return rom | ((ulong)crc << 56);
    }

    /// <summary>Gets the number of DMA transfers started on channel 0 and 1.</summary>
    public ulong DmaTransferCount { get; private set; }

    /// <summary>Resets the CDE registers and DMA channels.</summary>
    public void Reset()
    {
        _sdbgCntl = 0;
        _sdbgIn = 0;
        _intStatus = 0;
        _intEnable = 0;
        _bblock = 0x80;
        _bblockEn = 1;
        _visaDis = 0;
        _gpio1 = 0;
        _gpio2 = 0;
        _gpio1Input = false;
        _gpio2Input = false;
        Array.Clear(_bioSetup);
        Array.Clear(_bioCycleTime);
        _pendingCdCommands.Clear();
        _pendingStatusPackets.Clear();
        Array.Clear(_statusFifo);
        Array.Clear(_statusChunkBuffer);
        _statusFifoOffset = 0;
        _statusFifoCount = 0;
        _statusChunkCount = 0;
        _statusHandshakeArmed = false;
        ResetUniqueIdState();
        for (int channel = 0; channel < 2; channel++)
        {
            _dmaCntl[channel] = 0;
            _dmaCbad[channel] = 0;
            _dmaCpad[channel] = 0;
            _dmaCcnt[channel] = 0;
            _dmaNbad[channel] = 0;
            _dmaNpad[channel] = 0;
            _dmaNcnt[channel] = 0;
            _dmaTimers[channel].Cancel();
            _cdDmaCntl[channel] = 0;
            _cdDmaCpad[channel] = 0;
            _cdDmaCcnt[channel] = 0;
            _cdDmaNpad[channel] = 0;
            _cdDmaNcnt[channel] = 0;
        }

        _cdReadyTimer.Cancel();
        _cdCommandTimer.Cancel();
        _cdStatusTimer.Cancel();
        _lccd.Reset();
        _microSlot.Reset();
        _pcmcia.Reset();
        DmaTransferCount = 0;
        UpdateInterrupts();
    }

    /// <summary>Sets a CDE interrupt status bit.</summary>
    /// <param name="mask">Interrupt mask to set.</param>
    public void SetInterrupt(uint mask)
    {
        _intStatus |= mask;
        UpdateInterrupts();
    }

    /// <summary>
    /// Sets the external input level on a CDE GPIO pin and evaluates edge-triggered
    /// GPIO interrupts when the pin is configured as an input.
    /// </summary>
    /// <param name="gpio">GPIO pin number (1 or 2).</param>
    /// <param name="value">External pin level.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="gpio"/> is not 1 or 2.</exception>
    public void SetGpioInput(int gpio, bool value)
    {
        if (gpio == 1)
        {
            bool previous = _gpio1Input;
            _gpio1Input = value;
            HandleGpioEdge(_gpio1, previous, value, IntGpio1Int);
            return;
        }

        if (gpio == 2)
        {
            bool previous = _gpio2Input;
            _gpio2Input = value;
            HandleGpioEdge(_gpio2, previous, value, IntGpio2Int);
            return;
        }

        throw new ArgumentOutOfRangeException(nameof(gpio), gpio, "CDE GPIO pin must be 1 or 2.");
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(ReadRegister(offset), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(ReadRegister(offset), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ReadRegister(offset);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadRegister(offset) << 32) | ReadRegister(offset + 4);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertByte(ReadWritableValue(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertUInt16(ReadWritableValue(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteRegister(offset, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteRegister(offset, (uint)(value >> 32));
        WriteRegister(offset + 4, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_sdbgCntl);
        writer.WriteUInt32(_sdbgIn);
        writer.WriteUInt32(_intStatus);
        writer.WriteUInt32(_intEnable);
        writer.WriteUInt32(_bblock);
        writer.WriteUInt32(_bblockEn);
        writer.WriteUInt32(_syscfg);
        writer.WriteUInt32(_visaDis);
        writer.WriteUInt32(_gpio1);
        writer.WriteUInt32(_gpio2);
        writer.WriteBoolean(_gpio1Input);
        writer.WriteBoolean(_gpio2Input);
        writer.WriteUInt64(DmaTransferCount);
        for (int i = 0; i < 8; i++)
        {
            writer.WriteUInt32(_bioSetup[i]);
            writer.WriteUInt32(_bioCycleTime[i]);
        }

        for (int channel = 0; channel < 2; channel++)
        {
            writer.WriteUInt32(_dmaCntl[channel]);
            writer.WriteUInt32(_dmaCbad[channel]);
            writer.WriteUInt32(_dmaCpad[channel]);
            writer.WriteUInt32(_dmaCcnt[channel]);
            writer.WriteUInt32(_dmaNbad[channel]);
            writer.WriteUInt32(_dmaNpad[channel]);
            writer.WriteUInt32(_dmaNcnt[channel]);
        }

        writer.WriteBoolean(_statusHandshakeArmed);
        writer.WriteInt32(_statusFifoOffset);
        writer.WriteInt32(_statusFifoCount);
        writer.WriteBytes(_statusFifo);
        writer.WriteInt32(_statusChunkCount);
        writer.WriteBytes(_statusChunkBuffer);
        writer.WriteInt32(_pendingStatusPackets.Count);
        foreach (byte[] packet in _pendingStatusPackets)
        {
            writer.WriteInt32(packet.Length);
            writer.WriteBytes(packet);
        }

        writer.WriteInt32(_pendingCdCommands.Count);
        foreach (uint command in _pendingCdCommands)
        {
            writer.WriteUInt32(command);
        }

        for (int channel = 0; channel < 2; channel++)
        {
            writer.WriteUInt32(_cdDmaCntl[channel]);
            writer.WriteUInt32(_cdDmaCpad[channel]);
            writer.WriteUInt32(_cdDmaCcnt[channel]);
            writer.WriteUInt32(_cdDmaNpad[channel]);
            writer.WriteUInt32(_cdDmaNcnt[channel]);
        }

        _lccd.Save(writer);
        _microSlot.Save(writer);
        _pcmcia.Save(writer);
        writer.WriteUInt32(_uniqueIdReadValue);
        writer.WriteInt32(_uniqueIdBitIndex);
        writer.WriteByte(_uniqueIdWriteShift);
        writer.WriteInt32(_uniqueIdWriteCount);
        writer.WriteBoolean(_uniqueIdReadRomSelected);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _sdbgCntl = reader.ReadUInt32();
        _sdbgIn = reader.ReadUInt32();
        _intStatus = reader.ReadUInt32();
        _intEnable = reader.ReadUInt32();
        _bblock = reader.ReadUInt32();
        _bblockEn = reader.ReadUInt32();
        _syscfg = reader.ReadUInt32();
        _visaDis = reader.ReadUInt32();
        _gpio1 = reader.ReadUInt32() & GpioWritableMask;
        _gpio2 = reader.ReadUInt32() & GpioWritableMask;
        _gpio1Input = reader.ReadBoolean();
        _gpio2Input = reader.ReadBoolean();
        DmaTransferCount = reader.ReadUInt64();
        for (int i = 0; i < 8; i++)
        {
            _bioSetup[i] = reader.ReadUInt32();
            _bioCycleTime[i] = reader.ReadUInt32();
        }

        for (int channel = 0; channel < 2; channel++)
        {
            _dmaCntl[channel] = reader.ReadUInt32();
            _dmaCbad[channel] = reader.ReadUInt32();
            _dmaCpad[channel] = reader.ReadUInt32();
            _dmaCcnt[channel] = reader.ReadUInt32();
            _dmaNbad[channel] = reader.ReadUInt32();
            _dmaNpad[channel] = reader.ReadUInt32();
            _dmaNcnt[channel] = reader.ReadUInt32();
        }

        _statusHandshakeArmed = reader.ReadBoolean();
        _statusFifoOffset = reader.ReadInt32();
        _statusFifoCount = reader.ReadInt32();
        reader.ReadBytes(_statusFifo);
        _statusChunkCount = reader.ReadInt32();
        reader.ReadBytes(_statusChunkBuffer);
        _pendingStatusPackets.Clear();
        int statusPacketCount = reader.ReadInt32();
        for (int i = 0; i < statusPacketCount; i++)
        {
            int length = reader.ReadInt32();
            byte[] packet = new byte[length];
            reader.ReadBytes(packet);
            _pendingStatusPackets.Enqueue(packet);
        }

        _pendingCdCommands.Clear();
        int commandCount = reader.ReadInt32();
        for (int i = 0; i < commandCount; i++)
        {
            _pendingCdCommands.Enqueue(reader.ReadUInt32());
        }

        for (int channel = 0; channel < 2; channel++)
        {
            _cdDmaCntl[channel] = reader.ReadUInt32();
            _cdDmaCpad[channel] = reader.ReadUInt32();
            _cdDmaCcnt[channel] = reader.ReadUInt32();
            _cdDmaNpad[channel] = reader.ReadUInt32();
            _cdDmaNcnt[channel] = reader.ReadUInt32();
        }

        _lccd.Load(reader);
        _microSlot.Load(reader);
        _pcmcia.Load(reader);
        _uniqueIdReadValue = reader.ReadUInt32();
        _uniqueIdBitIndex = reader.ReadInt32();
        if (_uniqueIdBitIndex is < 0 or > 63)
        {
            throw new InvalidOperationException("M2 CDE unique-ID bit index is out of range.");
        }

        _uniqueIdWriteShift = reader.ReadByte();
        _uniqueIdWriteCount = reader.ReadInt32();
        if (_uniqueIdWriteCount is < 0 or > 7)
        {
            throw new InvalidOperationException("M2 CDE unique-ID write bit count is out of range.");
        }

        _uniqueIdReadRomSelected = reader.ReadBoolean();
    }

    private uint ReadWritableValue(uint alignedOffset)
    {
        return alignedOffset switch
        {
            RegIntStatus => _intStatus,
            RegIntEnable => _intEnable,
            RegVisaDis => _visaDis,
            RegDev5Conf => _pcmcia.ReadDeviceConf(5),
            RegDev6Conf => _pcmcia.ReadDeviceConf(6),
            RegDev7Conf => _pcmcia.ReadDeviceConf(7),
            RegDma1Cntl or RegDma2Cntl => _dmaCntl[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Cbad or RegDma2Cbad => _dmaCbad[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Cpad or RegDma2Cpad => _dmaCpad[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Ccnt or RegDma2Ccnt => _dmaCcnt[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Nbad or RegDma2Nbad => _dmaNbad[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Npad or RegDma2Npad => _dmaNpad[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Ncnt or RegDma2Ncnt => _dmaNcnt[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegCdDma1Cntl or RegCdDma2Cntl => _cdDmaCntl[CdDmaChannel(alignedOffset)],
            RegCdDma1Cpad or RegCdDma2Cpad => _cdDmaCpad[CdDmaChannel(alignedOffset)],
            RegCdDma1Ccnt or RegCdDma2Ccnt => _cdDmaCcnt[CdDmaChannel(alignedOffset)],
            RegCdDma1Npad or RegCdDma2Npad => _cdDmaNpad[CdDmaChannel(alignedOffset)],
            RegCdDma1Ncnt or RegCdDma2Ncnt => _cdDmaNcnt[CdDmaChannel(alignedOffset)],
            _ => 0u,
        };
    }

    private static int CdDmaChannel(uint offset)
    {
        return offset >= RegCdDma2Cntl ? 1 : 0;
    }

    private uint ReadRegister(uint offset)
    {
        uint byteOffset = offset & ~3u;
        switch (byteOffset)
        {
            case RegDeviceId:
                return 0x0001_0000;
            case RegVersion:
                return 0;
            case RegSdbgCntl:
                return _sdbgCntl;
            case RegSdbgRd:
                return _sdbgIn;
            case RegIntStatus:
                return _intStatus;
            case RegCdStsRd:
                return ReadCdStatusByte();
            case RegIntEnable:
                return _intEnable;
            case RegGpio1:
                return ReadGpio(_gpio1, _gpio1Input);
            case RegGpio2:
                return ReadGpio(_gpio2, _gpio2Input);
            case RegDevDetect:
                return _pcmcia.ReadDeviceDetect();
            case RegBblock:
                return _hasLccd ? _bblock : 0x80;
            case RegBblockEn:
                return _bblockEn;
            case RegDev5Conf:
                return _pcmcia.ReadDeviceConf(5);
            case RegDevState:
                return _pcmcia.ReadDeviceState();
            case RegDev6Conf:
                return _pcmcia.ReadDeviceConf(6);
            case RegDev5VisaConf:
                return _pcmcia.ReadVisaConf(5);
            case RegDev6VisaConf:
                return _pcmcia.ReadVisaConf(6);
            case RegDevError:
                return _pcmcia.ReadDeviceError();
            case RegDev7Conf:
                return _pcmcia.ReadDeviceConf(7);
            case RegDev7VisaConf:
                return _pcmcia.ReadVisaConf(7);
            case RegUniqIdRd:
                return _uniqueIdReadValue;
            case RegSystemConf:
                return _syscfg;
            case RegVisaDis:
                return _visaDis;
            case RegMicroRws:
                return _hasMicroSlot ? (uint)_microSlot.ReadRws() : 0;
            case RegMicroWi:
            case RegMicroWob:
            case RegMicroWo:
                return 0;
            case RegMicroStatus:
                // Home boards use the MicroSlot controller; arcade boot ROMs keep
                // MAME's INFULL (0x20) stub behavior.
                return _hasMicroSlot ? _microSlot.ReadStatus() : MicroStatusArcadeInFull;
            case RegDma1Cntl:
            case RegDma2Cntl:
                return _dmaCntl[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegDma1Cbad:
            case RegDma2Cbad:
                return _dmaCbad[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegDma1Cpad:
            case RegDma2Cpad:
                return _dmaCpad[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegDma1Ccnt:
            case RegDma2Ccnt:
                return _dmaCcnt[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegDma1Nbad:
            case RegDma2Nbad:
                return _dmaNbad[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegDma1Npad:
            case RegDma2Npad:
                return _dmaNpad[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegDma1Ncnt:
            case RegDma2Ncnt:
                return _dmaNcnt[(byteOffset & 0x20) != 0 ? 1 : 0];
            case RegCdDma1Cntl:
            case RegCdDma2Cntl:
                return _cdDmaCntl[CdDmaChannel(byteOffset)];
            case RegCdDma1Cpad:
            case RegCdDma2Cpad:
                return _cdDmaCpad[CdDmaChannel(byteOffset)];
            case RegCdDma1Ccnt:
            case RegCdDma2Ccnt:
                return _cdDmaCcnt[CdDmaChannel(byteOffset)];
            case RegCdDma1Npad:
            case RegCdDma2Npad:
                return _cdDmaNpad[CdDmaChannel(byteOffset)];
            case RegCdDma1Ncnt:
            case RegCdDma2Ncnt:
                return _cdDmaNcnt[CdDmaChannel(byteOffset)];
            default:
                if (byteOffset >= RegDev0Setup && byteOffset <= RegDev7CycleTime)
                {
                    uint relative = byteOffset - RegDev0Setup;
                    int device = (int)(relative >> 3);
                    return (relative & 4) == 0 ? _bioSetup[device] : _bioCycleTime[device];
                }

                return 0;
        }
    }

    private static uint WriteMode(uint data, uint oldValue, bool clear)
    {
        return clear ? oldValue & ~data : oldValue | data;
    }

    private static uint ReadGpio(uint gpio, bool externalInput)
    {
        bool isOutput = (gpio & GpioDirection) != 0;
        bool pinHigh = isOutput ? (gpio & GpioOutValue) != 0 : externalInput;
        return gpio | (pinHigh ? GpioReadValue : 0);
    }

    private void HandleGpioEdge(uint gpio, bool previous, bool value, uint interruptBit)
    {
        if (previous == value || (gpio & GpioDirection) != 0)
        {
            return;
        }

        bool rising = value;
        if ((rising && (gpio & GpioInterruptPos) != 0) ||
            (!rising && (gpio & GpioInterruptNeg) != 0))
        {
            SetInterrupt(interruptBit);
        }
    }

    private void WriteRegister(uint offset, uint data)
    {
        uint raw = offset & ~3u;
        bool clear = (raw & ClearModeBit) != 0;
        uint byteOffset = raw & ~ClearModeBit;
        int dmaChannel = (byteOffset & 0x20) != 0 ? 1 : 0;
        switch (byteOffset)
        {
            case RegSdbgCntl:
                _sdbgCntl = clear ? _sdbgCntl & ~data : data;
                break;
            case RegSdbgWrt:
                SdbgOutputHandler?.Invoke(data);
                SetInterrupt(IntSdbgWrtDone);
                break;
            case RegIntStatus:
                _intStatus = clear ? _intStatus & ~data : data;
                UpdateInterrupts();
                break;
            case RegIntEnable:
                _intEnable = WriteMode(data, _intEnable, clear);
                UpdateInterrupts();
                break;
            case RegGpio1:
                _gpio1 = WriteMode(data, _gpio1, clear) & GpioWritableMask;
                break;
            case RegGpio2:
                _gpio2 = WriteMode(data, _gpio2, clear) & GpioWritableMask;
                break;
            case RegResetCntl:
                if ((data & 1) != 0)
                {
                    ResetCpu1Handler?.Invoke();
                    _bblockEn = 0;
                }

                break;
            case RegCdCmdWrt:
                if (_hasLccd)
                {
                    EnqueueCdCommand(data & 0x1FF);
                }

                break;
            case RegBblock:
                if (_hasLccd)
                {
                    _bblock = WriteMode(data, _bblock, clear);
                }

                break;
            case RegUniqIdCmd:
                HandleUniqueIdCommand(data);
                _cdReadyTimer.Schedule(M2Timing.FromMicroseconds(250));
                break;
            case RegVisaDis:
                _visaDis = WriteMode(data, _visaDis, clear);
                break;
            case RegDev5Conf:
                _pcmcia.WriteDeviceConf(5, data, clear);
                break;
            case RegDev6Conf:
                _pcmcia.WriteDeviceConf(6, data, clear);
                break;
            case RegDev7Conf:
                _pcmcia.WriteDeviceConf(7, data, clear);
                break;
            case RegMicroRws:
                if (_hasMicroSlot)
                {
                    _microSlot.WriteRws((byte)data);
                }

                break;
            case RegMicroWi:
                if (_hasMicroSlot)
                {
                    _microSlot.WriteWi((byte)data);
                }

                break;
            case RegMicroWob:
                if (_hasMicroSlot)
                {
                    _microSlot.WriteWob((byte)data);
                }

                break;
            case RegMicroWo:
                if (_hasMicroSlot)
                {
                    _microSlot.WriteWo((byte)data);
                }

                break;
            case RegMicroStatus:
                if (_hasMicroSlot)
                {
                    _microSlot.WriteStatus((byte)data);
                }

                break;
            case RegDma1Cntl:
            case RegDma2Cntl:
                {
                    uint old = _dmaCntl[dmaChannel];
                    uint updated = clear ? old & ~data : data;
                    _dmaCntl[dmaChannel] = updated;
                    if ((old & DmaReset) == 0 && (updated & DmaReset) != 0)
                    {
                        ResetDma(dmaChannel);
                    }

                    if ((old & DmaCurrentValid) == 0 && (updated & DmaCurrentValid) != 0)
                    {
                        StartDma(dmaChannel);
                    }

                    break;
                }

            case RegDma1Cbad:
            case RegDma2Cbad:
                _dmaCbad[dmaChannel] = data;
                break;
            case RegDma1Cpad:
            case RegDma2Cpad:
                _dmaCpad[dmaChannel] = data;
                break;
            case RegDma1Ccnt:
            case RegDma2Ccnt:
                _dmaCcnt[dmaChannel] = data;
                break;
            case RegDma1Nbad:
            case RegDma2Nbad:
                _dmaNbad[dmaChannel] = data;
                break;
            case RegDma1Npad:
            case RegDma2Npad:
                _dmaNpad[dmaChannel] = data;
                break;
            case RegDma1Ncnt:
            case RegDma2Ncnt:
                _dmaNcnt[dmaChannel] = data;
                break;
            case RegCdDma1Cntl:
            case RegCdDma2Cntl:
                {
                    int cdChannel = CdDmaChannel(byteOffset);
                    uint old = _cdDmaCntl[cdChannel];
                    uint updated = clear ? old & ~data : old | data;
                    _cdDmaCntl[cdChannel] = updated;
                    if ((updated & DmaReset) != 0 && (old & DmaReset) == 0)
                    {
                        ResetCdDma(cdChannel);
                    }

                    if ((updated & DmaCurrentValid) != 0 || (updated & DmaNextValid) != 0)
                    {
                        TryPromoteCdDmaNext(cdChannel);
                    }

                    break;
                }

            case RegCdDma1Cpad:
            case RegCdDma2Cpad:
                {
                    int cdChannel = CdDmaChannel(byteOffset);
                    _cdDmaCpad[cdChannel] = clear ? _cdDmaCpad[cdChannel] & ~data : data;
                    break;
                }

            case RegCdDma1Ccnt:
            case RegCdDma2Ccnt:
                {
                    int cdChannel = CdDmaChannel(byteOffset);
                    _cdDmaCcnt[cdChannel] = clear ? _cdDmaCcnt[cdChannel] & ~data : data;
                    break;
                }

            case RegCdDma1Npad:
            case RegCdDma2Npad:
                {
                    int cdChannel = CdDmaChannel(byteOffset);
                    _cdDmaNpad[cdChannel] = clear ? _cdDmaNpad[cdChannel] & ~data : data;
                    TryPromoteCdDmaNext(cdChannel);
                    break;
                }

            case RegCdDma1Ncnt:
            case RegCdDma2Ncnt:
                {
                    int cdChannel = CdDmaChannel(byteOffset);
                    _cdDmaNcnt[cdChannel] = clear ? _cdDmaNcnt[cdChannel] & ~data : data;
                    TryPromoteCdDmaNext(cdChannel);
                    break;
                }

            default:
                if (byteOffset >= RegDev0Setup && byteOffset <= RegDev7CycleTime)
                {
                    uint relative = byteOffset - RegDev0Setup;
                    int device = (int)(relative >> 3);
                    if ((relative & 4) == 0)
                    {
                        _bioSetup[device] = clear ? _bioSetup[device] & ~data : data;
                    }
                    else
                    {
                        _bioCycleTime[device] = clear ? _bioCycleTime[device] & ~data : data;
                    }
                }

                break;
        }
    }

    private void UpdateInterrupts()
    {
        InterruptHandler?.Invoke((_intStatus & _intEnable) != 0);
    }

    private void ResetUniqueIdState()
    {
        _uniqueIdReadValue = _hasUniqueId ? 0u : 0xFFFF_FFFFu;
        _uniqueIdBitIndex = 0;
        _uniqueIdWriteShift = 0;
        _uniqueIdWriteCount = 0;
        _uniqueIdReadRomSelected = false;
    }

    private void HandleUniqueIdCommand(uint data)
    {
        uint op = data & UniqIdOpMask;
        if ((op & UniqIdOpReset) != 0)
        {
            ResetUniqueIdState();
            return;
        }

        if (!_hasUniqueId)
        {
            _uniqueIdReadValue = 0xFFFF_FFFFu;
            return;
        }

        if ((op & UniqIdOpRead) != 0)
        {
            if (_uniqueIdReadRomSelected)
            {
                _uniqueIdReadValue = (uint)((_uniqueIdRom >> _uniqueIdBitIndex) & 1UL);
                _uniqueIdBitIndex = (_uniqueIdBitIndex + 1) & 63;
            }
            else
            {
                _uniqueIdReadValue = 0;
            }

            return;
        }

        if ((op & UniqIdOpWrite) != 0)
        {
            bool bitOne = (data & 0xFF00u) < UniqIdWriteOneLimit;
            if (bitOne)
            {
                _uniqueIdWriteShift |= (byte)(1 << _uniqueIdWriteCount);
            }

            _uniqueIdWriteCount++;
            if (_uniqueIdWriteCount == 8)
            {
                if (_uniqueIdWriteShift == 0x33)
                {
                    _uniqueIdReadRomSelected = true;
                    _uniqueIdBitIndex = 0;
                }

                _uniqueIdWriteShift = 0;
                _uniqueIdWriteCount = 0;
            }
        }
    }

    private void OnCdReadyTimer(ulong param)
    {
        SetInterrupt(IntIdReady);
    }

    private void EnqueueCdCommand(uint word)
    {
        _pendingCdCommands.Enqueue(word);
        if (!_cdCommandTimer.IsScheduled)
        {
            _cdCommandTimer.Schedule(M2Timing.FromMicroseconds(2));
        }
    }

    private void OnCdCommandTimer(ulong param)
    {
        if (_pendingCdCommands.Count == 0)
        {
            return;
        }

        uint word = _pendingCdCommands.Dequeue();
        if ((word & 0x1FF) == CdStatusFifoEmptyHandshake)
        {
            _statusHandshakeArmed = true;
            ScheduleStatusPacketDelivery();
        }
        else
        {
            _lccd.ReceiveCommandByte((byte)(word & 0xFF));
        }

        SetInterrupt(IntCdCmdWrtDone);
        if (_pendingCdCommands.Count > 0)
        {
            _cdCommandTimer.Schedule(M2Timing.FromMicroseconds(2));
        }
    }

    private uint ReadCdStatusByte()
    {
        if (_statusFifoCount == 0)
        {
            return 0;
        }

        byte value = _statusFifo[_statusFifoOffset++];
        _statusFifoCount--;
        if (_statusFifoCount == 0)
        {
            _statusFifoOffset = 0;
        }

        return CdStatusReady | value;
    }

    private void OnLccdStatusPacket(byte[] packet)
    {
        if (packet.Length == 0)
        {
            return;
        }

        if (_statusChunkCount + packet.Length > _statusChunkBuffer.Length)
        {
            FlushStatusChunkBatch();
        }

        Array.Copy(packet, 0, _statusChunkBuffer, _statusChunkCount, packet.Length);
        _statusChunkCount += packet.Length;
    }

    private void FlushStatusChunkBatch()
    {
        if (_statusChunkCount == 0)
        {
            return;
        }

        byte[] chunk = new byte[_statusChunkCount];
        Array.Copy(_statusChunkBuffer, chunk, _statusChunkCount);
        _statusChunkCount = 0;
        _pendingStatusPackets.Enqueue(chunk);
        ScheduleStatusPacketDelivery();
    }

    private void ScheduleStatusPacketDelivery()
    {
        if (!_statusHandshakeArmed || _statusFifoCount != 0 || _pendingStatusPackets.Count == 0)
        {
            return;
        }

        if (!_cdStatusTimer.IsScheduled)
        {
            _cdStatusTimer.Schedule(M2Timing.FromMicroseconds(20));
        }
    }

    private void OnCdStatusTimer(ulong param)
    {
        if (!_statusHandshakeArmed || _statusFifoCount != 0 || _pendingStatusPackets.Count == 0)
        {
            return;
        }

        byte[] packet = _pendingStatusPackets.Dequeue();
        int length = Math.Min(packet.Length, _statusFifo.Length);
        Array.Copy(packet, 0, _statusFifo, 0, length);
        _statusFifoOffset = 0;
        _statusFifoCount = length;
        _statusHandshakeArmed = false;
        SetInterrupt(IntCdStsRdDone | IntCdStsFlDone);
    }

    private void ResetCdDma(int channel)
    {
        _cdDmaCpad[channel] = 0;
        _cdDmaCcnt[channel] = 0;
        _cdDmaNpad[channel] = 0;
        _cdDmaNcnt[channel] = 0;
    }

    private void TryPromoteCdDmaNext(int channel)
    {
        if (_cdDmaCcnt[channel] != 0 ||
            (_cdDmaCntl[channel] & DmaNextValid) == 0 ||
            (_cdDmaCntl[channel] & DmaCurrentValid) == 0)
        {
            return;
        }

        _cdDmaCpad[channel] = _cdDmaNpad[channel];
        _cdDmaCcnt[channel] = _cdDmaNcnt[channel];
    }

    private void CompleteCdDmaTransfer(int channel)
    {
        SetInterrupt(channel == 0 ? IntCdDma1Done : IntCdDma2Done);
        TryPromoteCdDmaNext(channel);
        if ((_cdDmaCntl[channel] & DmaGoForever) == 0)
        {
            _cdDmaCntl[channel] &= ~DmaCurrentValid;
        }
    }

    private void OnLccdDataBlock(byte[] block)
    {
        const int channel = 0;
        if (_cdDmaCcnt[channel] == 0)
        {
            TryPromoteCdDmaNext(channel);
        }

        if ((_cdDmaCntl[channel] & DmaCurrentValid) == 0 || _cdDmaCcnt[channel] == 0)
        {
            return;
        }

        int count = (int)Math.Min((uint)block.Length, _cdDmaCcnt[channel]);
        WriteGuest(_cdDmaCpad[channel], block.AsSpan(0, count));
        _cdDmaCpad[channel] += (uint)count;
        _cdDmaCcnt[channel] -= (uint)count;
        if (count < block.Length)
        {
            SetInterrupt(IntCdDma1Overflow);
        }

        if (_cdDmaCcnt[channel] == 0)
        {
            CompleteCdDmaTransfer(channel);
        }
    }

    private void OnLccdWDataChunk(byte[] chunk)
    {
        const int channel = 1;
        if (_cdDmaCcnt[channel] == 0)
        {
            TryPromoteCdDmaNext(channel);
        }

        if ((_cdDmaCntl[channel] & DmaCurrentValid) == 0 || _cdDmaCcnt[channel] == 0)
        {
            return;
        }

        int count = (int)Math.Min((uint)chunk.Length, _cdDmaCcnt[channel]);
        WriteGuest(_cdDmaCpad[channel], chunk.AsSpan(0, count));
        _cdDmaCpad[channel] += (uint)count;
        _cdDmaCcnt[channel] -= (uint)count;
        if (count < chunk.Length)
        {
            SetInterrupt(IntCdDma2Overflow);
        }

        if (_cdDmaCcnt[channel] == 0)
        {
            CompleteCdDmaTransfer(channel);
        }
    }

    private void WriteGuest(uint address, ReadOnlySpan<byte> bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            _cpu1Bus.WriteByte(address + (uint)i, bytes[i]);
        }
    }

    private void ResetDma(int channel)
    {
        _dmaCntl[channel] = 0;
        _dmaTimers[channel].Cancel();
    }

    private void StartDma(int channel)
    {
        _dmaTimers[channel].Schedule(M2Timing.FromNanoseconds(10), (ulong)channel);
        bool powerBusToBioBus = (_dmaCntl[channel] & DmaDirection) != 0;
        uint slot = AddressToBioBusSlot(_dmaCbad[channel]);
        uint setup = _bioSetup[slot];
        uint cbad = _dmaCbad[channel];
        uint cpad = _dmaCpad[channel];
        uint ccnt = _dmaCcnt[channel];
        if ((setup & DevDataWidth16) != 0)
        {
            if ((ccnt & 1) != 0)
            {
                throw new NotSupportedException("M2 CDE 16-bit DMA byte count must be even.");
            }

            if ((cpad & 1) != 0)
            {
                throw new NotSupportedException("M2 CDE 16-bit DMA PowerBus address must be word aligned.");
            }

            uint bioBusIncrement = (setup & DevReadSetupIo) != 0 ? 0u : 2u;
            while (ccnt > 0)
            {
                if (powerBusToBioBus)
                {
                    ushort value = _cpu1Bus.ReadUInt16(cpad);
                    _cpu1Bus.WriteUInt16(cbad, value);
                    cpad += 2;
                    cbad += bioBusIncrement;
                }
                else
                {
                    ushort value = _cpu1Bus.ReadUInt16(cbad);
                    _cpu1Bus.WriteUInt16(cpad, value);
                    cbad += bioBusIncrement;
                    cpad += 2;
                }

                ccnt -= 2;
                DmaTransferCount++;
            }
        }
        else
        {
            uint bioBusIncrement = (setup & DevReadSetupIo) != 0 ? 0u : 1u;
            while (ccnt > 0)
            {
                if (powerBusToBioBus)
                {
                    byte value = _cpu1Bus.ReadByte(cpad);
                    _cpu1Bus.WriteByte(cbad, value);
                    cpad += 1;
                    cbad += bioBusIncrement;
                }
                else
                {
                    byte value = _cpu1Bus.ReadByte(cbad);
                    _cpu1Bus.WriteByte(cpad, value);
                    cbad += bioBusIncrement;
                    cpad += 1;
                }

                ccnt -= 1;
                DmaTransferCount++;
            }
        }

        _dmaCbad[channel] = cbad;
        _dmaCpad[channel] = cpad;
        _dmaCcnt[channel] = ccnt;
    }

    private static uint AddressToBioBusSlot(uint address)
    {
        if (address < 0x2000_0000 || address > 0x3FFF_FFFF)
        {
            throw new NotSupportedException(
                FormattableString.Invariant($"M2 CDE BioBus DMA address 0x{address:X8} is outside the BioBus range."));
        }

        return ((address >> 24) >> 2) & 7;
    }

    private void OnDmaTimer(ulong param)
    {
        int channel = (int)param;
        if (_dmaCcnt[channel] != 0)
        {
            throw new InvalidOperationException("M2 CDE DMA count is non-zero at completion.");
        }

        if ((_dmaCntl[channel] & DmaNextValid) != 0)
        {
            _dmaCbad[channel] = _dmaNbad[channel];
            _dmaCpad[channel] = _dmaNpad[channel];
            _dmaCcnt[channel] = _dmaNcnt[channel];
            _dmaCntl[channel] |= DmaCurrentValid;
            if ((_dmaCntl[channel] & 0x20) == 0)
            {
                _dmaCntl[channel] &= ~DmaNextValid;
            }

            StartDma(channel);
        }
        else
        {
            _dmaCntl[channel] &= ~DmaCurrentValid;
            SetInterrupt(channel == 0 ? IntDma1Done : IntDma2Done);
        }
    }
}
