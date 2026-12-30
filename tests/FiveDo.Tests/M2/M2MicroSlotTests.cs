using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2MicroSlotTests
{
    private const uint MicroRws = 0x290;
    private const uint MicroStatus = 0x2A0;

    [Fact]
    public void MicroSlot_ReportsStatusClockResetAndArcadeStub()
    {
        var bus = new M2Bus();
        var scheduler = new M2Scheduler();
        var cde = new M2Cde(scheduler, bus, M2Cde.HomeSystemConfig);

        Assert.Equal(0x08u, cde.ReadUInt32(MicroStatus));
        cde.WriteUInt32(MicroStatus, 0x03);
        Assert.Equal(0x0Bu, cde.ReadUInt32(MicroStatus));
        cde.WriteUInt32(MicroStatus, 0x04 | 0x01);
        Assert.Equal(0x09u, cde.ReadUInt32(MicroStatus));
        cde.WriteUInt32(MicroStatus, 0x00);
        Assert.Equal(0x08u, cde.ReadUInt32(MicroStatus));

        SendMicroCommand(cde, 0x000); // OUTSYNCH
        SendMicroCommand(cde, 0x340); // OUTSELECT slot 0
        SendMicroCommand(cde, 0x380); // OUTIDENTIFY
        Assert.Equal(0x08u, cde.ReadUInt32(MicroStatus) & 0x08u);
        Assert.Equal(0u, cde.ReadUInt32(MicroRws));

        var arcade = new M2Cde(scheduler, bus, M2Cde.ArcadeSystemConfig, null, false, false);
        Assert.Equal(0x20u, arcade.ReadUInt32(MicroStatus));
        arcade.WriteUInt32(MicroStatus, 0x03);
        arcade.WriteUInt32(0x290, 0);
        arcade.WriteUInt32(0x294, 0);
        arcade.WriteUInt32(0x298, 0);
        arcade.WriteUInt32(0x29C, 0);
        Assert.Equal(0x20u, arcade.ReadUInt32(MicroStatus));
    }

    [Fact]
    public void MicroSlot_ReadsStorageCardThroughDipirProtocol()
    {
        byte[] image = CreateCardImage(0x100);
        var cde = CreateHomeCde(image, cardId: 0x05);

        // Dipir ResetMicrocard + ProbeSlot with the hard-reset path.
        cde.WriteUInt32(MicroStatus, 0x04);
        cde.WriteUInt32(MicroStatus, 0x00);
        SendMicroCommand(cde, 0x000);
        SendMicroCommand(cde, 0x340);
        SendMicroCommand(cde, 0x304);
        cde.WriteUInt32(MicroStatus, 0x04);
        cde.WriteUInt32(MicroStatus, 0x00);
        SendMicroCommand(cde, 0x000);
        SendMicroCommand(cde, 0x340);
        SendMicroCommand(cde, 0x380);
        uint status = cde.ReadUInt32(MicroStatus);
        Assert.Equal(0u, status & 0x08u);
        Assert.NotEqual(0u, status & 0x10u);
        Assert.Equal(0x05, ReadMicroByte(cde, expectFull: true));
        SendMicroCommand(cde, 0x3A0);
        Assert.Equal(0x01, ReadMicroByte(cde, expectFull: true));
        Assert.Equal(0u, cde.ReadUInt32(MicroStatus) & 0x10u);

        byte[] header = ReadCard(cde, downloadable: false, offset: 0, length: 16);
        Assert.Equal(image[..16], header);
        byte[] tail = ReadCard(cde, downloadable: false, offset: 0x20, length: 8);
        Assert.Equal(image[0x20..0x28], tail);

        SendMicroCommand(cde, 0x000);
        SendMicroCommand(cde, 0x344); // slot 1 is empty
        SendMicroCommand(cde, 0x380);
        Assert.NotEqual(0u, cde.ReadUInt32(MicroStatus) & 0x08u);
        Assert.Equal(0u, cde.ReadUInt32(MicroRws));
    }

    [Fact]
    public void MicroSlot_ReadsDownloadableCardAndStorageReadWriteStream()
    {
        byte[] image = CreateCardImage(0x100);
        var downloadable = CreateHomeCde(image, cardId: 0x80);
        byte[] downloaded = ReadCard(downloadable, downloadable: true, offset: 0x10, length: 12);
        Assert.Equal(image[0x10..0x1C], downloaded);

        byte[] storageImage = CreateCardImage(0x100);
        var storage = CreateHomeCde(storageImage, cardId: 0x00);
        SendMicroCommand(storage, 0x000);
        SendMicroCommand(storage, 0x340);
        Assert.Equal(0u, storage.ReadUInt32(MicroStatus) & 0x08u);
        WriteStorageCard(storage, address: 0x20, data: [0xDE, 0xAD, 0xBE, 0xEF]);
        Assert.Equal(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, storage.MicroSlot.CardImage.Slice(0x20, 4).ToArray());
        Assert.Equal(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, ReadStorageCard(storage, address: 0x20, length: 4));
        Assert.Equal(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, ReadCard(storage, downloadable: false, offset: 0x20, length: 4));

        byte[] pastEnd = ReadStorageCard(storage, address: 0xFE, length: 4);
        Assert.Equal(new byte[] { storageImage[0xFE], storageImage[0xFF], 0x00, 0x00 }, pastEnd);
    }

    [Fact]
    public void MicroSlot_StateRoundTripsQueuedResponseAndCardWrites()
    {
        byte[] image = CreateCardImage(0x100);
        var cde1 = CreateHomeCde(image, cardId: 0x05);
        cde1.WriteUInt32(MicroStatus, 0x01);
        SendMicroCommand(cde1, 0x000);
        SendMicroCommand(cde1, 0x340);
        WriteStorageCard(cde1, address: 0x40, data: [0x11, 0x22, 0x33, 0x44]);
        SendStorageReadCommand(cde1, address: 0x40, length: 4);
        Assert.NotEqual(0u, cde1.ReadUInt32(MicroStatus) & 0x20u);
        Assert.Equal(0x11, (byte)cde1.ReadUInt32(MicroRws));

        var writer = new StateWriter();
        cde1.Save(writer);
        var cde2 = new M2Cde(new M2Scheduler(), new M2Bus(), M2Cde.HomeSystemConfig);
        cde2.Load(new StateReader(writer.ToArray()));
        Assert.Equal(0x31u, cde2.ReadUInt32(MicroStatus));
        Assert.Equal(0x22, (byte)cde2.ReadUInt32(MicroRws));
        Assert.Equal(0x33, ReadMicroByte(cde2, expectFull: true));
        Assert.Equal(0x44, ReadMicroByte(cde2, expectFull: true));
        Assert.Equal(cde1.MicroSlot.CardImage.ToArray(), cde2.MicroSlot.CardImage.ToArray());
        Assert.Equal(0u, cde2.ReadUInt32(MicroStatus) & 0x20u);
    }

    [Fact]
    public void Machine_HomeMicroSlotCardRoundTripsWithMachineState()
    {
        byte[] image = CreateCardImage(0x100);
        var config = M2BoardConfig.CreateHomeFz35s();
        var original = new M2Machine(config, new byte[0x200], microCardImage: image);
        Assert.True(original.Cde.MicroSlot.HasCard);
        SetHomeStatus(original, 0x02);
        original.Cde.WriteUInt32(0x290, 0x00); // synch
        original.Cde.WriteUInt32(0x29C, 0x40); // select slot 0
        original.Cde.WriteUInt32(0x29C, 0x80); // identify
        _ = original.Cde.ReadUInt32(MicroRws);
        original.Cde.WriteUInt32(0x29C, 0xA0); // read/clear attention
        _ = original.Cde.ReadUInt32(MicroRws);

        var writer = new StateWriter();
        original.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        Assert.False(restored.Cde.MicroSlot.HasCard);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.True(restored.Cde.MicroSlot.HasCard);
        Assert.Equal(image, restored.Cde.MicroSlot.CardImage.ToArray());
        Assert.Equal(0x02u, restored.Cde.ReadUInt32(MicroStatus));
    }

    private static M2Cde CreateHomeCde(byte[] image, byte cardId)
    {
        return new M2Cde(
            new M2Scheduler(),
            new M2Bus(),
            M2Cde.HomeSystemConfig,
            null,
            true,
            true,
            image,
            cardId);
    }

    private static void SetHomeStatus(M2Machine machine, uint value)
    {
        machine.Cde.WriteUInt32(MicroStatus, value);
    }

    private static byte[] CreateCardImage(int length)
    {
        byte[] image = new byte[length];
        for (int i = 0; i < image.Length; i++)
        {
            image[i] = (byte)((i * 7) + 3);
        }

        image[0] = 0x4D;
        image[1] = 0x61;
        image[2] = 0x72;
        image[3] = 0x6B;
        return image;
    }

    private static void SendMicroCommand(M2Cde cde, ushort value)
    {
        int registerIndex = (value >> 8) & 0x03;
        uint offset = 0x290u + (uint)(registerIndex * 4);
        cde.WriteUInt32(offset, (byte)(value & 0xFF));
        Assert.Equal(0u, cde.ReadUInt32(MicroStatus) & 0x40u);
    }

    private static byte ReadMicroByte(M2Cde cde, bool expectFull)
    {
        if (expectFull)
        {
            Assert.NotEqual(0u, cde.ReadUInt32(MicroStatus) & 0x20u);
        }

        return (byte)cde.ReadUInt32(MicroRws);
    }

    private static byte[] ReadCard(M2Cde cde, bool downloadable, uint offset, int length)
    {
        SendMicroCommand(cde, 0x000);
        SendMicroCommand(cde, 0x340);
        SendMicroCommand(cde, 0x380);
        Assert.Equal(0u, cde.ReadUInt32(MicroStatus) & 0x08u);
        _ = ReadMicroByte(cde, expectFull: true);
        SendMicroCommand(cde, downloadable ? (ushort)0x390 : (ushort)0x201);
        SendCardRange(cde, offset, length);
        byte[] result = new byte[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = ReadMicroByte(cde, expectFull: true);
        }

        Assert.Equal(0u, cde.ReadUInt32(MicroStatus) & 0x20u);
        return result;
    }

    private static void WriteStorageCard(M2Cde cde, uint address, byte[] data)
    {
        Assert.Equal(0u, cde.ReadUInt32(MicroStatus) & 0x08u);
        SendMicroCommand(cde, 0x280); // SCC_WRITE
        SendCardRange(cde, address, data.Length);
        foreach (byte value in data)
        {
            SendMicroCommand(cde, (ushort)(0x200 | value));
        }
    }

    private static byte[] ReadStorageCard(M2Cde cde, uint address, int length)
    {
        SendStorageReadCommand(cde, address, length);
        byte[] result = new byte[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = ReadMicroByte(cde, expectFull: true);
        }

        return result;
    }

    private static void SendStorageReadCommand(M2Cde cde, uint address, int length)
    {
        SendMicroCommand(cde, 0x200); // SCC_READ
        SendCardRange(cde, address, length);
    }

    private static void SendCardRange(M2Cde cde, uint address, int length)
    {
        SendMicroCommand(cde, (ushort)(0x200 | ((address >> 16) & 0xFF)));
        SendMicroCommand(cde, (ushort)(0x200 | ((address >> 8) & 0xFF)));
        SendMicroCommand(cde, (ushort)(0x200 | (address & 0xFF)));
        int lengthMinusOne = length - 1;
        SendMicroCommand(cde, (ushort)(0x200 | ((lengthMinusOne >> 8) & 0xFF)));
        SendMicroCommand(cde, (ushort)(0x200 | (lengthMinusOne & 0xFF)));
    }
}
