using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2DsppTests
{
    private const uint ControlGwillling = 1;
    private const uint IntTimer = 0x0000_0100;
    private const uint ChannelControlSetCurrent = 0x8000_0000;
    private const uint ShadowSetNextValid = 0x0001_0000;
    private const uint ShadowSetForever = 0x0002_0000;
    private const uint DmaNextValid = 0x0001;
    private const uint DmaGoForever = 0x0002;

    [Fact]
    public void Dspp_BulldogCoreExecutesArithmeticAndMemoryMoves()
    {
        var dspp = new M2Dspp();
        dspp.WriteHostWord(0x181C, ControlGwillling);
        WriteProgram(
            dspp,
            EncodeArithmetic(1, 1, 0, 0, 0),
            0xC123, // TRA #0x123
            EncodeSpecial(6, 0x10),
            0xC010, // MOVE [0x10], #0x10
            EncodeSpecial(6, 0x11),
            0xC003, // MOVE [0x11], #0x03
            EncodeArithmetic(2, 1, 1, 2, 0),
            0x8810, // [0x10]! (writeback)
            0x8011, // [0x11]
            EncodeSpecial(6, 0x20),
            0xC042, // MOVE [0x20], #0x42
            EncodeSpecial(4, 1),
            0xC077, // MOVEREG R1, #0x77
            EncodeSpecial(6, 0x30),
            0xC040, // MOVE [0x30], #0x40 (pointer)
            EncodeSpecial(7, 0x30),
            0xC055); // MOVEI [0x30], #0x55

        dspp.RunCycles(2);
        Assert.Equal(0x1230u, dspp.Acc);
        Assert.Equal((ushort)2, dspp.Pc);

        dspp.RunCycles(4);
        Assert.Equal(0x10, ReadData(dspp, 0x10));
        Assert.Equal(0x03, ReadData(dspp, 0x11));
        Assert.Equal((ushort)6, dspp.Pc);

        dspp.RunCycles(3);
        Assert.Equal(0x0130u, dspp.Acc);
        Assert.Equal(0x13, ReadData(dspp, 0x10));
        Assert.Equal((ushort)9, dspp.Pc);

        dspp.RunCycles(4);
        Assert.Equal(0x42, ReadData(dspp, 0x20));
        Assert.Equal(0x77, ReadData(dspp, 1));
        Assert.Equal((ushort)13, dspp.Pc);

        dspp.RunCycles(4);
        Assert.Equal(0x40, ReadData(dspp, 0x30));
        Assert.Equal(0x55, ReadData(dspp, 0x40));
        Assert.Equal((ushort)17, dspp.Pc);
    }

    [Fact]
    public void Dspp_BulldogCoreExecutesBranchesStackAndSleep()
    {
        var dspp = new M2Dspp();
        dspp.WriteHostWord(0x181C, ControlGwillling);
        WriteProgram(
            dspp,
            0x2400, 0xC000, // TRA #0 => ACC=0, Z/N/V/C clear, E set
            0xE806, // BGE 0x006 (taken: N == V)
            0x8400, // wrong path: JUMP 0 (never executed)
            0x8000, // NOP
            0x8000, // NOP
            EncodeSpecial(2, 0x0A), // JSR 0x00A
            EncodeSuperSpecial(7), // SLEEP
            0x8000, // NOP
            0x8000, // NOP
            EncodeSpecial(1, 0x0C), // JUMP 0x00C
            0x8000, // NOP
            0x8200); // RTS

        dspp.RunCycles(2);
        Assert.Equal(0u, dspp.Acc);
        Assert.Equal((ushort)2, dspp.Pc);

        dspp.RunCycles(1);
        Assert.Equal((ushort)6, dspp.Pc);

        dspp.RunCycles(1);
        Assert.Equal((ushort)0x0A, dspp.Pc);

        dspp.RunCycles(1);
        Assert.Equal((ushort)0x0C, dspp.Pc);

        dspp.RunCycles(1);
        Assert.Equal((ushort)7, dspp.Pc);

        dspp.RunCycles(1);
        Assert.Equal((ushort)7, dspp.Pc);
    }

    [Fact]
    public void Dspp_BulldogCoreUsesRegisterOperandsAndSignedShifts()
    {
        var dspp = new M2Dspp();
        dspp.WriteHostWord(0x181C, ControlGwillling);
        WriteProgram(
            dspp,
            0x9800, 0xC010, // MOVE [0x00], #0x10
            0x9801, 0xC004, // MOVE [0x01], #0x04
            0x9802, 0xC000, // MOVE [0x02], #0x00
            EncodeArithmetic(3, 1, 1, 2, 0),
            0x0022); // R0, R1, R2 => R2 = R0 + R1

        dspp.RunCycles(8);
        Assert.Equal(0x0140u, dspp.Acc);
        Assert.Equal(0x14, ReadData(dspp, 2));
        Assert.Equal((ushort)8, dspp.Pc);

        WriteProgram(
            dspp,
            0x9803, 0xC007, // MOVE [0x03], #7
            0x9800, 0xC003, // MOVE [0x00], #3 (pointer)
            EncodeArithmetic(1, 1, 0, 0, 0),
            0xA010); // indirect R0 => read [0x03]
        dspp.WriteHostWord(0x7EE, 0);

        dspp.RunCycles(6);
        Assert.Equal(0x0070u, dspp.Acc);
        Assert.Equal((ushort)6, dspp.Pc);

        WriteProgram(
            dspp,
            0x980C, 0xDFFF, // MOVE [0x0C], #0xFFFF
            EncodeArithmetic(1, 1, 0, 0, 0xF),
            0x800C); // arithmetic >> 1
        dspp.WriteHostWord(0x7EE, 0);
        dspp.RunCycles(4);
        Assert.Equal(0xFFFF_FFF8u, dspp.Acc);

        WriteProgram(
            dspp,
            EncodeArithmetic(1, 1, 0, 8, 0xF),
            0x800C); // logical >> 1
        dspp.WriteHostWord(0x7EE, 0);
        dspp.RunCycles(2);
        Assert.Equal(0x0007_FFF8u, dspp.Acc);
    }

    [Fact]
    public void Dspp_BulldogCoreHostPortMapsCodeDataAndControlRegisters()
    {
        var dspp = new M2Dspp();
        dspp.WriteHostWord(0x123, 0xABCD);
        Assert.Equal(0xABCDu, dspp.ReadHostWord(0x123));
        dspp.WriteHostWord(0x400 + 0x2A, 0xBEEF);
        Assert.Equal(0xBEEFu, dspp.ReadHostWord(0x400 + 0x2A));

        dspp.WriteHostWord(0x7EE, 0x0123);
        Assert.Equal(0x0123, dspp.Pc);
        Assert.Equal(0x0123u, dspp.ReadHostWord(0x7EE));

        dspp.WriteHostWord(0x7F7, 0x55);
        Assert.Equal(0x55u, dspp.ReadHostWord(0x7F7));
        dspp.WriteHostWord(0x7F6, 1);
        Assert.Equal(1u, dspp.ReadHostWord(0x7F6));
        dspp.WriteHostWord(0x7F6, 0);
        Assert.Equal(0u, dspp.ReadHostWord(0x7F6));
        Assert.Equal(1u, dspp.ReadHostWord(0x7DE));
        Assert.Equal(0u, dspp.ReadHostWord(0x6F0));

        ushort noise1 = (ushort)dspp.ReadHostWord(0x7FF);
        ushort noise2 = (ushort)dspp.ReadHostWord(0x7FF);
        var fresh = new M2Dspp();
        Assert.Equal(noise1, (ushort)fresh.ReadHostWord(0x7FF));
        Assert.NotEqual(noise1, noise2);

        dspp.WriteHostWord(0x6E0, 0x1234);
        dspp.WriteHostWord(0x6E1, 0x5678);
        dspp.WriteHostWord(0x7D7, 1);
        Assert.Equal(2, dspp.OutputFifoCount);
        Assert.Equal(2u, dspp.ReadHostWord(0x7DF));
        Assert.Equal((ushort)0x1234, dspp.ReadOutputFifo());
        Assert.Equal((ushort)0x5678, dspp.ReadOutputFifo());
        Assert.Equal(0, dspp.OutputFifoCount);

        var interrupts = new List<bool>();
        dspp.InterruptHandler = state => interrupts.Add(state);
        dspp.WriteHostWord(0x1002, IntTimer);
        Assert.Equal(IntTimer, dspp.DspxIntEnable);
        Assert.Contains(true, interrupts);
        Assert.Equal(IntTimer, dspp.ReadHostWord(0x1000));
        dspp.WriteHostWord(0x1001, IntTimer);
        Assert.Equal(0u, dspp.ReadHostWord(0x1000));
        Assert.False(interrupts[^1]);

        dspp.WriteHostWord(0x181C, ControlGwillling);
        Assert.Equal(ControlGwillling, dspp.DspxControl);
        dspp.WriteHostWord(0x181D, 1);
        Assert.Equal((ushort)0, dspp.Pc);
        Assert.Equal(0, dspp.OutputFifoCount);
    }

    [Fact]
    public void Dspp_BulldogCoreDmaStackAndDmaChannelsTransferSamples()
    {
        var input = new M2Dspp();
        byte[] source = [0x12, 0x34, 0xAB, 0xCD, 0x00, 0x01, 0xFF, 0xFE];
        input.DmaReadHandler = address => source[(int)(address - 0x4000_1000u)];
        ConfigureChannel(input, 0x4000_1000, 4, 0, 0, nextValid: false, forever: false);
        Assert.Equal(0x4000_1000u, input.ReadHostWord(0x1400));
        Assert.Equal(4u, input.ReadHostWord(0x1401));
        Assert.Equal(0u, input.ReadHostWord(0x1480));

        input.WriteHostWord(0x1803, 1); // direction clear
        input.WriteHostWord(0x1805, 1); // 8-bit clear
        input.WriteHostWord(0x1800, 1); // enable channel 0
        input.RunCycles(1);
        Assert.Equal(0u, input.ChannelEnable);
        Assert.Equal(4u, input.ReadHostWord(0x705));
        Assert.Equal((ushort)0x1234, input.ReadHostWord(0x700));
        Assert.Equal((ushort)0x1234, input.ReadHostWord(0x704));
        Assert.Equal((ushort)0xABCD, input.ReadHostWord(0x704));
        Assert.Equal((ushort)0x0001, input.ReadHostWord(0x704));
        Assert.Equal((ushort)0xFFFE, input.ReadHostWord(0x704));

        var output = new M2Dspp();
        var written = new List<byte>();
        output.DmaWriteHandler = (_, value) => written.Add(value);
        WriteFifoSample(output, 0x1122);
        WriteFifoSample(output, 0x3344);
        WriteFifoSample(output, 0x7788);
        WriteFifoSample(output, 0x99AA);
        ConfigureChannel(output, 0x4000_2000, 4, 0, 0, nextValid: false, forever: false);
        output.WriteHostWord(0x1802, 1); // direction set
        output.WriteHostWord(0x1800, 1); // enable channel 0
        output.RunCycles(1);
        Assert.Equal(0u, output.ChannelEnable);
        Assert.Equal(new byte[] { 0x11, 0x22, 0x33, 0x44, 0x77, 0x88, 0x99, 0xAA }, written);

        var osc = new M2Dspp();
        byte[] oscSource = [0x11, 0x11, 0x22, 0x22, 0x33, 0x33, 0x44, 0x44];
        osc.DmaReadHandler = address => oscSource[(int)(address - 0x4000_1000u)];
        ConfigureChannel(osc, 0x4000_1000, 4, 0, 0, nextValid: false, forever: false);
        osc.WriteHostWord(0x1803, 1);
        osc.WriteHostWord(0x1805, 1);
        osc.WriteHostWord(0x1800, 1);
        osc.RunCycles(1);
        Assert.Equal(4u, osc.ReadHostWord(0x705));
        osc.WriteHostWord(0x702, 0x8000);
        Assert.Equal(1u, osc.ReadHostWord(0x702));
        Assert.Equal(0u, osc.ReadHostWord(0x703));
        Assert.Equal(3u, osc.ReadHostWord(0x705));
        Assert.Equal((ushort)0x2222, osc.ReadHostWord(0x704));
    }

    [Fact]
    public void Dspp_BulldogCoreEightBitDmaDecodesSqxd()
    {
        var dspp = new M2Dspp();
        byte[] source = [0x02, 0x03, 0x80];
        dspp.DmaReadHandler = address => source[(int)(address - 0x4000_1000u)];
        ConfigureChannel(dspp, 0x4000_1000, 3, 0, 0, nextValid: false, forever: false);
        dspp.WriteHostWord(0x1803, 1);
        dspp.WriteHostWord(0x1804, 1);
        dspp.WriteHostWord(0x1806, 1);
        dspp.WriteHostWord(0x1800, 1);
        dspp.RunCycles(1);

        Assert.Equal(0u, dspp.ChannelEnable);
        Assert.Equal((ushort)0x0008, dspp.ReadHostWord(0x704));
        Assert.Equal((ushort)0x000A, dspp.ReadHostWord(0x704));
        Assert.Equal((ushort)0x8000, dspp.ReadHostWord(0x704));
    }

    [Fact]
    public void Dspp_OperandTemplateCacheTracksCodeWritesAndDataReads()
    {
        var dspp = new M2Dspp();
        dspp.WriteHostWord(0x181C, ControlGwillling);
        WriteProgram(
            dspp,
            EncodeArithmetic(1, 1, 0, 0, 0),
            0xC123);
        dspp.RunCycles(2);
        Assert.Equal(0x1230u, dspp.Acc);

        dspp.WriteHostWord(0x7EE, 0); // reset PC to 0
        dspp.WriteHostWord(0x1, 0xC456); // rewrite operand word
        dspp.RunCycles(2);
        Assert.Equal(0x4560u, dspp.Acc);

        dspp.WriteHostWord(0x405, 0x0020); // data RAM at address 5
        dspp.WriteHostWord(0x7EE, 0);
        dspp.WriteHostWord(0x1, 0x8005); // operand [5]
        dspp.RunCycles(4);
        Assert.Equal(0x0200u, dspp.Acc);

        dspp.WriteHostWord(0x405, 0x0040);
        dspp.WriteHostWord(0x7EE, 0);
        dspp.RunCycles(4);
        Assert.Equal(0x0400u, dspp.Acc);
    }

    [Fact]
    public void Dspp_FifoPollLoopAccelerationPreservesStateAndCycles()
    {
        var dspp = new M2Dspp();
        dspp.WriteHostWord(0x181C, ControlGwillling);
        // PC 0: 4640 83DF C007 E800 reads outputFifoCount (0x3DF), subtracts 7,
        // and loops back to PC 0 while the result has matching sign/overflow flags.
        dspp.WriteHostWord(0x000, 0x4640);
        dspp.WriteHostWord(0x001, 0x83DF);
        dspp.WriteHostWord(0x002, 0xC007);
        dspp.WriteHostWord(0x003, 0xE800);
        for (int i = 0; i < 4; i++)
        {
            dspp.WriteHostWord(0x7D7, 1); // push two output samples each
        }

        Assert.Equal(8, dspp.OutputFifoCount);
        dspp.RunCycles(1000);
        Assert.Equal(0, dspp.Pc);
        Assert.Equal(16u, dspp.Acc);
        Assert.Equal(8, dspp.OutputFifoCount);
        Assert.Equal(unchecked((ushort)-1500), dspp.ReadHostWord(0x7F7));

        var writer = new StateWriter();
        dspp.Save(writer);
        var restored = new M2Dspp();
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(dspp.Pc, restored.Pc);
        Assert.Equal(dspp.Acc, restored.Acc);
        Assert.Equal(dspp.OutputFifoCount, restored.OutputFifoCount);
        Assert.Equal(dspp.ReadHostWord(0x7F7), restored.ReadHostWord(0x7F7));
    }

    [Fact]
    public void Dspp_StateRoundTrips()
    {
        var original = new M2Dspp();
        original.WriteHostWord(0x181C, ControlGwillling);
        WriteProgram(original, 0x2400, 0xC123);
        original.RunCycles(2);
        original.WriteHostWord(0x6E0, 0x1234);
        original.WriteHostWord(0x6E1, 0x5678);
        original.WriteHostWord(0x7D7, 1);
        original.WriteHostWord(0x7EE, 0x0012);
        original.WriteHostWord(0x410, 0xCAFE);
        original.WriteHostWord(0x400 + 0x2A, 0xBEEF);

        var writer = new StateWriter();
        original.Save(writer);

        var restored = new M2Dspp();
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(original.Pc, restored.Pc);
        Assert.Equal(original.Acc, restored.Acc);
        Assert.Equal(original.DspxControl, restored.DspxControl);
        Assert.Equal(original.OutputFifoCount, restored.OutputFifoCount);
        Assert.Equal(original.ReadHostWord(0x410), restored.ReadHostWord(0x410));
        Assert.Equal(original.ReadHostWord(0x42A), restored.ReadHostWord(0x42A));
        Assert.Equal(0xCAFEu, restored.ReadHostWord(0x410));
        Assert.Equal(0xBEEFu, restored.ReadHostWord(0x42A));
        Assert.Equal((ushort)0x1234, restored.ReadOutputFifo());
        Assert.Equal((ushort)0x5678, restored.ReadOutputFifo());
    }

    private static void ConfigureChannel(
        M2Dspp dspp,
        uint currentAddress,
        uint currentCount,
        uint nextAddress,
        uint nextCount,
        bool nextValid,
        bool forever)
    {
        dspp.WriteHostWord(0x1400, currentAddress);
        dspp.WriteHostWord(0x1401, currentCount);
        dspp.WriteHostWord(0x1402, nextAddress);
        dspp.WriteHostWord(0x1403, nextCount);
        uint flags = ChannelControlSetCurrent | ShadowSetNextValid | ShadowSetForever;
        if (nextValid)
        {
            flags |= DmaNextValid;
        }

        if (forever)
        {
            flags |= DmaGoForever;
        }

        dspp.WriteHostWord(0x1480, flags);
        dspp.WriteHostWord(0x1482, ChannelControlSetCurrent);
    }

    private static void WriteFifoSample(M2Dspp dspp, ushort sample)
    {
        dspp.WriteHostWord(0x704, sample);
    }

    private static void WriteProgram(M2Dspp dspp, params ushort[] words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            dspp.WriteHostWord((uint)i, words[i]);
        }
    }

    private static ushort ReadData(M2Dspp dspp, uint address)
    {
        return (ushort)dspp.ReadHostWord(0x400 + address);
    }

    private static ushort EncodeArithmetic(uint numOps, uint muxA, uint muxB, uint aluOp, uint barrelCode)
    {
        return (ushort)(((numOps & 3) << 13) | ((muxA & 3) << 10) | ((muxB & 3) << 8) | ((aluOp & 0xF) << 4) | (barrelCode & 0xF));
    }

    private static ushort EncodeSpecial(uint selection, uint operand)
    {
        return (ushort)(0x8000 | ((selection & 7) << 10) | (operand & 0x3FF));
    }

    private static ushort EncodeSuperSpecial(uint selection)
    {
        return (ushort)(0x8000 | ((selection & 7) << 7));
    }
}
