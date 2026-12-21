using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// ST M48T58 battery-backed timekeeper (8 KB SRAM plus calendar/clock).
/// </summary>
/// <remarks>
/// Ported from MAME's BSD-3-Clause <c>timekeeper_device</c> for the M48T58
/// configuration: control at <c>0x1ff8</c>, BCD seconds/minutes/hours/day/date/
/// month/year at <c>0x1ff9..0x1fff</c>, 1 Hz tick, and write/read control bits.
/// M2 boards wire the byte-wide device through the 64-bit PPC lane mask
/// <c>0xff00ff00ff00ff00</c>: active byte lanes are the even offsets (0, 2, 4, 6)
/// of each 8-byte block, so a physical bus offset maps to device byte
/// <c>offset &gt;&gt; 1</c> while odd lanes read as zero and ignore writes.
/// </remarks>
public sealed class M2M48T58 : IM2BusDevice, IM2Stateful
{
    private const int Size = 0x2000;
    private const int OffsetControl = 0x1FF8;
    private const int OffsetSeconds = 0x1FF9;
    private const int OffsetMinutes = 0x1FFA;
    private const int OffsetHours = 0x1FFB;
    private const int OffsetDay = 0x1FFC;
    private const int OffsetDate = 0x1FFD;
    private const int OffsetMonth = 0x1FFE;
    private const int OffsetYear = 0x1FFF;

    private const byte ControlW = 0x80;
    private const byte ControlR = 0x40;
    private const byte SecondsSt = 0x80;
    private const byte DateBl = 0x40;
    private const byte DayCeb = 0x20;
    private const byte DayCb = 0x10;

    private readonly M2Timer _tickTimer;
    private readonly byte[] _data = new byte[Size];
    private byte _control;
    private byte _seconds;
    private byte _minutes;
    private byte _hours;
    private byte _day;
    private byte _date;
    private byte _month;
    private byte _year;

    private static readonly DateTime DefaultClockTime = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Initializes a new instance of the <see cref="M2M48T58"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="defaultImage">Optional 8 KB initial image; all ones when omitted.</param>
    /// <param name="initialTime">Optional initial clock/calendar value; defaults to 2000-01-01 00:00:00.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scheduler"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="defaultImage"/> is not 8 KB.</exception>
    public M2M48T58(M2Scheduler scheduler, ReadOnlySpan<byte> defaultImage = default, DateTime? initialTime = null)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        if (!defaultImage.IsEmpty && defaultImage.Length != Size)
        {
            throw new ArgumentException("M48T58 image must be 8192 bytes.", nameof(defaultImage));
        }

