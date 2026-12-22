using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// 3DO M2 CDE (CD Engine) ASIC mapped in slot 4 at physical address <c>0x04000000</c>.
/// </summary>
/// <remarks>
/// Models MAME's <c>m2_cde_device</c>: interrupt/status and enable registers,
/// system configuration, BioBus device setup, and the two BioBus-to-PowerBus DMA
/// channels. Unsupported MAME paths (PowerBus-to-BioBus and 8-bit DMA) throw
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
    private const uint RegCdStsRd = 0x02C;
    private const uint RegBblock = 0x204;
    private const uint RegBblockEn = 0x208;
    private const uint RegUniqIdCmd = 0x220;
    private const uint RegUniqIdRd = 0x224;
    private const uint RegSystemConf = 0x280;
    private const uint RegVisaDis = 0x284;
    private const uint RegMicroStatus = 0x2A0;
    private const uint RegDev0Setup = 0x240;
    private const uint RegDev7CycleTime = 0x27C;
    private const uint RegDma1Cntl = 0x1000;
    private const uint RegDma1Cbad = 0x1004;
    private const uint RegDma1Cpad = 0x1008;
    private const uint RegDma1Ccnt = 0x100C;
    private const uint RegDma2Cntl = 0x1020;
    private const uint RegDma2Cbad = 0x1024;
    private const uint RegDma2Cpad = 0x1028;
    private const uint RegDma2Ccnt = 0x102C;
    private const uint ClearModeBit = 0x400;

    private const uint IntSdbgWrtDone = 0x1000_0000;
    private const uint IntIdReady = 0x0010_0000;
    private const uint IntDma2Done = 0x0000_0100;
    private const uint IntDma1Done = 0x0000_0080;

    private const uint DmaDirection = 0x0000_0400;
    private const uint DmaReset = 0x0000_0200;
    private const uint DmaCurrentValid = 0x0000_0080;
    private const uint DmaNextValid = 0x0000_0040;

    private const uint DevDataWidth16 = 0x0000_0800;
    private const uint DevReadSetupIo = 0x0000_E000;

    private readonly IM2MemoryBus _cpu1Bus;
    private readonly M2Timer _cdReadyTimer;
    private readonly M2Timer[] _dmaTimers = new M2Timer[2];
    private readonly uint[] _bioSetup = new uint[8];
    private readonly uint[] _bioCycleTime = new uint[8];
    private readonly uint[] _dmaCntl = new uint[2];
    private readonly uint[] _dmaCbad = new uint[2];
    private readonly uint[] _dmaCpad = new uint[2];
    private readonly uint[] _dmaCcnt = new uint[2];
    private readonly uint[] _dmaNbad = new uint[2];
    private readonly uint[] _dmaNpad = new uint[2];
    private readonly uint[] _dmaNcnt = new uint[2];

    private uint _sdbgCntl;
    private uint _sdbgIn;
    private uint _intStatus;
    private uint _intEnable;
    private uint _bblockEn;
    private uint _syscfg;
    private uint _visaDis;

    /// <summary>Initializes a new instance of the <see cref="M2Cde"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="cpu1Bus">CPU 1 physical address space used by BioBus DMA.</param>
    /// <param name="sysConfig">Board system configuration register value.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public M2Cde(M2Scheduler scheduler, IM2MemoryBus cpu1Bus, uint sysConfig = ArcadeSystemConfig)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(cpu1Bus);
        _cpu1Bus = cpu1Bus;
        _syscfg = sysConfig;
        _cdReadyTimer = scheduler.CreateTimer("cde-cd-ready", OnCdReadyTimer);
        _dmaTimers[0] = scheduler.CreateTimer("cde-dma1", OnDmaTimer);
        _dmaTimers[1] = scheduler.CreateTimer("cde-dma2", OnDmaTimer);
        Reset();
    }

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

    /// <summary>Gets the number of DMA transfers started on channel 0 and 1.</summary>
    public ulong DmaTransferCount { get; private set; }

    /// <summary>Resets the CDE registers and DMA channels.</summary>
    public void Reset()
    {
        _sdbgCntl = 0;
        _sdbgIn = 0;
        _intStatus = 0;
        _intEnable = 0;
        _bblockEn = 1;
        _visaDis = 0;
        Array.Clear(_bioSetup);
        Array.Clear(_bioCycleTime);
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
        }

        _cdReadyTimer.Cancel();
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
        writer.WriteUInt32(_bblockEn);
        writer.WriteUInt32(_syscfg);
        writer.WriteUInt32(_visaDis);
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
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _sdbgCntl = reader.ReadUInt32();
        _sdbgIn = reader.ReadUInt32();
        _intStatus = reader.ReadUInt32();
        _intEnable = reader.ReadUInt32();
        _bblockEn = reader.ReadUInt32();
        _syscfg = reader.ReadUInt32();
        _visaDis = reader.ReadUInt32();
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
    }

    private uint ReadWritableValue(uint alignedOffset)
    {
        return alignedOffset switch
        {
            RegIntStatus => _intStatus,
            RegIntEnable => _intEnable,
            RegDma1Cntl or RegDma2Cntl => _dmaCntl[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Cbad or RegDma2Cbad => _dmaCbad[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Cpad or RegDma2Cpad => _dmaCpad[(alignedOffset & 0x20) != 0 ? 1 : 0],
            RegDma1Ccnt or RegDma2Ccnt => _dmaCcnt[(alignedOffset & 0x20) != 0 ? 1 : 0],
            _ => 0u,
        };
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
                return 0;
            case RegIntEnable:
                return _intEnable;
            case RegBblock:
                return 0x80;
            case RegBblockEn:
                return _bblockEn;
            case RegUniqIdRd:
                return 0xFFFF_FFFF;
            case RegSystemConf:
                return _syscfg;
            case RegVisaDis:
                return _visaDis;
            case RegMicroStatus:
                return 0x20;
            case RegDma1Cntl:
            case RegDma2Cntl:
                return _dmaCntl[(byteOffset & 0x20) != 0 ? 1 : 0];
            default:
                return 0;
        }
    }

    private static uint WriteMode(uint data, uint oldValue, bool clear)
    {
        return clear ? oldValue & ~data : oldValue | data;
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
            case RegResetCntl:
                if ((data & 1) != 0)
                {
                    ResetCpu1Handler?.Invoke();
                    _bblockEn = 0;
                }

                break;
            case RegUniqIdCmd:
                _cdReadyTimer.Schedule(M2Timing.FromMicroseconds(250));
                break;
            case RegVisaDis:
                _visaDis = clear ? _visaDis & ~data : data;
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

    private void OnCdReadyTimer(ulong param)
    {
        SetInterrupt(IntIdReady);
    }

    private void ResetDma(int channel)
    {
        _dmaCntl[channel] = 0;
        _dmaTimers[channel].Cancel();
    }

    private void StartDma(int channel)
    {
        _dmaTimers[channel].Schedule(M2Timing.FromNanoseconds(10), (ulong)channel);
        if ((_dmaCntl[channel] & DmaDirection) != 0)
        {
            throw new NotSupportedException("M2 CDE PowerBus-to-BioBus DMA is not supported.");
        }

        uint slot = AddressToBioBusSlot(_dmaCbad[channel]);
        uint setup = _bioSetup[slot];
        if ((setup & DevDataWidth16) == 0)
        {
            throw new NotSupportedException("M2 CDE 8-bit DMA is not supported.");
        }

        if ((_dmaCcnt[channel] & 1) != 0)
        {
            throw new NotSupportedException("M2 CDE 16-bit DMA byte count must be even.");
        }

        if ((_dmaCpad[channel] & 1) != 0)
        {
            throw new NotSupportedException("M2 CDE 16-bit DMA destination address must be word aligned.");
        }

        uint sourceIncrement = (setup & DevReadSetupIo) != 0 ? 0u : 2u;
        uint cbad = _dmaCbad[channel];
        uint cpad = _dmaCpad[channel];
        uint ccnt = _dmaCcnt[channel];
        while (ccnt > 0)
        {
            ushort value = _cpu1Bus.ReadUInt16(cbad);
            _cpu1Bus.WriteUInt16(cpad, value);
            cbad += sourceIncrement;
            cpad += 2;
            ccnt -= 2;
            DmaTransferCount++;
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
