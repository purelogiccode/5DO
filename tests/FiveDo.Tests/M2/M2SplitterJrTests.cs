using System;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2SplitterJrTests
{
    [Fact]
    public void SplitterJr_BatteryMemoryUsesNibbleModesAndPowerOnLockProtocol()
    {
        var scheduler = new M2Scheduler();
        byte[] defaultImage = [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0xDE, 0xF0, 0x0F, 0x1E, 0x2D, 0x3C, 0x4B, 0x5A, 0x69];
        var device = new M2SplitterJr(scheduler, defaultImage);

        Assert.Equal(defaultImage, device.BatteryImage.ToArray());
        for (byte offset = 0; offset < 15; offset++)
        {
            Assert.Equal(defaultImage[offset], ReadBattMemByte(device, offset));
        }

        // Portfolio LockHardware: mode 0, wait for !BUSY, then clear the PONC
        // power-on flag via a CNT3 SYSR write with chip-select/clock toggles.
        SetMode(device, 0);
        Assert.Equal(0, ReadRegister(device, 14) & 0x08);
        Assert.NotEqual(0, ReadRegister(device, 14) & 0x04);
        SetWriteEnabled(device, true);
        SetChipSelect(device, true);
        WriteSerialByte(device, 15 | (0x08 << 4));
        SetChipSelect(device, false);
        SetChipSelect(device, true);
        SetClock(device, false);
        SetClock(device, true);
        SetChipSelect(device, false);
        Assert.Equal(0, ReadRegister(device, 14) & 0x04);

        byte[] replacement = [0xA1, 0xB2, 0xC3, 0xD4, 0xE5, 0xF6, 0x07, 0x18, 0x29, 0x3A, 0x4B, 0x5C, 0x6D, 0x7E, 0x8F];
        for (byte offset = 0; offset < 15; offset++)
        {
            WriteBattMemByte(device, offset, replacement[offset]);
        }

        Assert.Equal(replacement, device.BatteryImage.ToArray());
        for (byte offset = 0; offset < 15; offset++)
        {
            Assert.Equal(replacement[offset], ReadBattMemByte(device, offset));
        }
    }

    [Fact]
    public void SplitterJr_RtcReadsInitialDigitsAdvancesAndHonorsCounterReset()
    {
        var scheduler = new M2Scheduler();
        var initial = new DateTime(2000, 2, 28, 23, 59, 59, DateTimeKind.Unspecified);
        var device = new M2SplitterJr(scheduler, default, initial);
        SetMode(device, 0);

        Assert.Equal((2000, 2, 28, 23, 59, 59), ReadBattClock(device));

        scheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal((2000, 2, 29, 0, 0, 0), ReadBattClock(device));

        scheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal((2000, 2, 29, 0, 0, 1), ReadBattClock(device));

        WriteRegister(device, 13, 0x03);
        Assert.True(device.IsClockReset);
        Assert.Equal((2000, 1, 1, 0, 0, 0), ReadBattClock(device));
        scheduler.Advance(M2Timing.TicksPerSecond * 5);
        Assert.Equal((2000, 1, 1, 0, 0, 0), ReadBattClock(device));

        WriteRegister(device, 13, 0x01);
        Assert.False(device.IsClockReset);
        scheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal((2000, 1, 1, 0, 0, 1), ReadBattClock(device));
    }

    [Fact]
    public void SplitterJr_PortfolioClockSetSequenceUsesCounterResetAndRunningIncrements()
    {
        var scheduler = new M2Scheduler();
        var device = new M2SplitterJr(scheduler, default, new DateTime(1998, 6, 15, 12, 34, 56, DateTimeKind.Unspecified));
        SetMode(device, 0);

        // Portfolio SuperWriteBattClock: assert CNTR to reset the counters,
        // clear every digit with WriteReg(..., 0), release CNTR, then pulse the
        // selected digit counters with IncrReg. The reset state of month/day is
        // 01, so the folio passes month-1/day-1.
        (int Year, int Month, int Day, int Hour, int Minute, int Second)[] dates =
        [
            (1999, 12, 31, 23, 59, 59),
            (2010, 10, 9, 5, 6, 7),
            (2004, 2, 29, 13, 4, 5),
        ];

        foreach (var date in dates)
        {
            WritePortfolioClock(device, date);
            Assert.Equal(date, ReadBattClock(device));
        }

        scheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal((2004, 2, 29, 13, 4, 6), ReadBattClock(device));
    }

    [Fact]
    public void SplitterJr_SerialInterfaceIgnoresClockEdgesWhileDeselectedAndOnFallingEdge()
    {
        var scheduler = new M2Scheduler();
        byte[] image = [0x12, 0x34, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var device = new M2SplitterJr(scheduler, image);
        SetMode(device, 2);
        SetClock(device, false);

        Assert.Equal(1, device.ReadByte(0));
        Assert.Equal(1, device.ReadByte(1));
        Assert.Equal(0, device.ReadByte(2));
        Assert.Equal(0, device.ReadByte(3));

        // Clock pulses while /CS is inactive must not shift or commit a frame.
        SetWriteEnabled(device, true);
        device.WriteByte(3, 1);
        for (int i = 0; i < 8; i++)
        {
            SetClock(device, true);
            SetClock(device, false);
        }

        Assert.Equal(0x12, device.BatteryImage[0]);

        // A partial byte aborted by /CS deassert must not merge with the next frame.
        SetChipSelect(device, true);
        for (int i = 0; i < 5; i++)
        {
            device.WriteByte(3, 1);
            SetClock(device, true);
            SetClock(device, false);
        }

        SetChipSelect(device, false);
        WriteRegister(device, 0, 0x0A);
        Assert.Equal(0xA2, device.BatteryImage[0]);

        // Only rising clock edges advance the serial shift register.
        SetWriteEnabled(device, true);
        SetChipSelect(device, true);
        byte command = 0x30;
        for (int i = 0; i < 8; i++)
        {
            device.WriteByte(3, (byte)(command & 1));
            SetClock(device, false);
            SetClock(device, true);
            command >>= 1;
        }

        SetChipSelect(device, false);
        SetWriteEnabled(device, false);
        Assert.Equal(0x32, device.BatteryImage[0]);
        Assert.Equal(0x34, device.BatteryImage[1]);
    }

    [Fact]
    public void SplitterJr_StateRoundTripsBatteryModeAndClock()
    {
        var scheduler = new M2Scheduler();
        var device = new M2SplitterJr(scheduler, default, new DateTime(1999, 12, 31, 23, 59, 58, DateTimeKind.Unspecified));
        WriteBattMemByte(device, 0, 0xAB);
        WriteBattMemByte(device, 14, 0xCD);
        SetMode(device, 3);
        scheduler.Advance(M2Timing.TicksPerSecond);

        var writer = new StateWriter();
        scheduler.Save(writer);
        device.Save(writer);

        var restoredScheduler = new M2Scheduler();
        var restored = new M2SplitterJr(restoredScheduler);
        var reader = new StateReader(writer.ToArray());
        restoredScheduler.Load(reader);
        restored.Load(reader);

        Assert.Equal(device.BatteryImage.ToArray(), restored.BatteryImage.ToArray());
        Assert.Equal(3, restored.Mode);
        Assert.Equal(0xAB, ReadBattMemByte(restored, 0));
        Assert.Equal(0xCD, ReadBattMemByte(restored, 14));
        SetMode(restored, 0);
        Assert.Equal((1999, 12, 31, 23, 59, 59), ReadBattClock(restored));

        restoredScheduler.Advance(M2Timing.TicksPerSecond);
        Assert.Equal((2000, 1, 1, 0, 0, 0), ReadBattClock(restored));
    }

    [Fact]
    public void Machine_HomeMapsSplitterJrAndRoundTripsBatteryState()
    {
        byte[] batteryImage = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF];
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200], batteryImage: batteryImage);
        Assert.NotNull(machine.SplitterJr);
        Assert.Equal(batteryImage, machine.SplitterJr!.BatteryImage.ToArray());
        Assert.Equal(1, machine.BusCpu1.ReadByte(0x3D00_0000));
        machine.BusCpu1.WriteByte(0x3D00_0000, 0);
        Assert.Equal(0, machine.BusCpu1.ReadByte(0x3D00_0000));
        machine.BusCpu1.WriteByte(0x3D00_0000, 1);

        machine.Scheduler.Advance(1234);
        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.NotNull(restored.SplitterJr);
        Assert.Equal(batteryImage, restored.SplitterJr!.BatteryImage.ToArray());
        Assert.Equal(1, restored.SplitterJr.ReadByte(0));
    }

    private static void SetChipSelect(M2SplitterJr device, bool enabled)
    {
        device.WriteByte(0, (byte)(enabled ? 0 : 1));
    }

    private static void SetWriteEnabled(M2SplitterJr device, bool enabled)
    {
        device.WriteByte(1, (byte)(enabled ? 0 : 1));
    }

    private static void SetClock(M2SplitterJr device, bool high)
    {
        device.WriteByte(2, (byte)(high ? 1 : 0));
    }

    private static void WriteSerialByte(M2SplitterJr device, byte value)
    {
        for (int i = 0; i < 8; i++)
        {
            device.WriteByte(3, (byte)(value & 1));
            SetClock(device, false);
            SetClock(device, true);
            value >>= 1;
        }
    }

    private static void WriteRegister(M2SplitterJr device, byte register, byte value)
    {
        SetWriteEnabled(device, true);
        SetChipSelect(device, true);
        WriteSerialByte(device, (byte)(register | (value << 4)));
        SetChipSelect(device, false);
        SetWriteEnabled(device, false);
    }

    private static byte ReadRegister(M2SplitterJr device, byte register)
    {
        SetWriteEnabled(device, false);
        SetChipSelect(device, true);
        WriteSerialByte(device, register);
        byte value = 0;
        for (int i = 0; i < 8; i++)
        {
            SetClock(device, false);
            SetClock(device, true);
            value |= (byte)((device.ReadByte(3) & 1) << i);
        }

        SetChipSelect(device, false);
        return (byte)(value >> 4);
    }

    private static void WritePortfolioClock(
        M2SplitterJr device,
        (int Year, int Month, int Day, int Hour, int Minute, int Second) date)
    {
        WriteRegister(device, 13, 0x03);
        WriteRegisterPair(device, 12, 11, 0);
        WriteRegisterPair(device, 10, 9, 0);
        WriteRegisterPair(device, 8, 7, 0);
        WriteRegisterPair(device, 5, 4, 0);
        WriteRegisterPair(device, 3, 2, 0);
        WriteRegisterPair(device, 1, 0, 0);
        WriteRegister(device, 6, 0);
        WriteRegister(device, 13, 0x01);

        IncrementRegisterPair(device, 12, 11, (date.Year - 1900) % 100);
        IncrementRegisterPair(device, 10, 9, date.Month - 1);
        IncrementRegisterPair(device, 8, 7, date.Day - 1);
        IncrementRegister(device, 4, date.Hour);
        IncrementRegisterPair(device, 3, 2, date.Minute);
        IncrementRegisterPair(device, 1, 0, date.Second);
    }

    private static void WriteRegisterPair(M2SplitterJr device, byte tensRegister, byte onesRegister, byte value)
    {
        WriteRegister(device, tensRegister, (byte)(value / 10));
        WriteRegister(device, onesRegister, (byte)(value % 10));
    }

    private static void IncrementRegister(M2SplitterJr device, byte register, int count)
    {
        SetWriteEnabled(device, true);
        SetChipSelect(device, true);
        for (int i = 0; i < count; i++)
        {
            WriteSerialByte(device, register);
        }

        SetChipSelect(device, false);
        SetWriteEnabled(device, false);
    }

    private static void IncrementRegisterPair(M2SplitterJr device, byte tensRegister, byte onesRegister, int value)
    {
        IncrementRegister(device, tensRegister, value / 10);
        IncrementRegister(device, onesRegister, value % 10);
    }

    private static void SetMode(M2SplitterJr device, byte mode)
    {
        WriteRegister(device, 15, mode);
    }

    private static byte ReadBattMemByte(M2SplitterJr device, byte offset)
    {
        SetMode(device, 2);
        byte high = ReadRegister(device, offset);
        SetMode(device, 3);
        byte low = ReadRegister(device, offset);
        return (byte)((high << 4) | low);
    }

    private static void WriteBattMemByte(M2SplitterJr device, byte offset, byte value)
    {
        SetMode(device, 2);
        WriteRegister(device, offset, (byte)(value >> 4));
        SetMode(device, 3);
        WriteRegister(device, offset, (byte)(value & 0x0F));
    }

    private static (int Year, int Month, int Day, int Hour, int Minute, int Second) ReadBattClock(M2SplitterJr device)
    {
        int second = ReadRegister(device, 0) + (ReadRegister(device, 1) * 10);
        int minute = ReadRegister(device, 2) + (ReadRegister(device, 3) * 10);
        int hour = ReadRegister(device, 4) + ((ReadRegister(device, 5) & 0x03) * 10);
        int day = ReadRegister(device, 7) + (ReadRegister(device, 8) * 10);
        int month = ReadRegister(device, 9) + (ReadRegister(device, 10) * 10);
        int year = ReadRegister(device, 11) + (ReadRegister(device, 12) * 10);
        if (year < 93)
        {
            year += 100;
        }

        return (year + 1900, month, day, hour, minute, second);
    }
}
