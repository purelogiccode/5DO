using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Home FZ-35S SplitterJr battery-backed clock and NVRAM at <c>0x3d000000</c>.
/// </summary>
/// <remarks>
/// The device exposes four byte-wide serial-interface lines (chip select, write
/// enable/read mode, clock, and bidirectional data) and a 4-bit RTC/NVRAM register
/// file. Portfolio's <c>batt</c> folio bit-bangs three-wire transfers through those
/// lines: two mode values select the high and low nibble of a 15-byte
/// battery-backed memory, while mode zero accesses the decimal-digit real-time
/// clock and its control registers. With <c>CNT1.CNTR</c> set, the calendar
/// counters are held in their reset state (2000-01-01 00:00:00) and digit writes
/// are ignored; while running, zero-data digit writes pulse the selected digit
/// counter (matching <c>IncrReg</c>/<c>WriteBattClock</c>). The implementation is
/// original C# informed by the Portfolio <c>splitterjr.h</c>/<c>batt</c> protocol
/// behavior.
/// </remarks>
public sealed class M2SplitterJr : IM2BusDevice, IM2Stateful
{
    private const int LineCs = 0;
    private const int LineWe = 1;
    private const int LineClk = 2;
    private const int LineData = 3;

    private const int BatteryBytes = 15;
    private const int RtcDigitRegisters = 13;
    private const int RtcCnt1 = 13;
    private const int RtcCnt2 = 14;
    private const int RtcCnt3 = 15;

    private const byte ModeRtc = 0;
    private const byte ModeBatteryHigh = 2;
    private const byte ModeBatteryLow = 3;

    private const byte Cnt1Run = 0x01;
    private const byte Cnt1Reset = 0x02;
    private const byte Cnt2Ponc = 0x04;
    private const byte Cnt2Busy = 0x08;
    private const byte Cnt3Sysr = 0x08;

    private static readonly DateTime DefaultClockTime = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
    private static readonly byte[] s_daysInMonth = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

    private readonly M2Timer _tickTimer;
    private readonly byte[] _battery = new byte[BatteryBytes];
    private readonly byte[] _rtc = new byte[RtcDigitRegisters];

    private byte _cnt1;
    private byte _cnt2;
    private byte _cnt3;

    private bool _csLine = true;
    private bool _weReadLine = true;
    private bool _clkLine;
    private bool _diLine;
    private bool _doLine;
    private int _bitIndex;
    private byte _shift;
    private bool _readPhase;
    private byte _readNibble;
    private int _readBitIndex;