        LoadDefaultImage(defaultImage);
        InitializeClock(initialTime ?? DefaultClockTime);
        _tickTimer = scheduler.CreateTimer("m48t58-tick", OnTick);
        Reset();
    }

    /// <summary>Gets the SRAM/clock contents as a read-only view.</summary>
    public ReadOnlySpan<byte> Span => _data;

    /// <summary>Loads the default image (or all ones when empty) into SRAM.</summary>
    /// <param name="image">8 KB image.</param>
    public void LoadDefaultImage(ReadOnlySpan<byte> image)
    {
        if (image.IsEmpty)
        {
            _data.AsSpan().Fill(0xFF);
        }
        else if (image.Length == Size)
        {
            image.CopyTo(_data);
        }
        else
        {
            throw new ArgumentException("M48T58 image must be 8192 bytes.", nameof(image));
        }

        _control = _data[OffsetControl];
        _seconds = _data[OffsetSeconds];
        _minutes = _data[OffsetMinutes];
        _hours = _data[OffsetHours];
        _day = _data[OffsetDay];
        _date = _data[OffsetDate];
        _month = _data[OffsetMonth];
        _year = _data[OffsetYear];
    }

    /// <summary>Resets the 1 Hz timer without clearing the NVRAM contents.</summary>
    public void Reset()
    {
        _tickTimer.Schedule(M2Timing.TicksPerSecond);
    }

    /// <summary>Reads one SRAM/clock byte.</summary>
    /// <param name="offset">Byte offset within the 8 KB device.</param>
    /// <returns>The byte value.</returns>
    public byte ReadByteAt(uint offset)
    {
        int index = (int)(offset & (Size - 1));
        byte result = _data[index];
        if (index == OffsetDate)
        {
            result &= unchecked((byte)~DateBl);
        }

        return result;
    }

    /// <summary>Writes one SRAM/clock byte.</summary>
    /// <param name="offset">Byte offset within the 8 KB device.</param>
    /// <param name="value">Value to write.</param>
    public void WriteByteAt(uint offset, byte value)
    {
        int index = (int)(offset & (Size - 1));
        if (index == OffsetControl)
        {
            if ((_control & ControlW) != 0 && (value & ControlW) == 0)
            {
                CountersFromRam();
            }

            if ((_control & ControlR) != 0 && (value & ControlW) == 0)
            {
                CountersToRam();
            }

            _control = value;
        }
        else if (index == OffsetDay)
        {
            _day = (byte)((_day & ~DayCeb) | (value & DayCeb));
        }

        _data[index] = value;
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset) => ReadLaneByte(offset);

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return (ushort)((ReadLaneByte(offset) << 8) | ReadLaneByte(offset + 1));
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ((uint)ReadLaneByte(offset) << 24)
            | ((uint)ReadLaneByte(offset + 1) << 16)
            | ((uint)ReadLaneByte(offset + 2) << 8)
            | ReadLaneByte(offset + 3);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadLaneByte(offset) << 56)
            | ((ulong)ReadLaneByte(offset + 1) << 48)
            | ((ulong)ReadLaneByte(offset + 2) << 40)
            | ((ulong)ReadLaneByte(offset + 3) << 32)
            | ((ulong)ReadLaneByte(offset + 4) << 24)
            | ((ulong)ReadLaneByte(offset + 5) << 16)
            | ((ulong)ReadLaneByte(offset + 6) << 8)
            | ReadLaneByte(offset + 7);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value) => WriteLaneByte(offset, value);

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        WriteLaneByte(offset, (byte)(value >> 8));
        WriteLaneByte(offset + 1, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteLaneByte(offset, (byte)(value >> 24));
        WriteLaneByte(offset + 1, (byte)(value >> 16));
        WriteLaneByte(offset + 2, (byte)(value >> 8));
        WriteLaneByte(offset + 3, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteLaneByte(offset, (byte)(value >> 56));
        WriteLaneByte(offset + 1, (byte)(value >> 48));
        WriteLaneByte(offset + 2, (byte)(value >> 40));
        WriteLaneByte(offset + 3, (byte)(value >> 32));
        WriteLaneByte(offset + 4, (byte)(value >> 24));
        WriteLaneByte(offset + 5, (byte)(value >> 16));
        WriteLaneByte(offset + 6, (byte)(value >> 8));
        WriteLaneByte(offset + 7, (byte)value);
    }

    private byte ReadLaneByte(uint offset)
    {
        return (offset & 1) != 0 ? (byte)0 : ReadByteAt(offset >> 1);
    }

    private void WriteLaneByte(uint offset, byte value)
    {
        if ((offset & 1) == 0)
        {
            WriteByteAt(offset >> 1, value);
        }
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(_control);
        writer.WriteByte(_seconds);
        writer.WriteByte(_minutes);
        writer.WriteByte(_hours);
        writer.WriteByte(_day);
        writer.WriteByte(_date);
        writer.WriteByte(_month);
        writer.WriteByte(_year);
        writer.WriteBytes(_data);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _control = reader.ReadByte();
        _seconds = reader.ReadByte();
        _minutes = reader.ReadByte();
        _hours = reader.ReadByte();
        _day = reader.ReadByte();
        _date = reader.ReadByte();
        _month = reader.ReadByte();
        _year = reader.ReadByte();
        reader.ReadBytes(_data);
    }

    private void InitializeClock(DateTime time)
    {
        _control = 0;
        _seconds = ToBcd(time.Second);
        _minutes = ToBcd(time.Minute);
        _hours = ToBcd(time.Hour);
        _day = ToBcd((int)time.DayOfWeek + 1);
        _date = ToBcd(time.Day);
        _month = ToBcd(time.Month);
        _year = ToBcd(time.Year % 100);
        CountersToRam();
    }

    private void OnTick(ulong param)
    {
        if ((_seconds & SecondsSt) != 0 || (_control & ControlW) != 0)
        {
            _tickTimer.Schedule(M2Timing.TicksPerSecond);
            return;
        }

        bool carry = IncrementBcd(ref _seconds, 0x7F, 0x00, 0x59);
        if (carry)
        {
            carry = IncrementBcd(ref _minutes, 0x7F, 0x00, 0x59);
        }

        if (carry)
        {
            carry = IncrementBcd(ref _hours, 0x3F, 0x00, 0x23);
        }

        if (carry)
        {
            IncrementBcd(ref _day, 0x07, 0x01, 0x07);
            int month = FromBcd(_month);
            int year = FromBcd(_year);
            byte maxDays = month == 2 && year % 4 == 0 ? (byte)0x29 :
                month >= 1 && month <= 12 ? s_daysInMonth[month - 1] : (byte)0x31;
            carry = IncrementBcd(ref _date, 0x3F, 0x01, maxDays);
        }

        if (carry)
        {
            carry = IncrementBcd(ref _month, 0x1F, 0x01, 0x12);
        }

        if (carry)
        {
            carry = IncrementBcd(ref _year, 0xFF, 0x00, 0x99);
            if (carry && (_day & DayCeb) != 0)
            {
                _day ^= DayCb;
            }
        }

        if ((_control & ControlR) == 0)
        {
            CountersToRam();
        }

        _tickTimer.Schedule(M2Timing.TicksPerSecond);
    }

    private void CountersToRam()
    {
        _data[OffsetControl] = _control;
        _data[OffsetSeconds] = _seconds;
        _data[OffsetMinutes] = _minutes;
        _data[OffsetHours] = _hours;
        _data[OffsetDay] = _day;
        _data[OffsetDate] = _date;
        _data[OffsetMonth] = _month;
        _data[OffsetYear] = _year;
    }

    private void CountersFromRam()
    {
        _control = _data[OffsetControl];
        _seconds = _data[OffsetSeconds];
        _minutes = _data[OffsetMinutes];
        _hours = _data[OffsetHours];
        _day = _data[OffsetDay];
        _date = _data[OffsetDate];
        _month = _data[OffsetMonth];
        _year = _data[OffsetYear];
    }

    private static readonly byte[] s_daysInMonth = [0x31, 0x28, 0x31, 0x30, 0x31, 0x30, 0x31, 0x31, 0x30, 0x31, 0x30, 0x31];

    private static int FromBcd(byte value)
    {
        return ((value >> 4) * 10) + (value & 0x0F);
    }

    private static byte ToBcd(int value)
    {
        return (byte)(((value / 10) << 4) | (value % 10));
    }

    private static bool IncrementBcd(ref byte value, byte mask, byte min, byte max)
    {
        int binary = FromBcd((byte)(value & mask));
        binary++;
        int maxBinary = FromBcd(max);
        if (binary > maxBinary)
        {
            value = (byte)((value & ~mask) | min);
            return true;
        }

        value = (byte)((value & ~mask) | ToBcd(binary));
        return false;
    }
}
