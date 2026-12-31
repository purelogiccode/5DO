using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2CdeLccdTests
{
    private const uint UniqueIdReset = 0x0001_9A1E;
    private const uint UniqueIdWrite0 = 0x0004_3D01;
    private const uint UniqueIdWrite1 = 0x0004_0601;
    private const uint UniqueIdRead = 0x0002_020B;

    private static readonly uint[] UniqueIdReadRomWriteSequence =
    [
        UniqueIdWrite1,
        UniqueIdWrite1,
        UniqueIdWrite0,
        UniqueIdWrite0,
        UniqueIdWrite1,
        UniqueIdWrite1,
        UniqueIdWrite0,
        UniqueIdWrite0,
    ];

    private static readonly int[] LccdSubcodeOffsets =
    [
        0, 66, 125, 191, 100, 50, 150, 175, 8, 33, 58, 83, 108, 133, 158, 183,
        16, 41, 25, 91, 116, 141, 166, 75, 24, 90, 149, 215, 124, 74, 174, 199,
        32, 57, 82, 107, 132, 157, 182, 207, 40, 65, 49, 115, 140, 165, 190, 99,
        48, 114, 173, 239, 148, 98, 198, 223, 56, 81, 106, 131, 156, 181, 206, 231,
        64, 89, 73, 139, 164, 189, 214, 123, 72, 138, 197, 263, 172, 122, 222, 247,
        80, 105, 130, 155, 180, 205, 230, 255, 88, 113, 97, 163, 188, 213, 238, 147,
    ];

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
    public void Lccd_StreamsDigitalAudioSectorBlocksInAudioFormat()
    {
        var scheduler = new M2Scheduler();
        var source = new AudioDiscSource();
        var drive = new M2LccdDrive(scheduler, source);
        var blocks = new List<byte[]>();
        drive.DataBlockHandler = blocks.Add;

        SendDriveCommand(drive, 0x06, 0x00, 0x00);
        SendDriveCommand(drive, 0x09, 0x00, 0x00, 0x96);
        SendDriveCommand(drive, 0x08, 0x03);
        scheduler.Advance(M2Timing.FromMilliseconds(4));

        byte[] expected = new byte[2352];
        source.ReadTrackSector(0, expected);
        Assert.Single(blocks);
        Assert.Equal(expected, blocks[0]);

        scheduler.Advance(M2Timing.FromMilliseconds(4));
        byte[] expectedNext = new byte[2352];
        source.ReadTrackSector(1, expectedNext);
        Assert.Equal(2, blocks.Count);
        Assert.Equal(expectedNext, blocks[1]);
    }

    [Fact]
    public void Cde_StreamsDigitalAudioSectorBlockThroughCdDma()
    {
        var source = new AudioDiscSource();
        M2Cde cde = CreateCde(out M2Scheduler scheduler, out M2Memory ram, source);
        cde.WriteUInt32(0x700, 0xFFFF_FFFF);
        cde.WriteUInt32(0x308, 0x4000_0000);
        cde.WriteUInt32(0x30C, 2352);
        cde.WriteUInt32(0x318, 0x4000_1000);
        cde.WriteUInt32(0x31C, 2352);
        cde.WriteUInt32(0x300, 0x20);
        cde.WriteUInt32(0x300, 0x40);
        cde.WriteUInt32(0x300, 0x80);

        WriteCdCommand(cde, scheduler, 0x08, 0x02);
        WriteCdCommand(cde, scheduler, 0x06, 0x00, 0x00);
        WriteCdCommand(cde, scheduler, 0x09, 0x00, 0x00, 150);
        WriteCdCommand(cde, scheduler, 0x08, 0x03);
        scheduler.Advance(M2Timing.FromMilliseconds(4));

        byte[] expected = new byte[2352];
        source.ReadTrackSector(0, expected);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], ram.ReadByte((uint)i));
        }

        Assert.NotEqual(0u, cde.InterruptStatus & 0x400u);
    }

    [Fact]
    public void Lccd_StreamsScrambledSubcodeBlocksWithQWhenEnabled()
    {
        var scheduler = new M2Scheduler();
        var drive = new M2LccdDrive(scheduler, new TestDiscSource());
        var blocks = new List<byte[]>();
        drive.SubcodeBlockHandler = blocks.Add;

        SendDriveCommand(drive, 0x06, 0x78, 0x01);
        SendDriveCommand(drive, 0x09, 0x00, 0x00, 150);
        SendDriveCommand(drive, 0x08, 0x03);
        scheduler.Advance(M2Timing.FromMilliseconds(14));

        Assert.Equal(4, blocks.Count);
        foreach (byte[] block in blocks)
        {
            Assert.Equal(98, block.Length);
            Assert.NotEqual(0, block[0] & 0x80);
            Assert.NotEqual(0, block[1] & 0x80);
            for (int i = 2; i < block.Length; i++)
            {
                Assert.Equal(0, block[i] & 0x80);
            }
        }

        Assert.Equal(
            new byte[] { 0x00, 0x41, 0x01, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0xF0, 0x34 },
            DecodeSubcodeQ(DecodeLccdSubcode(blocks, 0)));
        Assert.Equal(
            new byte[] { 0x00, 0x41, 0x01, 0x01, 0x00, 0x02, 0x01, 0x00, 0x00, 0x01, 0x96, 0xA1 },
            DecodeSubcodeQ(DecodeLccdSubcode(blocks, 1)));

        SendDriveCommand(drive, 0x06, 0x78, 0x00);
        scheduler.Advance(M2Timing.FromMilliseconds(4));
        Assert.Equal(4, blocks.Count);
    }

    [Fact]
    public void Lccd_StreamsAudioSectorWithSubcodeWhenAudioSubcodeSelected()
    {
        var scheduler = new M2Scheduler();
        var source = new AudioDiscSource();
        var drive = new M2LccdDrive(scheduler, source);
        var audioBlocks = new List<byte[]>();
        var subcodeBlocks = new List<byte[]>();
        drive.DataBlockHandler = audioBlocks.Add;
        drive.SubcodeBlockHandler = subcodeBlocks.Add;

        SendDriveCommand(drive, 0x06, 0x00, 0x01);
        SendDriveCommand(drive, 0x09, 0x00, 0x00, 150);
        SendDriveCommand(drive, 0x08, 0x03);
        scheduler.Advance(M2Timing.FromMilliseconds(14));

        Assert.Equal(2, audioBlocks.Count);
        Assert.Equal(4, subcodeBlocks.Count);
        byte[] expectedAudio = new byte[2352];
        source.ReadTrackSector(0, expectedAudio);
        Assert.Equal(expectedAudio, audioBlocks[0]);
        Assert.Equal(
            new byte[] { 0x00, 0x01, 0x01, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0xAF, 0xED },
            DecodeSubcodeQ(DecodeLccdSubcode(subcodeBlocks, 0)));
        Assert.Equal(
            new byte[] { 0x00, 0x01, 0x01, 0x01, 0x00, 0x02, 0x01, 0x00, 0x00, 0x01, 0xC9, 0x78 },
            DecodeSubcodeQ(DecodeLccdSubcode(subcodeBlocks, 1)));
    }

    [Fact]
    public void Lccd_SetSpeedFineBitAndPitchControlSectorCadence()
    {
        ulong elapsed = M2Timing.FromMilliseconds(1005);
        Assert.Equal(75, CountLccdBlocks(elapsed, 0x11, 0x00));
        Assert.Equal(76, CountLccdBlocks(elapsed, 0x11, 0x0A));
        Assert.Equal(74, CountLccdBlocks(elapsed, 0x11, 0xF6));
        Assert.Equal(150, CountLccdBlocks(elapsed, 0x12, 0x0A));
    }

    [Fact]
    public void Cde_StreamsSubcodeBlocksThroughCdDmaChannelOne()
    {
        M2Cde cde = CreateCde(out M2Scheduler scheduler, out M2Memory ram, new TestDiscSource());
        cde.WriteUInt32(0x700, 0xFFFF_FFFF);
        cde.WriteUInt32(0x308, 0x4000_0000);
        cde.WriteUInt32(0x30C, 2344);
        cde.WriteUInt32(0x318, 0x4000_0800);
        cde.WriteUInt32(0x31C, 2344);
        cde.WriteUInt32(0x328, 0x4000_2000);
        cde.WriteUInt32(0x32C, 392);
        cde.WriteUInt32(0x338, 0x4000_2800);
        cde.WriteUInt32(0x33C, 392);
        cde.WriteUInt32(0x300, 0x20);
        cde.WriteUInt32(0x300, 0x40);
        cde.WriteUInt32(0x300, 0x80);
        cde.WriteUInt32(0x320, 0x20);
        cde.WriteUInt32(0x320, 0x40);
        cde.WriteUInt32(0x320, 0x80);

        WriteCdCommand(cde, scheduler, 0x06, 0x78, 0x01);
        WriteCdCommand(cde, scheduler, 0x09, 0x00, 0x00, 150);
        WriteCdCommand(cde, scheduler, 0x08, 0x03);
        scheduler.Advance(M2Timing.FromMilliseconds(14));

        Assert.NotEqual(0u, cde.InterruptStatus & 0x400u);
        Assert.NotEqual(0u, cde.InterruptStatus & 0x800u);
        Assert.Equal(0x00, ram.ReadByte(0));
        Assert.Equal(0x02, ram.ReadByte(1));
        for (int block = 0; block < 4; block++)
        {
            uint start = 0x2000u + (uint)(block * 98);
            Assert.NotEqual(0, ram.ReadByte(start) & 0x80);
            Assert.NotEqual(0, ram.ReadByte(start + 1u) & 0x80);
            for (int i = 2; i < 98; i++)
            {
                Assert.Equal(0, ram.ReadByte(start + (uint)i) & 0x80);
            }
        }

        var raw = new List<byte[]>();
        for (int block = 0; block < 4; block++)
        {
            byte[] bytes = new byte[98];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = ram.ReadByte(0x2000u + (uint)((block * 98) + i));
            }

            raw.Add(bytes);
        }

        Assert.Equal(
            new byte[] { 0x00, 0x41, 0x01, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0xF0, 0x34 },
            DecodeSubcodeQ(DecodeLccdSubcode(raw, 0)));
    }

    [Fact]
    public void Cde_DallasUniqueIdFollowsPortfolioLoneStarSequence()
    {
        Assert.Equal(0x0A00_0000_0000_0101ul, M2Cde.CreateDallasUniqueId(1));
        Assert.Equal(0x6412_3456_789A_BC01ul, M2Cde.CreateDallasUniqueId(0x1234_5678_9ABCul));
        Assert.Equal(0x01A5_A5A5_A5A5_A501ul, M2Cde.CreateDallasUniqueId(0xA5A5_A5A5_A5A5ul));

        var absentBus = new M2Bus();
        var absentRam = new M2Memory(0x4000);
        absentBus.Map(0x4000_0000, 0x4000, absentRam, "ram");
        var absentScheduler = new M2Scheduler();
        var absent = new M2Cde(absentScheduler, absentBus, M2Cde.HomeSystemConfig);
        SendUniqueIdCommand(absent, absentScheduler, UniqueIdReset);
        Assert.Null(absent.UniqueIdRom);
        Assert.Equal(0xFFFF_FFFFu, absent.ReadUInt32(0x224));

        var bus = new M2Bus();
        var ram = new M2Memory(0x4000);
        bus.Map(0x4000_0000, 0x4000, ram, "ram");
        var scheduler = new M2Scheduler();
        ulong rom = M2Cde.CreateDallasUniqueId(0x1234_5678_9ABCul);
        var cde = new M2Cde(scheduler, bus, M2Cde.HomeSystemConfig, uniqueIdRom: rom);
        Assert.Equal(rom, cde.UniqueIdRom);
        SendUniqueIdCommand(cde, scheduler, UniqueIdReset);
        Assert.Equal(0u, cde.ReadUInt32(0x224));

        foreach (uint command in UniqueIdReadRomWriteSequence)
        {
            SendUniqueIdCommand(cde, scheduler, command);
        }

        ulong read = 0;
        for (int bit = 0; bit < 64; bit++)
        {
            SendUniqueIdCommand(cde, scheduler, UniqueIdRead);
            read |= (ulong)(cde.ReadUInt32(0x224) & 1u) << bit;
        }

        Assert.Equal(rom, read);
    }

    [Fact]
    public void Cde_UniqueIdStateRoundTripsMidCommandAndRead()
    {
        ulong rom = M2Cde.CreateDallasUniqueId(0x1234_5678_9ABCul);
        var bus1 = new M2Bus();
        var ram1 = new M2Memory(0x4000);
        bus1.Map(0x4000_0000, 0x4000, ram1, "ram");
        var scheduler1 = new M2Scheduler();
        var cde1 = new M2Cde(scheduler1, bus1, M2Cde.HomeSystemConfig, uniqueIdRom: rom);
        SendUniqueIdCommand(cde1, scheduler1, UniqueIdReset);
        for (int i = 0; i < 4; i++)
        {
            SendUniqueIdCommand(cde1, scheduler1, UniqueIdReadRomWriteSequence[i]);
        }

        var writer1 = new StateWriter();
        scheduler1.Save(writer1);
        cde1.Save(writer1);
        byte[] state1 = writer1.WrittenSpan.ToArray();

        var bus2 = new M2Bus();
        var ram2 = new M2Memory(0x4000);
        bus2.Map(0x4000_0000, 0x4000, ram2, "ram");
        var scheduler2 = new M2Scheduler();
        var cde2 = new M2Cde(scheduler2, bus2, M2Cde.HomeSystemConfig, uniqueIdRom: rom);
        var reader1 = new StateReader(state1);
        scheduler2.Load(reader1);
        cde2.Load(reader1);
        for (int i = 4; i < UniqueIdReadRomWriteSequence.Length; i++)
        {
            SendUniqueIdCommand(cde2, scheduler2, UniqueIdReadRomWriteSequence[i]);
        }

        ulong read = 0;
        for (int bit = 0; bit < 13; bit++)
        {
            SendUniqueIdCommand(cde2, scheduler2, UniqueIdRead);
            read |= (ulong)(cde2.ReadUInt32(0x224) & 1u) << bit;
        }

        var writer2 = new StateWriter();
        scheduler2.Save(writer2);
        cde2.Save(writer2);
        byte[] state2 = writer2.WrittenSpan.ToArray();

        var bus3 = new M2Bus();
        var ram3 = new M2Memory(0x4000);
        bus3.Map(0x4000_0000, 0x4000, ram3, "ram");
        var scheduler3 = new M2Scheduler();
        var cde3 = new M2Cde(scheduler3, bus3, M2Cde.HomeSystemConfig, uniqueIdRom: rom);
        var reader2 = new StateReader(state2);
        scheduler3.Load(reader2);
        cde3.Load(reader2);
        for (int bit = 13; bit < 64; bit++)
        {
            SendUniqueIdCommand(cde3, scheduler3, UniqueIdRead);
            read |= (ulong)(cde3.ReadUInt32(0x224) & 1u) << bit;
        }

        Assert.Equal(rom, read);
        var writer3 = new StateWriter();
        scheduler3.Save(writer3);
        cde3.Save(writer3);
        var reader3 = new StateReader(writer3.ToArray());
        scheduler3.Load(reader3);
        cde3.Load(reader3);
        Assert.Equal(rom, cde3.UniqueIdRom);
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
        cde1.WriteUInt32(0x328, 0x4000_2000);
        cde1.WriteUInt32(0x32C, 392);
        cde1.WriteUInt32(0x338, 0x4000_2800);
        cde1.WriteUInt32(0x33C, 392);
        cde1.WriteUInt32(0x320, 0x20);
        cde1.WriteUInt32(0x320, 0x40);
        cde1.WriteUInt32(0x320, 0x80);
        WriteDriveCommand(cde1, scheduler1, 0x06, 0x78, 0x01);
        WriteDriveCommand(cde1, scheduler1, 0x09, 0x00, 0x00, 150);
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

        scheduler2.Advance(M2Timing.FromMilliseconds(14));
        Assert.NotEqual(0u, cde2.InterruptStatus & 0x800u);
        for (int block = 0; block < 4; block++)
        {
            Assert.NotEqual(0, ram2.ReadByte(0x2000u + (uint)(block * 98)) & 0x80);
        }
    }

    private static void SendUniqueIdCommand(M2Cde cde, M2Scheduler scheduler, uint command)
    {
        cde.WriteUInt32(0x220, command);
        cde.WriteUInt32(0x418, 0x0010_0000);
        scheduler.Advance(M2Timing.FromMicroseconds(250));
        Assert.NotEqual(0u, cde.ReadUInt32(0x018) & 0x0010_0000u);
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

    private static int CountLccdBlocks(ulong ticks, byte speed, byte pitch)
    {
        var scheduler = new M2Scheduler();
        var drive = new M2LccdDrive(scheduler, new TestDiscSource(200));
        int count = 0;
        drive.DataBlockHandler = _ => count++;
        SendDriveCommand(drive, 0x04, speed, pitch);
        SendDriveCommand(drive, 0x09, 0x00, 0x00, 150);
        SendDriveCommand(drive, 0x08, 0x03);
        scheduler.Advance(ticks);
        return count;
    }

    private static byte[] DecodeLccdSubcode(List<byte[]> rawBlocks, int startBlock)
    {
        byte[] stream = new byte[3 * 98];
        for (int block = 0; block < 3; block++)
        {
            rawBlocks[startBlock + block].CopyTo(stream, block * 98);
        }

        byte[] output = new byte[96];
        for (int x = 0; x < 96; x++)
        {
            int offset = LccdSubcodeOffsets[x];
            int sourceBlock = offset / 96;
            int index = offset + (2 * sourceBlock) + 2;
            output[x] = (byte)(stream[index] & 0x7F);
        }

        return output;
    }

    private static byte[] DecodeSubcodeQ(ReadOnlySpan<byte> subcode)
    {
        var q = new byte[12];
        for (int bit = 0; bit < 96; bit++)
        {
            if ((subcode[bit] & 0x40) != 0)
            {
                q[bit >> 3] |= (byte)(1 << (7 - (bit & 7)));
            }
        }

        return q;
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
        private readonly int _sectorCount;

        public TestDiscSource(int sectorCount = 4)
        {
            _sectorCount = sectorCount;
            Tracks = [new DiscTrack(1, DiscTrackKind.Data, 0, sectorCount, 2048)];
        }

        public IReadOnlyList<DiscTrack> Tracks { get; }

        public int TotalSectorCount => _sectorCount;

        public int SectorCount => _sectorCount;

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

    private sealed class AudioDiscSource : ITrackedDiscSource
    {
        public IReadOnlyList<DiscTrack> Tracks { get; } =
            [new DiscTrack(1, DiscTrackKind.Audio, 0, 2, 2352)];

        public int TotalSectorCount => 2;

        public int SectorCount => 2;

        public int SectorSize => 2352;

        public void ReadSector(int lba, Span<byte> destination)
        {
            FillAudioSector(lba, destination);
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            FillAudioSector(lba, destination[..2352]);
            return 2352;
        }

        public void Dispose()
        {
        }

        private static void FillAudioSector(int lba, Span<byte> destination)
        {
            for (int i = 0; i < destination.Length; i++)
            {
                destination[i] = (byte)((lba * 53) + (i * 3));
            }
        }
    }
}
