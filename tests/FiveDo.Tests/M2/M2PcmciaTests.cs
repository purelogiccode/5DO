using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2PcmciaTests
{
    private const uint DevDetect = 0x200;
    private const uint DevState = 0x210;
    private const uint Dev5Conf = 0x20C;
    private const uint Dev6Conf = 0x214;
    private const uint Dev6VisaConf = 0x21C;
    private const uint Dev7Conf = 0x22C;
    private const uint Dev7VisaConf = 0x230;

    [Fact]
    public void Pcmcia_DetectsCardsAndMapsCommonAttributeMemory()
    {
        byte[] common = [0x11, 0x22, 0x33, 0x44];
        byte[] attribute = [0xAA, 0xBB, 0xCC, 0xDD];
        var card = new M2PcmciaCard(common, attribute);
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200], pcmciaSlot6Card: card);

        Assert.Equal(0x100u, machine.Cde.ReadUInt32(DevDetect));
        Assert.Equal(0u, machine.Cde.ReadUInt32(DevState));
        Assert.Equal(0x1122_3344u, machine.BusCpu1.ReadUInt32(0x3800_0000));
        machine.BusCpu1.WriteByte(0x3800_0003, 0x99);
        Assert.Equal(new byte[] { 0x11, 0x22, 0x33, 0x99 }, card.CommonMemory.ToArray());

        machine.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfAttrSpace);
        Assert.Equal(0x01u, machine.Cde.ReadUInt32(Dev6Conf));
        Assert.Equal(0xAABB_CCDDu, machine.BusCpu1.ReadUInt32(0x3800_0000));
        machine.BusCpu1.WriteByte(0x3800_0000, 0x55);
        Assert.Equal(new byte[] { 0x55, 0xBB, 0xCC, 0xDD }, card.AttributeMemory.ToArray());

        machine.Cde.WriteUInt32(0x400 + Dev6Conf, M2Pcmcia.DeviceConfAttrSpace);
        Assert.Equal(0u, machine.Cde.ReadUInt32(Dev6Conf));
        Assert.Equal(0x11, machine.BusCpu1.ReadByte(0x3800_0000));

        machine.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfIoConf);
        machine.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfVisaDownload);
        Assert.Equal(0x44u, machine.Cde.ReadUInt32(Dev6Conf));
        machine.Cde.WriteUInt32(0x400 + Dev6Conf, M2Pcmcia.DeviceConfVisaDownload);
        machine.Cde.WriteUInt32(0x400 + Dev6Conf, M2Pcmcia.DeviceConfIoConf);
        Assert.Equal(0u, machine.Cde.ReadUInt32(Dev6Conf));

        Assert.Equal(0u, machine.BusCpu1.ReadByte(0x3800_1000));
        machine.BusCpu1.WriteByte(0x3800_1000, 0x7F);
        Assert.Equal(0u, machine.BusCpu1.ReadByte(0x3800_1000));
    }

    [Fact]
    public void Pcmcia_Slot5WriteProtectAndArcadeStaysCardless()
    {
        var card = new M2PcmciaCard(commonMemory: [0xAB, 0xCD, 0xEF], writeProtected: true);
        var home = new M2Machine(
            M2BoardConfig.CreateHomeFz35s(),
            new byte[0x200],
            pcmciaSlot5Card: card);
        Assert.Equal(0x80u, home.Cde.ReadUInt32(DevDetect));
        Assert.Equal(0x01u, home.Cde.ReadUInt32(DevState));
        Assert.Equal(0xAB, home.BusCpu1.ReadByte(0x3400_0000));
        home.BusCpu1.WriteByte(0x3400_0000, 0x00);
        Assert.Equal(new byte[] { 0xAB, 0xCD, 0xEF }, card.CommonMemory.ToArray());
        Assert.Equal(0xAB, home.BusCpu1.ReadByte(0x3400_0000));

        home.Cde.WriteUInt32(Dev5Conf, M2Pcmcia.DeviceConfAttrSpace);
        Assert.Equal(0x01u, home.Cde.ReadUInt32(Dev5Conf));
        Assert.Equal(0u, home.BusCpu1.ReadByte(0x3400_0000));

        var arcade = new M2Machine(
            M2BoardConfig.CreatePolystar(),
            new byte[0x200],
            pcmciaSlot5Card: card);
        Assert.Equal(0u, arcade.Cde.ReadUInt32(DevDetect));
        Assert.Equal(0u, arcade.BusCpu1.ReadByte(0x3400_0000));
        Assert.Equal(0u, arcade.Cde.Pcmcia.ReadMemory(5, 0));
    }

    [Fact]
    public void Pcmcia_VisaDownloadSequenceReturnsLittleEndianRomWords()
    {
        byte[] visaRom =
        [
            0x00, 0x00, 0x00, 0x04,
            0x4A, 0x55, 0x44, 0x45,
            0x01, 0x02, 0x03, 0x04,
        ];
        var card = new M2PcmciaCard(visaRom: visaRom);
        var machine = new M2Machine(
            M2BoardConfig.CreateHomeFz35s(),
            new byte[0x200],
            pcmciaSlot6Card: card);

        ResetVisa(machine, Dev6Conf, 0x20);
        Assert.Equal(0x0400_0000u, NextVisaWord(machine, Dev6Conf, 0x20));
        Assert.Equal(0x4544_554Au, NextVisaWord(machine, Dev6Conf, 0x20));
        Assert.Equal(0x0403_0201u, NextVisaWord(machine, Dev6Conf, 0x20));
        Assert.Equal(0u, NextVisaWord(machine, Dev6Conf, 0x20));

        ResetVisa(machine, Dev6Conf, 0x20);
        Assert.Equal(0x0400_0000u, NextVisaWord(machine, Dev6Conf, 0x20));
    }

    [Fact]
    public void Pcmcia_SetupCycleSlot7ConfAndResetPreserveCardMemory()
    {
        var card = new M2PcmciaCard(commonMemory: [0x5A, 0xA5], attributeMemory: [0x3C]);
        var machine = new M2Machine(
            M2BoardConfig.CreateHomeFz35s(),
            new byte[0x200],
            pcmciaSlot6Card: card);

        machine.Cde.WriteUInt32(0x268, 0x0000_0011);
        machine.Cde.WriteUInt32(0x26C, 0x0000_2233);
        machine.Cde.WriteUInt32(0x270, 0x0000_4455);
        machine.Cde.WriteUInt32(0x274, 0x0000_6677);
        // MAME 0.289 write-only BIO/device setup and cycle-time registers read as 0.
        Assert.Equal(0u, machine.Cde.ReadUInt32(0x268));
        Assert.Equal(0u, machine.Cde.ReadUInt32(0x26C));
        Assert.Equal(0u, machine.Cde.ReadUInt32(0x270));
        Assert.Equal(0u, machine.Cde.ReadUInt32(0x274));

        machine.Cde.WriteUInt32(0x400 + 0x268, 0x0000_0001);
        Assert.Equal(0u, machine.Cde.ReadUInt32(0x268));
        Assert.Equal(0u, machine.Cde.ReadUInt32(0x26C));

        machine.Cde.WriteUInt32(Dev7Conf, M2Pcmcia.DeviceConfIoIs16);
        Assert.Equal(0x08u, machine.Cde.ReadUInt32(Dev7Conf));
        Assert.Equal(0u, machine.Cde.ReadUInt32(Dev7VisaConf));

        machine.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfAttrSpace);
        machine.BusCpu1.WriteByte(0x3800_0000, 0x99);
        machine.Cde.Reset();

        Assert.Equal(0u, machine.Cde.ReadUInt32(0x268));
        Assert.Equal(0u, machine.Cde.ReadUInt32(Dev6Conf));
        Assert.Equal(0u, machine.Cde.ReadUInt32(Dev7Conf));
        Assert.Equal(0x100u, machine.Cde.ReadUInt32(DevDetect));
        Assert.Equal(0x5A, machine.BusCpu1.ReadByte(0x3800_0000));
        machine.BusCpu1.WriteByte(0x3800_0000, 0x77);
        machine.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfAttrSpace);
        Assert.Equal(0x99, machine.BusCpu1.ReadByte(0x3800_0000));
    }

    [Fact]
    public void Pcmcia_DmaWritesCardMemoryAndHonorsFixedIoAddress()
    {
        var card = new M2PcmciaCard(commonMemory: new byte[0x20]);
        var machine = new M2Machine(
            M2BoardConfig.CreateHomeFz35s(),
            new byte[0x200],
            pcmciaSlot6Card: card);
        machine.Ram.WriteUInt32(0x100, 0x1122_3344);
        machine.Ram.WriteUInt32(0x104, 0x5566_7788);

        machine.Cde.WriteUInt32(0x270, 0x800);
        machine.Cde.WriteUInt32(0x1004, 0x3800_0000);
        machine.Cde.WriteUInt32(0x1008, 0x4000_0100);
        machine.Cde.WriteUInt32(0x100C, 8);
        machine.Cde.WriteUInt32(0x1000, 0x480);
        Assert.Equal(0x1122_3344u, machine.BusCpu1.ReadUInt32(0x3800_0000));
        Assert.Equal(0x5566_7788u, machine.BusCpu1.ReadUInt32(0x3800_0004));
        machine.Scheduler.Advance(2);
        Assert.NotEqual(0u, machine.Cde.InterruptStatus & 0x80u);

        machine.Cde.WriteUInt32(0x270, 0x2000);
        machine.Cde.WriteUInt32(0x1024, 0x3800_0010);
        machine.Cde.WriteUInt32(0x1028, 0x4000_0100);
        machine.Cde.WriteUInt32(0x102C, 4);
        machine.Cde.WriteUInt32(0x1020, 0x480);
        Assert.Equal(0x44, machine.BusCpu1.ReadByte(0x3800_0010));
        Assert.Equal(0x00, machine.BusCpu1.ReadByte(0x3800_0014));
        machine.Scheduler.Advance(2);
        Assert.NotEqual(0u, machine.Cde.InterruptStatus & 0x100u);
    }

    [Fact]
    public void Pcmcia_DmaChainStateRoundTripsPendingWrite()
    {
        var card = new M2PcmciaCard(commonMemory: new byte[0x20]);
        var config = M2BoardConfig.CreateHomeFz35s();
        var original = new M2Machine(
            config,
            new byte[0x200],
            pcmciaSlot6Card: card);
        original.Ram.WriteUInt32(0x100, 0xAABB_CCDD);
        original.Ram.WriteUInt32(0x120, 0x1122_3344);
        original.Cde.WriteUInt32(0x1004, 0x3800_0000);
        original.Cde.WriteUInt32(0x1008, 0x4000_0100);
        original.Cde.WriteUInt32(0x100C, 4);
        original.Cde.WriteUInt32(0x1014, 0x3800_0010);
        original.Cde.WriteUInt32(0x1018, 0x4000_0120);
        original.Cde.WriteUInt32(0x101C, 4);
        original.Cde.WriteUInt32(0x1000, 0x4C0);
        Assert.Equal(0xAA, original.BusCpu1.ReadByte(0x3800_0000));
        Assert.Equal(0x00, original.BusCpu1.ReadByte(0x3800_0010));

        var writer = new StateWriter();
        original.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        restored.Scheduler.Advance(2);
        Assert.Equal(0x11, restored.BusCpu1.ReadByte(0x3800_0010));
        Assert.Equal(0x22, restored.BusCpu1.ReadByte(0x3800_0011));
        Assert.Equal(0x33, restored.BusCpu1.ReadByte(0x3800_0012));
        Assert.Equal(0x44, restored.BusCpu1.ReadByte(0x3800_0013));
        Assert.Equal(8ul, restored.Cde.DmaTransferCount);
        Assert.NotEqual(0u, restored.Cde.InterruptStatus & 0x80u);
    }

    [Fact]
    public void Pcmcia_MachineStateRoundTripsCardsConfigAndVisaState()
    {
        var slot5 = new M2PcmciaCard(commonMemory: [0x10, 0x20], writeProtected: true);
        byte[] visaRom = [0x00, 0x00, 0x00, 0x04, 0x4A, 0x55, 0x44, 0x45];
        var slot6 = new M2PcmciaCard(
            commonMemory: [0x01, 0x02, 0x03, 0x04],
            attributeMemory: [0x30, 0x40, 0x50, 0x60],
            visaRom: visaRom);
        var config = M2BoardConfig.CreateHomeFz35s();
        var original = new M2Machine(
            config,
            new byte[0x200],
            pcmciaSlot5Card: slot5,
            pcmciaSlot6Card: slot6);

        original.BusCpu1.WriteByte(0x3800_0001, 0xEE);
        original.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfAttrSpace);
        original.Cde.WriteUInt32(Dev6Conf, M2Pcmcia.DeviceConfIoConf);
        original.BusCpu1.WriteByte(0x3800_0000, 0x77);
        ResetVisa(original, Dev6Conf, 0x20);
        uint routeWord = NextVisaWord(original, Dev6Conf, 0x20);
        Assert.Equal(0x0400_0000u, routeWord);
        original.BusCpu1.WriteByte(0x3400_0000, 0x00);

        var writer = new StateWriter();
        original.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(0x180u, restored.Cde.ReadUInt32(DevDetect));
        Assert.Equal(0x01u, restored.Cde.ReadUInt32(DevState));
        Assert.Equal(0x45u, restored.Cde.ReadUInt32(Dev6Conf));
        Assert.Equal(routeWord, restored.Cde.ReadUInt32(Dev6VisaConf));
        Assert.Equal(0x10, restored.BusCpu1.ReadByte(0x3400_0000));
        restored.BusCpu1.WriteByte(0x3400_0000, 0x99);
        Assert.Equal(0x10, restored.BusCpu1.ReadByte(0x3400_0000));
        Assert.Equal(0x77, restored.BusCpu1.ReadByte(0x3800_0000));
        restored.Cde.WriteUInt32(0x400 + Dev6Conf, M2Pcmcia.DeviceConfAttrSpace);
        Assert.Equal(0x01, restored.Cde.Pcmcia.ReadMemory(6, 0));
        Assert.Equal(0xEE, restored.Cde.Pcmcia.ReadMemory(6, 1));
    }

    private static void ResetVisa(M2Machine machine, uint confReg, uint visaDipBit)
    {
        machine.Cde.WriteUInt32(0x400 + confReg, M2Pcmcia.DeviceConfAttrSpace);
        machine.Cde.WriteUInt32(0x400 + confReg, M2Pcmcia.DeviceConfVisaDownload);
        machine.Cde.WriteUInt32(confReg, M2Pcmcia.DeviceConfVisaDownload);
        Assert.Equal(0u, machine.Cde.ReadUInt32(DevState) & visaDipBit);
    }

    private static uint NextVisaWord(M2Machine machine, uint confReg, uint visaDipBit)
    {
        machine.Cde.WriteUInt32(confReg, M2Pcmcia.DeviceConfAttrSpace);
        machine.Cde.WriteUInt32(0x400 + confReg, M2Pcmcia.DeviceConfVisaDownload);
        machine.Cde.WriteUInt32(confReg, M2Pcmcia.DeviceConfVisaDownload);
        Assert.Equal(0u, machine.Cde.ReadUInt32(DevState) & visaDipBit);
        return machine.Cde.ReadUInt32(Dev6VisaConf);
    }
}
