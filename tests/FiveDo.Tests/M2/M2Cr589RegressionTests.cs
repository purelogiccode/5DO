using System;
using System.Collections.Generic;
using System.Text;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2Cr589RegressionTests
{
    private const byte InquiryCdbLength = 36;

    [Fact]
    public void Inquiry_ReportsFirmwareIdentityAndResetPreservesFirmware()
    {
        using var source = new MultiTrackDisc();
        (M2Scheduler scheduler, M2Cr589 cr589) = CreateReadyDrive(source);
        const string FirmwareIdentity = "MATSHITACD-ROM CR-589   GS0N";

        SendAtapiPacket(cr589, InquiryCdb());
        byte[] inquiry = ReadAtapiData(cr589, InquiryCdbLength);
        Assert.Equal(FirmwareIdentity, Encoding.ASCII.GetString(inquiry, 8, 28));

        const string Replacement = "TEST FIRMWARE IDENTITY 12345";
        Assert.Equal(28, Replacement.Length);
        SendAtapiPacket(cr589, WriteBufferCdb(0x3AB, 32 + 28));
        byte[] buffer = new byte[32 + 28];
        Encoding.ASCII.GetBytes(Replacement).CopyTo(buffer, 32);
        SendAtapiDataOut(cr589, buffer);

        SendAtapiPacket(cr589, InquiryCdb());
        byte[] modified = ReadAtapiData(cr589, InquiryCdbLength);
        Assert.Equal(Replacement, Encoding.ASCII.GetString(modified, 8, 28));

        cr589.Reset();
        scheduler.Advance(M2Timing.FromMilliseconds(10));
        SendAtapiPacket(cr589, InquiryCdb());
        byte[] afterReset = ReadAtapiData(cr589, InquiryCdbLength);
        Assert.Equal(Replacement, Encoding.ASCII.GetString(afterReset, 8, 28));

        cr589.Reset();
        scheduler.Advance(M2Timing.FromMilliseconds(10));
        SendAtapiPacket(cr589, WriteBufferCdb(0x3AB, 32 + 28));
        byte[] restore = new byte[32 + 28];
        Encoding.ASCII.GetBytes(FirmwareIdentity).CopyTo(restore, 32);
        SendAtapiDataOut(cr589, restore);
        SendAtapiPacket(cr589, InquiryCdb());
        byte[] restored = ReadAtapiData(cr589, InquiryCdbLength);
        Assert.Equal(FirmwareIdentity, Encoding.ASCII.GetString(restored, 8, 28));
    }

    [Fact]
    public void ReadAndWriteBuffer_AreBoundedAtTheFirmwareEnd()
    {
        using var source = new MultiTrackDisc();
        (_, M2Cr589 cr589) = CreateReadyDrive(source);

        byte[] tailPayload = new byte[16];
        for (int i = 0; i < tailPayload.Length; i++)
        {
            tailPayload[i] = (byte)(0xA0 + i);
        }

        SendAtapiPacket(cr589, WriteBufferCdb(0xFFF8, 32 + tailPayload.Length));
        byte[] writeTail = new byte[32 + tailPayload.Length];
        tailPayload.CopyTo(writeTail, 32);
        SendAtapiDataOut(cr589, writeTail);

        SendAtapiPacket(cr589, ReadBufferCdb(0xFFF8, 16));
        byte[] readTail = ReadAtapiData(cr589, 16);
        Assert.Equal(tailPayload.AsSpan(0, 8).ToArray(), readTail.AsSpan(0, 8).ToArray());
        Assert.Equal(new byte[8], readTail.AsSpan(8, 8).ToArray());

        byte[] longPayload = new byte[64];
        for (int i = 0; i < longPayload.Length; i++)
        {
            longPayload[i] = (byte)(0xB0 + i);
        }

        SendAtapiPacket(cr589, WriteBufferCdb(0xFFE0, 32 + longPayload.Length));
        byte[] writeLong = new byte[32 + longPayload.Length];
        longPayload.CopyTo(writeLong, 32);
        SendAtapiDataOut(cr589, writeLong);

        SendAtapiPacket(cr589, ReadBufferCdb(0xFFE0, 64));
        byte[] readLong = ReadAtapiData(cr589, 64);
        Assert.Equal(longPayload.AsSpan(0, 32).ToArray(), readLong.AsSpan(0, 32).ToArray());
        Assert.Equal(new byte[32], readLong.AsSpan(32, 32).ToArray());

        SendAtapiPacket(cr589, WriteBufferCdb(0xFFE0, 32 + 16));
        SendAtapiDataOut(cr589, new byte[48]);
        SendAtapiPacket(cr589, WriteBufferCdb(0x10000, 32 + 16));
        SendAtapiDataOut(cr589, new byte[32 + 16]);
        SendAtapiPacket(cr589, ReadBufferCdb(0x10000, 16));
        Assert.Equal(new byte[16], ReadAtapiData(cr589, 16));

        SendAtapiPacket(cr589, WriteBufferCdb(0, 16));
        SendAtapiDataOut(cr589, new byte[16]);

        SendAtapiPacket(cr589, ReadBufferCdb(0, 0x3D0));
        byte[] identityRegion = ReadAtapiData(cr589, 0x3D0);
        Assert.Equal("MATSHITACD-ROM CR-589   GS0N", Encoding.ASCII.GetString(identityRegion, 0x3AB, 28));
    }

    [Fact]
    public void Read12_RejectsTransferLengthsBeyondTheAddressableBuffer()
    {
        using var source = new MultiTrackDisc();
        (_, M2Cr589 cr589) = CreateReadyDrive(source);

        SendAtapiPacket(cr589, Read12Cdb(0, 0xFFFFFF));

        AssertCheckCondition(cr589, 0x24);
    }

    [Fact]
    public void ReadCd_RejectsIllegalTrackModesAndFieldCombinations()
    {
        using var source = new MultiTrackDisc();

        (_, M2Cr589 wrongSectorType) = CreateReadyDrive(source);
        SendAtapiPacket(wrongSectorType, ReadCdCdb(0, 1, 0x10, expectedSectorType: 1));
        AssertCheckCondition(wrongSectorType, 0x64);

        (_, M2Cr589 mixedTracks) = CreateReadyDrive(source);
        SendAtapiPacket(mixedTracks, ReadCdCdb(1, 2, 0x10));
        AssertCheckCondition(mixedTracks, 0x64);

        (_, M2Cr589 illegalHeaderEcc) = CreateReadyDrive(source);
        SendAtapiPacket(illegalHeaderEcc, ReadCdCdb(0, 1, 0x28));
        AssertCheckCondition(illegalHeaderEcc, 0x24);

        (_, M2Cr589 illegalForm2Combo) = CreateReadyDrive(source);
        SendAtapiPacket(illegalForm2Combo, ReadCdCdb(4, 1, 0x30));
        AssertCheckCondition(illegalForm2Combo, 0x24);
    }

    [Fact]
    public void ReadCd_ReportsFieldTransferLengthsAndDataPerTrackType()
    {
        using var source = new MultiTrackDisc();

        (_, M2Cr589 mode1) = CreateReadyDrive(source);
        SendAtapiPacket(mode1, ReadCdCdb(0, 1, 0xB8));
        Assert.Equal(M2ScsiPhase.DataIn, mode1.Phase);
        byte[] mode1Data = ReadAtapiData(mode1, 2352);
        byte[] expectedMode1 = new byte[2352];
        expectedMode1[0] = 0x00;
        for (int i = 1; i < 11; i++)
        {
            expectedMode1[i] = 0xFF;
        }

        expectedMode1[11] = 0x00;
        expectedMode1[12] = 0x00;
        expectedMode1[13] = 0x02;
        expectedMode1[14] = 0x00;
        expectedMode1[15] = 0x01;
        for (int i = 0; i < 2048; i++)
        {
            expectedMode1[16 + i] = MultiTrackDisc.Mode1Byte(0, i);
        }

        Assert.Equal(expectedMode1, mode1Data);

        (_, M2Cr589 mode1User) = CreateReadyDrive(source);
        SendAtapiPacket(mode1User, ReadCdCdb(0, 1, 0x50));
        Assert.Equal(M2ScsiPhase.DataIn, mode1User.Phase);
        byte[] mode1UserData = ReadAtapiData(mode1User, 2048);
        for (int i = 0; i < 2048; i++)
        {
            Assert.Equal(MultiTrackDisc.Mode1Byte(0, i), mode1UserData[i]);
        }

        (_, M2Cr589 mode1SubheaderOnly) = CreateReadyDrive(source);
        SendAtapiPacket(mode1SubheaderOnly, ReadCdCdb(0, 1, 0x40));
        Assert.Equal(M2ScsiPhase.DataIn, mode1SubheaderOnly.Phase);
        Assert.Equal(0, mode1SubheaderOnly.TransferLength);
        Assert.NotEqual(0, mode1SubheaderOnly.Status & 0x40);

        (_, M2Cr589 form2) = CreateReadyDrive(source);
        SendAtapiPacket(form2, ReadCdCdb(4, 1, 0x10));
        Assert.Equal(M2ScsiPhase.DataIn, form2.Phase);
        byte[] form2Data = ReadAtapiData(form2, 2328);
        for (int i = 0; i < 2324; i++)
        {
            Assert.Equal(MultiTrackDisc.Form2Byte(4, i), form2Data[i]);
        }

        Assert.Equal(new byte[4], form2Data.AsSpan(2324, 4).ToArray());

        (_, M2Cr589 mode2Raw) = CreateReadyDrive(source);
        SendAtapiPacket(mode2Raw, ReadCdCdb(6, 1, 0xF8));
        Assert.Equal(M2ScsiPhase.DataIn, mode2Raw.Phase);
        Assert.Equal(MultiTrackDisc.RawSector(6), ReadAtapiData(mode2Raw, 2352));

        (_, M2Cr589 audio) = CreateReadyDrive(source);
        SendAtapiPacket(audio, ReadCdCdb(2, 1, 0x38));
        Assert.Equal(M2ScsiPhase.DataIn, audio.Phase);
        byte[] audioData = ReadAtapiData(audio, 2352);
        for (int i = 0; i < 2352; i++)
        {
            Assert.Equal(MultiTrackDisc.AudioByte(2, i), audioData[i]);
        }

        (_, M2Cr589 noFields) = CreateReadyDrive(source);
        SendAtapiPacket(noFields, ReadCdCdb(0, 1, 0x00));
        Assert.Equal(0, noFields.TransferLength);

        (_, M2Cr589 c2Only) = CreateReadyDrive(source);
        SendAtapiPacket(c2Only, ReadCdCdb(0, 1, 0x02));
        Assert.Equal(M2ScsiPhase.DataIn, c2Only.Phase);
        Assert.Equal(new byte[294], ReadAtapiData(c2Only, 294));
    }

    [Fact]
    public void ReadData_Uses512ByteSubblocksAfterModeSelectAndResetRestoresDefaults()
    {
        using var source = new MultiTrackDisc();
        (M2Scheduler scheduler, M2Cr589 cr589) = CreateReadyDrive(source);

        SendAtapiPacket(cr589, ModeSelect10Cdb(16));
        SendAtapiDataOut(cr589, ModeSelect512BlockDescriptor());
        SendAtapiPacket(cr589, ReadCapacityCdb());
        byte[] capacity = ReadAtapiData(cr589, 8);
        Assert.Equal(0x0200, (capacity[6] << 8) | capacity[7]);

        SendAtapiPacket(cr589, Read10Cdb(1, 5));
        Assert.Equal(M2ScsiPhase.DataIn, cr589.Phase);
        byte[] data = ReadAtapiData(cr589, 5 * 512);
        int[] sectorOffsets = [512, 1024, 1536];
        for (int chunk = 0; chunk < 5; chunk++)
        {
            int lba = chunk < 3 ? 0 : 1;
            int offset = chunk < 3 ? sectorOffsets[chunk] : (chunk - 3) * 512;
            for (int i = 0; i < 512; i++)
            {
                Assert.Equal(MultiTrackDisc.Mode1Byte(lba, offset + i), data[(chunk * 512) + i]);
            }
        }

        cr589.Reset();
        scheduler.Advance(M2Timing.FromMilliseconds(10));
        SendAtapiPacket(cr589, ReadCapacityCdb());
        byte[] defaultCapacity = ReadAtapiData(cr589, 8);
        Assert.Equal(0x0800, (defaultCapacity[6] << 8) | defaultCapacity[7]);
    }

    private static (M2Scheduler Scheduler, M2Cr589 Drive) CreateReadyDrive(ITrackedDiscSource source)
    {
        var scheduler = new M2Scheduler();
        var cr589 = new M2Cr589(scheduler, source);
        scheduler.Advance(M2Timing.FromMilliseconds(10));
        return (scheduler, cr589);
    }

    private static byte[] InquiryCdb()
    {
        return new byte[] { 0x12, 0, 0, 0, InquiryCdbLength, 0, 0, 0, 0, 0, 0, 0 };
    }

    private static byte[] ReadCapacityCdb()
    {
        return new byte[] { 0x25, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
    }

    private static byte[] Read10Cdb(uint lba, ushort blocks)
    {
        byte[] cdb = new byte[12];
        cdb[0] = 0x28;
        cdb[2] = (byte)(lba >> 24);
        cdb[3] = (byte)(lba >> 16);
        cdb[4] = (byte)(lba >> 8);
        cdb[5] = (byte)lba;
        cdb[7] = (byte)(blocks >> 8);
        cdb[8] = (byte)blocks;
        return cdb;
    }

    private static byte[] Read12Cdb(uint lba, uint blocks)
    {
        byte[] cdb = new byte[12];
        cdb[0] = 0xA8;
        cdb[2] = (byte)(lba >> 24);
        cdb[3] = (byte)(lba >> 16);
        cdb[4] = (byte)(lba >> 8);
        cdb[5] = (byte)lba;
        cdb[7] = (byte)(blocks >> 16);
        cdb[8] = (byte)(blocks >> 8);
        cdb[9] = (byte)blocks;
        return cdb;
    }

    private static byte[] ReadCdCdb(uint lba, uint blocks, byte readFlags, int expectedSectorType = 0)
    {
        byte[] cdb = new byte[12];
        cdb[0] = 0xBE;
        cdb[1] = (byte)((expectedSectorType & 0x07) << 2);
        cdb[2] = (byte)(lba >> 24);
        cdb[3] = (byte)(lba >> 16);
        cdb[4] = (byte)(lba >> 8);
        cdb[5] = (byte)lba;
        cdb[6] = (byte)(blocks >> 16);
        cdb[7] = (byte)(blocks >> 8);
        cdb[8] = (byte)blocks;
        cdb[9] = readFlags;
        return cdb;
    }

    private static byte[] RequestSenseCdb()
    {
        return new byte[] { 0x03, 0, 0, 0, 18, 0, 0, 0, 0, 0, 0, 0 };
    }

    private static byte[] ReadBufferCdb(int offset, int length)
    {
        byte[] cdb = new byte[12];
        cdb[0] = 0x3C;
        cdb[3] = (byte)(offset >> 16);
        cdb[4] = (byte)(offset >> 8);
        cdb[5] = (byte)offset;
        cdb[6] = (byte)(length >> 16);
        cdb[7] = (byte)(length >> 8);
        cdb[8] = (byte)length;
        return cdb;
    }

    private static byte[] WriteBufferCdb(int offset, int length)
    {
        byte[] cdb = ReadBufferCdb(offset, length);
        cdb[0] = 0x3B;
        return cdb;
    }

    private static byte[] ModeSelect10Cdb(ushort length)
    {
        byte[] cdb = new byte[12];
        cdb[0] = 0x55;
        cdb[1] = 0x10;
        cdb[7] = (byte)(length >> 8);
        cdb[8] = (byte)length;
        return cdb;
    }

    private static byte[] ModeSelect512BlockDescriptor()
    {
        return new byte[]
        {
            0x00, 0x0E, 0x00, 0x00, 0x00, 0x00, 0x00, 0x08,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00,
        };
    }

    private static void AssertCheckCondition(M2Cr589 cr589, byte expectedAsc)
    {
        Assert.Equal(M2ScsiPhase.Status, cr589.Phase);
        Assert.Equal(0, cr589.TransferLength);
        Assert.Equal(5, cr589.SenseKey);
        SendAtapiPacket(cr589, RequestSenseCdb());
        byte[] sense = ReadAtapiData(cr589, 18);
        Assert.Equal(0x70, sense[0]);
        Assert.Equal(5, sense[2] & 0x0F);
        Assert.Equal(expectedAsc, sense[12]);
        Assert.Equal(0, sense[13]);
    }

    private static void SendAtapiPacket(M2Cr589 cr589, byte[] command)
    {
        cr589.WriteByte(14, 0xA0);
        SendAtapiDataOut(cr589, command);
    }

    private static void SendAtapiDataOut(M2Cr589 cr589, byte[] data)
    {
        for (int i = 0; i < data.Length; i += 2)
        {
            cr589.WriteUInt16(0, (ushort)((data[i] << 8) | data[i + 1]));
        }
    }

    private static byte[] ReadAtapiData(M2Cr589 cr589, int length)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < length; i += 2)
        {
            ushort word = cr589.ReadUInt16(0);
            data[i] = (byte)(word >> 8);
            if (i + 1 < length)
            {
                data[i + 1] = (byte)word;
            }
        }

        return data;
    }

    private sealed class MultiTrackDisc : ITrackedDiscSource
    {
        private readonly DiscTrack[] _tracks =
        [
            new DiscTrack(1, DiscTrackKind.Data, 0, 2, 2048),
            new DiscTrack(2, DiscTrackKind.Audio, 2, 2, 2352),
            new DiscTrack(3, DiscTrackKind.Data, 4, 2, 2324),
            new DiscTrack(4, DiscTrackKind.Data, 6, 2, 2352, 24),
        ];

        public IReadOnlyList<DiscTrack> Tracks => _tracks;

        public int TotalSectorCount => 8;

        public int SectorCount => 8;

        public int SectorSize => 2048;

        public static byte Mode1Byte(int lba, int offset)
        {
            return (byte)(((lba * 37) + offset + 1) & 0xFF);
        }

        public static byte AudioByte(int lba, int offset)
        {
            return (byte)(((lba * 13) + offset + 3) & 0xFF);
        }

        public static byte Form2Byte(int lba, int offset)
        {
            return (byte)(((lba * 53) + offset + 11) & 0xFF);
        }

        public static byte[] RawSector(int lba)
        {
            byte[] raw = new byte[2352];
            raw[0] = 0x00;
            for (int i = 1; i < 11; i++)
            {
                raw[i] = 0xFF;
            }

            raw[11] = 0x00;
            raw[12] = 0x31;
            raw[13] = (byte)lba;
            raw[14] = 0x44;
            raw[15] = 0x02;
            raw[16] = 0x55;
            raw[17] = 0x66;
            raw[18] = 0x00;
            raw[19] = 0x88;
            raw[20] = 0x99;
            raw[21] = 0xAA;
            raw[22] = 0xBB;
            raw[23] = 0xCC;
            for (int i = 24; i < 2072; i++)
            {
                raw[i] = (byte)(((lba * 37) + (i - 24) + 5) & 0xFF);
            }

            for (int i = 2072; i < 2352; i++)
            {
                raw[i] = (byte)(((lba * 11) + (i - 2072) + 0x80) & 0xFF);
            }

            return raw;
        }

        public void ReadSector(int lba, Span<byte> destination)
        {
            int track = TrackFor(lba);
            int count = Math.Min(destination.Length, 2048);
            for (int i = 0; i < count; i++)
            {
                destination[i] = track switch
                {
                    1 => Mode1Byte(lba, i),
                    3 => Form2Byte(lba, i),
                    _ => RawSector(lba)[24 + i],
                };
            }
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            int track = TrackFor(lba);
            if (track == 2)
            {
                int count = Math.Min(destination.Length, 2352);
                for (int i = 0; i < count; i++)
                {
                    destination[i] = AudioByte(lba, i);
                }

                return count;
            }

            if (track == 3)
            {
                int count = Math.Min(destination.Length, 2324);
                for (int i = 0; i < count; i++)
                {
                    destination[i] = Form2Byte(lba, i);
                }

                return count;
            }

            if (track == 4)
            {
                byte[] raw = RawSector(lba);
                int count = Math.Min(destination.Length, raw.Length);
                raw.AsSpan(0, count).CopyTo(destination);
                return count;
            }

            int mode1Count = Math.Min(destination.Length, 2048);
            for (int i = 0; i < mode1Count; i++)
            {
                destination[i] = Mode1Byte(lba, i);
            }

            return mode1Count;
        }

        public void Dispose()
        {
        }

        private int TrackFor(int lba)
        {
            for (int i = 0; i < _tracks.Length; i++)
            {
                if (_tracks[i].Contains(lba))
                {
                    return _tracks[i].Number;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(lba));
        }
    }
}
