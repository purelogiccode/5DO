using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2CdeLccdTests
{
    [Fact]
    public void Cde_BatchesCdCommandAckWithImmediateReport()
    {
        M2Cde cde = CreateCde(out M2Scheduler scheduler, out _, new TestDiscSource());
        SendStatusHandshake(cde, scheduler);

        WriteCdCommand(cde, scheduler, 0x0B, 0x01);

        Assert.NotEqual(0u, cde.InterruptStatus & 0x18u);
        byte[] chunk = ReadStatusChunk(cde);
        Assert.Equal(new byte[] { 0x0B, 0x1B, 0x02 }, chunk);
        Assert.Equal(0u, cde.ReadUInt32(0x2C) & 0x100u);
        cde.WriteUInt32(0x418, 0x18);
        Assert.Equal(0u, cde.InterruptStatus & 0x18u);

        SendStatusHandshake(cde, scheduler);
        WriteCdCommand(cde, scheduler, 0x83, 0, 0, 0, 0, 0, 0);
        chunk = ReadStatusChunk(cde);
        Assert.Equal(12, chunk.Length);
        Assert.Equal(0x83, chunk[0]);
        Assert.Equal(0x30, chunk[5]);
        Assert.Equal(0x01, chunk[6]);
    }

    [Fact]
    public void Lccd_ReportsExpectedTocEntries()
    {
        var scheduler = new M2Scheduler();
        var drive = new M2LccdDrive(scheduler, new TestDiscSource());
        var packets = new List<byte[]>();
        drive.StatusPacketHandler = packets.Add;

        SendDriveCommand(drive, 0x06, 0x00, 0x00);
        SendDriveCommand(drive, 0x09, 0x00, 0x00, 0x00);
        SendDriveCommand(drive, 0x08, 0x03);
        SendDriveCommand(drive, 0x0C, 0x02);
        scheduler.Advance(M2Timing.FromMilliseconds(16));

        var reports = new List<byte[]>();
        foreach (byte[] packet in packets)
        {
            if (packet.Length == 11 && packet[0] == 0x1C)
            {
                reports.Add(packet);
            }
        }

        Assert.True(reports.Count >= 4);
        Assert.Equal(new byte[] { 0x1C, 0x41, 0x00, 0xA0, 0, 0, 0, 0, 0x01, 0x00, 0x00 }, reports[0]);
        Assert.Equal(new byte[] { 0x1C, 0x41, 0x00, 0xA1, 0, 0, 0, 0, 0x01, 0x00, 0x00 }, reports[1]);
        Assert.Equal(new byte[] { 0x1C, 0x41, 0x00, 0xA2, 0, 0, 0, 0, 0x00, 0x02, 0x04 }, reports[2]);
        Assert.Equal(new byte[] { 0x1C, 0x41, 0x00, 0x01, 0, 0, 0, 0, 0x00, 0x02, 0x00 }, reports[3]);
    }

    [Fact]
    public void Lccd_WDataPatternPassesThreeDoEnergyCheck()
    {
        var scheduler = new M2Scheduler();
        var drive = new M2LccdDrive(scheduler, new TestDiscSource());
        var chunks = new List<byte[]>();
        var packets = new List<byte[]>();
        drive.WDataHandler = chunks.Add;
        drive.StatusPacketHandler = packets.Add;

        SendDriveCommand(drive, 0x24, 0x00, 0x40, 0x00);
        scheduler.Advance(M2Timing.FromMilliseconds(30));

        Assert.Equal(256, chunks.Count);
        int totalBytes = 0;
        int cosHi = 0;
        int sinHi = 0;
        int cosLo = 0;
        int sinLo = 0;
        foreach (byte[] chunk in chunks)
        {
            totalBytes += chunk.Length;
            int phase = 0;
            int bitx = 8;
            int bytex = 0;
            byte tbyte = 0;
            while (true)
            {
                if (bitx >= 8)
                {
                    if (bytex >= chunk.Length)
                    {
                        break;
                    }

                    tbyte = chunk[bytex++];
                    bitx = 0;
                }

                int bit = (tbyte >> (7 - bitx)) & 1;
                bitx++;
                if (bit != 0)
                {
                    switch (phase)
                    {
                        case 0:
                            cosHi++;
                            cosLo++;
                            break;
                        case 1:
                            sinHi++;
                            break;
                        case 2:
                            cosHi--;
                            sinLo++;
                            break;
                        case 3:
                            sinHi--;
                            break;
                        case 4:
                            cosHi++;
                            cosLo--;
                            break;
                        case 5:
                            sinHi++;
                            break;
                        case 6:
                            cosHi--;
                            sinLo--;
                            break;
                        case 7:
                            sinHi--;
                            break;
                    }
                }

                phase = (phase + 1) & 7;
            }
        }

        Assert.Equal(16_384, totalBytes);
        int energyHi = (sinHi * sinHi) + (cosHi * cosHi);
        int energyLo = (sinLo * sinLo) + (cosLo * cosLo);
        Assert.True(energyLo > 0);
        Assert.True(energyHi / energyLo > 10);
        Assert.Single(packets);
        Assert.Equal(0x24, packets[0][0]);
    }

    [Fact]
    public void Cde_StreamsSectorBlocksThroughCdDma()
    {
        M2Cde cde = CreateCde(out M2Scheduler scheduler, out M2Memory ram, new TestDiscSource());
        cde.WriteUInt32(0x700, 0xFFFF_FFFF);
        cde.WriteUInt32(0x308, 0x4000_0000);
        cde.WriteUInt32(0x30C, 2344);
        cde.WriteUInt32(0x318, 0x4000_1000);
        cde.WriteUInt32(0x31C, 2344);
        cde.WriteUInt32(0x300, 0x20);
        cde.WriteUInt32(0x300, 0x40);
        cde.WriteUInt32(0x300, 0x80);

        WriteCdCommand(cde, scheduler, 0x08, 0x02);
        WriteCdCommand(cde, scheduler, 0x06, 0x78, 0x00);
        WriteCdCommand(cde, scheduler, 0x09, 0x00, 0x00, 150);
        WriteCdCommand(cde, scheduler, 0x08, 0x03);
        scheduler.Advance(M2Timing.FromMilliseconds(4));

        Assert.Equal(0x00, ram.ReadByte(0));
        Assert.Equal(0x02, ram.ReadByte(1));
        Assert.Equal(0x00, ram.ReadByte(2));
        Assert.Equal(0x01, ram.ReadByte(3));
        Assert.Equal(0x00, ram.ReadByte(4));
        Assert.Equal(0x01, ram.ReadByte(5));
        Assert.Equal(0xFF, ram.ReadByte(4 + 2047));
        Assert.Equal(0x00, ram.ReadByte(2340));
        Assert.Equal(0x02, ram.ReadByte(2341));
        Assert.Equal(0x00, ram.ReadByte(2342));
        Assert.Equal(0x00, ram.ReadByte(2343));
        Assert.NotEqual(0u, cde.InterruptStatus & 0x400u);
        Assert.Equal(0x4000_1000u, cde.ReadUInt32(0x308));
        Assert.Equal(2344u, cde.ReadUInt32(0x30C));

        cde.WriteUInt32(0x418, 0x400);
        scheduler.Advance(M2Timing.FromMilliseconds(4));
        Assert.Equal(0x00, ram.ReadByte(0x1000));
        Assert.Equal(0x02, ram.ReadByte(0x1001));
        Assert.Equal(0x01, ram.ReadByte(0x1002));
        Assert.Equal(0x01, ram.ReadByte(0x1003));
        Assert.Equal(0x25, ram.ReadByte(0x1004));
        Assert.NotEqual(0u, cde.InterruptStatus & 0x400u);
    }

    [Fact]
    public void CdeLccd_StateRoundTripsWhileStreaming()
    {
        var bus1 = new M2Bus();
        var ram1 = new M2Memory(0x4000);
        bus1.Map(0x4000_0000, 0x4000, ram1, "ram");
        var scheduler1 = new M2Scheduler();
        var source = new TestDiscSource();
        var cde1 = new M2Cde(scheduler1, bus1, M2Cde.HomeSystemConfig, source);
        SendStatusHandshake(cde1, scheduler1);
        WriteCdCommand(cde1, scheduler1, 0x0B, 0x01);
        cde1.WriteUInt32(0x308, 0x4000_0000);
        cde1.WriteUInt32(0x30C, 2344);
        cde1.WriteUInt32(0x318, 0x4000_1000);
        cde1.WriteUInt32(0x31C, 2344);
        cde1.WriteUInt32(0x300, 0x20);
        cde1.WriteUInt32(0x300, 0x40);
        cde1.WriteUInt32(0x300, 0x80);
        WriteDriveCommand(cde1, scheduler1, 0x08, 0x03);
        scheduler1.Advance(M2Timing.FromMicroseconds(50));

        var writer = new StateWriter();
        scheduler1.Save(writer);
        cde1.Save(writer);
        byte[] state = writer.WrittenSpan.ToArray();

        var bus2 = new M2Bus();
        var ram2 = new M2Memory(0x4000);
        bus2.Map(0x4000_0000, 0x4000, ram2, "ram");
        var scheduler2 = new M2Scheduler();
        var cde2 = new M2Cde(scheduler2, bus2, M2Cde.HomeSystemConfig, source);
        var reader = new StateReader(state);
        scheduler2.Load(reader);
        cde2.Load(reader);

        var writer2 = new StateWriter();
        scheduler2.Save(writer2);
        cde2.Save(writer2);
        Assert.Equal(state, writer2.WrittenSpan.ToArray());
    }

    private static M2Cde CreateCde(
        out M2Scheduler scheduler,
        out M2Memory ram,
        ITrackedDiscSource? disc)
    {
        var bus = new M2Bus();
        ram = new M2Memory(0x4000);
        bus.Map(0x4000_0000, 0x4000, ram, "ram");
        scheduler = new M2Scheduler();
        return new M2Cde(scheduler, bus, M2Cde.HomeSystemConfig, disc);
    }

    private static void WriteCdCommand(M2Cde cde, M2Scheduler scheduler, params byte[] bytes)
    {
        WriteDriveCommand(cde, scheduler, bytes);
        scheduler.Advance(M2Timing.FromMicroseconds(25));
    }

    private static void WriteDriveCommand(M2Cde cde, M2Scheduler scheduler, params byte[] bytes)
    {
        foreach (byte value in bytes)
        {
            cde.WriteUInt32(0x28, value);
            scheduler.Advance(M2Timing.FromMicroseconds(3));
        }
    }

    private static void SendStatusHandshake(M2Cde cde, M2Scheduler scheduler)
    {
        cde.WriteUInt32(0x28, 0x180);
        scheduler.Advance(M2Timing.FromMicroseconds(3));
    }

    private static byte[] ReadStatusChunk(M2Cde cde)
    {
        var bytes = new List<byte>();
        while (true)
        {
            uint value = cde.ReadUInt32(0x2C);
            if ((value & 0x100) == 0)
            {
                break;
            }

            bytes.Add((byte)value);
        }

        return [.. bytes];
    }

    private static void SendDriveCommand(M2LccdDrive drive, params byte[] bytes)
    {
        foreach (byte value in bytes)
        {
            drive.ReceiveCommandByte(value);
        }
    }

    private sealed class TestDiscSource : ITrackedDiscSource
    {
        public IReadOnlyList<DiscTrack> Tracks { get; } =
            [new DiscTrack(1, DiscTrackKind.Data, 0, 4, 2048)];

        public int TotalSectorCount => 4;

        public int SectorCount => 4;

        public int SectorSize => 2048;

        public void ReadSector(int lba, Span<byte> destination)
        {
            for (int i = 0; i < destination.Length; i++)
            {
                destination[i] = (byte)((lba * 37) + i);
            }
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            ReadSector(lba, destination[..2048]);
            return 2048;
        }

        public void Dispose()
        {
        }
    }
}