    /// <summary>Initializes a new instance of the <see cref="M2SplitterJr"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler used for the 1 Hz clock tick.</param>
    /// <param name="defaultBatteryImage">Optional 15-byte battery-backed memory image; zero-filled when omitted.</param>
    /// <param name="initialTime">Optional initial RTC calendar value; defaults to 2000-01-01 00:00:00.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scheduler"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="defaultBatteryImage"/> is not 15 bytes.</exception>
    public M2SplitterJr(
        M2Scheduler scheduler,
        ReadOnlySpan<byte> defaultBatteryImage = default,
        DateTime? initialTime = null)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        LoadBatteryImage(defaultBatteryImage);
        InitializeClock(initialTime ?? DefaultClockTime);
        _cnt1 = Cnt1Run;
        _cnt2 = Cnt2Ponc;
        _cnt3 = 0;
        _tickTimer = scheduler.CreateTimer("splitterjr-tick", OnTick);
        Reset();
    }

    /// <summary>Gets the 15-byte battery-backed memory contents.</summary>
    public ReadOnlySpan<byte> BatteryImage => _battery;

    /// <summary>Gets the current serial interface mode (0 = RTC, 2 = battery high nibbles, 3 = battery low nibbles).</summary>
    public byte Mode => (byte)(_cnt3 & 3);

    /// <summary>Gets a value indicating whether the RTC counters are held in their reset state.</summary>
    public bool IsClockReset => (_cnt1 & Cnt1Reset) != 0;

    /// <summary>Loads a 15-byte battery-backed memory image, or clears it when empty.</summary>
    /// <param name="image">Battery-backed memory image.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="image"/> is not 15 bytes.</exception>
    public void LoadBatteryImage(ReadOnlySpan<byte> image)
    {
        if (image.IsEmpty)
        {
            Array.Clear(_battery);
            return;
        }

        if (image.Length != BatteryBytes)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"SplitterJr battery image must be {BatteryBytes} bytes."),
                nameof(image));
        }

        image.CopyTo(_battery);
    }

    /// <summary>Resets the serial interface lines and re-arms the 1 Hz clock tick without clearing NVRAM or RTC state.</summary>
    public void Reset()
    {
        _csLine = true;
        _weReadLine = true;
        _clkLine = false;
        _diLine = false;
        _doLine = false;
        ResetSerialFrame();
        _tickTimer.Schedule(M2Timing.TicksPerSecond);
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return offset switch
        {
            LineCs => _csLine ? (byte)1 : (byte)0,
            LineWe => _weReadLine ? (byte)1 : (byte)0,
            LineClk => _clkLine ? (byte)1 : (byte)0,
            LineData => _doLine ? (byte)1 : (byte)0,
            _ => 0,
        };
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return (ushort)((ReadByte(offset) << 8) | ReadByte(offset + 1));
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ((uint)ReadByte(offset) << 24)
            | ((uint)ReadByte(offset + 1) << 16)
            | ((uint)ReadByte(offset + 2) << 8)
            | ReadByte(offset + 3);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadByte(offset) << 56)
            | ((ulong)ReadByte(offset + 1) << 48)
            | ((ulong)ReadByte(offset + 2) << 40)
            | ((ulong)ReadByte(offset + 3) << 32)
            | ((ulong)ReadByte(offset + 4) << 24)
            | ((ulong)ReadByte(offset + 5) << 16)
            | ((ulong)ReadByte(offset + 6) << 8)
            | ReadByte(offset + 7);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        switch (offset)
        {
            case LineCs:
                HandleChipSelect((value & 1) == 0);
                break;
            case LineWe:
                _weReadLine = (value & 1) != 0;
                break;
            case LineClk:
                {
                    bool next = (value & 1) != 0;
                    if (next && !_clkLine)
                    {
                        OnClockRisingEdge();
                    }

                    _clkLine = next;
                    break;
                }

            case LineData:
                _diLine = (value & 1) != 0;
                break;
        }
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        WriteByte(offset, (byte)(value >> 8));
        WriteByte(offset + 1, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteByte(offset, (byte)(value >> 24));
        WriteByte(offset + 1, (byte)(value >> 16));
        WriteByte(offset + 2, (byte)(value >> 8));
        WriteByte(offset + 3, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        for (int i = 0; i < 8; i++)
        {
            WriteByte(offset + (uint)i, (byte)(value >> (56 - (i * 8))));
        }
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBytes(_battery);
        writer.WriteBytes(_rtc);
        writer.WriteByte(_cnt1);
        writer.WriteByte(_cnt2);
        writer.WriteByte(_cnt3);
        writer.WriteBoolean(_csLine);
        writer.WriteBoolean(_weReadLine);
        writer.WriteBoolean(_clkLine);
        writer.WriteBoolean(_diLine);
        writer.WriteBoolean(_doLine);
        writer.WriteInt32(_bitIndex);
        writer.WriteByte(_shift);
        writer.WriteBoolean(_readPhase);
        writer.WriteByte(_readNibble);
        writer.WriteInt32(_readBitIndex);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        reader.ReadBytes(_battery);
        reader.ReadBytes(_rtc);
        _cnt1 = reader.ReadByte();
        _cnt2 = reader.ReadByte();
        _cnt3 = reader.ReadByte();
        _csLine = reader.ReadBoolean();
        _weReadLine = reader.ReadBoolean();
        _clkLine = reader.ReadBoolean();
        _diLine = reader.ReadBoolean();
        _doLine = reader.ReadBoolean();
        _bitIndex = reader.ReadInt32();
        _shift = reader.ReadByte();
        _readPhase = reader.ReadBoolean();
        _readNibble = reader.ReadByte();
        _readBitIndex = reader.ReadInt32();
    }

    private void HandleChipSelect(bool active)
    {
        if (active && _csLine)
        {
            ResetSerialFrame();
        }
        else if (!active && !_csLine)
        {
            ResetSerialFrame();
        }

        _csLine = !active;
    }

    private void ResetSerialFrame()
    {
        _bitIndex = 0;
        _shift = 0;
        _readPhase = false;
        _readNibble = 0;
        _readBitIndex = 0;
        _doLine = false;
    }

    private void OnClockRisingEdge()
    {
        if (_csLine)
        {
            return;
        }

        if (_readPhase)
        {
            bool bit = _readBitIndex >= 4
                && ((_readNibble >> (_readBitIndex - 4)) & 1) != 0;
            _doLine = bit;
            _readBitIndex++;
            if (_readBitIndex == 8)
            {
                _readPhase = false;
                _bitIndex = 0;
                _shift = 0;
            }

            return;
        }

        if (_diLine)
        {
            _shift |= (byte)(1u << _bitIndex);
        }

        _bitIndex++;
        if (_bitIndex < 8)
        {
            return;
        }

        byte command = _shift;
        _shift = 0;
        _bitIndex = 0;
        if (_weReadLine)
        {
            PrepareRead(command & 0x0F);
        }
        else
        {
            ApplyWrite(command & 0x0F, (byte)(command >> 4));
        }
    }

    private void PrepareRead(int address)
    {
        _readNibble = ReadRegisterNibble(address);
        _readPhase = true;
        _readBitIndex = 0;
        _doLine = false;
    }

    private byte ReadRegisterNibble(int address)
    {
        if (address == RtcCnt3)
        {
            return (byte)(_cnt3 & 0x0F);
        }

        byte mode = Mode;
        if (mode == ModeBatteryHigh)
        {
            return address < BatteryBytes ? (byte)(_battery[address] >> 4) : (byte)0;
        }

        if (mode == ModeBatteryLow)
        {
            return address < BatteryBytes ? (byte)(_battery[address] & 0x0F) : (byte)0;
        }

        if (mode == ModeRtc)
        {
            if (address == RtcCnt1)
            {
                return (byte)(_cnt1 & 0x0F);
            }

            if (address == RtcCnt2)
            {
                return (byte)(_cnt2 & 0x0F);
            }

            if (address < RtcDigitRegisters)
            {
                return (byte)(_rtc[address] & 0x0F);
            }
        }

        return 0;
    }

    private void ApplyWrite(int address, byte nibble)
    {
        nibble &= 0x0F;
        if (address == RtcCnt3)
        {
            _cnt3 = nibble;
            if ((nibble & Cnt3Sysr) != 0)
            {
                _cnt2 &= unchecked((byte)~Cnt2Ponc);
            }

            return;
        }

        byte mode = Mode;
        if (mode == ModeBatteryHigh)
        {
            if (address < BatteryBytes)
            {
                _battery[address] = (byte)((_battery[address] & 0x0F) | (nibble << 4));
            }

            return;
        }

        if (mode == ModeBatteryLow)
        {
            if (address < BatteryBytes)
            {
                _battery[address] = (byte)((_battery[address] & 0xF0) | nibble);
            }

            return;
        }

        if (mode != ModeRtc)
        {
            return;
        }

        if (address == RtcCnt1)
        {
            _cnt1 = nibble;
            if (IsClockReset)
            {
                InitializeClock(DefaultClockTime);
            }
            return;
        }

        if (address == RtcCnt2)
        {
            _cnt2 = (byte)((nibble & ~Cnt2Busy) | (_cnt2 & Cnt2Busy));
            return;
        }

        if (address < RtcDigitRegisters && !IsClockReset)
        {
            if (nibble == 0)
            {
                IncrementTimeDigit(address);
            }
            else
            {
                _rtc[address] = nibble;
            }
        }
    }

    private void InitializeClock(DateTime time)
    {
        int year = time.Year % 100;
        _rtc[0] = (byte)(time.Second % 10);
        _rtc[1] = (byte)(time.Second / 10);
        _rtc[2] = (byte)(time.Minute % 10);
        _rtc[3] = (byte)(time.Minute / 10);
        _rtc[4] = (byte)(time.Hour % 10);
        _rtc[5] = (byte)(time.Hour / 10);
        _rtc[6] = (byte)((int)time.DayOfWeek + 1);
        _rtc[7] = (byte)(time.Day % 10);
        _rtc[8] = (byte)(time.Day / 10);
        _rtc[9] = (byte)(time.Month % 10);
        _rtc[10] = (byte)(time.Month / 10);
        _rtc[11] = (byte)(year % 10);
        _rtc[12] = (byte)(year / 10);
    }

    private void OnTick(ulong param)
    {
        if (!IsClockReset)
        {
            AdvanceClock();
        }

        _tickTimer.Schedule(M2Timing.TicksPerSecond);
    }

    private void AdvanceClock()
    {
        if (!IncrementPair(0, 1, 0, 59))
        {
            return;
        }

        if (!IncrementPair(2, 3, 0, 59))
        {
            return;
        }

        if (!IncrementPair(4, 5, 0, 23))
        {
            return;
        }

        AdvanceDate();
    }

    private void AdvanceDate()
    {
        _rtc[6] = (byte)(_rtc[6] >= 7 ? 1 : _rtc[6] + 1);
        if (!IncrementPair(7, 8, 1, GetMaxDay()))
        {
            return;
        }

        if (!IncrementPair(9, 10, 1, 12))
        {
            return;
        }

        IncrementPair(11, 12, 0, 99);
    }

    private int GetMaxDay()
    {
        int year = (_rtc[12] * 10) + _rtc[11];
        int month = (_rtc[10] * 10) + _rtc[9];
        return month is >= 1 and <= 12
            ? s_daysInMonth[month - 1] + (month == 2 && ((2000 + year) % 4 == 0) ? 1 : 0)
            : 31;
    }

    private void IncrementTimeDigit(int address)
    {
        switch (address)
        {
            case 0:
                if (_rtc[0] < 9)
                {
                    _rtc[0]++;
                }
                else
                {
                    _rtc[0] = 0;
                    IncrementTimeDigit(1);
                }

                break;
            case 1:
                if (_rtc[1] < 5)
                {
                    _rtc[1]++;
                }
                else
                {
                    _rtc[1] = 0;
                    IncrementTimeDigit(2);
                }

                break;
            case 2:
                if (_rtc[2] < 9)
                {
                    _rtc[2]++;
                }
                else
                {
                    _rtc[2] = 0;
                    IncrementTimeDigit(3);
                }

                break;
            case 3:
                if (_rtc[3] < 5)
                {
                    _rtc[3]++;
                }
                else
                {
                    _rtc[3] = 0;
                    IncrementTimeDigit(4);
                }

                break;
            case 4:
                if (_rtc[4] < 9)
                {
                    _rtc[4]++;
                }
                else
                {
                    _rtc[4] = 0;
                    IncrementTimeDigit(5);
                }

                break;
            case 5:
                if (_rtc[5] < 2)
                {
                    _rtc[5]++;
                }
                else
                {
                    _rtc[5] = 0;
                    _rtc[4] = 0;
                    AdvanceDate();
                }

                break;
            case 6:
                _rtc[6] = (byte)(_rtc[6] >= 7 ? 1 : _rtc[6] + 1);
                break;
            case 7:
                if (_rtc[7] < 9 && ((_rtc[8] * 10) + _rtc[7]) < GetMaxDay())
                {
                    _rtc[7]++;
                }
                else
                {
                    _rtc[7] = 0;
                    IncrementTimeDigit(8);
                }

                break;
            case 8:
                if (_rtc[8] < GetMaxDay() / 10)
                {
                    _rtc[8]++;
                }
                else
                {
                    _rtc[8] = 0;
                    IncrementTimeDigit(9);
                }

                break;
            case 9:
                if (_rtc[9] < 9)
                {
                    _rtc[9]++;
                }
                else
                {
                    _rtc[9] = 0;
                    IncrementTimeDigit(10);
                }

                break;
            case 10:
                if (_rtc[10] < 1)
                {
                    _rtc[10]++;
                }
                else
                {
                    _rtc[10] = 0;
                    IncrementTimeDigit(11);
                }

                break;
            case 11:
                if (_rtc[11] < 9)
                {
                    _rtc[11]++;
                }
                else
                {
                    _rtc[11] = 0;
                    IncrementTimeDigit(12);
                }

                break;
            case 12:
                _rtc[12] = (byte)(_rtc[12] < 9 ? _rtc[12] + 1 : 0);
                break;
        }
    }

    private bool IncrementPair(int onesIndex, int tensIndex, int minValue, int maxValue)
    {
        int value = (_rtc[tensIndex] * 10) + _rtc[onesIndex] + 1;
        if (value > maxValue)
        {
            _rtc[onesIndex] = (byte)(minValue % 10);
            _rtc[tensIndex] = (byte)(minValue / 10);
            return true;
        }

        _rtc[onesIndex] = (byte)(value % 10);
        _rtc[tensIndex] = (byte)(value / 10);
        return false;
    }
}
